# Manato's outfit layers

The game model has nothing under the jacket, so the torso, the tank top and the lower legs are built separately.
The sizes are measured from the jacket itself (`hull.py`), and the bone weights come from the original mesh.

Run in this order (Blender 5.3; the arguments are the folder with `Manato.fbx` and `Textures/`, then an empty work folder):

```
blender -b --disable-autoexec --python parts.py  -- <model> <work>   # comp.npy: connected parts
blender -b --disable-autoexec --python isl.py    -- <model> <work>   # isl.npy: UV islands
blender -b --disable-autoexec --python hull.py   -- <model> <work>   # volume of the sleeves and jacket
blender -b --disable-autoexec --python layers.py -- <model> <work>   # ManatoLayers.fbx, layers.txt, *_Diffuse.png
```

`ManatoLayers.fbx` and `layers.txt` go to `models/Manato/`, the pictures to `models/Manato/Textures/`,
then run Tools → Silk and Shade → Bake local characters. Do not commit the results: they are made from a HoYoverse model.
An empty file named `fast` in the work folder gives a quick draft (1024 texture, STUDIO light).
