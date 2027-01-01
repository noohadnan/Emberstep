using System.Collections.Generic;
using UnityEngine;

namespace Emberstep
{
    /// <summary>
    /// A gift the hero chooses at dawn and keeps for the rest of the run. Each can be taken once.
    /// What they do is in PlayerController3D; this is what they are called and which three are offered.
    /// </summary>
    public sealed class Blessing
    {
        public string Id, Name, Text;
        public Color Color;
        public string TelemetryId => "blessing_" + Id;

        public static readonly Blessing[] All =
        {
            new Blessing { Id = "reflex", Name = "STILL WATER", Text = "The moment in which raising your guard parries a blow lasts half as long again.", Color = Palette.RoofBlueLight },
            new Blessing { Id = "flask", Name = "FOURTH FLASK", Text = "Carry one more healing flask. All of them refill at dawn.", Color = Palette.RoofTealLight },
            new Blessing { Id = "heart", Name = "OX HEART", Text = "You can take a quarter more punishment before you fall.", Color = Palette.RoofRedLight },
            new Blessing { Id = "edge", Name = "WHETTED EDGE", Text = "Every blow you land does 15% more damage.", Color = Palette.SwordBladeLight },
            new Blessing { Id = "breath", Name = "MOUNTAIN BREATH", Text = "Your guard and stamina come back 40% faster.", Color = Palette.RoofGoldLight },
            new Blessing { Id = "ember", Name = "KINDLED SOUL", Text = "Fighting well fills your ember half as fast again.", Color = Palette.SlashHeavyCore },
            new Blessing { Id = "wind", Name = "WIND SANDALS", Text = "Move 15% faster, and dodging tires you only half as much.", Color = Palette.TreeBarkLight },
            new Blessing { Id = "tithe", Name = "BLOOD TITHE", Text = "Every demon you kill gives back a little health.", Color = Palette.SlashHeavyEdge },
            new Blessing { Id = "counter", Name = "ANSWERING STEEL", Text = "For two seconds after a parry, your blows hit 60% harder.", Color = Palette.LanternCore }
        };

        public static Blessing Find(string id)
        {
            foreach (var b in All) if (b.Id == id) return b;
            return null;
        }

        /// <summary>Three the hero doesn't have yet. The same seed always gives the same three, so leaving and coming back can't change them.</summary>
        public static Blessing[] Offer(ICollection<string> owned, int seed)
        {
            var left = new List<Blessing>();
            foreach (var b in All) if (!owned.Contains(b.Id)) left.Add(b);
            var dice = new System.Random(seed);
            var three = new Blessing[Mathf.Min(3, left.Count)];
            for (int i = 0; i < three.Length; i++)
            {
                int pick = dice.Next(left.Count);
                three[i] = left[pick];
                left.RemoveAt(pick);
            }
            return three;
        }
    }
}
