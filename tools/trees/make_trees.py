"""Makes the forest's tree models (.mimesh) procedurally, in the look of the building art.

Each tree is a trunk (and limbs) of tapered six-sided segments with the atlas's dark-wood bark, and a canopy of
leaf clumps: slightly lumpy spheres textured with the atlas's leaf pattern (the one the buildings' ivy and gardens
use), smooth-shaded from the canopy's centre so a crown reads as one soft mass, and darker underneath and
inside. Six Mediterranean species, three variants each (the 11/29/57 numbers are the variants' seeds, as in the
old file names), LOD0 and LOD1 (fewer facets). Output replaces Assets/MarbleIron/Art/Buildings/Models/tree_*.mimesh
under the same names, so the catalogue entries and Unity GUIDs stay, and updates the tree entries in catalog.json.

    python make_trees.py ../../Assets/MarbleIron/Art/Buildings        # numpy only

Frame (as the other models): Unity axes, y up, origin at the tile centre on the ground; 1 unit = 1 tile = 8 m.
"""
import sys, os, io, gzip, json, struct
import numpy as np

sys.path.insert(0, os.path.join(os.path.dirname(os.path.abspath(__file__)), '..', 'buildings'))
MAGIC = b'MIM2'; VERSION = 2
ATLAS = 1024

def slot(x, y, w, h):
    """Atlas rect from PNG pixel coordinates of a texture's inner square -> Unity UV rect (origin bottom left)."""
    return np.array([x / ATLAS, (ATLAS - y - h) / ATLAS, w / ATLAS, h / ATLAS], np.float32)

LEAVES = slot(16, 656, 32, 32)      # leaf pattern (ivy, hedges, gardens)
LEAVES_PLAIN = slot(80, 656, 32, 32)  # light plain green
FOLIAGE = slot(472, 408, 48, 48)    # pale mottled stone, near white: tinted per species it reads as dappled leaves
FOLIAGE_MEAN = np.array([226.0, 218.0, 200.0])
def leaf(rgb):
    """Vertex tint that gives the leaf colour rgb on the pale FOLIAGE texture."""
    return np.clip(np.array(rgb, float) * 255.0 / FOLIAGE_MEAN, 0, 255)
BARK = slot(16, 528, 32, 32)        # light brown pixel texture
LEAF_UV = 2.5                  # repeats per unit: about 120 texels per unit, as the buildings
BARK_UV = 120 / 32

M64 = (1 << 64) - 1
def mix(x):
    x = (x + 0x9E3779B97F4A7C15) & M64
    x = ((x ^ (x >> 30)) * 0xBF58476D1CE4E5B9) & M64
    x = ((x ^ (x >> 27)) * 0x94D049BB133111EB) & M64
    return x ^ (x >> 31)

class Rng:
    def __init__(self, seed): self.s = mix(seed)
    def u(self):
        self.s = mix(self.s); return (self.s >> 11) / float(1 << 53)
    def r(self, a, b): return a + (b - a) * self.u()
    def i(self, n): return int(self.u() * n) % n

def icosphere(sub):
    t = (1 + 5 ** 0.5) / 2
    V = [(-1, t, 0), (1, t, 0), (-1, -t, 0), (1, -t, 0), (0, -1, t), (0, 1, t), (0, -1, -t), (0, 1, -t),
         (t, 0, -1), (t, 0, 1), (-t, 0, -1), (-t, 0, 1)]
    F = [(0, 11, 5), (0, 5, 1), (0, 1, 7), (0, 7, 10), (0, 10, 11), (1, 5, 9), (5, 11, 4), (11, 10, 2), (10, 7, 6),
         (7, 1, 8), (3, 9, 4), (3, 4, 2), (3, 2, 6), (3, 6, 8), (3, 8, 9), (4, 9, 5), (2, 4, 11), (6, 2, 10),
         (8, 6, 7), (9, 8, 1)]
    V = [np.array(v, float) / np.linalg.norm(v) for v in V]
    for _ in range(sub):
        cache = {}; NF = []
        def mid(a, b):
            k = (min(a, b), max(a, b))
            if k not in cache:
                m = V[a] + V[b]; V.append(m / np.linalg.norm(m)); cache[k] = len(V) - 1
            return cache[k]
        for a, b, c in F:
            ab, bc, ca = mid(a, b), mid(b, c), mid(c, a)
            NF += [(a, ab, ca), (b, bc, ab), (c, ca, bc), (ab, bc, ca)]
        F = NF
    return np.array(V), np.array(F)

