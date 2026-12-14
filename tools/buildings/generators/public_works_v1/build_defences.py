"""Marble & Iron timber defences: palisade wall pieces, wall towers, a gatehouse and a watchtower (all 1x1).
Same method as the other sets: coloured trimesh primitives, materials by colour, textured GLB + four views from
render_overlay (no ground plate, like the quarry and lumberyard, so walls stand on whatever terrain is under them).

Connections use the road set's 4-bit mask (roads_v3/build_roads.py), in this source frame (z up, tile [-.5,.5]):
  1 = +x edge, 2 = +y edge, 4 = -x edge, 8 = -y edge.
In Unity (x,y,z) -> (-y, z, -x), so 1 = Unity -Z, 2 = Unity -X, 4 = Unity +Z, 8 = Unity +X.
A wall line runs through tile centres and meets the tile edge at its midpoint, so any piece joins any other.
The gatehouse passes the wall along x (bits 1|4) and the road along y; turn it in the game for the other axis.
Run:  python build_defences.py [palisade tower gatehouse watchtower]"""
from pathlib import Path
import math, random, sys, json
import numpy as np, trimesh as tm
import render_base as r
import render_overlay as ro
import luxury as lux
P = Path(__file__).resolve().parent
B = r.box; RK = r.rock
D = '371D0F'; wood = '57280E'; light = '92765D'; plank = '7F3A13'; plank2 = '964616'; plank3 = 'AC541C'
iron = '4A4540'; straw = 'B99452'; soil = '91704D'; stone = r.stone
WOODS = [wood, '7F3A13', '964616']
H_WALL = .74          # palisade height to the base of the points
DIRS = {1: (1, 0), 2: (0, 1), 4: (-1, 0), 8: (0, -1)}


def rod(a, b, rad, c): lux.segment(a, b, rad, c)


def log(x, y, h, rad, rng, c=None):
    """Upright sharpened log: shaft plus a short point."""
    c = c or rng.choice(WOODS)
    m = tm.creation.cylinder(radius=rad, height=h, sections=8); m.apply_translation((x, y, h / 2)); r.add(m, c)
    m = tm.creation.cone(radius=rad, height=rad * 2.2, sections=8); m.apply_translation((x, y, h)); r.add(m, light)


def berm(x0, y0, x1, y1, w=.16):
    """Low earth bank along a wall run with a few stones."""
    L = math.hypot(x1 - x0, y1 - y0); cx, cy = (x0 + x1) / 2, (y0 + y1) / 2
    a, b = (L, w) if abs(x1 - x0) > abs(y1 - y0) else (w, L)
    B(cx, cy, .015, a, b, .03, soil)


def wall_run(x0, y0, x1, y1, rng, h=H_WALL, start=0.0):
    """Logs from (x0,y0) to (x1,y1), two binding rails on both faces."""
    L = math.hypot(x1 - x0, y1 - y0)
    if L < .02: return
    ux, uy = (x1 - x0) / L, (y1 - y0) / L; nx, ny = -uy, ux
    berm(x0, y0, x1, y1)
    a0, a1 = max(start, .046), L - .046            # keep log centres one radius inside the run's ends
    n = max(1, round((a1 - a0) / .084) + 1)
    for k in range(n):
        t = a0 + (a1 - a0) * (k / (n - 1) if n > 1 else .5)
        log(x0 + ux * t, y0 + uy * t, h + rng.uniform(-.035, .03), rng.uniform(.038, .045), rng)
    for zz in [.2, h - .14]:
        for s in [-1, 1]:
            rod((x0 + nx * s * .046, y0 + ny * s * .046, zz), (x1 + nx * s * .046, y1 + ny * s * .046, zz), .014, light)


