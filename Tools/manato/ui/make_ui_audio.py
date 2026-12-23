# Generates the placeholder sounds and fibre tile the upstream UI loads from
# Resources/Stockings (the originals are not in the repository).
#   python -I make_ui_audio.py <Assets/Resources/Stockings>
import math, os, random, struct, sys, wave, zlib

out = sys.argv[1]
RATE = 44100
random.seed(7)

def write(name, samples):
    with wave.open(os.path.join(out, name + ".wav"), "wb") as w:
        w.setnchannels(1); w.setsampwidth(2); w.setframerate(RATE)
        w.writeframes(b"".join(struct.pack("<h", int(max(-1, min(1, s)) * 32000)) for s in samples))

def env(i, n, attack, release):
    a = min(1, i / max(1, attack)); r = min(1, (n - i) / max(1, release))
    return a * r

def noise(n, cutoff):
    # one-pole low-pass white noise
    y = 0; k = cutoff; res = []
    for _ in range(n):
        y += k * (random.uniform(-1, 1) - y); res.append(y)
    peak = max(abs(v) for v in res) or 1
    return [v / peak for v in res]

# Ambient pad: slow minor-seventh chord, 24 s, loops (fades meet in silence).
n = RATE * 24
notes = [110.0, 130.81, 164.81, 196.0, 246.94]
pad = []
for i in range(n):
    t = i / RATE
    s = sum(math.sin(2 * math.pi * f * t + j) * (0.5 + 0.5 * math.sin(2 * math.pi * (0.05 + j * 0.013) * t))
            for j, f in enumerate(notes)) / len(notes)
    pad.append(0.22 * s * env(i, n, RATE * 3, RATE * 3))
write("Moonroom", pad)

# Fabric rub loops: soft filtered noise with slow amplitude flutter.
for name, cut in (("Rub", 0.08), ("SkirtRub", 0.04)):
    n = RATE * 2; base = noise(n, cut)
    write(name, [0.5 * v * (0.7 + 0.3 * math.sin(2 * math.pi * 3 * i / RATE)) * env(i, n, 2000, 2000) for i, v in enumerate(base)])

# One-shots: three takes each.
def shot(name, length, cut, tone, decay):
    for k, suffix in enumerate(("", "2", "3")):
        n = int(RATE * length); base = noise(n, cut * (1 + 0.15 * k))
        f = tone * (1 + 0.07 * k)
        write(name + suffix, [(0.6 * v + 0.4 * math.sin(2 * math.pi * f * i / RATE)) * math.exp(-i / (RATE * decay)) * env(i, n, 60, 400)
                              for i, v in enumerate(base)])
shot("Pinch", 0.18, 0.25, 420, 0.04)
shot("Release", 0.22, 0.15, 300, 0.06)
shot("Snap", 0.30, 0.5, 900, 0.05)

# Fibre tile: 256x256 grey knit noise PNG.
size = 256
rows = []
for y in range(size):
    row = bytearray([0])
    for x in range(size):
        v = 128 + 50 * math.sin(x * 0.8) * math.sin(y * 0.8) + random.randint(-40, 40)
        row.append(max(0, min(255, int(v))))
    rows.append(bytes(row))
def chunk(t, d): return struct.pack(">I", len(d)) + t + d + struct.pack(">I", zlib.crc32(t + d) & 0xffffffff)
png = b"\x89PNG\r\n\x1a\n" + chunk(b"IHDR", struct.pack(">IIBBBBB", size, size, 8, 0, 0, 0, 0)) + \
      chunk(b"IDAT", zlib.compress(b"".join(rows), 9)) + chunk(b"IEND", b"")
open(os.path.join(out, "Fiber.png"), "wb").write(png)
print("UI_AUDIO OK", sorted(os.listdir(out)))
