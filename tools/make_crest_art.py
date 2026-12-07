#!/usr/bin/env python3
"""Draw the Sister of the Void crest.

Silksong draws a crest as three sprites, all at 100 pixels per world unit with
a centred pivot (measured off the vanilla art in the `crest` sprite atlas):

  crestSprite      full size - the emblem as shown on the Crest screen
  crestSilhouette  half size - solid white, shown for crests not in use
  crestGlow        half size - the silhouette, soft, flashed on equipping

Vanilla crests are thin white linework (3-4 px) with detail in a flat grey
(132), transparent inside. This one keeps those lines and fills what they
enclose with the void's black, because that is what it is made of.

THE EMBLEM: a ring of void round the Silk Skill, and six tendrils thrown out
of it. Each runs out past a tool and hooks round it, tapering to a point, so
every tool is held in the curl of a tendril and has room round it. A spike
stands off the top of the ring and one drips off the bottom, with drops of
void falling from it. One edge of every tendril carries the thin grey sheen
the void has everywhere else in the mod.

There are no red sockets: three blue down the left, three yellow down the
right, the skill in the middle. SLOTS below is where they sit, in world
units from the crest's centre, and VoidCrest.cs has to carry the same
numbers - assets/crest_meta.json records them, and this script prints the
table to paste.

    python3 tools/make_crest_art.py [--preview out.png]
"""
import argparse
import json
import math
import os

import numpy as np
from PIL import Image, ImageDraw, ImageFilter
from scipy.ndimage import binary_fill_holes, distance_transform_edt, gaussian_filter

HERE = os.path.dirname(os.path.abspath(__file__))
OUT = os.path.join(os.path.dirname(HERE), "assets")

PPU = 100.0                 # pixels per world unit, as vanilla
SS = 4                      # supersampling
SIZE_U = 7.4                # the canvas, square, in world units
WHITE = (255, 255, 255)
GREY = (132, 132, 132)
VOID = (5, 5, 8)

LINE = 0.040                # the white outline, world units (vanilla: 3-4 px)
SHEEN_IN = 0.085            # how far inside the edge the grey sheen runs
SHEEN_W = 0.026
LIGHT = (-0.55, 0.83)       # the sheen sits on edges facing this way
MIST = 0.30                 # how strong the pale light behind the emblem is
MIST_RGB = (176, 186, 214)

RED, BLUE, YELLOW, SKILL = 0, 1, 2, 3

# Where the tools sit. Neighbours are 1.74 or more apart - a tool's ring is
# about 1.15 across, and the vanilla crests that pack theirs closest (the
# Shaman, the Architect) keep them 1.55 apart.
TOP = (1.72, 1.44)
MID = (2.19, -0.23)
LOW = (1.26, -1.72)
SLOTS = [
    (0.0, 0.0, SKILL),
    (-TOP[0], TOP[1], BLUE),
    (-MID[0], MID[1], BLUE),
    (-LOW[0], LOW[1], BLUE),
    (LOW[0], LOW[1], YELLOW),
    (MID[0], MID[1], YELLOW),
    (TOP[0], TOP[1], YELLOW),
]

CORE_OUT = 0.97             # the ring round the skill
CORE_IN = 0.76
POCKET = 0.73               # clear radius round each tool
WEB = 0.11                  # corners tighter than this are filled in
TOOL_RING = 0.58            # the tool's own ring, for the clearance check

N = int(round(SIZE_U * PPU)) * SS
C = N / 2.0


def px(p):
    return C + p[0] * PPU * SS, C - p[1] * PPU * SS


def u(v):
    return v * PPU * SS


def polar(c, r, deg):
    a = math.radians(deg)
    return (c[0] + r * math.cos(a), c[1] + r * math.sin(a))


def bezier(p0, c1, c2, p3, n):
    t = np.linspace(0.0, 1.0, n)[:, None]
    m = 1.0 - t
    return (m ** 3) * np.array(p0) + 3 * m * m * t * np.array(c1) \
        + 3 * m * t * t * np.array(c2) + (t ** 3) * np.array(p3)


