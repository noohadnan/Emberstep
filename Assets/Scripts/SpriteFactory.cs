using UnityEngine;

namespace Emberstep
{
    /// <summary>
    /// Procedural pixel-art sprite generator (FilterMode.Point, 16 PPU, uncompressed RGBA32)
    /// styled after the Vibrancy sky, NEW East-Asian buildings, Death's Gambit crimson trees,
    /// Standing martial-artist idle, Dead Cells dodge roll, and Guts-inspired greatsword.
    /// </summary>
    public static class SpriteFactory
    {
        public const float PixelsPerUnit = 16f;

        static Sprite[] _heroIdle;
        static Sprite[] _heroRun;
        static Sprite[] _heroRoll;
        static Sprite _heroJump;
        static Sprite _heroFall;
        static Sprite _heroAttackWindup;
        static Sprite _heroAttackSwing;
        static Sprite _greatsword;
        static Sprite _lightSlashArc;
        static Sprite _heavySlashArc;
        static Sprite _dummy;
        static Sprite _groundTile;
        static Sprite _crimsonTree;
        static Sprite _cloudLarge;
        static Sprite _skyGradient;
        static Sprite _distantPagoda;
        static Sprite _pagodaTeal;
        static Sprite _pagodaBlue;
        static Sprite _pagodaRedTall;
        static Sprite _pagodaGold;
        static Sprite _courtyardGate;
        static Sprite _uiBox;
        static Sprite _uiCircle;
        static Sprite _pixelDot;

        public static Sprite[] HeroIdle => (_heroIdle != null && _heroIdle.Length > 0 && _heroIdle[0] != null) ? _heroIdle : (_heroIdle = BuildHeroIdleFrames());
        public static Sprite[] HeroRun => (_heroRun != null && _heroRun.Length > 0 && _heroRun[0] != null) ? _heroRun : (_heroRun = BuildHeroRunFrames());
        public static Sprite[] HeroRoll => (_heroRoll != null && _heroRoll.Length > 0 && _heroRoll[0] != null) ? _heroRoll : (_heroRoll = BuildHeroRollFrames());
        public static Sprite HeroJump => _heroJump != null ? _heroJump : (_heroJump = BuildHeroJumpFrame(true));
        public static Sprite HeroFall => _heroFall != null ? _heroFall : (_heroFall = BuildHeroJumpFrame(false));
        public static Sprite HeroAttackWindup => _heroAttackWindup != null ? _heroAttackWindup : (_heroAttackWindup = BuildHeroCombatPose(true));
        public static Sprite HeroAttackSwing => _heroAttackSwing != null ? _heroAttackSwing : (_heroAttackSwing = BuildHeroCombatPose(false));
        public static Sprite Greatsword => _greatsword != null ? _greatsword : (_greatsword = BuildGreatswordSprite());
        public static Sprite LightSlashArc => _lightSlashArc != null ? _lightSlashArc : (_lightSlashArc = BuildSlashArcSprite(false));
        public static Sprite HeavySlashArc => _heavySlashArc != null ? _heavySlashArc : (_heavySlashArc = BuildSlashArcSprite(true));
        public static Sprite Dummy => _dummy != null ? _dummy : (_dummy = BuildDummySprite());
        public static Sprite GroundTile => _groundTile != null ? _groundTile : (_groundTile = BuildGroundTileSprite());
        public static Sprite CrimsonTree => _crimsonTree != null ? _crimsonTree : (_crimsonTree = BuildCrimsonTreeSprite());
        public static Sprite CloudLarge => _cloudLarge != null ? _cloudLarge : (_cloudLarge = BuildCloudSprite());
        public static Sprite SkyGradient => _skyGradient != null ? _skyGradient : (_skyGradient = BuildSkyGradientSprite());
        public static Sprite DistantPagoda => _distantPagoda != null ? _distantPagoda : (_distantPagoda = BuildDistantPagodaSprite());
        public static Sprite PagodaTeal => _pagodaTeal != null ? _pagodaTeal : (_pagodaTeal = BuildPagodaSprite(84, 62, 2, Palette.RoofTealLight, Palette.RoofTealDark));
        public static Sprite PagodaBlue => _pagodaBlue != null ? _pagodaBlue : (_pagodaBlue = BuildPagodaSprite(64, 68, 2, Palette.RoofBlueLight, Palette.RoofBlueDark));
        public static Sprite PagodaRedTall => _pagodaRedTall != null ? _pagodaRedTall : (_pagodaRedTall = BuildPagodaSprite(80, 96, 3, Palette.RoofRedLight, Palette.RoofRedDark));
        public static Sprite PagodaGold => _pagodaGold != null ? _pagodaGold : (_pagodaGold = BuildPagodaSprite(56, 46, 1, Palette.RoofGoldLight, Palette.RoofGoldDark));
        public static Sprite CourtyardGate => _courtyardGate != null ? _courtyardGate : (_courtyardGate = BuildGatehouseSprite());
        public static Sprite UiBox => _uiBox != null ? _uiBox : (_uiBox = BuildUiBoxSprite());
        public static Sprite UiCircle => _uiCircle != null ? _uiCircle : (_uiCircle = BuildUiCircleSprite());
        public static Sprite PixelDot => _pixelDot != null ? _pixelDot : (_pixelDot = BuildPixelDotSprite());