def palisade(mask, rng):
    r.meshes.clear()
    arms = [b for b in (1, 2, 4, 8) if mask & b]
    if not arms:                                    # lone piece: a short straight section along x
        wall_run(-.42, 0, .42, 0, rng)
        for s in [-1, 1]: log(s * .44, 0, H_WALL + .08, .055, rng, wood)
        return
    straight = mask in (5, 10)
    if straight:
        dx, dy = DIRS[arms[0]]; wall_run(-dx * .5, -dy * .5, dx * .5, dy * .5, rng)
    else:
        for b in arms:
            dx, dy = DIRS[b]; wall_run(0, 0, dx * .5, dy * .5, rng, start=.06)
        log(0, 0, H_WALL + .1, .06, rng, wood)        # corner/junction post
        if len(arms) == 1:                             # end of a line: a heavier end post and a prop
            dx, dy = DIRS[arms[0]]; rod((-dx * .02 + dy * .14, -dy * .02 + dx * .14, .02), (0, 0, .5), .02, light)
            rod((-dx * .02 - dy * .14, -dy * .02 - dx * .14, .02), (0, 0, .5), .02, light)


def shingle_roof(x, y, w, d, z, rise, rng, hip=True, colours=None):
    """Hipped (pyramid when square) roof of timber shingles, built as rows of overlapping boards."""
    hw, hd = w / 2, d / 2; rows = 6
    for i in range(rows):
        t0, t1 = i / rows, (i + 1) / rows
        for s0 in range(4):
            # one trapezoid band per side, as a thin prism
            def side(t):
                k = 1 - t; a, b = hw * k, hd * k; zz = z + rise * t
                return [(-a, b, zz), (a, b, zz), (a, -b, zz), (-a, -b, zz)]
            A, Bq = side(t0), side(t1 + .02)
            p0, p1 = A[s0], A[(s0 + 1) % 4]; q0, q1 = Bq[s0], Bq[(s0 + 1) % 4]
            v = [[x + p[0], y + p[1], p[2] - .012] for p in (p0, p1)] + [[x + q[0], y + q[1], q[2] - .012] for q in (q0, q1)]
            v += [[a, b, c + .024] for a, b, c in v]
            f = [[0, 1, 3], [0, 3, 2], [4, 7, 5], [4, 6, 7], [0, 4, 5], [0, 5, 1], [2, 3, 7], [2, 7, 6], [0, 2, 6], [0, 6, 4], [1, 5, 7], [1, 7, 3]]
            r.add(tm.Trimesh(vertices=v, faces=f, process=False), rng.choice(colours or [plank, plank2, plank3]))
    m = tm.creation.cone(radius=.03, height=.08, sections=8); m.apply_translation((x, y, z + rise - .01)); r.add(m, wood)


def boards(x, y, z0, z1, w, axis, face, c=plank):
    """Vertical-board wall panel centred at (x,y): width w along axis, outward side face (+1/-1)."""
    h = z1 - z0; n = max(2, round(w / .055))
    for k in range(n):
        t = -w / 2 + (k + .5) * w / n; cc = c if k % 3 else plank2
        if axis == 'x': B(x + t, y, z0 + h / 2, w / n - .004, .03, h, cc)
        else: B(x, y + t, z0 + h / 2, .03, w / n - .004, h, cc)
    for zz in [z0 + .05, z1 - .05]:
        if axis == 'x': B(x, y + face * .02, zz, w, .015, .025, light)
        else: B(x + face * .02, y, zz, .015, w, .025, light)


