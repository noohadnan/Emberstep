using UnityEngine;

namespace Emberstep
{
    /// <summary>One attack: the weapon travels from (P0, R0) to (P1, R1) in the hero's own space; the body follows the hands.</summary>
    public sealed class Move
    {
        public Vector3 P0, R0, P1, R1;                    // Euler X tips the blade forward, Y swings it sideways
        public float Windup = 0.08f, Swing = 0.15f, Recover = 0.18f;
        public float HitAt = 0.5f;                        // share of the swing at which the first hit lands
        public int Hits = 1;
        public float Range = 2.4f, Arc = 70f, Lunge = 1.4f;
        public int Damage = 20;
        public float GuardDamage = 15f;
        public float OffhandLag = 0.35f;
        public bool Heavy, Slam, Unblockable, Armored;
        public bool Overhead => Mathf.Abs(R1.x - R0.x) > 100f;
        public bool Thrust => Mathf.Abs(R1.x - R0.x) < 15f && Mathf.Abs(R1.y - R0.y) < 15f;
    }

    public struct WeaponPose
    {
        public Vector3 Pos, Rot;
        public WeaponPose(float x, float y, float z, float pitch, float yaw, float roll) { Pos = new Vector3(x, y, z); Rot = new Vector3(pitch, yaw, roll); }
    }

    public sealed class Weapon
    {
        public string Id, Name, Model, ArtName;
        public float Heft = 1f;                           // how much slower the weapon is to start, stop and recover than a bare hand
        public bool Dual;
        public float GripRight = 0.15f, GripLeft = -0.14f, Length = 1.4f;
        public WeaponPose Rest, Ready, Guard;
        public Move[] Lights, Art;
        public Move Heavy, Entry, Peril, Finisher;
        public string TelemetryId => "weapon_" + Id;
        public string DuelPhaseId => "phase_duel_" + Id;
    }

    /// <summary>Every weapon in the courtyard. Both the hero and the duelist fight with these same movesets.</summary>
    public static class Armory
    {
        public static readonly Weapon Greatsword = new Weapon
        {
            Id = "greatsword", Name = "GREATSWORD", Heft = 2.0f, Model = "Hero_Sword", ArtName = "CINDER WAVE", Length = 2.75f,
            Rest = new WeaponPose(0.18f, 1.32f, -0.26f, 22f, 0f, 38f), Ready = new WeaponPose(0.24f, 0.96f, 0.10f, -104f, -28f, 0f), Guard = new WeaponPose(0.34f, 1.10f, 0.46f, 8f, 0f, 62f),
            Lights = new[]
            {
                Slash(86f, -95f, 86f, 105f, 0.10f, 0.18f, 0.20f, 3.2f, 28, 26f),
                Slash(86f, 95f, 86f, -105f, 0.09f, 0.18f, 0.20f, 3.2f, 28, 26f),
                Slash(128f, 75f, 45f, -95f, 0.13f, 0.20f, 0.30f, 3.3f, 40, 34f),
            },
            Heavy = Overhead(0.26f, 0.22f, 0.30f, 4.0f, 95, 60f),
            Art = new[] { With(Overhead(0.34f, 0.20f, 0.36f, 7.0f, 120, 80f), m => { m.Arc = 38f; m.Armored = true; }) },
            Entry = With(Overhead(0.12f, 0.18f, 0.26f, 3.8f, 60, 55f), m => m.Lunge = 2.6f),
            Peril = Thrust(0.30f, 0.20f, 0.45f, 3.4f, 5.0f, true), Finisher = Thrust(0.20f, 0.12f, 0.45f, 3.6f, 3.0f, false),
        };

