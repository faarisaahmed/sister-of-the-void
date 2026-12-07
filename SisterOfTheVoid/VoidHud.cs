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
    /// turn to void, and void takes hold of her masks the way the Witch's
    /// curse does in the vanilla HUD (HUD_health_cursed_full, a root winding
    /// round each mask): thorned tendrils creep out from behind every full
    /// mask, hook over its edge and keep shifting their grip, a soft dark
    /// gathers round the mask, and beads of void hang about it. All of
    /// it thins as the charged hits are spent. None of it is outlined: it
    /// is black, and seen against a soft grey haze laid behind it, which is
    /// how the game shows Lost Lace's tendrils.
    /// </summary>
    internal static class VoidHud
    {
        private const string PlainFrame = "HUD_frame_v02";
        private const float PlainHeight = 1.484f;       // the plain frame at rest, world units

        private static bool _loadTried;
        private static Sprite _rest, _fed;
        private static Sprite[][] _grip;                 // [variant][frame]: grow frames, then loop frames
        private static int _gripGrow, _gripLoop;
        private static Vector2 _disc;                    // spool centre, from the frame's origin

        private static BindOrbHudFrame _frame;
        private static Renderer _frameRenderer;
        private static tk2dSprite _frameSprite;
        private static SpriteRenderer _overlay;
        private static Transform _health;
        private static ParticleSystem _motes;
        private static SpriteRenderer _hazeMasks, _hazeSpool;   // the soft light the void is seen against
        private static Sprite _hazeSprite;
        private static float _hazeSize = 4.77f;                // the sprite's width in units
        private static float _hudAlpha = 1f;

        // The grey the game lights Lost Lace's tendrils from behind with
        // ("haze2" in her tendril prefabs is 0.54 grey at 0.67).
        private static readonly Color HazeTint = new Color(0.62f, 0.62f, 0.69f, 1f);
        private static float HazeAlpha => 0.8f * Plugin.HudHaze.Value;
        private static Material _hazeMaterial;
        private static readonly List<SpriteRenderer> _grips = new List<SpriteRenderer>();
        private static readonly List<float> _hold = new List<float>();
        private static readonly List<Transform> _masks = new List<Transform>();
        private static readonly List<tk2dSprite> _maskSprites = new List<tk2dSprite>();
        private static readonly List<SpriteRenderer> _glows = new List<SpriteRenderer>();
        private static Sprite _glow;

        private const float GripFps = 9f;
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

            Dictionary<string, float> meta = Meta("frame.txt");
            if (!meta.TryGetValue("pivotX", out float px) || !meta.TryGetValue("pivotY", out float py)
                || !meta.TryGetValue("ppu", out float ppu))
            {
                Plugin.Log.LogWarning($"No HUD frame at {Dir}. Build it with tools/make_hud_frame.py.");
                return false;
            }
            _rest = LoadSprite("frame.png", px, py, ppu);
            _fed = LoadSprite("frame_fed.png", px, py, ppu) ?? _rest;
            LoadGrip();
            if (meta.TryGetValue("discX", out float dx) && meta.TryGetValue("discY", out float dy))
                _disc = new Vector2((dx - px) / ppu, (dy - py) / ppu);
            return _rest != null;
        }

        private static Dictionary<string, float> Meta(string file)
        {
            var meta = new Dictionary<string, float>();
            string txt = Path.Combine(Dir, file);
            if (!File.Exists(txt))
                return meta;
            foreach (string line in File.ReadAllLines(txt))
            {
                int eq = line.IndexOf('=');
                if (eq > 0 && float.TryParse(line.Substring(eq + 1).Trim(), NumberStyles.Float,
                        CultureInfo.InvariantCulture, out float v))
                    meta[line.Substring(0, eq).Trim()] = v;
            }
            return meta;
        }

        /// <summary>The tendrils that take hold of the masks: a sheet of rows, one per variant.</summary>
        private static void LoadGrip()
        {
            Dictionary<string, float> m = Meta("grip.txt");
            string path = Path.Combine(Dir, "grip.png");
            if (!File.Exists(path) || !m.TryGetValue("cellW", out float cw) || !m.TryGetValue("cellH", out float ch)
                || !m.TryGetValue("pivotX", out float px) || !m.TryGetValue("pivotY", out float py)
                || !m.TryGetValue("ppu", out float ppu) || !m.TryGetValue("grow", out float grow)
                || !m.TryGetValue("loop", out float loop) || !m.TryGetValue("variants", out float variants))
            {
                Plugin.Log.LogWarning($"No mask tendrils at {Dir}. Build them with tools/make_hud_masks.py.");
                return;
            }
            var tex = new Texture2D(2, 2, TextureFormat.RGBA32, mipChain: false)
            {
                filterMode = FilterMode.Bilinear,
                wrapMode = TextureWrapMode.Clamp,
                name = "SisterOfTheVoid_hud_grip",
                hideFlags = HideFlags.HideAndDontSave,
            };
            if (!tex.LoadImage(File.ReadAllBytes(path)))
                return;
            _gripGrow = (int)grow;
            _gripLoop = (int)loop;
            int per = _gripGrow + _gripLoop, rows = (int)variants;
            if (per <= 0 || rows <= 0 || tex.width < per * (int)cw || tex.height < rows * (int)ch)
                return;
            var pivot = new Vector2(px / cw, py / ch);
            var grip = new Sprite[rows][];
            for (int v = 0; v < rows; v++)
            {
                grip[v] = new Sprite[per];
                for (int f = 0; f < per; f++)
                {
                    // rows are counted from the top of the sheet, textures from the bottom
                    var rect = new Rect(f * cw, tex.height - (v + 1) * ch, cw, ch);
                    Sprite sp = Sprite.Create(tex, rect, pivot, ppu, 0, SpriteMeshType.FullRect);
                    sp.hideFlags = HideFlags.HideAndDontSave;
                    grip[v][f] = sp;
                }
            }
            _grip = grip;

            string glowPath = Path.Combine(Dir, "glow.png");
            if (File.Exists(glowPath))
            {
                var gt = new Texture2D(2, 2, TextureFormat.RGBA32, mipChain: false)
                {
                    filterMode = FilterMode.Bilinear,
                    wrapMode = TextureWrapMode.Clamp,
                    name = "SisterOfTheVoid_hud_glow",
                    hideFlags = HideFlags.HideAndDontSave,
                };
                if (gt.LoadImage(File.ReadAllBytes(glowPath)))
                {
                    _glow = Sprite.Create(gt, new Rect(0, 0, gt.width, gt.height),
                        new Vector2(px / gt.width, py / gt.height), ppu, 0, SpriteMeshType.FullRect);
                    _glow.hideFlags = HideFlags.HideAndDontSave;
                }
            }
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
            _grips.Clear();
            _glows.Clear();
            _hold.Clear();
            _motes = null;
            _hazeMasks = null;
            _hazeSpool = null;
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
                if (_hazeSpool != null && _hazeSpool.enabled)
                    _hazeSpool.enabled = false;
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

            // the void coils are black: a soft light behind the spool to see them by
            if (_hazeSpool == null && _blend > 0f)
                _hazeSpool = NewHaze("Void Haze Spool", _frame.transform);
            if (_hazeSpool != null)
            {
                bool lit = _blend > 0.005f;
                if (_hazeSpool.enabled != lit)
                    _hazeSpool.enabled = lit;
                if (lit)
                {
                    float k = 4.3f / _hazeSize;
                    _hazeSpool.transform.localPosition = new Vector3(_disc.x - 0.3f, _disc.y, 0.3f);
                    _hazeSpool.transform.localScale = new Vector3(k * 1.15f, k, 1f);
                    _hazeSpool.sortingLayerID = _frameRenderer.sortingLayerID;
                    _hazeSpool.sortingOrder = _frameRenderer.sortingOrder - 1;
                    _hazeSpool.color = new Color(HazeTint.r, HazeTint.g, HazeTint.b, HazeAlpha * _blend * c.a);
                }
            }
        }

        /// <summary>
        /// The game's own soft light, the one it puts behind Lost Lace's
        /// tendrils: light_effect_v02. The HUD already holds it, as the haze
        /// behind the masks when lifeblood overflows.
        /// </summary>
        private static Sprite HazeSprite()
        {
            if (_hazeSprite != null)
                return _hazeSprite;
            Transform canvas = _health != null ? _health.parent : null;
            Transform theirs = canvas != null ? canvas.Find("Blue_Health_Overblue_HUD_burst/haze2") : null;
            SpriteRenderer sr = theirs != null ? theirs.GetComponent<SpriteRenderer>() : null;
            if (sr != null && sr.sprite != null)
            {
                _hazeSprite = sr.sprite;
                _hazeSize = _hazeSprite.bounds.size.x;
                return _hazeSprite;
            }
            // not found: one of our own, the same shape
            const int n = 128;
            var tex = new Texture2D(n, n, TextureFormat.RGBA32, mipChain: false)
            {
                filterMode = FilterMode.Bilinear,
                wrapMode = TextureWrapMode.Clamp,
                hideFlags = HideFlags.HideAndDontSave,
            };
            var px = new Color32[n * n];
            for (int y = 0; y < n; y++)
            {
                for (int x = 0; x < n; x++)
                {
                    float d = Mathf.Sqrt((x - 63.5f) * (x - 63.5f) + (y - 63.5f) * (y - 63.5f)) / 63.5f;
                    float a = Mathf.Clamp01(1f - d);
                    px[y * n + x] = new Color32(255, 255, 255, (byte)(255f * a * a * (3f - 2f * a) * 0.8f));
                }
            }
            tex.SetPixels32(px);
            tex.Apply();
            _hazeSprite = Sprite.Create(tex, new Rect(0, 0, n, n), new Vector2(0.5f, 0.5f), n / 4.77f);
            _hazeSprite.hideFlags = HideFlags.HideAndDontSave;
            _hazeSize = 4.77f;
            return _hazeSprite;
        }

        /// <summary>
        /// Drawn with the game's screen blend (the Hunter's hit flash on
        /// this same frame uses it): the haze lightens a dark screen and
        /// leaves a bright one alone, where the void needs no help.
        /// </summary>
        private static Material HazeMaterial()
        {
            if (_hazeMaterial != null)
                return _hazeMaterial;
            Shader screen = null;
            Transform flash = _frame != null ? _frame.transform.Find("Hunter v3 Extra Hit Effect") : null;
            SpriteRenderer sr = flash != null ? flash.GetComponent<SpriteRenderer>() : null;
            if (sr != null && sr.sharedMaterial != null)
                screen = sr.sharedMaterial.shader;
            if (screen == null)
                screen = Shader.Find("Sprites/Screen");
            if (screen == null)
                return SpriteMaterial();
            _hazeMaterial = new Material(screen) { hideFlags = HideFlags.HideAndDontSave };
            return _hazeMaterial;
        }

        private static SpriteRenderer NewHaze(string name, Transform parent)
        {
            var go = new GameObject(name) { layer = parent.gameObject.layer };
            go.transform.SetParent(parent, worldPositionStays: false);
            var r = go.AddComponent<SpriteRenderer>();
            r.sharedMaterial = HazeMaterial();
            r.sprite = HazeSprite();
            r.enabled = false;
            return r;
        }

        // ---- the masks -----------------------------------------------------

        private static void Masks(bool fed)
        {
            _blend = Mathf.MoveTowards(_blend, fed ? 1f : 0f, Time.unscaledDeltaTime / (fed ? 0.25f : 0.5f));
            if (_health == null || (_blend <= 0f && !AnyGrip()
                                    && (_hazeMasks == null || !_hazeMasks.enabled)))
                return;

            _masks.Clear();
            foreach (Transform child in _health)
            {
                if (child.gameObject.activeInHierarchy && child.name.StartsWith("Health ")
                    && child.GetComponent<tk2dSprite>() != null)
                    _masks.Add(child);
            }
            _masks.Sort((a, b) => a.localPosition.x.CompareTo(b.localPosition.x));
            // What is seen of a mask is its "Idle" child, a tenth of a unit
            // in front of it; the mask's own sprite only plays it appearing
            // and breaking.
            _maskSprites.Clear();
            foreach (Transform m in _masks)
            {
                Transform idle = m.Find("Idle");
                tk2dSprite face = idle != null && idle.gameObject.activeInHierarchy ? idle.GetComponent<tk2dSprite>() : null;
                _maskSprites.Add(face);
            }
            PlayerData pd = PlayerData.instance;
            // void is on as many masks as there are hits left, from the left;
            // the last of them is the one the clock is on
            int full = pd != null ? Mathf.Clamp(pd.health, 0, _masks.Count) : 0;
            if (fed)
                full = Mathf.Min(full, VoidState.FedHits);
            float left = VoidState.FedLeft;
            float going = VoidState.LapseLeft;

            // The void is black, and so, more often than not, is what the
            // HUD lies over. The game does not outline its void to show it:
            // it puts a soft grey light behind. One, drawn out along the
            // row of held masks.
            if (_hazeMasks == null)
                _hazeMasks = NewHaze("Void Haze Masks", _health);
            int lastHeld = -1;
            _hudAlpha = 1f;
            for (int i = 0; i < full; i++)
            {
                if (_maskSprites[i] == null)
                    continue;
                lastHeld = i;
                _hudAlpha = _maskSprites[i].color.a;
            }
            bool hazy = _blend > 0.005f && lastHeld >= 0;
            if (_hazeMasks.enabled != hazy)
                _hazeMasks.enabled = hazy;
            if (hazy)
            {
                Vector3 a = _masks[0].localPosition, b = _masks[lastHeld].localPosition;
                float span = Mathf.Abs(b.x - a.x);
                _hazeMasks.transform.localPosition = new Vector3((a.x + b.x) * 0.5f, a.y + 0.05f, a.z + 0.4f);
                _hazeMasks.transform.localScale = new Vector3((span + 3.4f) / _hazeSize * 1.25f, 2.9f / _hazeSize, 1f);
                Renderer first = _masks[0].GetComponent<Renderer>();
                if (first != null)
                {
                    _hazeMasks.sortingLayerID = first.sortingLayerID;
                    _hazeMasks.sortingOrder = first.sortingOrder - 1;
                }
                _hazeMasks.color = new Color(HazeTint.r, HazeTint.g, HazeTint.b,
                    HazeAlpha * _blend * Mathf.Lerp(0.7f, 1f, left) * _hudAlpha);
            }

            // the tendrils: out from behind each full mask, and back when
            // the charge is spent or the mask is lost
            while (_grips.Count < _masks.Count)
            {
                _grips.Add(NewGrip("Void On Mask"));
                _glows.Add(NewGrip("Void Round Mask"));
                _hold.Add(0f);
            }
            for (int i = 0; i < _grips.Count; i++)
            {
                SpriteRenderer r = _grips[i];
                if (r == null)
                    continue;
                tk2dSprite face = i < _masks.Count ? _maskSprites[i] : null;
                Renderer maskRenderer = face != null ? face.GetComponent<Renderer>() : null;
                bool there = maskRenderer != null && maskRenderer.enabled;
                bool held = fed && i < full && there && _grip != null;
                // the last held mask shows the clock: over the second half
                // of its time the tendrils draw back off it, part way
                float want = !held ? 0f : i == full - 1 ? Mathf.Lerp(0.45f, 1f, Mathf.Clamp01(going / 0.5f)) : 1f;
                _hold[i] = Mathf.MoveTowards(_hold[i], want,
                    Time.unscaledDeltaTime / (want >= _hold[i] ? 0.5f : 0.22f));
                bool show = _hold[i] > 0.01f && _grip != null && there;
                if (r.enabled != show)
                    r.enabled = show;
                // The mask keeps its own colour. What marks it as held is
                // a soft dark gathered round it, behind it: a glow, but
                // black.
                SpriteRenderer g = _glows[i];
                float dark = show && _glow != null ? Plugin.HudMaskGlow.Value * _hold[i] : 0f;
                if (g != null)
                {
                    if (g.enabled != dark > 0.005f)
                        g.enabled = dark > 0.005f;
                    if (g.enabled)
                    {
                        Transform at = _masks[i];
                        if (g.sprite != _glow)
                            g.sprite = _glow;
                        g.transform.localPosition = at.localPosition + new Vector3(0f, 0f, 0.05f);
                        g.transform.localRotation = at.localRotation;
                        g.transform.localScale = at.localScale;
                        g.sortingLayerID = maskRenderer.sortingLayerID;
                        g.sortingOrder = maskRenderer.sortingOrder;
                        g.color = new Color(1f, 1f, 1f, dark * face.color.a);
                    }
                }
                if (!show)
                    continue;

                Sprite[] frames = _grip[i % _grip.Length];
                int f = _hold[i] < 1f
                    ? Mathf.Clamp((int)(_hold[i] * _gripGrow), 0, _gripGrow - 1)
                    : _gripGrow + (int)Mathf.Repeat(Time.unscaledTime * GripFps + i * 5, _gripLoop);
                if (r.sprite != frames[f])
                    r.sprite = frames[f];
                Transform m = _masks[i];
                r.transform.localPosition = m.localPosition + new Vector3(0f, 0f, -0.16f);
                r.transform.localRotation = m.localRotation;
                r.transform.localScale = m.localScale;
                // Something worn over a mask - the Fractured Mask's skull -
                // sits a tenth of a unit in front of its face. The tendrils
                // go between the two, holding the mask under it.
                bool covered = false;
                foreach (Transform over in m)
                {
                    if (over.localPosition.z < -0.16f && over.localPosition.z > -1f && over.gameObject.activeInHierarchy
                        && over.GetComponent<Renderer>() is Renderer cover && cover.enabled)
                        covered = true;
                }
                r.sortingLayerID = maskRenderer.sortingLayerID;
                r.sortingOrder = maskRenderer.sortingOrder + (covered ? 0 : 1);
                r.color = new Color(1f, 1f, 1f, face.color.a);
            }

            if (!fed || full == 0 || !EnsureMotes())
                return;
            // beads of void hanging about the held masks: born on a ring
            // round one, drifting a little way round it and up
            _debt += Time.unscaledDeltaTime * full * 3.6f * Mathf.Lerp(0.45f, 1f, left);
            while (_debt >= 1f)
            {
                _debt -= 1f;
                Transform m = _masks[Random.Range(0, full)];
                float k = m.localScale.x;
                float a = Random.Range(0f, Mathf.PI * 2f);
                var away = new Vector3(Mathf.Cos(a), Mathf.Sin(a), 0f);
                var round = new Vector3(-away.y, away.x, 0f) * (Random.value < 0.5f ? 1f : -1f);
                // the mask is taller than wide, and sits a little above its origin
                Vector3 at = m.localPosition + new Vector3(away.x * 0.52f * k, (0.08f + away.y * 0.74f) * k, -0.2f)
                             + away * Random.Range(-0.10f, 0.12f);
                var p = new ParticleSystem.EmitParams
                {
                    position = at,
                    velocity = round * Random.Range(0.06f, 0.18f) + away * Random.Range(0f, 0.06f)
                               + new Vector3(0f, Random.Range(0.02f, 0.09f), 0f),
                    startSize = Random.Range(0.08f, 0.16f),
                    startLifetime = Random.Range(0.9f, 1.7f),
                    startColor = Color.white,
                };
                _motes.Emit(p, 1);
            }
        }

        /// <summary>
        /// A bead of void: a solid black dot, which is all the game's own
        /// shade particle is (Particle_Shade, texture particle_01). It is
        /// seen against the haze, not by a rim of its own.
        /// </summary>
        private static Texture2D Bead()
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
                    px[y * n + x] = new Color32(3, 3, 5, (byte)(255f * Mathf.Clamp01((r - d) / 1.5f + 0.5f)));
                }
            }
            tex.SetPixels32(px);
            tex.Apply();
            return tex;
        }

        private static bool AnyGrip()
        {
            foreach (SpriteRenderer r in _grips)
                if (r != null && r.enabled)
                    return true;
            return false;
        }

        private static SpriteRenderer NewGrip(string name)
        {
            var go = new GameObject(name) { layer = _health.gameObject.layer };
            go.transform.SetParent(_health, worldPositionStays: false);
            var r = go.AddComponent<SpriteRenderer>();
            r.sharedMaterial = SpriteMaterial();
            r.sortingLayerID = _frameRenderer.sortingLayerID;
            r.sortingOrder = _frameRenderer.sortingOrder + 1;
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
            // The HUD is drawn at 0.85. By default a particle system ignores
            // its parents' scale, which left the beads a mask's width up and
            // to the left of the masks they belong to.
            main.scalingMode = ParticleSystemScalingMode.Hierarchy;
            main.useUnscaledTime = true;
            main.maxParticles = 200;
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
            renderer.material = new Material(mat) { mainTexture = Bead(), hideFlags = HideFlags.HideAndDontSave };
            renderer.sortingLayerID = _frameRenderer.sortingLayerID;
            renderer.sortingOrder = _frameRenderer.sortingOrder + 2;
            ps.Play();
            _motes = ps;
            return true;
        }
    }
}
