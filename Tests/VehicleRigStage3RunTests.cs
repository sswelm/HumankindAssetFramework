using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Xunit;

// THE RIG STAGE'S STAGES (2026-12-28). Stage 3 of the vehicle rig was one method, RunStage3, until that date; it is the
// class BlenderVehicleRig.Stage3Run now (editor/BlenderVehicleRig.Stage3.cs), and Run() starts its 19 stages. What the
// rig IS stays held to Blender by tools/vehiclerig_drill.sh. These hold what the split made possible and the compiler
// does not see: a stage Run() no longer starts, a method nothing calls, a stage started twice, and a local declared
// with a field's name - the stage then sets the local and every later stage reads a field that was never set.
// (The rules of StaticBakeStagesTests, on this class's shape.)
public class VehicleRigStage3RunTests
{
    // Stage order matters because a later stage reads fields set by an earlier one.
    static readonly string[] Stages =
    {
        "CheckScene", "ClusterWheels", "ClusterRotors", "StartArmature", "AddWheelBones", "AddTurretBone", "AddGunBones",
        "AddRollBackArm", "AddTrailBones", "AddTrackBones", "AddSailBones", "ReadNameSets", "AddFlagBones", "AddOarBones",
        "SkinTreads", "BuildRest", "SkinParts", "JoinPerBone", "PublishState"
    };

    // The local functions of the one method, now methods: read by the stages, never a stage themselves.
    static readonly string[] Helpers = { "Find", "FindOpt", "WorldBbox", "MaxOf", "AddBone", "CombinedBox", "Up", "Keel", "BoxOf", "NameSet", "Walk" };

