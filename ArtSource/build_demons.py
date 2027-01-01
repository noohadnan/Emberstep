"""The demons of Seven Nights, after Japanese folklore. All but the beasts stand on the townsfolk's body and 23 joints, so they play the same movements.

Run:  /Applications/Blender.app/Contents/MacOS/Blender -b --factory-startup --python ArtSource/build_demons.py [-- Oni Wolf ...] [--preview folder]
Writes Assets/Resources/Demons/<name>.fbx in three levels of detail. Then run SetupDemons.All in Unity.
Extra bones: Wing<side>_<n> on the tengu, Leg<side><n>_<m> on the spider woman. The wolf and the nine-tailed
fox-dragon have skeletons of their own (WOLF, FOX).
"""
import os, sys
sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
import build_townsfolk as ts
from build_townsfolk import *
OUT = os.path.join(ROOT, "Assets/Resources/Demons"); os.makedirs(OUT, exist_ok=True)
FLESH, DFACE, EYE, MANE, HORN, IRON, TIGER, ROPE, CLOTH, FUR, FEATHER, SHELL, MARK, GOLD, PAPER, FLAME = ("Demon_" + n for n in ("Flesh", "Face", "Eye", "Mane", "Horn", "Iron", "Tiger", "Rope", "Cloth", "Fur", "Feather", "Shell", "Mark", "Gold", "Paper", "Flame"))
rh.LOOK.update({FLESH: ("T_HeroLeather", "B0483C", 2), DFACE: ("T_HeroFace", "C85A48", 1), EYE: (None, "FFB040", 1), MANE: ("T_HeroHair", "8C8088", 1), HORN: ("T_Bark", "E0D0B0", 2), IRON: ("T_HeroMetal", "4C4E5A", 2), TIGER: ("T_HeroLinen", "D8A040", 3), ROPE: ("T_HeroLinen", "D8C8A0", 5), CLOTH: ("T_HeroLinen", "C8C0B8", 3), FUR: ("T_HeroLinen", "4A5064", 2), FEATHER: ("T_HeroLinen", "262838", 2), SHELL: ("T_HeroLeather", "3A3040", 2), MARK: (None, "D84030", 1), GOLD: ("T_HeroMetal", "D0A050", 3), PAPER: ("T_HeroLinen", "F0EADC", 3), FLAME: (None, "70D8FF", 1)})

# ---------- shared parts ----------
def flesh(sel, off, define=.6, mat=FLESH, shade=1.):
    """The body scan with its muscles drawn harder (define) and swollen or starved (off, metres along the normal)."""
    F = BF[sel[BF].all(1)]; u, inv = np.unique(F, return_inverse=True); o = np.broadcast_to(np.asarray(off, float), (len(BP),)); d = BP - SOFT; deep = np.clip(1 + (d * BN).sum(1) * 26, .45, 1.1) * shade
    calm = np.clip(1 - sum(HANDS.values()) * 1.6, 0, 1) * sstep(.06, .13, y_) * sstep(1.52, 1.47, y_)      # fingers, toes and neck keep their own shape
    V = (BP + d * (define * calm)[:, None] + BN * o[:, None])[u]; BAG.put(mat, V, BN[u], V[:, [0, 1]] * 2.2, np.column_stack([np.repeat(deep[u, None], 3, 1), np.zeros(len(u))]), [tuple(f) for f in inv.reshape(F.shape)])
def limb_off(arm, leg, trunk, belly=0., neck=0.):
    a = np.clip(ARMS, 0, 1); fine = np.clip(sum(HANDS.values()), 0, 1); leg_ = sstep(.98, .80, y_); foot = sstep(.12, .05, y_); o = trunk * (1 - a) * (1 - leg_) + arm * a * (1 - .75 * fine) + leg * leg_ * (1 - .8 * foot)
    return o + belly * np.exp(-((y_ - 1.10) / .10) ** 2) * np.clip(BN[:, 2], 0, 1) * (1 - a) + neck * bump(y_, 1.49, .05) * (x_ < .12)
def demon_head(**k):
    """The townsfolk's head in demon colours."""
    n0 = len(BAG.items); h = ts.head_(**k); swap = {FACE: DFACE, EYEB: EYE, HAIR: MANE}; BAG.items[n0:] = [(swap.get(i[0], i[0]),) + tuple(i[1:]) for i in BAG.items[n0:]]; return h
def spike(m, mat, pts, r, segs=10, col=1.):
    n = len(pts); m.tube(mat, pts, [r * (1 - (i / (n - 1)) ** 1.4) + .0008 for i in range(n)], segs, col=np.outer(np.linspace(.62, 1.1, n), np.ones(3)) * col)
def horns(h, L=.16, r=.021, spread=.052, back=.0, curl=.06):
    m = Fine("h", 61); y = h["ey"] + .082
    for s in (-1, 1): b = A(s * spread, y, h["ez"] - .012); spike(m, HORN, [b - A(0, .02, .012), b + A(s * .014, L * .28, .020 - back * .3), b + A(s * (.020 + curl * .5), L * .62, .010 - back * .7), b + A(s * (.012 + curl * .3), L, -back + .012)], r); m.tube(DFACE, [b + A(s * r * 1.05 * cos(a), .004 + .006 * sin(a), r * 1.05 * sin(a)) for a in np.linspace(0, 2 * pi, 13)], [.007] * 13, 6, cap=False, col=(.7, .7, .7))
    worn(m, {"Head": 1.})
def tusks(h, L=.040, r=.0085):
    m = Fine("t", 63); y = h["ey"] - .078
    for s in (-1, 1): b = A(s * .026, y, h["ez"] + .018); spike(m, HORN, [b, b + A(s * .006, L * .5, .012), b + A(s * .010, L, .006)], r, col=1.15)
    worn(m, {"Head": 1.})
def claws(mat=HORN, L=.030):
    for s, n in SIDE.items():
        m = Fine("c", 65)
        for f in ("Thumb", "Index", "Middle", "Ring", "Pinky"):
            ks = [k for k in J if k.startswith(n + "Hand" + f)]
            if len(ks) < 2: continue
            ks.sort(); a, b = J[ks[-2]], J[ks[-1]]; d = nrm(b - a); spike(m, mat, [b - d * .008, b + d * L * .5, b + d * L + A(0, -.008, 0)], .0062, 8, .6)
        worn(m, {n + "Hand": 1.})
