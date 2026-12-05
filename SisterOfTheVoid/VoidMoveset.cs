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

        // Under her heels. The fan as drawn stops dead on the line straight
        // beneath her, so anything a hair behind that line was missed
        // outright - where every vanilla down slash covers both sides (the
        // Wanderer's runs 1.75 behind her, the Reaper's 1.8). This is a
        // smaller allowance than either, and nothing is drawn for it.
        private static readonly Vector2[] Heel =
        {
            new Vector2(1.0f, -1.0f), new Vector2(0.95f, -2.05f), new Vector2(0.45f, -2.6f),
        };

        private static Vector2[] FanHitbox()
        {
            const int steps = 7;
            var pts = new Vector2[steps + 2 + Heel.Length];
            pts[0] = FanCentre + new Vector2(0.35f, 0.1f);      // a little behind her hand, so nothing slips past close in
            Heel.CopyTo(pts, 1);
            for (int i = 0; i <= steps; i++)
            {
                float a = Mathf.Lerp(FanFrom + 4f, FanTo, i / (float)steps) * Mathf.Deg2Rad;
                pts[i + 1 + Heel.Length] = FanCentre + new Vector2(Mathf.Cos(a), Mathf.Sin(a)) * FanRadius;
            }
            return pts;
        }

        private static HeroControllerConfig _config;
        private static tk2dSpriteAnimation _lib;
        private static HeroController _builtFor;
        private static GameObject _charge;

        public const string ChargeName = "Void Charge Slash";

        /// <summary>Whether the charged attack's first hit landed fed; its later hits follow it.</summary>
        public static bool ChargeWasFed;

        private static readonly HashSet<HealthManager> _chargeStruck = new HashSet<HealthManager>();

        /// <summary>The charged attack has been thrown: nothing has been struck by it yet.</summary>
        public static void ChargeStarted() => _chargeStruck.Clear();

        /// <summary>True the first time this throw reaches this enemy, false after.</summary>
        public static bool ChargeFirstStrike(HealthManager enemy) => _chargeStruck.Add(enemy);

        /// <summary>Is this damager part of the crest's charged attack?</summary>
        public static bool IsCharge(GameObject source) =>
            source != null && _charge != null && source.transform.IsChildOf(_charge.transform);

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
            HeroController.ConfigGroup own = null, donor = null, mine = null, reaper = null;
            foreach (HeroController.ConfigGroup g in groups)
            {
                if (g == null || g.Config == null) continue;
                if (_config != null && g.Config == _config) mine = g;
                if (g.Config.name == DonorGroup) donor = g;
                if (g.Config.name == "Reaper") reaper = g;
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
                _lib = BuildLibrary(donor.Config, reaper != null ? reaper.Config : null);
                _config = UnityEngine.Object.Instantiate(own.Config);
                _config.name = VoidCrest.CrestId;
                _config.hideFlags = HideFlags.HideAndDontSave;
                Set(typeof(HeroControllerConfig), _config, "downSlashType", HeroControllerConfig.DownSlashTypes.Slash);
                if (_lib != null)
                    Set(typeof(HeroControllerConfig), _config, "heroAnimOverrideLib", _lib);
                // A rhythm of its own. No vanilla crest swings on these: the
                // Hunter is 0.35 / 0.15 / 0.41, the Wanderer 0.25 / 0.10 /
                // 0.30. A whip is quicker to throw than a needle is to swing,
                // and quicker still to pull back.
                Set(typeof(HeroControllerConfig), _config, "attackDuration", Mathf.Max(0.1f, Plugin.SwingTime.Value));
                Set(typeof(HeroControllerConfig), _config, "attackRecoveryTime", Mathf.Max(0f, Plugin.SwingRecovery.Value));
                Set(typeof(HeroControllerConfig), _config, "attackCooldownTime", Mathf.Max(0.1f, Plugin.SwingCooldown.Value));
                Set(typeof(HeroControllerConfig), _config, "quickAttackCooldownTime", Mathf.Max(0.05f, Plugin.SwingCooldown.Value * 0.5f));
                Set(typeof(ToolCrest), VoidCrest.Instance, "heroConfig", _config);
            }

            Transform root = own.ActiveRoot != null ? own.ActiveRoot.transform : own.NormalSlashObject.transform.parent;
            bool rootWasActive = own.ActiveRoot != null && own.ActiveRoot.activeSelf;

            GameObject down = Clone(donor.DownSlashObject, root, DownSlashName);
            GameObject alt = Clone(donor.AltDownSlashObject ?? donor.DownSlashObject, root, DownSlashName + "Alt");

            // Her own side, up and wall slashes: the Hunter's, reshaped into
            // a whip's - longer and narrower.
            GameObject side = Reshape(own.NormalSlashObject, root, "Void Slash");
            GameObject sideAlt = Reshape(own.AlternateSlashObject, root, "Void SlashAlt");
            GameObject up = Reshape(own.UpSlashObject, root, "Void UpSlash");
            GameObject upAlt = own.AltUpSlashObject == own.UpSlashObject
                ? up : Reshape(own.AltUpSlashObject, root, "Void UpSlashAlt");
            GameObject wall = Reshape(own.WallSlashObject, root, "Void WallSlash");

            var group = new HeroController.ConfigGroup
            {
                Config = _config,
                ActiveRoot = own.ActiveRoot,
                NormalSlashObject = side,
                AlternateSlashObject = sideAlt,
                UpSlashObject = up,
                AltUpSlashObject = upAlt,
                DownSlashObject = down,
                AltDownSlashObject = alt,
                WallSlashObject = wall,
                DashStab = own.DashStab,
                DashStabAlt = own.DashStabAlt,
                ChargeSlash = BuildCharge(own.ChargeSlash) ?? own.ChargeSlash,
                TauntSlash = own.TauntSlash,
            };
            group.Setup();

            foreach (GameObject go in new[] { down, alt, side, sideAlt, up, upAlt, wall, own.DashStab, own.DashStabAlt })
            {
                if (go != null)
                    HitboxOutline.Attach(go);
            }
            VoidAttackWatch.Attach(own.DashStab, charge: false);
            VoidAttackWatch.Attach(own.DashStabAlt, charge: false);
            VoidAttackWatch.Attach(group.ChargeSlash, charge: true);
            VoidChargeReach.Attach(group.ChargeSlash);
            try
            {
                VoidDash.Build(hero, root, donor, reaper);
            }
            catch (Exception e)
            {
                Plugin.Log.LogError("VoidDash: " + e);
            }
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
        private static tk2dSpriteAnimation BuildLibrary(HeroControllerConfig donor, HeroControllerConfig reaper)
        {
            var clips = new List<tk2dSpriteAnimationClip>();
            foreach (string name in new[] { "DownSlash", "DownSlashAlt", VoidDash.DiveClip, VoidDash.RecoilClip })
            {
                tk2dSpriteAnimationClip c = donor.GetAnimationClip(name);
                if (c != null)
                    clips.Add(c);
            }
            // her poses for the sprint attack's rise are the Reaper's
            if (reaper != null && Plugin.VoidDashAttack.Value)
            {
                foreach (string name in new[] { VoidDash.AnticClip, VoidDash.RiseClip, "Dash Upper Recovery" })
                {
                    tk2dSpriteAnimationClip c = reaper.GetAnimationClip(name);
                    if (c != null)
                        clips.Add(c);
                }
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

        /// <summary>
        /// The crest's own charged slash: a copy of the Hunter's, so its
        /// damage and its shape can be the crest's without changing the
        /// Hunter's. The Hunter's is two damagers switched on one after the
        /// other by its animation, 1.4 needles each. Here whichever of the
        /// two reaches an enemy first is the hit - the other is turned away
        /// from that enemy by ChargeOnce - and the rest of the hits come as lag
        /// hits: the game's own way of splitting an attack's damage, a few
        /// more strikes played out on the enemy itself a moment apart
        /// whether or not it is still in reach. The Architect's charged
        /// drill (0.55 + 3 x 0.5) and the Silk charge (2.75 + 3 x 0.25) are
        /// built the same way.
        /// </summary>
        private static GameObject BuildCharge(GameObject source)
        {
            if (source == null)
                return null;
            if (_charge != null)
                return _charge;
            GameObject go = UnityEngine.Object.Instantiate(source, source.transform.parent);
            go.name = ChargeName;
            go.SetActive(false);

            float each = Mathf.Clamp(Plugin.ChargeHitDamage.Value, 0.05f, 5f);
            int extra = Mathf.Clamp(Plugin.ChargeHits.Value, 1, 8) - 1;
            float gap = Mathf.Clamp(Plugin.ChargeHitGap.Value, 0.03f, 1f);
            var lagField = AccessTools.Field(typeof(DamageEnemies), "lagHitOptions");
            var profileField = AccessTools.Field(typeof(DamageEnemies), "lagHitOptionsProfile");
            DamageEnemies[] damagers = go.GetComponentsInChildren<DamageEnemies>(includeInactive: true);
            foreach (DamageEnemies d in damagers)
            {
                d.nailDamageMultiplier = each;
                if (extra > 0 && lagField != null)
                {
                    profileField?.SetValue(d, null);
                    lagField.SetValue(d, new LagHitOptions
                    {
                        UseNailDamage = true,
                        NailDamageMultiplier = each,
                        DamageType = LagHitDamageType.Slash,
                        // the first of them comes one gap after the hit itself
                        StartDelay = 0f,
                        HitDelay = gap,
                        HitCount = extra,
                        MagnitudeMult = 0f,
                        HitsGiveSilk = false,
                    });
                }
            }
            Plugin.Log.LogInfo($"Void charged slash built: {damagers.Length} damager(s), " +
                               $"{extra + 1} x {each:0.###} needle.");
            _charge = go;
            return go;
        }

        /// <summary>
        /// A copy of one of the Hunter's slashes with a whip's proportions:
        /// further along the swing, narrower across it. Each slash is sized
        /// by a scale it resets itself to every swing (the Hunter's side
        /// slash is 0.9 long by 1 across), so that is what is changed; the
        /// tendrils follow, being drawn to the hitbox.
        /// </summary>
        private static GameObject Reshape(GameObject source, Transform parent, string name)
        {
            if (source == null)
                return null;
            GameObject go = UnityEngine.Object.Instantiate(source, parent);
            go.name = name;
            var attack = go.GetComponent<NailAttackBase>();
            var f = AccessTools.Field(typeof(NailAttackBase), "scale");
            if (attack != null && f != null)
            {
                Vector3 was = (Vector3)f.GetValue(attack);
                float along = Mathf.Max(0.1f, Plugin.SlashLength.Value), across = Mathf.Max(0.1f, Plugin.SlashWidth.Value);
                // the up slash swings along y, the others along x
                bool vertical = Mathf.Abs(was.y) < Mathf.Abs(was.x);
                Vector3 now = vertical
                    ? new Vector3(was.x * across, was.y * along, was.z)
                    : new Vector3(was.x * along, was.y * across, was.z);
                f.SetValue(attack, now);
                go.transform.localScale = now;
            }
            return go;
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
            {
                if (name == VoidMoveset.ChargeName)
                    VoidMoveset.ChargeStarted();
                Fire();
            }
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
