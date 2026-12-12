using System;
using Xunit;
using R = HumankindAssetFramework.TechLinkRules;

namespace HumankindAssetFramework.Tests
{
    // Where a tech screen link runs (editor/TechLinkRules.cs). The expected points are worked out by hand from the
    // game's code (TechnologyScreen_Links.Link.RebuildCurve) and from the rule's own header, for the game's card of
    // 310 x 116 and its curviness of 40. Y grows downwards, as on the tech screen. The game's own code is run against
    // the same cards by tools/tech_link_game_drill.sh.
    public class TechLinkRulesTests
    {
        const float W = 310f, H = 116f, CURVE = 40f;
        static R.Box Card(float x, float y) => new R.Box(x, y, x + W, y + H);

        // invariant: under a culture with a decimal comma 309.75 would print as "309,75"
        static string Show(R.Route r) =>
            (r.GameOwn ? "game " : "ours ") + (r.Elbow
                ? FormattableString.Invariant($"({r.FromX},{r.FromY}) ({r.BeforeX},{r.BeforeY}) [{r.CornerX},{r.CornerY}] ({r.AfterX},{r.AfterY}) ({r.ToX},{r.ToY})")
                : FormattableString.Invariant($"({r.FromX},{r.FromY}) ({r.ToX},{r.ToY})"));

        static string Plan(R.Box s, R.Box e, float curve = CURVE) => Show(R.Plan(s, e, curve)).Replace(',', ' ').Replace("  ", " ");
        static string P(string s) => s.Replace(',', ' ');

        // ---- the links the game routes itself: returned as the game computes them, and left to the game ----

        [Fact]
        public void Game_case_1_end_lower_one_elbow_from_the_bottom_edge()
            => Assert.Equal(P("game (155,116) (155,318) [155,358] (195,358) (400,358)"), Plan(Card(0, 0), Card(400, 300)));

        [Fact]
        public void Game_case_1_end_higher_one_elbow_from_the_top_edge()
            => Assert.Equal(P("game (155,300) (155,98) [155,58] (195,58) (400,58)"), Plan(Card(0, 300), Card(400, 0)));

        [Fact]
        public void Game_case_2_shared_height_one_level_line()
            => Assert.Equal(P("game (310,83) (400,83)"), Plan(Card(0, 0), Card(400, 50)));

        [Fact]
        public void Cards_that_touch_side_by_side_are_still_the_games()
        {
            Assert.False(R.GameGivesUp(Card(0, 0), Card(310, 300)));
            Assert.Equal(P("game (155,116) (155,318) [155,358] (195,358) (310,358)"), Plan(Card(0, 0), Card(310, 300)));
        }

        [Fact]
        public void Game_case_1_the_radius_is_cut_to_the_room()
        {
            // down 142 (116 -> 258), along 245: the game's FixCurviness leaves 142
            Assert.Equal(P("game (155,116) (155,116) [155,258] (297,258) (400,258)"), Plan(Card(0, 0), Card(400, 200), 500f));
            // a negative curviness is no curve: a square corner
            Assert.Equal(P("game (155,116) (155,358) [155,358] (155,358) (400,358)"), Plan(Card(0, 0), Card(400, 300), -3f));
        }

        [Fact]
        public void Game_case_1_on_a_rectangle_of_negative_width_adds_the_radius_as_the_game_does()
        {
            // A card scaled below zero: xMin 0, xMax -310. The game's code never asks which side the end card is on:
            // the curve leaves the corner at corner.x + radius (found by the review's oracle; the first version
            // read the side off the points and gave -159).
            var start = new R.Box(0, 0, -310, 116);
            var end = new R.Box(-310, -118, 0, -2);
            Assert.False(R.GameGivesUp(start, end));
            Assert.Equal(P("game (-155,0) (-155,-56) [-155,-60] (-151,-60) (-310,-60)"), Plan(start, end, 4f));
        }

        // ---- where the game gives up (the end card does not start right of the start card's END) ----

        [Fact]
        public void Four_columns_apart_and_higher_keeps_the_elbow()
        {
            // the case of the report: 4 columns of 74 = 296 right, so the cards' widths overlap by 14 and the game drew a
            // slanted line from (155,358) to (451,58)
            Assert.True(R.GameGivesUp(Card(0, 300), Card(296, 0)));
            Assert.Equal(P("ours (155,300) (155,98) [155,58] (195,58) (296,58)"), Plan(Card(0, 300), Card(296, 0)));
        }

        [Fact]
        public void Four_columns_apart_and_lower_keeps_the_elbow()
            => Assert.Equal(P("ours (155,116) (155,318) [155,358] (195,358) (296,358)"), Plan(Card(0, 0), Card(296, 300)));

