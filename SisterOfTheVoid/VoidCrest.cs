using System;
using System.Collections.Generic;
using System.Reflection;
using HarmonyLib;
using UnityEngine;

namespace SisterOfTheVoid
{
    /// <summary>
    /// Builds and registers the Sister of the Void crest.
    ///
    /// The crest is a runtime clone of a vanilla ToolCrest asset, so it inherits a
    /// working HeroControllerConfig (weapon, attack timings, abilities) and every
    /// other field we do not care about. Only identity, art and slots are
    /// overwritten. The clone is appended to the game's Master Crest List, which
    /// InventoryToolCrestList reads to spawn its UI entries - it instantiates one
    /// entry per crest and one socket per SlotInfo, so nothing else needs patching
    /// for the crest to show up and be selectable.
    /// </summary>
    internal static class VoidCrest
    {
        /// <summary>Save-data key and the value Stitchwork matches on. Never change.</summary>
        public const string CrestId = "SisterOfTheVoid";

        /// <summary>Vanilla crest whose moveset this one inherits.</summary>
        public const string BaseCrestId = "Hunter";

        public const string SheetName = "Tools";
        public const string NameKey = "CREST_SISTEROFTHEVOID_NAME";
        public const string DescKey = "CREST_SISTEROFTHEVOID_DESC";

        private static ToolCrest _crest;

        public static ToolCrest Instance => _crest;

        /// <summary>
        /// Slot layout, in world units relative to the crest's centre, matching the
        /// artwork produced by tools/make_crest_art.py - the two files have to agree,
        /// and assets/crest_meta.json records the numbers the art was drawn with.
        ///
        /// Seven sockets and no red ones: the Silk Skill in the ring at the centre,
        /// blue down the left and yellow down the right. Each tool sits in the curl
        /// of one of the emblem's tendrils, and neighbours are 1.73 world units or
        /// more apart - the vanilla crests that pack theirs closest keep them 1.55.
        /// </summary>
        private static readonly SlotDef[] Layout =
        {
            //        type                 x        y      binding                   U   D   L   R  extra
            new SlotDef(ToolItemType.Skill,   0.0000f,  0.0000f, AttackToolBinding.Neutral, 1,  3,  2,  5, false),
            new SlotDef(ToolItemType.Blue,   -1.7200f,  1.4400f, AttackToolBinding.Neutral, -1, 2, -1,  6, true),
            new SlotDef(ToolItemType.Blue,   -2.1900f, -0.2300f, AttackToolBinding.Neutral, 1,  3, -1,  0, false),
            new SlotDef(ToolItemType.Blue,   -1.2600f, -1.7200f, AttackToolBinding.Neutral, 2, -1, -1,  4, true),
            new SlotDef(ToolItemType.Yellow,  1.2600f, -1.7200f, AttackToolBinding.Neutral, 5, -1,  3, -1, true),
            new SlotDef(ToolItemType.Yellow,  2.1900f, -0.2300f, AttackToolBinding.Neutral, 6,  4,  0, -1, false),
            new SlotDef(ToolItemType.Yellow,  1.7200f,  1.4400f, AttackToolBinding.Neutral, -1, 5,  1, -1, true),
        };

        // The layout before this one had nine sockets, with a red one at the
        // crown (1) and one at the tail (5). A save written then keeps its blue,
        // yellow and skill tools: these are the old indices of today's sockets.
        private static readonly int[] FromNine = { 0, 2, 3, 4, 6, 7, 8 };

        private readonly struct SlotDef
        {
            public readonly ToolItemType Type;
            public readonly float X, Y;
            public readonly AttackToolBinding Binding;
            public readonly int Up, Down, Left, Right;

            /// <summary>Locked when the "unlock every socket" option is turned off.</summary>
            public readonly bool Optional;

            public SlotDef(ToolItemType type, float x, float y, AttackToolBinding binding,
                           int up, int down, int left, int right, bool optional)
            {
                Type = type; X = x; Y = y; Binding = binding;
                Up = up; Down = down; Left = left; Right = right;
                Optional = optional;
            }
        }

