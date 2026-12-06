#!/usr/bin/env python3
"""Build the crest's own Hornet skin: a Stitchwork pack, "VoidSister".

A separate pack from Void Hornet, which is left exactly as it is. This one
is painted after Lost Lace, the one character in Silksong the void has
already taken, as Team Cherry drew her:

  * the body is flat, pure black - no shading, no outline;
  * the eyes are plain white;
  * her pin is NOT taken: it keeps its own colours, and is the one thing
    on her that still reads as an object;
  * the head is not hard-edged like the body. Its rim is smoky, with a
    faint pale bloom where it meets the air.

So here: everything of Hornet goes black, her eyes stay white, the needle
keeps its vanilla steel, and the edges of her that face the light carry
Lace's thin pale rim (drawn just inside the silhouette, since a sprite
cannot grow).

Reuses the Void Hornet generator's scope list and atlas reader
(../void-skin/tools); every pixel is derived from the vanilla atlases.

    python3 tools/make_sister_skin.py [--only "Knight" ...] [--preview DIR]
"""
import argparse, json, os, sys
import numpy as np
from PIL import Image
from scipy import ndimage

HERE = os.path.dirname(os.path.abspath(__file__))
VS = os.path.join(os.path.dirname(os.path.dirname(HERE)), "void-skin", "tools")
sys.path.insert(0, VS)
GAME = os.path.expanduser("~/Documents/Silksong.app/Contents/SharedSupport/prefix/"
                          "drive_c/GOG Games/Hollow Knight Silksong")
BUNDLES = f"{GAME}/Hollow Knight Silksong_Data/StreamingAssets/aa/StandaloneWindows64"
import extract as ex                                     # noqa: E402
ex.BUNDLES = BUNDLES


class vb:
    """What this needs of the Void Hornet generator, without importing it
    (its module reads files from a path that has since moved)."""
    INK_MIN, HARD_MIN = 12, 0.45
    INDEX = json.load(open(os.path.join(VS, "bundle_index.json")))

    @staticmethod
    def load_scope():
        return {k: set(v) for k, v in json.load(open(os.path.join(VS, "scope.json"))).items()}

    @staticmethod
    def resolve(folder):
        if folder in vb.INDEX:
            return folder
        for k in vb.INDEX:
            if k.rsplit("/", 1)[-1] == folder:
                return k
        return None

    @staticmethod
    def find_in_siblings(cname, bundles):
        areas = {b.split("_assets_")[-1] for b in bundles if "_assets_" in b}
        for cand in sorted(os.listdir(BUNDLES)):
            if not cand.endswith(".bundle") or cand in bundles:
                continue
            if not any(cand.endswith("_assets_" + a) for a in areas):
                continue
            try:
                cols = ex.load_collections(os.path.join(BUNDLES, cand))
            except Exception:
                continue
            if cname in cols:
                return cand, cols
        return None, None


from voidify import find_eyes, ALPHA_T, LIGHT_V, LIGHT_S  # noqa: E402

OUT = f"{GAME}/Packs/VoidSister/Stitchwork"

# Lace's rim: a thin, cold, lighter line that runs round part of her - the
# edges that face the light - and nowhere else. It is what separates her
# from every other black thing in the Abyss.
RIM = np.array([168, 174, 192], np.float32)
RIM_CORE = 1.8                  # px in from the edge at full strength
RIM_FADE = 1.2                  # px over which it then dies away
LIGHT = np.array([-0.42, -0.91])   # from above and a little behind, image coords (y down)
STEEL_MIN = 8                   # px: smaller flecks are not a needle
NEEDLE_CLEAR = 7                # px round the steel kept free of the rim line


def find_steel(rgb, hsv, art):
    """The needle, by its colour rather than its shape.

    Hornet's mask is flat white - nine pixels in ten are 250+ on every
    channel, with no hue at all. Her needle is never that: it is a pinkish
    steel, saturated a little everywhere. Shape cannot tell the two apart
    (a mask seen side-on with its horns is as long and thin as any needle),
    colour always can.
    """
    S, V = hsv[..., 1].astype(int), hsv[..., 2].astype(int)
    cand = art & (V >= 120) & (S >= 7) & (S <= 70) & (rgb.min(axis=-1) < 247)
    # steel is grey-pink: red and blue above green, and never the cloak's red
    r, g, b = (rgb[..., k].astype(int) for k in range(3))
    cand &= (r - g <= 45) & (b >= g - 4)
    lbl, n = ndimage.label(cand)
    if not n:
        return cand
    sizes = ndimage.sum(cand, lbl, range(1, n + 1))
    keep = np.zeros(n + 1, bool)
    keep[1:] = sizes >= STEEL_MIN
    return keep[lbl]


def rim_light(art, alpha):
    """Strength (0-1) of the rim line at each pixel of the silhouette."""
    # measured from where she is solid: the outermost ring of a sprite is
    # antialiasing, mostly transparent, and a line drawn only there is lost
    inside = ndimage.distance_transform_edt(alpha >= 128)
    band = np.clip(1.0 - (inside - RIM_CORE) / RIM_FADE, 0, 1)
    band[~art] = 0
    # which way each edge faces: down the slope of the blurred silhouette
    soft = ndimage.gaussian_filter(alpha.astype(np.float32) / 255.0, 2.2)
    gy, gx = np.gradient(soft)
    mag = np.hypot(gx, gy) + 1e-6
    facing = (-gx / mag) * LIGHT[0] + (-gy / mag) * LIGHT[1]
    lit = np.clip((facing - 0.05) / 0.55, 0, 1)
    lit = lit * lit * (3 - 2 * lit)
    return band * lit


