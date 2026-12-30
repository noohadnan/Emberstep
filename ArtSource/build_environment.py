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
    def quad(s, mat, P, UV=((0, 0), (1, 0), (1, 1), (0, 1)), out=(0, 1, 0), col=(1, 1, 1), **k): s.add(mat, P, [(0, 1, 2, 3)], UV, None, C=col, out=out, **k)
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
def disc(m, mat, rs, segs, y, uv, shade, cover=None):
    V, UV, C, W = [], [], [], []
    for r in rs:
        for j in range(segs): p = polar(r, j * 360 / segs, y); V.append(p); UV.append(uv(p)); C.append([shade(r)] * 3); W.append(cover(p, r) if cover else 0)
    F = [(i * segs + j, i * segs + (j + 1) % segs, (i + 1) * segs + (j + 1) % segs, (i + 1) * segs + j) for i in range(len(rs) - 1) for j in range(segs)]; m.add(mat, V, F, UV, np.tile(UP, (len(V), 1)), C, np.array(W, float))
TREES = ((9.1, 10.1), (-9.1, 10.1), (9.1, -10.1), (-9.1, -10.1))
def turf(p, r):
    """How overgrown the paving is here: thick by the wall and under trees, trodden clean on the routes."""
    t = min(math.hypot(p[0] - a, p[2] - b) for a, b in TREES); k = max(np.clip((r - 12.2) / 2.6, 0, 1), np.clip(1.25 - (t - 1.4) / 2.6, 0, 1)); route = min(abs(p[0]), abs(p[2]))
    return float(k * np.clip((route - 1.2) / 1.6, .15, 1))
def floor():
    m = Module("Courtyard_Floor", 3)
    disc(m, "Env_Paving", np.concatenate([[.01, 5], np.arange(5.9, 17.1, .37)]), 150, 0, lambda p: (p[0] / 4, p[2] / 4), lambda r: 1 - .3 * max(0, (r - 14.4) / 1.2) if r > 14.4 else 1, turf)
    for q in range(4):
        m.at(yaw=q * 90); z0, z1 = 5.8, 15.6 if q else 15.0; zs = np.linspace(z0, z1, 15); xs = (-1.62, -1.1, 0, 1.1, 1.62); k = len(xs)
        V = [(x, .035, z) for z in zs for x in xs]; m.add("Env_Slab", V, [(a * k + b, a * k + b + 1, a * k + k + b + 1, a * k + k + b) for a in range(14) for b in range(k - 1)], [(v[0] / 3.24 + .5, v[2] / 3.24) for v in V], np.tile(UP, (len(V), 1)), W=[.42 if abs(v[0]) > 1.5 else .12 if abs(v[0]) > 1 else 0 for v in V])
        z = z0 + .15
        while z < z1 - .2:
            L = min(.7 + m.rng.random() * .7, z1 - z)
            for sx in (-1, 1):
                if m.rng.random() > .06: m.box(STONE, (sx * (1.76 + m.rng.normal() * .012), .012 + m.rng.random() * .02, z + L / 2), (.27, .15, L - .03), rotY(m.rng.normal() * 1.2), bev=.035, uv=.4, jitter=.12)
            z += L
    m.at(); R = 6.05; uv = lambda p: (p[0] / 12 + .5, p[2] / 12 + .5); disc(m, "Env_Medallion", [.01, 3, 5, R - .08], 96, .06, uv, lambda r: 1, lambda p, r: .12 if r > 5.5 else 0)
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
    arc(RED, [(15.75, 2.96), (15.54, 2.96), (15.50, 3.0), (15.50, 3.2), (15.54, 3.24), (15.7, 3.24)], 1.); arc(DARK, [(15.7, 3.46), (15.0, 3.30)], 1., [.45, .7]); arc(DARK, [(15.72, 3.05), (15.72, 3.62)], 1., [.6, .45])
    arc("Env_Masonry", [(16.6, -.6), (16.5, 1.1)], .42, inward=False); arc("Env_Plaster", [(16.4, 1.1), (16.4, 3.4)], .5, inward=False)
    prof = lambda t: (.98 * (1 - t), 3.32 + .66 * (t * .55 + .45 * t ** 1.8))         # coping slope
    tiles = 316
    for sg in (-1, 1):
        xs = [(a0 + (a1 - a0) * (i + f) / tiles, bump(f) * .95, i + f) for i in range(tiles) for f in TS] + [(a1, 0, tiles)]; V, UV, C = [], [], []
        for a, b, k in xs:
            for r in range(6): t = r / 5; o, y = prof(t); V.append(polar(16 + sg * o, a, y + b)); UV.append((k / 4, t * 1.18 / 1.2 + .02)); C.append((.82 + .18 * t,) * 3)
        m.add("Env_Roof", V, [(i * 6 + j, i * 6 + 6 + j, i * 6 + 7 + j, i * 6 + j + 1) for i in range(len(xs) - 1) for j in range(5)], UV, None, C, out=lambda p, sg=sg: UP + nrm(p * A(1, 0, 1)) * sg * .5)
    arc(DARK, [(15.03, 3.20), (15.0, 3.36)], 1.)
    for i in range(tiles):
        a = a0 + (a1 - a0) * (i + .5) / tiles; c = polar(15.005, a, 3.345); t = nrm(np.cross(UP, c)); o = -nrm(c * A(1, 0, 1)); ring = [c + (t * cos(q) + UP * sin(q)) * .085 for q in np.arange(8) * pi / 4]
        m.add(TRIM, ring + [c + o * .02], [(j, (j + 1) % 8, 8) for j in range(8)], [(.5, .5)] * 9, None, (.9, .82, .72), out=o)
        if i % 2 == 0: m.beam(RED, polar(15.08, a, 3.24), polar(15.66, a, 3.38), .08, .10, bev=.01, col=(.85, .8, .85))
    ridge = [polar(16, a, 4.06) for a in an]; m.extrude(TRIM, ridge, [(-.15, -.13), (.15, -.13), (.15, .06), (.08, .16), (-.08, .16), (-.15, .06)])
    N = 32
    for i in range(N + 1):
        a = a0 + 1.0 + (a1 - a0 - 2) * i / N; R = rotY(a); end = i in (0, N); w = .46 if end else .30
        if not end and min(abs(a - q) for q in (90, 180, 270)) < 7: continue
        m.box(RED, polar(15.60, a, 2.1), (w, 1.95 if not end else 2.4, .30), R, bev=.035); m.box(STONE, polar(15.54, a, .62), (w + .2, 1.34, .44), R, bev=.05, uv=.7); m.box(GOLD, polar(15.60, a, 1.38), (w + .03, .10, .33), R, bev=.012)
        m.box(DARK, polar(15.52, a, 2.98), (w + .34, .14, .40), R, bev=.02)
        if i == N: break
        b = a + (a1 - a0 - 2) / N / 2; Rb = rotY(b)
        if min(abs(b - q) for q in (90, 180, 270)) < 8: continue
        if i % 5 == 3 and i % 4 != 2:       # half-timbered bay
            r = Rb @ A(1, 0, 0); c = polar(15.62, b, 1.9)
            for sx in (-1, 1): m.beam(RED, c + r * sx * 1.25 - UP * .7, c + r * sx * .15 + UP * .42, .13, .1, bev=.02)
        if i % 7 == 5 and i % 4 != 2 and i % 5 != 3:       # patched plaster: rough boards nailed over a hole
            r = Rb @ A(1, 0, 0); c = polar(15.60, b, 1.75)
            for q in range(3): m.beam(NAT, c + UP * (q * .27 - .2) - r * (.5 + .1 * m.rng.random()), c + UP * (q * .27 - .2 + m.rng.normal() * .05) + r * (.5 + .12 * m.rng.random()), .045, .22, bev=.012, jitter=.25)
        if i % 4 == 2:       # lattice window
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

def tree(name, seed, planter=True, h=3.3, spread=2.5, leaf="Env_Maple", cells=((0, 0), (0, 1), (1, 1)), dark=(.15, .022, .024), mid=(.52, .085, .045), top=(.24, .17, .03)):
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
        p = t + UP * .15; R = A(1.05, .78, 1.05) * (.9 + .35 * rng.random()); q = np.clip((p[1] - core[1]) / 1.8, 0, 1)
        hue = rng.random(); m.puff(leaf, p, R, 40, core, cells, A(*dark) * (1 + .6 * q), A(*mid) + A(*top) * q * (.3 + hue), .7, (.8, 1.15))
    m.puff(leaf, core + UP * .9, A(1.6, .8, 1.6), 60, core, cells, A(*dark), A(*mid) + A(*top) * .6, .6, (.8, 1.15))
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
    for a0, span, drop in ((24, 5, 1.7), (52, 3.5, 1.0), (77, 3, 1.9), (112, 5, 1.3), (139, 4, 2.1), (168, 3, 1.5), (205, 5, 1.9), (232, 3.5, 1.1), (262, 3, 1.7), (297, 5, 1.4), (333, 5, 2.0)):
        for k in range(46):     # ivy spilling over the coping and down the plaster
            t = rng.random(); a = a0 + rng.normal() * span * .5; fall = drop * (1 - min(1, abs(a - a0) / span)) * (.5 + .5 * rng.random()); y = 3.42 - fall * t; top = t < .22; p = polar(15.1 + .3 * rng.random() if top else 15.56 if y < 2.95 else 15.2, a, y + (.12 if top else 0)); o = -polar(1, a)
            c = .5 + .5 * rng.random(); m.card("Env_Shrub", p, nrm(o + UP * (.9 if top else .15) + rng.normal(size=3) * .25), .34 + .22 * rng.random(), (1, 0), (c, c, c * .85), nrm(o + UP * .6), .12, rng.random() * 6.28)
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

# ---------- lived-in pieces ----------
CLAY = "Env_Clay"
def pot(m, x, z, k, kind=0, y=0, plant=True):
    pr = [[(.20, 0), (.36, .16), (.40, .36), (.33, .56), (.27, .62), (.33, .68), (.33, .72), (.27, .72), (.26, .64), (0, .64)], [(.26, 0), (.34, .30), (.38, .44), (.42, .46), (.42, .54), (.35, .54), (.34, .46), (0, .46)], [(.13, 0), (.24, .16), (.24, .34), (.12, .50), (.10, .60), (.15, .64), (.11, .64), (0, .60)]][kind]
    m.lathe(CLAY, [(a * k, b * k) for a, b in pr], 16, (x, y, z), sharp=(3, 5, 6, 7), uv=.6, col=(A(1, 1, 1), A(.62, .66, .66), A(.8, .62, .5))[kind]); t = A(x, y + pr[-1][1] * k, z)
    if not plant: return
    if kind == 0:      # little cloud-pruned pine
        P = [t, t + A(.05, .25, 0) * k, t + A(-.06, .5, .04) * k, t + A(.08, .75, 0) * k]; m.tube("Env_Bark", P, [.05 * k, .045 * k, .035 * k, .02 * k], 7, uv=.6)
        for o, r in (((.24, .62, .05), .30), ((-.26, .55, 0), .26), ((.04, .92, 0), .32)): c = t + A(*o) * k; m.puff("Env_Shrub", c, A(r, r * .5, r) * k, 16, c, ((1, 0),), (.34, .40, .45), (.95, 1, .8), .12, (.24 * k, .36 * k))
    else: c = t + UP * .18 * k; m.puff("Env_Shrub" if kind == 1 else "Env_Bloom", c, A(.34, .26, .34) * k, 20, c, ((1, 0),), (.4, .42, .45), (1, 1, .85), .2, (.28 * k, .42 * k))
def sack(m, c, yaw, k=1.):
    d = polar(1, yaw); m.tube("Env_Burlap", [A(*c) + d * a * k for a in (-.42, -.36, -.32, -.24, -.08, .1, .25, .33, .37, .44)], [.085 * k, .035 * k, .06 * k, .145 * k, .18 * k, .175 * k, .14 * k, .06 * k, .035 * k, .09 * k], 10, uv=1.2, col=A(1, 1, 1) * (.85 + .15 * m.rng.random()), lump=.06)
def jar(m, x, y, z, k, col): m.lathe(CLAY, [(.07 * k, 0), (.13 * k, .10 * k), (.12 * k, .22 * k), (.06 * k, .28 * k), (.075 * k, .31 * k), (0, .31 * k)], 10, (x, y, z), sharp=(4,), col=col)
def pots():
    m = Module("Potted_Plants_A", 61); pot(m, 0, 0, 1.15, 0); pot(m, .62, -.18, .75, 1); pot(m, -.5, -.28, .7, 2, plant=False)
    for _ in range(5): tuft(m, A(m.rng.normal() * .5, -.02, .15 + m.rng.random() * .2), .2)
    m.export(); m = Module("Potted_Plants_B", 62); pot(m, 0, 0, 1.1, 1); pot(m, -.68, .02, .85, 2); pot(m, .55, .15, .6, 2, plant=False); m.export()
def side_gate():
    """Timber double door with its own little roof; gives the side paths somewhere to go."""
    m = Module("Side_Gate", 63); z = 15.30
    m.box(STONE, (0, .07, 15.0), (3.5, .2, .8), bev=.04, uv=.4); m.box(STONE, (0, .17, 15.25), (2.9, .22, .5), bev=.04, uv=.4)
    for sx in (-1, 1):
        m.box(DARK, (sx * 1.42, 1.62, z), (.34, 2.85, .42), bev=.04); m.box(STONE, (sx * 1.42, .34, z), (.54, .5, .62), bev=.05, uv=.4); m.box(RED, (sx * .60, 1.52, z + .06), (1.18, 2.5, .10), bev=.015, uv=.8)
        for y in (.62, 1.5, 2.45): m.box(DARK, (sx * .60, y, z), (1.14, .13, .06), bev=.015); [m.lathe(GOLD, [(.045, 0), (.035, .025), (0, .04)], 8, (sx * .60 + dx, y, z - .03), R=np.array([[1, 0, 0], [0, 0, 1], [0, -1, 0]], float)) for dx in (-.42, -.14, .14, .42)]
        a = np.arange(13) / 12 * 2 * pi; m.tube(GOLD, [A(sx * .16 + .09 * sin(t), 1.32 + .09 * cos(t), z - .07) for t in a], [.016] * 13, 6, cap=False); m.lathe(GOLD, [(.07, 0), (.05, .03), (0, .05)], 10, (sx * .16, 1.42, z - .02), R=np.array([[1, 0, 0], [0, 0, 1], [0, -1, 0]], float))
        m.beam(DARK, (sx * 1.42, 2.55, z - .1), (sx * 1.42, 2.95, z - .62), .13, .13)
    m.box(DARK, (0, 2.95, z), (3.5, .30, .44), bev=.04); m.box(RED, (0, 3.18, z), (3.2, .16, .36), bev=.03)
    for i in range(9): m.box(DARK, (-1.5 + i * .375, 3.32, z - .28), (.11, .12, .9), bev=.015)
    for sg in (-1, 1):
        n = 14; w = 4.1; V, UV = [], []; xs = [((i + f) / n * w - w / 2, bump(f), (i + f) / 4) for i in range(n) for f in TS] + [(w / 2, 0, n / 4)]
        for x, b, k in xs:
            for t in np.linspace(0, 1, 5): V.append((x, 3.40 + .62 * (t * .6 + .4 * t ** 2) + b + .10 * abs(2 * x / w) ** 4, z + sg * .86 * (1 - t))); UV.append((k, t * .9))
        m.add("Env_Roof", V, [(i * 5 + j, i * 5 + 5 + j, i * 5 + 6 + j, i * 5 + j + 1) for i in range(len(xs) - 1) for j in range(4)], UV, None, [(.82 + .18 * v,) * 3 for _ in xs for v in np.linspace(0, 1, 5)], out=(0, 1, sg * .5))
        m.quad(DARK, [(-w / 2, 3.38, z + sg * .84), (w / 2, 3.38, z + sg * .84), (w / 2, 3.95, z), (-w / 2, 3.95, z)], out=(0, -1, sg * .3), col=(.5, .5, .5))
    m.extrude("Env_RoofRidge", [A(x * 2.15, 4.09 + .12 * abs(x) ** 3, z) for x in np.linspace(-1, 1, 11)], [(-.12, -.1), (.12, -.1), (.1, .1), (0, .15), (-.1, .1)])
    m.box(DARK, (0, 2.62, z - .22), (1.0, .42, .06), bev=.02); m.box("Env_Plaster", (0, 2.62, z - .25), (.86, .30, .03), bev=.008)
    for x in (-.24, 0, .24):     # three brushed characters
        for dx, dy, w, h, t in ((0, .07, .13, .022, 4), (0, .0, .15, .024, -3), (0, -.01, .024, .19, 2), (-.04, -.07, .07, .02, 40), (.04, -.07, .07, .02, -40)): q = radians(t + m.rng.normal() * 5); m.box("Env_Black", (x + dx + m.rng.normal() * .008, 2.62 + dy, z - .268), (w, h, .006), np.array([[cos(q), -sin(q), 0], [sin(q), cos(q), 0], [0, 0, 1]]), bev=.002)
    m.export()
