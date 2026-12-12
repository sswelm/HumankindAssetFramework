using System;
using System.Collections.Generic;
using System.Linq;
using Xunit;
using C = HumankindAssetFramework.YieldClusterRules;
using R = HumankindAssetFramework.YieldIconRules;

namespace HumankindAssetFramework.Tests
{
    // The pure rules of "small amounts as icons" (editor/YieldClusterRules.cs): what is changed in the tiles the
    // game packs, where the icons sit in a cell, the pixel work, and the file. The game side (YieldIconClusters.cs)
    // is a reflection shell over these; what of it can run without the game runs in tools/yield_cluster_drill.sh.
    public class YieldClusterRulesTests
    {
        // ---- the game's packing, written out here from its code so the expectations do not come from the rule under test ----
        //
        // FxComponentFIMS.EncodeTileValue (Amplitude.Mercury.Terrain, 2026-12-10):
        //   EncodedData1 = (r1Index << 26) | (r1Amount + 100 << 16) | (r2Index << 10) | (r2Amount + 100 << 0)
        //   EncodedData2, EncodedData3: the same with resources 3,4 and 5,6
        //   EncodedData4 = (r7Index << 26) | (r7Amount + 100 << 16) | flags
        // PresentationFimsController.SetEncodedFims fills the slots with Food 0, Industry 1, Money 2, Science 3,
        // PublicOrder 5, Faith 6, Influence 4, in that order.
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

        // The kernel's own reading (CSAddFIMSParticle, disassembled): amount = 10 bits at 16 or at 0, minus 100;
        // type = the word >> 26, or 6 bits at 10; the flags are the fourth word's low byte.
        static (int type, int amount) Slot(int[] words, int tile, int slot)
        {
            uint w = (uint)words[tile * 4 + slot / 2];
            int shift = slot % 2 == 0 ? 16 : 0;
            return ((int)((w >> (shift + 10)) & 0x3F), (int)((w >> shift) & 0x3FF) - 100);
        }

        const int Base = 14;   // the game's own rows on 2026-12-10 (enum IconTileFeedback)

        [Fact]
        public void A_small_amount_of_a_yield_becomes_its_cluster_type_and_everything_else_stays()
        {
            //              Food Industry Money Science PublicOrder Faith Influence
            var amounts = new[] { 3, 0, 7, 1, -2, 5, 6 };
            var words = Pack(SlotType, amounts, 0xA5);
            int changed = C.Recode(words, 1, Base, 5);
            Assert.Equal(3, changed);
            Assert.Equal((Base + 0 * 5 + 2, C.Mark), Slot(words, 0, 0));   // food 3
            Assert.Equal((1, 0), Slot(words, 0, 1));                             // no industry: no particle, untouched
            Assert.Equal((2, 7), Slot(words, 0, 2));                             // money 7: the game's icon and number
            Assert.Equal((Base + 3 * 5 + 0, C.Mark), Slot(words, 0, 3));   // science 1
            Assert.Equal((5, -2), Slot(words, 0, 4));                            // a loss keeps its number
            Assert.Equal((Base + 6 * 5 + 4, C.Mark), Slot(words, 0, 5));   // faith 5
            Assert.Equal((4, 6), Slot(words, 0, 6));                             // influence 6
            Assert.Equal(0xA5u, (uint)words[3] & 0xFFFFu);                       // the flags, and nothing else in that half
        }

        [Theory]
        [InlineData(1, 1)]
        [InlineData(2, 2)]
        [InlineData(3, 3)]
        [InlineData(5, 5)]
        [InlineData(9, 5)]   // more than five is held to five
        public void Only_amounts_up_to_the_limit_are_recoded(int max, int expectChanged)
        {
            var words = Pack(SlotType, new[] { 1, 2, 3, 4, 5, 6, 0 }, 0);
            Assert.Equal(expectChanged, C.Recode(words, 1, Base, max));
            for (int slot = 0; slot < 6; slot++)
            {
                int amount = slot + 1;
                var got = Slot(words, 0, slot);
                if (amount <= Math.Min(max, 5)) Assert.Equal((C.ClusterType(Base, SlotType[slot], amount), C.Mark), got);
                else Assert.Equal((SlotType[slot], amount), got);
            }
        }

        [Fact]
        public void The_flags_are_never_read_as_a_slot()
        {
            // 101 in the fourth word's low half would read as "type 0, amount 1" were it a slot
            var words = Pack(SlotType, new[] { 0, 0, 0, 0, 0, 0, 0 }, 101);
            var before = (int[])words.Clone();
            Assert.Equal(0, C.Recode(words, 1, Base, 5));
            Assert.Equal(before, words);
        }

        [Fact]
        public void A_type_that_is_not_a_yield_is_left_alone()
        {
            // the "No..." types 7 to 13 and anything a later game adds
            var words = Pack(new[] { 7, 8, 13, 20, 63, 9, 10 }, new[] { 1, 2, 3, 4, 5, 1, 2 }, 0);
            var before = (int[])words.Clone();
            Assert.Equal(0, C.Recode(words, 1, Base, 5));
            Assert.Equal(before, words);
        }

