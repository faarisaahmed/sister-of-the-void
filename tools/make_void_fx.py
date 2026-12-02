#!/usr/bin/env python3
"""Build the crest's attack sprite sheet from Hollow Knight's own void art.

The swing is the Pure Vessel's: in its last phase it lashes out with void
tendrils, an eight-frame animation (`tendril0000`-`0007` in the `HK Prime Cln`
collection). Each frame is one thick whip of pure black, blunt at the root,
tapering to a motion-blurred tip. Nothing here is repainted - the frames are
lifted as Team Cherry drew them and only re-packed, so the mod can play them
from its own sheet.

Every frame is laid onto the same canvas, positioned by the world-space quad
its sprite definition carries, so the root stays put from frame to frame
exactly as it does in Hollow Knight. The pivot is that root.

    python3 tools/make_void_fx.py "<.../Hollow Knight_Data>"

Writes two sheets to assets/fx/, each with a .txt giving the layout the plugin
reads: tendril.png, the eight whip frames, and spine.png, the same ink unbent
into straight spines for the thrusts. Needs your own copy of Hollow Knight; the sheet is not redistributable.
"""
import os
import sys
import warnings

import numpy as np
from PIL import Image

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
import tk2d_raw  # noqa: E402

warnings.filterwarnings("ignore")
Image.MAX_IMAGE_PIXELS = None

HERE = os.path.dirname(os.path.abspath(__file__))
OUT = os.path.join(os.path.dirname(HERE), "assets", "fx")

DEFAULT_HK = os.path.expanduser(
    "~/Documents/Hollow Knight.app/Contents/SharedSupport/prefix/drive_c/"
    "GOG Games/Hollow Knight/Hollow Knight_Data")

ASSETS = "sharedassets447.assets"   # GG_Hollow_Knight: the Pure Vessel
COLLECTION = "HK Prime Cln"
FRAMES = ["tendril%04d" % i for i in range(8)]
PPU = 64.0                          # the collection's texel size is 1/64
COLS = 4
PAD = 4                             # clear pixels round each cell, so bilinear
                                    # sampling never drags in a neighbour


def load_collection(hk_data):
    import UnityPy
    env = UnityPy.load(os.path.join(hk_data, ASSETS))
    blob = atlas = None
    for o in env.objects:
        if o.type.name == "GameObject" and o.peek_name() == COLLECTION:
            for c in o.read().m_Component:
                c = getattr(c, "component", c)
                r = c.deref()
                if r.type.name == "MonoBehaviour":
                    blob = r.get_raw_data()
    if blob is None:
        sys.exit(f"'{COLLECTION}' not found in {ASSETS} - is this Hollow Knight 1.5?")
    for o in env.objects:
        if o.type.name == "Texture2D" and o.peek_name() == "atlas0":
            t = o.read()
            if t.m_Width >= 4096:
                atlas = t.image.convert("RGBA")
    if atlas is None:
        sys.exit("Pure Vessel atlas not found")
    return {d["name"]: d for d in tk2d_raw.parse(bytes(blob))}, atlas


