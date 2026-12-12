using System;
using System.IO;
using Xunit;
using E = YieldIconEditorRules;
using K = HumankindAssetFramework.YieldClusterRules;
using R = HumankindAssetFramework.YieldIconRules;

namespace HumankindAssetFramework.Tests
{
    // The pure half of the editor's Yield Icons window (editor/YieldIconEditorRules.cs): which file is a yield's
    // picture, the preview's pixels, and when the file on disk is no longer the one the window read.
    public class YieldIconEditorRulesTests : IDisposable
    {
        readonly string dir = Path.Combine(Path.GetTempPath(), "haf-yield-editor-" + Guid.NewGuid().ToString("N"));

        public YieldIconEditorRulesTests() { Directory.CreateDirectory(dir); }
        public void Dispose() { Directory.Delete(dir, true); }

        string Touch(params string[] parts)
        {
            string path = dir;
            foreach (var p in parts) path = Path.Combine(path, p);
            Directory.CreateDirectory(Path.GetDirectoryName(path));
            File.WriteAllBytes(path, new byte[] { 1 });
            return path;
        }

        // ---- one source for the game and the editor ----

        static string RepoRoot()
        {
            var at = new DirectoryInfo(AppContext.BaseDirectory);
            while (at != null && !File.Exists(Path.Combine(at.FullName, "HumankindAssetFramework.csproj"))) at = at.Parent;
            Assert.NotNull(at);
            return at.FullName;
        }

        // The window reads and writes the game's file with the game's rules because both compile the same three
        // files. A copy left in Patches/ (the plugin's default glob would compile it too, as a second definition),
        // or a link taken out of the plugin's project, ends that without a failing build on the editor's side.
        [Theory]
        [InlineData("YieldIconRules.cs")]
        [InlineData("YieldClusterRules.cs")]
        [InlineData("YieldIconFile.cs")]
        public void The_yield_rules_are_one_file_in_the_editor_package_linked_into_the_plugin(string file)
        {
            string root = RepoRoot();
            Assert.True(File.Exists(Path.Combine(root, "editor", file)), "editor/" + file + " is missing");
            Assert.True(File.Exists(Path.Combine(root, "editor", file + ".meta")), "editor/" + file + ".meta is missing: Unity makes a new one on every machine");
            Assert.False(File.Exists(Path.Combine(root, "Patches", file)), "Patches/" + file + " exists beside editor/" + file);
            string project = File.ReadAllText(Path.Combine(root, "HumankindAssetFramework.csproj"));
            Assert.Contains("<Compile Include=\"editor\\" + file + "\"", project);
        }

        // ---- the pictures ----

        [Fact]
        public void A_yields_picture_is_the_authors_file_by_the_games_own_matching()
        {
            string food = Touch("Food.png"), order = Touch("publicorder.PNG"), money = Touch("FIMS_Money_2_2048.png");
            Touch("Chevron.png"); Touch("notes.txt");
            var p = E.Pictures(dir);
            Assert.Equal(K.Yields, p.Length);
            // the game's type order: Food 0, Industry 1, Money 2, Science 3, Influence 4, PublicOrder 5, Faith 6
            Assert.Equal(food, p[0].Path); Assert.False(p[0].Game);
            Assert.Null(p[1].Path);
            Assert.Equal(money, p[2].Path);                 // the sheet's own name of the yield's cell
            Assert.Equal(order, p[5].Path, ignoreCase: true);   // a file name's case does not matter, as in the game
            Assert.Null(p[3].Path); Assert.Null(p[4].Path); Assert.Null(p[6].Path);
        }

        [Fact]
        public void The_yields_name_wins_over_the_cells_name_as_in_the_game()
        {
            string byYield = Touch("Food.png"); Touch("FIMS_Food_2_2048.png");
            Assert.Equal(byYield, E.Pictures(dir)[0].Path);
        }

        [Fact]
        public void A_yield_without_a_file_shows_the_games_exported_icon_and_says_it_is_the_games()
        {
            string mine = Touch("Food.png"); Touch(E.GameFolder, "Food.png");
            string theirs = Touch(E.GameFolder, "Faith.png");
            var p = E.Pictures(dir);
            Assert.Equal(mine, p[0].Path); Assert.False(p[0].Game);      // the author's file, not the export beside it
            Assert.Equal(theirs, p[6].Path); Assert.True(p[6].Game);
            Assert.Null(p[1].Path); Assert.False(p[1].Game);
        }

