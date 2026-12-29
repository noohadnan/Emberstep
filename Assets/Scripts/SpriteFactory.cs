using UnityEngine;

namespace Emberstep
{
    /// <summary>
    /// Smooth high-resolution procedural textures (FilterMode.Bilinear) for UI panels,
    /// glowing greatsword slash arcs, soft particles, drifting petals, and contact shadows.
    /// </summary>
    public static class SpriteFactory
    {
        public const float PixelsPerUnit = 100f;

        static Sprite _lightSlashArc;
        static Sprite _heavySlashArc;
        static Sprite _uiBox;
        static Sprite _uiCircle;
        static Sprite _softDot;
        static Sprite _leafPetal;
        static Sprite _contactShadow;

        public static Sprite LightSlashArc => _lightSlashArc != null ? _lightSlashArc : (_lightSlashArc = BuildSlashArc(false));
        public static Sprite HeavySlashArc => _heavySlashArc != null ? _heavySlashArc : (_heavySlashArc = BuildSlashArc(true));
        public static Sprite UiBox => _uiBox != null ? _uiBox : (_uiBox = BuildRoundedBox());
        public static Sprite UiCircle => _uiCircle != null ? _uiCircle : (_uiCircle = BuildSmoothCircle(96));
        public static Sprite PixelDot => _softDot != null ? _softDot : (_softDot = BuildSoftDot(64));
        public static Sprite LeafPetal => _leafPetal != null ? _leafPetal : (_leafPetal = BuildLeafPetal(48));
        public static Sprite ContactShadow => _contactShadow != null ? _contactShadow : (_contactShadow = BuildContactShadow(128, 32));

        static Texture2D CreateTex(int w, int h)
        {
            var tex = new Texture2D(w, h, TextureFormat.RGBA32, false)
            {
                filterMode = FilterMode.Bilinear,
                wrapMode = TextureWrapMode.Clamp
            };
            tex.SetPixels(new Color[w * h]);
            return tex;
        }

        static Sprite Finalize(Texture2D tex, Vector2 pivot, Vector4 border = default, float ppu = PixelsPerUnit)
        {
            tex.Apply();
            return Sprite.Create(tex, new Rect(0, 0, tex.width, tex.height), pivot, ppu, 0, SpriteMeshType.FullRect, border);
        }

