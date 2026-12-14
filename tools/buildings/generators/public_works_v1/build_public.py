"""Marble & Iron public works, batch 1: well (1x1), granary (2x2), warehouse (2x2), temple (2x2).
Same method as the forum, farm and industrial sets: trimesh primitives coloured with the shared palette,
materials assigned by colour and UV-projected by render_base.render, which writes the textured GLB and the
four 128x83-tile views. Units are tile widths, z up, footprint centred on the origin; the front faces +y.
Run:  python build_public.py [well granary warehouse temple]"""
from pathlib import Path
import math, random, sys, json
import numpy as np, trimesh as tm
from PIL import Image
import render_base as r
import luxury as lux
from build_forum import roof, slabs, col
P = Path(__file__).resolve().parent
B = r.box; C = r.cyl; RK = r.rock
M = 'FFF4DE'; W = 'F2C59D'; D = '371D0F'; GOLD = 'C49A50'; RED = '8B4436'; BLUE = '487D86'; DARK = '454D59'
wood = '57280E'; light = '92765D'; plank = '7F3A13'; iron = '4A4540'; straw = 'B99452'; soil = '91704D'
clay = 'B7411F'; bronze = '82643D'; stone = r.stone; LEAF = ['43600D', '60712C', '99AA0C']; FLOWER = ['B94F69', 'D56D72', 'EF92A4']


def rod(a, b, rad, c): lux.segment(a, b, rad, c)


def revolve(x, y, z, profile, c, sections=10):
    m = tm.creation.revolve(np.array(profile, float), sections=sections); m.apply_translation((x, y, z)); return r.add(m, c)


def ring(x, y, z, rin, rout, h, c, sections=16):
    if rin <= 0:
        m = tm.creation.cylinder(radius=rout, height=h, sections=sections); m.apply_translation((x, y, z)); return r.add(m, c)
    m = tm.creation.annulus(r_min=rin, r_max=rout, height=h, sections=sections); m.apply_translation((x, y, z)); return r.add(m, c)


def paving(n, z=.02, dx=.2, dy=.19):
    """Exact-diamond ground plate with jointed limestone slabs, as the forum and town sets use."""
    B(0, 0, .002, n, n, .004, 'C89E7B'); slabs(-n / 2, n / 2, -n / 2, n / 2, z, dx, dy)


def yard(n, rng):
    """Packed-earth working yard with a stone kerb, for the storage buildings."""
    B(0, 0, .002, n, n, .004, 'C89E7B')
    B(0, 0, .010, n - .05, n - .05, .012, soil)
    for s in [-1, 1]:
        B(0, s * (n / 2 - .0125), .012, n, .025, .02, 'DEAE82'); B(s * (n / 2 - .0125), 0, .012, .025, n, .02, 'DEAE82')
    for _ in range(int(14 * n)):
        x, y = rng.uniform(-n / 2 + .08, n / 2 - .08), rng.uniform(-n / 2 + .08, n / 2 - .08)
        RK(x, y, .016, rng.uniform(.012, .022), .008, rng.choice(stone))


def amphora(x, y, z, s=1.0, c=clay):
    prof = [[0, 0], [.012, 0], [.032, .03], [.042, .075], [.036, .115], [.016, .135], [.014, .16], [.022, .168], [0, .168]]
    revolve(x, y, z, [[a * s, b * s] for a, b in prof], c, 10)
    for sd in [-1, 1]: rod((x + sd * .012 * s, y, z + .155 * s), (x + sd * .03 * s, y, z + .125 * s), .005 * s, c)


def sack(x, y, z, rng, s=1.0):
    RK(x, y, z + .045 * s, .062 * s, .05 * s, straw); RK(x, y, z + .095 * s, .028 * s, .025 * s, straw)
    RK(x + rng.uniform(-.01, .01), y, z + .106 * s, .012 * s, .016 * s, light)


def crate(x, y, z, a=.16, b=.16, h=.13):
    B(x, y, z + h / 2, a, b, h, light)
    for zz in [z + .012, z + h - .012]: B(x, y, zz, a + .008, b + .008, .02, wood)
    for sx in [-1, 1]:
        for sy in [-1, 1]: B(x + sx * (a / 2 - .006), y + sy * (b / 2 - .006), z + h / 2, .018, .018, h + .004, wood)


def barrel(x, y, z, h=.17, rad=.055):
    prof = [[0, 0], [rad * .82, 0], [rad, h * .5], [rad * .82, h], [0, h]]
    revolve(x, y, z, prof, plank, 12)
    for t in [.12, .88]: ring(x, y, z + h * t, rad * .84, rad * .9 + .004, .012, iron, 12)
    C(x, y, z + h + .001, rad * .7, .004, light)


def wheel(x, y, z, axis='x'):
    m = tm.creation.annulus(r_min=.085, r_max=.105, height=.022, sections=16)
    m.apply_transform(tm.transformations.rotation_matrix(math.pi / 2, [0, 1, 0] if axis == 'x' else [1, 0, 0])); m.apply_translation((x, y, z)); r.add(m, wood)
    for k in range(6):
        a = k * math.tau / 6
        if axis == 'x': rod((x, y, z), (x, y + .088 * math.cos(a), z + .088 * math.sin(a)), .008, light)
        else: rod((x, y, z), (x + .088 * math.cos(a), y, z + .088 * math.sin(a)), .008, light)


def cart(x, y, load, rng):
    """Two-wheeled cart, shaft towards +y; load = sacks | crates."""
    z = .018
    B(x, y, z + .17, .34, .40, .05, wood)
    for s in [-1, 1]:
        wheel(x + s * .2, y - .03, z + .105); B(x + s * .16, y, z + .23, .025, .40, .08, light)
        rod((x + s * .11, y + .19, z + .18), (x + s * .07, y + .42, z + .07), .016, wood)
    rod((x - .2, y - .03, z + .105), (x + .2, y - .03, z + .105), .016, iron)
    if load == 'sacks':
        for i, (a, b) in enumerate([(-.07, -.1), (.07, -.1), (-.07, .08), (.07, .08), (0, -.01)]):
            sack(x + a, y + b, z + .195 + (.07 if i == 4 else 0), rng, .85)
    else:
        crate(x - .06, y - .06, z + .195, .14, .16, .11); crate(x + .07, y + .08, z + .195, .13, .14, .10)


