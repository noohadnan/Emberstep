using System;
using System.Collections.Generic;
using UnityEngine;

namespace Emberstep
{
    /// <summary>
    /// The fox-dragon's fire: beams, pillars that fall from the sky, burning ground and shock rings. Draws them, sounds them and decides
    /// whom they hurt. Everything it throws is announced first: a thin line before a beam, a filling circle before a blow from above.
    /// </summary>
    [DefaultExecutionOrder(100)] // after the body has posed, so a beam leaves the mouth where it is drawn
    public class FoxFire : MonoBehaviour
    {
        public sealed class Beam
        {
            public Vector3 From, To;
            public Func<Vector3> Source;                  // followed while drawn, if set
            public float Width = 0.7f, Power;             // Power 0: only the warning line, 1: full strength
            public int Damage = 26;
            public bool Live, Ended;
        }

        struct Pool { public Vector3 At; public float Radius, Born, Until; }
        struct Mark { public Vector3 At; public float Radius, Born, Due; public int Damage; public bool Falls, Burns; }
        struct Ring { public Vector3 At; public float Radius, Speed, Reach; public int Damage; public bool Met; }

        const float AgainAfter = 0.9f;                    // seconds before the same fire can strike the hero again
        const float PoolHurts = 11f;                      // health each second
        static readonly Color Core = new Color(2.6f, 3.0f, 3.4f), Blue = new Color(0.22f, 0.75f, 2.6f), Danger = new Color(2.2f, 0.22f, 0.16f), Gold = new Color(2.2f, 1.35f, 0.35f);
        static readonly int KindId = Shader.PropertyToID("_Kind"), CoreId = Shader.PropertyToID("_Core"), EdgeId = Shader.PropertyToID("_Edge"),
            AmountId = Shader.PropertyToID("_Amount"), FillId = Shader.PropertyToID("_Fill"), LengthId = Shader.PropertyToID("_Length");
        static Material _material;
        static Mesh _flat, _tube;
        static MaterialPropertyBlock _look;

        readonly List<Beam> _beams = new List<Beam>();
        readonly List<Pool> _pools = new List<Pool>();
        readonly List<Mark> _marks = new List<Mark>();
        readonly List<Ring> _rings = new List<Ring>();
        readonly List<(Vector3 at, float radius, float born)> _pillars = new List<(Vector3, float, float)>();
        readonly RaycastHit[] _hits = new RaycastHit[24];
        Light _glow, _aura;                                // the fire she throws, and the light of her own tails
        AudioSource _beamVoice, _charge;
        AudioSource[] _booms;
        int _boom;
        float _again, _smashAt;

        /// <summary>Who throws it. Strikes are made in this fighter's name.</summary>
        public Fighter By { get; set; }
        /// <summary>How much of its harm gets through. An offering can lower it.</summary>
        public static float Bite = 1f;

        static PlayerController3D Hero => PlayerController3D.Hero;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics() { _material = null; _flat = _tube = null; _look = null; Bite = 1f; }

        void Awake()
        {
            var lamp = new GameObject("FoxGlow");
            lamp.transform.SetParent(transform, false);
            _glow = lamp.AddComponent<Light>();
            _glow.type = LightType.Point; _glow.color = new Color(0.45f, 0.72f, 1f); _glow.range = 22f; _glow.intensity = 0f; _glow.shadows = LightShadows.None;
            var tails = new GameObject("FoxAura");
            tails.transform.SetParent(transform, false);
            _aura = tails.AddComponent<Light>();
            _aura.type = LightType.Point; _aura.color = new Color(0.50f, 0.72f, 1f); _aura.range = 17f; _aura.intensity = 0f; _aura.shadows = LightShadows.None;
            _beamVoice = Voice("FoxBeam", MakeBeam(), true);
            _charge = Voice("FoxCharge", MakeCharge(), false);
            var boom = MakeBoom();
            _booms = new[] { Voice("FoxBoom", boom, false), Voice("FoxBoom", boom, false), Voice("FoxBoom", boom, false) };
        }

        // ---- What she can throw --------------------------------------------------------------------------------

        public Beam Throw(Func<Vector3> source, float width, int damage)
        {
            var beam = new Beam { Source = source, Width = width, Damage = damage };
            _beams.Add(beam);
            return beam;
        }

