// NationFlagWindow.cs (HAF editor) - Tools > HAF > Nation Flags: one flag picture per nation, kept in the pack
// (2026-12-16; the rules and the reason are in NationFlagRules.cs, the files in NationFlagStore.cs).
//
// EVERY ACTION IS IMMEDIATE, like Unit Retexture and Sound Studio: choosing a picture writes it, Remove deletes it.
// There is no Save and so nothing unsaved to lose when the editor recompiles (which it does whenever a session
// saves under editor/). What survives a recompile is only what the user was looking at: the six [SerializeField]
// fields. EVERY OTHER FIELD IS [NonSerialized], because a script reload restores private fields too - the first
// version came back from one with its list of nations (so it did not read again) and with no flags, and showed
// "0 of 88 have a flag" (the review of PR #380; YieldIconEditorWindow and ModelWorkshopWindow record the same trap).
//
// TWO FOLDERS. The project's <pack>/flags is the store and is in git; the game's haf_packs/<pack>/flags is a copy
// the plugin will read, written with every change when the game is found and brought back in step by one button
// (after a reinstall, or a change made while the game's folder was away). The game's config folder is never MADE
// here: a pack folder is created only under a BepInEx/config that exists.
//
// WHAT THIS WINDOW DOES NOT DO: show a flag in the game. Its header says so.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEngine;
using R = NationFlagRules;
using S = NationFlagStore;

public class NationFlagWindow : EditorWindow
{
    // ---- seams for the drill (tools/nation_flags_unity_drill.sh): it must never write into the modding project or the game ----
    internal static Func<string> RepoDirImpl = () => Path.Combine(ModelRegistry.PackRepoDir, R.FolderName);
    // the game's config folder is looked up ONCE per ask (the lookup reads EditorPrefs and Steam's library files)
    internal static Func<string> LiveDirImpl = () =>
    {
        string config = ModelRegistry.ConfigDir;
        return !string.IsNullOrEmpty(config) && Directory.Exists(config) ? Path.Combine(config, "haf_packs", HafPackageContext.PackName, R.FolderName) : null;
    };
    internal static Func<string, string, bool> ConfirmImpl = (title, text) => EditorUtility.DisplayDialog(title, text, "Remove", "Cancel");
    internal static Func<string, string, string> PickImpl = (title, folder) => EditorUtility.OpenFilePanelWithFilters(title, folder, new[] { "Pictures", "png,jpg,jpeg,webp" });
    internal static Func<IEnumerable<string>> FoundNationsImpl = FoundInProject;
    internal static Func<string, string> TitleImpl = TitleInProject;
    internal static Action RefreshImpl = () => AssetDatabase.Refresh();

    internal const float MinWidth = 600f, MinHeight = 420f, DetailWidth = 270f, RowHeight = 30f;
    internal static readonly string[] FilterNames = { "All nations", "With a flag", "Without a flag" };

    // ---- what the user was looking at (kept across a recompile) ----
    [SerializeField] string search = "";
    [SerializeField] string selected = "";
    [SerializeField] string lastFolder = "";
    [SerializeField] int filter;
    [SerializeField] Vector2 listScroll;
    [SerializeField] List<int> closedEras = new List<int>();

    // ---- what was read (never kept across a script reload: see the top of the file) ----
    [NonSerialized] List<string> nations;
    [NonSerialized] readonly Dictionary<string, string> titles = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
    [NonSerialized] Dictionary<string, S.Entry> flags = new Dictionary<string, S.Entry>(StringComparer.OrdinalIgnoreCase);
    [NonSerialized] readonly HashSet<string> unlisted = new HashSet<string>(StringComparer.Ordinal);   // flags of a nation no list knows: rows of their own
    [NonSerialized] readonly List<string> strangers = new List<string>();
    [NonSerialized] readonly List<string> gameToWrite = new List<string>(), gameToRemove = new List<string>();
    [NonSerialized] string repoDir = "", liveDir, gameProblem;
    [NonSerialized] internal string status = "";

