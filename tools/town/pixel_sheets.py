#!/usr/bin/env python3
"""The town's surfaces drawn in pixels, in the order of SHEETS in kit.gd and laid out as the pictures of the kit, which the UVs are made for.

  python3 tools/town/pixel_sheets.py      writes demo/town/sheets.png: squares of 64 under one another

A square is about 2 m of wall, so a pixel is 3 cm. Light from above is painted in: each piece has a light top edge and a dark bottom one. Shade is cool and light is
warm. What takes a colour from the corners (roof tiles, painted wood) is grey."""
import random
from pathlib import Path
from PIL import Image

OUT, SIDE = Path(__file__).resolve().parents[2] / "demo/town/sheets.png", 64
PLASTER = ["a8906c", "bfa67b", "ccb387", "d6bf94"]
FIELD = ["5f4f45", "7c6550", "927b60", "a88f70", "bda582", "d3bd97"]     # stones from the fields, and bricks
SLAB = ["4f4d52", "68666a", "7a7877", "8b8984", "9d9b93"]
WOOD = ["33211f", "4b2f25", "643e29", "7a4c2f", "93603a", "ab7547"]
GREY = ["6e6e74", "96969a", "b4b4b4", "cacaca", "dedede", "f2f2f2"]
IRON = ["5c606c", "747987", "8b909c", "a4a8b1"]


def rgb(h): return tuple(bytes.fromhex(h))


class Sheet:
    def __init__(self, palette, shade, seed):
        self.picture, self.palette = Image.new("RGB", (SIDE, SIDE), rgb(palette[shade])), palette
        random.seed(seed)

    def dot(self, x, y, shade, palette=None):
        palette = palette or self.palette
        self.picture.putpixel((x % SIDE, y % SIDE), rgb(palette[max(0, min(len(palette) - 1, shade))]))

    def stone(self, x, y, wide, high, shade, palette=None, round_=True):
        """One stone or brick, its joint left open to the right and below"""
        for i in range(wide - 1):
            for j in range(high - 1):
                if round_ and i in (0, wide - 2) and j in (0, high - 2): continue
                self.dot(x + i, y + j, shade + (j == 0) - (j == high - 2), palette)
        if wide > 7 and random.random() < 0.4:
            at, down = x + random.randrange(2, wide - 4), y + random.randrange(2, max(3, high - 2))
            for i in range(3): self.dot(at + i, down, shade - 1, palette)

    def course(self, y, high, widths, shades, palette=None):
        x, end = random.randrange(SIDE), 0
        while end < SIDE:
            wide = random.choice(widths)
            if SIDE - end - wide < min(widths): wide = SIDE - end
            self.stone(x + end, y, wide, high, random.choice(shades), palette)
            end += wide

    def grain(self, y, high, shade, marks, palette=None):
        """A board along x"""
        for j in range(high):
            for x in range(SIDE): self.dot(x, y + j, shade + (j == 0) - (j == high - 1), palette)
        for _ in range(marks):
            x, j, much = random.randrange(SIDE), random.randrange(1, max(2, high - 1)), random.choice([-1, -1, 1])
            for i in range(random.randrange(4, 14)): self.dot(x + i, y + j, shade + much, palette)


def white():
    return Sheet(["ffffff"], 0, 0)


def plaster():
    """Calm: three patches where a coat shows through, and two cracks"""
    s = Sheet(PLASTER, 2, 3)
    for shade, count in ((3, 5), (1, 3)):
        for _ in range(count):
            x, y, wide = random.randrange(SIDE), random.randrange(SIDE), random.randrange(7, 15)
            for j in range(random.randrange(3, 7)):
                left, right = random.randrange(3), random.randrange(3)
                for i in range(left, wide - right): s.dot(x + i, y + j, shade)
    for _ in range(2):
        x, y = random.randrange(SIDE), random.randrange(SIDE)
        for _ in range(random.randrange(5, 9)):
            s.dot(x, y, 0); y += 1; x += random.choice([-1, 0, 0, 1])
    return s


