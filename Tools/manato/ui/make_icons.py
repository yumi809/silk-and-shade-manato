"""Draw the menu icons (own line art, no font needed).

    python make_icons.py <Assets/Resources/Stockings>

Writes AtelierGlyphs.png: 8 columns of 128 px cells, white on transparent, in
the order of the Glyph enum in WardrobePanel.cs.
"""
import math
import pathlib
import sys
from PIL import Image, ImageDraw

K, CELL = 4, 128          # supersampling, cell size
W = 7                     # line width in cell pixels


class Pen:
    def __init__(self):
        self.im = Image.new("L", (CELL * K, CELL * K), 0)
        self.d = ImageDraw.Draw(self.im)

    def line(self, *pts, w=W, close=False, ink=255):
        p = [(x * K, y * K) for x, y in pts]
        if close:
            p.append(p[0])
        self.d.line(p, fill=ink, width=int(w * K), joint="curve")
        r = w * K / 2
        for x, y in p:
            self.d.ellipse((x - r, y - r, x + r, y + r), fill=ink)

    def arc(self, x, y, r, a=0, b=360, ry=None, w=W, ink=255):
        ry = ry or r
        n = max(12, int(abs(b - a) / 6))
        self.line(*[(x + r * math.cos(math.radians(a + (b - a) * i / n)),
                     y + ry * math.sin(math.radians(a + (b - a) * i / n))) for i in range(n + 1)], w=w, ink=ink)

    def dot(self, x, y, r, ink=255):
        self.d.ellipse(((x - r) * K, (y - r) * K, (x + r) * K, (y + r) * K), fill=ink)

    def fill(self, *pts):
        self.d.polygon([(x * K, y * K) for x, y in pts], fill=255)

    def slash(self):
        self.line((30, 98), (98, 30), w=17, ink=0)
        self.line((30, 98), (98, 30))


def rays(p, r0, r1, n=8, off=0):
    for i in range(n):
        a = 2 * math.pi * i / n + off
        p.line((64 + r0 * math.cos(a), 64 + r0 * math.sin(a)), (64 + r1 * math.cos(a), 64 + r1 * math.sin(a)))


def stocking(p): p.line((48, 28), (78, 28), (78, 72), (98, 88), (92, 100), (72, 100), (48, 82), close=True); p.line((48, 42), (78, 42))
def hanger(p): p.arc(64, 38, 10, 180, 405); p.line((64, 50), (64, 58), (100, 88), (28, 88), (64, 58))
def sun(p): p.arc(64, 64, 16); rays(p, 28, 38)
def wind(p): p.arc(78, 46, 12, -180, 90); p.line((28, 58), (78, 58)); p.arc(88, 84, 11, 90, -90); p.line((36, 73), (88, 73)); p.line((28, 88), (62, 88))
def reset(p): p.arc(64, 64, 32, -50, 250); p.line((66, 22), (86, 38), (66, 50))
def camera(p): p.line((28, 44), (46, 44), (54, 33), (74, 33), (82, 44), (100, 44), (100, 92), (28, 92), close=True); p.arc(64, 67, 14)
def eye(p): p.line(*[(28 + 72 * i / 20, 64 - 24 * math.sin(math.pi * i / 20)) for i in range(21)]); p.line(*[(28 + 72 * i / 20, 64 + 24 * math.sin(math.pi * i / 20)) for i in range(21)]); p.arc(64, 64, 9)
def eye_off(p): eye(p); p.slash()
def close(p): p.line((40, 40), (88, 88)); p.line((88, 40), (40, 88))
def grip(p): p.line((36, 56), (92, 56)); p.line((36, 72), (92, 72))
def pose(p): p.arc(64, 44, 16); p.arc(64, 100, 32, 180, 360)
def play(p): p.line((46, 34), (94, 64), (46, 94), close=True)
def undo(p): p.line((46, 32), (30, 50), (46, 68)); p.line((30, 50), (76, 50)); p.arc(76, 70, 20, -90, 90); p.line((76, 90), (50, 90))
def repair(p): p.line((36, 92), (72, 56), w=11); p.arc(82, 46, 17, 20, 290)
def unpin(p): p.line((48, 32), (80, 32), (76, 60), (88, 72), (40, 72), (52, 60), close=True); p.line((64, 72), (64, 100)); p.slash()
def volume(p): p.line((30, 54), (44, 54), (62, 38), (62, 90), (44, 74), (30, 74), close=True); p.arc(64, 64, 16, -45, 45); p.arc(64, 64, 32, -45, 45)
def muted(p): p.line((30, 54), (44, 54), (62, 38), (62, 90), (44, 74), (30, 74), close=True); p.line((78, 54), (98, 74)); p.line((98, 54), (78, 74))
def wind_off(p): wind(p); p.slash()
def bloom(p): p.dot(64, 64, 9); [p.arc(64 + 20 * math.cos(a), 64 + 20 * math.sin(a), 13) for a in [2 * math.pi * i / 5 - math.pi / 2 for i in range(5)]]
def outline(p): p.line((34, 94), (40, 72), (80, 32), (96, 48), (56, 88), close=True); p.line((70, 42), (86, 58))
def rim(p): p.arc(64, 64, 32); p.arc(64, 64, 20, -70, 70, w=11)
def lock(p): p.line((38, 60), (90, 60), (90, 98), (38, 98), close=True); p.line((48, 60), (48, 46)); p.arc(64, 46, 16, 180, 360); p.line((80, 46), (80, 60)); p.dot(64, 79, 6)
def unlock(p): p.line((38, 60), (90, 60), (90, 98), (38, 98), close=True); p.line((48, 60), (48, 42)); p.arc(64, 42, 16, 180, 340); p.dot(64, 79, 6)
def chevron(p): p.line((52, 36), (80, 64), (52, 92))
def check(p): p.line((34, 66), (56, 88), (96, 42))
def star(p, r0=36, r1=15, n=5):
    p.fill(*[(64 + (r0 if i % 2 == 0 else r1) * math.sin(math.pi * i / n), 66 - (r0 if i % 2 == 0 else r1) * math.cos(math.pi * i / n)) for i in range(2 * n)])
def spark(p): star(p)
def emblem(p): star(p, 38, 11, 4)
def cursor(p): p.line((42, 28), (42, 92), (58, 78), (70, 102), (82, 96), (70, 72), (92, 70), close=True)
def pause(p): p.line((50, 38), (50, 90), w=10); p.line((78, 38), (78, 90), w=10)


ORDER = [stocking, hanger, sun, wind, reset, camera, eye, eye_off, close, grip, pose, play, undo, repair, unpin, volume,
         muted, wind_off, bloom, outline, rim, lock, unlock, chevron, check, spark, emblem, cursor, pause]

if __name__ == "__main__":
    rows = math.ceil(len(ORDER) / 8)
    alpha = Image.new("L", (8 * CELL, rows * CELL), 0)
    for i, draw in enumerate(ORDER):
        pen = Pen()
        draw(pen)
        alpha.paste(pen.im.resize((CELL, CELL), Image.LANCZOS), (i % 8 * CELL, i // 8 * CELL))
    sheet = Image.merge("RGBA", [Image.new("L", alpha.size, 255)] * 3 + [alpha])
    sheet.save(pathlib.Path(sys.argv[1]) / "AtelierGlyphs.png")