FLAGS = ((.40, .06, .04), (.56, .33, .10), (.20, .29, .36), (.72, .64, .50))
def strings():
    """Prayer-flag lines, all kept above head height so they never cover the fight."""
    m = Module("Flag_Strings", 64); rng = m.rng
    def line(a, b, sag, lanterns=False):
        a, b = A(*a), A(*b); n = 24; ts = np.linspace(0, 1, n + 1); P = [a + (b - a) * t - UP * sag * 4 * t * (1 - t) for t in ts]; m.tube("Env_Black", P, [.012] * (n + 1), 4, cap=False); L = np.linalg.norm(b - a); k = int(L / (.95 if lanterns else .52)); d = nrm((b - a) * A(1, 0, 1)); off = rng.integers(4)
        for i in range(1, k):
            t = i / k; p = a + (b - a) * t - UP * sag * 4 * t * (1 - t)
            if lanterns: lantern(m, p, .42); continue
            if rng.random() < .1: continue
            w, h = .15 + .03 * rng.random(), .32 + .1 * rng.random(); tw = nrm(d + rng.normal(size=3) * A(.25, .1, .25)); q = np.cross(d, UP) * rng.normal() * .10; c = A(*FLAGS[(i + off) % 4]) * (.8 + .4 * rng.random())
            pointed = (i + off) % 3 == 0; lo = [p + tw * w * (.05 if pointed else .92) - UP * h + q, p - tw * w * (.05 if pointed else .92) - UP * h * .94 + q]; m.add("Env_Cloth", [p - tw * w, p + tw * w] + lo, [(0, 1, 2, 3)], [(0, 1), (.2, 1), (.2, .6), (0, .6)], None, np.minimum(c, 1), [0, 0, .5, .5], out=np.cross(d, UP))
    T = lambda i, y: A(TREES[i][0], y, TREES[i][1])
    line((-3.9, 5.15, 15.6), T(1, 4.5), .55); line((3.9, 5.15, 15.6), T(0, 4.5), .55); line(T(0, 4.6), polar(15.3, 80, 3.75), .5); line(T(1, 4.6), polar(15.3, 282, 3.75), .5); line(T(2, 4.6), polar(15.3, 100, 3.75), .5); line(T(3, 4.6), polar(15.3, 195, 3.75), .5)
    line(polar(15.2, 20, 3.4), polar(15.2, 40, 3.4), .35, True); line(polar(15.2, 212, 3.4), polar(15.2, 236, 3.4), .4, True); line(polar(15.2, 128, 3.4), polar(15.2, 150, 3.4), .4, True); m.export()
def stall():
    """Tea stall: awning, counter, shelves of jars, stools."""
    m = Module("Tea_Stall", 65); rng = m.rng
    for sx in (-1, 1):
        for z, h in ((.75, 2.60), (-.95, 2.08)): m.lathe(NAT, [(.055, 0), (.05, h)], 8, (sx * 1.5, 0, z)); m.box(STONE, (sx * 1.5, .06, z), (.26, .16, .26), bev=.03)
        m.beam(NAT, (sx * 1.5, 2.56, .75), (sx * 1.5, 2.06, -.95), .07, .07)
    m.beam(NAT, (-1.62, 2.08, -.95), (1.62, 2.08, -.95), .07, .07); m.beam(NAT, (-1.62, 2.58, .75), (1.62, 2.58, .75), .07, .07); n = 24
    for band in range(12):
        c = FLAGS[0] if band % 2 == 0 else FLAGS[3]; x0, x1 = -1.75 + band * 3.5 / 12, -1.75 + (band + 1) * 3.5 / 12; V, W, UV = [], [], []
        for j, (z, y, w) in enumerate(((.95, 2.86, 0), (.35, 2.62, 0), (-.35, 2.42, 0), (-1.15, 2.20, 0), (-1.17, 1.90, .3))):
            for x in (x0, x1): V.append((x, y, z)); W.append(w); UV.append((x * .3, y * .3 + z * .3))
        m.add("Env_Cloth", V, [(2 * j, 2 * j + 1, 2 * j + 3, 2 * j + 2) for j in range(4)], UV, None, c, W, out=(0, 1, -.6))
    m.box(NAT, (0, .92, -.5), (2.7, .08, .7), bev=.02); m.box(DARK, (0, .46, -.45), (2.5, .86, .5), bev=.02)
    for i in range(4): m.box(NAT, (-.93 + i * .62, .46, -.72), (.5, .6, .04), bev=.015)
    for y in (1.15, 1.65): m.box(NAT, (0, y, .62), (2.7, .05, .32), bev=.012)
    for y in (.96, 1.175, 1.675):
        for i in range(8):
            if rng.random() > .2: jar(m, -1.15 + i * .33 + rng.normal() * .03, y, (-.35 if y < 1 else .62) + rng.normal() * .04, .8 + .5 * rng.random(), (A(1, 1, 1), A(.55, .62, .62), A(.75, .5, .4))[rng.integers(3)])
    for x, z, h in ((-.7, -1.35, .46), (.35, -1.45, .46), (1.05, -1.25, .42)): m.lathe(NAT, [(.17, h - .07), (.19, h - .05), (.19, h), (0, h)], 14, (x, 0, z), sharp=(1, 2)); [m.beam(NAT, (x + .12 * cos(a), h - .06, z + .12 * sin(a)), (x + .19 * cos(a), 0, z + .19 * sin(a)), .045, .045, bev=.01) for a in (.5, 2.1, 3.7, 5.3)]
    sack(m, (-1.75, .17, -.1), 80); sack(m, (-1.78, .47, -.05), 100, .95); lantern(m, (-1.0, 2.05, -.9), .6); lantern(m, (1.0, 2.05, -.9), .6); m.export()
def clutter():
    m = Module("Clutter_Firewood", 66); rng = m.rng
    for r in range(5):
        for i in range(8 - r % 2): c = A(-.95 + i * .27 + (r % 2) * .135, .13 + r * .225, 0); k = .115 + .02 * rng.random(); z = .42 + rng.normal() * .03; m.tube("Env_Bark", [c - A(0, 0, z), c + A(0, 0, z)], [k, k], 9, cap=False, uv=.6); [m.lathe(NAT, [(k, 0), (k * .9, .012), (0, .014)], 9, c + A(0, 0, sg * z), R=np.array([[1, 0, 0], [0, 0, -sg], [0, sg, 0]], float), col=(.95, .9, .8), sharp=(1,)) for sg in (-1, 1)]
    for sx in (-1, 1): m.box(NAT, (sx * 1.14, .62, 0), (.08, 1.25, .08)); 
    m.lathe("Env_Bark", [(.30, 0), (.26, .10), (.25, .45)], 12, (1.75, 0, -.25)); m.lathe(NAT, [(.25, .45), (0, .455)], 12, (1.75, 0, -.25)); m.beam(NAT, (1.72, .50, -.2), (2.25, .98, -.32), .04, .05); m.box("Env_Steel", (1.72, .54, -.2), (.05, .16, .26), rotY(12), bev=.02)
    m.tube(NAT, [A(-1.55, .25, -.05), A(-1.42, 1.65, .36)], [.022, .018], 6); [m.beam("Env_Straw", (-1.56, .42, -.08), (-1.58 + .05 * a, .0, -.12 + .03 * (a % 2)), .03, .03, bev=.005) for a in range(-3, 4)]; m.export()
    m = Module("Clutter_Sacks", 67); [sack(m, c, y) for c, y in (((0, .17, 0), 88), ((.02, .17, -.36), 94), ((.72, .17, -.1), 80), ((.05, .46, -.16), 100), ((.6, .45, -.12), 85), ((.32, .73, -.14), 92))]
    for x, z, k in ((-.75, -.2, 1), (-1.2, .1, .8)): m.lathe("Env_Straw", [(.20 * k, 0), (.28 * k, .14 * k), (.30 * k, .30 * k), (.32 * k, .32 * k), (.27 * k, .33 * k), (.24 * k, .2 * k), (0, .2 * k)], 14, (x, 0, z), sharp=(3, 4), uv=2)
    for sx in (-1, 1): m.beam(NAT, (1.55 + sx * .22, 0, -.35), (1.55 + sx * .19, 2.7, .52), .06, .07)
    for i in range(8): t = (i + .7) / 8.6; m.beam(NAT, (1.33, 2.7 * t, -.35 + .87 * t), (1.77, 2.7 * t, -.35 + .87 * t), .045, .045, bev=.01)
    m.lathe(NAT, [(.17, 0), (.21, .32), (.19, .32), (.17, .06), (0, .06)], 12, (2.25, 0, -.3), sharp=(1, 2, 3), wrap=2); m.lathe(DARK, [(.195, .20), (.21, .20), (.215, .25), (.20, .25)], 12, (2.25, 0, -.3), sharp=(1, 2)); m.tube(DARK, [A(2.25 + .2 * cos(a), .32 + .22 * sin(a), -.3) for a in np.linspace(0, pi, 9)], [.012] * 9, 5); m.export()
    m = Module("Notice_Board", 68)
    for sx in (-1, 1): m.box(DARK, (sx * .95, 1.05, 0), (.12, 2.1, .12)); m.box(STONE, (sx * .95, .08, 0), (.3, .2, .3), bev=.04)
    m.box(NAT, (0, 1.35, 0), (1.8, 1.1, .06), uv=.8)
    for sg in (-1, 1): m.box("Env_WoodRed", (0, 2.2, sg * .2), (2.4, .05, .48), np.array([[1, 0, 0], [0, cos(.45 * sg), -sin(.45 * sg)], [0, sin(.45 * sg), cos(.45 * sg)]]))
    for x, y, w, h, c in ((-.55, 1.5, .42, .56, (.9, .86, .74)), (-.02, 1.38, .36, .5, (.8, .7, .5)), (.5, 1.55, .5, .34, (.92, .88, .78)), (.42, 1.12, .3, .3, FLAGS[0]), (-.4, 1.05, .34, .22, (.7, .66, .56))):
        t = m.rng.normal() * .05; P = [A(x + (a * cos(t) - b * sin(t)) * w / 2, y + (a * sin(t) + b * cos(t)) * h / 2, -.04 - .012 * (b < 0)) for a, b in ((-1, -1), (1, -1), (1, 1), (-1, 1))]; m.quad("Env_Paper", P, ((0, 0), (.2, 0), (.2, .2), (0, .2)), out=(0, 0, -1), col=c); [m.box("Env_Black", (x, y + h * (.28 - .16 * q), -.052), (w * (.7 - .15 * (q % 2)), .018, .004), bev=.001) for q in range(4) if h > .3]
    m.export()
    m = Module("Rest_Bench", 69); m.box(NAT, (0, .44, 0), (1.9, .08, .46), bev=.025); [m.box(DARK, (sx * .75, .2, 0), (.10, .42, .38), bev=.02) for sx in (-1, 1)]; m.box("Env_Cloth", (-.5, .51, 0), (.5, .08, .42), bev=.035, col=FLAGS[0]); m.box("Env_Cloth", (.35, .52, .02), (.46, .1, .4), rotY(8), bev=.045, col=FLAGS[2]); m.lathe(CLAY, [(.05, .48), (.10, .54), (.09, .62), (.03, .66), (.02, .69), (0, .69)], 10, (-.03, 0, 0), col=(.6, .62, .6)); m.lathe(CLAY, [(.03, .48), (.045, .54), (.035, .54), (0, .5)], 8, (.82, 0, -.05)); m.export()
def scatter():
    m = Module("Ground_Scatter", 70); rng = m.rng
    for i in range(230):
        if i % 3: p = polar(12.9 + 2.2 * rng.random() ** .6, rng.random() * 360, .0)
        else: q = TREES[rng.integers(4)]; p = A(q[0], 0, q[1]) + polar(1.75 + abs(rng.normal()) * .8, rng.random() * 360)
        if np.hypot(p[0], p[2]) > 15.2 or min(abs(p[0]), abs(p[2])) < 2.1: continue
        if i % 2: k = .03 + .06 * rng.random() ** 2; m.rock("Env_Rock", p + UP * k * .4, A(k * 1.3, k * .8, k), n=3, col=A(1, 1, 1) * (.85 + .15 * rng.random()))
        else: tuft(m, p - UP * .02, .10 + .15 * rng.random())
    for a, r in ((52, 11.9), (56, 12.4), (199, 12.2), (305, 12.0), (310, 12.6)): c = polar(r, a, .03); R = rotY(rng.random() * 360); m.quad("Env_Paper", [c + R @ A(x * .15, .015 * (x * z > 0), z * .11) for x, z in ((-1, -1), (1, -1), (1, 1), (-1, 1))], ((0, 0), (.1, 0), (.1, .1), (0, .1)), col=(.9, .85, .72))
    m.export()
# ---------- backdrop ----------
def backdrop():
    m = Module("Backdrop_Mountains", 21); S = 400; rs = np.concatenate([[16.4, 20, 25, 30, 36, 42, 48], np.linspace(52, 136, 46)]); tb = [np.random.default_rng(40 + i).random((64, 64)) for i in range(6)]; rng = m.rng
    def noise(x, z, k):
        r = tb[k]; xi, zi = np.floor(x).astype(int), np.floor(z).astype(int); fx, fz = x - xi, z - zi; fx, fz = fx * fx * (3 - 2 * fx), fz * fz * (3 - 2 * fz); g = lambda a, b: r[(zi + b) % 64, (xi + a) % 64]
        return (g(0, 0) * (1 - fx) + g(1, 0) * fx) * (1 - fz) + (g(0, 1) * (1 - fx) + g(1, 1) * fx) * fz
    peaks = []                       # tall karst towers in loose groups, biggest ones furthest back
    for g in range(11):
        a0 = g * 360 / 11 + 13 + rng.normal() * 4
        for i in range(5): r = 74 + 50 * rng.random(); peaks.append((*polar(r, a0 + rng.normal() * 9)[[0, 2]], 9 + 9 * rng.random(), (9 + 17 * rng.random()) * (.55 + r / 170)))
    th = np.arange(S) / S * 2 * pi; Rg, Tg = np.meshgrid(rs, th, indexing='ij'); X, Z = Rg * np.sin(Tg), Rg * np.cos(Tg); wx = X + 5 * (noise(X / 6, Z / 6, 1) - .5); wz = Z + 5 * (noise(X / 6 + 7, Z / 6, 2) - .5)
    Y = -.12 + 5.5 * np.clip((Rg - 30) / 30, 0, 1) ** 1.4 * (.35 + noise(X / 11, Z / 11, 0)); T = np.zeros_like(Y)
    rough = .55 * np.abs(noise(X / 5, Z / 5, 4) - .5) + .35 * np.abs(noise(X / 2.2, Z / 2.2, 5) - .5)
    for px, pz, w, h in peaks: d = np.hypot(wx - px, wz - pz) / w * (.86 + 1.1 * rough); T = np.maximum(T, h * (.8 * np.clip(1 - d ** 1.7, 0, 1) ** .8 + .2 * np.clip(1 - d / 1.9, 0, 1)))
    q = T / 3.2 + 1.2 * noise(X / 9, Z / 9, 1); fr = q - np.floor(q); T = np.where(T > 1.5, T + 3.2 * .55 * (np.clip((fr - .25) / .5, 0, 1) - fr), T)      # rock ledges
    Y = Y + T * (.86 + .28 * noise(X / 4, Z / 4, 3)); P = np.stack([X, Y, Z], -1); G = nrm(np.cross(np.gradient(P, axis=0), np.roll(P, -1, 1) - np.roll(P, 1, 1))); G[G[..., 1] < 0] *= -1; faces = {}
    for i in range(len(rs) - 1):
        for j in range(S):
            q = [(i, j), (i + 1, j), (i + 1, j + 1), (i, j + 1)]
            for t in ((0, 1, 2), (0, 2, 3)): tri = [q[k] for k in t]; faces.setdefault("Env_Mountain" if np.mean([G[a, b % S][1] for a, b in tri]) < .62 and np.mean([P[a, b % S][1] for a, b in tri]) > 4 else "Env_Forest", []).append(tri)
    for mat, fs in faces.items():
        ids = {}; VV, NN, UU, FF = [], [], [], []
        for tri in fs:
            for a in tri:
                if a not in ids: ids[a] = len(VV); p = P[a[0], a[1] % S]; VV.append(p); NN.append(G[a[0], a[1] % S]); UU.append((a[1] / S * 44, p[1] / 14) if mat == "Env_Mountain" else (p[0] / 9, p[2] / 9))
            FF.append(tuple(ids[a] for a in tri))
        m.add(mat, VV, FF, UU, np.array(NN))
    m.export()
    m = Module("Backdrop_Clouds", 22)
    for i in range(13):
        a = i * 360 / 13 + m.rng.random() * 14; r = 142 + 14 * m.rng.random(); w = 58 + 34 * m.rng.random(); c = polar(r, a, 44 + 26 * m.rng.random()); t = nrm(np.cross(UP, c)); f = 1 if m.rng.random() > .5 else -1; h = w * .5
        m.quad("Env_CloudA" if i % 2 else "Env_CloudB", [c - t * w * f / 2 - UP * h / 2, c + t * w * f / 2 - UP * h / 2, c + t * w * f / 2 + UP * h / 2, c - t * w * f / 2 + UP * h / 2], out=-c * A(1, 0, 1))
    m.export()