        [Fact]
        public void No_folder_is_no_picture_not_an_error()
        {
            foreach (var p in E.Pictures(Path.Combine(dir, "absent"))) Assert.Null(p.Path);
            foreach (var p in E.Pictures("")) Assert.Null(p.Path);
            foreach (var p in E.Pictures(null)) Assert.Null(p.Path);
        }

        [Fact]
        public void Labels_are_the_dialogs_names_in_the_games_type_order()
        {
            Assert.Equal("Food", E.Label(0));
            Assert.Equal("Stability", E.Label(5));   // the game's PublicOrder
            Assert.Equal("Faith", E.Label(6));
            Assert.Equal("", E.Label(7)); Assert.Equal("", E.Label(-1));
        }

        [Theory]
        [InlineData(256, 256, "256x256")]
        [InlineData(128, 128, "128x128")]
        [InlineData(300, 200, "300x200: not square, the game squeezes it into a square")]
        [InlineData(64, 64, "64x64: smaller than the game's 128 px cell, its pixels show as squares")]
        [InlineData(0, 0, "not a picture Unity can read")]
        public void A_pictures_note_says_what_the_game_does_with_its_size(int w, int h, string expected)
            => Assert.Equal(expected, E.PictureNote(w, h));

        // ---- the icon folder (YieldIconRules.IconFolderPath: the game's and the editor's one rule) ----

        [Fact]
        public void The_icon_folder_is_the_default_a_path_from_the_config_folder_or_the_path_as_given()
        {
            string config = Path.Combine(dir, "config");
            Assert.Equal(Path.Combine(config, R.DefaultIconFolder), R.IconFolderPath(config, ""));
            Assert.Equal(Path.Combine(config, R.DefaultIconFolder), R.IconFolderPath(config, "   "));
            Assert.Equal(Path.Combine(config, R.DefaultIconFolder), R.IconFolderPath(config, null));
            Assert.Equal(Path.Combine(config, "mine"), R.IconFolderPath(config, " mine "));
            Assert.Equal(Path.Combine(dir, "elsewhere"), R.IconFolderPath(config, Path.Combine(dir, "elsewhere")));
        }

        [Fact]
        public void A_picked_folder_is_stored_relative_inside_the_config_folder_and_blank_for_the_default()
        {
            string config = Path.Combine(dir, "config");
            Assert.Equal("", E.FolderSetting(config, Path.Combine(config, R.DefaultIconFolder)));
            Assert.Equal("", E.FolderSetting(config, Path.Combine(config, R.DefaultIconFolder) + Path.DirectorySeparatorChar));
            Assert.Equal("mine", E.FolderSetting(config, Path.Combine(config, "mine")));
            Assert.Equal(Path.Combine("a", "b"), E.FolderSetting(config, Path.Combine(config, "a", "b")));
            Assert.Equal(Path.Combine(dir, "elsewhere"), E.FolderSetting(config, Path.Combine(dir, "elsewhere")));
            // a folder whose name only starts like the config folder's is not inside it
            Assert.Equal(Path.Combine(dir, "config2", "x"), E.FolderSetting(config, Path.Combine(dir, "config2", "x")));
            Assert.Equal("", E.FolderSetting(config, ""));
            // what is stored leads back to what was picked
            Assert.Equal(Path.Combine(config, "a", "b"), R.IconFolderPath(config, E.FolderSetting(config, Path.Combine(config, "a", "b"))));
        }

        [Fact]
        public void A_picked_drive_root_stays_absolute_and_resolves_to_that_root()
        {
            string root = Path.GetPathRoot(Path.GetFullPath(dir));
            string setting = E.FolderSetting(Path.Combine(dir, "config"), root);
            Assert.Equal(root, setting);
            Assert.Equal(root, R.IconFolderPath(Path.Combine(dir, "config"), setting));
        }

        [Fact]
        public void A_config_folder_at_the_drive_root_keeps_relative_picks_relative()
        {
            string root = Path.GetPathRoot(Path.GetFullPath(dir));
            Assert.Equal("", E.FolderSetting(root, Path.Combine(root, R.DefaultIconFolder)));
            Assert.Equal(Path.Combine("icons", "mine"), E.FolderSetting(root, Path.Combine(root, "icons", "mine")));
        }

