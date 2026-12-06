#!/usr/bin/env python3
"""Draw the crest's HUD frame - the ornament round the silk spool.

Every crest has its own: the Hunter's blade, the Wanderer's harp, the
Witch's roots. This one is void tendrils clutching the spool - two thorned
coils closing round it and a whip trailing off behind, echoing the coils
of the crest emblem.

The spool disc, its screw and the long spike the masks sit on are Team
Cherry's own (the plain frame, HUD_frame_v02), so those line up with the
game pixel for pixel; only the ornament is drawn here, in the same three
greys and dark outline the vanilla frames use.

Two sprites are written to assets/hud/ (the masks' tendrils are tools/make_hud_masks.py):

  frame.png       the frame at rest - silver
  frame_fed.png   while she is void-fed - the ornament turned to void,
                  pitch black, with only a streak of sheen
  frame.txt       pivot and scale, for the plugin

    python3 tools/make_hud_frame.py [--preview out.png]
"""
import argparse, math, os, sys
import numpy as np
from PIL import Image, ImageDraw, ImageFilter

HERE = os.path.dirname(os.path.abspath(__file__))
ROOT = os.path.dirname(HERE)
sys.path.insert(0, HERE)
OUT = os.path.join(ROOT, "assets", "hud")
SS = 4                                   # supersampling
PAD_L, PAD_T, PAD_R, PAD_B = 84, 62, 6, 58

OUTLINE = (24, 18, 26)
LIGHT = (229, 226, 234)
MID = (176, 171, 184)
DARK = (118, 112, 128)
VOID = (9, 8, 13)
RIM = (214, 216, 232)


def vanilla():
    import make_atlas_sheets as a
    d = a.collection("HUD Cln")
    for sd in d["defs"]:
        if sd["name"] == "HUD_frame_v020005 1":
            im = a.ex.extract_sprite(sd, d).convert("RGBA")
            p = sd["positions"]; t = sd["texelSize"]["x"]
            # where the sprite's origin falls, in pixels from its top-left
            return im, (-p[0]["x"] / t, p[2]["y"] / t), 1.0 / t
    raise SystemExit("plain HUD frame not found")


def bez(p0, p1, p2, p3, n=60):
    t = np.linspace(0, 1, n)[:, None]
    return ((1 - t) ** 3) * p0 + 3 * ((1 - t) ** 2) * t * p1 + 3 * (1 - t) * t * t * p2 + t ** 3 * p3


def path(*segs):
    pts = [bez(*[np.array(p, float) for p in s]) for s in segs]
    out = [pts[0]] + [p[1:] for p in pts[1:]]
    return np.concatenate(out)


def ribbon(c, w0, w1, power=1.0):
    """Left and right edges of a tapering stroke along centreline c."""
    d = np.gradient(c, axis=0)
    d /= np.maximum(np.linalg.norm(d, axis=1, keepdims=True), 1e-6)
    nrm = np.stack([-d[:, 1], d[:, 0]], 1)
    s = np.linspace(0, 1, len(c)) ** power
    w = (w0 + (w1 - w0) * s)[:, None] / 2
    return c + nrm * w, c - nrm * w