    sealed class Shown { public Texture2D Texture; public string Path; public DateTime WrittenUtc; public long Bytes; }
    [NonSerialized] readonly Dictionary<string, Shown> pictures = new Dictionary<string, Shown>(StringComparer.Ordinal);

    // a file or a folder that will not do what was asked: every action answers these with a status line, never with an exception out of OnGUI
    static bool FileTrouble(Exception e) => e is IOException || e is UnauthorizedAccessException || e is ArgumentException || e is NotSupportedException;

    [MenuItem("Tools/HAF/Nation Flags")]
    static void Open() => GetWindow<NationFlagWindow>("Nation Flags").minSize = new Vector2(MinWidth, MinHeight);

    // Nothing is read here: the first OnGUI reads. A recompile runs OnEnable for every open window, drawn or not, and the
    // project's translations (48,000 lines) are not worth reading for a tab nobody is looking at.
    void OnEnable() => minSize = new Vector2(MinWidth, MinHeight);
    void OnDisable() => DropPictures();
    void OnFocus() { if (nations != null) Reload(rescan: false); }   // a file dropped into the folder by hand shows when the window is looked at again

    // ---- reading ----

    static List<string> foundCache;   // the project's own nation definitions: one scan per domain, or per Refresh

    // The project's own nations: FactionDefinition objects named like a nation, in the assets the editor finds by that
    // type and in those whose file name holds "CivilizationDefinition" (the game's own files; a definition kept as a
    // sub-asset is not always found by its type).
    static IEnumerable<string> FoundInProject()
    {
        var found = new List<string>();
        var paths = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (string filter in new[] { "t:FactionDefinition", "CivilizationDefinition" })
            foreach (string guid in AssetDatabase.FindAssets(filter))
            {
                string path = AssetDatabase.GUIDToAssetPath(guid);
                if (path != null && path.EndsWith(".asset", StringComparison.OrdinalIgnoreCase)) paths.Add(path);
            }
        foreach (string path in paths)
            foreach (var asset in AssetDatabase.LoadAllAssetsAtPath(path))
                if (asset != null && asset.GetType().Name == "FactionDefinition" && R.IsNationId(asset.name)) found.Add(asset.name);
        found.Sort(StringComparer.Ordinal);
        return found;
    }

    // the nation's name as the game shows it ("Dutch" for Civilization_Era4_Holland), when the project holds the game's translations
    static string TitleInProject(string id) => TechTreeData.TryLocalizeQuietly("%" + id + "Title", out string text) && !string.IsNullOrWhiteSpace(text) ? text.Trim() : null;

    /// <summary>Reads both folders again; `rescan` also asks the project for its nation definitions and their titles again.</summary>
    internal void Reload(bool rescan)
    {
        try
        {
            if (rescan || foundCache == null) { foundCache = new List<string>(FoundNationsImpl() ?? new string[0]); titles.Clear(); }
            if (rescan) DropPictures();
            repoDir = RepoDirImpl() ?? "";
            strangers.Clear();
            flags = S.Read(repoDir, strangers);
            // a flag whose name is a nation's id and no listed nation's (a misspelt file, a nation of a mod not in this
            // project) is a row of its own: seen, and removable, where it would otherwise only be copied to the game
            var listed = R.Nations(foundCache);
            unlisted.Clear();
            foreach (string id in flags.Keys) if (ReferenceEquals(R.Canonical(id, listed), id) && !listed.Contains(id)) unlisted.Add(id);
            nations = unlisted.Count == 0 ? listed : R.Nations(foundCache.Concat(unlisted));
            foreach (string id in nations) if (!titles.ContainsKey(id)) titles[id] = TitleImpl(id) ?? R.PlainName(id);
            foreach (string id in pictures.Keys.ToList())
                if (!flags.TryGetValue(id, out var entry) || entry.Path != pictures[id].Path ||
                    entry.WrittenUtc != pictures[id].WrittenUtc || entry.Bytes != pictures[id].Bytes) DropPicture(id);
            if (!string.IsNullOrEmpty(selected) && !nations.Contains(selected)) selected = "";
        }
        catch (Exception e) when (FileTrouble(e))
        {
            if (nations == null) nations = R.Nations(null);
            status = "The flags folder could not be read: " + e.Message;
        }
        // the game's copy is compared apart: a file held there by another program must not hide the pack's flags, and the
        // line about the game must not say "the same" of a folder that could not be read
        gameToWrite.Clear(); gameToRemove.Clear(); gameProblem = null;
        liveDir = null;
        try
        {
            liveDir = LiveDirImpl();
            if (GameFound) S.Compare(repoDir, liveDir, gameToWrite, gameToRemove);
        }
        catch (Exception e) when (FileTrouble(e)) { gameToWrite.Clear(); gameToRemove.Clear(); gameProblem = e.Message; }
        Repaint();
    }

