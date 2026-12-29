"""Models the hero, the greatsword and the training dummy, one FBX per animated pivot.

Run:  /Applications/Blender.app/Contents/MacOS/Blender -b --factory-startup --python ArtSource/build_characters.py
Each hero part is authored around the pivot PlayerController3D rotates, so the code-driven animation needs no changes.
"""
import os, sys
sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
import build_environment as env
from build_environment import *
env.OUT = os.path.join(ROOT, "Assets/Art/Characters/Models"); os.makedirs(env.OUT, exist_ok=True)
TUNIC, CRIMSON, HAIR, SKIN, PANTS, LEATHER, WRAP, STEEL, EDGE, BRASS, RUNE, EYE = ("Hero_" + n for n in ("Tunic", "Scarf", "Hair", "Skin", "Pants", "Leather", "Wrap", "Steel", "Edge", "Bronze", "Rune", "Eye"))

def loft(m, mat, rings, segs=20, uv=1.2, arc=(0, 360), folds=0, k=5, sq=1., cols=None):
    """Smooth skin through ellipses [(y, rx, rz, cx, cz)]. folds: cloth gathers; sq < 1 squares the section off; arc leaves an opening."""
    R = np.array([tuple(r) + (0, 0)[:5 - len(r)] for r in rings], float); n = len(R); th = np.radians(np.linspace(arc[0], arc[1], segs + 1)); full = arc[1] - arc[0] >= 360; ph = m.rng.random() * 6
    f = 1 + folds * np.sin(k * th[None] + ph + 1.3 * np.sin(np.arange(n)[:, None] * .7)) * np.linspace(.3, 1, n)[:, None]
    pw = lambda a: np.sign(a) * np.abs(a) ** sq
    P = np.stack([R[:, 3:4] + R[:, 1:2] * pw(np.sin(th)) * f, np.repeat(R[:, :1], segs + 1, 1), R[:, 4:5] + R[:, 2:3] * pw(np.cos(th)) * f], -1)
    dt = np.gradient(P, axis=1)
    if full: dt[:, 0] = dt[:, -1] = P[:, 1] - P[:, -2]
    N = np.cross(np.gradient(P, axis=0), dt); o = P - np.stack([R[:, 3], R[:, 0], R[:, 4]], -1)[:, None]; N = nrm(N)
    if (N * o).sum() < 0: N = -N
    L = np.concatenate([[0], np.cumsum(np.linalg.norm(np.diff(P[:, 0], axis=0), axis=1))]); c = np.ones(n) if cols is None else np.interp(np.linspace(0, 1, n), np.linspace(0, 1, len(cols)), cols); w = segs + 1
    m.add(mat, P.reshape(-1, 3), [(i * w + j, i * w + j + 1, i * w + w + j + 1, i * w + w + j) for i in range(n - 1) for j in range(segs)], [(j / segs * R[:, 1].max() * 6.28 * uv, L[i] * uv) for i in range(n) for j in range(w)], N.reshape(-1, 3), np.repeat(c, w)[:, None] * np.ones(3))
def ribbon(m, mat, P, W, Nn, t=.012, uv=1.5, cols=None):
    """Flat strap or cloth strip along P, facing Nn."""
    P = np.asarray(P, float); n = len(P); T = nrm(np.gradient(P, axis=0)); Nn = nrm(np.broadcast_to(np.asarray(Nn, float), P.shape)); S = nrm(np.cross(T, Nn)); W = np.broadcast_to(np.asarray(W, float), (n,))[:, None]; L = np.concatenate([[0], np.cumsum(np.linalg.norm(np.diff(P, axis=0), axis=1))]); c = np.ones(n) if cols is None else np.interp(np.linspace(0, 1, n), np.linspace(0, 1, len(cols)), cols)
    a, b = P - S * W, P + S * W
    for q0, q1, d in ((a + Nn * t, b + Nn * t, Nn), (a - Nn * t, b - Nn * t, -Nn), (a + Nn * t, a - Nn * t, -S), (b + Nn * t, b - Nn * t, S)):
        m.add(mat, np.stack([q0, q1], 1).reshape(-1, 3), [(2 * i, 2 * i + 1, 2 * i + 3, 2 * i + 2) for i in range(n - 1)], [(x, l * uv) for l in L for x in (0, .3)], np.repeat(nrm(d), 2, 0), np.repeat(c, 2)[:, None] * np.ones(3))
    m.add(mat, [a[-1] + Nn[-1] * t, b[-1] + Nn[-1] * t, b[-1] - Nn[-1] * t, a[-1] - Nn[-1] * t], [(0, 1, 2, 3)], [(0, 0)] * 4, None, c[-1], out=T[-1])
