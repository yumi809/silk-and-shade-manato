# Sources and licenses

The [MIT License](LICENSE) covers the original code and documentation that the authors have the right to license. The dependencies and data below keep their own licenses.

## Unity and tools

- [Packages/manifest.json](Packages/manifest.json) and [Packages/packages-lock.json](Packages/packages-lock.json) list the Unity Package Manager dependencies. The Unity editor, URP, Input System, TextMesh Pro, UGUI and Mathematics are installed by your own Unity; see the license file in each package.
- [Tools/mobile_assets.py](Tools/mobile_assets.py) and [Tools/load_filter.py](Tools/load_filter.py) depend on UnityPy and lz4. The audio scripts use NumPy, SciPy, soundfile and others. All of them are optional; the fabric preview needs no Python packages.

## Data and reference implementations

- [subtle.csv](Tools/keqing-idle/subtle.csv) and [listening.csv](Tools/keqing-idle/listening.csv) come from the CC0 humanoid animations [idle-subtle](https://github.com/Mesh2Motion/mesh2motion-app/blob/342da14956893dab0d2a4687588c2ce09f423e01/static/assets/human/animations/idle-subtle.glb) and [idle-listening](https://github.com/Mesh2Motion/mesh2motion-app/blob/342da14956893dab0d2a4687588c2ce09f423e01/static/assets/human/animations/idle-listening.glb) by Mesh2Motion. Each table has 64 samples of the arm and wrist rotation relative to the first frame, with the mean removed and the loop smoothed.
- [music.py](Tools/ambience/music.py) downloads CC0 samples from [VSCO 2 Community Edition](https://github.com/sgossner/VSCO-2-CE/tree/440300901dfe9275fd84e0b7763af1f8443ae62e) when it runs. The samples are not in this repository.

## Characters

- The characters, names and related materials of Genshin Impact, Honkai: Star Rail and Zenless Zone Zero belong to HoYoverse (miHoYo). This repository gives no license to share the original models, textures, animation files, recordings or mesh data.
- The models, their textures and everything made from them (`models/`, `work/`, `Assets/AssetsRaw/`, `Builds/`) are not in the repository and must not be added to it. Everyone downloads them from the official pages; the terms are in each model's archive.
- The recordings, wallpapers and pictures in `Docs/Manato`, on the page and in the releases show characters © HoYoverse.
- `Tools/manato/blender/export_random_play.py` and `RandomPlayImport.cs` are made for the Random Play scene from Open3DLab (CC BY-NC-ND 4.0). The scene itself is not included; without it only the colored backgrounds are available.
- The menu icons and interface sounds are made by the scripts in `Tools/manato/ui`.

## Gallery navigation

Game icons identify the corresponding HoYoverse galleries. Artwork belongs to the respective rights holders and is excluded from the code license. Sources are the official App Store listings for [Genshin Impact](https://apps.apple.com/app/id1517783697), [Honkai: Star Rail](https://apps.apple.com/app/id1599719154) and [Zenless Zone Zero](https://apps.apple.com/app/id1606356401).
