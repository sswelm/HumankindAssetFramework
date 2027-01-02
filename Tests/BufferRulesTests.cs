using System.Collections.Generic;
using HumankindAssetFramework;
using Xunit;

// [Buffers] BufferOverrides (Patches/BufferRules.cs). Until 2026-10-31 the key was a substring: "MeshWithSkeleton"
// enlarged the pawn layer AND the unrelated 'MeshWithSkeleton' layer, and a typo matched nothing, silently.
public class BufferRulesTests
{
    static readonly string[] Layers = { "Visual", "MeshWithSkeleton", "MeshWithSkeletonParticleIndexBuffer", "VisualParticleIndexBuffer" };

    [Fact]
    public void A_key_names_one_layer_exactly()
    {
        var problems = new List<string>();
        var o = BufferRules.Parse("MeshWithSkeleton:verts=+3000000,idx=+3000000,meshes=+1000,maxtris=0", problems);
        Assert.Empty(problems);
        var one = Assert.Single(o);
        Assert.Equal(3_000_000, one.Verts); Assert.Equal(3_000_000, one.Idx); Assert.Equal(1000, one.Meshes); Assert.Equal(0, one.MaxTris);
        Assert.True(BufferRules.Matches(one, "MeshWithSkeleton"));
        Assert.True(BufferRules.Matches(one, "meshwithskeleton"));                         // case does not matter
        Assert.False(BufferRules.Matches(one, "MeshWithSkeletonParticleIndexBuffer"));   // the substring match of before: gone
    }

    [Fact]
    public void A_trailing_star_is_a_prefix()
    {
        var o = BufferRules.Parse("MeshWithSkeleton*:verts=+1", new List<string>());
        Assert.True(o[0].Prefix); Assert.Equal("MeshWithSkeleton*", o[0].Key);
        Assert.True(BufferRules.Matches(o[0], "MeshWithSkeletonParticleIndexBuffer"));
        Assert.True(BufferRules.Matches(o[0], "MeshWithSkeleton"));
        Assert.False(BufferRules.Matches(o[0], "Visual"));
    }

    [Fact]
    public void Problems_are_reported_not_skipped()
    {
        var problems = new List<string>();
        var o = BufferRules.Parse("MeshWithSkeletonParticleIndexBuffer:vert=+5,idx=lots,meshes=+5; nocolon ; :verts=+1; Visual:", problems);
        Assert.Single(o);                                       // the first key survives with its one good field
        Assert.Equal(5, o[0].Meshes); Assert.Equal(0, o[0].Verts);
        Assert.Contains(problems, p => p.Contains("unknown field 'vert'"));
        Assert.Contains(problems, p => p.Contains("'idx=lots' is not <field>=<number>"));
        Assert.Contains(problems, p => p.Contains("'nocolon'"));
        Assert.Contains(problems, p => p.Contains("layer name is empty"));
        Assert.Contains(problems, p => p.Contains("'Visual': nothing to apply"));
        Assert.Equal(5, problems.Count);
    }

    [Fact]
    public void A_key_no_layer_carries_is_named()
    {
        var o = BufferRules.Parse("MeshWithSkeletonParticleIndexBuffer:verts=+1;MeshWithSkelton:verts=+1;Vis*:verts=+1", new List<string>());
        Assert.Equal(new[] { "MeshWithSkelton" }, BufferRules.Unmatched(o, Layers));
        Assert.Empty(BufferRules.Unmatched(o.GetRange(0, 1), Layers));
    }

    [Fact]
    public void Blank_and_untouched_fields_apply_nothing()
    {
        var problems = new List<string>();
        Assert.Empty(BufferRules.Parse("", problems)); Assert.Empty(BufferRules.Parse(null, problems)); Assert.Empty(BufferRules.Parse(" ; ", problems));
        Assert.Empty(problems);
        var o = BufferRules.Parse("Visual:verts=+10", problems)[0];
        Assert.Equal(-1, o.MaxTris); Assert.Equal(0, o.Idx); Assert.Equal(0, o.Meshes);
    }

