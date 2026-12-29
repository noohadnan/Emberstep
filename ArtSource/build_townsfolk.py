"""The townsfolk: the hero's own body, face and skeleton in simpler clothes, light enough for a crowd.

Run:  /Applications/Blender.app/Contents/MacOS/Blender -b --factory-startup --python ArtSource/build_townsfolk.py [-- Villager Guard ...] [--preview folder]
Writes Assets/Art/Characters/Townsfolk/<name>.fbx: one skinned mesh in three levels of detail on the 23 joints MotionLibrary plays.
Clothes are lifted straight off the body scan. Folk_Main, Folk_Accent and Folk_Under are recoloured in Unity, so one model gives many people.
"""
import os, sys, tempfile
sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
import build_rigged_hero as rh
from build_rigged_hero import *
OUT = os.path.join(ROOT, "Assets/Art/Characters/Townsfolk"); os.makedirs(OUT, exist_ok=True)
MAIN, ACCENT, UNDER, STRAW = "Folk_Main", "Folk_Accent", "Folk_Under", "Folk_Straw"
GREY = "Folk_HairGrey"
rh.LOOK.update({GREY: ("T_HeroLinen", "C9C6CC", 3), MAIN: ("T_HeroWool", "5E7E8C", 2.5), ACCENT: ("T_HeroLinen", "C8963E", 4), UNDER: ("T_HeroLinen", "E8DEC8", 4), STRAW: ("T_Bark", "E8C98A", 2)})
KEEP = ["Hips", "Spine1", "Spine2", "Chest", "Neck1", "Neck2", "Head"] + [s + j for s in ("Left", "Right") for j in ("Shoulder", "Arm", "ForeArm", "Hand", "Leg", "Shin", "Foot", "ToeBase")]

# ---------- the body scan, prepared once ----------
group = lambda *k: BW[:, [IX[n] for n in k]].sum(1)
HANDS = {n: BW[:, [i for k, i in IX.items() if k.startswith(n + "Hand")]].sum(1) for n in SIDE.values()}
FORE = {n: group(n + "ForeArm") for n in SIDE.values()}; UPPER = {n: group(n + "Arm") for n in SIDE.values()}
for i, n in enumerate(NAMES):      # fingers, eyes, jaw and toe tips ride on the joint that is animated
    p = n
    while p not in KEEP: p = PAR[p]
    if p != n: rh.BW[:, IX[p]] += rh.BW[:, i]; rh.BW[:, i] = 0
def body_normals():
    N = np.zeros_like(BP); fn = np.cross(BP[BF[:, 2]] - BP[BF[:, 0]], BP[BF[:, 3]] - BP[BF[:, 1]]); [np.add.at(N, BF[:, k], fn) for k in range(4)]; N = nrm(N); return N if (N * (BP - A(0, 1, 0))).sum() > 0 else -N
BN = body_normals(); y_, x_ = BP[:, 1], np.abs(BP[:, 0])
E_ = np.unique(np.sort(np.vstack([BF[:, [i, (i + 1) % 4]] for i in range(4)]), 1), axis=0); DEG = np.bincount(E_.ravel(), minlength=len(BP))[:, None]
def relax(P, n):
    for _ in range(n): q = np.zeros_like(P); np.add.at(q, E_[:, 0], P[E_[:, 1]]); np.add.at(q, E_[:, 1], P[E_[:, 0]]); P = P * .5 + .5 * q / DEG
    return P
SOFT = relax(BP.copy(), 60); BRIDGE = np.maximum(((BP - SOFT) * BN).sum(1), 0)
ARMS = sum(HANDS.values()) + sum(FORE.values()) + sum(UPPER.values())
TRUNK = BVHTree.FromPolygons(BP.tolist(), BF[(ARMS[BF] < .5).all(1)].tolist())      # everything but the arms

def lifted(mat, sel, off, shade=1., soft=.5):
    """Cloth lifted off the skin; it bridges the hollows instead of following every muscle."""
    F = BF[sel[BF].all(1)]; u, inv = np.unique(F, return_inverse=True); o = np.broadcast_to(np.asarray(off, float), (len(BP),))
    soft = np.broadcast_to(np.asarray(soft, float), (len(BP),)); V = (BP * (1 - soft)[:, None] + SOFT * soft[:, None] + BN * (o + soft * BRIDGE)[:, None])[u]; BAG.put(mat, V, BN[u], V[:, [0, 1]] * 1.2, np.tile(A(shade, shade, shade, 0), (len(u), 1)), [tuple(f) for f in inv.reshape(F.shape)])
def outline(ys, off, n=96, blur=5):
    """Radius of trunk and legs together, seen from outside: what a robe rests on."""
    th = np.linspace(0, 2 * pi, n, endpoint=False); R = np.zeros((len(ys), n)); cz = np.interp(ys, [0, .9, 1.1, 1.45], [.02, .0, .0, -.01])
    for i, y in enumerate(ys):
        for j, a in enumerate(th): d = Vector((sin(a), 0, cos(a))); c = Vector((0, y, cz[i])); p = TRUNK.ray_cast(c + d * .6, -d, .6)[0]; R[i, j] = (p - c).length if p is not None else 0
    k = np.arange(-3 * blur, 3 * blur + 1); g = np.exp(-.5 * (k / blur) ** 2); g /= g.sum(); R = np.maximum(R, sum(np.roll(R, int(d), 1) * w for d, w in zip(k, g))); return th, R + np.asarray(off, float).reshape(-1, 1), cz
