#!/usr/bin/env python3
"""Generate the Sister of the Void crest artwork.

Silksong draws a crest as three sprites, all at 100 pixels per world unit with a
centred pivot (measured off the vanilla assets in atlases_assets_assets):

  crestSprite      full-size line art  - white outline band, transparent inside
  crestSilhouette  half-size solid     - white fill, shown for unselected crests
  crestGlow        half-size soft glow - blurred silhouette

Vanilla uses pure white (255,255,255) for the outer linework and a flat grey
(132,132,132) for the interior detail lines, both at full alpha. Vanilla also
draws no ring around its sockets - on the Reaper crest the tool icons simply sit
in open space - so the art is free to be an emblem rather than a diagram.

DESIGN - "the Sister": a void mask. A mandorla eye holds the silk skill socket;
a crown of horns rises off it; coiled tendrils swirl at the shoulders and hips;
a mantle sweeps down either flank; a barbed tail drops from the chin. The eight
tool sockets are nested in the pockets those parts make, at deliberately uneven
distances, so the crest reads as a creature rather than a wheel. Interior spaces
are filled with silk webbing in vanilla's flat grey.

Everything is authored in world units so the drawing lines up with the SlotInfo
positions the plugin registers - SLOTS below is the single source of truth, and
assets/crest_meta.json hands the same numbers to Plugin.cs.
"""
import json
import math
import os

import numpy as np
from PIL import Image, ImageDraw, ImageFilter
from scipy.ndimage import distance_transform_edt

HERE = os.path.dirname(os.path.abspath(__file__))
OUT = os.path.join(os.path.dirname(HERE), "assets")

PPU = 100.0          # pixels per world unit, matching vanilla crests
SS = 4               # supersampling factor
SIZE_U = 8.4         # canvas is square, in world units
WHITE = (255, 255, 255)
GREY = (132, 132, 132)
# The design is drawn large and then scaled down, which is the easy way to keep
# every proportion while landing in vanilla's size range - the shipped crests
# span roughly 2.2 to 3.1 world units from centre, and drawn full size this one
# reached 3.84.
FINAL_SCALE = 0.72

# Sockets are scaled a touch less than the artwork, which pushes them outwards
# in the pockets. The tool icons are a fixed size on screen, so shrinking the
# crest would otherwise crowd them.
SLOT_SCALE = 0.80

# Line weights are quoted as they should look in the *shipped* sprite and then
# divided back out, so resizing the design never changes the stroke weight.
BAND = 0.050 / FINAL_SCALE         # white outline
ECHO_W = 0.030 / FINAL_SCALE       # grey line inside the shapes
WEB_W = 0.024 / FINAL_SCALE        # grey silk threads

RED, BLUE, YELLOW, SKILL = 0, 1, 2, 3

# Sockets sit in the pockets the artwork makes, mirrored about x = 0 but at
# uneven distances from the centre - the crest is taller than it is wide, which
# is most of what stops it reading as a ring of slots.
#         x       y      type
SHOULDER = (2.030, 2.080)     # centre of the shoulder swirl
MANTLE = (2.120, 0.100)       # in the crook of the mantle
HIP = (1.680, -1.700)         # centre of the hip swirl

SLOTS_DESIGN = [
    (0.000,  0.000, SKILL),               # in the mandorla eye
    (0.000,  2.640, RED),                 # cradled between the crown horns
    (-SHOULDER[0], SHOULDER[1], BLUE),
    (-MANTLE[0], MANTLE[1], BLUE),
    (-HIP[0], HIP[1], BLUE),
    (0.000, -2.560, RED),                 # cradled between the tail prongs
    (HIP[0], HIP[1], YELLOW),
    (MANTLE[0], MANTLE[1], YELLOW),
    (SHOULDER[0], SHOULDER[1], YELLOW),
]

SLOTS = [(x * SLOT_SCALE, y * SLOT_SCALE, t) for x, y, t in SLOTS_DESIGN]


# --- rasterising helpers ------------------------------------------------------
PX = int(round(SIZE_U * PPU))
N = PX * SS
CX = CY = N / 2.0


def to_px(x, y):
    """World units (y up, origin centre) -> working-canvas pixels (y down)."""
    return CX + x * PPU * SS, CY - y * PPU * SS


def u(v):
    return v * PPU * SS


