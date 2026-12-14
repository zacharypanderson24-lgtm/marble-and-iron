from pathlib import Path
import math,random,csv,hashlib,json
import numpy as np,trimesh as tm
from PIL import Image,ImageDraw
import render_base as r
import build_farm as f
P=Path(__file__).parent; B=r.box; C=r.cyl; R=r.rock; rod=f.rod
wood='57280E'; light='92765D'; iron='4A4540'; end='E5CFA0'; grass='567343'; soil='B58B65'
def plane(n,c):
 r.add(tm.Trimesh(vertices=[[-n/2,-n/2,0],[n/2,-n/2,0],[n/2,n/2,0],[-n/2,n/2,0]],faces=[[0,1,2],[0,2,3]],process=False),c)
def log(a,b,rad=.055):
 rod(a,b,rad,wood); v=np.array(b)-a;v=v/np.linalg.norm(v)
 for p,s in [(np.array(a),-1),(np.array(b),1)]:
  rod(p,p+s*v*.004,rad*.88,end);rod(p+s*v*.004,p+s*v*.008,rad*.29,light)
def stump(x,y,h=.09,rad=.055):
 C(x,y,h/2,rad,h,wood); C(x,y,h+.002,rad*.88,.005,end);C(x,y,h+.006,rad*.42,.003,light)
 for a in range(5):
  t=a*math.tau/5;rod((x,y,.025),(x+rad*1.5*math.cos(t),y+rad*1.5*math.sin(t),.009),.012,wood)
def tree(x,y,kind,s=1,seed=1):
 q=random.Random(seed); H={'pine':.98,'cypress':1.12,'oak':.76}[kind]*s; rad=.025*s
 palette=['344824','40532A','4C6030','586B35','64743B']
 rod((x,y,0),(x+.018*s,y,H*(.58 if kind=='cypress' else .90)),rad,wood)
 if kind=='pine':
  for j in range(8):
   a=j*math.tau/8;dx=.19*s*math.cos(a);dy=.19*s*math.sin(a)
   rod((x,y,H*.53),(x+dx,y+dy,H*.82),rad*.48,wood)
   R(x+dx,y+dy,H*.86+q.uniform(-.018,.018),.145*s,.062*s,q.choice(palette[:4]))
   R(x+dx*.80,y+dy*.80,H*.94,.115*s,.045*s,q.choice(palette[2:]))
  R(x,y,H*.92,.205*s,.068*s,palette[2]);R(x-.04*s,y+.025*s,H*.98,.13*s,.043*s,palette[3])
 elif kind=='cypress':
  for j in range(15):
   t=j/14;rr=(.077*(1-t)**.62+.006)*s;R(x+q.uniform(-.006,.006),y+q.uniform(-.006,.006),H*(.15+.80*t),rr,.071*s,q.choice(palette[:4]))
 else:
  for j in range(7):
   a=j*math.tau/7;dx=.10*s*math.cos(a);dy=.10*s*math.sin(a);rod((x,y,H*.28),(x+dx,y+dy,H*.68),rad*.55,wood);R(x+dx,y+dy,H*.73+q.uniform(-.04,.04),.115*s,.11*s,q.choice(palette))
  R(x,y,H*.93,.14*s,.09*s,palette[3])
def clearing_patch(x,y,rx,ry,seed):
 q=random.Random(seed); pts=[(x+rx*math.cos(i*math.tau/12)*q.uniform(.75,1),y+ry*math.sin(i*math.tau/12)*q.uniform(.75,1),.009) for i in range(12)]
 r.add(tm.Trimesh(vertices=[(x,y,.009)]+pts,faces=[(0,i+1,(i+1)%12+1) for i in range(12)],process=False),'68462D')
def tuft(x,y,seed):
 q=random.Random(seed)
 for i in range(5):
  dx=q.uniform(-.022,.022);dy=q.uniform(-.022,.022);h=q.uniform(.025,.065);rod((x,y,.001),(x+dx,y+dy,h),.004,q.choice(['40532A','586B35','64743B']))