def ring_sheet(mat, ys, R, cz, th, shade, bind, uv=1.2, gap=None):
    """Closed (or front-open) cloth through rings of radii."""
    n = len(th); T_ = np.append(th, 2 * pi); Rr = np.column_stack([R, R[:, 0]]); P = np.stack([Rr * np.sin(T_), np.repeat(ys[:, None], n + 1, 1), cz[:, None] + Rr * np.cos(T_)], -1); m = Fine("r", 3)
    O = P - np.stack([0 * Rr, P[..., 1], np.repeat(cz[:, None], n + 1, 1)], -1); UV = np.stack([np.repeat(T_[None] / 6.28 * 1.5, len(ys), 0), P[..., 1] * uv], -1); sheet(m, mat, P, UV, shade if np.ndim(shade) else np.full(Rr.shape, float(shade)), None, O)
    for mt, V, N, U, C, F in pieces(m): BAG.put(mt, V, N, U, C, F, bind(V) if callable(bind) else bind)
def legs_bind(V, waist=1.0):
    """A robe hangs from the hips and is carried by both legs, more by the nearer one the lower it gets."""
    low = sstep(waist, .62, V[:, 1]); shin = sstep(.60, .34, V[:, 1]); r = .5 + .5 * np.clip(V[:, 0] / .13, -1, 1) * (1 - .35 * shin); w = {"Hips": 1 - low}
    for s, n in SIDE.items(): q = low * (r if s > 0 else 1 - r); w[n + "Leg"] = q * (1 - .65 * shin); w[n + "Shin"] = q * .65 * shin
    return w
def front(x, y, o=.0): p = TRUNK.ray_cast(Vector((x, y, .6)), Vector((0, 0, -1)), .6)[0]; return A(x, y, (p.z if p else .1) + o)

# ---------- garments ----------
def robe(hem, flare=.05, mat=MAIN, sleeve="wide", upper=.016):
    """Crossed-over kimono: body and sleeves off the scan, skirt from the hips down, contrast collar, wide sash."""
    arm_end = {"wide": .5, "tied": .06, "short": .5}[sleeve]; sel = (y_ > .98) & (y_ < 1.505) & (sum(HANDS.values()) < .05)
    if sleeve != "wide": sel &= sum(FORE.values()) < (.35 if sleeve == "tied" else .9)
    inV = (BP[:, 2] > NECKZ(y_) - .01) & (y_ > 1.24) & (x_ < np.interp(y_, [1.24, 1.38, 1.455, 1.50], [0, .036, .060, .072])); lifted(UNDER, (y_ > 1.18) & (y_ < 1.515) & (ARMS < .5), .005, .92, .75); lifted(mat, sel & ~inV, upper, 1., np.where(ARMS > .5, .5, .85))
    ys = np.linspace(1.05, hem, 26); k = (1.05 - ys) / (1.05 - .1); th, R, cz = outline(ys, .016 + flare * k)
    R = np.maximum(R, (np.linspace(.13, .175 + flare, 26))[:, None] * (1 - .12 * np.abs(np.cos(th)))[None]); R = np.maximum.accumulate(R, 0) * .6 + R * .4
    fold = 1 + (.030 * np.sin(th * 7 + .8 * np.sin(k[:, None] * 4)) + .016 * np.sin(th * 13 + 2)) * np.clip(k * 1.6, 0, 1)[:, None]; lap = .010 * ((th > .35) & (th < 3.0)); R = R * fold + lap * np.clip(k * 3, 0, 1)[:, None]
    ring_sheet(mat, ys, R, cz, th, np.clip(.94 + (fold - 1) * 6, .66, 1.04)[:, list(range(len(th))) + [0]], legs_bind)
    ring_sheet(UNDER, ys[-7:] - .012, R[-7:] * .97 - .004, cz[-7:], th, .7, legs_bind)      # lining shows at the hem
    m = Fine("e", 5); e = np.stack([R[:, 5] * sin(th[5]), ys, cz + R[:, 5] * cos(th[5])], -1) + A(0, 0, .004); ribbon(m, mat, e, .010, (.35, 0, 1), .003, cols=(.72, .66))
    for mt, V, N, U, C, F in pieces(m): BAG.put(mt, V, N, U, C, F, legs_bind(V))
    collar()
    if sleeve == "wide": wide_sleeves(mat)
SKINT = BVHTree.FromPolygons(BP.tolist(), BF.tolist())
def round_neck(deg, y, o):
    a = radians(deg); c = Vector((0, y, float(NECKZ(y)))); d = Vector((sin(a), 0, cos(a))); p = SKINT.ray_cast(c, d, .16)[0]; r = min((p - c).length if p is not None else .09, .098); return A(*(c + d * (r + o)))
