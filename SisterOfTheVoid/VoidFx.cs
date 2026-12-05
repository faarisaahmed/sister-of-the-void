using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Reflection;
using UnityEngine;

namespace SisterOfTheVoid
{
    /// <summary>
    /// The crest's swing: void tendrils in place of the needle's white crescent.
    ///
    /// The art is the Pure Vessel's tendril animation out of Hollow Knight,
    /// packed into assets/fx/tendril.png by tools/make_void_fx.py and played
    /// here the way that fight plays it - a few whips of different size thrown
    /// from the body at once, each running the same eight frames.
    ///
    /// Nothing about the attack itself changes. The vanilla slash object still
    /// runs its animation, because that animation's events are what switch the
    /// hitbox on and off; it is only kept from drawing. The tendrils are aimed
    /// and sized off that same hitbox, so what is seen is what can hit.
    /// </summary>
    internal static class VoidFx
    {
        /// <summary>One sheet of frames, all sharing a root pivot.</summary>
        internal sealed class Sheet
        {
            public Sprite[] Frames;
            public float Reach = 7.1f;      // root to tip, world units at scale 1
            public System.DateTime Stamp;
        }

        private static Sheet _whips;    // the Vessel's eight frames, as drawn
        private static Sheet _spines;   // the same ink unbent, for thrusts
        private static Sheet _reach;    // Lost Lace's thorned whips, for the charged attack
        private static bool _loadTried;

        private static readonly List<VoidTendril> _pool = new List<VoidTendril>();
        private static int _swingCount;

        public static bool Ready
        {
            get
            {
                if (!_loadTried)
                {
                    _loadTried = true;
                    _whips = Load("tendril");
                    _spines = Load("spine") ?? _whips;
                    _reach = Load("reach");
                }
                return _whips != null;
            }
        }

        private static string FxDir => Path.Combine(
            Path.GetDirectoryName(Assembly.GetExecutingAssembly().Location) ?? ".", "assets", "fx");

        /// <summary>Pick up rebuilt sheets without restarting the game.</summary>
        public static void ReloadIfChanged()
        {
            if (!_loadTried || _whips == null)
                return;
            string png = Path.Combine(FxDir, "tendril.png");
            string png2 = Path.Combine(FxDir, "spine.png");
            string png3 = Path.Combine(FxDir, "reach.png");
            if ((File.Exists(png) && File.GetLastWriteTimeUtc(png) != _whips.Stamp)
                || (File.Exists(png2) && _spines != _whips && File.GetLastWriteTimeUtc(png2) != _spines.Stamp)
                || (File.Exists(png3) && (_reach == null || File.GetLastWriteTimeUtc(png3) != _reach.Stamp)))
            {
                Sheet w = Load("tendril");
                if (w != null)
                {
                    _whips = w;
                    _spines = Load("spine") ?? _whips;
                    _reach = Load("reach");
                }
            }
        }

        private static Sheet Load(string name)
        {
            string png = Path.Combine(FxDir, name + ".png");
            string txt = Path.Combine(FxDir, name + ".txt");
            if (!File.Exists(png) || !File.Exists(txt))
            {
                Plugin.Log.LogWarning(
                    $"No sheet at {png}. Build it with tools/make_void_fx.py.");
                return null;
            }

            var meta = new Dictionary<string, float>();
            foreach (string line in File.ReadAllLines(txt))
            {
                int eq = line.IndexOf('=');
                if (eq > 0 && float.TryParse(line.Substring(eq + 1).Trim(), NumberStyles.Float,
                        CultureInfo.InvariantCulture, out float v))
                    meta[line.Substring(0, eq).Trim()] = v;
            }
            if (!meta.TryGetValue("frames", out float n) || !meta.TryGetValue("cols", out float cols)
                || !meta.TryGetValue("cellW", out float cw) || !meta.TryGetValue("cellH", out float ch)
                || !meta.TryGetValue("pivotX", out float px) || !meta.TryGetValue("pivotY", out float py)
                || !meta.TryGetValue("ppu", out float ppu))
            {
                Plugin.Log.LogError($"Sheet layout {txt} is incomplete.");
                return null;
            }

            var tex = new Texture2D(2, 2, TextureFormat.RGBA32, mipChain: false)
            {
                filterMode = FilterMode.Bilinear,
                wrapMode = TextureWrapMode.Clamp,
                name = "SisterOfTheVoid_" + name,
                hideFlags = HideFlags.HideAndDontSave,
            };
            if (!tex.LoadImage(File.ReadAllBytes(png)))
            {
                Plugin.Log.LogError($"Could not decode {png}");
                return null;
            }

            var sheet = new Sheet { Frames = new Sprite[(int)n], Stamp = File.GetLastWriteTimeUtc(png) };
            if (meta.TryGetValue("reach", out float reach) && reach > 0.1f)
                sheet.Reach = reach;
            for (int i = 0; i < sheet.Frames.Length; i++)
            {
                int col = i % (int)cols, row = i / (int)cols;
                // the sheet is laid out top-down, Unity's rects run bottom-up
                var rect = new Rect(col * cw, tex.height - (row + 1) * ch, cw, ch);
                sheet.Frames[i] = Sprite.Create(tex, rect, new Vector2(px / cw, py / ch), ppu,
                    0, SpriteMeshType.FullRect);
                sheet.Frames[i].name = "void_" + name + "_" + i;
                sheet.Frames[i].hideFlags = HideFlags.HideAndDontSave;
            }
            Plugin.Log.LogInfo($"Sheet '{name}' loaded: {sheet.Frames.Length} frames, reach {sheet.Reach:0.00}.");
            return sheet;
        }