# ---------- Mondstadt-scale town modules ----------
def town_floor():
    """Expanded ~224m-diameter town floor: tight cobblestone alleys, 2 ring alleys (46m & 68m), wall-hugging blocks out to r=93m."""
    m = Module("Town_Floor", 103)
    rs = np.concatenate([[.01, 5.0], np.arange(6.0, 18.0, 1.5), np.arange(18.0, 114.0, 2.5)])
    def town_turf(p, r):
        x, z = p[0], p[2]
        if r > 90.0:
            return float(np.clip((r - 89.5) / 8.0, 0.45, 1.0))
        card = min(abs(x), abs(z))
        diag = min(abs(x - z), abs(x + z)) / math.sqrt(2.0)
        on_road = card < 4.4 or (r < 87.0 and diag < 2.8) or abs(r - 46.0) < 3.2 or abs(r - 68.0) < 2.8
        if on_road:
            return 0.05
        if r < 14.0:
            t = min(math.hypot(x - a, z - b) for a, b in TREES)
            return float(np.clip(0.80 - (t - 1.4) / 2.6, 0.05, 0.70))
        # Tiny intentional garden pockets: South Teahouse & North Shrine maple groves
        if (6.0 < x < 24.0 and -62.0 < z < -44.0) or (20.0 < abs(x) < 33.0 and 60.0 < z < 75.0):
            return float(0.62 + 0.18 * (0.5 + 0.5 * sin(x * 0.14) * cos(z * 0.14)))
        # Dense cobblestone across the entire walled city interior
        return float(0.06 + 0.09 * (0.5 + 0.5 * sin(x * 0.15) * cos(z * 0.15)))
    disc(m, "Env_Paving", rs, 180, 0, lambda p: (p[0] / 4.0, p[2] / 4.0),
         lambda r: 1.0 - 0.25 * np.clip((r - 96.0) / 16.0, 0.0, 1.0), town_turf)

    # 4 cardinal stone slab avenues from medallion (5.8m) to outer gates (94m)
    for q in range(4):
        m.at(yaw=q * 90)
        z0, z1 = 5.8, 94.0
        zs = np.linspace(z0, z1, 48)
        xs = (-1.75, -1.0, 0.0, 1.0, 1.75)
        k = len(xs)
        V = [(x, .035, z) for z in zs for x in xs]
        F = [(a * k + b, a * k + b + 1, a * k + k + b + 1, a * k + k + b) for a in range(len(zs) - 1) for b in range(k - 1)]
        m.add("Env_Slab", V, F, [(v[0] / 3.4 + .5, v[2] / 3.4) for v in V], np.tile(UP, (len(V), 1)),
              W=[.28 if abs(v[0]) > 1.55 else .06 if abs(v[0]) > 0.9 else 0.0 for v in V])
        # Stone curbs skipping intersections at 15.8m, 46m, 68m
        z = z0 + .2
        while z < z1 - .4:
            L = min(1.4 + m.rng.random() * 1.1, z1 - z)
            mid = z + L / 2
            if abs(mid - 15.8) > 2.2 and abs(mid - 46.0) > 2.8 and abs(mid - 68.0) > 2.6:
                for sx in (-1, 1):
                    if m.rng.random() > .08:
                        m.box(STONE, (sx * (1.90 + m.rng.normal() * .014), .015 + m.rng.random() * .02, mid),
                              (.26, .15, L - .04), rotY(m.rng.normal() * 1.0), bev=.035, uv=.4, jitter=.12)
            z += L

    # 4 diagonal paved alleys (yaw=45, 135, 225, 315) from r=14.5m to r=88m
    for yaw in (45, 135, 225, 315):
        m.at(yaw=yaw)
        z0, z1 = 14.5, 88.0
        zs = np.linspace(z0, z1, 38)
        xs = (-1.25, -0.7, 0.0, 0.7, 1.25)
        k = len(xs)
        V = [(x, .031, z) for z in zs for x in xs]
        F = [(a * k + b, a * k + b + 1, a * k + k + b + 1, a * k + k + b) for a in range(len(zs) - 1) for b in range(k - 1)]
        m.add("Env_Slab", V, F, [(v[0] / 3.0 + .5, v[2] / 3.0) for v in V], np.tile(UP, (len(V), 1)),
              W=[.26 if abs(v[0]) > 1.05 else .06 if abs(v[0]) > 0.6 else 0.0 for v in V])
        # Low curbs skipping intersections at 46m and 68m
        z = z0 + .3
        while z < z1 - .4:
            L = min(1.8 + m.rng.random() * 1.1, z1 - z)
            mid = z + L / 2
            if abs(mid - 46.0) > 2.6 and abs(mid - 68.0) > 2.4:
                for sx in (-1, 1):
                    if m.rng.random() > .12:
                        m.box(STONE, (sx * (1.38 + m.rng.normal() * .012), .012 + m.rng.random() * .018, mid),
                              (.22, .12, L - .04), rotY(m.rng.normal() * .8), bev=.03, uv=.4, jitter=.12)
            z += L

    # 2 tight ring alleys: inner (r=46m) and mid-outer (r=68m) — outer wall zone r=70..92m packs wall-to-wall!
    m.at()
    for rr, hw, segs in ((46.0, 1.65, 144), (68.0, 1.45, 168)):
        off = (-hw, -hw * .6, 0.0, hw * .6, hw)
        V, UV, W = [], [], []
        for j in range(segs + 1):
            a = j * 360.0 / segs
            arc = radians(a) * rr
            for o in off:
                p = polar(rr + o, a, .032)
                V.append(p); UV.append((o / 3.4 + .5, arc / 3.4))
                W.append(.26 if abs(o) >= hw * .9 else .06 if abs(o) >= hw * .5 else 0.0)
        k = len(off)
        F = [(j * k + b, j * k + b + 1, (j + 1) * k + b + 1, (j + 1) * k + b) for j in range(segs) for b in range(k - 1)]
        m.add("Env_Slab", V, F, UV, np.tile(UP, (len(V), 1)), W=W)

    # Cobbled Bazaar Square ring inlay around (-50, 0) (r=10.5m)
    m.at(pos=(-50.0, 0.0, 0.0))
    b_segs = 32
    b_off = (-1.05, -0.45, 0.0, 0.45, 1.05)
    V, UV, W = [], [], []
    for j in range(b_segs + 1):
        a = j * 360.0 / b_segs
        arc = radians(a) * 10.5
        for o in b_off:
            p = polar(10.5 + o, a, .032)
            V.append(p); UV.append((o / 3.0 + .5, arc / 3.0))
            W.append(.24 if abs(o) >= 0.9 else .06 if abs(o) >= 0.4 else 0.0)
    k = len(b_off)
    F = [(j * k + b, j * k + b + 1, (j + 1) * k + b + 1, (j + 1) * k + b) for j in range(b_segs) for b in range(k - 1)]
    m.add("Env_Slab", V, F, UV, np.tile(UP, (len(V), 1)), W=W)

    # Central medallion (identical to Courtyard_Floor)
    m.at()
    R = 6.05
    uv = lambda p: (p[0] / 12 + .5, p[2] / 12 + .5)
    disc(m, "Env_Medallion", [.01, 3, 5, R - .08], 96, .06, uv, lambda r: 1, lambda p, r: .12 if r > 5.5 else 0)
    V = [polar(r, j * 360 / 96, y) for r, y in ((R - .08, .06), (R, 0)) for j in range(96)]
    m.add("Env_Medallion", V, [(j, (j + 1) % 96, 96 + (j + 1) % 96, 96 + j) for j in range(96)],
          [uv(p * .985) for p in V], None, (.8, .8, .8), out=lambda p: p * A(1, 0, 1) + UP)
    m.export()

def machiya_shop():
    """2-story merchant townhouse with shoji storefront, awning, noren curtains and tiled hip roof."""
    m = Module("Machiya_Shop", 104)
    W, D, H1, H2 = 8.0, 5.4, 3.1, 2.7
    m.box("Env_Masonry", (0, .28, 0), (W + .5, .64, D + .5), bev=.04, uv=.45)
    m.box(STONE, (0, .62, 0), (W + .64, .12, D + .64), bev=.03)
    y = .68
    # Ground floor plaster + timber frame
    m.box("Env_Plaster", (0, y + H1 / 2, 0), (W, H1, D), bev=.01, uv=.5, col=(.95, .90, .90))
    for sx in (-1, 1):
        for sz in (-1, 1):
            m.box(DARK, (sx * (W / 2 - .06), y + H1 / 2, sz * (D / 2 - .06)), (.22, H1, .22), bev=.02)
    for x in np.linspace(-W / 2 + 1.6, W / 2 - 1.6, 3):
        m.box(DARK, (x, y + H1 / 2, -D / 2 - .02), (.16, H1, .18), bev=.02)
    # Front shoji shop doors
    m.quad("Env_Shoji", [(-W / 2 + .5, y + .15, -D / 2 - .04), (W / 2 - .5, y + .15, -D / 2 - .04),
                         (W / 2 - .5, y + H1 - .45, -D / 2 - .04), (-W / 2 + .5, y + H1 - .45, -D / 2 - .04)],
           ((0, 0), (3, 0), (3, 1), (0, 1)), out=(0, 0, -1))
    m.box(DARK, (0, y + H1 - .14, -D / 2 - .06), (W + .2, .22, .2), bev=.02)
    # Front pitched eave awning + noren cloth panels
    aw_y = y + H1 - .05
    m.box(DARK, (0, aw_y - .22, -D / 2 - .75), (W + .6, .10, 1.5),
          np.array([[1, 0, 0], [0, cos(.28), -sin(.28)], [0, sin(.28), cos(.28)]]), bev=.02)
    m.box("Env_Roof", (0, aw_y - .15, -D / 2 - .75), (W + .7, .09, 1.58),
          np.array([[1, 0, 0], [0, cos(.28), -sin(.28)], [0, sin(.28), cos(.28)]]), bev=.02, uv=.7)
    for i in range(5):
        nx = -W / 2 + 1.2 + i * 1.4
        c = FLAGS[0] if i % 2 == 0 else FLAGS[2]
        m.add("Env_Cloth", [(nx - .52, aw_y - .42, -D / 2 - 1.38), (nx + .52, aw_y - .42, -D / 2 - 1.38),
                            (nx + .50, aw_y - 1.22, -D / 2 - 1.40), (nx - .50, aw_y - 1.22, -D / 2 - 1.40)],
              [(0, 1, 2, 3)], [(0, 1), (.3, 1), (.3, .6), (0, .6)], None, c, [0, 0, .35, .35], out=(0, 0, -1))
    # Upper floor
    y2 = y + H1
    m.box("Env_Plaster", (0, y2 + H2 / 2, 0), (W - .3, H2, D - .3), bev=.01, uv=.5, col=(.94, .89, .90))
    for side in range(4):
        R = rotY(side * 90); L, dep = (W - .3, D - .3) if side % 2 == 0 else (D - .3, W - .3)
        f = lambda xx, yy, zz=0: R @ A(xx, yy, -dep / 2 - zz)
        m.box(RED, f(0, y2 + H2 - .14, .05), (L + .15, .20, .16), R)
        m.box(DARK, f(0, y2 + .12, .05), (L + .15, .18, .16), R)
        for i in range(3):
            xx = -L / 3 + i * L / 3
            m.box(DARK, f(xx, y2 + H2 / 2, .04), (.14, H2, .14), R)
        if side in (0, 2):
            m.quad("Env_Shoji", [f(-L * .32, y2 + .65, .05), f(L * .32, y2 + .65, .05),
                                 f(L * .32, y2 + H2 - .55, .05), f(-L * .32, y2 + H2 - .55, .05)],
                   ((0, 0), (2, 0), (2, 1), (0, 1)), out=R @ A(0, 0, -1))
            for xx in (-L * .32, 0, L * .32): m.box(DARK, f(xx, y2 + H2 * .52, .08), (.08, H2 - 1.2, .10), R)
            for yy in (.65, H2 - .55): m.box(DARK, f(0, y2 + yy, .08), (L * .68, .09, .10), R)
    ey = y2 + H2 + .18
    soffit(m, W + 2.4, D + 2.2, W - .3, D - .3, ey, up=.4)
    hip_roof(m, "Env_Roof", W + 2.4, D + 2.2, 3.0, .18, ey, 2.0, up=.45, rows=9)
    hw = 1.65; P = [A(x, ey + 2.1 + .12 * abs(x / hw) ** 3, 0) for x in np.linspace(-hw, hw, 11)]
    m.extrude(TRIM, P, [(-.15, -.14), (.15, -.14), (.13, .14), (0, .20), (-.13, .14)])
    for sx in (-1, 1):
        lantern(m, (sx * (W / 2 - .5), aw_y - .38, -D / 2 - 1.35), .65)
    m.export()

def machiya_house():
    """Cozy 1.5-story residential timber-and-plaster house with engawa deck and tiled roof."""
    m = Module("Machiya_House", 105)
    W, D, H = 7.0, 5.0, 3.35
    m.box("Env_Masonry", (0, .28, 0), (W + .8, .64, D + .8), bev=.04, uv=.45)
    m.box(NAT, (0, .62, -D / 2 - .35), (W + .4, .10, .9), bev=.02)  # front wooden verandah
    y = .66
    m.box("Env_Plaster", (0, y + H / 2, 0), (W, H, D), bev=.01, uv=.5, col=(.94, .89, .88))
    for side in range(4):
        R = rotY(side * 90); L, dep = (W, D) if side % 2 == 0 else (D, W)
        f = lambda xx, yy, zz=0: R @ A(xx, yy, -dep / 2 - zz)
        for xx in (-L / 2 + .08, 0, L / 2 - .08):
            m.box(DARK, f(xx, y + H / 2, .03), (.18, H, .18), R, bev=.02)
        m.box(RED, f(0, y + H - .14, .05), (L + .16, .20, .16), R)
        m.box(DARK, f(0, y + .12, .05), (L + .16, .16, .16), R)
        if side == 0:
            m.quad("Env_Shoji", [f(-L * .34, y + .25, .05), f(L * .34, y + .25, .05),
                                 f(L * .34, y + H - .75, .05), f(-L * .34, y + H - .75, .05)],
                   ((0, 0), (2, 0), (2, 1), (0, 1)), out=R @ A(0, 0, -1))
            for xx in (-L * .34, 0, L * .34): m.box(DARK, f(xx, y + H * .43, .08), (.08, H - 1.0, .10), R)
        else:
            m.quad("Env_Shoji", [f(-L * .24, y + 1.15, .05), f(L * .24, y + 1.15, .05),
                                 f(L * .24, y + H - .85, .05), f(-L * .24, y + H - .85, .05)],
                   ((0, .2), (1.5, .2), (1.5, 1), (0, 1)), out=R @ A(0, 0, -1))
            for yy in (1.15, H - .85): m.box(DARK, f(0, y + yy, .08), (L * .52, .09, .10), R)
    ey = y + H + .22
    soffit(m, W + 2.4, D + 2.2, W, D, ey, up=.42)
    hip_roof(m, "Env_Roof", W + 2.4, D + 2.2, 2.4, .18, ey, 2.1, up=.45, rows=9)
    hw = 1.35; P = [A(x, ey + 2.2 + .12 * abs(x / hw) ** 3, 0) for x in np.linspace(-hw, hw, 11)]
    m.extrude(TRIM, P, [(-.15, -.14), (.15, -.14), (.13, .14), (0, .20), (-.13, .14)])
    for sx in (-1, 1): lantern(m, (sx * (W / 2 + .65), ey + .08, -D / 2 - .55), .62)
    m.export()

