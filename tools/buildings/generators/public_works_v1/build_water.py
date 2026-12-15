"""Marble & Iron water supply (D50, 2026-12-15): the aqueduct (16 neighbour-mask pieces, 1x1), the spring house
(2x2), the public fountain (1x1) and the cistern (2x2). Wells are gone; water comes by aqueduct.
Same method as the other sets: coloured trimesh primitives, materials by colour, textured GLB + four views from
render_overlay. No baked ground (owner rule): the aqueduct's piers, the fountain's basin and the cistern's vaults
stand on the terrain; only the spring house has a real stone platform round its basin.

Aqueduct connections use the road and wall mask, in this source frame (z up, tile [-.5,.5]):
  1 = +x edge, 2 = +y edge, 4 = -x edge, 8 = -y edge  (same numbers as the game's RoadMap.East/North/West/South).
Every tile has a pier at its centre; each arm carries half an arch out to the tile edge, where it meets the next
tile's half arch, so any piece joins any other. The channel (specus) runs along the top, open, with its floor at
CHANNEL_FLOOR: the game draws the water in it only while water flows (AqueductsView).
Run:  python build_water.py [aqueduct springhouse fountain cistern]"""
from pathlib import Path
import math, random, sys, json
import numpy as np, trimesh as tm
import render_base as r
import render_overlay as ro
import build_public as bp
from build_forum import roof
P = Path(__file__).resolve().parent
B = r.box; C = r.cyl; RK = r.rock
rod, revolve, ring, amphora = bp.rod, bp.revolve, bp.ring, bp.amphora
ST, ST2, ST3, ST4 = 'DEAE82', 'D3A57E', 'ECBC90', 'C89E7B'
M = 'FFF4DE'; W = 'F2C59D'; D = '371D0F'; BLUE = '487D86'; bronze = '82643D'; wood = '57280E'; light = '92765D'
clay = 'B7411F'; pot = 'C74C25'; iron = '4A4540'; LEAF = ['43600D', '60712C', '99AA0C']
DIRS = {1: (1, 0), 2: (0, 1), 4: (-1, 0), 8: (0, -1)}

PIER = .26              # pier width
SPRING = .24            # arch springing height
DECK = .8               # top of the arcade, bottom of the channel slab
CHANNEL_FLOOR = .86     # inside floor of the channel (water surface a little above: AqueductsView.WaterHeight)
CHANNEL_TOP = 1.0       # top of the channel walls
WIDTH = .26             # width of the arcade and channel


def run_box(x0, y0, x1, y1, z0, z1, w, c):
    """A box from (x0,y0) to (x1,y1) along one axis, w wide across it, from height z0 to z1."""
    cx, cy = (x0 + x1) / 2, (y0 + y1) / 2
    L = abs(x1 - x0) + abs(y1 - y0)
    a, b = (L, w) if abs(x1 - x0) > abs(y1 - y0) else (w, L)
    if L > 1e-4 and z1 > z0: B(cx, cy, (z0 + z1) / 2, a, b, z1 - z0, c)


def half_arch(dx, dy, rng):
    """Half an arch from the pier face out to the tile edge (the apex sits on the edge), with the spandrel above."""
    rad = .5 - PIER / 2
    n = 7
    for k in range(n):
        t0 = PIER / 2 + rad * k / n; t1 = PIER / 2 + rad * (k + 1) / n
        tm_ = (t0 + t1) / 2
        z_arc = SPRING + math.sqrt(max(0.0, rad ** 2 - (.5 - tm_) ** 2))
        run_box(dx * t0, dy * t0, dx * t1, dy * t1, z_arc, DECK, WIDTH, ST if k % 2 else ST3)
        run_box(dx * t0, dy * t0, dx * t1, dy * t1, z_arc - .03, z_arc, WIDTH + .01, ST2)   # voussoirs
    # cornice between arcade and channel
    run_box(dx * PIER / 2, dy * PIER / 2, dx * .5, dy * .5, DECK - .03, DECK, WIDTH + .04, ST3)


def channel(dx, dy, x0=None):
    """The open channel along an arm: slab, floor and two side walls, from the centre square to the tile edge."""
    s = WIDTH / 2 if x0 is None else x0
    run_box(dx * s, dy * s, dx * .5, dy * .5, DECK, CHANNEL_FLOOR, WIDTH, ST2)
    nx, ny = -dy, dx
    for side in (-1, 1):
        off = side * (WIDTH / 2 - .025)
        run_box(dx * s + nx * off, dy * s + ny * off, dx * .5 + nx * off, dy * .5 + ny * off, CHANNEL_FLOOR, CHANNEL_TOP, .05, ST)
    run_box(dx * s, dy * s, dx * .5, dy * .5, CHANNEL_FLOOR - .005, CHANNEL_FLOOR + .005, WIDTH - .1, ST4)   # mortar lining