def new_mask():
    return Image.new("L", (N, N), 0)


def arr(img):
    return np.asarray(img, dtype=np.float32) / 255.0


def disc(img, cx, cy, r):
    x, y = to_px(cx, cy)
    rr = u(r)
    ImageDraw.Draw(img).ellipse([x - rr, y - rr, x + rr, y + rr], fill=255)


def bez(p0, pc, p2):
    """Quadratic bezier as a t -> point function."""
    def f(t):
        m = 1.0 - t
        return (m * m * p0[0] + 2 * m * t * pc[0] + t * t * p2[0],
                m * m * p0[1] + 2 * m * t * pc[1] + t * t * p2[1])
    return f


def bez3(p0, c1, c2, p3):
    """Cubic bezier - the expressive one, for horns and mantles."""
    def f(t):
        m = 1.0 - t
        a, b, c, d = m ** 3, 3 * m * m * t, 3 * m * t * t, t ** 3
        return (a * p0[0] + b * c1[0] + c * c2[0] + d * p3[0],
                a * p0[1] + b * c1[1] + c * c2[1] + d * p3[1])
    return f


def spiral(centre, r0, r1, a0, turns, direction):
    """Logarithmic spiral as a t -> point function. The swirl of void."""
    def f(t):
        r = r0 * (r1 / r0) ** t
        a = a0 + direction * turns * 2.0 * math.pi * t
        return (centre[0] + r * math.cos(a), centre[1] + r * math.sin(a))
    return f


def ribbon(img, centre, width, steps=260):
    """Sweep a variable-width band along a parametric centreline.

    Edges are offset along the true normal, so a curved spine keeps an even
    thickness instead of pinching on the inside of the bend.
    """
    left, right = [], []
    eps = 1e-4
    for i in range(steps + 1):
        t = i / steps
        px, py = centre(t)
        ax, ay = centre(max(0.0, t - eps))
        bx, by = centre(min(1.0, t + eps))
        tx, ty = bx - ax, by - ay
        L = math.hypot(tx, ty) or 1.0
        nx, ny = -ty / L, tx / L
        w = width(t)
        left.append(to_px(px + w * nx, py + w * ny))
        right.append(to_px(px - w * nx, py - w * ny))
    ImageDraw.Draw(img).polygon(left + right[::-1], fill=255)


def frame(spine, t):
    """Unit tangent and left normal of a centreline at t."""
    eps = 1e-4
    ax, ay = spine(max(0.0, t - eps))
    bx, by = spine(min(1.0, t + eps))
    tx, ty = bx - ax, by - ay
    L = math.hypot(tx, ty) or 1.0
    tx, ty = tx / L, ty / L
    return (tx, ty), (-ty, tx)


def barb(img, origin, direction, length, width, curl):
    """One swept spike, tapering to nothing as it curves. Every part of this
    crest is made of these."""
    dx, dy = direction
    nx, ny = -dy, dx
    tip = (origin[0] + dx * length, origin[1] + dy * length)
    ctrl = (origin[0] + dx * length * 0.55 + nx * curl * length,
            origin[1] + dy * length * 0.55 + ny * curl * length)
    ribbon(img, bez(origin, ctrl, tip),
           lambda t: width * (1.0 - t) ** 1.20, steps=80)


SPINES = []


def frond(img, spine, w, barbs, side, barb_len, barb_w=0.34, sweep=0.74,
          curl=0.40, t0=0.06, t1=0.95, shape=0.55, bias=0.72, away=None):
    """A spine shedding swept-back barbs - a limb of void.

    `away` pins the barbs to the edge facing away from that point, which is what
    keeps a coil's barbs out of the socket pocket it wraps regardless of which
    way round the spiral happens to run.
    """
    ribbon(img, spine, w)
    SPINES.append(spine)
    if barbs <= 0:
        return
    for i in range(barbs):
        t = t0 + (t1 - t0) * (i / max(1, barbs - 1))
        (tx, ty), (nx, ny) = frame(spine, t)
        sgn = side
        if away is not None:
            px, py = spine(t)
            sgn = 1.0 if (nx * (px - away[0]) + ny * (py - away[1])) >= 0 else -1.0
        bx, by = sgn * nx - tx * sweep, sgn * ny - ty * sweep
        L = math.hypot(bx, by) or 1.0
        uu = (t - t0) / (t1 - t0)
        length = barb_len * math.sin(math.pi * uu ** bias) ** shape
        if length <= 0.02:
            continue
        barb(img, spine(t), (bx / L, by / L), length,
             max(length * barb_w, w(t) * 0.55), curl * sgn)


