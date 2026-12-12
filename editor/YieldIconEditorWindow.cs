// YieldIconEditorWindow.cs (HAF editor) — Tools > HAF > Yield Icons: the map's tile yield icons, configured without the
// game running (2026-12-11, docs/Yield-Icons.md).
//
// It edits the file the plugin reads, haf_yield_icons.json in the game's BepInEx/config: the same file the game's own
// dialog (F8 > Yield icons) saves, read and written with the plugin's own rules (see YieldIconEditorRules.cs). There
// is no second copy in the project: the game's dialog writes this file too, and two copies would have to be told
// which of them is right after every Save over there.
//
// What the game's dialog has and this one has not: the map. So this window paints a preview with the code that
// paints the game's cluster sheet. The disc and the number of the game's own shader have no preview here; their rows
// say so.

using System;
using System.Collections.Generic;
using System.IO;
using HumankindAssetFramework;
using UnityEditor;
using UnityEngine;
using E = YieldIconEditorRules;
using H = YieldIconEditorHelp;
using K = HumankindAssetFramework.YieldClusterRules;
using R = HumankindAssetFramework.YieldIconRules;

public class YieldIconEditorWindow : EditorWindow
{
    // Seams for the drill (tools/yield_icons_editor_unity_drill.sh): the game's config folder is found through
    // EditorPrefs, which every Unity project on the machine shares, and a drill must never write into the game's.
    internal static Func<string> ConfigDirImpl = () => ModelRegistry.ConfigDir;
    internal static Func<string, string, bool> ConfirmImpl = (title, text) => EditorUtility.DisplayDialog(title, text, "Write over it", "Cancel");

    // ---- what was read ----
    internal R.Settings live = new R.Settings();
    R.Settings loaded = new R.Settings();
    string fileVersion = E.NoFile;        // the file as this window read it: Save asks before writing over another
    string readPath = "";                 // the config folder can be changed in Model Factory while this window is open
    bool keepOriginal;                     // the read left something out: the first Save keeps the file as .bak
    string fileStatus = "";
    readonly List<string> problems = new List<string>();
    bool changedOutside;
    internal string status = "";

    // ---- the pictures ----
    E.Picture[] pictures = new E.Picture[K.Yields];
    readonly byte[][] pixels = new byte[K.Yields][];
    readonly int[] widths = new int[K.Yields], heights = new int[K.Yields];
    readonly string[] notes = new string[K.Yields];
    readonly Texture2D[] thumbs = new Texture2D[K.Yields];
    int picturesVersion;
    string picturesFolder = "";

    // ---- the preview ----
    readonly List<Texture2D> preview = new List<Texture2D>();
    string previewKey = "", wantedKey = "";
    double wantedSince;
    internal string previewNote = "";
    int previewYield;
    int previewAmount = 12;
    int ground;
    const double RepaintAfter = 0.25;      // seconds a slider has to rest before the preview is painted again

    Vector2 scroll;

    static readonly string[] GroundNames = { "Grass", "Sand", "Snow", "Dark" };
    static readonly Color[] GroundColours =
    {
        new Color(0.42f, 0.56f, 0.22f), new Color(0.80f, 0.66f, 0.36f), new Color(0.93f, 0.94f, 0.96f), new Color(0.16f, 0.17f, 0.20f),
    };
    static GUIContent[] scaleNames, groundNames;

    [MenuItem("Tools/HAF/Yield Icons")]
    static void Open() => GetWindow<YieldIconEditorWindow>("Yield Icons").minSize = new Vector2(560, 480);

    // ModelRegistry.ConfigDir looks the game up anew at every call (EditorPrefs, then Steam's library files), and a
    // draw asks several times: the answer is kept for a second. Another seam (a drill's) is another answer at once.
    static Func<string> configFrom;
    static string configDir = "";
    static double configAt;
    internal static string ConfigDir
    {
        get
        {
            double now = EditorApplication.timeSinceStartup;
            if (!ReferenceEquals(configFrom, ConfigDirImpl) || now - configAt > 1.0 || now < configAt)
            { configFrom = ConfigDirImpl; configDir = ConfigDirImpl() ?? ""; configAt = now; }
            return configDir;
        }
    }
    internal static bool ConfigFound => Directory.Exists(ConfigDir);
    internal static string FilePath => Path.Combine(ConfigDir, R.FileName);
    internal string IconFolder => R.IconFolderPath(ConfigDir, live.IconFolder);
    internal bool Dirty => !E.Same(live, loaded);

