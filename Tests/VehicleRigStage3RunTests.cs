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
// does not see: a second run, a stage Run() no longer starts, a method nothing calls, a stage started twice, a local
// declared with a field's name - the stage then sets the local and every later stage reads a field that was never set -
// and a field read by a stage before the one that sets it, which was a compiler error while it was a local.
// (The rules of StaticBakeStagesTests and FuseRunStagesTests, on this class's shape. They read syntax, not meaning.)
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

    // The arguments of the run: read-only fields, set by the constructor alone.
    static readonly string[] Arguments = { "s", "a", "checkpoint" };

    const string FileName = "BlenderVehicleRig.Stage3.cs";

    static string EditorDir()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir != null && !File.Exists(Path.Combine(dir.FullName, "editor", FileName))) dir = dir.Parent;
        Assert.True(dir != null, "could not find editor/" + FileName + " above the test assembly");
        return Path.Combine(dir.FullName, "editor");
    }

    static SyntaxTree Parse(string file, bool unityEditor)
    {
        var options = new CSharpParseOptions(LanguageVersion.CSharp9, preprocessorSymbols: unityEditor ? new[] { "UNITY_EDITOR" } : Array.Empty<string>());
        return CSharpSyntaxTree.ParseText(File.ReadAllText(file), options, file);
    }

    static SyntaxNode Root()
    {
        var tree = Parse(Path.Combine(EditorDir(), FileName), unityEditor: true);
        Assert.Empty(tree.GetDiagnostics().Where(diagnostic => diagnostic.Severity == DiagnosticSeverity.Error));
        return tree.GetRoot();
    }

    static ClassDeclarationSyntax Run3() => Assert.Single(Root().DescendantNodes().OfType<ClassDeclarationSyntax>(), declaration => declaration.Identifier.ValueText == "Stage3Run");

    static MethodDeclarationSyntax[] Methods() => Run3().Members.OfType<MethodDeclarationSyntax>().ToArray();

    static int Line(SyntaxNode node) => node.GetLocation().GetLineSpan().StartLinePosition.Line + 1;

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
        Assert.Equal(Arguments, entry.ParameterList.Parameters.Select(parameter => parameter.Identifier.ValueText));
        AssertCode("{ new Stage3Run(s, a, checkpoint).Run(); }", entry.Body);
        // the entry without a checkpoint hands on to the one above, and there is no third
        var entries = rig.Members.OfType<MethodDeclarationSyntax>().Where(method => method.Identifier.ValueText == "RunStage3").ToArray();
        Assert.Equal(2, entries.Length);
        var plain = Assert.Single(entries, method => method.ExpressionBody != null);
        Assert.Equal(new[] { "s", "a" }, plain.ParameterList.Parameters.Select(parameter => parameter.Identifier.ValueText));
        Assert.Equal(new[] { "RunStage3", "(", "s", ",", "a", ",", "null", ")" }, plain.ExpressionBody.Expression.DescendantTokens().Select(token => token.Text));
        Assert.False(Root().ContainsDirectives, FileName + " holds a preprocessor line: these tests read one branch of it only");

        // THE CLASS IS NAMED IN THREE PLACES AND NO MORE, in every file under editor/ and whichever way UNITY_EDITOR stands:
        // where RunStage3 makes the run, where it is declared, and its constructor. It is private to BlenderVehicleRig, so a
        // second run has to write the name: `new BlenderVehicleRig.Stage3Run(...)`, `Stage3Run again = new(...)`, a part of
        // BlenderVehicleRig in a file of another name, an alias - each is a fourth place. Text that a symbol other than
        // UNITY_EDITOR switches off is no token to either reading, so it may not hold the name at all. (Beyond this: a name
        // built from a string and handed to reflection, and a part of BlenderVehicleRig outside editor/, which Unity does
        // not compile.)
        foreach (bool unityEditor in new[] { true, false })
        {
            var roots = Directory.EnumerateFiles(EditorDir(), "*.cs", SearchOption.AllDirectories).OrderBy(file => file, StringComparer.Ordinal)
                .Select(file => Parse(file, unityEditor).GetRoot()).ToArray();
            var switchedOff = roots.SelectMany(root => root.DescendantTrivia())
                .Where(trivia => trivia.IsKind(SyntaxKind.DisabledTextTrivia) && trivia.ToString().Contains("Stage3Run"))
                .Select(trivia => Path.GetFileName(trivia.SyntaxTree.FilePath) + " line " + (trivia.GetLocation().GetLineSpan().StartLinePosition.Line + 1));
            Assert.Empty(switchedOff);
            var named = roots.SelectMany(root => root.DescendantTokens())
                .Where(token => token.IsKind(SyntaxKind.IdentifierToken) && token.ValueText == "Stage3Run")
                .Select(token => Path.GetFileName(token.SyntaxTree.FilePath) + ": " + (token.Parent is IdentifierNameSyntax name
                    ? name.Parent.Kind() + " in " + name.Ancestors().OfType<MethodDeclarationSyntax>().FirstOrDefault()?.Identifier.ValueText
                    : token.Parent.Kind().ToString()));
            Assert.Equal(new[] { FileName + ": ObjectCreationExpression in RunStage3", FileName + ": ClassDeclaration", FileName + ": ConstructorDeclaration" }, named);
        }
        Assert.Equal(new[] { SyntaxKind.SealedKeyword }, Run3().Modifiers.Select(modifier => modifier.Kind()));
        Assert.Equal("BlenderVehicleRig", (Run3().Parent as ClassDeclarationSyntax)?.Identifier.ValueText);

        // only methods, fields and the one constructor
        Assert.Empty(Run3().Members.Where(member => !(member is MethodDeclarationSyntax) && !(member is FieldDeclarationSyntax) && !(member is ConstructorDeclarationSyntax)).Select(member => member.Kind().ToString()));
        // nothing of a run is shared between two runs, and the three arguments are never set again (a stage that cleared
        // `checkpoint` would cut Generate's Cancel off from the tread fitting, and still build)
        Assert.Empty(Run3().Members.Where(member => member.Modifiers.Any(modifier => modifier.ValueText == "static")).Select(member => member.Kind().ToString()));
        var kept = Run3().Members.OfType<FieldDeclarationSyntax>().Where(field => field.Modifiers.Any(modifier => modifier.ValueText == "readonly"))
            .SelectMany(field => field.Declaration.Variables).Select(variable => variable.Identifier.ValueText);
        Assert.Equal(Arguments, kept);
        var constructor = Assert.Single(Run3().Members.OfType<ConstructorDeclarationSyntax>());
        Assert.Null(constructor.Initializer);
        Assert.Equal(entry.ParameterList.Parameters.Select(parameter => parameter.Type.ToString() + " " + parameter.Identifier.ValueText),
            constructor.ParameterList.Parameters.Select(parameter => parameter.Type.ToString() + " " + parameter.Identifier.ValueText));
        AssertCode("{ this.s = s; this.a = a; this.checkpoint = checkpoint; }", constructor.Body);
    }

    [Fact]
    public void Run_starts_the_stages_in_rig_order_and_stops_at_the_first_that_ended_the_run()
    {
        var run = Assert.Single(Methods(), method => method.Identifier.ValueText == "Run");
        Assert.Empty(run.ParameterList.Parameters);
        Assert.Empty(run.AttributeLists);
        AssertCode("{ return " + string.Join(" && ", Stages.Select(stage => stage + "()")) + "; }", run.Body);
    }

    // Does this word name a method (or a field) of the run itself? Not as a member of another object (`sk.order` is a
    // tuple's element, not the field `order`; `x?.Walk()` likewise), not as the label of an argument, of a tuple's element
    // or of an initializer's member, and not inside nameof(), which runs nothing.
    static bool NamesTheRunsOwn(IdentifierNameSyntax identifier)
    {
        if (identifier.Parent is MemberAccessExpressionSyntax access && access.Name == identifier && !(access.Expression is ThisExpressionSyntax)) return false;
        if (identifier.Parent is MemberBindingExpressionSyntax || identifier.Parent is NameColonSyntax || identifier.Parent is NameEqualsSyntax) return false;
        if (identifier.Parent is AssignmentExpressionSyntax member && member.Left == identifier && member.Parent is InitializerExpressionSyntax) return false;
        return !identifier.Ancestors().OfType<InvocationExpressionSyntax>().Any(call => call.Expression is IdentifierNameSyntax callee && callee.Identifier.ValueText == "nameof");
    }

    // The words of a method that can run: its own, and those of a local function it names (and of one that one names).
    // A local function nothing names runs nothing - `void WalkAll() { foreach (int r in roots) Walk(r); }`, never called,
    // is not a caller of Walk. (A lambda kept in a variable and never called is beyond this: its words count.)
    static List<IdentifierNameSyntax> WordsThatRun(SyntaxNode code)
    {
        var locals = code.DescendantNodes().OfType<LocalFunctionStatementSyntax>().ToArray();
        var entered = new HashSet<LocalFunctionStatementSyntax>();
        var words = new List<IdentifierNameSyntax>();
        var queue = new Queue<SyntaxNode>();
        queue.Enqueue(code);
        while (queue.Count > 0)
        {
            var scope = queue.Dequeue();
            foreach (var identifier in scope.DescendantNodes(node => node == scope || !(node is LocalFunctionStatementSyntax)).OfType<IdentifierNameSyntax>())
            {
                words.Add(identifier);
                foreach (var local in locals)
                    if (local.Identifier.ValueText == identifier.Identifier.ValueText && entered.Add(local)) queue.Enqueue(local);
            }
        }
        return words;
    }

    // the methods of the run that some code names
    static IEnumerable<string> Named(SyntaxNode code, Dictionary<string, MethodDeclarationSyntax> byName) => WordsThatRun(code)
        .Where(identifier => byName.ContainsKey(identifier.Identifier.ValueText) && NamesTheRunsOwn(identifier)).Select(identifier => identifier.Identifier.ValueText);

    // every method that code names, and from there on
    static HashSet<string> ReachedFrom(SyntaxNode code, Dictionary<string, MethodDeclarationSyntax> byName)
    {
        var reached = new HashSet<string>(Named(code, byName));
        var queue = new Queue<string>(reached);
        while (queue.Count > 0)
            foreach (string name in Named(byName[queue.Dequeue()], byName))
                if (reached.Add(name)) queue.Enqueue(name);
        return reached;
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
            Assert.NotNull(stage.Body);
            // a stage that reaches its end says go on
            AssertCode("return true;", stage.Body.Statements.Last());
        }
        // A stage named anywhere else - called from another method, through `this` or another name for the run, or handed
        // on as a delegate - would run twice, or out of turn; and so would every stage, if a method named Run, or RunStage3,
        // which makes a second run. No stage's name, and neither of those two, is a word the moved code uses for anything
        // else - a member of another object included.
        var startedOutsideRun = methods.Where(method => method.Identifier.ValueText != "Run")
            .SelectMany(method => method.DescendantNodes().OfType<IdentifierNameSyntax>())
            .Where(name => name.Identifier.ValueText == "Run" || name.Identifier.ValueText == "RunStage3" || Stages.Contains(name.Identifier.ValueText))
            .Select(name => $"{name.Identifier.ValueText} at line {Line(name)}");
        Assert.Empty(startedOutsideRun);
        // and every method is REACHED from Run(): a helper named only by itself (Walk calls itself), only by another
        // helper nothing reaches, or only by a local function nothing calls, is a helper whose last caller went.
        var byName = methods.ToDictionary(method => method.Identifier.ValueText);
        var reached = ReachedFrom(byName["Run"].Body, byName);
        Assert.Empty(byName.Keys.Where(name => name != "Run" && !reached.Contains(name)));
    }

    // THE RUN ENDS WHERE THE ONE METHOD RETURNED. The method was void and left by a bare `return;` in 26 places, each after
    // it had said why (s.Fallback, s.Exits or s.Dies; the first of them, at the top, because stage 1 or 2 of the script
    // already had). In a stage that is `return false;`. A `return true;` anywhere but a stage's last line would skip the
    // rest of that stage and go on with the next: a different thing, which the one method could not say. The moved code
    // has none. A 27th exit came after the move, written as `return false;` from the start: AddTrackBones refuses a moving
    // tread that runs along Y (PR 422). Held: how many exits each stage has. Not held: that an exit is preceded by its reason (`if (why != null)
    // return false;` without the s.Fallback line ends the run in silence), nor where in its stage an exit stands.
    [Fact]
    public void A_stage_returns_true_only_at_its_end_and_false_wherever_the_one_method_returned()
    {
        // how many times each stage can end the run: an exit taken away in one stage and added in another is seen
        var expected = new Dictionary<string, int>
        {
            ["CheckScene"] = 5, ["ClusterWheels"] = 1, ["ClusterRotors"] = 3, ["AddTurretBone"] = 1, ["AddGunBones"] = 5, ["AddTrailBones"] = 1,
            ["AddTrackBones"] = 3, ["AddOarBones"] = 5, ["SkinTreads"] = 1, ["SkinParts"] = 1, ["JoinPerBone"] = 1
        };
        Assert.Equal(27, expected.Values.Sum());   // the 26 of the one method, and the refusal of a tread along Y (PR 422, merged after the move)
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
                    $"{stage.Identifier.ValueText}: `{statement}` at line {Line(statement)}");
                if (value == "false") stopsOf[stage.Identifier.ValueText]++;
            }
        }
        // an exit added to a stage or taken from one is a decision: change the table with it
        Assert.Equal(Stages.Select(stage => stage + " " + (expected.TryGetValue(stage, out int count) ? count : 0)), Stages.Select(stage => stage + " " + stopsOf[stage]));
    }

    static HashSet<string> Fields() => new HashSet<string>(Run3().Members.OfType<FieldDeclarationSyntax>().SelectMany(field => field.Declaration.Variables).Select(variable => variable.Identifier.ValueText));

    [Fact]
    public void No_method_of_the_rig_run_shadows_a_field_or_a_method_of_the_run()
    {
        var run = Run3();
        var fields = Fields();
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
        TypeParameterSyntax parameter => parameter.Identifier,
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

    // A FIELD IS SET BEFORE IT IS READ. While the 63 were locals the compiler refused a read before the assignment. As
    // fields they start as null or 0 and a stage that reads one too early builds: the line that makes `boneOf` moved from
    // StartArmature to a later stage than AddWheelBones, or the line that makes `trails` taken away. Held here per field,
    // stage by stage: the first stage that sets it (a plain `x = ...`, in the stage or in a helper it reaches) comes before
    // every other stage that names it; in that stage the first statement that names it - itself or through a helper it
    // calls, as AddBone names the bone tables - is `x = ...;` at the stage's top level, with nothing of x on its right;
    // and the field is listed under that stage's name where the fields are declared. Three fields are set by a second
    // stage as well, and the list of them is pinned. Not held: the order of what follows that first statement (a read in
    // a branch the first assignment does not reach cannot arise: the assignment is not in a branch).
    [Fact]
    public void Every_field_is_set_by_a_stage_before_any_stage_reads_it_and_is_listed_under_the_stage_that_first_sets_it()
    {
        var byName = Methods().ToDictionary(method => method.Identifier.ValueText);
        var fields = Fields();
        // what each method says of the fields itself, in the order it says it
        var mentions = byName.ToDictionary(method => method.Key, method => method.Value.DescendantNodes().OfType<IdentifierNameSyntax>()
            .Where(identifier => fields.Contains(identifier.Identifier.ValueText) && NamesTheRunsOwn(identifier))
            .Select(identifier => (name: identifier.Identifier.ValueText, sets: IsAssigned(identifier), line: Line(identifier))).ToArray());
        // and what a stage says through the helpers it reaches
        var ofStage = Stages.ToDictionary(stage => stage, stage => new[] { stage }.Concat(ReachedFrom(byName[stage], byName)).Distinct().SelectMany(method => mentions[method]).ToArray());

        // the heading each field stands under: the comment line above its declaration, or above an earlier one
        var listedUnder = new Dictionary<string, string>();
        string heading = null;
        foreach (var field in Run3().Members.OfType<FieldDeclarationSyntax>())
        {
            var comment = field.GetLeadingTrivia().LastOrDefault(trivia => trivia.IsKind(SyntaxKind.SingleLineCommentTrivia));
            if (comment != default) heading = comment.ToString().Substring(2).Trim();
            foreach (var variable in field.Declaration.Variables) listedUnder[variable.Identifier.ValueText] = heading;
        }

        var wrong = new List<string>();
        var setAgain = new List<string>();
        int checkedFields = 0;
        foreach (string field in fields.Where(name => !Arguments.Contains(name)).OrderBy(name => name, StringComparer.Ordinal))
        {
            checkedFields++;
            string first = Stages.FirstOrDefault(stage => ofStage[stage].Any(mention => mention.name == field && mention.sets));
            if (first == null) { wrong.Add(field + ": no stage sets it"); continue; }
            foreach (string early in Stages.TakeWhile(stage => stage != first).Where(stage => ofStage[stage].Any(mention => mention.name == field)))
                wrong.Add($"{field}: {early} reads it, and {first} is the first stage that sets it");
            // the first statement of that stage that names the field, in it or through the helpers it reaches
            var opening = byName[first].Body.Statements.FirstOrDefault(statement =>
                statement.DescendantNodes().OfType<IdentifierNameSyntax>().Any(identifier => identifier.Identifier.ValueText == field && NamesTheRunsOwn(identifier))
                || ReachedFrom(statement, byName).Any(method => mentions[method].Any(mention => mention.name == field)));
            bool plain = opening is ExpressionStatementSyntax line && line.Expression is AssignmentExpressionSyntax assignment
                && assignment.IsKind(SyntaxKind.SimpleAssignmentExpression)
                && (assignment.Left as IdentifierNameSyntax ?? (assignment.Left as MemberAccessExpressionSyntax)?.Name as IdentifierNameSyntax)?.Identifier.ValueText == field
                && NamesTheRunsOwn((assignment.Left as IdentifierNameSyntax ?? (assignment.Left as MemberAccessExpressionSyntax)?.Name as IdentifierNameSyntax))
                && !assignment.Right.DescendantNodesAndSelf().OfType<IdentifierNameSyntax>().Any(identifier => identifier.Identifier.ValueText == field && NamesTheRunsOwn(identifier))
                && !ReachedFrom(assignment.Right, byName).Any(method => mentions[method].Any(mention => mention.name == field));
            if (!plain) wrong.Add($"{field}: the first statement of {first} that names it (line {(opening == null ? 0 : Line(opening))}) is not `{field} = ...;` at the stage's top level");
            string setBy = string.Join(",", Stages.Where(stage => ofStage[stage].Any(mention => mention.name == field && mention.sets)));
            if (setBy != first) setAgain.Add(field + ": " + setBy);
            if (listedUnder[field] != first) wrong.Add($"{field}: listed under '{listedUnder[field]}', first set by {first}");
            if (!Stages.Any(stage => ofStage[stage].Any(mention => mention.name == field && !mention.sets))) wrong.Add(field + ": set and never read");
        }
        Assert.Equal(63, checkedFields);
        Assert.Empty(wrong);
        // set by a second stage as well: the roll-back's new body, and the flag's axis after the sail's (the class's head
        // comment names these three)
        Assert.Equal(new[] { "body: StartArmature,AddRollBackArm", "bodyBone: StartArmature,AddRollBackArm", "flagAxis: AddSailBones,AddFlagBones" }, setAgain);
    }

    // `x = ...` or `this.x = ...`, the target of `(x, y) = ...`, or handed over as `out x`
    static bool IsAssigned(IdentifierNameSyntax identifier)
    {
        SyntaxNode target = identifier.Parent is MemberAccessExpressionSyntax access && access.Name == identifier ? (SyntaxNode)access : identifier;
        if (target.Parent is AssignmentExpressionSyntax assignment && assignment.Left == target) return assignment.IsKind(SyntaxKind.SimpleAssignmentExpression);
        if (target.Parent is ArgumentSyntax argument)
            return argument.RefKindKeyword.IsKind(SyntaxKind.OutKeyword)
                || (argument.Parent is TupleExpressionSyntax tuple && tuple.Parent is AssignmentExpressionSyntax whole && whole.Left == tuple);
        return false;
    }
}
