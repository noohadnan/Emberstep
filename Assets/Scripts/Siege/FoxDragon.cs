using System.Collections;
using UnityEngine;

namespace Emberstep
{
    /// <summary>What her body is doing when she isn't simply prowling or striking with a claw. FoxBody draws it.</summary>
    public enum FoxPose { Prowl, Charge, Beam, Gather, Leap, Hover, Roar, Spent }

    /// <summary>
    /// Tamamo, the nine-tailed dragon: the only enemy of the last night. She fights in three stages and in three parts of the town.
    /// Claws can be parried. Everything else has to be outrun, rolled through, jumped, or waited out behind a house.
    /// After each great attack she has to catch her breath, and that is the time to strike.
    /// </summary>
    public class FoxDragon : Demon
    {
        enum Deed { None, Claws, Tail, Sweep, Pounce, Pillars, Chase, Wheel }

        public const int Stages = 3;
        const float Back = 3.0f, Front = 4.4f, Girth = 1.25f; // how far her body reaches from where she stands
        const float StageSeconds = 40f;                   // she won't wait for the hero longer than this

        static readonly Move ClawLeft = new Move { Clip = "claw_l", Swing = 0.34f, Range = 6.3f, Lunge = 3.5f, Damage = 20, GuardDamage = 30f, Arc = 52f },
            ClawRight = new Move { Clip = "claw_r", Swing = 0.34f, Range = 6.3f, Lunge = 3.5f, Damage = 20, GuardDamage = 30f, Arc = 52f },
            Bite = new Move { Clip = "bite", Swing = 0.38f, Range = 6.9f, Lunge = 4.5f, Damage = 30, GuardDamage = 48f, Arc = 36f, HitAt = 0.55f, Heavy = true },
            TailSweep = new Move { Clip = "tail", Swing = 0.75f, Range = 8.0f, Lunge = 0f, Damage = 26, GuardDamage = 44f, Arc = 180f, HitAt = 0.45f, Heavy = true, Unblockable = true };
        // Where the second stage may be fought. The third is always in the plaza, the widest place in town
        static readonly Vector3[] Grounds = { new Vector3(36f, 0.05f, 2f), new Vector3(-44f, 0.05f, 0f), new Vector3(0f, 0.05f, 56f) };
        static readonly Vector3 Plaza = new Vector3(0f, 0.05f, 0f);

        FoxFire _fire;
        FoxBody _look;
        Deed _last;
        bool _busy, _changing;
        float _wait = 1.2f, _side = 1f, _call = 4f, _lost;
        Vector3 _heroWas, _heroGoes;

        public int Stage { get; private set; } = 1;
        public FoxPose Pose { get; private set; }
        /// <summary>How high she is above the ground.</summary>
        public float Lift { get; private set; }
        /// <summary>0 as she leaves the ground, 1 as she lands.</summary>
        public float LeapProgress { get; private set; }
        /// <summary>What her head is turned to while she breathes fire.</summary>
        public Vector3 Aim { get; private set; }
        /// <summary>Where she has gone to wait, while the hero still has to get there.</summary>
        public Vector3? Waiting { get; private set; }

        static PlayerController3D Hero => PlayerController3D.Hero;
        static SiegeDirector Siege => SiegeDirector.Instance;
        public override bool CanBeStruck => base.CanBeStruck && Lift < 1.5f && !_changing;
        protected override float StaggerSeconds => 4.2f;
        float HeroGap => Vector3.ProjectOnPlane(Hero.transform.position - transform.position, Vector3.up).magnitude;

        /// <summary>The point of her long body nearest to someone, so a blow to the head or the haunches counts.</summary>
        public override Vector3 NearestTo(Vector3 from, out float girth)
        {
            girth = Girth;
            Vector3 ahead = transform.forward;
            return transform.position + ahead * Mathf.Clamp(Vector3.Dot(from - transform.position, ahead), -Back, Front);
        }