        [Fact]
        public void An_empty_tile_stays_to_the_bit_and_every_tile_is_visited()
        {
            // FIMSIContent.None: every amount field 100, every type 0, flags 0
            var none = new[] { (100 << 16) | 100, (100 << 16) | 100, (100 << 16) | 100, 100 << 16 };
            var words = new List<int>();
            for (int t = 0; t < 50; t++) words.AddRange(t % 10 == 9 ? Pack(SlotType, new[] { 2, 0, 0, 0, 0, 0, 0 }, 0xFF) : none);
            var arr = words.ToArray();
            Assert.Equal(5, C.Recode(arr, 50, Base, 5));
            for (int t = 0; t < 50; t++)
            {
                if (t % 10 == 9) { Assert.Equal((C.ClusterType(Base, 0, 2), C.Mark), Slot(arr, t, 0)); Assert.Equal(0xFFu, (uint)arr[t * 4 + 3] & 0xFFFFu); }
                else Assert.Equal(none, arr.Skip(t * 4).Take(4).ToArray());
            }
        }

        [Fact]
        public void Recoding_twice_changes_nothing_the_second_time()
        {
            var words = Pack(SlotType, new[] { 1, 2, 3, 4, 5, 1, 2 }, 3);
            Assert.Equal(7, C.Recode(words, 1, Base, 5));
            var once = (int[])words.Clone();
            Assert.Equal(0, C.Recode(words, 1, Base, 5));
            Assert.Equal(once, words);
        }

        [Theory]
        [InlineData(6, 5)]    // fewer own rows than there are yields
        [InlineData(23, 5)]   // 23 + 42 types do not fit in 6 bits
        [InlineData(14, 0)]   // nothing asked
        public void Nothing_is_recoded_when_the_table_or_the_limit_cannot_be_right(int baseTypes, int max)
        {
            var words = Pack(SlotType, new[] { 1, 2, 3, 4, 5, 1, 2 }, 0);
            var before = (int[])words.Clone();
            Assert.Equal(0, C.Recode(words, 1, baseTypes, max));
            Assert.Equal(before, words);
        }

        [Fact]
        public void A_short_or_missing_array_is_left_alone()
        {
            Assert.Equal(0, C.Recode(null, 1, Base, 5));
            Assert.Equal(0, C.Recode(new int[7], 2, Base, 5));
            Assert.Equal(0, C.Recode(new int[8], 0, Base, 5));
        }

        [Fact]
        public void Every_yield_and_amount_has_its_own_type_and_cell_and_the_largest_type_fits_the_slot()
        {
            var types = new HashSet<int>();
            var cells = new HashSet<int>();
            for (int y = 0; y < C.Yields; y++)
                for (int n = 1; n <= C.MaxCount; n++)
                {
                    Assert.True(types.Add(C.ClusterType(Base, y, n)));
                    Assert.True(cells.Add(C.Cell(y, n)));
                }
            Assert.Equal(C.ClusterCells, types.Count);
            Assert.Equal(35, C.ClusterCells);
            Assert.Equal(Base, types.Min());
            Assert.Equal(Base + 34, types.Max());
            Assert.True(types.Max() < C.TypeLimit);
            Assert.Equal(Enumerable.Range(0, 35), cells.OrderBy(c => c));
            // 22 own rows is the most that leaves room for the 35 clusters and the 7 large icons: the largest
            // cluster type is then 56 (and the largest of all 63, Tests/YieldShaderRulesTests.cs)
            var edge = Pack(SlotType, new[] { 0, 0, 0, 0, 0, 5, 0 }, 0);
            Assert.Equal(1, C.Recode(edge, 1, 22, 5));
            Assert.Equal((56, C.Mark), Slot(edge, 0, 5));
        }

        [Fact]
        public void The_mark_gives_the_kernels_largest_particle_and_lies_above_every_limit()
        {
            // the kernel: 1.6 * (1 - 2^(-1.038741 * |amount|)), the disassembly's "exp" being a power of TWO, stored as
            // round(size * 262.14). The game's icon program holds the same rule's value for an amount of 1 as a
            // constant, 0.821196, which settles the base.
            double Code(int amount) => Math.Round(1.6 * (1 - Math.Pow(2, -1.038741 * amount)) * 262.14);
            Assert.Equal(0.821196, 1.6 * (1 - Math.Pow(2, -1.038741)), 5);
            Assert.Equal(419, Code(C.Mark));
            Assert.Equal(Math.Round(1.6 * 262.14), Code(C.Mark));
            Assert.Equal(215, Code(1));      // an amount of 1 is about half the largest
            Assert.Equal(408, Code(5));
            Assert.True(C.Mark > C.MaxCount);   // or a recoded slot would be recoded again
        }

        [Fact]
        public void The_type_names_are_the_seven_yields_the_restyle_knows()
        {
            Assert.Equal(C.Yields, C.TypeNames.Length);
            foreach (var name in C.TypeNames) Assert.Contains(R.Cells, c => c.File == name);
            Assert.Equal(C.Yields, C.TypeNames.Distinct().Count());
            // the controller's constants: FoodIndex 0, IndustryIndex 1, MoneyIndex 2, ScienceIndex 3, InfluenceIndex 4, PublicOrderIndex 5, FaithIndex 6
            Assert.Equal(new[] { "Food", "Industry", "Money", "Science", "Influence", "PublicOrder", "Faith" }, C.TypeNames);
        }

