"""Models the Crimson Courtyard environment and exports one FBX per module.

Run:  /Applications/Blender.app/Contents/MacOS/Blender -b --factory-startup --python ArtSource/build_environment.py
      add  -- wall north ...  to rebuild only some modules (see BUILD at the bottom)
Everything is authored in Unity space (metres, Y up, north = +Z) and converted on export.
Vertex colour RGB = painted shade/tint, vertex alpha = wind sway.
"""
import bpy, numpy as np, os, sys, math
from math import sin, cos, pi, radians

ROOT = os.path.dirname(os.path.dirname(os.path.abspath(__file__)))
OUT = os.path.join(ROOT, "Assets/Art/Environment/Models")
A = lambda *v: np.array(v, float)
UP = A(0, 1, 0)
def nrm(v): return v / (np.linalg.norm(v, axis=-1, keepdims=True) + 1e-9)
def rotY(d): a = radians(d); return np.array([[cos(a), 0, sin(a)], [0, 1, 0], [-sin(a), 0, cos(a)]])
def frame(fwd, up=UP):
    f = nrm(fwd); r = np.cross(up, f)
    r = nrm(r) if np.linalg.norm(r) > 1e-5 else A(1, 0, 0)
    return np.stack([r, np.cross(f, r), f], 1)      # columns: right, up, forward

