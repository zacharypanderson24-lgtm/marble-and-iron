"""Marble & Iron Forum, 3x3. Reuses Visual V3 renderer and luxury modules."""
from pathlib import Path
import numpy as np, trimesh as tm, math, random, csv, hashlib
from PIL import Image, ImageDraw
import render_base as r
import luxury as lux
P=Path(__file__).resolve().parent
R=random.Random(327); M='FFF4DE'; W='F2C59D'; D='371D0F'; T='57280E'; S=r.stone
box=r.box

def prism(v,f,c): return r.add(tm.Trimesh(vertices=v,faces=f,process=False),c)
def slabs(x0,x1,y0,y1,z,dx=.23,dy=.22):
 n=math.ceil((x1-x0)/dx);m=math.ceil((y1-y0)/dy);a=(x1-x0)/n;b=(y1-y0)/m
 for i in range(n):
  for j in range(m):box(x0+(i+.5)*a,y0+(j+.5)*b,z-.009,a-.006,b-.006,.018,R.choice(S))

def col(x,y,z,h,scale=1):
 # Fluted column, matching house luxury marble palette, wider civic scale.
 box(x,y,z+.025,.14*scale,.14*scale,.05,M);box(x,y,z+.060,.115*scale,.115*scale,.025,M)
 r.cyl(x,y,z+h/2,.043*scale,h-.15,M)
 for k in range(12):
  a=k*math.tau/12;r.cyl(x+.039*scale*math.cos(a),y+.039*scale*math.sin(a),z+h/2,.008*scale,h-.16,M)
 box(x,y,z+h-.075,.12*scale,.12*scale,.035,M);box(x,y,z+h-.028,.15*scale,.15*scale,.055,M)

def roof(x,y,w,d,z,rise,axis='y',pediment=True):
 # Gable roof with real curved tile meshes. Ridge runs along axis.
 half=(w if axis=='y' else d)/2;L=(d if axis=='y' else w)/2
 def p(a,b,h):return [x+a,y+b,h] if axis=='y' else [x+b,y+a,h]
 def h(a):return z+rise*(1-abs(a)/half)
 vv=[p(a,b,c) for a,b,c in [(-half,-L,z),(half,-L,z),(0,-L,z+rise),(-half,L,z),(half,L,z),(0,L,z+rise)]]
 prism(vv,[[0,1,2],[3,5,4],[0,3,4],[0,4,1],[0,2,5],[0,5,3],[1,4,5],[1,5,2]],M if pediment else W)
 n=math.ceil(half/.087);m=math.ceil(2*L/.108);da=half/n;db=2*L/m
 for sign in [-1,1]:
  for i in range(n):
   for j in range(m):
    vv=[p(sign*(i+t)*da,-L+(j+k/4)*db,h(sign*(i+t)*da)+.010+.018*math.sin(k*math.pi/4)) for t in [0,.5,1] for k in range(5)];ff=[]
    for q in range(2):
     for k in range(4):a=q*5+k;ff.extend([[a,a+1,a+5],[a+1,a+6,a+5]])
    prism(vv,ff,R.choice(r.roof))
 for j in range(m):
  mesh=tm.creation.cylinder(radius=.029,height=db,sections=10);mesh.apply_transform(tm.transformations.rotation_matrix(math.pi/2,[1,0,0] if axis=='y' else [0,1,0]));mesh.apply_translation(p(0,-L+(j+.5)*db,z+rise+.02));r.add(mesh,'D35628')
 # Continuous cornice and sloped pediment trim on both ends.
 for sign in [-1,1]:
  for s in [-1,1]:lux.segment(p(s*half,sign*L,z),p(0,sign*L,z+rise),.023,M)
  lux.segment(p(-half,sign*L,z),p(half,sign*L,z),.023,M)