        // ---- our sheet ----

        [Fact]
        public void The_cells_are_square_apart_and_inside_the_sheet()
        {
            var rects = new List<(int x, int y)>();
            for (int cell = 0; cell < C.TypeCount; cell++)
            {
                C.CellOrigin(cell, out int x, out int y);
                Assert.InRange(x, C.Gutter, C.SheetPx - C.CellPx - C.Gutter);
                Assert.InRange(y, C.Gutter, C.SheetPx - C.CellPx - C.Gutter);
                foreach (var o in rects)
                    Assert.True(Math.Abs(o.x - x) >= C.CellPx + 2 * C.Gutter || Math.Abs(o.y - y) >= C.CellPx + 2 * C.Gutter);
                rects.Add((x, y));
                C.CellUv(cell, out float u0, out float v0, out float u1, out float v1);
                Assert.Equal(x, (int)Math.Round(u0 * (double)C.SheetPx));
                Assert.Equal(y, (int)Math.Round(v0 * (double)C.SheetPx));
                Assert.Equal(C.CellPx, (int)Math.Round((u1 - u0) * (double)C.SheetPx));
                Assert.Equal(C.CellPx, (int)Math.Round((v1 - v0) * (double)C.SheetPx));
                // the icon pass shows a square window of _IconSize round the cell's middle: as wide as the cell, both ways
                Assert.Equal(C.IconSizeLook, u1 - u0, 5);
                Assert.Equal(C.IconSizeLook, v1 - v0, 5);
            }
            Assert.True(C.Grid * C.Grid >= C.TypeCount);
            Assert.Equal(C.Grid * (C.CellPx + 2 * C.Gutter), C.SheetPx);
        }

        [Fact]
        public void Every_cell_name_is_32_hexadecimal_digits_and_its_own()
        {
            var names = Enumerable.Range(0, C.TypeCount).Select(C.CellGuid).ToList();
            Assert.Equal(C.TypeCount, names.Distinct().Count());
            foreach (var n in names)
            {
                Assert.Equal(32, n.Length);
                Assert.All(n, ch => Assert.True(Uri.IsHexDigit(ch)));
            }
        }

        // ---- where the icons sit ----

        [Theory]
        [InlineData(1)]
        [InlineData(2)]
        [InlineData(3)]
        [InlineData(4)]
        [InlineData(5)]
        public void A_cluster_has_that_many_icons_inside_the_cell_and_balanced(int count)
        {
            foreach (var (size, spread) in new[] { (0.42f, 0.85f), (0.3f, 1.2f), (0.6f, 1.5f), (0.15f, 0.3f), (1f, 1f) })
            {
                var p = C.Layout(count, size, spread, size);
                Assert.Equal(count * 2, p.Length);
                var pts = Enumerable.Range(0, count).Select(i => (x: p[i * 2], y: p[i * 2 + 1])).ToList();
                Assert.Equal(size >= 1f ? 1 : count, pts.Distinct().Count());   // an icon as wide as the cell leaves no room to stand apart
                foreach (var pt in pts)
                {
                    Assert.InRange(pt.x, size / 2 - 1e-4f, 1 - size / 2 + 1e-4f);
                    Assert.InRange(pt.y, size / 2 - 1e-4f, 1 - size / 2 + 1e-4f);
                }
                Assert.Equal(0.5f, pts.Average(q => q.x), 4);                                   // left and right balance
                Assert.Equal(0.5f, (pts.Max(q => q.y) + pts.Min(q => q.y)) / 2, 4);             // top and bottom reach equally far
                for (int i = 1; i < count; i++) Assert.True(pts[i].y <= pts[i - 1].y + 1e-6f);   // the far row is painted first
            }
        }

        [Fact]
        public void Neighbours_stand_one_spread_apart_when_there_is_room()
        {
            const float size = 0.3f, spread = 1f;
            float d = size * spread;
            double Dist(float[] p, int a, int b) => Math.Sqrt(Math.Pow(p[a * 2] - p[b * 2], 2) + Math.Pow(p[a * 2 + 1] - p[b * 2 + 1], 2));
            Assert.Equal(d, Dist(C.Layout(2, size, spread, size), 0, 1), 4);
            var three = C.Layout(3, size, spread, size);
            Assert.Equal(d, Dist(three, 1, 2), 4);
            Assert.Equal(d, Dist(three, 0, 1), 4);   // an even triangle
            Assert.Equal(d, Dist(three, 0, 2), 4);
            var four = C.Layout(4, size, spread, size);
            Assert.Equal(d, Dist(four, 0, 1), 4);
            Assert.Equal(d, Dist(four, 0, 2), 4);
            var five = C.Layout(5, size, spread, size);
            for (int corner = 0; corner < 5; corner++) if (corner != 2) Assert.Equal(d, Dist(five, corner, 2), 4);   // each corner one spread from the middle
        }

        [Fact]
        public void A_count_outside_one_to_five_is_held()
        {
            Assert.Equal(2, C.Layout(0, 0.4f, 1f, 0.4f).Length);
            Assert.Equal(10, C.Layout(9, 0.4f, 1f, 0.4f).Length);
        }

