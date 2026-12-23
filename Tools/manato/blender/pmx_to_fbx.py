# Convert an official HoYoverse MMD kit into the FBX layout ManatoBake expects.
#
#   blender -b --python pmx_to_fbx.py -- <in.pmx> <out_dir> [Id]
#
# Id is Manato unless given; the other characters are listed in heroes.py.
# out_dir receives <Id>.fbx and Textures/*.png (diffuse copies plus neutral
# placeholders for the Genshin-only maps). Steps, see MANATO_MODEL.md:
#   1. import PMX with mmd_tools (scale 0.08, no physics);
#   2. drop mmd_tools helper bones and all bone constraints;
#   3. merge weights of MMD service bones (IK, 補助, 捩, センター…) into the
#      nearest kept bone, then delete them;
#   4. rename core bones to Bip001 and cloth chains to OutfitDynamics prefixes;
#   5. split the mesh into Body (3 slots: _Body/_Dress/_Hair) and Face;
#   6. limit to 4 weights, normalize, export FBX; stage textures.
import os
import re
import sys
import bpy
import mathutils
import addon_utils

args = sys.argv[sys.argv.index("--") + 1:]
PMX, OUT = os.path.abspath(args[0]), os.path.abspath(args[1])
ID = args[2] if len(args) > 2 else "Manato"
sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
from heroes import HEROES, EXPRESSIONS
HERO = HEROES.get(ID)          # None: Manato, whose rules are below
if HERO is None and ID != "Manato":
    sys.exit("UNKNOWN_HERO " + ID)
os.makedirs(os.path.join(OUT, "Textures"), exist_ok=True)

# The add-on may come from any extension repository, or be an old-style add-on.
MMD = next(("bl_ext.%s.mmd_tools" % r.module for r in bpy.context.preferences.extensions.repos
            if os.path.isdir(os.path.join(r.directory, "mmd_tools"))), "mmd_tools")
if not addon_utils.enable(MMD, default_set=False):
    sys.exit("NO_MMD_TOOLS")
for obj in list(bpy.data.objects):
    bpy.data.objects.remove(obj, do_unlink=True)
bpy.ops.mmd_tools.import_model(filepath=PMX, scale=0.08, types={"MESH", "ARMATURE", "MORPHS"})

arm = next(o for o in bpy.data.objects if o.type == "ARMATURE")
mesh = next(o for o in bpy.data.objects if o.type == "MESH" and o.data.vertices
            and getattr(o, "mmd_type", "NONE") == "NONE")
src_dir = os.path.dirname(PMX)

# ---------------------------------------------------------------- bone names
def jp(pb):
    n = getattr(getattr(pb, "mmd_bone", None), "name_j", "") or pb.name
    return n

CORE = {
    "全ての親": "Bip001",
    "下半身": "Bip001 Pelvis",
    "上半身": "Bip001 Spine", "上半身1": "Bip001 Spine1", "上半身3": "Bip001 Spine1", "上半身2": "Bip001 Spine2",
    "首": "Bip001 Neck", "頭": "Bip001 Head",
}
for side, s in (("左", "L"), ("右", "R")):
    CORE.update({
        side + "肩": "Bip001 %s Clavicle" % s, side + "腕": "Bip001 %s UpperArm" % s,
        side + "ひじ": "Bip001 %s Forearm" % s, side + "手首": "Bip001 %s Hand" % s,
        side + "足D": "Bip001 %s Thigh" % s, side + "ひざD": "Bip001 %s Calf" % s,
        side + "足首D": "Bip001 %s Foot" % s, side + "足先EX": "Bip001 %s Toe0" % s,
        side + "目": "Bip001 %s Eye" % s,
    })
    fingers = [("親指", 0, "０１２"), ("人指", 1, "１２３"), ("中指", 2, "１２３"),
               ("薬指", 3, "１２３"), ("小指", 4, "１２３")]
    for jname, k, digits in fingers:
        for i, d in enumerate(digits):
            CORE[side + jname + d] = "Bip001 %s Finger%d%s" % (s, k, "" if i == 0 else str(i))
# Leg bones whose weights belong to their D twins.
TWIN = {}
for side in ("左", "右"):
    TWIN.update({side + "足": side + "足D", side + "ひざ": side + "ひざD", side + "足首": side + "足首D"})

