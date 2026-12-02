using System.Linq;
using System.Reflection;
using HarmonyLib;
using Stitchwork.Packs;

namespace SisterOfTheVoid
{
    /// <summary>
    /// Ties the Void Hornet skin to the crest.
    ///
    /// Stitchwork already supports gating a texture pack on game state - a pack can
    /// carry a list of PackConditions, one of which is CrestEquipped. So rather than
    /// swapping Hornet's sprites ourselves, we hand the Void Hornet pack a
    /// "crest == SisterOfTheVoid" condition and let Stitchwork apply and revert it.
    /// ReloadTrigger.HotReload makes it poll a few times a second instead of waiting
    /// for a scene change, so the skin appears the moment the crest is equipped.
    ///
    /// Every type from Stitchwork is confined to this file, and Plugin only calls in
    /// here once BepInEx reports Stitchwork as loaded - so the mod still runs without
    /// it, just without the skin swap.
    /// </summary>
    internal static class SkinGate
    {
        /// <summary>Returns false if the pack is not there yet, so the caller can retry.</summary>
        public static bool Apply(string packId)
        {
            PackInfo pack = PackManager.AllPacks.FirstOrDefault(p => p.StableId == packId);
            if (pack == null)
                return false;

            bool alreadyBound = pack.Conditions.Any(
                c => c.Type == ConditionType.CrestEquipped
                     && !c.Negate
                     && c.Value == VoidCrest.CrestId);

            if (alreadyBound && pack.ReloadTrigger == ReloadTrigger.HotReload)
                return true;

            if (!alreadyBound)
            {
                // AND ourselves onto anything the user already set up: the join is
                // carried by the *preceding* condition, not by ours.
                if (pack.Conditions.Count > 0)
                    pack.Conditions[pack.Conditions.Count - 1].JoinNext = LogicJoin.And;

                pack.Conditions.Add(new PackCondition
                {
                    Type = ConditionType.CrestEquipped,
                    Value = VoidCrest.CrestId,
                    Negate = false,
                    JoinNext = LogicJoin.And,
                });
            }

            pack.ReloadTrigger = ReloadTrigger.HotReload;
            PackManager.SaveConditions();

            // PackManager caches which packs are active and which are hot-reloading;
            // both were built before we edited the pack, so drop them.
            MethodInfo invalidate = AccessTools.Method(typeof(PackManager), "InvalidateActivePathsCache");
            if (invalidate != null)
                invalidate.Invoke(null, null);
            else
                Plugin.Log.LogWarning(
                    "PackManager.InvalidateActivePathsCache not found - the skin binding will only take effect next launch.");

            PackManager.TriggerFullReload();
            Plugin.Log.LogInfo($"Bound Stitchwork pack '{packId}' to crest '{VoidCrest.CrestId}'.");
            return true;
        }

        /// <summary>
        /// The other way: take our condition back off the pack, so the skin is
        /// worn whatever the crest. Only ours is removed - anything the player
        /// set up in Stitchwork stays. Returns false if the pack is not there yet.
        /// </summary>
        public static bool Release(string packId)
        {
            PackInfo pack = PackManager.AllPacks.FirstOrDefault(p => p.StableId == packId);
            if (pack == null)
                return false;

            int removed = pack.Conditions.RemoveAll(
                c => c.Type == ConditionType.CrestEquipped
                     && !c.Negate
                     && c.Value == VoidCrest.CrestId);
            if (removed == 0)
                return true;

            PackManager.SaveConditions();
            MethodInfo invalidate = AccessTools.Method(typeof(PackManager), "InvalidateActivePathsCache");
            if (invalidate != null)
                invalidate.Invoke(null, null);
            PackManager.TriggerFullReload();
            Plugin.Log.LogInfo($"Stitchwork pack '{packId}' is no longer tied to the crest.");
            return true;
        }

        /// <summary>Names of the packs Stitchwork did find, for the give-up message.</summary>
        public static string KnownPacks()
        {
            return string.Join(", ", PackManager.AllPacks.Select(p => p.StableId));
        }
    }
}

namespace SisterOfTheVoid
{
    /// <summary>
    /// skin.txt, beside the plugin: the one choice a player who never opens
    /// the BepInEx config might still want to make. Missing, unreadable or
    /// left alone, it means the skin is worn all the time.
    /// </summary>
    internal static class SkinChoice
    {
        private static bool? _onlyWithCrest;

        public static bool OnlyWithCrest(string pluginLocation)
        {
            if (_onlyWithCrest.HasValue)
                return _onlyWithCrest.Value;
            bool value = false;
            try
            {
                string path = System.IO.Path.Combine(
                    System.IO.Path.GetDirectoryName(pluginLocation), "skin.txt");
                if (System.IO.File.Exists(path))
                {
                    foreach (string raw in System.IO.File.ReadAllLines(path))
                    {
                        string line = raw.Trim();
                        if (line.Length == 0 || line[0] == '#')
                            continue;
                        int eq = line.IndexOf('=');
                        if (eq < 0)
                            continue;
                        if (!string.Equals(line.Substring(0, eq).Trim(), "SkinOnlyWithCrest",
                                System.StringComparison.OrdinalIgnoreCase))
                            continue;
                        string v = line.Substring(eq + 1).Trim().ToLowerInvariant();
                        value = v == "true" || v == "yes" || v == "on" || v == "1";
                    }
                }
            }
            catch (System.Exception e)
            {
                Plugin.Log.LogWarning("Could not read skin.txt, so the skin stays on all the time: " + e.Message);
            }
            _onlyWithCrest = value;
            Plugin.Log.LogInfo("Skin: " + (value ? "only with the crest equipped." : "worn all the time."));
            return value;
        }
    }
}
