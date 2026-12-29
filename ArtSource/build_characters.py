"""Models the hero, the greatsword and the training dummy, one FBX per animated pivot.

Run:  /Applications/Blender.app/Contents/MacOS/Blender -b --factory-startup --python ArtSource/build_characters.py
Each hero part is authored around the pivot PlayerController3D rotates, so the code-driven animation needs no changes.
"""
import os, sys
sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
import build_environment as env
from build_environment import *
env.OUT = os.path.join(ROOT, "Assets/Art/Characters/Models"); os.makedirs(env.OUT, exist_ok=True)
TUNIC, CRIMSON, HAIR, SKIN, PANTS, LEATHER, WRAP, STEEL, BRASS, RUNE = ("Hero_" + n for n in ("Tunic", "Scarf", "Hair", "Skin", "Pants", "Leather", "Wrap", "Steel", "Bronze", "Rune"))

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

HAORI, LINING, FACE, BLADE = ("Hero_" + n for n in ("Haori", "Lining", "Face", "Blade"))
def tab(y, keys, vals): return np.interp(y, keys, vals)
def smooth(keys, vals, n):
    """n samples along a soft curve through the keys (Catmull-Rom, monotone parameter)."""
    k = np.asarray(keys, float); v = np.asarray(vals, float); t = np.linspace(0, len(k) - 1, n); i = np.clip(t.astype(int), 0, len(k) - 2); f = (t - i)[:, None]
    P = np.column_stack([k, v]); p0, p1, p2, p3 = P[np.maximum(i - 1, 0)], P[i], P[i + 1], P[np.minimum(i + 2, len(k) - 1)]
    return .5 * (2 * p1 + (p2 - p0) * f + (2 * p0 - 5 * p1 + 4 * p2 - p3) * f ** 2 + (3 * p1 - p0 - 3 * p2 + p3) * f ** 3)
def form(m, mat, rings, segs=24, n=22, **k):
    """loft through a smoothed profile: anatomy reads as one curve instead of stacked cones."""
    R = np.array([tuple(r) + (0, 0)[:5 - len(r)] for r in rings], float); loft(m, mat, smooth(R[:, 0], R[:, 1:], n), segs, **k)
def sheet(m, mat, P, UV, C=None, W=None, out=None, flip=1):
    """Grid of points (rows, cols, 3) with smooth normals; out(P) gives the outward side."""
    n, w = P.shape[:2]; N = nrm(np.cross(np.gradient(P, axis=0), np.gradient(P, axis=1)))
    if (N * out).sum() < 0: N = -N
    C = np.ones((n, w)) if C is None else np.broadcast_to(C, (n, w)); W = np.zeros((n, w)) if W is None else np.broadcast_to(W, (n, w))
    m.add(mat, P.reshape(-1, 3), [(i * w + j, i * w + j + 1, i * w + w + j + 1, i * w + w + j) for i in range(n - 1) for j in range(w - 1)], UV.reshape(-1, 2), (N * flip).reshape(-1, 3), C.reshape(-1)[:, None] * np.ones(3), W.reshape(-1)); return N
def bez(P, n): t = np.linspace(0, 1, n)[:, None]; p = np.asarray(P, float); return (1 - t) ** 3 * p[0] + 3 * t * (1 - t) ** 2 * p[1] + 3 * t * t * (1 - t) * p[2] + t ** 3 * p[3]
def clump(m, P, w, c=(0, .02, -.01), th=.42, n=10, tip=1., mat=HAIR, col=1., v0=0.):
    """One chunky, faceted lock along a bezier: ridge on top, sharp tip. Big planes instead of many thin spikes."""
    Q = bez(P, n); t = np.linspace(0, 1, n); T = nrm(np.gradient(Q, axis=0)); O = nrm(Q - A(*c)); O = nrm(O - T * (O * T).sum(1)[:, None]); S = np.cross(T, O)
    prof = (w * (.70 + .30 * np.sin(np.clip(t * 2.2, 0, pi / 2))) * (1 - t ** 1.9) ** .8 + .0006)[:, None]; L, R, H, D = Q - S * prof, Q + S * prof, Q + O * prof * th, Q - O * prof * th * .6; u0 = m.rng.random(); v = v0 + (tip - v0) * t
    for a, b, d, uu in ((L, H, O - S * .8, (0, .10)), (H, R, O + S * .8, (.10, .2)), (R, D, S - O, (.2, .3)), (D, L, -S - O, (.3, .4))):
        m.add(mat, np.stack([a, b], 1).reshape(-1, 3), [(2 * i, 2 * i + 1, 2 * i + 3, 2 * i + 2) for i in range(n - 1)], [(u0 + x, k) for k in v for x in uu], np.repeat(nrm(d), 2, 0), col * (1 if d is not None and uu[0] < .2 else .7))

