"""Skinned hero on a real human body, bound to the 77-joint SOMA skeleton, for generated or captured motion.

Run:  /Applications/Blender.app/Contents/MacOS/Blender -b --factory-startup --python ArtSource/build_rigged_hero.py
Needs ArtSource/base/human_body.npz (fit_body.py). Clothes reuse the modelling code in build_characters.py, which works on upright limbs;
each part is modelled around the real limb in that upright space and carried back onto the body with the body's own skin weights.
"""
import os, sys, colorsys
sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
import build_characters as bc
from build_characters import *
from fit_body import soma77, armature, conv
from mathutils.kdtree import KDTree
from mathutils.bvhtree import BVHTree
from mathutils import Vector
bc.STYLE = .22
OUTDIR = os.path.join(ROOT, "Assets/Art/Characters/Rigged"); CACHE = os.path.join(HERE := os.path.dirname(os.path.abspath(__file__)), "base")
B = np.load(os.path.join(CACHE, "human_body.npz")); BP, BF, BW = B["P"].astype(float), B["F"], B["W"].astype(float); NAMES = [str(n) for n in B["names"]]; IX = {n: i for i, n in enumerate(NAMES)}; J = dict(zip(NAMES, B["J"])); PAR = dict(soma77())
SIDE = {-1: "Left", 1: "Right"}

# ---------- the upright modelling space of each part ----------
def turn(a, b):
    a, b = nrm(a), nrm(b); v = np.cross(a, b); c = a @ b; K = np.array([[0, -v[2], v[1]], [v[2], 0, -v[0]], [-v[1], v[0], 0]]); return np.eye(3) + K + K @ K / (1 + c)
def bone(src, R, scale, dst): M = np.eye(4); M[:3, :3] = np.diag(scale) @ R; M[:3, 3] = A(*dst) - M[:3, :3] @ src; return M
def part_maps():
    parts = {"torso": {n: bone(A(0, 1.18, 0), np.eye(3), (1, 1, 1), (0, 0, 0)) for n in ("Hips", "Spine1", "Spine2", "Chest", "Neck1", "Neck2", "Head", "LeftShoulder", "RightShoulder")}}; D = A(0, -1, 0)
    for s, n in SIDE.items():
        a, e, w = J[n + "Arm"], J[n + "ForeArm"], J[n + "Hand"]; R1, R2 = turn(e - a, D), turn(w - e, D); hand = bone(w, R2, (1, 1, 1), (0, -.505, 0))
        parts["arm%d" % s] = {n + "Arm": bone(a, R1, (1, .265 / np.linalg.norm(e - a), 1), (0, 0, 0)), n + "ForeArm": bone(e, R2, (1, .24 / np.linalg.norm(w - e), 1), (0, -.265, 0)), **{k: hand for k in NAMES if k.startswith(n + "Hand")}}
        h, k, f, t = (J[n + q] for q in ("Leg", "Shin", "Foot", "ToeBase")); R1, R2 = turn(k - h, D), turn(f - k, D); d = (t - f) * A(1, 0, 1); a = np.arctan2(d[0], d[2]); foot = bone(f, rotY(np.degrees(-a)), (1, .08 / .09, 1), (0, -.80, 0))
        parts["leg%d" % s] = {n + "Leg": bone(h, R1, (1, .42 / np.linalg.norm(k - h), 1), (0, 0, 0)), n + "Shin": bone(k, R2, (1, .38 / np.linalg.norm(f - k), 1), (0, -.42, 0)), n + "Foot": foot, n + "ToeBase": foot, n + "ToeEnd": foot}
    return parts
class Part:
    def __init__(s, bones):
        s.ix = [IX[n] for n in bones]; s.M = np.stack(list(bones.values())); w = BW[:, s.ix]; tot = w.sum(1); s.keep = np.where(tot > .02)[0]; s.w = w[s.keep] / tot[s.keep, None]
        s.P = np.einsum("nij,nj->ni", np.einsum("nb,bij->nij", s.w, s.M), np.column_stack([BP[s.keep], np.ones(len(s.keep))]))[:, :3]
        solid = tot > .5; m = -np.ones(len(BP), int); m[s.keep] = np.arange(len(s.keep)); s.F = m[BF[solid[BF].all(1)]]; s.kd = KDTree(len(s.P)); [s.kd.insert(p, i) for i, p in enumerate(s.P)]; s.kd.balance()
    def table(s, y0, y1, ny=170, nt=180):
        """Outer surface of the real limb as radius(y, angle) about the part's axis."""
        T = BVHTree.FromPolygons(s.P.tolist(), s.F.tolist()); ys = np.linspace(y0, y1, ny); R = np.full((ny, nt), np.nan)
        for i, y in enumerate(ys):
            for j in range(nt):
                a = 2 * pi * j / nt; d = A(sin(a), 0, cos(a)); o = d * .4 + A(0, y, 0); p, n, *_ = T.ray_cast(Vector(o), Vector(-d), .4)
                if p is not None and n.dot(Vector(d)) > .05: R[i, j] = A(*p) @ d
        ok = ~np.isnan(R); R0 = np.where(ok, R, 0.); w = ok.astype(float)
        blur = lambda q, k: sum(np.roll(q, d, 1) * g for d, g in zip(range(-3 * k, 3 * k + 1), np.exp(-.5 * (np.arange(-3 * k, 3 * k + 1) / k) ** 2)))
        def vblur(q, k): g = np.exp(-.5 * (np.arange(-3 * k, 3 * k + 1) / k) ** 2); p = np.pad(q, ((3 * k, 3 * k), (0, 0)), mode="edge"); return sum(p[i:i + ny] * g[i] for i in range(6 * k + 1))
        for k in (2, 5, 10, 20, 40): n_, d_ = vblur(blur(R0 * w, k), k), vblur(blur(w, k), k); fill = np.isnan(R) & (d_ > .3); R[fill] = (n_ / np.maximum(d_, 1e-9))[fill]
        R = np.nan_to_num(R, nan=np.nanmedian(R)); soft = vblur(blur(np.ones_like(R), 1), 1); R = vblur(blur(R, 1), 1) / soft; s.ys, s.R = ys, np.column_stack([R, R[:, 0]]); nt_ = nt
        def f(p):
            r = np.hypot(p[..., 0], p[..., 2]); a = (np.arctan2(p[..., 0], p[..., 2]) % (2 * pi)) / (2 * pi) * nt_; y = np.clip((p[..., 1] - y0) / (y1 - y0) * (ny - 1), 0, ny - 1.001); i, j = y.astype(int), np.minimum(a.astype(int), nt_ - 1); u, v = y - i, a - j
            return r - ((s.R[i, j] * (1 - v) + s.R[i, j + 1] * v) * (1 - u) + (s.R[i + 1, j] * (1 - v) + s.R[i + 1, j + 1] * v) * u)
        return f
    def home(s, P, N):
        """Part space -> the body's rest pose."""
        w = np.zeros((len(P), len(s.ix)))
        for i, p in enumerate(P):
            for _, k, d in s.kd.find_n(p, 6): w[i] += s.w[k] / (d + .004) ** 2
        w /= w.sum(1, keepdims=True); M = np.linalg.inv(np.einsum("nb,bij->nij", w, s.M)); Q = np.einsum("nij,nj->ni", M, np.column_stack([P, np.ones(len(P))]))[:, :3]; return Q, nrm(np.einsum("nji,nj->ni", np.linalg.inv(M[:, :3, :3]), N))
