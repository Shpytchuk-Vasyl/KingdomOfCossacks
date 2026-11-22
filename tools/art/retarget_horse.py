# Put our horse mesh (Tripo) onto the Quaternius horse skeleton with its animations.
#   python -I tools/art/retarget_horse.py <our.glb> <quaternius_horse.glb> <out.glb>
# Our mesh keeps its exact shape; the Quaternius joints are moved into it with a
# per-axis piecewise-linear warp built from landmarks (hooves, belly, head top, nose, tail),
# skin weights are copied from the nearest Quaternius vertices, bone rotations of the
# animations are kept as is.
import json, math, struct, sys

sys.path.insert(0, __import__('os').path.dirname(__import__('os').path.abspath(__file__)))
from islands_lib import load, acc

OURS, QUAT, OUT = sys.argv[1:4]


# ---------- small math ----------
def qmat(q):
    x, y, z, w = q
    return [[1 - 2 * (y * y + z * z), 2 * (x * y - z * w), 2 * (x * z + y * w)],
            [2 * (x * y + z * w), 1 - 2 * (x * x + z * z), 2 * (y * z - x * w)],
            [2 * (x * z - y * w), 2 * (y * z + x * w), 1 - 2 * (x * x + y * y)]]

def trs(n):
    R = qmat(n.get('rotation', [0, 0, 0, 1])); S = n.get('scale', [1, 1, 1]); T = n.get('translation', [0, 0, 0])
    return [[R[r][0] * S[0], R[r][1] * S[1], R[r][2] * S[2], T[r]] for r in range(3)] + [[0, 0, 0, 1]]

def mm(a, b): return [[sum(a[r][k] * b[k][c] for k in range(4)) for c in range(4)] for r in range(4)]

def inv(m):  # general 4x4 affine inverse (3x3 part may contain scale)
    a = [row[:3] for row in m[:3]]
    det = (a[0][0] * (a[1][1] * a[2][2] - a[1][2] * a[2][1]) - a[0][1] * (a[1][0] * a[2][2] - a[1][2] * a[2][0])
           + a[0][2] * (a[1][0] * a[2][1] - a[1][1] * a[2][0]))
    c = [[(a[(j + 1) % 3][(i + 1) % 3] * a[(j + 2) % 3][(i + 2) % 3] - a[(j + 1) % 3][(i + 2) % 3] * a[(j + 2) % 3][(i + 1) % 3]) / det
          for j in range(3)] for i in range(3)]
    t = [m[r][3] for r in range(3)]
    ti = [-sum(c[r][k] * t[k] for k in range(3)) for r in range(3)]
    return [c[0] + [ti[0]], c[1] + [ti[1]], c[2] + [ti[2]], [0, 0, 0, 1]]

def apply(m, v): return [m[r][0] * v[0] + m[r][1] * v[1] + m[r][2] * v[2] + m[r][3] for r in range(3)]
def lin(m, v): return [m[r][0] * v[0] + m[r][1] * v[1] + m[r][2] * v[2] for r in range(3)]


# ---------- load ----------
jo, bo = load(OURS)
jq, bq = load(QUAT)
QN = jq['nodes']; QJ = jq['skins'][0]['joints']
qparent = {c: i for i, n in enumerate(QN) for c in n.get('children', [])}
qworld = {}
def qw(i):
    if i not in qworld:
        qworld[i] = mm(qw(qparent[i]), trs(QN[i])) if i in qparent else trs(QN[i])
    return qworld[i]

# Quaternius rest mesh in world space
qmesh_node = [i for i, n in enumerate(QN) if 'mesh' in n][0]
qp = jq['meshes'][QN[qmesh_node]['mesh']]['primitives'][0]
QV = [apply(qw(qmesh_node), v) for v in acc(jq, bq, qp['attributes']['POSITION'])]
QJW = acc(jq, bq, qp['attributes']['JOINTS_0']); QWW = acc(jq, bq, qp['attributes']['WEIGHTS_0'])

# our mesh: rotate into Quaternius orientation (our forward -X -> +Z, up Y)
op = jo['meshes'][0]['primitives'][0]
OV_raw = acc(jo, bo, op['attributes']['POSITION'])
OV = [[v[2], v[1], -v[0]] for v in OV_raw]


# ---------- landmarks ----------
def bbox(V): return [min(v[i] for v in V) for i in range(3)], [max(v[i] for v in V) for i in range(3)]

