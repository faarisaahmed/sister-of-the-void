#!/usr/bin/env python3
"""Build the charged attack's sheet from Lost Lace's own tendril whip.

Her ground tendril attack (`LL_attack_tendrils_ground` in the `Lost Lace Cln`
collection) throws long thorned whips out of her head that loop forward and
curl at the tip. Those frames are her whole body, so each is cut down to the
tendrils alone: the body is the one thick blob in the frame, found by
eroding everything thin away, and whatever lies in front of it is kept.
Nothing is repainted.

Every frame is laid on one canvas by the world-space quad its sprite
definition carries, shifted so the edge the tendrils leave her from is the
same column in each, and mirrored to run left-to-right like the other sheets.
The pivot is that edge, at the height the tendrils cross it.

    python3 tools/make_void_reach.py ["<.../Hollow Knight Silksong_Data>"]

Writes assets/fx/reach.png and reach.txt. Needs your own copy of Silksong.
"""
import os
import sys
import warnings

import numpy as np
from PIL import Image, ImageFilter

warnings.filterwarnings("ignore")

HERE = os.path.dirname(os.path.abspath(__file__))
OUT = os.path.join(os.path.dirname(HERE), "assets", "fx")
DEFAULT_DATA = os.path.expanduser(
    "~/Documents/Silksong.app/Contents/SharedSupport/prefix/drive_c/"
    "GOG Games/Hollow Knight Silksong/Hollow Knight Silksong_Data")

BUNDLE = "StreamingAssets/aa/StandaloneWindows64/tk2dcollections_assets_laceboss.bundle"
COLLECTION = "Lost Lace Cln"
# the lash out, the thorned loops, the curl back in
FRAMES = ["LL_attack_tendrils_ground%04d" % i for i in (2, 4, 5, 6, 7, 8, 9, 10)]
PPU = 64.0
COLS = 4
PAD = 4
BODY = 15          # px: anything thicker than twice this is her body
FEATHER = 10       # px: the cut is faded over this, and sits behind Hornet


def load(data_dir):
    import UnityPy
    UnityPy.config.FALLBACK_UNITY_VERSION = "6000.0.50f1"
    env = UnityPy.load(os.path.join(data_dir, BUNDLE))
    defs = atlases = None
    for path, obj in env.container.items():
        if obj.type.name == "GameObject" and path.endswith(f"/{COLLECTION}.prefab"):
            for c in obj.read().m_Component:
                c = getattr(c, "component", c)
                r = c.deref()
                if r.type.name == "MonoBehaviour":
                    tree = r.read_typetree()
                    if "spriteDefinitions" in tree:
                        defs = tree
    if defs is None:
        sys.exit(f"'{COLLECTION}' not found - is this Silksong?")
    atlases = {}
    for path, obj in env.container.items():
        if obj.type.name == "Texture2D" and f"/{COLLECTION} Data/atlas" in path:
            atlases[int(path.rsplit("atlas", 1)[1].split(".")[0])] = obj.read().image.convert("RGBA")
    # each sprite names a material; the materials are listed in atlas order
    mats = [m["m_PathID"] for m in defs["materials"]]
    out = {}
    for d in defs["spriteDefinitions"]:
        if d["name"] in FRAMES:
            idx = mats.index(d["material"]["m_PathID"]) if d["material"]["m_PathID"] in mats else 0
            out[d["name"]] = (d, atlases[min(idx, max(atlases))])
    return out


def cut(d, atlas):
    """-> (image, (x0, y0, x1, y1) world rect)"""
    us = [p["x"] for p in d["uvs"]]
    vs = [p["y"] for p in d["uvs"]]
    w, h = atlas.size
    box = (int(round(min(us) * w)), int(round((1 - max(vs)) * h)),
           int(round(max(us) * w)), int(round((1 - min(vs)) * h)))
    im = atlas.crop(box)
    if d.get("flipped"):
        im = im.transpose(Image.ROTATE_90)
    xs = [p["x"] for p in d["positions"]]
    ys = [p["y"] for p in d["positions"]]
    return im, (min(xs), min(ys), max(xs), max(ys))


