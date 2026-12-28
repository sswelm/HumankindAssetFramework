using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using Xunit;

/// <summary>The vehicle_rig drill's jobs writer (tools/vehiclerig-drill/VehicleRigJobs.cs): WHICH saved recipes become jobs.
/// Until 2026-12-26 a recipe whose source was over 40 MB was left unless --all was given, and the drill gave --all only under
/// FULL=1: 13 of the 68 saved recipes - the Galliot (267 MB), the one real hull-along-Y oar model, among them - skipped every
/// default parity run while the C# route baked them (the ninth critical review). Every recipe is the default now; a cap is
/// something the caller asks for, and --all still overrides it. A folder of recipes written here, with sources of known sizes.</summary>
public class VehicleRigJobsTests : IDisposable
{
    readonly string root = Path.Combine(Path.GetTempPath(), "haf-vehiclerig-jobs-" + Guid.NewGuid().ToString("N").Substring(0, 10));
    readonly string recipes, work;

    public VehicleRigJobsTests()
    {
        recipes = Path.Combine(root, "recipes"); work = Path.Combine(root, "work");
        Directory.CreateDirectory(recipes);
        // sources of 0.25 MB, 1 MB and 3 MB (the cap is megabytes of 1,048,576 bytes), and one of 1 MB with a second model of 1.5 MB
        Recipe("a_small", Source("small.glb", 262144));
        Recipe("b_medium", Source("medium.glb", 1048576));
        Recipe("c_large", Source("large.fbx", 3 * 1048576));
        Recipe("d_merged", Source("first.glb", 1048576), Source("second.glb", 1572864));
        Recipe("e_blend", Source("scene.blend", 4 * 1048576));   // Blender's own importer: left whatever the cap
    }

    public void Dispose() { try { Directory.Delete(root, true); } catch { } }

    string Source(string name, int bytes)
    {
        string path = Path.Combine(root, "models", name); Directory.CreateDirectory(Path.GetDirectoryName(path));
        File.WriteAllBytes(path, new byte[bytes]);
        return path.Replace('\\', '/');
    }

    void Recipe(string key, string source, string second = null)
    {
        string json = "{\"srcFile\":\"" + source + "\",\"outGlb\":\"" + (root.Replace('\\', '/') + "/models/" + key + "_Spin.glb") + "\",\"frames\":15,"
                    + (second == null ? "" : "\"srcFile2\":\"" + second + "\",") + "\"parts\":[]}";
        File.WriteAllText(Path.Combine(recipes, key + ".json"), json);
    }

