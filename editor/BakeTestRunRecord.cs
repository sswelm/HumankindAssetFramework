// BakeTestRunRecord.cs — the one line a finished Bake Tests run leaves behind, and the report's "Code:" line
// (2026-12-28, the tenth critical review).
//
// WHY. The Bake Tests "Everything" set is the only check of the whole bake-to-file path, it takes four to five hours,
// and it runs when somebody starts it. Three reviews in a row (2026-12-20, 12-26, 12-28) found it several pull
// requests behind master, and each time "which code did the last run see?" had to be read out of golden headers and file dates: the report
// (Logs/haf_bake_tests_report.txt) is overwritten by the next run and named no commit. A finished run now appends one
// line to Logs/haf_slow_tier_runs.txt in the project - never rewritten, so the history stays - and the push gate
// reads it (tools/slow_tiers.py, which holds the format's description and the "how far behind" rule) and prints, at
// every push, how many changes merged to master since the last complete run touch the code these tests run.
//
// The rules live here, away from the window, so the unit tests can hold them (Tests/BakeTestRunRecordTests.cs);
// BakeTestRunnerWindow only gathers the numbers. ONE line is held by both languages: Tests/slow_tier_run_line.txt.
// The C# test composes it here and compares it with the file, the Python test (Tests/test_slow_tiers.py) gives the
// file to the reader - so a change of the format has to change the file, and then the other side's test fails.
//
// THREE READINGS OF THE COMMIT, because the editor's checkout is shared and has moved under a running suite before
// (2026-12-26: a local merge landed in the middle of a verify run): the id read when Unity LOADED the editor package
// (what was compiled - HafPackageContext.LoadedRev), and the checkout's id when the run started and when it ended.
// When the three agree the run names its commit. When they differ the line carries all three, the report says so in
// words, and the reader holds the run to whichever is furthest behind. What none of them shows: uncommitted edits.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;

public static class BakeTestRunRecord
{
    public const string FileName = "haf_slow_tier_runs.txt";
    public const string Tier = "bake-tests";

    /// What the window's Everything button ticks: every row outside a group, and of each group its thorough member.
    public static bool EverythingPicks(string group, bool thorough) => group == null || thorough;

    /// True when the ticked rows are exactly the Everything set: no row missing, and no quick twin run in place of
    /// its thorough one. Only such a run counts as "the last run" of the tier.
    public static bool IsEverything(IEnumerable<(bool on, string group, bool thorough)> rows)
    {
        var list = rows.ToList();
        return list.Count > 0 && list.All(r => r.on == EverythingPicks(r.group, r.thorough));
    }

    /// PASS (no failure and at least one pass), FAIL, or NONE (nothing passed, nothing failed: nothing was verified).
    public static string Verdict(int pass, int fail) => fail > 0 ? "FAIL" : pass > 0 ? "PASS" : "NONE";

    /// The record line (version 1), without a line end. A value never holds a space; "-" stands for none.
    /// `blender` is false when Blender was not found: every row that needs it was then skipped (11 of the 19 rows of
    /// the Everything set), and the reader does not count such a run as a run of the whole set.
    public static string Line(DateTime utc, string revLoaded, string revStart, string revEnd, int pass, int fail, int skip,
                              double minutes, bool everything, int rowsTicked, int rowsAll, int done, int planned, bool cancelled,
                              bool blender, string kernels)
        => string.Format(CultureInfo.InvariantCulture,
               "run v1 tier={0} utc={1:yyyy-MM-ddTHH:mm:ss}Z verdict={2} pass={3} fail={4} skip={5} minutes={6:0.0} set={7} rows={8}/{9} done={10}/{11} cancelled={12} blender={13} kernels={14} rev={15} revStart={16} revEnd={17}",
               Tier, utc, Verdict(pass, fail), pass, fail, skip, minutes, everything ? "everything" : "partial", rowsTicked, rowsAll,
               done, planned, cancelled ? 1 : 0, blender ? 1 : 0, Word(kernels), Id(revLoaded), Id(revStart), Id(revEnd));

    /// The report header's line: which code the run exercised, or in words why no single commit can be named.
    public static string CodeLine(string revLoaded, string revStart, string revNow)
    {
        string a = GitStamp.FullId(revLoaded), b = GitStamp.FullId(revStart), c = GitStamp.FullId(revNow);
        if (a != "" && a == b && a == c)
            return "Code: editor package at " + a + " (the same commit when Unity loaded the code, when the run started and now; uncommitted edits do not show)";
        return "Code: NO SINGLE COMMIT - Unity loaded the editor package at " + Shown(a) + ", the checkout was at " + Shown(b)
             + " when the run started and is at " + Shown(c) + " now (a checkout that moved, or a package that is not read from a git checkout)";
    }

    /// Appends the line to Logs/haf_slow_tier_runs.txt under `logsDir`. Returns null when written, else why not.
    /// Never throws: it runs at the end of a five-hour run, whose report must still be shown.
    /// Starts on a NEW line when the file's last one has no line end (a writer that was cut off): joined to it, this
    /// run's line and the cut one would both be lost to the reader.
    public static string Append(string logsDir, string line)
    {
        try
        {
            Directory.CreateDirectory(logsDir);
            string path = Path.Combine(logsDir, FileName);
            File.AppendAllText(path, (EndsMidLine(path) ? "\n" : "") + line + "\n");
            return null;
        }
        catch (Exception ex) { return ex.Message; }
    }

    static bool EndsMidLine(string path)
    {
        if (!File.Exists(path)) return false;
        using (var f = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite))
        {
            if (f.Length == 0) return false;
            f.Seek(-1, SeekOrigin.End);
            return f.ReadByte() != '\n';
        }
    }

    static string Id(string rev) { string id = GitStamp.FullId(rev); return id == "" ? "-" : id; }
    static string Shown(string id) => id == "" ? "an unknown commit" : id.Substring(0, 9);
    static string Word(string text)
    {
        string word = new string((text ?? "").Where(ch => !char.IsWhiteSpace(ch) && ch != '=').ToArray());
        return word.Length == 0 ? "-" : word;
    }
}
