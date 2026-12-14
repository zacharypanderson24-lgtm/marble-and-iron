"""Reusable Level IV architectural modules. All geometry is in world tile units."""
import math
import numpy as np
import trimesh as tm
import render_base as r
import decorations as dec
MARBLE='FFF4DE'; GOLD='C49A50'; RED='8B4436'; DARK='454D59'; BLUE='487D86'; GRASS='567343'

def column(x,y,z,h):
    r.box(x,y,z+.023,.112,.112,.046,MARBLE)
    r.box(x,y,z+.052,.092,.092,.018,MARBLE)
    r.cyl(x,y,z+h/2,.033,h-.14,MARBLE)
    for k in range(10):
        a=k*math.tau/10
        r.cyl(x+.030*math.cos(a),y+.030*math.sin(a),z+h/2,.006,h-.15,MARBLE)
    r.box(x,y,z+h-.061,.075,.075,.023,MARBLE)
    for k in range(4):
        a=k*math.pi/2+math.pi/4
        r.rock(x+.037*math.cos(a),y+.037*math.sin(a),z+h-.04,.017,.022,MARBLE)
    r.box(x,y,z+h-.014,.108,.108,.028,MARBLE)

def segment(a,b,width,material):
    a=np.asarray(a);b=np.asarray(b);d=b-a
    m=tm.creation.cylinder(radius=width,height=np.linalg.norm(d),sections=8)
    m.apply_transform(tm.geometry.align_vectors([0,0,1],d));m.apply_translation((a+b)/2);r.add(m,material)

def statue(x,y,z=0,kind='toga'):
    r.box(x,y,z+.015,.19,.19,.03,MARBLE);r.box(x,y,z+.067,.135,.135,.074,MARBLE);r.box(x,y,z+.115,.17,.17,.025,MARBLE)
    if kind=='bust':
        r.cyl(x,y,z+.169,.035,.085,MARBLE);r.rock(x,y,z+.22,.063,.045,MARBLE);r.rock(x,y,z+.28,.039,.052,MARBLE);r.rock(x,y+.028,z+.28,.017,.019,MARBLE);return
    # Tapered robe with low-poly folds, shoulders, head, and posed arms.
    rings=[(.132,.056),(.19,.065),(.27,.043),(.35,.061),(.385,.040)]
    vv=[];ff=[];n=12
    for k,(zz,rad) in enumerate(rings):
        for j in range(n):
            t=j*math.tau/n;rr=rad*(1+.11*math.cos(j*3+k))
            vv.append([x+rr*math.cos(t),y+rr*.73*math.sin(t),z+zz])
    for k in range(len(rings)-1):
        for j in range(n):
            a=k*n+j;b=k*n+(j+1)%n;ff.extend([[a,b,b+n],[a,b+n,a+n]])
    r.add(tm.Trimesh(vertices=vv,faces=ff,process=False),MARBLE)
    r.rock(x,y,z+.415,.025,.028,MARBLE);r.rock(x,y,z+.453,.035,.046,MARBLE);r.rock(x,y+.029,z+.452,.014,.014,MARBLE)
    segment((x-.043,y,z+.355),(x-.077,y+.014,z+.265),.019,MARBLE)
    segment((x+.044,y,z+.355),(x+.083,y+.034,z+.327),.019,MARBLE)
    segment((x+.083,y+.034,z+.327),(x+.115,y+.054,z+.365),.016,MARBLE)

def mosaic(x,y,w,d,z=.008):
    # Border and contrasting geometric tesserae, actual colored mesh surfaces.
    r.box(x,y,z,w,d,.012,DARK)
    n=max(3,int(w/.035));m=max(3,int(d/.035));dx=w/n;dy=d/m
    for i in range(n):
        for j in range(m):
            a=(i+.5-n/2)/(n/2);b=(j+.5-m/2)/(m/2)
            if i in (0,n-1) or j in (0,m-1):c=MARBLE
            elif i in (1,n-2) or j in (1,m-2):c=RED if (i+j)%2 else GOLD
            elif abs(a)+abs(b)<.47:c=BLUE if (i+j)%2 else MARBLE
            elif abs(abs(a)+abs(b)-.68)<.18:c=RED
            else:c=MARBLE if (i+j)%2 else GOLD
            r.box(x+(i+.5-n/2)*dx,y+(j+.5-m/2)*dy,z+.008,dx*.94,dy*.94,.009,c)