        [Theory]
        [InlineData(2)]
        [InlineData(3)]
        [InlineData(4)]
        [InlineData(5)]
        public void A_cluster_that_is_drawn_closer_keeps_the_rim_inside_the_cell_too(int count)
        {
            // icon 0.5 with a rim of 0.02 each side: what has to stay inside is 0.54 wide, not 0.5
            const float size = 0.5f, extent = 0.54f;
            var p = C.Layout(count, size, 1.5f, extent);
            for (int i = 0; i < p.Length; i++) Assert.InRange(p[i], extent / 2 - 1e-4f, 1 - extent / 2 + 1e-4f);
            // and the outermost icon does reach that edge: the pattern is no closer than it has to be
            Assert.Equal(extent / 2, p.Min(), 4);
        }

        [Fact]
        public void A_painted_cluster_at_a_size_that_needs_fitting_has_its_whole_rim()
        {
            // five icons of 0.5 with the default spacing and rim reach over the cell: the rim of a corner icon must be whole
            var s = new C.Settings { IconSize = 0.5f, Spread = 0.85f, Outline = 0.02f };
            C.StampSizes(s, C.CellPx, out int iconPx, out int rimPx);
            var stamp = C.Stamp(Solid(32, 32, 255, 255, 255, 255), 32, 32, iconPx, rimPx, out int size);
            var sheet = new byte[C.SheetPx * C.SheetPx * 4];
            C.PaintCell(sheet, 0, stamp, size, iconPx, 5, s);
            C.CellOrigin(0, out int x0, out int y0);
            // a white square icon with a 5 px rim, its corner at the cell's corner: the rim is the cell's first 5 columns and rows
            Assert.Equal(5, rimPx);
            Assert.Equal(0, At(sheet, C.SheetPx, x0, y0).a);   // the rim goes round the icon's corner: the cell's very corner is outside it
            Assert.Equal((C.RimR, C.RimA), (At(sheet, C.SheetPx, x0 + 40, y0 + 2).r, At(sheet, C.SheetPx, x0 + 40, y0 + 2).a));   // the bottom rim, whole
            Assert.Equal((C.RimR, C.RimA), (At(sheet, C.SheetPx, x0 + 2, y0 + 40).r, At(sheet, C.SheetPx, x0 + 2, y0 + 40).a));   // the left rim, whole
            Assert.Equal(((byte)255, (byte)255, (byte)255, (byte)255), At(sheet, C.SheetPx, x0 + 5, y0 + 40));                     // then the icon
        }

        // ---- pixels ----

        static byte[] Solid(int w, int h, byte r, byte g, byte b, byte a)
        {
            var px = new byte[w * h * 4];
            for (int i = 0; i < w * h; i++) { px[i * 4] = r; px[i * 4 + 1] = g; px[i * 4 + 2] = b; px[i * 4 + 3] = a; }
            return px;
        }

        static (byte r, byte g, byte b, byte a) At(byte[] px, int w, int x, int y) => (px[(y * w + x) * 4], px[(y * w + x) * 4 + 1], px[(y * w + x) * 4 + 2], px[(y * w + x) * 4 + 3]);

        // A disc of one colour, opaque inside, alpha 0 and BLACK outside: what a paint tool writes.
        static byte[] Disc(int size, byte r, byte g, byte b)
        {
            var px = new byte[size * size * 4];
            double c = (size - 1) / 2.0, rad = size * 0.4;
            for (int y = 0; y < size; y++)
                for (int x = 0; x < size; x++)
                    if ((x - c) * (x - c) + (y - c) * (y - c) <= rad * rad)
                    { int o = (y * size + x) * 4; px[o] = r; px[o + 1] = g; px[o + 2] = b; px[o + 3] = 255; }
            return px;
        }

        [Fact]
        public void Over_blends_by_alpha_and_keeps_what_lies_under_a_transparent_pixel()
        {
            var dst = Solid(4, 1, 100, 100, 100, 255);
            var src = new byte[] { 200, 0, 0, 255, 200, 0, 0, 0, 200, 0, 0, 128, 0, 0, 0, 0 };
            C.Over(dst, 4, 1, src, 4, 1, 0, 0);
            Assert.Equal(((byte)200, (byte)0, (byte)0, (byte)255), At(dst, 4, 0, 0));       // opaque replaces
            Assert.Equal(((byte)100, (byte)100, (byte)100, (byte)255), At(dst, 4, 1, 0));   // transparent leaves
            // half over opaque: (200 * 128 + 100 * 127) / 255 = 150.2, (0 * 128 + 100 * 127) / 255 = 49.8
            Assert.Equal(((byte)150, (byte)50, (byte)50, (byte)255), At(dst, 4, 2, 0));
        }

        [Fact]
        public void Over_onto_nothing_takes_the_colour_even_at_alpha_zero()
        {
            var dst = new byte[2 * 4];
            C.Over(dst, 2, 1, new byte[] { 10, 20, 30, 0, 40, 50, 60, 77 }, 2, 1, 0, 0);
            Assert.Equal(((byte)10, (byte)20, (byte)30, (byte)0), At(dst, 2, 0, 0));
            Assert.Equal(((byte)40, (byte)50, (byte)60, (byte)77), At(dst, 2, 1, 0));
        }

