"""Fits the 77-joint SOMA skeleton inside Blender Studio's CC0 "Body Male - Realistic" (Dan Ulrich, Human Base Meshes bundle v1.4.1).
blender -b --factory-startup --disable-autoexec --python ArtSource/fit_body.py -- <human_base_meshes_bundle.blend>
Writes ArtSource/base/human_body.npz: a 1.80 m body (hero space: +x his right, +y up, +z front), joints, skin weights."""
import bpy, sys, os, numpy as np
from mathutils import Vector
HERE = os.path.dirname(os.path.abspath(__file__)); sys.path.insert(0, HERE); A = lambda *v: np.array(v, float)
from soma import soma77, FINGERS
nrm = lambda v: v / (np.linalg.norm(v, axis=-1, keepdims=True) + 1e-12)
def load(src):
    bpy.ops.wm.open_mainfile(filepath=src, load_ui=False, use_scripts=False); sc = bpy.data.scenes.new("fit"); bpy.context.window.scene = sc; o = bpy.data.objects["GEO-body_male_realistic"]; sc.collection.objects.link(o); o.hide_viewport = False
    for m in o.modifiers: m.levels = 1
    me = o.evaluated_get(bpy.context.evaluated_depsgraph_get()).to_mesh(); V = np.zeros(len(me.vertices) * 3); me.vertices.foreach_get("co", V); M = np.array(o.matrix_world); V = V.reshape(-1, 3) @ M[:3, :3].T + M[:3, 3]; F = np.array([p.vertices[:] for p in me.polygons])
    eye = [np.mean([q.matrix_world @ v.co for v in q.data.vertices], 0) for q in (bpy.data.objects["GEO-body_male_realistic.eye." + s] for s in "LR")]; cx = (eye[0][0] + eye[1][0]) / 2; k = 1.80 / V[:, 2].max()
    T = lambda q: np.stack([-(q[..., 0] - cx) * k, q[..., 2] * k, -q[..., 1] * k], -1); return T(V), F[:, ::-1], T(np.array(eye))      # mirrored axes -> flip winding

def joints(P, F, eyes):
    J = {}; torso = lambda y, z=.5: (lambda q: A(0, y, q[:, 2].min() * (1 - z) + q[:, 2].max() * z))(P[(abs(P[:, 1] - y) < .012) & (abs(P[:, 0]) < .13)])
    for n, y, z in (("Hips", .975, .45), ("Spine1", 1.060, .38), ("Spine2", 1.165, .32), ("Chest", 1.285, .30), ("Neck1", 1.500, .38), ("Neck2", 1.555, .36)): J[n] = torso(y, z)
    J["Head"] = A(0, 1.612, .040); J["HeadEnd"] = A(0, 1.80, .045); J["Jaw"] = A(0, 1.600, .062); J["LeftEye"], J["RightEye"] = sorted(eyes, key=lambda e: e[0])
    adj = [[] for _ in P]
    for f in F:
        for a, b in zip(f, np.roll(f, -1)): adj[a].append(b); adj[b].append(a)
    def islands(idx):
        idx = set(idx.tolist()); out = []
        while idx:
            st = [idx.pop()]; c = st[:]
            while st:
                for b in adj[st.pop()]:
                    if b in idx: idx.remove(b); st.append(b); c.append(b)
            out.append(np.array(c))
        return out
    for s, sg in (("Left", -1), ("Right", 1)):
        G = A(sg, 1, 1); Q = P * G; mid = lambda a, b, y, d=.014: (lambda q: (q.min(0) + q.max(0)) / 2)(Q[(abs((Q - y) @ nrm(b - a)) < d) & (np.linalg.norm(Q - y, axis=1) < .11)])
        sh, el, wr = A(.196, 1.452, -.022), A(.303, 1.180, -.01), A(.390, .950, .03)
        for _ in range(4): el = mid(sh, wr, el); wr = mid(el, wr, wr); el = sh + nrm(el - sh) * .292; wr = el + nrm(wr - el) * .258
        J[s + "Shoulder"] = A(.028, 1.440, .030) * G; J[s + "Arm"], J[s + "ForeArm"], J[s + "Hand"] = sh * G, el * G, wr * G
        # fingers: cut the hand across and split what is left into connected pieces
        d = nrm(wr - el); hand = np.where((Q[:, 0] > .3) & ((Q - wr) @ d > .02))[0]
        for cut in np.arange(.07, .15, .002):
            tips = [c for c in islands(hand[(Q[hand] - wr) @ d > cut]) if len(c) > 25]
            if len(tips) == 4: break
        assert len(tips) == 4, (s, [len(t) for t in tips]); tips.sort(key=lambda c: -Q[c, 2].mean())
        for f, c in zip(FINGERS, tips):
            q = Q[c]; a = nrm(np.linalg.svd(q - q.mean(0))[2][0]); a = a * np.sign(a @ d); t = q @ a; tip = q[t.argmax()]; ctr = lambda u: (lambda w: (w.min(0) + w.max(0)) / 2)(q[abs(t - u) < .006]); L = {"Index": .092, "Middle": .100, "Ring": .094, "Pinky": .075}[f]; end = ctr(t.max() - .007); end = end + a * .004
            lo = ctr(t.min() + .008); base = end - nrm(end - lo) * L; ip = lambda u: end + (base - end) * u; J[f"{s}Hand{f}2"], J[f"{s}Hand{f}3"], J[f"{s}Hand{f}4"], J[f"{s}Hand{f}End"] = base * G, ip(.52) * G, ip(.24) * G, end * G; J[f"{s}Hand{f}1"] = (wr + (base - wr) * .28) * G
        # thumb: the piece nearest the body once the palm is cut away, followed back from its tip
        near = lambda p, r: (lambda w: (w.min(0) + w.max(0)) / 2)(Q[hand][np.linalg.norm(Q[hand] - p, axis=1) < r]); tq = Q[hand][(Q[hand][:, 0] < .420) & (Q[hand][:, 1] > .84)]; tip = tq[tq[:, 2].argmax()]; root = wr + (J[s + "HandIndex2"] * G - wr) * .22 + A(-.006, -.006, .014); a = nrm(tip - root); L = np.linalg.norm(tip - root)
        e = near(tip - a * .010, .011); J[s + "HandThumb1"], J[s + "HandThumbEnd"] = root * G, (e + a * .004) * G; J[s + "HandThumb3"] = near(tip - a * .036, .013) * G; J[s + "HandThumb2"] = near(tip - a * .068, .015) * G
        sl = lambda y, d=.012: (lambda q: (q.min(0) + q.max(0)) / 2)(Q[(abs(Q[:, 1] - y) < d) & (Q[:, 0] > .03) & (Q[:, 0] < .26)])
        kn, an = sl(.505), sl(.095); J[s + "Leg"] = A(.093, .925, .008) * G; J[s + "Shin"], J[s + "Foot"] = (kn + A(0, 0, .004)) * G, (an + A(0, -.005, .006)) * G
        ft = Q[(Q[:, 1] < .05) & (Q[:, 0] > .05) & (Q[:, 0] < .33)]; toe = ft[ft[:, 2].argmax()]; J[s + "ToeBase"] = (an + (toe - an) * A(.70, 0, .70) + A(0, .022 - an[1], 0)) * G; J[s + "ToeEnd"] = A(J[s + "ToeBase"][0] * sg + (toe[0] - an[0]) * .25, .016, toe[2] - .004) * G
    return J

