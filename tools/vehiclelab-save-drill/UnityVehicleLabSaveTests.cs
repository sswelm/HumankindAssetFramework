using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text;
using UnityEditor;
using UnityEngine;

// Run in the temporary project made by vehiclelab_save_unity_drill.sh: the real Vehicle Lab window and its real Save, on
// recipe files in that project. The sequence that cost the Centurion's recipe on 2026-12-02: a recipe loaded, the Raw model
// changed to another vehicle, Save pressed twice. Since the fix, Save asks once in that situation - re-point the recipe, or
// save a new one - and the drill answers through the window's two seams (askOtherModel, confirmOverwrite), counting how
// often it was asked. Members are reached by reflection, by names master has too: on a checkout without the fix the seams
// are simply absent (HAF_EDITOR_ROOT, the counterfactual - scenario 3 fails there, the loaded recipe is overwritten).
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
            string Value(string name, string key) { string t = Text(name); if (t == null) return null; var m = System.Text.RegularExpressions.Regex.Match(t, "\"" + key + "\"\\s*:\\s*\"([^\"]*)\""); return m.Success ? m.Groups[1].Value : ""; }
            string SourceIn(string name) => Value(name, "srcFile");
            int FramesIn(string name) { var m = System.Text.RegularExpressions.Regex.Match(Text(name) ?? "", "\"frames\"\\s*:\\s*(\\d+)"); return m.Success ? int.Parse(m.Groups[1].Value) : -1; }
            const string centurion = "D:/models/Pre Dreadnought/rss_centurion_split_fused.glb", barbaros = "D:/models/Barbaros/BARBAROS_fused.glb";
            const string A = "rss_centurion_split_fused.json", B = "BARBAROS_fused.json";

            w = ScriptableObject.CreateInstance<VehicleLabWindow>();
            string Status() => (string)Field("status").GetValue(w);
            string Loaded() => (string)Field("loadedRecipe").GetValue(w);
            void Source(string s) => Field("srcFile").SetValue(w, s);
            void Output(string s) => Field("outGlb").SetValue(w, s);
            void Frames(int n) => Field("frames").SetValue(w, n);
            void Save() => Call(w, "SaveRecipe");
            void Load(string name) => Call(w, "LoadRecipeFromPath", File_(name));

            // the two questions, answered from here; -1 / null = "must not be asked" (an unexpected question fails the drill)
            int answer = -1, asked = 0; bool? overwrite = null; int confirmed = 0;
            string askedSource = "?", offeredName = "";
            Action onQuestion = null;
            bool seams = Field("askOtherModel") != null;
            if (seams)
            {
                Field("askOtherModel").SetValue(w, new Func<string, string, string, string, int>((loaded, loadedSource, source, newName) =>
                {
                    asked++; askedSource = loadedSource; offeredName = newName;
                    if (answer < 0) throw new InvalidOperationException("the Save asked about another model unexpectedly: " + loaded + " / " + loadedSource + " / " + source);
                    onQuestion?.Invoke();
                    return answer;
                }));
                Field("confirmOverwrite").SetValue(w, new Func<string, string, bool>((title, message) =>
                {
                    confirmed++;
                    if (overwrite == null) throw new InvalidOperationException("the Save asked to overwrite unexpectedly: " + message);
                    return overwrite.Value;
                }));
            }
            Check("0. this checkout has the Save's two questions", seams, "no askOtherModel field: the code before the fix");

            // 1. a fresh session saves under its source model's name, unasked
            Source(centurion); Output("D:/models/Pre Dreadnought/rss_centurion_split_fused_Spin.glb"); Frames(11);
            Save();
            Check("1. a fresh session saves under the model's own name", SourceIn(A) == centurion && Loaded() == "rss_centurion_split_fused" && asked == 0, Status());

            // 2. the same model, saved again: the same file, the old one kept as .bak~
            Frames(12); Save();
            Check("2. a second save of the same model writes the same recipe, unasked", FramesIn(A) == 12 && FramesIn(A + ".bak~") == 11 && asked == 0 && confirmed == 0, Status());
            string centurionRecipe = Text(A), centurionBackup = Text(A + ".bak~");

            // 3. THE DEFECT: the Centurion's recipe still loaded, the Raw model changed to the Barbaros, Save. The Save asks
            // which it is; "another vehicle" -> a new recipe, the Centurion's untouched.
            Source(barbaros); Frames(21); answer = 0;   // typed, not browsed: Output GLB still names the Centurion's
            Save();
            Check("3. the Save asks once, naming the source the loaded recipe was for", asked == 1 && askedSource == centurion && offeredName == "BARBAROS_fused", "asked " + asked + " / " + askedSource);
            Check("3. NEW RECIPE leaves the loaded recipe as it was", Text(A) == centurionRecipe, "the Centurion's recipe now names " + SourceIn(A));
            Check("3. ... and its backup too", Text(A + ".bak~") == centurionBackup);
            Check("3. ... and writes the new model's own recipe", SourceIn(B) == barbaros && FramesIn(B) == 21, Status());
            Check("3. ... whose Output GLB is not the other model's", Value(B, "outGlb") == "D:/models/Barbaros/BARBAROS_fused_Spin.glb", Value(B, "outGlb"));
            Check("3. ... which is the loaded recipe from then on, and the status says what happened", Loaded() == "BARBAROS_fused" && Status().Contains("rss_centurion_split_fused") && Status().Contains("left untouched"), Loaded() + " | " + Status());

            // 4. the second Save (the one that overwrote the backup on 2026-12-02): the Barbaros' own file again, unasked
            answer = -1; Frames(22); Save();
            Check("4. the next save continues the new model's recipe, unasked", FramesIn(B) == 22 && FramesIn(B + ".bak~") == 21 && Text(A) == centurionRecipe && Text(A + ".bak~") == centurionBackup && asked == 1, Status());

            // 5. back on the Centurion: its recipe loads, a change saves into it
            Load(A);
            Check("5. the Centurion's recipe loads as it was left", (string)Field("srcFile").GetValue(w) == centurion && (int)Field("frames").GetValue(w) == 12 && Loaded() == "rss_centurion_split_fused");
            Frames(13); Save();
            Check("5. ... and saves into its own file", FramesIn(A) == 13 && FramesIn(A + ".bak~") == 12 && FramesIn(B) == 22 && asked == 1, Status());

            // 6. the Centurion's recipe loaded, the Barbaros typed in, NEW RECIPE - but the Barbaros HAS a recipe: a second
            // question. Answered "no": nothing changes. Answered "yes": that recipe is replaced, its old state backed up.
            string barbarosRecipe = Text(B), barbarosBackup = Text(B + ".bak~");
            centurionRecipe = Text(A); centurionBackup = Text(A + ".bak~");
            Source(barbaros); Frames(31); answer = 0; overwrite = false;
            Save();
            Check("6. an existing recipe of the other model is asked about", asked == 2 && confirmed == 1);
            Check("6. ... declined: neither recipe changes, the window still names the loaded one", Text(B) == barbarosRecipe && Text(B + ".bak~") == barbarosBackup && Text(A) == centurionRecipe && Text(A + ".bak~") == centurionBackup && Loaded() == "rss_centurion_split_fused", Loaded());
            Check("6. ... and the status says the save was cancelled", Status().StartsWith("Save cancelled", StringComparison.Ordinal), Status());
            overwrite = true; Save();
            Check("6. ... confirmed: the other model's recipe is replaced and its old state is its .bak~", FramesIn(B) == 31 && Text(B + ".bak~") == barbarosRecipe && Text(A) == centurionRecipe && Text(A + ".bak~") == centurionBackup && Loaded() == "BARBAROS_fused", Status());
            overwrite = null; answer = -1;

            // 7. CANCEL at the first question: nothing is written
            Load(A); Source(barbaros); Frames(41); answer = 1;
            string all = string.Join("|", Directory.GetFiles(dir).OrderBy(x => x, StringComparer.Ordinal).Select(x => Path.GetFileName(x) + ":" + File.ReadAllText(x).Length));
            Save();
            Check("7. Cancel writes nothing", all == string.Join("|", Directory.GetFiles(dir).OrderBy(x => x, StringComparer.Ordinal).Select(x => Path.GetFileName(x) + ":" + File.ReadAllText(x).Length)) && Loaded() == "rss_centurion_split_fused" && Status().StartsWith("Save cancelled", StringComparison.Ordinal), Status());

            // 8. RE-POINT: the same vehicle in a new file ("re-point, don't re-classify"). The recipe keeps its name and takes
            // the new source; its old state is kept twice - the .bak~, and a backup the NEXT Save does not replace.
            const string revised = "D:/models/Pre Dreadnought/rss_centurion_split_fused_v2.glb", kept = A + ".rss_centurion_split_fused.bak~";
            Load(A); centurionRecipe = Text(A);
            Source(revised); Frames(51); answer = 2;
            Save();
            Check("8. RE-POINT keeps the recipe's name and gives it the new source", SourceIn(A) == revised && FramesIn(A) == 51 && Loaded() == "rss_centurion_split_fused" && !File.Exists(File_("rss_centurion_split_fused_v2.json")), Status());
            Check("8. ... its old state is the .bak~ and a second, named backup", Text(A + ".bak~") == centurionRecipe && Text(kept) == centurionRecipe, string.Join(", ", Directory.GetFiles(dir).Select(Path.GetFileName)));
            answer = -1; Frames(52); int before = asked; Save();
            Check("8. ... the next save is unasked, replaces the .bak~, and the named backup still holds the old recipe", asked == before && FramesIn(A) == 52 && FramesIn(A + ".bak~") == 51 && Text(kept) == centurionRecipe, Status());

            // 9. a recipe kept under a name of the user's choosing saves under that name, unasked; path spelling is no other file
            File.Copy(File_(A), File_("my_cruiser.json"));
            Load("my_cruiser.json");
            Frames(14); Save();
            Check("9. a hand-named recipe of this model keeps its name, unasked", FramesIn("my_cruiser.json") == 14 && Loaded() == "my_cruiser" && asked == before, Status());
            Source("\"" + revised.Replace('/', '\\').ToUpperInvariant() + "\""); Frames(15); Save();
            Check("9. ... slashes, case and quotes are not another file", FramesIn("my_cruiser.json") == 15 && Loaded() == "my_cruiser" && asked == before, Status());

            // 10. a loaded recipe that cannot be read: which model it is for is unknown - the Save asks instead of assuming
            Source(revised); Save();
            string damaged = "{ this is not a recipe";
            File.WriteAllText(File_("my_cruiser.json"), damaged);
            answer = 1; before = asked; Frames(16); Save();
            Check("10. an unreadable loaded recipe is asked about (its source unknown), and Cancel leaves it", asked == before + 1 && askedSource == null && Text("my_cruiser.json") == damaged, Status());

            // 11. a Raw model that is a folder, with NEW RECIPE: no recipe called ".json"
            Load(A); Source("D:/models/Barbaros/"); answer = 0; Frames(61); Save();
            Check("11. a folder as Raw model saves 'vehicle.json', never '.json'", !File.Exists(File_(".json")) && FramesIn("vehicle.json") == 61 && Loaded() == "vehicle", string.Join(", ", Directory.GetFiles(dir).Select(Path.GetFileName)));
            answer = -1;

            var names = Directory.GetFiles(dir).Select(Path.GetFileName).Where(n => !n.EndsWith(".meta", StringComparison.Ordinal)).OrderBy(n => n, StringComparer.Ordinal).ToArray();
            var expected = new[] { B, B + ".bak~", "my_cruiser.json", "my_cruiser.json.bak~", A, A + ".bak~", kept, "vehicle.json" }.OrderBy(n => n, StringComparer.Ordinal).ToArray();
            Check("no stray files", names.SequenceEqual(expected), string.Join(", ", names));

            Load(A);
            string original = Text(A), originalBackup = Text(A + ".bak~");
            string sameBase = "D:/another/rss_centurion_split_fused.glb";
            File.Copy(File_(A), File_("rss_centurion_split_fused_2.json"));
            string occupied = Text("rss_centurion_split_fused_2.json");
            Source(sameBase); answer = 0;
            Save();
            Check("12. same filename in another folder can save a new recipe",
                offeredName == "rss_centurion_split_fused_3" && Loaded() == offeredName &&
                SourceIn(offeredName + ".json") == sameBase && Text(A) == original &&
                Text(A + ".bak~") == originalBackup && Text("rss_centurion_split_fused_2.json") == occupied, Status());

            // JsonUtility accepts an empty object, but that cannot identify the model. The exact bytes must survive two Saves.
            Load(A); File.WriteAllText(File_(A), "{}");
            Source(revised); answer = 2;
            Save();
            answer = -1; Save();
            Check("13. re-pointing a recipe with no source keeps a separate recovery copy",
                Text(A + ".unknown-source.bak~") == "{}" && SourceIn(A) == revised, Status());

            Load(A); Source(barbaros); answer = 2;
            string beforeConflictBackup = Text(A + ".bak~");
            string external = Text(A).Replace(revised, "D:/elsewhere/model.glb");
            onQuestion = () => File.WriteAllText(File_(A), external);
            Save();
            Check("14. a recipe changed while the dialog is open is preserved with its backup",
                Text(A) == external && Text(A + ".bak~") == beforeConflictBackup && Status().Contains("changed on disk"), Status());

            Load(A);
            Field("turretReducePct").SetValue(w, -25.5f);
            answer = -1;
            Save();
            Load(A);
            Check("15. a negative smoothing dial survives Save and Load",
                (float)Field("turretReducePct").GetValue(w) == -25.5f, Status());
        }
        catch (Exception ex) { failed++; log.AppendLine("FAIL " + (ex is TargetInvocationException t && t.InnerException != null ? t.InnerException : ex)); }
        finally { if (w != null) UnityEngine.Object.DestroyImmediate(w); }
        log.AppendLine("TOTAL failed " + failed);
        string output = Arg("-hafSaveOutput");
        if (output != "") File.WriteAllText(output, log.ToString());
        Debug.Log(log.ToString()); EditorApplication.Exit(failed == 0 ? 0 : 1);
    }
}
