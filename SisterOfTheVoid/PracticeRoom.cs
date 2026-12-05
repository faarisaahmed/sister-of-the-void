using System.Collections;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace SisterOfTheVoid
{
    /// <summary>
    /// Somewhere to practise: a long, level hall with one enemy standing in
    /// it that neither moves, nor fights back, nor dies.
    ///
    /// The hall is Song_25, the Citadel's grand gallery - its right half is
    /// 150 units of dead flat floor under a high roof, the plainest stretch
    /// of ground in the game (found by measuring every room's terrain).
    /// The enemy is one of the hall's own, a Grand Reed: whichever is
    /// nearest is stood in front of her and frozen, and the rest of what
    /// lives there is switched off.
    /// </summary>
    internal static class PracticeRoom
    {
        private const string Hall = "Song_25";
        private const string HallGate = "left1";
        private const float FloorY = 5f;
        private const float HeroX = 168f, DummyX = 175f;

        private static bool _busy;

        public static void Go(MonoBehaviour host)
        {
            if (_busy || HeroController.instance == null || GameManager.instance == null)
                return;
            host.StartCoroutine(Run());
        }

        private static IEnumerator Run()
        {
            _busy = true;
            try
            {
                GameManager gm = GameManager.instance;
                if (SceneManager.GetActiveScene().name != Hall)
                {
                    gm.BeginSceneTransition(new GameManager.SceneLoadInfo
                    {
                        SceneName = Hall,
                        EntryGateName = HallGate,
                        PreventCameraFadeOut = false,
                        WaitForSceneTransitionCameraFade = true,
                        Visualization = GameManager.SceneLoadVisualizations.Default,
                        AlwaysUnloadUnusedAssets = true,
                    });
                    float until = Time.realtimeSinceStartup + 30f;
                    yield return null;
                    while (Time.realtimeSinceStartup < until
                           && (SceneManager.GetActiveScene().name != Hall || gm.IsInSceneTransition
                               || HeroController.instance == null || !HeroController.instance.acceptingInput))
                        yield return null;
                }

                HeroController hero = HeroController.instance;
                if (hero == null || SceneManager.GetActiveScene().name != Hall)
                {
                    Plugin.Log.LogWarning("Practice room: never arrived in " + Hall + ".");
                    yield break;
                }

                // feet 1.55 under her centre
                hero.transform.position = new Vector3(HeroX, FloorY + 1.6f, hero.transform.position.z);
                var body = hero.GetComponent<Rigidbody2D>();
                if (body != null) body.linearVelocity = Vector2.zero;
                hero.FaceRight();

                // the hall's enemies can take a moment to wake
                PracticeDummy dummy = Object.FindFirstObjectByType<PracticeDummy>();
                float giveUp = Time.time + 4f;
                while (dummy == null && Time.time < giveUp)
                {
                    HealthManager best = null; float bestD = float.MaxValue;
                    foreach (HealthManager hm in Object.FindObjectsByType<HealthManager>(FindObjectsSortMode.None))
                    {
                        if (hm == null || hm.isDead || !hm.isActiveAndEnabled) continue;
                        float d = Mathf.Abs(hm.transform.position.x - DummyX);
                        if (d < bestD) { bestD = d; best = hm; }
                    }
                    if (best != null)
                    {
                        best.transform.position = new Vector3(DummyX, FloorY + 2f, best.transform.position.z);
                        dummy = best.gameObject.AddComponent<PracticeDummy>();
                        dummy.FloorY = FloorY;
                    }
                    else
                        yield return new WaitForSeconds(0.25f);
                }
                Plugin.Log.LogInfo(dummy != null
                    ? "Practice room ready: " + dummy.name + " is the dummy."
                    : "Practice room: nothing alive in the hall to make a dummy of.");
            }
            finally
            {
                _busy = false;
            }
        }
    }

    /// <summary>
    /// What makes an enemy a dummy: its own behaviour never starts, it is
    /// pinned where it stands, touching it does nothing, and its health is
    /// topped back up after every hit.
    /// </summary>
    internal sealed class PracticeDummy : MonoBehaviour
    {
        private const int Health = 100000;

        public float FloorY;
        private HealthManager _hm;
        private bool _placed;

        private void Awake()
        {
            _hm = GetComponent<HealthManager>();
            foreach (PlayMakerFSM fsm in GetComponentsInChildren<PlayMakerFSM>(true))
                fsm.enabled = false;
            foreach (DamageHero d in GetComponentsInChildren<DamageHero>(true))
                d.enabled = false;
            if (_hm != null) _hm.hp = Health;
        }

        private void Start()
        {
            foreach (Renderer r in GetComponents<Renderer>())
                r.enabled = true;
            var animator = GetComponent<tk2dSpriteAnimator>();
            if (animator != null && animator.Library != null)
            {
                tk2dSpriteAnimationClip idle = animator.Library.GetClipByName("Idle");
                if (idle == null)
                    foreach (tk2dSpriteAnimationClip c in animator.Library.clips)
                        if (c != null && c.name != null && c.name.ToLowerInvariant().Contains("idle")) { idle = c; break; }
                if (idle != null) animator.Play(idle);
            }
        }

        private float _nextSweep;

        private void LateUpdate()
        {
            if (_hm != null && _hm.hp < Health)
                _hm.hp = Health;
            // the hall to themselves: some of its own wake late
            if (Time.time >= _nextSweep)
            {
                _nextSweep = Time.time + 0.5f;
                foreach (HealthManager hm in FindObjectsByType<HealthManager>(FindObjectsSortMode.None))
                    if (hm != null && hm != _hm && hm.gameObject.activeSelf)
                        hm.gameObject.SetActive(false);
            }
            if (_placed)
                return;
            _placed = true;
            // stand it on the floor by its own collider, facing nothing in particular, then pin it
            Physics2D.SyncTransforms();
            var col = GetComponent<Collider2D>();
            if (col != null)
                transform.position += new Vector3(0f, FloorY - col.bounds.min.y, 0f);
            var body = GetComponent<Rigidbody2D>();
            if (body != null)
            {
                body.linearVelocity = Vector2.zero;
                body.constraints = RigidbodyConstraints2D.FreezeAll;
            }
        }
    }
}