def shrine_hall():
    """Wide ceremonial shrine / training hall with stone steps, red colonnade and shibi roof."""
    pagoda("Shrine_Hall", "Env_Roof", [(10.6, 6.2)], 1.0, 4.1, 106, spire=False)

def watchtower():
    """Tall Mondstadt-silhouette corner watchtower / bell pavilion on a battered stone base."""
    m = Module("Watchtower", 107)
    # Battered masonry base
    m.box("Env_Masonry", (0, 1.35, 0), (5.4, 2.9, 5.4), bev=.06, uv=.42)
    m.box(STONE, (0, 2.84, 0), (5.75, .26, 5.75), bev=.05)
    # Two timber tiers with flared roofs
    y = 2.96
    for t, (w, H, rise) in enumerate(((4.2, 3.1, 1.4), (3.1, 2.8, 1.9))):
        last = t == 1
        m.box("Env_Plaster", (0, y + H / 2, 0), (w, H, w), bev=.01, uv=.5, col=(.94, .89, .90))
        for side in range(4):
            R = rotY(side * 90); f = lambda xx, yy, zz=0: R @ A(xx, yy, -w / 2 - zz)
            for xx in (-w / 2, 0, w / 2):
                m.lathe(RED, [(.15, y), (.13, y + H)], 10, f(xx, 0, .03))
            m.box(RED, f(0, y + H - .14, .05), (w + .16, .22, .16), R)
            m.quad("Env_Shoji", [f(-w * .3, y + .5, .05), f(w * .3, y + .5, .05),
                                 f(w * .3, y + H - .55, .05), f(-w * .3, y + H - .55, .05)],
                   out=R @ A(0, 0, -1))
            rl = w + 1.1; rz = .52
            for yy in (.32, .64): m.box(RED, f(0, y + yy, rz), (rl, .07, .07), R, bev=.015)
            for i in range(6):
                px = -rl / 2 + rl * i / 5
                m.box(RED, f(px, y + .36, rz), (.08, .74, .08), R, bev=.015)
                m.box(GOLD, f(px, y + .76, rz), (.11, .06, .11), R, bev=.02)
        ov = 1.65; ey = y + H + .25; W = w + 2 * ov
        soffit(m, W, W, w, w, ey, up=.55)
        w2 = .45 if last else 3.5
        hip_roof(m, "Env_Roof", W, W, w2, w2, ey, rise, up=.6, rows=9)
        for sx in (-1, 1):
            for sz in (-1, 1): lantern(m, (sx * (W / 2 - .35), ey + .1, sz * (W / 2 - .35)), .62)
        if last:
            top = ey + rise
            m.box(STONE, (0, top + .1, 0), (.7, .28, .7))
            m.lathe(GOLD, [(.28, top + .24), (.24, top + .45), (.08, top + .6), (.22, top + 1.0), (.06, top + 1.5), (.12, top + 1.85), (.01, top + 2.2)], 12)
        y += H + rise * .85
    m.export()

def town_gate():
    """Grand two-story town entrance gatehouse with a 4.6m-wide walkable central archway."""
    m = Module("Town_Gate", 108)
    # Left & right stone masonry piers leaving a 4.6m-wide central road open
    for sx in (-1, 1):
        m.box("Env_Masonry", (sx * 4.1, 1.5, 0), (3.4, 3.2, 4.4), bev=.05, uv=.42)
        m.box(STONE, (sx * 4.1, 3.16, 0), (3.7, .24, 4.7), bev=.04)
        for sz in (-1, 1):
            m.lathe(RED, [(.26, 0), (.24, 4.4)], 12, (sx * 2.35, 0, sz * 1.6))
            m.lathe(STONE, [(.38, 0), (.38, .35), (.30, .48)], 10, (sx * 2.35, 0, sz * 1.6), sharp=(1,))
    # Heavy archway lintels spanning the opening
    m.box(DARK, (0, 4.25, 0), (11.4, .44, 4.2), bev=.04)
    m.box(RED, (0, 4.55, 0), (11.0, .28, 3.9), bev=.03)
    # Upper gatehouse story
    y = 4.68; W, D, H = 9.8, 3.4, 2.65
    m.box("Env_Plaster", (0, y + H / 2, 0), (W, H, D), bev=.01, uv=.5, col=(.95, .90, .90))
    for side in range(4):
        R = rotY(side * 90); L, dep = (W, D) if side % 2 == 0 else (D, W)
        f = lambda xx, yy, zz=0: R @ A(xx, yy, -dep / 2 - zz)
        bays = 5 if side % 2 == 0 else 2
        for i in range(bays + 1):
            xx = -L / 2 + i * L / bays
            m.lathe(RED, [(.15, y), (.13, y + H)], 10, f(xx, 0, .03))
        m.box(RED, f(0, y + H - .14, .05), (L + .16, .22, .16), R)
        if side in (0, 2):
            m.quad("Env_Shoji", [f(-L * .38, y + .35, .05), f(L * .38, y + .35, .05),
                                 f(L * .38, y + H - .45, .05), f(-L * .38, y + H - .45, .05)],
                   ((0, 0), (3, 0), (3, 1), (0, 1)), out=R @ A(0, 0, -1))
        rl = L + 1.0; rz = .50
        for yy in (.30, .62): m.box(RED, f(0, y + yy, rz), (rl, .07, .07), R, bev=.015)
        k = max(4, int(rl / .8))
        for i in range(k + 1):
            px = -rl / 2 + rl * i / k
            m.box(RED, f(px, y + .35, rz), (.08, .72, .08), R, bev=.015)
            m.box(GOLD, f(px, y + .74, rz), (.11, .06, .11), R, bev=.02)
    ey = y + H + .28
    soffit(m, W + 3.2, D + 3.0, W, D, ey, up=.55)
    hip_roof(m, "Env_Roof", W + 3.2, D + 3.0, 5.8, .18, ey, 2.35, up=.6, rows=10)
    top = ey + 2.35; hw = 3.05
    P = [A(x, top + .1 + .16 * abs(x / hw) ** 3, 0) for x in np.linspace(-hw, hw, 13)]
    m.extrude(TRIM, P, [(-.17, -.16), (.17, -.16), (.15, .16), (0, .23), (-.15, .16)])
    for sx in (-1, 1):
        P = [A(sx * (hw + a), top + b, 0) for a, b in ((-.25, .15), (-.02, .35), (.10, .62), (.06, .88), (-.12, 1.02))]
        m.extrude(GOLD, P, [(-.12, -.16), (.12, -.16), (.12, .16), (-.12, .16)], scale=[1.1, 1.1, .9, .6, .2])
        lantern(m, (sx * 1.9, 4.02, -1.75), 1.15)
        lantern(m, (sx * 1.9, 4.02, 1.75), 1.15)
    m.export()

def town_wall_segment():
    """12.6m-long grand town perimeter wall (~5.2m tall) matching the original Courtyard_Wall craftsmanship."""
    m = Module("Town_Wall_Segment", 112)
    L = 12.6
    # Battered stone masonry base + granite ledge
    m.box("Env_Masonry", (0, .82, 0), (L, 1.85, 1.55), bev=.05, uv=.42)
    m.box(STONE, (0, 1.80, 0), (L + .08, .20, 1.72), bev=.04, uv=.6)
    # Plaster upper wall with dark timber lintels & red pilasters
    m.box("Env_Plaster", (0, 3.00, 0), (L, 2.25, 1.24), bev=.01, uv=.5, col=(.95, .90, .90))
    for sg in (-1, 1):
        m.box(DARK, (0, 3.15, sg * .64), (L + .04, .12, .12), bev=.015)
        m.box(RED, (0, 4.02, sg * .68), (L + .08, .26, .24), bev=.025)
    # Four red timber pilasters with stone bases and gold bands along the segment
    for x in (-4.5, -1.5, 1.5, 4.5):
        m.box(RED, (x, 3.02, 0), (.34, 2.35, 1.46), bev=.03)
        m.box(STONE, (x, .95, 0), (.52, 1.95, 1.76), bev=.04, uv=.6)
        m.box(GOLD, (x, 2.18, 0), (.38, .11, 1.50), bev=.015)
        m.box(DARK, (x, 4.02, 0), (.56, .16, 1.68), bev=.02)
    # Shoji watch window in the center bay
    for sg in (-1, 1):
        c = A(0, 2.95, sg * .64)
        m.quad("Env_Shoji", [c + A(sx * .95, sy * .42, 0) for sx, sy in ((-1, -1), (1, -1), (1, 1), (-1, 1))],
               ((0, .2), (2, .2), (2, 1), (0, 1)), out=(0, 0, sg))
        for sy in (-.45, .45): m.box(DARK, c + A(0, sy, sg * .02), (2.06, .10, .12), bev=.015)
        for sx in (-1, 0, 1): m.box(DARK, c + A(sx * .98, 0, sg * .02), (.09, .96, .12), bev=.015)
    # Curved tiled coping roof on both sides + rafters + ridge
    n_tiles = 42
    for sg in (-1, 1):
        xs = [(-L / 2 + L * (i + f) / n_tiles, bump(f) * .95, i + f) for i in range(n_tiles) for f in TS] + [(L / 2, 0, n_tiles)]
        V, UV, C = [], [], []
        for x, b, k in xs:
            for r in range(6):
                t = r / 5
                o = 1.18 * (1 - t)
                y = 4.22 + .84 * (t * .55 + .45 * t ** 1.8) + b
                V.append((x, y, sg * o)); UV.append((k / 4, t * 1.15 + .02)); C.append((.82 + .18 * t,) * 3)
        m.add("Env_Roof", V, [(i * 6 + j, i * 6 + 6 + j, i * 6 + 7 + j, i * 6 + j + 1) for i in range(len(xs) - 1) for j in range(5)],
              UV, None, C, out=(0, 1, sg * .55))
        m.box(DARK, (0, 4.18, sg * 1.16), (L + .08, .14, .10), bev=.015)
        for i in range(0, n_tiles, 2):
            rx = -L / 2 + L * (i + .5) / n_tiles
            m.beam(RED, (rx, 4.12, sg * 1.10), (rx, 4.30, sg * .58), .08, .10, bev=.01, col=(.85, .8, .85))
    # Ridge beam
    m.extrude(TRIM, [A(x, 5.14, 0) for x in np.linspace(-L / 2 - .04, L / 2 + .04, 9)],
              [(-.16, -.14), (.16, -.14), (.16, .06), (.09, .17), (-.09, .17), (-.16, .06)])
    # Hanging lantern on the inner (-Z) eave
    lantern(m, (0, 4.18, -1.08), .95)
    m.export()

def _market_frame(m, W, D, c_a, c_b):
    """Shared timber stall frame, striped awning, display counter, sign plaque and lanterns. Front faces -Z."""
    hw, hd = W / 2, D / 2
    for sx in (-1, 1):
        for sz, h in ((-1, 2.22), (1, 2.70)):
            px, pz = sx * (hw - .14), sz * (hd - .14)
            m.box(STONE, (px, .07, pz), (.28, .16, .28), bev=.03)
            m.lathe(DARK, [(.06, .12), (.055, h)], 8, (px, 0, pz))
        m.beam(DARK, (sx * (hw - .14), 2.70, hd - .14), (sx * (hw - .14), 2.22, -hd + .14), .07, .08)
    m.beam(DARK, (-hw, 2.72, hd - .14), (hw, 2.72, hd - .14), .08, .09)
    m.beam(DARK, (-hw, 2.22, -hd + .14), (hw, 2.22, -hd + .14), .08, .09)
    # Striped cloth awning dipping toward -Z front
    bands = 10
    for band in range(bands):
        c = c_a if band % 2 == 0 else c_b
        x0 = -hw - .15 + band * (W + .30) / bands
        x1 = -hw - .15 + (band + 1) * (W + .30) / bands
        V, Wv, UV = [], [], []
        for (z, y, w) in ((hd + .20, 2.86, 0), (0.0, 2.55, 0), (-hd - .35, 2.20, 0), (-hd - .38, 1.88, .32)):
            for x in (x0, x1):
                V.append((x, y, z)); Wv.append(w); UV.append((x * .3, y * .3 + z * .3))
        m.add("Env_Cloth", V, [(2 * j, 2 * j + 1, 2 * j + 3, 2 * j + 2) for j in range(3)], UV, None, c, Wv, out=(0, 1, -.6))
    # Display counter + back shelf + front modesty board
    m.box(NAT, (0, .86, -.35), (W - .32, .08, .92), bev=.02)
    m.box(DARK, (0, .42, -.35), (W - .44, .82, .72), bev=.02)
    for i in range(4):
        m.box(NAT, (-1.05 + i * .70, .42, -.73), (.56, .62, .04), bev=.012)
    m.box(NAT, (0, 1.28, hd - .25), (W - .44, .05, .34), bev=.012)
    # Hanging wooden sign plaque under front beam
    m.box(DARK, (0, 1.98, -hd + .02), (.92, .32, .06), bev=.015)
    m.box(NAT, (0, 1.98, -hd - .015), (.78, .22, .02), bev=.008)
    for sx in (-1, 1):
        lantern(m, (sx * (hw - .28), 2.16, -hd - .12), .62)

def market_stall_a():
    """3.4m x 2.1m crimson-and-cream produce/provisions stall with baskets, jars & burlap sacks. Front faces -Z."""
    m = Module("Market_Stall_A", 131); rng = m.rng
    _market_frame(m, 3.4, 2.1, FLAGS[0], FLAGS[3])
    # Straw baskets on tilted counter
    for x, k in ((-1.02, 1.0), (-.35, .88), (.32, .95), (1.02, .85)):
        m.lathe("Env_Straw", [(.18 * k, .90), (.24 * k, 1.04 * k), (.25 * k, 1.12 * k), (.21 * k, 1.12 * k), (.19 * k, .98), (0, .96)], 12, (x, 0, -.38), sharp=(2, 3), uv=2)
        # Colorful produce mounds inside
        col = (FLAGS[0], FLAGS[1], (.45, .58, .28), (.78, .42, .16))[int(abs(x * 3)) % 4]
        for j in range(4):
            ang = j * 1.57 + rng.random() * .4
            m.rock("Env_Cloth", (x + cos(ang) * .08 * k, 1.08 + rng.random() * .03, -.38 + sin(ang) * .08 * k), (.085 * k, .065 * k, .085 * k), col=col, n=3)
    # Ceramic jars on back shelf
    for i in range(6):
        jar(m, -1.05 + i * .42, 1.31, .80, .75 + .35 * rng.random(), (A(1, 1, 1), A(.55, .64, .64), A(.78, .50, .38))[i % 3])
    # Burlap sacks tucked alongside
    sack(m, (-1.18, .17, -1.05), 85, .82); sack(m, (1.16, .17, -1.02), 102, .85)
    m.export()

def market_stall_b():
    """3.4m x 2.1m indigo-and-gold silk & ceramics stall with draped cloth bolts and vases. Front faces -Z."""
    m = Module("Market_Stall_B", 132); rng = m.rng
    _market_frame(m, 3.4, 2.1, FLAGS[2], FLAGS[1])
    # Rolled / draped silk bolts on counter
    bolt_cols = (FLAGS[0], FLAGS[2], FLAGS[1], FLAGS[3], (.52, .22, .38), (.24, .46, .42))
    for i in range(5):
        x = -.95 + i * .48
        m.tube("Env_Cloth", [A(x, 1.01, -.58), A(x, 1.01, -.12)], [.095, .095], 10, col=bolt_cols[i % len(bolt_cols)], uv=1.5)
    # Hanging draped silk banners down the side posts
    for sx, c in ((-1, FLAGS[0]), (1, FLAGS[2])):
        m.add("Env_Cloth", [(sx * 1.56, 2.15, -.88), (sx * 1.56, 2.15, -.42), (sx * 1.58, 1.02, -.44), (sx * 1.58, 1.02, -.86)],
              [(0, 1, 2, 3)], [(0, 1), (.35, 1), (.35, .5), (0, .5)], None, c, [0, 0, .28, .28], out=(sx, 0, 0))
    # Clay vases on back shelf
    for i in range(5):
        jar(m, -.95 + i * .48, 1.31, .80, .9 + .35 * rng.random(), (A(.95, .90, .82), A(.45, .58, .62), A(.78, .48, .36))[i % 3])
    m.export()

