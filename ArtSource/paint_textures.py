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
WARM, COOL = hexc("#FFF1DC"), hexc("#3B2F57")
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

STONE = [hexc(c) for c in ("#B9AEBB", "#A99FB2", "#C6B9BC", "#9C93AC", "#B3A5B0")]
MOSS = hexc("#7E9468")

# ---------- surfaces ----------
def T_Flagstone(n=2048):
    u, v = grid(n); w = (fbm(u, v, 12, 12, 4, 3) - .5) * .022
    e, cid = voronoi(u + w, v - w, 7, 11)
    rng = np.random.default_rng(4); tilt = rng.random((49, 2)) - .5
    chip = (fbm(u, v, 24, 24, 3, 8) - .5) * .05
    h = ss(.018, .075, e + chip) * (1 + .12 * stroke(u, v, 6, 10, 21))
    cr = cracks(u, v, 5, 31); h = h - cr * .22
    col = cellpick(cid, STONE, 5)
    col = col * (.88 + .2 * stroke(u, v, 5, 14, 41, 4))[..., None]
    col = mix(col, hexc("#C9B7AE"), ss(.6, .75, fbm(u, v, 4, 4, 4, 61)) * .35)
    joint = ss(.06, .02, e + chip); col = mix(col, hexc("#7D7289"), joint)
    mo = ss(.54, .64, fbm(u, v, 5, 5, 4, 71)) * ss(.16, .03, e + chip * 1.6)
    col = mix(col, MOSS * (.8 + .35 * stroke(u, v, 30, 30, 9))[..., None], mo * .85); h = h + mo * .3
    save("T_Flagstone", light(col, h, .7, .55))

def T_Slab(n=1024):
    u, v = grid(n); w = (fbm(u, v, 14, 14, 3, 3) - .5) * .008
    e, cid = bricks(u + w, v + w, 2, 4, 12, .12)
    chip = (fbm(u, v, 20, 20, 3, 8) - .5) * .06
    h = ss(.025, .085, e + chip) * (1 + .1 * stroke(u, v, 10, 6, 22)) - cracks(u, v, 5, 77) * .16
    col = cellpick(cid, [hexc("#D3C6C4"), hexc("#C4B8BD"), hexc("#CDBDB8"), hexc("#BBB0BB")], 9)
    col = col * (.9 + .16 * stroke(u, v, 12, 4, 42))[..., None]
    col = mix(col, hexc("#85798E"), ss(.07, .02, e + chip))
    save("T_Slab", light(col, h, .7, .6))

def T_Masonry(n=1024):
    u, v = grid(n); w = (fbm(u, v, 10, 10, 3, 3) - .5) * .02
    e, cid = bricks(u + w, v + w, 4, 4, 23, .28, .45)
    chip = (fbm(u, v, 18, 18, 3, 8) - .5) * .12
    h = ss(.02, .17, e + chip) * (1 + .15 * stroke(u, v, 8, 8, 22))
    col = cellpick(cid, [hexc(c) for c in ("#8D84A0", "#7C7492", "#9A8FA4", "#857A93")], 19)
    col = col * (.86 + .24 * stroke(u, v, 7, 10, 43))[..., None]
    col = mix(col, hexc("#423A58"), ss(.09, .02, e + chip))
    mo = ss(.56, .66, fbm(u, v, 5, 5, 4, 72)) * ss(.2, .04, e + chip)
    col = mix(col, MOSS * .85, mo * .7)
    save("T_Masonry", light(col, h, 1.1))

def T_Granite(n=1024):
    u, v = grid(n); h = stroke(u, v, 5, 5, 51, 5, .5) * .5 - cracks(u, v, 4, 52) * .6 + fbm(u, v, 16, 16, 3, 53) * .3
    col = mix(hexc("#A298AE"), hexc("#C8BDC2"), stroke(u, v, 6, 9, 54))
    col = mix(col, hexc("#8E86A2"), ss(.6, .64, fbm(u, v, 40, 40, 2, 55)) * .5)
    col = mix(col, MOSS, ss(.62, .7, fbm(u, v, 4, 4, 4, 56)) * .5)
    save("T_Granite", light(col, h, .8, .6, 2))

def T_Plaster(n=1024):
    u, v = grid(n); s = stroke(u, v, 4, 7, 61, 4, .6); h = s * .22 + fbm(u, v, 20, 20, 3, 62) * .12 - cracks(u, v, 4, 63, .007) * .5
    col = mix(hexc("#EAD9BF"), hexc("#F8ECD6"), s)
    col = mix(col, hexc("#D9BFB0"), ss(.57, .63, fbm(u, v, 3, 5, 5, 64)) * .55)
    save("T_Plaster", light(col, h, .7, .6))

