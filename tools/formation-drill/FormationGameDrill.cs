using System; using System.Collections.Generic; using System.IO; using System.Linq; using System.Reflection;
using Amplitude.Mercury; using Amplitude.Mercury.Data; using Amplitude.Mercury.Data.World; using Amplitude.Mercury.Presentation;
using HarmonyLib; using HumankindAssetFramework; using UnityEngine; using Application = UnityEngine.Application;
// Formations of more pawns than the game has places for (Patches/FormationOverridePatch.cs, EnsureInstanceCapacity), on
// the installed game's own GameObjectPool, Formation3D and FormationHelper, with a real prefab FILE of nine places: Unity
// treats a file differently from an object in the scene, and that difference was the fault (ten errors at every start
// of the game). Built and run by tools/formation_game_drill.sh.
//
// NOT the game's here: the prefab (nine empty places under a Formation3D, made by FormationDrillBoot) and the formation
// definitions (a row of places). The units and their pawns are not there: the drill reads what they read, the places.
public static class FormationGameDrill
{
    static StreamWriter o; static int checks, fails;
    static readonly List<string> unity = new List<string>(), haf = new List<string>();
    static void Check(string w, bool ok, string d = "") { checks++; if (!ok) fails++; o.WriteLine((ok ? "PASS  " : "FAIL  ") + w + (d != "" ? "   [" + d + "]" : "")); o.Flush(); }

    static PresentationFormationDefinition Row(int count)
    {
        var d = ScriptableObject.CreateInstance<PresentationFormationDefinition>(); d.name = "Row_" + count;
        d.Dummies = new PresentationFormationDefinition.DummyData[count];
        for (int i = 0; i < count; i++)
        {
            d.Dummies[i].Position = new Vector3(i + 1, 0, 0.5f * i);
            d.Dummies[i].CoordinatePerDirection = Enumerable.Range(0, 6).Select(_ => new Vector2Int(i / 7, i % 7)).ToArray();
        }
        int[] columns = Enumerable.Range(0, (count + 6) / 7).Select(r => Math.Min(7, count - r * 7)).ToArray();
        d.ColumnsCountPerRow0 = columns; d.ColumnsCountPerRow1 = columns; d.ColumnsCountPerRow2 = columns;
        d.ColumnsCountPerRow3 = columns; d.ColumnsCountPerRow4 = columns; d.ColumnsCountPerRow5 = columns;
        return d;
    }

    // What the game does when it forms a unit (PresentationUnit.InitializePawnsAndFormations). Returns what went wrong.
    static string Form(Formation3D f, Transform unit, int count)
    {
        try { FormationHelper.InitializeFormation3DForDefinition(f, unit, Row(count)); f.BuildDummiesGrid(); return ""; }
        catch (Exception e) { return e.GetType().Name; }
    }

    // Every place in use: its own object, under this formation, on, and where the definition puts it.
    static string Wrong(Formation3D f, Transform unit, int count)
    {
        if (f.DummyCount != count) return "count " + f.DummyCount;
        if (f.Dummies.Distinct().Count() != f.Dummies.Length) return "one place twice";
        for (int i = 0; i < f.Dummies.Length; i++)
        {
            var d = f.Dummies[i];
            if (d == null || d.Transform != d.transform || d.GameObject != d.gameObject) return i + " is not its own";
            if (d.transform.parent != f.transform) return i + " is not under the formation";
            if (d.gameObject.activeSelf != (i < count)) return i + " on/off";
            if (i < count && (d.transform.position - (unit.position + new Vector3(i + 1, 0, 0.5f * i))).magnitude > 1e-3f) return i + " is at " + d.transform.position;
        }
        return "";
    }

    static Transform Unit(float x) { var g = new GameObject("unit"); g.transform.position = new Vector3(x, 2, 300); return g.transform; }
    static int Loose() => UnityEngine.SceneManagement.SceneManager.GetActiveScene().GetRootGameObjects().Count(g => g.GetComponent<PresentationUnitFormationDummy>() != null);

