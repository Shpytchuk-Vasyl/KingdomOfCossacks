import json,struct,sys
def load(p):
    b=open(p,'rb').read()
    l=struct.unpack('<I',b[12:16])[0]
    j=json.loads(b[20:20+l]); rest=b[20+l:]
    return j,rest
def save(p,j,rest):
    s=json.dumps(j,separators=(',',':')).encode()
    s+=b' '*((4-len(s)%4)%4)
    body=struct.pack('<II',len(s),0x4E4F534A)+s+rest
    open(p,'wb').write(struct.pack('<III',0x46546C67,2,12+len(body))+body)
def info(p):
    j,_=load(p)
    tris=sum(j['accessors'][pr['indices']]['count']//3 for m in j['meshes'] for pr in m['primitives'])
    anims=[(a.get('name'),round(max(j['accessors'][s['input']]['max'][0] for s in a['samplers']),2)) for a in j.get('animations',[])]
    print(p.split('/')[-1],'tris',tris,'skins',[len(s['joints']) for s in j.get('skins',[])],'anims',anims,'imgs',[i.get('mimeType') for i in j.get('images',[])])
if __name__=='__main__':
    for p in sys.argv[1:]: info(p)