    void DropPicture(string id)
    {
        if (pictures.TryGetValue(id, out var shown) && shown.Texture != null) DestroyImmediate(shown.Texture);
        pictures.Remove(id);
    }

    void DropPictures() { foreach (string id in pictures.Keys.ToList()) DropPicture(id); }

    /// <summary>A nation's stored flag as a texture for this window, or null: no flag, or a file that is no picture.</summary>
    internal Texture2D PictureOf(string id)
    {
        if (!flags.TryGetValue(id, out var entry)) return null;
        if (pictures.TryGetValue(id, out var shown)) return shown.Texture;
        Texture2D texture = null;
        try
        {
            texture = new Texture2D(2, 2, TextureFormat.RGBA32, false) { hideFlags = HideFlags.HideAndDontSave, wrapMode = TextureWrapMode.Clamp };
            byte[] bytes = File.ReadAllBytes(entry.Path);
            if (!IsPicture(bytes) || !texture.LoadImage(bytes, true)) { DestroyImmediate(texture); texture = null; }
        }
        catch (Exception e) when (FileTrouble(e)) { if (texture != null) DestroyImmediate(texture); texture = null; }
        pictures[id] = new Shown { Texture = texture, Path = entry.Path, WrittenUtc = entry.WrittenUtc, Bytes = entry.Bytes };
        return texture;
    }

    // ---- what the drill and the GUI ask ----

    internal IReadOnlyList<string> Nations => nations;
    internal bool HasFlag(string id) => flags.ContainsKey(id);
    internal int FlagCount => nations.Count(HasFlag);
    internal string TitleOf(string id) => titles.TryGetValue(id, out string title) ? title : R.PlainName(id);
    internal string Selected { get => selected; set { selected = value ?? ""; Repaint(); } }
    internal string Search { get => search; set { search = value ?? ""; Repaint(); } }
    internal int Filter { get => filter; set { filter = value; Repaint(); } }
    internal IReadOnlyList<string> Strangers => strangers;
    internal bool GameFound => !string.IsNullOrEmpty(liveDir);
    internal bool IsUnlisted(string id) => unlisted.Contains(id);
    internal string GameProblem => gameProblem;
    internal int GamePending => gameToWrite.Count + gameToRemove.Count;
    internal string RepoDir => repoDir;

    /// <summary>The nations the list shows under the search box and the filter, in the list's order.</summary>
    internal List<string> Visible() => nations.Where(id => R.Shown(filter, HasFlag(id)) && R.Matches(search, id, TitleOf(id))).ToList();

    // ---- the three actions ----