def loin(mat, hem=.70, flare=.05, stripes=False, ragged=.03, seed=3):
    """A hide or rag round the hips with a torn hem."""
    ys = np.linspace(1.04, hem, 18); k = np.linspace(0, 1, 18)[:, None]; th, R, cz = outline(ys, .030 + flare * k[:, 0]); R = np.maximum.accumulate(R, 0); rng = np.random.default_rng(seed); ph = rng.random(4) * 6; R = R * (1 + .05 * np.sin(th * 5 + ph[0] + k * 2) * k + .02 * np.sin(th * 11 + ph[1]) * k); T_ = np.append(th, 2 * pi); Rr = np.column_stack([R, R[:, 0]])
    tear = ragged * (np.sin(T_ * 6 + ph[2]) + .7 * np.sin(T_ * 15 + ph[3]))[None] * k ** 3; Y = ys[:, None] + tear; P = np.stack([Rr * np.sin(T_), Y, cz[:, None] + Rr * np.cos(T_)], -1); sh = np.full(Rr.shape, .95) - .25 * k * .5
    if stripes: sh = np.where(np.sin(T_[None] * 5 + 2.2 * np.sin(k * 7 + T_[None] * 2) + ph[0]) + .25 * np.sin(k * 22) > .45, .10, sh)
    for d, fl, c in ((0, 1, 1.), (-.006, -1, .55)): m = Fine("l", 5); Q = P - nrm(P * A(1, 0, 1)) * -d; sheet(m, mat, Q, np.stack([np.repeat(T_[None] * .3, 18, 0), Y * 1.4], -1), sh * c, None, P * A(1, 0, 1), fl); [BAG.put(a, V, N, U, C, F, legs_bind(V)) for a, V, N, U, C, F in pieces(m)]
    return R[1], cz[1]
def rope_belt(R, cz, y=1.03, r=.024, strips=True):
    """A twisted shrine rope with paper streamers: these were holy men's bonds once."""
    m = Fine("r", 7); a = np.linspace(0, 2 * pi, 121); rr = np.interp(a, np.linspace(0, 2 * pi, 97), np.append(R, R[0])) + r * .7
    for q in range(3): p = a * 14 + q * 2 * pi / 3; m.tube(ROPE, [A((R_ + r * .5 * cos(z)) * sin(t), y + r * .5 * sin(z), cz + (R_ + r * .5 * cos(z)) * cos(t)) for t, R_, z in zip(a, rr, p)], [r * .62] * 121, 6, cap=False)
    worn(m, {"Hips": .6, "Spine1": .4})
    if strips:
        for t in (-.75, -.25, .25, .75): m = Fine("p", 9); R_ = np.interp(t % (2 * pi), a, rr) + r; o = A(sin(t), 0, cos(t)); b = o * R_ + A(0, y, cz); s = np.cross(UP, o); ribbon(m, PAPER, [b, b + A(0, -.05, 0) + s * .022, b + A(0, -.055, 0) - s * .018, b + A(0, -.12, 0) + s * .010 + o * .012, b + A(0, -.125, 0) - s * .022 + o * .012, b + A(0, -.20, 0) + o * .02], .020, o, .003); [BAG.put(mt, V, N, U, C, F, legs_bind(V)) for mt, V, N, U, C, F in pieces(m)]
def kanabo(L=1.05, r=.062, trim=IRON):
    """The ogre's iron club: eight-sided, studded, wrapped at the grip."""
    def make(m):
        m.tube(LEATHER, [A(0, -.22, 0), A(0, .16, 0)], [.024, .026], 10); m.lathe(trim, [(0, -.27), (.034, -.26), (.040, -.235), (.030, -.215)], 12); m.lathe(IRON, [(.026, .15), (.044, .17), (r * .72, .24), (r, L * .72), (r * 1.10, L * .96), (r * .9, L), (0, L + .012)], 8, flat=True, uv=2)
        for i in range(9):
            y = .30 + i * (L - .40) / 8; q = np.interp(y, [.24, L * .72, L * .96], [r * .72, r, r * 1.1])
            for k in range(8): a = (k + .5 * (i % 2)) * pi / 4; o = A(sin(a), 0, cos(a)); spike(m, trim, [o * q * .9 + A(0, y, 0), o * (q + .014) + A(0, y, 0), o * (q + .034) + A(0, y, 0)], .013, 8, 1.2)
        for y in (.235, L * .74): m.tube(trim, [A((r * .95) * sin(a), y, (r * .95) * cos(a)) for a in np.linspace(0, 2 * pi, 17)], [.010] * 17, 6, cap=False)
    return make
def mane(h, L=.45, n=46, front=.0, w=.020, mat=MANE, seed=71, wild=.5, col=1.):
    """Long hair falling from the crown over the back and shoulders. front lets it hang over the face too."""
    m = Fine("m", seed); rng = m.rng; c, R0 = h["ctr"], h["rad"]
    for i in range(n):
        a = (i / n) * 2 * pi; ahead = cos(a)
        if ahead > .45 and rng.random() > front: continue
        o = A(sin(a), 0, cos(a)); up = .35 + .5 * rng.random(); p = c + nrm(o + A(0, up, 0)) * (R0 + .012); q = c + o * (R0 + .030) + A(0, -.03, 0); l = L * (.7 + .5 * rng.random()); out = o * (.03 + wild * .10 * rng.random())
        clump(m, (p, q + out * .5, q + A(0, -l * .5, 0) + out, q + A(rng.normal() * .03, -l, 0) + out * .8 - A(0, 0, .02 if ahead < 0 else 0)), w * (.8 + .5 * rng.random()), c=c - A(0, l * .4, 0), th=.4, n=11, kids=0, col=col * (.75 + .4 * rng.random()), tip=.5, mat=mat)
    for mt, V, N, U, C, F in pieces(m): low = sstep(1.52, 1.30, V[:, 1]); BAG.put(mt, V, N, U, C, F, {"Head": 1 - low * .85, "Chest": low * .85})

# ---------- on the townsfolk's skeleton ----------
def gaki():
    """Hungry ghost: skin and bone with a swollen belly."""
    flesh(y_ < 1.545, limb_off(-.015, -.022, -.016, .085, -.004), 1.7); loin(CLOTH, .74, .02, ragged=.05); h = demon_head(hair="bald", jaw=.82, wide=.98, brow=1.5); mane(h, .26, 34, .25, .010, wild=.25); tusks(h, .020, .005); claws(L=.045)
def oni():
    flesh(y_ < 1.545, limb_off(.026, .024, .024, .050, .030), .9); R, cz = loin(TIGER, .62, .06, True); rope_belt(R, cz); h = demon_head(hair="short", jaw=1.32, wide=1.12, brow=1.7, beard=.06); horns(h); tusks(h); mane(h, .22, 40, 0, .024, wild=1.); claws(L=.022); held(1, kanabo())
    for n in SIDE.values(): lifted(LEATHER, (FORE[n] > .75) & (HANDS[n] < .2), .034, 1., .2)