PARTS_ = {k: Part(v) for k, v in part_maps().items()}
torso_f = PARTS_["torso"].table(-.42, .40); ARM = {s: PARTS_["arm%d" % s].table(.07, -.56) for s in (-1, 1)}; LEG = {s: PARTS_["leg%d" % s].table(.07, -.82) for s in (-1, 1)}
bc.body_sdf = torso_f; bc.arm_sdf = lambda s: ARM[s]; bc.leg_sdf = lambda s: LEG[s]; zero = lambda y: 0 * np.asarray(y, float); bc.AX = lambda s: (zero, zero)

# ---------- collecting parts ----------
class Bag:
    """Every garment piece, already in rest pose: material -> list of (verts, normals, uv, colour, faces, bind). bind: None = follow the skin, dict = rigid."""
    def __init__(s): s.items = []
    def put(s, mat, V, N, UV, C, F, bind=None): s.items.append((mat, np.asarray(V, float), np.asarray(N, float), np.asarray(UV, float), np.asarray(C, float), F, bind))
BAG = Bag()
def pieces(m):
    """Splits a Module back into the separate add() calls."""
    for mat, q in m.p.items():
        o = 0; F = q[4]; fo = np.array([f[0] for f in F]); order = np.argsort(fo, kind="stable"); fs = fo[order]
        for V, N, UV, C in zip(*q[:4]): a, b = np.searchsorted(fs, (o, o + len(V))); yield mat, V, N, UV, C, [tuple(k - o for k in F[i]) for i in order[a:b]]; o += len(V)
def collect(run, part, keep=lambda mat, V: True, bind=lambda mat, V: None, tweak=None):
    got = []; old = Fine.export; Fine.export = lambda m: got.append(m); run(); Fine.export = old
    for m in got:
        for mat, V, N, UV, C, F in pieces(m):
            if keep(mat, V) and F: V = V if tweak is None else tweak(mat, V); Q, M = PARTS_[part].home(V, N); BAG.put(mat, Q, M, UV, C, F, bind(mat, V))

NECKZ = lambda y: np.interp(y, [1.44, 1.50, 1.56, 1.62], [-.018, .004, .030, .045])      # a real neck leans forward
def torso_clothes():
    m = Fine("T", 81); f, X = torso_f, BAX; fold = lambda y, t: .10 * bump(y, -.085, .05) * ridge(t * 2.5 + 1.1 * np.sin(t * 3) + y * 46) + .05 * bump(y, .10, .06) * ridge(np.abs(np.sin(t)) * 5 + y * 40) + .03 * ridge(t * 2 - y * 20)
    drape(m, TUNIC, f, X, np.linspace(.335, -.20, 90), np.full(90, .007), 180, wrk=fold, cols=(1, 1, 1, .8))
    def front(x, y, o=0.):
        lo, up = 0., .3
        for _ in range(18): mid = (lo + up) / 2; lo, up = (mid, up) if f(A(x, y, mid)) < 0 else (lo, mid)
        return A(x, y, lo + .009 + o)
    ys = np.linspace(.285, -.13, 14); ribbon(m, TUNIC, [front(.012, y, .004) for y in ys], .022, (0, .1, 1), .004, cols=(1, .9)); ribbon(m, CRIMSON, [front(.035, y, .004) for y in ys], .0026, (0, .1, 1), .0045)
    for y in (.250, .172, .094, .016, -.062): m.lathe(BRASS, [(.0105, 0), (.0105, .004), (.007, .007), (0, .008)], 12, front(.012, y, .008), R=np.array([[1, 0, 0], [0, 0, 1], [0, 1, 0]], float), sharp=(1,))
    for s in (-1, 1): ribbon(m, TUNIC, [front(s * x, y, .001) for x, y in ((.045, .27), (.072, .16), (.080, 0), (.074, -.12))], .0022, (s * .4, 0, 1), .003, cols=(.5, .5))
    strap(m, WRAP, f, X, -.215, -.118, .013, .005, uv=1.2); [hoop(m, WRAP, f, X, y, .017, .0045, .005 * q, q) for y, q in ((-.132, 1), (-.148, -1), (-.200, 1))]
    strap(m, LEATHER, f, X, -.196, -.158, .021, .004); bz = front(0, -.176)[2] + .012; m.box(BRASS, (0, -.176, bz), (.078, .056, .016), bev=.007); m.box(STEEL, (0, -.176, bz + .009), (.060, .038, .007), bev=.004); m.box(RUNE, (0, -.176, bz + .013), (.015, .015, .004), np.array([[.707, -.707, 0], [.707, .707, 0], [0, 0, 1]]), bev=.001, jitter=0)
    m.tube(CRIMSON, [front(-.122, -.185, .010), front(-.102, -.172, .024), front(-.082, -.185, .016)], [.010, .015, .010], 8); m.export()
