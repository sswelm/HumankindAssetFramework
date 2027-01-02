// WorkshopGoldenDrill.cs — the Bake Tests' Workshop row, outside Unity (2026-10-12).
//
// The Workshop row (editor/WorkshopGateTest.cs) ran only inside the editor, by hand, from the Bake Tests window. Its
// last run (2026-10-10 18:38) was red on seven sources — six FUSE lines moved against their goldens and one split
// left children that are not one island — and the goldens were then rewritten by hand to the failing values, with
// no run after them. Nothing outside Unity could say which commit moved a count, or whether the hand edit matched
// what the code produces. This drill runs the SAME Exercise (the row's own method, compiled from editor/) on the
// recipe sources and judges each against the goldens, writing nothing into the project: a candidate goes to --out,
// a missing golden is reported as NOGOLDEN (the Unity row would capture it), and a child that is not one island is
// NAMED with its island count. Compiled from any checkout's editor/ (HAF_EDITOR_ROOT in the .sh), it attributes a
// moved count to the commits between two checkouts.
//
// Caveat, printed with every run: this is the 64-bit .NET Framework runtime, not Unity's 64-bit Mono. Mono evaluates
// an uncast float product in double; a count that differs between the two runtimes is a precision question, not a
// code change. A golden is BLESSED only by a run in Unity (the row captures it); this drill never writes one.
//
//   WorkshopGoldenDrill.exe [--goldens <dir>] [--out <dir>] [--progress <file>] [--only a,b] [--no-detail] [--gate] [--jobs N] <source.glb>...
//
// --jobs N (2027-01-01): N sources at once, each in a process of its own (this exe with --one), the largest file first.
// One source after another took 9 to 15 minutes, alone at the end of every push. A process per source shares
// no memory and no state with another, so what a source gives is what it gives alone; the lines are printed in the order
// of the sources. A process that ends without its verdict is a FAIL of its source, and a verdict that was given counts
// whatever becomes of the source's file afterwards. tools/workshop_golden_drill.sh --self-test holds these rules.
//
// Exit 0 when every judged source passes, 1 on any FAIL, 3 when nothing could be judged (no source on disk).
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

