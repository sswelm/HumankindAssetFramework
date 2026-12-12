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

    // ---- "of vanilla": a value beside the game's own, where the game has one ----

    /// <summary>A cell of the game's own sheet, as a share of the sheet: 128 px of 1024 (YieldIconRules' header).</summary>
    internal const float GameCellShare = 128f / R.FullSheetSize;

    /// <summary>
    /// The game's own icon picture at its largest, as a share of the square a cluster is drawn in. Both are the
    /// same quad: the kernel's largest size, which a cluster's slot always gets (YieldClusterRules.Mark). The game's
    /// icon pass draws its cell in a window "_IconSize" wide where the cell is GameCellShare wide, so the picture
    /// takes _IconSize / GameCellShare of the quad (0.076 / 0.125 = 0.61; in the guide's units 0.97 of 1.6). A
    /// cluster's cell fills the quad (YieldClusterRules.IconSizeLook), so a cluster icon of share s is s of it.
    /// The game's value is the one read from its files (the look table's), not one the author has set.
    /// </summary>
    internal static float GameIconShare()
    {
        int i = R.LookIndex("iconSize");
        return i < 0 ? 0f : R.Looks[i].Bundle[0] / GameCellShare;
    }

    /// <summary>
    /// "118 % of vanilla": a value against the game's own, to the whole per cent. Blank when the game has no
    /// such value to compare with (none, zero, or a "the game decides" value below zero).
    /// </summary>
    internal static string Percent(float value, float vanilla)
    {
        string number = PercentNumber(value, vanilla);
        return number.Length == 0 ? "" : number + " % of vanilla";
    }

    static string PercentNumber(float value, float vanilla)
    {
        if (float.IsNaN(value) || float.IsInfinity(value) || float.IsNaN(vanilla) || float.IsInfinity(vanilla) || vanilla <= 0f) return "";
        double rounded = Math.Round(value / (double)vanilla * 100.0);
        if (rounded == 0) rounded = 0;   // a small negative rounds to minus zero, which Unity's runtime may print as "-0"
        return rounded.ToString(System.Globalization.CultureInfo.InvariantCulture);
    }

    /// <summary>
    /// The game's own icon for an amount, as a share of the square a cluster is drawn in: its picture's share of
    /// its quad (<see cref="GameIconShare()"/>) times that quad's size for the amount (the kernel's rule).
    /// </summary>
    internal static float GameIconShare(int amount) => (float)(GameIconShare() * K.SizeShare(amount));

    /// <summary>
    /// "71 to 135 % of vanilla": one cluster icon's width against the game's own icon FOR THE SAME AMOUNT. A
    /// cluster stands where the game would draw one icon for an amount of 1 to "Up to", and the game draws that
    /// icon larger for a larger amount, so one icon size is a span: the first figure against the game's icon for
    /// "Up to", the second against its icon for an amount of 1. One figure when "Up to" is 1. The width is the
    /// one actually stamped into the sheet, rounded to whole pixels, as for the single icon.
    /// </summary>
    internal static string ClusterPercent(K.Settings s)
    {
        if (s == null) return "";
        int max = s.Max < 1 ? 1 : s.Max > K.MaxCount ? K.MaxCount : s.Max;
        K.StampSizes(s, K.CellPx, out int iconPx, out int _);
        float share = iconPx / (float)K.CellPx;
        string low = PercentNumber(share, GameIconShare(max)), high = PercentNumber(share, GameIconShare(1));
        if (low.Length == 0 || high.Length == 0) return "";
        return (low == high ? low : low + " to " + high) + " % of vanilla";
    }

    /// <summary>
    /// The single icon's width against the game's own icon for the same amount. Both are drawn in a quad the
    /// kernel sizes by the amount (the single icon's slot keeps its amount), so the ratio is the same for every
    /// amount: the icon's share of its square over the game's. The icon as it is painted: it gives way to the rim
    /// (YieldClusterRules.BigStampSizes), so the figure stops rising where the icon does.
    /// </summary>
    internal static string SinglePercent(K.Settings s)
    {
        if (s == null) return "";
        K.BigStampSizes(s, K.CellPx, out int iconPx, out int _);
        return Percent(iconPx / (float)K.CellPx, GameIconShare());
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

/// <summary>
/// The mouse-over help of the Yield Icons window: for every setting what it does, what it runs from and to, where
/// it starts (HAF's own value, or the game's where the game has one), and what to expect. Here and not in the
/// window so that the tests can ask whether every setting has one; ranges and starting values are written from the
/// rules' own numbers, never typed a second time.
/// </summary>
internal static class YieldIconEditorHelp
{
    static string T(float v) => R.Text(v);
    static readonly K.Settings Fresh = new K.Settings();

    internal static string Restyle =>
        "The master switch. Ticked: your pictures, the clusters, HAF's shader and the values under Disc and number are applied in the game. " +
        "Unticked: Humankind's own display, exactly. Nothing of HAF stays on the game's materials then, whatever the other settings say; " +
        "the settings and the pictures are kept for when you tick it again.";

    internal static string PicturesPart =>
        "Which picture each yield is drawn with. A PNG in the icon folder takes the place of the game's own glyph for that yield, " +
        "on the game's icons and in the clusters alike. A yield without a file keeps the game's icon.";

    internal static string IconFolder =>
        "The folder the PNG files are read from. Blank = the folder " + R.DefaultIconFolder + " in the game's BepInEx/config. " +
        "A relative path is taken from that config folder, so it moves with the game; a full path is used as it is. " +
        "A folder that does not exist means: no pictures of yours, the game's own icons. The line below shows the folder in use.";

    internal static string Browse =>
        "Pick the icon folder in a dialog. A folder inside the game's config folder is stored as a relative path.";

    internal static string Show =>
        "Opens the icon folder in the file explorer. The folder is made when it does not exist yet (never the game's config folder itself).";

    internal static string FolderInUse(string folder) =>
        folder + "\n\nThe icon folder in use. One PNG per yield, square, 128 px or larger, transparent round the picture. A yield without a file keeps the game's icon.";

    internal static string Yield(int type)
    {
        if (type < 0 || type >= K.Yields) return "";
        string name = K.TypeNames[type], cell = K.SheetName(type) ?? "";
        return "The picture " + YieldIconEditorRules.Label(type) + " is drawn with. File name: " + name + ".png (or the game's own name of the cell, " + cell + ".png). " +
               "Square, 128 px or larger, transparent round the picture; another shape is squeezed into a square. " +
               "Without a file the game's own icon is used. It shows here once the game's icons were exported (F8 > Yield icons > Export the game's icons).";
    }

    internal static string Choose(int type) =>
        type < 0 || type >= K.Yields ? "" :
        "Pick a PNG for " + YieldIconEditorRules.Label(type) + ". It is copied into the icon folder as " + K.TypeNames[type] + ".png, at once: " +
        "the pictures are files of their own, not part of Save. A file that is already there is asked about first. " +
        "In a running game press Read the files again in F8 > Yield icons.";

    internal static string ReadAgain =>
        "Reads the icon folder again, after a PNG was changed, added or removed outside this window. It refreshes this window's list and preview only: " +
        "the game reads the folder at launch, or at Read the files again in its own dialog.";

    internal static string Detail =>
        "The size of the sheet HAF makes for the game's own icons (the ones with a disc and a number). 1x = 128 px a cell, the game's own size. " +
        "2x = 256 px a cell: sharper only with the camera close to the ground, only for pictures of yours of 256 px or larger (the game's own glyphs are merely scaled up), " +
        "and four times the texture memory. HAF makes that sheet only when at least one picture of yours is in use: without one this setting does nothing. " +
        "The clusters are not affected: their sheet is always " + K.CellPx + " px a cell.";

    internal static string ClustersPart =>
        "A small amount drawn the Civilization way: 3 food as three food icons and no number. Everything in this part is HAF's own. " +
        "Humankind has nothing like it, so there is no game value to go back to here: Defaults puts HAF's starting values back.";

    internal static string ClusterBox =>
        "Three food = three food icons, without a number. An amount above \"Up to\" keeps one icon with its number, and so does a loss (a negative amount). " +
        "Unticked: every amount keeps the game's one icon with its number. Works only while the restyle box at the top is ticked.";

    internal static string UpTo =>
        "The largest amount drawn as that many icons; an amount above it keeps one icon with its number. 1 to " + K.MaxCount + "; HAF starts at " + Fresh.Max + ". " +
        K.MaxCount + " is the most: six icons in one place are too small to count.";

    internal static string IconSize =>
        "Width of ONE icon of a cluster, as a share of the square the cluster is drawn in. That square is the same on every tile, whatever the amount. " +
        "The slider runs from " + T(K.MinIconSize) + " to " + T(K.SliderMaxIconSize) + " (the file may hold up to " + T(K.MaxIconSize) + "); HAF starts at " + T(Fresh.IconSize) + ". " +
        "Icons too large for the square are drawn closer together. The percentage beside it is the width against the game's own icon for the same amount.";

    internal static string Spacing =>
        "Distance between the middles of two neighbouring icons, in icon widths. 1 = they touch, under 1 they overlap, above 1 there is a gap. " +
        T(K.MinSpread) + " to " + T(K.MaxSpread) + "; HAF starts at " + T(Fresh.Spread) + ". Icons that would leave the square are drawn closer together than asked.";

    internal static string DarkRim =>
        "A dark line round each icon's shape, as a share of the square. It stands in for the game's disc, which a cluster does not have, so an icon still reads on snow or sand. " +
        "0 = none, up to " + T(K.MaxOutline) + "; HAF starts at " + T(Fresh.Outline) + ". Look at it on the Snow ground in the preview.";

    internal static string ShaderBox =>
        "HAF's shader takes the place of the game's on these icons. They can stand up and face the camera, their soft edges are not darkened, and an amount above \"Up to\" " +
        "is drawn in the same style: one large icon with the number written over it. Losses and the district placement preview stay the game's. Needs Direct3D 11. " +
        "Unticked: the game's shader draws the clusters, flat on the ground, and a larger amount keeps the game's icon, disc and number.";

    internal static string StandUp =>
        "0 = the icons lie on the ground exactly as the game lays them, fixed to the map. Above 0 they turn to the camera, however the map is turned: " +
        "leaning back at first, standing and facing you at 1. 0 to 1; HAF starts at " + T(Fresh.Stand) + ". Not shown in the preview: it shows each icon face on.";

    internal static string SingleIconSize =>
        "Width of the one icon drawn for an amount above \"Up to\", as a share of its square. Like the game's own icon, that square grows with the amount; " +
        "from an amount of about 9 up it is as large as the clusters' square. " + T(K.MinBigSize) + " to " + T(K.MaxBigSize) + "; HAF starts at " + T(Fresh.BigSize) + ". " +
        "The icon gives way to the dark rim: it is never wider than the square less twice the rim, so the last stretch of the slider can do nothing. " +
        "The percentage beside it is the width against the game's own icon for the same amount.";

    internal static string NumberSize =>
        "Height of the digits written over the single icon, as a share of the square. " + T(K.MinNumberSize) + " to " + T(K.MaxNumberSize) + "; HAF starts at " + T(Fresh.NumberSize) + ". " +
        "The number sits at the bottom edge of the square, not of the icon: under a small single icon there is a gap between the two. White with the clusters' dark rim. " +
        "These are HAF's own digits: Number size under Disc and number does not reach them.";

    internal static string AgainstTheGamesIcon =>
        "One cluster icon's width against the game's own icon for the same amount: 100 % is as wide as Humankind draws it. " +
        "The game draws a larger icon for a larger amount (for an amount of 1 about half its largest), so one icon size is a span: " +
        "the first figure is against the game's icon for the amount \"Up to\", the second against its icon for an amount of 1. " +
        "The game's icon here is the one Humankind draws: a changed Icon size under Disc and number is not counted.";

    internal static string AgainstTheGamesIconSingle =>
        "The single icon's width against the game's own icon for the same amount: 100 % is as wide as Humankind draws it. " +
        "Both are drawn in a square the game sizes by the amount, so one figure holds for every amount. It is the icon as painted: where the dark rim holds the icon back, the figure stops rising. " +
        "The game's icon here is the one Humankind draws: a changed Icon size under Disc and number is not counted.";

    internal static string Defaults =>
        "Puts the seven sliders of this part back to HAF's starting values: " + K.SliderDefaultsText() + ". The two boxes stay as they are. " +
        "These are HAF's values, not the game's: the game draws no clusters. Not saved until Save.";

    internal static string Preview =>
        "Each square is one cell of the sheet the game paints for these settings and pictures, painted here by the same code and shown face on. " +
        "It answers whether your icons read at this size, with this rim, on this ground. Where a cell lands on a tile, how large it comes out there, " +
        "and icons standing or lying are the game's to show.";

    internal static string PreviewYield(int type) =>
        type < 0 || type >= K.Yields ? "" : "Show " + YieldIconEditorRules.Label(type) + " in the preview. Only the preview: every yield is drawn with the same settings.";

    internal static string Ground =>
        "The colour behind the preview and the thumbnails: the kinds of ground an icon has to read on. Only in this window; nothing of it is saved.";

    internal static string Amount =>
        "The amount written over the single icon in the preview: above \"Up to\" (a smaller one is a cluster), up to " + (K.Mark - 1) + ". Only the preview; nothing of it is saved.";

    internal static string LookPart =>
        "Humankind's own icon: the size of its picture, the disc behind it and the number beside it. These apply to every icon that is not one of the clusters or HAF's single icon. " +
        "One row reaches those too: Icon picture shift moves them along. " +
        "Tick a row to set its value; untick it to go back to the game's own. The percentage says what a value is against the game's.";

    /// <summary>A row of Disc and number: what it does (the rules' own text), the game's value, and what it runs from and to.</summary>
    internal static string Look(R.Look def)
    {
        if (def == null) return "";
        string game = "";
        for (int k = 0; k < def.Bundle.Length; k++) game += (k > 0 ? ", " : "") + T(def.Bundle[k]);
        string span = def.Kind == R.Kind.Colour ? "Red, green, blue and alpha, each 0 to 1."
                    : "The slider runs from " + T(def.Min) + " to " + T(def.Max) + "; the file may hold -" + T(R.HardLimit) + " to " + T(R.HardLimit) + ".";
        return def.Hint + " The game's own value: " + game + ". " + span + " Unticked = the game's own value. (" + def.Property + ")";
    }

    internal static string Save =>
        "Writes the settings to " + R.FileName + " in the game's BepInEx/config. The game reads it at launch; in a running game press Back to saved in F8 > Yield icons. " +
        "When the file was saved elsewhere since this window read it, Save asks first and keeps that file as .bak. The pictures are not part of Save: Choose copies them at once.";

    internal static string Reload =>
        "Reads the file and the pictures again, as they are on disk now. Unsaved changes are asked about first.";

    internal static string GamesLook =>
        "Unticks every row under Disc and number: the game's own disc and number again. The pictures, the boxes and the cluster settings stay. Not saved until Save.";

    /// <summary>Every help text of the window with the control it belongs to, for the test that none is missing or blank.</summary>
    internal static List<KeyValuePair<string, string>> All()
    {
        var all = new List<KeyValuePair<string, string>>();
        void Add(string control, string text) => all.Add(new KeyValuePair<string, string>(control, text));
        Add("Restyle the tile yield icons", Restyle);
        Add("Icon pictures", PicturesPart); Add("Icon folder", IconFolder); Add("Browse", Browse); Add("Show", Show); Add("The folder in use", FolderInUse("x"));
        for (int t = 0; t < K.Yields; t++) { Add("Picture: " + K.TypeNames[t], Yield(t)); Add("Choose: " + K.TypeNames[t], Choose(t)); Add("Preview: " + K.TypeNames[t], PreviewYield(t)); }
        Add("Read the files again", ReadAgain); Add("Detail", Detail);
        Add("Small amounts as icons", ClustersPart); Add("The cluster box", ClusterBox); Add("Up to", UpTo); Add("Icon size", IconSize); Add("Spacing", Spacing); Add("Dark rim", DarkRim);
        Add("The shader box", ShaderBox); Add("Stand up", StandUp); Add("Single icon size", SingleIconSize); Add("Number size", NumberSize);
        Add("% of vanilla (a cluster's icon)", AgainstTheGamesIcon); Add("% of vanilla (the single icon)", AgainstTheGamesIconSingle); Add("Defaults", Defaults);
        Add("Preview", Preview); Add("Ground", Ground); Add("Amount", Amount);
        Add("Disc and number", LookPart);
        foreach (var def in R.Looks) Add("Look: " + def.Key, Look(def));
        Add("Save", Save); Add("Reload", Reload); Add("Game's look", GamesLook);
        return all;
    }
}
