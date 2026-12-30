"""Keeps arms and weapons out of the body. Depth is measured against the hero's real mesh (base/human_body.npz), part by part, so it follows every pose."""
import os, numpy as np
from scipy.spatial import cKDTree
from scipy.ndimage import gaussian_filter1d, maximum_filter1d
from soma import soma77, GRIPS, LENGTH, BUTT
B = np.load(os.path.join(os.path.dirname(os.path.abspath(__file__)), "base/human_body.npz"), allow_pickle=False); P = B["P"].astype(float); F = B["F"]; NAMES = [str(n) for n in B["names"]]; J = {n: B["J"][i].astype(float) for i, n in enumerate(NAMES)}; PARENT = dict(soma77())
JOINTS = ["Hips", "Spine1", "Spine2", "Chest", "Neck1", "Neck2", "Head"] + [s + j for s in ("Left", "Right") for j in ("Shoulder", "Arm", "ForeArm", "Hand", "Leg", "Shin", "Foot", "ToeBase")]; IX = {n: i for i, n in enumerate(JOINTS)}
TORSO, HEAD, LEGS = ("Hips", "Spine1", "Spine2", "Chest"), ("Neck1", "Neck2", "Head"), ("LeftLeg", "RightLeg", "LeftShin", "RightShin")
def _parts():
    a, b, c, d = (P[F[:, i]] for i in range(4)); fn = np.cross(c - a, d - b); N = np.zeros_like(P); [np.add.at(N, F[:, i], fn) for i in range(4)]; N /= np.linalg.norm(N, axis=1, keepdims=True) + 1e-12
    if (N * (P - P.mean(0))).sum() < 0: N = -N
    def up(n):
        while n not in IX: n = PARENT[n]
        return n
    own = np.array([up(NAMES[i]) for i in B["W"].argmax(1)]); return {n: (cKDTree(P[own == n]), P[own == n], N[own == n]) for n in JOINTS if (own == n).any()}
PARTS = _parts(); unit = lambda v: v / np.maximum(np.linalg.norm(v, axis=-1, keepdims=True), 1e-9)
def rot(q, v): u = q[..., :3]; t = 2 * np.cross(u, v); return v + q[..., 3:] * t + np.cross(u, t)
def mul(a, b): return np.concatenate([a[..., 3:] * b[..., :3] + b[..., 3:] * a[..., :3] + np.cross(a[..., :3], b[..., :3]), a[..., 3:] * b[..., 3:] - (a[..., :3] * b[..., :3]).sum(-1, keepdims=True)], -1)
def about(axis, deg): h = np.radians(np.asarray(deg, float))[..., None] / 2; return np.concatenate([axis * np.sin(h), np.cos(h)], -1)
def arc(a, b): a, b = unit(a), unit(b); return unit(np.concatenate([np.cross(a, b), 1 + (a * b).sum(-1, keepdims=True)], -1))
def pose(q, hip):
    X = np.zeros(q.shape[:2] + (3,))
    for i, n in enumerate(JOINTS):
        if n == "Hips": X[:, i] = hip
        else: p = PARENT[n]; X[:, i] = X[:, IX[p]] + rot(q[:, IX[p]], np.broadcast_to(J[n] - J[p], hip.shape))
    return X
def inside(parts, q, X, pts, margin):
    """(depth [T,K], way out [T,K,3]): how far each point is under the skin plus margin; negative is clear."""
    T, K, _ = pts.shape; best = np.full((T, K), -1.); out = np.zeros((T, K, 3))
    for n in parts:
        if n not in PARTS: continue
        tree, V, N = PARTS[n]; i = IX[n]; L = rot((q[:, i] * [-1, -1, -1, 1])[:, None], pts - X[:, None, i]) + J[n]; dist, k = tree.query(L.reshape(-1, 3), distance_upper_bound=.30); ok = np.isfinite(dist); d = np.full(T * K, -1.); g = np.zeros((T * K, 3)); v = L.reshape(-1, 3)[ok] - V[k[ok]]; s = (v * N[k[ok]]).sum(1); lat = np.sqrt(np.maximum(dist[ok] ** 2 - s ** 2, 0)); d[ok] = np.where(lat < .035, margin - s, margin - dist[ok]); g[ok] = N[k[ok]]
        d, g = d.reshape(T, K), rot(q[:, None, i], g.reshape(T, K, 3)); w = d > best; best[w] = d[w]; out[w] = g[w]
    return best, out
def shaft(kind, at, up, n=72): h = np.linspace(BUTT[kind], LENGTH[kind], n); return at[:, None] + up[:, None] * h[None, :, None], h
def free_weapon(kind, q, hip, at, up, off=False, rounds=24, sigma=2.2, arms=False):
    """Slides and tilts the weapon, as little and as smoothly as it can, until no part of it runs through the body."""
    X = pose(q, hip); at, up = at.copy(), up.copy(); held = min(GRIPS[kind]) if kind != "tb" else 0; margin = .045 if kind == "gs" else .032
    for r in range(rounds):
        pts, h = shaft(kind, at, up); d, g = inside(TORSO + HEAD + LEGS, q, X, pts, margin)
        if arms: D, G = inside(('LeftArm', 'RightArm'), q, X, pts, margin * .7); w = D > d; d = np.where(w, D, d); g = np.where(w[..., None], G, g)      # the whole shaft: a pommel can run into the upper arm too
        k = d.argmax(1); worst = np.maximum(d[np.arange(len(k)), k], 0)
        if worst.max() < .004: break
        n = g[np.arange(len(k)), k]; n = unit(n - up * (n * up).sum(1, keepdims=True)); arm = h[k] - sum(GRIPS[kind]) / 2; tilt = np.clip(np.abs(arm) / .9, 0, .75)[:, None]      # hit near the hands: slide; hit far along the blade: tilt
        move = n * worst[:, None]; env = lambda v: gaussian_filter1d(v, sigma, axis=0, mode="nearest"); gain = 1.5; at += env(move * (1 - tilt)) * gain; pivot = at + up * (sum(GRIPS[kind]) / 2); new = unit(up + env(move * tilt / np.where(np.abs(arm) < .15, .15 * np.sign(arm + 1e-9), arm)[:, None]) * gain); at = pivot - new * (sum(GRIPS[kind]) / 2); up = new
    return at, up