# the body under the coat, and the coat itself: (y, half width, half depth, z offset)
BODY = [(-.20, .148, .112, 0, .0), (-.10, .150, .112, 0, .002), (.02, .178, .128, 0, .006), (.14, .208, .142, 0, .010), (.22, .214, .134, 0, .004), (.285, .185, .108, 0, -.006), (.325, .115, .086, 0, -.012), (.36, .070, .072, 0, -.012)]
COAT = np.array([(.372, .098, .094, -.016, 40), (.352, .150, .112, -.014, 36), (.318, .222, .130, -.010, 33), (.262, .262, .150, -.006, 31), (.16, .262, .168, .0, 30), (.02, .238, .164, -.002, 31), (-.13, .226, .160, -.006, 34), (-.27, .256, .212, -.040, 38), (-.42, .304, .278, -.074, 42), (-.56, .348, .328, -.092, 45), (-.70, .384, .358, -.098, 47)])
def coat(k, a, off=0., folds=True):
    """Point on the haori: k 0 neck .. 1 hem, a -1..1 round the back from front edge to front edge."""
    k, a = np.asarray(k, float), np.asarray(a, float); y, rx, rz, cz, gap = (np.interp(k, np.linspace(0, 1, 60), COATS[:, i]) for i in range(5)); th = np.radians(180 + a * (180 - gap)); low = np.clip((k - .30) / .7, 0, 1) ** 1.3
    f = 1 + (low * (.055 * np.sin(a * 17 + .6) + .030 * np.sin(a * 31 + 2 + k * 2)) + .010 * np.sin(a * 11 + k * 5) * np.clip(k * 3, 0, 1) if folds else 0)
    return np.stack([(rx * f + off) * np.sin(th), y - low * .030 * np.cos(a * 17 + .6), cz + (rz * f + off) * np.cos(th)], -1)
q = smooth(np.arange(len(COAT)), COAT, 60); COATS = q[:, 1:]

