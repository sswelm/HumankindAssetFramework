using System;
using System.Linq;
using Xunit;
using R = HumankindAssetFramework.TechCardArtRules;

namespace HumankindAssetFramework.Tests
{
    // Where the image of a tech screen card stands (editor/TechCardArtRules.cs) and how the plugin reads the list
    // of offsets (TechCardArtRules.ParseOffsets). The expected numbers are worked out by hand from the game's card prefab
    // (card 310 x 116; the image box 200 x 200, hung on the card's right edge with Offset -90 and on its bottom
    // edge with Offset -24) and from the game's own anchoring, written out below as the game has it
    // (UITransform.ComputeHorizontalAnchoring / ComputeVerticalAnchoring, the branch for one attached edge). The
    // game's own code is run on the same anchors by tools/tech_card_art_game_drill.sh.
    public class TechCardArtRulesTests
    {
        // The game: newPosition.x = (parentWidth - rightAnchor.Margin) * rightAnchor.Percent - Width - rightAnchor.Offset
        static float GameLeft(float anchorOffset) => (310f - 0f) * 1f - 200f - anchorOffset;
        // The game: newPosition.y = (parentHeight - bottomAnchor.Margin) * bottomAnchor.Percent - Height - bottomAnchor.Offset
        static float GameTop(float anchorOffset) => (116f - 0f) * 1f - 200f - anchorOffset;

        static string Box(float cardLeft, float cardTop, float scale, int x, int y)
        {
            R.Box(cardLeft, cardTop, scale, new R.Offset(x, y), out float left, out float top, out float side);
            return FormattableString.Invariant($"{left} {top} {side}");
        }

        [Fact]
        public void The_prefabs_anchors_put_the_box_where_the_rule_has_it()
        {
            Assert.Equal(R.BoxLeft, GameLeft(R.PrefabRightOffset));
            Assert.Equal(R.BoxTop, GameTop(R.PrefabBottomOffset));
        }

        [Fact]
        public void Without_an_offset_the_box_is_the_games()
            => Assert.Equal("200 -60 200", Box(0, 0, 1f, 0, 0));

        [Fact]
        public void X_moves_the_box_to_the_right_and_Y_moves_it_down()
        {
            Assert.Equal("230 -60 200", Box(0, 0, 1f, 30, 0));
            Assert.Equal("160 -60 200", Box(0, 0, 1f, -40, 0));
            Assert.Equal("200 -48 200", Box(0, 0, 1f, 0, 12));
            Assert.Equal("200 -85 200", Box(0, 0, 1f, 0, -25));
        }

        [Fact]
        public void The_box_follows_its_card_and_the_offset_scales_with_the_card()
        {
            // a card at (1000, 500): at the game's size, at half of it and at twice
            Assert.Equal("1160 452 200", Box(1000, 500, 1f, -40, 12));
            Assert.Equal("1080 476 100", Box(1000, 500, 0.5f, -40, 12));
            Assert.Equal("1320 404 400", Box(1000, 500, 2f, -40, 12));
        }

        [Theory]
        [InlineData(0, 0)]
        [InlineData(30, 0)]
        [InlineData(-40, 12)]
        [InlineData(-400, 400)]
        [InlineData(400, -400)]
        public void The_anchors_the_hook_writes_make_the_game_put_the_box_where_the_window_draws_it(int x, int y)
        {
            R.Box(0, 0, 1f, new R.Offset(x, y), out float left, out float top, out _);
            Assert.Equal(left, GameLeft(R.RightAnchorOffset(R.PrefabRightOffset, x)));
            Assert.Equal(top, GameTop(R.BottomAnchorOffset(R.PrefabBottomOffset, y)));
        }

        [Fact]
        public void The_anchor_offsets_are_taken_from_what_the_card_has_not_from_the_prefabs_numbers()
        {
            Assert.Equal(-130f, R.RightAnchorOffset(-100f, 30));
            Assert.Equal(-12f, R.BottomAnchorOffset(0f, 12));
            Assert.Equal(-90f, R.RightAnchorOffset(-90f, 0));   // no offset: exactly what it was
        }

        [Theory]
        [InlineData(0, 0)]
        [InlineData(400, 400)]
        [InlineData(401, 400)]
        [InlineData(-400, -400)]
        [InlineData(-401, -400)]
        [InlineData(4000, 400)]
        [InlineData(int.MinValue, -400)]
        public void An_offset_is_kept_within_the_limit(int typed, int kept)
        {
            Assert.Equal(kept, R.Clamp(typed));
            var both = R.Clamp(new R.Offset(typed, typed));
            Assert.Equal(kept, both.X); Assert.Equal(kept, both.Y);
        }

