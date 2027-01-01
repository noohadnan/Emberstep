using System.Collections.Generic;
using UnityEngine;

namespace Emberstep
{
    /// <summary>
    /// The city falls a little further every night. Which houses go, and in what order, depends only on where they stand, so a run
    /// that is continued shows the same ruins without saving anything more than the day. The damage itself is drawn by CourtyardToon
    /// from a map this class paints; walls keep their colliders, so the streets stay the same to walk.
    /// </summary>
    public class TownRuin : MonoBehaviour
    {
        const int Size = 400;
        const float Span = 200f, Cell = Span / Size;      // CourtyardToon's RuinAt uses the same span
        const float BurnSeconds = 16f, FlamesWithin = 85f;
        static readonly int Map = Shader.PropertyToID("_TownRuin"), On = Shader.PropertyToID("_RuinOn");

        /// <summary>Share of the city lost by the end of each night.</summary>
        static readonly float[] Lost = { 0.09f, 0.20f, 0.33f, 0.48f, 0.63f, 0.78f, 0.90f };
        /// <summary>How ruined a house is after its first night of fire, its second, and from then on.</summary>
        static readonly float[] Wear = { 0.62f, 0.82f, 1f };
        /// <summary>Where the fires start, and on which night. The first is in sight of the plaza.</summary>
        static readonly Vector3[] Sparks = { new Vector3(-20f, 0f, 14f), new Vector3(34f, 0f, -26f), new Vector3(16f, 0f, 44f), new Vector3(-48f, 0f, -34f), new Vector3(60f, 0f, 30f) };

        sealed class House
        {
            public Vector3 At, Middle, Half;              // pivot; middle and half size of the walls, turned with the house
            public Quaternion Turn;
            public float Height, Order;
            public bool Small;                            // a stall, banner or tree
            public int Night;                             // the night it catches fire; 0 = never
            public float Turnabout;                       // when during that night, 0 to 1
            public float Ruin, Heat, Goal, Before;
            public GameObject Heap;
            public int[] Cells;                           // squares of the map near its walls
            public byte[] Soot, Glow;                     // how strongly it marks and lights each of them
            public Vector3[] Flames;                      // places on the roof and walls, in the space of the house
        }

        readonly List<House> _houses = new List<House>();
        readonly Color32[] _pixels = new Color32[Size * Size];
        readonly Matrix4x4[] _fire = new Matrix4x4[256], _smoke = new Matrix4x4[64];
        Texture2D _map;
        Mesh _card;
        Mesh[] _heaps;
        Material _flameLook, _smokeLook, _charcoal;
        int _night;
        float _repaintIn;
        bool _changed;
        readonly List<Vector3> _hearths = new List<Vector3>();
        float _listenIn;
        int _next = -1;                                   // the house a repaint has got to; -1 when there is none

        /// <summary>Houses on fire right now.</summary>
        public int Burning { get; private set; }

        void Awake()
        {
            _map = new Texture2D(Size, Size, TextureFormat.RGBA32, false, true) { name = "TownRuin", wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Bilinear };
            var shader = Resources.Load<Shader>("Siege/SiegeFire");
            _flameLook = new Material(shader) { enableInstancing = true, renderQueue = 3010 };
            _smokeLook = new Material(shader) { enableInstancing = true, renderQueue = 3000 };
            _smokeLook.SetFloat("_Smoke", 1f);
            _card = new Mesh { name = "Card", vertices = new[] { new Vector3(-0.5f, 0f), new Vector3(0.5f, 0f), new Vector3(0.5f, 1f), new Vector3(-0.5f, 1f) }, uv = new[] { Vector2.zero, Vector2.right, Vector2.one, Vector2.up }, triangles = new[] { 0, 2, 1, 0, 3, 2 } };
            Survey();
            foreach (var house in _houses) if (house.Night > 0) Measure(house); // while the title is up, not in a fight
            Paint();
            Shader.SetGlobalTexture(Map, _map);
        }

        void OnDestroy()
        {
            Shader.SetGlobalFloat(On, 0f);
            Shader.SetGlobalTexture(Map, Texture2D.blackTexture);
            Destroy(_map); Destroy(_card); Destroy(_flameLook); Destroy(_smokeLook); Destroy(_charcoal);
            if (_heaps != null) foreach (var heap in _heaps) Destroy(heap);
        }

        // ---- What burns, and when ------------------------------------------------------------------------------

