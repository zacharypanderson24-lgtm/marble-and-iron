from pathlib import Path
import math, random, csv, hashlib, json
import numpy as np
from PIL import Image, ImageDraw
import trimesh as tm
import render_base as r
from build_forum import roof
import luxury as lux
P=Path(__file__).parent; rng=random.Random(931)
B=r.box; C=r.cyl; S='91704D'; F='68462D'; G='7F9242'; Y='D8B35C'; W='B99452'; I='4A4540'; wood='57280E'; plaster='F2C59D'
def materials():
 for name,base in [('soil',(146,110,72)),('furrow',(102,67,42)),('wheat_green',(126,145,64)),('wheat_gold',(216,179,92)),('straw',(185,148,82)),('iron',(74,69,64))]:
  a=np.zeros((32,32,3),np.uint8); rr=random.Random(name)
  for x in range(0,32,2):
   for y in range(0,32,2):a[y:y+2,x:x+2]=np.clip(np.array(base)+rr.choice([-10,-5,0,0,5,9]),0,255)
  Image.fromarray(a).save(P/'materials'/f'{name}.png')
def ground(n):B(0,0,-.004,n,n,.008,S)
def rod(a,b,rad,col):lux.segment(a,b,rad,col)
def house(x,y,w,d,h,barn=False):
 z=.025; B(x,y,z+h/2,w,d,h,plaster);B(x,y,.045,w+.012,d+.012,.06,'92765D')
 f=y+d/2+.006;dw=.60 if barn else .205;dh=.47 if barn else .29
 B(x,f,z+dh/2,dw,.035,dh,'371D0F')
 n=10 if barn else 4
 for k in range(n): B(x-dw/2+(k+.5)*dw/n,f+.023,z+dh/2,dw/n-.006,.016,dh-.016,wood)
 if barn:
  B(x,f+.038,z+dh/2,.014,.015,dh,'371D0F')
  for side in [-1,1]:
   xc=x+side*dw/4
   for zz in [.10,dh-.055]: B(xc,f+.041,z+zz,dw/2-.025,.018,.026,'92765D')
   rod((xc-dw/4+.025,f+.045,z+.06),(xc+dw/4-.025,f+.045,z+dh-.04),.014,'92765D')
   for zz in [.10,dh-.075]:B(xc+side*dw*.19,f+.054,z+zz,.045,.012,.018,I)
  for side in [-1,1]:B(x+side*.045,f+.052,z+.23,.022,.018,.045,I)
 else:B(x+.055,f+.045,z+.15,.018,.015,.025,I)
 for side in [-1,1]:B(x+side*(dw/2+.012),f+.025,z+dh/2,.028,.045,dh+.035,'92765D')
 B(x,f+.025,z+dh,dw+.08,.045,.045,'92765D')
 for side in [-1,1]:
  xx=x+side*(w/2+.009); wz=z+(.38 if barn else .22)
  B(xx,y,wz,.025,.15,.12,'371D0F'); B(xx+side*.012,y,wz-.075,.04,.19,.025,'92765D')
  for k in [-1,0,1]:B(xx+side*.02,y+k*.045,wz,.016,.014,.105,'92765D')
 start=len(r.meshes); roof(x,y,w+.065,d+.065,z+h+.012,.23 if barn else .105,'y' if barn else 'x',False)
 for mesh in r.meshes[start:]:
  if tuple(mesh.visual.face_colors[0,:3])==r.rgb('FFF4DE'):mesh.visual.face_colors=(*r.rgb('92765D'),255)
 if barn:
  for k in range(9):
   dx=(k-4)*w/10;hh=.23*(1-abs(dx)/(w/2))
   if hh>.03:B(x+dx,f+.008,z+h+hh/2,w/10-.006,.012,hh,'92765D')
  B(x,f+.024,z+h+.07,.13,.025,.075,'371D0F')
  for dx in [-.04,0,.04]:B(x+dx,f+.039,z+h+.07,.013,.012,.07,wood)
def wheel(x,y,z):
 m=tm.creation.annulus(r_min=.102,r_max=.123,height=.025,sections=18);m.apply_transform(tm.transformations.rotation_matrix(math.pi/2,[0,1,0]));m.apply_translation((x,y,z));r.add(m,wood)
 for k in range(6):
  a=k*math.tau/6;rod((x,y,z),(x,y+.105*math.cos(a),z+.105*math.sin(a)),.009,'92765D')
 rod((x-.025,y,z),(x+.025,y,z),.025,I)
