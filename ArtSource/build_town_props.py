"""The things people leave about: trades, chores, canal and shrine pieces for the town. One FBX per piece, same helpers and materials as build_environment.py.

Run:  /Applications/Blender.app/Contents/MacOS/Blender -b --factory-startup --python ArtSource/build_town_props.py [-- Goods_Fish Canal_Bank ...]
Fronts face -Z. SIZE (width, depth) is what town_plan.py keeps clear and what the hero bumps into. City_Floor is painted from town_plan.py.
"""
import os, sys
sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
from build_environment import *
from build_environment import DARK, NAT, GOLD, STONE, CLAY, FLAGS, _market_frame
CLOTH, STRAW, ROPE, RED = "Env_Cloth", "Env_Straw", "Env_Rope", "Env_WoodRed"
INDIGO, CREAM, RUST, OCHRE, SAGE = A(.30, .40, .56), A(.96, .90, .78), A(.74, .32, .24), A(.86, .64, .30), A(.52, .62, .44)
SIZE, MAKE = {}, {}
def piece(w, d, solid=True):
    def deco(f): n = "_".join(q.capitalize() for q in f.__name__.split("_")); MAKE[n] = f; SIZE[n] = (w, d, solid); return f
    return deco

# ---------- small parts ----------
def barrel(m, x, z, k=1., y=0, col=(1, 1, 1), lid=True):
    m.lathe(NAT, [(.25 * k, 0), (.30 * k, .2 * k), (.31 * k, .4 * k), (.29 * k, .62 * k), (.27 * k, .74 * k)] + ([(0, .74 * k)] if lid else [(.23 * k, .74 * k), (.22 * k, .5 * k), (0, .5 * k)]), 12, (x, y, z), sharp=(4, 5), wrap=3, col=col)
    for h in (.14, .56): m.lathe(ROPE, [(.29 * k, (h - .03) * k), (.325 * k, h * k), (.29 * k, (h + .03) * k)], 12, (x, y, z), uv=2)
def tub(m, x, z, r=.3, h=.24, y=0, fill=None, mat="Env_Water"):
    m.lathe(NAT, [(r * .88, 0), (r, h), (r * .9, h), (r * .86, h * .6), (0, h * .6)], 14, (x, y, z), sharp=(1, 2), wrap=3); m.lathe(ROPE, [(r * .96, h * .45), (r * 1.03, h * .55), (r * .98, h * .65)], 14, (x, y, z), uv=2)
    if fill is not None: m.lathe(mat, [(r * .9, h * .82), (0, h * .84)], 14, (x, y, z), col=fill)
def basket(m, x, z, k=1., y=0, fill=None, n=7, size=.085):
    m.lathe(STRAW, [(.17 * k, 0), (.25 * k, .15 * k), (.27 * k, .25 * k), (.22 * k, .25 * k), (.2 * k, .16 * k), (0, .16 * k)], 12, (x, y, z), sharp=(2, 3), uv=2)
    if fill is not None:
        for i in range(n): a = i * 2.4; r = .15 * k * math.sqrt(i / n); m.rock(CLOTH, (x + r * cos(a), y + .25 * k + .04 * (1 - i / n), z + r * sin(a)), (size * k, size * .8 * k, size * k), col=A(*fill) * (.85 + .25 * m.rng.random()), n=3)
