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

def smooth(keys, vals, n):
    """n samples along a soft curve through the keys (Catmull-Rom)."""
    k = np.asarray(keys, float); v = np.asarray(vals, float); t = np.linspace(0, len(k) - 1, n); i = np.clip(t.astype(int), 0, len(k) - 2); f = (t - i)[:, None]
    P = np.column_stack([k, v]); p0, p1, p2, p3 = P[np.maximum(i - 1, 0)], P[i], P[i + 1], P[np.minimum(i + 2, len(k) - 1)]
    return .5 * (2 * p1 + (p2 - p0) * f + (2 * p0 - 5 * p1 + 4 * p2 - p3) * f ** 2 + (3 * p1 - p0 - 3 * p2 + p3) * f ** 3)
def dense(P, *vals, k=3, cap=48):
    """Resample a coarse path (and values along it) onto a smooth curve."""
    P = np.asarray(P, float); n = len(P); m = n if n >= cap or n < 3 else (n - 1) * k + 1; q = [P] + [np.asarray(v, float).reshape(n, -1) for v in vals]
    if m == n: return q
    R = smooth(np.arange(n), np.hstack(q), m)[:, 1:]; c = np.cumsum([0] + [x.shape[1] for x in q]); return [R[:, a:b] for a, b in zip(c, c[1:])]