def topiary(x,y,z,rng):
    r.box(x,y,z+.025,.14,.14,.05,MARBLE);r.cyl(x,y,z+.095,.024,.14,'57280E')
    for k in range(18):
        a=rng.random()*math.tau;rr=rng.uniform(0,.063)
        r.rock(x+rr*math.cos(a),y+rr*math.sin(a),z+.20+rng.uniform(-.035,.045),.045,.05,rng.choice(['43600D','60712C','99AA0C']))

def formal_garden(x,y,w,d,rng,sculpture=True):
    r.box(x,y,.014,w,d,.028,MARBLE);r.box(x,y,.031,w-.035,d-.035,.012,GRASS)
    # Paired beds separated by a narrow inlaid walk.
    if w>=.36:
        mosaic(x,y,.10,d-.05,.041)
        for s in [-1,1]:
            xx=x+s*(w*.29);bw=w*.32
            for yy in np.linspace(y-d/2+.07,y+d/2-.07,max(2,int(d/.10))):
                r.rock(xx,yy,.085,min(.052,bw*.47),.05,'43600D')
                r.rock(xx,yy,.115,.033,.031,rng.choice(['60712C','99AA0C']))
                if rng.random()<.8:r.rock(xx,yy,.145,.022,.018,rng.choice(['B94F69','EF92A4','D56D72']))
    else:
        for yy in np.linspace(y-d/2+.065,y+d/2-.065,max(2,int(d/.085))):
            r.rock(x,yy,.09,.05,.05,'43600D');r.rock(x,yy,.13,.026,.024,'EF92A4')
    if sculpture and w>=.30 and d>=.36:statue(x,y+d*.22,.042,'bust' if w<.44 else 'toga')

def grand_portico(x,y,z,w,depth=.23,cover=True):
    # Front edge columns flank a clear central doorway corridor.
    w=min(w,.78);front=y+depth-.052
    r.box(x,y+depth/2,z-.016,w+.04,depth,.032,MARBLE)
    for s in [-1,1]:
        column(x+s*(w/2-.058),front,z,.49)
    r.box(x,y+depth/2,z+.505,w+.035,depth+.03,.032,MARBLE)
    r.box(x,front,z+.536,w+.055,.09,.035,MARBLE)
    for t in np.linspace(-w/2+.045,w/2-.045,max(3,int(w/.08))):r.box(x+t,front+.048,z+.501,.032,.025,.029,MARBLE)
    if cover:
        r.box(x,y+depth/2,z+.56,w+.07,depth+.055,.025,'DEAE82')
        # triangular pediment on front, real mesh
        vv=[[x-w/2,front+.07,z+.57],[x+w/2,front+.07,z+.57],[x,front+.07,z+.66],[x-w/2,front+.025,z+.57],[x+w/2,front+.025,z+.57],[x,front+.025,z+.66]]
        r.add(tm.Trimesh(vertices=vv,faces=[[0,1,2],[3,5,4],[0,3,4],[0,4,1],[1,4,5],[1,5,2],[0,2,5],[0,5,3]],process=False),MARBLE)
        for s in [-1,1]:segment((x+s*w/2,front+.076,z+.57),(x,front+.076,z+.66),.014,MARBLE)
        r.rock(x,front+.08,z+.604,.025,.026,GOLD)

def covered_gallery(x,y,w,d,z,rng):
    # Marble colonnade with solid, shallow tiled canopy. No changes to terrace guardrails.
    for a in [-1,1]:
        for b in [-1,1]:column(x+a*(w/2-.06),y+b*(d/2-.06),z,.46)
    r.box(x,y,z+.47,w+.03,d+.03,.05,MARBLE)
    for a in np.linspace(x-w/2+.03,x+w/2-.03,max(2,int(w/.075))):
        for b in np.linspace(y-d/2+.03,y+d/2-.03,max(2,int(d/.09))):
            r.box(a,b,z+.51,.073,.088,.033,'D35628')
    dec.hanging_vine(x,y+d/2,z+.48,w*.84,rng,drop=.13)