        protected override void Awake()
        {
            base.Awake();
            _look = GetComponentInChildren<FoxBody>(true);
            _fire = new GameObject("FoxFire").AddComponent<FoxFire>();
            _fire.transform.SetParent(transform.parent, false);
            _fire.By = this;
            _heroWas = Hero.transform.position;
        }

        void OnDestroy()
        {
            if (_fire != null) Destroy(_fire.gameObject);
        }

        protected override void Place()
        {
            _body.localPosition = Vector3.up * (Rising ? 30f * (1f - Presence) * (1f - Presence) : Lift);
        }

        protected override void Update()
        {
            UpdateSecondary();
            if (Time.deltaTime > 0f)
            {
                _heroGoes = Vector3.Lerp(_heroGoes, Vector3.ProjectOnPlane(Hero.transform.position - _heroWas, Vector3.up) / Time.deltaTime, 1f - Mathf.Exp(-8f * Time.deltaTime));
                _heroWas = Hero.transform.position;
            }
            if (!Playing || Health <= 0f) { _stride = Vector3.zero; return; }
            if (Arriving())
            {
                if (Rising) return;
                Land(1.6f);
                Siege.Say("TAMAMO, THE NINE-TAILED DRAGON", 3f);
            }
            if (_busy && (CurrentAction == HeroActionState.Stagger || CurrentAction == HeroActionState.Hurt)) Stopped();
            Place();
            if (Waiting.HasValue) FoxFire.DrawColumn(Waiting.Value, false);

            Vector3 wish = Vector3.zero;
            if (Free && !_busy)
            {
                Pose = FoxPose.Prowl;
                if (Hero.CanBeStruck) wish = Prowl();
                if (Free && !_busy) FaceToward(Hero.transform, turnSpeed * (Stage == 3 ? 1.3f : 1f));
            }
            if (_cc.enabled) Motor(wish);
            if (Free) CurrentAction = _stride.sqrMagnitude > 0.1f ? HeroActionState.Run : HeroActionState.Idle;
        }

        // ---- Deciding ------------------------------------------------------------------------------------------

        Vector3 Prowl()
        {
            _wait -= Time.deltaTime;
            float d = HeroGap;
            Vector3 to = Vector3.ProjectOnPlane(Hero.transform.position - transform.position, Vector3.up).normalized;
            float off = Vector3.Angle(transform.forward, to);
            if (_wait <= 0f) { Choose(d, off); return Vector3.zero; }
            if (d > 9f) return to * Kind.Run;
            if (d > 6f) return to * Kind.Walk + Vector3.Cross(Vector3.up, to) * (_side * Kind.Circle);
            return Vector3.Cross(Vector3.up, to) * (_side * Kind.Circle);
        }

        void Choose(float d, float off)
        {
            bool seen = Clear(transform.position, Hero.transform.position);
            var next = Deed.None;
            float best = 0f;
            void Consider(Deed deed, float weight)
            {
                float roll = weight * Random.value * (deed == _last ? 0.25f : 1f);
                if (roll > best) { best = roll; next = deed; }
            }
            if (!seen || d > 20f) { Consider(Deed.Pounce, 3f); Consider(Deed.Pillars, 2f); if (Stage > 1) Consider(Deed.Chase, 1.5f); }
            else if (d < 7.5f)
            {
                if (off < 55f) Consider(Deed.Claws, 5f); else Consider(Deed.Tail, 5f);
                Consider(Deed.Tail, 1f); Consider(Deed.Pounce, 1.2f); Consider(Deed.Sweep, 1.2f);
                if (Stage > 1) Consider(Deed.Pillars, 1.2f);
                if (Stage > 2) Consider(Deed.Wheel, 2f);
            }
            else
            {
                Consider(Deed.Sweep, 3f); Consider(Deed.Pounce, 3f);
                if (Stage > 1) { Consider(Deed.Chase, 2.6f); Consider(Deed.Pillars, 2f); }
                if (Stage > 2) Consider(Deed.Wheel, 2.4f);
            }
            _last = next;
            _side = Random.value < 0.5f ? -1f : 1f;
            StartCoroutine(Do(next));
        }

