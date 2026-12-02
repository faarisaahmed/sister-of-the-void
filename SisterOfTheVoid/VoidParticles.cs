using System.Collections.Generic;
using UnityEngine;

namespace SisterOfTheVoid
{
    /// <summary>
    /// Droplets of void: flung off a swing, knocked out of whatever it hits,
    /// and drifting up off Hornet while she is in the Void.
    ///
    /// Hollow Knight draws void this way everywhere - the Shade, the Abyss,
    /// the Pure Vessel's arena - as plain black beads, hard-edged, no glow.
    /// Two particle systems cover it: one that falls, for anything thrown,
    /// and one that floats, for the state.
    /// </summary>
    internal static class VoidParticles
    {
        private static ParticleSystem _spray;   // thrown: falls
        private static ParticleSystem _motes;   // shed: rises
        private static Material _material;
        private static int _sortLayer;
        private static int _sortOrder;
        private static float _moteDebt;

        /// <summary>Draw with the hero, so nothing sorts behind the scenery.</summary>
        public static void MatchSorting(Renderer like)
        {
            _sortLayer = like.sortingLayerID;
            _sortOrder = like.sortingOrder;
            if (_material == null && like.sharedMaterial != null)
                _material = like.sharedMaterial;
        }

        /// <summary>
        /// Until her first swing nothing has said what to draw with; take
        /// it from her directly, so a bind before any attack still shows.
        /// </summary>
        private static void Prime()
        {
            if (_material != null)
                return;
            HeroController hero = HeroController.instance;
            var mesh = hero != null ? hero.GetComponent<MeshRenderer>() : null;
            if (mesh != null)
                MatchSorting(mesh);
        }

        private static bool Ensure()
        {
            Prime();
            if (!Plugin.VoidDroplets.Value || _material == null)
                return false;
            if (_spray == null)
                _spray = Build("Void Spray", gravity: 2.2f);
            if (_motes == null)
                _motes = Build("Void Motes", gravity: -0.12f);
            return true;
        }

        private static ParticleSystem Build(string name, float gravity)
        {
            var go = new GameObject("SisterOfTheVoid " + name);
            Object.DontDestroyOnLoad(go);
            var ps = go.AddComponent<ParticleSystem>();
            ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);

            var main = ps.main;
            main.playOnAwake = false;
            main.loop = false;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.gravityModifier = gravity;
            main.maxParticles = 256;
            main.startColor = Color.black;

            var emission = ps.emission;
            emission.enabled = false;
            var shape = ps.shape;
            shape.enabled = false;

            // beads shrink away to nothing rather than fading: void has no
            // half-tones in Hollow Knight
            var size = ps.sizeOverLifetime;
            size.enabled = true;
            size.size = new ParticleSystem.MinMaxCurve(1f, new AnimationCurve(
                new Keyframe(0f, 1f), new Keyframe(0.55f, 0.85f), new Keyframe(1f, 0f)));

            var renderer = go.GetComponent<ParticleSystemRenderer>();
            renderer.renderMode = ParticleSystemRenderMode.Billboard;
            renderer.material = new Material(_material) { mainTexture = Dot() };
            renderer.sortingLayerID = _sortLayer;
            renderer.sortingOrder = _sortOrder + 1;
            ps.Play();
            return ps;
        }

        /// <summary>A system with nothing acting on it, for motes steered by hand.</summary>
        public static ParticleSystem Loose(string name)
        {
            Prime();
            if (!Plugin.VoidDroplets.Value || _material == null)
                return null;
            ParticleSystem ps = Build(name, gravity: 0f);
            var size = ps.sizeOverLifetime;
            size.enabled = false;
            return ps;
        }

        /// <summary>Something made of void comes apart: beads thrown off all over it.</summary>
        public static void Shatter(Bounds where, int count)
        {
            if (!Ensure())
                return;
            for (int i = 0; i < count; i++)
            {
                var pos = new Vector3(where.center.x + Random.Range(-where.extents.x, where.extents.x),
                                      where.center.y + Random.Range(-where.extents.y, where.extents.y), where.center.z);
                Vector2 d = Random.insideUnitCircle;
                if (Random.value < 0.5f)
                    Emit(_spray, pos, d * Random.Range(1.5f, 6f) + Vector2.up * Random.Range(1f, 3f),
                         Random.Range(0.07f, 0.2f), Random.Range(0.3f, 0.6f));
                else
                    Emit(_motes, pos, d * 0.8f + Vector2.up * Random.Range(0.6f, 1.8f),
                         Random.Range(0.06f, 0.15f), Random.Range(0.5f, 0.9f));
            }
        }