        void Survey()
        {
            var town = FindAnyObjectByType<TownLife>();
            var buildings = town != null ? town.transform.Find("Buildings") : null;
            if (buildings == null) return;
            var standing = new List<Transform>();
            foreach (Transform t in buildings) standing.Add(t);
            var props = town.transform.Find("Props");
            if (props != null) foreach (Transform t in props) if (t.name.StartsWith("Market_Stall") || t.name.StartsWith("Tea_Stall") || t.name.StartsWith("Nobori")) standing.Add(t);
            var trees = town.transform.Find("Trees");
            if (trees != null) foreach (Transform t in trees) if (t.position.sqrMagnitude < 75f * 75f) standing.Add(t); // the woods outside the walls stay green
            foreach (Transform t in standing)
            {
                bool small = t.parent != buildings;
                if (t.name.StartsWith("Torii") || t.name.StartsWith("District_Arch")) continue; // the sacred gates stand to the end
                var mesh = t.GetComponentInChildren<MeshFilter>();
                if (mesh == null || mesh.sharedMesh == null) continue;
                Bounds b = mesh.sharedMesh.bounds;
                Matrix4x4 m = Matrix4x4.TRS(t.position, t.rotation, Vector3.one).inverse * mesh.transform.localToWorldMatrix;
                Vector3 middle = m.MultiplyPoint3x4(b.center), half = m.MultiplyVector(b.extents);
                var house = new House { At = t.position, Turn = t.rotation, Middle = middle, Small = small, Half = new Vector3(Mathf.Abs(half.x), Mathf.Abs(half.y), Mathf.Abs(half.z)) };
                house.Height = middle.y + house.Half.y;
                if (_charcoal == null)
                    foreach (var look in mesh.GetComponent<Renderer>().sharedMaterials)
                        if (look != null && look.name == "Env_WoodDark") { _charcoal = new Material(look) { name = "Charcoal", color = new Color(0.16f, 0.14f, 0.15f) }; _charcoal.SetColor("_BaseColor", _charcoal.color); _charcoal.SetFloat("_BurnAway", 0.01f); }
                // Fire spreads outwards from where it began; a little chance keeps the edge ragged
                float chance = Mathf.Repeat(Mathf.Sin(house.At.x * 91.7f + house.At.z * 37.3f) * 4375.5f, 1f), order = float.MaxValue;
                for (int i = 0; i < Sparks.Length; i++) order = Mathf.Min(order, Vector3.Distance(house.At, Sparks[i]) + i * 13f);
                bool stone = t.name.StartsWith("Town_");
                house.Order = order + chance * 16f + (stone ? 26f : 0f) + (small ? 12f : 0f) - (t.name.StartsWith("Pagoda") ? 14f : 0f);
                house.Turnabout = chance;
                var dice = new System.Random((int)(house.At.x * 131f + house.At.z * 977f));
                house.Flames = new Vector3[stone || small ? 2 : 6];
                for (int i = 0; i < house.Flames.Length; i++)
                    house.Flames[i] = middle + new Vector3((float)(dice.NextDouble() * 1.5 - 0.75) * house.Half.x, (i % 3 == 0 ? -0.55f : (float)dice.NextDouble() * 0.6f - 0.05f) * house.Half.y, (i % 3 == 0 ? -0.78f : (float)(dice.NextDouble() * 1.2 - 0.6)) * house.Half.z);
                _houses.Add(house);
            }
            _houses.Sort((a, b) => a.Order.CompareTo(b.Order));
            for (int i = 0; i < _houses.Count; i++) // small things and houses share one order, so a street goes together
                for (int n = Lost.Length; n > 0; n--)
                    if (i < Lost[n - 1] * _houses.Count) _houses[i].Night = n;
        }

        static float WearAfter(House house, int night) => house.Night == 0 || night < house.Night ? 0f : Wear[Mathf.Min(night - house.Night, Wear.Length - 1)];

        /// <summary>The city as it stands on the morning of a day, with last night's houses still smoking.</summary>
        public void ShowMorning(int day)
        {
            _night = 0;
            foreach (var house in _houses)
            {
                house.Ruin = house.Goal = house.Before = WearAfter(house, day - 1);
                house.Heat = house.Night > 0 && house.Night == day - 1 ? 0.35f : 0f;
            }
            Shader.SetGlobalFloat(On, 1f);
            Paint();
        }

        /// <summary>Tonight's houses begin to catch.</summary>
        public void BeginNight(int night)
        {
            _night = night;
            foreach (var house in _houses) house.Before = house.Ruin;
        }

