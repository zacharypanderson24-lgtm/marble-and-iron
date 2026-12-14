"""Marble & Iron food set: livestock farm, fishing hut, pasture fence pieces (16, same mask as the fields),
five animal herds, vineyard and olive grove tiles (young / growing / ripe), hunting lodge, gatherer hut.
Same method as build_public.py. Run:  python build_farmstock.py [names...]

Materials follow the shared palette: in the game models only the texture of each material shows, so animal
coats use existing materials (cattle and horses: wood browns; sheep and chickens: marble white; pigs: plaster)."""
from pathlib import Path
import math, random, sys, json
import numpy as np, trimesh as tm
import render_base as r
import render_overlay as ro
import build_public as bp
import build_defences as bd
import build_farm as bf
from build_forum import roof
P = Path(__file__).resolve().parent
B = r.box; RK = r.rock; rod = bd.rod; DIRS = bd.DIRS
M = 'FFF4DE'; W = 'F2C59D'; D = '371D0F'; RED = '8B4436'; DARK = '454D59'; BLUE = '487D86'
wood = '57280E'; light = '92765D'; plank = '7F3A13'; plank3 = 'AC541C'; iron = '4A4540'; straw = 'B99452'
soil = '91704D'; furrow = '68462D'; turf = '587638'; LEAF = ['43600D', '60712C', '99AA0C']; stone = r.stone


def ell(x, y, z, lx, ly, lz, c, sub=1):
    m = tm.creation.icosphere(subdivisions=sub, radius=1); m.apply_scale((lx, ly, lz)); m.apply_translation((x, y, z)); return r.add(m, c)


def placed(fn, x, y, rot, *a):
    k0 = len(r.meshes); fn(*a)
    T = tm.transformations.rotation_matrix(rot, [0, 0, 1]); T[:3, 3] = (x, y, 0)
    for m in r.meshes[k0:]: m.apply_transform(T)


# ---------------------------------------------------------------- animals (built facing +x at the origin)
def legs(xs, ys, top, rad, c):
    for a in xs:
        for b in ys: rod((a, b, .0), (a, b, top), rad, c)


def cow(rng):
    c = rng.choice([wood, plank, light])
    ell(0, 0, .14, .13, .065, .07, c); legs([-.08, .08], [-.035, .035], .12, .014, c)
    ell(.15, 0, .17, .05, .035, .04, c); ell(.19, 0, .155, .022, .028, .022, W)
    for s in [-1, 1]: rod((.14, s * .02, .2), (.13, s * .055, .23), .006, M)
    rod((-.13, 0, .16), (-.16, 0, .08), .005, c)
    if rng.random() < .5: ell(-.03, .05, .15, .05, .02, .035, M)


def sheep(rng):
    ell(0, 0, .1, .085, .06, .055, M); ell(.02, 0, .12, .06, .05, .04, M)
    legs([-.05, .05], [-.025, .025], .07, .008, D)
    ell(.09, 0, .12, .03, .022, .025, D)


def pig(rng):
    ell(0, 0, .075, .085, .055, .05, W); legs([-.05, .05], [-.025, .025], .04, .011, W)
    ell(.08, 0, .085, .035, .035, .03, W); ell(.115, 0, .082, .012, .016, .014, '8B4436' if False else W)
    for s in [-1, 1]: ell(.085, s * .025, .115, .012, .008, .014, W)


def chicken(rng):
    c = rng.choice([M, M, straw, plank3])
    ell(0, 0, .045, .03, .022, .024, c); ell(.025, 0, .07, .013, .012, .014, c)
    ell(.027, 0, .086, .007, .004, .007, RED); rod((.037, 0, .07), (.047, 0, .067), .003, straw)
    ell(-.03, 0, .058, .012, .015, .016, c); legs([0], [-.008, .008], .025, .003, straw)