        IEnumerator Do(Deed deed)
        {
            _busy = true;
            switch (deed)
            {
                case Deed.Claws: yield return Claws(); break;
                case Deed.Tail: yield return Blow(TailSweep, 0.75f, 0.9f); break;
                case Deed.Sweep: yield return Sweep(); break;
                case Deed.Pounce: yield return Pounces(Stage == 3 ? 3 : Stage == 2 && Random.value < 0.5f ? 2 : 1); break;
                case Deed.Pillars: yield return Pillars(); break;
                case Deed.Chase: yield return Chase(); break;
                case Deed.Wheel: yield return Wheel(); break;
            }
            Finish(Stage == 3 ? 0.5f : 0.9f);
        }

        void Cast(FoxPose pose)
        {
            CurrentAction = HeroActionState.Cast;
            Pose = pose;
        }

        void Finish(float wait)
        {
            _busy = false;
            _wait = Random.Range(wait, wait + 0.9f);
            if (CurrentAction == HeroActionState.Cast) EndAction();
        }

        /// <summary>A broken guard or a parry cut her short.</summary>
        void Stopped()
        {
            _busy = false;
            _wait = 0.7f;
            Lift = 0f;
            _cc.enabled = true;
            Pose = FoxPose.Spent;
            _fire.Quench();
        }

        /// <summary>She stands with her head low and her guard open.</summary>
        IEnumerator CatchBreath(float seconds)
        {
            Cast(FoxPose.Spent);
            yield return new WaitForSeconds(seconds);
        }

        // ---- With her own body ---------------------------------------------------------------------------------

        IEnumerator Blow(Move m, float windup, float recover)
        {
            Pose = FoxPose.Prowl;
            Announce(m);
            yield return Attack(m, windup, recover);
        }

        IEnumerator Claws()
        {
            int blows = Random.Range(2, Stage + 2);
            for (int i = 0; i < blows; i++)
            {
                bool last = i == blows - 1;
                yield return Blow(last && Random.value < 0.5f ? Bite : i % 2 == 0 ? ClawLeft : ClawRight, i == 0 ? 0.72f : 0.46f, last ? 1.3f : 0.10f);
                if (HeroGap > 9f) break;
            }
        }

        /// <summary>Through the air onto the hero. The circle shows where; the wave after it has to be jumped.</summary>
        IEnumerator Pounces(int count)
        {
            for (int i = 0; i < count; i++)
            {
                Cast(FoxPose.Gather);
                if (i == 0) Cry(DemonCry.Attack);
                for (float t = 0f; t < (i == 0 ? 0.65f : 0.35f); t += Time.deltaTime) { FaceToward(Hero.transform, 7f); yield return null; }
                Vector3 to = Hero.transform.position + Vector3.ClampMagnitude(_heroGoes, 4f) * 0.5f;
                if (!Open(to, out to)) break;
                float seconds = Mathf.Clamp(Vector3.Distance(transform.position, to) / 17f, 0.75f, 1.5f);
                _fire.Warn(to, 3.9f, seconds);
                yield return Fly(to, 4.5f + seconds * 3f, seconds, FoxPose.Leap);
                Land(1f);
                _fire.Blast(to, 3.9f, 25);
                _fire.Shock(to, 7.5f, 14f, 12);
                if (Stage > 1) _fire.Burn(to, 2.6f, 5f);
            }
            yield return CatchBreath(Stage == 3 ? 1.5f : 1.7f);
        }

        IEnumerator Fly(Vector3 to, float height, float seconds, FoxPose pose)
        {
            Cast(pose);
            Vector3 from = transform.position;
            float start = Lift;
            _cc.enabled = false; // over the roofs
            for (float t = 0f; t < 1f; t += Time.deltaTime / seconds)
            {
                LeapProgress = t;
                transform.position = Vector3.Lerp(from, to, t);
                Lift = Mathf.Lerp(start, 0f, t) + height * Mathf.Sin(Mathf.PI * t);
                FaceDirection(to - from, 9f);
                yield return null;
            }
            Lift = 0f;
            transform.position = to;
            _cc.enabled = true;
            _velocity = _stride = Vector3.zero;
        }

