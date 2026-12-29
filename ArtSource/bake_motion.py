"""Turns Kimodo's takes into the one small file the game plays: fitted to the hero's proportions, made in place, looped, and with the
weapon laid into the generated hands.

  ../Kimodo/venv/bin/python ArtSource/bake_motion.py ../Kimodo/takes [--report]

Writes Assets/Resources/Motion/moves.bytes (read by MotionLibrary.cs). Keeps the best takes of every move (two for attacks, so repeats differ)."""
import sys, os, glob, struct, numpy as np
HERE = os.path.dirname(os.path.abspath(__file__)); sys.path.insert(0, HERE)
from scipy.interpolate import CubicSpline
from soma import soma77, ATTACKS, STANCES, GRIPS, timing, held_at, stands_at, kind_of
import clearance as body
from apply_motion import read_npz, retarget, ground, pose, nrm
A = lambda *v: np.array(v, float); U = A([-1, 0, 0], [0, 0, 1], [0, -1, 0])      # Blender -> the game's hero space (x his right, y up, z ahead)
BODY = np.load(os.path.join(HERE, "base/human_body.npz"), allow_pickle=False); J = {str(n): BODY["J"][i].astype(float) for i, n in enumerate(BODY["names"])}; H = {n: U.T @ p for n, p in J.items()}
JOINTS = ["Hips", "Spine1", "Spine2", "Chest", "Neck1", "Neck2", "Head"] + [s + j for s in ("Left", "Right") for j in ("Shoulder", "Arm", "ForeArm", "Hand", "Leg", "Shin", "Foot", "ToeBase")]; PARENTS = dict(soma77())
SIDE = {"Left": -1., "Right": 1.}
def fist(s):
    w = J[s + "Hand"]; al = nrm(J[s + "HandMiddle2"] - w); ac = J[s + "HandIndex2"] - J[s + "HandPinky2"]; ac = nrm(ac - al * (ac @ al)); return al, ac, (J[s + "HandMiddle2"] - w) * .9 + np.cross(al, ac) * SIDE[s] * .036
FIST = {s: fist(s) for s in SIDE}

# ---------- small maths ----------
def quat(R):
    """[...,3,3] -> [...,4] xyzw, neighbours on the same side"""
    m = R; t = np.stack([m[..., 0, 0] - m[..., 1, 1] - m[..., 2, 2], m[..., 1, 1] - m[..., 0, 0] - m[..., 2, 2], m[..., 2, 2] - m[..., 0, 0] - m[..., 1, 1], m[..., 0, 0] + m[..., 1, 1] + m[..., 2, 2]], -1); K = np.zeros(R.shape[:-2] + (4, 4))
    for i in range(3): K[..., i, i] = t[..., i]
    K[..., 3, 3] = t[..., 3]; o = lambda i, j, v: (K.__setitem__((..., i, j), v), K.__setitem__((..., j, i), v)); o(0, 1, m[..., 0, 1] + m[..., 1, 0]); o(0, 2, m[..., 0, 2] + m[..., 2, 0]); o(1, 2, m[..., 1, 2] + m[..., 2, 1]); o(0, 3, m[..., 2, 1] - m[..., 1, 2]); o(1, 3, m[..., 0, 2] - m[..., 2, 0]); o(2, 3, m[..., 1, 0] - m[..., 0, 1])
    return same_side(np.linalg.eigh(K)[1][..., -1])
def same_side(q):
    q = q.copy()
    for i in range(1, len(q)): q[i] *= np.where((q[i] * q[i - 1]).sum(-1, keepdims=True) < 0, -1, 1)
    return q
def mix(a, b, w): b = b * np.where((a * b).sum(-1, keepdims=True) < 0, -1, 1); return nrm(a + (b - a) * w)
def turn(q, v): u = q[..., :3]; t = 2 * np.cross(u, v); return v + q[..., 3:] * t + np.cross(u, t)
def smooth(x, s):
    if s <= 0: return x
    r = int(3 * s + 1); k = np.exp(-.5 * (np.arange(-r, r + 1) / s) ** 2); k /= k.sum(); p = np.concatenate([np.repeat(x[:1], r, 0), x, np.repeat(x[-1:], r, 0)]); return np.stack([(p[i:i + 2 * r + 1] * k.reshape((-1,) + (1,) * (x.ndim - 1))).sum(0) for i in range(len(x))])