public static class WorkshopGoldenDrill
{
    public static int Main(string[] args)
    {
        string goldens = null, outDir = null, progress = null; bool detail = true, gate = false; int jobs = 1; string one = null;
        var sources = new List<string>(); var only = new HashSet<string>(StringComparer.OrdinalIgnoreCase); var verify = new List<string>();
        for (int i = 0; i < args.Length; i++)
        {
            switch (args[i])
            {
                case "--verify-goldens": verify.Add(args[++i]); break;
                case "--goldens": goldens = args[++i]; break;
                case "--out": outDir = args[++i]; break;
                case "--progress": progress = args[++i]; break;
                case "--only": foreach (var n in args[++i].Split(',')) if (n.Trim().Length > 0) only.Add(n.Trim()); break;
                case "--no-detail": detail = false; break;
                // the push gate (2026-12-07): a source re-cut since its golden says nothing about the code being pushed, so it is
                // NOT JUDGED there, beside the sources with no golden; run by hand it stays a FAIL, to be re-blessed in the Unity row
                case "--gate": gate = true; break;
                case "--jobs": if (!int.TryParse(args[++i], out jobs) || jobs < 1) { Console.Error.WriteLine("--jobs wants a number from 1 up"); return 2; } break;
                case "--one": one = args[++i]; break;   // a child of --jobs: the verdict goes to this file, as UTF-8
                case "--parent": EndWith(int.Parse(args[++i])); break;
                default: sources.Add(args[i]); break;
            }
        }
        if (verify.Count > 0) return VerifyGoldens(verify);
        if (sources.Count == 0) { Console.Error.WriteLine("usage: WorkshopGoldenDrill [--goldens <dir>] [--out <dir>] [--progress <file>] [--only a,b] [--gate] <source.glb>...  |  --verify-goldens <dir>..."); return 2; }
        var selected = sources.Select(src => src.Replace('\\', '/')).Distinct(StringComparer.OrdinalIgnoreCase)
            .Where(src => only.Count == 0 || only.Contains(Path.GetFileNameWithoutExtension(src))).ToList();
        var collisions = selected.GroupBy(Path.GetFileNameWithoutExtension, StringComparer.OrdinalIgnoreCase).Where(g => g.Count() > 1).ToList();
        if (collisions.Count > 0)
        {
            foreach (var group in collisions)
                Console.Error.WriteLine($"FAIL — {group.Key}.txt names more than one source: {string.Join(", ", group)}");
            return 1;
        }
        Console.WriteLine($"runtime: {(Environment.Is64BitProcess ? "64" : "32")}-bit {(Type.GetType("Mono.Runtime") != null ? "Mono" : ".NET Framework")} {Environment.Version} — not Unity's Mono; a golden is blessed only by the Unity row");
        Console.WriteLine("kernels: " + HafNativeKernels.Status);   // the fuse's column and twin census run natively when this says so
        if (one != null) File.WriteAllText(one + ".kernels", HafNativeKernels.Status);   // each process loads them itself
        Console.WriteLine($"goldens: {(goldens != null && Directory.Exists(goldens) ? goldens : "(none — every source reads NOGOLDEN)")}");
        int pass = 0, fail = 0, nogolden = 0, skip = 0, moved = 0;
        using (var children = one == null && jobs > 1 ? new Children(selected, jobs, goldens, outDir, detail, gate) : null)
        foreach (string src in selected)
        {
            string name = Path.GetFileNameWithoutExtension(src);
            if (children != null)   // before the look for the file: a model moved since its process judged it keeps its verdict
            {
                string told = children.VerdictOf(src);
                switch (told.Split(' ')[0])
                {
                    case "PASS": pass++; break;
                    case "NOGOLDEN": nogolden++; break;
                    case "NOTJUDGED": moved++; break;
                    case "SKIP": skip++; break;
                    default: fail++; break;
                }
                Console.WriteLine(told);
                if (!gate || !told.StartsWith("PASS ")) Note(progress, told.Split('\n')[0]);
                continue;
            }
            if (!File.Exists(src))
            {
                string missing = $"SKIP {name} — source missing ({src})";
                if (one != null) File.WriteAllText(one, missing);
                Console.WriteLine(missing);
                Note(progress, missing);
                skip++;
                continue;
            }
            var w = System.Diagnostics.Stopwatch.StartNew();
            var problems = new List<string>(); var snap = new List<string>();
            byte[] bytes = File.ReadAllBytes(src);
            try { WorkshopGateTest.Exercise(bytes, name, snap, problems); }
            catch (Exception ex) { problems.Add("exception " + ex.GetType().Name + ": " + ex.Message); }
            w.Stop();
            string took = FormattableString.Invariant($"{w.Elapsed.TotalSeconds:0}s");
            string verdict;
            if (problems.Count > 0)
            {
                verdict = $"FAIL {name} ({took}) — " + string.Join("; ", problems);
                if (detail && problems.Any(p => p.Contains("not one island")))
                    foreach (string line in IslandDetail(bytes)) verdict += "\n    " + line;
                fail++;
            }
            else
            {
                string goldFile = goldens == null ? null : Path.Combine(goldens, name + ".txt");
                if (goldFile == null || !File.Exists(goldFile))
                {
                    verdict = $"NOGOLDEN {name} ({took}) — no golden to judge against; the Unity row would capture this run ({snap.Last()})";
                    nogolden++;
                }
                else
                {
                    // the row's own judge (BakeGoldenRules.Judge): an edited golden and a source that moved are named as such
                    var inputs = new Dictionary<string, string> { ["source"] = BakeGoldenRules.InputHash(bytes) };
                    var v = BakeGoldenRules.Judge(File.ReadAllLines(goldFile), snap, inputs, out string reason, out bool legacy, requireMatchingInputs: gate);
                    if (v == BakeGoldenRules.GoldenVerdict.Match) { verdict = $"PASS {name} ({took}; {snap.Last()}){(legacy ? " [legacy golden: no provenance header yet]" : "")}"; pass++; }
                    else if (v == BakeGoldenRules.GoldenVerdict.Edited) { verdict = $"FAIL {name} ({took}) — {reason}"; fail++; }
                    else if (v == BakeGoldenRules.GoldenVerdict.InputChanged && gate) { verdict = $"NOTJUDGED {name} ({took}) — {reason}; re-bless it in the Unity row (delete the golden, run twice)"; moved++; }
                    else { verdict = $"FAIL {name} ({took}) — the Workshop's result CHANGED vs golden: {reason}"; fail++; }
                }
                if (outDir != null)
                {
                    Directory.CreateDirectory(outDir);
                    File.WriteAllLines(Path.Combine(outDir, name + ".candidate.txt"), snap);
                }
            }
            if (one != null) File.WriteAllText(one, verdict);
            Console.WriteLine(verdict);
            if (!gate || !verdict.StartsWith("PASS ")) Note(progress, verdict.Split('\n')[0]);   // on every push, only what needs a look (the gate notes the step)
        }
        Console.WriteLine($"DONE pass={pass} fail={fail} nogolden={nogolden}{(gate ? $" notjudged={moved}" : "")} skip={skip} of {pass + fail + nogolden + moved + skip}");
        if (fail > 0) return 1;
        // NOTHING COMPARED is a SKIP, never a PASS (review of PR #351): every source re-cut since its golden (NOT JUDGED),
        // or no golden at all (an empty or missing workshop_golden) used to exit 0 and read as "every judged source equals
        // its golden" in the gate.
        if (pass == 0) return 3;
        return 0;
    }