        public void Burn(Vector3 at, float radius, float seconds)
        {
            if (_pools.Count > 60) _pools.RemoveAt(0);
            _pools.Add(new Pool { At = at, Radius = radius, Born = Time.time, Until = Time.time + seconds });
        }

        /// <summary>A circle that fills, then a pillar of fire from the sky.</summary>
        public void Call(Vector3 at, float radius, float seconds, int damage, bool burns) =>
            _marks.Add(new Mark { At = at, Radius = radius, Born = Time.time, Due = Time.time + seconds, Damage = damage, Falls = true, Burns = burns });

        /// <summary>Only the circle, for a blow she lands with her own body.</summary>
        public void Warn(Vector3 at, float radius, float seconds) => _marks.Add(new Mark { At = at, Radius = radius, Born = Time.time, Due = Time.time + seconds });

        /// <summary>A wave along the ground. Jumping or rolling clears it.</summary>
        public void Shock(Vector3 at, float speed, float reach, int damage) => _rings.Add(new Ring { At = at, Radius = 0.3f, Speed = speed, Reach = reach, Damage = damage });

        /// <summary>Everyone within the radius is struck at once.</summary>
        public void Blast(Vector3 at, float radius, int damage)
        {
            if (Flat(Hero.transform.position - at).magnitude < radius + 0.3f) Hit(damage, Hero.transform.position - at, true);
            BreakableProps.Instance?.Strike(at, Vector3.forward, radius, 180f, 2.5f);
            Boom(at, 0.8f);
        }

        public void PlayCharge(Vector3 at, float seconds)
        {
            _charge.transform.position = at;
            _charge.pitch = 1.4f / Mathf.Max(0.4f, seconds);
            _charge.volume = AudioSynthManager.SfxVolume * 0.8f;
            _charge.Play();
        }

        /// <summary>Puts out the beams and whatever hasn't fallen yet. The ground goes on burning.</summary>
        public void Quench()
        {
            _beams.Clear();
            _marks.Clear();
            _charge.Stop();
        }

        /// <summary>Where a beam sent that way ends: at the first wall, or at its full length. A house is good cover.</summary>
        public Vector3 Reach(Vector3 from, Vector3 to)
        {
            Vector3 way = to - from;
            float length = way.magnitude, closest = length;
            int count = Physics.RaycastNonAlloc(from, way / length, _hits, length, ~0, QueryTriggerInteraction.Ignore);
            for (int i = 0; i < count; i++)
            {
                if (_hits[i].distance >= closest || _hits[i].normal.y > 0.7f) continue; // the ground doesn't stop it
                var c = _hits[i].collider;
                if (c.GetComponentInParent<Fighter>() != null || c.GetComponentInParent<Townsfolk>() != null) continue;
                closest = _hits[i].distance;
            }
            return from + way * (closest / length);
        }

        // ---- Who is hurt ---------------------------------------------------------------------------------------

        static Vector3 Flat(Vector3 v) => new Vector3(v.x, 0f, v.z);

        void Hit(int damage, Vector3 direction, bool heavy)
        {
            if (Time.time < _again || By == null || !Hero.CanBeStruck) return;
            var strike = new Strike { By = By, Damage = Mathf.RoundToInt(damage * Bite), Heavy = heavy, Unblockable = true, Direction = Flat(direction).sqrMagnitude > 0.01f ? Flat(direction).normalized : Vector3.forward };
            if (Hero.ReceiveStrike(strike) != StrikeResult.Evaded) _again = Time.time + AgainAfter;
        }

