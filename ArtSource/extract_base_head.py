"""Cuts the head out of Blender Studio's CC0 "Body Male - Realistic" (Dan Ulrich, Human Base Meshes bundle v1.4.1) and saves it for build_characters.py.
blender -b --factory-startup --disable-autoexec --python extract_base_head.py -- <human_base_meshes_bundle.blend> <out.npz>"""
import bpy, sys, numpy as np
src, out = sys.argv[-2:]; bpy.ops.wm.open_mainfile(filepath=src, load_ui=False, use_scripts=False)
sc = bpy.data.scenes.new("x"); bpy.context.window.scene = sc; o = bpy.data.objects["GEO-body_male_realistic"]; sc.collection.objects.link(o); o.hide_viewport = False
for m in o.modifiers: m.levels = 2
dg = bpy.context.evaluated_depsgraph_get(); me = o.evaluated_get(dg).to_mesh(); V = np.zeros(len(me.vertices) * 3); me.vertices.foreach_get("co", V); V = V.reshape(-1, 3); M = np.array(o.matrix_world); V = V @ M[:3, :3].T + M[:3, 3]
eyes = []
for s in "LR":
    e = bpy.data.objects["GEO-body_male_realistic.eye." + s]; q = np.array([e.matrix_world @ v.co for v in e.data.vertices]); eyes.append(((q.min(0) + q.max(0)) / 2, (q.max(0) - q.min(0)) / 2))
cx, ey, ez = (eyes[0][0] + eyes[1][0]) / 2; k = 1.2; T = lambda q: np.stack([(q[:, 0] - cx) * k, (q[:, 2] - ez) * k - .006, -(q[:, 1] - ey) * k + .082], -1); P = T(V)      # hero head space: +y up, +z front, metres
F = np.array([p.vertices[:] for p in me.polygons]); keep = (P[:, 1] > -.215) & (np.hypot(P[:, 0], P[:, 2] + .02) < .175); F = F[keep[F].all(1)]; u, inv = np.unique(F, return_inverse=True); F = inv.reshape(F.shape)[:, ::1]
np.savez_compressed(out, P=P[u].astype(np.float32), F=F.astype(np.int32), eye=T(np.array([eyes[0][0]]))[0], r=eyes[0][1] * k); print("HEAD", P[u].shape, F.shape, "eye", T(np.array([eyes[0][0]])), eyes[0][1] * k, P[u].min(0), P[u].max(0))
