"""Paints the Crimson Courtyard texture set (hand-painted, cel-friendly).

Run:  /Applications/Blender.app/Contents/MacOS/Blender -b --factory-startup --python ArtSource/paint_textures.py
      add  -- T_Name ...  to repaint only some of them
"""
import bpy, numpy as np, os, sys, math

ROOT = os.path.dirname(os.path.dirname(os.path.abspath(__file__)))
OUT = os.path.join(ROOT, "Assets/Art/Environment/Textures")
ONLY = sys.argv[sys.argv.index("--") + 1:] if "--" in sys.argv else []

# ---------- helpers (row 0 = bottom of the image, everything tiles) ----------
def hexc(h): return np.array([int(h[i:i+2], 16) / 255 for i in (1, 3, 5)], np.float32)
def ss(a, b, x):
    t = np.clip((x - a) / (b - a), 0, 1); return t * t * (3 - 2 * t)
def mix(a, b, t):
    t = np.asarray(t, np.float32)
    if t.ndim == 2: t = t[..., None]
    return a * (1 - t) + b * t
def grid(n, m=None):
    m = m or n
    y, x = np.mgrid[0:m, 0:n].astype(np.float32)
    return (x + .5) / n, (y + .5) / m

def vnoise(u, v, fx, fy, seed):
    r = np.random.default_rng(seed).random((fy, fx), np.float32)
    x, y = u * fx, v * fy
    xi, yi = np.floor(x).astype(int), np.floor(y).astype(int)
    fxr, fyr = x - xi, y - yi
    fxr, fyr = fxr * fxr * (3 - 2 * fxr), fyr * fyr * (3 - 2 * fyr)
    a, b = r[yi % fy, xi % fx], r[yi % fy, (xi + 1) % fx]
    c, d = r[(yi + 1) % fy, xi % fx], r[(yi + 1) % fy, (xi + 1) % fx]
    return (a * (1 - fxr) + b * fxr) * (1 - fyr) + (c * (1 - fxr) + d * fxr) * fyr
def fbm(u, v, fx, fy, o, seed):
    s = 0; amp = .5; tot = 0
    for i in range(o):
        s = s + amp * vnoise(u, v, fx << i, fy << i, seed + i * 17); tot += amp; amp *= .5
    return s / tot
def stroke(u, v, fx, fy, seed, levels=4, soft=.35):
    """Posterised, warped noise: reads as flat overlapping brush marks."""
    w = (fbm(u, v, 3, 3, 3, seed + 99) - .5) * .12
    n = np.clip((fbm(u + w, v + w, fx, fy, 3, seed) - .5) * 1.9 + .5, 0, .999) * levels
    f = np.floor(n)
    return (f + ss(.5 - soft / 2, .5 + soft / 2, n - f)) / levels
def blur(h, r):
    n0, n1 = h.shape
    k0 = np.fft.fftfreq(n0)[:, None]; k1 = np.fft.rfftfreq(n1)[None]
    return np.fft.irfft2(np.fft.rfft2(h) * np.exp(-2 * (math.pi * r) ** 2 * (k0 ** 2 + k1 ** 2)), h.shape).astype(np.float32)
WARM, COOL = hexc("#FFF1DC"), hexc("#46423F")
def light(col, h, edge=1., cavity=1., px=1.5):
    """Paint chiselled highlights on up-left edges, cool shade down-right and in crevices."""
    h = blur(h, px)
    gx = np.roll(h, -1, 1) - np.roll(h, 1, 1); gy = np.roll(h, -1, 0) - np.roll(h, 1, 0)
    l = (gx * .7 - gy) * h.shape[0] / 60 * edge
    c = (blur(h, h.shape[0] / 110) - h) * cavity
    col = mix(col, col * .45 + COOL * .22, ss(.10, .55, -l) * .55)
    col = mix(col, col * .55 + WARM * .45, ss(.10, .5, l) * .6)
    return mix(col, col * .5 + COOL * .15, ss(.05, .5, c) * .8)

def voronoi(u, v, g, seed, jit=.75):
    rng = np.random.default_rng(seed); j = rng.random((g, g, 2), np.float32) * jit + (1 - jit) / 2
    x, y = u * g, v * g; xi, yi = np.floor(x).astype(int), np.floor(y).astype(int)
    best = np.full(u.shape, 9., np.float32); bx = np.zeros_like(best); by = np.zeros_like(best); cid = np.zeros(u.shape, int)
    for dy in range(-2, 3):
        for dx in range(-2, 3):
            cx, cy = (xi + dx) % g, (yi + dy) % g
            px, py = xi + dx + j[cy, cx, 0] - x, yi + dy + j[cy, cx, 1] - y
            d = px * px + py * py; m = d < best
            best = np.where(m, d, best); bx = np.where(m, px, bx); by = np.where(m, py, by); cid = np.where(m, cy * g + cx, cid)
    e = np.full(u.shape, 9., np.float32)
    for dy in range(-2, 3):
        for dx in range(-2, 3):
            cx, cy = (xi + dx) % g, (yi + dy) % g
            px, py = xi + dx + j[cy, cx, 0] - x, yi + dy + j[cy, cx, 1] - y
            ex, ey = px - bx, py - by; L = np.sqrt(ex * ex + ey * ey)
            d = np.where(L > 1e-3, ((px + bx) * ex + (py + by) * ey) / 2 / np.maximum(L, 1e-3), 9.)
            e = np.minimum(e, d)
    return e, cid