        // The game shows a card while its own rectangle is within 100 of the screen. The box reaches 90 past the
        // card's right edge (200 + 200 - 310) and starts 200 inside its left edge.
        [Theory]
        [InlineData(0, 0f)]
        [InlineData(10, 0f)]      // 100 past the right edge: gone exactly when the card goes
        [InlineData(11, 1f)]
        [InlineData(60, 50f)]
        [InlineData(209, 199f)]
        [InlineData(210, 200f)]   // the whole box: its left edge is at the screen's edge when the card goes
        [InlineData(211, 200f)]   // never more than the box is wide (the first form said 201, and 390 at the limit)
        [InlineData(400, 200f)]
        [InlineData(-200, 0f)]    // flush with the card's left edge
        [InlineData(-300, 0f)]    // 100 past the left edge
        [InlineData(-301, 1f)]
        [InlineData(-400, 100f)]
        public void How_much_of_the_box_is_on_screen_when_the_game_hides_its_card(int x, float strip)
            => Assert.Equal(strip, R.CutAtScreenEdge(x));

        [Fact]
        public void The_range_that_loses_nothing_is_what_the_strip_says()
        {
            Assert.Equal(-300, R.UncutMinX());
            Assert.Equal(10, R.UncutMaxX());
            for (int x = -R.Limit; x <= R.Limit; x++)
                Assert.Equal(x >= R.UncutMinX() && x <= R.UncutMaxX(), R.CutAtScreenEdge(x) == 0f);
        }

        // The card goes when its right edge is 100 left of the screen's left edge. The box then spans X - 210 to
        // X - 10 from that edge: wholly on screen from X = 210, its left edge X - 210 inside.
        [Theory]
        [InlineData(0, 0f)]
        [InlineData(210, 0f)]
        [InlineData(211, 1f)]
        [InlineData(300, 90f)]
        [InlineData(400, 190f)]
        [InlineData(-400, 0f)]    // to the left the limit stops at a strip of 100: never the whole box
        public void How_far_inside_the_screen_a_box_still_is_that_goes_whole(int x, float inside)
            => Assert.Equal(inside, R.InsideScreenWhenHidden(x));

        // The game opens the card's tooltips at the box's right edge. The box's right edge is 400 + X from the
        // card's left edge and the card is 310 wide.
        [Theory]
        [InlineData(0, false)]
        [InlineData(400, false)]
        [InlineData(-89, false)]
        [InlineData(-90, false)]   // flush with the card's right edge: still the box
        [InlineData(-91, true)]
        [InlineData(-400, true)]
        public void The_tooltip_opens_beside_the_card_once_the_box_no_longer_reaches_past_it(int x, bool besideCard)
            => Assert.Equal(besideCard, R.TooltipBesideCard(R.RightAnchorOffset(R.PrefabRightOffset, x)));

        // ---- the list as the plugin reads it ----

        // The file as the editor writes it (JsonUtility, pretty printed).
        const string AsWritten = "{\n    \"offsets\": [\n        {\n            \"technology\": \"Technology_Era3_ClinkerBoatBuilding\",\n            \"x\": -40,\n            \"y\": 12\n        },\n" +
                                 "        {\n            \"technology\": \"Technology_Era3_01\",\n            \"x\": 0,\n            \"y\": -25\n        }\n    ]\n}";

        static string Show(System.Collections.Generic.Dictionary<string, R.Offset> offsets) =>
            string.Join(" | ", offsets.OrderBy(kv => kv.Key, StringComparer.Ordinal).Select(kv => kv.Key + " " + kv.Value.X + " " + kv.Value.Y + (kv.Value.Scale != 100 ? " " + kv.Value.Scale + "%" : "") + (kv.Value.Mirror ? " mirrored" : "")));

        [Fact]
        public void ParseOffsets_reads_the_file_the_editor_writes()
        {
            var offsets = TechCardArtRules.ParseOffsets(AsWritten, out string problem, out int skipped);
            Assert.Equal("", problem);
            Assert.Equal(0, skipped);
            Assert.Equal("Technology_Era3_01 0 -25 | Technology_Era3_ClinkerBoatBuilding -40 12", Show(offsets));
        }

