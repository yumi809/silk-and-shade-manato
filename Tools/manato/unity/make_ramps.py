# Shadow ramps for MMD-derived characters in the miHoYo toon shader.
# Layout (as ToonBody samples it): 10 rows; row k (material k+1) at
# v = 1 - (k*0.1 + 0.05) is the warm/day ramp, v = 1 - (k*0.1 + 0.55) the
# cool/night ramp. U is the shadow coordinate: 0 = deepest shadow, 1 = edge.
import sys
from PIL import Image

W, H = 256, 20
PALETTES = {
    # deep, mid, edge (multipliers applied to the albedo). Kept light: the
    # outfit is mostly black, and darker ramps make it read as a void.
    "Body":  ((0.88, 0.76, 0.78), (0.93, 0.84, 0.84), (1.00, 0.95, 0.93)),
    "Dress": ((0.78, 0.74, 0.86), (0.85, 0.82, 0.92), (0.96, 0.94, 0.99)),
    "Hair":  ((0.82, 0.68, 0.76), (0.89, 0.78, 0.84), (0.98, 0.93, 0.95)),
}

def lerp(a, b, t):
    return tuple(a[i] + (b[i] - a[i]) * t for i in range(3))

def ramp(deep, mid, edge, cool):
    row = []
    for x in range(W):
        u = x / (W - 1)
        if u < 0.55:
            c = lerp(deep, mid, u / 0.55)
        else:
            t = (u - 0.55) / 0.45
            c = lerp(mid, edge, t * t * (3 - 2 * t))
        if cool:
            c = (c[0] * 0.93, c[1] * 0.94, min(1, c[2] * 1.03))
        row.append(tuple(int(round(max(0, min(1, v)) * 255)) for v in c))
    return row

def main(out_dirs):
    for name, (deep, mid, edge) in PALETTES.items():
        img = Image.new("RGB", (W, H))
        warm, cool = ramp(deep, mid, edge, False), ramp(deep, mid, edge, True)
        for y in range(H):
            row = warm if y < H // 2 else cool
            for x in range(W):
                img.putpixel((x, y), row[x])
        for d in out_dirs:
            img.save(f"{d}/{name}_Ramp.png")
        print("ramp", name, warm[0], warm[-1])

if __name__ == "__main__":
    main(sys.argv[1:])