def timber_tower(cx, cy, half, top, rng, gallery=.07, roof_rise=.3, slits=True):
    """Square timber tower: corner posts, board walls, an overhanging fighting gallery and a shingle roof."""
    for a in [-1, 1]:
        for b in [-1, 1]:
            B(cx + a * half, cy + b * half, .04, .1, .1, .08, 'DEAE82')
            m = tm.creation.cylinder(radius=.042, height=top + .2, sections=8); m.apply_translation((cx + a * half, cy + b * half, (top + .2) / 2)); r.add(m, wood)
    lower = top - .24
    for s in [-1, 1]:
        boards(cx, cy + s * half, .03, lower, 2 * half - .06, 'x', s, plank2)
        boards(cx + s * half, cy, .03, lower, 2 * half - .06, 'y', s, plank2)
    B(cx, cy, lower + .02, 2 * half + 2 * gallery + .02, 2 * half + 2 * gallery + .02, .04, light)   # gallery floor
    g = half + gallery
    for a in [-1, 1]:                                                                              # joists under the overhang
        for t in [-.6, 0, .6]:
            rod((cx + a * half, cy + t * half, lower - .12), (cx + a * g, cy + t * half, lower), .014, light)
            rod((cx + t * half, cy + a * half, lower - .12), (cx + t * half, cy + a * g, lower), .014, light)
    for s in [-1, 1]:
        boards(cx, cy + s * g, lower + .04, top, 2 * g, 'x', s, plank3)
        boards(cx + s * g, cy, lower + .04, top, 2 * g, 'y', s, plank3)
        if slits:
            for t in [-.45, .45]:
                B(cx + t * g, cy + s * (g + .018), lower + .15, .03, .01, .08, D)
                B(cx + s * (g + .018), cy + t * g, lower + .15, .01, .03, .08, D)
    for a in [-1, 1]:
        for b in [-1, 1]:
            m = tm.creation.cylinder(radius=.022, height=.2, sections=6); m.apply_translation((cx + a * (g - .02), cy + b * (g - .02), top + .1)); r.add(m, wood)
    B(cx, cy, top + .21, 2 * g + .04, 2 * g + .04, .03, light)
    shingle_roof(cx, cy, 2 * g + .12, 2 * g + .12, top + .225, roof_rise, rng)


def tower(mask, rng):
    r.meshes.clear()
    half = .24
    for b in (1, 2, 4, 8):
        if mask & b:
            dx, dy = DIRS[b]; wall_run(dx * (half + .04), dy * (half + .04), dx * .5, dy * .5, rng)
    timber_tower(0, 0, half, 1.08, rng)
    if not mask & 2: B(0, half + .016, .2, .14, .012, .34, D); B(0, half + .03, .2, .12, .02, .32, plank2)  # door on the inner (+y) side
    else: B(half + .016, 0, .2, .012, .14, .34, D); B(half + .03, 0, .2, .02, .12, .32, plank2)


def gatehouse(rng):
    r.meshes.clear()
    half, tx = .12, .282        # flanking towers: half-width .12 at x = +-.29; gate opening x in (-.17,.17)
    for s in [-1, 1]:
        wall_run(s * (tx + half - .03), 0, s * .5, 0, rng)
        timber_tower(s * tx, 0, half, 1.16, rng, gallery=.03, roof_rise=.22)
    # Bridge over the gate between the towers: beam, board parapets with slits, plank deck.
    zb = .82
    for yy in [-half + .02, half - .02]:
        B(0, yy, zb, 2 * (tx - half) + .04, .07, .08, wood)
        boards(0, yy + (.02 if yy > 0 else -.02), zb + .05, zb + .3, 2 * (tx - half), 'x', 1 if yy > 0 else -1, plank3)
        for t in [-.07, .07]: B(t, yy + (.04 if yy > 0 else -.04), zb + .2, .03, .01, .08, D)
    B(0, 0, zb + .05, 2 * (tx - half) + .02, 2 * half, .03, light)
    for yy in [-half + .02, half - .02]:
        for s in [-1, 1]: rod((s * (tx - half), yy, zb - .2), (s * (tx - half - .09), yy, zb - .03), .016, light)
    # Gate: two board leaves swung inward (towards -y), iron bands, threshold beam and a packed road.
    for s in [-1, 1]:
        hx = s * (tx - half - .005); L = .155; ang = math.radians(70)
        ex, ey = hx - s * L * math.cos(ang), -L * math.sin(ang)
        v = []
        for zz in [.02, .62]:
            v += [[hx, 0, zz], [ex, ey, zz]]
        nx, ny = (ey - 0), -(ex - hx); nl = math.hypot(nx, ny); nx, ny = nx / nl * .024, ny / nl * .024
        v = v + [[a + nx, b + ny, c] for a, b, c in v]
        f = [[0, 1, 3], [0, 3, 2], [4, 7, 5], [4, 6, 7], [0, 4, 5], [0, 5, 1], [2, 3, 7], [2, 7, 6], [0, 2, 6], [0, 6, 4], [1, 5, 7], [1, 7, 3]]
        r.add(tm.Trimesh(vertices=v, faces=f, process=False), plank)
        for zz in [.14, .48]: rod((hx + nx * 1.2, ny * 1.2, zz), (ex + nx * 1.2, ey + ny * 1.2, zz), .012, iron)
    B(0, half - .01, .02, 2 * (tx - half), .05, .04, wood)
    # Torch brackets on the outer (+y) faces.
    for s in [-1, 1]:
        rod((s * (tx - half + .02), half + .02, .62), (s * (tx - half + .02), half + .07, .68), .01, iron)
        RK(s * (tx - half + .02), half + .07, .71, .018, .028, 'F17334')