        static Texture2D CreateTex(int w, int h)
        {
            var tex = new Texture2D(w, h, TextureFormat.RGBA32, false)
            {
                filterMode = FilterMode.Point,
                wrapMode = TextureWrapMode.Clamp
            };
            var clear = new Color[w * h];
            tex.SetPixels(clear);
            return tex;
        }

        static Sprite Finalize(Texture2D tex, Vector2 pivot, Vector4 border = default, float ppu = PixelsPerUnit)
        {
            tex.Apply();
            return Sprite.Create(tex, new Rect(0, 0, tex.width, tex.height), pivot, ppu, 0, SpriteMeshType.FullRect, border);
        }

        static void Px(Texture2D tex, int x, int y, Color c)
        {
            if (x >= 0 && x < tex.width && y >= 0 && y < tex.height)
                tex.SetPixel(x, y, c);
        }

        static void RectFill(Texture2D tex, int x0, int y0, int x1, int y1, Color c)
        {
            for (int y = Mathf.Max(0, y0); y < Mathf.Min(tex.height, y1); y++)
                for (int x = Mathf.Max(0, x0); x < Mathf.Min(tex.width, x1); x++)
                    tex.SetPixel(x, y, c);
        }

        static void Disc(Texture2D tex, float cx, float cy, float rx, float ry, Color c)
        {
            for (int y = Mathf.Max(0, Mathf.FloorToInt(cy - ry)); y <= Mathf.Min(tex.height - 1, Mathf.CeilToInt(cy + ry)); y++)
            {
                for (int x = Mathf.Max(0, Mathf.FloorToInt(cx - rx)); x <= Mathf.Min(tex.width - 1, Mathf.CeilToInt(cx + rx)); x++)
                {
                    float dx = (x - cx) / Mathf.Max(0.1f, rx);
                    float dy = (y - cy) / Mathf.Max(0.1f, ry);
                    if (dx * dx + dy * dy <= 1f) tex.SetPixel(x, y, c);
                }
            }
        }

        static void Outline(Texture2D tex, Color col)
        {
            int w = tex.width, h = tex.height;
            Color[] src = tex.GetPixels();
            Color[] dst = (Color[])src.Clone();
            int[] dx = { -1, 1, 0, 0 };
            int[] dy = { 0, 0, -1, 1 };
            for (int y = 0; y < h; y++)
            {
                for (int x = 0; x < w; x++)
                {
                    if (src[y * w + x].a > 0.1f) continue;
                    for (int i = 0; i < 4; i++)
                    {
                        int nx = x + dx[i], ny = y + dy[i];
                        if (nx >= 0 && nx < w && ny >= 0 && ny < h && src[ny * w + nx].a > 0.5f)
                        {
                            dst[y * w + x] = col;
                            break;
                        }
                    }
                }
            }
            tex.SetPixels(dst);
        }