def torso():
    m = Module("Hero_Torso", 81); form(m, TUNIC, BODY, 30, 26, cols=(.75, 1, 1, 1))
    form(m, PANTS, [(-.16, .150, .114), (-.22, .176, .134), (-.30, .196, .148), (-.37, .170, .135), (-.41, .06, .07)], 26, 12, folds=.02, k=9, cols=(.7, 1, .8))
    BY = np.array(BODY); front = lambda x, y, o=0.: A(x, y, tab(y, BY[:, 0], BY[:, 4]) + tab(y, BY[:, 0], BY[:, 2]) * math.sqrt(max(0, 1 - (x / tab(y, BY[:, 0], BY[:, 1])) ** 2)) + o)
    ys = np.linspace(.30, -.13, 12); ribbon(m, TUNIC, [front(.012, y, .004) for y in ys], .024, (0, .1, 1), .004, cols=(1, .9)); ribbon(m, CRIMSON, [front(.037, y, .004) for y in ys], .0028, (0, .1, 1), .0045)      # placket with a piped edge
    for y in (.255, .175, .095, .015, -.065): m.lathe(BRASS, [(.0135, 0), (.0135, .005), (.009, .009), (0, .010)], 12, front(.012, y, .008), R=np.array([[1, 0, 0], [0, 0, 1], [0, 1, 0]], float), sharp=(1,))
    for s in (-1, 1): ribbon(m, TUNIC, [front(s * .062, .135, .003), front(s * .135, .150, .003)], .017, (s * .4, 0, 1), .005, cols=(1.15, 1)); ribbon(m, TUNIC, [front(s * x, y, .001) for x, y in ((.045, .29), (.075, .16), (.085, 0), (.078, -.12))], .0022, (s * .4, 0, 1), .003, cols=(.5, .5))
    loft(m, TUNIC, [(.315, .094, .090, 0, -.012), (.345, .082, .080, 0, -.010), (.385, .078, .076, 0, -.008), (.388, .070, .068, 0, -.008)], 24, arc=(9, 351), cols=(.9, 1.2, 1.2)); band(m, CRIMSON, .386, .077, .075, .0035, cz=-.008)      # stand collar
    # belt: white cloth wrap, leather, steel maple plate
    loft(m, WRAP, [(-.215, .172, .132), (-.21, .178, .138), (-.125, .162, .124), (-.12, .154, .116)], 28, cols=(.85, 1.05)); [band(m, WRAP, y, rx, rz, .005, tilt=.006 * s) for y, rx, rz, s in ((-.145, .167, .129, 1), (-.185, .175, .136, -1))]
    loft(m, LEATHER, [(-.196, .182, .142), (-.194, .186, .146), (-.160, .180, .140), (-.158, .176, .136)], 28, cols=(.9, 1.1)); m.box(BRASS, (0, -.176, .147), (.092, .064, .018), bev=.008); m.box(STEEL, (0, -.176, .157), (.070, .044, .008), bev=.004); m.box(RUNE, (0, -.176, .162), (.017, .017, .004), np.array([[.707, -.707, 0], [.707, .707, 0], [0, 0, 1]]), bev=.001, jitter=0)
    for s, L in ((-1, .30), (1, .24)): k = np.linspace(0, 1, 9); P = np.stack([A(-.105 + s * (.018 + .022 * q), -.20 - L * q, .125 + .050 * q + .010 * sin(q * 5 + s)) for q in k]); ribbon(m, CRIMSON, P, .017 + .008 * k, (-.35, .15, 1), .004, cols=(.85, 1.1))      # crimson cord tails
    m.tube(CRIMSON, [A(-.128, -.185, .122), A(-.105, -.170, .142), A(-.082, -.185, .138)], [.013, .018, .013], 8)
    # haori: open front, folds deepening to the hem, crimson lining, contrast collar band
    nk, na = 44, 97; K, G = np.meshgrid(np.linspace(0, 1, nk), np.linspace(-1, 1, na), indexing="ij"); P = coat(K, G); O = P - np.stack([0 * K, P[..., 1] + .06, 0 * K - .02], -1); UV = np.stack([G * .5 + .5, 1 - K ** .92], -1); fold = np.sin(G * 17 + .6) * np.clip((K - .3) / .7, 0, 1)
    W = np.clip((K - .42) / .58, 0, 1) ** 1.6; sheet(m, HAORI, P, UV, np.clip(.88 + .12 * fold, 0, 1), W, O); sheet(m, LINING, coat(K, G, -.007), UV * 2, .62 + .15 * fold, W, O, -1)
    for s in (-1, 1):
        k = np.linspace(0, 1, 40); e = coat(k, s * np.ones(40)); i = coat(k, s * np.full(40, .93)); S = nrm(i - e); nn = nrm(np.cross(np.gradient(e, axis=0), S)); nn = nn * np.sign((nn * (e - A(0, 0, -.05) * 1 - e * A(0, 1, 0))).sum(1))[:, None]; w = np.clip((k - .42) / .58, 0, 1) ** 1.6
        for a, b, t, mat, c in ((-.012, .034, .007, TUNIC, 1.), (.034, .040, .008, BRASS, 1.)):
            for d in (1, -1): sheet(m, mat, np.stack([e + S * a + nn * t * d, e + S * b + nn * t * d], 1), np.stack([np.tile([0, .05], (40, 1)), np.repeat(k[:, None], 2, 1)], -1), c, np.repeat(w[:, None], 2, 1), np.repeat(nn[:, None], 2, 1) * d)
            sheet(m, mat, np.stack([e + S * a + nn * t, e + S * a - nn * t], 1), np.zeros((40, 2, 2)), c * .85, np.repeat(w[:, None], 2, 1), np.repeat(-S[:, None], 2, 1))
    a = np.linspace(-1, 1, 33); C = coat(0 * a, a); m.tube(TUNIC, C + A(0, .004, 0), [.017] * 33, 8); m.tube(BRASS, coat(0 * a + .035, a, .006), [.0045] * 33, 6)
    def cn(k, a, o): e = 1e-3; n = nrm(np.cross(coat(k + e, a, 0, False) - coat(k - e, a, 0, False), coat(k, a + e, 0, False) - coat(k, a - e, 0, False))); p = coat(k, a, 0, False); n = n * np.sign((n * (p - A(0, .05, -.02))).sum(1))[:, None]; return p + n * o, n
    k = np.linspace(.075, .50, 26); a = np.linspace(.60, -.90, 26)      # harness for the greatsword runs over the coat
    P, N = cn(k, a, .013); ribbon(m, LEATHER, P, .021, N, .006, cols=(1.1, .9)); P2, N2 = cn(np.linspace(.075, .20, 26), np.linspace(.60, .98, 26), .013); ribbon(m, LEATHER, P2, .021, N2, .006)
    p0, p1 = P2[-1], P[-1]; B = [front(np.clip(p0[0] + (p1[0] - p0[0]) * q, -.2, .2), p0[1] + (p1[1] - p0[1]) * q, .016) for q in np.linspace(.12, .88, 14)]; ribbon(m, LEATHER, [p0] + B + [p1], .021, [N2[-1]] + [nrm(A(b[0] * 2.2, 0, 1)) for b in B] + [N[-1]], .006, cols=(.95, 1.05)); m.box(BRASS, B[5] + A(0, 0, .007), (.050, .052, .010), frame(nrm(A(B[5][0] * 2, 0, 1))), bev=.004)
    q, d = P[7], N[7]; R = frame(d); m.box(STEEL, q + d * .010, (.085, .085, .020), R, bev=.008); m.box(BRASS, q + d * .020, (.050, .050, .012), R, bev=.005)
    t = np.linspace(pi, 3 * pi + .25, 41)      # scarf: two loose turns, folded rather than sausage-round
    for y, r, k, ph in ((.352, .122, .037, 0), (.392, .104, .032, 1.9)): m.tube(CRIMSON, [A(r * sin(a), y + .016 * sin(a + ph) - .016 * cos(a), r * .94 * cos(a) - .010) for a in t], [k * (1 + .15 * sin(3 * a + ph) + .07 * sin(7 * a)) for a in t], 9, cap=False, col=(.86 + .14 * (ph > 0),) * 3, lump=.10)
    m.export()