def sample(x, f):
    f = np.clip(np.asarray(f, float), 0, len(x) - 1); i = np.floor(f).astype(int); j = np.minimum(i + 1, len(x) - 1); w = (f - i).reshape((-1,) + (1,) * (x.ndim - 1)); return x[i] * (1 - w) + x[j] * w

class Take:
    """One Kimodo take on the hero's own bones: q [T,23,4] turns away from rest, hip [T,3], both in hero space."""
    def __init__(s, path):
        D, p, fps = retarget(read_npz(path, None), H); p = ground(D, p, H); s.path, s.fps, s.T = path, fps, len(p); s.q = quat(np.stack([U @ D[n] @ U.T for n in JOINTS], 1)); s.hip = p @ U.T
    def at(s):
        X = {}
        for i, n in enumerate(JOINTS):
            if n == "Hips": X[n] = s.hip; continue
            p = PARENTS[n]; X[n] = X[p] + turn(s.q[:, JOINTS.index(p)], np.broadcast_to(J[n] - J[p], (len(s.q), 3)))
        return X
    def fists(s, X):
        out = {}
        for k in SIDE: q = s.q[:, JOINTS.index(k + "Hand")]; al, ac, g = FIST[k]; out[k] = X[k + "Hand"] + turn(q, np.broadcast_to(g, (len(q), 3))), turn(q, np.broadcast_to(al, (len(q), 3))), turn(q, np.broadcast_to(ac, (len(q), 3)))
        return out
def clean(t):      # tiny jitter out, sharp cuts left alone
    t.q = nrm(smooth(t.q, .6)); t.hip = smooth(t.hip, .8); return t

# ---------- posture ----------
TALL = {"run": 9., "walk": 2., "strafe_left": 3., "strafe_right": 3., "walk_back": 0., "idle": -1., "jump": None, "roll": None, "down": None, "stagger": None, "hurt": None, "drink": None}      # how far he leans ahead, degrees; None: as generated
STACK = {"Hips": (0., .3), "Spine1": (4., .8), "Spine2": (3., .9), "Chest": (0., 1.), "Neck1": (-13., .5), "Neck2": (-7., .3), "Head": (2., 0.)}      # upright: each joint's pitch from the body scan's own slack stance, and its share of the lean
KNEES = {"walk": .022, "strafe_left": .014, "strafe_right": .014, "walk_back": .014}      # metres taller, so he does not creep on bent knees
def pitch(t, n): c = turn(t.q[:, JOINTS.index(n)], np.broadcast_to(A(0, 1, 0), (t.T, 3))); return np.degrees(np.arctan2(c[:, 2], c[:, 1]))
def straighten(t, name):
    """Stands him up: hips under the ribs instead of pushed ahead of them, head over the shoulders, shoulders back. Legs stay as they were."""
    if TALL.get(name, 0) is None: return t
    def bow(n, off): i = JOINTS.index(n); t.q[:, i] = same_side(nrm(body.mul(body.about(np.broadcast_to(A(1, 0, 0), (t.T, 3)), -off), t.q[:, i])))
    was = {n: pitch(t, n) for n in STACK}; armed = name in ATTACKS or name in STANCES; dodge = name.startswith("dodge")
    if name in ATTACKS or dodge:
        if dodge: chest = was["Chest"]
        else: want = np.array([stands_at(name, i / t.fps)[3] for i in range(t.T)]); over = smooth((was["Chest"] - want)[:, None], 3.)[:, 0]; chest = was["Chest"] - np.sign(over) * np.maximum(np.abs(over) - 4, 0) * .8
        goal = {"Chest": chest}
        for n in ("Spine1", "Spine2"): goal[n] = was[n] + smooth(np.clip(chest * STACK[n][1] + STACK[n][0] - was[n], 0, 25)[:, None], 3.)[:, 0] * .8      # never swaying back under a chest that leans ahead
        for n in ("Neck1", "Neck2", "Head"): up = STACK[n][0] + np.clip(chest, -20, 40) * STACK[n][1]; goal[n] = up + (was[n] - up) * (.45 if dodge else .22)      # the chin stays off the chest
    else:
        base = TALL.get(name, stands_at(name, 0)[3] if name in STANCES else 0); goal = {n: a + base * k + (was[n] - was[n].mean()) * .6 for n, (a, k) in STACK.items()}
    for n, g in goal.items(): bow(n, was[n] - g)
    if name in ATTACKS or name in STANCES:      # nor does the head drop onto a shoulder
        for n, k in (("Neck1", .5), ("Neck2", .65), ("Head", .75)): i = JOINTS.index(n); u = turn(t.q[:, i], np.broadcast_to(A(0, 1, 0), (t.T, 3))); t.q[:, i] = same_side(nrm(body.mul(body.about(np.broadcast_to(A(0, 0, 1), (t.T, 3)), np.degrees(np.arctan2(u[:, 0], u[:, 1])) * k), t.q[:, i])))
    if armed: [bow(s + j, was["Chest"] - goal["Chest"]) for s in SIDE for j in ("Arm", "ForeArm", "Hand")]
    for s in SIDE:      # shoulders: turn the collar bones back until the arms hang from the side of the chest, not from its front
        bow(s + "Shoulder", was["Chest"] - goal["Chest"]); X = t.at(); c = t.q[:, JOINTS.index("Chest")]; ahead = turn(c * [-1, -1, -1, 1], X[s + "Arm"] - X["Chest"])[:, 2] - .004; bone = np.linalg.norm(J[s + "Arm"] - J[s + "Shoulder"]); back = np.maximum(smooth(ahead[:, None], 2.)[:, 0] - (.02 if armed else 0), 0) * (.5 if armed else .9)
        i = JOINTS.index(s + "Shoulder"); t.q[:, i] = same_side(nrm(body.mul(body.about(turn(c, np.broadcast_to(A(0, 1, 0), (t.T, 3))), SIDE[s] * np.degrees(np.arcsin(np.clip(back / bone, 0, .45)))), t.q[:, i])))
    return t
