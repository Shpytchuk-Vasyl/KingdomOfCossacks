# Збирає chaika.glb: корпус (одна сітка з Tripo) + 8 весел окремими вузлами + 4 кліпи.
# python tools/art/build_chaika.py __art/models/chaika_hull.glb __art/models/chaika_oar.glb assets/models/generated/chaika.glb
#
# Ієрархія вузлів:
#   chaika (корінь, нерухомий)
#     hull            — сітка корпусу; гойдання, віддача, потопання
#       oar_L1..oar_L4, oar_R1..oar_R4 — шарнір у кочеті на борту; змах (Y) і підйом/опускання (X)
#         (сітка весла: шарнір у 0, лопать уздовж +Z локально; лівим вузлам доданий поворот 180° по Y)
# Кліпи (на місці): idle 3 с, row 1,2 с (по колу), fire 0,8 с, sink 2,5 с (один раз).
import math, struct, sys
import glb_io as glb

OARS_PER_SIDE = 4
OAR_LEN = 0.42         # довжина весла відносно довжини човна
CROSS = 0.6            # переріз весла тонший за пропорції Tripo
OAR_TINT = [0.72, 0.62, 0.55, 1.0]  # весло з Tripo світліше за корпус
PIVOT_FROM_HANDLE = 0.3  # шарнір на 30 % від руків'я
FPS = 30


def split(path):
    j, rest = glb.load(path)
    bl = struct.unpack('<I', rest[:4])[0]
    return j, bytearray(rest[8:8 + bl])


def read(j, buf, ai):
    a = j['accessors'][ai]
    bv = j['bufferViews'][a['bufferView']]
    n = {'SCALAR': 1, 'VEC2': 2, 'VEC3': 3, 'VEC4': 4}[a['type']]
    fmt = {5126: 'f', 5125: 'I', 5123: 'H', 5121: 'B'}[a['componentType']]
    sz = struct.calcsize(fmt) * n
    st = bv.get('byteStride', sz)
    off = bv.get('byteOffset', 0) + a.get('byteOffset', 0)
    return [struct.unpack_from('<' + fmt * n, buf, off + i * st) for i in range(a['count'])], fmt


# ---------- кватерніони [x, y, z, w] ----------
def qaxis(ax, ang):
    s = math.sin(ang / 2)
    return [ax[0] * s, ax[1] * s, ax[2] * s, math.cos(ang / 2)]


def qmul(a, b):
    ax, ay, az, aw = a
    bx, by, bz, bw = b
    return [aw * bx + ax * bw + ay * bz - az * by,
            aw * by - ax * bz + ay * bw + az * bx,
            aw * bz + ax * by - ay * bx + az * bw,
            aw * bw - ax * bx - ay * by - az * bz]


def qrot(q, v):
    p = qmul(qmul(q, [v[0], v[1], v[2], 0]), [-q[0], -q[1], -q[2], q[3]])
    return p[:3]


class Out:
    """Новий буфер: дописує дані й створює bufferView + accessor."""

    def __init__(self, j):
        self.j, self.buf = j, bytearray()

    def add(self, data, target=None):
        while len(self.buf) % 4:
            self.buf.append(0)
        bv = {'buffer': 0, 'byteOffset': len(self.buf), 'byteLength': len(data)}
        if target:
            bv['target'] = target
        self.buf.extend(data)
        self.j['bufferViews'].append(bv)
        return len(self.j['bufferViews']) - 1

    def acc(self, rows, typ, comp=5126, target=None, minmax=False):
        fmt = {5126: 'f', 5125: 'I'}[comp]
        n = {'SCALAR': 1, 'VEC2': 2, 'VEC3': 3, 'VEC4': 4}[typ]
        data = b''.join(struct.pack('<' + fmt * n, *(r if n > 1 else (r,))) for r in rows)
        a = {'bufferView': self.add(data, target), 'componentType': comp, 'count': len(rows), 'type': typ}
        if minmax:
            a['min'] = [min(r[k] for r in rows) for k in range(n)] if n > 1 else [min(rows)]
            a['max'] = [max(r[k] for r in rows) for k in range(n)] if n > 1 else [max(rows)]
        self.j['accessors'].append(a)
        return len(self.j['accessors']) - 1


