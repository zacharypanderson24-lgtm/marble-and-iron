"""Marble & Iron town services and workshops (D47, 2026-12-15): healer (2x2), tax office (2x2), baths (3x3),
theatre (3x3), pottery (2x2), weaver (2x2), wine press (2x2), olive press (2x2).
Same method as build_public.py: trimesh primitives coloured with the shared palette, materials picked by colour.
Units are tile widths, z up, footprint centred on the origin, front (the street side) towards +y.
No baked ground (owner rule): only real foundations are modelled (the baths' platform, the tax office's steps,
the theatre's orchestra and stage); everything else stands on the terrain.
Run:  python build_town.py [names...]"""
from pathlib import Path
import math, random, sys, json
import numpy as np, trimesh as tm
import render_base as r
import build_public as bp
from build_forum import roof, slabs, col
P = Path(__file__).resolve().parent
B = r.box; C = r.cyl; RK = r.rock
rod, revolve, ring, amphora, barrel, crate, sack, shrub, cypress, window = bp.rod, bp.revolve, bp.ring, bp.amphora, bp.barrel, bp.crate, bp.sack, bp.shrub, bp.cypress, bp.shutter_window
M = 'FFF4DE'; W = 'F2C59D'; D = '371D0F'; RED = '8B4436'; DARK = '454D59'; BLUE = '487D86'; GOLD = 'C49A50'
wood = '57280E'; light = '92765D'; plank = '7F3A13'; plank3 = 'AC541C'; iron = '4A4540'; straw = 'B99452'; soil = '91704D'
clay = 'B7411F'; pot = 'C74C25'; bronze = '82643D'; FRESH = 'D8B35C'; GRASS = '567343'
LEAF = ['43600D', '60712C', '99AA0C']; FLOWER = ['B94F69', 'D56D72', 'EF92A4']; stone = r.stone


def walls(x, y, w, d, h, c=W, base='D3A57E'):
    """A plastered block with a stone plinth and a thin cornice."""
    B(x, y, .03, w + .03, d + .03, .06, base)
    B(x, y, h / 2, w, d, h, c)
    B(x, y, h - .01, w + .03, d + .03, .03, 'ECBC90')


def door(x, y, z, w=.16, h=.3, face=1):
    B(x, y + face * .004, z + h / 2, w, .02, h, D)
    B(x, y + face * .012, z + h + .015, w + .06, .03, .03, 'ECBC90')


def sector_tiers(cx, cy, r0, r1, tiers, step, a0, a1, segs, colours):
    """Stepped stone seating: rings between r0 and r1 over the angles a0..a1, each tier one step higher."""
    for k in range(tiers):
        ra = r0 + (r1 - r0) * k / tiers; rb = r0 + (r1 - r0) * (k + 1) / tiers; h = step * (k + 1)
        for s in range(segs):
            t0 = a0 + (a1 - a0) * s / segs; t1 = a0 + (a1 - a0) * (s + 1) / segs
            pts = [(ra * math.cos(t0), ra * math.sin(t0)), (rb * math.cos(t0), rb * math.sin(t0)), (rb * math.cos(t1), rb * math.sin(t1)), (ra * math.cos(t1), ra * math.sin(t1))]
            V = [(cx + px, cy + py, 0) for px, py in pts] + [(cx + px, cy + py, h) for px, py in pts]
            F = [[0, 2, 1], [0, 3, 2], [4, 5, 6], [4, 6, 7], [0, 1, 5], [0, 5, 4], [1, 2, 6], [1, 6, 5], [2, 3, 7], [2, 7, 6], [3, 0, 4], [3, 4, 7]]
            r.add(tm.Trimesh(vertices=np.array(V, float), faces=np.array(F), process=False), colours[(k + s) % len(colours)])


