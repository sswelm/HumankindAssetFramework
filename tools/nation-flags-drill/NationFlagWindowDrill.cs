using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using UnityEditor;
using UnityEngine;
using R = NationFlagRules;

// Drives the real Nation Flags window (Tools > HAF > Nation Flags) in a temporary Unity project: choose, scale, refuse,
// search, remove, the game's copy, a recompile, the smallest window. The pack's flags folder and the game's are temp
// folders, set through the window's seams: nothing under the modding project or the Steam install is touched. No
// button is clicked: the window's own methods are called, and its OnGUI is drawn between the steps (an exception or an
// error in it fails the drill).
public static class NationFlagWindowDrill
{
    static string output, work, picture;
    static readonly System.Text.StringBuilder log = new System.Text.StringBuilder();
    static readonly List<string> errors = new List<string>();
    static int failed, step, draws, checks, asked, refreshed;
    static double deadline;
    static NationFlagWindow window;
    static bool confirm, gameFound = true;

    const string Dutch = "Civilization_Era4_Holland", Russia = "Civilization_Era5_RussianEmpire", Atlantis = "Civilization_Era4_Atlantis", Usa = "Civilization_Era6_USA";
    static string Pack => Path.Combine(work, "pack", "flags");
    static string Game => Path.Combine(work, "game", "haf_packs", "Drill", "flags");
    static string Source(string name) => Path.Combine(work, "pictures", name);

    static void Check(string name, bool ok, string detail = "")
    {
        checks++;
        log.AppendLine((ok ? "PASS " : "FAIL ") + name + (ok || detail == "" ? "" : "   [" + detail + "]"));
        if (!ok) failed++;
    }

    // three stripes top to bottom, the way a tricolour is painted
    static Texture2D Stripes(int width, int height, Color32 top, Color32 middle, Color32 bottom)
    {
        var t = new Texture2D(width, height, TextureFormat.RGBA32, false);
        var px = new Color32[width * height];
        for (int y = 0; y < height; y++)
        {
            var c = y >= 2 * height / 3 ? top : y >= height / 3 ? middle : bottom;   // row 0 is the bottom row
            for (int x = 0; x < width; x++) px[y * width + x] = c;
        }
        t.SetPixels32(px); t.Apply();
        return t;
    }

    static readonly Color32 Red = new Color32(174, 28, 40, 255), White = new Color32(255, 255, 255, 255), Blue = new Color32(33, 70, 139, 255);