def bricks(u, v, cols, rows, seed, vary=.18, off=.5):
    """Running-bond courses with uneven joints -> (edge distance in rows, id)."""
    rng = np.random.default_rng(seed); y = v * rows; r = np.floor(y).astype(int) % rows; fy = y - np.floor(y)
    x = (u * cols + (r % 2) * off) % cols; c = np.floor(x).astype(int)
    joints = (rng.random((rows, cols), np.float32) - .5) * 2 * vary
    left = c + joints[r, c]; shift = x < left; c2 = np.where(shift, c - 1, c)
    right0 = c + 1 + joints[r, (c + 1) % cols]; over = (~shift) & (x >= right0); c2 = np.where(over, c + 1, c2)
    L = c2 + joints[r, c2 % cols]; R = c2 + 1 + joints[r, (c2 + 1) % cols]
    asp = rows / cols
    return np.minimum(np.minimum(x - L, R - x) * asp, np.minimum(fy, 1 - fy)), r * cols + c2 % cols
def cellpick(cid, cols, seed):
    n = cid.max() + 1; rng = np.random.default_rng(seed)
    return np.stack(cols)[rng.integers(0, len(cols), n)][cid] * (rng.random(n) * .16 + .92).astype(np.float32)[cid][..., None]
def cracks(u, v, f, seed, w=.012):
    n = fbm(u, v, f, f, 4, seed); m = fbm(u, v, 3, 3, 2, seed + 5)
    return ss(w, 0, np.abs(n - .5)) * ss(.55, .68, m)

def save(name, col, a=None):
    h, w = col.shape[:2]; px = np.ones((h, w, 4), np.float32); px[..., :3] = np.clip(col, 0, 1)
    if a is not None: px[..., 3] = np.clip(a, 0, 1)
    img = bpy.data.images.new(name, w, h, alpha=True); img.alpha_mode = 'CHANNEL_PACKED'
    img.pixels.foreach_set(px.ravel()); img.filepath_raw = os.path.join(OUT, name + ".png"); img.file_format = 'PNG'; img.save()
    print("painted", name, w, h)

# ---------- the family ----------
# Style rules (keep every surface inside these, that is what makes the set read as one world):
#   * warm neutral stone, cream plaster, brown timber, olive moss. Saturated colour only on small accents.
#   * finish() pulls every texture to the same quiet contrast, so no material shouts over another.
#   * brush marks are the same size in metres everywhere (all tiling maps cover about 3 m).
#   * wear, dirt, moss and stains come from the shader through T_Breakup, never baked per texture.
STONE = [hexc(c) for c in ("#A9A698", "#9E9C90", "#B4AE9D", "#969689", "#ADA595")]
JOINT, MOSS = hexc("#77765F"), hexc("#7C8450")
def finish(col, k=.75, spread=.13):
    """Compress value contrast around the mean and cap outliers."""
    m = col.mean((0, 1)); d = (col - m) * k; l = d.mean(-1, keepdims=True); return m + d - l + np.tanh(l / spread) * spread
def eq(n):
    """Histogram-flatten noise so shader thresholds mean 'this much coverage'."""
    r = np.empty(n.size, np.float32); r[np.argsort(n, axis=None)] = np.linspace(0, 1, n.size, dtype=np.float32); return r.reshape(n.shape)

def T_Breakup(n=1024):
    """R blotches, G fine wear, B vertical drips. Drives all weathering in the shader."""
    u, v = grid(n); w = (fbm(u, v, 6, 6, 4, 5) - .5) * .12
    r = eq(fbm(u + w, v - w, 4, 4, 6, 401)); g = eq(fbm(u, v, 16, 16, 5, 402) + .35 * fbm(u, v, 60, 60, 2, 403)); b = eq(fbm(u + w * .25, v, 26, 2, 5, 404) + .25 * fbm(u, v, 8, 6, 3, 405))
    save("T_Breakup", np.stack([r, g, b], -1))

def stonework(u, v, cols, rows, seed, vary, tones, joint=(.012, .05), rough=.05):
    w = (fbm(u, v, 12, 12, 4, seed) - .5) * .014; e, cid = bricks(u + w, v - w, cols, rows, seed, vary, .43)
    chip = (fbm(u, v, 26, 26, 3, seed + 1) - .5) * rough; e = e + chip
    h = ss(joint[0], joint[1] + .06, e) + .16 * stroke(u, v, 6, 8, seed + 2, 5, .8)
    col = cellpick(cid, tones, seed + 3) * (.93 + .12 * stroke(u, v, 5, 7, seed + 4, 5, .8))[..., None]
    col = mix(col, col * 1.07, ss(.55, .75, fbm(u, v, 9, 9, 4, seed + 6))); return mix(col, JOINT, ss(joint[1], joint[0], e) * .85), h
def T_Paving(n=2048):
    u, v = grid(n); col, h = stonework(u, v, 6, 9, 11, .34, STONE, (.006, .034), .07); save("T_Paving", finish(light(col, h, .34, .28), .72))
def T_Slab(n=1024):
    u, v = grid(n); col, h = stonework(u, v, 2, 4, 12, .14, [c * 1.07 for c in STONE], (.01, .035)); save("T_Slab", finish(light(col, h, .34, .28), .7))
def T_Masonry(n=1024):
    u, v = grid(n); col, h = stonework(u, v, 4, 5, 23, .32, [c * .95 for c in STONE], (.02, .08), .1); save("T_Masonry", finish(light(col, h, .75, .5), .8, .15))
def T_Brick(n=1024):
    u, v = grid(n); col, h = stonework(u, v, 7, 18, 27, .16, [hexc(c) for c in ("#BBA182", "#B09576", "#C4AC8C", "#A98C70")], (.05, .16), .16); save("T_Brick", finish(light(col, h, .6, .5), .8))
