using System.Collections;
using BepInEx;
using BepInEx.Bootstrap;
using BepInEx.Configuration;
using BepInEx.Logging;
using HarmonyLib;
using UnityEngine;

namespace SisterOfTheVoid
{
    /// <summary>
    /// Sister of the Void - a Silksong expansion.
    ///
    /// Adds one crest, owned from the start, that wears the Void Hornet skin while
    /// it is equipped and leaves Hornet vanilla the rest of the time.
    /// </summary>
    [BepInPlugin(Guid, "Sister of the Void", "0.6.1")]
    [BepInDependency(StitchworkGuid, BepInDependency.DependencyFlags.SoftDependency)]
    public class Plugin : BaseUnityPlugin
    {
        public const string Guid = "com.faaris.sisterofthevoid";
        private const string StitchworkGuid = "Stitchwork";

        internal static ManualLogSource Log;
        internal static ConfigEntry<bool> UnlockAllSlots;
        internal static ConfigEntry<string> SkinPackId;

        internal static ConfigEntry<float> FedDamage;
        internal static ConfigEntry<float> FedMaskTime;
        internal static ConfigEntry<float> FedMaskTimeMultibinder;
        internal static ConfigEntry<float> FedReach;
        internal static ConfigEntry<float> FedHaste;
        internal static ConfigEntry<bool> HudFrame;
        internal static ConfigEntry<float> HudHaze;
        internal static ConfigEntry<float> HudMaskGlow;
        internal static ConfigEntry<float> FedDamageOther;
        internal static ConfigEntry<float> UnvoidedDamage;
        internal static ConfigEntry<bool> BindWard;
        internal static ConfigEntry<bool> VoidWard;
        internal static ConfigEntry<float> BindSlow;
        internal static ConfigEntry<string> DebugCommand;
        internal static ConfigEntry<bool> Act3Only;

        internal static ConfigEntry<bool> TendrilSwing;
        internal static ConfigEntry<float> TendrilReach;
        internal static ConfigEntry<float> TendrilFps;
        internal static ConfigEntry<float> TendrilThickness;
        internal static ConfigEntry<float> TendrilRoot;
        internal static ConfigEntry<bool> TendrilInFront;
        internal static ConfigEntry<bool> VoidDroplets;
        internal static ConfigEntry<bool> VoidPlunge;
        internal static ConfigEntry<float> PogoDrift;
        internal static ConfigEntry<float> ChargeReach;
        internal static ConfigEntry<float> ChargeWidth;
        internal static ConfigEntry<float> ChargeFps;
        internal static ConfigEntry<bool> CrestLife;
        internal static ConfigEntry<float> CrestLifeSway;
        internal static ConfigEntry<float> LashTime;
        internal static ConfigEntry<float> LashWrithe;
        internal static ConfigEntry<float> ChargeHitDamage;
        internal static ConfigEntry<int> ChargeHits;
        internal static ConfigEntry<float> ChargeHitGap;
        internal static ConfigEntry<bool> VoidDashAttack;
        internal static ConfigEntry<float> DashRise;
        internal static ConfigEntry<float> DashCarry;
        internal static ConfigEntry<float> DashFollowWindow;
        internal static ConfigEntry<float> SwingTime, SwingRecovery, SwingCooldown, SlashLength, SlashWidth;
        internal static ConfigEntry<float> DashRecoil;
        internal static ConfigEntry<float> DashRecoilLift;
        internal static ConfigEntry<BepInEx.Configuration.KeyboardShortcut> PracticeKey;
        internal static ConfigEntry<float> PogoBounceDrift;
        internal static ConfigEntry<float> TendrilFade;
        internal static ConfigEntry<bool> LogSlashes;
        internal static ConfigEntry<bool> ForceEquip;
        internal static ConfigEntry<bool> LiveConfig;
        internal static ConfigEntry<bool> Mute;
        internal static ConfigEntry<bool> ShowHitboxes;

        private const int SkinAttemptLimit = 15;

        private bool _skinBound;
        private int _skinAttempts;
        private bool _patched;