        void Update()
        {
            float now = Time.time, dt = Time.deltaTime;
            bool paused = dt <= 0f;
            bool roaring = false;
            foreach (var b in _beams) roaring |= b.Live && !b.Ended;
            _beamVoice.volume = Mathf.MoveTowards(_beamVoice.volume, roaring && !paused ? AudioSynthManager.SfxVolume * 0.85f : 0f, Time.unscaledDeltaTime * 5f);
            if (paused || Hero == null) return;
            bool playing = GameLoop.Instance != null && GameLoop.Instance.State == RunState.Running;
            Vector3 hero = Hero.transform.position;

            for (int i = _marks.Count - 1; i >= 0; i--)
            {
                var m = _marks[i];
                if (now < m.Due) continue;
                _marks.RemoveAt(i);
                if (!m.Falls) continue;
                _pillars.Add((m.At, m.Radius, now));
                if (playing) Blast(m.At, m.Radius, m.Damage);
                if (m.Burns) Burn(m.At, m.Radius * 0.8f, 4f);
            }
            _pillars.RemoveAll(p => now - p.born > 0.45f);
            _pools.RemoveAll(p => now > p.Until);
            bool scorched = false;
            foreach (var p in _pools) scorched |= now - p.Born > 0.25f && hero.y - p.At.y < 0.5f && Flat(hero - p.At).magnitude < p.Radius * 0.85f;
            if (scorched && playing) Hero.Scorch(By, PoolHurts * Bite * dt);

            for (int i = _rings.Count - 1; i >= 0; i--)
            {
                var r = _rings[i];
                r.Radius += r.Speed * dt;
                float d = Flat(hero - r.At).magnitude;
                if (playing && !r.Met && Mathf.Abs(d - r.Radius) < 0.45f + r.Speed * dt) // met once: jumped, rolled through or struck
                {
                    r.Met = true;
                    if (hero.y - r.At.y < 0.35f) Hit(r.Damage, hero - r.At, false);
                }
                if (r.Radius > r.Reach) _rings.RemoveAt(i); else _rings[i] = r;
            }

            _beams.RemoveAll(b => b.Ended);
            if (!playing) return;
            foreach (var b in _beams)
            {
                if (!b.Live) continue;
                Vector3 chest = hero + Vector3.up * 0.9f, way = b.To - b.From;
                float at = Mathf.Clamp01(Vector3.Dot(chest - b.From, way) / Mathf.Max(0.01f, way.sqrMagnitude));
                Vector3 off = chest - (b.From + way * at);
                if (Flat(off).magnitude < b.Width + 0.25f && Mathf.Abs(off.y) < b.Width + 0.9f) Hit(b.Damage, hero - b.From, true);
                if (now > _smashAt) { _smashAt = now + 0.12f; BreakableProps.Instance?.Strike(b.To - way.normalized, way.normalized, 2.2f, 180f, 2.5f); }
            }
        }

        // ---- Drawing -------------------------------------------------------------------------------------------

        void LateUpdate()
        {
            float now = Time.time, glow = 0f;
            Vector3 lit = transform.position;
            foreach (var p in _pools)
            {
                float here = Mathf.Clamp01((now - p.Born) * 4f) * Mathf.Clamp01((p.Until - now) * 1.5f);
                DrawFlat(2f, p.At, p.Radius, Core, Blue, here, 0f);
                for (int i = 0; i < 3; i++)
                {
                    float turn = (i * 2.1f + p.At.x + p.At.z) % 6.28f;
                    DrawFlame(p.At + new Vector3(Mathf.Sin(turn), 0f, Mathf.Cos(turn)) * (p.Radius * 0.45f), p.Radius * 1.0f, 1.3f + 0.3f * i, here);
                }
            }
            foreach (var m in _marks) DrawFlat(1f, m.At, m.Radius, Danger, Danger, 1f, Mathf.Clamp01((now - m.Born) / (m.Due - m.Born)));
            foreach (var r in _rings) DrawFlat(3f, r.At, r.Radius, Core, Blue, 1f - 0.6f * r.Radius / r.Reach, 0f);
            foreach (var p in _pillars)
            {
                float left = 1f - (now - p.born) / 0.45f;
                DrawTube(0f, p.at, p.at + Vector3.up * 45f, p.radius * 0.8f * Mathf.Sqrt(left), Core, Blue, 1f);
                glow = Mathf.Max(glow, 30f * left); lit = p.at + Vector3.up * 2f;
            }
            foreach (var b in _beams)
            {
                if (b.Source != null) b.From = b.Source();
                if (!b.Live) { DrawTube(0f, b.From, b.To, 0.07f, Danger, Danger, 0.9f); continue; }
                DrawTube(0f, b.From, b.To, b.Width * b.Power * (1f + 0.06f * Mathf.Sin(now * 60f)), Core, Blue, 1f);
                DrawFlame(b.To + Vector3.down * 0.6f, b.Width * 5f, b.Width * 4f, b.Power);
                glow = Mathf.Max(glow, 30f * b.Power);
                lit = Vector3.MoveTowards(b.To, b.From, 1.2f) + Vector3.up;
                _beamVoice.transform.position = Vector3.Lerp(b.From, b.To, 0.2f);
            }
            if (By != null)
            {
                _aura.transform.position = By.VisualRoot.position + By.transform.rotation * new Vector3(1.5f, 6.5f, 2.5f);
                _aura.intensity = Mathf.MoveTowards(_aura.intensity, By.Health > 0f ? 26f + 4f * Mathf.Sin(now * 5f) : 0f, Time.deltaTime * 30f);
            }
            _glow.transform.position = lit;
            _glow.intensity = Mathf.MoveTowards(_glow.intensity, glow, Time.deltaTime * 160f);
        }