def T_Granite(n=1024):
    u, v = grid(n); h = stroke(u, v, 5, 5, 51, 5, .8) * .4 + fbm(u, v, 18, 18, 3, 53) * .35
    col = mix(hexc("#9F9C8F"), hexc("#B5AF9F"), stroke(u, v, 6, 8, 54, 5, .8)); save("T_Granite", finish(light(col, h, .7, .4, 2), .75))
def T_Plaster(n=1024):
    u, v = grid(n); s = stroke(u, v, 4, 5, 61, 5, .9); h = s * .25 + fbm(u, v, 22, 22, 3, 62) * .2
    col = mix(hexc("#D8C6A6"), hexc("#E7D9BE"), s); save("T_Plaster", finish(light(col, h, .6, .4), .75, .08))
def T_Wood(n=1024):
    """Neutral planks, grain along V; tinted per material."""
    u, v = grid(n); k = 4; p = np.floor(u * k).astype(int); f = u * k - p; rng = np.random.default_rng(7)
    tone = rng.random(k).astype(np.float32)[p]; v2 = v + (rng.integers(0, 9, k) / 9).astype(np.float32)[p]; w = (fbm(u, v2, 4, 2, 3, 66) - .5) * .05
    grain = stroke(u + w, v2, 22, 2, 67, 5, .8); fine = fbm(u + w * 1.4, v2, 80, 3, 2, 68); edge = np.minimum(f, 1 - f); h = ss(.01, .05, edge) + grain * .2 + fine * .18
    val = .74 + .08 * tone + .12 * grain - .08 * ss(.56, .72, fine); col = np.stack([val, val * .985, val * .965], -1); col = mix(col, col * .55, ss(.022, .006, edge)); save("T_Wood", finish(light(col, h, .7, .5), .85))
def T_RoofTile(n=1024):
    """Neutral kawara courses: 4 tiles across, 4 courses down the slope (V up)."""
    u, v = grid(n); k = 4; x = u * k; c = np.floor(x).astype(int) % k; fx = x - np.floor(x); y = v * k + .05 * np.sin(fx * math.pi); r = np.floor(y).astype(int) % k; fy = y - np.floor(y)
    rnd = np.random.default_rng(3).random((k, k)).astype(np.float32)[r, c]; s = stroke(u, v, 9, 7, 81, 5, .8); val = .76 + .10 * rnd + .10 * s; col = np.stack([val, val, val], -1)
    col = mix(col, col * 1.18, ss(.04, .08, fy) * ss(.16, .10, fy) * .7); col = mix(col, col * .45, ss(.05, 0, fy) * .8); col = mix(col, col * .72, ss(.65, 1., fy) * .8); save("T_RoofTile", finish(light(col, ss(0, .08, fy) * .3 + s * .15, .6, .4), .85, .16))
def T_Bark(n=1024):
    u, v = grid(n); w = (fbm(u, v, 5, 3, 4, 91) - .5) * .16; ridge = np.abs(vnoise(u + w, v + w * .5, 12, 3, 92) - .5) * 1.4 + .6 * np.abs(vnoise(u + w * 1.3, v, 26, 6, 93) - .5)
    h = ss(.05, .55, ridge); col = mix(hexc("#5F5548"), hexc("#94897A"), h * .7 + .3 * stroke(u + w, v, 14, 4, 94, 5, .8)); save("T_Bark", finish(light(col, h, .7, .5), .85))
def T_Rock(n=1024):
    u, v = grid(n); s = stroke(u, v, 7, 3, 101, 5, .7); h = s * .6 + .3 * stroke(u, v, 18, 7, 102, 4, .7); col = mix(hexc("#86898A"), hexc("#A7A79F"), s); save("T_Rock", finish(light(col, h, .7, .4), .75))
def T_Grass(n=1024):
    """Short moss and turf, dabbed on."""
    u, v = grid(n); s = stroke(u, v, 16, 16, 111, 5, .6); d = fbm(u, v, 48, 48, 3, 113); col = mix(hexc("#66703F"), hexc("#8D9656"), s * .6 + ss(.35, .65, d) * .4)
    col = mix(col, hexc("#A39A63"), ss(.56, .7, fbm(u, v, 5, 5, 4, 112)) * .45); save("T_Grass", finish(light(col, s * .3 + d * .5, .7, .4), .8))

# ---------- feature pieces ----------
def leaf_mask(x, y, serr=True):
    """Signed-ish coverage of a unit maple leaf whose stem points to -Y."""
    best = .17 - np.hypot(x, y)
    for deg, L in ((0, 1.), (42, .92), (-42, .92), (88, .72), (-88, .72), (132, .42), (-132, .42)):
        a = math.radians(deg); t = (x * math.sin(a) + y * math.cos(a)) / L; p = np.abs(x * math.cos(a) - y * math.sin(a)) / L
        w = np.where(t < .42, .10 + .115 * ss(0, .42, t), .215 * (1 - (t - .42) / .58) ** 1.15 if False else .215 * np.clip(1 - (t - .42) / .58, 0, 1))
        if serr: w = w * (1 + .16 * np.abs(((t * 6) % 1) - .5) * 2 - .08)
        best = np.maximum(best, np.where((t > 0) & (t < 1), w - p, -1) * L)
    return best

