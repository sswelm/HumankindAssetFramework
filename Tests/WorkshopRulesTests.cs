using System;
using System.Collections.Generic;
using System.Linq;
using Xunit;

// The fuse-groupings sidecar must never mark a part the user did not mark (review of 82088d4: name-only restore
// selected every namesake). Rows are (node index, name).
public class WorkshopRulesTests
{
    [Theory]
    [InlineData(0, null, false, true)]
    [InlineData(1, null, false, true)]
    [InlineData(2, null, false, true)]
    [InlineData(3, null, false, false)]
    [InlineData(-1, null, false, false)]
    [InlineData(0, "compressed mesh", false, false)]
    [InlineData(2, "non-triangle primitive", false, false)]
    [InlineData(2, null, true, false)]
    public void Tiny_part_cleanup_uses_known_counts_and_preserves_assignments(int triangles, string blocked, bool assigned, bool expected)
    {
        Assert.Equal(expected, WorkshopRules.ShouldMarkTinyPartForDeletion(triangles, blocked, assigned));
    }

    [Theory]
    [InlineData(true, 0, false)]
    [InlineData(false, 0, false)]
    [InlineData(true, 7, false)]
    [InlineData(false, 7, false)]
    [InlineData(true, 8, true)]
    [InlineData(false, 8, false)]
    public void Deletion_is_hidden_only_in_the_explicit_cleanup_view(bool deleted, int viewMode, bool expected)
    {
        Assert.Equal(expected, WorkshopRules.DeletedPartHiddenByView(deleted, viewMode));
    }

    [Fact]
    public void An_unsupported_row_is_not_auto_deleted_and_its_mark_can_be_reviewed_in_normal_view()
    {
        Assert.False(WorkshopRules.ShouldMarkTinyPartForDeletion(0, "unsupported", false));
        Assert.False(WorkshopRules.DeletedPartHiddenByView(true, 0));
        Assert.True(WorkshopRules.DeletedPartHiddenByView(true, WorkshopRules.HideDeletedView));
    }

    [Fact]
    public void Confirmed_triangle_free_parts_are_auto_deleted_unless_assigned()
    {
        Assert.True(WorkshopRules.ShouldMarkTinyPartForDeletion(0, "Only TRIANGLES primitives can be split safely.", false, triangleFree: true));
        Assert.False(WorkshopRules.ShouldMarkTinyPartForDeletion(0, "Only TRIANGLES primitives can be split safely.", true, triangleFree: true));
        Assert.False(WorkshopRules.ShouldMarkTinyPartForDeletion(0, "Only TRIANGLES primitives can be split safely.", false, triangleFree: false));
    }

    static IList<KeyValuePair<int, string>> Rows(params (int, string)[] rows)
    {
        var l = new List<KeyValuePair<int, string>>();
        foreach (var (i, n) in rows) l.Add(new KeyValuePair<int, string>(i, n));
        return l;
    }

    [Fact]
    public void A_group_name_rides_in_the_sidecar_as_a_comment_and_names_the_shell()
    {
        // "#name|F|deck" is a comment to every earlier reader (the resolver skips '#'), and comes back by letter
        Assert.Equal("#name|F|deck", WorkshopRules.GroupNameLine("F", "  deck "));
        var names = WorkshopRules.ParseGroupNames(new[] { WorkshopRules.SidecarHeader, "#name|F|deck", "#name|G|fore deck", "#name|f|bad", "#name|H|", "#name|IJ|two", "A|0|Deck" });
        Assert.Equal(new Dictionary<string, string> { ["F"] = "deck", ["G"] = "fore deck" }, names);
        var problems = new List<string>();
        var letters = WorkshopRules.ResolveFuseSidecar(new[] { WorkshopRules.SidecarHeader, "#name|F|deck", "F|0|Deck" }, new List<KeyValuePair<int, string>> { new KeyValuePair<int, string>(0, "Deck") }, problems);
        Assert.Equal("F", letters[0]); Assert.Empty(problems);
        // the shell: the group's name, spaces to underscores, else the first part
        Assert.Equal("Fused_F_fore_deck", WorkshopRules.ShellName("F", " fore  deck ", "Material2_2_Part_003"));
        Assert.Equal("Fused_F_Material2_2_Part_003", WorkshopRules.ShellName("F", "", "Material2_2_Part_003"));
        Assert.Equal("Fused_F_a_b", WorkshopRules.ShellName("F", "a|b", "x"));
        // the fused output's sidecar carries the names of the letters it writes, and only those (review of PR #87)
        var forOutput = WorkshopRules.GroupNameLinesFor(new[] { WorkshopRules.SidecarHeader, "F|9|Fused_F_deck", "G|10|Fused_G_x" }, l => l == "F" ? "deck" : l == "H" ? "hidden" : null);
        Assert.Equal(new[] { "#name|F|deck" }, forOutput);
    }

    // the sidecar Save groups and Fuse write (review 7, 2026-12-10: Save groups dropping the "#opt" lines - #349's defect -
    // was a window line no test compiled): head, names, ticks, entries, and the reader gets every tick back by letter
    [Fact]
    public void The_groups_sidecar_carries_the_head_the_names_the_ticks_and_the_entries_in_order()
    {
        var entries = new[] { "B|2|Mast", "A|0|Hull", "A|1|Keel", "C|3|Deck" };
        var head = new[] { WorkshopRules.SidecarHeader, WorkshopRules.SidecarFromPrefix + "boat.glb" };
        var file = WorkshopRules.GroupsSidecarLines(head, entries, l => l == "A" ? "hull" : l == "C" ? "deck" : "",
                                                    l => l == "A" || l == "Z", l => l == "C");
        Assert.Equal(head.Concat(new[] { "#name|A|hull", "#name|C|deck", "#opt|A|zfight", "#opt|C|unseen" }).Concat(entries), file);
        var options = WorkshopRules.ParseGroupOptions(file);
        Assert.Equal(new[] { "A" }, options[WorkshopRules.OptZfight]);   // Z is not a letter in use: no line for it
        Assert.Equal(new[] { "C" }, options[WorkshopRules.OptUnseen]);
        Assert.Equal(new Dictionary<string, string> { ["A"] = "hull", ["C"] = "deck" }, WorkshopRules.ParseGroupNames(file));
        // nothing ticked, nothing named: the head and the entries alone
        Assert.Equal(head.Concat(entries), WorkshopRules.GroupsSidecarLines(head, entries, l => null, l => false, l => false));
    }

    [Fact]
    public void A_groups_ticks_ride_in_the_sidecar_as_comments_and_come_back_by_letter()
    {
        // critical review 2026-12-07: the per-group z-fighting and unseen-faces ticks lived only in the window
        var lines = WorkshopRules.GroupOptionLines(new[] { "B", "A", "", null, "A", "C" }, l => l == "A" || l == "C", l => l == "A" || l == "Z");
        Assert.Equal(new[] { "#opt|A|zfight", "#opt|A|unseen", "#opt|C|zfight" }, lines);   // letter order, only letters in use, z-fighting first
        var sidecar = new[] { WorkshopRules.SidecarHeader, "#name|A|hull" }.Concat(lines)
            .Concat(new[] { "#opt|a|zfight", "#opt|DE|zfight", "#opt|D|shine", "#opt|D", "#opt|E|zfight|x", "A|0|Hull", "C|3|Deck" }).ToArray();
        var options = WorkshopRules.ParseGroupOptions(sidecar);
        Assert.Equal(new[] { "A", "C" }, options[WorkshopRules.OptZfight].OrderBy(x => x));   // a lower-case letter, two letters, an unknown option, a short or long line: ignored
        Assert.Equal(new[] { "A" }, options[WorkshopRules.OptUnseen].OrderBy(x => x));
        Assert.Empty(WorkshopRules.ParseGroupOptions(null)[WorkshopRules.OptZfight]);
        // every earlier reader takes the "#opt" lines for comments: the letters, the names and the entry count are as before
        var problems = new List<string>();
        var letters = WorkshopRules.ResolveFuseSidecar(sidecar, new List<KeyValuePair<int, string>> { new KeyValuePair<int, string>(0, "Hull"), new KeyValuePair<int, string>(3, "Deck") }, problems);
        Assert.Equal("A", letters[0]); Assert.Equal("C", letters[3]); Assert.Empty(problems);
        Assert.Equal(new Dictionary<string, string> { ["A"] = "hull" }, WorkshopRules.ParseGroupNames(sidecar));
        Assert.Equal(new[] { "A", "C" }, WorkshopRules.SidecarLetters(sidecar));
        Assert.Equal(new[] { "#name|A|hull" }, WorkshopRules.GroupNameLinesFor(sidecar, l => l == "A" ? "hull" : null));
        var migrated = WorkshopRules.MigrateSidecarNames(sidecar, new List<(int, string, string)> { (0, "Hull", "Hull"), (3, "Deck", "Deck") });
        Assert.Equal(sidecar, migrated);   // the renaming pass leaves the tick lines as they are
    }

