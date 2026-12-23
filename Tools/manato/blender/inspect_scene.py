# Run: blender --background --factory-startup --disable-autoexec <file.blend> --python inspect_scene.py
# Lists what a downloaded scene holds without running any of its embedded scripts.
import bpy, collections, sys

print("INSPECT texts (embedded scripts, not run):", [t.name for t in bpy.data.texts])
print("INSPECT scenes:", [s.name for s in bpy.data.scenes])

def walk(col, depth=0):
    objs = [o for o in col.objects]
    meshes = sum(1 for o in objs if o.type == 'MESH')
    print("INSPECT col " + "  " * depth + f"{col.name}: {len(objs)} objects, {meshes} meshes")
    for c in col.children:
        walk(c, depth + 1)

for s in bpy.data.scenes:
    walk(s.collection)

kinds = collections.Counter(o.type for o in bpy.data.objects)
print("INSPECT object types:", dict(kinds))
tris = 0
for o in bpy.data.objects:
    if o.type == 'MESH':
        tris += sum(len(p.vertices) - 2 for p in o.data.polygons)
print("INSPECT triangles:", tris)

words = ("bed", "sofa", "couch", "chair", "desk", "monitor", "pc", "room", "phaet", "tv", "shelf", "counter", "床", "沙发")
hits = [o.name for o in bpy.data.objects if any(w in o.name.lower() for w in words)]
print("INSPECT furniture-like names:", hits[:200])

imgs = bpy.data.images
packed = sum(1 for i in imgs if i.packed_file)
missing = [i.filepath for i in imgs if not i.packed_file and i.source == 'FILE' and not i.has_data and i.filepath]
print(f"INSPECT images: {len(imgs)} total, {packed} packed, sample paths:", [i.filepath for i in imgs if not i.packed_file][:10])

mn = [1e9] * 3; mx = [-1e9] * 3
for o in bpy.data.objects:
    if o.type != 'MESH':
        continue
    for c in o.bound_box:
        w = o.matrix_world @ __import__("mathutils").Vector(c)
        for k in range(3):
            mn[k] = min(mn[k], w[k]); mx[k] = max(mx[k], w[k])
print("INSPECT bounds min", [round(v, 2) for v in mn], "max", [round(v, 2) for v in mx])
print("INSPECT top objects:", sorted((o.name for o in bpy.data.objects if o.parent is None))[:150])
