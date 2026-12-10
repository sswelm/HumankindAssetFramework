using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using Xunit;
using C = HumankindAssetFramework.YieldClusterRules;
using R = HumankindAssetFramework.YieldIconRules;

namespace HumankindAssetFramework.Tests
{
    // The pure rules of level 3 of the yield icons, "HAF's own shader" (Patches/YieldClusterRules.cs): what the
    // recode sends when that shader draws our layer, the seven large icons and the digits on the sheet, where
    // the number is written, the settings, and the bundle the plugin carries. The shader itself is drawn with,
    // beside the game's own, in tools/yield_shader_build.sh (a Unity editor is needed for that).
    public class YieldShaderRulesTests
    {
        // the game's packing and the kernel's reading, as in YieldClusterRulesTests (written out from the game's code)
        static readonly int[] SlotType = { 0, 1, 2, 3, 5, 6, 4 };

        static int[] Pack(int[] types, int[] amounts, uint flags)
        {
            uint Pair(int hi, int lo) => (uint)((types[hi] << 26) | (amounts[hi] + 100 << 16) | (types[lo] << 10) | (amounts[lo] + 100));
            return new[]
            {
                (int)Pair(0, 1), (int)Pair(2, 3), (int)Pair(4, 5),
                (int)((uint)((types[6] << 26) | (amounts[6] + 100 << 16)) | flags),
            };
        }

        static (int type, int amount) Slot(int[] words, int tile, int slot)
        {
            uint w = (uint)words[tile * 4 + slot / 2];
            int shift = slot % 2 == 0 ? 16 : 0;
            return ((int)((w >> (shift + 10)) & 0x3F), (int)((w >> shift) & 0x3FF) - 100);
        }

        const int Base = 14;

        // ---- the recode for HAF's shader ----

        [Fact]
        public void For_the_shader_a_larger_amount_goes_to_its_yields_large_icon_and_a_cluster_carries_the_mark()
        {
            //              Food Industry Money Science PublicOrder Faith Influence
            var amounts = new[] { 3, 0, 7, 1, -2, 5, 26 };
            var words = Pack(SlotType, amounts, 0x5A);
            Assert.Equal(5, C.Recode(words, 1, Base, 5, true));
            Assert.Equal((Base + 0 * 5 + 2, 900), Slot(words, 0, 0));    // food 3: the cluster of three, marked
            Assert.Equal((1, 0), Slot(words, 0, 1));                     // industry 0: no particle, untouched
            Assert.Equal((Base + 35 + 2, 7), Slot(words, 0, 2));         // money 7: money's large icon, the amount kept
            Assert.Equal((Base + 3 * 5 + 0, 900), Slot(words, 0, 3));    // science 1
            Assert.Equal((5, -2), Slot(words, 0, 4));                    // a loss stays the game's
            Assert.Equal((Base + 6 * 5 + 4, 900), Slot(words, 0, 5));    // faith 5
            Assert.Equal((Base + 35 + 4, 26), Slot(words, 0, 6));        // influence 26
            Assert.Equal(0x5Au, (uint)words[3] & 0xFFFFu);               // the flags
        }

        [Fact]
        public void Without_the_shader_only_the_small_amounts_are_recoded_and_a_cluster_carries_the_same_mark()
        {
            var amounts = new[] { 3, 0, 7, 1, -2, 5, 26 };
            var plain = Pack(SlotType, amounts, 0x5A);
            var named = Pack(SlotType, amounts, 0x5A);
            Assert.Equal(3, C.Recode(plain, 1, Base, 5));
            Assert.Equal(3, C.Recode(named, 1, Base, 5, false));
            Assert.Equal(plain, named);
            // 900 for either shader: HAF's then never meets a cluster slot it would write an amount on
            Assert.Equal((Base + 2, 900), Slot(plain, 0, 0));
            Assert.Equal((2, 7), Slot(plain, 0, 2));      // money 7: the game's own type and number
            Assert.Equal((4, 26), Slot(plain, 0, 6));
            // and the two codings differ in the larger amounts only
            var forShader = Pack(SlotType, amounts, 0x5A);
            C.Recode(forShader, 1, Base, 5, true);
            for (int slot = 0; slot < 7; slot++)
                if (amounts[slot] <= 5) Assert.Equal(Slot(plain, 0, slot), Slot(forShader, 0, slot));
                else Assert.NotEqual(Slot(plain, 0, slot), Slot(forShader, 0, slot));
        }