def horse(rng):
    c = rng.choice([wood, plank, light])
    ell(0, 0, .19, .13, .055, .065, c); legs([-.085, .085], [-.03, .03], .17, .012, c)
    rod((.11, 0, .21), (.17, 0, .29), .03, c); ell(.2, 0, .3, .055, .025, .028, c)
    rod((.1, 0, .26), (.16, 0, .33), .012, D); rod((-.13, 0, .21), (-.17, 0, .1), .012, D)


ANIMALS = {'cattle': (cow, 2), 'sheep': (sheep, 3), 'pigs': (pig, 3), 'chickens': (chicken, 6), 'horses': (horse, 2)}


# ---------------------------------------------------------------- pasture tiles and herds
def grass_tile(rng, n=1):
    """A few tufts only: the terrain itself is the ground."""
    for _ in range(int(18 * n * n)):
        RK(rng.uniform(-n / 2 + .04, n / 2 - .04), rng.uniform(-n / 2 + .04, n / 2 - .04), .012, rng.uniform(.012, .025), .012, rng.choice(LEAF))


def fence_run(x0, y0, x1, y1, h=.16, posts=None):
    L = math.hypot(x1 - x0, y1 - y0); n = posts or max(2, round(L / .2) + 1)
    for k in range(n):
        t = k / (n - 1); px, py = x0 + (x1 - x0) * t, y0 + (y1 - y0) * t
        rod((px, py, .0), (px, py, h + .02), .012, wood)
    for zz in [h * .45, h]: rod((x0, y0, zz), (x1, y1, zz), .007, light)


def pasture(mask, rng):
    """Grass tile with a low fence on every edge that has no neighbouring pasture."""
    r.meshes.clear(); grass_tile(rng); e = .47
    edges = {1: ((e, -e), (e, e)), 2: ((-e, e), (e, e)), 4: ((-e, -e), (-e, e)), 8: ((-e, -e), (e, -e))}
    for b, (a, c) in edges.items():
        if not mask & b: fence_run(a[0], a[1], c[0], c[1])


def herd(kind, rng):
    r.meshes.clear(); fn, n = ANIMALS[kind]
    spots = [(-.2, -.15), (.18, .12), (-.12, .22), (.22, -.2), (0, 0), (-.25, .02)]
    rng.shuffle(spots)
    for (x, y) in spots[:n]:
        placed(fn, x + rng.uniform(-.04, .04), y + rng.uniform(-.04, .04), rng.uniform(0, math.tau), rng)
    if kind == 'chickens':
        B(.28, .3, .06, .12, .1, .1, plank); bd.shingle_roof(.28, .3, .16, .14, .11, .05, rng)
    if kind in ('cattle', 'horses', 'sheep'):
        B(.3, -.32, .04, .2, .07, .06, wood); B(.3, -.32, .07, .17, .05, .005, BLUE)


# ---------------------------------------------------------------- vineyard and olive grove (1x1)
def vineyard(stage, rng):
    r.meshes.clear(); B(0, 0, .004, 1, 1, .008, soil)
    for k in range(4):
        y = -.36 + k * .24; B(0, y, .011, .94, .07, .006, furrow)
        for x in [-.44, .44]: rod((x, y, 0), (x, y, .24), .012, wood)
        rod((-.44, y, .2), (.44, y, .2), .003, light); rod((-.44, y, .12), (.44, y, .12), .003, light)
        for j in range(7):
            x = -.36 + j * .12; rod((x, y, 0), (x, y, .1 + (.05 if stage != 'young' else 0)), .008, plank)
            if stage == 'young':
                RK(x, y, .1, .03, .025, rng.choice(LEAF)); continue
            for q in range(5):
                RK(x + rng.uniform(-.06, .06), y + rng.uniform(-.03, .03), .13 + rng.uniform(0, .09), .04, .035, rng.choice(LEAF))
            if stage == 'ripe':
                for q in range(2):
                    gx = x + rng.uniform(-.05, .05); gy = y + rng.choice([-1, 1]) * .035
                    ell(gx, gy, .1, .014, .014, .024, DARK, 1)


