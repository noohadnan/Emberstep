"""Makes the characters' movements with NVIDIA Kimodo (SOMA), once, on this Mac. The game only plays the finished clips; no model ships with it.

  ../Kimodo/venv/bin/python ArtSource/generate_motion.py <out folder> [name name ...] [--takes 4] [--steps 30] [--from 0]

Needs `kimodo-mlx download --model soma-rp-v1.2 --text-encoder qwen` in ../Kimodo. Every take is saved as <name>_<seed>.npz;
bake_motion.py scores them, keeps one and fits it to the hero."""
import os, sys, time
sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
from soma import ATTACKS, STANCES, GRIPS, timing, held_at, stands_at, kind_of
CATALOG = {      # name: (seconds, prompt)
    # moving about
    "idle": (5, "A person stands relaxed, breathing calmly and shifting their weight a little from one leg to the other."),
    "ready": (5, "A person stands in a fighting stance with one foot forward and knees bent, holding a sword in front with both hands, swaying slightly."),
    "walk": (4, "A confident man walks forward with long relaxed strides, swinging his arms."),
    "run": (4.5, "An athlete runs forward in a straight line at a constant speed, upright, relaxed arms."),
    "strafe_left": (4.5, "A person facing forward moves sideways to their left at a constant quick pace with crossing steps, standing tall."),
    "strafe_right": (4.5, "A person facing forward moves sideways to their right at a constant quick pace with crossing steps, standing tall."),
    "walk_back": (4.5, "A person walks backward at a constant quick pace with long steps, standing tall, facing forward."),
    "jump": (2.5, "A person jumps up high in place and lands softly bending their knees."),
    "roll": (2.5, "A person does a fast forward roll over the shoulder on the ground and gets back up on their feet."),
    "dodge_left": (1.6, "A person quickly dodges to their left with a fast side hop."),
    "dodge_right": (1.6, "A person quickly dodges to their right with a fast side hop."),
    "dodge_back": (1.6, "A person quickly hops backward to dodge an attack."),
    "dodge_forward": (1.6, "A person quickly dashes forward with one low lunging step."),
    # being hit
    "hurt": (2, "A person gets hit hard in the chest and stumbles back one step."),
    "stagger": (4, "A dazed tired person stands slouching with knees bent and head low, breathing heavily and swaying unsteadily from side to side."),
    "down": (4, "A person is hit, falls backward onto the ground and lies still on their back."),
    "drink": (3, "A person stands and drinks from a small bottle held in their left hand."),
}
# The townsfolk's own movements, asked for with --town (last argument) and kept in their own folder; bake_town.py finishes them
TOWN = {
    "town_walk": (4, "A person walks forward at an easy unhurried pace, relaxed, arms swinging gently."),
    "town_elder": (5, "An old person walks forward slowly with short careful steps, slightly stooped, hands clasped behind the back."),
    "town_carry": (4, "A person walks forward carefully carrying a box in front of the belly with both hands."),
    "town_talk_a": (6, "A person stands and chats with a friend, explaining something with lively hand gestures."),
    "town_talk_b": (6, "A person stands talking calmly, nodding and gesturing with one hand now and then."),
    "town_listen": (6, "A person stands listening to a friend with arms folded across the chest, nodding slowly."),
    "town_sell": (6, "A shopkeeper stands behind a counter, waves one hand to call customers over, then gestures at the goods in front."),
    "town_tidy": (6, "A person stands at a waist high table and arranges small things on it with both hands, looking down."),
    "town_sweep": (6, "A person sweeps the floor with a long broom held in both hands, brushing side to side, feet in place."),
    "town_hammer": (6, "A blacksmith stands at an anvil and strikes it again and again with a hammer in the right hand."),
    "town_sit": (6, "A person sits on a chair with hands resting on the knees, relaxed, looking around a little."),
    "town_sit_talk": (6, "A person sits on a chair and talks to someone beside them, gesturing with one hand."),
    "town_guard": (6, "A guard stands upright at attention with feet apart and looks slowly to the left and to the right."),
    "town_pray": (6, "A person stands with palms pressed together in front of the chest, head bowed, praying quietly."),
    "town_look": (6, "A person stands looking at goods on a table, leans forward a little, and rubs the chin in thought."),
}
PATHS = {"walk": (0, 1.5), "town_walk": (0, 1.2), "town_elder": (0, .75), "town_carry": (0, 1.1)}      # m/s along +x (his left) and +z (ahead). Faster paths make Kimodo surge and stop, so quicker steps run free and the game matches their pace
def path(name, frames):
    if name not in PATHS: return None
    f = [0, *range(29, frames - 1, 30), frames - 1]; vx, vz = PATHS[name]; return [{"type": "root2d", "frame_indices": f, "smooth_root_2d": [[vx * i / 30, vz * i / 30] for i in f], "global_root_heading": [[1, 0]] * len(f)}]