        private void Awake()
        {
            Log = Logger;

            UnlockAllSlots = Config.Bind(
                "Crest", "UnlockAllSlots", true,
                "Start with every socket on the crest usable. Turn this off to begin with " +
                "three (the centre silk skill and the middle blue and yellow) and " +
                "leave the other four locked, the way vanilla crests grow.");

            SkinPackId = Config.Bind(
                "Skin", "SkinPackId", "faaris/VoidSister",
                "Which Stitchwork pack the crest drives, as 'author/name' from the pack's " +
                "pack.json. Whether the skin follows the crest is set in skin.txt, beside the plugin.");

            FedMaskTime = Config.Bind(
                "Bind", "FedMaskTime", 2f,
                "Void-fed: a finished bind leaves void on every mask she has, and each is one " +
                "needle hit. This is how many seconds a mask's void holds before it lets go by " +
                "itself, counted from when the last one went (to a hit, a lost mask, or the clock).");
            FedMaskTimeMultibinder = Config.Bind(
                "Bind", "FedMaskTimeMultibinder", 2.7f,
                "The same with the Multibinder equipped: a third longer, as the game gives the " +
                "Beast and the Witch four where they had three.");
            FedDamage = Config.Bind(
                "Bind", "FedDamage", 0.25f,
                "Extra needle damage on a void-fed hit against a black-threaded enemy, " +
                "as a fraction. Beast rage and Barbed Wire are 0.25.");
            FedDamageOther = Config.Bind(
                "Bind", "FedDamageOther", 0.10f,
                "Extra needle damage on a void-fed hit against anything else, as a fraction.");
            UnvoidedDamage = Config.Bind(
                "Bind", "UnvoidedDamage", 0.90f,
                "Needle damage, when not void-fed, against an ordinary enemy that is not " +
                "black-threaded, as a multiplier. Bosses are not affected.");
            VoidWard = Config.Bind(
                "Bind", "VoidWard", true,
                "A black-threaded enemy's hits cost what they would un-threaded, instead " +
                "of the two masks void damage always does.");
            BindWard = Config.Bind(
                "Bind", "BindWard", true,
                "While she binds, a black-threaded enemy's hit takes no masks. It still breaks " +
                "the bind, as any hit does. Lost Lace and Lost Garmond are not held off.");
            FedReach = Config.Bind(
                "Bind", "FedReach", 0.10f,
                "Extra needle reach while void-fed, as a fraction.");
            FedHaste = Config.Bind(
                "Bind", "FedHaste", 0.12f,
                "How much faster the needle swings while void-fed, as a fraction.");
            HudFrame = Config.Bind(
                "Visuals", "HudFrame", true,
                "Draw the crest's own frame round the silk spool in the HUD, and the " +
                "void on the masks while void-fed. Off shows the plain frame.");
            CrestLife = Config.Bind(
                "Visuals", "CrestLife", true,
                "On the Crest screen, thin tendrils of void stand off the emblem and drift. " +
                "Off leaves the emblem still. Takes effect the next time the inventory is built.");
            CrestLifeSway = Config.Bind(
                "Visuals", "CrestLifeSway", 1f,
                new ConfigDescription(
                    "How much those tendrils move. 0 holds them still; 1 is as built.",
                    new AcceptableValueRange<float>(0f, 2f)));
            HudHaze = Config.Bind(
                "Visuals", "HudHaze", 0.7f,
                new ConfigDescription(
                    "How bright the soft haze behind the HUD's void is while void-fed. It is what lets " +
                    "black be seen on a dark screen; 0 removes it, 1 is as bright as it was in 0.5.2.",
                    new AcceptableValueRange<float>(0f, 1.5f)));
            HudMaskGlow = Config.Bind(
                "Visuals", "HudMaskGlow", 0.7f,
                new ConfigDescription(
                    "How strong the soft dark glow round each held mask is while void-fed. 0 removes it.",
                    new AcceptableValueRange<float>(0f, 1f)));
            BindSlow = Config.Bind(
                "Bind", "BindSlow", 0.25f,
                "How much longer than normal the bind takes, as a fraction.");
            DebugCommand = Config.Bind(
                "Debug", "Command", "",
                "Testing aid, read with LiveConfig on: 'silk' fills the spool, 'hurt N' takes " +
                "N masks, 'dummy' reports the nearest enemy. Runs once each time it changes.");
            Act3Only = Config.Bind(
                "Crest", "Act3Only", false,
                "Only hand the crest over once the world has turned - Act 3. Off by default " +
                "so it can be tested from the start of a save.");

            TendrilSwing = Config.Bind(
                "Swing", "TendrilSwing", true,
                "Attack with void tendrils in place of the needle's white slash. Turn " +
                "this off to keep the vanilla slash effects.");
            TendrilReach = Config.Bind(
                "Swing", "TendrilReach", 1.0f,
                "How far the main tendril lashes, as a multiple of the attack's real " +
                "reach. Only the look changes; the hitbox is the game's own.");
            TendrilFps = Config.Bind(
                "Swing", "TendrilFps", 30f,
                "Playback speed of the tendril animation, in frames per second. It has " +
                "eight frames; Hollow Knight plays it slower, but a needle swing is quick.");
            VoidPlunge = Config.Bind(
                "Swing", "VoidPlunge", true,
                "Give the crest its own down attack: Hornet holds her place and throws a " +
                "fan of tendrils down and forward on the side she faces. Turn this off to keep the " +
                "Hunter's diagonal dive. Takes effect on the next launch.");
            ChargeReach = Config.Bind(
                "Swing", "LongReach", 7.5f,
                "How far the charged attack's two tendrils reach, in world units, " +
                "for both the tendrils and the hitbox (the Hunter's charged slash reaches about 6). " +
                "0 leaves the hitbox as the Hunter's.");
            ChargeWidth = Config.Bind(
                "Swing", "LongReachHeight", 2.2f,
                "How tall the charged attack's hitbox is: from the ground to as high as the tendrils whip.");
            ChargeFps = Config.Bind(
                "Swing", "ChargeFps", 18f,
                "How many times a second the charged attack's two tendrils change shape. The game's " +
                "hand-drawn effects run at about this; 0 moves them every frame, which is smoother " +
                "and looks less like the rest of the game.");
            LashTime = Config.Bind(
                "Swing", "LashTime", 0.62f,
                "Seconds the charged attack's two tendrils are out, from the throw to drawn back in.");
            LashWrithe = Config.Bind(
                "Swing", "LashWrithe", 1f,
                new ConfigDescription(
                    "How much the charged attack's two tendrils move about while they are out. " +
                    "0 is two still lines; 1 is as built.",
                    new AcceptableValueRange<float>(0f, 2f)));
            ChargeHitDamage = Config.Bind(
                "Swing", "ChargeHitDamage", 0.762f,
                "Damage of each of the charged attack's hits, as a multiple of the needle's. " +
                "0.762 is 16 of a full needle's 21 (and 4, 7, 10, 13 on the way up).");
            ChargeHits = Config.Bind(
                "Swing", "ChargeHits", 3,
                "How many times the charged attack strikes whatever it catches. The first is the " +
                "tendrils landing; the rest follow on their own, as the Architect's charged drill and " +
                "the Silk charge do, so an enemy that is hit at all takes every one. Takes effect " +
                "on the next launch.");
            ChargeHitGap = Config.Bind(
                "Swing", "ChargeHitGap", 0.09f,
                "Seconds between those hits. Takes effect on the next launch.");
            VoidDashAttack = Config.Bind(
                "Swing", "VoidDashAttack", true,
                "Give the crest its own sprint attack: a rising slash that lifts Hornet a little, " +
                "and, on attacking again in the air after it, a dive back down. Turn this off to " +
                "keep the Hunter's lunge. Takes effect on the next launch.");
            DashRise = Config.Bind(
                "Swing", "DashRise", 0.5f,
                "How high the sprint attack lifts her, against the Reaper's rising slash at 1 " +
                "(which climbs about four and a half units).");
            DashCarry = Config.Bind(
                "Swing", "DashCarry", 40f,
                "The speed the sprint attack starts forward at. The Reaper's is 50.");
            SwingTime = Config.Bind(
                "Swing", "SwingTime", 0.31f,
                "How long one needle swing lasts, in seconds. The Hunter's is 0.35. Applies on next launch.");
            SwingRecovery = Config.Bind(
                "Swing", "SwingRecovery", 0.11f,
                "How long she is held after a swing before she can act. The Hunter's is 0.15. Applies on next launch.");
            SwingCooldown = Config.Bind(
                "Swing", "SwingCooldown", 0.36f,
                "The time from one swing to the next. The Hunter's is 0.41, the Wanderer's 0.30. Applies on next launch.");
            SlashLength = Config.Bind(
                "Swing", "SlashLength", 1.09f,
                "How far the side, up and wall slashes reach, against the Hunter's. Applies on next launch.");
            SlashWidth = Config.Bind(
                "Swing", "SlashWidth", 0.86f,
                "How wide those slashes are across the swing, against the Hunter's. Applies on next launch.");
            DashRecoil = Config.Bind(
                "Swing", "DashRecoil", 1f,
                "How hard the follow-up throws her back off the enemy before the dive, against " +
                "the Wanderer's 30. It is what keeps the dive from starting inside the enemy; " +
                "lower it and she dives from closer.");
            DashRecoilLift = Config.Bind(
                "Swing", "DashRecoilLift", 0.25f,
                "How much height that throw gives her, against the Wanderer's 20. Low, so the " +
                "dive that follows brings her back to the floor.");
            DashFollowWindow = Config.Bind(
                "Swing", "DashFollowWindow", 0.3f,
                "Seconds after the rising slash in which attacking again throws the dive. " +
                "An attack pressed during the rise is remembered too.");
            PogoDrift = Config.Bind(
                "Swing", "PogoDrift", 4.5f,
                "How fast the down attack glides Hornet the way she is facing as it is " +
                "thrown, when no direction is held. It fades in a fraction of a second; " +
                "4.5 carries her a little under a unit. 0 turns it off.");
            PogoBounceDrift = Config.Bind(
                "Swing", "PogoBounceDrift", 5f,
                "The same glide again when the down attack bounces her off something, so " +
                "left alone she cannot pogo on one spot indefinitely. 0 turns it off.");
            TendrilRoot = Config.Bind(
                "Swing", "TendrilRootHeight", 0f,
                "Nudges where the tendrils sprout up or down, in world units. They start " +
                "at Hornet's needle hand; raise or lower this if they sit wrong on a skin.");
            TendrilInFront = Config.Bind(
                "Swing", "TendrilInFront", true,
                "Draw the tendrils over Hornet rather than behind her.");
            TendrilThickness = Config.Bind(
                "Swing", "TendrilThickness", 1.7f,
                "How thick the tendrils are drawn for their length. 1 is the Pure " +
                "Vessel's own proportion, which is thin at Hornet's size.");
            VoidDroplets = Config.Bind(
                "Swing", "VoidDroplets", true,
                "Throw droplets of void off the swing and off whatever it hits, and let " +
                "them drift up off Hornet while she is in the Void.");
            TendrilFade = Config.Bind(
                "Swing", "TendrilFade", 0.07f,
                "Seconds a tendril takes to draw back and fade once it has played.");
            LogSlashes = Config.Bind(
                "Debug", "LogSlashes", false,
                "Log every attack the crest restyles - which object, where it points, " +
                "how far it reaches.");

            ForceEquip = Config.Bind(
                "Debug", "ForceEquip", false,
                "Put the crest on as soon as a save is loaded, without visiting a bench. " +
                "For testing.");
            LiveConfig = Config.Bind(
                "Debug", "LiveConfig", false,
                "Re-read this file and the tendril sheet once a second, so the swing can " +
                "be tuned with the game running. For testing.");

            ShowHitboxes = Config.Bind(
                "Debug", "ShowHitboxes", false,
                "Outline each of the crest's attack hitboxes in red while it is live. " +
                "For testing.");
            PracticeKey = Config.Bind(
                "Practice", "Key", new BepInEx.Configuration.KeyboardShortcut(KeyCode.F6),
                "Press in game to go to the practice room: a long flat hall with one enemy in it " +
                "(a Grand Reed) that does not move, fight back or die. Press again to be put back " +
                "in front of it. Leave by any exit, or quit to the menu, as usual.");
            Mute = Config.Bind(
                "Debug", "Mute", false,
                "Hold the game's master volume at zero, from before the first sound. " +
                "For testing with the game in the background.");
            if (Mute.Value)
            {
                AudioListener.volume = 0f;
                Log.LogInfo("Debug: audio muted.");
            }

            StartCoroutine(Tick());

            Log.LogInfo("Sister of the Void loaded.");
        }

