"""Розвертає кліп навколо вертикалі: обертання кістки Hips у кожному ключі множиться на поворот навколо Y.

Tripo деякі кліпи (як lift_heavy) зробив з тілом, повернутим відносно решти кліпів, і житель на роботі
дивився вбік. Кут за замовчуванням — щоб середній поворот стегон у кліпі став як у idle.
Розмір буферів не міняється, решта файлу — байт у байт.

python -E -P tools/art/glb_turn_clip.py file.glb lift_heavy [--degrees=-83] [--dry]
"""
import json
import math
import struct
import sys
import numpy as np


def load(data):
    json_len = struct.unpack_from('<I', data, 12)[0]
    return json.loads(data[20:20 + json_len]), 20 + json_len + 8


def accessor_range(gltf, bin_off, idx):
    a = gltf['accessors'][idx]
    assert a['componentType'] == 5126, 'лише float32'
    view = gltf['bufferViews'][a['bufferView']]
    assert view.get('byteStride', 0) in (0, 16 if a['type'] == 'VEC4' else 4), 'щільні дані'
    width = {'SCALAR': 1, 'VEC4': 4}[a['type']]
    start = bin_off + view.get('byteOffset', 0) + a.get('byteOffset', 0)
    return start, a['count'], width


def read(data, rng):
    start, count, width = rng
    return np.frombuffer(bytes(data[start:start + count * width * 4]), dtype=np.float32).reshape(count, width).copy()


def yaw(q):
    x, y, z, w = q
    return math.degrees(math.atan2(2 * (x * z + w * y), 1 - 2 * (x * x + y * y)))


def hips_rotation(gltf, bin_off, data, clip):
    hips = next(i for i, n in enumerate(gltf['nodes']) if n.get('name', '').endswith('Hips'))
    anim = next(a for a in gltf['animations'] if a['name'] == clip)
    channel = next(c for c in anim['channels'] if c['target']['node'] == hips and c['target']['path'] == 'rotation')
    return accessor_range(gltf, bin_off, anim['samplers'][channel['sampler']]['output'])


def mean_yaw(quats):
    angles = [math.radians(yaw(q)) for q in quats]
    return math.degrees(math.atan2(sum(map(math.sin, angles)), sum(map(math.cos, angles))))


def qmul(a, b):
    ax, ay, az, aw = a
    bx, by, bz, bw = b
    return np.array([
        aw * bx + ax * bw + ay * bz - az * by,
        aw * by - ax * bz + ay * bw + az * bx,
        aw * bz + ax * by - ay * bx + az * bw,
        aw * bw - ax * bx - ay * by - az * bz,
    ], dtype=np.float32)


sys.stdout.reconfigure(encoding="utf-8")
path, clip = sys.argv[1], sys.argv[2]
degrees = None
for arg in sys.argv[3:]:
    if arg.startswith('--degrees='):
        degrees = float(arg.split('=')[1])
data = bytearray(open(path, 'rb').read())
gltf, bin_off = load(data)
rng = hips_rotation(gltf, bin_off, data, clip)
quats = read(data, rng)
reference = mean_yaw(read(data, hips_rotation(gltf, bin_off, data, 'idle')))
before = mean_yaw(quats)
if degrees is None:
    degrees = reference - before
half = math.radians(degrees) / 2
turn = (0.0, math.sin(half), 0.0, math.cos(half))
turned = np.array([qmul(turn, q) for q in quats], dtype=np.float32)
print(f'{clip}: стегна {before:.0f}° → {mean_yaw(turned):.0f}° (idle {reference:.0f}°), поворот {degrees:.0f}°')
if '--dry' not in sys.argv:
    data[rng[0]:rng[0] + turned.nbytes] = turned.tobytes()
    open(path, 'wb').write(data)