def forge_stall():
    """5.4m x 3.8m open-sided blacksmith pavilion: tiled roof, stone hearth, glowing coals, anvil, barrel & blade rack. Front faces -Z."""
    m = Module("Forge_Stall", 133)
    W, D, H = 5.4, 3.8, 3.1
    m.box("Env_Masonry", (0, .14, 0), (W + .6, .30, D + .6), bev=.04, uv=.45)
    m.box(STONE, (0, .31, 0), (W + .72, .06, D + .72), bev=.02)
    y0 = .34
    for sx in (-1, 1):
        for sz in (-1, 1):
            px, pz = sx * (W / 2 - .28), sz * (D / 2 - .28)
            m.box(STONE, (px, y0 + .12, pz), (.40, .26, .40), bev=.04)
            m.box(DARK, (px, y0 + H / 2, pz), (.24, H, .24), bev=.03)
    for sx in (-1, 1):
        m.beam(DARK, (sx * (W / 2 - .28), y0 + H - .12, -D / 2 + .28), (sx * (W / 2 - .28), y0 + H - .12, D / 2 - .28), .20, .22)
    for sz in (-1, 1):
        m.beam(DARK, (-W / 2 + .28, y0 + H - .12, sz * (D / 2 - .28)), (W / 2 - .28, y0 + H - .12, sz * (D / 2 - .28)), .20, .22)
    # Stone hearth at back (+Z) with glowing coal bed and chimney hood
    m.box("Env_Masonry", (0, y0 + .55, 1.05), (2.4, 1.15, 1.15), bev=.04, uv=.42)
    m.box(STONE, (0, y0 + 1.16, 1.05), (2.55, .14, 1.28), bev=.03)
    m.box("Env_Glow", (0, y0 + 1.25, .95), (1.35, .16, .68), bev=.03)
    m.box("Env_Masonry", (0, y0 + 2.35, 1.25), (1.8, 2.0, .85), bev=.04, uv=.42)
    # Tree-stump block + steel anvil in center-front
    m.lathe("Env_Bark", [(.34, y0), (.30, y0 + .14), (.29, y0 + .58)], 12, (-.45, 0, -.35))
    m.lathe(NAT, [(.29, y0 + .58), (0, y0 + .585)], 12, (-.45, 0, -.35))
    m.box("Env_Steel", (-.45, y0 + .70, -.35), (.38, .22, .26), bev=.02)
    m.box("Env_Steel", (-.45, y0 + .90, -.35), (.62, .20, .30), bev=.03)
    m.box("Env_Steel", (-.02, y0 + .92, -.35), (.34, .12, .16), bev=.025)
    # Quenching barrel
    m.lathe(NAT, [(.30, y0), (.36, y0 + .22), (.38, y0 + .46), (.34, y0 + .72), (.30, y0 + .72), (.30, y0 + .64), (0, y0 + .64)], 14, (1.15, 0, -.35), sharp=(3, 4))
    m.lathe(DARK, [(.37, y0 + .24), (.39, y0 + .25), (.39, y0 + .30), (.37, y0 + .31)], 14, (1.15, 0, -.35))
    # Side rack of forged steel blades
    for sz in (-.6, .6):
        m.box(DARK, (-1.85, y0 + .72, sz), (.10, 1.45, .10), bev=.015)
    for yy in (.55, 1.15):
        m.box(RED, (-1.85, y0 + yy, 0), (.09, .08, 1.35), bev=.015)
    for i, z in enumerate((-.35, 0, .35)):
        m.box("Env_Steel", (-1.80, y0 + 1.05 + .08 * i, z), (.04, 1.05, .09), rotY(8), bev=.01)
    # Overhanging tiled hip roof
    ey = y0 + H + .22
    soffit(m, W + 2.0, D + 2.0, W - .2, D - .2, ey, up=.40)
    hip_roof(m, "Env_Roof", W + 2.0, D + 2.0, 2.2, .18, ey, 1.65, up=.42, rows=8)
    m.extrude(TRIM, [A(x, ey + 1.75, 0) for x in np.linspace(-1.25, 1.25, 9)], [(-.14, -.13), (.14, -.13), (.12, .13), (0, .18), (-.12, .13)])
    for sx in (-1, 1):
        lantern(m, (sx * (W / 2 - .1), ey + .08, -D / 2 - .4), .75)
    m.export()

def town_well():
    """Octagonal stone town well with twin timber posts, rope windlass, bucket & pitched tiled roof."""
    m = Module("Town_Well", 134)
    m.box(STONE, (0, .06, 0), (2.7, .14, 2.7), bev=.04, uv=.45)
    m.lathe("Env_Masonry", [(.95, .10), (1.15, .10), (1.15, .86), (.92, .86), (.92, .45), (0, .45)], 8, flat=True, sharp=(1, 2, 3), uv=.55)
    m.lathe(STONE, [(.88, .86), (1.24, .86), (1.24, .98), (.88, .98)], 8, flat=True, sharp=(1, 2, 3), uv=.7)
    # Dark cool water disc inside
    disc(m, "Env_Black", [.01, .89], 16, .62, lambda p: (p[0], p[2]), lambda r: .55)
    # Twin dark timber posts + crossbeam + windlass
    for sx in (-1, 1):
        m.box(DARK, (sx * 1.05, 1.72, 0), (.18, 1.85, .18), bev=.025)
    m.box(DARK, (0, 2.58, 0), (2.45, .18, .20), bev=.025)
    m.tube("Env_Rope", [A(-.95, 1.52, 0), A(.95, 1.52, 0)], [.065, .065], 10, uv=3)
    m.tube(NAT, [A(.95, 1.52, 0), A(1.22, 1.52, 0), A(1.22, 1.24, 0)], [.03, .03, .03], 6)
    m.tube("Env_Rope", [A(0, 1.52, 0), A(0, .96, 0)], [.018, .018], 6)
    m.lathe(NAT, [(.15, .92), (.19, 1.18), (.17, 1.18), (.14, .96), (0, .96)], 10, (0, 0, 0), sharp=(1, 2))
    # Small pitched tiled roof
    for sg in (-1, 1):
        n = 10; w = 3.1
        V, UV = [], []
        xs = [((i + f) / n * w - w / 2, bump(f) * .8, (i + f) / 4) for i in range(n) for f in TS] + [(w / 2, 0, n / 4)]
        for x, b, k in xs:
            for t in np.linspace(0, 1, 5):
                V.append((x, 2.52 + .85 * (t * .6 + .4 * t ** 2) + b, sg * 1.08 * (1 - t))); UV.append((k, t * .9))
        m.add("Env_Roof", V, [(i * 5 + j, i * 5 + 5 + j, i * 5 + 6 + j, i * 5 + j + 1) for i in range(len(xs) - 1) for j in range(4)],
              UV, None, [(.84 + .16 * v,) * 3 for _ in xs for v in np.linspace(0, 1, 5)], out=(0, 1, sg * .5))
    m.extrude(TRIM, [A(x, 3.44, 0) for x in np.linspace(-1.62, 1.62, 9)], [(-.11, -.09), (.11, -.09), (.09, .10), (0, .14), (-.09, .10)])
    m.export()

def chozuya():
    """4.2m x 3.2m North Shrine water purification pavilion with vermilion pillars, granite basin & bamboo dippers."""
    m = Module("Chozuya", 135)
    W, D = 4.2, 3.2
    m.box(STONE, (0, .14, 0), (W + .6, .30, D + .6), bev=.04, uv=.45)
    m.box(STONE, (0, .30, 0), (W + .2, .08, D + .2), bev=.03)
    y0 = .34
    for sx in (-1, 1):
        for sz in (-1, 1):
            px, pz = sx * 1.75, sz * 1.25
            m.lathe(STONE, [(.28, y0), (.28, y0 + .16), (.22, y0 + .24)], 10, (px, 0, pz), sharp=(1,))
            m.lathe(RED, [(.17, y0 + .22), (.15, y0 + 2.65)], 12, (px, 0, pz))
    for sx in (-1, 1):
        m.beam(RED, (sx * 1.75, y0 + 2.60, -1.25), (sx * 1.75, y0 + 2.60, 1.25), .16, .18)
    for sz in (-1, 1):
        m.beam(RED, (-1.75, y0 + 2.60, sz * 1.25), (1.75, y0 + 2.60, sz * 1.25), .16, .18)
    # Carved granite water basin + water surface + bamboo ladle bars
    m.box(STONE, (0, y0 + .42, 0), (1.75, .86, 1.05), bev=.05, uv=.6)
    m.quad("Env_Black", [(-.68, y0 + .86, -.34), (.68, y0 + .86, -.34), (.68, y0 + .86, .34), (-.68, y0 + .86, .34)], out=(0, 1, 0), col=(.45, .58, .66))
    for z in (-.22, .22):
        m.tube(NAT, [A(-.92, y0 + .90, z), A(.92, y0 + .90, z)], [.025, .025], 6)
    for x in (-.4, .1, .55):
        m.tube(NAT, [A(x, y0 + .94, -.45), A(x, y0 + .94, .42)], [.015, .015], 5)
        m.lathe(NAT, [(.055, y0 + .91), (.055, y0 + 1.00), (0, y0 + 1.00)], 8, (x, 0, -.38))
    ey = y0 + 2.86
    soffit(m, W + 1.6, D + 1.6, 3.6, 2.6, ey, up=.45)
    hip_roof(m, "Env_Roof", W + 1.6, D + 1.6, 1.4, .16, ey, 1.45, up=.48, rows=8)
    m.extrude(TRIM, [A(x, ey + 1.54, 0) for x in np.linspace(-.85, .85, 7)], [(-.13, -.12), (.13, -.12), (.11, .12), (0, .17), (-.11, .12)])
    for sx in (-1, 1):
        lantern(m, (sx * 1.45, ey + .04, -1.25), .68)
    m.export()

def signpost():
    """2.8m directional town wayfinding signpost with 3 angled arrow boards, rain cap & lantern."""
    m = Module("Signpost", 136)
    m.box(STONE, (0, .14, 0), (.52, .30, .52), bev=.04)
    m.box(DARK, (0, 1.40, 0), (.18, 2.55, .18), bev=.025)
    # 3 angled wooden directional arrows
    for (y, yaw, tip_mat) in ((2.12, 0, RED), (1.80, 90, GOLD), (1.48, 215, RED)):
        R = rotY(yaw)
        m.box(NAT, R @ A(.44, y, 0), (.82, .22, .05), R, bev=.012)
        m.box(tip_mat, R @ A(.90, y, 0), (.18, .18, .052), R @ np.array([[.707, -.707, 0], [.707, .707, 0], [0, 0, 1]]), bev=.008)
        m.box("Env_Black", R @ A(.42, y, -.03), (.52, .035, .008), R, bev=.002)
    # Miniature tiled cap
    for sg in (-1, 1):
        m.box("Env_Roof", (0, 2.74, sg * .18), (.68, .06, .42),
              np.array([[1, 0, 0], [0, cos(.42 * sg), -sin(.42 * sg)], [0, sin(.42 * sg), cos(.42 * sg)]]), bev=.01, uv=.8)
    m.box(TRIM, (0, 2.86, 0), (.72, .08, .10), bev=.015)
    m.beam(DARK, (0, 2.48, 0), (.42, 2.48, 0), .05, .05)
    lantern(m, (.42, 2.44, 0), .45)
    m.export()

def district_arch():
    """6.8m-wide walkable street gateway arch (5.4m clear opening) with noren curtains, tiled cap & lanterns."""
    m = Module("District_Arch", 137)
    for sx in (-1, 1):
        m.box(STONE, (sx * 3.1, .20, 0), (.86, .44, 1.35), bev=.05, uv=.5)
        for sz in (-.38, .38):
            m.lathe(RED, [(.20, .38), (.18, 4.05)], 12, (sx * 3.1, 0, sz))
            m.box(GOLD, (sx * 3.1, 1.05, sz), (.40, .10, .40), bev=.015)
        m.beam(DARK, (sx * 3.1, 3.05, -.38), (sx * 3.1, 3.05, .38), .14, .16)
    m.box(DARK, (0, 3.92, 0), (7.6, .30, 1.10), bev=.035)
    m.box(RED, (0, 4.22, 0), (7.2, .22, .92), bev=.03)
    # 4 fluttering noren cloth panels tucked high so players walk cleanly underneath (y=3.15..3.85)
    for i, x in enumerate((-2.0, -.68, .68, 2.0)):
        c = FLAGS[0] if i % 2 == 0 else FLAGS[2]
        m.add("Env_Cloth", [(x - .56, 3.82, -.28), (x + .56, 3.82, -.28), (x + .54, 3.16, -.30), (x - .54, 3.16, -.30)],
              [(0, 1, 2, 3)], [(0, 1), (.35, 1), (.35, .5), (0, .5)], None, c, [0, 0, .35, .35], out=(0, 0, -1))
    # Central dark-and-gold plaque
    m.box(DARK, (0, 4.40, -.48), (1.35, .54, .09), bev=.02)
    m.box(GOLD, (0, 4.40, -.52), (1.18, .38, .04), bev=.012)
    # Curved tiled roof cap
    n = 24; w = 8.4
    for sg in (-1, 1):
        V, UV = [], []
        xs = [((i + f) / n * w - w / 2, bump(f) * .85, (i + f) / 4) for i in range(n) for f in TS] + [(w / 2, 0, n / 4)]
        for x, b, k in xs:
            for t in np.linspace(0, 1, 5):
                V.append((x, 4.28 + .72 * (t * .55 + .45 * t ** 1.8) + b + .14 * abs(2 * x / w) ** 4, sg * 1.02 * (1 - t))); UV.append((k, t * .95))
        m.add("Env_Roof", V, [(i * 5 + j, i * 5 + 5 + j, i * 5 + 6 + j, i * 5 + j + 1) for i in range(len(xs) - 1) for j in range(4)],
              UV, None, [(.82 + .18 * v,) * 3 for _ in xs for v in np.linspace(0, 1, 5)], out=(0, 1, sg * .55))
    m.extrude(TRIM, [A(x * 4.3, 5.10 + .16 * abs(x) ** 3, 0) for x in np.linspace(-1, 1, 13)], [(-.13, -.11), (.13, -.11), (.11, .11), (0, .16), (-.11, .11)])
    for sx in (-1, 1):
        lantern(m, (sx * 2.75, 3.86, -.52), .80)
        lantern(m, (sx * 2.75, 3.86, .52), .80)
    m.export()

def handcart():
    """2.1m x 1.1m wooden merchant handcart with spoked wheels, shafts, crates, sacks & jars."""
    m = Module("Handcart", 138)
    # Two spoked timber wheels (radius 0.44m)
    R_w = np.array([[0, 1, 0], [1, 0, 0], [0, 0, 1]], float)
    for sx in (-1, 1):
        wx = sx * .62
        m.lathe(DARK, [(.40, -.04), (.45, -.04), (.45, .04), (.40, .04)], 16, (wx, .45, 0), R=R_w, sharp=(1, 2))
        m.lathe(NAT, [(.09, -.06), (.09, .06)], 10, (wx, .45, 0), R=R_w)
        for i in range(6):
            ang = i * pi / 3
            p1 = A(wx, .45 + .41 * sin(ang), .41 * cos(ang))
            m.beam(NAT, (wx, .45, 0), p1, .045, .045, bev=.008)
    # Axle, bed & slatted rails
    m.box(DARK, (0, .45, 0), (1.36, .09, .09), bev=.015)
    m.box(NAT, (0, .54, 0), (1.06, .09, 1.55), bev=.018)
    for sx in (-1, 1):
        m.box(DARK, (sx * .50, .78, 0), (.06, .42, 1.55), bev=.012)
        m.beam(DARK, (sx * .46, .52, -.75), (sx * .46, .16, -1.62), .07, .07)
    m.box(DARK, (0, .78, .75), (1.06, .42, .06), bev=.012)
    # Cargo: crates, burlap sacks & clay jars
    m.box(NAT, (-.16, .88, .32), (.58, .58, .58), rotY(8), bev=.018)
    sack(m, (.28, .74, -.20), 20, .85)
    sack(m, (-.15, .74, -.35), 95, .78)
    jar(m, .26, .59, .34, .92, (.76, .52, .38))
    m.export()