    [Fact]
    public void A_sidecar_written_before_the_unique_renaming_follows_the_renamed_parts()
    {
        // review of PR #85, P1: the file names nodes 0 and 2 both "Deck"; the rows call node 2 "Deck_3". Lines that name
        // a part as the file did move to the unique name; a v1 line, a comment and a line that fits neither name pass through
        var parts = new List<(int, string, string)> { (0, "Deck", "Deck"), (2, "Deck", "Deck_3"), (5, "Mast", "Mast") };
        string[] lines = { WorkshopRules.SidecarHeader, "A|0|Deck", "B|2|Deck", "X|5|Mast", "C|2|Other", "D|Deck", "E|9|Deck" };
        var refusedLines = new List<string>();
        string[] migrated = WorkshopRules.MigrateSidecarNames(lines, parts, refusedLines);
        // "D|Deck" (no index) and "E|9|Deck" (node 9 is no Deck) name a part the file has twice: refused, not left for the
        // resolver to hand to the one row still called Deck (review of PR #85, third round)
        Assert.Equal(new[] { WorkshopRules.SidecarHeader, "A|0|Deck", "B|2|Deck_3", "X|5|Mast", "C|2|Other" }, migrated);
        Assert.Equal(2, refusedLines.Count);
        Assert.Contains(refusedLines, q => q.StartsWith("'Deck' names 2 parts in the file and no node index is given", StringComparison.Ordinal));
        Assert.Contains(refusedLines, q => q.StartsWith("'Deck' names 2 parts in the file and node 9 is not one of them", StringComparison.Ordinal));
        // and the resolver, which used to fall back by name onto node 0 for the B line, now marks node 2
        var problems = new List<string>();
        var got = WorkshopRules.ResolveFuseSidecar(new[] { WorkshopRules.SidecarHeader, "A|0|Deck", "B|2|Deck_3", "X|5|Mast" }, parts.Select(p => new KeyValuePair<int, string>(p.Item1, p.Item3)).ToList(), problems);
        Assert.Equal("A", got[0]); Assert.Equal("B", got[2]); Assert.Equal("X", got[5]);
        Assert.Empty(WorkshopRules.MigrateSidecarNames(null, parts));
        // the legacy layout, name in the middle, index last (no v2 header): the same migration; a line without an index passes through
        var legacyRefused = new List<string>();
        Assert.Equal(new[] { "A|Deck|0", "B|Deck_3|2", "C|Other|2" }, WorkshopRules.MigrateSidecarNames(new[] { "A|Deck|0", "B|Deck|2", "D|Deck", "C|Other|2" }, parts, legacyRefused));
        Assert.Single(legacyRefused);
        var legacy = WorkshopRules.ResolveFuseSidecar(new[] { "A|Deck|0", "B|Deck_3|2" }, parts.Select(p => new KeyValuePair<int, string>(p.Item1, p.Item3)).ToList(), problems);
        Assert.Equal("A", legacy[0]); Assert.Equal("B", legacy[2]);
        // a part literally named "Hull|3" beside two Hulls (review of PR #85, fourth round): "A|Hull|3" reads two ways, the
        // migration leaves it alone, and the resolver refuses it as it always did
        var twoReadings = new List<(int, string, string)> { (0, "Hull", "Hull"), (3, "Hull", "Hull_2"), (5, "Hull|3", "Hull|3") };
        var stillAmbiguous = new List<string>();
        Assert.Equal(new[] { "A|Hull|3" }, WorkshopRules.MigrateSidecarNames(new[] { "A|Hull|3" }, twoReadings, stillAmbiguous));
        Assert.Empty(stillAmbiguous);
        var refusedByResolver = new List<string>();
        Assert.Empty(WorkshopRules.ResolveFuseSidecar(new[] { "A|Hull|3" }, twoReadings.Select(q => new KeyValuePair<int, string>(q.Item1, q.Item3)).ToList(), refusedByResolver));
        Assert.Single(refusedByResolver);
    }

    [Fact]
    public void A_namesake_saved_alone_comes_back_alone()
    {
        var rows = Rows((3, "Panel"), (7, "Panel"), (9, "Hull"));
        var refused = new List<string>();
        var got = WorkshopRules.ResolveFuseSidecar(new[] { WorkshopRules.SidecarHeader, WorkshopRules.SidecarLine("A", "Panel", 3) }, rows, refused);
        Assert.Equal(new Dictionary<int, string> { [3] = "A" }, got);
        Assert.Empty(refused);
    }

    [Fact]
    public void Namesakes_in_different_groups_keep_their_own_letters()
    {
        var rows = Rows((3, "Panel"), (7, "Panel"));
        var got = WorkshopRules.ResolveFuseSidecar(new[] { "A|Panel|3", "B|Panel|7" }, rows, null);
        Assert.Equal("A", got[3]); Assert.Equal("B", got[7]); Assert.Equal(2, got.Count);
    }

    [Fact]
    public void An_old_name_only_line_applies_only_where_the_name_is_unique()
    {
        var rows = Rows((3, "Panel"), (7, "Panel"), (9, "Hull"));
        var refused = new List<string>();
        var got = WorkshopRules.ResolveFuseSidecar(new[] { "A|Panel", "B|Hull" }, rows, refused);
        Assert.Equal(new Dictionary<int, string> { [9] = "B" }, got);   // "Panel" refused, nothing guessed
        Assert.Single(refused); Assert.Contains("Panel", refused[0]); Assert.Contains("2 parts", refused[0]);
    }

    [Fact]
    public void A_moved_index_falls_back_to_a_unique_name_and_an_unknown_name_is_refused()
    {
        var rows = Rows((9, "Hull"), (10, "Deck"));
        var refused = new List<string>();
        var got = WorkshopRules.ResolveFuseSidecar(new[] { "A|Hull|5", "A|Mast|6", "C|Deck|9" }, rows, refused);   // re-export: Hull moved 5 -> 9; index 9 no longer "Deck"
        Assert.Equal("A", got[9]); Assert.Equal("C", got[10]); Assert.Equal(2, got.Count);
        Assert.Single(refused); Assert.Contains("Mast", refused[0]);
    }

    [Fact]
    public void A_name_containing_the_delimiter_never_lands_on_another_part()
    {
        // review of 0a8b56e: "A|Hull|Port|3" (old layout, name in the middle) was read as name "Hull" and marked Hull.
        // v2 puts the name LAST under a header line: nothing after it, nothing to guess.
        var rows = Rows((1, "Hull"), (3, "Hull|Port"), (4, "Deck|1"));
        var refused = new List<string>();
        var v2 = new[] { WorkshopRules.SidecarHeader, WorkshopRules.SidecarLine("A", "Hull|Port", 3), WorkshopRules.SidecarLine("C", "Deck|1", 4) };
        var got = WorkshopRules.ResolveFuseSidecar(v2, rows, refused);
        Assert.Equal(new Dictionary<int, string> { [3] = "A", [4] = "C" }, got);
        Assert.Empty(refused);
        Assert.Equal("A|3|Hull|Port", WorkshopRules.SidecarLine("A", "Hull|Port", 3));

        // the old layouts still read: "B|Hull|Port" (no index) is the whole remainder; "A|Hull|Port|3" resolves by index
        got = WorkshopRules.ResolveFuseSidecar(new[] { "B|Hull|Port" }, rows, refused);
        Assert.Equal(new Dictionary<int, string> { [3] = "B" }, got);
        got = WorkshopRules.ResolveFuseSidecar(new[] { "A|Hull|Port|3" }, rows, refused);
        Assert.Equal(new Dictionary<int, string> { [3] = "A" }, got);
        Assert.Empty(refused);
    }

