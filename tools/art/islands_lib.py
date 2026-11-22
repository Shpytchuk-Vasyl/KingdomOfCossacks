import json,struct
CT={5120:'b',5121:'B',5122:'h',5123:'H',5125:'I',5126:'f'}; NC={'SCALAR':1,'VEC2':2,'VEC3':3,'VEC4':4,'MAT4':16}
def load(p):
    b=open(p,'rb').read(); clen=struct.unpack('<I',b[12:16])[0]; j=json.loads(b[20:20+clen])
    o=20+clen; blen=struct.unpack('<I',b[o:o+4])[0]; return j,b[o+8:o+8+blen]
def acc(j,bin,i):
    a=j['accessors'][i]; bv=j['bufferViews'][a['bufferView']]; n=NC[a['type']]; c=CT[a['componentType']]
    sz=struct.calcsize(c); stride=bv.get('byteStride',sz*n); off=bv.get('byteOffset',0)+a.get('byteOffset',0)
    return [struct.unpack_from('<'+c*n,bin,off+k*stride) for k in range(a['count'])]