def olive(x, y, s, rng, ripe):
    rod((x, y, 0), (x + .02 * s, y, .14 * s), .022 * s, wood); rod((x + .02 * s, y, .14 * s), (x - .03 * s, y + .02 * s, .22 * s), .014 * s, wood)
    for k in range(9):
        RK(x + rng.uniform(-.09, .09) * s, y + rng.uniform(-.09, .09) * s, (.22 + rng.uniform(0, .1)) * s, .07 * s, .055 * s, rng.choice(['60712C', '99AA0C', '43600D']))
    if ripe:
        for k in range(6): RK(x + rng.uniform(-.08, .08) * s, y + rng.uniform(-.08, .08) * s, (.2 + rng.uniform(0, .08)) * s, .012, .012, DARK)


def olive_grove(stage, rng):
    r.meshes.clear(); grass_tile(rng)
    s = {'young': .55, 'growing': .85, 'ripe': 1.0}[stage]
    for (x, y) in [(-.25, -.25), (.25, -.25), (-.25, .25), (.25, .25)]:
        B(x, y, .011, .2, .2, .006, soil); olive(x + rng.uniform(-.02, .02), y + rng.uniform(-.02, .02), s, rng, stage == 'ripe')
    if stage == 'ripe':
        B(0, 0, .012, .3, .3, .004, W)    # harvest cloth under the centre
        for k in range(2): bp.revolve(.05 - k * .1, 0, .016, [[0, 0], [.03, 0], [.04, .05], [0, .05]], plank3, 8)


# ---------------------------------------------------------------- buildings
def livestock_farm(rng):
    r.meshes.clear()
    bf.house(-.4, -.5, .95, .8, .62, True)
    # Fenced yard with trough, hay stacks and a few animals; feed shed on the right.
    fence_run(-.9, .05, -.9, .9); fence_run(-.9, .9, .25, .9); fence_run(.25, .9, .25, .05, posts=5); fence_run(-.9, .05, -.6, .05, posts=3); fence_run(-.2, .05, .25, .05, posts=3)
    B(-.3, .55, .05, .36, .1, .08, wood); B(-.3, .55, .085, .32, .07, .006, BLUE)
    placed(cow, -.6, .35, .4, rng); placed(sheep, -.1, .7, 2.5, rng); placed(sheep, -.5, .75, 1.2, rng); placed(pig, .05, .3, 3.6, rng)
    for (x, y) in [(.6, .5), (.78, .7)]:
        bp.revolve(x, y, .0, [[0, 0], [.11, 0], [.12, .1], [.08, .2], [0, .24]], straw, 10)
    B(.6, -.45, .3, .5, .6, .02, light)
    for a in [-1, 1]:
        for b in [-1, 1]: rod((.6 + a * .22, -.45 + b * .27, 0), (.6 + a * .22, -.45 + b * .27, .3), .018, wood)
    bd.shingle_roof(.6, -.45, .58, .68, .31, .12, rng)
    for k in range(3): B(.55 + (k % 2) * .1, -.5 + k * .1, .06, .12, .08, .1, straw)
    for k in range(4): placed(chicken, .7 + rng.uniform(-.1, .1), .05 + rng.uniform(-.1, .1), rng.uniform(0, 6), rng)


