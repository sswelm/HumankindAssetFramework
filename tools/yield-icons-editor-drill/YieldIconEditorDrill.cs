using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using UnityEditor;
using UnityEngine;

// Drives the real Yield Icons window (Tools > HAF > Yield Icons) in a temporary Unity project: read, edit, save,
// pictures, the preview, a file that changed under the window. Every saved file is read back by the PLUGIN's build of
// the rules, from the plugin DLL in Assets/Plugins (the window runs the editor's build of the same source): what the
// game will make of the file. The game's config folder is a temp folder, set through the window's seam and never
// through EditorPrefs. No button is clicked: the window's own methods are called, and its OnGUI is drawn between the
// steps (an exception in it fails the drill).
public static class YieldIconEditorDrill
{
    static string output, config, picture;
    static readonly System.Text.StringBuilder log = new System.Text.StringBuilder();
    static readonly List<string> errors = new List<string>();
    static int failed, step, draws, checks;
    static double deadline;
    static YieldIconEditorWindow window;
    static bool confirm;
    static string nowhere;
    static int asked;

    static void Check(string name, bool ok, string detail = "")
    {
        checks++;
        log.AppendLine((ok ? "PASS " : "FAIL ") + name + (ok || detail == "" ? "" : "   [" + detail + "]"));
        if (!ok) failed++;
    }

    static string FilePath => Path.Combine(config, "haf_yield_icons.json");
    static string Folder => Path.Combine(config, "haf_yield_icons");

    // ---- the plugin's build of the rules: what the game reads ----

    static Type PluginType(string name) => Assembly.Load("HumankindAssetFramework").GetType("HumankindAssetFramework." + name, true);

    // the settings as the plugin read them, as the plugin would write them; "PROBLEM ..." in front when it left something out
    static string PluginReads(string path)
    {
        const BindingFlags any = BindingFlags.Static | BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
        var loaded = PluginType("YieldIconFile").GetMethod("Load", any, null, new[] { typeof(string) }, null).Invoke(null, new object[] { path });
        var settings = loaded.GetType().GetField("Settings", any).GetValue(loaded);
        var problems = (System.Collections.ICollection)loaded.GetType().GetField("Problems", any).GetValue(loaded);
        var error = loaded.GetType().GetField("Error", any).GetValue(loaded);
        string json = (string)PluginType("YieldIconRules").GetMethod("ToJson", any).Invoke(null, new[] { settings });
        return (error != null ? "ERROR " : "") + (problems.Count > 0 ? "PROBLEM " : "") + json;
    }

    static string EditorWrites() => HumankindAssetFramework.YieldIconRules.ToJson(window.live);

    // ---- pictures to work with ----

    // a disc of one colour on nothing, the way a yield's picture is painted
    static void Disc(string path, int size, Color32 colour)
    {
        var t = new Texture2D(size, size, TextureFormat.RGBA32, false);
        var px = new Color32[size * size];
        float r = size * 0.42f, c = (size - 1) / 2f;
        for (int y = 0; y < size; y++)
            for (int x = 0; x < size; x++)
                px[y * size + x] = (x - c) * (x - c) + (y - c) * (y - c) <= r * r ? colour : new Color32(0, 0, 0, 0);
        t.SetPixels32(px);
        Directory.CreateDirectory(Path.GetDirectoryName(path));
        File.WriteAllBytes(path, t.EncodeToPNG());
        UnityEngine.Object.DestroyImmediate(t);
    }

    static readonly string[] Yields = { "Food", "Industry", "Money", "Science", "Influence", "PublicOrder", "Faith" };

    static int Opaque(Texture2D t, Func<Color32, bool> which = null)
    {
        if (t == null) return -1;
        int n = 0;
        foreach (var p in t.GetPixels32()) if (p.a > 128 && (which == null || which(p))) n++;
        return n;
    }

    static bool Red(Color32 p) => p.r > 180 && p.g < 90 && p.b < 90;
    static bool White(Color32 p) => p.r > 230 && p.g > 230 && p.b > 230;

