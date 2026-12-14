import numpy as np
from scipy.sparse import coo_matrix
from scipy.sparse.csgraph import connected_components
def components(P, tol=1e-5):
    """P: (T,3,3) triangle soup -> label per triangle (pieces sharing welded vertices)."""
    T=len(P); v=P.reshape(-1,3); key=np.round(v/tol).astype(np.int64)
    _,inv=np.unique(key,axis=0,return_inverse=True); inv=inv.ravel()
    nv=inv.max()+1; tri=np.repeat(np.arange(T),3)
    # bipartite triangle-vertex graph
    A=coo_matrix((np.ones(3*T),(tri,inv+T)),shape=(T+nv,T+nv))
    n,lab=connected_components(A,directed=False)
    return lab[:T], inv.reshape(T,3)
