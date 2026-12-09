using System;
using System.Collections.Generic;
using System.Linq;
using Xunit;
using R = HumankindAssetFramework.YieldIconRules;

namespace HumankindAssetFramework.Tests
{
    // The pure rules of the yield icon restyle (Patches/YieldIconRules.cs): the file, which picture goes in which
    // cell of the game's sheet, and the pixel arithmetic. The game side (YieldIconStyle.cs) is a reflection and
    // material shell over these and can only be judged in the game.
    public class YieldIconRulesTests
    {
        // The game's own sheet table, read from the bundle on 2026-12-09: cell name and bottom-left corner in pixels
        // of the 1024 sheet. Every cell is 128 px.
        static readonly (string name, int x, int y)[] GameSheet =
        {
            ("FIMS_Food_2_2048", 8, 744), ("FIMS_Indus_2_2048", 152, 744), ("FIMS_Money_2_2048", 8, 888), ("FIMS_Science_2_2048", 152, 888),
            ("FIMS_Number00_2_2048", 296, 888), ("FIMS_Number01_2_2048", 440, 888), ("FIMS_Number02_2_2048", 584, 888), ("FIMS_Number03_2_2048", 728, 888),
            ("FIMS_Number04_2_2048", 872, 888), ("FIMS_Number05_2_2048", 296, 744), ("FIMS_Number06_2_2048", 440, 744), ("FIMS_Number07_2_2048", 584, 744),
            ("FIMS_Number08_2_2048", 728, 744), ("FIMS_Number09_2_2048", 872, 744), ("FIMS_NoFood_2048", 8, 600), ("FIMS_NoFood_2048", 152, 600),
            ("FIMS_NoIndus_2048", 296, 600), ("FIMS_NoMoney_2048", 440, 600), ("FIMS_NoScience_2048", 584, 600), ("FIMS_Food_2048", 728, 600),
            ("FIMS_Industry_2048", 872, 600), ("FIMS_Money_2048", 8, 456), ("FIMS_Science_2048", 152, 456), ("FIMS_Faith_2048", 296, 456),
            ("FIMS_Influence_2048", 440, 456), ("FIMS_Faith_2_2048", 584, 456), ("FIMS_Science_2048", 728, 456), ("FIMS_PublicOrder_2_2048", 872, 456),
            ("FIMS_PublicOrder_2048", 8, 312), ("Chevron", 152, 312), ("CloseFat", 296, 312), ("FIMS_Influence_2_2048", 440, 312),
        };

        static List<R.Entry> Entries() =>
            GameSheet.Select(c => new R.Entry { ShortPath = c.name, U0 = c.x / 1024f, V0 = c.y / 1024f, U1 = (c.x + 128) / 1024f, V1 = (c.y + 128) / 1024f }).ToList();

        static byte[] Solid(int w, int h, byte r, byte g, byte b, byte a)
        {
            var px = new byte[w * h * 4];
            for (int i = 0; i < w * h; i++) { px[i * 4] = r; px[i * 4 + 1] = g; px[i * 4 + 2] = b; px[i * 4 + 3] = a; }
            return px;
        }

        static (byte r, byte g, byte b, byte a) At(byte[] px, int w, int x, int y) => (px[(y * w + x) * 4], px[(y * w + x) * 4 + 1], px[(y * w + x) * 4 + 2], px[(y * w + x) * 4 + 3]);

        // ---- the tables ----

        [Fact]
        public void Looks_have_one_key_and_one_property_each_and_a_bundle_value_of_their_size()
        {
            Assert.Equal(R.Looks.Length, R.Looks.Select(l => l.Key).Distinct(StringComparer.Ordinal).Count());
            Assert.Equal(R.Looks.Length, R.Looks.Select(l => l.Property).Distinct(StringComparer.Ordinal).Count());
            foreach (var l in R.Looks)
            {
                Assert.StartsWith("_", l.Property);
                Assert.Equal(l.Size, l.Bundle.Length);
                Assert.True(l.Min < l.Max, l.Key);
                // the game's own value is inside the slider, or the dialog could not show it
                foreach (var v in l.Bundle) Assert.InRange(v, l.Min, l.Max);
            }
        }

        [Fact]
        public void Every_yield_names_a_cell_of_the_games_sheet()
        {
            var entries = Entries();
            Assert.Equal(7, R.Cells.Length);
            foreach (var c in R.Cells) Assert.True(R.FindEntry(entries, c.SheetName) >= 0, c.File);
            Assert.Equal(R.Cells.Length, R.Cells.Select(c => R.FindEntry(entries, c.SheetName)).Distinct().Count());
        }