def shrub(x, y, z, rng, rad=.09):
    revolve(x, y, z, [[0, 0], [.045 * rad / .1, 0], [.07 * rad / .1, .05 * rad / .1], [.075 * rad / .1, .11 * rad / .1], [0, .11 * rad / .1]], clay, 10)
    z += .11 * rad / .1; RK(x, y, z + rad * .5, rad * .72, rad * .65, '43600D')
    for k in range(14):
        t = rng.uniform(0, math.tau); rr = rng.uniform(0, rad * .62)
        RK(x + rr * math.cos(t), y + rr * math.sin(t), z + rng.uniform(.03, .1) * rad / .1, rad * .3, rad * .3, rng.choice(LEAF))
        if k % 5 == 0: RK(x + rr * math.cos(t), y + rr * math.sin(t), z + rad * .95, rad * .18, rad * .14, rng.choice(FLOWER))


def cypress(x, y, z, rng, h=.72):
    C(x, y, z + .05, .018, .1, wood)
    for k in range(9):
        t = k / 8; rad = .075 * (1 - t * .75)
        RK(x + rng.uniform(-.008, .008), y + rng.uniform(-.008, .008), z + .1 + t * (h - .15), rad, .09, rng.choice(LEAF[:2]))


def shutter_window(x, y, z, face, w=.11, h=.15):
    """Small recessed window with plank shutters on a wall whose outward normal is face ('+y','-y','+x','-x')."""
    ax, sg = face[1], (1 if face[0] == '+' else -1)
    def bx(t, off, zz, a, dep, hh, c):
        if ax == 'y': B(x + t, y + sg * off, zz, a, dep, hh, c)
        else: B(x + sg * off, y + t, zz, dep, a, hh, c)
    bx(0, .004, z, w, .02, h, D)
    bx(0, .012, z - h / 2 - .012, w + .05, .035, .022, 'ECBC90')
    bx(0, .010, z + h / 2 + .012, w + .04, .03, .024, 'ECBC90')
    for s in [-1, 1]: bx(s * (w / 2 + .026), .012, z, .045, .014, h, light)


# ---------------------------------------------------------------- well 1x1
def well(rng):
    r.meshes.clear()   # natural ground; the round stone step is the well's foundation
    # Round raised step and stone well-head with a moulded coping.
    ring(0, 0, .035, .0, .30, .03, 'DEAE82', 20)
    ring(0, 0, .155, .135, .20, .21, 'ECBC90', 18)
    for k in range(18):
        a = (k + .5) * math.tau / 18
        B(.202 * math.cos(a), .202 * math.sin(a), .155, .012, .012, .2, 'D3A57E')
    ring(0, 0, .272, .125, .215, .035, M, 18)
    C(0, 0, .14, .136, .02, D); C(0, 0, .151, .128, .004, BLUE)
    # Timber frame with windlass, rope and bucket under a small tiled roof.
    for s in [-1, 1]:
        B(s * .235, 0, .05, .08, .08, .03, 'DEAE82'); B(s * .235, 0, .36, .045, .045, .62, wood)
        rod((s * .235, -.11, .06), (s * .235, 0, .36), .012, light); rod((s * .235, .11, .06), (s * .235, 0, .36), .012, light)
    rod((-.26, 0, .52), (.26, 0, .52), .026, light)
    for k in range(6): ring(-.1 + k * .04, 0, .52, .0, .033, .014, straw, 10).apply_transform(tm.transformations.rotation_matrix(math.pi / 2, [0, 1, 0], [-.1 + k * .04, 0, .52]))
    rod((.26, 0, .52), (.3, 0, .52), .01, iron); rod((.3, 0, .52), (.3, .07, .45), .009, iron); rod((.3, .07, .45), (.33, .07, .45), .011, wood)
    rod((0, .03, .5), (0, .03, .33), .005, straw)
    revolve(0, .03, .26, [[0, 0], [.03, 0], [.038, .065], [0, .065]], plank, 10); ring(0, .03, .312, .03, .042, .008, iron, 10)
    rod((-.03, .03, .325), (0, .03, .345), .004, iron); rod((.03, .03, .325), (0, .03, .345), .004, iron)
    B(0, 0, .675, .56, .07, .04, light)
    roof(0, 0, .62, .44, .69, .15, 'x', False)
    # Stone trough, bucket and jars on the paving; potted shrub in the corner.
    B(.0, .38, .07, .42, .14, .1, 'DEAE82'); B(0, .38, .115, .38, .1, .01, BLUE)
    for s in [-1, 1]: B(s * .2, .38, .07, .025, .14, .12, 'ECBC90')
    amphora(-.33, -.28, .02, .9); amphora(-.25, -.36, .02, .8); amphora(.36, -.12, .02, .85, 'C74C25')
    revolve(.33, .05, .02, [[0, 0], [.03, 0], [.038, .06], [0, .06]], plank, 10)
    shrub(.35, -.35, .02, rng, .08)
    return 1


