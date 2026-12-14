import numpy as np, trimesh as tm, math, random
from PIL import Image,ImageDraw
from pathlib import Path
from numba import njit
MATDIR=Path(__file__).parent/'materials'  # build_public.py points civic buildings at materials_civic (forum clay)
P=Path(__file__).parent; rng=random.Random(18); meshes=[]
def rgb(h):return tuple(bytes.fromhex(h))
def add(m,c):
 m.visual.face_colors=(*rgb(c),255);meshes.append(m);return m
def box(x,y,z,a,b,h,c):
 m=tm.creation.box(extents=(a,b,h));m.apply_translation((x,y,z));return add(m,c)
def cyl(x,y,z,r,h,c,r2=None):
 m=tm.creation.cylinder(radius=r,height=h,sections=10);m.apply_translation((x,y,z));return add(m,c)
def rock(x,y,z,a,b,c):
 m=tm.creation.icosphere(subdivisions=1,radius=1);m.apply_scale((a,a,b));m.apply_translation((x,y,z));return add(m,c)
# units are tile widths. actual camera scale yields 90.51 px per world unit.
stone=['C89E7B','DEAE82','ECBC90','D3A57E']; roof=['B7411F','D35628','E26632','C74C25']; wall='F2C59D'
@njit
def raster(p,f,w,h):
 depth=np.full((h,w),-1e10); ids=np.full((h,w),-1,np.int32); uv=np.zeros((h,w,2))
 for i in range(len(f)):
  a,b,c=p[f[i,0]],p[f[i,1]],p[f[i,2]]; den=(b[1]-c[1])*(a[0]-c[0])+(c[0]-b[0])*(a[1]-c[1])
  if abs(den)<1e-9:continue
  for y in range(max(0,int(min(a[1],b[1],c[1]))),min(h,int(max(a[1],b[1],c[1]))+1)):
   for x in range(max(0,int(min(a[0],b[0],c[0]))),min(w,int(max(a[0],b[0],c[0]))+1)):
    u=((b[1]-c[1])*(x+.5-c[0])+(c[0]-b[0])*(y+.5-c[1]))/den;v=((c[1]-a[1])*(x+.5-c[0])+(a[0]-c[0])*(y+.5-c[1]))/den;t=1-u-v
    if min(u,v,t)<-1e-8:continue
    d=u*a[2]+v*b[2]+t*c[2]
    if d>depth[y,x]:depth[y,x]=d;ids[y,x]=i;uv[y,x,0]=u;uv[y,x,1]=v
 return depth,ids,uv

