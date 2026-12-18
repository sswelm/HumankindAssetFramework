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
