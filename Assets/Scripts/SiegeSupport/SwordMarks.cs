using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.RenderGraphModule;
using UnityEngine.Rendering.Universal;

namespace Emberstep
{
    /// <summary>
    /// Leaves projected sword gashes on walls, props and ground where a blade swing lands.
    /// Draws active decal cubes inside a URP RenderGraph pass right after opaques so the depth
    /// texture is always populated and marks hug visible surfaces even when colliders are offset.
    /// Glows hot orange briefly before cooling into a dark cut, bursts splinters on impact, and
    /// reuses fixed pools with zero runtime heap allocation.
    /// </summary>
    public class SwordMarks : MonoBehaviour
    {
        public static SwordMarks Instance { get; private set; }

        const int MarkPoolSize = 48;
        const int SplinterPoolSize = 32;
        const int ArcRays = 7;
        const float LightLifetime = 12.0f;
        const float HeavyLifetime = 13.5f;

        static readonly int MarkParamsId = Shader.PropertyToID("_MarkParams");
        static readonly int MarkStyleId = Shader.PropertyToID("_MarkStyle");
        static readonly int BaseColorId = Shader.PropertyToID("_BaseColor");
        static readonly int SwordMarkDepthTexId = Shader.PropertyToID("_SwordMarkDepthTex");

        struct MarkSlot
        {
            public Matrix4x4 matrix;
            public MaterialPropertyBlock block;
            public bool active;
            public float age;
            public float lifetime;
            public float heavy;
            public float seed;
            public float curve;
            public float widthScale;
        }

        sealed class SwordMarkRenderPass : ScriptableRenderPass
        {
            static readonly ShaderTagId DepthOnlyTag = new ShaderTagId("DepthOnly");

            sealed class DepthPassData
            {
                public RendererListHandle list;
            }

            sealed class DrawPassData
            {
                public Mesh cubeMesh;
                public Material material;
                public MarkSlot[] marks;
                public TextureHandle depthTexture;
            }

            readonly SwordMarks _owner;

            public SwordMarkRenderPass(SwordMarks owner)
            {
                _owner = owner;
                renderPassEvent = RenderPassEvent.BeforeRenderingTransparents;
            }

            public override void RecordRenderGraph(RenderGraph renderGraph, ContextContainer frameData)
            {
                if (_owner == null || _owner._activeMarkCount <= 0 || _owner._cubeMesh == null || _owner._decalMaterial == null) return;

                UniversalResourceData resourceData = frameData.Get<UniversalResourceData>();
                UniversalRenderingData renderingData = frameData.Get<UniversalRenderingData>();
                UniversalCameraData cameraData = frameData.Get<UniversalCameraData>();
                UniversalLightData lightData = frameData.Get<UniversalLightData>();

                var desc = cameraData.cameraTargetDescriptor;
                desc.msaaSamples = 1;
                desc.depthStencilFormat = UnityEngine.Experimental.Rendering.GraphicsFormat.D32_SFloat;
                desc.graphicsFormat = UnityEngine.Experimental.Rendering.GraphicsFormat.None;
                TextureHandle depthTex = UniversalRenderer.CreateRenderGraphTexture(renderGraph, desc, "_SwordMarkDepth", true);

                // CourtyardToon implements DepthOnly (not DepthNormals), so build a dedicated single-sample depth texture.
                using (var builder = renderGraph.AddRasterRenderPass<DepthPassData>("SwordMarkDepthPrepass", out var depthData))
                {
                    var drawSettings = RenderingUtils.CreateDrawingSettings(DepthOnlyTag, renderingData, cameraData, lightData, SortingCriteria.CommonOpaque);
                    var filterSettings = new FilteringSettings(RenderQueueRange.opaque);
                    var rlParams = new RendererListParams(renderingData.cullResults, drawSettings, filterSettings);
                    depthData.list = renderGraph.CreateRendererList(rlParams);
                    builder.UseRendererList(depthData.list);
                    builder.SetRenderAttachmentDepth(depthTex, AccessFlags.Write);

                    builder.SetRenderFunc(static (DepthPassData data, RasterGraphContext rgContext) =>
                    {
                        rgContext.cmd.DrawRendererList(data.list);
                    });
                }

                using (var builder = renderGraph.AddRasterRenderPass<DrawPassData>("SwordMarks", out var passData))
                {
                    passData.cubeMesh = _owner._cubeMesh;
                    passData.material = _owner._decalMaterial;
                    passData.marks = _owner._marks;
                    passData.depthTexture = depthTex;

                    builder.SetRenderAttachment(resourceData.activeColorTexture, 0, AccessFlags.Write);
                    builder.UseTexture(depthTex, AccessFlags.Read);
                    builder.AllowGlobalStateModification(true);

                    builder.SetRenderFunc(static (DrawPassData data, RasterGraphContext rgContext) =>
                    {
                        rgContext.cmd.SetGlobalTexture(SwordMarkDepthTexId, data.depthTexture);
                        MarkSlot[] marks = data.marks;
                        for (int i = 0; i < marks.Length; i++)
                        {
                            if (marks[i].active)
                            {
                                rgContext.cmd.DrawMesh(data.cubeMesh, marks[i].matrix, data.material, 0, 0, marks[i].block);
                            }
                        }
                    });
                }
            }
        }