        /// <summary>
        /// Runs the deferred bind heal and its HUD indicator.
        ///
        /// The plugin object outlives scene loads, so the timer keeps counting
        /// through a room transition. The heal is only *consumed* once there is
        /// a hero to give it to - during a transition there is not, and paying
        /// it out into nothing would lose it.
        /// </summary>
        private void Update()
        {
            // the game sets its own volumes as it boots and on every options
            // change; hold the master at zero through all of that
            if (Mute.Value && AudioListener.volume != 0f)
                AudioListener.volume = 0f;

            HeroController hero = HeroController.instance;
            try { if (PracticeKey.Value.IsDown()) PracticeRoom.Go(this); }
            catch (System.Exception e) { Log.LogError("Practice room: " + e); }
            VoidState.Tick(hero);
            BindProbe(hero);
            VoidParticles.Tick(hero);
            try { VoidHud.Tick(); }
            catch (System.Exception e) { if (!_hudFailed) { _hudFailed = true; Log.LogError("VoidHud: " + e); } }
        }

        private bool _hudFailed;

        private string _lastCommand = "";
        private bool _voidHitArmed, _probeBinding;
        private float _probeStart;

        /// <summary>
        /// Debug only: a one-mask void hit on her. Looked up by name, because the game's
        /// TakeDamage gained a parameter in 1.1, and a direct call compiled for one version
        /// fails on the other (and takes every method that holds it down too).
        /// </summary>
        private static void DebugVoidHit(HeroController hero)
        {
            var m = AccessTools.Method(typeof(HeroController), "TakeDamage");
            if (m == null) { Log.LogWarning("HeroController.TakeDamage not found."); return; }
            var ps = m.GetParameters();
            var args = new object[ps.Length];
            for (int i = 0; i < ps.Length; i++)
            {
                var t = ps[i].ParameterType;
                if (t == typeof(GameObject)) args[i] = hero.gameObject;
                else if (t == typeof(GlobalEnums.CollisionSide)) args[i] = GlobalEnums.CollisionSide.top;
                else if (t == typeof(int)) args[i] = 1;
                else if (t == typeof(GlobalEnums.HazardType)) args[i] = GlobalEnums.HazardType.ENEMY;
                else if (t == typeof(GlobalEnums.DamagePropertyFlags)) args[i] = GlobalEnums.DamagePropertyFlags.Void;
                else if (ps[i].HasDefaultValue) args[i] = ps[i].DefaultValue;
                else args[i] = t.IsValueType ? System.Activator.CreateInstance(t) : null;
            }
            m.Invoke(hero, args);
        }