def T_Wood(n=1024):
    """Neutral planks, grain along V; tinted per material."""
    u, v = grid(n); k = 4; p = np.floor(u * k).astype(int); f = u * k - p
    rng = np.random.default_rng(7); tone = rng.random(k).astype(np.float32)[p]; off = (rng.integers(0, 9, k) / 9).astype(np.float32)[p]
    v2 = v + off; w = (fbm(u, v2, 4, 2, 3, 66) - .5) * .05
    grain = stroke(u + w, v2, 26, 2, 67, 4, .6); fine = fbm(u + w * 1.4, v2, 90, 3, 2, 68)
    edge = np.minimum(f, 1 - f); h = ss(.015, .07, edge) + grain * .22 + fine * .16
    val = .70 + .16 * tone + .16 * grain - .14 * ss(.58, .72, fine)
    col = np.stack([val * 1.02, val * .97, val * .97], -1)
    col = mix(col, hexc("#4A3450"), ss(.03, .008, edge) * .9)
    save("T_Wood", light(col, h, .8, .7))

def T_RoofTile(n=1024):
    """Neutral kawara courses: 4 tiles across, 4 courses down the slope (V up)."""
    u, v = grid(n); k = 4; x = u * k; c = np.floor(x).astype(int) % k; fx = x - np.floor(x)
    y = v * k + .05 * np.sin(fx * math.pi); r = np.floor(y).astype(int) % k; fy = y - np.floor(y)
    rnd = np.random.default_rng(3).random((k, k)).astype(np.float32)[r, c]
    lip = ss(0, .08, fy); s = stroke(u, v, 9, 7, 81)
    val = .74 + .16 * rnd + .12 * s
    col = np.stack([val, val, val * 1.02], -1)
    col = mix(col, hexc("#FFF6E6"), ss(.05, .09, fy) * ss(.17, .11, fy) * .55)      # worn, catching front lip
    col = mix(col, hexc("#3E3458"), ss(.05, .0, fy) * .85)                          # gap
    col = mix(col, col * .62 + COOL * .08, ss(.72, 1., fy) * .8)                    # shade cast by course above
    col = mix(col, hexc("#A9C08A"), ss(.62, .7, fbm(u, v, 4, 4, 4, 83)) * .22)
    save("T_RoofTile", light(col, lip * .3 + s * .15, .7, .5))

def T_Bark(n=1024):
    u, v = grid(n); w = (fbm(u, v, 5, 3, 4, 91) - .5) * .16
    ridge = np.abs(vnoise(u + w, v + w * .5, 12, 3, 92) - .5) * 2; ridge = ridge * .7 + .3 * np.abs(vnoise(u + w * 1.3, v, 26, 6, 93) - .5) * 2
    h = ss(.05, .55, ridge); s = stroke(u + w, v, 14, 4, 94)
    col = mix(hexc("#6C6382"), hexc("#CFC6CE"), h * .75 + s * .25)
    knots = ss(.64, .72, fbm(u, v, 5, 4, 3, 95)); col = mix(col, hexc("#584C6B"), knots * .6)
    save("T_Bark", light(col, h, .9, .7))

def T_Rock(n=1024):
    u, v = grid(n); s = stroke(u, v, 3, 9, 101, 5, .3); h = s + .4 * stroke(u, v, 9, 20, 102, 4)
    col = mix(hexc("#77709A"), hexc("#B7AAC4"), s)
    save("T_Rock", light(col, h * .6, 1., .5))