def collar(mat=ACCENT):
    a = np.linspace(-72, 72, 21); m = Fine("n", 8); m.tube(UNDER, [round_neck(d, 1.507 - .014 * cos(radians(d)), .008) for d in a], [.0075] * 21, 8); [BAG.put(q, V, N, U, C, F) for q, V, N, U, C, F in pieces(m)]
    for s, o in ((-1, .026), (1, .032)):      # round the neck from the nape, then crossed left over right down to the sash
        around_ = [round_neck(s * d, y, .015) for d, y in ((180, 1.535), (150, 1.535), (120, 1.530), (92, 1.520), (66, 1.505))]; chest = [front(s * x, y, o) for x, y in ((.066, 1.462), (.052, 1.40), (.030, 1.32), (.002, 1.23), (-.030, 1.14), (-.048, 1.08))]; P = np.array(around_ + chest); out = [A(p[0], .25, p[2] - NECKZ(1.52)) for p in around_] + [A(s * .30, .20, 1)] * len(chest)
        for mt, w, up, inn in ((UNDER, .020, -.003, .014), (mat, .023, .002, 0)):
            m = Fine("c", 7); q = P + nrm(np.array(out)) * up; q[4:, 0] -= s * inn; q[:4, 1] += inn * .8; ribbon(m, mt, q, w, out, .006); [BAG.put(a, V, N, U, C, F) for a, V, N, U, C, F in pieces(m)]
def wide_sleeves(mat, drop=.17, start=.035):
    for s, n in SIDE.items():
        a, e, w = J[n + "Arm"], J[n + "ForeArm"], J[n + "Hand"]; k = np.linspace(0, 1, 16); L1, L2 = np.linalg.norm(e - a), np.linalg.norm(w - e); d = start + (L1 + L2 * .90 - start) * k; C = np.array([a + (e - a) * q / L1 if q < L1 else e + (w - e) * (q - L1) / L2 for q in d]); C = np.array([np.convolve(np.pad(C[:, i], 2, mode="edge"), np.ones(5) / 5, "valid") for i in range(3)]).T; C[0], C[-1] = a + (e - a) * start / L1, e + (w - e) * .90
        T = nrm(np.gradient(C, axis=0)); down = nrm(A(-s * .10, -1, -.25) - T * (T @ A(-s * .10, -1, -.25))[:, None]); side = np.cross(T, down); th = np.linspace(0, 2 * pi, 29); g = sstep(.05, .75, k); up_, wd = np.interp(k, [0, .15, 1], [.050, .066, .058]), np.interp(k, [0, .15, 1], [.050, .066, .056]); dn = np.interp(k, [0, .15, 1], [.050, .068, .070]) + drop * g
        def grid(o): c, z = np.cos(th)[None], np.sin(th)[None]; r = np.where(c > 0, dn[:, None], up_[:, None]) + o; return C[:, None] + down[:, None] * (r * c)[..., None] + side[:, None] * ((wd[:, None] + o) * z * (1 - .25 * g[:, None] * np.clip(c, 0, 1)))[..., None]
        for off, mt, sh, fl in ((0, mat, .95, 1), (-.006, UNDER, .60, -1)):
            m = Fine("s", 9); P = grid(off)[0 if fl > 0 else 7:]; sheet(m, mt, P, np.stack([np.repeat(th[None] * .12, len(P), 0), np.repeat(d[-len(P):, None] * 1.4, 29, 1)], -1), sh, None, P - C[-len(P):, None], fl)
            for a_, V, N, U, C_, F in pieces(m): t = (V - a) @ nrm(e - a); f = sstep(L1 - .06, L1 + .08, t + np.maximum(0, (V - e) @ nrm(w - e)) * .5); BAG.put(a_, V, N, U, C_, F, {n + "Arm": 1 - f, n + "ForeArm": f})
        m = Fine("s", 9); m.tube(ACCENT, grid(.001)[-1], [.005] * 29, 6)
        for a_, V, N, U, C_, F in pieces(m): BAG.put(a_, V, N, U, C_, F, {n + "ForeArm": 1.})
def sash(y0=.985, y1=1.085, mat=ACCENT, knot=True, off=.030):
    ys = np.linspace(y0, y1, 7); th, R, cz = outline(ys, off); R = np.repeat(R.max(0, keepdims=True), 7, 0) - .010 * np.abs(np.linspace(-1, 1, 7))[:, None] ** 4; w = {"Hips": .45, "Spine1": .55}; ring_sheet(mat, ys, R, cz, th, .95, w); m = Fine("k", 3)
    for y in (y0 + .03, y0 + .055): m.tube(UNDER, [A((R[3, j % 96] + .003) * sin(th[j % 96]), y, cz[3] + (R[3, j % 96] + .003) * cos(th[j % 96])) for j in range(0, 97, 4)], [.0045] * 25, 6, cap=False)
    if knot: z = -R[3, 48] + cz[3] - .035; m.box(mat, (0, (y0 + y1) / 2 + .02, z), (.17, .13, .06), bev=.024); m.box(mat, (0, (y0 + y1) / 2 - .10, z + .012), (.10, .16, .025), bev=.010)
    for a, V, N, U, C, F in pieces(m): BAG.put(a, V, N, U, C, F, w)
