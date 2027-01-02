using System;
using UnityEngine;

namespace Emberstep
{
    /// <summary>
    /// Brings the walled town to life: villagers walking their routes and stopping on the way, people at work who turn to a passing hero,
    /// drifting autumn maple leaves around the hero, soaring birds above the rooftops, and warm forge hearth embers.
    /// Routes pause while an elemental effect controls the character.
    /// </summary>
    public class TownLife : MonoBehaviour
    {
        [Serializable]
        public class Walker
        {
            public Transform root;
            public Townsfolk body;
            public Vector3[] route;
            public float speed = 1.45f;
            public int index;
            public float phase;
            public float waitTimer;
            [NonSerialized] public float pace;
        }

        [Serializable]
        public class StationaryNpc
        {
            public Transform root;
            public Quaternion baseRotation;
            public float phase;
            public bool lookAtHero = true;
            [NonSerialized] public Townsfolk body;
        }

        struct SkyBird
        {
            public Transform root;
            public Transform leftWing;
            public Transform rightWing;
            public float radius;
            public float height;
            public float angularSpeed;
            public float angle;
            public float flapPhase;
            public float flapRate;
        }

        [SerializeField] Walker[] walkers = Array.Empty<Walker>();
        [SerializeField] StationaryNpc[] stationaryNpcs = Array.Empty<StationaryNpc>();

        [Header("Ambient Visuals")]
        [SerializeField] Material leafMaterial;
        [SerializeField] Material birdMaterial;
        [SerializeField] Material emberMaterial;

        Transform _leafEmitter;
        SkyBird[] _birds = Array.Empty<SkyBird>();
        Light _forgeLight;
        float _forgeBaseIntensity;
        float _forgePhase;

        public Walker[] Walkers => walkers;
        public StationaryNpc[] StationaryNpcs => stationaryNpcs;

        void Awake()
        {
            StrikeProp.Prepare(GameObject.Find("Arena_CircularCourtyard/Environment/Props"));
            TownStructure.Prepare(transform);
            foreach (var npc in stationaryNpcs)
                if (npc?.root != null) npc.body = npc.root.GetComponent<Townsfolk>();
            CreateAmbientLeaves();
            CreateSkyBirds();
            CreateForgeAmbience();
        }

        void Update()
        {
            float dt = Time.deltaTime;
            float t = Time.time;
            var hero = PlayerController3D.Hero;
            Vector3 heroPos = hero != null ? hero.transform.position : Vector3.zero;
            bool hasHero = hero != null;

            UpdateWalkers(dt, t, heroPos, hasHero);
            UpdateStationary(dt, heroPos, hasHero);
            UpdateLeaves(dt, heroPos, hasHero);
            UpdateBirds(dt, t);
            UpdateForgeLight(t);
        }

        /// <summary>Which ward of the town a place belongs to (the street grid of ArtSource/town_plan.py).</summary>
        public static string WardAt(Vector3 p)
        {
            float x = Mathf.Abs(p.x);
            if (x < 23.7f && Mathf.Abs(p.z) < 20f) return "plaza";
            if (p.z < -49f) return p.x > 0f && x < 45.3f ? "garden" : "homes";
            if (p.z < -20f) return "canal";
            if (p.z > 20f && x < 23.7f) return "shrine";
            if (p.z > 37.4f) return "homes";
            return p.x < 0f ? "market" : "craft";
        }

