using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Xunit;

// WHAT HOLDS A RIG STAGE THAT WAS ONE METHOD AND IS A CLASS OF STAGES NOW (stage 3: 2026-12-28, stage 4: 2026-12-30;
// the rules were written out for stage 3 alone until then). What the rig IS stays held to Blender by
// tools/vehiclerig_drill.sh. These hold what the split made possible and the compiler does not see: a second run, a
// stage Run() no longer starts, a method nothing calls, a stage started twice, a local declared with a field's name -
// the stage then sets the local and every later stage reads a field that was never set - and a field read by a stage
// before the one that sets it, which was a compiler error while it was a local. The order of the statements INSIDE a
// stage is not held, nor that the right value goes into the right field, nor that a list or a set made in one stage is
// filled before another reads it. (They read syntax, not meaning. StaticBakeStagesTests, FuseRunStagesTests and
// AnimatedBakeStagesTests hold the same rules on classes of another shape.)
//
// TO CHANGE A STAGE. A line inside it: nothing to do in the tests, unless it ends the run (`return false;` after its
// reason, in the same braces: the table of exits, and Reasons) or writes a field another stage set before it (SetAgain). It never ends the
// run by a `throw` or a `goto`. A local takes a name no field or method of the class has. A new stage: a line in Stages
// and in Run(), and its exits in the table. A new helper: its name in Helpers, and what it answers in HelperAnswers
// when that is true, false or null. A constant: a `const`. A value two stages need: a field, listed under the stage
// that sets it first and set there at the stage's top level, and the number of fields.
sealed class VehicleRigRunRules
{
    public string FileName;                      // under editor/
    public string ClassName, EntryName;          // Stage4Run, RunStage4
    public string[] Stages;                      // in the order Run() starts them: a later stage reads fields set by an earlier one
    public string[] Helpers;                     // the local functions of the one method, now methods: read by the stages, never a stage themselves
    public Dictionary<string, int> Exits;        // how many times each stage can end the run
    public int Reasons;                          // the places that say why a run ends: s.Fallback, s.Exits or s.Dies set
    public string[] ExitsByAHelper;             // "Stage: condition" - the exits that say no reason themselves: the condition asks a helper that has said it
    public string[] HelperAnswers;               // "Helper: false, true" - the bare answers a helper returns, in order: a stage goes on or ends by them
    public int SharedFields;                     // the locals of the one method that more than one of its methods reads
    public string[] SetAgain;                    // "field: Stage,Stage" - the fields more than one stage writes

    // The arguments of the run: read-only fields, set by the constructor alone.
    static readonly string[] Arguments = { "s", "a", "checkpoint" };

    string EditorDir()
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

    SyntaxNode Root()
    {
        var tree = Parse(Path.Combine(EditorDir(), FileName), unityEditor: true);
        Assert.Empty(tree.GetDiagnostics().Where(diagnostic => diagnostic.Severity == DiagnosticSeverity.Error));
        return tree.GetRoot();
    }

    ClassDeclarationSyntax RunClass() => Assert.Single(Root().DescendantNodes().OfType<ClassDeclarationSyntax>(), declaration => declaration.Identifier.ValueText == ClassName);