        // ---- the preview ----

        // an opaque square of one colour: a yield's picture
        static byte[] Square(int size, byte r, byte g, byte b)
        {
            var px = new byte[size * size * 4];
            for (int i = 0; i < size * size; i++) { px[i * 4] = r; px[i * 4 + 1] = g; px[i * 4 + 2] = b; px[i * 4 + 3] = 255; }
            return px;
        }

        static byte[] Sheet(K.Settings s)
        {
            var icons = new byte[K.Yields][]; var w = new int[K.Yields]; var h = new int[K.Yields];
            for (int t = 0; t < K.Yields; t++) { icons[t] = Square(64, (byte)(30 * t), 200, 40); w[t] = h[t] = 64; }
            var sheet = K.PaintSheet(icons, w, h, s, out int failed);
            Assert.NotNull(sheet); Assert.Equal(-1, failed);
            return sheet;
        }

        [Fact]
        public void A_preview_cell_is_the_sheets_own_cell_pixel_for_pixel()
        {
            var s = new K.Settings { Shader = true };
            var sheet = Sheet(s);
            foreach (int cell in new[] { K.Cell(0, 1), K.Cell(3, 5), K.BigCell(6), K.DigitCell })
            {
                var px = E.CellPixels(sheet, cell);
                Assert.Equal(K.CellPx * K.CellPx * 4, px.Length);
                K.CellOrigin(cell, out int x, out int y);
                for (int row = 0; row < K.CellPx; row += 37)
                    for (int col = 0; col < K.CellPx; col += 41)
                        for (int k = 0; k < 4; k++)
                            Assert.Equal(sheet[((y + row) * K.SheetPx + x + col) * 4 + k], px[(row * K.CellPx + col) * 4 + k]);
            }
            Assert.Null(E.CellPixels(sheet, -1));
            Assert.Null(E.CellPixels(sheet, K.DigitCell + 1));
            Assert.Null(E.CellPixels(null, 0));
        }

        // the rectangle of the pixels a number changed in an empty cell: x0, y0, x1, y1 (inclusive), or null
        static int[] Written(int amount, K.Settings s, out byte[] cell)
        {
            cell = new byte[K.CellPx * K.CellPx * 4];
            if (!E.WriteNumber(cell, amount, s)) return null;
            int x0 = int.MaxValue, y0 = int.MaxValue, x1 = -1, y1 = -1;
            for (int y = 0; y < K.CellPx; y++)
                for (int x = 0; x < K.CellPx; x++)
                    if (cell[(y * K.CellPx + x) * 4 + 3] > 0) { x0 = Math.Min(x0, x); y0 = Math.Min(y0, y); x1 = Math.Max(x1, x); y1 = Math.Max(y1, y); }
            return x1 < 0 ? null : new[] { x0, y0, x1, y1 };
        }

        [Theory]
        [InlineData(7, 1, 0.4f)]
        [InlineData(18, 2, 0.4f)]
        [InlineData(123, 3, 0.4f)]
        [InlineData(899, 3, 0.2f)]
        [InlineData(45, 2, 0.7f)]
        public void A_number_is_written_where_the_shader_writes_it(int amount, int digits, float numberSize)
        {
            var s = new K.Settings { NumberSize = numberSize };
            // the shader's own inputs: the number's middle, a digit's height, the step in digit heights
            K.NumberPlace(s, out float nx, out float ny, out float height, out float advance);
            double h = height * K.CellPx, step = h * advance, box = h * K.DigitBoxAspect;
            double left = nx * K.CellPx - step * digits / 2, bottom = ny * K.CellPx - h / 2;
            var at = Written(amount, s, out _);
            Assert.NotNull(at);
            // every digit's picture is its box, centred on its step: nothing is written outside the boxes ...
            Assert.InRange(at[0], left - (box - step) / 2 - 1.5, left + step);
            Assert.InRange(at[2], left + step * (digits - 1), left + step * digits + (box - step) / 2 + 1.5);
            Assert.InRange(at[1], bottom - 1.5, bottom + h / 2);
            Assert.InRange(at[3], bottom + h / 2, bottom + h + 1.5);
            // ... and the number is as wide as its digits: every step holds one
            Assert.True(at[2] - at[0] > step * (digits - 1), $"{at[2] - at[0]} px for {digits} digit(s) of step {step}");
            // centred on the cell, to the pixel a rounded place allows (a 1 is not symmetric: only the rim's reach is)
            Assert.InRange((at[0] + at[2]) / 2.0, nx * K.CellPx - box / 2, nx * K.CellPx + box / 2);
        }