def hooves(V):
    mn, mx = bbox(V); h = mx[1] - mn[1]
    low = [v for v in V if v[1] < mn[1] + 0.08 * h]
    cz = (min(v[2] for v in low) + max(v[2] for v in low)) / 2
    front = [v for v in low if v[2] > cz]; back = [v for v in low if v[2] <= cz]
    avg = lambda S, i: sum(v[i] for v in S) / len(S)
    return avg(front, 2), avg(back, 2), sum(abs(v[0]) for v in low) / len(low)

def belly(V, zf, zb):
    mn, mx = bbox(V); w = mx[0] - mn[0]
    mid = [v for v in V if zb + 0.3 * (zf - zb) < v[2] < zb + 0.7 * (zf - zb) and abs(v[0] - (mn[0] + mx[0]) / 2) < 0.15 * w]
    return min(v[1] for v in mid)

def marks(V, feet=None):
    mn, mx = bbox(V)
    if feet:  # hoof points given explicitly: {'front': [...], 'back': [...]}
        zf = sum(p[2] for p in feet['front']) / 2; zb = sum(p[2] for p in feet['back']) / 2
        xs = sum(abs(p[0]) for p in feet['front'] + feet['back']) / 4
    else:
        zf, zb, xs = hooves(V)
    return {'y': [mn[1], belly(V, zf, zb), mx[1]], 'z': [mn[2], zb, zf, mx[2]], 'x': xs, 'xc': (mn[0] + mx[0]) / 2}

qend = {n['name']: i for i, n in enumerate(QN) if n.get('name', '').endswith('LowerLeg.L_end') or n.get('name', '').endswith('LowerLeg.R_end')}
qfeet = {'front': [[qw(i)[r][3] for r in range(3)] for k, i in qend.items() if k.startswith('Front')],
         'back': [[qw(i)[r][3] for r in range(3)] for k, i in qend.items() if k.startswith('Back')]}
MQ, MO = marks(QV, qfeet), marks(OV)

def pw(src, dst, v):  # piecewise linear, extrapolate with end segments
    for k in range(len(src) - 1):
        if v <= src[k + 1] or k == len(src) - 2:
            t = (v - src[k]) / (src[k + 1] - src[k]); return dst[k] + t * (dst[k + 1] - dst[k])

def G(p):  # Quaternius world -> our space
    return [MO['xc'] + (p[0] - MQ['xc']) * MO['x'] / MQ['x'], pw(MQ['y'], MO['y'], p[1]), pw(MQ['z'], MO['z'], p[2])]

print('landmarks Q', {k: [round(x, 3) for x in (v if isinstance(v, list) else [v])] for k, v in MQ.items()})
print('landmarks O', {k: [round(x, 3) for x in (v if isinstance(v, list) else [v])] for k, v in MO.items()})


# ---------- fit each leg chain into our legs ----------
LEGS = {'Front.L': ['FrontShoulder.L', 'FrontUpperLeg.L', 'FrontLowerLeg.L', 'FrontLowerLeg.L_end'],
        'Front.R': ['FrontShoulder.R', 'FrontUpperLeg.R', 'FrontLowerLeg.R', 'FrontLowerLeg.R_end'],
        'Back.L': ['BackShoulder.L', 'BackLeg.L', 'BackUpperLeg.L', 'BackLowerLeg.L', 'BackLowerLeg.L_end'],
        'Back.R': ['BackShoulder.R', 'BackLeg.R', 'BackUpperLeg.R', 'BackLowerLeg.R', 'BackLowerLeg.R_end']}
QIDX = {n.get('name'): i for i, n in enumerate(QN)}
zmid = (MO['z'][1] + MO['z'][2]) / 2; belly_o = MO['y'][1]
FIX = {}  # node -> corrected world position (our space)
for leg, names in LEGS.items():
    side = 1 if leg.endswith('.L') else -1; front = leg.startswith('Front')
    verts = [v for v in OV if v[1] < belly_o and v[0] * side > 0 and ((v[2] > zmid) == front)]
    def slice_at(y, band=0.025):
        S = [v for v in verts if abs(v[1] - y) < band]
        while len(S) < 6 and band < 0.2: band *= 1.6; S = [v for v in verts if abs(v[1] - y) < band]
        return sum(v[0] for v in S) / len(S), sum(v[2] for v in S) / len(S)
    top_d = None
    for nm in reversed(names):  # from hoof up
        i = QIDX[nm]; g = G([qw(i)[r][3] for r in range(3)])
        if g[1] < belly_o:
            cx, cz = slice_at(g[1]); FIX[i] = [cx, g[1], cz]; top_d = [cx - g[0], 0, cz - g[2]]
        else:  # above the belly: move half way with the leg
            FIX[i] = [g[0] + 0.5 * top_d[0], g[1], g[2] + 0.5 * top_d[2]]

