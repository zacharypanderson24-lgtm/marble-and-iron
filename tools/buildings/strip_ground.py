"""Remove a baked ground plate from finished .mimesh models, so the terrain shows under and around them.
Owner rule (2026-12-14): unless a building has a real foundation, the ground is whatever the terrain is.
Drops every triangle lying entirely below a height (default 0.03 units, Unity Y up): the ground plate,
yard paving and flat ground details. Foundations, plinths, steps and podiums rise above it and are kept.
  python strip_ground.py <Models folder> <catalog.json> <id prefix or id> [...]   [--below 0.03]
Updates triangle/vertex counts and bounds in the catalog."""
import sys, gzip, struct, io, json, os, numpy as np
sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
import mimesh


def write(path, d, P, N, U, S, C, I, slots):
    fmt = 16 if len(P) <= 65535 else 32
    bmin, bmax = P.min(0), P.max(0)
    b = io.BytesIO(); b.write(b'MIM2'); b.write(struct.pack('<IIIII', 2, len(P), I.size, fmt, len(slots)))
    b.write(struct.pack('<6f', *bmin, *bmax)); b.write(slots.astype(np.float32).tobytes())
    for arr in (P.astype(np.float32), N, U.astype(np.float32), S.astype(np.uint16), C): b.write(np.ascontiguousarray(arr).tobytes())
    b.write(I.astype(np.uint16 if fmt == 16 else np.uint32).tobytes())
    with open(path, 'wb') as fh, gzip.GzipFile(fileobj=fh, mode='wb', compresslevel=9, mtime=0, filename='') as f: f.write(b.getvalue())
    return bmin, bmax


def strip(path, below):
    raw = gzip.open(path, 'rb').read()
    ver, nv, ni, fmt, ns = struct.unpack_from('<IIIII', raw, 4); o = 48
    slots = np.frombuffer(raw, np.float32, ns * 4, o).reshape(ns, 4); o += ns * 16
    P = np.frombuffer(raw, np.float32, nv * 3, o).reshape(nv, 3); o += nv * 12
    N = np.frombuffer(raw, np.int8, nv * 4, o).reshape(nv, 4); o += nv * 4
    U = np.frombuffer(raw, np.float32, nv * 2, o).reshape(nv, 2); o += nv * 8
    S = np.frombuffer(raw, np.uint16, nv, o); o += nv * 2
    C = np.frombuffer(raw, np.uint8, nv * 4, o).reshape(nv, 4); o += nv * 4
    I = np.frombuffer(raw, np.uint16 if fmt == 16 else np.uint32, ni, o).reshape(-1, 3)
    keep = P[I][:, :, 1].max(1) >= below
    I = I[keep]; used, inv = np.unique(I, return_inverse=True)
    I2 = inv.reshape(-1, 3).astype(np.uint32)
    bmin, bmax = write(path, None, P[used], N[used], U[used], S[used], C[used], I2, slots)
    return len(used), len(I2), bmin, bmax, int((~keep).sum())


if __name__ == '__main__':
    args = sys.argv[1:]; below = .03
    if '--below' in args: i = args.index('--below'); below = float(args[i + 1]); del args[i:i + 2]
    models, catp, prefixes = args[0], args[1], args[2:]
    cat = json.load(open(catp))
    for m in cat['models']:
        if not any(m['id'].startswith(p) for p in prefixes): continue
        v, t, bmin, bmax, gone = strip(f"{models}/{m['id']}.mimesh", below)
        m.update(vertices=v, triangles=t, boundsMin=[round(float(x), 4) for x in bmin], boundsMax=[round(float(x), 4) for x in bmax])
        print(m['id'], 'removed', gone, 'triangles, now', t)
    json.dump(cat, open(catp, 'w'), indent=1)
