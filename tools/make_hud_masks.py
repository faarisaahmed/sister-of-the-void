#!/usr/bin/env python3
"""Draw the void tendrils that take hold of Hornet's masks while she is void-fed.

The vanilla precedent is the Witch crest's curse: a thick mottled root, in
a black outline, that creeps out from behind each mask and winds round it
(HUD_health_cursed_full). These are the same idea in void: two or three
thorned tendrils per mask that come out from behind it, hook over its edge
and rest their tips on its face - but pitch black, where that root is
grey, with only a streak of sheen to show a tendril's roundness.

They are drawn over Team Cherry's own mask sprite (idle_v02), so where a
tendril is meant to be behind the mask it is cut to the mask's real
silhouette, and the plugin can lay the result straight over the game's
mask with no gap.

One sheet is written to assets/hud/:

  grip.png   VARIANTS rows; each row is GROW frames of the tendrils
             creeping out, then LOOP frames of them shifting their hold
  grip.txt   cell size, pivot, scale and frame counts, for the plugin
  glow.png   one cell of the same size: the soft dark round a held mask

    python3 tools/make_hud_masks.py [--preview out.png]
"""
import argparse, math, os, sys
import numpy as np
from PIL import Image, ImageDraw, ImageFilter

HERE = os.path.dirname(os.path.abspath(__file__))
sys.path.insert(0, HERE)
import make_hud_frame as F

PAD = 24
GROW, LOOP, VARIANTS = 6, 12, 3


def mask_sprite():
    import make_atlas_sheets as a
    d = a.collection("HUD Cln")
    for sd in d["defs"]:
        if sd["name"].startswith("idle_v020000"):
            im = a.ex.extract_sprite(sd, d).convert("RGBA")
            p = sd["positions"]; t = sd["texelSize"]["x"]
            return im, (-p[0]["x"] / t, p[2]["y"] / t), 1.0 / t
    raise SystemExit("mask sprite not found")


CENTRE = (28.0, 47.0)        # about the middle of the mask sprite (56 x 84)
THICK = 1.32                 # on the widths below
TIGHT = 0.5                  # how much of a tendril's swing outside the mask's edge is kept


class Outline:
    """The mask's own edge, as a distance from its middle at every bearing."""

    def __init__(self, alpha):
        self.r = np.zeros(720)
        h, w = alpha.shape
        for k in range(720):
            b = math.radians(k / 2)
            dx, dy = math.sin(b), -math.cos(b)
            d = 0.0
            while True:
                x, y = int(round(CENTRE[0] + dx * (d + 0.25))), int(round(CENTRE[1] + dy * (d + 0.25)))
                if not (0 <= x < w and 0 <= y < h) or alpha[y, x] < 0.5:
                    break
                d += 0.25
            self.r[k] = d
        k = np.arange(-10, 11)
        ker = np.exp(-(k / 5.0) ** 2); ker /= ker.sum()
        self.r = np.convolve(np.concatenate([self.r[-10:], self.r, self.r[:10]]), ker, "valid")

    def tighten(self, p):
        """Pull a point that lies outside the mask in towards its edge."""
        dx, dy = p[0] - CENTRE[0], p[1] - CENTRE[1]
        d = math.hypot(dx, dy)
        if d < 1e-6:
            return p
        r = self.r[int(round(math.degrees(math.atan2(dx, -dy)) * 2)) % 720]
        if d <= r:
            return p
        k = (r + (d - r) * TIGHT) / d
        return (CENTRE[0] + dx * k, CENTRE[1] + dy * k)


# Each tendril: bezier segments in mask pixels (x right, y down, the mask
# sprite's top-left at 0,0 - it is 56 x 84, widest about two thirds down;
# in the HUD the masks are 85 of these pixels apart, so there are 14 to
# spare each side), root width, where along it (0-1) it comes out from
# behind the mask, its barbs, which side is lit, and how far its tip
# wanders.
def mirrored(specs):
    out = []
    for t in specs:
        m = dict(t)
        m["segs"] = [tuple((55 - x, y) for x, y in s) for s in t["segs"]]
        m["barbs"] = [(a, -side, n) for a, side, n in t["barbs"]]
        m["lit"] = -t["lit"]
        m["ph"] = t["ph"] + 1.3
        out.append(m)
    return out