    // Every golden under the given directories, read for its provenance alone (no source needed, seconds): a header
    // whose checksum does not match its lines is an edit outside a run - FAIL, named; a golden without a header is
    // legacy (counted, allowed until a Unity run verifies it and adds the header). The gate's fast step.
    static int VerifyGoldens(List<string> dirs)
    {
        int ok = 0, legacy = 0, edited = 0, missing = 0;
        foreach (string dir in dirs)
        {
            if (!Directory.Exists(dir)) { Console.WriteLine($"SKIP {dir} — no such directory"); missing++; continue; }
            foreach (string f in Directory.GetFiles(dir, "*.txt").OrderBy(p => p, StringComparer.OrdinalIgnoreCase))
            {
                var file = File.ReadAllLines(f);
                var header = BakeGoldenRules.ParseHeader(file);
                int markers = file.Count(l => l != null && l.StartsWith("# golden", StringComparison.Ordinal));
                if (markers == 0) { legacy++; continue; }
                string sum = BakeGoldenRules.Checksum(file);
                if (markers == 1 && header != null && header.Sum == sum) { ok++; continue; }
                edited++;
                Console.WriteLine($"EDITED {Path.GetFileName(f)} — malformed header or changed lines (checksum {sum} on disk, {header?.Sum ?? "missing"} when captured {header?.Captured ?? "unknown"} at editor {header?.Editor ?? "unknown"})");
            }
        }
        Console.WriteLine($"goldens: {ok} verified by header, {legacy} legacy (no provenance header yet), {edited} EDITED outside a run, {missing} director{(missing == 1 ? "y" : "ies")} missing");
        if (edited > 0) return 1;
        if (ok + legacy == 0) return 3;
        return 0;
    }