        [Theory]
        [InlineData(1)]
        [InlineData(3)]
        [InlineData(5)]
        public void The_limit_decides_which_amounts_are_clusters_and_which_get_a_number(int max)
        {
            for (int amount = 1; amount <= 12; amount++)
            {
                var words = Pack(SlotType, new[] { amount, 0, 0, 0, 0, 0, 0 }, 0);
                Assert.Equal(1, C.Recode(words, 1, Base, max, true));
                if (amount <= max) Assert.Equal((C.ClusterType(Base, 0, amount), C.Mark), Slot(words, 0, 0));
                else Assert.Equal((C.BigType(Base, 0), amount), Slot(words, 0, 0));
            }
        }

        [Fact]
        public void An_amount_at_the_mark_or_above_stays_the_games_and_the_mark_lies_above_every_amount_the_shader_writes()
        {
            Assert.Equal(900, C.Mark);
            foreach (int amount in new[] { 900, 901, 923 })
            {
                var words = Pack(SlotType, new[] { amount, 0, 0, 0, 0, 0, 0 }, 0);
                var before = (int[])words.Clone();
                Assert.Equal(0, C.Recode(words, 1, Base, 5, true));
                Assert.Equal(before, words);
            }
            var last = Pack(SlotType, new[] { 899, 0, 0, 0, 0, 0, 0 }, 0);
            Assert.Equal(1, C.Recode(last, 1, Base, 5, true));
            Assert.Equal((C.BigType(Base, 0), 899), Slot(last, 0, 0));
            // the amount field is 10 bits of amount + 100: the mark fits it, and the kernel's size for it is its largest
            Assert.True(C.Mark + 100 <= 0x3FF);
            Assert.Equal(1.6, 1.6 * (1 - Math.Pow(2, -1.038741 * C.Mark)), 12);
        }

        [Fact]
        public void A_type_that_is_no_yield_keeps_its_number_whatever_its_amount()
        {
            // types 7 to 13 of the game's table are not tile yields (enum IconTileFeedback)
            var words = Pack(new[] { 7, 9, 13, 0, 1, 2, 3 }, new[] { 2, 8, 30, 0, 0, 0, 0 }, 0);
            var before = (int[])words.Clone();
            Assert.Equal(0, C.Recode(words, 1, Base, 5, true));
            Assert.Equal(before, words);
        }

        [Fact]
        public void Recoding_for_the_shader_twice_changes_nothing_the_second_time()
        {
            var words = Pack(SlotType, new[] { 1, 6, 3, 40, 5, 899, 2 }, 3);
            Assert.Equal(7, C.Recode(words, 1, Base, 5, true));
            var once = (int[])words.Clone();
            Assert.Equal(0, C.Recode(words, 1, Base, 5, true));
            Assert.Equal(once, words);
        }