    // Unsaved changes outlive what makes Unity build this window anew (a script compile, entering Play mode): the
    // settings object is not something Unity carries over, so their text is. Closing the window asks (SaveChanges).
    [SerializeField] string keptJson = "";
    [SerializeField] string keptVersion = "";
    [SerializeField] string keptPath = "";

    void OnEnable()
    {
        saveChangesMessage = "The Yield Icons window has changes that are not saved to " + R.FileName + ".";
        Reload();
        if (string.IsNullOrEmpty(keptJson)) return;
        live = R.Parse(keptJson, null);
        // The kept changes were made over the file as it was then. If it changed meanwhile, the window still
        // stands on the old one: it says so, and Save asks before writing over the new one.
        if (fileVersion != keptVersion || !E.SamePath(readPath, keptPath))
        { changedOutside = true; fileVersion = keptVersion; readPath = keptPath; }
        keptJson = "";
        hasUnsavedChanges = Dirty;
        if (Dirty) status = "Your unsaved changes were kept across the editor's reload.";
        ReadPictures();                                 // the icon folder is one of the settings
    }

    public override void SaveChanges()
    {
        if (Save()) base.SaveChanges();   // a Save that did not go through leaves the window open, with its reason
    }

    void OnDisable()
    {
        keptJson = Dirty ? R.ToJson(live) : "";
        keptVersion = fileVersion;
        keptPath = readPath;
        foreach (var t in thumbs) if (t != null) DestroyImmediate(t);
        for (int i = 0; i < thumbs.Length; i++) thumbs[i] = null;
        ClearPreview();
    }

    // The game's dialog saves the same file. Coming back to this window after a Save over there shows it, unless
    // there are changes here to lose: then the window says so and Save asks.
    void OnFocus() { CheckFile(); }

    internal void CheckFile()
    {
        if (E.SamePath(FilePath, readPath) && E.Version(FilePath) == fileVersion) { changedOutside = false; return; }
        if (Dirty) { changedOutside = true; return; }
        bool newTarget = !E.SamePath(FilePath, readPath);
        Reload();
        status = newTarget ? "The game's config folder changed: read " + FilePath + "."
                           : R.FileName + " changed on disk (saved in the game, or edited by hand): read again.";
    }

    // ---- the file ----

    internal void Reload()
    {
        string path = FilePath;
        readPath = path;
        // the version first: a file saved between the two reads is then seen as changed, never taken for the one read
        fileVersion = E.Version(path);
        var read = YieldIconFile.Load(path);
        live = read.Settings;
        loaded = E.Copy(live);
        keepOriginal = read.KeepOriginal;
        fileStatus = read.Status ?? "";
        problems.Clear(); problems.AddRange(read.Problems);
        if (read.Error != null) Debug.LogError("[YieldIcons] " + R.FileName + " could not be read: " + read.Error);
        changedOutside = false;
        status = "";
        hasUnsavedChanges = false;
        ReadPictures();
    }

