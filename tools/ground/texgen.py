"""Procedural, seamlessly tiling ground textures in the style of the building atlas: soft pixel-art noise,
a few tones per material, stones with a light upper edge and a dark lower edge (light from -x,+z in UV space,
i.e. the game's sun). RGB = colour, A = height (used for height-blended transitions in the shader).
Each texture covers 4x4 tiles at 128 texels per tile, the building art's texel density."""
import numpy as np
from PIL import Image

N = 512

def fnoise(rng, n, scale_px, power=2.0):
    """Periodic smooth noise in [0,1]: white noise filtered in frequency space."""
    f = np.fft.fftfreq(n)[:, None] ** 2 + np.fft.fftfreq(n)[None, :] ** 2
    f = np.sqrt(f) * scale_px
    amp = np.exp(-(f ** power))
    w = rng.standard_normal((n, n))
    out = np.real(np.fft.ifft2(np.fft.fft2(w) * amp))
    out -= out.min(); out /= out.max()
    return out

def periodic_voronoi(rng, n, cells):
    """F1, F2 distances and cell id for random points, wrapped (tiles seamlessly)."""
    pts = rng.random((cells, 2)) * n
    yy, xx = np.mgrid[0:n, 0:n].astype(np.float32)
    f1 = np.full((n, n), 1e9, np.float32); f2 = np.full((n, n), 1e9, np.float32); idx = np.zeros((n, n), np.int32)
    for i, (px, py) in enumerate(pts):
        dx = np.abs(xx - px); dx = np.minimum(dx, n - dx)
        dy = np.abs(yy - py); dy = np.minimum(dy, n - dy)
        d = np.sqrt(dx * dx + dy * dy)
        closer = d < f1
        f2 = np.where(closer, f1, np.minimum(f2, d)); idx = np.where(closer, i, idx); f1 = np.where(closer, d, f1)
    return f1, f2, idx, pts

def shift(a, dx, dy): return np.roll(np.roll(a, dy, 0), dx, 1)

def quantize(img, palette):
    """Map each pixel to the nearest palette colour (pixel-art look)."""
    p = np.asarray(palette, np.float32)
    d = ((img[..., None, :] - p[None, None]) ** 2).sum(-1)
    return p[d.argmin(-1)]

def ramp(t, cols):
    """Piecewise-linear colour ramp."""
    cols = np.asarray(cols, np.float32); t = np.clip(t, 0, 1) * (len(cols) - 1)
    i = np.minimum(t.astype(int), len(cols) - 2); f = (t - i)[..., None]
    return cols[i] * (1 - f) + cols[i + 1] * f

