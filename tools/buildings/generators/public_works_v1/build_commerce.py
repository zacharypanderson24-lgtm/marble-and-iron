"""Marble & Iron commerce set: market (2x2), caravanserai (3x3), harbour (3x3), shipyard (3x3) and three ships
(coaster, merchantman, galley) as loose models with the origin at the waterline centre.
Same method as build_public.py: trimesh primitives coloured with the shared palette, materials picked by colour.
Shore buildings follow the fishing hut: land half at source +x, water half towards source -x (Unity +Z).
Ships lie along source x (bow at +x, Unity -Z), hull below z=0 is the part under water.
No baked ground: only real foundations (paved caravanserai yard, stone quay, slipway) are modelled.
Run:  python build_commerce.py [names...]"""
from pathlib import Path
import math, random, sys, json
import numpy as np, trimesh as tm
import render_base as r
import render_overlay as ro
import build_public as bp
import build_defences as bd
import build_military as bm
import build_farmstock as fs
from build_forum import roof, slabs, col
P = Path(__file__).resolve().parent
B = r.box; C = r.cyl; RK = r.rock; rod = bd.rod
M = 'FFF4DE'; W = 'F2C59D'; D = '371D0F'; RED = '8B4436'; DARK = '454D59'; BLUE = '487D86'; GOLD = 'C49A50'
wood = '57280E'; light = '92765D'; plank = '7F3A13'; plank3 = 'AC541C'; plank2 = '964616'; iron = '4A4540'
straw = 'B99452'; soil = '91704D'; bronze = '82643D'; FRESH = 'D8B35C'; stone = r.stone; LEAF = ['43600D', '60712C', '99AA0C']
FRUIT = ['B94F69', 'D56D72', 'EF92A4', '99AA0C', 'F17334']
SAIL = M


def mesh(v, f, c): return r.add(tm.Trimesh(vertices=np.asarray(v, float), faces=np.asarray(f), process=False), c)


def tilt_box(x, y, z, a, b, h, c, rx=0.0, ry=0.0):
    m = tm.creation.box(extents=(a, b, h))
    if rx: m.apply_transform(tm.transformations.rotation_matrix(rx, [1, 0, 0]))
    if ry: m.apply_transform(tm.transformations.rotation_matrix(ry, [0, 1, 0]))
    m.apply_translation((x, y, z)); return r.add(m, c)


def transform_since(k0, T):
    for m in r.meshes[k0:]: m.apply_transform(T)


# ---------------------------------------------------------------- hulls
def hull_sections(L, beam, draft, free, sheer, n=14, m=8, fine=1.6):
    """Return stations (x, gunwale z, list of (y, z) points from port gunwale round the keel to starboard)."""
    out = []
    for i in range(n + 1):
        t = -1 + 2 * i / n; x = t * L / 2
        b = max(.012, beam / 2 * (1 - abs(t) ** fine) ** .55)
        zg = free + sheer * t * t; zk = -draft * (1 - .35 * t * t)
        pts = []
        for j in range(m + 1):
            th = -math.pi / 2 + math.pi * j / m
            pts.append((b * math.sin(th), zg - (zg - zk) * math.cos(th) ** .8 if abs(th) < math.pi / 2 - 1e-9 else zg))
        out.append((x, zg, pts))
    return out


def hull(L, beam, draft, free, sheer, c=plank, deck=light, x0=0.0, y0=0.0, z0=0.0, n=14, m=8, deck_drop=.02):
    S = hull_sections(L, beam, draft, free, sheer, n, m)
    V = []; F = []; k = m + 1
    for x, zg, pts in S:
        for y, z in pts: V.append((x0 + x, y0 + y, z0 + z))
    for i in range(n):
        for j in range(m):
            a = i * k + j; b = a + 1; c2 = a + k; d = c2 + 1
            F += [[a, c2, b], [b, c2, d]]
    for i, cap in ((0, False), (n, True)):   # close bow and stern with fans
        base = i * k
        for j in range(1, m):
            F.append([base, base + j + 1, base + j] if cap else [base, base + j, base + j + 1])
    mesh(V, F, c)
    # Deck just below the gunwale.
    DV = []; DF = []
    for i, (x, zg, pts) in enumerate(S):
        DV += [(x0 + x, y0 + pts[0][0] * .96, z0 + zg - deck_drop), (x0 + x, y0 + pts[-1][0] * .96, z0 + zg - deck_drop)]
    for i in range(n):
        a = 2 * i; DF += [[a, a + 1, a + 2], [a + 1, a + 3, a + 2]]
    mesh(DV, DF, deck)
    # Rubbing strake along the gunwale on both sides.
    for side in (0, m):
        for i in range(n):
            (xa, za, pa), (xb, zb, pb) = S[i], S[i + 1]
            rod((x0 + xa, y0 + pa[side][0], z0 + za - .025), (x0 + xb, y0 + pb[side][0], z0 + zb - .025), .012, wood)
    return S


