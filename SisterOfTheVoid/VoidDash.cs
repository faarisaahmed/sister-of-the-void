using System;
using System.Collections.Generic;
using HarmonyLib;
using HutongGames.PlayMaker;
using UnityEngine;

namespace SisterOfTheVoid
{
    /// <summary>
    /// The crest's own sprint attack, in two halves.
    ///
    /// The first is the Reaper's rising slash made smaller: a beat of
    /// wind-up, then she is carried forward and up off the ground with the
    /// swing, about half as high as the Reaper goes. The second is offered
    /// only if the first struck an enemy, as the Wanderer's is, and only
    /// while she is still in the air from it: attack again and she is
    /// thrown up and back off the enemy and then down at it, needle first,
    /// the way the Wanderer follows its own sprint attack - and like that
    /// one it bounces her off what it hits.
    ///
    /// Sprint attacks are run by the hero's Sprint state machine, which
    /// picks a branch per crest by asking, one after another, whether the
    /// Reaper, Wanderer, Beast, Architect or Shaman crest is on, and falls
    /// through to the Hunter's lunge. This adds a question ahead of those
    /// and two states of its own. Each state is a single action written
    /// here, doing by hand what the vanilla states do with a dozen stock
    /// actions apiece - the numbers are theirs, read out of the game's
    /// state machine:
    ///
    ///   Reaper Antic   play "Dash Upper Antic", velocity x0.65 a step
    ///   Reaper Upper   gravity off, slash, 50 forward decaying x0.85 a
    ///                  step, climb on a curve 2.5 -> 25 -> 7 over 0.3s
    ///   Reaper End     leave at 7 upward, gravity on, recovery pose
    ///
    ///   RecoilStab Antic   stop dead, play "Wanderer RecoilStab"
    ///   RecoilStab Dash    at its first event: 45 forward, 15 down
    ///   RecoilStab Attack  at its second: slash, velocity x0.9 a step,
    ///                      and on a hit the sprint attack's bounce
    ///
    /// The slashes are copies of those two crests' own, so their hitboxes
    /// and timing are vanilla; only what is drawn over them is the crest's.
    /// </summary>
    internal static class VoidDash
    {
        public const string RiseName = "Void DashUpper";
        public const string DiveName = "Void RecoilStab";

        public const string AnticClip = "Dash Upper Antic";
        public const string RiseClip = "Dash Upper";
        public const string DiveClip = "Wanderer RecoilStab";
        public const string RecoilClip = "Wanderer DashRecoil";

        /// <summary>What the rise last struck: the dive is aimed back at it.</summary>
        public static GameObject Struck;

        private const string RiseState = "Void Rise";
        private const string DiveState = "Void Dive";
        private const string RiseEvent = "VOID RISE";
        private const string DiveEvent = "VOID DIVE";

        private static GameObject _rise, _dive;
        private static HeroController _installedOn;
        private static float _windowUntil = -1f;

        public static NailSlash RiseSlash => _rise != null ? _rise.GetComponent<NailSlash>() : null;
        public static NailSlash DiveSlash => _dive != null ? _dive.GetComponent<NailSlash>() : null;

        public static bool Ready => _rise != null && _dive != null;

        public static void Build(HeroController hero, Transform root,
                                 HeroController.ConfigGroup wanderer, HeroController.ConfigGroup reaper)
        {
            if (!Plugin.VoidDashAttack.Value || hero == null || _installedOn == hero)
                return;
            Transform attacks = hero.transform.Find("Attacks");
            Transform riseSrc = attacks != null ? attacks.Find("Scythe/DashUpper Slash") : null;
            Transform diveSrc = attacks != null ? attacks.Find("Wanderer/RecoilStab") : null;
            if (riseSrc == null || diveSrc == null || hero.sprintFSM == null)
            {
                Plugin.Log.LogWarning("Could not find the slashes to build the void sprint attack from; it stays the Hunter's.");
                return;
            }

            _rise = UnityEngine.Object.Instantiate(riseSrc.gameObject, root);
            _rise.name = RiseName;
            _dive = UnityEngine.Object.Instantiate(diveSrc.gameObject, root);
            _dive.name = DiveName;
            HitboxOutline.Attach(_rise);
            HitboxOutline.Attach(_dive);

            Install(hero.sprintFSM.Fsm);
            _installedOn = hero;
            Plugin.Log.LogInfo("Void sprint attack built.");
        }