    // The split at merge 0 once more, and every new child whose island count is not one, by name. The row's own
    // message counts them; a count cannot be investigated, a name can.
    static IEnumerable<string> IslandDetail(byte[] bytes)
    {
        var lines = new List<string>();
        try
        {
            var unique = GlbDisconnectedParts.UniqueNodeNames(bytes);
            if (unique.Bytes != null) bytes = unique.Bytes;
            var parts = GlbDisconnectedParts.Analyze(bytes, 0);
            var multi = new HashSet<int>(parts.Where(p => p.Blocked == null && p.Islands > 1).Select(p => p.NodeIndex));
            if (multi.Count == 0) { lines.Add("(no multi-island node to split)"); return lines; }
            var split = GlbDisconnectedParts.Split(bytes, multi, 0);
            var after = GlbDisconnectedParts.Analyze(split.Bytes, 0);
            var before = new HashSet<string>(parts.Select(p => p.NodeName ?? ""), StringComparer.Ordinal);
            var bad = after.Where(p => !before.Contains(p.NodeName ?? "") && p.Blocked == null && p.Islands != 1)
                           .OrderByDescending(p => p.Islands).ThenBy(p => p.NodeName, StringComparer.Ordinal).ToList();
            lines.Add($"children not one island: {bad.Count} of {after.Count(p => !before.Contains(p.NodeName ?? ""))} new nodes");
            foreach (var p in bad.Take(40))
                lines.Add($"  {p.NodeName}: islands={p.Islands} tris={p.Triangles}");
            if (bad.Count > 40) lines.Add($"  … and {bad.Count - 40} more");
            // the measure behind the count (GlbDisconnectedParts.ExplainIslands, 2026-10-12; by reflection so a checkout
            // from before it still compiles): the first three children, and the node each came from, once
            var explain = typeof(GlbDisconnectedParts).GetMethod("ExplainIslands", System.Reflection.BindingFlags.Static | System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Public);
            if (explain != null)
            {
                var parentsDone = new HashSet<string>(StringComparer.Ordinal);
                // HAF_EDITOR_ROOT can predate CutChildTail. Resolve it without a compile-time dependency, as
                // with ExplainIslands above, so this drill still builds against the checkouts it compares.
                string childTail = typeof(VehicleLabRules).GetField("CutChildTail")?.GetRawConstantValue() as string
                    ?? @"_Part_\d{3,}$";
                foreach (var p in bad.Take(3))
                {
                    lines.Add("  " + (string)explain.Invoke(null, new object[] { split.Bytes, p.NodeName, 12 }));
                    string parent = System.Text.RegularExpressions.Regex.Replace(p.NodeName ?? "", childTail, "");
                    if (parent.Length > 0 && parentsDone.Add(parent))
                        lines.Add("  from " + (string)explain.Invoke(null, new object[] { bytes, parent, 6 }));
                }
            }
        }
        catch (Exception ex) { lines.Add("(detail failed: " + ex.GetType().Name + ": " + ex.Message + ")"); }
        return lines;
    }

    // N children at once. The sources are started largest file first, so that a long one is rarely left for the end.
    sealed class Children : IDisposable
    {
        readonly Dictionary<string, System.Threading.Tasks.TaskCompletionSource<string>> told = new Dictionary<string, System.Threading.Tasks.TaskCompletionSource<string>>();
        readonly Queue<string> waiting; readonly List<System.Diagnostics.Process> running = new List<System.Diagnostics.Process>();
        readonly string options, dir; bool stopped;

        public Children(List<string> sources, int jobs, string goldens, string outDir, bool detail, bool gate)
        {
            dir = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "verdicts"); Directory.CreateDirectory(dir);
            options = (goldens == null ? "" : " --goldens " + Quoted(goldens)) + (outDir == null ? "" : " --out " + Quoted(outDir)) + (detail ? "" : " --no-detail") + (gate ? " --gate" : "");
            waiting = new Queue<string>(sources.OrderByDescending(src => File.Exists(src) ? new FileInfo(src).Length : 0));
            foreach (string src in waiting) told[src] = new System.Threading.Tasks.TaskCompletionSource<string>();
            Console.WriteLine($"jobs: {jobs} sources at once, each in its own process");
            for (int i = 0; i < jobs; i++) new System.Threading.Thread(Work) { IsBackground = true }.Start();
        }