class Tendril:
    def __init__(self, c, w0, w1, barbs=(), power=1.0, lit=1):
        self.c, self.w0, self.w1, self.barbs, self.power, self.lit = c, w0, w1, barbs, power, lit

    def polys(self):
        l, r = ribbon(self.c, self.w0, self.w1, self.power)
        body = np.concatenate([l, r[::-1]])
        out = [body]
        d = np.gradient(self.c, axis=0)
        d /= np.maximum(np.linalg.norm(d, axis=1, keepdims=True), 1e-6)
        for at, side, length in self.barbs:
            i = int(at * (len(self.c) - 1))
            n = np.array([-d[i, 1], d[i, 0]]) * side
            w = (self.w0 + (self.w1 - self.w0) * (at ** self.power)) / 2
            base = self.c[i] + n * w * 0.5
            tip = base + n * length + d[i] * length * 0.75      # swept along the coil
            out.append(np.array([base - d[i] * w * 0.95, tip, base + d[i] * w * 0.95]))
        return out

    def shade(self):
        """The half of the stroke turned from the light."""
        l, r = ribbon(self.c, self.w0, self.w1, self.power)
        edge = r if self.lit > 0 else l
        mid = self.c + (edge - self.c) * 0.12
        return np.concatenate([mid, edge[::-1]])

    def glint(self):
        l, r = ribbon(self.c, self.w0, self.w1, self.power)
        edge = l if self.lit > 0 else r
        a = self.c + (edge - self.c) * 0.45
        b = self.c + (edge - self.c) * 0.72
        n = len(a)
        k0, k1 = int(n * 0.12), int(n * 0.6)
        return np.concatenate([a[k0:k1], b[k0:k1][::-1]])


def design(cx, cy, R):
    """The ornament, in frame pixels round the spool's centre."""
    def P(ang, rad):
        a = math.radians(ang)
        return (cx + rad * math.cos(a), cy - rad * math.sin(a))

    g = R + 8
    k = 0.5523
    def arc(a0, a1, r0, r1):
        # one cubic along a spiral arc, counter-clockwise from a0 to a1 (degrees)
        span = math.radians(a1 - a0); h = 4 / 3 * math.tan(span / 4)
        p0, p3 = np.array(P(a0, r0)), np.array(P(a1, r1))
        t0 = np.array([-math.sin(math.radians(a0)), -math.cos(math.radians(a0))])
        t1 = np.array([-math.sin(math.radians(a1)), -math.cos(math.radians(a1))])
        return (p0, p0 + t0 * h * r0, p3 - t1 * h * r1, p3)

    # the upper coil: out of the back of the spool, over the top, and
    # hooking away up and forward like a horn
    top = path(arc(205, 120, g - 2, g + 1), arc(120, 62, g + 1, g + 2),
               (P(62, g + 2), P(44, g + 4), P(34, g + 20), P(50, g + 34)))
    # the lower coil: the same, underneath, and shorter
    low = path(arc(150, 215, g - 3, g), arc(215, 292, g, g + 1),
               (P(292, g + 1), P(310, g + 2), P(322, g + 14), P(308, g + 26)))
    # the whip: trails off behind, with a slow wave in it
    b0 = np.array(P(180, g - 6))
    tail = path((b0, b0 + (-18, -9), b0 + (-30, 10), b0 + (-46, 3)),
                (b0 + (-46, 3), b0 + (-55, -1), b0 + (-62, -9), b0 + (-70, -5)))
    # a short second whip under it
    c0 = np.array(P(196, g - 6))
    tail2 = path((c0, c0 + (-12, 6), c0 + (-22, 2), c0 + (-34, 12)))
    return [
        Tendril(tail2, 10.0, 0.8, power=0.75, lit=1),
        Tendril(tail, 14.0, 0.8, barbs=[(0.28, 1, 10), (0.55, -1, 9)], power=0.75, lit=1),
        Tendril(low, 15.0, 1.0, barbs=[(0.20, 1, 11), (0.46, 1, 11), (0.70, 1, 9)], power=0.9, lit=-1),
        Tendril(top, 17.0, 1.0, barbs=[(0.15, -1, 12), (0.38, -1, 12), (0.60, -1, 10)], power=0.9, lit=-1),
    ]