def mandorla(img, half_w, top, bot):
    """A pointed oval - two arcs meeting in a point at each end. The eye.

    The bulge is taken at the midpoint of top and bot, not at y = 0, so the
    shape works anywhere on the canvas rather than only across the centre.
    """
    mid = 0.5 * (top + bot)
    pts = []
    for sgn in (1.0, -1.0):
        f = bez((0.0, top), (sgn * half_w * 1.95, mid), (0.0, bot))
        rng = range(181) if sgn > 0 else range(180, -1, -1)
        for i in rng:
            pts.append(to_px(*f(i / 180.0)))
    ImageDraw.Draw(img).polygon(pts, fill=255)


# --- the crest ----------------------------------------------------------------
def swirl(img, s, cx, cy, r_out, r_in, a_deg, turns, direction,
          w0, barbs, barb_len):
    """A coil of void curling round an empty middle.

    It spirals inwards but stops at `r_in`, so the socket it wraps keeps clear
    air; the barbs are thrown outwards, away from that pocket.

    `a_deg` and `direction` describe the right-hand copy. Mirroring x -> -x
    sends an angle a to 180 - a and reverses the winding, so the left-hand copy
    needs *both* flipped - doing only one is what silently desymmetrises a
    spiral, since it still looks like a plausible coil.
    """
    centre = (s * cx, cy)
    a0 = math.radians(a_deg if s > 0 else 180.0 - a_deg)
    direction = direction if s > 0 else -direction
    sp = spiral(centre, r_out, r_in, a0, turns, direction)
    frond(img, sp, lambda t: w0 * math.sin(math.pi * t ** 0.80) ** 0.75,
          barbs=barbs, side=1.0, barb_len=barb_len, sweep=0.82, curl=0.34,
          away=centre, t0=0.12, t1=0.90)


def build():
    SPINES.clear()
    pos = new_mask()
    neg = new_mask()

    # --- the eye: a mandorla shell with a ring at its heart holding the silk
    # skill socket. The mandorla is hollowed only outside r = 0.92, so the
    # middle stays solid and reads as a ring around the socket rather than the
    # hollow swallowing it ---
    mandorla(pos, 1.04, 1.74, -1.68)
    hollow, keep = new_mask(), new_mask()
    mandorla(hollow, 0.78, 1.34, -1.28)
    disc(keep, 0, 0, 1.06)
    neg.paste(255, (0, 0), Image.fromarray(
        ((arr(hollow) > 0.5) & ~(arr(keep) > 0.5)).astype(np.uint8) * 255))
    disc(neg, 0, 0, 0.70)

    for s in (-1.0, 1.0):
        # --- crown: a horn sweeping up and out, then curling back inwards,
        # the pair of them cradling the upper red socket ---
        frond(pos, bez3((s * 0.46, 1.36), (s * 1.16, 2.36),
                        (s * 1.86, 3.34), (s * 0.68, 3.82)),
              lambda t: 0.300 * (1.0 - t) ** 1.05,
              barbs=5, side=-s, barb_len=0.56, sweep=0.78, curl=0.30)

        # a second, shorter horn inboard of it
        frond(pos, bez3((s * 0.32, 1.50), (s * 0.86, 2.26),
                        (s * 0.98, 2.92), (s * 0.40, 3.18)),
              lambda t: 0.150 * (1.0 - t) ** 1.10,
              barbs=3, side=-s, barb_len=0.30, sweep=0.80, curl=0.28)

        # --- shoulder: a swirl of void coiled round its socket ---
        swirl(pos, s, SHOULDER[0], SHOULDER[1], 1.34, 0.80,
              -108.0, 0.95, -1.0, 0.190, 6, 0.38)

        # a short link so the swirl is not floating free of the eye
        frond(pos, bez((s * 0.60, 0.98), (s * 0.90, 1.18), (s * 1.10, 1.02)),
              lambda t: 0.078 * math.sin(math.pi * t) ** 0.8,
              barbs=2, side=-s, barb_len=0.15, sweep=0.8, curl=0.26)

        # --- mantle: a broad crescent down the flank, its hollow cupping the
        # middle socket ---
        frond(pos, bez3((s * 0.98, 1.02), (s * 3.52, 1.44),
                        (s * 4.16, -0.72), (s * 2.02, -2.34)),
              lambda t: 0.315 * math.sin(math.pi * t) ** 0.55,
              barbs=7, side=s, barb_len=0.62, sweep=0.76, curl=0.32,
              away=(0.0, 0.0))

        # --- hip: a tighter swirl round the lower socket ---
        swirl(pos, s, HIP[0], HIP[1], 1.00, 0.62,
              70.0, 0.88, 1.0, 0.175, 5, 0.34)

        # --- tail prongs: two barbed wisps sweeping down and back together,
        # cradling the lower red socket the way the horns cradle the upper ---
        frond(pos, bez3((s * 0.30, -1.16), (s * 1.16, -2.18),
                        (s * 0.98, -3.10), (s * 0.16, -3.54)),
              lambda t: 0.185 * (1.0 - t) ** 1.12,
              barbs=5, side=s, barb_len=0.36, sweep=0.78, curl=0.30)

    # --- a second, smaller eye crowning the horns, echoing the mandorla ---
    mandorla(pos, 0.150, 3.70, 3.16)

    p = arr(pos) > 0.5
    n = arr(neg) > 0.5
    return p & ~n


