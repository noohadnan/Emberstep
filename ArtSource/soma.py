"""The skeleton and the attack choreography shared by the motion tools. Plain Python: no Blender needed."""
FINGERS = ("Index", "Middle", "Ring", "Pinky")
def soma77():
    """(joint, parent) in the order Kimodo stores them (kimodo/skeleton/definitions.py, somaskel77)."""
    L = [("Hips", None), ("Spine1", "Hips"), ("Spine2", "Spine1"), ("Chest", "Spine2"), ("Neck1", "Chest"), ("Neck2", "Neck1"), ("Head", "Neck2"), ("HeadEnd", "Head"), ("Jaw", "Head"), ("LeftEye", "Head"), ("RightEye", "Head")]
    for s in ("Left", "Right"):
        L += [(s + "Shoulder", "Chest"), (s + "Arm", s + "Shoulder"), (s + "ForeArm", s + "Arm"), (s + "Hand", s + "ForeArm")]
        for f, n in (("Thumb", 3),) + tuple((f, 4) for f in FINGERS):
            p = s + "Hand"
            for i in list(range(1, n + 1)) + ["End"]: j = f"{s}Hand{f}{i}"; L.append((j, p)); p = j
    for s in ("Left", "Right"): L += [(s + "Leg", "Hips"), (s + "Shin", s + "Leg"), (s + "Foot", s + "Shin"), (s + "ToeBase", s + "Foot"), (s + "ToeEnd", s + "ToeBase")]
    return L