def neckwear():
    """Stand collar and a scarf that sits on the shoulders, modelled straight in rest pose round the leaning neck."""
    m = Fine("N", 85); T = BVHTree.FromPolygons(BP.tolist(), BF.tolist())
    def surf(y, t, hi=.20):
        c = Vector((0, y, float(NECKZ(y)))); d = Vector((sin(t), 0, cos(t))); p = T.ray_cast(c, d, hi)[0]; return (p - c).length if p is not None else hi
    t = np.linspace(0, 2 * pi, 73); Y = np.linspace(1.485, 1.548, 9); G = np.array([[A(0, y, NECKZ(y)) + (min(surf(y, a), .105) + .008) * A(sin(a), 0, cos(a)) for a in t] for y in Y]); G[..., 1] -= .018 * np.cos(t)[None]; O = G - np.stack([0 * G[..., 0], G[..., 1], NECKZ(G[..., 1])], -1)
    sheet(m, TUNIC, G, np.stack([np.repeat(t[None] * .12, 9, 0), np.repeat(Y[:, None] * 1.2, 73, 1)], -1), .95, None, O); m.tube(CRIMSON, G[-1], [.0032] * 73, 6)
    for y, r, kk, ph in ((1.502, .112, .029, 0), (1.532, .096, .025, 1.9)):
        t = np.linspace(pi, 3 * pi + .25, 110); rr = np.array([max(surf(y, a, .15) + kk * .72, r * .72) if surf(y, a, .15) < .115 else r for a in t]); rr = np.convolve(np.pad(rr, 12, mode="edge"), np.hanning(25) / np.hanning(25).sum(), "valid"); C = np.stack([rr * np.sin(t), y + .012 * np.sin(t + ph) - .020 * np.cos(t), rr * np.cos(t) + NECKZ(y)], -1); T_ = nrm(np.gradient(C, axis=0)); R = nrm(C * A(1, 0, 1) - A(0, 0, NECKZ(y))); U = np.cross(T_, R); an = np.linspace(0, 2 * pi, 41)[None]; t = t[:, None]
        q = 1 + .12 * np.sin(3 * t + ph) + .15 * (np.abs(np.sin(an * 2.5 + .9 * np.sin(t * 1.5 + ph))) ** .7 - .5) + .06 * np.sin(an * 9 + 2 * np.sin(t * 2)) + .035 * ridge(t * 6 + an * 2); PP = C[:, None] + (kk * q)[..., None] * (np.cos(an)[..., None] * R[:, None] * .92 + np.sin(an)[..., None] * U[:, None] * 1.08); sheet(m, CRIMSON, PP, np.stack([an / 6.28 * .35 + 0 * t, t * r * 1.5 + 0 * an], -1), np.clip(.62 + .42 * (q - .75), .5, 1) * (.92 if ph == 0 else 1), None, PP - C[:, None])
    for mat, V, N, UV, C, F in pieces(m): BAG.put(mat, V, N, UV, C, F, {"Neck1": .55, "Chest": .45} if mat == CRIMSON else None)
def on_head(run):
    """Runs one of the head modellers and places its pieces on the real head."""
    got = []; old = Fine.export; Fine.export = lambda m: got.append(m); run(); Fine.export = old; D = np.load(os.path.join(CACHE, "hero_head.npz")); k = 1.0686 / 1.2; o = A(0, *((B["eyes"][0] + B["eyes"][1]) / 2)[1:]) - A(0, *(D["eye"] * k)[1:])
    for mat, V, N, UV, C, F in pieces(got[0]):
        V = V * k + o; skin = mat == "Hero_Face"; BAG.put(mat, V, N, UV, C, F, None if skin else {"Head": 1.})
def head_part(): on_head(bc.head)
def hands_real():
    """The body's own hands, with a fingerless glove lifted off the skin."""
    N = np.zeros_like(BP); fn = np.cross(BP[BF[:, 2]] - BP[BF[:, 0]], BP[BF[:, 3]] - BP[BF[:, 1]]); [np.add.at(N, BF[:, k], fn) for k in range(4)]; N = nrm(N); N = N if (N * (BP - A(0, 1, 0))).sum() > 0 else -N
    for s, n in SIDE.items():
        w, d = J[n + "Hand"], nrm(J[n + "HandMiddle2"] - J[n + "Hand"]); side = [IX[k] for k in NAMES if k.startswith(n + "Hand")] + [IX[n + "ForeArm"]]; on = (BW[:, side].sum(1) > .5) & ((BP - w) @ d > -.045); tipw = BW[:, [IX[k] for k in NAMES if k.startswith(n + "Hand") and k[-1] in "34"]].sum(1) + BW[:, IX[n + "HandThumb3"]] * 0
        for mat, sel, off in ((SKIN, on, 0.), (LEATHER, on & (tipw < .35), .0026)):
            F = BF[sel[BF].all(1)]; u, inv = np.unique(F, return_inverse=True); V = BP[u] + N[u] * off; BAG.put(mat, V, N[u], V[:, [2, 1]] * (6 if mat == SKIN else 3), np.tile(np.r_[1, .96, .94, 0] if mat == SKIN else np.r_[1, 1, 1, 0], (len(u), 1)), [tuple(f) for f in inv.reshape(F.shape)])
def second_skin():
    """Hips and shoulders: cloth lifted straight off the body, so there is no seam where the limbs join."""
    N = np.zeros_like(BP); fn = np.cross(BP[BF[:, 2]] - BP[BF[:, 0]], BP[BF[:, 3]] - BP[BF[:, 1]]); [np.add.at(N, BF[:, k], fn) for k in range(4)]; N = nrm(N); N = N if (N * (BP - A(0, 1, 0))).sum() > 0 else -N; arms = BW[:, [IX[n + k] for n in SIDE.values() for k in ("Arm", "ForeArm")]].sum(1); hands = BW[:, [i for n, i in IX.items() if "Hand" in n]].sum(1) + BW[:, [IX["LeftForeArm"], IX["RightForeArm"]]].sum(1); y, x = BP[:, 1], np.abs(BP[:, 0])
    P = BP.copy(); E = np.unique(np.sort(np.vstack([BF[:, [i, (i + 1) % 4]] for i in range(4)]), 1), axis=0); deg = np.bincount(E.ravel(), minlength=len(P))[:, None]
    for _ in range(60): q = np.zeros_like(P); np.add.at(q, E[:, 0], P[E[:, 1]]); np.add.at(q, E[:, 1], P[E[:, 0]]); P = P * .5 + .5 * q / deg
    lift = np.maximum(((BP - P) * N).sum(1), 0)      # cloth bridges the hollows instead of following every muscle
    for mat, sel, off in ((PANTS, (y > .72) & (y < 1.02) & (hands < .05), .0145), (TUNIC, (y > 1.24) & (y < 1.48) & (x > .10) & (hands < .02), .0030)):
        F = BF[sel[BF].all(1)]; u, inv = np.unique(F, return_inverse=True); V = (BP * .45 + P * .55 + N * (off + .55 * lift[:, None]))[u]; BAG.put(mat, V, N[u], V[:, [0, 1]] * 1.2, np.tile(A(.95, .95, .95, 0), (len(u), 1)), [tuple(f) for f in inv.reshape(F.shape)])