def T_Grass(n=1024):
    u, v = grid(n); s = stroke(u, v, 10, 16, 111, 5, .3)
    col = mix(hexc("#5C7A62"), hexc("#9DB37A"), s); col = mix(col, hexc("#C9BE82"), ss(.58, .66, fbm(u, v, 5, 5, 4, 112)) * .5)
    save("T_Grass", light(col, s * .4, .7, .4))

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
        cc = mix(cc, hexc("#5A506E"), ss(.05, .015, e)); hh = ss(.015, .075, e)
        col = np.where(m[..., None], cc, col); h = np.where(m, hh, h)
    lightt = ("#CFC2C4", "#C2B6BE", "#D6C9C6"); dark = ("#857A9A", "#786E90", "#9085A2"); mid = ("#AEA2B4", "#A297AC", "#B8ABB8")
    ring(0, 1.75, 1, 0, ("#7A6E92",), 1); ring(1.93, 3.2, 12, .5, lightt, 2); ring(3.2, 3.95, 28, 0, mid, 3)
    ring(4.13, 5.02, 1, 0, ("#6F6589",), 4); ring(5.2, 5.6, 48, 0, lightt, 5); ring(5.6, 6.2, 48, .5, mid, 6)
    def bronze(m, seed):
        nonlocal col, h
        b = mix(hexc("#A8713A"), hexc("#E8B65C"), stroke(u, v, 18, 18, seed)); b = mix(b, hexc("#6E9C8C"), ss(.6, .68, fbm(u, v, 10, 10, 3, seed + 1)) * .55)
        col = mix(col, b, m); h = h * (1 - m) + 1.25 * m
    band = lambda a, b: ss(a, a + 2 * px, r) * ss(b, b - 2 * px, r)
    for a, b in ((1.75, 1.93), (3.95, 4.13), (5.02, 5.2)): bronze(band(a, b), int(a * 10))
    # seigaiha wave carving in the dark ring
    k = 40; rows = 3; a = th * k; q = (r - 4.13) / .89 * rows; wave = np.zeros_like(r)
    for i in range(rows + 1, -2, -1):
        f = (a + .5 * (i % 2)) % 1 - .5; d = np.hypot(f * 1.36, (q - i) * .66)
        inside = (d < .72) & (q >= i - .05); wave = np.where(inside, (np.cos(d * 26) > .35).astype(np.float32), wave)
    m = wave * band(4.19, 4.96); col = mix(col, hexc("#A79BBB"), m * .8); h = h + m * .35
    # maple crest
    lf = leaf_mask(x / 1.5, (y + .22) / 1.5); stem = (np.abs(x + .06 * np.sin(y * 3)) < .05) & (y < -.2) & (y > -1.35)
    m = np.maximum(ss(0, 2 * px, lf), stem); bronze(np.maximum(ss(-.05, -.05 + 2 * px, lf), stem * 1.), 140)
    red = mix(hexc("#A2283C"), hexc("#D8434A"), stroke(u, v, 20, 20, 145)); col = mix(col, red, ss(.02, .02 + 2 * px, lf)); h = h - ss(.02, .03, lf) * .3
    for deg, L in ((0, .95), (42, .85), (-42, .85), (88, .62), (-88, .62)):
        A = math.radians(deg); t = x / 1.5 * math.sin(A) + (y + .22) / 1.5 * math.cos(A); p = np.abs(x / 1.5 * math.cos(A) - (y + .22) / 1.5 * math.sin(A))
        col = mix(col, hexc("#E8B65C"), ((t > 0) & (t < L) & (p < .014 * (1.2 - t))) * .9)
    # twelve inlaid diamonds
    a = ((th * 12 + .5) % 1 - .5) * 2 * math.pi * r / 12; bronze(ss(0, 2 * px, .17 - np.abs(a) * 1.5 - np.abs(r - 2.56) * .5), 150)
    ck = cracks(u, v, 7, 160, .008); h = h - ck * .15; col = mix(col, hexc("#5A506E"), ck * .25)
    save("T_Medallion", light(col, h, .9, .8))

def T_Shoji(n=512):
    u, v = grid(n); g = hexc("#FFE3AE") * (.86 + .18 * stroke(u, v, 5, 5, 171))[..., None]; g = mix(g, hexc("#F2A66C"), ss(.55, 0, v) * .45)
    m = np.zeros((n, n), np.float32)
    for k, w, t in ((4, .035, u), (6, .035, v)):
        f = (t * k) % 1; m = np.maximum(m, ss(w + .02, w, np.minimum(f, 1 - f)))
    m = np.maximum(m, ss(.055, .045, np.minimum(np.minimum(u, 1 - u), np.minimum(v, 1 - v))))
    m = np.maximum(m, (v < .2).astype(np.float32))
    wood = hexc("#5C2E3A") * (.85 + .4 * stroke(u, v, 20, 3, 172))[..., None]
    save("T_Shoji", light(mix(g, wood, m), m, .8, .5, 1))

def T_Lantern(n=512):
    u, v = grid(n); rib = np.abs(((v * 11) % 1) - .5) * 2; s = stroke(u, v, 8, 4, 181)
    col = mix(hexc("#D94438"), hexc("#FF9A5E"), ss(0, .6, .5 - np.abs(v - .42)) * .8 + s * .15)
    for c in (.25, .75):
        lf = leaf_mask((u - c) / .13, (v - .47) / .24); col = mix(col, hexc("#FFE9B8"), ss(0, .03, lf))
    save("T_Lantern", mix(col, hexc("#7A1F30"), ss(.8, 1., rib) * .7))

