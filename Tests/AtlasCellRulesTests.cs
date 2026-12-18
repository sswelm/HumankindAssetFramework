using Xunit;

public class AtlasCellRulesTests
{
    [Fact]
    public void Atlas_sizes_double_from_256_to_8192_and_the_factory_offers_exactly_these()
    {
        Assert.Equal(new[] { 256, 512, 1024, 2048, 4096, 8192 }, AtlasCellRules.AtlasSizes);
        // The Factory's popup and nothing else decides what a model can ask for: it must read this list, values and labels.
        string window = System.IO.File.ReadAllText(System.IO.Path.Combine(RepoRoot(), "editor", "ModelFactoryWindow.cs"));
        Assert.Contains("AtlasCellRules.AtlasSizes.Select(s => new GUIContent(s.ToString())).ToArray(), AtlasCellRules.AtlasSizes);", window);
        Assert.DoesNotContain("new GUIContent(\"4096\")", window);
    }

    static string RepoRoot()
    {
        var dir = new System.IO.DirectoryInfo(System.AppContext.BaseDirectory);
        while (dir != null && !System.IO.File.Exists(System.IO.Path.Combine(dir.FullName, "editor", "AtlasCellRules.cs"))) dir = dir.Parent;
        Assert.NotNull(dir);
        return dir.FullName;
    }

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
