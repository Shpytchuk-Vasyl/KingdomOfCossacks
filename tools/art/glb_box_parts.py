"""Замінює зім'яті виступи моделі Tripo (димарі, стовпчики) чистими коробками.

Після Retopo Tripo тонкі виступи часто виходять «зім'ятими»: частина трикутників лягає лицем усередину,
і збоку крізь них видно нутро — у грі це дірки. Скрипт для кожної коробки x0,x1,y0,y1,z0,z1 (одиниці моделі)
прибирає всі трикутники, що цілком у ній, і ставить на їхнє місце коробку: чотири стінки й верх (без дна),
пласкі нормалі, UV — з однорідного місця текстури під прибраними вершинами (або --uv=u,v).
Низ коробки (y0) брати трохи під дахом: стінки тоді закривають отвір, що лишився в даху.
Вершини, на які більше ніхто не посилається, викидаються; решта файлу (матеріали, текстура) — як була.
Розраховано на один mesh з одним primitive (POSITION, NORMAL, TEXCOORD_0, indices), як у GLB Tripo.

python tools/art/glb_box_parts.py file.glb --box=x0,x1,y0,y1,z0,z1 [--box=...] [--flatten] [--uv=u,v] [--dry]
Межі коробки: x, z — з усіх вершин виступу разом із кільцем основи на даху (+1 мм), y1 — верх виступу,
y0 — на 2 см нижче даху біля нижнього краю. Коробка не повинна зачіпати сусідні стіни чи карниз.
--flatten: межові трикутники (частина вершин у коробці) кладе на площину через їхні зовнішні вершини (дах), щоб
від стінок виступу не лишилося «плавців»; якщо зовнішні вершини не на одній площині — нічого не рухає й попереджає.
Вивід: для кожної коробки — скільки трикутників прибрано, межових, rise (на скільки межові здіймаються над
зовнішніми вершинами) і чи вдалося --flatten.
ratusha_1 — 8 димарів, з оригіналу Tripo (2250 → 1814 трикутників):
  --flatten --box=-0.221,-0.156,0.341,0.573,-0.474,-0.408 --box=-0.222,-0.158,0.341,0.573,-0.192,-0.127
  --box=-0.227,-0.153,0.336,0.573,0.126,0.190 --box=-0.222,-0.157,0.341,0.573,0.406,0.470
  --box=0.158,0.224,0.341,0.572,-0.478,-0.409 --box=0.158,0.224,0.341,0.573,-0.190,-0.126
  --box=0.158,0.224,0.341,0.572,0.124,0.191 --box=0.157,0.226,0.338,0.572,0.405,0.472
"""
import io
import json
import struct
import sys

import numpy as np
from PIL import Image

COMPONENT = {5121: np.uint8, 5123: np.uint16, 5125: np.uint32, 5126: np.float32}
WIDTH = {'SCALAR': 1, 'VEC2': 2, 'VEC3': 3, 'VEC4': 4}
# --flatten: найбільше відхилення зовнішніх вершин межових трикутників від їхньої площини (одиниці моделі).
FLAT_FIT = 0.005


def read_glb(path):
    data = open(path, 'rb').read()
    json_len = struct.unpack_from('<I', data, 12)[0]
    gltf = json.loads(data[20:20 + json_len])
    bin_off = 20 + json_len
    bin_len = struct.unpack_from('<I', data, bin_off)[0]
    return gltf, data[bin_off + 8:bin_off + 8 + bin_len]


def write_glb(path, gltf, binary):
    text = json.dumps(gltf, separators=(',', ':'), ensure_ascii=False).encode()
    text += b' ' * (-len(text) % 4)
    binary += b'\0' * (-len(binary) % 4)
    body = struct.pack('<II', len(text), 0x4E4F534A) + text + struct.pack('<II', len(binary), 0x004E4942) + binary
    open(path, 'wb').write(struct.pack('<III', 0x46546C67, 2, 12 + len(body)) + body)


def view_bytes(gltf, binary, view_index):
    view = gltf['bufferViews'][view_index]
    start = view.get('byteOffset', 0)
    return binary[start:start + view['byteLength']]


def accessor(gltf, binary, index):
    a = gltf['accessors'][index]
    view = gltf['bufferViews'][a['bufferView']]
    assert 'byteStride' not in view, 'interleaved buffers are not supported'
    dtype = COMPONENT[a['componentType']]
    width = WIDTH[a['type']]
    start = view.get('byteOffset', 0) + a.get('byteOffset', 0)
    raw = binary[start:start + a['count'] * width * np.dtype(dtype).itemsize]
    return np.frombuffer(raw, dtype=dtype).reshape(a['count'], width).copy()


