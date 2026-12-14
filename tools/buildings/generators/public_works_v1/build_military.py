"""Marble & Iron military set: defensive ditch and earthen rampart (1x1, 16 neighbour versions each, same mask as
the palisade), ballista emplacement, armory, military granary, harbour tower (2x2) and headquarters (3x3).
Same method as build_public.py / build_defences.py. Run:  python build_military.py [names...]"""
from pathlib import Path
import math, random, sys, json
import numpy as np, trimesh as tm
import render_base as r
import render_overlay as ro
import build_public as bp
import build_defences as bd
from build_forum import roof, col
P = Path(__file__).resolve().parent
B = r.box; RK = r.rock; rod = bd.rod; DIRS = bd.DIRS
M = 'FFF4DE'; W = 'F2C59D'; D = '371D0F'; GOLD = 'C49A50'; RED = '8B4436'; BLUE = '487D86'; DARK = '454D59'
wood = '57280E'; light = '92765D'; plank = '7F3A13'; plank3 = 'AC541C'; iron = '4A4540'; straw = 'B99452'
soil = '91704D'; furrow = '68462D'; turf = '587638'; bronze = '82643D'; stone = r.stone; FIRE = 'F17334'


def mesh(v, f, c): return r.add(tm.Trimesh(vertices=v, faces=f, process=False), c)


def trap_prism(x0, y0, x1, y1, wb, wt, h, c, z=0.0):
    """Bank with a trapezoid cross-section from (x0,y0) to (x1,y1): base width wb, top width wt, height h."""
    L = math.hypot(x1 - x0, y1 - y0); ux, uy = (x1 - x0) / L, (y1 - y0) / L; nx, ny = -uy, ux
    v = []
    for (px, py) in [(x0, y0), (x1, y1)]:
        for s, ww, zz in [(-1, wb, z), (-1, wt, z + h), (1, wt, z + h), (1, wb, z)]:
            v.append([px + nx * s * ww / 2, py + ny * s * ww / 2, zz])
    f = [[0, 1, 5], [0, 5, 4], [1, 2, 6], [1, 6, 5], [2, 3, 7], [2, 7, 6], [0, 4, 7], [0, 7, 3], [0, 3, 2], [0, 2, 1], [4, 5, 6], [4, 6, 7]]
    return mesh(v, f, c)


def frustum(x, y, wb, wt, h, c, z=0.0):
    v = [[x + a * wb / 2, y + b * wb / 2, z] for a, b in [(-1, -1), (1, -1), (1, 1), (-1, 1)]] + \
        [[x + a * wt / 2, y + b * wt / 2, z + h] for a, b in [(-1, -1), (1, -1), (1, 1), (-1, 1)]]
    f = [[0, 2, 1], [0, 3, 2], [4, 5, 6], [4, 6, 7], [0, 1, 5], [0, 5, 4], [1, 2, 6], [1, 6, 5], [2, 3, 7], [2, 7, 6], [3, 0, 4], [3, 4, 7]]
    return mesh(v, f, c)


def stake(x, y, lean_x, lean_y, h, rng):
    top = (x + lean_x * h, y + lean_y * h, h * .9); rod((x, y, -.01), top, .011, rng.choice([wood, plank]))
    m = tm.creation.cone(radius=.011, height=.03, sections=6)
    m.apply_transform(tm.geometry.align_vectors([0, 0, 1], np.array(top) - (x, y, -.01))); m.apply_translation(top); r.add(m, light)


def arms_of(mask): return [b for b in (1, 2, 4, 8) if mask & b] or [1, 4]


