using System;
using System.Linq;
using Xunit;

public class AtlasCellRulesTests
{
    // One atlas cell per picture (2026-12-18, the Galeoncete: 13 materials over three 8192 px pictures, each packed four or
    // five times at 972 px in a 4096 atlas). Materials with the same key use the cell of the first of them.
    [Fact]
    public void Materials_with_the_same_key_use_the_first_ones_cell_and_a_null_key_never_shares()
    {
        Assert.Equal(new[] { 0, 1, 0, 3, 1, 5, 0 }, AtlasCellRules.SharedCells(new[] { "a", "b", "a", null, "b", null, "a" }));
        Assert.Equal(new[] { 0, 1 }, AtlasCellRules.SharedCells(new[] { "A", "a" }));   // a key is compared as written
        Assert.Equal(new[] { 0, 1, 2 }, AtlasCellRules.SharedCells(new string[3]));     // nothing shares: every material its own cell
        Assert.Empty(AtlasCellRules.SharedCells(null));
    }

    // The key is equal only for one picture: equal files, one size, the same repeats baked in. A cell another step reads
    // by itself (a swatch, a shaded, tinted or flag cell) has no key.
    [Fact]
    public void A_cell_key_is_equal_only_for_one_picture_at_one_size_with_the_same_repeats()
    {
        string key = AtlasCellRules.CellShareKey(false, 0, 8192, 4096, 1, 1);
        Assert.NotNull(key);
        Assert.Equal(key, AtlasCellRules.CellShareKey(false, 0, 8192, 4096, 1, 1));
        Assert.NotEqual(key, AtlasCellRules.CellShareKey(false, 3, 8192, 4096, 1, 1));    // another file
        Assert.NotEqual(key, AtlasCellRules.CellShareKey(false, 0, 4096, 8192, 1, 1));    // another size
        Assert.NotEqual(key, AtlasCellRules.CellShareKey(false, 0, 8192, 4096, 3, 1));    // the picture repeated along U
        Assert.NotEqual(key, AtlasCellRules.CellShareKey(false, 0, 8192, 4096, 1, 3));    // ... along V
        Assert.NotEqual(AtlasCellRules.CellShareKey(false, 1, 11, 1, 1, 1), AtlasCellRules.CellShareKey(false, 11, 1, 1, 1, 1));   // the parts do not run together
        Assert.Null(AtlasCellRules.CellShareKey(true, 0, 8192, 4096, 1, 1));              // a cell of its own
        Assert.Null(AtlasCellRules.CellShareKey(false, -1, 8192, 4096, 1, 1));            // no file
        Assert.Null(AtlasCellRules.CellShareKey(false, 0, 0, 4096, 1, 1));                // no image
    }

    // Which files are one picture: equal bytes, named by the first of them. Same length with one byte changed is another
    // picture (a hand-edited copy); a missing file, no file and an unreadable one are the same as nothing.
    [Fact]
    public void Equal_files_are_told_byte_for_byte_and_named_by_the_first()
    {
        string dir = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "haf_samefile_" + Guid.NewGuid().ToString("N"));
        System.IO.Directory.CreateDirectory(dir);
        try
        {
            string P(string f) => System.IO.Path.Combine(dir, f);
            var bytes = new byte[3 * 1024 * 1024 + 17];   // longer than one read
            for (int i = 0; i < bytes.Length; i++) bytes[i] = (byte)(i * 31 + i / 251);
            System.IO.File.WriteAllBytes(P("a.jpg"), bytes);
            System.IO.File.WriteAllBytes(P("b.jpg"), bytes);
            var edited = (byte[])bytes.Clone(); edited[edited.Length - 1] ^= 1;
            System.IO.File.WriteAllBytes(P("edited.jpg"), edited);
            System.IO.File.WriteAllBytes(P("short.jpg"), bytes.Take(100).ToArray());
            System.IO.File.WriteAllBytes(P("c.jpg"), edited);
            var same = AtlasCellRules.SameFileAs(new[] { P("a.jpg"), P("b.jpg"), P("edited.jpg"), P("short.jpg"), P("missing.jpg"), null, P("c.jpg"), P("a.jpg"), P("b.jpg") });
            Assert.Equal(new[] { 0, 0, 2, 3, 4, 5, 2, 0, 0 }, same);
            Assert.Empty(AtlasCellRules.SameFileAs(null));
        }
        finally { System.IO.Directory.Delete(dir, true); }
    }

    // Both atlas paths pack through PackCells, with the cells a later step reads by themselves kept apart.
    [Fact]
    public void Both_atlas_paths_pack_one_cell_per_picture_and_keep_the_cells_read_by_themselves_apart()
    {
        var dir = new System.IO.DirectoryInfo(AppContext.BaseDirectory);
        while (dir != null && !System.IO.File.Exists(System.IO.Path.Combine(dir.FullName, "editor", "UniversalBaker.cs"))) dir = dir.Parent;
        Assert.NotNull(dir);
        string baker = System.IO.File.ReadAllText(System.IO.Path.Combine(dir.FullName, "editor", "UniversalBaker.cs"));
        Assert.Equal(2, System.Text.RegularExpressions.Regex.Matches(baker, @"= PackCells\(").Count);          // the static and the animated path
        Assert.Equal(2, System.Text.RegularExpressions.Regex.Matches(baker, @"\.PackTextures\(").Count);      // and no packing beside PackCells' two
        Assert.Contains("if (cells.Length == n) return atlas.PackTextures(albs, 2, maxDim);", baker);          // nothing to share: the old packing
        Assert.Contains("flatSwatch[i] || (shaded != null && shaded[i]) || tintCells[i] || nationCells[i] ||", baker);   // static: swatch, shaded, tinted, nation flag
        Assert.Contains("(manyMaterials && HasSurfaceMaps(cfg, matList[i]))", baker);                         // ... and a material with surface maps
        Assert.Contains("flatSwatch[i] || (shaded != null && i < shaded.Length && shaded[i])", baker);        // animated: swatch, shaded
        // the bake hands the files over - but not on a rig whose flag or banner is tinted by the texels its faces cover
        Assert.Contains("BuildSharedAtlasAndRemap(fbxGo, orderedAlb, EmpireFlagBake.Asked(fbxGo, cfg.empireFlags) ? null : albedoFiles.ToArray(), name, cfg, animatedShaded, out previewMeshes)", baker);
        string flags = System.IO.File.ReadAllText(System.IO.Path.Combine(dir.FullName, "editor", "EmpireFlagBake.cs"));
        Assert.Contains("internal static bool Asked(GameObject root, bool flags) => flags || HasBannerBone(root);", flags);
        Assert.Contains("if (!flags && !HasBannerBone(root)) return null;", flags);   // Apply's own test: the two say the same
    }
}