def silk_web(shape):
    """Silk webbing filling the interior spaces - radial threads with sagging
    spiral threads strung between them, clipped to the inside of the shapes.
    This is the crest's interior texture, in vanilla's flat grey."""
    g = new_mask()
    dr = ImageDraw.Draw(g)
    spokes = 12
    wid = max(1, int(u(WEB_W)))

    for k in range(spokes):
        a = 2 * math.pi * k / spokes
        dr.line([to_px(0.95 * math.cos(a), 0.95 * math.sin(a)),
                 to_px(4.6 * math.cos(a), 4.6 * math.sin(a))],
                fill=255, width=wid)

    r = 0.95
    while r < 4.6:
        pts = []
        for k in range(spokes + 1):
            a0 = 2 * math.pi * k / spokes
            a1 = 2 * math.pi * (k + 1) / spokes
            for j in range(9):
                tt = j / 8.0
                a = a0 + (a1 - a0) * tt
                sag = 1.0 - 0.10 * math.sin(math.pi * tt)   # thread hangs inward
                pts.append(to_px(r * sag * math.cos(a), r * sag * math.sin(a)))
        dr.line(pts, fill=255, width=wid, joint="curve")
        r *= 1.44

    w = arr(g) > 0.5
    return w | w[:, ::-1]


def grey_details(shape):
    d = distance_transform_edt(shape)

    veins = new_mask()
    for spine in SPINES:
        ribbon(veins, spine, lambda t: ECHO_W * 0.5, steps=200)

    inside = d > u(BAND + 0.030)
    return ((arr(veins) > 0.5) | silk_web(shape)) & inside


def downsample(a):
    return a.reshape(PX, SS, PX, SS).mean(axis=(1, 3))