    [Fact]
    public void The_index_buffer_stops_at_the_24_bit_ceiling()
    {
        Assert.Equal(9_500_000, BufferRules.ClampedIndexSize(6_500_000, 3_000_000, out string note)); Assert.Null(note);
        Assert.Equal(BufferRules.IndexCeiling, BufferRules.ClampedIndexSize(6_500_000, 12_000_000, out note));
        Assert.Contains("24-bit", note);
        Assert.Equal(16_777_216, BufferRules.IndexCeiling);
    }

    [Theory]
    [InlineData("++5")]
    [InlineData("+-5")]
    [InlineData("+ 5")]
    public void Malformed_signs_are_not_silently_applied(string number)
    {
        var problems = new List<string>();
        Assert.Empty(BufferRules.Parse("Visual:verts=" + number, problems));
        Assert.NotEmpty(problems);
    }
    [Fact]
    public void A_negative_triangle_cap_does_not_turn_into_unlimited()
    {
        var problems = new List<string>();
        Assert.Empty(BufferRules.Parse("Visual:maxtris=-1", problems));
        Assert.Contains(problems, p => p.Contains("maxtris must"));
    }
    [Fact]
    public void Size_arithmetic_cannot_wrap_or_destroy_a_buffer()
    {
        Assert.Equal(100, BufferRules.AddedSize(100, int.MaxValue, out string note)); Assert.NotNull(note);
        Assert.Equal(100, BufferRules.AddedSize(100, -100, out note)); Assert.NotNull(note);
        Assert.Equal(50, BufferRules.AddedSize(100, -50, out note)); Assert.Null(note);
        Assert.Equal(100, BufferRules.ClampedIndexSize(100, -100, out note)); Assert.NotNull(note);
    }

    // ---- what the fill warnings advise (2026-12-26): at the index ceiling an override cannot add an index ----
    const string Pawn = "MeshWithSkeletonParticleIndexBuffer";
    const string PackOrDisable =
        "Model Factory: tick \"Pack mesh for the game\" on the heaviest models and bake them again (fewer indices for the same model), or \"Disable in game\" on models the game does not need";

    [Fact]
    public void Below_the_index_ceiling_the_fill_warning_advises_the_override_as_it_did()
    {
        const string asBefore = " Raise Buffers.BufferOverrides (e.g. \"MeshWithSkeletonParticleIndexBuffer:verts=+500000,idx=+1000000,meshes=+500\").";
        Assert.Equal(asBefore, BufferRules.FillRemedy(Pawn, 13_000_000, idxFilling: true, othersFilling: false, loadOnFirstUse: true));
        Assert.Equal(asBefore, BufferRules.FillRemedy(Pawn, 16_777_215, idxFilling: true, othersFilling: true, loadOnFirstUse: true));   // one index below the ceiling
        Assert.Equal(asBefore, BufferRules.FillRemedy(Pawn, 0, idxFilling: false, othersFilling: true, loadOnFirstUse: true));           // a layer with no index buffer of its own
    }

    [Fact]
    public void At_the_index_ceiling_a_full_index_buffer_is_answered_with_the_roster_not_the_override()
    {
        // the user's roster, 2026-12-24: 96% of 16,777,216 indices with the config at its maximum
        string said = BufferRules.FillRemedy(Pawn, 16_777_216, idxFilling: true, othersFilling: false, loadOnFirstUse: true);
        Assert.Equal(" The index buffer is at its ceiling (16,777,216) and BufferOverrides cannot raise it: " + PackOrDisable + ".", said);
        Assert.DoesNotContain("idx=+", said);
    }