        /// <summary>How far the night has gone, 0 to 1. Call it as the fight goes on.</summary>
        public void Advance(float passed)
        {
            if (_night == 0) return;
            foreach (var house in _houses)
                if (house.Goal < 1f && passed >= house.Turnabout * 0.85f) house.Goal = Mathf.Max(house.Goal, WearAfter(house, _night));
        }

        /// <summary>The fight is over: what was going to burn has burned, and the flames die down.</summary>
        public void EndNight()
        {
            Advance(1f);
            _night = 0;
        }

        void Update()
        {
            float dt = Time.deltaTime;
            Burning = 0;
            foreach (var house in _houses)
            {
                bool alight = house.Ruin < house.Goal;
                float was = house.Ruin;
                if (alight)
                {
                    house.Ruin = Mathf.Min(house.Goal, house.Ruin + dt * Mathf.Max(0.1f, house.Goal - house.Before) / BurnSeconds);
                    _changed = true;
                    if (!house.Small && was < 0.56f && house.Ruin >= 0.56f) MobVoices.Instance?.Play(TownSound.HouseCollapse, house.At + Vector3.up * 2f, 1f + house.Height * 0.03f); // the roof comes in
                }
                // A house goes on burning for the rest of its night
                float heat = house.Goal > house.Before && (alight || _night > 0) ? (house.Night == _night || alight && house.Before == 0f ? 1f : 0.45f) : house.Heat > 0.35f ? 0.35f : house.Heat;
                if (!Mathf.Approximately(heat, house.Heat)) { house.Heat = Mathf.MoveTowards(house.Heat, heat, dt * (heat > house.Heat ? 0.25f : 0.10f)); _changed = true; }
                if (house.Heat > 0.4f) Burning++;
            }
            _repaintIn -= dt;
            if (_changed && _next < 0 && _repaintIn <= 0f) { _changed = false; _repaintIn = 0.25f; StartPaint(); }
            if (_next >= 0) PaintSome(12);
            Burn();
            Crackle(dt);
        }

        /// <summary>Tells the sound engine where the fires are. It plays the nearest few.</summary>
        void Crackle(float dt)
        {
            _listenIn -= dt;
            if (_listenIn > 0f || MobVoices.Instance == null) return;
            _listenIn = 0.5f;
            _hearths.Clear();
            foreach (var house in _houses) if (!house.Small && house.Heat > 0.4f) _hearths.Add(house.At + Vector3.up * 2f);
            MobVoices.Instance.SetFires(_hearths);
        }

        // ---- The map -------------------------------------------------------------------------------------------

        /// <summary>The whole map at once. Too slow for the middle of a fight, where StartPaint and PaintSome share it out over frames.</summary>
        void Paint()
        {
            _changed = false;
            StartPaint();
            PaintSome(int.MaxValue);
        }

        void StartPaint()
        {
            System.Array.Clear(_pixels, 0, _pixels.Length);
            _next = 0;
        }

        void PaintSome(int count)
        {
            for (; count > 0 && _next < _houses.Count; _next++)
            {
                var house = _houses[_next];
                if (house.Ruin <= 0f && house.Heat <= 0f) continue;
                Around(house);
                Heap(house);
                count--;
            }
            if (_next < _houses.Count) return;
            _next = -1;
            foreach (var house in _houses) // last, so that no neighbour's soot covers them
            {
                int cx = Index(house.At.x), cy = Index(house.At.z);
                for (int y = cy - 1; y <= cy + 1; y++)
                    for (int x = cx - 1; x <= cx + 1; x++)
                    {
                        if (x < 0 || y < 0 || x >= Size || y >= Size) continue;
                        ref Color32 p = ref _pixels[y * Size + x];
                        p.r = (byte)(house.Ruin * 255f); p.b = (byte)(house.Heat * 255f);
                        if (house.Ruin <= 0f) p.g = 0; // a house that still stands isn't scorched all over by the one beside it
                    }
            }
            _map.SetPixelData(_pixels, 0);
            _map.Apply(false);
            foreach (var house in _houses) if (house.Heap != null) house.Heap.SetActive(house.Ruin > 0.5f);
        }

        static int Index(float metres) => Mathf.FloorToInt((metres + Span / 2f) / Cell);

        /// <summary>Soot and firelight on the ground around a house.</summary>
        void Around(House house)
        {
            if (house.Cells == null) Measure(house);
            int soot = (int)(235f * house.Ruin), glow = (int)(215f * house.Heat * house.Heat);
            for (int i = 0; i < house.Cells.Length; i++)
            {
                ref Color32 p = ref _pixels[house.Cells[i]];
                int g = house.Soot[i] * soot >> 8, a = p.a + (house.Glow[i] * glow >> 8);
                if (g > p.g) p.g = (byte)g;
                p.a = (byte)(a > 255 ? 255 : a);
            }
        }