        /// <summary>A hard-edged disc; the engine tints it black.</summary>
        internal static Texture2D Dot()
        {
            const int n = 32;
            var tex = new Texture2D(n, n, TextureFormat.RGBA32, mipChain: false)
            {
                filterMode = FilterMode.Bilinear,
                wrapMode = TextureWrapMode.Clamp,
                hideFlags = HideFlags.HideAndDontSave,
            };
            var px = new Color32[n * n];
            float c = (n - 1) / 2f, r = n / 2f - 1.5f;
            for (int y = 0; y < n; y++)
            {
                for (int x = 0; x < n; x++)
                {
                    float d = Mathf.Sqrt((x - c) * (x - c) + (y - c) * (y - c));
                    byte a = (byte)(255f * Mathf.Clamp01(r - d + 0.5f));
                    px[y * n + x] = new Color32(255, 255, 255, a);
                }
            }
            tex.SetPixels32(px);
            tex.Apply();
            return tex;
        }

        private static void Emit(ParticleSystem ps, Vector3 pos, Vector2 vel, float size, float life)
        {
            var p = new ParticleSystem.EmitParams
            {
                position = pos,
                velocity = vel,
                startSize = size,
                startLifetime = life,
                startColor = Color.black,
            };
            ps.Emit(p, 1);
        }

        /// <summary>
        /// Flecks thrown off the tendrils along the swing. `spin` is which
        /// way the lash is travelling across its arc (+1 / -1, 0 for a
        /// straight thrust), so the beads are flung the way it is moving.
        /// </summary>
        public static void Swing(Transform hero, Vector2 localRoot, Vector2 localDir, float reach, int count, float spin)
        {
            if (!Ensure())
                return;
            // TransformVector, not TransformDirection: she turns round by
            // flipping her scale, and TransformDirection ignores scale - it
            // threw the droplets out of her back whenever she faced right.
            Vector2 dir = ((Vector2)hero.TransformVector(localDir)).normalized;
            Vector2 perp = ((Vector2)hero.TransformVector(new Vector2(-localDir.y, localDir.x))).normalized;
            Vector3 origin = hero.TransformPoint(localRoot);
            int n = count + Random.Range(-2, 3);
            for (int i = 0; i < n; i++)
            {
                float along = Random.Range(0.3f, 1.05f) * reach;
                Vector3 pos = origin + (Vector3)(dir * along + perp * Random.Range(-0.7f, 0.7f));
                Vector2 vel = dir * Random.Range(1.5f, 8f)
                              + perp * (spin * Random.Range(1f, 6f) + Random.Range(-2f, 2f))
                              + Vector2.up * Random.Range(0f, 2.5f);
                // mostly fine beads, with the odd fat drop among them
                float size = Random.value < 0.2f ? Random.Range(0.16f, 0.27f) : Random.Range(0.05f, 0.14f);
                Emit(_spray, pos, vel, size, Random.Range(0.25f, 0.6f));
            }
            // and a few that just hang where the lash passed
            for (int i = 0; i < n / 3; i++)
            {
                Vector3 pos = origin + (Vector3)(dir * Random.Range(0.4f, 1f) * reach
                                                        + perp * Random.Range(-0.8f, 0.8f));
                Emit(_motes, pos, Random.insideUnitCircle * 0.8f, Random.Range(0.05f, 0.12f),
                     Random.Range(0.5f, 0.9f));
            }
        }

        /// <summary>A hit landed: void spatters out of the enemy, away from Hornet.</summary>
        public static void Hit(HeroController hero, Vector3 at)
        {
            if (hero == null || !Patched.CrestEquipped || !Ensure())
                return;
            Vector2 away = ((Vector2)(at - hero.transform.position)).normalized;
            if (away.sqrMagnitude < 0.01f)
                away = Vector2.up;
            var perp = new Vector2(-away.y, away.x);
            int n = Random.Range(11, 17);
            for (int i = 0; i < n; i++)
            {
                Vector2 vel = away * Random.Range(3f, 11f) + perp * Random.Range(-5f, 5f)
                              + Vector2.up * Random.Range(1f, 4f);
                Vector3 pos = at + (Vector3)(Random.insideUnitCircle * 0.35f);
                Emit(_spray, pos, vel, Random.Range(0.07f, 0.2f), Random.Range(0.3f, 0.6f));
            }
        }

