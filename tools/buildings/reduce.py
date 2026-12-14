"""Reduce a Marble & Iron building GLB while keeping its look.
Works in the source frame (z up). Returns per-material triangle soups with UVs."""
import numpy as np, pyfqmr
import glbio, comps, uvrule, planar, trimesh

P_DEG=40.4208
VIEWS=[]
for yaw in (45,135,225,315):
    p=np.radians(P_DEG); y=np.radians(yaw)
    VIEWS.append(np.array([np.cos(p)*np.cos(y), np.cos(p)*np.sin(y), -np.sin(p)]))  # view directions (any 4 quarter turns)
VIEWS=np.array(VIEWS)

LEAF={'foliage','flower'}

def octa(c,h,rot):
    d=np.array([[1,0,0],[-1,0,0],[0,1,0],[0,-1,0],[0,0,1],[0,0,-1]],float)
    R=np.array([[np.cos(rot),-np.sin(rot),0],[np.sin(rot),np.cos(rot),0],[0,0,1]])
    v=(d@R.T)*h+c
    f=[[0,2,4],[2,1,4],[1,3,4],[3,0,4],[2,0,5],[1,2,5],[3,1,5],[0,3,5]]
    return v[np.array(f)]
def tetra(c,h,rot):
    """Four-sided spindle: square cross-section ring at mid height, apexes top and bottom -> 8 faces would be octa; this is
    a 3-sided bipyramid (6 faces) squashed to 4 by dropping the hidden bottom pair."""
    ang=rot+np.array([0,2*np.pi/3,4*np.pi/3]); ring=np.stack([np.cos(ang)*h[0],np.sin(ang)*h[1],np.zeros(3)],1)+c
    top=c+[0,0,h[2]]; bot=c-[0,0,h[2]]
    tris=[[ring[0],ring[1],top],[ring[1],ring[2],top],[ring[2],ring[0],top],[ring[1],ring[0],bot]]
    return np.array(tris)
def icosa(c,h):
    t=(1+5**.5)/2
    v=np.array([[-1,t,0],[1,t,0],[-1,-t,0],[1,-t,0],[0,-1,t],[0,1,t],[0,-1,-t],[0,1,-t],[t,0,-1],[t,0,1],[-t,0,-1],[-t,0,1]],float)
    v/=np.linalg.norm(v[0]); v=v*h+c
    f=[[0,11,5],[0,5,1],[0,1,7],[0,7,10],[0,10,11],[1,5,9],[5,11,4],[11,10,2],[10,7,6],[7,1,8],[3,9,4],[3,4,2],[3,2,6],[3,6,8],[3,8,9],[4,9,5],[2,4,11],[6,2,10],[8,6,7],[9,8,1]]
    return v[np.array(f)]
def prism(a,b,r,k):
    ax=b-a; L=np.linalg.norm(ax); ax/=L
    u=np.cross(ax,[0,0,1] if abs(ax[2])<.9 else [1,0,0]); u/=np.linalg.norm(u); w=np.cross(ax,u)
    ang=np.linspace(0,2*np.pi,k,endpoint=False)+np.pi/k
    ring=np.cos(ang)[:,None]*u+np.sin(ang)[:,None]*w
    A=a+r*ring; B=b+r*ring; tris=[]
    for i in range(k):
        j=(i+1)%k; tris+= [[A[i],A[j],B[j]],[A[i],B[j],B[i]]]
    for i in range(1,k-1):
        tris+= [[A[0],A[i+1],A[i]],[B[0],B[i],B[i+1]]]
    return np.array(tris)

def tri_normals(T):
    n=np.cross(T[:,1]-T[:,0],T[:,2]-T[:,0]); l=np.linalg.norm(n,axis=1,keepdims=True); return n/np.maximum(l,1e-12), l[:,0]/2

def orient_closed(T,iv):
    """Make a closed piece's winding outward (signed volume > 0)."""
    vol=np.einsum('ij,ij->i',T[:,0],np.cross(T[:,1],T[:,2])).sum()
    if vol<0: T=T[:,[0,2,1]]
    return T