def seconds(name): return round((timing(name)[3] if name in ATTACKS else 4.) * 30)      # in frames
def guide(name, soma, model):
    """Kimodo's sparse guidance for an attack: both hands on the weapon and an upright chest at a handful of moments. Everything between and below is its own."""
    import numpy as np; A = lambda *v: np.array(v, float); nrm = lambda v: v / np.linalg.norm(v); R, S = soma.full, soma.small; at = lambda n: R.rest[R.names.index(n)].astype(float); low = R.rest[:, 1].min(); n = seconds(name); value, mask = np.zeros((n, model.dim), "f"), np.zeros((n, model.dim), "f"); kind = kind_of(name)
    frame = lambda along, across: np.stack([along, across, np.cross(along, across)], 1); hands = {}
    for s, sg in (("Left", 1), ("Right", -1)):      # Kimodo's x runs to his left
        w = at(s + "Hand"); al = nrm(at(s + "HandMiddle2") - w); ac = at(s + "HandIndex2") - at(s + "HandPinky2"); ac = nrm(ac - al * (ac @ al)); hands[s] = (sg, frame(al, ac), (at(s + "HandMiddle2") - w) * .9 + np.cross(al, ac) * sg * .036, S.names.index(s + "Hand"))
    if name in STANCES: ts = [0., 1., 2., 3., (n - 1) / 30]
    else: up_, cut_, set_, end_ = timing(name); ts = [0., up_ * .5, up_] + [up_ + cut_ * k for k in (.25, .5, .75, 1.)] + [up_ + cut_ * 1.55, (up_ + cut_ + set_) / 2, set_, end_ - 1 / 30]
    for t in ts:
        f = min(n - 1, round(t * 30)); step, sink, turn, lean = stands_at(name, t); th = -np.radians(turn); hips = A(0, at("Hips")[1] - low - sink, step); row, on = value[f], mask[f]
        def put(i, v): row[i:i + len(v)] = v; on[i:i + len(v)] = 1
        put(0, hips); put(3, [np.cos(th), np.sin(th)])
        r, l = held_at(name, t); Y = A([np.cos(th), 0, np.sin(th)], [0, 1, 0], [-np.sin(th), 0, np.cos(th)]); l_ = np.radians(lean); bow = A([1, 0, 0], [0, np.cos(l_), -np.sin(l_)], [0, np.sin(l_), np.cos(l_)])
        for j in ("Chest", "Head"): put(5 + 3 * S.names.index(j), A(0, hips[1], 0) + Y @ bow @ (at(j) - at("Hips")))      # a straight back, leaning only as far as the blow needs
        put(5 + 90 + 6 * S.names.index("Chest"), (Y @ bow)[:, :2].T.reshape(-1))
        for s, (sg, F0, grip, j) in hands.items():
            (p, pitch, yaw), h = (l, 0.) if s == "Left" and l else (r, GRIPS[kind][0 if s == "Right" else 1]); mir = -1 if s == "Left" and l else 1; a, b = np.radians(pitch), np.radians(yaw)
            up = A(-mir * np.sin(a) * np.sin(b), np.cos(a), np.sin(a) * np.cos(b)); g = A(-mir * p[0], p[1], p[2]) + up * h; sh = Y @ A(sg * .17, 0, 0) + A(0, 1.40 - sink, .05); wr = g.copy()
            for _ in range(5):      # the fingers point where the forearm does, as far as the handle allows
                d = wr - sh; L = np.clip(np.linalg.norm(d), .15, .55); d = nrm(d); out = A(sg * .75, -.65, -.25); out = nrm(out - d * (out @ d)); el = sh + d * L * .52 + out * np.sqrt(max(0., .0835 - (L * .52) ** 2)); fo = nrm(sh + d * L - el); lean = fo @ up; pt = nrm(fo - up * lean); off = np.degrees(np.arcsin(np.clip(lean, -1, 1))); sl = np.radians(np.sign(off) * np.clip(abs(off) - 25, 0, 42))
                H = frame(np.cos(sl) * pt + np.sin(sl) * up, np.cos(sl) * up - np.sin(sl) * pt) @ F0.T; wr = g - H @ grip
            put(5 + 3 * j, wr); put(5 + 3 * (j + 2), wr + H @ (S.rest[j + 2] - S.rest[j])); put(5 + 90 + 6 * j, H[:, :2].T.reshape(-1))
    for sl, key in ((slice(0, 5), "global_root"), (slice(5, None), "body")): m, sc = model.stats[key]; value[:, sl] = (value[:, sl] - m) / sc
    return mask, value * mask
