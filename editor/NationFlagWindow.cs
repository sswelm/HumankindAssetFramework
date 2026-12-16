// NationFlagWindow.cs (HAF editor) - Tools > HAF > Nation Flags: one flag picture per nation, kept in the pack
// (2026-12-16; the rules and the reason are in NationFlagRules.cs, the files in NationFlagStore.cs).
//
// EVERY ACTION IS IMMEDIATE, like Unit Retexture and Sound Studio: choosing a picture writes it, Remove deletes it.
// There is no Save and so nothing unsaved to lose when the editor recompiles (which it does whenever a session
// saves under editor/). What survives a recompile by [SerializeField] is only what the user was looking at.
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
    internal static Func<string> LiveDirImpl = () => Directory.Exists(ModelRegistry.ConfigDir) ? Path.Combine(ModelRegistry.PackLiveDir, R.FolderName) : null;
    internal static Func<string, string, bool> ConfirmImpl = (title, text) => EditorUtility.DisplayDialog(title, text, "Remove", "Cancel");
    internal static Func<string, string, string> PickImpl = (title, folder) => EditorUtility.OpenFilePanelWithFilters(title, folder, new[] { "Pictures", "png,jpg,jpeg" });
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

    // ---- what was read ----
    List<string> nations;
    readonly Dictionary<string, string> titles = new Dictionary<string, string>(StringComparer.Ordinal);
    Dictionary<string, S.Entry> flags = new Dictionary<string, S.Entry>(StringComparer.Ordinal);
    readonly List<string> strangers = new List<string>();
    readonly List<string> gameToWrite = new List<string>(), gameToRemove = new List<string>();
    string repoDir = "", liveDir;
    internal string status = "";

    sealed class Shown { public Texture2D Texture; public DateTime WrittenUtc; public long Bytes; }
    readonly Dictionary<string, Shown> pictures = new Dictionary<string, Shown>(StringComparer.Ordinal);

    [MenuItem("Tools/HAF/Nation Flags")]
    static void Open() => GetWindow<NationFlagWindow>("Nation Flags").minSize = new Vector2(MinWidth, MinHeight);

    // Nothing is read here: the first OnGUI reads. A recompile runs OnEnable for every open window, drawn or not, and the
    // project's translations (48,000 lines) are not worth reading for a tab nobody is looking at.
    void OnEnable() => minSize = new Vector2(MinWidth, MinHeight);
    void OnDisable() => DropPictures();
    void OnFocus() { if (nations != null) Reload(rescan: false); }   // a file dropped into the folder by hand shows when the window is looked at again

    // ---- reading ----

    static List<string> foundCache;   // the project's own nation definitions: one scan per domain, or per Refresh

    static IEnumerable<string> FoundInProject()
    {
        var found = new List<string>();
        foreach (string guid in AssetDatabase.FindAssets("CivilizationDefinition"))
        {
            string path = AssetDatabase.GUIDToAssetPath(guid);
            if (path == null || !path.EndsWith(".asset", StringComparison.OrdinalIgnoreCase)) continue;
            foreach (var asset in AssetDatabase.LoadAllAssetsAtPath(path))
                if (asset != null && asset.GetType().Name == "FactionDefinition" && R.IsNationId(asset.name)) found.Add(asset.name);
        }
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
            nations = R.Nations(foundCache);
            foreach (string id in nations) if (!titles.ContainsKey(id)) titles[id] = TitleImpl(id) ?? R.PlainName(id);
            repoDir = RepoDirImpl() ?? "";
            liveDir = LiveDirImpl();
            strangers.Clear();
            flags = S.Read(repoDir, strangers);
            gameToWrite.Clear(); gameToRemove.Clear();
            if (liveDir != null) S.Compare(repoDir, liveDir, gameToWrite, gameToRemove);
            foreach (string id in pictures.Keys.ToList())
                if (!flags.TryGetValue(id, out var entry) || entry.WrittenUtc != pictures[id].WrittenUtc || entry.Bytes != pictures[id].Bytes) DropPicture(id);
            if (!string.IsNullOrEmpty(selected) && !nations.Contains(selected)) selected = "";
        }
        catch (Exception e) when (e is IOException || e is UnauthorizedAccessException)
        {
            if (nations == null) nations = R.Nations(null);
            status = "The flags folder could not be read: " + e.Message;
        }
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
        catch (Exception e) when (e is IOException || e is UnauthorizedAccessException) { if (texture != null) DestroyImmediate(texture); texture = null; }
        pictures[id] = new Shown { Texture = texture, WrittenUtc = entry.WrittenUtc, Bytes = entry.Bytes };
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
    internal bool GameFound => liveDir != null;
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
    /// (a JPG, a larger picture) as a PNG of the stored size. Written to the pack, then to the game's copy when the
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
            if (!IsPicture(bytes)) { status = "Not stored: " + Path.GetFileName(imagePath) + " is not a PNG or JPG picture."; return false; }
            source = new Texture2D(2, 2, TextureFormat.RGBA32, true) { hideFlags = HideFlags.HideAndDontSave };
            if (!source.LoadImage(bytes, false)) { status = "Not stored: " + Path.GetFileName(imagePath) + " could not be read as a picture."; return false; }
            R.Fit(source.width, source.height, out int width, out int height);
            bool asItIs = IsPng(bytes) && width == source.width && height == source.height;
            byte[] png = bytes;
            if (!asItIs)
            {
                scaled = width == source.width && height == source.height ? null : Scaled(source, width, height);
                png = (scaled ?? source).EncodeToPNG();
            }
            if (string.IsNullOrEmpty(repoDir)) { status = "Not stored: this project has no pack folder."; return false; }
            S.Put(repoDir, id, png);
            string where = "";
            if (liveDir != null)
            {
                try { S.Put(liveDir, id, png); where = "; copied to the game's pack folder"; }
                catch (Exception e) when (e is IOException || e is UnauthorizedAccessException) { where = "; NOT copied to the game's pack folder (" + e.Message + ")"; }
            }
            else where = "; the game was not found, so its pack folder has no copy";
            lastFolder = Path.GetDirectoryName(imagePath) ?? "";
            status = name + ": flag stored, " + width + " x " + height +
                     (width != source.width || height != source.height ? " (scaled down from " + source.width + " x " + source.height + ")" : "") +
                     (asItIs ? ", the file as it is" : ", as a PNG") + ", " + Size(png.LongLength) + where + ".";
            RefreshImpl();
            Reload(rescan: false);
            return true;
        }
        catch (Exception e) when (e is IOException || e is UnauthorizedAccessException) { status = "Not stored: " + e.Message; Reload(rescan: false); return false; }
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
                "This deletes " + R.FileOf(id) + " from the pack's flags folder" + (liveDir != null ? " and from the game's copy" : "") +
                ". The picture you chose it from is not touched.")) { status = "Nothing removed."; return false; }
        try
        {
            S.Remove(repoDir, id);
            string where = "";
            if (liveDir != null)
            {
                try { S.Remove(liveDir, id); }
                catch (Exception e) when (e is IOException || e is UnauthorizedAccessException) { where = " The game's copy could not be removed (" + e.Message + ")."; }
            }
            status = TitleOf(id) + ": flag removed." + where;
            RefreshImpl();
            Reload(rescan: false);
            return true;
        }
        catch (Exception e) when (e is IOException || e is UnauthorizedAccessException) { status = "Not removed: " + e.Message; Reload(rescan: false); return false; }
    }

    /// <summary>Brings the game's copy in step with the pack: writes what differs, removes nation flags the pack no longer has.</summary>
    internal bool CopyToGame()
    {
        if (liveDir == null) { status = "Not copied: the game's BepInEx/config folder was not found."; return false; }
        try
        {
            int changed = S.Mirror(repoDir, liveDir);
            status = changed == 0 ? "The game's pack folder already held the same flags." : "The game's pack folder is in step again: " + changed + " file(s) written or removed.";
            Reload(rescan: false);
            return true;
        }
        catch (Exception e) when (e is IOException || e is UnauthorizedAccessException) { status = "Not copied: " + e.Message; Reload(rescan: false); return false; }
    }

    static string Size(long bytes) => bytes < 1024 ? bytes + " bytes" : bytes < 1024 * 1024 ? (bytes / 1024.0).ToString("0.#", System.Globalization.CultureInfo.InvariantCulture) + " KB"
                                                                         : (bytes / (1024.0 * 1024.0)).ToString("0.##", System.Globalization.CultureInfo.InvariantCulture) + " MB";

    // ---- the window ----

    internal static string HeaderText(string folder) =>
        "One flag picture per nation, kept in this pack: " + ShortPath(folder) + "\n" +
        "The game does NOT show these flags yet: putting a nation's flag on a unit's Flag part is not built. Until it is, a Flag part " +
        "keeps its own picture, or takes the owner's colour under the Model Factory's box.";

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
        using (new EditorGUILayout.HorizontalScope())
        {
            List();
            GUILayout.Space(6f);
            Detail();
        }
        if (strangers.Count > 0)
            EditorGUILayout.HelpBox("In the flags folder, and no nation's flag (a flag is '<nation id>.png'): " + string.Join(", ", strangers) + ".", MessageType.Warning);
        if (!string.IsNullOrEmpty(status)) EditorGUILayout.HelpBox(status, MessageType.None);
    }

    void Toolbar()
    {
        using (new EditorGUILayout.HorizontalScope())
        {
            GUILayout.Label(new GUIContent("Search", "Words of a nation's name in the game, or of its id. 'dutch' finds Civilization_Era4_Holland."), GUILayout.Width(46));
            search = EditorGUILayout.TextField(search, GUILayout.MinWidth(80));
            filter = EditorGUILayout.Popup(filter, FilterNames, GUILayout.Width(118));
            GUILayout.Label(FlagCount + " of " + nations.Count + " have a flag", EditorStyles.miniLabel, GUILayout.Width(118));
            if (GUILayout.Button(new GUIContent("Refresh", "Read the flags folder again, and the project's nation definitions and their names."), GUILayout.Width(62))) Reload(rescan: true);
        }
    }

    void GameLine()
    {
        using (new EditorGUILayout.HorizontalScope())
        {
            if (liveDir == null)
                GUILayout.Label("The game's BepInEx/config folder was not found: the flags are kept in the pack only.", EditorStyles.miniLabel);
            else if (GamePending == 0)
                GUILayout.Label("The game's pack folder holds the same flags.", EditorStyles.miniLabel);
            else
            {
                GUILayout.Label("The game's pack folder differs: " + gameToWrite.Count + " flag(s) to write, " + gameToRemove.Count + " to remove.", EditorStyles.miniLabel);
                if (GUILayout.Button(new GUIContent("Copy to the game", "Make the game's haf_packs/<pack>/flags hold the flags of this pack: write what differs, remove nation flags this pack no longer has."), GUILayout.Width(118))) CopyToGame();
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
            var picture = PictureOf(id);
            if (picture != null) GUI.DrawTexture(thumb, picture, ScaleMode.ScaleToFit);
            else if (HasFlag(id)) GUI.Label(thumb, "?", EditorStyles.centeredGreyMiniLabel);   // a file that is no picture
            else EditorGUI.DrawRect(new Rect(thumb.x, thumb.y + thumb.height - 1f, thumb.width, 1f), new Color(0.5f, 0.5f, 0.5f, 0.5f));
            GUI.Label(new Rect(row.x + 62f, row.y + 1f, row.width - 66f, 16f), TitleOf(id), EditorStyles.label);
            GUI.Label(new Rect(row.x + 62f, row.y + 15f, row.width - 66f, 14f), id, EditorStyles.miniLabel);
        }
        else if (e.type == EventType.MouseDown && e.button == 0 && row.Contains(e.mousePosition)) { selected = id; GUI.FocusControl(null); e.Use(); Repaint(); }
        Dropped(row, id);
    }

    // one PNG or JPG dragged from the file manager onto a nation becomes its flag
    void Dropped(Rect area, string id)
    {
        var e = Event.current;
        if ((e.type != EventType.DragUpdated && e.type != EventType.DragPerform) || !area.Contains(e.mousePosition)) return;
        string[] paths = DragAndDrop.paths;
        bool one = paths != null && paths.Length == 1 && (paths[0].EndsWith(".png", StringComparison.OrdinalIgnoreCase) ||
                   paths[0].EndsWith(".jpg", StringComparison.OrdinalIgnoreCase) || paths[0].EndsWith(".jpeg", StringComparison.OrdinalIgnoreCase));
        DragAndDrop.visualMode = one ? DragAndDropVisualMode.Copy : DragAndDropVisualMode.Rejected;
        if (e.type == EventType.DragPerform && one) { DragAndDrop.AcceptDrag(); selected = id; Assign(id, paths[0]); }
        e.Use();
    }

    void Detail()
    {
        using (new EditorGUILayout.VerticalScope(GUILayout.Width(DetailWidth)))
        {
            if (string.IsNullOrEmpty(selected))
            {
                GUILayout.Label("Select a nation on the left.", EditorStyles.wordWrappedMiniLabel);
                GUILayout.Label("Its flag is one picture, a PNG or a JPG. Choose it here, or drag the file onto the nation.", EditorStyles.wordWrappedMiniLabel);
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
            }
            else GUILayout.Label("Keeps the unit's own flag picture.", EditorStyles.miniLabel);
            using (new EditorGUILayout.HorizontalScope())
            {
                if (GUILayout.Button(new GUIContent(HasFlag(selected) ? "Choose another…" : "Choose image…",
                        "A PNG or JPG. Stored in the pack as a PNG; a picture with a side over " + R.MaxSide + " pixels is scaled down to it.")))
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
