#!/usr/bin/env python3
"""Restyle Hornet's attack effects as void.

The model is the game's own: the Shade in blackthread_assets_all.bundle carries
`slash_effect` frames that are Team Cherry's idea of a void slash, and they are
*not* separated strands. They are a solid dark smoky crescent with bright
streaks running through it, over a full tonal range sampled here as:

    body    (11, 11, 23)      mid   (90, 96, 115)     streak  (250, 235, 240)

The Shade's own tendrils (its tails) are few and broad, tapering to fine points
- not many and thin. Both of those are what this follows.

Coverage is left exactly as the vanilla frame had it. The alpha channel is
carried across untouched, so the effect reads over precisely the area the
shipped animation did and never implies reach the hitbox does not have; only
the colour and the internal structure change. Frames keep their pixel size too,
so no @p pivot suffix is needed.

Two collections are involved, both in herocollections_assets_shared.bundle:

  Knight            the effect shapes, on a normal sprite shader - colour works
  Knight Slash Cln  glow_*, on a screen (additive) shader, where near-black
                    renders as nothing - which is how the white flash is removed
"""
import math
import os
import sys

import numpy as np
from PIL import Image, ImageFilter

# sampled off the Shade's own slash_effect frames
BODY = np.array([11.0, 11.0, 23.0])
MID = np.array([90.0, 96.0, 115.0])
STREAK = np.array([250.0, 235.0, 240.0])

GLOW_TINT = np.array([0.22, 0.07, 0.36])    # deep violet, for the additive frames


def flow(alpha):
    """Per-pixel (along, across) coordinates following the sweep.

    A quadratic fit through the alpha-weighted ink is far steadier than tracing
    scanline midpoints or fitting a circle: the shipped frames are soft painted
    streaks and both of those pick up their noise.
    """
    ys, xs = np.nonzero(alpha > 3)
    if len(xs) < 30:
        return None
    w = alpha[ys, xs].astype(np.float64) + 1.0
    horiz = (xs.max() - xs.min()) >= (ys.max() - ys.min())
    u_raw = (xs if horiz else ys).astype(np.float64)
    v_raw = (ys if horiz else xs).astype(np.float64)
    deg = 2 if (u_raw.max() - u_raw.min()) > 20 else 1
    coef = np.polyfit(u_raw, v_raw, deg, w=w)
    across = v_raw - np.polyval(coef, u_raw)

    def unit(a):
        lo, hi = np.percentile(a, 1), np.percentile(a, 99)
        return np.clip((a - lo) / (hi - lo), 0, 1) if hi - lo > 1e-6 else np.zeros_like(a)

    half = max(np.sqrt(np.average(across ** 2, weights=w)), 1.0)
    return ys, xs, unit(u_raw), np.clip(across / (2.2 * half), -1, 1)


def stylise(src, seed, lobes=4, streaks=4):
    """Vanilla frame -> void: dark body, bright streaks, tips frayed to points."""
    rgba = np.asarray(src.convert("RGBA")).astype(np.float32)
    a = rgba[..., 3]
    f = flow(a)
    if f is None:
        return src
    ys, xs, u, v = f
    rng = np.random.default_rng(seed)

    # --- bright streaks running the length of the sweep -------------------
    # two octaves of streaking. One alone comes out flat; the Shade's frames
    # read as liquid because coarse ribbons and finer highlights overlap.
    ph = rng.uniform(0, math.tau, 2)
    coarse = 0.5 + 0.5 * np.cos(v * streaks * math.pi + 0.8 * np.sin(u * 4.0 + ph[0]))
    fine = 0.5 + 0.5 * np.cos(v * (streaks * 2.3) * math.pi
                              + 1.5 * np.sin(u * 7.0 + ph[1]))
    s = np.clip(0.70 * coarse ** 1.5 + 0.42 * fine ** 2.4, 0, 1)
    s *= 0.35 + 0.65 * np.sin(np.pi * np.clip(u, 0, 1)) ** 0.5   # fade at the tips

    # --- a broad rim of light along the leading edge ----------------------
    rim = np.clip((np.abs(v) - 0.6) / 0.4, 0, 1) ** 1.5
    lum = np.clip(0.10 + 0.72 * s + 0.28 * rim, 0, 1)

    # --- fray the very ends into a few broad tendrils ---------------------
    # only near the tips: the middle of the swing stays a solid mass, which is
    # what keeps it from reading as strands of spaghetti
    # a smooth notch, not a random cull - thresholding against noise dithers
    # the edges into speckle
    lane = (v + 1) * 0.5 * lobes + 0.12 * np.sin(u * 3.0 + rng.uniform(0, math.tau))
    notch = np.abs(lane - np.floor(lane) - 0.5) * 2.0
    tipness = np.clip((np.abs(u - 0.5) - 0.26) / 0.24, 0, 1) ** 1.4
    fade = np.clip(1.0 - tipness * np.clip((notch - 0.35) / 0.5, 0, 1), 0.0, 1.0)

    out = np.zeros_like(rgba)
    col = np.where(lum[:, None] < 0.5,
                   BODY + (MID - BODY) * (lum[:, None] / 0.5),
                   MID + (STREAK - MID) * ((lum[:, None] - 0.5) / 0.5))
    out[ys, xs, 0:3] = col
    # coverage is vanilla's, minus the frayed gaps at the tips
    out[ys, xs, 3] = a[ys, xs] * fade

    img = Image.fromarray(np.clip(out, 0, 255).astype(np.uint8), "RGBA")
    img = img.filter(ImageFilter.GaussianBlur(0.85))

    # The blur softens the colour, but it also bleeds alpha outwards. Clamp
    # back to the vanilla frame so the effect can only ever cover *less* ground
    # than the shipped one - it must never suggest reach the hitbox lacks.
    blurred = np.asarray(img).astype(np.float32)
    blurred[..., 3] = np.minimum(blurred[..., 3], a)
    return Image.fromarray(blurred.astype(np.uint8), "RGBA")


def convert_glow(src):
    """Additive frame: tint deep violet and dim, so the white flash goes but a
    faint void aura is left behind."""
    arr = np.asarray(src.convert("RGBA")).astype(np.float32)
    lum = arr[..., :3].mean(axis=2, keepdims=True) / 255.0
    arr[..., :3] = lum * GLOW_TINT * 255.0
    arr[..., 3] *= 0.8
    return Image.fromarray(arr.astype(np.uint8), "RGBA")


def main(src_root, dst_root):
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
                src = Image.open(os.path.join(adir, fn))
                stem = fn[:-4]
                if src.size == (3, 3):
                    skipped += 1        # blank spacer frame
                    continue
                if stem.startswith("glow_"):
                    out = convert_glow(src)
                else:
                    out = stylise(src, abs(hash(stem)) % (2 ** 31))
                out.save(os.path.join(outdir, fn))
                made += 1
    print(f"wrote {made} frames to {dst_root} ({skipped} blank spacers skipped)")


if __name__ == "__main__":
    main(sys.argv[1] if len(sys.argv) > 1 else "/tmp/slashes",
         sys.argv[2] if len(sys.argv) > 2 else "/tmp/voidslashes")