    [Fact]
    public void A_re_export_that_moves_a_part_never_lands_its_group_on_a_namesake_with_a_numeric_suffix()
    {
        // review of 6db9a00: old-layout "A|Hull|3", Hull re-exported to node 5, another part called "Hull|3".
        // Reading 1 (name Hull, index 3): node 3 is not Hull, but Hull is unique -> 5. Reading 2 (name "Hull|3") -> 7.
        // Two different parts: refused, not chosen.
        var rows = Rows((5, "Hull"), (7, "Hull|3"), (3, "Keel"));
        var refused = new List<string>();
        var got = WorkshopRules.ResolveFuseSidecar(new[] { "A|Hull|3" }, rows, refused);
        Assert.Empty(got); Assert.Single(refused); Assert.Contains("2 different parts", refused[0]);

        // the v2 line for the same save is unambiguous: Hull moved, Hull is unique -> 5
        got = WorkshopRules.ResolveFuseSidecar(new[] { WorkshopRules.SidecarHeader, "A|3|Hull" }, rows, null);
        Assert.Equal(new Dictionary<int, string> { [5] = "A" }, got);
        // and if the index still matches, the old layout is settled by it even with the namesake around
        got = WorkshopRules.ResolveFuseSidecar(new[] { "A|Hull|3" }, Rows((3, "Hull"), (9, "Other")), null);
        Assert.Equal(new Dictionary<int, string> { [3] = "A" }, got);
        // but index-match plus a unique part named by the whole remainder is still two fits -> refused
        got = WorkshopRules.ResolveFuseSidecar(new[] { "A|Hull|3" }, Rows((3, "Hull"), (7, "Hull|3")), refused);
        Assert.Empty(got); Assert.Equal(2, refused.Count);
    }

    [Fact]
    public void Malformed_lines_and_bad_letters_are_ignored()
    {
        var rows = Rows((1, "Hull"));
        var got = WorkshopRules.ResolveFuseSidecar(new[] { "", "no bar", "[|Hull|1", "AB|Hull|1", "A||1", " a|Hull|1 " }, rows, null);
        Assert.Empty(got);
        got = WorkshopRules.ResolveFuseSidecar(new[] { WorkshopRules.SidecarHeader, "Z|1|Hull" }, rows, null);   // A–Z since 2026-09-16
        Assert.Equal(new Dictionary<int, string> { [1] = "Z" }, got);
        Assert.Equal("A|1|Hull", WorkshopRules.SidecarLine("A", "Hull", 1));
    }

    [Fact]
    public void A_damaging_weld_leads_the_fuse_status_worst_group_first()
    {
        Assert.Null(WorkshopRules.WeldDamageSummary(2.288, new List<(string, int, int, double, double, int, int)>()));
        Assert.Null(WorkshopRules.WeldDamageSummary(2.288, null));

        // the RSS Centurion's U and C at 2.288 permille: faces and surface as the fuse measured them, the part counts this test's
        string two = WorkshopRules.WeldDamageSummary(2.288, new List<(string, int, int, double, double, int, int)> { ("U", 33431, 38205, 14324973.7, 13077506.4, 0, 111), ("C", 76940, 76940, 156343.9, 0.0, 239, 239) });
        var lines = two.Split('\n');
        Assert.Equal("⚠ WELD DAMAGE IN 2 GROUPS: the weld dial is at 2.288‰, not 0. Unless you raised it to close gaps, set \"Fuse — weld seams closer than\" (below the preview) to 0 and Fuse again.", lines[0]);
        Assert.Equal("   ⊕C: 76,940 of 76,940 faces flattened to nothing, 0% of its surface kept, 239 of 239 parts mostly gone", lines[1]);    // the worst first, whatever its letter
        Assert.Equal("   ⊕U: 33,431 of 38,205 faces flattened to nothing, 91.3% of its surface kept", lines[2]);                               // no part mostly gone: nothing said about parts
        Assert.Equal("", lines[3]); Assert.Equal(4, lines.Length);                                                // ends on a newline: the status's own first line follows

        string one = WorkshopRules.WeldDamageSummary(0.5, new List<(string, int, int, double, double, int, int)> { ("K", 80, 20080, 10004.0, 10000.0, 1, 2) });
        Assert.StartsWith("⚠ WELD DAMAGE IN 1 GROUP: the weld dial is at 0.5‰, not 0.", one);
        Assert.Contains("⊕K: 80 of 20,080 faces flattened to nothing, 100% of its surface kept, 1 of 2 parts mostly gone", one);   // a davit beside a deck

        // seven damaged groups: the six worst are named, the seventh is counted (the Centurion had twenty)
        var seven = new List<(string, int, int, double, double, int, int)>();
        for (int i = 0; i < 7; i++) seven.Add((((char)('A' + i)).ToString(), 10, 100, 100.0, 10.0 * i, 0, 1));   // A keeps 0%, G keeps 60%
        var many = WorkshopRules.WeldDamageSummary(1, seven).Split('\n');
        Assert.StartsWith("⚠ WELD DAMAGE IN 7 GROUPS", many[0]);
        Assert.StartsWith("   ⊕A: ", many[1]); Assert.StartsWith("   ⊕F: ", many[6]);
        Assert.Equal("   … and 1 more (each group's line is in the report)", many[7]);
        Assert.DoesNotContain(many, l => l.Contains("⊕G"));

        // worst = the smaller of surface kept and faces kept: a group stretched into shards keeps (or gains) surface and
        // still leads. Six groups 2 faces in 100 flat and 97% kept; G 90 in 100 flat with 120% of its surface.
        var shards = new List<(string, int, int, double, double, int, int)>();
        for (int i = 0; i < 6; i++) shards.Add((((char)('A' + i)).ToString(), 2, 100, 100.0, 97.0 + 0.1 * i, 0, 1));
        shards.Add(("G", 90, 100, 100.0, 120.0, 0, 1));
        var sorted = WorkshopRules.WeldDamageSummary(1, shards).Split('\n');
        Assert.StartsWith("   ⊕G: 90 of 100 faces flattened to nothing, 120% of its surface kept", sorted[1]);
        Assert.StartsWith("   ⊕A: ", sorted[2]);
        Assert.DoesNotContain(sorted, l => l.Contains("⊕F"));   // the least harmed is the one left to the count
    }

    [Fact]
    public void Mirrored_parts_still_reversed_lead_the_fuse_status_most_faces_first()
    {
        Assert.Null(WorkshopRules.MirroredCheckSummary(null));
        Assert.Null(WorkshopRules.MirroredCheckSummary(new List<(string, int, int)>()));

        var one = WorkshopRules.MirroredCheckSummary(new List<(string, int, int)> { ("A", 1, 1) }).Split('\n');
        Assert.StartsWith("⚠ MIRRORED PARTS STILL REVERSED IN 1 GROUP (1 face, 1 part mostly reversed): this file stores its mirrored parts already facing outward", one[0]);
        Assert.EndsWith("Try \"Check mirrored parts\" and Fuse again.", one[0]);
        Assert.Equal("   ⊕A×1", one[1]); Assert.Equal("", one[2]); Assert.Equal(3, one.Length);

        // fourteen groups: the twelve with the most faces are named, most first, equal counts by letter; two are counted
        var many = new List<(string, int, int)>();
        for (int i = 0; i < 14; i++) many.Add((((char)('A' + i)).ToString(), 1, 100 * (i / 2 + 1)));   // A,B 100; C,D 200; ... M,N 700
        var lines = WorkshopRules.MirroredCheckSummary(many).Split('\n');
        Assert.StartsWith("⚠ MIRRORED PARTS STILL REVERSED IN 14 GROUPS (5,600 faces, 14 parts mostly reversed):", lines[0]);
        Assert.Equal("   ⊕M×700  ⊕N×700  ⊕K×600  ⊕L×600  ⊕I×500  ⊕J×500  ⊕G×400  ⊕H×400  ⊕E×300  ⊕F×300  ⊕C×200  ⊕D×200  … and 2 more", lines[1]);
    }