        [Fact]
        public void The_digits_are_written_in_reading_order()
        {
            var s = new K.Settings();
            Written(18, s, out var a); Written(19, s, out var b); Written(81, s, out var c);
            int half = K.CellPx / 2 - 6;   // left of the middle, clear of the neighbour's rim
            bool sameTens = true, otherTens = false;
            for (int y = 0; y < K.CellPx; y++)
                for (int x = 0; x < half; x++)
                {
                    int o = (y * K.CellPx + x) * 4 + 3;
                    sameTens &= a[o] == b[o];
                    otherTens |= a[o] != c[o];
                }
            Assert.True(sameTens, "18 and 19 must have the same left digit");
            Assert.True(otherTens, "18 and 81 must not");
        }

        [Theory]
        [InlineData(0)]
        [InlineData(-3)]
        [InlineData(900)]
        public void What_the_shader_does_not_write_is_not_written(int amount)
        {
            Assert.Null(Written(amount, new K.Settings(), out var cell));
            Assert.All(cell, v => Assert.Equal(0, v));
        }

        [Fact]
        public void The_preview_is_the_clusters_up_to_the_limit_and_with_the_shader_the_single_icon_with_its_number()
        {
            var s = new K.Settings { Max = 3 };
            var sheet = Sheet(s);
            var cells = E.PreviewCells(sheet, 2, s, 12);
            Assert.Equal(3, cells.Count);
            for (int n = 1; n <= 3; n++) Assert.Equal(E.CellPixels(sheet, K.Cell(2, n)), cells[n - 1]);

            s.Shader = true;
            sheet = Sheet(s);
            cells = E.PreviewCells(sheet, 2, s, 12);
            Assert.Equal(4, cells.Count);
            var plain = E.CellPixels(sheet, K.BigCell(2));
            var expected = (byte[])plain.Clone();
            Assert.True(E.WriteNumber(expected, 12, s));
            Assert.Equal(expected, cells[3]);
            Assert.NotEqual(plain, cells[3]);   // the number is on it
            Assert.Empty(E.PreviewCells(null, 2, s, 12));
            Assert.Empty(E.PreviewCells(sheet, K.Yields, s, 12));
        }

        [Theory]
        [InlineData(12, 5, 12)]
        [InlineData(3, 5, 6)]      // an amount the clusters draw: the first one they do not
        [InlineData(5, 5, 6)]
        [InlineData(2, 1, 2)]
        [InlineData(900, 5, 899)]  // the mark and above stay the game's
        [InlineData(5000, 5, 899)]
        public void The_previews_amount_is_one_the_single_icon_can_show(int asked, int max, int shown)
            => Assert.Equal(shown, E.PreviewAmount(asked, max));

        // ---- the file on disk ----

        [Fact]
        public void A_files_version_changes_with_its_bytes_and_only_then()
        {
            string path = Path.Combine(dir, R.FileName);
            Assert.Equal(E.NoFile, E.Version(path));
            File.WriteAllText(path, "{\"enabled\":true}");
            string first = E.Version(path);
            Assert.NotEqual(E.NoFile, first);
            File.SetLastWriteTimeUtc(path, DateTime.UtcNow.AddHours(1));
            Assert.Equal(first, E.Version(path));            // the same bytes written again are the same file
            File.WriteAllText(path, "{\"enabled\":false}");
            Assert.NotEqual(first, E.Version(path));
            File.Delete(path);
            Assert.Equal(E.NoFile, E.Version(path));
        }

        [Fact]
        public void A_file_that_cannot_be_read_is_neither_absent_nor_any_readable_file()
        {
            string path = Path.Combine(dir, R.FileName);
            File.WriteAllText(path, "{}");
            string readable = E.Version(path);
            using (new FileStream(path, FileMode.Open, FileAccess.ReadWrite, FileShare.None))
            {
                string held = E.Version(path);
                Assert.NotEqual(E.NoFile, held);
                Assert.NotEqual(readable, held);
                Assert.StartsWith("(unreadable", held);
            }
        }