def clothes():
    second_skin()
    collect(torso_clothes, "torso", bind=lambda mat, V: {"Hips": .5, "Spine1": .5} if mat in (BRASS, STEEL, RUNE) and V[:, 1].mean() < -.14 else None); neckwear(); head_part(); hands_real()
    for s, n in SIDE.items():
        rad = lambda V: np.hypot(V[:, 0], V[:, 2]).max(); shoulder = lambda V: V[:, 1].min() > -.17 and V[:, 1].mean() > -.16
        collect(lambda: bc.arm("A", s), "arm%d" % s, keep=lambda mat, V: mat not in (HAORI, LINING) and not (mat == TUNIC and V[:, 1].max() < -.45), bind=lambda mat, V: {n + "Arm": .8, n + "Shoulder": .2} if s > 0 and shoulder(V) and mat != TUNIC else {n + "ForeArm": 1.} if mat in (STEEL, BRASS) and V[:, 1].max() < -.30 else None, tweak=lambda mat, V: V * A(1.02, 1, 1.02) if s > 0 and shoulder(V) and mat != TUNIC else V * np.stack([q := 1 - .16 * np.clip((V[:, 1] + .06) / .08, 0, 1), 1 + 0 * q, q], -1) if mat == TUNIC else V)
        collect(lambda: bc.leg("L", s), "leg%d" % s, bind=lambda mat, V: {n + "Shin": 1.} if mat in (STEEL, BRASS) else {n + "Foot": 1.} if False else None)

# ---------- materials for Blender previews; Unity maps the same names onto the game's toon materials ----------
LOOK = {"Hero_Haori": ("T_HeroHaori", "FFFFFF", 1), "Hero_Lining": ("T_HeroSilk", "A8323A", 2), "Hero_Face": ("T_HeroFace", "EFE4E0", 1), "Hero_Eyeball": ("T_HeroEyeball", "FFFFFF", 1), "Hero_Tunic": ("T_HeroWool", "34303E", 3), "Hero_Scarf": ("T_HeroKnit", "C4303A", 3), "Hero_Hair": ("T_HeroHair", "FFFFFF", 1), "Hero_Skin": ("T_Fabric", "F2BE9C", 1), "Hero_Pants": ("T_HeroWool", "4A4458", 2.5), "Hero_Leather": ("T_HeroLeather", "74472F", 3), "Hero_Wrap": ("T_HeroLinen", "E2D5BC", 5), "Hero_Steel": ("T_HeroMetal", "5C6474", 2), "Hero_Bronze": ("T_HeroMetal", "D0A050", 3), "Hero_Rune": (None, "FF9A5C", 1)}
def material(name, tints={}):
    tex, hexc, tile = LOOK[name]; hexc = tints.get(name, hexc); m = bpy.data.materials.get(name) or bpy.data.materials.new(name); m.use_nodes = True; nt = m.node_tree; nt.nodes.clear(); out, bs = nt.nodes.new("ShaderNodeOutputMaterial"), nt.nodes.new("ShaderNodeBsdfPrincipled"); nt.links.new(bs.outputs[0], out.inputs[0]); lin = [((int(hexc[i:i + 2], 16) / 255 + .055) / 1.055) ** 2.4 for i in (0, 2, 4)]
    bs.inputs["Roughness"].default_value = .45 if name in (STEEL, BRASS) else .8; bs.inputs["Metallic"].default_value = .5 if name in (STEEL, BRASS) else 0
    def mul(a, b): x = nt.nodes.new("ShaderNodeMix"); x.data_type = "RGBA"; x.blend_type = "MULTIPLY"; x.inputs[0].default_value = 1; nt.links.new(a, x.inputs[6]); (nt.links.new(b, x.inputs[7]) if hasattr(b, "node") else setattr(x.inputs[7], "default_value", (*b, 1))); return x.outputs[2]
    vc = nt.nodes.new("ShaderNodeVertexColor"); vc.layer_name = "Col"; c = mul(vc.outputs[0], lin)
    if tex:
        im = nt.nodes.new("ShaderNodeTexImage"); im.image = bpy.data.images.load(os.path.join(ROOT, "Assets/Art/Environment/Textures", tex + ".png"), check_existing=True); uv, mp = nt.nodes.new("ShaderNodeUVMap"), nt.nodes.new("ShaderNodeMapping"); mp.inputs["Scale"].default_value = (tile, tile, 1); nt.links.new(uv.outputs[0], mp.inputs[0]); nt.links.new(mp.outputs[0], im.inputs[0]); c = mul(im.outputs[0], c)
    nt.links.new(c, bs.inputs["Base Color"]); return m
def mesh(name, items, tints={}):
    mats = list(dict.fromkeys(i[0] for i in items)); V, N, U, C, F, M, o = [], [], [], [], [], [], 0
    for mat, v, n, u, c, f, _ in items: V.append(v); N.append(n); U.append(u); C.append(c); F += [tuple(k + o for k in q)[::-1] for q in f]; M += [mats.index(mat)] * len(f); o += len(v)
    V, N, U, C = map(np.concatenate, (V, N, U, C)); C = C.copy(); C[:, 3] = 0      # bones move the cloth here, not the wind shader
    me = bpy.data.meshes.new(name); me.from_pydata(conv(V).tolist(), [], F); [me.materials.append(material(m, tints)) for m in mats]; me.polygons.foreach_set("material_index", M); li = np.empty(len(me.loops), int); me.loops.foreach_get("vertex_index", li); me.uv_layers.new(name="UVMap").data.foreach_set("uv", U[li].astype(np.float32).ravel()); me.color_attributes.new("Col", "FLOAT_COLOR", "CORNER").data.foreach_set("color", np.clip(C[li], 0, 1).astype(np.float32).ravel()); me.polygons.foreach_set("use_smooth", [True] * len(F)); me.normals_split_custom_set_from_vertices(nrm(conv(N)).tolist())
    ob = bpy.data.objects.new(name, me); bpy.context.scene.collection.objects.link(ob); return ob, V
