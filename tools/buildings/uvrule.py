import numpy as np
def project(P):
    """Original generator rule: drop the face's dominant normal axis, keep the other two coords (z-up source)."""
    n=np.cross(P[:,1]-P[:,0],P[:,2]-P[:,0]); ax=np.argmax(abs(n),1)
    proj=np.zeros(P.shape[:2]+(2,))
    for a in range(3):
        d=[j for j in range(3) if j!=a]; s=ax==a; proj[s]=P[s][:,:,d]
    return proj
def fit(P,U):
    """Returns (scale, fraction of faces matching) for the rule U = (s*u, 1 - s*v) (trimesh flips V on export)."""
    proj=project(P); m=abs(proj[...,0])>1e-3
    if m.sum()==0: return None,0.0
    s=np.median(U[...,0][m]/proj[...,0][m])
    pred=np.stack([proj[...,0]*s, 1-proj[...,1]*s],-1)
    good=np.abs(U-pred).max(axis=(1,2))<2e-3
    return float(s), float(good.mean())
def make(P,s):
    proj=project(P); return np.stack([proj[...,0]*s, 1-proj[...,1]*s],-1)