def reach(q, X, s, wrist, swivel=None):
    """Two-bone arm to a wrist position, elbow on the side it was, turned round the arm by swivel degrees. Returns changed turns for (Arm, ForeArm)."""
    U, L, H = IX[s + "Arm"], IX[s + "ForeArm"], IX[s + "Hand"]; a, b = np.linalg.norm(J[s + "ForeArm"] - J[s + "Arm"]), np.linalg.norm(J[s + "Hand"] - J[s + "ForeArm"]); S, E, W = X[:, U], X[:, L], X[:, H]; v = wrist - S; D = np.linalg.norm(v, axis=1, keepdims=True); d = np.clip(D, abs(a - b) + .03, a + b - .002); dir_ = v / np.maximum(D, 1e-6); pole = rot(arc(W - S, v), E - S); pole = unit(pole - dir_ * (pole * dir_).sum(1, keepdims=True))
    if swivel is not None: pole = rot(about(dir_, swivel), pole)
    x = (a * a - b * b + d * d) / (2 * d); el = S + dir_ * x + pole * np.sqrt(np.maximum(a * a - x * x, 0)); q1 = mul(arc(E - S, el - S), q[:, U]); q2 = mul(arc(W - E, S + dir_ * d - el), q[:, L]); return unit(q1), unit(q2), el, S + dir_ * d
def free_arms(q, hip, wrists, margin=.047):
    """Puts each hand where it should be, then turns the elbow out until upper and lower arm clear the trunk, the legs and the other arm."""
    q = q.copy()
    for s, o in (("Left", "Right"), ("Right", "Left")):
        X = pose(q, hip); W = wrists[s] if wrists else X[:, IX[s + "Hand"]].copy(); knuckle = rot(q[:, IX[s + "Hand"]], np.broadcast_to(J[s + "HandMiddle2"] - J[s + "Hand"], W.shape))
        if not wrists:      # nothing to hold: the hand itself may move out
            for _ in range(10):
                pts = np.stack([W, W + knuckle], 1); d, g = inside(TORSO + LEGS, q, X, pts, margin); k = d.argmax(1); w = np.maximum(d[np.arange(len(k)), k], 0)
                if w.max() < .004: break
                W = W + gaussian_filter1d(g[np.arange(len(k)), k] * w[:, None], 2., axis=0, mode="nearest") * 1.4
        angles = np.arange(-70, 71, 10.); cost = []
        for a in angles:
            _, _, el, end = reach(q, X, s, W, np.full(len(q), a)); t = np.linspace(.25, 1, 6)[None, :, None]; pts = np.concatenate([el[:, None] * (1 - t) + end[:, None] * t, X[:, None, IX[s + "Arm"]] * .35 + el[:, None] * .65], 1); d, _ = inside(TORSO + HEAD + LEGS + (o + "ForeArm",), q, X, pts, margin); cost.append(np.maximum(d, 0).max(1) * 40 + (a / 70) ** 2 * .35)
        cost = np.array(cost).T; best = cost[0].copy(); back = []; pen = .9 * (np.abs(angles[:, None] - angles[None]) / 20) ** 2      # the smoothest way through
        for f in range(1, len(cost)): tot = best[:, None] + pen; back.append(tot.argmin(0)); best = tot.min(0) + cost[f]
        path = [int(best.argmin())]
        for b in back[::-1]: path.append(int(b[path[-1]]))
        sw = gaussian_filter1d(angles[path[::-1]], 2., mode="nearest"); q1, q2, _, _ = reach(q, X, s, W, sw); q[:, IX[s + "Arm"]], q[:, IX[s + "ForeArm"]] = q1, q2
    return q
def trouble(q, hip, weapons, kind):
    """What is still wrong, in metres: (deepest an arm or weapon sits in the body, furthest a hand falls short of its grip)"""
    X = pose(q, hip); deep = 0.; short = 0.
    for i, (at, up) in enumerate(weapons):
        pts, h = shaft(kind, at, up); deep = max(deep, inside(TORSO + HEAD + LEGS, q, X, pts, .01)[0].max()); deep = max(deep, inside(("LeftArm", "RightArm"), q, X, pts, .01)[0].max())
        for s in (("Left", "Right")[1 - i],) if kind == "tb" else ("Left", "Right"): g = GRIPS[kind][0 if s == "Right" or kind == "tb" else 1]; hand = X[:, IX[s + "Hand"]] + rot(q[:, IX[s + "Hand"]], np.broadcast_to((J[s + "HandMiddle2"] - J[s + "Hand"]) * .9, hip.shape)); short = max(short, np.linalg.norm(at + up * g - hand, axis=1).max() - .037)
    for s, o in (("Left", "Right"), ("Right", "Left")): a, b = X[:, None, IX[s + "ForeArm"]], X[:, None, IX[s + "Hand"]]; t = np.linspace(.2, 1, 7)[None, :, None]; deep = max(deep, inside(TORSO + HEAD + LEGS + (o + "ForeArm",), q, X, a * (1 - t) + b * t, .03)[0].max())
    return max(deep, 0.), max(short, 0.)