def studio(out, shots, res=(900, 1100)):
    sc = bpy.context.scene; sc.render.engine = "BLENDER_EEVEE"; sc.view_settings.view_transform = "Standard"; w = sc.world or bpy.data.worlds.new("w"); sc.world = w; w.use_nodes = True; w.node_tree.nodes["Background"].inputs[0].default_value = (.55, .58, .66, 1); w.node_tree.nodes["Background"].inputs[1].default_value = .7
    if "key" not in bpy.data.objects:
        for n, e, r in (("key", 3.2, (50, 0, -35)), ("rim", 2., (60, 0, 150))): l = bpy.data.lights.new(n, "SUN"); l.energy = e; l.angle = .1; o = bpy.data.objects.new(n, l); o.rotation_euler = [radians(x) for x in r]; sc.collection.objects.link(o)
        sc.collection.objects.link(bpy.data.objects.new("cam", bpy.data.cameras.new("cam")))
    cam = bpy.data.objects["cam"]; sc.camera = cam; cam.data.type = "ORTHO"; sc.render.resolution_x, sc.render.resolution_y = res
    for i, (t, d, z) in enumerate(shots): t, d = Vector(conv(A(*t))), Vector(conv(nrm(A(*d)))); cam.location = t + d * 5; cam.rotation_euler = (-d).to_track_quat("-Z", "Y").to_euler(); cam.data.ortho_scale = z; sc.render.filepath = f"{out}_{i}.png"; bpy.ops.render.render(write_still=True)


# ---------- the haori: settled cloth, finished with lining and trim, carried by its own chains of bones ----------
sstep = lambda a, b, v: (lambda q: q * q * (3 - 2 * q))(np.clip((np.asarray(v, float) - a) / (b - a), 0, 1))
class Rig:
    """SOMA's 77 joints plus cloth chains. Weights are stored as {bone: per-vertex array}."""
    def __init__(s): s.extra = {}; s.chains = []
    def chain(s, name, pts, parent):
        """pts: joint positions root to tip. The last one only ends the last bone."""
        n = [f"{name}_{i}" for i in range(len(pts) - 1)]
        for i, b in enumerate(n): s.extra[b] = (np.asarray(pts[i], float), np.asarray(pts[i + 1], float), parent if i == 0 else n[i - 1])
        s.chains.append(n); return n
RIG = Rig(); NCH, NSEG = 11, 4; SKIRT_Y = np.linspace(1.03, .52, NSEG + 1)
TORSO = ("Hips", "Spine1", "Spine2", "Chest", "Neck1", "Neck2", "LeftShoulder", "RightShoulder")
def along(w, u, names):
    """Shares weight between consecutive bones of a chain; u runs 0..len(names) from root to tip."""
    out = {}; c = np.clip(u - .5, 0, len(names) - 1)
    for i, b in enumerate(names): out[b] = w * np.clip(1 - np.abs(c - i), 0, 1)
    return out
