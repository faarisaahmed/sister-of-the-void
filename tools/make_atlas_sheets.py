#!/usr/bin/env python3
"""Lay the skin and the crest out as sprite sheets, the way the game packs them.

Two things are written to atlases/:

  skin/<Collection> atlasN.png
      The game's own atlas with every frame the VoidSister pack replaces put
      back in its place - same size, same layout, so it lines up with the
      vanilla atlas pixel for pixel. Frames the pack leaves alone (silk,
      glows, slash trails) stay as Team Cherry drew them.

  Sister of the Void - crest sheet.png
      One packed sheet of what the crest itself puts on screen: Hornet's
      attack poses in the skin, the tendril and spine frames that replace the
      needle's slash, the black bind silk, and the crest emblem.

    python3 tools/make_atlas_sheets.py            # everything
    python3 tools/make_atlas_sheets.py --only Knight

Built from the game's art (and Hollow Knight's, for the tendrils), so the
sheets are not redistributable.
"""
import argparse, os, re, sys, warnings
import numpy as np
from PIL import Image

warnings.filterwarnings("ignore")
Image.MAX_IMAGE_PIXELS = None
HERE = os.path.dirname(os.path.abspath(__file__))
ROOT = os.path.dirname(HERE)
sys.path.insert(0, HERE)
import make_sister_skin as m      # noqa: E402

ex, vb = m.ex, m.vb
PACK = os.path.join(m.OUT, "Sprites")
OUT = os.path.join(ROOT, "atlases")
GREY = (128, 128, 128)
VOID_SILK = np.array([0.04, 0.04, 0.07])      # VoidState.VoidSilk


def collection(folder):
    key = vb.resolve(folder)
    if key is None:
        return None
    cname = key.rsplit("/", 1)[-1]
    data = ex.load_collections(os.path.join(m.BUNDLES, vb.INDEX[key][0])).get(cname)
    if data is None:
        _, alt = vb.find_in_siblings(cname, set(vb.INDEX[key]))
        data = alt[cname] if alt else None
    return data


def skinned(folder, sd, data):
    """The frame as it shows in game with the pack on: the pack's if it has one."""
    p = os.path.join(PACK, folder, f"atlas{ex.atlas_index(sd, data)}", sd["name"] + ".png")
    if os.path.exists(p):
        return Image.open(p).convert("RGBA")
    try:
        return ex.extract_sprite(sd, data)
    except Exception:
        return None


def skin_atlases(folders):
    out = os.path.join(OUT, "skin")
    os.makedirs(out, exist_ok=True)
    for folder in folders:
        data = collection(folder)
        if data is None:
            print("no sprite data:", folder); continue
        sheets = [a.copy() if a is not None else None for a in data["atlases"]]
        put = 0
        for sd in data["defs"]:
            i = ex.atlas_index(sd, data)
            p = os.path.join(PACK, folder, f"atlas{i}", sd["name"] + ".png")
            if not os.path.exists(p) or i >= len(sheets) or sheets[i] is None:
                continue
            im = Image.open(p).convert("RGBA")
            if sd.get("flipped"):
                im = im.transpose(Image.ROTATE_270)       # undo extract_sprite
            x0, y0, x1, y1 = ex.sprite_rect(sd, sheets[i].width, sheets[i].height)
            if im.size != (x1 - x0, y1 - y0):
                continue
            sheets[i].paste(im, (x0, y0))                 # replace, alpha and all
            put += 1
        for i, sh in enumerate(sheets):
            if sh is None or not os.path.isdir(os.path.join(PACK, folder, f"atlas{i}")):
                continue
            sh.save(os.path.join(out, f"{folder} atlas{i}.png"))
        print(f"{folder}: {put} frames back in place", flush=True)


# --- the crest sheet --------------------------------------------------------

CREST_FRAMES = [    # (collection, name pattern) - Hornet's poses for the crest's moves
    ("Knight", r"Hornet_slashes\d+"),
    ("Knight", r"Hornet_slash_up\d+"),
    ("Hornet CrestWeapon Dagger Cln", r"hornet_dagger_down_thrust\d+"),   # the pogo's pose
    ("Knight", r"attack_charge_slash\d+"),
    ("Knight", r"Hornet_wall_slash\d+"),
    ("Knight", r"Hornet_Kneel_bind\d+"),
]
SILK_FRAMES = [("Knight", r"Binding_Silk\d+"), ("Knight", r"binding_silk_extra\d+")]


def trim(im):
    box = im.getchannel("A").point(lambda v: 255 if v > 8 else 0).getbbox()
    return im.crop(box) if box else None


def cells(path):
    meta = dict(l.split("=") for l in open(path[:-4] + ".txt").read().split())
    sheet = Image.open(path).convert("RGBA")
    cw, ch, cols = int(meta["cellW"]), int(meta["cellH"]), int(meta["cols"])
    for i in range(int(meta["frames"])):
        yield sheet.crop(((i % cols) * cw, (i // cols) * ch, (i % cols + 1) * cw, (i // cols + 1) * ch))


def pack(images, width, gap=6):
    """Shelf packing, tallest first - the loose rows a tk2d atlas has."""
    images = sorted(images, key=lambda im: -im.height)
    x = y = gap; row = 0; spots = []
    for im in images:
        if x + im.width + gap > width:
            x, y, row = gap, y + row + gap, 0
        spots.append((im, x, y)); x += im.width + gap; row = max(row, im.height)
    sheet = Image.new("RGBA", (width, y + row + gap), (0, 0, 0, 0))
    for im, px, py in spots:
        sheet.paste(im, (px, py), im)
    return sheet


def crest_sheet():
    got, cache = [], {}
    def frames(spec):
        for folder, pat in spec:
            data = cache.get(folder) or cache.setdefault(folder, collection(folder))
            rx = re.compile(pat)
            for sd in sorted(data["defs"], key=lambda s: s["name"]):
                if rx.fullmatch(sd["name"]):
                    im = skinned(folder, sd, data)
                    if im is not None:
                        yield im.convert("RGBA")
    for im in frames(CREST_FRAMES):
        got.append(im)
    for im in frames(SILK_FRAMES):               # tinted as the plugin tints it
        a = np.asarray(im).astype(np.float32)
        a[..., :3] *= VOID_SILK
        got.append(Image.fromarray(a.astype(np.uint8), "RGBA"))
    fx = os.path.join(ROOT, "assets", "fx")
    for name in ("tendril.png", "spine.png"):
        got.extend(cells(os.path.join(fx, name)))
    crest = Image.open(os.path.join(ROOT, "assets", "crest_sprite.png")).convert("RGBA")
    got.append(crest)
    got = [t for t in (trim(g) for g in got) if t is not None]
    sheet = pack(got, 2048)
    os.makedirs(OUT, exist_ok=True)
    sheet.save(os.path.join(OUT, "Sister of the Void - crest sheet.png"))
    flat = Image.new("RGB", sheet.size, GREY); flat.paste(sheet, (0, 0), sheet)
    flat.save(os.path.join(OUT, "Sister of the Void - crest sheet (grey).png"))
    print(f"crest sheet: {len(got)} sprites, {sheet.size}")


if __name__ == "__main__":
    ap = argparse.ArgumentParser()
    ap.add_argument("--only", nargs="*")
    ap.add_argument("--no-crest", action="store_true")
    args = ap.parse_args()
    folders = args.only or sorted(d for d in os.listdir(PACK)
                                  if d != "T2D" and os.path.isdir(os.path.join(PACK, d)))
    skin_atlases(folders)
    if not args.no_crest:
        crest_sheet()