def king():
    """Shuten-doji, king of the ogres."""
    flesh(y_ < 1.545, limb_off(.032, .028, .030, .070, .036), 1.0); R, cz = loin(TIGER, .46, .10, True, seed=8); rope_belt(R, cz, r=.034); h = demon_head(hair="short", jaw=1.36, wide=1.16, brow=1.9, beard=.16); horns(h, .30, .029, .056, .06, .16); tusks(h, .060, .011); mane(h, .62, 78, 0, .030, wild=1.3); claws(L=.030); held(1, kanabo(1.30, .080, GOLD))
    m = Fine("q", 73); b = A(0, h["ey"] + .094, h["ez"] - .004); spike(m, HORN, [b - A(0, .02, .01), b + A(0, .05, .026), b + A(0, .11, .022)], .018); worn(m, {"Head": 1.})      # a third horn
    m = Fine("b", 75); T_ = BVHTree.FromPolygons((BP + BN * .035).tolist(), BF[(ARMS[BF] < .5).all(1)].tolist())      # prayer beads as big as fists, across the chest
    for t in np.linspace(0, 2 * pi, 23)[:-1]:
        c = A(.15 * sin(t), 1.30 + .16 * cos(t) - .02, 0); f = 1 if t < pi * 2 else -1; p = T_.ray_cast(Vector((c[0], c[1], .7)), Vector((0, 0, -1)), 1.)[0]
        if p is not None: m.lathe(GOLD if int(t * 10) % 3 else MARK, [(0, -.026), (.019, -.018), (.026, 0), (.019, .018), (0, .026)], 8, A(c[0], c[1], p.z + .016))
    worn(m, {"Chest": .7, "Spine2": .3})
    for n in SIDE.values(): lifted(IRON, (FORE[n] > .7) & (HANDS[n] < .2), .044, 1., .2); lifted(IRON, (y_ > .14) & (y_ < .42), .040, .9, .3)
def tengu():
    """Crow demon in a mountain monk's clothes."""
    feet(HORN, LEATHER); trousers(CLOTH); robe(.70, .05, sleeve="short", mat=FEATHER); sash(knot=False, mat=MARK); flesh((HANDS["Left"] + HANDS["Right"] + FORE["Left"] + FORE["Right"] > .5) | ((y_ > 1.40) & (y_ < 1.535) & (x_ < .12)), .0, .8); claws(L=.040); h = demon_head(hair="short", jaw=.8, wide=.95, brow=1.8); mane(h, .20, 44, .0, .020, FEATHER, wild=1.2)
    m = Fine("k", 81); y, z = h["ey"] - .040, h["ez"]; t = np.linspace(0, 1, 12)      # beak
    for lo, k in ((0, 1.), (1, .72)): C = np.stack([0 * t, y - lo * .016 + .012 * np.sin(t * 2.4) - (.055 if not lo else .030) * t ** 2.2, z - .022 + .200 * k * t], -1); a = np.linspace(0, 2 * pi, 17)[None]; w = (.040 * (1 - t ** 1.4) + .001)[:, None]; P = C[:, None] + np.stack([w * np.sin(a), w * np.cos(a) * (.95 if not lo else .55), 0 * w * a], -1); sheet(m, HORN, P, np.stack([a * .1 + 0 * w, t[:, None] * .5 + 0 * a], -1), np.linspace(.75, .28, 12)[:, None], None, P - C[:, None])
    m.box(MARK, h["crown"] + A(0, .004, .060), (.050, .040, .050), bev=.010); worn(m, {"Head": 1.})
    for s, n in SIDE.items():      # wings: an arm of bone, long feathers hanging off it
        b = [A(s * .07, 1.36, -.13), A(s * .42, 1.62, -.30), A(s * .82, 1.50, -.40), A(s * 1.22, 1.20, -.44)]; ch = RIG.chain("Wing" + n, b, "Chest"); m = Fine("w", 83); m.tube(FEATHER, b, [.034, .028, .020, .008], 8, col=(.6, .6, .6))
        for a, V, N, U, C, F in pieces(m): BAG.put(a, V, N, U, C, F, along(1., np.interp(V[:, 0] * s, [.07, .42, .82, 1.22], [0, 1, 2, 3]), ch))
        for row, (cnt, L0, w) in enumerate(((15, .78, .050), (13, .42, .046), (11, .22, .040))):
            m = Fine("f", 85 + row); u = np.linspace(.12, 2.98, cnt)
            for q in u:
                i = min(int(q), 2); r = b[i] + (b[i + 1] - b[i]) * (q - i); fan = q / 3; d = nrm(A(s * (.08 + .75 * fan ** 2), -1 + .35 * fan, -.10)); L = L0 * (.72 + .45 * sin(min(q, 2.6) / 2.6 * pi * .62)); o = A(0, 0, -.012 - .012 * (2 - row)); clump(m, (r + o, r + d * L * .35 + o * 1.5, r + d * L * .7 + o * 1.6, r + d * L + o), w, c=r + A(0, 0, .5), th=.12, n=10, kids=0, col=(.55 + .25 * row) * (.9 + .2 * m.rng.random()), tip=.6, mat=FEATHER)
                got = list(pieces(m)); m.p.clear(); [BAG.put(a, V, N, U, C, F, along(np.ones(len(V)), np.full(len(V), q), ch)) for a, V, N, U, C, F in got]
    held(1, lambda m: (m.tube(LEATHER, [A(0, -.13, 0), A(0, .11, 0)], [.014, .014], 8), m.lathe(GOLD, [(.014, .11), (.036, .115), (.036, .125), (.014, .13)], 12), ribbon(m, IRON, [A(0, .13, 0), A(0, .45, -.012), A(0, .80, -.05)], [.017, .016, .004], (1, 0, 0), .004)))