    [Fact]
    public void Skinned_parts_fused_are_said_once_for_the_run_by_group_letter()
    {
        Assert.Null(WorkshopRules.SkinnedFuseSummary(null));
        Assert.Null(WorkshopRules.SkinnedFuseSummary(new List<(string, int, double)>()));

        // a skeleton in its bind pose: the preview and the shell agree, and the line says so
        var one = WorkshopRules.SkinnedFuseSummary(new List<(string, int, double)> { ("G", 1, 0) }).Split('\n');
        Assert.Equal("1 skinned part fused in 1 group, in the pose the model's skeleton holds them (what a glTF viewer shows), which is where this preview draws them. The shell is a static part: the model's own skeleton and animation no longer move it.", one[0]);
        Assert.Equal("   ⊕G×1", one[1]); Assert.Equal("", one[2]); Assert.Equal(3, one.Length);

        // the WW1 anti-tank gun's five groups, by letter whatever order they come in; the farthest group's distance is the one said
        var gun = WorkshopRules.SkinnedFuseSummary(new List<(string, int, double)> { ("R", 14, 25.489825), ("G", 2, 25.489821), ("M", 1, 25.489826), ("H", 16, 25.489828), ("L", 14, 25.489826) }).Split('\n');
        Assert.Equal("47 skinned parts fused in 5 groups, in the pose the model's skeleton holds them (what a glTF viewer shows): up to 25.4898 from where this preview draws them. The preview draws a skinned part unposed, so after a Probe of the output a shell and a skinned part left unfused look that far apart here; they are not. The shells are static parts: the model's own skeleton and animation no longer move them.", gun[0]);
        Assert.Equal("   ⊕G×2  ⊕H×16  ⊕L×14  ⊕M×1  ⊕R×14", gun[1]);

        // fourteen groups: twelve are named, two counted
        var many = new List<(string, int, double)>();
        for (int i = 0; i < 14; i++) many.Add((((char)('A' + i)).ToString(), 1000, 0));
        var lines = WorkshopRules.SkinnedFuseSummary(many).Split('\n');
        Assert.StartsWith("14,000 skinned parts fused in 14 groups", lines[0]);
        Assert.EndsWith("⊕L×1000  … and 2 more", lines[1]);
    }

    [Fact]
    public void The_weld_dial_prints_with_the_decimals_it_needs()
    {
        Assert.Equal("0", WorkshopRules.WeldText(0));
        Assert.Equal("0.5", WorkshopRules.WeldText(0.5));
        Assert.Equal("2.288", WorkshopRules.WeldText(2.288));
        Assert.Equal("0.0004", WorkshopRules.WeldText(0.0004));   // "0‰, not 0" was what three decimals made of it
        Assert.Equal("1E-15", WorkshopRules.WeldText(1e-15));
        Assert.Contains("weld: 0.0004 permille of each group's own length (parts the Cutter's Split cut from one mesh: of that mesh)", WorkshopRules.FuseReport("s.glb", "o.glb", 0.0004, new List<WorkshopRules.FuseGroupReport>()).Split('\n'));
    }

    [Fact]
    public void The_fuse_report_puts_every_island_and_stitched_part_on_its_own_line()
    {
        var groups = new List<WorkshopRules.FuseGroupReport>
        {
            new WorkshopRules.FuseGroupReport { Letter = "A", Changed = true, PartNames = new[] { "Object_6", "Object_8" },
                Details = new[] { "Fused 2 part(s) -> 'Object_6_Fused': 10 -> 8 verts", "largest islands: 40 faces (6% boundary, kept, 3 rewound); 12 faces (50% boundary, kept, 0 rewound)", "stitched parts: Object_8 90% verts shared, 94% of its touching faces lying on them" },
                Warnings = new[] { "1 lap/trim strip(s) lying on the other parts' surface: 'Object_8'." } },
            new WorkshopRules.FuseGroupReport { Letter = "B", Changed = false, PartNames = new[] { "Object_54" }, Details = new string[0], Warnings = new[] { "Nothing to fuse: the chosen parts carry no triangles." } },
        };
        string text = WorkshopRules.FuseReport(@"D:\m\ship.glb", @"D:\m\ship_split.glb", 0.5, groups);
        var lines = text.Split('\n');
        Assert.Contains(@"source: D:\m\ship.glb", lines);
        Assert.Contains("weld: 0.5 permille of each group's own length (parts the Cutter's Split cut from one mesh: of that mesh)", lines);
        Assert.Contains("== group A — 2 part(s)", lines);
        Assert.Contains("parts: Object_6, Object_8", lines);
        Assert.Contains("WARNING: 1 lap/trim strip(s) lying on the other parts' surface: 'Object_8'.", lines);
        Assert.Contains("Fused 2 part(s) -> 'Object_6_Fused': 10 -> 8 verts", lines);
        Assert.Contains("largest islands:", lines);
        Assert.Contains("  40 faces (6% boundary, kept, 3 rewound)", lines);
        Assert.Contains("  12 faces (50% boundary, kept, 0 rewound)", lines);
        Assert.Contains("stitched parts:", lines);
        Assert.Contains("  Object_8 90% verts shared, 94% of its touching faces lying on them", lines);
        Assert.Contains("== group B — 1 part(s) — NOTHING FUSED", lines);
        Assert.Contains("WARNING: Nothing to fuse: the chosen parts carry no triangles.", lines);
    }

    [Fact]
    public void Output_names_chain_by_suffix()
    {
        Assert.Equal("ship_cut", WorkshopRules.NextOutputName("ship", "_cut"));
        Assert.Equal("ship_cut2", WorkshopRules.NextOutputName("ship_cut", "_cut"));
        Assert.Equal("ship_cut3", WorkshopRules.NextOutputName("ship_cut2", "_cut"));
        Assert.Equal("ship_cut10", WorkshopRules.NextOutputName("ship_cut9", "_cut"));
        Assert.Equal("ship_split", WorkshopRules.NextOutputName("ship", "_split"));
        Assert.Equal("ship_split2", WorkshopRules.NextOutputName("ship_split", "_split"));
        Assert.Equal("ship_split_cut", WorkshopRules.NextOutputName("ship_split", "_cut"));   // a different operation: appended, not counted
        Assert.Equal("ship_cut_split_cut", WorkshopRules.NextOutputName("ship_cut_split", "_cut"));
        Assert.Equal("ship_CUT2", WorkshopRules.NextOutputName("ship_CUT", "_cut"));   // case-insensitive match keeps the source spelling
    }

    [Fact]
    public void Merge_percent_takes_decimals_with_a_dot_or_a_comma()
    {
        Assert.Equal(0.3f, WorkshopRules.ParseMergePct("0.3"));
        Assert.Equal(0.3f, WorkshopRules.ParseMergePct("0,3"));        // a Dutch numpad types a comma
        Assert.Equal(0.25f, WorkshopRules.ParseMergePct(" 0,25 % "));
        Assert.Equal(0.125f, WorkshopRules.ParseMergePct("0.125"));    // three decimals kept
        Assert.Equal(0.001f, WorkshopRules.ParseMergePct("0.0005"));   // rounded to three, never silently to 0
        Assert.Equal(10f, WorkshopRules.ParseMergePct("25"));          // clamped to the slider's range
        Assert.Equal(0f, WorkshopRules.ParseMergePct("-1"));
        Assert.Null(WorkshopRules.ParseMergePct("abc"));
        Assert.Null(WorkshopRules.ParseMergePct(""));
        Assert.Equal("0.125", WorkshopRules.MergePctText(0.125f));
        Assert.Equal("1", WorkshopRules.MergePctText(1f));
    }