        // ---- the file ----

        [Fact]
        public void A_file_comes_back_as_it_was_written()
        {
            var s = new R.Settings { Enabled = true, SheetScale = 2, IconFolder = "my icons" };
            s.Look["iconSize"] = new[] { 0.09f };
            s.Look["numberPosition"] = new[] { 2.5f, -0.25f };
            s.Look["discColour"] = new[] { 0.1f, 0.2f, 0.3f, 0.4f };
            string json = R.ToJson(s);
            var problems = new List<string>();
            var back = R.Parse(json, problems);
            Assert.Empty(problems);
            Assert.True(back.Enabled); Assert.Equal(2, back.SheetScale); Assert.Equal("my icons", back.IconFolder);
            Assert.Equal(3, back.Look.Count);
            Assert.Equal(new[] { 0.09f }, back.Look["iconSize"]);
            Assert.Equal(new[] { 2.5f, -0.25f }, back.Look["numberPosition"]);
            Assert.Equal(new[] { 0.1f, 0.2f, 0.3f, 0.4f }, back.Look["discColour"]);
            Assert.Equal(json, R.ToJson(back));
        }

        [Fact]
        public void Text_that_is_not_json_is_off_and_says_so()
        {
            var problems = new List<string>();
            var s = R.Parse("{ \"enabled\": true, ", problems);
            Assert.False(s.Enabled);
            Assert.Empty(s.Look);
            Assert.Single(problems);
            Assert.Contains("not valid JSON", problems[0]);
        }

        [Fact]
        public void A_wrong_entry_is_left_out_named_and_the_rest_is_used()
        {
            var problems = new List<string>();
            var s = R.Parse(@"{ ""enabled"": true, ""sheetScale"": 3, ""colour"": 1,
                               ""look"": { ""iconSize"": 0.1, ""discColour"": [1, 0], ""numberSize"": ""big"", ""glow"": 2, ""numberPosition"": [1, 2] } }", problems);
            Assert.True(s.Enabled);
            Assert.Equal(1, s.SheetScale);
            Assert.Equal(new[] { "iconSize", "numberPosition" }, s.Look.Keys.OrderBy(k => k, StringComparer.Ordinal).ToArray());
            Assert.Equal(5, problems.Count);
            Assert.Contains(problems, p => p.Contains("sheetScale"));
            Assert.Contains(problems, p => p.Contains("\"colour\""));
            Assert.Contains(problems, p => p.Contains("discColour") && p.Contains("4 numbers"));
            Assert.Contains(problems, p => p.Contains("numberSize") && p.Contains("one number"));
            Assert.Contains(problems, p => p.Contains("glow"));
        }

        [Fact]
        public void A_value_is_held_inside_what_a_material_can_take()
        {
            var problems = new List<string>();
            var s = R.Parse(@"{ ""look"": { ""discColour"": [2, -1, 0.5, 1], ""iconSize"": 1e9, ""iconAltitude"": -1e9 } }", problems);
            Assert.Empty(problems);
            Assert.Equal(new[] { 1f, 0f, 0.5f, 1f }, s.Look["discColour"]);
            Assert.Equal(R.HardLimit, s.Look["iconSize"][0]);
            Assert.Equal(-R.HardLimit, s.Look["iconAltitude"][0]);
        }

        [Fact]
        public void An_empty_file_is_the_games_look()
        {
            var problems = new List<string>();
            var s = R.Parse("{}", problems);
            Assert.Empty(problems);
            Assert.False(s.Enabled); Assert.Equal(1, s.SheetScale); Assert.Equal("", s.IconFolder); Assert.Empty(s.Look);
        }

        [Fact]
        public void A_copy_does_not_share_its_values()
        {
            var s = new R.Settings();
            s.Look["iconSize"] = new[] { 0.09f };
            var c = s.Clone();
            c.Look["iconSize"][0] = 0.2f;
            Assert.Equal(0.09f, s.Look["iconSize"][0]);
        }

        // ---- which file goes in which cell ----