    static bool IsPng(byte[] b) => b != null && b.Length > 8 && b[0] == 0x89 && b[1] == 0x50 && b[2] == 0x4E && b[3] == 0x47 && b[4] == 0x0D && b[5] == 0x0A && b[6] == 0x1A && b[7] == 0x0A;
    static bool IsJpg(byte[] b) => b != null && b.Length > 3 && b[0] == 0xFF && b[1] == 0xD8 && b[2] == 0xFF;
    static bool IsPicture(byte[] b) => IsPng(b) || IsJpg(b);

    /// <summary>
    /// Makes the picture at `imagePath` the nation's flag: a PNG within the size limit is stored as it is, anything else
    /// (a JPG, a WebP, a larger picture) as a PNG of the stored size. Written to the pack, then to the game's copy when the
    /// game is found. False with the reason in `status` when nothing was stored.
    /// </summary>
    internal bool Assign(string id, string imagePath)
    {
        if (!R.IsNationId(id)) { status = "Not stored: '" + id + "' is no nation's id."; return false; }
        string name = TitleOf(id);
        Texture2D source = null, scaled = null;
        try
        {
            if (string.IsNullOrEmpty(imagePath) || !File.Exists(imagePath)) { status = "Not stored: no file at " + imagePath + "."; return false; }
            byte[] bytes = File.ReadAllBytes(imagePath);
            bool webp = WebpImage.IsWebp(bytes);   // by its first bytes: a browser also saves one under a .png or .jpg name
            if (!webp && !IsPicture(bytes)) { status = "Not stored: " + Path.GetFileName(imagePath) + " is not a PNG, JPG or WebP picture."; return false; }
            if (webp)
            {
                byte[] pixels = WebpImage.Decode(bytes, out int w, out int h, out string unread);
                if (pixels == null) { status = "Not stored: " + Path.GetFileName(imagePath) + " could not be read: " + unread + "."; return false; }
                source = new Texture2D(w, h, TextureFormat.RGBA32, true) { hideFlags = HideFlags.HideAndDontSave };
                source.SetPixelData(pixels, 0); source.Apply(true);
            }
            else source = new Texture2D(2, 2, TextureFormat.RGBA32, true) { hideFlags = HideFlags.HideAndDontSave };
            if (!webp && !source.LoadImage(bytes, false)) { status = "Not stored: " + Path.GetFileName(imagePath) + " could not be read as a picture."; return false; }
            R.Fit(source.width, source.height, out int width, out int height);
            bool asItIs = IsPng(bytes) && width == source.width && height == source.height;
            byte[] png = bytes;
            if (!asItIs)
            {
                scaled = width == source.width && height == source.height ? null : Scaled(source, width, height);
                png = (scaled ?? source).EncodeToPNG();
            }
            string project = RepoDirImpl();
            if (string.IsNullOrEmpty(project)) { status = "Not stored: this project has no pack folder."; return false; }
            S.Put(project, id, png);
            DropPicture(id);
            string where;
            try
            {
                string destination = LiveDirImpl();
                if (string.IsNullOrEmpty(destination)) where = "; the game was not found, so its pack folder has no copy";
                else
                {
                    S.Put(destination, id, png);
                    where = "; copied to the game's pack folder";
                }
            }
            catch (Exception e) when (FileTrouble(e)) { where = "; NOT copied to the game's pack folder (" + e.Message + ")"; }
            lastFolder = Path.GetDirectoryName(imagePath) ?? "";
            status = name + ": flag stored, " + width + " x " + height +
                     (width != source.width || height != source.height ? " (scaled down from " + source.width + " x " + source.height + ")" : "") +
                     (asItIs ? ", the file as it is" : ", as a PNG") + ", " + Size(png.LongLength) + where + ".";
            RefreshImpl();
            Reload(rescan: false);
            return true;
        }
        catch (Exception e) when (FileTrouble(e)) { string why = "Not stored: " + e.Message; Reload(rescan: false); status = why; return false; }
        finally
        {
            if (source != null) DestroyImmediate(source);
            if (scaled != null) DestroyImmediate(scaled);
        }
    }

