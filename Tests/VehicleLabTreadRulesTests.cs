using System.Linq;
using Xunit;

namespace HumankindAssetFramework.Tests
{
    // The tread's states as ONE rule each (editor/EditorRules.cs: VehicleLabRules, 2026-12-26, review 9). The Lab window
    // and the argument line each spelled these conditions out; a slip in the window's copy - `tracksStatic && !spinEnabled`
    // for the static test, `treadLinkCount < 0` for the count - passed every test, because only the argument line's copy
    // ran. Every expected value below is written out by hand from the rule's sentence, never computed by the rule.
    public class VehicleLabTreadRulesTests
    {
        // Static = the box ticked OR Spin off. Four rows, three of them static.
        [Theory]
        [InlineData(false, true, false)]   // tracks move, Spin on: the only moving case
        [InlineData(true, true, true)]     // the box alone
        [InlineData(false, false, true)]   // Spin off alone
        [InlineData(true, false, true)]    // both
        public void Tracks_are_static_by_the_box_or_by_spin_switched_off(bool box, bool spin, bool expected)
            => Assert.Equal(expected, VehicleLabRules.TreadsStatic(box, spin));

        // Rigid links run only as tread type 1 on tracks that move: of the eight rows, one.
        [Theory]
        [InlineData(1, false, true, true)]
        [InlineData(1, true, true, false)]
        [InlineData(1, false, false, false)]
        [InlineData(1, true, false, false)]
        [InlineData(0, false, true, false)]   // the conveyor
        [InlineData(0, true, true, false)]
        [InlineData(0, false, false, false)]
        [InlineData(2, false, true, false)]   // a tread type that is not rigid links
        public void Rigid_links_run_only_as_their_tread_type_on_tracks_that_move(int mode, bool box, bool spin, bool expected)
            => Assert.Equal(expected, VehicleLabRules.RigidLinksRun(mode, box, spin));

        // The count is sent above zero only, and only beside rigid links that run.
        [Theory]
        [InlineData(1, 48, false, true, true)]
        [InlineData(1, 1, false, true, true)]     // any count above zero (the tag carries it clamped to 4)
        [InlineData(1, 0, false, true, false)]    // 0 = the measured link: nothing sent
        [InlineData(1, -5, false, true, false)]   // a negative count is no count
        [InlineData(0, 48, false, true, false)]   // the conveyor has no links to count
        [InlineData(1, 48, true, true, false)]    // static by the box
        [InlineData(1, 48, false, false, false)]  // static by Spin off
        public void The_link_count_is_sent_above_zero_and_only_beside_rigid_links_that_run(int mode, int count, bool box, bool spin, bool expected)
            => Assert.Equal(expected, VehicleLabRules.TreadLinksSent(mode, count, box, spin));

        [Theory]
        [InlineData(1, true, false, true, true)]
        [InlineData(1, false, false, true, false)]   // the box unticked
        [InlineData(0, true, false, true, false)]    // the conveyor
        [InlineData(1, true, true, true, false)]     // static by the box
        [InlineData(1, true, false, false, false)]   // static by Spin off
        public void Follow_the_wheels_is_sent_with_its_box_and_only_beside_rigid_links_that_run(int mode, bool follow, bool box, bool spin, bool expected)
            => Assert.Equal(expected, VehicleLabRules.TreadPaceSent(mode, follow, box, spin));

        // The dial applies on static tracks (a tier) and on rigid links (the template link is cut); not on a conveyor
        // that moves, and never on the fast path.
        [Theory]
        [InlineData(false, true, true, 0, true)]     // static by the box, conveyor type: a tier
        [InlineData(false, false, false, 0, true)]   // static by Spin off
        [InlineData(false, false, true, 1, true)]    // rigid links that run
        [InlineData(false, true, true, 1, true)]     // rigid links type on static tracks: still a tier
        [InlineData(false, false, true, 0, false)]   // a conveyor that moves: not applied
        [InlineData(true, true, true, 0, false)]     // the fast path, whatever else
        [InlineData(true, false, true, 1, false)]
        public void The_caterpillar_dial_applies_on_static_tracks_and_on_rigid_links_never_on_the_fast_path(bool fast, bool box, bool spin, int mode, bool expected)
            => Assert.Equal(expected, VehicleLabRules.CaterpillarDialApplies(fast, box, spin, mode));

        // As a TIER the dial counts on static tracks alone: on rigid links the tread step has it. The value is the dial
        // as it is held (0 to 95): 30 stays 30, 120 is 95, -10 is 0.
        [Theory]
        [InlineData(false, true, true, 30f, 30f)]
        [InlineData(false, false, false, 30f, 30f)]   // static by Spin off
        [InlineData(false, false, true, 30f, 0f)]     // tracks that move: no tier, rigid links or not
        [InlineData(true, true, true, 30f, 0f)]       // the fast path
        [InlineData(false, true, true, 120f, 95f)]
        [InlineData(false, true, true, -10f, 0f)]
        public void The_caterpillar_dial_is_a_tier_on_static_tracks_alone_held_to_its_range(bool fast, bool box, bool spin, float pct, float expected)
            => Assert.Equal(expected, VehicleLabRules.CaterpillarTierPercent(fast, box, spin, pct));

        // The argument line asks the same rules: its 17th value (index 16) is the static flag, and the three tags follow
        // them. One recipe, the four states of box and Spin.
        [Theory]
        [InlineData(false, true, "0", true)]
        [InlineData(true, true, "1", false)]
        [InlineData(false, false, "1", false)]
        [InlineData(true, false, "1", false)]
        public void The_argument_line_sends_the_static_flag_and_the_rigid_link_tags_by_the_same_rules(bool box, bool spin, string flag, bool tags)
        {
            var a = new VehicleRigArgs { srcFile = "a.glb", outGlb = "o.glb", previewFbx = "p.fbx", frames = 24, degrees = 360f,
                treadMode = 1, treadLinkCount = 48, treadFollowWheels = true, tracksStatic = box, spinEnabled = spin };
            foreach (var role in VehicleRigArgLine.NamesRoles) a.namesFiles[role] = "n_" + role + ".txt";
            var argv = VehicleRigArgLine.RigArgv(a).Select(x => x.value).ToList();
            Assert.Equal(flag, argv[16]);
            Assert.Equal(tags, argv.Contains("treadmode=links"));
            Assert.Equal(tags, argv.Contains("treadlinks=48"));
            Assert.Equal(tags, argv.Contains("treadpace=wheels"));
        }
    }
}