def variants():
    A = [
        # left hand: out from behind the cheek, up the outside, a claw laid over the edge
        dict(segs=[((20, 66), (6, 70), (-9, 63), (-8, 50)), ((-8, 50), (-7, 36), (3, 27), (12, 31)),
                   ((12, 31), (18, 34), (21, 41), (19, 48))],
             w=10.0, front=0.34, barbs=[(0.30, -1, 6)], lit=-1, sway=2.4, ph=0.0),
        # right hand: higher, over the brow
        dict(segs=[((38, 56), (54, 60), (65, 50), (63, 38)), ((63, 38), (61, 24), (51, 14), (42, 17)),
                   ((42, 17), (36, 19), (33, 25), (35, 32))],
             w=10.0, front=0.34, barbs=[(0.30, 1, 6)], lit=1, sway=2.2, ph=2.1),
        # and a curl got round the point underneath
        dict(segs=[((27, 70), (30, 84), (40, 90), (47, 84)), ((47, 84), (51, 80), (50, 74), (45, 73))],
             w=7.0, front=0.30, barbs=[], lit=1, sway=1.4, ph=4.0),
    ]
    C = [
        # one long arm thrown right over the top, and a short one from below
        dict(segs=[((14, 58), (-4, 54), (-11, 32), (0, 14)), ((0, 14), (9, -1), (31, -5), (38, 8)),
                   ((38, 8), (42, 15), (40, 24), (34, 28))],
             w=10.5, front=0.26, barbs=[(0.22, -1, 6), (0.50, -1, 5)], lit=-1, sway=2.0, ph=0.6),
        dict(segs=[((38, 70), (54, 72), (66, 62), (62, 50)), ((62, 50), (59, 41), (49, 40), (45, 47))],
             w=9.0, front=0.44, barbs=[(0.38, 1, 5)], lit=1, sway=2.0, ph=2.8),
    ]
    return [A, mirrored(A), C]


def build_tendril(spec, outline, phase, grow):
    """-> (whole Tendril, the part of it that is behind the mask) at this moment."""
    segs = []
    n = sum(len(s) for s in spec["segs"]); k = 0
    for s in spec["segs"]:
        pts = []
        for p in s:
            p = outline.tighten(p)
            # the root holds still; the tip wanders most
            a = (k / (n - 1)) ** 1.6 * spec["sway"]
            pts.append((p[0] + PAD + a * math.sin(phase + spec["ph"] + k * 0.5),
                        p[1] + PAD + a * 0.8 * math.cos(phase * 1.0 + spec["ph"] * 1.7 + k * 0.4)))
            k += 1
        segs.append(tuple(pts))
    # keep the joins shared after the wobble
    for i in range(1, len(segs)):
        segs[i] = (segs[i - 1][3],) + segs[i][1:]
    c = F.path(*segs)
    m = max(4, int(len(c) * grow))
    c = c[:m]
    barbs = [b for b in spec["barbs"] if b[0] < 0.9]
    w = spec["w"] * THICK
    whole = F.Tendril(c, w, 0.6, barbs=barbs if grow > 0.6 else [], power=0.7, lit=spec["lit"])
    cut = max(3, int(len(F.path(*segs)) * spec["front"]))
    behind = F.Tendril(c[:min(cut, m)], w, w * 0.8, power=1.0, lit=spec["lit"]) if m > 3 else None
    front = F.Tendril(c[min(cut, m) - 1:], w, 1.2, power=1.0, lit=spec["lit"]) if m > cut + 2 else None
    return whole, behind, front


def cell(size, specs, outline, mask_alpha, phase, grow, seed):
    W, H = size
    built = [build_tendril(s, outline, phase, grow) for s in specs]
    img = F.draw_void(size, [b[0] for b in built], seed=seed)
    # what is behind the mask: the first stretch of each tendril, but not
    # where its own later, front stretch crosses back over
    SS = F.SS
    big = (W * SS, H * SS)
    hide = Image.new("L", big, 0); keep = Image.new("L", big, 0)
    for _, behind, front in built:
        if behind is not None:
            for p in behind.polys():
                ImageDraw.Draw(hide).polygon([(x * SS, y * SS) for x, y in p], fill=255)
        if front is not None:
            for p in front.polys():
                ImageDraw.Draw(keep).polygon([(x * SS, y * SS) for x, y in p], fill=255)
    grow_px = int(3.2 * SS) * 2 + 1
    hide = np.asarray(hide.filter(ImageFilter.MaxFilter(grow_px)).resize(size, Image.LANCZOS)).astype(float) / 255
    keep = np.asarray(keep.filter(ImageFilter.MaxFilter(grow_px)).resize(size, Image.LANCZOS)).astype(float) / 255
    arr = np.asarray(img).astype(float)
    arr[..., 3] *= 1 - mask_alpha * np.clip(hide - keep, 0, 1)
    return Image.fromarray(arr.astype(np.uint8), "RGBA")