def spider():
    """Jorogumo: a woman to the waist, a golden orb spider below it."""
    robe(.80, .05, mat=CLOTH); sash(.98, 1.13, mat=MARK); hands(); neck(); claws(L=.050); h = demon_head(hair="bun", jaw=.82, wide=.95, brow=.6); mane(h, .55, 52, 0, .022, wild=.4)
    for a in (-.5, 0, .5): m = Fine("e", 91); y, z = h["ey"] + .040 + .012 * (a == 0), h["ez"] + .012; [m.lathe(EYE, [(0, -.006), (.0065, 0), (0, .006)], 8, A(s * (.012 + .015 * abs(a) * 2), y + .012 * abs(a), z)) for s in (-1, 1)]; worn(m, {"Head": 1.})
    def ball(mat, c, r, n=26, bind={"Hips": 1.}, paint=None, squash=0.):
        m = Fine("b", 93); u = np.linspace(.02, pi - .02, n)[:, None]; a = np.linspace(0, 2 * pi, 41)[None]; d = np.stack([np.sin(u) * np.sin(a), np.cos(u) + 0 * a, np.sin(u) * np.cos(a)], -1); P = A(*c) + d * A(*r) * (1 + squash * d[..., 2:3]); sheet(m, mat, P, np.stack([a * .3 + 0 * u, u * .5 + 0 * a], -1), .85 if paint is None else paint(d), None, d); worn(m, bind)
    ball(SHELL, (0, .84, -.04), (.21, .15, .27)); ball(SHELL, (0, 1.00, -.72), (.36, .33, .48), 34, paint=lambda d: .75 + .25 * np.sin(d[..., 2] * 16) * .4)
    for i in range(5): z = -.42 - i * .15; ball(MARK if i % 2 else GOLD, (0, 1.00 + .335 * sqrt_(1 - ((z + .72) / .48) ** 2) - .010, z), (.16 - .02 * i, .020, .038), 12)
    for s, n in SIDE.items():
        for i in range(4):
            f = (1.05, .38, -.38, -1.0)[i]; d = nrm(A(s, 0, f)); r = A(s * .15, .84, -.02 + .11 * (1.5 - i)); k = r + d * .56 + A(0, .52 - .05 * (i in (1, 2)), 0); t = r + d * 1.18; t[1] = .0; ch = RIG.chain(f"Leg{n}{i}", [r, k, t], "Hips"); m = Fine("l", 95); mid = r * .35 + k * .65; low = k * .45 + t * .55
            m.tube(SHELL, [r, r * .8 + k * .2, mid, k], [.030, .046, .040, .028], 10); m.tube(GOLD, [mid + (k - mid) * .1, mid + (k - mid) * .35], [.043, .040], 10); got = list(pieces(m)); m.p.clear(); [BAG.put(a, V, N, U, C, F, {ch[0]: 1.}) for a, V, N, U, C, F in got]
            m.tube(SHELL, [k + (r - k) * .02, k * .85 + t * .15, low, k * .15 + t * .85, t], [.030, .034, .024, .014, .003], 10); m.tube(GOLD, [k * .62 + t * .38, k * .5 + t * .5], [.031, .028], 10)
            for q in np.linspace(.15, .8, 6): p = k * (1 - q) + t * q; spike(m, SHELL, [p, p + d * .02 + A(0, .02, 0), p + d * .05 + A(0, .015, 0)], .006, 6, .7)
            [BAG.put(a, V, N, U, C, F, {ch[1]: 1.}) for a, V, N, U, C, F in pieces(m)]
sqrt_ = lambda v: float(np.sqrt(max(v, 0)))
def yurei():
    """The ghost of a woman: burial white, hair over her face, and nothing below the hem."""
    robe(.16, .05, mat=CLOTH); sash(.98, 1.10, mat=PAPER, knot=False); hands(); neck(); loin(CLOTH, .04, .13, ragged=.075, seed=12); h = demon_head(hair="short", jaw=.80, wide=.92, brow=.3); mane(h, .70, 84, .62, .021, wild=.25)
    m = Fine("p", 97); p = A(0, h["ey"] + .075, h["ez"] + .030); sheet(m, PAPER, np.array([[p + A(-.045, 0, 0), p + A(0, 0, .010), p + A(.045, 0, 0)], [p + A(-.002, .075, -.012), p + A(0, .078, -.010), p + A(.002, .075, -.012)]]), np.array([[[0, 0], [.5, 0], [1, 0]], [[.5, 1], [.5, 1], [.5, 1]]]) * .1, 1., None, np.tile(A(0, 0, 1), (2, 3, 1))); worn(m, {"Head": 1.})

# ---------- the wolf ----------
WOLF = {"Hips": ((0, .84, -.46), (0, .90, -.10), None), "Spine": ((0, .90, -.10), (0, .92, .26), "Hips"), "Chest": ((0, .92, .26), (0, 1.02, .50), "Spine"), "Neck": ((0, 1.02, .50), (0, 1.17, .72), "Chest"), "Head": ((0, 1.17, .72), (0, 1.12, 1.05), "Neck"), "Jaw": ((0, 1.10, .78), (0, 1.02, 1.00), "Head"),
        "Tail_0": ((0, .90, -.62), (0, .80, -.86), "Hips"), "Tail_1": ((0, .80, -.86), (0, .62, -1.06), "Tail_0"), "Tail_2": ((0, .62, -1.06), (0, .50, -1.26), "Tail_1")}
for s_, n_ in SIDE.items():
    for leg_, par_, pts_ in (("Front", "Chest", ((.13, .84, .36), (.15, .54, .27), (.145, .25, .34), (.145, .04, .36))), ("Back", "Hips", ((.12, .82, -.46), (.155, .54, -.32), (.150, .28, -.60), (.150, .04, -.54)))):
        for i_ in range(3): WOLF[f"{leg_}{n_}_{i_}"] = (tuple(A(s_, 1, 1) * A(*pts_[i_])), tuple(A(s_, 1, 1) * A(*pts_[i_ + 1])), par_ if i_ == 0 else f"{leg_}{n_}_{i_ - 1}")
SKEL = WOLF      # the skeleton of the beast being built
def near(V, names, sharp=5):
    """Weights by distance to the named bones."""
    d = {}
    for n in names: a, b = A(*SKEL[n][0]), A(*SKEL[n][1]); t = np.clip(((V - a) @ (b - a)) / ((b - a) @ (b - a)), 0, 1); d[n] = 1 / (np.linalg.norm(V - a - t[:, None] * (b - a), axis=1) + .015) ** sharp
    tot = sum(d.values()); return {k: v / tot for k, v in d.items()}
def hide(rings, names, mat=FUR, col=1., segs=28, shade=None):
    """Skin through ellipses (x, y, z, half width, half height) that stand square to their path."""
    R = np.array(rings, float); t = np.linspace(0, 1, len(R)); u = np.linspace(0, 1, len(R) * 5); from_ = smooth(t, R, len(u)); R = np.asarray(from_)[:, 1:] if np.asarray(from_).shape[1] == 6 else np.asarray(from_); C = R[:, :3]; T = nrm(np.gradient(C, axis=0)); X = nrm(A(1, 0, 0) - T * T[:, :1]); U_ = np.cross(T, X); a = np.linspace(0, 2 * pi, segs + 1)[None]; P = C[:, None] + X[:, None] * (R[:, 3:4] * np.sin(a))[..., None] + U_[:, None] * (R[:, 4:5] * np.cos(a))[..., None]
    under = .72 + .28 * np.cos(a); m = Fine("h", 101); sheet(m, mat, P, np.stack([a * .16 + 0 * R[:, :1], np.linspace(0, 1, len(R))[:, None] * 1.5 + 0 * a], -1), np.clip(col * under, .2, 1.1), None, P - C[:, None]); [BAG.put(q, V, N, U, C_, F, near(V, names)) for q, V, N, U, C_, F in pieces(m)]; return C, X, U_, R
