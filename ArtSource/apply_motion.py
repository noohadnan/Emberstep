"""Puts generated or captured motion on the rigged hero, with moving cloth, and writes a clip for Unity.

  Blender -b <Hero_Rigged.blend> --python ArtSource/apply_motion.py -- <motion.npz | motion.bvh> [out.fbx] [--fps 30]

Reads Kimodo .npz (SOMA, 77 joints), ARDY .npz (SOMA, 30 joints; choose the ARDY-SOMA model, not Core or G1) and SOMA .bvh files.
The performer's own proportions are recovered from the file, so nothing about the source body is assumed.
Cloth chains (haori, sleeve, scarf, cords) are simulated here and baked to keys, so the clip needs no scripts to look right."""
import sys, os, numpy as np
sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
from soma import soma77
A = lambda *v: np.array(v, float); nrm = lambda v: v / (np.linalg.norm(v, axis=-1, keepdims=True) + 1e-12)
NAMES77 = [j for j, _ in soma77()]; PARENT = dict(soma77())
NAMES30 = [n for n in NAMES77 if "Hand" not in n and n not in ("HeadEnd", "LeftToeEnd", "RightToeEnd") or n in ("LeftHand", "RightHand", "LeftHandThumbEnd", "RightHandThumbEnd", "LeftHandMiddleEnd", "RightHandMiddleEnd")]
C = np.array([[1, 0, 0], [0, 0, -1], [0, 1, 0]], float)      # y-up, z-forward -> Blender

def arc(a, b):
    """Shortest rotation taking direction a to b (broadcasts)."""
    a, b = np.broadcast_arrays(nrm(a), nrm(b)); v = np.cross(a, b); c = np.maximum((a * b).sum(-1), -.99999); K = np.zeros(a.shape[:-1] + (3, 3)); K[..., 0, 1], K[..., 0, 2], K[..., 1, 0], K[..., 1, 2], K[..., 2, 0], K[..., 2, 1] = -v[..., 2], v[..., 1], v[..., 2], -v[..., 0], -v[..., 1], v[..., 0]
    return np.eye(3) + K + K @ K / (1 + c)[..., None, None]
def axis_frame(f, side): f = nrm(f); u = nrm(np.cross(f, side)); return np.stack([f, u, np.cross(f, u)], -1)
def euler(order, deg):
    M = np.broadcast_to(np.eye(3), deg.shape[:-1] + (3, 3))
    for i, ax in enumerate(order): r = np.radians(deg[..., i]); c, s = np.cos(r), np.sin(r); R = np.zeros(r.shape + (3, 3)); a = "XYZ".index(ax); b, d = (a + 1) % 3, (a + 2) % 3; R[..., a, a] = 1; R[..., b, b] = R[..., d, d] = c; R[..., b, d] = -s; R[..., d, b] = s; M = M @ R
    return M

# ---------- readers: -> names, rest offsets (m), global rotations [T,J,3,3], hips path [T,3], fps ----------
def read_npz(path, fps):
    D = np.load(path, allow_pickle=False); pick = lambda *k: next((np.asarray(D[q]) for q in k if q in D), None); G, X = pick("global_rot_mats", "global_rotations", "global_rots"), pick("posed_joints", "joints")
    if G is None or X is None: raise SystemExit(f"{path}: expected posed_joints and global_rot_mats, found {list(D.keys())}")
    if X.ndim == 4: G, X = G[0], X[0]      # a batch of samples: take the first
    names = {77: NAMES77, 30: NAMES30}.get(X.shape[1])
    if names is None: raise SystemExit(f"{path}: {X.shape[1]} joints. This rig takes SOMA motion (77 or 30 joints); pick a SOMA model when generating.")
    G, X = G.astype(float), X.astype(float); ix = {n: i for i, n in enumerate(names)}; off = {"Hips": np.zeros(3)}
    for n in names[1:]: p, i = ix[PARENT_IN(n, ix)], ix[n]; off[n] = np.median(np.einsum("tji,tj->ti", G[:, p], X[:, i] - X[:, p]), 0)
    f = pick("fps"); return names, off, G, X[:, 0], fps or (float(f) if f is not None else 30.)
def PARENT_IN(n, ix):
    p = PARENT[n]
    while p not in ix: p = PARENT[p]
    return p