def stroke(img, pts, widths):
    """A tapering line: discs strung along it, close enough to read as one."""
    d = ImageDraw.Draw(img)
    pts = np.asarray(pts, dtype=np.float64)
    # resample evenly and densely
    seg = np.hypot(*np.diff(pts, axis=0).T)
    s = np.concatenate([[0.0], np.cumsum(seg)])
    m = max(2, int(s[-1] / 0.004))
    si = np.linspace(0.0, s[-1], m)
    xs = np.interp(si, s, pts[:, 0])
    ys = np.interp(si, s, pts[:, 1])
    ws = np.interp(si, s, widths)
    for x, y, w in zip(xs, ys, ws):
        if w <= 0.0:
            continue
        X, Y = px((x, y))
        r = u(w) / 2.0
        d.ellipse([X - r, Y - r, X + r, Y + r], fill=255)


def hook(img, mirror, root_deg, root_dir, slot, a0, a1, w_root=0.50, w_arm=0.31,
         tuck=0.05, pull=(0.55, 0.55), flick=0.0, flick_r=0.42, w_tip=0.0):
    """One tendril: out of the ring, up to a tool, and round it.

    It leaves the ring at root_deg heading root_dir, meets the circle round
    the tool at angle a0 already running along it, and follows that circle to
    a1, thinning to a point and drawing in a little (tuck) as it goes. Its
    inner edge is what keeps to the circle, so the tool's clear space is the
    same all the way round however thick the tendril is there.
    """
    turn = 1.0 if a1 > a0 else -1.0
    sweep = abs(a1 - a0)

    def arc_point(f):
        """f: 0..1 along the arc -> (centre-line point, width)."""
        w = w_tip + (w_arm - w_tip) * (1.0 - f) ** 0.62
        r = POCKET + w / 2.0 - tuck * f
        return polar(slot, r, a0 + turn * sweep * f), w

    p_join, _ = arc_point(0.0)
    tang = math.radians(a0 + turn * 90.0)
    p0 = polar((0.0, 0.0), CORE_OUT - 0.12, root_deg)
    d0 = (math.cos(math.radians(root_dir)), math.sin(math.radians(root_dir)))
    span = math.hypot(p_join[0] - p0[0], p_join[1] - p0[1])
    c1 = (p0[0] + d0[0] * span * pull[0], p0[1] + d0[1] * span * pull[1])
    c2 = (p_join[0] - math.cos(tang) * span * pull[1], p_join[1] - math.sin(tang) * span * pull[1])
    lead = bezier(p0, c1, c2, p_join, 80)
    lead_len = np.hypot(*np.diff(lead, axis=0).T).sum()
    arc_len = math.radians(sweep) * (POCKET + w_arm / 2.0)

    pts, ws = [], []
    for i, p in enumerate(lead):
        f = i / (len(lead) - 1.0)
        pts.append(p)
        # thick where it leaves the ring, down to the arm's weight at the tool
        ws.append(w_arm + (w_root - w_arm) * (1.0 - f) ** 1.6)
    for i in range(1, 241):
        p, w = arc_point(i / 240.0)
        pts.append(p)
        ws.append(w)
    if flick > 0.0:
        # the tip lets go of the tool and curls away from it, the other way round
        end, _ = arc_point(1.0)
        head = math.radians(a1 + turn * 90.0)
        fc = (end[0] + flick_r * math.cos(head + turn * math.pi / 2.0) * -1.0,
              end[1] + flick_r * math.sin(head + turn * math.pi / 2.0) * -1.0)
        start = math.degrees(math.atan2(end[1] - fc[1], end[0] - fc[0]))
        for i in range(1, 121):
            f = i / 120.0
            pts.append(polar(fc, flick_r * (1.0 - 0.25 * f), start - turn * flick * f))
            ws.append(w_tip * (1.0 - f) ** 0.8)
    pts = np.array(pts)
    if mirror:
        pts[:, 0] = -pts[:, 0]
    stroke(img, pts, ws)
    return lead_len + arc_len


def spike(img, base, tip, w_base, bow=0.0, mirror=False):
    """A thorn of void: wide at the base, drawn out to a point."""
    n = 120
    t = np.linspace(0.0, 1.0, n)
    bx, by = base
    tx, ty = tip
    nx, ny = -(ty - by), (tx - bx)
    ln = math.hypot(nx, ny) or 1.0
    off = np.sin(t * math.pi) * bow
    xs = bx + (tx - bx) * t + nx / ln * off
    ys = by + (ty - by) * t + ny / ln * off
    if mirror:
        xs = -xs
    ws = w_base * (1.0 - t) ** 1.25
    stroke(img, np.stack([xs, ys], 1), ws)