conv = lambda a: np.stack([-a[..., 0], -a[..., 2], a[..., 1]], -1)      # hero space -> Blender
def armature(J, name="SOMA", scale=1.):
    """Bones point at their child so automatic weights and posing behave; joint heads are exactly the SOMA joints."""
    ad = bpy.data.armatures.new(name); ob = bpy.data.objects.new(name, ad); bpy.context.scene.collection.objects.link(ob); bpy.context.view_layer.objects.active = ob; bpy.ops.object.mode_set(mode="EDIT"); H = {k: conv(np.asarray(v)) * scale for k, v in J.items()}
    main = {"Hips": "Spine1", "Chest": "Neck1", "Head": "HeadEnd", "LeftHand": "LeftHandMiddle2", "RightHand": "RightHandMiddle2"}; kids = {}
    for j, p in soma77(): kids.setdefault(p, []).append(j)
    for j, p in soma77():
        b = ad.edit_bones.new(j); b.head = H[j]; c = main.get(j) or (kids.get(j) or [None])[0]
        if c: b.tail = H[c]
        else: q = nrm(H[j] - H[p]) if j[-3:] == "End" else A(0, -1, 0); b.tail = H[j] + q * .02 * scale
        if p: b.parent = ad.edit_bones[p]
        b.roll = 0; b.use_deform = not (j.endswith("End") or "Eye" in j or j == "Jaw")
    bpy.ops.object.mode_set(mode="OBJECT"); return ob
if __name__ == "__main__":
    P, F, eyes = load(sys.argv[-1]); J = joints(P, F, eyes)
    for o in list(bpy.context.scene.objects): bpy.context.scene.collection.objects.unlink(o)
    K = 10.; arm = armature(J, scale=K); me = bpy.data.meshes.new("Body"); me.from_pydata((conv(P) * K).tolist(), [], F[:, ::-1].tolist()); ob = bpy.data.objects.new("Body", me); bpy.context.scene.collection.objects.link(ob)      # bone heat is unreliable on small meshes, so bind at 10x
    ob.select_set(True); arm.select_set(True); bpy.context.view_layer.objects.active = arm; bpy.ops.object.parent_set(type="ARMATURE_AUTO"); names = [j for j, _ in soma77()]; W = np.zeros((len(P), 77), np.float32); ix = [names.index(g.name) for g in ob.vertex_groups]
    for i, v in enumerate(me.vertices):
        for g in v.groups: W[i, ix[g.group]] = g.weight
    s = W.sum(1); print("unweighted", int((s < 1e-4).sum())); W /= np.maximum(s, 1e-6)[:, None]
    np.savez_compressed(os.path.join(HERE, "base", "human_body.npz"), P=P.astype(np.float32), F=F.astype(np.int32), W=W, J=np.array([J[n] for n in names]), names=names, eyes=eyes)
    for n in names: print("J", n, J[n].round(3))