        /// <summary>Works out, once, which squares lie near a house and how near.</summary>
        static void Measure(House house)
        {
            const float Soot = 3.2f, Light = 11f;
            float size = Mathf.Max(house.Half.x, house.Half.z) * 1.42f + Light;
            Vector3 middle = house.At + house.Turn * new Vector3(house.Middle.x, 0f, house.Middle.z), right = house.Turn * Vector3.right, ahead = house.Turn * Vector3.forward;
            float wide = Mathf.Max(0.5f, house.Half.x - 1.2f), deep = Mathf.Max(0.5f, house.Half.z - 1.0f);
            int x0 = Mathf.Max(0, Index(middle.x - size)), x1 = Mathf.Min(Size - 1, Index(middle.x + size)), y0 = Mathf.Max(0, Index(middle.z - size)), y1 = Mathf.Min(Size - 1, Index(middle.z + size));
            var cells = new List<int>(); var soot = new List<byte>(); var light = new List<byte>();
            for (int y = y0; y <= y1; y++)
                for (int x = x0; x <= x1; x++)
                {
                    float dx = (x + 0.5f) * Cell - Span / 2f - middle.x, dz = (y + 0.5f) * Cell - Span / 2f - middle.z;
                    float u = Mathf.Max(0f, Mathf.Abs(dx * right.x + dz * right.z) - wide), v = Mathf.Max(0f, Mathf.Abs(dx * ahead.x + dz * ahead.z) - deep), d = Mathf.Sqrt(u * u + v * v);
                    if (d >= Light) continue;
                    float glow = 1f - d / Light;
                    cells.Add(y * Size + x);
                    soot.Add((byte)(255f * Mathf.Max(0f, 1f - d / Soot)));
                    light.Add((byte)(255f * glow * glow));
                }
            house.Cells = cells.ToArray(); house.Soot = soot.ToArray(); house.Glow = light.ToArray();
        }

        // ---- Flames, smoke and what is left --------------------------------------------------------------------

        void Burn()
        {
            var camera = Camera.main;
            if (camera == null) return;
            Vector3 eye = camera.transform.position;
            int flames = 0, columns = 0;
            foreach (var house in _houses)
            {
                if (house.Heat < 0.05f || house.Small && house.Heat < 0.4f) continue;
                Vector3 middle = house.At + house.Turn * new Vector3(house.Middle.x, 0f, house.Middle.z);
                float low = 1f - 0.45f * Mathf.InverseLerp(0.55f, 1f, house.Ruin); // the roof comes down as it burns
                if (columns < _smoke.Length && !house.Small)
                    _smoke[columns++] = Card(new Vector3(middle.x, house.Height * 0.45f * low, middle.z), 9f + house.Half.x * 1.4f, 17f + 9f * house.Heat, Mathf.Clamp01(house.Heat * 1.3f));
                if (house.Heat < 0.4f || (middle - eye).sqrMagnitude > FlamesWithin * FlamesWithin) continue;
                float grown = Mathf.Clamp01((house.Heat - 0.3f) / 0.7f);
                for (int i = 0; i < house.Flames.Length && flames < _fire.Length; i++)
                {
                    Vector3 at = house.At + house.Turn * house.Flames[i];
                    at.y *= low;
                    float tall = (house.Small ? 1.7f : 2.4f) * (0.7f + 0.9f * Mathf.Repeat(at.x * 3.7f + at.z, 1f)) * (0.45f + 0.55f * grown);
                    _fire[flames++] = Card(at, tall * (1.1f + 0.7f * Mathf.Repeat(at.z * 5.3f, 1f)), tall, 1f);
                }
            }
            var everywhere = new Bounds(Vector3.zero, Vector3.one * 300f);
            if (columns > 0) Graphics.RenderMeshInstanced(new RenderParams(_smokeLook) { worldBounds = everywhere }, _card, 0, _smoke, columns);
            if (flames > 0) Graphics.RenderMeshInstanced(new RenderParams(_flameLook) { worldBounds = everywhere }, _card, 0, _fire, flames);
        }

        static Matrix4x4 Card(Vector3 foot, float width, float height, float strength) => Matrix4x4.TRS(foot, Quaternion.identity, new Vector3(width, height, strength));