def read_bvh(path, fps):
    L = open(path).read().split("\n"); names, off, chan, par, st, i, cur = [], {}, {}, {}, [], 0, None
    while "MOTION" not in L[i]:
        w = L[i].split(); i += 1
        if not w: continue
        if w[0] in ("ROOT", "JOINT"): cur = w[1]; names.append(cur); par[cur] = st[-1] if st else None
        elif w[0] == "End": cur = None
        elif w[0] == "{": st.append(cur)
        elif w[0] == "}": st.pop()
        elif w[0] == "OFFSET" and cur: off[cur] = np.array(w[1:4], float) * .01
        elif w[0] == "CHANNELS": chan[cur] = w[2:]
    n = int(L[i + 1].split()[1]); dt = float(L[i + 2].split()[-1]); M = np.array([l.split() for l in L[i + 3:i + 3 + n]], float); o = 0; G, X = {}, {}
    for j in names:
        c = chan[j]; m = M[:, o:o + len(c)]; o += len(c); r = [k for k, q in enumerate(c) if "rotation" in q]; R = euler([c[k][0] for k in r], m[:, r]); t = np.tile(off[j], (n, 1)); pos = [k for k, q in enumerate(c) if "position" in q]
        if pos: t = m[:, pos] * .01
        G[j], X[j] = (R, t) if par[j] is None else (G[par[j]] @ R, X[par[j]] + np.einsum("tij,j->ti" if t.ndim == 1 else "tij,tj->ti", G[par[j]], t))
    keep = [j for j in names if j in PARENT]
    if "Hips" not in keep or "LeftForeArm" not in keep: raise SystemExit(f"{path}: not a SOMA skeleton (joints: {names[:8]}...)")
    off["Hips"] = np.zeros(3); return keep, off, np.stack([G[j] for j in keep], 1), X["Hips"], fps or 1 / dt

# ---------- retarget ----------
def retarget(src, H):
    """H: hero joint positions at rest (Blender space). Returns {joint: [T,3,3] turn away from rest}, hips path [T,3], fps."""
    names, off, G, hips, fps = src; ix = {n: i for i, n in enumerate(names)}; S = {}
    for n in names: S[n] = off[n] if n == "Hips" else S[PARENT_IN(n, ix)] + off[n]
    left = nrm((S["LeftLeg"] - S["RightLeg"]) * A(1, 0, 1)); fwd = np.cross(left, A(0, 1, 0)); Y = np.stack([left, A(0, 1, 0), fwd], 0); K = C @ Y      # turns any facing into the hero's own
    S = {n: K @ p for n, p in S.items()}; T = len(G); al = {}; d = lambda P, a, b: P[b] - P[a]; I = np.eye(3)
    for n in NAMES77: al[n] = I if PARENT[n] is None else al[PARENT[n]] if "Hand" in n else I
    for s in ("Left", "Right"):
        for a, b, p in (("Arm", "ForeArm", None), ("ForeArm", "Hand", "Arm"), ("Leg", "Shin", None), ("Shin", "Foot", "Leg")): R0 = al[s + p] if p else I; al[s + a] = arc(R0 @ d(H, s + a, s + b), d(S, s + a, s + b)) @ R0
        h = s + "Hand"; al[h] = al[s + "ForeArm"]
        tips = (h + "MiddleEnd", h + "ThumbEnd")
        if all(t in S for t in tips): al[h] = axis_frame(d(S, h, tips[0]), d(S, h, tips[1])) @ axis_frame(d(H, h, tips[0]), d(H, h, tips[1])).T
        for f in ("Thumb", "Index", "Middle", "Ring", "Pinky"):
            for i in "1234":
                a = f"{h}{f}{i}"
                if a not in PARENT: continue
                b = next(q for q in NAMES77 if PARENT[q] == a); R0 = al[PARENT[a]]; al[a] = arc(R0 @ d(H, a, b), d(S, a, b)) @ R0 if a in S and b in S else R0
        fa, fb = d(H, s + "Foot", s + "ToeBase") * A(1, 1, 0), d(S, s + "Foot", s + "ToeBase") * A(1, 1, 0); al[s + "Foot"] = al[s + "ToeBase"] = arc(fa, fb)
    D = {}
    for n in NAMES77:
        if n in ix: D[n] = C @ (G[:, ix[n]] @ Y.T) @ C.T @ al[n]
        else: p = PARENT_IN(n, ix); q = PARENT[n]; D[n] = D[q]
    low = lambda P: min(P["LeftToeBase"][2], P["RightToeBase"][2]); k = (H["Hips"][2] - low(H)) / (S["Hips"][2] - low(S)); path = (hips @ C.T) * k; path[:, :2] -= path[0, :2]; print(f"performer hips {S['Hips'][2] - low(S):.3f} m above the toes, hero {H['Hips'][2] - low(H):.3f} m, {T} frames at {fps:g} fps"); return D, path, fps
