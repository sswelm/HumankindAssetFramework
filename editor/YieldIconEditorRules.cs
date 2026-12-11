// YieldIconEditorRules.cs (HAF editor) — the pure half of the Yield Icons window (Tools > HAF > Yield Icons).
//
// The window edits the file the plugin reads, haf_yield_icons.json in the game's BepInEx/config, with the plugin's own
// rules: YieldIconRules, YieldClusterRules and YieldIconFile are ONE source, compiled into the plugin and into this
// editor assembly (they live in editor/ because Unity compiles nothing outside a package; the plugin's project links
// them). So what this window reads, holds to its limits and writes is what the game reads, by construction.
//
// Here: which file is each yield's picture, the preview's pixels, and when a file on disk is no longer the one the
// window read. No Unity type and no EditorPrefs: Tests/YieldIconEditorRulesTests.cs drives all of it.

using System;
using System.Collections.Generic;
using System.IO;
using HumankindAssetFramework;
using K = HumankindAssetFramework.YieldClusterRules;
using R = HumankindAssetFramework.YieldIconRules;

internal static class YieldIconEditorRules
{
    /// <summary>The subfolder the game's own icons are exported to (F8 > Yield icons > Export the game's icons).</summary>
    internal const string GameFolder = "game";

    /// <summary>Where a yield's picture comes from, for the window's list and its preview.</summary>
    internal struct Picture
    {
        public string Path;     // the PNG, or null: neither a file of the author's nor an exported one of the game's
        public bool Game;       // Path is the game's own icon, exported: the game draws its own for this yield
    }

    /// <summary>
    /// The seven yields' pictures, in the game's type order (YieldClusterRules.TypeNames). The author's file is found
    /// by the game's own matching (YieldClusterRules.YieldFiles: "Food.png", or the sheet's name of the yield's cell);
    /// a yield without one shows the game's icon when it was exported to the folder's "game" subfolder.
    /// </summary>
    internal static Picture[] Pictures(string folder)
    {
        var found = new Picture[K.Yields];
        var names = new List<string>();
        try
        {
            if (!string.IsNullOrEmpty(folder) && Directory.Exists(folder))
                foreach (var p in Directory.GetFiles(folder, "*.png")) names.Add(Path.GetFileName(p));
        }
        catch (IOException) { }
        catch (UnauthorizedAccessException) { }
        var files = K.YieldFiles(YieldEntries(), names);
        for (int t = 0; t < K.Yields; t++)
        {
            if (files[t] != null) { found[t] = new Picture { Path = Path.Combine(folder, files[t]) }; continue; }
            if (string.IsNullOrEmpty(folder)) continue;
            string own = Path.Combine(Path.Combine(folder, GameFolder), K.TypeNames[t] + ".png");
            if (File.Exists(own)) found[t] = new Picture { Path = own, Game = true };
        }
        return found;
    }

    // The game's sheet table is not here to ask. The seven yields' cells are known by name, and a file name is matched
    // against names only, so entries without a rectangle give the game's answer for a yield's file.
    internal static List<R.Entry> YieldEntries()
    {
        var entries = new List<R.Entry>();
        foreach (var c in R.Cells) entries.Add(new R.Entry { ShortPath = c.SheetName });
        return entries;
    }

    /// <summary>The label of a yield (the dialog's "Stability" for PublicOrder), by the game's type index.</summary>
    internal static string Label(int type)
    {
        if (type < 0 || type >= K.Yields) return "";
        foreach (var c in R.Cells) if (c.File == K.TypeNames[type]) return c.Label;
        return K.TypeNames[type];
    }

    /// <summary>
    /// What the window says of a picture: its size, and what the game will do with a size it was not painted for.
    /// </summary>
    internal static string PictureNote(int width, int height)
    {
        if (width <= 0 || height <= 0) return "not a picture Unity can read";
        string size = width + "x" + height;
        if (width != height) return size + ": not square, the game squeezes it into a square";
        if (width < 128) return size + ": smaller than the game's 128 px cell, its pixels show as squares";
        return size;
    }

    // ---- the preview ----

    /// <summary>One cell of the cluster sheet as a picture of its own, CellPx square, rows from the bottom. Null when the sheet is not one.</summary>
    internal static byte[] CellPixels(byte[] sheet, int cell)
    {
        if (sheet == null || cell < 0 || cell > K.DigitCell) return null;
        K.CellOrigin(cell, out int x, out int y);
        return R.Crop(sheet, K.SheetPx, K.SheetPx, x, y, K.CellPx, K.CellPx);
    }