    public static int Run(string work, GameObject file, bool persistent)
    {
        o = new StreamWriter(work + "/result.txt");
        Application.logMessageReceived += (text, stack, type) => { if (type != LogType.Log) unity.Add(type + ": " + text); };
        Plugin.Log = new BepInEx.Logging.ManualLogSource("drill"); Plugin.Log.LogEvent += (s, e) => haf.Add(e.Level + ": " + e.Data);
        AccessTools.Property(typeof(BepInEx.Paths), "ConfigPath").SetValue(null, work); AccessTools.Property(typeof(BepInEx.Paths), "BepInExConfigPath").SetValue(null, work + "/BepInEx.cfg");     // BepInEx's own loader sets these
        var config = new BepInEx.Configuration.ConfigFile(work + "/drill.cfg", true);
        Plugin.VerboseLog = config.Bind("General", "VerboseLog", true);
        Plugin.FormationOverrideOn = config.Bind("Formations", "FormationOverride", true);

        var prefab = file.AddComponent<Formation3D>(); prefab.Transform = file.transform; prefab.GameObject = file;
        prefab.Dummies = Enumerable.Range(0, 9).Select(i => file.transform.GetChild(i)).Select(t => { var d = t.gameObject.AddComponent<PresentationUnitFormationDummy>(); d.Transform = t; d.GameObject = t.gameObject; return d; }).ToArray();
        Check("the prefab is a file with nine places", persistent && prefab.Dummies.Length == 9 && prefab.Dummies.All(d => d != null));

        // ==== without the hook ====
        var parent = new GameObject("pool").transform;
        var pool = new GameObjectPool<Formation3D>(prefab, 4, parent);
        Transform unit = Unit(100);
        var f = pool.PullObject();
        Check("control: nine pawns fit without HAF", Form(f, unit, 9) == "" && Wrong(f, unit, 9) == "", Wrong(f, unit, 9));
        string without = Form(f, unit, 12);
        Check("control: twelve do not", without == "IndexOutOfRangeException", without);
        pool.ReturnObject(f);

        // ==== with it (this hook alone; that the plugin lists it is HookListTests') ====
        new Harmony("drill").CreateClassProcessor(typeof(Hk_FormationInstanceExtend)).Patch();
        unity.Clear(); haf.Clear();
        pool = new GameObjectPool<Formation3D>(prefab, 4, parent);
        f = pool.PullObject();
        string went = Form(f, unit, 12);
        Check("twelve pawns: each has a place of its own, at its unit", went == "" && Wrong(f, unit, 12) == "", went + Wrong(f, unit, 12));
        Check("and the log says so", haf.Count(l => l.Contains("topped up 9 -> 12")) == 1, string.Join(" | ", haf));
        Check("all twelve are in the grid, seen from every side", f.DummiesGridPerOrientation.All(side => side.SelectMany(r => r).Where(d => d != null).Distinct().Count() == 12));
        var other = pool.PullObject(); Transform otherUnit = Unit(-50);
        went = Form(other, otherUnit, 19);
        Check("nineteen for another unit", went == "" && Wrong(other, otherUnit, 19) == "", went + Wrong(other, otherUnit, 19));
        Check("the first unit has kept its own", Wrong(f, unit, 12) == "" && !f.Dummies.Intersect(other.Dummies).Any(), Wrong(f, unit, 12));

        // ==== a unit that is standing there already, and gets a larger formation ====
        var late = pool.PullObject(); Transform lateUnit = Unit(20);
        Form(late, lateUnit, 9);
        var before = late.Dummies.ToArray();
        went = Form(late, lateUnit, 12);
        Check("from nine to twelve: the nine places stay the same objects", went == "" && Wrong(late, lateUnit, 12) == "" && late.Dummies.Take(9).SequenceEqual(before), went + Wrong(late, lateUnit, 12));
        Array.Reverse(late.Dummies);       // the game sorts them by row and column
        went = Form(late, lateUnit, 19);
        Check("and from twelve to nineteen, after the game has put them in another order", went == "" && Wrong(late, lateUnit, 19) == "", went + Wrong(late, lateUnit, 19));
        went = Form(late, lateUnit, 5);
        Check("down to five: the others are off", went == "" && Wrong(late, lateUnit, 5) == "" && late.Dummies.Length == 19, went + Wrong(late, lateUnit, 5));

        // ==== back to the pool, and out again ====
        pool.ReturnObject(late);
        var again = pool.PullObject();
        haf.Clear(); went = Form(again, unit, 19);
        Check("a used formation has its nineteen places still: nothing is added", again == late && went == "" && Wrong(again, unit, 19) == "" && !haf.Any(l => l.Contains("topped up")), went + Wrong(again, unit, 19));
        var fresh = new GameObjectPool<Formation3D>(prefab, 1, parent).PullObject();
        Check("the prefab is as it was: nine places", prefab.Dummies.Length == 9 && file.transform.childCount == 9 && fresh.Dummies.Length == 9);
        went = Form(fresh, unit, 9);
        Check("a unit with a formation of the game gets nothing extra", went == "" && Wrong(fresh, unit, 9) == "" && fresh.Dummies.Length == 9, went + Wrong(fresh, unit, 9));
        Check("no place is left loose on the map", Loose() == 0, Loose() + " loose");
        Check("Unity has nothing to complain about, and HAF neither", unity.Count == 0 && !haf.Any(l => l.StartsWith("Error") || l.StartsWith("Warning")), string.Join(" | ", unity.Concat(haf.Where(l => !l.StartsWith("Info")))));

        // ==== switched off ====
        Plugin.FormationOverrideOn.Value = false;
        fresh = new GameObjectPool<Formation3D>(prefab, 1, parent).PullObject();
        Check("switched off: nothing is added", Form(fresh, unit, 12) == "IndexOutOfRangeException" && fresh.Dummies.Length == 9);

        // ==== the old way, last, since it damages the prefab: what the drill must be able to hear and see ====
        unity.Clear();
        FormationOverride.ExtendDummies(prefab, 12, out int grew);
        Check("control: places added to the prefab itself give Unity's error, and lie loose on the map", grew == 3 && unity.Count(l => l.Contains("parent which is persistent")) == 3 && Loose() == 3, grew + " added, " + unity.Count + " errors, " + Loose() + " loose");

        o.WriteLine("TOTAL checks " + checks + " failed " + fails); o.Dispose();
        return fails == 0 ? 0 : 1;
    }
}
