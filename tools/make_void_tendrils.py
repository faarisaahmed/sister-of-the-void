#!/usr/bin/env python3
"""Replace Hornet's attack effects with actual void tendrils.

Recolouring the vanilla crescents only ever reads as a recoloured vanilla
attack. This instead *rebuilds* each effect out of Team Cherry's own void
tendrils - the ones the Abyss uses (`Abyss Grab Tendrils Cln` in
tk2dcollections_assets_areacradle, `Abyss Tendrils Cln` in ...areaabyss).
Those are solid black, barbed down one edge, curving and tapering to a hook,
with soft motion-blurred edges. Building from them is what makes the crest
read as a different weapon rather than a tinted needle.

Placement is anchored on Hornet, not on the frame: every tk2d sprite
definition carries the quad's world-space corners, so the origin - where she
is standing - can be located exactly within each frame. Tendrils root there
and lash outward along the sweep, which is what sells them as erupting from
her. The reach of each frame is taken from the vanilla ink, so the effect
still covers the ground the shipped animation did and no more.
"""
import json
import math
import os
import sys

import numpy as np
from PIL import Image, ImageFilter

HERE = os.path.dirname(os.path.abspath(__file__))
LIB_DIR = os.path.join(os.path.dirname(HERE), "assets", "tendrils")

# a bright edge so the silhouette still reads in Silksong's darker rooms; the
# Shade's own slash_effect carries the same kind of highlight
RIM = np.array([236.0, 228.0, 242.0])
CORE = np.array([7.0, 7.0, 14.0])

_LIB = None


def library():
    global _LIB
    if _LIB is None:
        _LIB = []
        for f in sorted(os.listdir(LIB_DIR)):
            if f.endswith(".png"):
                im = Image.open(os.path.join(LIB_DIR, f)).convert("RGBA")
                _LIB.append(np.asarray(im)[..., 3])
    return _LIB