# ---------------------------------------------------------------- granary 2x2
def granary(rng):
    r.meshes.clear()
    x, y, w, d = -.1, -.28, 1.5, .98; z0 = .03; floor = .26; top = floor + .74
    # Ventilated raised floor: a solid stone base with a row of dark vents between piers.
    B(x, y, z0 + .02, w + .1, d + .1, .04, 'D3A57E')
    B(x, y, (z0 + floor) / 2 + .02, w, d, floor - z0 - .02, 'DEAE82')
    for k in range(7):
        xx = x - w / 2 + (k + .5) * w / 7; B(xx, y + d / 2 + .004, z0 + .13, .09, .02, .07, D)
    for k in range(4):
        yy = y - d / 2 + (k + .5) * d / 4
        for s in [-1, 1]: B(x + s * (w / 2 + .004), yy, z0 + .13, .02, .09, .07, D)
    B(x, y, floor + .012, w + .05, d + .05, .025, 'ECBC90')
    # Thick plastered walls with stone buttresses and high slit vents.
    B(x, y, floor + (top - floor) / 2, w, d, top - floor, W)
    for k in range(6):
        xx = x - w / 2 + .12 + k * (w - .24) / 5
        for s in [-1, 1]:
            if s == 1 and abs(xx - x) < .25: continue
            B(xx, y + s * (d / 2 + .03), (z0 + top - .06) / 2, .085, .06, top - .06 - z0, 'DEAE82')
            B(xx, y + s * (d / 2 + .04), z0 + .06, .11, .08, .06, 'D3A57E')
    for k in range(5):
        xx = x - w / 2 + .27 + k * (w - .54) / 4
        if abs(xx - x) < .2: continue
        for s in [-1, 1]:
            B(xx, y + s * (d / 2 + .004), top - .17, .035, .02, .14, D)
            for zz in [top - .245, top - .095]: B(xx, y + s * (d / 2 + .012), zz, .08, .03, .02, 'ECBC90')
    for s in [-1, 1]:
        for k in [-1, 1]:
            B(x + s * (w / 2 + .004), y + k * .2, top - .17, .02, .035, .14, D); B(x + s * (w / 2 + .012), y + k * .2, top - .245, .03, .08, .02, 'ECBC90')
    B(x, y, top + .015, w + .05, d + .05, .03, 'ECBC90')
    roof(x, y, w + .1, d + .1, top + .03, .26, 'x', False)
    # Central double door with stone frame, lintel and a timber loading platform with steps.
    f = y + d / 2
    B(x, f + .005, floor + .21, .28, .03, .42, D)
    for s in [-1, 1]:
        B(x + s * .068, f + .021, floor + .205, .13, .016, .4, plank)
        for zz in [floor + .07, floor + .34]: B(x + s * .068, f + .031, zz, .12, .01, .02, iron)
        B(x + s * .165, f + .02, floor + .23, .05, .04, .46, 'ECBC90')
    B(x, f + .025, floor + .475, .4, .05, .05, 'ECBC90'); B(x, f + .03, floor + .52, .2, .02, .04, GOLD)
    B(x, f + .17, floor - .01, .62, .3, .03, light)
    for s in [-1, 1]: B(x + s * .29, f + .3, (z0 + floor) / 2, .04, .04, floor - z0, wood)
    for k in range(3): B(x, f + .36 + k * .065, z0 + floor * (.72 - k * .24) / 2 + .005, .36, .065, floor * (.72 - k * .24), 'DEAE82')
    # Sacks on the platform, grain jars (dolia) and a loaded cart in the yard.
    for i, (a, b) in enumerate([(-.24, .1), (-.2, .2), (.2, .12), (.24, .2)]): sack(x + a, f + b, floor + .005, rng, .9)
    sack(x - .22, f + .15, floor + .09, rng, .8)
    for (a, b) in [(-.82, .55), (-.68, .7), (-.86, .78)]:
        revolve(a, b, .02, [[0, 0], [.05, 0], [.085, .08], [.08, .15], [.05, .19], [.055, .21], [0, .21]], clay, 12)
    cart(.62, .52, 'sacks', rng)
    for (a, b) in [(.2, .82), (.3, .76), (.25, .9)]: sack(a, b, .02, rng, .9)
    # Weighing table (mensa ponderaria) by the side wall.
    B(.85, -.45, .14, .18, .3, .03, M); B(.85, -.45, .07, .12, .22, .12, 'DEAE82')
    for k in [-1, 1]: C(.85, -.45 + k * .07, .165, .03, .02, bronze)
    return 2


# ---------------------------------------------------------------- warehouse 2x2
def warehouse(rng):
    r.meshes.clear()
    # Long storehouse along the back with three wide doorways facing the yard.
    x, y, w, d = -.12, -.5, 1.62, .8; z0 = .03; top = .82
    B(x, y, z0 + .03, w + .04, d + .04, .06, 'D3A57E')
    B(x, y, (z0 + top) / 2, w, d, top - z0, W)
    for k in range(4):
        xx = x - w / 2 + .02 + k * (w - .04) / 3
        B(xx, y + d / 2 + .01, (z0 + top) / 2, .07, .04, top - z0, 'DEAE82')
    B(x, y + d / 2 + .015, top - .02, w + .02, .05, .045, 'ECBC90')
    f = y + d / 2
    for k in range(3):
        xx = x - w / 2 + (k + .5) * w / 3
        B(xx, f + .005, z0 + .2, .3, .03, .4, D)
        if k != 1:
            for s in [-1, 1]:
                B(xx + s * .072, f + .02, z0 + .2, .14, .015, .38, plank)
                B(xx + s * .072, f + .03, z0 + .32, .13, .008, .02, iron)
        else:
            B(xx - .07, f + .02, z0 + .2, .14, .015, .38, plank); B(xx - .07, f + .03, z0 + .32, .13, .008, .02, iron)
            B(xx + .14, f + .09, z0 + .2, .015, .14, .38, plank)
            crate(xx + .02, f - .05, z0, .14, .12, .12)
        B(xx, f + .02, z0 + .43, .38, .045, .05, 'ECBC90')
        shutter_window(xx, y - d / 2, .58, '-y', .1, .12)
    for s in [-1, 1]: shutter_window(x + s * (w / 2), y, .58, ('+' if s > 0 else '-') + 'x', .1, .12)
    roof(x, y, w + .09, d + .09, top, .24, 'x', False)
    # Open timber shed on the right, covering crates and barrels.
    sx, sy, sw, sd, sh = .66, .3, .56, .78, .56
    for a in [-1, 1]:
        for b in [-1, 0, 1]:
            px, py = sx + a * (sw / 2 - .04), sy + b * (sd / 2 - .04)
            B(px, py, .05, .09, .09, .06, 'DEAE82'); B(px, py, sh / 2 + .04, .05, .05, sh - .02, wood)
    for a in [-1, 1]: B(sx + a * (sw / 2 - .04), sy, sh + .03, .07, sd, .06, light)
    for b in [-1, 1]: B(sx, sy + b * (sd / 2 - .04), sh + .03, sw, .07, .06, light)
    roof(sx, sy, sw + .08, sd + .08, sh + .06, .16, 'y', False)
    for (a, b) in [(-.12, -.22), (.1, -.22), (-.12, -.02)]: crate(sx + a, sy + b, .02)
    crate(sx - .01, sy - .22, .15, .14, .14, .11)
    for (a, b) in [(.12, .06), (.0, .22), (.14, .24), (-.14, .2)]: barrel(sx + a, sy + b, .02)
    barrel(sx + .06, sy + .14, .19, .15, .05)
    # Amphora rack against the left, crates and a cart in the yard.
    B(-.72, .38, .05, .44, .2, .06, light)
    for k in range(5):
        amphora(-.9 + k * .09, .38, .08, 1.0, ['B7411F', 'C74C25', 'D35628'][k % 3])
    for k in range(4): amphora(-.86 + k * .09, .3, .02, .9, 'C74C25')
    cart(-.18, .55, 'crates', rng)
    crate(.12, .85, .02, .15, .15, .12); barrel(-.62, .82, .02)
    shrub(-.85, .85, .02, rng, .08)
    return 2


