namespace Emberstep
{
    /// <summary>
    /// What sets one kind of demon apart: its model, size, strength, pace, blows and one trick.
    /// One new kind joins the horde every night. All of them fight through the same Demon.
    /// </summary>
    public sealed class DemonKind
    {
        public enum Entrance { Ground, Sky, Mist }

        public string Model, Name, Stance = "ready_tb";
        public float Size = 1f, Radius = 0.36f, Height = 1.7f;
        public float Health = 70f, Guard = 55f;
        public int Poise;                                 // 0: any hit stops it, 1: only heavy ones do, 2: only a broken guard does
        public float Walk = 1.9f, Run = 2.7f, Circle = 0.8f, Turn = 5f, Pickup = 9f;
        public float Reach = 3.0f, Ring = 3.3f;           // it strikes from closer than Reach, and waits its turn at Ring
        public float Windup = 0.75f, RestMin = 1.4f, RestMax = 3.0f;
        public int MoreBlows = 1;                         // most blows that can follow the first in one string
        public float MoreChance = 0.35f, HeavyChance = 0.25f;
        public Weapon Weapon;
        public Move Leap;                                 // a blow thrown from far off, through the air
        public float LeapFrom = 4f, LeapTo = 8f, LeapHeight = 0.9f;
        public bool Vanishes, HopsAway, Glides, Boss, CallsHelp;
        public Entrance Comes = Entrance.Ground;
        public MobVoice? Sound;                           // none: the gaki keep the common demon cries
        public bool Wrecks;                               // even its lighter blows smash what stands in the street
        public float RiseSeconds = 1.5f, Hunch = 1f, Voice = 1f;

        static Weapon Arms(float heft, Move[] lights, Move heavy) => new Weapon { Id = "claws", Name = "CLAWS", Model = "", MotionId = "tb", Heft = heft, Length = 0.3f, Lights = lights, Heavy = heavy };
        static Move Blow(string clip, float swing, float range, float lunge, int damage, float guard, float arc = 60f) =>
            new Move { Clip = clip, Swing = swing, Range = range, Lunge = lunge, Damage = damage, GuardDamage = guard, Arc = arc };
        static Move Big(string clip, float swing, float range, float lunge, int damage, float guard, bool unblockable = false, bool slam = false) =>
            new Move { Clip = clip, Swing = swing, Range = range, Lunge = lunge, Damage = damage, GuardDamage = guard, Arc = 50f, Heavy = true, HitAt = 0.6f, Unblockable = unblockable, Slam = slam };

        /// <summary>The hungry ghost: slow, starved and many.</summary>
        public static readonly DemonKind Gaki = new DemonKind
        {
            Model = "Gaki", Name = "GAKI", Hunch = 1.15f,
            Weapon = Arms(1f, new[] { Blow("tb_1", 0.26f, 1.7f, 2.2f, 12, 16f), Blow("tb_2", 0.26f, 1.7f, 2.0f, 12, 16f) }, Big("tb_over", 0.30f, 1.8f, 2.4f, 22, 30f)),
        };

        /// <summary>The wolf: never still, and it bites from further off than a sword reaches.</summary>
        public static readonly DemonKind Okami = new DemonKind
        {
            Model = "Wolf", Sound = MobVoice.Wolf, Name = "OKAMI", Size = 1.05f, Height = 1.2f, Radius = 0.4f, Health = 48f, Guard = 30f, Walk = 3.2f, Run = 6.6f, Circle = 3.0f, Turn = 8f, Pickup = 22f,
            Reach = 2.4f, Ring = 5.2f, Windup = 0.5f, RestMin = 1.8f, RestMax = 3.6f, MoreBlows = 0, HeavyChance = 0f, RiseSeconds = 1.0f, Voice = 0.7f,
            Weapon = Arms(1f, new[] { Blow("bite", 0.22f, 1.5f, 1.6f, 9, 12f) }, Big("bite", 0.24f, 1.6f, 1.8f, 12, 18f)),
            Leap = new Move { Clip = "leap", Swing = 0.52f, Range = 1.6f, Lunge = 8.5f, Damage = 15, GuardDamage = 22f, Arc = 55f, HitAt = 0.72f },
        };