        [Theory]
        [InlineData("")]
        [InlineData("{}")]
        [InlineData("{\"offsets\":{\"technology\":\"A\",\"x\":1,\"y\":1}}")]
        [InlineData("{\"offsets\":[{\"technology\":\"A\",\"x\":1,\"y\":1}")]
        [InlineData("{\"technologies\":[\"A\"]}")]
        public void ParseOffsets_a_broken_file_is_no_offsets_and_a_problem_never_an_empty_list(string json)
        {
            var offsets = TechCardArtRules.ParseOffsets(json, out string problem, out _);
            Assert.Empty(offsets);
            Assert.NotEqual("", problem);
        }

        [Fact]
        public void ParseOffsets_an_empty_list_is_valid()
        {
            var offsets = TechCardArtRules.ParseOffsets("{\"offsets\":[]}", out string problem, out int skipped);
            Assert.Empty(offsets);
            Assert.Equal("", problem);
            Assert.Equal(0, skipped);
        }

        [Fact]
        public void ParseOffsets_entries_that_are_not_an_offset_are_left_out_and_counted()
        {
            var offsets = TechCardArtRules.ParseOffsets(
                "{\"offsets\":[1, null, \"A\", {\"x\":5,\"y\":5}, {\"technology\":\"  \",\"x\":5,\"y\":5}, {\"technology\":7,\"x\":5,\"y\":5}, " +
                "{\"technology\":\"B\",\"x\":\"5\",\"y\":5}, {\"technology\":\"C\",\"x\":5,\"y\":[5]}, {\"technology\":\" D \",\"x\":5,\"y\":6}]}",
                out string problem, out int skipped);
            Assert.Equal("", problem);
            Assert.Equal(8, skipped);
            Assert.Equal("D 5 6", Show(offsets));
        }

        [Fact]
        public void ParseOffsets_a_missing_number_is_zero_a_fraction_is_cut_off_and_a_far_one_is_limited()
        {
            var offsets = TechCardArtRules.ParseOffsets(
                "{\"offsets\":[{\"technology\":\"A\",\"x\":7}, {\"technology\":\"B\",\"y\":-7,\"x\":null}, {\"technology\":\"C\",\"x\":2.5,\"y\":-2.5}, " +
                "{\"technology\":\"D\",\"x\":4000,\"y\":-1e9}, {\"technology\":\"E\",\"x\":0.9,\"y\":3}, {\"technology\":\"F\",\"x\":10.7,\"y\":-10.7}]}", out string problem, out int skipped);
            Assert.Equal("", problem);
            Assert.Equal(0, skipped);
            // what is behind the point goes, towards zero: the editor's reader does the same (held by the window drill)
            Assert.Equal("A 7 0 | B 0 -7 | C 2 -2 | D 400 -400 | E 0 3 | F 10 -10", Show(offsets));
        }

        // Found by the review's planted defects: each of these wrong versions passed every test.
        [Fact]
        public void ParseOffsets_a_number_far_beyond_a_whole_number_is_limited_before_it_is_made_one()
        {
            // 1e300 does not fit a whole number: cast first and limited after, it is whatever the cast leaves
            var offsets = TechCardArtRules.ParseOffsets("{\"offsets\":[{\"technology\":\"A\",\"x\":1e300,\"y\":-1e300}]}", out string problem, out int skipped);
            Assert.Equal("", problem);
            Assert.Equal(0, skipped);
            Assert.Equal("A 400 -400", Show(offsets));
        }

        [Fact]
        public void ParseOffsets_not_a_number_and_infinity_are_not_offsets()
        {
            var offsets = TechCardArtRules.ParseOffsets(
                "{\"offsets\":[{\"technology\":\"A\",\"x\":NaN,\"y\":1}, {\"technology\":\"B\",\"x\":1,\"y\":Infinity}, {\"technology\":\"C\",\"x\":-Infinity,\"y\":1}, {\"technology\":\"D\",\"x\":1,\"y\":1}]}",
                out string problem, out int skipped);
            Assert.Equal("", problem);
            Assert.Equal(3, skipped);
            Assert.Equal("D 1 1", Show(offsets));
        }