def draw(size, tendrils, fed):
    W, H = size
    big = (W * SS, H * SS)
    def poly(im, pts, col):
        ImageDraw.Draw(im).polygon([(x * SS, y * SS) for x, y in pts], fill=col)

    mask = Image.new("L", big, 0)
    for t in tendrils:
        for p in t.polys():
            poly(mask, p, 255)
    line = 2.3 if not fed else 1.5
    grown = mask.filter(ImageFilter.MaxFilter(int(line * SS) * 2 + 1))
    m = np.asarray(mask) > 127
    out = np.zeros((big[1], big[0], 4), np.uint8)
    out[np.asarray(grown) > 127] = (RIM if fed else OUTLINE) + (255,)
    if fed:
        out[m] = VOID + (255,)
    else:
        fill = Image.new("RGB", big, LIGHT)
        for t in tendrils:
            poly(fill, t.shade(), MID)
        for t in tendrils:
            l, r = ribbon(t.c, t.w0, t.w1, t.power)
            edge = r if t.lit > 0 else l
            poly(fill, np.concatenate([t.c + (edge - t.c) * 0.62, edge[::-1]]), DARK)
        fa = np.asarray(fill)
        out[m, :3] = fa[m]; out[m, 3] = 255
        glint = Image.new("L", big, 0)
        for t in tendrils:
            poly(glint, t.glint(), 255)
        gm = (np.asarray(glint) > 127) & m
        out[gm, :3] = (250, 249, 252)
    return Image.fromarray(out, "RGBA").resize(size, Image.LANCZOS)


# Void, built the way Team Cherry paint a dark thing on the HUD - the Witch
# curse's roots: a body inside a black line, with a streak of sheen along
# the lit side - but pitch black, where those roots are grey. The sheen is
# only just there: enough to show a tendril's roundness against a dark
# screen, not enough to stop it being black.
V_LINE = (3, 3, 5)
V_BODY = (7, 6, 10)
V_DEEP = (3, 3, 5)
V_PATCH = (13, 12, 18)
V_GLINT = (52, 49, 68)
# Black cannot be seen on the dark the HUD usually sits over (in game the
# first, unrimmed version simply vanished), so the void carries a thin
# cold light at its edge - soft, and dimmer than a drawn line.
V_RIM = (150, 146, 196)
V_RIM_ALPHA = 0.62