        /// <summary>The ogre: a wall of muscle with an iron club. The slam goes through any guard.</summary>
        public static readonly DemonKind Oni = new DemonKind
        {
            Model = "Oni", Sound = MobVoice.Oni, Wrecks = true, Name = "ONI", Stance = "ready_gs", Size = 1.45f, Height = 2.5f, Radius = 0.52f, Health = 260f, Guard = 110f, Poise = 1, Walk = 1.7f, Run = 3.0f, Circle = 0.5f, Turn = 3.2f, Pickup = 7f,
            Reach = 4.0f, Ring = 4.4f, Windup = 0.95f, RestMin = 2.0f, RestMax = 3.8f, HeavyChance = 0.45f, Hunch = 0.35f, RiseSeconds = 2.0f, Voice = 1.7f,
            Weapon = Arms(1.2f, new[] { Blow("gs_1", 0.32f, 2.7f, 2.4f, 20, 34f, 75f), Blow("gs_2", 0.32f, 2.7f, 2.2f, 20, 34f, 75f) }, Big("gs_over", 0.32f, 3.0f, 2.4f, 34, 50f, true, true)),
        };

        /// <summary>The crow demon: comes down from the roofs, cuts twice and is gone again.</summary>
        public static readonly DemonKind Tengu = new DemonKind
        {
            Model = "Tengu", Sound = MobVoice.Tengu, Name = "TENGU", Stance = "ready_kt", Size = 1.06f, Height = 1.8f, Health = 95f, Guard = 65f, Walk = 2.4f, Run = 4.0f, Circle = 1.5f, Turn = 7f, Pickup = 16f,
            Reach = 3.0f, Ring = 5.6f, Windup = 0.55f, RestMin = 2.4f, RestMax = 4.2f, MoreBlows = 1, MoreChance = 0.85f, HeavyChance = 0f, Hunch = 0.3f, HopsAway = true, Comes = Entrance.Sky, RiseSeconds = 1.1f, Voice = 0.8f,
            Weapon = Arms(1f, new[] { Blow("kt_1", 0.18f, 2.0f, 2.2f, 10, 18f), Blow("kt_2", 0.18f, 2.0f, 2.2f, 11, 20f) }, Big("kt_over", 0.22f, 2.1f, 2.4f, 22, 30f)),
            Leap = new Move { Clip = "kt_over", Swing = 0.58f, Range = 2.0f, Lunge = 11f, Damage = 16, GuardDamage = 30f, Arc = 55f, HitAt = 0.8f, Heavy = true }, LeapFrom = 4.5f, LeapTo = 9.5f, LeapHeight = 2.2f,
        };

        /// <summary>The spider woman: fast strings of stabs from the front, slow to turn.</summary>
        public static readonly DemonKind Jorogumo = new DemonKind
        {
            Model = "Spider", Sound = MobVoice.Spider, Wrecks = true, Name = "JOROGUMO", Size = 1.15f, Height = 1.9f, Radius = 0.52f, Health = 170f, Guard = 80f, Poise = 1, Walk = 2.6f, Run = 4.4f, Circle = 1.4f, Turn = 2.6f, Pickup = 14f,
            Reach = 3.6f, Ring = 4.6f, Windup = 0.6f, RestMin = 1.8f, RestMax = 3.2f, MoreBlows = 3, MoreChance = 0.8f, HeavyChance = 0.15f, Hunch = 0.5f, RiseSeconds = 1.7f, Voice = 1.15f,
            Weapon = Arms(1f, new[] { Blow("tb_1", 0.20f, 2.4f, 1.6f, 10, 14f, 40f), Blow("tb_2", 0.20f, 2.4f, 1.6f, 10, 14f, 40f) }, Big("tb_over", 0.28f, 2.6f, 2.4f, 26, 34f)),
        };

