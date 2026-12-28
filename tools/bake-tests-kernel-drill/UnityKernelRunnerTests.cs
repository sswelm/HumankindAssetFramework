// Real Bake Tests runner execution in a temporary Unity project; synthetic rows isolate mode control from slow bakes.
using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Reflection;
using UnityEditor;
using UnityEngine;
public static class UnityKernelRunnerTests
{
    static readonly BindingFlags Fields = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
    static readonly List<string> Lines = new List<string>(); static int failed;
    static void Check(string name, bool ok, string detail = "") { Lines.Add((ok ? "PASS " : "FAIL ") + name + ": " + detail); if (!ok) failed++; }
    static object Get(object o, string field) => o.GetType().GetField(field, Fields).GetValue(o);
    static void Set(object o, string field, object value) => o.GetType().GetField(field, Fields).SetValue(o, value);
    static object Row(string name, bool kernel, Func<BakeTestSection> run)
    {
        var type = typeof(BakeTestRunnerWindow).GetNestedType("TestRow", BindingFlags.NonPublic);
        object row = Activator.CreateInstance(type, true);
        Set(row, "name", name); Set(row, "kernels", kernel); Set(row, "on", true); Set(row, "run", run); return row;
    }
    // THE RUN RECORD (2026-12-28, review 10): a finished run appends ONE line to Logs/haf_slow_tier_runs.txt and names the
    // code in its report. The line's rules are unit-tested (Tests/BakeTestRunRecordTests.cs); what only a real run shows
    // is that the window writes it - once per run, with this run's verdict, set and stop - and these checks are that.
    // Since the review of PR #420 they also read what the WINDOW hands over (the review found the order of its
    // arguments and its clock held by nothing): the three counts against what the rows returned, the passes done
    // against the plan, the time against the UTC clock (this machine's local time is an hour off it), and Blender.
    // This project compiles the editor package from a DLL, not from a git checkout: no commit can be read, and the
    // record and the report must say so (`-`, NO SINGLE COMMIT) instead of naming one.
    static string RunsPath => Path.Combine(Directory.GetParent(Application.dataPath).FullName, "Logs", BakeTestRunRecord.FileName);
    static string[] RunLines() => File.Exists(RunsPath) ? File.ReadAllLines(RunsPath) : new string[0];
    static Dictionary<string, string> Words(string rec) =>
        rec.Split(' ').Skip(2).Select(w => w.Split(new[] { '=' }, 2)).Where(p => p.Length == 2).GroupBy(p => p[0]).ToDictionary(g => g.Key, g => g.First()[1]);
    static string Word(Dictionary<string, string> words, string key) => words.TryGetValue(key, out string value) ? value : "(none)";
    static void RecordChecks(string label, string[] before, string report, string verdict, string set, string rows, bool cancel, BakeTestKernelMode mode,
                             IList ranRows, bool blender = true)
    {
        string[] after = RunLines();
        Check("one run record per run " + label, after.Length == before.Length + 1 && after.Take(before.Length).SequenceEqual(before),
              "lines " + before.Length + " -> " + after.Length);
        string rec = after.Length > 0 ? after[after.Length - 1] : "";
        Check("run record says what ran " + label,
              rec.StartsWith("run v1 tier=bake-tests utc=", StringComparison.Ordinal) && rec.Contains(" verdict=" + verdict + " ")
              && rec.Contains(" set=" + set + " ") && rec.Contains(" rows=" + rows + " ") && rec.Contains(" cancelled=" + (cancel ? "1" : "0") + " ")
              && rec.Contains(" kernels=" + mode + " ") && rec.EndsWith(" rev=- revStart=- revEnd=-", StringComparison.Ordinal), rec);
        Check("report names the code " + label, report.Contains("Code: NO SINGLE COMMIT"), "");
        var words = Words(rec);
        var ran = ranRows.Cast<object>().SelectMany(r => ((IEnumerable)Get(r, "results")).Cast<BakeTestSection>()).ToArray();
        Check("run record counts what the rows returned " + label,
              Word(words, "pass") == ran.Sum(r => r.pass).ToString(CultureInfo.InvariantCulture)
              && Word(words, "fail") == ran.Sum(r => r.fail).ToString(CultureInfo.InvariantCulture)
              && Word(words, "skip") == ran.Sum(r => r.skip).ToString(CultureInfo.InvariantCulture),
              rec + " ; rows returned " + ran.Sum(r => r.pass) + "/" + ran.Sum(r => r.fail) + "/" + ran.Sum(r => r.skip));
        string[] done = Word(words, "done").Split('/');
        Check("run record passes done against the plan " + label,
              done.Length == 2 && int.TryParse(done[0], out int did) && int.TryParse(done[1], out int planned) && did == ran.Length
              && (cancel ? planned >= did : planned == did), rec + " ; passes that ran " + ran.Length);
        bool timed = DateTime.TryParseExact(Word(words, "utc"), "yyyy-MM-dd'T'HH:mm:ss'Z'", CultureInfo.InvariantCulture,
                                            DateTimeStyles.AssumeUniversal | DateTimeStyles.AdjustToUniversal, out DateTime when);
        Check("run record time is now, on the UTC clock " + label, timed && Math.Abs((DateTime.UtcNow - when).TotalMinutes) < 10, Word(words, "utc"));
        Check("run record says whether Blender was there " + label, Word(words, "blender") == (blender ? "1" : "0"), rec);
        Check("run record minutes " + label,
              double.TryParse(Word(words, "minutes"), NumberStyles.Float, CultureInfo.InvariantCulture, out double minutes) && minutes >= 0 && minutes < 10, rec);
    }
    static void PartialCase()
    {
        var window = ScriptableObject.CreateInstance<BakeTestRunnerWindow>();
        try
        {
            object ran = Row("Ticked pipeline", false, () => new BakeTestSection { pass = 1 });
            object left = Row("Unticked pipeline", false, () => new BakeTestSection { fail = 1 }); Set(left, "on", false);
            var rows = (IList)Activator.CreateInstance(typeof(List<>).MakeGenericType(ran.GetType())); rows.Add(ran); rows.Add(left);
            Set(window, "rows", rows); Set(window, "kernelMode", BakeTestKernelMode.Managed);
            string[] before = RunLines();
            typeof(BakeTestRunnerWindow).GetMethod("StartRun", Fields).Invoke(window, new object[] { true });
            RecordChecks("partial (one of two rows ticked)", before, File.ReadAllText((string)Get(window, "lastReportPath")), "PASS", "partial", "1/2", false, BakeTestKernelMode.Managed, rows);
        }
        finally { UnityEngine.Object.DestroyImmediate(window); }
    }
    // WITHOUT BLENDER the window skips every row that needs it (11 of the 19 rows of the Everything set): the line must
    // say so, since the reader does not count such a run as a run of the whole set.
    static void NoBlenderCase()
    {
        var window = ScriptableObject.CreateInstance<BakeTestRunnerWindow>();
        try
        {
            object needs = Row("Pipeline that needs Blender", false, () => new BakeTestSection { pass = 1 }); Set(needs, "needsBlender", true);
            var rows = (IList)Activator.CreateInstance(typeof(List<>).MakeGenericType(needs.GetType())); rows.Add(needs);
            Set(window, "rows", rows); Set(window, "kernelMode", BakeTestKernelMode.Managed);
            string[] before = RunLines();
            typeof(BakeTestRunnerWindow).GetMethod("StartRun", Fields).Invoke(window, new object[] { false });
            var results = ((IEnumerable)Get(needs, "results")).Cast<BakeTestSection>().ToArray();
            Check("a row that needs Blender is skipped without it", results.Length == 1 && results[0].pass == 0 && results[0].skip == 1, "results " + results.Length);
            RecordChecks("no Blender (the row that needs it was skipped)", before, File.ReadAllText((string)Get(window, "lastReportPath")), "NONE", "everything", "1/1", false,
                         BakeTestKernelMode.Managed, rows, blender: false);
        }
        finally { UnityEngine.Object.DestroyImmediate(window); }
    }
    static void ModeCase(BakeTestKernelMode mode, bool initial, bool kernel, bool throws = false, bool cancel = false, bool plainAfter = false)
    {
        var window = ScriptableObject.CreateInstance<BakeTestRunnerWindow>();
        bool saved = HafNativeKernels.Available;
        var calls = new List<bool>(); var statuses = new List<string>(); var plainCalls = new List<bool>();
        string label = mode + " initial=" + initial + " kernel=" + kernel + " throws=" + throws + " cancel=" + cancel + " plainAfter=" + plainAfter;
        try
        {
            bool loaded = BakeTestKernelPlan.IsNative(HafNativeKernels.LoadStatus);
            object row = Row("Synthetic pipeline", kernel, () =>
            {
                calls.Add(HafNativeKernels.Available); statuses.Add(HafNativeKernels.Status);
                if (cancel) typeof(BakeTestRunnerWindow.Progress).GetProperty("CancelRequested", BindingFlags.Static | BindingFlags.NonPublic).SetValue(null, true, null);
                if (throws) throw new InvalidOperationException("expected row failure");
                return new BakeTestSection { pass = 1, body = "kernel switch " + HafNativeKernels.Available };
            });
            var rows = (IList)Activator.CreateInstance(typeof(List<>).MakeGenericType(row.GetType())); rows.Add(row);
            if (plainAfter) rows.Add(Row("Unrelated pipeline", false, () => { plainCalls.Add(HafNativeKernels.Available); return new BakeTestSection { pass = 1 }; }));
            Set(window, "rows", rows); Set(window, "kernelMode", mode); HafNativeKernels.Available = initial;
            string[] recordsBefore = RunLines();
            typeof(BakeTestRunnerWindow).GetMethod("StartRun", Fields).Invoke(window, new object[] { true });
            bool[] expected = !kernel ? new[] { initial } : !loaded || mode == BakeTestKernelMode.Managed ? new[] { false } :
                mode == BakeTestKernelMode.Both && !cancel ? new[] { true, false } : new[] { true };
            Check("runner mode " + label, calls.SequenceEqual(expected), "actual " + string.Join(",", calls) + "; expected " + string.Join(",", expected));
            Check("restores caller switch " + label, HafNativeKernels.Available == initial);
            Check("live status " + label, calls.Select((active, i) => active ? statuses[i].StartsWith("native", StringComparison.Ordinal) : statuses[i].StartsWith("managed", StringComparison.Ordinal)).All(x => x));
            var results = ((IEnumerable)Get(row, "results")).Cast<BakeTestSection>().ToArray();
            string report = File.ReadAllText((string)Get(window, "lastReportPath"));
            Check("persists every pass " + label, results.Length == expected.Length && results.All(r => report.Contains("== " + r.title + ":")));
            Check("report header " + label, report.Contains(BakeTestKernelPlan.HeaderLine(mode, HafNativeKernels.LoadStatus)));
            RecordChecks(label, recordsBefore, report, throws ? "FAIL" : "PASS", "everything", rows.Count + "/" + rows.Count, cancel, mode, rows);
            if (plainAfter) Check("unrelated row preserves incoming switch " + label, plainCalls.SequenceEqual(new[] { initial }));
            if (kernel && loaded && mode == BakeTestKernelMode.Both && !cancel)
                Check("distinct native and managed reports " + label, results.Length == 2 && results[0].title.Contains("[C++ kernels]") && results[1].title.Contains("[C# only]"));
            if (throws) Check("row failures retained " + label, results.All(r => r.fail == 1 && r.body.Contains("expected row failure")));
            if (cancel) Check("cancellation retained " + label, ((string)Get(window, "lastVerdict")).Contains("CANCELLED"));
        }
        finally { HafNativeKernels.Available = saved; UnityEngine.Object.DestroyImmediate(window); }
    }
    public static void Run()
    {
        try
        {
            bool loaded = BakeTestKernelPlan.IsNative(HafNativeKernels.LoadStatus);
            bool disabled = Environment.GetEnvironmentVariable("HAF_NATIVE_KERNELS") == "0";
            Check("loader matches process setup", disabled ? !loaded : loaded, HafNativeKernels.LoadStatus);
            var window = ScriptableObject.CreateInstance<BakeTestRunnerWindow>();
            try
            {
                var rows = ((IEnumerable)Get(window, "rows")).Cast<object>();
                var lab = rows.Where(r => ((Func<BakeTestSection>)Get(r, "run")).Method.DeclaringType == typeof(VehicleLabGateTest)).ToArray();
                Check("Blender-only Lab rows run once without kernel labels", lab.Length == 2 && lab.All(r => !(bool)Get(r, "kernels")), "Lab rows " + lab.Length);
                var conversions = rows.Where(r =>
                {
                    var method = ((Func<BakeTestSection>)Get(r, "run")).Method;
                    return method.DeclaringType == typeof(BlenderDeployHeadlessTest) ||
                        (method.DeclaringType == typeof(ConversionGateTest) &&
                         (method.Name == nameof(ConversionGateTest.RunLitmusSection) || method.Name == nameof(ConversionGateTest.RunRegistryConvertedSection)));
                }).ToArray();
                Check("conversion rows include native normal kernels", conversions.Length == 3 && conversions.All(r => (bool)Get(r, "kernels")), "conversion rows " + conversions.Length);
            }
            finally { UnityEngine.Object.DestroyImmediate(window); }
            ModeCase(BakeTestKernelMode.Both, loaded, true);
            ModeCase(BakeTestKernelMode.Both, false, true);
            ModeCase(BakeTestKernelMode.Native, false, true);
            ModeCase(BakeTestKernelMode.Managed, loaded, true);
            ModeCase(BakeTestKernelMode.Both, false, false);
            ModeCase(BakeTestKernelMode.Both, loaded, true, plainAfter: true);
            ModeCase(BakeTestKernelMode.Both, false, true, plainAfter: true);
            ModeCase(BakeTestKernelMode.Managed, loaded, true, plainAfter: true);
            ModeCase(BakeTestKernelMode.Both, loaded, true, throws: true);
            ModeCase(BakeTestKernelMode.Both, loaded, true, cancel: true);
            PartialCase();
            NoBlenderCase();
        }
        catch (Exception e) { Lines.Add("FAIL exception " + e); failed++; }
        Lines.Add("TOTAL failed " + failed);
        var args = Environment.GetCommandLineArgs(); File.WriteAllLines(args[Array.IndexOf(args, "-hafKernelOutput") + 1], Lines);
        EditorApplication.Exit(failed == 0 ? 0 : 1);
    }
}
