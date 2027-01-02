using UnityEngine;

namespace Emberstep
{
    /// <summary>One attack: which generated movement it plays, and the timing, reach and damage the game gives it.</summary>
    public sealed class Move
    {
        public string Clip;                               // see ATTACKS in ArtSource/soma.py
        public float Windup = 0.08f, Swing = 0.15f, Recover = 0.18f;
        public float HitAt = 0.5f;                        // expected contact for glints and footwork, actual contact follows the blade
        public int Hits = 1;
        public float Range = 2.4f, Arc = 70f, Lunge = 1.4f;
        public int Damage = 20;
        public float GuardDamage = 15f;
        public bool Heavy, Slam, Unblockable, Armored;
        public bool Sunfall, Flash, SilentImpact;
        public bool Falling;                              // carries on from a plunge with the weapon already raised
    }

    public struct WeaponPose
    {
        public Vector3 Pos, Rot;
        public WeaponPose(float x, float y, float z, float pitch, float yaw, float roll) { Pos = new Vector3(x, y, z); Rot = new Vector3(pitch, yaw, roll); }
    }

    public sealed class Weapon
    {
        public string Id, Name, Model, ArtName;
        public string MotionId;                           // the two letters its generated movements start with
        public float Heft = 1f;                           // how much slower the weapon is to start, stop and recover than a bare hand
        public bool Dual;
        public float GripRight = 0.15f, GripLeft = -0.14f, Length = 1.4f, Butt = 0.5f; // Butt: how far the handle runs on below the hilt
        public WeaponPose Rest;                           // carried on the back or hip when it is put away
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
            Id = "greatsword", Name = "GREATSWORD", Heft = 2.0f, Model = "Hero_Sword", MotionId = "gs", ArtName = "CINDER WAVE", GripRight = -0.16f, GripLeft = -0.44f, Length = 2.75f, Butt = 0.58f,
            Rest = new WeaponPose(0.18f, 1.30f, -0.25f, -4f, 0f, 38f),
            Lights = new[]
            {
                // Heaved off the shoulder, dragged round by its own weight, slow to stop. Each blow lands harder for it
                Slash("gs_2", 0.24f, 0.24f, 0.36f, 3.2f, 44, 38f),
                Slash("gs_1", 0.23f, 0.24f, 0.36f, 3.2f, 44, 38f),
                Slash("gs_3", 0.30f, 0.27f, 0.44f, 3.3f, 62, 50f),
            },
            Heavy = Overhead("gs_over", 0.44f, 0.26f, 0.50f, 4.0f, 130, 75f),
            Art = new[] { With(Overhead("gs_over", 0.48f, 0.24f, 0.52f, 7.0f, 150, 90f), m => { m.Arc = 38f; m.Armored = true; }) },
            Entry = With(Overhead("gs_over", 0.22f, 0.22f, 0.40f, 3.8f, 72, 60f), m => m.Lunge = 2.6f),
            Peril = Thrust("gs_thrust", 0.42f, 0.23f, 0.50f, 3.4f, 5.0f, true), Finisher = Thrust("gs_thrust", 0.30f, 0.16f, 0.50f, 3.6f, 3.0f, false),
        };

        public static readonly Weapon Katana = new Weapon
        {
            Id = "katana", Name = "KATANA", Heft = 1.75f, Model = "Hero_Katana", MotionId = "kt", ArtName = "FLASH CUT", GripRight = -0.06f, GripLeft = -0.34f, Length = 1.4f,
            Rest = new WeaponPose(-0.27f, 1.00f, 0.12f, -112f, 0f, 0f),
            Lights = new[]
            {
                Slash("kt_1", 0.05f, 0.12f, 0.12f, 2.3f, 20, 14f),
                Slash("kt_2", 0.05f, 0.12f, 0.12f, 2.3f, 20, 14f),
                Slash("kt_3", 0.06f, 0.12f, 0.13f, 2.4f, 22, 16f),
                With(Slash("kt_over", 0.10f, 0.15f, 0.26f, 2.5f, 36, 28f), m => m.Lunge = 1.8f),
            },
            Heavy = With(Slash("kt_dash", 0.22f, 0.15f, 0.26f, 2.7f, 62, 42f), m => { m.Heavy = true; m.Lunge = 2.6f; }),
            Art = new[] { With(Slash("kt_dash", 0.20f, 0.17f, 0.30f, 2.9f, 95, 55f), m => { m.Heavy = true; m.Armored = true; m.Lunge = 7f; m.Arc = 90f; }) },
            Entry = With(Slash("kt_dash", 0.05f, 0.13f, 0.18f, 2.6f, 34, 40f), m => m.Lunge = 3.4f),
            Peril = Thrust("kt_thrust", 0.22f, 0.16f, 0.42f, 2.6f, 5.5f, true), Finisher = Thrust("kt_thrust", 0.16f, 0.10f, 0.42f, 2.8f, 3.5f, false),
        };