        public string VerdictOf(string src) => told[src].Task.Result;

        void Work()
        {
            while (true)
            {
                string src; int number;
                lock (running) { if (stopped || waiting.Count == 0) return; src = waiting.Dequeue(); number = waiting.Count; }
                string name = Path.GetFileNameWithoutExtension(src), verdict;
                try { verdict = Run(src, name, Path.Combine(dir, number + ".txt")); }
                catch (Exception ex) { verdict = $"FAIL {name} — its process could not be run: {ex.GetType().Name}: {ex.Message}"; }
                told[src].TrySetResult(verdict);
            }
        }

        string Run(string src, string name, string result)
        {
            File.Delete(result); File.Delete(result + ".kernels");
            var start = new System.Diagnostics.ProcessStartInfo(System.Reflection.Assembly.GetExecutingAssembly().Location, "--parent " + System.Diagnostics.Process.GetCurrentProcess().Id + " --one " + Quoted(result) + options + " " + Quoted(src))
                { UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true, RedirectStandardError = true };
            var errors = new System.Text.StringBuilder();
            using (var process = new System.Diagnostics.Process { StartInfo = start })
            {
                process.OutputDataReceived += (_, line) => { };
                process.ErrorDataReceived += (_, line) => { if (line.Data != null) lock (errors) errors.Append(' ').Append(line.Data.Trim()); };
                lock (running) { if (stopped) return $"FAIL {name} — stopped"; process.Start(); running.Add(process); }
                process.BeginOutputReadLine(); process.BeginErrorReadLine(); process.WaitForExit();
                lock (running) running.Remove(process);
                string verdict = File.Exists(result) ? File.ReadAllText(result) : "";
                // the exit status has to say what the verdict says: 0 a match, 1 a FAIL, 3 nothing compared
                string word = verdict.Split(' ')[0]; int? expected = word == "PASS" ? 0 : word == "FAIL" ? 1 : word == "NOGOLDEN" || word == "NOTJUDGED" || word == "SKIP" ? 3 : (int?)null;   // no number for "no verdict": a killed process ends with -1
                if (expected != null && process.ExitCode == expected)
                {
                    string kernels = File.Exists(result + ".kernels") ? File.ReadAllText(result + ".kernels") : "not said";
                    return kernels == HafNativeKernels.Status ? verdict : verdict + "\n    kernels in its process: " + kernels;
                }
                string said; lock (errors) said = errors.ToString();
                return $"FAIL {name} — its process ended with {process.ExitCode} and {(verdict.Length == 0 ? "no verdict" : "the verdict " + verdict.Split('\n')[0])}{(said.Length == 0 ? "" : ":" + said.Substring(0, Math.Min(300, said.Length)))}";
            }
        }

        static string Quoted(string value) => "\"" + value.TrimEnd('\\') + "\"";

        public void Dispose()
        {
            lock (running) { stopped = true; foreach (var process in running) try { process.Kill(); } catch { } }
        }
    }

    // A child ends with the process that started it, also when that one was killed and could not stop its children.
    static void EndWith(int parent)
    {
        new System.Threading.Thread(() =>
        {
            try { using (var process = System.Diagnostics.Process.GetProcessById(parent)) process.WaitForExit(); } catch (ArgumentException) { }
            System.Diagnostics.Process.GetCurrentProcess().Kill();
        }) { IsBackground = true }.Start();
    }

    static void Note(string progress, string line)
    {
        if (string.IsNullOrEmpty(progress)) return;
        try { File.AppendAllText(progress, $"{DateTime.Now:HH:mm}  drill  workshop-golden {line}\n"); } catch { }
    }
}