def draw_void(size, tendrils, seed=3, line=2.4):
    W, H = size
    big = (W * SS, H * SS)

    def poly(im, pts, col):
        ImageDraw.Draw(im).polygon([(x * SS, y * SS) for x, y in pts], fill=col)

    mask = Image.new("L", big, 0)
    barbs = Image.new("L", big, 0)
    grown = Image.new("L", big, 0)
    for t in tendrils:
        ps = t.polys()
        poly(mask, ps[0], 255)
        for p in ps[1:]:
            poly(mask, p, 255)
            poly(barbs, p, 255)
        # The line is a wider copy of the stroke, not the stroke grown by a
        # fixed amount: it thins with the tendril, so a tip stays a point.
        d = t.c[-1] - t.c[-2]
        d = d / max(float(np.linalg.norm(d)), 1e-6)
        c = np.concatenate([t.c, [t.c[-1] + d * line * 1.2]])
        l, r = ribbon(c, t.w0 + 2 * line, t.w1 + line * 0.9, t.power)
        poly(grown, np.concatenate([l, r[::-1]]), 255)
    barbs = barbs.filter(ImageFilter.MaxFilter(int(line * 0.8 * SS) * 2 + 1))
    grown = Image.fromarray(np.maximum(np.asarray(grown), np.asarray(barbs)), "L")
    m = np.asarray(mask) > 127

    # mottle: slow blotches of a deeper and a paler void through the body
    rng = np.random.default_rng(seed)
    def blotch(cells):
        small = rng.random((H // cells + 3, W // cells + 3)).astype(np.float32)
        im = Image.fromarray((small * 255).astype(np.uint8), "L").resize(big, Image.BICUBIC)
        return np.asarray(im).astype(np.float32) / 255
    n = blotch(7) * 0.65 + blotch(3) * 0.35
    body = np.array(V_BODY, np.float32)[None, None]
    fill = body + (np.array(V_DEEP, np.float32) - body) * np.clip((n - 0.52) / 0.14, 0, 1)[..., None]
    fill = fill + (np.array(V_PATCH, np.float32) - fill) * np.clip((0.40 - n) / 0.12, 0, 1)[..., None]
    fill = Image.fromarray(np.clip(fill, 0, 255).astype(np.uint8), "RGB")
    shade = Image.new("L", big, 0)
    glint = Image.new("L", big, 0)
    for t in tendrils:
        poly(shade, t.shade(), 255)
        poly(glint, t.glint(), 255)
    shade = shade.filter(ImageFilter.GaussianBlur(SS * 0.6))
    glint = glint.filter(ImageFilter.GaussianBlur(SS * 0.45))
    fill.paste(Image.new("RGB", big, V_DEEP), (0, 0), shade.point(lambda v: int(v * 0.8)))
    fill.paste(Image.new("RGB", big, V_GLINT), (0, 0), glint.point(lambda v: int(v * 0.7)))

    out = np.zeros((big[1], big[0], 4), np.uint8)
    out[np.asarray(grown) > 127] = V_LINE + (255,)
    fa = np.asarray(fill)
    out[m, :3] = fa[m]
    img = Image.fromarray(out, "RGBA").resize(size, Image.LANCZOS)
    a = img.getchannel("A")
    halo = a.filter(ImageFilter.MaxFilter(3)).filter(ImageFilter.GaussianBlur(0.9))
    rim = Image.new("RGBA", size, V_RIM + (0,))
    rim.putalpha(halo.point(lambda v: int(min(255, v * 1.25) * V_RIM_ALPHA)))
    rim.alpha_composite(img)
    return rim


def build(preview=None):
    base, (px, py), ppu = vanilla()
    W, H = base.width + PAD_L + PAD_R, base.height + PAD_T + PAD_B
    arr = np.asarray(base).astype(int)
    disc = (arr[..., 3] > 200) & (arr[..., 0] > arr[..., 1] + 12) & (arr[..., 0] < 120)   # the maroon
    ys, xs = np.nonzero(disc)
    cx, cy = xs.mean() + PAD_L, ys.mean() + PAD_T
    R = (xs.max() - xs.min() + ys.max() - ys.min()) / 4 + 2.5
    tendrils = design(cx, cy, R)
    os.makedirs(OUT, exist_ok=True)
    made = {}
    for name, fed in (("frame", False), ("frame_fed", True)):
        im = draw_void((W, H), tendrils, seed=5, line=2.3) if fed else draw((W, H), tendrils, fed)
        im.alpha_composite(base, (PAD_L, PAD_T))          # the spool sits on top of its ornament
        im.save(os.path.join(OUT, name + ".png")); made[name] = im
    with open(os.path.join(OUT, "frame.txt"), "w") as f:
        f.write(f"pivotX={px + PAD_L:.2f}\npivotY={H - (py + PAD_T):.2f}\nppu={ppu:.0f}\n"
                f"discX={cx:.2f}\ndiscY={H - cy:.2f}\n")
    print(f"frame {W}x{H}, disc at ({cx:.1f},{cy:.1f}) r={R:.1f}, origin ({px + PAD_L:.1f},{py + PAD_T:.1f})")
    if preview:
        s = 3
        sheet = Image.new("RGB", (W * s, H * s * 3), (60, 62, 80))
        tiles = [((60, 62, 80), made["frame"]), ((60, 62, 80), made["frame_fed"]), ((12, 12, 16), made["frame_fed"])]
        for i, (bg, im) in enumerate(tiles):
            tile = Image.new("RGB", (W, H), bg)
            tile.paste(im, (0, 0), im)
            sheet.paste(tile.resize((W * s, H * s), Image.LANCZOS), (0, H * s * i))
        sheet.save(preview)


if __name__ == "__main__":
    ap = argparse.ArgumentParser()
    ap.add_argument("--preview")
    build(ap.parse_args().preview)