def trousers(mat=UNDER, loose=.024, wrap=True, top=.80):
    """Up to a hand above the hem: what the skirt hides is left out, so it can never poke through."""
    lifted(mat, (y_ > .30) & (y_ < top) & (ARMS < .05), np.where(y_ > .62, np.interp(y_, [.62, .74], [loose, .004]), loose * (.55 + .45 * np.clip((y_ - .3) / .25, 0, 1))), .95, np.interp(y_, [.62, .74], [.7, .35]))
    if wrap: lifted("Hero_Wrap", (y_ > .085) & (y_ < .36), .007, .95, .3)
def feet(sock="Hero_Wrap", sole=STRAW):
    lifted(sock, y_ < .13, .003, .95, .15)
    for s, n in SIDE.items():
        f = BP[(y_ < .05) & (BP[:, 0] * s > 0)]; c = (f.min(0) + f.max(0)) / 2; d = nrm((J[n + "ToeBase"] - J[n + "Foot"]) * A(1, 0, 1)); L = np.ptp(f @ d); t = np.linspace(-1, 1, 15); m = Fine("f", 4); w = np.interp(t, [-1, -.7, 0, .5, .85, 1], [.018, .034, .036, .046, .036, .012]); ribbon(m, sole, np.outer(t * (L / 2 + .012), d) + A(c[0], .004, c[2]), w, (0, 1, 0), .010)
        for q in (-1, 1): side = np.cross(UP, d); p = c + d * L * .30; ribbon(m, ACCENT, [A(p[0], .050, p[2]), p * A(1, 0, 1) + side * q * .030 - d * .03 + A(0, .052, 0), p * A(1, 0, 1) + side * q * .046 - d * .07 + A(0, .016, 0)], .008, (0, 1, .3), .004)
        for a, V, N, U, C, F in pieces(m): BAG.put(a, V, N, U, C, F, {n + "Foot": .75, n + "ToeBase": .25})
def hands():
    for s, n in SIDE.items():
        sel = (HANDS[n] + FORE[n] > .5) & (UPPER[n] < .4); F = BF[sel[BF].all(1)]; u, inv = np.unique(F, return_inverse=True); BAG.put(SKIN, BP[u], BN[u], BP[u][:, [2, 1]] * 6, np.tile(A(1, .96, .94, 0), (len(u), 1)), [tuple(f) for f in inv.reshape(F.shape)])
def neck():
    sel = (y_ > 1.40) & (y_ < 1.535) & (x_ < .12); F = BF[sel[BF].all(1)]; u, inv = np.unique(F, return_inverse=True); BAG.put(SKIN, BP[u] - BN[u] * .001, BN[u], BP[u][:, [0, 1]] * 4, np.tile(A(.93, .88, .86, 0), (len(u), 1)), [tuple(f) for f in inv.reshape(F.shape)])

# ---------- heads ----------
_head = []
def head(*a, old=False, **k):
    n0 = len(BAG.items); h = head_(*a, **k)
    if old: BAG.items[n0:] = [(GREY if i[0] == HAIR else i[0],) + tuple(i[1:]) for i in BAG.items[n0:]]
    return h