        private static void Install(Fsm fsm)
        {
            if (fsm.GetState(RiseState) != null)
                return;
            FsmState start = fsm.GetState("Start Attack");
            FsmState idle = fsm.GetState("Idle");
            FsmState regain = fsm.GetState("Regain Control Normal");
            if (start == null || idle == null || regain == null)
            {
                Plugin.Log.LogWarning("The Sprint state machine is not laid out as expected - game update? " +
                                      "The sprint attack stays the Hunter's.");
                _rise = _dive = null;
                return;
            }

            var dive = new FsmState(fsm) { Name = DiveState };
            var rise = new FsmState(fsm) { Name = RiseState };

            var states = new List<FsmState>(fsm.States) { rise, dive };
            fsm.States = states.ToArray();

            SetActions(dive, new VoidDiveAction());
            dive.Transitions = new[] { To(FsmEvent.Finished, regain) };
            SetActions(rise, new VoidRiseAction { Dive = FsmEvent.GetFsmEvent(DiveEvent) });
            rise.Transitions = new[] { To(FsmEvent.Finished, regain), To(FsmEvent.GetFsmEvent(DiveEvent), dive) };

            // Ahead of the vanilla crest checks, so it is asked first.
            var actions = new List<FsmStateAction>(start.Actions);
            int at = actions.FindIndex(a => a != null && a.GetType().Name == "CheckIfCrestEquipped");
            if (at < 0)
                at = actions.Count;
            var ask = new VoidCrestBranch { Send = FsmEvent.GetFsmEvent(RiseEvent) };
            actions.Insert(at, ask);
            start.Actions = actions.ToArray();
            ask.Init(start);
            start.Transitions = Append(start.Transitions, To(FsmEvent.GetFsmEvent(RiseEvent), rise));

            idle.Transitions = Append(idle.Transitions, To(FsmEvent.GetFsmEvent(DiveEvent), dive));
        }

        private static void SetActions(FsmState state, params FsmStateAction[] actions)
        {
            state.Actions = actions;
            foreach (FsmStateAction a in actions)
                a.Init(state);
        }

        private static FsmTransition To(FsmEvent on, FsmState state) => new FsmTransition
        {
            FsmEvent = on,
            ToState = state.Name,
            ToFsmState = state,
        };

        private static FsmTransition[] Append(FsmTransition[] list, FsmTransition t)
        {
            var grown = new List<FsmTransition>(list ?? new FsmTransition[0]) { t };
            return grown.ToArray();
        }

        /// <summary>The rise is over: for a moment, attack means the dive.</summary>
        public static void OpenWindow() =>
            _windowUntil = Time.time + Mathf.Max(0f, Plugin.DashFollowWindow.Value);

        public static void CloseWindow() => _windowUntil = -1f;

        /// <summary>
        /// An attack has been asked for. If the window is open and the
        /// Sprint machine is at rest to take it, it becomes the dive.
        /// </summary>
        public static bool TryFollowUp(HeroController hero)
        {
            if (Time.time > _windowUntil || !Ready || hero != _installedOn || hero.sprintFSM == null)
                return false;
            if (hero.cState.onGround || hero.sprintFSM.ActiveStateName != "Idle")
                return false;
            CloseWindow();
            hero.sprintFSM.SendEvent(DiveEvent);
            return true;
        }

        /// <summary>
        /// The vanilla states slow her by multiplying her speed once a
        /// physics step (50 a second). This is the same slowing for however
        /// long the last frame took, so it does not need the machine to be
        /// run on the physics clock.
        /// </summary>
        internal static float Decay(float perStep) => Mathf.Pow(perStep, Time.deltaTime / 0.02f);

        internal static void Play(HeroController hero, string clipName, out float length)
        {
            length = 0.1f;
            var animator = hero.GetComponent<tk2dSpriteAnimator>();
            tk2dSpriteAnimationClip clip = hero.AnimCtrl != null ? hero.AnimCtrl.GetClip(clipName) : null;
            if (animator == null || clip == null)
                return;
            animator.Play(clip);
            if (clip.fps > 0f && clip.frames != null)
                length = clip.frames.Length / clip.fps;
        }

        internal static bool AttackPressed()
        {
            var gm = GameManager.instance;
            var input = gm != null ? gm.inputHandler : null;
            return input != null && input.inputActions != null && input.inputActions.Attack.WasPressed;
        }

        internal static bool Held(bool left)
        {
            var gm = GameManager.instance;
            var input = gm != null ? gm.inputHandler : null;
            if (input == null || input.inputActions == null)
                return false;
            return left ? input.inputActions.Left.IsPressed : input.inputActions.Right.IsPressed;
        }
    }

    /// <summary>Sends the Sprint machine down the crest's branch when the crest is on.</summary>
    internal sealed class VoidCrestBranch : FsmStateAction
    {
        public FsmEvent Send;

        public override void OnEnter()
        {
            if (Patched.CrestEquipped && Plugin.VoidDashAttack.Value && VoidDash.Ready)
                Fsm.Event(Send);
            Finish();
        }
    }

    /// <summary>The rising slash.</summary>
    internal sealed class VoidRiseAction : FsmStateAction
    {
        public FsmEvent Dive;