        [Fact]
        public void A_yield_name_and_a_sheet_name_both_find_their_cell()
        {
            var entries = Entries();
            var left = new List<string>();
            var placed = R.Place(entries, new[] { "food.PNG", "Chevron.png", "FIMS_NoFood_2048#2.png", "notes.txt" }, left);
            Assert.Empty(left);
            Assert.Equal(3, placed.Count);
            Assert.Equal(0, placed.Single(p => p.File == "food.PNG").Entry);
            Assert.Equal("Food", placed.Single(p => p.File == "food.PNG").Label);
            Assert.Equal(29, placed.Single(p => p.File == "Chevron.png").Entry);
            Assert.Equal(15, placed.Single(p => p.File == "FIMS_NoFood_2048#2.png").Entry);
        }

        [Fact]
        public void The_second_cell_of_a_name_is_reached_only_by_its_number()
        {
            var entries = Entries();
            Assert.Equal("FIMS_NoFood_2048", R.SheetName(entries, 14));
            Assert.Equal("FIMS_NoFood_2048#2", R.SheetName(entries, 15));
            Assert.Equal("FIMS_Science_2048#2", R.SheetName(entries, 26));
            Assert.Equal(14, R.FindEntry(entries, "fims_nofood_2048"));
            Assert.Equal(-1, R.FindEntry(entries, "FIMS_NoFood_2048#3"));
        }

        [Fact]
        public void A_file_that_names_nothing_and_a_second_file_for_one_cell_are_left_with_the_reason()
        {
            var entries = Entries();
            var left = new List<string>();
            // the sheet name sorts before "Food.png": the yield's own name still wins
            var placed = R.Place(entries, new[] { "FIMS_Food_2_2048.png", "Food.png", "Wheat.png" }, left);
            Assert.Single(placed);
            Assert.Equal("Food.png", placed[0].File);
            Assert.Equal(2, left.Count);
            Assert.Contains(left, l => l.StartsWith("FIMS_Food_2_2048.png") && l.Contains("already has Food.png"));
            Assert.Contains(left, l => l.StartsWith("Wheat.png") && l.Contains("no yield and no sheet cell"));
        }

        [Fact]
        public void A_yield_whose_cell_left_the_sheet_is_left_and_says_which_cell()
        {
            var entries = Entries().Where(e => e.ShortPath != "FIMS_Faith_2_2048").ToList();
            var left = new List<string>();
            var placed = R.Place(entries, new[] { "Faith.png" }, left);
            Assert.Empty(placed);
            Assert.Single(left);
            Assert.Contains("FIMS_Faith_2_2048", left[0]);
        }

        [Fact]
        public void The_export_names_a_yields_cell_after_the_yield()
        {
            var entries = Entries();
            Assert.Equal("Food.png", R.ExportName(entries, 0));
            Assert.Equal("PublicOrder.png", R.ExportName(entries, 27));
            Assert.Equal("Chevron.png", R.ExportName(entries, 29));
            Assert.Equal("FIMS_NoFood_2048#2.png", R.ExportName(entries, 15));
            // every export name finds its own cell again
            var names = Enumerable.Range(0, entries.Count).Select(i => R.ExportName(entries, i)).ToList();
            Assert.Equal(entries.Count, names.Distinct(StringComparer.OrdinalIgnoreCase).Count());
            var left = new List<string>();
            var placed = R.Place(entries, names, left);
            Assert.Empty(left);
            for (int i = 0; i < entries.Count; i++) Assert.Equal(i, placed.Single(p => p.File == names[i]).Entry);
        }

        // ---- the cell's rectangle ----

        [Theory]
        [InlineData(1024, 8, 744, 128)]
        [InlineData(2048, 16, 1488, 256)]
        [InlineData(64, 0, 46, 8)]   // the low-detail stand-in: 0.5 rounds to 0, 46.5 to 46, and the cell is still 8 px
        public void The_food_cell_is_where_the_game_puts_it_at_every_sheet_size(int size, int x, int y, int cell)
        {
            Assert.True(R.PixelRect(Entries()[0], size, size, out int px, out int py, out int w, out int h));
            Assert.Equal((x, y, cell, cell), (px, py, w, h));
        }

        [Fact]
        public void A_cell_outside_the_sheet_or_empty_is_refused()
        {
            Assert.False(R.PixelRect(new R.Entry { U0 = 0.9f, V0 = 0f, U1 = 1.1f, V1 = 0.1f }, 1024, 1024, out _, out _, out _, out _));
            Assert.False(R.PixelRect(new R.Entry { U0 = 0.5f, V0 = 0.5f, U1 = 0.5f, V1 = 0.6f }, 1024, 1024, out _, out _, out _, out _));
            Assert.False(R.PixelRect(new R.Entry { U0 = -0.1f, V0 = 0f, U1 = 0.1f, V1 = 0.1f }, 1024, 1024, out _, out _, out _, out _));
        }