HY = [-.170, -.161, -.138, -.105, -.062, -.012, .042, .092, .130, .155]
def head():
    m = Module("Hero_Head", 82); rng = m.rng; form(m, SKIN, [(-.27, .058, .060, 0, -.020), (-.16, .050, .054, 0, -.018), (-.09, .052, .056, 0, -.02)], 16, 6, cols=(.55, .72))
    y = np.linspace(HY[0], HY[-1], 52); rx, zf, zb = (np.interp(y, *smooth(HY, v, 90).T) for v in ((.012, .031, .055, .077, .094, .103, .106, .098, .073, .012), (.078, .090, .096, .097, .100, .101, .106, .097, .068, .012), (.040, .015, -.025, -.058, -.084, -.100, -.107, -.099, -.070, -.010)))
    th = np.radians(np.linspace(-180, 180, 73)); Y, T = np.meshgrid(y, th, indexing="ij"); c, r = ((zf + zb) / 2)[:, None], ((zf - zb) / 2)[:, None]; pw = lambda a, e: np.sign(a) * np.abs(a) ** e
    X, Z = rx[:, None] * pw(np.sin(T), .94), c + r * pw(np.cos(T), .94); f = np.clip(np.cos(T), 0, 1) ** .5; ax = np.abs(X); g = lambda cx, cy, sx, sy: np.exp(-((ax - cx) / sx) ** 2 - ((Y - cy) / sy) ** 2)
    nose = np.where(Y > -.052, np.clip((.004 - Y) / .056, 0, 1), np.clip((Y + .068) / .016, 0, 1)); Z = Z + f * (.024 * nose * np.exp(-(X / (.0075 + .005 * nose)) ** 2) - .0075 * g(.043, -.012, .022, .014) + .004 * g(.040, .020, .030, .009) + .0045 * g(.062, -.045, .022, .018) + .0035 * g(0, -.101, .018, .008) + .004 * g(0, -.142, .020, .012))
    P = np.stack([X, Y, Z], -1); O = P - np.stack([0 * X, Y * .55, c + 0 * X], -1); N = nrm(np.cross(np.gradient(P, axis=0), np.gradient(P, axis=1))); N = N * np.sign((N * O).sum()); N[:, 0] = N[:, -1] = nrm(N[:, 0] + N[:, -1]); N = nrm(N * .40 + nrm(O) * .60); w = 73      # normals lean to the skull, so light falls in one clean plane
    m.add(FACE, P.reshape(-1, 3), [(i * w + j, i * w + j + 1, i * w + w + j + 1, i * w + w + j) for i in range(51) for j in range(72)], np.stack([X / .26 + .5, (Y + .18) / .34], -1).reshape(-1, 2), N.reshape(-1, 3), np.repeat(np.clip(.80 + (y + .17) * 4, 0, 1), w)[:, None] * np.ones(3))
    for s in (-1, 1): m.tube(SKIN, [A(s * .098, .012, -.012), A(s * .116, .014, -.024), A(s * .119, -.012, -.022), A(s * .110, -.036, -.012), A(s * .098, -.040, -.006)], [.008, .012, .011, .009, .005], 7, col=(.92, .82, .80))
    form(m, HAIR, [(-.10, .070, .045, 0, -.062), (-.05, .100, .070, 0, -.052), (.02, .114, .090, 0, -.036), (.08, .114, .106, 0, -.014), (.125, .096, .100, 0, -.008), (.160, .060, .068, 0, -.012), (.176, .008, .008, 0, -.014)], 28, 16, uv=.25, cols=(.6, .8, 1, 1))
    j = lambda k: (rng.random() - .5) * k
    # fringe: a few big swept wedges, parted off-centre so both eyes stay clear
    for p, w, tip in ((((.030, .150, .030), (.004, .185, .118), (-.040, .110, .146), (-.026, .018, .128)), .036, .95), (((.022, .150, .030), (.050, .185, .112), (.058, .112, .138), (.034, .034, .132)), .031, .90),
        (((-.010, .150, .020), (-.058, .185, .098), (-.094, .105, .116), (-.074, .004, .108)), .038, 1.), (((.050, .148, .015), (.092, .172, .084), (.106, .095, .098), (.082, .008, .104)), .036, 1.),
        (((-.050, .140, 0), (-.112, .160, .046), (-.132, .050, .066), (-.106, -.078, .066)), .036, 1.), (((.060, .140, 0), (.116, .158, .044), (.134, .050, .058), (.108, -.084, .062)), .036, 1.),
        (((.000, .150, .028), (-.024, .180, .106), (-.066, .115, .130), (-.054, .046, .124)), .028, .85), (((.014, .150, .028), (.022, .182, .112), (.018, .118, .143), (.006, .052, .136)), .026, .80), (((.040, .150, .022), (.070, .180, .098), (.082, .108, .120), (.062, .042, .122)), .028, .85)): clump(m, p, w, tip=tip, th=.34)
    # crown swept back into the tie, sides and nape breaking into upturned blades
    for i in range(7): a = radians(-108 + 36 * i); clump(m, ((.092 * sin(a), .095, .082 * cos(a) - .006), (.108 * sin(a), .180, .082 * cos(a) - .010), (.060 * sin(a), .204, -.050 + .02 * cos(a)), (.010 * sin(a), .165, -.112)), .054, tip=.30, th=.20)
    for y0, r, n, L, out in ((-.060, .080, 6, .100, .030), (.000, .102, 7, .135, .040), (.070, .106, 7, .160, .048)):
        for i in range(n): a = radians(76 + 208 * (i + .5 + j(.3)) / n); d = A(sin(a), 0, cos(a)); L1 = L * (1 + j(.25)); p = A(r * sin(a), y0 + .02, r * cos(a) * .85 - .022); clump(m, (p, p + d * out + UP * .004, p + d * out * 1.1 - UP * L1 * .60, p + d * out * (2.0 + j(.8)) - UP * L1 * (1. + j(.2))), .050 + j(.010), tip=.92 + j(.12), th=.32)
    # high tail, bound with crimson cord
    b = A(0, .172, -.118); m.tube(CRIMSON, [b + A(0, -.018, .014), b, b + A(0, .020, -.018)], [.026, .029, .025], 10, lump=.06); m.tube(BRASS, [b + A(.028 * cos(q), .020 * sin(q) * .8, .022 * sin(q)) for q in np.linspace(0, 2 * pi, 15)], [.004] * 15, 6, cap=False)
    for a, up, back, drop, w in ((0, .11, .12, .22, .054), (34, .13, .10, .13, .048), (-34, .12, .10, .16, .048), (66, .08, .085, .12, .042), (-66, .09, .08, .10, .042), (14, .16, .07, .02, .044), (-20, .15, .06, -.01, .040)):
        d = A(sin(radians(a)), 0, -cos(radians(a)) * .8); p = b + A(0, .012, -.010); clump(m, (p, p + UP * up * .75 + d * back * .25, p + UP * up * .85 + d * back * 1.2, p + UP * (up * .7 - drop) + d * back * 1.8), w, c=b - A(0, .10, 0), tip=1., th=.36)
    for s in (-1, 1): k = np.linspace(0, 1, 7); ribbon(m, CRIMSON, [b + A(s * (.020 + .035 * q), -.01 - .15 * q, -.030 - .040 * q - .012 * sin(q * 4)) for q in k], .008 + .004 * k, (0, .3, -1), .003)
    m.export()