def head_(hair="short", jaw=1., wide=1., eyes=1., brow=1., beard=None, grey=1.):
    """The hero's own face, gently reshaped, with a simpler haircut."""
    if not _head:
        f = os.path.join(tempfile.gettempdir(), "emberstep_folk_head.pkl")
        if not os.path.exists(f): n0 = len(BAG.items); on_head(bc.head); part = f"{f}.{os.getpid()}"; q = open(part, "wb"); rh.pickle.dump(BAG.items[n0:], q); q.close(); os.replace(part, f); del BAG.items[n0:]
        _head.extend(rh.pickle.load(open(f, "rb")))
    got = _head; eye = next(v for mt, v, *_ in got if mt == EYEB); ey, ez = eye[:, 1].mean(), eye[:, 2].mean(); H = [i for i in got if i[0] == HAIR]; cap_ = H[0]; fine_ = [i for i in H[1:] if len(i[1]) < 420 and np.abs(i[1][:, 1] - ey).max() < .040 and i[1][:, 2].min() > ez - .035]
    c = A(0, ey, 0)
    def shape(v):
        v = v.copy(); low = sstep(ey - .02, ey - .10, v[:, 1]); ahead = sstep(-.01, .05, v[:, 2]); v[:, 0] *= wide * (1 + (jaw - 1) * low * ahead); v[:, 1] = ey + (v[:, 1] - ey) * (1 + (jaw - 1) * .35 * low * ahead); return v
    def put(it, mt=None, col=1., grow=0.): m_, v, n, uv, cc, f, b = it; q = cc.copy(); q[:, :3] *= col; BAG.put(mt or m_, shape(v + n * grow), n, uv, q, f, b if m_ != FACE else {"Head": sstep(1.55, 1.60, v[:, 1]), "Neck2": 1 - sstep(1.55, 1.60, v[:, 1])})
    for it in got:
        if it[0] in (FACE, EYEB): put(it)
    for it in fine_:
        v = it[1]; high = v[:, 1].mean() > ey + .010
        if high and brow != 1:      # calmer brows: thinner, less steep
            w = v.copy(); mid = ey + .0215; w[:, 1] = mid + (v[:, 1] - mid) * brow + .10 * (.034 - np.abs(v[:, 0])) * (1 - brow); it = (it[0], w) + tuple(it[2:])
        put(it, col=grey)
    V, N = cap_[1], cap_[2]; top = V[:, 1].max(); ctr = A(0, top - .10, V[:, 2].mean()); used = np.unique([k for f in cap_[5] for k in f]); m = Fine("h", 21); rng = m.rng; S = V[used]; ctr = A(0, (S[:, 1].max() + S[:, 1].min()) / 2 + .02, S[:, 2].mean()); crown = A(0, S[:, 1].max(), ctr[2] - .02)
    if hair != "bald": put(cap_, col=1.15 * grey, grow=.007)
    tie = {"bun": crown + A(0, .012, -.075), "topknot": crown + A(0, .018, -.035), "tail": crown + A(0, -.045, -.105)}.get(hair)
    if hair != "bald":      # broad combed locks running from the hairline back to the tie, or down over the head
        pts = S[rng.permutation(len(S))]; keep = []
        for p in pts:
            if all(np.linalg.norm(p - q) > .026 for q in keep): keep.append(p)
        for p in keep:
            o = nrm(p - ctr)
            if tie is not None: g = tie - p; q1, q2 = p + g * .35, p + g * .70; hug = lambda q, r: ctr + nrm(q - ctr) * r; r0 = np.linalg.norm(p - ctr); r1 = np.linalg.norm(tie - ctr) * .97; P_ = (p + o * .002, hug(q1, r0 * .67 + r1 * .33) + o * .012, hug(q2, r0 * .33 + r1 * .67) + o * .010, tie)
            else: d = nrm(A(p[0] * 2.2, -.55 - 1.2 * (p[1] < crown[1] - .05), (.9 if p[2] > ctr[2] + .03 else -.7))); d = nrm(d - o * (d @ o)); L = .052 + .02 * rng.random(); P_ = (p, p + d * L * .4 + o * .014, p + d * L * .8 + o * .013, p + d * L * 1.25 + o * .002)
            clump(m, P_, .0185, c=ctr, th=.34, n=9, kids=0, col=grey * (.9 + .2 * rng.random()), tip=.35)
    if hair == "bun": m.lathe(HAIR, [(.012, -.034), (.040, -.022), (.050, .004), (.038, .030), (.0, .042)], 14, tie + A(0, .004, -.010), col=(grey,) * 3); m.tube("Hero_Bronze", [tie + A(-.075, .018, -.01), tie + A(.075, .002, -.01)], [.0032, .0032], 6); m.lathe(ACCENT, [(0, -.010), (.012, 0), (0, .010)], 8, tie + A(-.078, .018, -.01))
    if hair == "topknot": m.tube(HAIR, [tie + A(0, -.01, -.02), tie + A(0, .030, -.030), tie + A(0, .046, .000), tie + A(0, .034, .038)], [.016, .017, .017, .010], 10, col=(grey,) * 3); m.tube(ACCENT, [tie + A(0, .010, -.028), tie + A(0, .026, -.030)], [.020, .020], 10)
    if hair == "tail": m.tube(HAIR, [tie, tie + A(0, .01, -.04), tie + A(0, -.09, -.055), tie + A(0, -.22, -.035)], [.018, .024, .024, .003], 10, col=(grey,) * 3)
    if beard:
        for i in range(13): a = (i - 6) / 6; p = A(a * .044, ey - .098 + .022 * a * a, 0); hit = max((v[:, 2][np.argsort(np.hypot(v[:, 0] - p[0], v[:, 1] - p[1]))[:4]].max() for mt, v, *_ in got if mt == FACE)); p[2] = hit; clump(m, (p, p + A(a * .004, -.018, .006), p + A(0, -.040, .004), A(a * .010, ey - .098 - beard, hit - .004)), .011, c=ctr, th=.4, n=8, kids=0, col=grey, tip=.35)
        for s in (-1, 1): p = A(s * .006, ey - .052, ez + .034); clump(m, (p, p + A(s * .012, .002, .003), p + A(s * .024, -.008, -.004), p + A(s * .032, -.028, -.012)), .005, c=ctr, th=.5, n=8, kids=0, col=grey, tip=.35)
    for a, v, n, u, cc, f in pieces(m): BAG.put(a, shape(v), n, u, cc, f, {"Head": 1.})
    return dict(crown=crown, ctr=ctr, ey=ey, ez=ez, rad=np.abs(S[:, 0]).max() * wide)
def worn(m, bind): [BAG.put(a, V, N, U, C, F, bind) for a, V, N, U, C, F in pieces(m)]
def kasa(h, mat=STRAW, r=.27, rise=.13, trim=ACCENT):
    m = Fine("k", 31); c = h["crown"] * A(0, 1, 1) + A(0, -.035, .015); m.lathe(mat, [(r, -.010), (r * .66, rise * .42), (r * .33, rise * .80), (.022, rise), (0, rise + .008)], 16, c, uv=2); m.lathe(mat, [(0, rise - .012), (r * .33, rise * .74), (r * .66, rise * .36), (r - .004, -.016)], 16, c, uv=2, col=(.55, .5, .5)); m.tube(trim, [c + A(r * sin(a), -.012, r * cos(a)) for a in np.linspace(0, 2 * pi, 41)], [.0055] * 41, 6, cap=False)
    worn(m, {"Head": 1.})