        static Sprite BuildSlashArc(bool heavy)
        {
            int size = heavy ? 256 : 192;
            var tex = CreateTex(size, size);
            float c = size * 0.5f;
            float rOuter = size * 0.48f;
            float rInner = heavy ? size * 0.24f : size * 0.30f;

            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    float dx = x - c, dy = y - c;
                    float r = Mathf.Sqrt(dx * dx + dy * dy);
                    if (r < rInner || r > rOuter) continue;

                    float ang = Mathf.Atan2(dy, dx) * Mathf.Rad2Deg; // -180..180
                    float arcFade;
                    if (heavy)
                    {
                        // Sweeping ~260 deg overhead circular arc (from behind-left, over top, slamming front-right)
                        float a = (ang + 360f) % 360f;
                        // Active from 325..360 and 0..235 (gap at bottom 235..325)
                        if (a > 235f && a < 325f) continue;
                        float distFromLead = a >= 325f ? (a - 325f) : (a + 35f);
                        float tArc = Mathf.Clamp01(distFromLead / 270f);
                        // Brightest at leading front edge, tapering smoothly along tail
                        arcFade = Mathf.Sin(tArc * Mathf.PI) * Mathf.Lerp(1.0f, 0.35f, tArc);
                    }
                    else
                    {
                        if (ang < -72f || ang > 72f) continue;
                        float tArc = 1f - Mathf.Abs(ang) / 72f;
                        arcFade = Mathf.Pow(tArc, 0.7f);
                    }

                    float radial = (r - rInner) / (rOuter - rInner);
                    float edgeSoft = Mathf.Sin(radial * Mathf.PI);
                    float alpha = Mathf.Clamp01(edgeSoft * arcFade * 1.15f);

                    Color col = heavy
                        ? Color.Lerp(Palette.SlashHeavyEdge, Color.Lerp(Palette.SlashHeavyCore, Palette.SlashLight, Mathf.Clamp01((radial - 0.45f) * 2f)), radial)
                        : Color.Lerp(Palette.UiAccent, Palette.SlashLight, radial);
                    col.a = alpha;
                    tex.SetPixel(x, y, col);
                }
            }
            return Finalize(tex, new Vector2(0.5f, 0.5f), default, heavy ? 42f : 48f);
        }

        static Sprite BuildRoundedBox()
        {
            const int s = 48;
            const float rad = 10f;
            var tex = CreateTex(s, s);
            for (int y = 0; y < s; y++)
            {
                for (int x = 0; x < s; x++)
                {
                    float cx = Mathf.Clamp(x, rad, s - 1 - rad);
                    float cy = Mathf.Clamp(y, rad, s - 1 - rad);
                    float d = Vector2.Distance(new Vector2(x, y), new Vector2(cx, cy));
                    float a = Mathf.Clamp01(rad - d + 0.5f);
                    tex.SetPixel(x, y, new Color(1f, 1f, 1f, a));
                }
            }
            return Finalize(tex, new Vector2(0.5f, 0.5f), new Vector4(12, 12, 12, 12));
        }

        static Sprite BuildSmoothCircle(int size)
        {
            var tex = CreateTex(size, size);
            float c = (size - 1) * 0.5f;
            float r = c - 2f;
            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    float d = Vector2.Distance(new Vector2(x, y), new Vector2(c, c));
                    float a = Mathf.Clamp01(r - d + 1f);
                    tex.SetPixel(x, y, new Color(1f, 1f, 1f, a));
                }
            }
            return Finalize(tex, new Vector2(0.5f, 0.5f));
        }

        static Sprite BuildSoftDot(int size)
        {
            var tex = CreateTex(size, size);
            float c = (size - 1) * 0.5f;
            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    float d = Vector2.Distance(new Vector2(x, y), new Vector2(c, c)) / c;
                    float a = Mathf.Pow(Mathf.Clamp01(1f - d), 1.8f);
                    tex.SetPixel(x, y, new Color(1f, 1f, 1f, a));
                }
            }
            return Finalize(tex, new Vector2(0.5f, 0.5f));
        }

        static Sprite BuildLeafPetal(int size)
        {
            var tex = CreateTex(size, size);
            float c = (size - 1) * 0.5f;
            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    float nx = (x - c) / (size * 0.36f);
                    float ny = (y - c) / (size * 0.20f);
                    float pinch = 1f - Mathf.Abs(nx) * 0.45f;
                    float d = (nx * nx) + (ny * ny) / Mathf.Max(0.15f, pinch * pinch);
                    float a = Mathf.Clamp01((1f - d) * 3.5f);
                    tex.SetPixel(x, y, new Color(1f, 1f, 1f, a));
                }
            }
            return Finalize(tex, new Vector2(0.5f, 0.5f));
        }

        static Sprite BuildContactShadow(int w, int h)
        {
            var tex = CreateTex(w, h);
            float cx = (w - 1) * 0.5f;
            float cy = (h - 1) * 0.5f;
            for (int y = 0; y < h; y++)
            {
                for (int x = 0; x < w; x++)
                {
                    float dx = (x - cx) / cx;
                    float dy = (y - cy) / cy;
                    float d = Mathf.Sqrt(dx * dx + dy * dy);
                    float a = Mathf.Pow(Mathf.Clamp01(1f - d), 2.0f) * 0.52f;
                    Color c = Palette.ShadowDark;
                    c.a = a;
                    tex.SetPixel(x, y, c);
                }
            }
            return Finalize(tex, new Vector2(0.5f, 0.5f), default, 64f);
        }
    }
}