        /// <summary>
        /// An attack is starting. Throw the tendrils for it and keep the
        /// vanilla effect from drawing.
        /// </summary>
        public static void OnSlash(NailAttackBase attack)
        {
            var cloak = attack.GetComponent<VoidSlashCloak>();
            bool on = Patched.CrestEquipped && Plugin.TendrilSwing.Value && Ready;
            if (!on)
            {
                if (cloak != null)
                    cloak.Release();
                return;
            }
            if (cloak == null)
                cloak = attack.gameObject.AddComponent<VoidSlashCloak>();
            cloak.Hide();
            HitboxOutline.Attach(attack.gameObject);

            HeroController hero = HeroController.instance;
            if (hero == null)
                return;
            bool dash = attack.name == VoidDash.RiseName || attack.name == VoidDash.DiveName;
            if (!Aim(attack.gameObject, hero.transform, out Vector2 dir, out float reach) && !dash)
                return;
            if (dash)
                reach = Furthest(attack.gameObject, hero.transform);

            if (Plugin.LogSlashes.Value)
                Describe(attack, dir, reach);

            _swingCount++;
            // the game alternates two slash objects; follow it, so the lash
            // comes down on one swing and back up on the next
            float turn = attack.name.Contains("Alt") ? -1f : 1f;
            if (attack.name == VoidDash.RiseName)
                Rise(hero, reach);
            else if (attack.name == VoidDash.DiveName)
                Dive(hero, reach);
            else if (attack is DashStabNailAttack || attack.name.Contains("Dash"))
            {
                var watch = attack.GetComponent<VoidAttackWatch>();
                if (watch != null)
                    watch.Handled();        // the watcher would throw it a second time
                Thrust(hero, dir, reach);
            }
            else if (attack.name.StartsWith(VoidMoveset.DownSlashName))
                Fan(hero, reach, turn);
            else if (dir.y < -0.7f)
                Plunge(hero, dir, reach, turn);
            else if (dir.y > 0.7f)
                Overhead(hero, dir, reach, turn);
            else
                Lash(hero, dir, reach, turn);
        }

        private static float Scale(float reach, Sheet sheet) =>
            Mathf.Max(0.5f, reach) * Plugin.TendrilReach.Value / sheet.Reach;

        private static float Angle(Vector2 dir) => Mathf.Atan2(dir.y, dir.x) * Mathf.Rad2Deg;

        /// <summary>
        /// The frames after the first are one long writhe, so any run of
        /// them plays as a whip. Starting the run somewhere different each
        /// time is most of what keeps two swings from looking alike.
        /// </summary>
        private static int[] Run(int length)
        {
            int n = _whips.Frames.Length;
            var seq = new int[length];
            seq[0] = 0;                               // the short stub: it grows out of her
            int k = Random.Range(1, n);
            for (int i = 1; i < length; i++)
                seq[i] = 1 + (k - 1 + i - 1) % (n - 1);
            return seq;
        }

        // Where her needle hand is for each kind of swing, as (forward, up)
        // from her centre. The tendrils start there and run the way the
        // needle is travelling, so they read as coming off the needle -
        // rooted at her centre they came out of her forehead, because that
        // is what leans into the swing.
        private static readonly Vector2 HandSide = new Vector2(0.10f, -0.42f);
        private static readonly Vector2 HandUp = new Vector2(0.12f, 0.15f);
        private static readonly Vector2 HandDown = new Vector2(0.18f, -0.50f);
        private static readonly Vector2 HandThrust = new Vector2(0.45f, -0.30f);

        /// <summary>(forward, up) to hero-local: forward is -x for her.</summary>
        private static Vector2 Hand(Vector2 at) =>
            new Vector2(-at.x, at.y + Plugin.TendrilRoot.Value);

        // The frames with a single easy curve. Thrown short, the deeper
        // arches fold back on themselves and a cluster of them is a knot.
        private static readonly int[] Easy = { 1, 4, 5, 2, 3 };

        private static int[] EasyRun(int length)
        {
            var seq = new int[length];
            seq[0] = 0;
            int k = Random.Range(0, Easy.Length);
            for (int i = 1; i < length; i++)
                seq[i] = Easy[(k + i - 1) % Easy.Length];
            return seq;
        }

        /// <summary>
        /// The side swing: a whip cracked through the arc the needle cuts -
        /// high in front of her, down and through - with a lighter one
        /// chasing it. It sweeps: a tendril that only reaches out reads as
        /// an arm, not a strike.
        /// </summary>
        private static void Lash(HeroController hero, Vector2 dir, float reach, float turn)
        {
            float a = Angle(dir), s = Scale(reach, _whips), thick = Plugin.TendrilThickness.Value;
            float fps = Plugin.TendrilFps.Value;
            float wide = Random.Range(34f, 46f);
            bool flip = turn > 0f;
            Vector2 hand = Hand(HandSide);
            // forward is 180 degrees in her space, so "up" is the smaller
            // angle: the first swing comes down, the alternate goes back up
            float t = -turn;

            Spawn(hero, a + wide * t, a - wide * 0.55f * t, s * Random.Range(0.97f, 1.06f),
                  thick, flip, 0f, fps, Run(6), hand);
            Spawn(hero, a + (wide + 22f) * t, a - wide * 0.2f * t, s * Random.Range(0.66f, 0.8f),
                  thick * 0.9f, !flip, 0.03f, fps * 1.1f, Run(5), hand);
            if (Random.value < 0.6f)
                Spawn(hero, a - 12f * t, a - (wide + 8f) * t, s * Random.Range(0.4f, 0.55f),
                      thick, flip, 0.05f, fps * 1.2f, Run(4), hand);

            VoidParticles.Swing(hero.transform, hand, dir, reach, 10, -t);
        }