        /// <summary>Debug only: time each bind, and land an armed void hit inside one.</summary>
        private void BindProbe(HeroController hero)
        {
            if (hero == null || !(LogSlashes.Value || _voidHitArmed))
                return;
            bool binding = hero.cState.isBinding;
            if (binding && !_probeBinding)
                _probeStart = Time.time;
            if (binding && _voidHitArmed && Time.time - _probeStart >= 0.5f)
            {
                _voidHitArmed = false;
                int hp = hero.playerData.health, silk = hero.playerData.silk;
                DebugVoidHit(hero);
                Log.LogInfo($"[probe] void hit mid-bind: hp {hp}->{hero.playerData.health} silk {silk}->{hero.playerData.silk} stillBinding={hero.cState.isBinding}");
            }
            if (!binding && _probeBinding)
                Log.LogInfo($"[probe] bind lasted {Time.time - _probeStart:0.00}s hp={hero.playerData.health} silk={hero.playerData.silk}");
            _probeBinding = binding;
        }

        /// <summary>Debug only: act on Debug/Command once each time it changes.</summary>
        private void RunDebugCommand(HeroController hero)
        {
            string cmd = (DebugCommand.Value ?? "").Trim();
            if (cmd == _lastCommand)
                return;
            _lastCommand = cmd;
            if (cmd.Length == 0 || hero == null)
                return;
            string[] parts = cmd.Split(' ');
            if (parts[0] == "silk")
            {
                hero.AddSilk(hero.playerData.CurrentSilkMax, heroEffect: false);
            }
            else if (parts[0] == "hurt")
            {
                int n = parts.Length > 1 && int.TryParse(parts[1], out int v) ? v : 1;
                hero.TakeHealth(Mathf.Min(n, hero.playerData.health - 1));
            }
            else if (parts[0] == "goto" && parts.Length > 2)
            {
                // goto <scene> <gate> - walk in through a gate, as the game would
                GameManager.instance.BeginSceneTransition(new GameManager.SceneLoadInfo
                {
                    SceneName = parts[1],
                    EntryGateName = parts[2],
                    PreventCameraFadeOut = false,
                    WaitForSceneTransitionCameraFade = true,
                    Visualization = GameManager.SceneLoadVisualizations.Default,
                    AlwaysUnloadUnusedAssets = true,
                });
                return;
            }
            else if (parts[0] == "tp" && parts.Length > 2
                     && float.TryParse(parts[1], System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out float tx)
                     && float.TryParse(parts[2], System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out float ty))
            {
                // tp <x> <y> - put her down somewhere in the room
                hero.transform.position = new Vector3(tx, ty, hero.transform.position.z);
            }
            else if (parts[0] == "wake" && parts.Length > 1)
            {
                // wake <object name> - switch on a named object in the room, and say what it draws
                string want = string.Join(" ", parts, 1, parts.Length - 1);
                foreach (GameObject go in Resources.FindObjectsOfTypeAll<GameObject>())
                {
                    if (go.name != want || !go.scene.IsValid()) continue;
                    go.SetActive(true);
                    var sbw = new System.Text.StringBuilder($"[wake] {go.name} at={go.transform.position} lossy={go.transform.lossyScale}");
                    foreach (tk2dSprite t in go.GetComponentsInChildren<tk2dSprite>(true))
                        sbw.Append($"\n  tk2d '{t.name}' coll='{t.Collection?.name}' sprite='{t.CurrentSprite?.name}' scale={t.scale} lossy={t.transform.lossyScale} bounds={t.GetBounds().size} texel={t.CurrentSprite?.texelSize}");
                    foreach (SpriteRenderer r in go.GetComponentsInChildren<SpriteRenderer>(true))
                        sbw.Append($"\n  sr '{r.name}' sprite='{r.sprite?.name}' tex='{r.sprite?.texture?.name}' rect={r.sprite?.rect} ppu={r.sprite?.pixelsPerUnit} lossy={r.transform.lossyScale}");
                    Log.LogInfo(sbw.ToString());
                }
            }
            else if ((parts[0] == "find" || parts[0] == "spawn") && parts.Length > 1)
            {
                // find <text> - loaded objects and prefabs whose name has it; spawn <text> - a copy of the first prefab, beside her
                string want = string.Join(" ", parts, 1, parts.Length - 1).ToLowerInvariant();
                var sbf2 = new System.Text.StringBuilder("[" + parts[0] + "] " + want);
                var seenNames = new System.Collections.Generic.HashSet<string>();
                foreach (GameObject go in Resources.FindObjectsOfTypeAll<GameObject>())
                {
                    if (go.name.ToLowerInvariant().IndexOf(want) < 0 || go.transform.parent != null) continue;
                    bool prefab = !go.scene.IsValid();
                    if (seenNames.Add(go.name + prefab)) sbf2.Append($"\n  {go.name} {(prefab ? "prefab" : "scene")} active={go.activeSelf}");
                    if (parts[0] == "spawn" && prefab)
                    {
                        GameObject made = Instantiate(go, hero.transform.position + new Vector3(hero.cState.facingRight ? 2.5f : -2.5f, 1.5f, 0f), Quaternion.identity);
                        made.SetActive(true);
                        sbf2.Append(" -> spawned");
                        break;
                    }
                }
                Log.LogInfo(sbf2.ToString());
            }
            else if (parts[0] == "voidhit" && parts.Length > 1 && parts[1] == "bind")
            {
                // armed: lands half a second into her next bind
                _voidHitArmed = true;
            }
            else if (parts[0] == "voidhit")
            {
                // a void attack on her, as a black-threaded enemy's would land
                DebugVoidHit(hero);
            }
            else if (parts[0] == "fsm" && parts.Length > 1)
            {
                // fsm <name> - states, actions and their float settings, for a hero FSM
                var sbf = new System.Text.StringBuilder("[fsm]");
                foreach (PlayMakerFSM f in hero.GetComponentsInChildren<PlayMakerFSM>(true))
                {
                    if (f.FsmName.IndexOf(parts[1], System.StringComparison.OrdinalIgnoreCase) < 0) continue;
                    sbf.Append($"\n== '{f.FsmName}' on '{f.gameObject.name}' active='{f.ActiveStateName}'");
                    foreach (HutongGames.PlayMaker.FsmState st in f.FsmStates)
                    {
                        sbf.Append($"\n  [{st.Name}]");
                        foreach (HutongGames.PlayMaker.FsmTransition tr in st.Transitions)
                            sbf.Append($" {tr.EventName}->{tr.ToState};");
                        foreach (HutongGames.PlayMaker.FsmStateAction act in st.Actions)
                        {
                            sbf.Append($"\n      {act.GetType().Name}");
                            foreach (System.Reflection.FieldInfo fi in act.GetType().GetFields())
                            {
                                object v = fi.GetValue(act);
                                if (v is HutongGames.PlayMaker.FsmFloat ff) sbf.Append($" {fi.Name}={(ff.UsesVariable ? "$" + ff.Name + ":" : "")}{ff.Value}");
                                else if (v is HutongGames.PlayMaker.FsmString fs) sbf.Append($" {fi.Name}='{fs.Value}'");
                                else if (v is HutongGames.PlayMaker.FsmEvent fe) sbf.Append($" {fi.Name}=>{fe.Name}");
                                else if (v is float fl) sbf.Append($" {fi.Name}={fl}");
                            }
                        }
                    }
                }
                Log.LogInfo(sbf.ToString());
            }
            else if (parts[0] == "god")
            {
                hero.playerData.isInvincible = !(parts.Length > 1 && parts[1] == "off");
            }
            else if (parts[0] == "summon")
            {
                // drop the nearest living enemy just in front of her
                HealthManager best = null; float bestD = float.MaxValue;
                foreach (HealthManager hm in FindObjectsByType<HealthManager>(FindObjectsSortMode.None))
                {
                    if (hm == null || hm.isDead || !hm.isActiveAndEnabled) continue;
                    float d = (hm.transform.position - hero.transform.position).sqrMagnitude;
                    if (d < bestD) { bestD = d; best = hm; }
                }
                if (best != null)
                {
                    float dist = parts.Length > 2 && float.TryParse(parts[2], out float pd) ? pd : 3f;
                    float fwd = hero.cState.facingRight ? dist : -dist;
                    best.transform.position = hero.transform.position + new Vector3(fwd, 0.2f, 0f);
                    var body = best.GetComponent<Rigidbody2D>();
                    if (body != null) body.linearVelocity = Vector2.zero;
                    Log.LogInfo($"[summon] {best.name} hp={best.hp}");
                }
            }
            else if (parts[0] == "enemies")
            {
                var sb2 = new System.Text.StringBuilder("[enemies]");
                foreach (HealthManager hm in FindObjectsByType<HealthManager>(FindObjectsSortMode.None))
                {
                    if (hm == null || hm.isDead) continue;
                    var bts = hm.GetComponent<BlackThreadState>();
                    Vector3 d = hm.transform.position - hero.transform.position;
                    sb2.Append($"\n  {hm.name} hp={hm.hp} at=({hm.transform.position.x:0.0},{hm.transform.position.y:0.0}) dist={d.magnitude:0.0} threaded={(bts != null && bts.IsVisiblyThreaded)} voided={VoidState.IsVoided(hm)}");
                }
                Log.LogInfo(sb2.ToString());
            }
            else if (parts[0] == "thread")
            {
                // black-thread every enemy that can be, and have each throw its void attack
                foreach (BlackThreadState b in UnityEngine.Object.FindObjectsOfType<BlackThreadState>())
                {
                    if (!b.IsVisiblyThreaded) b.BecomeThreadedNoSing();
                    HarmonyLib.AccessTools.Field(typeof(BlackThreadState), "queuedForceAttack")?.SetValue(b, true);
                }
            }
            else if (parts[0] == "practice")
            {
                PracticeRoom.Go(this);
            }
            else if (parts[0] == "charge")
            {
                // throw the charged attack without the hold: the bridge cannot hold a button
                foreach (PlayMakerFSM f in hero.GetComponents<PlayMakerFSM>())
                    if (f.FsmName == "Nail Arts") f.SetState("Get Charge Slash");
            }
            else if (parts[0] == "fed")
            {
                VoidState.Feed(hero, parts.Length > 1 ? int.Parse(parts[1]) : 0);
            }
            else if (parts[0] == "hud")
            {
                // the HUD's objects around the spool frame, to a given depth
                var frame = UnityEngine.Object.FindObjectOfType<BindOrbHudFrame>(true);
                var sb = new System.Text.StringBuilder("[hud]");
                if (frame != null)
                {
                    Transform top = frame.transform;
                    int up = parts.Length > 1 ? int.Parse(parts[1]) : 2;
                    for (int i = 0; i < up && top.parent != null; i++) top = top.parent;
                    int depth = parts.Length > 2 ? int.Parse(parts[2]) : 3;
                    DumpHud(sb, top, 0, depth);
                }
                Log.LogInfo(sb.ToString());
            }
            else if (parts[0] == "tree")
            {
                // every object under the hero whose name contains the word given
                string word = parts.Length > 1 ? parts[1].ToLowerInvariant() : "bind";
                var sb = new System.Text.StringBuilder("[tree] " + word);
                foreach (Transform t in hero.GetComponentsInChildren<Transform>(true))
                {
                    string path = t.name;
                    for (Transform p = t.parent; p != null && p != hero.transform; p = p.parent)
                        path = p.name + "/" + path;
                    if (!path.ToLowerInvariant().Contains(word))
                        continue;
                    sb.Append("\n  " + path + " active=" + t.gameObject.activeInHierarchy + " :");
                    foreach (Component c in t.GetComponents<Component>())
                    {
                        if (c == null || c is Transform) continue;
                        sb.Append(" " + c.GetType().Name);
                        if (c is Renderer r && r.sharedMaterial != null)
                            sb.Append("[" + r.sharedMaterial.shader.name + "]");
                    }
                }
                Log.LogInfo(sb.ToString());
            }
            Log.LogInfo($"Debug command '{cmd}': hp={hero.playerData.health}/{hero.playerData.CurrentMaxHealth} " +
                        $"silk={hero.playerData.silk}/{hero.playerData.CurrentSilkMax} fed={VoidState.FedHits}");
        }