def wolf():
    body = ("Hips", "Spine", "Chest", "Neck"); C, X, U_, R = hide([(0, .80, -.70, .03, .04), (0, .84, -.62, .105, .125), (0, .86, -.46, .145, .165), (0, .87, -.20, .130, .150), (0, .86, .05, .150, .185), (0, .87, .28, .170, .225), (0, .95, .46, .150, .205), (0, 1.06, .60, .120, .160), (0, 1.15, .72, .105, .125), (0, 1.17, .78, .06, .07)], body)
    hide([(0, 1.16, .62, .06, .07), (0, 1.18, .69, .130, .130), (0, 1.185, .78, .138, .124), (0, 1.155, .88, .092, .088), (0, 1.130, .97, .062, .058), (0, 1.118, 1.07, .050, .046), (0, 1.115, 1.105, .020, .018)], ("Head",), col=.95); hide([(0, 1.075, .76, .07, .04), (0, 1.055, .88, .056, .026), (0, 1.040, .98, .040, .019), (0, 1.036, 1.05, .014, .010)], ("Jaw",), col=.7)
    for s, n in SIDE.items():
        q = lambda *r: [(s * a, b, c, d, e) for a, b, c, d, e in r]
        hide(q((.09, .95, .34, .05, .06), (.12, .84, .36, .085, .115), (.145, .68, .31, .066, .085), (.15, .54, .27, .046, .054), (.147, .40, .31, .036, .040), (.145, .25, .34, .034, .036), (.145, .12, .35, .032, .034), (.145, .05, .37, .044, .050), (.145, .02, .40, .040, .050)), ("Chest",) + tuple(f"Front{n}_{i}" for i in range(3)), col=.92)
        hide(q((.07, .94, -.48, .05, .07), (.11, .82, -.46, .090, .150), (.145, .68, -.38, .076, .120), (.155, .54, -.33, .052, .070), (.152, .41, -.47, .036, .044), (.150, .28, -.60, .032, .036), (.150, .15, -.57, .030, .034), (.150, .05, -.53, .042, .050), (.150, .02, -.49, .038, .050)), ("Hips",) + tuple(f"Back{n}_{i}" for i in range(3)), col=.92)
        for f, z in (("Front", .40), ("Back", -.49)):
            m = Fine("c", 103); [spike(m, HORN, [A(s * .146 + x, .030, z + .030), A(s * .146 + x * 1.2, .026, z + .062), A(s * .146 + x * 1.3, .004, z + .082)], .0085, 8, .5) for x in (-.026, -.009, .009, .026)]; worn(m, {f"{f}{n}_2": 1.})
        m = Fine("e", 105); e = A(s * .066, 1.275, .72); P = np.array([[e + A(-.030, 0, .012), e + A(0, .012, -.012), e + A(.034, -.008, .0)], [e + A(s * .010 - .018, .065, .004), e + A(s * .012, .070, -.012), e + A(s * .014 + .018, .062, 0)], [e + A(s * .020 - .001, .125, .006), e + A(s * .020, .127, .004), e + A(s * .020 + .001, .125, .004)]]); [sheet(m, FUR, P + A(0, 0, .004 * f), np.zeros((3, 3, 2)) + np.linspace(0, .2, 3)[:, None, None], .8 if f < 0 else .35, None, np.tile(A(0, 0, -1.), (3, 3, 1)), 1 if f < 0 else -1) for f in (-1, 1)]
        m.lathe(EYE, [(0, -.014), (.012, -.006), (.015, 0), (.012, .006), (0, .014)], 10, A(s * .080, 1.200, .872)); [spike(m, HORN, [A(s * x, 1.085, z), A(s * x, 1.066, z + .003), A(s * x * .96, 1.085 - l, z)], .0065, 8, 1.2) for x, z, l in ((.030, 1.045, .055), (.034, 1.01, .026), (.038, .975, .030), (.042, .94, .026))]; worn(m, {"Head": 1.})
        m = Fine("j", 106); [spike(m, HORN, [A(s * x, 1.050, z), A(s * x, 1.066, z), A(s * x, 1.050 + l, z)], .0055, 8, 1.2) for x, z, l in ((.020, 1.010, .044), (.028, .965, .024), (.034, .925, .024))]; worn(m, {"Jaw": 1.})
    m = Fine("n", 107); m.lathe(SHELL, [(0, -.016), (.018, -.010), (.022, 0), (.016, .012), (0, .018)], 10, A(0, 1.128, 1.085)); worn(m, {"Head": 1.})
    rng = np.random.default_rng(5)
    def coat(k0, k1, n, a0, a1, L, w, names, mat=FUR, lift=.35):
        """Shaggy locks lying back along the body, between two stations and two angles from the spine."""
        for _ in range(n):
            i = int(np.interp(rng.random(), [0, 1], [k0, k1]) * (len(C) - 1)); a = (a0 + (a1 - a0) * rng.random()) * rng.choice((-1, 1)); o = X[i] * R[i, 3] * sin(a) + U_[i] * R[i, 4] * cos(a); p = C[i] + o * .94; out = nrm(o); T = nrm(C[max(i - 2, 0)] - C[min(i + 2, len(C) - 1)]); l = L * (.7 + .6 * rng.random()); m = Fine("f", int(rng.integers(9999)))
            clump(m, (p, p + T * l * .3 + out * l * lift, p + T * l * .7 + out * l * lift * .9 - UP * l * .10, p + T * l - UP * l * .28 + out * l * .10), w * (.7 + .6 * rng.random()), c=C[i], th=.35, n=8, kids=0, col=.62 + .5 * rng.random(), tip=.5, mat=mat); [BAG.put(q, V, N, U, C_, F, near(V[:1], names).__class__({k: np.full(len(V), v[0]) for k, v in near(p[None], names).items()})) for q, V, N, U, C_, F in pieces(m)]
    coat(.62, .97, 170, 0, 2.9, .20, .034, body, lift=.45); coat(.10, .66, 90, 0, .9, .15, .028, body, lift=.40); coat(.08, .62, 60, .9, 2.6, .10, .026, body, lift=.20); coat(.60, .80, 26, 2.4, 3.1, .22, .034, body, lift=.30)
    tail_ = [A(*WOLF[f"Tail_{i}"][0]) for i in range(3)] + [A(*WOLF["Tail_2"][1])]; names = tuple(f"Tail_{i}" for i in range(3))
    for q in np.linspace(0, 2.9, 64):
        i = int(q); p = tail_[i] + (tail_[i + 1] - tail_[i]) * (q - i); T = nrm(tail_[i + 1] - tail_[i]); a = rng.random() * 6.28; o = nrm(np.cross(T, A(sin(a), cos(a), .1))); l = .20 * (1 - .10 * q); m = Fine("t", int(rng.integers(9999))); clump(m, (p, p + T * l * .3 + o * .055, p + T * l * .7 + o * .050, p + T * l + o * .010), .034, c=p, th=.4, n=8, kids=0, col=.6 + .45 * rng.random(), tip=.5, mat=FUR); [BAG.put(u, V, N, U, C_, F, {k: np.full(len(V), v[0]) for k, v in near((p + T * .03)[None], names).items()}) for u, V, N, U, C_, F in pieces(m)]