def T_Medallion(n=2048):
    R = 6.0; u, v = grid(n); x, y = (u - .5) * 2 * R, (v - .5) * 2 * R; w = (fbm(u, v, 20, 20, 3, 1) - .5) * .06
    r = np.hypot(x, y) + w * .5; th = (np.arctan2(y, x) / (2 * math.pi)) % 1
    px = 2 * R / n
    col = np.zeros((n, n, 3), np.float32); h = np.zeros((n, n), np.float32); s = stroke(u, v, 12, 16, 121)
    def ring(r0, r1, count, off, tints, seed):
        nonlocal col, h
        a = (th * count + off) % count; c = np.floor(a).astype(int); f = a - c; m = (r >= r0) & (r < r1)
        e = np.minimum(np.minimum(f, 1 - f) * 2 * math.pi * np.maximum(r, .3) / count, np.minimum(r - r0, r1 - r)) + w * .35
        cc = cellpick(c, [hexc(t) for t in tints], seed) * (.88 + .18 * s)[..., None]
        cc = mix(cc, JOINT, ss(.05, .015, e)); hh = ss(.015, .075, e)
        col = np.where(m[..., None], cc, col); h = np.where(m, hh, h)
    lightt = ("#BDB7A6", "#B2AC9C", "#C2BAA8"); mid = ("#A6A294", "#9B988B", "#AEA898")
    ring(0, 1.75, 1, 0, ("#87857B",), 1); ring(1.93, 3.2, 12, .5, lightt, 2); ring(3.2, 3.95, 28, 0, mid, 3)
    ring(4.13, 5.02, 1, 0, ("#87857B",), 4); ring(5.2, 5.6, 48, 0, lightt, 5); ring(5.6, 6.2, 48, .5, mid, 6)
    def bronze(m, seed):
        nonlocal col, h
        b = mix(hexc("#8C6F45"), hexc("#B59660"), stroke(u, v, 18, 18, seed)); b = mix(b, hexc("#7F9080"), ss(.6, .68, fbm(u, v, 10, 10, 3, seed + 1)) * .55)
        col = mix(col, b, m); h = h * (1 - m) + 1.25 * m
    band = lambda a, b: ss(a, a + 2 * px, r) * ss(b, b - 2 * px, r)
    for a, b in ((1.75, 1.93), (3.95, 4.13), (5.02, 5.2)): bronze(band(a, b), int(a * 10))
    # seigaiha wave carving in the dark ring
    k = 40; rows = 3; a = th * k; q = (r - 4.13) / .89 * rows; wave = np.zeros_like(r)
    for i in range(rows + 1, -2, -1):
        f = (a + .5 * (i % 2)) % 1 - .5; d = np.hypot(f * 1.36, (q - i) * .66)
        inside = (d < .72) & (q >= i - .05); wave = np.where(inside, (np.cos(d * 26) > .35).astype(np.float32), wave)
    m = wave * band(4.19, 4.96); col = mix(col, hexc("#A09C8F"), m * .55); h = h + m * .22
    # maple crest
    lf = leaf_mask(x / 1.5, (y + .22) / 1.5); stem = (np.abs(x + .06 * np.sin(y * 3)) < .05) & (y < -.2) & (y > -1.35)
    m = np.maximum(ss(0, 2 * px, lf), stem); bronze(np.maximum(ss(-.05, -.05 + 2 * px, lf), stem * 1.), 140)
    red = mix(hexc("#7F332F"), hexc("#9F4A40"), stroke(u, v, 20, 20, 145)); col = mix(col, red, ss(.02, .02 + 2 * px, lf)); h = h - ss(.02, .03, lf) * .3
    for deg, L in ((0, .95), (42, .85), (-42, .85), (88, .62), (-88, .62)):
        A = math.radians(deg); t = x / 1.5 * math.sin(A) + (y + .22) / 1.5 * math.cos(A); p = np.abs(x / 1.5 * math.cos(A) - (y + .22) / 1.5 * math.sin(A))
        col = mix(col, hexc("#B59660"), ((t > 0) & (t < L) & (p < .014 * (1.2 - t))) * .9)
    # twelve inlaid diamonds
    a = ((th * 12 + .5) % 1 - .5) * 2 * math.pi * r / 12; bronze(ss(0, 2 * px, .17 - np.abs(a) * 1.5 - np.abs(r - 2.56) * .5), 150)
    ck = cracks(u, v, 7, 160, .008); h = h - ck * .15; col = mix(col, JOINT, ck * .25)
    save("T_Medallion", finish(light(col, h, .6, .45), .8, .16))

def T_Shoji(n=512):
    u, v = grid(n); g = hexc("#E6D8B8") * (.86 + .18 * stroke(u, v, 5, 5, 171))[..., None]; g = mix(g, hexc("#CDB48C"), ss(.55, 0, v) * .4)
    m = np.zeros((n, n), np.float32)
    for k, w, t in ((4, .035, u), (6, .035, v)):
        f = (t * k) % 1; m = np.maximum(m, ss(w + .02, w, np.minimum(f, 1 - f)))
    m = np.maximum(m, ss(.055, .045, np.minimum(np.minimum(u, 1 - u), np.minimum(v, 1 - v))))
    m = np.maximum(m, (v < .2).astype(np.float32))
    wood = hexc("#5E4838") * (.85 + .4 * stroke(u, v, 20, 3, 172))[..., None]
    save("T_Shoji", light(mix(g, wood, m), m, .8, .5, 1))

def T_Lantern(n=512):
    u, v = grid(n); rib = np.abs(((v * 11) % 1) - .5) * 2; s = stroke(u, v, 8, 4, 181)
    col = mix(hexc("#A8463A"), hexc("#D98A58"), ss(0, .6, .5 - np.abs(v - .42)) * .8 + s * .15)
    for c in (.25, .75):
        lf = leaf_mask((u - c) / .13, (v - .47) / .24); col = mix(col, hexc("#FFE9B8"), ss(0, .03, lf))
    save("T_Lantern", mix(col, hexc("#6B2F2A"), ss(.8, 1., rib) * .7))