        // The window does not read its own Save back: it takes the version of what it wrote from the text.
        [Theory]
        [InlineData("{\"enabled\":true}")]
        [InlineData("{\n  \"iconFolder\": \"caf\u00e9 \u6f22\"\n}")]   // not ASCII: the bytes on disk are UTF-8 without a mark
        [InlineData("")]
        public void The_version_of_a_text_is_the_version_of_the_file_Save_leaves_for_it(string json)
        {
            string path = Path.Combine(dir, R.FileName);
            YieldIconFile.Save(path, json, false);
            Assert.Equal(YieldIconFile.Version(path), YieldIconFile.VersionOfText(json));
            File.WriteAllText(path, "{}");                        // and over an existing file, keeping it
            YieldIconFile.Save(path, json, true);
            Assert.Equal(YieldIconFile.Version(path), YieldIconFile.VersionOfText(json));
            Assert.NotEqual(YieldIconFile.VersionOfText(json), YieldIconFile.VersionOfText(json + " "));
        }

        [Fact]
        public void A_config_folder_that_fails_to_make_a_path_is_an_unreadable_version_not_a_throw()
        {
            string v = YieldIconFile.Version(() => throw new InvalidOperationException("no config folder"));
            Assert.StartsWith("(unreadable", v);
            Assert.Contains("no config folder", v);
        }

        // ---- "of vanilla" ----

        // Quoted, then worked out: the game's icon pass draws its cell in a window "_IconSize" wide (0.076 of the
        // sheet, the look table's value for the game) where a cell is 128 px of 1024 (0.125); a cluster's cell
        // fills the same quad. So the game's picture takes 0.076 / 0.125 = 0.608 of the square a cluster is drawn in.
        // The guide gives the same in its own units: the square 1.6 wide, the game's icon 0.97 at its largest.
        [Fact]
        public void The_games_own_icon_takes_six_tenths_of_the_square_a_cluster_is_drawn_in()
        {
            Assert.Equal(0.125f, E.GameCellShare);
            Assert.Equal(0.076f / 0.125f, E.GameIconShare(), 5);
            Assert.Equal(0.97, 1.6 * E.GameIconShare(), 2);      // the guide's two figures
        }

        [Theory]
        [InlineData(0.42f, "69 % of vanilla")]     // a cluster's icon at HAF's default: 0.67 of the game's 0.97
        [InlineData(0.8f, "132 % of vanilla")]     // the single icon at HAF's default
        [InlineData(0.608f, "100 % of vanilla")]   // as wide as the game's own
        [InlineData(0.304f, "50 % of vanilla")]    // the game's icon for an amount of 1 is about this
        public void A_share_of_the_square_is_said_against_the_games_pictures_share(float share, string expected)
            => Assert.Equal(expected, E.Percent(share, E.GameIconShare()));

        // The game sizes an icon's quad by the amount; a cluster's square is the largest. So one cluster icon is a
        // span against the game's icon for the same amount. The guide's figures (docs/Yield-Icons.md): the square 1.6
        // wide, the game's icon 0.50 for an amount of 1 and 0.97 at its largest, a default cluster icon 0.67.
        [Fact]
        public void The_kernels_size_for_an_amount_is_the_rule_the_games_icon_program_holds()
        {
            Assert.Equal(0.821196 / 1.6, K.SizeShare(1), 5);       // the icon program's own constant for an amount of 1
            Assert.Equal(1.0, K.SizeShare(K.Mark), 9);             // a cluster's slot: the largest
            Assert.Equal(K.SizeShare(3), K.SizeShare(-3), 12);     // by the amount's size, as the kernel takes it
            Assert.Equal(0.50, 1.6 * E.GameIconShare(1), 2);       // the guide's 0.50
            Assert.True(K.SizeShare(9) > 0.998);                   // "from about 9 up"
        }

        [Fact]
        public void A_cluster_icon_is_said_against_the_games_icon_for_the_same_amount()
        {
            var s = new K.Settings();
            // 0.42 * 1.6 = 0.672 wide; the game's icon is 0.499 for an amount of 1 (135 %) and 0.946 for 5 (71 %)
            Assert.Equal("71 to 135 % of vanilla", E.ClusterPercent(s));
            s.Max = 1;
            Assert.Equal("135 % of vanilla", E.ClusterPercent(s));           // one amount, one figure
            s.Max = 3;                                                        // 0.672 against 0.861 for an amount of 3
            Assert.Equal("78 to 135 % of vanilla", E.ClusterPercent(s));
            Assert.Equal("", E.ClusterPercent(null));
        }