def is_closed(iv):
    e=np.sort(np.concatenate([iv[:,[0,1]],iv[:,[1,2]],iv[:,[2,0]]]),axis=1)
    _,c=np.unique(e,axis=0,return_counts=True); return bool((c==2).all())

def simplify(T, threshold):
    v=T.reshape(-1,3); key=np.round(v/1e-5).astype(np.int64)
    _,first,inv=np.unique(key,axis=0,return_index=True,return_inverse=True)
    V=v[first]; F=inv.reshape(-1,3).astype(np.int32)
    F=F[(F[:,0]!=F[:,1])&(F[:,1]!=F[:,2])&(F[:,0]!=F[:,2])]
    s=pyfqmr.Simplify(); s.setMesh(V,F)
    s.simplify_mesh_lossless(verbose=False, epsilon=threshold, max_iterations=200)
    V2,F2,_=s.getMesh()
    return V2[F2]

def simplify_target(T, ratio):
    v=T.reshape(-1,3); key=np.round(v/1e-5).astype(np.int64)
    _,first,inv=np.unique(key,axis=0,return_index=True,return_inverse=True)
    V=v[first]; F=inv.reshape(-1,3).astype(np.int32)
    F=F[(F[:,0]!=F[:,1])&(F[:,1]!=F[:,2])&(F[:,0]!=F[:,2])]
    s=pyfqmr.Simplify(); s.setMesh(V,F)
    s.simplify_mesh(target_count=max(4,int(len(F)*ratio)), aggressiveness=7, preserve_border=True, verbose=False)
    V2,F2,_=s.getMesh(); return V2[F2]
def candidates(T,threshold,closed):
    """Most aggressive first; the caller keeps the first one that passes the fidelity check."""
    for r in (0.15,0.25,0.4,0.6): yield simplify_target(T,r)
    yield simplify(T,threshold)

def boundary_points(T):
    v=T.reshape(-1,3); key=np.round(v/1e-5).astype(np.int64)
    _,first,inv=np.unique(key,axis=0,return_index=True,return_inverse=True); F=inv.reshape(-1,3)
    e=np.sort(np.concatenate([F[:,[0,1]],F[:,[1,2]],F[:,[2,0]]]),axis=1); ue,c=np.unique(e,axis=0,return_counts=True)
    b=ue[c==1]; V=v[first]
    return V, b
def seg_dist(p, A, B):
    ab=B-A; t=np.clip(np.einsum('pij,ij->pi',p[:,None,:]-A[None],ab)/np.maximum((ab*ab).sum(1),1e-18),0,1)
    q=A[None]+t[...,None]*ab[None]; return np.linalg.norm(p[:,None,:]-q,axis=2).min(1)