def attack(pipe, name, seed, takes, steps):
    import numpy as np; pipe.warmup(); e = pipe.encoder.encode({**ATTACKS, **STANCES}[name][0]); return [pipe.soma.decode(m, pipe.motion.stats) for m in pipe.motion.sample(np.stack([e] * takes), seconds(name), steps, seed, guide(name, pipe.soma, pipe.motion), 0.)]
def main():
    a = sys.argv[1:]; town = "--town" in a
    if town: a.remove("--town"); CATALOG.update(TOWN)
    opt = lambda k, d: int(a[a.index(k) + 1]) if k in a else d; out = os.path.abspath(a[0]); os.makedirs(out, exist_ok=True); takes, steps, first = opt("--takes", 4), opt("--steps", 30), opt("--from", 0)
    names = [n for i, n in enumerate(a[1:], 1) if not n.startswith("--") and not a[i - 1].startswith("--")] or ([*TOWN] if town else [*CATALOG, *STANCES, *ATTACKS]); os.chdir(os.path.join(os.path.dirname(os.path.dirname(sys.executable)), ".."))
    import numpy as np; from kimodo_mlx import Pipeline
    pipe = Pipeline(text_encoder="qwen"); lengths = {}
    save = lambda n, seed, c: np.savez_compressed(f"{out}/{n}_{seed}.npz", fps=30., **{k: c[k] for k in ("posed_joints", "global_rot_mats", "root_positions", "foot_contacts", "global_root_heading")})
    for n in [n for n in names if n not in CATALOG]:
        if os.path.exists(f"{out}/{n}_{first}.npz"): continue
        t = time.time(); clips = attack(pipe, n, first, takes, steps); [save(n, first + i, c) for i, c in enumerate(clips)]; print(f"{n}: {takes} takes in {time.time() - t:.1f} s", flush=True)
    for n in [n for n in names if n in CATALOG]: lengths.setdefault(CATALOG[n][0], []).append(n)
    for sec, group in lengths.items():
        free = [n for n in group if n not in PATHS]
        for part in [[n] for n in group if n in PATHS] + [free[i:i + 4] for i in range(0, len(free), 4)]:
            for seed in range(first, first + takes):
                todo = [n for n in part if not os.path.exists(f"{out}/{n}_{seed}.npz")]
                if not todo: continue
                t = time.time(); clips = pipe.batch([CATALOG[n][1] for n in todo], duration=sec, steps=steps, seed=seed, constraints=path(part[0], round(sec * 30)))
                [save(n, seed, c) for n, c in zip(todo, clips)]
                print(f"{', '.join(todo)} take {seed}: {time.time() - t:.1f} s", flush=True)
if __name__ == "__main__": main()