    [Fact]
    public void A_restored_row_maps_the_serializers_empty_values_back_to_null()
    {
        // Unity gives a null string back as "" and a null array as an empty one: "" read as a skip reason
        // marked every Cutter row "skipped" after a script reload.
        Assert.Null(WorkshopRules.RestoredReason(""));
        Assert.Null(WorkshopRules.RestoredReason(null));
        Assert.Equal("GPU-instanced node", WorkshopRules.RestoredReason("GPU-instanced node"));

        // so the window never holds "" as a reason: the round trip through the serializer is lossless
        Assert.Null(WorkshopRules.AnalyzerReason(null));
        Assert.Equal("Draco-compressed", WorkshopRules.AnalyzerReason("Draco-compressed"));
        Assert.Equal(WorkshopRules.UnnamedAnalyzerReason, WorkshopRules.AnalyzerReason(""));
        foreach (string held in new[] { null, "", "Draco-compressed" })
        {
            string live = WorkshopRules.AnalyzerReason(held);
            string saved = live ?? "";   // what the serializer writes
            Assert.Equal(live, WorkshopRules.RestoredReason(saved));
        }

        Assert.Null(WorkshopRules.RestoredBox(new float[0]));
        Assert.Null(WorkshopRules.RestoredBox(null));
        Assert.Null(WorkshopRules.RestoredBox(new[] { 1f, 2f }));
        var box = new[] { 1f, 2f, 3f };
        Assert.Same(box, WorkshopRules.RestoredBox(box));
    }

    [Fact]
    public void Reload_keeps_explicitly_empty_node_names_in_legacy_sidecar_ambiguity_checks()
    {
        // Node 0 has no name, nodes 1 and 2 have explicit empty names. The old sidecar's index
        // no longer identifies a blank-named node. A fourth node matches only the literal reading.
        var restored = new[] {
            (index: 0, fileName: "", name: "node 0"),
            (index: 1, fileName: "", name: ""),
            (index: 2, fileName: "", name: ""),
            (index: 3, fileName: "|0", name: "|0")
        }.Select(row => (row.index, WorkshopRules.RestoredFileName(row.fileName, row.name), row.name)).ToArray();
        Assert.Null(restored[0].Item2);
        Assert.Equal("", restored[1].Item2);
        Assert.Equal("|0", restored[3].Item2);

        var problems = new List<string>();
        var lines = WorkshopRules.MigrateSidecarNames(new[] { "X| |0" }, restored, problems);
        var marks = WorkshopRules.ResolveFuseSidecar(lines, Rows((0, "node 0"), (1, ""), (2, ""), (3, "|0")), problems);
        Assert.Empty(marks);
        Assert.Single(problems);
    }

    [Fact]
    public void Merge_percent_slider_is_square_root_scaled_and_snaps_to_hundredths()
    {
        float top = WorkshopRules.MergePctToSlider(WorkshopRules.MergePctMax);
        Assert.InRange(WorkshopRules.MergePctToSlider(1f) / top, 0.31f, 0.32f);   // 0-1 % is a third of the track, not a tenth
        Assert.Equal(0f, WorkshopRules.MergePctFromSlider(0f));
        Assert.Equal(WorkshopRules.MergePctMax, WorkshopRules.MergePctFromSlider(top));
        foreach (float pct in new[] { 0f, 0.01f, 0.3f, 0.45f, 1f, 2.5f, 10f })   // a hundredths value survives the round trip
            Assert.Equal(pct, WorkshopRules.MergePctFromSlider(WorkshopRules.MergePctToSlider(pct)));
        Assert.Equal(0.49f, WorkshopRules.MergePctFromSlider(0.7f));
    }

    [Fact]
    public void Letters_pass_down_to_the_children_a_split_or_cut_created()
    {
        // source: node 3 "Hull" marked A, node 5 "Deck" marked B. Output: 3 lost its mesh to children 10 and 11 (_Part_001/_002),
        // 5 was cut into 12 and 13; node 7 is an unmarked part; node 20 is a grandchild of 3 (a cut of a split)
        var letters = new Dictionary<int, string> { [3] = "A", [5] = "B" };
        var table = new List<KeyValuePair<int, int>> { new KeyValuePair<int, int>(3, -1), new KeyValuePair<int, int>(5, -1), new KeyValuePair<int, int>(7, -1),
            new KeyValuePair<int, int>(10, 3), new KeyValuePair<int, int>(11, 3), new KeyValuePair<int, int>(12, 5), new KeyValuePair<int, int>(13, 5), new KeyValuePair<int, int>(20, 10) };
        var got = WorkshopRules.TransferLetters(letters, table, new HashSet<int> { 7, 10, 11, 12, 13, 20 }, 8);   // mesh nodes only (3 and 5 are meshless now); the source had 8 nodes
        Assert.Equal(new Dictionary<int, string> { [10] = "A", [11] = "A", [20] = "A", [12] = "B", [13] = "B" }, got);
        // a marked node that still carries its mesh keeps its own letter
        var kept = WorkshopRules.TransferLetters(letters, table, new HashSet<int> { 3, 7 }, 8);
        Assert.Equal(new Dictionary<int, string> { [3] = "A" }, kept);
        // a child that EXISTED before the split (index below the source's node count) never inherits: the hull's unmarked
        // prop stays unmarked, and a marked pre-existing child keeps its own letter (review of 26b4571)
        var withProp = new List<KeyValuePair<int, int>>(table) { new KeyValuePair<int, int>(4, 3), new KeyValuePair<int, int>(6, 3) };
        var lettersProp = new Dictionary<int, string> { [3] = "A", [6] = "C" };
        var got2 = WorkshopRules.TransferLetters(lettersProp, withProp, new HashSet<int> { 4, 6, 10, 11 }, 8);
        Assert.Equal(new Dictionary<int, string> { [6] = "C", [10] = "A", [11] = "A" }, got2);
        // splitting the UNMARKED prop (node 4, child of the marked hull) gives its pieces nothing: inheritance stops at the
        // first original node, the prop, and takes its lack of a letter — never the grandparent's (review of 4caf027)
        var propSplit = new List<KeyValuePair<int, int>>(withProp) { new KeyValuePair<int, int>(30, 4), new KeyValuePair<int, int>(31, 4) };
        var got3 = WorkshopRules.TransferLetters(lettersProp, propSplit, new HashSet<int> { 6, 10, 11, 30, 31 }, 8);
        Assert.Equal(new Dictionary<int, string> { [6] = "C", [10] = "A", [11] = "A" }, got3);
        // while a cut of a split piece (new under new under the marked hull) still reaches the hull
        var cutOfSplit = new List<KeyValuePair<int, int>>(propSplit) { new KeyValuePair<int, int>(40, 10) };
        var got4 = WorkshopRules.TransferLetters(lettersProp, cutOfSplit, new HashSet<int> { 40 }, 8);
        Assert.Equal(new Dictionary<int, string> { [40] = "A" }, got4);
    }

    [Fact]
    public void The_highlight_moves_to_the_next_row_when_a_mark_hides_the_current_one()
    {
        Assert.Equal(3, WorkshopRules.NextHighlight(2, 5));    // the row after it
        Assert.Equal(3, WorkshopRules.NextHighlight(4, 5));    // at the end of the list: the row before it
        Assert.Equal(1, WorkshopRules.NextHighlight(0, 5));
        Assert.Equal(-1, WorkshopRules.NextHighlight(0, 1));   // it was the only row: nothing left to highlight
        Assert.Equal(-1, WorkshopRules.NextHighlight(-1, 5));  // nothing was highlighted
        Assert.Equal(-1, WorkshopRules.NextHighlight(5, 5));   // out of range
    }