def haori():
    D = np.load(os.path.join(CACHE, "haori.npz")); P, F, UV, T, nr, nk, flat = (D[k] for k in ("P", "F", "UV", "TAG", "nr", "nk", "flat")); nr, nk = int(nr), int(nk); n = len(P); slv, row, col, sg = T[:, 0] == 1, T[:, 1].astype(float), T[:, 2].astype(float), T[:, 3]; X = np.abs(flat[:, 0])
    kd = KDTree(len(BP)); [kd.insert(q, i) for i, q in enumerate(BP)]; kd.balance(); ti = [IX[k] for k in TORSO]; tw = np.zeros((n, len(ti)))
    for i, q in enumerate(P):
        for _, k, d in kd.find_n(q if not slv[i] else (np.sign(flat[i, 0]) * .15, 1.42, q[2]), 24): tw[i] += (BW[k, ti] + 1e-6) / (d + .02) ** 2
    tw /= tw.sum(1, keepdims=True); low = sstep(1.10, .97, flat[:, 1]) * ~slv; armw = np.where(slv, sstep(.17, .31, X), sstep(.17, .31, X) * (1 - sstep(9, 18, row)))
    W = {k: tw[:, i] * (1 - armw) * (1 - low) for i, k in enumerate(TORSO)}; add = lambda d: [W.__setitem__(k, W.get(k, 0) + v) for k, v in d.items()]
    # skirt chains: evenly spaced round the coat, from front edge to front edge, joints on the cloth itself
    ang = UV[:, 0]; body = ~slv; near = lambda a, y: (lambda d: (lambda i: (P[body][i] / (d[i] + 1e-3)[:, None]).sum(0) / (1 / (d[i] + 1e-3)).sum())(np.argsort(d)[:4]))(np.hypot((ang[body] - a) * 1.4, flat[body, 1] - y)); a = np.clip(ang, 0, 1) * (NCH - 1); u = np.clip((SKIRT_Y[0] - flat[:, 1]) / (SKIRT_Y[0] - SKIRT_Y[-1]), 0, 1) * NSEG
    for c in range(NCH): b = RIG.chain(f"Haori_{c:02d}", [near(c / (NCH - 1), y) for y in SKIRT_Y], "Hips"); add(along(low * np.clip(1 - np.abs(a - c), 0, 1) * (1 - armw), u, b))
    # sleeves: follow the arm, and the hanging half of the long one swings on two short chains
    for s, nm in SIDE.items():
        on = sg == s; fore = sstep(.44, .54, X) * on; w = armw * on; hang = (sstep(.40, .80, row / 13) * sstep(.30, .42, X) if s < 0 else 0 * w) * slv; add({nm + "Arm": w * (1 - fore) * (1 - hang), nm + "ForeArm": w * fore * (1 - hang)})
        if s < 0:
            for i, (x0, par) in enumerate(((.42, "Arm"), (.62, "ForeArm"))):
                pts = [P[(np.hypot(X - x0, (row / 13 - t) * .3) + 9 * (~(slv & on))).argsort()[:4]].mean(0) for t in (.45, .72, 1.)]; b = RIG.chain(f"Sleeve_{i}", pts, nm + par); share = np.clip((X - .42) / .20, 0, 1); add(along(w * hang * (share if i else 1 - share), np.clip((row / 13 - .45) / .55, 0, 1) * 2, b))
    # finer mesh; Blender carries the weights and pattern coordinates through the subdivision
    me = bpy.data.meshes.new("h"); me.from_pydata(P.tolist(), [], F.tolist()); o = bpy.data.objects.new("h", me); bpy.context.scene.collection.objects.link(o); keys = [k for k, v in W.items() if np.max(v) > .01]
    for i, k in enumerate(keys): me.attributes.new(f"w{i}", "FLOAT", "POINT").data.foreach_set("value", np.asarray(W[k], np.float32))
    for k, v in (("u", UV[:, 0]), ("v", UV[:, 1])): me.attributes.new(k, "FLOAT", "POINT").data.foreach_set("value", v.astype(np.float32))
    band = np.array([all(T[i, 0] == 0 for i in f) and (T[f, 4].max() == 0 or T[f, 4].min() == 0 and False) and T[f, 2].min() == nk and T[f, 2].max() == nk + 1 for f in F]); me.attributes.new("band", "INT", "FACE").data.foreach_set("value", band.astype(np.int32)); bunch = np.array([X[f].mean() > .15 and X[f].mean() < .36 and row[f].mean() < 27 for f in F]); me.attributes.new("bunch", "INT", "FACE").data.foreach_set("value", bunch.astype(np.int32)); sm = o.modifiers.new("s", "SUBSURF"); sm.levels = 2; ev = o.evaluated_get(bpy.context.evaluated_depsgraph_get()).data; N_ = len(ev.vertices)
    g = lambda k: (lambda b: (ev.attributes[k].data.foreach_get("value", b), b)[1])(np.empty(N_, np.float32)); V = np.array([v.co[:] for v in ev.vertices]); Q = np.array([p.vertices[:] for p in ev.polygons]); isb = np.empty(len(Q), np.int32); ev.attributes["band"].data.foreach_get("value", isb); hid = np.empty(len(Q), np.int32); ev.attributes["bunch"].data.foreach_get("value", hid); uv = np.stack([g("u"), g("v")], -1); WW = {k: g(f"w{i}").astype(float) for i, k in enumerate(keys)}; bpy.data.objects.remove(o)
    fn = np.cross(V[Q[:, 2]] - V[Q[:, 0]], V[Q[:, 3]] - V[Q[:, 1]]); N = np.zeros_like(V); [np.add.at(N, Q[:, k], fn) for k in range(4)]
    tree = BVHTree.FromPolygons(BP.tolist(), BF.tolist())      # which way is out: away from the body, face by face, by majority
    vote = sum(np.sign(A(*N[i]) @ (V[i] - A(*tree.find_nearest(Vector(V[i]))[0]))) for i in range(0, N_, 17)); print("haori out vote", vote)
    Qc = V[Q].mean(1); H = nrm(fn); out = np.array([np.sign(h @ (c - A(*tree.find_nearest(Vector(c))[0]))) for h, c in zip(H, Qc)]); adj = {}
    for i, f in enumerate(Q):
        for x, y in zip(f, np.roll(f, -1)): adj.setdefault((min(x, y), max(x, y)), []).append((i, x < y))
    flip = np.zeros(len(Q), int); st = [0]; flip[0] = 1; nb = [[] for _ in Q]
    for v in adj.values():
        if len(v) == 2: (i, p), (j, q) = v; k = -1 if p == q else 1; nb[i].append((j, k)); nb[j].append((i, k))
    while st:
        i = st.pop()
        for j, k in nb[i]:
            if not flip[j]: flip[j] = flip[i] * k; st.append(j)
    flip = np.where(flip == 0, 1, flip); flip = flip * np.sign((flip * out).sum()); Q = np.where(flip[:, None] > 0, Q, Q[:, ::-1]); fn = fn * flip[:, None]; N = np.zeros_like(V); [np.add.at(N, Q[:, k], fn) for k in range(4)]; N = nrm(N)
    # painted shade in the folds, from how far the cloth dips below its own smoothed surface
    E = np.array(list(adj)); deg = np.bincount(E.ravel(), minlength=N_)[:, None]; S_ = V.copy()
    for _ in range(24): q = np.zeros_like(S_); np.add.at(q, E[:, 0], S_[E[:, 1]]); np.add.at(q, E[:, 1], S_[E[:, 0]]); S_ = .5 * S_ + .5 * q / deg
    shade = np.clip(.95 + ((V - S_) * N).sum(1) * 26, .66, 1.06); col = np.column_stack([np.repeat(shade[:, None], 3, 1), 0 * shade])
    def put(mat, V_, N_v, uv_, c, F_, idx): BAG.put(mat, V_, N_v, uv_, c, F_, {k: v[idx] for k, v in WW.items()})
    allv = np.arange(N_); put(HAORI, V, N, uv, col, [tuple(f) for f in Q[isb == 0]], allv); put(TUNIC, V + N * .0045, N, uv * 3, col, [tuple(f) for f in Q[isb == 1]], allv); put(LINING, V - N * .0016, -N, uv * 2, col * .75, [tuple(f[::-1]) for f in Q[hid == 0]], allv); put(HAORI, V - N * .0016, -N, uv, col * .85, [tuple(f[::-1]) for f in Q[hid == 1]], allv)      # where cloth bunches under the arm both faces are the outer fabric
    # rolled edges and the piping beside the collar band
    def cord(edges, r, mat, lift=0., c=.85):
        nxt = {}; [(nxt.setdefault(x, []).append(y), nxt.setdefault(y, []).append(x)) for x, y in edges]; left = set(nxt)
        while left:
            s0 = next((k for k in left if len(nxt[k]) == 1), next(iter(left))); path = [s0]; left.discard(s0)
            while True:
                k = next((q for q in nxt[path[-1]] if q in left), None)
                if k is None: break
                path.append(k); left.discard(k)
            if len(path) < 4: continue
            loop = path[0] in nxt[path[-1]] and len(path) > 8; p = np.array(path + ([path[0]] if loop else [])); C = V[p] + N[p] * lift
            for _ in range(2): C[1:-1] = .25 * C[:-2] + .5 * C[1:-1] + .25 * C[2:]
            T_ = nrm(np.gradient(C, axis=0)); n1 = nrm(N[p] - T_ * (N[p] * T_).sum(1)[:, None]); n2 = np.cross(T_, n1); an = np.linspace(0, 2 * pi, 9)[None, :, None]; O = np.cos(an) * n1[:, None] + np.sin(an) * n2[:, None]; k = len(p); idx = np.repeat(p, 9)
            put(mat, (C[:, None] + O * r).reshape(-1, 3), O.reshape(-1, 3), np.stack([np.tile(np.linspace(0, .1, 9), k), np.repeat(np.arange(k) * .01, 9)], -1), np.tile(A(c, c, c, 0), (k * 9, 1)), [(i * 9 + j, i * 9 + j + 1, i * 9 + 10 + j, i * 9 + 9 + j) for i in range(k - 1) for j in range(8)], idx)
    cord([e for e, v in adj.items() if len(v) == 1], .0056, TUNIC); cord([e for e, v in adj.items() if len(v) == 2 and isb[v[0][0]] != isb[v[1][0]]], .0026, BRASS, .004, 1.)
