using System;
using System.Collections.Generic;
using HarmonyLib;
using UnityEngine;

namespace SisterOfTheVoid
{
    /// <summary>
    /// The crest's own down attack.
    ///
    /// Every crest in the game pogos differently - the Hunter dives on a
    /// diagonal, the Reaper carves a wide arc, the Wanderer flicks a short
    /// slash under itself. This one holds its place and throws a fan of
    /// tendrils over a third of a circle on the side Hornet is facing, from
    /// straight beneath her round to level in front: short, but it covers
    /// the whole corner she is falling into.
    ///
    /// The game picks a moveset by matching the crest's HeroControllerConfig
    /// against a list of "config groups" on the hero, each naming the slash
    /// objects to use. So the crest gets a config of its own (the Hunter's,
    /// with the down attack switched from a dive to a slash) and a group of
    /// its own (the Hunter's slashes, plus a new down slash). The down slash
    /// is built from the Wanderer's - the one vanilla down attack that is a
    /// plain slash - with its hitbox redrawn as that sector.
    /// </summary>
    internal static class VoidMoveset
    {
        private const string DonorGroup = "Wanderer";

        public const string DownSlashName = "Void DownSlash";

        // The fan, as angles in Hornet's own space, where she faces 180
        // degrees: from straight beneath her (270) round to a little above
        // level in front (150). A third of a circle.
        public const float FanFrom = 270f, FanTo = 150f;

        // And how far it reaches. Short: the Hunter's side slash goes 3.6,
        // and a pogo that catches everything within a long arm's length
        // makes platforming trivial.
        private const float FanRadius = 2.4f;
        private static readonly Vector2 FanCentre = new Vector2(-0.1f, -0.35f);

        private static Vector2[] FanHitbox()
        {
            const int steps = 7;
            var pts = new Vector2[steps + 2];
            pts[0] = FanCentre + new Vector2(0.35f, 0.1f);      // a little behind her hand, so nothing slips past close in
            for (int i = 0; i <= steps; i++)
            {
                float a = Mathf.Lerp(FanFrom + 4f, FanTo, i / (float)steps) * Mathf.Deg2Rad;
                pts[i + 1] = FanCentre + new Vector2(Mathf.Cos(a), Mathf.Sin(a)) * FanRadius;
            }
            return pts;
        }

        private static HeroControllerConfig _config;
        private static tk2dSpriteAnimation _lib;
        private static HeroController _builtFor;

        public static void Ensure(HeroController hero)
        {
            if (hero == null || _builtFor == hero || VoidCrest.Instance == null)
                return;
            if (!Plugin.VoidPlunge.Value)
                return;
            try
            {
                Build(hero);
            }
            catch (Exception e)
            {
                Plugin.Log.LogError("VoidMoveset: " + e);
            }
            _builtFor = hero;    // one attempt per hero, pass or fail
        }

        private static void Build(HeroController hero)
        {
            var configsField = AccessTools.Field(typeof(HeroController), "configs");
            var groups = configsField?.GetValue(hero) as HeroController.ConfigGroup[];
            if (groups == null)
                return;

            HeroControllerConfig baseConfig = _config != null
                ? null
                : VoidCrest.Instance.HeroConfig;
            HeroController.ConfigGroup own = null, donor = null, mine = null;
            foreach (HeroController.ConfigGroup g in groups)
            {
                if (g == null || g.Config == null) continue;
                if (_config != null && g.Config == _config) mine = g;
                if (g.Config.name == DonorGroup) donor = g;
            }
            if (mine != null)
                return;      // this hero already has the group

            // The Hunter crest names no config of its own: the hero falls back
            // to the first group for it, so that is the one to build on.
            if (_config == null && baseConfig != null)
            {
                foreach (HeroController.ConfigGroup g in groups)
                    if (g != null && g.Config == baseConfig) own = g;
            }
            else if (_config != null)
            {
                foreach (HeroController.ConfigGroup g in groups)
                    if (g != null && g.Config != null && g.Config.name == _baseName) own = g;
            }
            if (own == null && groups.Length > 0)
                own = groups[0];
            if (own == null || donor == null || donor.DownSlashObject == null)
            {
                Plugin.Log.LogWarning("Could not find the movesets to build the void down attack from; it stays the Hunter's.");
                return;
            }

            if (_config == null)
            {
                _baseName = own.Config.name;
                _lib = BuildLibrary(donor.Config);
                _config = UnityEngine.Object.Instantiate(own.Config);
                _config.name = VoidCrest.CrestId;
                _config.hideFlags = HideFlags.HideAndDontSave;
                Set(typeof(HeroControllerConfig), _config, "downSlashType", HeroControllerConfig.DownSlashTypes.Slash);
                if (_lib != null)
                    Set(typeof(HeroControllerConfig), _config, "heroAnimOverrideLib", _lib);
                Set(typeof(ToolCrest), VoidCrest.Instance, "heroConfig", _config);
            }

            Transform root = own.ActiveRoot != null ? own.ActiveRoot.transform : own.NormalSlashObject.transform.parent;
            bool rootWasActive = own.ActiveRoot != null && own.ActiveRoot.activeSelf;

            GameObject down = Clone(donor.DownSlashObject, root, DownSlashName);
            GameObject alt = Clone(donor.AltDownSlashObject ?? donor.DownSlashObject, root, DownSlashName + "Alt");

            var group = new HeroController.ConfigGroup
            {
                Config = _config,
                ActiveRoot = own.ActiveRoot,
                NormalSlashObject = own.NormalSlashObject,
                AlternateSlashObject = own.AlternateSlashObject,
                UpSlashObject = own.UpSlashObject,
                AltUpSlashObject = own.AltUpSlashObject,
                DownSlashObject = down,
                AltDownSlashObject = alt,
                WallSlashObject = own.WallSlashObject,
                DashStab = own.DashStab,
                DashStabAlt = own.DashStabAlt,
                ChargeSlash = own.ChargeSlash,
                TauntSlash = own.TauntSlash,
            };
            group.Setup();

            foreach (GameObject go in new[] { down, alt, own.NormalSlashObject, own.AlternateSlashObject,
                         own.UpSlashObject, own.AltUpSlashObject, own.WallSlashObject, own.DashStab, own.DashStabAlt })
            {
                if (go != null)
                    HitboxOutline.Attach(go);
            }
            VoidAttackWatch.Attach(own.DashStab, charge: false);
            VoidAttackWatch.Attach(own.DashStabAlt, charge: false);
            VoidAttackWatch.Attach(own.ChargeSlash, charge: true);
            VoidChargeReach.Attach(own.ChargeSlash);
            // Setup switches the group's root off, expecting to be run before
            // any crest is live; this one shares the Hunter's root.
            if (own.ActiveRoot != null)
                own.ActiveRoot.SetActive(rootWasActive);

            var grown = new List<HeroController.ConfigGroup>(groups) { group };
            configsField.SetValue(hero, grown.ToArray());

            if (Patched.CrestEquipped)
            {
                Set(typeof(HeroController), hero, "crestConfig", _config);
                AccessTools.Method(typeof(HeroController), "UpdateConfig")?.Invoke(hero, null);
            }
            Plugin.Log.LogInfo("Void down attack built.");
        }

