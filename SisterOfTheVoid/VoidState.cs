using System.Collections.Generic;
using GlobalEnums;
using UnityEngine;

namespace SisterOfTheVoid
{
    /// <summary>
    /// The crest's rules. It is a crest for fighting the void, and every
    /// rule leans that way.
    ///
    /// Sister to it: void does not burn her. A black-threaded enemy's
    /// attacks cost her what they would have cost un-threaded, not the two
    /// masks the void makes of every hit.
    ///
    /// A needle turned on the void: against anything that is not
    /// black-threaded her needle is a little dull. (Bosses and other things
    /// the thread cannot take are left alone for now.)
    ///
    /// Void-fed: a finished bind leaves void on every mask she has, and
    /// each mask's void is one hit. A needle hit that lands spends one; so
    /// does every mask she loses; and left alone the void lets go of one mask
    /// every couple of seconds, counted from when the last one went. So
    /// the masks in the HUD are the count, and the one that is letting go
    /// is the clock. Fed, she strikes harder (a little over a plain needle
    /// against ordinary things, a good deal over against the void), swings
    /// a little faster and reaches a little further.
    ///
    /// Bound against the void: her bind heals as any crest's does but
    /// takes a little longer, and while it lasts a black-threaded enemy's
    /// hit costs her no masks - it only breaks the bind, as any hit would.
    ///
    /// Everything here is plain state; the game-side wiring is in Patches.cs.
    /// </summary>
    internal static class VoidState
    {
        // ---- void-fed ------------------------------------------------------

        /// <summary>Charged hits left: the masks that still hold void.</summary>
        public static int FedHits { get; private set; }

        private static int _fedFrom = 1;        // how many the bind gave
        private static float _lapseAt;          // when the next mask lets go by itself
        private static float _settleUntil;      // the bind's heal may land a moment after it ends
        private static int _masksSeen;          // her masks last frame, to see one go

        public static bool Fed => FedHits > 0 && Patched.CrestEquipped;

        /// <summary>How much of the charge is left, 0..1.</summary>
        public static float FedLeft => !Fed ? 0f : Mathf.Clamp01(FedHits / (float)Mathf.Max(1, _fedFrom));

        /// <summary>How long the outermost mask's void has left before it lets go, 0..1.</summary>
        public static float LapseLeft => !Fed ? 0f : Mathf.Clamp01((_lapseAt - Time.time) / MaskTime);

        /// <summary>
        /// Seconds a mask's void holds once it is the next to go. Longer
        /// with the Multibinder, in the measure the game gives the Beast and
        /// the Witch for it: four where there were three.
        /// </summary>
        private static float MaskTime
        {
            get
            {
                bool multi = GlobalSettings.Gameplay.MultibindTool != null && GlobalSettings.Gameplay.MultibindTool.IsEquipped;
                return Mathf.Max(0.3f, multi ? Plugin.FedMaskTimeMultibinder.Value : Plugin.FedMaskTime.Value);
            }
        }

        public static float RangeMultiplier => Fed ? 1f + Mathf.Max(0f, Plugin.FedReach.Value) : 1f;
        public static float HasteMultiplier => Fed ? 1f + Mathf.Max(0f, Plugin.FedHaste.Value) : 1f;

        /// <summary>Needle damage against this enemy, as a multiplier.</summary>
        public static float DamageMultiplier(HealthManager enemy) => DamageMultiplier(enemy, Fed);

        /// <summary>The same, for a hit that was thrown fed or unfed whatever she is now.</summary>
        public static float DamageMultiplier(HealthManager enemy, bool fed)
        {
            var thread = enemy != null ? enemy.GetComponent<BlackThreadState>() : null;
            if (thread != null && thread.IsVisiblyThreaded)                       // the void
                return fed ? 1f + Mathf.Max(0f, Plugin.FedDamage.Value) : 1f;
            if (thread != null)                                                   // could be threaded, is not
                return fed ? 1f + Plugin.FedDamageOther.Value : Mathf.Clamp(Plugin.UnvoidedDamage.Value, 0.1f, 1f);
            return fed ? 1f + Mathf.Max(0f, Plugin.FedDamageOther.Value) : 1f;    // bosses and the like
        }