        // --- HERO ANIMATION FRAMES (32x36 at 16 PPU => ~2.0 units tall, crisp martial-artist + scarf silhouette) ---
        static Sprite[] BuildHeroIdleFrames()
        {
            var frames = new Sprite[6];
            int[] breathY = { 0, 0, 1, 1, 1, 0 };
            int[] scarfWave = { 0, 1, 1, 0, -1, 0 };
            for (int f = 0; f < 6; f++)
            {
                var tex = CreateTex(32, 36);
                int by = breathY[f];
                int sw = scarfWave[f];

                // Flowing crimson scarf tail behind shoulder
                RectFill(tex, 6, 19 + by + sw, 12, 22 + by + sw, Palette.HeroScarf);
                RectFill(tex, 4, 18 + by + sw, 8, 20 + by + sw, Palette.LeafMid);

                // Grounded martial-arts feet (black slippers)
                RectFill(tex, 11, 1, 15, 3, Palette.HeroHair);
                RectFill(tex, 18, 1, 22, 3, Palette.HeroHair);

                // Baggy white-ivory martial-arts trousers (inspired by Standing ref)
                RectFill(tex, 11, 3, 16, 14, Palette.HeroPants);
                RectFill(tex, 17, 3, 22, 14, Palette.HeroPants);
                RectFill(tex, 11, 3, 13, 13, Palette.HeroPantsShade);
                RectFill(tex, 17, 3, 19, 12, Palette.HeroPantsShade);
                RectFill(tex, 12, 12, 21, 15, Palette.HeroPants);

                // Black martial-arts belt sash with hanging ends
                RectFill(tex, 12, 14 + by, 21, 16 + by, Palette.HeroHair);
                RectFill(tex, 15, 10 + by, 17, 14 + by, Palette.HeroHair);

                // Fitted dark warrior torso (rises subtly on inhale)
                RectFill(tex, 12, 16 + by, 21, 24 + by, Palette.HeroTunic);
                // Arms relaxed at sides with skin forearms
                RectFill(tex, 10, 17 + by, 12, 23 + by, Palette.HeroSkin);
                RectFill(tex, 21, 17 + by, 23, 23 + by, Palette.HeroSkinShade);
                // Crimson scarf collar
                RectFill(tex, 12, 22 + by, 21, 25 + by, Palette.HeroScarf);

                // Head & face
                RectFill(tex, 14, 25 + by, 20, 30 + by, Palette.HeroSkin);
                Px(tex, 18, 27 + by, Palette.HeroHair); // eye
                // Dark windswept hair
                RectFill(tex, 12, 28 + by, 21, 33 + by, Palette.HeroHair);
                RectFill(tex, 11, 26 + by, 14, 31 + by, Palette.HeroHair);
                Px(tex, 19, 28 + by, Palette.HeroHair); // bangs

                Outline(tex, Palette.BuildingShadow);
                frames[f] = Finalize(tex, new Vector2(0.5f, 0.03f));
            }
            return frames;
        }

        static Sprite[] BuildHeroRunFrames()
        {
            var frames = new Sprite[6];
            int[] stride = { -4, -2, 1, 4, 2, -1 };
            int[] bob = { 0, 1, 2, 0, 1, 2 };
            for (int f = 0; f < 6; f++)
            {
                var tex = CreateTex(32, 36);
                int s = stride[f];
                int b = bob[f];

                // Streaming scarf
                RectFill(tex, 2, 21 + b, 13, 24 + b, Palette.HeroScarf);
                RectFill(tex, 1, 20 + b + (f % 2), 6, 22 + b + (f % 2), Palette.LeafMid);

                // Striding legs
                RectFill(tex, 14 + s, 2 + (s > 0 ? 1 : 0), 19 + s, 13 + b, Palette.HeroPants);
                RectFill(tex, 14 - s, 2 + (s < 0 ? 1 : 0), 19 - s, 13 + b, Palette.HeroPantsShade);
                RectFill(tex, 14 + s, 1, 19 + s, 3, Palette.HeroHair);
                RectFill(tex, 14 - s, 1, 19 - s, 3, Palette.HeroHair);

                // Leaning torso
                RectFill(tex, 13, 14 + b, 22, 23 + b, Palette.HeroTunic);
                RectFill(tex, 13, 13 + b, 22, 15 + b, Palette.HeroHair);
                RectFill(tex, 13, 22 + b, 22, 25 + b, Palette.HeroScarf);

                // Head leaning slightly forward
                RectFill(tex, 16, 25 + b, 22, 30 + b, Palette.HeroSkin);
                Px(tex, 20, 27 + b, Palette.HeroHair);
                RectFill(tex, 14, 28 + b, 23, 33 + b, Palette.HeroHair);
                RectFill(tex, 13, 26 + b, 16, 30 + b, Palette.HeroHair);

                Outline(tex, Palette.BuildingShadow);
                frames[f] = Finalize(tex, new Vector2(0.5f, 0.03f));
            }
            return frames;
        }