        void Land(float force)
        {
            GameLoop.Instance.NotifyHeavyGroundSlam(transform.position + Vector3.up * 0.1f);
            AudioSynthManager.Instance?.PlayHeavyGroundImpact();
            BreakableProps.Instance?.Strike(transform.position, transform.forward, 5f * force, 180f, 2.5f);
        }

        // ---- With her fire -------------------------------------------------------------------------------------

        Vector3 Mouth() => _look.Mouth;
        static Vector3 Turned(float degrees) => Quaternion.Euler(0f, degrees, 0f) * Vector3.forward;

        IEnumerator Charge(float seconds)
        {
            Cast(FoxPose.Charge);
            _fire.PlayCharge(Chest, seconds);
            GameLoop.Instance.Notify(CombatMoment.Peril, Mouth());
            for (float t = 0f; t < seconds; t += Time.deltaTime)
            {
                Aim = Hero.transform.position + Vector3.up;
                FaceToward(Hero.transform, 4f);
                yield return null;
            }
        }

        /// <summary>A beam along the ground, drawn across everything in front of her. In the last stage it comes back again.</summary>
        IEnumerator Sweep()
        {
            yield return Charge(Stage == 3 ? 0.55f : 0.8f);
            const float wide = 58f;
            float middle = transform.eulerAngles.y, side = _side;
            var beam = _fire.Throw(Mouth, 0.75f, 28);
            void Point(float angle)
            {
                Vector3 way = Turned(middle + angle);
                transform.rotation = Quaternion.Euler(0f, middle + angle * 0.55f, 0f);
                Vector3 far = transform.position + way * 48f + Vector3.up * 0.9f;
                Aim = far;
                beam.To = _fire.Reach(Mouth(), far);
            }
            Cast(FoxPose.Beam);
            for (float t = 0f; t < 1f; t += Time.deltaTime / 0.65f) { Point(-side * wide); yield return null; } // the thin line shows where it starts
            Cry(DemonCry.Howl);
            beam.Live = true;
            float scorch = 0f;
            for (int pass = 0; pass < (Stage == 3 ? 2 : 1); pass++)
            {
                float way = pass == 0 ? side : -side, seconds = pass == 0 ? 2.0f : 1.5f;
                for (float t = 0f; t < 1f; t += Time.deltaTime / seconds)
                {
                    beam.Power = Mathf.MoveTowards(beam.Power, 1f, Time.deltaTime * 8f);
                    Point(Mathf.Lerp(-way * wide, way * wide, t));
                    scorch -= Time.deltaTime;
                    if (scorch <= 0f) { scorch = 0.22f; _fire.Burn(Ground(beam.To), 1.3f, 3.5f); }
                    yield return null;
                }
            }
            beam.Ended = true;
            yield return CatchBreath(2.3f);
        }

        /// <summary>She rises over the roofs and drives a beam after the hero, a little slower than they can run.</summary>
        IEnumerator Chase()
        {
            Cast(FoxPose.Hover);
            Cry(DemonCry.Attack);
            _fire.PlayCharge(Chest, 1.2f);
            _cc.enabled = false;
            Aim = Hero.transform.position;
            for (float t = 0f; t < 1f; t += Time.deltaTime / 0.9f) { Lift = Mathf.SmoothStep(0f, 8f, t); FaceToward(Hero.transform, 5f); Aim = Hero.transform.position; yield return null; }
            GameLoop.Instance.Notify(CombatMoment.Peril, Mouth());
            Vector3 near = Vector3.ProjectOnPlane(transform.position - Hero.transform.position, Vector3.up), at = Ground(Hero.transform.position + Vector3.ClampMagnitude(near, 5f)), burnt = at;
            var beam = _fire.Throw(Mouth, 0.8f, 24);
            for (float t = 0f; t < 1f; t += Time.deltaTime / 0.5f) { Aim = at; beam.To = _fire.Reach(Mouth(), at); yield return null; }
            beam.Live = true;
            float speed = Stage == 3 ? 4.1f : 3.7f;
            for (float t = 0f; t < 1f; t += Time.deltaTime / 4.6f)
            {
                beam.Power = Mathf.MoveTowards(beam.Power, 1f, Time.deltaTime * 8f);
                at = Vector3.MoveTowards(at, Ground(Hero.transform.position), speed * Time.deltaTime);
                Aim = at;
                beam.To = _fire.Reach(Mouth(), at);
                if ((at - burnt).sqrMagnitude > 2f) { burnt = at; if ((beam.To - at).sqrMagnitude < 1f) _fire.Burn(at, 1.2f, 4f); }
                FaceToward(Hero.transform, 3f);
                yield return null;
            }
            beam.Ended = true;
            if (Open(transform.position, out var down)) yield return Fly(down, 0f, 0.7f, FoxPose.Leap);
            Lift = 0f;
            _cc.enabled = true;
            Land(1f);
            yield return CatchBreath(2.6f);
        }