def hand(m, s, c):
    """Relaxed hand in a fingerless glove."""
    form(m, LEATHER, [(-.505, .032, .034, 0, c), (-.535, .032, .040, 0, c), (-.575, .029, .045, 0, c + .003), (-.600, .025, .043, 0, c + .005)], 14, 8, sq=.85, cols=(1, .9)); band(m, BRASS, -.522, .034, .038, .004, cz=c); m.box(STEEL, (s * .031, -.565, c + .003), (.010, .042, .058), bev=.004)
    for i in range(4): zz = c + .036 - i * .0215; L = (.92, 1, .96, .82)[i]; m.tube(SKIN, [A(s * .008, -.592, zz), A(s * .009, -.592 - .034 * L, zz), A(-s * .008, -.592 - .058 * L, zz + .001), A(-s * .026, -.592 - .056 * L, zz + .002)], [.0118, .0112, .0102, .0080], 8, col=(.98, .92, .90))
    m.tube(LEATHER, [A(-s * .010, -.545, c + .036), A(-s * .020, -.572, c + .050)], [.0145, .0135], 8); m.tube(SKIN, [A(-s * .019, -.570, c + .049), A(-s * .028, -.594, c + .052), A(-s * .032, -.612, c + .046)], [.0122, .0112, .0080], 8)