        struct SplinterSlot
        {
            public GameObject go;
            public Transform tr;
            public bool active;
            public float age;
            public float lifetime;
            public Vector3 velocity;
            public Vector3 spin;
            public Vector3 baseScale;
        }

        MarkSlot[] _marks;
        SplinterSlot[] _splinters;
        RaycastHit[] _hitBuffer;
        Mesh _cubeMesh;
        Mesh _splinterMesh;
        Material _decalMaterial;
        Material _splinterMaterial;
        Transform _collidersRoot;
        Collider _floorCollider;
        bool _lookedUpScene;
        int _nextMark;
        int _nextSplinter;
        int _activeMarkCount;
        Camera _configuredCamera;
        SwordMarkRenderPass _renderPass;
        Camera _cachedCam0;
        UniversalAdditionalCameraData _cachedCamData0;
        Camera _cachedCam1;
        UniversalAdditionalCameraData _cachedCamData1;
        uint _rng = 0x9E3779B9u;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics()
        {
            Instance = null;
        }

        void Awake()
        {
            if (Instance != null && Instance != this)
            {
                Destroy(this);
                return;
            }
            Instance = this;

            _hitBuffer = new RaycastHit[16];
            _cubeMesh = BuildUnitCube();
            _splinterMesh = BuildSplinterMesh();
            _renderPass = new SwordMarkRenderPass(this);

            Shader decalShader = Shader.Find("Emberstep/SwordMarkDecal");
            if (decalShader != null)
            {
                _decalMaterial = new Material(decalShader) { name = "SwordMarkDecal_Runtime" };
            }
            else
            {
                Debug.LogWarning("[SwordMarks] Shader Emberstep/SwordMarkDecal not found.");
            }

            Shader splinterShader = Shader.Find("Universal Render Pipeline/Unlit") ?? Shader.Find("Sprites/Default");
            if (splinterShader != null)
            {
                _splinterMaterial = new Material(splinterShader) { name = "SwordMarkSplinter_Runtime" };
                _splinterMaterial.SetColor(BaseColorId, new Color(0.72f, 0.54f, 0.36f, 1f));
            }

            _marks = new MarkSlot[MarkPoolSize];
            for (int i = 0; i < MarkPoolSize; i++)
            {
                _marks[i] = new MarkSlot
                {
                    matrix = Matrix4x4.identity,
                    block = new MaterialPropertyBlock()
                };
            }

            _splinters = new SplinterSlot[SplinterPoolSize];
            for (int i = 0; i < SplinterPoolSize; i++)
            {
                var go = new GameObject("SwordSplinter_" + i);
                go.transform.SetParent(transform, false);
                var mf = go.AddComponent<MeshFilter>();
                mf.sharedMesh = _splinterMesh;
                var mr = go.AddComponent<MeshRenderer>();
                mr.sharedMaterial = _splinterMaterial;
                mr.shadowCastingMode = ShadowCastingMode.Off;
                mr.receiveShadows = false;
                go.SetActive(false);

                _splinters[i] = new SplinterSlot
                {
                    go = go,
                    tr = go.transform
                };
            }
        }