def scarf_tails():
    for i, (x, sg, L) in enumerate(((-.030, -1, .74), (.036, 1, .60))):
        k = np.linspace(0, 1, 19); P = np.stack([x + sg * (.012 + .035 * k) + .006 * np.sin(k * 7), 1.515 - L * k, -.120 - .085 * k ** .4 - .030 * k + .010 * np.sin(k * 6 + i)], -1); m = Fine("s", 91 + i); tail(m, P, .028 + .014 * k, (sg * .15, .25, -1), sg, True); y = np.linspace(0, 1, 6); b = RIG.chain(f"Scarf_{i}", [A(*[np.interp(q, k, P[:, j]) for j in range(3)]) for q in y], "Chest")
        for mat, V, N, UV, C, F in pieces(m): BAG.put(mat, V, N, UV, C, F, along(np.ones(len(V)), np.clip((1.515 - V[:, 1]) / L, 0, 1) * 5, b))
def belt_cords():
    for i, (x, L) in enumerate(((-.118, .30), (-.088, .24))):
        k = np.linspace(0, 1, 9); P = np.stack([x + (-.012 if i == 0 else .012) * k, .990 - L * k, .150 + .012 * np.sin(k * 5 + i) + .012 * k], -1); m = Fine("c", 95 + i); ribbon(m, CRIMSON, P, .015 + .006 * k, (-.35, .15, 1), .0035, cols=(.85, 1.1)); b = RIG.chain(f"Cord_{i}", [P[0], P[3], P[6], P[8]], "Hips")
        for mat, V, N, UV, C, F in pieces(m): BAG.put(mat, V, N, UV, C, F, along(np.ones(len(V)), np.clip((.990 - V[:, 1]) / L, 0, 1) * 3, b))

# ---------- binding ----------
def full_armature(name="SOMA"):      # the same name on every character, so a clip made for one plays on all
    arm = armature(J, name); bpy.context.view_layer.objects.active = arm; bpy.ops.object.mode_set(mode="EDIT")
    for b, (h, t, p) in RIG.extra.items(): e = arm.data.edit_bones.new(b); e.head, e.tail = conv(h), conv(t); e.parent = arm.data.edit_bones[p]; e.use_deform = True
    bpy.ops.object.mode_set(mode="OBJECT"); return arm
def bind(ob, V, items, arm):
    """Up to four bones per vertex: rigid pieces keep their own, everything else borrows from the nearest skin."""
    names = NAMES + list(RIG.extra); ix = {n: i for i, n in enumerate(names)}; W = np.zeros((len(V), len(names)), np.float32); o = 0; kd = KDTree(len(BP)); [kd.insert(q, i) for i, q in enumerate(BP)]; kd.balance()
    for _, v, *_r, b in items:
        n = len(v)
        if b is None:
            u, inv = np.unique(v.round(3), axis=0, return_inverse=True); inv = inv.ravel(); w = np.zeros((len(u), 77))
            for i, q in enumerate(u):
                for _, k, d in kd.find_n(q, 5): w[i] += BW[k] / (d + .004) ** 2
            W[o:o + n, :77] = w[inv]
        else:
            for k, x in b.items(): W[o:o + n, ix[k]] = x
        o += n
    cut = np.partition(W, -4, 1)[:, -4][:, None]; W[W < np.maximum(cut, 1e-4)] = 0; W /= W.sum(1, keepdims=True); assert np.isfinite(W).all(), "vertex without a bone"
    for i, n in enumerate(names):
        idx = np.where(W[:, i] > 0)[0]
        if len(idx):
            g = ob.vertex_groups.new(name=n); q = np.round(W[idx, i], 3)
            for x in np.unique(q): g.add(idx[q == x].tolist(), float(x), "REPLACE")
    ob.parent = arm; ob.modifiers.new("Armature", "ARMATURE").object = arm; return W
import pickle
def cached_clothes(force=False):
    global RIG
    f = os.path.join(os.environ.get("HERO_CACHE", CACHE), "clothes.pkl")
    if force or not os.path.exists(f): [f() for f in (clothes, haori, scarf_tails, belt_cords)]; pickle.dump((BAG.items, RIG), open(f, "wb"))
    else:
        BAG.items, RIG = pickle.load(open(f, "rb"))

def under_coat():
    """Leaves out the shirt where the coat always covers it: when an arm goes up the two would only push through each other. A hand's breadth stays at cuffs, collar and front."""
    V, F, o = [], [], 0; out = []
    for mat, v, n, uv, c, f, b in BAG.items:
        if mat == HAORI: V.append(v); F += [tuple(k + o for k in q) for q in f]; o += len(v)
    coat = BVHTree.FromPolygons(np.concatenate(V).tolist(), F); gone = total = 0
    for it in BAG.items:
        mat, v, n, uv, c, f, b = it
        if mat == LINING: it = (mat, v + n * .0025, n, uv, c, f, b)      # clear of the outer cloth once both are simplified
        if mat != TUNIC or b is not None: out.append(it); continue
        hid = np.zeros(len(v), bool)
        for i in np.where((v[:, 1] > 1.13) | (np.abs(v[:, 0]) > .20))[0]:
            d = n[i]; t = nrm(np.cross(d, A(0, 1, 0) if abs(d[1]) < .9 else A(1, 0, 0))); u = np.cross(d, t); pit = d[0] * np.sign(v[i, 0]) * (1 if abs(v[i, 0]) < .19 else -1) > .15 and v[i, 1] > 1.13; rays = [d] + [nrm(d * .62 + (np.cos(a) * t + np.sin(a) * u) * .78) for a in np.arange(6) * pi / 3]; hid[i] = sum(coat.ray_cast(Vector(v[i] - d * .004), Vector(r), .22)[0] is None for r in rays) <= 2 * pit      # between arm and ribs even less can be seen
        keep = [q for q in f if not all(hid[k] for k in q)]; gone += len(f) - len(keep); total += len(f)
        if not keep: continue
        used = np.unique([k for q in keep for k in q]); new = {k: i for i, k in enumerate(used)}; out.append((mat, v[used], n[used], uv[used], c[used], [tuple(new[k] for k in q) for q in keep], b))
    BAG.items = out; print(f"shirt under the coat: {gone} of {total} faces left out")