def arm(name, s):
    """s -1: full haori sleeve. s +1: sleeve tied up with a cord, forearm armoured for the sword hand."""
    m = Module(name, 83 + s); ox = lambda y: -s * .042 * np.clip(1 + y / .25, .25, 1); z = lambda y: .060 * max(0, (-y - .24)) / .3; R = lambda q: [(y, a, b, ox(y), z(y)) for y, a, b in q]
    form(m, TUNIC, R(((.045, .045, .050), (.0, .074, .082), (-.08, .070, .080), (-.18, .060, .068), (-.25, .056, .062), (-.33, .057, .062), (-.42, .046, .050), (-.50, .036, .038))), 18, 20, folds=.02, k=4, cols=(1, 1, .9)); hand(m, s, z(-.555))
    ga = np.linspace(0, 1, 41); ang = 2 * pi * ga; full = s < 0; rows = 22; k = np.linspace(0, 1, rows); yy = smooth(np.arange(4), (.064, .020, -.18, -.50) if full else (.064, .020, -.10, -.235), rows)[:, 1]
    rx = smooth(np.arange(4), (.002, .080, .094, .092) if full else (.002, .080, .098, .076), rows)[:, 1]; rz = smooth(np.arange(4), (.002, .094, .130, .200) if full else (.002, .094, .116, .086), rows)[:, 1]; cz = smooth(np.arange(4), (0, 0, -.022, -.078) if full else (0, 0, -.006, .0), rows)[:, 1]
    fd = 1 + (.045 if full else .06) * np.sin(ang[None] * (5 if full else 7) + 1) * (k[:, None] ** 1.2 if full else np.sin(k[:, None] * pi) + .3)
    def grid(off): return np.stack([ox(yy)[:, None] + (rx[:, None] * fd + off) * np.sin(ang), np.repeat(np.maximum.accumulate(yy[::-1])[::-1][:, None], 41, 1) - (.040 * k[:, None] ** 3 * np.clip(-np.cos(ang), -.3, 1) if full else 0), cz[:, None] + (rz[:, None] * fd + off) * np.cos(ang)], -1)
    P = grid(0); O = P - np.stack([ox(yy)[:, None] + 0 * P[..., 0], P[..., 1] - .02, cz[:, None] + 0 * P[..., 0]], -1); UV = np.stack([np.repeat(ga[None] * .42 + .08, rows, 0), np.repeat(((1 - k) * .74 if full else .62 + .34 * (1 - k))[:, None], 41, 1)], -1); W = np.repeat((k ** 2 * .8 if full else 0 * k)[:, None], 41, 1)
    sheet(m, HAORI, P, UV, 1, W, O); sheet(m, LINING, grid(-.007)[5:], UV[5:] * 2, .62, W[5:], O[5:], -1)
    if full: m.tube(TUNIC, P[-1], [.0085] * 41, 6, cap=False)
    else:
        for y, r in ((-.226, .0085), (-.243, .0075)): band(m, CRIMSON, y, .080, .090, r, cx=ox(y), cz=z(y), tilt=.008)
        for q in (-1, 1): e = np.linspace(0, 1, 6); ribbon(m, CRIMSON, [A(ox(-.23) + .084 + .012 * t, -.235 - .11 * t, q * (.012 + .022 * t)) for t in e], .008 + .003 * e, (1, .1, 0), .003)
        for i, (y0, y1, a, b) in enumerate(((.066, -.022, .066, .106), (.012, -.080, .098, .120), (-.045, -.138, .110, .122))):      # three plates riding on the shoulder, moving with the arm
            t = np.linspace(-1, 1, 15); v = np.linspace(0, 1, 6); PP = np.stack([[A(ox(0) + (a + (b - a) * h ** .6) * cos(q * 1.12), y0 + (y1 - y0) * h ** 1.4 - .018 * q * q, (a + (b - a) * h ** .6 + .014) * sin(q * 1.12)) for q in t] for h in v]); sheet(m, STEEL, PP, np.stack([np.repeat(t[None] * .3, 6, 0), np.repeat(v[:, None] * .2 + i * .3, 15, 1)], -1), (.70 + .30 * v)[:, None], None, PP - A(ox(0), -.05, 0)); m.tube(BRASS, PP[-1], [.0062] * 15, 6)
            for q in (3, 11): m.lathe(BRASS, [(.009, 0), (.007, .006), (0, .009)], 8, PP[4, q], R=frame(UP, nrm(PP[4, q] - A(ox(0), -.05, 0)))[:, [0, 1, 2]])
    f = lambda q, e: [(y, a + e, b + e, ox(y), z(y)) for y, a, b in q]; g = ((-.315, .058, .062), (-.36, .062, .066), (-.43, .052, .055), (-.495, .042, .044))
    loft(m, LEATHER, f(g, .004), 18, cols=(.85, 1.1)); [band(m, CRIMSON, y, r, r + .003, .0055, cx=ox(y), cz=z(y)) for y, r in ((-.33, .066), (-.482, .050))]
    t = np.linspace(-1, 1, 9); v = np.linspace(0, 1, 7)
    for off, mat, wd, a, b in ((.010, BRASS, .98, -.335, -.480), (.016, STEEL, .82, -.342, -.473)): PP = np.stack([[A(ox(y) + s * (r + off + .006 * (1 - abs(q))) * cos(q * wd), y - .012 * abs(q) * (1 - 2 * h), z(y) + (r + off) * sin(q * wd)) for q in t] for h in v for y in (a + (b - a) * h,) for r in (tab(-y, [-e[0] for e in g], [e[1] for e in g]),)]); sheet(m, mat, PP, np.stack([np.repeat(t[None] * .2, 7, 0), np.repeat(v[:, None] * .3, 9, 1)], -1), (1. - .25 * np.abs(t))[None], None, PP - A(ox(-.4), -.4, z(-.4)))
    m.export()