        public static readonly Weapon TwinBlades = new Weapon
        {
            Id = "twinblades", Name = "TWIN BLADES", Heft = 1.6f, Model = "Hero_TwinBlade", MotionId = "tb", ArtName = "CROSSWIND", Dual = true, GripRight = 0f, GripLeft = 0f, Length = 0.92f, Butt = 0.37f,
            Rest = new WeaponPose(0.28f, 1.00f, 0.02f, -128f, 0f, 0f),
            Lights = new[]
            {
                Pair(Slash("tb_1", 0.04f, 0.15f, 0.09f, 1.9f, 11, 8f)),
                Pair(Slash("tb_2", 0.04f, 0.15f, 0.09f, 1.9f, 11, 8f)),
                Pair(Slash("tb_3", 0.04f, 0.14f, 0.09f, 2.0f, 12, 8f)),
                With(Pair(Slash("tb_4", 0.07f, 0.24f, 0.22f, 2.1f, 16, 13f)), m => { m.Arc = 105f; }),
            },
            Heavy = With(Slash("tb_over", 0.18f, 0.15f, 0.24f, 2.2f, 54, 48f), m => { m.Heavy = true; m.Lunge = 2.4f; }),
            Art = new[] { Cross("tb_cross", 0.12f, false), Cross("tb_2", 0.03f, false), Cross("tb_cross", 0.05f, true) },
            Entry = With(Pair(Slash("tb_4", 0.05f, 0.18f, 0.14f, 2.1f, 18, 22f)), m => { m.Arc = 105f; m.Lunge = 3.0f; }),
            Peril = With(Slash("tb_over", 0.24f, 0.18f, 0.42f, 2.3f, 54, 48f), m => { m.Heavy = true; m.Unblockable = true; m.Lunge = 5.2f; }),
            Finisher = With(Slash("tb_over", 0.16f, 0.12f, 0.40f, 2.6f, 170, 0f), m => { m.Heavy = true; m.Lunge = 3.5f; m.Armored = true; }),
        };

        public static readonly Weapon Naginata = new Weapon
        {
            Id = "naginata", Name = "NAGINATA", Heft = 1.8f, Model = "Hero_Naginata", MotionId = "ng", ArtName = "PIERCING RAIN", GripRight = -0.08f, GripLeft = -0.60f, Length = 1.62f, Butt = 1.16f,
            Rest = new WeaponPose(0.06f, 1.22f, -0.27f, 0f, 0f, 32f),
            Lights = new[]
            {
                Slash("ng_1", 0.10f, 0.17f, 0.16f, 2.9f, 24, 18f),
                Slash("ng_2", 0.09f, 0.17f, 0.16f, 2.9f, 24, 18f),
                With(Thrust("ng_thrust", 0.10f, 0.12f, 0.22f, 3.3f, 1.8f, false), m => { m.Heavy = false; m.Armored = false; m.Damage = 34; m.GuardDamage = 26f; }),
            },
            Heavy = With(Slash("ng_sweep", 0.24f, 0.30f, 0.26f, 3.1f, 60, 44f), m => { m.Heavy = true; m.Arc = 105f; m.Lunge = 1.85f; }),
            Art = new[] { Rain(0.16f, false), Rain(0.03f, false), Rain(0.03f, false), Rain(0.08f, true) },
            Entry = With(Slash("ng_sweep", 0.08f, 0.24f, 0.20f, 3.1f, 36, 38f), m => { m.Arc = 105f; m.Lunge = 1.8f; }),
            Peril = Thrust("ng_thrust", 0.28f, 0.16f, 0.44f, 3.3f, 5.5f, true), Finisher = Thrust("ng_thrust", 0.18f, 0.11f, 0.44f, 3.5f, 3.0f, false),
        };

        public static readonly Weapon[] All = { Greatsword, Katana, TwinBlades, Naginata };

        static Move With(Move m, System.Action<Move> change) { change(m); return m; }

        static Move Slash(string clip, float windup, float swing, float recover, float range, int damage, float guard) => new Move
        {
            Clip = clip, Windup = windup, Swing = swing, Recover = recover, Range = range, Damage = damage, GuardDamage = guard
        };

        static Move Overhead(string clip, float windup, float swing, float recover, float range, int damage, float guard) => new Move
        {
            Clip = clip, Windup = windup, Swing = swing, Recover = recover, Range = range, Damage = damage, GuardDamage = guard, HitAt = 0.82f, Heavy = true, Slam = true, Arc = 55f
        };

        static Move Thrust(string clip, float windup, float swing, float recover, float range, float lunge, bool peril) => new Move
        {
            Clip = clip, Windup = windup, Swing = swing, Recover = recover, Range = range, Lunge = lunge, Damage = 170, GuardDamage = 45f, Arc = 32f, HitAt = 0.6f, Heavy = true, Unblockable = peril, Armored = true
        };

        static Move Pair(Move m) { m.Hits = 2; m.Lunge = 1.7f; return m; }

        static Move Cross(string clip, float windup, bool last) => With(Pair(Slash(clip, windup, 0.18f, last ? 0.30f : 0.02f, 2.2f, last ? 26 : 17, last ? 26f : 14f)),
            m => { m.Arc = 80f; m.Armored = true; m.Heavy = last; });

        static Move Rain(float windup, bool last) => With(Thrust("ng_thrust", windup, 0.10f, last ? 0.32f : 0.02f, 3.4f, last ? 2.6f : 1.2f, false),
            m => { m.Damage = last ? 52 : 18; m.GuardDamage = last ? 34f : 12f; m.Heavy = last; });
    }
}