# ---------------------------------------------------------------- temple 2x2
def temple(rng):
    r.meshes.clear()   # natural ground around the podium
    z = .02
    # Podium with moulded base and cornice; broad front stair facing +y.
    px, py, pw, pd, ph = 0, -.32, 1.24, 1.12, .3
    B(px, py, z + .03, pw + .08, pd + .08, .06, 'D3A57E')
    B(px, py, z + ph / 2, pw, pd, ph, 'DEAE82')
    B(px, py, z + ph - .015, pw + .05, pd + .05, .03, M)
    top = z + ph
    for k in range(5):
        h = ph * (5 - k) / 5; B(0, py + pd / 2 + .055 + k * .07, z + h / 2, .86, .07 + .002, h, M if k % 2 == 0 else 'FFF4DE')
    for s in [-1, 1]:
        B(s * .46, py + pd / 2 + .19, z + ph / 2, .07, .38, ph, 'DEAE82')
        B(s * .46, py + pd / 2 + .19, z + ph + .015, .09, .4, .03, M)
    # Cella: plastered walls with marble pilasters, bronze doors.
    cw, cd, ch = .9, .62, .74; cy = py - pd / 2 + .06 + cd / 2
    B(0, cy, top + ch / 2, cw, cd, ch, W)
    for s in [-1, 1]:
        for yy in np.linspace(cy - cd / 2 + .03, cy + cd / 2 - .03, 4):
            B(s * (cw / 2 + .012), yy, top + ch / 2, .03, .07, ch, M)
        B(s * (cw / 2 + .006), cy, top + .03, .03, cd, .06, M)
    for xx in np.linspace(-cw / 2 + .03, cw / 2 - .03, 4): B(xx, cy - cd / 2 - .012, top + ch / 2, .07, .03, ch, M)
    f = cy + cd / 2
    B(0, f + .004, top + .25, .26, .02, .5, D)
    for s in [-1, 1]:
        B(s * .064, f + .016, top + .245, .12, .012, .48, bronze)
        for zz in [top + .1, top + .25, top + .4]: B(s * .064, f + .024, zz, .07, .008, .05, 'C7A76A')
        B(s * .155, f + .02, top + .27, .05, .04, .54, M)
    B(0, f + .022, top + .555, .36, .045, .05, M)
    # Pronaos: six columns (four front, two returns), entablature, gable roof with pediment facing +y.
    ctop = top + ch
    fy = py + pd / 2 - .07
    for xx in np.linspace(-.5, .5, 4): col(xx, fy, top, ch, .9)
    for s in [-1, 1]: col(s * .5, (fy + f) / 2 + .02, top, ch, .9)
    B(0, (fy + cy - cd / 2) / 2 - .01, ctop + .04, 1.16, fy - (cy - cd / 2) + .16, .08, M)
    B(0, fy + .02, ctop + .1, 1.2, .12, .05, M)
    for xx in np.linspace(-.54, .54, 13): B(xx, fy + .085, ctop + .063, .03, .02, .03, M)
    B(0, fy + .082, ctop + .03, 1.0, .006, .03, RED)
    ry = (fy + .1 + cy - cd / 2 - .06) / 2; rd = fy + .1 - (cy - cd / 2 - .06)
    roof(0, ry, 1.26, rd, ctop + .125, .24, 'y', True)
    for rr, th, c in [(.055, .02, M), (.032, .012, GOLD)]:
        mm = tm.creation.cylinder(radius=rr, height=th, sections=18); mm.apply_transform(tm.transformations.rotation_matrix(math.pi / 2, [1, 0, 0]))
        mm.apply_translation((0, ry + rd / 2 + .005 + th / 2, ctop + .21)); r.add(mm, c)
    for s in [-1, 0, 1]:
        RK(s * .62 if s else 0, ry + rd / 2, ctop + (.38 if s == 0 else .15), .03, .035, GOLD)
    # Altar before the steps, bronze braziers, cypresses and planters at the corners.
    ay = .82
    B(0, ay, z + .03, .36, .2, .06, M); B(0, ay, z + .13, .28, .14, .14, 'ECBC90'); B(0, ay, z + .215, .34, .18, .03, M)
    for s in [-1, 1]: RK(s * .14, ay, z + .245, .025, .03, M)
    for k in range(5): RK(rng.uniform(-.05, .05), ay + rng.uniform(-.03, .03), z + .25, .02, .025, rng.choice(['F17334', 'E26632', 'D35628']))
    for s in [-1, 1]:
        bx = s * .52; by = .78
        rod((bx, by, z), (bx, by, z + .2), .012, bronze); C(bx, by, z + .21, .05, .025, bronze); RK(bx, by, z + .23, .03, .02, 'F17334')
        cypress(s * .82, -.78, z, rng, .82); cypress(s * .82, -.45, z, rng, .7)
        shrub(s * .82, .82, z, rng, .085)
    return 2


