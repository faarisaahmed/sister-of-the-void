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


import voidify as _v                                      # noqa: E402
from voidify import ALPHA_T, LIGHT_V, LIGHT_S             # noqa: E402
import re                                                 # noqa: E402
import UnityPy                                            # noqa: E402


def _hsv(rgb):
    return np.asarray(Image.fromarray(np.ascontiguousarray(rgb), "RGB").convert("HSV"))


def _face(rgb, alpha, eyes):
    """The pale blob that is her mask: the one her eyes sit in, else the biggest."""
    hsv = _hsv(rgb)
    art = alpha > ALPHA_T
    pale = art & (hsv[..., 2] >= LIGHT_V) & (hsv[..., 1] <= LIGHT_S)
    lbl, n = ndimage.label(pale)
    if not n:
        return None, pale, hsv
    ring = ndimage.binary_dilation(eyes, iterations=3) & pale
    if ring.any():
        idx = np.bincount(lbl[ring]).argmax()
    else:
        idx = 1 + int(np.argmax(ndimage.sum(pale, lbl, range(1, n + 1))))
    return lbl == idx, pale, hsv


def _split_pair(blob):
    """Two eyes run together into one mark -> the two of them, or None.

    Looking down, both of Hornet's eyes reach the bottom edge of her mask
    and the outline joins them into a single wide blot. Wearing the blot
    away from its edge parts it at the bridge; what is left of each side,
    grown back inside the blot, is an eye.
    """
    for k in (1, 2, 3, 4):
        core = ndimage.binary_erosion(blob, iterations=k)
        lbl, n = ndimage.label(core)
        if n < 2:
            continue
        sizes = ndimage.sum(core, lbl, range(1, n + 1))
        order = np.argsort(sizes)[::-1]
        if n > 2 and sizes[order[2]] > 0.3 * sizes[order[1]]:
            return None
        a, b = (lbl == order[0] + 1), (lbl == order[1] + 1)
        a = ndimage.binary_dilation(a, iterations=k, mask=blob)
        b = ndimage.binary_dilation(b, iterations=k, mask=blob)
        b &= ~ndimage.binary_dilation(a, iterations=1)
        if min(a.sum(), b.sum()) < max(_v.EYE_MIN, 0.3 * max(a.sum(), b.sum())):
            return None
        return a | b
    return None


def _shape(blob):
    by, bx = np.nonzero(blob)
    h, w = np.ptp(by) + 1, np.ptp(bx) + 1
    return int(blob.sum()), blob.sum() / float(h * w), max(h, w) / float(min(h, w))


def find_eyes(rgb, alpha):
    """The first skin's eye finder, and then the eyes it misses.

    Seen three-quarters on, Hornet's far eye runs into the outline of her
    mask. Cut off by the mask's hull it is a small crescent, too ragged for
    the first pass to call an eye, so one frame in four of her showed a
    single eye and the next showed two - a blink that is not in the game.
    Looking down it is worse: both eyes reach the edge, the outline joins
    them, and the one wide blot was either painted as a white bar or thrown
    out, leaving her with no eyes at all (the Drifter's Cloak float did
    this three frames in its loop).

    So: a wide mark is tried as a pair run together; and given one eye, a
    second dark mark of like size close beside it in the same mask is the
    other.
    """
    eyes, stats = _v.find_eyes(rgb, alpha)
    if len(stats) >= 2:
        return eyes, stats
    face, _, hsv = _face(rgb, alpha, eyes)
    if face is None:
        return eyes, stats
    dark = (alpha > ALPHA_T) & (hsv[..., 2] <= _v.DARK_V)
    hull = _v._hull_mask(face, face.shape)

    # Which end of the mask the horns are: the gap between them is the
    # biggest hollow in its hull. Her eyes are at the other end, and the
    # ink down in that gap is not one of them.
    fy, fx = np.nonzero(face)
    centre = np.array([fy.mean(), fx.mean()])
    horns = None
    gl, gn = ndimage.label(hull & ~face)
    if gn:
        sizes = ndimage.sum(hull & ~face, gl, range(1, gn + 1))
        if sizes.max() >= 0.05 * face.sum():
            gy, gx = np.nonzero(gl == 1 + int(np.argmax(sizes)))
            horns = np.array([gy.mean(), gx.mean()]) - centre

    def chin(blob):
        if horns is None:
            return True
        by, bx = np.nonzero(blob)
        return float(np.dot(np.array([by.mean(), bx.mean()]) - centre, horns)) < 0

    if len(stats) == 1:
        a, _, aspect = _shape(eyes)
        if aspect >= 1.8:
            pair = _split_pair(eyes)
            if pair is not None:
                return pair, stats + [{"area": a, "split": True}]
    else:
        # none found: only a joined pair is looked for, and only in a blob
        # that could be her mask
        fa, fsolid, faspect = _shape(face)
        if fa < _v.MIN_FACE or fsolid < _v.FACE_SOLID or faspect > _v.FACE_ASPECT:
            return eyes, stats
        cl, cn = ndimage.label(hull & ~face & dark)
        for j in range(1, cn + 1):
            blob = cl == j
            a, solid, aspect = _shape(blob)
            if a < 4 * _v.EYE_MIN or a > 2 * _v.EYE_MAXF * fa:
                continue
            if solid < 0.4 or aspect < 1.8 or aspect > 3.4 or not chin(blob):
                continue
            pair = _split_pair(blob)
            if pair is not None:
                return pair, [{"area": a, "split": True}]
        return eyes, stats

    cand = hull & ~face & dark & ~ndimage.binary_dilation(eyes, iterations=1)
    cl, cn = ndimage.label(cand)
    a0 = float(eyes.sum())
    ey, ex = np.nonzero(eyes)
    cy, cx, d0 = ey.mean(), ex.mean(), np.sqrt(a0)
    best, most = None, 0
    for j in range(1, cn + 1):
        blob = cl == j
        a, solid, aspect = _shape(blob)
        if a < max(_v.EYE_MIN, 0.15 * a0) or a > 1.5 * a0:
            continue
        if solid < 0.35 or aspect > _v.MAX_ASPECT or not chin(blob):
            continue
        by, bx = np.nonzero(blob)
        d = np.hypot(by.mean() - cy, bx.mean() - cx)
        if d < 0.8 * d0 or d > 3.5 * d0:
            continue
        if a > most:
            best, most = blob, a
    if best is None:
        return eyes, stats
    return eyes | best, stats + [{"area": most, "far": True}]