def forest(state):
 r.meshes.clear();plane(1,grass)
 positions=[(-.31,-.25,'pine',.89),(.23,-.27,'pine',.70),(-.28,.20,'oak',.79),(.21,.24,'pine',.97),(.39,.34,'cypress',1.02),(-.32,.30,'cypress',.86),(.02,-.04,'oak',.63)]
 keep={'dense':{0,1,2,3,4,5,6},'medium':{0,1,2,5},'sparse':{1,5},'stump':set()}[state]
 for i,(x,y,k,sc) in enumerate(positions):
  if i in keep:tree(x,y,k,sc,91+i)
 if state!='dense':
  for i,(x,y,h,rad) in enumerate([(-.29,-.23,.045,.055),(-.14,-.17,.075,.035),(.27,.22,.052,.048)]):
   if state=='medium' and i!=2:continue
   if state=='sparse' and i!=2:continue
   clearing_patch(x,y,.115,.095,77+i);stump(x,y,h,rad)
  if state=='stump':
   clearing_patch(.12,-.16,.23,.12,85);log((-.06,-.19,.036),(.27,-.12,.037),.032)
  for i,(x,y) in enumerate([(-.39,.05),(-.17,.30),(.38,-.27),(.08,.09),(.33,.37)]):tuft(x,y,220+i)
 return 1,224

def camp():
 r.meshes.clear();plane(2,soil)
 # low timber hut at back left, open lean-to at back right
 x,y=-.43,-.55;w,d=.76,.62;h=.43
 B(x,y,h/2,w,d,h,wood);B(x,y,.065,w+.018,d+.018,.13,"C89E7B")
 for j in range(9):B(x-w/2+(j+.5)*w/9,y+d/2+.014,.055,w/9-.006,.026,.09,"DEAE82")
 for k in range(12):B(x-w/2+(k+.5)*w/12,y+d/2+.008,(.13+h)/2,w/12-.007,.016,h-.13,light)
 B(x,y+d/2+.018,.17,.22,.025,.34,'371D0F');B(x,y+d/2+.036,.17,.19,.018,.32,wood)
 B(x+w/2+.01,y,.27,.02,.17,.12,'371D0F')
 # actual gable and weathered plank roof
 for side in [-1,1]:
  for j in range(8):
   t=(j+.5)/8;yy=y+side*t*(d/2+.035);zz=h+.14*(1-t)
   for k in range(10):
    m=tm.creation.box(extents=((w+.07)/10-.003,(d/2+.035)/8+.005,.022));m.apply_transform(tm.transformations.rotation_matrix(-side*math.atan2(.14,d/2+.035),[1,0,0]));m.apply_translation((x-(w+.07)/2+(k+.5)*(w+.07)/10,yy,zz));r.add(m,["795039","946044","A26C4B"][(j+k*7)%3])
 for xx in [-.81,-.05]:
  for j in range(8):
   yy=y-d/2+(j+.5)*d/8;hh=.14*(1-abs(yy-y)/(d/2));B(xx,yy,h+hh/2,.016,d/8,hh,wood)
 for xx in [.15,.79]:
  for yy in [-.84,-.27]:B(xx,yy,.22,.045,.045,.44,wood)
 for j in range(12):
  yy=-.88+(j+.5)*.69/12;zz=.48-.12*(yy+.88)/.69;m=tm.creation.box(extents=(.74,.69/12+.005,.025));m.apply_transform(tm.transformations.rotation_matrix(-math.atan2(.12,.69),[1,0,0]));m.apply_translation((.47,yy,zz));r.add(m,light if j%3 else wood)
 # layered timber stacks, with cut end grain
 for j in range(3):
  for k in range(4-j):log((.16+k*.12+j*.055,-.76,.06+j*.10),(.16+k*.12+j*.055,-.32,.06+j*.10),.052)
 # sawhorse and two-handled saw
 for xx in [-.68,-.18]:
  for s in [-1,1]:rod((xx,.21+s*.105,.01),(xx,.21,.20),.022,wood)
  B(xx,.21,.19,.065,.25,.042,light)
 log((-.83,.21,.25),(-.04,.21,.25),.07)
 B(-.42,.25,.36,.59,.022,.055,iron)
 for xx in [-.73,-.11]:B(xx,.25,.36,.037,.038,.13,wood)
 for j in range(15):
  xx=-.68+j*.035; B(xx,.25,.325,.018,.017,.018,iron)
 stump(-.72,.65,.14,.105);rod((-.72,.65,.15),(-.65,.67,.43),.014,light);B(-.72,.65,.17,.10,.026,.055,iron)
 # log cart
 x,y=.49,.47;B(x,y,.17,.30,.38,.055,wood)
 for s in [-1,1]:
  f.wheel(x+s*.19,y,.125);rod((x+s*.10,y+.13,.19),(x+s*.10,y+.42,.095),.018,wood)
 for j in range(2):
  for k in range(3-j):log((x-.10+k*.10+j*.05,y-.18,.225+j*.09),(x-.10+k*.10+j*.05,y+.17,.225+j*.09),.048)
 q=random.Random(22)
 for i in range(60):
  xx=q.uniform(-.85,.85);yy=q.uniform(-.10,.87);B(xx,yy,.004,q.uniform(.012,.036),q.uniform(.008,.022),.008,end)
 return 2,256