def T_Banner():
    n, m = 512, 1536; u, v = grid(n, m); s = stroke(u, v, 10, 5, 191); fold = np.sin(u * 14 + np.sin(v * 9) * 1.2)
    col = mix(hexc("#7E302D"), hexc("#99443A"), s * .6 + .2 + fold * .15); e = np.minimum(np.minimum(u, 1 - u) * n, np.minimum(v, 1 - v) * m)
    col = mix(col, hexc("#CDB07A"), ((e > 26) & (e < 38)) * .9)
    cream = hexc("#E9DCC0"); X, Y = (u - .5) * n, (v - .74) * m; d = np.hypot(X, Y)
    col = mix(col, cream, ss(152, 149, d) * ss(134, 137, d)); col = mix(col, cream, ss(0, .02, leaf_mask(X / 118, (Y + 18) / 118)))
    for i, y0 in enumerate((.50, .42, .34)):
        yy = (v - y0) * m; brush = (fbm(u, v, 20, 60, 2, 193 + i) - .5) * 14; L = (120, 84, 150)[i]
        col = mix(col, cream, ss(20, 17, np.abs(yy + X * .06 + brush)) * ss(L + 4, L, np.abs(X) + brush))
    wv = np.abs(((u * 6) % 1) - .5) * 60; col = mix(col, hexc("#CDB07A"), ss(8, 5, np.abs((v - .1) * m - wv)))
    col = mix(col, hexc("#CDB07A"), ss(8, 5, np.abs((v - .14) * m - wv)))
    save("T_Banner", col)

def splat(col, a, cx, cy, size, rot, tint, kind):
    n = a.shape[0]; R = int(size * 1.2) + 2; x0, x1, y0, y1 = max(0, int(cx) - R), min(n, int(cx) + R), max(0, int(cy) - R), min(n, int(cy) + R)
    if x1 <= x0 or y1 <= y0: return
    y, x = np.mgrid[y0:y1, x0:x1].astype(np.float32); x = (x + .5 - cx) / size; y = (y + .5 - cy) / size
    c, s = math.cos(rot), math.sin(rot); X, Y = x * c + y * s, -x * s + y * c
    if kind == 0:
        d = leaf_mask(X, Y + .1); vein = np.zeros_like(X)
        for deg in (0, 42, -42, 88, -88):
            A = math.radians(deg); t = X * math.sin(A) + (Y + .1) * math.cos(A); p = np.abs(X * math.cos(A) - (Y + .1) * math.sin(A)); vein = np.maximum(vein, ((t > 0) & (p < .016)) * 1.)
    else: d = .36 * (1 - Y * Y) - np.abs(X); vein = (np.abs(X) < .03) * 1.
    m = ss(-.5 / size, 1.5 / size, d); shade = 1 - .16 * (X > 0) * (d > 0); body = np.asarray(tint)[None, None] * (shade * (1 + .22 * vein))[..., None]
    body = mix(body, body * .7, ss(.05, 0, d) * .5)
    col[y0:y1, x0:x1] = mix(col[y0:y1, x0:x1], body, m); a[y0:y1, x0:x1] = np.maximum(a[y0:y1, x0:x1], m)
def sprig(n, kind, seed, count, size):
    rng = np.random.default_rng(seed); col = np.full((n, n, 3), .6, np.float32); a = np.zeros((n, n), np.float32)
    for i in range(count):
        k = i / count; rad = (rng.random() ** .6) * n * .36 * (1.08 - .45 * k); th = rng.random() * 6.283; sz = n * size * (.8 + .4 * rng.random())
        cx, cy = n / 2 + math.cos(th) * rad, n / 2 + math.sin(th) * rad
        cx, cy = np.clip([cx, cy], sz * 1.05, n - sz * 1.05); val = .5 + .45 * k + rng.random() * .1
        splat(col, a, cx, cy, sz, th - math.pi / 2 + (rng.random() - .5) * 1.4, (val, val * (.86 + .1 * k), val * (.86 + .04 * k)), kind)
    return col, a
def T_Foliage(n=1024):
    """Atlas: three maple sprigs, bottom-right quarter = round shrub leaves."""
    col = np.zeros((n * 2, n * 2, 3), np.float32); a = np.zeros((n * 2, n * 2), np.float32)
    for i, (oy, ox, kind, cnt, size) in enumerate(((0, 0, 0, 330, .070), (n, 0, 0, 290, .076), (n, n, 0, 380, .066), (0, n, 1, 620, .052))):
        c, m = sprig(n, kind, 200 + i, cnt, size); col[oy:oy + n, ox:ox + n] = c; a[oy:oy + n, ox:ox + n] = m
    save("T_Foliage", col, a)
def T_Leaf(n=256):
    col = np.full((n, n, 3), .8, np.float32); a = np.zeros((n, n), np.float32); splat(col, a, n / 2, n * .46, n * .46, 0, (.95, .9, .88), 0); save("T_Leaf", col, a)
def tuft(name, base, lo, hi, n=512):
    rng = np.random.default_rng(230); u, v = grid(n); col = np.full((n, n, 3), .5, np.float32) * hexc(base); a = np.zeros((n, n), np.float32)
    for i in range(46):
        k = i / 46; x0 = .5 + (rng.random() - .5) * .42; H = (.95 - .4 * k) * (.7 + .3 * rng.random()); lean = (x0 - .5) * 1.5 + (rng.random() - .5) * .3
        t = np.clip(v / H, 0, 1); d = .017 * (1 - t ** 1.6) - np.abs(u - (x0 + lean * t * t * .6)); m = ss(0, .003, d) * (v < H)
        c = mix(hexc(lo), hexc(hi), t) * (.8 + .3 * k); col = mix(col, c, m); a = np.maximum(a, m)
    save(name, col, a)
