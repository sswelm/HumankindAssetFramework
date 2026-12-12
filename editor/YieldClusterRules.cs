// YieldClusterRules.cs — the PURE rules of "small amounts as icons" (2026-12-10, docs/Yield-Icons.md).
//
// A tile's yield of 1 to 5 is drawn as that many small icons with no number, the way Civilization 6 does it; a
// larger amount keeps the game's one icon and its number. No game type, no Unity type, no reflection here: the
// tests drive every rule directly. YieldIconClusters.cs carries the rules into the running game.
//
// What the game does (read from its code and its disassembled kernel and shaders on 2026-12-10):
//   * PresentationFimsController packs a tile's seven yields into four 32-bit words (FxComponentFIMS.FIMSIContent):
//     seven slots of (type, 6 bits; amount + 100, 10 bits), two a word, the high half first, and in the last word's
//     low byte one flag a slot. The types are Food 0, Industry 1, Money 2, Science 3, Influence 4, PublicOrder 5,
//     Faith 6 (the controller's own constants).
//   * The kernel CSAddFIMSParticle makes one particle per slot whose amount is not 0, placed in a ring by the number
//     of such slots. The slot's TYPE picks a row of a table (FIMSIEvolverMaterialInfo): which output layer draws the
//     particle and which cell of that layer's sheet is its picture. The amount sets the particle's size,
//     1.6 * (1 - 2^(-1.038741 * |amount|)), and is the number the layer's first pass writes beside the icon. (The
//     disassembly's "exp" is a power of TWO; in the source this was 1.6 * (1 - e^(-0.72 * |amount|)). Read as a
//     power of e until the review of #360: 0.82 for an amount of 1, not 1.03.)
//   * The number cannot be switched off for one particle: both passes of the game's layer share one material.
// So a cluster is a NEW type: its row sends the particle to a second layer, a copy of the game's that has only the
// icon pass, whose sheet holds one cell per (yield, amount) with that many icons painted in it. Recode below is
// the whole change to what the game sends: the type and the amount of a slot, nothing else.
//
// Level 3 (2026-12-10): that second layer can be drawn by HAF's own shader (shaders/HafYieldIcons.hlsl) in place of
// the game's. It stands the icons up, and it writes an amount over its icon, so a larger amount moves to our layer
// too: seven more types, one large icon a yield, and a cell with the ten digits the shader writes with.

using System;
using System.Collections.Generic;
using System.Globalization;
using Newtonsoft.Json.Linq;
using R = HumankindAssetFramework.YieldIconRules;

namespace HumankindAssetFramework
{
    internal static class YieldClusterRules
    {
        /// <summary>The largest amount drawn as icons. Six icons in one cell are too small to count.</summary>
        internal const int MaxCount = 5;
        /// <summary>The tile yields: the first seven types of the game's table.</summary>
        internal const int Yields = 7;
        /// <summary>The cluster cells: one per yield and amount, cells 0 to 34 of our sheet.</summary>
        internal const int ClusterCells = Yields * MaxCount;
        /// <summary>
        /// The types this adds to the game's table: one per cluster cell, then one per yield for a larger amount
        /// drawn by HAF's shader as one icon with its number (cells 35 to 41). Rows nobody sends a type for
        /// while that shader is off.
        /// </summary>
        internal const int TypeCount = ClusterCells + Yields;
        /// <summary>A slot's type is 6 bits.</summary>
        internal const int TypeLimit = 64;

        // The controller's constants (FoodIndex 0 ... FaithIndex 6), as the file names of YieldIconRules.Cells.
        [ProcessLived("literal table: the game's yield type index to the yield's name")]
        internal static readonly string[] TypeNames = { "Food", "Industry", "Money", "Science", "Influence", "PublicOrder", "Faith" };

        // ---- settings ----

        internal sealed class Settings
        {
            /// <summary>Off = every amount keeps the game's one icon and its number.</summary>
            public bool Enabled;
            /// <summary>Amounts 1 to this are drawn as icons.</summary>
            public int Max = MaxCount;
            /// <summary>Width of one icon, as a share of the cluster's cell.</summary>
            public float IconSize = DefaultIconSize;
            /// <summary>Distance between two neighbours, in icon widths. Under 1 they overlap.</summary>
            public float Spread = DefaultSpread;
            /// <summary>Width of the dark rim round each icon, as a share of the cell. 0 = none.</summary>
            public float Outline = DefaultOutline;
            /// <summary>
            /// On = our layer is drawn by HAF's own shader, not the game's: the three settings below apply, and a
            /// larger amount is one icon with its number on our layer too.
            /// </summary>
            public bool Shader;
            /// <summary>0 = the icons lie on the ground as the game draws them, 1 = they stand and face the camera.</summary>
            public float Stand = DefaultStand;
            /// <summary>Width of a larger amount's one icon, as a share of the cell.</summary>
            public float BigSize = DefaultBigSize;
            /// <summary>Height of a larger amount's digits, as a share of the cell.</summary>
            public float NumberSize = DefaultNumberSize;
        }

