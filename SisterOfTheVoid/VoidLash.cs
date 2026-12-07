using UnityEngine;

namespace SisterOfTheVoid
{
    /// <summary>
    /// The charged attack: two long tendrils, and nothing else. Plain black
    /// ribbons that taper to a point, thrown a long way out of her and kept
    /// moving the whole time they are out - a wave runs down each from root
    /// to tip, the pair of them cross and recross, the tips curl over, and
    /// then they are drawn back in.
    ///
    /// They are not frames. Each is a strip of mesh laid along a line that
    /// is worked out afresh every step, so no two throws are alike and the
    /// motion can be as busy as it likes; the line is stepped at the rate of
    /// the game's own hand-drawn effects (Swing/ChargeFps) so it still
    /// moves the way everything else on screen does.
    ///
    /// The line is built from its direction, not its height: at each point
    /// along it the tendril turns by so much, and the points follow from
    /// adding those turns up. That keeps its length the same however it
    /// bends, which is what makes it read as one whip being thrown about
    /// and not as a wave drawn on a graph.
    /// </summary>
    internal sealed class VoidLash : MonoBehaviour
    {
        private const int Segments = 48;
        private const float Out = 0.10f;        // seconds to run out
        private const float Back = 0.17f;       // seconds to draw back

        private static VoidLash _one;
        private static Material _material;

        private readonly Mesh[] _mesh = new Mesh[2];
        private readonly MeshRenderer[] _renderer = new MeshRenderer[2];
        private readonly Vector3[] _verts = new Vector3[(Segments + 1) * 2];
        private float _age, _life, _reach, _thick;
        private readonly float[] _phase = new float[2];
        private readonly float[] _curl = new float[2];
        private readonly float[] _lean = new float[2];
        private float _swing, _rate, _sign;

        /// <summary>Throw the pair from a point on her (hero-local), reaching so far ahead.</summary>
        public static void Throw(HeroController hero, Vector2 root, float reach)
        {
            if (hero == null)
                return;
            if (_one == null)
            {
                var go = new GameObject("Void Lash") { layer = hero.gameObject.layer };
                _one = go.AddComponent<VoidLash>();
                _one.Build();
            }
            Transform tr = _one.transform;
            tr.SetParent(hero.transform, worldPositionStays: false);
            tr.localPosition = new Vector3(root.x, root.y, 0.012f);     // behind her: the roots are hidden by her body
            tr.localRotation = Quaternion.identity;
            tr.localScale = Vector3.one;

            var like = hero.GetComponent<MeshRenderer>();
            foreach (MeshRenderer r in _one._renderer)
            {
                if (like != null)
                {
                    r.sortingLayerID = like.sortingLayerID;
                    r.sortingOrder = like.sortingOrder;
                }
            }
            _one.Begin(reach);
        }

        private void Build()
        {
            if (_material == null)
            {
                Shader shader = Shader.Find("Sprites/Default");
                _material = new Material(shader) { hideFlags = HideFlags.HideAndDontSave, mainTexture = Ribbon() };
            }
            var tris = new int[Segments * 6];
            var uv = new Vector2[(Segments + 1) * 2];
            for (int i = 0; i <= Segments; i++)
            {
                float u = i / (float)Segments;
                uv[i * 2] = new Vector2(u, 0f);
                uv[i * 2 + 1] = new Vector2(u, 1f);
                if (i == Segments) break;
                int a = i * 2, t = i * 6;
                tris[t] = a; tris[t + 1] = a + 1; tris[t + 2] = a + 2;
                tris[t + 3] = a + 1; tris[t + 4] = a + 3; tris[t + 5] = a + 2;
            }
            for (int k = 0; k < 2; k++)
            {
                var go = new GameObject("Tendril " + k) { layer = gameObject.layer };
                go.transform.SetParent(transform, worldPositionStays: false);
                // the second lies a hair behind the first, so where they cross one is plainly over the other
                go.transform.localPosition = new Vector3(0f, 0f, k * 0.004f);
                _mesh[k] = new Mesh { name = "void_lash_" + k, hideFlags = HideFlags.HideAndDontSave };
                _mesh[k].MarkDynamic();
                _mesh[k].vertices = _verts;
                _mesh[k].uv = uv;
                _mesh[k].triangles = tris;
                go.AddComponent<MeshFilter>().sharedMesh = _mesh[k];
                _renderer[k] = go.AddComponent<MeshRenderer>();
                _renderer[k].sharedMaterial = _material;
                _renderer[k].shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                _renderer[k].receiveShadows = false;
            }
        }