def copy_material(dst, out, sj, sbuf, mi):
    """Копіює матеріал із текстурами (картинки як bufferView) з sj у dst."""
    m = dict(sj['materials'][mi])
    tex_map = {}

    def tex(ti):
        if ti in tex_map:
            return tex_map[ti]
        t = sj['textures'][ti]
        im = sj['images'][t['source']]
        bv = sj['bufferViews'][im['bufferView']]
        o = bv.get('byteOffset', 0)
        nbv = out.add(bytes(sbuf[o:o + bv['byteLength']]))
        dst['images'].append({'bufferView': nbv, 'mimeType': im['mimeType']})
        nt = {'source': len(dst['images']) - 1}
        if 'sampler' in t:
            dst['samplers'].append(dict(sj['samplers'][t['sampler']]))
            nt['sampler'] = len(dst['samplers']) - 1
        dst['textures'].append(nt)
        tex_map[ti] = len(dst['textures']) - 1
        return tex_map[ti]

    def fix(d):
        for k, v in list(d.items()):
            if isinstance(v, dict):
                if 'index' in v and k.endswith('Texture'):
                    v = dict(v)
                    v['index'] = tex(v['index'])
                    d[k] = v
                else:
                    d[k] = fix(dict(v))
        return d

    dst['materials'].append(fix(m))
    return len(dst['materials']) - 1


def copy_mesh(dst, out, sj, sbuf, xform):
    """Сітка 0 з sj; xform(pos, nrm) -> (pos, nrm) змінює вершини."""
    prims = []
    for p in sj['meshes'][0]['primitives']:
        pos, _ = read(sj, sbuf, p['attributes']['POSITION'])
        nrm, _ = read(sj, sbuf, p['attributes']['NORMAL'])
        pos, nrm = xform(pos, nrm)
        attrs = {'POSITION': out.acc(pos, 'VEC3', target=34962, minmax=True),
                 'NORMAL': out.acc(nrm, 'VEC3', target=34962)}
        if 'TANGENT' in p['attributes']:
            tg, _ = read(sj, sbuf, p['attributes']['TANGENT'])
            attrs['TANGENT'] = out.acc(tg, 'VEC4', target=34962)
        uv, _ = read(sj, sbuf, p['attributes']['TEXCOORD_0'])
        attrs['TEXCOORD_0'] = out.acc(uv, 'VEC2', target=34962)
        idx, _ = read(sj, sbuf, p['indices'])
        np = {'attributes': attrs, 'indices': out.acc([i[0] for i in idx], 'SCALAR', 5125, 34963),
              'material': copy_material(dst, out, sj, sbuf, p.get('material', 0))}
        prims.append(np)
    dst['meshes'].append({'primitives': prims})
    return len(dst['meshes']) - 1