        /// <summary>The up swing: two whips crossing over her head, fanning apart.</summary>
        private static void Overhead(HeroController hero, Vector2 dir, float reach, float turn)
        {
            float a = Angle(dir), s = Scale(reach, _whips), thick = Plugin.TendrilThickness.Value;
            float fps = Plugin.TendrilFps.Value;
            float wide = Random.Range(30f, 40f);
            Vector2 hand = Hand(HandUp);

            // the needle comes up from in front of her and over: start
            // forward (the larger angle) and sweep back across the top
            Spawn(hero, a + wide, a - wide * 0.5f, s * Random.Range(0.95f, 1.05f), thick, false, 0f, fps, Run(6), hand);
            Spawn(hero, a + wide * 1.5f, a + wide * 0.1f, s * Random.Range(0.7f, 0.82f), thick, true, 0.03f, fps, Run(5), hand);
            Spawn(hero, a - 6f * turn, a + 14f * turn, s * Random.Range(0.45f, 0.55f), thick * 1.1f,
                  turn > 0f, 0.045f, fps * 1.2f, Run(4), hand);

            VoidParticles.Swing(hero.transform, hand, dir, reach, 10, -1f);
        }

        /// <summary>
        /// The down attack, and the crest's own. On the side she is facing,
        /// from straight beneath her round to just above level, a third of
        /// a circle of whips is thrown out of the needle hand - one after
        /// another, like a fan snapping open, each a different length so the
        /// edge of it is ragged rather than a drawn arc.
        /// </summary>
        private static void Fan(HeroController hero, float reach, float turn)
        {
            float thick = Plugin.TendrilThickness.Value * 1.25f;
            float fps = Plugin.TendrilFps.Value;
            float s = Scale(reach, _whips);
            Vector2 hand = Hand(HandDown);
            // Six whips, all of them the full writhing frames. A tidier fan
            // was tried - fewer, with straight spines for ribs - and it lost
            // exactly the tangle that makes this one look alive.
            const int count = 6;
            // one whip in the fan is the long one; where it falls changes
            int longest = Random.Range(1, count - 1);
            for (int i = 0; i < count; i++)
            {
                float f = i / (count - 1f);
                // 270 is straight down, 150 is forward and a little up
                float at = Mathf.Lerp(VoidMoveset.FanFrom, VoidMoveset.FanTo, f) + Random.Range(-7f, 7f);
                float len = i == longest ? Random.Range(1.05f, 1.15f)
                    : Mathf.Lerp(0.62f, 0.95f, Random.value) * (i == 0 || i == count - 1 ? 0.85f : 1f);
                // opens from beneath her towards the front, or the reverse
                int order = turn > 0f ? i : count - 1 - i;
                float open = (turn > 0f ? -1f : 1f) * Random.Range(10f, 22f);
                Spawn(hero, at - open, at + open * 0.4f, s * len, thick, (i & 1) == 0,
                      order * 0.013f, fps * Random.Range(0.95f, 1.15f), Run(Random.Range(4, 7)), hand, 0.45f);
            }
            var mid = Quaternion.Euler(0f, 0f, (VoidMoveset.FanFrom + VoidMoveset.FanTo) * 0.5f) * Vector3.right;
            VoidParticles.Swing(hero.transform, hand, mid, reach, 16, turn);

            // It carries her. A pogo that leaves her where she was can be
            // repeated on the spot forever; this one always drifts the way
            // she is facing, so holding a position over something costs
            // turning round.
            Drift(hero, Plugin.PogoDrift.Value, 5f);
        }

        /// <summary>
        /// A short glide the way she faces, bled off quickly - but only
        /// while no direction is held. Added on top of a held direction it
        /// stacked with her run speed and threw her sideways, a different
        /// distance every time depending on what was pressed; this way the
        /// pogo has one arc when left alone, and steering it is exactly the
        /// ordinary air control.
        /// </summary>
        public static void Drift(HeroController hero, float speed, float decay)
        {
            if (hero == null || speed <= 0f)
                return;
            hero.AddExtraAirMoveVelocity(new HeroController.DecayingVelocity
            {
                Velocity = new Vector2(hero.cState.facingRight ? speed : -speed, 0f),
                Decay = decay,
                CancelOnTurn = true,
                SkipBehaviour = HeroController.DecayingVelocity.SkipBehaviours.WhileMoving,
            });
        }

        /// <summary>A spine holds its line and only shivers: any frames, any order.</summary>
        private static int[] Shiver(int length)
        {
            int n = _spines.Frames.Length;
            var seq = new int[length];
            int k = Random.Range(0, n);
            for (int i = 0; i < length; i++)
                seq[i] = (k + i) % n;
            return seq;
        }

        /// <summary>
        /// A dive - the Hunter's own down attack, kept for when the crest's
        /// fan is switched off: spines driven down along the needle.
        /// </summary>
        private static void Plunge(HeroController hero, Vector2 dir, float reach, float turn)
        {
            float a = Angle(dir), s = Scale(reach, _spines), thick = Plugin.TendrilThickness.Value;
            float fps = Plugin.TendrilFps.Value * 0.9f;
            Vector2 hand = Hand(HandDown);

            Spawn(hero, a, a, s, thick * 1.5f, turn > 0f, 0f, fps, Shiver(5), hand, 0.25f, _spines);
            Spawn(hero, a - 7f, a - 10f, s * Random.Range(0.7f, 0.8f), thick * 1.2f, true, 0.015f, fps,
                  Shiver(5), hand, 0.25f, _spines);
            Spawn(hero, a + 7f, a + 10f, s * Random.Range(0.7f, 0.8f), thick * 1.2f, false, 0.015f, fps,
                  Shiver(5), hand, 0.25f, _spines);

            VoidParticles.Swing(hero.transform, hand, dir, reach, 14, 0f);
        }