        [Fact]
        public void The_large_icons_have_their_own_types_and_cells_after_the_clusters_and_the_largest_type_fits_the_slot()
        {
            var types = new HashSet<int>();
            for (int y = 0; y < C.Yields; y++)
            {
                Assert.Equal(35 + y, C.BigCell(y));
                Assert.Equal(Base + 35 + y, C.BigType(Base, y));
                Assert.True(types.Add(C.BigType(Base, y)));
                for (int n = 1; n <= C.MaxCount; n++) Assert.NotEqual(C.ClusterType(Base, y, n), C.BigType(Base, y));
            }
            Assert.Equal(42, C.TypeCount);
            Assert.Equal(42, C.DigitCell);                 // the digits' cell follows the last cell a type points at
            Assert.True(C.DigitCell < C.Grid * C.Grid);
            // 22 own rows is the most that leaves room: faith's large icon is then type 63, the last a slot can name
            var edge = Pack(SlotType, new[] { 0, 0, 0, 0, 0, 8, 0 }, 0);
            Assert.Equal(1, C.Recode(edge, 1, 22, 5, true));
            Assert.Equal((63, 8), Slot(edge, 0, 5));
            Assert.Equal(0, C.Recode(Pack(SlotType, new[] { 0, 0, 0, 0, 0, 8, 0 }, 0), 1, 23, 5, true));
        }

        // ---- the sheet: large icons and digits ----

        static byte[] Disc(int size, byte r, byte g, byte b)
        {
            var px = new byte[size * size * 4];
            for (int y = 0; y < size; y++)
                for (int x = 0; x < size; x++)
                {
                    double dx = x + 0.5 - size / 2.0, dy = y + 0.5 - size / 2.0;
                    int o = (y * size + x) * 4;
                    px[o] = r; px[o + 1] = g; px[o + 2] = b;
                    px[o + 3] = Math.Sqrt(dx * dx + dy * dy) <= size / 2.0 - 1 ? (byte)255 : (byte)0;
                }
            return px;
        }

        static (byte r, byte g, byte b, byte a) At(byte[] px, int w, int x, int y) => (px[(y * w + x) * 4], px[(y * w + x) * 4 + 1], px[(y * w + x) * 4 + 2], px[(y * w + x) * 4 + 3]);

        [Fact]
        public void The_sheet_holds_the_clusters_the_seven_large_icons_and_the_digits_each_in_its_cell()
        {
            var icons = new byte[C.Yields][]; var w = new int[C.Yields]; var h = new int[C.Yields];
            for (int t = 0; t < C.Yields; t++) { icons[t] = Disc(128, (byte)(40 + t * 30), 200, 60); w[t] = 128; h[t] = 128; }
            var s = new C.Settings { Shader = true, BigSize = 0.8f, Outline = 0.02f };
            var sheet = C.PaintSheet(icons, w, h, s, out int failed);
            Assert.NotNull(sheet);
            Assert.Equal(-1, failed);
            Assert.Equal(C.SheetPx * C.SheetPx * 4, sheet.Length);
            Assert.Equal(1904, C.SheetPx);      // seven cells of 256 px with 8 px clear round each

            C.BigStampSizes(s, C.CellPx, out int bigPx, out int rimPx);
            Assert.Equal((205, 5), (bigPx, rimPx));
            for (int t = 0; t < C.Yields; t++)
            {
                C.CellOrigin(C.BigCell(t), out int x0, out int y0);
                // the middle: the yield's own colour; the disc's edge: the rim; the cell's corner: nothing
                Assert.Equal(((byte)(40 + t * 30), (byte)200, (byte)60, (byte)255), At(sheet, C.SheetPx, x0 + 128, y0 + 128));
                int left = 128 - bigPx / 2 - rimPx;                // where the rim begins on the middle row
                Assert.Equal(0, At(sheet, C.SheetPx, x0 + left - 3, y0 + 128).a);
                Assert.Equal((C.RimR, C.RimA), (At(sheet, C.SheetPx, x0 + left + 2, y0 + 128).r, At(sheet, C.SheetPx, x0 + left + 2, y0 + 128).a));
                Assert.Equal(0, At(sheet, C.SheetPx, x0 + 2, y0 + 2).a);
                // and the same yield's cluster of one is the same picture, smaller
                C.CellOrigin(C.Cell(t, 1), out int cx, out int cy);
                Assert.Equal(((byte)(40 + t * 30), (byte)200, (byte)60, (byte)255), At(sheet, C.SheetPx, cx + 128, cy + 128));
            }

            // nothing outside the 43 cells
            var inCell = new bool[C.SheetPx * C.SheetPx];
            for (int cell = 0; cell <= C.DigitCell; cell++)
            {
                C.CellOrigin(cell, out int x0, out int y0);
                for (int y = 0; y < C.CellPx; y++) for (int x = 0; x < C.CellPx; x++) inCell[(y0 + y) * C.SheetPx + x0 + x] = true;
            }
            for (int i = 0; i < inCell.Length; i++)
                if (!inCell[i]) Assert.True(sheet[i * 4 + 3] == 0, "pixel " + i + " outside every cell was painted");

            // and the digits are on it, where the shader is told they are: the waist of the 8
            C.DigitUv(8, out float du, out float dv, out float _, out float _);
            int dx = (int)Math.Round(du * (double)C.SheetPx), dy = (int)Math.Round(dv * (double)C.SheetPx);
            Assert.Equal(((byte)255, (byte)255, (byte)255, (byte)255), At(sheet, C.SheetPx, dx + C.DigitBoxW / 2, dy + C.DigitBoxH / 2));
        }