def headband(h, mat=ACCENT):
    m = Fine("b", 33); y = h["ey"] + .058; t = np.linspace(0, 2 * pi, 49); r = h["rad"] + .013; zf = .108; c = h["ctr"][2] + .008; P = np.stack([r * np.sin(t), y - .014 * np.cos(t), c + (zf + .008) * np.cos(t)], -1); ribbon(m, mat, P, .014, np.stack([np.sin(t), 0 * t, np.cos(t)], -1), .004)
    for s in (-1, 1): b = P[24]; ribbon(m, mat, [b, b + A(s * .03, .008, -.018), b + A(s * .055, -.045, -.03)], .010, (0, .3, -1), .003)
    worn(m, {"Head": 1.})
def scarfed(h, mat=ACCENT):
    """A cloth tied over the hair."""
    m = Fine("b", 35); c = h["ctr"]; t = np.linspace(0, 2 * pi, 61); k = np.linspace(0, 1, 14); top = h["crown"][1] - c[1] + .022; r = h["rad"] + .020; y0 = np.where(np.cos(t) > 0, .040, -.055)[None] * np.abs(np.cos(t))[None] ** .6 + .0
    P = np.stack([r * np.sin(t)[None] * np.cos(k[:, None] * pi / 2) ** .62, c[1] + y0 * (1 - k[:, None]) + top * np.sin(k[:, None] * pi / 2) ** 1.1, c[2] + .006 + (.122 + .004 * np.sin(5 * t))[None] * np.cos(t)[None] * np.cos(k[:, None] * pi / 2) ** .62], -1); sheet(m, mat, P, np.stack([np.repeat(t[None] * .2, 14, 0), np.repeat(k[:, None] * .4, 61, 1)], -1), .9 + .08 * np.sin(5 * t)[None] * (1 - k[:, None]), None, P - c); m.tube(mat, P[0], [.006] * 61, 6, cap=False)
    b = P[0, 30]; m.box(mat, b + A(0, .0, -.012), (.045, .035, .03), bev=.012); [ribbon(m, mat, [b, b + A(s * .02, -.04, -.018), b + A(s * .035, -.09, -.014)], .014, (0, .2, -1), .003) for s in (-1, 1)]; worn(m, {"Head": 1.})

# ---------- things they wear and carry ----------
def apron(hem=.42):
    ys = np.linspace(1.00, hem, 16); th, R, cz = outline(ys, .062); a = np.linspace(-.95, .95, 25); m = Fine("a", 41); r = np.array([np.interp(a % (2 * pi), th, q, period=2 * pi) for q in np.maximum.accumulate(R, 0)]) + .010 * np.linspace(0, 1, 16)[:, None] * (1 + np.sin(a * 9)); P = np.stack([r * np.sin(a), np.repeat(ys[:, None], 25, 1), cz[:, None] + r * np.cos(a)], -1); sheet(m, UNDER, P, P[..., :2] * 1.5, .95, None, P * A(1, 0, 1)); sheet(m, UNDER, P - nrm(P * A(1, 0, 1)) * .004, P[..., :2] * 1.5, .6, None, P * A(1, 0, 1), -1)
    e = np.vstack([P[:, 0], P[-1], P[::-1, -1]]); m.tube(ACCENT, e, [.004] * len(e), 6); c = P[5]; ribbon(m, ACCENT, [c[7], c[12] + A(0, -.03, .012), c[17]], .004, (0, .3, 1), .003)
    for mt, V, N, U, C, F in pieces(m): BAG.put(mt, V, N, U, C, F, legs_bind(V))
def bundle():
    m = Fine("p", 43); z = -.225; m.box(STRAW, (0, 1.24, z), (.34, .40, .20), bev=.05, uv=2); m.tube(MAIN, [A(-.17, 1.475, z), A(.17, 1.475, z)], [.062, .062], 14); [m.tube(ACCENT, [A(x, 1.03, z - .10), A(x, 1.26, z - .112), A(x, 1.46, z - .075), A(x, 1.54, z)], [.006] * 4, 6) for x in (-.10, .10)]
    for s in (-1, 1): ribbon(m, ACCENT, [A(s * .11, 1.43, z + .09), A(s * .115, 1.53, -.05), front(s * .115, 1.42, .030), front(s * .13, 1.28, .034), A(s * .175, 1.12, -.02), A(s * .12, 1.06, z + .09)], .016, [A(0, 0, -1), A(0, 1, 0), A(0, .3, 1), A(0, 0, 1), A(s, 0, .3), A(0, 0, -1)], .005)
    worn(m, {"Chest": .6, "Spine2": .4})
def held(side, make):
    """Something in the hand: modelled along +y through the fist."""
    n = SIDE[side]; w, k, t = J[n + "Hand"], J[n + "HandMiddle2"], J[n + "HandIndex2"] - J[n + "HandPinky2"]; al = nrm(k - w); ac = nrm(t - al * (t @ al)); palm = np.cross(al, ac) * side; g = w + (k - w) * .92 + palm * .030; R = np.stack([np.cross(ac, al), ac, al], 1); m = Fine("w", 45); make(m)
    for a, V, N, U, C, F in pieces(m): BAG.put(a, V @ R.T + g, N @ R.T, U, C, F, {n + "Hand": 1.})