def aqueduct(mask, rng):
    r.meshes.clear()
    arms = [b for b in (1, 2, 4, 8) if mask & b]
    # Pier with footing (a little below ground, for slopes) and impost.
    B(0, 0, .02, PIER + .08, PIER + .08, .14, ST2)
    B(0, 0, (SPRING + .06) / 2, PIER, PIER, SPRING + .06, ST)
    B(0, 0, SPRING + .03, PIER + .04, PIER + .04, .04, ST3)
    B(0, 0, (SPRING + DECK) / 2, PIER, PIER, DECK - SPRING, ST)
    for _ in range(6):   # weathered blocks
        a = rng.uniform(-PIER / 2 + .03, PIER / 2 - .03); z = rng.uniform(.08, DECK - .08); s = rng.choice([-1, 1])
        if rng.random() < .5: B(a, s * (PIER / 2 + .003), z, .06, .006, .04, rng.choice([ST2, ST3, ST4]))
        else: B(s * (PIER / 2 + .003), a, z, .006, .06, .04, rng.choice([ST2, ST3, ST4]))
    # Centre square of the channel.
    B(0, 0, (DECK + CHANNEL_FLOOR) / 2, WIDTH, WIDTH, CHANNEL_FLOOR - DECK, ST2)
    B(0, 0, CHANNEL_FLOOR, WIDTH - .1, WIDTH - .1, .01, ST4)
    if not arms:
        # A lone pier: a short stretch of channel, closed at both ends, ready to be joined.
        for b in (1, 4): channel(*DIRS[b])
        for b in (1, 4):
            dx, dy = DIRS[b]; B(dx * .48, 0, (CHANNEL_FLOOR + CHANNEL_TOP) / 2, .04, WIDTH, CHANNEL_TOP - CHANNEL_FLOOR, ST)
        for b in (2, 8):
            dx, dy = DIRS[b]; B(0, dy * (WIDTH / 2 - .025), (CHANNEL_FLOOR + CHANNEL_TOP) / 2, WIDTH, .05, CHANNEL_TOP - CHANNEL_FLOOR, ST)
        return
    for b in arms:
        dx, dy = DIRS[b]
        half_arch(dx, dy, rng)
        channel(dx, dy)
    # Close the centre square's open sides with channel wall.
    for b in (1, 2, 4, 8):
        if mask & b: continue
        dx, dy = DIRS[b]; e = WIDTH / 2 - .025
        if dx: B(dx * e, 0, (CHANNEL_FLOOR + CHANNEL_TOP) / 2, .05, WIDTH, CHANNEL_TOP - CHANNEL_FLOOR, ST)
        else: B(0, dy * e, (CHANNEL_FLOOR + CHANNEL_TOP) / 2, WIDTH, .05, CHANNEL_TOP - CHANNEL_FLOOR, ST)


def springhouse(rng):
    """The spring house (caput aquae): a small vaulted stone well-house over the spring, with a pedimented front,
    a settling basin before it and the outlet where the aqueduct's channel begins; a little shrine to the nymphs."""
    r.meshes.clear()
    # Stone platform round the basin (a real foundation) and the house at the back.
    B(0, .05, .03, 1.7, 1.6, .06, ST2)
    B(0, -.45, .3, 1.1, .8, .6, ST)
    for zz in (.2, .45): B(0, -.45, zz, 1.13, .83, .025, ST3)
    roof(0, -.45, 1.18, .88, .6, .2, 'y', True)
    # Arched opening on the front with the spring's water showing.
    B(0, -.045, .22, .34, .02, .34, D)
    for k in range(7):
        a = math.pi * k / 6; B(.17 * math.cos(a), -.04, .39 + .14 * math.sin(a), .07, .03, .05, ST3)
    # Settling basin in front: stone kerb, water.
    B(0, .32, .08, 1.0, .54, .16, ST3)
    B(0, .32, .145, .9, .44, .02, BLUE)
    # Outlet to the aqueduct on the +x side, a short channel to the tile edge.
    run_box(.5, .32, 1.0, .32, .06, .2, .2, ST2)
    run_box(.5, .32, 1.0, .32, .2, .21, .12, BLUE)
    for s in (-1, 1): run_box(.5, .32 + s * .085, 1.0, .32 + s * .085, .2, .26, .035, ST)
    # Nymph shrine: a niche on a pillar with a little statue and offerings.
    B(-.7, .55, .2, .18, .14, .4, ST); B(-.7, .55, .42, .22, .18, .04, ST3)
    RK(-.7, .55, .5, .035, .06, M); RK(-.7, .55, .58, .025, .025, M)
    for k in range(3): RK(-.76 + k * .06, .64, .43, .012, .012, rng.choice(['B94F69', 'D56D72', 'EF92A4']))
    for (x, y) in [(-.75, -.8), (.75, -.8), (-.75, .0)]:
        for _ in range(6): RK(x + rng.uniform(-.08, .08), y + rng.uniform(-.06, .06), .05, .05, .05, rng.choice(LEAF))
    amphora(.65, .75, 0, .8, pot); amphora(.75, .7, 0, .7)
    return 2


