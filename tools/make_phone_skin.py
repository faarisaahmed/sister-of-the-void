#!/usr/bin/env python3
"""The skin at half size, for the iPhone build of the game.

That build ships its sprite atlases at half the PC resolution, so a PC-sized
replacement is twice the slot it is meant for and Stitchwork draws it twice as
large. This halves every sprite of the built pack (rounding up, which is how
the phone's own atlases were cut) and zips it, with the same pack id, so the
crest's skin.txt works with either.

    python3 tools/make_phone_skin.py      # -> dist/VoidSister-skin-<v>-iphone.zip
"""
import io, json, os, zipfile
import numpy as np
from PIL import Image

HERE = os.path.dirname(os.path.abspath(__file__))
ROOT = os.path.dirname(HERE)
PACK = os.path.join(ROOT, "skin", "VoidSister")
VERSION = json.load(open(os.path.join(ROOT, "skin", "manifest.json")))["version_number"]


def half(im):
    im = im.convert("RGBA")
    w, h = im.size
    size = ((w + 1) // 2, (h + 1) // 2)
    # Scale with the colour weighted by its alpha, or the black body picks
    # up the colour of the transparent pixels round it as a pale fringe.
    a = np.asarray(im, np.float32) / 255.0
    a[..., :3] *= a[..., 3:4]
    chans = [Image.fromarray(a[..., i], "F").resize(size, Image.BOX) for i in range(4)]
    o = np.stack([np.asarray(c) for c in chans], -1)
    alpha = o[..., 3:4]
    o[..., :3] = np.where(alpha > 1e-4, o[..., :3] / np.maximum(alpha, 1e-4), 0)
    return Image.fromarray((np.clip(o, 0, 1) * 255 + 0.5).astype(np.uint8), "RGBA")


def main():
    out = os.path.join(ROOT, "dist", f"VoidSister-skin-{VERSION}-iphone.zip")
    os.makedirs(os.path.dirname(out), exist_ok=True)
    n = 0
    with zipfile.ZipFile(out, "w", zipfile.ZIP_STORED) as z:
        for d, dirs, files in os.walk(PACK):
            dirs.sort()
            for f in sorted(files):
                if f == ".DS_Store":
                    continue
                p = os.path.join(d, f)
                arc = os.path.join("VoidSister", os.path.relpath(p, PACK))
                if not f.endswith(".png"):
                    z.write(p, arc); continue
                buf = io.BytesIO()
                half(Image.open(p)).save(buf, "PNG")
                z.writestr(arc, buf.getvalue()); n += 1
    print(out, n, "sprites")


if __name__ == "__main__":
    main()