def compose():
    shape = build()
    d = distance_transform_edt(shape)
    outline = shape & (d <= u(BAND))
    grey = grey_details(shape) & ~outline

    ow = downsample(outline.astype(np.float32))
    gw = downsample(grey.astype(np.float32))

    alpha = np.clip(ow + gw, 0, 1)
    wsh = ow[..., None]
    gsh = np.clip(gw - ow, 0, 1)[..., None]
    total = np.clip(wsh + gsh, 1e-6, None)
    rgb = (wsh * np.array(WHITE) + gsh * np.array(GREY)) / total
    sprite = Image.fromarray(np.dstack([rgb, alpha * 255]).astype(np.uint8), "RGBA")
    out_px = int(round(PX * FINAL_SCALE))
    sprite = sprite.resize((out_px, out_px), Image.LANCZOS)

    sil_f = downsample(shape.astype(np.float32))
    sil = np.dstack([np.full((PX, PX, 3), 255, np.float32), sil_f * 255])
    sil_img = Image.fromarray(sil.astype(np.uint8), "RGBA").resize(
        (out_px // 2, out_px // 2), Image.LANCZOS)

    glow = sil_img.filter(ImageFilter.GaussianBlur(out_px / 60))
    ga = np.asarray(glow).astype(np.float32)
    ga[..., 3] = np.clip(ga[..., 3] * 1.5, 0, 255)
    glow = Image.fromarray(ga.astype(np.uint8), "RGBA")

    return sprite, sil_img, glow


MIN_CLEARANCE = 0.42


def solve_slots(sprite):
    """Nudge each socket to the roomiest point of the pocket it sits in.

    The sockets live in negative space, so their exact spots depend on the
    artwork; solving them from the render rather than by hand means the art can
    be retuned without hand-chasing nine coordinates. Only the right half is
    searched and the result mirrored, so the layout stays symmetric.
    """
    ink = np.asarray(sprite)[..., 3] > 8
    free = distance_transform_edt(~ink) / PPU
    half = ink.shape[0] / 2.0
    step, span = 0.01, 0.34

    def clearance(x, y):
        px, py = int(round(half + x * PPU)), int(round(half - y * PPU))
        if not (0 <= px < ink.shape[1] and 0 <= py < ink.shape[0]):
            return -1.0
        return 0.0 if ink[py, px] else free[py, px]

    solved = []
    for x, y, t in SLOTS_DESIGN:
        bx, by = abs(x) * SLOT_SCALE, y * SLOT_SCALE
        best = (clearance(bx, by), bx, by)
        n = int(span / step)
        for iy in range(-n, n + 1):
            for ix in range(0 if abs(x) < 1e-6 else -n, 1 if abs(x) < 1e-6 else n + 1):
                cx, cy = bx + ix * step, by + iy * step
                c = clearance(cx, cy)
                if c > best[0]:
                    best = (c, cx, cy)
        sign = -1.0 if x < 0 else 1.0
        solved.append((round(sign * best[1], 4), round(best[2], 4), t))
    return solved


def verify(sprite):
    """Check no socket has been swallowed by the artwork. The slot coordinates
    live here and in VoidCrest.Layout, so this guards that they still agree."""
    ink = np.asarray(sprite)[..., 3] > 8
    free = distance_transform_edt(~ink)
    half = ink.shape[0] / 2.0
    names = ["Red", "Blue", "Yellow", "Skill"]
    worst = (None, 99.0)
    for x, y, t in SLOTS:
        px = int(round(half + x * PPU))
        py = int(round(half - y * PPU))
        dd = 0.0 if ink[py, px] else free[py, px] / PPU
        if dd < worst[1]:
            worst = ((x, y), dd)
        print(f"  {names[t]:6s} ({x:+.3f}, {y:+.3f})  clear {dd:.3f}"
              + ("   TOO TIGHT" if dd < MIN_CLEARANCE else ""))
    print(f"  worst {worst[1]:.3f} (need >= {MIN_CLEARANCE}) at {worst[0]}")

    # Mirror symmetry is easy to break without noticing - a spiral drawn with
    # only its winding flipped, not its start angle, still looks like a coil.
    mis = (ink ^ ink[:, ::-1]).sum() / max(1, ink.sum())
    print(f"  mirror mismatch {100 * mis:.2f}%")
    return worst[1] >= MIN_CLEARANCE and mis < 0.01


def main():
    global SLOTS
    os.makedirs(OUT, exist_ok=True)
    sprite, sil, glow = compose()
    SLOTS = solve_slots(sprite)
    sprite.save(os.path.join(OUT, "crest_sprite.png"))
    sil.save(os.path.join(OUT, "crest_silhouette.png"))
    glow.save(os.path.join(OUT, "crest_glow.png"))

    with open(os.path.join(OUT, "crest_meta.json"), "w") as f:
        json.dump({
            "pixelsPerUnit": PPU,
            "sprite": list(sprite.size),
            "silhouette": list(sil.size),
            "glow": list(glow.size),
            "slots": [{"x": round(x, 4), "y": round(y, 4), "type": t}
                      for x, y, t in SLOTS],
        }, f, indent=2)

    print("sprite", sprite.size, " silhouette", sil.size, " glow", glow.size)
    ok = verify(sprite)
    if not ok and os.environ.get("STRICT"):
        raise SystemExit("socket clearance too tight")


if __name__ == "__main__":
    main()