def taller(q, h, con, rise):
    """Lifts the hips over feet that stay where they are, as far as a standing leg reaches."""
    X = body.pose(q, h); ix = body.IX; room = np.full(len(h), rise); up = A(0, 1, 0)
    for k, s in enumerate(SIDE):
        full = np.linalg.norm(J[s + "Shin"] - J[s + "Leg"]) + np.linalg.norm(J[s + "Foot"] - J[s + "Shin"]); d = X[:, ix[s + "Leg"]] - X[:, ix[s + "Foot"]]; flat = (d * d).sum(1) - d[:, 1] ** 2; most = np.sqrt(np.maximum((full * .992) ** 2 - flat, 0)) - d[:, 1]; room = np.minimum(room, np.where(con[:, k] > .3, np.maximum(most, 0), rise))
    room = smooth(np.concatenate([room] * 3)[:, None], 4.)[len(h):2 * len(h), 0]; g = h + up * room[:, None]; q = q.copy()
    for s in SIDE:
        a, b = np.linalg.norm(J[s + "Shin"] - J[s + "Leg"]), np.linalg.norm(J[s + "Foot"] - J[s + "Shin"]); H, K, W = (X[:, ix[s + n]] for n in ("Leg", "Shin", "Foot")); H2 = H + up * room[:, None]; v = W - H2; D = np.linalg.norm(v, axis=1, keepdims=True); d = np.minimum(D, (a + b) * .996); way = v / D; pole = turn(body.arc(W - H, v), K - H); pole = nrm(pole - way * (pole * way).sum(1, keepdims=True)); x = (a * a - b * b + d * d) / (2 * d); el = H2 + way * x + pole * np.sqrt(np.maximum(a * a - x * x, 0))
        for n, old, new in (("Leg", K - H, el - H2), ("Shin", W - K, H2 + way * d - el)): i = JOINTS.index(s + n); q[:, i] = nrm(body.mul(body.arc(old, new), q[:, i]))
    return same_side(q), g

# ---------- weapon ----------
def aimed(pitch, yaw):
    a, b = np.radians(pitch), np.radians(yaw); return A(np.sin(a) * np.sin(b), np.cos(a), np.sin(a) * np.cos(b))