def Gfix(i):
    return FIX[i] if i in FIX else G([qw(i)[r][3] for r in range(3)])


# ---------- skin weight transfer ----------
# move the Quaternius mesh with its corrected joints (translation-only skinning), then copy nearest weights
JD = {j: [a - b for a, b in zip(Gfix(j), G([qw(j)[r][3] for r in range(3)]))] for j in QJ}
QVg = []
for v, js, ws in zip(QV, QJW, QWW):
    g = G(v); d = [0, 0, 0]
    for j, w in zip(js, ws):
        if w > 0:
            for r in range(3): d[r] += w * JD[QJ[j]][r]
    QVg.append([g[r] + d[r] for r in range(3)])
weighted_joints = {QJ[j] for js, ws in zip(QJW, QWW) for j, w in zip(js, ws) if w > 0}
NJ, NW = [], []
for v in OV:
    d = sorted(((sum((a - b) ** 2 for a, b in zip(v, q)), i) for i, q in enumerate(QVg)))[:4]
    acc_w = {}
    for dist, i in d:
        f = 1 / (math.sqrt(dist) + 1e-4)
        for j, w in zip(QJW[i], QWW[i]):
            if w > 0: acc_w[j] = acc_w.get(j, 0) + w * f
    top = sorted(acc_w.items(), key=lambda x: -x[1])[:4]
    s = sum(w for _, w in top)
    top += [(0, 0)] * (4 - len(top))
    NJ.append([j for j, _ in top]); NW.append([w / s for _, w in top])


# saddle/withers must not follow the neck: behind the neck root, neck/head weights go to the torso
NECK = {QIDX[n] for n in QIDX if n and (n.startswith('Neck') or n.startswith('Head') or n.startswith('Ear'))}
neck_z = G([qw(QIDX['Neck1'])[r][3] for r in range(3)])[2] - 0.02
torso3 = QJ.index(QIDX['Torso3'])
for v, js, ws in zip(OV, NJ, NW):
    if v[2] < neck_z:
        for k in range(4):
            if ws[k] > 0 and QJ[js[k]] in NECK: js[k] = torso3
        merged = {}
        for j, w in zip(js, ws): merged[j] = merged.get(j, 0) + w
        items = sorted(merged.items(), key=lambda x: -x[1]) + [(0, 0)] * 4
        js[:] = [j for j, _ in items[:4]]; ws[:] = [w for _, w in items[:4]]


# ---------- move the skeleton into our mesh ----------
newworld = {}
def nw(i):  # new world matrix: same linear part as Quaternius, origin warped by G
    if i not in newworld:
        m = [row[:] for row in qw(i)]
        if i in qparent and qparent[i] not in (0,):  # keep RootNode at origin
            p = Gfix(i)
            for r in range(3): m[r][3] = p[r]
        newworld[i] = m
    return newworld[i]

QREST = {i: list(n.get('translation', [0, 0, 0])) for i, n in enumerate(QN)}
for i in range(len(QN)):
    if i in qparent and i != qmesh_node and qparent[i] != 0:
        QN[i]['translation'] = apply(inv(nw(qparent[i])), [nw(i)[r][3] for r in range(3)])

def delta_map(node, d):  # map an animated translation delta through the warp (local units)
    pm = qw(qparent[node]); dw = lin(pm, d)
    sx = MO['x'] / MQ['x']
    sy = (MO['y'][2] - MO['y'][0]) / (MQ['y'][2] - MQ['y'][0]); sz = (MO['z'][3] - MO['z'][0]) / (MQ['z'][3] - MQ['z'][0])
    return lin(inv(pm), [dw[0] * sx, dw[1] * sy, dw[2] * sz])


# ---------- build output ----------
out = {'asset': {'version': '2.0', 'generator': 'retarget_horse.py'}, 'scene': 0,
       'buffers': [{'byteLength': 0}], 'bufferViews': [], 'accessors': []}
blob = bytearray()

def add_bytes(data, target=None):
    while len(blob) % 4: blob.append(0)
    bv = {'buffer': 0, 'byteOffset': len(blob), 'byteLength': len(data)}
    if target: bv['target'] = target
    blob.extend(data); out['bufferViews'].append(bv); return len(out['bufferViews']) - 1

def add_acc(fmt, comp, typ, rows, target=None, minmax=False):
    data = b''.join(struct.pack('<' + fmt, *r) for r in rows)
    a = {'bufferView': add_bytes(data, target), 'componentType': comp, 'count': len(rows), 'type': typ}
    if minmax:
        a['min'] = [min(r[i] for r in rows) for i in range(len(rows[0]))]; a['max'] = [max(r[i] for r in rows) for i in range(len(rows[0]))]
    out['accessors'].append(a); return len(out['accessors']) - 1