def drop(img, at, r, tail=0.0):
    """A falling drop: round below, a short point above it."""
    d = ImageDraw.Draw(img)
    X, Y = px(at)
    rr = u(r)
    d.ellipse([X - rr, Y - rr, X + rr, Y + rr], fill=255)
    if tail > 0.0:
        spike(img, at, (at[0], at[1] + tail), r * 1.7)


def build():
    """The emblem as a mask, and the same without its holes (for the haze)."""
    img = Image.new("L", (N, N), 0)

    for mirror in (False, True):
        # top: up the inside of the tool, over it, and down its far side - a horn
        hook(img, mirror, 110, 124, (-TOP[0], TOP[1]), 4, 168, w_root=0.50, w_arm=0.33,
             w_tip=0.13, flick=95, flick_r=0.46)
        # middle: out under the tool and up round its far side
        hook(img, mirror, 204, 197, (-MID[0], MID[1]), -58, -206, w_root=0.46, w_arm=0.30,
             w_tip=0.11, flick=80, flick_r=0.36)
        # bottom: down the inside of the tool, under it, and up its far side
        hook(img, mirror, 250, 264, (-LOW[0], LOW[1]), 26, -128, w_root=0.46, w_arm=0.31,
             w_tip=0.12, flick=110, flick_r=0.40, pull=(0.5, 0.5))

    # the ring itself
    d = ImageDraw.Draw(img)
    X, Y = px((0, 0))
    r = u(CORE_OUT)
    d.ellipse([X - r, Y - r, X + r, Y + r], fill=255)
    # the crown spike and the drip
    spike(img, (0.0, CORE_OUT - 0.12), (0.0, 2.05), 0.30)
    spike(img, (0.0, -CORE_OUT + 0.12), (0.0, -2.20), 0.26)
    drop(img, (0.0, -2.60), 0.080, tail=0.24)
    drop(img, (0.0, -3.02), 0.050, tail=0.15)

    # webbing: where two things meet the ring, the corner between them fills in
    k = int(u(WEB))
    a = np.asarray(img, dtype=np.float32) / 255.0 > 0.5
    grown = distance_transform_edt(~a) <= k
    a = distance_transform_edt(grown) > k
    # and nothing it happens to close off is left as a hole: the only opening
    # in the emblem is the skill's
    a = binary_fill_holes(a)
    img = Image.fromarray((a * 255).astype(np.uint8), "L")

    solid = np.asarray(img, dtype=np.float32) / 255.0 > 0.5
    # the skill's socket is a hole through the ring
    yy, xx = np.mgrid[0:N, 0:N]
    hole = (xx - C) ** 2 + (yy - C) ** 2 < u(CORE_IN) ** 2
    return solid & ~hole, solid


def check(shape):
    """Every tool must have its clear space, or the art crowds the icons."""
    inside = distance_transform_edt(~shape) / (PPU * SS)       # distance to the art, outside it
    worst = 9.0
    for x, y, t in SLOTS:
        X, Y = px((x, y))
        gap = inside[int(round(Y)), int(round(X))]
        worst = min(worst, gap)
        if gap < TOOL_RING + 0.04:
            raise SystemExit(f"socket at ({x},{y}) has only {gap:.2f} clear")
    near = 9.0
    for i, a in enumerate(SLOTS):
        for b in SLOTS[i + 1:]:
            near = min(near, math.hypot(a[0] - b[0], a[1] - b[1]))
    print(f"clear round every socket >= {worst:.2f}; closest two sockets {near:.2f} apart")


def down(a):
    h = a.shape[0] // SS
    return a.reshape(h, SS, h, SS, *a.shape[2:]).mean(axis=(1, 3))