SPHERES = {s: icosphere(s) for s in (0, 1)}

def planar_uv(p, n, scale):
    """The building models' UV rule: drop the normal's main axis."""
    a = np.abs(n)
    if a[0] >= a[1] and a[0] >= a[2]: return np.array([p[2], p[1]]) * scale
    if a[1] >= a[2]: return np.array([p[0], p[2]]) * scale
    return np.array([p[0], p[1]]) * scale

class Builder:
    def __init__(self):
        self.P = []; self.N = []; self.U = []; self.R = []; self.C = []; self.I = []
    def vert(self, p, n, uv, rect, col):
        self.P.append(p); self.N.append(n); self.U.append(uv); self.R.append(rect); self.C.append(col)
        return len(self.P) - 1

    def clump(self, centre, radii, crown_centre, tint, rng, sub, lumps=0.2, crown=None, rect=FOLIAGE):
        """A leaf clump. Normals blend the clump's own outward direction with the crown's, for soft shading."""
        V, F = SPHERES[sub]
        k = rng.r(0, 6.28)
        cb, ch = crown
        idx = []
        for v in V:
            bump = 1 + lumps * np.sin(5.1 * v[0] + k) * np.sin(4.3 * v[1] + 2 * k) * np.sin(4.7 * v[2] - k)
            p = centre + v * radii * bump
            own = v / np.linalg.norm(v)
            out = p - crown_centre; out = out / max(np.linalg.norm(out), 1e-6)
            n = own * 0.45 + out * 0.55; n /= np.linalg.norm(n)
            # darker low in the crown and on the inside, lighter on top
            hgt = np.clip((p[1] - cb) / max(ch, 1e-3), 0, 1)
            inside = np.clip(np.linalg.norm((p - crown_centre)[[0, 2]]) / max(np.linalg.norm(radii) * 1.2, 1e-3), 0, 1)
            ao = 0.5 + 0.42 * hgt ** 1.3 + 0.16 * inside
            col = np.clip(np.array(tint) * ao, 0, 255)
            idx.append((p, n, col))
        # flat-UV per face (planar rule needs a face normal), smooth normals per vertex
        for a, b, c in F:
            pa, pb, pc = idx[a][0], idx[b][0], idx[c][0]
            fn = np.cross(pb - pa, pc - pa)
            if fn @ (pa + pb + pc - 3 * centre) < 0: b, c = c, b; pb, pc = pc, pb
            fn = np.cross(pb - pa, pc - pa); fn /= max(np.linalg.norm(fn), 1e-9)
            for j in (a, b, c):
                p, n, col = idx[j]
                self.I.append(self.vert(p, n, planar_uv(p, fn, LEAF_UV), rect, col))

    def limb(self, pts, radii, tint, sides=6):
        """Tapered tube through pts (list of 3D points) with radii per point; flat-shaded bark."""
        pts = [np.array(p, float) for p in pts]
        if len(radii) == len(pts) - 1: radii = [radii[0] * 1.35] + list(radii)   # trunk with a root flare
        rings = []
        for i, p in enumerate(pts):
            d = (pts[min(i + 1, len(pts) - 1)] - pts[max(i - 1, 0)]); d /= np.linalg.norm(d)
            a = np.cross(d, [0, 0, 1.0]);
            if np.linalg.norm(a) < 1e-3: a = np.cross(d, [1.0, 0, 0])
            a /= np.linalg.norm(a); b = np.cross(d, a)
            rings.append([p + (a * np.cos(t) + b * np.sin(t)) * radii[i] for t in np.linspace(0, 2 * np.pi, sides, endpoint=False)])
        for i in range(len(rings) - 1):
            for s in range(sides):
                q = [rings[i][s], rings[i][(s + 1) % sides], rings[i + 1][(s + 1) % sides], rings[i + 1][s]]
                for tri in ((0, 1, 2), (0, 2, 3)):
                    A, B, C = q[tri[0]], q[tri[1]], q[tri[2]]
                    n = np.cross(B - A, C - A); n /= max(np.linalg.norm(n), 1e-9)
                    mid = (A + B + C) / 3
                    axis = pts[i] + (pts[i + 1] - pts[i]) * 0.5
                    if n @ (mid - axis) < 0: n = -n; B, C = C, B
                    shade = 0.85 + 0.15 * (i / max(1, len(rings) - 1))
                    for P in (A, B, C):
                        self.I.append(self.vert(P, n, planar_uv(P, n, BARK_UV), BARK, np.array(tint) * shade))

    def mesh(self):
        P = np.array(self.P, np.float32); N = np.array(self.N, np.float32); U = np.array(self.U, np.float32)
        R = np.array(self.R, np.float32); C = np.clip(np.round(np.array(self.C)), 0, 255).astype(np.uint8)
        C = np.concatenate([C, np.full((len(C), 1), 255, np.uint8)], 1)
        return P, N, U, R, C, np.array(self.I, np.int64)