def pose(D, path, H, parents):
    X = {"Hips": path}
    for n, p in parents: X[n] = path if p is None else X[p] + np.einsum("tij,j->ti", D[p], H[n] - H[p])
    return X
def ground(D, path, H):
    """Levels the clip on the floor: the lower foot rests at the hero's own sole height."""
    X = pose(D, path, H, soma77()); h = np.min([X[s + j][:, 2] - H[s + j][2] for s in ("Left", "Right") for j in ("Foot", "ToeBase")], 0); path = path.copy(); path[:, 2] -= np.percentile(h, 25); return path

# ---------- cloth ----------      (a simpler cloth than the game's ClothChains.cs, good enough for a baked clip)
FEEL = {"Haori": (5.8, .27, .80, .75), "Sleeve": (8.5, .36, .75, .75), "Scarf": (5.2, .28, .85, .95), "Cord": (9.0, .35, .80, .70)}      # spring (rad/s), damping ratio, how much it hangs with gravity rather than turning with the body, furthest swing (share of length)
BEND = .35      # neighbouring joints straighten each other, so cloth arcs instead of crumpling
CAPS = [(s + a, s + b, r) for s in ("Left", "Right") for a, b, r in (("Leg", "Shin", .105), ("Shin", "Foot", .075))] + [("Hips", "Spine2", .150), ("Spine2", "Neck1", .145)]
def cloth(D, X, H, E, fps):
    """Chains of points dragged by the body: they lag, swing, settle and stay outside the legs. E: {bone: (head, tail, parent)}."""
    chains = {}; [chains.setdefault(b.rsplit("_", 1)[0], []).append(b) for b in E]; T = len(X["Hips"]); sub = 4; dt = 1 / fps / sub; warm = int(fps); out = {}
    keys = sorted(chains); info = []
    for c in keys:
        B = sorted(chains[c]); par = E[B[0]][2]; R = np.array([E[b][0] for b in B] + [E[B[-1]][1]]); info.append((c, B, par, R, np.linalg.norm(np.diff(R, axis=0), axis=1), FEEL[c.split("_")[0]]))
    yaw = lambda M: (lambda a: np.array([[np.cos(a), -np.sin(a), 0], [np.sin(a), np.cos(a), 0], [0, 0, 1]]))(np.arctan2(M[1, 0] - M[0, 1], M[0, 0] + M[1, 1]))
    st = {}; rec = {c: np.zeros((T, len(i[3]), 3)) for c, i in zip(keys, info)}; skirt = [i for i in info if i[0].startswith("Haori")]; gaps = [np.linalg.norm(a[3] - b[3], axis=1) for a, b in zip(skirt, skirt[1:])]
    lerp = lambda q, f, a: q[f] if a >= 1 or f == 0 else q[f - 1] * (1 - a) + q[f] * a
    for f in range(-warm, T):
        g = max(f, 0)
        for s in range(sub):
            a = (s + 1) / sub if f > 0 else 1.; seg = [(lerp(X[p], g, a), lerp(X[q], g, a), r) for p, q, r in CAPS]
            for c, B, par, R, L, (w, z, hang, far) in info:
                M = lerp(D[par], g, a); u, _, v = np.linalg.svd(M); M = u @ v; o = lerp(X[par], g, a) if par in X else None; root = o + M @ (R[0] - H[par]); rel = (R - R[0]); goal = root + rel @ (hang * yaw(M) + (1 - hang) * M).T; n = len(R)
                if c not in st: st[c] = [goal.copy(), goal.copy()]
                x, old = st[c]; soft = np.linspace(1.25, .8, n)[:, None] * w; vel = (x - old) / dt; acc = soft ** 2 * (goal - x) - 2 * z * soft * vel; new = x + vel * dt + acc * dt * dt; new[0] = root; keep0 = root + M @ rel[1]; new[1] = new[1] * .55 + keep0 * .45      # the first joint is still held by the coat's waist
                reach = np.concatenate([[0], np.cumsum(L)])[:, None] * far; d = new - goal; l = np.linalg.norm(d, axis=1, keepdims=True); new = goal + d * np.minimum(1, reach / (l + 1e-9))
                st[c] = [new, x]
            for i, (p, q) in enumerate(zip(skirt, skirt[1:])):      # neighbouring panels are one cloth
                P, Q = st[p[0]][0], st[q[0]][0]; d = Q - P; l = np.linalg.norm(d, axis=1); want = np.clip(l, gaps[i] * .55, gaps[i] * 1.22); m = (d / (l[:, None] + 1e-9)) * ((l - want) * .5)[:, None]; m[0] = 0; P += m; Q -= m
            for c, B, par, R, L, feel in info:
                x = st[c][0]
                for _ in range(2):
                    for (p, q, r) in seg:
                        if c[:3] == "Sle": break
                        d = q - p; t = np.clip((x[1:] - p) @ d / (d @ d), 0, 1)[:, None]; v = x[1:] - p - t * d; l = np.linalg.norm(v, axis=1, keepdims=True); x[1:] += v / (l + 1e-9) * np.maximum(r + .018 - l, 0)
                    x[1:, 2] = np.maximum(x[1:, 2], .03)
                    straight = x[1:-1] + (x[1:-1] - x[:-2]) / L[:-1, None] * L[1:, None]; x[2:] += BEND * .5 * (straight - x[2:])
                    for k in range(1, len(x)): x[k] = x[k - 1] + nrm(x[k] - x[k - 1]) * L[k - 1]
        if f >= 0:
            for c in keys: rec[c][f] = st[c][0]
    for c, B, par, R, L, feel in info:
        for i, b in enumerate(B): r = np.einsum("tij,j->ti", D[par], R[i + 1] - R[i]); out[b] = arc(r, rec[c][:, i + 1] - rec[c][:, i]) @ D[par]
    return out

