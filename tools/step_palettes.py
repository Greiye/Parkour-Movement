#!/usr/bin/env python3
"""The prop kits' colour ramps as steps of plain colour: tools/step_palettes.py, needs Pillow. Each kit's picture (1024 px of smooth ramps)
becomes 64 px with five shades a ramp, and its models read it without smoothing. Can be run again after new models come in."""
import json
import struct
from pathlib import Path
from PIL import Image

ROOT = Path(__file__).resolve().parents[1]
RAMP, STEPS = 16, 5                                                          # a ramp's height in the small picture, and its shades
for folder, name in (("addons/building_module/props", "kaykit-dungeon.png"), ("addons/parkour_classes/props/models", "furniturebits_texture.png"),
                     ("addons/parkour_classes/props/models", "prototypebits_texture.png")):
    path = ROOT / folder / name
    big = Image.open(path).convert("RGBA")
    if big.width <= 64: continue
    step, small = big.width // 64, Image.new("RGBA", (64, 64))
    for x in range(64):
        for y in range(64):
            shade = (y % RAMP) * STEPS // RAMP
            small.putpixel((x, y), big.getpixel((x * step + step // 2, int((y // RAMP + (shade + 0.5) / STEPS) * RAMP * step))))
    small.save(path)

SHARP = {"magFilter": 9728, "minFilter": 9984}                              # nearest, with mipmaps
def sharpen(model):
    model["samplers"] = [SHARP]
    for texture in model["textures"]: texture["sampler"] = 0

for path in (ROOT / "addons/building_module/props").rglob("*.glb"):
    data = path.read_bytes()
    size = struct.unpack("<I", data[12:16])[0]
    model = json.loads(data[20:20 + size])
    if not model.get("images") or model.get("samplers") == [SHARP]: continue
    sharpen(model)
    text = json.dumps(model, separators=(",", ":")).encode()
    text += b" " * (-len(text) % 4)
    body = struct.pack("<I4s", len(text), b"JSON") + text + data[20 + size:]
    path.write_bytes(struct.pack("<4sII", b"glTF", 2, 12 + len(body)) + body)
for path in (ROOT / "addons/parkour_classes/props/models").glob("*.gltf"):
    model = json.loads(path.read_text())
    if not model.get("images") or model.get("samplers") == [SHARP]: continue
    sharpen(model)
    path.write_text(json.dumps(model, indent=1) + "\n")
