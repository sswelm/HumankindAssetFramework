// AtlasCellRules.cs - which materials of a baked model share one cell of its atlas. Pure rules (no UnityEngine types),
// compiled by the Unity editor assembly and, Unity-free, by Tests/HumankindAssetFramework.Tests.csproj.
using System;
using System.Collections.Generic;

public static class AtlasCellRules
{
    // ONE ATLAS CELL PER PICTURE (2026-12-18, the Galeoncete: "the wood texture seems to get lost despite baking it at the
    // highest resolution"). The atlas gave every MATERIAL a cell. That galleon has 13 materials over three 8192 px pictures
    // (Blender's Galleon2, Galleon2.001, ... copies), so its 4096 atlas held each picture four or five times at 972 px, a
    // quarter of the sheet empty. Materials whose cell image is the same picture now use one cell: three cells of 2048 px.
    // The bake decides WHICH materials may share (UniversalBaker.PackCells); these rules are the key, the grouping and the
    // file identity. Unity-free, compiled by the test project (AtlasCellRulesTests).
    /// <summary>Per material, the index of the material whose atlas cell it uses: its own, or that of the first material
    /// with the same key. A null key never shares.</summary>
    public static int[] SharedCells(IList<string> keys)
    {
        var owner = new int[keys?.Count ?? 0];
        var first = new Dictionary<string, int>(StringComparer.Ordinal);
        for (int i = 0; i < owner.Length; i++)
        {
            owner[i] = i;
            string key = keys[i];
            if (key == null) continue;
            if (first.TryGetValue(key, out int j)) owner[i] = j; else first[key] = i;
        }
        return owner;
    }

    /// <summary>The key of a material's cell image, equal for two materials exactly when their images are the same
    /// picture: decoded from equal files (`sameFile`, from <see cref="SameFileAs"/>) at one size, with the same repeats
    /// baked in (a tiled material's image is its picture repeated, <see cref="BakerRules.TileRepeats"/>). Null = a cell of its own.</summary>
    public static string CellShareKey(bool ownCell, int sameFile, int width, int height, int repeatsU, int repeatsV) =>
        ownCell || sameFile < 0 || width <= 0 || height <= 0 ? null
        : string.Format(System.Globalization.CultureInfo.InvariantCulture, "{0}|{1}x{2}|{3}x{4}", sameFile, width, height, repeatsU, repeatsV);

    /// <summary>Per file, the index of the first file in the list with the same bytes (its own index when there is none
    /// before it). A null, missing or unreadable file is the same as no other. Byte for byte: two extractions of one
    /// picture are equal files, and a hand-edited copy is not.</summary>
    public static int[] SameFileAs(IList<string> paths)
    {
        int n = paths?.Count ?? 0;
        var same = new int[n];
        var length = new long[n];
        for (int i = 0; i < n; i++)
        {
            same[i] = i; length[i] = -1;
            try { if (!string.IsNullOrEmpty(paths[i]) && System.IO.File.Exists(paths[i])) length[i] = new System.IO.FileInfo(paths[i]).Length; } catch { }
        }
        for (int i = 1; i < n; i++)
        {
            if (length[i] < 0) continue;
            for (int j = 0; j < i; j++)
            {
                // only against the first of each run of equal files, and only when the lengths agree
                if (same[j] != j || length[j] != length[i]) continue;
                if (string.Equals(paths[i], paths[j], StringComparison.Ordinal) || BackupRules.SameBytes(paths[i], paths[j])) { same[i] = j; break; }
            }
        }
        return same;
    }
}