def texture(gltf, binary, path):
    image = gltf['images'][0]
    if 'bufferView' in image:
        raw = view_bytes(gltf, binary, image['bufferView'])
    else:
        raw = open(str(path).rsplit('/', 1)[0] + '/' + image['uri'], 'rb').read()
    return np.asarray(Image.open(io.BytesIO(raw)).convert('RGB')).astype(np.float32)


def pick_uv(uvs, tex):
    """UV прибраної вершини, навколо якої колір найоднорідніший і близький до типового (медіанного) для виступів.

    Окіл — 1/16 текстури завширшки й не біля краю: інакше на дрібних mip-рівнях підмішається сусідній острів атласу.
    """
    h, w, _ = tex.shape
    px = np.clip((uvs * [w, h]).astype(int), 0, [w - 1, h - 1])
    colors = tex[px[:, 1], px[:, 0]]
    median = np.median(colors, axis=0)
    r = max(4, w // 32)
    px = px[(px[:, 0] >= r) & (px[:, 0] < w - r) & (px[:, 1] >= r) & (px[:, 1] < h - r)]
    scores = []
    for x, y in px:
        patch = tex[y - r:y + r + 1, x - r:x + r + 1].reshape(-1, 3)
        scores.append(patch.std(axis=0).sum() + np.abs(patch.mean(axis=0) - median).sum())
    x, y = px[int(np.argmin(scores))]
    return np.array([(x + 0.5) / w, (y + 0.5) / h], np.float32)


def box_mesh(box, uv):
    """Чотири стінки й верх коробки: 20 вершин, 10 трикутників, лицем назовні (проти годинникової ззовні)."""
    x0, x1, y0, y1, z0, z1 = box
    sides = [
        ((1, 0, 0), [(x1, y0, z1), (x1, y0, z0), (x1, y1, z0), (x1, y1, z1)]),
        ((-1, 0, 0), [(x0, y0, z0), (x0, y0, z1), (x0, y1, z1), (x0, y1, z0)]),
        ((0, 0, 1), [(x0, y0, z1), (x1, y0, z1), (x1, y1, z1), (x0, y1, z1)]),
        ((0, 0, -1), [(x1, y0, z0), (x0, y0, z0), (x0, y1, z0), (x1, y1, z0)]),
        ((0, 1, 0), [(x0, y1, z1), (x1, y1, z1), (x1, y1, z0), (x0, y1, z0)]),
    ]
    pos, nrm, tri = [], [], []
    for normal, quad in sides:
        base = len(pos)
        a, b, c = (np.array(quad[i]) for i in range(3))
        order = [0, 1, 2, 3] if np.dot(np.cross(b - a, c - a), normal) > 0 else [0, 3, 2, 1]
        pos += [quad[i] for i in order]
        nrm += [normal] * 4
        tri += [(base, base + 1, base + 2), (base, base + 2, base + 3)]
    count = len(pos)
    return (np.array(pos, np.float32), np.array(nrm, np.float32),
            np.tile(np.asarray(uv, np.float32), (count, 1)), np.array(tri, np.int64))


def main():
    path = sys.argv[1]
    boxes = [tuple(map(float, a.split('=', 1)[1].split(','))) for a in sys.argv[2:] if a.startswith('--box=')]
    uv_arg = [a.split('=', 1)[1] for a in sys.argv[2:] if a.startswith('--uv=')]
    dry = '--dry' in sys.argv
    flatten = '--flatten' in sys.argv
    assert boxes and all(len(b) == 6 for b in boxes), 'need --box=x0,x1,y0,y1,z0,z1'

    gltf, binary = read_glb(path)
    assert len(gltf['meshes']) == 1 and len(gltf['meshes'][0]['primitives']) == 1, 'one mesh, one primitive'
    prim = gltf['meshes'][0]['primitives'][0]
    attrs = prim['attributes']
    assert set(attrs) == {'POSITION', 'NORMAL', 'TEXCOORD_0'}, f'unsupported attributes {sorted(attrs)}'
    pos = accessor(gltf, binary, attrs['POSITION'])
    nrm = accessor(gltf, binary, attrs['NORMAL'])
    uv = accessor(gltf, binary, attrs['TEXCOORD_0'])
    faces = accessor(gltf, binary, prim['indices']).reshape(-1, 3).astype(np.int64)

    keep = np.ones(len(faces), bool)
    removed_vertices = []
    for box in boxes:
        x0, x1, y0, y1, z0, z1 = box
        inside = ((pos[:, 0] >= x0) & (pos[:, 0] <= x1) & (pos[:, 1] >= y0) & (pos[:, 1] <= y1)
                  & (pos[:, 2] >= z0) & (pos[:, 2] <= z1))
        full = inside[faces].all(axis=1) & keep
        partial = inside[faces].any(axis=1) & ~inside[faces].all(axis=1)
        # Межові трикутники лишаються: вершини всередині мають бути на даху, а не на стінці виступу, інакше
        # трикутник стирчатиме з коробки. rise — на скільки межовий трикутник здіймається над своїми зовнішніми вершинами.
        ys, ins = pos[faces[partial]][:, :, 1], inside[faces[partial]]
        rise = max((np.where(ins, ys, -np.inf).max(axis=1) - np.where(ins, -np.inf, ys).max(axis=1)).max(initial=0), 0)
        note = ''
        if flatten and partial.any():
            # --flatten: внутрішні вершини межових трикутників — униз (по y) на площину через їхні зовнішні вершини.
            inner = np.unique(faces[partial][ins])
            outer = np.unique(faces[partial][~ins])
            ox, oy, oz = pos[outer].T
            (a, b, c), *_ = np.linalg.lstsq(np.c_[ox, oz, np.ones_like(ox)], oy, rcond=None)
            fit = np.abs(ox * a + oz * b + c - oy).max()
            plane = pos[inner, 0] * a + pos[inner, 2] * b + c
            drop = pos[inner, 1] - plane
            lowered = drop > 0
            if fit > FLAT_FIT:
                # Зовнішні вершини не на одній площині: у коробку зачепило чуже (стіну, карниз) — краще звузити коробку.
                note = f', NOT flattened: outer vertices off plane by {fit:.3f}'
            else:
                pos[inner[lowered], 1] = plane[lowered]
                note = f', flatten {lowered.sum()} verts by up to {drop.max(initial=0):.3f} (plane fit {fit:.4f})'
        print(f'  box {np.round(box, 3).tolist()}: remove {full.sum()} tris, border {partial.sum()} (rise {rise:.3f}){note}')
        keep &= ~full
        removed_vertices.extend(np.unique(faces[full]).tolist())

    if uv_arg:
        box_uv = np.array(list(map(float, uv_arg[0].split(','))), np.float32)
    else:
        box_uv = pick_uv(uv[np.unique(removed_vertices)], texture(gltf, binary, path))
    print(f'  box uv {np.round(box_uv, 4).tolist()}')

    faces = faces[keep]
    used = np.unique(faces)
    remap = np.full(len(pos), -1, np.int64)
    remap[used] = np.arange(len(used))
    pos, nrm, uv, faces = pos[used], nrm[used], uv[used], remap[faces]
    for box in boxes:
        bp, bn, bu, bt = box_mesh(box, box_uv)
        faces = np.vstack([faces, bt + len(pos)])
        pos, nrm, uv = np.vstack([pos, bp]), np.vstack([nrm, bn]), np.vstack([uv, bu])
    print(f'{path}: {len(keep)} -> {len(faces)} tris, {len(used) + 20 * len(boxes)} verts')
    if dry:
        return

    index_type = 5123 if len(pos) < 65536 else 5125
    new_data = {
        attrs['POSITION']: pos.astype(np.float32).tobytes(),
        attrs['NORMAL']: nrm.astype(np.float32).tobytes(),
        attrs['TEXCOORD_0']: uv.astype(np.float32).tobytes(),
        prim['indices']: faces.reshape(-1).astype(COMPONENT[index_type]).tobytes(),
    }
    gltf['accessors'][attrs['POSITION']].update(min=pos.min(axis=0).tolist(), max=pos.max(axis=0).tolist())
    for index in (attrs['POSITION'], attrs['NORMAL'], attrs['TEXCOORD_0']):
        gltf['accessors'][index]['count'] = len(pos)
    gltf['accessors'][prim['indices']].update(count=faces.size, componentType=index_type)
    by_view = {gltf['accessors'][i]['bufferView']: raw for i, raw in new_data.items()}
    for i in new_data:
        assert gltf['accessors'][i].get('byteOffset', 0) == 0, 'shared buffer views are not supported'
    out = bytearray()
    for view_index, view in enumerate(gltf['bufferViews']):
        raw = by_view.get(view_index, view_bytes(gltf, binary, view_index))
        out += b'\0' * (-len(out) % 4)
        view['byteOffset'] = len(out)
        view['byteLength'] = len(raw)
        out += raw
    gltf['buffers'][0]['byteLength'] = len(out)
    write_glb(path, gltf, bytes(out))


if __name__ == '__main__':
    main()
