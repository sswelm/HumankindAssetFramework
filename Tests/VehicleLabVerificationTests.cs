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
}