def band(m, mat, y, rx, rz, r, cx=0, cz=0, tilt=0, n=20): m.tube(mat, [A(cx + rx * sin(a), y + tilt * sin(a), cz + rz * cos(a)) for a in np.linspace(0, 2 * pi, n + 1)], [r] * (n + 1), 6, cap=False)
def lock(m, p, d, L, r, droop=.5, mat=HAIR, col=1.):
    """One spike of hair: thick root, sharp tip, curving under its own weight."""
    p, d = A(*p), nrm(A(*d)); t = np.linspace(0, 1, 6); m.tube(mat, [p + d * L * k - UP * droop * L * k * k for k in t], r * (1 - t ** 1.5) + .001, 6, col=np.outer(np.linspace(.7, 1.25, 6), np.ones(3)) * col, cap=False)

BODY = np.array([(-.28, .205, .150), (-.16, .198, .142), (-.04, .216, .152), (.08, .252, .170), (.19, .280, .178), (.27, .262, .160), (.33, .175, .125), (.37, .085, .085)])
def on(y, deg, off=.0):
    rx, rz = (np.interp(y, BODY[:, 0], BODY[:, k]) + off for k in (1, 2)); a = radians(deg); return A(rx * sin(a), y, rz * cos(a)), nrm(A(sin(a) / rx, 0, cos(a) / rz))
def wrap(m, mat, y0, y1, a0, a1, w, off, n=16, t=.010, cols=None): q = [on(y0 + (y1 - y0) * k, a0 + (a1 - a0) * k, off) for k in np.linspace(0, 1, n)]; ribbon(m, mat, [p for p, _ in q], w, [d for _, d in q], t, cols=cols)

