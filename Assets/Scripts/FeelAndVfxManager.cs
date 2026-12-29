using System.Collections;
using TMPro;
using Unity.Cinemachine;
using UnityEngine;

namespace Emberstep
{
    /// <summary>
    /// Pooled palette-only pixel VFX & combat feel:
    /// - Heavy ground-slam subtle screen shake (Cinemachine Impulse) + ground dust/sparks
    /// - Dummy hit sparks + floating damage numbers + brief heavy hit-stop
    /// - Dodge roll pixel afterimages
    /// - Drifting Death's Gambit crimson leaves across the courtyard
    /// </summary>
    public class FeelAndVfxManager : MonoBehaviour
    {
        public static FeelAndVfxManager Instance { get; private set; }

        [Header("Combat Feel Tunables")]
        [SerializeField] float heavySlamShakeForce = 0.22f;
        [SerializeField] float heavyHitStopSeconds = 0.055f;

        ParticleSystem _hitSparks;
        ParticleSystem _groundSlamBurst;
        ParticleSystem _movePuff;
        ParticleSystem _crimsonLeaves;
        CinemachineImpulseSource _impulseSource;
        Coroutine _hitStopRoutine;

        public ParticleSystem HitSparks => _hitSparks;
        public ParticleSystem GroundSlamBurst => _groundSlamBurst;

        void Awake()
        {
            if (Instance != null && Instance != this)
            {
                Destroy(gameObject);
                return;
            }
            Instance = this;

            _impulseSource = gameObject.AddComponent<CinemachineImpulseSource>();
            _impulseSource.ImpulseDefinition.ImpulseShape = CinemachineImpulseDefinition.ImpulseShapes.Bump;
            _impulseSource.ImpulseDefinition.ImpulseDuration = 0.16f;

            _hitSparks = CreateBurst("VFX_HitSparks", Palette.SlashLight, 0.36f, 0.18f, 4.2f, 0.9f, 20);
            _groundSlamBurst = CreateBurst("VFX_HeavyGroundSlam", Palette.SlashHeavyCore, 0.52f, 0.26f, 4.8f, 1.4f, 20);
            _movePuff = CreateBurst("VFX_MovePuff", Palette.GroundHighlight, 0.28f, 0.16f, 1.5f, 0.15f, 15);
            _crimsonLeaves = CreateDriftingLeaves("VFX_CrimsonLeaves");
        }

        void Start()
        {
            if (GameLoop.Instance != null)
            {
                GameLoop.Instance.DummyHit += OnDummyHit;
                GameLoop.Instance.HeavyGroundSlam += OnHeavyGroundSlam;
            }
        }

        void OnDestroy()
        {
            if (GameLoop.Instance != null)
            {
                GameLoop.Instance.DummyHit -= OnDummyHit;
                GameLoop.Instance.HeavyGroundSlam -= OnHeavyGroundSlam;
            }
            if (Instance == this) Instance = null;
        }

        void OnDummyHit(Vector3 pos, int damage, bool isHeavy, int combo)
        {
            _hitSparks.transform.position = pos;
            var main = _hitSparks.main;
            main.startColor = isHeavy ? Palette.SlashHeavyCore : Palette.SlashLight;
            _hitSparks.Emit(isHeavy ? 18 : 10);

            string label = isHeavy ? $"{damage}!" : damage.ToString();
            SpawnFloatingDamage(pos + Vector3.up * 0.45f, label, isHeavy ? Palette.SlashHeavyCore : Palette.SlashLight, isHeavy ? 5.6f : 4.0f);

            if (isHeavy)
            {
                if (_hitStopRoutine != null) StopCoroutine(_hitStopRoutine);
                _hitStopRoutine = StartCoroutine(HitStop());
            }
        }

        void OnHeavyGroundSlam(Vector3 impactPos)
        {
            _groundSlamBurst.transform.position = impactPos;
            _groundSlamBurst.Emit(20);
            _movePuff.transform.position = impactPos;
            _movePuff.Emit(10);
            _impulseSource?.GenerateImpulseWithForce(heavySlamShakeForce);
        }

        public void PlayLandPuff(Vector3 pos)
        {
            _movePuff.transform.position = pos + Vector3.up * 0.1f;
            _movePuff.Emit(5);
        }

        public void PlayJumpPuff(Vector3 pos)
        {
            _movePuff.transform.position = pos + Vector3.up * 0.1f;
            _movePuff.Emit(4);
        }

        public void SpawnRollAfterimage(Vector3 pos, Sprite sprite, int facing, Quaternion rot, Vector3 scale)
        {
            if (sprite == null) return;
            var go = new GameObject("RollAfterimage");
            go.transform.position = pos;
            go.transform.rotation = rot;
            go.transform.localScale = new Vector3(Mathf.Abs(scale.x) * facing, Mathf.Abs(scale.y), 1f);
            var sr = go.AddComponent<SpriteRenderer>();
            sr.sprite = sprite;
            sr.sortingOrder = 4;
            sr.color = Palette.WithAlpha(Palette.HeroScarf, 0.42f);
            StartCoroutine(FadeAfterimage(go, sr));
        }