        /// <summary>One pillar from the sky for every tail. Half fall where the hero is, half where they are going.</summary>
        IEnumerator Pillars()
        {
            Cast(FoxPose.Roar);
            Cry(DemonCry.Howl);
            yield return new WaitForSeconds(0.7f);
            for (int i = 0; i < 9; i++)
            {
                CallPillar(i % 2 == 0 ? 0f : 0.8f, Stage == 3);
                yield return new WaitForSeconds(Stage == 3 ? 0.30f : 0.38f);
            }
            yield return CatchBreath(1.9f);
        }

        void CallPillar(float ahead, bool burns) => _fire.Call(Ground(Hero.transform.position + Vector3.ClampMagnitude(_heroGoes, 5f) * ahead), 1.7f, 0.95f, 22, burns);

        /// <summary>Nine beams at once, like the spokes of a wheel. The hero has to walk round with them, and then back.</summary>
        IEnumerator Wheel()
        {
            Cast(FoxPose.Roar);
            _fire.PlayCharge(Chest, 1.3f);
            GameLoop.Instance.Notify(CombatMoment.Peril, Chest);
            var beams = new FoxFire.Beam[9];
            float angle = Random.value * 40f, turn = _side;
            for (int i = 0; i < beams.Length; i++) beams[i] = _fire.Throw(null, 0.42f, 20);
            void Point()
            {
                Vector3 hub = transform.position + Vector3.up * 1.0f;
                for (int i = 0; i < beams.Length; i++)
                {
                    Vector3 way = Turned(angle + i * 40f);
                    beams[i].From = hub + way * 1.6f;
                    beams[i].To = _fire.Reach(beams[i].From, hub + way * 21f);
                }
            }
            for (float t = 0f; t < 1.3f; t += Time.deltaTime) { Point(); yield return null; }
            Cry(DemonCry.Howl);
            foreach (var b in beams) b.Live = true;
            for (float t = 0f; t < 5.6f; t += Time.deltaTime)
            {
                float pace = Mathf.Clamp(Mathf.Abs(t - 2.8f) * 3f, 0f, 1f); // slows, stops and turns back half way
                angle += turn * (t < 2.8f ? 1f : -1f) * 24f * pace * Time.deltaTime;
                foreach (var b in beams) b.Power = Mathf.MoveTowards(b.Power, 1f, Time.deltaTime * 6f);
                Point();
                yield return null;
            }
            foreach (var b in beams) b.Ended = true;
            yield return CatchBreath(3.0f);
        }

        // ---- Stages --------------------------------------------------------------------------------------------