# ---------------------------------------------------------------- healer 2x2
def healer(rng):
    """A physician's house: plastered rooms round a little herb garden, a porch with benches where the sick wait,
    the staff-and-serpent on the door post, herbs drying on racks and a basin of clean water."""
    r.meshes.clear()
    # L-shaped house at the back and left, red tiled roofs.
    walls(-.2, -.48, 1.4, .8, .62); roof(-.2, -.48, 1.46, .86, .62, .2, 'x', False)
    walls(-.62, .28, .62, .7, .5); roof(-.62, .28, .68, .76, .5, .17, 'y', False)
    for xx in (-.6, .1): window(xx, -.08, .38, '+y')
    window(-.31, .32, .3, '+x')
    door(.25, -.08, .02, .18, .32)
    # Porch on the house front: four posts, a lean-to of tiles, benches with waiting patients.
    for xx in (-.05, .55):
        rod((xx, .08, 0), (xx, .08, .5), .02, light)
    B(.25, .02, .5, .72, .22, .03, light)
    for k in range(6): B(.0 + k * .1, .02, .525, .09, .22, .015, rng.choice(stone[:2]) if k % 2 else clay)
    for xx in (.0, .48):
        B(xx, .17, .09, .26, .08, .02, plank); B(xx - .1, .17, .045, .03, .06, .09, wood); B(xx + .1, .17, .045, .03, .06, .09, wood)
    RK(.0, .17, .16, .035, .055, RED); RK(.0, .17, .23, .03, .03, 'E0BC6A')         # a patient in a red cloak
    RK(.5, .17, .16, .035, .055, BLUE); RK(.5, .17, .23, .03, .03, 'E0BC6A')
    # Staff and serpent on the post by the door.
    rod((.42, .0, .05), (.42, .0, .46), .012, wood)
    for k in range(6): RK(.42 + .016 * math.cos(k * 1.3), .0 + .016 * math.sin(k * 1.3), .14 + k * .055, .014, .02, '60712C')
    # Herb garden: raised beds of herbs and flowers, a stone basin of water, drying racks.
    for (x, y) in [(.1, .55), (.5, .55), (.1, .82), (.5, .82)]:
        B(x, y, .035, .32, .18, .07, 'DEAE82'); B(x, y, .072, .29, .15, .01, soil)
        for _ in range(9):
            RK(x + rng.uniform(-.12, .12), y + rng.uniform(-.06, .06), .09, .03, .03, rng.choice(LEAF))
        for _ in range(3): RK(x + rng.uniform(-.1, .1), y + rng.uniform(-.05, .05), .115, .014, .012, rng.choice(FLOWER))
    ring(.84, .3, .08, .08, .12, .12, 'ECBC90', 14); C(.84, .3, .13, .085, .01, BLUE)
    for yy in (-.05, .25):
        rod((.78, yy - .1, 0), (.78, yy - .1, .4), .012, light); rod((.94, yy - .1, 0), (.94, yy - .1, .4), .012, light)
        rod((.78, yy - .1, .38), (.94, yy - .1, .38), .008, light)
        for k in range(4): B(.8 + k * .045, yy - .1, .32, .025, .02, .1, rng.choice(LEAF + [straw]))
    amphora(-.85, .78, 0, .9); amphora(-.75, .85, 0, .8, pot)
    shrub(-.35, .82, 0, rng, .08)
    return 2