def torso():
    m = Module("Hero_Torso", 81); loft(m, TUNIC, BODY, 28, folds=.012, k=7, cols=(.75, 1, 1, 1))
    loft(m, TUNIC, [(-.20, .216, .162), (-.26, .272, .196), (-.33, .318, .226), (-.42, .350, .258), (-.50, .366, .284)], 40, arc=(24, 336), folds=.022, k=11, cols=(.7, .95, 1.1)); a = np.radians(np.linspace(24, 336, 40)); m.tube(CRIMSON, [A(.366 * sin(q), -.50, .284 * cos(q)) for q in a], [.011] * 40, 6)      # coat skirt, open at the front
    for s in (-1, 1): wrap(m, CRIMSON, .345, -.13, s * 62, -s * 9, .034, .010 + .008 * (s > 0), t=.012)
    loft(m, LEATHER, [(-.255, .222, .168), (-.25, .230, .176), (-.13, .222, .166), (-.125, .212, .156)], 28, cols=(.8, 1.1)); band(m, CRIMSON, -.165, .228, .174, .013); band(m, CRIMSON, -.205, .234, .180, .013)
    m.box(BRASS, (0, -.19, .178), (.12, .10, .035), bev=.014); m.box(TUNIC, (0, -.19, .197), (.07, .052, .012), bev=.005)
    for s in (-1, 1): ribbon(m, CRIMSON, [A(.10 + s * .03 + .02 * s * k, -.20 - .26 * k, .175 + .075 * k) for k in np.linspace(0, 1, 7)], .020, (0, .2, 1), .006)      # sash knot tails
    wrap(m, LEATHER, .31, -.12, 52, -66, .026, .020, cols=(1.1, .9)); wrap(m, LEATHER, .31, -.12, 128, 246, .026, .020, cols=(1.1, .9)); p, d = on(.13, 172, .034); m.lathe(BRASS, [(.045, 0), (.045, .012), (.028, .022), (0, .024)], 14, p, R=frame(UP, d)[:, [0, 1, 2]], sharp=(1,))
    for i, s in ((0, 1), (1, -1)):       # pouches on the belt
        q, d = on(-.21, 118 * s, .045); R = frame(d); m.box(LEATHER, q, (.105, .11, .06), R, bev=.02); m.box(LEATHER, q + d * .012 + UP * .034, (.115, .05, .06), R, bev=.018, col=(.8, .8, .8)); m.box(BRASS, q + d * .046 + UP * .012, (.02, .024, .012), R, bev=.004)
    P = lambda k, u, v: A(-(.205 + .084 * k ** .9 + .105 * v), .425 - .060 * k - .062 * v - .125 * u * u, (.165 + .012 * k) * u)
    for k in range(4):                   # layered shoulder guard
        us, vs = np.linspace(-1, 1, 11), np.linspace(0, 1, 4); V = [P(k, u, v) for u in us for v in vs]; m.add(STEEL, V, [(i * 4 + j, i * 4 + j + 1, i * 4 + j + 5, i * 4 + j + 4) for i in range(10) for j in range(3)], [(u * .3, v * .2 + k * .3) for u in us for v in vs], None, [(.62 + .5 * v,) * 3 for _ in us for v in vs], out=(-1, 1, 0)); m.tube(BRASS, [P(k, u, 1) for u in us], [.009] * 11, 6)
        for u in (-.72, .72): q = P(k, u, .62); m.lathe(BRASS, [(.013, 0), (.009, .01), (0, .013)], 8, q, R=frame(UP, nrm(A(-1, .9, 0)))[:, [0, 1, 2]])
    ribbon(m, CRIMSON, [P(0, 0, 0) + A(.04, .012, 0), P(0, 0, .5) + A(-.004, .012, 0), P(0, 0, 1) + A(-.012, .004, 0)], .022, (-.7, 1, 0), .006)
    t = np.linspace(pi, 3 * pi + .25, 31)       # scarf wound twice round the neck
    for y, r, k, ph in ((.330, .158, .058, 0), (.385, .132, .048, 1.7)): m.tube(CRIMSON, [A(r * sin(a), y + .022 * sin(a + ph) - .018 * cos(a), r * .92 * cos(a) - .005) for a in t], [k * (1 + .14 * sin(3 * a + ph)) for a in t], 11, cap=False, col=(.9 + .1 * (ph > 0),) * 3)
    m.export()