# ---------- attacks: where the weapon is at the moments that matter. Kimodo makes the body that gets it there ----------
# Space: metres, x to his right, y up, z ahead, measured from under his hips. Pitch 0 is blade up, 90 level ahead; yaw turns it to his right.
# The point is the middle of the two hands; on the naginata it is the hilt itself, and its cuts turn with the chest so the shaft stays outside the left hip.
import math
READY = {"gs": ((.25, 1.27, .25), -38, -6), "kt": ((.05, 1.03, .36), 38, -6), "tb": ((.27, 1.05, .34), 46, -16), "ng": ((-.04, 1.14, .40), 60, 30)}      # the greatsword is carried on the shoulder
GRIPS = {"gs": (-.16, -.44), "kt": (-.06, -.34), "tb": (0., 0.), "ng": (-.08, -.60)}      # right and left fist along the handle, near its end so the pommel clears the belly
LENGTH = {"gs": 2.75, "kt": 1.40, "tb": .92, "ng": 1.62}; BUTT = {"gs": -.58, "kt": -.49, "tb": -.37, "ng": -1.16}
HIGH = (0., 1.84, .26)
def aim(pitch, yaw): a, b = math.radians(pitch), math.radians(yaw); return math.sin(a) * math.sin(b), math.cos(a), math.sin(a) * math.cos(b)
def side(yaw): return .20 * max(-1., min(1., yaw / 90))
def cut(p0, y0, p1, y1, step=.35, raised=False, a=None, b=None, **k): return dict(a=(a or (HIGH if raised else (side(y0), 1.18, .34)), p0, y0), b=(b or (side(y1), 1.08 if raised else 1.14, .42), p1, y1), step=step, raised=raised, **k)
def stab(step=.65, **k): return dict(a=((.22, .93, .34), 74, -4), b=((.08, 1.07, .57), 82, -2), step=step, stab=True, **k)
def pole_cut(p0, y0, t0, p1, y1, t1, step=.35, **k): return dict(a=((-.04, 1.14, .42), p0, y0), b=((-.10, 1.08, .46), p1, y1), step=step, torso=(t0, t1), **k)      # t: which way the chest faces
two, pair, pole = "A swordsman holding a heavy sword with both hands ", "A person with a short sword in each hand ", "A warrior holding a long spear with both hands "
huge = "A strong upright man heaves an enormous, very heavy sword with both hands "
ATTACKS = {
    "gs_1": (huge + "in a slow wide swing from left to right, straining, his whole body turning and stepping after its weight.", cut(84, -95, 97, 105, .45)),
    "gs_2": (huge + "in a slow wide swing from right to left, straining, his whole body turning and stepping after its weight.", cut(84, 95, 97, -105, .45)),
    "gs_3": (huge + "slowly up from the ground at his right to high at his left, straining with legs and back.", cut(108, 72, 50, -85, a=(.22, 1.00, .30), b=(-.18, 1.42, .40))),
    "gs_over": (huge + "above his head, then slams it down into the ground with a deep lunge and struggles to lift it again.", cut(-58, 0, 106, 0, .55, True, b=(.02, .84, .50), low=.20, bow=30)),
    "gs_thrust": (huge + "back to his right side, then drives it straight ahead with a long lunging step.", stab(.7)),
    "kt_1": ("A samurai slashes a katana with both hands diagonally down from upper right to lower left, stepping forward, back straight.", cut(40, 70, 112, -75)),
    "kt_2": ("A samurai slashes a katana with both hands diagonally up from lower left to upper right, back straight.", cut(112, -72, 38, 85)),
    "kt_3": ("A samurai makes a fast horizontal cut with a katana in both hands from right to left, standing tall.", cut(86, 95, 86, -100)),
    "kt_over": ("A samurai raises a katana overhead with both hands and cuts straight down, stepping forward, back straight.", cut(-55, 0, 104, 0, .5, True, b=(0., 1.06, .48), low=.06, bow=16)),
    "kt_dash": ("A samurai holds a katana drawn back on the right, then dashes forward with a wide sweeping cut, back straight.", cut(92, 112, 84, -105, 1.1, low=.10)),
    "kt_thrust": ("A samurai pulls a katana back, then lunges forward and thrusts it straight ahead with both hands, back straight.", stab()),
    "tb_1": (pair + "slashes inward with the right hand, then the left hand, stepping forward.", cut(50, 80, 104, -50, wide=.20, lag=.35)),
    "tb_2": (pair + "slashes outward and up with one hand after the other, opening the arms.", cut(104, -45, 46, 85, wide=.20, lag=.35)),
    "tb_3": (pair + "makes two fast horizontal cuts, right then left, twisting the body.", cut(86, 95, 86, -65, wide=.20, lag=.35)),
    "tb_4": (pair + "lunges and cuts wide with both arms, one after the other.", cut(84, 80, 92, -50, .7, wide=.22, lag=.30)),
    "tb_over": (pair + "raises both arms overhead and slashes down with both hands at once in a deep lunge.", cut(-60, 20, 104, -6, .6, True, wide=.26, lag=0., low=.10, bow=18)),
    "tb_cross": (pair + "leaps forward and slashes both arms across the chest.", cut(70, 90, 100, -60, .8, wide=.20, lag=.12)),
    "ng_1": (pole + "swings it from right to left in a wide arc, turning the whole body, stepping forward, standing tall.", pole_cut(82, 82, 26, 92, 24, -58)),
    "ng_2": (pole + "swings it from left to right in a wide arc, turning the whole body, stepping forward, standing tall.", pole_cut(92, 24, -56, 82, 80, 30)),
    "ng_sweep": (pole + "sweeps it in a big low circle, turning the hips and shoulders.", pole_cut(96, 84, 36, 100, 22, -66, .5, low=.12)),
    "ng_over": (pole + "raises it above the head and strikes it straight down with a deep lunge.", cut(-55, 0, 102, 8, .5, True, b=(-.24, 1.02, .52), low=.10, bow=16)),
    "ng_thrust": (pole + "thrusts it straight forward with a long lunging step, back straight.", dict(a=((-.25, 1.10, .26), 86, 6), b=((-.24, 1.20, .58), 90, 6), step=.7, stab=True, turns=(-30, -44))),
}
RATE = 30; TIMING = {"gs": (1.10, .62, 2.80, 3.1)}      # seconds: arms drawn back, length of the cut, back on guard, end. The greatsword takes its time
def timing(name): return TIMING.get(name[:2], (.70, .36, 1.75, 2.0))
def ease(x): q = min(1., max(0., x)); return q * q * (3 - 2 * q)
def weapon_at(name, t):
    """(hilt position, pitch, yaw) of the right-hand weapon, and of the left one for paired blades, at t seconds."""
    kind, c = name[:2], ATTACKS[name][1]; ready, a, b = READY[kind], c["a"], c["b"]; RAISED, SWING, SETTLED, _ = timing(name); heavy = kind == "gs"; mix = lambda p, q, e: (tuple(u + (v - u) * e for u, v in zip(p[0], q[0])), p[1] + (q[1] - p[1]) * e, p[2] + (q[2] - p[2]) * e)
    ready = (ready[0], ready[1], ready[2]); rest = .50 if heavy else .22
    def one(late):
        s = (t - RAISED - late * SWING) / (SWING * (1 - late) if late else SWING)
        A_, B_ = ((c["wide"],) + a[0][1:], a[1], a[2]) if "wide" in c else a, ((c["wide"] * .6,) + b[0][1:], b[1], b[2]) if "wide" in c else b
        past = B_ if c.get("raised") or c.get("stab") else ((B_[0][0], B_[0][1] - .06, B_[0][2] - .02), B_[1] + (B_[1] - A_[1]) * .06, B_[2] + (B_[2] - A_[2]) * .12)      # a heavy blade runs on after the cut
        if t <= RAISED: u = t / (RAISED - .08); p = mix(ready, A_, ease(u ** 1.25 if heavy else u)); return ((p[0][0], p[0][1] - (.07 * math.sin(math.pi * min(1., u)) if heavy else 0), p[0][2] + .05 * math.sin(math.pi * min(1., u))),) + p[1:]
        if s < 1: e = ease(max(s, 0) ** (1.55 if heavy else 1.1)); p = mix(A_, B_, e); reach = 0 if c.get("stab") else .07 * math.sin(math.pi * e); return ((p[0][0], p[0][1], p[0][2] + reach),) + p[1:]
        after = t - RAISED - SWING
        if heavy and after < rest: return mix(B_, past, ease(after / .34))
        return mix(past if heavy else B_, ready, ease((after - rest) / (SETTLED - RAISED - SWING - rest)))
    def turned(p):      # the shaft goes round with the chest
        if "torso" not in c: return p
        y = math.radians(facing(name, t)); (x, h, z) = p[0]; return (x * math.cos(y) + z * math.sin(y), h, z * math.cos(y) - x * math.sin(y)), p[1], p[2] + math.degrees(y)
    def hilt(p):
        if kind == "ng": return turned(p)
        m = sum(GRIPS[kind]) / 2; d = aim(p[1], p[2]); return tuple(u - v * m for u, v in zip(p[0], d)), p[1], p[2]
    r = hilt(one(0.)); return (r, hilt(one(c.get("lag", 0.))) if kind == "tb" else None)