        [Fact]
        public void Without_the_shader_the_large_icons_are_not_painted_and_everything_else_is_the_same_sheet()
        {
            var icons = new byte[C.Yields][]; var w = new int[C.Yields]; var h = new int[C.Yields];
            for (int t = 0; t < C.Yields; t++) { icons[t] = Disc(128, (byte)(40 + t * 30), 200, 60); w[t] = 128; h[t] = 128; }
            var with = C.PaintSheet(icons, w, h, new C.Settings { Shader = true }, out int _);
            var without = C.PaintSheet(icons, w, h, new C.Settings(), out int failed);
            Assert.NotNull(without);
            Assert.Equal(-1, failed);
            var large = new bool[C.SheetPx * C.SheetPx];
            for (int t = 0; t < C.Yields; t++)
            {
                C.CellOrigin(C.BigCell(t), out int x0, out int y0);
                for (int y = 0; y < C.CellPx; y++) for (int x = 0; x < C.CellPx; x++) large[(y0 + y) * C.SheetPx + x0 + x] = true;
            }
            int painted = 0;
            for (int i = 0; i < large.Length; i++)
            {
                if (large[i]) { Assert.Equal(0, without[i * 4 + 3]); if (with[i * 4 + 3] != 0) painted++; }
                else Assert.True(with[i * 4] == without[i * 4] && with[i * 4 + 1] == without[i * 4 + 1] && with[i * 4 + 2] == without[i * 4 + 2] && with[i * 4 + 3] == without[i * 4 + 3], "pixel " + i + " differs outside the large icons");
            }
            Assert.True(painted > 7 * 20000);      // a disc of 205 px is about 33,000 pixels
        }

        [Fact]
        public void A_large_icon_gives_way_to_its_rim_so_both_stay_inside_the_cell()
        {
            var s = new C.Settings { BigSize = 1f, Outline = C.MaxOutline };
            C.BigStampSizes(s, C.CellPx, out int bigPx, out int rimPx);
            Assert.Equal(20, rimPx);
            Assert.Equal(C.CellPx - 2 * rimPx, bigPx);
            C.BigStampSizes(new C.Settings { BigSize = 0.5f, Outline = 0f }, C.CellPx, out bigPx, out rimPx);
            Assert.Equal((128, 0), (bigPx, rimPx));
        }

