using System.IO;
using System.Reflection;
using HarmonyLib;
using UnityEngine;

namespace SisterOfTheVoid
{
    /// <summary>
    /// Loads the three sprites a crest needs off disk and hangs them on the crest.
    ///
    /// Vanilla crest art is authored at 100 pixels per world unit with a centred
    /// pivot (measured off atlases_assets_assets), which is what tools/make_crest_art.py
    /// draws to - so the sockets land exactly on the SlotInfo positions in VoidCrest.
    /// </summary>
    internal static class CrestArt
    {
        private const float PixelsPerUnit = 100f;

        public static void Apply(ToolCrest crest)
        {
            string dir = Path.Combine(
                Path.GetDirectoryName(Assembly.GetExecutingAssembly().Location) ?? ".", "assets");

            Set(crest, "crestSprite", Load(dir, "crest_sprite.png"));
            Set(crest, "crestSilhouette", Load(dir, "crest_silhouette.png"));
            Set(crest, "crestGlow", Load(dir, "crest_glow.png"));
        }

        private static void Set(ToolCrest crest, string field, Sprite sprite)
        {
            if (sprite == null)
                return;   // keep the cloned crest's art rather than rendering nothing
            FieldInfo f = AccessTools.Field(typeof(ToolCrest), field);
            if (f == null)
            {
                Plugin.Log.LogWarning($"ToolCrest.{field} not found - game update?");
                return;
            }
            f.SetValue(crest, sprite);
        }

        private static Sprite Load(string dir, string file)
        {
            string path = Path.Combine(dir, file);
            if (!File.Exists(path))
            {
                Plugin.Log.LogError($"Missing crest art: {path}");
                return null;
            }

            var tex = new Texture2D(2, 2, TextureFormat.RGBA32, mipChain: false)
            {
                filterMode = FilterMode.Bilinear,
                wrapMode = TextureWrapMode.Clamp,
                name = "SisterOfTheVoid_" + Path.GetFileNameWithoutExtension(file),
            };
            if (!tex.LoadImage(File.ReadAllBytes(path)))
            {
                Plugin.Log.LogError($"Could not decode crest art: {path}");
                return null;
            }
            tex.hideFlags = HideFlags.HideAndDontSave;

            Sprite sprite = Sprite.Create(
                tex,
                new Rect(0f, 0f, tex.width, tex.height),
                new Vector2(0.5f, 0.5f),
                PixelsPerUnit);
            sprite.name = tex.name;
            sprite.hideFlags = HideFlags.HideAndDontSave;
            return sprite;
        }
    }
}