    static void Write(string name, Texture2D t, bool jpg)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(Source(name)));
        File.WriteAllBytes(Source(name), jpg ? t.EncodeToJPG(95) : t.EncodeToPNG());
        UnityEngine.Object.DestroyImmediate(t);
    }

    static bool Near(Color32 a, Color32 b, int by) => Math.Abs(a.r - b.r) <= by && Math.Abs(a.g - b.g) <= by && Math.Abs(a.b - b.b) <= by;

    // the stored file read back as a picture: its size and the colour in the middle of each third
    static string Read(string path, out int width, out int height, out Color32 top, out Color32 middle, out Color32 bottom)
    {
        width = height = 0; top = middle = bottom = default;
        if (!File.Exists(path)) return "no file";
        byte[] bytes = File.ReadAllBytes(path);
        if (bytes.Length < 8 || bytes[0] != 0x89 || bytes[1] != 0x50 || bytes[2] != 0x4E || bytes[3] != 0x47) return "not a PNG";
        var t = new Texture2D(2, 2, TextureFormat.RGBA32, false);
        if (!t.LoadImage(bytes)) { UnityEngine.Object.DestroyImmediate(t); return "unreadable"; }
        width = t.width; height = t.height;
        top = t.GetPixel(width / 2, height * 5 / 6); middle = t.GetPixel(width / 2, height / 2); bottom = t.GetPixel(width / 2, height / 6);
        UnityEngine.Object.DestroyImmediate(t);
        return "";
    }

    static bool SameBytes(string a, string b) => File.Exists(a) && File.Exists(b) && File.ReadAllBytes(a).SequenceEqual(File.ReadAllBytes(b));
    static string[] Files(string folder) => Directory.Exists(folder) ? Directory.GetFiles(folder).Select(Path.GetFileName).OrderBy(x => x, StringComparer.Ordinal).ToArray() : new string[0];

    public static void Run()
    {
        var args = Environment.GetCommandLineArgs();
        output = args[Array.IndexOf(args, "-hafNationOutput") + 1];
        work = args[Array.IndexOf(args, "-hafNationWork") + 1];
        picture = Array.IndexOf(args, "-hafNationPicture") >= 0 ? args[Array.IndexOf(args, "-hafNationPicture") + 1] : null;
        try
        {
            Directory.CreateDirectory(work);
            Directory.CreateDirectory(Path.Combine(work, "game"));                    // the game is "found": its config folder exists
            NationFlagWindow.RepoDirImpl = () => Pack;                                 // before the window reads anything
            NationFlagWindow.LiveDirImpl = () => gameFound ? Game : null;
            NationFlagWindow.ConfirmImpl = (title, text) => { asked++; return confirm; };
            NationFlagWindow.PickImpl = (title, folder) => null;
            NationFlagWindow.FoundNationsImpl = () => new[] { Atlantis, Dutch, "not a nation" };   // a mod's own culture, a known one again, a stray
            NationFlagWindow.TitleImpl = id => id == Dutch ? "Dutch" : id == Russia ? "Russians" : null;
            NationFlagWindow.RefreshImpl = () => refreshed++;
            Application.logMessageReceived += (msg, stack, type) =>
            {
                if (type == LogType.Error || type == LogType.Exception || type == LogType.Assert) errors.Add(type + ": " + msg);
            };
            Write("dutch.png", Stripes(960, 640, Red, White, Blue), false);
            Write("russia.jpg", Stripes(2400, 1600, White, new Color32(0, 57, 166, 255), new Color32(213, 43, 30, 255)), true);
            Write("usa.png", Stripes(300, 200, Red, White, Red), false);
            File.WriteAllText(Source("text.png"), "this is a text file with a picture's name");
            window = ScriptableObject.CreateInstance<NationFlagWindow>();           // its first OnGUI reads the folders
            window.position = new Rect(80, 80, 760, 560);
            window.ShowUtility();
            deadline = EditorApplication.timeSinceStartup + 120;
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
            switch (step++)
            {
                case 0:
                    Check("opens on the game's 87 nations and the project's one, each once", window.Nations.Count == 88 && window.Nations.Distinct().Count() == 88 && window.Nations.Contains(Atlantis), window.Nations.Count + "");
                    Check("opens with no flag, nothing selected, nothing to say", window.FlagCount == 0 && window.Selected == "" && window.status == "", window.status);
                    Check("opening made no folder: not the pack's, not the game's", !Directory.Exists(Pack) && !Directory.Exists(Path.Combine(work, "game", "haf_packs")));
                    Check("a nation's name is the game's title where the project has one, else the id in words",
                          window.TitleOf(Dutch) == "Dutch" && window.TitleOf("Civilization_Era4_TokugawaShogunate") == "Tokugawa Shogunate" && window.TitleOf(Atlantis) == "Atlantis");
                    Check("the header says the game does not show the flags yet, and names the folder", NationFlagWindow.HeaderText(Pack).Contains("does NOT show these flags yet") &&
                          NationFlagWindow.HeaderText(Pack).Contains(Pack.Replace('\\', '/')), NationFlagWindow.HeaderText(Pack));
                    Check("a folder in this project is shown from Assets/ on, forward slashes", NationFlagWindow.ShortPath(Application.dataPath + "\\Pack\\Mine\\flags") == "Assets/Pack/Mine/flags",
                          NationFlagWindow.ShortPath(Application.dataPath + "\\Pack\\Mine\\flags"));
                    break;
                case 1:
                {
                    bool ok = window.Assign(Dutch, Source("dutch.png"));
                    string pack = Path.Combine(Pack, Dutch + ".png"), game = Path.Combine(Game, Dutch + ".png");
                    Check("a PNG within the limit is stored as the file it is", ok && SameBytes(pack, Source("dutch.png")), window.status);
                    Check("... and copied to the game's pack folder, the same bytes", SameBytes(game, pack) && window.GamePending == 0);
                    Check("... the nation has a flag, the count says one, the project was told to refresh", window.HasFlag(Dutch) && window.FlagCount == 1 && refreshed == 1, refreshed + "");
                    Check("... the status names the nation, the size and the game's copy", window.status.StartsWith("Dutch: flag stored, 960 x 640, the file as it is") && window.status.Contains("copied to the game's pack folder"), window.status);
                    var shown = window.PictureOf(Dutch);
                    string problem = Read(pack, out int w, out int h, out var top, out var middle, out var bottom);
                    Check("... the window holds a picture of it at its size; the stored file is the tricolour, red on top", shown != null && shown.width == 960 && shown.height == 640 &&
                          problem == "" && w == 960 && h == 640 && Near(top, Red, 1) && Near(middle, White, 1) && Near(bottom, Blue, 1), problem + " " + top + middle + bottom);
                    window.Selected = Dutch;
                    break;
                }
                case 2:
                {
                    bool ok = window.Assign(Russia, Source("russia.jpg"));
                    string pack = Path.Combine(Pack, Russia + ".png");
                    string problem = Read(pack, out int w, out int h, out var top, out var middle, out var bottom);
                    Check("a 2400 x 1600 JPG is stored as a PNG of 1024 x 683", ok && problem == "" && w == 1024 && h == 683, problem + " " + w + "x" + h + " " + window.status);
                    Check("... its stripes kept their colours and their order (white, blue, red from the top)",
                          Near(top, White, 6) && Near(middle, new Color32(0, 57, 166, 255), 6) && Near(bottom, new Color32(213, 43, 30, 255), 6), top + " " + middle + " " + bottom);
                    Check("... the status says it was scaled down and stored as a PNG", window.status.Contains("1024 x 683 (scaled down from 2400 x 1600), as a PNG"), window.status);
                    Check("... the game's copy is the stored PNG, not the JPG", SameBytes(Path.Combine(Game, Russia + ".png"), pack));
                    break;
                }
                case 3:
                {
                    var before = Files(Pack);
                    Check("a text file with a picture's name is refused by name", !window.Assign(Usa, Source("text.png")) && window.status.Contains("text.png is not a PNG or JPG picture"), window.status);
                    Check("a file that is not there is refused", !window.Assign(Usa, Source("missing.png")) && window.status.StartsWith("Not stored: no file at"), window.status);
                    Check("a name that is no nation's is refused, and nothing leaves the folder", !window.Assign("..\\escape", Source("usa.png")) && window.status.Contains("is no nation's id") && !File.Exists(Path.Combine(work, "pack", "escape.png")), window.status);
                    Check("the three refusals wrote nothing", Files(Pack).SequenceEqual(before) && !window.HasFlag(Usa), string.Join(",", Files(Pack)));
                    break;
                }
                case 4:
                    window.Search = "dutch";
                    Check("the search box finds a nation by its name in the game", window.Visible().SequenceEqual(new[] { Dutch }), string.Join(",", window.Visible()));
                    window.Search = ""; window.Filter = R.ShowWithFlag;
                    Check("'With a flag' shows the two", window.Visible().SequenceEqual(new[] { Dutch, Russia }), string.Join(",", window.Visible()));
                    window.Filter = R.ShowWithoutFlag;
                    Check("'Without a flag' shows the other 86", window.Visible().Count == 86 && !window.Visible().Contains(Dutch));
                    window.Search = "era4"; window.Filter = R.ShowWithFlag;
                    Check("the two together narrow the list", window.Visible().SequenceEqual(new[] { Dutch }));
                    window.Search = "zzz";   // drawn next with an empty list
                    break;
                case 5:
                    Check("an empty list is drawn without an error", errors.Count == 0, string.Join(" | ", errors));
                    window.Search = ""; window.Filter = R.ShowAll;
                    File.WriteAllBytes(Path.Combine(Pack, "Flag_of_Somewhere.png"), File.ReadAllBytes(Source("usa.png")));
                    File.WriteAllText(Path.Combine(Pack, Dutch + ".png.meta"), "meta");
                    window.Reload(rescan: false);
                    Check("a picture in the folder under another name is shown as a stranger and counts as no flag", window.Strangers.SequenceEqual(new[] { "Flag_of_Somewhere.png" }) && window.FlagCount == 2, string.Join(",", window.Strangers));
                    break;
                case 6:
                    File.Delete(Path.Combine(Game, Dutch + ".png"));
                    File.WriteAllBytes(Path.Combine(Game, Usa + ".png"), File.ReadAllBytes(Source("usa.png")));
                    File.WriteAllText(Path.Combine(Game, "readme.txt"), "not this window's");
                    window.Reload(rescan: false);
                    Check("the game's copy out of step is counted: one flag to write, one to remove", window.GamePending == 2, window.GamePending + "");
                    break;
                case 7:
                {
                    bool ok = window.CopyToGame();
                    Check("'Copy to the game' brings it in step", ok && window.GamePending == 0 && SameBytes(Path.Combine(Game, Dutch + ".png"), Path.Combine(Pack, Dutch + ".png")) &&
                          !File.Exists(Path.Combine(Game, Usa + ".png")), window.status);
                    Check("... and leaves what is not a nation's flag there", File.Exists(Path.Combine(Game, "readme.txt")));
                    Check("... and never writes the pack", Files(Pack).SequenceEqual(new[] { Dutch + ".png", Dutch + ".png.meta", Russia + ".png", "Flag_of_Somewhere.png" }.OrderBy(x => x, StringComparer.Ordinal)), string.Join(",", Files(Pack)));
                    break;
                }
                case 8:
                {
                    confirm = false; asked = 0;
                    Check("Remove asks, and 'Cancel' keeps the flag in both folders", !window.Remove(Dutch) && asked == 1 && window.HasFlag(Dutch) && File.Exists(Path.Combine(Game, Dutch + ".png")), window.status);
                    confirm = true;
                    bool ok = window.Remove(Dutch);
                    Check("Remove takes it out of the pack with its .meta, and out of the game's copy", ok && asked == 2 && !window.HasFlag(Dutch) &&
                          !File.Exists(Path.Combine(Pack, Dutch + ".png")) && !File.Exists(Path.Combine(Pack, Dutch + ".png.meta")) && !File.Exists(Path.Combine(Game, Dutch + ".png")), window.status);
                    Check("... the picture it was chosen from is still there", File.Exists(Source("dutch.png")));
                    Check("... the other nation's flag is untouched, the selection stays on the nation", window.HasFlag(Russia) && File.Exists(Path.Combine(Game, Russia + ".png")) && window.Selected == Dutch);
                    Check("a nation without a flag has nothing to remove and is not asked about", !window.Remove(Dutch) && asked == 2);
                    break;
                }
                case 9:
                {
                    gameFound = false; window.Reload(rescan: false);
                    var gameBefore = Files(Game);
                    bool ok = window.Assign(Usa, Source("usa.png"));
                    Check("with the game not found a flag is stored in the pack, and the status says the game has no copy", ok && window.HasFlag(Usa) && !window.GameFound &&
                          window.status.Contains("the game was not found, so its pack folder has no copy"), window.status);
                    Check("... the game's folder was not written", Files(Game).SequenceEqual(gameBefore));
                    Check("... 'Copy to the game' says why it cannot", !window.CopyToGame() && window.status.Contains("was not found"), window.status);
                    gameFound = true; window.Reload(rescan: false);
                    Check("the game found again: the new flag is counted as one to write", window.GameFound && window.GamePending == 1, window.GamePending + "");
                    window.CopyToGame();
                    break;
                }
                case 10:
                {
                    // what a recompile keeps: the window's serialized fields, written out and read into a new window
                    window.Selected = Russia; window.Search = "rus"; window.Filter = R.ShowWithFlag;
                    string kept = EditorJsonUtility.ToJson(window);
                    var again = ScriptableObject.CreateInstance<NationFlagWindow>();
                    EditorJsonUtility.FromJsonOverwrite(kept, again);
                    again.Reload(rescan: false);
                    Check("a recompile keeps what was looked at: the selection, the search, the filter", again.Selected == Russia && again.Search == "rus" && again.Filter == R.ShowWithFlag,
                          again.Selected + " / " + again.Search + " / " + again.Filter);
                    Check("... and reads the flags from the folder again, there being nothing unsaved to lose", again.HasFlag(Russia) && again.HasFlag(Usa) && again.FlagCount == 2);
                    UnityEngine.Object.DestroyImmediate(again);
                    window.Search = ""; window.Filter = R.ShowAll; window.Selected = Russia;
                    // drawn next at its smallest: a utility window does not shrink to a position alone, the limit holds it there
                    window.maxSize = new Vector2(NationFlagWindow.MinWidth, NationFlagWindow.MinHeight);
                    window.position = new Rect(80, 80, NationFlagWindow.MinWidth, NationFlagWindow.MinHeight);
                    break;
                }
                case 11:
                    Check("at its smallest size the window draws without an error", errors.Count == 0 &&
                          Mathf.Approximately(window.position.width, NationFlagWindow.MinWidth) && Mathf.Approximately(window.position.height, NationFlagWindow.MinHeight),
                          window.position + " min " + window.minSize + " max " + window.maxSize + " " + string.Join(" | ", errors));
                    if (picture != null) Picture(picture.Replace(".png", "_smallest.png"));
                    window.maxSize = new Vector2(4000, 4000);
                    // the picture: a few flags, one selected, at a size a person would use
                    window.Assign(Dutch, Source("dutch.png"));
                    window.Selected = Dutch; window.Filter = R.ShowWithFlag;
                    window.position = new Rect(80, 80, 760, 520);
                    break;
                case 12:
                    break;   // one more drawn frame before the picture: it grabs the LAST drawn one
                default:
                    if (picture != null) Picture(picture);
                    Check("no error or exception was logged in the whole run", errors.Count == 0, string.Join(" | ", errors));
                    EditorApplication.update -= Step;
                    Finish(null);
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
            var rows = copy.GetPixels32(); var turned = new Color32[rows.Length];
            for (int y = 0; y < h; y++) Array.Copy(rows, y * w, turned, (h - 1 - y) * w, w);
            copy.SetPixels32(turned); copy.Apply();
            File.WriteAllBytes(path, copy.EncodeToPNG());
            UnityEngine.Object.DestroyImmediate(copy); target.Release(); UnityEngine.Object.DestroyImmediate(target);
            log.AppendLine("      picture of the window: " + Path.GetFileName(path) + " (" + w + "x" + h + ")");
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