        /// <summary>
        /// The dash attack: a barbed lance. One heavy spine runs out ahead
        /// of the needle, and whips tear back off it in pairs along its
        /// length, swept like the barbs of a harpoon - opening as she
        /// drives through, so the whole thing flares like a wake.
        /// </summary>
        private static void Thrust(HeroController hero, Vector2 dir, float reach)
        {
            float a = Angle(dir), thick = Plugin.TendrilThickness.Value;
            float fps = Plugin.TendrilFps.Value * 0.85f;
            float ss = Scale(reach, _spines), sw = Scale(reach, _whips);
            Vector2 hand = Hand(HandThrust);
            var perp = new Vector2(-dir.y, dir.x);

            // the lance, and a second driven through it a beat later
            Spawn(hero, a, a, ss * 1.12f, thick * 2.0f, Random.value < 0.5f, 0f, fps, Shiver(6), hand, 0.15f, _spines);
            Spawn(hero, a, a, ss * 0.8f, thick * 1.3f, Random.value < 0.5f, 0.05f, fps, Shiver(4), hand, 0.15f, _spines);

            // the barbs: rooted along the lance, swept back, flaring open
            for (int i = 0; i < 3; i++)
            {
                float along = Mathf.Lerp(0.18f, 0.62f, i / 2f) * reach;
                float back = Mathf.Lerp(150f, 138f, i / 2f);       // degrees off the lance
                float len = sw * Mathf.Lerp(0.5f, 0.34f, i / 2f) * Random.Range(0.9f, 1.1f);
                float delay = 0.012f + i * 0.016f;
                Vector2 root = hand + dir * along;
                Spawn(hero, a + back + 22f, a + back - 14f, len, thick * 1.1f, true, delay, fps * 1.1f,
                      EasyRun(5), root + perp * 0.05f, 0.3f);
                Spawn(hero, a - back - 22f, a - back + 14f, len, thick * 1.1f, false, delay, fps * 1.1f,
                      EasyRun(5), root - perp * 0.05f, 0.3f);
            }

            VoidParticles.Swing(hero.transform, hand, dir, reach, 22, 0f);
        }

        /// <summary>
        /// The dash attack's first half: she comes up off the ground and a
        /// whip is dragged up with her - from low in front, through level,
        /// to over her head, the arc the Reaper's rising slash cuts. Kept as
        /// light as a plain swing: one whip, one chasing it, sometimes a
        /// short third.
        /// </summary>
        private static void Rise(HeroController hero, float reach)
        {
            reach = Mathf.Clamp(reach, 3.2f, 5f);
            float s = Scale(reach, _whips), thick = Plugin.TendrilThickness.Value;
            float fps = Plugin.TendrilFps.Value * 0.9f;
            Vector2 hand = Hand(HandSide);

            // forward is 180 and up is 90: it starts below level and climbs
            Spawn(hero, 238f, 112f + Random.Range(-6f, 6f), s * Random.Range(0.97f, 1.05f),
                  thick * 1.1f, false, 0f, fps, Run(6), hand);
            Spawn(hero, 252f, 138f + Random.Range(-6f, 6f), s * Random.Range(0.64f, 0.76f),
                  thick * 0.9f, true, 0.035f, fps * 1.1f, Run(5), hand);
            if (Random.value < 0.6f)
                Spawn(hero, 205f, 96f, s * Random.Range(0.4f, 0.52f), thick, false, 0.06f,
                      fps * 1.2f, Run(4), hand);

            var mid = Quaternion.Euler(0f, 0f, 150f) * Vector3.right;
            VoidParticles.Swing(hero.transform, hand, mid, reach, 10, 1f);
        }

        /// <summary>
        /// And its second: thrown back down out of the rise, needle first.
        /// One spine along the line she is falling on and a whip torn off
        /// it behind - no more than that, it is over in a blink.
        /// </summary>
        private static void Dive(HeroController hero, float reach)
        {
            reach = Mathf.Clamp(reach, 3.2f, 5f);
            float ss = Scale(reach, _spines), sw = Scale(reach, _whips);
            float thick = Plugin.TendrilThickness.Value;
            float fps = Plugin.TendrilFps.Value * 0.9f;
            Vector2 hand = Hand(HandThrust);
            const float line = 198f;         // forward and a little down: the way she is thrown

            Spawn(hero, line, line, ss, thick * 1.6f, Random.value < 0.5f, 0f, fps, Shiver(5), hand, 0.2f, _spines);
            Spawn(hero, line - 26f, line - 8f, sw * Random.Range(0.55f, 0.68f), thick, false, 0.02f,
                  fps * 1.1f, EasyRun(5), hand, 0.3f);
            if (Random.value < 0.5f)
                Spawn(hero, line + 20f, line + 6f, sw * Random.Range(0.4f, 0.5f), thick, true, 0.035f,
                      fps * 1.2f, EasyRun(4), hand, 0.3f);

            var dir = Quaternion.Euler(0f, 0f, line) * Vector3.right;
            VoidParticles.Swing(hero.transform, hand, dir, reach, 10, 0f);
        }