class Fine(Module):
    """Module for hero parts: round things are round, curves are curves."""
    def tube(s, mat, pts, rad, segs=8, col=(1, 1, 1), W=None, **k):
        if W is not None: k['cap'] = False      # W: wind sway per path point, so trims move with their cloth
        c = np.asarray(col, float); P, R, *C = dense(pts, rad, *([c] if c.ndim > 1 else [])); super().tube(mat, P, np.maximum(R[:, 0], .0004), max(8 if segs < 7 else 12, int(segs * 1.4)), col=C[0] if C else c, **k)
        if W is not None: q = s.p[mat][3][-1]; q[:, 3] = np.repeat(np.asarray(W, float), len(q) // len(W))
    def lathe(s, mat, prof, segs, *a, flat=False, **k): super().lathe(mat, prof, segs if flat else max(24, segs * 2), *a, flat=flat, **k)
def loft(m, mat, rings, segs=20, uv=1.2, arc=(0, 360), folds=0, k=5, sq=1., cols=None, wrk=None):
    """Smooth skin through ellipses [(y, rx, rz, cx, cz)]. folds: cloth gathers; wrk(y, th): extra wrinkles; sq < 1 squares the section off; arc leaves an opening."""
    segs = max(40, int(segs * 1.8)); R = np.array([tuple(r) + (0, 0)[:5 - len(r)] for r in rings], float); n = len(R); th = np.radians(np.linspace(arc[0], arc[1], segs + 1)); full = arc[1] - arc[0] >= 360; ph = m.rng.random() * 6
    f = 1 + folds * np.sin(k * th[None] + ph + 1.3 * np.sin(np.arange(n)[:, None] * 12 / n)) * np.linspace(.3, 1, n)[:, None] + (0 if wrk is None else wrk(R[:, :1], th[None]))
    pw = lambda a: np.sign(a) * np.abs(a) ** sq
    P = np.stack([R[:, 3:4] + R[:, 1:2] * pw(np.sin(th)) * f, np.repeat(R[:, :1], segs + 1, 1), R[:, 4:5] + R[:, 2:3] * pw(np.cos(th)) * f], -1)
    dt = np.gradient(P, axis=1)
    if full: dt[:, 0] = dt[:, -1] = P[:, 1] - P[:, -2]
    N = np.cross(np.gradient(P, axis=0), dt); o = P - np.stack([R[:, 3], R[:, 0], R[:, 4]], -1)[:, None]; N = nrm(N)
    if (N * o).sum() < 0: N = -N
    L = np.concatenate([[0], np.cumsum(np.linalg.norm(np.diff(P[:, 0], axis=0), axis=1))]); c = np.ones(n) if cols is None else np.interp(np.linspace(0, 1, n), np.linspace(0, 1, len(cols)), cols); w = segs + 1
    dip = np.clip(1 + (f - f.mean(1, keepdims=True)) * 5, .72, 1) if wrk is not None else np.ones_like(f)      # paint shade into the creases
    m.add(mat, P.reshape(-1, 3), [(i * w + j, i * w + j + 1, i * w + w + j + 1, i * w + w + j) for i in range(n - 1) for j in range(segs)], [(j / segs * round(max(1, R[:, 1].max() * 6.28 * uv * 4)) / 4, L[i] * uv) for i in range(n) for j in range(w)], N.reshape(-1, 3), (c[:, None] * np.broadcast_to(dip, P.shape[:2])).reshape(-1)[:, None] * np.ones(3))
def ribbon(m, mat, P, W, Nn, t=.012, uv=1.5, cols=None, stitch=None):
    """Strap or cloth strip along P, facing Nn: soft rounded edges, darker rims, optional stitching."""
    P = np.asarray(P, float); n = len(P); W = np.broadcast_to(np.asarray(W, float), (n,)); Nn = np.broadcast_to(np.asarray(Nn, float), P.shape); c = np.ones(n) if cols is None else np.interp(np.linspace(0, 1, n), np.linspace(0, 1, len(cols)), cols)
    P, W, Nn, c = dense(P, W, Nn, c); W = np.maximum(W, .0004); n = len(P); T = nrm(np.gradient(P, axis=0)); S = nrm(np.cross(T, nrm(Nn))); Nn = np.cross(S, T); L = np.concatenate([[0], np.cumsum(np.linalg.norm(np.diff(P, axis=0), axis=1))])
    a = np.linspace(0, 2 * pi, 15); e = lambda v, p: np.sign(v) * np.abs(v) ** p; x, z = e(np.cos(a), .45), e(np.sin(a), .6) * (1 + .25 * np.sin(a) ** 2); Q = P[:, None] + S[:, None] * (W * x)[..., None] + Nn[:, None] * (t * z)[None, :, None]
    N = nrm(S[:, None] * (np.sign(np.cos(a)) * np.abs(np.cos(a)) ** 5)[None, :, None] + Nn[:, None] * (np.sign(np.sin(a)) * np.abs(np.sin(a)) ** .5)[None, :, None]); w = 15; shade = np.where(np.abs(x) > .86, .74, 1.)
    m.add(mat, Q.reshape(-1, 3), [(i * w + j, i * w + j + 1, i * w + w + j + 1, i * w + w + j) for i in range(n - 1) for j in range(14)], np.stack([np.broadcast_to(x * W.mean() * uv, (n, w)), np.repeat(L[:, None] * uv, w, 1)], -1).reshape(-1, 2), N.reshape(-1, 3), (c * shade[None]).reshape(-1)[:, None] * np.ones(3))
    for i, sg in ((0, -1), (n - 1, 1)): m.add(mat, np.vstack([Q[i, :14], P[i]]), [(j, (j + 1) % 14, 14) for j in range(14)], [(0, 0)] * 15, np.tile(T[i] * sg, (15, 1)), c[i] * .85)
    if stitch:
        for sx in (-1, 1):
            q = P + S * W * .72 * sx + Nn * t * 1.12; d = np.arange(.006, L[-1] - .012, .017)
            for l in d: a0, a1 = (np.array([np.interp(l + g, L, q[:, ax]) for ax in range(3)]) for g in (0, .010)); super(Fine, m).tube(stitch, [a0, (a0 + a1) / 2 + Nn[0] * .0012, a1], [.0013, .0017, .0013], 5)
ridge = lambda x, s=.45: np.exp(-(np.sin(x) / s) ** 2) - .4
bump = lambda y, c, w: np.exp(-((y - c) / w) ** 2)
def band(m, mat, y, rx, rz, r, cx=0, cz=0, tilt=0, n=20): m.tube(mat, [A(cx + rx * sin(a), y + tilt * sin(a), cz + rz * cos(a)) for a in np.linspace(0, 2 * pi, n + 1)], [r] * (n + 1), 6, cap=False)
def lock(m, p, d, L, r, droop=.5, mat=HAIR, col=1.):
    """One spike of hair: thick root, sharp tip, curving under its own weight."""
    p, d = A(*p), nrm(A(*d)); t = np.linspace(0, 1, 6); m.tube(mat, [p + d * L * k - UP * droop * L * k * k for k in t], r * (1 - t ** 1.5) + .001, 6, col=np.outer(np.linspace(.7, 1.25, 6), np.ones(3)) * col, cap=False)

HAORI, LINING, FACE, BLADE, EYEB = ("Hero_" + n for n in ("Haori", "Lining", "Face", "Blade", "Eyeball"))
def tab(y, keys, vals): return np.interp(y, keys, vals)
def form(m, mat, rings, segs=24, n=22, **k):
    n = int(n * 1.6)
    """loft through a smoothed profile: anatomy reads as one curve instead of stacked cones."""
    R = np.array([tuple(r) + (0, 0)[:5 - len(r)] for r in rings], float); loft(m, mat, smooth(R[:, 0], R[:, 1:], n), segs, **k)
def sheet(m, mat, P, UV, C=None, W=None, out=None, flip=1):
    """Grid of points (rows, cols, 3) with smooth normals; out(P) gives the outward side."""
    n, w = P.shape[:2]; N = nrm(np.cross(np.gradient(P, axis=0), np.gradient(P, axis=1)))
    if (N * out).sum() < 0: N = -N
    C = np.ones((n, w)) if C is None else np.broadcast_to(C, (n, w)); W = np.zeros((n, w)) if W is None else np.broadcast_to(W, (n, w))
    m.add(mat, P.reshape(-1, 3), [(i * w + j, i * w + j + 1, i * w + w + j + 1, i * w + w + j) for i in range(n - 1) for j in range(w - 1)], UV.reshape(-1, 2), (N * flip).reshape(-1, 3), C.reshape(-1)[:, None] * np.ones(3), W.reshape(-1)); return N
def bez(P, n): t = np.linspace(0, 1, n)[:, None]; p = np.asarray(P, float); return (1 - t) ** 3 * p[0] + 3 * t * (1 - t) ** 2 * p[1] + 3 * t * t * (1 - t) * p[2] + t ** 3 * p[3]
def clump(m, P, w, c=(0, .02, -.01), th=.42, n=19, tip=1., mat=HAIR, col=1., v0=0., kids=3):
    """A lock of hair along a bezier: lens-shaped section combed into strands, sharp tip, plus thinner strands breaking away."""
    P = np.asarray(P, float); rng = m.rng; Q = bez(P, n); t = np.linspace(0, 1, n); T = nrm(np.gradient(Q, axis=0)); O = nrm(Q - A(*c)); O = nrm(O - T * (O * T).sum(1)[:, None]); S = np.cross(T, O); ph = rng.random() * 6
    prof = (w * (.70 + .30 * np.sin(np.clip(t * 2.2, 0, pi / 2))) * (1 - t ** 1.9) ** .8 + .0004)[:, None]; big = kids > 0; x = np.linspace(-1, 1, 15 if big else 7)[None]; lens = (1 - np.abs(x) ** 2.2) ** .75; comb = np.abs(np.sin(x * (7.5 if big else 3.5) + ph + .7 * np.sin(t[:, None] * 4 + ph))) ** .7
    hgt = prof * th * lens * (.74 + .34 * comb); top = Q[:, None] + S[:, None] * (prof * x)[..., None] + O[:, None] * hgt[..., None]; u0 = rng.random(); uv = np.stack([u0 + np.broadcast_to(x, hgt.shape) * (.16 if big else .05), np.broadcast_to((v0 + (tip - v0) * t)[:, None], hgt.shape)], -1)
    sheet(m, mat, top, uv, col * (.66 + .34 * comb), None, np.broadcast_to(O[:, None], top.shape)); b = np.linspace(-1, 1, 5)[None]; bot = Q[:, None] + S[:, None] * (prof * b)[..., None] - O[:, None] * (prof * th * .35 * (1 - b ** 2))[..., None]
    sheet(m, mat, bot, np.stack([u0 + np.broadcast_to(b, bot.shape[:2]) * .1, np.broadcast_to((v0 + (tip - v0) * t)[:, None], bot.shape[:2])], -1), col * .55, None, np.broadcast_to(-O[:, None], bot.shape))
    for i in range(kids):
        side = (-1, 1, .15)[i % 3] * (.55 + .35 * rng.random()); off = S[n // 2] * side * w + O[n // 2] * w * th * .55; g = lambda k: rng.normal(size=3) * k; clump(m, [P[0] + off * .7, P[1] + off, P[2] + off * 1.15 + g(.004), P[3] + off * 1.2 + S[-1] * side * w * .5 + g(.009)], w * (.20 + .16 * rng.random()), c, .55, 12, tip, mat, col, v0, 0)
def tail(m, P, W, Nn, ph=0., fringe=True):
    """Hanging scarf end: soft lengthwise folds, bronze stripe, twisted fringe."""
    P, W = dense(P, W, k=4); n = len(P); T = nrm(np.gradient(P, axis=0)); Nn = nrm(A(*Nn)); S = nrm(np.cross(T, Nn)); O = np.cross(S, T); x = np.linspace(-1, 1, 25)[None]; k = np.linspace(0, 1, n)[:, None]; L = np.concatenate([[0], np.cumsum(np.linalg.norm(np.diff(P, axis=0), axis=1))])[:, None]
    h = .0075 * np.sin(x * 5.5 + ph + k * 2.4) + .0035 * np.sin(x * 12 + ph * 2 - k * 3); G = lambda o: P[:, None] + S[:, None] * (W * x * (1 - .06 * np.sin(k * 9 + ph)))[..., None] + O[:, None] * (h + o)[..., None]; uv = np.stack([x * W * 1.5 + 0 * k, L * 1.5 + 0 * x], -1); sh = np.clip(.88 + h * 16, .62, 1)
    for d in (1, -1): sheet(m, CRIMSON, G(.0022 * d), uv, sh, None, np.broadcast_to(O[:, None] * d, uv.shape[:2] + (3,)))
    for sx in (0, -1): e = G(0)[:, sx]; m.tube(CRIMSON, e, [.0034] * n, 6, col=(.8, .8, .8))
    if fringe:
        for a, b in ((.80, .84), (.87, .885)):
            i0, i1 = int(a * n), max(int(b * n), int(a * n) + 2) + 1
            for d in (1, -1): sheet(m, BRASS, G(.0036 * d)[i0:i1], uv[i0:i1], 1, None, np.broadcast_to(O[i0:i1, None] * d, (i1 - i0, 25, 3)))
        for q in range(15): e = G(0)[-1, int(q * 24 / 14)]; z = m.rng.normal() * .006; m.tube(CRIMSON, [e, e + T[-1] * .022 + S[-1] * z * .4, e + T[-1] * (.050 + .012 * m.rng.random()) + S[-1] * z], [.0030, .0034, .0016], 6, col=(.92, .92, .92)); m.tube(BRASS, [e + T[-1] * .010, e + T[-1] * .014], [.0040] * 2, 6)

# ---------- anatomy: bodies are sculpted as blended muscle and bone volumes, clothes are draped on the result ----------
def smin(k, *d):
    o = d[0]
    for e in d[1:]: h = np.clip(.5 + .5 * (e - o) / k, 0, 1); o = e * (1 - h) + o * h - k * h * (1 - h)
    return o
def ell(p, c, r): q = p - A(*c); r = A(*r); a = np.linalg.norm(q / r, axis=-1); return a * (a - 1) / (np.linalg.norm(q / r ** 2, axis=-1) + 1e-9)
def cone(p, a, b, ra, rb): a, b = A(*a), A(*b); d = b - a; t = np.clip(((p - a) @ d) / (d @ d), 0, 1); return np.linalg.norm(p - a - t[..., None] * d, axis=-1) - (ra + (rb - ra) * t)
def slab(p, c, h, r): q = np.abs(p - A(*c)) - A(*h); return np.linalg.norm(np.maximum(q, 0), axis=-1) + np.minimum(q.max(-1), 0) - r
def mirror(p): return np.stack([np.abs(p[..., 0]), p[..., 1], p[..., 2]], -1)
def body_sdf(p):
    q = mirror(p); d = smin(.035, ell(q, (0, .12, -.004), (.160, .190, .110)), ell(q, (.112, .085, -.040), (.066, .150, .066)), slab(q, (0, -.065, .012), (.070, .090, .040), .046), ell(q, (.100, -.115, .004), (.052, .080, .074)), ell(q, (0, -.245, -.004), (.166, .115, .112)))
    d = smin(.020, d, ell(q, (.072, .172, .072), (.084, .058, .046)), ell(q, (.082, .195, -.084), (.058, .078, .034)), ell(q, (.074, -.300, -.066), (.084, .085, .066))); d = smin(.030, d, cone(q, (.040, .365, -.024), (.170, .272, -.018), .040, .038), cone(q, (.150, .262, -.004), (.245, .238, -.004), .056, .058), cone(q, (0, .30, -.014), (0, .40, -.004), .060, .056))
    return d + .010 * np.exp(-(q[..., 0] / .020) ** 2) * (p[..., 2] < 0) * np.clip((p[..., 1] + .30) * 6, 0, 1) + .005 * np.exp(-(q[..., 0] / .012) ** 2) * (p[..., 2] > 0) * np.clip((p[..., 1] - .08) * 10, 0, 1)      # spine and breastbone
AX = lambda s: (lambda y: -s * .042 * np.clip(1 + y / .25, .25, 1), lambda y: .060 * np.maximum(0, -y - .24) / .3)
def arm_sdf(s):
    ox, oz = AX(s)
    def f(p):
        y = p[..., 1]; q = np.stack([(p[..., 0] - ox(y)) * s, y, p[..., 2] - oz(y)], -1)      # +x is the outside of the arm
        d = smin(.024, ell(q, (.012, -.050, 0), (.062, .092, .074)), cone(q, (0, -.04, 0), (0, -.27, 0), .046, .040), ell(q, (-.004, -.175, .024), (.040, .080, .038)), ell(q, (.004, -.150, -.028), (.042, .092, .036)))
        d = smin(.018, d, ell(q, (0, -.262, -.030), (.024, .026, .024)), cone(q, (0, -.27, 0), (0, -.50, 0), .040, .025), ell(q, (.018, -.335, .012), (.034, .078, .038)), ell(q, (-.018, -.345, -.006), (.032, .085, .038))); return smin(.012, d, ell(q, (0, -.505, 0), (.023, .040, .033)), ell(q, (.016, -.492, -.020), (.010, .012, .010)))
    return f
def leg_sdf(s):
    def f(p):
        q = p * A(s, 1, 1)      # +x is the outside of the leg
        d = smin(.030, cone(q, (0, 0, 0), (.002, -.40, .006), .080, .050), ell(q, (.034, -.20, .028), (.056, .165, .058)), ell(q, (-.032, -.300, .034), (.040, .080, .038)), ell(q, (.002, -.17, .052), (.046, .170, .044)), ell(q, (.018, -.23, -.048), (.040, .160, .046)), ell(q, (-.026, -.22, -.044), (.040, .160, .046)), ell(q, (-.040, -.07, 0), (.050, .120, .070)), ell(q, (.010, .0, -.046), (.082, .085, .070)))
        d = smin(.016, d, ell(q, (0, -.418, .044), (.030, .034, .022)), cone(q, (0, -.40, 0), (0, -.46, 0), .050, .046), cone(q, (0, -.44, 0), (0, -.80, 0), .042, .029), ell(q, (-.020, -.548, -.028), (.034, .088, .038)), ell(q, (.021, -.530, -.026), (.032, .076, .035)), cone(q, (-.004, -.46, .026), (0, -.74, .018), .020, .014), cone(q, (0, -.64, -.026), (0, -.84, -.038), .017, .015)); return smin(.008, d, ell(q, (.030, -.795, -.006), (.012, .015, .013)), ell(q, (-.029, -.785, .002), (.012, .015, .013)))
    return f
def foot_sdf(s):
    def f(p):
        q = p * A(s, 1, 1); d = smin(.022, cone(q, (0, -.745, 0), (0, -.815, .002), .036, .038), ell(q, (0, -.838, -.030), (.034, .036, .038)), cone(q, (0, -.800, .012), (-.004, -.846, .105), .036, .024), cone(q, (.018, -.826, .030), (.026, -.852, .105), .024, .017), ell(q, (-.002, -.852, .112), (.047, .020, .034))); d = smin(.010, d, ell(q, (.034, -.795, -.006), (.012, .015, .013)), ell(q, (-.033, -.785, .002), (.012, .015, .013)))
        big = cone(q, (-.026, -.850, .118), (-.022, -.853, .176), .0175, .0145); rest = smin(.006, cone(q, (.002, -.851, .118), (.004, -.856, .168), .0150, .0110), cone(q, (.019, -.852, .115), (.018, -.857, .157), .0140, .0105), cone(q, (.034, -.853, .106), (.030, -.858, .142), .0130, .0100)); return np.maximum(np.minimum(smin(.008, d, big), smin(.008, d, rest)), -.866 - q[..., 1])
    return f
def radius(f, ax, y, th, hi=.36):
    """Distance from the limb's axis to its surface, looking outward along angle th (0 = front, 90 = right)."""
    y, th = np.broadcast_arrays(np.asarray(y, float), np.asarray(th, float)); cx, cz = ax[0](y), ax[1](y); lo, up = np.zeros(y.shape), np.full(y.shape, hi)
    for _ in range(18): mid = (lo + up) / 2; o = f(np.stack([cx + mid * np.sin(th), y, cz + mid * np.cos(th)], -1)) > 0; up = np.where(o, mid, up); lo = np.where(o, lo, mid)
    return lo
def around(ax, y, th, R): return np.stack([ax[0](y) + R * np.sin(th), y + 0 * R, ax[1](y) + R * np.cos(th)], -1)
def drape(m, mat, f, ax, ys, off, segs=132, uv=1.2, wrk=None, cols=None, arc=None):
    """Cloth, leather or skin following anatomy f: off(y samples) is how loosely it hangs."""
    n = len(ys); th = np.radians(np.linspace(0, 360, segs + 1) if arc is None else np.linspace(*arc, segs + 1))[None]; Y = np.asarray(ys, float)[:, None]; R0 = radius(f, ax, Y, th); w = 0 * R0 if wrk is None else wrk(Y, th) + 0 * R0; R = np.maximum(R0 + np.asarray(off, float).reshape(-1, 1) + w * .1, .0004); P = around(ax, Y + 0 * th, th + 0 * Y, R)
    N = np.cross(np.gradient(P, axis=0), np.gradient(P, axis=1)); C = around(ax, Y + 0 * th, th + 0 * Y, 0 * R); N = nrm(N) * np.sign((N * (P - C)).sum()); k = segs + 1
    if arc is None: N[:, 0] = N[:, -1] = nrm(N[:, 0] + N[:, -1])
    c = (np.ones(n) if cols is None else np.interp(np.linspace(0, 1, n), np.linspace(0, 1, len(cols)), cols))[:, None] * np.clip(.93 + w * 1.6, .66, 1); girth = round(max(1, R.max() * 6.28 * uv * 4)) / 4
    m.add(mat, P.reshape(-1, 3), [(i * k + j, i * k + j + 1, i * k + k + j + 1, i * k + k + j) for i in range(n - 1) for j in range(segs)], np.stack([np.broadcast_to(np.linspace(0, girth, k), R.shape), np.broadcast_to(-Y * uv, R.shape)], -1).reshape(-1, 2), N.reshape(-1, 3), c.reshape(-1)[:, None] * np.ones(3)); return P
def strap(m, mat, f, ax, y0, y1, off, thick, **k):
    """Belt or cuff hugging the anatomy, with rolled top and bottom edges."""
    t = np.linspace(0, 1, 9); drape(m, mat, f, ax, np.concatenate([[y0], y0 + (y1 - y0) * t, [y1]]), np.concatenate([[off - .004], off + thick * (1 - np.abs(2 * t - 1) ** 6), [off - .004]]), **k)
def hoop(m, mat, f, ax, y, off, r, tilt=0, ph=0., col=(1, 1, 1)): a = np.linspace(0, 2 * pi, 49); yy = y + tilt * np.sin(a + ph); m.tube(mat, around(ax, yy, a, radius(f, ax, yy, a) + off), [r] * 49, 6, cap=False, col=col)
def carve(m, mat, f, lo, hi, vox=.0016, col=None, uv=6.):
    """Mesh a sculpted volume directly (hands, feet), with normals taken from the volume itself."""
    import openvdb as vdb; lo, hi = A(*lo), A(*hi); n = np.ceil((hi - lo) / vox).astype(int); G = np.stack(np.meshgrid(*[lo[i] + np.arange(n[i]) * vox for i in range(3)], indexing="ij"), -1); g = vdb.FloatGrid(1.); g.copyFromArray(np.clip(f(G) / vox, -4, 4).astype(np.float32)); P, Q = g.convertToQuads(0.); P = lo + P * vox; e = .0009
    N = nrm(np.stack([f(P + A(*(np.eye(3)[i] * e))) - f(P - A(*(np.eye(3)[i] * e))) for i in range(3)], -1)); m.add(mat, P, Q.tolist(), P[:, [2, 1]] * uv, N, np.ones(3) if col is None else col(P))
BAX = (lambda y: 0 * y, lambda y: 0 * y)

# the body under the coat, and the coat itself: (y, half width, half depth, z offset)
COAT = np.array([(.372, .098, .094, -.016, 40), (.352, .150, .112, -.014, 36), (.318, .216, .118, -.010, 33), (.262, .246, .128, -.006, 31), (.16, .222, .136, .0, 30), (.02, .196, .136, -.002, 31), (-.13, .200, .146, -.008, 34), (-.27, .288, .210, -.040, 38), (-.42, .322, .282, -.074, 42), (-.56, .348, .328, -.092, 45), (-.70, .384, .358, -.098, 47)])
def coat(k, a, off=0., folds=True):
    """Point on the haori: k 0 neck .. 1 hem, a -1..1 round the back from front edge to front edge."""
    k, a = np.asarray(k, float), np.asarray(a, float); y, rx, rz, cz, gap = (np.interp(k, np.linspace(0, 1, 60), COATS[:, i]) for i in range(5)); th = np.radians(180 + a * (180 - gap)); low = np.clip((k - .30) / .7, 0, 1) ** 1.3
    f = 1 + (low * (.052 * np.sin(a * 17 + .6 + .5 * np.sin(k * 5)) + .026 * np.sin(a * 31 + 2 + k * 2) + .013 * ridge(a * 27 + 3 * np.sin(k * 4))) + .012 * bump(k, .40, .10) * ridge(a * 15 + k * 16) + .010 * bump(k, .22, .08) * ridge(a * 9 - k * 22) + .010 * np.sin(a * 11 + k * 5) * np.clip(k * 3, 0, 1) if folds else 0)
    x, z = rx * f * np.sin(th), cz + rz * f * np.cos(th); R = np.hypot(x, z); ang = np.arctan2(x, z) % (2 * pi); fy, ft = np.clip((y - RY[0]) / (RY[1] - RY[0]), 0, len(RY) - 1.001), ang / (2 * pi) * 180; iy, it = fy.astype(int), np.minimum(ft.astype(int), 179); fy, ft = fy - iy, ft - it
    body = (RB[iy, it] * (1 - ft) + RB[iy, it + 1] * ft) * (1 - fy) + (RB[iy + 1, it] * (1 - ft) + RB[iy + 1, it + 1] * ft) * fy + .020; body = np.where(y < -.30, 0, body); q = -smin(.020, -R, -body) + off      # cloth rests on shoulder blades, lats and chest
    return np.stack([q * np.sin(ang), y - low * .030 * np.cos(a * 17 + .6), q * np.cos(ang)], -1)
q = smooth(np.arange(len(COAT)), COAT, 60); COATS = q[:, 1:]; RY = np.linspace(-.34, .372, 90); RB = radius(body_sdf, BAX, RY[:, None], np.linspace(0, 2 * pi, 181)[None])

def torso():
    m = Fine("Hero_Torso", 81); fold = lambda y, t: .11 * bump(y, -.085, .05) * ridge(t * 2.5 + 1.1 * np.sin(t * 3) + y * 46) + .05 * bump(y, .10, .06) * ridge(np.abs(np.sin(t)) * 5 + y * 40) + .03 * ridge(t * 2 - y * 20)
    drape(m, TUNIC, body_sdf, BAX, np.linspace(.355, -.20, 90), np.full(90, .007), 180, wrk=fold, cols=(1, 1, 1, .8)); drape(m, PANTS, body_sdf, BAX, np.linspace(-.16, -.375, 40), np.linspace(.010, -.004, 40), 150, wrk=lambda y, t: .05 * ridge(t * 3 + y * 24) * bump(y, -.18, .06), cols=(.8, 1, 1))
    def front(x, y, o=0.):
        lo, up = 0., .3
        for _ in range(18): mid = (lo + up) / 2; lo, up = (mid, up) if body_sdf(A(x, y, mid)) < 0 else (lo, mid)
        return A(x, y, lo + .009 + o)
    ys = np.linspace(.30, -.13, 12); ribbon(m, TUNIC, [front(.012, y, .004) for y in ys], .024, (0, .1, 1), .004, cols=(1, .9)); ribbon(m, CRIMSON, [front(.037, y, .004) for y in ys], .0028, (0, .1, 1), .0045)      # placket with a piped edge
    for y in (.255, .175, .095, .015, -.065): m.lathe(BRASS, [(.0135, 0), (.0135, .005), (.009, .009), (0, .010)], 12, front(.012, y, .008), R=np.array([[1, 0, 0], [0, 0, 1], [0, 1, 0]], float), sharp=(1,))
    for s in (-1, 1): ribbon(m, TUNIC, [front(s * .062, .135, .003), front(s * .135, .150, .003)], .017, (s * .4, 0, 1), .005, cols=(1.15, 1)); ribbon(m, TUNIC, [front(s * x, y, .001) for x, y in ((.045, .29), (.075, .16), (.085, 0), (.078, -.12))], .0022, (s * .4, 0, 1), .003, cols=(.5, .5))
    loft(m, TUNIC, [(.320, .098, .092, 0, -.012), (.345, .082, .080, 0, -.010), (.385, .078, .076, 0, -.008), (.388, .070, .068, 0, -.008)], 24, arc=(9, 351), cols=(.9, 1.2, 1.2)); band(m, CRIMSON, .386, .077, .075, .0035, cz=-.008)      # stand collar
    # belt: white cloth wrap, leather, steel maple plate
    strap(m, WRAP, body_sdf, BAX, -.215, -.118, .013, .005, uv=1.2); [hoop(m, WRAP, body_sdf, BAX, y, .017, .0050, .005 * q, q) for y, q in ((-.132, 1), (-.148, -1), (-.200, 1))]
    strap(m, LEATHER, body_sdf, BAX, -.196, -.158, .021, .004); bz = front(0, -.176)[2] + .012; m.box(BRASS, (0, -.176, bz), (.092, .064, .018), bev=.008); m.box(STEEL, (0, -.176, bz + .010), (.070, .044, .008), bev=.004); m.box(RUNE, (0, -.176, bz + .015), (.017, .017, .004), np.array([[.707, -.707, 0], [.707, .707, 0], [0, 0, 1]]), bev=.001, jitter=0)
    for s, L in ((-1, .30), (1, .24)): k = np.linspace(0, 1, 9); P = np.stack([A(-.105 + s * (.018 + .022 * q), -.20 - L * q, .125 + .050 * q + .010 * sin(q * 5 + s)) for q in k]); ribbon(m, CRIMSON, P, .017 + .008 * k, (-.35, .15, 1), .004, cols=(.85, 1.1))      # crimson cord tails
    m.tube(CRIMSON, [A(-.128, -.185, .122), A(-.105, -.170, .142), A(-.082, -.185, .138)], [.013, .018, .013], 8)
    # haori: open front, folds deepening to the hem, crimson lining, contrast collar band
    nk, na = 90, 241; K, G = np.meshgrid(np.linspace(0, 1, nk), np.linspace(-1, 1, na), indexing="ij"); P = coat(K, G); O = P - np.stack([0 * K, P[..., 1] + .06, 0 * K - .02], -1); UV = np.stack([G * .5 + .5, 1 - K ** .92], -1); fold = np.sin(G * 17 + .6) * np.clip((K - .3) / .7, 0, 1)
    W = np.clip((K - .42) / .58, 0, 1) ** 1.6; sheet(m, HAORI, P, UV, np.clip(.86 + .14 * fold + .05 * np.sin(G * 31 + 2 + K * 2) * (K > .3), 0, 1), W, O); sheet(m, LINING, coat(K, G, -.007), UV * 2, .62 + .15 * fold, W, O, -1)
    for s in (-1, 1):
        k = np.linspace(0, 1, 110); e = coat(k, s * np.ones(110)); i = coat(k, s * np.full(110, .93)); S = nrm(i - e); nn = nrm(np.cross(np.gradient(e, axis=0), S)); nn = nn * np.sign((nn * (e - A(0, 0, -.05) * 1 - e * A(0, 1, 0))).sum(1))[:, None]; w = np.clip((k - .42) / .58, 0, 1) ** 1.6
        for a, b, t, mat, c in ((-.012, .034, .007, TUNIC, 1.), (.034, .040, .008, BRASS, 1.)):
            for d in (1, -1): sheet(m, mat, np.stack([e + S * a + nn * t * d, e + S * b + nn * t * d], 1), np.stack([np.tile([0, .05], (110, 1)), np.repeat(k[:, None], 2, 1)], -1), c, np.repeat(w[:, None], 2, 1), np.repeat(nn[:, None], 2, 1) * d)
            m.tube(mat, e + S * a, [t * 1.05] * 110, 6, col=(c * .85,) * 3, W=w)
            if mat == TUNIC: [sheet(m, BRASS, np.stack([e + S * .026 + nn * .0078, e + S * .0275 + nn * .0078], 1)[i:i + 2], np.zeros((2, 2, 2)), .9, np.repeat(w[:, None], 2, 1)[i:i + 2], np.repeat(nn[:, None], 2, 1)[i:i + 2]) for i in range(8, 108, 3)]      # running stitch
            sheet(m, mat, np.stack([e + S * a + nn * t, e + S * a - nn * t], 1), np.zeros((110, 2, 2)), c * .85, np.repeat(w[:, None], 2, 1), np.repeat(-S[:, None], 2, 1))
    for a0, k0, k1 in ((0, .06, .97), (-.40, .20, .97), (.40, .20, .97)): kk = np.linspace(k0, k1, 90); m.tube(TUNIC, coat(kk, 0 * kk + a0, .0006), [.0017] * 90, 6, col=(.8, .8, .8), W=np.clip((kk - .42) / .58, 0, 1) ** 1.6)      # tailored back seams
    aa = np.linspace(-.62, .62, 90); m.tube(TUNIC, coat(.235 + .035 * np.cos(aa * 5) * 0 - .05 * np.abs(aa), aa, .0006), [.0017] * 90, 6, col=(.8, .8, .8))
    a = np.linspace(-1, 1, 65); C = coat(0 * a, a); m.tube(TUNIC, C + A(0, .004, 0), [.017] * 65, 8); m.tube(BRASS, coat(0 * a + .035, a, .006), [.0045] * 65, 6); a = np.linspace(-1, 1, 289); H = coat(0 * a + 1, a, -.0035); T = nrm(np.gradient(H, axis=0)); w = 9; an = np.linspace(0, 2 * pi, 9); O_ = nrm(H * A(1, 0, 1)); HP = H[:, None] + .0062 * (np.cos(an)[None, :, None] * O_[:, None] + np.sin(an)[None, :, None] * UP); sheet(m, HAORI, HP, np.stack([np.repeat(a[:, None] * .5 + .5, 9, 1), np.full((289, 9), .012)], -1), .92, 1., HP - H[:, None])      # rolled hem
    def cn(k, a, o): e = 1e-3; n = nrm(np.cross(coat(k + e, a, 0, False) - coat(k - e, a, 0, False), coat(k, a + e, 0, False) - coat(k, a - e, 0, False))); p = coat(k, a, 0, False); n = n * np.sign((n * (p - A(0, .05, -.02))).sum(1))[:, None]; return p + n * o, n
    k = np.linspace(.075, .50, 26); a = np.linspace(.60, -.90, 26)      # harness for the greatsword runs over the coat
    P, N = cn(k, a, .013); ribbon(m, LEATHER, P, .021, N, .006, cols=(1.1, .9), stitch=WRAP); P2, N2 = cn(np.linspace(.075, .20, 26), np.linspace(.60, .98, 26), .013); ribbon(m, LEATHER, P2, .021, N2, .006, stitch=WRAP)
    p0, p1 = P2[-1], P[-1]; B = [front(np.clip(p0[0] + (p1[0] - p0[0]) * q, -.2, .2), p0[1] + (p1[1] - p0[1]) * q, .016) for q in np.linspace(.12, .88, 14)]; ribbon(m, LEATHER, [p0] + B + [p1], .021, [N2[-1]] + [nrm(A(b[0] * 2.2, 0, 1)) for b in B] + [N[-1]], .006, cols=(.95, 1.05), stitch=WRAP); m.box(BRASS, B[5] + A(0, 0, .007), (.050, .052, .010), frame(nrm(A(B[5][0] * 2, 0, 1))), bev=.004)
    q, d = P[7], N[7]; R = frame(d); m.box(STEEL, q + d * .010, (.085, .085, .020), R, bev=.008); m.box(BRASS, q + d * .020, (.050, .050, .012), R, bev=.005)
    for y, r, kk, ph in ((.334, .124, .038, 0), (.370, .104, .031, 1.9)):      # scarf: two loose turns, bunched into soft lengthwise folds
        t = np.linspace(pi, 3 * pi + .25, 110); C = np.stack([r * np.sin(t), y + .016 * np.sin(t + ph) - .016 * np.cos(t), r * .94 * np.cos(t) - .010], -1); T = nrm(np.gradient(C, axis=0)); R = nrm(C * A(1, 0, 1) + A(0, 0, .010)); U = np.cross(T, R); an = np.linspace(0, 2 * pi, 41)[None]; t = t[:, None]
        q = 1 + .12 * np.sin(3 * t + ph) + .15 * (np.abs(np.sin(an * 2.5 + .9 * np.sin(t * 1.5 + ph))) ** .7 - .5) + .06 * np.sin(an * 9 + 2 * np.sin(t * 2)) + .035 * ridge(t * 6 + an * 2); PP = C[:, None] + (kk * q)[..., None] * (np.cos(an)[..., None] * R[:, None] * .92 + np.sin(an)[..., None] * U[:, None] * 1.08); sheet(m, CRIMSON, PP, np.stack([an / 6.28 * .35 + 0 * t, t * r * 1.5 + 0 * an], -1), np.clip(.62 + .42 * (q - .75), .5, 1) * (.92 if ph == 0 else 1), None, PP - C[:, None])
    m.export()

BASE = os.path.join(os.path.dirname(os.path.abspath(__file__)), "base")
STYLE = 1.      # 1: the in-game stylised face, 0: the real human head untouched (build_rigged_hero.py lowers it)
def head_warp(P, eye):
    """Pushes the realistic CC0 head (see extract_base_head.py) toward the game's style: bigger eyes, slimmer nose and mouth, tapered jaw."""
    P = P.copy(); sx = np.where(P[:, 0] < 0, -1, 1); Q = P * np.stack([sx, 1 + 0 * sx, 1 + 0 * sx], -1); st = lambda a, b, v: (lambda t: t * t * (3 - 2 * t))(np.clip((v - a) / (b - a), 0, 1))
    front = st(.045, .075, Q[:, 2]); g = np.exp(-(((Q[:, 0] - eye[0]) / .026) ** 2 + ((Q[:, 1] - eye[1]) / .021) ** 2) ** 1.5) * front; d = Q - eye; Q += d * g[:, None] * A(.20, .27, .20); Q[:, 1] += .0020 * np.clip(d[:, 0] / .017, -1.2, 1.2) * g; Q[:, 2] -= .0024 * g
    Q[:, 0] *= 1 - .20 * np.exp(-((P[:, 1] + .046) / .026) ** 2) * st(.040, .020, Q[:, 0]) * st(.080, .100, P[:, 2]); Q[:, 0] *= 1 - .13 * np.exp(-((P[:, 1] + .092) / .016) ** 2) * st(.060, .030, Q[:, 0]) * front; Q[:, 0] *= 1 - .07 * st(-.055, -.125, P[:, 1]) * st(-.02, .03, P[:, 2]); return P + STYLE * (Q * np.stack([sx, 1 + 0 * sx, 1 + 0 * sx], -1) - P)
def head():
    from mathutils.bvhtree import BVHTree; from mathutils import Vector
    m = Fine("Hero_Head", 82); rng = m.rng; j = lambda k: (rng.random() - .5) * k; D = np.load(os.path.join(BASE, "hero_head.npz")); P0, F, eye, er = D["P"].astype(float), D["F"], D["eye"], float(D["r"][0]) * (1 + .20 * STYLE)
    c0 = P0[F].mean(1); F = F[~((c0[:, 1] < -.150) & (np.hypot(c0[:, 0], c0[:, 2] + .02) > .098))]; u, inv = np.unique(F, return_inverse=True); P0, F = P0[u], inv.reshape(F.shape)      # shoulders are hidden by the scarf
    ang = lambda q: np.degrees(np.arctan2(np.abs(q[..., 0]), q[..., 2] + .030)); line = lambda q: np.interp(ang(q), [0, 22, 40, 52, 62, 70, 76, 84, 112, 122, 134, 180], [.078, .086, .080, .062, .036, .014, .006, .024, .024, -.030, -.078, -.090]); hairy = lambda q: (q[..., 1] > line(q)) & ~((np.abs(q[..., 0]) > .0935) & (q[..., 1] < .020))      # natural hairline: temples, sideburns, round the ears, nape
    P = head_warp(P0, eye); fn = np.cross(P[F[:, 2]] - P[F[:, 0]], P[F[:, 3]] - P[F[:, 1]]); N = np.zeros_like(P); [np.add.at(N, F[:, k], fn) for k in range(4)]; N = nrm(N); N = N * np.sign((N * (P - A(0, -.02, -.02))).sum()); T = BVHTree.FromPolygons(P.tolist(), F.tolist())
    a = np.arange(14) * 2.39996; h = (np.arange(14) + .5) / 14; R = np.stack([np.sqrt(1 - h * h) * np.cos(a), np.sqrt(1 - h * h) * np.sin(a), h], -1); near = np.zeros(len(P))      # baked contact shade
    for i, (p, n) in enumerate(zip(P, N)): t = nrm(np.cross(n, A(.31, .8, .52))); b = np.cross(n, t); near[i] = sum(T.ray_cast(Vector(p + n * .0008), Vector(t * r[0] + b * r[1] + n * r[2]), .024)[0] is not None for r in R) / 14
    ao = np.clip(1.04 - .62 * near, .5, 1) * np.clip(.90 + (P[:, 1] + .150) * 5, .55, 1)
    ax = np.abs(P0[:, 0]); G = lambda cx, cy, rx, ry: np.exp(-((ax - cx) / rx) ** 2 - ((P0[:, 1] - cy) / ry) ** 2); keep = np.clip(G(0, -.035, .024, .036) + G(.039, -.006, .026, .014) + G(0, -.092, .036, .016) + (ax > .088), 0, 1)[:, None]; N = nrm(N + (.95 - .85 * keep) * nrm(P * A(1, .8, 1) - A(0, -.01, -.03)))      # broad clean light shapes on cheeks and brow, crisp ones at the features
    H = hairy(P0[F].mean(1)); m.add(FACE, P, F[~H].tolist(), np.stack([P0[:, 0] / .26 + .5, np.clip((P0[:, 1] + .18) / .34, .01, .99)], -1), N, ao[:, None] * A(1, .96, .94) + (1 - A(1, .96, .94)) * ao[:, None] ** 3)
    m.add(HAIR, P + N * .0012, F[H].tolist(), np.stack([np.arctan2(P[:, 0], P[:, 2] + .03) * 1.2, .05 + 0 * P[:, 1]], -1), N, np.full((len(P), 3), .72))
    def skin(x, y, o=0.): h = T.ray_cast(Vector((x, y, .3)), Vector((0, 0, -1)))[0]; return A(x, y, (h[2] if h else .08) + o)
    for s in (-1, 1):
        c = eye * A(s, 1, 1) - A(0, 0, .0024); q = np.linspace(-1, 1, 33); U, V = np.meshgrid(q, q, indexing="ij"); X = np.stack([U, V, np.sqrt(np.maximum(1.0 - .92 * (U ** 2 + V ** 2), .02))], -1) * er * A(.96, .96, 1); sheet(m, EYEB, c + X, np.stack([U * .5 + .5, V * .5 + .5], -1), 1, None, X)
        def lid(ex, up): return A(eye[0] + .0170 * ex, (-.0093 + .0013 * ex + .0080 * (1 - np.abs(ex) ** 2.2)) if up else (-.0093 + .0013 * ex - .0040 * (1 - np.abs(ex) ** 2.4)), eye[2] + .012)
        def on(q): w = head_warp(q[None], eye)[0]; d = w[:2] - c[:2] * A(s, 1); return A(s * w[0], w[1], max(skin(s * w[0], w[1] + .0006)[2], c[2] + np.sqrt(max(er ** 2 - d @ d, 1e-6))))
        t = np.linspace(-.98, 1, 26); L = np.array([on(lid(e, True)) for e in t]); L[:, 2] = np.convolve(np.pad(L[:, 2], 2, mode="edge"), np.ones(5) / 5, "valid") + .0006; wing = L[-1] + np.stack([s * np.linspace(.0008, .0050, 5), np.linspace(.0002, .0018, 5), -np.linspace(.0008, .0045, 5)], -1); m.tube(HAIR, np.vstack([L, wing]), np.concatenate([np.interp(t, [-.98, -.4, .6, 1], [.0005, .0013, .0019, .0017]), np.linspace(.0014, .0002, 5)]), 6, col=(.55, .45, .5))      # upper lash line
        for i in range(17):      # brows: thick, low and angled, in overlapping strokes along the ridge
            t = i / 16; bx = .0125 + .0440 * t; by = .0085 + .0150 * t - .0170 * max(0, t - .64) ** 1.3 * 2; L_ = .0125 * (1 - .25 * t); up_ = .0050 * (1 - t) ** 1.5; b0 = lambda x_, y_: skin(s * x_, y_, .0004); m.tube(HAIR, [b0(bx, by - .0026 * (1 - t)), b0(bx + L_ * .5, by + up_ * .7 + .0010), b0(bx + L_, by + up_ + .0004)], [.0025 * (1 - .5 * t), .0028 * (1 - .5 * t), .0004], 5, col=(.62, .5, .52))
        lobe = P[(P[:, 0] * s > .088) & (P[:, 1] < -.02)]; lobe = lobe[lobe[:, 1].argmin()]; m.lathe(BRASS, [(.0034, 0), (.0034, .0020), (0, .0034)], 10, lobe + A(s * .003, .006, .003), R=np.stack([A(0, 0, 1), A(s, 0, 0), A(0, 1, 0)], 1))
    # hair: combed clumps rooted on the scalp and following it, short at the sides, long and lifted on top
    scalp = [(Vector(q), Vector(n)) for q, n in zip(P[F[H]].mean(1), N[F[H]].mean(1))]; rng.shuffle(scalp); roots = []
    for q, n in scalp:
        top = np.clip((q.y - .045) / .050, 0, 1); gap = .0125 + .0070 * top
        if all((q - r).length > gap for r, *_ in roots): roots.append((q, n, top))
    for q, n, top in sorted(roots, key=lambda r: r[0].y):
        q, n = A(*q), nrm(A(*n)); aa = ang(q); front = np.clip((70 - aa) / 40, 0, 1) * top; back = np.clip((aa - 115) / 40, 0, 1); side = (1 - top) * (1 - back)
        flow = top * A(.42, .42 * front, -1.) + side * A(0, -.30, -1.) + (1 - top) * back * A(-q[0] * 5, -1., -.12); flow = flow + A(j(.36), j(.30), j(.2)); d = nrm(flow - n * (flow @ n)); L = (.034 * side + .062 * (1 - top) * back + (.088 + .022 * front) * top) * (1 + j(.36)); lift = .004 * side + .010 * (1 - top) * back + (.017 + .016 * front) * top; hug = .97 * side + .80 * (1 - top) * back + .62 * top; pts = [q - n * .003]
        for k, h in ((.34, .75), (.70, 1.), (1., .85 + .9 * top + .5 * back)):
            r = q + d * L * k; near_, nn, *_ = T.find_nearest(Vector(r)); nn = A(*nn); nn = nn * np.sign(nn @ (A(*near_) - A(0, .02, -.03))); pts.append(r * (1 - hug) + A(*near_) * hug + nn * lift * h)
        clump(m, pts, (.0125 + .0105 * top + .003 * back) * (1 + j(.3)), c=A(0, .02, -.03), th=.34 + .12 * top, tip=min(1., .58 + .27 * top + .10 * front + .16 * back * (1 - top) + j(.12)), v0=.40 * (1 - top), kids=1 if top > .5 else 0, n=12 if top < .5 else 16)
    def root(x, y, o=0.): return skin(x, y, o)
    # quiff: rises off the hairline and rolls to one side; three loose locks fall across the forehead
    for x, y, up_, fwd, sx, L, w in ((-.060, .078, .034, .010, .020, .050, .026), (-.042, .086, .044, .016, .030, .056, .029), (-.022, .087, .052, .022, .036, .060, .031), (-.002, .086, .055, .024, .040, .062, .031), (.018, .087, .051, .022, .040, .058, .030), (.038, .086, .043, .017, .036, .052, .028), (.056, .079, .032, .011, .026, .046, .025)):
        b = root(x, y, -.004); clump(m, (b, b + A(sx * .10, up_ * .62, fwd), b + A(sx * .75, up_ * 1.18, fwd * .55), b + A(sx * 1.55, up_ * 1.02, -L)), w, c=A(0, .02, -.03), tip=1., th=.46, kids=3)
    for x, y, dx, dy, o, w in ((-.030, .088, -.020, -.060, .017, .0135), (-.016, .089, -.012, -.044, .019, .0110), (-.046, .085, -.024, -.052, .013, .0115), (.050, .083, .022, -.050, .012, .0105)):
        b = root(x, y, -.003); e = root(x + dx, y + dy, .006); mid = root(x + dx * .55, y + dy * .42, o); clump(m, (b, b + A(dx * .2, .022, o * 1.1), mid, e), w, c=A(0, .02, -.03), tip=1., th=.40, kids=1)
    m.export()

def hand(m, s, c, grip=False):
    """Jointed hand at rest: metacarpals, thumb pad, knuckles, three bones per finger, fingerless glove."""
    c0 = A(0, 0, c); K = [(A(-.001, -.600, .0300), .0100, (.040, .025, .020), (14, 26, 18), 5), (A(.001, -.605, .0095), .0104, (.045, .029, .021), (18, 32, 20), 1), (A(0, -.601, -.0105), .0098, (.041, .027, .020), (24, 36, 22), -2), (A(-.004, -.591, -.0285), .0086, (.032, .020, .018), (30, 38, 22), -6)]; bones = []
    if grip: K = [(k, r0, L, (50 + 3 * i, 62, 42), 0) for i, (k, r0, L, *_) in enumerate(K)]
    for k, r0, L, cu, sp in K:
        a, pts = 0, [k]
        for l, q in zip(L, cu): a += radians(q); d = A(-sin(a), -cos(a), sin(radians(sp)) * cos(a)); pts.append(pts[-1] + nrm(d) * l)
        bones.append((pts, r0))
    TH = [A(-.004, -.532, .024), A(-.022, -.560, .044), A(-.050, -.578, .042), A(-.066, -.594, .026)] if grip else [A(-.004, -.532, .024), A(-.012, -.566, .046), A(-.018, -.594, .058), A(-.025, -.617, .061)]
    def f(p):
        q = (p - c0) * A(s, 1, 1); palm = [cone(q, (0, -.520, w * .45), k - A(0, .004, 0), .0165, .0115) for (k, *_), w in zip(K, (.030, .010, -.010, -.028))]; d = smin(.012, *palm, ell(q, (-.012, -.556, .024), (.014, .031, .018)), ell(q, (-.011, -.566, -.022), (.012, .032, .014)), ell(q, (0, -.505, 0), (.023, .034, .031)))
        d = d + .003 * np.exp(-((q[..., 1] + .570) / .018) ** 2 - (q[..., 2] / .012) ** 2) * (q[..., 0] < 0); d = smin(.006, d, *[ell(q, k + A(.0060, .002, 0), (.0075, .0095, .0080)) for k, *_ in K]); out = d
        for pts, r0 in bones:
            fg = smin(.003, cone(q, pts[0], pts[1], r0, r0 * .90), cone(q, pts[1], pts[2], r0 * .90, r0 * .80), cone(q, pts[2], pts[3], r0 * .82, r0 * .66)); fg = smin(.004, fg, ell(q, pts[1] + A(.0022, 0, 0), (r0 * .92, r0 * .85, r0 * .92)), ell(q, pts[2] + A(.0016, 0, 0), (r0 * .82, r0 * .75, r0 * .82)))
            for b in (1, 2): e = np.linalg.norm(q - pts[b], axis=-1); fg = fg + .0007 * np.exp(-((q[..., 1] - pts[b][1]) / .0016) ** 2) * (e < .014)      # joint creases
            out = np.minimum(out, smin(.007, d, fg))
        t = smin(.005, cone(q, TH[0], TH[1], .0150, .0122), cone(q, TH[1], TH[2], .0116, .0102), cone(q, TH[2], TH[3], .0106, .0080), ell(q, TH[1] + A(.002, 0, .003), (.0118, .0110, .0118)), ell(q, TH[2] + A(.001, 0, .002), (.0104, .009, .0104))); return np.minimum(out, smin(.012, d, t))
    lo, hi = A(-.075, -.705, c - .060), A(.075, -.470, c + .085); tn = nrm(TH[2] - TH[1]); shade = lambda P: (np.clip(.90 + 7 * (f(P + A(s * .006, .004, .004)) - .002) * 1.4, .62, 1))[:, None] * A(1, .97, .95)
    carve(m, SKIN, f, lo, hi, .0023, shade)
    def glove(p): q = (p - c0) * A(s, 1, 1); cut = np.maximum(-.6135 + .10 * np.abs(q[..., 2] + .0) * (q[..., 2] < -.012) - q[..., 1], ((q - (TH[1] * .35 + TH[2] * .65)) @ tn)); return np.maximum(np.maximum(f(p) - .0028, cut), q[..., 1] + .512)
    carve(m, LEATHER, glove, lo, hi, .0027)
    for pts, r0 in bones + [(TH, .0106)]:      # nails
        d = nrm(pts[3] - pts[2]); b = nrm(np.cross(np.cross(d, A(1, 0, .15) if r0 < .0105 else A(.55, 0, 1)), d)); g = A(s, 1, 1); m.box(SKIN, (pts[3] + b * r0 * .58 - d * .0012) * g + c0, (r0 * 1.02, .0110, .0030), frame(b * g, d * g), bev=.0014, col=(1, .93, .92), jitter=0)
    F = lambda y: 0 * y; hx = (F, lambda y: c + 0 * y); hoop(m, BRASS, glove, hx, -.522, .0010, .0030); hoop(m, LEATHER, glove, hx, -.5165, .0008, .0042); k = K[1][0]; m.box(STEEL, (s * .0185, -.568, c - .001), (.0055, .040, .052), rotY(0), bev=.0025)
    for k, *_ in K[:4]: m.lathe(BRASS, [(.0055, 0), (.0045, .0030), (0, .0042)], 10, (k + A(.0125, .003, 0)) * A(s, 1, 1) + c0, R=frame(UP, A(s, 0, 0))[:, [0, 1, 2]])

def arm(name, s):
    """s -1: full haori sleeve. s +1: sleeve tied up with a cord, forearm armoured for the sword hand."""
    m = Fine(name, 83 + s); ox, z = AX(s); ax = (ox, z); f = arm_sdf(s); full = s < 0;
    drape(m, TUNIC, f, ax, np.linspace(.040, -.505, 110), np.interp(np.linspace(0, 1, 110), [0, .5, .62, 1], [.004, .006, .008, .003]), 110, wrk=lambda y, t: (.10 * bump(y, -.262, .045) + .022) * ridge(y * 58 + 1.4 * np.sin(t * s) + .4 * t))
    # haori sleeve: sits on the deltoid, then hangs from it
    rows, sg = 72, 180; k = np.linspace(0, 1, rows)[:, None]; an = np.linspace(0, 2 * pi, sg + 1)[None]; curve = lambda *v: np.interp(k, np.linspace(0, 1, 200), smooth(np.arange(len(v)), v, 200)[:, 1]); yy = curve(.050, .012, -.18, -.50) if full else curve(.050, .012, -.10, -.232); yy = np.minimum.accumulate(yy, 0)
    rx = curve(.004, .060, .062, .070) if full else curve(.004, .060, .070, .060); rz = curve(.004, .068, .094, .172) if full else curve(.004, .068, .082, .066); cz = curve(0, 0, -.016, -.070) if full else 0 * k; e = lambda v, p: np.sign(v) * np.abs(v) ** p
    X, Z = rx * e(np.sin(an), .86), cz + rz * e(np.cos(an), .92); R, th = np.hypot(X, Z), np.arctan2(X, Z); body = radius(f, ax, np.clip(yy, -.5, .06) + 0 * an, th) + .012; body = np.where(yy < -.30, 0, body); Rm = -smin(.022, -R, -body)
    dr = (.030 * k ** 1.2 * np.sin(an * 4 + 1 + 1.2 * k) + .030 * k * ridge(an * 3 + 4 * k) + .050 * bump(k, .30, .13) * ridge(an * 1.5 + 13 * k)) if full else (.070 * bump(k, .95, .16) * ridge(an * 8) + .050 * bump(k, .55, .25) * ridge(an * 1.5 + 9 * k)); fd = 1 + dr * np.clip(k * 5, 0, 1)
    def grid(off): q = np.maximum(Rm * fd + off, .0005); return np.stack([ox(yy) + q * np.sin(th), yy - (.045 * k ** 3 * np.clip(-np.cos(an), -.3, 1) if full else 0) + 0 * an, q * np.cos(th)], -1)
    P = grid(0); O = P - np.stack([ox(yy) + 0 * an, P[..., 1] - .02, np.where(full, cz * .8, 0) + 0 * an], -1); UV = np.stack([an / 2 / pi * .42 + .08 + 0 * k, ((1 - k) * .74 if full else .62 + .34 * (1 - k)) + 0 * an], -1); W = (k ** 2 * .8 if full else 0 * k) + 0 * an
    sheet(m, HAORI, P, UV, np.clip(.92 + 2.4 * dr, .66, 1), W, O); q = 16; sheet(m, LINING, grid(-.005)[q:], UV[q:] * 2, .62, W[q:], O[q:], -1)
    if full: m.tube(TUNIC, P[-1], [.0070] * (sg + 1), 6, W=W[-1])
    else:
        for y, r in ((-.222, .0075), (-.238, .0068)): hoop(m, CRIMSON, f, ax, y, .020, r, .006, y * 40)
        for q in (-1, 1): e_ = np.linspace(0, 1, 6); ribbon(m, CRIMSON, [A(ox(-.23) + .078 + .012 * t, -.235 - .11 * t, q * (.012 + .022 * t)) for t in e_], .008 + .003 * e_, (1, .1, 0), .002)
        for i, (y0, y1, a, b) in enumerate(((.052, -.030, .058, .098), (.006, -.085, .092, .108), (-.050, -.140, .100, .106))):      # three plates riding on the deltoid, moving with the arm
            t = np.linspace(-1, 1, 45); v = np.linspace(0, 1, 14); PP = np.stack([[A(ox(0) + (a + (b - a) * h ** .6 + .006 * (1 - abs(q)) + .004 * (h > .9)) * cos(q * 1.12), y0 + (y1 - y0) * h ** 1.4 - .022 * q * q, (a + (b - a) * h ** .6 + .006) * sin(q * 1.12)) for q in t] for h in v]); g0 = A(ox(0), -.05, 0)
            sheet(m, STEEL, PP, np.stack([np.repeat(t[None] * .3, 14, 0), np.repeat(v[:, None] * .2 + i * .3, 45, 1)], -1), (.70 + .30 * v)[:, None], None, PP - g0); m.tube(BRASS, PP[-1], [.0056] * 45, 6); m.tube(BRASS, PP[:, 0], [.0040] * 14, 6); m.tube(BRASS, PP[:, -1], [.0040] * 14, 6); l = 3 if i else 5; m.tube(BRASS, PP[l, 3:42] + nrm(PP[l, 3:42] - g0) * .001, [.0016] * 39, 6)
            for q in (5, 39): m.lathe(BRASS, [(.008, 0), (.006, .005), (0, .008)], 8, PP[9, q], R=frame(UP, nrm(PP[9, q] - g0))[:, [0, 1, 2]])
            for q in range(9, 37, 3): g = nrm(PP[8, q] - g0); ribbon(m, CRIMSON, [PP[7, q] + g * .001, PP[9, q] + g * .004, PP[11, q] + g * .001], .0042, g, .0016)      # silk lacing
    # bracer cut to the forearm
    strap(m, LEATHER, f, ax, -.488, -.312, .006, .003, uv=1.2); [hoop(m, CRIMSON, f, ax, y, .012, .0050, .003, y * 30) for y in (-.322, -.330, -.478)]
    def plate(y, q, off): t = np.arctan2(s * np.cos(q), np.sin(q)); return around(ax, y, t, radius(f, ax, y, t) + off)
    t = np.linspace(-1, 1, 33)[None]; v = np.linspace(0, 1, 30)[:, None]
    for off, mat, wd, a, b in ((.0110, BRASS, .98, -.338, -.468), (.0155, STEEL, .82, -.345, -.461)):
        w = wd * (1 - .28 * v); y = a + (b - a) * v - .010 * np.abs(t) * (1 - 2 * v); PP = plate(y, t * w, off + .006 * (1 - np.abs(t))); sheet(m, mat, PP, np.stack([t * .2 + 0 * v, v * .3 + 0 * t], -1), 1. - .25 * np.abs(t) + 0 * v, None, PP - around(ax, y, 0 * y, 0 * y)); [m.tube(mat, e_, [.0026] * len(e_), 6) for e_ in (PP[0], PP[-1], PP[:, 0], PP[:, -1])]
    for v0 in (.2, .5, .8): q = np.linspace(-.8, .8, 25); m.tube(BRASS, plate(-.345 - .116 * v0 - .010 * np.abs(q) * (1 - 2 * v0), q * .82 * (1 - .28 * v0), .0165 + .006 * (1 - np.abs(q))), [.0018] * 25, 6)
    m.export()

def hands():
    for s, n in ((-1, "L"), (1, "R")):
        for grip in (False, True): m = Fine("Hero_Hand" + ("Grip" if grip else "Open") + n, 89 + s); hand(m, s, float(AX(s)[1](-.555)), grip); m.export()

def leg(name, s):
    m = Fine(name, 86 + s); f = leg_sdf(s); ax = (lambda y: 0 * y + s * .002, lambda y: np.interp(-y, [0, .4, .55, .8], [0, .004, -.008, -.006])); ys = np.linspace(.055, -.470, 130)
    drape(m, PANTS, f, ax, ys, np.interp(-ys, [-.06, .02, .10, .26, .36, .415, .445, .462, .47], [.012, .014, .012, .014, .022, .026, .020, .006, .002]), 170, cols=(.95, 1, 1, .8), wrk=lambda y, t: .14 * bump(y, -.425, .030) * ridge(t * 8 + .6 * np.sin(t * 3)) + .12 * bump(y, -.355, .055) * ridge(y * 44 + 1.3 * np.cos(t)) + .07 * bump(y, -.06, .06) * ridge(np.cos(t) * 2.5 + y * 34) + .035 * ridge(t * 2 + s * y * 15) + .05 * np.exp(-(np.sin(t / 2) / .035) ** 2) * bump(y, -.22, .14))      # pressed front crease, knee break, blousing above the ties
    drape(m, WRAP, f, ax, np.linspace(-.445, -.80, 60), np.full(60, .003), 90, cols=(.8, .9)); a = np.linspace(0, 2 * pi, 61)
    for i in range(9): y = -.478 - i * .0335; yy = y + .013 * (-1) ** i * np.sin(a + s); R = radius(f, ax, yy, a); P = around(ax, yy, a, R + .0062); N = nrm(P - around(ax, yy, a, 0 * R) + UP * .010); ribbon(m, WRAP, P, .0195, N, .0030, cols=(.92, 1.06, .92))
    for y in (-.466, -.474, -.748): hoop(m, CRIMSON, f, ax, y, .0105, .0055, .003, y * 50)
    for q in (-1, 1): e = np.linspace(0, 1, 6); ribbon(m, CRIMSON, [A(s * (.072 + .010 * t), -.47 - .085 * t, q * (.010 + .018 * t)) for t in e], .0065 + .003 * e, (s, .1, 0), .002)
    t = np.linspace(-1, 1, 37)[None]; v = np.linspace(0, 1, 50)[:, None]
    for off, g, mat in ((.0120, 1.10, BRASS), (.0165, .95, STEEL)):      # shin guard: knee flare, keel along the tibia
        w = np.interp(v, [0, .10, .22, .6, 1], [.55, .98, .86, .70, .22]) * g; y = -.488 - .235 * v + .5 * (g - 1) * (.5 - v) * .2 + .014 * np.abs(t) * (v < .4) * (1 - v / .4); PP = around(ax, y, t * w, radius(f, ax, y, t * w) + off + .011 * (1 - np.abs(t)) ** 1.3 + .010 * np.clip(1 - v * 7, 0, 1)); sheet(m, mat, PP, np.stack([t * .2 + 0 * v, v * .4 + 0 * t], -1), 1 - .22 * (t > 0) + 0 * v, None, PP - A(0, -.58, -.02)); [m.tube(mat, e, [.0026] * len(e), 6) for e in (PP[0], PP[:, 0], PP[:, -1])]
    for v0 in (.24, .29): w0 = .80 * .95; q = np.linspace(-.9, .9, 25); y = -.488 - .235 * v0 + 0 * q; m.tube(BRASS, around(ax, y, q * w0, radius(f, ax, y, q * w0) + .0172 + .011 * (1 - np.abs(q)) ** 1.3), [.0018] * 25, 6)
    ft = foot_sdf(s); carve(m, TUNIC, ft, (-.060, -.870, -.080), (.060, -.735, .200), .0036, lambda P: np.clip(.72 + 9 * (ft(P + A(0, .010, 0)) - .002), .6, 1)[:, None] * np.ones(3), 1.2); drape(m, TUNIC, lambda p: ft(p), (lambda y: 0 * y, lambda y: 0 * y), np.linspace(-.742, -.770, 8), [.0015, .0045, .005, .005, .005, .005, .0045, .001], 72)      # split-toe tabi
    for y, h, k, mat, c in ((-.868, .012, 1.0, WRAP, .80), (-.878, .010, 1.03, LEATHER, .8)): loft(m, mat, [(y + h / 2 + .001, .01, .02, 0, .055), (y + h / 2, .056 * k, .142 * k, 0, .055), (y - h / 2, .056 * k, .142 * k, 0, .055), (y - h / 2 - .001, .01, .02, 0, .055)], 24, sq=.8, cols=(c, c))
    def top(x, z_):
        lo, up = -.866, -.74
        for _ in range(16): mid = (lo + up) / 2; lo, up = (mid, up) if ft(A(x, mid, z_)) < 0 else (lo, mid)
        return A(x, lo + .0035, z_)
    for q, xs in ((-1, (-.008, -.024, -.038, -.046)), (1, (-.004, .018, .036, .047))): P = [top(s * x, z_) for x, z_ in zip(xs, (.128, .100, .070, .036))]; P = [P[0] - A(0, .016, 0)] + P + [A(s * xs[-1] * 1.08, -.862, .012)]; ribbon(m, CRIMSON, P, .0068, [nrm(A(s * q * .15 * i, 1, .25)) for i in range(6)], .0030)
    hoop(m, CRIMSON, ft, (lambda y: 0 * y, lambda y: 0 * y), -.782, .003, .0048, .008, pi / 2); e = np.linspace(0, 2 * pi, 121); [m.tube(WRAP, [A(.0565 * np.sign(sin(q)) * abs(sin(q)) ** .8, -.868 + .0032 * sin(q * 40 + ph), .055 + .1425 * np.sign(cos(q)) * abs(cos(q)) ** .8 + .0032 * cos(q * 40 + ph)) for q in e], [.0042] * 121, 6, col=(.86, .84, .78)) for ph in (0, pi)]      # braided straw rim
    m.export()

def scarf():
    k = np.linspace(0, 1, 13); m = Fine("Hero_Scarf1", 91)
    for x, sg in ((-.030, -1), (.034, 1)): tail(m, [A(x + sg * .012 * q, .02 - .55 * q, -.012 - .16 * q - .030 * sin(q * pi) + sg * .010 * sin(q * 6)) for q in k], .026 + .008 * k, (sg * .15, .25, -1), sg, False)
    m.export(); m = Fine("Hero_Scarf2", 92)
    for x, sg, L in ((-.042, -1, .46), (.046, 1, .36)): tail(m, [A(x + sg * .040 * q, .02 - L * q, -.012 - .14 * q + sg * .016 * sin(q * 5)) for q in k], .034 + .010 * k, (sg * .15, .25, -1), sg + 2.4 * 0)
    m.export()

def sword():
    """Hilt at the origin, blade up +Y to 2.75, matching BladeTrailTip. One edge (+X), clipped spine, flame temper line."""
    m = Fine("Hero_Sword", 93); ys = np.concatenate([np.linspace(.33, 2.20, 30), np.linspace(2.26, 2.75, 14)]); edge = np.interp(ys, [.33, .50, 1.4, 2.20, 2.45, 2.62, 2.75], [.110, .135, .165, .190, .165, .100, -.030]); spine = np.interp(ys, [.33, .50, 2.16, 2.30, 2.75], [-.105, -.120, -.135, -.115, -.034]); T = np.interp(ys, [.33, 2.2, 2.75], [.036, .026, .004]); v = (ys - .33) / 2.42; w = edge - spine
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
    m.tube(LEATHER, [A(0, y, 0) for y in np.linspace(-.30, .25, 8)], [.025] * 8, 14, col=(.62, .55, .55))
    for sg in (-1, 1): a = np.linspace(0, 7 * 2 * pi, 113); ribbon(m, CRIMSON, [A(.0325 * sin(sg * q), -.285 + .52 * i / 112, .0325 * cos(q)) for i, q in enumerate(a)], .0095, [A(sin(sg * q), 0, cos(q)) for q in a], .0032)      # crossed cord grip
    for y, r in ((.242, .044), (-.295, .040)): m.lathe(BRASS, [(r * .8, -.022), (r, -.015), (r, .015), (r * .8, .022)], 16, (0, y, 0), sharp=(1, 2))
    m.lathe(STEEL, [(.030, -.375), (.043, -.355), (.043, -.325), (.032, -.305)], 8, flat=True); m.box(RUNE, (0, -.342, .042), (.016, .016, .006), np.array([[.707, -.707, 0], [.707, .707, 0], [0, 0, 1]]), bev=.001, jitter=0)
    for sg in (-1, 1): k = np.linspace(0, 1, 7); ribbon(m, CRIMSON, [A(sg * .020 * q, -.372 - (.21 if sg > 0 else .16) * q, sg * .018 * q) for q in k], .010 + .006 * k, (sg * .3, 0, 1), .003, cols=(1, .85))
    m.export()

def edged(m, y0, y1, w, thick, bend, tip=.14, flare=0., n=44):
    """One-edged blade along +Y, edge on +X, bowing back toward -X. Same paint layout as the greatsword."""
    ys = np.linspace(y0, y1, n); t = (ys - y0) / (y1 - y0); c = -bend * t ** 2; ww = w * (1 + flare * np.sin(pi * np.clip(t, 0, 1) ** 1.6)); k = np.clip((1 - t) / tip, 0, 1); spine = c - ww * .5; edge = spine + ww * np.sqrt(np.clip(1 - (1 - k) ** 2, 0, 1)) + .0005; T = thick * np.interp(t, [0, 1 - tip, 1], [1, .75, .12]); w = edge - spine
    cut, dep = (0, .12, .22, .38, .46, .76, 1.), (.55, 1, 1, .6, 1, .9, .03)
    for sz in (-1, 1):
        for i in range(6):
            a, b = spine + w * cut[i], spine + w * cut[i + 1]; V = np.stack([np.stack([a, ys, sz * T * dep[i]], -1), np.stack([b, ys, sz * T * dep[i + 1]], -1)], 1); m.add(BLADE, V.reshape(-1, 3), [(2 * j, 2 * j + 1, 2 * j + 3, 2 * j + 2) for j in range(n - 1)], np.stack([np.stack([np.full_like(t, cut[i]), t], -1), np.stack([np.full_like(t, cut[i + 1]), t], -1)], 1).reshape(-1, 2), None, 1. if i != 2 else .72, out=((-.7, 0, .4, 0, -.2, .35)[i], 0, sz))
    m.add(BLADE, np.stack([np.stack([spine, ys, -T * .55], -1), np.stack([spine, ys, T * .55], -1)], 1).reshape(-1, 3), [(2 * j, 2 * j + 1, 2 * j + 3, 2 * j + 2) for j in range(n - 1)], [(.02, q) for q in t for _ in (0, 1)], None, .8, out=(-1, 0, 0))
def grip(m, y0, y1, r, turns, cord=CRIMSON):
    m.tube(LEATHER, [A(0, y, 0) for y in np.linspace(y0, y1, 8)], [r] * 8, 14, col=(.62, .55, .55))
    for sg in (-1, 1): a = np.linspace(0, turns * 2 * pi, turns * 16 + 1); ribbon(m, cord, [A((r + .006) * sin(sg * q), y0 + .015 + (y1 - y0 - .03) * i / (turns * 16), (r + .006) * cos(q)) for i, q in enumerate(a)], .0085, [A(sin(sg * q), 0, cos(q)) for q in a], .003)
def cap(m, y, r, mat=BRASS): m.lathe(mat, [(r * .7, -.022), (r, -.014), (r, .014), (r * .7, .022)], 16, (0, y, 0), sharp=(1, 2))
def streamers(m, y, L, mat=CRIMSON, w=.010):
    for sg in (-1, 1): k = np.linspace(0, 1, 7); ribbon(m, mat, [A(sg * .022 * q, y - L * (1 if sg > 0 else .75) * q, sg * .02 * q) for q in k], w + .006 * k, (sg * .3, 0, 1), .003, cols=(1, .85))

def katana():
    m = Fine("Hero_Katana", 94); edged(m, .235, 1.40, .072, .0125, .13); grip(m, -.27, .20, .021, 7)
    m.lathe(STEEL, [(.030, .196), (.098, .200), (.104, .208), (.098, .216), (.030, .220)], 24, sharp=(1, 3)); m.lathe(BRASS, [(.104, .202), (.110, .208), (.104, .214)], 24); m.box(BRASS, (-.004, .240, 0), (.082, .040, .032), bev=.006)
    cap(m, .188, .034); cap(m, -.275, .031); streamers(m, -.29, .20); m.export()
def twin():
    m = Fine("Hero_TwinBlade", 95); edged(m, .115, .92, .098, .013, .10, tip=.24, flare=.22); grip(m, -.12, .09, .020, 4, WRAP); cap(m, .098, .034); m.box(BRASS, (.012, .118, 0), (.150, .026, .040), bev=.008)
    m.tube(BRASS, [A(.036 * cos(a), -.165 + .036 * sin(a), 0) for a in np.linspace(0, 2 * pi, 21)], [.0075] * 21, 8, cap=False); cap(m, -.125, .028); streamers(m, -.20, .17); m.export()
def naginata():
    m = Fine("Hero_Naginata", 96); edged(m, .99, 1.62, .092, .015, .15, tip=.22, flare=.30)
    m.tube(LEATHER, [A(0, y, 0) for y in np.linspace(-1.05, .95, 16)], [.0215] * 16, 14, col=(.50, .40, .42))
    for y in (.92, .80, .34, -.42, -.98): cap(m, y, .031)
    m.lathe(BRASS, [(.028, .93), (.052, .955), (.052, .975), (.030, 1.0)], 16, sharp=(1, 2)); m.lathe(STEEL, [(.004, -1.16), (.030, -1.07), (.026, -1.02)], 12)
    for a, b in ((-.40, -.08), (.02, .32)): q = np.linspace(0, 14 * pi, 113); ribbon(m, CRIMSON, [A(.0255 * sin(v), a + (b - a) * i / 112, .0255 * cos(v)) for i, v in enumerate(q)], .0125, [A(sin(v), 0, cos(v)) for v in q], .003)
    for i in range(14): a = i * 2 * pi / 14; k = np.linspace(0, 1, 6); m.tube(CRIMSON, [A((.026 + .055 * v ** .7) * cos(a), .93 - .19 * v, (.026 + .055 * v ** .7) * sin(a)) for v in k], .010 * (1 - k ** 3) + .002, 6, cap=False)
    m.export()
def mask():
    """Horned war mask for the duelist, shaped over the hero's own face so it always fits."""
    import bpy; from mathutils.bvhtree import BVHTree; from mathutils import Vector
    before = set(bpy.data.objects); bpy.ops.import_scene.fbx(filepath=os.path.join(env.OUT, "Hero_Head.fbx")); o = next(x for x in bpy.data.objects if x not in before and x.type == "MESH"); me = o.data; names = [s.name for s in o.material_slots]; fi = next(i for i, x in enumerate(names) if "Face" in x)
    V = np.array([tuple(o.matrix_world @ v.co) for v in me.vertices]); F = [tuple(p.vertices) for p in me.polygons if p.material_index == fi]; used = V[sorted({i for f in F for i in f})]; print("FACE", used.min(0), used.max(0))
    up = 1 if np.ptp(used[:, 1]) > np.ptp(used[:, 2]) else 2
    if up == 2: V = np.stack([V[:, 0], V[:, 2], -V[:, 1]], -1)
    used = V[sorted({i for f in F for i in f})]; tree = BVHTree.FromPolygons([tuple(v) for v in V], F); zc = 0.
    lo = used[used[:, 2] > used[:, 2].max() * .5]; y0, y1 = lo[:, 1].min(), used[:, 1].max(); print("Y", y0, y1, "Z", used[:, 2].max())
    chin, brow = y0 + .035, y0 + .235
    def at(th, y, off):
        d = Vector((sin(th), 0, cos(th))); h = tree.ray_cast(Vector((0, y, zc)) + d * .5, -d); r = .5 - h[3] if h[0] is not None else .09; return A(sin(th) * (r + off), y, zc + cos(th) * (r + off))
    m = Fine("Hero_WarMask", 97); nu, nv = 41, 27; th = np.radians(np.linspace(-78, 78, nu)); ys = np.linspace(chin, brow, nv); R = np.array([[np.linalg.norm(at(a, y, 0) - A(0, y, zc)) for a in th] for y in ys])
    for _ in range(3): R[1:-1, 1:-1] = np.maximum(R[1:-1, 1:-1], (R[:-2, 1:-1] + R[2:, 1:-1] + R[1:-1, :-2] + R[1:-1, 2:]) / 4)
    u = th[None] / th.max(); v = np.linspace(0, 1, nv)[:, None]; relief = .013 + .014 * np.exp(-((v - .80 + .22 * np.abs(u)) / .07) ** 2) * (np.abs(u) < .8) + .010 * np.exp(-((v - .42) / .10) ** 2 - ((np.abs(u) - .45) / .20) ** 2) - .006 * np.exp(-((v - .22) / .05) ** 2) * (np.abs(u) < .5)
    P = np.stack([np.sin(th)[None] * (R + relief), np.repeat(ys[:, None], nu, 1), zc + np.cos(th)[None] * (R + relief)], -1); q = lambda i, j: i * nu + j
    m.add(STEEL, P.reshape(-1, 3), [(q(i, j), q(i, j + 1), q(i + 1, j + 1), q(i + 1, j)) for i in range(nv - 1) for j in range(nu - 1)], np.stack([np.broadcast_to(u, (nv, nu)), np.broadcast_to(v, (nv, nu))], -1).reshape(-1, 2), None, .62, out=(0, 0, 1))
    on = lambda a, w_, off: at(np.radians(a), chin + (brow - chin) * w_, off)
    for sg in (-1, 1):
        k = np.linspace(0, 1, 7); m.tube(RUNE, [on(sg * (13 + 27 * t), .60 + .10 * t, .021) for t in k], .0075 * np.sin(pi * np.clip(k, .08, .95)) + .001, 8)      # burning eye slits
        m.tube(BRASS, [on(sg * (4 + 46 * t), .74 + .16 * t, .027) for t in k], .0085 * (1 - .6 * k), 8)
        b = on(sg * 27, .97, .012); k = np.linspace(0, 1, 12); m.tube(WRAP, [b + A(sg * (.055 * sin(t * 2.0) + .012 * t), .175 * t ** 1.1, .040 * sin(t * 2.6)) for t in k], .0185 * (1 - k ** 1.3) + .001, 12, col=np.outer(np.linspace(.45, 1.1, 12), np.ones(3)))
        b = on(sg * 15, .20, .016); m.tube(WRAP, [b, b + A(0, .018, .006), b + A(-sg * .002, .040, .004)], [.0065, .0045, .0006], 8)
    m.tube(BRASS, [P[0, j] for j in range(nu)], [.006] * nu, 8); m.tube(BRASS, [P[-1, j] for j in range(nu)], [.007] * nu, 8)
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

PARTS = {"torso": torso, "head": head, "arms": lambda: (arm("Hero_ArmL", -1), arm("Hero_ArmR", 1)), "hands": hands, "legs": lambda: (leg("Hero_LegL", -1), leg("Hero_LegR", 1)), "scarf": scarf, "sword": sword, "weapons": lambda: (katana(), twin(), naginata()), "mask": mask, "dummy": dummy}
if __name__ == "__main__":
    for key in (sys.argv[sys.argv.index("--") + 1:] if "--" in sys.argv else PARTS): PARTS[key]()