# ---------------------------------------------------------------- ditch (fossa) 1x1 modular
def ditch(mask, rng):
    """At ground level a model can't cut into the terrain, so the ditch reads as a dark, stake-filled trench floor
    between two raised spoil banks."""
    r.meshes.clear(); arms = arms_of(mask); fw, lo, lw = .3, .2, .13
    B(0, 0, .004, fw, fw, .008, furrow)
    for b in arms:
        dx, dy = DIRS[b]
        a0 = 0 if mask in (5, 10, 0) else fw / 2
        cx, cy = dx * (.25 + a0 / 2) if a0 else dx * .25, dy * (.25 + a0 / 2) if a0 else dy * .25
        ln = .5 - a0 if a0 else .5
        B(dx * (a0 + ln / 2), dy * (a0 + ln / 2), .004, ln if dx else fw, ln if dy else fw, .008, furrow)
        for s in [-1, 1]:
            ox, oy = -dy * s * lo, dx * s * lo
            trap_prism(ox + dx * lo * 0, oy + dy * 0, ox + dx * .5, oy + dy * .5, lw, .04, .075, soil) if a0 == 0 else \
                trap_prism(ox + dx * lo, oy + dy * lo, ox + dx * .5, oy + dy * .5, lw, .04, .075, soil)
        n = 4
        for k in range(n):
            t = (a0 if a0 else 0) + (k + .5) * ((.5 - (a0 if a0 else 0)) / n)
            px, py = dx * t, dy * t
            for s in [-1, 1]:
                stake(px - dy * s * .06 + rng.uniform(-.01, .01), py + dx * s * .06 + rng.uniform(-.01, .01), -dy * s * .5, dx * s * .5, .12, rng)
    if mask in (5, 10, 0):   # straight runs: the other half too
        for b in arms:
            pass
    else:
        for b in (1, 2, 4, 8):
            if mask & b: continue
            dx, dy = DIRS[b]
            # close the junction on this side with a bank across it
            a = (dx * lo - dy * (lo + lw / 2), dy * lo - dx * (lo + lw / 2)); c = (dx * lo + dy * (lo + lw / 2), dy * lo + dx * (lo + lw / 2))
            trap_prism(a[0], a[1], c[0], c[1], lw, .04, .075, soil)
    for _ in range(6): RK(rng.uniform(-.12, .12), rng.uniform(-.12, .12), .01, .02, .008, rng.choice(stone))


# ---------------------------------------------------------------- rampart (agger) 1x1 modular
def rampart(mask, rng):
    r.meshes.clear(); arms = arms_of(mask); wb, wt, h = .74, .3, .3
    frustum(0, 0, wb, wt, h, soil); B(0, 0, h + .01, wt - .01, wt - .01, .02, turf)
    for b in arms:
        dx, dy = DIRS[b]
        trap_prism(0, 0, dx * .5, dy * .5, wb, wt, h, soil)
        B(dx * .25, dy * .25, h + .01, .5 if dx else wt - .01, .5 if dy else wt - .01, .02, turf)
        # turf blocks on the faces and a wattle breastwork along the outer (+/-) edge of the walk
        for k in range(3):
            t = .1 + k * .14
            for s in [-1, 1]:
                RK(dx * t - dy * s * .27, dy * t + dx * s * .27, .1, .05, .03, rng.choice(['43600D', '60712C', turf]))
        for k in range(4):
            t = .06 + k * .13
            px, py = dx * t + dy * .12, dy * t - dx * .12 if dx else dy * t
            px, py = dx * t + (dy * .12 if dy else 0) + (0 if dy else 0), dy * t
            ox, oy = (0, .12) if dx else (.12, 0)
            rod((dx * t + ox, dy * t + oy, h), (dx * t + ox, dy * t + oy, h + .16), .012, wood)
        ox, oy = (0, .12) if dx else (.12, 0)
        for zz in [h + .07, h + .14]: rod((ox, oy, zz), (dx * .5 + ox, dy * .5 + oy, zz), .01, light)
    for _ in range(5): RK(rng.uniform(-.1, .1), rng.uniform(-.1, .1), h + .025, .02, .01, rng.choice(LEAF))


LEAF = ['43600D', '60712C', '99AA0C']