def main(hk_data):
    defs, atlas = load_collection(hk_data)
    frames = [(tk2d_raw.extract(defs[n], atlas), tk2d_raw.world_rect(defs[n]))
              for n in FRAMES]

    x0 = min(r[0] for _, r in frames)
    y0 = min(r[1] for _, r in frames)
    x1 = max(r[2] for _, r in frames)
    y1 = max(r[3] for _, r in frames)
    cw = int(np.ceil((x1 - x0) * PPU)) + 2 * PAD
    ch = int(np.ceil((y1 - y0) * PPU)) + 2 * PAD

    cells, roots = [], []
    for im, r in frames:
        cell = Image.new("RGBA", (cw, ch), (0, 0, 0, 0))
        px = PAD + int(round((r[0] - x0) * PPU))
        py = PAD + int(round((y1 - r[3]) * PPU))
        cell.paste(im, (px, py))
        cells.append(cell)
        # the root: the solid ink in the leftmost stretch of the tendril
        a = np.asarray(cell)[..., 3]
        ys, xs = np.nonzero(a > 128)
        near = xs < xs.min() + 14
        roots.append((xs[near].mean(), ys[near].mean()))

    # The root barely moves once the tendril is out; frame 0 is still growing.
    rx = float(np.median([p[0] for p in roots[1:]]))
    ry = float(np.median([p[1] for p in roots[1:]]))
    reach = (max(np.nonzero(np.asarray(c)[..., 3] > 128)[1].max() for c in cells) - rx) / PPU

    write("tendril", cells, cw, ch, rx, ry, reach)

    # --- spines ---------------------------------------------------------
    # The whip frames are all curve. A thrust wants the same ink drawn
    # straight, so each frame is unbent: every column of the tendril is slid
    # until its centre sits on the root's row. A little of the bend is left
    # in (SPINE_BEND), and it differs frame to frame, so a spine still
    # shivers the way the whips writhe rather than sitting dead like a rod.
    spines = [straighten(cells[i], ry) for i in SPINE_FRAMES]
    sreach = (max(np.nonzero(np.asarray(c)[..., 3] > 128)[1].max() for c in spines) - rx) / PPU
    write("spine", spines, cw, ch, rx, ry, sreach)


SPINE_FRAMES = [1, 4, 5, 2]     # the frames whose curve is single-valued in x
SPINE_BEND = 0.16
TAPER_FROM = 0.62


def straighten(cell, row):
    a = np.asarray(cell).astype(np.float32)
    out = np.zeros_like(a)
    h, w = a.shape[:2]
    alpha = a[..., 3]
    ys = np.arange(h, dtype=np.float32)
    cols = np.nonzero(alpha.sum(axis=0) > 0)[0]
    centre = np.full(w, np.nan, np.float32)
    for x in cols:
        centre[x] = (alpha[:, x] * ys).sum() / alpha[:, x].sum()
    # smooth the centreline, so blur at the tip does not jitter the columns
    good = ~np.isnan(centre)
    idx = np.arange(w)
    line = np.interp(idx, idx[good], centre[good])
    k = np.ones(15, np.float32) / 15
    line = np.convolve(np.pad(line, 7, mode="edge"), k, mode="valid")
    # The whips end in a hook, which unbent is a blunt stump; a spine wants
    # a point. Past TAPER_FROM of its length each column is squeezed towards
    # the centreline, down to nothing at the tip.
    x_lo, x_hi = cols.min(), cols.max()
    for x in cols:
        t = (x - x_lo) / max(1, x_hi - x_lo)
        squeeze = 1.0 if t < TAPER_FROM else max(0.04, 1.0 - ((t - TAPER_FROM) / (1 - TAPER_FROM)) ** 1.5)
        # each output row samples the source about its own centreline,
        # less the share of the bend that is being kept
        src_y = line[x] + (ys - row) / squeeze - (line[x] - row) * SPINE_BEND
        for c in range(4):
            out[:, x, c] = np.interp(src_y, ys, a[:, x, c], left=0, right=0)
    return Image.fromarray(out.astype(np.uint8), "RGBA")


def write(name, cells, cw, ch, rx, ry, reach):
    rows = (len(cells) + COLS - 1) // COLS
    sheet = Image.new("RGBA", (cw * COLS, ch * rows), (0, 0, 0, 0))
    for i, c in enumerate(cells):
        sheet.paste(c, ((i % COLS) * cw, (i // COLS) * ch))

    os.makedirs(OUT, exist_ok=True)
    sheet.save(os.path.join(OUT, name + ".png"))
    with open(os.path.join(OUT, name + ".txt"), "w") as f:
        f.write(f"frames={len(cells)}\ncols={COLS}\ncellW={cw}\ncellH={ch}\n"
                f"pivotX={rx:.2f}\npivotY={ch - ry:.2f}\nppu={PPU:g}\nreach={reach:.3f}\n")
    print(f"{name}.png {sheet.size}, {len(cells)} frames, cell {cw}x{ch}, "
          f"root at ({rx:.1f}, {ry:.1f}) from top-left, reach {reach:.2f} units")


if __name__ == "__main__":
    main(sys.argv[1] if len(sys.argv) > 1 else DEFAULT_HK)
