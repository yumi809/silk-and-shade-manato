# blender -b --python list_pmx_textures.py -- <in.pmx>
# Prints every PMX material with its face count and diffuse texture file.
import sys, bpy, os
pmx = sys.argv[sys.argv.index("--") + 1]
for o in list(bpy.data.objects): bpy.data.objects.remove(o)
bpy.ops.mmd_tools.import_model(filepath=pmx, scale=0.08, types={"MESH", "ARMATURE"})
mesh = next(o for o in bpy.data.objects if o.type == "MESH")
counts = {}
for poly in mesh.data.polygons: counts[poly.material_index] = counts.get(poly.material_index, 0) + 1
for i, slot in enumerate(mesh.material_slots):
    m = slot.material
    imgs = [n.image.filepath for n in (m.node_tree.nodes if m and m.use_nodes else []) if n.type == "TEX_IMAGE" and n.image]
    print("PMX_TEX %d %s faces=%d tex=%s" % (i, m.mmd_material.name_j if m else "-", counts.get(i, 0), [os.path.basename(x) for x in imgs]))
