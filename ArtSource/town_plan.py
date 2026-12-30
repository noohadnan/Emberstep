"""The town's plan: streets, blocks, districts, who lives and works where. Everything else reads it.

  python3 ArtSource/town_plan.py [picture.svg]      writes ArtSource/town_plan.json and checks it (overlaps, blocked streets, walking routes)

A walled castle town on a street grid, seen from the duel plaza in the middle:
  north  shrine approach and precinct      west  market street and market square      east  dojo yard, then the craftsmen's quarter
  south  a canal with docks and bridges, the teahouse garden and quiet homes behind it
Main avenues (6 m) lead to the gates, streets (3.8 m) divide the wards, lanes (2.6 m) run between the houses. Houses always front a street.
Yaw as in Unity; buildings and props face -Z at yaw 0, people face +Z. Then: build_town_props.py -- City_Floor, and AssembleTown.cs.
"""
import json, math, os, random, re, sys
HERE = os.path.dirname(os.path.abspath(__file__)); rnd = random.Random(41)
WALL, CANAL, CANAL_END = 89.0, -43.5, 76.0
MAIN, STREET, LANE = 3.0, 1.9, 1.3
# axis the street runs along, its line, from, to, half width
STREETS = [("z", 0, -90, 90, MAIN), ("x", 0, -90, 90, MAIN)]
for s in (-1, 1): STREETS += [("z", s * 23.7, -66.1, 71.6, STREET), ("z", s * 45.3, -66.1, 71.6, LANE), ("z", s * 66.9, -38, 54.7, STREET)]
STREETS += [("x", 20, -82, 82, STREET), ("x", -20, -82, 82, STREET), ("x", 37.4, -66.9, 66.9, LANE), ("x", 54.7, -66.9, 66.9, STREET), ("x", 71.6, -45.3, 45.3, LANE), ("x", -38, -76, 76, 1.4), ("x", -49, -70, 70, 1.4), ("x", -66.1, -45.3, 45.3, LANE)]
GREEN = [(-20, 20, 60, 86, .45), (27, 43, -64, -52, .75), (-43, -27, 40, 51, .5), (-86, 86, 86, 90, .7)]
WARDS = {      # roof and plaster of each ward, so you can tell where you are
    "market": ("#8A5A48", "#FFF0D8"), "craft": ("#6A6460", "#E8D8C0"), "homes": ("#6F7F82", "#FFF8EA"), "canal": ("#56707E", "#EEF0E6"), "shrine": ("#5E7F74", "#FFF8EA"), "garden": ("#7C8460", "#F8F0DC")}

def street_distance(s, X, Z):
    import numpy as np
    axis, c, a, b, hw = s; along, off = (Z, X) if axis == "z" else (X, Z); return np.hypot(off - c, np.maximum(0, np.maximum(a - along, along - b)))
def on_street(x, z, skip=-1):
    for i, (axis, c, a, b, hw) in enumerate(STREETS):
        along, off = (z, x) if axis == "z" else (x, z)
        if i != skip and abs(off - c) < hw + .1 and a - .1 < along < b + .1: return True
    return False
def street_spans(s):
    """A street with the duel floor and the canal cut out."""
    axis, c, a, b, hw = s; cuts = []
    if c == 0: cuts.append((-5.9, 5.9))
    if axis == "z": cuts.append((CANAL - 4.0, CANAL + 4.0))
    out = [(a, b)]
    for u, v in cuts: out = [q for p, r in out for q in ((p, min(r, u)), (max(p, v), r)) if q[1] - q[0] > .5]
    return out

