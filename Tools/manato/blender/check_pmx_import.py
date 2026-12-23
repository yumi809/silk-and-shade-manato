# Headless check: import a PMX with mmd_tools and print what Blender sees.
# Usage: blender -b --factory-startup=False --python check_pmx_import.py -- <file.pmx>
import os
import sys
import bpy
import addon_utils

pmx = sys.argv[sys.argv.index("--") + 1]
# The add-on may come from any extension repository, or be an old-style add-on.
MMD = next(("bl_ext.%s.mmd_tools" % r.module for r in bpy.context.preferences.extensions.repos
            if os.path.isdir(os.path.join(r.directory, "mmd_tools"))), "mmd_tools")
if not addon_utils.enable(MMD, default_set=True):
    sys.exit("NO_MMD_TOOLS")
bpy.ops.wm.read_factory_settings(use_empty=True)
addon_utils.enable(MMD, default_set=False)
bpy.ops.mmd_tools.import_model(filepath=pmx, scale=0.08, types={"MESH", "ARMATURE", "PHYSICS", "MORPHS"})

arm = [o for o in bpy.data.objects if o.type == "ARMATURE"]
meshes = [o for o in bpy.data.objects if o.type == "MESH" and o.data.vertices
          and getattr(o, "mmd_type", "NONE") not in ("RIGID_BODY", "JOINT")]
print("PMX_CHECK armatures=%d meshes=%d" % (len(arm), len(meshes)))
for a in arm:
    print("PMX_CHECK armature %s bones=%d" % (a.name, len(a.data.bones)))
for m in meshes:
    keys = len(m.data.shape_keys.key_blocks) if m.data.shape_keys else 0
    dims = tuple(round(x, 3) for x in m.dimensions)
    print("PMX_CHECK mesh %s verts=%d mats=%d shapekeys=%d dims=%s"
          % (m.name, len(m.data.vertices), len(m.data.materials), keys, dims))
    faces = [0] * len(m.data.materials)
    for p in m.data.polygons:
        faces[p.material_index] += 1
    for i, mat in enumerate(m.data.materials):
        jp = getattr(getattr(mat, "mmd_material", None), "name_j", "") if mat else ""
        print("PMX_CHECK material %d %s faces=%d" % (i, jp or (mat.name if mat else "-"), faces[i]))
rigid = [o for o in bpy.data.objects if getattr(o, "mmd_type", "") == "RIGID_BODY"]
joints = [o for o in bpy.data.objects if getattr(o, "mmd_type", "") == "JOINT"]
print("PMX_CHECK rigid_bodies=%d joints=%d" % (len(rigid), len(joints)))
print("PMX_CHECK OK")
