using System.Collections.Generic;
using HarmonyLib;
using UnityEngine;

namespace SisterOfTheVoid
{
    /// <summary>
    /// Drinking the void.
    ///
    /// A black-threaded enemy's void attack is not part of its own moves:
    /// BlackThreadState picks one, darkens the enemy, and switches on an
    /// attack object parented to it (DoAttack), which it will also switch
    /// off again on request (CancelAttack). So while Hornet binds, any such
    /// attack that is out - or comes out - near her is cancelled: it breaks
    /// up into motes, and the motes are hers.
    ///
    /// They rise off where the attack was, hang, gather, and then run to
    /// the silk spool in the corner of the screen - and only as they arrive
    /// does the spool fill, a thread at a time. Hollow Knight's soul totems
    /// pay out the same way: the reward is seen travelling.
    /// </summary>
    internal static class VoidAbsorb
    {
        private static readonly AccessTools.FieldRef<BlackThreadState, GameObject> ActiveAttack =
            AccessTools.FieldRefAccess<BlackThreadState, GameObject>("activeAttack");

        private struct Wisp
        {
            public Vector3 From, Hang, Pos;
            public float T, Delay, Rise, Run, Size, Bow;
            public float Silk;
        }

        private static readonly List<Wisp> _wisps = new List<Wisp>();
        private static ParticleSystem _ps;
        private static ParticleSystem.Particle[] _buf = new ParticleSystem.Particle[64];
        private static float _silkOwed, _nextScan;
        private static bool _paidThisBind, _wasBinding;

        /// <summary>Debug: let the next drink pay again without a new bind.</summary>
        public static void Rearm() => _paidThisBind = false;

        /// <summary>Called every frame.</summary>
        public static void Tick(HeroController hero)
        {
            if (hero == null)
            {
                _wisps.Clear();
                return;
            }
            bool binding = Patched.CrestEquipped && hero.cState.isBinding;
            if (binding && !_wasBinding)
            {
                _paidThisBind = false;
                _nextScan = 0f;
            }
            _wasBinding = binding;
            if (binding && Time.time >= _nextScan)
            {
                _nextScan = Time.time + 0.08f;
                Scan(hero);
            }
            Fly(hero);
        }

        private static void Scan(HeroController hero)
        {
            float range = Mathf.Max(1f, Plugin.DrinkRange.Value);
            Vector2 at = hero.transform.position;
            foreach (BlackThreadState state in Object.FindObjectsOfType<BlackThreadState>())
            {
                if (state == null || !state.IsVisiblyThreaded)
                    continue;
                GameObject attack = ActiveAttack(state);
                if (attack == null || !attack.activeInHierarchy)
                    continue;
                Bounds b = BoundsOf(attack, state.transform.position);
                if (((Vector2)b.ClosestPoint(at) - at).sqrMagnitude > range * range)
                    continue;
                state.CancelAttack();
                Drink(hero, b);
                if (Plugin.LogSlashes.Value)
                    Plugin.Log.LogInfo($"[bind] drank '{attack.name}' of {state.name}");
            }
        }

        private static Bounds BoundsOf(GameObject attack, Vector3 fallback)
        {
            bool any = false;
            var b = new Bounds(fallback, Vector3.one);
            foreach (Renderer r in attack.GetComponentsInChildren<Renderer>())
            {
                if (!r.enabled || r is ParticleSystemRenderer)
                    continue;
                if (!any) { b = r.bounds; any = true; }
                else b.Encapsulate(r.bounds);
            }
            if (!any)
            {
                foreach (Collider2D c in attack.GetComponentsInChildren<Collider2D>())
                {
                    if (!any) { b = c.bounds; any = true; }
                    else b.Encapsulate(c.bounds);
                }
            }
            // some attacks span the room; the motes should come from near it, not from everywhere
            b.extents = Vector3.Min(b.extents, new Vector3(5f, 3.5f, 0f));
            return b;
        }

        /// <summary>
        /// An attack has been taken apart over `where`. The first one of a
        /// bind pays silk; any more in the same bind are cancelled all the
        /// same, but only spatter.
        /// </summary>
        public static void Drink(HeroController hero, Bounds where)
        {
            PlayerData pd = hero.playerData;
            float silk = 0f;
            if (!_paidThisBind)
            {
                _paidThisBind = true;
                silk = Mathf.CeilToInt(pd.CurrentSilkMax * Mathf.Clamp01(Plugin.DrinkSilk.Value));
            }
            VoidParticles.Shatter(where, 26);
            if (silk <= 0f)
                return;

            const int count = 26;
            for (int i = 0; i < count; i++)
            {
                var from = new Vector3(
                    where.center.x + Random.Range(-where.extents.x, where.extents.x),
                    where.center.y + Random.Range(-where.extents.y, where.extents.y),
                    hero.transform.position.z);
                // up and a little outward, to hang over where it was
                Vector3 hang = from + new Vector3(Random.Range(-0.9f, 0.9f), Random.Range(0.8f, 2.1f), 0f);
                _wisps.Add(new Wisp
                {
                    From = from, Hang = hang, Pos = from,
                    T = 0f,
                    Delay = Random.Range(0f, 0.22f),
                    Rise = Random.Range(0.38f, 0.55f),
                    Run = Random.Range(0.42f, 0.6f),
                    Size = Random.value < 0.3f ? Random.Range(0.26f, 0.38f) : Random.Range(0.14f, 0.24f),
                    Bow = Random.Range(-1.6f, 1.6f),
                    Silk = silk / count,
                });
            }
        }