OUT = f"{GAME}/Packs/VoidSister/Stitchwork"

# Lace's rim: a thin, cold, lighter line that runs round part of her - the
# edges that face the light - and nowhere else. It is what separates her
# from every other black thing in the Abyss.
RIM = np.array([168, 174, 192], np.float32)
RIM_CORE = 1.8                  # px in from the edge at full strength
RIM_FADE = 1.2                  # px over which it then dies away
LIGHT = np.array([-0.42, -0.91])   # from above and a little behind, image coords (y down)
COG_SEAM = np.array([34, 36, 46], np.float32)   # the sheen along a cogfly's seams
COG = re.compile(r"^hatch(_|ling_s)")           # the cogfly's frames on the hatchling sheet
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


def paint_cogfly(arr):
    """A cogfly, taken the same way: black, white-eyed, rimmed.

    Hornet's painter does badly by them. Their eye is a white lamp with no
    mask round it, so it was never found and they came out as eyeless blots;
    their wings are a soft blur, which the rim line turned into a ragged
    pale fringe. Here the lamp stays white, the blur goes to plain smoke,
    and the seams of the shell are kept as a faint sheen so the thing still
    has a shape up close.
    """
    rgb, alpha = arr[..., :3].astype(np.int32), arr[..., 3]
    art = alpha > ALPHA_T
    if not art.any():
        return None, "empty"
    solid = alpha >= 200
    lo, hi = rgb.min(axis=-1), rgb.max(axis=-1)
    body = ndimage.binary_fill_holes(alpha >= 128)
    lamp = solid & (lo >= 205) & (hi - lo <= 40) & ndimage.binary_erosion(body, iterations=2)
    lbl, n = ndimage.label(lamp)
    if n:
        keep = np.zeros(n + 1, bool)
        keep[1:] = ndimage.sum(lamp, lbl, range(1, n + 1)) >= 4
        lamp = keep[lbl]
    near = ndimage.binary_dilation(lamp, iterations=2) & solid
    white = np.where(near, np.clip((lo - 120) / 100.0, 0, 1), 0.0)
    white[lamp] = 1.0

    out = np.zeros_like(arr)
    out[..., 3] = alpha
    k = rim_light(art, alpha)
    k[alpha < 160] = 0                      # not on the blur of the wings
    k[ndimage.binary_dilation(lamp, iterations=1)] = 0
    lit = k > 0.01
    out[lit, :3] = (RIM[None, :] * k[lit][:, None]).astype(np.uint8)

    ink = solid & (hi <= 70)
    thin = ink & ~ndimage.binary_opening(ink, np.ones((5, 5), bool))
    deep = ndimage.distance_transform_edt(alpha >= 128) >= 5
    seam = ndimage.gaussian_filter((thin & deep).astype(np.float32), 0.7)
    seam[~solid] = 0
    seam[lit] = 0
    sheen = np.clip(seam, 0, 1)[..., None] * COG_SEAM[None, None, :]
    out[..., :3] = np.maximum(out[..., :3], sheen.astype(np.uint8))

    w = white[..., None]
    out[..., :3] = (out[..., :3] * (1 - w) + 255 * w).astype(np.uint8)
    return out, "ok"


