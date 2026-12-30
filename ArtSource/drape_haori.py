"""Cuts the haori as one piece of cloth and lets it fall onto the hero with Blender's cloth solver.
Run after fit_body.py:  Blender -b --factory-startup --python ArtSource/drape_haori.py
Writes base/haori.npz: the settled cloth in rest pose with its pattern coordinates (row, column, panel)."""
import bpy, os, sys, time, numpy as np
sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
from fit_body import soma77, armature, conv
from math import radians, pi
HERE = os.path.dirname(os.path.abspath(__file__)); A = lambda *v: np.array(v, float)
B = np.load(os.path.join(HERE, "base", "human_body.npz")); P, F, W = B["P"].astype(float), B["F"], B["W"]; NAMES = [str(n) for n in B["names"]]; J = dict(zip(NAMES, B["J"]))
STEP = .021; ROWS_ARM = 13; XS = .262      # cloth resolution, rows that belong to the armhole, half width of the body panels
Y0 = 1.525; HEM = .52
def pattern():
    """Quads of a kimono-cut coat laid round a T-posed body. Each vertex: position, uv, tag."""
    V, UV, F_, key = [], [], [], {}; TAG = []
    def vert(k, p, uv, tag):
        if k not in key: key[k] = len(V); V.append(p); UV.append(uv); TAG.append(tag)
        return key[k]
    nr = ROWS_ARM + int(round((Y0 - .25 - HEM) / STEP)); nk, nb = 4, 9      # columns: half neck, neck to side
    def shoulder(x): return np.interp(abs(x), [0, .075, .20, .27, .8], [1.535, 1.535, 1.522, 1.518, 1.515])
    def ycoord(r, x):
        top = shoulder(x); return top + (top - .245 - top) * r / ROWS_ARM if r <= ROWS_ARM else (top - .245) + (HEM - (top - .245)) * (r - ROWS_ARM) / (nr - ROWS_ARM)
    def side(r): return np.interp(r, [0, ROWS_ARM, ROWS_ARM + 10, nr], [XS, XS, XS + .004, XS + .105])
    prof = lambda t: np.sqrt(np.clip(1 - np.abs(2 * t - 1) ** 3, 0, 1))
    def depth(r, u, back):
        armhole = .085 * prof(min(1, r / ROWS_ARM)); body = np.interp(r, [0, 3, 7, nr], [.0, .10, .175 if back else .19, .25 if back else .22]); return armhole + (body - armhole) * (1 - u ** 3.2) ** (1 / 2.2) if r else 0.
    for sg in (-1, 1):
        for back in (True, False):
            z = -1 if back else 1
            def bodyv(r, c):      # c: 0..nk neck half (back only), nk..nk+nb out to the side
                x0 = .085 + (.030 if not back else 0) * min(1, r / 8); xs = side(r); x = (x0 if back else x0) * c / nk if c < nk else x0 + (xs - x0) * (c - nk) / nb; u = x / xs; dip = .018 * (1 - (min(x, .085) / .085) ** 2) if back and r == 0 else 0
                shared = r == 0 and c >= nk or (c == nk + nb and r >= ROWS_ARM); k = ("b", sg, r, c) if shared else ("b", sg if c else 0, r, c, back); a = (1 - u) * 1. if back else 0; ang = (u * .52 if back else .52 + (1 - u) * .48)
                y = ycoord(r, x) - dip; return vert(k, (sg * x, y, -.022 + z * depth(r, min(u, 1), back)), (.5 + sg * .5 * ang, 1 - (r / nr) ** .95), (0, r, c, sg, back))
            for r in range(nr):
                for c in range(0 if back else nk, nk + nb): F_.append((bodyv(r, c), bodyv(r, c + 1), bodyv(r + 1, c + 1), bodyv(r + 1, c)))
            full = sg < 0; x1 = .70 if full else .455; nc = int(round((x1 - XS) / STEP))
            def slv(r, c):
                if c == 0: return bodyv(r, nk + nb)
                q = c / nc; x = XS + (x1 - XS) * q; t = r / ROWS_ARM; drop = .245 + (.115 * q ** 1.5 if full else -.075 * q); y = shoulder(x) - drop * t; shared = r in (0, ROWS_ARM); k = ("s", sg, r, c) if shared else ("s", sg, r, c, back); an = (.25 - .25 * z * (1 - 2 * abs(t - .5)) if False else (t * .5 if not back else 1 - t * .5))
                return vert(k, (sg * x, y, -.022 + z * (.085 if full else .085 - .012 * q) * prof(t)), (an * .42 + .08, (1 - q) * .74 if full else .62 + .34 * (1 - q)), (1, r, c, sg, back))
            for r in range(ROWS_ARM):
                for c in range(nc): F_.append((slv(r, c), slv(r, c + 1), slv(r + 1, c + 1), slv(r + 1, c)))
    return np.array(V), F_, np.array(UV), np.array([[int(q) for q in t] for t in TAG]), nr, nk