# ---------------------------------------------------------------- tax office 2x2
def taxoffice(rng):
    """The tax office: a small stone hall with a columned porch on steps, a pediment, and under an awning a
    clerk's table with coin heaps, a set of scales, tally tablets and an iron-bound strongbox."""
    r.meshes.clear()
    # Stepped stone platform (its foundation) and the hall.
    B(0, -.22, .03, 1.7, 1.3, .06, 'D3A57E'); B(0, -.22, .08, 1.62, 1.22, .04, 'DEAE82')
    z = .1
    B(0, -.42, z + .33, 1.3, .8, .66, W)
    for xx in np.linspace(-.6, .6, 5): B(xx, -.01, z + .33, .06, .03, .66, M)
    door(0, -.02, z, .2, .38)
    for xx in (-.38, .38): window(xx, -.02, z + .42, '+y', .1, .14)
    # Porch: four columns, entablature, pediment roof over hall and porch.
    for xx in np.linspace(-.6, .6, 4): col(xx, .3, z, .66, .75)
    B(0, -.1, z + .7, 1.42, 1.0, .06, M)
    roof(0, -.1, 1.46, 1.04, z + .73, .22, 'y', True)
    B(0, .42, z + .79, .5, .012, .06, RED)                                        # painted name band
    # Front steps down to the street.
    for k in range(3): B(0, .47 + k * .08, z - .025 - k * .03, 1.0, .08, .05 + .0, 'ECBC90' if k % 2 else 'DEAE82')
    # Clerk's table under an awning beside the steps, coins, scales, tablets; strongbox; queueing citizen.
    ax, ay = .7, .62
    for s in (-1, 1): rod((ax + s * .22, ay + .2, 0), (ax + s * .22, ay + .2, .42), .012, light)
    B(ax, ay + .05, .43, .5, .38, .012, RED)
    B(ax, ay, .16, .34, .18, .03, plank); B(ax - .14, ay, .075, .03, .14, .15, wood); B(ax + .14, ay, .075, .03, .14, .15, wood)
    for k in range(5): RK(ax - .09 + k * .04, ay + rng.uniform(-.04, .04), .185, .018, .01, GOLD)
    rod((ax + .1, ay, .175), (ax + .1, ay, .27), .006, bronze); rod((ax + .05, ay, .27), (ax + .15, ay, .27), .005, bronze)
    for s in (-1, 1): C(ax + .1 + s * .05, ay, .23, .022, .006, bronze)
    for k in range(3): B(ax - .1 + k * .04, ay - .05, .18, .03, .04, .006, 'C7A76A')
    B(-.7, .62, .07, .22, .16, .14, plank)
    for s in (-1, 1): B(-.7 + s * .08, .62, .07, .02, .17, .15, iron)
    B(-.7, .62, .145, .23, .17, .012, iron)
    RK(.72, .86, .12, .04, .07, BLUE); RK(.72, .86, .21, .03, .03, 'E0BC6A')
    cypress(-.86, -.86, 0, rng, .7); cypress(.86, -.86, 0, rng, .7)
    return 2


# ---------------------------------------------------------------- baths 3x3
def baths(rng):
    """Public baths on a stone platform: a long hall with tall windows under a tiled roof (the warm rooms),
    a domed hot room at one end over its furnace, and in front an open courtyard with a cold pool, colonnade,
    benches and bathers. A woodpile feeds the furnace at the back."""
    r.meshes.clear()
    # Platform (foundation) with steps to the street.
    B(0, 0, .04, 2.84, 2.84, .08, 'D3A57E'); B(0, 0, .095, 2.76, 2.76, .03, 'DEAE82')
    z = .11
    # Main hall across the back.
    hx, hy, hw, hd, hh = -.2, -.78, 2.2, 1.0, .82
    B(hx, hy, z + hh / 2, hw, hd, hh, W)
    for xx in np.linspace(hx - hw / 2 + .2, hx + hw / 2 - .2, 5):
        B(xx, hy + hd / 2 + .006, z + .5, .14, .02, .3, D); B(xx, hy + hd / 2 + .012, z + .67, .2, .03, .04, 'ECBC90')
        B(xx, hy + hd / 2 + .01, z + hh / 2, .05, .02, hh, M)
    door(hx, hy + hd / 2, z, .22, .4)
    B(hx, hy, z + hh + .02, hw + .06, hd + .06, .04, M)
    roof(hx, hy, hw + .1, hd + .1, z + hh + .04, .26, 'x', False)
    # Domed hot room at the east end.
    dx, dy = 1.05, -.78
    C(dx, dy, z + .35, .38, .7, W)
    ring(dx, dy, z + .71, .0, .41, .04, M, 18)
    revolve(dx, dy, z + .72, [[0, 0], [.38, 0], [.34, .16], [.24, .28], [.12, .34], [0, .36]], clay, 18)
    C(dx, dy, z + 1.09, .05, .04, M)
    for k in range(4):
        a = math.pi / 2 + (k - 1.5) * .45
        B(dx + .38 * math.cos(a), dy + .38 * math.sin(a), z + .42, .08, .08, .2, D)
    # Furnace and woodpile at the back corner.
    B(1.1, -1.3, z + .12, .36, .2, .24, 'C89E7B'); B(1.1, -1.21, z + .1, .12, .03, .12, '2A140A' if False else D)
    for j in range(2):
        for i in range(4): rod((.45 + i * .1, -1.32 + j * .02, z + .05 + j * .08), (.45 + i * .1, -1.2 + j * .02, z + .05 + j * .08), .035, wood if (i + j) % 2 else plank)
    # Courtyard in front: cold pool, colonnade on three sides, benches, bathers.
    slabs(-1.3, 1.3, -.2, 1.3, z + .02, .24, .22)
    pz = z + .03
    B(0, .52, pz - .01, 1.3, .7, .04, 'ECBC90'); B(0, .52, pz + .005, 1.2, .6, .02, BLUE)
    for s in (-1, 1): B(s * .63, .52, pz + .03, .06, .72, .05, M); B(0, .52 + s * .37, pz + .03, 1.32, .06, .05, M)
    for xx in np.linspace(-1.2, 1.2, 7): col(xx, 1.24, pz, .55, .6)
    for yy in np.linspace(-.1, 1.0, 4):
        col(-1.24, yy, pz, .55, .6); col(1.24, yy, pz, .55, .6)
    for s in (-1, 1):
        B(s * 1.24, .57, pz + .57, .14, 1.42, .04, M); roof(s * 1.24, .57, .3, 1.48, pz + .59, .08, 'y', False)
    B(0, 1.24, pz + .57, 2.62, .14, .04, M)
    for xx in (-.75, .75):
        B(xx, .1, pz + .07, .3, .08, .02, M); B(xx, .1, pz + .03, .26, .05, .06, 'ECBC90')
    for (x, y, c) in [(-.3, .3, 'E0BC6A'), (.25, .65, 'E0BC6A'), (.78, .12, RED)]:
        RK(x, y, pz + .05, .035, .03, c); RK(x, y, pz + .1, .025, .025, 'E0BC6A')
    RK(-.75, .12, pz + .14, .035, .05, M); RK(-.75, .12, pz + .21, .028, .028, 'E0BC6A')
    for s in (-1, 1): shrub(s * 1.0, 1.0, pz, rng, .08)
    return 3


