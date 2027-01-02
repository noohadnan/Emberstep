using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace Emberstep
{
    /// <summary>World-space elemental fronts, basalt pillars and forked discharge paths driven by combat time.</summary>
    [DefaultExecutionOrder(190)]
    internal sealed partial class ElementEffects : MonoBehaviour
    {
        readonly List<Vector3> _points = new(6000);
        readonly List<Vector4> _uv = new(6000);
        readonly List<Color> _tints = new(6000);
        readonly List<int> _faces = new(17000), _rock = new(3500);
        readonly Vector3[] _bolt = new Vector3[33];
        PlayerController3D _hero;
        GameObject _root;
        Mesh _mesh;
        MeshRenderer _renderer;
        Material _veil, _stone;
        Light _light;
        Vector3 _view;
        static readonly Vector3 Up = Vector3.up;
        static readonly Color Electric = new Color(.12f, .45f, 1.55f);
        static readonly Color Foam = new Color(.11f, .85f, 1.2f);
        static readonly Color Gold = new Color(1.35f, .48f, .06f);

        void Awake()
        {
            _hero = GetComponent<PlayerController3D>();
            _root = new GameObject("Element effects");
            _mesh = new Mesh { name = "Element surfaces" };
            _mesh.MarkDynamic();
            _root.AddComponent<MeshFilter>().sharedMesh = _mesh;
            _renderer = _root.AddComponent<MeshRenderer>();
            _renderer.shadowCastingMode = ShadowCastingMode.Off;
            _renderer.receiveShadows = false;
            _veil = new Material(Resources.Load<Shader>("ElementVeil"));
            _stone = new Material(_veil) { renderQueue = 2450 };
            _stone.SetFloat("_WriteDepth", 1);
            _renderer.sharedMaterials = new[] { _stone, _veil };
            _light = new GameObject("Element bounce").AddComponent<Light>();
            _light.transform.SetParent(_root.transform, false);
            _light.type = LightType.Point;
            _light.shadows = LightShadows.None;
            _light.enabled = _renderer.enabled = false;
        }

        void OnDisable()
        {
            if (_root != null) _light.enabled = _renderer.enabled = false;
        }

        void OnDestroy()
        {
            Destroy(_root); Destroy(_mesh); Destroy(_veil); Destroy(_stone);
        }

        void LateUpdate()
        {
            if (Time.timeScale <= 0f) return;
            _light.enabled = false;
            bool cast = _hero.CastAge < _hero.CastLife;
            bool rush = _hero.FlashAge < _hero.FlashCharge + .51f;
            bool pyre = _hero.Fire.Burning && _hero.Fire.Empowered;
            bool impact = _hero.Fire.Burns.Count > 0 || _breaks.Count > 0 || _hero.Channeling || _hero.Snared != null || _hero.Kindled != null || pyre;
            if ((!cast && !rush && !impact) || !_hero.isActiveAndEnabled || GameLoop.Instance?.State != RunState.Running)
            {
                _renderer.enabled = false;
                return;
            }
            _points.Clear(); _uv.Clear(); _tints.Clear(); _faces.Clear(); _rock.Clear();
            var cam = Camera.main;
            _view = cam != null ? cam.transform.forward : transform.forward;
            if (cast)
            {
                float age = _hero.CastAge;
                float fade = Mathf.Clamp01((_hero.CastLife - age) / .21f);
                switch (_hero.CastElement)
                {
                    case Element.Earth: Rampart(age, fade); break;
                    case Element.Lightning: Discharge(age, fade); break;
                    case Element.Water: Whip(age, fade); break;
                    case Element.Fire: Pyre(age, fade); break;
                }
            }
            if (_breaks.Count > 0) ScatterDebris();
            if (pyre) Furnace(_hero.Fire);
            var burns = _hero.Fire.Burns;
            for (int i=0;i<burns.Count;i++)
            {
                var target = burns[i].Target;
                if (!target.CanBeStruck) continue;
                Vector3 basePoint = target.Body.position;
                bool marked = _hero.Kindled == target.Body;
                for (int j=0;j<12;j++)
                {
                    float u = Mathf.Repeat(Time.time * 1.63f + Hash(j),1);
                    Vector3 d = Radial(j*2.4f + u*2);
                    Vector3 p = basePoint + Up*(.12f+u*1.25f) + d*(.28f + .16f*u);
                    Streak(p, p + Up*.19f + Vector3.Cross(d,Up)*.084f,.064f,Gold,1f-u);
                    if (j>=6) continue;
                    float height = (marked ? .65f : .43f) * (1f-.48f*u);
                    Vector3 side = Vector3.Cross(_view,Up).normalized;
                    Pair(true,p,side*.14f,0,2,j,Color.white,.84f*(1-u));
                    Pair(false,p+Up*height*.48f+d*.09f,side*.1f,.54f,2,j,Color.white,.91f*(1-u));
                    Pair(false,p+Up*height,Vector3.zero,1f,2,j,Color.white,0f);
                }
            }
            if (_hero.Snared != null) Binding();
            if (_hero.Channeling)
            {
                if (_hero.Quake) Rift();
                else TidalBreak();
            }
            if (rush) Flash(_hero.FlashAge - _hero.FlashCharge);
            _mesh.Clear();
            _mesh.SetVertices(_points);
            _mesh.SetUVs(0, _uv);
            _mesh.SetColors(_tints);
            _mesh.subMeshCount = 2;
            _mesh.SetTriangles(_rock, 0, false);
            _mesh.SetTriangles(_faces, 1, false);
            _mesh.RecalculateBounds();
            _renderer.enabled = _points.Count > 0;
        }

        void Illuminate(Vector3 at, Color color, float power, float radius)
        {
            _light.transform.position = at;
            _light.color = color;
            _light.range = radius;
            _light.intensity = power;
            _light.enabled = true;
        }

        static float Hash(int x)
        {
            uint h = unchecked((uint)x * 747796405u + 2891336453u);
            h = unchecked(((h >> (int)((h >> 28) + 4)) ^ h) * 277803737u);
            return ((h >> 22) ^ h) / 4294967296f;
        }

        void Pair(bool first, Vector3 center, Vector3 width, float u, int mode, float seed, Color color, float opacity)
        {
            int n = _points.Count;
            _points.Add(center - width); _points.Add(center + width);
            _uv.Add(new Vector4(u, -1, mode, seed)); _uv.Add(new Vector4(u, 1, mode, seed));
            color.a = opacity;
            _tints.Add(color); _tints.Add(color);
            if (first) return;
            var triangles = (mode >= 3 && mode < 6) || mode == 7 || mode == 9 || mode == 11 ? _rock : _faces;
            triangles.Add(n-2); triangles.Add(n); triangles.Add(n-1);
            triangles.Add(n-1); triangles.Add(n); triangles.Add(n+1);
        }

        void Streak(Vector3 a, Vector3 b, float width, Color tint, float strength)
        {
            Vector3 side = Vector3.Cross(_view, b-a).normalized * width;
            Pair(true, a, side * .18f, 0, 0, 0, tint, strength * .12f);
            Pair(false, Vector3.Lerp(a,b,.55f), side, .5f, 0, 0, tint, strength);
            Pair(false, b, side * .12f, 1, 0, 0, tint, strength);
        }

        // Midpoint displacement at five scales. Forks inherit their parent position and direction.
        // Hold a path for several rendered frames to avoid white-noise flicker.
        void Bolt(Vector3 a, Vector3 b, int seed, float width, float power, bool forks)
        {
            Vector3 delta = b-a;
            Vector3 x = Vector3.Cross(delta, Mathf.Abs(delta.normalized.y) > .88f ? Vector3.right : Up).normalized;
            Vector3 y = Vector3.Cross(x, delta).normalized;
            _bolt[0] = a; _bolt[32] = b;
            float amp = Mathf.Min(1.2f, delta.magnitude * .18f);
            for (int step = 16; step > 0; step /= 2)
            {
                for (int i = step; i < 32; i += 2 * step)
                {
                    Vector3 offset = x * (Hash(seed + i) * 2f - 1f) + y * (Hash(seed - i) * 2f - 1f);
                    _bolt[i] = (_bolt[i-step] + _bolt[i+step]) * .5f + offset * amp;
                }
                amp *= .57f;
            }
            for (int i = 0; i <= 32; i++)
            {
                Vector3 dir = _bolt[Mathf.Min(32,i+1)] - _bolt[Mathf.Max(0,i-1)];
                Vector3 side = Vector3.Cross(_view, dir).normalized;
                if (Vector3.Dot(side, Vector3.Cross(_view, delta)) < 0f) side = -side;
                Pair(i == 0, _bolt[i], side * (width * (.74f + .46f * Hash(seed+i*7))), i, 0, 0, Electric, power);
                if (!forks || i < 4 || i > 27 || i % 5 != 0) continue;
                Vector3 root = _bolt[i];
                Vector3 branch = delta * .13f + x * (amp * 13f * (i % 2 == 0 ? 1f : -1f)) + y * (Hash(seed+i)-.5f);
                for (int j = 1; j <= 5; j++)
                {
                    Vector3 next = root + branch * .2f + x * ((Hash(seed+i*31+j)-.5f) * .19f);
                    Streak(root,next,width * (.55f-.068f*j),Electric,power * (1f-.12f*j));
                    root = next;
                }
            }
        }

        void Discharge(float age, float fade)
        {
            Vector3 center = transform.position + Up * .98f;
            int seed = Mathf.FloorToInt(age * 16f) * 7919;
            float pulse = Mathf.Exp(-Mathf.Repeat(age, .45f) * 8f);
            for (int i = 0; i < 8; i++)
            {
                float a = i * .7854f + age * 1.4f;
                Vector3 radial = new Vector3(Mathf.Cos(a), 0f, Mathf.Sin(a));
                Vector3 end = center + radial * (1.4f + Hash(seed+i) * 1.1f + pulse) - Up * .9f;
                Bolt(center + radial * .23f, end, seed + i*101, .088f + pulse * .065f, fade * (.6f + .4f * pulse), i%2 == 0);
            }
            foreach (var target in _hero.ElementTargets)
            {
                if (!_hero.CanHit(target)) continue;
                Vector3 p = target.Body.position + Up;
                if (Vector3.Distance(p,center) <= 3.65f && _hero.HasPath(center,p))
                    Bolt(center,p,seed+593,.155f,fade,true);
            }
            Ring(center-Up*.87f, 3.65f, .032f + pulse*.052f, Electric, fade * .55f);
            Illuminate(center, Electric, fade * (1.5f + pulse * 3f), 5f);
        }

        void Flash(float age)
        {
            Vector3 start = _hero.FlashOrigin + Up * .8f;
            Vector3 end = _hero.FlashEnd + Up * .86f;
            int seed = _hero.Flashes * 509 + Mathf.FloorToInt(Mathf.Max(0,age) * 18f) * 37;
            float fade = 1f - Mathf.SmoothStep(0f,1f,(age-.15f)/.36f);
            if (age < .17f)
            {
                Transform sword = _hero.SwordPivot;
                Bolt(sword.position, sword.position + sword.up * _hero.Weapon.Length, seed, .135f, 1f, true);
            }
            if (age <= 0f) return;
            Bolt(start,end,seed,.22f,fade,true);
            Bolt(start-Up*.52f,end-Up*.52f,seed+39,.093f,fade*.83f,false);
            Streak(start,end,.17f,Electric,fade*.84f);
            Vector3 side = Vector3.Cross(Up,end-start).normalized;
            for (int i = 0; i < 14; i++)
            {
                Vector3 p = Vector3.Lerp(start,end,Hash(i*109)) + side * (Hash(i)-.5f) * 1.7f;
                p += Up * (Hash(33+i)*1.7f - .8f + age*.6f);
                Streak(p, p + (end-start)*(.04f + Hash(i)*.14f),.031f,Electric,fade*.72f);
            }
            if (_hero.Flashes == 8 && age > .10f)
            {
                Bolt(end + Up*10f, end-Up*.77f, seed+999, .42f, fade, true);
                Ring(end-Up*.78f, Mathf.Min(3f,(age-.1f)*11f), .19f, Electric, fade);
            }
            Illuminate(end, Electric, 5f*fade, 5.8f);
        }

        void Ring(Vector3 center, float radius, float width, Color tint, float fade)
        {
            for (int i = 0; i <= 72; i++)
            {
                float a = i * Mathf.PI / 36f;
                Vector3 radial = new Vector3(Mathf.Cos(a),0f,Mathf.Sin(a));
                Pair(i==0,center+radial*radius,radial*width,i,0,0,tint,fade);
            }
        }

        void Rampart(float age, float fade)
        {
            Vector3 r = Vector3.Cross(Up,_hero.CastForward);
            float lift = Mathf.SmoothStep(0f,1f,age/.19f);
            Vector3 center = _hero.CastOrigin + _hero.CastForward * _hero.CastTravel;
            for (int j = 0; j < 9; j++)
            {
                Vector3 p = center + r * ((j-4)*.42f) + _hero.CastForward * ((j%2)*.12f);
                float h = (2.16f + Hash(j)*.64f) * (_hero.Pushing ? 1f : lift);
                Vector3 lean = _hero.CastForward * (_hero.Pushing ? .30f : .04f) + r * ((Hash(j+67)-.5f)*.19f);
                Pillar(p, h*fade, .37f, j, lean);
                Pillar(p - _hero.CastForward*.22f, h*fade*(.23f+.37f*Hash(j+17)), .26f, j+91, -_hero.CastForward*.26f);
            }
            if (age < .37f || _hero.Pushing)
                for (int j=0; j<24; j++)
                {
                    float t = Mathf.Repeat(age*2.8f+Hash(j),1f);
                    Vector3 p = center + r*((Hash(j+29)-.5f)*4.3f) - _hero.CastForward*(.32f+t);
                    Pillar(p + Up*(Mathf.Sin(Mathf.PI*t)*.68f),.18f,.083f,j, r*.08f);
                }
        }

        void Pillar(Vector3 basePoint, float height, float radius, int seed, Vector3 lean)
        {
            Vector3 top = basePoint + Up*height + lean;
            float tilt = Hash(seed)*.15f;
            for (int i=0; i<6; i++)
            {
                float a = seed + i * Mathf.PI / 3f;
                Vector3 p = new Vector3(Mathf.Cos(a),0f,Mathf.Sin(a))*radius;
                Vector3 q = new Vector3(Mathf.Cos(a+Mathf.PI/3f),0f,Mathf.Sin(a+Mathf.PI/3f))*radius;
                Color rock = new Color(.22f,.146f,.114f) * (.44f + .74f * Mathf.Abs(Mathf.Cos(a+1f)));
                Vector3 upperP = top + p*.81f + Up*(p.x*tilt + p.z*.35f);
                Vector3 upperQ = top + q*.81f + Up*(q.x*tilt + q.z*.35f);
                Vector3 middle = Vector3.Lerp(basePoint, top, .53f) + lean*.39f;
                Pair(true,basePoint+(p+q)*.5f,(p-q)*.5f,0,3,seed,rock*.54f,1);
                Pair(false,middle+(p+q)*.53f,(p-q)*.53f,.48f,3,seed,rock,1);
                Pair(false,(upperP+upperQ)*.5f,(upperP-upperQ)*.5f,1,3,seed,rock*1.24f,1);
                Pair(true,(upperP+upperQ)*.5f,(upperP-upperQ)*.5f,0,3,seed,rock*1.65f,1);
                Pair(false,top+Up*radius*.51f,Vector3.zero,1,3,seed,rock*1.65f,1);
            }
            Streak(basePoint+Up*.055f,top, radius*.23f,Gold,.6f);
        }
    }
}