        private static void DumpHud(System.Text.StringBuilder sb, Transform t, int level, int depth)
        {
            sb.Append("\n" + new string(' ', level * 2) + t.name + (t.gameObject.activeInHierarchy ? "" : " (off)")
                      + $" lp={t.localPosition} ls={t.localScale} wp={t.position} layer={t.gameObject.layer}:");
            foreach (Component c in t.GetComponents<Component>())
            {
                if (c == null || c is Transform) continue;
                sb.Append(" " + c.GetType().Name);
                if (c is PlayMakerFSM f) sb.Append("<" + f.FsmName + ">");
                if (c is Renderer r) sb.Append($"[{r.sortingLayerName}/{r.sortingOrder} {(r.sharedMaterial ? r.sharedMaterial.shader.name : "-")}]");
                if (c is tk2dSprite sp && sp.CurrentSprite != null) sb.Append("{" + sp.CurrentSprite.name + "}");
            }
            if (level >= depth) return;
            foreach (Transform c in t) DumpHud(sb, c, level + 1, depth);
        }

        /// <summary>
        /// Everything here is idempotent and cheap, and each piece needs a different
        /// part of the game to exist first - the crest list arrives with the tool
        /// manager, the save data only once a hero is in the world - so rather than
        /// hunt for a hook per piece, retry them all on a slow timer.
        ///
        /// Order matters. See Strings for why nothing may touch Language until the
        /// game is demonstrably up, and why the Harmony patches wait too.
        /// </summary>
        private IEnumerator Tick()
        {
            var wait = new WaitForSeconds(1f);
            while (true)
            {
                if (VoidCrest.Instance == null)
                    VoidCrest.Register(CrestList.Current);

                if (!_skinBound && Chainloader.PluginInfos.ContainsKey(StitchworkGuid))
                {
                    bool withCrest = SkinChoice.OnlyWithCrest(Info.Location);
                    if (withCrest ? SkinGate.Apply(SkinPackId.Value) : SkinGate.Release(SkinPackId.Value))
                    {
                        _skinBound = true;
                    }
                    else if (++_skinAttempts >= SkinAttemptLimit)
                    {
                        _skinBound = true;   // stop trying, but say why
                        if (withCrest)
                            Log.LogWarning(
                                $"Stitchwork has no pack '{SkinPackId.Value}', so the skin is not bound to the crest. " +
                                $"Packs it did find: [{SkinGate.KnownPacks()}]. Set SkinPackId in the config to one of those.");
                    }
                }

                // A live hero means the game is well past its own first use of
                // Language, which is the only safe point to add keys to it.
                if (VoidCrest.Instance != null
                    && HeroController.instance != null
                    && HeroController.instance.playerData != null)
                {
                    if (!_patched)
                    {
                        _patched = true;
                        new Harmony(Guid).PatchAll();
                        Log.LogInfo("Void mechanics patched in.");
                    }

                    if (LogSlashes.Value)
                        DebugDump.Movesets(HeroController.instance);

                    VoidMoveset.Ensure(HeroController.instance);

                    if (!Strings.IsApplied)
                        Strings.Apply();

                    if (!Act3Only.Value || HeroController.instance.playerData.blackThreadWorld)
                        VoidCrest.EnsureUnlocked();

                    if (ForceEquip.Value && !Patched.CrestEquipped
                        && VoidCrest.Instance.SaveData.IsUnlocked)
                    {
                        ToolItemManager.SetEquippedCrest(VoidCrest.CrestId);
                        Log.LogInfo("Debug: crest force-equipped.");
                    }
                }

                if (LiveConfig.Value)
                {
                    Config.Reload();
                    VoidFx.ReloadIfChanged();
                    RunDebugCommand(HeroController.instance);
                }

                yield return wait;
            }
        }
    }

    /// <summary>
    /// Reaches the game's Master Crest List. ToolItemManager keeps it in a private
    /// field and only exposes the crests as a copied List, which is no good for
    /// adding one - but the manager is a singleton, so read the field directly.
    /// </summary>
    internal static class CrestList
    {
        public static ToolCrestList Current
        {
            get
            {
                ToolItemManager manager = ManagerSingleton<ToolItemManager>.Instance;
                if (manager == null)
                    return null;
                return AccessTools.Field(typeof(ToolItemManager), "crestList")
                    ?.GetValue(manager) as ToolCrestList;
            }
        }
    }
}