        public static readonly Weapon Katana = new Weapon
        {
            Id = "katana", Name = "KATANA", Heft = 1.75f, Model = "Hero_Katana", ArtName = "FLASH CUT", GripRight = 0.13f, GripLeft = -0.15f, Length = 1.4f,
            Rest = new WeaponPose(-0.27f, 1.00f, 0.12f, -112f, 0f, 0f), Ready = new WeaponPose(0.07f, 1.02f, 0.38f, 38f, -6f, 0f), Guard = new WeaponPose(0.28f, 1.14f, 0.46f, 12f, 0f, 58f),
            Lights = new[]
            {
                Slash(40f, 70f, 118f, -80f, 0.05f, 0.12f, 0.12f, 2.3f, 20, 14f),
                Slash(118f, -75f, 38f, 85f, 0.05f, 0.12f, 0.12f, 2.3f, 20, 14f),
                Slash(86f, 100f, 86f, -100f, 0.06f, 0.12f, 0.13f, 2.4f, 22, 16f),
                With(Slash(-60f, 0f, 104f, 0f, 0.10f, 0.15f, 0.26f, 2.5f, 36, 28f), m => m.Lunge = 1.8f),
            },
            Heavy = With(Slash(88f, -135f, 84f, 120f, 0.22f, 0.15f, 0.26f, 2.7f, 62, 42f), m => { m.Heavy = true; m.Lunge = 2.6f; }),
            Art = new[] { With(Slash(90f, -150f, 80f, 130f, 0.20f, 0.17f, 0.30f, 2.9f, 95, 55f), m => { m.Heavy = true; m.Armored = true; m.Lunge = 7f; m.Arc = 90f; }) },
            Entry = With(Slash(88f, -140f, 84f, 110f, 0.05f, 0.13f, 0.18f, 2.6f, 34, 40f), m => m.Lunge = 3.4f),
            Peril = Thrust(0.22f, 0.16f, 0.42f, 2.6f, 5.5f, true), Finisher = Thrust(0.16f, 0.10f, 0.42f, 2.8f, 3.5f, false),
        };

        public static readonly Weapon TwinBlades = new Weapon
        {
            Id = "twinblades", Name = "TWIN BLADES", Heft = 1.6f, Model = "Hero_TwinBlade", ArtName = "CROSSWIND", Dual = true, GripRight = 0f, GripLeft = 0f, Length = 0.92f,
            Rest = new WeaponPose(0.28f, 1.00f, 0.02f, -128f, 0f, 0f), Ready = new WeaponPose(0.28f, 1.02f, 0.36f, 46f, -16f, 0f), Guard = new WeaponPose(0.20f, 1.12f, 0.46f, 16f, 0f, 40f),
            Lights = new[]
            {
                Pair(Slash(50f, 85f, 108f, -75f, 0.04f, 0.15f, 0.09f, 1.9f, 11, 8f)),
                Pair(Slash(112f, -60f, 44f, 95f, 0.04f, 0.15f, 0.09f, 1.9f, 11, 8f)),
                Pair(Slash(86f, 100f, 86f, -90f, 0.04f, 0.14f, 0.09f, 2.0f, 12, 8f)),
                With(Pair(Slash(86f, 60f, 86f, -60f, 0.07f, 0.24f, 0.22f, 2.1f, 16, 13f)), m => { m.Arc = 105f; }),
            },
            Heavy = With(Slash(-70f, 24f, 108f, -14f, 0.18f, 0.15f, 0.24f, 2.2f, 54, 48f), m => { m.Heavy = true; m.OffhandLag = 0f; m.Lunge = 2.4f; }),
            Art = new[] { Cross(0.12f, 1f, false), Cross(0.03f, -1f, false), Cross(0.05f, 1f, true) },
            Entry = With(Pair(Slash(86f, 80f, 86f, -80f, 0.05f, 0.18f, 0.14f, 2.1f, 18, 22f)), m => { m.Arc = 105f; m.Lunge = 3.0f; }),
            Peril = With(Slash(-70f, 24f, 108f, -14f, 0.24f, 0.18f, 0.42f, 2.3f, 54, 48f), m => { m.Heavy = true; m.Unblockable = true; m.OffhandLag = 0f; m.Lunge = 5.2f; }),
            Finisher = With(Slash(-70f, 24f, 108f, -14f, 0.16f, 0.12f, 0.40f, 2.6f, 170, 0f), m => { m.Heavy = true; m.OffhandLag = 0f; m.Lunge = 3.5f; m.Armored = true; }),
        };

