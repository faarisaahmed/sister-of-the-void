using System.Text;
using HarmonyLib;
using UnityEngine;

namespace SisterOfTheVoid
{
    /// <summary>Writes the hero's crest movesets to the log. Debug only.</summary>
    internal static class DebugDump
    {
        private static bool _done;

        public static void Movesets(HeroController hero)
        {
            if (_done || hero == null)
                return;
            _done = true;
            var sb = new StringBuilder("[movesets]");
            foreach (string field in new[] { "configs", "specialConfigs" })
            {
                var groups = AccessTools.Field(typeof(HeroController), field)?.GetValue(hero)
                    as HeroController.ConfigGroup[];
                if (groups == null) continue;
                foreach (HeroController.ConfigGroup g in groups)
                {
                    if (g == null || g.Config == null) continue;
                    sb.Append($"\n{field} '{g.Config.name}' down={g.Config.DownSlashType} event='{g.Config.DownSlashEvent}' root='{(g.ActiveRoot ? g.ActiveRoot.name : "-")}'");
                    Obj(sb, "normal", g.NormalSlashObject); Obj(sb, "alt", g.AlternateSlashObject);
                    Obj(sb, "up", g.UpSlashObject); Obj(sb, "down", g.DownSlashObject);
                    Obj(sb, "altdown", g.AltDownSlashObject); Obj(sb, "wall", g.WallSlashObject);
                    Obj(sb, "dash", g.DashStab); Obj(sb, "charge", g.ChargeSlash);
                    var lib = AccessTools.Field(typeof(HeroControllerConfig), "heroAnimOverrideLib")
                        ?.GetValue(g.Config) as tk2dSpriteAnimation;
                    if (lib != null && lib.clips != null)
                    {
                        sb.Append($"\n    lib '{lib.name}' {lib.clips.Length} clips:");
                        foreach (tk2dSpriteAnimationClip c in lib.clips)
                        {
                            if (c == null || string.IsNullOrEmpty(c.name)) continue;
                            if (c.name.Contains("Slash") || c.name.Contains("Down") || c.name.Contains("Spike"))
                            {
                                var col = c.frames.Length > 0 ? c.frames[0].spriteCollection : null;
                                sb.Append($" [{c.name} {c.frames.Length}f@{c.fps:0.#} {(col != null ? col.name : "?")}]");
                            }
                        }
                    }
                }
            }
            Plugin.Log.LogInfo(sb.ToString());
        }

        private static void Obj(StringBuilder sb, string label, GameObject go)
        {
            if (go == null) return;
            sb.Append($"\n    {label}: '{go.name}' parent='{(go.transform.parent ? go.transform.parent.name : "-")}' pos={go.transform.localPosition} scale={go.transform.localScale}");
            foreach (Component c in go.GetComponents<Component>())
                if (c != null) sb.Append(" " + c.GetType().Name);
            var poly = go.GetComponent<PolygonCollider2D>();
            if (poly != null)
            {
                sb.Append(" poly:");
                foreach (Vector2 p in poly.points) sb.Append($"({p.x:0.00},{p.y:0.00})");
            }
            var slash = go.GetComponent<NailSlash>();
            if (slash != null) sb.Append($" anim='{slash.animName}'");
            var dmg = go.GetComponent<DamageEnemies>();
            if (dmg != null) sb.Append($" dir={dmg.direction}");
            foreach (Transform child in go.transform) sb.Append($" child'{child.name}'");
        }
    }
}