        private static float _lastSpend = -10f;

        /// <summary>The bind has fed her: void on so many masks (0 = every one she has).</summary>
        public static void Feed(HeroController hero, int hits = 0)
        {
            int masks = hero != null && hero.playerData != null ? hero.playerData.health : 0;
            FedHits = Mathf.Max(0, hits > 0 ? hits : masks);
            _fedFrom = Mathf.Max(1, FedHits);
            // the first has a little longer: she is still coming out of the bind
            _lapseAt = Time.time + MaskTime + 0.4f;
            _settleUntil = hits > 0 ? 0f : Time.time + 1f;
            _masksSeen = masks;
            if (FedHits > 0)
                VoidParticles.EnterBurst(hero);
            if (Plugin.LogSlashes.Value)
                Plugin.Log.LogInfo($"[fed] bind: {FedHits} masks hold void, {MaskTime:0.00}s each");
        }

        /// <summary>
        /// A charged hit has landed. One swing through a crowd, or a charged
        /// slash that strikes twice, is still one hit spent.
        /// </summary>
        public static void Spend()
        {
            if (FedHits <= 0 || Time.time - _lastSpend < 0.1f)
                return;
            _lastSpend = Time.time;
            Let(1);
        }

        /// <summary>So many masks let go, and the clock starts again for the next.</summary>
        private static void Let(int masks)
        {
            FedHits = Mathf.Max(0, FedHits - masks);
            _lapseAt = Time.time + MaskTime;
            _settleUntil = 0f;
        }

        /// <summary>Called every frame.</summary>
        public static void Tick(HeroController hero)
        {
            if (hero == null || hero.playerData == null || !Patched.CrestEquipped || hero.cState.dead)
                FedHits = 0;
            else if (FedHits > 0)
            {
                int masks = hero.playerData.health;
                int lost = Mathf.Max(0, _masksSeen - masks);
                _masksSeen = masks;
                if (Time.time < _settleUntil && masks > FedHits)
                {
                    // the heal landed after the bind ended: those masks are fed too
                    FedHits = masks;
                    _fedFrom = Mathf.Max(_fedFrom, masks);
                }
                else if (lost > 0 || masks < FedHits)
                {
                    // every mask she loses costs a hit, whichever mask it was;
                    // and there is never more void than there are masks to hold it
                    int now = Mathf.Min(FedHits - lost, masks);
                    if (Plugin.LogSlashes.Value)
                        Plugin.Log.LogInfo($"[fed] hurt: {FedHits} -> {Mathf.Max(0, now)} ({masks} masks)");
                    Let(FedHits - now);
                }
                else if (Time.time >= _lapseAt)
                {
                    if (Plugin.LogSlashes.Value)
                        Plugin.Log.LogInfo($"[fed] lapse: {FedHits} -> {FedHits - 1}");
                    Let(1);
                }
            }

            TintBindSilk(hero);
            SlowBind(hero);
        }

        // The bind is timed by its state machine: on entering the charge it
        // stores "now + Bind Time" in "Bind Time Limit" and waits for the
        // clock to pass it. Bind Time itself is rewritten on every bind
        // (and cut down by the quick-bind tools), so the deadline is what
        // is pushed back, in proportion - each time a fresh one appears.
        private static HutongGames.PlayMaker.FsmFloat _bindLimit;
        private static HeroController _bindOwner;
        private static float _limitSeen;

        private static void SlowBind(HeroController hero)
        {
            if (hero == null)
                return;
            if (_bindOwner != hero)
            {
                _bindOwner = hero;
                _bindLimit = null;
                foreach (PlayMakerFSM fsm in hero.GetComponents<PlayMakerFSM>())
                    if (fsm.FsmName == "Bind")
                        _bindLimit = fsm.FsmVariables.FindFsmFloat("Bind Time Limit");
                _limitSeen = _bindLimit != null ? _bindLimit.Value : 0f;
            }
            if (_bindLimit == null)
                return;
            float limit = _bindLimit.Value;
            if (Mathf.Approximately(limit, _limitSeen))
                return;
            float left = limit - Time.time;
            float slow = Mathf.Max(0f, Plugin.BindSlow.Value);
            if (Patched.CrestEquipped && hero.cState.isBinding && left > 0f && slow > 0f)
            {
                limit += left * slow;
                _bindLimit.Value = limit;
            }
            _limitSeen = limit;
        }