    public static void Run()
    {
        var args = Environment.GetCommandLineArgs();
        output = args[Array.IndexOf(args, "-hafYieldOutput") + 1];
        config = args[Array.IndexOf(args, "-hafYieldConfig") + 1];
        picture = Array.IndexOf(args, "-hafYieldPicture") >= 0 ? args[Array.IndexOf(args, "-hafYieldPicture") + 1] : null;
        try
        {
            Directory.CreateDirectory(config);
            YieldIconEditorWindow.ConfigDirImpl = () => config;                 // before the window reads anything
            YieldIconEditorWindow.ConfirmImpl = (title, text) => { asked++; return confirm; };
            Application.logMessageReceived += (msg, stack, type) =>
            {
                if (type == LogType.Error || type == LogType.Exception || type == LogType.Assert) errors.Add(type + ": " + msg);
            };
            window = ScriptableObject.CreateInstance<YieldIconEditorWindow>();   // OnEnable reads the file and the pictures
            window.position = new Rect(80, 80, 640, picture != null ? 1180 : 760);   // a picture shows every part unfolded
            if (picture != null) typeof(YieldIconEditorWindow).GetField("showLook", BindingFlags.Instance | BindingFlags.NonPublic).SetValue(window, true);
            window.ShowUtility();
            if (picture != null) window.position = new Rect(80, 40, 640, 980);
            deadline = EditorApplication.timeSinceStartup + 90;
            EditorApplication.update += Step;
        }
        catch (Exception ex) { Finish(ex); }
    }

    // one full IMGUI pass of the real OnGUI; an exception inside it reaches the log hook above
    static bool Drawn()
    {
        if (draws >= 2) { draws = 0; return true; }
        window.SendEvent(new Event { type = EventType.Layout });
        window.SendEvent(new Event { type = EventType.Repaint });
        draws++; window.Repaint();
        return false;
    }