        [Fact]
        public void A_picture_that_cannot_be_scaled_fails_the_sheet_and_is_named()
        {
            var icons = new byte[C.Yields][]; var w = new int[C.Yields]; var h = new int[C.Yields];
            for (int t = 0; t < C.Yields; t++) { icons[t] = Disc(16, 255, 255, 255); w[t] = 16; h[t] = 16; }
            icons[4] = null;
            Assert.Null(C.PaintSheet(icons, w, h, new C.Settings(), out int failed));
            Assert.Equal(4, failed);
            Assert.Null(C.PaintSheet(null, w, h, new C.Settings(), out failed));
            Assert.Equal(-1, failed);
        }

        static int Ink(byte[] px) { int n = 0; for (int i = 0; i < px.Length; i += 4) if (px[i] > 200 && px[i + 3] > 200) n++; return n; }

        [Fact]
        public void Each_digit_is_white_strokes_with_a_dark_rim_clear_of_its_boxs_edge()
        {
            var seen = new List<byte[]>();
            for (int d = 0; d < 10; d++)
            {
                var px = C.DigitPixels(d);
                Assert.Equal(C.DigitBoxW * C.DigitBoxH * 4, px.Length);
                int white = 0, rim = 0;
                for (int y = 0; y < C.DigitBoxH; y++)
                    for (int x = 0; x < C.DigitBoxW; x++)
                    {
                        var p = At(px, C.DigitBoxW, x, y);
                        Assert.Equal(p.r, p.g); Assert.Equal(p.g, p.b);
                        if (p.a == 255 && p.r == 255) white++;
                        if (p.a == C.RimA && p.r == C.RimR) rim++;
                        // the shader reads between pixels: a box's outermost pixels hold nothing, in the rim's colour
                        if (x == 0 || y == 0 || x == C.DigitBoxW - 1 || y == C.DigitBoxH - 1) Assert.Equal((C.RimR, (byte)0), (p.r, p.a));
                    }
                Assert.InRange(white, 300, 1700);
                Assert.InRange(rim, 300, 1700);
                foreach (var other in seen) Assert.NotEqual(other, px);
                seen.Add(px);
            }
            Assert.Null(C.DigitPixels(-1));
            Assert.Null(C.DigitPixels(10));
        }

        [Fact]
        public void The_digits_are_the_shapes_of_the_figures()
        {
            // rows from the bottom. 1: a stroke down the middle right, nothing at the left. 7: a bar at the top, nothing
            // at the bottom right. 4: open at the bottom left. 0: a hole in the middle. 8 has more ink than 1.
            bool White(int d, double x, double y) { var p = At(C.DigitPixels(d), C.DigitBoxW, (int)(x * C.DigitBoxW), (int)(y * C.DigitBoxH)); return p.a == 255 && p.r == 255; }
            Assert.True(White(1, 0.55, 0.5)); Assert.False(White(1, 0.2, 0.3));
            Assert.True(White(7, 0.5, 0.84)); Assert.False(White(7, 0.75, 0.2));
            Assert.True(White(4, 0.63, 0.2)); Assert.False(White(4, 0.25, 0.2));
            Assert.False(White(0, 0.5, 0.5)); Assert.True(White(0, 0.5, 0.84)); Assert.True(White(0, 0.5, 0.16));
            Assert.True(White(8, 0.5, 0.5));      // the waist of the 8, where the 0 is open
            Assert.True(Ink(C.DigitPixels(8)) > Ink(C.DigitPixels(1)) + 400);
            // 6 and 9 are one shape turned half round, to a few pixels (their drawings are mirror images about the middle)
            var six = C.DigitPixels(6); var nine = C.DigitPixels(9);
            Assert.InRange(Ink(six) - Ink(nine), -40, 40);
        }