def build(preview=None):
    mask, (ox, oy), ppu = mask_sprite()
    W, H = mask.width + PAD * 2, mask.height + PAD * 2
    alpha = np.zeros((H, W), float)
    alpha[PAD:PAD + mask.height, PAD:PAD + mask.width] = (np.asarray(mask)[..., 3] > 128)
    outline = Outline((np.asarray(mask)[..., 3] > 128).astype(float))
    sheet = Image.new("RGBA", (W * (GROW + LOOP), H * VARIANTS), (0, 0, 0, 0))
    for v, specs in enumerate(variants()):
        for f in range(GROW + LOOP):
            if f < GROW:
                g = 0.22 + 0.78 * ((f + 1) / (GROW + 1)) ** 0.8
                ph = 0.0
            else:
                g = 1.0
                ph = 2 * math.pi * (f - GROW) / LOOP
            sheet.alpha_composite(cell((W, H), specs, outline, alpha, ph, g, seed=11 + v), (W * f, H * v))
    os.makedirs(F.OUT, exist_ok=True)
    sheet.save(os.path.join(F.OUT, "grip.png"))
    # and the dark that gathers round a held mask: its own silhouette,
    # swollen a little and blurred right out - a glow, but black. One
    # cell, laid out as the tendrils' are, so it sits on the same pivot.
    sil = Image.fromarray((alpha * 255).astype(np.uint8), "L")
    sil = sil.filter(ImageFilter.MaxFilter(11)).filter(ImageFilter.GaussianBlur(8))
    glow = Image.new("RGBA", (W, H), (3, 3, 5, 0))
    glow.putalpha(sil.point(lambda v: min(255, int(v * 1.35))))
    glow.save(os.path.join(F.OUT, "glow.png"))
    with open(os.path.join(F.OUT, "grip.txt"), "w") as fh:
        fh.write(f"cellW={W}\ncellH={H}\npivotX={ox + PAD:.2f}\npivotY={H - (oy + PAD):.2f}\nppu={ppu:.0f}\n"
                 f"grow={GROW}\nloop={LOOP}\nvariants={VARIANTS}\n")
    print(f"grip sheet {sheet.width}x{sheet.height}, cell {W}x{H}, mask origin ({ox + PAD:.1f},{oy + PAD:.1f})")

    if preview:
        s = 4
        cols = [0, 2, 4, GROW, GROW + 3, GROW + 6, GROW + 9]
        out = Image.new("RGB", (W * len(cols) * s, H * VARIANTS * s * 2), (0, 0, 0))
        dark = Image.fromarray((np.asarray(mask).astype(float) * [0.86, 0.85, 0.92, 1]).astype(np.uint8), "RGBA")
        for b, bg in enumerate([(22, 22, 30), (96, 110, 140)]):
            for v in range(VARIANTS):
                for i, f in enumerate(cols):
                    tile = Image.new("RGBA", (W, H), bg + (255,))
                    tile.alpha_composite(dark, (PAD, PAD))
                    tile.alpha_composite(sheet.crop((W * f, H * v, W * f + W, H * v + H)))
                    out.paste(tile.resize((W * s, H * s), Image.LANCZOS).convert("RGB"),
                              (W * i * s, (b * VARIANTS + v) * H * s))
        out.save(preview)
        # and at the size it is seen: a row of masks
        row = Image.new("RGBA", (85 * 7 + 40, H + 10), (22, 22, 30, 255))
        for i in range(7):
            x = 10 + i * 85
            row.alpha_composite(dark if i < 5 else mask, (x + PAD, 5 + PAD))
            if i < 5:
                f = GROW + (i * 5) % LOOP
                row.alpha_composite(sheet.crop((W * f, H * (i % VARIANTS), W * f + W, H * (i % VARIANTS) + H)), (x, 5))
        row.save(preview.replace(".png", "_row.png"))
        row.resize((row.width * 3, row.height * 3), Image.LANCZOS).save(preview.replace(".png", "_row3.png"))


if __name__ == "__main__":
    ap = argparse.ArgumentParser()
    ap.add_argument("--preview")
    build(ap.parse_args().preview)
