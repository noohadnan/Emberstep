using UnityEngine;

namespace Emberstep
{
    /// <summary>
    /// The light that spills from houses, shops and lamps at night. Hundreds of real lights would be far too slow, so their pools
    /// are painted once into a map of the town seen from above, which CourtyardToon reads for everything standing in it.
    /// </summary>
    public class TownGlow : MonoBehaviour
    {
        const int Size = 640;
        const float Span = 200f;                          // metres covered, centred on the plaza
        static readonly int Map = Shader.PropertyToID("_NightLights"), MapSpan = Shader.PropertyToID("_NightLightsSpan");
        static readonly Color Window = new Color(1.0f, 0.56f, 0.22f), Lamp = new Color(1.0f, 0.47f, 0.18f), Forge = new Color(1.0f, 0.30f, 0.08f);

        Texture2D _map;
        Color[] _light;

        void Start()
        {
            var town = FindAnyObjectByType<TownLife>();
            if (town == null) return;
            _light = new Color[Size * Size];
            var houses = town.transform.Find("Buildings");
            if (houses != null) foreach (Transform house in houses) LightHouse(house);
            var props = town.transform.Find("Props");
            if (props != null)
                foreach (Transform prop in props)
                    if (prop.name.StartsWith("Street_Lamp")) Pool(prop.position, 5.5f, Lamp * 0.95f, Vector3.zero);
                    else if (prop.name.StartsWith("Stone_Lantern")) Pool(prop.position, 4.2f, Lamp * 0.8f, Vector3.zero);

            _map = new Texture2D(Size, Size, TextureFormat.RGBAHalf, false, true) { name = "NightLights", wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Bilinear };
            _map.SetPixels(_light);
            _map.Apply(false, true);
            _light = null;
            Shader.SetGlobalTexture(Map, _map);
            Shader.SetGlobalFloat(MapSpan, Span);
        }

        void OnDestroy()
        {
            Shader.SetGlobalTexture(Map, Texture2D.blackTexture);
            if (_map != null) Destroy(_map);
        }

        /// <summary>Buildings face -Z. Their light falls out of the front, and a little from the back.</summary>
        void LightHouse(Transform house)
        {
            string name = house.name;
            if (name.StartsWith("Town_Wall") || name.StartsWith("Torii") || name.StartsWith("District_Arch")) return;
            var mesh = house.GetComponentInChildren<MeshFilter>();
            if (mesh == null) return;
            Bounds b = Footprint(house);
            Vector3 front = house.rotation * Vector3.back, side = house.rotation * Vector3.right;
            Vector3 middle = house.position + house.rotation * new Vector3(b.center.x, 0f, b.center.z);
            float half = Mathf.Max(1f, b.extents.x - 1.6f), deep = Mathf.Max(0.5f, b.extents.z - 0.9f); // the eaves reach past the walls
            // Some homes burn brighter than others, always the same ones
            float bright = 0.55f + 0.45f * Mathf.Repeat(Mathf.Sin(house.position.x * 12.99f + house.position.z * 78.23f) * 437.5f, 1f);
            Color color = (name.StartsWith("Forge") ? Forge * 1.5f : Window) * bright;
            int spots = Mathf.Max(1, Mathf.RoundToInt(half * 2f / 3.6f));
            for (int i = 0; i < spots; i++)
            {
                float along = spots == 1 ? 0f : Mathf.Lerp(-half, half, i / (spots - 1f));
                Pool(middle + front * deep + side * along, 6.5f, color, front);
                if (i % 2 == 0) Pool(middle - front * deep + side * along, 3.6f, color * 0.5f, -front);
            }
        }

        static Bounds Footprint(Transform house)
        {
            var all = new Bounds();
            bool any = false;
            Matrix4x4 toHouse = Matrix4x4.TRS(house.position, house.rotation, Vector3.one).inverse;
            foreach (var f in house.GetComponentsInChildren<MeshFilter>())
            {
                if (f.sharedMesh == null) continue;
                Bounds b = f.sharedMesh.bounds;
                Matrix4x4 m = toHouse * f.transform.localToWorldMatrix;
                for (int i = 0; i < 8; i++)
                {
                    Vector3 p = m.MultiplyPoint3x4(b.center + Vector3.Scale(b.extents, new Vector3((i & 1) * 2 - 1, (i & 2) - 1, (i & 4) / 2 - 1)));
                    if (any) all.Encapsulate(p); else { all = new Bounds(p, Vector3.zero); any = true; }
                }
            }
            return all;
        }

        /// <summary>One pool of light. With a direction it opens that way only, so it doesn't shine through the house behind it.</summary>
        void Pool(Vector3 at, float radius, Color color, Vector3 facing)
        {
            float cell = Span / Size;
            int cx = Mathf.RoundToInt((at.x + Span / 2f) / cell), cy = Mathf.RoundToInt((at.z + Span / 2f) / cell), r = Mathf.CeilToInt(radius / cell);
            for (int y = Mathf.Max(0, cy - r); y <= Mathf.Min(Size - 1, cy + r); y++)
                for (int x = Mathf.Max(0, cx - r); x <= Mathf.Min(Size - 1, cx + r); x++)
                {
                    Vector3 to = new Vector3((x + 0.5f) * cell - Span / 2f - at.x, 0f, (y + 0.5f) * cell - Span / 2f - at.z);
                    float d = to.magnitude / radius;
                    if (d >= 1f) continue;
                    float power = (1f - d * d) * (1f - d * d);
                    if (facing != Vector3.zero) power *= Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(-0.6f, 0.5f, Vector3.Dot(to, facing)));
                    Color was = _light[y * Size + x], add = color * power;
                    // Overlapping pools blend instead of piling up
                    _light[y * Size + x] = new Color(1f - (1f - was.r) * (1f - Mathf.Min(1f, add.r)), 1f - (1f - was.g) * (1f - Mathf.Min(1f, add.g)), 1f - (1f - was.b) * (1f - Mathf.Min(1f, add.b)), 1f);
                }
        }
    }
}
