using System.Collections.Generic;
using Xunit;

public class VehicleLabVerificationTests
{
    [Theory]
    [InlineData("oars", "recovering oars")]
    [InlineData("rotors", "spinning source bone")]
    [InlineData("flip", "flip mesh-part winding")]
    [InlineData("two-sided", "Two-sided needs mesh parts")]
    [InlineData("wave", "Wave rock")]
    [InlineData("sail", "Fold sail at idle")]
    [InlineData("merge", "merge a second model")]
    [InlineData("flag", "Flag fold")]
    public void A_blocked_generate_has_a_reportable_reason_even_when_wheels_are_marked(string option, string reason)
    {
        // canRig is the common gate's verdict, independent of how many wheel rows Verify subsequently lists.
        string refusal = VehicleLabVerification.GenerateRefusal(true, false, option == "oars", option == "rotors" ? 1 : 0,
            option == "flip" ? 1 : 0, VehicleLabRules.TwoSidedFastPathRefusal(true, option == "two-sided"),
            option == "wave", option == "sail", option == "merge", option == "flag", "out.glb");
        Assert.Contains(reason, refusal);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Output_is_required_for_an_otherwise_valid_generate(bool fast)
    {
        Assert.Contains("Output GLB", VehicleLabVerification.GenerateRefusal(fast, true, false, 0, 0, null, false, false, false, false, ""));
        Assert.Null(VehicleLabVerification.GenerateRefusal(fast, true, false, 0, 0, null, false, false, false, false, "out.glb"));
        Assert.NotNull(VehicleLabVerification.GenerateRefusal(fast, false, false, 0, 0, null, false, false, false, false, "out.glb"));
    }

    [Fact]
    public void A_same_named_source_bone_does_not_inherit_the_mesh_triangle_count()
    {
        var counts = new Dictionary<string, (int tris, int quads)> { ["Wheel"] = (12, 6), ["Rim"] = (8, 4) };
        Assert.Equal(", 20 tris, ~10 quads", VehicleLabVerification.RawMeshCountsSuffix(false, new[] { "Wheel", "Rim" }, counts));
        Assert.Equal("", VehicleLabVerification.RawMeshCountsSuffix(true, new[] { "Wheel" }, counts));
        Assert.Equal("", VehicleLabVerification.RawMeshCountsSuffix(false, new[] { "Wheel", "not probed" }, counts));
    }

    // Two screens side by side, each 1920 x 1080: the Lab's on the right (x 1920..3840), the other on the left (x 0..1920).
    static readonly (float x, float y, float w, float h) LabScreen = (1920f, 0f, 1920f, 1080f);
    static readonly (float x, float y, float w, float h) Lab = (2200f, 100f, 1000f, 800f);   // its centre: 2700, 500

    [Theory]
    [InlineData(1930f, 10f)]      // a corner of the Lab's screen, far from the Lab
    [InlineData(3300f, 850f)]     // beside the Lab
    [InlineData(1700f, 400f)]     // hanging over the edge to the other screen: its centre (1960) is still on the Lab's
    public void A_report_on_the_labs_screen_stays_where_it_was_put(float x, float y)
    {
        var report = (x, y, 520f, 220f);
        Assert.Equal(report, VehicleLabVerification.ReportPlace(Lab, report, LabScreen));
    }

    [Theory]
    [InlineData(200f, 300f)]      // on the screen to the left
    [InlineData(-1900f, 300f)]    // a screen further left, at negative coordinates
    [InlineData(2400f, -900f)]    // on a screen above
    [InlineData(1400f, 400f)]     // over the edge with its centre (1660) on the other screen
    [InlineData(9000f, 9000f)]    // on no screen at all (a screen that was unplugged)
    public void A_report_on_another_screen_is_centred_over_the_lab(float x, float y)
    {
        var place = VehicleLabVerification.ReportPlace(Lab, (x, y, 520f, 220f), LabScreen);
        Assert.Equal((2440f, 390f, 520f, 220f), place);   // 2700 - 520 / 2, 500 - 220 / 2: the size is kept
    }

    [Fact]
    public void The_right_and_bottom_edges_of_a_screen_belong_to_the_next_one()
    {
        // a centre exactly on x = 3840 is on the screen to the right, so the report moves; one unit less and it stays
        Assert.Equal((2440f, 390f, 520f, 220f), VehicleLabVerification.ReportPlace(Lab, (3580f, 100f, 520f, 220f), LabScreen));
        Assert.Equal((3579f, 100f, 520f, 220f), VehicleLabVerification.ReportPlace(Lab, (3579f, 100f, 520f, 220f), LabScreen));
        Assert.Equal((2440f, 390f, 520f, 220f), VehicleLabVerification.ReportPlace(Lab, (2000f, 970f, 520f, 220f), LabScreen));
        // the left and top edges are the screen's own: a centre exactly on x = 1920 or on y = 0 stays
        Assert.Equal((1660f, 100f, 520f, 220f), VehicleLabVerification.ReportPlace(Lab, (1660f, 100f, 520f, 220f), LabScreen));
        Assert.Equal((2000f, -110f, 520f, 220f), VehicleLabVerification.ReportPlace(Lab, (2000f, -110f, 520f, 220f), LabScreen));
    }

    [Fact]
    public void A_moved_report_stays_inside_the_labs_screen()
    {
        // the Lab in the bottom right corner, part of it off the screen: its centre (3700, 1000) is still on it
        var corner = (3400f, 800f, 600f, 400f);
        Assert.Equal((3320f, 860f, 520f, 220f), VehicleLabVerification.ReportPlace(corner, (200f, 300f, 520f, 220f), LabScreen));
        // and in the top left corner
        Assert.Equal((1920f, 0f, 520f, 220f), VehicleLabVerification.ReportPlace((1900f, -50f, 200f, 100f), (200f, 300f, 520f, 220f), LabScreen));
    }

    [Fact]
    public void A_report_larger_than_the_labs_screen_is_shrunk_to_it()
    {
        Assert.Equal((1920f, 0f, 1920f, 1080f), VehicleLabVerification.ReportPlace(Lab, (-2600f, 0f, 2560f, 1440f), LabScreen));
    }

    [Fact]
    public void An_unknown_screen_centres_the_report_over_the_lab()
    {
        // no size = the editor could not name the screen: over the Lab is the one place known to be seen, wherever the report was
        Assert.Equal((2440f, 390f, 520f, 220f), VehicleLabVerification.ReportPlace(Lab, (3300f, 850f, 520f, 220f), (0f, 0f, 0f, 0f)));
        Assert.Equal((2440f, 390f, 520f, 220f), VehicleLabVerification.ReportPlace(Lab, (200f, 300f, 520f, 220f), (0f, 0f, 0f, 0f)));
    }
}