        /// <summary>How far the hitbox gets from her, whichever way it points.</summary>
        private static float Furthest(GameObject attack, Transform hero)
        {
            var poly = attack.GetComponent<PolygonCollider2D>();
            float far = 0f;
            if (poly != null)
                foreach (Vector2 p in poly.points)
                    far = Mathf.Max(far, ((Vector2)hero.InverseTransformPoint(
                        attack.transform.TransformPoint(p + poly.offset))).magnitude);
            return far > 0.5f ? far : 3.6f;
        }

        /// <summary>
        /// Attacks the hero's state machine runs for itself - the dash attack
        /// and the charged slash. Those never pass through the needle's own
        /// start-of-swing call, so a watcher on each object reports them.
        /// </summary>
        public static void OnWatched(GameObject attack, bool charge)
        {
            HeroController hero = HeroController.instance;
            if (hero == null || !Ready)
                return;
            _swingCount++;
            if (charge)
            {
                OnChargeSlash(hero);
                return;
            }
            if (!Aim(attack, hero.transform, out Vector2 dir, out float reach))
            {
                dir = Vector2.left;
                reach = 4f;
            }
            if (Plugin.LogSlashes.Value)
                Plugin.Log.LogInfo($"[swing] watched '{attack.name}' dir=({dir.x:0.00},{dir.y:0.00}) reach={reach:0.00}");
            Thrust(hero, dir, reach);
        }

        /// <summary>
        /// The charged slash: the long stretch. Everything she has been
        /// holding goes out in one line - heavy spines driven straight ahead
        /// far past the needle's reach, with whips thrown wide of them that
        /// close onto the line as it runs out, the way the Vessel's lunge and
        /// Lost Lace's reach both read: not a swing, a single long pull of
        /// void. The hitbox is reshaped to the same line by VoidChargeReach.
        /// </summary>
        private static void OnChargeSlash(HeroController hero)
        {
            if (_reach != null)
            {
                Reach(hero);
                return;
            }
            Vector2 dir = Vector2.left;          // forward, in her own space
            float reach = Mathf.Max(3f, Plugin.ChargeReach.Value);
            float ss = Scale(reach, _spines), sw = Scale(reach, _whips);
            float thick = Plugin.TendrilThickness.Value;
            float fps = Plugin.TendrilFps.Value * 0.7f;
            Vector2 hand = Hand(HandThrust);
            const float grow = 0.11f;            // it runs out, it does not pop

            // the line itself, and a second driven through it a beat later
            Spawn(hero, 180f, 180f, ss, thick * 1.9f, Random.value < 0.5f, 0f, fps,
                  Shiver(7), hand, 0.05f, _spines, growTime: grow);
            Spawn(hero, 180f, 180f, ss * 0.84f, thick * 1.3f, Random.value < 0.5f, 0.045f, fps,
                  Shiver(6), hand, 0.05f, _spines, growTime: grow);
            // two lighter ones just off it, so the edge is ragged
            for (int i = 0; i < 2; i++)
            {
                float side = i == 0 ? 1f : -1f;
                Spawn(hero, 180f + side * 3f, 180f + side * 6f, ss * Random.Range(0.58f, 0.76f),
                      thick * 1.1f, i == 0, 0.02f + i * 0.02f, fps, Shiver(6), hand, 0.05f, _spines,
                      growTime: grow);
            }
            // whips thrown wide that close onto the line as it stretches
            for (int i = 0; i < 4; i++)
            {
                float side = (i & 1) == 0 ? 1f : -1f;
                float wide = Random.Range(13f, 22f);
                Spawn(hero, 180f + side * wide, 180f + side * Random.Range(2f, 5f),
                      sw * Mathf.Lerp(0.9f, 0.5f, i / 3f) * Random.Range(0.92f, 1.08f),
                      thick * Random.Range(0.95f, 1.2f), side > 0f, 0.015f + i * 0.018f, fps * 1.1f,
                      EasyRun(6), hand, 0.1f, growTime: grow);
            }
            VoidParticles.Swing(hero.transform, hand, dir, reach, 34, 0f);
            if (Plugin.LogSlashes.Value)
                Plugin.Log.LogInfo($"[swing] charged stretch reach={reach:0.00}");
        }

        // Where the long reach leaves her: chest height and a little behind
        // her middle, so the cut end of the sheet is hidden by her body and
        // the loops run low over the ground.
        private static readonly Vector2 ReachRoot = new Vector2(-0.3f, -0.45f);

        /// <summary>
        /// The charged attack: the long reach. These are Lost Lace's own
        /// thorned whips - her ground tendril attack, cut free of her body -
        /// thrown out of Hornet a long way along the ground, looping and
        /// curling at the tip as hers do. The frames are drawn much longer
        /// than they are tall, which is what takes them from Lace's arm's
        /// length to this: far, low and thin. A second, shorter set runs a
        /// frame behind the first so the bundle is four whips and not two.
        /// </summary>
        private static void Reach(HeroController hero)
        {
            float reach = Mathf.Max(3f, Plugin.ChargeReach.Value);
            float s = Scale(reach, _reach);
            // how tall the loops stand, set apart from how far they go
            float loft = Mathf.Max(0.4f, Plugin.ChargeLoft.Value);
            float fps = Mathf.Max(6f, Plugin.ChargeFps.Value);
            Vector2 root = Hand(ReachRoot);
            int n = _reach.Frames.Length;
            var all = new int[n];
            for (int i = 0; i < n; i++) all[i] = i;
            var late = new int[n - 1];
            for (int i = 0; i < n - 1; i++) late[i] = i;

            // flipped, because turning the sheet round to face forward also
            // turns it over: this puts the curl back on top
            Spawn(hero, 180f, 180f, s, loft / s, true, 0f, fps, all, root, 0.35f, _reach,
                  behind: true, growTime: 0.07f);
            Spawn(hero, 176f, 178f, s * 0.8f, loft * 0.8f / (s * 0.8f), true, 1f / fps, fps, late,
                  root + new Vector2(0f, -0.12f), 0.35f, _reach, behind: true, growTime: 0.07f);

            VoidParticles.Swing(hero.transform, root, Vector2.left, reach, 18, 0f);
            if (Plugin.LogSlashes.Value)
                Plugin.Log.LogInfo($"[swing] charged reach {reach:0.00}");
        }