    [Fact]
    public void At_the_index_ceiling_the_other_sizes_can_still_be_raised_and_the_example_no_longer_names_idx()
    {
        const string others = " Raise Buffers.BufferOverrides for the other sizes (e.g. \"MeshWithSkeletonParticleIndexBuffer:verts=+500000,meshes=+500\").";
        string ceiling = " The index buffer is at its ceiling (16,777,216) and BufferOverrides cannot raise it: " + PackOrDisable + ".";

        // vertices or the mesh table fill, the indices do not: the override, without the size that is spent
        Assert.Equal(others + " (The index buffer is already at its ceiling of 16,777,216.)",
            BufferRules.FillRemedy(Pawn, 16_777_216, idxFilling: false, othersFilling: true, loadOnFirstUse: true));
        // both fill: both answers
        Assert.Equal(others + ceiling, BufferRules.FillRemedy(Pawn, 16_777_216, idxFilling: true, othersFilling: true, loadOnFirstUse: true));
        // a refused mesh with every cursor still low names neither: both answers, the line carries the numbers
        Assert.Equal(others + ceiling, BufferRules.FillRemedy(Pawn, 16_777_216, idxFilling: false, othersFilling: false, loadOnFirstUse: true));
        // a size past the ceiling cannot exist (ClampedIndexSize), and would be at it all the same
        Assert.True(BufferRules.IndexAtCeiling(16_777_217));
        Assert.False(BufferRules.IndexAtCeiling(16_777_215));
    }

    [Fact]
    public void A_mesh_refused_by_a_full_index_buffer_at_the_ceiling_is_answered_with_the_roster()
    {
        const string asBefore = "Raise [Buffers] BufferOverrides for 'MeshWithSkeletonParticleIndexBuffer' or reduce the roster.";
        Assert.Equal("The index buffer of 'MeshWithSkeletonParticleIndexBuffer' is at its ceiling (16,777,216) and BufferOverrides cannot raise it: " + PackOrDisable + ".",
            BufferRules.DropRemedy(Pawn, indexShort: true, idxMax: 16_777_216, loadOnFirstUse: true));
        Assert.Equal(asBefore, BufferRules.DropRemedy(Pawn, indexShort: true, idxMax: 13_000_000, loadOnFirstUse: true));    // room to grow: the override
        Assert.Equal(asBefore, BufferRules.DropRemedy(Pawn, indexShort: false, idxMax: 16_777_216, loadOnFirstUse: true));   // the vertex buffer or the mesh table was short: those can grow
    }

    // The setting frees more than both boxes (91 % of the indices -> 42 % on one save, 2027-01-01) and the advice did not name it.
    [Fact]
    public void At_the_ceiling_the_advice_names_LoadOnFirstUse_first_while_it_is_off()
    {
        const string both = "is at its ceiling (16,777,216) and BufferOverrides cannot raise it: set [Buffers] LoadOnFirstUse = true in the plugin's config and restart the game " +
                            "(a model then takes room when its unit first appears, not at start), or in the " + PackOrDisable + ".";
        Assert.Equal(" The index buffer " + both, BufferRules.FillRemedy(Pawn, 16_777_216, idxFilling: true, othersFilling: false, loadOnFirstUse: false));
        Assert.EndsWith(both, BufferRules.FillRemedy(Pawn, 16_777_216, idxFilling: true, othersFilling: true, loadOnFirstUse: false));
        Assert.Equal("The index buffer of 'MeshWithSkeletonParticleIndexBuffer' " + both, BufferRules.DropRemedy(Pawn, indexShort: true, idxMax: 16_777_216, loadOnFirstUse: false));
        // below the ceiling an override does it, and no other layer holds the models the setting is about
        Assert.DoesNotContain("LoadOnFirstUse", BufferRules.FillRemedy(Pawn, 13_000_000, idxFilling: true, othersFilling: false, loadOnFirstUse: false));
        Assert.DoesNotContain("LoadOnFirstUse", BufferRules.DropRemedy("Visual", indexShort: true, idxMax: 16_777_216, loadOnFirstUse: false));
    }
}