        /// <summary>She sets the ground alight and flies to another part of the town. The hero has to follow.</summary>
        IEnumerator Leave()
        {
            _busy = _changing = true;
            _fire.Quench();
            Stage++;
            Cast(FoxPose.Roar);
            Cry(DemonCry.Howl);
            Steady();
            yield return new WaitForSeconds(0.9f);
            Vector3 from = transform.position, to = Stage == Stages ? Plaza : Grounds[0];
            if (Stage < Stages)
            {
                float nearest = float.MaxValue;
                foreach (var g in Grounds) { float d = (g - Hero.transform.position).magnitude; if (d > 24f && d < nearest) { nearest = d; to = g; } }
            }
            Open(to, out to);
            _fire.Shock(from, 9f, 16f, 14);
            for (int i = 0; i < 14; i++)
            {
                Vector3 at = from + Turned(i * 137.5f) * (1.5f + i * 0.55f);
                if (TownPaths.Instance.IsWalkable(at)) _fire.Burn(Ground(at), 1.9f, 22f);
            }
            Siege.Entered(this);
            string place = Stage == Stages ? "THE PLAZA" : to.x > 20f ? "THE DOJO QUARTER" : to.x < -20f ? "THE BAZAAR" : "THE SHRINE";
            Siege.Say("SHE FLIES TO " + place + "  ·  FOLLOW HER", 4f);
            Waiting = to;
            yield return Fly(to, 16f, Mathf.Clamp(Vector3.Distance(from, to) / 20f, 1.4f, 3.2f), FoxPose.Hover);
            Land(1.4f);

            // While she waits the sky keeps the hero running
            Cast(FoxPose.Roar);
            _lost = 0f;
            _call = 1.5f;
            while (HeroGap > 15f && _lost < StageSeconds)
            {
                _lost += Time.deltaTime;
                _call -= Time.deltaTime;
                if (_call <= 0f) { _call = 1.8f; CallPillar(0.3f, false); }
                FaceToward(Hero.transform, 4f);
                Pose = _lost < 1.5f ? FoxPose.Roar : FoxPose.Prowl;
                yield return null;
            }
            Waiting = null;
            Cast(FoxPose.Roar);
            Cry(DemonCry.Howl);
            Siege.Say(Stage == Stages ? "ALL NINE TAILS BURN" : "HER FIRE WAKES", 2.2f);
            yield return new WaitForSeconds(1.0f);
            _changing = false;
            Finish(0.3f);
        }

        protected override void OnHurt(in Strike s)
        {
            float floor = Stage < Stages ? maxHealth * (1f - Stage / (float)Stages) : 0f;
            bool change = Stage < Stages && Health <= floor;
            if (change) Health = floor; // one great blow can't skip a stage
            base.OnHurt(s);
            if (!change) return;
            Interrupt();
            Stopped();
            StartCoroutine(Leave());
        }

        protected override Vector3 WoundAt(in Strike s)
        {
            Vector3 from = s.By != null ? s.By.transform.position : transform.position, near = NearestTo(from, out float girth);
            return near + Vector3.ProjectOnPlane(from - near, Vector3.up).normalized * girth + Vector3.up * 1.5f;
        }

        protected override void OnKilled()
        {
            _fire.Quench();
            Lift = 0f;
            FeelAndVfxManager.Instance?.SlowMotion(0.25f, 0.9f);
            base.OnKilled();
        }

        // ---- Ground --------------------------------------------------------------------------------------------

        static Vector3 Ground(Vector3 at) => new Vector3(at.x, 0.05f, at.z);

        static bool Clear(Vector3 from, Vector3 to)
        {
            float d = Vector3.Distance(from, to);
            for (float at = 0.5f; at < d - 1.5f; at += 0.7f) if (!TownPaths.Instance.IsWalkable(Vector3.Lerp(from, to, at / d))) return false;
            return true;
        }

        /// <summary>The nearest place where she has room to stand.</summary>
        public static bool Open(Vector3 near, out Vector3 place)
        {
            foreach (float room in new[] { 2.3f, 1.5f })
                for (float r = 0f; r < 16f; r += 1.2f)
                    for (int i = 0; i < (r == 0f ? 1 : 14); i++)
                    {
                        place = Ground(near + Turned(i * 360f / 14f + r * 20f) * r);
                        if (place.magnitude > 86f || !TownPaths.Instance.IsWalkable(place)) continue;
                        bool open = true;
                        for (int a = 0; a < 8 && open; a++) open = TownPaths.Instance.IsWalkable(place + Turned(a * 45f) * room);
                        if (open) return true;
                    }
            place = Ground(near);
            return false;
        }
    }
}