KEEP_EXACT = {"両目", "下歯", "上歯", "口中", "左口", "右口", "左胸", "右胸"}
SERVICE = re.compile(r"(ＩＫ|IK|補助|捩|操作中心|センター|グルーブ|^腰$|腰キャンセル|肉|錘|震|_Adv|両目先|目光|肩P|肩C|つま先)")
CHAIN = [  # (pattern on the Japanese name, OutfitDynamics prefix)
    (re.compile(r"髪"), "Hair"), (re.compile(r"スカート"), "+SkirtS"), (re.compile(r"袖"), "+SleeveB"),
    (re.compile(r"衣"), "+HemF"), (re.compile(r"条"), "+LetF"), (re.compile(r"尾"), "+LetB"),
    (re.compile(r"ネックレス"), "+PendantF"), (re.compile(r"Ear"), "+EardropS"),
]
if HERO:
    CHAIN = [(re.compile(p), prefix) for p, prefix in HERO["chains"]]

bpy.context.view_layer.objects.active = arm
bpy.ops.object.mode_set(mode="POSE")
for pb in arm.pose.bones:
    for c in list(pb.constraints):
        pb.constraints.remove(c)
names = {pb.name: jp(pb) for pb in arm.pose.bones}
bpy.ops.object.mode_set(mode="OBJECT")

def classify(blender_name):
    j = names[blender_name]
    if blender_name.startswith(("_dummy_", "_shadow_")):
        return "helper"
    if j in CORE or j in KEEP_EXACT:
        return "keep"
    if j in TWIN:
        return "twin"
    if HERO and any(p.search(j) for p, _ in CHAIN):
        return "service" if blender_name in thinned else "keep"
    if SERVICE.search(j):
        return "service"
    if any(p.search(j) for p, _ in CHAIN):
        return "keep"
    if j.endswith(("足", "ひざ", "足首")):
        return "service"
    return "keep"