    (int rc, List<string[]> rows) Run(params string[] options)
    {
        var output = new StringWriter(CultureInfo.InvariantCulture);
        int rc = VehicleRigJobs.Run(new[] { recipes, work }.Concat(options).ToArray(), output);
        return (rc, output.ToString().Split(new[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries).Select(l => l.Split('\t')).ToList());
    }
    static string[] Keys(List<string[]> rows, string kind) => rows.Where(r => r[0] == kind).Select(r => r[1]).ToArray();

    [Fact]
    public void Every_recipe_is_a_job_by_default_whatever_its_size()
    {
        var (rc, rows) = Run();
        Assert.Equal(0, rc);
        Assert.Equal(new[] { "a_small", "b_medium", "c_large", "d_merged" }, Keys(rows, "JOB"));
        // the one recipe left is left for its source's kind, not its size
        var left = Assert.Single(rows.Where(r => r[0] == "LEFT"));
        Assert.Equal("e_blend", left[1]);
        Assert.Equal("the source is .blend: Blender's own importer, not read here", left[2]);
        Assert.Equal(5, rows.Count);
    }

    /// <summary>The old default itself: a source of 41 MB (the Galliot's side of the old 40 MB line) is a job when no cap is
    /// asked for, and is left - by name, with its size - when 40 is.</summary>
    [Fact]
    public void A_source_over_the_old_forty_megabytes_is_a_job_unless_forty_is_asked_for()
    {
        string huge = Path.Combine(root, "models", "huge.glb");
        using (var stream = new FileStream(huge, FileMode.Create)) stream.SetLength(41L * 1048576);   // the length is what counts: nothing is written
        Recipe("z_huge", huge.Replace('\\', '/'));
        var (rc, rows) = Run();
        Assert.Equal(0, rc);
        Assert.Contains("z_huge", Keys(rows, "JOB"));
        Assert.Equal(new[] { "e_blend" }, Keys(rows, "LEFT"));
        (rc, rows) = Run("--max-mb", "40");
        Assert.Equal(0, rc);
        Assert.DoesNotContain("z_huge", Keys(rows, "JOB"));
        Assert.Equal("over 40 MB (41.0 MB; the cap was asked for: without VEHICLERIG_MAX_MB, or with FULL=1, it is taken)", rows.Single(r => r[0] == "LEFT" && r[1] == "z_huge")[2]);
    }

    /// <summary>The cap is on the megabytes of the source PLUS its second model: 0.25, 1, 3 and 1 + 1.5 = 2.5.</summary>
    [Theory]
    [InlineData("2", new[] { "a_small", "b_medium" }, new[] { "c_large", "d_merged" })]             // 3 and 2.5 are over 2
    [InlineData("2.5", new[] { "a_small", "b_medium", "d_merged" }, new[] { "c_large" })]            // 2.5 is not OVER 2.5
    [InlineData("1", new[] { "a_small", "b_medium" }, new[] { "c_large", "d_merged" })]              // 1 is not over 1
    [InlineData("0.5", new[] { "a_small" }, new[] { "b_medium", "c_large", "d_merged" })]
    [InlineData("0.1", new string[0], new[] { "a_small", "b_medium", "c_large", "d_merged" })]
    [InlineData("40", new[] { "a_small", "b_medium", "c_large", "d_merged" }, new string[0])]        // the old default: nothing here is over it
    public void A_cap_that_is_asked_for_leaves_the_recipes_over_it_by_name(string cap, string[] jobs, string[] capped)
    {
        var (rc, rows) = Run("--max-mb", cap);
        Assert.Equal(0, rc);
        Assert.Equal(jobs, Keys(rows, "JOB"));
        var over = rows.Where(r => r[0] == "LEFT" && r[2].StartsWith("over ", StringComparison.Ordinal)).ToList();
        Assert.Equal(capped, over.Select(r => r[1]));
        // the reason says the cap, the size and how to take the recipe - and has the shape tools/vehiclerig_drill.sh counts by
        // (`^LEFT<TAB>.*<TAB>over .* MB`)
        Assert.All(over, r => Assert.StartsWith("over " + cap + " MB (", r[2]));
        Assert.All(over, r => Assert.EndsWith(" MB; the cap was asked for: without VEHICLERIG_MAX_MB, or with FULL=1, it is taken)", r[2]));
        if (capped.Contains("d_merged")) Assert.Contains("(2.5 MB;", over.Single(r => r[1] == "d_merged")[2]);
        if (capped.Contains("c_large")) Assert.Contains("(3.0 MB;", over.Single(r => r[1] == "c_large")[2]);
        Assert.Equal(new[] { "e_blend" }, rows.Where(r => r[0] == "LEFT" && !r[2].StartsWith("over ", StringComparison.Ordinal)).Select(r => r[1]));
    }

    /// <summary>FULL=1 (the drill's --all) means what it meant: every recipe, whatever cap stands beside it, in either order.</summary>
    [Theory]
    [InlineData("--all")]
    [InlineData("--max-mb", "0.5", "--all")]
    [InlineData("--all", "--max-mb", "0.5")]
    public void All_takes_every_recipe_whatever_the_cap(params string[] options)
    {
        var (rc, rows) = Run(options);
        Assert.Equal(0, rc);
        Assert.Equal(new[] { "a_small", "b_medium", "c_large", "d_merged" }, Keys(rows, "JOB"));
        Assert.Equal(new[] { "e_blend" }, Keys(rows, "LEFT"));
    }

    /// <summary>A cap that is no number above zero is not a sample: the usage line and exit 2 (the drill FAILS on it; before, a
    /// mistyped cap fell through to "no recipe with a readable source", a SKIP).</summary>
    [Theory]
    [InlineData("--max-mb")]
    [InlineData("--max-mb", "abc")]
    [InlineData("--max-mb", "0")]
    [InlineData("--max-mb", "-5")]
    [InlineData("--max-mb", "nan")]
    [InlineData("--max-mb", "inf")]
    [InlineData("--max-mb", "1e999")]
    [InlineData("--max-mb", "1,5")]
    [InlineData("--every")]
    public void Options_that_are_not_the_tools_are_refused_with_the_usage_line(params string[] options)
    {
        var (rc, rows) = Run(options);
        Assert.Equal(2, rc);
        Assert.Equal("usage: VehicleRigJobs.exe <recipes dir> <work dir> [--max-mb N] [--all]", Assert.Single(rows)[0]);
        Assert.False(Directory.Exists(work));   // nothing was written
    }

    [Fact]
    public void The_cap_rule_itself()
    {
        // (megabytes, cap, all) -> left
        Assert.False(VehicleRigJobs.OverCap(267.0, null, false));    // the Galliot, no cap asked: a job
        Assert.True(VehicleRigJobs.OverCap(267.0, 40.0, false));     // ... under the old default: left
        Assert.False(VehicleRigJobs.OverCap(267.0, 40.0, true));     // ... FULL=1: a job
        Assert.False(VehicleRigJobs.OverCap(40.0, 40.0, false));     // at the cap is not over it
        Assert.True(VehicleRigJobs.OverCap(40.0001, 40.0, false));
        Assert.False(VehicleRigJobs.OverCap(double.MaxValue, null, false));
    }

    [Fact]
    public void A_missing_source_and_an_unreadable_recipe_keep_their_statuses()
    {
        // the statuses the drill reads (3: a SKIP, 1: a FAIL) are as they were
        Recipe("f_missing", (root.Replace('\\', '/') + "/models/not-there.glb"));
        var (rc, rows) = Run();
        Assert.Equal(3, rc);
        Assert.Equal(new[] { "f_missing" }, Keys(rows, "UNAVAILABLE"));
        File.WriteAllText(Path.Combine(recipes, "g_broken.json"), "{ not json");
        (rc, rows) = Run();
        Assert.Equal(1, rc);
        Assert.Equal(new[] { "g_broken" }, Keys(rows, "INVALID"));
    }
}