# ---------- the fox-dragon ----------
TAILS, LINKS = 9, 6
FOX = {"Hips": ((0, .98, -.80), (0, 1.06, -.36), None), "Spine": ((0, 1.06, -.36), (0, 1.20, .06), "Hips"), "Chest": ((0, 1.20, .06), (0, 1.25, .50), "Spine"), "Neck_0": ((0, 1.25, .50), (0, 1.24, .78), "Chest"), "Neck_1": ((0, 1.24, .78), (0, 1.20, 1.02), "Neck_0"),
       "Head": ((0, 1.20, 1.02), (0, 1.04, 1.66), "Neck_1"), "Jaw": ((0, 1.05, 1.14), (0, .88, 1.56), "Head")}
for s_, n_ in SIDE.items():
    for leg_, par_, pts_ in (("Front", "Chest", ((.30, 1.12, .40), (.48, .68, .22), (.43, .22, .44), (.43, .05, .66))), ("Back", "Hips", ((.22, .92, -.76), (.38, .56, -.42), (.33, .27, -.92), (.33, .05, -.74)))):
        for i_ in range(3): FOX[f"{leg_}{n_}_{i_}"] = (tuple(A(s_, 1, 1) * A(*pts_[i_])), tuple(A(s_, 1, 1) * A(*pts_[i_ + 1])), par_ if i_ == 0 else f"{leg_}{n_}_{i_ - 1}")
def tail_path(i):
    """The joints of one tail. The nine stand in a wide fan, longer than the body, each rising and then bending over outward."""
    f = (i - (TAILS - 1) / 2) / ((TAILS - 1) / 2); p = A(f * .13, 1.06 - .06 * abs(f), -1.00 + .05 * abs(f)); out = [p]; up = 1.12 - .78 * abs(f) + .16 * (i % 2)
    for k in range(LINKS): e = up + (-.30, .05, .10, -.25, -.75, -.95)[k]; y = f * (.85 + .17 * k); p = p + (.42, .58, .66, .66, .62, .54)[k] * A(sin(y) * cos(e), sin(e), -cos(y) * cos(e)); out.append(p)
    return out
for i_ in range(TAILS):
    for k_ in range(LINKS): FOX[f"Tail{i_}_{k_}"] = (tuple(tail_path(i_)[k_]), tuple(tail_path(i_)[k_ + 1]), "Hips" if k_ == 0 else f"Tail{i_}_{k_ - 1}")
def still(m, V0, names):
    """Binds everything in m the way one point of the skin moves, so a lock of hair stays in one piece."""
    w = {k: v[0] for k, v in near(np.asarray(V0, float)[None], names).items()}; [BAG.put(q, V, N, U, C_, F, {k: np.full(len(V), v) for k, v in w.items()}) for q, V, N, U, C_, F in pieces(m)]