def main():
 rows=[];checks={};items=[('2x2/lumber_camp',camp)]+[(f'1x1/forest_{s}',lambda s=s:forest(s)) for s in ['dense','medium','sparse','stump']]
 for name,fn in items:
  n,h=fn();p=P/name;p.mkdir(parents=True,exist_ok=True);model=name.split('/')[-1]+'_textured.glb';v=np.concatenate([m.vertices for m in r.meshes]);pad=40 if n==1 else 0;r.render(p,r.meshes,h,n,model,padding=pad,exact_grass=P/"road_00.png" if n==1 else None)
  assert n==1 or np.max(abs(v[:,:2]))<=n/2+1e-6,(name,v.min(0),v.max(0))
  for i in range(1,5):
   ff=p/f'view_{i}.png';a=np.array(Image.open(ff));assert set(np.unique(a[:,:,3]))<={0,255};assert not a[0,:,3].any();rows.append([f'forestry/{name}/{ff.name}',f'forestry/{name}/{model}',128*n+2*pad,h,128*n,83*n,64*n+pad,h,.5,0,hashlib.sha256(ff.read_bytes()).hexdigest()])
  checks[name]={'triangles':sum(len(m.faces) for m in r.meshes),'bounds':[v.min(0).tolist(),v.max(0).tolist()],'four_views':True}
 with (P/'sprite_manifest.csv').open('w',newline='') as ff:
  w=csv.writer(ff);w.writerow('sprite model_in_complete_pack width height footprint_width footprint_height anchor_x anchor_y unity_pivot_x unity_pivot_y sha256'.split());w.writerows(rows)
 (P/'validation.json').write_text(json.dumps(checks,indent=2));im=Image.new('RGB',(1150,310),'#30362c');d=ImageDraw.Draw(im);x=12
 for name,_ in items:
  a=Image.open(P/name/'view_1.png');im.paste(a,(x,280-a.height),a);d.text((x,290),name.split('/')[-1].replace('_',' ').title(),fill='white');x+=a.width+12
 im.save(P/'preview.png')
 # Two-layer placement: exact grass first, then sorted tree overlays.
 im=Image.new('RGBA',(1060,744),'#30362c');q=random.Random(18)
 cells=[(u,v) for u in range(7) for v in range(7) if not (u>=5 and v>=5)]
 # Assign each ground pixel exactly once, avoiding half-pixel row rounding gaps.
 from scipy.ndimage import distance_transform_edt
 g=np.array(Image.open(P/'road_00.png').convert('RGBA')); _,nearest=distance_transform_edt(g[:,:,3]==0,return_indices=True)
 yy,xx=np.indices((im.height,im.width)); U=(yy+.5-140)/83+(xx+.5-530)/128; V=(yy+.5-140)/83-(xx+.5-530)/128
 iu=np.floor(U).astype(int);iv=np.floor(V).astype(int); active=np.zeros_like(iu,dtype=bool)
 for u,v in cells:active|=(iu==u)&(iv==v)
 lx=np.clip(np.floor(xx+.5-(530+64*(iu-iv)-64)).astype(int),0,127);ly=np.clip(np.floor(yy+.5-(140+41.5*(iu+iv))).astype(int),0,82)
 sy=nearest[0,ly,lx];sx=nearest[1,ly,lx]; ground=np.zeros((im.height,im.width,4),np.uint8);ground[active]=g[sy[active],sx[active]];assert np.all(ground[active,3]==255);Image.fromarray(ground).save(P/'ground_seam_test.png');im.alpha_composite(Image.fromarray(ground))
 for u,v in sorted(cells,key=lambda t:sum(t)):
  state='dense' if u<4 and v<5 else q.choice(['medium','sparse','stump']);a=Image.open(P/f'1x1/forest_{state}'/f'overlay_{q.randint(1,4)}.png');xx=530+64*(u-v);yy=140+round(41.5*(u+v))+83;im.alpha_composite(a,(xx-a.width//2,yy-a.height))
 a=Image.open(P/'2x2/lumber_camp/view_1.png');im.alpha_composite(a,(530-128,140+round(41.5*10)+166-a.height));im.save(P/'forest_layout.png')
if __name__=='__main__':main()