def build():
 r.meshes.clear()
 # Continuous plot at z=0, exact diamond; raised paving and two broad steps on front and sides.
 box(0,0,.002,3,3,.004,'C89E7B');slabs(-1.5,1.5,-1.5,1.5,.020)
 for inset,z in [(0.055,.045),(.11,.09),(.165,.135)]:
  box(0,0,z/2,3-2*inset,3-2*inset,z,M)
 slabs(-1.335,1.335,-1.335,1.335,.146,.24,.22)
 # Dark perimeter border and central inlay.
 for side in [-1,1]:
  for k in range(12):
   a=-1.20+(k+.5)*.20
   box(a,side*1.27,.151,.194,.075,.012,'8B4436')
   box(side*1.27,a,.151,.075,.194,.012,'8B4436')
 for i in range(10):
  for j in range(10):
   a=-.78+(i+.5)*.078;b=.68+(j+.5)*.078-.39
   c='454D59' if i in (0,9) or j in (0,9) else ('8B4436' if abs(i-4.5)+abs(j-4.5)<4 else 'C49A50')
   box(a,b,.153,.074,.074,.013,c)
 # Back hall: facade faces +y, entrance in actual gap between wall sections.
 z=.146; back=-1.19; front=-.28; top=1.36; width=1.72
 box(0,(back+front)/2,z+.035,width,front-back,.07,M)
 # Rear wall segmented around three real apertures; outer surface y=back.
 rear_centers=[-.56,0,.56]; opening=.135; low=.70; high=1.02
 box(0,back+.045,(z+low)/2,width,.09,low-z,W)
 box(0,back+.045,(high+top)/2,width,.09,top-high,W)
 edges=[-width/2]+[a for x in rear_centers for a in (x-opening/2,x+opening/2)]+[width/2]
 for a,b in zip(edges[::2],edges[1::2]):box((a+b)/2,back+.045,(low+high)/2,b-a,.09,high-low,W)
 for s in [-1,1]:
  box(s*(width/2-.045),(back+front)/2,(top+z)/2,.09,front-back,top-z,W)
  box(s*.54,front-.045,(top+z)/2,.64,.09,top-z,W)
 box(0,front-.045,1.04,.44,.09,.42,W)
 box(0,front-.105,z+.43,.44,.045,.86,D)
 for x in [-.104,.104]:
  box(x,front-.077,z+.40,.195,.025,.78,'82643D')
  for zz in [z+.18,z+.42,z+.66]:
   box(x,front-.061,zz,.155,.012,.18,'695238')
   box(x,front-.051,zz,.018,.012,.025,'C7A76A')
 # Front pronaos, six columns, broad entablature and pediment.
 for x in np.linspace(-.75,.75,6):col(x,.105,z,1.14,1.05)
 box(0,-.09,1.32,1.86,.53,.075,M);box(0,.12,1.385,1.94,.15,.055,M)
 for x in np.linspace(-.88,.88,19):box(x,.205,1.345,.042,.026,.035,M)
 roof(0,-.49,1.98,1.43,1.44,.25,'y')
 # Framed civic doorway and circular stone relief on front pediment.
 for xx in [-.25,.25]:box(xx,front+.005,z+.43,.075,.10,.86,M)
 box(0,front+.005,z+.885,.57,.11,.065,M)
 # disk relief oriented vertically, with a shallow gilded central boss
 for rr,th,cy,c in [(.065,.025,.236,M),(.038,.015,.257,'C49A50')]:
  mm=tm.creation.cylinder(radius=rr,height=th,sections=20);mm.apply_transform(tm.transformations.rotation_matrix(math.pi/2,[1,0,0]));mm.apply_translation((0,cy,1.53));r.add(mm,c)
 # Rear and side pilasters/cornices; narrow bronze/dark clerestory panels.
 for s in [-1,1]:
  for y in [-1.13,-.83,-.53]:
   box(s*.865,y,.80,.035,.15,.34,M);box(s*.89,y,.80,.025,.095,.26,D)
  box(s*.87,-.785,1.17,.075,1.03,.065,M)
 # Rear windows: recessed bronze lattice, stone reveals, lintels and projecting sills.
 # All elements attach directly to the rear wall; no floating panels.
 for x in rear_centers:
  box(x,back+.083,(low+high)/2,opening,.012,high-low,D)
  for side in [-1,1]:
   box(x+side*(opening/2+.018),back-.012,(low+high)/2,.038,.045,high-low+.06,M)
   box(x+side*(opening/2-.008),back+.032,(low+high)/2,.012,.065,high-low,'695238')
  box(x,back-.028,low-.025,.222,.105,.042,M)
  box(x,back-.014,high+.021,.215,.075,.045,M)
  box(x,back-.021,high+.053,.235,.085,.022,M)
  for dx in [-.044,0,.044]:box(x+dx,back+.023,(low+high)/2,.012,.015,high-low-.025,'82643D')
  for zz in [.76,.84,.92,.99]:box(x,back+.017,zz,opening-.012,.016,.013,'C7A76A')
 # Fluted pilasters between bays, with attached plinths and capitals.
 for x in [-.81,-.28,.28,.81]:
  box(x,back-.012,.735,.071,.06,1.09,M)
  box(x,back-.027,.208,.105,.10,.075,M)
  for dx in [-.018,0,.018]:box(x+dx,back-.046,.735,.008,.014,.94,M)
  box(x,back-.024,1.255,.109,.085,.055,M)
 box(0,back-.016,1.30,1.80,.082,.065,M)
 box(0,back-.025,1.345,1.83,.098,.028,M)
 # Side stoas: one-storey independent roofs; open courtyard-facing columns, back outer wall.
 for s in [-1,1]:
  x=s*1.12; y=-.10;w=.40;d=2.20; h=.63
  # Low outer parapet and a second colonnade preserve open views.
  box(s*1.29,y,z+.075,.075,d,.15,M)
  for yy in np.linspace(-1.12,.86,8):col(s*1.29,yy,z+.15,h-.15,.72)
  box(x,-1.19,z+.22,w,.07,.44,W)
  for xx in [s*.95,s*1.29]:
   box(xx,.975,z+h/2,.105,.10,h,M)
   box(xx,.975,z+.025,.14,.14,.05,M)
   box(xx,.975,z+h-.027,.145,.14,.055,M)
  for yy in np.linspace(-1.12,.86,8):col(s*.95,yy,z,h,.79)
  box(x,y,z+h+.025,w+.045,d+.045,.05,M)
  roof(x,y,w+.055,d+.055,z+h+.075,.12,'y')
 # Statue pedestal, near centre but forward of columns. Keep walkway around it.
 start_statue=len(r.meshes)
 box(0,.75,z+.035,.37,.37,.07,M);box(0,.75,z+.105,.30,.30,.07,M);box(0,.75,z+.25,.22,.22,.22,M);box(0,.75,z+.38,.29,.29,.05,M)
 lux.statue(0,.75,z+.405,'toga')
 # Plaque on pedestal with raised engraved-like dark rows, no unreadable text.
 box(0,.867,z+.245,.15,.015,.10,'C49A50')
 for k in range(3):box(0,.878,z+.22+k*.024,.10,.009,.006,D)
 for mm in r.meshes[start_statue:]:mm.apply_translation((-.39,-.07,0))
 # Speakers' platform with steps and marble parapet.
 box(.43,.76,z+.035,.58,.47,.07,M)
 box(.43,.72,z+.10,.48,.36,.13,'F2C59D')
 box(.43,.72,z+.18,.52,.40,.045,M)
 for k in range(2):box(.43,.99-k*.045,z+.025+k*.035,.30,.11,.05,M)
 box(.43,.54,z+.245,.49,.075,.12,M)
 box(.43,.586,z+.245,.19,.012,.065,'C49A50')
 # Bench and potted plants along front side margins.
 for x in [-1.06,1.06]:
  r.cyl(x,1.16,z+.065,.078,.13,'B7411F');r.cyl(x,1.16,z+.132,.089,.026,'B7411F')
  for k in range(16):
   a=R.random()*math.tau;rr=R.uniform(0,.085);r.rock(x+rr*math.cos(a),1.16+rr*math.sin(a),z+.19+R.random()*.06,.048,.047,R.choice(['43600D','60712C','99AA0C']))
 for y in [1.06,1.20]:box(-.78,y,z+.07,.11,.07,.14,M)
 box(-.78,1.13,z+.15,.17,.34,.04,T)
 # Thin dark joints in large slabs already visible; no off-plot elements.
 V=np.concatenate([m.vertices for m in r.meshes]);assert np.max(np.abs(V[:,:2]))<=1.50001
 # Compute minimum common canvas from actual vertices and four rotated views.
 zscale=math.sqrt(8192-2*41.5**2); offsets=[]
 for i in range(4):
  a=i*math.pi/2;xx=V[:,0]*math.cos(a)-V[:,1]*math.sin(a);yy=V[:,0]*math.sin(a)+V[:,1]*math.cos(a);offsets.append(np.max(124.5-41.5*(xx+yy)+zscale*V[:,2]))
 height=math.ceil(max(offsets))+3
 r.render(P,r.meshes,height=height)
 rows=[];root='civic/3x3/forum/'
 for i in range(1,5):
  p=P/f'view_{i}.png';a=np.asarray(Image.open(p));assert a.shape==(height,384,4);assert set(np.unique(a[:,:,3]))<={0,255};assert not a[0,:,3].any()
  rows.append([root+p.name,root+'forum_textured.glb',384,height,384,249,192,height,.5,0,hashlib.sha256(p.read_bytes()).hexdigest()])
 with (P/'sprite_manifest.csv').open('w',newline='') as f:
  wr=csv.writer(f);wr.writerow('sprite model_in_complete_pack width height footprint_width footprint_height anchor_x anchor_y unity_pivot_x unity_pivot_y sha256'.split());wr.writerows(rows)
 print('canvas',height,'bounds',V.min(0),V.max(0))
if __name__=='__main__':build()