        void UpdateWalkers(float dt, float t, Vector3 heroPos, bool hasHero)
        {
            for (int i = 0; i < walkers.Length; i++)
            {
                var w = walkers[i];
                if (w == null || w.root == null || w.route == null || w.route.Length == 0) continue;
                if (w.body != null && w.body.Impact.Stopped) { w.body.Pace = w.pace = 0f; continue; }
                int idx = Mathf.Clamp(w.index, 0, w.route.Length - 1);
                Vector3 pos = w.root.position, way = w.route[idx] - pos;
                way.y = 0f;
                float dist = way.magnitude, want = w.speed;
                if (w.body != null && w.body.Impact.Slowed) want *= PlayerController3D.WaterSpeed;

                if (w.waitTimer > 0f) { w.waitTimer -= dt; want = 0f; }
                else if (dist < 0.2f)
                {
                    w.index = (idx + 1) % w.route.Length;
                    // Some corners are worth a stop: a look at a stall, a breath on the bridge
                    float whim = Mathf.Repeat(Mathf.Sin(w.phase * 13.37f + w.index * 2.1f + Mathf.Floor(t * 0.1f)) * 43.7f, 1f);
                    if (whim < 0.22f) w.waitTimer = 2.5f + whim * 14f;
                }
                if (want > 0f && dist > 0.01f)
                {
                    Vector3 dir = way / dist;
                    // Nobody walks through the hero or into the back of the person in front
                    if (hasHero && Blocks(heroPos - pos, dir, 1.5f)) want = 0f;
                    for (int k = 0; k < walkers.Length && want > 0f; k++)
                    {
                        var o = walkers[k];
                        if (k == i || o == null || o.root == null || (o.body != null && o.body.Impact.Down)) continue;
                        Vector3 gap = o.root.position - pos;
                        if (gap.sqrMagnitude < 1.7f && Vector3.Dot(o.root.forward, w.root.forward) > 0.3f && Blocks(gap, dir, 1.3f)) want = Mathf.Min(want, o.pace * 0.85f);
                    }
                    w.root.rotation = Quaternion.Slerp(w.root.rotation, Quaternion.LookRotation(dir), 1f - Mathf.Exp(-4.5f * dt));
                }
                bool startled = w.body != null && w.body.Startled;
                w.pace = Mathf.MoveTowards(w.pace, startled ? 0f : want, dt * (startled ? 9f : 2.4f));
                if (dist > 0.01f) w.root.position = pos + way / dist * Mathf.Min(dist, w.pace * dt);
                if (w.body != null) w.body.Pace = w.pace;
            }
        }

        static bool Blocks(Vector3 gap, Vector3 dir, float reach)
        {
            gap.y = 0f;
            float d = gap.magnitude;
            return d < reach && d > 0.01f && Vector3.Dot(dir, gap / d) > 0.45f;
        }

        void UpdateStationary(float dt, Vector3 heroPos, bool hasHero)
        {
            for (int i = 0; i < stationaryNpcs.Length; i++)
            {
                var s = stationaryNpcs[i];
                if (s == null || s.root == null || !s.lookAtHero) continue;
                if (s.body != null && s.body.Impact.Stopped) continue;
                Quaternion want = s.baseRotation;
                Vector3 toHero = heroPos - s.root.position;
                toHero.y = 0f;
                float sq = toHero.sqrMagnitude;
                if (hasHero && sq > 0.25f && sq < 5f * 5f)
                {
                    float yaw = s.baseRotation.eulerAngles.y, to = Mathf.Atan2(toHero.x, toHero.z) * Mathf.Rad2Deg;
                    want = Quaternion.Euler(0f, yaw + Mathf.Clamp(Mathf.DeltaAngle(yaw, to), -30f, 30f), 0f);
                }
                s.root.rotation = Quaternion.Slerp(s.root.rotation, want, 1f - Mathf.Exp(-3f * dt));
            }
        }