        internal const float DefaultIconSize = 0.42f, DefaultSpread = 0.85f, DefaultOutline = 0.02f;
        internal const float MinIconSize = 0.15f, MaxIconSize = 1f, MinSpread = 0.3f, MaxSpread = 1.5f, MaxOutline = 0.08f;
        internal const float DefaultStand = 1f, DefaultBigSize = 0.8f, DefaultNumberSize = 0.4f;
        /// <summary>Where the Icon size slider ends in both dialogs. The file may hold up to <see cref="MaxIconSize"/>.</summary>
        internal const float SliderMaxIconSize = 0.7f;

        /// <summary>
        /// A yield particle's size for an amount, as a share of its largest: the kernel's rule (this file's
        /// header), 1.6 * (1 - 2^(-1.038741 * |amount|)), without the 1.6. 0.51 for an amount of 1, 0.97 for 5,
        /// 1 from about 9 up and for a cluster's slot (<see cref="Mark"/>). The game's own icon and HAF's single
        /// icon are both drawn in a quad of this size.
        /// </summary>
        internal static double SizeShare(int amount) => 1.0 - Math.Pow(2.0, -1.038741 * Math.Abs(amount));
        internal const float MinBigSize = 0.3f, MaxBigSize = 1f, MinNumberSize = 0.15f, MaxNumberSize = 0.7f;

        /// <summary>
        /// The seven sliders back at the values a new <see cref="Settings"/> starts with. The two boxes (Enabled,
        /// Shader) stay as they are: they say whether, the sliders say how. These are HAF's own values: the game
        /// draws no clusters, so it has none to give ("Defaults" in both dialogs).
        /// </summary>
        internal static void ResetSliders(Settings s)
        {
            if (s == null) return;
            var fresh = new Settings();
            s.Max = fresh.Max; s.IconSize = fresh.IconSize; s.Spread = fresh.Spread; s.Outline = fresh.Outline;
            s.Stand = fresh.Stand; s.BigSize = fresh.BigSize; s.NumberSize = fresh.NumberSize;
        }

        /// <summary>True when <see cref="ResetSliders"/> would change nothing the file holds (four decimals, as it is written).</summary>
        internal static bool SlidersAtDefault(Settings s)
        {
            if (s == null) return true;
            var fresh = new Settings();
            return s.Max == fresh.Max && Held(s.IconSize, fresh.IconSize) && Held(s.Spread, fresh.Spread) && Held(s.Outline, fresh.Outline)
                && Held(s.Stand, fresh.Stand) && Held(s.BigSize, fresh.BigSize) && Held(s.NumberSize, fresh.NumberSize);
        }

        static bool Held(float a, float b) => Math.Round((double)a, 4) == Math.Round((double)b, 4);

        /// <summary>The starting values in words, for the Defaults button's tooltip in both dialogs: from the values, never typed twice.</summary>
        internal static string SliderDefaultsText()
        {
            var fresh = new Settings();
            return "Up to " + fresh.Max.ToString(CultureInfo.InvariantCulture) + ", Icon size " + R.Text(fresh.IconSize) + ", Spacing " + R.Text(fresh.Spread)
                 + ", Dark rim " + R.Text(fresh.Outline) + ", Stand up " + R.Text(fresh.Stand) + ", Single icon size " + R.Text(fresh.BigSize)
                 + ", Number size " + R.Text(fresh.NumberSize);
        }

        /// <summary>The "clusters" object of the file. A wrong entry is left at its default and named.</summary>
        internal static void Parse(JObject o, Settings s, List<string> problems)
        {
            foreach (var p in o.Properties())
            {
                switch (p.Name)
                {
                    case "enabled":
                        if (p.Value.Type == JTokenType.Boolean) s.Enabled = (bool)p.Value;
                        else problems?.Add("clusters \"enabled\" is not true or false: left off");
                        break;
                    case "max":
                    {
                        // by its text, as sheetScale is: a number too large for an int must not throw out of the parse
                        string text = p.Value.Type == JTokenType.Integer ? p.Value.ToString() : "";
                        if (text.Length == 1 && text[0] >= '1' && text[0] <= '0' + MaxCount) s.Max = text[0] - '0';
                        else problems?.Add($"clusters \"max\" is not a whole number from 1 to {MaxCount}: {MaxCount} is used");
                        break;
                    }
                    case "iconSize": s.IconSize = Number(p, DefaultIconSize, MinIconSize, MaxIconSize, problems); break;
                    case "spread": s.Spread = Number(p, DefaultSpread, MinSpread, MaxSpread, problems); break;
                    case "outline": s.Outline = Number(p, DefaultOutline, 0f, MaxOutline, problems); break;
                    case "shader":
                        if (p.Value.Type == JTokenType.Boolean) s.Shader = (bool)p.Value;
                        else problems?.Add("clusters \"shader\" is not true or false: left off");
                        break;
                    case "stand": s.Stand = Number(p, DefaultStand, 0f, 1f, problems); break;
                    case "bigSize": s.BigSize = Number(p, DefaultBigSize, MinBigSize, MaxBigSize, problems); break;
                    case "numberSize": s.NumberSize = Number(p, DefaultNumberSize, MinNumberSize, MaxNumberSize, problems); break;
                    default:
                        problems?.Add($"clusters \"{p.Name}\" is not a setting of this file: ignored");
                        break;
                }
            }
        }

