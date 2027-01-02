using UnityEngine;

namespace Emberstep
{
    /// <summary>
    /// Single source of truth for the pixel-art combat sandbox palette:
    /// Vibrancy sky/clouds, NEW East-Asian building palette, Death's Gambit crimson trees,
    /// and Guts-inspired greatsword warrior.
    /// </summary>
    public static class Palette
    {
        // Vibrancy Reference — Sky & Clouds
        public static readonly Color SkyTop = Hex("#8D92DC");
        public static readonly Color SkyMid = Hex("#B8B1EE");
        public static readonly Color SkyHorizon = Hex("#E8D2F4");
        public static readonly Color CloudBright = Hex("#FFF2F5");
        public static readonly Color CloudMid = Hex("#F3C7D9");
        public static readonly Color CloudShade = Hex("#C8A2CE");

        // Building Reference (NEW bottom section) — East-Asian Pagodas & Lanterns
        public static readonly Color RoofTealLight = Hex("#38C4B0");
        public static readonly Color RoofTealDark = Hex("#1B7D80");
        public static readonly Color RoofBlueLight = Hex("#3A8FE0");
        public static readonly Color RoofBlueDark = Hex("#1D5196");
        public static readonly Color RoofRedLight = Hex("#D64E5A");
        public static readonly Color RoofRedDark = Hex("#8A293C");
        public static readonly Color RoofGoldLight = Hex("#E6AA3C");
        public static readonly Color RoofGoldDark = Hex("#A36522");
        public static readonly Color BuildingWood = Hex("#D4666E");
        public static readonly Color BuildingWoodDark = Hex("#943A4E");
        public static readonly Color BuildingTrim = Hex("#F5E2C4");
        public static readonly Color BuildingShadow = Hex("#2B1A3B");
        public static readonly Color DistantPagoda = Hex("#9C8BC7");
        public static readonly Color LanternGlow = Hex("#FF7466");
        public static readonly Color LanternCore = Hex("#FFE39C");

        // Death's Gambit Reference — Gnarled Pale Trees & Crimson Leaves + Courtyard Stone
        public static readonly Color TreeBarkLight = Hex("#C6CAD8");
        public static readonly Color TreeBarkMid = Hex("#8A90A6");
        public static readonly Color TreeBarkDark = Hex("#50556C");
        public static readonly Color LeafBright = Hex("#DE2135");
        public static readonly Color LeafMid = Hex("#A41328");
        public static readonly Color LeafDark = Hex("#5E0B1D");
        public static readonly Color GroundHighlight = Hex("#87809E");
        public static readonly Color GroundTop = Hex("#5C5672");
        public static readonly Color GroundStone = Hex("#423E57");
        public static readonly Color GroundDeep = Hex("#272338");

        // Hero & Greatsword
        public static readonly Color HeroHair = Hex("#1A1524");
        public static readonly Color HeroSkin = Hex("#F0BA9A");
        public static readonly Color HeroSkinShade = Hex("#C8846A");
        public static readonly Color HeroTunic = Hex("#23202E");
        public static readonly Color HeroPants = Hex("#ECE8F2");
        public static readonly Color HeroPantsShade = Hex("#B9B4C8");
        public static readonly Color HeroScarf = Hex("#D9293D");
        public static readonly Color SwordBladeLight = Hex("#D8DEE9");
        public static readonly Color SwordBladeMid = Hex("#7B8499");
        public static readonly Color SwordBladeDark = Hex("#3B4152");
        public static readonly Color SwordWrap = Hex("#5E342D");
        public static readonly Color SwordPommel = Hex("#CFA04E");
        public static readonly Color SlashLight = Hex("#FFF1C7");
        public static readonly Color SlashHeavyCore = Hex("#FF784F");
        public static readonly Color SlashHeavyEdge = Hex("#DB2445");

        // Training Dummy
        public static readonly Color DummyStraw = Hex("#E0B66C");
        public static readonly Color DummyStrawShade = Hex("#AD7E40");
        public static readonly Color DummyWood = Hex("#7B4A38");
        public static readonly Color DummyTarget = Hex("#D63547");

        // Lighting & UI
        public static readonly Color AmbientLight = Hex("#F2E8FA");
        public static readonly Color ShadowDark = Hex("#171024");
        public static readonly Color UiPanel = Hex("#1E162C");
        public static readonly Color UiPanelElevated = Hex("#2F2344");
        public static readonly Color UiBorder = Hex("#8E75AA");
        public static readonly Color UiTextPrimary = Hex("#FAF2EA");
        public static readonly Color UiTextSecondary = Hex("#C7BCD9");
        public static readonly Color UiAccent = Hex("#F2B54A");
        public static readonly Color UiFire = Hex("#FF9C45");
        public static readonly Color UiWater = Hex("#63E8FF");
        public static readonly Color UiEarth = Hex("#F2C982");
        public static readonly Color UiLightning = Hex("#B0CFFF");
        public static readonly Color UiTownHealth = Hex("#FF5736");
        public static readonly Color UiTownDamage = Hex("#FFB489");
        public static readonly Color UiStrikeOutline = Hex("#0C121CEB");
        public static readonly Color SpriteNeutral = Hex("#FFFFFF");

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
