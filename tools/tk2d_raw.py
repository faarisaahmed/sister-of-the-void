"""Read a tk2dSpriteCollectionData out of Hollow Knight 1.5.

Hollow Knight ships without type trees, so UnityPy cannot walk the collection
the way it can for Silksong's bundles. The layout is fixed, though, so the
sprite definitions are parsed straight off the raw MonoBehaviour bytes: just
the fields needed to cut a frame out of its atlas and place it in the world.
"""
import re
import struct

from PIL import Image

_NAME = re.compile(rb"[A-Za-z][A-Za-z0-9_ ]+")
_GUID = re.compile(rb"[0-9a-f]{32}")


def parse(buf, start=0x2C):
    """-> [{name, pos (4 corners, world units), uvs, texel}]"""
    p = start

    def i32():
        nonlocal p
        v = struct.unpack_from("<i", buf, p)[0]
        p += 4
        return v

    def floats(k):
        nonlocal p
        v = struct.unpack_from("<%df" % k, buf, p)
        p += 4 * k
        return v

    count = i32()
    defs = []
    for _ in range(count):
        ln = i32()
        name = buf[p:p + ln].decode()
        p += (ln + 3) & ~3
        floats(3 * i32())               # boundsData
        floats(3 * i32())               # untrimmedBoundsData
        texel = floats(2)
        pos = floats(3 * i32())
        floats(3 * i32())               # normals
        floats(4 * i32())               # tangents
        uvs = floats(2 * i32())
        floats(2 * i32())               # normalizedUvs
        p += 4 * i32()                  # indices

        # The rest of the definition (material, collider data) varies in
        # length; skip to the next one by finding its name, which is always
        # a length-prefixed string followed by the bounds count of 2.
        q = p + 60
        while q < len(buf) - 8:
            l = struct.unpack_from("<i", buf, q)[0]
            if 3 < l < 64:
                s = buf[q + 4:q + 4 + l]
                if _NAME.fullmatch(s) and not _GUID.fullmatch(s):
                    e = q + 4 + ((l + 3) & ~3)
                    if struct.unpack_from("<i", buf, e)[0] == 2:
                        break
            q += 4
        defs.append({"name": name, "pos": pos, "uvs": uvs, "texel": texel})
        p = q
    return defs


def extract(d, atlas):
    """Cut one sprite out of its atlas, upright."""
    w, h = atlas.size
    uv = d["uvs"]
    us, vs = uv[0::2], uv[1::2]
    box = (round(min(us) * w), round((1 - max(vs)) * h),
           round(max(us) * w), round((1 - min(vs)) * h))
    im = atlas.crop(box)
    # tk2d packs some sprites transposed: the quad's first edge then runs up
    # the atlas (in v) instead of across it. With v pointing up that is a
    # reflection across the main diagonal, which top-down is TRANSVERSE -
    # ROTATE_90 looks plausible but leaves the sprite mirrored.
    if abs(uv[0] - uv[2]) < 1e-6:
        im = im.transpose(Image.TRANSVERSE)
    return im


def world_rect(d):
    """(x0, y0, x1, y1) of the quad in world units, relative to the object."""
    xs, ys = d["pos"][0::3], d["pos"][1::3]
    return min(xs), min(ys), max(xs), max(ys)