def faithful(T,S,closed,tol=0.004):
    """The simplified surface S stays within tol of T everywhere we can check, and open edges don't move."""
    if len(S)==0: return False
    S=S[np.linalg.norm(np.cross(S[:,1]-S[:,0],S[:,2]-S[:,0]),axis=1)>1e-12]
    if len(S)==0: return False
    m=trimesh.Trimesh(S.reshape(-1,3),np.arange(S.size//3).reshape(-1,3),process=False)
    V=np.unique(np.round(T.reshape(-1,3),6),axis=0)
    _,d,_=trimesh.proximity.closest_point(m,V)
    if d.max()>tol: return False
    if not closed:
        V0,b0=boundary_points(T); V1,b1=boundary_points(S)
        if len(b0)==0: return True
        if len(b1)==0: return False
        p0=V0[np.unique(b0)]; p1=V1[np.unique(b1)]
        if seg_dist(p0,V1[b1[:,0]],V1[b1[:,1]]).max()>tol: return False
        if seg_dist(p1,V0[b0[:,0]],V0[b0[:,1]]).max()>tol: return False
    return True

def reduce(prims, threshold=2e-5, leaf_scale=1.0, small_pieces=False):
    """prims from glbio.load. Returns list of dict(name, tex, texhash, pos(T,3,3), uv(T,3,2), color)."""
    out=[]; boxes=[]; work=[]
    for p in prims:
        P=p['pos']; U=p['uv']; Cc=p['color']
        s,frac=(uvrule.fit(P,U) if U is not None else (None,0))
        pieces=[]
        isbox=np.zeros(len(P),bool); i=0
        while i+12<=len(P):
            C=P[i:i+12].reshape(-1,3); u=np.unique(np.round(C,6),axis=0)
            if len(u)==8 and all(len(np.unique(u[:,a]))==2 for a in range(3)):
                isbox[i:i+12]=True
                T=P[i:i+12].copy(); T=orient_closed(T,None)
                boxes.append((u.min(0),u.max(0),len(work),len(pieces)))
                pieces.append(dict(T=T,UV=None if U is None else (U[i:i+12] if np.allclose(T,P[i:i+12]) else U[i:i+12][:,[0,2,1]]),closed=True,kind='box',
                                   C=None if Cc is None else np.broadcast_to(Cc[i:i+12].reshape(-1,4).mean(0),(12,3,4)).copy()))
                i+=12
            else: i+=1
        rest=np.where(~isbox)[0]
        lab,iv=comps.components(P[rest]) if len(rest) else (np.zeros(0,int),np.zeros((0,3),int))
        for L in np.unique(lab):
            idx=rest[lab==L]; T=P[idx]; ivL=iv[lab==L]; nv=len(np.unique(ivL)); nf=len(idx)
            kind='mesh'; newT=None
            ext=T.reshape(-1,3).max(0)-T.reshape(-1,3).min(0)
            if small_pieces and nf>4 and ext.max()<0.09:
                c=(T.reshape(-1,3).max(0)+T.reshape(-1,3).min(0))/2
                rot=(hash(tuple(np.round(c,3)))%628)/100.0
                newT=tetra(c,ext/2*np.array([1.45,1.45,1.0]),rot); kind="leaf"
            elif nf==80 and nv==42:
                c=(T.reshape(-1,3).max(0)+T.reshape(-1,3).min(0))/2; h=(T.reshape(-1,3).max(0)-T.reshape(-1,3).min(0))/2
                if p['name'] in LEAF:
                    rot=(hash(tuple(np.round(c,3)))%628)/100.0
                    newT=octa(c,h*1.12*leaf_scale,rot); kind='leaf'
                else:
                    newT=icosa(c,h); kind='ball'
            elif nf>=28 and nv>=18 and nf==4*((nv-2)//2) and nv%2==0 and (nv-2)//2>=7:
                k=(nv-2)//2
                n,area=tri_normals(T)
                # caps: the faces whose normals repeat most (parallel), cylinder axis
                cap=None
                for i in np.argsort(-area):
                    par=np.abs(n@n[i])>0.999
                    if par.sum()>=2*(k-2): cap=n[i]; break
                if cap is not None:
                    V=T.reshape(-1,3); t=V@cap; a_t,b_t=t.min(),t.max()
                    centre=V.mean(0); centre=centre-(centre@cap)*cap
                    radial=V-np.outer(V@cap,cap)-centre
                    r=np.linalg.norm(radial,axis=1).max()
                    newT=prism(centre+a_t*cap, centre+b_t*cap, r, 6); kind='cyl'
            elif nf>=24:
                kind='simp'
            if kind=='simp':
                # Boxes laid edge to edge share hidden internal faces; drop every face that appears twice.
                key=np.sort(ivL,axis=1); _,inv_k,cnt=np.unique(key,axis=0,return_inverse=True,return_counts=True)
                inner=cnt[inv_k.ravel()]>1
                if inner.any():
                    T=T[~inner]; ivL=ivL[~inner]; idx=idx[~inner]
                    newT=T
                cl=is_closed(ivL)
                for S in candidates(T,threshold,cl):
                    if len(S)<len(T) and faithful(T,S,closed=cl): newT=S; break
            closed=is_closed(ivL) if kind in ('box','mesh','simp') else True
            T2=newT if newT is not None else T
            UV2=None if (newT is not None or U is None) else U[idx]
            if closed: T2=orient_closed(T2,None)
            if Cc is None: C2=None
            elif newT is None: C2=Cc[idx].copy()
            else: C2=np.broadcast_to(Cc[idx].reshape(-1,4).mean(0),T2.shape[:2]+(4,)).copy()
            if newT is None and closed and len(T2) and not np.allclose(T2,P[idx]): C2=C2[:,[0,2,1]] if C2 is not None else None
            pieces.append(dict(T=T2,UV=UV2,closed=closed,kind=kind,C=C2))
        work.append(dict(p=p,s=s,pieces=pieces))
    # cull: closed pieces' faces that no preset view can see, and faces buried inside another box
    if boxes:
        bmin=np.array([b[0] for b in boxes]); bmax=np.array([b[1] for b in boxes]); bid=[(b[2],b[3]) for b in boxes]
    for wi,w in enumerate(work):
        for pi,pc in enumerate(w['pieces']):
            if not pc['closed']: continue
            T=pc['T']; n,_=tri_normals(T)
            keep=(n@VIEWS.T < -1e-6).any(axis=1)     # visible from at least one preset view
            if boxes:
                c=T.mean(1); pts=np.concatenate([T, c[:,None]],1)            # 3 corners + centre
                pts=pts+(c[:,None]-pts)*1e-3+n[:,None]*2e-3                  # nudge inward and off the surface
                inside=np.zeros(len(T),bool)
                for s0 in range(0,len(bmin),256):
                    lo=bmin[s0:s0+256]-1e-5; hi=bmax[s0:s0+256]+1e-5
                    q=pts[:,:,None,:]
                    ins=((q>=lo)&(q<=hi)).all(-1).all(1)            # (faces, boxes): all 4 points inside
                    for j,(a,b) in enumerate(bid[s0:s0+256]):
                        if a==wi and b==pi: ins[:,j]=False
                    inside|=ins.any(1)
                keep&=~inside
            pc['T']=T[keep]; pc['UV']=pc['UV'][keep] if pc['UV'] is not None else None
            if pc.get('C') is not None: pc['C']=pc['C'][keep]
    for w in work:
        bx=[pc for pc in w['pieces'] if pc['kind']=='box' and len(pc['T'])]
        if len(bx)>=4:
            T=np.concatenate([pc['T'] for pc in bx]); UVb=None
            n,_=tri_normals(T); off=np.einsum('ij,ij->i',n,T[:,0])
            key=np.column_stack([np.round(n,3),np.round(off,4)])
            _,g=np.unique(key,axis=0,return_inverse=True); g=g.ravel()
            Cb=None if bx[0].get('C') is None else np.concatenate([pc['C'] for pc in bx])
            merged=[]; mc=[]
            for gi in np.unique(g):
                sel=g==gi; G=T[sel]
                if Cb is not None:
                    # only merge faces of one colour, so colours stay where they were
                    cols=np.round(Cb[sel][:,0],3); _,cg=np.unique(cols,axis=0,return_inverse=True); cg=cg.ravel()
                    for ci in np.unique(cg):
                        Gc=G[cg==ci]; Gm=planar.merge_plane(Gc, n[sel][0]) if len(Gc)>=4 else Gc
                        merged.append(Gm); mc.append(np.broadcast_to(Cb[sel][cg==ci][0,0],Gm.shape[:2]+(4,)).copy())
                else:
                    if len(G)>=4: G=planar.merge_plane(G, n[sel][0])
                    merged.append(G)
            w['pieces']=[pc for pc in w['pieces'] if pc['kind']!='box']+[dict(T=np.concatenate(merged),UV=None,closed=True,kind='boxes',C=np.concatenate(mc) if mc else None)]
    for w in work:
        p=w['p']; Ts=[];Us=[]
        for pc in w['pieces']:
            if len(pc['T'])==0: continue
            Ts.append(pc['T'])
            if p['uv'] is None: Us.append(None)
            else: Us.append(pc['UV'] if pc['UV'] is not None else uvrule.make(pc['T'], w['s'] if w['s'] is not None else 1.0))
        if not Ts: continue
        T=np.concatenate(Ts); U=None if p['uv'] is None else np.concatenate(Us)
        col=None
        if p['color'] is not None:
            col=np.concatenate([pc['C'] for pc in w['pieces'] if len(pc['T'])])
        out.append(dict(name=p['name'],tex=p['tex'],texhash=p['texhash'],factor=p['factor'],pos=T,uv=U,color=col))
    return out