def mast_and_sail(x, y, z, h, yard, sail_h, c=SAIL, stripe=True, furled=False):
    rod((x, y, z), (x, y, z + h), .018, wood)
    zt = z + h - .05
    rod((x, y - yard / 2, zt), (x, y + yard / 2, zt), .01, light)
    if furled:
        rod((x + .015, y - yard / 2 + .02, zt - .02), (x + .015, y + yard / 2 - .02, zt - .02), .02, c); return
    # Square sail bellied forward (+x) as a curved sheet with thickness.
    nY, nZ = 6, 4; V = []; F = []
    for i in range(nZ + 1):
        for j in range(nY + 1):
            u = -1 + 2 * j / nY; v = i / nZ
            V.append((x + .02 + .06 * (1 - u * u) * math.sin(math.pi * (.2 + .8 * v)), y + u * yard / 2 * (1 - .05 * v), zt - .01 - v * sail_h))
    for i in range(nZ):
        for j in range(nY):
            a = i * (nY + 1) + j; F += [[a, a + nY + 1, a + 1], [a + 1, a + nY + 1, a + nY + 2]]
    mesh(V, F, c)
    if stripe:
        for s in [-1, 1]:
            V2 = [(px + .004, py, pz) for px, py, pz in V]
            sel = [(i, j) for i in range(nZ + 1) for j in range(nY + 1)]
            yy = s * yard * .2
            rod((x + .09, y + yy, zt - .02), (x + .07, y + yy, zt - sail_h + .02), .012, RED)
    for s in [-1, 1]:   # stays and sheets
        rod((x, y, z + h - .02), (x + s * h * .45, y, z + .02), .004, light)
        rod((x, y + s * yard / 2, zt), (x - .08, y + s * yard * .55, z + .02), .003, light)


def steering_oars(x, y, beam, z):
    for s in [-1, 1]:
        rod((x, y + s * beam * .48, z + .08), (x - .05, y + s * beam * .55, z - .14), .012, wood)
        B(x - .055, y + s * beam * .55, z - .12, .07, .012, .06, plank)


# ---------------------------------------------------------------- ships
def coaster(rng):
    r.meshes.clear()
    L, beam = .9, .3
    S = hull(L, beam, .07, .11, .05)
    B(-.3, 0, .12, .12, .2, .06, plank3); B(-.3, 0, .155, .14, .22, .015, light)   # stern deckhouse
    mast_and_sail(.04, 0, .1, .62, .44, .36)
    steering_oars(-.36, 0, beam, .12)
    rod((L / 2 - .02, 0, .2), (L / 2 + .04, 0, .26), .012, wood)   # stem post
    for k, (a, b) in enumerate([(.18, -.06), (.2, .06), (.28, 0), (-.12, .07), (-.12, -.06)]):
        (bp.amphora(a, b, .09, .7) if k < 3 else bp.sack(a, b, .09, rng, .7))
    return 1