        static float Number(JProperty p, float fallback, float min, float max, List<string> problems)
        {
            if (p.Value.Type != JTokenType.Float && p.Value.Type != JTokenType.Integer)
            {
                problems?.Add($"clusters \"{p.Name}\" is not a number: {R.Text(fallback)} is used");
                return fallback;
            }
            float v = (float)(double)p.Value;
            if (float.IsNaN(v) || float.IsInfinity(v)) { problems?.Add($"clusters \"{p.Name}\" is not a number: {R.Text(fallback)} is used"); return fallback; }
            float held = v < min ? min : v > max ? max : v;
            if (held != v) problems?.Add($"clusters \"{p.Name}\": held to {R.Text(held)} (it runs from {R.Text(min)} to {R.Text(max)})");
            return held;
        }

        internal static JObject ToJson(Settings s) => new JObject
        {
            ["enabled"] = s.Enabled,
            ["max"] = s.Max < 1 ? 1 : s.Max > MaxCount ? MaxCount : s.Max,
            ["iconSize"] = Math.Round((double)s.IconSize, 4),
            ["spread"] = Math.Round((double)s.Spread, 4),
            ["outline"] = Math.Round((double)s.Outline, 4),
            ["shader"] = s.Shader,
            ["stand"] = Math.Round((double)s.Stand, 4),
            ["bigSize"] = Math.Round((double)s.BigSize, 4),
            ["numberSize"] = Math.Round((double)s.NumberSize, 4),
        };

        // ---- what the game sends: four words a tile ----

        internal const int WordsPerTile = 4;
        const int AmountDelta = 100;       // FxComponentFIMS.EncodedFIMSIValueDelta
        const int AmountMask = 0x3FF, TypeMask = 0x3F;
        /// <summary>
        /// The amount a cluster slot carries, whichever shader draws our layer. Two readers:
        /// the kernel sizes the particle by it, and from 9 up the size it stores is its largest (code 419 of
        /// 1.6 * 262.14), so every cluster cell is drawn at one size; and HAF's shader writes a slot's amount over
        /// its icon unless the amount is this or more, which is how it knows a cluster. The game's own icon
        /// program reads only "not 0". No tile yields 900 (the field ends at 923); a real amount that large stays
        /// the game's. One value for both shaders, so HAF's shader never meets a cluster it would write "9" on
        /// (until the review of #360 the game's shader was sent 9).
        /// </summary>
        internal const int Mark = 900;

        /// <summary>The type of the cluster of <paramref name="count"/> icons of a yield, after the game's own <paramref name="baseTypes"/> rows.</summary>
        internal static int ClusterType(int baseTypes, int yield, int count) => baseTypes + Cell(yield, count);

        /// <summary>The cluster's cell on our sheet, 0 to 34.</summary>
        internal static int Cell(int yield, int count) => yield * MaxCount + (count - 1);

        /// <summary>The cell of a yield's one large icon, 35 to 41: what a larger amount is drawn from by HAF's shader.</summary>
        internal static int BigCell(int yield) => ClusterCells + yield;

        /// <summary>The type of a larger amount of a yield while HAF's shader draws our layer.</summary>
        internal static int BigType(int baseTypes, int yield) => baseTypes + BigCell(yield);

        /// <summary>The cell that holds the ten digits. No type points at it: the shader is given each digit's place.</summary>
        internal const int DigitCell = TypeCount;

        /// <summary>
        /// Recodes the tiles in place and returns how many slots were changed. A slot is changed when its type is
        /// one of the seven yields and its amount is 1 to <paramref name="max"/>: its type becomes the cluster's
        /// and its amount <see cref="Mark"/>. Everything else stays to the bit: a slot of 0 (no particle), a
        /// negative amount, a larger one, another type, the flags, and the low half of the fourth word.
        /// <para>With <paramref name="numbers"/> (HAF's shader draws our layer) a larger amount below the mark is
        /// changed too: its type becomes the yield's <see cref="BigType"/> and its amount stays, for the shader
        /// to write.</para>
        /// </summary>
        internal static int Recode(int[] words, int tiles, int baseTypes, int max, bool numbers = false)
        {
            if (words == null || tiles <= 0 || words.Length < tiles * WordsPerTile) return 0;
            if (max < 1 || baseTypes < Yields || baseTypes + TypeCount > TypeLimit) return 0;
            if (max > MaxCount) max = MaxCount;
            int changed = 0;
            for (int t = 0; t < tiles; t++)
            {
                int o = t * WordsPerTile;
                for (int k = 0; k < WordsPerTile; k++)
                {
                    uint w = (uint)words[o + k];
                    uint was = w;
                    w = Slot(w, 16, baseTypes, max, numbers, ref changed);
                    if (k < WordsPerTile - 1) w = Slot(w, 0, baseTypes, max, numbers, ref changed);   // the fourth word's low half is the flags
                    if (w != was) words[o + k] = (int)w;
                }
            }
            return changed;
        }