        [Theory]
        [InlineData(0.151f, 39, "26 to 49 % of vanilla")]
        [InlineData(0.158f, 40, "26 to 50 % of vanilla")]
        public void A_cluster_percentage_uses_the_painted_width_in_whole_pixels(float size, int width, string expected)
        {
            var s = new K.Settings { IconSize = size, Outline = 0f };
            // An opaque square measures the picture itself, without transparent padding or a rim.
            var stamp = K.Stamp(new byte[] { 255, 255, 255, 255 }, 1, 1, width, 0, out int stampSize);
            var sheet = new byte[K.SheetPx * K.SheetPx * 4];
            K.StampSizes(s, K.CellPx, out int painted, out int rim);
            Assert.Equal(width, painted);
            K.PaintCell(sheet, K.Cell(0, 1), stamp, stampSize, painted, 1, s);
            var cell = E.CellPixels(sheet, K.Cell(0, 1));
            int occupied = 0;
            for (int x = 0; x < K.CellPx; x++)
                if (cell[(K.CellPx / 2 * K.CellPx + x) * 4 + 3] != 0) occupied++;
            Assert.Equal(width, occupied);
            Assert.Equal(expected, E.ClusterPercent(s));
        }

        [Fact]
        public void The_single_icon_is_said_against_the_games_icon_for_the_same_amount_as_it_is_painted()
        {
            var s = new K.Settings();
            Assert.Equal("132 % of vanilla", E.SinglePercent(s));            // 205 px of 256 against 0.608
            // the icon gives way to the rim: at the widest rim (20 px) it stops at 216 px, and so does the figure
            s.Outline = 0.08f; s.BigSize = 0.9f;
            string held = E.SinglePercent(s);
            Assert.Equal("139 % of vanilla", held);
            s.BigSize = 1f;
            Assert.Equal(held, E.SinglePercent(s));
            s.BigSize = 0.5f;
            Assert.Equal("82 % of vanilla", E.SinglePercent(s));             // 128 px: under the cap, the slider's own value
            Assert.Equal("", E.SinglePercent(null));
        }

        [Fact]
        public void A_tiny_negative_value_is_nought_per_cent_not_minus_nought()
            => Assert.Equal("0 % of vanilla", E.Percent(-0.0001f, 1f));

        [Theory]
        [InlineData(0.076f, 0.076f, "100 % of vanilla")]   // an unticked row: the game's own value
        [InlineData(0.09f, 0.076f, "118 % of vanilla")]
        [InlineData(0.038f, 0.076f, "50 % of vanilla")]
        [InlineData(0f, 1.2f, "0 % of vanilla")]           // number size 0: the digits are gone
        [InlineData(0.5f, -1f, "")]                        // the game's "sized to the number" has nothing to compare with
        [InlineData(0.5f, 0f, "")]
        [InlineData(float.NaN, 1f, "")]
        [InlineData(1f, float.NaN, "")]
        public void A_value_is_said_against_the_games_own_where_the_game_has_one(float value, float vanilla, string expected)
            => Assert.Equal(expected, E.Percent(value, vanilla));

        // every number row of "Disc and number" has a game value above zero, but one: its percentage is blank, not a guess
        [Fact]
        public void Only_the_number_discs_radius_has_no_vanilla_value_to_compare_with()
        {
            var blank = new System.Collections.Generic.List<string>();
            foreach (var look in R.Looks)
                if (look.Kind == R.Kind.Number && E.Percent(look.Bundle[0], look.Bundle[0]) != "100 % of vanilla") blank.Add(look.Key);
            Assert.Equal(new[] { "numberDiscRadius" }, blank);
        }

        // ---- the mouse-over help: every setting has one ----