def watchtower(rng):
    r.meshes.clear()
    base, topw, zp = .34, .2, 1.32
    legs = []
    for a in [-1, 1]:
        for b in [-1, 1]:
            p0 = (a * base, b * base, .0); p1 = (a * topw, b * topw, zp + .34); legs.append((p0, p1))
            B(a * base, b * base, .035, .1, .1, .07, 'DEAE82'); rod(p0, p1, .036, wood)
    def at(p0, p1, t): return tuple(p0[i] + (p1[i] - p0[i]) * t for i in range(3))
    order = [0, 1, 3, 2]
    for i in range(4):
        la, lb = legs[order[i]], legs[order[(i + 1) % 4]]
        for t0, t1 in [(.08, .5), (.5, .92)]:                         # X braces on each face, two storeys
            rod(at(*la, t0 * .78), at(*lb, t1 * .78), .013, light); rod(at(*lb, t0 * .78), at(*la, t1 * .78), .013, light)
        for t in [.39, .78]: rod(at(*la, t), at(*lb, t), .016, light)
    # Platform, plank railing, roof posts and a thatched hip roof.
    pw = topw + .1
    B(0, 0, zp, 2 * pw, 2 * pw, .04, light)
    for s in [-1, 1]:
        for k in range(7):
            t = -pw + (k + .5) * 2 * pw / 7
            B(t, s * pw, zp + .13, .05, .025, .22, plank3 if k % 2 else plank)
            B(s * pw, t, zp + .13, .025, .05, .22, plank3 if k % 2 else plank)
        B(0, s * pw, zp + .25, 2 * pw + .03, .04, .03, light); B(s * pw, 0, zp + .25, .04, 2 * pw + .03, .03, light)
    for a in [-1, 1]:
        for b in [-1, 1]:
            m = tm.creation.cylinder(radius=.022, height=.42, sections=6); m.apply_translation((a * (pw - .02), b * (pw - .02), zp + .23)); r.add(m, wood)
    B(0, 0, zp + .44, 2 * pw + .08, 2 * pw + .08, .03, light)
    shingle_roof(0, 0, 2 * pw + .2, 2 * pw + .2, zp + .455, .32, rng, colours=[straw])   # thatch
    # Ladder on the front (+y), horn and a brazier on the platform.
    for s in [-1, 1]: rod((s * .07, base + .08, .0), (s * .07, pw + .02, zp), .013, light)
    for k in range(10):
        t = (k + .5) / 10; y = base + .08 + (pw + .02 - base - .08) * t
        rod((-.07, y, zp * t), (.07, y, zp * t), .009, wood)
    m = tm.creation.cylinder(radius=.03, height=.05, sections=8); m.apply_translation((-.08, -.08, zp + .045)); r.add(m, iron)
    RK(-.08, -.08, zp + .08, .022, .03, 'F17334')
    rod((.1, -.1, zp + .2), (.16, -.04, zp + .24), .012, 'C7A76A')


