using UnityEngine;

namespace Emberstep
{
    /// <summary>
    /// Single source of truth for Emberstep's twilight-ruin art bible.
    /// Every sprite, light, particle, and UI color reads from here.
    /// </summary>
    public static class Palette
    {
        public static readonly Color SkyDeep = Hex("#131629");
        public static readonly Color SkyHorizon = Hex("#262845");
        public static readonly Color RuinMid = Hex("#393D5C");
        public static readonly Color PlatformStone = Hex("#4C5270");
        public static readonly Color PlatformTrim = Hex("#7A82A6");
        public static readonly Color ShadowDark = Hex("#0C0E1C");
        public static readonly Color HeroPrimary = Hex("#E86F3A");
        public static readonly Color HeroSecondary = Hex("#F7E3C6");
        public static readonly Color AccentEmber = Hex("#FFBC38");
        public static readonly Color AccentGlow = Hex("#FFE082");
        public static readonly Color DangerCrimson = Hex("#E53E5C");
        public static readonly Color AmbientLight = Hex("#C6CEEE");
        public static readonly Color UiPanel = Hex("#1B1F36");
        public static readonly Color UiPanelElevated = Hex("#282E4F");
        public static readonly Color UiBorder = Hex("#5D668F");
        public static readonly Color UiTextPrimary = Hex("#F6EFE4");
        public static readonly Color UiTextSecondary = Hex("#B3BBD6");

        public static Color WithAlpha(Color color, float alpha)
        {
            return new Color(color.r, color.g, color.b, alpha);
        }

        static Color Hex(string hex)
        {
            ColorUtility.TryParseHtmlString(hex, out Color c);
            return c;
        }
    }
}