def crate(m, x, z, w=.55, h=.32, d=.42, y=0, yaw=0, fill=None, n=8, size=.08):
    R = rotY(yaw); c = A(x, y, z); m.box(NAT, c + UP * .02, (w, .04, d), R, bev=.006)
    for s in (-1, 1): m.box(NAT, c + R @ A(s * w / 2, h / 2, 0), (.03, h, d), R, bev=.008); m.box(NAT, c + R @ A(0, h / 2, s * d / 2), (w, h, .03), R, bev=.008, col=(.9, .88, .84))
    if fill is not None:
        m.box(STRAW, c + UP * h * .62, (w - .05, .05, d - .05), R, bev=.01, uv=2)
        for i in range(n): p = c + R @ A(((i % 4) + .5) / 4 * (w - .1) - (w - .1) / 2, h * .85 + .03 * m.rng.random(), ((i // 4) + .5) / max(1, (n + 3) // 4) * (d - .1) - (d - .1) / 2); m.rock(CLOTH, p, (size, size * .8, size), col=A(*fill) * (.85 + .25 * m.rng.random()), n=3)
def hang(m, p0, p1, drop, col, wind=.5, cols=4, rows=4, mat=CLOTH, belly=.04):
    """Cloth hanging from a line p0-p1; sways more towards its lower edge."""
    p0, p1 = A(*p0), A(*p1); V, UV, C, W = [], [], [], []; nn = nrm(np.cross(p1 - p0, UP)); L = np.linalg.norm(p1 - p0)
    for j in range(rows + 1):
        for i in range(cols + 1): t, v = i / cols, j / rows; V.append(p0 + (p1 - p0) * t - UP * drop * v + nn * belly * sin(t * 9 + v * 3) * v); UV.append((t * L * .4, v * drop * .4)); C.append(np.asarray(col[j % len(col)] if np.ndim(col) > 1 else col) * (.92 + .08 * cos(t * 9))); W.append(wind * v)
    k = cols + 1; m.add(mat, V, [(j * k + i, j * k + i + 1, j * k + k + i + 1, j * k + k + i) for j in range(rows) for i in range(cols)], UV, None, np.minimum(C, 1), W, out=nn)
def table(m, w, d, h, x=0, z=0, cloth=None):
    m.box(NAT, (x, h - .03, z), (w, .06, d), bev=.012, uv=1.2)
    for a in (-1, 1):
        for b in (-1, 1): m.box(DARK, (x + a * (w / 2 - .08), h / 2 - .03, z + b * (d / 2 - .08)), (.07, h - .06, .07), bev=.01)
    if cloth is not None: hang(m, (x + w / 2 + .01, h + .005, z - d / 2 - .015), (x - w / 2 - .01, h + .005, z - d / 2 - .015), h * .55, cloth, .15)
def shade(m, w, d, h, a, b, n=7):
    """Two poles, a beam against the house and a striped awning over the goods."""
    for s in (-1, 1): m.tube(DARK, [A(s * w / 2, 0, -d / 2), A(s * w / 2, h - .25, -d / 2)], [.035, .03], 6)
    m.beam(DARK, (-w / 2 - .1, h - .25, -d / 2), (w / 2 + .1, h - .25, -d / 2), .05, .05); m.beam(DARK, (-w / 2 - .1, h + .1, d / 2), (w / 2 + .1, h + .1, d / 2), .05, .05)
    for i in range(n):
        x0, x1 = -w / 2 - .1 + (w + .2) * i / n, -w / 2 - .1 + (w + .2) * (i + 1) / n; P = [(x0, h + .14, d / 2), (x1, h + .14, d / 2), (x0, h - .06, 0), (x1, h - .06, 0), (x0, h - .20, -d / 2 - .12), (x1, h - .20, -d / 2 - .12), (x0, h - .46, -d / 2 - .14), (x1, h - .46, -d / 2 - .14)]
        m.add(CLOTH, P, [(2 * j, 2 * j + 1, 2 * j + 3, 2 * j + 2) for j in range(3)], [(p[0] * .3, p[1] * .3 + p[2] * .3) for p in P], None, a if i % 2 else b, [0, 0, 0, 0, .05, .05, .35, .35], out=(0, 1, -.5))
def fish(m, p, L=.3, col=(.62, .70, .76), up=False):
    d = A(0, -1, 0) if up else nrm(A(m.rng.normal() * .3, 0, 1)); p = A(*p); m.tube(CLOTH, [p + d * L * t for t in (0, .12, .4, .7, .86, 1)], [L * q for q in (.02, .09, .13, .07, .03, .10)], 6, col=col)

# ---------- shopfronts and goods (stand against a house) ----------
@piece(2.6, 1.1)
def goods_fish(m):
    shade(m, 2.5, 1.0, 2.35, INDIGO, CREAM); table(m, 2.2, .7, .7, 0, .05, INDIGO); m.box("Env_Steel", (0, .73, .05), (2.0, .03, .58), bev=.005, col=(.8, .9, .95))
    for i in range(12): fish(m, (-.9 + .16 * i, .79, -.15 + .1 * (i % 2)), .32, [(.60, .70, .78), (.86, .50, .42), (.72, .74, .70)][i % 3])
    for i in range(6): fish(m, (-.85 + .34 * i, 1.95, .15), .34, (.80, .62, .44), True)
    m.tube(ROPE, [A(-1.2, 1.96, .15), A(1.2, 1.96, .15)], [.012, .012], 5); tub(m, -.75, -.42, .24, .26, fill=(.6, .8, .85)); tub(m, .85, -.44, .2, .22, fill=(.6, .8, .85))
@piece(2.6, 1.2)
def goods_vegetables(m):
    shade(m, 2.5, 1.1, 2.4, SAGE, CREAM); table(m, 2.2, .5, .62, 0, .25)
    for i, c in enumerate(((.88, .48, .18), (.46, .62, .30), (.62, .30, .46), (.92, .88, .76))): crate(m, -.82 + .55 * i, .24, .5, .2, .42, .62, fill=c)
    for i, c in enumerate(((.74, .24, .2), (.86, .66, .26), (.5, .66, .34))): basket(m, -.75 + .72 * i, -.32, 1.05, fill=c, size=.1)
    for i in range(7): m.tube(CLOTH, [A(-1.05 + .06 * i, 1.72, .3), A(-1.05 + .06 * i, 1.36, .3)], [.045, .012], 6, col=(.95, .93, .86)); m.puff("Env_Shrub", A(-1.05 + .06 * i, 1.78, .3), A(.05, .08, .05), 3, A(0, 1.7, .3), ((1, 0),), (.4, .5, .4), (.9, 1, .7), .1, (.06, .1))
@piece(2.6, 1.0)
def goods_cloth(m):
    table(m, 2.2, .7, .55, 0, .1, RUST)
    for i in range(14): c = (INDIGO, RUST, OCHRE, CREAM, SAGE, A(.62, .42, .58))[i % 6]; q, l = i % 7, i // 7; m.tube(CLOTH, [A(-.9 + .3 * q, .64 + .15 * l, -.18), A(-.9 + .3 * q, .64 + .15 * l, .38)], [.075, .075], 9, col=c * (.9 + .15 * m.rng.random()))
    for s in (-1, 1): m.tube(DARK, [A(s * 1.2, 0, .35), A(s * 1.2, 2.2, .35)], [.035, .03], 6)
    m.tube(DARK, [A(-1.3, 2.15, .35), A(1.3, 2.15, .35)], [.025, .025], 6)
    for i, c in enumerate((INDIGO, CREAM, RUST, OCHRE)): hang(m, (-1.05 + .56 * i, 2.13, .34), (-.6 + .56 * i, 2.13, .34), 1.2 - .15 * (i % 2), [c, c, c * .82, c], .45)
@piece(2.4, .9)
def goods_pottery(m):
    for y in (.35, .85, 1.35): m.box(NAT, (0, y, .15), (2.1, .05, .45), bev=.01)
    for s in (-1, 1): m.box(DARK, (s * 1.05, .75, .15), (.06, 1.5, .48), bev=.01)
    for i in range(18): y = (.375, .875, 1.375)[i // 6]; jar(m, -.88 + .35 * (i % 6), y, .12, .9 + .35 * m.rng.random(), [(1, 1, 1), (.55, .66, .68), (.80, .5, .36), (.95, .92, .84)][m.rng.integers(4)])
    pot(m, -.8, -.25, .75, 0, plant=False); pot(m, 0, -.28, .8, 2, plant=False); pot(m, .75, -.25, .7, 0, plant=False)
@piece(2.4, 1.1)
def goods_sake(m):
    for i, (x, y) in enumerate(((-.72, 0), (0, 0), (.72, 0), (-.36, .62), (.36, .62), (0, 1.24))):
        m.lathe(STRAW, [(.30, 0), (.35, .06), (.35, .54), (.30, .60), (0, .60)], 14, (x, y, .15), sharp=(1, 2, 3), uv=2); [m.lathe(ROPE, [(.35, h - .02), (.37, h), (.35, h + .02)], 14, (x, y, .15), uv=2) for h in (.12, .48)]
        c = (RUST, INDIGO, SAGE)[i % 3]; a = np.linspace(-.6, .6, 7); V = [(x + .362 * sin(t), y + h, .15 - .362 * cos(t)) for h in (.18, .42) for t in a]; m.add("Env_Paper", V, [(j, j + 1, j + 8, j + 7) for j in range(6)], [(v[0], v[1]) for v in V], None, CREAM, out=(0, 0, -1)); V2 = [(x + .368 * sin(t), y + h, .15 - .368 * cos(t)) for h in (.24, .36) for t in a[2:5]]; m.add("Env_Paper", V2, [(j, j + 1, j + 4, j + 3) for j in range(2)], [(v[0], v[1]) for v in V2], None, c, out=(0, 0, -1))
    m.box(NAT, (.0, .2, -.40), (1.3, .05, .24), bev=.01); [m.box(DARK, (s * .5, .09, -.40), (.05, .18, .2), bev=.01) for s in (-1, 1)]; [jar(m, -.45 + .22 * i, .225, -.4, .6, (.95, .93, .88)) for i in range(5)]
@piece(2.4, 1.0)
def goods_baskets(m):
    for i in range(3): [basket(m, -.75 + .75 * i, .12, 1.25 - .1 * j, .2 * j) for j in range(5 - i)]
    for i in range(5): m.lathe(STRAW, [(.26, 0), (.16, .07), (.02, .15), (0, .155)], 12, (-.8 + .4 * i, 1.5 + .06 * (i % 2), .36), R=np.array([[1, 0, 0], [0, 0, 1], [0, -1, 0]], float), uv=2)
    m.tube(DARK, [A(-1.1, 1.75, .42), A(1.1, 1.75, .42)], [.025, .025], 6); [m.tube(DARK, [A(s * 1.1, 0, .42), A(s * 1.1, 1.8, .42)], [.03, .03], 6) for s in (-1, 1)]; [m.tube(NAT, [A(.6 + .06 * i, 0, -.3), A(.62 + .05 * i, 1.1, .05)], [.012, .010], 5) for i in range(6)]
@piece(2.6, 1.3)
def goods_umbrellas(m):
    for i, (x, z, r, c) in enumerate(((-.7, .1, .62, RUST), (.62, .15, .58, INDIGO), (0, -.3, .48, OCHRE))):
        tilt = radians((-68, -60, -75)[i]); R = rotY((15, -20, 5)[i]) @ np.array([[1, 0, 0], [0, cos(tilt), -sin(tilt)], [0, sin(tilt), cos(tilt)]]); o = A(x, r * .85, z)
        for k in range(16): a, b = k / 16 * 2 * pi, (k + 1) / 16 * 2 * pi; m.add("Env_Paper", [o + R @ A(r * sin(a), 0, r * cos(a)), o + R @ A(r * sin(b), 0, r * cos(b)), o + R @ A(0, r * .34, 0)], [(0, 1, 2)], [(0, 0), (.1, 0), (.05, .3)], None, c * (1 if k % 2 else .88), out=R @ UP)
        m.tube(DARK, [o + R @ A(0, r * .4, 0), o - R @ A(0, r * .7, 0)], [.014, .012], 6)
    m.box(NAT, (0, .45, .5), (2.2, .9, .10), bev=.01); [m.tube((CLOTH), [A(-.9 + .2 * i, .25, .40), A(-.9 + .2 * i, 1.15, .43)], [.02, .045], 6, col=(RUST, INDIGO, CREAM, OCHRE)[i % 4]) for i in range(10)]
@piece(2.4, 1.0)
def goods_dango(m):
    """Snack counter: a small grill, skewers, steamer baskets."""
    shade(m, 2.3, .95, 2.3, RUST, CREAM, 6); table(m, 2.1, .6, .8, 0, .1, RUST); m.box("Env_Clay", (-.6, .90, .05), (.7, .18, .36), bev=.03, col=(.5, .45, .44)); m.box("Env_Glow", (-.6, .985, .05), (.6, .02, .26), bev=.004)
    for i in range(6): x = -.85 + .1 * i; m.tube(NAT, [A(x, 1.03, -.2), A(x, 1.03, .25)], [.007, .007], 4); [m.rock(CLOTH, (x, 1.04, -.08 + .09 * k), (.042, .04, .042), col=((.94, .88, .74), (.9, .62, .62), (.62, .74, .5))[k], n=3) for k in range(3)]
    for x in (.3, .72): [m.lathe(STRAW, [(.19, 0), (.20, .11), (.17, .11), (0, .10)], 14, (x, .8 + .12 * j, .08), sharp=(1, 2), uv=2) for j in range(3 if x < .5 else 2)]
    lantern(m, (0, 2.02, -.58), .5)
@piece(1.2, .7)
def goods_masks(m):
    [m.tube(DARK, [A(s * .55, 0, .1), A(s * .55, 1.9, .1)], [.03, .025], 6) for s in (-1, 1)]; [m.tube(DARK, [A(-.6, y, .1), A(.6, y, .1)], [.018, .018], 6) for y in (.8, 1.25, 1.7)]
    for i in range(9): c = (CREAM, RUST, A(.95, .95, .92))[(i * 2) % 3]; x, y = -.36 + .36 * (i % 3), (.68, 1.13, 1.58)[i // 3]; m.lathe("Env_Paper", [(.12, 0), (.105, .04), (.06, .07), (0, .08)], 10, (x, y, .08), R=np.array([[1, 0, 0], [0, 0, 1], [0, -1, 0]], float), col=c); [m.box("Env_Black", (x + s * .04, y + .02, .005), (.03, .012, .01), bev=.002) for s in (-1, 1)]
@piece(1.6, .5, False)
def noren_front(m):
    """Doorway curtain, hanging signboard and a lantern, hung on a shop's front wall."""
    m.tube(DARK, [A(-.85, 2.25, 0), A(.85, 2.25, 0)], [.022, .022], 6)
    for i in range(4): hang(m, (-.78 + .4 * i, 2.23, 0), (-.41 + .4 * i, 2.23, 0), .75, [INDIGO, INDIGO, INDIGO, INDIGO * .8], .3, 3, 4)
    m.lathe("Env_Paper", [(.16, 0), (0, .001)], 18, (0, 1.88, -.045), R=np.array([[1, 0, 0], [0, 0, 1], [0, -1, 0]], float), col=CREAM); lantern(m, (1.1, 2.5, -.12), .55); m.beam(DARK, (1.1, 2.5, .2), (1.1, 2.5, -.2), .05, .05)
@piece(.6, .5, False)
def sign_hanging(m):
    m.beam(DARK, (0, 2.95, .25), (0, 2.95, -.55), .06, .06); [m.tube(ROPE, [A(0, 2.93, z), A(0, 2.74, z)], [.01, .01], 4) for z in (-.45, -.1)]; m.box(DARK, (0, 2.3, -.28), (.07, .9, .52), bev=.012); m.box(NAT, (0, 2.3, -.28), (.09, .78, .40), bev=.01)
    for y in (2.52, 2.3, 2.08): [m.box("Env_Black", (s * .048, y, -.28), (.008, .10 + .04 * sin(y * 9), .16), bev=.002) for s in (-1, 1)]

# ---------- on the blank ends of houses (origin on the wall, everything reaches towards -Z) ----------
def _lattice(m, x, y, w, h):
    m.box(DARK, (x, y, -.03), (w + .16, h + .16, .06), bev=.012); m.box("Env_Shoji", (x, y, -.055), (w, h, .02), bev=.004); n = int(w / .16)
    for i in range(1, n): m.box(DARK, (x - w / 2 + w * i / n, y, -.075), (.035, h, .03), bev=.005)
    m.box(DARK, (x, y - h / 2 - .1, -.09), (w + .26, .06, .18), bev=.012)
def _little_roof(m, y, w, d=.62): m.box("Env_Roof", (0, y, -d / 2 + .04), (w, .06, d), frame(A(0, -.38, -1)), bev=.012); m.box("Env_RoofRidge", (0, y + .13, -.03), (w + .06, .10, .10), bev=.03); [m.beam(DARK, (s * (w / 2 - .2), y - .42, -.02), (s * (w / 2 - .2), y - .06, -d * .75), .05, .05) for s in (-1, 1)]
@piece(3.0, .7, False)
def wall_window(m):
    """Lattice window under its own small roof, with a shelf of pots."""
    _lattice(m, 0, 2.0, 1.9, 1.0); _little_roof(m, 2.86, 2.7); m.box(NAT, (0, 1.32, -.18), (2.1, .05, .30), bev=.01); [pot(m, x, -.18, .34, k, 1.345) for x, k in ((-.8, 1), (-.1, 2), (.7, 1))]
@piece(3.0, .4, False)
def wall_notices(m):
    m.box(NAT, (0, 1.95, -.03), (2.5, 1.1, .05), bev=.01); [m.box(DARK, (0, y, -.05), (2.66, .08, .08), bev=.012) for y in (1.4, 2.5)]
    for i in range(9): w, h = .26 + .16 * m.rng.random(), .34 + .2 * m.rng.random(); x = -1.0 + .25 * i; hang(m, (x + w / 2, 2.38 - .28 * (i % 2), -.062 - .004 * (i % 3)), (x - w / 2, 2.38 - .28 * (i % 2), -.062 - .004 * (i % 3)), h, [CREAM, CREAM, (OCHRE, RUST, CREAM)[i % 3], CREAM], .05, 2, 3, "Env_Paper", 0); m.box("Env_Black", (x, 2.38 - .28 * (i % 2) - h * .45, -.078), (.03, h * .5, .004), bev=.001)
@piece(3.2, .5, False)
def wall_banners(m):
    m.beam(DARK, (-1.4, 3.05, -.12), (1.4, 3.05, -.12), .06, .06)
    for i, c in enumerate((RUST, CREAM, INDIGO)): x = -.95 + .95 * i; hang(m, (x + .32, 3.02, -.13), (x - .32, 3.02, -.13), 1.75, [c, c, c * .9, c, c], .28, 3, 5); m.lathe("Env_Paper", [(.17, 0), (0, .001)], 16, (x, 2.45, -.185), R=np.array([[1, 0, 0], [0, 0, 1], [0, -1, 0]], float), col=CREAM if i != 1 else RUST)
@piece(3.0, .6, False)
def wall_tools(m):
    """Hats, baskets, a rake and drying radishes on pegs."""
    m.box(NAT, (0, 2.35, -.04), (2.7, .10, .06), bev=.012); face = np.array([[1, 0, 0], [0, 0, 1], [0, -1, 0]], float)
    for x, k in ((-1.05, 1.), (-.45, .85)): m.lathe(STRAW, [(.27 * k, 0), (.16 * k, .07), (.02, .15), (0, .155)], 12, (x, 2.12, -.06), R=face, uv=2)
    for i in range(8): x = .05 + .09 * i; m.tube(ROPE, [A(x, 2.32, -.09), A(x, 2.16, -.09)], [.006, .006], 4); m.tube(CLOTH, [A(x, 2.18, -.09), A(x + .01, 1.72, -.10)], [.045, .010], 6, col=(.95, .93, .86))
    m.tube(NAT, [A(1.0, .7, -.30), A(1.12, 2.4, -.08)], [.018, .016], 6); m.box(NAT, (1.0, .72, -.30), (.42, .05, .05), bev=.008); m.lathe(STRAW, [(.22, 0), (.30, .2), (.27, .2), (0, .05)], 12, (-.8, .70, -.32), sharp=(1, 2), uv=2)
@piece(3.0, .8, False)
def wall_ivy(m):
    for i in range(4):
        x = -1.2 + .8 * i; P = [A(x, .6, -.05), A(x + .12, 1.4, -.06), A(x - .1, 2.2, -.05), A(x + .15, 2.6 + .3 * (i % 2), -.05)]; m.tube("Env_Bark", P, [.035, .03, .02, .01], 6)
        for q in P[1:]: m.puff("Env_Shrub", q + A(.08, .05, -.10), A(.40, .34, .13), 9, q + UP * .0 + A(0, 0, .5), ((1, 0),), (.42, .5, .42), (.95, 1.02, .7), .15, (.24, .38))
@piece(3.2, 1.0)
def wall_woodstore(m):
    """Firewood stacked under a lean-to against the house."""
    [m.box(DARK, (s * 1.45, .85, -.72), (.09, 1.7, .09), bev=.012) for s in (-1, 1)]; m.box("Env_Roof", (0, 1.82, -.42), (3.2, .06, 1.02), frame(A(0, -.34, -1)), bev=.012); m.beam(DARK, (-1.55, 1.66, -.72), (1.55, 1.66, -.72), .07, .08)
    for j in range(8):
        for i in range(15 - j % 2): m.tube("Env_Bark" if (i * 7 + j) % 3 else NAT, [A(-1.30 + .185 * i + .09 * (j % 2), .10 + .165 * j, -.68), A(-1.30 + .185 * i + .09 * (j % 2), .10 + .165 * j, -.08)], [.088, .085], 6)

# ---------- chores ----------
@piece(1.7, .9)
def fire_buckets(m):
    """Rain barrel with stacked fire buckets, on every other corner of a wooden town."""
    barrel(m, 0, .1, 1.25, lid=False); m.lathe("Env_Water", [(.27, .84), (0, .85)], 12, (0, 0, .1), col=(.7, .85, .9)); m.box(NAT, (0, .95, .1), (.8, .04, .7), bev=.008)
    for i, (x, y) in enumerate(((-.24, .97), (0, .97), (.24, .97), (-.12, 1.18), (.12, 1.18), (0, 1.39))): m.lathe(RED, [(.085, 0), (.115, .2), (.095, .2), (.08, .04), (0, .04)], 9, (x, y, .1), sharp=(1, 2))
    for s in (0, .34): m.tube(NAT, [A(.55 + s, 0, -.1), A(.55 + s, 2.6, .38)], [.03, .028], 6)
    [m.tube(NAT, [A(.55, .3 + .36 * i, -.1 + .066 * (i + .8)), A(.89, .3 + .36 * i, -.1 + .066 * (i + .8))], [.02, .02], 5) for i in range(7)]
@piece(2.0, 1.2)
def rice_bales(m):
    for i, (x, y) in enumerate(((-.62, .24), (0, .24), (.62, .24), (-.31, .66), (.31, .66), (0, 1.08))):
        z = np.array([-.42, -.38, -.2, 0, .2, .38, .42]); m.tube(STRAW, [A(x, y, q) for q in z], [.17, .22, .245, .25, .245, .22, .17], 11, uv=2); [m.lathe(ROPE, [(.245, -.015), (.262, 0), (.245, .015)], 11, (x, y, q), R=np.array([[1, 0, 0], [0, 0, -1], [0, 1, 0]], float), uv=2) for q in (-.24, 0, .24)]
@piece(4.6, 1.6)
def dye_racks(m):
    """Long cloths drying from tall frames: the dyers' lane."""
    for z in (-.55, .55):
        for x in (-2.2, 0, 2.2): m.tube(NAT, [A(x, 0, z), A(x, 3.6, z)], [.05, .04], 7)
        m.tube(NAT, [A(-2.35, 3.5, z), A(2.35, 3.5, z)], [.035, .035], 6)
        for i in range(6): c = (INDIGO, CREAM, INDIGO * 1.25, RUST, INDIGO * .8, OCHRE)[(i + (z > 0) * 2) % 6]; hang(m, (-2.05 + .7 * i, 3.48, z), (-1.5 + .7 * i, 3.48, z), 2.5 + .3 * (i % 2), [c, c * .92, c, c * .9, c, c], .6, 3, 6, belly=.07)
    for i, c in enumerate(((.3, .42, .66), (.75, .34, .28))): tub(m, -1.1 + 2.2 * i, 0, .42, .5, fill=c, mat=CLOTH)
@piece(3.6, 1.0)
def laundry_frame(m):
    for x in (-1.6, 1.6): m.tube(NAT, [A(x, 0, -.3), A(x, 1.95, 0)], [.035, .03], 6); m.tube(NAT, [A(x, 0, .3), A(x, 1.95, 0)], [.035, .03], 6)
    m.tube(NAT, [A(-1.8, 1.9, 0), A(1.8, 1.9, 0)], [.025, .025], 6)
    for i, (w, h, c) in enumerate(((.7, 1.1, CREAM), (.45, .7, INDIGO), (.8, 1.2, RUST * 1.1), (.4, .6, CREAM), (.6, 1.0, SAGE))): x = -1.45 + .62 * i; hang(m, (x, 1.89, 0), (x + min(w, .56), 1.89, 0), h, c, .5)
    basket(m, 1.15, -.35, 1.1, fill=CREAM, size=.12); tub(m, .4, -.3, .26, .24, fill=(.75, .88, .92))
@piece(2.6, 1.6)
def carpenter_bench(m):
    [m.beam(DARK, (x, .62, -.3), (x + s * .22, 0, -.3 + q), .07, .07) for x in (-.8, .8) for s in (-1, 1) for q in (-.2, .2)]; m.box(NAT, (0, .68, -.3), (2.3, .10, .34), bev=.012); m.box(NAT, (.3, .77, -.3), (1.2, .06, .2), rotY(4), bev=.008, col=(1.1, 1.02, .9))
    for i in range(7): m.tube("Env_Bark" if i < 4 else NAT, [A(-1.15, .13 + .22 * (i // 4), .2 + .22 * (i % 4) + .1 * (i // 4)), A(1.15, .13 + .22 * (i // 4), .2 + .22 * (i % 4) + .1 * (i // 4))], [.12, .11], 9)
    [m.tube(STRAW, [A(x, .02, z), A(x + .05, .06, z + .04), A(x + .1, .02, z + .02)], [.02, .025, .015], 5) for x, z in m.rng.uniform((-1.2, -.75), (1.2, .05), (16, 2))]; m.box("Env_Steel", (-.55, .77, -.28), (.42, .10, .012), bev=.002); m.box(DARK, (-.82, .78, -.28), (.16, .07, .03), bev=.008)
@piece(2.4, 2.2)
def kiln(m):
    m.lathe("Env_Clay", [(1.0, 0), (1.02, .4), (.86, .85), (.52, 1.2), (.26, 1.35), (.24, 1.75), (.18, 1.75), (.17, 1.4), (0, 1.4)], 16, (0, 0, .15), sharp=(5, 6), col=(.82, .72, .66)); m.box("Env_Masonry", (0, .32, -.85), (.8, .64, .3), bev=.03); m.box("Env_Black", (0, .28, -1.01), (.42, .44, .03), bev=.01); m.box("Env_Glow", (0, .2, -1.03), (.30, .22, .02), bev=.01)
    [m.tube("Env_Bark", [A(.75, .08 + .13 * (i // 3), -.95 + .16 * (i % 3)), A(1.2, .08 + .13 * (i // 3), -.95 + .16 * (i % 3))], [.07, .065], 7) for i in range(6)]; [jar(m, -1.02 + .2 * i, 0, -.9 + .1 * (i % 2), 1.0, (.9, .6, .44)) for i in range(3)]
@piece(2.2, 1.6, False)
def vegetable_patch(m):
    m.box("Env_Moss", (0, .05, 0), (2.2, .12, 1.6), bev=.04, col=(.62, .5, .42)); [m.beam(NAT, (-1.1, .1, z), (1.1, .1, z), .06, .16) for z in (-.8, .8)]; [m.beam(NAT, (x, .1, -.8), (x, .1, .8), .06, .16) for x in (-1.1, 1.1)]
    for i in range(12): p = A(-.85 + .56 * (i % 4), .16, -.5 + .5 * (i // 4)); m.puff("Env_Shrub", p + UP * .08, A(.15, .10, .15), 6, p, ((1, 0),), (.45, .55, .4), (.95, 1.05, .7), .1, (.14, .2)); i % 3 or m.rock(CLOTH, p + UP * .05, (.09, .08, .09), col=(.9, .52, .2), n=3)
@piece(4.0, .3)
def bamboo_fence(m):
    for i in range(27): x = -1.95 + .15 * i; h = 1.45 + .08 * m.rng.random(); m.tube(NAT, [A(x, 0, 0), A(x, h, 0)], [.045, .042], 6, col=A(.92, 1.0, .72) * (.82 + .2 * m.rng.random()))
    for y in (.4, 1.15): m.tube(NAT, [A(-2, y, -.06), A(2, y, -.06)], [.03, .03], 6, col=(.8, .85, .6)); [m.lathe(ROPE, [(.05, -.03), (.062, 0), (.05, .03)], 7, (-1.8 + .6 * i, y, -.03)) for i in range(7)]
@piece(1.0, .8)
def cat_nap(m):
    """A cat asleep on two crates."""
    crate(m, 0, .1, .8, .4, .55); m.box(NAT, (0, .41, .1), (.82, .04, .57), bev=.01); t = np.linspace(0, 4.4, 12); c = (.86, .56, .30); m.tube(CLOTH, [A(.17 * cos(a), .52, .1 + .13 * sin(a)) for a in t], [.05, .09, .115, .125, .125, .12, .115, .105, .09, .08, .07, .06], 9, col=[A(*c) * (.8 if i % 3 == 1 else 1) for i in range(12)]); h = A(.19, .57, -.02); m.rock(CLOTH, h, (.085, .072, .08), col=c, n=5)
    [m.lathe(CLOTH, [(.03, 0), (0, .06)], 4, h + A(s * .042, .055, 0), col=c) for s in (-1, 1)]; m.tube(CLOTH, [A(-.1, .47, .02), A(-.02, .46, -.10), A(.12, .46, -.12)], [.03, .028, .015], 7, col=c)
@piece(1.8, 1.4, False)
def chickens(m):
    for i, (x, z, yaw) in enumerate(((-.5, .2, 40), (.3, -.35, 160), (.55, .4, 280))):
        m.at((x, 0, z), yaw); c = ((.95, .92, .86), (.72, .42, .26), (.9, .8, .62))[i]; m.tube(CLOTH, [A(0, .30, -.17), A(0, .25, -.08), A(0, .23, .04), A(0, .27, .13), A(0, .37, .16), A(0, .42, .18)], [.03, .09, .11, .08, .045, .04], 8, col=c); m.lathe(CLOTH, [(.02, 0), (0, .06)], 4, (0, .415, .24), R=np.array([[1, 0, 0], [0, 0, -1], [0, 1, 0]], float), col=(.95, .7, .25)); m.box(CLOTH, (0, .47, .18), (.012, .05, .07), bev=.004, col=(.8, .2, .18)); [m.tube(CLOTH, [A(s * .04, .15, .02), A(s * .04, 0, .03)], [.01, .01], 4, col=(.95, .7, .25)) for s in (-1, 1)]
    m.at(); [m.rock(CLOTH, (a, .01, b), (.018, .012, .018), col=OCHRE, n=3) for a, b in m.rng.uniform((-.7, -.5), (.7, .5), (14, 2))]
@piece(1.6, 1.6)
def go_table(m):
    """Low table with a game in progress and two stools; players sit left and right."""
    m.box(NAT, (0, .52, 0), (.62, .14, .62), bev=.012, col=(1.15, 1.02, .8)); [m.box(DARK, (a * .22, .22, b * .22), (.08, .46, .08), bev=.01) for a in (-1, 1) for b in (-1, 1)]
    for i in range(7): [m.box("Env_Black", (0, .592, -.24 + .08 * i), (.5, .003, .006), bev=.001), m.box("Env_Black", (-.24 + .08 * i, .592, 0), (.006, .003, .5), bev=.001)]
    for i in range(18): a, b = m.rng.integers(0, 7, 2); m.rock("Env_Black" if i % 2 else "Env_Paper", (-.24 + .08 * a, .60, -.24 + .08 * b), (.03, .013, .03), n=3)
    for s in (-1, 1): m.lathe(NAT, [(.21, 0), (.20, .40), (.23, .44), (0, .44)], 12, (s * .72, 0, 0), sharp=(2,), wrap=2); m.lathe(CLOTH, [(.21, .44), (.22, .48), (.18, .50), (0, .50)], 12, (s * .72, 0, 0), col=RUST if s > 0 else INDIGO)
@piece(1.8, 1.2, False)
def toys(m):
    m.rock(CLOTH, (-.4, .12, 0), (.12, .12, .12), col=RUST, n=5); m.lathe(NAT, [(.0, 0), (.05, .06), (.06, .1), (.01, .12), (.01, .16)], 8, (.1, 0, -.3), col=OCHRE); c = A(.55, .03, .2); m.add("Env_Paper", [c, c + A(.5, .04, .1), c + A(.42, .05, .62), c + A(-.06, .02, .5)], [(0, 1, 2, 3)], [(0, 0), (1, 0), (1, 1), (0, 1)], None, (.9, .5, .38), out=UP); m.tube(ROPE, [c + A(-.06, 0, .5), A(.1, .02, .5), A(-.2, .02, .35), A(-.5, .02, .55)], [.008] * 4, 4); [m.tube(NAT, [A(-.75 + .09 * i, .02, .3), A(-.6 + .09 * i, .02, -.25)], [.012, .012], 5) for i in range(2)]
@piece(.7, .7)
def street_lamp(m):
    m.box(STONE, (0, .1, 0), (.42, .22, .42), bev=.04); m.box(DARK, (0, 1.05, 0), (.10, 1.8, .10), bev=.015); m.box(DARK, (0, 1.95, 0), (.40, .05, .40), bev=.012); m.box("Env_Shoji", (0, 2.2, 0), (.30, .44, .30), bev=.01); [m.box(DARK, (a * .15, 2.2, b * .15), (.035, .46, .035), bev=.005) for a in (-1, 1) for b in (-1, 1)]; m.lathe("Env_Roof", [(.38, 2.40), (.36, 2.44), (.05, 2.66), (0, 2.67)], 4, (0, 0, 0), flat=True, R=rotY(45))
@piece(1.6, .8)
def washing_spot(m): tub(m, -.35, 0, .38, .3, fill=(.75, .88, .92)); tub(m, .45, .1, .26, .24, fill=(.75, .88, .92)); m.box(NAT, (-.35, .3, -.12), (.26, .5, .03), frame(A(0, -.5, 1)), bev=.006); hang(m, (.25, .30, -.12), (.62, .30, -.12), .26, CREAM, 0, 2, 2); m.rock(CLOTH, (-.35, .28, .1), (.2, .08, .16), col=INDIGO * 1.2, n=5)
@piece(2.2, 1.2)
def broken_cart(m):
    m.at((0, 0, 0), 0); m.box(NAT, (0, .52, 0), (1.5, .07, .9), frame(A(0, 0, 1), nrm(A(.16, 1, 0))), bev=.01); [m.box(NAT, (0, .68, s * .43), (1.5, .28, .04), frame(A(0, 0, 1), nrm(A(.16, 1, 0))), bev=.01) for s in (-1, 1)]; sack(m, (-.2, .74, 0), 80, .9); sack(m, (.35, .66, .1), 100, .8)
    for z, x, lean in ((-.55, -.2, 0), (.62, .95, 1)): t = np.linspace(0, 2 * pi, 21); m.tube(DARK, [A(x + .44 * cos(a), .46 + .44 * sin(a), z) for a in t], [.04] * 21, 6, cap=False); [m.beam(NAT, (x, .46, z), (x + .42 * cos(a), .46 + .42 * sin(a), z), .035, .035) for a in t[::3]]
    m.box("Env_Steel", (1.0, .05, -.4), (.3, .06, .08), bev=.01)

# ---------- shrine ----------
@piece(1.2, .9)
def jizo_shrine(m):
    m.box(STONE, (0, .12, 0), (1.1, .24, .8), bev=.04); [m.box(DARK, (s * .42, .85, .2), (.08, 1.3, .08), bev=.01) for s in (-1, 1)]; [m.box(DARK, (s * .42, .85, -.24), (.08, 1.3, .08), bev=.01) for s in (-1, 1)]; [m.box("Env_Roof", (0, 1.62, s * .27), (1.2, .06, .66), frame(A(0, -s * .5 * s, s)), bev=.01) for s in (-1, 1)]
    for x, k in ((-.2, 1.), (.2, .85)): m.lathe("Env_Granite", [(.14 * k, .24), (.13 * k, .5 * k + .1), (.10 * k, .62 * k + .1), (.05 * k, .66 * k + .1), (.10 * k, .73 * k + .1), (.11 * k, .82 * k + .1), (.06 * k, .92 * k + .1), (0, .94 * k + .1)], 12, (x, 0, .02)); m.lathe(CLOTH, [(.17 * k, .46 * k + .1), (.10 * k, .66 * k + .1)], 12, (x, 0, .02), col=RUST)
    jar(m, .42, .24, -.28, .5, (.8, .85, .85)); basket(m, -.42, -.28, .5, .24, fill=OCHRE, n=4)
@piece(2.6, .6)
def ema_rack(m):
    [m.box(RED, (s * 1.2, .95, 0), (.10, 1.9, .10), bev=.015) for s in (-1, 1)]; [m.box(RED, (0, y, 0), (2.4, .06, .06), bev=.01) for y in (.75, 1.2, 1.65)]; [m.box("Env_Roof", (0, 2.02, s * .2), (2.8, .05, .5), frame(A(0, -.45, s)), bev=.01) for s in (-1, 1)]
    for i in range(27): x, y = -1.0 + .25 * (i % 9) + .03 * m.rng.normal(), (.62, 1.07, 1.52)[i // 9]; m.box(NAT, (x, y, -.05 - .015 * (i % 2)), (.20, .14, .015), frame(A(.06 * m.rng.normal(), 0, 1)), bev=.003, col=A(1.15, 1.0, .8)); m.box("Env_Paper", (x, y, -.063 - .015 * (i % 2)), (.10, .06, .006), bev=.001, col=(RUST, INDIGO, SAGE)[i % 3])
@piece(1.0, 1.0)
def incense_burner(m): m.lathe("Env_Bronze", [(.28, 0), (.30, .06), (.16, .16), (.14, .34), (.36, .55), (.42, .74), (.38, .80), (.34, .74), (0, .70)], 16, sharp=(1, 5, 6)); [m.tube(NAT, [A(.12 * cos(a), .72, .12 * sin(a)), A(.13 * cos(a), .98, .13 * sin(a))], [.008, .006], 4, col=RUST) for a in range(6)]; [m.lathe("Env_Glow", [(.012, .98), (0, 1.0)], 5, (.13 * cos(a), 0, .13 * sin(a))) for a in range(6)]

# ---------- canal ----------
CW = 3.5      # half width between the kerbs
def _bank(m, L, gap=()):
    for s in (-1, 1):
        m.box("Env_Masonry", (0, -.75, s * (CW + .22)), (L, 1.62, .46), bev=.02, uv=.45); n = int(L / 1.0)
        for i in range(n): m.box(STONE, (-L / 2 + (i + .5) * L / n, .09, s * (CW + .24)), (L / n - .03, .20, .54), bev=.035, uv=.4, jitter=.14)
        if s in gap: continue
        for i in range(int(L / 2) + 1): x = -L / 2 + i * 2; m.box(DARK, (min(max(x, -L / 2 + .06), L / 2 - .06), .5, s * (CW + .24)), (.11, .72, .11), bev=.015)
        m.beam(DARK, (-L / 2, .82, s * (CW + .24)), (L / 2, .82, s * (CW + .24)), .08, .07); m.beam(DARK, (-L / 2, .5, s * (CW + .24)), (L / 2, .5, s * (CW + .24)), .05, .05)
    xs = np.linspace(-L / 2, L / 2, 9); zs = np.linspace(-CW, CW, 6); V = [(x, -.55, z) for x in xs for z in zs]; C = [A(.80, .92, .96) * (.78 + .22 * (abs(v[2]) / CW) ** 2 + .05 * sin(v[0] * 2 * pi / L * 2 + v[2])) for v in V]; m.add("Env_Water", V, [(i * 6 + j, i * 6 + j + 1, i * 6 + 7 + j, i * 6 + 6 + j) for i in range(8) for j in range(5)], [(v[0] / 8 + .5, v[2] / 8 + .5) for v in V], np.tile(UP, (len(V), 1)), np.minimum(C, 1))
    for i in range(int(L * 1.2)): x, s = m.rng.uniform(-L / 2, L / 2), m.rng.choice((-1, 1)); tuft(m, A(x, -.56, s * (CW - .08)), .3 + .2 * m.rng.random())
@piece(8.0, 8.0)
def canal_bank(m): _bank(m, 8.0)
@piece(8.0, 8.0)
def canal_dock(m):
    """A gap in the rail with steps down to a landing, where boats unload."""
    _bank(m, 8.0, gap=(1,)); [m.box(STONE, (0, -.05 - .16 * i, CW - .15 - .3 * i), (3.0, .16, .34), bev=.03) for i in range(4)]; m.box(NAT, (0, -.42, CW - 1.7), (3.4, .08, 1.0), bev=.01); [m.tube(DARK, [A(x, -1.2, CW - 2.15), A(x, .35, CW - 2.15)], [.08, .07], 8) for x in (-1.6, 1.6)]
    for s in (-1, 1): m.beam(DARK, (s * 4, .82, CW + .24), (s * 1.7, .82, CW + .24), .08, .07); m.box(DARK, (s * 1.7, .5, CW + .24), (.13, .8, .13), bev=.015)
@piece(1.6, 5.0, False)
def boat_cargo(m):
    t = np.linspace(-1, 1, 13); V, F = [], []
    prof = lambda q: [(-.62 * (1 - abs(q) ** 3) - .05, .28 + .28 * q ** 4), (-.45 * (1 - abs(q) ** 3) - .03, -.12 + .25 * q ** 4), (.45 * (1 - abs(q) ** 3) + .03, -.12 + .25 * q ** 4), (.62 * (1 - abs(q) ** 3) + .05, .28 + .28 * q ** 4)]
    for off, fl in ((0, 1), (.05, -1)):
        V = np.array([(x * (1 - off), y + off, q * 2.4 * (1 - off * .4)) for q in t for x, y in prof(q)])
        for j in range(3): P = np.vstack([V[4 * i + j:4 * i + j + 2] for i in range(13)]); hint = A((-1, 0, 1)[j], (-.2, -1, -.2)[j], 0) * fl; m.add(DARK if fl > 0 else NAT, P, [(2 * i, 2 * i + 1, 2 * i + 3, 2 * i + 2) for i in range(12)], [(p[2] * .5, p[1] + p[0]) for p in P], None, out=hint)
    for s in (0, 3): m.tube(DARK, [A(prof(q)[s][0], prof(q)[s][1] + .01, q * 2.4) for q in t], [.04] * 13, 6)
    for z in (-1.3, 1.3): m.box(NAT, (0, .18, z), (1.05, .05, .24), bev=.01)
    crate(m, -.15, -.3, .6, .36, .5, -.05, 6, fill=(.9, .55, .25)); barrel(m, .2, .55, .7, -.05); sack(m, (-.2, .1, .75), 20, .8); m.tube(NAT, [A(.45, .3, -1.9), A(.62, .5, 1.9)], [.025, .02], 6)
def _bridge(m, w, L=8.6, red=True):
    mat = "Env_Vermilion" if red else DARK
    for i in range(int(L / .34)): z = -L / 2 + (i + .5) * .34; m.box(NAT, (0, .03, z), (w, .10, .32), bev=.012, uv=.8, jitter=.14)
    for s in (-1, 1):
        z = np.linspace(-L / 2, L / 2, 13); arch = lambda q: .95 + .42 * (1 - (2 * q / L) ** 2); m.tube(mat, [A(s * (w / 2 - .06), arch(q), q) for q in z], [.065] * 13, 8); m.tube(mat, [A(s * (w / 2 - .06), arch(q) - .42, q) for q in z], [.04] * 13, 6); m.beam(DARK, (s * w * .38, -.14, -L / 2), (s * w * .38, -.14, L / 2), .2, .24)
        for i, q in enumerate(z[::2]): m.box(mat, (s * (w / 2 - .06), arch(q) / 2, q), (.11, arch(q), .11), bev=.015); i in (0, 6) and (m.box(mat, (s * (w / 2 - .06), .72, q), (.2, 1.44, .2), bev=.02), m.lathe("Env_Bronze", [(.10, 1.42), (.13, 1.50), (.09, 1.60), (.05, 1.68), (0, 1.74)], 10, (s * (w / 2 - .06), 0, q)))
        [m.tube(DARK, [A(s * w * .38, -1.5, q), A(s * w * .38, -.1, q)], [.12, .11], 8) for q in (-1.6, 1.6)]
@piece(7.2, 8.6, False)
def bridge_wide(m): _bridge(m, 7.2)
@piece(4.0, 8.6, False)
def bridge_narrow(m): _bridge(m, 4.0, red=False)
@piece(2.0, 8.4)
def water_gate(m):
    """Where the canal passes under the town wall."""
    m.box("Env_Masonry", (0, .9, 0), (1.6, 1.4, 8.4), bev=.04, uv=.45); [m.box("Env_Masonry", (0, -.5, s * 3.7), (1.6, 1.8, 1.0), bev=.03, uv=.45) for s in (-1, 1)]; m.box(STONE, (0, 1.66, 0), (1.9, .2, 8.7), bev=.04); [m.tube("Env_Black", [A(s * .5, -1.3, -3 + .5 * i), A(s * .5, .3, -3 + .5 * i)], [.035, .035], 6) for i in range(13) for s in (-1, 1)]; m.box("Env_Black", (0, -.3, 0), (.3, 1.2, 6.4), bev=.01, col=(.5, .5, .5))

# ---------- the painted ground, from the plan ----------
@piece(0, 0, False)
def city_floor(m):
    import town_plan as tp
    R = 114.; zs = sorted(set(np.round(np.concatenate([np.arange(-R, R + .1, 2.0), [tp.CANAL - CW - .4, tp.CANAL + CW + .4]]), 3))); xs = np.arange(-R, R + .1, 2.0); zs = np.array([z for z in zs if not (tp.CANAL - CW - .4 < z < tp.CANAL + CW + .4)]); X, Z = np.meshgrid(xs, zs); r = np.hypot(X, Z)
    green = np.clip(.10 + .10 * np.sin(X * .15) * np.cos(Z * .13), 0, 1)
    for x0, x1, z0, z1, g in tp.GREEN: green = np.maximum(green, g * np.clip(np.minimum(np.minimum(X - x0, x1 - X), np.minimum(Z - z0, z1 - Z)) / 1.5 + .6, 0, 1))
    for s in tp.STREETS: d = tp.street_distance(s, X, Z); green = np.where(d < s[4] + .8, .05, green)
    green = np.where(r > 90, np.clip((r - 89.5) / 8, .45, 1), green); shade_ = 1 - .25 * np.clip((r - 96) / 16, 0, 1); k = len(xs); V = np.stack([X, 0 * X, Z], -1).reshape(-1, 3); cx, cz = (X[:-1, :-1] + X[1:, 1:]) / 2, (Z[:-1, :-1] + Z[1:, 1:]) / 2; hole = (np.abs(cz - tp.CANAL) < CW + .3) & (np.abs(cx) < tp.CANAL_END); keep = (np.hypot(cx, cz) < R) & ~hole
    F = [(j * k + i, j * k + i + 1, j * k + k + i + 1, j * k + k + i) for j in range(len(zs) - 1) for i in range(k - 1) if keep[j, i]]; used = np.unique(np.array(F)); new = np.full(len(V), -1); new[used] = np.arange(len(used)); V2 = V[used]; m.add("Env_Paving", V2, [tuple(new[list(f)]) for f in F], V2[:, [0, 2]] / 4, np.tile(UP, (len(V2), 1)), np.repeat(shade_.reshape(-1, 1)[used], 3, 1), green.ravel()[used])
    for i, s in enumerate(tp.STREETS):
        axis, c, a, b, hw = s; y = .034 - .002 * (axis == "x") - .0006 * (i % 3)
        for q0, q1 in tp.street_spans(s):
            n = max(2, int((q1 - q0) / 2.4)); L = np.linspace(q0, q1, n + 1); o = A(-1, -.55, 0, .55, 1) * hw; V = [((c + e, y, l) if axis == "z" else (l, y, c + e)) for l in L for e in o]; m.add("Env_Slab", V, [(j * 5 + e, j * 5 + e + 1, j * 5 + 6 + e, j * 5 + 5 + e) for j in range(n) for e in range(4)], [((v[0] / 3.4 + .5, v[2] / 3.4) if axis == "z" else (v[2] / 3.4 + .5, v[0] / 3.4)) for v in V], np.tile(UP, (len(V), 1)), W=[.26 if abs(e) == hw else .06 if e else 0. for l in L for e in o])
            l = q0
            while l < q1 - .5:
                d = min(2.0 + m.rng.random() * 1.2, q1 - l); mid = l + d / 2
                for e in (-1, 1):
                    p = (c + e * (hw + .13), mid) if axis == "z" else (mid, c + e * (hw + .13))
                    if math.hypot(*p) > 13 and not tp.on_street(*p, skip=i) and m.rng.random() > .07: m.box(STONE, (p[0], .02 + .02 * m.rng.random(), p[1]), (.25, .15, d - .05) if axis == "z" else (d - .05, .15, .25), rotY(m.rng.normal() * .5), bev=.03, uv=.4, jitter=.12)
                l += d
    RR = 6.05; uv = lambda p: (p[0] / 12 + .5, p[2] / 12 + .5); disc(m, "Env_Medallion", [.01, 3, 5, RR - .08], 96, .06, uv, lambda r: 1, lambda p, r: .12 if r > 5.5 else 0); V = [polar(q, j * 360 / 96, y) for q, y in ((RR - .08, .06), (RR, 0)) for j in range(96)]; m.add("Env_Medallion", V, [(j, (j + 1) % 96, 96 + (j + 1) % 96, 96 + j) for j in range(96)], [uv(p * .985) for p in V], None, (.8, .8, .8), out=lambda p: p * A(1, 0, 1) + UP)

if __name__ == "__main__":
    for i, (n, f) in enumerate(MAKE.items()):
        if "--" in sys.argv and n not in sys.argv[sys.argv.index("--") + 1:]: continue
        m = Module(n, 300 + i); f(m); m.at(); m.export(); print("built", n, flush=True)