        static uint Slot(uint w, int shift, int baseTypes, int max, bool numbers, ref int changed)
        {
            int amount = (int)((w >> shift) & AmountMask) - AmountDelta;
            if (amount < 1) return w;
            if (amount > max && (!numbers || amount >= Mark)) return w;
            int type = (int)((w >> (shift + 10)) & TypeMask);
            if (type >= Yields) return w;
            uint slot = amount <= max
                ? (uint)(ClusterType(baseTypes, type, amount) << 10) | (uint)(Mark + AmountDelta)
                : (uint)(BigType(baseTypes, type) << 10) | (uint)(amount + AmountDelta);
            changed++;
            return (w & ~(0xFFFFu << shift)) | (slot << shift);
        }

        // ---- our sheet: a square of square cells ----

        /// <summary>Cells a row and rows: 7 x 7 holds the 35 cluster cells, the 7 large icons and the digits' cell.</summary>
        internal const int Grid = 7;
        /// <summary>One cell in pixels, and the clear band round it (the shader reads between pixels at a cell's edge).</summary>
        internal const int CellPx = 256, Gutter = 8;
        internal const int Pitch = CellPx + 2 * Gutter;
        internal const int SheetPx = Grid * Pitch;

        /// <summary>A cell's bottom left pixel on the sheet.</summary>
        internal static void CellOrigin(int cell, out int x, out int y)
        {
            x = (cell % Grid) * Pitch + Gutter;
            y = (cell / Grid) * Pitch + Gutter;
        }

        /// <summary>A cell's rectangle in texture coordinates, as the game's own table holds one: u0, v0, u1, v1.</summary>
        internal static void CellUv(int cell, out float u0, out float v0, out float u1, out float v1)
        {
            CellOrigin(cell, out int x, out int y);
            u0 = x / (float)SheetPx; v0 = y / (float)SheetPx;
            u1 = (x + CellPx) / (float)SheetPx; v1 = (y + CellPx) / (float)SheetPx;
        }

        /// <summary>
        /// The cluster layer's _IconSize. The icon pass draws a cell inside a square window of this width, in
        /// texture coordinates, round the cell's middle (read from the shader), so a window as wide as the cell
        /// shows the whole cell. One number for both directions: that is why the sheet is square.
        /// </summary>
        internal const float IconSizeLook = CellPx / (float)SheetPx;

        /// <summary>The name a cell goes by in our sheet's table: 32 hexadecimal digits, as the game's own names are.</summary>
        internal static string CellGuid(int cell) => "48414659" + cell.ToString("x24", CultureInfo.InvariantCulture);

        // ---- where the icons sit in a cell ----

        /// <summary>
        /// The middles of <paramref name="count"/> icons in a cell that runs 0 to 1 both ways, x then y, in the
        /// order they are painted (the far row first, so a near icon overlaps a far one). 1: the middle. 2: side
        /// by side. 3: two below, one above. 4: a square. 5: the five of a die. When the icons would reach over
        /// the cell's edge the pattern is drawn closer together; an icon wider than the cell is cut by the cell.
        /// <paramref name="extent"/> is the width that has to stay inside: the icon with its rim.
        /// </summary>
        internal static float[] Layout(int count, float iconSize, float spread, float extent)
        {
            if (count < 1) count = 1;
            if (count > MaxCount) count = MaxCount;
            float d = iconSize * spread;
            float[] p;
            switch (count)
            {
                case 1: p = new[] { 0f, 0f }; break;
                case 2: p = new[] { -d / 2, 0f, d / 2, 0f }; break;
                case 3: { float h = d * 0.4330127f; p = new[] { 0f, h, -d / 2, -h, d / 2, -h }; break; }
                case 4: p = new[] { -d / 2, d / 2, d / 2, d / 2, -d / 2, -d / 2, d / 2, -d / 2 }; break;
                default: { float a = d * 0.7071068f; p = new[] { -a, a, a, a, 0f, 0f, -a, -a, a, -a }; break; }
            }
            float reach = 0f;
            for (int i = 0; i < p.Length; i++) reach = Math.Max(reach, Math.Abs(p[i]));
            float room = 0.5f - Math.Max(extent, iconSize) / 2;
            float k = reach > room && reach > 0f ? Math.Max(room, 0f) / reach : 1f;
            for (int i = 0; i < p.Length; i++) p[i] = 0.5f + p[i] * k;
            return p;
        }

        // ---- pixels: RGBA, four bytes a pixel, rows from the bottom ----

        /// <summary>
        /// One icon as it is stamped into a cell: the picture at <paramref name="iconPx"/>, a dark rim of
        /// <paramref name="rimPx"/> round its shape, and every pixel that stays transparent in the colour of what
        /// lies beside it (YieldIconRules.Bleed: the shader reads between pixels). The stamp is
        /// iconPx + 2 * rimPx wide; null when there is no picture.
        /// </summary>
        internal static byte[] Stamp(byte[] icon, int iw, int ih, int iconPx, int rimPx, out int size)
        {
            size = 0;
            if (iconPx < 1 || rimPx < 0) return null;
            var small = R.Resample(icon, iw, ih, iconPx, iconPx);
            if (small == null) return null;
            size = iconPx + 2 * rimPx;
            var stamp = new byte[size * size * 4];
            if (rimPx > 0)
            {
                var grown = Grow(small, iconPx, rimPx);
                for (int i = 0; i < size * size; i++)
                {
                    int o = i * 4;
                    stamp[o] = RimR; stamp[o + 1] = RimG; stamp[o + 2] = RimB;
                    stamp[o + 3] = (byte)((grown[i] * RimA + 127) / 255);
                }
            }
            Over(stamp, size, size, small, iconPx, iconPx, rimPx, rimPx);
            R.Bleed(stamp, size, size, 4);
            return stamp;
        }