def render(P,meshes,height=380,N=3,model_name="forum_textured.glb"):
 width=128*N; anchor=height-41.5*N; ground_top=height-83*N
 V=[];F=[];C=[];n=0
 for m in meshes:
  V.extend(m.vertices);F.extend(m.faces+n);C.extend(m.visual.face_colors[:,:3]);n+=len(m.vertices)
 V=np.array(V);F=np.array(F);C=np.array(C)
 from trimesh.visual.texture import TextureVisuals
 from trimesh.visual.material import PBRMaterial
 names=['plaster','clay','trim','wood','foliage','flower','recess','metal','limestone','marble','mosaic_red','mosaic_gold','mosaic_dark','mosaic_blue','garden_grass','bronze','soil','furrow','wheat_green','wheat_gold','straw','iron']
 tex=[Image.open(MATDIR/f'{n}.png').convert('RGB') for n in names]
 center=V[F].mean(axis=1); norm=np.cross(V[F[:,1]]-V[F[:,0]],V[F[:,2]]-V[F[:,0]]);norm/=np.maximum(np.linalg.norm(norm,axis=1)[:,None],1e-8)
 material=np.full(len(F),2,int)
 for i,(r,g,b) in enumerate(C):
  c=tuple(map(int,(r,g,b)));z=center[i,2]
  if bytes(c).hex().upper() in ['91704D','68462D','7F9242','D8B35C','B99452','4A4540']:m=16+['91704D','68462D','7F9242','D8B35C','B99452','4A4540'].index(bytes(c).hex().upper())
  elif c in [rgb(k) for k in ['FFF4DE','8B4436','C49A50','454D59','487D86','567343']]:m=9+['FFF4DE','8B4436','C49A50','454D59','487D86','567343'].index(bytes(c).hex().upper())
  elif c in [rgb(k) for k in ['82643D','695238','C7A76A']]:m=15
  elif c==rgb('F2C59D'): m=0
  elif c in [rgb(k) for k in ['43600D','60712C','99AA0C','587638']]:m=4
  elif c in [rgb(k) for k in ['B94F69','D56D72','EF92A4']]:m=5
  elif c==rgb('371D0F'):m=6
  elif c==rgb('F19C62'):m=7
  elif c in [rgb(k) for k in ['92765D','7F3A13','AC541C','57280E','964616']]:m=3
  elif c in [rgb(k) for k in roof+['F17334']]:m=1
  elif c in [rgb(k) for k in stone] or z<.015:m=8
  else:m=2
  material[i]=m
 sel=material==1; a=C[sel].astype(float); hi=a.max(axis=1,keepdims=True); C[sel]=np.rint(hi-(hi-a)*.865).astype(C.dtype)
 tri=V[F]; U=np.zeros((len(F),3,2)); axis=np.argmax(abs(norm),axis=1)
 for ax in range(3):
  sel=axis==ax; dims=[j for j in range(3) if j!=ax];U[sel]=tri[sel][:,:,dims]
 scale=np.array([.85,4,3,2.8,5,6,3,5,1.8,3,1,1,1,1,4,3,3,3,5,5,5,3]);U*=scale[material,None,None]
 scene=tm.Scene()
 for j,name in enumerate(names):
  sel=material==j
  if not sel.any():continue
  vv=tri[sel].reshape(-1,3); ff=np.arange(len(vv)).reshape(-1,3);uvs=U[sel].reshape(-1,2)
  mat=PBRMaterial(name=name,baseColorTexture=tex[j],baseColorFactor=[255,255,255,255],metallicFactor=0,roughnessFactor=1,doubleSided=True)
  mesh=tm.Trimesh(vertices=vv,faces=ff,visual=TextureVisuals(uv=uvs,material=mat),process=False);scene.add_geometry(mesh,geom_name=name)
 scene.export(str(P/model_name))
 import json,struct
 path=P/model_name;data=path.read_bytes();n,typ=struct.unpack_from('<II',data,12);g=json.loads(data[20:20+n]);g['samplers']=[dict(magFilter=9728,minFilter=9728,wrapS=10497,wrapT=10497)];
 for t in g.get('textures',[]):t['sampler']=0
 j=json.dumps(g,separators=(',',':')).encode();j+=b' '*((-len(j))%4);rest=data[20+n:];path.write_bytes(struct.pack('<III',0x46546c67,2,20+len(j)+len(rest))+struct.pack('<II',len(j),typ)+j+rest)
 norm=np.cross(V[F[:,1]]-V[F[:,0]],V[F[:,2]]-V[F[:,0]]);norm/=np.maximum(np.linalg.norm(norm,axis=1)[:,None],1e-8)
 for i in range(4):
  ang=i*math.pi/2; x=V[:,0]*math.cos(ang)-V[:,1]*math.sin(ang);y=V[:,0]*math.sin(ang)+V[:,1]*math.cos(ang);z=V[:,2]; W=np.column_stack((x,y,z));p=np.column_stack((width/2+64*(x-y),anchor+41.5*(x+y)-math.sqrt(8192-2*41.5**2)*z, .538*(x+y)+.648*z))
  dep,ids,uv=raster(p,F,width,height);valid=ids>=0; fi=ids[valid]; u=uv[valid,0,None];v=uv[valid,1,None]; pos=u*W[F[fi,0]]+v*W[F[fi,1]]+(1-u-v)*W[F[fi,2]]
  nn=np.cross(W[F[:,1]]-W[F[:,0]],W[F[:,2]]-W[F[:,0]]);nn/=np.maximum(np.linalg.norm(nn,axis=1)[:,None],1e-8);nn=nn[fi]; camera=np.array([.538,.538,.648]);nn*=np.where(nn@camera<0,-1,1)[:,None]
  light=np.array([-.27,.63,.73]);light/=np.linalg.norm(light); right=np.cross(light,[0,0,1]);right/=np.linalg.norm(right);up=np.cross(light,right); mat=np.column_stack((right,up,light)); sh=W@mat;sh[:,:2]=sh[:,:2]*130+500;sd,_,_=raster(sh,F,1000,1000);q=pos@mat;q[:,:2]=q[:,:2]*130+500
  sx=np.clip(q[:,0].astype(int),1,998);sy=np.clip(q[:,1].astype(int),1,998); occ=np.zeros(len(fi))
  for dx,dy in [(0,0),(1,0),(-1,0),(0,1),(0,-1)]:occ+=(sd[sy+dy,sx+dx]>q[:,2]+.018)/5
  base=C[fi].astype(float); diffuse=np.maximum(0,nn@light);shade=.69+.34*diffuse-.25*occ
  # Nearest sampled pixel-art textures, using the same UVs as the exported mesh.
  coords=u*U[fi,0]+v*U[fi,1]+(1-u-v)*U[fi,2];col=np.zeros_like(base)
  for j,im in enumerate(tex):
   sel=material[fi]==j; ar=np.asarray(im);hh,ww=ar.shape[:2]; tx=np.floor((coords[sel,0]%1)*ww).astype(int);ty=np.floor((1-coords[sel,1]%1)*hh).astype(int)%hh
   col[sel]=ar[ty,tx].astype(float)
  mix=np.where(material[fi]==0,.96,.78)[:,None];col=(mix*col+(1-mix)*base)*shade[:,None]+np.column_stack((5*diffuse,2*diffuse,-3*occ));col[material[fi]==6]*=.62;mar=material[fi]==9;col[mar]*=(.82+.20*diffuse[mar])[:,None];a=np.zeros((height,width,4),np.uint8);a[valid,:3]=np.clip(col,0,255).astype(np.uint8);a[valid,3]=255
  # selective depth-based contact edge, avoid outlining every coplanar triangle
  delta=np.zeros_like(dep);delta[1:]=np.maximum(delta[1:],dep[:-1]-dep[1:]);delta[:,1:]=np.maximum(delta[:,1:],dep[:,:-1]-dep[:,1:]);edge=valid&(delta>.027)&(delta<1.5);a[edge,:3]=(a[edge,:3]*.72).astype(np.uint8)
  yy,xx=np.indices((height,width));u=(yy+.5-ground_top)/83+(xx+.5-width/2)/128;v=(yy+.5-ground_top)/83-(xx+.5-width/2)/128;mask=(u>=0)&(u<N)&(v>=0)&(v<N);assert not np.any(mask&(a[:,:,3]==0)), "Missing platform pixels";Image.fromarray(a).save(P/f'view_{i+1}.png');print(i+1,'missing ground',np.sum(mask&(a[:,:,3]==0)),flush=True)
 canvas=Image.new('RGB',(4*(width+12)+8,height+65),'#30362c');d=ImageDraw.Draw(canvas)
 for i in range(4):
  im=Image.open(P/f'view_{i+1}.png');x=8+i*(width+12);canvas.paste(im,(x,42),im);d.text((x+10,15),f'VIEW {i+1} | {i*90} degrees',fill='white')
 canvas.save(P/'comparison.png')
 print('triangles',len(F),'meshes',len(meshes))
