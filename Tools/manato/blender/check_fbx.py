# Re-import an exported FBX and check it against ManatoBake's expectations.
# Usage: blender -b --python check_fbx.py -- <file.fbx>
import sys
import bpy

fbx = sys.argv[sys.argv.index("--") + 1]
for obj in list(bpy.data.objects):
    bpy.data.objects.remove(obj, do_unlink=True)
bpy.ops.import_scene.fbx(filepath=fbx)

arms = [o for o in bpy.data.objects if o.type == "ARMATURE"]
meshes = {o.name: o for o in bpy.data.objects if o.type == "MESH"}
problems = []
if len(arms) != 1:
    problems.append("armatures=%d" % len(arms))
bones = {b.name for b in arms[0].data.bones} if arms else set()
need = ["Bip001 Pelvis", "Bip001 Spine2", "Bip001 Head"] + [
    "Bip001 %s %s" % (s, p) for s in "LR" for p in ("Thigh", "Calf", "Foot")]
problems += ["missing bone " + n for n in need if n not in bones]
for name in ("Body", "Face"):
    if name not in meshes:
        problems.append("missing mesh " + name)
body = meshes.get("Body")
if body:
    mats = [m.name for m in body.data.materials]
    if not any(m.endswith("_Body") for m in mats) or len(mats) > 3:
        problems.append("Body materials %s" % mats)
    used = [0] * len(mats)
    for poly in body.data.polygons:
        used[poly.material_index] += 1
    empty = [m for m, n in zip(mats, used) if n == 0]
    if empty:
        problems.append("Body materials without faces %s" % empty)
    print("FBX_CHECK Body faces_per_material=%s" % dict(zip(mats, used)))
    over = sum(1 for v in body.data.vertices if len([g for g in v.groups if g.weight > 0]) > 4)
    if over:
        problems.append("vertices with >4 weights: %d" % over)
    print("FBX_CHECK Body verts=%d mats=%s shapekeys=%d" % (
        len(body.data.vertices), mats,
        len(body.data.shape_keys.key_blocks) if body.data.shape_keys else 0))
from mathutils import Vector
def world_z(o):
    zs = [(o.matrix_world @ Vector(c)).z for c in o.bound_box]
    return max(zs) - min(zs)
# World-space extent: the object's own axes depend on the export transform.
height = max((world_z(o) for o in meshes.values()), default=0)
if not 1.2 < height < 2.3:
    problems.append("height %.3f" % height)
groups = {}
for b in bones:
    if b.startswith("+"):
        k = b.split(" ")[0]
        groups[k] = groups.get(k, 0) + 1
print("FBX_CHECK bones=%d height=%.3f dynamic=%s" % (len(bones), height, groups))
print("FBX_CHECK " + ("PASS" if not problems else "FAIL " + "; ".join(problems)))
