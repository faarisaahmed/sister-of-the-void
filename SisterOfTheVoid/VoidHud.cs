using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Reflection;
using UnityEngine;

namespace SisterOfTheVoid
{
    /// <summary>
    /// The crest's place in the HUD.
    ///
    /// Every vanilla crest has its own frame round the silk spool, picked by
    /// BindOrbHudFrame from a fixed list of crests; one it does not know gets
    /// the plain frame. So while this crest is on, the plain frame is kept
    /// from drawing and the crest's own is drawn exactly over it - thorned
    /// void coils clutching the spool (tools/make_hud_frame.py). The spool,
    /// the bind light, the silk and the masks are the game's own and are not
    /// touched.
    ///
    /// The frame also carries the crest's state, the way the Wanderer's harp
    /// strings or the Hunter's crescent do. While she is void-fed the coils
    /// go black, a little void shows behind each full mask, and motes drift
    /// up past them - fainter as the charged hits are spent.
    /// </summary>
    internal static class VoidHud
    {
        private const string PlainFrame = "HUD_frame_v02";
        private const float PlainHeight = 1.484f;       // the plain frame at rest, world units

        private static bool _loadTried;
        private static Sprite _rest, _fed, _smudge;
        private static Vector2 _disc;                    // spool centre, from the frame's origin

        private static BindOrbHudFrame _frame;
        private static Renderer _frameRenderer;
        private static tk2dSprite _frameSprite;
        private static SpriteRenderer _overlay;
        private static Transform _health;
        private static ParticleSystem _motes;
        private static readonly List<SpriteRenderer> _smudges = new List<SpriteRenderer>();
        private static readonly List<Transform> _masks = new List<Transform>();
        private static Material _spriteMaterial;

        private static float _nextLook, _blend, _debt, _pulse;
        private static bool _hiding, _wasFed;

        private static string Dir => Path.Combine(
            Path.GetDirectoryName(Assembly.GetExecutingAssembly().Location) ?? ".", "assets", "hud");

        private static bool Load()
        {
            if (_loadTried)
                return _rest != null;
            _loadTried = true;

            var meta = new Dictionary<string, float>();
            string txt = Path.Combine(Dir, "frame.txt");
            if (File.Exists(txt))
            {
                foreach (string line in File.ReadAllLines(txt))
                {
                    int eq = line.IndexOf('=');
                    if (eq > 0 && float.TryParse(line.Substring(eq + 1).Trim(), NumberStyles.Float,
                            CultureInfo.InvariantCulture, out float v))
                        meta[line.Substring(0, eq).Trim()] = v;
                }
            }
            if (!meta.TryGetValue("pivotX", out float px) || !meta.TryGetValue("pivotY", out float py)
                || !meta.TryGetValue("ppu", out float ppu))
            {
                Plugin.Log.LogWarning($"No HUD frame at {Dir}. Build it with tools/make_hud_frame.py.");
                return false;
            }
            _rest = LoadSprite("frame.png", px, py, ppu);
            _fed = LoadSprite("frame_fed.png", px, py, ppu) ?? _rest;
            _smudge = LoadSprite("void.png", -1f, -1f, 100f);
            if (meta.TryGetValue("discX", out float dx) && meta.TryGetValue("discY", out float dy))
                _disc = new Vector2((dx - px) / ppu, (dy - py) / ppu);
            return _rest != null;
        }

        /// <summary>Pivot in pixels from the bottom-left; negative for centred.</summary>
        private static Sprite LoadSprite(string file, float px, float py, float ppu)
        {
            string path = Path.Combine(Dir, file);
            if (!File.Exists(path))
                return null;
            var tex = new Texture2D(2, 2, TextureFormat.RGBA32, mipChain: false)
            {
                filterMode = FilterMode.Bilinear,
                wrapMode = TextureWrapMode.Clamp,
                name = "SisterOfTheVoid_hud_" + Path.GetFileNameWithoutExtension(file),
                hideFlags = HideFlags.HideAndDontSave,
            };
            if (!tex.LoadImage(File.ReadAllBytes(path)))
                return null;
            Vector2 pivot = px < 0f ? new Vector2(0.5f, 0.5f) : new Vector2(px / tex.width, py / tex.height);
            Sprite s = Sprite.Create(tex, new Rect(0f, 0f, tex.width, tex.height), pivot, ppu,
                0, SpriteMeshType.FullRect);
            s.name = tex.name;
            s.hideFlags = HideFlags.HideAndDontSave;
            return s;
        }

        private static Material SpriteMaterial()
        {
            if (_spriteMaterial == null)
            {
                Shader shader = Shader.Find("Sprites/Default");
                if (shader != null)
                    _spriteMaterial = new Material(shader) { hideFlags = HideFlags.HideAndDontSave };
            }
            return _spriteMaterial;
        }