    [Fact]
    public void The_list_scrolls_to_keep_the_highlighted_row_in_view()
    {
        // rows 22 tall, a 330-tall view; a row above the view lands a margin below the top, one below lands a margin
        // above the bottom, one in view leaves the scroll alone, and nothing scrolls above zero
        Assert.Equal(0f, WorkshopRules.RevealScroll(0, 22, 500, 330));            // the first row, from far down: top
        Assert.Equal(22 * 41 - 330 + 8f, WorkshopRules.RevealScroll(22 * 40, 22 * 41, 0, 330));   // row 40, below the view: a margin above the bottom
        Assert.Equal(50 - 8f, WorkshopRules.RevealScroll(50, 72, 500, 330));      // a row above the view: a margin below the top
        Assert.Equal(22 * 30f, WorkshopRules.RevealScroll(22 * 40, 22 * 41, 22 * 30, 330));   // row 40 with the view at row 30: in view, unchanged
        Assert.Equal(100f, WorkshopRules.RevealScroll(150, 172, 100, 330));       // already in view: unchanged
        Assert.Equal(100f, WorkshopRules.RevealScroll(100 + 8, 130, 100, 330));   // exactly at the margin: unchanged
    }

    static float[] V(float x, float y, float z) => new[] { x, y, z };

    [Fact]
    public void The_mirror_is_the_part_whose_box_is_the_reflection_across_the_centreline()
    {
        // side axis 0; a hull half each side, a keel on the centreline, a stray chain link far to one side
        var mins = new List<float[]> { V(-9, 5.8f, 7), V(0, 5.8f, 7), V(-0.5f, -10, 14), V(30, 190, 3300), V(-1, 8, 100), V(0.6f, 8, 100), V(-1.2f, 8, 100), null };
        var maxs = new List<float[]> { V(0, 8.9f, 180), V(9.1f, 8.91f, 180), V(0.5f, -9, 180), V(31, 191, 3301), V(-0.6f, 9, 101), V(1, 9, 101), V(-0.8f, 9, 101), null };
        var tris = new List<int> { 1475, 1348, 300, 120, 50, 52, 50, 0 };
        float centre = WorkshopRules.MirrorCentre(mins, maxs, 0);
        Assert.InRange(centre, -0.05f, 0.05f);   // voted by the pairs: the stray link at 30 has no partner and no vote
        Assert.Equal(1, WorkshopRules.FindMirror(mins, maxs, tris, 0, 0, centre, out bool self)); Assert.False(self);   // Object_14 -> Object_1782: different triangle counts, same box
        Assert.Equal(0, WorkshopRules.FindMirror(mins, maxs, tris, 1, 0, centre, out self));
        Assert.Equal(-1, WorkshopRules.FindMirror(mins, maxs, tris, 2, 0, centre, out self)); Assert.True(self);   // the keel is its own mirror
        Assert.Equal(-1, WorkshopRules.FindMirror(mins, maxs, tris, 3, 0, centre, out self)); Assert.False(self);   // the stray link has none
        Assert.Equal(5, WorkshopRules.FindMirror(mins, maxs, tris, 4, 0, centre, out self));   // a small fitting and its twin
        Assert.Equal(4, WorkshopRules.FindMirror(mins, maxs, tris, 5, 0, centre, out self));   // the near copy at index 6 sits 0.2 off — outside 3 % of a 1 m part
        Assert.Equal(-1, WorkshopRules.FindMirror(mins, maxs, tris, 6, 0, centre, out self));
        Assert.Equal(-1, WorkshopRules.FindMirror(mins, maxs, tris, 7, 0, centre, out self));  // unmeasured
        // exact duplicates: the closer triangle count breaks the tie
        var dmins = new List<float[]> { V(-2, 0, 0), V(1, 0, 0), V(1, 0, 0) }; var dmaxs = new List<float[]> { V(-1, 1, 1), V(2, 1, 1), V(2, 1, 1) };
        Assert.Equal(2, WorkshopRules.FindMirror(dmins, dmaxs, new List<int> { 100, 80, 99 }, 0, 0, 0f, out self));
        // a review's four parts: an exact pair at -5/+5, a keel at 0, one unmatched fitting at 30.5 — the median said 2.5
        var rmins = new List<float[]> { V(-6, 0, 0), V(4, 0, 0), V(-0.5f, -1, 0), V(30, 5, 0) }; var rmaxs = new List<float[]> { V(-4, 1, 3), V(6, 1, 3), V(0.5f, 0, 3), V(31, 6, 1) };
        float rc = WorkshopRules.MirrorCentre(rmins, rmaxs, 0);
        Assert.Equal(0f, rc, 3);
        Assert.Equal(1, WorkshopRules.FindMirror(rmins, rmaxs, new List<int> { 10, 10, 5, 3 }, 0, 0, rc, out self));
        Assert.Equal(-1, WorkshopRules.FindMirror(rmins, rmaxs, new List<int> { 10, 10, 5, 3 }, 2, 0, rc, out self)); Assert.True(self);
        // review of 3148c73: four identical fittings clustered on one side vote six pairs among themselves — three genuine
        // pairs vote three; a part counts once per cluster, so the six genuine parts beat the four strays
        var cmins = new List<float[]> { V(-5, 0, 0), V(4, 0, 0), V(-3, 2, 0), V(2, 2, 0), V(-8, 4, 0), V(7, 4, 0), V(29.9f, 9, 0), V(30, 9, 0), V(30.1f, 9, 0), V(30.2f, 9, 0) };
        var cmaxs = new List<float[]> { V(-4, 1, 3), V(5, 1, 3), V(-2, 3, 3), V(3, 3, 3), V(-7, 5, 3), V(8, 5, 3), V(30.4f, 9.5f, 0.5f), V(30.5f, 9.5f, 0.5f), V(30.6f, 9.5f, 0.5f), V(30.7f, 9.5f, 0.5f) };
        Assert.Equal(0f, WorkshopRules.MirrorCentre(cmins, cmaxs, 0), 3);
        // no two parts alike: the median still serves (a lone hull half beside its keel)
        Assert.Equal(1.5f, WorkshopRules.MirrorCentre(new List<float[]> { V(0, 0, 0), V(1, 0, 0) }, new List<float[]> { V(1, 1, 1), V(4, 2, 2) }, 0), 3);
        // an off-centre model along the other side axis
        var omins = new List<float[]> { V(0, 0, 4), V(0, 0, 12) }; var omaxs = new List<float[]> { V(1, 1, 8), V(1, 1, 16) };
        float oc = WorkshopRules.MirrorCentre(omins, omaxs, 2);
        Assert.Equal(10f, oc, 3);
        Assert.Equal(1, WorkshopRules.FindMirror(omins, omaxs, new List<int> { 1, 1 }, 0, 2, oc, out self));
    }

    [Fact]
    public void A_fused_output_s_sidecar_names_each_shell_under_its_letter_and_keeps_an_unfused_group_s_parts()
    {
        var groups = new List<KeyValuePair<string, IList<KeyValuePair<int, string>>>> {
            new KeyValuePair<string, IList<KeyValuePair<int, string>>>("A", Rows((5, "Object_5"), (7, "Object_7"))),
            new KeyValuePair<string, IList<KeyValuePair<int, string>>>("B", Rows((9, "Object_9"))) };
        var shells = new Dictionary<string, KeyValuePair<int, string>> { ["A"] = new KeyValuePair<int, string>(1940, "Fused_A_Object_5"), ["B"] = new KeyValuePair<int, string>(-1, null) };   // B produced nothing
        var lines = WorkshopRules.FusedOutputSidecarLines(groups, shells);
        Assert.Equal(new[] { "A|1940|Fused_A_Object_5", "B|9|Object_9" }, lines);
        // ...and the lines read back as the letters they carry
        var refusedLines = new List<string>();
        var restored = WorkshopRules.ResolveFuseSidecar(new[] { WorkshopRules.SidecarHeader }.Concat(lines).ToArray(), Rows((9, "Object_9"), (1940, "Fused_A_Object_5")), refusedLines);
        Assert.Empty(refusedLines);
        Assert.Equal("A", restored[1940]); Assert.Equal("B", restored[9]);
    }

