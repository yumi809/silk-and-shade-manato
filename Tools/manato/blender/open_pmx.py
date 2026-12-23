# Open Blender with a PMX imported via mmd_tools, framed in Material Preview.
# Usage: blender --python open_pmx.py -- <file.pmx>
import os
import sys
import bpy
import addon_utils

pmx = sys.argv[sys.argv.index("--") + 1]
# The add-on may come from any extension repository, or be an old-style add-on.
MMD = next(("bl_ext.%s.mmd_tools" % r.module for r in bpy.context.preferences.extensions.repos
            if os.path.isdir(os.path.join(r.directory, "mmd_tools"))), "mmd_tools")
if not addon_utils.enable(MMD, default_set=False):
    sys.exit("NO_MMD_TOOLS")

# Start from an empty scene (no default cube, camera or light).
for obj in list(bpy.data.objects):
    bpy.data.objects.remove(obj, do_unlink=True)

bpy.ops.mmd_tools.import_model(filepath=pmx, scale=0.08,
                               types={"MESH", "ARMATURE", "PHYSICS", "MORPHS"})

# Hide MMD rigid bodies and joints so only the character is visible.
for obj in bpy.data.objects:
    if getattr(obj, "mmd_type", "NONE") in ("RIGID_GRP_OBJ", "JOINT_GRP_OBJ", "RIGID_BODY", "JOINT"):
        obj.hide_set(True)


def frame_view():
    for window in bpy.context.window_manager.windows:
        for area in window.screen.areas:
            if area.type != "VIEW_3D":
                continue
            space = area.spaces.active
            space.shading.type = "MATERIAL"
            space.overlay.show_bones = False
            region = next(r for r in area.regions if r.type == "WINDOW")
            with bpy.context.temp_override(window=window, area=area, region=region):
                bpy.ops.view3d.view_axis(type="FRONT")
                meshes = [o for o in bpy.context.view_layer.objects
                          if o.type == "MESH" and o.visible_get()]
                bpy.ops.object.select_all(action="DESELECT")
                for m in meshes:
                    m.select_set(True)
                bpy.ops.view3d.view_selected()
    return None


bpy.app.timers.register(frame_view, first_interval=1.0)