def facing(name, t):
    c = ATTACKS[name][1]; RAISED, SWING, SETTLED, _ = timing(name); t0, t1 = c["torso"]; go = ease((t - RAISED) / SWING); back = ease((t - RAISED - SWING - .22) / (SETTLED - RAISED - SWING - .22)); return (t0 * ease(t / (RAISED - .08)) * (1 - go) + t1 * go) * (1 - back)
def body_at(name, t):
    """(how far he has stepped, how far his hips have sunk, which way his hips face in degrees to his right, how far his back leans)"""
    c = ATTACKS[name][1]; RAISED, SWING, SETTLED, _ = timing(name); k = SWING / .36; go = ease((t - RAISED + .16) / (SWING + .10)); up = ease(t / RAISED); back = ease((t - SETTLED + .5 * k) / (.5 * k))
    turn0, turn1 = (max(-38, min(38, .34 * y)) for y in (c["a"][2], c["b"][2])); turn1 *= .7
    if c.get("stab"): turn0, turn1 = c.get("turns", (32, 10))
    hit = ease((t - RAISED) / SWING); bow = c.get("bow", 12 if c.get("stab") else 8); lean = 4 + ((-10 if c.get("raised") else -4) * up * (1 - hit) + (bow - 4) * hit) * (1 - back)
    turn = facing(name, t) * .62 if "torso" in c else (turn0 * up * (1 - go) + turn1 * go) * (1 - back)
    return c["step"] * go, .05 + c.get("low", .05) * go * (1 - back), turn, lean

# ---------- standing ready and guarding, one pair per weapon ----------
GUARD = {"gs": ((.20, 1.10, .42), 62, -86), "kt": ((.20, 1.14, .42), 58, -82), "tb": ((.22, 1.12, .42), 43, -66), "ng": ((-.10, 1.30, .46), 62, 68)}
HOLDS = {"gs": "a huge sword with both hands", "kt": "a katana with both hands", "tb": "a short sword in each hand", "ng": "a long spear with both hands"}
STANCES = {}
for _k, _h in HOLDS.items():
    STANCES["ready_" + _k] = ("A proud strong man stands tall and relaxed, chest open, feet apart, breathing, resting a huge heavy sword on his right shoulder with both hands." if _k == "gs" else f"A proud warrior stands tall in a relaxed fighting stance, chest open, feet apart, back straight, looking ahead, breathing, holding {_h}.", READY[_k], .04)
    STANCES["guard_" + _k] = (f"A warrior stands braced in a defensive stance, feet wide apart, back straight, looking ahead, holding {_h} up to block.", GUARD[_k], .09)
def held_at(name, t):
    """weapon_at for any clip that holds a weapon."""
    if name in ATTACKS: return weapon_at(name, t)
    kind = kind_of(name); p = STANCES[name][1]
    if kind in ("gs", "kt"): m = sum(GRIPS[kind]) / 2; p = (tuple(u - v * m for u, v in zip(p[0], aim(p[1], p[2]))), p[1], p[2])
    return p, (p if kind == "tb" else None)
def stands_at(name, t): return body_at(name, t) if name in ATTACKS else (0., STANCES[name][2], 0., 2. if name.startswith("ready") else 5.)
def kind_of(name): return name[:2] if name in ATTACKS else name[-2:]