def place(canvas, shape, root, angle, length, width, flip):
    """Stamp one tendril: root at `root`, lashing along `angle` for `length`.

    The tendril is padded into a square with its root dead centre first, so
    rotating about the image centre rotates about the root and the result can
    be dropped straight onto the frame. Rotating about an off-centre point and
    trying to track where it lands afterwards is where this goes wrong.
    """
    h0, w0 = shape.shape
    tw = max(2, int(length))
    th = max(2, int(width))
    im = Image.fromarray(shape, "L").resize((tw, th), Image.BILINEAR)
    if flip:
        im = im.transpose(Image.FLIP_TOP_BOTTOM)

    side = 2 * int(math.hypot(tw, th)) + 4
    pad = Image.new("L", (side, side), 0)
    # root of the library shape is its left edge, vertically centred
    pad.paste(im, (side // 2, side // 2 - th // 2))
    pad = pad.rotate(-math.degrees(angle), resample=Image.BILINEAR,
                     expand=False, center=(side / 2, side / 2))
    arr = np.asarray(pad)

    x0 = int(round(root[0] - side / 2))
    y0 = int(round(root[1] - side / 2))
    H, W = canvas.shape
    xs0, ys0 = max(0, x0), max(0, y0)
    xs1, ys1 = min(W, x0 + side), min(H, y0 + side)
    if xs1 <= xs0 or ys1 <= ys0:
        return
    sub = arr[ys0 - y0:ys1 - y0, xs0 - x0:xs1 - x0]
    canvas[ys0:ys1, xs0:xs1] = np.maximum(canvas[ys0:ys1, xs0:xs1], sub)


def build(alpha, world, count, seed, spread=0.55):
    """Compose a fan of tendrils for one frame."""
    H, W = alpha.shape
    (x0, x1, y0, y1) = world
    # where Hornet stands, in this frame's pixels
    px = (0.0 - x0) / max(1e-6, x1 - x0) * W
    py = (y1 - 0.0) / max(1e-6, y1 - y0) * H

    ys, xs = np.nonzero(alpha > 8)
    if len(xs) < 30:
        return None
    # reach and direction, taken from the vanilla ink relative to Hornet
    dx = xs.astype(float) - px
    dy = ys.astype(float) - py
    d = np.hypot(dx, dy)
    far = np.argsort(d)[-max(8, len(d) // 20):]
    aim = math.atan2(np.mean(dy[far]), np.mean(dx[far]))
    reach = float(np.percentile(d, 97))
    if reach < 8:
        return None

    rng = np.random.default_rng(seed)
    lib = library()
    canvas = np.zeros((H, W), np.uint8)
    # perpendicular to the sweep, to stagger the roots
    nx, ny = -math.sin(aim), math.cos(aim)
    for i in range(count):
        shape = lib[rng.integers(len(lib))]
        frac = (i + rng.uniform(0.3, 0.7)) / count - 0.5
        # Roots are spread *across* the sweep and the fan kept narrow, so the
        # tendrils run near-parallel like a lash. Radiating them all from one
        # point reads as a starburst, not a swing.
        ang = aim + frac * 2.0 * spread
        off = frac * 2.0 * reach * 0.26
        along = rng.uniform(-0.06, 0.10) * reach
        root = (px + nx * off + math.cos(aim) * along,
                py + ny * off + math.sin(aim) * along)
        length = reach * rng.uniform(0.85, 1.18)
        width = max(4.0, reach * rng.uniform(0.065, 0.125))
        place(canvas, shape, root, ang, length, width, bool(rng.integers(2)))
    return canvas


def colourise(mask, alpha_ref):
    """Void-black body with a bright leading rim, feathered like TC's."""
    m = mask.astype(np.float32) / 255.0
    # A pure black silhouette disappears in Silksong's darker rooms, so the
    # tendrils carry a bright edge - the same thing the Shade's own
    # slash_effect does with its highlights.
    soft = np.asarray(Image.fromarray(mask, "L").filter(
        ImageFilter.GaussianBlur(3.0))).astype(np.float32) / 255.0
    rim = np.clip(soft - m, 0, 1)
    rim = rim / max(1e-6, rim.max())

    rgb = np.zeros((*m.shape, 3), np.float32)
    rgb[...] = CORE
    w = np.clip(rim * 3.2, 0, 1)[..., None]
    rgb = rgb * (1 - w) + RIM * w
    a = np.clip(m + rim * 1.35, 0, 1) * 255.0
    return Image.fromarray(
        np.dstack([rgb, a]).astype(np.uint8), "RGBA").filter(
            ImageFilter.GaussianBlur(0.5))


# how many tendrils each effect throws, and how wide the fan is
PROFILE = {
    "Hornet_slashes_effects": (7, 0.22),
    "Hornet_slash_up_effect": (6, 0.24),
    "downstab_effect": (5, 0.26),
    "Hornet_down_stab_burst_effect": (7, 0.75),
    "Hornet_wall_slash_effect": (5, 0.22),
    "attack_sprint_charge_effect": (6, 0.14),   # dash: tight, straight forward
    "attack_charge_slash": (7, 0.30),
    "nail_charge_effect": (6, 0.55),
    "charge_up_burst_fx": (8, 1.10),
    "first_charge_effect": (7, 0.90),
    "hornet_counter_burst_effect": (8, 1.10),
    "hornet_counter_enemy_slash_impact": (6, 0.45),
    "parry_connect_effect": (7, 0.70),
    "parry_start_effect": (6, 0.60),
    "soft_land_slash": (5, 0.35),
}


def main(src_root, geom_path, dst_root):
    geom = json.load(open(geom_path))
    made = skipped = 0
    for coll in sorted(os.listdir(src_root)):
        cdir = os.path.join(src_root, coll)
        if not os.path.isdir(cdir):
            continue
        for atlas in sorted(os.listdir(cdir)):
            adir = os.path.join(cdir, atlas)
            if not os.path.isdir(adir):
                continue
            outdir = os.path.join(dst_root, coll, atlas)
            os.makedirs(outdir, exist_ok=True)
            for fn in sorted(os.listdir(adir)):
                if not fn.endswith(".png"):
                    continue
                stem = fn[:-4]
                src = Image.open(os.path.join(adir, fn)).convert("RGBA")
                if src.size == (3, 3):
                    skipped += 1
                    continue
                if stem.startswith("glow_"):
                    # additive: near-black renders as nothing, killing the white flash
                    arr = np.asarray(src).astype(np.float32)
                    lum = arr[..., :3].mean(axis=2, keepdims=True) / 255.0
                    arr[..., :3] = lum * np.array([0.20, 0.06, 0.34]) * 255.0
                    arr[..., 3] *= 0.75
                    Image.fromarray(arr.astype(np.uint8), "RGBA").save(
                        os.path.join(outdir, fn))
                    made += 1
                    continue
                key = next((k for k in PROFILE if stem.startswith(k)), None)
                if key is None or stem not in geom:
                    continue
                count, spread = PROFILE[key]
                a = np.asarray(src)[..., 3]
                mask = build(a, geom[stem], count, abs(hash(stem)) % (2 ** 31), spread)
                if mask is None:
                    skipped += 1
                    continue
                colourise(mask, a).save(os.path.join(outdir, fn))
                made += 1
    print(f"wrote {made} frames to {dst_root} ({skipped} skipped)")


if __name__ == "__main__":
    main(sys.argv[1], sys.argv[2], sys.argv[3])