# ---------------------------------------------------------------- sawmill 2x2 (no ground plate)
def sawmill(rng):
    """Reads as a sawmill from above: the sawing is in the open, not under a roof. A big log lies half sawn on a
    tall trestle with a large frame saw standing in the cut, fresh pale planks come off one end onto a stickered
    drying stack, dark bark-covered logs wait on the other side, sawdust heaps under the cut. A small lean-to at
    the back keeps tools. Fresh-cut wood uses the wheat-gold material so it stands out from bark and roof."""
    r.meshes.clear()
    FRESH = 'D8B35C'; DUST = 'B99452'; plank3 = 'AC541C'
    def logx(x0, x1, y, z, rad, c=wood):     # log along x with pale cut ends
        m = tm.creation.cylinder(radius=rad, height=x1 - x0, sections=10); m.apply_transform(tm.transformations.rotation_matrix(math.pi / 2, [0, 1, 0]))
        m.apply_translation(((x0 + x1) / 2, y, z)); r.add(m, c)
        for xe in (x0 - .003, x1 + .003):
            e = tm.creation.cylinder(radius=rad * .86, height=.006, sections=10); e.apply_transform(tm.transformations.rotation_matrix(math.pi / 2, [0, 1, 0]))
            e.apply_translation((xe, y, z)); r.add(e, FRESH)
    # Sawing trestle across the middle: two A-frames, a heavy log on top; the right half already cut into boards.
    ty, tz = .05, .5
    for x in [-.45, .25]:
        for s in [-1, 1]: rod((x, ty + s * .2, 0), (x, ty, tz - .03), .024, wood)
        B(x, ty, tz - .02, .08, .26, .05, light)
    logx(-.7, -.02, ty, tz + .1, .11)                                    # uncut part of the log
    for k, dz in enumerate([-.07, -.023, .023, .07]):                     # sawn boards, pale cut wood
        B(.18, ty, tz + .1 + dz, .4, .2, .04, FRESH if k % 2 == 0 else 'E0BC6A')
    B(-.02, ty, tz + .1, .012, .22, .22, D)                                # the kerf
    # Big frame saw standing in the cut: two uprights, top and bottom bars, toothed blade, rope tensioner.
    fx = -.02; ft, fb = 1.12, .18
    for s in [-1, 1]: B(fx, ty + s * .2, (ft + fb) / 2, .035, .035, ft - fb, light)
    for zz in [fb, ft]: B(fx, ty, zz, .045, .45, .045, light)
    for s in [-1, 1]: B(fx, ty + s * .2, ft + .08, .03, .03, .14, light)   # handles above
    B(fx, ty, (ft + fb) / 2, .008, .05, ft - fb - .05, iron)
    for k in range(14):
        zz = fb + .05 + k * (ft - fb - .1) / 13
        m = tm.creation.cone(radius=.012, height=.03, sections=3); m.apply_transform(tm.transformations.rotation_matrix(math.pi / 2, [0, 1, 0]))
        m.apply_translation((fx, ty + .03, zz)); r.add(m, iron)
    rod((fx, ty - .2, ft - .1), (fx, ty + .2, ft - .1), .008, straw); B(fx, ty, ft - .1, .02, .03, .09, wood)
    # Sawdust heaps under and beside the cut.
    for (x, y, rr) in [(-.02, .05, .16), (.12, .28, .1), (-.15, -.2, .09)]:
        revolve(x, y, 0, [[0, 0], [rr, 0], [rr * .55, rr * .35], [0, rr * .45]], DUST, 12)
    # Log pile (dark bark) on the left, chocked with stakes.
    for j in range(3):
        for i in range(4 - j):
            logx(-.95, -.35, -.75 + i * .15 + j * .075, .075 + j * .13, .07, wood if (i + j) % 2 else plank)
    for x in [-.9, -.4]: rod((x, -.86, 0), (x, -.9, .3), .015, light); rod((x, -.18, 0), (x, -.14, .3), .015, light)
    # Stickered drying stack of fresh planks on the right, and a second smaller stack.
    for (px, py, n, w) in [(.62, -.55, 8, .5), (.7, .62, 5, .38)]:
        for s in [-1, 1]: B(px + s * .14, py, .02, .05, w + .06, .04, wood)
        for k in range(n):
            z = .055 + k * .045
            for q in range(3): B(px - .12 + q * .12, py, z, .1, w, .022, FRESH if (k + q) % 2 else 'E0BC6A')
            for s in [-1, 0, 1]: B(px, py + s * (w / 2 - .03), z + .02, .38, .025, .016, wood)   # stickers
    # Small lean-to at the back with tools: open front, plank walls, shingle roof.
    import build_defences as bd
    lx, ly = -.1, -.78
    bd.boards(lx, ly - .12, .0, .42, .62, 'x', -1, plank3)
    for s in [-1, 1]: rod((lx + s * .29, ly + .12, 0), (lx + s * .29, ly + .12, .38), .018, wood)
    roof(lx, ly, .72, .34, .42, .1, 'x', False)
    for k in range(3): rod((lx - .2 + k * .08, ly - .08, .05), (lx - .2 + k * .08, ly - .06, .32), .008, light)
    B(lx + .15, ly - .05, .08, .14, .08, .16, plank)
    # A log arriving on rollers from the pile, axes in a chopping block, wedges.
    for x in [-.55, -.3]: rod((x, .55, .03), (x, .85, .03), .03, light)
    logx(-.7, -.15, .7, .1, .07)
    C(.35, .82, .06, .07, .12, wood); B(.35, .82, .125, .1, .1, .006, FRESH)
    rod((.33, .82, .12), (.3, .78, .3), .007, light); B(.29, .77, .3, .06, .015, .04, iron)
    return 2