def copy_acc(j, b, i, target=None):
    a = dict(j['accessors'][i]); bv = j['bufferViews'][a['bufferView']]
    start = bv.get('byteOffset', 0); data = bytes(b[start:start + bv['byteLength']])
    a['bufferView'] = add_bytes(data, target); a.pop('byteOffset', None)
    out['accessors'].append(a); return len(out['accessors']) - 1

# mesh (our geometry in the new frame, normals rotated the same way)
attrs = {'POSITION': add_acc('3f', 5126, 'VEC3', [tuple(v) for v in OV], 34962, True)}
if 'NORMAL' in op['attributes']:
    attrs['NORMAL'] = add_acc('3f', 5126, 'VEC3', [(n[2], n[1], -n[0]) for n in acc(jo, bo, op['attributes']['NORMAL'])], 34962)
for k in op['attributes']:
    if k.startswith('TEXCOORD') or k.startswith('COLOR'):
        attrs[k] = copy_acc(jo, bo, op['attributes'][k], 34962)
attrs['JOINTS_0'] = add_acc('4H', 5123, 'VEC4', [tuple(x) for x in NJ], 34962)
attrs['WEIGHTS_0'] = add_acc('4f', 5126, 'VEC4', [tuple(x) for x in NW], 34962)
prim = {'attributes': attrs, 'indices': copy_acc(jo, bo, op['indices'], 34963)}
if 'material' in op: prim['material'] = op['material']
out['meshes'] = [{'name': 'horse', 'primitives': [prim]}]
for key in ('materials', 'textures', 'samplers'):
    if key in jo: out[key] = jo[key]
out['images'] = []
for im in jo.get('images', []):
    bv = jo['bufferViews'][im['bufferView']]; s = bv.get('byteOffset', 0)
    out['images'].append({'mimeType': im['mimeType'], 'bufferView': add_bytes(bytes(bo[s:s + bv['byteLength']]))})

# nodes: Quaternius hierarchy, its own mesh node becomes ours
for n in QN: n.pop('mesh', None); n.pop('skin', None)
mesh_node = {'name': 'Horse', 'mesh': 0, 'skin': 0}
QN[qmesh_node] = mesh_node
out['nodes'] = QN
out['scenes'] = [{'nodes': jq['scenes'][0]['nodes']}]
ibm = []
for j in QJ:
    m = inv(nw(j)); ibm.append(tuple(m[r][c] for c in range(4) for r in range(4)))
out['skins'] = [{'joints': QJ, 'skeleton': jq['skins'][0].get('skeleton', QJ[0]), 'inverseBindMatrices': add_acc('16f', 5126, 'MAT4', ibm)}]

# animations: keep the clean ones, remap translations
out['animations'] = []
for a in jq['animations']:
    if '|' in a['name']: continue
    na = {'name': a['name'].lower(), 'samplers': [], 'channels': []}
    for c in a['channels']:
        s = a['samplers'][c['sampler']]; node = c['target']['node']; path = c['target']['path']
        tin = copy_acc(jq, bq, s['input'])
        if path == 'translation':
            vals = acc(jq, bq, s['output']); rest = QN[node].get('translation', [0, 0, 0]); q_rest = QREST[node]
            rows = [tuple(r + d for r, d in zip(rest, delta_map(node, [v[i] - q_rest[i] for i in range(3)]))) for v in vals]
            tout = add_acc('3f', 5126, 'VEC3', rows)
        else:
            tout = copy_acc(jq, bq, s['output'])
        na['samplers'].append({'input': tin, 'output': tout, 'interpolation': s.get('interpolation', 'LINEAR')})
        na['channels'].append({'sampler': len(na['samplers']) - 1, 'target': {'node': node, 'path': path}})
    out['animations'].append(na)

out['buffers'][0]['byteLength'] = len(blob)
js = json.dumps(out, separators=(',', ':')).encode(); js += b' ' * ((4 - len(js) % 4) % 4)
while len(blob) % 4: blob.append(0)
with open(OUT, 'wb') as f:
    f.write(struct.pack('<4sII', b'glTF', 2, 12 + 8 + len(js) + 8 + len(blob)))
    f.write(struct.pack('<I4s', len(js), b'JSON')); f.write(js)
    f.write(struct.pack('<I4s', len(blob), b'BIN\x00')); f.write(blob)
print('written', OUT, len(blob), 'anims', [a['name'] for a in out['animations']])
