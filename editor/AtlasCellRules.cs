// Pure atlas grouping rules, shared with the Unity-free tests.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Security.Cryptography;

public static class AtlasCellRules
{
    /// <summary>The Model Factory's Atlas size choices: the longest side of the baked atlas, in pixels.</summary>
    public static readonly int[] AtlasSizes = { 256, 512, 1024, 2048, 4096, 8192 };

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

    /// <summary>Identifies the bytes passed to the decoder and the decoder used for them.</summary>
    internal static string AlbedoContentId(byte[] bytes, bool tga)
    {
        using (var sha = SHA256.Create())
            return (tga ? "tga:" : "image:") + Convert.ToBase64String(sha.ComputeHash(bytes));
    }

    /// <summary>Cell identity includes dimensions and the repeats baked into the decoded albedo.</summary>
    internal static string CellShareKey(bool ownCell, string contentId, int width, int height, int repeatsU, int repeatsV) =>
        ownCell || contentId == null || width <= 0 || height <= 0 ? null
        : string.Format(CultureInfo.InvariantCulture, "{0}|{1}x{2}|{3}x{4}", contentId, width, height, repeatsU, repeatsV);
}