    static void Step()
    {
        try
        {
            if (EditorApplication.timeSinceStartup > deadline) throw new TimeoutException("the window drill did not finish (step " + step + ")");
            if (!Drawn()) return;
            var c = window.live.Clusters;
            switch (step++)
            {
                case 0:
                    Check("opens without a file: everything off, nothing to save", !window.live.Enabled && !c.Enabled && !c.Shader && !window.Dirty);
                    Check("opening wrote nothing to the game's folder", Directory.GetFileSystemEntries(config).Length == 0, string.Join(",", Directory.GetFileSystemEntries(config)));
                    Check("without pictures the preview is still painted: one cell an amount up to 5", window.PreviewCount == 5, window.PreviewCount + " cells; " + window.previewNote);
                    window.live.Enabled = true; c.Enabled = true; c.Max = 4; c.IconSize = 0.5f; c.Spread = 1.1f; c.Outline = 0.03f;
                    c.Shader = true; c.Stand = 0.75f; c.BigSize = 0.9f; c.NumberSize = 0.35f;
                    window.live.SheetScale = 2;
                    window.live.Look["discRadius"] = new[] { 0.06f };
                    window.live.Look["numberPosition"] = new[] { 2.5f, 0.4f };
                    window.live.Look["discColour"] = new[] { 0.1f, 0.2f, 0.3f, 1f };
                    Check("an edit makes the window unsaved", window.Dirty);
                    break;
                case 1:
                {
                    string wrote = EditorWrites();
                    bool saved = window.Save();
                    Check("save: the file is written and the window is saved", saved && File.Exists(FilePath) && !window.Dirty, window.status);
                    Check("save: the plugin's build reads the file as the settings the window held, nothing left out",
                          File.Exists(FilePath) && PluginReads(FilePath) == wrote, File.Exists(FilePath) ? PluginReads(FilePath) : "no file");
                    Check("save: the settings are the ones set (not the defaults read back)",
                          wrote.Contains("\"max\": 4") && wrote.Contains("\"stand\": 0.75") && wrote.Contains("\"sheetScale\": 2") && wrote.Contains("\"discRadius\": 0.06"), wrote);
                    Check("save: no backup of a file that did not exist", !File.Exists(FilePath + ".bak"));
                    Check("save: nothing asked", asked == 0, asked + " question(s)");
                    break;
                }
                case 2:
                {
                    // the window's own Save is not "another writer": the next Save goes through without a question
                    c.Max = 3; asked = 0;
                    string again = EditorWrites();
                    Check("a second save after the first: written, nothing asked, no backup", window.Save() && asked == 0 && PluginReads(FilePath) == again && !File.Exists(FilePath + ".bak"), asked + " question(s); " + window.status);
                    c = window.live.Clusters; c.Max = 4;
                    Check("... and a third", window.Save() && asked == 0 && window.live.Clusters.Max == 4);
                    // seven pictures of the author's
                    for (int t = 0; t < Yields.Length; t++) Disc(Path.Combine(Folder, Yields[t] + ".png"), 256, t == 0 ? new Color32(220, 30, 30, 255) : new Color32(40, 90, (byte)(100 + t * 20), 255));
                    window.ReadPictures();
                    break;
                }
                case 3:
                {
                    Check("pictures: the preview is painted for them, the clusters up to 4 and the single icon", window.PaintPreview() && window.PreviewCount == 5, window.PreviewCount + " cells; " + window.previewNote);
                    int one = Opaque(window.PreviewTexture(0), Red), three = Opaque(window.PreviewTexture(2), Red), big = Opaque(window.PreviewTexture(4), Red);
                    Check("preview: Food's own picture is what is painted (red), more of it for three icons than for one", one > 500 && three > one * 2, one + " / " + three);
                    Check("preview: the single icon is larger than a cluster's icon", big > one * 2, big + " against " + one);
                    Check("preview: the amount is written over the single icon (white digits, none on a cluster)",
                          Opaque(window.PreviewTexture(4), White) > 200 && Opaque(window.PreviewTexture(0), White) == 0,
                          Opaque(window.PreviewTexture(4), White) + " / " + Opaque(window.PreviewTexture(0), White));
                    break;
                }
                case 4:
                {
                    if (picture != null) Picture(picture);   // the window as the draws since the last step left it: pictures, clusters, HAF's shader
                    c.Shader = false;
                    Check("preview: without HAF's shader there is no single icon", window.PaintPreview() && window.PreviewCount == 4, window.PreviewCount + " cells");
                    c.Shader = true;
                    string fileBefore = Convert.ToBase64String(File.ReadAllBytes(FilePath));
                    // a picture chosen for a yield
                    Disc(Path.Combine(config, "elsewhere", "mine.png"), 128, new Color32(250, 250, 250, 255));
                    Check("choose: a picture is not copied over an existing one without a yes", !window.SetPicture(0, Path.Combine(config, "elsewhere", "mine.png"), false)
                          && new FileInfo(Path.Combine(Folder, "Food.png")).Length != new FileInfo(Path.Combine(config, "elsewhere", "mine.png")).Length);
                    Check("choose: with a yes the picture is in the icon folder under the yield's name", window.SetPicture(0, Path.Combine(config, "elsewhere", "mine.png"), true)
                          && new FileInfo(Path.Combine(Folder, "Food.png")).Length == new FileInfo(Path.Combine(config, "elsewhere", "mine.png")).Length, window.status);
                    Check("choose: the settings file is untouched and the window is still saved", !window.Dirty && Convert.ToBase64String(File.ReadAllBytes(FilePath)) == fileBefore);
                    break;
                }
                case 5:
                {
                    Check("choose: the preview shows the new picture", window.PaintPreview() && Opaque(window.PreviewTexture(0), Red) == 0 && Opaque(window.PreviewTexture(0), White) > 500,
                          Opaque(window.PreviewTexture(0), Red) + " red, " + Opaque(window.PreviewTexture(0), White) + " white");
                    // the game's dialog saves the same file while this window is open, with nothing unsaved here
                    File.WriteAllText(FilePath, "{\"enabled\":true,\"clusters\":{\"enabled\":true,\"max\":2}}");
                    window.CheckFile();
                    Check("changed outside, nothing unsaved here: read again", window.live.Clusters.Max == 2 && !window.Dirty, "max " + window.live.Clusters.Max + "; " + window.status);
                    break;
                }
                case 6:
                {
                    // ... and with something unsaved here
                    c.Max = 5;
                    string outside = "{\"enabled\":false,\"clusters\":{\"enabled\":true,\"max\":3}}";
                    File.WriteAllText(FilePath, outside);
                    window.CheckFile();
                    Check("changed outside, unsaved here: the changes here stay", window.live.Clusters.Max == 5 && window.Dirty);
                    confirm = false; asked = 0;
                    Check("changed outside: Save asks, and without a yes writes nothing", !window.Save() && asked == 1 && File.ReadAllText(FilePath) == outside, asked + " question(s); " + window.status);
                    confirm = true;
                    string wrote = EditorWrites();
                    Check("changed outside: with a yes the window's settings are written", window.Save() && PluginReads(FilePath) == wrote, window.status);
                    Check("changed outside: the other writer's file is kept as .bak", File.Exists(FilePath + ".bak") && File.ReadAllText(FilePath + ".bak") == outside);
                    break;
                }
                case 7:
                {
                    // a file with an entry the rules do not know: used without it, said, and kept at the first Save
                    string typo = "{\"enabled\":true,\"clusters\":{\"enabled\":true,\"max\":3,\"iconSise\":0.5}}";
                    File.WriteAllText(FilePath, typo);
                    File.Delete(FilePath + ".bak");
                    window.Reload();
                    Check("a file with an unknown entry: read without it", window.live.Clusters.Max == 3 && !window.Dirty, "max " + window.live.Clusters.Max);
                    window.live.Clusters.Max = 1;
                    asked = 0;
                    Check("a file with an unknown entry: Save keeps it as .bak, without asking", window.Save() && asked == 0 && File.Exists(FilePath + ".bak") && File.ReadAllText(FilePath + ".bak") == typo, window.status);
                    window.live.Clusters.Max = 2;
                    Check("a file with an unknown entry: the next Save leaves that backup alone", window.Save() && File.ReadAllText(FilePath + ".bak") == typo, window.status);
                    break;
                }
                case 8:
                {
                    // text that is no JSON: nothing of it is used, and it is not lost at Save
                    File.WriteAllText(FilePath, "enabled = yes");
                    File.Delete(FilePath + ".bak");
                    window.Reload();
                    Check("a file that is not JSON: the defaults, and said", !window.live.Enabled && !window.Dirty);
                    window.live.Enabled = true;
                    Check("a file that is not JSON: Save keeps it as .bak", window.Save() && File.ReadAllText(FilePath + ".bak") == "enabled = yes" && PluginReads(FilePath).Contains("\"enabled\": true"), window.status);
                    break;
                }
                case 9:
                {
                    // the folder setting: a relative path is taken from the game's config folder; the game's own icon shows when it was exported
                    Disc(Path.Combine(config, "other", "Money.png"), 128, new Color32(220, 30, 30, 255));
                    Disc(Path.Combine(config, "other", "game", "Food.png"), 128, new Color32(250, 250, 250, 255));
                    window.live.IconFolder = "other";
                    window.ReadPictures();
                    break;
                }
                case 10:
                {
                    Check("icon folder: a relative path is taken from the config folder", string.Equals(Path.GetFullPath(window.IconFolder), Path.GetFullPath(Path.Combine(config, "other")), StringComparison.OrdinalIgnoreCase), window.IconFolder);
                    window.live.Clusters.Enabled = true; window.live.Clusters.Shader = false; window.live.Clusters.Max = 2;
                    var k = typeof(YieldIconEditorWindow).GetField("previewYield", BindingFlags.Instance | BindingFlags.NonPublic);
                    k.SetValue(window, 2);   // Money: the author's file in the other folder
                    Check("icon folder: the picture found there is painted", window.PaintPreview() && Opaque(window.PreviewTexture(0), Red) > 500, Opaque(window.PreviewTexture(0), Red) + " red");
                    k.SetValue(window, 0);   // Food: no file of the author's there, the game's exported icon
                    Check("icon folder: a yield without a file shows the game's exported icon", window.PaintPreview() && Opaque(window.PreviewTexture(0), White) > 500, Opaque(window.PreviewTexture(0), White) + " white");
                    k.SetValue(window, 1);   // Industry: nothing at all
                    Check("icon folder: a yield with neither is painted empty and said", window.PaintPreview() && Opaque(window.PreviewTexture(0)) == 0 && window.previewNote.Contains("No picture"), window.previewNote);
                    break;
                }
                case 11:
                {
                    // a file that cannot be read at all (not UTF-8): the defaults, said, and not lost at Save
                    window.Reload();
                    var broken = new byte[] { (byte)'{', (byte)'"', (byte)'x', (byte)'"', (byte)':', (byte)'"', 0xe9, (byte)'"', (byte)'}' };
                    File.WriteAllBytes(FilePath, broken);
                    File.Delete(FilePath + ".bak");
                    int before = errors.Count;
                    window.Reload();
                    bool said = errors.Count == before + 1 && errors[errors.Count - 1].Contains("could not be read");
                    if (said) errors.RemoveAt(errors.Count - 1);   // the one error this step is about
                    Check("a file that cannot be read: the defaults, and an error that says so", said && !window.live.Enabled && !window.Dirty, string.Join(" | ", errors));
                    window.live.Enabled = true; asked = 0;
                    Check("a file that cannot be read: Save keeps its bytes as .bak, without asking",
                          window.Save() && asked == 0 && File.Exists(FilePath + ".bak") && Convert.ToBase64String(File.ReadAllBytes(FilePath + ".bak")) == Convert.ToBase64String(broken), window.status);
                    break;
                }
                case 12:
                {
                    // what Unity builds anew (a script compile, Play mode) keeps the unsaved changes; with none, nothing is kept
                    const BindingFlags inst = BindingFlags.Instance | BindingFlags.NonPublic;
                    Action again = () => { typeof(YieldIconEditorWindow).GetMethod("OnDisable", inst).Invoke(window, null); typeof(YieldIconEditorWindow).GetMethod("OnEnable", inst).Invoke(window, null); };
                    again();
                    Check("built anew with nothing unsaved: the file's settings, nothing kept", !window.Dirty && window.live.Enabled && !window.hasUnsavedChanges);
                    window.live.Clusters.Enabled = true; window.live.Clusters.Max = 2; window.live.Look["discRadius"] = new[] { 0.07f };
                    string held = EditorWrites();
                    again();
                    Check("built anew with unsaved changes: they are still there, still unsaved, and the file is untouched",
                          window.Dirty && window.hasUnsavedChanges && EditorWrites() == held && !PluginReads(FilePath).Contains("\"max\": 2"), window.status);
                    // ... and when the file changed meanwhile, Save asks
                    typeof(YieldIconEditorWindow).GetMethod("OnDisable", inst).Invoke(window, null);
                    File.WriteAllText(FilePath, "{\"enabled\":false}");
                    typeof(YieldIconEditorWindow).GetMethod("OnEnable", inst).Invoke(window, null);
                    confirm = false; asked = 0;
                    Check("built anew over a file that changed meanwhile: the changes are kept and Save asks", window.Dirty && EditorWrites() == held && !window.Save() && asked == 1, asked + " question(s); " + window.status);
                    window.Reload();
                    break;
                }
                case 13:
                {
                    // the game's config folder is not there: nothing is made in its place, by Save, by a picture or by a draw
                    nowhere = Path.Combine(config, "nowhere");
                    string gone = nowhere;
                    YieldIconEditorWindow.ConfigDirImpl = () => gone;
                    window.live.Enabled = !window.live.Enabled;
                    Check("no config folder: Save refuses and makes none", !window.Save() && !Directory.Exists(nowhere) && window.status.StartsWith("NOT saved"), window.status);
                    Check("no config folder: a picture is not copied and no folder is made for it", !window.SetPicture(0, Path.Combine(config, "elsewhere", "mine.png"), true) && !Directory.Exists(nowhere), window.status);
                    break;   // the window is drawn in this state before the next step
                }
                case 14:
                {
                    Check("no config folder: drawing the window makes none", !Directory.Exists(nowhere));
                    string real = config;
                    YieldIconEditorWindow.ConfigDirImpl = () => real;
                    window.Reload();
                    break;
                }
                case 15:
                {
                    // A different config folder is a different target even when both files have the same bytes.
                    string second = Path.Combine(config, "second-config");
                    Directory.CreateDirectory(second);
                    string target = Path.Combine(second, "haf_yield_icons.json");
                    File.Copy(FilePath, target, true);
                    string original = File.ReadAllText(target);
                    window.live.Enabled = !window.live.Enabled;
                    string held = EditorWrites();
                    YieldIconEditorWindow.ConfigDirImpl = () => second;
                    window.CheckFile();
                    confirm = false; asked = 0;
                    Check("a different config folder with identical bytes: Save asks and Cancel leaves both files alone",
                          !window.Save() && asked == 1 && File.ReadAllText(target) == original && File.ReadAllText(FilePath) == original,
                          asked + " question(s); " + window.status);
                    const BindingFlags inst = BindingFlags.Instance | BindingFlags.NonPublic;
                    typeof(YieldIconEditorWindow).GetMethod("OnDisable", inst).Invoke(window, null);
                    typeof(YieldIconEditorWindow).GetMethod("OnEnable", inst).Invoke(window, null);
                    asked = 0;
                    Check("a config folder change still asks after the editor rebuilds the window",
                          window.Dirty && EditorWrites() == held && !window.Save() && asked == 1 && File.ReadAllText(target) == original,
                          asked + " question(s); " + window.status);
                    confirm = true; asked = 0;
                    Check("a config folder change with confirmation: saved to the new target and its original kept",
                          window.Save() && asked == 1 && PluginReads(target) == held && File.ReadAllText(target + ".bak") == original
                          && File.ReadAllText(FilePath) == original, window.status);
                    string real = config;
                    YieldIconEditorWindow.ConfigDirImpl = () => real;
                    window.Reload();
                    break;
                }
                case 16:
                {
                    // Defaults: the seven sliders back at HAF's starting values, the two boxes left alone
                    window.Reload();
                    var k = window.live.Clusters;
                    k.Enabled = true; k.Shader = true; k.Max = 2; k.IconSize = 0.6f; k.Spread = 1.3f; k.Outline = 0.07f; k.Stand = 0.25f; k.BigSize = 0.5f; k.NumberSize = 0.6f;
                    Check("defaults: moved sliders are saved as moved", window.Save() && PluginReads(FilePath).Contains("\"spread\": 1.3") && PluginReads(FilePath).Contains("\"max\": 2"), window.status);
                    window.ResetClusterSliders();
                    k = window.live.Clusters;
                    Check("defaults: the seven sliders are HAF's starting values, the two boxes stay, and it is unsaved until Save",
                          k.Enabled && k.Shader && k.Max == 5 && k.IconSize == 0.42f && k.Spread == 0.85f && k.Outline == 0.02f && k.Stand == 1f && k.BigSize == 0.8f && k.NumberSize == 0.4f
                          && window.Dirty && PluginReads(FilePath).Contains("\"spread\": 1.3"), window.status);
                    break;   // the window is drawn with the reset values before the next step
                }
                case 17:
                {
                    string wrote = EditorWrites();
                    Check("defaults: saved, the plugin's build reads the starting values with the boxes ticked",
                          window.Save() && PluginReads(FilePath) == wrote && wrote.Contains("\"spread\": 0.85") && wrote.Contains("\"max\": 5") && wrote.Contains("\"shader\": true"), wrote);
                    Check("defaults: the preview is painted for them (five clusters and the single icon)", window.PaintPreview() && window.PreviewCount == 6, window.PreviewCount + " cells");
                    break;
                }
                case 18:
                {
                    // Hover the editable controls themselves, away from their labels. Source scans cannot
                    // establish that Unity actually has a tooltip over a slider track or a colour swatch.
                    var probe = ScriptableObject.CreateInstance<YieldIconHelpProbeWindow>();
                    try
                    {
                        probe.Target = window;
                        probe.position = new Rect(80, 80, 640, 220);
                        probe.ShowUtility();
                        Check("help: hovering a cluster slider track", probe.Hover("cluster", new Vector2(300, 9)).Contains("Width of ONE icon"));
                        Check("help: hovering a cluster slider number field", probe.Hover("cluster", new Vector2(610, 9)).Contains("Width of ONE icon"));
                        Check("help: hovering a number slider", probe.Hover("iconSize", new Vector2(250, 9)).Contains("Width of the picture"));
                        Check("help: hovering a colour swatch", probe.Hover("discColour", new Vector2(240, 9)).Contains("soft edges"));
                        Check("help: hovering the X position slider", probe.Hover("numberPosition", new Vector2(250, 9)).Contains("Where the number sits"));
                        Check("help: hovering the Y position slider", probe.Hover("numberPosition", new Vector2(500, 9)).Contains("Where the number sits"));
                        Check("help: hovering the preview amount field", probe.Hover(null, new Vector2(610, 51)).Contains("The amount written"));
                    }
                    finally { probe.Close(); }
                    break;
                }
                default:
                    Check("no error or exception was logged while the window drew", errors.Count == 0, string.Join(" | ", errors));
                    EditorApplication.update -= Step; window.Close(); Finish(null);
                    break;
            }
        }
        catch (Exception ex) { EditorApplication.update -= Step; Finish(ex); }
    }