# ---------- Blender ----------
def rest(arm):
    M = {b.name: np.array(b.matrix_local) for b in arm.data.bones}; H = {n: m[:3, 3] for n, m in M.items()}; E = {b.name: (H[b.name], np.array(b.tail_local), b.parent.name) for b in arm.data.bones if b.name not in PARENT}; return M, H, E
def key(arm, D, path, M, H, fps, name):
    import bpy; from mathutils import Matrix
    sc = bpy.context.scene; sc.render.fps = round(fps); sc.frame_start, sc.frame_end = 1, len(path); arm.animation_data_clear(); arm.animation_data_create(); arm.animation_data.action = bpy.data.actions.new(name)
    for pb in arm.pose.bones:
        n = pb.name
        if n.endswith("End") or "Eye" in n or n == "Jaw": continue
        pb.rotation_mode = "QUATERNION"; p = pb.parent.name if pb.parent else None; Br = M[n][:3, :3]; Bp = M[p][:3, :3] if p else np.eye(3); basis = (Bp.T @ Br).T @ ((D[p] if p else np.broadcast_to(np.eye(3), D[n].shape)) @ Bp).transpose(0, 2, 1) @ (D[n] @ Br); last = None
        for f, R in enumerate(basis):
            q = Matrix(R.tolist()).to_quaternion()
            if last is not None and q.dot(last) < 0: q.negate()
            last = q; pb.rotation_quaternion = q; pb.keyframe_insert("rotation_quaternion", frame=f + 1)
            if p is None: pb.location = (Br.T @ (path[f] - M[n][:3, 3])).tolist(); pb.keyframe_insert("location", frame=f + 1)
def apply(arm, motion, fps=None, name=None):
    src = (read_bvh if motion.lower().endswith(".bvh") else read_npz)(motion, fps); M, H, E = rest(arm); D, path, fps = retarget(src, H); path = ground(D, path, H); X = pose(D, path, H, soma77()); D.update(cloth(D, X, H, E, fps)); key(arm, D, path, M, H, fps, name or os.path.splitext(os.path.basename(motion))[0]); return D, X, H
def export(objs, path, anim):
    import bpy; bpy.ops.object.select_all(action="DESELECT"); [o.select_set(True) for o in objs]; bpy.context.view_layer.objects.active = objs[0]
    bpy.ops.export_scene.fbx(filepath=path, use_selection=True, object_types={"ARMATURE", "MESH"}, mesh_smooth_type="OFF", colors_type="LINEAR", axis_forward="-Z", axis_up="Y", apply_scale_options="FBX_SCALE_ALL", add_leaf_bones=False, use_armature_deform_only=False, bake_anim=anim, bake_anim_use_all_actions=False, bake_anim_use_nla_strips=False, bake_anim_simplify_factor=0., path_mode="STRIP")
if __name__ == "__main__":
    import bpy; a = sys.argv[sys.argv.index("--") + 1:]; fps = float(a[a.index("--fps") + 1]) if "--fps" in a else None; motion = os.path.abspath(a[0]); out = os.path.abspath(a[1]) if len(a) > 1 and a[1].endswith(".fbx") else os.path.splitext(motion)[0] + ".fbx"
    arm = next(o for o in bpy.data.objects if o.type == "ARMATURE"); apply(arm, motion, fps); export([arm], out, True); print("clip written:", out)
