"""Build the shared atlas and write one .mimesh per model (Unity frame), plus a catalog.
Unity frame: X = -y, Y = z (up), Z = -x. A plain rotation (no mirror): it reproduces the art exactly, whose
renderer puts +x-y to the right of the screen. The art's view 1 is the camera's first preset view (yaw 45),
and views 2-4 follow the camera's quarter turns. Windings are reversed so outward faces are clockwise
(Unity's front face)."""
import sys, glob, pickle, json, struct, os, io, gzip, numpy as np
from PIL import Image
sys.path.insert(0,os.path.dirname(os.path.abspath(__file__)))
# Step 2:  python export.py <folder of .pkl from batch.py> <output folder>
SRC=sys.argv[1] if len(sys.argv)>1 else 'reduced'; OUT=sys.argv[2] if len(sys.argv)>2 else 'unity'
MAGIC=b'MIM2'; VERSION=2
def build_atlas(textures):
    """textures: {hash: PIL}. Each texture sits in a slot twice its size, wrapped into the margin,
    so the shader can repeat it inside its slot with mipmaps and point sampling."""
    items=sorted(textures.items(), key=lambda kv:(-kv[1].size[1],-kv[1].size[0],kv[0]))
    items.append(('white', Image.new('RGBA',(8,8),(255,255,255,255))))
    W=1024; x=y=0; shelf=0; place={}
    for h,im in items:
        w,hh=im.size; sw,sh=2*w,2*hh
        if x+sw>W: x=0; y+=shelf; shelf=0
        place[h]=(x,y,sw,sh); x+=sw; shelf=max(shelf,sh)
    H=1<<int(np.ceil(np.log2(y+shelf)))
    A=np.zeros((H,W,4),np.uint8); rects={}
    for h,im in items:
        x0,y0,sw,sh=place[h]; a=np.asarray(im.convert('RGBA')); w,hh=im.size
        A[y0:y0+sh,x0:x0+sw]=np.tile(a,(3,3,1))[hh//2:hh//2+sh, w//2:w//2+sw]   # texture centred, wrapped margins
        ix,iy=x0+w//2, y0+hh//2                                                    # inner texture's top-left (PNG rows)
        rects[h]=(ix/W, (H-(iy+hh))/H, w/W, hh/H)                                 # Unity UV: origin bottom-left
    return Image.fromarray(A), rects
def to_unity(T): return np.stack([-T[...,1],T[...,2],-T[...,0]],-1)
def export_model(d, rects, path):
    pos=[];nrm=[];uv=[];rect=[];col=[]
    for p in d['prims']:
        T=p['pos']; n=np.cross(T[:,1]-T[:,0],T[:,2]-T[:,0]); n/=np.maximum(np.linalg.norm(n,axis=1,keepdims=True),1e-12)
        Tu=to_unity(T)[:,[0,2,1]]; nu=to_unity(n)  # rotation keeps the normal; reversed winding makes it Unity's front
        k=len(T)
        pos.append(Tu.reshape(-1,3)); nrm.append(np.repeat(nu,3,0))
        if p['texhash'] is not None and p['uv'] is not None:
            u=p['uv'][:,[0,2,1]].reshape(-1,2).copy(); u[:,1]=1-u[:,1]; uv.append(u); r=rects[p['texhash']]
        else:
            uv.append(np.zeros((k*3,2))); r=rects['white']
        rect.append(np.tile(np.array(r),(k*3,1)))
        if p['color'] is not None: c=p['color'][:,[0,2,1]].reshape(-1,4)
        else:
            f=p.get('factor') if p['texhash'] is None else None
            c=np.tile(np.array(f if f else [1,1,1,1]),(k*3,1))
        col.append(np.clip(np.round(c*255),0,255).astype(np.uint8))
    P=np.concatenate(pos).astype(np.float32); N=np.concatenate(nrm).astype(np.float32); U=np.concatenate(uv).astype(np.float32)
    R=np.concatenate(rect).astype(np.float32); C=np.concatenate(col)
    # per-vertex texture slot index into a small table instead of four floats
    slots,S=np.unique(R,axis=0,return_inverse=True); S=S.ravel().astype(np.uint16)
    Nq=np.zeros((len(N),4),np.int8); Nq[:,:3]=np.clip(np.round(N*127),-127,127)
    key=np.concatenate([np.round(P,5),Nq[:,:3].astype(np.float32),np.round(U,5),S[:,None].astype(np.float32),C.astype(np.float32)],1)
    _,first,inv=np.unique(key,axis=0,return_index=True,return_inverse=True); inv=inv.ravel()
    P,Nq,U,S,C=P[first],Nq[first],U[first],S[first],C[first]; I=inv.astype(np.uint32)
    fmt=16 if len(P)<=65535 else 32
    bmin=P.min(0); bmax=P.max(0)
    body=io.BytesIO()
    body.write(MAGIC); body.write(struct.pack('<IIIII',VERSION,len(P),len(I),fmt,len(slots)))
    body.write(struct.pack('<6f',*bmin,*bmax)); body.write(slots.astype(np.float32).tobytes())
    for arr in (P,Nq,U,S,C): body.write(np.ascontiguousarray(arr).tobytes())
    body.write(I.astype(np.uint16 if fmt==16 else np.uint32).tobytes())
    with open(path,'wb') as fh, gzip.GzipFile(fileobj=fh,mode='wb',compresslevel=9,mtime=0,filename='') as f: f.write(body.getvalue())
    return len(P),len(I)//3,bmin,bmax
def category(name):
    return {'res':'residential','apt':'apartment','civ':'civic','ind':'industrial','agr':'agriculture','tree':'vegetation','def':'defence','com':'commerce','ship':'ship'}[name.split('_')[0]]
if __name__=='__main__':
    os.makedirs(OUT+'/Models',exist_ok=True)
    models=[pickle.load(open(f,'rb')) for f in sorted(glob.glob(SRC+'/*.pkl'))]
    textures={}
    for d in models: textures.update(d['textures'])
    atlas,rects=build_atlas(textures); atlas.save(OUT+'/BuildingAtlas.png')
    print('atlas',atlas.size,'textures',len(textures))
    cat=[]
    for d in models:
        v,t,bmin,bmax=export_model(d,rects,f"{OUT}/Models/{d['name']}.mimesh")
        ext=bmax-bmin; fp=int(max(1,round(max(ext[0],ext[2]))))
        cat.append(dict(id=d['name'],category=category(d['name']),footprint=fp,triangles=t,vertices=v,trianglesOriginal=d['before'],source=d['rel'],
                        boundsMin=[round(float(x),4) for x in bmin],boundsMax=[round(float(x),4) for x in bmax]))
    json.dump(dict(version=1,atlas='BuildingAtlas.png',
                   frame='Unity: y up, origin at the footprint centre on the ground. Source z-up (x,y,z) -> Unity (-y, z, -x).',
                   views={'0':'art view_1','1':'art view_4','2':'art view_3','3':'art view_2'},
                   budgetPerTile={'default':4000,'agr_field':10500},models=cat),open(OUT+'/catalog.json','w'),indent=1)
    print('models',len(cat),'triangles',sum(c['triangles'] for c in cat),'was',sum(c['trianglesOriginal'] for c in cat))
