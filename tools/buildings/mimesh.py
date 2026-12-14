import gzip, struct, numpy as np
def read(path):
    b=gzip.open(path,'rb').read(); assert b[:4]==b'MIM2'
    ver,nv,ni,fmt,ns=struct.unpack_from('<IIIII',b,4); o=24
    bmin=np.array(struct.unpack_from('<3f',b,o)); bmax=np.array(struct.unpack_from('<3f',b,o+12)); o+=24
    slots=np.frombuffer(b,np.float32,ns*4,o).reshape(ns,4); o+=ns*16
    P=np.frombuffer(b,np.float32,nv*3,o).reshape(nv,3); o+=nv*12
    N=np.frombuffer(b,np.int8,nv*4,o).reshape(nv,4)[:,:3]/127.0; o+=nv*4
    U=np.frombuffer(b,np.float32,nv*2,o).reshape(nv,2); o+=nv*8
    S=np.frombuffer(b,np.uint16,nv,o); o+=nv*2
    C=np.frombuffer(b,np.uint8,nv*4,o).reshape(nv,4); o+=nv*4
    I=np.frombuffer(b,np.uint16 if fmt==16 else np.uint32,ni,o).reshape(-1,3); o+=ni*(2 if fmt==16 else 4)
    assert o==len(b), (o,len(b))
    return dict(P=P,N=N,U=U,rect=slots[S],C=C,I=I,bmin=bmin,bmax=bmax)