        /// <summary>The ghost: she isn't where you last saw her.</summary>
        public static readonly DemonKind Yurei = new DemonKind
        {
            Model = "Yurei", Sound = MobVoice.Ghost, Name = "YUREI", Stance = "town_look", Size = 1.02f, Health = 85f, Guard = 40f, Walk = 1.6f, Run = 2.4f, Circle = 1.0f, Turn = 6f, Pickup = 5f,
            Reach = 2.9f, Ring = 6.0f, Windup = 0.7f, RestMin = 3.0f, RestMax = 5.0f, MoreBlows = 0, HeavyChance = 0.4f, Hunch = 0.7f, Vanishes = true, Glides = true, Comes = Entrance.Mist, RiseSeconds = 1.2f, Voice = 0.75f,
            Weapon = Arms(1f, new[] { Blow("tb_1", 0.24f, 1.9f, 2.0f, 18, 22f) }, Big("tb_over", 0.28f, 2.0f, 2.2f, 26, 36f)),
        };

        /// <summary>Shuten-doji, king of the ogres, who comes at the end of the fourth night, half way through the week.</summary>
        public static readonly DemonKind King = new DemonKind
        {
            Model = "King", Sound = MobVoice.King, Wrecks = true, Name = "SHUTEN-DOJI, KING OF THE ONI", Stance = "ready_gs", Size = 1.85f, Height = 3.2f, Radius = 0.55f, Health = 580f, Guard = 160f, Poise = 2, Walk = 2.2f, Run = 4.2f, Circle = 0.4f, Turn = 3.4f, Pickup = 9f,
            Reach = 5.0f, Ring = 4.2f, Windup = 0.85f, RestMin = 1.4f, RestMax = 2.6f, MoreBlows = 2, MoreChance = 0.6f, HeavyChance = 0.35f, Hunch = 0.2f, RiseSeconds = 3.2f, Voice = 2.4f, Boss = true, CallsHelp = true,
            Weapon = Arms(1.2f, new[] { Blow("gs_1", 0.32f, 3.5f, 3.0f, 17, 28f, 80f), Blow("gs_2", 0.32f, 3.5f, 3.0f, 17, 28f, 80f) }, Big("gs_over", 0.32f, 3.8f, 3.0f, 30, 48f, true, true)),
            Leap = Big("gs_over", 0.62f, 3.2f, 12f, 30, 48f, true, true), LeapFrom = 6f, LeapTo = 11f, LeapHeight = 1.8f,
        };

        /// <summary>Tamamo, the nine-tailed dragon, alone on the seventh night. Her attacks are in FoxDragon.</summary>
        public static readonly DemonKind Dragon = new DemonKind
        {
            Model = "Fox", Sound = MobVoice.Fox, Wrecks = true, Name = "TAMAMO, THE NINE-TAILED DRAGON", Size = 3.4f, Height = 4.2f, Radius = 1.3f, Health = 2400f, Guard = 260f, Poise = 2, Walk = 3.0f, Run = 6.4f, Circle = 1.6f, Turn = 2.6f, Pickup = 14f,
            Comes = Entrance.Sky, RiseSeconds = 2.0f, Voice = 2.2f, Boss = true,
            Weapon = Arms(1f, new[] { Blow("claw_l", 0.34f, 6.2f, 3.5f, 20, 30f) }, Big("bite", 0.38f, 6.6f, 4.5f, 30, 48f)),
        };

        /// <summary>The letters the wave table is written in.</summary>
        public static DemonKind Of(char letter) => letter switch { 'W' => Okami, 'O' => Oni, 'T' => Tengu, 'S' => Jorogumo, 'Y' => Yurei, 'K' => King, 'F' => Dragon, _ => Gaki };
    }
}