# ---------------------------------------------------------------- bloomery 2x2 (no ground plate)
def bloomery(rng):
    """Ironworks: a tall stone-footed clay shaft furnace with straw-bound bands, a charging platform and ladder, a
    glowing tapping arch and mouth with smoke; paired bellows on a frame; behind it a stone smithy with a tiled
    roof, chimney and an open forge front (hearth, anvil, quench trough); charcoal, ore and slag heaps, and a rack
    of finished iron bars."""
    r.meshes.clear()
    import build_defences as bd
    CLAYF = 'B7411F'; FIRE = 'F17334'; GLOW = 'E26632'; CHAR = '4A4540'; SMOKE = 'ECBC90'
    # ---- smithy along the back (-y), stone lower walls, plaster upper, tiled roof, chimney with smoke
    hx, hy, hw, hd, hh = .25, -.62, 1.2, .62, .62
    B(hx, hy, .04, hw + .04, hd + .04, .08, 'D3A57E')
    B(hx, hy - hd / 2 + .04, hh / 2, hw, .08, hh, W)                         # back wall
    for sgn in [-1, 1]: B(hx + sgn * (hw / 2 - .04), hy, hh / 2, .08, hd, hh, W)
    B(hx, hy - hd / 2 + .04, .14, hw + .02, .1, .2, 'DEAE82')                 # stone socle
    for sgn in [-1, 1]: B(hx + sgn * (hw / 2 - .04), hy, .14, .1, hd + .02, .2, 'DEAE82')
    for x in [hx - .3, hx + .3]: B(x, hy + hd / 2 - .04, hh / 2, .08, .08, hh, 'DEAE82')   # open front on piers
    B(hx, hy + hd / 2 - .04, hh - .04, hw, .1, .08, light)                    # lintel beam
    B(hx, hy, hh + .015, hw + .04, hd + .04, .03, 'ECBC90')
    roof(hx, hy, hw + .1, hd + .1, hh + .03, .2, 'x', False)
    cx, cy = hx + .38, hy - .08
    B(cx, cy, (hh + .55) / 2 + .1, .16, .16, hh + .45, 'DEAE82'); B(cx, cy, hh + .55 + .1, .2, .2, .04, 'ECBC90')
    C(cx, cy, hh + .58 + .1, .05, .02, D)
    # forge hearth inside the open front, glowing, with anvil and trough in front
    B(cx, hy + .02, .14, .3, .3, .22, 'DEAE82'); B(cx, hy + .02, .255, .22, .22, .02, D); RK(cx, hy + .02, .27, .08, .03, FIRE)
    ax, ay = hx - .05, hy + .42
    C(ax, ay, .1, .075, .2, wood)
    B(ax, ay, .23, .13, .07, .05, CHAR); B(ax, ay, .265, .17, .08, .025, CHAR)
    m = tm.creation.cone(radius=.033, height=.08, sections=6); m.apply_transform(tm.transformations.rotation_matrix(math.pi / 2, [0, 1, 0])); m.apply_translation((ax + .085, ay, .265)); r.add(m, CHAR)
    RK(ax - .02, ay, .295, .03, .02, FIRE)
    rod((ax + .02, ay + .06, .28), (ax + .1, ay + .16, .04), .007, CHAR); B(ax + .1, ay + .16, .04, .045, .028, .03, wood)
    B(hx - .4, hy + .38, .07, .26, .12, .1, plank); B(hx - .4, hy + .38, .115, .22, .08, .006, BLUE)
    # tool rack on the side wall
    for k in range(4): rod((hx - hw / 2 - .02, hy - .15 + k * .08, .25), (hx - hw / 2 - .02, hy - .15 + k * .08, .5), .007, light if k % 2 else CHAR)
    # ---- shaft furnace, front left, on a stone footing, with straw bands, glow and smoke
    fx, fy, fh = -.5, .25, .82
    revolve(fx, fy, 0, [[0, 0], [.3, 0], [.3, .08], [.24, .1], [0, .1]], 'DEAE82', 16)
    revolve(fx, fy, .1, [[0, 0], [.22, 0], [.2, .25], [.15, .6], [.12, fh - .1], [.08, fh - .1], [0, fh - .1]], CLAYF, 16)
    for zz, rr in [(.3, .21), (.5, .18), (.72, .14)]:
        ring(fx, fy, zz, rr - .01, rr + .012, .03, straw, 16)
    C(fx, fy, fh + .005, .085, .012, D); RK(fx, fy, fh + .02, .065, .025, FIRE)
    B(fx, fy + .2, .2, .13, .06, .18, D); RK(fx, fy + .22, .17, .055, .04, FIRE); RK(fx, fy + .26, .1, .045, .02, GLOW)
    B(fx, fy + .22, .3, .19, .05, .035, 'DEAE82')
    for k in range(5): RK(fx + rng.uniform(-.1, .1), fy + .34 + rng.uniform(0, .1), .02, .035, .018, rng.choice([CHAR, D]))
    # charging platform and ladder on the -x/-y side
    px, py = fx - .05, fy - .32
    for a in [-1, 1]:
        for bb in [-1, 1]: rod((px + a * .14, py + bb * .1, 0), (px + a * .14, py + bb * .1, .62), .016, wood)
    B(px, py, .63, .34, .26, .03, plank)
    for a in [-1, 1]: rod((px + a * .16, py - .12, .63), (px + a * .16, py - .12, .8), .01, light)
    rod((px - .16, py - .12, .78), (px + .16, py - .12, .78), .008, light)
    for a in [-.06, .06]: rod((px + a, py - .45, 0), (px + a, py - .13, .63), .01, light)
    for k in range(7):
        t = (k + .5) / 7; rod((px - .06, py - .45 + .32 * t, .63 * t), (px + .06, py - .45 + .32 * t, .63 * t), .006, wood)
    revolve(px + .08, py + .04, .645, [[0, 0], [.045, 0], [.055, .06], [0, .06]], straw, 8)
    for k in range(3): RK(px + .08 + rng.uniform(-.02, .02), py + .04, .71, .016, .012, CHAR)
    # paired bellows on a frame at the +x side, piping into a clay tuyere
    bx, by = fx + .42, fy
    rod((fx + .2, fy, .24), (bx - .1, by, .2), .022, CLAYF)
    for sgn in [-1, 1]:
        yy = by + sgn * .1
        e = tm.creation.icosphere(subdivisions=1, radius=1); e.apply_scale((.11, .07, .055)); e.apply_translation((bx + .05, yy, .19)); r.add(e, bronze)
        B(bx + .05, yy, .25, .22, .13, .015, plank); B(bx + .05, yy, .13, .22, .13, .015, plank)
        rod((bx - .06, yy, .19), (bx - .1, by, .2), .012, wood)
        rod((bx + .15, yy, .25), (bx + .17, yy, .48), .01, light)
    B(bx + .05, by, .06, .3, .3, .12, light)
    rod((bx + .17, by - .1, .48), (bx + .17, by + .1, .48), .012, light)
    for sgn in [-1, 1]: rod((bx + .25, by + sgn * .17, 0), (bx + .25, by + sgn * .17, .5), .014, wood)
    rod((bx + .25, by - .17, .5), (bx + .25, by + .17, .5), .012, wood)
    # heaps: charcoal clamp (turfed mound), ore, slag; iron bars on a rack
    revolve(.62, .55, 0, [[0, 0], [.28, 0], [.16, .14], [0, .19]], CHAR, 14)
    for k in range(8): RK(.62 + rng.uniform(-.2, .2), .55 + rng.uniform(-.2, .2), .05 + rng.uniform(0, .08), .04, .025, D)
    for k in range(16):
        RK(.12 + rng.uniform(-.16, .16), .72 + rng.uniform(-.12, .12), .03 + rng.uniform(0, .06), .045, .035, rng.choice([RED, 'C74C25', '91704D']))
    for k in range(14):
        RK(-.75 + rng.uniform(-.14, .14), .72 + rng.uniform(-.12, .12), .025 + rng.uniform(0, .05), .04, .03, rng.choice([DARK, CHAR, D]))
    for sgn in [-1, 1]: B(.88 + 0 * sgn, .05 + sgn * .14, .06, .06, .04, .12, wood)
    for k in range(5): B(.88, .05, .13 + (k // 3) * .025, .07, .3, .02, CHAR) if False else B(.86 + (k % 3) * .025 - .025, .05, .13 + (k // 3) * .022, .02, .32, .018, CHAR)
    return 2


# ---------------------------------------------------------------- storage yards (2x2, no ground plate)
FRESH = 'D8B35C'


def _logx(x0, x1, y, z, rad, c=None):
    c = c or wood
    m = tm.creation.cylinder(radius=rad, height=x1 - x0, sections=10); m.apply_transform(tm.transformations.rotation_matrix(math.pi / 2, [0, 1, 0]))
    m.apply_translation(((x0 + x1) / 2, y, z)); r.add(m, c)
    for xe in (x0 - .003, x1 + .003):
        e = tm.creation.cylinder(radius=rad * .86, height=.006, sections=10); e.apply_transform(tm.transformations.rotation_matrix(math.pi / 2, [0, 1, 0]))
        e.apply_translation((xe, y, z)); r.add(e, FRESH)


def woodyard(rng):
    """Long open-sided timber rack shed: logs stacked in bays on one side, stickered planks on the other."""
    r.meshes.clear(); plank3 = 'AC541C'
    sx, sy, sw, sd, sh = 0, -.1, 1.72, 1.2, .66
    for a in [-1, -1 / 3, 1 / 3, 1]:
        for b in [-1, 1]:
            px, py = sx + a * (sw / 2 - .04), sy + b * (sd / 2 - .04)
            B(px, py, .04, .09, .09, .08, 'DEAE82'); B(px, py, sh / 2 + .04, .06, .06, sh - .02, wood)
            rod((px, py, sh - .12), (px, py - b * .12, sh + .01), .014, light)
    for b in [-1, 1]: B(sx, sy + b * (sd / 2 - .04), sh + .03, sw, .07, .06, light)
    roof(sx, sy, sw + .1, sd + .1, sh + .06, .22, 'x', False)
    # log bays (left two thirds of the rack), chocked by posts
    for bay in range(2):
        x0 = sx - sw / 2 + .08 + bay * (sw / 3); x1 = x0 + sw / 3 - .16
        for j in range(4):
            for i in range(6 - j):
                _logx(x0, x1, sy - sd / 2 + .14 + i * .15 + j * .075, .07 + j * .125, .068, wood if (i + j) % 3 else plank)
    # stickered plank stack (right third)
    px = sx + sw / 3; w = sd - .2
    for s2 in [-1, 1]: B(px + s2 * .17, sy, .02, .05, w, .04, wood)
    for k in range(10):
        z = .055 + k * .045
        for q in range(4): B(px - .15 + q * .1, sy, z, .085, w, .022, FRESH if (k + q) % 2 else 'E0BC6A')
        for s2 in [-1, 0, 1]: B(px, sy + s2 * (w / 2 - .04), z + .02, .44, .025, .016, wood)
    # yard in front: a log on rollers, a cart with planks, axe in a block
    for x in [-.55, -.15]: rod((x, .62, .03), (x, .9, .03), .03, light)
    _logx(-.75, .05, .76, .1, .075)
    cart(.55, .40, 'crates', rng)
    C(.05, .9, .06, .07, .12, wood); B(.05, .9, .125, .1, .1, .006, FRESH)
    return 2


def stoneyard(rng):
    """Fenced yard: dressed limestone blocks, white marble slabs, clay and brick stacks, a lifting tripod."""
    r.meshes.clear()
    import build_defences as bd
    # low post-and-rail fence with a gate gap on the +y side
    e = .94
    def fence(x0, y0, x1, y1):
        L = math.hypot(x1 - x0, y1 - y0); n = max(2, round(L / .2) + 1)
        for k in range(n):
            t = k / (n - 1); rod((x0 + (x1 - x0) * t, y0 + (y1 - y0) * t, 0), (x0 + (x1 - x0) * t, y0 + (y1 - y0) * t, .2), .012, wood)
        for zz in [.09, .18]: rod((x0, y0, zz), (x1, y1, zz), .008, light)
    fence(-e, -e, e, -e); fence(-e, -e, -e, e); fence(e, -e, e, e); fence(-e, e, -.25, e); fence(.25, e, e, e)
    # dressed limestone blocks, stacked in a stepped pile
    for j in range(3):
        for i in range(4 - j):
            for q in range(2):
                B(-.6 + i * .19 + j * .095, -.62 + q * .2, .07 + j * .14, .17, .18, .13, rng.choice(['DEAE82', 'ECBC90', 'D3A57E']))
    # marble slabs leaning on an A-frame and lying flat on bearers
    for s2 in [-1, 1]: rod((.55, -.6 + s2 * .2, 0), (.55, -.6, .45), .014, wood)
    for k in range(4): B(.48 - k * .035, -.6, .22, .02, .34, .42, M)
    for k in range(3): B(.55 + k * 0, -.18, .05 + k * .035, .42, .26, .03, M)
    for s2 in [-1, 1]: B(.55 + s2 * .15, -.18, .015, .04, .3, .03, wood)
    # brick stacks on pallets and clay in baskets
    for (bx, by) in [(-.6, .2), (-.3, .2)]:
        B(bx, by, .02, .24, .24, .04, wood)
        for k in range(5):
            for q in range(3): B(bx - .07 + q * .07, by, .055 + k * .035, .06, .22 if k % 2 else .1, .03, 'C74C25')
    for (x, y) in [(-.65, .6), (-.5, .7), (-.7, .78)]:
        revolve(x, y, 0, [[0, 0], [.05, 0], [.065, .09], [0, .09]], straw, 8); RK(x, y, .09, .045, .02, '91704D')
    # lifting tripod (shear legs) with a pulley and a block hanging
    tx, ty = .15, .25
    for k in range(3):
        a = k * math.tau / 3 + .4; rod((tx + .3 * math.cos(a), ty + .3 * math.sin(a), 0), (tx, ty, 1.0), .02, wood)
    C(tx, ty, .97, .035, .03, light)
    rod((tx, ty, .95), (tx, ty, .42), .005, straw); B(tx, ty, .34, .2, .16, .14, 'ECBC90')
    rod((tx, ty, .5), (tx + .32, ty - .3, .02), .005, straw)
    # windlass at the foot of the tripod
    for s2 in [-1, 1]: B(tx + .38, ty - .3 + s2 * .1, .1, .04, .04, .2, wood)
    rod((tx + .38, ty - .42, .18), (tx + .38, ty - .18, .18), .025, light)
    # mason's bench with tools and chippings
    B(.55, .55, .14, .3, .14, .03, plank); B(.43, .55, .07, .03, .12, .12, wood); B(.67, .55, .07, .03, .12, .12, wood)
    B(.5, .55, .17, .12, .08, .06, 'ECBC90')
    for _ in range(12): RK(.45 + rng.uniform(-.2, .2), .7 + rng.uniform(-.08, .08), .008, .012, .006, rng.choice(['ECBC90', 'DEAE82', M]))
    return 2


def strongroom(rng):
    """Small solid stone storehouse with a heavy barred door; ore baskets outside, bars and ingots in the doorway."""
    r.meshes.clear()
    x, y, w, d, h = -.05, -.22, 1.1, .95, .78
    B(x, y, .05, w + .08, d + .08, .1, 'D3A57E')
    B(x, y, h / 2 + .05, w, d, h, 'DEAE82')
    for a in [-1, 1]:
        for b in [-1, 1]: B(x + a * (w / 2), y + b * (d / 2), h / 2 + .05, .1, .1, h + .02, 'ECBC90')     # quoins
    for zz in [.3, .55]: B(x, y, zz, w + .02, d + .02, .025, 'D3A57E')
    B(x, y, h + .065, w + .06, d + .06, .03, 'ECBC90')
    roof(x, y, w + .1, d + .1, h + .08, .18, 'x', False)
    f = y + d / 2
    # deep stone door frame, heavy plank door with iron straps and studs, crossbar in brackets
    for s2 in [-1, 1]: B(x + s2 * .17, f + .03, .32, .08, .08, .5, 'ECBC90')
    B(x, f + .03, .6, .44, .09, .08, 'ECBC90')
    B(x, f + .005, .31, .26, .02, .46, D)
    B(x, f + .02, .31, .24, .015, .44, plank)
    for zz in [.15, .31, .47]: B(x, f + .03, zz, .24, .008, .03, iron)
    for zz in [.15, .31, .47]:
        for q in [-.08, 0, .08]: RK(x + q, f + .036, zz, .007, .007, iron)
    B(x, f + .055, .34, .34, .025, .03, iron)
    for s2 in [-1, 1]: B(x + s2 * .19, f + .05, .34, .03, .04, .06, iron)
    RK(x + .07, f + .04, .26, .02, .02, 'C7A76A')               # lock plate
    # barred slit windows
    for s2 in [-1, 1]:
        B(x + s2 * .35, f + .004, .55, .07, .02, .1, D)
        for q in [-.015, .015]: B(x + s2 * .35 + q, f + .012, .55, .008, .008, .1, iron)
        B(x + w / 2 + .004, y + s2 * .22, .55, .02, .07, .1, D)
    # outside: ore baskets, ingots stacked on a pallet, a scale, and a guard's bench
    for (bx, by, c) in [(.55, .55, RED), (.7, .4, '91704D'), (.42, .72, RED)]:
        revolve(bx, by, 0, [[0, 0], [.06, 0], [.075, .1], [0, .1]], straw, 8)
        for k in range(4): RK(bx + rng.uniform(-.03, .03), by + rng.uniform(-.03, .03), .1, .025, .02, c)
    B(-.45, .55, .02, .3, .22, .04, wood)
    for k in range(4):
        for q in range(4 - k): B(-.55 + q * .07 + k * .035, .55, .055 + k * .03, .06, .18, .028, '4A4540' if (q + k) % 3 else 'C7A76A')
    rod((.1, .6, 0), (.1, .6, .42), .015, wood); rod((.0, .6, .42), (.2, .6, .42), .01, wood)
    for s2 in [-1, 1]: rod((.1 + s2 * .1, .6, .42), (.1 + s2 * .1, .6, .3), .003, straw); C(.1 + s2 * .1, .6, .29, .045, .01, bronze)
    B(-.55, f + .08, .12, .3, .1, .03, plank); B(-.66, f + .08, .06, .04, .08, .1, wood); B(-.44, f + .08, .06, .04, .08, .1, wood)
    return 2


CIVIC = {'well', 'temple'}  # forum roof clay; storage buildings keep the farm/lumberyard clay
BUILDERS = {'woodyard': woodyard, 'stoneyard': stoneyard, 'strongroom': strongroom, 'bloomery': bloomery, 'sawmill': sawmill, 'well': well, 'granary': granary, 'warehouse': warehouse, 'temple': temple}


def build(kind):
    rng = random.Random({'woodyard': 71, 'stoneyard': 73, 'strongroom': 79, 'bloomery': 61, 'sawmill': 53, 'well': 11, 'granary': 23, 'warehouse': 37, 'temple': 41}[kind])
    n = BUILDERS[kind](rng)
    V = np.concatenate([m.vertices for m in r.meshes]); assert np.abs(V[:, :2]).max() <= n / 2 + 1e-5, (kind, V.min(0), V.max(0))
    zscale = math.sqrt(8192 - 2 * 41.5 ** 2); off = []
    for i in range(4):
        a = i * math.pi / 2; xx = V[:, 0] * math.cos(a) - V[:, 1] * math.sin(a); yy = V[:, 0] * math.sin(a) + V[:, 1] * math.cos(a)
        off.append(np.max(41.5 * n - 41.5 * (xx + yy) + zscale * V[:, 2]))
    height = math.ceil(max(off)) + 3
    r.MATDIR = P / ('materials_civic' if kind in CIVIC else 'materials')
    out = P / kind; out.mkdir(exist_ok=True)
    import render_overlay as ro; ro.MATDIR = r.MATDIR
    ro.render(out, r.meshes, height, n, kind + '.glb')   # no baked ground: the terrain shows
    (out / 'validation.json').write_text(json.dumps(dict(footprint=[n, n], triangles=sum(len(m.faces) for m in r.meshes),
                                                           bounds=[V.min(0).tolist(), V.max(0).tolist()], canvas=[128 * n, height]), indent=2))
    print(kind, 'footprint', n, 'triangles', sum(len(m.faces) for m in r.meshes), 'canvas', height)


if __name__ == '__main__':
    for k in (sys.argv[1:] or list(BUILDERS)): build(k)
