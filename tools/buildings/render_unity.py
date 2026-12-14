"""Render a .mimesh the way the Unity camera and BuildingAtlas shader would (Unity frame, left-handed, y up)."""
import numpy as np, mimesh
from PIL import Image
PITCH=40.4208
def cam(yaw):
    p=np.radians(PITCH); y=np.radians(yaw)
    fwd=np.array([np.sin(y)*np.cos(p), -np.sin(p), np.cos(y)*np.cos(p)])
    right=np.array([np.cos(y),0,-np.sin(y)]); up=np.array([np.sin(y)*np.sin(p), np.cos(p), np.cos(y)*np.sin(p)])
    return right,up,fwd
def render(path, atlas, yaw=45, px_per_unit=90.51, size=(256,320), ground=0.0):
    m=mimesh.read(path); r,u,f=cam(yaw); H,W=atlas.shape[:2]
    V=m['P']; X=V@r*px_per_unit+size[0]/2; Y=size[1]*0.72-V@u*px_per_unit; Z=V@f
    img=np.zeros((size[1],size[0],4),np.float32); zb=np.full((size[1],size[0]),np.inf)
    L=np.array([-0.4,0.75,-0.5]); L/=np.linalg.norm(L)
    for t in m['I']:
        xs=X[t]; ys=Y[t]
        x0,x1=int(max(0,np.floor(xs.min()))),int(min(size[0]-1,np.ceil(xs.max()))); y0,y1=int(max(0,np.floor(ys.min()))),int(min(size[1]-1,np.ceil(ys.max())))
        if x1<x0 or y1<y0: continue
        gx,gy=np.meshgrid(np.arange(x0,x1+1)+0.5,np.arange(y0,y1+1)+0.5)
        d=(ys[1]-ys[2])*(xs[0]-xs[2])+(xs[2]-xs[1])*(ys[0]-ys[2])
        if abs(d)<1e-12: continue
        w0=((ys[1]-ys[2])*(gx-xs[2])+(xs[2]-xs[1])*(gy-ys[2]))/d; w1=((ys[2]-ys[0])*(gx-xs[2])+(xs[0]-xs[2])*(gy-ys[2]))/d; w2=1-w0-w1
        ins=(w0>=0)&(w1>=0)&(w2>=0)
        if not ins.any(): continue
        z=w0*Z[t[0]]+w1*Z[t[1]]+w2*Z[t[2]]; sub=zb[y0:y1+1,x0:x1+1]; ok=ins&(z<sub)
        if not ok.any(): continue
        uv=w0[...,None]*m['U'][t[0]]+w1[...,None]*m['U'][t[1]]+w2[...,None]*m['U'][t[2]]; R=m['rect'][t[0]]
        au=R[0]+(uv[...,0]-np.floor(uv[...,0]))*R[2]; av=R[1]+(uv[...,1]-np.floor(uv[...,1]))*R[3]
        tex=atlas[np.clip(H-1-np.floor(av*H).astype(int),0,H-1), np.clip(np.floor(au*W).astype(int),0,W-1)].astype(np.float32)
        n=m['N'][t[0]]; n=n*(-1 if n@f>0 else 1)
        sh=0.62+0.45*max(0,n@L)
        col=tex[...,:3]*(m['C'][t[0],:3]/255.0)*sh
        reg=img[y0:y1+1,x0:x1+1]; reg[ok,:3]=col[ok]; reg[ok,3]=255; sub[ok]=z[ok]
    return Image.fromarray(np.clip(img,0,255).astype(np.uint8))