def weapon(name, t, off=False, start=None):
    """Where the generated hands hold it: position and turn of the hilt per frame, and how far the fists strayed from the plan."""
    X = t.at(); F = t.fists(X); kind = kind_of(name); g = GRIPS[kind]; plan = [held_at(name, i / t.fps) for i in range(t.T)]; walk = np.array([stands_at(name, i / t.fps)[0] for i in range(t.T)]); two = kind != "tb"; pl = [p[1] if off else p[0] for p in plan]; m = A(-1, 1, 1) if off else A(1, 1, 1)
    want = np.array([aimed(p[1], p[2]) * m for p in pl]); spot = np.array([p[0] for p in pl]) * m + walk[:, None] * A(0, 0, 1)
    if two:
        line = F["Right"][0] - F["Left"][0]; up = nrm(nrm(line) * 1.5 + want); at = (F["Right"][0] - up * g[0] + F["Left"][0] - up * g[1]) / 2
    else: k = "Left" if off else "Right"; at = F[k][0]; up = nrm(want + .35 * F[k][2])
    up, at = nrm(smooth(up, .7)), smooth(at, .7); stray = np.linalg.norm(at - spot, axis=1)
    at, up = body.free_weapon(kind, t.q, t.hip, *(start or (at, up)), off, arms=start is not None)
    # The edge leads the cut; between cuts it settles where the knuckles point
    tip = at + up * .8; v = np.gradient(smooth(tip, 1.), axis=0) * t.fps; v -= up * (v * up).sum(1, keepdims=True); sp = np.linalg.norm(v, axis=1, keepdims=True); rest = F["Left" if off else "Right"][1]
    if kind == "gs":      # on the shoulder the blade lies flat
        s = np.arange(t.T) / t.fps; flat = np.ones(t.T) if name == "ready_gs" else np.maximum(np.clip(1.6 - s / .35, 0, 1), np.clip((s - timing(name)[2] + .5) / .4, 0, 1)) if name in ATTACKS else np.zeros(t.T); rest = rest * (1 - flat[:, None]) + A(1, 0, 0) * flat[:, None]
    rest = nrm(rest - up * (rest * up).sum(1, keepdims=True)); w = np.clip((sp - 2.5) / 4, 0, 1)
    if name not in ATTACKS or "stab" in ATTACKS[name][1]: w = w * 0
    e = np.zeros_like(up); peak = int(np.argmax(sp * (w > 0))); lead = v[peak] / (sp[peak] + 1e-9) if w.max() > 0 else rest[0]
    for i in range(len(up)): c = lead - up[i] * (lead @ up[i]) if w.max() > 0 else rest[i]; e[i] = nrm(rest[i] * (1 - w[i]) * .6 + nrm(c) * .4 + v[i] / (sp[i] + 1e-9) * w[i] * 1.5)
    e = smooth(e, 2.); e = nrm(e - up * (e * up).sum(1, keepdims=True)); R = np.stack([e, up, np.cross(e, up)], -1)      # every blade's edge is its +x side
    return at, up, quat(R), stray
def arm(name, t):
    """Lays the weapon(s) into the hands, clear of the body, then brings the arms to them. Returns the hilts and how far the plan was missed."""
    kind = kind_of(name); got = [None, None]
    for again in (False, True):      # the arms move with the weapon, so look twice
        got = [weapon(name, t, off, got[i][:2] if again else None) for i, off in enumerate((False, True) if kind == "tb" else (False,))]; grip(kind, t, got)
    deep, short = body.trouble(t.q, t.hip, [g[:2] for g in got], kind); t.trouble = f" inside {deep * 100:.0f} cm short {short * 100:.0f} cm"; return [(g[0], g[2]) for g in got], max(g[3].max() for g in got) * .5 + max(0, deep - .01) * 3 + short * 2
def grip(kind, t, got):
    wrists = {}
    for s in SIDE:
        at, up = got[1 if s == "Left" and kind == "tb" else 0][:2]; g = GRIPS[kind][0 if s == "Right" or kind == "tb" else 1]; wrists[s] = at + up * g - turn(t.q[:, JOINTS.index(s + "Hand")], np.broadcast_to(FIST[s][2], (t.T, 3)))
    t.q = body.free_arms(t.q, t.hip, wrists)

# ---------- shaping ----------
def loop(x, s, p, k, quats=False):
    a = x[s:s + p].copy(); w = (np.arange(k) / k).reshape((-1,) + (1,) * (x.ndim - 1)); a[:k] = mix(x[s + p:s + p + k], a[:k], w) if quats else x[s + p:s + p + k] * (1 - w) + a[:k] * w; return a
def planted(X, fps, still=None):
    """[T,2] 0..1: is each foot standing? still: the ground's speed under an in-place clip."""
    out = []
    for s in SIDE: b = X[s + "ToeBase"]; h = b[:, 1] - J[s + "ToeBase"][1]; v = np.linalg.norm(np.gradient(b, axis=0)[:, [0, 2]], axis=1) * fps; out.append(np.clip((.055 - h) / .03, 0, 1) * np.clip((1.0 - v) / .5, 0, 1))
    return smooth(np.stack(out, 1), .7)