        [Fact]
        public void Every_control_of_the_window_has_a_help_text_of_its_own()
        {
            var all = YieldIconEditorHelp.All();
            // the restyle box; the pictures' part with its folder field, two buttons and the folder line; per yield its
            // name, Choose and its preview button; Read again and Detail; the clusters' part, box and four sliders; the
            // shader's box and three sliders; the two percentages and Defaults; Preview, Ground and Amount; the disc and
            // number part and its twelve rows; Save, Reload and Game's look
            Assert.Equal(1 + 5 + 3 * K.Yields + 2 + 6 + 4 + 3 + 3 + 1 + R.Looks.Length + 3, all.Count);
            var controls = new System.Collections.Generic.HashSet<string>();
            var texts = new System.Collections.Generic.HashSet<string>();
            foreach (var entry in all)
            {
                Assert.True(controls.Add(entry.Key), entry.Key + " is listed twice");
                Assert.True(entry.Value != null && entry.Value.Trim().Length >= 60, entry.Key + " has no help worth the name: \"" + entry.Value + "\"");
                Assert.True(entry.Value.TrimEnd().EndsWith(".") || entry.Value.TrimEnd().EndsWith(")"), entry.Key + ": the help stops in the middle of a sentence");
                Assert.True(texts.Add(entry.Value), entry.Key + " has another control's help word for word");
                Assert.DoesNotContain("  ", entry.Value);
            }
        }

        // What a slider runs from and to and where it starts: the figures of the guide's tables (docs/Yield-Icons.md),
        // written out here. The help builds them from the rules' numbers, so a changed limit shows here first.
        [Theory]
        [InlineData("Up to", "1 to 5", "HAF starts at 5")]
        [InlineData("Icon size", "from 0.15 to 0.7 (the file may hold up to 1)", "HAF starts at 0.42")]
        [InlineData("Spacing", "0.3 to 1.5", "HAF starts at 0.85")]
        [InlineData("Dark rim", "up to 0.08", "HAF starts at 0.02")]
        [InlineData("Stand up", "0 to 1", "HAF starts at 1")]
        [InlineData("Single icon size", "0.3 to 1", "HAF starts at 0.8")]
        [InlineData("Number size", "0.15 to 0.7", "HAF starts at 0.4")]
        public void A_sliders_help_says_what_it_runs_from_and_to_and_where_it_starts(string control, string span, string start)
        {
            string help = YieldIconEditorHelp.All().Find(e => e.Key == control).Value;
            Assert.Contains(span, help);
            Assert.Contains(start, help);
        }

        [Theory]
        [InlineData("iconSize", "The game's own value: 0.076.", "from 0.01 to 0.125", "_IconSize")]
        [InlineData("numberPosition", "The game's own value: 2.27, 0.33.", "from -2 to 5", "_NumberPosition")]
        [InlineData("discColour", "The game's own value: 0.196, 0.196, 0.196, 1.", "each 0 to 1", "_DiscInteriorColor")]
        [InlineData("numberDiscRadius", "The game's own value: -1.", "from -1 to 1", "_NumberDiscRadius")]
        public void A_disc_and_number_rows_help_gives_the_games_own_value_and_the_span(string key, string game, string span, string property)
        {
            var def = R.Looks[R.LookIndex(key)];
            string help = YieldIconEditorHelp.Look(def);
            Assert.StartsWith(def.Hint, help);          // what the row does, in the rules' own words
            Assert.Contains(game, help);
            Assert.Contains(span, help);
            Assert.Contains(property, help);
            Assert.Contains("Unticked = the game's own value", help);
        }

        // all twelve rows, the game's value built here from the table (the four above are written out from the guide)
        [Fact]
        public void Every_disc_and_number_row_has_its_own_words_its_game_value_and_its_property()
        {
            foreach (var def in R.Looks)
            {
                string help = YieldIconEditorHelp.Look(def);
                var game = new System.Collections.Generic.List<string>();
                foreach (float v in def.Bundle) game.Add(R.Text(v));
                Assert.StartsWith(def.Hint, help);
                Assert.Contains("The game's own value: " + string.Join(", ", game) + ".", help);
                Assert.Contains("(" + def.Property + ")", help);
            }
        }