        void OnEnable()
        {
            RenderPipelineManager.beginCameraRendering += OnBeginCameraRendering;
        }

        void OnDisable()
        {
            RenderPipelineManager.beginCameraRendering -= OnBeginCameraRendering;
        }

        void OnDestroy()
        {
            if (Instance == this) Instance = null;
            if (_cubeMesh != null) Destroy(_cubeMesh);
            if (_splinterMesh != null) Destroy(_splinterMesh);
            if (_decalMaterial != null) Destroy(_decalMaterial);
            if (_splinterMaterial != null) Destroy(_splinterMaterial);
        }

        void OnBeginCameraRendering(ScriptableRenderContext context, Camera cam)
        {
            if (_activeMarkCount <= 0 || _renderPass == null || cam == null || cam.cameraType != CameraType.Game) return;

            UniversalAdditionalCameraData data = GetCachedCameraData(cam);
            if (data != null && data.scriptableRenderer != null)
            {
                data.scriptableRenderer.EnqueuePass(_renderPass);
            }
        }

        UniversalAdditionalCameraData GetCachedCameraData(Camera cam)
        {
            if (cam == _cachedCam0) return _cachedCamData0;
            if (cam == _cachedCam1) return _cachedCamData1;

            UniversalAdditionalCameraData data = cam.GetUniversalAdditionalCameraData();
            if (_cachedCam0 == null)
            {
                _cachedCam0 = cam;
                _cachedCamData0 = data;
            }
            else
            {
                _cachedCam1 = cam;
                _cachedCamData1 = data;
            }
            return data;
        }

        void Update()
        {
            if (_activeMarkCount > 0) EnsureCameraDepthTexture();

            float dt = Time.deltaTime;
            if (dt <= 0f) return;

            for (int i = 0; i < MarkPoolSize; i++)
            {
                if (!_marks[i].active) continue;
                _marks[i].age += dt;
                if (_marks[i].age >= _marks[i].lifetime)
                {
                    _marks[i].active = false;
                    _activeMarkCount--;
                    continue;
                }
                _marks[i].block.SetVector(MarkParamsId, new Vector4(_marks[i].age, _marks[i].lifetime, _marks[i].heavy, _marks[i].seed));
            }

            for (int i = 0; i < SplinterPoolSize; i++)
            {
                if (!_splinters[i].active) continue;
                _splinters[i].age += dt;
                if (_splinters[i].age >= _splinters[i].lifetime)
                {
                    _splinters[i].active = false;
                    _splinters[i].go.SetActive(false);
                    continue;
                }

                Vector3 vel = _splinters[i].velocity;
                vel.y -= 13.5f * dt;
                vel.x *= Mathf.Max(0f, 1f - 1.6f * dt);
                vel.z *= Mathf.Max(0f, 1f - 1.6f * dt);
                Vector3 pos = _splinters[i].tr.position + vel * dt;
                if (pos.y < 0.02f && vel.y < 0f)
                {
                    pos.y = 0.02f;
                    vel.y = -vel.y * 0.25f;
                    vel.x *= 0.55f;
                    vel.z *= 0.55f;
                }
                _splinters[i].velocity = vel;
                _splinters[i].tr.position = pos;
                _splinters[i].tr.Rotate(_splinters[i].spin * dt, Space.Self);

                float fade = 1f - Mathf.Clamp01((_splinters[i].age - _splinters[i].lifetime * 0.6f) / (_splinters[i].lifetime * 0.4f));
                _splinters[i].tr.localScale = _splinters[i].baseScale * fade;
            }
        }