# ---------------------------------------------------------------- theatre 3x3
def theatre(rng):
    """A small Greek-style theatre: a half-round of stone seats rising away from the street, a paved round
    orchestra, and the stage building along the front with a columned scaenae frons and a tiled roof."""
    r.meshes.clear()
    cx, cy = 0, .2
    # Seats: a half-round opening towards +y, rising to the back (-y); aisles in a darker stone.
    sector_tiers(cx, cy, .62, 1.42, 7, .085, math.pi + .02, 2 * math.pi - .02, 14, ['DEAE82', 'ECBC90', 'D3A57E'])
    for k in range(5):   # stairways
        a = math.pi + math.pi * (k + 1) / 6
        for t in range(7):
            rr = .66 + t * .114; B(cx + rr * math.cos(a), cy + rr * math.sin(a), .085 * (t + 1) + .006, .07, .07, .012, 'C89E7B')
    # Top walkway wall round the back.
    sector_tiers(cx, cy, 1.42, 1.48, 1, .7, math.pi + .02, 2 * math.pi - .02, 14, [W])
    # Orchestra (paved foundation) and the altar.
    ring(cx, cy, .012, .0, .6, .024, 'ECBC90', 24); ring(cx, cy, .03, .5, .6, .012, M, 24)
    B(cx, cy, .06, .1, .1, .07, M)
    # Stage building across the front.
    sy = .98
    B(0, sy, .1, 2.6, .5, .2, 'DEAE82')                                         # raised stage (proskenion)
    B(0, sy + .2, .35, 2.6, .14, .7, W)                                         # scene wall
    for xx in np.linspace(-1.1, 1.1, 7): col(xx, sy + .1, .2, .5, .55)
    for xx in (-.5, 0, .5): B(xx, sy + .125, .38, .14, .02, .26, D)            # three doors
    B(0, sy + .12, .73, 2.64, .3, .05, M)
    roof(0, sy + .2, 2.7, .36, .74, .12, 'x', False)
    for s in (-1, 1): B(s * 1.38, sy - .02, .3, .16, .56, .6, W); B(s * 1.38, sy - .02, .61, .2, .6, .03, M)   # side wings
    # A few spectators and players.
    for _ in range(9):
        a = rng.uniform(math.pi + .2, 2 * math.pi - .2); t = rng.randrange(1, 6); rr = .62 + (t + .5) * .114
        x, y, z = cx + rr * math.cos(a), cy + rr * math.sin(a), .085 * (t + 1)
        RK(x, y, z + .04, .03, .04, rng.choice([RED, BLUE, M, straw])); RK(x, y, z + .1, .022, .022, 'E0BC6A')
    for x in (-.25, .2):
        RK(x, sy - .05, .25, .035, .06, rng.choice([RED, GOLD])); RK(x, sy - .05, .34, .026, .026, M)
    for s in (-1, 1): cypress(s * 1.32, -1.3, 0, rng, .8)
    return 3