class Module:
    def __init__(s, name, seed=1):
        s.name = name; s.p = {}; s.R = np.eye(3); s.T = np.zeros(3); s.rng = np.random.default_rng(seed)
    def at(s, pos=(0, 0, 0), yaw=0): s.T = A(*pos); s.R = rotY(yaw); return s
    def add(s, mat, V, F, UV, N=None, C=(1, 1, 1), W=0., out=None):
        """F: quads/tris index lists. out: per-face outward hint (vector or function of face centre)."""
        V = np.asarray(V, float); F = [tuple(f) for f in F]
        def fn(f): return np.cross(V[f[1]] - V[f[0]], V[f[2]] - V[f[0]]) + (np.cross(V[f[2]] - V[f[0]], V[f[3]] - V[f[0]]) if len(f) > 3 else 0)
        nf = [fn(f) for f in F]
        for i, f in enumerate(F):
            h = N[list(f)].sum(0) if N is not None else (out(V[list(f)].mean(0)) if callable(out) else A(*out))
            if np.dot(nf[i], h) < 0: F[i] = f[::-1]; nf[i] = -nf[i]
        if N is None:
            N = np.zeros_like(V)
            for f, n in zip(F, nf):
                for k in f: N[k] += n
            N = nrm(N)
        C = np.broadcast_to(np.asarray(C, float), (len(V), 3)); W = np.broadcast_to(np.asarray(W, float), (len(V),))
        q = s.p.setdefault(mat, [[], [], [], [], [], 0]); o = q[5]
        q[0].append(V @ s.R.T + s.T); q[1].append(N @ s.R.T); q[2].append(np.asarray(UV, float)); q[3].append(np.column_stack([C, W]))
        q[4] += [tuple(k + o for k in f) for f in F]; q[5] += len(V)

    # ----- primitives -----
    def box(s, mat, c, size, R=None, bev=.025, uv=1., col=(1, 1, 1), jitter=.06):
        """Chamfered box whose corner normals roll over the bevel, so edges catch light."""
        h = np.asarray(size, float) / 2; b = min(bev, h.min() * .45); R = np.eye(3) if R is None else R
        V, N, UV = [], [], []; idx = {}; g = int(np.argmax(h)); off = s.rng.random(2) * 4
        for sx in (-1, 1):
            for sy in (-1, 1):
                for sz in (-1, 1):
                    S = (sx, sy, sz)
                    for ax in range(3):
                        p = A(*[S[k] * (h[k] - (0 if k == ax else b)) for k in range(3)]); n = np.zeros(3); n[ax] = S[ax]
                        o = [k for k in range(3) if k != ax]; vv = g if g in o else o[1]; uu = [k for k in o if k != vv][0]
                        idx[S, ax] = len(V); V.append(p); N.append(n); UV.append((p[uu] * uv + off[0], p[vv] * uv + off[1]))
        F = []; pm = (-1, 1)
        def key(ax, sg, a, b2, i, j): S = [0] * 3; S[ax] = sg; S[a] = i; S[b2] = j; return tuple(S)
        for ax in range(3):
            a, b2 = [k for k in range(3) if k != ax]
            for sg in pm: F.append([idx[key(ax, sg, a, b2, i, j), ax] for i, j in ((-1, -1), (1, -1), (1, 1), (-1, 1))])
            for i in pm:
                for j in pm:   # edge running along ax
                    k0, k1 = key(ax, -1, a, b2, i, j), key(ax, 1, a, b2, i, j); F.append([idx[k0, a], idx[k1, a], idx[k1, b2], idx[k0, b2]])
        for sx in pm:
            for sy in pm:
                for sz in pm: F.append([idx[(sx, sy, sz), k] for k in range(3)])
        t = 1 - jitter * s.rng.random()
        s.add(mat, np.array(V) @ R.T + A(*c), F, UV, np.array(N) @ R.T, np.asarray(col) * t)
    def beam(s, mat, p0, p1, w, h, **k):
        p0, p1 = A(*p0), A(*p1); s.box(mat, (p0 + p1) / 2, (w, h, np.linalg.norm(p1 - p0)), frame(p1 - p0), **k)
    def lathe(s, mat, prof, segs, c=(0, 0, 0), flat=False, uv=1., col=(1, 1, 1), sharp=(), R=None, wrap=None, vfit=None):
        """prof [(radius, y)], bottom to top. sharp: profile indices that crease; flat: faceted sides."""
        R = np.eye(3) if R is None else R; ang = np.arange(segs + 1) / segs * 2 * pi; L = 0
        cols = np.asarray(col, float); runs = []; cur = [0]
        for i in range(1, len(prof)):
            cur.append(i)
            if i in sharp or i == len(prof) - 1 or flat: runs.append(cur); cur = [i]
        ls = np.concatenate([[0], np.cumsum([math.dist(prof[i], prof[i + 1]) for i in range(len(prof) - 1)])]); rm = max(p[0] for p in prof)
        for run in runs:
            V, UV, F, C = [], [], [], []
            for a in (range(segs) if flat else [None]):
                for th in ((ang[a], ang[a + 1]) if flat else ang):
                    for i in run:
                        r, y = prof[i]; V.append((r * sin(th), y, r * cos(th)))
                        UV.append((th / (2 * pi) * (wrap or rm * 2 * pi * uv), ls[i] / ls[-1] if vfit else ls[i] * uv)); C.append(cols[i] if cols.ndim > 1 else cols)
            k = len(run); nc = len(V) // k
            for j in range(0, nc - 1, 2 if flat else 1):
                for i in range(k - 1): F.append((j * k + i, j * k + k + i, j * k + k + i + 1, j * k + i + 1))
            V = np.array(V); F2 = [f for f in F if min(np.linalg.norm(V[f[0]] - V[f[1]]) + np.linalg.norm(V[f[2]] - V[f[3]]), 1) > 1e-6]
            y0, y1 = prof[run[0]], prof[run[-1]]; d = A(y1[1] - y0[1], y0[0] - y1[0])
            def out(p, d=d):
                rr = A(p[0], 0, p[2]); rr = rr / (np.linalg.norm(rr) + 1e-9); return rr * d[0] + UP * d[1]
            # weld seam normals by building then averaging first/last column
            Vn = V; N = None
            if not flat:
                N = np.zeros_like(V)
                for f in F2:
                    n = np.cross(V[f[1]] - V[f[0]], V[f[2]] - V[f[0]]) + np.cross(V[f[2]] - V[f[0]], V[f[3]] - V[f[0]])
                    if np.dot(n, out(V[list(f)].mean(0))) < 0: n = -n
                    for q in f: N[q] += n
                N[:k] = N[-k:] = N[:k] + N[-k:]; N = nrm(N) @ R.T
            s.add(mat, Vn @ R.T + A(*c), F2, UV, N, C, out=(lambda p, R=R: R @ out(R.T @ (p - A(*c)))))
    def tube(s, mat, pts, rad, segs=8, uv=1., col=(1, 1, 1), cap=True, uwrap=1, lump=0):
        pts = np.asarray(pts, float); n = len(pts); T = nrm(np.gradient(pts, axis=0)); r = np.cross(T[0], A(.3, .1, 1)); r = nrm(r); V, UV, N, C = [], [], [], []; L = 0
        cols = np.asarray(col, float); ph = s.rng.random() * 6
        for i in range(n):
            r = nrm(r - T[i] * np.dot(r, T[i])); b = np.cross(T[i], r); L += np.linalg.norm(pts[i] - pts[i - 1]) if i else 0
            for j in range(segs + 1):
                a = j / segs * 2 * pi; d = r * cos(a) + b * sin(a); V.append(pts[i] + d * rad[i] * (1 + lump * sin(3 * a + ph + i * .5))); N.append(d); UV.append((j / segs * uwrap, L * uv)); C.append(cols[i] if cols.ndim > 1 else cols)
        k = segs + 1; F = [(i * k + j, i * k + j + 1, i * k + k + j + 1, i * k + k + j) for i in range(n - 1) for j in range(segs)]
        s.add(mat, V, F, UV, np.array(N), C)
        if cap:
            for i, sg in ((0, -1), (n - 1, 1)):
                P = V[i * k:i * k + segs]; s.add(mat, P + [pts[i]], [(j, (j + 1) % segs, segs) for j in range(segs)], [(p[0] * uv, p[2] * uv) for p in P] + [(0, 0)], np.tile(T[i] * sg, (segs + 1, 1)), cols[i] if cols.ndim > 1 else cols)
    def extrude(s, mat, path, sect, uv=1., col=(1, 1, 1), scale=None):
        """Faceted section [(side, up)] (closed) pushed along a path with Y kept up."""
        path = np.asarray(path, float); n = len(path); T = nrm(np.gradient(path, axis=0)); m = len(sect); L = np.concatenate([[0], np.cumsum(np.linalg.norm(np.diff(path, axis=0), axis=1))])
        rings = []
        for i in range(n):
            f = frame(T[i]); k = 1 if scale is None else scale[i]; rings.append([path[i] + f[:, 0] * a * k + f[:, 1] * b * k for a, b in sect])
        per = 0; off = s.rng.random()
        for j in range(m):
            q = (j + 1) % m; w = math.dist(sect[j], sect[q]); V, UV = [], []
            for i in range(n): V += [rings[i][j], rings[i][q]]; UV += [(per * uv + off, L[i] * uv), ((per + w) * uv + off, L[i] * uv)]
            mid = (A(*sect[j]) + A(*sect[q])) / 2 - np.mean(sect, 0)
            F = [(2 * i, 2 * i + 1, 2 * i + 3, 2 * i + 2) for i in range(n - 1)]; fm = frame(T[n // 2]); s.add(mat, V, F, UV, None, col, out=fm[:, 0] * mid[0] + fm[:, 1] * mid[1]); per += w
        for i, sg in ((0, -1), (n - 1, 1)): s.add(mat, rings[i], [tuple(range(m))] if m <= 4 else [(0, a, a + 1) for a in range(1, m - 1)], [(a * uv, b * uv) for a, b in sect], None, col, out=T[i] * sg)
    def quad(s, mat, P, UV=((0, 0), (1, 0), (1, 1), (0, 1)), out=(0, 1, 0), **k): s.add(mat, P, [(0, 1, 2, 3)], UV, None, out=out, **k)
    def rock(s, mat, c, size, uv=.6, col=(1, 1, 1), n=5):
        """Boulder: a sphere chopped by random planes, faceted so the cel bands read as chisel cuts."""
        g = np.linspace(-1, 1, n); P = []; F = []
        for ax in range(3):
            for sg in (-1, 1):
                o = len(P)
                for a in g:
                    for b in g: q = np.zeros(3); q[ax] = sg; q[(ax + 1) % 3] = a; q[(ax + 2) % 3] = b; P.append(q)
                F += [(o + i * n + j, o + i * n + j + 1, o + (i + 1) * n + j + 1, o + (i + 1) * n + j) for i in range(n - 1) for j in range(n - 1)]
        P = nrm(np.array(P))
        for _ in range(9):
            d = nrm(s.rng.normal(size=3)); k = .62 + .25 * s.rng.random(); e = P @ d - k; P = P - np.outer(np.maximum(e, 0), d)
        P = P * np.asarray(size) @ rotY(s.rng.random() * 360).T; V, UV, FF = [], [], []
        for f in F:
            q = P[list(f)]; m = np.abs(np.cross(q[2] - q[0], q[3] - q[1])); ax = int(np.argmax(m)); o = [k for k in range(3) if k != ax]; FF.append(tuple(range(len(V), len(V) + 4)))
            for p in q: V.append(p); UV.append((p[o[0]] * uv, p[o[1]] * uv))
        V = np.array(V); sh = .72 + .28 * np.clip((V[:, 1] / size[1] + 1) / 1.2, 0, 1); s.add(mat, V + A(*c), FF, UV, None, np.outer(sh, col), out=lambda p: p - A(*c))
    def card(s, mat, c, n, size, cell, col, normal, wind, spin):
        f = frame(n, UP if abs(nrm(n)[1]) < .95 else A(0, 0, 1)); r = f[:, 0] * cos(spin) + f[:, 1] * sin(spin); u = np.cross(f[:, 2], r); h = size / 2; m = .055
        u0, v0 = cell[0] * .5 + m, cell[1] * .5 + m; e = .5 - 2 * m
        P = [c - r * h - u * h, c + r * h - u * h, c + r * h + u * h, c - r * h + u * h]
        s.add(mat, P, [(0, 1, 2, 3)], [(u0, v0), (u0 + e, v0), (u0 + e, v0 + e), (u0, v0 + e)], np.tile(nrm(normal), (4, 1)), col, wind)
    def puff(s, mat, c, R, count, core, cells, dark, lit, wind=.7, size=(1., 1.4)):
        """Leaf clump. Normals point away from the clump, not the card, so cel bands wrap the whole volume."""
        c = A(*c)
        for i in range(count):
            d = nrm(s.rng.normal(size=3)); d[1] = d[1] * .8 + .12; p = c + d * R * (.55 + .45 * s.rng.random())
            k = np.clip(.5 + .42 * d[1] + .2 * (s.rng.random() - .5), 0, 1); col = A(*dark) * (1 - k) + A(*lit) * k
            s.card(mat, p, nrm(d + s.rng.normal(size=3) * .45), size[0] + (size[1] - size[0]) * s.rng.random(), cells[s.rng.integers(len(cells))], col, nrm(d * .7 + nrm(p - core) * .45 + UP * .2), wind, s.rng.random() * 6.28)

    def export(s):
        scene = bpy.context.scene
        for o in list(bpy.data.objects): bpy.data.objects.remove(o)
        V, N, U, C, F, M, mats = [], [], [], [], [], [], []; o = 0
        for i, (m, q) in enumerate(s.p.items()):
            mats.append(m); V += q[0]; N += q[1]; U += q[2]; C += q[3]; F += [tuple(k + o for k in f) for f in q[4]]; M += [i] * len(q[4]); o += q[5]
        V, N, U, C = map(np.concatenate, (V, N, U, C)); conv = lambda a: np.column_stack([-a[:, 0], -a[:, 2], a[:, 1]])
        me = bpy.data.meshes.new(s.name)
        me.from_pydata(conv(V).tolist(), [], [f[::-1] for f in F])      # mirrored space -> reverse winding
        for m in mats: me.materials.append(bpy.data.materials.get(m) or bpy.data.materials.new(m))
        me.polygons.foreach_set("material_index", M); li = np.empty(len(me.loops), int); me.loops.foreach_get("vertex_index", li)
        me.uv_layers.new(name="UVMap").data.foreach_set("uv", U[li].astype(np.float32).ravel())
        me.color_attributes.new("Col", 'FLOAT_COLOR', 'CORNER').data.foreach_set("color", np.clip(C[li], 0, 1).astype(np.float32).ravel())
        me.polygons.foreach_set("use_smooth", [True] * len(F)); me.normals_split_custom_set_from_vertices(nrm(conv(N)).tolist())
        ob = bpy.data.objects.new(s.name, me); scene.collection.objects.link(ob)
        bpy.ops.export_scene.fbx(filepath=os.path.join(OUT, s.name + ".fbx"), use_selection=False, object_types={'MESH'}, mesh_smooth_type='OFF', colors_type='LINEAR', axis_forward='-Z', axis_up='Y', apply_scale_options='FBX_SCALE_ALL', bake_space_transform=True, bake_anim=False, add_leaf_bones=False, path_mode='STRIP')
        print(f"built {s.name}: {len(V)} verts, {sum(len(f) - 2 for f in F)} tris, {len(mats)} materials")

RED, DARK, NAT = "Env_WoodRed", "Env_WoodDark", "Env_WoodNatural"
STONE, TRIM, GOLD = "Env_Granite", "Env_Trim", "Env_Bronze"

# ---------- roofs ----------
PITCH = .30
TS = (0, .20, .30, .5, .70, .80)
def bump(fx): t = (fx - .5) / .3; return .075 * math.sqrt(max(0, 1 - t * t))
def hip_roof(m, mat, W, D, w2, d2, y, rise, up=.55, rows=9, sag=1.7):
    """Hipped roof with real round cover tiles, concave slope and lifted corners."""
    def surf(side, x, v):
        hw, hd = W / 2 + (w2 / 2 - W / 2) * v, D / 2 + (d2 / 2 - D / 2) * v
        lat, dep = (hw, hd) if side % 2 == 0 else (hd, hw)
        q = min(1, abs(x) / max(lat, 1e-4)); Y = y + rise * (v * .45 + .55 * v ** sag) + up * q ** 4 * (1 - v) ** 2
        p = A(x, Y, -dep); return rotY(side * 90) @ p
    for side in range(4):
        E, T = (W / 2, w2 / 2) if side % 2 == 0 else (D / 2, d2 / 2); n = int(round(2 * E / PITCH)); pit = 2 * E / n; xs = []
        for i in range(n): xs += [(-E + (i + f) * pit, bump(f)) for f in TS]
        xs.append((E, 0)); V, UV, C = [], [], []; slope = math.hypot(rise, (D - d2 if side % 2 == 0 else W - w2) / 2)
        for x, b in xs:
            vm = 1. if abs(x) <= T else max(0, (E - abs(x)) / (E - T))
            for r in range(rows + 1):
                v = vm * r / rows; V.append(surf(side, x, v) + UP * b); UV.append(((x + E) / pit / 4, v * slope / 1.25 + .02)); sh = .80 + .20 * min(1, v * 3 + .3); C.append((sh, sh, sh))
        k = rows + 1; F = [(i * k + j, i * k + k + j, i * k + k + j + 1, i * k + j + 1) for i in range(len(xs) - 1) for j in range(rows)]
        outv = rotY(side * 90) @ A(0, 1, -.6); V = np.array(V); F = [f for f in F if np.linalg.norm(np.cross(V[f[2]] - V[f[0]], V[f[3]] - V[f[1]])) > 1e-7]
        m.add(mat, V, F, UV, None, C, out=outv)
        o3 = rotY(side * 90) @ A(0, 0, -1)
        for i in range(n):          # round end caps + eave fascia
            x = -E + (i + .5) * pit; c = surf(side, x, 0) + o3 * .015 + UP * .012; r = rotY(side * 90) @ A(1, 0, 0); ring = [c + (r * cos(a) + UP * sin(a)) * .085 for a in np.arange(8) * pi / 4]
            m.add(TRIM, ring + [c + o3 * .02], [(j, (j + 1) % 8, 8) for j in range(8)], [(.5 + .1 * cos(a), .5 + .1 * sin(a)) for a in np.arange(8) * pi / 4] + [(.5, .5)], None, (.95, .85, .75), out=o3)
        top = [surf(side, -E + 2 * E * i / 24, 0) for i in range(25)]
        m.add(DARK, [p + UP * .02 for p in top] + [p - UP * .16 for p in top], [(i, i + 1, i + 26, i + 25) for i in range(24)], [(i * .3, 0) for i in range(25)] + [(i * .3, .2) for i in range(25)], None, out=o3)
    for sx in (-1, 1):              # hip ridges with curled ends
        for sz in (-1, 1):
            P = [A(sx * (W / 2 + (w2 / 2 - W / 2) * v), y + rise * (v * .45 + .55 * v ** sag) + up * (1 - v) ** 2 + .09, sz * (D / 2 + (d2 / 2 - D / 2) * v)) for v in np.linspace(0, 1, 11)]
            d = nrm(P[0] - P[1]); P = [P[0] + d * .32 + UP * .26, P[0] + d * .18 + UP * .07] + P; m.extrude(TRIM, P, [(-.11, -.1), (.11, -.1), (.09, .1), (0, .15), (-.09, .1)], scale=[.55, .85] + [1] * 11)
def soffit(m, W, D, bw, bd, y, up=.55, gap=.42):
    """Boards and exposed rafters between wall head and eave."""
    for side in range(4):
        E, B, dE, dB = (W / 2, bw / 2, D / 2, bd / 2) if side % 2 == 0 else (D / 2, bd / 2, W / 2, bw / 2); R = rotY(side * 90)
        a = [R @ A(-E + 2 * E * t, y - .14 + up * abs(2 * t - 1) ** 4, -dE) for t in np.linspace(0, 1, 17)]; b = [R @ A(-B + 2 * B * t, y + .16, -dB) for t in np.linspace(0, 1, 17)]
        m.add(DARK, a + b, [(i, i + 1, i + 18, i + 17) for i in range(16)], [(i * .4, 0) for i in range(17)] + [(i * .4, 1) for i in range(17)], None, [(.62, .55, .62)] * 17 + [(.35, .3, .4)] * 17, out=(0, -1, 0))
        n = int(2 * E / gap)
        for i in range(1, n):
            t = i / n; p = R @ A(-E + 2 * E * t, y - .19 + up * abs(2 * t - 1) ** 4, -dE + .06); q = R @ A(-B + 2 * B * t, y + .08, -dB); m.beam(RED, p, q, .09, .11, bev=.012, col=(.85, .8, .85))

# ---------- buildings ----------
def pagoda(name, roof, tiers, y0, step, seed, spire=False):
    m = Module(name, seed); W0, D0 = tiers[0]; pw, pd = W0 + 2.6, D0 + 2.4
    m.box(STONE, (0, y0 - .12, 0), (pw + .2, .24, pd + .2), bev=.05); n = int(pw / 1.1)
    m.box("Env_Masonry", (0, (y0 - .9) / 2 - .1, 0), (pw, y0 + .9, pd), bev=.04, uv=.45)
    y = y0
    for t, (w, d) in enumerate(tiers):
        last = t == len(tiers) - 1; H = step - 1.15
        if t: m.box(DARK, (0, y - .02, 0), (w + 1.1, .14, d + 1.1))
        m.box("Env_Plaster", (0, y + (H + .62) / 2, 0), (w, H + .62, d), bev=.01, uv=.5, col=(.94, .88, .9))
        for side in range(4):
            R = rotY(side * 90); L, dep = (w, d) if side % 2 == 0 else (d, w); bays = max(3, int(round(L / 1.55))); bays += 1 - bays % 2; bw = L / bays; f = lambda x, yy, z=0: R @ A(x, yy, -dep / 2 - z)
            o = R @ A(0, 0, -1)
            for i in range(bays + 1):
                x = -L / 2 + i * bw
                m.lathe(RED, [(.17, y), (.155, y + H * .5), (.14, y + H)], 10, f(x, 0, .02)); m.lathe(STONE, [(.25, y - .02), (.25, y + .1), (.19, y + .17)], 10, f(x, 0, .02), sharp=(1,))
                for q, (bwid, yy) in enumerate(((.42, .10), (.66, .27))):      # bracket cluster
                    m.box(RED, f(x, y + H + yy, .10 + q * .12), (bwid, .13, .30 + q * .2), R, col=(1, .95, .95)); m.box(TRIM, f(x, y + H + yy, .26 + q * .23), (.14, .10, .03), R, bev=.008)
            for yy, hh in ((H - .13, .24), (H * .70, .12), (.12, .2)): m.box(RED if yy > .2 else DARK, f(0, y + yy, .05), (L + .16, hh, .16), R)
            for i in range(bays):
                x = -L / 2 + (i + .5) * bw; hb = H * .70 - .06; inner = i % 2 == 0 or bays == 3 and i == 1
                if inner:
                    P = [f(x + sx * (bw / 2 - .2), y + yy, .055) for sx, yy in ((-1, .22), (1, .22), (1, hb), (-1, hb))]; m.quad("Env_Shoji", P, out=o)
                    for sx in (-1, 1): m.box(DARK, f(x + sx * (bw / 2 - .2), y + (hb + .22) / 2, .08), (.07, hb - .2, .09), R, bev=.01)
                else:
                    m.beam(DARK, f(x - bw / 2 + .16, y + .3, .03), f(x + bw / 2 - .16, y + hb - .05, .03), .05, .09, bev=.01); m.beam(DARK, f(x + bw / 2 - .16, y + .3, .03), f(x - bw / 2 + .16, y + hb - .05, .03), .05, .09, bev=.01)
            rl = L + (1.0 if t else 1.5); rz = .47 if t else .72      # railing
            for yy in (.32, .62): m.box(RED, f(0, y + yy, rz), (rl, .07, .07), R, bev=.015)
            k = int(rl / .75)
            for i in range(k + 1): m.box(RED, f(-rl / 2 + rl * i / k, y + .36, rz), (.09, .74, .09), R, bev=.015); m.box(GOLD, f(-rl / 2 + rl * i / k, y + .76, rz), (.12, .06, .12), R, bev=.02)
        ov = 1.75 if not last else 1.6; ey = y + H + .42; W, D = w + 2 * ov, d + 2 * ov; soffit(m, W, D, w, d, ey)
        if not last: w2, d2 = tiers[t + 1][0] + .9, tiers[t + 1][1] + .9; hip_roof(m, roof, W, D, w2, d2, ey, step - H - .42)
        else:
            sq = spire; w2, d2 = (.5, .5) if sq else (max(W - D, 1.6) + .6, .16); rise = 2.0; hip_roof(m, roof, W, D, w2, d2, ey, rise, rows=11)
            top = ey + rise
            if sq:
                m.box(STONE, (0, top + .1, 0), (.8, .3, .8)); pr = [(.32, top + .25), (.30, top + .4), (.08, top + .5)]
                for i in range(6): yy = top + .7 + i * .32; r = .30 - i * .03; pr += [(.05, yy), (r, yy + .04), (r, yy + .1), (.05, yy + .14)]
                m.lathe(GOLD, pr + [(.05, top + 2.8), (.14, top + 2.95), (.12, top + 3.1), (.01, top + 3.35)], 12, flat=False, sharp=range(1, 27))
            else:
                hw = w2 / 2 + .15; P = [A(x, top + .1 + .16 * abs(x / hw) ** 3, 0) for x in np.linspace(-hw, hw, 13)]; m.extrude(TRIM, P, [(-.17, -.16), (.17, -.16), (.15, .16), (0, .23), (-.15, .16)])
                for sx in (-1, 1):   # shibi fish-tail ornaments
                    P = [A(sx * (hw + a), top + b, 0) for a, b in ((-.25, .15), (-.02, .35), (.10, .62), (.06, .88), (-.12, 1.02))]; m.extrude(GOLD, P, [(-.12, -.16), (.12, -.16), (.12, .16), (-.12, .16)], scale=[1.1, 1.1, .9, .6, .2])
        for sx in (-1, 1):
            for sz in (-1, 1): lantern(m, (sx * (W / 2 - .35), ey + .12, sz * (D / 2 - .35)), .62)
        y += step
    m.export()

def lantern(m, c, k=1.):
    """Paper lantern hanging from c."""
    x, y, z = c; m.lathe(DARK, [(.012, y - .30 * k), (.012, y)], 5, (x, 0, z))
    y -= .30 * k; H = .62 * k; R = .25 * k; pr = []; cols = []
    for i in range(23): t = i / 22; r = R * (.62 + .38 * math.sqrt(max(0, 1 - (2 * t - 1) ** 2)) ) * (1 if i % 2 else .95); pr.append((r, y - .06 * k - H + H * t)); cols.append((1, 1, 1))
    m.lathe("Env_Lantern", pr, 14, (x, 0, z), wrap=1, vfit=True, col=cols)
    m.lathe(DARK, [(.0, y - .06 * k), (R * .7, y - .06 * k), (R * .7, y + .02 * k), (R * .3, y + .06 * k), (0, y + .06 * k)], 12, (x, 0, z), sharp=(1, 2, 3)); b = y - .06 * k - H
    m.lathe(DARK, [(0, b - .05 * k), (R * .66, b - .05 * k), (R * .66, b + .02 * k), (0, b + .02 * k)], 12, (x, 0, z), sharp=(1, 2)); m.lathe(GOLD, [(.03 * k, b - .32 * k), (.045 * k, b - .16 * k), (.012 * k, b - .05 * k)], 6, (x, 0, z))

# ---------- courtyard ----------
def polar(r, deg, y=0): a = radians(deg); return A(r * sin(a), y, r * cos(a))
def disc(m, mat, rs, segs, y, uv, shade):
    V, UV, C = [], [], []
    for r in rs:
        for j in range(segs): p = polar(r, j * 360 / segs, y); V.append(p); UV.append(uv(p)); C.append([shade(r)] * 3)
    F = [(i * segs + j, i * segs + (j + 1) % segs, (i + 1) * segs + (j + 1) % segs, (i + 1) * segs + j) for i in range(len(rs) - 1) for j in range(segs)]; m.add(mat, V, F, UV, np.tile(UP, (len(V), 1)), C)
def floor():
    m = Module("Courtyard_Floor", 3)
    disc(m, "Env_Flagstone", [.01, 5, 6, 6.6, 9, 12, 14, 15, 15.7, 17], 96, 0, lambda p: (p[0] / 6, p[2] / 6), lambda r: 1 - .38 * max(0, (r - 13.6) / 2) if r > 13.6 else (.86 if 5.5 < r < 6.3 else 1))
    for q in range(4):
        m.at(yaw=q * 90); z0, z1 = 5.8, 15.6 if q else 15.0; zs = np.linspace(z0, z1, 9)
        V = [(sx * 1.62, .035, z) for z in zs for sx in (-1, 1)]; sh = [1 - .3 * max(0, z - 14) / 1.6 for z in zs for _ in (0, 1)]
        m.add("Env_Slab", V, [(2 * i, 2 * i + 1, 2 * i + 3, 2 * i + 2) for i in range(8)], [(v[0] / 3.24 + .5, v[2] / 3.24) for v in V], np.tile(UP, (18, 1)), [(s, s, s) for s in sh])
        z = z0 + .15
        while z < z1 - .2:
            L = min(1.0 + m.rng.random() * .5, z1 - z)
            for sx in (-1, 1): m.box(STONE, (sx * 1.76, .02, z + L / 2), (.27, .15, L - .025), bev=.03, uv=.8, jitter=.14)
            z += L
    m.at(); R = 6.05; uv = lambda p: (p[0] / 12 + .5, p[2] / 12 + .5); disc(m, "Env_Medallion", [.01, 3, R - .08], 96, .06, uv, lambda r: 1)
    V = [polar(r, j * 360 / 96, y) for r, y in ((R - .08, .06), (R, 0)) for j in range(96)]; m.add("Env_Medallion", V, [(j, (j + 1) % 96, 96 + (j + 1) % 96, 96 + j) for j in range(96)], [uv(p * .985) for p in V], None, (.8, .8, .8), out=lambda p: p * A(1, 0, 1) + UP)
    m.export()

def wall():
    m = Module("Courtyard_Wall", 5); a0, a1 = 11.6, 348.4; n = 192; an = np.linspace(a0, a1, n + 1)
    def arc(mat, prof, uvs=1., cols=None, inward=True):
        L = 0
        for i in range(len(prof) - 1):
            (r0, y0), (r1, y1) = prof[i], prof[i + 1]; w = math.dist(prof[i], prof[i + 1]); V, UV, C = [], [], []
            for a in an:
                for k, (r, y) in enumerate((prof[i], prof[i + 1])): V.append(polar(r, a, y)); UV.append((radians(a) * 15.6 * uvs, (L + w * k) * uvs)); C.append((cols[i + k],) * 3 if cols else (1, 1, 1))
            d = A(-(y1 - y0), r1 - r0) if inward else A(y1 - y0, r0 - r1)
            m.add(mat, V, [(2 * j, 2 * j + 1, 2 * j + 3, 2 * j + 2) for j in range(n)], UV, None, C, out=lambda p, d=d: nrm(p * A(1, 0, 1)) * d[0] + UP * d[1]); L += w
    arc("Env_Masonry", [(15.36, -.05), (15.46, .5), (15.52, .98)], .42, [.55, .95, 1]); arc(STONE, [(15.44, .98), (15.40, 1.02), (15.40, 1.12), (15.44, 1.16), (15.75, 1.16)], .7, [.7, .9, 1, 1, .8])
    arc("Env_Plaster", [(15.70, 1.14), (15.70, 1.5), (15.70, 2.6), (15.70, 3.1)], .5, [.78, 1, .96, .55]); arc(DARK, [(15.70, 2.36), (15.62, 2.36), (15.62, 2.46), (15.70, 2.46)], 1.)
    arc(RED, [(15.75, 2.96), (15.54, 2.96), (15.50, 3.0), (15.50, 3.2), (15.54, 3.24), (15.7, 3.24)], 1.); arc(DARK, [(15.7, 3.46), (15.0, 3.30)], 1., [.45, .7])
    arc("Env_Masonry", [(16.6, -.6), (16.5, 1.1)], .42, inward=False); arc("Env_Plaster", [(16.4, 1.1), (16.4, 3.4)], .5, inward=False)
    prof = lambda t: (.98 * (1 - t), 3.32 + .66 * (t * .55 + .45 * t ** 1.8))         # coping slope
    tiles = 316
    for sg in (-1, 1):
        xs = [(a0 + (a1 - a0) * (i + f) / tiles, bump(f) * .95, i + f) for i in range(tiles) for f in TS] + [(a1, 0, tiles)]; V, UV, C = [], [], []
        for a, b, k in xs:
            for r in range(6): t = r / 5; o, y = prof(t); V.append(polar(16 + sg * o, a, y + b)); UV.append((k / 4, t * 1.18 / 1.2 + .02)); C.append((.82 + .18 * t,) * 3)
        m.add("Env_RoofTeal", V, [(i * 6 + j, i * 6 + 6 + j, i * 6 + 7 + j, i * 6 + j + 1) for i in range(len(xs) - 1) for j in range(5)], UV, None, C, out=lambda p, sg=sg: UP + nrm(p * A(1, 0, 1)) * sg * .5)
    arc(DARK, [(15.03, 3.20), (15.0, 3.36)], 1.)
    for i in range(tiles):
        a = a0 + (a1 - a0) * (i + .5) / tiles; c = polar(15.005, a, 3.345); t = nrm(np.cross(UP, c)); o = -nrm(c * A(1, 0, 1)); ring = [c + (t * cos(q) + UP * sin(q)) * .085 for q in np.arange(8) * pi / 4]
        m.add(TRIM, ring + [c + o * .02], [(j, (j + 1) % 8, 8) for j in range(8)], [(.5, .5)] * 9, None, (.9, .82, .72), out=o)
        if i % 2 == 0: m.beam(RED, polar(15.08, a, 3.24), polar(15.66, a, 3.38), .08, .10, bev=.01, col=(.85, .8, .85))
    ridge = [polar(16, a, 4.06) for a in an]; m.extrude(TRIM, ridge, [(-.15, -.13), (.15, -.13), (.15, .06), (.08, .16), (-.08, .16), (-.15, .06)])
    N = 32
    for i in range(N + 1):
        a = a0 + 1.0 + (a1 - a0 - 2) * i / N; R = rotY(a); end = i in (0, N); w = .46 if end else .30
        m.box(RED, polar(15.60, a, 2.1), (w, 1.95 if not end else 2.4, .30), R, bev=.035); m.box(STONE, polar(15.54, a, .62), (w + .2, 1.34, .44), R, bev=.05, uv=.7); m.box(GOLD, polar(15.60, a, 1.38), (w + .03, .10, .33), R, bev=.012)
        m.box(DARK, polar(15.52, a, 2.98), (w + .34, .14, .40), R, bev=.02)
        if i == N: break
        b = a + (a1 - a0 - 2) / N / 2; Rb = rotY(b)
        if i % 4 == 2:       # lit lattice window
            o = -polar(1, b); r = Rb @ A(1, 0, 0); c = polar(15.66, b, 1.86); m.quad("Env_Shoji", [c + r * sx * .95 + UP * sy * .44 for sx, sy in ((-1, -1), (1, -1), (1, 1), (-1, 1))], ((0, .2), (2, .2), (2, 1), (0, 1)), out=o)
            for sy in (-.47, .47): m.box(DARK, c + UP * sy + o * .02, (2.08, .1, .14), Rb, bev=.015)
            for sx in (-1, 0, 1): m.box(DARK, c + r * sx * .99 + o * .02, (.09, .98, .13), Rb, bev=.015)
    for sg in (-1, 1): m.box("Env_Masonry", polar(16.0, sg * 11.8, .5), (.3, 1.15, 1.1), rotY(sg * 11.8), uv=.42); m.box("Env_Plaster", polar(16.02, sg * 11.9, 2.2), (.2, 2.3, .8), rotY(sg * 11.9), uv=.5)
    for i in (1, 3, 5, 7, 9, 11, 13, 15):  # same spots as before, so the scene's lights stay put
        a = i * 22.5; s2 = -1 if a < 180 else 1; c = polar(15.05, a + s2 * 0, 3.30); lantern(m, c, 1.05)
    m.export()

def torii():
    m = Module("Torii_Gate", 6)
    m.box(STONE, (0, .13, 15.15), (6.6, .32, 1.1), bev=.05); m.box(STONE, (0, .28, 16.6), (6.0, .58, 2.2), bev=.05)
    for sx in (-1, 1):
        for z, r in ((15.8, .33),):
            m.tube("Env_Vermilion", [A(sx * (2.62 - .03 * y), y, z) for y in np.linspace(.5, 4.95, 8)], [r - .012 * i for i in range(8)], 16, uwrap=2, uv=.6); m.lathe("Env_Black", [(.40, .3), (.40, 1.0), (.36, 1.06)], 16, (sx * 2.61, 0, z), sharp=(1,)); m.lathe(STONE, [(.62, .28), (.62, .52), (.5, .62)], 12, (sx * 2.62, 0, z), sharp=(1,), flat=True)
            m.lathe(GOLD, [(.35, 1.06), (.37, 1.08), (.37, 1.15), (.34, 1.17)], 16, (sx * 2.61, 0, z))
    m.box("Env_Vermilion", (0, 4.05, 15.8), (6.7, .42, .34), bev=.04)
    for sx in (-1, 1): m.box(GOLD, (sx * 3.36, 4.05, 15.8), (.05, .46, .38), bev=.015); m.box(DARK, (sx * 2.1, 4.33, 15.8), (.12, .16, .5)); m.box(DARK, (sx * 2.95, 4.33, 15.8), (.12, .16, .5))
    xs = np.linspace(-1, 1, 21); cur = lambda x: .55 * abs(x) ** 3
    m.extrude("Env_Vermilion", [A(x * 3.9, 4.98 + cur(x), 15.8) for x in xs], [(-.24, -.16), (.24, -.16), (.24, .16), (-.24, .16)]); m.extrude("Env_Black", [A(x * 4.25, 5.28 + cur(x) * 1.08, 15.8) for x in xs], [(-.36, -.13), (.36, -.13), (.42, .13), (0, .24), (-.42, .13)])
    for sx in (-1, 1): m.box(GOLD, (sx * 4.24, 5.85, 15.8), (.07, .34, .84), rotY(0), bev=.02)
    m.box(DARK, (0, 4.55, 15.58), (1.15, .92, .12), bev=.03); m.box(GOLD, (0, 4.55, 15.53), (1.0, .78, .08), bev=.02); m.box("Env_Black", (0, 4.55, 15.49), (.86, .64, .06), bev=.01)
    c = A(0, 4.56, 15.455); m.add("Env_Leaf", [c + A(x * .27, y * .27, 0) for x, y in ((-1, -1), (1, -1), (1, 1), (-1, 1))], [(0, 1, 2, 3)], [(0, 0), (1, 0), (1, 1), (0, 1)], None, (1, .95, .8), out=(0, 0, -1))
    ts = np.linspace(-1, 1, 41); P = [A(t * 2.45, 3.74 - .42 * (1 - t * t), 15.55) for t in ts]; m.tube("Env_Rope", P, [.075 + .07 * (1 - t * t) + .012 * (i % 2) for i, t in enumerate(ts)], 9, uv=2)
    for t in (-.72, -.36, 0, .36, .72):       # shide paper streamers + tassels
        p = A(t * 2.45, 3.74 - .42 * (1 - t * t) - .1, 15.52)
        for k in range(4): o = p + A((k % 2) * .11 - .05, -.19 * k, 0); m.add("Env_Paper", [o + A(-.09, 0, 0), o + A(.09, .03, 0), o + A(.09, -.21, 0), o + A(-.09, -.24, 0)], [(0, 1, 2, 3)], [(0, 1), (1, 1), (1, 0), (0, 0)], None, W=.12 * k, out=(0, 0, -1))
    for sx in (-1, 1): lantern(m, (sx * 1.75, 3.86, 15.8), 1.25)
    m.export()

def stone_lantern():
    m = Module("Stone_Lantern", 7); L = lambda pr, seg=6, mat=STONE, **k: m.lathe(mat, pr, seg, flat=True, uv=.8, **k)
    L([(.60, 0), (.60, .18), (.52, .26)]); L([(.44, .24), (.44, .36), (.24, .48)]); m.lathe(STONE, [(.21, .46), (.17, .8), (.17, 1.02), (.21, 1.3)], 14, uv=.8); m.lathe(STONE, [(.22, .84), (.25, .87), (.25, .95), (.22, .98)], 14)
    L([(.22, 1.28), (.46, 1.42), (.46, 1.54), (.38, 1.56)]); L([(.27, 1.56), (.27, 1.98)], mat="Env_Glow")
    for i in range(6): a = i * 60; m.box(STONE, polar(.32, a, 1.77), (.10, .44, .10), rotY(a), bev=.015)
    L([(.36, 1.54), (.36, 1.62), (.30, 1.62)]); L([(.30, 1.92), (.38, 1.92), (.38, 2.0)]); V = []
    L([(.36, 1.98), (.72, 1.99), (.74, 2.08), (.46, 2.22), (.24, 2.42), (.14, 2.48)])
    for i in range(6): p = polar(.70, i * 60, 2.09); m.tube(STONE, [p - nrm(p * A(1, 0, 1)) * .12, p, p + nrm(p * A(1, 0, 1)) * .07 + UP * .10], [.07, .07, .04], 6)
    m.lathe(STONE, [(.10, 2.46), (.17, 2.54), (.18, 2.62), (.10, 2.74), (.0, 2.86)], 12); m.rock("Env_Moss", (.3, .2, .35), (.22, .08, .2)); m.export()

def tree(name, seed, planter=True, h=3.3, spread=2.5):
    m = Module(name, seed); rng = m.rng; tips = []
    def limb(p, d, L, r, depth):
        n = 7 if depth == 0 else 5; P = [p]; d = nrm(d)
        for i in range(n):
            d = nrm(d + rng.normal(size=3) * (.16 if depth == 0 else .24) + UP * (.16 if depth else .05)); P.append(P[-1] + d * L / n)
        rad = [r * (1 - .55 * (i / n)) for i in range(n + 1)]
        if depth == 0: rad[0] *= 1.75; rad[1] *= 1.18
        cs = [[.62 + .38 * min(1, (q[1]) / 1.2)] * 3 for q in P]; m.tube("Env_Bark", P, rad, 12 if depth == 0 else 7, uv=.45, col=cs, uwrap=2 if depth == 0 else 1, lump=.09 if depth == 0 else .04); end = P[-1]
        if depth == 2: tips.append(end); return
        k = 5 if depth == 0 else 2 + int(rng.random() > .4); a0 = rng.random() * 6.28
        for i in range(k):
            a = a0 + i * 2 * pi / k + (rng.random() - .5) * .6; o = A(cos(a), .62 if depth == 0 else .35, sin(a)); st = P[-1] if i % 2 == 0 else P[-2]
            limb(st, o + d * (.35 if depth == 0 else .7), (spread * .62 if depth == 0 else spread * .45) * (.8 + .4 * rng.random()), rad[-1] * .72, depth + 1)
    base = .42 if planter else 0; limb(A(0, base, 0), A(.18, 1, .08), h, .36, 0)
    for i in range(6): a = i * 60 + rng.random() * 30; d = polar(1, a); m.tube("Env_Bark", [UP * (base + .55) + d * .2, UP * (base + .18) + d * .52, UP * (base - .08) + d * .95], [.19, .13, .04], 7, uv=.5, col=(.72, .72, .72))
    core = np.mean(tips, 0) - UP * .6
    for t in tips:
        p = t + UP * .15; R = A(1.05, .62, 1.05) * (.9 + .35 * rng.random()); q = np.clip((p[1] - core[1]) / 1.8, 0, 1)
        hue = rng.random(); m.puff("Env_Maple", p, R, 36, core, ((0, 0), (0, 1), (1, 1)), A(.20, .022, .075) + A(.10, .01, .0) * q, A(.74, .05, .07) + A(.21, .10, .01) * q * (.4 + .9 * hue), .7, (.85, 1.2))
    m.puff("Env_Maple", core + UP * .9, A(1.6, .8, 1.6), 60, core, ((0, 0), (0, 1), (1, 1)), A(.20, .022, .075), A(.92, .12, .08), .6, (.85, 1.2))
    if planter:
        for i in range(14):
            a = i * 360 / 14; m.box(STONE, polar(1.42, a, .19), (.60, .42, .30), rotY(a), bev=.04, uv=.7, jitter=.16); m.box(STONE, polar(1.42, a + 1.5, .44), (.625, .10, .40), rotY(a + 1.5), bev=.03, uv=.7, jitter=.12)
        disc(m, "Env_Grass", [.01, .8, 1.35], 20, .40, lambda p: (p[0] / 2.2, p[2] / 2.2), lambda r: .75)
        for i in range(9): a = rng.random() * 360; tuft(m, polar(.75 + rng.random() * .45, a, .38), .34 + .2 * rng.random())
        for a in (40, 170, 290): m.rock("Env_Rock", polar(1.0, a + rng.random() * 40, .44), A(.22, .16, .2) * (.8 + .6 * rng.random()))
    m.export()
def tuft(m, p, s, mat="Env_GrassTuft"):
    for i in range(3):
        a = i * 60 + m.rng.random() * 40; r = polar(1, a); P = [p - r * s * .7, p + r * s * .7, p + r * s * .7 + UP * s * 1.3, p - r * s * .7 + UP * s * 1.3]
        m.add(mat, P, [(0, 1, 2, 3)], [(0, 0), (1, 0), (1, 1), (0, 1)], np.tile(nrm(UP + A(0, 0, -.3)), (4, 1)), [(.6, .6, .65)] * 2 + [(1, 1, 1)] * 2, [0, 0, .25, .25])

def shrubs():
    m = Module("Wall_Planting", 11); rng = m.rng
    for i in range(34):
        a = 17 + 326 * (i + rng.random() * .6) / 34
        if min(abs((a - q + 180) % 360 - 180) for q in (0, 90, 180, 270)) < 9: continue
        p = polar(14.85 + rng.random() * .25, a); k = rng.random()
        if k < .62:
            R = A(.62, .42, .5) * (.75 + .5 * rng.random()); c = p + UP * R[1] * .8; m.puff("Env_Shrub", c, R, 26, c, ((1, 0),), (.36, .42, .5), (1, 1, .8), .25, (.55, .8))
        if k > .45: m.rock("Env_Rock", p + polar(.5, rng.random() * 360, .12), A(.42, .32, .38) * (.6 + .7 * rng.random()))
        for _ in range(3): tuft(m, p + polar(.35 + .35 * rng.random(), rng.random() * 360, -.02), .28 + .22 * rng.random())
    m.export()

def leaves():
    m = Module("Fallen_Leaves", 13); rng = m.rng
    for i in range(420):
        if i % 4: q = rng.integers(4); c = A((9.1, -9.1, 9.1, -9.1)[q], 0, (10.1, 10.1, -10.1, -10.1)[q]); p = c + polar(1.7 + abs(rng.normal()) * 2.0, rng.random() * 360)
        else: p = polar(15 * math.sqrt(rng.random()), rng.random() * 360)
        r = np.hypot(p[0], p[2])
        if r > 15.2: continue
        p[1] = .075 if r < 6.05 else .05; s = .10 + .07 * rng.random(); R = rotY(rng.random() * 360); t = rng.normal(size=4) * .03 + .02; k = rng.random()
        P = [p + R @ A(x * s, max(0, t[j]), z * s) for j, (x, z) in enumerate(((-1, -1), (1, -1), (1, 1), (-1, 1)))]
        m.add("Env_FallenLeaf", P, [(0, 1, 2, 3)], [(0, 0), (1, 0), (1, 1), (0, 1)], np.tile(UP, (4, 1)), A(.62, .5, .55) * (1 - k) + A(1, .95, .7) * k)
    m.export()

def banner():
    m = Module("Nobori_Banner", 15); m.box(STONE, (0, .14, 0), (.6, .3, .6), bev=.05); m.lathe(NAT, [(.05, .2), (.045, 2), (.035, 4.0)], 9); m.lathe(GOLD, [(.03, 3.98), (.08, 4.06), (.06, 4.16), (0, 4.28)], 9); m.tube(NAT, [A(-.06, 3.82, 0), A(1.0, 3.82, 0)], [.028, .028], 7)
    V, UV, W, F = [], [], [], []
    for j in range(13):
        for i in range(6): u, v = i / 5, j / 12; V.append((.06 + u * .88, 3.78 - 2.64 * v, .05 * sin(u * 7 + v * 4) * (.3 + v))); UV.append((u, 1 - v)); W.append(u * .35 * (.3 + v))
    F = [(j * 6 + i, j * 6 + i + 1, j * 6 + i + 7, j * 6 + i + 6) for j in range(12) for i in range(5)]; m.add("Env_Banner", V, F, UV, None, W=W, out=(0, 0, -1))
    for i in range(5): m.tube("Env_Rope", [A(0, 3.6 - i * .55, .05), A(.05, 3.6 - i * .55, -.05), A(.09, 3.6 - i * .55, 0)], [.014] * 3, 5)
    m.export()

def props():
    m = Module("Training_Props", 17)
    def barrel(x, z, k=1.):
        m.lathe(NAT, [(.30 * k, 0), (.37 * k, .22 * k), (.39 * k, .45 * k), (.37 * k, .68 * k), (.30 * k, .9 * k)], 16, (x, 0, z), wrap=3); m.lathe(NAT, [(.28 * k, .9 * k), (.28 * k, .85 * k), (0, .85 * k)], 16, (x, 0, z), sharp=(1,), wrap=2, col=(.7, .7, .7))
        for y, r in ((.12, .35), (.30, .385), (.60, .385), (.78, .35)): m.lathe(DARK, [(r * k, (y - .03) * k), ((r + .015) * k, (y - .025) * k), ((r + .015) * k, (y + .025) * k), (r * k, (y + .03) * k)], 16, (x, 0, z), sharp=(1, 2))
    def crate(x, y, z, s, yaw):
        R = rotY(yaw); c = A(x, y + s / 2, z); m.box(NAT, c, (s * .92,) * 3, R, bev=.01, uv=1.2, col=(.8, .8, .8))
        for ax in range(3):
            for i in (-1, 1):
                for j in (-1, 1): o = np.zeros(3); a, b = [k for k in range(3) if k != ax]; o[a] = i; o[b] = j; sz = [s * .13] * 3; sz[ax] = s; m.box(NAT, c + R @ (o * s * .44), sz, R, bev=.015)
    barrel(0, 0); barrel(.85, .15, .92); barrel(.42, -.62, .8); crate(-1.0, 0, .1, .85, 12); crate(-.95, .85, .12, .62, -18); crate(-1.75, 0, -.35, .6, 30); m.export()
    m = Module("Weapon_Rack", 18)
    for sx in (-1, 1): m.box(DARK, (sx * 1.1, .07, 0), (.16, .14, .9), bev=.03); m.box(RED, (sx * 1.1, .85, 0), (.13, 1.6, .13), bev=.025); m.box(GOLD, (sx * 1.1, 1.68, 0), (.17, .08, .17), bev=.02)
    for y in (.45, 1.25): m.box(RED, (0, y, -.02), (2.3, .11, .12), bev=.02)
    for i, x in enumerate((-.8, -.4, 0, .4, .8)):
        lean = A(0, 0, .10); b = A(x, .06, -.24); t = A(x, 2.05 + .12 * (i % 2), .06)
        m.tube(NAT if i % 2 else DARK, [b, t], [.026, .022], 7); d = nrm(t - b)
        if i % 2 == 0:
            f = [t, t + d * .14 + A(.055, 0, 0), t + d * .46, t + d * .14 - A(.055, 0, 0)]
            for z in (-1, 1): e = t + d * .16 + A(0, 0, z * .018); m.add("Env_Steel", f + [e], [(0, 1, 4), (1, 2, 4), (2, 3, 4), (3, 0, 4)], [(0, 0), (1, 0), (1, 1), (0, 1), (.5, .5)], None, out=(0, 0, z))
            m.lathe("Env_Maple2", [(.02, 0), (.05, -.05), (.035, -.24)][::-1], 7, t)
        else: P = [t, t + d * .2 + A(.02, 0, 0), t + d * .42 + A(.09, 0, 0), t + d * .58 + A(.2, 0, 0)]; m.extrude("Env_Steel", P, [(-.045, 0), (0, .012), (.045, 0), (0, -.012)], scale=[1, 1.2, 1, .2])
    m.export()

# ---------- backdrop ----------
def vn(x, z, seed):
    r = np.random.default_rng(seed).random((64, 64)); xi, zi = int(math.floor(x)), int(math.floor(z)); fx, fz = x - xi, z - zi; fx, fz = fx * fx * (3 - 2 * fx), fz * fz * (3 - 2 * fz); g = lambda a, b: r[(zi + b) % 64, (xi + a) % 64]
    return (g(0, 0) * (1 - fx) + g(1, 0) * fx) * (1 - fz) + (g(0, 1) * (1 - fx) + g(1, 1) * fx) * fz
def backdrop():
    m = Module("Backdrop_Mountains", 21); S = 240; rs = np.concatenate([[16.4, 20, 25, 30, 36, 42, 48], np.linspace(52, 128, 30)]); H = np.zeros((len(rs), S)); P = np.zeros((len(rs), S, 3)); tb = [np.random.default_rng(40 + i).random((64, 64)) for i in range(6)]
    def noise(x, z, k):
        r = tb[k]; xi, zi = np.floor(x).astype(int), np.floor(z).astype(int); fx, fz = x - xi, z - zi; fx, fz = fx * fx * (3 - 2 * fx), fz * fz * (3 - 2 * fz); g = lambda a, b: r[(zi + b) % 64, (xi + a) % 64]
        return (g(0, 0) * (1 - fx) + g(1, 0) * fx) * (1 - fz) + (g(0, 1) * (1 - fx) + g(1, 1) * fx) * fz
    th = np.arange(S) / S * 2 * pi
    for i, r in enumerate(rs):
        x, z = r * np.sin(th), r * np.cos(th); hill = -.12 + 5.0 * np.clip((r - 30) / 26, 0, 1) ** 1.4 * (.35 + noise(x / 11, z / 11, 0)); ridge = 0; amp = 1
        for o in range(5): f = 26 / 2 ** o; ridge = ridge + amp * (1 - np.abs(noise(x / f + 9, z / f + 5, o + 1) * 2 - 1)) ** 2; amp *= .5
        env = np.clip((r - 54) / 32, 0, 1) ** 1.2 * (1 - .5 * np.clip((r - 105) / 23, 0, 1)); y = hill + env * (ridge * 21) * (.55 + .75 * noise(x / 38 + 3, z / 38, 2)); P[i] = np.column_stack([x, y, z])
    V, UV, C = {}, {}, {}
    G = np.zeros_like(P); dr = np.gradient(P, axis=0); dt = np.roll(P, -1, 1) - np.roll(P, 1, 1); G = nrm(np.cross(dr, dt)); G[G[..., 1] < 0] *= -1
    faces = {}
    for i in range(len(rs) - 1):
        for j in range(S):
            q = [(i, j), (i + 1, j), (i + 1, (j + 1) % S), (i, (j + 1) % S)]
            for t in ((0, 1, 2), (0, 2, 3)):
                tri = [q[k] for k in t]; c = np.mean([P[a] for a in tri], 0); sl = np.mean([G[a][1] for a in tri]); jit = 5 * (noise(np.array([c[0] / 4]), np.array([c[2] / 4]), 3)[0] - .5)
                faces.setdefault("Env_Snow" if c[1] + jit > 25 and sl > .42 else ("Env_Forest" if c[1] + jit < 11 or rs[i] < 50 else "Env_Mountain"), []).append(tri)
    for mat, fs in faces.items():
        ids = {}; VV, NN, UU = [], [], []; FF = []; k = 9. if mat != "Env_Forest" else 7.
        for tri in fs:
            f = []
            for a in tri:
                if a not in ids: ids[a] = len(VV); p = P[a]; VV.append(p); NN.append(G[a]); UU.append((radians(a[1] * 1.5) * 70 / k, (rs[a[0]] + p[1]) / k))
                f.append(ids[a])
            if max(a[1] for a in tri) == S - 1 and min(a[1] for a in tri) == 0: f = [len(VV) + n for n in range(3)]; [(VV.append(P[a]), NN.append(G[a]), UU.append((radians((a[1] or S) * 1.5) * 70 / k, (rs[a[0]] + P[a][1]) / k))) for a in tri]
            FF.append(tuple(f))
        m.add(mat, VV, FF, UU, np.array(NN))
    m.export()
    m = Module("Backdrop_Clouds", 22)
    for i in range(13):
        a = i * 360 / 13 + m.rng.random() * 14; r = 135 + 20 * m.rng.random(); w = 58 + 34 * m.rng.random(); c = polar(r, a, 40 + 26 * m.rng.random()); t = nrm(np.cross(UP, c)); f = 1 if m.rng.random() > .5 else -1; h = w * .5
        m.quad("Env_CloudA" if i % 2 else "Env_CloudB", [c - t * w * f / 2 - UP * h / 2, c + t * w * f / 2 - UP * h / 2, c + t * w * f / 2 + UP * h / 2, c - t * w * f / 2 + UP * h / 2], out=-c * A(1, 0, 1))
    m.export()

BUILD = {
    "floor": floor, "wall": wall, "torii": torii, "lantern": stone_lantern, "banner": banner, "props": props, "shrubs": shrubs, "leaves": leaves, "backdrop": backdrop,
    "maple_a": lambda: tree("Maple_A", 31), "maple_b": lambda: tree("Maple_B", 36), "maple_wild": lambda: tree("Maple_Wild", 44, planter=False, h=3.8, spread=3.0),
    "north": lambda: pagoda("Pagoda_North", "Env_RoofRed", [(7.8, 5.2), (6.0, 4.4), (4.4, 3.6)], 1.3, 3.75, 51, spire=True),
    "west": lambda: pagoda("Pavilion_West", "Env_RoofTeal", [(7.2, 4.8), (5.2, 3.4)], 1.2, 3.5, 52),
    "east": lambda: pagoda("Dojo_East", "Env_RoofBlue", [(6.9, 4.6), (4.9, 3.3)], 1.2, 3.6, 53),
    "south": lambda: pagoda("Teahouse_South", "Env_RoofGold", [(6.6, 4.4)], 1.0, 3.8, 54),
}
for key in (sys.argv[sys.argv.index("--") + 1:] if "--" in sys.argv else BUILD): BUILD[key]()