        /// <summary>Casts across the swing arc and leaves a projected cut mark where the blade hits a wall, prop or floor.</summary>
        public void Cut(Vector3 origin, Vector3 forward, float range, float arc, bool heavy)
        {
            if (_decalMaterial == null || range <= 0.05f) return;
            EnsureSceneRefs();
            EnsureCameraDepthTexture();

            if (forward.sqrMagnitude < 0.0001f) forward = Vector3.forward;
            forward.Normalize();

            bool foundHit = false;
            RaycastHit bestHit = default;
            float bestScore = float.PositiveInfinity;

            bool pitchedDown = forward.y <= -0.22f;
            float clampedArc = Mathf.Clamp(arc, 0f, 120f);

            if (pitchedDown)
            {
                Vector3 castOrigin = origin + Vector3.up * 1.15f;
                for (int i = 0; i < ArcRays; i++)
                {
                    float frac = ArcRays > 1 ? (i / (float)(ArcRays - 1)) * 2f - 1f : 0f;
                    Vector3 dir = Quaternion.AngleAxis(frac * clampedArc, Vector3.up) * forward;
                    if (TryCastValid(castOrigin, dir, range, out RaycastHit hit))
                    {
                        float score = Mathf.Abs(frac) * 0.5f + hit.distance * 0.1f;
                        if (!foundHit || score < bestScore)
                        {
                            foundHit = true;
                            bestHit = hit;
                            bestScore = score;
                        }
                    }
                }
            }
            else
            {
                Vector3 flatFwd = new Vector3(forward.x, 0f, forward.z);
                if (flatFwd.sqrMagnitude < 0.0001f) flatFwd = Vector3.forward;
                flatFwd.Normalize();

                float height0 = origin.y + 1.10f;
                float height1 = origin.y + 0.55f;

                for (int h = 0; h < 2; h++)
                {
                    Vector3 castOrigin = new Vector3(origin.x, h == 0 ? height0 : height1, origin.z);
                    for (int i = 0; i < ArcRays; i++)
                    {
                        float frac = ArcRays > 1 ? (i / (float)(ArcRays - 1)) * 2f - 1f : 0f;
                        Vector3 dir = Quaternion.AngleAxis(frac * clampedArc, Vector3.up) * flatFwd;
                        if (TryCastValid(castOrigin, dir, range, out RaycastHit hit))
                        {
                            float score = Mathf.Abs(frac) * 0.55f + hit.distance * 0.12f + h * 0.15f;
                            if (!foundHit || score < bestScore)
                            {
                                foundHit = true;
                                bestHit = hit;
                                bestScore = score;
                            }
                        }
                    }
                }
            }

            if (!foundHit) return;

            PlaceMark(bestHit.point, bestHit.normal, bestHit.collider == _floorCollider, heavy);
            SpawnSplinters(bestHit.point, bestHit.normal, heavy);
            MobVoices.Instance?.Play(bestHit.collider == _floorCollider ? TownSound.SwordOnStone : TownSound.SwordOnWood, bestHit.point, heavy ? 1.3f : 1f);
        }

        /// <summary>Immediately hides every active mark and splinter.</summary>
        public void Clear()
        {
            if (_marks != null)
            {
                for (int i = 0; i < MarkPoolSize; i++) _marks[i].active = false;
            }
            if (_splinters != null)
            {
                for (int i = 0; i < SplinterPoolSize; i++)
                {
                    _splinters[i].active = false;
                    if (_splinters[i].go != null) _splinters[i].go.SetActive(false);
                }
            }
            _activeMarkCount = 0;
        }

        bool TryCastValid(Vector3 origin, Vector3 dir, float range, out RaycastHit best)
        {
            best = default;
            int count = Physics.RaycastNonAlloc(origin, dir, _hitBuffer, range, ~0, QueryTriggerInteraction.Ignore);
            bool found = false;
            float bestDist = float.PositiveInfinity;

            for (int i = 0; i < count; i++)
            {
                RaycastHit hit = _hitBuffer[i];
                Collider col = hit.collider;
                if (col == null) continue;
                if (!IsValidTarget(col)) continue;
                if (hit.distance < bestDist)
                {
                    bestDist = hit.distance;
                    best = hit;
                    found = true;
                }
            }
            return found;
        }