    [Fact]
    public void The_marks_sidecar_rides_the_fuse_sidecar_s_format_with_S_and_X()
    {
        // the Splitter's checks and both windows' deletion marks: S = split, X = delete, resolved by node index and name
        var lines = new[] { WorkshopRules.SidecarHeader, WorkshopRules.SidecarLine("S", "Hull", 3), WorkshopRules.SidecarLine("X", "Chain", 921) };
        var problems = new List<string>();
        var marks = WorkshopRules.ResolveFuseSidecar(lines, Rows((3, "Hull"), (921, "Chain"), (922, "Chain2")), problems);
        Assert.Empty(problems);
        Assert.Equal("S", marks[3]); Assert.Equal("X", marks[921]); Assert.False(marks.ContainsKey(922));
    }

    [Fact]
    public void Rows_carry_over_a_reprobe_only_while_the_file_at_the_path_is_the_same_file()
    {
        // 2026-09-27, user: "I marked Material2_27 for split and when I moved to the model fuser I expected
        // Material2_27_Part_001 to be ungrouped because it is a new part, instead it was marked with the wrong group
        // or deleted, as if it got shifted somehow". The checks, deletion marks and group letters cross a re-probe by
        // NODE INDEX. The Splitter had just rewritten the Fuser's source in place, so the path matched, the marks were
        // carried over, and index 626 - one part in the old file - was the first piece of another in the new one.
        const string path = "D:/ships/salegs_revenge_split.glb";
        Assert.True(WorkshopRules.RowsStillDescribe(path, "231713668@1", path, "231713668@1"));            // untouched: the rows still describe it
        Assert.False(WorkshopRules.RowsStillDescribe(path, "231713668@1", path, "232590124@2"));           // rewritten in place: they do not
        Assert.False(WorkshopRules.RowsStillDescribe(path, "231713668@1", path, "231713668@2"));           // same length, later write: still a different file
        Assert.False(WorkshopRules.RowsStillDescribe(path, "231713668@1", "D:/ships/other.glb", "9@1"));   // another file altogether
        Assert.False(WorkshopRules.RowsStillDescribe(path, "231713668@1", path, ""));                      // unreadable or gone: treat as changed
        Assert.False(WorkshopRules.RowsStillDescribe("", "", path, "231713668@1"));                        // nothing probed yet
        // the path itself is the OS's: slashes and case do not make it another file
        Assert.True(WorkshopRules.RowsStillDescribe("D:/ships/A.glb", "7@1", "D:\\ships\\a.glb", "7@1"));
    }

    [Fact]
    public void The_overwrite_dialog_names_the_work_saved_beside_the_file()
    {
        // 2026-09-27: re-splitting the original over an existing split output replaced that output's sidecars — 508
        // deletion marks and 108 checks — and the dialog had said only "Overwrite existing file?".
        Assert.Equal("out.glb", WorkshopRules.OverwriteWarning("out.glb", 0, 0));   // nothing saved beside it: the path alone
        string both = WorkshopRules.OverwriteWarning("out.glb", 508, 22);
        Assert.StartsWith("out.glb", both);
        Assert.Contains("508 mark(s) (Split, Tear and Delete)", both);
        Assert.Contains("22 group letter(s)", both);
        Assert.DoesNotContain("0 group letter(s)", WorkshopRules.OverwriteWarning("out.glb", 508, 0));
        Assert.Contains("508 mark(s)", WorkshopRules.OverwriteWarning("out.glb", 508, 0));
        // what happens to it is said per operation (review of PR #324): a split or cut carries it by geometry and asks
        // only when none of it is found; a Fuse rewrites the groupings from its own run
        Assert.Contains("carried to the new pieces by geometry", both);
        Assert.DoesNotContain("carried", WorkshopRules.OverwriteWarning("out.glb", 0, 22, fuse: true));
        Assert.Contains("is replaced", WorkshopRules.OverwriteWarning("out.glb", 0, 22, fuse: true));
    }

    const string ShaA = "da39a3ee5e6b4b0d3255bfef95601890afd80709";   // SHA-1 of nothing at all: a known 40-hex identity
    const string ShaB = "2fd4e1c67a2d28fced849ee1bb76e7391b93eb12";

    [Fact]
    public void The_source_identity_is_the_bytes_and_nothing_else()
    {
        // Outside review of PR #99, three rounds: a name is not an identity (two directories can each hold a
        // ship.glb), and neither is a name plus a size (two files can share one, an edit can leave one unchanged).
        Assert.Equal("", WorkshopRules.SourceIdentity(null, "x"));
        Assert.Equal(40, WorkshopRules.SourceIdentity(new byte[0], "").Length);
        Assert.NotEqual(WorkshopRules.SourceIdentity(new byte[] { 1, 2, 3 }, "s"), WorkshopRules.SourceIdentity(new byte[] { 1, 2, 4 }, "s"));   // same size, different bytes
        Assert.Equal(WorkshopRules.SourceIdentity(new byte[] { 7, 7 }, "s"), WorkshopRules.SourceIdentity(new byte[] { 7, 7 }, "s"));
        // …AND THE SETTINGS THAT MADE THE PIECES (fourth round): Hull_CutA keeps its name when the plane moves from
        // 30 % to 70 %, so the same bytes cut differently are not the same pieces - and not "Same"
        var hull = new byte[] { 9, 9, 9 };
        string at30 = WorkshopRules.CutSettings(28, 0, 1, 0.30, 45), at70 = WorkshopRules.CutSettings(28, 0, 1, 0.70, 45);
        Assert.NotEqual(WorkshopRules.SourceIdentity(hull, at30), WorkshopRules.SourceIdentity(hull, at70));
        Assert.Equal(WorkshopRules.SidecarFit.Unknown, WorkshopRules.JudgeSidecar("hull.glb|" + WorkshopRules.SourceIdentity(hull, at30), WorkshopRules.SourceIdentity(hull, at70), 10, 10));
        Assert.Equal(WorkshopRules.SidecarFit.Same, WorkshopRules.JudgeSidecar("hull.glb|" + WorkshopRules.SourceIdentity(hull, at30), WorkshopRules.SourceIdentity(hull, at30), 10, 10));
        // a split's pieces follow the merge distance and the checked parts, in any order
        Assert.Equal(WorkshopRules.SplitSettings(1, new[] { 5, 3 }, new[] { 12 }), WorkshopRules.SplitSettings(1.0, new[] { 3, 5 }, new[] { 12 }));
        Assert.NotEqual(WorkshopRules.SplitSettings(1, new[] { 3, 5 }, null), WorkshopRules.SplitSettings(1, new[] { 3, 5, 6 }, null));
        Assert.NotEqual(WorkshopRules.SplitSettings(1, new[] { 3 }, null), WorkshopRules.SplitSettings(2, new[] { 3 }, null));
        // EXACT, NOT AS DISPLAYED (fifth round): a plane rounded to four decimals let two cuts a hair apart share an
        // identity while a face lay between them; the doubles the cut used are what is hashed
        Assert.NotEqual(WorkshopRules.CutSettings(28, 0, 1, 0.300004, 45), WorkshopRules.CutSettings(28, 0, 1, 0.300006, 45));
        Assert.NotEqual(WorkshopRules.CutSettings(28, 0, 1, 0.3, 45.004), WorkshopRules.CutSettings(28, 0, 1, 0.3, 45.006));
        Assert.NotEqual(WorkshopRules.SplitSettings(1.0004, new[] { 3 }, null), WorkshopRules.SplitSettings(1.0006, new[] { 3 }, null));
        Assert.Equal(WorkshopRules.CutSettings(28, 0, 1, 0.1 + 0.2, 45), WorkshopRules.CutSettings(28, 0, 1, 0.1 + 0.2, 45));   // the same double is the same string
        // the marker carries the name for the reader and the identity for the rule; older markers carry no identity
        Assert.Equal(ShaA, WorkshopRules.StatedIdentity(WorkshopRules.ParseSidecarFrom(new[] { WorkshopRules.SidecarFromLine("ship.glb", ShaA) })));
        Assert.Equal("", WorkshopRules.StatedIdentity("ship.glb"));          // first cut of this branch: a name
        Assert.Equal("", WorkshopRules.StatedIdentity("ship.glb|232590124"));   // second cut: a name and a size
        Assert.Equal("", WorkshopRules.StatedIdentity(""));
    }