        [Fact]
        public void Over_half_over_half_is_three_quarters_and_keeps_both_colours_in_proportion()
        {
            var dst = new byte[] { 0, 0, 255, 128 };
            C.Over(dst, 1, 1, new byte[] { 255, 0, 0, 128 }, 1, 1, 0, 0);
            // alpha: 128 + 128 * 127 / 255 = 191.7; red: 255 * 128 * 255 / (128 * 255 + 128 * 127) = 170.2
            Assert.Equal(((byte)170, (byte)0, (byte)85, (byte)192), At(dst, 1, 0, 0));
        }

        [Fact]
        public void Over_cuts_what_reaches_outside()
        {
            var dst = Solid(3, 3, 0, 0, 0, 255);
            C.Over(dst, 3, 3, Solid(2, 2, 9, 9, 9, 255), 2, 2, 2, 2);     // only its bottom left pixel lands
            C.Over(dst, 3, 3, Solid(2, 2, 7, 7, 7, 255), 2, 2, -1, -1);   // only its top right pixel lands
            Assert.Equal((byte)9, At(dst, 3, 2, 2).r);
            Assert.Equal((byte)7, At(dst, 3, 0, 0).r);
            Assert.Equal(7, Enumerable.Range(0, 9).Count(i => dst[i * 4] == 0));
            C.Over(null, 3, 3, dst, 3, 3, 0, 0);
            C.Over(dst, 3, 3, new byte[3], 2, 2, 0, 0);   // too short for its size: nothing done
        }

        [Fact]
        public void A_stamp_is_the_picture_with_a_dark_rim_round_its_shape()
        {
            var stamp = C.Stamp(Disc(64, 250, 200, 40), 64, 64, 32, 3, out int size);
            Assert.Equal(38, size);
            Assert.Equal(size * size * 4, stamp.Length);
            Assert.Equal(((byte)250, (byte)200, (byte)40, (byte)255), At(stamp, size, 19, 19));   // the middle: the picture
            // straight up from the middle: the disc ends at 16 * 0.8 = 12.8 px, then 3 px of rim, then nothing
            var rim = At(stamp, size, 19, 19 + 14);
            Assert.Equal((C.RimR, C.RimG, C.RimB), (rim.r, rim.g, rim.b));
            Assert.InRange(rim.a, 200, C.RimA);
            Assert.Equal(0, At(stamp, size, 19, 19 + 18).a);
            Assert.Equal(0, At(stamp, size, 0, 0).a);
            // under the transparent corner lies the colour beside it, not a paint tool's black
            var corner = At(stamp, size, 0, 0);
            Assert.True(corner.r + corner.g + corner.b > 0);
        }

        // The rim's shape, the plain way: for every pixel the largest alpha within the distance r. What Grow must equal.
        static byte[] GrowPlain(byte[] px, int size, int r)
        {
            int outSize = size + 2 * r;
            var result = new byte[outSize * outSize];
            for (int y = 0; y < outSize; y++)
                for (int x = 0; x < outSize; x++)
                {
                    int best = 0;
                    for (int sy = 0; sy < size; sy++)
                        for (int sx = 0; sx < size; sx++)
                        {
                            int dx = sx + r - x, dy = sy + r - y;
                            if (dx * dx + dy * dy <= r * r) best = Math.Max(best, px[(sy * size + sx) * 4 + 3]);
                        }
                    result[y * outSize + x] = (byte)best;
                }
            return result;
        }

        [Theory]
        [InlineData(1, 0)]
        [InlineData(7, 1)]
        [InlineData(12, 3)]
        [InlineData(20, 5)]
        [InlineData(9, 20)]   // a rim wider than the picture
        public void The_grown_shape_is_the_largest_alpha_within_the_rims_width(int size, int r)
        {
            var rng = new Random(size * 100 + r);
            var px = new byte[size * size * 4];
            for (int i = 0; i < size * size; i++) px[i * 4 + 3] = rng.Next(3) == 0 ? (byte)rng.Next(256) : (byte)0;
            Assert.Equal(GrowPlain(px, size, r), C.Grow(px, size, r));
            var disc = Disc(size, 1, 2, 3);
            Assert.Equal(GrowPlain(disc, size, r), C.Grow(disc, size, r));
        }

        [Fact]
        public void A_grown_shape_of_nothing_is_empty()
        {
            Assert.All(C.Grow(null, 8, 2), b => Assert.Equal(0, b));
            Assert.Equal(12 * 12, C.Grow(null, 8, 2).Length);
            Assert.All(C.Grow(new byte[8 * 8 * 4], 8, 2), b => Assert.Equal(0, b));
        }

        [Fact]
        public void A_stamp_without_a_rim_is_the_picture_at_its_size()
        {
            var stamp = C.Stamp(Disc(64, 10, 250, 10), 64, 64, 32, 0, out int size);
            Assert.Equal(32, size);
            Assert.Equal(((byte)10, (byte)250, (byte)10, (byte)255), At(stamp, size, 16, 16));
            Assert.Equal(0, At(stamp, size, 0, 0).a);
            Assert.Equal(((byte)10, (byte)250, (byte)10), (At(stamp, size, 0, 0).r, At(stamp, size, 0, 0).g, At(stamp, size, 0, 0).b));
        }