        /// <summary>Fallen beams and ash inside a burned house, so it isn't an empty shell.</summary>
        void Heap(House house)
        {
            if (house.Heap != null || house.Ruin <= 0.5f || _charcoal == null || house.Flames.Length < 3) return;
            _heaps ??= new[] { Beams(1), Beams(2), Beams(3) };
            house.Heap = new GameObject("Charred Beams", typeof(MeshFilter), typeof(MeshRenderer));
            house.Heap.transform.SetParent(transform, false);
            house.Heap.transform.SetPositionAndRotation(house.At + house.Turn * new Vector3(house.Middle.x, 0f, house.Middle.z), house.Turn);
            house.Heap.transform.localScale = new Vector3(Mathf.Max(1f, house.Half.x - 1.1f), Mathf.Clamp(house.Height * 0.30f, 1.2f, 3f), Mathf.Max(1f, house.Half.z - 0.9f));
            house.Heap.GetComponent<MeshFilter>().sharedMesh = _heaps[(int)(house.Turnabout * 2.99f)];
            house.Heap.GetComponent<MeshRenderer>().sharedMaterial = _charcoal;
        }

        /// <summary>A heap one unit out from its middle each way and about one high: a mound of ash with beams stuck through it.</summary>
        static Mesh Beams(int seed)
        {
            var dice = new System.Random(seed * 77);
            float Any(float a, float b) => Mathf.Lerp(a, b, (float)dice.NextDouble());
            var points = new List<Vector3>(); var faces = new List<int>(); var shade = new List<Color>();
            void Quad(Vector3 a, Vector3 b, Vector3 c, Vector3 d, float light)
            {
                int i = points.Count;
                points.Add(a); points.Add(b); points.Add(c); points.Add(d);
                for (int k = 0; k < 4; k++) shade.Add(new Color(light, light, light, 0f));
                faces.Add(i); faces.Add(i + 1); faces.Add(i + 2); faces.Add(i); faces.Add(i + 2); faces.Add(i + 3);
            }
            const int N = 7;
            var ash = new float[N + 1, N + 1];
            for (int x = 0; x <= N; x++)
                for (int z = 0; z <= N; z++)
                    ash[x, z] = Mathf.Clamp01(1.1f - Mathf.Max(Mathf.Abs(x - N / 2f), Mathf.Abs(z - N / 2f)) / (N / 2f)) * Any(0.15f, 0.5f);
            Vector3 P(int x, int z) => new Vector3(x * 2f / N - 1f, ash[x, z], z * 2f / N - 1f);
            for (int x = 0; x < N; x++) for (int z = 0; z < N; z++) Quad(P(x, z), P(x, z + 1), P(x + 1, z + 1), P(x + 1, z), Any(0.7f, 1f));
            for (int n = 0; n < 15; n++)
            {
                Vector3 at = new Vector3(Any(-0.5f, 0.5f), Any(0.15f, 0.5f), Any(-0.5f, 0.5f));
                Quaternion turn = Quaternion.Euler(Any(-55f, 55f), Any(0f, 360f), 0f);
                Vector3 r = turn * Vector3.right * Any(0.022f, 0.04f), u = turn * Vector3.up * Any(0.03f, 0.055f), f = turn * Vector3.forward * Any(0.25f, 0.5f);
                float light = Any(0.8f, 1.2f);
                Quad(at - f + u - r, at + f + u - r, at + f + u + r, at - f + u + r, light);
                Quad(at - f - u + r, at + f - u + r, at + f - u - r, at - f - u - r, light * 0.5f);
                Quad(at - f + u + r, at + f + u + r, at + f - u + r, at - f - u + r, light * 0.8f);
                Quad(at - f - u - r, at + f - u - r, at + f + u - r, at - f + u - r, light * 0.8f);
                Quad(at + f - u - r, at + f - u + r, at + f + u + r, at + f + u - r, light * 0.9f);
                Quad(at - f - u + r, at - f - u - r, at - f + u - r, at - f + u + r, light * 0.9f);
            }
            var mesh = new Mesh { name = "CharredBeams" };
            mesh.SetVertices(points); mesh.SetColors(shade); mesh.SetTriangles(faces, 0);
            var uv = new Vector2[points.Count];
            for (int i = 0; i < uv.Length; i++) uv[i] = new Vector2(points[i].x + points[i].y, points[i].z + points[i].y);
            mesh.uv = uv;
            mesh.RecalculateNormals(); mesh.RecalculateBounds();
            return mesh;
        }
    }
}