        static Sprite[] BuildHeroRollFrames()
        {
            // 6-frame Dead Cells style forward dodge roll: crouch -> tucked spin -> spring up
            var frames = new Sprite[6];
            for (int f = 0; f < 6; f++)
            {
                var tex = CreateTex(32, 36);
                if (f == 0 || f == 5)
                {
                    // Low crouch anticipation / landing spring
                    RectFill(tex, 10, 1, 22, 9, Palette.HeroPants);
                    RectFill(tex, 12, 8, 22, 16, Palette.HeroTunic);
                    RectFill(tex, 6, 13, 14, 16, Palette.HeroScarf);
                    RectFill(tex, 16, 15, 23, 21, Palette.HeroHair);
                    RectFill(tex, 19, 15, 23, 18, Palette.HeroSkin);
                }
                else
                {
                    // Tightly tucked airborne somersault ball with rotating tunic/pants/scarf smear
                    int cy = (f == 2 || f == 3) ? 13 : 11;
                    Disc(tex, 16, cy, 8, 8, Palette.HeroTunic);
                    float ang = f * 90f * Mathf.Deg2Rad;
                    int px = Mathf.RoundToInt(16 + Mathf.Cos(ang) * 4f);
                    int py = Mathf.RoundToInt(cy + Mathf.Sin(ang) * 4f);
                    Disc(tex, px, py, 4.5f, 4.5f, Palette.HeroPants);
                    int sx = Mathf.RoundToInt(16 - Mathf.Cos(ang) * 5f);
                    int sy = Mathf.RoundToInt(cy - Mathf.Sin(ang) * 5f);
                    Disc(tex, sx, sy, 3.5f, 3.5f, Palette.HeroScarf);
                    // Motion streak behind roll
                    RectFill(tex, 2, cy - 2, 8, cy + 1, Palette.WithAlpha(Palette.HeroScarf, 0.75f));
                }
                Outline(tex, Palette.BuildingShadow);
                frames[f] = Finalize(tex, new Vector2(0.5f, 0.03f));
            }
            return frames;
        }

        static Sprite BuildHeroJumpFrame(bool rising)
        {
            var tex = CreateTex(32, 36);
            int yOff = rising ? 2 : 0;
            // Scarf billowing
            RectFill(tex, 4, rising ? 16 : 24, 13, rising ? 20 : 28, Palette.HeroScarf);
            // Tucked or trailing legs
            RectFill(tex, 11, 3 + yOff, 16, 14 + yOff, Palette.HeroPants);
            RectFill(tex, 17, 5 + yOff, 22, 15 + yOff, Palette.HeroPantsShade);
            RectFill(tex, 11, 2 + yOff, 16, 4 + yOff, Palette.HeroHair);
            RectFill(tex, 17, 4 + yOff, 22, 6 + yOff, Palette.HeroHair);
            // Torso + Head
            RectFill(tex, 12, 15 + yOff, 21, 24 + yOff, Palette.HeroTunic);
            RectFill(tex, 12, 22 + yOff, 21, 25 + yOff, Palette.HeroScarf);
            RectFill(tex, 14, 25 + yOff, 20, 30 + yOff, Palette.HeroSkin);
            Px(tex, 18, 27 + yOff, Palette.HeroHair);
            RectFill(tex, 12, 28 + yOff, 21, 33 + yOff, Palette.HeroHair);
            Outline(tex, Palette.BuildingShadow);
            return Finalize(tex, new Vector2(0.5f, 0.03f));
        }

        static Sprite BuildHeroCombatPose(bool windup)
        {
            var tex = CreateTex(32, 36);
            int lean = windup ? -2 : 3;
            RectFill(tex, 4, 20, 12 + lean, 23, Palette.HeroScarf);
            // Wide planted combat stance
            RectFill(tex, 8, 1, 14, 13, Palette.HeroPantsShade);
            RectFill(tex, 18, 1, 24, 13, Palette.HeroPants);
            RectFill(tex, 8, 1, 13, 3, Palette.HeroHair);
            RectFill(tex, 19, 1, 24, 3, Palette.HeroHair);
            // Torso leaning into swing
            RectFill(tex, 12 + lean, 13, 21 + lean, 23, Palette.HeroTunic);
            RectFill(tex, 12 + lean, 21, 21 + lean, 24, Palette.HeroScarf);
            RectFill(tex, 14 + lean, 24, 20 + lean, 29, Palette.HeroSkin);
            Px(tex, 18 + lean, 26, Palette.HeroHair);
            RectFill(tex, 12 + lean, 27, 21 + lean, 32, Palette.HeroHair);
            Outline(tex, Palette.BuildingShadow);
            return Finalize(tex, new Vector2(0.5f, 0.03f));
        }