    // a smaller copy through the picture's own mip chain (trilinear), so a large reduction is averaged and not sampled
    static Texture2D Scaled(Texture2D source, int width, int height)
    {
        var target = RenderTexture.GetTemporary(width, height, 0, RenderTextureFormat.ARGB32, RenderTextureReadWrite.sRGB);
        var was = RenderTexture.active;
        try
        {
            source.filterMode = FilterMode.Trilinear; source.wrapMode = TextureWrapMode.Clamp;
            Graphics.Blit(source, target);
            RenderTexture.active = target;
            var copy = new Texture2D(width, height, TextureFormat.RGBA32, false) { hideFlags = HideFlags.HideAndDontSave };
            copy.ReadPixels(new Rect(0, 0, width, height), 0, 0);
            copy.Apply();
            return copy;
        }
        finally { RenderTexture.active = was; RenderTexture.ReleaseTemporary(target); }
    }

    /// <summary>Takes the nation's flag out of the pack and out of the game's copy, after asking. False when it stays.</summary>
    internal bool Remove(string id)
    {
        if (!HasFlag(id)) { status = TitleOf(id) + " has no flag to remove."; return false; }
        if (!ConfirmImpl("Remove the flag of " + TitleOf(id) + "?",
                "This deletes " + R.FileOf(id) + " from the pack's flags folder" + (GameFound ? " and from the game's copy" : "") +
                ". The picture you chose it from is not touched.")) { status = "Nothing removed."; return false; }
        try
        {
            string name = TitleOf(id);
            if (!S.Remove(RepoDirImpl(), id))
            {
                Reload(rescan: false);
                status = name + ": the project flag is already missing. Use Copy to the game to sync the folders.";
                return false;
            }
            string where = "";
            try
            {
                string destination = LiveDirImpl();
                if (!string.IsNullOrEmpty(destination)) S.Remove(destination, id);
            }
            catch (Exception e) when (FileTrouble(e)) { where = " The game's copy could not be removed (" + e.Message + ")."; }
            RefreshImpl();
            Reload(rescan: false);
            status = name + ": flag removed." + where;
            return true;
        }
        catch (Exception e) when (FileTrouble(e)) { string why = "Not removed: " + e.Message; Reload(rescan: false); status = why; return false; }
    }

    /// <summary>Brings the game's copy in step with the pack: writes what differs, removes nation flags the pack no longer has.</summary>
    internal bool CopyToGame()
    {
        var written = new List<string>(); var removed = new List<string>();
        try
        {
            string destination = LiveDirImpl();
            if (string.IsNullOrEmpty(destination))
            {
                Reload(rescan: false);
                status = "Not copied: the game's BepInEx/config folder was not found.";
                return false;
            }
            int changed = S.Mirror(RepoDirImpl(), destination, written, removed);
            Reload(rescan: false);
            status = changed == 0 ? "The game's pack folder already held the same flags."
                   : "The game's pack folder is in step again: " + written.Count + " flag(s) written" + Named(written) + ", " + removed.Count + " removed" + Named(removed) + ".";
            return true;
        }
        catch (Exception e) when (FileTrouble(e))
        {
            Reload(rescan: false);
            status = "Copy stopped: " + e.Message + ". " + written.Count + " written" + Named(written) +
                     ", " + removed.Count + " removed" + Named(removed) + ".";
            return false;
        }
    }

    // the nations of a list, by name, the first five: what a copy wrote or deleted is said, not only counted
    string Named(List<string> ids) => ids.Count == 0 ? "" : " (" + string.Join(", ", ids.Take(5).Select(TitleOf)) + (ids.Count > 5 ? ", and " + (ids.Count - 5) + " more" : "") + ")";

    static string Size(long bytes) => bytes < 1024 ? bytes + " bytes" : bytes < 1024 * 1024 ? (bytes / 1024.0).ToString("0.#", System.Globalization.CultureInfo.InvariantCulture) + " KB"
                                                                         : (bytes / (1024.0 * 1024.0)).ToString("0.##", System.Globalization.CultureInfo.InvariantCulture) + " MB";