        [Fact]
        public void The_elbow_needs_one_curve_of_room_right_of_the_start_cards_middle()
        {
            // 155 + 40 = 195: the curve ends on the end card's left edge
            Assert.Equal(P("ours (155,116) (155,318) [155,358] (195,358) (195,358)"), Plan(Card(0, 0), Card(195, 300)));
            // one unit less: no room, the cards share 194..310, a vertical line at 252
            Assert.Equal(P("ours (252,116) (252,300)"), Plan(Card(0, 0), Card(194, 300)));
        }

        [Fact]
        public void Two_columns_apart_is_one_vertical_line_at_the_middle_of_the_shared_width()
        {
            Assert.Equal(P("ours (229,300) (229,116)"), Plan(Card(0, 300), Card(148, 0)));   // end higher: top edge to bottom edge
            Assert.Equal(P("ours (229,116) (229,300)"), Plan(Card(0, 0), Card(148, 300)));   // end lower: bottom edge to top edge
        }

        [Fact]
        public void The_same_column_is_a_vertical_line_down_the_middle()
            => Assert.Equal(P("ours (155,116) (155,300)"), Plan(Card(0, 0), Card(0, 300)));

        [Fact]
        public void An_end_card_a_little_to_the_left_is_a_vertical_line_too()
            => Assert.Equal(P("ours (118,116) (118,300)"), Plan(Card(0, 0), Card(-74, 300)));   // shared 0..236

        [Fact]
        public void An_end_card_well_to_the_left_gets_the_mirrored_elbow_into_its_right_edge()
        {
            // its right edge at 110: 45 left of the start's middle, room for the curve
            Assert.Equal(P("ours (155,116) (155,318) [155,358] (115,358) (110,358)"), Plan(Card(0, 0), Card(-200, 300)));
            // entirely left, and higher
            Assert.Equal(P("ours (155,300) (155,98) [155,58] (115,58) (-90,58)"), Plan(Card(0, 300), Card(-400, 0)));
            // its right edge at 116: 39 left of the middle, no room: vertical, shared 0..116
            Assert.Equal(P("ours (58,116) (58,300)"), Plan(Card(0, 0), Card(-194, 300)));
        }

        [Fact]
        public void Shared_height_and_the_end_card_left_is_the_mirrored_level_line()
            => Assert.Equal(P("ours (0,83) (-190,83)"), Plan(Card(0, 0), Card(-500, 50)));

        [Fact]
        public void Overlapping_cards_stay_the_games_centre_to_centre()
        {
            Assert.Equal(P("game (155,58) (255,108)"), Plan(Card(0, 0), Card(100, 50)));
            Assert.Equal(P("game (155,58) (55,108)"), Plan(Card(0, 0), Card(-100, 50)));
            Assert.Equal(P("game (155,58) (155,58)"), Plan(Card(0, 0), Card(0, 0)));
        }

        [Fact]
        public void A_curviness_wider_than_half_a_card_counts_as_half_a_card()
        {
            // one elbow = min(500, 155): the end card's left edge at 296 is 141 from the middle, no room: vertical at 303
            Assert.Equal(P("ours (303,116) (303,200)"), Plan(Card(0, 0), Card(296, 200), 500f));
            // at 310 the game takes it (not our case); at 309.5 the cards still overlap and 154.5 is short of 155
            Assert.Equal(P("ours (309.75,116) (309.75,200)"), Plan(Card(0, 0), Card(309.5f, 200), 500f));
        }

        [Fact]
        public void No_curviness_gives_a_square_corner()
            => Assert.Equal(P("ours (155,116) (155,358) [155,358] (155,358) (296,358)"), Plan(Card(0, 0), Card(296, 300), 0f));

        // ---- what the game ALONE draws (the Tech Tree window's "Vanilla links" view) ----

        static string Alone(R.Box s, R.Box e, float curve = CURVE) => Show(R.GameAlone(s, e, curve)).Replace(',', ' ').Replace("  ", " ");

        [Fact]
        public void The_game_alone_draws_centre_to_centre_wherever_it_gives_up()
        {
            Assert.Equal(P("game (155,358) (451,58)"), Alone(Card(0, 300), Card(296, 0)));     // four columns right: the slanted line of the report
            Assert.Equal(P("game (155,358) (303,58)"), Alone(Card(0, 300), Card(148, 0)));     // two columns right
            Assert.Equal(P("game (155,358) (-245,58)"), Alone(Card(0, 300), Card(-400, 0)));   // left of its prerequisite
            Assert.Equal(P("game (155,58) (255,108)"), Alone(Card(0, 0), Card(100, 50)));      // overlapping cards
        }

        [Fact]
        public void The_game_alone_and_the_plugin_agree_where_the_game_routes_the_link_itself()
        {
            Assert.Equal(P("game (155,300) (155,98) [155,58] (195,58) (400,58)"), Alone(Card(0, 300), Card(400, 0)));
            Assert.Equal(P("game (310,83) (400,83)"), Alone(Card(0, 0), Card(400, 50)));
            Assert.Equal(P("game (155,116) (155,318) [155,358] (195,358) (310,358)"), Alone(Card(0, 0), Card(310, 300)));   // touching: still the game's
        }