def fountain(rng):
    """A public fountain (lacus) on the street: a basin of four big stone slabs, a pillar with a carved face and a
    bronze spout, the overflow running off; a water jar waiting its turn."""
    r.meshes.clear()
    bx, by = 0, .02
    for (x, y, a, b) in [(0, by - .2, .66, .06), (0, by + .2, .66, .06), (-.3, by, .06, .46), (.3, by, .06, .46)]:
        B(bx + x, y, .1, a, b, .2, rng.choice([ST, ST3]))
    B(bx, by, .02, .6, .36, .04, ST2)
    B(bx, by, .17, .56, .34, .02, BLUE)
    # Pillar at the back with a face and the spout.
    B(bx, by - .27, .26, .14, .1, .52, ST)
    B(bx, by - .27, .53, .17, .13, .04, ST3)
    RK(bx, by - .215, .4, .04, .045, ST4)
    rod((bx, by - .22, .33), (bx, by - .13, .3), .012, bronze)
    rod((bx, by - .13, .3), (bx, by - .1, .19), .006, BLUE)
    # Overflow slot and a wet stone at the front.
    B(bx, by + .235, .19, .08, .02, .02, D)
    B(bx, by + .3, .005, .14, .1, .01, ST4)
    amphora(.36, .36, 0, .8, pot); amphora(-.38, .34, 0, .7)
    return 1


def cistern(rng):
    """A cistern: two long stone vaults half sunk in the ground under a plastered roof, a well-head with a pulley
    for drawing water, steps down to a door, and the channel from the aqueduct entering at the side."""
    r.meshes.clear()
    for xx in (-.38, .38):
        m = tm.creation.cylinder(radius=.36, height=1.5, sections=24)
        m.apply_transform(tm.transformations.rotation_matrix(math.pi / 2, [1, 0, 0]))
        m.apply_translation((xx, -.05, .05)); r.add(m, ST)
        for yy in (-.79, .69): B(xx, yy, .2, .72, .06, .38, ST2)   # end walls
    B(0, -.05, .25, .12, 1.5, .4, ST3)                              # the joint between the vaults
    for s in (-1, 1): B(s * .76, -.05, .12, .06, 1.52, .24, ST2)    # side walls
    # Well-head with a pulley frame on the ridge.
    ring(0, .1, .4, .07, .12, .14, ST3, 14); C(0, .1, .47, .075, .005, BLUE)
    for s in (-1, 1): rod((s * .13, .1, .4), (s * .13, .1, .66), .012, wood)
    rod((-.15, .1, .65), (.15, .1, .65), .01, wood); C(0, .1, .65, .04, .03, light)
    rod((0, .1, .62), (0, .1, .5), .003, D); revolve(0, .1, .45, [[0, 0], [.025, 0], [.03, .05], [0, .05]], wood, 8)
    # Steps and a door at the front.
    for k in range(3): B(.0, .78 + k * .06, .12 - k * .04, .3, .06, .24 - k * .08, ST2 if k % 2 else ST3)
    B(0, .72, .16, .16, .02, .24, D)
    # The channel from the aqueduct comes in at the -x side.
    run_box(-1.0, -.4, -.76, -.4, .12, .26, .2, ST2)
    for s in (-1, 1): run_box(-1.0, -.4 + s * .085, -.76, -.4 + s * .085, .26, .32, .035, ST)
    amphora(.6, .85, 0, .8, pot); amphora(.72, .8, 0, .7)
    return 2


def render(name, out_dir, n):
    V = np.concatenate([m.vertices for m in r.meshes]); assert np.abs(V[:, :2]).max() <= n / 2 + 1e-3, (name, V.min(0), V.max(0))
    zscale = math.sqrt(8192 - 2 * 41.5 ** 2); off = []
    for i in range(4):
        a = i * math.pi / 2; xx = V[:, 0] * math.cos(a) - V[:, 1] * math.sin(a); yy = V[:, 0] * math.sin(a) + V[:, 1] * math.cos(a)
        off.append(np.max(41.5 * n - 41.5 * (xx + yy) + zscale * V[:, 2]))
    height = math.ceil(max(off)) + 3
    out_dir.mkdir(parents=True, exist_ok=True)
    ro.render(out_dir, r.meshes, height, n, name + '.glb')
    (out_dir / (name + '.json')).write_text(json.dumps(dict(footprint=[n, n], triangles=sum(len(m.faces) for m in r.meshes),
                                                             bounds=[V.min(0).tolist(), V.max(0).tolist()], canvas=[128 * n, height]), indent=2))
    print(name, 'triangles', sum(len(m.faces) for m in r.meshes), 'canvas', height, flush=True)


SEEDS = {'springhouse': 211, 'fountain': 223, 'cistern': 227}


def build(kind):
    ro.MATDIR = r.MATDIR = P / 'materials_civic'
    if kind == 'aqueduct':
        for mask in range(16):
            aqueduct(mask, random.Random(2000 + mask))
            render(f'aqueduct_{mask:02d}', P / 'water' / 'aqueduct' / f'mask_{mask:02d}', 1)
    else:
        n = {'springhouse': springhouse, 'fountain': fountain, 'cistern': cistern}[kind](random.Random(SEEDS[kind]))
        render(kind, P / 'water' / kind, n)


if __name__ == '__main__':
    for k in (sys.argv[1:] or ['aqueduct', 'springhouse', 'fountain', 'cistern']): build(k)
