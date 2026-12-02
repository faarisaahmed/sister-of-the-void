#!/usr/bin/env python3
"""Testing aid: max out a Silksong save and queue the Act 3 transition.

Act 3 is not a flag you can set by hand - GameManager.StartAct3() rewrites
around sixty pieces of world state. But it runs itself on the next load when
PlayerData.IsAct3IntroQueued is true, and that is a derived property:

    IsAct3IntroQueued => blackThreadWorld && !act3_wokeUp

So setting those two lets the game do its own transition, including the Act 3
opening scene. Note StartAct3 force-equips a Hunter crest and strips equipped
tools, so the void crest has to be re-equipped afterwards.

Caps are the ones the game's own achievement targets imply:
  masks   (maxHealthBase - 5) * 4 + heartPieces     == 20  -> 10 masks
  spools  (silkMax - 9) * 2 + silkSpoolParts        == 18  -> silkMax 18
  hearts  silkRegenMax                              == 3
  needle  nailUpgrades 0..4                         -> 4 (21 damage)
"""
import shutil
import sys

import savetool

ABILITIES = [
    "hasDash", "hasWalljump", "hasDoubleJump", "hasSuperJump", "hasHarpoonDash",
    "hasBrolly", "hasChargeSlash", "hasNeedolin", "hasNeedolinMemoryPowerup",
    "hasParry", "hasSilkCharge", "hasSilkBomb", "hasSilkBossNeedle",
    "hasSilkSpecial", "hasThreadSphere", "hasNeedleThrow", "hasJournal",
    "hasQuill", "hasGodfinder", "hasMarker",
]

NUMBERS = {
    "nailUpgrades": 4, "maxHealthBase": 10, "heartPieces": 0,
    "maxHealth": 10, "health": 10, "prevHealth": 10,
    "silkMax": 18, "silkSpoolParts": 0, "silk": 18, "silkRegenMax": 3,
    "ToolKitUpgrades": 4, "ToolPouchUpgrades": 4,
    "geo": 9999, "ShellShards": 9999,
}

# Fast travel. Counts match the game's own achievement targets: BELLWAYS_FULL
# is 10 and TUBES_FULL (the ventricas) is 6.
BELLWAYS = [
    "UnlockedDocksStation", "UnlockedBoneforestEastStation",
    "UnlockedGreymoorStation", "UnlockedBelltownStation",
    "UnlockedCoralTowerStation", "UnlockedCityStation",
    "UnlockedPeakStation", "UnlockedShellwoodStation",
    "UnlockedShadowStation", "UnlockedAqueductStation",
]

VENTRICAS = [
    "UnlockedSongTube", "UnlockedUnderTube", "UnlockedCityBellwayTube",
    "UnlockedHangTube", "UnlockedEnclaveTube", "UnlockedArboriumTube",
    "UnlockedAnyTube",
]

# Cursed and Cloakless are hidden story crests, not upgrades - leaving them be.
CRESTS = ["Hunter", "Hunter_v2", "Hunter_v3", "Reaper", "Wanderer", "Warrior",
          "Witch", "Spell", "Toolmaster"]

TOOLS = [
    "Barbed Wire", "Bell Bind", "Bone Necklace", "Brolly Spike", "Cogwork Flier",
    "Cogwork Saw", "Compass", "Conch Drill", "Curve Claws Upgraded", "Curve Claws",
    "Dazzle Bind Upgraded", "Dazzle Bind", "Dead Mans Purse", "Dustpilo",
    "Extractor", "Flea Brew", "Flea Charm", "Flintstone", "Fractured Mask",
    "Harpoon", "Lava Charm", "Lifeblood Syringe", "Lightning Rod", "Longneedle",
    "Maggot Charm", "Magnetite Dice", "Mosscreep Tool 1", "Mosscreep Tool 2",
    "Multibind", "Musician Charm", "Parry", "Pimpilo", "Pinstress Tool",
    "Poison Pouch", "Quick Sling", "Quickbind", "Reserve Bind", "Revenge Crystal",
    "Rosary Cannon", "Rosary Magnet", "Screw Attack", "Scuttlebrace",
    "Shakra Ring", "Shell Satchel", "Silk Bomb", "Silk Boss Needle", "Silk Charge",
    "Silk Snare", "Silk Spear", "Spool Extender", "Sprintmaster", "Sting Shard",
    "Straight Pin", "Tack", "Thief Charm", "Thief Claw", "Thread Sphere",
    "Tri Pin", "Wallcling", "WebShot Architect", "WebShot Forge", "WebShot Weaver",
    "Weighted Anklet", "White Ring", "Wisp Lantern", "Zap Imbuement",
]


def named_set(container, name, data):
    """These containers serialise as a list of {Name, Data} pairs."""
    for entry in container["savedData"]:
        if entry["Name"] == name:
            entry["Data"].update(data)
            return
    container["savedData"].append({"Name": name, "Data": data})


def main(path, act3=True):
    shutil.copy2(path, path + ".bak-giveall")
    d = savetool.load(path)
    pd = d["playerData"]

    for k in ABILITIES + BELLWAYS + VENTRICAS:
        pd[k] = True
    pd.update(NUMBERS)

    for k in pd:
        if k.startswith("Has") and k.endswith("Map") and isinstance(pd[k], bool):
            pd[k] = True

    for name in TOOLS:
        named_set(pd["Tools"], name, {"IsUnlocked": True, "IsHidden": False,
                                      "HasBeenSeen": True, "HasBeenSelected": False})
    for name in CRESTS:
        named_set(pd["ToolEquips"], name, {"IsUnlocked": True})

    if act3:
        pd["blackThreadWorld"] = True
        pd["act3_wokeUp"] = False

    savetool.save(path, d)
    print(f"wrote {path}  (backup at {path}.bak-giveall)")
    print(f"  abilities {len(ABILITIES)}, tools {len(TOOLS)}, crests {len(CRESTS)}")
    print(f"  bellways {len(BELLWAYS)}, ventricas {len(VENTRICAS) - 1}")
    print(f"  act3 queued: {act3}")


if __name__ == "__main__":
    main(sys.argv[1], act3="--no-act3" not in sys.argv)