def tufts(rng, n, count, length=(3, 6)):
    """Small grass blades: short strokes leaning a little, as a mask with per-pixel 'top of blade' marker."""
    m = np.zeros((n, n), np.float32); top = np.zeros((n, n), np.float32)
    for _ in range(count):
        x, y = rng.integers(0, n, 2); L = rng.integers(*length); lean = rng.choice([-1, 0, 0, 1])
        for k in range(L):
            xx = (x + (lean * k) // 3) % n; yy = (y - k) % n   # rows go down the image; blades point "up" (+v)
            m[yy, xx] = 1; top[yy, xx] = k / max(1, L - 1)
    return m, top

def grass(seed=1, dry=False):
    rng = np.random.default_rng(seed)
    big = fnoise(rng, N, 40); mid = fnoise(rng, N, 12); fine = rng.random((N, N))
    if not dry:
        pal = [(64, 94, 44), (78, 110, 50), (90, 124, 56), (102, 136, 62), (116, 148, 70), (140, 166, 84)]
    else:
        pal = [(112, 112, 64), (132, 128, 74), (148, 140, 84), (162, 152, 94), (176, 164, 106), (194, 180, 124)]
    t = 0.45 * big + 0.35 * mid + 0.20 * fine
    t = (t - t.min()) / (t.max() - t.min())
    col = ramp(t, pal[1:5])
    h = 0.5 * big + 0.3 * mid + 0.2 * fine
    # blades: lit tip, darker root
    m, top = tufts(rng, N, 5200 if not dry else 3600)
    tip = np.asarray(pal[5], np.float32); root = np.asarray(pal[0], np.float32)
    bl = (root * (1 - top[..., None]) + tip * top[..., None])
    col = np.where(m[..., None] > 0, bl, col); h = np.where(m > 0, 0.6 + 0.4 * top, h)
    # dark speckle under tufts, for depth
    under = (shift(m, 0, -1) > 0) & (m == 0)
    col = np.where(under[..., None], col * 0.86, col)
    if dry:
        # sparse green tufts and bare-earth specks in the dry meadow
        g, gt = tufts(rng, N, 900, (2, 5))
        col = np.where(g[..., None] > 0, ramp(gt, [(84, 110, 52), (118, 138, 66)]), col)
        earth = fnoise(rng, N, 6) > 0.78
        col = np.where((earth & (m == 0))[..., None], np.asarray((150, 124, 86), np.float32), col)
        h = np.where(earth, h * 0.6, h)
    else:
        # very sparse flowers: cream, pale yellow, a little pink (as on the building gardens)
        fl = rng.random((N, N)) < 0.0016
        fc = np.asarray([(236, 228, 196), (232, 208, 104), (214, 150, 156)], np.float32)[rng.integers(0, 3, (N, N))]
        col = np.where(fl[..., None], fc, col); h = np.where(fl, 1.0, h)
        col = np.where(shift(fl, 0, -1)[..., None], col * 0.8, col)
    full = pal + [(84, 110, 52), (118, 138, 66), (150, 124, 86), (236, 228, 196), (232, 208, 104), (214, 150, 156)]
    col = quantize(col, palette_expand(full))
    return col, h

def palette_expand(p):
    p = np.asarray(p, np.float32)
    return np.concatenate([p, p * 0.86, p * 0.8])

def stones_layer(rng, base_col, base_pal, stone_pal, cells, coverage, h_base, crack=False):
    """Rounded pale stones on a ground: lit upper-left edge, dark lower-right edge and contact shadow."""
    f1, f2, idx, pts = periodic_voronoi(rng, N, cells)
    edge = f2 - f1
    size = rng.uniform(0.5, 1.0, cells)[idx]
    keep = (rng.random(cells) < coverage)[idx]
    inside = keep & (edge > 7 * (1.2 - size))
    tone = rng.uniform(0, 1, cells)[idx]
    col = ramp(tone * 0.6 + 0.2 + 0.2 * fnoise(rng, N, 4), stone_pal[1:-1])
    # bevel: compare with neighbour offset toward the light (-x, +v): v up = row up in image
    lit = inside & ~shift(inside, 2, -2)        # pixel whose neighbour toward the sun is outside -> lit rim
    dark = inside & ~shift(inside, -2, 2)
    col = np.where(lit[..., None], np.asarray(stone_pal[-1], np.float32), col)
    col = np.where(dark[..., None], np.asarray(stone_pal[0], np.float32), col)
    out = np.where(inside[..., None], col, base_col)
    shadow = (~inside) & shift(inside, 2, -2) | (~inside) & shift(inside, 3, -3)
    out = np.where(shadow[..., None], base_col * 0.72, out)
    h = np.where(inside, 0.55 + 0.45 * np.clip(edge / 20, 0, 1), h_base)
    return out, h, inside

def shade(h, strength=6.0):
    """Lambert shading of a height map lit from -x, +v (upper left of the texture), 1.0 on flat ground."""
    gx = (shift(h, -1, 0) - shift(h, 1, 0)) * 0.5 * strength
    gy = (shift(h, 0, -1) - shift(h, 0, 1)) * 0.5 * strength   # rows grow downward = -v
    nx, ny, nz = -gx, gy, np.ones_like(h)
    L = np.array([-0.55, 0.45, 0.70]); L /= np.linalg.norm(L)
    n = np.sqrt(nx * nx + ny * ny + nz * nz)
    return (nx * L[0] + ny * L[1] + nz * L[2]) / n / L[2]

def boulders(rng, n, count, rmin, rmax):
    """Height map of rounded stones (wrapped), plus a mask."""
    h = np.zeros((n, n), np.float32)
    yy, xx = np.mgrid[0:n, 0:n].astype(np.float32)
    for _ in range(count):
        px, py = rng.random(2) * n; r = rng.uniform(rmin, rmax); sq = rng.uniform(0.6, 1.0); ang = rng.uniform(0, np.pi)
        dx = xx - px; dx = (dx + n / 2) % n - n / 2
        dy = yy - py; dy = (dy + n / 2) % n - n / 2
        u = dx * np.cos(ang) + dy * np.sin(ang); v = (-dx * np.sin(ang) + dy * np.cos(ang)) / sq
        d = np.sqrt(u * u + v * v) / r
        bump = np.sqrt(np.clip(1 - d * d, 0, 1)) * r / rmax
        h = np.maximum(h, bump)
    return h

def stony_ground(seed=3):
    """Quarry-stone deposits: packed earth and gravel with scattered pale limestone stones."""
    rng = np.random.default_rng(seed)
    big = fnoise(rng, N, 30); fine = rng.random((N, N))
    earth = [(112, 96, 72), (134, 116, 88), (152, 132, 100), (168, 148, 112)]
    hs = boulders(rng, N, 220, 3, 11)
    hs = np.where(hs > 0, hs + 0.08 * fnoise(rng, N, 3), 0)
    stone = hs > 0.02
    ground_h = 0.15 * big + 0.03 * fine
    h = np.where(stone, 0.35 + hs, ground_h)
    sh = shade(np.where(stone, hs * 14, ground_h * 3), 1.0)
    base = ramp(0.6 * big + 0.4 * fine, earth)
    grav = (rng.random((N, N)) < 0.06) & ~stone
    base = np.where(grav[..., None], np.asarray((182, 170, 148), np.float32), base)
    stone_pal = [(146, 136, 118), (176, 166, 146), (198, 188, 166), (220, 212, 192)]
    scol = ramp(0.55 + 0.25 * fnoise(rng, N, 5) - 0.1 * fine, stone_pal)
    col = np.where(stone[..., None], scol * np.clip(sh, 0.55, 1.25)[..., None], base)
    # contact shadow down-right of each stone
    cs = (~stone) & (shift(stone, 2, -2) | shift(stone, 1, -1))
    col = np.where(cs[..., None], col * 0.74, col)
    # dark outline like the atlas stones
    edge = stone & ~(shift(stone, 1, 0) & shift(stone, -1, 0) & shift(stone, 0, 1) & shift(stone, 0, -1))
    col = np.where(edge[..., None], np.asarray((104, 94, 80), np.float32), col)
    pal = earth + stone_pal + [(182, 170, 148), (104, 94, 80)]
    col = quantize(col, palette_expand(pal + [tuple(np.asarray(c) * 0.74) for c in earth] + [tuple(np.asarray(c) * 0.62) for c in stone_pal] + [tuple(np.minimum(255, np.asarray(c) * 1.12)) for c in stone_pal]))
    return col, h

def rock(seed=5):
    """Mountain rock: rugged limestone, ridges and ledges lit from the sun's side, dark crevices, pale scree."""
    rng = np.random.default_rng(seed)
    big = fnoise(rng, N, 110); mid = fnoise(rng, N, 34); small = fnoise(rng, N, 9); fine = rng.random((N, N))
    r1 = 1 - np.abs(fnoise(rng, N, 55) * 2 - 1); r2 = 1 - np.abs(fnoise(rng, N, 22) * 2 - 1)
    h = 0.40 * r1 ** 2 + 0.25 * r2 ** 2 + 0.2 * mid + 0.15 * big
    h = (h - h.min()) / (h.max() - h.min())
    ledges = np.floor(h * 7 + 0.8 * small) / 7
    hh = 0.65 * ledges + 0.35 * h
    sh = shade(hh, 60.0)
    pal = [(84, 78, 72), (116, 108, 98), (140, 132, 120), (162, 154, 140), (184, 176, 160), (206, 198, 182), (226, 220, 204)]
    t = 0.30 + 0.30 * h + 0.10 * big + 0.06 * fine + (sh - 1) * 0.55
    col = ramp(np.clip(t, 0, 1), pal)
    crev = (h < 0.16) | ((r1 < 0.05) & (fine < 0.7))
    col = np.where(crev[..., None], np.asarray(pal[0], np.float32), col)
    scree = (h < 0.3) & ~crev & (fine > 0.8)
    col = np.where(scree[..., None], np.asarray(pal[5], np.float32), col)
    # a few hardy green tufts in the cracks, like the building art's ivy
    tuft = (h < 0.22) & (small > 0.6) & (fine > 0.55) & ~crev
    col = np.where(tuft[..., None], np.asarray((92, 112, 60), np.float32), col)
    col = quantize(col, palette_expand(pal + [(92, 112, 60)]))
    return col, np.clip(h, 0, 1)

def road_dirt(seed=7):
    """Packed-earth road surface (D24 roads): warm trodden earth in the atlas's earth tones, soft worn patches,
    fine pale grit, a few small pebbles lit from the sun's side, and dark specks. Non-directional: the road
    shader adds the cart ruts along the road and cuts the ragged edge. A = edge noise (the shader moves the
    road's edge in and out by it, so the verge is uneven) mixed with the pebble heights."""
    rng = np.random.default_rng(seed)
    big = fnoise(rng, N, 36); mid = fnoise(rng, N, 10); fine = rng.random((N, N))
    earth = [(132, 104, 72), (152, 120, 84), (166, 134, 96), (178, 146, 106), (190, 158, 116), (202, 172, 130)]
    t = 0.45 * big + 0.35 * mid + 0.20 * fine
    t = (t - t.min()) / (t.max() - t.min())
    col = ramp(0.15 + 0.7 * t, earth[1:5])
    # trodden, paler dusty patches and darker damp ones
    dust = fnoise(rng, N, 20) > 0.66
    col = np.where(dust[..., None], col * 0.5 + np.asarray(earth[5], np.float32) * 0.5, col)
    damp = fnoise(rng, N, 16) < 0.22
    col = np.where(damp[..., None], col * 0.9, col)
    grit = rng.random((N, N)) < 0.05
    col = np.where(grit[..., None], np.asarray((194, 176, 146), np.float32), col)
    speck = rng.random((N, N)) < 0.025
    col = np.where(speck[..., None], np.asarray(earth[0], np.float32), col)
    # small pebbles, smaller and fewer than the stony ground's
    hs = boulders(rng, N, 150, 1.6, 4.0)
    stone = hs > 0.05
    sh = shade(hs * 10, 1.0)
    stone_pal = [(146, 136, 118), (176, 166, 146), (198, 188, 166), (220, 212, 192)]
    scol = ramp(0.5 + 0.3 * fnoise(rng, N, 4) - 0.1 * fine, stone_pal)
    col = np.where(stone[..., None], scol * np.clip(sh, 0.6, 1.2)[..., None], col)
    cs = (~stone) & (shift(stone, 1, -1) | shift(stone, 2, -2))
    col = np.where(cs[..., None], col * 0.78, col)
    edge = stone & ~(shift(stone, 1, 0) & shift(stone, -1, 0) & shift(stone, 0, 1) & shift(stone, 0, -1))
    col = np.where(edge[..., None], np.asarray((110, 96, 78), np.float32), col)
    pal = earth + stone_pal + [(194, 176, 146), (110, 96, 78)]
    col = quantize(col, palette_expand(pal + [tuple(np.asarray(c) * 0.9) for c in earth] + [tuple(np.asarray(c) * 0.78) for c in earth]))
    # edge noise: lumps a few texels to a tile across, plus single-texel jaggies
    e = 0.7 * fnoise(rng, N, 9) + 0.3 * fnoise(rng, N, 2.5)
    e = (e - e.min()) / (e.max() - e.min())
    return col, e

def road_ford(seed=8):
    """Stepping stones for a road across a ford: flat pale stones packed close, with water (A = 0) between."""
    rng = np.random.default_rng(seed)
    f1, f2, idx, pts = periodic_voronoi(rng, N, 260)
    gap = f2 - f1
    inside = gap > 5 + 3 * fnoise(rng, N, 6)
    keep = (rng.random(len(pts)) < 0.9)[idx]
    inside &= keep
    tone = rng.uniform(0, 1, len(pts))[idx]
    stone_pal = [(126, 118, 104), (156, 146, 128), (178, 168, 148), (198, 190, 170), (218, 210, 190)]
    col = ramp(0.25 + 0.5 * tone + 0.15 * fnoise(rng, N, 4), stone_pal[1:4])
    lit = inside & ~shift(inside, 2, -2)
    dark = inside & ~shift(inside, -2, 2)
    col = np.where(lit[..., None], np.asarray(stone_pal[-1], np.float32), col)
    col = np.where(dark[..., None], np.asarray(stone_pal[0], np.float32), col)
    wet = fnoise(rng, N, 12) < 0.3   # darker, wet stones here and there
    col = np.where((wet & inside)[..., None], col * 0.84, col)
    col = quantize(col, palette_expand(stone_pal))
    col = np.where(inside[..., None], col, 0)
    return col, inside.astype(np.float32)

def save(name, col, h, folder):
    a = np.clip(h * 255, 0, 255).astype(np.uint8)
    img = np.dstack([np.clip(col, 0, 255).astype(np.uint8), a])
    Image.fromarray(img, 'RGBA').save(f'{folder}/{name}.png')
    return img

def build(folder):
    import os; os.makedirs(folder, exist_ok=True)
    out = {}
    out['Grass'] = save('Ground_Grass', *grass(1), folder)
    out['Meadow'] = save('Ground_Meadow', *grass(2, dry=True), folder)
    out['Stony'] = save('Ground_Stony', *stony_ground(3), folder)
    out['Rock'] = save('Ground_Rock', *rock(5), folder)
    out['Road'] = save('Road_Dirt', *road_dirt(7), folder)
    out['Ford'] = save('Road_Ford', *road_ford(8), folder)
    return out

if __name__ == '__main__':
    import sys
    build(sys.argv[1] if len(sys.argv) > 1 else '../../Assets/MarbleIron/Art/Terrain')
