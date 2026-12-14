import numpy as np, shapely
from shapely.geometry import Polygon, MultiPolygon
from shapely.ops import unary_union
import mapbox_earcut as earcut
def merge_plane(G, n):
    """G: (T,3,3) coplanar triangles with normal n -> fewer triangles covering exactly the same area (same facing)."""
    u=np.cross(n,[0,0,1] if abs(n[2])<.9 else [1,0,0]); u/=np.linalg.norm(u); v=np.cross(n,u)
    o=G[0,0]; d0=np.einsum('ij,j->i',G[:,0]-o,n).mean()
    q=np.stack([(G-o)@u,(G-o)@v],-1)
    polys=[Polygon(t) for t in q if Polygon(t).area>1e-12]
    if not polys: return G
    U=unary_union([p.buffer(0) for p in polys]).simplify(1e-7,preserve_topology=True)
    geoms=U.geoms if isinstance(U,MultiPolygon) else [U]
    out=[]
    for g in geoms:
        if g.is_empty or g.area<1e-12: continue
        rings=[np.asarray(g.exterior.coords)[:-1]]+[np.asarray(r.coords)[:-1] for r in g.interiors]
        verts=np.concatenate(rings); ends=np.cumsum([len(r) for r in rings]).astype(np.uint32)
        idx=earcut.triangulate_float64(verts,ends).reshape(-1,3)
        P3=o+verts[:,0:1]*u+verts[:,1:2]*v+d0*n
        tris=P3[idx]
        nn=np.cross(tris[:,1]-tris[:,0],tris[:,2]-tris[:,0]); flip=(nn@n)<0; tris[flip]=tris[flip][:,[0,2,1]]
        out.append(tris)
    if not out: return G
    R=np.concatenate(out)
    a0=(np.linalg.norm(np.cross(G[:,1]-G[:,0],G[:,2]-G[:,0]),axis=1)/2).sum()
    a1=(np.linalg.norm(np.cross(R[:,1]-R[:,0],R[:,2]-R[:,0]),axis=1)/2).sum()
    # overlapping input triangles make the union smaller; that's fine (same coverage). Never larger.
    if a1>a0*1.0001+1e-9 or len(R)>=len(G): return G
    return R