        /// <summary>
        /// The picture's shape grown by <paramref name="r"/> pixels: for every pixel of a square 2 r wider, the
        /// largest alpha of the picture within the distance r. Row by row: the largest alpha within h pixels left
        /// and right is kept for every h up to r, and a pixel then takes, of each row within r, the span that row's
        /// height leaves of the circle. The cost grows with r, not with r squared (a 20 px rim on a 256 px icon was
        /// 147 million steps the plain way).
        /// </summary>
        internal static byte[] Grow(byte[] px, int size, int r)
        {
            int outSize = size + 2 * r;
            var result = new byte[outSize * outSize];
            if (px == null || size <= 0 || r < 0 || px.Length < size * size * 4) return result;
            // spans[h][y * outSize + x]: the largest alpha of row y of the picture within h of x (x in the grown square)
            var spans = new byte[r + 1][];
            spans[0] = new byte[size * outSize];
            for (int y = 0; y < size; y++)
                for (int x = 0; x < size; x++) spans[0][y * outSize + x + r] = px[(y * size + x) * 4 + 3];
            for (int h = 1; h <= r; h++)
            {
                var prev = spans[h - 1]; var cur = spans[h] = new byte[size * outSize];
                for (int y = 0; y < size; y++)
                {
                    int row = y * outSize;
                    for (int x = 0; x < outSize; x++)
                    {
                        byte m = prev[row + x];
                        if (x - h >= 0) { byte a = spans[0][row + x - h]; if (a > m) m = a; }
                        if (x + h < outSize) { byte a = spans[0][row + x + h]; if (a > m) m = a; }
                        cur[row + x] = m;
                    }
                }
            }
            var half = new int[r + 1];   // for a row dy away: how far left and right the circle reaches
            for (int dy = 0; dy <= r; dy++) half[dy] = (int)Math.Floor(Math.Sqrt(r * r - dy * dy));
            for (int y = 0; y < outSize; y++)
            {
                int sy0 = Math.Max(0, y - 2 * r), sy1 = Math.Min(size - 1, y);
                for (int x = 0; x < outSize; x++)
                {
                    byte best = 0;
                    for (int sy = sy0; sy <= sy1; sy++)
                    {
                        int dy = Math.Abs(sy + r - y);
                        byte a = spans[half[dy]][sy * outSize + x];
                        if (a > best) { best = a; if (best == 255) break; }
                    }
                    result[y * outSize + x] = best;
                }
            }
            return result;
        }

        // The rim's colour: the game's own disc colour (_DiscInteriorColor 0.196), a little see-through.
        internal const byte RimR = 50, RimG = 50, RimB = 50, RimA = 230;

        /// <summary>
        /// Paints a picture over another at x, y (its bottom left; it may reach outside and is cut). Plain alpha
        /// blending, colours not multiplied by alpha. Where nothing was painted yet the picture's colour is taken
        /// even at alpha 0, so the colour a stamp carries under its transparent edge comes along.
        /// </summary>
        internal static void Over(byte[] dst, int dw, int dh, byte[] src, int sw, int sh, int x, int y)
        {
            if (dst == null || src == null || dw <= 0 || dh <= 0 || sw <= 0 || sh <= 0) return;
            if (dst.Length < dw * dh * 4 || src.Length < sw * sh * 4) return;
            for (int sy = 0; sy < sh; sy++)
            {
                int ty = y + sy;
                if (ty < 0 || ty >= dh) continue;
                for (int sx = 0; sx < sw; sx++)
                {
                    int tx = x + sx;
                    if (tx < 0 || tx >= dw) continue;
                    int s = (sy * sw + sx) * 4, d = (ty * dw + tx) * 4;
                    int sa = src[s + 3], da = dst[d + 3];
                    if (da == 0) { dst[d] = src[s]; dst[d + 1] = src[s + 1]; dst[d + 2] = src[s + 2]; dst[d + 3] = (byte)sa; continue; }
                    if (sa == 0) continue;
                    if (sa == 255) { dst[d] = src[s]; dst[d + 1] = src[s + 1]; dst[d + 2] = src[s + 2]; dst[d + 3] = 255; continue; }
                    int rest = da * (255 - sa);             // of 255 * 255
                    int outA = sa * 255 + rest;             // of 255 * 255
                    dst[d] = (byte)((src[s] * sa * 255 + dst[d] * rest + outA / 2) / outA);
                    dst[d + 1] = (byte)((src[s + 1] * sa * 255 + dst[d + 1] * rest + outA / 2) / outA);
                    dst[d + 2] = (byte)((src[s + 2] * sa * 255 + dst[d + 2] * rest + outA / 2) / outA);
                    dst[d + 3] = (byte)((outA + 127) / 255);
                }
            }
        }