def cafe_table():
    """Outdoor dining cluster: wooden table with teapot/cups, 3 stools & octagonal crimson-and-cream sun parasol."""
    m = Module("Cafe_Table", 139)
    # Table
    m.box(NAT, (0, .72, 0), (1.28, .07, .86), bev=.02)
    m.box("Env_Cloth", (0, .76, 0), (.42, .02, .88), bev=.008, col=FLAGS[0])
    for sx in (-1, 1):
        for sz in (-1, 1):
            m.box(DARK, (sx * .50, .35, sz * .30), (.07, .70, .07), bev=.012)
    # Teapot & 3 cups
    jar(m, -.08, .77, .02, .72, (.55, .62, .62))
    for cx, cz in ((.22, .12), (.18, -.16), (-.32, -.12)):
        m.lathe(CLAY, [(.045, .76), (.055, .82), (.048, .82), (.04, .78), (0, .78)], 8, (cx, 0, cz))
    # 3 stools
    for sx, sz in ((-.72, -.25), (.72, .15), (.08, -.72)):
        m.lathe(NAT, [(.17, .39), (.20, .41), (.20, .46), (0, .46)], 12, (sx, 0, sz), sharp=(1, 2))
        for a in (.6, 2.2, 3.8, 5.4):
            m.beam(DARK, (sx + .12 * cos(a), .40, sz + .12 * sin(a)), (sx + .18 * cos(a), 0, sz + .18 * sin(a)), .04, .04)
    # Tall sun parasol
    m.lathe(DARK, [(.045, 0), (.038, 2.55)], 8, (.12, 0, .36))
    for i in range(8):
        a0, a1 = i * pi / 4, (i + 1) * pi / 4
        c = FLAGS[0] if i % 2 == 0 else FLAGS[3]
        p_top = A(.12, 2.66, .36)
        p0 = A(.12 + 1.48 * sin(a0), 2.18, .36 + 1.48 * cos(a0))
        p1 = A(.12 + 1.48 * sin(a1), 2.18, .36 + 1.48 * cos(a1))
        m.add("Env_Cloth", [p_top, p0, p1], [(0, 1, 2)], [(.15, .95), (0, .2), (.3, .2)], None, c, [0, .22, .22], out=(0, 1, 0))
    m.lathe(GOLD, [(.05, 2.64), (.09, 2.70), (0, 2.78)], 8, (.12, 0, .36))
    m.export()

# ---------- stylized cel-shaded townsfolk (ALL facing +Z so LookRotation(dir) points forward) ----------
def _npc_base(m, coat_col, trim_col, sash_col, pants_col, hat_kind="kasa"):
    # Boots/sandals + legs
    for sx in (-1, 1):
        m.box(DARK, (sx * .11, .05, .03), (.11, .10, .22), bev=.02)
        m.lathe("Env_Cloth", [(.085, .08), (.095, .38), (.105, .72)], 8, (sx * .11, 0, 0), col=pants_col)
    # Flared kimono skirt / lower coat
    m.lathe("Env_Cloth", [(.27, .32), (.24, .68), (.19, .92)], 10, (0, 0, 0), col=coat_col)
    # Torso + obi sash
    m.lathe("Env_Cloth", [(.18, .88), (.22, 1.15), (.20, 1.38)], 10, (0, 0, 0), col=coat_col)
    m.lathe("Env_Cloth", [(.205, .86), (.21, .98), (.20, 1.00)], 10, (0, 0, 0), col=sash_col)
    # Collar accent facing +Z
    m.box("Env_Cloth", (0, 1.30, .15), (.16, .18, .08), bev=.015, col=trim_col)
    # Arms & hands
    for sx in (-1, 1):
        m.lathe("Env_Cloth", [(.085, 1.02), (.075, 1.24), (.065, 1.35)], 8, (sx * .23, 0, .02), col=coat_col)
        m.lathe("Hero_Skin", [(.045, .94), (.052, 1.01), (.042, 1.04)], 8, (sx * .23, 0, .04))
    # Neck + Head
    m.lathe("Hero_Skin", [(.065, 1.36), (.065, 1.44)], 8)
    m.lathe("Hero_Skin", [(.02, 1.43), (.115, 1.48), (.125, 1.56), (.11, 1.66), (.02, 1.70)], 12)
    # Simple dark hair cap on back/top
    m.lathe("Env_Black", [(.118, 1.50), (.132, 1.59), (.116, 1.68), (.02, 1.72)], 12, (0, 0, -.02))
    if hat_kind == "kasa":
        m.lathe("Env_Straw", [(.42, 1.61), (.28, 1.70), (.12, 1.78), (0, 1.82)], 14, uv=2, col=(.95, .86, .66))
    elif hat_kind == "bun":
        m.lathe("Env_Black", [(.04, 1.69), (.075, 1.74), (.06, 1.80), (0, 1.82)], 10, (0, 0, -.07))
    elif hat_kind == "band":
        m.lathe("Env_Cloth", [(.128, 1.61), (.130, 1.66)], 12, col=trim_col)
    elif hat_kind == "jingasa":
        m.lathe("Env_Black", [(.36, 1.60), (.24, 1.70), (.10, 1.76), (0, 1.79)], 12)
        m.box(GOLD, (0, 1.67, .24), (.08, .08, .03), bev=.006)

def npc_stroller_a():
    """Teal/cream villager in woven straw kasa hat, facing +Z."""
    m = Module("NPC_Stroller_A", 141)
    _npc_base(m, (.22, .44, .46), (.92, .86, .74), (.62, .22, .18), (.24, .24, .30), hat_kind="kasa")
    m.export()

def npc_stroller_b():
    """Crimson/ochre traveler with hair bun, shoulder pack & glowing hand lantern, facing +Z."""
    m = Module("NPC_Stroller_B", 142)
    _npc_base(m, (.58, .20, .18), (.88, .68, .36), (.22, .28, .36), (.26, .22, .22), hat_kind="bun")
    # Wooden backpack
    m.box(NAT, (0, 1.15, -.24), (.30, .42, .18), bev=.025)
    # Small glowing hand lantern held in right hand (+X, +Z)
    m.beam(DARK, (.23, .98, .05), (.32, 1.02, .24), .025, .025)
    lantern(m, (.32, 1.00, .24), .38)
    m.export()

def npc_merchant():
    """Friendly indigo/cream shopkeeper with burlap apron & headband, facing +Z."""
    m = Module("NPC_Merchant", 143)
    _npc_base(m, (.20, .29, .42), (.92, .86, .74), (.74, .54, .24), (.22, .22, .26), hat_kind="band")
    # Burlap front apron
    m.box("Env_Burlap", (0, .74, .18), (.34, .64, .06), bev=.015)
    m.export()

def npc_guard():
    """Town & dojo sentry in navy/crimson lacquered armor, jingasa hat & upright naginata, facing +Z."""
    m = Module("NPC_Guard", 144)
    _npc_base(m, (.16, .19, .28), (.68, .18, .16), (.72, .52, .20), (.18, .18, .24), hat_kind="jingasa")
    # Shoulder pauldrons (sode)
    for sx in (-1, 1):
        m.box("Env_Black", (sx * .26, 1.32, 0), (.14, .22, .24), bev=.02)
        m.box(GOLD, (sx * .27, 1.24, 0), (.14, .04, .25), bev=.008)
    # Upright naginata/spear in right hand (+X)
    m.tube(DARK, [A(.30, .02, .10), A(.30, 1.98, .10)], [.028, .024], 7)
    m.box("Env_Steel", (.30, 2.26, .12), (.04, .58, .09), bev=.008)
    m.box(GOLD, (.30, 1.96, .10), (.07, .06, .09), bev=.01)
    m.export()

def low_wall():
    """6m-long low mossy garden & terrace wall with miniature tiled coping."""
    m = Module("Low_Wall", 109)
    L = 6.0
    m.box("Env_Masonry", (0, .38, 0), (L, .82, .56), bev=.04, uv=.45)
    m.box(STONE, (0, .82, 0), (L + .06, .12, .62), bev=.025)
    m.box("Env_Plaster", (0, 1.12, 0), (L, .52, .44), bev=.01, uv=.5, col=(.95, .90, .90))
    for sx in (-1, 0, 1):
        m.box(RED, (sx * (L / 2 - .12), 1.05, 0), (.18, .66, .48), bev=.02)
    m.box(DARK, (0, 1.40, 0), (L + .12, .10, .54), bev=.02)
    for sg in (-1, 1):
        m.box("Env_Roof", (0, 1.54, sg * .24), (L + .24, .08, .54),
              np.array([[1, 0, 0], [0, cos(.35 * sg), -sin(.35 * sg)], [0, sin(.35 * sg), cos(.35 * sg)]]), bev=.015, uv=.8)
    m.box(TRIM, (0, 1.66, 0), (L + .26, .12, .14), bev=.02)
    m.export()

def street_flags():
    """Reusable 10m-wide overhead prayer-flag & lantern garland spanning a street."""
    m = Module("Street_Flags", 110); rng = m.rng
    a, b = A(-5.0, 4.8, 0), A(5.0, 4.8, 0); sag = .65
    n = 24; ts = np.linspace(0, 1, n + 1)
    P = [a + (b - a) * t - UP * sag * 4 * t * (1 - t) for t in ts]
    m.tube("Env_Black", P, [.014] * (n + 1), 4, cap=False)
    for i in range(1, 18):
        t = i / 18; p = a + (b - a) * t - UP * sag * 4 * t * (1 - t)
        if i in (5, 9, 13):
            lantern(m, p, .48); continue
        w, h = .16 + .03 * rng.random(), .34 + .1 * rng.random()
        c = A(*FLAGS[i % 4]) * (.85 + .3 * rng.random())
        pointed = i % 3 == 0
        lo = [p + A(w * (.08 if pointed else .92), -h, .02), p + A(-w * (.08 if pointed else .92), -h * .95, -.02)]
        m.add("Env_Cloth", [p + A(-w, 0, 0), p + A(w, 0, 0)] + lo, [(0, 1, 2, 3)],
              [(0, 1), (.2, 1), (.2, .6), (0, .6)], None, np.minimum(c, 1), [0, 0, .5, .5], out=(0, 0, -1))
    m.export()

def leaves_patch():
    """Reusable 14m-radius patch of fallen crimson maple leaves for plazas and maple groves."""
    m = Module("Fallen_Leaves_Patch", 111); rng = m.rng
    for i in range(260):
        p = polar(14.0 * math.sqrt(rng.random()), rng.random() * 360, .05)
        s = .11 + .08 * rng.random(); R = rotY(rng.random() * 360); t = rng.normal(size=4) * .03 + .02; k = rng.random()
        P = [p + R @ A(x * s, max(0, t[j]), z * s) for j, (x, z) in enumerate(((-1, -1), (1, -1), (1, 1), (-1, 1)))]
        m.add("Env_FallenLeaf", P, [(0, 1, 2, 3)], [(0, 0), (1, 0), (1, 1), (0, 1)], np.tile(UP, (4, 1)),
              A(.62, .5, .55) * (1 - k) + A(1, .95, .7) * k)
    m.export()

def backdrop_large():
    """Expanded karst mountain valley (r=108..360m) and painted clouds framing the Mondstadt-scale town."""
    m = Module("Backdrop_Mountains_Large", 121); S = 360
    rs = np.concatenate([[106, 114, 124, 136, 150, 166], np.linspace(182, 360, 42)])
    tb = [np.random.default_rng(140 + i).random((64, 64)) for i in range(6)]; rng = m.rng
    def noise(x, z, k):
        r = tb[k]; xi, zi = np.floor(x).astype(int), np.floor(z).astype(int); fx, fz = x - xi, z - zi
        fx, fz = fx * fx * (3 - 2 * fx), fz * fz * (3 - 2 * fz); g = lambda a, b: r[(zi + b) % 64, (xi + a) % 64]
        return (g(0, 0) * (1 - fx) + g(1, 0) * fx) * (1 - fz) + (g(0, 1) * (1 - fx) + g(1, 1) * fx) * fz
    peaks = []
    for g in range(14):
        a0 = g * 360 / 14 + 11 + rng.normal() * 4
        for i in range(5):
            r = 195 + 135 * rng.random()
            peaks.append((*polar(r, a0 + rng.normal() * 8)[[0, 2]], 18 + 18 * rng.random(), (22 + 34 * rng.random()) * (.55 + r / 360)))
    th = np.arange(S) / S * 2 * pi; Rg, Tg = np.meshgrid(rs, th, indexing='ij'); X, Z = Rg * np.sin(Tg), Rg * np.cos(Tg)
    wx = X + 9 * (noise(X / 14, Z / 14, 1) - .5); wz = Z + 9 * (noise(X / 14 + 7, Z / 14, 2) - .5)
    Y = -.18 + 11.0 * np.clip((Rg - 118) / 70, 0, 1) ** 1.4 * (.35 + noise(X / 24, Z / 24, 0)); T = np.zeros_like(Y)
    rough = .55 * np.abs(noise(X / 11, Z / 11, 4) - .5) + .35 * np.abs(noise(X / 5.0, Z / 5.0, 5) - .5)
    for px, pz, w, h in peaks:
        d = np.hypot(wx - px, wz - pz) / w * (.86 + 1.1 * rough)
        T = np.maximum(T, h * (.8 * np.clip(1 - d ** 1.7, 0, 1) ** .8 + .2 * np.clip(1 - d / 1.9, 0, 1)))
    q = T / 5.5 + 1.2 * noise(X / 18, Z / 18, 1); fr = q - np.floor(q)
    T = np.where(T > 3.0, T + 5.5 * .55 * (np.clip((fr - .25) / .5, 0, 1) - fr), T)
    Y = Y + T * (.86 + .28 * noise(X / 9, Z / 9, 3)); P = np.stack([X, Y, Z], -1)
    G = nrm(np.cross(np.gradient(P, axis=0), np.roll(P, -1, 1) - np.roll(P, 1, 1))); G[G[..., 1] < 0] *= -1; faces = {}
    for i in range(len(rs) - 1):
        for j in range(S):
            q = [(i, j), (i + 1, j), (i + 1, j + 1), (i, j + 1)]
            for t in ((0, 1, 2), (0, 2, 3)):
                tri = [q[k] for k in t]
                faces.setdefault("Env_Mountain" if np.mean([G[a, b % S][1] for a, b in tri]) < .64 and np.mean([P[a, b % S][1] for a, b in tri]) > 7 else "Env_Forest", []).append(tri)
    for mat, fs in faces.items():
        ids = {}; VV, NN, UU, FF = [], [], [], []
        for tri in fs:
            for a in tri:
                if a not in ids:
                    ids[a] = len(VV); p = P[a[0], a[1] % S]; VV.append(p); NN.append(G[a[0], a[1] % S])
                    UU.append((a[1] / S * 80, p[1] / 22) if mat == "Env_Mountain" else (p[0] / 14, p[2] / 14))
            FF.append(tuple(ids[a] for a in tri))
        m.add(mat, VV, FF, UU, np.array(NN))
    m.export()
    m = Module("Backdrop_Clouds_Large", 122)
    for i in range(18):
        a = i * 360 / 18 + m.rng.random() * 12; r = 320 + 45 * m.rng.random(); w = 115 + 65 * m.rng.random()
        c = polar(r, a, 88 + 48 * m.rng.random()); t = nrm(np.cross(UP, c)); f = 1 if m.rng.random() > .5 else -1; h = w * .5
        m.quad("Env_CloudA" if i % 2 else "Env_CloudB",
               [c - t * w * f / 2 - UP * h / 2, c + t * w * f / 2 - UP * h / 2, c + t * w * f / 2 + UP * h / 2, c - t * w * f / 2 + UP * h / 2],
               out=-c * A(1, 0, 1))
    m.export()