def spear(m): m.tube(LEATHER, [A(0, -.95, 0), A(0, 1.05, 0)], [.015, .014], 8); m.lathe("Hero_Bronze", [(.014, 1.0), (.022, 1.03), (.020, 1.09), (.012, 1.10)], 10); m.box("Hero_Steel", (0, 1.25, 0), (.010, .32, .046), bev=.004); m.tube("Hero_Steel", [A(0, 1.40, 0), A(0, 1.50, 0)], [.018, .001], 6); m.tube(ACCENT, [A(0, .97, .012), A(.01, .86, .025)], [.016, .006], 8)
def broom(m): m.tube(STRAW, [A(0, -.80, 0), A(0, .62, 0)], [.013, .012], 8); m.lathe(STRAW, [(.075, -1.10), (.060, -.96), (.026, -.80), (.018, -.74)], 9, uv=3, col=(.85, .8, .7)); [m.tube(ACCENT, [A(.034 * sin(a) * k, -.83 + .03 * k, .034 * cos(a) * k) for a in np.linspace(0, 2 * pi, 13)], [.004] * 13, 6) for k in (1., .8)]
def hammer(m): m.tube(LEATHER, [A(0, -.10, 0), A(0, .26, 0)], [.014, .013], 8); m.box("Hero_Steel", (0, .28, 0), (.055, .06, .13), bev=.008)
def crate(m_, y=1.10):
    m = Fine("w", 47); c = A(0, y, .30); m.box(STRAW, c, (.36, .22, .26), bev=.012, uv=1.5); [m.box(LEATHER, c + A(0, q, 0), (.375, .022, .275), bev=.005) for q in (-.085, .085)]; rng = m.rng
    for i in range(9): m.lathe(ACCENT if i % 3 else MAIN, [(.0, -.036), (.036, -.012), (.038, .012), (0, .034)], 9, c + A(-.12 + .08 * (i % 4), .125 + .015 * rng.random(), -.07 + .07 * (i // 4)))
    worn(m, {"Spine2": .5, "Chest": .5})
def armour():
    """Laced cuirass, skirt plates and shoulder guards over the robe, like the duelist's but plainer."""
    ys = np.linspace(1.03, 1.40, 14); th, R, cz = outline(ys, .050); ring_sheet("Hero_Steel", ys, R, cz, th, .95, None); m = Fine("g", 51)
    for y in (1.06, 1.14, 1.22, 1.30, 1.385): i = np.abs(ys - y).argmin(); m.tube("Hero_Bronze" if y in (1.06, 1.385) else ACCENT, [A((R[i, j % 96] + .003) * sin(th[j % 96]), y, cz[i] + (R[i, j % 96] + .003) * cos(th[j % 96])) for j in range(0, 97, 3)], [.006] * 33, 6, cap=False)
    for s in (-1, 1): ribbon(m, LEATHER, [front(s * .10, 1.37, .054), A(s * .115, 1.505, .01), A(s * .10, 1.38, -.155)], .024, [A(0, .2, 1), A(0, 1, 0), A(0, .2, -1)], .006)
    [BAG.put(a, V, N, U, C, F) for a, V, N, U, C, F in pieces(m)]
    for i in range(6):      # hanging plates
        a = (i + .5) * pi / 3; m = Fine("t", 53); d = A(sin(a), 0, cos(a))
        for q in range(3): y = .95 - q * .085; r = .205 + q * .018; m.box("Hero_Steel", d * r * A(1.05, 1, .92) + A(0, y, 0), (.165, .080, .012), frame(d), bev=.004, col=(1 - .1 * q,) * 3); m.box(ACCENT, d * (r + .004) * A(1.05, 1, .92) + A(0, y - .034, 0), (.165, .010, .014), frame(d), bev=.003)
        for mt, V, N, U, C, F in pieces(m): c = V.mean(0)[None]; BAG.put(mt, V, N, U, C, F, {k: np.full(len(V), v[0]) for k, v in legs_bind(np.array([[c[0, 0], .80, c[0, 2]]])).items()})
    for s, n in SIDE.items():
        a, e = J[n + "Arm"], J[n + "ForeArm"]; d = nrm(e - a); o = nrm(A(s, .25, 0) - d * (A(s, .25, 0) @ d)); m = Fine("u", 55)
        for q in range(4): c = a + d * (.004 + q * .060) + o * (.054 + .005 * q); R_ = np.stack([np.cross(d, o), d, o], 1); m.box("Hero_Steel", c, (.175, .062, .012), R_, bev=.004, col=(1 - .07 * q,) * 3); m.box(ACCENT, c + d * .026 + o * .005, (.175, .009, .010), R_, bev=.003)
        worn(m, {n + "Arm": .85, n + "Shoulder": .15})
        lifted("Hero_Leather", (FORE[n] > .6) & (HANDS[n] < .3), .012, 1., .2)

# ---------- the cast ----------
def villager(): feet(); trousers(); robe(.66, .035, sleeve="short"); sash(knot=False); hands(); neck(); headband(head("topknot", brow=.7))
def woman(): feet(); robe(.09, .015); sash(.98, 1.13); hands(); neck(); head("bun", jaw=.88, wide=.96, brow=.45)
def elder(): feet(); robe(.12, .03); sash(knot=False); hands(); neck(); head("topknot", jaw=.96, wide=.97, beard=.10, brow=.6, old=True)
def merchant(): feet(); robe(.14, .025, sleeve="short"); sash(); apron(); hands(); neck(); scarfed(head("short", jaw=1.08, wide=1.04, brow=.6))
def worker(): feet(); trousers(top=.86); robe(.72, .03, sleeve="tied"); sash(knot=False); hands(); neck(); kasa(head("short", jaw=1.05, wide=1.02), r=.24)
def sweeper(): worker(); held(1, broom)
def smith(): feet(); trousers(top=.86); robe(.72, .03, sleeve="tied"); sash(knot=False); apron(.55); hands(); neck(); headband(head("short", jaw=1.12, wide=1.05, beard=.045)); held(1, hammer)
def porter(): villager(); crate(None)
def traveller(): feet(); trousers(top=.68); robe(.52, .05); sash(knot=False); bundle(); hands(); neck(); kasa(head("tail", jaw=.95), r=.30, rise=.15)
def guard(): feet(sole=LEATHER); trousers(); robe(.70, .04, sleeve="short"); armour(); sash(.99, 1.04, knot=False, off=.058); hands(); neck(); kasa(head("short", jaw=1.06), mat="Hero_Steel", r=.225, rise=.12, trim="Hero_Bronze"); held(1, spear)
def child(): feet(); trousers(wrap=False); lifted(SKIN, (y_ > .09) & (y_ < .40), 0., 1., 0.); robe(.62, .05, sleeve="short"); sash(.97, 1.06); hands(); neck(); head("topknot", jaw=.82, wide=1.05, brow=.4)
CAST = {"Villager": villager, "Woman": woman, "Elder": elder, "Merchant": merchant, "Worker": worker, "Sweeper": sweeper, "Smith": smith, "Porter": porter, "Traveller": traveller, "Guard": guard, "Child": child}
rh.BUDGET = {FACE: 1900, HAIR: 2300, GREY: 2300, EYEB: 220, SKIN: 1300, MAIN: 3200, ACCENT: 1500, UNDER: 1500, STRAW: 900, "Hero_Wrap": 900, LEATHER: 500, "Hero_Steel": 1500, "Hero_Bronze": 300}; rh.LODS = (1., .34, .10)
# Builds: how wide and deep the body is below the neck, and how big the head sits on it (the game sets the height)
SHAPE = {"Woman": (.875, .92, 1.03), "Elder": (.92, .95, 1.02), "Child": (.86, .92, 1.24), "Merchant": (1.03, 1.10, 1.), "Smith": (1.06, 1.06, 1.), "Villager": (.95, .97, 1.), "Porter": (.97, .98, 1.), "Traveller": (.94, .96, 1.), "Worker": (.97, .98, 1.), "Sweeper": (.94, .96, 1.)}
def figure(name, P):
    w, d, h = SHAPE.get(name, (1, 1, 1)); P = np.asarray(P, float); up = sstep(1.47, 1.56, P[..., 1]); wide = np.abs(P[..., 0]); k = 1 - (1 - w) * (1 - up); arm_ = np.clip((wide - .20) / .1, 0, 1) * (P[..., 1] < 1.5); base = A(0, 1.52, .02); Q = P.copy()
    Q[..., 0] = np.sign(P[..., 0]) * (np.minimum(wide, .20) * k + np.maximum(wide - .20, 0) * (1 - (1 - k) * .3 * (1 - arm_))); Q[..., 2] = P[..., 2] * (1 - (1 - d) * (1 - up) * (1 - arm_)); return base + (Q - base) * (1 + (h - 1) * up)[..., None]
def rig(name):
    arm = armature({k: figure(name, v) for k, v in J.items()}, "SOMA"); bpy.context.view_layer.objects.active = arm; bpy.ops.object.mode_set(mode="EDIT")
    for b in list(arm.data.edit_bones):
        if b.name not in KEEP: arm.data.edit_bones.remove(b)
    bpy.ops.object.mode_set(mode="OBJECT"); return arm
if __name__ == "__main__":
    from apply_motion import export
    a = sys.argv[sys.argv.index("--") + 1:] if "--" in sys.argv else []; shots = a[a.index("--preview") + 1] if "--preview" in a else None; names = [n for n in a if n in CAST] or list(CAST)
    for n in names:
        [bpy.data.objects.remove(o) for o in list(bpy.data.objects)]; BAG.items.clear(); CAST[n](); arm = rig(n); ob, V = mesh(n, BAG.items); bind(ob, V, BAG.items, arm); ob.data.vertices.foreach_set("co", conv(figure(n, V)).astype(np.float32).ravel()); ob.data.update(); light = lods(ob, arm); bpy.data.objects.remove(ob); export([arm] + light, os.path.join(OUT, n + ".fbx"), False)
        if shots:
            for o in light[1:]: o.hide_render = True
            studio(os.path.join(shots, n), [((0, .92, 0), (.35, .12, 1), 2.1), ((0, 1.62, 0), (.5, .05, 1), .55)], (520, 760))
        print("built", n, flush=True)
