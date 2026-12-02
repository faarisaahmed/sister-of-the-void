using System.Collections.Generic;
using HarmonyLib;
using TeamCherry.Localization;

namespace SisterOfTheVoid
{
    /// <summary>
    /// The crest's name and description.
    ///
    /// LocalisedString is just a (sheet, key) pair resolved against Language's
    /// loaded sheets, so adding the crest's text is a matter of dropping two keys
    /// into the "Tools" sheet. Language rebuilds that dictionary whenever the
    /// language changes, so Plugin re-applies whenever <see cref="IsApplied"/>
    /// goes false.
    ///
    /// DANGER: nothing here may run before the game itself has used Language.
    /// Language's static constructor calls LoadLanguage, which needs
    /// LocalizationProjectSettings to exist; run it too early and it throws, .NET
    /// caches the failed initialiser for the lifetime of the process, and every
    /// piece of text in the game dies with it. That includes *Harmony-patching*
    /// anything on Language - installing the detour JITs the method, which runs
    /// the initialiser. Plugin only calls in here once the crest is registered,
    /// which cannot happen before the game is fully up.
    /// </summary>
    internal static class Strings
    {
        public const string DisplayName = "Sister of the Void";

        // One short line, the length the vanilla crests run to - Hunter's is
        // "Stalk prey and attack with lethal strikes."
        public const string Description =
            "Bind to feed on void and strike with a hungering needle.";

        public static void Apply()
        {
            var field = AccessTools.Field(typeof(Language), "_currentEntrySheets");
            if (field == null)
            {
                Plugin.Log.LogWarning("Language._currentEntrySheets not found - game update? Crest text will show as !!Tools/...!!");
                return;
            }

            var sheets = field.GetValue(null) as Dictionary<string, Dictionary<string, string>>;
            if (sheets == null)
                return;   // language not loaded yet; the poll in Plugin retries

            if (!sheets.TryGetValue(VoidCrest.SheetName, out Dictionary<string, string> sheet))
            {
                sheet = new Dictionary<string, string>();
                sheets[VoidCrest.SheetName] = sheet;
            }

            sheet[VoidCrest.NameKey] = DisplayName;
            sheet[VoidCrest.DescKey] = Description;
        }

        public static bool IsApplied => Language.Has(VoidCrest.NameKey, VoidCrest.SheetName);
    }
}
