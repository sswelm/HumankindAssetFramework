using Xunit;

public class AtlasCellRulesTests
{
    [Fact]
    public void Materials_with_the_same_key_share_the_first_materials_cell()
    {
        Assert.Equal(new[] { 0, 1, 0, 3, 1, 5, 0 }, AtlasCellRules.SharedCells(new[] { "a", "b", "a", null, "b", null, "a" }));
        Assert.Equal(new[] { 0, 1 }, AtlasCellRules.SharedCells(new[] { "A", "a" }));
    }

    [Fact]
    public void Cell_key_includes_albedo_identity_size_and_repeats()
    {
        string key = AtlasCellRules.CellShareKey(false, "a", 8192, 4096, 1, 1);
        Assert.NotNull(key);
        Assert.Equal(key, AtlasCellRules.CellShareKey(false, "a", 8192, 4096, 1, 1));
        Assert.NotEqual(key, AtlasCellRules.CellShareKey(false, "b", 8192, 4096, 1, 1));
        Assert.NotEqual(key, AtlasCellRules.CellShareKey(false, "a", 4096, 8192, 1, 1));
        Assert.NotEqual(key, AtlasCellRules.CellShareKey(false, "a", 8192, 4096, 3, 1));
        Assert.NotEqual(key, AtlasCellRules.CellShareKey(false, "a", 8192, 4096, 1, 3));
        Assert.Null(AtlasCellRules.CellShareKey(true, "a", 8192, 4096, 1, 1));
        Assert.Null(AtlasCellRules.CellShareKey(false, null, 8192, 4096, 1, 1));
        Assert.Null(AtlasCellRules.CellShareKey(false, "a", 0, 4096, 1, 1));
    }

    [Fact]
    public void A_material_a_later_step_reads_by_its_cell_never_shares_it()
    {
        var ids = new[] { "sail", "sail", "sail", "hull" };
        var standard = (64, 64, 1, 1);
        Assert.Equal(new[] { 0, 0, 0, 3 }, AtlasCellRules.CellOwners(new bool[4], ids, _ => standard));
        // the second sail picture is the flag: tinted in the owner's colour, so a cell of its own
        var own = AtlasCellRules.OwnCells(4, null, null, new[] { false, true, false, false }, null, null);
        Assert.Equal(new[] { 0, 1, 0, 3 }, AtlasCellRules.CellOwners(own, ids, _ => standard));
        // the same picture repeated three times down, or across: another cell
        Assert.Equal(new[] { 0, 0, 2, 3 }, AtlasCellRules.CellOwners(new bool[4], ids, i => i == 2 ? (64, 64, 1, 3) : standard));
        Assert.Equal(new[] { 0, 0, 2, 3 }, AtlasCellRules.CellOwners(new bool[4], ids, i => i == 2 ? (64, 64, 3, 1) : standard));
        // the same picture decoded at another height (or width): another cell
        Assert.Equal(new[] { 0, 0, 2, 3 }, AtlasCellRules.CellOwners(new bool[4], ids, i => i == 2 ? (64, 32, 1, 1) : standard));
        Assert.Equal(new[] { 0, 0, 2, 3 }, AtlasCellRules.CellOwners(new bool[4], ids, i => i == 2 ? (32, 64, 1, 1) : standard));
    }

    [Fact]
    public void Each_reason_for_a_cell_of_its_own_counts_on_its_own()
    {
        var expected = new[] { true, false, true, false, true };
        for (int reason = 0; reason < 4; reason++)
        {
            var lists = new bool[4][];
            lists[reason] = expected;
            var own = AtlasCellRules.OwnCells(5, lists[0], lists[1], lists[2], lists[3], i =>
            {
                Assert.False(expected[i]);  // already isolated, so the bake can skip probing the disk
                return false;
            });
            Assert.Equal(expected, own);
        }
        Assert.Equal(expected, AtlasCellRules.OwnCells(5, null, null, null, null, i => expected[i]));
        Assert.Equal(new bool[3], AtlasCellRules.OwnCells(3, null, null, null, null, null));
    }

    [Fact]
    public void Albedo_identity_uses_all_decoded_input_bytes_and_the_decoder()
    {
        var bytes = new byte[3 * 1024 * 1024 + 17];
        bytes[0] = 1;
        var copy = (byte[])bytes.Clone();
        string original = AtlasCellRules.AlbedoContentId(bytes, tga: false);
        Assert.Equal(original, AtlasCellRules.AlbedoContentId(copy, tga: false));
        Assert.NotEqual(original, AtlasCellRules.AlbedoContentId(copy, tga: true));
        copy[copy.Length - 1] = 1;
        Assert.NotEqual(original, AtlasCellRules.AlbedoContentId(copy, tga: false));
    }
}