def head():
    m = Module("Hero_Head", 82); rng = m.rng; loft(m, SKIN, [(-.30, .072, .072, 0, -.02), (-.13, .066, .070, 0, -.015)], 14, cols=(.6, .75))
    F = [(-.178, .012, .012, 0, .062), (-.170, .050, .046, 0, .052), (-.135, .090, .088, 0, .034), (-.075, .124, .132, 0, .014), (0, .144, .154, 0, .004), (.07, .150, .160, 0, 0), (.13, .132, .142, 0, -.005), (.18, .08, .09, 0, -.01), (.20, .01, .01, 0, -.01)]
    loft(m, SKIN, F, 26, cols=(.86, .95, 1, 1)); face = lambda x, y, o=.004: A(x, y, np.interp(y, [f[0] for f in F], [f[4] for f in F]) + np.interp(y, [f[0] for f in F], [f[2] for f in F]) * math.sqrt(max(0, 1 - (x / np.interp(y, [f[0] for f in F], [f[1] for f in F])) ** 2)) + o)
    m.tube(SKIN, [face(0, .012, -.006), face(0, -.02, .006), face(0, -.05, .014), face(0, -.062, -.004)], [.008, .012, .017, .008], 8, col=(.97, .93, .92))
    for s in (-1, 1):
        def dab(mat, x, y, w, h, o, rot=0, col=(1, 1, 1)):
            c = face(s * x, y, o); n = nrm(A(s * x * 1.5, 0, .15)); R = frame(n); q = radians(rot) * s; Q = np.array([[cos(q), -sin(q), 0], [sin(q), cos(q), 0], [0, 0, 1]]); m.box(mat, c, (w, h, .006), R @ Q, bev=.0025, col=col, jitter=0)
        dab(WRAP, .056, -.004, .050, .022, .001); dab(EYE, .053, -.004, .021, .025, .004); dab(EYE, .057, .009, .058, .008, .005, 8); dab(HAIR, .058, .030, .066, .015, .005, 16)
        m.tube(SKIN, [A(s * .138, .035, -.01), A(s * .160, .03, -.022), A(s * .162, -.005, -.022), A(s * .142, -.04, -.006)], [.014, .017, .016, .010], 7, col=(.95, .86, .84))
    dabc = face(0, -.108, .002); m.box(EYE, dabc, (.044, .006, .006), bev=.002, col=(1.5, 1.1, 1))
    m.box(SKIN, face(.082, -.045, .002), (.006, .05, .006), rotY(35), bev=.002, col=(.78, .55, .5))      # old scar
    loft(m, HAIR, [(-.13, .100, .075, 0, -.070), (-.07, .142, .125, 0, -.045), (.02, .162, .150, 0, -.028), (.09, .168, .172, 0, -.014), (.155, .146, .152, 0, -.014), (.205, .09, .10, 0, -.02), (.225, .01, .01, 0, -.02)], 26, cols=(.6, .8, 1.1, 1.25))
    for y, r, n, L in ((-.08, .13, 9, .13), (-.01, .155, 11, .15), (.07, .165, 11, .15), (.14, .135, 9, .14)):
        for i in range(n): a = radians(72 + 216 * (i + rng.random() * .6) / n); d = A(sin(a), -.35 + 2.2 * y, cos(a) - .35); lock(m, (r * sin(a) * .92, y, r * cos(a) * .92 - .03), d, L * (.8 + .5 * rng.random()), .034, .55, col=.85 + .3 * rng.random())
    for x, L in ((-.12, .15), (-.075, .13), (-.03, .11), (.02, .14), (.07, .12), (.115, .15)): lock(m, (x, .125, .115 - abs(x) * .5), (x * 2.2 + .25 * rng.normal() * .3, .05, 1 - abs(x) * 4), L, .028, 1.25, col=1.1)
    for s in (-1, 1): lock(m, (s * .145, .07, .05), (s * .35, -.6, .35), .16, .026, .5)
    m.tube(CRIMSON, [A(0, .19, -.115), A(0, .235, -.150)], [.034, .032], 10, lump=.05)                    # topknot tied with scarf cloth
    for i in range(11): a = i * 2 * pi / 11; lock(m, (.016 * cos(a), .23, -.145 + .016 * sin(a)), (.55 * cos(a), .95, -.55 + .45 * sin(a)), .19 + .09 * rng.random(), .024, .75, col=.9 + .35 * rng.random())
    for s in (-1, 1): ribbon(m, CRIMSON, [A(s * .02, .21, -.155), A(s * .06, .19, -.20), A(s * .085, .12, -.225), A(s * .08, .06, -.23)], [.012, .016, .018, .014], (0, .3, -1), .004)
    m.export()

def arm(name, s):
    m = Module(name, 83 + s); loft(m, TUNIC, [(.085, .02, .02, s * -.03), (.07, .075, .085, s * -.025), (.02, .105, .115, s * -.01), (-.08, .102, .112), (-.19, .114, .122)], 18, folds=.03, k=5, cols=(1.1, 1, .85)); band(m, CRIMSON, -.19, .116, .124, .010)
    loft(m, TUNIC, [(-.19, .110, .118), (-.12, .07, .075)], 18, cols=(.45, .3)); z = lambda y: .055 * max(0, (-y - .26)) / .3
    loft(m, SKIN, [(y, a, b, 0, z(y)) for y, a, b in ((-.10, .066, .070), (-.19, .068, .072), (-.27, .058, .064), (-.33, .058, .062))], 14, cols=(1, .95, .8))
    loft(m, WRAP, [(y, a, b, 0, z(y)) for y, a, b in ((-.27, .062, .068), (-.29, .066, .072), (-.35, .064, .070))], 14)
    loft(m, LEATHER, [(y, a, b, 0, z(y)) for y, a, b in ((-.325, .060, .064), (-.33, .076, .080), (-.40, .076, .080), (-.50, .058, .062), (-.505, .048, .052))], 16, cols=(.85, 1.15))
    for y, r in ((-.345, .080), (-.485, .064)): band(m, BRASS, y, r, r + .004, .007, cz=z(y))
    m.box(STEEL, (s * .070, -.415, z(-.415)), (.022, .12, .082), bev=.01)
    for y in (-.51, -.53): band(m, WRAP, y, .046, .050, .011, cz=z(y))
    c = z(-.58); loft(m, SKIN, [(-.52, .036, .040, 0, c), (-.555, .040, .052, 0, c), (-.60, .038, .054, 0, c + .004), (-.635, .030, .046, 0, c + .006)], 14, sq=.8)
    for i in range(4): zz = c + .040 - i * .026; m.tube(SKIN, [A(s * .012, -.615, zz), A(s * .010, -.660, zz), A(-s * .018, -.682, zz), A(-s * .040, -.660, zz), A(-s * .036, -.630, zz)], [.016, .0165, .0155, .0145, .011], 7, col=(.96, .92, .9))
    m.tube(SKIN, [A(-s * .012, -.565, c + .045), A(-s * .03, -.605, c + .062), A(-s * .040, -.640, c + .048)], [.018, .017, .012], 7); m.export()