def fox():
    """Tamamo: a nine-tailed fox grown into a dragon. Built like a hunting beast: shoulders above everything, head carried low, arms that can grab."""
    body = ("Hips", "Spine", "Chest", "Neck_0", "Neck_1"); rng = np.random.default_rng(9)
    C, X, U_, R = hide([(0, 1.02, -1.06, .04, .05), (0, 1.00, -.98, .17, .17), (0, .97, -.78, .25, .25), (0, 1.00, -.48, .20, .20), (0, 1.08, -.20, .225, .24), (0, 1.13, .10, .33, .34), (0, 1.15, .36, .37, .38), (0, 1.17, .58, .30, .33), (0, 1.18, .78, .215, .25), (0, 1.18, .96, .185, .205), (0, 1.17, 1.06, .12, .13)], body)
    hide([(0, 1.17, .92, .09, .10), (0, 1.185, 1.02, .205, .180), (0, 1.175, 1.14, .222, .176), (0, 1.140, 1.26, .172, .142), (0, 1.095, 1.38, .122, .112), (0, 1.060, 1.50, .100, .092), (0, 1.040, 1.62, .088, .074), (0, 1.030, 1.69, .058, .050), (0, 1.028, 1.71, .02, .018)], ("Head",), col=1.02)
    hide([(0, 1.02, 1.04, .13, .075), (0, .965, 1.18, .128, .066), (0, .925, 1.32, .096, .050), (0, .900, 1.46, .076, .040), (0, .895, 1.57, .058, .034), (0, .900, 1.61, .02, .014)], ("Jaw",), col=.72)
    top = lambda u: int(round(u * (len(C) - 1)))
    for u in np.linspace(.20, .92, 24):      # belly plates, each lapping over the next
        i, j = top(u), min(top(u) + 3, len(C) - 1); a = np.linspace(pi * .70, pi * 1.30, 13); ring = lambda k, g: np.stack([C[k] + X[k] * R[k, 3] * g * sin(t) + U_[k] * R[k, 4] * g * cos(t) for t in a]); P = np.stack([ring(i, 1.09), ring((i + j) // 2, 1.08), ring(j, 1.01)]); m = Fine("b", 111); sheet(m, GOLD, P, np.zeros((3, 13, 2)) + np.linspace(0, .3, 13)[None, :, None], np.array([1.0, .8, .45])[:, None], None, P - C[i]); still(m, C[i] - U_[i] * R[i, 4], body)
    for u in np.linspace(.08, .97, 30):      # a crest of blades down the back, tallest over the shoulders
        i = top(u); T = nrm(C[max(i - 2, 0)] - C[min(i + 2, len(C) - 1)]); p = C[i] + U_[i] * R[i, 4] * .92; h = .10 + .20 * np.exp(-((u - .58) / .20) ** 2); m = Fine("r", 112); spike(m, SHELL, [p, p + U_[i] * h * .6 + T * h * .35, p + U_[i] * h * .85 + T * h * 1.2], .046, 7); still(m, p, body)
        if .35 < u < .85:
            for s in (-1, 1): q = C[i] + X[i] * s * R[i, 3] * .62 + U_[i] * R[i, 4] * .78; m = Fine("r", 113); spike(m, SHELL, [q, q + nrm(q - C[i]) * h * .35 + T * h * .4, q + nrm(q - C[i]) * h * .4 + T * h], .034, 6, .9); still(m, q, body)
    def coat(k0, k1, n, a0, a1, L, w, mat, lift):
        for _ in range(n):
            i = top(k0 + (k1 - k0) * rng.random()); a = (a0 + (a1 - a0) * rng.random()) * rng.choice((-1, 1)); o = X[i] * R[i, 3] * sin(a) + U_[i] * R[i, 4] * cos(a); p = C[i] + o * .94; out = nrm(o); T = nrm(C[max(i - 2, 0)] - C[min(i + 2, len(C) - 1)]); l = L * (.7 + .6 * rng.random()); m = Fine("f", int(rng.integers(9999)))
            clump(m, (p, p + T * l * .3 + out * l * lift, p + T * l * .7 + out * l * lift * .9, p + T * l - UP * l * .15 + out * l * .12), w * (.7 + .6 * rng.random()), c=C[i], th=.35, n=8, kids=0, col=.66 + .5 * rng.random(), tip=.5, mat=mat); still(m, p, body)
    coat(.50, .98, 150, .05, 1.20, .40, .050, MANE, .42); coat(.40, .97, 110, 1.0, 1.95, .24, .046, FUR, .32); coat(.04, .55, 100, .2, 1.8, .18, .040, FUR, .25)
    for s, n in SIDE.items():
        q = lambda *r: [(s * a, b, c, d, e) for a, b, c, d, e in r]
        # Arms: a great shoulder, a bent elbow, a forearm as thick as the thigh and a spread hand
        hide(q((.16, 1.27, .36, .09, .12), (.27, 1.17, .39, .170, .220), (.36, 1.00, .34, .160, .200), (.45, .80, .26, .122, .145), (.48, .66, .23, .100, .115), (.47, .56, .27, .108, .118)), ("Chest", f"Front{n}_0", f"Front{n}_1"), col=.95); hide(q((.475, .62, .24, .112, .122), (.465, .50, .30, .126, .130), (.45, .36, .37, .105, .108), (.43, .23, .44, .082, .085), (.43, .13, .52, .098, .088), (.43, .08, .62, .118, .070), (.43, .055, .70, .100, .046)), tuple(f"Front{n}_{i}" for i in range(1, 3)), SHELL)
        hide(q((.10, 1.08, -.80, .09, .12), (.20, .95, -.78, .160, .235), (.30, .76, -.62, .145, .200), (.37, .58, -.45, .100, .125), (.365, .48, -.55, .076, .092)), ("Hips", f"Back{n}_0", f"Back{n}_1"), col=.95); hide(q((.37, .52, -.50, .084, .096), (.35, .40, -.72, .070, .078), (.33, .27, -.90, .066, .072), (.33, .15, -.86, .068, .070), (.33, .08, -.76, .094, .066), (.33, .055, -.66, .084, .046)), tuple(f"Back{n}_{i}" for i in range(1, 3)), SHELL)
        for f, x0, z, L, fan in (("Front", .43, .68, .26, .9), ("Back", .33, -.64, .17, .6)):
            m = Fine("c", 114)
            for d in (-1, -.34, .34, 1): b = A(s * x0 + d * .082, .062, z + .035 * (1 - abs(d))); w = A(d * fan * .35, 0, 1.); spike(m, GOLD, [b - w * .05, b + w * L * .35 + A(0, .045, 0), b + w * L * .75 + A(0, .028, 0), b + w * L - A(0, .058, 0)], .030, 8, .9)
            worn(m, {f"{f}{n}_2": 1.})
        for t in np.linspace(.1, .9, 5): b = A(s * .47, .62, .24) * (1 - t) + A(s * .43, .23, .44) * t; m = Fine("v", 119); spike(m, SHELL, [b + A(s * .07, 0, -.05), b + A(s * .13, .03, -.13), b + A(s * .15, .09, -.22)], .030, 6, .9); still(m, b, (f"Front{n}_1",))      # blades along the forearm
        m = Fine("e", 115); e = A(s * .125, 1.315, 1.03)      # long ears laid back, dark inside
        P = np.array([[e + A(-.062, -.02, .030), e + A(0, .014, -.030), e + A(.066, -.030, .004)], [e + A(s * .09 - .056, .20, -.10), e + A(s * .095, .215, -.145), e + A(s * .10 + .056, .19, -.115)], [e + A(s * .17 - .030, .42, -.25), e + A(s * .175, .43, -.275), e + A(s * .18 + .030, .41, -.26)], [e + A(s * .215 - .002, .58, -.40), e + A(s * .215, .585, -.40), e + A(s * .215 + .002, .58, -.40)]])
        for f in (-1, 1): sheet(m, FUR if f < 0 else MARK, P + A(0, -.004 * f, .007 * f), np.zeros((4, 3, 2)) + np.linspace(0, .2, 4)[:, None, None], .95 if f < 0 else .5, None, np.tile(A(0, 0, -1.), (4, 3, 1)), 1 if f < 0 else -1)
        spike(m, EYE, [A(s * .190, 1.262, 1.165), A(s * .168, 1.222, 1.245), A(s * .118, 1.178, 1.320)], .026, 8)      # long, slanted eyes under a heavy brow
        m.tube(SHELL, [A(s * .205, 1.315, 1.10), A(s * .188, 1.290, 1.205), A(s * .130, 1.232, 1.315), A(s * .070, 1.185, 1.400)], [.010, .034, .028, .006], 8)
        m.tube(MARK, [A(s * .205, 1.235, 1.13), A(s * .196, 1.178, 1.22), A(s * .150, 1.128, 1.34), A(s * .112, 1.095, 1.46)], [.005, .017, .013, .002], 8); m.tube(MARK, [A(s * .215, 1.170, 1.06), A(s * .208, 1.115, 1.16), A(s * .160, 1.070, 1.27)], [.004, .016, .002], 8)
        b = A(s * .075, 1.330, 1.08)      # antlers: a main beam sweeping back, three tines
        main = [b, b + A(s * .10, .17, -.10), b + A(s * .24, .33, -.28), b + A(s * .29, .54, -.44), b + A(s * .21, .74, -.54)]; spike(m, GOLD, main, .044, 9)
        for k, d in ((1, A(s * .07, .12, .15)), (2, A(s * .17, .12, .08)), (3, A(s * .13, .11, -.11))): spike(m, GOLD, [main[k], main[k] + d * .6 + A(0, .02, 0), main[k] + d * 1.5 + A(0, .08, 0)], .026, 7)
        m.tube(GOLD, [A(s * .075, 1.050, 1.66), A(s * .22, 1.10, 1.72), A(s * .40, 1.04, 1.54), A(s * .54, .92, 1.22), A(s * .60, .86, .86)], [.013, .013, .011, .007, .001], 6)      # whiskers
        [spike(m, PAPER, [A(s * x, 1.005, z), A(s * x * 1.03, .965, z + .008), A(s * x * .97, 1.005 - l, z - .004)], r_, 8, 1.2) for x, z, l, r_ in ((.030, 1.685, .07, .012), (.066, 1.655, .185, .021), (.080, 1.585, .075, .015), (.088, 1.52, .100, .017), (.096, 1.455, .080, .015), (.104, 1.39, .095, .016), (.116, 1.32, .070, .014), (.130, 1.25, .060, .013))]
        for _ in range(26): p = A(s * (.16 + .05 * rng.random()), 1.02 + .20 * rng.random(), .98 + .14 * rng.random()); clump(m, (p, p + A(s * .09, -.03, -.10), p + A(s * .13, -.13, -.25), p + A(s * .09, -.27, -.37)), .044, c=p - A(s * .1, 0, 0), th=.35, n=8, kids=0, col=.75 + .4 * rng.random(), tip=.5, mat=FUR)
        worn(m, {"Head": 1.}); m = Fine("j", 116); [spike(m, PAPER, [A(s * x, y - .02, z), A(s * x * 1.03, y + .02, z + .004), A(s * x * .97, y + l, z - .004)], r_, 8, 1.2) for x, y, z, l, r_ in ((.022, .925, 1.585, .05, .010), (.052, .925, 1.555, .140, .018), (.064, .930, 1.48, .065, .013), (.074, .940, 1.41, .080, .014), (.084, .950, 1.34, .060, .012), (.096, .965, 1.27, .055, .012))]; worn(m, {"Jaw": 1.})
    m = Fine("n", 117); m.lathe(SHELL, [(0, -.026), (.030, -.016), (.036, 0), (.026, .020), (0, .030)], 10, A(0, 1.066, 1.695)); p = A(0, 1.335, 1.165); m.lathe(FLAME, [(0, -.045), (.026, -.022), (.034, 0), (.026, .022), (0, .055)], 10, p); worn(m, {"Head": 1.})      # the jewel on her brow
    m = Fine("g", 118); p = A(0, .93, 1.16); [clump(m, (p + A(x, -.02, 0), p + A(x * 1.3, -.13, .02), p + A(x * 1.4, -.25, -.06), p + A(x, -.38, -.18)), .040, c=p, th=.35, n=8, kids=0, col=.9, tip=.5, mat=MANE) for x in (-.06, 0, .06)]; worn(m, {"Jaw": 1.})
    for i in range(TAILS):
        P = smooth(np.arange(LINKS + 1.), np.array(tail_path(i)), 61)[:, 1:]; names = tuple(f"Tail{i}_{k}" for k in range(LINKS)); pt = lambda q: P[min(int(q * 10), 60)]; girth = lambda q: float(np.interp(q, [0, .5, 1.5, 3., 4.3, 5.2, 5.7, 6], [.055, .095, .125, .140, .130, .095, .050, .01]))
        hide([(*pt(q), girth(q), girth(q)) for q in np.linspace(0, 4.9, 11)], names, FUR, .95, 14); hide([(*pt(q), girth(q) * (1.07 if q > 4.55 else .9), girth(q) * (1.07 if q > 4.55 else .9)) for q in np.linspace(4.45, 6, 7)], names[3:], FLAME, 1., 12)
        for _ in range(46):
            q = .25 + 5.5 * rng.random(); p = pt(q); T = nrm(pt(min(q + .2, 6)) - pt(q - .2)); a = rng.random() * 6.28; o = nrm(np.cross(T, A(sin(a), cos(a), .1))); rad = girth(q); l = .32 * (.7 + .5 * rng.random()); m = Fine("t", int(rng.integers(9999)))
            clump(m, (p + o * rad * .9, p + T * l * .3 + o * (rad + .035), p + T * l * .7 + o * (rad + .045), p + T * l + o * (rad * .8 + .02)), .050, c=p, th=.35, n=8, kids=0, col=.68 + .45 * rng.random(), tip=.5, mat=FLAME if q > 4.5 else FUR); still(m, p + T * .03, names)
def beast_rig():
    ad = bpy.data.armatures.new("WOLF"); ob = bpy.data.objects.new("WOLF", ad); bpy.context.scene.collection.objects.link(ob); bpy.context.view_layer.objects.active = ob; bpy.ops.object.mode_set(mode="EDIT")
    for n, (h, t, p) in SKEL.items(): b = ad.edit_bones.new(n); b.head, b.tail = conv(A(*h)), conv(A(*t)); b.parent = ad.edit_bones[p] if p else None
    bpy.ops.object.mode_set(mode="OBJECT"); return ob

CAST = {"Gaki": gaki, "Oni": oni, "King": king, "Tengu": tengu, "Spider": spider, "Yurei": yurei, "Wolf": wolf, "Fox": fox}
BEASTS = {"Wolf": WOLF, "Fox": FOX}
ts.SHAPE.update({"Gaki": (.86, .84, 1.16), "Oni": (1.26, 1.28, 1.06), "King": (1.32, 1.34, 1.06), "Tengu": (1., 1., 1.), "Spider": (.875, .92, 1.03), "Yurei": (.86, .90, 1.02)})
rh.BUDGET = {DFACE: 1800, EYE: 260, MANE: 3200, FLESH: 5200, HORN: 1300, IRON: 1500, TIGER: 1400, ROPE: 1600, CLOTH: 3000, FUR: 9500, FEATHER: 5200, SHELL: 4200, MARK: 700, GOLD: 1100, PAPER: 600, FLAME: 2600, SKIN: 1300, UNDER: 900, ACCENT: 900, LEATHER: 700}; rh.LODS = (1., .38, .13)
if __name__ == "__main__":
    from apply_motion import export
    a = sys.argv[sys.argv.index("--") + 1:] if "--" in sys.argv else []; shots = a[a.index("--preview") + 1] if "--preview" in a else None; names = [n for n in a if n in CAST] or list(CAST)
    for n in names:
        [bpy.data.objects.remove(o) for o in list(bpy.data.objects)]; BAG.items.clear(); RIG.extra.clear(); RIG.chains.clear(); SKEL = BEASTS.get(n, WOLF); rh.BUDGET[FUR] = 15000 if n == "Fox" else 9500; CAST[n](); fit = (lambda P: np.asarray(P, float)) if n in BEASTS else (lambda P, n=n: figure(n, P))
        if n in BEASTS: RIG.extra.update({k: v for k, v in SKEL.items() if k not in NAMES}); arm = beast_rig()
        else:
            arm = ts.rig(n); bpy.context.view_layer.objects.active = arm; bpy.ops.object.mode_set(mode="EDIT")
            for b, (h, t, p) in RIG.extra.items(): e = arm.data.edit_bones.new(b); e.head, e.tail = conv(fit(h[None])[0]), conv(fit(t[None])[0]); e.parent = arm.data.edit_bones[p]
            bpy.ops.object.mode_set(mode="OBJECT")
        ob, V = mesh(n, BAG.items); bind(ob, V, BAG.items, arm); ob.data.vertices.foreach_set("co", conv(fit(V)).astype(np.float32).ravel()); ob.data.update(); light = lods(ob, arm); bpy.data.objects.remove(ob); export([arm] + light, os.path.join(OUT, n + ".fbx"), False)
        if shots:
            for o in light[1:]: o.hide_render = True
            if n == "Fox": studio(os.path.join(shots, n), [((0, 1.7, -1.0), (.75, .15, 1), 8.6), ((0, 1.7, -1.0), (1, .05, .05), 8.6), ((0, 1.10, .9), (.7, .1, 1), 2.6)], (760, 620)); continue
            big = n in ("Tengu", "Spider"); studio(os.path.join(shots, n), [((0, .95, 0), (.55, .15, 1), 2.9 if big else 2.35)] + ([((0, .8, 0), (1, .1, .1), 2.5)] if n in ("Wolf", "Spider") else [((0, 1.62, 0), (.5, .05, 1), .75)]), (620, 620))
        print("built", n, flush=True)