        [Fact]
        public void No_picture_gives_no_stamp()
        {
            Assert.Null(C.Stamp(null, 64, 64, 32, 2, out _));
            Assert.Null(C.Stamp(new byte[8], 64, 64, 32, 2, out _));
            Assert.Null(C.Stamp(Disc(64, 1, 1, 1), 64, 64, 0, 2, out _));
        }

        static int Opaque(byte[] sheet, int cell)
        {
            C.CellOrigin(cell, out int x0, out int y0);
            int n = 0;
            for (int y = 0; y < C.CellPx; y++)
                for (int x = 0; x < C.CellPx; x++)
                    if (sheet[((y0 + y) * C.SheetPx + x0 + x) * 4 + 3] == 255) n++;
            return n;
        }

        [Fact]
        public void A_cell_holds_its_count_of_icons_and_nothing_lands_between_cells()
        {
            var s = new C.Settings { IconSize = 0.3f, Spread = 1.2f, Outline = 0f };   // apart: no icon covers another
            C.StampSizes(s, C.CellPx, out int iconPx, out int rimPx);
            Assert.Equal((77, 0), (iconPx, rimPx));
            var sheet = new byte[C.SheetPx * C.SheetPx * 4];
            var stamp = C.Stamp(Disc(128, 240, 60, 60), 128, 128, iconPx, rimPx, out int size);
            for (int y = 0; y < C.Yields; y++)
                for (int n = 1; n <= C.MaxCount; n++) C.PaintCell(sheet, C.Cell(y, n), stamp, size, iconPx, n, s);
            int one = Opaque(sheet, C.Cell(0, 1));
            Assert.True(one > 1000);
            for (int y = 0; y < C.Yields; y++)
                for (int n = 1; n <= C.MaxCount; n++) Assert.Equal(one * n, Opaque(sheet, C.Cell(y, n)));
            // the band between cells and the cells past the last one: untouched
            var inCell = new bool[C.SheetPx * C.SheetPx];
            for (int cell = 0; cell < C.TypeCount; cell++)
            {
                C.CellOrigin(cell, out int x0, out int y0);
                for (int y = 0; y < C.CellPx; y++) for (int x = 0; x < C.CellPx; x++) inCell[(y0 + y) * C.SheetPx + x0 + x] = true;
            }
            for (int i = 0; i < inCell.Length; i++)
                if (!inCell[i]) Assert.True(sheet[i * 4] == 0 && sheet[i * 4 + 1] == 0 && sheet[i * 4 + 2] == 0 && sheet[i * 4 + 3] == 0, "pixel " + i + " outside every cell was painted");
        }

        [Fact]
        public void An_icon_too_large_for_the_cell_is_cut_by_the_cell()
        {
            var s = new C.Settings { IconSize = 1f, Spread = 1.5f, Outline = C.MaxOutline };
            C.StampSizes(s, C.CellPx, out int iconPx, out int rimPx);
            var sheet = new byte[C.SheetPx * C.SheetPx * 4];
            var stamp = C.Stamp(Solid(16, 16, 255, 255, 255, 255), 16, 16, iconPx, rimPx, out int size);
            Assert.True(size > C.CellPx);
            C.PaintCell(sheet, 7, stamp, size, iconPx, 5, s);
            Assert.Equal(C.CellPx * C.CellPx, Opaque(sheet, 7));   // the cell is full
            int painted = 0;
            for (int i = 0; i < C.SheetPx * C.SheetPx; i++) if (sheet[i * 4 + 3] != 0) painted++;
            Assert.Equal(C.CellPx * C.CellPx, painted);                       // and nothing beside it
        }

        [Fact]
        public void The_sheet_key_changes_with_what_the_sheet_is_painted_from_and_with_nothing_else()
        {
            var a = new C.Settings();
            string key = C.SheetKey(a, 3);
            Assert.Equal(key, C.SheetKey(new C.Settings { Enabled = true, Max = 2 }, 3));   // neither is painted
            Assert.NotEqual(key, C.SheetKey(new C.Settings { IconSize = 0.5f }, 3));
            Assert.NotEqual(key, C.SheetKey(new C.Settings { Spread = 1f }, 3));
            Assert.NotEqual(key, C.SheetKey(new C.Settings { Spread = C.DefaultSpread + 0.0004f }, 3));   // the file holds four decimals
            Assert.NotEqual(key, C.SheetKey(new C.Settings { Outline = 0f }, 3));
            Assert.Equal(key, C.SheetKey(new C.Settings { BigSize = 0.6f }, 3));      // the large icons are painted only for HAF's shader
            string shaderKey = C.SheetKey(new C.Settings { Shader = true }, 3);
            Assert.NotEqual(key, shaderKey);
            Assert.NotEqual(shaderKey, C.SheetKey(new C.Settings { Shader = true, BigSize = 0.6f }, 3));
            Assert.Equal(shaderKey, C.SheetKey(new C.Settings { Shader = true, Stand = 0.3f, NumberSize = 0.5f }, 3));   // the shader's own values: not painted
            Assert.NotEqual(key, C.SheetKey(a, 4));   // other pictures
            // an icon size that gives the same pixels paints the same sheet
            Assert.Equal(key, C.SheetKey(new C.Settings { IconSize = C.DefaultIconSize + 0.0005f }, 3));
        }