        /// <summary>
        /// The bind's lash: a pair of whips thrown at each enemy it catches,
        /// and at nothing else. It used to burst out all round her on every
        /// bind, which read as decoration - most binds have nothing in range,
        /// and then tendrils that do nothing are just noise. Now a tendril
        /// leaving her always means something was struck and marked.
        /// </summary>
        public static void BindLash(HeroController hero, System.Collections.Generic.List<Vector2> targets)
        {
            if (hero == null || !Ready || targets == null || targets.Count == 0)
                return;
            float thick = Plugin.TendrilThickness.Value;
            float fps = Plugin.TendrilFps.Value * 0.7f;
            var centre = new Vector2(0f, -0.2f);
            Vector2 origin = hero.transform.TransformPoint(centre);
            int n = Mathf.Min(targets.Count, 5);
            for (int i = 0; i < n; i++)
            {
                Vector2 to = targets[i] - origin;
                // her own space: she turns by flipping scale, and the whips flip with her
                Vector2 local = hero.transform.InverseTransformVector(to);
                float at = Mathf.Atan2(local.y, local.x) * Mathf.Rad2Deg;
                float s = Scale(Mathf.Max(2.2f, to.magnitude + 0.7f), _whips);
                for (int k = 0; k < 2; k++)
                {
                    // the two close on it from either side, like pincers
                    float side = k == 0 ? 1f : -1f;
                    float sweep = side * Random.Range(26f, 42f);
                    Spawn(hero, at + sweep, at - side * Random.Range(0f, 6f), s * Random.Range(0.94f, 1.06f),
                          thick * Random.Range(1.05f, 1.35f), k == 0, i * 0.02f + k * 0.015f, fps, Run(8),
                          centre, 0.25f, behind: true);
                }
            }
        }

        /// <summary>
        /// Where the attack points and how far it goes, in the hero's own
        /// space - so it mirrors with her when she turns. Read off the hitbox
        /// polygon rather than assumed per attack, which makes every crest
        /// move work without a table of them.
        /// </summary>
        internal static bool Aim(GameObject attack, Transform hero, out Vector2 dir, out float reach)
        {
            dir = Vector2.left;
            reach = 0f;
            var poly = attack.GetComponent<PolygonCollider2D>();
            if (poly == null || poly.points == null || poly.points.Length < 3)
                return false;

            Vector2 sum = Vector2.zero;
            var pts = new Vector2[poly.points.Length];
            for (int i = 0; i < pts.Length; i++)
            {
                Vector3 world = attack.transform.TransformPoint(poly.points[i] + poly.offset);
                pts[i] = hero.InverseTransformPoint(world);
                sum += pts[i];
            }
            Vector2 centre = sum / pts.Length;
            if (centre.sqrMagnitude < 0.01f)
                return false;

            // A side slash sits a little off the horizontal and an up slash a
            // little off the vertical; the lash should not inherit that lean.
            float a = Mathf.Atan2(centre.y, centre.x) * Mathf.Rad2Deg;
            float snapped = Mathf.Round(a / 90f) * 90f;
            if (Mathf.Abs(Mathf.DeltaAngle(a, snapped)) < 22f)
                a = snapped;
            dir = new Vector2(Mathf.Cos(a * Mathf.Deg2Rad), Mathf.Sin(a * Mathf.Deg2Rad));

            foreach (Vector2 p in pts)
                reach = Mathf.Max(reach, Vector2.Dot(p, dir));
            return reach > 0.3f;
        }

        private static void Spawn(HeroController hero, float angleFrom, float angleTo,
                                  float scale, float thick, bool flip, float delay, float fps,
                                  int[] frames, Vector2 root, float growFrom = 0.6f, Sheet sheet = null,
                                  bool behind = false, float growTime = 0.06f)
        {
            sheet = sheet ?? _whips;
            VoidTendril t = null;
            for (int i = _pool.Count - 1; i >= 0; i--)
            {
                if (_pool[i] == null) { _pool.RemoveAt(i); continue; }
                if (!_pool[i].gameObject.activeSelf) { t = _pool[i]; break; }
            }
            if (t == null)
            {
                var go = new GameObject("Void Tendril");
                go.layer = hero.gameObject.layer;
                t = go.AddComponent<VoidTendril>();
                t.Renderer = go.AddComponent<SpriteRenderer>();
                _pool.Add(t);
            }

            Transform tr = t.transform;
            tr.SetParent(hero.transform, worldPositionStays: false);
            tr.localPosition = new Vector3(root.x, root.y, Plugin.TendrilInFront.Value && !behind ? -0.01f : 0.01f);
            // Thickness is scaled apart from length: shrunk evenly to a needle's
            // reach, a tendril drawn for the Vessel comes out as a thread.
            float sy = scale * thick * (VoidState.Fed ? 1.18f : 1f);
            var size = new Vector3(scale, flip ? -sy : sy, 1f);

            var heroMesh = hero.GetComponent<MeshRenderer>();
            if (heroMesh != null)
            {
                t.Renderer.sortingLayerID = heroMesh.sortingLayerID;
                t.Renderer.sortingOrder = heroMesh.sortingOrder;
            }
            VoidParticles.MatchSorting(t.Renderer);
            t.Play(sheet.Frames, frames, fps, delay, Plugin.TendrilFade.Value, angleFrom, angleTo, size, growFrom, growTime);
        }