def T_Banner():
    n, m = 512, 1536; u, v = grid(n, m); s = stroke(u, v, 10, 5, 191); fold = np.sin(u * 14 + np.sin(v * 9) * 1.2)
    col = mix(hexc("#27305E"), hexc("#3F4F8C"), s * .6 + .2 + fold * .15); e = np.minimum(np.minimum(u, 1 - u) * n, np.minimum(v, 1 - v) * m)
    col = mix(col, hexc("#EAC27A"), ((e > 26) & (e < 38)) * .9)
    cream = hexc("#F8E9CF"); X, Y = (u - .5) * n, (v - .74) * m; d = np.hypot(X, Y)
    col = mix(col, cream, ss(152, 149, d) * ss(134, 137, d)); col = mix(col, cream, ss(0, .02, leaf_mask(X / 118, (Y + 18) / 118)))
    for i, y0 in enumerate((.50, .42, .34)):
        yy = (v - y0) * m; brush = (fbm(u, v, 20, 60, 2, 193 + i) - .5) * 14; L = (120, 84, 150)[i]
        col = mix(col, cream, ss(20, 17, np.abs(yy + X * .06 + brush)) * ss(L + 4, L, np.abs(X) + brush))
    wv = np.abs(((u * 6) % 1) - .5) * 60; col = mix(col, hexc("#EAC27A"), ss(8, 5, np.abs((v - .1) * m - wv)))
    col = mix(col, hexc("#EAC27A"), ss(8, 5, np.abs((v - .14) * m - wv)))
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
    for i, (oy, ox, kind, cnt, size) in enumerate(((0, 0, 0, 120, .125), (n, 0, 0, 100, .14), (n, n, 0, 140, .115), (0, n, 1, 260, .085))):
        c, m = sprig(n, kind, 200 + i, cnt, size); col[oy:oy + n, ox:ox + n] = c; a[oy:oy + n, ox:ox + n] = m
    save("T_Foliage", col, a)
def T_Leaf(n=256):
    col = np.full((n, n, 3), .8, np.float32); a = np.zeros((n, n), np.float32); splat(col, a, n / 2, n * .46, n * .46, 0, (.95, .9, .88), 0); save("T_Leaf", col, a)
def T_GrassTuft(n=512):
    rng = np.random.default_rng(230); u, v = grid(n); col = np.full((n, n, 3), .5, np.float32) * hexc("#8FA86C"); a = np.zeros((n, n), np.float32)
    for i in range(46):
        k = i / 46; x0 = .5 + (rng.random() - .5) * .42; H = (.95 - .4 * k) * (.7 + .3 * rng.random()); lean = (x0 - .5) * 1.5 + (rng.random() - .5) * .3
        t = np.clip(v / H, 0, 1); d = .017 * (1 - t ** 1.6) - np.abs(u - (x0 + lean * t * t * .6)); m = ss(0, .003, d) * (v < H)
        c = mix(hexc("#4E6B58"), hexc("#B9CB82"), t) * (.8 + .3 * k); col = mix(col, c, m); a = np.maximum(a, m)
    save("T_GrassTuft", col, a)

def cloud(name, seed, n=1536, m=768):
    rng = np.random.default_rng(seed); u, v = grid(n, m); x, y = u * 2, v
    x = x + (fbm(u, v, 14, 7, 3, seed) - .5) * .05; y = y + (fbm(u, v, 14, 7, 3, seed + 1) - .5) * .05
    a = np.zeros((m, n), np.float32); col = np.zeros((m, n, 3), np.float32) + hexc("#F6DCE6"); blobs = []
    for i in range(30):
        cx = 1 + (rng.random() - .5) * 1.35; env = max(0, 1 - abs(cx - 1) / .85); R = .06 + .15 * env * rng.random() + .04 * env
        blobs.append((cx, .2 + rng.random() * .42 * env ** 1.2, R))
    for cx, cy, R in sorted(blobs, key=lambda b: -b[1]):   # back (high) to front (low)
        dx, dy = (x - cx) / R, (y - cy) / R; d = np.hypot(dx, dy); e = ss(1, 1 - .02 / R * .5, d)
        l = dy * .85 - dx * .35 + (1 - np.clip(d, 0, 1)) * .15
        c = mix(hexc("#BBA6D6"), hexc("#E9CBE0"), ss(-.55, -.42, l)); c = mix(c, hexc("#FFF1F0"), ss(-.02, .10, l)); c = mix(c, hexc("#FFFFFF"), ss(.5, .6, l))
        col = mix(col, c, e); a = np.maximum(a, e)
    fade = ss(.07, .24, y + (fbm(u, v, 9, 3, 3, seed + 3) - .5) * .12); save(name, mix(hexc("#C6AEDA"), col, ss(.12, .34, y)), a * fade)
def T_CloudA(): cloud("T_CloudA", 301)
def T_CloudB(): cloud("T_CloudB", 322)

for k, f in list(globals().items()):
    if k.startswith("T_") and callable(f) and (not ONLY or k in ONLY): f()