def field():
    s = Sheet(FIELD, 1, 5)
    y = 0
    for high in (9, 7, 10, 8, 7, 9, 6, 8):
        s.course(y, high, [7, 9, 10, 12, 14], [3, 3, 4, 4, 2])
        y += high
    return s


def brick():
    s = Sheet(FIELD, 1, 6)
    for row in range(8): s.course(row * 8, 8, [13, 15, 16], [3, 3, 3, 4, 2])
    return s


def tiles():
    """Six round tiles across and four rows, as the roof's mesh has them"""
    s = Sheet(GREY, 2, 7)
    for row in range(4):
        for column in range(6):
            left, right = round(column * SIDE / 6), round((column + 1) * SIDE / 6)
            shade = random.choice([2, 3, 3, 3, 4])
            for x in range(left, right):
                side = x - left, right - 1 - x
                for j in range(16):
                    dark = -2 if side[1] == 0 else 1 if side[0] in (1, 2) and j < 13 else 0
                    if j == 15 or (j == 14 and 0 in side): dark = -3          # the round lip, and its shadow on the next row
                    elif j == 14 or (j == 13 and 0 in side): dark = 1
                    elif j == 0: dark -= 1
                    s.dot(x, row * 16 + j - 6, shade + dark)
            if random.random() < 0.3: s.dot(left + 4, row * 16 + random.randrange(0, 4), shade - 1)
    return s


def trim(wood, blocks, metal):
    """Light beam, dark beam, ends of beams, iron, plain: bands along x at the heights the kit has them"""
    s = Sheet(wood, 3, 8)
    for y in (0, 10): s.grain(y, 10, 4 if wood is WOOD else 3, 9, wood)
    for y in (20, 30): s.grain(y, 10, 2, 7, wood)
    x = 0
    for y in range(40, 51):
        for i in range(SIDE): s.dot(i, y, 1, wood)
    for wide in (4, 5, 11, 12, 4, 5, 11, 12):
        s.stone(x, 40, wide, 11, blocks, wood, False); x += wide
    for y in range(51, 61):
        for i in range(SIDE): s.dot(i, y, 3 if y == 51 else 0 if y == 60 else 2 if y < 55 else 1, metal)
    for _ in range(6):
        i, y = random.randrange(SIDE), random.randrange(53, 59)
        for k in range(4): s.dot(i + k, y, 2, metal)
    for y in range(61, 64):
        for i in range(SIDE): s.dot(i, y, 3, metal)
    return s


def dressed():
    """Edge stones, a slab, bricks"""
    s = Sheet(FIELD, 1, 9)
    for y in (0, 10): s.course(y, 10 if y == 0 else 11, [6, 8, 9], [4, 4, 5, 3])
    for x in (0, 32): 
        for i in range(32):
            for y in range(21, 37): s.dot(x + i, y, 1 if i == 31 else 4 if y == 21 else 0 if y == 36 else 1 if y == 35 else 2, SLAB)
    for row, y in enumerate((37, 44, 51, 58)): s.course(y, 7, [13, 15, 16], [3, 3, 4, 2])
    return s


def floor(palette, shades):
    s = Sheet(palette, 2, 10)
    for board, shade in enumerate(shades):
        s.grain(board * 16, 16, shade, 9)
        joint = random.randrange(SIDE)
        for y in range(16): s.dot(joint, board * 16 + y, 0)
        for x in range(SIDE): s.dot(x, board * 16 + 15, 0)
        for x in (joint - 2, joint + 2): s.dot(x, board * 16 + 3, 1); s.dot(x, board * 16 + 11, 1)     # nails
    return s


sheets = [white(), plaster(), field(), tiles(), trim(WOOD, 4, IRON), trim(GREY, 4, GREY[2:]), dressed(), brick(), floor(WOOD, (2, 2, 3, 2)), floor(GREY, (3, 2, 4, 3))]
out = Image.new("RGB", (SIDE, SIDE * len(sheets)))
for i, s in enumerate(sheets): out.paste(s.picture, (0, SIDE * i))
if __name__ == "__main__": out.save(OUT)