# ---------------------------------------------------------------- shared military pieces
def banner(x, y, z, h=.55, rng=None):
    """Vexillum: pole with a crossbar and a red cloth with gold fringe."""
    rod((x, y, z), (x, y, z + h), .012, wood); rod((x - .07, y, z + h - .04), (x + .07, y, z + h - .04), .008, wood)
    B(x, y, z + h - .13, .13, .008, .17, RED); B(x, y, z + h - .225, .13, .01, .02, GOLD); RK(x, y, z + h + .015, .02, .025, GOLD)


def shield(x, y, z, face, c=RED):
    """Oval-ish shield standing on edge facing +y/-y/+x/-x."""
    m = tm.creation.cylinder(radius=.06, height=.012, sections=12); m.apply_scale((1, .72, 1) if face in 'xX' else (.72, 1, 1))
    rot = tm.transformations.rotation_matrix(math.pi / 2, [1, 0, 0] if face in 'yY' else [0, 1, 0]); m.apply_transform(rot)
    m.apply_translation((x, y, z)); r.add(m, c)
    off = (0, .009, 0) if face in 'yY' else (.009, 0, 0)
    RK(x + off[0], y + off[1], z, .016, .016, GOLD)


def spear(x0, y0, x1, y1, z1):
    rod((x0, y0, .02), (x1, y1, z1), .006, light)
    m = tm.creation.cone(radius=.01, height=.05, sections=6); d = np.array([x1 - x0, y1 - y0, z1 - .02]); d /= np.linalg.norm(d)
    m.apply_transform(tm.geometry.align_vectors([0, 0, 1], d)); m.apply_translation((x1, y1, z1)); r.add(m, iron)


def crenel_wall(x0, y0, x1, y1, z, h, thick, c=None):
    """Parapet with merlons."""
    c = c or 'DEAE82'; L = math.hypot(x1 - x0, y1 - y0); ux, uy = (x1 - x0) / L, (y1 - y0) / L
    cx, cy = (x0 + x1) / 2, (y0 + y1) / 2
    B(cx, cy, z + h * .3, L if abs(ux) > .5 else thick, L if abs(uy) > .5 else thick, h * .6, c)
    n = max(2, round(L / .13))
    for k in range(n):
        if k % 2: continue
        t = (k + .5) * L / n
        B(x0 + ux * t, y0 + uy * t, z + h * .8, (L / n) if abs(ux) > .5 else thick, (L / n) if abs(uy) > .5 else thick, h * .4, c)


def stone_building(x, y, w, d, h, rng, axis='x', plaster=W, door_face='+y', door_w=.24):
    B(x, y, .05, w + .04, d + .04, .06, 'D3A57E'); B(x, y, h / 2 + .02, w, d, h - .04, plaster)
    for s in [-1, 1]:
        for k in range(2):
            pass
    for a in [-1, 1]:
        for b in [-1, 1]: B(x + a * (w / 2 - .02), y + b * (d / 2 - .02), h / 2, .07, .07, h, 'DEAE82')
    B(x, y, h + .015, w + .04, d + .04, .03, 'ECBC90')
    roof(x, y, w + .08, d + .08, h + .03, .22, axis, False)
    f = y + d / 2 if door_face == '+y' else x + w / 2
    if door_face == '+y':
        B(x, f + .004, .23, door_w, .02, .4, D); B(x, f + .016, .22, door_w - .03, .012, .38, plank)
        for zz in [.1, .3]: B(x, f + .025, zz, door_w - .04, .008, .02, iron)
        B(x, f + .02, .45, door_w + .1, .04, .05, 'ECBC90')
    return f