def T_GrassTuft(): tuft("T_GrassTuft", "#868C56", "#5C6640", "#A2A566")
def T_StrawTuft(): tuft("T_StrawTuft", "#B89A5E", "#8C6C3C", "#D9BE82")
def T_Fabric(n=1024):
    """Near-white brushed cloth and skin; characters tint it, so they share the world's brushwork."""
    u, v = grid(n); s = stroke(u, v, 5, 8, 321, 5, .85); fold = fbm(u, v, 7, 3, 3, 322); val = .84 + .08 * s + .06 * fold
    col = np.stack([val, val * .992, val * .98], -1); save("T_Fabric", finish(light(col, s * .3 + fold * .4, .5, .35), .8, .1))

def cloud(name, seed, n=1536, m=768):
    rng = np.random.default_rng(seed); u, v = grid(n, m); x, y = u * 2, v
    x = x + (fbm(u, v, 14, 7, 3, seed) - .5) * .05; y = y + (fbm(u, v, 14, 7, 3, seed + 1) - .5) * .05
    a = np.zeros((m, n), np.float32); col = np.zeros((m, n, 3), np.float32) + hexc("#E6E8EA"); blobs = []
    for i in range(30):
        cx = 1 + (rng.random() - .5) * 1.35; env = max(0, 1 - abs(cx - 1) / .85); R = .06 + .15 * env * rng.random() + .04 * env
        blobs.append((cx, .2 + rng.random() * .42 * env ** 1.2, R))
    for cx, cy, R in sorted(blobs, key=lambda b: -b[1]):   # back (high) to front (low)
        dx, dy = (x - cx) / R, (y - cy) / R; d = np.hypot(dx, dy); e = ss(1, 1 - .02 / R * .5, d)
        l = dy * .85 - dx * .35 + (1 - np.clip(d, 0, 1)) * .15
        c = mix(hexc("#B4C0CC"), hexc("#D9DFE4"), ss(-.55, -.42, l)); c = mix(c, hexc("#F2F2EF"), ss(-.02, .10, l)); c = mix(c, hexc("#FFFFFF"), ss(.5, .6, l))
        col = mix(col, c, e); a = np.maximum(a, e)
    fade = ss(.07, .24, y + (fbm(u, v, 9, 3, 3, seed + 3) - .5) * .12); save(name, mix(hexc("#BCC8D3"), col, ss(.12, .34, y)), a * fade)
def T_CloudA(): cloud("T_CloudA", 301)
def T_CloudB(): cloud("T_CloudB", 322)

# ---------- hero materials, adapted from Poly Haven base textures (CC0, polyhaven.com) ----------
# Only the repainted results live in the project. To repaint, put the 1K diffuse + displacement JPGs of rough_linen, poly_wool_herringbone,
# hessian_230, brown_leather, knitted_fleece and rusty_metal_02 in a folder and set HERO_BASE to it.
def base(name, n=1024):
    im = bpy.data.images.load(os.path.join(os.environ["HERO_BASE"], name + "_1k.jpg")); im.colorspace_settings.name = 'Non-Color'; w, h = im.size; p = np.empty(w * h * 4, np.float32); im.pixels.foreach_get(p); g = p.reshape(h, w, 4)[..., :3].mean(-1)
    y, x = (np.arange(n) + .5) * h / n - .5, (np.arange(n) + .5) * w / n - .5; yi, xi = np.floor(y).astype(int), np.floor(x).astype(int); fy, fx = (y - yi)[:, None], (x - xi)[None]; t = lambda a, b: g[(yi + a) % h][:, (xi + b) % w]
    return ((t(0, 0) * (1 - fx) + t(0, 1) * fx) * (1 - fy) + (t(1, 0) * (1 - fx) + t(1, 1) * fx) * fy).astype(np.float32)
def relief(g, wide=24): d = g - blur(g, wide); return np.clip(d / (d.std() * 2.2), -1, 1)
def painted(h, seed, thread=.12, wear=.07, k=.5):
    """Keep the real weave or grain, but flatten it into a few brushed values the toon bands can carry."""
    u, v = grid(h.shape[1], h.shape[0]); h = blur(h, .8); step = np.round(h * 2.5) / 2.5; val = .85 + thread * (h * .55 + step * .45) + wear * (stroke(u, v, 4, 5, seed, 4, .8) - .5) * 2; return light(np.stack([val, val * .992, val * .98], -1), h * .5 + .5, k, k * .6, .8)
def T_HeroWool(): save("T_HeroWool", painted(relief(base("poly_wool_herringbone_disp")) * .7 + relief(base("poly_wool_herringbone_diff")) * .3, 441, .11))
def T_HeroSilk(): save("T_HeroSilk", painted(relief(base("rough_linen_disp")), 442, .07, .06, .3))
def T_HeroLinen(): save("T_HeroLinen", painted(relief(base("hessian_230_disp")), 443, .15, .09))
def T_HeroKnit(): save("T_HeroKnit", painted(relief(base("knitted_fleece_disp"), 14), 444, .13, .07))
def T_HeroLeather():
    h = relief(base("brown_leather_disp"), 10); wear = ss(.2, .9, relief(base("brown_leather_albedo"), 60)); u, v = grid(1024); crease = ss(.030, .0, np.abs(fbm(u, v, 5, 4, 4, 446) - .5)) * ss(.45, .65, fbm(u, v, 3, 3, 2, 447)); col = painted(h, 445, .09, .12); save("T_HeroLeather", mix(mix(col, col * .62, crease * .4), col * 1.18 + .03, wear * .5))
