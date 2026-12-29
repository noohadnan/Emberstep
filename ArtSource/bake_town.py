"""Finishes the townsfolk's movements (generate_motion.py --town) the way bake_motion.py finishes the hero's, into their own small file.

  ../Kimodo/venv/bin/python ArtSource/bake_town.py ../Kimodo/takes_town [--report]

Writes Assets/Resources/Motion/town.bytes. The hero's moves.bytes is never touched."""
import sys, os, glob, io, contextlib
import bake_motion as bm
from bake_motion import *
WALKS = {"town_walk": (.85, 1.35), "town_elder": (.95, 1.8), "town_carry": (.85, 1.4)}; bm.PACE.update(WALKS)
FREE = ("town_elder", "town_sweep", "town_hammer", "town_tidy", "town_sit", "town_sit_talk", "town_pray", "town_look", "town_carry")      # these lean, bow or bend as generated
bm.TALL.update({n: None for n in FREE}); bm.TALL.update({"town_walk": 1., "town_carry": 1., "town_elder": .62, "town_pray": 1.})
def cycle(t):
    """The stretch that comes back closest to where it began, so the seam blend has little to hide."""
    X = t.at(); f = np.concatenate([X[n] - t.hip * A(1, 0, 1) for n in ("LeftHand", "RightHand", "Head", "Chest", "LeftFoot", "RightFoot")], 1); v = np.gradient(smooth(f, 1.), axis=0) * t.fps; k = int(.5 * t.fps); best = None
    for s in range(3, t.T // 2, 2):
        for p in range(int(2.6 * t.fps), t.T - s - k - 1, 2):
            c = np.linalg.norm(f[s:s + k:3] - f[s + p:s + p + k:3], axis=1).mean() + .06 * np.linalg.norm(v[s:s + k:3] - v[s + p:s + p + k:3], axis=1).mean() - .012 * p / t.fps
            if best is None or c < best[0]: best = (c, s, p)
    c, s, p = best; h = t.hip.copy(); h[:, [0, 2]] -= h[s:s + p, [0, 2]].mean(0); con = planted(X, t.fps); return dict(q=same_side(loop(t.q, s, p, k, True)), hip=loop(h, s, p, k), con=loop(con, s, p, k), fps=t.fps, loop=1, a=0., b=1.), c
def judge_town(job):
    name, f = job
    try:
        with contextlib.redirect_stdout(io.StringIO()):
            t = straighten(clean(Take(f)), name); hand, slide, sink = rough(t); X = t.at()
            if name in WALKS: c, e = gait(t, name); score = e * 6 + slide * .1; note = f"{c['speed']:.2f} m/s cycle {len(c['q']) / 60:.2f}s seam {e:.3f}"
            else: c, e = cycle(t); score = e * 5 + slide + hand + sink * 4; note = f"loop {len(c['q']) / t.fps:.1f}s seam {e:.3f} hips {c['hip'][:, 1].mean():.2f} drift {np.ptp(c['hip'][:, [0, 2]], 0).max():.2f}"
            busy = sum(np.linalg.norm(np.diff(X[s + "Hand"], axis=0), axis=1).sum() for s in SIDE) / t.T * t.fps
            if name in ("town_sweep", "town_hammer", "town_talk_a", "town_sell", "town_tidy", "town_sit_talk"): score -= min(busy, 1.2) * .8
            if name.startswith("town_sit"): score += max(0, c["hip"][:, 1].mean() - .62) * 20
        return score, c, f"{note} hands {busy:.2f} m/s slide {slide:.2f}"
    except Exception as e: return f"{name}: unusable ({type(e).__name__}: {e})"
if __name__ == "__main__":
    from multiprocessing import Pool; jobs = sorted((os.path.basename(f)[:-4].rsplit("_", 1)[0], f) for f in glob.glob(sys.argv[1] + "/town_*.npz"))
    with Pool(4) as pool: done = pool.map(judge_town, jobs, 1)
    clips = []
    for name in sorted({n for n, _ in jobs}):
        got = sorted(((d[0], f[-5], d) for (n, f), d in zip(jobs, done) if n == name and not isinstance(d, str)), key=lambda g: g[0]); [print(d) for (n, f), d in zip(jobs, done) if n == name and isinstance(d, str)]
        for i, (s, k, d) in enumerate(got): print(f"{'*' if i == 0 else ' '} {name:15s} take {k} score {s:6.2f}  {d[2]}")
        if got: clips.append((name, fine(got[0][2][1], 30.)))
    if "--report" not in sys.argv: write(clips, os.path.join(HERE, "../Assets/Resources/Motion/town.bytes"))