    // ---- the window ----

    internal static string HeaderText(string folder) =>
        "One flag picture per nation, kept in this pack: " + ShortPath(folder) + "\n" +
        "In the game a unit shows its owner's nation flag on its Flag part when its model was baked with the Model Factory's " +
        "\"Nation flag on the Flag part\" box. A nation without a picture leaves the flag as the bake made it.";

    /// <summary>A folder as the header shows it: forward slashes, and from "Assets/" on when it lies in this project.</summary>
    internal static string ShortPath(string folder)
    {
        string path = (folder ?? "").Replace('\\', '/');
        string project = (Application.dataPath ?? "").Replace('\\', '/');
        return project.Length > 0 && path.StartsWith(project + "/", StringComparison.OrdinalIgnoreCase) ? "Assets" + path.Substring(project.Length) : path;
    }

    void OnGUI()
    {
        if (nations == null) Reload(rescan: false);
        EditorGUILayout.HelpBox(HeaderText(repoDir), MessageType.Info);
        Toolbar();
        GameLine();
        // what the last action did, ABOVE the list: under it, a long list of stray files could push it out of the window
        if (!string.IsNullOrEmpty(status)) EditorGUILayout.HelpBox(status, MessageType.None);
        using (new EditorGUILayout.HorizontalScope())
        {
            List();
            GUILayout.Space(6f);
            Detail();
        }
        if (strangers.Count > 0) EditorGUILayout.HelpBox(StrangersText(strangers), MessageType.Warning);
    }

    /// <summary>The line about the files in the flags folder that are no flag: the first six by name, the rest counted, so it stays two lines.</summary>
    internal static string StrangersText(IReadOnlyList<string> names) =>
        "In the flags folder, and no nation's flag (a flag is '<nation id>.png' with a picture in it): " + string.Join(", ", names.Take(6)) +
        (names.Count > 6 ? ", and " + (names.Count - 6) + " more" : "") + ". They are left alone.";

    void Toolbar()
    {
        using (new EditorGUILayout.HorizontalScope())
        {
            GUILayout.Label(new GUIContent("Search", "Words of a nation's name in the game, or of its id. 'dutch' finds Civilization_Era4_Holland."), GUILayout.Width(46));
            search = EditorGUILayout.TextField(search, GUILayout.MinWidth(80));
            filter = EditorGUILayout.Popup(filter, FilterNames, GUILayout.Width(118));
            GUILayout.Label(FlagCount + " of " + nations.Count + " have a flag", EditorStyles.miniLabel, GUILayout.Width(118));
            if (GUILayout.Button(new GUIContent("Refresh", "Read the flags folder again, and the project's nation definitions. (The names in the game are read once per editor session.)"), GUILayout.Width(62))) Reload(rescan: true);
        }
    }

    void GameLine()
    {
        using (new EditorGUILayout.HorizontalScope())
        {
            if (gameProblem != null)
                GUILayout.Label("The game's pack folder could not be compared: " + gameProblem, EditorStyles.wordWrappedMiniLabel);
            else if (!GameFound)
                GUILayout.Label("The game's BepInEx/config folder was not found: the flags are kept in the pack only.", EditorStyles.miniLabel);
            else if (GamePending == 0)
                GUILayout.Label("The game's pack folder holds the same flags.", EditorStyles.miniLabel);
            else
            {
                GUILayout.Label("The game's pack folder differs: " + gameToWrite.Count + " flag(s) to write, " + gameToRemove.Count + " to remove.", EditorStyles.miniLabel);
                if (GUILayout.Button(new GUIContent("Copy to the game", "Make the game's haf_packs/<pack>/flags hold the flags of this pack: write what differs, and DELETE there the nation flags this pack does not have (" +
                        (gameToRemove.Count == 0 ? "none now" : string.Join(", ", gameToRemove.Take(5).Select(TitleOf)) + (gameToRemove.Count > 5 ? ", ..." : "")) + "). Other files there are left alone."), GUILayout.Width(118))) { CopyToGame(); GUIUtility.ExitGUI(); }
            }
            GUILayout.FlexibleSpace();
        }
    }