        // The bind's own dressing, under "Bind Effects" on the hero. The
        // silk she winds round herself and the flash as the heal lands are
        // tk2d sprites on a plain sprite shader, so tinting turns them to
        // void. The glints (Pt ...) are additive particles, which cannot be
        // drawn dark at all: those are hidden, and VoidParticles throws
        // void in their place.
        private static readonly Color VoidSilk = new Color(0.04f, 0.04f, 0.07f, 1f);
        private static readonly string[] TintNames = { "Bind Silk", "Heal Anim" };
        private static readonly string[] HideNames = { "Pt Charge", "Pt Heal", "Pt Heal Small" };
        private static HeroController _silkOwner;
        private static readonly List<tk2dSprite> _tint = new List<tk2dSprite>();
        private static readonly List<Renderer> _hide = new List<Renderer>();
        private static bool _silkTinted;
        private static bool _wasBinding;

        private static void TintBindSilk(HeroController hero)
        {
            if (hero == null)
                return;
            if (_silkOwner != hero)
            {
                _silkOwner = hero;
                _tint.Clear();
                _hide.Clear();
                Transform root = hero.transform.Find("Bind Effects");
                if (root != null)
                {
                    foreach (string n in TintNames)
                    {
                        Transform t = root.Find(n);
                        var sprite = t != null ? t.GetComponent<tk2dSprite>() : null;
                        if (sprite != null)
                            _tint.Add(sprite);
                    }
                    foreach (string n in HideNames)
                    {
                        Transform t = root.Find(n);
                        var r = t != null ? t.GetComponent<Renderer>() : null;
                        if (r != null)
                            _hide.Add(r);
                    }
                }
                _silkTinted = false;
            }
            bool want = Patched.CrestEquipped;
            if (want)
            {
                // every frame: the animation may recolour it
                foreach (tk2dSprite sprite in _tint)
                    if (sprite != null && sprite.color != VoidSilk)
                        sprite.color = VoidSilk;
                foreach (Renderer r in _hide)
                    if (r != null)
                        r.forceRenderingOff = true;
                _silkTinted = true;
            }
            else if (_silkTinted)
            {
                foreach (tk2dSprite sprite in _tint)
                    if (sprite != null)
                        sprite.color = Color.white;
                foreach (Renderer r in _hide)
                    if (r != null)
                        r.forceRenderingOff = false;
                _silkTinted = false;
            }

            bool binding = want && hero.cState.isBinding;
            if (binding)
                VoidParticles.BindWind(hero, starting: !_wasBinding);
            _wasBinding = binding;
        }

        // ---- the void, and what is made of it ------------------------------

        /// <summary>
        /// Lost Lace and Lost Garmond: nothing has been laid over them, they
        /// are void, and every attack they have is. A bind does not hold
        /// those off. Told by name, the fighter's or anything it throws -
        /// "Lost Lace Ground Tendril", "lace_circle_slash", "Garmond Fighter".
        /// </summary>
        public static bool BornOfVoid(GameObject source)
        {
            for (Transform t = source != null ? source.transform : null; t != null; t = t.parent)
            {
                string n = t.name;
                if (n.IndexOf("lace", System.StringComparison.OrdinalIgnoreCase) >= 0
                    || n.IndexOf("garmond", System.StringComparison.OrdinalIgnoreCase) >= 0)
                    return true;
            }
            return false;
        }

        /// <summary>Black-threaded: the enemies whose attacks are void.</summary>
        public static bool IsVoided(HealthManager enemy)
        {
            if (enemy == null)
                return false;
            var threaded = enemy.GetComponent<BlackThreadState>();
            return threaded != null && threaded.IsVisiblyThreaded;
        }

        public static void Reset()
        {
            FedHits = 0;
        }

        /// <summary>The bind has taken: the void she wound round herself spatters off, and she is fed.</summary>
        public static void OnBindCompleted(HeroController hero)
        {
            if (hero == null)
                return;
            VoidParticles.BindSplash(hero);
            Feed(hero);
        }
    }
}
