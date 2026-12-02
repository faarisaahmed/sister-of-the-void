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

        /// <summary>Names of the packs Stitchwork did find, for the give-up message.</summary>
        public static string KnownPacks()
        {
            return string.Join(", ", PackManager.AllPacks.Select(p => p.StableId));
        }
    }
}