        // --- GUTS-INSPIRED DRAGONSLAYER GREATSWORD (pivot at hilt grip) ---
        static Sprite BuildGreatswordSprite()
        {
            // Horizontal orientation pointing +X from hilt (left) to massive slab tip (right): 56x16 px => 3.5 units long!
            var tex = CreateTex(56, 16);
            // Pommel & wrapped two-handed grip
            RectFill(tex, 1, 6, 4, 10, Palette.SwordPommel);
            RectFill(tex, 4, 7, 13, 9, Palette.SwordWrap);
            // Heavy iron crossguard
            RectFill(tex, 13, 3, 16, 13, Palette.SwordBladeDark);
            RectFill(tex, 14, 4, 15, 12, Palette.SwordPommel);
            // Massive broad iron slab blade with sharp light bevels
            RectFill(tex, 16, 4, 46, 12, Palette.SwordBladeDark);
            RectFill(tex, 16, 5, 45, 11, Palette.SwordBladeMid);
            RectFill(tex, 16, 10, 47, 12, Palette.SwordBladeLight); // upper keen edge
            RectFill(tex, 16, 4, 46, 5, Palette.SwordBladeLight);   // lower keen edge
            // Tapered heavy point
            for (int x = 46; x < 54; x++)
            {
                int shrink = (x - 45) / 2;
                RectFill(tex, x, 4 + shrink, x + 1, 12 - shrink, x > 49 ? Palette.SwordBladeLight : Palette.SwordBladeMid);
            }
            Outline(tex, Palette.BuildingShadow);
            return Finalize(tex, new Vector2(0.20f, 0.5f));
        }