        static bool Ready()
        {
            if (_material != null) return true;
            var shader = Resources.Load<Shader>("Siege/FoxFire");
            if (shader == null) return false;
            _material = new Material(shader);
            _look = new MaterialPropertyBlock();
            _flat = new Mesh { name = "FoxFlat" };
            _flat.SetVertices(new[] { new Vector3(-0.5f, 0f, -0.5f), new Vector3(-0.5f, 0f, 0.5f), new Vector3(0.5f, 0f, 0.5f), new Vector3(0.5f, 0f, -0.5f) });
            _flat.SetNormals(new[] { Vector3.up, Vector3.up, Vector3.up, Vector3.up });
            _flat.SetUVs(0, new[] { new Vector2(0f, 0f), new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(1f, 0f) });
            _flat.SetTriangles(new[] { 0, 1, 2, 0, 2, 3 }, 0);
            const int around = 20;
            var at = new Vector3[(around + 1) * 2]; var normal = new Vector3[at.Length]; var uv = new Vector2[at.Length]; var faces = new int[around * 6];
            for (int i = 0; i <= around; i++)
                for (int e = 0; e < 2; e++)
                {
                    float a = i * Mathf.PI * 2f / around;
                    int v = i * 2 + e;
                    normal[v] = new Vector3(Mathf.Sin(a), Mathf.Cos(a), 0f); at[v] = normal[v] + Vector3.forward * e; uv[v] = new Vector2(i / (float)around, e);
                    if (i < around && e == 0) { int f = i * 6; faces[f] = v; faces[f + 1] = v + 1; faces[f + 2] = v + 2; faces[f + 3] = v + 2; faces[f + 4] = v + 1; faces[f + 5] = v + 3; }
                }
            _tube = new Mesh { name = "FoxTube" };
            _tube.SetVertices(at); _tube.SetNormals(normal); _tube.SetUVs(0, uv); _tube.SetTriangles(faces, 0);
            return true;
        }

        static void Draw(Mesh mesh, Matrix4x4 place, float kind, Color core, Color edge, float amount, float fill, float length)
        {
            _look.SetFloat(KindId, kind); _look.SetColor(CoreId, core); _look.SetColor(EdgeId, edge);
            _look.SetFloat(AmountId, amount); _look.SetFloat(FillId, fill); _look.SetFloat(LengthId, length);
            var how = new RenderParams(_material) { matProps = _look, worldBounds = new Bounds(Vector3.zero, Vector3.one * 400f) };
            Graphics.RenderMesh(how, mesh, 0, place);
        }

        static void DrawFlat(float kind, Vector3 at, float radius, Color core, Color edge, float amount, float fill)
        {
            if (Ready()) Draw(_flat, Matrix4x4.TRS(at + Vector3.up * 0.07f, Quaternion.identity, Vector3.one * (radius * 2f)), kind, core, edge, amount, fill, 1f);
        }

        static void DrawTube(float kind, Vector3 from, Vector3 to, float radius, Color core, Color edge, float amount)
        {
            Vector3 way = to - from;
            if (!Ready() || way.sqrMagnitude < 0.01f) return;
            var turn = Quaternion.LookRotation(way, Mathf.Abs(way.normalized.y) > 0.98f ? Vector3.forward : Vector3.up);
            Draw(_tube, Matrix4x4.TRS(from, turn, new Vector3(radius, radius, way.magnitude)), kind, core, edge, amount, 0f, way.magnitude);
        }

        static void DrawFlame(Vector3 at, float width, float height, float amount)
        {
            if (Ready()) Draw(_flat, Matrix4x4.TRS(at, Quaternion.identity, new Vector3(width, height, 1f)), 4f, Core, Blue, amount, 0f, 1f);
        }

