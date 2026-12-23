# Export the Random Play interior (Open3DLab, LamboXiaoLong, CC BY-NC-ND) for Unity.
# Run with embedded scripts disabled:
#   blender --background --factory-startup --disable-autoexec RandomPlay_v101_3.6.blend \
#           --python export_random_play.py -- <out dir>
# Writes <out>/RandomPlay.fbx, <out>/Textures/*.png|jpg and <out>/materials.json
# (material name -> base colour / emission texture, alpha use), because the
# scene's "ZZZ Shader" node groups do not survive FBX export.
import bpy, json, os, sys, re

out = sys.argv[sys.argv.index('--') + 1]
tex_dir = os.path.join(out, "Textures")
os.makedirs(tex_dir, exist_ok=True)

# The whole map hangs off an empty in an excluded collection; include it so the
# transforms evaluate.
def unexclude(lc):
    if lc.name.startswith('[ EMPTY ]') or lc.name == '[ OTHERS ]':
        lc.exclude = False
    for c in lc.children:
        unexclude(c)
unexclude(bpy.context.view_layer.layer_collection)
# Most collections are switched off in the viewport; the exporter only takes
# what is visible there.
def show(lc):
    lc.hide_viewport = False
    lc.collection.hide_viewport = False
    for c in lc.children:
        show(c)
show(bpy.context.view_layer.layer_collection)
for o in bpy.data.objects:
    o.hide_viewport = False
bpy.context.view_layer.update()

KEEP = ("[ MAIN ] - Celling & Walls", "[ PROPS - WISE ]", "[ PROPS - BELLE ]", "[ bed separate pieces ]",
        "[W-Engine Shelf]", "[ PROPS - STAFF ]", "[ PROPS - STORE ]", "[ PROPS - STAIRS ]", "[ DOORS - CLOSED ]")
SKIP_NAMES = ("Outer", "Roof Rails", "(bed - original )")

def wanted(o):
    if o.type != 'MESH' or o.hide_render:
        return False
    if any(s in o.name for s in SKIP_NAMES):
        return False
    return any(c.name in KEEP for c in o.users_collection)

objs = [o for o in bpy.data.objects if wanted(o)]
print("EXPORT objects", len(objs))
print("EXPORT names", [o.name for o in objs if "bed" in o.name.lower() or "1136" in o.name])

# ---- textures per material
NOT_COLOUR = re.compile(r'(normal|_n[._\d]|_n$|lightmap|_lm|_m[._\d]|_m$|_mask|rough|metal|_ao)', re.I)

def image_into(mat, sockets):
    """The image that feeds one of the sockets, directly or through a Mix node."""
    if not mat or not mat.use_nodes:
        return None
    links = mat.node_tree.links
    def source(node, depth=0):
        if node.type == 'TEX_IMAGE' and node.image:
            return node.image
        if depth < 3 and node.type in ('MIX', 'MIX_RGB', 'GAMMA', 'HUE_SAT', 'BRIGHTCONTRAST', 'CURVE_RGB'):
            for l in links:
                if l.to_node == node:
                    img = source(l.from_node, depth + 1)
                    if img and not NOT_COLOUR.search(img.name):
                        return img
        return None
    for l in links:
        if l.to_socket.name in sockets and l.to_node.type in ('GROUP', 'BSDF_PRINCIPLED', 'EMISSION', 'BSDF_DIFFUSE'):
            img = source(l.from_node)
            if img:
                return img
    return None

def any_colour_image(mat):
    if not mat or not mat.use_nodes:
        return None
    for n in mat.node_tree.nodes:
        if n.type == 'TEX_IMAGE' and n.image and not NOT_COLOUR.search(n.image.name) and n.image.colorspace_settings.name.lower().startswith('srgb'):
            return n.image
    return None

def save_image(img):
    base = re.sub(r'[^A-Za-z0-9_.-]+', '_', bpy.path.basename(img.filepath or img.name)) or img.name
    root, ext = os.path.splitext(base)
    if ext.lower() not in ('.png', '.jpg', '.jpeg', '.tga'):
        ext = '.png'
    name = root + ext
    path = os.path.join(tex_dir, name)
    if not os.path.exists(path):
        if img.packed_file:
            with open(path, 'wb') as f:
                f.write(img.packed_file.data)
        else:
            return None
    return name

mats = {}
for o in objs:
    for slot in o.material_slots:
        m = slot.material
        if not m or m.name in mats:
            continue
        base = image_into(m, ("Base Color", "_D Color")) or any_colour_image(m)
        emis = image_into(m, ("Emission", "Emission Color"))
        if base is None:
            print("EXPORT nobase", m.name, [(n.type, n.image and n.image.name) for n in m.node_tree.nodes if n.type == 'TEX_IMAGE'] if m.use_nodes else '')
        alpha = False
        if m.use_nodes:
            alpha = any(l.from_node.type == 'TEX_IMAGE' and l.from_socket.name == 'Alpha' and l.to_socket.name in ("Alpha", "_D Alpha")
                        for l in m.node_tree.links)
        mats[m.name] = {
            "base": save_image(base) if base else None,
            "emission": save_image(emis) if emis else None,
            "alpha": alpha or m.blend_method in ('BLEND', 'HASHED', 'CLIP'),
            "color": list(m.diffuse_color),
        }
print("EXPORT materials", len(mats), "with base", sum(1 for v in mats.values() if v["base"]))
with open(os.path.join(out, "materials.json"), "w", encoding="utf-8") as f:
    json.dump(mats, f, indent=1, ensure_ascii=False)

# ---- markers: where things are, in Unity metres (x, y up, z), for placing the actor
import mathutils
def box(names):
    mn = mathutils.Vector((1e9,) * 3); mx = -mn
    for n in names:
        o = bpy.data.objects.get(n)
        if not o:
            continue
        for c in o.bound_box:
            w = o.matrix_world @ mathutils.Vector(c)
            mn = mathutils.Vector(map(min, mn, w)); mx = mathutils.Vector(map(max, mx, w))
    return [round(v, 3) for v in mn], [round(v, 3) for v in mx]
marks = {
    "bed_wise": box(["mesh_1136.nr (bed - custom )"]),
    "bed_belle": box([o.name for o in bpy.data.collections["[ bed separate pieces ]"].objects]),
    "wise_props": box([o.name for o in bpy.data.collections["[ PROPS - WISE ]"].objects]),
    "store_props": box([o.name for o in bpy.data.collections["[ PROPS - STORE ]"].objects]),
    "staff_props": box([o.name for o in bpy.data.collections["[ PROPS - STAFF ]"].objects]),
    "all": box([o.name for o in objs]),
}
with open(os.path.join(out, "marks_blender.json"), "w") as f:
    json.dump(marks, f, indent=1)
print("EXPORT marks", marks)

# ---- FBX
bpy.ops.object.select_all(action='DESELECT')
for o in objs:
    o.hide_set(False)
    o.select_set(True)
print("EXPORT selected", len(bpy.context.selected_objects))
bpy.context.view_layer.objects.active = objs[0]
bpy.ops.export_scene.fbx(
    filepath=os.path.join(out, "RandomPlay.fbx"),
    use_selection=True, object_types={'MESH'},
    apply_unit_scale=True, apply_scale_options='FBX_SCALE_ALL', bake_space_transform=True,
    use_mesh_modifiers=True, mesh_smooth_type='FACE', use_tspace=False,
    path_mode='STRIP', embed_textures=False, add_leaf_bones=False, bake_anim=False,
    axis_forward='-Z', axis_up='Y')
print("EXPORT done", os.path.getsize(os.path.join(out, "RandomPlay.fbx")))