# ---- species -------------------------------------------------------------------------------------------------

def crown_cluster(b, rng, centre, spread, count0, rmin, rmax, flat, tint, sub, crown, plain=0.0):
    count = int(count0 * 1.7)
    for _ in range(count):
        d = rng.r(0, 1) ** 0.6
        a = rng.r(0, 6.28)
        off = np.array([np.cos(a) * spread[0] * 1.2 * d, rng.r(-1, 1) * spread[1], np.sin(a) * spread[0] * 1.2 * d])
        r = rng.r(rmin, rmax) * 0.9
        t = np.array(tint) * rng.r(0.86, 1.08) * np.array([rng.r(0.95, 1.05), 1, rng.r(0.95, 1.05)])
        b.clump(centre + off, np.array([r, r * flat, r]), centre, t, rng, sub, crown=crown, rect=FOLIAGE)

def trunk_path(base, top, rng, bend, segs=4):
    pts = [base - np.array([0, 0.05, 0])]
    side = np.array([rng.r(-1, 1), 0, rng.r(-1, 1)])
    for i in range(segs + 1):
        t = i / segs
        p = base + (top - base) * t + side * bend * np.sin(t * np.pi) * rng.r(0.6, 1.2)
        pts.append(p if i else p + np.array([0, 0.04, 0]))
    return pts

BARK_TINT = (140, 150, 186)

def olive(rng, sub):
    b = Builder(); h = rng.r(0.66, 0.80)
    top = np.array([rng.r(-0.05, 0.05), 0.24, rng.r(-0.05, 0.05)])
    b.limb(trunk_path(np.zeros(3), top, rng, 0.05, 3), [0.06, 0.045, 0.04, 0.038], BARK_TINT)
    centre = np.array([0, h - 0.16, 0])
    for k in range(rng.i(2) + 2):
        a = rng.r(0, 6.28) + k * 2.1
        end = centre + np.array([np.cos(a) * 0.14, rng.r(-0.04, 0.02), np.sin(a) * 0.14])
        b.limb([top, (top + end) / 2 + [0, 0.04, 0], end], [0.04, 0.03, 0.02], BARK_TINT, 5)
    crown = (centre[1] - 0.18, 0.36)
    crown_cluster(b, rng, centre, (0.28, 0.07), 14, 0.10, 0.15, 0.8, leaf((110, 128, 96)), sub, crown)
    return b

