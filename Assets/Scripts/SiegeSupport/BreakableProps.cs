using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace Emberstep
{
    /// <summary>
    /// Tracks loose street props under Arena_CircularCourtyard/Environment/Props that can be smashed by sword swings.
    /// Indexes props once into a spatial grid, matches their standalone box colliders safely without ever touching
    /// house walls, bridges or canal edges, bursts props into pooled procedural shards using their own materials,
    /// and restores them off-screen when nobody stands in their footprint.
    /// </summary>
    public class BreakableProps : MonoBehaviour
    {
        public static BreakableProps Instance { get; private set; }

        /// <summary>Raised when a prop breaks: world center and approximate size in metres.</summary>
        public event Action<Vector3, float> Broke;

        const float GridHalfExtent = 96f;
        const float CellSize = 6f;
        const int GridSize = 32; // 32 * 6 m = 192 m
        const int CellCount = GridSize * GridSize;
        const int ShardPoolSize = 160;
        const float RespawnSeconds = 40f;

        static readonly string[] AllowedPrefixes =
        {
            "Goods_", "Clutter_", "Potted_Plants", "Fire_Buckets", "Street_Clutter_Pack",
            "Rice_Bales", "Broken_Cart", "Handcart", "Rest_Bench", "Cafe_Table",
            "Bamboo_Fence", "Laundry_Frame", "Nobori_Banner", "Market_Stall", "Tea_Stall",
            "Weapon_Rack", "Training_Props", "Signpost", "Washing_Spot",
            "Stone_Planter_Cluster", "Notice_Board"
        };

        enum ShardKind { Wood, Pottery, Cloth, Mixed }

        struct PropEntry
        {
            public GameObject go;
            public Vector3 basePos;
            public Vector3 center;
            public float radius;
            public float size;
            public ShardKind kind;
            public BoxCollider linkedCollider;
            public Material mat0;
            public Material mat1;
            public Material mat2;
            public int matCount;
            public bool broken;
            public float brokenTime;
        }

        struct ShardSlot
        {
            public GameObject go;
            public Transform tr;
            public MeshFilter mf;
            public MeshRenderer mr;
            public bool active;
            public float age;
            public float holdTime;
            public float sinkTime;
            public Vector3 velocity;
            public Vector3 spin;
            public Vector3 baseScale;
            public bool landed;
        }

        static readonly RaycastHit[] RayHits = new RaycastHit[16];
        static readonly Collider[] OverlapHits = new Collider[12];

        PropEntry[] _props = Array.Empty<PropEntry>();
        int[] _cellHead;
        int[] _nextProp = Array.Empty<int>();
        int[] _brokenIndices = Array.Empty<int>();
        int _brokenCount;

        ShardSlot[] _shards;
        int _nextShard;
        Mesh _plankMesh;
        Mesh _splinterMesh;
        Mesh _potMesh;
        Mesh _clothMesh;
        Material _fallbackMaterial;
        Transform _collidersRoot;
        Collider _floorCollider;
        uint _rng = 0x517CC1B7u;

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

            _cellHead = new int[CellCount];
            for (int i = 0; i < CellCount; i++) _cellHead[i] = -1;

            _plankMesh = BuildBoxMesh("ShardPlank", new Vector3(0.52f, 0.06f, 0.14f));
            _splinterMesh = BuildSplinterMesh();
            _potMesh = BuildPotShardMesh();
            _clothMesh = BuildClothScrapMesh();

            Shader fallbackShader = Shader.Find("Universal Render Pipeline/Lit") ?? Shader.Find("Sprites/Default");
            if (fallbackShader != null)
            {
                _fallbackMaterial = new Material(fallbackShader) { name = "BreakableFallback_Runtime" };
            }

            _shards = new ShardSlot[ShardPoolSize];
            for (int i = 0; i < ShardPoolSize; i++)
            {
                var go = new GameObject("PropShard_" + i);
                go.transform.SetParent(transform, false);
                var mf = go.AddComponent<MeshFilter>();
                var mr = go.AddComponent<MeshRenderer>();
                mr.shadowCastingMode = ShadowCastingMode.On;
                mr.receiveShadows = true;
                go.SetActive(false);

                _shards[i] = new ShardSlot
                {
                    go = go,
                    tr = go.transform,
                    mf = mf,
                    mr = mr
                };
            }

            IndexSceneProps();
        }

        void OnDestroy()
        {
            if (Instance == this) Instance = null;
            if (_plankMesh != null) Destroy(_plankMesh);
            if (_splinterMesh != null) Destroy(_splinterMesh);
            if (_potMesh != null) Destroy(_potMesh);
            if (_clothMesh != null) Destroy(_clothMesh);
            if (_fallbackMaterial != null) Destroy(_fallbackMaterial);
        }

        void Update()
        {
            float dt = Time.deltaTime;
            if (dt <= 0f) return;

            UpdateShards(dt);
            if (_brokenCount > 0) UpdateRespawns();
        }

        /// <summary>Breaks any indexed prop caught in the swing arc and returns how many broke.</summary>
        public int Strike(Vector3 origin, Vector3 forward, float range, float arc, float force)
        {
            if (_props.Length == 0 || range <= 0f) return 0;

            Vector3 flatFwd = new Vector3(forward.x, 0f, forward.z);
            if (flatFwd.sqrMagnitude < 0.0001f) flatFwd = Vector3.forward;
            flatFwd.Normalize();

            float cosArc = Mathf.Cos(Mathf.Clamp(arc, 0f, 180f) * Mathf.Deg2Rad);
            float searchPad = range + 3.0f;
            int x0 = Mathf.Clamp(Mathf.FloorToInt((origin.x - searchPad + GridHalfExtent) / CellSize), 0, GridSize - 1);
            int x1 = Mathf.Clamp(Mathf.FloorToInt((origin.x + searchPad + GridHalfExtent) / CellSize), 0, GridSize - 1);
            int z0 = Mathf.Clamp(Mathf.FloorToInt((origin.z - searchPad + GridHalfExtent) / CellSize), 0, GridSize - 1);
            int z1 = Mathf.Clamp(Mathf.FloorToInt((origin.z + searchPad + GridHalfExtent) / CellSize), 0, GridSize - 1);

            int brokeNow = 0;
            float clampedForce = Mathf.Clamp(force, 0.4f, 3.0f);

            for (int gz = z0; gz <= z1; gz++)
            {
                int row = gz * GridSize;
                for (int gx = x0; gx <= x1; gx++)
                {
                    int idx = _cellHead[row + gx];
                    while (idx >= 0)
                    {
                        ref PropEntry p = ref _props[idx];
                        if (!p.broken && p.go != null)
                        {
                            float dx = p.center.x - origin.x;
                            float dz = p.center.z - origin.z;
                            float distSq = dx * dx + dz * dz;
                            float reach = range + p.radius;
                            if (distSq <= reach * reach)
                            {
                                float dist = Mathf.Sqrt(distSq);
                                bool inArc = dist < 0.65f + p.radius;
                                if (!inArc && dist > 0.001f)
                                {
                                    float dot = (dx * flatFwd.x + dz * flatFwd.z) / dist;
                                    // Slightly widen arc by the prop's angular radius.
                                    float sinPad = Mathf.Clamp01(p.radius / dist);
                                    float hitCos = Mathf.Cos(Mathf.Max(0f, Mathf.Acos(Mathf.Clamp(cosArc, -1f, 1f)) + Mathf.Asin(sinPad)));
                                    inArc = dot >= hitCos;
                                }

                                if (inArc)
                                {
                                    BreakProp(idx, origin, flatFwd, clampedForce);
                                    brokeNow++;
                                }
                            }
                        }
                        idx = _nextProp[idx];
                    }
                }
            }

            return brokeNow;
        }

        /// <summary>Immediately restores every broken prop and collider and hides active shards.</summary>
        public void RestoreAll()
        {
            for (int i = 0; i < _brokenCount; i++)
            {
                int idx = _brokenIndices[i];
                ref PropEntry p = ref _props[idx];
                p.broken = false;
                if (p.go != null) p.go.SetActive(true);
                if (p.linkedCollider != null) p.linkedCollider.enabled = true;
            }
            _brokenCount = 0;

            for (int i = 0; i < ShardPoolSize; i++)
            {
                _shards[i].active = false;
                if (_shards[i].go != null) _shards[i].go.SetActive(false);
            }
        }

        void BreakProp(int idx, Vector3 origin, Vector3 swingDir, float force)
        {
            ref PropEntry p = ref _props[idx];
            p.broken = true;
            p.brokenTime = Time.time;
            p.go.SetActive(false);
            if (p.linkedCollider != null) p.linkedCollider.enabled = false;
            _brokenIndices[_brokenCount++] = idx;

            Vector3 away = p.center - origin;
            away.y = 0f;
            if (away.sqrMagnitude < 0.01f) away = swingDir;
            else away.Normalize();

            SpawnShards(ref p, (away * 0.7f + swingDir * 0.3f).normalized, force);
            MobVoices.Instance?.Play(p.kind == ShardKind.Pottery ? TownSound.PotBreak : p.kind == ShardKind.Cloth ? TownSound.ClothTear : TownSound.WoodBreak, p.center, p.size * 0.5f + 0.5f);
            Broke?.Invoke(p.center, p.size);
        }

        void SpawnShards(ref PropEntry p, Vector3 pushDir, float force)
        {
            int count = Mathf.Clamp(Mathf.RoundToInt(6f + p.size * 2.2f), 7, 12);
            for (int i = 0; i < count; i++)
            {
                int slotIdx = _nextShard;
                _nextShard = (_nextShard + 1) % ShardPoolSize;
                ref ShardSlot s = ref _shards[slotIdx];

                Mesh mesh = ChooseMesh(p.kind, i);
                Material mat = ChooseMaterial(ref p, i);
                s.mf.sharedMesh = mesh;
                s.mr.sharedMaterial = mat;

                Vector3 offset = new Vector3(
                    (NextFloat() - 0.5f) * Mathf.Max(0.4f, p.radius * 1.2f),
                    NextFloat() * Mathf.Clamp(p.size * 0.55f, 0.25f, 1.1f),
                    (NextFloat() - 0.5f) * Mathf.Max(0.4f, p.radius * 1.2f));
                s.tr.position = p.basePos + offset + Vector3.up * 0.15f;
                s.tr.rotation = Quaternion.Euler(NextFloat() * 360f, NextFloat() * 360f, NextFloat() * 360f);

                float scale = Mathf.Lerp(0.65f, 1.35f, NextFloat()) * Mathf.Clamp(p.size * 0.42f, 0.55f, 1.35f);
                s.baseScale = Vector3.one * scale;
                s.tr.localScale = s.baseScale;

                Vector3 spread = new Vector3(NextFloat() * 2f - 1f, 0f, NextFloat() * 2f - 1f);
                Vector3 horiz = (pushDir * 0.72f + spread * 0.55f).normalized;
                float speed = Mathf.Lerp(1.8f, 4.6f, NextFloat()) * force;
                s.velocity = horiz * speed + Vector3.up * Mathf.Lerp(2.1f, 4.8f, NextFloat()) * Mathf.Clamp(force, 0.7f, 1.6f);
                s.spin = new Vector3(
                    (NextFloat() - 0.5f) * 440f,
                    (NextFloat() - 0.5f) * 440f,
                    (NextFloat() - 0.5f) * 440f);
                s.age = 0f;
                s.holdTime = Mathf.Lerp(2.8f, 4.2f, NextFloat());
                s.sinkTime = 0.85f;
                s.landed = false;
                s.active = true;
                s.go.SetActive(true);
            }
        }

        void UpdateShards(float dt)
        {
            for (int i = 0; i < ShardPoolSize; i++)
            {
                if (!_shards[i].active) continue;
                ref ShardSlot s = ref _shards[i];
                s.age += dt;

                if (s.age >= s.holdTime + s.sinkTime)
                {
                    s.active = false;
                    s.go.SetActive(false);
                    continue;
                }

                if (s.age >= s.holdTime)
                {
                    float t = (s.age - s.holdTime) / s.sinkTime;
                    Vector3 pos = s.tr.position;
                    pos.y -= 0.45f * dt;
                    s.tr.position = pos;
                    s.tr.localScale = s.baseScale * (1f - t * 0.5f);
                    continue;
                }

                if (!s.landed)
                {
                    Vector3 vel = s.velocity;
                    vel.y -= 12.5f * dt;
                    vel.x *= Mathf.Max(0f, 1f - 0.65f * dt);
                    vel.z *= Mathf.Max(0f, 1f - 0.65f * dt);

                    Vector3 pos = s.tr.position + vel * dt;
                    if (pos.y <= 0.04f && vel.y < 0f)
                    {
                        pos.y = 0.04f;
                        if (Mathf.Abs(vel.y) < 1.1f)
                        {
                            vel = Vector3.zero;
                            s.spin = Vector3.zero;
                            s.landed = true;
                        }
                        else
                        {
                            vel.y = -vel.y * 0.28f;
                            vel.x *= 0.52f;
                            vel.z *= 0.52f;
                            s.spin *= 0.55f;
                        }
                    }

                    s.velocity = vel;
                    s.tr.position = pos;
                    s.tr.Rotate(s.spin * dt, Space.Self);
                }
            }
        }

        void UpdateRespawns()
        {
            float now = Time.time;
            Camera cam = Camera.main;

            for (int i = _brokenCount - 1; i >= 0; i--)
            {
                int idx = _brokenIndices[i];
                ref PropEntry p = ref _props[idx];
                if (now - p.brokenTime < RespawnSeconds) continue;
                if (IsVisibleToCamera(p.center, cam)) continue;
                if (IsOccupied(ref p)) continue;

                p.broken = false;
                if (p.go != null) p.go.SetActive(true);
                if (p.linkedCollider != null) p.linkedCollider.enabled = true;
                _brokenIndices[i] = _brokenIndices[--_brokenCount];
            }
        }

        bool IsVisibleToCamera(Vector3 worldPos, Camera cam)
        {
            if (cam == null) return false;
            Vector3 vp = cam.WorldToViewportPoint(worldPos);
            if (vp.z <= 0.1f || vp.x < -0.05f || vp.x > 1.05f || vp.y < -0.05f || vp.y > 1.05f) return false;

            if (_collidersRoot == null) return true;
            Vector3 origin = cam.transform.position;
            Vector3 delta = worldPos - origin;
            float dist = delta.magnitude;
            if (dist <= 0.5f) return true;

            int count = Physics.RaycastNonAlloc(origin, delta / dist, RayHits, dist - 0.5f, ~0, QueryTriggerInteraction.Ignore);
            for (int i = 0; i < count; i++)
            {
                Collider col = RayHits[i].collider;
                if (col == null) continue;
                Transform t = col.transform;
                if (t.parent == _collidersRoot || t.IsChildOf(_collidersRoot)) return false;
            }
            return true;
        }

        bool IsOccupied(ref PropEntry p)
        {
            float checkRadius = Mathf.Max(0.6f, p.radius + 0.35f);
            int count = Physics.OverlapSphereNonAlloc(p.center, checkRadius, OverlapHits, ~0, QueryTriggerInteraction.Ignore);
            for (int i = 0; i < count; i++)
            {
                Collider col = OverlapHits[i];
                if (col == null || col == _floorCollider || col == p.linkedCollider) continue;
                if (_collidersRoot != null && (col.transform.parent == _collidersRoot || col.transform.IsChildOf(_collidersRoot)))
                {
                    continue;
                }
                return true;
            }
            return false;
        }

        void IndexSceneProps()
        {
            GameObject arena = GameObject.Find("Arena_CircularCourtyard");
            if (arena == null) return;

            Transform floor = arena.transform.Find("CourtyardFloor");
            if (floor != null) _floorCollider = floor.GetComponent<Collider>();

            Transform propsRoot = arena.transform.Find("Environment/Props");
            Transform buildingsRoot = arena.transform.Find("Environment/Buildings");
            _collidersRoot = arena.transform.Find("Environment/Colliders");
            if (propsRoot == null) return;

            var list = new List<PropEntry>(512);
            var nonBreakablePositions = new List<Vector3>(800);

            for (int i = 0; i < propsRoot.childCount; i++)
            {
                Transform child = propsRoot.GetChild(i);
                if (child == null) continue;
                string name = child.name;

                if (!IsBreakableName(name))
                {
                    nonBreakablePositions.Add(child.position);
                    continue;
                }

                var renderers = child.GetComponentsInChildren<MeshRenderer>(true);
                if (renderers == null || renderers.Length == 0) continue;

                Bounds bounds = renderers[0].bounds;
                Material m0 = null, m1 = null, m2 = null;
                int mc = 0;

                for (int r = 0; r < renderers.Length; r++)
                {
                    if (r > 0) bounds.Encapsulate(renderers[r].bounds);
                    var mats = renderers[r].sharedMaterials;
                    if (mats == null) continue;
                    for (int m = 0; m < mats.Length && mc < 3; m++)
                    {
                        Material mat = mats[m];
                        if (mat == null) continue;
                        if (mat == m0 || mat == m1 || mat == m2) continue;
                        if (mc == 0) m0 = mat;
                        else if (mc == 1) m1 = mat;
                        else m2 = mat;
                        mc++;
                    }
                }

                float radius = Mathf.Max(bounds.extents.x, bounds.extents.z);
                float size = Mathf.Max(bounds.size.x, Mathf.Max(bounds.size.y, bounds.size.z));

                list.Add(new PropEntry
                {
                    go = child.gameObject,
                    basePos = child.position,
                    center = bounds.center,
                    radius = Mathf.Clamp(radius, 0.25f, 3.0f),
                    size = Mathf.Max(0.4f, size),
                    kind = ClassifyProp(name),
                    mat0 = m0 != null ? m0 : _fallbackMaterial,
                    mat1 = m1,
                    mat2 = m2,
                    matCount = Mathf.Max(1, mc)
                });
            }

            _props = list.ToArray();
            _nextProp = new int[_props.Length];
            _brokenIndices = new int[_props.Length];

            for (int i = 0; i < _props.Length; i++)
            {
                Vector3 pos = _props[i].basePos;
                int gx = Mathf.Clamp(Mathf.FloorToInt((pos.x + GridHalfExtent) / CellSize), 0, GridSize - 1);
                int gz = Mathf.Clamp(Mathf.FloorToInt((pos.z + GridHalfExtent) / CellSize), 0, GridSize - 1);
                int cell = gz * GridSize + gx;
                _nextProp[i] = _cellHead[cell];
                _cellHead[cell] = i;
            }

            MatchPropColliders(buildingsRoot, nonBreakablePositions);
        }

        void MatchPropColliders(Transform buildingsRoot, List<Vector3> nonBreakablePositions)
        {
            if (_collidersRoot == null || _props.Length == 0) return;

            var buildingPositions = new List<Vector3>(200);
            if (buildingsRoot != null)
            {
                for (int i = 0; i < buildingsRoot.childCount; i++)
                {
                    buildingPositions.Add(buildingsRoot.GetChild(i).position);
                }
            }

            var claimed = new HashSet<BoxCollider>();
            BoxCollider[] boxes = _collidersRoot.GetComponentsInChildren<BoxCollider>(true);

            for (int b = 0; b < boxes.Length; b++)
            {
                BoxCollider box = boxes[b];
                if (box == null || claimed.Contains(box)) continue;

                Vector3 c = box.transform.TransformPoint(box.center);
                Vector3 s = box.size;
                Vector3 scale = box.transform.lossyScale;
                float wx = Mathf.Abs(s.x * scale.x);
                float wy = Mathf.Abs(s.y * scale.y);
                float wz = Mathf.Abs(s.z * scale.z);

                // Never match tall walls, large houses, outer wall rings, bridges, or canal water/edges.
                if (wy > 3.5f || wx > 5.0f || wz > 5.0f) continue;
                if (Mathf.Abs(c.z + 43.5f) < 4.5f && wz > 4.0f) continue;
                float rFromOrigin = Mathf.Sqrt(c.x * c.x + c.z * c.z);
                if (rFromOrigin > 90.5f) continue;

                // Reject if near any building origin.
                bool nearBuilding = false;
                for (int k = 0; k < buildingPositions.Count; k++)
                {
                    Vector3 bp = buildingPositions[k];
                    float dx = bp.x - c.x, dz = bp.z - c.z;
                    if (dx * dx + dz * dz < 0.25f) { nearBuilding = true; break; }
                }
                if (nearBuilding) continue;

                // Find exact matching breakable prop via spatial grid.
                int gx = Mathf.Clamp(Mathf.FloorToInt((c.x + GridHalfExtent) / CellSize), 0, GridSize - 1);
                int gz = Mathf.Clamp(Mathf.FloorToInt((c.z + GridHalfExtent) / CellSize), 0, GridSize - 1);
                int bestProp = -1;
                float bestDistSq = 0.15f * 0.15f;

                for (int nz = Mathf.Max(0, gz - 1); nz <= Mathf.Min(GridSize - 1, gz + 1); nz++)
                {
                    int row = nz * GridSize;
                    for (int nx = Mathf.Max(0, gx - 1); nx <= Mathf.Min(GridSize - 1, gx + 1); nx++)
                    {
                        int pIdx = _cellHead[row + nx];
                        while (pIdx >= 0)
                        {
                            if (_props[pIdx].linkedCollider == null)
                            {
                                Vector3 pp = _props[pIdx].basePos;
                                float dx = pp.x - c.x, dz = pp.z - c.z;
                                float dSq = dx * dx + dz * dz;
                                if (dSq < bestDistSq)
                                {
                                    bestDistSq = dSq;
                                    bestProp = pIdx;
                                }
                            }
                            pIdx = _nextProp[pIdx];
                        }
                    }
                }

                if (bestProp < 0) continue;

                // Reject if any non-breakable prop is closer (or nearly as close) to this collider.
                bool closerNonBreakable = false;
                for (int n = 0; n < nonBreakablePositions.Count; n++)
                {
                    Vector3 np = nonBreakablePositions[n];
                    float dx = np.x - c.x, dz = np.z - c.z;
                    if (dx * dx + dz * dz <= bestDistSq + 0.002f) { closerNonBreakable = true; break; }
                }
                if (closerNonBreakable) continue;

                _props[bestProp].linkedCollider = box;
                claimed.Add(box);
            }
        }

        static bool IsBreakableName(string name)
        {
            for (int i = 0; i < AllowedPrefixes.Length; i++)
            {
                if (name.StartsWith(AllowedPrefixes[i], StringComparison.Ordinal)) return true;
            }
            return false;
        }

        static ShardKind ClassifyProp(string name)
        {
            if (name.StartsWith("Potted_Plants", StringComparison.Ordinal) ||
                name.StartsWith("Goods_Pottery", StringComparison.Ordinal) ||
                name.StartsWith("Stone_Planter_Cluster", StringComparison.Ordinal) ||
                name.StartsWith("Goods_Sake", StringComparison.Ordinal) ||
                name.StartsWith("Washing_Spot", StringComparison.Ordinal))
            {
                return ShardKind.Pottery;
            }

            if (name.StartsWith("Nobori_Banner", StringComparison.Ordinal) ||
                name.StartsWith("Laundry_Frame", StringComparison.Ordinal) ||
                name.StartsWith("Goods_Cloth", StringComparison.Ordinal) ||
                name.StartsWith("Goods_Umbrellas", StringComparison.Ordinal) ||
                name.StartsWith("Rice_Bales", StringComparison.Ordinal) ||
                name.StartsWith("Clutter_Sacks", StringComparison.Ordinal))
            {
                return ShardKind.Cloth;
            }

            if (name.StartsWith("Market_Stall", StringComparison.Ordinal) ||
                name.StartsWith("Tea_Stall", StringComparison.Ordinal) ||
                name.StartsWith("Street_Clutter_Pack", StringComparison.Ordinal) ||
                name.StartsWith("Goods_Dango", StringComparison.Ordinal) ||
                name.StartsWith("Goods_Masks", StringComparison.Ordinal) ||
                name.StartsWith("Goods_Fish", StringComparison.Ordinal) ||
                name.StartsWith("Goods_Vegetables", StringComparison.Ordinal) ||
                name.StartsWith("Goods_Baskets", StringComparison.Ordinal))
            {
                return ShardKind.Mixed;
            }

            return ShardKind.Wood;
        }

        Mesh ChooseMesh(ShardKind kind, int i)
        {
            switch (kind)
            {
                case ShardKind.Pottery: return (i % 3 == 0) ? _splinterMesh : _potMesh;
                case ShardKind.Cloth: return (i % 3 == 0) ? _splinterMesh : _clothMesh;
                case ShardKind.Mixed:
                    int m = i % 4;
                    return m == 0 ? _plankMesh : m == 1 ? _splinterMesh : m == 2 ? _potMesh : _clothMesh;
                default: return (i % 2 == 0) ? _plankMesh : _splinterMesh;
            }
        }

        Material ChooseMaterial(ref PropEntry p, int i)
        {
            if (p.matCount <= 1) return p.mat0 != null ? p.mat0 : _fallbackMaterial;
            int pick = i % p.matCount;
            if (pick == 1 && p.mat1 != null) return p.mat1;
            if (pick == 2 && p.mat2 != null) return p.mat2;
            return p.mat0 != null ? p.mat0 : _fallbackMaterial;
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

        static Mesh BuildBoxMesh(string name, Vector3 size)
        {
            Vector3 h = size * 0.5f;
            var mesh = new Mesh { name = name };
            mesh.vertices = new[]
            {
                new Vector3(-h.x, -h.y, -h.z), new Vector3( h.x, -h.y, -h.z),
                new Vector3( h.x,  h.y, -h.z), new Vector3(-h.x,  h.y, -h.z),
                new Vector3(-h.x, -h.y,  h.z), new Vector3( h.x, -h.y,  h.z),
                new Vector3( h.x,  h.y,  h.z), new Vector3(-h.x,  h.y,  h.z)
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

        static Mesh BuildSplinterMesh()
        {
            var mesh = new Mesh { name = "ShardSplinter" };
            mesh.vertices = new[]
            {
                new Vector3(-0.24f, -0.02f, -0.03f), new Vector3(0.24f, 0.0f, 0.0f),
                new Vector3(-0.20f,  0.03f,  0.04f), new Vector3(-0.18f, -0.02f, 0.05f),
                new Vector3( 0.04f,  0.04f, -0.04f)
            };
            mesh.triangles = new[]
            {
                0, 1, 2, 0, 3, 1, 1, 3, 2, 0, 2, 4, 0, 4, 1, 1, 4, 2
            };
            mesh.RecalculateNormals();
            mesh.RecalculateBounds();
            return mesh;
        }

        static Mesh BuildPotShardMesh()
        {
            var mesh = new Mesh { name = "ShardPotPiece" };
            mesh.vertices = new[]
            {
                new Vector3(-0.16f, -0.02f, -0.11f), new Vector3(0.15f, 0.01f, -0.08f),
                new Vector3( 0.12f,  0.05f,  0.14f), new Vector3(-0.14f, 0.03f, 0.11f),
                new Vector3(-0.16f,  0.04f, -0.11f), new Vector3(0.15f, 0.07f, -0.08f),
                new Vector3( 0.12f,  0.10f,  0.14f), new Vector3(-0.14f, 0.08f, 0.11f)
            };
            mesh.triangles = new[]
            {
                0, 2, 1, 0, 3, 2,
                4, 5, 6, 4, 6, 7,
                0, 1, 5, 0, 5, 4,
                1, 2, 6, 1, 6, 5,
                2, 3, 7, 2, 7, 6,
                3, 0, 4, 3, 4, 7
            };
            mesh.RecalculateNormals();
            mesh.RecalculateBounds();
            return mesh;
        }

        static Mesh BuildClothScrapMesh()
        {
            var mesh = new Mesh { name = "ShardClothScrap" };
            mesh.vertices = new[]
            {
                new Vector3(-0.22f,  0.00f, -0.16f), new Vector3( 0.20f, 0.03f, -0.12f),
                new Vector3( 0.24f, -0.02f,  0.18f), new Vector3(-0.18f, 0.04f,  0.15f),
                new Vector3( 0.00f,  0.05f,  0.00f)
            };
            mesh.triangles = new[]
            {
                0, 4, 1, 1, 4, 2, 2, 4, 3, 3, 4, 0,
                1, 4, 0, 2, 4, 1, 3, 4, 2, 0, 4, 3
            };
            mesh.RecalculateNormals();
            mesh.RecalculateBounds();
            return mesh;
        }
    }
}
