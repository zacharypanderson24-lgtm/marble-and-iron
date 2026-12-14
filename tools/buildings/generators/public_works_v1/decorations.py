"""Reusable decorative geometry, in tile units."""
import math
import numpy as np
import render_base as r

def vine(x,y,z,height,rng,width=.085):
 for j in range(max(4,int(height/.048))):
  h=z+j*.048
  for k in range(3):
   xx=x+math.sin(j*.6)*width*.35+rng.uniform(-width/2,width/2);yy=y+rng.uniform(-.015,.015)
   r.rock(xx,yy,h,rng.uniform(.024,.038),.035,rng.choice(['43600D','60712C','99AA0C']))
   if (j+k)%4==0:
    for q in range(3):r.rock(xx+rng.uniform(-.016,.016),yy+.018,h+rng.uniform(-.018,.018),.015,.017,rng.choice(['B94F69','D56D72','EF92A4']))

def chimney(x,y,z,kind):
 h={'square':.30,'twin':.24,'capped':.26}[kind];w=.19 if kind=='twin' else .13
 r.box(x,y,z+h/2,w,.13,h,'DEAE82')
 for zz in [z+.035,z+h-.035]:r.box(x,y,zz,w+.035,.165,.025,'ECBC90')
 if kind=='capped':
  for a in [-.045,.045]:
   for b in [-.045,.045]:r.box(x+a,y+b,z+h+.035,.028,.028,.08,'ECBC90')
  r.box(x,y,z+h+.09,w+.06,.19,.035,'D35628')
 else:
  for a in [-1,1]:r.box(x+a*(w/2-.015),y,z+h+.018,.03,.15,.045,'ECBC90')
  for b in [-1,1]:r.box(x,y+b*.06,z+h+.018,w,.03,.045,'ECBC90')
  r.box(x,y,z+h-.001,w-.06,.08,.004,'371D0F')
  if kind=='twin':r.box(x,y,z+h+.018,.025,.12,.045,'ECBC90')

def bed(x,y,w,d,rng):
 r.box(x,y,.027,w,d,.054,'C89E7B');r.box(x,y,.06,w-.045,d-.045,.025,'43600D')
 for xx in np.linspace(x-w/2+.055,x+w/2-.055,max(1,int(w/.09))):
  for yy in np.linspace(y-d/2+.055,y+d/2-.055,max(1,int(d/.09))):
   r.rock(xx,yy,.105,.045,.06,rng.choice(['43600D','60712C','99AA0C']))
   if rng.random()<.7:r.rock(xx,yy,.15,.023,.022,rng.choice(['B94F69','D56D72','EF92A4']))

def entrance(x,y,z,style):
 for s in [-1,1]:
  xx=x+s*.205
  r.box(xx,y,z+.025,.09,.11,.05,'ECBC90');r.box(xx,y,z+.23,.055,.065,.39,'DEAE82');r.box(xx,y,z+.43,.09,.10,.045,'FADCBA')
 if style=='cornice':r.box(x,y,z+.57,.48,.115,.045,'ECBC90')
 else:
  for s in [-1,1]:r.box(x+s*.22,y,z+.48,.08,.11,.055,'C89E7B')
  r.box(x,y,z+.57,.49,.10,.025,'DEAE82')
 r.box(x,y+.055,z+.51,.045,.05,.05,'57280E');r.box(x,y+.065,z+.505,.025,.035,.028,'F19C62')