def holm_oak(rng, sub):
    b = Builder(); h = rng.r(0.80, 0.94)
    top = np.array([0, 0.27, 0])
    b.limb(trunk_path(np.zeros(3), top, rng, 0.03, 3), [0.05, 0.036, 0.032, 0.03], BARK_TINT)
    centre = np.array([rng.r(-0.03, 0.03), h - 0.24, rng.r(-0.03, 0.03)])
    b.limb([top, centre], [0.04, 0.03], BARK_TINT, 5)
    crown = (centre[1] - 0.24, 0.5)
    crown_cluster(b, rng, centre, (0.20, 0.11), 13, 0.15, 0.21, 0.9, leaf((68, 100, 52)), sub, crown)
    return b

def oak(rng, sub):
    b = Builder(); h = rng.r(0.90, 1.05)
    top = np.array([0, 0.32, 0])
    b.limb(trunk_path(np.zeros(3), top, rng, 0.04, 3), [0.055, 0.04, 0.036, 0.032], BARK_TINT)
    centre = np.array([rng.r(-0.03, 0.03), h - 0.28, rng.r(-0.03, 0.03)])
    for k in range(3):
        a = rng.r(0, 6.28) + k * 2.1
        end = centre + np.array([np.cos(a) * 0.16, rng.r(-0.05, 0.05), np.sin(a) * 0.16])
        b.limb([top, end], [0.04, 0.025], BARK_TINT, 5)
    crown = (centre[1] - 0.26, 0.56)
    crown_cluster(b, rng, centre, (0.25, 0.12), 15, 0.15, 0.21, 0.85, leaf((112, 146, 72)), sub, crown)
    return b

def stone_pine(rng, sub):
    b = Builder(); h = rng.r(1.15, 1.35)
    top = np.array([rng.r(-0.08, 0.08), h - 0.20, rng.r(-0.08, 0.08)])
    b.limb(trunk_path(np.zeros(3), top, rng, 0.06, 5), [0.045, 0.034, 0.032, 0.03, 0.028, 0.025], (150, 146, 172))
    centre = top + np.array([0, 0.08, 0])
    for k in range(3):
        a = rng.r(0, 6.28) + k * 2.1
        end = centre + np.array([np.cos(a) * 0.2, 0.02, np.sin(a) * 0.2])
        b.limb([top - [0, 0.06, 0], end], [0.03, 0.02], (150, 146, 172), 5)
    crown = (centre[1] - 0.08, 0.2)
    crown_cluster(b, rng, centre + [0, 0.03, 0], (0.30, 0.03), 14, 0.14, 0.19, 0.42, leaf((84, 118, 60)), sub, crown)
    return b

def aleppo_pine(rng, sub):
    b = Builder(); h = rng.r(1.0, 1.2)
    lean = np.array([rng.r(-0.15, 0.15), 0, rng.r(-0.15, 0.15)])
    top = np.array([0, h - 0.18, 0]) + lean
    pts = trunk_path(np.zeros(3), top, rng, 0.08, 5)
    b.limb(pts, [0.04, 0.03, 0.028, 0.025, 0.02, 0.015], (146, 148, 176))
    crown = (h * 0.45, h * 0.6)
    for k, t in enumerate(np.linspace(0.45, 1.0, 5)):
        p = pts[0] + (pts[-1] - pts[0]) * t
        a = rng.r(0, 6.28)
        c = p + np.array([np.cos(a) * 0.12, 0.02, np.sin(a) * 0.12])
        if t < 0.99: b.limb([p, c], [0.02, 0.012], (146, 148, 176), 4)
        crown_cluster(b, rng, c, (0.09, 0.04), 3, 0.09, 0.14, 0.6, leaf((118, 142, 86)), sub, crown)
    return b