        // --- SWEEPING SLASH ARCS ---
        static Sprite BuildSlashArcSprite(bool heavy)
        {
            int size = heavy ? 88 : 56;
            var tex = CreateTex(size, size);
            float c = size * 0.5f;
            float rOuter = size * 0.46f;
            float rInner = heavy ? size * 0.24f : size * 0.28f;
            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    float dx = x - c, dy = y - c;
                    float r = Mathf.Sqrt(dx * dx + dy * dy);
                    if (r < rInner || r > rOuter) continue;
                    float ang = Mathf.Atan2(dy, dx) * Mathf.Rad2Deg;
                    // Heavy: huge ~240 deg circular overhead arc; Light: ~130 deg front crescent
                    bool inArc = heavy ? (ang > -40f || ang < -130f) : (ang > -65f && ang < 65f);
                    if (!inArc) continue;
                    float radial = (r - rInner) / (rOuter - rInner);
                    Color col = heavy
                        ? (radial > 0.65f ? Palette.SlashLight : (radial > 0.3f ? Palette.SlashHeavyCore : Palette.SlashHeavyEdge))
                        : (radial > 0.5f ? Palette.SlashLight : Palette.WithAlpha(Palette.SlashLight, 0.65f));
                    tex.SetPixel(x, y, col);
                }
            }
            return Finalize(tex, new Vector2(0.5f, 0.5f));
        }

        // --- TRAINING DUMMY ---
        static Sprite BuildDummySprite()
        {
            var tex = CreateTex(28, 36);
            // Wooden base & post
            RectFill(tex, 7, 1, 21, 4, Palette.DummyWood);
            RectFill(tex, 12, 4, 16, 29, Palette.DummyWood);
            // Crossbar arms
            RectFill(tex, 3, 19, 25, 22, Palette.DummyWood);
            // Straw torso & head sack
            RectFill(tex, 8, 12, 20, 24, Palette.DummyStraw);
            RectFill(tex, 8, 12, 11, 24, Palette.DummyStrawShade);
            Disc(tex, 14, 28, 5, 5, Palette.DummyStraw);
            // Painted crimson bullseye on chest
            Disc(tex, 14, 18, 3.5f, 3.5f, Palette.DummyTarget);
            Disc(tex, 14, 18, 1.5f, 1.5f, Palette.BuildingTrim);
            // Rope binding
            RectFill(tex, 8, 13, 20, 15, Palette.SwordWrap);
            Outline(tex, Palette.BuildingShadow);
            return Finalize(tex, new Vector2(0.5f, 0.03f));
        }

        // --- FRONT-FACING COURTYARD STONE GROUND ---
        static Sprite BuildGroundTileSprite()
        {
            var tex = CreateTex(64, 32);
            RectFill(tex, 0, 0, 64, 32, Palette.GroundDeep);
            RectFill(tex, 0, 14, 64, 30, Palette.GroundStone);
            RectFill(tex, 0, 26, 64, 31, Palette.GroundTop);
            RectFill(tex, 0, 30, 64, 32, Palette.GroundHighlight);
            // Carved stone slab joints
            for (int x = 0; x < 64; x += 16)
            {
                RectFill(tex, x, 14, x + 1, 31, Palette.GroundDeep);
                RectFill(tex, (x + 8) % 64, 2, (x + 9) % 64, 14, Palette.GroundStone);
            }
            RectFill(tex, 0, 14, 64, 15, Palette.BuildingShadow);
            // Scattered fallen crimson leaves on stone edge (Death's Gambit detail)
            Px(tex, 9, 31, Palette.LeafBright); Px(tex, 10, 31, Palette.LeafMid);
            Px(tex, 29, 31, Palette.LeafBright); Px(tex, 48, 31, Palette.LeafMid); Px(tex, 49, 31, Palette.LeafBright);
            return Finalize(tex, new Vector2(0.5f, 1f));
        }

        // --- DEATH'S GAMBIT INSPIRED GNARLED PALE-BARK TREE WITH CRIMSON LEAVES ---
        static Sprite BuildCrimsonTreeSprite()
        {
            var tex = CreateTex(112, 128);
            // Gnarled twisted pale silver-ash trunk & roots
            for (int y = 0; y < 74; y++)
            {
                float t = y / 74f;
                float sway = Mathf.Sin(t * 4.2f) * 5.5f;
                int halfW = Mathf.RoundToInt(Mathf.Lerp(14f, 4.5f, t));
                int cx = Mathf.RoundToInt(56 + sway);
                for (int x = cx - halfW; x <= cx + halfW; x++)
                {
                    // Bark ridges
                    bool ridge = ((x + y / 3) % 5 == 0);
                    Color c = x < cx - halfW / 3 ? Palette.TreeBarkDark : (ridge ? Palette.TreeBarkLight : Palette.TreeBarkMid);
                    Px(tex, x, y, c);
                }
            }
            // Spreading twisted branches
            for (int i = 0; i < 36; i++)
            {
                float t = i / 36f;
                Disc(tex, 54 - t * 34f, 64 + t * 22f, Mathf.Lerp(4f, 1.5f, t), 2.5f, Palette.TreeBarkMid);
                Disc(tex, 58 + t * 34f, 62 + t * 24f, Mathf.Lerp(4f, 1.5f, t), 2.5f, Palette.TreeBarkLight);
                Disc(tex, 56 + Mathf.Sin(t * 3f) * 8f, 70 + t * 26f, Mathf.Lerp(3.5f, 1.5f, t), 2.5f, Palette.TreeBarkMid);
            }
            // Lush crimson & deep ruby leaf canopies (Death's Gambit colors)
            Vector3[] clusters =
            {
                new Vector3(24, 88, 18), new Vector3(44, 102, 20), new Vector3(68, 104, 21),
                new Vector3(88, 86, 17), new Vector3(54, 86, 19), new Vector3(36, 78, 14), new Vector3(76, 76, 15)
            };
            foreach (var cl in clusters)
            {
                Disc(tex, cl.x, cl.y - 3, cl.z, cl.z * 0.72f, Palette.LeafDark);
                Disc(tex, cl.x, cl.y, cl.z * 0.92f, cl.z * 0.65f, Palette.LeafMid);
                Disc(tex, cl.x - 2, cl.y + 4, cl.z * 0.68f, cl.z * 0.45f, Palette.LeafBright);
            }
            Outline(tex, Palette.BuildingShadow);
            return Finalize(tex, new Vector2(0.5f, 0.02f));
        }

        // --- NEW-PALETTE EAST-ASIAN PAGODAS (from Building ref bottom NEW section) ---
        static Sprite BuildPagodaSprite(int w, int h, int tiers, Color roofLight, Color roofDark)
        {
            var tex = CreateTex(w, h);
            int bodyW = Mathf.RoundToInt(w * 0.68f);
            int x0 = (w - bodyW) / 2;
            int tierH = (h - 14) / tiers;

            // Stone foundation steps
            RectFill(tex, x0 - 4, 0, x0 + bodyW + 4, 5, Palette.BuildingTrim);
            RectFill(tex, x0 - 2, 4, x0 + bodyW + 2, 6, Palette.GroundHighlight);

            for (int t = 0; t < tiers; t++)
            {
                int shrink = t * 5;
                int bx0 = x0 + shrink;
                int bx1 = x0 + bodyW - shrink;
                int yBase = 6 + t * tierH;
                int yRoof = yBase + tierH - 8;

                // Dark interior + rosewood pillars & lattice railings
                RectFill(tex, bx0 + 2, yBase, bx1 - 2, yRoof, Palette.BuildingShadow);
                RectFill(tex, bx0 + 2, yBase, bx1 - 2, yBase + 4, Palette.BuildingWoodDark);
                // Pillars
                for (int px = bx0 + 2; px <= bx1 - 4; px += Mathf.Max(8, (bx1 - bx0 - 6) / 3))
                    RectFill(tex, px, yBase, px + 3, yRoof, Palette.BuildingWood);
                // Upper beam & warm trim
                RectFill(tex, bx0 + 1, yRoof - 3, bx1 - 1, yRoof, Palette.BuildingWood);
                RectFill(tex, bx0 + 2, yRoof - 4, bx1 - 2, yRoof - 3, Palette.BuildingTrim);

                // Curved upturned East-Asian pagoda roof
                int rx0 = Mathf.Max(2, bx0 - 9);
                int rx1 = Mathf.Min(w - 2, bx1 + 9);
                int roofH = 11;
                for (int ry = 0; ry < roofH; ry++)
                {
                    float frac = ry / (float)(roofH - 1);
                    int inset = Mathf.RoundToInt(frac * 9f);
                    int lx = rx0 + inset;
                    int rx = rx1 - inset;
                    // Upturned wing tips at base of roof
                    int curl = (ry < 3) ? (3 - ry) : 0;
                    Color rc = (ry % 2 == 0) ? roofLight : roofDark;
                    RectFill(tex, lx, yRoof + ry, rx, yRoof + ry + 1, rc);
                    if (curl > 0)
                    {
                        RectFill(tex, Mathf.Max(1, lx - curl), yRoof + ry + 1, lx + 2, yRoof + ry + 3, Palette.BuildingTrim);
                        RectFill(tex, rx - 2, yRoof + ry + 1, Mathf.Min(w - 1, rx + curl), yRoof + ry + 3, Palette.BuildingTrim);
                    }
                }
                // Roof ridge cap
                RectFill(tex, rx0 + 10, yRoof + roofH, rx1 - 10, yRoof + roofH + 2, Palette.BuildingTrim);

                // Hanging glowing crimson lanterns under eaves
                RectFill(tex, bx0 - 3, yRoof - 6, bx0, yRoof - 2, Palette.LanternGlow);
                Px(tex, bx0 - 2, yRoof - 4, Palette.LanternCore);
                RectFill(tex, bx1, yRoof - 6, bx1 + 3, yRoof - 2, Palette.LanternGlow);
                Px(tex, bx1 + 1, yRoof - 4, Palette.LanternCore);
            }

            Outline(tex, Palette.BuildingShadow);
            return Finalize(tex, new Vector2(0.5f, 0f));
        }

        static Sprite BuildGatehouseSprite()
        {
            var tex = CreateTex(68, 52);
            // Twin rosewood gate pillars
            RectFill(tex, 12, 0, 18, 32, Palette.BuildingWood);
            RectFill(tex, 50, 0, 56, 32, Palette.BuildingWood);
            RectFill(tex, 10, 24, 58, 32, Palette.BuildingWoodDark);
            RectFill(tex, 24, 24, 44, 31, Palette.BuildingTrim); // cream gate plaque
            // Cerulean blue roof
            for (int ry = 0; ry < 13; ry++)
            {
                int inset = Mathf.RoundToInt((ry / 12f) * 12f);
                RectFill(tex, 4 + inset, 32 + ry, 64 - inset, 33 + ry, ry % 2 == 0 ? Palette.RoofBlueLight : Palette.RoofBlueDark);
            }
            RectFill(tex, 16, 45, 52, 47, Palette.BuildingTrim);
            // Hanging lanterns
            RectFill(tex, 19, 18, 23, 23, Palette.LanternGlow);
            Px(tex, 21, 20, Palette.LanternCore);
            RectFill(tex, 45, 18, 49, 23, Palette.LanternGlow);
            Px(tex, 47, 20, Palette.LanternCore);
            Outline(tex, Palette.BuildingShadow);
            return Finalize(tex, new Vector2(0.5f, 0f));
        }

        // --- VIBRANCY SKY & BILLOWING PIXEL CLOUDS ---
        static Sprite BuildSkyGradientSprite()
        {
            var tex = CreateTex(4, 128);
            for (int y = 0; y < 128; y++)
            {
                float t = y / 127f;
                Color c = t < 0.45f
                    ? Color.Lerp(Palette.SkyHorizon, Palette.SkyMid, t / 0.45f)
                    : Color.Lerp(Palette.SkyMid, Palette.SkyTop, (t - 0.45f) / 0.55f);
                // Crisp subtle pixel-art banding
                int band = Mathf.FloorToInt(t * 16f);
                float bt = band / 16f;
                c = bt < 0.45f
                    ? Color.Lerp(Palette.SkyHorizon, Palette.SkyMid, bt / 0.45f)
                    : Color.Lerp(Palette.SkyMid, Palette.SkyTop, (bt - 0.45f) / 0.55f);
                for (int x = 0; x < 4; x++) tex.SetPixel(x, y, c);
            }
            return Finalize(tex, new Vector2(0.5f, 0.5f), default, 8f);
        }

        static Sprite BuildCloudSprite()
        {
            var tex = CreateTex(120, 64);
            Vector3[] puffs =
            {
                new Vector3(26, 20, 18), new Vector3(48, 28, 24), new Vector3(72, 34, 26),
                new Vector3(94, 22, 18), new Vector3(60, 20, 22), new Vector3(84, 42, 16)
            };
            foreach (var p in puffs) Disc(tex, p.x, p.y - 4, p.z, p.z * 0.68f, Palette.CloudShade);
            foreach (var p in puffs) Disc(tex, p.x, p.y, p.z * 0.94f, p.z * 0.64f, Palette.CloudMid);
            foreach (var p in puffs) Disc(tex, p.x - 3, p.y + 4, p.z * 0.72f, p.z * 0.48f, Palette.CloudBright);
            return Finalize(tex, new Vector2(0.5f, 0.5f));
        }

        static Sprite BuildDistantPagodaSprite()
        {
            var tex = CreateTex(64, 72);
            RectFill(tex, 18, 0, 46, 56, Palette.DistantPagoda);
            for (int t = 0; t < 3; t++)
            {
                int y = 16 + t * 18;
                int inset = t * 5;
                RectFill(tex, 4 + inset, y, 60 - inset, y + 6, Palette.DistantPagoda);
                RectFill(tex, 10 + inset, y + 6, 54 - inset, y + 10, Palette.DistantPagoda);
            }
            RectFill(tex, 31, 62, 33, 71, Palette.DistantPagoda);
            return Finalize(tex, new Vector2(0.5f, 0f));
        }

        static Sprite BuildUiBoxSprite()
        {
            var tex = CreateTex(16, 16);
            for (int y = 0; y < 16; y++)
                for (int x = 0; x < 16; x++)
                    if (!((x == 0 || x == 15) && (y == 0 || y == 15)))
                        tex.SetPixel(x, y, Palette.SpriteNeutral);
            return Finalize(tex, new Vector2(0.5f, 0.5f), new Vector4(4, 4, 4, 4));
        }

        static Sprite BuildUiCircleSprite()
        {
            var tex = CreateTex(32, 32);
            Disc(tex, 15.5f, 15.5f, 14f, 14f, Palette.SpriteNeutral);
            Outline(tex, Palette.BuildingShadow);
            return Finalize(tex, new Vector2(0.5f, 0.5f));
        }

        static Sprite BuildPixelDotSprite()
        {
            var tex = CreateTex(4, 4);
            RectFill(tex, 0, 0, 4, 4, Palette.SpriteNeutral);
            return Finalize(tex, new Vector2(0.5f, 0.5f));
        }
    }
}