        [Fact]
        public void Every_placement_the_game_alone_is_the_plugins_route_or_the_centre_line()
        {
            var s = Card(0, 0);
            int same = 0, slanted = 0;
            for (int column = -8; column <= 8; column++)
                for (int row = -12; row <= 12; row++)
                {
                    var e = Card(column * 74f, row * 22f);
                    var alone = R.GameAlone(s, e, CURVE);
                    string at = $"column {column}, row {row}: {Show(alone)}";
                    Assert.True(alone.GameOwn, at);
                    if (!R.GameGivesUp(s, e)) { Assert.Equal(Show(R.Plan(s, e, CURVE)), Show(alone)); same++; continue; }
                    slanted++;
                    Assert.False(alone.Elbow, at);
                    Assert.True(alone.FromX == 155f && alone.FromY == 58f && alone.ToX == column * 74f + 155f && alone.ToY == row * 22f + 58f, at);
                }
            Assert.True(same > 0 && slanted > 0, $"same {same}, slanted {slanted}");
        }

        // ---- the whole neighbourhood of a card: no slanted line unless the cards overlap ----

        [Fact]
        public void Every_placement_round_a_card_is_level_upright_or_an_elbow_between_the_cards_edges()
        {
            var s = Card(0, 0);
            int ours = 0, game = 0, overlapping = 0;
            for (int column = -8; column <= 8; column++)
                for (int row = -12; row <= 12; row++)
                    foreach (float curve in new[] { 0f, 4f, 40f, 200f })
                    {
                        var e = Card(column * 74f, row * 22f);
                        var r = R.Plan(s, e, curve);
                        string at = $"column {column}, row {row}, curviness {curve}: {Show(r)}";
                        bool overlap = e.XMin < s.XMax && s.XMin < e.XMax && e.YMin <= s.YMax && s.YMin <= e.YMax;
                        Assert.True(r.GameOwn == !R.GameGivesUp(s, e) || overlap, at);
                        if (r.GameOwn) { game++; if (R.GameGivesUp(s, e)) { overlapping++; Assert.True(overlap, at); } continue; }
                        ours++;
                        Assert.False(overlap, at);
                        if (r.Elbow)
                        {
                            Assert.True(r.FromX == r.BeforeX && r.BeforeX == r.CornerX, at);            // straight up or down
                            Assert.True(r.CornerY == r.AfterY && r.AfterY == r.ToY, at);               // then straight along
                            Assert.True(r.FromX == (s.XMin + s.XMax) * 0.5f, at);                      // out of the start card's middle
                            Assert.True(r.FromY == s.YMin || r.FromY == s.YMax, at);                   // from its top or bottom edge
                            Assert.True(Math.Abs(r.FromY - r.ToY) < Math.Abs((r.FromY == s.YMin ? s.YMax : s.YMin) - r.ToY), at);   // the edge that faces the end card
                            Assert.True(r.ToX == e.XMin || r.ToX == e.XMax, at);                       // into a side edge
                            Assert.True(r.ToY == (e.YMin + e.YMax) * 0.5f, at);                        // at its middle
                            Assert.True(Math.Abs(r.AfterX - r.CornerX) <= Math.Abs(r.ToX - r.CornerX), at);   // the curve ends before the card
                            Assert.True(Math.Sign(r.AfterX - r.CornerX) == Math.Sign(r.ToX - r.CornerX) || r.AfterX == r.CornerX, at);
                            Assert.True(Math.Abs(r.BeforeY - r.CornerY) <= Math.Abs(r.FromY - r.CornerY), at);
                            Assert.True(Math.Abs(r.BeforeY - r.CornerY) == Math.Abs(r.AfterX - r.CornerX), at);   // a round corner
                        }
                        else
                        {
                            Assert.True(r.FromX == r.ToX || r.FromY == r.ToY, at);                     // never slanted
                            if (r.FromX == r.ToX)
                            {
                                Assert.True(r.FromX >= Math.Max(s.XMin, e.XMin) && r.FromX <= Math.Min(s.XMax, e.XMax), at);
                                Assert.True((r.FromY == s.YMax && r.ToY == e.YMin) || (r.FromY == s.YMin && r.ToY == e.YMax), at);
                            }
                            else
                            {
                                Assert.True(r.FromX == s.XMin && r.ToX == e.XMax, at);
                                Assert.True(r.FromY >= Math.Max(s.YMin, e.YMin) && r.FromY <= Math.Min(s.YMax, e.YMax), at);
                            }
                        }
                    }
            // every kind was met: a sweep that never reaches a branch proves nothing about it
            Assert.True(ours > 0 && game > 0 && overlapping > 0, $"ours {ours}, game {game}, overlapping {overlapping}");
        }
    }
}