# ---------------------------------------------------------------- pottery 2x2
def pottery(rng):
    """A potter's yard: a domed kiln with its stoke hole and smoke vent, an open workshop with a wheel, boards of
    pots and amphorae drying in the sun, a heap of clay and a pile of firewood."""
    r.meshes.clear()
    # Workshop shed at the back: three walls, open front, tiled roof.
    B(-.25, -.7, .27, 1.1, .06, .54, W); B(-.78, -.5, .27, .06, .46, .54, W)
    for xx in (.28,): rod((xx, -.3, 0), (xx, -.3, .54), .02, light)
    roof(-.25, -.52, 1.2, .5, .54, .14, 'x', False)
    # Wheel with a pot on it and the potter.
    C(-.35, -.45, .09, .07, .02, plank); C(-.35, -.45, .04, .02, .08, wood); revolve(-.35, -.45, .1, [[0, 0], [.025, 0], [.03, .04], [.018, .06], [0, .06]], clay, 10)
    RK(-.47, -.47, .1, .04, .06, BLUE); RK(-.47, -.47, .19, .028, .028, 'E0BC6A')
    for k in range(4): B(-.65 + k * .1, -.62, .32, .08, .08, .008, plank); revolve(-.65 + k * .1, -.62, .325, [[0, 0], [.02, 0], [.028, .03], [.014, .05], [0, .05]], pot, 8)
    # Kiln: domed, brick-coloured, with a stoke hole facing the yard and a vent.
    kx, ky = .5, -.35
    revolve(kx, ky, 0, [[0, 0], [.34, 0], [.34, .18], [.28, .36], [.16, .48], [0, .52]], 'C89E7B', 16)
    B(kx, ky + .33, .1, .14, .04, .14, D); RK(kx, ky + .35, .06, .05, .03, 'F17334')
    C(kx, ky, .53, .05, .06, D)
    for _ in range(4): RK(kx + rng.uniform(-.02, .02), ky + rng.uniform(-.02, .02), .6 + rng.uniform(0, .15), .05, .04, 'C8C0B8' if False else M)
    # Drying boards with pots and amphorae.
    for row, y in enumerate((.25, .5)):
        B(-.3, y, .06, .9, .14, .02, plank)
        for s in (-1, 1): B(-.3 + s * .4, y, .03, .03, .1, .06, wood)
        for k in range(7):
            x = -.68 + k * .126
            if (k + row) % 3 == 0: amphora(x, y, .07, .55, pot)
            else: revolve(x, y, .07, [[0, 0], [.03, 0], [.04, .04], [.024, .07], [0, .07]], clay if k % 2 else pot, 8)
    # Clay heap and firewood.
    revolve(.6, .55, 0, [[0, 0], [.26, 0], [.15, .1], [0, .14]], soil, 12)
    for k in range(3): RK(.55 + k * .06, .45, .12, .04, .03, '68462D')
    for j in range(2):
        for i in range(3): rod((.82, .05 + i * .09, .04 + j * .08), (.98, .05 + i * .09, .04 + j * .08), .035, wood if (i + j) % 2 else plank)
    for (x, y) in [(-.85, .85), (-.7, .88), (.2, .85)]: amphora(x, y, 0, .75, pot)
    crate(.0, .82, 0, .14, .14, .1)
    return 2