def fishing_hut(rng):
    """Land half at source +x, jetty over the water towards source -x (Unity +Z)."""
    r.meshes.clear()
    # Timber hut with an open front facing the water.
    hx, hy, hw, hd, hh = .5, -.35, .6, .7, .45
    for s in [-1, 1]: bd.boards(hx, hy + s * hd / 2, .0, hh, hw, 'x', s)
    bd.boards(hx + hw / 2, hy, .0, hh, hd, 'y', 1)
    for s in [-1, 1]: rod((hx - hw / 2, hy + s * hd / 2, 0), (hx - hw / 2, hy + s * hd / 2, hh), .02, wood)
    B(hx, hy, hh + .01, hw + .06, hd + .06, .02, light); bd.shingle_roof(hx, hy, hw + .12, hd + .12, hh + .02, .16, rng)
    B(hx, hy, .01, hw - .04, hd - .04, .012, plank3)
    for k in range(3): bp.barrel(hx + .15, hy - .2 + k * .14, .02, .12, .04)
    # Jetty on piles out over the water, boat alongside, nets drying on a rack.
    zd = .1
    for k in range(5):
        x = .05 - k * .22
        for s in [-1, 1]: rod((x, .35 + s * .14, -.2), (x, .35 + s * .14, zd), .02, wood)
    for k in range(12): B(.1 - k * .09, .35, zd + .01, .08, .34, .02, plank3 if k % 2 else plank)
    hull = tm.creation.cylinder(radius=.09, height=.55, sections=10); hull.apply_transform(tm.transformations.rotation_matrix(math.pi / 2, [0, 1, 0]))
    hull.apply_scale((1, 1, .5)); hull.apply_translation((-.5, .66, .0)); r.add(hull, plank)
    B(-.5, .66, .045, .5, .14, .01, light)
    for x in [.65, .9]: rod((x, .4, 0), (x, .4, .3), .012, wood)
    rod((.65, .4, .28), (.9, .4, .28), .008, light)
    for k in range(6): B(.67 + k * .04, .4, .2, .035, .006, .14, straw)
    for k in range(3): bp.revolve(.3 + k * .1, .6, .02, [[0, 0], [.04, 0], [.05, .05], [0, .05]], straw, 8)
    for k in range(4): ell(.33 + k * .05, .72, .03, .025, .01, .008, 'ECBC90')   # fish on a board


def hunting_lodge(rng):
    r.meshes.clear(); grass_tile(rng, 2)
    for k in range(10): RK(rng.uniform(-.9, .9), rng.choice([-1, 1]) * rng.uniform(.8, .9), .06, .07, .08, rng.choice(LEAF))
    # Log lodge with a shingle roof and antlers over the door.
    x, y, w, d, h = -.25, -.35, 1.0, .7, .5
    for zz in np.arange(.04, h, .07):
        for s in [-1, 1]:
            rod((x - w / 2 - .03, y + s * d / 2, zz), (x + w / 2 + .03, y + s * d / 2, zz), .035, rng.choice([wood, plank]))
            rod((x + s * w / 2, y - d / 2 - .03, zz + .035), (x + s * w / 2, y + d / 2 + .03, zz + .035), .035, rng.choice([wood, plank]))
    B(x, y, h / 2, w - .02, d - .02, h, plank)
    roof(x, y, w + .12, d + .12, h + .04, .22, 'x', False)
    f = y + d / 2 + .03
    B(x, f, .2, .18, .02, .34, D); B(x, f + .01, .19, .15, .02, .32, plank3)
    for s in [-1, 1]: rod((x, f + .02, .45), (x + s * .1, f + .02, .55), .008, M); rod((x + s * .06, f + .02, .5), (x + s * .08, f + .02, .58), .006, M)
    # Hide-drying frames, spears, a fire pit and a game rack.
    for (fx, fy) in [(.55, .2), (.55, -.4)]:
        for s in [-1, 1]: rod((fx, fy + s * .15, 0), (fx, fy + s * .15, .35), .014, wood)
        rod((fx, fy - .15, .33), (fx, fy + .15, .33), .01, wood); B(fx, fy, .2, .012, .24, .2, rng.choice([plank3, light]))
    C = bp.ring; C(-.3, .45, .03, .06, .1, .04, stone[0], 12); RK(-.3, .45, .05, .04, .03, 'F17334')
    for k in range(3): rod((-.3 + .1 * math.cos(k * 2.1), .45 + .1 * math.sin(k * 2.1), 0), (-.3, .45, .3), .008, wood)
    for k in range(3): bd.log(.1 + k * .06, .7, .35, .012, rng, light)
    bp.crate(-.75, .55, .02, .14, .14, .1)