    internal bool Save()
    {
        string dir = ConfigDir, path = Path.Combine(dir, R.FileName);
        if (!Directory.Exists(dir))
        {
            status = "NOT saved: the game's BepInEx/config folder was not found (" + dir + ").";
            return false;
        }
        bool newTarget = !E.SamePath(path, readPath);
        bool other = newTarget || E.Version(path) != fileVersion;
        if (other && !ConfirmImpl("Yield Icons",
                (newTarget ? "The game's config folder changed. These settings were edited for " + readPath + ".\n\nThe new target is " + path + ".\n\n"
                           : R.FileName + " changed since this window read it (saved in the game, or edited by hand).\n\n") +
                "Write this window's settings to it? If it exists, the file as it is now is kept as " + R.FileName + ".bak (in place of an older .bak)."))
        {
            status = "NOT saved: " + (newTarget ? "the game's config folder changed." : R.FileName + " changed since this window read it.") + " Reload shows the current file (your changes here are lost then).";
            return false;
        }
        try
        {
            // A file read with something left out is kept beside the new one, as the game's dialog keeps it; so is
            // another writer's file this Save goes over.
            string json = R.ToJson(live);
            bool kept = YieldIconFile.Save(path, json, keepOriginal || other);
            // What was written is what the window holds: nothing is read back. A read that failed at this moment
            // (a scanner holding the new file) would show the defaults as "saved".
            loaded = E.Copy(live);
            fileVersion = YieldIconFile.VersionOfText(json);
            readPath = path;
            keepOriginal = false; changedOutside = false; hasUnsavedChanges = false;
            problems.Clear();
            fileStatus = "saved " + R.FileName;
            status = "Saved " + R.FileName + (kept ? "; the file as it was is " + R.FileName + ".bak" : "") +
                     ". The game reads it at launch; in a running game press Back to saved in F8 > Yield icons.";
            Debug.Log("[YieldIcons] saved " + path);
            return true;
        }
        catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException || ex is ArgumentException || ex is NotSupportedException)
        {
            status = "NOT saved: " + ex.Message;
            Debug.LogError("[YieldIcons] " + R.FileName + " could not be written: " + ex);
            return false;
        }
    }

    // ---- the pictures ----

    internal void ReadPictures()
    {
        picturesFolder = IconFolder;
        pictures = E.Pictures(picturesFolder);
        for (int t = 0; t < K.Yields; t++)
        {
            if (thumbs[t] != null) { DestroyImmediate(thumbs[t]); thumbs[t] = null; }
            pixels[t] = null; widths[t] = heights[t] = 0; notes[t] = "";
            if (pictures[t].Path == null) continue;
            pixels[t] = LoadPng(pictures[t].Path, out widths[t], out heights[t], out thumbs[t], out string why);
            notes[t] = pixels[t] != null ? E.PictureNote(widths[t], heights[t]) : why;
        }
        picturesVersion++;
    }

    // The plugin's own reading of a PNG (YieldIconStyle.LoadPng): Unity's loader, then RGBA whatever it chose.
    static byte[] LoadPng(string path, out int w, out int h, out Texture2D texture, out string why)
    {
        w = h = 0; why = ""; texture = null;
        Texture2D t = null;
        try
        {
            t = new Texture2D(2, 2, TextureFormat.RGBA32, false) { hideFlags = HideFlags.HideAndDontSave };
            if (!ImageConversion.LoadImage(t, File.ReadAllBytes(path))) { why = "not a picture Unity can read"; return null; }
            w = t.width; h = t.height;
            var c = t.GetPixels32();
            var px = new byte[c.Length * 4];
            for (int i = 0; i < c.Length; i++) { px[i * 4] = c[i].r; px[i * 4 + 1] = c[i].g; px[i * 4 + 2] = c[i].b; px[i * 4 + 3] = c[i].a; }
            texture = t; t = null;
            return px;
        }
        catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException || ex is ArgumentException || ex is NotSupportedException)
        {
            why = ex.Message; return null;
        }
        finally { if (t != null) DestroyImmediate(t); }
    }

    /// <summary>Copies a PNG into the icon folder as a yield's picture. At once, not at Save: the folder is not part of the file.</summary>
    internal bool SetPicture(int type, string source, bool replace)
    {
        if (type < 0 || type >= K.Yields || string.IsNullOrEmpty(source)) return false;
        // Never a folder where the game's config should be: one made here would look like the game's from then on,
        // and Save would write a file no game reads.
        if (!ConfigFound) { status = "Not copied: the game's BepInEx/config folder was not found (" + ConfigDir + ")."; return false; }
        try
        {
            string folder = IconFolder, target = Path.Combine(folder, K.TypeNames[type] + ".png");
            if (string.Equals(Path.GetFullPath(source), Path.GetFullPath(target), StringComparison.OrdinalIgnoreCase)) { ReadPictures(); return true; }
            if (File.Exists(target) && !replace) { status = "Not copied: " + target + " exists."; return false; }
            Directory.CreateDirectory(folder);
            File.Copy(source, target, true);
            ReadPictures();
            status = Path.GetFileName(target) + " is in the icon folder now. In a running game press Read the files again in F8 > Yield icons.";
            return true;
        }
        catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException || ex is ArgumentException || ex is NotSupportedException)
        {
            status = "The picture could not be copied: " + ex.Message;
            Debug.LogError("[YieldIcons] the picture could not be copied: " + ex);
            return false;
        }
    }

    // ---- the preview ----

    void ClearPreview()
    {
        foreach (var t in preview) if (t != null) DestroyImmediate(t);
        preview.Clear();
    }

    string PreviewKey() => K.SheetKey(live.Clusters, picturesVersion) + "|" + live.Clusters.Max + "|" + (live.Clusters.Shader ? R.Text(live.Clusters.NumberSize) + "|" + previewAmount : "") + "|" + previewYield;

    /// <summary>
    /// Paints the preview for the settings as they are: YieldClusterRules.PaintSheet, the game's own painting of its
    /// cluster sheet, and the selected yield's cells cut from it. False when it could not be painted; previewNote says why.
    /// </summary>
    internal bool PaintPreview()
    {
        ClearPreview();
        previewKey = wantedKey = PreviewKey();
        var icons = new byte[K.Yields][];
        var w = new int[K.Yields]; var h = new int[K.Yields];
        for (int t = 0; t < K.Yields; t++)
        {
            icons[t] = pixels[t]; w[t] = widths[t]; h[t] = heights[t];
            if (icons[t] != null) continue;
            icons[t] = new byte[4]; w[t] = h[t] = 1;   // nothing to show for this yield: an empty picture, so the others are still painted
        }
        var watch = System.Diagnostics.Stopwatch.StartNew();
        var sheet = K.PaintSheet(icons, w, h, live.Clusters, out int failed);
        if (sheet == null)
        {
            previewNote = "The preview could not be painted: the picture of " + (failed >= 0 ? E.Label(failed) : "a yield") + " could not be scaled.";
            return false;
        }
        foreach (var cell in E.PreviewCells(sheet, previewYield, live.Clusters, previewAmount))
        {
            var t = new Texture2D(K.CellPx, K.CellPx, TextureFormat.RGBA32, false) { hideFlags = HideFlags.HideAndDontSave, filterMode = FilterMode.Bilinear, wrapMode = TextureWrapMode.Clamp };
            t.LoadRawTextureData(cell ?? new byte[K.CellPx * K.CellPx * 4]);
            t.Apply(false, false);
            preview.Add(t);
        }
        K.StampSizes(live.Clusters, K.CellPx, out int iconPx, out int rimPx);
        previewNote = $"Painted in {watch.ElapsedMilliseconds} ms: icons {iconPx} px, rim {rimPx} px, in {K.CellPx} px cells."
                      + (pixels[previewYield] == null ? " No picture for " + E.Label(previewYield) + " here: see the list above." : "");
        return true;
    }

    internal int PreviewCount => preview.Count;
    internal Texture2D PreviewTexture(int i) => i >= 0 && i < preview.Count ? preview[i] : null;

    // ---- the window ----

    void OnGUI()
    {
        string dir = ConfigDir;
        if (Event.current.type == EventType.Layout) hasUnsavedChanges = Dirty;
        EditorGUILayout.HelpBox(
            "How the map's tile yield icons are drawn. Saves " + R.FileName + " in the game's BepInEx/config, the file the game's own " +
            "dialog (F8 > Yield icons) saves. The game reads it at launch; in a running game press Back to saved in that dialog.", MessageType.Info);
        EditorGUILayout.LabelField(new GUIContent(FilePath, FilePath), EditorStyles.miniLabel);
        if (!Directory.Exists(dir))
            EditorGUILayout.HelpBox("The game's BepInEx/config folder was not found here. Tools > HAF > Model Factory has the field that says where it is.", MessageType.Error);
        if (fileStatus.Length > 0) EditorGUILayout.LabelField(fileStatus, EditorStyles.wordWrappedMiniLabel);
        if (problems.Count > 0)
            EditorGUILayout.HelpBox("Left out of what was read, and not written back by Save (the file as it is will be kept as " + R.FileName + ".bak):\n  " + string.Join("\n  ", problems), MessageType.Warning);
        if (changedOutside)
            EditorGUILayout.HelpBox((E.SamePath(FilePath, readPath) ? R.FileName + " changed on disk since this window read it (saved in the game, or edited by hand)."
                : "The game's config folder changed. These settings were edited for " + readPath + ".") + " Reload shows the current file and drops the changes here; Save asks before writing to it.", MessageType.Warning);

        bool on = EditorGUILayout.ToggleLeft(new GUIContent("Restyle the tile yield icons", H.Restyle), live.Enabled);
        if (on != live.Enabled) live.Enabled = on;

        scroll = EditorGUILayout.BeginScrollView(scroll);
        PictureRows();
        ClusterRows();
        LookRows();
        EditorGUILayout.EndScrollView();

        EditorGUILayout.BeginHorizontal();
        bool save;
        using (new EditorGUI.DisabledScope(!Dirty && !changedOutside))
            save = GUILayout.Button(new GUIContent(Dirty ? "Save *" : "Save", H.Save), GUILayout.Width(110));
        if (GUILayout.Button(new GUIContent("Reload", H.Reload), GUILayout.Width(70))
            && (!Dirty || EditorUtility.DisplayDialog("Reload", "Discard the unsaved changes?", "Discard", "Cancel")))
        { Reload(); status = "Read again."; }
        if (GUILayout.Button(new GUIContent("Game's look", H.GamesLook), GUILayout.Width(100)))
            live.Look.Clear();
        GUILayout.FlexibleSpace();
        EditorGUILayout.EndHorizontal();
        if (save) Save();
        if (!string.IsNullOrEmpty(status)) EditorGUILayout.HelpBox(status, MessageType.None);
    }

    // The three parts fold: the pictures' list is long, and the sliders belong beside their preview.
    bool showPictures = true, showClusters = true, showLook;
    static GUIStyle foldStyle;

    static bool Fold(bool open, string title, string help)
    {
        if (foldStyle == null) foldStyle = new GUIStyle(EditorStyles.foldout) { fontStyle = FontStyle.Bold };
        EditorGUILayout.Space();
        return EditorGUILayout.Foldout(open, new GUIContent(title, help), true, foldStyle);
    }

    void PictureRows()
    {
        showPictures = Fold(showPictures, "Icon pictures", H.PicturesPart);
        if (!showPictures) return;
        EditorGUILayout.BeginHorizontal();
        string folder = EditorGUILayout.DelayedTextField(new GUIContent("Icon folder", H.IconFolder), live.IconFolder ?? "");
        HelpLastControl(H.IconFolder);
        if (GUILayout.Button(new GUIContent("Browse…", H.Browse), GUILayout.Width(70)))
        {
            string picked = EditorUtility.OpenFolderPanel("The folder with the yield pictures", IconFolder, "");
            // the field may still be in edit mode: left there, it would put its old text back when it loses focus
            if (!string.IsNullOrEmpty(picked)) { GUI.FocusControl(null); folder = E.FolderSetting(ConfigDir, picked); }
        }
        if (GUILayout.Button(new GUIContent("Show", H.Show), GUILayout.Width(50)))
        {
            try
            {
                if (!ConfigFound) status = "Nothing to show: the game's BepInEx/config folder was not found (" + ConfigDir + ").";
                else { Directory.CreateDirectory(IconFolder); EditorUtility.RevealInFinder(IconFolder + Path.DirectorySeparatorChar); }   // with the separator the folder is opened, not its parent
            }
            catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException || ex is ArgumentException || ex is NotSupportedException) { status = "The folder could not be opened: " + ex.Message; }
        }
        EditorGUILayout.EndHorizontal();
        folder = (folder ?? "").Trim();
        if (folder != (live.IconFolder ?? "")) { live.IconFolder = folder; ReadPictures(); }
        else if (IconFolder != picturesFolder) ReadPictures();
        EditorGUILayout.LabelField(new GUIContent(IconFolder, H.FolderInUse(IconFolder)), EditorStyles.miniLabel);

        for (int t = 0; t < K.Yields; t++)
        {
            EditorGUILayout.BeginHorizontal();
            var box = GUILayoutUtility.GetRect(26, 26, GUILayout.Width(26));
            EditorGUI.DrawRect(box, GroundColours[ground]);
            if (thumbs[t] != null) GUI.DrawTexture(box, thumbs[t], ScaleMode.ScaleToFit, true);
            var p = pictures[t];
            string line = p.Path == null ? "the game's icon (not shown here: export the game's icons once, in F8 > Yield icons)"
                        : p.Game ? "the game's icon, as exported to " + E.GameFolder + "/" + Path.GetFileName(p.Path)
                        : Path.GetFileName(p.Path) + "  " + notes[t];
            GUILayout.Label(new GUIContent(E.Label(t), H.Yield(t)), EditorStyles.boldLabel, GUILayout.Width(74), GUILayout.Height(26));
            GUILayout.Label(new GUIContent(line, line + "\n\n" + H.Yield(t)), EditorStyles.wordWrappedMiniLabel, GUILayout.Height(26));
            if (GUILayout.Button(new GUIContent("Choose…", H.Choose(t)), GUILayout.Width(70)))
                ChoosePicture(t);
            EditorGUILayout.EndHorizontal();
        }

        EditorGUILayout.BeginHorizontal();
        if (GUILayout.Button(new GUIContent("Read the files again", H.ReadAgain), GUILayout.Width(150))) { ReadPictures(); status = "Pictures read again."; }
        GUILayout.FlexibleSpace();
        GUILayout.Label(new GUIContent("Detail", H.Detail), GUILayout.Width(40));
        if (scaleNames == null) scaleNames = new[] { new GUIContent("1x", H.Detail), new GUIContent("2x", H.Detail) };
        int scale = GUILayout.Toolbar(live.SheetScale == 2 ? 1 : 0, scaleNames, GUILayout.Width(80)) == 1 ? 2 : 1;
        if (scale != live.SheetScale) live.SheetScale = scale;
        EditorGUILayout.EndHorizontal();
    }

    void ChoosePicture(int t)
    {
        string source = EditorUtility.OpenFilePanel("The picture for " + E.Label(t), EditorPrefs.GetString("HAF.YieldIcons.LastPictureDir", ""), "png");
        if (string.IsNullOrEmpty(source)) return;
        EditorPrefs.SetString("HAF.YieldIcons.LastPictureDir", Path.GetDirectoryName(source) ?? "");
        string target = Path.Combine(IconFolder, K.TypeNames[t] + ".png");
        bool replace = !File.Exists(target) || EditorUtility.DisplayDialog("Yield Icons", target + " exists.\n\nReplace it?", "Replace", "Cancel");
        if (replace) SetPicture(t, source, true);
        GUIUtility.ExitGUI();
    }

    void ClusterRows()
    {
        var c = live.Clusters;
        showClusters = Fold(showClusters, "Small amounts as icons", H.ClustersPart);
        if (!showClusters) return;
        using (new EditorGUI.DisabledScope(!live.Enabled))
        {
            c.Enabled = EditorGUILayout.ToggleLeft(new GUIContent("Show an amount of 1 to " + c.Max + " as that many icons, without a number", H.ClusterBox), c.Enabled);
            using (new EditorGUI.DisabledScope(!c.Enabled))
            {
                EditorGUILayout.BeginHorizontal();
                c.Max = EditorGUILayout.IntSlider(new GUIContent("Up to", H.UpTo), Mathf.Clamp(c.Max, 1, K.MaxCount), 1, K.MaxCount);
                HelpLastControl(H.UpTo);
                GUILayout.Label("", EditorStyles.miniLabel, GUILayout.Width(AfterWidth));
                EditorGUILayout.EndHorizontal();
                // Against the game's own icon for the same amount: 100 % is as wide as Humankind draws it.
                c.IconSize = Slide("Icon size", H.IconSize, c.IconSize, K.MinIconSize, K.SliderMaxIconSize, E.ClusterPercent(c), H.AgainstTheGamesIcon);
                c.Spread = Slide("Spacing", H.Spacing, c.Spread, K.MinSpread, K.MaxSpread);
                c.Outline = Slide("Dark rim", H.DarkRim, c.Outline, 0f, K.MaxOutline);

                EditorGUILayout.Space();
                c.Shader = EditorGUILayout.ToggleLeft(new GUIContent("Draw them with HAF's own shader: standing icons, and a larger amount as one icon with its number", H.ShaderBox), c.Shader);
                using (new EditorGUI.DisabledScope(!c.Shader))
                {
                    c.Stand = Slide("Stand up", H.StandUp, c.Stand, 0f, 1f);
                    c.BigSize = Slide("Single icon size", H.SingleIconSize, c.BigSize, K.MinBigSize, K.MaxBigSize, E.SinglePercent(c), H.AgainstTheGamesIconSingle);
                    c.NumberSize = Slide("Number size", H.NumberSize, c.NumberSize, K.MinNumberSize, K.MaxNumberSize);
                }
            }
            // The game draws no clusters, so it has no values for these sliders to go back to: HAF's own starting values.
            EditorGUILayout.BeginHorizontal();
            GUILayout.FlexibleSpace();
            using (new EditorGUI.DisabledScope(K.SlidersAtDefault(c)))
                if (GUILayout.Button(new GUIContent("Defaults", H.Defaults), GUILayout.Width(80)))
                    ResetClusterSliders();
            EditorGUILayout.EndHorizontal();
        }
        PreviewRows(c);
    }

    /// <summary>The sliders of "Small amounts as icons" back at HAF's starting values; the two boxes stay. Not saved until Save.</summary>
    internal void ResetClusterSliders()
    {
        K.ResetSliders(live.Clusters);
        status = "The sliders are back at HAF's starting values (" + K.SliderDefaultsText() + ")." + (Dirty ? " Not saved yet." : "");
    }

    void PreviewRows(K.Settings c)
    {
        EditorGUILayout.Space();
        EditorGUILayout.LabelField(new GUIContent("Preview", H.Preview), EditorStyles.miniBoldLabel);
        EditorGUILayout.BeginHorizontal();
        if (yieldNames == null) { yieldNames = new GUIContent[K.Yields]; for (int t = 0; t < K.Yields; t++) yieldNames[t] = new GUIContent(E.Label(t), H.PreviewYield(t)); }
        previewYield = GUILayout.Toolbar(Mathf.Clamp(previewYield, 0, K.Yields - 1), yieldNames, EditorStyles.miniButton);
        EditorGUILayout.EndHorizontal();
        EditorGUILayout.BeginHorizontal();
        GUILayout.Label(new GUIContent("Ground", H.Ground), GUILayout.Width(50));
        if (groundNames == null) { groundNames = new GUIContent[GroundNames.Length]; for (int g = 0; g < GroundNames.Length; g++) groundNames[g] = new GUIContent(GroundNames[g], H.Ground); }
        ground = GUILayout.Toolbar(Mathf.Clamp(ground, 0, GroundNames.Length - 1), groundNames, EditorStyles.miniButton, GUILayout.Width(220));
        GUILayout.FlexibleSpace();
        using (new EditorGUI.DisabledScope(!c.Shader))
        {
            GUILayout.Label(new GUIContent("Amount", H.Amount), GUILayout.Width(52));
            // held to what the single icon can show, so the field never says another number than the preview
            previewAmount = E.PreviewAmount(EditorGUILayout.DelayedIntField(E.PreviewAmount(previewAmount, c.Max), GUILayout.Width(50)), c.Max);
            HelpLastControl(H.Amount);
        }
        EditorGUILayout.EndHorizontal();

        // A slider being dragged asks for another preview every repaint: the one shown stays until the slider has
        // rested. Anything else (a tick, another yield, new pictures) is painted at once.
        string key = PreviewKey();
        if (key != previewKey && Event.current.type == EventType.Layout)
        {
            double now = EditorApplication.timeSinceStartup;
            if (key != wantedKey) { wantedKey = key; wantedSince = now; }
            if (preview.Count == 0 || GUIUtility.hotControl == 0 || now - wantedSince >= RepaintAfter) PaintPreview();
            else Repaint();
        }

        const float most = 92f, gap = 4f;
        var row = GUILayoutUtility.GetRect(10, most + 2 * gap, GUILayout.ExpandWidth(true));
        EditorGUI.DrawRect(row, GroundColours[ground]);
        // every square is drawn, smaller in a narrow window: the last one is the single icon with its number
        float size = E.PreviewCellSize(row.width, preview.Count, most, gap);
        for (int i = 0; i < preview.Count; i++)
        {
            var at = new Rect(row.x + gap + i * (size + gap), row.y + gap + (most - size) / 2, size, size);
            if (preview[i] != null) GUI.DrawTexture(at, preview[i], ScaleMode.ScaleToFit, true);
        }
        if (previewNote.Length > 0) EditorGUILayout.LabelField(previewNote, EditorStyles.wordWrappedMiniLabel);
    }

    [NonSerialized] GUIContent[] yieldNames;   // not carried over a script reload: an array Unity restores empty would never be filled again

    // A value from the file may lie outside the slider (the file's own limits are wider): it stays as it is until
    // the slider is moved.
    // What a slider's value is beside the game's own ("69 % of vanilla"), after the slider. Every row of the part
    // keeps the room for it, with or without one: the sliders stay in line.
    const float AfterWidth = 124f;

    static float Slide(string label, string hint, float value, float min, float max, string after = "", string afterHint = "")
    {
        EditorGUILayout.BeginHorizontal();
        float v = SlideLabelled(label, hint, value, min, max);
        GUILayout.Label(new GUIContent(after, afterHint), EditorStyles.miniLabel, GUILayout.Width(AfterWidth));
        EditorGUILayout.EndHorizontal();
        return v;
    }

    static float SlideLabelled(string label, string hint, float value, float min, float max)
    {
        float shown = Mathf.Clamp(value, min, max);
        // ... and is said, so the slider at its end stop is not taken for the value in use
        if (shown != value) { label += " (" + R.Text(value) + " in the file)"; hint = "The file holds " + R.Text(value) + ", outside this slider: it is used as it is until the slider is moved. " + hint; }
        float v = EditorGUILayout.Slider(new GUIContent(label, hint), shown, min, max);
        HelpLastControl(hint);
        return Mathf.Abs(v - shown) > (max - min) * 0.0005f ? v : value;
    }

    // A neighbouring label's tooltip does not cover an unlabelled field. A passive, empty label over the
    // field gives its whole rectangle help without changing its layout or consuming mouse/keyboard events.
    static void HelpLastControl(string hint)
        => GUI.Label(GUILayoutUtility.GetLastRect(), new GUIContent("", hint), GUIStyle.none);

    void LookRows()
    {
        showLook = Fold(showLook, "Disc and number" + (live.Look.Count > 0 ? " (" + live.Look.Count + " set)" : " (the game's own)"), H.LookPart);
        if (!showLook) return;
        EditorGUILayout.LabelField("Drawn by the game's own shader, for every icon that is not one of the clusters above (Icon picture shift moves those along too). No preview here: the game's dialog shows each change on the map. " +
                                   "A box that is not ticked keeps the game's own value; the value shown beside it is the game's as read from its files in December 2026.", EditorStyles.wordWrappedMiniLabel);
        using (new EditorGUI.DisabledScope(!live.Enabled))
            for (int i = 0; i < R.Looks.Length; i++) LookRow(R.Looks[i]);
    }

    void LookRow(R.Look def)
    {
        bool set = live.Look.TryGetValue(def.Key, out var mine) && mine != null && mine.Length == def.Size;
        var cur = set ? mine : def.Bundle;
        string help = H.Look(def);
        EditorGUILayout.BeginHorizontal();
        bool want = EditorGUILayout.ToggleLeft(new GUIContent(def.Label, help), set, GUILayout.Width(170));
        if (want && !set) { cur = (float[])def.Bundle.Clone(); live.Look[def.Key] = cur; set = true; }
        else if (!want && set) { live.Look.Remove(def.Key); set = false; cur = def.Bundle; }
        using (new EditorGUI.DisabledScope(!set))
        {
            var next = (float[])cur.Clone();
            if (def.Kind == R.Kind.Colour)
            {
                var colour = EditorGUILayout.ColorField(GUIContent.none, new Color(cur[0], cur[1], cur[2], cur[3]), false, true, false, GUILayout.Width(140));
                HelpLastControl(help);
                GUILayout.FlexibleSpace();
                next[0] = colour.r; next[1] = colour.g; next[2] = colour.b; next[3] = colour.a;
            }
            else if (def.Kind == R.Kind.Number)
            {
                next[0] = SlideBare(cur[0], def.Min, def.Max, help);
                // beside the game's own value: an unticked row is the game's, so it reads 100 %
                GUILayout.Label(new GUIContent(E.Percent(cur[0], def.Bundle[0]), "Against the game's own value, " + R.Text(def.Bundle[0]) + " (as read from its files in December 2026)."), EditorStyles.miniLabel, GUILayout.Width(AfterWidth));
            }
            else
            {
                GUILayout.Label(new GUIContent("X", help), GUILayout.Width(12)); next[0] = SlideBare(cur[0], def.Min, def.Max, help);
                GUILayout.Label(new GUIContent("Y", help), GUILayout.Width(12)); next[1] = SlideBare(cur[1], def.Min, def.Max, help);
            }
            if (set)
            {
                bool changed = false;
                for (int k = 0; k < next.Length; k++) { next[k] = R.Clamp(def, next[k]); changed |= next[k] != cur[k]; }
                if (changed) live.Look[def.Key] = next;
            }
        }
        EditorGUILayout.EndHorizontal();
    }

    static float SlideBare(float value, float min, float max, string hint)
    {
        float shown = Mathf.Clamp(value, min, max);
        float v = EditorGUILayout.Slider(shown, min, max);
        HelpLastControl(hint);
        return Mathf.Abs(v - shown) > (max - min) * 0.0005f ? v : value;
    }
}