        // ---- whose picture ----

        // the game's sheet table, as far as the yields go (Tests/YieldIconRulesTests.cs has all 32 cells)
        static List<R.Entry> YieldEntries() => new[]
        {
            "FIMS_Food_2_2048", "FIMS_Indus_2_2048", "FIMS_Money_2_2048", "FIMS_Science_2_2048", "FIMS_NoFood_2048",
            "FIMS_Faith_2_2048", "FIMS_PublicOrder_2_2048", "Chevron", "FIMS_Influence_2_2048",
        }.Select((name, i) => new R.Entry { ShortPath = name, U0 = i * 0.1f, V0 = 0f, U1 = i * 0.1f + 0.09f, V1 = 0.09f }).ToList();

        [Fact]
        public void Each_yields_file_is_found_in_the_games_type_order()
        {
            // Food 0, Industry 1, Money 2, Science 3, Influence 4, PublicOrder 5, Faith 6
            var files = C.YieldFiles(YieldEntries(), new[] { "Faith.png", "food.PNG", "Chevron.png", "notes.txt", "FIMS_Money_2_2048.png", "PublicOrder.png" });
            Assert.Equal(new[] { "food.PNG", null, "FIMS_Money_2_2048.png", null, null, "PublicOrder.png", "Faith.png" }, files);
        }

        [Fact]
        public void A_yield_named_twice_takes_the_file_the_restyle_takes_and_no_files_means_the_games_glyphs()
        {
            var files = C.YieldFiles(YieldEntries(), new[] { "FIMS_Food_2_2048.png", "Food.png" });
            Assert.Equal("Food.png", files[0]);   // the yield's name wins, as in YieldIconRules.Place
            Assert.All(C.YieldFiles(YieldEntries(), new string[0]), f => Assert.Null(f));
            Assert.All(C.YieldFiles(YieldEntries(), null), f => Assert.Null(f));
        }

        [Fact]
        public void Each_type_names_the_sheet_cell_of_its_yields_glyph()
        {
            Assert.Equal(new[] { "FIMS_Food_2_2048", "FIMS_Indus_2_2048", "FIMS_Money_2_2048", "FIMS_Science_2_2048", "FIMS_Influence_2_2048", "FIMS_PublicOrder_2_2048", "FIMS_Faith_2_2048" },
                         Enumerable.Range(0, 7).Select(C.SheetName));
            Assert.Null(C.SheetName(7));
            Assert.Null(C.SheetName(-1));
        }

        // ---- the file ----

        [Fact]
        public void A_file_without_clusters_has_them_off_at_the_defaults_and_says_nothing()
        {
            var problems = new List<string>();
            var s = R.Parse("{\"enabled\":true}", problems);
            Assert.Empty(problems);
            Assert.False(s.Clusters.Enabled);
            Assert.Equal(5, s.Clusters.Max);
            Assert.Equal(C.DefaultIconSize, s.Clusters.IconSize);
            Assert.Equal(C.DefaultSpread, s.Clusters.Spread);
            Assert.Equal(C.DefaultOutline, s.Clusters.Outline);
        }

        [Fact]
        public void The_clusters_are_read_and_written_back_the_same()
        {
            var problems = new List<string>();
            var s = R.Parse("{\"enabled\":true,\"clusters\":{\"enabled\":true,\"max\":3,\"iconSize\":0.5,\"spread\":1.1,\"outline\":0}}", problems);
            Assert.Empty(problems);
            Assert.True(s.Clusters.Enabled);
            Assert.Equal(3, s.Clusters.Max);
            Assert.Equal(0.5f, s.Clusters.IconSize);
            Assert.Equal(1.1f, s.Clusters.Spread);
            Assert.Equal(0f, s.Clusters.Outline);
            var again = R.Parse(R.ToJson(s), problems);
            Assert.Empty(problems);
            Assert.Equal(R.ToJson(s), R.ToJson(again));
            Assert.Contains("\"clusters\"", R.ToJson(s));
            Assert.Contains("\"max\": 3", R.ToJson(s));
        }

        [Theory]
        [InlineData("{\"clusters\":7}", "\"clusters\" is not an object")]
        [InlineData("{\"clusters\":{\"enabled\":1}}", "clusters \"enabled\" is not true or false")]
        [InlineData("{\"clusters\":{\"max\":0}}", "clusters \"max\" is not a whole number from 1 to 5")]
        [InlineData("{\"clusters\":{\"max\":6}}", "clusters \"max\" is not a whole number from 1 to 5")]
        [InlineData("{\"clusters\":{\"max\":2.5}}", "clusters \"max\" is not a whole number from 1 to 5")]
        [InlineData("{\"clusters\":{\"max\":99999999999999999999}}", "clusters \"max\" is not a whole number from 1 to 5")]
        [InlineData("{\"clusters\":{\"max\":\"3\"}}", "clusters \"max\" is not a whole number from 1 to 5")]
        [InlineData("{\"clusters\":{\"iconSize\":\"big\"}}", "clusters \"iconSize\" is not a number")]
        [InlineData("{\"clusters\":{\"spread\":null}}", "clusters \"spread\" is not a number")]
        [InlineData("{\"clusters\":{\"colour\":1}}", "clusters \"colour\" is not a setting of this file")]
        public void A_wrong_entry_is_named_and_left_at_its_default(string json, string expect)
        {
            var problems = new List<string>();
            var s = R.Parse(json, problems);
            Assert.Single(problems);
            Assert.StartsWith(expect, problems[0]);
            Assert.False(s.Clusters.Enabled);
            Assert.Equal(5, s.Clusters.Max);
            Assert.Equal(C.DefaultIconSize, s.Clusters.IconSize);
            Assert.Equal(C.DefaultSpread, s.Clusters.Spread);
        }