    MethodDeclarationSyntax[] Methods() => RunClass().Members.OfType<MethodDeclarationSyntax>().ToArray();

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
    public void TheEntryAloneMakesTheRunWithItsThreeArgumentsAndTheRunKeepsEach()
    {
        var rig = Assert.Single(Root().DescendantNodes().OfType<ClassDeclarationSyntax>(), declaration => declaration.Identifier.ValueText == "BlenderVehicleRig");
        var entry = Assert.Single(rig.Members.OfType<MethodDeclarationSyntax>(), method => method.Identifier.ValueText == EntryName && method.Body != null);
        Assert.Equal(Arguments, entry.ParameterList.Parameters.Select(parameter => parameter.Identifier.ValueText));
        AssertCode("{ new " + ClassName + "(s, a, checkpoint).Run(); }", entry.Body);
        // the entry without a checkpoint hands on to the one above, and there is no third
        var entries = rig.Members.OfType<MethodDeclarationSyntax>().Where(method => method.Identifier.ValueText == EntryName).ToArray();
        Assert.Equal(2, entries.Length);
        var plain = Assert.Single(entries, method => method.ExpressionBody != null);
        Assert.Equal(new[] { "s", "a" }, plain.ParameterList.Parameters.Select(parameter => parameter.Identifier.ValueText));
        Assert.Equal(new[] { EntryName, "(", "s", ",", "a", ",", "null", ")" }, plain.ExpressionBody.Expression.DescendantTokens().Select(token => token.Text));
        Assert.Empty(Root().DescendantTrivia().Where(trivia => trivia.IsKind(SyntaxKind.IfDirectiveTrivia)).Select(trivia => trivia + " in " + FileName + ": these tests read one branch of it only"));

        // THE CLASS IS NAMED IN THREE PLACES AND NO MORE, in every file under editor/ and whichever way UNITY_EDITOR stands:
        // where the entry makes the run, where it is declared, and its constructor. It is private to BlenderVehicleRig, so a
        // second run has to write the name: `new BlenderVehicleRig.Stage4Run(...)`, `Stage4Run again = new(...)`, a part of
        // BlenderVehicleRig in a file of another name, an alias - each is a fourth place. Text that a symbol other than
        // UNITY_EDITOR switches off is no token to either reading, so it may not hold the name at all. (Beyond this: a name
        // built from a string and handed to reflection, and a part of BlenderVehicleRig outside editor/, which Unity does
        // not compile.)
        foreach (bool unityEditor in new[] { true, false })
        {
            var roots = Directory.EnumerateFiles(EditorDir(), "*.cs", SearchOption.AllDirectories).Where(file => File.ReadAllText(file).Contains(ClassName)).OrderBy(file => file, StringComparer.Ordinal)
                .Select(file => Parse(file, unityEditor).GetRoot()).ToArray();
            var switchedOff = roots.SelectMany(root => root.DescendantTrivia())
                .Where(trivia => trivia.IsKind(SyntaxKind.DisabledTextTrivia) && trivia.ToString().Contains(ClassName))
                .Select(trivia => Path.GetFileName(trivia.SyntaxTree.FilePath) + " line " + (trivia.GetLocation().GetLineSpan().StartLinePosition.Line + 1));
            Assert.Empty(switchedOff);
            var named = roots.SelectMany(root => root.DescendantTokens())
                .Where(token => token.IsKind(SyntaxKind.IdentifierToken) && token.ValueText == ClassName)
                .Select(token => Path.GetFileName(token.SyntaxTree.FilePath) + ": " + (token.Parent is IdentifierNameSyntax name
                    ? name.Parent.Kind() + " in " + name.Ancestors().OfType<MethodDeclarationSyntax>().FirstOrDefault()?.Identifier.ValueText
                    : token.Parent.Kind().ToString()));
            Assert.Equal(new[] { FileName + ": ObjectCreationExpression in " + EntryName, FileName + ": ClassDeclaration", FileName + ": ConstructorDeclaration" }, named);
        }
        Assert.Equal(new[] { SyntaxKind.SealedKeyword }, RunClass().Modifiers.Select(modifier => modifier.Kind()));
        Assert.Equal("BlenderVehicleRig", (RunClass().Parent as ClassDeclarationSyntax)?.Identifier.ValueText);

        // only methods, fields and the one constructor
        Assert.Empty(RunClass().Members.Where(member => !(member is MethodDeclarationSyntax) && !(member is FieldDeclarationSyntax) && !(member is ConstructorDeclarationSyntax)).Select(member => member.Kind().ToString()));
        // nothing of a run is shared between two runs, and the three arguments are never set again (a stage that cleared
        // `checkpoint` would cut Generate's Cancel off from the tread fitting, and still build)
        Assert.Empty(RunClass().Members.OfType<FieldDeclarationSyntax>().Where(member => member.Modifiers.Any(modifier => modifier.ValueText == "static")).Select(member => member.ToString()));
        var kept = RunClass().Members.OfType<FieldDeclarationSyntax>().Where(field => field.Modifiers.Any(modifier => modifier.ValueText == "readonly"))
            .SelectMany(field => field.Declaration.Variables).Select(variable => variable.Identifier.ValueText);
        Assert.Equal(Arguments, kept);
        var constructor = Assert.Single(RunClass().Members.OfType<ConstructorDeclarationSyntax>());
        Assert.Null(constructor.Initializer);
        Assert.Equal(entry.ParameterList.Parameters.Select(parameter => parameter.Type.ToString() + " " + parameter.Identifier.ValueText),
            constructor.ParameterList.Parameters.Select(parameter => parameter.Type.ToString() + " " + parameter.Identifier.ValueText));
        AssertCode("{ this.s = s; this.a = a; this.checkpoint = checkpoint; }", constructor.Body);
    }

