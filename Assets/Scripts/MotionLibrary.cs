using System.Collections.Generic;
using System.IO;
using UnityEngine;

namespace Emberstep
{
    /// <summary>A body at one instant: turns away from rest and the hips' place, in the fighter's own space, plus the weapon in its hands.</summary>
    public sealed class MotionPose
    {
        public readonly Quaternion[] Turn = new Quaternion[MotionLibrary.JointCount];
        public Vector3 Hips;
        public Vector2 Planted;                             // left and right foot: 1 while it stands
        public readonly Vector3[] HiltAt = new Vector3[2];  // right-hand weapon, left-hand weapon
        public readonly Quaternion[] HiltTurn = { Quaternion.identity, Quaternion.identity };

        public void CopyFrom(MotionPose o)
        {
            o.Turn.CopyTo(Turn, 0); Hips = o.Hips; Planted = o.Planted; o.HiltAt.CopyTo(HiltAt, 0); o.HiltTurn.CopyTo(HiltTurn, 0);
        }

        public void Blend(MotionPose o, float w)
        {
            if (w <= 0f) return;
            for (int i = 0; i < Turn.Length; i++) Turn[i] = Quaternion.Slerp(Turn[i], o.Turn[i], w);
            Hips = Vector3.Lerp(Hips, o.Hips, w);
            Planted = Vector2.Lerp(Planted, o.Planted, w);
        }
    }

    /// <summary>One movement made with NVIDIA Kimodo by ArtSource/generate_motion.py and finished by ArtSource/bake_motion.py.</summary>
    public sealed class MotionClip
    {
        public string Name;
        public int Frames, Weapons;
        public float Fps, Speed;        // Speed: metres a second its steps cover
        public bool Loop;
        public float Start, End;        // seconds: where the action itself begins and ends (attacks: arms drawn back, cut finished)
        public Quaternion[] Turns;
        public Vector3[] Hips;
        public Vector2[] Planted;
        public Vector3[] HiltAt;
        public Quaternion[] HiltTurn;

        public float Length => (Loop ? Frames : Frames - 1) / Fps;

        public void Sample(float time, MotionPose pose)
        {
            float f = time * Fps;
            f = Loop ? Mathf.Repeat(f, Frames) : Mathf.Clamp(f, 0f, Frames - 1);
            int i = Mathf.Min((int)f, Frames - 1), j = Loop ? (i + 1) % Frames : Mathf.Min(i + 1, Frames - 1), n = MotionLibrary.JointCount;
            float w = f - i;
            for (int k = 0; k < n; k++) pose.Turn[k] = Quaternion.SlerpUnclamped(Turns[i * n + k], Turns[j * n + k], w);
            pose.Hips = Vector3.LerpUnclamped(Hips[i], Hips[j], w);
            pose.Planted = Vector2.LerpUnclamped(Planted[i], Planted[j], w);
            for (int k = 0; k < Weapons; k++)
            {
                pose.HiltAt[k] = Vector3.LerpUnclamped(HiltAt[k * Frames + i], HiltAt[k * Frames + j], w);
                pose.HiltTurn[k] = Quaternion.SlerpUnclamped(HiltTurn[k * Frames + i], HiltTurn[k * Frames + j], w);
            }
        }
    }

    /// <summary>Every baked movement, read once from Resources/Motion. Nothing is generated while the game runs.</summary>
    public static class MotionLibrary
    {
        public const int JointCount = 23;
        public static string[] Joints { get; private set; }
        static Dictionary<string, List<MotionClip>> _clips;

        // Play Mode starts without reloading scripts, so a re-baked file would otherwise go unnoticed
        [UnityEngine.RuntimeInitializeOnLoadMethod(UnityEngine.RuntimeInitializeLoadType.SubsystemRegistration)]
        static void Forget() => _clips = null;

        public static bool Has(string name) { Load(); return _clips.ContainsKey(name); }

        /// <summary>A take of the named movement. Attacks have more than one, so a repeated blow is not a copy of the last.</summary>
        public static MotionClip Pick(string name)
        {
            Load();
            var takes = _clips[name];
            return takes[takes.Count == 1 ? 0 : Random.Range(0, takes.Count)];
        }

        static void Load()
        {
            if (_clips != null) return;
            var clips = new Dictionary<string, List<MotionClip>>();
            Read("Motion/moves", clips);
            Read("Motion/town", clips);   // the townsfolk's, baked by ArtSource/bake_town.py
            _clips = clips;
        }

        static void Read(string file, Dictionary<string, List<MotionClip>> clips)
        {
            var asset = Resources.Load<TextAsset>(file);
            if (asset == null) return;
            using var r = new BinaryReader(new MemoryStream(asset.bytes));
            if (new string(r.ReadChars(4)) != "EMB1") throw new InvalidDataException(file + " is not a motion file");
            int joints = r.ReadInt32(), count = r.ReadInt32();
            if (joints != JointCount) throw new InvalidDataException($"{file} has {joints} joints, expected {JointCount}");
            string Text() => new string(r.ReadChars(r.ReadByte()));
            Quaternion Turn() => new Quaternion(r.ReadInt16(), r.ReadInt16(), r.ReadInt16(), r.ReadInt16()).normalized;
            Vector3 Point() => new Vector3(r.ReadSingle(), r.ReadSingle(), r.ReadSingle());
            Joints = new string[joints];
            for (int i = 0; i < joints; i++) Joints[i] = Text();
            for (int c = 0; c < count; c++)
            {
                var clip = new MotionClip { Name = Text(), Frames = r.ReadInt32(), Fps = r.ReadSingle(), Loop = r.ReadInt32() != 0, Weapons = r.ReadInt32(), Start = r.ReadSingle(), End = r.ReadSingle(), Speed = r.ReadSingle() };
                int n = clip.Frames;
                clip.Turns = new Quaternion[n * joints]; clip.Hips = new Vector3[n]; clip.Planted = new Vector2[n];
                clip.HiltAt = new Vector3[n * clip.Weapons]; clip.HiltTurn = new Quaternion[n * clip.Weapons];
                for (int i = 0; i < clip.Turns.Length; i++) clip.Turns[i] = Turn();
                for (int i = 0; i < n; i++) clip.Hips[i] = Point();
                for (int i = 0; i < n; i++) clip.Planted[i] = new Vector2(r.ReadByte() / 255f, r.ReadByte() / 255f);
                for (int w = 0; w < clip.Weapons; w++)
                {
                    for (int i = 0; i < n; i++) clip.HiltAt[w * n + i] = Point();
                    for (int i = 0; i < n; i++) clip.HiltTurn[w * n + i] = Turn();
                }
                if (!clips.TryGetValue(clip.Name, out var takes)) clips[clip.Name] = takes = new List<MotionClip>();
                takes.Add(clip);
            }
        }
    }
}
