using System;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text;
using UnityEditor;
using UnityEngine;

// Run in the temporary project made by vehiclelab_save_unity_drill.sh: the real Vehicle Lab window and its real Save, on
// recipe files in that project. The sequence that cost the Centurion's recipe on 2026-12-02: a recipe loaded, the Raw model
// changed to another one, Save pressed twice. In batch mode every dialog answers "No" (Cancel), so the scenarios that ask
// are the ones that must leave every file as it was. Members are reached by reflection, by names master has too, so
// HAF_EDITOR_ROOT can point the drill at a checkout without the fix (the counterfactual: scenario 3 fails there).
public static class UnityVehicleLabSaveTests
{
    const BindingFlags Private = BindingFlags.Instance | BindingFlags.NonPublic;
    static FieldInfo Field(string name) => typeof(VehicleLabWindow).GetField(name, Private);
    static object Call(VehicleLabWindow w, string name, params object[] args) => typeof(VehicleLabWindow).GetMethod(name, Private).Invoke(w, args);

    static string Arg(string name)
    {
        var a = Environment.GetCommandLineArgs();
        int i = Array.IndexOf(a, name);
        return i >= 0 && i + 1 < a.Length ? a[i + 1] : "";
    }

    public static void Run()
    {
        var log = new StringBuilder(); int failed = 0;
        void Check(string what, bool ok, string detail = "") { if (!ok) failed++; log.AppendLine((ok ? "PASS " : "FAIL ") + what + (ok || detail == "" ? "" : " — " + detail)); }
        VehicleLabWindow w = null;
        try
        {
            string proj = Directory.GetParent(Application.dataPath).FullName;
            string dir = Path.Combine(proj, "Assets", "FactorySource", "VehicleLab", "Recipes");
            Directory.CreateDirectory(dir);
            string File_(string name) => Path.Combine(dir, name);
            string Text(string name) => File.Exists(File_(name)) ? File.ReadAllText(File_(name)) : null;
            string SourceIn(string name) { string t = Text(name); if (t == null) return null; var m = System.Text.RegularExpressions.Regex.Match(t, "\"srcFile\"\\s*:\\s*\"([^\"]*)\""); return m.Success ? m.Groups[1].Value : ""; }
            float FramesIn(string name) { var m = System.Text.RegularExpressions.Regex.Match(Text(name) ?? "", "\"frames\"\\s*:\\s*(\\d+)"); return m.Success ? int.Parse(m.Groups[1].Value) : -1; }
            const string centurion = "D:/models/Pre Dreadnought/rss_centurion_split_fused.glb", barbaros = "D:/models/Barbaros/BARBAROS_fused.glb";

            w = ScriptableObject.CreateInstance<VehicleLabWindow>();
            string Status() => (string)Field("status").GetValue(w);
            string Loaded() => (string)Field("loadedRecipe").GetValue(w);
            void Source(string s) => Field("srcFile").SetValue(w, s);
            void Frames(int n) => Field("frames").SetValue(w, n);
            void Save() => Call(w, "SaveRecipe");

            // 1. a fresh session saves under its source model's name
            Source(centurion); Frames(11);
            Save();
            Check("1. a fresh session saves under the model's own name", SourceIn("rss_centurion_split_fused.json") == centurion && Loaded() == "rss_centurion_split_fused", Status());

            // 2. the same model, saved again: the same file, the old one kept as .bak~
            Frames(12); Save();
            Check("2. a second save of the same model writes the same recipe", FramesIn("rss_centurion_split_fused.json") == 12 && FramesIn("rss_centurion_split_fused.json.bak~") == 11, Status());
            string centurionRecipe = Text("rss_centurion_split_fused.json"), centurionBackup = Text("rss_centurion_split_fused.json.bak~");

            // 3. THE DEFECT: the Centurion's recipe still loaded, the Raw model changed to the Barbaros, Save
            Source(barbaros); Frames(21);
            Save();
            Check("3. another model's Save leaves the loaded recipe as it was", Text("rss_centurion_split_fused.json") == centurionRecipe, "the Centurion's recipe now names " + SourceIn("rss_centurion_split_fused.json"));
            Check("3. ... and its backup too", Text("rss_centurion_split_fused.json.bak~") == centurionBackup);
            Check("3. ... and writes the new model's own recipe", SourceIn("BARBAROS_fused.json") == barbaros && FramesIn("BARBAROS_fused.json") == 21, Status());
            Check("3. ... which is the loaded recipe from then on, and the status says what happened", Loaded() == "BARBAROS_fused" && Status().Contains("rss_centurion_split_fused") && Status().Contains("left untouched"), Loaded() + " | " + Status());

            // 4. the second Save (the one that overwrote the backup on 2026-12-02): the Barbaros' own file again
            Frames(22); Save();
            Check("4. the next save continues the new model's recipe", FramesIn("BARBAROS_fused.json") == 22 && FramesIn("BARBAROS_fused.json.bak~") == 21 && Text("rss_centurion_split_fused.json") == centurionRecipe && Text("rss_centurion_split_fused.json.bak~") == centurionBackup, Status());

            // 5. back on the Centurion: its recipe loads, a change saves into it
            Call(w, "LoadRecipeFromPath", File_("rss_centurion_split_fused.json"));
            Check("5. the Centurion's recipe loads as it was left", (string)Field("srcFile").GetValue(w) == centurion && (int)Field("frames").GetValue(w) == 12 && Loaded() == "rss_centurion_split_fused");
            Frames(13); Save();
            Check("5. ... and saves into its own file", FramesIn("rss_centurion_split_fused.json") == 13 && FramesIn("rss_centurion_split_fused.json.bak~") == 12 && FramesIn("BARBAROS_fused.json") == 22, Status());

            // 6. the Centurion's recipe loaded, the Barbaros browsed in, and the Barbaros HAS a recipe this window did not read:
            // the Save asks first. Batch mode answers Cancel: nothing may change.
            string barbarosRecipe = Text("BARBAROS_fused.json"), barbarosBackup = Text("BARBAROS_fused.json.bak~");
            centurionRecipe = Text("rss_centurion_split_fused.json"); centurionBackup = Text("rss_centurion_split_fused.json.bak~");
            Source(barbaros); Frames(31);
            Save();
            Check("6. an unread recipe of the other model is not overwritten unasked", Text("BARBAROS_fused.json") == barbarosRecipe && Text("BARBAROS_fused.json.bak~") == barbarosBackup, Status());
            Check("6. ... the loaded recipe is untouched as well, and the window still names it", Text("rss_centurion_split_fused.json") == centurionRecipe && Text("rss_centurion_split_fused.json.bak~") == centurionBackup && Loaded() == "rss_centurion_split_fused", Loaded());
            Check("6. ... and the status says the save was cancelled", Status().StartsWith("Save cancelled", StringComparison.Ordinal), Status());

            // 7. a recipe kept under a name of the user's choosing still saves under that name
            File.Copy(File_("rss_centurion_split_fused.json"), File_("my_cruiser.json"));
            Call(w, "LoadRecipeFromPath", File_("my_cruiser.json"));
            Frames(14); Save();
            Check("7. a hand-named recipe of this model keeps its name", FramesIn("my_cruiser.json") == 14 && Loaded() == "my_cruiser" && Text("rss_centurion_split_fused.json") == centurionRecipe, Status());

            // 8. the same model under another path spelling is not another model
            Source(centurion.Replace('/', '\\').ToUpperInvariant()); Frames(15); Save();
            Check("8. slashes and case are not another model", FramesIn("my_cruiser.json") == 15 && Loaded() == "my_cruiser", Status());

            Check("no stray files", Directory.GetFiles(dir).Select(Path.GetFileName).Where(n => !n.EndsWith(".meta", StringComparison.Ordinal)).OrderBy(n => n, StringComparer.Ordinal)
                .SequenceEqual(new[] { "BARBAROS_fused.json", "BARBAROS_fused.json.bak~", "my_cruiser.json", "my_cruiser.json.bak~", "rss_centurion_split_fused.json", "rss_centurion_split_fused.json.bak~" }),
                string.Join(", ", Directory.GetFiles(dir).Select(Path.GetFileName)));
        }
        catch (Exception ex) { failed++; log.AppendLine("FAIL " + (ex is TargetInvocationException t && t.InnerException != null ? t.InnerException : ex)); }
        finally { if (w != null) UnityEngine.Object.DestroyImmediate(w); }
        log.AppendLine("TOTAL failed " + failed);
        string output = Arg("-hafSaveOutput");
        if (output != "") File.WriteAllText(output, log.ToString());
        Debug.Log(log.ToString()); EditorApplication.Exit(failed == 0 ? 0 : 1);
    }
}