def paint(arr, hornet=False, flower=False):
    """-> (rgba, reason), or (None, reason) when the frame is left vanilla.

    flower: the frame has her carrying the white flower, which is not hers
    to darken - every pale thing in it that is not her mask is left as drawn.
    """
    rgb, alpha = arr[..., :3], arr[..., 3]
    art = alpha > ALPHA_T
    if not art.any():
        return None, "empty"
    eyes, _ = find_eyes(rgb, alpha)
    # Whether the frame is her or an effect is still asked of the first
    # skin's finder: the wider one above also sees eyes in the tinted
    # after-images some crest attacks flash up, which paint badly.
    if not _v.find_eyes(rgb, alpha)[0].any():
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

    if flower:
        face, pale, _ = _face(rgb, alpha, eyes)
        if face is not None:
            petals = pale & ~face & ~steel
            lbl, n = ndimage.label(petals)
            if n:
                sizes = ndimage.sum(petals, lbl, range(1, n + 1))
                keep = np.zeros(n + 1, bool)
                keep[1:] = (sizes >= 6) & (sizes <= 0.08 * face.sum())
                petals = keep[lbl]
                out[petals, :3] = rgb[petals]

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
            cogs = folder == "Knight Hatchling Cln"
            for sd in data["defs"]:
                listed = sd["name"] in want or (cogs and bool(COG.match(sd["name"])))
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
                if cogs and COG.match(sd["name"]):
                    o, _ = paint_cogfly(arr)
                else:
                    o, _ = paint(arr, hornet=(folder == "Knight"),
                                 flower="last_dive" in sd["name"])
                if o is None:
                    continue
                sub = os.path.join(outdir, folder, f"atlas{ex.atlas_index(sd, data)}")
                os.makedirs(sub, exist_ok=True)
                Image.fromarray(o, "RGBA").save(os.path.join(sub, sd["name"] + ".png"), optimize=True)
                written += 1
            total += written
            print(f"{folder}: {written}/{len(want)}", flush=True)
    return total


# Hornet is not only on tk2d sheets. A few cutscenes draw her from Unity
# sprite atlases instead, which Stitchwork replaces from Sprites/T2D/<atlas
# texture>/<sprite>.png. The last dive - the leap with the flower into the
# Abyss, down to Lost Lace - is one; without these she turned red for it.
ATLASES = {
    "abyss_last_dive": re.compile(r"^(hornet_last_dive(_kick)?|last_dive_cocoon_fall)\d+$"),
}
ATLAS_DIR = "atlases_assets_assets/sprites/_atlases"


def clean_texture_name(name):
    """Stitchwork's own rule for the folder a packed atlas texture answers to."""
    for tag in ("-BC7-", "DXT5|BC3-", "DXT5_BC3-"):
        if tag in name:
            rest = name.split(tag)[1]
            cut = rest.rfind("-")
            return rest[:cut] if cut > 0 else rest
    return name


def build_unity(outdir, only=None):
    total = 0
    for atlas, wanted in sorted(ATLASES.items()):
        if only and atlas not in only:
            continue
        env = UnityPy.load(os.path.join(BUNDLES, ATLAS_DIR, atlas + ".spriteatlas.bundle"))
        written = 0
        pages = {clean_texture_name(o.read().m_Name) for o in env.objects if o.type.name == "Texture2D"}
        assert len(pages) == 1, f"{atlas}: its pages do not share a name: {pages}"
        folder = os.path.join(outdir, "T2D", pages.pop())
        for o in env.objects:
            if o.type.name != "Sprite":
                continue
            s = o.read()
            if not wanted.match(s.m_Name):
                continue
            # The atlas packs each sprite trimmed tight; Stitchwork wants the
            # whole of the sprite's own rectangle, so that its pivot holds.
            W, H = int(round(s.m_Rect.width)), int(round(s.m_Rect.height))
            cut = s.image.convert("RGBA")
            off = s.m_RD.textureRectOffset
            full = Image.new("RGBA", (W, H), (0, 0, 0, 0))
            full.paste(cut, (int(round(off.x)), H - int(round(off.y)) - cut.height))
            painted, _ = paint(np.asarray(full), hornet=True, flower=True)
            if painted is None:
                continue
            os.makedirs(folder, exist_ok=True)
            Image.fromarray(painted, "RGBA").save(os.path.join(folder, s.m_Name + ".png"), optimize=True)
            written += 1
        total += written
        print(f"{atlas}: {written}", flush=True)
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
        json.dump({"name": "VoidSister", "author": "faaris", "version": "0.6.0",
                   "description": "Sister of the Void: Hornet, as the void took Lace"}, f)
    sprites = os.path.join(args.out, "Sprites")
    total = build(scope, sprites)
    if not args.only or any(a in ATLASES for a in args.only):
        total += build_unity(sprites, args.only)
    print("TOTAL", total)
