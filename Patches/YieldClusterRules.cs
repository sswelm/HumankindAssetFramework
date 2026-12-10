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
//     1.6 * (1 - exp(-1.038741 * |amount|)), and is the number the layer's first pass writes beside the icon.
//   * The number cannot be switched off for one particle: both passes of the game's layer share one material.
// So a cluster is a NEW type: its row sends the particle to a second layer, a copy of the game's that has only the
// icon pass, whose sheet holds one cell per (yield, amount) with that many icons painted in it. Recode below is
// the whole change to what the game sends: the type and the amount of a slot, nothing else.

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
        /// <summary>The types this adds to the game's table: one per yield and amount.</summary>
        internal const int TypeCount = Yields * MaxCount;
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
        }

        internal const float DefaultIconSize = 0.42f, DefaultSpread = 0.85f, DefaultOutline = 0.02f;
        internal const float MinIconSize = 0.15f, MaxIconSize = 1f, MinSpread = 0.3f, MaxSpread = 1.5f, MaxOutline = 0.08f;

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
        };

        // ---- what the game sends: four words a tile ----

        internal const int WordsPerTile = 4;
        const int AmountDelta = 100;       // FxComponentFIMS.EncodedFIMSIValueDelta
        const int AmountMask = 0x3FF, TypeMask = 0x3F;
        /// <summary>
        /// The amount a recoded slot carries. It no longer is a number anyone reads (the cluster layer has no
        /// number pass): it only sets the particle's size, and 9 gives the kernel's largest (1.5999 of 1.6), so
        /// every cluster cell is drawn at one size and the icons in it are as large as they are painted.
        /// </summary>
        internal const int SizeAmount = 9;

        /// <summary>The type of the cluster of <paramref name="count"/> icons of a yield, after the game's own <paramref name="baseTypes"/> rows.</summary>
        internal static int ClusterType(int baseTypes, int yield, int count) => baseTypes + Cell(yield, count);

        /// <summary>The cluster's cell on our sheet, 0 to 34.</summary>
        internal static int Cell(int yield, int count) => yield * MaxCount + (count - 1);

        /// <summary>
        /// Recodes the tiles in place and returns how many slots were changed. A slot is changed when its type is
        /// one of the seven yields and its amount is 1 to <paramref name="max"/>: its type becomes the cluster's
        /// and its amount <see cref="SizeAmount"/>. Everything else stays to the bit: a slot of 0 (no particle), a
        /// negative amount, a larger one, another type, the flags, and the low half of the fourth word.
        /// </summary>
        internal static int Recode(int[] words, int tiles, int baseTypes, int max)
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
                    w = Slot(w, 16, baseTypes, max, ref changed);
                    if (k < WordsPerTile - 1) w = Slot(w, 0, baseTypes, max, ref changed);   // the fourth word's low half is the flags
                    if (w != was) words[o + k] = (int)w;
                }
            }
            return changed;
        }

        static uint Slot(uint w, int shift, int baseTypes, int max, ref int changed)
        {
            int amount = (int)((w >> shift) & AmountMask) - AmountDelta;
            if (amount < 1 || amount > max) return w;
            int type = (int)((w >> (shift + 10)) & TypeMask);
            if (type >= Yields) return w;
            uint slot = (uint)(ClusterType(baseTypes, type, amount) << 10) | (uint)(SizeAmount + AmountDelta);
            changed++;
            return (w & ~(0xFFFFu << shift)) | (slot << shift);
        }

        // ---- our sheet: a square of square cells ----

        /// <summary>Cells a row and rows: 6 x 6 holds the 35.</summary>
        internal const int Grid = 6;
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

        /// <summary>What a sheet is painted from: painted again when any of it changes. The spread to four decimals, as the file holds it.</summary>
        internal static string SheetKey(Settings s, int iconsVersion)
        {
            StampSizes(s, CellPx, out int iconPx, out int rimPx);
            return iconPx + ":" + rimPx + ":" + Math.Round((double)s.Spread, 4).ToString("0.####", CultureInfo.InvariantCulture) + ":" + iconsVersion.ToString(CultureInfo.InvariantCulture);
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