        bool IsValidTarget(Collider col)
        {
            if (col == _floorCollider) return true;
            if (_collidersRoot == null) return false;
            Transform t = col.transform;
            return t.parent == _collidersRoot || t.IsChildOf(_collidersRoot);
        }

        void PlaceMark(Vector3 point, Vector3 normal, bool isFloor, bool heavy)
        {
            int idx = _nextMark;
            _nextMark = (_nextMark + 1) % MarkPoolSize;

            ref MarkSlot slot = ref _marks[idx];
            if (!slot.active) _activeMarkCount++;

            normal.Normalize();
            Vector3 refUp = Mathf.Abs(normal.y) > 0.85f ? Vector3.forward : Vector3.up;
            Vector3 tangent = Vector3.Cross(refUp, normal).normalized;
            float angle = isFloor
                ? NextFloat() * 360f
                : Mathf.Lerp(-38f, 38f, NextFloat()) + (NextFloat() < 0.5f ? 0f : 18f);
            Vector3 slashAxis = Quaternion.AngleAxis(angle, normal) * tangent;
            Vector3 bitangent = Vector3.Cross(normal, slashAxis).normalized;

            float length = heavy
                ? Mathf.Lerp(1.25f, 1.85f, NextFloat())
                : Mathf.Lerp(0.75f, 1.25f, NextFloat());
            float height = heavy
                ? Mathf.Lerp(0.46f, 0.62f, NextFloat())
                : Mathf.Lerp(0.28f, 0.40f, NextFloat());
            // Deep projection box catches visible walls that sit slightly behind or ahead of their colliders.
            float depth = isFloor ? 0.85f : 2.20f;
            float inset = isFloor ? 0.06f : 0.25f;

            slot.matrix = Matrix4x4.TRS(
                point - normal * inset,
                Quaternion.LookRotation(normal, bitangent),
                new Vector3(length, height, depth));

            slot.active = true;
            slot.age = 0f;
            slot.lifetime = heavy ? HeavyLifetime : LightLifetime;
            slot.heavy = heavy ? 1f : 0f;
            slot.seed = NextFloat() * 100f;
            slot.curve = Mathf.Lerp(-0.24f, 0.24f, NextFloat());
            slot.widthScale = Mathf.Lerp(0.82f, 1.22f, NextFloat());

            slot.block.SetVector(MarkParamsId, new Vector4(slot.age, slot.lifetime, slot.heavy, slot.seed));
            slot.block.SetVector(MarkStyleId, new Vector4(slot.curve, slot.widthScale, 0f, 0f));
        }

        void SpawnSplinters(Vector3 point, Vector3 normal, bool heavy)
        {
            int count = heavy ? 12 : 7;
            normal.Normalize();
            Vector3 refUp = Mathf.Abs(normal.y) > 0.85f ? Vector3.forward : Vector3.up;
            Vector3 t1 = Vector3.Cross(refUp, normal).normalized;
            Vector3 t2 = Vector3.Cross(normal, t1).normalized;

            for (int i = 0; i < count; i++)
            {
                int idx = _nextSplinter;
                _nextSplinter = (_nextSplinter + 1) % SplinterPoolSize;
                ref SplinterSlot s = ref _splinters[idx];

                float speed = Mathf.Lerp(heavy ? 3.2f : 2.1f, heavy ? 6.5f : 4.4f, NextFloat());
                Vector3 dir = (normal * 0.78f + t1 * (NextFloat() * 2f - 1f) + t2 * (NextFloat() * 2f - 1f)).normalized;
                float size = Mathf.Lerp(0.05f, heavy ? 0.13f : 0.09f, NextFloat());

                s.active = true;
                s.age = 0f;
                s.lifetime = Mathf.Lerp(0.32f, 0.62f, NextFloat());
                s.velocity = dir * speed + Vector3.up * Mathf.Lerp(0.9f, 2.6f, NextFloat());
                s.spin = new Vector3(
                    (NextFloat() - 0.5f) * 520f,
                    (NextFloat() - 0.5f) * 520f,
                    (NextFloat() - 0.5f) * 520f);
                s.baseScale = new Vector3(size * 1.9f, size * 0.35f, size * 0.65f);

                s.tr.position = point + normal * 0.08f;
                s.tr.rotation = RandomRotation();
                s.tr.localScale = s.baseScale;
                s.go.SetActive(true);
            }
        }