        /// <summary>
        /// What the ribbon is painted with, across its width: the void's
        /// flat black, soft at both edges, and the thin dark-grey sheen
        /// just inside one of them that Lost Lace's tendrils carry.
        /// </summary>
        private static Texture2D Ribbon()
        {
            const int h = 64;
            var tex = new Texture2D(4, h, TextureFormat.RGBA32, mipChain: false)
            {
                filterMode = FilterMode.Bilinear,
                wrapMode = TextureWrapMode.Clamp,
                name = "SisterOfTheVoid_lash",
                hideFlags = HideFlags.HideAndDontSave,
            };
            var px = new Color32[4 * h];
            for (int y = 0; y < h; y++)
            {
                float v = (y + 0.5f) / h;
                float edge = Mathf.Min(v, 1f - v) * h;                   // texels in from the nearer edge
                float alpha = Mathf.Clamp01(edge / 3f);
                float sheen = Mathf.Clamp01(1f - Mathf.Abs(v - 0.82f) / 0.04f) * 0.6f;
                byte r = (byte)Mathf.Lerp(2f, 34f, sheen), b = (byte)Mathf.Lerp(3f, 40f, sheen);
                var c = new Color32(r, r, b, (byte)(alpha * 255f));
                for (int x = 0; x < 4; x++) px[y * 4 + x] = c;
            }
            tex.SetPixels32(px);
            tex.Apply(false, true);
            return tex;
        }

        private void Begin(float reach)
        {
            _age = 0f;
            _reach = Mathf.Max(3f, reach);
            _life = Mathf.Max(0.35f, Plugin.LashTime.Value);
            _thick = 0.46f * Plugin.TendrilThickness.Value * (VoidState.Fed ? 1.18f : 1f);
            _sign = Random.value < 0.5f ? 1f : -1f;
            _rate = Random.Range(2.3f, 2.9f);
            _swing = Random.Range(0f, 6.28f);
            // opposite each other, near enough: that is what makes them cross
            _phase[0] = Random.Range(0f, 6.28f);
            _phase[1] = _phase[0] + Mathf.PI + Random.Range(-0.5f, 0.5f);
            for (int k = 0; k < 2; k++)
            {
                _curl[k] = Random.Range(1.2f, 2.0f);
                _lean[k] = Random.Range(-0.05f, 0.05f);
            }
            gameObject.SetActive(true);
            Shape(0f);
        }

        private void LateUpdate()
        {
            _age += Time.deltaTime;
            if (_age >= _life)
            {
                gameObject.SetActive(false);
                return;
            }
            float fps = Plugin.ChargeFps.Value;
            Shape(fps > 1f ? Mathf.Floor(_age * fps) / fps : _age);
        }

        private void Shape(float t)
        {
            float writhe = Plugin.LashWrithe.Value;
            // how much of it is out: thrown fast, held, drawn back
            float grown = Mathf.Clamp01(t / Out);
            grown = 1f - (1f - grown) * (1f - grown) * (1f - grown);
            float gone = Mathf.Clamp01((t - (_life - Back)) / Back);
            float extent = Mathf.Lerp(0.12f, 1f, grown) * (1f - gone * gone * 0.8f);
            float body = 1f - gone * gone;                              // it thins as it goes

            for (int k = 0; k < 2; k++)
            {
                float length = _reach * (k == 0 ? 1.13f : 1.0f) * extent;
                float width = _thick * (k == 0 ? 1f : 0.82f) * body;
                float side = k == 0 ? _sign : -_sign;
                // the whole tendril lifts and drops...
                float sweep = 0.13f + side * 0.07f + _lean[k]
                              + 0.17f * writhe * Mathf.Sin(6.2832f * 1.35f * t + _swing + k * 2.1f);
                float ds = length / Segments;
                Vector2 p = Vector2.zero;
                for (int i = 0; i <= Segments; i++)
                {
                    float s = i / (float)Segments;
                    // ...a wave runs down it from her to the tip...
                    float a = sweep
                              + 0.72f * writhe * Mathf.Pow(s, 0.9f)
                                * Mathf.Sin(6.2832f * (1.25f * s - _rate * t) + _phase[k]);
                    // ...and the tip curls over on itself
                    a += _curl[k] * writhe * s * s * s * s
                         * Mathf.Sin(6.2832f * (0.4f - _rate * 0.8f * t) + _phase[k] * 1.7f);
                    // settle towards level as it runs out, so it reaches ahead and not up
                    a *= Mathf.Lerp(0.55f, 1f, grown);
                    var dir = new Vector2(Mathf.Cos(a), Mathf.Sin(a));
                    if (i > 0)
                        p += dir * ds;
                    // not through the floor: she stands about a unit above it
                    float y = p.y < -0.3f ? -0.3f - 0.25f * (float)System.Math.Tanh((-0.3f - p.y) / 0.45f) : p.y;

                    // full a little way out, then a long taper to a point
                    float w = width * Mathf.Lerp(0.7f, 1f, Mathf.Clamp01(s / 0.15f)) * Mathf.Pow(1f - s, 0.6f);
                    var n = new Vector2(-dir.y, dir.x) * (w * 0.5f);
                    // forward is -x in her own space
                    _verts[i * 2] = new Vector3(-(p.x - n.x), y - n.y, 0f);
                    _verts[i * 2 + 1] = new Vector3(-(p.x + n.x), y + n.y, 0f);
                }
                _mesh[k].vertices = _verts;
                _mesh[k].RecalculateBounds();
            }
        }
    }
}