# ---------------------------------------------------------------- weaver 2x2
def weaver(rng):
    """A weaver's workshop: a house with its front open as a workroom, two tall warp-weighted looms with cloth
    half woven, finished cloth drying on lines in red, blue and natural, baskets of wool and bundles of flax."""
    r.meshes.clear()
    walls(-.1, -.62, 1.5, .62, .6); roof(-.1, -.62, 1.56, .68, .6, .18, 'x', False)
    for xx in (-.55, .35): window(xx, -.31, .4, '+y')
    door(-.1, -.31, .02, .18, .32)
    # Two looms under a lean-to porch.
    for xx in (-.55, .3): rod((xx - .25, -.05, 0), (xx - .25, -.05, .55), .02, light); rod((xx + .25, -.05, 0), (xx + .25, -.05, .55), .02, light)
    B(-.12, -.16, .56, 1.2, .3, .025, light)
    for k in range(6): B(-.65 + k * .21, -.16, .58, .18, .3, .012, clay if k % 2 else pot)
    for i, (lx, cloth) in enumerate([(-.55, RED), (.3, BLUE)]):
        for s in (-1, 1): rod((lx + s * .2, .05, 0), (lx + s * .2, -.02, .62), .016, wood)
        rod((lx - .22, -.02, .6), (lx + .22, -.02, .6), .014, wood)
        B(lx, .01, .48, .38, .012, .22, cloth)                                     # woven part
        for k in range(10): rod((lx - .17 + k * .038, .012, .37), (lx - .17 + k * .038, .04, .1), .003, M)   # warp threads
        for k in range(5): RK(lx - .16 + k * .08, .045, .08, .018, .025, 'C89E7B')   # loom weights
        RK(lx + .3, .12, .1, .035, .06, rng.choice([GOLD, M])); RK(lx + .3, .12, .19, .027, .027, 'E0BC6A')
    # Drying lines with cloth.
    for y in (.45, .75):
        for x in (-.85, .85): rod((x, y, 0), (x, y, .5), .014, light)
        rod((-.85, y, .48), (.85, y, .48), .004, straw)
        for k, c in enumerate([RED, M, BLUE, straw, RED, M]):
            B(-.68 + k * .27, y, .37, .22, .01, .2 + .04 * (k % 2), c)
    # Baskets of wool and flax bundles.
    for (x, y) in [(.7, .12), (.85, -.05)]:
        revolve(x, y, 0, [[0, 0], [.07, 0], [.09, .1], [0, .1]], straw, 10)
        for _ in range(4): RK(x + rng.uniform(-.04, .04), y + rng.uniform(-.04, .04), .11, .04, .03, M)
    for k in range(4): rod((-.9 + k * .05, .15, 0), (-.88 + k * .05, .17, .32), .02, straw)
    return 2


# ---------------------------------------------------------------- wine press 2x2
def winepress(rng):
    """A wine press: a long beam press with its stone counterweight over a stone press bed, a treading vat full
    of grapes, a channel into a sunken jar, rows of dolia half buried, baskets of grapes and a shed."""
    r.meshes.clear()
    # Shed at the back, open-fronted on posts.
    B(-.05, -.82, .3, 1.7, .06, .6, W)
    for xx in np.linspace(-.85, .75, 4): rod((xx, -.42, 0), (xx, -.42, .58), .02, light)
    roof(-.05, -.62, 1.8, .52, .6, .14, 'x', False)
    # Beam press: two tall posts at the back, a long beam angled down to a hanging stone weight at the front.
    px, py = -.45, -.62
    for s in (-1, 1): B(px + s * .1, py, .36, .07, .07, .72, wood)
    rod((px, py, .5), (px, .55, .3), .045, wood)
    rod((px, .55, .3), (px, .55, .12), .01, straw); B(px, .55, .06, .2, .2, .12, 'C89E7B')
    B(px, -.15, .05, .5, .5, .1, 'DEAE82'); B(px, -.15, .105, .42, .42, .012, RED)   # press bed, must
    for k in range(4): B(px, -.15, .14 + k * .035, .3, .3, .03, straw if k % 2 else plank)   # pressed baskets
    # Treading vat with grapes, channel to a sunken jar.
    tx, ty = .45, -.05
    B(tx, ty, .09, .62, .5, .18, 'ECBC90'); B(tx, ty, .175, .54, .42, .012, RED)
    for _ in range(22): RK(tx + rng.uniform(-.24, .24), ty + rng.uniform(-.18, .18), .19, .028, .022, rng.choice(['B94F69', RED, '99AA0C']))
    RK(tx - .1, ty, .27, .03, .06, M); RK(tx - .1, ty, .35, .025, .025, 'E0BC6A')     # a treader
    B(tx, ty + .3, .06, .08, .14, .04, 'DEAE82'); C(tx, ty + .42, .02, .08, .03, pot)
    # Rows of dolia half sunk in the ground.
    for i in range(3):
        for j in range(2):
            x, y = -.7 + i * .22, .45 + j * .25
            revolve(x, y, 0, [[0, 0], [.09, 0], [.095, .06], [.06, .1], [0, .1]], pot, 10); C(x, y, .105, .05, .012, plank)
    # Baskets of grapes, amphorae ready to go.
    for (x, y) in [(.35, .5), (.55, .55), (.75, .4)]:
        revolve(x, y, 0, [[0, 0], [.07, 0], [.085, .09], [0, .09]], straw, 10)
        for _ in range(5): RK(x + rng.uniform(-.04, .04), y + rng.uniform(-.04, .04), .1, .025, .02, rng.choice(['B94F69', RED]))
    for k in range(4): amphora(.4 + k * .12, .82, 0, .7, pot)
    return 2