        void EnsureSceneRefs()
        {
            if (_lookedUpScene && _collidersRoot != null && _floorCollider != null) return;
            _lookedUpScene = true;

            GameObject arena = GameObject.Find("Arena_CircularCourtyard");
            if (arena == null) return;

            Transform floor = arena.transform.Find("CourtyardFloor");
            if (floor != null) _floorCollider = floor.GetComponent<Collider>();
            _collidersRoot = arena.transform.Find("Environment/Colliders");
        }

        void EnsureCameraDepthTexture()
        {
            Camera cam = Camera.main;
            if (cam == null || cam == _configuredCamera) return;
            _configuredCamera = cam;
            cam.depthTextureMode |= DepthTextureMode.Depth;
            var urpData = cam.GetUniversalAdditionalCameraData();
            if (urpData != null && urpData.requiresDepthOption != CameraOverrideOption.On)
            {
                urpData.requiresDepthOption = CameraOverrideOption.On;
            }
        }

        Quaternion RandomRotation()
        {
            return Quaternion.Euler(NextFloat() * 360f, NextFloat() * 360f, NextFloat() * 360f);
        }

        float NextFloat()
        {
            uint x = _rng;
            x ^= x << 13;
            x ^= x >> 17;
            x ^= x << 5;
            _rng = x;
            return (x & 0x00FFFFFFu) / 16777216f;
        }

        static Mesh BuildUnitCube()
        {
            var mesh = new Mesh { name = "SwordMarkDecalCube" };
            mesh.vertices = new[]
            {
                new Vector3(-0.5f, -0.5f, -0.5f), new Vector3( 0.5f, -0.5f, -0.5f),
                new Vector3( 0.5f,  0.5f, -0.5f), new Vector3(-0.5f,  0.5f, -0.5f),
                new Vector3(-0.5f, -0.5f,  0.5f), new Vector3( 0.5f, -0.5f,  0.5f),
                new Vector3( 0.5f,  0.5f,  0.5f), new Vector3(-0.5f,  0.5f,  0.5f)
            };
            mesh.triangles = new[]
            {
                0, 2, 1, 0, 3, 2,
                4, 5, 6, 4, 6, 7,
                0, 1, 5, 0, 5, 4,
                3, 7, 6, 3, 6, 2,
                0, 4, 7, 0, 7, 3,
                1, 2, 6, 1, 6, 5
            };
            mesh.RecalculateBounds();
            return mesh;
        }

        static Mesh BuildSplinterMesh()
        {
            var mesh = new Mesh { name = "SwordMarkSplinter" };
            mesh.vertices = new[]
            {
                new Vector3(-0.5f, -0.5f, -0.5f), new Vector3( 0.5f, -0.25f, -0.35f),
                new Vector3( 0.5f,  0.35f, -0.4f), new Vector3(-0.45f, 0.5f, -0.45f),
                new Vector3(-0.45f, -0.4f,  0.5f), new Vector3( 0.5f, -0.3f,  0.4f),
                new Vector3( 0.45f,  0.4f,  0.45f), new Vector3(-0.5f, 0.45f,  0.45f)
            };
            mesh.triangles = new[]
            {
                0, 2, 1, 0, 3, 2,
                4, 5, 6, 4, 6, 7,
                0, 1, 5, 0, 5, 4,
                3, 7, 6, 3, 6, 2,
                0, 4, 7, 0, 7, 3,
                1, 2, 6, 1, 6, 5
            };
            mesh.RecalculateNormals();
            mesh.RecalculateBounds();
            return mesh;
        }
    }
}