        private static string _baseName;

        /// <summary>
        /// Hornet's own pose for it. A crest's animation library only has to
        /// hold the clips it changes - anything missing falls through to the
        /// shared one - so this holds exactly the two the down slash plays.
        /// </summary>
        private static tk2dSpriteAnimation BuildLibrary(HeroControllerConfig donor)
        {
            var clips = new List<tk2dSpriteAnimationClip>();
            foreach (string name in new[] { "DownSlash", "DownSlashAlt" })
            {
                tk2dSpriteAnimationClip c = donor.GetAnimationClip(name);
                if (c != null)
                    clips.Add(c);
            }
            if (clips.Count == 0)
                return null;
            var go = new GameObject("SisterOfTheVoid Anim");
            UnityEngine.Object.DontDestroyOnLoad(go);
            go.hideFlags = HideFlags.HideAndDontSave;
            var lib = go.AddComponent<tk2dSpriteAnimation>();
            lib.clips = clips.ToArray();
            return lib;
        }

        private static GameObject Clone(GameObject source, Transform parent, string name)
        {
            GameObject go = UnityEngine.Object.Instantiate(source, parent);
            go.name = name;
            // Neither copy is mirrored, unlike the Wanderer's pair: the fan
            // is on the side she faces both times, only the order it opens
            // in alternates.
            go.transform.localPosition = Vector3.zero;
            go.transform.localScale = Vector3.one;

            var attack = go.GetComponent<NailAttackBase>();
            if (attack != null)
            {
                // OnSlashStarting resets the transform to this every swing
                Set(typeof(NailAttackBase), attack, "scale", Vector3.one);
                Set(typeof(NailAttackBase), attack, "overrideLongNeedleScale", false);
            }
            Vector2[] shape = FanHitbox();
            foreach (PolygonCollider2D poly in go.GetComponentsInChildren<PolygonCollider2D>(true))
            {
                poly.offset = Vector2.zero;
                poly.points = shape;
                if (poly.transform != go.transform)
                {
                    poly.transform.localPosition = Vector3.zero;
                    poly.transform.localScale = Vector3.one;
                    poly.transform.localRotation = Quaternion.identity;
                }
            }
            return go;
        }

        private static void Set(Type type, object target, string field, object value)
        {
            var f = AccessTools.Field(type, field);
            if (f == null)
                Plugin.Log.LogWarning($"{type.Name}.{field} not found - game update?");
            else
                f.SetValue(target, value);
        }
    }

    /// <summary>
    /// Sits on an attack object the hero's state machine drives directly and
    /// reports when it fires - by the object being switched on, or by its
    /// renderer being, whichever that attack does.
    /// </summary>
    internal sealed class VoidAttackWatch : MonoBehaviour
    {
        public bool Charge;

        private Renderer _renderer;
        private VoidSlashCloak _cloak;
        private bool _wasDrawing;
        private float _lastFired = -10f;

        public static void Attach(GameObject go, bool charge)
        {
            if (go == null || go.GetComponent<VoidAttackWatch>() != null)
                return;
            go.AddComponent<VoidAttackWatch>().Charge = charge;
        }

        /// <summary>Something else already threw the tendrils for this swing.</summary>
        public void Handled() => _lastFired = Time.time;

        private void Awake()
        {
            _renderer = GetComponent<Renderer>();
            _cloak = GetComponent<VoidSlashCloak>() ?? gameObject.AddComponent<VoidSlashCloak>();
        }

        private void OnEnable()
        {
            _wasDrawing = false;
            if (Charge)
                Fire();
        }

        private void LateUpdate()
        {
            bool drawing = _renderer != null && _renderer.enabled;
            if (drawing && !_wasDrawing && !Charge)
                Fire();
            _wasDrawing = drawing;
        }

        private void Fire()
        {
            if (!(Patched.CrestEquipped && Plugin.TendrilSwing.Value && VoidFx.Ready))
            {
                _cloak.Release();
                return;
            }
            _cloak.Hide();
            if (Time.time - _lastFired < 0.12f)
                return;
            _lastFired = Time.time;
            try
            {
                VoidFx.OnWatched(gameObject, Charge);
            }
            catch (Exception e)
            {
                Plugin.Log.LogError("VoidAttackWatch: " + e);
            }
        }
    }
}