def cypress(rng, sub):
    b = Builder(); h = rng.r(1.35, 1.6)
    b.limb([np.zeros(3), np.array([0, 0.25, 0])], [0.04, 0.035], BARK_TINT)
    crown = (0.12, h - 0.12)
    n = 9
    for k in range(n):
        t = k / (n - 1)
        y = 0.25 + t * (h - 0.4)
        r = 0.15 * (1 - t) ** 0.8 + 0.035
        c = np.array([rng.r(-0.015, 0.015), y, rng.r(-0.015, 0.015)])
        b.clump(c, np.array([r, 0.17, r]), np.array([0, y, 0]), leaf((50, 82, 46)) * rng.r(0.94, 1.05), rng, sub, crown=crown)
    return b

SPECIES = {'Olive': olive, 'HolmOak': holm_oak, 'DeciduousOak': oak, 'StonePine': stone_pine,
           'AleppoPine': aleppo_pine, 'Cypress': cypress}
VARIANTS = (11, 29, 57)

def build(species, variant, lod):
    seed = (hash_str(species) * 131 + variant) & M64
    rng = Rng(seed)
    return SPECIES[species](rng, 1 if lod == 0 else 0).mesh()

def hash_str(s):
    h = 14695981039346656037
    for ch in s: h = ((h ^ ord(ch)) * 1099511628211) & M64
    return h

def write_mimesh(path, P, N, U, R, C, I):
    slots, S = np.unique(R, axis=0, return_inverse=True); S = S.ravel().astype(np.uint16)
    Nq = np.zeros((len(N), 4), np.int8); Nq[:, :3] = np.clip(np.round(N * 127), -127, 127)
    key = np.concatenate([np.round(P, 5), Nq[:, :3].astype(np.float32), np.round(U, 5), S[:, None].astype(np.float32), C.astype(np.float32)], 1)
    _, first, inv = np.unique(key, axis=0, return_index=True, return_inverse=True); inv = inv.ravel()
    P, Nq, U, S, C = P[first], Nq[first], U[first], S[first], C[first]
    I = inv[I.ravel()].astype(np.uint32)
    fmt = 16 if len(P) <= 65535 else 32
    bmin = P.min(0); bmax = P.max(0)
    body = io.BytesIO()
    body.write(MAGIC); body.write(struct.pack('<IIIII', VERSION, len(P), len(I), fmt, len(slots)))
    body.write(struct.pack('<6f', *bmin, *bmax)); body.write(slots.astype(np.float32).tobytes())
    for arr in (P.astype(np.float32), Nq, U.astype(np.float32), S, C): body.write(np.ascontiguousarray(arr).tobytes())
    body.write(I.astype(np.uint16 if fmt == 16 else np.uint32).tobytes())
    with open(path, 'wb') as fh, gzip.GzipFile(fileobj=fh, mode='wb', compresslevel=9, mtime=0, filename='') as f:
        f.write(body.getvalue())
    return len(P), len(I) // 3, bmin, bmax

def main(folder):
    cat_path = os.path.join(folder, 'catalog.json')
    cat = json.load(open(cat_path))
    by_id = {m['id']: m for m in cat['models']}
    for sp in SPECIES:
        for v in VARIANTS:
            for lod in (0, 1):
                name = f'tree_{sp}{v}_LOD{lod}'
                nv, nt, bmin, bmax = write_mimesh(os.path.join(folder, 'Models', name + '.mimesh'), *build(sp, v, lod))
                e = by_id[name]
                e.update(triangles=int(nt), vertices=int(nv), trianglesOriginal=int(nt), source='tools/trees/make_trees.py',
                         boundsMin=[round(float(x), 4) for x in bmin], boundsMax=[round(float(x), 4) for x in bmax])
                print(name, nt, 'triangles', np.round(bmax - bmin, 2))
    with open(cat_path, 'w') as f: json.dump(cat, f, indent=1)

if __name__ == '__main__':
    main(sys.argv[1] if len(sys.argv) > 1 else os.path.join(os.path.dirname(os.path.abspath(__file__)), '..', '..', 'Assets', 'MarbleIron', 'Art', 'Buildings'))
