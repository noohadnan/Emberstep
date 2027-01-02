using System.Collections;
using TMPro;
using Unity.Cinemachine;
using UnityEngine;

namespace Emberstep
{
    /// <summary>Contact sparks, debris, camera impulses and short slowdowns for the courtyard.</summary>
    public class FeelAndVfxManager : MonoBehaviour
    {
        public static FeelAndVfxManager Instance { get; private set; }

        [Header("Combat Feel Tunables")]
        [SerializeField] float heavySlamShakeForce = 0.22f;
        [SerializeField] float heavyHitStopSeconds = 0.055f;

        ParticleSystem _hitSparks, _streaks;
        SunfallFx _fire;
        public float CameraPunch { get; private set; }

        void Update()
        {
            if (Time.timeScale > 0f) CameraPunch *= Mathf.Exp(-10f * Time.unscaledDeltaTime);
        }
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

            _fire = gameObject.AddComponent<SunfallFx>();
            _impulseSource = gameObject.AddComponent<CinemachineImpulseSource>();
            _impulseSource.ImpulseDefinition.ImpulseShape = CinemachineImpulseDefinition.ImpulseShapes.Bump;
            _impulseSource.ImpulseDefinition.ImpulseDuration = 0.16f;

            _hitSparks = CreateBurst("VFX_HitSparks", Palette.SlashLight, 0.36f, 0.18f, 4.2f, 0.9f, 20);
            _streaks = CreateBurst("VFX_CuttingSparks", Palette.SlashLight, 0.24f, 0.033f, 0f, 0.9f, 21);
            var streakRenderer = _streaks.GetComponent<ParticleSystemRenderer>();
            streakRenderer.renderMode = ParticleSystemRenderMode.Stretch;
            streakRenderer.velocityScale = 0.038f;
            streakRenderer.lengthScale = 2.5f;
            var shape = _streaks.shape;
            shape.enabled = false;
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
                GameLoop.Instance.Moment += OnMoment;
            }
        }

        void OnDestroy()
        {
            if (GameLoop.Instance != null)
            {
                GameLoop.Instance.DummyHit -= OnDummyHit;
                GameLoop.Instance.HeavyGroundSlam -= OnHeavyGroundSlam;
                GameLoop.Instance.Moment -= OnMoment;
            }
            if (Instance == this) Instance = null;
        }

        void OnDummyHit(Vector3 pos, int damage, bool isHeavy, int combo)
        {
            if (GameLoop.Instance.Duelist == null)
                SpawnFloatingDamage(pos + Vector3.up * 0.35f, damage.ToString(), isHeavy ? Palette.SlashHeavyCore : Palette.SlashLight, isHeavy ? 3.6f : 3.0f);
        }

        internal void BladeImpact(Vector3 point, Vector3 cut, bool heavy, bool clash)
        {
            Color tint = clash ? Palette.SwordBladeLight : heavy ? Palette.SlashHeavyCore : Palette.LanternCore;
            Scatter(point, cut, tint, heavy ? 19 : 10, heavy ? 9f : 6f);
            // An instant hot core reads on the very first frame, before the streaks separate.
            var core = new ParticleSystem.EmitParams
            {
                position = point, velocity = Vector3.zero, startColor = Palette.SlashLight,
                startSize = heavy ? 0.21f : 0.12f, startLifetime = 0.07f, applyShapeToPosition = false
            };
            _hitSparks.Emit(core, 1);
            CameraPunch = Mathf.Max(CameraPunch, heavy ? 1f : 0.36f);
            if (clash) return;
            if (heavy) _impulseSource?.GenerateImpulseWithForce(0.12f);
            SlowMotion(heavy ? 0.16f : 0.46f, heavy ? heavyHitStopSeconds : 0.026f);
        }

        internal void StoneClamp(Vector3 at)
        {
            Scatter(at, Vector3.up, Palette.SwordPommel, 17, 6f);
            _impulseSource?.GenerateImpulseWithForce(.16f);
            SlowMotion(.19f, .095f);
        }

        internal void RitualImpact(bool earth)
        {
            CameraPunch = earth ? 1f : .68f;
            _impulseSource?.GenerateImpulseWithForce(earth ? .23f : .12f);
            SlowMotion(earth ? .22f : .32f, .14f);
        }

        internal void SunfallImpact(Vector3 point, bool guarded)
        {
            if (!_fire.Ignited || !_fire.Burst(point, guarded)) return;
            CameraPunch = 1f;
            _impulseSource.GenerateImpulseWithForce(guarded ? 0.10f : 0.18f);
            Scatter(point, Vector3.up, Palette.LanternCore, guarded ? 16 : 32, 9f);
            SlowMotion(guarded ? 0.32f : 0.14f, guarded ? 0.09f : 0.19f);
            AudioSynthManager.Instance?.PlayFireBurst();
        }

        internal void SurfaceImpact(Vector3 point, Vector3 direction, bool heavy, bool wood)
        {
            Scatter(point, direction, wood ? Palette.SwordPommel : Palette.SwordBladeLight, heavy ? 12 : 6, wood ? 3f : 5f);
            AudioSynthManager.Instance?.PlaySurfaceImpact(wood);
            if (heavy) _impulseSource?.GenerateImpulseWithForce(0.07f);
        }

        // Specify world positions per particle. Two blades can strike different things during the same frame.
        void Scatter(Vector3 point, Vector3 direction, Color tint, int count, float speed)
        {
            for (int i = 0; i < count; i++)
            {
                var spray = new ParticleSystem.EmitParams
                {
                    position = point,
                    velocity = (direction * 0.78f + Vector3.up * 0.3f + Random.insideUnitSphere) * Random.Range(speed * 0.42f, speed),
                    startLifetime = Random.Range(0.095f, 0.29f),
                    startSize = Random.Range(0.018f, 0.049f),
                    startColor = i % 4 == 0 ? Palette.SlashLight : tint
                };
                _streaks.Emit(spray, 1);
            }
        }

        internal void GroundWave(Vector3 at, Vector3 forward, float distance)
        {
            Vector3 side = Vector3.Cross(Vector3.up, forward);
            for (float d = 0f; d < distance; d += 0.35f)
            {
                for (int sign = -1; sign <= 1; sign += 2)
                {
                    Vector3 p = at + d * forward + sign * side * (0.12f + d * 0.33f);
                    Scatter(p, forward + Vector3.up * 0.45f, Palette.SlashHeavyCore, 3, 4f);
                }
            }
        }

        void OnMoment(CombatMoment moment, Vector3 pos)
        {
            switch (moment)
            {
                case CombatMoment.Parry:
                    Burst(pos, Palette.LanternCore, 16);
                    Flash(pos, Palette.SlashLight, 0.7f, 0.09f);
                    _impulseSource?.GenerateImpulseWithForce(0.14f);
                    SlowMotion(0.05f, 0.06f);
                    break;
                case CombatMoment.Block:
                    Burst(pos, Palette.SwordBladeLight, 8);
                    _impulseSource?.GenerateImpulseWithForce(0.05f);
                    break;
                case CombatMoment.GuardBreak:
                    Burst(pos, Palette.UiAccent, 18);
                    _impulseSource?.GenerateImpulseWithForce(0.24f);
                    SlowMotion(0.25f, 0.12f);
                    break;
                case CombatMoment.PerfectDodge:
                    SlowMotion(0.55f, 0.18f);
                    break;
                case CombatMoment.Hurt:
                    Burst(pos, Palette.SlashHeavyEdge, 14);
                    _impulseSource?.GenerateImpulseWithForce(0.16f);
                    break;
                case CombatMoment.Glint: Flash(pos, Palette.SlashLight, 0.32f, 0.22f); break;
                case CombatMoment.Peril: Flash(pos, Palette.SlashHeavyEdge, 0.6f, 0.60f); break;
                case CombatMoment.Sunfall: _fire.Ignite(PlayerController3D.Hero); break;
                case CombatMoment.Art: Burst(pos, Palette.SlashHeavyCore, 12); break;
                case CombatMoment.Heal: Burst(pos, Palette.RoofTealLight, 16); break;
                case CombatMoment.DuelistFell: Burst(pos, Palette.SlashHeavyCore, 14); SlowMotion(0.4f, 0.45f); break;
                case CombatMoment.HeroFell: SlowMotion(0.3f, 0.5f); break;
            }
        }

        void Burst(Vector3 pos, Color color, int count)
        {
            _hitSparks.transform.position = pos;
            var main = _hitSparks.main;
            main.startColor = color;
            _hitSparks.Emit(count);
        }

        /// <summary>A four-pointed star that snaps open and fades, always facing the camera and never hidden by the fighters.</summary>
        void Flash(Vector3 pos, Color color, float size, float seconds)
        {
            var go = new GameObject("Flash");
            var cam = Camera.main;
            go.transform.position = cam != null ? Vector3.MoveTowards(pos, cam.transform.position, 0.9f) : pos;
            if (cam != null) go.transform.rotation = cam.transform.rotation;
            for (int i = 0; i < 2; i++)
            {
                var ray = new GameObject("Ray");
                ray.transform.SetParent(go.transform, false);
                ray.transform.localRotation = Quaternion.Euler(0f, 0f, 12f + 90f * i);
                var sr = ray.AddComponent<SpriteRenderer>();
                sr.sprite = SpriteFactory.UiCircle;
                sr.sortingOrder = 30;
                sr.color = color;
            }
            StartCoroutine(AnimateFlash(go, color, size, seconds));
        }

        IEnumerator AnimateFlash(GameObject go, Color color, float size, float seconds)
        {
            var rays = go.GetComponentsInChildren<SpriteRenderer>();
            float unit = 1f / Mathf.Max(0.01f, rays[0].sprite.bounds.size.x);
            yield return Ease.Tween(seconds, t =>
            {
                foreach (var r in rays)
                {
                    r.transform.localScale = new Vector3(size * unit * (0.4f + 0.6f * t), size * unit * 0.045f * (1f - t), 1f);
                    r.color = Palette.WithAlpha(color, 1f - t * t);
                }
            }, Ease.OutCubic, unscaled: true);
            Destroy(go);
        }

        float _slowUntil;

        /// <summary>Holds time back briefly. A longer hold already running is never cut short by a smaller one.</summary>
        public void SlowMotion(float scale, float seconds)
        {
            if (Time.unscaledTime + seconds < _slowUntil) return;
            _slowUntil = Time.unscaledTime + seconds;
            if (_hitStopRoutine != null) StopCoroutine(_hitStopRoutine);
            _hitStopRoutine = StartCoroutine(HitStop(scale, seconds));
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

        IEnumerator HitStop(float scale, float seconds)
        {
            if (GameLoop.Instance == null || GameLoop.Instance.State != RunState.Running) yield break;
            Time.timeScale = scale;
            yield return new WaitForSecondsRealtime(seconds);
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
            sh.shapeType = ParticleSystemShapeType.Sphere;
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