        /// <summary>She has started to brim, or bound: a ring of motes off her.</summary>
        public static void EnterBurst(HeroController hero)
        {
            if (hero == null || !Ensure())
                return;
            for (int i = 0; i < 22; i++)
            {
                Vector2 d = Random.insideUnitCircle.normalized;
                Vector3 pos = hero.transform.position + (Vector3)(d * Random.Range(0.2f, 0.7f));
                Emit(_motes, pos, d * Random.Range(1.5f, 5f), Random.Range(0.07f, 0.2f),
                     Random.Range(0.5f, 1.0f));
            }
        }

        private static float _windDebt;

        /// <summary>
        /// Called every frame of a bind, in place of the white glints silk
        /// gives off: void spits out of the winding thread and falls, and
        /// finer beads are drawn in towards her.
        /// </summary>
        public static void BindWind(HeroController hero, bool starting)
        {
            if (hero == null || !Ensure())
                return;
            Vector3 at = hero.transform.position + new Vector3(0f, -0.2f, 0f);
            if (starting)
            {
                _windDebt = 0f;
                Splash(at, 12, 2.5f, 7f);
            }
            _windDebt += Time.deltaTime * 46f;
            while (_windDebt >= 1f)
            {
                _windDebt -= 1f;
                if (Random.value < 0.55f)
                {
                    // spat off the thread: out and up, then it drops
                    float a = Random.Range(20f, 160f) * Mathf.Deg2Rad;
                    var d = new Vector2(Mathf.Cos(a), Mathf.Sin(a));
                    Vector3 pos = at + new Vector3(Random.Range(-0.45f, 0.45f), Random.Range(-0.7f, 0.6f), 0f);
                    float size = Random.value < 0.18f ? Random.Range(0.15f, 0.24f) : Random.Range(0.05f, 0.13f);
                    Emit(_spray, pos, d * Random.Range(2.5f, 7.5f), size, Random.Range(0.3f, 0.6f));
                }
                else
                {
                    // drawn in
                    Vector2 d = Random.insideUnitCircle.normalized;
                    Vector3 pos = at + (Vector3)(d * Random.Range(1.3f, 2.3f));
                    float life = Random.Range(0.25f, 0.4f);
                    Emit(_motes, pos, -d * (Random.Range(1.1f, 1.9f) / life), Random.Range(0.06f, 0.14f), life);
                }
            }
        }

        /// <summary>The bind takes: void bursts off her in every direction and spatters down.</summary>
        public static void BindSplash(HeroController hero)
        {
            if (hero == null || !Ensure())
                return;
            Splash(hero.transform.position, 38, 4f, 13f);
            EnterBurst(hero);
        }

        private static void Splash(Vector3 at, int count, float slow, float fast)
        {
            for (int i = 0; i < count; i++)
            {
                Vector2 d = Random.insideUnitCircle.normalized;
                Vector2 vel = d * Random.Range(slow, fast) + Vector2.up * Random.Range(0.5f, 3.5f);
                Vector3 pos = at + (Vector3)(d * Random.Range(0.1f, 0.5f));
                float size = Random.value < 0.25f ? Random.Range(0.17f, 0.3f) : Random.Range(0.06f, 0.15f);
                Emit(_spray, pos, vel, size, Random.Range(0.35f, 0.7f));
            }
        }

        /// <summary>
        /// Called every frame: she sheds motes while she is void-fed - that is
        /// how the player reads it.
        /// </summary>
        public static void Tick(HeroController hero)
        {
            if (hero == null || !Patched.CrestEquipped || !Ensure())
            {
                _moteDebt = 0f;
                return;
            }
            if (VoidState.Fed)
            {
                _moteDebt += Time.deltaTime * 14f;
                while (_moteDebt >= 1f)
                {
                    _moteDebt -= 1f;
                    Vector3 pos = hero.transform.position
                                  + new Vector3(Random.Range(-0.55f, 0.55f), Random.Range(-1.0f, 0.7f), 0f);
                    var vel = new Vector2(Random.Range(-0.4f, 0.4f), Random.Range(0.4f, 1.4f));
                    Emit(_motes, pos, vel, Random.Range(0.04f, 0.13f), Random.Range(0.6f, 1.2f));
                }
            }
            else
            {
                _moteDebt = 0f;
            }
        }
    }
}