    // The window's own pixels, as the editor drew them (GUIView.GrabPixels, the editor's internal). For a person to
    // look at: no check reads it, and a failure to take it fails nothing.
    static void Picture(string path)
    {
        try
        {
            const BindingFlags any = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
            var view = typeof(EditorWindow).GetField("m_Parent", any).GetValue(window);
            float scale = EditorGUIUtility.pixelsPerPoint;
            int w = Mathf.RoundToInt(window.position.width * scale), h = Mathf.RoundToInt(window.position.height * scale);
            var target = new RenderTexture(w, h, 0, RenderTextureFormat.ARGB32, RenderTextureReadWrite.sRGB);
            view.GetType().GetMethod("GrabPixels", any).Invoke(view, new object[] { target, new Rect(0, 0, w, h) });
            var was = RenderTexture.active; RenderTexture.active = target;
            var copy = new Texture2D(w, h, TextureFormat.RGBA32, false);
            copy.ReadPixels(new Rect(0, 0, w, h), 0, 0);
            RenderTexture.active = was;
            // the view's rows come bottom first here: turned, so the picture reads as the window does
            var rows = copy.GetPixels32(); var turned = new Color32[rows.Length];
            for (int y = 0; y < h; y++) Array.Copy(rows, y * w, turned, (h - 1 - y) * w, w);
            copy.SetPixels32(turned); copy.Apply();
            File.WriteAllBytes(path, copy.EncodeToPNG());
            UnityEngine.Object.DestroyImmediate(copy); target.Release(); UnityEngine.Object.DestroyImmediate(target);
            log.AppendLine("      picture of the window: " + path + " (" + w + "x" + h + ")");
        }
        catch (Exception ex) { log.AppendLine("      no picture of the window: " + (ex.InnerException ?? ex).Message); }
    }