def T_HeroMetal():
    """Worn plate: rust map becomes pitting, brushed strokes and long scratches on top."""
    rust = ss(.05, .9, -relief(base("rusty_metal_02_diff"), 80)); u, v = grid(1024); br = fbm(u, v, 3, 90, 3, 448); col = np.stack([.82 + .10 * (stroke(u, v, 3, 7, 449, 4, .5) - .5) + .10 * (br - .5)] * 3, -1); col = mix(col, col * hexc("#8E7468"), rust * .75); rng = np.random.default_rng(450)
    for i in range(70):
        x0, y0, q, L = rng.random(), rng.random(), rng.normal() * .5 + (.4 if i % 3 else -1), .03 + .13 * rng.random(); dx, dy = (u - x0 + .5) % 1 - .5, (v - y0 + .5) % 1 - .5; a, b = dx * math.cos(q) + dy * math.sin(q), dy * math.cos(q) - dx * math.sin(q); m = ss(.0016, .0005, np.abs(b)) * ss(L, L * .6, np.abs(a)); col = mix(col, np.ones(3, np.float32), m * .75); col = mix(col, col * .55, ss(.0016, .0005, np.abs(b + .0024)) * ss(L, L * .6, np.abs(a)) * .6)
    save("T_HeroMetal", col)

# ---------- the hero (hand-painted, not tiled) ----------
def T_HeroHaori(w=4096, h=2048):
    """u runs round the coat, v from hem to shoulder: teal silk burning down to ember, maple leaves gathering at the hem."""
    rng = np.random.default_rng(401); u, v = grid(w, h); X, Y = u * 1.9, v * 1.05; s = stroke(u, v, 9, 6, 402, 4, .7); drag = fbm(u, v, 34, 3, 3, 403) - .5; e = v + drag * .16 + (fbm(u, v, 6, 3, 2, 404) - .5) * .10
    col = mix(hexc("#1D4650"), hexc("#2F6A70"), s); col = mix(col, hexc("#15343F"), ss(.75, 1., v) * .5)
    for a, b, c in ((.50, .36, "#34283C"), (.36, .24, "#7E2531"), (.22, .12, "#B8402E"), (.12, .04, "#DE7A38")): col = mix(col, hexc(c) * (.90 + .2 * s[..., None]), ss(a, b, e))
    for i in range(90):
        y = 1.0 * rng.random() ** 1.9 + .03; x = rng.random() * 1.9; r = (.030 + .034 * rng.random()) * (1.25 - .5 * y); q = rng.random() * 6.28; hi = y > .52
        dx = (X - x + .95) % 1.9 - .95; dy = Y - y; k = (np.abs(dx) < r * 1.6) & (np.abs(dy) < r * 1.6)
        if not k.any(): continue
        a, b = (dx[k] * math.cos(q) + dy[k] * math.sin(q)) / r, (-dx[k] * math.sin(q) + dy[k] * math.cos(q)) / r; m = ss(0, .05, leaf_mask(a, b)); vein = ss(.05, .02, np.abs(a)) * .35
        c = hexc(("#3D7F82", "#3D7F82", "#C9793E")[rng.integers(3)] if hi else ("#F2C877", "#F0DDB0", "#E0803C", "#F2C877")[rng.integers(4)]); col[k] = col[k] * (1 - m[:, None]) + (c * (1 - vein[:, None])) * m[:, None]
    g = ss(.034, .030, v); col = mix(col, hexc("#D8A851") * (.88 + .2 * s[..., None]), g); col = mix(col, hexc("#5A1D28"), ss(.004, .001, np.abs(v - .036)) * .9)
    weave = np.tile(relief(base("rough_linen_disp", 512)), (4, 8)); thread = np.tile(relief(base("poly_wool_herringbone_disp", 512)), (4, 8)); gold = ss(.55, .75, col[..., 0]) * ss(.45, .6, col[..., 1])
    col = col * (.95 + .10 * fbm(u, v, 60, 6, 2, 405) + .055 * weave)[..., None]; col = mix(col, col * (1 + .22 * thread[..., None]), gold); st = ss(.0011, .0005, np.abs(v - .050)) * (np.sin(u * 900) > -.2); save("T_HeroHaori", mix(col, hexc("#F2D79A"), st * .9))      # silk weave, embroidered leaves, running stitch