    public void RunStartsTheStagesInOrderAndStopsAtTheFirstThatEndedTheRun()
    {
        var run = Assert.Single(Methods(), method => method.Identifier.ValueText == "Run");
        Assert.Empty(run.ParameterList.Parameters);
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
        return !IsInNameof(identifier);
    }

    static bool IsInNameof(SyntaxNode node) => node.Ancestors().OfType<InvocationExpressionSyntax>().Any(call => call.Expression is IdentifierNameSyntax callee && callee.Identifier.ValueText == "nameof");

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

    public void EveryStageIsDeclaredOnceTakesNothingAnswersGoOnOrStopAndIsStartedFromRunAlone()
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
            // These stages are private to the run.
            Assert.Empty(stage.Modifiers);
            Assert.NotNull(stage.Body);
            // a stage that reaches its end says go on
            AssertCode("return true;", stage.Body.Statements.Last());
        }
        // ConditionalAttribute on a void helper can compile away a call and its state changes.
        Assert.Empty(methods.Where(method => method.AttributeLists.Count > 0).Select(method => method.Identifier.ValueText));

        // A stage named anywhere else - called from another method, through `this` or another name for the run, or handed
        // on as a delegate - would run twice, or out of turn; and so would every stage, if a method named Run, or the entry,
        // which makes a second run. Nor does a stage start another stage of the rig (RunStage2 to RunStage5). No stage's name,
        // and none of those, is a word the moved code uses for anything else - a member of another object included.
        var startedOutsideRun = methods.Where(method => method.Identifier.ValueText != "Run")
            .SelectMany(method => method.DescendantNodes().OfType<IdentifierNameSyntax>())
            .Where(name => !IsInNameof(name)).Where(name => name.Identifier.ValueText == "Run" || name.Identifier.ValueText.StartsWith("RunStage", StringComparison.Ordinal) || Stages.Contains(name.Identifier.ValueText))
            .Select(name => $"{name.Identifier.ValueText} at line {Line(name)}");
        Assert.Empty(startedOutsideRun);
        // and every method is REACHED from Run(): a helper named only by itself (Walk calls itself), only by another
        // helper nothing reaches, or only by a local function nothing calls, is a helper whose last caller went.
        var byName = methods.ToDictionary(method => method.Identifier.ValueText);
        var reached = ReachedFrom(byName["Run"].Body, byName);
        Assert.Empty(byName.Keys.Where(name => name != "Run" && !reached.Contains(name)));
    }

    // THE RUN ENDS WHERE THE ONE METHOD RETURNED. The method was void and left by a bare `return;`, each after it had said why
    // (s.Fallback, s.Exits or s.Dies; the first of them, at the top, because an earlier stage already had). In a stage that is
    // `return false;`. A `return true;` anywhere but a stage's last line would skip the rest of that stage and go on with the
    // next: a different thing, which the one method could not say. The moved code has none, and no `throw` and no `goto`, which
    // would be two more ways out. Held: how many exits each stage has; that an exit says why in its own braces or is listed
    // as one that ends by a helper (an exit in silence exports a rig without its later clips); how many places say why; and what
    // the helpers answer that a stage ends by. Not held: that the reason is the right one, nor where in its stage an exit stands.
    public void AStageReturnsTrueOnlyAtItsEndAndFalseWhereverTheOneMethodReturned()
    {
        // an exit taken away in one stage and added in another is seen
        var stopsOf = Stages.ToDictionary(stage => stage, stage => 0);
        var silent = new List<string>();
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
                if (value != "false") continue;
                stopsOf[stage.Identifier.ValueText]++;
                var reason = (statement.Parent as BlockSyntax)?.Statements.TakeWhile(before => before != statement)
                    .OfType<ExpressionStatementSyntax>().Select(before => before.Expression).OfType<AssignmentExpressionSyntax>()
                    .LastOrDefault(set => IsReason(set.Left));
                if (!SetsReason(reason)) silent.Add(stage.Identifier.ValueText + ": " + (statement.Ancestors().OfType<IfStatementSyntax>().FirstOrDefault()?.Condition.ToString() ?? "always"));
            }
        }
        // an exit says why in its own braces, or stands in this list
        Assert.Equal(ExitsByAHelper, silent.OrderBy(exit => Array.IndexOf(Stages, exit.Split(':')[0])));
        // an exit added to a stage or taken from one is a decision: change the table with it
        Assert.Equal(Stages.Select(stage => stage + " " + (Exits.TryGetValue(stage, out int count) ? count : 0)), Stages.Select(stage => stage + " " + stopsOf[stage]));
        Assert.Empty(Exits.Keys.Except(Stages));
        Assert.Equal(Reasons, RunClass().DescendantNodes().OfType<AssignmentExpressionSyntax>().Count(assignment => IsReason(assignment.Left)));
        Assert.Equal(HelperAnswers, Methods().Where(method => Helpers.Contains(method.Identifier.ValueText) && method.Body != null)
            .Select(method => (name: method.Identifier.ValueText, answers: method.Body.DescendantNodes(node => !(node is LocalFunctionStatementSyntax) && !(node is AnonymousFunctionExpressionSyntax))
                .OfType<ReturnStatementSyntax>().Where(statement => statement.Expression is LiteralExpressionSyntax literal && !literal.IsKind(SyntaxKind.NumericLiteralExpression)).Select(statement => statement.Expression.ToString())))
            .Where(helper => helper.answers.Any()).Select(helper => helper.name + ": " + string.Join(", ", helper.answers)));
        Assert.Empty(RunClass().DescendantNodes().Where(node => node is ThrowStatementSyntax || node is ThrowExpressionSyntax || node is GotoStatementSyntax).Select(node => $"`{node}` at line {Line(node)}"));
    }

    static bool IsReason(ExpressionSyntax target) => ReasonName(target) != null;

    static string ReasonName(ExpressionSyntax target) => target is MemberAccessExpressionSyntax access
        && FieldName(access.Expression) == "s" && access.Name.Identifier.ValueText is "Fallback" or "Exits" or "Dies"
        ? access.Name.Identifier.ValueText : null;

    static bool SetsReason(AssignmentExpressionSyntax assignment)
    {
        if (assignment == null || !assignment.IsKind(SyntaxKind.SimpleAssignmentExpression)) return false;
        var value = Unwrap(assignment.Right);
        if (IsEmpty(value) || value.IsKind(SyntaxKind.FalseLiteralExpression)) return false;
        return ReasonName(value) != ReasonName(assignment.Left)
            && !(value is LiteralExpressionSyntax literal && literal.IsKind(SyntaxKind.StringLiteralExpression) && string.IsNullOrWhiteSpace(literal.Token.ValueText));
    }

    HashSet<string> Fields() => new HashSet<string>(FieldLines().SelectMany(field => field.Declaration.Variables).Select(variable => variable.Identifier.ValueText));

    // a constant is set where it is declared, and never again
    IEnumerable<FieldDeclarationSyntax> FieldLines() => RunClass().Members.OfType<FieldDeclarationSyntax>().Where(field => !field.Modifiers.Any(SyntaxKind.ConstKeyword));

    public void NoMethodOfTheRunShadowsAFieldOrAMethodOfTheRun()
    {
        var run = RunClass();
        var fields = Fields();
        Assert.Equal(Arguments.Length + SharedFields, fields.Count);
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

    // A FIELD IS SET BEFORE IT IS READ. While they were locals the compiler refused a read before the assignment. As fields
    // they start as null or 0 and a stage that reads one too early builds: the line that makes `boneOf` moved from
    // StartArmature to a later stage than AddWheelBones, or the line that makes `trails` taken away. Held here per field,
    // stage by stage: the first stage that sets it (in the stage or in a helper it reaches) comes before every other stage
    // that names it; in that stage the first statement that names it - itself or through a helper it calls, as AddBone names
    // the bone tables - is `x = ...;` at the stage's top level, with nothing of x on its right; and the field is listed under
    // that stage's name where the fields are declared. A field that starts there as a bare null, false or number is given
    // its real value somewhere after it. The fields a second stage sets as well are pinned. Not held: the order of what
    // follows that first statement (a read in a branch the first assignment does not reach cannot arise: the assignment is
    // not in a branch).
    public void EveryFieldIsSetByAStageBeforeAnyStageReadsItAndIsListedUnderTheStageThatFirstSetsIt()
    {
        var byName = Methods().ToDictionary(method => method.Identifier.ValueText);
        var fields = Fields();
        // what each method says of the fields itself, in the order it says it
        var mentions = byName.ToDictionary(method => method.Key, method => method.Value.DescendantNodes().OfType<IdentifierNameSyntax>()
            .Where(identifier => fields.Contains(identifier.Identifier.ValueText) && NamesTheRunsOwn(identifier))
            .Select(identifier => (name: identifier.Identifier.ValueText, sets: IsWritten(Whole(identifier)), reads: IsRead(Whole(identifier)), target: Whole(identifier))).ToArray());
        // and what a stage says through the helpers it reaches
        var ofStage = Stages.ToDictionary(stage => stage, stage => new[] { stage }.Concat(ReachedFrom(byName[stage], byName)).Distinct().SelectMany(method => mentions[method]).ToArray());

        // the heading each field stands under: a comment that is a stage's name, alone or before a colon, above its declaration or
        // above an earlier one; any other comment is about the field
        var listedUnder = new Dictionary<string, string>();
        string heading = null;
        foreach (var field in RunClass().Members.OfType<FieldDeclarationSyntax>())   // a constant may stand first under a heading
        {
            heading = field.GetLeadingTrivia().Where(trivia => trivia.IsKind(SyntaxKind.SingleLineCommentTrivia)).Select(trivia => trivia.ToString().Substring(2).Split(':')[0].Trim()).LastOrDefault(Stages.Contains) ?? heading;
            if (field.Modifiers.Any(SyntaxKind.ConstKeyword)) continue;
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
                && FieldName(assignment.Left) == field
                && !assignment.Right.DescendantNodesAndSelf().OfType<IdentifierNameSyntax>().Any(identifier => identifier.Identifier.ValueText == field && NamesTheRunsOwn(identifier))
                && !ReachedFrom(assignment.Right, byName).Any(method => mentions[method].Any(mention => mention.name == field));
            if (!plain) wrong.Add($"{field}: the first statement of {first} that names it (line {(opening == null ? 0 : Line(opening))}) is not `{field} = ...;` at the stage's top level");
            else
            {
                var placeholder = Unwrap(((AssignmentExpressionSyntax)((ExpressionStatementSyntax)opening).Expression).Right);
                if ((placeholder is LiteralExpressionSyntax || IsEmpty(placeholder))
                    && !ofStage.Values.Any(mentionsOfStage => mentionsOfStage.Any(mention => mention.name == field && GivesAValue(mention.target, placeholder))))
                    wrong.Add($"{field}: {first} starts it as {placeholder}, and nothing gives it a value");
            }
            string setBy = string.Join(",", Stages.Where(stage => ofStage[stage].Any(mention => mention.name == field && mention.sets)));
            if (setBy != first) setAgain.Add(field + ": " + setBy);
            if (listedUnder[field] != first) wrong.Add($"{field}: listed under '{listedUnder[field]}', first set by {first}");
            if (!Stages.Any(stage => ofStage[stage].Any(mention => mention.name == field && mention.reads))) wrong.Add(field + ": set and never read");
        }
        Assert.Equal(SharedFields, checkedFields);
        Assert.Empty(wrong);
        Assert.Equal(SetAgain, setAgain);
    }

    static ExpressionSyntax Whole(IdentifierNameSyntax identifier) => identifier.Parent is MemberAccessExpressionSyntax access && access.Name == identifier ? (ExpressionSyntax)access : identifier;

    static string FieldName(ExpressionSyntax expression) => expression switch
    {
        IdentifierNameSyntax name => name.Identifier.ValueText,
        MemberAccessExpressionSyntax { Expression: ThisExpressionSyntax, Name: IdentifierNameSyntax name } => name.Identifier.ValueText,
        _ => null
    };

    static ExpressionSyntax Unwrap(ExpressionSyntax value)
    {
        while (value is ParenthesizedExpressionSyntax parentheses) value = parentheses.Expression;
        return value;
    }

    static bool IsEmpty(ExpressionSyntax value) => value.Kind() is SyntaxKind.NullLiteralExpression
        or SyntaxKind.DefaultLiteralExpression or SyntaxKind.DefaultExpression;

    // A write that can change the placeholder. A ref alias or assigning the field to itself supplies no value.
    static bool GivesAValue(ExpressionSyntax target, ExpressionSyntax placeholder)
    {
        if (!IsWritten(target) || target.Parent is RefExpressionSyntax) return false;
        if (!(target.Parent is AssignmentExpressionSyntax assignment) || !assignment.IsKind(SyntaxKind.SimpleAssignmentExpression)) return true;
        var value = Unwrap(assignment.Right);
        return !IsEmpty(value) && !SyntaxFactory.AreEquivalent(value, placeholder) && FieldName(value) != FieldName(target);
    }

    // every mention but a plain write: `x = ...;`, `out x`. A write whose value is used where it stands is a read as well
    // (`if (++x == n)`), and so is what is handed over by reference
    static bool IsRead(ExpressionSyntax target) => !IsWritten(target)
        || (target.Parent is ArgumentSyntax argument && argument.RefKindKeyword.IsKind(SyntaxKind.RefKeyword)) || target.Parent is RefExpressionSyntax
        || (target.Parent is ExpressionSyntax write && !(write is TupleExpressionSyntax) && !(write.Parent is ExpressionStatementSyntax) && !(write.Parent is ForStatementSyntax));

    // `x = ...`, `x += ...`, `x ??= ...`, `x++`, `(x, y) = ...`, handed over as `out x` or `ref x`, or given a second name (`ref var y = ref x`)
    static bool IsWritten(ExpressionSyntax target)
    {
        if (target.Parent is ArgumentSyntax argument)
            return argument.Parent is TupleExpressionSyntax tuple ? IsWritten(tuple) : argument.RefKindKeyword.IsKind(SyntaxKind.OutKeyword) || argument.RefKindKeyword.IsKind(SyntaxKind.RefKeyword);
        return (target.Parent is AssignmentExpressionSyntax assignment && assignment.Left == target) || target.Parent is RefExpressionSyntax
            || target.Parent.IsKind(SyntaxKind.PreIncrementExpression) || target.Parent.IsKind(SyntaxKind.PreDecrementExpression)
            || target.Parent.IsKind(SyntaxKind.PostIncrementExpression) || target.Parent.IsKind(SyntaxKind.PostDecrementExpression);
    }
}