def main():
    hj, hbuf = split(sys.argv[1])
    oj, obuf = split(sys.argv[2])
    dst = {'asset': {'version': '2.0', 'generator': 'kingdom_of_cossacks build_chaika.py'}, 'scene': 0,
           'scenes': [{'nodes': [0]}], 'nodes': [], 'meshes': [], 'materials': [], 'textures': [],
           'images': [], 'samplers': [], 'accessors': [], 'bufferViews': [], 'animations': [],
           'buffers': [{'byteLength': 0}]}
    out = Out(dst)

    # --- корпус: як є (orient.py уже поклав його вздовж X, низ на 0) ---
    hpos, _ = read(hj, hbuf, hj['meshes'][0]['primitives'][0]['attributes']['POSITION'])
    hull_mesh = copy_mesh(dst, out, hj, hbuf, lambda p, n: (p, n))
    hx = [p[0] for p in hpos]
    xmin, xmax = min(hx), max(hx)
    L = xmax - xmin

    # Кочети: на бортах, у середній частині корпусу; висота — верх борту без щогли.
    xs = [xmin + L * (0.30 + 0.40 * k / (OARS_PER_SIDE - 1)) for k in range(OARS_PER_SIDE)]
    zmax = max(abs(p[2]) for p in hpos)

    def side_point(x):
        band = [p for p in hpos if abs(p[0] - x) < L * 0.04 and p[1] < 0.24]  # без щогли й вітрила (низ вітрила ~0,27)
        outer = max(abs(p[2]) for p in band)
        rim = [p for p in band if abs(p[2]) > outer * 0.55]  # без щогли й вітрила посередині
        return outer, max(p[1] for p in rim)

    # --- весло: шарнір у 0, лопать у +Z ---
    opos, _ = read(oj, obuf, oj['meshes'][0]['primitives'][0]['attributes']['POSITION'])
    ox = [p[0] for p in opos]
    omin, omax = min(ox), max(ox)

    def width_at(lo, hi):
        z = [abs(p[2]) for p in opos if lo <= p[0] <= hi]
        return max(z) if z else 0

    olen = omax - omin
    blade_plus = width_at(omax - olen * 0.2, omax) > width_at(omin, omin + olen * 0.2)
    s = OAR_LEN * L / olen
    pivot = omin + olen * PIVOT_FROM_HANDLE if blade_plus else omax - olen * PIVOT_FROM_HANDLE
    sign = 1 if blade_plus else -1

    def oar_xf(pos, nrm):
        # Сітка весла лежить уздовж X (лопать у sign·X), лопать широка по Z і тонка по Y.
        # Ставимо весло вздовж +Z (шарнір у 0), а лопать — вертикально: стара Z -> нова Y,
        # стара Y -> нова X. Переріз тоншаємо в CROSS разів (нормалі — через обернений масштаб).
        P = [(sign * (p[1] - ymid) * s * CROSS, p[2] * s * CROSS, sign * (p[0] - pivot) * s) for p in pos]
        N = []
        for n in nrm:
            v = (sign * n[1] / CROSS, n[2] / CROSS, sign * n[0])
            k = math.sqrt(sum(c * c for c in v)) or 1
            N.append(tuple(c / k for c in v))
        return P, N

    ymid = (max(p[1] for p in opos) + min(p[1] for p in opos)) / 2
    oar_mesh = copy_mesh(dst, out, oj, obuf, oar_xf)
    for pr in dst['meshes'][oar_mesh]['primitives']:
        dst['materials'][pr['material']].setdefault('pbrMetallicRoughness', {})['baseColorFactor'] = OAR_TINT

    # --- вузли ---
    dst['nodes'].append({'name': 'chaika', 'children': [1]})
    dst['nodes'].append({'name': 'hull', 'mesh': hull_mesh, 'children': []})
    oars = []
    for side, zs in (('L', -1), ('R', 1)):
        for k, x in enumerate(xs):
            outer, top = side_point(x)
            node = {'name': 'oar_%s%d' % (side, k + 1), 'mesh': oar_mesh,
                    'translation': [x, top, zs * outer * 0.92],
                    'rotation': qaxis([0, 1, 0], math.pi) if zs < 0 else [0, 0, 0, 1]}
            dst['nodes'].append(node)
            dst['nodes'][1]['children'].append(len(dst['nodes']) - 1)
            oars.append((len(dst['nodes']) - 1, zs))

    hull_y0 = 0.0

    # --- кліпи ---
    def oar_q(zs, sweep, lift):
        base = qaxis([0, 1, 0], math.pi) if zs < 0 else [0, 0, 0, 1]
        return qmul(qmul(base, qaxis([0, 1, 0], sweep * zs)), qaxis([1, 0, 0], lift))

    def clip(name, dur, hull_fn, oar_fn, loop):
        n = max(2, int(round(dur * FPS)) + 1)
        ts = [dur * i / (n - 1) for i in range(n)]
        samplers, channels = [], []
        t_acc = out.acc(ts, 'SCALAR', minmax=True)
        ht, hr = zip(*[hull_fn(t / dur) for t in ts])
        for path, rows, typ in (('translation', ht, 'VEC3'), ('rotation', hr, 'VEC4')):
            samplers.append({'input': t_acc, 'output': out.acc(list(rows), typ), 'interpolation': 'LINEAR'})
            channels.append({'sampler': len(samplers) - 1, 'target': {'node': 1, 'path': path}})
        for ni, zs in oars:
            rows = [oar_q(zs, *oar_fn(t / dur, ni)) for t in ts]
            samplers.append({'input': t_acc, 'output': out.acc(rows, 'VEC4'), 'interpolation': 'LINEAR'})
            channels.append({'sampler': len(samplers) - 1, 'target': {'node': ni, 'path': 'rotation'}})
        dst['animations'].append({'name': name, 'samplers': samplers, 'channels': channels})

    TAU = 2 * math.pi
    RAISED = -0.45   # весла підняті (лопаті над водою)
    rnd = {ni: 0.15 * math.sin(ni * 1.7) for ni, _ in oars}  # ледь різні фази в спокої

    def hull_pose(dy, roll, pitch, dz=0.0):
        q = qmul(qaxis([1, 0, 0], roll), qaxis([0, 0, 1], pitch))
        return [0, hull_y0 + dy, dz], q

    # idle: 3 с, по колу
    clip('idle', 3.0,
         lambda u: hull_pose(0.008 * math.sin(TAU * u), 0.035 * math.sin(TAU * u + 0.6), 0.015 * math.sin(TAU * 2 * u)),
         lambda u, ni: (0.0, RAISED + 0.04 * math.sin(TAU * u + rnd[ni])), True)

    # row: 1,2 с на гребок, по колу. φ=0 — захват (лопать уперед і вниз), φ=π — кінець гребка.
    SWEEP, DIP, BASE = 0.55, 0.32, 0.12
    clip('row', 1.2,
         lambda u: hull_pose(0.014 * math.sin(TAU * u), 0.02 * math.sin(TAU * u), -0.03 * math.sin(TAU * u)),
         lambda u, ni: (SWEEP * math.cos(TAU * u), BASE + DIP * math.sin(TAU * u)), True)

    # fire: 0,8 с, один раз — віддача: крен від борту, що стріляє (+Z), і зсув, затухає.
    def fire_hull(u):
        k = (1 - math.exp(-40 * u)) * math.exp(-4 * u) * math.cos(TAU * 1.2 * u)
        return hull_pose(0, -0.14 * k, 0.0, -0.03 * k)

    clip('fire', 0.8, fire_hull, lambda u, ni: (0.0, RAISED), False)

    # sink: 2,5 с, один раз — крен, ніс угору, весь корпус іде під y = 0.
    def sink_hull(u):
        e = u * u * (3 - 2 * u)
        return hull_pose(-0.75 * e, 0.45 * e, 0.18 * e)

    clip('sink', 2.5, sink_hull, lambda u, ni: (0.15 * u, RAISED + 0.6 * u), False)

    while len(out.buf) % 4:
        out.buf.append(0)
    dst['buffers'][0]['byteLength'] = len(out.buf)
    glb.save(sys.argv[3], dst, struct.pack('<II', len(out.buf), 0x004E4942) + bytes(out.buf))
    print('hull x %.3f..%.3f  zmax %.3f  oar scale %.3f blade_plus %s' % (xmin, xmax, zmax, s, blade_plus))
    for ni, _ in oars:
        print(dst['nodes'][ni]['name'], [round(v, 3) for v in dst['nodes'][ni]['translation']])


main()