        private static bool Find()
        {
            if (_frame != null && _overlay != null)
                return true;
            if (Time.unscaledTime < _nextLook)
                return false;
            _nextLook = Time.unscaledTime + 1f;

            _frame = Object.FindObjectOfType<BindOrbHudFrame>(true);
            if (_frame == null)
                return false;
            _frameRenderer = _frame.GetComponent<Renderer>();
            _frameSprite = _frame.GetComponent<tk2dSprite>();
            if (_frameRenderer == null || _frameSprite == null)
            {
                _frame = null;
                return false;
            }
            _hiding = false;

            var go = new GameObject("Void Frame") { layer = _frame.gameObject.layer };
            go.transform.SetParent(_frame.transform, worldPositionStays: false);
            _overlay = go.AddComponent<SpriteRenderer>();
            _overlay.sharedMaterial = SpriteMaterial();
            _overlay.sortingLayerID = _frameRenderer.sortingLayerID;
            _overlay.sortingOrder = _frameRenderer.sortingOrder;
            _overlay.enabled = false;

            // Bind Orb / Spool / Thread / Hud Canvas, and the masks beside it
            _health = null;
            _smudges.Clear();
            _motes = null;
            for (Transform t = _frame.transform.parent; t != null && _health == null; t = t.parent)
                _health = t.Find("Health");
            return true;
        }

        /// <summary>The frame swells for a moment: something has reached the spool.</summary>
        public static void Pulse() => _pulse = 0f;

        /// <summary>Where silk arrives, in the HUD's own space.</summary>
        public static bool SpoolPoint(out Vector3 point)
        {
            point = default;
            if (_frame == null)
                return false;
            Transform spool = _frame.transform.parent != null ? _frame.transform.parent.Find("Thread Spool") : null;
            point = spool != null ? spool.position + new Vector3(0.7f, 0f, 0f) : _frame.transform.position;
            return true;
        }

        /// <summary>Called every frame.</summary>
        public static void Tick()
        {
            if (!Find())
                return;
            bool on = Patched.CrestEquipped && Plugin.HudFrame.Value && Load();
            if (on != _hiding)
            {
                _hiding = on;
                _frameRenderer.forceRenderingOff = on;
                if (on)
                    _pulse = 0f;
            }
            Frame(on);
            Masks(on && VoidState.Fed);
        }

        private static void Frame(bool on)
        {
            bool show = on && _frameRenderer.enabled;
            if (_overlay.enabled != show)
                _overlay.enabled = show;
            if (!show)
            {
                _wasFed = false;
                return;
            }
            bool fed = VoidState.Fed;
            if (fed != _wasFed)
            {
                _wasFed = fed;
                _pulse = 0f;
            }
            Sprite want = fed ? _fed : _rest;
            if (_overlay.sprite != want)
                _overlay.sprite = want;
            Color c = _frameSprite.color;
            _overlay.color = new Color(1f, 1f, 1f, c.a);

            // The plain frame's own appearing - the spool swelling up out of
            // nothing and settling - is followed by size, so this frame
            // arrives the way every other one does.
            float s = 1f;
            tk2dSpriteDefinition def = _frameSprite.CurrentSprite;
            if (def != null && def.name != null && def.name.StartsWith(PlainFrame))
                s = Mathf.Clamp(def.GetBounds().size.y / PlainHeight, 0.15f, 1.5f);
            // and a small swell of its own when the state turns
            _pulse += Time.unscaledDeltaTime;
            if (_pulse < 0.22f)
                s *= 1f + 0.09f * Mathf.Sin(_pulse / 0.22f * Mathf.PI);
            Transform t = _overlay.transform;
            t.localScale = new Vector3(s, s, 1f);
            // grown about the spool, not the sprite's origin; and a hair
            // behind, so the bind light still draws over the spool
            t.localPosition = new Vector3(_disc.x * (1f - s), _disc.y * (1f - s), 0.002f);
        }

        // ---- the masks -----------------------------------------------------