# ---------------------------------------------------------------- stone variants
ST, ST2, ST3 = 'DEAE82', 'D3A57E', 'ECBC90'
S_H, S_T = .7, .2      # stone curtain wall height and thickness


def merlons(x0, y0, x1, y1, z, rng, thick=.05, h=.11):
    L = math.hypot(x1 - x0, y1 - y0)
    if L < .03: return
    ux, uy = (x1 - x0) / L, (y1 - y0) / L; n = max(1, round(L / .13))
    for k in range(n):
        t = (k + .5) * L / n; w = L / n * .55
        B(x0 + ux * t, y0 + uy * t, z + h / 2, w if abs(ux) > .5 else thick, w if abs(uy) > .5 else thick, h, ST3)


def stone_run(x0, y0, x1, y1, rng, h=S_H, t=S_T):
    """Ashlar curtain wall from (x0,y0) to (x1,y1): plinth, coursed face, walkway, merlons on both faces."""
    L = math.hypot(x1 - x0, y1 - y0)
    if L < .01: return
    ux, uy = (x1 - x0) / L, (y1 - y0) / L; nx, ny = -uy, ux; cx, cy = (x0 + x1) / 2, (y0 + y1) / 2
    ax = abs(ux) > .5
    B(cx, cy, .05, L if ax else t + .06, L if not ax else t + .06, .1, ST2)
    B(cx, cy, h / 2, L if ax else t, L if not ax else t, h, ST)
    for zz in [.32, h - .01]:
        B(cx, cy, zz, L if ax else t + .02, L if not ax else t + .02, .025, ST3)
    for s in [-1, 1]:
        merlons(x0 + nx * s * (t / 2 - .025), y0 + ny * s * (t / 2 - .025), x1 + nx * s * (t / 2 - .025), y1 + ny * s * (t / 2 - .025), h, rng)
    # a few weathered / darker blocks on the faces
    for _ in range(int(L * 6)):
        tt = rng.uniform(.05, L - .05); zz = rng.uniform(.12, h - .1); s = rng.choice([-1, 1])
        px, py = x0 + ux * tt + nx * s * (t / 2 + .002), y0 + uy * tt + ny * s * (t / 2 + .002)
        B(px, py, zz, .09 if ax else .006, .006 if ax else .09, .05, rng.choice([ST2, ST3]))


def stone_wall(mask, rng):
    r.meshes.clear()
    arms = [b for b in (1, 2, 4, 8) if mask & b]
    if not arms:
        stone_run(-.4, 0, .4, 0, rng); return
    if mask in (5, 10):
        dx, dy = DIRS[arms[0]]; stone_run(-dx * .5, -dy * .5, dx * .5, dy * .5, rng); return
    B(0, 0, .05, S_T + .06, S_T + .06, .1, ST2); B(0, 0, S_H / 2, S_T, S_T, S_H, ST)
    for zz in [.32, S_H - .01]: B(0, 0, zz, S_T + .02, S_T + .02, .025, ST3)
    for b in arms:
        dx, dy = DIRS[b]; stone_run(dx * S_T / 2, dy * S_T / 2, dx * .5, dy * .5, rng)
    for b in (1, 2, 4, 8):          # close the junction's open sides with a parapet
        if mask & b: continue
        dx, dy = DIRS[b]; e = S_T / 2 - .025
        merlons(dx * e - dy * S_T / 2, dy * e - dx * S_T / 2, dx * e + dy * S_T / 2, dy * e + dx * S_T / 2, S_H, rng)


