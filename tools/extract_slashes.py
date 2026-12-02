#!/usr/bin/env python3
"""Pull the vanilla slash-effect frames out of the hero sprite collections.

The swing Hornet draws is a tk2d animation, so replacing it is a sprite job,
not a code one - and the Void Hornet pack is already gated on this crest. The
frames live in two collections in herocollections_assets_shared.bundle:

  Knight            Hornet_slashes_effects, Hornet_slash_up_effect,
                    downstab_effect, Hornet_wall_slash_effect
  Knight Slash Cln  glow_* - the additive glow laid over the above

Output goes to <out>/<Collection>/<atlasN>/<name>.png, the layout Stitchwork
expects a pack to use.
"""
import os
import sys

sys.path.insert(0, os.path.join(os.path.dirname(os.path.abspath(__file__)),
                                "..", "..", "void-skin", "tools"))
import extract as ex  # noqa: E402

BUNDLE = f"{ex.BUNDLES}/herocollections_assets_shared.bundle"

# Every effect the Hunter moveset can throw - the plain swings, but also the
# dash attack, the charge slash, the wall slash, the parry and the counter.
# Missing any of them leaves a white vanilla flash mid-combo.
WANTED = (
    "Hornet_slashes_effects",          # side slash
    "Hornet_slash_up_effect",          # up slash
    "downstab_effect",                 # pogo
    "Hornet_down_stab_burst_effect",   # pogo impact
    "Hornet_wall_slash_effect",        # wall slash
    "attack_sprint_charge_effect",     # dash attack
    "attack_charge_slash",             # charge slash
    "nail_charge_effect",              # charge windup
    "charge_up_burst_fx",              # charge release
    "first_charge_effect",
    "hornet_counter_burst_effect",     # counter
    "hornet_counter_enemy_slash_impact",
    "parry_connect_effect",
    "parry_start_effect",
    "soft_land_slash",
    "glow_",                           # additive white flash
)


def collections_by_owner():
    """extract.load_collections keys on a name these collections leave blank,
    so resolve each one through its owning GameObject instead."""
    import UnityPy
    env = UnityPy.load(BUNDLE)
    go = {}
    for o in env.objects:
        if o.type.name == "GameObject":
            try:
                go[o.path_id] = o.read_typetree().get("m_Name")
            except Exception:
                pass
    owners = {}
    for o in env.objects:
        if o.type.name != "MonoBehaviour":
            continue
        try:
            tt = o.read_typetree()
        except Exception:
            continue
        if "spriteDefinitions" not in tt:
            continue
        owners[id(tt["spriteDefinitions"])] = go.get(
            tt.get("m_GameObject", {}).get("m_PathID"), "?")
    return owners


def main(out_dir):
    cols = ex.load_collections(BUNDLE)
    owners = collections_by_owner()

    n = 0
    for _key, data in cols.items():
        name = owners.get(id(data["defs"]), _key)
        for sd in data["defs"]:
            sname = sd["name"]
            if not sname.startswith(WANTED):
                continue
            img = ex.extract_sprite(sd, data)
            if img is None:
                print(f"  !! could not extract {name}/{sname}")
                continue
            ai = ex.atlas_index(sd, data)
            d = os.path.join(out_dir, name, f"atlas{ai}")
            os.makedirs(d, exist_ok=True)
            img.save(os.path.join(d, sname + ".png"))
            n += 1
            print(f"  {name:18s} atlas{ai} matId={sd.get('materialId')} "
                  f"{sname:34s} {img.size}")
    print(f"extracted {n} frames to {out_dir}")


if __name__ == "__main__":
    main(sys.argv[1] if len(sys.argv) > 1 else "/tmp/slashes")
