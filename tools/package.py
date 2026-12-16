#!/usr/bin/env python3
"""Build the release zips into dist/.

  SisterOfTheVoid-<v>.zip     the crest: a SisterOfTheVoid folder for BepInEx/plugins
  VoidSister-skin-<v>.zip     the skin: a VoidSister folder for BepInEx/plugins
  faarisaahmed-Sister_of_the_Void_Skin-<v>.zip
                              the skin as a Thunderstore package (skin/ holds its manifest,
                              icon, README and changelog)
  faarisaahmed-Sister_of_the_Void_Crest-<v>.zip
                              the crest as a Thunderstore package (thunderstore/ holds its)

    python3 tools/package.py <game folder>

The crest's files are taken from the game's BepInEx/plugins/SisterOfTheVoid,
so build first. skin.txt is always the shipped default, not the local one.
"""
import json, os, sys, zipfile

HERE = os.path.dirname(os.path.abspath(__file__))
ROOT = os.path.dirname(HERE)
SKIN = os.path.join(ROOT, "skin")
DIST = os.path.join(ROOT, "dist")
TEAM = "faarisaahmed"   # the Thunderstore team the packages are uploaded under
VERSION = json.load(open(os.path.join(SKIN, "manifest.json")))["version_number"]


def add_tree(z, src, prefix):
    for d, dirs, files in os.walk(src):
        dirs.sort()
        for f in sorted(files):
            if f == ".DS_Store":
                continue
            p = os.path.join(d, f)
            z.write(p, os.path.join(prefix, os.path.relpath(p, src)))


def crest_thunderstore(crest_zip, version):
    """The crest as a Thunderstore package: the files of the crest zip under plugins/."""
    ts = os.path.join(ROOT, "thunderstore")
    man = json.load(open(os.path.join(ts, "manifest.json")))
    assert man["version_number"] == version, "thunderstore/manifest.json disagrees on the version"
    out = os.path.join(DIST, f"{TEAM}-{man['name']}-{version}.zip")
    with zipfile.ZipFile(crest_zip) as src, zipfile.ZipFile(out, "w", zipfile.ZIP_DEFLATED) as z:
        for f in ("manifest.json", "icon.png", "README.md", "CHANGELOG.md"):
            z.write(os.path.join(ts, f), f)
        for name in sorted(src.namelist()):
            if not name.endswith("/"):
                z.writestr("plugins/" + name, src.read(name))
    print(out)
    return out


def main(game):
    os.makedirs(DIST, exist_ok=True)
    pack = os.path.join(SKIN, "VoidSister")
    meta = json.load(open(os.path.join(pack, "Stitchwork", "pack.json")))
    assert meta["version"] == VERSION, "pack.json and manifest.json disagree on the version"

    out = os.path.join(DIST, f"SisterOfTheVoid-{VERSION}.zip")
    with zipfile.ZipFile(out, "w", zipfile.ZIP_DEFLATED) as z:
        dest = "SisterOfTheVoid"
        src = os.path.join(game, "BepInEx", "plugins", dest)
        for d, dirs, files in os.walk(src):
            for f in sorted(files):
                if f in (".DS_Store", "skin.txt"):
                    continue
                p = os.path.join(d, f)
                z.write(p, os.path.join(dest, os.path.relpath(p, src)))
        z.write(os.path.join(ROOT, "SisterOfTheVoid", "skin.txt"), dest + "/skin.txt")
    print(out)
    crest_thunderstore(out, VERSION)

    # PNGs are already deflated; storing them keeps the zip quick to open.
    man = json.load(open(os.path.join(SKIN, "manifest.json")))
    out = os.path.join(DIST, f"{TEAM}-{man['name']}-{VERSION}.zip")
    with zipfile.ZipFile(out, "w", zipfile.ZIP_STORED) as z:
        for f in ("manifest.json", "icon.png", "README.md", "CHANGELOG.md"):
            z.write(os.path.join(SKIN, f), f)
        add_tree(z, pack, "plugins/VoidSister")
    print(out)

    out = os.path.join(DIST, f"VoidSister-skin-{VERSION}.zip")
    with zipfile.ZipFile(out, "w", zipfile.ZIP_STORED) as z:
        add_tree(z, pack, "VoidSister")
    print(out)


if __name__ == "__main__":
    if len(sys.argv) != 2:
        sys.exit(__doc__)
    main(sys.argv[1])