PACE = {"walk": (.80, 1.25), "run": (.62, .88), "strafe_left": (.50, .95), "strafe_right": (.50, .95), "walk_back": (.50, .95)}      # seconds for one stride of each leg
def rounded(x, m, keep):
    """A closed loop rebuilt from its lowest harmonics: no seam and no corners anywhere, at m samples."""
    n = len(x); S = np.fft.rfft(x.reshape(n, -1), axis=0); k = np.arange(len(S)); S *= np.clip((keep + 1.5 - k) / 2, 0, 1)[:, None]; f = np.arange(m) / m; w = np.exp(2j * np.pi * np.outer(f, k)); w[:, 1:] *= 2
    if n % 2 == 0: w[:, -1] /= 2
    return (w @ S).real.reshape((m,) + x.shape[1:]) / n
def gait(t, name):
    X = t.at(); T, fps = t.T, t.fps; flat = A(1, 0, 1); f = np.concatenate([(X[n] - t.hip) for n in ("LeftFoot", "RightFoot", "LeftHand", "RightHand", "Chest")], 1); v = np.gradient(smooth(t.hip * flat, 2.), axis=0) * fps; way = (t.hip[-10] - t.hip[10]) * flat; d = nrm(way); pace = v @ d; best = None; lo, hi = PACE[name]
    for p in range(int(lo * fps), int(hi * fps) + 1):
        for s in range(8, T - p - 12):
            c = np.linalg.norm(f[s:s + 8] - f[s + p:s + p + 8], axis=1).mean() + .10 * pace[s:s + p].std() + .05 * max(0, 1 - pace[s:s + p].mean() / max(pace.max(), .1))
            if best is None or c < best[0]: best = (c, s, p)
    c, s, p = best; k = 6; step = (t.hip[s + p] - t.hip[s]) * flat / p; speed = np.linalg.norm(step) * fps; d = nrm(step); path = t.hip - np.outer(np.arange(T) - s, step); con = planted(X, fps); q, h, con = loop(t.q, s, p, k, True), loop(path, s, p, k), loop(con, s, p, k)
    keep = 6 if name == "run" else 5; m = int(round(p / fps * 60)); h = rounded(h, m, 3); h[:, [0, 2]] -= h[:, [0, 2]].mean(0); surge = np.abs(h @ d).max(); h -= np.outer(h @ d, d) * (1 - min(1, .025 / max(surge, 1e-6)))      # the game moves him evenly, so his hips do not surge ahead of it
    q = same_side(q); q = nrm(rounded(q, m, keep)); con = np.clip(rounded(con, m, 5), 0, 1); q, h = taller(q, h, con, KNEES[name]) if name in KNEES else (q, h); q = body.free_arms(np.concatenate([q] * 3), np.concatenate([h] * 3), None, .055)[m:2 * m]
    X = body.pose(q, h); lag = (X[:, body.IX["LeftFoot"]] - X[:, body.IX["RightFoot"]]) @ d; at = int(round(-np.angle(np.fft.rfft(lag)[1]) / (2 * np.pi) * m)) % m; roll = lambda x: np.roll(x, at, axis=0)      # every gait starts on the same foot
    low = min((X[:, body.IX[s_ + "ToeBase"], 1] - J[s_ + "ToeBase"][1]).min() for s_ in SIDE); h = h - A(0, min(low, 0) if name != "run" else low, 0); return dict(q=same_side(roll(q)), hip=roll(h), con=roll(con), fps=60., loop=1, a=0., b=1., speed=speed, dir=d, even=pace[s:s + p].std()), c
def still(t, name):
    held, t.miss = arm(name, t) if name in STANCES else ([], 0); k = int(.8 * t.fps); s = 6; p = t.T - s - k - 2; con = planted(t.at(), t.fps); h = t.hip.copy(); h[:, [0, 2]] -= h[:, [0, 2]].mean(0); r = dict(q=same_side(loop(t.q, s, p, k, True)), hip=loop(h, s, p, k), con=loop(con, s, p, k), fps=t.fps, loop=1, a=0., b=1.)
    if name in STANCES:
        mid = A(1, 0, 1) * t.hip.mean(0); r["w"] = [(loop(at - mid, s, p, k), same_side(loop(R, s, p, k, True))) for at, R in held]
    return r
