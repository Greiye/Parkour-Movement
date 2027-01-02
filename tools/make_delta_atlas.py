#!/usr/bin/env python3
"""The building pieces' pictures: one atlas of 512x512, 8x8 tiles of 64 px. tools/make_delta_atlas.py, needs Pillow.

Each tile is drawn at 32x32 for 2 m (pixels of 6 cm) and doubled. Flat shapes in six shades of one colour, cool in the shade and warm in
the light, as in tools/pixel_tiles.py: no loose dots. Every tile wraps. Writes demo/textures/delta_atlas.png and prints the average
brightness of each tile, which belongs into Lum in addons/building_module/DeltaTextures.cs.
"""
import random
from PIL import Image

T = 32  # drawn size per tile, upscaled to 64


def clamp(v): return max(0, min(255, int(v + 0.5)))
def shade(c, f): return tuple(clamp(v * f) for v in c)


def ramp(base):
    """0 a deep joint, 1 shade, 2 a little darker, 3 the colour itself, 4 lit, 5 an edge in the sun"""
    out = []
    for f, cool in ((0.46, 10), (0.68, 7), (0.87, 2), (1.0, 0), (1.13, -3), (1.27, -7)):
        r, g, b = base
        out.append((clamp(r * f - cool * 0.5), clamp(g * f), clamp(b * f + cool)))
    return out


class Tile:
    def __init__(self, base, seed):
        self.of, self.rng, self.img = ramp(base), random.Random(seed), Image.new("RGB", (T, T))
        self.img.paste(self.of[3], (0, 0, T, T))

    def dot(self, x, y, s, of=None):
        self.img.putpixel((int(x) % T, int(y) % T), s if isinstance(s, tuple) else (of or self.of)[max(0, min(5, s))])

    def blob(self, cx, cy, wide, high, s, of=None):
        for x in range(-wide, wide + 1):
            for y in range(-high, high + 1):
                if (x / (wide + 0.4)) ** 2 + (y / (high + 0.4)) ** 2 < 1: self.dot(cx + x, cy + y, s, of)

    def block(self, x0, y0, w, h, s):
        for x in range(w):
            for y in range(h):
                if y == h - 1: k = 0 if x < w - 1 else 1
                elif x == w - 1: k = 1
                elif x in (0, w - 2) and y in (0, h - 2) and h > 5: k = 1
                else: k = s + (y == 0) - (y == h - 2 and h > 5)
                self.dot(x0 + x, y0 + y, k)
        if w > 7 and h > 5 and self.rng.random() < 0.5:
            x, y = self.rng.randrange(2, w - 5), self.rng.randrange(2, h - 3)
            for i in range(3): self.dot(x0 + x + i, y0 + y, s - 1)