def T_HeroFace(n=2048):
    """Projected straight on in the base head's own space: x -0.13..0.13 m, y -0.18..0.16 m. The sculpt carries the form; this paints skin, lips, lids and warmth."""
    u, v = grid(n); x, y = (u - .5) * .26, v * .34 - .18; ax = np.abs(x); s = stroke(u, v, 7, 7, 411, 4, .8); g = lambda cx, cy, rx, ry: np.exp(-((ax - cx) / rx) ** 2 - ((y - cy) / ry) ** 2)
    col = mix(hexc("#EDB890"), hexc("#F4C8A2"), s); zone = lambda c, m: mix(col, hexc(c), m)
    col = zone("#F8D6B2", ss(.050, .090, y) * .30); col = zone("#D98A72", g(.056, -.040, .026, .018) * .34 + g(0, -.046, .017, .012) * .36 + g(.100, -.030, .012, .034) * .45); col = zone("#C48D78", ss(-.085, -.130, y) * .30 * (1 - .4 * g(0, -.140, .02, .014)))
    ex = np.clip((ax - .0394) / .0170, -1.5, 1.5); up = -.0093 + .0013 * ex + .0080 * (1 - np.abs(ex) ** 2.2); lid = y - up; near = ss(1.35, .85, np.abs(ex)); col = zone("#B26A58", ss(.0065, .0005, lid) * ss(-.004, 0, lid) * near * .55); col = zone("#7E4440", ss(.0009, .0002, np.abs(lid - .0036)) * ss(1.1, .7, np.abs(ex)) * .50); col = zone("#C27C6C", g(.037, -.0185, .018, .0040) * .25 + g(.021, .001, .007, .010) * .40)
    lo = -.0093 + .0013 * ex - .0040 * (1 - np.abs(ex) ** 2.4); col = zone("#8E4C46", ss(.0011, .0003, np.abs(y - lo + .0004)) * ss(1.05, .9, np.abs(ex)) * ss(-.9, .4, ex) * .7); col = zone("#8A4238", g(.0125, -.0585, .0060, .0028) * .6)
    my = -.0912 - .0014 * (ax / .034) ** 2; top = my + .0092 * np.clip(1 - (ax / .0335) ** 1.5, 0, 1) - .0015 * np.exp(-(x / .0045) ** 2); bot = my - .0125 * np.clip(1 - (ax / .0305) ** 2, 0, 1) ** .8; upl = ss(-.0004, .0010, top - y) * ss(-.0004, .0004, y - my); lol = ss(-.0006, .0018, y - bot) * ss(-.0004, .0004, my - y)
    col = zone("#B9695A", upl * .72); col = zone("#CF8571", lol * .55); col = zone("#EBAA92", lol * g(.005, -.0985, .010, .0026) * .5); col = zone("#6A2E2C", ss(.0012, .0004, np.abs(y - my)) * ss(.0345, .0290, ax))
    p = (x + .062) * .92 + (y + .046) * .38; q = (y + .046) * .92 - (x + .062) * .38; col = zone("#B5655A", ss(-.0005, .0005, .0015 * np.clip(1 - (q / .019) ** 2, 0, 1) - np.abs(p)) * (np.abs(q) < .019)); by = .0085 + .0150 * np.clip((ax - .0125) / .044, 0, 1); col = zone("#6E4440", ss(.0060, .0015, np.abs(y - by - .0015)) * ss(.012, .018, ax) * ss(.060, .050, ax) * .70); save("T_HeroFace", col)
def T_HeroEyeball(n=512):
    """The visible cap of one eye, in eyeball radii."""
    u, v = grid(n); x, y = u * 2 - 1, v * 2 - 1; d = np.hypot(x, y); a = np.arctan2(y, x); col = mix(hexc("#F1E8E0"), hexc("#C9B2AC"), np.clip(ss(.35, .85, d) * .6 + ss(.05, .42, y) * .75, 0, 1)); R = .53
    ir = mix(hexc("#6A2414"), hexc("#E08A36"), ss(.32, -.38, y)); ir = mix(ir, hexc("#FFC76E"), ss(.1, .9, np.sin(a * 17 + 2 * np.sin(a * 5))) * ss(R * .95, R * .7, d) * ss(R * .38, R * .55, d) * .45 * ss(.2, -.1, y)); ir = mix(ir, hexc("#2C0E10"), ss(R * .78, R, d) * .85); ir = mix(ir, hexc("#170A0E"), ss(R * .46, R * .40, d)); ir = mix(ir, ir * .35, ss(.06, .36, y) * .8); col = mix(col, ir, ss(R + .012, R - .012, d))
    col = mix(col, hexc("#FFFFFF"), ss(.092, .074, np.hypot(x + .17, y - .15))); col = mix(col, hexc("#FFD9A8"), ss(.055, .040, np.hypot(x - .19, y + .23)) * .8); save("T_HeroEyeball", col)
def T_HeroHair(w=512, h=1024):
    """v runs root to tip: ink black, a broken sheen, then ember tips."""
    u, v = grid(w, h); st = fbm(u, v, 14, 2, 3, 421); zig = (np.abs((u * 5 + .3 * np.sin(v * 9)) % 1 - .5) - .25) * .34; e = v + zig + (st - .5) * .16
    col = mix(hexc("#1B1722"), hexc("#322A3A"), ss(.40, .66, st)); col = mix(col, hexc("#6B6480"), ss(.030, .018, np.abs(v + zig * .7 - .30)) * .75)
    for a, b, c in ((.60, .68, "#5E1B28"), (.70, .77, "#B0322B"), (.84, .93, "#EE8A3E")): col = mix(col, hexc(c) * (.88 + .24 * st[..., None]), ss(a, b, e))
    save("T_HeroHair", col)

def T_HeroBlade(w=512, h=2048):
    """u spine to edge, v guard to tip: dark folded steel, a flame-shaped temper line, ember-tinted edge."""
    u, v = grid(w, h); s = stroke(u, v, 4, 12, 431, 4, .8); wave = .030 * np.sin(v * 58) + .022 * np.sin(v * 131 + 1) + .05 * (fbm(u * 0 + .5, v, 2, 14, 3, 432) - .5); e = u - .70 + wave
    col = mix(hexc("#2C3142"), hexc("#454D61"), s); col = mix(col, hexc("#7E2A30"), ss(-.10, -.02, e) * .85); col = mix(col, hexc("#E8773F"), ss(-.022, -.008, e)); col = mix(col, hexc("#F6D9B4"), ss(.010, .030, e)); col = mix(col, hexc("#EEF1F4"), ss(.12, .22, e))
    col = mix(col, hexc("#6D7488"), ss(.018, .008, np.abs(u - .035)) * .8); save("T_HeroBlade", col)

for k, f in list(globals().items()):
    if k.startswith("T_") and callable(f) and (not ONLY or k in ONLY): f()