class Solids(list):
    """Everything that takes up room, indexed by 8 m squares so checks only look nearby."""
    def __init__(s): super().__init__(); s.cells = {}
    def append(s, b):
        super().append(b); r = math.hypot(b[2], b[3]) / 2
        for i in range(int((b[0] - r) // 8), int((b[0] + r) // 8) + 1):
            for j in range(int((b[1] - r) // 8), int((b[1] + r) // 8) + 1): s.cells.setdefault((i, j), []).append(b)
    def near(s, b):
        r = math.hypot(b[2], b[3]) / 2 + .6; seen = {}
        for i in range(int((b[0] - r) // 8), int((b[0] + r) // 8) + 1):
            for j in range(int((b[1] - r) // 8), int((b[1] + r) // 8) + 1):
                for q in s.cells.get((i, j), ()): seen[id(q)] = q
        return seen.values()

# ---------- sizes: what each model blocks on the ground ----------
BIG = {"Machiya_Tall": (7.2, 5.8), "Machiya_Shop": (8.6, 6.0), "Machiya_House": (7.8, 5.8), "Rowhouse_Strip": (16.2, 5.6), "Garden_Compound": (11.6, 9.8), "Shrine_Hall": (13.0, 8.6), "Pagoda_North": (10.6, 7.8), "Pavilion_West": (9.8, 7.2), "Dojo_East": (9.6, 7.0), "Teahouse_South": (9.2, 6.8), "Watchtower": (5.8, 5.8), "Forge_Stall": (5.2, 3.6)}
TALL = {"Machiya_Tall": 9, "Machiya_Shop": 6.4, "Machiya_House": 5, "Rowhouse_Strip": 7.6, "Garden_Compound": 5, "Shrine_Hall": 6.4, "Pagoda_North": 7, "Pavilion_West": 6, "Dojo_East": 6, "Teahouse_South": 5.2, "Watchtower": 9, "Forge_Stall": 2.8}
SMALL = {"Market_Stall_A": (3.4, 2.1), "Market_Stall_B": (3.4, 2.1), "Tea_Stall": (3.6, 2.6), "Handcart": (1.3, 2.2), "Cafe_Table": (1.9, 1.9), "Rest_Bench": (1.9, .5), "Notice_Board": (2.15, .4), "Signpost": (.5, .5), "Stone_Lantern": (1.0, 1.0), "Nobori_Banner": (.4, .4), "Weapon_Rack": (2.35, .8), "Training_Props": (4.2, 1.5), "Clutter_Firewood": (3.6, 1.0), "Clutter_Sacks": (4.0, .9), "Potted_Plants_A": (1.7, .8), "Potted_Plants_B": (1.7, .8), "Town_Well": (2.6, 2.6), "Chozuya": (4.0, 3.0), "Street_Clutter_Pack": (2.6, 1.4), "Stone_Planter_Cluster": (2.8, 1.5), "Maple_A": (3.2, 3.2), "Maple_B": (3.2, 3.2), "Maple_Wild": (.9, .9), "Tree_Green": (.9, .9), "Bazaar_Canopy_Row": None}
SOFT = {"Street_Flags", "Alley_Clothesline", "Fallen_Leaves_Patch", "Torii_Gate", "District_Arch", "Fallen_Leaves", "Ground_Scatter"}
for w, d, solid, name in re.findall(r"@piece\(([\d.]+), ([\d.]+)(, False)?\)\ndef (\w+)", open(os.path.join(HERE, "build_town_props.py")).read()):
    n = "_".join(q.capitalize() for q in name.split("_"))
    if solid: SOFT.add(n)
    SMALL[n] = (float(w), float(d))
HIGH = {"Cat_Nap": .9, "Rest_Bench": .5, "Go_Table": .6, "Washing_Spot": .4, "Cafe_Table": 1., "Canal_Bank": 0, "Canal_Dock": 0}

out = {"buildings": [], "props": [], "people": [], "walkers": [], "solids": []}; solids = Solids(); issues = []; count = {}
rot = lambda x, z, yaw: (x * math.cos(math.radians(yaw)) + z * math.sin(math.radians(yaw)), -x * math.sin(math.radians(yaw)) + z * math.cos(math.radians(yaw)))
def corners(b): x, z, w, d, yaw = b[:5]; return [(x + p, z + q) for p, q in (rot(a * w / 2, c * d / 2, yaw) for a, c in ((-1, -1), (1, -1), (1, 1), (-1, 1)))]
def overlap(a, b, gap=0.):
    if math.hypot(a[0] - b[0], a[1] - b[1]) > (math.hypot(a[2], a[3]) + math.hypot(b[2], b[3])) / 2 + gap: return False
    for yaw in (a[4], b[4]):
        for ax in (rot(1, 0, yaw), rot(0, 1, yaw)):
            p, q = [c[0] * ax[0] + c[1] * ax[1] for c in corners(a)], [c[0] * ax[0] + c[1] * ax[1] for c in corners(b)]
            if max(p) + gap <= min(q) or max(q) + gap <= min(p): return False
    return True
def blocks_street(b, keep):
    """Does a thing reach into the part of a street that must stay walkable?"""
    for axis, c, a, e, hw in STREETS:
        w = 2 * (hw * keep); s = (c, (a + e) / 2, w, e - a, 0) if axis == "z" else ((a + e) / 2, c, e - a, w, 0)
        if overlap(b, s): return True
    return math.hypot(b[0], b[1]) - math.hypot(b[2], b[3]) / 2 < 12.4
def put(model, x, z, yaw=0, must=False, ward="", keep=.8, scale=1., gap=.04, y=0.):
    size = BIG.get(model) or SMALL.get(model); b = None
    if size and model not in SOFT:
        b = (x, z, size[0] * scale, size[1] * scale, yaw, TALL.get(model, HIGH.get(model, 2.2)))
        bad = next((s for s in solids.near(b) if overlap(b, s, gap)), None)
        if bad or blocks_street(b, keep) or max(math.hypot(*c) for c in corners(b)) > WALL:
            if must: issues.append(f"{model} at {x:.1f},{z:.1f} does not fit ({'hits ' + bad[6] if bad else 'street or wall'})")
            else: return False
        solids.append(b + (model,))
        if b[5] > 0: out["solids"].append(dict(x=round(x, 3), z=round(z, 3), w=b[2], d=b[3], yaw=yaw, h=b[5]))
    count[model] = count.get(model, 0) + 1
    out["buildings" if model in BIG or model in ("Torii_Gate", "District_Arch") else "props"].append(dict(model=model, x=round(x, 3), y=y, z=round(z, 3), yaw=round(yaw % 360, 2), scale=scale, ward=ward)); return True
PEOPLE_R = .32
GROUP = [0]; groups = [0]
def person(who, act, x, z, yaw, holds="None", must=True, y=0., size=0., still=False):
    b = (x, z, .5, .5, 0)
    if not still and any(overlap(b, s) for s in solids.near(b)): (issues.append(f"{who} at {x:.1f},{z:.1f} stands inside something") if must else None); return False
    if math.hypot(x, z) > 87.5: return False
    if any(math.hypot(p["x"] - x, p["z"] - z) < .7 for p in out["people"]): return False
    out["people"].append(dict(group=GROUP[0], who=who, act=act, holds=holds, x=round(x, 3), y=y, z=round(z, 3), yaw=round(yaw % 360, 1), size=size, still=still)); return True
look = lambda x, z, tx, tz: math.degrees(math.atan2(tx - x, tz - z))
def chat(x, z, whos, r=.62, turn=None):
    """People standing together, one or two talking, the rest listening."""
    turn = rnd.random() * 360 if turn is None else turn
    spots = [(w, x + r * math.sin(math.radians(turn + 360 * i / len(whos))), z + r * math.cos(math.radians(turn + 360 * i / len(whos)))) for i, w in enumerate(whos)]
    if any(any(overlap((a, b, .5, .5, 0), s) for s in solids.near((a, b, .5, .5))) for _, a, b in spots): return False
    if any(math.hypot(p["x"] - a, p["z"] - b) < .75 for p in out["people"] for _, a, b in spots) or any(math.hypot(a, b) > 86 for _, a, b in spots): return False
    groups[0] += 1; GROUP[0] = groups[0]
    for i, (w, a, b) in enumerate(spots): person(w, ("town_talk_a", "town_listen", "town_talk_b")[i % 3], a, b, look(a, b, x, z) + rnd.uniform(-12, 12), must=False)
    GROUP[0] = 0; return True
def bench(x, z, yaw, whos=(), must=False):
    if not put("Rest_Bench", x, z, yaw, must): return False
    for i, w in enumerate(whos): dx, dz = rot((-.45, .45)[i] if len(whos) > 1 else 0, .02, yaw); person(w, ("town_sit_talk", "town_sit")[i % 2], x + dx, z + dz, yaw + 180 + ((25, -25)[i] if len(whos) > 1 else 0), still=True)
    return True
FOLK = ["Villager", "Woman", "Villager", "Woman", "Elder", "Traveller", "Worker", "Merchant", "Child"]
folk = lambda *no: rnd.choice([f for f in FOLK if f not in no])

# ---------- the fixed places ----------
def plaza():
    for m, x, z, yaw in (("Maple_A", 14.6, 11.6, 20), ("Maple_B", -14.6, 11.6, 200), ("Maple_B", 14.6, -11.6, 75), ("Maple_A", -14.6, -11.6, 140)): put(m, x, z, yaw, True)
    for a in (0, 90, 180, 270):
        for s in (-1, 1): x, z = rot(s * 4.0, 13.6, a); put("Stone_Lantern", x, z, a, True); x, z = rot(s * 5.4, 14.0, a); put("Nobori_Banner", x, z, a, True)
    for m, x, z, yaw in (("Notice_Board", 8.2, 15.6, 0), ("Tea_Stall", -9.4, 15.6, 0), ("Market_Stall_A", 17.6, 6.6, 90), ("Market_Stall_B", -17.8, 6.6, 270), ("Market_Stall_A", -17.8, -6.6, 270), ("Goods_Dango", 9.6, -15.9, 180), ("Goods_Masks", 7.2, -15.9, 180), ("Fire_Buckets", -8.2, -16.0, 180), ("Stone_Planter_Cluster", 18.2, -6.2, 90)): put(m, x, z, yaw, True)
    bench(12.0, 15.9, 0, ("Elder", "Woman"), True); bench(-12.2, -15.9, 180, ("Villager",), True); bench(11.8, 9.3, 230, ("Traveller",), False)
    person("Merchant", "town_sell", -9.6, 14.75, 180, still=True); person("Merchant", "town_sell", 17.9, 6.6, 270, still=True); person("Woman", "town_sell", -18.1, 6.6, 90, still=True); person("Merchant", "town_tidy", -18.1, -6.6, 90, still=True); person("Woman", "town_sell", 11.5, -15.9, 0)
    person("Villager", "town_look", 7.8, 14.5, 0); person("Traveller", "town_look", 8.9, 14.3, -8); person("Child", "town_look", 9.7, -14.4, 180); person("Woman", "town_listen", 10.6, -14.2, 165); person("Child", "town_look", 7.1, -14.6, 180)
    for x, z, w in ((-16.6, -3.4, ("Woman", "Villager", "Elder")), (13.8, -14.6, ("Worker", "Villager")), (-5.0, 17.0, ("Woman", "Child")), (16.8, 9.8, ("Merchant", "Villager", "Woman")), (-14.8, 15.2, ("Traveller", "Woman")), (5.4, -16.6, ("Villager", "Worker", "Woman"))): chat(x, z, w)
    for x, z in ((-13.4, 2.6), (-12.9, 4.3), (13.2, -2.2), (12.8, -5.0), (3.2, 13.3), (-3.0, -13.2)): person(folk("Merchant"), rnd.choice(("town_listen", "town_look", "town_talk_b")), x, z, look(x, z, 0, 0) + rnd.uniform(-10, 10), must=False)      # watching the duels
    chat(-15.6, 3.6, ("Villager", "Woman", "Child")); chat(15.4, -4.3, ("Elder", "Villager")); person("Sweeper", "town_sweep", -13.2, 8.2, 140, "Broom")
    for x, z, yaw in ((-3.9, 18.0, 180), (3.9, 18.0, 180)): person("Guard", "town_guard", x, z, yaw, "Staff")
    for x, z, yaw in ((-6.7, 13.0, 15), (6.7, -13.0, 195), (-13.6, -7.0, 285), (13.6, 7.0, 105)): put("Signpost", x, z, yaw, True)
    for m, x, z, yaw in (("Cafe_Table", 17.8, 1.6 + 2.6, 0), ("Street_Clutter_Pack", -18.6, -13.6, 270), ("Stone_Planter_Cluster", 18.6, 15.0, 90), ("Stone_Planter_Cluster", -18.8, 13.6, 270), ("Handcart", 16.6, -15.4, 60), ("Potted_Plants_A", -5.6, 16.3, 0), ("Potted_Plants_B", 12.6, -16.4, 180), ("Go_Table", -11.8, 9.2 + 3.2, 0), ("Cat_Nap", -16.4, 15.9, 0)): put(m, x, z, yaw)
    for x, z, yaw in ((-20.6, 0, 90), (20.6, 0, 270), (0, -20.2, 180)): put("District_Arch", x, z, yaw)
def shrine():
    for z in (4.6, 22.0, 39.0): put("Torii_Gate", 0, z - 0, 0)
    put("Pagoda_North", 0, 78.2, 0, False) or solids.append((0, 78.2, 10.6, 7.8, 0, 7, "Pagoda_North"))
    out["buildings"].append(dict(model="Pagoda_North", x=0, y=0., z=78.2, yaw=0, scale=1., ward="shrine")); out["solids"].append(dict(x=0, z=78.2, w=10.6, d=7.8, yaw=0, h=7))
    put("Shrine_Hall", -14.9, 77.4, 0, True, "shrine"); put("Shrine_Hall", 14.9, 77.4, 0, True, "shrine")
    put("Chozuya", -8.6, 60.2, 0, True, "shrine"); put("Ema_Rack", 8.2, 59.6, 0, True); put("Ema_Rack", 11.4, 59.6, 0, True); put("Incense_Burner", 4.3, 68.6, 0, True); put("Market_Stall_B", 17.2, 62.4, 90, True); put("Jizo_Shrine", -18.6, 60.4, 270, True); put("Jizo_Shrine", -18.6, 62.0, 270, True)
    for z in (59.2, 62.6, 66.0): [put("Stone_Lantern", s * 4.2, z, 0, True) for s in (-1, 1)]
    for m, x, z in (("Maple_Wild", -12.8, 65.8), ("Maple_Wild", 12.6, 65.6), ("Maple_Wild", -19.4, 66.8), ("Tree_Green", 19.4, 66.6)): put(m, x, z, rnd.random() * 360)
    bench(-13.6, 59.2, 0, ("Elder", "Elder"), True); [person(w, "town_pray", x, 72.9, 0) for w, x in (("Woman", -1.0), ("Villager", .5))]; person("Elder", "town_pray", -17.4, 60.5, 270); person("Woman", "town_look", 8.4, 58.5, 0); person("Traveller", "town_look", 11.2, 58.4, 0); person("Woman", "town_sell", 17.5, 62.4, 270, still=True); person("Sweeper", "town_sweep", -8.6, 66.2, 200, "Broom"); person("Sweeper", "town_sweep", 9.2, 64.2, 60, "Broom"); person("Villager", "town_look", -8.6, 58.1, 0); chat(-15.6, 63.4, ("Woman", "Child")); person("Child", "town_look", 13.4, 63.4, 210)
    for z in (62, 68): put("Fallen_Leaves_Patch", rnd.uniform(-9, 9), z, rnd.random() * 360)
def market_square():
    """Stalls in rows round a well, west of the plaza."""
    put("Pavilion_West", -35, 12.9, 0, True, "market"); put("Town_Well", -35, -6.4, 0, True)
    rows = [("Market_Stall_A", -41.6, 5.6, 270), ("Market_Stall_B", -41.6, 10.2, 270), ("Market_Stall_A", -28.4, 5.6, 90), ("Goods_Fish", -27.7, 9.6, 90), ("Goods_Vegetables", -42.3, -5.2, 270), ("Goods_Pottery", -42.3, -8.6, 270), ("Market_Stall_B", -41.6, -12.6, 270), ("Goods_Cloth", -27.7, -5.2, 90), ("Goods_Umbrellas", -27.6, -8.6, 90), ("Market_Stall_A", -28.4, -12.6, 90), ("Goods_Baskets", -38.4, -16.2, 180), ("Goods_Vegetables", -34.9, -16.1, 180), ("Goods_Sake", -31.7, -16.1, 180), ("Goods_Dango", -36.6, -12.0, 0), ("Goods_Fish", -33.2, -12.0, 0)]
    for m, x, z, yaw in rows:
        put(m, x, z, yaw, True); f = rot(0, -1, yaw); side = rot(1, 0, yaw); w, d = SMALL[m]
        if m.startswith("Market"): person(rnd.choice(("Merchant", "Woman")), rnd.choice(("town_sell", "town_tidy")), x - f[0] * .32, z - f[1] * .32, yaw + 180, still=True)
        else: person(rnd.choice(("Merchant", "Woman")), "town_sell", x + side[0] * (w / 2 + .38) + f[0] * .1, z + side[1] * (w / 2 + .38) + f[1] * .1, yaw + 180, must=False)
        for q in (-.55, .6):
            if rnd.random() < .6: person(folk("Merchant"), rnd.choice(("town_look", "town_talk_b", "town_listen")), x + f[0] * (d / 2 + .6) + side[0] * q, z + f[1] * (d / 2 + .6) + side[1] * q, yaw + rnd.uniform(-15, 15), must=False)
    put("Handcart", -38.6, 6.0, 30, True); put("Cafe_Table", -31.6, 6.4, 0, True); put("Clutter_Sacks", -35.0, 8.6, 0, True); put("Chickens", -38.6, -7.4, 20); put("Toys", -31.6, -9.6, 0); chat(-38.7, -5.0, ("Woman", "Woman", "Villager")); person("Woman", "town_tidy", -35, -4.7, 180, must=False); person("Child", "town_look", -31.9, -8.9, 130, must=False); person("Child", "town_talk_b", -31.0, -8.7, 230, must=False)
def dojo_yard():
    put("Dojo_East", 35, 13.0, 0, True, "craft"); put("Weapon_Rack", 28.0, 13.6, 90, True); put("Weapon_Rack", 42.2, 13.6, 270, True); put("Training_Props", 28.0, 7.2, 90, True); put("Training_Props", 42.0, 7.2, 270, True)
    put("Shrine_Hall", 35.4, -12.4, 180, True, "craft"); put("Weapon_Rack", 28.0, -6.4, 0, True); bench(42.0, -6.0, 90, ("Villager",), True); put("Stone_Lantern", 30.2, 8.0, 0, True); put("Stone_Lantern", 39.8, 8.0, 0, True); put("Maple_Wild", 42.2, -16.0, 10)
    for x in (32.4, 37.6): person("Guard", "town_guard", x, 8.6, 180, "Staff")
    [person("Villager", "town_listen", x, 5.4, 0, must=False) for x in (33.4, 35, 36.6)]; person("Elder", "town_talk_a", 35, 7.4, 180); chat(31.2, -6.0, ("Guard", "Villager"))
def workyard():
    """Forge, kiln and joiners share a yard in the craftsmen's quarter."""
    put("Forge_Stall", 51.0, 33.2, 0, True, "craft"); put("Kiln", 60.6, 33.4, 0, True); put("Carpenter_Bench", 55.8, 28.2, 0, True); put("Carpenter_Bench", 61.6, 26.0, 90, True); put("Clutter_Firewood", 55.8, 34.6, 0, True); put("Goods_Pottery", 57.0, 24.0, 0, True); put("Handcart", 49.2, 27.0, 200, True); put("Rice_Bales", 49.2, 24.2, 0, False); put("Broken_Cart", 52.4, 25.0, 15, True)
    person("Smith", "town_hammer", 51.2, 32.75, 270, "None", y=.34, still=True); person("Worker", "town_tidy", 55.8, 29.4, 180); person("Worker", "town_hammer", 60.2, 26.0, 90); person("Merchant", "town_look", 59.4, 31.5, 25); person("Worker", "town_talk_a", 53.9, 31.0, 240); person("Villager", "town_listen", 53.0, 30.3, 60); person("Child", "town_look", 50.2, 29.9, 15)
def dye_yard():
    for z in (-26.2, -30.0): put("Dye_Racks", -31.4, z, 0, True); put("Dye_Racks", -38.4, z + .3, 0, True)
    put("Washing_Spot", -34.8, -33.8, 180, True); put("Washing_Spot", -31.4, -33.8, 180, True); put("Goods_Cloth", -40.6, -34.2, 0, True); put("Clutter_Firewood", -29, -23.9, 0, False); person("Woman", "town_tidy", -34.9, -32.7, 180); person("Woman", "town_tidy", -31.4, -32.7, 180); person("Worker", "town_look", -34.9, -28.0, 90); person("Merchant", "town_sell", -38.7, -34.4, 180); person("Woman", "town_tidy", -28.2, -28.1, 270)
def tea_garden():
    put("Teahouse_South", 35.4, -59.4, 180, True, "garden")
    for x, z, yaw in ((30.0, -54.2, 15), (33.6, -53.6, 70), (37.4, -53.6, 140), (41.0, -54.4, 30)): put("Cafe_Table", x, z, yaw, True)
    for x, z, m in ((28.0, -62.6, "Maple_Wild"), (42.4, -62.4, "Maple_Wild"), (28.0, -57.4, "Tree_Green"), (42.6, -57.8, "Maple_Wild")): put(m, x, z, rnd.random() * 360)
    put("Stone_Planter_Cluster", 29.4, -60.2, 90); put("Go_Table", 31.0, -57.0, 0, False); put("Stone_Lantern", 39.4, -52.6, 0, False); person("Woman", "town_sell", 35.4, -55.2, 0); chat(35.5, -52.6, ("Elder", "Woman")); put("Fallen_Leaves_Patch", 36, -56, 80)
def canal():
    x = -CANAL_END + 4
    while x < CANAL_END:
        near = min(abs(x - c) for c in (-45.3, -23.7, 0, 23.7, 45.3)); dock = any(abs(x - c) < .1 for c in (-56, -32, 12 - 4, 32, 56)); out["props"].append(dict(model="Canal_Dock" if dock else "Canal_Bank", x=x, y=0., z=CANAL, yaw=0, scale=1., ward="")); x += 8
    for i, c in enumerate((-45.3, -23.7, 0, 23.7, 45.3)): out["props"].append(dict(model="Bridge_Narrow" if c else "Bridge_Wide", x=c, y=0., z=CANAL, yaw=0, scale=1., ward=""))
    xs = [-CANAL_END, -45.3, -23.7, 0, 23.7, 45.3, CANAL_END]      # the water is closed off between bridges, bridge rails included
    for i in range(6): a = xs[i] + (0 if i == 0 else 3.45 if xs[i] == 0 else 1.85); b = xs[i + 1] - (0 if i == 5 else 3.45 if xs[i + 1] == 0 else 1.85); out["solids"].append(dict(x=(a + b) / 2, z=CANAL, w=b - a, d=8.5, yaw=0, h=1.3)); solids.append(((a + b) / 2, CANAL, b - a, 8.5, 0, 1.3, "canal"))
    for s in (-1, 1): out["props"].append(dict(model="Water_Gate", x=s * (CANAL_END + .6), y=0., z=CANAL, yaw=0, scale=1., ward="")); out["solids"].append(dict(x=s * (CANAL_END + .6), z=CANAL, w=2, d=8.7, yaw=0, h=2)); solids.append((s * (CANAL_END + .6), CANAL, 2, 8.7, 0, 2, "Water_Gate"))
    for x, z, yaw in ((-56.4, -42.6, 88), (-34.6, -45.2, 93), (9.0, -42.4, 90), (31.4, -42.6, 87), (56, -44.8, 95), (-12.6, -45.2, 91)): out["props"].append(dict(model="Boat_Cargo", x=x, y=-.52, z=z, yaw=yaw, scale=1., ward=""))
    for x in range(-72, 73, 8):
        if min(abs(x - c) for c in (-45.3, -23.7, 0, 23.7, 45.3)) > 3: put("Street_Lamp", x + .5, CANAL + 4.55, 0, keep=.5); put("Street_Lamp", x - 3, CANAL - 4.55, 0, keep=.5)

# ---------- blocks of houses ----------
XS = [(4.2, 20.6), (26.8, 43.2), (47.4, 63.8), (70.0, 86.4)]; ZN = [(4.2, 16.9), (23.1, 35.3), (39.5, 51.6), (57.8, 69.5), (73.7, 86.0)]; ZS = [(-16.9, -4.2), (-35.3, -23.1), (-64.0, -51.6), (-84.0, -68.2)]
GOODS = {"market": ["Goods_Vegetables", "Goods_Fish", "Goods_Cloth", "Goods_Pottery", "Goods_Sake", "Goods_Baskets", "Goods_Umbrellas", "Goods_Dango", "Goods_Masks"], "craft": ["Goods_Pottery", "Goods_Baskets", "Goods_Umbrellas", "Clutter_Firewood", "Goods_Sake"], "canal": ["Rice_Bales", "Goods_Fish", "Goods_Sake", "Street_Clutter_Pack", "Goods_Baskets"], "shrine": ["Goods_Dango", "Goods_Masks", "Goods_Umbrellas", "Goods_Cloth", "Goods_Pottery"], "garden": ["Potted_Plants_A", "Potted_Plants_B", "Goods_Dango"], "homes": ["Potted_Plants_A", "Potted_Plants_B", "Fire_Buckets", "Washing_Spot", "Cat_Nap", "Rest_Bench", "Clutter_Firewood"]}
HOME = ["Potted_Plants_A", "Potted_Plants_B", "Fire_Buckets", "Cat_Nap", "Washing_Spot", "Rest_Bench", "Broken_Cart"]
doors = []
def dress(x, z, yaw, w, d, ward, busy):
    """Life along a house front: goods and their seller on a street, pots, buckets and benches on a lane."""
    f, r = rot(0, -1, yaw), rot(1, 0, yaw); at = lambda a, b: (x + r[0] * a + f[0] * (d / 2 + b), z + r[1] * a + f[1] * (d / 2 + b)); shop = busy and ward != "homes"
    if shop: out["props"].append(dict(model="Noren_Front", x=round(at(0, -.02)[0], 3), y=0., z=round(at(0, -.02)[1], 3), yaw=yaw, scale=1., ward="")); q = at(-w * .42, .05); out["props"].append(dict(model="Sign_Hanging", x=round(q[0], 3), y=0., z=round(q[1], 3), yaw=yaw, scale=1., ward=""))
    spots = [-w * .31, w * .31] if w < 12 else [-w * .38, -w * .13, w * .13, w * .38]
    for i, a in enumerate(spots):
        m = rnd.choice(GOODS[ward] if shop and (i % 2 == 0 or rnd.random() < .45) else HOME); s = SMALL[m]
        if s[1] > (1.35 if busy else .95): continue
        px, pz = at(a, s[1] / 2 + .06)
        if m == "Rest_Bench": bench(px, pz, yaw, rnd.sample(("Elder", "Woman", "Villager", "Worker"), rnd.choice((1, 2)))) ; continue
        if not put(m, px, pz, yaw, keep=.72): continue
        if m.startswith("Goods"):
            side = -1 if a > 0 else 1; person(rnd.choice(("Merchant", "Woman", "Merchant", "Elder")), rnd.choice(("town_sell", "town_sell", "town_tidy")), *at(a + side * (s[0] / 2 + .4), .45), yaw + 180, must=False)
            if rnd.random() < .55: person(folk("Merchant"), rnd.choice(("town_look", "town_listen", "town_talk_b")), *at(a + rnd.uniform(-.5, .5), s[1] + .65), yaw + rnd.uniform(-14, 14), must=False)
def pocket(x, z, yaw, w, d, ward):
    """A gap between houses: a small yard with something going on."""
    f, r = rot(0, -1, yaw), rot(1, 0, yaw); at = lambda a, b: (x + r[0] * a - f[0] * b, z + r[1] * a - f[1] * b); kind = rnd.choice(("laundry", "garden", "game", "well", "store") if ward != "canal" else ("store", "laundry", "store")); P = lambda m, a, b, t=0: put(m, *at(a, b), yaw + t); T = rnd.choice(("Maple_Wild", "Tree_Green")); N = lambda w_, act, a, b, t, **k: person(w_, act, *at(a, b), yaw + t, must=False, **k)
    P(T, -w * .30, d * .30, rnd.random() * 90)
    if kind == "laundry": P("Laundry_Frame", .6, .9); P("Washing_Spot", -1.6, -.8, 10); N("Woman", "town_tidy", -1.5, .1, 180); N("Woman", "town_talk_b", .4, -.2, 0); P("Chickens", 1.6, -1.2)
    elif kind == "garden": P("Vegetable_Patch", -.6, .2); P("Vegetable_Patch", 1.9, .2); N("Elder", "town_tidy", .6, -1.3, 0); P("Bamboo_Fence", .9, 2.2); N("Child", "town_look", 2.0, -1.2, 10)
    elif kind == "game":
        if P("Go_Table", .4, .2): q = at(.4 - .72, .2); person("Elder", "town_sit", *q, yaw + 90, still=True); q = at(.4 + .72, .2); person("Villager", "town_sit_talk", *q, yaw + 270, still=True); N("Villager", "town_look", .4, 1.4, 180)
        P("Potted_Plants_A", 2.6, 1.8); P("Toys", -1.9, -.9); N("Child", "town_listen", -1.6, .1, 170); N("Child", "town_talk_b", -2.6, -.4, 80)
    elif kind == "well": P("Town_Well", .9, .6); N("Woman", "town_tidy", .9, -1.3, 0); N("Villager", "town_talk_a", -.9, -.6, 60); P("Washing_Spot", -2.2, .2, 90); P("Cat_Nap", 2.9, -1.2)
    else: P("Rice_Bales", 1.7, 1.6); P("Street_Clutter_Pack", -1.0, 1.7); P("Handcart", 2.2, -.8, 70); P("Clutter_Sacks", -.4, .2) ; N("Worker", "town_tidy", -.4, -1.0, 0); N("Worker", "town_talk_a", .8, -1.0, 200)
INSET = {5.6: (0., .1), 7.8: (.4, .4)}      # how far the wall stands inside the blocked ground: ends, back (row houses, Machiya_House; .3 for the rest)
def ends(x, z, yaw, w, d, ward):
    """Whatever wall can be seen from a street or yard gets something to look at."""
    r, f = rot(1, 0, yaw), rot(0, -1, yaw)
    e, k = INSET[5.6] if d == 5.6 else INSET.get(w, (.3, .3))
    for side, reach, inset, turn in ((1, w / 2, e, 270), (-1, w / 2, e, 90), (0, d / 2, k, 180)):
        n = (r[0] * side, r[1] * side) if side else (-f[0], -f[1]); WALLS.append((x + n[0] * (reach - inset), z + n[1] * (reach - inset), n, yaw + turn, ward))
WALLS = []
def walls():
    kinds = {"market": ["Wall_Notices", "Wall_Banners", "Wall_Window", "Wall_Banners", "Wall_Tools"], "craft": ["Wall_Tools", "Wall_Woodstore", "Wall_Window", "Wall_Notices"], "garden": ["Wall_Ivy", "Wall_Window"], "shrine": ["Wall_Banners", "Wall_Ivy", "Wall_Window"]}; before = None
    for x, z, n, yaw, ward in WALLS:
        if any(overlap((x + n[0] * 1.2, z + n[1] * 1.2, .5, .5, 0), s) for s in solids.near((x + n[0] * 1.2, z + n[1] * 1.2, .5, .5)) if s[6] in BIG) or math.hypot(x, z) > 86: continue
        m = rnd.choice([k for k in kinds.get(ward, ["Wall_Window", "Wall_Ivy", "Wall_Tools", "Wall_Woodstore", "Wall_Window"]) if k != before]); before = m
        if m == "Wall_Woodstore" and not put(m, x + n[0] * .82, z + n[1] * .82, yaw, keep=.75): m = "Wall_Window"
        elif m == "Wall_Woodstore": out["props"][-1].update(x=round(x + n[0] * .32, 3), z=round(z + n[1] * .32, 3)); continue
        put(m, x + n[0] * .02, z + n[1] * .02, yaw)
        for a in (-1.9, 1.9):
            g = rnd.choice(("Fire_Buckets", "Potted_Plants_A", "Potted_Plants_B", "Cat_Nap", "Washing_Spot")); px, pz = x + n[0] * (.36 + SMALL[g][1] / 2) + n[1] * a, z + n[1] * (.36 + SMALL[g][1] / 2) - n[0] * a
            if rnd.random() < .6: put(g, px, pz, yaw, keep=.75)
KINDS = {"market": ["Machiya_Shop", "Machiya_Tall", "Machiya_Shop"], "craft": ["Machiya_House", "Machiya_Shop", "Machiya_Tall"], "homes": ["Machiya_House", "Machiya_House", "Machiya_Tall"], "canal": ["Machiya_Tall", "Machiya_House", "Machiya_Shop"], "shrine": ["Machiya_Shop", "Machiya_House"], "garden": ["Machiya_House", "Machiya_Shop"]}
last = [None]
def row(x0, x1, zf, yaw, ward, busy, along="x", pockets=.22):
    """Houses shoulder to shoulder, fronts on the line zf."""
    L = x1 - x0; s = 1 if yaw in (0, 90) else -1; u = x0
    def spot(mid, d): return (mid, zf + s * d / 2) if along == "x" else (zf + s * d / 2, mid)
    if L > 16 and rnd.random() < (.30 if ward in ("homes", "canal") else .12):
        x, z = spot((x0 + x1) / 2, 5.6)
        if put("Rowhouse_Strip", x, z, yaw, False, ward, 1.0): dress(x, z, yaw, 16.2, 5.6, ward, busy); ends(x, z, yaw, 16.2, 5.6, ward); return
    gap_at = rnd.choice((0, 1)) if rnd.random() < pockets else -1; i = 0
    while x1 - u > 7.1:
        if i == gap_at: w = min(7.4, x1 - u); x, z = spot(u + w / 2, 5.6); pocket(x, z, yaw, w, 5.6, ward); u += w; i += 1; continue
        fit = [m for m in KINDS[ward] if BIG[m][0] <= x1 - u + .05]; two = [m for m in fit if x1 - u - BIG[m][0] >= 7.2]
        if not fit: fit = ["Machiya_Tall"]
        if x1 - u > 14.4 and two: fit = two
        m = rnd.choice([q for q in fit if q != last[0]] or fit); last[0] = m; w, d = BIG[m]; w2 = min(w + .3, x1 - u + .1); x, z = spot(u + w / 2, d)
        if put(m, x, z, yaw, False, ward, 1.0): (dress(x, z, yaw, w, d, ward, busy), ends(x, z, yaw, w, d, ward))
        elif x1 - u > 4: put(rnd.choice(("Tree_Green", "Maple_Wild")), *spot(u + 3.5, 5), rnd.random() * 360)
        u += w2; i += 1
def ward_of(sx, i, j, south):
    if south: return "canal" if j == 1 else "garden" if sx > 0 and i <= 1 else "homes" if j else ("market" if sx < 0 else "craft")
    if i == 0: return "shrine" if j else "market"
    if sx < 0: return "market" if j <= 1 else "homes"
    return "craft" if j <= 1 else "homes"
def blocks():
    open_ = {(1, 0, 0, False), (-1, 0, 0, False), (1, 0, 0, True), (-1, 0, 0, True), (1, 0, 3, False), (-1, 0, 3, False), (1, 0, 4, False), (-1, 0, 4, False), (1, 1, 0, False), (1, 1, 0, True), (-1, 1, 0, False), (-1, 1, 0, True), (1, 2, 1, False), (-1, 1, 1, True), (1, 1, 2, True)}
    for south in (False, True):
        for j, (z0, z1) in enumerate(ZS if south else ZN):
            for sx in (-1, 1):
                for i, (a, b) in enumerate(XS):
                    if (sx, i, j, south) in open_: continue
                    x0, x1 = (a, b) if sx > 0 else (-b, -a); ward = ward_of(sx, i, j, south); busy_s = south and j <= 1 or not south and (z0 < 25 or j == 3) or ward == "shrine"; busy_n = j <= 2 and not (not south and j == 1) or ward in ("shrine", "market")
                    if i == 3:      # against the wall: a single row looking inwards
                        row(z0, z1, sx * 70.0, 90 if sx > 0 else 270, ward, True, "z", .3); continue
                    if j == (3 if south else 4): row(x0, x1, z1 if south else z0, 180 if south else 0, ward, False, "x", .3); continue
                    row(x0, x1, z0, 0, ward, busy_s); row(x0, x1, z1, 180, ward, busy_n)

def outskirts():
    """The ring along the wall: homes with their backs to it, kitchen gardens, wood yards and groves."""
    for r_ in (85.4, 78.6):
        for i in range(120):
            a = i * 3.0; near = min(a % 90, 90 - a % 90)
            if near < 7 or rnd.random() < .25: continue
            x, z = r_ * math.sin(math.radians(a)), r_ * math.cos(math.radians(a)); m = rnd.choice(("Machiya_House", "Machiya_House", "Machiya_Tall", "Machiya_Shop"))
            if put(m, x, z, a, False, "homes" if abs(x) < 60 else "market" if x < 0 else "craft", 1.0, gap=.5): dress(x, z, a, *BIG[m], "homes", False); ends(x, z, a, *BIG[m], "homes")
    yard = ["Vegetable_Patch", "Laundry_Frame", "Maple_Wild", "Tree_Green", "Clutter_Firewood", "Vegetable_Patch", "Bamboo_Fence", "Chickens", "Tree_Green", "Rice_Bales", "Broken_Cart", "Clutter_Sacks", "Street_Clutter_Pack", "Maple_Wild", "Tree_Green"]; beds = []
    spots = [(x, z) for x in range(-86, 87, 2) for z in range(-86, 87, 2) if 60 < math.hypot(x, z) < 86.5 and not (abs(x) < 22 and z > 55)]; rnd.shuffle(spots)
    for x, z in spots:
        if on_street(x, z) or any(math.dist((x, z), b) < 3.3 for b in beds): continue
        a = math.degrees(math.atan2(x, z)); f = rot(0, -1, a)
        for m in rnd.sample(yard, 3):
            w, d = (3.4, 3.4) if m in ("Maple_Wild", "Tree_Green") else SMALL[m]; room = (x, z, w + .4, d + .7, a)
            if any(overlap(room, s) for s in solids.near(room)) or blocks_street(room, 1.0) or not put(m, x, z, a + rnd.uniform(-8, 8), keep=1.0): continue
            beds.append((x, z))
            if m in ("Vegetable_Patch", "Laundry_Frame", "Clutter_Firewood", "Rice_Bales") and rnd.random() < .35: person({"Vegetable_Patch": "Elder", "Laundry_Frame": "Woman"}.get(m, "Worker"), "town_tidy", x + f[0] * (d / 2 + .5), z + f[1] * (d / 2 + .5), a, must=False)
            if m == "Chickens" and rnd.random() < .7: person("Child", "town_look", x + f[0] * 1.2, z + f[1] * 1.2, a, must=False)
            break

# ---------- gates, streets, people on the move ----------
def edge():
    for x, z, yaw in ((0, 92.8, 0), (0, -92.8, 180), (92.8, 0, 90), (-92.8, 0, 270)):
        out["buildings"].append(dict(model="Town_Gate", x=x, y=0., z=z, yaw=yaw, scale=1., ward=""))
        for s in (-1, 1): r = rot(s * 4.1, 0, yaw); out["solids"].append(dict(x=x + r[0], z=z + r[1], w=3.6, d=4.6, yaw=yaw, h=4.4)); g = rot(s * 3.9, -6.2, yaw); person("Guard", "town_guard", x + g[0], z + g[1], yaw + 180, "Staff", must=False)
    for i in range(48):
        a = i * 7.5; near = min(a % 90, 90 - a % 90)
        if near < 3.5: continue
        x, z = 93 * math.sin(math.radians(a)), 93 * math.cos(math.radians(a)); out["buildings"].append(dict(model="Town_Wall_Segment", x=round(x, 3), y=0., z=round(z, 3), yaw=a, scale=1., ward="")); out["solids"].append(dict(x=round(x, 3), z=round(z, 3), w=12.6, d=1.8, yaw=a, h=5.2))
    for a in (45, 135, 225, 315): out["buildings"].append(dict(model="Watchtower", x=round(92 * math.sin(math.radians(a)), 3), y=0., z=round(92 * math.cos(math.radians(a)), 3), yaw=a, scale=1., ward=""))
    for i in range(84):
        a = i * 360 / 84 + rnd.uniform(-1.7, 1.7); near = min(a % 90, 90 - a % 90); r = (104 if near < 7 else 97) + rnd.random() * 13; out["props"].append(dict(model="Maple_Wild" if i % 3 == 0 else "Tree_Green", x=round(r * math.sin(math.radians(a)), 2), y=-.15, z=round(r * math.cos(math.radians(a)), 2), yaw=rnd.random() * 360, scale=1.15 + rnd.random() * .55, ward="outside"))
def street_things():
    for q, yaw in enumerate((0, 90, 180, 270)):
        for l in range(24, 88, 7):
            if yaw == 180 and abs(l + CANAL) < 6 or yaw == 0 and l > 56: continue
            x, z = rot(0, l, yaw); put("Street_Flags" if (l // 7) % 2 else "Alley_Clothesline", x, z, yaw)
        for l in (27.5, 43, 58.5, 80):
            for s in (-1, 1): x, z = rot(s * 3.5, l, yaw); put("Stone_Lantern", x, z, yaw, keep=.95)
        for l, s in ((30, 1), (50, -1), (62, 1), (76, -1)): x, z = rot(s * 2.2, l, yaw); rnd.random() < .8 and put("Handcart", x, z, yaw + rnd.uniform(-12, 12), keep=.4)
    for axis, c, a, b, hw in STREETS[2:]:
        l = a + 7 + rnd.random() * 4
        while l < b - 5:
            x, z = (c, l) if axis == "z" else (l, c)
            if not any(ax != axis and abs(l - c2) < 4 for ax, c2, *_ in STREETS) and abs(z - CANAL) > 8: put("Alley_Clothesline" if hw < 1.5 or rnd.random() < .5 else "Street_Flags", x, z, 0 if axis == "z" else 90)
            l += rnd.uniform(9, 14)
        for l in [a + k for k in range(4, int(b - a) - 3, 6)]:      # corners and edges
            s = rnd.choice((-1, 1)); m = rnd.choice(("Fire_Buckets", "Potted_Plants_B", "Street_Lamp", "Street_Clutter_Pack", "Cat_Nap", "Jizo_Shrine", "Street_Lamp", "Stone_Planter_Cluster")); off = c + s * (hw + SMALL[m][1] / 2 + .05); x, z = (off, l) if axis == "z" else (l, off); put(m, x, z, (90 if s > 0 else 270) if axis == "z" else (0 if s > 0 else 180), keep=.85)
    spots = [(s1 * 23.7, z) for s1 in (-1, 1) for z in (20, 54.7, -20, -38)] + [(s1 * 45.3, z) for s1 in (-1, 1) for z in (20, 37.4, -20, -49)] + [(s1 * 66.9, z) for s1 in (-1, 1) for z in (20, 37.4, -20)] + [(1.6, 47), (-1.6, 30), (52, 1.7), (-54, -1.7), (72, -1.7), (-74, 1.8), (1.7, -30), (-1.7, -57), (-1.7, -74)]
    for x, z in spots: chat(x + rnd.uniform(-.8, .8), z + rnd.uniform(-.6, .6), [folk() for _ in range(rnd.choice((2, 2, 3)))])
def clear(p, q, r=.36):
    n = max(1, int(math.dist(p, q) / .4))
    for i in range(n + 1):
        x, z = p[0] + (q[0] - p[0]) * i / n, p[1] + (q[1] - p[1]) * i / n
        for s in solids.near((x, z, 2 * r, 2 * r)):
            if overlap((x, z, 2 * r, 2 * r, 0), s): return s
        if math.hypot(x, z) < 13: return ("duel plaza",)
    return None
def routes(n=54):
    """Everyone walks round a few blocks and keeps to one side of the street, so people pass each other instead of meeting head-on."""
    V = [s for s in STREETS if s[0] == "z"]; H = [s for s in STREETS if s[0] == "x"]; seen = 0; tries = 0; used = []
    people = [(p["x"], p["z"]) for p in out["people"]]
    while seen < n and tries < 6000:
        tries += 1; a, b = sorted(rnd.sample(V, 2), key=lambda s: s[1]); c, d = sorted(rnd.sample(H, 2), key=lambda s: s[1])
        if not (b[1] - a[1] < 70 and d[1] - c[1] < 62 and max(a[2], b[2]) <= c[1] and min(a[3], b[3]) >= d[1] and max(c[2], d[2]) <= a[1] and min(c[3], d[3]) >= b[1]): continue
        way = rnd.choice((1, -1)); o = lambda s: (s[4] * .5 if s[4] < 2.5 else 1.7) * way
        P = [(a[1] + o(a), c[1] + o(c)), (b[1] - o(b), c[1] + o(c)), (b[1] - o(b), d[1] - o(d)), (a[1] + o(a), d[1] - o(d))]
        if any(clear(P[i], P[(i + 1) % 4]) for i in range(4)): continue
        key = (a[1], b[1], c[1], d[1], way)
        if used.count(key) >= 2: continue
        used.append(key); P = P if way > 0 else P[::-1]
        # step round people who stand talking in the street
        lens = [math.dist(P[i], P[(i + 1) % 4]) for i in range(4)]; t = rnd.random() * sum(lens); k = 0
        while t > lens[k]: t -= lens[k]; k += 1
        f = t / lens[k]; start = (P[k][0] + (P[(k + 1) % 4][0] - P[k][0]) * f, P[k][1] + (P[(k + 1) % 4][1] - P[k][1]) * f)
        who = rnd.choice(("Villager", "Woman", "Villager", "Woman", "Traveller", "Porter", "Elder", "Worker", "Child", "Guard", "Porter", "Merchant")); walk = {"Porter": "town_carry"}.get(who, "town_walk"); speed = {"Elder": .8, "Porter": 1.0, "Child": 1.15, "Guard": 1.15}.get(who, rnd.uniform(1.02, 1.3))
        out["walkers"].append(dict(who=who, walk=walk, speed=round(speed, 2), next=(k + 1) % 4, x=round(start[0], 3), z=round(start[1], 3), route=[dict(x=round(p[0], 3), z=round(p[1], 3)) for p in P])); seen += 1
    gone = {p["group"] for p in out["people"] if p["group"] and any(near(p, w["route"]) for w in out["walkers"])}      # a group moves as one: nobody is left talking to the air
    keep = [p for p in out["people"] if p["still"] or not (p["group"] in gone or any(near(p, w["route"]) for w in out["walkers"]))]; dropped = len(out["people"]) - len(keep); out["people"] = keep; return dropped
def mingle(n=34):
    """People who stopped to talk, wherever nobody walks through them."""
    made = 0
    for _ in range(4000):
        axis, c, a, b, hw = rnd.choice(STREETS); l = rnd.uniform(a + 2, b - 2); off = rnd.uniform(-hw, hw); x, z = (c + off, l) if axis == "z" else (l, c + off)
        if math.hypot(x, z) < 14.5 or math.hypot(x, z) > 80 or abs(z - CANAL) < 5.5 or any(near(dict(x=x, z=z), w["route"], 1.35) for w in out["walkers"]) or any(p["group"] and math.hypot(p["x"] - x, p["z"] - z) < 6 for p in out["people"]): continue
        made += chat(x, z, [folk() for _ in range(rnd.choice((2, 2, 3, 3, 4)))])
        if made >= n: break
    return made
def near(p, R, r=.62):
    for i in range(len(R)):
        a, b = R[i], R[(i + 1) % len(R)]; dx, dz = b["x"] - a["x"], b["z"] - a["z"]; t = max(0, min(1, ((p["x"] - a["x"]) * dx + (p["z"] - a["z"]) * dz) / (dx * dx + dz * dz)))
        if math.hypot(p["x"] - a["x"] - dx * t, p["z"] - a["z"] - dz * t) < r: return True
    return False

def picture(path):
    col = {"market": "#d88a6a", "craft": "#9a928a", "homes": "#a8b8bc", "canal": "#7fa2b4", "shrine": "#8fc0ae", "garden": "#b4bf86", "": "#c4b8a4"}; S = 6; X = lambda x: (x + 98) * S; Y = lambda z: (98 - z) * S; L = [f'<svg xmlns="http://www.w3.org/2000/svg" width="{196 * S}" height="{196 * S}"><rect width="100%" height="100%" fill="#7f9a70"/><circle cx="{X(0)}" cy="{Y(0)}" r="{93 * S}" fill="#d8cfbd" stroke="#555" stroke-width="8"/>']
    for axis, c, a, b, hw in STREETS: x, z, w, h = (c - hw, b, 2 * hw, b - a) if axis == "z" else (a, c + hw, b - a, 2 * hw); L.append(f'<rect x="{X(x)}" y="{Y(z)}" width="{w * S}" height="{h * S}" fill="#f4eee0"/>')
    L.append(f'<rect x="{X(-76)}" y="{Y(CANAL + 3.5)}" width="{152 * S}" height="{7 * S}" fill="#6fb0c4"/>')
    ward = {(b["x"], b["z"]): b["ward"] for b in out["buildings"]}
    for s in solids:
        if s[6] == "canal": continue
        L.append('<polygon points="' + " ".join(f"{X(a):.1f},{Y(b):.1f}" for a, b in corners(s)) + f'" fill="{col.get(ward.get((round(s[0], 3), round(s[1], 3)), ""), "#c4b8a4") if s[6] in BIG else "#8a5a34"}" stroke="#333" stroke-width=".8"/>')
    for w in out["walkers"]: L.append('<polygon points="' + " ".join(f'{X(p["x"]):.1f},{Y(p["z"]):.1f}' for p in w["route"]) + '" fill="none" stroke="#c03040" stroke-width=".8" opacity=".5"/>'); L.append(f'<circle cx="{X(w["x"])}" cy="{Y(w["z"])}" r="4" fill="#c03040"/>')
    for p in out["people"]: L.append(f'<circle cx="{X(p["x"])}" cy="{Y(p["z"])}" r="3.4" fill="#2040a0"/>')
    open(path, "w").write("\n".join(L + ["</svg>"]))
def build():
    canal(); plaza(); shrine(); market_square(); dojo_yard(); workyard(); dye_yard(); tea_garden(); edge(); blocks(); walls(); street_things(); outskirts(); dropped = routes(); mingle()
    out["wards"] = [dict(name=k, roof=a, plaster=b) for k, (a, b) in WARDS.items()]; json.dump(out, open(os.path.join(HERE, "town_plan.json"), "w"), separators=(",", ":")); return dropped
if __name__ == "__main__":
    d = build(); homes = sum(v for k, v in count.items() if k in BIG); who = {}
    for p in out["people"] + out["walkers"]: who[p["who"]] = who.get(p["who"], 0) + 1
    print(f"houses {homes} props {len(out['props'])} standing/sitting {len(out['people'])} (moved off routes: {d}) walking {len(out['walkers'])} colliders {len(out['solids'])}"); print(who); print(dict(sorted(count.items(), key=lambda q: -q[1])))
    bad = [(w["who"], c) for w in out["walkers"] for i in range(4) if (c := clear((w["route"][i]["x"], w["route"][i]["z"]), (w["route"][(i + 1) % 4]["x"], w["route"][(i + 1) % 4]["z"])))]; print("blocked routes:", len(bad)); print("PROBLEMS:", *issues or ["none"], sep="\n  ")
    if len(sys.argv) > 1: picture(sys.argv[1])