    /// <summary>
    /// Writes an amount over a cell the way HAF's shader writes it (shaders/HafYieldIcons.hlsl): the number's middle,
    /// a digit's height and the step from digit to digit are YieldClusterRules.NumberPlace, and every digit's picture
    /// is as wide as its box, wider than the step, so neighbours' rims run into one another. The shader samples the
    /// digits from the sheet; here they are scaled by area, so an edge can differ by a pixel's shade. 1 to 899: the
    /// amounts the shader writes. False when nothing was written.
    /// </summary>
    internal static bool WriteNumber(byte[] cell, int amount, K.Settings s)
    {
        if (cell == null || s == null || cell.Length < K.CellPx * K.CellPx * 4 || amount < 1 || amount >= K.Mark) return false;
        K.NumberPlace(s, out float nx, out float ny, out float height, out float advance);
        int digits = amount >= 100 ? 3 : amount >= 10 ? 2 : 1;
        double h = height * (double)K.CellPx, step = h * advance, boxW = h * K.DigitBoxAspect;
        int ph = Math.Max(1, (int)Math.Round(h)), pw = Math.Max(1, (int)Math.Round(boxW));
        double left = nx * (double)K.CellPx - step * digits / 2.0, bottom = ny * (double)K.CellPx - h / 2.0;
        for (int i = 0; i < digits; i++)
        {
            int power = i + 1 == digits ? 1 : i + 2 == digits ? 10 : 100;
            var picture = R.Resample(K.DigitPixels(amount / power % 10), K.DigitBoxW, K.DigitBoxH, pw, ph);
            if (picture == null) return false;
            double middle = left + step * (i + 0.5);
            K.Over(cell, K.CellPx, K.CellPx, picture, pw, ph, (int)Math.Round(middle - pw / 2.0), (int)Math.Round(bottom));
        }
        return true;
    }

    /// <summary>
    /// The preview of one yield: the clusters of 1 to "Up to" and, with HAF's shader, the one large icon with
    /// <paramref name="amount"/> written over it, each CellPx square. Cut from <paramref name="sheet"/>, which is
    /// YieldClusterRules.PaintSheet's: the pixels the game puts on its own sheet for these settings and pictures.
    /// </summary>
    internal static List<byte[]> PreviewCells(byte[] sheet, int type, K.Settings s, int amount)
    {
        var cells = new List<byte[]>();
        if (sheet == null || s == null || type < 0 || type >= K.Yields) return cells;
        int max = s.Max < 1 ? 1 : s.Max > K.MaxCount ? K.MaxCount : s.Max;
        for (int n = 1; n <= max; n++) cells.Add(CellPixels(sheet, K.Cell(type, n)));
        if (s.Shader)
        {
            var big = CellPixels(sheet, K.BigCell(type));
            if (big != null) WriteNumber(big, PreviewAmount(amount, max), s);
            cells.Add(big);
        }
        return cells;
    }

    /// <summary>An amount the large icon can show: above "Up to" (a smaller one is a cluster) and under the mark.</summary>
    internal static int PreviewAmount(int amount, int max) => amount <= max ? max + 1 : amount >= K.Mark ? K.Mark - 1 : amount;

    // ---- the file on disk ----

    // The file's version is the game's rule too (its dialog keeps a file the editor saved in between): YieldIconFile.
    internal const string NoFile = YieldIconFile.NoFile;
    internal static string Version(string path) => YieldIconFile.Version(path);

    // The target's identity matters too: changing Model Factory's config folder must not silently redirect edits
    // to another file just because its bytes match (or neither folder has a settings file yet).
    internal static bool SamePath(string a, string b)
    {
        if (string.IsNullOrEmpty(a) || string.IsNullOrEmpty(b)) return a == b;
        return string.Equals(Path.GetFullPath(a), Path.GetFullPath(b),
            Path.DirectorySeparatorChar == '\\' ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal);
    }

    /// <summary>
    /// The width of one preview square so that <paramref name="count"/> of them, <paramref name="gap"/> apart and
    /// from the edges, fit in a row of this width: never wider than <paramref name="most"/>, and never dropped. A
    /// narrow window shows smaller squares; the last one is the single icon with its number.
    /// </summary>
    internal static float PreviewCellSize(float rowWidth, int count, float most, float gap)
    {
        if (count < 1) return most;
        float fit = (rowWidth - gap) / count - gap;
        return fit >= most ? most : fit < 1f ? 1f : fit;
    }

    /// <summary>The settings as their own object: what was loaded stays what was loaded while the window's copy is edited.</summary>
    internal static R.Settings Copy(R.Settings s) => R.Parse(R.ToJson(s ?? new R.Settings()), null);

    /// <summary>Two settings the file would hold as the same text.</summary>
    internal static bool Same(R.Settings a, R.Settings b) => string.Equals(R.ToJson(a ?? new R.Settings()), R.ToJson(b ?? new R.Settings()), StringComparison.Ordinal);

    /// <summary>
    /// The "iconFolder" setting for a folder picked in a dialog: relative when it lies inside the game's config folder
    /// (the file then moves with the game), blank for the default folder, else the folder as picked.
    /// </summary>
    internal static string FolderSetting(string configDir, string picked)
    {
        if (string.IsNullOrEmpty(picked)) return "";
        try
        {
            string full = FolderPath(picked);
            if (string.IsNullOrEmpty(configDir)) return full;
            string root = FolderPath(configDir);
            if (string.Equals(full, Path.Combine(root, R.DefaultIconFolder), StringComparison.OrdinalIgnoreCase)) return "";
            string prefix = root.EndsWith(Path.DirectorySeparatorChar.ToString(), StringComparison.Ordinal) ? root : root + Path.DirectorySeparatorChar;
            if (full.StartsWith(prefix, StringComparison.OrdinalIgnoreCase)) return full.Substring(prefix.Length);
            return full;
        }
        catch (Exception ex) when (ex is ArgumentException || ex is NotSupportedException || ex is PathTooLongException) { return picked; }
    }

    static string FolderPath(string path)
    {
        string full = Path.GetFullPath(path);
        // A root's separator belongs to the path: C: is relative to that drive's working directory, and / is not "".
        string root = Path.GetPathRoot(full);
        return full.Length == root.Length ? full : full.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
    }
}