        [Fact]
        public void Each_digit_has_its_own_box_inside_the_digits_cell_and_the_sheet_holds_its_pixels_there()
        {
            C.CellUv(C.DigitCell, out float cu0, out float cv0, out float cu1, out float cv1);
            var boxes = new List<(int x, int y)>();
            var sheet = new byte[C.SheetPx * C.SheetPx * 4];
            C.PaintDigits(sheet);
            for (int d = 0; d < 10; d++)
            {
                C.DigitUv(d, out float u0, out float v0, out float u1, out float v1);
                Assert.True(u0 >= cu0 && v0 >= cv0 && u1 <= cu1 && v1 <= cv1, "digit " + d + " lies outside the digits' cell");
                int x = (int)Math.Round(u0 * (double)C.SheetPx), y = (int)Math.Round(v0 * (double)C.SheetPx);
                Assert.Equal(C.DigitBoxW, (int)Math.Round((u1 - u0) * (double)C.SheetPx));
                Assert.Equal(C.DigitBoxH, (int)Math.Round((v1 - v0) * (double)C.SheetPx));
                foreach (var o in boxes) Assert.True(Math.Abs(o.x - x) >= C.DigitBoxW || Math.Abs(o.y - y) >= C.DigitBoxH);
                boxes.Add((x, y));
                // the 0 is at the bottom left, four a row, the rows going up
                C.CellOrigin(C.DigitCell, out int cx, out int cy);
                Assert.Equal((cx + (d % 4) * 64, cy + (d / 4) * 85), (x, y));
                var px = C.DigitPixels(d);
                for (int row = 0; row < C.DigitBoxH; row += 7)
                    for (int col = 0; col < C.DigitBoxW; col += 5)
                        Assert.Equal(At(px, C.DigitBoxW, col, row), At(sheet, C.SheetPx, x + col, y + row));
            }
            Assert.Equal(64f / 85f, C.DigitBoxAspect, 6);
        }

        [Fact]
        public void The_number_sits_at_the_cells_bottom_in_its_middle_and_its_size_is_held()
        {
            C.NumberPlace(new C.Settings { NumberSize = 0.4f }, out float x, out float y, out float height, out float advance);
            Assert.Equal((0.5f, 0.22f, 0.4f, 0.56f), (x, (float)Math.Round(y, 4), height, advance));
            C.NumberPlace(new C.Settings { NumberSize = 5f }, out x, out y, out height, out advance);
            Assert.Equal(C.MaxNumberSize, height);
            C.NumberPlace(new C.Settings { NumberSize = -1f }, out x, out y, out height, out advance);
            Assert.Equal(C.MinNumberSize, height);
            // a digit's step is less than its box is wide: the shader shows the middle of each box
            Assert.True(C.DigitAdvance < C.DigitBoxAspect);
            // three digits at the largest size still lie inside the quad the game draws a yield on (1.6 cells wide)
            Assert.True(3 * C.DigitAdvance * C.MaxNumberSize + (C.DigitBoxAspect - C.DigitAdvance) * C.MaxNumberSize <= 1.6f);
        }

        // ---- the settings ----

        [Fact]
        public void A_file_without_the_shaders_settings_has_it_off_at_the_defaults()
        {
            var problems = new List<string>();
            var s = R.Parse("{\"enabled\":true,\"clusters\":{\"enabled\":true}}", problems);
            Assert.Empty(problems);
            Assert.False(s.Clusters.Shader);
            Assert.Equal((C.DefaultStand, C.DefaultBigSize, C.DefaultNumberSize), (s.Clusters.Stand, s.Clusters.BigSize, s.Clusters.NumberSize));
            Assert.Equal((1f, 0.8f, 0.4f), (C.DefaultStand, C.DefaultBigSize, C.DefaultNumberSize));
        }

        [Fact]
        public void The_shaders_settings_are_read_and_written_back_the_same()
        {
            var problems = new List<string>();
            var s = R.Parse("{\"enabled\":true,\"clusters\":{\"enabled\":true,\"shader\":true,\"stand\":0.25,\"bigSize\":0.6,\"numberSize\":0.3}}", problems);
            Assert.Empty(problems);
            Assert.True(s.Clusters.Shader);
            Assert.Equal((0.25f, 0.6f, 0.3f), (s.Clusters.Stand, s.Clusters.BigSize, s.Clusters.NumberSize));
            string written = R.ToJson(s);
            Assert.Contains("\"shader\": true", written);
            Assert.Contains("\"stand\": 0.25", written);
            var again = R.Parse(written, problems);
            Assert.Empty(problems);
            Assert.Equal(written, R.ToJson(again));
        }