        void CreateAmbientLeaves()
        {
            var go = new GameObject("AmbientMapleLeaves");
            go.transform.SetParent(transform, false);
            go.transform.position = new Vector3(0f, 6f, 0f);
            _leafEmitter = go.transform;

            var ps = go.AddComponent<ParticleSystem>();
            var main = ps.main;
            main.loop = true;
            main.playOnAwake = true;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.startLifetime = new ParticleSystem.MinMaxCurve(6.5f, 10.5f);
            main.startSpeed = new ParticleSystem.MinMaxCurve(0.15f, 0.45f);
            main.startSize = new ParticleSystem.MinMaxCurve(0.14f, 0.26f);
            main.startRotation3D = true;
            main.startRotationX = new ParticleSystem.MinMaxCurve(0f, Mathf.PI * 2f);
            main.startRotationY = new ParticleSystem.MinMaxCurve(0f, Mathf.PI * 2f);
            main.startRotationZ = new ParticleSystem.MinMaxCurve(0f, Mathf.PI * 2f);
            main.startColor = new ParticleSystem.MinMaxGradient(
                new Color(0.84f, 0.22f, 0.16f, 1f),
                new Color(0.95f, 0.56f, 0.18f, 1f));
            main.gravityModifier = 0.055f;
            main.maxParticles = 180;

            var emission = ps.emission;
            emission.rateOverTime = 14f;

            var shape = ps.shape;
            shape.shapeType = ParticleSystemShapeType.Box;
            shape.scale = new Vector3(28f, 10f, 28f);

            var vel = ps.velocityOverLifetime;
            vel.enabled = true;
            vel.space = ParticleSystemSimulationSpace.World;
            vel.x = new ParticleSystem.MinMaxCurve(0.45f, 1.05f);
            vel.y = new ParticleSystem.MinMaxCurve(-0.35f, -0.15f);
            vel.z = new ParticleSystem.MinMaxCurve(-0.35f, 0.45f);

            var rot = ps.rotationOverLifetime;
            rot.enabled = true;
            rot.separateAxes = true;
            rot.x = new ParticleSystem.MinMaxCurve(-1.8f, 1.8f);
            rot.y = new ParticleSystem.MinMaxCurve(-1.2f, 1.2f);
            rot.z = new ParticleSystem.MinMaxCurve(-2.0f, 2.0f);

            var renderer = go.GetComponent<ParticleSystemRenderer>();
            renderer.renderMode = ParticleSystemRenderMode.Billboard;
            renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            renderer.receiveShadows = false;
            if (leafMaterial != null) renderer.sharedMaterial = leafMaterial;
            else
            {
                var shader = Shader.Find("Universal Render Pipeline/Particles/Unlit") ?? Shader.Find("Sprites/Default");
                if (shader != null)
                {
                    var m = new Material(shader);
                    m.color = new Color(0.86f, 0.28f, 0.18f, 1f);
                    renderer.sharedMaterial = m;
                }
            }
            ps.Play();
        }

        void UpdateLeaves(float dt, Vector3 heroPos, bool hasHero)
        {
            if (_leafEmitter == null || !hasHero) return;
            Vector3 target = new Vector3(heroPos.x, heroPos.y + 6.5f, heroPos.z);
            _leafEmitter.position = Vector3.Lerp(_leafEmitter.position, target, 1f - Mathf.Exp(-3f * dt));
        }

        void CreateSkyBirds()
        {
            var group = new GameObject("SkyBirds").transform;
            group.SetParent(transform, false);

            Material mat = birdMaterial;
            if (mat == null)
            {
                var shader = Shader.Find("Universal Render Pipeline/Unlit") ?? Shader.Find("Sprites/Default");
                if (shader != null)
                {
                    mat = new Material(shader);
                    mat.color = new Color(0.18f, 0.19f, 0.24f, 1f);
                }
            }

            Mesh wingMesh = BuildWingMesh();
            const int count = 8;
            _birds = new SkyBird[count];
            for (int i = 0; i < count; i++)
            {
                var b = new GameObject("Bird_" + i).transform;
                b.SetParent(group, false);

                var l = new GameObject("WingL");
                l.transform.SetParent(b, false);
                l.AddComponent<MeshFilter>().sharedMesh = wingMesh;
                var lr = l.AddComponent<MeshRenderer>();
                lr.sharedMaterial = mat;
                lr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;

                var r = new GameObject("WingR");
                r.transform.SetParent(b, false);
                r.transform.localScale = new Vector3(-1f, 1f, 1f);
                r.AddComponent<MeshFilter>().sharedMesh = wingMesh;
                var rr = r.AddComponent<MeshRenderer>();
                rr.sharedMaterial = mat;
                rr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;

                float radius = 28f + (i % 4) * 14f + (i / 4) * 4f;
                float height = 20f + (i * 2.1f) % 14f;
                float dir = i % 2 == 0 ? 1f : -1f;
                _birds[i] = new SkyBird
                {
                    root = b,
                    leftWing = l.transform,
                    rightWing = r.transform,
                    radius = radius,
                    height = height,
                    angularSpeed = dir * (0.10f + (i % 3) * 0.03f),
                    angle = i * (Mathf.PI * 2f / count),
                    flapPhase = i * 1.13f,
                    flapRate = 4.4f + (i % 3) * 0.9f
                };
            }
        }

        static Mesh BuildWingMesh()
        {
            var mesh = new Mesh { name = "BirdWing" };
            mesh.vertices = new[]
            {
                new Vector3(0f, 0f, 0.22f),
                new Vector3(0.55f, 0.06f, -0.05f),
                new Vector3(0f, 0f, -0.18f),
                new Vector3(0.95f, 0.02f, -0.22f),
            };
            mesh.triangles = new[] { 0, 1, 2, 1, 3, 2, 2, 1, 0, 2, 3, 1 };
            mesh.RecalculateNormals();
            return mesh;
        }