def main():
    t0 = time.time(); [bpy.data.objects.remove(o) for o in list(bpy.data.objects)]; sc = bpy.context.scene; V, Q, UV, TAG, nr, nk = pattern(); print("cloth", len(V), len(Q), flush=True)
    arm = armature(J); names = [n for n in NAMES if "Hand" not in n or n in ("LeftHand", "RightHand")]
    # collision body: the real one, coarser and padded by the clothes under the coat
    me = bpy.data.meshes.new("body"); me.from_pydata(conv(P).tolist(), [], F[:, ::-1].tolist()); body = bpy.data.objects.new("body", me); sc.collection.objects.link(body)
    for n in names:
        g = body.vertex_groups.new(name=n); w = W[:, NAMES.index(n)] if "Hand" not in n else W[:, [i for i, k in enumerate(NAMES) if k.startswith(n)]].sum(1)
        for i in np.where(w > .01)[0]: g.add([int(i)], float(w[i]), "REPLACE")
    d = body.modifiers.new("d", "DECIMATE"); d.ratio = .22; pad = body.modifiers.new("pad", "DISPLACE"); pad.strength = .013; pad.mid_level = 0; a = body.modifiers.new("a", "ARMATURE"); a.object = arm; body.modifiers.new("c", "COLLISION"); body.collision.thickness_outer = .006; body.collision.cloth_friction = 12
    from mathutils import Matrix, Quaternion, Vector
    END = 95
    for s, sg in (("Left", 1), ("Right", -1)):      # arms start level, then lower into the rest pose
        for b, share in ((s + "Arm", 1.),):
            pb = arm.pose.bones[b]; dirn = (Vector(conv(J[s + "Hand"])) - Vector(conv(J[s + "Arm"]))).normalized(); q = dirn.rotation_difference(Vector((sg, 0, 0))); R = pb.bone.matrix_local.to_quaternion(); L = R.inverted() @ q @ R; pb.rotation_mode = "QUATERNION"
            for f, k in ((1, 1.), (8, 1.), (48, 0.)): pb.rotation_quaternion = Quaternion().slerp(L, k); pb.keyframe_insert("rotation_quaternion", frame=f)
    cm = bpy.data.meshes.new("haori"); cm.from_pydata(conv(V).tolist(), [], Q); c = bpy.data.objects.new("haori", cm); sc.collection.objects.link(c); pin = c.vertex_groups.new(name="pin")
    for i, t in enumerate(TAG):
        if t[0] == 0 and t[1] <= 1 and t[2] <= nk + 1: pin.add([i], 1. if t[1] == 0 else .5, "REPLACE")
    m = c.modifiers.new("cloth", "CLOTH"); s = m.settings; s.quality = 6; s.mass = .28; s.tension_stiffness = s.compression_stiffness = 18; s.shear_stiffness = 6; s.bending_stiffness = .35; s.tension_damping = s.compression_damping = 6; s.bending_damping = .6; s.air_damping = 1.5; s.vertex_group_mass = "pin"; s.pin_stiffness = 1; k = m.collision_settings; k.distance_min = .005; k.collision_quality = 3; k.use_self_collision = False; m.point_cache.frame_start = 1; m.point_cache.frame_end = END; sc.frame_end = END
    for f in range(1, END + 1): sc.frame_set(f)
    ev = c.evaluated_get(bpy.context.evaluated_depsgraph_get()); X = np.array([v.co[:] for v in ev.data.vertices]); H = np.stack([-X[:, 0], X[:, 2], -X[:, 1]], -1); print("settled", H.min(0).round(3), H.max(0).round(3), "%.0fs" % (time.time() - t0))
    np.savez_compressed(os.path.join(HERE, "base", "haori.npz"), P=H, F=np.array(Q), UV=UV, TAG=TAG, nr=nr, nk=nk, flat=V)
if __name__ == "__main__": main()