        [Fact]
        public void ParseOffsets_names_that_differ_in_case_are_two_technologies()
        {
            var offsets = TechCardArtRules.ParseOffsets("{\"offsets\":[{\"technology\":\"Technology_a\",\"x\":1,\"y\":1}, {\"technology\":\"Technology_A\",\"x\":2,\"y\":2}]}", out _, out _);
            Assert.Equal("Technology_A 2 2 | Technology_a 1 1", Show(offsets));
            Assert.False(offsets.ContainsKey("TECHNOLOGY_A"));
        }

        // The names the editor writes, the plugin reads, six pages of the docs name and every deployed copy carries.
        [Fact]
        public void The_files_name_and_its_lists_key_are_what_the_docs_and_the_deployed_copies_say()
        {
            Assert.Equal("haf_tech_card_art.json", R.FileName);
            Assert.Equal("offsets", R.ArrayKey);
        }

        // "On by default" is in the docs and in the config text; the section and the key are what a user types.
        [Fact]
        public void The_switch_is_Technologies_TechCardImageOffsets_and_on_by_default()
        {
            string plugin = System.IO.File.ReadAllText(RepoFile("Plugin.cs"));
            Assert.Contains("TechCardImageOffsets = Config.Bind(\"Technologies\", \"TechCardImageOffsets\", true,", plugin);
            Assert.True(TechCardArt.On);   // not bound (no game): the hook treats the switch as on
        }

        static string RepoFile(string rel)
        {
            var dir = new System.IO.DirectoryInfo(AppContext.BaseDirectory);
            while (dir != null && !System.IO.File.Exists(System.IO.Path.Combine(dir.FullName, "HumankindAssetFramework.csproj"))) dir = dir.Parent;
            Assert.True(dir != null, "the repository root (HumankindAssetFramework.csproj) was not found above " + AppContext.BaseDirectory);
            return System.IO.Path.Combine(dir.FullName, rel);
        }

        [Fact]
        public void ParseOffsets_an_offset_that_moves_nothing_is_not_kept_and_a_name_twice_takes_the_later_entry()
        {
            var offsets = TechCardArtRules.ParseOffsets(
                "{\"offsets\":[{\"technology\":\"A\",\"x\":0,\"y\":0}, {\"technology\":\"B\",\"x\":1,\"y\":1}, {\"technology\":\"B\",\"x\":9,\"y\":8}, " +
                "{\"technology\":\"C\",\"x\":1,\"y\":1}, {\"technology\":\"C\",\"x\":0,\"y\":0}]}", out string problem, out int skipped);
            Assert.Equal("", problem);
            Assert.Equal(0, skipped);
            Assert.Equal("B 9 8", Show(offsets));
        }

        // ---- the mirror (2026-12-21) ----

        // The file as the editor writes it since the mirror: every entry has "mirror", true or false.
        [Fact]
        public void ParseOffsets_reads_the_mirror_the_editor_writes_and_a_list_from_before_it_is_unmirrored()
        {
            var offsets = TechCardArtRules.ParseOffsets(
                AsWritten.Replace("\"y\": 12", "\"y\": 12,\n            \"mirror\": true").Replace("\"y\": -25", "\"y\": -25,\n            \"mirror\": false"), out string problem, out int skipped);
            Assert.Equal("", problem);
            Assert.Equal(0, skipped);
            Assert.Equal("Technology_Era3_01 0 -25 | Technology_Era3_ClinkerBoatBuilding -40 12 mirrored", Show(offsets));
            // AsWritten has no "mirror" at all (a list saved before there was one): read as unmirrored, nothing skipped
            Assert.Equal("Technology_Era3_01 0 -25 | Technology_Era3_ClinkerBoatBuilding -40 12", Show(TechCardArtRules.ParseOffsets(AsWritten, out _, out skipped)));
            Assert.Equal(0, skipped);
        }

        [Fact]
        public void ParseOffsets_a_mirror_alone_is_kept_and_an_entry_that_neither_moves_nor_mirrors_is_not()
        {
            var offsets = TechCardArtRules.ParseOffsets(
                ("{'offsets':[{'technology':'A','x':0,'y':0,'mirror':true}, {'technology':'B','x':0,'y':0,'mirror':false}, {'technology':'C','mirror':true}, " +
                "{'technology':'D','x':3,'y':0,'mirror':true}, {'technology':'D','x':0,'y':0,'mirror':false}, {'technology':'E','x':1,'y':1,'mirror':null}]}").Replace('\'', '"'),
                out string problem, out int skipped);
            Assert.Equal("", problem);
            Assert.Equal(0, skipped);
            Assert.Equal("A 0 0 mirrored | C 0 0 mirrored | E 1 1", Show(offsets));   // D: the later entry stands, and moves and mirrors nothing
        }