    void List()
    {
        // The list takes the width the detail pane leaves. No MinWidth here: a layout group given one stays AT it (the first
        // pictures of the window showed the list at its least and the rest of the window empty); the window's minSize is the limit.
        using (var view = new EditorGUILayout.ScrollViewScope(listScroll, GUILayout.ExpandWidth(true)))
        {
            listScroll = view.scrollPosition;
            var visible = Visible();
            if (visible.Count == 0) GUILayout.Label(nations.Count == 0 ? "No nation is known." : "No nation matches.", EditorStyles.miniLabel);
            int era = int.MinValue; bool open = true;
            foreach (string id in visible)
            {
                if (R.EraOf(id) != era)
                {
                    era = R.EraOf(id);
                    int inEra = visible.Count(x => R.EraOf(x) == era), withFlag = visible.Count(x => R.EraOf(x) == era && HasFlag(x));
                    bool was = !closedEras.Contains(era);
                    open = EditorGUILayout.Foldout(was, R.EraTitle(era) + "   (" + withFlag + " of " + inEra + " with a flag)", true);
                    if (open != was) { if (open) closedEras.Remove(era); else closedEras.Add(era); }
                }
                if (open) Row(id);
            }
        }
    }

    void Row(string id)
    {
        Rect row = GUILayoutUtility.GetRect(100f, RowHeight, GUILayout.ExpandWidth(true));
        var e = Event.current;
        if (e.type == EventType.Repaint)
        {
            if (id == selected) EditorGUI.DrawRect(row, new Color(0.24f, 0.37f, 0.59f, 0.85f));
            var thumb = new Rect(row.x + 18f, row.y + 3f, 36f, RowHeight - 6f);
            // a flag is decoded when its row is first IN VIEW, not for the whole list at the first draw
            bool inView = row.yMax >= listScroll.y - RowHeight && row.y <= listScroll.y + position.height;
            var picture = inView || pictures.ContainsKey(id) ? PictureOf(id) : null;
            if (picture != null) GUI.DrawTexture(thumb, picture, ScaleMode.ScaleToFit);
            else if (HasFlag(id) && inView) GUI.Label(thumb, "?", EditorStyles.centeredGreyMiniLabel);   // a file that is no picture
            else if (!HasFlag(id)) EditorGUI.DrawRect(new Rect(thumb.x, thumb.y + thumb.height - 1f, thumb.width, 1f), new Color(0.5f, 0.5f, 0.5f, 0.5f));
            GUI.Label(new Rect(row.x + 62f, row.y + 1f, row.width - 66f, 16f), unlisted.Contains(id) ? TitleOf(id) + "   (no nation this project lists)" : TitleOf(id), EditorStyles.label);
            GUI.Label(new Rect(row.x + 62f, row.y + 15f, row.width - 66f, 14f), id, EditorStyles.miniLabel);
        }
        else if (e.type == EventType.MouseDown && e.button == 0 && row.Contains(e.mousePosition)) { selected = id; GUI.FocusControl(null); e.Use(); Repaint(); }
        Dropped(row, id);
    }