        [Theory]
        [InlineData(64, 1, 1024)]
        [InlineData(1024, 1, 1024)]
        [InlineData(1024, 2, 2048)]
        [InlineData(2048, 2, 4096)]
        [InlineData(4096, 2, 4096)]
        [InlineData(1024, 7, 1024)]   // anything but 2 is 1
        public void The_sheet_is_never_smaller_than_the_games_full_one(int baseSize, int scale, int expected)
            => Assert.Equal(expected, R.SheetSize(baseSize, scale));

        // ---- pixels ----

        [Fact]
        public void A_picture_at_its_own_size_is_copied()
        {
            var src = new byte[] { 1, 2, 3, 4, 5, 6, 7, 8 };
            var dst = R.Resample(src, 2, 1, 2, 1);
            Assert.Equal(src, dst);
            Assert.NotSame(src, dst);
        }

        [Fact]
        public void Halving_averages_alpha_and_weights_colour_by_it()
        {
            // 2x2 -> 1x1: one opaque red pixel, three fully transparent GREEN ones. Alpha is a quarter; the colour
            // is the red of the one pixel that is drawn, not a quarter red and three quarters green.
            var src = new byte[] { 255, 0, 0, 255,   0, 255, 0, 0,   0, 255, 0, 0,   0, 255, 0, 0 };
            var dst = R.Resample(src, 2, 2, 1, 1);
            Assert.Equal(new byte[] { 255, 0, 0, 64 }, dst);
        }

        [Fact]
        public void A_size_that_does_not_divide_keeps_the_average()
        {
            // 3x1 -> 2x1 of opaque greys 0, 90, 180: each target covers 1.5 source pixels
            var src = new byte[] { 0, 0, 0, 255,   90, 90, 90, 255,   180, 180, 180, 255 };
            var dst = R.Resample(src, 3, 1, 2, 1);
            Assert.Equal((byte)30, dst[0]);    // (0*1 + 90*0.5) / 1.5
            Assert.Equal((byte)150, dst[4]);   // (90*0.5 + 180*1) / 1.5
            Assert.Equal((byte)255, dst[3]);
        }

        [Fact]
        public void A_picture_made_larger_keeps_its_pixels_as_squares()
        {
            var src = new byte[] { 10, 20, 30, 255,   200, 210, 220, 128 };
            var dst = R.Resample(src, 2, 1, 4, 2);
            for (int y = 0; y < 2; y++)
            {
                Assert.Equal(((byte)10, (byte)20, (byte)30, (byte)255), At(dst, 4, 0, y));
                Assert.Equal(((byte)10, (byte)20, (byte)30, (byte)255), At(dst, 4, 1, y));
                Assert.Equal(((byte)200, (byte)210, (byte)220, (byte)128), At(dst, 4, 2, y));
                Assert.Equal(((byte)200, (byte)210, (byte)220, (byte)128), At(dst, 4, 3, y));
            }
        }

        [Fact]
        public void Resample_refuses_what_is_not_a_picture()
        {
            Assert.Null(R.Resample(null, 2, 2, 1, 1));
            Assert.Null(R.Resample(new byte[8], 2, 2, 1, 1));   // too short for 2x2
            Assert.Null(R.Resample(new byte[16], 2, 2, 0, 1));
        }

        [Fact]
        public void Bleed_gives_transparent_pixels_the_colour_beside_them_and_leaves_alpha()
        {
            // 5x1: one opaque orange pixel in the middle, black transparent pixels round it
            var px = Solid(5, 1, 0, 0, 0, 0);
            px[2 * 4] = 250; px[2 * 4 + 1] = 120; px[2 * 4 + 2] = 10; px[2 * 4 + 3] = 255;
            R.Bleed(px, 5, 1, 1);
            Assert.Equal(((byte)250, (byte)120, (byte)10, (byte)0), At(px, 5, 1, 0));
            Assert.Equal(((byte)250, (byte)120, (byte)10, (byte)255), At(px, 5, 2, 0));
            Assert.Equal(((byte)250, (byte)120, (byte)10, (byte)0), At(px, 5, 3, 0));
            // one pass reaches one pixel; what is further gets the picture's average colour, never black
            Assert.Equal(((byte)250, (byte)120, (byte)10, (byte)0), At(px, 5, 0, 0));
            Assert.Equal(((byte)250, (byte)120, (byte)10, (byte)0), At(px, 5, 4, 0));
        }