def oneshot(t, name):
    X = t.at(); fps = t.fps; h = t.hip.copy(); low = np.minimum(*[X[s + "ToeBase"][:, 1] - J[s + "ToeBase"][1] for s in SIDE]); v = np.linalg.norm(np.gradient(smooth(h, 1.5), axis=0)[:, [0, 2]], axis=1) * fps; stand = h[0, 1]; a, b = 0, t.T - 1; con = planted(X, fps); walk = smooth(h * A(1, 0, 1), 4.)
    if name == "jump": air = np.where(low > .035)[0]; a, b = air[0], air[-1]; lift = np.interp(np.arange(t.T), [a - 1, b + 1], [h[max(a - 1, 0), 1], h[min(b + 1, t.T - 1), 1]]); up = np.maximum(h[:, 1] - lift, 0); up[:a] = up[b + 1:] = 0; h[:, 1] -= up
    elif name == "roll": d = np.where(h[:, 1] < .80 * stand)[0]; a, b = max(0, d[0] - 4), min(t.T - 1, d[-1] + 2)
    elif name.startswith("dodge"): k = int(np.argmax(v)); a = b = k; a = next((i for i in range(k, -1, -1) if v[i] < .22 * v[k]), 0); b = next((i for i in range(k, t.T) if v[i] < .25 * v[k]), t.T - 1)
    elif name in ("hurt", "down"): c = np.linalg.norm(np.gradient(smooth(X["Chest"], 1.), axis=0), axis=1) * fps; k = int(np.argmax(c[:int(.75 * t.T)])); a = next((i for i in range(k, -1, -1) if c[i] < .25 * c[k]), 0)
    if name != "down": h -= walk
    else: h -= walk[a]
    return dict(q=t.q, hip=h, con=con, fps=fps, loop=0, a=a / fps, b=b / fps, moved=(walk[b] - walk[a]))
def attack(t, name):
    walk = np.array([stands_at(name, i / t.fps)[0] for i in range(t.T)])[:, None] * A(0, 0, 1); held, stray = arm(name, t); up, cut = timing(name)[:2]
    return dict(q=t.q, hip=t.hip - walk, con=planted(t.at(), t.fps), fps=t.fps, loop=0, a=up, b=up + cut, w=[(at - walk, R) for at, R in held]), stray
def fine(c, fps=60.):
    """Curved in-betweens: the game reads straight lines between frames, so give it twice as many."""
    if c["fps"] >= fps: return c
    n = len(c["q"]); loop_ = c["loop"]; m = int(round(n * fps / c["fps"])) if loop_ else int(round((n - 1) * fps / c["fps"])) + 1; at = np.arange(m) * c["fps"] / fps
    def up(x, quats=False):
        if quats: x = same_side(x)
        if loop_:
            k = 6; y = np.concatenate([x[-k:], x, x[:k]]); y = same_side(y) if quats else y; out = CubicSpline(np.arange(-k, n + k), y)(at)
        else: out = CubicSpline(np.arange(n), x)(np.minimum(at, n - 1))
        return nrm(out) if quats else out
    c = dict(c, q=up(c["q"], True), hip=up(c["hip"]), con=np.clip(up(c["con"]), 0, 1), fps=fps)
    if c.get("w"): c["w"] = [(up(a), up(R, True)) for a, R in c["w"]]
    return c
def rough(t):
    """How unnatural: jerky hands, sliding planted feet, feet through the floor."""
    X = t.at(); con = planted(X, t.fps); hand = sum(np.linalg.norm(np.diff(X[s + "Hand"], n=3, axis=0), axis=1).max() for s in SIDE); slide = sum((np.linalg.norm(np.gradient(X[s + "ToeBase"], axis=0)[:, [0, 2]], axis=1) * con[:, i]).sum() for i, s in enumerate(SIDE)); sink = max(0, max((J[s + "ToeBase"][1] - X[s + "ToeBase"][:, 1]).max() for s in SIDE)); return hand, slide, sink