        [Fact]
        public void ParseOffsets_a_mirror_that_is_not_true_or_false_makes_the_entry_not_an_offset()
        {
            var offsets = TechCardArtRules.ParseOffsets(
                "{'offsets':[{'technology':'A','x':1,'y':1,'mirror':'true'}, {'technology':'B','x':1,'y':1,'mirror':1}, {'technology':'C','x':1,'y':1,'mirror':[true]}, {'technology':'D','x':1,'y':1,'mirror':true}]}".Replace('\'', '"'),
                out string problem, out int skipped);
            Assert.Equal("", problem);
            Assert.Equal(3, skipped);
            Assert.Equal("D 1 1 mirrored", Show(offsets));
        }

        [Fact]
        public void An_entry_is_plain_only_when_it_neither_moves_nor_mirrors_and_the_limit_keeps_the_mirror()
        {
            Assert.True(new R.Offset(0, 0).IsPlain);
            Assert.False(new R.Offset(0, 0, true).IsPlain);
            Assert.False(new R.Offset(1, 0).IsPlain);
            Assert.False(new R.Offset(0, -1).IsPlain);
            var limited = R.Clamp(new R.Offset(4000, -4000, true));
            Assert.True(limited.Same(new R.Offset(400, -400, true)));
            Assert.False(new R.Offset(1, 2, true).Same(new R.Offset(1, 2, false)));
        }

        // The game's own prefabs mirror an image with a texture scale of (-1, 1): the X turned over, the Y kept.
        [Theory]
        [InlineData(1f, false, 1f)]
        [InlineData(1f, true, -1f)]
        [InlineData(1.15f, true, -1.15f)]   // an image the game zooms keeps its zoom
        [InlineData(-1f, true, 1f)]         // one the game already mirrors is shown the other way round
        [InlineData(-1f, false, -1f)]
        public void The_mirror_turns_the_texture_scale_over_from_what_the_game_gave_the_image(float home, bool mirror, float expected)
            => Assert.Equal(expected, R.TextureScaleX(home, mirror));

        // ---- the scale (2026-12-28) ----

        // 150 percent of 200 is 300: 50 more on every side of the game's 200, -60. 50 percent is 100: 50 less.
        [Theory]
        [InlineData(100, 0, 0, "200 -60 200")]
        [InlineData(150, 0, 0, "150 -110 300")]
        [InlineData(50, 0, 0, "250 -10 100")]
        [InlineData(120, -40, 12, "140 -68 240")]
        [InlineData(51, 0, 0, "249 -11 102")]
        public void A_scaled_box_grows_about_its_centre(int scale, int x, int y, string box)
        {
            R.Box(0, 0, 1f, new R.Offset(x, y, false, scale), out float left, out float top, out float side);
            Assert.Equal(box, FormattableString.Invariant($"{left} {top} {side}"));
            Assert.Equal(300f + x, left + side / 2f); Assert.Equal(40f + y, top + side / 2f);   // the centre the game has, moved by the offset
        }

        [Fact]
        public void A_scaled_box_on_a_card_drawn_at_half_size_is_half_of_it()
        {
            R.Box(10, 20, 0.5f, new R.Offset(0, 0, false, 150), out float left, out float top, out float side);
            Assert.Equal("85 -35 150", FormattableString.Invariant($"{left} {top} {side}"));
        }

        [Theory]
        [InlineData(0, 0, 50)]
        [InlineData(0, 0, 150)]
        [InlineData(-40, 12, 73)]
        [InlineData(400, -400, 150)]
        public void The_anchors_and_size_the_hook_writes_make_the_game_put_a_scaled_box_where_the_window_draws_it(int x, int y, int scale)
        {
            R.Box(0, 0, 1f, new R.Offset(x, y, false, scale), out float left, out float top, out float side);
            float growth = R.Growth(200f, scale), size = 200f + 2f * growth;
            Assert.Equal(side, size);
            // the game's anchoring (GameLeft, GameTop above) with the box's new size
            Assert.Equal(left, 310f - size - R.RightAnchorOffset(R.PrefabRightOffset, x, growth));
            Assert.Equal(top, 116f - size - R.BottomAnchorOffset(R.PrefabBottomOffset, y, growth));
        }

