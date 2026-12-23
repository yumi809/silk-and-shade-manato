# Report which model textures Blender can read: blender -b --python check_textures.py -- <textures_dir>
import os
import sys
import bpy

folder = sys.argv[sys.argv.index("--") + 1]
for name in sorted(os.listdir(folder)):
    path = os.path.join(folder, name)
    with open(path, "rb") as f:
        head = f.read(18)
    try:
        img = bpy.data.images.load(path, check_existing=False)
        ok = img.has_data or len(img.pixels) > 0
        print("TEX %s size=%s ok=%s header=%s" % (name, tuple(img.size), ok, head[:4].hex()))
    except Exception as e:
        print("TEX %s FAIL %s header=%s" % (name, e, head.hex()))