        IEnumerator FadeAfterimage(GameObject go, SpriteRenderer sr)
        {
            yield return Ease.Tween(0.18f, t =>
            {
                if (sr != null) sr.color = Palette.WithAlpha(Palette.HeroScarf, Mathf.Lerp(0.45f, 0f, t));
            }, Ease.OutCubic, unscaled: false);
            if (go != null) Destroy(go);
        }

        IEnumerator HitStop()
        {
            if (GameLoop.Instance == null || GameLoop.Instance.State != RunState.Running) yield break;
            Time.timeScale = 0.05f;
            yield return new WaitForSecondsRealtime(heavyHitStopSeconds);
            if (GameLoop.Instance != null && GameLoop.Instance.State == RunState.Running)
                Time.timeScale = 1f;
        }

        void SpawnFloatingDamage(Vector3 worldPos, string text, Color color, float size)
        {
            var go = new GameObject("FloatingDamage");
            go.transform.position = worldPos;
            var tmp = go.AddComponent<TextMeshPro>();
            tmp.text = text;
            tmp.fontSize = size;
            tmp.fontStyle = FontStyles.Bold;
            tmp.alignment = TextAlignmentOptions.Center;
            tmp.color = color;
            tmp.sortingOrder = 25;
            StartCoroutine(AnimateDamage(go, tmp, worldPos, color));
        }

        IEnumerator AnimateDamage(GameObject go, TextMeshPro tmp, Vector3 start, Color baseCol)
        {
            yield return Ease.Tween(0.62f, t =>
            {
                if (go == null) return;
                go.transform.position = start + Vector3.up * (1.05f * t);
                if (Camera.main != null)
                    go.transform.rotation = Quaternion.LookRotation(go.transform.position - Camera.main.transform.position);
                tmp.color = Palette.WithAlpha(baseCol, 1f - t);
            }, Ease.OutCubic, unscaled: false);
            if (go != null) Destroy(go);
        }

        ParticleSystem CreateBurst(string name, Color color, float life, float size, float speed, float grav, int sortingOrder)
        {
            var go = new GameObject(name);
            go.transform.SetParent(transform, false);
            var ps = go.AddComponent<ParticleSystem>();
            var main = ps.main;
            main.playOnAwake = false;
            main.loop = false;
            main.startLifetime = life;
            main.startSize = size;
            main.startSpeed = speed;
            main.gravityModifier = grav;
            main.startColor = color;
            main.simulationSpace = ParticleSystemSimulationSpace.World;

            var em = ps.emission;
            em.enabled = false;

            var sh = ps.shape;
            sh.shapeType = ParticleSystemShapeType.Circle;
            sh.radius = 0.2f;

            var sol = ps.sizeOverLifetime;
            sol.enabled = true;
            sol.size = new ParticleSystem.MinMaxCurve(1f, AnimationCurve.Linear(0f, 1f, 1f, 0f));

            ConfigureRenderer(go, sortingOrder);
            return ps;
        }

        ParticleSystem CreateDriftingLeaves(string name)
        {
            var go = new GameObject(name);
            go.transform.SetParent(transform, false);
            go.transform.position = new Vector3(0f, 10.5f, 0f);
            var ps = go.AddComponent<ParticleSystem>();
            var main = ps.main;
            main.loop = true;
            main.playOnAwake = true;
            main.maxParticles = 45;
            main.startLifetime = 8.5f;
            main.startSize = 0.28f;
            main.startSpeed = 0.75f;
            main.gravityModifier = 0.05f;
            main.simulationSpace = ParticleSystemSimulationSpace.World;

            var grad = new Gradient();
            grad.SetKeys(
                new[] { new GradientColorKey(Palette.LeafBright, 0f), new GradientColorKey(Palette.LeafMid, 1f) },
                new[] { new GradientAlphaKey(0.92f, 0f), new GradientAlphaKey(0.92f, 1f) });
            main.startColor = new ParticleSystem.MinMaxGradient(grad);

            var em = ps.emission;
            em.rateOverTime = 5.0f;

            var sh = ps.shape;
            sh.shapeType = ParticleSystemShapeType.Box;
            sh.scale = new Vector3(28f, 1.5f, 28f);

            var vel = ps.velocityOverLifetime;
            vel.enabled = true;
            vel.x = new ParticleSystem.MinMaxCurve(-0.85f);
            vel.y = new ParticleSystem.MinMaxCurve(-0.65f);
            vel.z = new ParticleSystem.MinMaxCurve(0.45f);

            ConfigureRenderer(go, 14, SpriteFactory.LeafPetal.texture);
            ps.Play();
            return ps;
        }

        static void ConfigureRenderer(GameObject go, int sortingOrder, Texture2D tex = null)
        {
            var r = go.GetComponent<ParticleSystemRenderer>();
            var mat = new Material(Shader.Find("Sprites/Default"));
            mat.mainTexture = tex != null ? tex : SpriteFactory.PixelDot.texture;
            r.sharedMaterial = mat;
            r.sortingOrder = sortingOrder;
        }
    }
}