def farm():
 r.meshes.clear();ground(2)
 house(-.40,-.49,.94,.80,.65,True);house(.58,-.53,.52,.59,.37,False)
 C(-.40,.42,.013,.43,.026,'C89E7B');C(-.40,.42,.030,.385,.014,W)
 for k in range(20):
  a=k*math.tau/20;B(-.40+.405*math.cos(a),.42+.405*math.sin(a),.036,.055,.055,.034,'DEAE82')
 for k in range(28):
  a=rng.random()*math.tau;rr=rng.uniform(.06,.32);x=-.40+rr*math.cos(a);y=.42+rr*math.sin(a);rod((x,y,.049),(x+.045*math.cos(a),y+.045*math.sin(a),.050),.004,W)
 # Grain pile, central threshing post, and bound sheaves.
 C(-.40,.42,.12,.022,.18,wood)
 for i in range(12):
  a=rng.random()*math.tau;rr=rng.uniform(0,.10);r.rock(-.59+rr*math.cos(a),.48+rr*math.sin(a),.075,.045,.045,W)
 for xx,yy in [(-.67,.22),(-.25,.66),(-.11,.34)]:
  for k in range(9):
   a=rng.random()*math.tau;rr=rng.uniform(0,.033);rod((xx+rr*math.cos(a),yy+rr*math.sin(a),.035),(xx+.045+rr*math.cos(a),yy+.09+rr*math.sin(a),.095+rng.uniform(-.014,.022)),.005,Y)
  rod((xx-.034,yy+.045,.064),(xx+.068,yy+.045,.064),.008,wood)
 x=.51;y=.40;B(x,y,.19,.30,.36,.065,wood);B(x,y,.255,.29,.34,.055,'92765D')
 for s in [-1,1]:
  wheel(x+s*.19,y,.125);B(x+s*.145,y,.30,.035,.36,.09,wood);rod((x+s*.10,y+.15,.21),(x+s*.10,y+.42,.12),.018,wood)
 B(x,y-.165,.30,.29,.035,.09,wood)
 for xx,yy in [(.31,.02),(.57,.02),(.75,.05),(.43,.35)]:
  r.rock(xx,yy,.075,.063,.076,W);C(xx,yy,.15,.022,.025,W)
 B(-.83,-.01,.12,.20,.26,.035,wood)
 for xx in [-.89,-.77]:
  for yy in [-.10,.08]:B(xx,yy,.05,.035,.035,.10,wood)
 rod((-.84,-.10,.15),(-.75,.11,.15),.009,wood);B(-.75,.10,.15,.045,.04,.012,I)
 for x in np.linspace(-.86,.86,9):B(x,-.96,.105,.035,.035,.21,wood)
 for z in [.075,.16]:B(0,-.96,z,1.76,.025,.035,'92765D')
 for x in [-.40,.58]:
  for j in range(2):B(x,.015+j*.075,.014,.27,.07,.028,'C89E7B')
 return 2,240
def field(stage):
 r.meshes.clear();ground(1)
 for i in range(7):
  x=-.435+i*.145;B(x,0,.018,.091,1,.036,F);B(x+.018,0,.04,.055,1,.028,S)
  for j in range(8):
   y=-.445+j*.127;rr=random.Random(310+i*31+j)
   if stage==0:continue
   for k in range(3 if stage==1 else 4):
    xx=x+rr.uniform(-.020,.020);yy=y+rr.uniform(-.025,.025);h=rr.uniform(.075,.125) if stage==1 else rr.uniform(.20,.28);color=G if stage==1 else Y
    rod((xx,yy,.054),(xx+rr.uniform(-.013,.013),yy,.054+h),.007,color)
    for s in [-1,1]:rod((xx,yy,.054+h*.45),(xx+s*.027,yy+.012,.054+h*.70),.007,color)
    if stage==2:r.rock(xx,yy,.054+h,.012,.032,Y)
 return 1,116

def main():
 materials();rows=[]; checks={};items=[('2x2/farmhouse',farm),('1x1/field_ploughed',lambda:field(0)),('1x1/field_growing',lambda:field(1)),('1x1/field_ripe',lambda:field(2))]
 for name,fn in items:
  n,h=fn();p=P/name;p.mkdir(parents=True,exist_ok=True);v=np.concatenate([m.vertices for m in r.meshes]);assert np.max(abs(v[:,:2]))<=n/2+1e-6,(name,v.min(0),v.max(0));model=name.split('/')[-1]+'_textured.glb';r.render(p,r.meshes,h,n,model)
  for i in range(1,5):
   f=p/f'view_{i}.png';a=np.asarray(Image.open(f));assert set(np.unique(a[:,:,3]))<={0,255};assert not a[0,:,3].any();rows.append([f'agriculture/{name}/{f.name}',f'agriculture/{name}/{model}',128*n,h,128*n,83*n,64*n,h,.5,0,hashlib.sha256(f.read_bytes()).hexdigest()])
  checks[name]={'triangles':sum(len(m.faces) for m in r.meshes),'bounds':v.min(0).tolist()+v.max(0).tolist(),'four_views':True}
 with (P/'sprite_manifest.csv').open('w',newline='') as f:
  w=csv.writer(f);w.writerow('sprite model_in_complete_pack width height footprint_width footprint_height anchor_x anchor_y unity_pivot_x unity_pivot_y sha256'.split());w.writerows(rows)
 (P/'validation.json').write_text(json.dumps(checks,indent=2))
 im=Image.new('RGB',(704,286),'#30362c');d=ImageDraw.Draw(im);x=12
 for name,fn in items:
  a=Image.open(P/name/'view_1.png');im.paste(a,(x,255-a.height),a);d.text((x,265),name.split('/')[-1].replace('_',' ').title(),fill='white');x+=a.width+12
 im.save(P/'preview.png')
if __name__=='__main__':main()