# ---------------------------------------------------------------- olive press 2x2
def olivepress(rng):
    """An olive press: a round crushing mill (a stone basin with two upright millstones turned on a centre post
    by a bar), a screw press in its timber frame, settling vats, oil amphorae and baskets of olives."""
    r.meshes.clear()
    # Shed along the back.
    walls(-.15, -.72, 1.5, .4, .5); roof(-.15, -.72, 1.56, .46, .5, .14, 'x', False)
    door(.3, -.52, .02, .16, .3)
    # Crushing mill (trapetum).
    mx, my = -.35, .05
    ring(mx, my, .1, .3, .42, .2, 'DEAE82', 18); C(mx, my, .1, .3, .14, 'C89E7B')
    C(mx, my, .22, .05, .3, wood)
    for s in (-1, 1):
        m = tm.creation.cylinder(radius=.15, height=.08, sections=14); m.apply_transform(tm.transformations.rotation_matrix(math.pi / 2, [1, 0, 0]))
        m.apply_translation((mx + s * .15, my, .3)); r.add(m, 'ECBC90')
    rod((mx - .45, my, .32), (mx + .45, my, .32), .02, light)
    RK(mx + .48, my, .1, .035, .06, RED); RK(mx + .48, my, .19, .027, .027, 'E0BC6A')
    for _ in range(10): RK(mx + rng.uniform(-.15, .15), my + rng.uniform(-.15, .15), .2, .02, .015, rng.choice(['43600D', '587638', D]))
    # Screw press in a timber frame.
    sx, sy = .5, -.15
    for s in (-1, 1): B(sx + s * .17, sy, .32, .06, .06, .64, wood)
    B(sx, sy, .62, .44, .1, .07, wood); rod((sx, sy, .58), (sx, sy, .25), .025, light)
    B(sx, sy, .24, .26, .2, .04, wood); B(sx, sy, .05, .42, .32, .1, 'DEAE82'); B(sx, sy, .1, .32, .22, .02, '99AA0C')
    for k in range(3): B(sx, sy, .13 + k * .03, .24, .18, .025, straw)
    rod((sx - .15, sy, .4), (sx + .15, sy, .4), .012, light)
    # Settling vats and oil amphorae.
    for k in range(3): ring(.15 + k * .25, .38, .08, .07, .1, .16, 'ECBC90', 12); C(.15 + k * .25, .38, .15, .07, .01, GOLD)
    for k in range(5): amphora(-.8 + k * .13, .8, 0, .7, pot)
    # Baskets of olives.
    for (x, y) in [(.6, .72), (.8, .6), (-.8, .4)]:
        revolve(x, y, 0, [[0, 0], [.07, 0], [.085, .09], [0, .09]], straw, 10)
        for _ in range(5): RK(x + rng.uniform(-.04, .04), y + rng.uniform(-.04, .04), .1, .022, .018, rng.choice(['43600D', '587638']))
    cypress(-.86, -.3, 0, rng, .6)
    return 2


CIVIC = {'healer', 'taxoffice', 'baths', 'theatre'}   # forum roof clay
BUILDERS = {'healer': healer, 'taxoffice': taxoffice, 'baths': baths, 'theatre': theatre,
            'pottery': pottery, 'weaver': weaver, 'winepress': winepress, 'olivepress': olivepress}
SEEDS = {'healer': 101, 'taxoffice': 103, 'baths': 107, 'theatre': 109, 'pottery': 113, 'weaver': 127, 'winepress': 131, 'olivepress': 137}


def build(kind):
    rng = random.Random(SEEDS[kind])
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
