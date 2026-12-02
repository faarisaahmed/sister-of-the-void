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

Two sprites are written to assets/hud/:

  frame.png       the frame at rest - silver
  frame_fed.png   while she is void-fed - the ornament gone black, with
                  the thin pale rim the skin has
  void.png        the smudge of void that sits behind each mask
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


def void_smudge(n=160, seed=7):
    """A soft, ragged blot: what shows behind a mask while she is fed."""
    rng = np.random.default_rng(seed)
    y, x = np.mgrid[0:n, 0:n].astype(np.float32)
    c = (n - 1) / 2
    ang = np.arctan2(y - c, x - c)
    rad = np.hypot((x - c) / 0.78, (y - c)) / (n / 2)       # taller than wide, like a mask
    wob = sum(rng.uniform(0.03, 0.08) * np.sin(k * ang + rng.uniform(0, 6.28)) for k in (2, 3, 5, 7))
    # Black on a dark screen is nothing, so the blot is drawn the way the
    # fed frame and the skin are: flat black, with a thin pale rim.
    edge = 0.84 + wob - rad                      # > 0 inside
    core = np.clip(edge / 0.035, 0, 1)
    rim = np.clip((edge + 0.075) / 0.035, 0, 1) * (1 - core)
    alpha = core + rim * 0.8
    rgb = (np.array(VOID)[None, None] * core[..., None] + np.array(RIM)[None, None] * (rim * 0.8)[..., None]) \
        / np.maximum(alpha, 1e-4)[..., None]
    out = np.zeros((n, n, 4), np.uint8)
    out[..., :3] = np.clip(rgb, 0, 255)
    out[..., 3] = (alpha * 255).astype(np.uint8)
    return Image.fromarray(out, "RGBA").filter(ImageFilter.GaussianBlur(0.6))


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
        im = draw((W, H), tendrils, fed)
        im.alpha_composite(base, (PAD_L, PAD_T))          # the spool sits on top of its ornament
        im.save(os.path.join(OUT, name + ".png")); made[name] = im
    void_smudge().save(os.path.join(OUT, "void.png"))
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