def leg(name, s):
    m = Module(name, 86 + s); form(m, PANTS, [(.05, .062, .080), (0, .092, .112), (-.10, .108, .126, s * .004), (-.22, .114, .130, s * .010), (-.33, .120, .134, s * .012, .006), (-.41, .112, .124, s * .008, .006), (-.455, .074, .082, 0, .004), (-.47, .060, .066, 0, .002)], 28, 24, folds=.065, k=7, cols=(.72, 1, 1, .72))
    calf = np.array([(-.44, .062, .066, 0, .002), (-.50, .064, .072, 0, -.006), (-.57, .060, .070, 0, -.010), (-.66, .047, .053, 0, -.004), (-.75, .040, .046, 0, 0), (-.80, .041, .048, 0, .002)]); form(m, WRAP, calf, 18, 14, cols=(.8, .95))
    at = lambda y, i: np.interp(-y, -calf[:, 0], calf[:, i])      # overlapping turns of cloth, each a tapered strip
    for i in range(8): y = -.475 - i * .037; a = np.linspace(0, 2 * pi, 25); c = A(0, 0, at(y, 4)); tl = .014 * (-1) ** i; P = np.array([A((at(y, 1) + .0045) * sin(q), y + tl * sin(q + s), at(y, 4) + (at(y, 2) + .0045) * cos(q)) for q in a]); N = np.array([nrm(A(sin(q), .18, cos(q))) for q in a]); ribbon(m, WRAP, P, .0205, N, .0035, cols=(.92, 1.06, .92))
    for y in (-.468, -.735): band(m, CRIMSON, y, at(y, 1) + .008, at(y, 2) + .008, .0068, cz=at(y, 4), tilt=.004)
    for q in (-1, 1): e = np.linspace(0, 1, 6); ribbon(m, CRIMSON, [A(s * (.074 + .010 * t), -.47 - .085 * t, q * (.010 + .018 * t)) for t in e], .0065 + .003 * e, (s, .1, 0), .003)
    v = np.linspace(0, 1, 10); t = np.linspace(-1, 1, 9); wd = np.interp(v, [0, .18, .6, 1], [.35, .92, .74, .25])      # shin guard with a raised keel
    for off, k, mat in ((.008, 1.08, BRASS), (.013, .94, STEEL)): PP = np.stack([[A((at(y, 1) + off) * sin(q * w * k), y + .5 * (k - 1) * (.5 - h) * .2, at(y, 4) + (at(y, 2) + off + .010 * (1 - abs(q))) * cos(q * w * k)) for q in t] for h, w in zip(v, wd) for y in (-.470 - .235 * h,)]); sheet(m, mat, PP, np.stack([np.repeat(t[None] * .2, 10, 0), np.repeat(v[:, None] * .4, 9, 1)], -1), (1 - .22 * (t > 0))[None], None, PP - A(0, -.58, -.02))
    # split-toe tabi in a corded straw-and-leather sandal
    form(m, TUNIC, [(-.745, .044, .050, 0, .001), (-.79, .046, .056, 0, .006), (-.825, .046, .082, 0, .030), (-.852, .047, .112, 0, .050), (-.862, .046, .114, 0, .050)], 20, 12, cols=(1, .9)); m.box(PANTS, (-s * .022, -.842, .158), (.030, .030, .050), bev=.012, col=(.36, .34, .42)); m.box(PANTS, (s * .014, -.842, .152), (.044, .030, .054), bev=.012, col=(.36, .34, .42))
    for y, h, k, mat, c in ((-.868, .012, 1.0, WRAP, .80), (-.878, .010, 1.03, LEATHER, .8)): loft(m, mat, [(y + h / 2 + .001, .01, .02, 0, .050), (y + h / 2, .056 * k, .138 * k, 0, .050), (y - h / 2, .056 * k, .138 * k, 0, .050), (y - h / 2 - .001, .01, .02, 0, .050)], 24, sq=.8, cols=(c, c))
    for q in (-1, 1): ribbon(m, CRIMSON, bez([(-s * .004, -.838, .150), (q * .030, -.800, .110), (q * .056, -.815, .050), (q * .050, -.862, .010)], 9), .0075, [nrm(A(q * .5, 1, .25))] * 9, .0035)
    m.tube(CRIMSON, [A(.049 * sin(a), -.785 + .010 * cos(a), .004 + .058 * cos(a)) for a in np.linspace(0, 2 * pi, 17)], [.0058] * 17, 6, cap=False); m.export()

def scarf():
    k = np.linspace(0, 1, 13); m = Module("Hero_Scarf1", 91)
    for x, sg in ((-.030, -1), (.034, 1)): ribbon(m, CRIMSON, [A(x + sg * .012 * q, .02 - .55 * q, -.012 - .16 * q - .030 * sin(q * pi) + sg * .010 * sin(q * 6)) for q in k], .024 + .008 * k, (sg * .15, .25, -1), .006, cols=(.80, 1, .92))
    m.export(); m = Module("Hero_Scarf2", 92)
    for x, sg, L in ((-.042, -1, .46), (.046, 1, .36)):
        P = [A(x + sg * .040 * q, .02 - L * q, -.012 - .14 * q + sg * .016 * sin(q * 5)) for q in k]; ribbon(m, CRIMSON, P, .032 + .008 * k, (sg * .15, .25, -1), .006, cols=(.92, 1)); e, d = P[-1], nrm(P[-1] - P[-2])
        ribbon(m, BRASS, [P[-3], P[-2]], .0405, (sg * .15, .25, -1), .0075); [ribbon(m, CRIMSON, [e + A(i * .015, 0, 0), e + A(i * .017, 0, 0) + d * .055], (.008, .002), (0, .25, -1), .003) for i in (-2, -1, 0, 1, 2)]
    m.export()