        private static void Describe(NailAttackBase attack, Vector2 dir, float reach)
        {
            var sb = new System.Text.StringBuilder();
            sb.Append($"[swing] {attack.GetType().Name} '{attack.name}' dir=({dir.x:0.00},{dir.y:0.00}) reach={reach:0.00}");
            var anim = attack.GetComponent<tk2dSpriteAnimator>();
            if (anim != null && anim.CurrentClip != null)
                sb.Append($" clip='{anim.CurrentClip.name}' {anim.CurrentClip.frames.Length}f@{anim.CurrentClip.fps:0.#}");
            foreach (Renderer r in attack.GetComponentsInChildren<Renderer>(true))
                sb.Append($"\n    renderer {r.GetType().Name} '{r.name}' active={r.gameObject.activeInHierarchy} enabled={r.enabled}");
            Plugin.Log.LogInfo(sb.ToString());
        }
    }

    /// <summary>
    /// One tendril: grows out, steps through its frames while it swings
    /// through its arc, then fades as it draws back.
    /// </summary>
    internal sealed class VoidTendril : MonoBehaviour
    {
        public SpriteRenderer Renderer;

        private Sprite[] _sheet;
        private int[] _seq;
        private float _fps, _fade, _t, _from, _to, _grow, _growTime;
        private Vector3 _size;

        public void Play(Sprite[] sheet, int[] seq, float fps, float delay, float fade,
                         float angleFrom, float angleTo, Vector3 size, float growFrom, float growTime = 0.06f)
        {
            _growTime = Mathf.Max(0.01f, growTime);
            _sheet = sheet;
            _seq = seq;
            _fps = Mathf.Max(1f, fps);
            _fade = Mathf.Max(0.01f, fade);
            _t = -delay;
            _from = angleFrom;
            _to = angleTo;
            _size = size;
            _grow = growFrom;
            Renderer.color = Color.white;
            Renderer.enabled = false;
            gameObject.SetActive(true);
            Step();
        }

        private void Update()
        {
            _t += Time.deltaTime;
            Step();
        }

        private void Step()
        {
            if (_t < 0f)
            {
                Renderer.enabled = false;
                return;
            }
            Renderer.enabled = true;

            float run = _seq.Length / _fps;
            float p = Mathf.Clamp01(_t / run);
            // fast out of her, easing as it reaches the end of the arc
            float eased = 1f - (1f - p) * (1f - p);
            transform.localRotation = Quaternion.Euler(0f, 0f, Mathf.LerpUnclamped(_from, _to, eased));
            float len = Mathf.Lerp(_grow, 1f, Mathf.Clamp01(_t / _growTime));

            if (_t < run)
            {
                Renderer.sprite = _sheet[_seq[Mathf.Min(_seq.Length - 1, (int)(_t * _fps))]];
                transform.localScale = new Vector3(_size.x * len, _size.y, _size.z);
                return;
            }

            float k = (_t - run) / _fade;
            if (k >= 1f)
            {
                gameObject.SetActive(false);
                return;
            }
            Renderer.sprite = _sheet[_seq[_seq.Length - 1]];
            Renderer.color = new Color(1f, 1f, 1f, 1f - k);
            transform.localScale = new Vector3(_size.x * (1f - 0.4f * k), _size.y * (1f - 0.5f * k), _size.z);
        }
    }

    /// <summary>
    /// Keeps a vanilla slash effect from drawing while the crest is on.
    ///
    /// The slash objects belong to the Hunter moveset this crest borrows, so
    /// they are shared with the Hunter crest itself - this has to let go the
    /// moment the crest comes off, not just when it is destroyed.
    /// </summary>
    internal sealed class VoidSlashCloak : MonoBehaviour
    {
        private Renderer[] _renderers;
        private bool _hidden;

        public void Hide()
        {
            if (_renderers == null)
                _renderers = GetComponentsInChildren<Renderer>(includeInactive: true);
            Set(true);
        }

        public void Release() => Set(false);

        private void Set(bool hidden)
        {
            if (_renderers == null || _hidden == hidden)
                return;
            _hidden = hidden;
            foreach (Renderer r in _renderers)
            {
                if (r != null)
                    r.forceRenderingOff = hidden;
            }
        }

        private void LateUpdate()
        {
            if (_hidden && !(Patched.CrestEquipped && Plugin.TendrilSwing.Value))
                Release();
        }

        private void OnDestroy() => Release();
    }

    /// <summary>
    /// Debug: draws an attack's hitbox while it can actually hit - the
    /// polygon is outlined only while its collider is switched on.
    /// </summary>
    internal sealed class HitboxOutline : MonoBehaviour
    {
        private static Material _material;

        private PolygonCollider2D _poly;
        private LineRenderer _line;

        public static void Attach(GameObject attack)
        {
            if (!Plugin.ShowHitboxes.Value || attack.GetComponent<HitboxOutline>() != null)
                return;
            if (attack.GetComponent<PolygonCollider2D>() == null)
                return;
            attack.AddComponent<HitboxOutline>();
        }