        /// <summary>Pixels of an icon and of its rim for these settings, in a cell of <paramref name="cellPx"/>.</summary>
        internal static void StampSizes(Settings s, int cellPx, out int iconPx, out int rimPx)
        {
            iconPx = Math.Max(1, (int)Math.Round(s.IconSize * (double)cellPx));
            rimPx = Math.Max(0, (int)Math.Round(s.Outline * (double)cellPx));
        }

        /// <summary>
        /// Paints the cluster of <paramref name="count"/> stamps into the sheet's cell. The cell is cleared first;
        /// what a stamp reaches beyond the cell is cut, so nothing lands in the band between cells.
        /// </summary>
        internal static void PaintCell(byte[] sheet, int cell, byte[] stamp, int stampSize, int iconPx, int count, Settings s)
        {
            if (sheet == null || stamp == null || sheet.Length < SheetPx * SheetPx * 4) return;
            var px = new byte[CellPx * CellPx * 4];
            var at = Layout(count, iconPx / (float)CellPx, s.Spread, stampSize / (float)CellPx);
            for (int i = 0; i < at.Length; i += 2)
            {
                int x = (int)Math.Round(at[i] * (double)CellPx - stampSize / 2.0);
                int y = (int)Math.Round(at[i + 1] * (double)CellPx - stampSize / 2.0);
                Over(px, CellPx, CellPx, stamp, stampSize, stampSize, x, y);
            }
            CellOrigin(cell, out int cx, out int cy);
            R.Blit(sheet, SheetPx, SheetPx, cx, cy, px, CellPx, CellPx);
        }

        // ---- the large icon of a larger amount, and its number (HAF's shader) ----

        /// <summary>
        /// Pixels of a yield's one large icon and of its rim. The rim is the clusters' own; the icon gives way
        /// to it, so the two stay inside the cell.
        /// </summary>
        internal static void BigStampSizes(Settings s, int cellPx, out int iconPx, out int rimPx)
        {
            rimPx = Math.Max(0, (int)Math.Round(s.Outline * (double)cellPx));
            iconPx = Math.Max(1, (int)Math.Round(s.BigSize * (double)cellPx));
            if (iconPx + 2 * rimPx > cellPx) iconPx = Math.Max(1, cellPx - 2 * rimPx);
        }

        /// <summary>Paints one stamp into the middle of a cell. The cell is cleared first.</summary>
        internal static void PaintBigCell(byte[] sheet, int cell, byte[] stamp, int stampSize)
        {
            if (sheet == null || stamp == null || sheet.Length < SheetPx * SheetPx * 4) return;
            var px = new byte[CellPx * CellPx * 4];
            int at = (int)Math.Round(CellPx / 2.0 - stampSize / 2.0);
            Over(px, CellPx, CellPx, stamp, stampSize, stampSize, at, at);
            CellOrigin(cell, out int cx, out int cy);
            R.Blit(sheet, SheetPx, SheetPx, cx, cy, px, CellPx, CellPx);
        }

        /// <summary>A digit's box in the digits' cell: four a row, three rows, the 0 at the bottom left.</summary>
        internal const int DigitBoxW = 64, DigitBoxH = 85, DigitColumns = 4;
        /// <summary>A digit's box, width over height.</summary>
        internal const float DigitBoxAspect = DigitBoxW / (float)DigitBoxH;
        /// <summary>
        /// From one digit of a number to the next, in digit heights. Less than the box is wide: the shader
        /// shows the middle of each box, so the rims of two neighbours run into one another.
        /// </summary>
        internal const float DigitAdvance = 0.56f;
        // a digit's stroke and its dark rim, in digit heights; its drawing is this much smaller than its box
        const double DigitStroke = 0.13, DigitRim = 0.06, DigitFit = 0.85;
        /// <summary>The number sits this far above the cell's bottom edge, in cell heights.</summary>
        internal const float NumberBottom = 0.02f;

        /// <summary>A digit's rectangle on the sheet in texture coordinates: u0, v0, u1, v1.</summary>
        internal static void DigitUv(int digit, out float u0, out float v0, out float u1, out float v1)
        {
            CellOrigin(DigitCell, out int x, out int y);
            x += (digit % DigitColumns) * DigitBoxW; y += (digit / DigitColumns) * DigitBoxH;
            u0 = x / (float)SheetPx; v0 = y / (float)SheetPx;
            u1 = (x + DigitBoxW) / (float)SheetPx; v1 = (y + DigitBoxH) / (float)SheetPx;
        }

        /// <summary>
        /// The shader's _HafNumber: where a larger amount's number is written in its cell (0 to 1 both ways).
        /// x, y = the number's middle, z = a digit's height, w = from one digit to the next, in digit heights.
        /// </summary>
        internal static void NumberPlace(Settings s, out float x, out float y, out float height, out float advance)
        {
            height = s.NumberSize < MinNumberSize ? MinNumberSize : s.NumberSize > MaxNumberSize ? MaxNumberSize : s.NumberSize;
            x = 0.5f; y = NumberBottom + height / 2; advance = DigitAdvance;
        }