        // The Reaper's climb: upward speed against time, as a share of 0.3s.
        private static readonly AnimationCurve Climb = new AnimationCurve(
            new Keyframe(0f, 2.5f, 0f, 0f), new Keyframe(0.35f, 25f, 0f, 0f), new Keyframe(1f, 7f, 0f, 0f));
        private const float ClimbTime = 0.3f;

        private HeroController _hero;
        private Rigidbody2D _body;
        private NailSlash _slash;
        private DamageEnemies _damager;
        private bool _rising, _done, _queued, _hit;
        private float _t, _length;

        public override void OnEnter()
        {
            _hero = HeroController.instance;
            _body = _hero != null ? _hero.GetComponent<Rigidbody2D>() : null;
            _slash = VoidDash.RiseSlash;
            _rising = _done = _queued = _hit = false;
            _t = 0f;
            if (_hero == null || _body == null || _slash == null)
            {
                _done = true;
                Finish();
                return;
            }
            VoidDash.CloseWindow();
            VoidDash.Play(_hero, VoidDash.AnticClip, out _length);
            _hero.SetAllowRecoilWhileRelinquished(true);
        }

        public override void OnUpdate()
        {
            if (_done)
                return;
            _t += Time.deltaTime;
            Vector2 v = _body.linearVelocity;
            if (!_rising)
            {
                _body.linearVelocity = v * VoidDash.Decay(0.65f);
                if (_t >= _length)
                    StartRise();
                return;
            }
            if (_t > 0.05f && VoidDash.AttackPressed())
                _queued = true;

            float lift = Mathf.Max(0f, Plugin.DashRise.Value);
            v.x *= VoidDash.Decay(0.85f);
            v.y = Climb.Evaluate(Mathf.Clamp01(_t / ClimbTime)) * lift;
            _body.linearVelocity = v;
            if (_t >= _length)
                End();
        }

        private void StartRise()
        {
            _rising = true;
            _t = 0f;
            _hero.AffectedByGravity(false);
            _damager = _slash.EnemyDamager;
            if (_damager != null)
            {
                _damager.SetDirectionByHeroFacing();
                _damager.DamagedEnemy -= OnHit;
                _damager.DamagedEnemy += OnHit;
                _damager.DamagedEnemyGameObject -= OnStruck;
                _damager.DamagedEnemyGameObject += OnStruck;
            }
            VoidDash.Struck = null;
            _slash.StartSlash();
            Vector2 v = _body.linearVelocity;
            // she faces left at a positive scale
            v.x = (_hero.transform.localScale.x > 0f ? -1f : 1f) * Mathf.Max(0f, Plugin.DashCarry.Value);
            _body.linearVelocity = v;
            _hero.cState.onGround = false;
            VoidDash.Play(_hero, VoidDash.RiseClip, out _length);
        }

        private void OnHit() => _hit = true;

        private void OnStruck(GameObject enemy) => VoidDash.Struck = enemy;

        private void End()
        {
            _done = true;
            float lift = Mathf.Max(0f, Plugin.DashRise.Value);
            _body.linearVelocity = new Vector2(_body.linearVelocity.x, 7f * Mathf.Lerp(1f, lift, 0.5f));
            _hero.AffectedByGravity(true);
            _hero.SetAllowRecoilWhileRelinquished(false);
            // the dive is the answer to a hit: a rise that cut only air ends there
            if (_queued && _hit)
            {
                Fsm.Event(Dive);
                return;
            }
            _hero.SetStartFromReaperUpperslash();
            if (_hit)
                VoidDash.OpenWindow();
            Finish();
        }

        public override void OnExit()
        {
            if (_damager != null)
            {
                _damager.DamagedEnemy -= OnHit;
                _damager.DamagedEnemyGameObject -= OnStruck;
            }
            // knocked out of it: put back what the rise had switched off
            if (!_done && _hero != null)
            {
                _hero.AffectedByGravity(true);
                _hero.SetAllowRecoilWhileRelinquished(false);
                if (_slash != null && _rising)
                    _slash.CancelAttack();
            }
            _done = true;
        }
    }

    /// <summary>
    /// The dive that follows it, in the Wanderer's four beats: thrown
    /// back off the enemy (Wanderer Recoil: 20 up, 30 back, slowing
    /// x0.85 a step - here with most of the lift taken out), a held breath (RecoilStab Antic), the throw (45
    /// forward, 15 down) and the strike, which bounces her clear.
    ///
    /// The first beat is what keeps her out of the enemy. The rise carries
    /// her forward onto whatever it hit; a dive thrown from there starts
    /// inside it and she takes the touch. Thrown from four units back the
    /// needle arrives first and the bounce lifts her before she does.
    /// </summary>
    internal sealed class VoidDiveAction : FsmStateAction
    {
        private const float RecoilTime = 0.15f;