        [Fact]
        public void Bleed_spreads_from_the_nearest_colour_not_the_average()
        {
            // 4x1: red on the left, blue on the right, two transparent pixels between
            var px = new byte[] { 255, 0, 0, 255,   0, 0, 0, 0,   0, 0, 0, 0,   0, 0, 255, 255 };
            R.Bleed(px, 4, 1, 4);
            Assert.Equal(((byte)255, (byte)0, (byte)0, (byte)0), At(px, 4, 1, 0));
            Assert.Equal(((byte)0, (byte)0, (byte)255, (byte)0), At(px, 4, 2, 0));
        }

        [Fact]
        public void Bleed_takes_the_colour_of_a_nearly_transparent_pixel_from_the_picture_too()
        {
            // 3x1: black at alpha 2 (what a paint tool leaves round a soft edge), opaque green, black at alpha 8.
            // Under the limit the black is replaced, at the limit it is the picture's own and stays.
            var px = new byte[] { 0, 0, 0, 2,   40, 200, 60, 255,   0, 0, 0, (byte)R.FaintAlpha };
            R.Bleed(px, 3, 1, 2);
            Assert.Equal(((byte)40, (byte)200, (byte)60, (byte)2), At(px, 3, 0, 0));
            Assert.Equal(((byte)40, (byte)200, (byte)60, (byte)255), At(px, 3, 1, 0));
            Assert.Equal(((byte)0, (byte)0, (byte)0, (byte)R.FaintAlpha), At(px, 3, 2, 0));
        }

        [Fact]
        public void Bleed_leaves_a_picture_with_nothing_above_the_faint_limit_alone()
        {
            var px = new byte[] { 9, 9, 9, 3,   0, 0, 0, 0 };
            R.Bleed(px, 2, 1, 2);
            Assert.Equal(new byte[] { 9, 9, 9, 3,   0, 0, 0, 0 }, px);
        }

        [Fact]
        public void Bleed_leaves_a_fully_transparent_picture_alone()
        {
            var px = Solid(3, 3, 7, 8, 9, 0);
            R.Bleed(px, 3, 3, 4);
            Assert.Equal(Solid(3, 3, 7, 8, 9, 0), px);
        }

        [Fact]
        public void Blit_overwrites_its_rectangle_and_nothing_else()
        {
            var dst = Solid(4, 4, 1, 1, 1, 1);
            var src = Solid(2, 2, 9, 8, 7, 0);   // alpha 0 too: the old cell must not show through
            Assert.True(R.Blit(dst, 4, 4, 1, 2, src, 2, 2));
            for (int y = 0; y < 4; y++)
                for (int x = 0; x < 4; x++)
                {
                    bool inside = x >= 1 && x < 3 && y >= 2;
                    Assert.Equal(inside ? ((byte)9, (byte)8, (byte)7, (byte)0) : ((byte)1, (byte)1, (byte)1, (byte)1), At(dst, 4, x, y));
                }
        }

        [Fact]
        public void Blit_and_crop_refuse_a_rectangle_that_does_not_fit()
        {
            var dst = Solid(4, 4, 1, 1, 1, 1);
            var before = (byte[])dst.Clone();
            Assert.False(R.Blit(dst, 4, 4, 3, 3, Solid(2, 2, 9, 9, 9, 9), 2, 2));
            Assert.False(R.Blit(dst, 4, 4, -1, 0, Solid(2, 2, 9, 9, 9, 9), 2, 2));
            Assert.Equal(before, dst);
            Assert.Null(R.Crop(dst, 4, 4, 3, 3, 2, 2));
            Assert.Null(R.Crop(dst, 4, 4, 0, 0, 0, 2));
        }

        [Fact]
        public void A_cropped_cell_put_back_is_the_same_sheet()
        {
            var sheet = new byte[8 * 8 * 4];
            for (int i = 0; i < sheet.Length; i++) sheet[i] = (byte)(i * 7);
            var cell = R.Crop(sheet, 8, 8, 2, 3, 4, 2);
            Assert.Equal(4 * 2 * 4, cell.Length);
            Assert.Equal(At(sheet, 8, 2, 3), At(cell, 4, 0, 0));
            Assert.Equal(At(sheet, 8, 5, 4), At(cell, 4, 3, 1));
            var copy = (byte[])sheet.Clone();
            Assert.True(R.Blit(copy, 8, 8, 2, 3, cell, 4, 2));
            Assert.Equal(sheet, copy);
        }
    }
}