        // The ten digits as strokes: polylines of x, y pairs in a design square 0.62 wide and 1 tall, y up.
        // Drawn in code so that no font file is shipped. Made once.
        [ProcessLived("the ten digits' strokes, computed once from the literal shapes in DigitLines")]
        static double[][][] digitLines;

        static double[] Arc(double cx, double cy, double rx, double ry, double from, double to, int steps)
        {
            var p = new double[(steps + 1) * 2];
            for (int i = 0; i <= steps; i++)
            {
                double a = (from + (to - from) * i / steps) * Math.PI / 180.0;
                p[i * 2] = cx + rx * Math.Cos(a); p[i * 2 + 1] = cy + ry * Math.Sin(a);
            }
            return p;
        }

        static double[] Curve(double x0, double y0, double x1, double y1, double x2, double y2)
        {
            const int steps = 16;
            var p = new double[(steps + 1) * 2];
            for (int i = 0; i <= steps; i++)
            {
                double t = i / (double)steps, u = 1 - t;
                p[i * 2] = u * u * x0 + 2 * u * t * x1 + t * t * x2; p[i * 2 + 1] = u * u * y0 + 2 * u * t * y1 + t * t * y2;
            }
            return p;
        }

        static double[] Join(double[] a, params double[] b)
        {
            var p = new double[a.Length + b.Length];
            Array.Copy(a, p, a.Length); Array.Copy(b, 0, p, a.Length, b.Length);
            return p;
        }

        static double[][][] DigitLines()
        {
            if (digitLines != null) return digitLines;
            return digitLines = new[]
            {
                new[] { Arc(0.31, 0.5, 0.20, 0.40, 0, 360, 40) },
                new[] { new[] { 0.16, 0.70, 0.35, 0.90, 0.35, 0.10 } },
                new[] { Join(Arc(0.31, 0.68, 0.19, 0.22, 170, -45, 24), 0.12, 0.10, 0.51, 0.10) },
                new[] { Arc(0.29, 0.70, 0.19, 0.20, 150, -90, 24), Arc(0.29, 0.30, 0.21, 0.20, 90, -150, 24) },
                new[] { new[] { 0.41, 0.10, 0.41, 0.90, 0.10, 0.34, 0.54, 0.34 } },
                new[] { Join(new[] { 0.48, 0.90, 0.17, 0.90, 0.13, 0.54 }, Arc(0.29, 0.34, 0.21, 0.24, 140, -145, 24)) },
                new[] { Arc(0.31, 0.32, 0.19, 0.22, 0, 360, 32), Curve(0.12, 0.33, 0.11, 0.80, 0.44, 0.90) },
                new[] { new[] { 0.11, 0.90, 0.51, 0.90, 0.25, 0.10 } },
                new[] { Arc(0.31, 0.71, 0.16, 0.19, 0, 360, 32), Arc(0.31, 0.30, 0.19, 0.20, 0, 360, 32) },
                new[] { Arc(0.31, 0.68, 0.19, 0.22, 0, 360, 32), Curve(0.50, 0.67, 0.51, 0.20, 0.18, 0.10) },
            };
        }

        /// <summary>
        /// One digit, <see cref="DigitBoxW"/> by <see cref="DigitBoxH"/>: white strokes with round ends and the
        /// clusters' dark rim round them, on nothing. A pixel that stays transparent carries the rim's colour
        /// (the shader reads between pixels). Null for what is no digit.
        /// </summary>
        internal static byte[] DigitPixels(int digit)
        {
            if (digit < 0 || digit > 9) return null;
            if (digitPixels == null) digitPixels = new byte[10][];
            return digitPixels[digit] ?? (digitPixels[digit] = DrawDigit(digit));
        }

        [ProcessLived("the ten digits' pictures, drawn once: they depend on nothing but the literal shapes. Read only: PaintDigits copies them")]
        static byte[][] digitPixels;

        static byte[] DrawDigit(int digit)
        {
            var lines = DigitLines()[digit];
            var px = new byte[DigitBoxW * DigitBoxH * 4];
            double h = DigitBoxH, half = DigitStroke * h / 2, outer = (DigitStroke / 2 + DigitRim) * h;
            for (int y = 0; y < DigitBoxH; y++)
                for (int x = 0; x < DigitBoxW; x++)
                {
                    // the pixel's middle in the design square: the drawing sits in the box's middle, DigitFit of its size
                    double gx = ((x + 0.5) / h - DigitBoxAspect / 2.0) / DigitFit + 0.31, gy = ((y + 0.5) / h - 0.5) / DigitFit + 0.5;
                    double best = double.MaxValue;
                    foreach (var line in lines)
                        for (int i = 0; i + 3 < line.Length; i += 2)
                        {
                            double ax = line[i], ay = line[i + 1], dx = line[i + 2] - ax, dy = line[i + 3] - ay;
                            double len = dx * dx + dy * dy;
                            double t = len > 0 ? ((gx - ax) * dx + (gy - ay) * dy) / len : 0;
                            t = t < 0 ? 0 : t > 1 ? 1 : t;
                            double ex = gx - ax - t * dx, ey = gy - ay - t * dy, d = ex * ex + ey * ey;
                            if (d < best) best = d;
                        }
                    double away = Math.Sqrt(best) * DigitFit * h;                       // pixels from the nearest stroke's middle
                    double fill = Clamp01(half - away + 0.5), rim = Clamp01(outer - away + 0.5) * RimA / 255.0;
                    double alpha = fill + rim * (1 - fill);
                    double shade = alpha > 0 ? (255.0 * fill + RimR * rim * (1 - fill)) / alpha : RimR;
                    int o = (y * DigitBoxW + x) * 4;
                    px[o] = px[o + 1] = px[o + 2] = (byte)Math.Round(shade);
                    px[o + 3] = (byte)Math.Round(alpha * 255.0);
                }
            return px;
        }