def courses(high, widths, cracked=False):
    def p(t):
        for c in range(T // high):
            x, row = t.rng.randrange(T), t.rng.sample(widths, len(widths))
            for w in row:
                t.block(x, c * high, w, high, t.rng.choice([2, 3, 3, 4])); x += w
        for _ in range(3 if cracked else 0):
            x, y = t.rng.randrange(T), t.rng.randrange(T)
            for _ in range(t.rng.randrange(7, 13)):
                t.dot(x, y, 0); t.dot(x + 1, y, 4); x += t.rng.choice([-1, 0, 1]); y += 1
    return p


def boards(across, wide=8, grain=5):
    def p(t):
        for b in range(T // wide):
            s, joint = t.rng.choice([2, 3, 3, 4]), t.rng.randrange(T) if b % 2 or wide < 8 else -1      # every other board runs on
            put = (lambda a, v, k: t.dot(a, b * wide + v, k)) if across else (lambda a, v, k: t.dot(b * wide + v, a, k))
            for a in range(T):
                for v in range(wide): put(a, v, 0 if v == wide - 1 or a == joint else s + (v == 0) - (v == wide - 2))
            for _ in range(grain):
                a, v = t.rng.randrange(T), t.rng.randrange(1, max(2, wide - 2))
                for i in range(t.rng.randrange(3, 9)):
                    if (a + i) % T != joint: put(a + i, v, s - 1)
    return p


def cells(points, flat=1.3, joint=0, tones=(2, 3, 3, 4)):
    """Broken faces or cobbles: each pixel belongs to its nearest point"""
    def p(t):
        at = [(t.rng.uniform(0, T), t.rng.uniform(0, T), t.rng.choice(tones)) for _ in range(points)]
        def mine(x, y): return min(range(points), key=lambda i: ((x - at[i][0] + 16) % T - 16) ** 2 + (((y - at[i][1] + 16) % T - 16) * flat) ** 2)
        who = [[mine(x, y) for x in range(T)] for y in range(T)]
        for y in range(T):
            for x in range(T):
                me = who[y][x]
                t.dot(x, y, joint if who[(y + 1) % T][x] != me else 1 if who[y][(x + 1) % T] != me else at[me][2] + (who[y - 1][x] != me))
    return p


def patches(dark=5, light=3, size=(3, 7)):
    """Earth, plaster, leather: a few flat patches a shade off"""
    def p(t):
        for n, s in ((dark, 2), (light, 4)):
            for _ in range(n): t.blob(t.rng.randrange(T), t.rng.randrange(T), t.rng.randrange(*size), t.rng.randrange(1, 4), s)
    return p


def trowel(t):
    """Plaster: a few short marks, half a shade off"""
    half = [tuple((a + b) // 2 for a, b in zip(t.of[3], t.of[k])) for k in (2, 2, 4)]
    for i in range(9):
        x, y, w, s = t.rng.randrange(T), i * 7 + t.rng.randrange(5), t.rng.randrange(3, 9), t.rng.choice(half)
        for k in range(w): t.dot(x + k, y + (k > w // 2), s)


def tufts(n, patch=5):
    def p(t):
        patches(patch, patch - 2)(t)
        for _ in range(n):
            x, y = t.rng.randrange(T), t.rng.randrange(T)
            for i, j, s in ((0, 0, 1), (0, -1, 4), (1, 0, 1), (2, -1, 4), (1, -2, 5)): t.dot(x + i, y + j, s)
    return p


def stones(n):
    def p(t):
        patches(4, 3)(t)
        for _ in range(n):
            x, y, w = t.rng.randrange(T), t.rng.randrange(T), t.rng.randrange(1, 4)
            for i in range(w): t.dot(x + i, y, 5); t.dot(x + i, y + 1, 1)
    return p


def roof(t):
    for r in range(4):
        for c in range(4):
            s, x0 = t.rng.choice([2, 3, 3, 4]), c * 8 + (r % 2) * 4
            for x in range(8):
                for y in range(8): t.dot(x0 + x, r * 8 + y, 0 if y == 7 or (y == 6 and x in (0, 7)) else 1 if x == 7 else s + (y == 5) - (y == 0))


def grate(t):
    for x in range(T):
        for y in range(T):
            a, b = x % 8, y % 8
            t.dot(x, y, (5, 3, 1)[a] if a < 3 else (4, 2, 1)[b] if b < 3 else shade(t.of[0], 0.6))


def plate(t):
    for x0 in (0, 16):
        for y0 in (0, 16):
            t.block(x0, y0, 16, 16, t.rng.choice([2, 3, 3]))
            for x in (2, 12):
                for y in (2, 12): t.dot(x0 + x, y0 + y, 5); t.dot(x0 + x, y0 + y + 1, 1)


def rust(t):
    plate(t)
    for _ in range(6): t.blob(t.rng.randrange(T), t.rng.randrange(T), t.rng.randrange(2, 5), t.rng.randrange(1, 4), t.rng.choice([1, 2]))


def runes(glow):
    signs = ("x.x.xxx..x.", "xx..x.xx..x", ".x.xxx.x..x", "x.xx.x..xx.")
    def p(t):
        courses(16, [16, 16])(t)
        for i, sign in enumerate(signs):
            x0, y0 = (i % 2) * 16 + 6, (i // 2) * 16 + 3
            for y in range(9): t.dot(x0 + 1, y0 + y, glow)
            for y, on in enumerate(sign[:9]):
                if on == "x": t.dot(x0 + (2 if y % 2 else 0), y0 + y, glow); t.dot(x0 + (3 if y % 3 == 0 else 2), y0 + y, shade(glow, 0.7))
    return p


def strip(glow):
    def p(t):
        for x in range(T):
            for y, f in ((12, 0.35), (13, 0.55), (14, 1.0), (15, 1.35), (16, 1.35), (17, 1.0), (18, 0.55), (19, 0.35)): t.dot(x, y, shade(glow, f))
    return p


def weave(fold):
    def p(t):
        for x in range(T):
            for y in range(T): t.dot(x, y, (3, 3, 4, 3, 3, 2, 2, 3)[x // 2 % 8] - (y % 8 == 7 and x % 4 != 1) if fold else 2 if y % 8 == 7 or x % 8 == 7 else 4 if (x // 8 + y // 8) % 2 and y % 8 == 0 else 3)
    return p


def waves(n, light=5):
    def p(t):
        for _ in range(n):
            x, y, w, s = t.rng.randrange(T), t.rng.randrange(T), t.rng.randrange(5, 13), t.rng.choice([2, 4, light])
            for i in range(w): t.dot(x + i, y + (1 if i in (0, w - 1) else 0), s)
    return p


def coins(t):
    t.img.paste(t.of[1], (0, 0, T, T))
    for i in range(64):
        x, y, s = (i % 8) * 4 + t.rng.randrange(3), (i // 8) * 4 + t.rng.randrange(3), t.rng.choice([3, 3, 4])
        for a in range(4): t.dot(x + a, y, 5 if a in (1, 2) else s); t.dot(x + a, y + 1, s); t.dot(x + a, y + 2, 1)


def lava(t):
    hot = [(70, 30, 28), (94, 38, 30), (200, 72, 24), (240, 120, 34), (255, 178, 62), (255, 220, 120)]
    cells(9, 1.1, 3, (0, 0, 1))(Shifted(t, hot))


class Shifted:
    """The same drawing in another set of shades"""
    def __init__(self, t, of): self.t, self.of, self.rng = t, of, t.rng
    def dot(self, x, y, s): self.t.dot(x, y, s, self.of)


def marble(t):
    for _ in range(4):
        x, y = t.rng.randrange(T), t.rng.randrange(T)
        for i in range(t.rng.randrange(12, 26)):
            t.dot(x + i, y, 2); t.dot(x + i, y + 1, 4)
            if i % 3 == 2: y += t.rng.choice([0, 1, 1])


STONE = (112, 108, 101); DARK = (64, 65, 71); WOOD = (122, 87, 55)
TILES = [
    ("stone_block", STONE, courses(8, [10, 9, 13])),
    ("cracked_stone", (101, 97, 91), courses(8, [10, 9, 13], True)),
    ("cave_rock", (76, 75, 76), cells(11)),
    ("cobble_floor", (94, 91, 88), cells(26, 1.0, 0)),
    ("wood_planks", WOOD, boards(True)),
    ("wood_dark", (84, 59, 42), boards(False)),
    ("bark", (88, 66, 48), boards(False, 4, 2)),
    ("dirt", (99, 78, 58), stones(7)),
    ("moss_ground", (74, 98, 54), tufts(6)),
    ("grass", (92, 126, 58), tufts(9)),
    ("plaster", (181, 163, 134), trowel),
    ("roof_tile", (150, 84, 60), roof),
    ("brick", (142, 84, 67), courses(4, [8, 8, 8, 8])),
    ("metal_grate", (98, 105, 112), grate),
    ("rust_metal", (128, 84, 58), rust),
    ("iron_plate", (106, 112, 120), plate),
    ("gold", (202, 156, 54), coins),
    ("rune_stone", (74, 78, 84), runes((64, 230, 214))),
    ("emissive_cyan", (24, 44, 46), strip((64, 230, 214))),
    ("emissive_amber", (48, 36, 20), strip((255, 176, 64))),
    ("emissive_red", (48, 24, 22), strip((255, 72, 56))),
    ("cloth_red", (140, 46, 42), weave(True)),
    ("canvas", (170, 152, 118), weave(False)),
    ("sand", (196, 172, 124), waves(9, 4)),
    ("snow", (220, 226, 232), patches(4, 3)),
    ("water_teal", (36, 110, 112), waves(11)),
    ("lava", (120, 44, 20), lava),
    ("bone", (206, 195, 168), patches(5, 4, (2, 5))),
    ("leather", (110, 74, 50), patches(6, 4, (2, 6))),
    ("thatch", (162, 133, 76), boards(False, 4, 3)),
    ("stone_dark", DARK, courses(8, [10, 9, 13])),
    ("marble", (196, 196, 194), marble),
]
# 32 variants: tinted re-seeds of the first 32 so no atlas cell is empty.
for i in range(32):
    name, base, pat = TILES[i]
    TILES.append((name + "_v", shade(base, 0.88 if i % 2 else 1.1), pat))

atlas = Image.new("RGB", (512, 512))
for i, (name, base, pat) in enumerate(TILES):
    drawn = Tile(base, 1000 + i * 37)
    pat(drawn)
    t = drawn.img.resize((64, 64), Image.NEAREST)
    atlas.paste(t, ((i % 8) * 64, (i // 8) * 64))
    px = list(zip(*[iter(t.tobytes())] * 3))
    lum = sum(0.2126 * r + 0.7152 * g + 0.0722 * b for r, g, b in px) / len(px) / 255
    print(f"{i:2d} {name:16s} lum={lum:.3f}")
atlas.save("demo/textures/delta_atlas.png", optimize=True)
print("wrote demo/textures/delta_atlas.png")