        [Theory]
        [InlineData("iconSize", 5.0, C.MaxIconSize)]
        [InlineData("iconSize", 0.01, C.MinIconSize)]
        [InlineData("spread", 9.0, C.MaxSpread)]
        [InlineData("spread", -1.0, C.MinSpread)]
        [InlineData("outline", 1.0, C.MaxOutline)]
        [InlineData("outline", -0.5, 0f)]
        public void A_value_outside_its_span_is_held_used_and_named(string key, double value, float held)
        {
            var problems = new List<string>();
            var s = R.Parse("{\"clusters\":{\"" + key + "\":" + value.ToString(System.Globalization.CultureInfo.InvariantCulture) + "}}", problems);
            Assert.Single(problems);
            Assert.Contains("held to", problems[0]);
            float got = key == "iconSize" ? s.Clusters.IconSize : key == "spread" ? s.Clusters.Spread : s.Clusters.Outline;
            Assert.Equal(held, got);
        }

        // "Defaults" in both dialogs. The game draws no clusters, so these are HAF's values: the ones the guide's
        // table gives (docs/Yield-Icons.md), written out here so a changed default has to change them too.
        [Fact]
        public void Defaults_puts_the_seven_sliders_back_and_leaves_the_two_boxes()
        {
            foreach (bool on in new[] { false, true })
                foreach (bool shader in new[] { false, true })
                {
                    var s = new C.Settings { Enabled = on, Shader = shader, Max = 2, IconSize = 0.6f, Spread = 1.3f, Outline = 0.07f, Stand = 0.25f, BigSize = 0.5f, NumberSize = 0.6f };
                    Assert.False(C.SlidersAtDefault(s));
                    C.ResetSliders(s);
                    Assert.Equal(on, s.Enabled); Assert.Equal(shader, s.Shader);
                    Assert.Equal(5, s.Max);
                    Assert.Equal(0.42f, s.IconSize); Assert.Equal(0.85f, s.Spread); Assert.Equal(0.02f, s.Outline);
                    Assert.Equal(1f, s.Stand); Assert.Equal(0.8f, s.BigSize); Assert.Equal(0.4f, s.NumberSize);
                    Assert.True(C.SlidersAtDefault(s));
                    // what the file holds is a new file's, the boxes apart
                    var fresh = new C.Settings { Enabled = on, Shader = shader };
                    Assert.Equal(C.ToJson(fresh).ToString(), C.ToJson(s).ToString());
                }
            C.ResetSliders(null);
            Assert.True(C.SlidersAtDefault(null));
        }

        [Theory]
        [InlineData("Max")]
        [InlineData("IconSize")]
        [InlineData("Spread")]
        [InlineData("Outline")]
        [InlineData("Stand")]
        [InlineData("BigSize")]
        [InlineData("NumberSize")]
        public void Each_slider_alone_is_seen_as_moved_and_put_back(string which)
        {
            var s = new C.Settings();
            Assert.True(C.SlidersAtDefault(s));
            switch (which)
            {
                case "Max": s.Max = 4; break;
                case "IconSize": s.IconSize = 0.43f; break;
                case "Spread": s.Spread = 0.86f; break;
                case "Outline": s.Outline = 0.03f; break;
                case "Stand": s.Stand = 0.99f; break;
                case "BigSize": s.BigSize = 0.81f; break;
                default: s.NumberSize = 0.41f; break;
            }
            Assert.False(C.SlidersAtDefault(s), which + " moved is not seen");
            C.ResetSliders(s);
            Assert.Equal(C.ToJson(new C.Settings()).ToString(), C.ToJson(s).ToString());
        }

        [Fact]
        public void A_slider_moved_by_less_than_the_file_holds_is_at_its_default()
        {
            var s = new C.Settings { IconSize = 0.42001f };   // the file holds four decimals: nothing to put back
            Assert.True(C.SlidersAtDefault(s));
        }

        [Fact]
        public void The_defaults_in_words_are_the_values()
            => Assert.Equal("Up to 5, Icon size 0.42, Spacing 0.85, Dark rim 0.02, Stand up 1, Single icon size 0.8, Number size 0.4", C.SliderDefaultsText());

        [Fact]
        public void The_written_max_is_always_one_to_five()
        {
            Assert.Contains("\"max\": 1", R.ToJson(new R.Settings { Clusters = { Max = -3 } }));
            Assert.Contains("\"max\": 5", R.ToJson(new R.Settings { Clusters = { Max = 40 } }));
        }
    }
}
