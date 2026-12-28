using System;
using System.IO;
using System.Linq;
using Xunit;

// The Bake Tests run record, the pure half (editor/BakeTestRunRecord.cs): the one line a finished run appends to
// Logs/haf_slow_tier_runs.txt, the report's "Code:" line, and what counts as the Everything set. The reader is
// tools/slow_tiers.py. ONE line is held by both sides: Tests/slow_tier_run_line.txt (SharedLine below reads it). Here
// the writer must compose exactly that file; Tests/test_slow_tiers.py gives the same file to the reader. A change of
// the format therefore has to change the file, and then the other side's test fails - two constants, one in each
// test, did not do that: the review of PR #420 renamed a key here and its constant with it, and the reader's tests
// stayed green. That the window writes the line once per real run is the Unity drill's part
// (tools/bake_tests_kernel_unity_drill.sh).
public class BakeTestRunRecordTests
{
    const string A = "aaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaa";
    const string B = "bbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbb";
    const string C = "cccccccccccccccccccccccccccccccccccccccc";
    // the line the reader is tested on (Tests/test_slow_tiers.py reads the same file)
    static readonly string SharedLine = File.ReadAllText(Path.Combine(RepoRoot(), "Tests", "slow_tier_run_line.txt")).Trim();

    static string RepoRoot()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir != null && !File.Exists(Path.Combine(dir.FullName, "editor", "BakeTestRunRecord.cs"))) dir = dir.Parent;
        Assert.NotNull(dir);
        return dir.FullName;
    }

    static string Line(string loaded = A, string start = A, string end = A, int pass = 836, int fail = 6, int skip = 126,
                       bool everything = true, int done = 30, int planned = 30, bool cancelled = false, bool blender = true, string kernels = "Both",
                       int hour = 12)
        => BakeTestRunRecord.Line(new DateTime(2026, 12, 28, hour, 15, 3, DateTimeKind.Utc), loaded, start, end, pass, fail, skip, 267.649,
                                  everything, 19, 21, done, planned, cancelled, blender, kernels);

    [Fact]
    public void The_line_is_the_one_the_reader_is_tested_on()
    {
        Assert.StartsWith("run v1 tier=bake-tests utc=2026-12-28T12:15:03Z verdict=FAIL pass=836 fail=6 skip=126 minutes=267.6 set=everything rows=19/21 done=30/30 ", SharedLine);
        Assert.Equal(SharedLine, Line());
    }

    [Fact]
    public void The_file_bears_the_name_the_reader_looks_for() => Assert.Equal("haf_slow_tier_runs.txt", BakeTestRunRecord.FileName);

    [Theory]
    [InlineData(0, "T00:15:03Z")]
    [InlineData(15, "T15:15:03Z")]      // a 24-hour clock: 3 in the afternoon is not 03
    [InlineData(23, "T23:15:03Z")]
    public void The_time_is_on_a_24_hour_clock(int hour, string written) => Assert.Contains(" utc=2026-12-28" + written + " ", Line(hour: hour));

    [Fact]
    public void A_run_without_blender_says_so() => Assert.Contains(" cancelled=0 blender=0 kernels=Both ", Line(blender: false));

    [Theory]
    [InlineData(836, 6, "FAIL")]
    [InlineData(836, 0, "PASS")]
    [InlineData(0, 0, "NONE")]      // an all-skipped run verified nothing: not a PASS
    [InlineData(0, 3, "FAIL")]
    public void The_verdict_is_fail_on_any_failure_and_pass_only_when_something_passed(int pass, int fail, string word)
    {
        Assert.Equal(word, BakeTestRunRecord.Verdict(pass, fail));
        Assert.Contains(" verdict=" + word + " pass=" + pass + " fail=" + fail + " ", Line(pass: pass, fail: fail));
    }

    [Fact]
    public void A_partial_or_stopped_run_says_so()
    {
        Assert.Contains(" set=partial ", Line(everything: false));
        Assert.Contains(" done=12/30 cancelled=1 ", Line(done: 12, planned: 30, cancelled: true));
    }

    [Fact]
    public void Three_commit_readings_are_kept_apart_and_an_unreadable_one_is_a_dash()
    {
        Assert.EndsWith(" rev=" + A + " revStart=" + B + " revEnd=" + C, Line(start: B, end: C));   // loaded, start, end: in that order
        Assert.EndsWith(" rev=" + A + " revStart=" + B + " revEnd=-", Line(start: B, end: ""));
        Assert.EndsWith(" rev=- revStart=- revEnd=-", Line(loaded: null, start: "not a commit", end: A.Substring(0, 39)));
        Assert.EndsWith(" rev=" + A + " revStart=" + A + " revEnd=" + A, Line(loaded: A.ToUpperInvariant()));   // case folded, as GitStamp does
    }

    [Theory]
    [InlineData("Both", "Both")]
    [InlineData("", "-")]
    [InlineData(null, "-")]
    [InlineData("C++ kernels = on", "C++kernelson")]   // a value never holds a space or an equals sign: the reader splits on them
    public void A_value_never_breaks_the_line_into_more_words(string kernels, string written)
    {
        string line = Line(kernels: kernels);
        Assert.Contains(" kernels=" + written + " rev=", line);
        Assert.Equal(SharedLine.Split(' ').Length, line.Split(' ').Length);
        Assert.DoesNotContain("\n", line);
    }

    [Fact]
    public void Numbers_are_written_the_same_under_a_comma_culture()
    {
        var keep = System.Threading.Thread.CurrentThread.CurrentCulture;
        try
        {
            System.Threading.Thread.CurrentThread.CurrentCulture = new System.Globalization.CultureInfo("nl-NL");
            Assert.Equal(SharedLine, Line());
        }
        finally { System.Threading.Thread.CurrentThread.CurrentCulture = keep; }
    }

    // ---- the Everything set: the rows of the window as (ticked, group, thorough) ----
    static readonly (string group, bool thorough)[] Shape =
        { (null, false), ("smoke", false), ("smoke", true), (null, false), ("lab", false), ("lab", true) };
    static (bool on, string group, bool thorough)[] Ticked(params bool[] on) => Shape.Select((r, i) => (on[i], r.group, r.thorough)).ToArray();

    [Fact]
    public void Everything_is_every_ungrouped_row_and_each_groups_thorough_member()
    {
        Assert.True(BakeTestRunRecord.IsEverything(Ticked(true, false, true, true, false, true)));
        Assert.Equal(new[] { true, false, true, true, false, true }, Shape.Select(r => BakeTestRunRecord.EverythingPicks(r.group, r.thorough)));
    }

    [Theory]
    [InlineData(new[] { true, false, true, false, false, true })]   // one ungrouped row left out
    [InlineData(new[] { true, true, false, true, false, true })]    // the quick twin instead of the thorough one
    [InlineData(new[] { true, false, false, true, false, true })]   // a group with nothing ticked
    [InlineData(new[] { true, true, true, true, false, true })]     // both twins of a group: not what the button picks
    [InlineData(new[] { false, false, false, false, false, false })]
    public void Any_other_choice_of_rows_is_partial(bool[] on) => Assert.False(BakeTestRunRecord.IsEverything(Ticked(on)));

    [Fact]
    public void A_window_without_rows_ran_nothing() => Assert.False(BakeTestRunRecord.IsEverything(new (bool, string, bool)[0]));

    // ---- the report's "Code:" line ----
    [Fact]
    public void The_code_line_names_the_commit_when_all_three_readings_agree()
    {
        string line = BakeTestRunRecord.CodeLine(A, A, A);
        Assert.StartsWith("Code: editor package at " + A + " ", line);
        Assert.DoesNotContain("NO SINGLE COMMIT", line);
    }

    [Theory]
    [InlineData(A, A, B)]      // the checkout moved during the run
    [InlineData(A, B, B)]      // moved after Unity loaded the code, before the run
    [InlineData("", A, A)]     // nothing read at load
    [InlineData(A, "", A)]
    [InlineData("", "", "")]   // not a git checkout at all
    public void The_code_line_names_no_commit_when_they_differ_or_one_is_missing(string loaded, string start, string now)
    {
        string line = BakeTestRunRecord.CodeLine(loaded, start, now);
        Assert.StartsWith("Code: NO SINGLE COMMIT", line);
        foreach (string id in new[] { loaded, start, now }.Where(s => s != ""))
            Assert.Contains(id.Substring(0, 9), line);
        if (new[] { loaded, start, now }.Contains("")) Assert.Contains("an unknown commit", line);
    }

    [Fact]
    public void The_code_line_says_which_reading_is_which()
    {
        string line = BakeTestRunRecord.CodeLine(A, B, C);
        Assert.Contains("Unity loaded the editor package at aaaaaaaaa,", line);
        Assert.Contains("the checkout was at bbbbbbbbb when the run started", line);
        Assert.Contains("is at ccccccccc now", line);
    }

    // ---- the file ----
    [Fact]
    public void Append_adds_a_line_and_keeps_what_was_there()
    {
        string dir = Path.Combine(Path.GetTempPath(), "haf-runrecord-" + Guid.NewGuid().ToString("N").Substring(0, 8), "Logs");
        try
        {
            Assert.Null(BakeTestRunRecord.Append(dir, "first"));    // the folder is made
            Assert.Null(BakeTestRunRecord.Append(dir, "second"));
            Assert.Equal("first\nsecond\n", File.ReadAllText(Path.Combine(dir, BakeTestRunRecord.FileName)));
        }
        finally { try { Directory.Delete(Path.GetDirectoryName(dir), true); } catch { } }
    }

    [Fact]
    public void Append_starts_a_new_line_after_a_line_that_was_cut_off()
    {
        string dir = Path.Combine(Path.GetTempPath(), "haf-runrecord-" + Guid.NewGuid().ToString("N").Substring(0, 8), "Logs");
        try
        {
            Directory.CreateDirectory(dir);
            string path = Path.Combine(dir, BakeTestRunRecord.FileName);
            File.WriteAllText(path, "whole\nrun v1 tier=bake-tests utc=2026-12-2");   // a writer that died mid-line
            Assert.Null(BakeTestRunRecord.Append(dir, "next"));
            Assert.Equal("whole\nrun v1 tier=bake-tests utc=2026-12-2\nnext\n", File.ReadAllText(path));
            File.WriteAllText(path, "");                                               // an empty file gets no blank first line
            Assert.Null(BakeTestRunRecord.Append(dir, "only"));
            Assert.Equal("only\n", File.ReadAllText(path));
        }
        finally { try { Directory.Delete(Path.GetDirectoryName(dir), true); } catch { } }
    }

    [Fact]
    public void Append_reports_a_failure_in_words_and_does_not_throw()
    {
        string file = Path.Combine(Path.GetTempPath(), "haf-runrecord-" + Guid.NewGuid().ToString("N").Substring(0, 8));
        File.WriteAllText(file, "a file where the Logs folder should be");
        try { Assert.False(string.IsNullOrEmpty(BakeTestRunRecord.Append(file, "line"))); }
        finally { File.Delete(file); }
    }
}