        /// <summary>Where the silk spool is, as a point in the world under the main camera.</summary>
        private static Vector3 Spool(HeroController hero)
        {
            GameCameras cams = GameCameras.instance;
            Camera main = cams != null ? cams.mainCamera : Camera.main;
            if (main == null)
                return hero.transform.position + new Vector3(-8f, 5f, 0f);
            var vp = new Vector3(0.1f, 0.88f, 0f);
            if (cams != null && cams.hudCamera != null && VoidHud.SpoolPoint(out Vector3 hudPoint))
                vp = cams.hudCamera.WorldToViewportPoint(hudPoint);
            vp.z = hero.transform.position.z - main.transform.position.z;
            return main.ViewportToWorldPoint(vp);
        }

        private static void Fly(HeroController hero)
        {
            if (_wisps.Count == 0)
            {
                if (_ps != null && _ps.particleCount > 0)
                    _ps.SetParticles(_buf, 0);
                return;
            }
            if (_ps == null)
                _ps = VoidParticles.Loose("Void Wisps");
            if (_ps == null)
            {
                // nothing to draw them with: pay at once rather than never
                foreach (Wisp w in _wisps) _silkOwed += w.Silk;
                _wisps.Clear();
                Pay(hero, flush: true);
                return;
            }

            Vector3 spool = Spool(hero);
            float dt = Time.deltaTime;
            bool arrived = false;
            for (int i = _wisps.Count - 1; i >= 0; i--)
            {
                Wisp w = _wisps[i];
                w.T += dt;
                float t = w.T - w.Delay;
                if (t <= 0f)
                {
                    w.Pos = w.From;
                }
                else if (t < w.Rise)
                {
                    // out of the attack: quick, then slowing to a hang
                    float k = t / w.Rise;
                    w.Pos = Vector3.Lerp(w.From, w.Hang, 1f - (1f - k) * (1f - k));
                }
                else
                {
                    // the run to the spool: slow off the mark, then gone
                    float k = (t - w.Rise) / w.Run;
                    if (k >= 1f)
                    {
                        _silkOwed += w.Silk;
                        arrived = true;
                        _wisps.RemoveAt(i);
                        continue;
                    }
                    float e = k * k * (0.35f + 0.65f * k);
                    Vector3 line = Vector3.Lerp(w.Hang, spool, e);
                    Vector3 across = Vector3.Cross((spool - w.Hang).normalized, Vector3.forward);
                    w.Pos = line + across * (w.Bow * Mathf.Sin(k * Mathf.PI) * (1f - k));
                }
                _wisps[i] = w;
            }

            if (_buf.Length < _wisps.Count)
                _buf = new ParticleSystem.Particle[Mathf.NextPowerOfTwo(_wisps.Count)];
            for (int i = 0; i < _wisps.Count; i++)
            {
                Wisp w = _wisps[i];
                float t = w.T - w.Delay;
                float grow = Mathf.Clamp01(t / 0.12f);
                float k = Mathf.Clamp01((t - w.Rise) / w.Run);
                _buf[i] = new ParticleSystem.Particle
                {
                    position = w.Pos,
                    startColor = Color.black,
                    startSize = w.Size * grow * Mathf.Lerp(1f, 0.55f, k * k),
                    startLifetime = 1f,
                    remainingLifetime = 1f,
                };
            }
            if (!_ps.isPlaying)
                _ps.Play();
            _ps.SetParticles(_buf, _wisps.Count);
            if (arrived)
                Pay(hero, flush: _wisps.Count == 0);
        }

        private static void Pay(HeroController hero, bool flush)
        {
            int whole = flush ? Mathf.RoundToInt(_silkOwed) : Mathf.FloorToInt(_silkOwed);
            if (whole > 0)
            {
                _silkOwed -= whole;
                hero.AddSilk(whole, heroEffect: false);
                VoidHud.Pulse();
            }
            if (flush)
                _silkOwed = 0f;
        }
    }
}