def gatherer_hut(rng):
    r.meshes.clear(); grass_tile(rng)
    # Round wattle hut with a conical thatch roof; baskets of berries and herbs drying.
    m = tm.creation.cylinder(radius=.2, height=.26, sections=12); m.apply_translation((-.08, -.1, .13)); r.add(m, W)
    for k in range(12):
        a = k * math.tau / 12; rod((-.08 + .205 * math.cos(a), -.1 + .205 * math.sin(a), 0), (-.08 + .205 * math.cos(a), -.1 + .205 * math.sin(a), .26), .01, wood)
    m = tm.creation.cone(radius=.29, height=.32, sections=12); m.apply_translation((-.08, -.1, .24)); r.add(m, straw)
    B(-.08, .11, .1, .1, .02, .18, D)
    for (x, y, c) in [(.25, .2, RED), (.32, .05, DARK), (.15, .32, RED)]:
        bp.revolve(x, y, .0, [[0, 0], [.04, 0], [.055, .06], [0, .06]], straw, 8)
        for k in range(4): RK(x + rng.uniform(-.025, .025), y + rng.uniform(-.025, .025), .065, .015, .012, c)
    for s in [-1, 1]: rod((.3 + s * .12, -.3, 0), (.3 + s * .12, -.3, .25), .01, wood)
    rod((.18, -.3, .24), (.42, -.3, .24), .006, light)
    for k in range(5): RK(.2 + k * .05, -.3, .2, .015, .03, rng.choice(LEAF))
    for k in range(5): RK(rng.uniform(-.45, .45), rng.uniform(.3, .45), .05, .06, .05, rng.choice(LEAF)); RK(rng.uniform(-.45, .45), .4, .08, .012, .012, RED)


JOBS = {}
for mask in range(16): JOBS[f'pasture_{mask:02d}'] = (lambda m=mask: pasture(m, random.Random(700 + m)), 1, 'pasture', True)
for k in ANIMALS: JOBS[f'herd_{k}'] = (lambda k=k: herd(k, random.Random(len(k) * 7)), 1, 'herd', True)
for st in ['young', 'growing', 'ripe']:
    JOBS[f'vineyard_{st}'] = (lambda st=st: vineyard(st, random.Random(5)), 1, 'vineyard', True)
    JOBS[f'olivegrove_{st}'] = (lambda st=st: olive_grove(st, random.Random(6)), 1, 'olivegrove', True)
JOBS['livestock_farm'] = (lambda: livestock_farm(random.Random(3)), 2, None, False)
JOBS['fishing_hut'] = (lambda: fishing_hut(random.Random(4)), 2, None, True)
JOBS['hunting_lodge'] = (lambda: hunting_lodge(random.Random(8)), 2, None, False)
JOBS['gatherer_hut'] = (lambda: gatherer_hut(random.Random(9)), 1, None, False)


def render(name, n, out_dir, overlay):
    V = np.concatenate([m.vertices for m in r.meshes]); assert np.abs(V[:, :2]).max() <= n / 2 + 1e-3, (name, V.min(0), V.max(0))
    zscale = math.sqrt(8192 - 2 * 41.5 ** 2); off = []
    for i in range(4):
        a = i * math.pi / 2; xx = V[:, 0] * math.cos(a) - V[:, 1] * math.sin(a); yy = V[:, 0] * math.sin(a) + V[:, 1] * math.cos(a)
        off.append(np.max(41.5 * n - 41.5 * (xx + yy) + zscale * V[:, 2]))
    height = math.ceil(max(off)) + 3; out_dir.mkdir(parents=True, exist_ok=True)
    ro.render(out_dir, r.meshes, height, n, name + '.glb')
    print(name, 'triangles', sum(len(m.faces) for m in r.meshes), flush=True)


if __name__ == '__main__':
    ro.MATDIR = r.MATDIR = P / 'materials'
    for k in (sys.argv[1:] or list(JOBS)):
        fn, n, group, overlay = JOBS[k]; fn()
        render(k, n, P / 'food' / (group or k) / (k if group else ''), overlay)
