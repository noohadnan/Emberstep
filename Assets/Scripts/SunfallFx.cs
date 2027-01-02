using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace Emberstep
{
    /// <summary>Builds Sunfall out of curved strips in world space. The blade, flight and impact each have their own path.</summary>
    [DefaultExecutionOrder(180)]
    internal sealed class SunfallFx : MonoBehaviour
    {
        readonly List<Vector3> _points = new(3000);
        readonly List<Vector4> _uv = new(3000);
        readonly List<int> _faces = new(9000);
        readonly Vector3[] _flight = new Vector3[64];
        readonly Spark[] _sparks = new Spark[130];
        struct Spark { public Vector3 Direction; public float Life, Size; }

        PlayerController3D _hero;
        Move _move;
        Mesh _mesh;
        MeshRenderer _renderer;
        Material _material;
        Vector3 _hit, _forward, _right, _camera;
        float _time, _hitTime, _released, _power, _floor;
        int _path;
        static readonly int FireLight = Shader.PropertyToID("_SunfallLight");
        public bool Ignited => _move != null;

        void Awake()
        {
            var go = new GameObject("Sunfall");
            go.transform.SetParent(transform, false);
            _mesh = new Mesh { name = "Sunfall fire" };
            _mesh.MarkDynamic();
            go.AddComponent<MeshFilter>().sharedMesh = _mesh;
            _renderer = go.AddComponent<MeshRenderer>();
            _renderer.shadowCastingMode = ShadowCastingMode.Off;
            _renderer.receiveShadows = false;
            _renderer.enabled = false;
            _material = new Material(Resources.Load<Shader>("Sunfall"));
            _renderer.sharedMaterial = _material;

            var random = new System.Random(338);
            float Unit() => (float)random.NextDouble();
            for (int i = 0; i < _sparks.Length; i++)
            {
                float angle = Unit() * Mathf.PI * 2;
                _sparks[i] = new Spark
                {
                    Direction = new Vector3(Mathf.Cos(angle), Unit() * 1.7f - 0.28f, Mathf.Sin(angle)) * (2f + 9f * Unit()),
                    Size = 0.024f + 0.065f * Unit(), Life = 0.34f + 0.63f * Unit()
                };
            }
        }

        public void Ignite(PlayerController3D hero)
        {
            _hero = hero;
            _move = hero.CurrentMove;
            _floor = hero.transform.position.y;
            _path = _passCount = 0;
            _time = 0f;
            _hitTime = _released = -1f;
        }

        public bool Burst(Vector3 at, bool guarded)
        {
            if (_move != _hero.CurrentMove || _hitTime >= 0f) return false;
            _hit = at;
            _hitTime = _time;
            _power = guarded ? 0.52f : 1f;
            if (!guarded) _floor = at.y - 0.09f;
            return true;
        }

        void Clear()
        {
            _move = null;
            Shader.SetGlobalVector(FireLight, Vector4.zero);
            _renderer.enabled = false;
        }

        void OnDisable() => Clear();

        void OnDestroy()
        {
            Destroy(_mesh);
            Destroy(_material);
        }

        void LateUpdate()
        {
            if (!Ignited) return;
            if (_hero == null || GameLoop.Instance == null || GameLoop.Instance.State == RunState.Ready)
            {
                Clear();
                return;
            }
            if (Time.timeScale <= 0f) return;
            // Flames keep expanding during the brief impact hold.
            _time += Mathf.Lerp(Time.deltaTime, Time.unscaledDeltaTime, 0.55f);
            bool casting = _hero.CurrentMove == _move;
            bool coil = casting && _hero.Phase == StrikePhase.Windup;
            bool flying = casting && _hero.Phase == StrikePhase.Swing;
            if (!coil && !flying && _released < 0f) _released = _time;
            float fade = _released < 0f ? 1f : 1f - Mathf.SmoothStep(0f, 1f, (_time - _released) / 0.42f);
            float age = _hitTime < 0f ? -1f : _time - _hitTime;
            var fire = _hero.Fire;
            if (!fire.Burning && fade <= 0f && (age < 0f || age > 1f)) { Clear(); return; }

            _points.Clear();
            _uv.Clear();
            _faces.Clear();
            if (coil || _path == 0)
            {
                _forward = _hero.transform.forward;
                _right = _hero.transform.right;
            }
            var cam = Camera.main;
            _camera = cam == null ? _forward : cam.transform.forward;
            float charge = coil ? _hero.PhaseProgress : 1f;
            Vector3 center = _hero.transform.position + Vector3.up * 0.95f;
            if (coil) Gather(center, charge);
            bool paired = casting && _hero.Combo.Active;
            if (paired && !_hero.Combo.Landed)
            {
                Ascent(_hero.Combo);
                DashTrail(center);
                CutFlash(_hero.Combo);
            }
            if (flying && !paired && _path < _flight.Length && (_path == 0 || Vector3.Distance(_flight[_path-1], center) > 0.065f))
                _flight[_path++] = center;
            float trail = age >= 0f ? 1f - Mathf.SmoothStep(0f, 1f, age / 0.23f) : fade * fade;
            if (paired) trail *= 1f - Mathf.Clamp01(_hero.Combo.Age * 4f);
            if (_path > 1 && trail > 0f) Wake(trail);
            if (casting && fade > 0f)
            {
                float wrap = charge * fade;
                if (paired) wrap *= .36f + .43f * _hero.Combo.Accent;
                Wreathe(_hero.SwordPivot, wrap);
                if (_hero.Weapon.Dual) Wreathe(_hero.OffhandPivot, wrap);
            }
            if (fire.Burning) FireBed(fire);
            if (age >= 0f && age < 1f)
            {
                Erupt(age);
                if (_power > 0.9f) Inferno(age);
            }
            Vector3 light = age >= 0f ? _hit : Vector3.Lerp(center, _hero.SwordPivot.position, 0.6f);
            float intensity = Mathf.SmoothStep(0f, 0.87f, charge) * fade;
            if (age >= 0f) intensity = Mathf.Max(intensity, 1f - Mathf.SmoothStep(0f, 1f, age / 0.62f));
            if (fire.Burning) intensity = Mathf.Max(intensity, (.21f + fire.Pulse * .16f) * fire.Heat);
            Shader.SetGlobalVector(FireLight, new Vector4(light.x, light.y, light.z, intensity));

            _mesh.Clear();
            _mesh.SetVertices(_points);
            _mesh.SetUVs(0, _uv);
            _mesh.SetTriangles(_faces, 0, true);
            _renderer.enabled = _points.Count > 0;
        }

        void Pair(bool start, Vector3 at, Vector3 width, float u, float opacity, float seed)
        {
            int k = _points.Count;
            var root = _renderer.transform;
            _points.Add(root.InverseTransformPoint(at - width));
            _points.Add(root.InverseTransformPoint(at + width));
            _uv.Add(new Vector4(u, -1f, opacity, seed));
            _uv.Add(new Vector4(u, 1f, opacity, seed));
            if (start) return;
            _faces.Add(k - 2); _faces.Add(k); _faces.Add(k - 1);
            _faces.Add(k - 1); _faces.Add(k); _faces.Add(k + 1);
        }

        void SparkAt(Vector3 at, Vector3 tail, float size, float opacity)
        {
            var w = Vector3.Cross(_camera, tail).normalized * size;
            Pair(true, at - tail, w, 0f, opacity, -1f);
            Pair(false, at, w, 1f, opacity, -1f);
        }

        void Gather(Vector3 center, float charge)
        {
            for (int j = 0; j < 3; j++)
            for (int i = 0; i <= 42; i++)
            {
                float u = i / 42f;
                float a = j * 2.0944f + u * 4.4f + charge * 4.8f;
                Vector3 outward = _right * Mathf.Cos(a) + _forward * Mathf.Sin(a);
                float bell = Mathf.Sin(u * Mathf.PI);
                float radius = Mathf.Lerp(1.75f, 0.5f, u) * (1.1f - 0.26f * charge);
                Vector3 p = center + outward * radius + Vector3.up * (-0.86f + u * u * 1.22f * charge);
                Pair(i == 0, p, (Vector3.up - outward * 0.45f) * (0.31f * bell * charge),
                    u * 9f, charge * bell * 1.4f, j);
            }
            for (int i = 0; i < 48; i++)
            {
                var s = _sparks[i];
                Vector3 p = center + s.Direction.normalized * (1.9f - charge * s.Life);
                SparkAt(p, -s.Direction * 0.026f, s.Size * 0.72f, charge);
            }
        }

        void Wreathe(Transform sword, float weight)
        {
            for (int j = 0; j < 2; j++)
            for (int i = 0; i <= 24; i++)
            {
                float u = i / 24f, a = u * 6.5f - _time * 16f + j * Mathf.PI;
                float bell = Mathf.Sin(u * Mathf.PI);
                Vector3 p = sword.position + sword.up * (u * _hero.Weapon.Length * 1.16f);
                p += (sword.right * Mathf.Sin(a) + sword.forward * Mathf.Cos(a)) * (0.11f * bell);
                Vector3 width = Vector3.Cross(_camera, sword.up).normalized + Vector3.up * 0.55f;
                Pair(i == 0, p, width * ((j == 0 ? 0.27f : 0.15f) * bell * weight),
                    u * 5f, weight * (0.6f + bell), j * 4f);
            }
        }

        readonly Vector3[] _pass = new Vector3[28];
        readonly float[] _stamp = new float[28];
        int _passCount;

        // Short flame ribbons follow the actual controller path, including reversals and wall stops.
        void DashTrail(Vector3 center)
        {
            int slot = _passCount++ % _pass.Length;
            _pass[slot] = center;
            _stamp[slot] = Time.time;
            int count = Mathf.Min(_passCount,_pass.Length);
            for(int side=-1;side<=1;side+=2)
            for(int j=0;j<count;j++)
            {
                int i = (slot+_pass.Length-j)%_pass.Length;
                float life = (Time.time-_stamp[i])/.16f;
                if (life>=1f) break;
                float fade = Mathf.Sin(life*Mathf.PI);
                Vector3 across = Vector3.up + _right*(side*.46f);
                Pair(j==0,_pass[i]+across*(side*.21f),across*(fade*.21f),life*7f,fade*.81f,side);
            }
        }

        void Wake(float fade)
        {
            for (int side = -1; side <= 1; side += 2)
            for (int i = 0; i < _path; i++)
            {
                float u = i / (float)(_path - 1);
                float a = u * 3.8f - 0.8f;
                Vector3 curl = _right * Mathf.Cos(a) + Vector3.up * Mathf.Sin(a);
                float bell = Mathf.Sin(Mathf.PI * u);
                Vector3 at = _flight[i] + curl * (side * (0.22f + bell * 0.57f)) - Vector3.up * 0.22f;
                Vector3 width = (Vector3.up * 0.7f + _right * (0.58f * side)) * (0.54f * bell * fade);
                float burn = Mathf.Clamp01((u + 1.5f * fade - 1f) * 3f);
                Pair(i == 0, at, width, 13f * u, fade * burn * bell * 1.16f, side + 2f);
            }
        }

        void Ascent(SunfallCombo combo)
        {
            Vector3 center = combo.Victim.position + Vector3.up * 0.92f;
            float lift = combo.Lift;
            float age = combo.Age;
            float power = Mathf.Clamp01(lift * 1.4f);
            // The launch coils rise behind the victim. On the chop the fire streams back upwards.
            float descending = Mathf.SmoothStep(0f, 1f, combo.Descent * 4f);
            for (int j = 0; j < 3; j++)
            for (int i = 0; i <= 32; i++)
            {
                float u = i / 32f;
                float a = j * 2.0944f + 7f * age + 4f * u;
                Vector3 radial = _right * Mathf.Cos(a) + _forward * Mathf.Sin(a);
                float bell = Mathf.Sin(Mathf.PI * u);
                float span = Mathf.Lerp(Mathf.Min(lift, 3.8f), 4.25f - lift, descending);
                float fade = 1f - 0.92f * combo.Follow * (1f - descending);
                Vector3 p = center + radial * (0.48f + 0.58f * u) + Vector3.up * ((descending * 2f - 1f) * span * u);
                Pair(i == 0, p, (radial + Vector3.up * .25f) * (0.32f * bell * fade), 8f * u,
                    power * bell * fade, j + 3f);
            }
            for (int i = 0; i < 46; i++)
            {
                var spark = _sparks[i];
                float u = Mathf.Repeat(spark.Life + age * 1.8f, 1f);
                Vector3 v = spark.Direction * 0.14f + Vector3.up * (descending * 5f - 2.7f);
                SparkAt(center + v * u, v * 0.17f, spark.Size, power * (1f - u));
            }
        }

        // A sharp edge appears on contact. The katana leaves a second, delayed flare on the same seam.
        void CutFlash(SunfallCombo combo)
        {
            float age = combo.Age - combo.LastHit;
            if (age > .33f) return;
            var beat = combo.LastCut;
            bool katana = _hero.Weapon == Armory.Katana;
            bool heavy = _hero.Weapon == Armory.Greatsword;
            float life = age / (katana ? .33f : _hero.Weapon.Dual ? .16f : .26f);
            if (life >= 1f) return;
            float bloom = katana ? Mathf.SmoothStep(0f, 1f, (age - .05f) / .065f) : 1f;
            float fade = 1f - Mathf.SmoothStep(0f, 1f, life);
            float span = (heavy ? 2.8f : _hero.Weapon.Dual ? 1.54f : 2.32f) * (.66f + .34f * Mathf.Clamp01(life * 6f));
            for (int j = 0; j < (beat.Hand == 2 ? 2 : 1); j++)
            {
                Vector2 axis = beat.Axis;
                if (j == 1) axis.x *= -1f;
                Vector3 along = combo.Direction * axis.x + Vector3.up * axis.y;
                Vector3 normal = Vector3.up * axis.x - combo.Direction * axis.y;
                if (beat.Thrust)
                {
                    along = (combo.Direction - Vector3.up * .16f).normalized;
                    normal = Vector3.Cross(along, _right);
                }
                float bend = beat.Thrust ? 0f : heavy ? .88f : katana ? .055f : .34f;
                for (int layer = 0; layer < 3; layer++)
                for (int i = 0; i <= 36; i++)
                {
                    float u = i / 36f, x = 2f * u - 1f, bell = 1f - x * x;
                    Vector3 at = combo.Contact + along * (span * x) + normal * (bend * x * x);
                    at += _right * (.36f - .55f * x * x);
                    float width = layer == 0 ? (heavy ? .58f : beat.Thrust ? .16f : .29f) * bloom : layer == 1 ? .09f : .026f;
                    if (layer == 2) at += normal * (.08f + .20f * life) * (beat.Thrust ? x : 1f);
                    Pair(i == 0, at, normal * (bell * width), 9f * u, fade * Mathf.Clamp01(4f * bell),
                        layer == 0 ? 2f : -2f);
                }
                for (int i = 0; i < 21; i++)
                {
                    var spark = _sparks[i];
                    float x = Mathf.Sin(i * 17f);
                    Vector3 v = spark.Direction * .44f + normal * (x * 5.2f);
                    SparkAt(combo.Contact + along * (x * span * .73f) + v * age,
                        v * .052f, spark.Size * .85f, bloom * fade);
                }
            }
        }

        void FireBed(SunfallFire fire)
        {
            float age = fire.Age;
            float heat = fire.Heat * Mathf.SmoothStep(0f, 1f, age / .32f);
            Vector3 floor = fire.Center + Vector3.up * .055f;
            Vector3 across = Vector3.Cross(_camera, Vector3.up).normalized;
            // Charred ground under glowing lava channels. A radial strip runs from the core to each tip.
            for (int i=0;i<=SunfallFire.Sectors;i++)
            {
                Vector3 half=fire.Ray(i)*(.5f*fire.Reach(i));
                Pair(i==0,floor+half,half,i*12f/SunfallFire.Sectors,heat,-3f);
            }
            for(int k=0;k<23;k++)
            {
                int sector=k*SunfallFire.Sectors/23;
                Vector3 d=fire.Ray(sector), side=Vector3.Cross(d,Vector3.up);
                float length=fire.Reach(sector);
                float surge=Mathf.Repeat(age/.55f+k*.07f,1);
                for(int j=0;j<=16;j++)
                {
                    float u=j/16f;
                    float flash=Mathf.Max(0,1f-Mathf.Abs(surge-u)*4f);
                    float width=(.031f+.047f*length+.12f*flash)*(1f-u*u);
                    float bend=Mathf.Sin(u*10+k*4)*.16f+Mathf.Sin(j*3.7f+k)*.055f;
                    Vector3 at=floor+d*(length*u)+side*bend*(4*u*(1-u))+Vector3.up*.021f;
                    Pair(j==0,at,side*width,u*5f,heat*(.69f+.38f*flash),-2f);
                }
            }
            for (int j = 0; j < 54; j++)
            {
                var spark = _sparks[j];
                float a = j * 2.39996f;
                Vector3 radial = _right * Mathf.Cos(a) + _forward * Mathf.Sin(a);
                float reach = fire.Reach(radial);
                if (reach < .25f) continue;
                float r = (j % 3 == 0 ? .91f : .15f + spark.Life * .65f) * reach;
                Vector3 root = floor + radial * r;
                float bloom = Mathf.SmoothStep(0,1,Mathf.InverseLerp(1.5f,3.86f,reach));
                float size = (.18f+spark.Size*4f+bloom*(.74f+fire.Pulse*.75f)) * heat;
                float phase = j + age * 9f;
                for (int i = 0; i <= 8; i++)
                {
                    float u = i / 8f;
                    Vector3 p = root + Vector3.up * (u * size * (.82f + .27f * Mathf.Sin(phase)));
                    p += Vector3.Cross(Vector3.up,radial) * (.44f*u*u*bloom) + across * (.14f * u * Mathf.Sin(phase - u * 5f));
                    Pair(i == 0, p, across * (size * (.42f - .41f * u)), 3f * u, heat * (1.1f - u * .43f), j);
                }
                float life = Mathf.Repeat(age * .92f + j * .373f, 1f);
                Vector3 v = Vector3.up * 1.38f + spark.Direction * .036f;
                SparkAt(root + v * life, v * .075f, spark.Size * .54f, heat * (1f - life));
            }
        }

        // Two staggered crowns of flame erupt from the actual landing, then break into rising embers.
        void Inferno(float age)
        {
            Vector3 ground = new Vector3(_hit.x, _floor + 0.08f, _hit.z);
            // Boiling fire front. Each lobe expands independently before tearing into the taller plumes.
            float growth = 1f - Mathf.Pow(1f - Mathf.Clamp01(age / 0.31f), 3f);
            float glow = 1f - Mathf.SmoothStep(0f, 1f, age / 0.52f);
            if (glow > 0f)
            {
                for (int j = 0; j < 11; j++)
                {
                    float a = j * 2.4f;
                    Vector3 radial = _right * Mathf.Cos(a) + _forward * Mathf.Sin(a);
                    float radius = growth * (0.72f + _sparks[j].Life * 0.95f);
                    Vector3 center = ground + radial * (growth * (j % 3 + 0.55f));
                    center.y += growth * (0.5f + _sparks[j].Life) + age * 1.8f;
                    Vector3 across = Vector3.Cross(_camera, Vector3.up).normalized;
                    Vector3 vertical = Vector3.Cross(across, _camera);
                    for (int i = 0; i <= 18; i++)
                    {
                        float u = i / 18f;
                        float x = 2f * u - 1f;
                        float w = Mathf.Sqrt(Mathf.Max(0f, 1f - x * x));
                        Vector3 at = center + across * (radius * x) - _camera * (radius * w * 0.28f);
                        Pair(i == 0, at, vertical * (w * radius * 1.28f), 5f * u, glow * w * 1.31f, j + 12f);
                    }
                }
            }
            for (int j = 0; j < 18; j++)
            {
                float t = Mathf.Clamp01((age - (j % 3) * 0.036f) / 0.85f);
                if (t <= 0f || t >= 1f) continue;
                float spread = 1f - Mathf.Pow(1f - t, 6f);
                float a = j * 2.39996f;
                Vector3 radial = _right * Mathf.Cos(a) + _forward * Mathf.Sin(a);
                float near = Mathf.Clamp01(-Vector3.Dot(_camera, radial));
                float height = (3.1f + 3.1f * _sparks[j].Life) * (1f - 0.84f * near);
                float radius = (j % 2 == 0 ? 3.5f : 1.7f) * spread;
                float heat = 1f - Mathf.SmoothStep(0f, 1f, t);
                for (int i = 0; i <= 20; i++)
                {
                    float u = i / 20f;
                    float bell = Mathf.Sin(Mathf.PI * u);
                    Vector3 p = ground + radial * (radius * (0.26f + 0.95f * u + 0.25f * bell));
                    p += Vector3.up * height * (spread * u * u + t * t * 0.75f);
                    p += Vector3.Cross(Vector3.up, radial) * (0.68f * bell * spread);
                    Vector3 width = Vector3.Cross(_camera, Vector3.up).normalized * ((1.15f - u * 0.53f) * bell * heat);
                    Pair(i == 0, p, width, 7f * u, heat * (1.32f - near * 0.85f), j * 1.54f);
                }
            }
            for (int i = 0; i < _sparks.Length; i++)
            {
                var s = _sparks[i];
                float u = age / s.Life;
                if (u >= 1f) continue;
                Vector3 v = s.Direction * 0.78f + Vector3.up * 4.6f;
                SparkAt(ground + v * age - Vector3.up * (4.2f * age * age), v * (0.07f - 0.06f * u), s.Size, 1f-u);
            }
        }

        void Erupt(float age)
        {
            float t = Mathf.Clamp01(age / 0.68f);
            float spread = 1f - Mathf.Pow(1f - Mathf.Clamp01(age / 0.38f), 3f);
            float heat = 1f - Mathf.SmoothStep(0f, 1f, t);
            Vector3 origin = _hit + _forward * 0.36f;
            if (heat > 0f)
            {
                // Swept plumes peel out behind the target, leaving the centre open on the follow-through.
                for (int side = -1; side <= 1; side += 2)
                for (int j = 0; j < 4; j++)
                for (int i = 0; i <= 32; i++)
                {
                    float u = i / 32f;
                    float bell = Mathf.Sin(u * Mathf.PI);
                    float a = u * (1.85f + 0.24f * j) + t * 0.46f;
                    float x = (0.28f + Mathf.Sin(a) * (3.1f - j * 0.48f)) * (0.15f + 0.85f * spread);
                    float y = (1f - Mathf.Cos(a)) * (0.55f + j * 0.45f) * spread - bell * (1.18f - j * 0.45f);
                    Vector3 p = origin + (_right * (side * x) + Vector3.up * (y + t * 1.15f) + _forward * (j * 0.26f - bell * 0.55f)) * _power;
                    Vector3 width = (Vector3.up * Mathf.Cos(a) - _right * (side * Mathf.Sin(a))) * (bell * (1.15f - j * 0.13f) * heat * _power);
                    Pair(i == 0, p, width, 8f * u, heat * bell * 1.8f, j + 8f);
                }
                Vector3 ground = new Vector3(_hit.x, _floor + 0.045f, _hit.z);
                for (int i = 0; i <= 96; i++)
                {
                    float a = i * (Mathf.PI * 2f / 96f);
                    Vector3 dir = _right * Mathf.Cos(a) + _forward * Mathf.Sin(a);
                    Vector3 p = ground + dir * (_power * (0.24f + 3.35f * spread));
                    Pair(i == 0, p, dir * (0.46f * heat), a * 4f, heat, 4f);
                }
            }
            for (int i = 0; i < _sparks.Length; i++)
            {
                var s = _sparks[i];
                float life = age / s.Life;
                if (life >= 1f) continue;
                Vector3 v = s.Direction * _power;
                float distance = age * (1f - 0.55f * age);
                Vector3 at = _hit + v * distance - Vector3.up * (age * age * 3f);
                SparkAt(at, (v * (1f - age) - Vector3.up * age * 6f) * (0.064f - life * 0.052f), s.Size, 1f-life);
            }
        }
    }
}