        public static ToolCrest.SlotInfo[] BuildSlots(bool unlockAll)
        {
            var slots = new ToolCrest.SlotInfo[Layout.Length];
            for (int i = 0; i < Layout.Length; i++)
            {
                var d = Layout[i];
                slots[i] = new ToolCrest.SlotInfo
                {
                    Position = new Vector2(d.X, d.Y),
                    Type = d.Type,
                    AttackBinding = d.Binding,
                    NavUpIndex = d.Up,
                    NavDownIndex = d.Down,
                    NavLeftIndex = d.Left,
                    NavRightIndex = d.Right,
                    NavUpFallbackIndex = -1,
                    NavDownFallbackIndex = -1,
                    NavLeftFallbackIndex = -1,
                    NavRightFallbackIndex = -1,
                    IsLocked = !unlockAll && d.Optional,
                };
            }
            return slots;
        }

        public static int SlotCount => Layout.Length;

        /// <summary>
        /// Clone a vanilla crest, restyle it, and append it to the crest list.
        /// Safe to call repeatedly - the list is a shared ScriptableObject asset,
        /// so it must only ever gain one copy.
        /// </summary>
        public static void Register(ToolCrestList list)
        {
            if (list == null || list.GetByName(CrestId) != null)
                return;

            // Only ever clone a crest at the bottom of an upgrade chain. Instantiate
            // runs OnEnable -> OnValidate, which points the clone's previousVersion
            // at the clone as *its* upgrade - cloning e.g. Hunter_v2 would therefore
            // make Hunter_v1 hide itself as soon as our crest is unlocked.
            ToolCrest baseCrest = list.GetByName(BaseCrestId);
            if (baseCrest != null && !baseCrest.IsBaseVersion)
            {
                Plugin.Log.LogWarning($"'{BaseCrestId}' is an upgrade of another crest; picking a base crest instead.");
                baseCrest = null;
            }
            if (baseCrest == null)
            {
                foreach (ToolCrest c in list)
                {
                    if (c != null && c.IsBaseVersion) { baseCrest = c; break; }
                }
            }
            if (baseCrest == null)
            {
                Plugin.Log.LogError("No base-version crest to clone from; crest not registered.");
                return;
            }

            ToolCrest crest = UnityEngine.Object.Instantiate(baseCrest);
            UnityEngine.Object.DontDestroyOnLoad(crest);
            crest.hideFlags = HideFlags.HideAndDontSave;
            crest.name = CrestId;

            SetField(crest, "displayName", new TeamCherry.Localization.LocalisedString(SheetName, NameKey));
            SetField(crest, "description", new TeamCherry.Localization.LocalisedString(SheetName, DescKey));
            SetField(crest, "isHidden", false);
            SetField(crest, "slots", BuildSlots(Plugin.UnlockAllSlots.Value));

            CrestArt.Apply(crest);

            list.Add(crest);
            _crest = crest;
            Plugin.Log.LogInfo($"Registered crest '{CrestId}' ({SlotCount} sockets, cloned from '{baseCrest.name}').");
        }

        /// <summary>
        /// Make sure the crest is owned and its saved socket list matches the layout.
        /// Called once the player data for a save is actually live.
        /// </summary>
        public static void EnsureUnlocked()
        {
            ToolCrest crest = _crest;
            if (crest == null)
                return;

            ToolCrestsData.Data data = crest.SaveData;
            if (!data.IsUnlocked)
            {
                crest.Unlock();
                Plugin.Log.LogInfo($"Unlocked '{CrestId}' for this save.");
                return;
            }

            // Repair a save written when the layout had a different socket count,
            // keeping whatever tools were already equipped.
            int want = SlotCount;
            if (data.Slots != null && data.Slots.Count == want)
                return;

            bool nine = data.Slots != null && data.Slots.Count == 9 && want == FromNine.Length;
            var slots = new List<ToolCrestsData.SlotData>(want);
            for (int i = 0; i < want; i++)
            {
                int from = nine ? FromNine[i] : i;
                ToolCrestsData.SlotData s = (data.Slots != null && from < data.Slots.Count)
                    ? data.Slots[from]
                    : default;
                s.IsUnlocked = !crest.Slots[i].IsLocked || s.IsUnlocked;
                slots.Add(s);
            }
            data.Slots = slots;
            crest.SaveData = data;
            Plugin.Log.LogInfo($"Rebuilt saved socket list for '{CrestId}' ({want} sockets).");
        }

        private static void SetField(ToolCrest crest, string field, object value)
        {
            FieldInfo f = AccessTools.Field(typeof(ToolCrest), field);
            if (f == null)
            {
                Plugin.Log.LogWarning($"ToolCrest.{field} not found - game update? Leaving it at the cloned value.");
                return;
            }
            f.SetValue(crest, value);
        }
    }
}