    static void Finish(Exception ex)
    {
        if (ex != null) { failed++; log.AppendLine("FAIL " + ex); }
        log.AppendLine("TOTAL checks " + checks + " failed " + failed);
        File.WriteAllText(output, log.ToString()); Debug.Log(log.ToString());
        EditorApplication.Exit(failed == 0 ? 0 : 1);
    }
}

// Invoke the production drawing methods in a small window so hover positions do not depend on scrolling,
// the settings file's status messages or whether the pictures are folded away in the main window.
public class YieldIconHelpProbeWindow : EditorWindow
{
    internal YieldIconEditorWindow Target;
    string key, tooltip = "";
    Vector2 mouse;

    internal string Hover(string lookKey, Vector2 point)
    {
        key = lookKey;
        mouse = point;
        if (key != null && key != "cluster")
        {
            var def = HumankindAssetFramework.YieldIconRules.Looks[HumankindAssetFramework.YieldIconRules.LookIndex(key)];
            Target.live.Look[key] = (float[])def.Bundle.Clone();
        }
        // Two passes settle GUILayout's rectangles for a different kind of control.
        for (int i = 0; i < 2; i++)
        {
            SendEvent(new Event { type = EventType.Layout, mousePosition = point });
            SendEvent(new Event { type = EventType.Repaint, mousePosition = point });
        }
        return tooltip;
    }

    void OnGUI()
    {
        if (Target == null) return;
        Event.current.mousePosition = mouse;
        const BindingFlags hidden = BindingFlags.Instance | BindingFlags.NonPublic;
        if (key == "cluster")
            typeof(YieldIconEditorWindow).GetMethod("SlideLabelled", BindingFlags.Static | BindingFlags.NonPublic)
                .Invoke(null, new object[] { "Icon size", YieldIconEditorHelp.IconSize, 0.42f, 0.15f, 0.7f });
        else if (key == null)
            typeof(YieldIconEditorWindow).GetMethod("PreviewRows", hidden).Invoke(Target, new object[] { Target.live.Clusters });
        else
        {
            var def = HumankindAssetFramework.YieldIconRules.Looks[HumankindAssetFramework.YieldIconRules.LookIndex(key)];
            typeof(YieldIconEditorWindow).GetMethod("LookRow", hidden).Invoke(Target, new object[] { def });
        }
        if (Event.current.type == EventType.Repaint) tooltip = GUI.tooltip ?? "";
    }
}