        private HeroController _hero;
        private Rigidbody2D _body;
        private NailSlash _slash;
        private tk2dSpriteAnimator _animator;
        private DamageEnemies _damager;
        private int _stage;         // -1 thrown back, 0 wind-up, 1 thrown, 2 striking
        private bool _done, _hit;
        private float _t, _length;

        public override void OnEnter()
        {
            _hero = HeroController.instance;
            _body = _hero != null ? _hero.GetComponent<Rigidbody2D>() : null;
            _animator = _hero != null ? _hero.GetComponent<tk2dSpriteAnimator>() : null;
            _slash = VoidDash.DiveSlash;
            _stage = -1;
            _done = _hit = false;
            _t = 0f;
            if (_hero == null || _body == null || _slash == null)
            {
                _done = true;
                Finish();
                return;
            }
            VoidDash.CloseWindow();
            _hero.RelinquishControlNotVelocity();
            _hero.StopAnimationControl();
            _hero.AffectedByGravity(false);
            _hero.cState.onGround = false;

            // towards a held direction, as the Wanderer's turns; otherwise
            // back at what the rise struck, which she may have been carried past
            bool left = VoidDash.Held(left: true), right = VoidDash.Held(left: false);
            if (left != right)
            {
                if (left) _hero.FaceLeft(); else _hero.FaceRight();
            }
            else if (VoidDash.Struck != null && VoidDash.Struck.activeInHierarchy)
            {
                float dx = VoidDash.Struck.transform.position.x - _hero.transform.position.x;
                if (dx < -0.1f) _hero.FaceLeft();
                else if (dx > 0.1f) _hero.FaceRight();
            }

            _damager = _slash.EnemyDamager;
            if (_damager != null)
            {
                _damager.DamagedEnemy -= OnHit;
                _damager.DamagedEnemy += OnHit;
            }
            // back as the Wanderer goes, but barely up: she is already in the
            // air from the rise, and the dive is meant to put her back down
            float k = Mathf.Max(0f, Plugin.DashRecoil.Value);
            float lift = Mathf.Max(0f, Plugin.DashRecoilLift.Value);
            _body.linearVelocity = new Vector2(-Facing() * 30f * k, 20f * lift);
            VoidDash.Play(_hero, VoidDash.RecoilClip, out _);
        }

        // she faces left at a positive scale
        private float Facing() => _hero.transform.localScale.x > 0f ? -1f : 1f;

        private void OnHit() => _hit = true;

        public override void OnUpdate()
        {
            if (_done)
                return;
            _t += Time.deltaTime;
            if (_stage == -1)
            {
                _body.linearVelocity *= VoidDash.Decay(0.85f);
                if (_t < RecoilTime)
                    return;
                _stage = 0;
                _t = 0f;
                _body.linearVelocity = Vector2.zero;
                VoidDash.Play(_hero, VoidDash.DiveClip, out _length);
                return;
            }
            // the pose's own two events fall on its third and fourth frames
            float frame = _animator != null && _animator.CurrentClip != null && _animator.CurrentClip.fps > 0f
                ? 1f / _animator.CurrentClip.fps : 0.05f;
            if (_stage == 0 && _t >= frame * 2f)
            {
                _stage = 1;
                _body.linearVelocity = new Vector2(Facing() * 45f, -15f);
            }
            if (_stage == 1 && _t >= frame * 3f)
            {
                _stage = 2;
                if (_damager != null)
                    _damager.SetDirectionByHeroFacing();
                _slash.StartSlash();
            }
            if (_stage == 2)
                _body.linearVelocity *= VoidDash.Decay(0.9f);
            if (_stage == 2 && _hit)
            {
                _done = true;
                _slash.CancelAttack();
                // stop where the needle landed rather than follow it in
                _body.linearVelocity = new Vector2(0f, _body.linearVelocity.y);
                _hero.AffectedByGravity(true);
                // the short bounce, the one the game gives under a low roof:
                // enough to lift her clear, not enough to send her back up
                _hero.SetStartWithDownSpikeBounceShort();
                _hero.StartDownspikeInvulnerabilityLong();
                if (Plugin.LogSlashes.Value)
                    Plugin.Log.LogInfo("[dash] dive struck: bounce");
                Finish();
                return;
            }
            if (_t >= _length)
            {
                _done = true;
                _hero.AffectedByGravity(true);
                Finish();
            }
        }

        public override void OnExit()
        {
            if (_damager != null)
                _damager.DamagedEnemy -= OnHit;
            if (_hero != null)
                _hero.AffectedByGravity(true);
            if (!_done && _slash != null && _stage == 2)
                _slash.CancelAttack();
            _done = true;
        }
    }
}