# Cloth of the Genshin kits hangs on chains of up to 23 links. Every second
# or third one is enough for the springs and much lighter on a phone: the
# others hand their weights to the link above.
thinned = set()
if HERO:
    def chained(b):
        return any(p.search(names[b.name]) for p, _ in CHAIN)
    for root in arm.data.bones:
        if not chained(root) or (root.parent and chained(root.parent)):
            continue
        def deep(b):
            return 1 + max((deep(c) for c in b.children if chained(c)), default=0)
        step = max(1, -(-deep(root) // 7))
        def walk(b, d):
            if d % step and any(chained(c) for c in b.children):
                thinned.add(b.name)
            for c in b.children:
                if chained(c):
                    walk(c, d + 1)
        walk(root, 0)
kinds = {b.name: classify(b.name) for b in arm.data.bones}

def kept_target(bone):
    j = names[bone.name]
    if kinds[bone.name] == "twin":
        twin = next((b for b in arm.data.bones if names[b.name] == TWIN[j]), None)
        if twin:
            return twin
    p = bone.parent
    while p and kinds[p.name] != "keep":
        p = p.parent
    return p

# --------------------------------------------------- merge service weights
groups = mesh.vertex_groups
moved = 0
into, dead = {}, []   # group index -> group that takes its weights
for bone in arm.data.bones:
    if kinds[bone.name] == "keep" or bone.name not in groups:
        continue
    target = kept_target(bone)
    dead.append(bone.name)
    if target is not None:
        into[groups[bone.name].index] = groups.get(target.name) or groups.new(name=target.name)
for v in mesh.data.vertices:          # one pass, however many bones go
    give = [(into[g.group], g.weight) for g in v.groups if g.group in into and g.weight > 0]
    for dst, w in give:
        dst.add([v.index], w, "ADD")
        moved += 1
for name in dead:
    groups.remove(groups[name])
print("PMX2FBX merged_weights=%d" % moved)

# ------------------------------------------------ delete bones, reparent
bpy.context.view_layer.objects.active = arm
bpy.ops.object.mode_set(mode="EDIT")
eb = arm.data.edit_bones
doomed = [b.name for b in arm.data.bones if kinds[b.name] != "keep"]
for b in eb:
    if b.name in doomed:
        continue
    p = b.parent
    while p and p.name in doomed:
        p = p.parent
    b.parent = p
for n in doomed:
    if n in eb:
        eb.remove(eb[n])
bpy.ops.object.mode_set(mode="OBJECT")
print("PMX2FBX removed_bones=%d kept=%d" % (len(doomed), len(arm.data.bones)))

# ------------------------------------------------------------------ rename
def side_of(bone, j):
    if j.startswith("左"):
        return "L"
    if j.startswith("右"):
        return "R"
    x = bone.head_local.x
    return "L" if x > 0.01 else "R" if x < -0.01 else "C"

# Chain roots: a chain bone whose parent is not in the same chain family.
renames = {}
counters = {}
def family(j):
    return next((pfx for p, pfx in CHAIN if p.search(j)), None)

for bone in arm.data.bones:
    j = names.get(bone.name, bone.name)
    if j in CORE:
        renames[bone.name] = CORE[j]
        continue
    fam = family(j)
    if not fam:
        continue
    depth, p = 0, bone.parent
    while p and family(names.get(p.name, p.name)) == fam:
        depth, p = depth + 1, p.parent
    root = bone
    while root.parent and family(names.get(root.parent.name, root.parent.name)) == fam:
        root = root.parent
    if fam == "Hair":
        def depth_below(child):
            d, q = 0, child
            while q and q != root:
                d, q = d + 1, q.parent
            return d
        chain_len = 1 + max((depth_below(c) for c in root.children_recursive
                             if family(names.get(c.name, c.name)) == "Hair"), default=0)
        prefix = "+HairB" if chain_len >= 3 else "+HairS"
    else:
        prefix = fam
    s = side_of(root, names.get(root.name, root.name))
    key = (prefix, s, root.name)
    if key not in counters:
        counters[key] = len([k for k in counters if k[0] == prefix and k[1] == s])
    letter = chr(ord("A") + counters[key] % 26)
    name = "%s %s %s%02d" % (prefix, s, letter, depth + 1)
    if HERO:
        # Branching chains and more than 26 roots: every bone needs its own name.
        n = 0
        while name in renames.values():
            n += 1
            name = "%s %s %s%s%02d" % (prefix, s, letter, chr(ord("a") + n % 26) * (1 + n // 26), depth + 1)
    renames[bone.name] = name

HERO_COAT = {renames.get(b.name, b.name) for b in arm.data.bones
             if HERO and HERO.get("coat_bones") and re.search(HERO["coat_bones"][1], names.get(b.name, b.name))}
for old, new in renames.items():
    if old in groups:
        groups[old].name = new
    arm.data.bones[old].name = new
print("PMX2FBX renamed=%d" % len(renames))
missing = [v for v in ("Bip001 Pelvis", "Bip001 Spine2", "Bip001 Head",
                       "Bip001 L Thigh", "Bip001 R Thigh", "Bip001 L Calf",
                       "Bip001 R Calf", "Bip001 L Foot", "Bip001 R Foot")
           if v not in arm.data.bones]
print("PMX2FBX missing_core=%s" % (missing or "none"))

# ------------------------------------------------------------ split meshes
FACE = {"颜", "目", "白目", "眉毛", "睫", "口舌", "齿", "目光", "目色", "目影"}
SLOT = {"体": "Body", "体1": "Body", "饰": "Body", "裤": "Dress", "髮": "Hair"}

def mat_jp(m):
    return getattr(getattr(m, "mmd_material", None), "name_j", "") or m.name

def base_texture(m):
    node = m.node_tree.nodes.get("mmd_base_tex") if m.use_nodes else None
    return os.path.basename(node.image.filepath.replace("\\", "/")) if node and node.image else ""

def toon_texture(m):
    node = m.node_tree.nodes.get("mmd_toon_tex") if m.use_nodes else None
    return os.path.basename(node.image.filepath.replace("\\", "/")) if node and node.image else ""

PARTS = {}   # part -> {"diffuse": source file, "ramp": source file}
if HERO:
    FACE = {"颜", "颜2", "顏", "顏2", "面", "白目", "目白", "目", "目星", "星目", "目光", "眉", "眉毛", "眉影", "睫",
            "睫眉", "二重", "口舌", "口齿", "齿", "齒"}
    SKIN = {"颜", "颜2", "顏", "顏2", "面"}
    have = {}
    for folder, _, files in os.walk(src_dir):
        for f in files:
            have.setdefault(f.lower(), os.path.join(folder, f))
    # Shine shells over the hair, the blush card and anything whose texture is
    # not in the kit are extras of the MMD version: leave them out.
    SHELL = {"spa_h.png", "sp.png", "表情.png"}
    counts = {}
    for poly in mesh.data.polygons:
        counts[poly.material_index] = counts.get(poly.material_index, 0) + 1
    gone, SLOT, cloth = set(), {}, {}
    for i, m in enumerate(mesh.data.materials):
        name, tex = mat_jp(m), base_texture(m)
        if tex.lower() in SHELL or tex.lower() not in have or name in HERO.get("drop", ()):
            gone.add(i)
        elif name not in FACE and toon_texture(m) not in ("hair.bmp", "skin.bmp"):
            cloth[tex] = cloth.get(tex, 0) + counts.get(i, 0)
    if gone:
        import bmesh
        bm = bmesh.new()
        bm.from_mesh(mesh.data)
        bmesh.ops.delete(bm, geom=[f for f in bm.faces if f.material_index in gone], context="FACES")
        bm.to_mesh(mesh.data)
        bm.free()
    print("PMX2FBX dropped=%s" % [mat_jp(mesh.data.materials[i]) for i in sorted(gone)])
    # A lining is modelled on the very surface of the cloth, facing the other
    # way, and is drawn from one side only. Cloth here is drawn from both, so
    # lift the lining off by two millimetres, to its own side.
    lining = {i for i, m in enumerate(mesh.data.materials) if i not in gone
              and not m.mmd_material.is_double_sided and not m.mmd_material.enabled_toon_edge}
    lifted = {}
    tree = mathutils.kdtree.KDTree(len(mesh.data.polygons))
    for poly in mesh.data.polygons:
        tree.insert(poly.center, poly.index)
    tree.balance()
    for poly in mesh.data.polygons:
        # Only where another face really lies on the same spot.
        if poly.material_index in lining and any(
                mesh.data.polygons[i].normal.dot(poly.normal) < -.5 for _, i, _ in tree.find_range(poly.center, .0003)):
            for v in poly.vertices:
                lifted[v] = lifted.get(v, mathutils.Vector()) + poly.normal * poly.area
    if lifted:
        moves = {v: n.normalized() * .002 for v, n in lifted.items()}
        blocks = mesh.data.shape_keys.key_blocks if mesh.data.shape_keys else []
        for v, d in moves.items():
            mesh.data.vertices[v].co += d
            for kb in blocks:
                kb.data[v].co += d
    print("PMX2FBX lining=%s vertices=%d" % ([mat_jp(mesh.data.materials[i]) for i in sorted(lining)], len(lifted)))
    if mesh.data.shape_keys:
        blocks = mesh.data.shape_keys.key_blocks
        for kb in [k for k in blocks if k != mesh.data.shape_keys.reference_key and k.name not in EXPRESSIONS]:
            mesh.shape_key_remove(kb)
        print("PMX2FBX shapes=%d missing=%s" % (len(blocks) - 1, ascii(sorted(EXPRESSIONS - {k.name for k in blocks}))))
    order = sorted(cloth, key=lambda t: -cloth[t])
    clothes = {t: ("Body", "Dress", "Trim", "TrimB")[k] for k, t in enumerate(order)}
    faces = {}
    for i, m in enumerate(mesh.data.materials):
        if i not in gone and mat_jp(m) in FACE:
            faces[base_texture(m)] = faces.get(base_texture(m), 0) + counts.get(i, 0)
    main_face = max(faces, key=faces.get)   # the irises are painted on the hair sheet
    for i, m in enumerate(mesh.data.materials):
        if i in gone:
            continue
        name, tex, toon = mat_jp(m), base_texture(m), toon_texture(m)
        if name in FACE:
            # Brows, lashes and the mouth get no ink outline: it keeps its width
            # with distance and would fill small eyes with black.
            part = "Eye" if tex != main_face else "Face" if name in SKIN else "EyeLine"
            ramp = None
        elif toon == "hair.bmp":
            part, ramp = "Hair", "hair.bmp"
        elif toon == "skin.bmp":
            part, ramp = "Skin", "skin.bmp"
        else:
            part, ramp = clothes[tex], "toon_defo.bmp"
        if name in HERO.get("coat", ()):
            part = "Coat" + part
        # The same kind of surface painted on another sheet is a part of its own.
        base, n = part, 1
        while part in PARTS and PARTS[part]["diffuse"] != tex:
            n += 1
            part = base + chr(ord("A") + n - 1)
        PARTS[part] = {"diffuse": tex, "ramp": ramp}
        SLOT[name] = part
    # A material shared by the cape and the clothes: the faces that hang on
    # the cape's own bones come off with it.
    split = HERO.get("coat_bones")
    if split:
        shared, bones_re = split
        slot = next(i for i, m in enumerate(mesh.data.materials) if mat_jp(m) == shared)
        copy = mesh.data.materials[slot].copy()
        copy.mmd_material.name_j = shared + "+coat"
        mesh.data.materials.append(copy)
        index = len(mesh.data.materials) - 1
        cape = {g.index for g in mesh.vertex_groups if g.name in HERO_COAT}
        for poly in mesh.data.polygons:
            if poly.material_index != slot:
                continue
            share = sum(g.weight for v in poly.vertices for g in mesh.data.vertices[v].groups if g.group in cape)
            if share > .5 * len(poly.vertices):
                poly.material_index = index
        PARTS["Coat" + SLOT[shared]] = dict(PARTS[SLOT[shared]])
        SLOT[shared + "+coat"] = "Coat" + SLOT[shared]

bpy.ops.object.select_all(action="DESELECT")
mesh.select_set(True)
bpy.context.view_layer.objects.active = mesh
bpy.ops.object.mode_set(mode="EDIT")
bpy.ops.mesh.select_all(action="DESELECT")
for i, m in enumerate(mesh.data.materials):
    if m and mat_jp(m) in FACE:
        mesh.active_material_index = i
        bpy.ops.object.material_slot_select()
bpy.ops.mesh.separate(type="SELECTED")
bpy.ops.object.mode_set(mode="OBJECT")
face = next(o for o in bpy.context.selected_objects if o != mesh)
mesh.name, face.name = "Body", "Face"

def collapse(obj, mapping, default):
    """Merge material slots by part name into one material per part."""
    order = []
    used = {poly.material_index for poly in obj.data.polygons}
    for i, m in enumerate(obj.data.materials):
        part = mapping.get(mat_jp(m), default) if m else default
        if part not in order and (i in used or not HERO):
            order.append(part)
    new = {p: bpy.data.materials.new(ID + "_" + p) for p in order}
    remap = [mapping.get(mat_jp(m), default) if m else default for m in obj.data.materials]
    remap = [order.index(p) if p in order else 0 for p in remap]
    # materials.clear() resets every polygon to slot 0, so remap afterwards.
    target = [remap[poly.material_index] for poly in obj.data.polygons]
    obj.data.materials.clear()
    for p in order:
        obj.data.materials.append(new[p])
    obj.data.polygons.foreach_set("material_index", target)
    obj.data.update()
    counts = [target.count(i) for i in range(len(order))]
    print("PMX2FBX %s faces_per_slot=%s" % (obj.name, dict(zip(order, counts))))
    return order

body_parts = collapse(mesh, SLOT, "Body")
face_parts = collapse(face, {n: p for n, p in SLOT.items() if p.startswith(("Face", "Eye"))} if HERO else {}, "Face")
print("PMX2FBX body_slots=%s face_slots=%s" % (body_parts, face_parts))

# ------------------------------------------------------------- clean up
for obj in (mesh, face):
    bpy.ops.object.select_all(action="DESELECT")
    obj.select_set(True)
    bpy.context.view_layer.objects.active = obj
    bpy.ops.object.vertex_group_clean(group_select_mode="ALL", limit=0.001)
    bpy.ops.object.vertex_group_limit_total(group_select_mode="ALL", limit=4)
    bpy.ops.object.vertex_group_normalize_all(group_select_mode="ALL", lock_active=False)
    for mod in obj.modifiers:
        if mod.type == "ARMATURE":
            mod.object = arm
for obj in list(bpy.data.objects):
    if obj not in (arm, mesh, face):
        bpy.data.objects.remove(obj, do_unlink=True)
for obj in (arm, mesh, face):
    if obj.parent and obj.parent not in (arm,):
        mat = obj.matrix_world.copy()
        obj.parent = None if obj == arm else arm
        obj.matrix_world = mat
arm.name = ID

# ---------------------------------------------------------------- export
bpy.ops.object.select_all(action="DESELECT")
for obj in (arm, mesh, face):
    obj.select_set(True)
fbx = os.path.join(OUT, ID + ".fbx")
bpy.ops.export_scene.fbx(filepath=fbx, use_selection=True, object_types={"ARMATURE", "MESH"},
                         add_leaf_bones=False, bake_anim=False, apply_scale_options="FBX_SCALE_ALL",
                         bake_space_transform=True,
                         axis_forward="-Z", axis_up="Y", mesh_smooth_type="FACE",
                         use_armature_deform_only=False, primary_bone_axis="Y",
                         secondary_bone_axis="X", use_mesh_modifiers=False, path_mode="AUTO")
print("PMX2FBX fbx=%s height=%.3f" % (fbx, max(mesh.dimensions.z, face.dimensions.z)))

# --------------------------------------------------------------- textures
settings = bpy.context.scene.render.image_settings
settings.file_format = "PNG"
settings.color_mode = "RGBA"
settings.color_depth = "8"
# save_render bakes the scene view transform (AgX by default) into the file:
# blacks were lifted and data maps shifted (LightMap 0,128,0 came out 27,121,0).
scene = bpy.context.scene
scene.view_settings.view_transform = "Standard"
scene.view_settings.look = "None"
scene.view_settings.exposure = 0
scene.view_settings.gamma = 1

def write_png(img, path):
    # Raw buffer write, no colour management.
    img.filepath_raw = path
    img.file_format = "PNG"
    img.save()

def save_copy(src_name, dst_name):
    path = os.path.join(src_dir, "textures", src_name)
    img = bpy.data.images.load(path, check_existing=False)
    img.reload()
    assert img.size[0] > 0, "unreadable texture " + src_name
    write_png(img, os.path.join(OUT, "Textures", dst_name))

def save_flat(dst_name, rgba, size=256):
    img = bpy.data.images.new(dst_name, size, size, alpha=True)
    img.colorspace_settings.name = "Non-Color"
    img.pixels = list(rgba) * (size * size)
    write_png(img, os.path.join(OUT, "Textures", dst_name))

if HERO:
    import json
    # One file per source picture, whatever number of parts uses it.
    files, parts = {}, []
    for part in body_parts + face_parts:
        info = PARTS[part]
        entry = {"part": part, "coat": part.startswith("Coat"), "face": part.startswith(("Face", "Eye"))}
        for kind, src in (("diffuse", info["diffuse"]), ("ramp", info["ramp"])):
            if not src:
                continue
            if src not in files:
                files[src] = "%s_%s" % (part, "Diffuse" if kind == "diffuse" else "Ramp")
                img = bpy.data.images.load(have[src.lower()], check_existing=False)
                img.reload()
                assert img.size[0] > 0, "unreadable texture " + src
                write_png(img, os.path.join(OUT, "Textures", files[src] + ".png"))
            entry[kind] = files[src]
        parts.append(entry)
    with open(os.path.join(OUT, "hero.json"), "w", encoding="utf-8") as f:
        json.dump({"id": ID, "parts": parts}, f, ensure_ascii=False, indent=1)
    save_flat("Body_LightMap.png", (0.0, 0.5, 0.0, 0.3))
else:
    tex = os.listdir(os.path.join(src_dir, "textures"))
    body_src = next(t for t in tex if t.startswith("体1"))
    save_copy(body_src, "Body_Diffuse.png")
    save_copy("体2.tga", "Dress_Diffuse.png")
    save_copy("体2.tga", "Hair_Diffuse.png")
    save_copy("颜.tga", "Face_Diffuse.png")
    save_copy("skin.bmp", "Body_Ramp.png")
    save_copy("skin.bmp", "Dress_Ramp.png")
    save_copy("hair.bmp", "Hair_Ramp.png")
    # Placeholders: G=.5 neutral shadow threshold, A=.3 "not skin" (legs are covered).
    for part in ("Body", "Dress", "Hair"):
        save_flat(part + "_LightMap.png", (0.0, 0.5, 0.0, 0.3))
save_flat("FaceMap.png", (0.5, 0.5, 0.5, 1.0))
save_flat("Face_LightMap.png", (0.5, 0.5, 0.5, 1.0))
print("PMX2FBX textures=%s" % sorted(os.listdir(os.path.join(OUT, "Textures"))))
print("PMX2FBX OK")
