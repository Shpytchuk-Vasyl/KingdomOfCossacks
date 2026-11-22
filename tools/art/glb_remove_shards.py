"""Прибирає відірвані уламки (окремі шматки з ≤ N трикутників) вище ymin: трикутник стискається в точку.

Розмір буферів не міняється, решта файлу — байт у байт. python remove_shards.py file.glb --ymin=0.45 [--max=3] [--dry]
"""
import json
import struct
import sys
import numpy as np
import trimesh

COMPONENT = {5121: np.uint8, 5123: np.uint16, 5125: np.uint32, 5126: np.float32}
WIDTH = {'SCALAR': 1, 'VEC2': 2, 'VEC3': 3, 'VEC4': 4}


def accessor(data, gltf, bin_off, idx):
    a = gltf['accessors'][idx]
    view = gltf['bufferViews'][a['bufferView']]
    dtype = COMPONENT[a['componentType']]
    n = WIDTH[a['type']]
    start = bin_off + view.get('byteOffset', 0) + a.get('byteOffset', 0)
    size = a['count'] * n * np.dtype(dtype).itemsize
    return np.frombuffer(bytes(data[start:start + size]), dtype=dtype).reshape(a['count'], n).copy(), start, dtype


path = sys.argv[1]
ymin, max_faces, dry = 0.45, 3, '--dry' in sys.argv
for arg in sys.argv[2:]:
    if arg.startswith('--ymin='):
        ymin = float(arg.split('=')[1])
    if arg.startswith('--max='):
        max_faces = int(arg.split('=')[1])
data = bytearray(open(path, 'rb').read())
json_len = struct.unpack_from('<I', data, 12)[0]
gltf = json.loads(data[20:20 + json_len])
bin_off = 20 + json_len + 8
prim = gltf['meshes'][0]['primitives'][0]
pos, _, _ = accessor(data, gltf, bin_off, prim['attributes']['POSITION'])
idx, idx_start, idx_dtype = accessor(data, gltf, bin_off, prim['indices'])
faces = idx.reshape(-1, 3).astype(np.int64)
m = trimesh.Trimesh(pos.astype(np.float64), faces, process=False)
m.merge_vertices(merge_tex=True, merge_norm=True)
labels = trimesh.graph.connected_component_labels(m.face_adjacency, node_count=len(faces))
removed = []
for c in np.unique(labels):
    fs = np.where(labels == c)[0]
    centre = pos[faces[fs]].reshape(-1, 3).mean(axis=0)
    if len(fs) <= max_faces and centre[1] > ymin:
        print(f'  shard {len(fs)} faces {fs.tolist()} centre={np.round(centre, 3)}')
        removed.extend(fs.tolist())
print(f'{path}: removing {len(removed)} faces')
if not dry and removed:
    faces[removed] = faces[removed][:, :1]
    raw = faces.astype(idx_dtype).tobytes()
    data[idx_start:idx_start + len(raw)] = raw
    open(path, 'wb').write(data)
