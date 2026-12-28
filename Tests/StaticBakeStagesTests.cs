using System.Linq;
using System.Text.RegularExpressions;
using Xunit;

// THE STATIC BAKE'S STAGES (2026-12-28). The bake was one method until that date; it is a list of stage methods now,
// started by Run() (editor/UniversalBaker.StaticBake.cs). The compiler does not mind a stage that Run() never calls,
// or one it calls twice - the bake would then skip a step, or do it again, and still build. These hold the list.
public class StaticBakeStagesTests
{
    // the stage methods as the file defines them, top to bottom
    static string[] Defined(string source) =>
        Regex.Matches(source, @"(?m)^        BakeResult\?? (\w+)\(\)\r?$").Cast<Match>().Select(m => m.Groups[1].Value).ToArray();

    // the stages Run() starts, in the order it starts them
    static string[] Started(string source)
    {
        var run = Regex.Match(source, @"(?ms)^        internal BakeResult Run\(\)\r?\n        \{(?<body>.*?)^        \}");
        Assert.True(run.Success, "could not locate Run() in UniversalBaker.StaticBake.cs");
        return Regex.Matches(run.Groups["body"].Value, @"(?m)^\s+(?:return|\?\?) (\w+)\(\);?").Cast<Match>().Select(m => m.Groups[1].Value).ToArray();
    }

    [Fact]
    public void Run_starts_every_stage_once_in_the_order_the_file_defines_them()
    {
        string source = BakerSource.StaticBake();
        string[] defined = Defined(source), started = Started(source);
        Assert.Equal(25, defined.Length);                         // a stage added or removed is a decision: change this number with it
        Assert.Equal(defined, started);
        Assert.Equal("CheckName", started.First());
        Assert.Equal("Finish", started.Last());
    }

    [Fact]
    public void Only_the_last_stage_cannot_say_go_on()
    {
        string source = BakerSource.StaticBake();
        // every stage but the last returns `BakeResult?` (null = go on); the last returns the result itself
        var plain = Regex.Matches(source, @"(?m)^        BakeResult (\w+)\(\)\r?$").Cast<Match>().Select(m => m.Groups[1].Value).ToArray();
        Assert.Equal(new[] { "Finish" }, plain);
        // and Run() releases the prepared copy of the source at every exit, as the one method's `using var` did
        Assert.Contains("finally { preparedSource?.Dispose(); }", source);
        Assert.Contains("preparedSource = new StaticPreparation(name);", source);
        Assert.DoesNotContain("using var preparedSource", source);
    }

    [Fact]
    public void The_two_readers_tell_a_stage_that_is_never_started()
    {
        // the rule of the first test, on a made-up file: a defined stage missing from Run() is seen
        string made = "        internal BakeResult Run()\n        {\n            try\n            {\n                return A()   // one\n                    ?? C();   // three\n            }\n            finally { }\n        }\n" +
                      "        BakeResult? A()\n        BakeResult? B()\n        BakeResult C()\n";
        Assert.Equal(new[] { "A", "B", "C" }, Defined(made));
        Assert.Equal(new[] { "A", "C" }, Started(made));
    }
}