        static double Clamp01(double v) => v < 0 ? 0 : v > 1 ? 1 : v;

        /// <summary>Paints the ten digits into their cell. The cell is cleared first.</summary>
        internal static void PaintDigits(byte[] sheet)
        {
            if (sheet == null || sheet.Length < SheetPx * SheetPx * 4) return;
            CellOrigin(DigitCell, out int cx, out int cy);
            R.Blit(sheet, SheetPx, SheetPx, cx, cy, new byte[CellPx * CellPx * 4], CellPx, CellPx);
            for (int d = 0; d < 10; d++)
                R.Blit(sheet, SheetPx, SheetPx, cx + (d % DigitColumns) * DigitBoxW, cy + (d / DigitColumns) * DigitBoxH, DigitPixels(d), DigitBoxW, DigitBoxH);
        }

        /// <summary>
        /// The whole sheet from the seven yields' pictures: the 35 cluster cells and the digits, and with
        /// <see cref="Settings.Shader"/> the seven large icons (who never ticks that box does not pay for them:
        /// they are the larger half of the painting). Null when a picture could not be scaled;
        /// <paramref name="failedYield"/> then names it.
        /// </summary>
        internal static byte[] PaintSheet(byte[][] icons, int[] widths, int[] heights, Settings s, out int failedYield)
        {
            failedYield = -1;
            if (icons == null || widths == null || heights == null || s == null || icons.Length < Yields || widths.Length < Yields || heights.Length < Yields) return null;
            StampSizes(s, CellPx, out int iconPx, out int rimPx);
            BigStampSizes(s, CellPx, out int bigPx, out int bigRim);
            var sheet = new byte[SheetPx * SheetPx * 4];
            for (int t = 0; t < Yields; t++)
            {
                var stamp = Stamp(icons[t], widths[t], heights[t], iconPx, rimPx, out int size);
                if (stamp == null) { failedYield = t; return null; }
                for (int n = 1; n <= MaxCount; n++) PaintCell(sheet, Cell(t, n), stamp, size, iconPx, n, s);
                if (!s.Shader) continue;
                var big = Stamp(icons[t], widths[t], heights[t], bigPx, bigRim, out int bigSize);
                if (big == null) { failedYield = t; return null; }
                PaintBigCell(sheet, BigCell(t), big, bigSize);
            }
            PaintDigits(sheet);
            return sheet;
        }

        /// <summary>What a sheet is painted from: painted again when any of it changes. The spread to four decimals, as the file holds it.</summary>
        internal static string SheetKey(Settings s, int iconsVersion)
        {
            StampSizes(s, CellPx, out int iconPx, out int rimPx);
            BigStampSizes(s, CellPx, out int bigPx, out int _);
            return iconPx + ":" + rimPx + ":" + Math.Round((double)s.Spread, 4).ToString("0.####", CultureInfo.InvariantCulture) + ":" + (s.Shader ? bigPx.ToString(CultureInfo.InvariantCulture) : "-") + ":" + iconsVersion.ToString(CultureInfo.InvariantCulture);
        }

        /// <summary>
        /// The author's file for each yield, in the game's type order, or null where the game's own glyph is used.
        /// The same matching as the restyle's sheet (YieldIconRules.Place): "Food.png", or the sheet's own name of
        /// the yield's cell.
        /// </summary>
        internal static string[] YieldFiles(IList<R.Entry> entries, IEnumerable<string> fileNames)
        {
            var files = new string[Yields];
            var placed = R.Place(entries, fileNames, null);
            for (int t = 0; t < Yields; t++)
            {
                string sheetName = null;
                foreach (var c in R.Cells) if (c.File == TypeNames[t]) sheetName = c.SheetName;
                int entry = sheetName != null ? R.FindEntry(entries, sheetName) : -1;
                if (entry < 0) continue;
                foreach (var p in placed) if (p.Entry == entry) files[t] = p.File;
            }
            return files;
        }

        /// <summary>The sheet cell's name of a yield's own glyph, or null for a type that is no yield.</summary>
        internal static string SheetName(int type)
        {
            if (type < 0 || type >= Yields) return null;
            foreach (var c in R.Cells) if (c.File == TypeNames[type]) return c.SheetName;
            return null;
        }
    }
}