def paint(arr, hornet=False):
    """-> (rgba, reason), or (None, reason) when the frame is left vanilla."""
    rgb, alpha = arr[..., :3], arr[..., 3]
    art = alpha > ALPHA_T
    if not art.any():
        return None, "empty"
    eyes, _ = find_eyes(rgb, alpha)
    if not eyes.any():
        ink = int((art & (rgb.max(axis=-1) <= 60)).sum())
        if ink < max(vb.INK_MIN, int(0.01 * art.sum())):
            return None, "vfx-glow"
        if (alpha >= 250).sum() / float(art.sum()) < vb.HARD_MIN:
            return None, "vfx-soft"

    hsv = np.asarray(Image.fromarray(np.ascontiguousarray(rgb), "RGB").convert("HSV"))
    steel = find_steel(rgb, hsv, art)

    # A frame that is mostly pale-and-tinted is not Hornet with a needle: it
    # is silk, or Lace being carried. Blackening the little that is left
    # only speckles it, so those frames stay as Team Cherry drew them.
    # Hornet's own sheet is exempt: there it is her needle's blur across her,
    # and one vanilla frame in a swing is a white flash.
    if not hornet and steel.sum() > 0.5 * art.sum():
        return None, "mostly-pale"

    out = np.zeros_like(arr)
    out[..., 3] = alpha
    out[steel, :3] = rgb[steel]

    k = rim_light(art, alpha)
    # The needle is not hers to light: clear the line off the steel and off
    # the whole ink outline round it, which is where the line would sit.
    k[ndimage.binary_dilation(steel, iterations=NEEDLE_CLEAR)] = 0
    k[ndimage.binary_dilation(eyes, iterations=1)] = 0
    lit = k > 0.01
    out[lit, :3] = (RIM[None, :] * k[lit][:, None]).astype(np.uint8)

    out[eyes] = [255, 255, 255, 255]
    return out, "ok"


def shows_hornet(arr):
    """Is Hornet in this frame? Her eyes, else her cloak or her mask.

    Her sheets also hold things that are not her - rings, thrown needles,
    the cursed growths - and those must not be blackened.
    """
    rgb, alpha = arr[..., :3].astype(np.int32), arr[..., 3]
    art = alpha > ALPHA_T
    n = int(art.sum())
    if n == 0:
        return False
    eyes, _ = find_eyes(arr[..., :3], alpha)
    if eyes.any():
        return True
    r, g, b = rgb[..., 0], rgb[..., 1], rgb[..., 2]
    cloak = art & (r > 90) & (r * 2 > g * 3) & (b * 20 > g * 21) & (r > b)
    mask = art & (rgb.min(axis=-1) >= 245) & (alpha >= 250)
    return cloak.sum() > 0.03 * n or mask.sum() > 0.08 * n


def build(scope, outdir):
    index = vb.INDEX
    by_bundle = {}
    for folder in scope:
        key = vb.resolve(folder)
        if key is None:
            print("not found:", folder); continue
        by_bundle.setdefault(index[key][0], []).append((folder, key.rsplit("/", 1)[-1]))
    total = 0
    for bundle, wanted in sorted(by_bundle.items()):
        cols = ex.load_collections(os.path.join(BUNDLES, bundle))
        for folder, cname in wanted:
            data = cols.get(cname)
            if data is None:
                alt, altcols = vb.find_in_siblings(cname, set(index[vb.resolve(folder)]))
                if alt is None:
                    print("no sprite data:", folder); continue
                data = altcols[cname]
            want, written = scope[folder], 0
            hers = folder == "Knight" or folder.startswith("Hornet")
            for sd in data["defs"]:
                listed = sd["name"] in want
                if not listed and not hers:
                    continue
                try:
                    im = ex.extract_sprite(sd, data)
                except Exception:
                    im = None
                if im is None:
                    continue
                arr = np.asarray(im.convert("RGBA"))
                # The scope list was drawn up by hand for the first skin and
                # misses a couple of hundred of Hornet's own frames (throws,
                # the intro, most crest attacks), each of which showed as a
                # flash of white and red. On her own sheets every frame that
                # has her in it is taken, listed or not.
                if not listed and not shows_hornet(arr):
                    continue
                o, _ = paint(arr, hornet=(folder == "Knight"))
                if o is None:
                    continue
                sub = os.path.join(outdir, folder, f"atlas{ex.atlas_index(sd, data)}")
                os.makedirs(sub, exist_ok=True)
                Image.fromarray(o, "RGBA").save(os.path.join(sub, sd["name"] + ".png"), optimize=True)
                written += 1
            total += written
            print(f"{folder}: {written}/{len(want)}", flush=True)
    return total


if __name__ == "__main__":
    ap = argparse.ArgumentParser()
    ap.add_argument("--out", default=OUT)
    ap.add_argument("--only", nargs="*")
    args = ap.parse_args()
    scope = vb.load_scope()
    if args.only:
        scope = {k: v for k, v in scope.items() if k in args.only}
    os.makedirs(args.out, exist_ok=True)
    with open(os.path.join(args.out, "pack.json"), "w") as f:
        json.dump({"name": "VoidSister", "author": "faaris", "version": "0.5.3",
                   "description": "Sister of the Void: Hornet, as the void took Lace"}, f)
    print("TOTAL", build(scope, os.path.join(args.out, "Sprites")))