def leg(name, s):
    m = Module(name, 86 + s); loft(m, PANTS, [(.06, .07, .09), (0, .108, .128), (-.12, .130, .150, s * .006), (-.27, .150, .168, s * .016), (-.40, .150, .166, s * .016), (-.49, .125, .140, s * .008), (-.545, .088, .100)], 24, folds=.055, k=6, cols=(.72, .95, 1.05, .8))
    loft(m, WRAP, [(-.52, .080, .090), (-.62, .079, .090), (-.72, .068, .078)], 16, cols=(.75, 1))
    for i in range(6): y = -.545 - i * .03; band(m, WRAP, y, .083 - .0018 * i, .093 - .002 * i, .010, tilt=.012 * (-1) ** i)
    for y in (-.56, -.655): band(m, CRIMSON, y, .092 - .06 * (-.56 - y), .102 - .06 * (-.56 - y), .008)
    ribbon(m, STEEL, [A(0, y, .098 + .012 * sin((y + .72) * 14)) for y in np.linspace(-.52, -.72, 7)], [.034, .05, .054, .052, .046, .038, .024], (0, 0, 1), .009, cols=(1.2, .8))
    loft(m, LEATHER, [(-.70, .082, .092), (-.71, .086, .096), (-.78, .074, .086, 0, .006), (-.82, .070, .110, 0, .030), (-.86, .074, .142, 0, .052)], 18, cols=(1.1, .85)); loft(m, HAIR, [(-.845, .076, .144, 0, .052), (-.85, .083, .152, 0, .054), (-.88, .081, .150, 0, .054), (-.881, .01, .02, 0, .054)], 18, sq=.85); band(m, BRASS, -.755, .081, .093, .007, cz=.004); m.export()

def scarf():
    k = np.linspace(0, 1, 9); m = Module("Hero_Scarf1", 91); ribbon(m, CRIMSON, [A(0, -.54 * q, -.17 * q - .035 * sin(q * pi)) for q in k], .075 + .035 * k, (0, .25, -1), .010, cols=(.8, 1.05)); ribbon(m, CRIMSON, [A(.05, .01 - .40 * q, .012 - .10 * q) for q in k], .055 + .02 * k, (.1, .25, -1), .008, cols=(.6, .85)); m.export()
    m = Module("Hero_Scarf2", 92); ribbon(m, CRIMSON, [A(0, .03 - .27 * q, -.08 * q - .02 * sin(q * pi)) for q in k], .110 - .008 * k, (0, .25, -1), .010, cols=(1.05, 1))
    for s, L in ((-1, .30), (1, .22)): ribbon(m, CRIMSON, [A(s * (.050 + .018 * q), -.235 - L * q, -.08 - .07 * q + .015 * s * sin(q * 3)) for q in k], .050 * (1 - .85 * k ** 2.2), (0, .25, -1), .009, cols=(1, .85))
    m.export()