def tendrils_only(im):
    """Her body out, the cut feathered. -> (image, column of the cut)"""
    a = np.asarray(im).astype(np.float32)
    alpha = Image.fromarray((a[..., 3] > 110).astype(np.uint8) * 255)
    body = alpha.filter(ImageFilter.MinFilter(2 * BODY + 1)).filter(ImageFilter.MaxFilter(2 * BODY + 1))
    b = np.asarray(body) > 0
    if not b.any():
        return im, im.size[0]
    # her head is the body's upper blob; the tendrils leave from its front
    # (left) edge, so that edge, measured over the head's rows, is the cut
    rows = np.nonzero(b.any(axis=1))[0]
    head = rows[: max(1, int(len(rows) * 0.55))]
    edge = int(np.median([np.nonzero(b[r])[0].min() for r in head if b[r].any()]))
    edge += 6                               # a little inside her, behind Hornet
    ramp = np.clip((edge - np.arange(a.shape[1])) / FEATHER, 0, 1)
    grown = np.asarray(body.filter(ImageFilter.MaxFilter(5))) > 0
    keep = ramp[None, :] * np.where(grown & (np.arange(a.shape[1])[None, :] > edge - FEATHER * 3), 0.0, 1.0)
    a[..., 3] *= keep
    return Image.fromarray(a.astype(np.uint8), "RGBA"), edge


def main(data_dir):
    found = load(data_dir)
    parts = []
    for name in FRAMES:
        im, rect = cut(*found[name])
        im, edge = tendrils_only(im)
        # world x of the cut; everything is then measured forward from it
        ex = rect[0] + edge / PPU
        parts.append((im, rect, ex))

    reach = max(ex - r[0] for _, r, ex in parts)
    y0 = min(r[1] for _, r, _ in parts)
    y1 = max(r[3] for _, r, _ in parts)
    cw = int(np.ceil(reach * PPU)) + 2 * PAD
    ch = int(np.ceil((y1 - y0) * PPU)) + 2 * PAD

    cells, crossings = [], []
    for im, r, ex in parts:
        cell = Image.new("RGBA", (cw, ch), (0, 0, 0, 0))
        # mirrored: the cut goes to the left edge, the tips to the right
        im = im.transpose(Image.FLIP_LEFT_RIGHT)
        px = PAD - int(round((r[2] - ex) * PPU))
        py = PAD + int(round((y1 - r[3]) * PPU))
        cell.paste(im, (px, py))
        # nothing behind the cut survives the mirror
        arr = np.asarray(cell).copy()
        arr[:, :PAD, 3] = 0
        cell = Image.fromarray(arr, "RGBA")
        cells.append(cell)
        band = arr[:, PAD + FEATHER:PAD + FEATHER + 10, 3].astype(np.float32).sum(axis=1)
        if band.sum() > 0:
            crossings.append((band * np.arange(ch)).sum() / band.sum())
    ry = float(np.median(crossings))
    rx = float(PAD)

    rows = (len(cells) + COLS - 1) // COLS
    sheet = Image.new("RGBA", (cw * COLS, ch * rows), (0, 0, 0, 0))
    for i, c in enumerate(cells):
        sheet.paste(c, ((i % COLS) * cw, (i // COLS) * ch))
    os.makedirs(OUT, exist_ok=True)
    sheet.save(os.path.join(OUT, "reach.png"))
    tip = max(np.nonzero(np.asarray(c)[..., 3] > 128)[1].max() for c in cells)
    with open(os.path.join(OUT, "reach.txt"), "w") as f:
        f.write(f"frames={len(cells)}\ncols={COLS}\ncellW={cw}\ncellH={ch}\n"
                f"pivotX={rx:.2f}\npivotY={ch - ry:.2f}\nppu={PPU:g}\nreach={(tip - rx) / PPU:.3f}\n")
    print(f"reach.png {sheet.size}, {len(cells)} frames, cell {cw}x{ch}, "
          f"root at ({rx:.1f}, {ry:.1f}) from top-left, reach {(tip - rx) / PPU:.2f} units")


if __name__ == "__main__":
    main(sys.argv[1] if len(sys.argv) > 1 else DEFAULT_DATA)