        void UpdateBirds(float dt, float t)
        {
            if (_birds == null) return;
            for (int i = 0; i < _birds.Length; i++)
            {
                var b = _birds[i];
                if (b.root == null) continue;
                b.angle += b.angularSpeed * dt;
                float x = Mathf.Sin(b.angle) * b.radius;
                float z = Mathf.Cos(b.angle) * b.radius;
                float y = b.height + Mathf.Sin(t * 0.7f + b.flapPhase) * 1.4f;
                Vector3 pos = new Vector3(x, y, z);
                float nextAngle = b.angle + Mathf.Sign(b.angularSpeed) * 0.05f;
                Vector3 fwd = new Vector3(Mathf.Sin(nextAngle) * b.radius - x, 0f, Mathf.Cos(nextAngle) * b.radius - z).normalized;
                b.root.position = pos;
                b.root.rotation = Quaternion.LookRotation(fwd, Vector3.up) * Quaternion.Euler(0f, 0f, b.angularSpeed > 0 ? -12f : 12f);

                float flap = Mathf.Sin(t * b.flapRate + b.flapPhase) * 28f;
                b.leftWing.localRotation = Quaternion.Euler(0f, 0f, flap);
                b.rightWing.localRotation = Quaternion.Euler(0f, 0f, -flap);
                _birds[i] = b;
            }
        }

        void CreateForgeAmbience()
        {
            var forge = GameObject.Find("Forge_Stall_East");
            if (forge == null) return;

            var hearth = new GameObject("ForgeHearthEmbers").transform;
            hearth.SetParent(forge.transform, false);
            hearth.localPosition = new Vector3(0f, 1.75f, 0.95f);

            var lightGo = new GameObject("ForgeGlowLight");
            lightGo.transform.SetParent(hearth, false);
            lightGo.transform.localPosition = new Vector3(0f, 0.25f, -0.25f);
            _forgeLight = lightGo.AddComponent<Light>();
            _forgeLight.type = LightType.Point;
            _forgeLight.color = new Color(1f, 0.56f, 0.22f);
            _forgeBaseIntensity = 4.2f;
            _forgeLight.intensity = _forgeBaseIntensity;
            _forgeLight.range = 9.5f;
            _forgeLight.shadows = LightShadows.None;

            var ps = hearth.gameObject.AddComponent<ParticleSystem>();
            var main = ps.main;
            main.loop = true;
            main.playOnAwake = true;
            main.startLifetime = new ParticleSystem.MinMaxCurve(1.0f, 2.2f);
            main.startSpeed = new ParticleSystem.MinMaxCurve(0.6f, 1.6f);
            main.startSize = new ParticleSystem.MinMaxCurve(0.05f, 0.11f);
            main.startColor = new ParticleSystem.MinMaxGradient(
                new Color(1f, 0.72f, 0.25f, 1f),
                new Color(1f, 0.34f, 0.10f, 1f));
            main.gravityModifier = -0.08f;
            main.maxParticles = 40;

            var emission = ps.emission;
            emission.rateOverTime = 11f;

            var shape = ps.shape;
            shape.shapeType = ParticleSystemShapeType.Box;
            shape.scale = new Vector3(1.1f, 0.15f, 0.5f);

            var r = hearth.GetComponent<ParticleSystemRenderer>();
            r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            r.receiveShadows = false;
            if (emberMaterial != null) r.sharedMaterial = emberMaterial;
            else
            {
                var shader = Shader.Find("Universal Render Pipeline/Particles/Unlit") ?? Shader.Find("Sprites/Default");
                if (shader != null)
                {
                    var m = new Material(shader);
                    m.color = new Color(1f, 0.6f, 0.2f, 1f);
                    r.sharedMaterial = m;
                }
            }
            ps.Play();
        }

        void UpdateForgeLight(float t)
        {
            if (_forgeLight == null) return;
            _forgePhase = t * 5.2f;
            _forgeLight.intensity = _forgeBaseIntensity * (0.88f + 0.18f * Mathf.Sin(_forgePhase) + 0.08f * Mathf.Sin(_forgePhase * 2.7f));
        }
    }
}