def sword():
    """Hilt at the origin, blade up +Y to 2.75, matching BladeTrailTip."""
    m = Module("Hero_Sword", 93); rng = m.rng; ys = np.concatenate([[.34, .42, .50], np.linspace(.58, 2.28, 20), [2.42, 2.55, 2.66, 2.75]]); w = np.interp(ys, [.34, .42, .50, .58, 2.28, 2.42, 2.55, 2.66, 2.75], [.135, .135, .175, .232, .250, .222, .160, .085, .004]); T = np.interp(ys, [.34, 2.2, 2.75], [.046, .034, .006]); nick = np.zeros((2, len(ys)))
    for sd, i, k in ((0, 7, .016), (1, 11, .020), (0, 15, .012), (1, 18, .014), (1, 5, .010)): nick[sd, i] = k      # battle damage on the edges
    f = np.minimum(.058, w * .4)
    for sz in (-1, 1):
        for sx in (-1, 1):
            e = w - nick[(sx + 1) // 2]; b = w * .70
            for mat, x0, x1, z0, z1, c in ((STEEL, 0 * f, f * .8, T * .45, T * .45, .62), (STEEL, f * .8, f, T * .45, T, .5), (STEEL, f, b, T, T * .92, 1.), (EDGE, b, e, T * .92, 0 * T + .002, 1.)):
                V = np.stack([np.stack([sx * x0, ys, sz * z0], -1), np.stack([sx * x1, ys, sz * z1], -1)], 1).reshape(-1, 3); q = np.repeat(c * (.78 + .22 * np.clip((ys - .3) / .9, 0, 1)) * (.95 + .1 * rng.random(len(ys))), 2)
                m.add(mat, V, [(2 * i, 2 * i + 1, 2 * i + 3, 2 * i + 2) for i in range(len(ys) - 1)], [(v[0] * 1.2, v[1] * .8) for v in V], None, q[:, None] * np.ones(3), out=(sx * (.6 if mat == EDGE else 0), 0, sz))
        for i in range(9): y = .74 + i * .165; h = .046 if i % 2 else .062; tz = np.interp(y, ys, T) * .45 + .002; m.add(RUNE, [(0, y + h, sz * tz), (.017, y, sz * tz), (0, y - h, sz * tz), (-.017, y, sz * tz)], [(0, 1, 2, 3)], [(.5, .5)] * 4, None, out=(0, 0, sz))
    m.box(BRASS, (0, .345, 0), (.30, .055, .115), bev=.016)
    for s in (-1, 1): m.tube(STEEL, [A(0, .27, 0), A(s * .13, .268, 0), A(s * .24, .282, 0), A(s * .325, .335, 0)], [.050, .046, .042, .050], 8, col=(.95, .95, .95)); m.lathe(BRASS, [(.054, 0), (.058, .012), (.03, .035), (0, .042)], 10, (s * .318, .33, 0), R=np.array([[cos(-s * .85), -sin(-s * .85), 0], [sin(-s * .85), cos(-s * .85), 0], [0, 0, 1]]))
    m.box(STEEL, (0, .27, 0), (.17, .115, .135), bev=.03)
    for sz in (-1, 1): m.lathe(BRASS, [(.045, 0), (.045, .010), (.03, .018), (0, .02)], 6, (0, .27, sz * .066), R=np.array([[1, 0, 0], [0, 0, 1], [0, sz, 0]], float), sharp=(1,))
    m.tube(LEATHER, [A(0, y, 0) for y in np.linspace(-.27, .22, 26)], [.034 + .0055 * (i % 2) for i in range(26)], 12, col=(1.05, 1.05, 1.05)); a = np.linspace(0, 9 * 2 * pi, 100); m.tube(CRIMSON, [A(.040 * sin(q), -.25 + .45 * i / 99, .040 * cos(q)) for i, q in enumerate(a)], [.0055] * 100, 5)
    for y in (-.265, .20): m.lathe(BRASS, [(.036, -.018), (.050, -.012), (.050, .012), (.036, .018)], 14, (0, y, 0), sharp=(1, 2))
    t = np.linspace(0, 2 * pi, 17); m.tube(STEEL, [A(.052 * sin(q), -.335 + .052 * cos(q), 0) for q in t], [.019] * 17, 8, cap=False)
    for s in (-1, 1): ribbon(m, CRIMSON, [A(s * .012 * q * 2, -.385 - .20 * q, s * .02 * q) for q in np.linspace(0, 1, 6)], .017, (s * .3, 0, 1), .004, cols=(1, .8))
    m.export()

def dummy():
    """Straw training dummy. Body pivots at the ground, matching TrainingDummy3D's wobble pivot."""
    m = Module("Dummy_Base", 71); m.box(DARK, (0, .10, 0), (1.35, .16, .2), rotY(45), bev=.03); m.box(DARK, (0, .11, 0), (1.35, .16, .2), rotY(-45), bev=.03); m.lathe(DARK, [(.17, .16), (.15, .32)], 10); [m.rock("Env_Rock", polar(.42, a, .1), (.16, .12, .15)) for a in (10, 95, 200, 280)]; m.export()
    m = Module("Dummy_Body", 72); rng = m.rng; ring = lambda y, r, k=.022, c=(0, 0): m.tube("Env_Rope", [A(c[0] + r * cos(a), y + .01 * sin(3 * a), c[1] + r * sin(a)) for a in np.linspace(0, 2 * pi, 17)], [k] * 17, 6, cap=False, uv=3)
    m.lathe(NAT, [(.085, .1), (.08, 2.1)], 10); m.lathe("Env_Straw", [(.20, .98), (.27, 1.05), (.235, 1.14), (.29, 1.28), (.30, 1.48), (.255, 1.60), (.27, 1.70), (.16, 1.80), (.09, 1.84)], 18, wrap=2, uv=1.0)
    for y, r in ((1.13, .245), (1.17, .25), (1.59, .265), (1.62, .265)): ring(y, r)
    for i in range(16): a = i * 22.5 + rng.normal() * 5; d = polar(1, a); r = np.cross(UP, d); p = d * .21; L = .30 + .12 * rng.random(); m.add("Env_StrawCard", [p + UP * 1.05 - r * .16, p + UP * 1.05 + r * .16, p + d * .10 + r * .2 + UP * (1.05 - L), p + d * .10 - r * .2 + UP * (1.05 - L)], [(0, 1, 2, 3)], [(0, 0), (1, 0), (1, 1), (0, 1)], np.tile(d, (4, 1)))
    m.lathe("Env_Burlap", [(.07, 1.84), (.10, 1.88), (.19, 1.98), (.215, 2.12), (.185, 2.26), (.09, 2.34), (.05, 2.36), (.09, 2.44), (0, 2.42)], 16, uv=1.3); ring(1.86, .10); ring(2.355, .065, .016)
    m.tube(NAT, [A(-.88, 1.52, 0), A(0, 1.55, 0), A(.88, 1.51, 0)], [.05, .058, .05], 9, uwrap=1)
    for sx in (-1, 1):
        for i in range(6): x = sx * (.60 + i * .035); m.tube("Env_Rope", [A(x, 1.525 + .062 * cos(a), .062 * sin(a)) for a in np.linspace(0, 2 * pi, 11)], [.018] * 11, 5, cap=False, uv=3)
    Rf = np.array([[1, 0, 0], [0, 0, 1], [0, -1, 0]], float); c = A(0, 1.40, -.285)
    for r, d, mat, col in ((.235, .0, NAT, (1, 1, 1)), (.205, .012, "Env_Cloth", FLAGS[0]), (.135, .018, "Env_Cloth", FLAGS[3]), (.065, .024, "Env_Cloth", FLAGS[0])): m.lathe(mat, [(r, 0), (r, .03 + d), (0, .031 + d)], 20, c, R=Rf, sharp=(1,), col=col)
    m.export()

PARTS = {"torso": torso, "head": head, "arms": lambda: (arm("Hero_ArmL", -1), arm("Hero_ArmR", 1)), "legs": lambda: (leg("Hero_LegL", -1), leg("Hero_LegR", 1)), "scarf": scarf, "sword": sword, "dummy": dummy}
if __name__ == "__main__":
    for key in (sys.argv[sys.argv.index("--") + 1:] if "--" in sys.argv else PARTS): PARTS[key]()
