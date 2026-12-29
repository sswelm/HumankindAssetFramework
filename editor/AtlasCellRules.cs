// Pure atlas grouping rules, shared with the Unity-free tests.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Security.Cryptography;

public static class AtlasCellRules
{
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

    /// <summary>Cell identity includes dimensions and what is baked into the decoded albedo: the repeats, and the
    /// `window` of the picture a tiled cell holds (AtlasTileRules.WindowKey; null = none).</summary>
    internal static string CellShareKey(bool ownCell, string contentId, int width, int height, int repeatsU, int repeatsV, string window = null) =>
        ownCell || contentId == null || width <= 0 || height <= 0 ? null
        : string.Format(CultureInfo.InvariantCulture, "{0}|{1}x{2}|{3}x{4}", contentId, width, height, repeatsU, repeatsV) + (window != null ? "|" + window : "");

    /// <summary>
    /// Per material, does a later step of the static bake read it by its own atlas cell? A flat swatch (pinned to its
    /// centre), a shaded image, a tinted or a nation flag cell (the flag is told from the body by its cell), and a material
    /// with normal or roughness maps (their atlases are blitted into its rect). Such a material never shares a cell, even
    /// with another of the same picture. A null list means no material of that kind. Probe for surface maps only
    /// when the material could otherwise share a cell.
    /// </summary>
    internal static bool[] OwnCells(int count, bool[] flatSwatch, bool[] shaded, bool[] tintCells, bool[] nationCells, Func<int, bool> hasSurfaceMaps)
    {
        var own = new bool[count];
        for (int i = 0; i < count; i++)
            own[i] = (flatSwatch?[i] ?? false) || (shaded?[i] ?? false) || (tintCells?[i] ?? false) ||
                (nationCells?[i] ?? false) || (hasSurfaceMaps?.Invoke(i) ?? false);
        return own;
    }

    /// <summary>
    /// Per material, the index of the material whose atlas cell it uses (UniversalBaker.PackCells): materials of one
    /// picture (`contentIds`), at one size, with the same repeats and the same `window` of the picture, share the first
    /// one's cell, unless `ownCell` says a later step reads one of them by its own cell.
    /// </summary>
    internal static int[] CellOwners(bool[] ownCell, IReadOnlyList<string> contentIds,
        Func<int, (int width, int height, int repeatsU, int repeatsV)> cellShape, Func<int, string> window = null)
    {
        int n = contentIds.Count;
        var keys = new string[n];
        for (int i = 0; i < n; i++)
        {
            var (width, height, repeatsU, repeatsV) = cellShape(i);
            keys[i] = CellShareKey(ownCell[i], contentIds[i], width, height, repeatsU, repeatsV, window?.Invoke(i));
        }
        return SharedCells(keys);
    }
}