        private static void Masks(bool fed)
        {
            _blend = Mathf.MoveTowards(_blend, fed ? 1f : 0f, Time.unscaledDeltaTime / (fed ? 0.25f : 0.5f));
            if (_health == null || (_blend <= 0f && !AnySmudge()))
                return;

            _masks.Clear();
            foreach (Transform child in _health)
            {
                if (child.gameObject.activeInHierarchy && child.name.StartsWith("Health ")
                    && child.GetComponent<tk2dSprite>() != null)
                    _masks.Add(child);
            }
            _masks.Sort((a, b) => a.localPosition.x.CompareTo(b.localPosition.x));
            PlayerData pd = PlayerData.instance;
            int full = pd != null ? Mathf.Clamp(pd.health, 0, _masks.Count) : 0;
            float left = VoidState.FedLeft;
            float strength = _blend * Mathf.Lerp(0.45f, 1f, left);

            while (_smudges.Count < _masks.Count)
                _smudges.Add(NewSmudge());
            for (int i = 0; i < _smudges.Count; i++)
            {
                SpriteRenderer r = _smudges[i];
                if (r == null)
                    continue;
                bool show = i < full && strength > 0.01f && _smudge != null;
                if (r.enabled != show)
                    r.enabled = show;
                if (!show)
                    continue;
                Transform m = _masks[i];
                float t = Time.unscaledTime * 1.7f + i * 1.9f;
                r.transform.localPosition = m.localPosition + new Vector3(0.02f * Mathf.Sin(t * 0.8f), 0.08f, 0.03f);
                r.transform.localRotation = Quaternion.Euler(0f, 0f, 9f * Mathf.Sin(t * 0.6f) + i * 47f);
                float s = 0.74f * (1f + 0.07f * Mathf.Sin(t));
                r.transform.localScale = new Vector3(s, s, 1f);
                r.color = new Color(1f, 1f, 1f, 0.9f * strength);
            }

            if (!fed || full == 0 || !EnsureMotes())
                return;
            _debt += Time.unscaledDeltaTime * full * 1.5f * Mathf.Lerp(0.4f, 1f, left);
            while (_debt >= 1f)
            {
                _debt -= 1f;
                Transform m = _masks[Random.Range(0, full)];
                Vector3 at = m.localPosition + new Vector3(Random.Range(-0.36f, 0.36f), Random.Range(-0.45f, 0.45f), -0.1f);
                var p = new ParticleSystem.EmitParams
                {
                    position = at,
                    velocity = new Vector3(Random.Range(-0.12f, 0.12f), Random.Range(0.18f, 0.55f), 0f),
                    startSize = Random.Range(0.07f, 0.14f),
                    startLifetime = Random.Range(0.7f, 1.2f),
                    startColor = Color.white,
                };
                _motes.Emit(p, 1);
            }
        }

        /// <summary>
        /// A bead of void for the HUD: black, with the pale rim that lets
        /// black be seen against a dark screen.
        /// </summary>
        private static Texture2D RimmedDot()
        {
            const int n = 32;
            var tex = new Texture2D(n, n, TextureFormat.RGBA32, mipChain: false)
            {
                filterMode = FilterMode.Bilinear,
                wrapMode = TextureWrapMode.Clamp,
                hideFlags = HideFlags.HideAndDontSave,
            };
            var px = new Color32[n * n];
            float c = (n - 1) / 2f, r = n / 2f - 1.5f, core = r - 4.5f;
            for (int y = 0; y < n; y++)
            {
                for (int x = 0; x < n; x++)
                {
                    float d = Mathf.Sqrt((x - c) * (x - c) + (y - c) * (y - c));
                    float a = Mathf.Clamp01(r - d + 0.5f);
                    float pale = Mathf.Clamp01(d - core + 0.5f);
                    byte v = (byte)Mathf.Lerp(10f, 214f, pale);
                    px[y * n + x] = new Color32(v, v, (byte)Mathf.Lerp(14f, 232f, pale), (byte)(255f * a * Mathf.Lerp(1f, 0.8f, pale)));
                }
            }
            tex.SetPixels32(px);
            tex.Apply();
            return tex;
        }

        private static bool AnySmudge()
        {
            foreach (SpriteRenderer r in _smudges)
                if (r != null && r.enabled)
                    return true;
            return false;
        }

        private static SpriteRenderer NewSmudge()
        {
            var go = new GameObject("Void Behind Mask") { layer = _health.gameObject.layer };
            go.transform.SetParent(_health, worldPositionStays: false);
            var r = go.AddComponent<SpriteRenderer>();
            r.sprite = _smudge;
            r.sharedMaterial = SpriteMaterial();
            r.sortingLayerID = _frameRenderer.sortingLayerID;
            r.sortingOrder = _frameRenderer.sortingOrder;
            r.enabled = false;
            return r;
        }

        private static bool EnsureMotes()
        {
            if (_motes != null)
                return true;
            Material mat = SpriteMaterial();
            if (mat == null)
                return false;
            var go = new GameObject("Void Mask Motes") { layer = _health.gameObject.layer };
            go.transform.SetParent(_health, worldPositionStays: false);
            var ps = go.AddComponent<ParticleSystem>();
            ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            var main = ps.main;
            main.playOnAwake = false;
            main.loop = false;
            main.simulationSpace = ParticleSystemSimulationSpace.Local;   // it rides the HUD when that slides away
            main.useUnscaledTime = true;
            main.maxParticles = 96;
            main.startColor = Color.white;
            var emission = ps.emission;
            emission.enabled = false;
            var shape = ps.shape;
            shape.enabled = false;
            var size = ps.sizeOverLifetime;
            size.enabled = true;
            size.size = new ParticleSystem.MinMaxCurve(1f, new AnimationCurve(
                new Keyframe(0f, 0.3f), new Keyframe(0.2f, 1f), new Keyframe(0.6f, 0.85f), new Keyframe(1f, 0f)));
            var renderer = go.GetComponent<ParticleSystemRenderer>();
            renderer.renderMode = ParticleSystemRenderMode.Billboard;
            renderer.material = new Material(mat) { mainTexture = RimmedDot(), hideFlags = HideFlags.HideAndDontSave };
            renderer.sortingLayerID = _frameRenderer.sortingLayerID;
            renderer.sortingOrder = _frameRenderer.sortingOrder + 1;
            ps.Play();
            _motes = ps;
            return true;
        }
    }
}