    [Fact]
    public void A_sidecar_beside_an_output_is_kept_when_proven_and_asked_about_otherwise()
    {
        // the merge resolves the old sidecar against the NEW file by name, and a name proves nothing on its own — cut
        // one model to out.glb, cut an unrelated one to the same path, and "Object_1" inherits the first's delete mark
        Assert.Equal(WorkshopRules.SidecarFit.Same, WorkshopRules.JudgeSidecar("ship.glb|" + ShaA, ShaA, 345, 345));
        Assert.Equal(WorkshopRules.SidecarFit.Same, WorkshopRules.JudgeSidecar("moved.glb|" + ShaA.ToUpperInvariant(), ShaA, 345, 3));   // renamed, moved, few pieces left: still the same bytes, still proven
        // NOT proven is a QUESTION, never a threshold (third round: 4 valid decisions of 10 were thrown out one way,
        // generic names let through the other): another identity, an older marker, or none at all all ask
        Assert.Equal(WorkshopRules.SidecarFit.Unknown, WorkshopRules.JudgeSidecar("ship.glb|" + ShaB, ShaA, 345, 345));   // re-exported, or another ship.glb - the user knows which
        Assert.Equal(WorkshopRules.SidecarFit.Unknown, WorkshopRules.JudgeSidecar("ship.glb|" + ShaB, ShaA, 10, 4));      // four of ten still fit: not discarded for them
        Assert.Equal(WorkshopRules.SidecarFit.Unknown, WorkshopRules.JudgeSidecar("ship.glb|232590124", ShaA, 345, 345));
        Assert.Equal(WorkshopRules.SidecarFit.Unknown, WorkshopRules.JudgeSidecar("", ShaA, 345, 345));
        Assert.Equal(WorkshopRules.SidecarFit.Unknown, WorkshopRules.JudgeSidecar("", ShaA, 345, 1));                    // one generic name: still their call, with "1 of 345" in front of them
        // nothing to keep needs no question
        Assert.Equal(WorkshopRules.SidecarFit.Nothing, WorkshopRules.JudgeSidecar("ship.glb|" + ShaA, ShaA, 345, 0));
        Assert.Equal(WorkshopRules.SidecarFit.Nothing, WorkshopRules.JudgeSidecar("", ShaA, 0, 0));
        // and the question carries the counts and the origin
        string q = WorkshopRules.KeepOrReplaceQuestion("ship.glb|" + ShaB, "salegs_revenge.glb", 345, 345, 909, 4);
        Assert.Contains("written from 'ship.glb'", q);
        Assert.Contains("this cut is from 'salegs_revenge.glb'", q);
        Assert.Contains("345 of 345 group letter(s)", q);
        Assert.Contains("4 of 909 mark(s)", q);
        Assert.Contains("written before the source was recorded", WorkshopRules.KeepOrReplaceQuestion("", "x.glb", 0, 0, 10, 4));
        Assert.DoesNotContain("group letter", WorkshopRules.KeepOrReplaceQuestion("", "x.glb", 0, 0, 10, 4));
    }

    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    public void Unmatched_geometry_requires_confirmation_even_with_the_same_source_identity(int namesResolved)
    {
        Assert.Equal(WorkshopRules.SidecarFit.Unknown,
            WorkshopRules.JudgeSidecar("ship.glb|" + ShaA, ShaA, 1, namesResolved, geometryUnmatched: true));
    }

    [Fact]
    public void Output_sidecar_counts_unresolved_delete_marks_and_excludes_split_and_tear_checks()
    {
        var lines = new[] { WorkshopRules.SidecarHeader, "S|1|Hull", "T|2|Mast", " X |3|Deck ", "", " #X|1|Comment" };
        Assert.Equal(1, WorkshopRules.CountSavedOutputEntries(lines, marks: true));
        Assert.Equal(3, WorkshopRules.CountSavedOutputEntries(lines, marks: false));
        Assert.Equal(0, WorkshopRules.CountSavedOutputEntries(new[] { "S|Hull", "T|Mast" }, marks: true));
    }

    [Fact]
    public void The_source_marker_survives_an_ordinary_save_of_the_sidecar()
    {
        // Outside review of PR #99, second round: Split/Cut stamped the marker, and the ordinary "Save groups" /
        // "Save marks" paths rewrote the file without it — so editing the split output in the Fuser erased the
        // provenance, and the next re-cut fell back to judging the sidecar on name overlap alone.
        var written = new[] { WorkshopRules.SidecarHeader, WorkshopRules.SidecarFromLine("salegs_revenge.glb", ShaA),
                              WorkshopRules.SidecarLine("A", "Hull", 3) };
        string kept = WorkshopRules.SidecarFromKept(written);                 // what a Save must carry over
        Assert.Equal("salegs_revenge.glb|" + ShaA, kept);
        var saved = new[] { WorkshopRules.SidecarHeader, WorkshopRules.SidecarFromPrefix + kept,
                            WorkshopRules.SidecarLine("A", "Hull", 3), WorkshopRules.SidecarLine("B", "Deck", 4) };
        Assert.Equal(WorkshopRules.SidecarFit.Same, WorkshopRules.JudgeSidecar(WorkshopRules.ParseSidecarFrom(saved), ShaA, 2, 2));
        Assert.Equal("", WorkshopRules.SidecarFromKept(new[] { WorkshopRules.SidecarHeader }));   // a hand-made file states nothing, and stays that way
    }

    [Fact]
    public void The_source_line_round_trips_and_the_readers_step_over_it()
    {
        // it lives in the head beside #name, so every reader of these files must ignore it
        var lines = new[] { WorkshopRules.SidecarHeader, WorkshopRules.SidecarFromLine("salegs_revenge.glb", ShaA),
                            WorkshopRules.GroupNameLine("A", "Anker"), WorkshopRules.SidecarLine("A", "Hull", 3) };
        Assert.Equal("salegs_revenge.glb|" + ShaA, WorkshopRules.ParseSidecarFrom(lines));
        Assert.Equal("", WorkshopRules.ParseSidecarFrom(new[] { WorkshopRules.SidecarHeader }));
        var names = WorkshopRules.ParseGroupNames(lines);
        Assert.Single(names);
        Assert.Equal("Anker", names["A"]);
        var problems = new List<string>();
        var letters = WorkshopRules.ResolveFuseSidecar(lines, Rows((3, "Hull")), problems);
        Assert.Empty(problems);
        Assert.Equal("A", letters[3]);
        Assert.Single(letters);
    }

    [Fact]
    public void The_fuse_report_lists_every_island_when_given_them()
    {
        var g = new WorkshopRules.FuseGroupReport { Letter = "A", Changed = true, PartNames = new[] { "P" }, Warnings = new string[0],
            Details = new[] { "Fused 1 part(s)", "largest islands: a; b; c; d; e; f" }, Islands = new[] { "a", "b", "c", "d", "e", "f", "g" } };
        var lines = WorkshopRules.FuseReport("s.glb", "o.glb", 0, new[] { g }).Split('\n');
        Assert.Contains("islands (7, largest first):", lines);
        Assert.Contains("  g", lines);
        Assert.DoesNotContain("largest islands:", lines);   // the abbreviated line is replaced by the complete list
    }
}
