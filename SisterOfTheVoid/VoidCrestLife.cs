using System;
using HarmonyLib;
using UnityEngine;

namespace SisterOfTheVoid
{
    /// <summary>
    /// The crest on the Crest screen is alive: thin tendrils of void stand off
    /// the emblem and drift, slowly, the way Lost Lace's do when she is still.
    ///
    /// The emblem itself is a sprite (tools/make_crest_art.py) and holds the
    /// tools; these are drawn behind it, rooted where its black hides them -
    /// two rising out of the ring between the upper tools and one off the far
    /// side of each of its six tendrils. They are short, and kept inside the
    /// room the Crest screen leaves between a crest's name and its description. They
    /// are built the way the charged attack's are (VoidLash): a line worked out
    /// from its direction at every point, so it sways without stretching, and
    /// stepped a few times a second like hand-drawn frames.
    ///
    /// Each is drawn as the emblem is: the void's black, a thin pale line down
    /// both edges. They take the emblem's own colour and fade with it, so when
    /// the game dims or hides the crest they go with it.
    /// </summary>
    internal sealed class VoidCrestLife : MonoBehaviour
    {
        private struct Strand
        {
            public Vector2 Root;        // in the emblem's own units, from its centre
            public float Heading;       // degrees, the way it leaves
            public float Length, Width;
            public float Bend;          // radians it has turned by its tip, at rest
            public float Hook;          // and how far the tip itself turns back
            public float Sway;          // radians it swings at the tip
            public float Phase, Rate;
        }

        private const int Segments = 36;
        private const int Across = 10;          // vertices across a tendril
        private const float Line = 0.040f;      // the pale edge, as on the emblem
        private const float Soft = 0.014f;      // a pixel or so of softening
        private const float Mist = 0.16f;       // how far the pale light behind it spreads
        private const float Fps = 12f;

        private static Material _material;

        private Strand[] _strands;
        private SpriteRenderer _like;
        private InventoryToolCrest _crest;
        private Mesh _mesh;
        private MeshRenderer _renderer;
        private Vector3[] _verts;
        private Color32[] _colours;
        private float _shownAt = -1f;
        private Color _shownColour;

        /// <summary>Give this crest entry its tendrils, or take them away if it is not ours.</summary>
        public static void Attach(InventoryToolCrest crest, ToolCrest data)
        {
            if (crest == null)
                return;
            var life = crest.GetComponentInChildren<VoidCrestLife>(true);
            bool ours = data != null && data == VoidCrest.Instance && Plugin.CrestLife.Value;
            if (!ours)
            {
                if (life != null)
                    life.gameObject.SetActive(false);
                return;
            }
            if (life != null)
            {
                life.gameObject.SetActive(true);
                return;
            }

            var field = AccessTools.Field(typeof(InventoryToolCrest), "crestSprite");
            var holder = field?.GetValue(crest) as Component;
            SpriteRenderer like = holder != null ? holder.GetComponent<SpriteRenderer>() : null;
            if (like == null)
            {
                Plugin.Log.LogWarning("Crest screen: the emblem's renderer was not found; no tendrils.");
                return;
            }
            var go = new GameObject("Void Crest Life") { layer = like.gameObject.layer };
            go.transform.SetParent(like.transform, worldPositionStays: false);
            go.transform.localPosition = new Vector3(0f, 0f, 0.0005f);
            life = go.AddComponent<VoidCrestLife>();
            life._like = like;
            life._crest = crest;
            life.Build();
        }

        private static Strand S(float x, float y, float heading, float length, float width,
                                float bendDeg, float hookDeg, float swayDeg, float rate) => new Strand
        {
            Root = new Vector2(x, y), Heading = heading, Length = length, Width = width,
            Bend = bendDeg * Mathf.Deg2Rad, Hook = hookDeg * Mathf.Deg2Rad,
            Sway = swayDeg * Mathf.Deg2Rad, Rate = rate,
        };