# ---------- game budget ----------
BUDGET = {"Hero_Face": 11000, "Hero_Hair": 19000, "Hero_Haori": 13000, "Hero_Lining": 7000, "Hero_Tunic": 11000, "Hero_Pants": 7000, "Hero_Scarf": 7500, "Hero_Bronze": 8000, "Hero_Wrap": 7000, "Hero_Leather": 4000, "Hero_Steel": 5000, "Hero_Skin": 5500, "Hero_Eyeball": 900, "Hero_Rune": 400}      # triangles at LOD0, about 100k in all
LODS = (1., .38, .13)
def lods(ob, arm):
    """The sculpt has ~900k triangles; the game gets three light versions that keep the sculpt's shading. Named _LOD0.. so Unity groups them."""
    sc = bpy.context.scene; src = ob.data; n = len(src.vertices); SV, SN = np.empty(n * 3), np.empty(n * 3); src.vertices.foreach_get("co", SV); SV = SV.reshape(-1, 3); ln = np.empty(len(src.loops) * 3, np.float32); src.corner_normals.foreach_get("vector", ln); li = np.empty(len(src.loops), int); src.loops.foreach_get("vertex_index", li); SN = np.zeros((n, 3)); SN[li] = ln.reshape(-1, 3)
    mi = np.empty(len(src.polygons), int); src.polygons.foreach_get("material_index", mi); lt = np.empty(len(src.polygons), int); src.polygons.foreach_get("loop_total", lt); vm = np.zeros(n, int); vm[li] = np.repeat(mi, lt); names = [m.name for m in src.materials]
    trees = []
    for i in range(len(names)): q = np.where(vm == i)[0]; k = KDTree(len(q)); [k.insert(SV[j], int(j)) for j in q]; k.balance(); trees.append(k)
    def only(o): bpy.ops.object.select_all(action="DESELECT"); o.select_set(True); bpy.context.view_layer.objects.active = o
    base = ob.copy(); base.data = src.copy(); sc.collection.objects.link(base); base.modifiers.clear(); base.parent = None; only(base); bpy.ops.object.mode_set(mode="EDIT"); bpy.ops.mesh.select_all(action="SELECT"); bpy.ops.mesh.separate(type="MATERIAL"); bpy.ops.object.mode_set(mode="OBJECT"); parts = list(bpy.context.selected_objects); out = []
    for p in parts: only(p); bpy.ops.object.mode_set(mode="EDIT"); bpy.ops.mesh.select_all(action="SELECT"); bpy.ops.mesh.delete_loose(); bpy.ops.mesh.select_all(action="SELECT"); bpy.ops.mesh.remove_doubles(threshold=2e-5); bpy.ops.object.mode_set(mode="OBJECT"); "custom_normal" in p.data.attributes and p.data.attributes.remove(p.data.attributes["custom_normal"])
    for lvl, scale in enumerate(LODS):
        made = []
        for p in parts:
            c = p.copy(); c.data = p.data.copy(); sc.collection.objects.link(c); tris = sum(len(f.vertices) - 2 for f in c.data.polygons); m = c.modifiers.new("d", "DECIMATE"); m.ratio = min(1, BUDGET.get(c.data.materials[0].name if len(c.data.materials) == 1 else c.data.materials[c.data.polygons[0].material_index].name, 4000) * scale / tris); only(c); bpy.ops.object.modifier_apply(modifier="d"); made.append(c)
        bpy.ops.object.select_all(action="DESELECT"); [c.select_set(True) for c in made]; bpy.context.view_layer.objects.active = made[0]; bpy.ops.object.join(); o = made[0]; o.name = o.data.name = f"{ob.name}_LOD{lvl}"; me = o.data
        only(o); bpy.ops.object.vertex_group_limit_total(group_select_mode="ALL", limit=4); bpy.ops.object.vertex_group_normalize_all(group_select_mode="ALL", lock_active=False)
        nv = len(me.vertices); V, N = np.empty(nv * 3), np.empty(nv * 3); me.vertices.foreach_get("co", V); me.vertices.foreach_get("normal", N); V, N = V.reshape(-1, 3), N.reshape(-1, 3); mat = np.zeros(nv, int); ix = [names.index(m.name) for m in me.materials]
        for f in me.polygons:
            for k in f.vertices: mat[k] = ix[f.material_index]
        for i in range(nv):      # the sculpt's own normal, from the same side of the cloth
            near = trees[mat[i]].find_n(V[i], 8); b = [SN[k] * (1 if SN[k] @ N[i] > .2 else 0) / (d + .0008) for _, k, d in near]; s = np.sum(b, 0); N[i] = s if np.linalg.norm(s) > 1e-6 else N[i]
        me.polygons.foreach_set("use_smooth", [True] * len(me.polygons)); me.normals_split_custom_set_from_vertices(nrm(N).tolist()); o.parent = arm; o.modifiers.new("Armature", "ARMATURE").object = arm; out.append(o); print(o.name, nv, "verts", sum(len(f.vertices) - 2 for f in me.polygons), "tris")
    for p in parts: bpy.data.objects.remove(p)
    return out
# the duelist: the same body and moves in other colours, behind a war mask
DUELIST = {"Hero_Haori": "5B6C9C", "Hero_Lining": "2C5E6A", "Hero_Tunic": "1C1C28", "Hero_Scarf": "CFC6B4", "Hero_Pants": "23222E", "Hero_Hair": "B9BCD0", "Hero_Leather": "3A2C38", "Hero_Wrap": "8E8798", "Hero_Steel": "4A3038"}
def build(name="Hero", force=False):
    [bpy.data.objects.remove(o) for o in list(bpy.data.objects)]; cached_clothes(force); under_coat()
    if name == "Duelist": on_head(bc.mask); [bpy.data.objects.remove(o) for o in list(bpy.data.objects)]      # the mask is shaped over an imported copy of the face
    arm = full_armature("SOMA"); ob, V = mesh(name + "_Mesh", BAG.items, DUELIST if name == "Duelist" else {}); bind(ob, V, BAG.items, arm); return arm, ob
if __name__ == "__main__":
    from apply_motion import export
    os.makedirs(OUTDIR, exist_ok=True); names = [a for a in sys.argv[sys.argv.index("--") + 1:]] if "--" in sys.argv else ["Hero", "Duelist"]
    for i, n in enumerate(names):
        arm, ob = build(n, i == 0 and "HERO_CACHE" not in os.environ); light = lods(ob, arm); export([arm] + light, os.path.join(OUTDIR, n + "_Rigged.fbx"), False); bpy.data.objects.remove(ob); bpy.ops.outliner.orphans_purge(do_recursive=True); n == "Hero" and bpy.ops.wm.save_as_mainfile(filepath=os.path.join(HERE, "Hero_Rigged.blend"), compress=True); print("built", n, sum(len(o.data.vertices) for o in light[:1]), "verts at LOD0,", len(arm.data.bones), "bones")
