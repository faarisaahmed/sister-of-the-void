#!/usr/bin/env python3
"""The skin package's icon (256x256, as Thunderstore wants): Hornet's idle
frame out of the built pack, on a pale wash so the black reads.

    python3 tools/make_skin_icon.py
"""
import glob, os
import numpy as np
from PIL import Image, ImageFilter

HERE = os.path.dirname(os.path.abspath(__file__))
SKIN = os.path.join(HERE, "..", "skin")
src = sorted(glob.glob(os.path.join(SKIN, "VoidSister/Stitchwork/Sprites/Knight/atlas*/idle0000.png")))[0]
im = Image.open(src).convert("RGBA")
im = im.crop(im.getbbox())

S = 256
yy, xx = np.mgrid[0:S, 0:S].astype(np.float32)
d = np.hypot(xx - S / 2, yy - S * 0.46) / (S * 0.72)
v = np.clip(1 - d, 0, 1) ** 1.6
bg = np.zeros((S, S, 4), np.uint8)
bg[..., 0] = 26 + v * 150
bg[..., 1] = 28 + v * 154
bg[..., 2] = 38 + v * 160
bg[..., 3] = 255
out = Image.fromarray(bg, "RGBA")

k = (S * 0.80) / max(im.size)
im = im.resize((round(im.width * k), round(im.height * k)), Image.LANCZOS)
pos = ((S - im.width) // 2, (S - im.height) // 2 + 6)
# a soft void pooling under her, the way the fed masks have it
shadow = Image.new("RGBA", (S, S), (0, 0, 0, 0))
shadow.paste((0, 0, 0, 150), pos, im.split()[3])
out.alpha_composite(shadow.filter(ImageFilter.GaussianBlur(7)))
out.alpha_composite(im, pos)
out.save(os.path.join(SKIN, "icon.png"), optimize=True)
print("icon from", os.path.basename(src))