def machiya_tall():
    """Narrow 3-story merchant tower / inn (~10.2m tall) with shoji storefront, 2nd-floor balcony & mid-tier eaves. Front faces -Z."""
    m = Module("Machiya_Tall", 151)
    W, D, H1, H2, H3 = 6.6, 5.2, 2.95, 2.65, 2.45
    # Stone masonry plinth
    m.box("Env_Masonry", (0, .28, 0), (W + .5, .64, D + .5), bev=.04, uv=.45)
    m.box(STONE, (0, .62, 0), (W + .64, .12, D + .64), bev=.03)
    # Ground floor storefront
    y = .68
    m.box("Env_Plaster", (0, y + H1 / 2, 0), (W, H1, D), bev=.01, uv=.5, col=(.95, .90, .90))
    for sx in (-1, 1):
        for sz in (-1, 1):
            m.box(DARK, (sx * (W / 2 - .06), y + H1 / 2, sz * (D / 2 - .06)), (.22, H1, .22), bev=.02)
    m.quad("Env_Shoji", [(-W / 2 + .45, y + .14, -D / 2 - .04), (W / 2 - .45, y + .14, -D / 2 - .04),
                         (W / 2 - .45, y + H1 - .42, -D / 2 - .04), (-W / 2 + .45, y + H1 - .42, -D / 2 - .04)],
           ((0, 0), (2.5, 0), (2.5, 1), (0, 1)), out=(0, 0, -1))
    m.box(DARK, (0, y + H1 - .14, -D / 2 - .06), (W + .2, .22, .2), bev=.02)
    # Front pitched awning + noren curtains + 2 hanging lanterns
    aw_y = y + H1 - .04
    m.box(DARK, (0, aw_y - .20, -D / 2 - .70), (W + .55, .09, 1.42),
          np.array([[1, 0, 0], [0, cos(.28), -sin(.28)], [0, sin(.28), cos(.28)]]), bev=.02)
    m.box("Env_Roof", (0, aw_y - .13, -D / 2 - .70), (W + .65, .09, 1.50),
          np.array([[1, 0, 0], [0, cos(.28), -sin(.28)], [0, sin(.28), cos(.28)]]), bev=.02, uv=.7)
    for i in range(4):
        nx = -W / 2 + 1.2 + i * 1.4
        c = FLAGS[0] if i % 2 == 0 else FLAGS[2]
        m.add("Env_Cloth", [(nx - .52, aw_y - .38, -D / 2 - 1.30), (nx + .52, aw_y - .38, -D / 2 - 1.30),
                            (nx + .50, aw_y - 1.15, -D / 2 - 1.32), (nx - .50, aw_y - 1.15, -D / 2 - 1.32)],
              [(0, 1, 2, 3)], [(0, 1), (.3, 1), (.3, .6), (0, .6)], None, c, [0, 0, .35, .35], out=(0, 0, -1))
    for sx in (-1, 1):
        lantern(m, (sx * (W / 2 - .45), aw_y - .34, -D / 2 - 1.28), .62)

    # Second floor with projecting front balcony + red railing + mid-tier eave skirt
    y2 = y + H1
    m.box("Env_Plaster", (0, y2 + H2 / 2, 0), (W - .2, H2, D - .2), bev=.01, uv=.5, col=(.94, .89, .90))
    for side in range(4):
        R = rotY(side * 90); L, dep = (W - .2, D - .2) if side % 2 == 0 else (D - .2, W - .2)
        f = lambda xx, yy, zz=0: R @ A(xx, yy, -dep / 2 - zz)
        m.box(RED, f(0, y2 + H2 - .14, .05), (L + .14, .18, .15), R)
        m.box(DARK, f(0, y2 + .12, .05), (L + .14, .16, .15), R)
        for i in range(3):
            m.box(DARK, f(-L / 3 + i * L / 3, y2 + H2 / 2, .04), (.14, H2, .14), R)
        if side in (0, 2):
            m.quad("Env_Shoji", [f(-L * .34, y2 + .45, .05), f(L * .34, y2 + .45, .05),
                                 f(L * .34, y2 + H2 - .45, .05), f(-L * .34, y2 + H2 - .45, .05)],
                   ((0, 0), (2, 0), (2, 1), (0, 1)), out=R @ A(0, 0, -1))
            for xx in (-L * .34, 0, L * .34): m.box(DARK, f(xx, y2 + H2 * .50, .08), (.08, H2 - .9, .10), R)
    # Narrow projecting wooden balcony on -Z front
    m.box(DARK, (0, y2 + .06, -D / 2 - .36), (W + .1, .14, .88), bev=.02)
    for yy in (.38, .68): m.box(RED, (0, y2 + yy, -D / 2 - .74), (W + .05, .07, .07), bev=.015)
    for i in range(7):
        bx = -W / 2 + i * W / 6
        m.box(RED, (bx, y2 + .42, -D / 2 - .74), (.09, .72, .09), bev=.015)
        m.box(GOLD, (bx, y2 + .80, -D / 2 - .74), (.12, .06, .12), bev=.02)
    # Mid-tier eave skirt between floor 2 and floor 3
    ey2 = y2 + H2 + .12
    soffit(m, W + 1.8, D + 1.8, W - .2, D - .2, ey2, up=.32)
    hip_roof(m, "Env_Roof", W + 1.8, D + 1.8, 5.6, 4.6, ey2, .85, up=.35, rows=6)

    # Third floor stepped in to 5.4 x 4.4m with dramatic curved hip roof
    y3 = ey2 + .72
    W3, D3 = 5.4, 4.4
    m.box("Env_Plaster", (0, y3 + H3 / 2, 0), (W3, H3, D3), bev=.01, uv=.5, col=(.94, .89, .90))
    for side in range(4):
        R = rotY(side * 90); L, dep = (W3, D3) if side % 2 == 0 else (D3, W3)
        f = lambda xx, yy, zz=0: R @ A(xx, yy, -dep / 2 - zz)
        m.box(RED, f(0, y3 + H3 - .13, .05), (L + .12, .18, .14), R)
        m.box(DARK, f(0, y3 + .11, .05), (L + .12, .16, .14), R)
        for xx in (-L / 2 + .08, 0, L / 2 - .08):
            m.box(DARK, f(xx, y3 + H3 / 2, .03), (.14, H3, .14), R)
        m.quad("Env_Shoji", [f(-L * .30, y3 + .52, .05), f(L * .30, y3 + .52, .05),
                             f(L * .30, y3 + H3 - .48, .05), f(-L * .30, y3 + H3 - .48, .05)],
               ((0, 0), (1.5, 0), (1.5, 1), (0, 1)), out=R @ A(0, 0, -1))
    ey3 = y3 + H3 + .16
    soffit(m, W3 + 2.2, D3 + 2.1, W3, D3, ey3, up=.48)
    hip_roof(m, "Env_Roof", W3 + 2.2, D3 + 2.1, 2.2, .18, ey3, 1.95, up=.52, rows=9)
    hw = 1.25; P = [A(x, ey3 + 2.05 + .14 * abs(x / hw) ** 3, 0) for x in np.linspace(-hw, hw, 11)]
    m.extrude(TRIM, P, [(-.14, -.13), (.14, -.13), (.12, .13), (0, .19), (-.12, .13)])
    for sx in (-1, 1):
        lantern(m, (sx * (W3 / 2 + .78), ey3 + .06, -D3 / 2 - .72), .64)
    m.export()

def street_clutter_pack():
    """Compact 2.6m x 1.4m lived-in street-edge clutter vignette: crates, barrels, sacks, basket, jars, pot & broom."""
    m = Module("Street_Clutter_Pack", 152); rng = m.rng
    # Two stacked wooden crates
    m.box(NAT, (-.78, .32, .10), (.64, .64, .64), rotY(8), bev=.018, uv=1.1, col=(.84, .82, .80))
    m.box(NAT, (-.72, .86, .08), (.46, .46, .46), rotY(-18), bev=.015, uv=1.1, col=(.92, .88, .82))
    # Upright barrel + tilted barrel
    def _barrel(pos, k=1.0, R=None):
        R = np.eye(3) if R is None else R
        m.lathe(NAT, [(.25 * k, 0), (.31 * k, .20 * k), (.32 * k, .40 * k), (.30 * k, .60 * k), (.25 * k, .76 * k)], 12, pos, R=R, wrap=3)
        for y, r in ((.14, .29), (.38, .325), (.62, .29)):
            m.lathe(DARK, [(r * k, (y - .025) * k), ((r + .012) * k, y * k), (r * k, (y + .025) * k)], 12, pos, R=R)
    _barrel((.02, 0, -.12), .96)
    _barrel((.52, .24, -.28), .76, R=np.array([[1, 0, 0], [0, 0, -1], [0, 1, 0]], float) @ rotY(22))
    # Two tied burlap sacks
    sack(m, (.98, .15, .18), 68, .78)
    sack(m, (.62, .15, .36), 112, .72)
    # Straw basket + 3 ceramic jars + bucket
    m.lathe("Env_Straw", [(.17, 0), (.24, .14), (.25, .28), (.21, .28), (.19, .14), (0, .14)], 12, (-.12, 0, .42), sharp=(2, 3), uv=2)
    jar(m, (-.72, 1.09, .08), .80, (.56, .64, .62)) if False else None
    jar(m, -.64, 1.09, .06, .74, (.58, .65, .64))
    jar(m, -.18, .73, -.10, .68, (.78, .50, .38))
    jar(m, .28, 0, .34, .88, (.92, .86, .78))
    m.lathe(NAT, [(.13, 0), (.17, .26), (.15, .26), (.13, .05), (0, .05)], 10, (.92, 0, -.28), sharp=(1, 2))
    # Small potted shrub & leaning broom
    pot(m, 1.15, -.12, .56, 1)
    m.tube(NAT, [A(-1.18, .16, -.22), A(-1.04, 1.48, .18)], [.02, .016], 6)
    for dx in (-.05, 0, .05):
        m.beam("Env_Straw", (-1.18 + dx, .26, -.22), (-1.21 + dx * 1.4, .0, -.28), .028, .028, bev=.005)
    m.export()

def alley_clothesline():
    """7.6m-wide dense overhead street canopy (y=3.9..4.8m): criss-crossing ropes, hanging dyed cloth sheets & 4 lanterns."""
    m = Module("Alley_Clothesline", 153); rng = m.rng
    def span(z0, z1, y0, sag, cloths=True):
        a, b = A(-3.8, y0, z0), A(3.8, y0, z1)
        ts = np.linspace(0, 1, 21)
        P = [a + (b - a) * t - UP * sag * 4 * t * (1 - t) for t in ts]
        m.tube("Env_Black", P, [.015] * len(P), 4, cap=False)
        for i in range(1, 12):
            t = i / 12.0
            p = a + (b - a) * t - UP * sag * 4 * t * (1 - t)
            if i in (3, 9):
                lantern(m, p, .46)
                continue
            if not cloths or i % 2 == 0:
                continue
            w = .26 + .08 * rng.random()
            h = .58 + .28 * rng.random()
            c = A(*FLAGS[(i + int(abs(z0 * 3))) % 4]) * (.86 + .24 * rng.random())
            d = nrm((b - a) * A(1, 0, 1))
            m.add("Env_Cloth", [p - d * w, p + d * w, p + d * w * .92 - UP * h + A(0, 0, .04), p - d * w * .92 - UP * h - A(0, 0, .04)],
                  [(0, 1, 2, 3)], [(0, 1), (.32, 1), (.32, .5), (0, .5)], None, np.minimum(c, 1), [0, 0, .35, .35], out=(0, 0, -1))
    span(-.55, .55, 4.78, .55, cloths=True)
    span(.55, -.55, 4.62, .48, cloths=True)
    m.export()

def stone_planter_cluster():
    """2.8m x 1.5m low mossy stone corner planter with granite curb, lush green & flowering shrubs, boulders & grass tufts."""
    m = Module("Stone_Planter_Cluster", 154); rng = m.rng
    W, D, H = 2.8, 1.5, .48
    m.box("Env_Masonry", (0, H / 2 - .02, 0), (W, H, D), bev=.04, uv=.5)
    m.box(STONE, (0, H - .03, 0), (W + .12, .10, D + .12), bev=.03, uv=.6)
    m.quad("Env_Grass", [(-W / 2 + .18, H + .025, -D / 2 + .18), (W / 2 - .18, H + .025, -D / 2 + .18),
                         (W / 2 - .18, H + .025, D / 2 - .18), (-W / 2 + .18, H + .025, D / 2 - .18)],
           ((0, 0), (1.4, 0), (1.4, .8), (0, .8)), out=(0, 1, 0), col=(.84, .88, .76))
    for c, R in (((-.72, H + .32, .05), (.56, .42, .48)), ((.75, H + .30, -.06), (.52, .38, .45))):
        c = A(*c); m.puff("Env_Shrub", c, R, 22, c, ((1, 0),), (.34, .42, .46), (.95, 1, .8), .18, (.42, .62))
    cb = A(.04, H + .34, .08); m.puff("Env_Bloom", cb, (.44, .34, .40), 18, cb, ((1, 0),), (.46, .34, .44), (1, .92, .88), .16, (.36, .52))
    m.rock("Env_Rock", (-.28, H + .14, -.32), (.26, .18, .22), n=4)
    m.rock("Env_Rock", (.42, H + .12, .32), (.22, .16, .20), n=4)
    for _ in range(7):
        tuft(m, A(rng.uniform(-1.05, 1.05), H, rng.uniform(-.45, .45)), .20 + .12 * rng.random())
    m.export()

def _unit_house(m, pos, W, D, floors, yaw=0, awning=False, balcony=False, porch=False):
    """Places a compact timber-and-plaster townhouse unit inside a composite city block. Front faces local -Z."""
    m.at(pos=pos, yaw=yaw)
    m.box("Env_Masonry", (0, .28, 0), (W + .16, .62, D + .16), bev=.03, uv=.45)
    m.box(STONE, (0, .60, 0), (W + .24, .10, D + .24), bev=.02)
    if porch:
        m.box(NAT, (0, .58, -D / 2 - .28), (W + .08, .10, .62), bev=.02)
    y = .64
    H1 = 2.85
    m.box("Env_Plaster", (0, y + H1 / 2, 0), (W, H1, D), bev=.01, uv=.5, col=(.95, .90, .89))
    for sx in (-1, 1):
        for sz in (-1, 1):
            m.box(DARK, (sx * (W / 2 - .06), y + H1 / 2, sz * (D / 2 - .06)), (.20, H1, .20), bev=.02)
    m.quad("Env_Shoji", [(-W / 2 + .42, y + .14, -D / 2 - .04), (W / 2 - .42, y + .14, -D / 2 - .04),
                         (W / 2 - .42, y + H1 - .42, -D / 2 - .04), (-W / 2 + .42, y + H1 - .42, -D / 2 - .04)],
           ((0, 0), (2.2, 0), (2.2, 1), (0, 1)), out=(0, 0, -1))
    m.box(DARK, (0, y + H1 - .14, -D / 2 - .05), (W + .12, .20, .18), bev=.02)
    if awning:
        ay = y + H1 - .06
        m.box(DARK, (0, ay - .18, -D / 2 - .62), (W + .24, .08, 1.24),
              np.array([[1, 0, 0], [0, cos(.28), -sin(.28)], [0, sin(.28), cos(.28)]]), bev=.015)
        m.box("Env_Roof", (0, ay - .12, -D / 2 - .62), (W + .30, .08, 1.30),
              np.array([[1, 0, 0], [0, cos(.28), -sin(.28)], [0, sin(.28), cos(.28)]]), bev=.015, uv=.7)
        n_pan = max(3, int(W / 1.4))
        for i in range(n_pan):
            nx = -W / 2 + (i + .5) * W / n_pan
            c = FLAGS[0] if i % 2 == 0 else FLAGS[2]
            m.add("Env_Cloth", [(nx - .48, ay - .35, -D / 2 - 1.16), (nx + .48, ay - .35, -D / 2 - 1.16),
                                (nx + .46, ay - 1.05, -D / 2 - 1.18), (nx - .46, ay - 1.05, -D / 2 - 1.18)],
                  [(0, 1, 2, 3)], [(0, 1), (.32, 1), (.32, .55), (0, .55)], None, c, [0, 0, .32, .32], out=(0, 0, -1))
        lantern(m, (-W / 2 + .38, ay - .30, -D / 2 - 1.12), .55)
        lantern(m, (W / 2 - .38, ay - .30, -D / 2 - 1.12), .55)
    top_y = y + H1
    top_w, top_d = W, D
    if floors >= 2:
        H2 = 2.55
        m.box("Env_Plaster", (0, top_y + H2 / 2, 0), (W - .16, H2, D - .16), bev=.01, uv=.5, col=(.94, .89, .90))
        for side in (0, 2):
            R = rotY(side * 90)
            f = lambda xx, yy, zz=0: R @ A(xx, yy, -(D - .16) / 2 - zz)
            m.box(RED, f(0, top_y + H2 - .12, .04), (W + .04, .18, .14), R)
            m.quad("Env_Shoji", [f(-W * .34, top_y + .42, .05), f(W * .34, top_y + .42, .05),
                                 f(W * .34, top_y + H2 - .42, .05), f(-W * .34, top_y + H2 - .42, .05)],
                   ((0, 0), (2, 0), (2, 1), (0, 1)), out=R @ A(0, 0, -1))
            for xx in (-W * .34, 0, W * .34): m.box(DARK, f(xx, top_y + H2 * .50, .07), (.08, H2 - .84, .09), R)
        if balcony:
            m.box(DARK, (0, top_y + .06, -D / 2 - .32), (W - .1, .12, .74), bev=.015)
            for yy in (.36, .66): m.box(RED, (0, top_y + yy, -D / 2 - .64), (W - .15, .06, .06), bev=.012)
            for i in range(6):
                bx = -(W - .25) / 2 + i * (W - .25) / 5
                m.box(RED, (bx, top_y + .38, -D / 2 - .64), (.08, .66, .08), bev=.012)
                m.box(GOLD, (bx, top_y + .74, -D / 2 - .64), (.11, .05, .11), bev=.015)
        top_y += H2
        top_w, top_d = W - .16, D - .16
    if floors >= 3:
        ey2 = top_y + .08
        hip_roof(m, "Env_Roof", top_w + 1.3, top_d + 1.3, top_w - .6, top_d - .6, ey2, .72, up=.28, rows=5)
        top_y = ey2 + .60
        top_w, top_d = W - 1.0, D - 1.0
        H3 = 2.25
        m.box("Env_Plaster", (0, top_y + H3 / 2, 0), (top_w, H3, top_d), bev=.01, uv=.5, col=(.94, .89, .90))
        for side in (0, 2):
            R = rotY(side * 90)
            f = lambda xx, yy, zz=0: R @ A(xx, yy, -top_d / 2 - zz)
            m.box(RED, f(0, top_y + H3 - .12, .04), (top_w + .1, .16, .13), R)
            m.quad("Env_Shoji", [f(-top_w * .32, top_y + .44, .05), f(top_w * .32, top_y + .44, .05),
                                 f(top_w * .32, top_y + H3 - .40, .05), f(-top_w * .32, top_y + H3 - .40, .05)],
                   ((0, 0), (1.5, 0), (1.5, 1), (0, 1)), out=R @ A(0, 0, -1))
        top_y += H3
    ey = top_y + .14
    soffit(m, top_w + 1.5, top_d + 1.6, top_w, top_d, ey, up=.36)
    hip_roof(m, "Env_Roof", top_w + 1.5, top_d + 1.6, max(1.4, top_w * .38), .16, ey, 1.65 + .18 * floors, up=.38, rows=7)
    hw = max(.85, top_w * .22)
    m.extrude(TRIM, [A(x, ey + 1.74 + .18 * floors, 0) for x in np.linspace(-hw, hw, 7)], [(-.13, -.12), (.13, -.12), (.11, .12), (0, .17), (-.11, .12)])
    if floors >= 2:
        lantern(m, (-top_w / 2 - .45, ey + .04, -top_d / 2 - .45), .55)
        lantern(m, (top_w / 2 + .45, ey + .04, -top_d / 2 - .45), .55)
    m.at()