        private void Awake()
        {
            _poly = GetComponent<PolygonCollider2D>();
            var go = new GameObject("Hitbox Outline");
            go.transform.SetParent(transform, worldPositionStays: false);
            _line = go.AddComponent<LineRenderer>();
            if (_material == null)
            {
                Shader shader = Shader.Find("Sprites/Default");
                if (shader != null)
                    _material = new Material(shader) { hideFlags = HideFlags.HideAndDontSave };
            }
            if (_material != null)
                _line.sharedMaterial = _material;
            _line.useWorldSpace = false;
            _line.loop = true;
            _line.widthMultiplier = 0.05f;
            _line.startColor = _line.endColor = new Color(1f, 0.15f, 0.2f, 0.95f);
            _line.sortingOrder = 32000;
            var hero = HeroController.instance != null ? HeroController.instance.GetComponent<MeshRenderer>() : null;
            if (hero != null)
                _line.sortingLayerID = hero.sortingLayerID;
            _line.enabled = false;
        }

        private void LateUpdate()
        {
            bool show = Plugin.ShowHitboxes.Value && _poly != null && _poly.enabled;
            if (show)
            {
                // re-read every time: reach bonuses rescale the object and
                // the points are cheap
                Vector2[] pts = _poly.points;
                _line.positionCount = pts.Length;
                for (int i = 0; i < pts.Length; i++)
                    _line.SetPosition(i, new Vector3(pts[i].x + _poly.offset.x, pts[i].y + _poly.offset.y, -0.02f));
            }
            if (_line.enabled != show)
                _line.enabled = show;
        }
    }

    /// <summary>
    /// Reshapes the charged slash's hitbox to the long reach. The object is
    /// the crest's own copy of the Hunter's charged slash, so the Hunter's
    /// is untouched; the copy still goes back to its first shape if the
    /// reach is switched off.
    ///
    /// The shape is given in the hero's own space and carried into each
    /// collider's, whatever the slash's animator is doing to the transforms
    /// in between, so what can hit stays under what is drawn. Longer than
    /// the Hunter's slash, and lower.
    /// </summary>
    internal sealed class VoidChargeReach : MonoBehaviour
    {
        private sealed class Box
        {
            public PolygonCollider2D Poly;
            public Vector2[] Original;
            public Vector2[] Applied;
        }

        private readonly List<Box> _boxes = new List<Box>();
        private bool _logged;

        public static void Attach(GameObject go)
        {
            if (go != null && go.GetComponent<VoidChargeReach>() == null)
                go.AddComponent<VoidChargeReach>();
        }

        private void Awake()
        {
            foreach (DamageEnemies d in GetComponentsInChildren<DamageEnemies>(includeInactive: true))
            {
                var poly = d.GetComponent<PolygonCollider2D>();
                if (poly != null)
                    _boxes.Add(new Box { Poly = poly, Original = poly.points });
                else
                    Plugin.Log.LogWarning($"Charged slash damager '{d.name}' has no polygon " +
                                          $"({d.GetComponent<Collider2D>()?.GetType().Name ?? "no collider"}); its reach is left as it is.");
            }
        }

        private void OnEnable() => Fit();
        private void LateUpdate() => Fit();

        private void OnDisable()
        {
            if (!Patched.CrestEquipped)
                Restore();
        }

        private void Restore()
        {
            foreach (Box b in _boxes)
            {
                if (b.Poly != null && b.Applied != null)
                {
                    b.Poly.points = b.Original;
                    b.Applied = null;
                }
            }
        }

        private void Fit()
        {
            HeroController hero = HeroController.instance;
            if (hero == null || !Patched.CrestEquipped || !Plugin.TendrilSwing.Value || Plugin.ChargeReach.Value <= 0f)
            {
                Restore();
                return;
            }
            float reach = Mathf.Max(3f, Plugin.ChargeReach.Value);
            float half = Mathf.Max(0.2f, Plugin.ChargeWidth.Value * 0.5f);
            float y = -0.4f;                       // the middle of the loops
            // forward is -x for her: the bundle of whips - full height where
            // the loops stand, drawn in to the curl at the tip
            var shape = new[]
            {
                new Vector2(0.3f, y + half * 0.8f), new Vector2(-reach * 0.55f, y + half),
                new Vector2(-reach * 0.9f, y + half * 0.8f), new Vector2(-reach, y + half * 0.2f),
                new Vector2(-reach, y - half * 0.5f), new Vector2(-reach * 0.85f, y - half),
                new Vector2(0.3f, y - half),
            };
            foreach (Box b in _boxes)
            {
                if (b.Poly == null)
                    continue;
                Transform t = b.Poly.transform;
                var pts = new Vector2[shape.Length];
                bool same = b.Applied != null;
                for (int i = 0; i < shape.Length; i++)
                {
                    Vector2 local = t.InverseTransformPoint(hero.transform.TransformPoint(shape[i]));
                    pts[i] = local - b.Poly.offset;
                    if (same && (pts[i] - b.Applied[i]).sqrMagnitude > 0.0004f)
                        same = false;
                }
                // only when it has moved: rewriting a live collider every
                // frame would make it re-enter everything it is touching
                if (same)
                    continue;
                b.Poly.points = pts;
                b.Applied = pts;
            }
            if (!_logged && Plugin.LogSlashes.Value)
            {
                _logged = true;
                Plugin.Log.LogInfo($"[swing] charged slash reshaped: {_boxes.Count} hitbox(es), reach {reach:0.0}, width {half * 2f:0.0}");
            }
        }
    }
}