def compose():
    shape, solid = build()
    check(shape)
    inner = distance_transform_edt(shape) / (PPU * SS)          # depth inside the art
    line = shape & (inner <= LINE)
    fill = shape & ~line

    # the sheen: a thin grey line just inside the edges that face the light
    soft = gaussian_filter(inner, SS * 1.5)
    gy, gx = np.gradient(soft)
    gl = np.hypot(gx, gy) + 1e-6
    facing = (-gx / gl) * LIGHT[0] + (gy / gl) * LIGHT[1]       # image y runs down
    sheen = fill & (np.abs(inner - SHEEN_IN) <= SHEEN_W / 2.0) & (facing > 0.35)

    rgb = np.zeros((N, N, 3), np.float32)
    alpha = np.zeros((N, N), np.float32)
    rgb[fill] = VOID
    alpha[fill] = 0.97
    rgb[sheen] = GREY
    alpha[sheen] = 1.0
    rgb[line] = WHITE
    alpha[line] = 1.0

    a = down(alpha)
    c = down(rgb * alpha[..., None]) / np.maximum(a[..., None], 1e-6)
    sprite = Image.fromarray(
        np.dstack([np.clip(c, 0, 255), a * 255.0]).astype(np.uint8), "RGBA")

    # what lets black be seen on a dark screen: a faint pale light behind the
    # emblem, as the game puts behind its own void, and none of it in front
    mist = gaussian_filter(solid.astype(np.float32), SS * 9.0)
    mist = np.clip(down(mist) * 1.5, 0.0, 1.0) ** 1.3 * MIST
    mist *= 1.0 - down((solid & ~shape).astype(np.float32))    # not in the skill's socket
    back = np.zeros((*mist.shape, 4), np.uint8)
    back[..., :3] = MIST_RGB
    back[..., 3] = (mist * 255.0).astype(np.uint8)
    sprite = Image.alpha_composite(Image.fromarray(back, "RGBA"), sprite)

    half = sprite.width // 2
    sil_a = Image.fromarray((down(shape.astype(np.float32)) * 255.0).astype(np.uint8), "L")
    sil_a = sil_a.resize((half, half), Image.LANCZOS)
    white = Image.new("L", (half, half), 255)
    sil = Image.merge("RGBA", (white, white, white, sil_a))
    ga = np.asarray(sil_a.filter(ImageFilter.GaussianBlur(half / 60.0)), np.float32)
    ga = np.clip(ga * 1.5, 0, 255).astype(np.uint8)
    glow = Image.merge("RGBA", (white, white, white, Image.fromarray(ga, "L")))
    return sprite, sil, glow


def preview(sprite, path):
    """The emblem as the Crest screen shows it: dark behind, tools in place."""
    k = 2
    w = sprite.width * k
    bg = Image.new("RGBA", (w, w), (34, 28, 26, 255))
    bg.alpha_composite(sprite.resize((w, w), Image.LANCZOS))
    d = ImageDraw.Draw(bg)
    ring = {BLUE: (110, 190, 230), YELLOW: (222, 180, 90), SKILL: (235, 235, 235)}
    for x, y, t in SLOTS:
        X = w / 2 + x * PPU * k
        Y = w / 2 - y * PPU * k
        r = TOOL_RING * PPU * k
        d.ellipse([X - r, Y - r, X + r, Y + r], outline=ring[t], width=5, fill=(20, 18, 20, 255))
    bg.convert("RGB").save(path)


def main():
    ap = argparse.ArgumentParser()
    ap.add_argument("--preview")
    args = ap.parse_args()
    sprite, sil, glow = compose()
    os.makedirs(OUT, exist_ok=True)
    sprite.save(os.path.join(OUT, "crest_sprite.png"))
    sil.save(os.path.join(OUT, "crest_silhouette.png"))
    glow.save(os.path.join(OUT, "crest_glow.png"))
    meta = {
        "pixelsPerUnit": PPU,
        "sprite": list(sprite.size), "silhouette": list(sil.size), "glow": list(glow.size),
        "slots": [{"x": x, "y": y, "type": t} for x, y, t in SLOTS],
    }
    with open(os.path.join(OUT, "crest_meta.json"), "w") as f:
        json.dump(meta, f, indent=2)
    for x, y, t in SLOTS:
        print(f"    ({x:8.4f}f, {y:8.4f}f)  type {t}")
    if args.preview:
        preview(sprite, args.preview)


if __name__ == "__main__":
    main()