        /// <summary>A column of light that can be seen over the roofs: gold for an offering, blue for where she waits.</summary>
        public static void DrawColumn(Vector3 at, bool offering)
        {
            DrawTube(5f, at, at + Vector3.up * (offering ? 26f : 60f), offering ? 0.45f : 1.6f, Core, offering ? Gold : Blue, 1f);
            DrawFlat(3f, at, offering ? 1.1f : 3f, Core, offering ? Gold : Blue, 0.9f, 0f);
        }

        // ---- Sound ---------------------------------------------------------------------------------------------

        AudioSource Voice(string name, AudioClip clip, bool loop)
        {
            var go = new GameObject(name);
            go.transform.SetParent(transform, false);
            var s = go.AddComponent<AudioSource>();
            s.clip = clip; s.loop = loop; s.playOnAwake = false; s.spatialBlend = 0.8f; s.dopplerLevel = 0f; s.minDistance = 9f; s.maxDistance = 90f; s.volume = 0f;
            if (loop) s.Play();
            return s;
        }

        void Boom(Vector3 at, float gain)
        {
            var s = _booms[_boom++ % _booms.Length];
            s.transform.position = at;
            s.pitch = UnityEngine.Random.Range(0.88f, 1.1f);
            s.volume = AudioSynthManager.SfxVolume * gain;
            s.Play();
        }

        const int Rate = 22050;

        static AudioClip Clip(string name, float[] data)
        {
            var clip = AudioClip.Create(name, data.Length, 1, Rate, false);
            clip.SetData(data, 0);
            return clip;
        }

        /// <summary>A rising whine, so a beam can be heard coming with your back turned.</summary>
        static AudioClip MakeCharge()
        {
            var data = new float[(int)(Rate * 1.4f)];
            float p = 0f;
            for (int i = 0; i < data.Length; i++)
            {
                float u = i / (float)data.Length;
                p += 2f * Mathf.PI * (90f + 620f * u * u) / Rate;
                data[i] = (float)Math.Tanh((Mathf.Sin(p) + 0.5f * Mathf.Sin(p * 2.01f) + 0.35f * Mathf.Sin(p * 0.5f)) * (0.6f + 0.4f * Mathf.Sin(u * u * 260f)) * 1.3f) * u * 0.7f * Mathf.Clamp01((1f - u) * 40f);
            }
            return Clip("FoxCharge", data);
        }

        /// <summary>A roar that loops without a seam: every tone fits the clip a whole number of times, and the noise is blended over its own start.</summary>
        static AudioClip MakeBeam()
        {
            int n = Rate, blend = Rate / 5;
            var rng = new System.Random(7);
            var noise = new float[n + blend];
            float low = 0f;
            for (int i = 0; i < noise.Length; i++) { low = low * 0.86f + ((float)rng.NextDouble() * 2f - 1f) * 0.14f; noise[i] = low * 2.6f; }
            var data = new float[n];
            for (int i = 0; i < n; i++)
            {
                float t = i / (float)Rate * Mathf.PI * 2f, w = i < blend ? Mathf.Lerp(noise[n + i], noise[i], i / (float)blend) : noise[i];
                data[i] = (float)Math.Tanh(w + 0.5f * Mathf.Sin(t * 58f) + 0.35f * Mathf.Sin(t * 116f + Mathf.Sin(t * 7f)) + 0.16f * Mathf.Sin(t * 464f + 2f * Mathf.Sin(t * 11f))) * 0.7f;
            }
            return Clip("FoxBeam", data);
        }

        static AudioClip MakeBoom()
        {
            var data = new float[(int)(Rate * 0.9f)];
            var rng = new System.Random(3);
            float p = 0f, low = 0f;
            for (int i = 0; i < data.Length; i++)
            {
                float u = i / (float)data.Length;
                p += 2f * Mathf.PI * Mathf.Lerp(120f, 34f, Mathf.Sqrt(u)) / Rate;
                low = low * 0.75f + ((float)rng.NextDouble() * 2f - 1f) * 0.25f;
                data[i] = (float)Math.Tanh((Mathf.Sin(p) * 1.4f + low * 1.8f * Mathf.Exp(-u * 9f)) * 1.5f) * Mathf.Exp(-u * 4.5f) * Mathf.Clamp01(i / 60f) * Mathf.Clamp01((1f - u) * 12f) * 0.9f;
            }
            return Clip("FoxBoom", data);
        }
    }
}
