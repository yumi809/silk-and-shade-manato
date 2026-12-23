"""Prepare an official HoYoverse MMD model for Unity in one go.

    python Tools/manato/prepare.py <path to the .pmx, or the unpacked folder>

The character is recognised by the file name (blender/heroes.py).

Needs Blender with the mmd_tools add-on and Pillow. Result: models/<Id>
(ignored by git, never publish it).
"""
import glob
import os
import re
import shutil
import subprocess
import sys

HERE = os.path.dirname(os.path.abspath(__file__))
ROOT = os.path.dirname(os.path.dirname(HERE))
WORK = os.path.join(ROOT, "work")
sys.path.insert(0, os.path.join(HERE, "blender"))
from heroes import NAMES  # noqa: E402

DONE = "\nDone! Now open this folder in Unity (step 4 in the README)."


def stop(text):
    print("\n[!] " + text)
    sys.exit(1)


def find_pmx(path):
    if os.path.isdir(path):
        found = glob.glob(os.path.join(glob.escape(path), "**", "*.pmx"), recursive=True)
        # The archive also holds weapons and pets: take the character.
        found = [p for p in found if any(n in os.path.basename(p) for n in NAMES)] or found
        path = max(found, key=os.path.getsize) if found else ""
    if not path.lower().endswith(".pmx") or not os.path.isfile(path):
        stop("No .pmx model file found. Unpack the archive and drop its .pmx file here")
    if "武器" in os.path.basename(path):
        stop("武器.pmx is the weapon. Use the other .pmx from the same archive, the one with the character's name")
    return os.path.abspath(path)


def who(pmx):
    name = os.path.basename(pmx)
    hero = next((NAMES[n] for n in NAMES if n in name), None)
    if not hero:
        stop("Unknown character: %s. Keep the file name from the archive. Supported: %s" % (name, ", ".join(NAMES.values())))
    return hero


def find_blender():
    on_path = shutil.which("blender")
    if on_path:
        return on_path
    found = glob.glob(r"C:\Program Files\Blender Foundation\Blender *\blender.exe")
    if not found:
        stop("Blender was not found. Install it from https://www.blender.org/download/")
    return max(found, key=lambda p: [int(n) for n in re.findall(r"\d+", os.path.basename(os.path.dirname(p)))])


def main():
    if len(sys.argv) < 2:
        stop("Drop the .pmx model file onto prepare_model.bat")
    pmx = find_pmx(sys.argv[1])
    hero, blender = who(pmx), find_blender()
    model = os.path.join(ROOT, "models", hero)
    try:
        import PIL  # noqa: F401
    except ImportError:
        print("Installing Pillow…")
        if subprocess.call([sys.executable, "-m", "pip", "install", "pillow"]):
            stop("Pillow could not be installed. Run: python -m pip install pillow")
    os.makedirs(os.path.join(model, "Textures"), exist_ok=True)
    os.makedirs(WORK, exist_ok=True)

    def run(title, script, *args):
        print(title, flush=True)
        done = subprocess.run([blender, "-b", "--python-exit-code", "1", "--python",
                               os.path.join(HERE, "blender", script), "--", *args],
                              capture_output=True, text=True, encoding="utf-8", errors="replace")
        if done.returncode:
            log = os.path.join(WORK, "error.txt")
            with open(log, "w", encoding="utf-8") as f:
                f.write(done.stdout + done.stderr)
            if "NO_MMD_TOOLS" in done.stdout + done.stderr:
                stop("The mmd_tools add-on is missing in Blender: Edit → Preferences → Get Extensions → MMD Tools → Install")
            stop("Something went wrong, details: " + log)

    print("Character: " + hero)
    if hero != "Manato":
        run("Converting the model for Unity…", "pmx_to_fbx.py", pmx, model, hero)
        print(DONE)
        return
    # Manato also gets separate layers of clothes and a body under them.
    run("1/5  Converting the model for Unity…", "pmx_to_fbx.py", pmx, model)
    subprocess.check_call([sys.executable, os.path.join(HERE, "unity", "make_ramps.py"),
                           os.path.join(model, "Textures")], stdout=subprocess.DEVNULL)
    layers = os.path.join("manato_layers", "")
    run("2/5  Splitting the outfit into parts…", layers + "parts.py", model, WORK)
    run("3/5  Finding the edges of the outfit…", layers + "isl.py", model, WORK)
    run("4/5  Measuring the body shape…", layers + "hull.py", model, WORK)
    run("5/5  Building the outfit layers, this is the longest step…", layers + "layers.py", model, WORK)
    for name in ("ManatoLayers.fbx", "layers.txt"):
        shutil.copy(os.path.join(WORK, name), model)
    for path in glob.glob(os.path.join(glob.escape(WORK), "*_Diffuse.png")):
        shutil.copy(path, os.path.join(model, "Textures"))
    print(DONE)


if __name__ == "__main__":
    if hasattr(sys.stdout, "reconfigure"):
        sys.stdout.reconfigure(encoding="utf-8", errors="replace")
    main()