        [Theory]
        [InlineData("{\"clusters\":{\"shader\":\"yes\"}}", "clusters \"shader\" is not true or false")]
        [InlineData("{\"clusters\":{\"stand\":\"up\"}}", "clusters \"stand\" is not a number")]
        [InlineData("{\"clusters\":{\"bigSize\":null}}", "clusters \"bigSize\" is not a number")]
        [InlineData("{\"clusters\":{\"numberSize\":true}}", "clusters \"numberSize\" is not a number")]
        public void A_wrong_shader_entry_is_named_and_left_at_its_default(string json, string expect)
        {
            var problems = new List<string>();
            var s = R.Parse(json, problems);
            Assert.Single(problems);
            Assert.StartsWith(expect, problems[0]);
            Assert.False(s.Clusters.Shader);
            Assert.Equal((C.DefaultStand, C.DefaultBigSize, C.DefaultNumberSize), (s.Clusters.Stand, s.Clusters.BigSize, s.Clusters.NumberSize));
        }

        [Theory]
        [InlineData("stand", 2.0, 1f)]
        [InlineData("stand", -0.5, 0f)]
        [InlineData("bigSize", 0.1, C.MinBigSize)]
        [InlineData("bigSize", 3.0, C.MaxBigSize)]
        [InlineData("numberSize", 0.01, C.MinNumberSize)]
        [InlineData("numberSize", 1.0, C.MaxNumberSize)]
        public void A_shader_value_outside_its_span_is_held_used_and_named(string key, double value, float held)
        {
            var problems = new List<string>();
            var s = R.Parse("{\"clusters\":{\"" + key + "\":" + value.ToString(System.Globalization.CultureInfo.InvariantCulture) + "}}", problems);
            Assert.Single(problems);
            Assert.Contains("held to", problems[0]);
            float got = key == "stand" ? s.Clusters.Stand : key == "bigSize" ? s.Clusters.BigSize : s.Clusters.NumberSize;
            Assert.Equal(held, got);
        }

        // ---- the bundle the plugin carries ----

        static string RepoRoot()
        {
            var dir = new DirectoryInfo(AppContext.BaseDirectory);
            while (dir != null && !File.Exists(Path.Combine(dir.FullName, "HumankindAssetFramework.csproj"))) dir = dir.Parent;
            Assert.NotNull(dir);
            return dir.FullName;
        }

        static string Sha256(byte[] bytes)
        {
            using (var sha = SHA256.Create()) return string.Concat(sha.ComputeHash(bytes).Select(b => b.ToString("x2")));
        }

        [Fact]
        public void The_plugin_carries_the_shader_bundle_the_stamp_names()
        {
            var carried = YieldIconShader.Read();
            Assert.NotNull(carried);
            Assert.True(carried.Length > 1000);
            Assert.Equal("UnityFS", System.Text.Encoding.ASCII.GetString(carried, 0, 7));      // an asset bundle
            string root = RepoRoot();
            var file = File.ReadAllBytes(Path.Combine(root, "Patches", "Resources", YieldIconShader.ResourceName));
            Assert.Equal(Sha256(file), Sha256(carried));
            // the stamp: which source the bundle was built from, and the bundle's own digest
            var stamp = File.ReadAllLines(Path.Combine(root, "tools", "yield-shader-stamp.txt")).Where(l => l.Length > 0 && l[0] != '#').Select(l => l.Split(' ')).ToDictionary(p => p[0], p => p[1]);
            Assert.Equal(stamp["bundle"], Sha256(carried));
        }
    }
}
