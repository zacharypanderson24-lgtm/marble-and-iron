import numpy as np, io, hashlib
from pygltflib import GLTF2
from PIL import Image
CT={5126:np.float32,5125:np.uint32,5123:np.uint16,5121:np.uint8}
NC={'SCALAR':1,'VEC2':2,'VEC3':3,'VEC4':4}
def acc(g,blob,i):
    a=g.accessors[i]; bv=g.bufferViews[a.bufferView]; o=(bv.byteOffset or 0)+(a.byteOffset or 0)
    n=NC[a.type]; dt=CT[a.componentType]; stride=bv.byteStride
    if stride and stride!=n*np.dtype(dt).itemsize:
        raw=np.frombuffer(blob,np.uint8,a.count*stride,o).reshape(a.count,stride)[:,:n*np.dtype(dt).itemsize]
        arr=raw.copy().view(dt).reshape(a.count,n)
    else: arr=np.frombuffer(blob,dt,a.count*n,o).reshape(a.count,n).copy()
    if a.normalized and dt!=np.float32: arr=arr.astype(np.float32)/np.iinfo(dt).max
    return arr
def load(path):
    """-> list of dict(name, pos (T,3,3), uv (T,3,2) or None, color (T,3,4) or None, tex PIL or None, texhash)"""
    g=GLTF2().load(path); blob=g.binary_blob(); out=[]
    imgs=[]
    for im in g.images or []:
        bv=g.bufferViews[im.bufferView]; o=bv.byteOffset or 0; pil=Image.open(io.BytesIO(blob[o:o+bv.byteLength])).convert('RGBA'); imgs.append(pil)
    def world(ni,M,acc_):
        n=g.nodes[ni]; L=np.eye(4)
        if n.matrix: L=np.array(n.matrix).reshape(4,4).T
        else:
            if n.scale: L=np.diag(list(n.scale)+[1])@L
            # rotation/translation rarely used here
            if n.translation: T=np.eye(4); T[:3,3]=n.translation; L=T@L
            if n.rotation: raise RuntimeError('rotation node')
        W=M@L
        if n.mesh is not None: acc_.append((n.mesh,W))
        for c in n.children or []: world(c,W,acc_)
    items=[]
    for r in g.scenes[g.scene or 0].nodes: world(r,np.eye(4),items)
    for mi,W in items:
        for p in g.meshes[mi].primitives:
            P=acc(g,blob,p.attributes.POSITION).astype(np.float64); P=P@W[:3,:3].T+W[:3,3]
            idx=acc(g,blob,p.indices).ravel() if p.indices is not None else np.arange(len(P))
            uv=acc(g,blob,p.attributes.TEXCOORD_0).astype(np.float64) if p.attributes.TEXCOORD_0 is not None else None
            col=acc(g,blob,p.attributes.COLOR_0).astype(np.float64) if p.attributes.COLOR_0 is not None else None
            if col is not None and col.max()>1.5: col=col/255.
            if col is not None and col.shape[1]==3: col=np.hstack([col,np.ones((len(col),1))])
            mat=g.materials[p.material] if p.material is not None else None
            tex=None; name=mat.name if mat else 'none'; factor=None
            if mat:
                pb=mat.pbrMetallicRoughness; factor=pb.baseColorFactor
                if pb.baseColorTexture is not None: tex=imgs[g.textures[pb.baseColorTexture.index].source]
            I=idx.reshape(-1,3)
            out.append(dict(name=name,pos=P[I],uv=uv[I] if uv is not None else None,color=col[I] if col is not None else None,tex=tex,factor=factor,
                            texhash=hashlib.md5(tex.tobytes()).hexdigest()[:12] if tex else None))
    return out