        public static readonly Weapon Naginata = new Weapon
        {
            Id = "naginata", Name = "NAGINATA", Heft = 1.8f, Model = "Hero_Naginata", ArtName = "PIERCING RAIN", GripRight = -0.08f, GripLeft = -0.60f, Length = 1.62f,
            Rest = new WeaponPose(0.06f, 1.22f, -0.27f, 0f, 0f, 32f), Ready = new WeaponPose(0.12f, 1.12f, 0.42f, 70f, -16f, 0f), Guard = new WeaponPose(-0.10f, 1.28f, 0.48f, 4f, 0f, 66f),
            Lights = new[]
            {
                Slash(80f, 85f, 94f, -85f, 0.10f, 0.17f, 0.16f, 2.9f, 24, 18f),
                Slash(94f, -85f, 80f, 85f, 0.09f, 0.17f, 0.16f, 2.9f, 24, 18f),
                With(Thrust(0.10f, 0.12f, 0.22f, 3.3f, 1.8f, false), m => { m.Heavy = false; m.Armored = false; m.Damage = 34; m.GuardDamage = 26f; }),
            },
            Heavy = With(Slash(86f, 70f, 90f, -70f, 0.24f, 0.30f, 0.26f, 3.1f, 60, 44f), m => { m.Heavy = true; m.Arc = 105f; m.Lunge = 1.0f; }),
            Art = new[] { Rain(0.16f, false), Rain(0.03f, false), Rain(0.03f, false), Rain(0.08f, true) },
            Entry = With(Slash(86f, 80f, 90f, -80f, 0.08f, 0.24f, 0.20f, 3.1f, 36, 38f), m => { m.Arc = 105f; m.Lunge = 1.8f; }),
            Peril = Thrust(0.28f, 0.16f, 0.44f, 3.3f, 5.5f, true), Finisher = Thrust(0.18f, 0.11f, 0.44f, 3.5f, 3.0f, false),
        };

        public static readonly Weapon[] All = { Greatsword, Katana, TwinBlades, Naginata };

        static Move With(Move m, System.Action<Move> change) { change(m); return m; }

        static Move Slash(float pitch0, float yaw0, float pitch1, float yaw1, float windup, float swing, float recover, float range, int damage, float guard) => new Move
        {
            P0 = new Vector3(0f, 1.20f, 0.35f), P1 = new Vector3(0f, 1.18f, 0.42f), R0 = new Vector3(pitch0, yaw0, 0f), R1 = new Vector3(pitch1, yaw1, 0f),
            Windup = windup, Swing = swing, Recover = recover, Range = range, Damage = damage, GuardDamage = guard
        };

        static Move Overhead(float windup, float swing, float recover, float range, int damage, float guard) => new Move
        {
            P0 = new Vector3(0f, 1.28f, 0.10f), P1 = new Vector3(0f, 1.28f, 0.52f), R0 = new Vector3(-135f, 0f, 0f), R1 = new Vector3(102f, 0f, 0f),
            Windup = windup, Swing = swing, Recover = recover, Range = range, Damage = damage, GuardDamage = guard, HitAt = 0.65f, Heavy = true, Slam = true, Arc = 55f
        };

        static Move Thrust(float windup, float swing, float recover, float range, float lunge, bool peril) => new Move
        {
            P0 = new Vector3(0.20f, 1.18f, 0.02f), P1 = new Vector3(0.04f, 1.24f, 0.62f), R0 = new Vector3(86f, -5f, 0f), R1 = new Vector3(90f, 0f, 0f),
            Windup = windup, Swing = swing, Recover = recover, Range = range, Lunge = lunge, Damage = 170, GuardDamage = 45f, Arc = 32f, HitAt = 0.6f, Heavy = true, Unblockable = peril, Armored = true
        };

        static Move Pair(Move m) { m.Hits = 2; m.P0.x = 0.16f; m.P1.x = 0.10f; m.Lunge = 1.7f; return m; }

        static Move Cross(float windup, float side, bool last) => With(Pair(Slash(70f, 95f * side, 100f, -85f * side, windup, 0.18f, last ? 0.30f : 0.02f, 2.2f, last ? 26 : 17, last ? 26f : 14f)),
            m => { m.Arc = 80f; m.Armored = true; m.OffhandLag = 0.2f; m.Heavy = last; });

        static Move Rain(float windup, bool last) => With(Thrust(windup, 0.10f, last ? 0.32f : 0.02f, 3.4f, last ? 2.6f : 1.2f, false),
            m => { m.Damage = last ? 52 : 18; m.GuardDamage = last ? 34f : 12f; m.Heavy = last; });
    }
}
