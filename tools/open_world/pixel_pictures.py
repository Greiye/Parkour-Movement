#!/usr/bin/env python3
"""The open world's planks, dirt and rock, drawn in pixels: tools/open_world/pixel_pictures.py, then sheets.py. Needs Pillow and numpy.
Planks and dirt are 64 pixels for 2.4 and 3 m, rock 128 for 9 m. Shade is cool and light is warm."""
import random
from pathlib import Path
import numpy as np
from PIL import Image

OUT = Path(__file__).resolve().parents[2] / "demo/open_world/textures"
def rgb(h): return tuple(bytes.fromhex(h))

WOOD = [rgb(h) for h in ("3a2620", "553824", "6b4a2e", "7c5735", "8d6640")]
random.seed(2)
planks = Image.new("RGB", (64, 64))
def dot(x, y, shade): planks.putpixel((x % 64, y % 64), WOOD[max(0, min(4, shade))])
for board, wood in enumerate((2, 1, 3, 3, 2, 3, 2, 3)):
    joint = random.randrange(64)
    for y in range(64):
        for x in range(8): dot(board * 8 + x, y, 0 if x == 7 or y == joint else wood + (x == 0) - (x == 6) + (y == (joint + 1) % 64))
    for _ in range(7):
        x, y, much = random.randrange(1, 6), random.randrange(64), random.choice([-1, -1, 1])
        for i in range(random.randrange(3, 10)): dot(board * 8 + x, y + i, wood + much)
planks.save(OUT / "planks.png")

rng = np.random.default_rng(5)
def waves(side, low, high):
    k = np.hypot(*np.meshgrid(np.fft.fftfreq(side) * side, np.fft.fftfreq(side) * side))
    a = np.fft.ifft2(np.fft.fft2(rng.normal(size=(side, side))) * (np.exp(-(k / high) ** 2) - np.exp(-(k / low) ** 2))).real
    return a / a.std()
def steps(field, palette, at):
    return np.array([rgb(h) for h in palette], "u1")[np.digitize(field, at)]

Image.fromarray(steps(waves(64, 2, 14), ("785c47", "836750", "8c7057", "977c60"), (-1.5, -0.45, 0.9))).save(OUT / "dirt.png")

# Rock: broken faces, each of one shade, light along the top of it and a crack below
side, points = 128, 46
at = rng.uniform(0, 128, (points, 2)); tone = rng.integers(1, 4, points)
y, x = np.mgrid[0:side, 0:side]
bent = np.stack([x + waves(side, 1, 9) * 1.6, y + waves(side, 1, 9) * 1.6], -1)
away = np.abs(bent[:, :, None] - at[None, None]); away = np.minimum(away, side - away)
which = np.hypot(away[..., 0], away[..., 1] * 1.7).argmin(-1)
shade = tone[which]
shade = np.where(which != np.roll(which, 1, 0), shade + 1, shade)
shade = np.where(which != np.roll(which, -1, 0), 0, np.where(which != np.roll(which, -1, 1), np.maximum(shade - 1, 0), shade))
Image.fromarray(np.array([rgb(h) for h in ("55545a", "6c6a6b", "7b7975", "8b8880", "9c988c")], "u1")[shade]).save(OUT / "rock.png")