def _low_fence(m, p0, p1):
    """Low mossy tiled garden wall connecting p0 to p1."""
    a, b = A(*p0), A(*p1)
    d = b - a; L = float(np.linalg.norm(d)); mid = (a + b) / 2
    yaw = math.degrees(math.atan2(d[0], d[2])) + 90.0
    m.at(pos=mid, yaw=yaw)
    m.box("Env_Masonry", (0, .38, 0), (L, .80, .48), bev=.03, uv=.45)
    m.box(STONE, (0, .80, 0), (L + .05, .10, .54), bev=.02)
    m.box("Env_Plaster", (0, 1.08, 0), (L, .48, .38), bev=.01, uv=.5, col=(.95, .90, .90))
    m.box(DARK, (0, 1.34, 0), (L + .08, .09, .48), bev=.015)
    for sg in (-1, 1):
        m.box("Env_Roof", (0, 1.46, sg * .21), (L + .16, .07, .48),
              np.array([[1, 0, 0], [0, cos(.35 * sg), -sin(.35 * sg)], [0, sin(.35 * sg), cos(.35 * sg)]]), bev=.012, uv=.8)
    m.at()

def rowhouse_strip():
    """16.4m x 5.8m composite strip of 3 attached staggered townhouses (2-story shop, 3-story inn, 1.5-story house) + front clutter."""
    m = Module("Rowhouse_Strip", 161)
    _unit_house(m, (-5.4, 0, .1), 5.4, 5.2, 2, awning=True)
    _unit_house(m, (0.0, 0, 0.0), 5.6, 5.4, 3, awning=True, balcony=True)
    _unit_house(m, (5.4, 0, .2), 5.4, 5.0, 1, porch=True)
    # Built-in front-edge lived-in street clutter along z = -3.1m
    m.at()
    m.box(NAT, (-6.8, .30, -3.15), (.56, .60, .56), rotY(8), bev=.015)
    m.box(NAT, (-6.75, .78, -3.12), (.40, .38, .40), rotY(-14), bev=.012)
    m.lathe(NAT, [(.24, 0), (.29, .2), (.30, .42), (.25, .68)], 10, (-3.6, 0, -3.18))
    sack(m, (-2.85, .15, -3.12), 75, .76)
    jar(m, 2.75, 0, -3.10, .88, (.78, .50, .38))
    jar(m, 3.25, 0, -3.22, .72, (.56, .64, .62))
    pot(m, 6.5, -3.05, .62, 1)
    m.lathe("Env_Straw", [(.16, 0), (.22, .14), (.23, .26), (.18, .26), (.16, .14), (0, .14)], 10, (4.4, 0, -3.12), sharp=(2, 3), uv=2)
    m.export()

def corner_block():
    """13.4m x 13.4m L-shaped urban corner compound: 3-story inn, 2-story shop wing, side house, walled courtyard, well, clutter & clothesline."""
    m = Module("Corner_Block", 162)
    _unit_house(m, (-3.2, 0, 3.4), 6.2, 5.4, 3, yaw=0, awning=True, balcony=True)
    _unit_house(m, (-3.6, 0, -2.8), 5.2, 6.8, 2, yaw=270, awning=True)
    _unit_house(m, (3.2, 0, 3.6), 6.2, 4.8, 1, yaw=0, porch=True)
    # Enclosed SE private courtyard
    _low_fence(m, (-0.8, 0, -6.2), (6.2, 0, -6.2))
    _low_fence(m, (6.2, 0, -6.2), (6.2, 0, 1.4))
    # Courtyard props: stone basin, shrubs, lantern, firewood, barrels & overhead clothesline
    m.at()
    m.box(STONE, (2.6, .32, -2.6), (1.3, .64, 1.3), bev=.04, uv=.6)
    m.quad("Env_Black", [(2.12, .65, -3.08), (3.08, .65, -3.08), (3.08, .65, -2.12), (2.12, .65, -2.12)], out=(0, 1, 0), col=(.45, .58, .64))
    c_sh = A(4.6, .52, -4.4); m.puff("Env_Shrub", c_sh, (.95, .62, .95), 24, c_sh, ((1, 0),), (.34, .42, .45), (.96, 1, .82), .18, (.48, .72))
    c_bl = A(4.4, .48, -1.1); m.puff("Env_Bloom", c_bl, (.68, .48, .68), 18, c_bl, ((1, 0),), (.46, .34, .44), (1, .92, .88), .16, (.38, .58))
    m.box(NAT, (.4, .28, -4.8), (.58, .56, .58), rotY(12), bev=.015)
    m.lathe(NAT, [(.25, 0), (.30, .22), (.31, .44), (.25, .72)], 10, (1.15, 0, -4.9))
    # Overhead clothesline strung between wing & side house
    ts = np.linspace(0, 1, 13)
    P = [A(-.8, 4.1, -1.2) + A(4.4, .2, 3.2) * t - UP * .42 * 4 * t * (1 - t) for t in ts]
    m.tube("Env_Black", P, [.014] * len(P), 4, cap=False)
    for i in (2, 4, 6, 8, 10):
        p = P[i]; c = FLAGS[i % 4]
        m.add("Env_Cloth", [p + A(-.22, 0, 0), p + A(.22, 0, 0), p + A(.20, -.62, .03), p + A(-.20, -.62, -.03)],
              [(0, 1, 2, 3)], [(0, 1), (.32, 1), (.32, .5), (0, .5)], None, c, [0, 0, .3, .3], out=(0, 0, -1))
    m.export()

def garden_compound():
    """12.0m x 10.2m walled Kyoto courtyard residence: 2-story main house, gatehouse shed, walled garden court, parasol table & bench."""
    m = Module("Garden_Compound", 163)
    _unit_house(m, (0.0, 0, 2.4), 9.2, 4.6, 2, yaw=0, porch=True)
    _unit_house(m, (-3.6, 0, -2.8), 4.2, 3.4, 1, yaw=0)
    # Low tiled masonry perimeter walls enclosing the front-right garden court
    _low_fence(m, (-1.4, 0, -4.6), (5.6, 0, -4.6))
    _low_fence(m, (5.6, 0, -4.6), (5.6, 0, 0.2))
    # Inside garden court
    m.at()
    m.quad("Env_Grass", [(-1.0, .025, -4.2), (5.2, .025, -4.2), (5.2, .025, .0), (-1.0, .025, .0)], ((0, 0), (2.4, 0), (2.4, 1.6), (0, 1.6)), out=(0, 1, 0), col=(.84, .88, .76))
    cs = A(3.9, .54, -3.2); m.puff("Env_Shrub", cs, (1.05, .64, .88), 24, cs, ((1, 0),), (.34, .42, .45), (.95, 1, .82), .18, (.48, .72))
    cb = A(4.2, .52, -1.2); m.puff("Env_Bloom", cb, (.72, .48, .72), 18, cb, ((1, 0),), (.46, .34, .44), (1, .92, .88), .16, (.38, .58))
    m.rock("Env_Rock", (2.8, .22, -3.8), (.38, .24, .32), n=4)
    m.box(NAT, (1.1, .38, -.6), (1.7, .08, .44), bev=.02)
    for sx in (-.65, .65): m.box(DARK, (1.1 + sx, .18, -.6), (.10, .38, .36), bev=.015)
    # Mini parasol table
    m.box(NAT, (1.5, .70, -2.5), (1.1, .06, .8), bev=.02)
    for sx, sz in ((-.42, -.28), (.42, -.28), (-.42, .28), (.42, .28)): m.box(DARK, (1.5 + sx, .34, -2.5 + sz), (.06, .68, .06))
    m.lathe(DARK, [(.04, 0), (.035, 2.38)], 8, (1.6, 0, -2.2))
    for i in range(8):
        a0, a1 = i * pi / 4, (i + 1) * pi / 4
        c = FLAGS[0] if i % 2 == 0 else FLAGS[3]
        p_top = A(1.6, 2.50, -2.2)
        p0 = A(1.6 + 1.25 * sin(a0), 2.05, -2.2 + 1.25 * cos(a0))
        p1 = A(1.6 + 1.25 * sin(a1), 2.05, -2.2 + 1.25 * cos(a1))
        m.add("Env_Cloth", [p_top, p0, p1], [(0, 1, 2)], [(.15, .95), (0, .2), (.3, .2)], None, c, [0, .22, .22], out=(0, 1, 0))
    pot(m, -.8, -3.5, .72, 1)
    m.export()

def bazaar_canopy_row():
    """12.2m x 6.4m covered walkable market arcade: 3 booths on each side leaving a 2.6m-wide central aisle under draped shade canopies."""
    m = Module("Bazaar_Canopy_Row", 164); rng = m.rng
    for sg in (-1, 1):
        z_booth = sg * 2.15
        facing = 0 if sg > 0 else 180 # +Z row faces -Z into aisle; -Z row faces +Z into aisle
        R = rotY(facing)
        for bx in (-4.0, 0.0, 4.0):
            m.at(pos=(bx, 0, z_booth), yaw=facing)
            m.box(NAT, (0, .86, -.30), (3.5, .08, .86), bev=.018)
            m.box(DARK, (0, .42, -.30), (3.4, .82, .70), bev=.018)
            m.box(NAT, (0, 1.25, .68), (3.5, .05, .32), bev=.012)
            # Mix of produce baskets, cloth bolts & ceramic jars
            for k in range(3):
                px = -1.05 + k * 1.05
                if (int(abs(bx)) + k) % 2 == 0:
                    m.lathe("Env_Straw", [(.18, .90), (.24, 1.06), (.22, 1.12), (.18, .96), (0, .96)], 10, (px, 0, -.32), sharp=(2, 3), uv=2)
                else:
                    m.tube("Env_Cloth", [A(px, 1.00, -.52), A(px, 1.00, -.08)], [.09, .09], 8, col=FLAGS[(k + int(sg > 0)) % 4])
                jar(m, px, 1.28, .68, .75 + .25 * rng.random(), (A(.95, .90, .82), A(.55, .64, .62), A(.78, .50, .38))[k % 3])
            sack(m, (-1.25, .16, -.92), 82, .76)
        m.at()
        # Tall arcade timber posts along the outer & inner lines
        for px in (-5.9, -2.0, 2.0, 5.9):
            m.box(STONE, (px, .07, sg * 3.05), (.28, .15, .28), bev=.03)
            m.lathe(DARK, [(.065, .12), (.06, 3.65)], 8, (px, 0, sg * 3.05))
        m.beam(DARK, (-6.0, 3.62, sg * 3.05), (6.0, 3.62, sg * 3.05), .10, .12)
        m.beam(DARK, (-6.0, 3.10, sg * 1.35), (6.0, 3.10, sg * 1.35), .07, .09)
    # Overhead draped cloth arcade canopies + lanterns across the central 2.6m walkable aisle
    for band in range(12):
        x0 = -6.0 + band * 1.0
        x1 = x0 + 1.0
        c = FLAGS[(band) % 4]
        V = [(x0, 3.68, -3.15), (x1, 3.68, -3.15), (x1, 3.42, 0.0), (x0, 3.42, 0.0),
             (x1, 3.68, 3.15), (x0, 3.68, 3.15)]
        m.add("Env_Cloth", V, [(0, 1, 2, 3), (3, 2, 4, 5)], [(0, 0), (.3, 0), (.3, .5), (0, .5), (.3, 1), (0, 1)],
              None, c, [0, 0, .28, .28, 0, 0], out=(0, 1, 0))
    for lx in (-4.2, -1.4, 1.4, 4.2):
        lantern(m, (lx, 3.38, -.25 if int(abs(lx)) % 2 == 0 else .25), .56)
    m.export()

BUILD = {
    "floor": floor, "wall": wall, "torii": torii, "lantern": stone_lantern, "banner": banner, "props": props, "shrubs": shrubs, "leaves": leaves, "backdrop": backdrop,
    "pots": pots, "gate": side_gate, "strings": strings, "stall": stall, "clutter": clutter, "scatter": scatter,
    "tree_green": lambda: tree("Tree_Green", 47, planter=False, h=3.8, spread=3.0, leaf="Env_Shrub", cells=((1, 0),), dark=(.26, .30, .34), mid=(.72, .74, .58), top=(.26, .22, .08)),
    "maple_a": lambda: tree("Maple_A", 31), "maple_b": lambda: tree("Maple_B", 36), "maple_wild": lambda: tree("Maple_Wild", 44, planter=False, h=3.8, spread=3.0),
    "north": lambda: pagoda("Pagoda_North", "Env_Roof", [(7.8, 5.2), (6.0, 4.4), (4.4, 3.6)], 1.3, 3.75, 51, spire=True),
    "west": lambda: pagoda("Pavilion_West", "Env_Roof", [(7.2, 4.8), (5.2, 3.4)], 1.2, 3.5, 52),
    "east": lambda: pagoda("Dojo_East", "Env_Roof", [(6.9, 4.6), (4.9, 3.3)], 1.2, 3.6, 53),
    "south": lambda: pagoda("Teahouse_South", "Env_Roof", [(6.6, 4.4)], 1.0, 3.8, 54),
    "town_floor": town_floor, "machiya_shop": machiya_shop, "machiya_house": machiya_house, "shrine_hall": shrine_hall,
    "watchtower": watchtower, "town_gate": town_gate, "low_wall": low_wall, "town_wall": town_wall_segment, "street_flags": street_flags,
    "market_stall_a": market_stall_a, "market_stall_b": market_stall_b, "forge_stall": forge_stall,
    "town_well": town_well, "chozuya": chozuya, "signpost": signpost, "district_arch": district_arch,
    "handcart": handcart, "cafe_table": cafe_table,
    "machiya_tall": machiya_tall, "street_clutter_pack": street_clutter_pack,
    "alley_clothesline": alley_clothesline, "stone_planter_cluster": stone_planter_cluster,
    "rowhouse_strip": rowhouse_strip, "corner_block": corner_block,
    "garden_compound": garden_compound, "bazaar_canopy_row": bazaar_canopy_row,
    "npc_stroller_a": npc_stroller_a, "npc_stroller_b": npc_stroller_b, "npc_merchant": npc_merchant, "npc_guard": npc_guard,
    "leaves_patch": leaves_patch, "backdrop_large": backdrop_large,
}
if __name__ == "__main__":
  for key in (sys.argv[sys.argv.index("--") + 1:] if "--" in sys.argv else BUILD): BUILD[key]()
