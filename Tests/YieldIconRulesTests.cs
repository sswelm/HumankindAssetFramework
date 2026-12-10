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
                Assert.False(string.IsNullOrWhiteSpace(l.Hint), l.Key);   // the dialog's tooltip says what the value does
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
        public void A_value_is_held_inside_what_a_material_can_take_and_the_file_is_told()
        {
            var problems = new List<string>();
            var s = R.Parse(@"{ ""look"": { ""discColour"": [2, -1, 0.5, 1], ""iconSize"": 1e9, ""numberPosition"": [-1e9, 3], ""numberSize"": 1.5 } }", problems);
            Assert.Equal(new[] { 1f, 0f, 0.5f, 1f }, s.Look["discColour"]);
            Assert.Equal(R.HardLimit, s.Look["iconSize"][0]);
            Assert.Equal(new[] { -R.HardLimit, 3f }, s.Look["numberPosition"]);
            Assert.Equal(1.5f, s.Look["numberSize"][0]);
            // used, and named: a colour written 0 to 255 must not turn white without a word
            Assert.Equal(3, problems.Count);
            Assert.Contains(problems, p => p.Contains("discColour") && p.Contains("0 to 1"));
            Assert.Contains(problems, p => p.Contains("iconSize") && p.Contains("held to 100"));
            Assert.Contains(problems, p => p.Contains("numberPosition") && p.Contains("held to -100, 3"));
        }

        [Fact]
        public void A_sheet_scale_too_large_for_a_number_is_a_problem_not_the_end_of_the_file()
        {
            var problems = new List<string>();
            var s = R.Parse(@"{ ""sheetScale"": 99999999999999999999999, ""enabled"": true, ""look"": { ""iconSize"": 0.1 } }", problems);
            Assert.True(s.Enabled);
            Assert.Equal(1, s.SheetScale);
            Assert.Equal(new[] { 0.1f }, s.Look["iconSize"]);
            Assert.Single(problems);
            Assert.Contains("sheetScale", problems[0]);
        }

        [Fact]
        public void A_setting_of_the_wrong_kind_keeps_its_default_and_is_named()
        {
            var problems = new List<string>();
            var s = R.Parse(@"{ ""enabled"": ""yes"", ""iconFolder"": 3, ""look"": [1, 2], ""sheetScale"": 2 }", problems);
            Assert.False(s.Enabled); Assert.Equal("", s.IconFolder); Assert.Empty(s.Look);
            Assert.Equal(2, s.SheetScale);
            Assert.Equal(3, problems.Count);
            Assert.Contains(problems, p => p.Contains("\"enabled\""));
            Assert.Contains(problems, p => p.Contains("\"iconFolder\""));
            Assert.Contains(problems, p => p.Contains("\"look\""));
        }

        [Fact]
        public void Nothing_at_all_is_not_a_file()
        {
            var problems = new List<string>();
            var s = R.Parse(null, problems);
            Assert.False(s.Enabled);
            Assert.Single(problems);
        }

        [Fact]
        public void The_folder_name_loses_the_blanks_round_it()
        {
            var s = R.Parse(@"{ ""iconFolder"": ""  my icons  "" }", null);
            Assert.Equal("my icons", s.IconFolder);
        }

        [Fact]
        public void The_file_is_written_in_the_tables_order_with_four_decimals_whatever_the_culture()
        {
            var s = new R.Settings();
            // set in the reverse of the table's order, with a float's own digits
            s.Look["numberSize"] = new[] { 1.23456789f };
            s.Look["discColour"] = new[] { 0.1f, 0.2f, 0.3f, 0.123456f };
            s.Look["iconSize"] = new[] { 0.076f };
            var before = System.Threading.Thread.CurrentThread.CurrentCulture;
            string json;
            try
            {
                System.Threading.Thread.CurrentThread.CurrentCulture = new System.Globalization.CultureInfo("de-DE");   // a comma for the decimal point
                json = R.ToJson(s);
            }
            finally { System.Threading.Thread.CurrentThread.CurrentCulture = before; }
            Assert.Contains("\"iconSize\": 0.076,", json);     // not 0.07599999755620956
            Assert.Contains("\"numberSize\": 1.2346", json);
            Assert.Contains("0.1235", json);
            Assert.True(json.IndexOf("iconSize", StringComparison.Ordinal) < json.IndexOf("discColour", StringComparison.Ordinal));
            Assert.True(json.IndexOf("discColour", StringComparison.Ordinal) < json.IndexOf("numberSize", StringComparison.Ordinal));
            Assert.Equal("0.5", R.Text(0.5f));
            Assert.Equal("-1", R.Text(-1f));
            Assert.Equal("0.076", R.Text(0.076f));
        }

        [Fact]
        public void An_empty_file_is_the_games_look()
        {
            var problems = new List<string>();
            var s = R.Parse("{}", problems);
            Assert.Empty(problems);
            Assert.False(s.Enabled); Assert.Equal(1, s.SheetScale); Assert.Equal("", s.IconFolder); Assert.Empty(s.Look);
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

        // ---- the game's stand-in sheet, and when ours is made again ----

        [Theory]
        [InlineData(1024, 64, true)]     // the full sheet beside the stand-in
        [InlineData(1024, 1024, true)]   // the full sheet alone
        [InlineData(2048, 0, true)]
        [InlineData(64, 64, false)]      // the stand-in alone: yields are not on screen
        [InlineData(64, 0, false)]
        [InlineData(512, 64, true)]      // a game update with a smaller full sheet: the larger of two is the full one
        [InlineData(512, 512, false)]    // ... and alone it cannot be told from a stand-in: nothing is made from it
        public void The_full_sheet_is_the_known_size_or_the_larger_of_two(int width, int smallestHeld, bool full)
            => Assert.Equal(full, R.IsFullSheet(width, smallestHeld));

        [Fact]
        public void Our_sheet_is_made_again_only_for_a_reason()
        {
            // made from the 1024 sheet at 1x from folder "a"
            bool Again(bool asked, int w, int h, int scale, string folder) => R.NeedsBuild(asked, true, 1024, 1024, 1, "a", w, h, scale, folder);
            Assert.False(Again(false, 1024, 1024, 1, "a"));    // the game dropped its full sheet and loaded it again: same pictures
            Assert.False(Again(false, 1024, 1024, 1, "A"));    // a Windows folder is the same folder in any case
            Assert.False(Again(false, 64, 64, 1, "a"));        // never for a smaller one
            Assert.True(Again(true, 1024, 1024, 1, "a"));      // "Read the files again"
            Assert.True(Again(false, 1024, 1024, 2, "a"));     // Detail 2x
            Assert.True(Again(false, 1024, 1024, 1, "b"));     // another folder
            Assert.True(Again(false, 2048, 2048, 1, "a"));     // a larger game sheet
            Assert.True(Again(false, 2048, 1024, 1, "a"));
            // never made: always
            Assert.True(R.NeedsBuild(false, false, 0, 0, 0, null, 1024, 1024, 1, "a"));
        }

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
        public void A_picture_that_is_not_square_is_averaged_in_both_directions()
        {
            // 4x2 -> 2x1, opaque greys. Rows as stored: 0 20 100 120 / 40 60 140 160. Each target is one 2x2 block:
            // a row and a column mixed up would give 60 and 100.
            var grey = new byte[] { 0, 20, 100, 120, 40, 60, 140, 160 };
            var src = new byte[8 * 4];
            for (int i = 0; i < 8; i++) { src[i * 4] = src[i * 4 + 1] = src[i * 4 + 2] = grey[i]; src[i * 4 + 3] = 255; }
            var dst = R.Resample(src, 4, 2, 2, 1);
            Assert.Equal(8, dst.Length);
            Assert.Equal(((byte)30, (byte)30, (byte)30, (byte)255), At(dst, 2, 0, 0));
            Assert.Equal(((byte)130, (byte)130, (byte)130, (byte)255), At(dst, 2, 1, 0));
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
        public void Bleed_goes_as_far_as_its_passes_and_gives_the_rest_the_average()
        {
            // 5x1: red, three transparent, blue. One pass reaches one pixel from each side; the middle one is
            // further than that and takes the picture's average colour.
            var px = new byte[] { 255, 0, 0, 255,   0, 0, 0, 0,   0, 0, 0, 0,   0, 0, 0, 0,   0, 0, 255, 255 };
            R.Bleed(px, 5, 1, 1);
            Assert.Equal(((byte)255, (byte)0, (byte)0, (byte)0), At(px, 5, 1, 0));
            Assert.Equal(((byte)128, (byte)0, (byte)128, (byte)0), At(px, 5, 2, 0));
            Assert.Equal(((byte)0, (byte)0, (byte)255, (byte)0), At(px, 5, 3, 0));
            // with passes to spare the middle is reached from both sides in the same pass: their mean, by pixels
            var px2 = new byte[] { 255, 0, 0, 255,   0, 0, 0, 0,   0, 0, 0, 0,   0, 0, 0, 0,   0, 0, 255, 255 };
            R.Bleed(px2, 5, 1, 4);
            Assert.Equal(((byte)127, (byte)0, (byte)127, (byte)0), At(px2, 5, 2, 0));
        }

        [Fact]
        public void Bleed_works_across_rows_as_well_as_along_them()
        {
            // 3 wide, 2 high: red in the bottom left corner, blue in the top right, the rest transparent.
            //   row 1:  .  .  B        after one pass:  R  P  B      (P = both are neighbours, also on the diagonal)
            //   row 0:  R  .  .                         R  P  B
            var px = new byte[3 * 2 * 4];
            px[0] = 255; px[3] = 255;                               // (0,0) red
            int b = (1 * 3 + 2) * 4; px[b + 2] = 255; px[b + 3] = 255;   // (2,1) blue
            R.Bleed(px, 3, 2, 1);
            Assert.Equal(((byte)255, (byte)0, (byte)0, (byte)0), At(px, 3, 0, 1));
            Assert.Equal(((byte)127, (byte)0, (byte)127, (byte)0), At(px, 3, 1, 0));
            Assert.Equal(((byte)127, (byte)0, (byte)127, (byte)0), At(px, 3, 1, 1));
            Assert.Equal(((byte)0, (byte)0, (byte)255, (byte)0), At(px, 3, 2, 0));
            Assert.Equal(((byte)255, (byte)0, (byte)0, (byte)255), At(px, 3, 0, 0));
            Assert.Equal(((byte)0, (byte)0, (byte)255, (byte)255), At(px, 3, 2, 1));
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