GAITS = ("walk", "run", "strafe_left", "strafe_right", "walk_back"); WAY = {"dodge_left": A(-1, 0, 0), "dodge_right": A(1, 0, 0), "dodge_back": A(0, 0, -1), "dodge_forward": A(0, 0, 1), "roll": A(0, 0, 1)}
def judge(name, f):
    t = straighten(clean(Take(f)), name); hand, slide, sink = rough(t); note = ""
    if name in GAITS: c, e = gait(t, name); X = t.at(); d = (X["LeftFoot"] - X["RightFoot"]) @ c["dir"]; wide = np.percentile(d, 97) - np.percentile(d, 3); score = e * 6 - wide; note = f"stride {wide:.2f} m cycle {len(c['q']) / c['fps']:.2f}s {c['speed']:.2f} m/s uneven {c['even']:.2f} seam {e:.3f}"
    elif name in ATTACKS: c, stray = attack(t, name); score = stray * 4 + hand * 2 + slide * .5 + sink * 4; note = f"miss {stray:.2f}{t.trouble}"
    elif name in STANCES or name in ("idle", "stagger", "ready"): c = still(t, name); tall = t.at()["Head"][:, 1].min() / J["Head"][1]; score = slide + hand * 3 + (1 - tall) * 5 * (name != "stagger") + t.miss * 3; note = f"tall {tall:.2f}{getattr(t, 'trouble', '')}"
    else:
        c = oneshot(t, name); m = c["moved"]; score = slide * .5 + hand + sink * 4; note = f"active {c['a']:.2f}-{c['b']:.2f}s moved {np.round(m, 2)}"
        if name in WAY: go = m @ WAY[name]; score += max(0, .7 * np.linalg.norm(m) - go) * 4 + (4 if go < .3 else 0)
        if name == "jump": score += abs(c["b"] - c["a"] - .5)
        if name == "down": score += max(0, t.hip[-1, 1] - .25) * 10
    return score, c, f"{note} hand {hand:.3f} slide {slide:.2f} sink {sink:.3f}"

def write(clips, path):
    b = bytearray(b"EMB1"); s = lambda x: b.extend(struct.pack("<B", len(x)) + x.encode()); b += struct.pack("<ii", len(JOINTS), len(clips)); [s(n) for n in JOINTS]
    for name, c in clips:
        n = len(c["q"]); s(name); w = c.get("w", []); b += struct.pack("<ifiifff", n, c["fps"], c["loop"], len(w), c["a"], c["b"], c.get("speed", 0)); b += np.round(np.clip(c["q"], -1, 1) * 32767).astype("<i2").tobytes() + c["hip"].astype("<f4").tobytes() + np.round(np.clip(c["con"], 0, 1) * 255).astype("u1").tobytes()
        for at, R in w: b += at.astype("<f4").tobytes() + np.round(R * 32767).astype("<i2").tobytes()
    os.makedirs(os.path.dirname(path), exist_ok=True); open(path, "wb").write(b); print(f"{len(clips)} clips, {len(b) / 1e3:.0f} KB -> {path}")
SKIP = {"ready"}; PICK = {"hurt": [0], "drink": [3], "kt_dash": [2, 1]}      # chosen by eye over the scores
def attempt(job):
    import io, contextlib
    try:
        with contextlib.redirect_stdout(io.StringIO()): return judge(*job)
    except Exception as e: return f"{job[1]}: unusable ({type(e).__name__}: {e})"
if __name__ == "__main__":
    from multiprocessing import Pool; folder = sys.argv[1]; names = sorted({os.path.basename(f)[:-4].rsplit("_", 1)[0] for f in glob.glob(folder + "/*.npz")} - SKIP); clips = []
    jobs = [(name, f) for name in names for f in sorted(glob.glob(f"{folder}/{name}_[0-9]*.npz"))]
    with Pool(4) as pool: done = dict(zip(jobs, pool.map(attempt, jobs, 1)))
    for name in names:
        got = []
        for (n, f), x in done.items():
            if n != name: continue
            if isinstance(x, str): print(x)
            else: got.append((x[0], int(f[:-4].rsplit("_", 1)[1]), x[1], x[2]))
        got.sort(key=lambda g: g[0]); keep = [g for i in PICK[name] for g in got if g[1] == i] if name in PICK else got[:2 if name in ATTACKS else 1]
        for g in got: print(f"{'*' if any(g is k for k in keep) else ' '} {name:14s} take {g[1]} score {g[0]:6.2f}  {g[3]}")
        clips += [(name, fine(k[2])) for k in keep]
    if "--report" not in sys.argv: write(clips, os.path.join(HERE, "../Assets/Resources/Motion/moves.bytes"))