def sword():
    """Hilt at the origin, blade up +Y to 2.75, matching BladeTrailTip. One edge (+X), clipped spine, flame temper line."""
    m = Module("Hero_Sword", 93); ys = np.concatenate([np.linspace(.33, 2.20, 30), np.linspace(2.26, 2.75, 14)]); edge = np.interp(ys, [.33, .50, 1.4, 2.20, 2.45, 2.62, 2.75], [.110, .135, .165, .190, .165, .100, -.030]); spine = np.interp(ys, [.33, .50, 2.16, 2.30, 2.75], [-.105, -.120, -.135, -.115, -.034]); T = np.interp(ys, [.33, 2.2, 2.75], [.036, .026, .004]); v = (ys - .33) / 2.42; w = edge - spine
    cut = (0, .10, .16, .34, .40, .74, 1.)      # spine bevel, groove, flat, ground edge
    dep = (.55, 1, 1, .45, 1, .92, .03)
    for sz in (-1, 1):
        for i in range(6):
            a, b = spine + w * cut[i], spine + w * cut[i + 1]; flat = 1. if i != 2 else .72; V = np.stack([np.stack([a, ys, sz * T * dep[i]], -1), np.stack([b, ys, sz * T * dep[i + 1]], -1)], 1); m.add(BLADE, V.reshape(-1, 3), [(2 * j, 2 * j + 1, 2 * j + 3, 2 * j + 2) for j in range(len(ys) - 1)], np.stack([np.stack([np.full_like(v, cut[i]), v], -1), np.stack([np.full_like(v, cut[i + 1]), v], -1)], 1).reshape(-1, 2), None, flat, out=((-.7, 0, .4, 0, -.2, .35)[i], 0, sz))
        for i in range(5): y = .72 + i * .27; h = .060 if i % 2 == 0 else .038; x = np.interp(y, ys, spine + w * .25); tz = np.interp(y, ys, T) * .74 + .003; m.add(RUNE, [(x, y + h, sz * tz), (x + .013, y, sz * tz), (x, y - h, sz * tz), (x - .013, y, sz * tz)], [(0, 1, 2, 3)], [(.5, .5)] * 4, None, out=(0, 0, sz))
    m.add(BLADE, np.stack([np.stack([spine, ys, -T * .55], -1), np.stack([spine, ys, T * .55], -1)], 1).reshape(-1, 3), [(2 * j, 2 * j + 1, 2 * j + 3, 2 * j + 2) for j in range(len(ys) - 1)], [(.02, q) for q in v for _ in (0, 1)], None, .8, out=(-1, 0, 0))
    m.box(BRASS, (0, .330, 0), (.225, .050, .080), bev=.012)
    n = 10; pr = [(r * sin(a), r * cos(a)) for i in range(n * 2) for a in (pi * i / n,) for r in ((.158 if i % 2 == 0 else .112),)]      # guard: ten-point maple star, bronze rim over steel
    for r, h, mat in ((1., .013, BRASS), (.84, .020, STEEL)):
        P = np.array([(x * r, 0, z_ * r * .72) for x, z_ in pr]); c = A(0, .275, 0)
        for d in (-1, 1): m.add(mat, np.vstack([c + UP * d * h * 1.25, P + c + UP * d * h]), [(0, i + 1, (i + 1) % (2 * n) + 1) for i in range(2 * n)], [(0, 0)] * (2 * n + 1), None, out=(0, d, 0))
        for i in range(2 * n): j = (i + 1) % (2 * n); m.add(mat, [P[i] + c + UP * h, P[j] + c + UP * h, P[j] + c - UP * h, P[i] + c - UP * h], [(0, 1, 2, 3)], [(0, 0)] * 4, None, .9, out=P[i] + P[j])
    m.tube(LEATHER, [A(0, y, 0) for y in np.linspace(-.30, .25, 8)], [.030] * 8, 14, col=(.62, .55, .55))
    for sg in (-1, 1): a = np.linspace(0, 7 * 2 * pi, 113); ribbon(m, CRIMSON, [A(.0325 * sin(sg * q), -.285 + .52 * i / 112, .0325 * cos(q)) for i, q in enumerate(a)], .0095, [A(sin(sg * q), 0, cos(q)) for q in a], .0032)      # crossed cord grip
    for y, r in ((.242, .044), (-.295, .040)): m.lathe(BRASS, [(r * .8, -.022), (r, -.015), (r, .015), (r * .8, .022)], 16, (0, y, 0), sharp=(1, 2))
    m.lathe(STEEL, [(.030, -.375), (.043, -.355), (.043, -.325), (.032, -.305)], 8, flat=True); m.box(RUNE, (0, -.342, .042), (.016, .016, .006), np.array([[.707, -.707, 0], [.707, .707, 0], [0, 0, 1]]), bev=.001, jitter=0)
    for sg in (-1, 1): k = np.linspace(0, 1, 7); ribbon(m, CRIMSON, [A(sg * .020 * q, -.372 - (.21 if sg > 0 else .16) * q, sg * .018 * q) for q in k], .010 + .006 * k, (sg * .3, 0, 1), .003, cols=(1, .85))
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