    static string EditorDir()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir != null && !File.Exists(Path.Combine(dir.FullName, "editor", "BlenderVehicleRig.Stage3.cs"))) dir = dir.Parent;
        Assert.True(dir != null, "could not find editor/BlenderVehicleRig.Stage3.cs above the test assembly");
        return Path.Combine(dir.FullName, "editor");
    }

    static SyntaxNode Root(string file)
    {
        var options = new CSharpParseOptions(LanguageVersion.CSharp9, preprocessorSymbols: new[] { "UNITY_EDITOR" });
        var tree = CSharpSyntaxTree.ParseText(File.ReadAllText(file), options, file);
        Assert.Empty(tree.GetDiagnostics().Where(diagnostic => diagnostic.Severity == DiagnosticSeverity.Error));
        return tree.GetRoot();
    }

    static SyntaxNode Root() => Root(Path.Combine(EditorDir(), "BlenderVehicleRig.Stage3.cs"));

    static ClassDeclarationSyntax Run3() => Assert.Single(Root().DescendantNodes().OfType<ClassDeclarationSyntax>(), declaration => declaration.Identifier.ValueText == "Stage3Run");

    static MethodDeclarationSyntax[] Methods() => Run3().Members.OfType<MethodDeclarationSyntax>().ToArray();

    static void AssertCode(string expected, SyntaxNode actual)
    {
        Assert.NotNull(actual);
        Assert.Equal(SyntaxFactory.ParseStatement(expected).DescendantTokens().Select(token => token.Text),
            actual.DescendantTokens().Select(token => token.Text));
    }

    // WHERE THE CLASS IS, AND WHO STARTS IT. A second run made somewhere else, a member the tests below do not read (a
    // property, a nested type), or a line switched off by `#if` - which reads the same to these tests whichever way the
    // switch stands - would each be a way round them.
    [Fact]
    public void RunStage3_alone_makes_the_run_with_its_three_arguments_and_the_run_keeps_each()
    {
        var rig = Assert.Single(Root().DescendantNodes().OfType<ClassDeclarationSyntax>(), declaration => declaration.Identifier.ValueText == "BlenderVehicleRig");
        var entry = Assert.Single(rig.Members.OfType<MethodDeclarationSyntax>(), method => method.Identifier.ValueText == "RunStage3" && method.Body != null);
        Assert.Equal(new[] { "s", "a", "checkpoint" }, entry.ParameterList.Parameters.Select(parameter => parameter.Identifier.ValueText));
        AssertCode("{ new Stage3Run(s, a, checkpoint).Run(); }", entry.Body);
        Assert.False(entry.ContainsDirectives);
        Assert.False(Run3().ContainsDirectives, "Stage3Run holds a preprocessor line: these tests read one branch of it only");
        // the run is made there and nowhere else in the rig's files
        var everywhere = Directory.GetFiles(EditorDir(), "BlenderVehicleRig*.cs").SelectMany(file => Root(file).DescendantNodes()).ToArray();
        var made = Assert.Single(everywhere.OfType<ObjectCreationExpressionSyntax>(), creation => creation.Type.ToString() == "Stage3Run");
        Assert.Equal("RunStage3", made.Ancestors().OfType<MethodDeclarationSyntax>().First().Identifier.ValueText);
        Assert.Single(everywhere.OfType<ClassDeclarationSyntax>(), declaration => declaration.Identifier.ValueText == "Stage3Run");
        Assert.Empty(Run3().Modifiers.Where(modifier => modifier.ValueText == "partial"));
        // only methods, fields and the one constructor
        Assert.Empty(Run3().Members.Where(member => !(member is MethodDeclarationSyntax) && !(member is FieldDeclarationSyntax) && !(member is ConstructorDeclarationSyntax)).Select(member => member.Kind().ToString()));
        // nothing of a run is shared between two runs, and the three arguments are never set again (a stage that cleared
        // `checkpoint` would cut Generate's Cancel off from the tread fitting, and still build)
        Assert.Empty(Run3().Members.Where(member => member.Modifiers.Any(modifier => modifier.ValueText == "static")).Select(member => member.Kind().ToString()));
        var kept = Run3().Members.OfType<FieldDeclarationSyntax>().Where(field => field.Modifiers.Any(modifier => modifier.ValueText == "readonly"))
            .SelectMany(field => field.Declaration.Variables).Select(variable => variable.Identifier.ValueText);
        Assert.Equal(new[] { "s", "a", "checkpoint" }, kept);
        var constructor = Assert.Single(Run3().Members.OfType<ConstructorDeclarationSyntax>());
        Assert.Equal(entry.ParameterList.Parameters.Select(parameter => parameter.Type.ToString() + " " + parameter.Identifier.ValueText),
            constructor.ParameterList.Parameters.Select(parameter => parameter.Type.ToString() + " " + parameter.Identifier.ValueText));
        AssertCode("{ this.s = s; this.a = a; this.checkpoint = checkpoint; }", constructor.Body);
    }

    [Fact]
    public void Run_starts_the_stages_in_rig_order_and_stops_at_the_first_that_ended_the_run()
    {
        var run = Assert.Single(Methods(), method => method.Identifier.ValueText == "Run");
        AssertCode("{ return " + string.Join(" && ", Stages.Select(stage => stage + "()")) + "; }", run.Body);
    }

    [Fact]
    public void Every_stage_is_declared_once_takes_nothing_answers_go_on_or_stop_and_is_started_from_Run_alone()
    {
        var methods = Methods();
        Assert.Equal(new[] { "Run" }.Concat(Stages).Concat(Helpers).OrderBy(name => name, StringComparer.Ordinal),
            methods.Select(method => method.Identifier.ValueText).OrderBy(name => name, StringComparer.Ordinal));
        foreach (string name in Stages)
        {
            var stage = Assert.Single(methods, method => method.Identifier.ValueText == name);
            Assert.Empty(stage.ParameterList.Parameters);
            Assert.Null(stage.TypeParameterList);
            Assert.Equal("bool", stage.ReturnType.WithoutTrivia().ToString());
            // private, as written: with a modifier it could be started from outside the class, and an attribute can compile a call away
            Assert.Empty(stage.Modifiers);
            Assert.Empty(stage.AttributeLists);
            // a stage that reaches its end says go on
            AssertCode("return true;", stage.Body.Statements.Last());
        }
        // A stage named anywhere else - called from another method, through `this` or another name for the run, or handed
        // on as a delegate - would run twice, or out of turn. No stage's name is a word the moved code uses for anything else.
        var namedOutsideRun = methods.Where(method => method.Identifier.ValueText != "Run")
            .SelectMany(method => method.DescendantNodes().OfType<IdentifierNameSyntax>())
            .Where(name => Stages.Contains(name.Identifier.ValueText))
            .Select(name => $"{name.Identifier.ValueText} at line {name.GetLocation().GetLineSpan().StartLinePosition.Line + 1}");
        Assert.Empty(namedOutsideRun);
        // and every method is REACHED from Run(): a helper named only by itself (Walk calls itself) or only by another
        // helper nothing reaches is a helper whose last caller went. The same word as a member of another object does not count.
        var byName = methods.ToDictionary(method => method.Identifier.ValueText);
        var reached = new HashSet<string> { "Run" };
        var queue = new Queue<string>(reached);
        while (queue.Count > 0)
            foreach (var identifier in byName[queue.Dequeue()].DescendantNodes().OfType<IdentifierNameSyntax>())
            {
                string name = identifier.Identifier.ValueText;
                if (!byName.ContainsKey(name) || (identifier.Parent is MemberAccessExpressionSyntax access && access.Name == identifier && !(access.Expression is ThisExpressionSyntax))) continue;
                if (reached.Add(name)) queue.Enqueue(name);
            }
        Assert.Empty(byName.Keys.Where(name => !reached.Contains(name)));
    }

    // THE RUN ENDS WHERE THE ONE METHOD RETURNED. The method was void and left by a bare `return;` in 26 places, each after
    // it had said why (s.Fallback, s.Exits or s.Dies; the first of them, at the top, because an earlier stage already had). In a stage that is `return false;`. A
    // `return true;` anywhere but a stage's last line would skip the rest of that stage and go on with the next: a
    // different thing, which the one method could not say. The moved code has none.
    [Fact]
    public void A_stage_returns_true_only_at_its_end_and_false_wherever_the_one_method_returned()
    {
        // how many times each stage can end the run: an exit taken away in one stage and added in another is seen
        var expected = new Dictionary<string, int>
        {
            ["CheckScene"] = 5, ["ClusterWheels"] = 1, ["ClusterRotors"] = 3, ["AddTurretBone"] = 1, ["AddGunBones"] = 5, ["AddTrailBones"] = 1,
            ["AddTrackBones"] = 2, ["AddOarBones"] = 5, ["SkinTreads"] = 1, ["SkinParts"] = 1, ["JoinPerBone"] = 1
        };
        Assert.Equal(26, expected.Values.Sum());
        var stopsOf = Stages.ToDictionary(stage => stage, stage => 0);
        foreach (var stage in Methods().Where(method => Stages.Contains(method.Identifier.ValueText)))
        {
            var own = stage.Body.DescendantNodes(node => !(node is LocalFunctionStatementSyntax) && !(node is AnonymousFunctionExpressionSyntax))
                .OfType<ReturnStatementSyntax>().ToArray();
            var last = stage.Body.Statements.Last();
            foreach (var statement in own)
            {
                string value = statement.Expression?.ToString();
                Assert.True(value == "false" || (value == "true" && statement == last),
                    $"{stage.Identifier.ValueText}: `{statement}` at line {statement.GetLocation().GetLineSpan().StartLinePosition.Line + 1}");
                if (value == "false") stopsOf[stage.Identifier.ValueText]++;
            }
        }
        // an exit added, removed or moved is a decision: change the table with it
        Assert.Equal(Stages.Select(stage => stage + " " + (expected.TryGetValue(stage, out int count) ? count : 0)), Stages.Select(stage => stage + " " + stopsOf[stage]));
    }

    [Fact]
    public void No_method_of_the_rig_run_shadows_a_field_or_a_method_of_the_run()
    {
        var run = Run3();
        var fields = new HashSet<string>(run.Members.OfType<FieldDeclarationSyntax>().SelectMany(field => field.Declaration.Variables).Select(variable => variable.Identifier.ValueText));
        Assert.Equal(66, fields.Count);                         // s, a, checkpoint and the 63 locals of the one method that more than one of its methods reads
        Assert.Contains("objs", fields); Assert.Contains("clusters", fields); Assert.Contains("boneOf", fields);
        // a local function named `Up` inside a stage would answer that stage's calls of the helper Up, and build
        foreach (var method in run.Members.OfType<MethodDeclarationSyntax>()) fields.Add(method.Identifier.ValueText);

        // (the constructor's parameters carry the fields' names on purpose, and its body is held word for word by the first test)
        var shadowing = run.Members.OfType<MethodDeclarationSyntax>()
            .SelectMany(method => method.DescendantNodes())
            .Select(DeclaredName)
            .Where(identifier => fields.Contains(identifier.ValueText))
            .Select(identifier => $"{identifier.ValueText} at line {identifier.GetLocation().GetLineSpan().StartLinePosition.Line + 1}");
        Assert.Empty(shadowing);
    }

    static SyntaxToken DeclaredName(SyntaxNode node) => node switch
    {
        VariableDeclaratorSyntax variable => variable.Identifier,
        SingleVariableDesignationSyntax variable => variable.Identifier,
        ParameterSyntax parameter => parameter.Identifier,
        ForEachStatementSyntax loop => loop.Identifier,
        CatchDeclarationSyntax exception => exception.Identifier,
        LocalFunctionStatementSyntax function => function.Identifier,
        FromClauseSyntax from => from.Identifier,
        JoinClauseSyntax join => join.Identifier,
        JoinIntoClauseSyntax join => join.Identifier,
        LetClauseSyntax let => let.Identifier,
        QueryContinuationSyntax continuation => continuation.Identifier,
        _ => default
    };
}