def railing(x,y,w,d,z,blocked=()):
 """Build continuous perimeter rails, terminating against walls."""
 segments=[]
 for axis,fixed,lo,hi in [('x',y-d/2,x-w/2,x+w/2),('x',y+d/2,x-w/2,x+w/2),('y',x-w/2,y-d/2,y+d/2),('y',x+w/2,y-d/2,y+d/2)]:
  intervals=[(lo,hi)]
  for a,b,ww,dd in blocked:
   c,e,span,cross=(b,a,ww,dd) if axis=='x' else (a,b,dd,ww)
   if abs(fixed-c)>cross/2+.01:continue
   l,h=e-span/2,e+span/2
   intervals=[q for u,v in intervals for q in [(u,min(v,l)),(max(u,h),v)] if q[1]-q[0]>.001]
  for u,v in intervals:
   segments.append((axis,fixed,u,v)); L=v-u; mid=(u+v)/2
   def bar(t,zz,a,b,h,c):
    return r.box(t,fixed,zz,a,b,h,c) if axis=='x' else r.box(fixed,t,zz,b,a,h,c)
   bar(mid,z+.025,L+.025,.045,.05,'C89E7B');bar(mid,z+.235,L+.025,.06,.04,'FADCBA')
   for t in np.linspace(u,v,max(2,math.ceil(L/.095)+1)):bar(t,z+.125,.035,.04,.20,'ECBC90')
 return segments

def hanging_vine(x,y,z,length,rng,axis='x',drop=.22):
 for j in range(max(2,int(length/.045))):
  t=-length/2+j*.045; xx=x+t if axis=='x' else x; yy=y if axis=='x' else y+t
  for k in range(2+int((.5+.5*math.sin(j*.9))*drop/.045)):
   h=z-k*.045; a=xx+rng.uniform(-.017,.017);b=yy+rng.uniform(-.017,.017)
   r.rock(a,b,h,.032,.033,rng.choice(['43600D','60712C','99AA0C']))
   if (j+k)%3==0:r.rock(a,b+.014,h+.006,.017,.018,rng.choice(['B94F69','D56D72','EF92A4']))

def garden(x,y,w,d,rng,kind='hedge'):
 r.box(x,y,.009,w,d,.018,'587638')
 if kind=='hedge':
  for t in np.linspace(-w/2+.04,w/2-.04,max(2,int(w/.075))):r.rock(x+t,y,.07,.055,.075,rng.choice(['43600D','60712C']))
 elif kind=='tree':
  r.cyl(x,y,.14,.026,.28,'57280E')
  for k in range(13):
   a=rng.uniform(-.075,.075);b=rng.uniform(-.075,.075);r.rock(x+a,y+b,.28+rng.uniform(0,.12),.08,.09,rng.choice(['43600D','60712C','99AA0C']))
 elif kind=='bench':
  for t in [-.09,.09]:r.box(x+t,y,.045,.045,.085,.09,'DEAE82')
  r.box(x,y,.105,.27,.10,.035,'7F3A13');r.box(x,y-.045,.17,.27,.025,.10,'7F3A13')

def pergola(x,y,w,d,z,rng):
 for a in [-1,1]:
  for b in [-1,1]:
   xx=x+a*(w/2-.035);yy=y+b*(d/2-.035)
   r.box(xx,yy,z+.02,.085,.085,.04,'ECBC90');r.box(xx,yy,z+.27,.045,.045,.50,'7F3A13')
 for b in [-1,1]:r.box(x,y+b*(d/2-.035),z+.53,w,.055,.055,'7F3A13')
 for a in np.linspace(-w/2+.035,w/2-.035,max(3,int(w/.11))):r.box(x+a,y,z+.57,.035,d,.045,'AC541C')
 hanging_vine(x,y+d/2-.02,z+.57,w-.07,rng,drop=.15)

def elite_portico(x,y,z,w):
 for sign in [-1,1]:
  xx=x+sign*min(w*.36,.245); yy=y+.11
  r.box(xx,yy,z+.025,.105,.105,.05,'FADCBA');r.cyl(xx,yy,z+.245,.032,.39,'ECBC90')
  for k in range(8):
   a=k*math.tau/8;r.cyl(xx+.025*math.cos(a),yy+.025*math.sin(a),z+.245,.009,.36,'DEAE82')
  r.box(xx,yy,z+.46,.10,.10,.055,'FADCBA')
 r.box(x,y+.075,z+.50,w,.16,.05,'DEAE82');r.box(x,y+.075,z+.54,w+.025,.18,.035,'FADCBA')
 for t in np.linspace(-w/2+.045,w/2-.045,max(3,int(w/.075))):r.box(x+t,y+.165,z+.49,.035,.028,.035,'ECBC90')