    // one PNG, JPG or WebP dragged from the file manager onto a nation becomes its flag
    void Dropped(Rect area, string id)
    {
        var e = Event.current;
        if ((e.type != EventType.DragUpdated && e.type != EventType.DragPerform) || !area.Contains(e.mousePosition)) return;
        string[] paths = DragAndDrop.paths;
        bool one = paths != null && paths.Length == 1 && (paths[0].EndsWith(".png", StringComparison.OrdinalIgnoreCase) ||
                   paths[0].EndsWith(".jpg", StringComparison.OrdinalIgnoreCase) || paths[0].EndsWith(".jpeg", StringComparison.OrdinalIgnoreCase) ||
                   paths[0].EndsWith(".webp", StringComparison.OrdinalIgnoreCase));
        DragAndDrop.visualMode = one ? DragAndDropVisualMode.Copy : DragAndDropVisualMode.Rejected;
        if (e.type == EventType.DragPerform && one)
        {
            DragAndDrop.AcceptDrag(); selected = id; e.Use();
            Assign(id, paths[0]);
            GUIUtility.ExitGUI();   // the folders were read again and the project refreshed: this pass's layout is no longer the window's
        }
        e.Use();
    }

    void Detail()
    {
        using (new EditorGUILayout.VerticalScope(GUILayout.Width(DetailWidth)))
        {
            if (string.IsNullOrEmpty(selected))
            {
                GUILayout.Label("Select a nation on the left.", EditorStyles.wordWrappedMiniLabel);
                GUILayout.Label("Its flag is one picture, a PNG, a JPG or a WebP. Choose it here, or drag the file onto the nation.", EditorStyles.wordWrappedMiniLabel);
                return;
            }
            GUILayout.Label(TitleOf(selected), EditorStyles.boldLabel);
            EditorGUILayout.SelectableLabel(selected, EditorStyles.miniLabel, GUILayout.Height(14f));
            Rect box = GUILayoutUtility.GetRect(DetailWidth - 12f, 160f, GUILayout.ExpandWidth(false));
            if (Event.current.type == EventType.Repaint)
            {
                EditorGUI.DrawRect(box, new Color(0.16f, 0.16f, 0.16f, 1f));
                var picture = PictureOf(selected);
                if (picture != null) GUI.DrawTexture(new Rect(box.x + 4f, box.y + 4f, box.width - 8f, box.height - 8f), picture, ScaleMode.ScaleToFit);
                else GUI.Label(box, HasFlag(selected) ? "the file is no picture" : "no flag", EditorStyles.centeredGreyMiniLabel);
            }
            Dropped(box, selected);
            if (flags.TryGetValue(selected, out var entry))
            {
                var picture = PictureOf(selected);
                GUILayout.Label((picture != null ? picture.width + " x " + picture.height + ", " : "") + Size(entry.Bytes), EditorStyles.miniLabel);
                if (picture != null && Mathf.Max(picture.width, picture.height) > R.MaxSide)
                    GUILayout.Label("Larger than " + R.MaxSide + " pixels: it was put in the folder by hand. Choose it here to store it scaled.", EditorStyles.wordWrappedMiniLabel);
                if (unlisted.Contains(selected))
                    GUILayout.Label("No nation of the game or of this project has this id. A misspelt file name? Remove it, or leave it for a mod that defines the nation.", EditorStyles.wordWrappedMiniLabel);
            }
            else GUILayout.Label("No flag picture for this nation.", EditorStyles.miniLabel);
            using (new EditorGUILayout.HorizontalScope())
            {
                if (GUILayout.Button(new GUIContent(HasFlag(selected) ? "Choose another…" : "Choose image…",
                        "A PNG, JPG or WebP. Stored in the pack as a PNG; a picture with a side over " + R.MaxSide + " pixels is scaled down to it.")))
                {
                    string picked = PickImpl("Flag of " + TitleOf(selected), lastFolder);
                    if (!string.IsNullOrEmpty(picked)) Assign(selected, picked);
                    GUIUtility.ExitGUI();
                }
                using (new EditorGUI.DisabledScope(!HasFlag(selected)))
                    if (GUILayout.Button(new GUIContent("Remove", "Delete this nation's flag from the pack and from the game's copy. Asks first."), GUILayout.Width(70f))) { Remove(selected); GUIUtility.ExitGUI(); }
            }
        }
    }
}