        private void Build()
        {
            // the left side; each is mirrored to make the right
            var left = new[]
            {
                S(-0.30f, 0.80f, 96f, 2.30f, 0.21f, 75f, -40f, 20f, 0.21f),     // out of the ring, a horn
                S(-1.95f, 2.26f, 120f, 1.00f, 0.15f, -95f, 30f, 26f, 0.27f),    // off the upper tendril
                S(-2.78f, -0.98f, 228f, 0.95f, 0.13f, -70f, 20f, 28f, 0.30f),   // off the middle one
                S(-1.12f, -2.52f, 250f, 1.05f, 0.15f, -85f, 35f, 24f, 0.24f),   // hanging off the lower one
            };
            _strands = new Strand[left.Length * 2];
            var rng = new System.Random(7);
            for (int i = 0; i < left.Length; i++)
            {
                Strand a = left[i], b = left[i];
                a.Phase = (float)rng.NextDouble() * 6.28f;
                b.Root.x = -b.Root.x;
                b.Heading = 180f - b.Heading;
                b.Bend = -b.Bend;
                b.Hook = -b.Hook;
                // not the same moment as its twin, or the pair moves like a machine
                b.Phase = a.Phase + 1.9f + (float)rng.NextDouble();
                b.Rate *= 0.87f;
                _strands[i * 2] = a;
                _strands[i * 2 + 1] = b;
            }

            int per = (Segments + 1) * Across;
            _verts = new Vector3[_strands.Length * per];
            _colours = new Color32[_verts.Length];
            var tris = new int[_strands.Length * Segments * (Across - 1) * 6];
            int t = 0;
            for (int s = 0; s < _strands.Length; s++)
                for (int i = 0; i < Segments; i++)
                    for (int k = 0; k < Across - 1; k++)
                    {
                        int a = s * per + i * Across + k, b = a + Across;
                        tris[t++] = a; tris[t++] = a + 1; tris[t++] = b;
                        tris[t++] = a + 1; tris[t++] = b + 1; tris[t++] = b;
                    }

            _mesh = new Mesh { name = "void_crest_life", hideFlags = HideFlags.HideAndDontSave };
            _mesh.MarkDynamic();
            _mesh.vertices = _verts;
            _mesh.colors32 = _colours;
            _mesh.triangles = tris;
            _mesh.bounds = new Bounds(Vector3.zero, new Vector3(12f, 12f, 1f));
            gameObject.AddComponent<MeshFilter>().sharedMesh = _mesh;
            if (_material == null)
                _material = new Material(Shader.Find("Sprites/Default")) { hideFlags = HideFlags.HideAndDontSave };
            _renderer = gameObject.AddComponent<MeshRenderer>();
            _renderer.sharedMaterial = _material;
            _renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            _renderer.receiveShadows = false;
            _renderer.sortingLayerID = _like.sortingLayerID;
            // the same order as the emblem and a hair further off: behind it and nothing else
            _renderer.sortingOrder = _like.sortingOrder;
            Shape(0f, _like.color);
        }

        private void LateUpdate()
        {
            if (_like == null)
            {
                Destroy(gameObject);
                return;
            }
            Color c = _like.color;
            bool seen = _like.enabled && _like.gameObject.activeInHierarchy && c.a > 0.004f;
            if (_renderer.enabled != seen)
                _renderer.enabled = seen;
            if (!seen)
                return;
            float t = Mathf.Floor(Time.unscaledTime * Fps) / Fps;
            if (t == _shownAt && c == _shownColour)
                return;
            Shape(t, c);
        }

        private void Shape(float t, Color tint)
        {
            _shownAt = t;
            _shownColour = tint;
            float move = Plugin.CrestLifeSway.Value;
            Color32 pale = tint;
            // the same faint light the emblem has behind it, so the black can be seen
            var light = new Color(0.69f * tint.r, 0.73f * tint.g, 0.84f * tint.b, 0f);
            Color32 clear = light;
            light.a = tint.a * 0.26f;
            Color32 mist = light;
            Color32 dark = new Color(0.02f, 0.02f, 0.03f, tint.a * 0.94f);

            int v = 0;
            for (int n = 0; n < _strands.Length; n++)
            {
                Strand d = _strands[n];
                float ds = d.Length / Segments;
                float heading = d.Heading * Mathf.Deg2Rad;
                // the whole thing leans a little one way and back, slower than the wave
                float lean = 0.10f * move * Mathf.Sin(6.2832f * d.Rate * 0.45f * t + d.Phase * 0.7f);
                Vector2 p = d.Root;
                for (int i = 0; i <= Segments; i++)
                {
                    float s = i / (float)Segments;
                    float a = heading + lean * s
                              + d.Bend * s * s + d.Hook * s * s * s * s
                              + d.Sway * move * Mathf.Pow(s, 1.4f)
                                * Mathf.Sin(6.2832f * (0.85f * s - d.Rate * t) + d.Phase);
                    var dir = new Vector2(Mathf.Cos(a), Mathf.Sin(a));
                    if (i > 0)
                        p += dir * ds;
                    var across = new Vector2(-dir.y, dir.x);
                    float half = 0.5f * d.Width * Mathf.Pow(1f - s, 0.7f);
                    float inner = Mathf.Max(0f, half - Line);
                    float core = Mathf.Max(0f, inner - Soft);
                    // out to in: the light behind, the pale line, the black, and the same back out
                    float glow = Mist * Mathf.Min(1f, half / 0.04f);
                    Put(ref v, p + across * (half + Soft + glow), clear);
                    Put(ref v, p + across * (half + Soft), mist);
                    Put(ref v, p + across * half, pale);
                    Put(ref v, p + across * inner, pale);
                    Put(ref v, p + across * core, dark);
                    Put(ref v, p - across * core, dark);
                    Put(ref v, p - across * inner, pale);
                    Put(ref v, p - across * half, pale);
                    Put(ref v, p - across * (half + Soft), mist);
                    Put(ref v, p - across * (half + Soft + glow), clear);
                }
            }
            _mesh.vertices = _verts;
            _mesh.colors32 = _colours;
        }

        private void Put(ref int v, Vector2 at, Color32 colour)
        {
            _verts[v] = new Vector3(at.x, at.y, 0f);
            _colours[v] = colour;
            v++;
        }
    }

    [HarmonyPatch(typeof(InventoryToolCrest), nameof(InventoryToolCrest.Setup))]
    internal static class CrestLifePatch
    {
        private static void Postfix(InventoryToolCrest __instance, ToolCrest newCrestData)
        {
            try
            {
                VoidCrestLife.Attach(__instance, newCrestData);
            }
            catch (Exception e)
            {
                Plugin.Log.LogError("CrestLife: " + e);
            }
        }
    }
}
