using System;
using System.Collections.Generic;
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

    // ---- what a review of the split found the first three tests could not see (2026-12-28)

    // every line at a member's indent after the constructor: the heads of the class's methods
    static string[] MemberHeads(string source)
    {
        string[] lines = source.Replace("\r\n", "\n").Split('\n');
        int constructor = Array.FindIndex(lines, l => l.StartsWith("        internal StaticBake(BakeConfig cfg)", StringComparison.Ordinal));
        Assert.True(constructor > 0, "could not locate the constructor in UniversalBaker.StaticBake.cs");
        return lines.Skip(constructor + 1).Where(l => Regex.IsMatch(l, @"^ {8}\S") && !l.StartsWith("        //", StringComparison.Ordinal) && l != "        {" && l != "        }").ToArray();
    }

    // A stage written in another shape - with a parameter, a modifier, a body on its own line - is not on the list the
    // first test compares, and a method nothing starts builds without a warning. So every member is accounted for:
    // Run, Lap, and stages of the one shape. And a stage is started from Run() alone.
    [Fact]
    public void Every_method_after_the_constructor_is_Run_Lap_or_a_stage_and_a_stage_is_started_nowhere_else()
    {
        string source = BakerSource.StaticBake();
        string[] heads = MemberHeads(source);
        string[] other = heads.Where(h => h != "        internal BakeResult Run()" && h != "        void Lap(string stage)" && !Regex.IsMatch(h, @"^        BakeResult\?? \w+\(\)$")).ToArray();
        Assert.Empty(other);
        Assert.Equal(27, heads.Length);
        foreach (string stage in Defined(source))
            Assert.True(Regex.Matches(source, @"(?<![\w.])" + stage + @"\(").Count == 2, stage + " is written where it is defined and where Run() starts it, and nowhere else");
    }

    // the fields: every name declared between the class's opening brace and its constructor
    static string[] Fields(string source)
    {
        var block = Regex.Match(source, @"(?s)    sealed class StaticBake\r?\n    \{(?<fields>.*?)        internal StaticBake\(BakeConfig cfg\)");
        Assert.True(block.Success, "could not locate the fields in UniversalBaker.StaticBake.cs");
        var names = new List<string>();
        foreach (string raw in block.Groups["fields"].Value.Split('\n'))
        {
            string line = raw.Trim(); int note = line.IndexOf("//", StringComparison.Ordinal); if (note >= 0) line = line.Substring(0, note);
            foreach (string declaration in line.Split(';'))
            {
                var name = Regex.Match(declaration.Trim(), @"(\w+)$");
                if (name.Success && declaration.Trim().Contains(" ")) names.Add(name.Groups[1].Value);
            }
        }
        return names.ToArray();
    }

    // the places in `code` (strings and comments taken out) that DECLARE `name`: as a local, an out variable, a loop variable or a lambda's parameter
    static string[] DeclarationsOf(string name, string code)
    {
        const string notATypeWord = "return|out|ref|in|else|new|is|as|throw|case|typeof|nameof|await|yield|do|goto|when|where|select|from";
        var local = new Regex(@"(?<![\w.])(?!(?:" + notATypeWord + @")\b)[A-Za-z_][\w.]*(?:<[^;(){}=]*>)?(?:\[[,\s]*\])?\??\s+" + name + @"\s*(?:=(?![=>])|;|,|\)|in\b)");
        var lambda = new Regex(@"(?<![\w.])" + name + @"\s*=>|\((?:\s*\w+\s*,)*\s*" + name + @"\s*(?:,\s*\w+\s*)*\)\s*=>");
        return local.Matches(code).Cast<Match>().Concat(lambda.Matches(code).Cast<Match>()).Select(m => m.Value).ToArray();
    }

    static string CodeOnly(string text) => Regex.Replace(Regex.Replace(text, @"\$?""(?:[^""\\\r\n]|\\.)*""", "\"\""), @"//[^\r\n]*", "");

    // A LOCAL WITH A FIELD'S NAME. In the one method a second declaration of a name did not compile. Here
    // `Texture2D tintMask = ...` inside a stage compiles without a warning: the stage sets a local, and every later
    // stage reads the field, which is still null - for the tint mask, a bake that reports success and ships no mask.
    [Fact]
    public void No_stage_declares_a_name_that_is_a_field()
    {
        string source = BakerSource.StaticBake();
        string[] fields = Fields(source);
        Assert.Equal(68, fields.Length);            // cfg, extraction and the 66 locals of the one method that more than one stage reads
        Assert.Contains("tintMask", fields); Assert.Contains("packedQuads", fields); Assert.Contains("extraction", fields);
        int constructor = source.IndexOf("        internal StaticBake(BakeConfig cfg)", StringComparison.Ordinal);
        string code = CodeOnly(source.Substring(source.IndexOf('\n', constructor)));
        foreach (string field in fields) Assert.True(DeclarationsOf(field, code).Length == 0, "'" + field + "' is a field of the bake and is declared again: " + string.Join(" | ", DeclarationsOf(field, code)));
    }

    [Fact]
    public void The_reader_of_declarations_tells_each_way_a_field_can_be_declared_again()
    {
        // each of these would compile inside a stage and leave the field unset
        Assert.Single(DeclarationsOf("tintMask", CodeOnly("            Texture2D tintMask = (cfg.empireFlags || x) ? a : null;")));
        Assert.Single(DeclarationsOf("chunks", CodeOnly("            var chunks = pagePlan != null ? A() : B();")));
        Assert.Single(DeclarationsOf("packedQuads", CodeOnly("            Dictionary<string, int[]> packedQuads = null;")));
        Assert.Single(DeclarationsOf("chunkSlot", CodeOnly("            int[] chunkSlot = null; string pageRefusal = null;")));
        Assert.Single(DeclarationsOf("useMarked", CodeOnly("            bool useMarked;")));
        Assert.Single(DeclarationsOf("mesh", CodeOnly("            foreach (var mesh in chunks) Save(mesh);")));
        Assert.Single(DeclarationsOf("prefab", CodeOnly("            if (!Load(path, out GameObject prefab)) return Fail(path);")));
        Assert.Single(DeclarationsOf("skel", CodeOnly("            if (!Load(path, out var skel)) return Fail(path);")));
        Assert.Single(DeclarationsOf("mat", CodeOnly("            var names = matList.Select(mat => mat.name).ToArray();")));
        Assert.Single(DeclarationsOf("atlas", CodeOnly("            var names = slotTextures.Select((atlas, slot) => atlas.name).ToArray();")));
        // and these are the field being USED, as the stages use it
        Assert.Empty(DeclarationsOf("tintMask", CodeOnly("            tintMask = (cfg.empireFlags || x) ? a : null;")));
        Assert.Empty(DeclarationsOf("chunkSlot", CodeOnly("            chunks = Split(mesh, name, out chunkSlot, out pageRefusal);")));
        Assert.Empty(DeclarationsOf("objPath", CodeOnly("            else objPath = found != null ? a : objPath;")));
        Assert.Empty(DeclarationsOf("chunks", CodeOnly("            foreach (var chunk in chunks) Save(chunk);")));
        Assert.Empty(DeclarationsOf("atlas", CodeOnly("            return atlas;   // Texture2D atlas = was here")));
        Assert.Empty(DeclarationsOf("name", CodeOnly("            Debug.Log($\"[Factory] {name}: string name = x\");")));
        Assert.Empty(DeclarationsOf("mat", CodeOnly("            slotMats.Add(mat); smr.sharedMaterial = mat;")));
    }
}