        [Theory]
        [InlineData(100, 100)]
        [InlineData(50, 50)]
        [InlineData(49, 50)]
        [InlineData(150, 150)]
        [InlineData(151, 150)]
        [InlineData(0, 50)]
        [InlineData(int.MaxValue, 150)]
        public void A_scale_is_kept_within_50_and_150(int typed, int kept)
        {
            Assert.Equal(kept, R.ClampScale(typed));
            Assert.True(R.Clamp(new R.Offset(4000, 1, true, typed)).Same(new R.Offset(400, 1, true, kept)));
        }

        [Fact]
        public void An_entry_without_a_scale_has_the_games_size_and_a_scale_alone_is_an_entry()
        {
            Assert.Equal(100, default(R.Offset).Scale);
            Assert.True(default(R.Offset).IsPlain);
            Assert.False(new R.Offset(0, 0, false, 101).IsPlain);
            Assert.False(new R.Offset(1, 2, false, 101).Same(new R.Offset(1, 2)));
        }

        [Fact]
        public void ParseOffsets_reads_the_scale_absent_or_null_as_the_games_size_and_limits_a_far_one()
        {
            var offsets = TechCardArtRules.ParseOffsets(
                ("{'offsets':[{'technology':'A','x':0,'y':0,'mirror':false,'scale':120}, {'technology':'B','x':1,'y':1}, {'technology':'C','x':1,'y':1,'scale':null}, " +
                "{'technology':'D','scale':1e300}, {'technology':'E','scale':0}, {'technology':'F','scale':99.9,'mirror':true}, {'technology':'G','x':0,'y':0,'scale':100}, " +
                "{'technology':'H','scale':'120'}, {'technology':'I','x':1,'scale':[120]}, {'technology':'J','x':1,'scale':true}]}").Replace('\'', '"'), out string problem, out int skipped);
            Assert.Equal("", problem);
            Assert.Equal(3, skipped);   // H, I, J: not a number
            Assert.Equal("A 0 0 120% | B 1 1 | C 1 1 | D 0 0 150% | E 0 0 50% | F 0 0 99% mirrored", Show(offsets));   // G changes nothing
        }

        // At 150 percent the box reaches 50 further on each side: 140 past the card's right edge, 150 inside its left one.
        [Theory]
        [InlineData(150, -40, 0f, 0f)]
        [InlineData(150, 0, 40f, 0f)]
        [InlineData(150, -250, 0f, 0f)]
        [InlineData(150, -251, 1f, 0f)]
        [InlineData(150, 260, 300f, 0f)]    // the whole box, 300 wide
        [InlineData(150, 400, 300f, 140f)]
        [InlineData(50, 60, 0f, 0f)]
        [InlineData(50, 61, 1f, 0f)]
        [InlineData(50, 161, 100f, 1f)]     // a box of 100 is wholly on screen sooner
        [InlineData(50, -400, 50f, 0f)]
        public void What_the_game_hides_of_a_scaled_box(int scale, int x, float strip, float inside)
        {
            Assert.Equal(strip, R.CutAtScreenEdge(x, scale));
            Assert.Equal(inside, R.InsideScreenWhenHidden(x, scale));
        }

        [Theory]
        [InlineData(50, -350, 60)]
        [InlineData(100, -300, 10)]
        [InlineData(125, -275, -15)]
        [InlineData(150, -250, -40)]
        public void The_range_that_loses_nothing_follows_the_scale(int scale, int from, int to)
        {
            Assert.Equal(from, R.UncutMinX(scale)); Assert.Equal(to, R.UncutMaxX(scale));
            for (int x = -R.Limit; x <= R.Limit; x++) Assert.Equal(x >= from && x <= to, R.CutAtScreenEdge(x, scale) == 0f);
            Assert.True(R.CutAtLeftEdge(to + 1, scale)); Assert.False(R.CutAtLeftEdge(from - 1, scale));
        }

        [Theory]
        [InlineData(50, -40, false)]
        [InlineData(50, -41, true)]
        [InlineData(150, -140, false)]
        [InlineData(150, -141, true)]
        public void The_tooltip_opens_beside_the_card_once_a_scaled_box_no_longer_reaches_past_it(int scale, int x, bool besideCard)
            => Assert.Equal(besideCard, R.TooltipBesideCard(R.RightAnchorOffset(R.PrefabRightOffset, x, R.Growth(R.BoxSide, scale))));
    }
}