def stone_tower_body(cx, cy, half, top, rng, door_face=None):
    B(cx, cy, .06, 2 * half + .1, 2 * half + .1, .12, ST2)
    B(cx, cy, top / 2, 2 * half, 2 * half, top, ST)
    for zz in [.36, top - .3]: B(cx, cy, zz, 2 * half + .03, 2 * half + .03, .03, ST3)
    for zz in [.55, top - .17]:
        for s in [-1, 1]:
            B(cx, cy + s * (half + .003), zz, .035, .01, .1, D); B(cx + s * (half + .003), cy, zz, .01, .035, .1, D)
    for _ in range(14):
        s = rng.choice([-1, 1]); a = rng.uniform(-half + .05, half - .05); zz = rng.uniform(.15, top - .1)
        if rng.random() < .5: B(cx + a, cy + s * (half + .003), zz, .08, .006, .05, rng.choice([ST2, ST3]))
        else: B(cx + s * (half + .003), cy + a, zz, .006, .08, .05, rng.choice([ST2, ST3]))
    # projecting corbelled top with merlons
    g = half + .04
    for k in range(5):
        t = -half + (k + .5) * 2 * half / 5
        for s in [-1, 1]:
            B(cx + t, cy + s * (half + .02), top - .02, .04, .04, .05, ST2); B(cx + s * (half + .02), cy + t, top - .02, .04, .04, .05, ST2)
    B(cx, cy, top + .02, 2 * g, 2 * g, .04, ST3)
    for s in [-1, 1]:
        merlons(cx - g, cy + s * (g - .025), cx + g, cy + s * (g - .025), top + .04, rng, .05, .13)
        merlons(cx + s * (g - .025), cy - g, cx + s * (g - .025), cy + g, top + .04, rng, .05, .13)
        B(cx, cy + s * (g - .025), top + .065, 2 * g, .05, .05, ST3); B(cx + s * (g - .025), cy, top + .065, .05, 2 * g, .05, ST3)


def stone_tower(mask, rng):
    r.meshes.clear(); half = .26
    for b in (1, 2, 4, 8):
        if mask & b:
            dx, dy = DIRS[b]; stone_run(dx * half, dy * half, dx * .5, dy * .5, rng)
    stone_tower_body(0, 0, half, 1.12, rng)
    rod((0, 0, 1.16), (0, 0, 1.5), .01, wood); B(.06, 0, 1.43, .12, .006, .1, '8B4436')
    if not mask & 2:
        B(0, half + .004, .2, .14, .012, .32, D); B(0, half + .012, .19, .12, .012, .3, plank2)
        B(0, half + .01, .37, .2, .03, .04, ST3)
    else:
        B(half + .004, 0, .2, .012, .14, .32, D); B(half + .012, 0, .19, .012, .12, .3, plank2)
        B(half + .01, 0, .37, .03, .2, .04, ST3)