def merchantman(rng):
    r.meshes.clear()
    L, beam = 1.85, .62
    S = hull(L, beam, .13, .2, .12, n=16)
    # Raised stern castle with a goose-neck sternpost, cabin, foremast (artemon) leaning forward.
    B(-.62, 0, .25, .34, .44, .1, plank3); B(-.62, 0, .31, .38, .48, .02, light)
    for s in [-1, 1]: B(-.62, s * .23, .35, .36, .02, .06, wood)
    rod((-L / 2 + .04, 0, .33), (-L / 2 - .02, 0, .52), .02, wood); bp.revolve(-L / 2 - .025, 0, .52, [[0, 0], [.03, 0], [.03, .02], [0, .05]], wood, 8)
    B(-.3, 0, .27, .2, .26, .12, W); B(-.3, 0, .34, .24, .3, .02, plank)
    B(-.3, .131, .27, .06, .004, .07, D)
    mast_and_sail(.12, 0, .18, 1.25, .86, .72)
    rod((L / 2 - .1, 0, .22), (L / 2 + .05, 0, .55), .014, wood)
    m0 = len(r.meshes); mast_and_sail(0, 0, 0, .3, .26, .18, stripe=False)
    T = tm.transformations.rotation_matrix(.6, [0, 1, 0]); T[:3, 3] = (L / 2 - .12, 0, .22); transform_since(m0, T)
    steering_oars(-.68, 0, beam, .24)
    for k in range(8): bp.amphora(.25 + (k % 4) * .09, -.12 + (k // 4) * .24, .18, .85)
    for k in range(3): bp.crate(.52, -.1 + k * .1, .18, .09, .09, .07)
    for k in range(4): B(-.05 + k * .0, -.2 + k * .13, .2, .08, .1, .04, straw)   # bales
    return 2


def galley(rng):
    r.meshes.clear()
    L, beam = 1.72, .34
    S = hull(L, beam, .07, .13, .06, n=18, m=8)
    # Bronze ram and eye, outrigger boxes for the rowers, oars both sides, small furled sail, stern ornament.
    m = tm.creation.cone(radius=.035, height=.14, sections=8); m.apply_transform(tm.transformations.rotation_matrix(math.pi / 2, [0, 1, 0]))
    m.apply_translation((L / 2 - .08, 0, -.02)); r.add(m, bronze)
    for s in [-1, 1]:
        B(L / 2 - .12, s * .045, .13, .05, .004, .03, M); B(L / 2 - .12, s * .047, .13, .02, .004, .015, D)
        B(0, s * (beam / 2 + .025), .12, 1.1, .07, .03, plank3)
        B(0, s * (beam / 2 + .055), .14, 1.1, .012, .04, RED)
        for k in range(12):
            x = -.5 + k * (1.0 / 11)
            rod((x, s * (beam / 2 + .05), .13), (x - .03, s * (beam / 2 + .42), -.01), .007, light)
            B(x - .03, s * (beam / 2 + .42), -.008, .025, .05, .006, plank)
    for k in range(6): B(-.3 + k * .12, 0, .15, .03, beam * .7, .02, wood)   # benches
    mast_and_sail(.15, 0, .12, .62, .5, .3, furled=True)
    rod((-L / 2 + .02, 0, .2), (-L / 2 - .06, 0, .38), .018, wood)
    m = tm.creation.annulus(r_min=.04, r_max=.06, height=.016, sections=10); m.apply_transform(tm.transformations.rotation_matrix(math.pi / 2, [0, 1, 0]))
    m.apply_translation((-L / 2 - .05, 0, .4)); r.add(m, wood)
    B(-.66, 0, .2, .18, .2, .05, plank3)
    steering_oars(-.7, 0, beam, .16)
    bm.banner(-.62, .06, .22, .3)
    for k in range(4): bm.shield(-.2 + k * .14, beam / 2 + .07, .2, '+y')
    return 2


# ---------------------------------------------------------------- market 2x2
def awning_stall(x, y, w, d, face, rng, goods):
    """Timber stall with a counter and a sloping striped awning; face = side the counter faces ('+y','-y','+x','-x')."""
    k0 = len(r.meshes)
    h = .38
    for a in [-1, 1]:
        for b in [-1, 1]: rod((a * w / 2, b * d / 2, 0), (a * w / 2, b * d / 2, h + (.06 if b < 0 else 0)), .014, wood)
    B(0, d / 2 - .05, .12, w - .02, .1, .24, plank)
    B(0, d / 2 - .05, .245, w + .02, .13, .02, light)
    nstr = 5
    for i in range(nstr):
        tilt_box(-w / 2 + (i + .5) * w / nstr, .02, h + .05, w / nstr + .002, d + .14, .012, [RED, M][i % 2], rx=-.33)
    if goods == 'amphorae':
        for k in range(4): bp.amphora(-w / 2 + .06 + k * (w - .12) / 3, d / 2 - .05, .255, .65)
        for k in range(3): bp.amphora(-.1 + k * .1, -d / 2 + .08, 0, .85)
    elif goods == 'fruit':
        for k in range(3):
            xx = -w / 2 + .07 + k * (w - .14) / 2
            bp.revolve(xx, d / 2 - .05, .255, [[0, 0], [.03, 0], [.045, .03], [0, .03]], straw, 8)
            col = rng.choice(FRUIT)
            for q in range(5): RK(xx + rng.uniform(-.025, .025), d / 2 - .05 + rng.uniform(-.025, .025), .29, .016, .014, col)
        for k in range(2): bp.sack(-.08 + k * .16, -d / 2 + .09, 0, rng, .75)
    elif goods == 'cloth':
        for k in range(4):
            m = tm.creation.cylinder(radius=.022, height=.14, sections=8); m.apply_transform(tm.transformations.rotation_matrix(math.pi / 2, [1, 0, 0]))
            m.apply_translation((-w / 2 + .06 + k * (w - .12) / 3, d / 2 - .05, .28)); r.add(m, [RED, BLUE, GOLD, DARK][k])
        rod((-w / 2, -d / 2 + .02, .3), (w / 2, -d / 2 + .02, .3), .006, light)
        for k in range(3): B(-w / 3 + k * w / 3, -d / 2 + .02, .22, .1, .006, .16, [BLUE, RED, GOLD][k])
    elif goods == 'pots':
        for k in range(5): bp.revolve(-w / 2 + .05 + k * (w - .1) / 4, d / 2 - .05, .255, [[0, 0], [.02, 0], [.032, .03], [.018, .055], [0, .055]], 'B7411F', 8)
        for k in range(3): bp.revolve(-.1 + k * .1, -d / 2 + .08, 0, [[0, 0], [.03, 0], [.05, .06], [.03, .11], [0, .11]], 'C74C25', 10)
    elif goods == 'fish':
        for k in range(6): fs.ell(-w / 2 + .05 + k * (w - .1) / 5, d / 2 - .05, .262, .028, .01, .008, M)
        bp.barrel(.0, -d / 2 + .1, 0, .12, .045)
    elif goods == 'metal':
        for k in range(4): B(-w / 2 + .06 + k * (w - .12) / 3, d / 2 - .05, .262, .06, .03, .015, [bronze, iron][k % 2])
        rod((-w / 2 + .03, -d / 2 + .02, .24), (w / 2 - .03, -d / 2 + .02, .24), .006, light)
        for k in range(4): rod((-w / 2 + .07 + k * (w - .14) / 3, -d / 2 + .02, .24), (-w / 2 + .07 + k * (w - .14) / 3, -d / 2 + .02, .15), .01, bronze)
    ang = {'+y': 0, '-x': math.pi / 2, '-y': math.pi, '+x': -math.pi / 2}[face]
    T = tm.transformations.rotation_matrix(ang, [0, 0, 1]); T[:3, 3] = (x, y, 0); transform_since(k0, T)


def market(rng):
    r.meshes.clear()
    # Kerbed open square with stalls on all four sides facing in, a fountain basin and a herm in the middle.
    for s in [-1, 1]:
        for k in range(9):
            B(-.8 + k * .2, s * .955, .012, .19, .07, .024, rng.choice(stone)); B(s * .955, -.8 + k * .2, .012, .07, .19, .024, rng.choice(stone))
    layout = [(-.5, -.66, '+y', 'amphorae'), (.08, -.66, '+y', 'fruit'), (.66, -.5, '-x', 'pots'), (.66, .12, '-x', 'cloth'),
              (.4, .66, '-y', 'fish'), (-.2, .66, '-y', 'metal'), (-.66, .38, '+x', 'fruit'), (-.66, -.16, '+x', 'cloth')]
    for x, y, face, goods in layout: awning_stall(x, y, .4, .28, face, rng, goods)
    # Fountain basin.
    bp.ring(0, 0, .04, .2, .25, .08, 'DEAE82', 20); bp.ring(0, 0, .07, 0, .2, .01, BLUE, 20)
    bp.revolve(0, 0, .06, [[0, 0], [.05, 0], [.04, .14], [.07, .16], [0, .17]], 'ECBC90', 10)
    lux_statue = __import__('luxury').statue; lux_statue(.28, .26, 0, 'bust')
    # Loose goods and a couple of sacks and crates between the stalls.
    for (a, b) in [(-.25, -.3), (.32, -.28), (-.3, .25)]: bp.sack(a, b, 0, rng, .8)
    bp.crate(.25, .4, 0, .12, .12, .1); bp.amphora(-.1, .35, 0, .9); bp.amphora(-.02, .38, 0, .85)
    bp.cart(-.08, -.08, 'sacks', rng) if False else None
    return 2


# ---------------------------------------------------------------- caravanserai 3x3
def caravanserai(rng):
    r.meshes.clear()
    n = 3; h = .55; t = .1; e = n / 2 - .11
    slabs(-1.42, 1.42, -1.42, 1.42, .02, .24, .23)                        # paved yard: the building's foundation
    # Perimeter wall with a gateway on +y.
    for s in [-1, 1]:
        B(0, -s * e if False else s * e, 0, 0, 0, 0, W) if False else None
    B(0, -e, h / 2, 2 * e, t, h, W); B(-e, 0, h / 2, t, 2 * e, h, W); B(e, 0, h / 2, t, 2 * e, h, W)
    for s in [-1, 1]: B(s * .85, e, h / 2, 1.1, t, h, W)
    for (x0, y0, x1, y1) in [(-e, -e, e, -e), (-e, -e, -e, e), (e, -e, e, e), (-e, e, -.3, e), (.3, e, e, e)]:
        B((x0 + x1) / 2, (y0 + y1) / 2, h + .02, abs(x1 - x0) + .02 if x0 != x1 else t + .03, abs(y1 - y0) + .02 if y0 != y1 else t + .03, .04, 'ECBC90')
    for a in [-1, 1]:
        for b in [-1, 1]: B(a * e, b * e, (h + .12) / 2, .18, .18, h + .12, 'DEAE82'); B(a * e, b * e, h + .14, .2, .2, .04, 'ECBC90')
    # Gate: two piers, lintel with a pediment roof, open timber doors.
    for s in [-1, 1]: B(s * .33, e, .4, .12, .18, .8, 'DEAE82')
    B(0, e, .78, .8, .18, .08, "ECBC90"); roof(0, e - .03, .82, .2, .82, .14, "y", True)
    for s in [-1, 1]: tilt_box(s * .2, e - .12, .26, .02, .25, .5, plank, 0) ; B(s * .2, e - .12, .26, .02, .25, .5, plank)
    # Two-storey lodging block along the back wall.
    x, y, w, d = 0, -1.12, 2.7, .46
    B(x, y, .5, w, d, 1.0, W)
    for k in range(7):
        xx = -1.2 + k * .4
        B(xx, y + d / 2 + .004, .2, .12, .02, .3, D); B(xx, y + d / 2 + .014, .2, .09, .01, .27, plank)
        bp.shutter_window(xx, y + d / 2, .72, '+y', .08, .1)
    B(x, y + d / 2 + .12, .5, w, .24, .03, light)                           # gallery floor
    for k in range(10): rod((-1.32 + k * .293, y + d / 2 + .23, 0), (-1.32 + k * .293, y + d / 2 + .23, .95), .016, wood)
    rod((-1.33, y + d / 2 + .23, .62), (1.33, y + d / 2 + .23, .62), .008, light)
    roof(x, y + .06, w + .06, d + .34, 1.0, .22, 'x', False)
    # Animal stalls (lean-to roofs on posts) along both side walls with mules, horses and a camel.
    for s in [-1, 1]:
        sx = s * 1.15
        for k in range(5): rod((sx - s * .2, -.75 + k * .4, 0), (sx - s * .2, -.75 + k * .4, .42), .016, wood)
        tilt_box(sx, -.0, .47, .46, 1.75, .02, plank3, ry=s * .25)
        tilt_box(sx - s * .015, .0, .485, .44, 1.73, .012, light, ry=s * .25)
        B(sx + s * .02, -.1, .08, .14, 1.5, .1, light)                          # manger
        for k in range(3): B(sx + s * .02, -.6 + k * .5, .14, .12, .2, .03, straw)
    for (x, y, rot, kind) in [(-1.05, -.55, 0, 'horse'), (-1.05, -.05, 0, 'mule'), (-1.05, .45, 0, 'mule'), (1.05, -.45, math.pi, 'camel'), (1.05, .25, math.pi, 'horse')]:
        k0 = len(r.meshes)
        if kind == 'camel':
            c = 'C7A76A'; fs.ell(0, 0, .26, .15, .06, .07, c); fs.legs([-.1, .1], [-.03, .03], .23, .012, c); fs.ell(-.02, 0, .34, .06, .045, .05, c)
            rod((.13, 0, .28), (.22, 0, .38), .02, c); fs.ell(.24, 0, .38, .045, .022, .022, c)
        else:
            fs.horse(random.Random(5 if kind == 'horse' else 9))
            if kind == 'mule':
                for sd in [-1, 1]: fs.ell(-.02, sd * .07, .2, .05, .03, .045, straw)   # panniers
        T = tm.transformations.rotation_matrix(rot + math.pi / 2 * (1 if x < 0 else 1), [0, 0, 1]); T[:3, 3] = (x + (.12 if x < 0 else -.12), y, 0); transform_since(k0, T)
    # Yard: central cistern, carts, bales, sacks and amphorae.
    bp.ring(0, -.15, .05, .11, .16, .1, 'DEAE82', 16); bp.ring(0, -.15, .09, 0, .11, .01, BLUE, 16)
    for s in [-1, 1]: rod((s * .13, -.15, .1), (s * .13, -.15, .35), .012, wood)
    rod((-.15, -.15, .34), (.15, -.15, .34), .01, wood)
    bp.cart(-.45, .35, 'sacks', rng); bp.cart(.45, .5, 'crates', rng)
    for k in range(5):
        a, b = -.5 + (k % 3) * .2, -.45 - (k // 3) * .02
        B(a, b, .07 + (k // 3) * .1, .17, .12, .1, straw); rod((a, b - .061, .07 + (k // 3) * .1 - .05), (a, b - .061, .07 + (k // 3) * .1 + .05), .006, light)
    for k in range(4): bp.sack(.35 + (k % 2) * .12, -.42 + (k // 2) * .12, .02, rng, .9)
    for k in range(5): bp.amphora(.62 + (k % 3) * .09 - .1, -.62 + (k // 3) * .09, .02, .9)
    return 3


# ---------------------------------------------------------------- harbour 3x3 (water at source -x)
def quay(x0, x1, y0, y1, top, rng, bottom=-.25):
    B((x0 + x1) / 2, (y0 + y1) / 2, (top + bottom) / 2, x1 - x0, y1 - y0, top - bottom, 'D3A57E')
    slabs(x0 + .01, x1 - .01, y0 + .01, y1 - .01, top + .009, .2, .19)
    # Coursed facing on the water-side faces.
    for zz in np.arange(bottom + .04, top, .08):
        B(x0 - .004, (y0 + y1) / 2, zz, .01, y1 - y0, .012, 'DEAE82')


def bollard(x, y, z):
    bp.revolve(x, y, z, [[0, 0], [.03, 0], [.026, .06], [.04, .075], [0, .085]], 'DEAE82', 8)


def harbour(rng):
    r.meshes.clear()
    # Stone quay along the shore line (x 0 .. -.45) and a mole running out to the water edge.
    top = .12
    quay(-.5, .05, -1.5, 1.5, top, rng)
    quay(-1.49, -.5, -.32, .32, top, rng)
    for k in range(4): B(-1.0 + k * 0, .0, 0, 0, 0, 0, M) if False else None
    for s in [-1, 1]:
        for k in range(4): bollard(-1.4 + k * .3, s * .27, top)
        for k in range(5): bollard(-.47, -1.3 + k * .6 + (.3 if s > 0 else 0), top) if s < 0 else None
    for k in range(3): B(-.15 - k * .07, 1.3, top + .02 + k * .0, .05, .25, .02 + 0, 'ECBC90') if False else None
    # Treadwheel crane on the quay.
    cx, cy = -.3, -.75
    for s in [-1, 1]: rod((cx + .12, cy + s * .12, top), (cx - .05, cy, top + .75), .018, wood)
    rod((cx + .2, cy, top), (cx - .05, cy, top + .75), .018, wood)
    rod((cx - .05, cy, top + .75), (cx - .4, cy, top + .7), .015, wood)
    rod((cx - .4, cy, top + .7), (cx - .4, cy, top + .35), .004, light); bp.crate(cx - .4, cy, top + .25, .1, .1, .09)
    m = tm.creation.annulus(r_min=.15, r_max=.18, height=.05, sections=16); m.apply_transform(tm.transformations.rotation_matrix(math.pi / 2, [1, 0, 0]))
    m.apply_translation((cx + .12, cy, top + .2)); r.add(m, plank)
    for k in range(6):
        a = k * math.pi / 3; rod((cx + .12, cy, top + .2), (cx + .12 + .16 * math.cos(a), cy, top + .2 + .16 * math.sin(a)), .008, light)
    # Horrea along the back (land half): long warehouse, doors facing the quay.
    x, y, w, d, hh = .82, 0, .9, 2.8, .72
    B(x, y, .04, w + .04, d + .04, .08, 'D3A57E'); B(x, y, hh / 2 + .04, w, d, hh - .04, W)
    for k in range(5):
        yy = -1.12 + k * .56
        B(x - w / 2 - .004, yy, .26, .02, .22, .38, D); B(x - w / 2 - .016, yy, .25, .012, .19, .36, plank)
        B(x - w / 2 - .02, yy, .47, .04, .3, .05, 'ECBC90')
    for k in range(6): B(x - w / 2 - .01, -1.4 + k * .56, hh / 2 + .04, .03, .06, hh - .04, 'DEAE82')
    for k in range(5): bp.shutter_window(x + w / 2, -1.12 + k * .56, .5, '+x', .08, .1)
    roof(x, y, w + .08, d + .08, hh, .26, 'y', True)
    # Goods on the quay: crates, amphora stacks, sacks, barrels, coiled rope.
    for k in range(6): bp.amphora(-.12 + (k % 3) * .09, .45 + (k // 3) * .1, top, .9)
    for k in range(4): bp.amphora(-.08 + (k % 2) * .09, .5 + (k // 2) * .09 - .05, top + .14, .8, 'C74C25') if False else None
    for (a, b) in [(-.25, .95), (-.1, 1.05), (-.18, 1.2)]: bp.crate(a, b, top, .13, .13, .11)
    bp.crate(-.17, 1.02, top + .11, .12, .12, .1)
    for k in range(3): bp.sack(.15, -.3 + k * .13, top - .04, rng, .9)
    for k in range(3): bp.barrel(.12, -1.3 + k * .14, top - .04, .15, .05)
    bp.ring(-.9, .15, top + .015, .025, .06, .03, straw, 10); bp.ring(-1.2, -.15, top + .015, .025, .06, .03, straw, 10)
    # A small merchant boat moored alongside the mole.
    k0 = len(r.meshes); coaster_hull_only(rng)
    T = np.eye(4); T[:3, 3] = (-1.0, .62, 0); transform_since(k0, T)
    rod((-.8, .52, .1), (-.8, .32, top + .03), .004, light)
    return 3


def coaster_hull_only(rng):
    hull(.8, .26, .06, .1, .045, n=12, m=6)
    rod((.03, 0, .09), (.03, 0, .55), .014, wood); rod((.03, -.2, .5), (.03, .2, .5), .009, light)
    rod((.045, -.18, .48), (.045, .18, .48), .018, SAIL)
    bp.amphora(.15, 0, .08, .65); bp.sack(-.15, 0, .08, rng, .65)


# ---------------------------------------------------------------- shipyard 3x3 (water at source -x)
def frames_only(L, beam, draft, free, sheer, n, m, planks_to):
    """Ship under construction: keel, stem/stern posts, ribs, lower planking up to fraction planks_to of each frame."""
    S = hull_sections(L, beam, draft, free, sheer, n, m)
    rod((-L / 2, 0, S[0][2][m // 2][1]), (L / 2, 0, S[-1][2][m // 2][1]), .02, wood)
    rod((L / 2 - .02, 0, -draft * .65), (L / 2 + .05, 0, free + sheer + .06), .018, wood)
    rod((-L / 2 + .02, 0, -draft * .65), (-L / 2 - .04, 0, free + sheer + .1), .018, wood)
    for i in range(1, n):
        x, zg, pts = S[i]
        for j in range(m): rod((x, pts[j][0], pts[j][1]), (x, pts[j + 1][0], pts[j + 1][1]), .009, FRESH)
    # Lower strakes: full-length planks along the frame points near the keel.
    lo = int(m / 2 * planks_to)
    V = []; F = []; k = 2 * lo + 1
    for i, (x, zg, pts) in enumerate(S):
        for j in range(m // 2 - lo, m // 2 + lo + 1): V.append((x, pts[j][0] * 1.01, pts[j][1] - .003))
    for i in range(n):
        for j in range(k - 1):
            a = i * k + j; F += [[a, a + k, a + 1], [a + 1, a + k, a + k + 1]]
    mesh(V, F, FRESH)
    for side in (m // 2 - lo, m // 2 + lo):
        for i in range(n):
            (xa, za, pa), (xb, zb, pb) = S[i], S[i + 1]
            rod((xa, pa[side][0], pa[side][1]), (xb, pb[side][0], pb[side][1]), .007, plank)


def shipyard(rng):
    r.meshes.clear()
    # Slipway: timber ways on a sloping stone ramp from the land into the water.
    top = .1; ang = math.atan2(.35, 1.9)
    k0 = len(r.meshes)
    B(0, 0, -.05, 1.95, .9, .1, 'D3A57E')
    for s in [-1, 1]: B(0, s * .18, .015, 1.95, .07, .04, wood)
    for k in range(10): B(-.9 + k * .2, 0, .045, .04, .55, .025, light)
    T = tm.transformations.rotation_matrix(-ang, [0, 1, 0]); T[:3, 3] = (-.5, -.15, -.12); transform_since(k0, T)
    # Hull under construction on the ways, with shores and a ladder.
    k0 = len(r.meshes); frames_only(1.6, .5, .12, .18, .1, 12, 8, .55)
    for k in range(5):
        for s in [-1, 1]: rod((-.6 + k * .3, s * .38, -.13), (-.6 + k * .3, s * .2, .02), .012, wood)
    T = tm.transformations.rotation_matrix(-ang, [0, 1, 0]); T[:3, 3] = (-.55, -.15, .14); transform_since(k0, T)
    rod((.05, .25, 0), (.05, .08, .38), .01, wood); rod((.12, .25, 0), (.12, .08, .38), .01, wood)
    # Quay edge along the water on both sides of the slip.
    quay(-1.49, -.15, -1.5, -.68, top, rng); quay(-1.49, -.15, .48, 1.5, top, rng)
    for k in range(3): bollard(-1.35 + k * .45, -.72, top); bollard(-1.35 + k * .45, .52, top)
    # Land half: two open sheds with timber stacks, a saw pit, log pile and a workshop.
    for (sx, sy) in [(.8, -.95), (.8, .95)]:
        sw, sd, sh = .9, .95, .52
        for a in [-1, 1]:
            for b in [-1, 1]: rod((sx + a * (sw / 2 - .04), sy + b * (sd / 2 - .04), 0), (sx + a * (sw / 2 - .04), sy + b * (sd / 2 - .04), sh), .022, wood)
        B(sx, sy, sh + .02, sw, sd, .04, light); roof(sx, sy, sw + .1, sd + .1, sh + .04, .2, 'y', False)
        for row in range(3):
            for k in range(6): B(sx - .3 + k * .12, sy - .3 + row * .3, .03 + .0, .1, .26, .03, FRESH if k % 2 else plank3)
            for k in range(5): B(sx - .24 + k * .12, sy - .3 + row * .3, .075, .1, .26, .03, plank3 if k % 2 else FRESH)
    for k in range(6):
        bp._logx(.3, 1.3, .0 if False else -.1 + 0, .05, .05) if False else None
    for i, (z, cnt) in enumerate([(.05, 5), (.14, 4), (.23, 3)]):
        for k in range(cnt):
            yy = -.25 + (k + (5 - cnt) / 2) * .1
            m = tm.creation.cylinder(radius=.048, height=.8, sections=10); m.apply_transform(tm.transformations.rotation_matrix(math.pi / 2, [0, 1, 0]))
            m.apply_translation((.95, yy, z)); r.add(m, wood); C(.95 + .401, yy, z, .045, .004, FRESH) if False else None
            for s in [-1, 1]:
                cap = tm.creation.cylinder(radius=.044, height=.006, sections=10); cap.apply_transform(tm.transformations.rotation_matrix(math.pi / 2, [0, 1, 0]))
                cap.apply_translation((.95 + s * .402, yy, z)); r.add(cap, FRESH)
    # Saw pit with a log and a frame saw, steam box, tar pot and coils of rope.
    B(.35, .25, .012, .5, .2, .024, '371D0F')
    m = tm.creation.cylinder(radius=.04, height=.6, sections=10); m.apply_transform(tm.transformations.rotation_matrix(math.pi / 2, [0, 1, 0])); m.apply_translation((.35, .25, .1)); r.add(m, wood)
    for s in [-1, 1]: B(.35 + s * .22, .25, .05, .04, .22, .1, light)
    rod((.3, .25, .32), (.3, .25, -.0), .006, iron); B(.3, .25, .3, .02, .14, .015, light)
    bp.barrel(.32, -.35, .0, .14, .05); C(.32, -.35, .16, .03, .03, D)
    bp.ring(.25, .55, .015, .025, .06, .03, straw, 10)
    return 3


# ---------------------------------------------------------------- jobs, render
JOBS = {'harbour': (harbour, 3, 101), 'market': (market, 2, 103), 'caravanserai': (caravanserai, 3, 107), 'shipyard': (shipyard, 3, 109),
        'coaster': (coaster, 1, 113), 'merchantman': (merchantman, 2, 127), 'galley': (galley, 2, 131)}
SHIPS = {'coaster', 'merchantman', 'galley'}


def build(kind):
    fn, n, seed = JOBS[kind]; fn(random.Random(seed))
    V = np.concatenate([m.vertices for m in r.meshes]); assert np.abs(V[:, :2]).max() <= n / 2 + 1e-3, (kind, V.min(0), V.max(0))
    zscale = math.sqrt(8192 - 2 * 41.5 ** 2); off = []
    for i in range(4):
        a = i * math.pi / 2; xx = V[:, 0] * math.cos(a) - V[:, 1] * math.sin(a); yy = V[:, 0] * math.sin(a) + V[:, 1] * math.cos(a)
        off.append(np.max(41.5 * n - 41.5 * (xx + yy) + zscale * V[:, 2]))
    height = math.ceil(max(off)) + 3
    out = P / 'commerce' / kind; out.mkdir(parents=True, exist_ok=True)
    ro.render(out, r.meshes, height, n, kind + '.glb')
    (out / 'validation.json').write_text(json.dumps(dict(footprint=[n, n], triangles=sum(len(m.faces) for m in r.meshes),
                                                           bounds=[V.min(0).tolist(), V.max(0).tolist()], canvas=[128 * n, height]), indent=2))
    print(kind, 'footprint', n, 'triangles', sum(len(m.faces) for m in r.meshes), 'bounds', V.min(0).round(2), V.max(0).round(2), flush=True)


if __name__ == '__main__':
    ro.MATDIR = r.MATDIR = P / 'materials'
    for k in (sys.argv[1:] or list(JOBS)): build(k)