# ---------------------------------------------------------------- ballista emplacement 2x2
def ballista_machine(x, y, z, rng):
    """Torsion bolt-thrower on a trestle, pointing +y."""
    rod((x, y - .05, z), (x, y, z + .3), .018, wood)
    for s in [-1, 1]: rod((x + s * .16, y - .2, z), (x, y - .02, z + .29), .014, wood); rod((x, y + .14, z), (x, y - .01, z + .29), .014, wood)
    zz = z + .34
    B(x, y - .05, zz, .06, .62, .035, plank3)                         # stock / slider
    B(x, y + .2, zz + .05, .2, .05, .13, plank)                       # torsion frame
    for s in [-1, 1]:
        bp.ring(x + s * .065, y + .2, zz + .05, .0, .03, .16, straw, 8)   # spring bundles
        B(x + s * .065, y + .2, zz + .14, .05, .06, .02, bronze); B(x + s * .065, y + .2, zz - .04, .05, .06, .02, bronze)
        rod((x + s * .07, y + .2, zz + .05), (x + s * .2, y + .08, zz + .05), .012, wood)   # arms
        rod((x + s * .2, y + .08, zz + .05), (x, y - .3, zz + .03), .003, straw)              # string
    rod((x, y - .25, zz + .03), (x, y + .3, zz + .03), .008, light); m = tm.creation.cone(radius=.012, height=.04, sections=6)
    m.apply_transform(tm.transformations.rotation_matrix(-math.pi / 2, [1, 0, 0])); m.apply_translation((x, y + .3, zz + .03)); r.add(m, iron)
    bp.wheel(x - .045, y - .33, zz + .0, 'x') if False else rod((x - .06, y - .33, zz), (x + .06, y - .33, zz), .02, wood)