def stone_gatehouse(rng):
    r.meshes.clear(); half, tx = .13, .3
    for s in [-1, 1]:
        stone_run(s * (tx + half), 0, s * .5, 0, rng)
        stone_tower_body(s * tx, 0, half, 1.2, rng)
    # Passage between the towers: arch of voussoirs under a stone attic with a walkway and merlons.
    gw = tx - half; za = .62; dep = 2 * half
    B(0, 0, (za + .3 + .95) / 2 + .02, 2 * gw, dep, .95 - za - .3 + .35, ST)
    for k in range(9):
        a = math.pi * (k + .5) / 9; rx, rz = gw * math.cos(a), za + gw * .7 * math.sin(a)
        blk = tm.creation.box(extents=(.06, dep + .02, .07)); blk.apply_transform(tm.transformations.rotation_matrix(-(a - math.pi / 2), [0, 1, 0]))
        blk.apply_translation((rx, 0, rz)); r.add(blk, ST3 if k != 4 else 'FFF4DE')
    for s in [-1, 1]:   # fill the spandrels
        B(s * (gw * .7), 0, za + .14, gw * .6, dep, .14, ST)
    B(0, 0, .97, 2 * gw + .02, dep + .03, .03, ST3)
    for s in [-1, 1]: merlons(-gw, s * (half - .025), gw, s * (half - .025), .985, rng, .05, .12)
    B(0, half + .004, .88, .3, .01, .07, 'FFF4DE')
    for k in range(2): B(0, half + .01, .87 + k * .025, .22, .006, .008, D)
    # Wooden doors (open leaves with iron bands), threshold and road, as on the timber gatehouse.
    for s in [-1, 1]:
        hx = s * (gw - .005); L = gw - .01; ang = math.radians(70)
        ex, ey = hx - s * L * math.cos(ang), -L * math.sin(ang)
        v = []
        for zz in [.02, za - .02]: v += [[hx, -half + .03, zz], [ex, ey - half + .03, zz]]
        nx, ny = ey, -(ex - hx); nl = math.hypot(nx, ny); nx, ny = nx / nl * .024, ny / nl * .024
        v = v + [[a + nx, b + ny, c] for a, b, c in v]
        f = [[0, 1, 3], [0, 3, 2], [4, 7, 5], [4, 6, 7], [0, 4, 5], [0, 5, 1], [2, 3, 7], [2, 7, 6], [0, 2, 6], [0, 6, 4], [1, 5, 7], [1, 7, 3]]
        r.add(tm.Trimesh(vertices=v, faces=f, process=False), plank)
        for zz in [.14, .45]: rod((hx + nx * 1.2, -half + .03 + ny * 1.2, zz), (ex + nx * 1.2, ey - half + .03 + ny * 1.2, zz), .012, iron)
    B(0, 0, .02, 2 * gw, .05, .04, ST2)
    for s in [-1, 1]:
        rod((s * (gw + .02), half + .02, .5), (s * (gw + .02), half + .07, .56), .01, iron)
        RK(s * (gw + .02), half + .07, .59, .018, .028, 'F17334')


def render(name, out_dir):
    V = np.concatenate([m.vertices for m in r.meshes]); assert np.abs(V[:, :2]).max() <= .5 + 1e-3, (name, V.min(0), V.max(0))
    zscale = math.sqrt(8192 - 2 * 41.5 ** 2); off = []
    for i in range(4):
        a = i * math.pi / 2; xx = V[:, 0] * math.cos(a) - V[:, 1] * math.sin(a); yy = V[:, 0] * math.sin(a) + V[:, 1] * math.cos(a)
        off.append(np.max(41.5 - 41.5 * (xx + yy) + zscale * V[:, 2]))
    height = math.ceil(max(off)) + 3
    out_dir.mkdir(parents=True, exist_ok=True)
    ro.render(out_dir, r.meshes, height, 1, name + '.glb')
    (out_dir / (name + '.json')).write_text(json.dumps(dict(footprint=[1, 1], triangles=sum(len(m.faces) for m in r.meshes),
                                                             bounds=[V.min(0).tolist(), V.max(0).tolist()], canvas=[128, height]), indent=2))
    print(name, 'triangles', sum(len(m.faces) for m in r.meshes), 'canvas', height, flush=True)


def build(kind):
    ro.MATDIR = r.MATDIR = P / 'materials'
    MOD = {'palisade': palisade, 'tower': tower, 'stone_wall': stone_wall, 'stone_tower': stone_tower}
    if kind in MOD:
        for mask in range(16):
            rng = random.Random(1000 * list(MOD).index(kind) + mask)
            MOD[kind](mask, rng)
            render(f'{kind}_{mask:02d}', P / 'defences' / kind / f'mask_{mask:02d}')
    else:
        {'gatehouse': gatehouse, 'watchtower': watchtower, 'stone_gatehouse': stone_gatehouse}[kind](random.Random(len(kind)))
        render(kind, P / 'defences' / kind)


if __name__ == '__main__':
    for k in (sys.argv[1:] or ['palisade', 'tower', 'gatehouse', 'watchtower']): build(k)