        // The list above is built by hand. This ties it to the window: every help text is used there, and no
        // control is drawn with a bare label or with a help typed in place (the ones that are data are named).
        [Fact]
        public void The_window_uses_every_help_text_and_draws_no_control_without_one()
        {
            string window = File.ReadAllText(Path.Combine(RepoRoot(), "editor", "YieldIconEditorWindow.cs"));
            foreach (var member in typeof(YieldIconEditorHelp).GetMembers(System.Reflection.BindingFlags.Static | System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.DeclaredOnly))
            {
                bool text = member is System.Reflection.PropertyInfo p ? p.PropertyType == typeof(string)
                          : member is System.Reflection.MethodInfo m && m.ReturnType == typeof(string) && !m.IsSpecialName && m.Name != "T";
                if (text) Assert.True(window.Contains("H." + member.Name), "the window does not use the help text " + member.Name);
            }
            // a control drawn with a plain string has no help
            foreach (string bare in new[] { "GUILayout.Button(\"", "ToggleLeft(\"", "Toggle(\"", "IntSlider(\"", "Slider(\"", "TextField(\"", "Foldout(open, title," })
                Assert.False(window.Contains(bare), "a control is drawn with a bare label: " + bare);
            // a help typed in place: GUIContent("label", "help") with both as literals
            Assert.DoesNotMatch(new System.Text.RegularExpressions.Regex("new GUIContent\\(\"[^\"]*\",\\s*\""), window);
        }

        [Fact]
        public void A_yields_help_names_its_two_file_names()
        {
            Assert.Contains("PublicOrder.png", YieldIconEditorHelp.Yield(5));
            Assert.Contains("FIMS_PublicOrder_2_2048.png", YieldIconEditorHelp.Yield(5));
            Assert.Contains("Stability", YieldIconEditorHelp.Yield(5));      // the dialog's name of the yield
            Assert.Contains("PublicOrder.png", YieldIconEditorHelp.Choose(5));
            Assert.Equal("", YieldIconEditorHelp.Yield(7)); Assert.Equal("", YieldIconEditorHelp.Choose(-1)); Assert.Equal("", YieldIconEditorHelp.PreviewYield(7));
            Assert.Equal("", YieldIconEditorHelp.Look(null));
        }

        // ---- the preview's squares in a narrow window ----

        [Theory]
        [InlineData(640f, 6, 92f)]     // room for all at full size
        [InlineData(580f, 6, 92f)]     // exactly: 6 * 92 + 7 * 4
        [InlineData(545f, 6, 86.1666f)] // the window's minimum width less a scroll bar: smaller, and all six
        [InlineData(300f, 6, 45.3333f)]
        [InlineData(300f, 1, 92f)]
        [InlineData(10f, 6, 1f)]       // never nothing, never negative
        public void Every_preview_square_fits_the_row_and_none_is_dropped(float width, int count, float size)
        {
            float got = E.PreviewCellSize(width, count, 92f, 4f);
            Assert.Equal(size, got, 3);
            if (width >= 60f) Assert.True(4f + count * (got + 4f) <= width + 0.001f, $"{count} squares of {got} do not fit {width}");
        }

        [Fact]
        public void A_copy_is_its_own_object_and_the_same_settings()
        {
            var s = new R.Settings { Enabled = true, SheetScale = 2, IconFolder = "mine" };
            s.Look["discColour"] = new[] { 0.1f, 0.2f, 0.3f, 1f };
            s.Clusters.Enabled = true; s.Clusters.Max = 3; s.Clusters.Shader = true; s.Clusters.Stand = 0.25f;
            var copy = E.Copy(s);
            Assert.NotSame(s, copy);
            Assert.True(E.Same(s, copy));
            Assert.Equal(R.ToJson(s), R.ToJson(copy));

            copy.Clusters.Max = 4;
            Assert.False(E.Same(s, copy)); Assert.Equal(3, s.Clusters.Max);
            copy.Clusters.Max = 3;
            copy.Look["discColour"][0] = 0.9f;
            Assert.False(E.Same(s, copy)); Assert.Equal(0.1f, s.Look["discColour"][0]);
            copy.Look["discColour"][0] = 0.1f;
            copy.Look.Remove("discColour");
            Assert.False(E.Same(s, copy));
            Assert.True(E.Same(null, new R.Settings()));
        }

        [Fact]
        public void Same_is_what_the_file_would_hold_not_the_last_digit_of_a_float()
        {
            var a = new R.Settings(); var b = new R.Settings();
            a.Clusters.IconSize = 0.42f; b.Clusters.IconSize = 0.42001f;   // the file holds four decimals
            Assert.True(E.Same(a, b));
            b.Clusters.IconSize = 0.4202f;
            Assert.False(E.Same(a, b));
        }
    }
}