def ballista(rng):
    r.meshes.clear()
    # Stone-faced platform with ramp at the back, timber deck, crenellated front parapet.
    h = .32
    B(0, .1, h / 2, 1.6, 1.4, h, 'DEAE82'); B(0, .1, h + .01, 1.64, 1.44, .02, 'ECBC90')
    for k in range(9):
        B(-.8 + k * .2, .8 + .005, h * .5, .015, .012, h, 'D3A57E')
    for k in range(5): B(0, -.62 - k * .07, h * (5 - k) / 5 / 2, .44, .07, h * (5 - k) / 5, 'D3A57E')
    for k in range(7): B(0, -.25 + k * .19 - .3, h + .022, 1.5, .17, .006, light if k % 2 else plank)
    crenel_wall(-.8, .79, .8, .79, h + .02, .26, .08)
    for s in [-1, 1]: crenel_wall(s * .79, -.55, s * .79, .79, h + .02, .26, .08)
    for (bx, by) in [(-.34, .22), (.36, .28)]:
        k0 = len(r.meshes); ballista_machine(0, 0, 0, rng)
        for m in r.meshes[k0:]: m.apply_scale(1.45); m.apply_translation((bx, by, h + .025))
    # Bolt racks, ammunition crates, a stone-shot pile and a standard.
    B(.0, -.2, h + .1, .5, .06, .16, wood)
    for k in range(10): rod((-.22 + k * .05, -.2, h + .03), (-.22 + k * .05, -.2, h + .25), .005, light)
    bp.crate(-.6, -.3, h + .025, .14, .14, .1); bp.crate(-.6, -.12, h + .025, .14, .14, .1); bp.crate(.6, -.3, h + .025, .14, .14, .1)
    for k in range(6): RK(.55 + (k % 3) * .06, -.08 + (k // 3) * .06, h + .05, .03, .03, 'DEAE82')
    banner(-.65, .55, h + .025, .5)
    for k in range(3): RK(.75 - k * .2, -.9, .03, .05, .04, rng.choice(LEAF))


# ---------------------------------------------------------------- armory 2x2
def armory(rng):
    r.meshes.clear()
    x, y, w, d, h = -.15, -.35, 1.4, .9, .78
    f = stone_building(x, y, w, d, h, rng)
    for k in [-1, 1]:
        bp.shutter_window(x + k * .45, f, .5, '+y', .1, .12); bp.shutter_window(x + k * .3, y - d / 2, .55, '-y', .1, .12)
    bp.shutter_window(x + w / 2, y, .55, '+x', .1, .12)
    banner(x - .2, f + .06, .02, .7); banner(x + .2, f + .06, .02, .7)
    # Covered weapon racks: spears and shields along the yard, a whetstone and an anvil.
    B(.45, .45, .18, .7, .05, .03, light)
    for s in [-1, 1]: B(.45 + s * .33, .45, .1, .04, .05, .18, wood)
    for k in range(8): spear(.17 + k * .08, .43, .17 + k * .08, .47, .46)
    for k in range(4): shield(.2 + k * .17, .5, .14, 'y', [RED, RED, '964616', RED][k])
    for k in range(3): shield(-.75 + k * .17, .52, .1, 'y', RED)
    B(-.6, .52, .04, .6, .08, .04, light)
    B(-.25, .8, .1, .14, .08, .1, iron); B(-.25, .8, .16, .2, .1, .03, iron)
    bp.barrel(-.75, .82, .02); bp.crate(.15, .85, .02, .15, .15, .12); bp.crate(.8, .85, .02, .15, .15, .12); bp.crate(.8, .85, .14, .12, .12, .1)
    # helmets on the crate
    for k in range(2): RK(.76 + k * .06, .85, .265, .03, .025, bronze)


# ---------------------------------------------------------------- military granary 2x2
def mil_granary(rng):
    r.meshes.clear()
    # Compact stone horreum on a raised vented floor, buttressed, inside a timber stockade.
    x, y, w, d = -.05, -.22, 1.2, .8; z0, floor, top = .03, .24, .9
    B(x, y, (z0 + floor) / 2 + .01, w + .06, d + .06, floor - z0, 'D3A57E')
    for k in range(6): B(x - w / 2 + (k + .5) * w / 6, y + d / 2 + .034, z0 + .12, .07, .012, .06, D)
    B(x, y, floor + (top - floor) / 2, w, d, top - floor, 'DEAE82')
    for k in range(5):
        xx = x - w / 2 + .08 + k * (w - .16) / 4
        for s in [-1, 1]:
            if s == 1 and abs(xx - x) < .2: continue
            B(xx, y + s * (d / 2 + .035), (z0 + top - .05) / 2, .08, .07, top - .05 - z0, 'ECBC90')
    for s in [-1, 1]: B(x + s * (w / 2 + .035), y, (z0 + top - .05) / 2, .07, .08, top - .05 - z0, 'ECBC90')
    B(x, y, top + .015, w + .05, d + .05, .03, 'ECBC90'); roof(x, y, w + .1, d + .1, top + .03, .22, 'x', False)
    f = y + d / 2
    B(x, f + .005, floor + .2, .24, .03, .4, D); B(x, f + .02, floor + .2, .2, .015, .38, plank)
    for zz in [floor + .08, floor + .3]: B(x, f + .03, zz, .18, .008, .02, iron)
    B(x, f + .14, floor - .015, .4, .26, .03, light)
    for k in range(3): B(x, f + .3 + k * .06, z0 + (floor - z0) * (3 - k) / 4 / 2, .3, .06, (floor - z0) * (3 - k) / 4, 'DEAE82')
    for k in range(4): bp.sack(x - .14 + (k % 2) * .28, f + .08 + (k // 2) * .1, floor, rng, .8)
    banner(x + .3, f + .2, z0, .75)
    # Stockade on the yard's three outer sides, with an open front, and a sentry box.
    for (a, b, c, e) in [(-.9, -.9, .9, -.9), (-.9, -.9, -.9, .5), (.9, -.9, .9, .5)]:
        bd.wall_run(a, b, c, e, rng, h=.42)
    B(.72, .72, .02, .22, .22, .04, 'DEAE82')
    for a in [-1, 1]:
        for b in [-1, 1]: rod((.72 + a * .09, .72 + b * .09, .04), (.72 + a * .09, .72 + b * .09, .48), .015, wood)
    for s in [-1, 1]: bd.boards(.72, .72 + s * .09, .04, .3, .18, 'x', s)
    bd.boards(.72 - .09, .72, .04, .3, .18, 'y', -1)
    bd.shingle_roof(.72, .72, .3, .3, .48, .12, rng)
    spear(.6, .82, .6, .84, .5)
    for (a, b) in [(-.7, .7), (-.6, .8), (-.75, .82)]: bp.amphora(a, b, .02, 1.1)
    bp.cart(.25, .42, "sacks", rng)


# ---------------------------------------------------------------- harbour tower 2x2
def harbour_tower(rng):
    r.meshes.clear()
    # Rock-and-block mole (no water plane: the coast/water tiles provide it), quay steps, stone tower.
    B(0, 0, .06, 1.96, 1.96, .12, 'D3A57E')   # the quay is the tower's foundation
    for k in range(40):
        a = rng.uniform(0, math.tau); rr = rng.uniform(.75, .9); RK(rr * math.cos(a) * 1.0, rr * math.sin(a) * 1.0, .1, rng.uniform(.05, .09), .06, rng.choice(stone))
    for s in [-1, 1]:
        for k in range(10): B(-.9 + k * .2, s * .975, .06, .19, .03, .11, 'DEAE82'); B(s * .975, -.9 + k * .2, .06, .03, .19, .11, 'DEAE82')
    for k in range(4): B(.6, .93 - k * .06 + .02, .03 + k * .025, .3, .06, .06 + k * .05, 'ECBC90')
    # Tower: battered base, three storeys of ashlar with string courses, windows, machicolated top, beacon.
    tw, th = .86, 1.55; tx, ty = -.12, -.12
    frustum(tx, ty, tw + .22, tw + .02, .3, 'DEAE82', .12)
    B(tx, ty, .42 + (th - .42) / 2, tw, tw, th - .42, 'ECBC90')
    for zz in [.75, 1.1]: B(tx, ty, zz, tw + .03, tw + .03, .03, 'DEAE82')
    for zz in [.6, .95, 1.3]:
        for s in [-1, 1]:
            B(tx + .2 * s, ty + tw / 2 + .004, zz, .05, .02, .12, D); B(tx + tw / 2 + .004, ty + .2 * s, zz, .02, .05, .12, D)
            B(tx + .2 * s, ty - tw / 2 - .004, zz, .05, .02, .12, D); B(tx - tw / 2 - .004, ty + .2 * s, zz, .02, .05, .12, D)
    B(tx, ty + tw / 2 + .006, .62, .2, .02, .34, D); B(tx, ty + tw / 2 + .018, .6, .17, .012, .3, plank)
    B(tx, ty + tw / 2 + .06, .43, .26, .14, .02, light)
    for k in range(3): B(tx + .25, ty + tw / 2 + .06 + k * .0, .14 + k * .1, .02, .02, .02, light)
    rod((tx + .1, ty + tw / 2 + .12, .12), (tx + .1, ty + tw / 2 + .12, .44), .012, wood); rod((tx - .1, ty + tw / 2 + .12, .12), (tx - .1, ty + tw / 2 + .12, .44), .012, wood)
    zt = th
    B(tx, ty, zt + .03, tw + .12, tw + .12, .06, 'DEAE82')
    for k in range(6):
        t = -tw / 2 + (k + .5) * tw / 6
        for s in [-1, 1]: B(tx + t, ty + s * (tw / 2 + .03), zt - .03, .05, .06, .06, 'D3A57E'); B(tx + s * (tw / 2 + .03), ty + t, zt - .03, .06, .05, .06, 'D3A57E')
    hw = (tw + .12) / 2
    for s in [-1, 1]:
        crenel_wall(tx - hw, ty + s * (hw - .03), tx + hw, ty + s * (hw - .03), zt + .06, .2, .06, 'ECBC90')
        crenel_wall(tx + s * (hw - .03), ty - hw, tx + s * (hw - .03), ty + hw, zt + .06, .2, .06, 'ECBC90')
    rod((tx, ty, zt + .06), (tx, ty, zt + .3), .03, iron); bp.revolve(tx, ty, zt + .3, [[0, 0], [.04, 0], [.09, .07], [0, .07]], bronze, 10)
    for _ in range(6): RK(tx + rng.uniform(-.04, .04), ty + rng.uniform(-.04, .04), zt + .4, .03, .05, rng.choice([FIRE, 'E26632', 'D35628']))
    banner(tx + .3, ty + .3, zt + .06, .45)
    # Mooring posts, coiled rope, amphorae and a small boat drawn up on the quay.
    for k in range(3): rod((.4 + k * .2, .9, .12), (.4 + k * .2, .9, .26), .025, wood)
    bp.ring(.75, .55, .14, .03, .07, .03, straw, 10)
    for k in range(3): bp.amphora(-.75 + k * .1, .75, .12, .9)
    hull = tm.creation.cylinder(radius=.12, height=.6, sections=10); hull.apply_scale((1, 1, 1)); hull.apply_transform(tm.transformations.rotation_matrix(math.pi / 2, [1, 0, 0]))
    hull.apply_scale((1, 1, .55)); hull.apply_translation((.62, -.25, .2)); r.add(hull, plank)
    B(.62, -.25, .245, .18, .52, .02, light)
    rod((.62, -.25, .25), (.62, -.25, .55), .01, wood)


# ---------------------------------------------------------------- principia 3x3
def principia(rng):
    r.meshes.clear(); bp.slabs(-.86, .86, -.62, .96, .02, .23, .22)   # paved inner court only; outside is natural ground
    z = .02; H = .66
    def range_block(x, y, w, d, axis, h=H):
        B(x, y, z + .03, w + .03, d + .03, .06, 'D3A57E'); B(x, y, z + h / 2, w, d, h, W)
        B(x, y, z + h + .015, w + .03, d + .03, .03, 'ECBC90'); roof(x, y, w + .07, d + .07, z + h + .03, .17, axis, False)
    # Side ranges (offices / armouries) facing a colonnaded court; front range with the gateway.
    for s in [-1, 1]:
        range_block(s * 1.12, .05, .5, 2.1, 'y')
        for k in range(5):
            yy = -.8 + k * .4; bp.shutter_window(s * (1.12 - .25), yy, z + .36, ('-' if s > 0 else '+') + 'x', .09, .12)
            B(s * (1.12 - .25 - .006), yy, z + .14, .012, .12, .22, D) if k % 2 == 0 else None
        for yy in np.linspace(-.85, .9, 7): col(s * .74, yy, z, H - .02, .7)
        B(s * .8, .02, z + H, .2, 1.95, .04, 'ECBC90'); roof(s * .8, .02, .2, 1.95, z + H + .03, .07, 'y', False)
    for s in [-1, 1]: range_block(s * .62, 1.22, .78, .5, 'x')
    # Gateway: two piers and an arch-topped passage with doors folded open, inscription panel above.
    for s in [-1, 1]: B(s * .2, 1.22, z + .45, .14, .56, .9, 'ECBC90')
    B(0, 1.22, z + .86, .54, .56, .14, 'ECBC90'); B(0, 1.5 + .005, z + .8, .4, .02, .1, M)
    for k in range(2): B(0, 1.512, z + .78 + k * .035, .3, .008, .01, D)
    roof(0, 1.22, .6, .62, z + .93, .16, 'y', True)
    for s in [-1, 1]: B(s * .1, 1.04, z + .3, .03, .17, .56, plank)
    # Cross hall (basilica) across the back, taller, with clerestory, and the shrine of the standards.
    hx, hy, hw, hd, hh = 0, -1.05, 2.9, .82, .98
    B(hx, hy, z + .03, hw + .03, hd + .03, .06, 'D3A57E'); B(hx, hy, z + hh / 2, hw, hd, hh, W)
    for xx in np.linspace(-1.3, 1.3, 9):
        B(xx, hy + hd / 2 + .012, z + hh / 2, .06, .025, hh, M)
        if abs(xx) > .2: B(xx + .16, hy + hd / 2 + .004, z + hh - .18, .1, .02, .12, D)
    B(hx, hy, z + hh + .015, hw + .04, hd + .04, .03, 'ECBC90'); roof(hx, hy, hw + .06, hd + .06, z + hh + .03, .2, 'x', False)
    sy = hy + hd / 2
    B(0, sy + .16, z + .04, .62, .3, .08, M)
    for xx in [-.22, .22]: col(xx, sy + .26, z + .08, .58, .75)
    B(0, sy + .17, z + .68, .58, .32, .05, M); roof(0, sy + .17, .62, .36, z + .72, .12, 'y', True)
    B(0, sy + .005, z + .32, .24, .02, .48, D)
    for k, xx in enumerate([-.1, 0, .1]): banner(xx, sy + .06, z + .08, .5 if k != 1 else .58)
    RK(0, sy + .08, z + .68, .04, .03, GOLD)
    # Court: standards, a tribunal platform, a well and paved cross paths.
    B(0, .1, z + .006, .3, 1.7, .006, 'ECBC90'); B(0, .1, z + .006, 1.3, .3, .006, 'ECBC90')
    B(-.35, .55, z + .06, .34, .26, .12, 'DEAE82'); B(-.35, .55, z + .125, .38, .3, .02, M)
    for k in range(2): B(-.35, .73 + k * .05, z + .03 + k * .03 / 2, .2, .05, .06 - k * .02, 'DEAE82')
    bp.ring(.35, .55, z + .06, .06, .1, .12, 'ECBC90', 14); bp.C if False else None
    banner(.35, -.3, z, .6); banner(-.35, -.3, z, .6)
    for s in [-1, 1]: bp.shrub(s * .5, 0.0, z, rng, .08)
    for m in r.meshes: m.apply_scale([.965, .965, 1])   # keep roof overhangs inside the 3x3 plot (plate stays full size)


ONE = {'ditch': ditch, 'rampart': rampart}
BIG = {'ballista': (ballista, 2, 'Ballista'), 'armory': (armory, 2, 'Armory'), 'mil_granary': (mil_granary, 2, 'MilitaryGranary'),
       'harbour_tower': (harbour_tower, 2, 'HarbourTower'), 'principia': (principia, 3, 'Principia')}


def render(name, n, out_dir, overlay):
    V = np.concatenate([m.vertices for m in r.meshes]); assert np.abs(V[:, :2]).max() <= n / 2 + 1e-3, (name, V.min(0), V.max(0))
    zscale = math.sqrt(8192 - 2 * 41.5 ** 2); off = []
    for i in range(4):
        a = i * math.pi / 2; xx = V[:, 0] * math.cos(a) - V[:, 1] * math.sin(a); yy = V[:, 0] * math.sin(a) + V[:, 1] * math.cos(a)
        off.append(np.max(41.5 * n - 41.5 * (xx + yy) + zscale * V[:, 2]))
    height = math.ceil(max(off)) + 3; out_dir.mkdir(parents=True, exist_ok=True)
    ro.render(out_dir, r.meshes, height, n, name + '.glb')
    (out_dir / (name + '.json')).write_text(json.dumps(dict(footprint=[n, n], triangles=sum(len(m.faces) for m in r.meshes),
                                                             bounds=[V.min(0).tolist(), V.max(0).tolist()], canvas=[128 * n, height]), indent=2))
    print(name, 'triangles', sum(len(m.faces) for m in r.meshes), 'canvas', height, flush=True)


def build(kind):
    ro.MATDIR = r.MATDIR = P / 'materials'
    if kind in ONE:
        for mask in range(16):
            ONE[kind](mask, random.Random(500 + mask)); render(f'{kind}_{mask:02d}', 1, P / 'military' / kind / f'mask_{mask:02d}', True)
    else:
        fn, n, _ = BIG[kind]
        if kind in ('principia', 'armory'): ro.MATDIR = r.MATDIR = P / 'materials_civic'
        fn(random.Random(hash(kind) % 1000 if False else len(kind) * 31)); render(kind, n, P / 'military' / kind, kind in ('ballista', 'harbour_tower'))


if __name__ == '__main__':
    for k in (sys.argv[1:] or list(ONE) + list(BIG)): build(k)
