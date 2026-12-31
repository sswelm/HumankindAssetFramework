using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Xunit;

// THE ANIMATED BAKE'S STAGES (2026-12-30). The bake of a unit with a rig was one method, BuildAnimatedInner, until that
// date; it is the class UniversalBaker.AnimatedBake now (editor/UniversalBaker.AnimatedBake.cs), and Run() starts its 22
// stages. What a bake WRITES is not held here: no test outside Unity bakes a rig. These hold what the split made possible
// and the compiler does not see: a second run, a stage Run() no longer starts or starts out of turn, a method nothing
// calls, a local declared with a field's name - the stage then sets the local, and a later stage reads a field that was
// never set - and a field read before the stage that sets it, which was a compiler error while it was a local. The order
// of the statements INSIDE a stage is not held, nor what is in a list or an array a field names, nor that the right value
// goes into the right field (the clip of one role in the field of another), nor what a stage keeps in a static elsewhere.
// (The rules of StaticBakeStagesTests and VehicleRigStage3RunTests, on this class's shape. They read syntax, not meaning.)
//
// TO CHANGE THE BAKE. A line inside a stage: nothing to do here, unless it ends the bake (`return Fail(...)`: the table
// of exits and its total), throws (the list under that table), writes a setting in cfg, or writes a field another stage set
// before it (the list in the last test). A local takes a name no field or method here has. A new stage: a line
// in Stages and in Run(), and its exits in the table. A new helper: its name in Helpers. A value two stages need: a field,
// listed under the stage that sets it first, set there at the stage's top level in a statement of its own, and the number of
// fields below; one that starts with a placeholder needs a value-producing assignment or out call in that stage.
// A constant: a `const`. No `#if`.
public class AnimatedBakeStagesTests
{
    static readonly string[] Stages =
    {
        "CheckName", "ConvertForDeploy", "PrepareFolders", "NameOutputs", "CheckSlimCache", "SlimRig", "ImportSlim",
        "SweepDroppedRoles", "ImportRoleClips", "ExtractMaterials", "LoadAlbedos", "LoadSurfaceDetail", "ImportRig",
        "MakeAtlas", "SplitForTheGame", "BakeSkeleton", "FindClipCollection", "BakeClips", "MakePreview", "CheckGuids",
        "CheckRoleGuids", "Finish"
    };

    // The local functions of the one method, now methods: called by the stages, never a stage themselves.
    static readonly string[] Helpers = { "Lap", "RoleFbxMissing", "BakeClipCollection", "BakeClipCollectionFromClip", "RoleCollection" };
    static readonly string[] BakeEntries = { "BuildAnimated", "BuildAnimatedInner", "Build", "BuildInner", "StaticBake", "Transact" };

    const string BakerFile = "UniversalBaker.cs";
    const string FileName = "UniversalBaker.AnimatedBake.cs";

    static string EditorDir()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir != null && !File.Exists(Path.Combine(dir.FullName, "editor", "UniversalBaker.cs"))) dir = dir.Parent;
        Assert.True(dir != null, "could not find editor/UniversalBaker.cs above the test assembly");
        return Path.Combine(dir.FullName, "editor");
    }

    static SyntaxTree Parse(string file, bool unityEditor) => CSharpSyntaxTree.ParseText(File.ReadAllText(file),
        new CSharpParseOptions(LanguageVersion.CSharp9, preprocessorSymbols: unityEditor ? new[] { "UNITY_EDITOR" } : Array.Empty<string>()), file);

    static SyntaxNode Root()
    {
        var tree = Parse(Path.Combine(EditorDir(), FileName), unityEditor: true);
        Assert.Empty(tree.GetDiagnostics().Where(diagnostic => diagnostic.Severity == DiagnosticSeverity.Error));
        return tree.GetRoot();
    }

    static ClassDeclarationSyntax Bake() => Assert.Single(Root().DescendantNodes().OfType<ClassDeclarationSyntax>(), declaration => declaration.Identifier.ValueText == "AnimatedBake");
    static Dictionary<string, MethodDeclarationSyntax> ByName() => Bake().Members.OfType<MethodDeclarationSyntax>().ToDictionary(method => method.Identifier.ValueText);
    static IEnumerable<FieldDeclarationSyntax> FieldLines() => Bake().Members.OfType<FieldDeclarationSyntax>().Where(field => !field.Modifiers.Any(SyntaxKind.ConstKeyword));
    static HashSet<string> Fields() => new HashSet<string>(FieldLines().SelectMany(field => field.Declaration.Variables).Select(variable => variable.Identifier.ValueText));
    static int Line(SyntaxNode node) => node.GetLocation().GetLineSpan().StartLinePosition.Line + 1;

    static void AssertCode(string expected, SyntaxNode actual) => AssertTokens(SyntaxFactory.ParseStatement(expected), actual);

    static void AssertTokens(SyntaxNode expected, SyntaxNode actual)
    {
        Assert.NotNull(actual);
        Assert.Equal(expected.DescendantTokens().Select(token => token.Text), actual.DescendantTokens().Select(token => token.Text));
    }

    static bool IsPrivateBakeName(SyntaxToken token) =>
        token.IsKind(SyntaxKind.IdentifierToken) && token.ValueText is "AnimatedBake" or "BuildAnimatedInner";

    [Fact]
    public void BuildAnimatedInner_alone_makes_the_bake_and_nothing_of_it_is_shared()
    {
        string editorDir = EditorDir();
        string bakerPath = Path.Combine(editorDir, BakerFile);
        var editorFiles = Directory.EnumerateFiles(editorDir, "*.cs", SearchOption.AllDirectories).ToArray();
        foreach (bool unityEditor in new[] { true, false })
        {
            var roots = editorFiles.Select(file => Parse(file, unityEditor).GetRoot()).ToArray();
            var root = Assert.Single(roots, candidate => candidate.SyntaxTree.FilePath == bakerPath);
            var baker = Assert.Single(root.DescendantNodes().OfType<ClassDeclarationSyntax>(), declaration => declaration.Identifier.ValueText == "UniversalBaker");
            var methods = baker.Members.OfType<MethodDeclarationSyntax>().ToArray();
            var entry = Assert.Single(methods, method => method.Identifier.ValueText == "BuildAnimatedInner");
            AssertCode("{ return new AnimatedBake(cfg).Run(); }", entry.Body);
            Assert.Equal(new[] { SyntaxKind.StaticKeyword }, entry.Modifiers.Select(modifier => modifier.Kind()));

            // Both public overloads return through the transaction that restores a failed bake's old outputs.
            var overloads = methods.Where(method => method.Identifier.ValueText == "BuildAnimated")
                .OrderBy(method => method.ParameterList.Parameters.Count);
            Assert.Collection(overloads,
                method => AssertForwardsBake(method, "BuildAnimated(cfg, null)"),
                method => AssertForwardsBake(method, "Transact(cfg, commit, BuildAnimatedInner)"));

            // These private names have one wiring path even across the other partials and conditional branches.
            Assert.Empty(roots.SelectMany(candidate => candidate.DescendantTrivia()).Where(trivia => trivia.IsKind(SyntaxKind.DisabledTextTrivia)
                && SyntaxFactory.ParseTokens(trivia.ToString()).Any(IsPrivateBakeName))
                .Select(trivia => trivia.SyntaxTree.FilePath + " at line " + (trivia.GetLocation().GetLineSpan().StartLinePosition.Line + 1)));
            Assert.Equal(new[]
            {
                $"AnimatedBake in {FileName}: ClassDeclaration",
                $"AnimatedBake in {FileName}: ConstructorDeclaration",
                $"AnimatedBake in {BakerFile}: IdentifierName",
                $"BuildAnimatedInner in {BakerFile}: IdentifierName",
                $"BuildAnimatedInner in {BakerFile}: MethodDeclaration"
            }, roots.SelectMany(candidate => candidate.DescendantTokens()).Where(IsPrivateBakeName)
                .Select(token => $"{token.ValueText} in {Path.GetFileName(token.SyntaxTree.FilePath)}: {token.Parent.Kind()}")
                .OrderBy(place => place, StringComparer.Ordinal));
        }
        Assert.Empty(Root().DescendantTrivia().Where(trivia => trivia.IsKind(SyntaxKind.IfDirectiveTrivia)).Select(trivia => trivia + " in " + FileName + ": these tests read one branch of it only"));

        var bake = Bake();
        // A nested bake can overwrite the outer bake's outputs or undo its rollback.
        AssertNoBakeEntryReferences(bake);
        Assert.Equal(new[] { SyntaxKind.SealedKeyword }, bake.Modifiers.Select(modifier => modifier.Kind()));
        Assert.Empty(bake.Members.Where(member => !(member is MethodDeclarationSyntax) && !(member is FieldDeclarationSyntax) && !(member is ConstructorDeclarationSyntax)).Select(member => member.Kind().ToString()));
        Assert.Empty(bake.Members.Where(member => member.Modifiers.Any(SyntaxKind.StaticKeyword)).Select(member => "static at line " + Line(member)));
        var constructor = Assert.Single(bake.Members.OfType<ConstructorDeclarationSyntax>());
        Assert.Equal("(BakeConfig cfg)", constructor.ParameterList.ToString());
        AssertCode("{ this.cfg = cfg; }", constructor.Body);

        // the settings are the run's own copy (BakeConfig is a struct), and one stage changes one of them: the converted source
        var changed = bake.Members.OfType<MethodDeclarationSyntax>().SelectMany(method => method.DescendantNodes().OfType<ExpressionSyntax>().Where(node => StartsAtCfg(node) && IsWritten(node))
            .Select(node => method.Identifier.ValueText + ": " + node.Parent));
        Assert.Equal(new[] { "ConvertForDeploy: cfg.modelFile = conv" }, changed);
    }

    static void AssertForwardsBake(MethodDeclarationSyntax method, string expected)
    {
        var finalReturn = method.Body?.Statements.LastOrDefault() as ReturnStatementSyntax;
        AssertTokens(SyntaxFactory.ParseExpression(expected), method.ExpressionBody?.Expression ?? finalReturn?.Expression);
        if (finalReturn != null)
        {
            foreach (var statement in method.Body.Statements.Take(method.Body.Statements.Count - 1))
                AssertNoBakeEntryReferences(statement);
            var earlyReturns = method.Body.DescendantNodes(node => !(node is LocalFunctionStatementSyntax) && !(node is AnonymousFunctionExpressionSyntax))
                .OfType<ReturnStatementSyntax>().Where(statement => statement != finalReturn);
            Assert.All(earlyReturns, statement => Assert.True(ReturnsFail(statement),
                $"BuildAnimated returns before the transaction at line {Line(statement)}"));
        }
    }

    static void AssertNoBakeEntryReferences(SyntaxNode code)
    {
        var candidates = code.DescendantNodes().OfType<IdentifierNameSyntax>()
            .Where(name => BakeEntries.Contains(name.Identifier.ValueText));
        var bakerNames = new HashSet<string> { "UniversalBaker" };
        foreach (var directive in code.SyntaxTree.GetRoot().DescendantNodes().OfType<UsingDirectiveSyntax>())
            if (directive.Alias != null && RightmostIdentifier(directive.Name) == "UniversalBaker")
                bakerNames.Add(directive.Alias.Name.Identifier.ValueText);

        Assert.Empty(candidates.Where(name => NamesTheBakesOwn(name)
            || name.Parent is MemberAccessExpressionSyntax access && access.Name == name
                && bakerNames.Contains(RightmostIdentifier(access.Expression)))
            .Select(name => name.Identifier.ValueText + " at line " + Line(name)));
    }

    static string RightmostIdentifier(SyntaxNode node) => node switch
    {
        SimpleNameSyntax name => name.Identifier.ValueText,
        MemberAccessExpressionSyntax access => access.Name.Identifier.ValueText,
        QualifiedNameSyntax qualified => qualified.Right.Identifier.ValueText,
        AliasQualifiedNameSyntax qualified => qualified.Name.Identifier.ValueText,
        _ => null
    };

    static bool StartsAtCfg(ExpressionSyntax expression)
    {
        if (expression.Parent is MemberAccessExpressionSyntax whole && whole.Name == expression) return false;   // `this.cfg` is asked as a whole
        while (expression is MemberAccessExpressionSyntax access && !(access.Expression is ThisExpressionSyntax)) expression = access.Expression;
        return expression.ToString() == "cfg" || expression.ToString() == "this.cfg";
    }

    [Fact]
    public void Run_starts_the_stages_in_bake_order_and_stops_at_the_first_that_answers()
    {
        var run = ByName()["Run"];
        Assert.Empty(run.ParameterList.Parameters);
        AssertCode("{ return " + string.Join(" ?? ", Stages.Select(stage => stage + "()")) + "; }", run.Body);
    }

    // Does this word name a method or a field of the bake itself? Not as a member of another object, not as the label of
    // an argument or of an initializer's member (`tintMaskGuid = tintMaskGuid` in the result names the field once).
    static bool NamesTheBakesOwn(IdentifierNameSyntax identifier)
    {
        if (identifier.Parent is MemberAccessExpressionSyntax access && access.Name == identifier && !(access.Expression is ThisExpressionSyntax)) return false;
        if (identifier.Parent is MemberBindingExpressionSyntax || identifier.Parent is NameColonSyntax || identifier.Parent is NameEqualsSyntax) return false;
        return !(identifier.Parent is AssignmentExpressionSyntax member && member.Left == identifier && member.Parent is InitializerExpressionSyntax);
    }

    // every method that code names, and from there on
    static HashSet<string> ReachedFrom(SyntaxNode code, Dictionary<string, MethodDeclarationSyntax> byName)
    {
        IEnumerable<string> Named(SyntaxNode node) => node.DescendantNodesAndSelf().OfType<IdentifierNameSyntax>()
            .Where(identifier => byName.ContainsKey(identifier.Identifier.ValueText) && NamesTheBakesOwn(identifier)).Select(identifier => identifier.Identifier.ValueText);
        var reached = new HashSet<string>(Named(code));
        var queue = new Queue<string>(reached);
        while (queue.Count > 0)
            foreach (string name in Named(byName[queue.Dequeue()]))
                if (reached.Add(name)) queue.Enqueue(name);
        return reached;
    }

    [Fact]
    public void Every_stage_is_declared_once_and_started_from_Run_alone_and_every_method_is_reached()
    {
        var methods = Bake().Members.OfType<MethodDeclarationSyntax>().ToArray();
        Assert.Equal(new[] { "Run" }.Concat(Stages).Concat(Helpers).OrderBy(name => name, StringComparer.Ordinal),
            methods.Select(method => method.Identifier.ValueText).OrderBy(name => name, StringComparer.Ordinal));
        var byName = ByName();
        foreach (string name in Stages)
        {
            var stage = byName[name];
            Assert.Empty(stage.ParameterList.Parameters);
            Assert.Null(stage.TypeParameterList);
            Assert.Equal(name == "Finish" ? "BakeResult" : "BakeResult?", stage.ReturnType.WithoutTrivia().ToString());
            Assert.Empty(stage.Modifiers);
            Assert.Empty(stage.AttributeLists);
        }
        Assert.Empty(methods.Where(method => method.AttributeLists.Count > 0).Select(method => method.Identifier.ValueText));   // [Conditional] compiles a call away
        Assert.Empty(methods.Where(method => method.Identifier.ValueText != "Run").SelectMany(method => method.DescendantNodes().OfType<IdentifierNameSyntax>())
            .Where(name => (Stages.Contains(name.Identifier.ValueText) || name.Identifier.ValueText == "Run") && NamesTheBakesOwn(name))
            .Select(name => name.Identifier.ValueText + " at line " + Line(name)));
        var reached = ReachedFrom(byName["Run"], byName);
        Assert.Empty(byName.Keys.Where(name => name != "Run" && !reached.Contains(name)));
    }

    // THE BAKE ENDS WHERE THE ONE METHOD ENDED IT: 57 times `return Fail(...)`, and once with the result. `return null;`
    // is a stage's last line and nothing else: anywhere above it, it would skip the rest of the stage and go on with the
    // next. The rig checkpoint also throws on timeout, and the cancel handler must rethrow to reach the runner.
    // The test counts the refusals in each stage. Their conditions and messages can change without altering the count.
    [Fact]
    public void A_stage_goes_on_only_from_its_last_line_and_ends_the_bake_only_by_Fail()
    {
        var expected = new Dictionary<string, int>
        {
            ["CheckName"] = 2, ["ConvertForDeploy"] = 2, ["PrepareFolders"] = 1, ["NameOutputs"] = 1, ["SlimRig"] = 4, ["ImportSlim"] = 2,
            ["ImportRoleClips"] = 8, ["ExtractMaterials"] = 3, ["ImportRig"] = 5, ["SplitForTheGame"] = 2, ["BakeSkeleton"] = 5,
            ["FindClipCollection"] = 2, ["BakeClips"] = 9, ["CheckGuids"] = 3, ["CheckRoleGuids"] = 8
        };
        Assert.Equal(57, expected.Values.Sum());
        var byName = ByName();
        var found = new List<string>();
        foreach (string name in Stages)
        {
            var body = byName[name].Body;
            var last = body.Statements.Last();
            if (name == "Finish") Assert.StartsWith("return new BakeResult { ok = true,", last.ToString()); else AssertCode("return null;", last);
            var others = body.DescendantNodes(node => !(node is LocalFunctionStatementSyntax) && !(node is AnonymousFunctionExpressionSyntax)).OfType<ReturnStatementSyntax>().Where(statement => statement != last).ToArray();
            Assert.Empty(others.Where(statement => !ReturnsFail(statement)).Select(statement => $"{name}: `{statement}` at line {Line(statement)}"));
            found.Add(name + " " + others.Length);
        }
        var throws = Bake().DescendantNodes().Where(node => node is ThrowStatementSyntax || node is ThrowExpressionSyntax);
        Assert.Collection(throws,
            node =>
            {
                var timeout = Assert.IsType<ThrowStatementSyntax>(node);
                var exception = Assert.IsType<ObjectCreationExpressionSyntax>(timeout.Expression);
                Assert.Equal("TimeoutException", RightmostIdentifier(exception.Type));
                Assert.Equal("RigCheckpoint", timeout.FirstAncestorOrSelf<LocalFunctionStatementSyntax>()?.Identifier.ValueText);
                Assert.Equal("SlimRig", timeout.FirstAncestorOrSelf<MethodDeclarationSyntax>()?.Identifier.ValueText);
            },
            node =>
            {
                var rethrow = Assert.IsType<ThrowStatementSyntax>(node);
                Assert.Null(rethrow.Expression);
                var handler = rethrow.FirstAncestorOrSelf<CatchClauseSyntax>();
                Assert.Equal("OperationCanceledException", RightmostIdentifier(handler?.Declaration?.Type));
                Assert.Null(handler.Filter);
                Assert.Same(rethrow, handler.Block.Statements.Last());
                Assert.Equal("SlimRig", rethrow.FirstAncestorOrSelf<MethodDeclarationSyntax>()?.Identifier.ValueText);
            });
        Assert.Empty(Bake().DescendantNodes().OfType<GotoStatementSyntax>().Select(jump => $"`{jump}` at line {Line(jump)}"));   // it could skip the rest of a stage
        // an exit added to a stage or taken from one is a decision: change the table with it
        Assert.Equal(Stages.Select(stage => stage + " " + (expected.TryGetValue(stage, out int count) ? count : 0)), found);
    }

    static bool ReturnsFail(ReturnStatementSyntax statement) =>
        statement.Expression is InvocationExpressionSyntax invocation
        && invocation.Expression is IdentifierNameSyntax name && name.Identifier.ValueText == "Fail";

    [Fact]
    public void No_method_of_the_bake_shadows_a_field_or_a_method_of_it()
    {
        var names = Fields();
        Assert.Equal(86, names.Count);   // cfg, and the 85 locals of the one method that more than one method names now
        foreach (var method in Bake().Members.OfType<MethodDeclarationSyntax>()) names.Add(method.Identifier.ValueText);
        names.Add("Fail");   // UniversalBaker's, and every exit is a call of it
        Assert.Empty(Bake().Members.OfType<MethodDeclarationSyntax>().SelectMany(method => method.DescendantNodes()).Select(DeclaredName)
            .Where(identifier => names.Contains(identifier.ValueText))
            .Select(identifier => $"{identifier.ValueText} at line {identifier.GetLocation().GetLineSpan().StartLinePosition.Line + 1}"));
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

    // A FIELD IS SET BEFORE IT IS READ. While the 85 were locals the compiler refused a read before the assignment. As
    // fields they start as null, false or 0, and a stage that reads one too early builds. Held per field: the first stage
    // that sets it comes before every other stage that names it; in that stage the first statement that names it - itself
    // or through a helper it calls - is, at the stage's top level, `x = ...;` or a call that fills it by `out x`, and does
    // not read it; and the field is listed under that stage's name. A placeholder needs a value-producing assignment
    // or out call in that stage. The fields a second stage writes as well are pinned.
    [Fact]
    public void Every_field_is_set_by_a_stage_before_any_stage_reads_it_and_is_listed_under_that_stage()
    {
        var byName = ByName();
        var fields = Fields(); fields.Remove("cfg");
        IEnumerable<IdentifierNameSyntax> Own(SyntaxNode node) => node.DescendantNodesAndSelf().OfType<IdentifierNameSyntax>().Where(identifier => fields.Contains(identifier.Identifier.ValueText) && NamesTheBakesOwn(identifier));
        var mentions = byName.ToDictionary(method => method.Key, method => Own(method.Value)
            .Select(identifier => (name: identifier.Identifier.ValueText, target: Whole(identifier)))
            .Select(mention => (mention.name, mention.target, sets: IsWritten(mention.target))).ToArray());
        var ofStage = Stages.ToDictionary(stage => stage, stage => new[] { stage }.Concat(ReachedFrom(byName[stage], byName)).Distinct().SelectMany(method => mentions[method]).ToArray());

        var listedUnder = new Dictionary<string, string>();
        string heading = null;
        foreach (var field in FieldLines())
        {
            // a heading is a comment that is a stage's name, alone or before a colon; any other comment is about the field
            heading = field.GetLeadingTrivia().Where(trivia => trivia.IsKind(SyntaxKind.SingleLineCommentTrivia)).Select(trivia => trivia.ToString().Substring(2).Split(':')[0].Trim()).LastOrDefault(Stages.Contains) ?? heading;
            foreach (var variable in field.Declaration.Variables) { listedUnder[variable.Identifier.ValueText] = heading; Assert.Null(variable.Initializer); }
        }

        var wrong = new List<string>();
        var setAgain = new List<string>();
        foreach (string field in fields.OrderBy(name => name, StringComparer.Ordinal))
        {
            string first = Stages.FirstOrDefault(stage => ofStage[stage].Any(mention => mention.name == field && mention.sets));
            if (first == null) { wrong.Add(field + ": no stage sets it"); continue; }
            foreach (string early in Stages.TakeWhile(stage => stage != first).Where(stage => ofStage[stage].Any(mention => mention.name == field)))
                wrong.Add($"{field}: {early} reads it, and {first} is the first stage that sets it");
            var opening = byName[first].Body.Statements.FirstOrDefault(statement => Own(statement).Any(identifier => identifier.Identifier.ValueText == field)
                || ReachedFrom(statement, byName).Any(method => mentions[method].Any(mention => mention.name == field)));
            var said = opening == null ? new IdentifierNameSyntax[0] : Own(opening).Where(identifier => identifier.Identifier.ValueText == field).ToArray();
            bool sets = said.Length == 1 && IsSetAtTopLevel(said[0], opening)
                && !ReachedFrom(opening, byName).Any(method => mentions[method].Any(mention => mention.name == field));
            if (!sets) wrong.Add($"{field}: the first statement of {first} that names it (line {(opening == null ? 0 : Line(opening))}) does not set it at the stage's top level");
            if (sets && Whole(said[0]).Parent is AssignmentExpressionSyntax start && IsPlaceholder(start.Right)
                && !ofStage[first].Any(mention => mention.name == field && GivesValue(mention.target)))
                wrong.Add($"{field}: {first} starts it as {start.Right}, and has no assignment or out call that could replace it");
            string setBy = string.Join(",", Stages.Where(stage => ofStage[stage].Any(mention => mention.name == field && mention.sets)));
            if (setBy != first) setAgain.Add(field + ": " + setBy);
            if (listedUnder[field] != first) wrong.Add($"{field}: listed under '{listedUnder[field]}', first set by {first}");
            if (!Stages.Any(stage => ofStage[stage].Any(mention => mention.name == field && !mention.sets))) wrong.Add(field + ": set and never read");
        }
        Assert.Empty(wrong);
        // the rig leaves the C# route for Blender's in two places (the port's last word, and the port's own answer)
        Assert.Equal(new[]
        {
            "glbRoute: ConvertForDeploy,CheckSlimCache,SlimRig", "rigFallbackWhy: CheckSlimCache,SlimRig", "rigFellBack: CheckSlimCache,SlimRig",
            "roleFbxMissing: NameOutputs,CheckSlimCache", "slimOut: NameOutputs,CheckSlimCache,SlimRig"
        }, setAgain);
    }

    static ExpressionSyntax Whole(IdentifierNameSyntax identifier) => identifier.Parent is MemberAccessExpressionSyntax access && access.Name == identifier ? (ExpressionSyntax)access : identifier;

    static bool IsPlaceholder(ExpressionSyntax value)
    {
        while (value is ParenthesizedExpressionSyntax parentheses)
            value = parentheses.Expression;
        return value.IsKind(SyntaxKind.NullLiteralExpression) || value.IsKind(SyntaxKind.FalseLiteralExpression)
            || value.IsKind(SyntaxKind.DefaultLiteralExpression) || value.IsKind(SyntaxKind.DefaultExpression)
            || value is LiteralExpressionSyntax literal && literal.IsKind(SyntaxKind.StringLiteralExpression) && literal.Token.ValueText.Length == 0;
    }

    static bool GivesValue(ExpressionSyntax target) =>
        target.Parent is ArgumentSyntax argument && argument.RefKindKeyword.IsKind(SyntaxKind.OutKeyword)
        || target.Parent is AssignmentExpressionSyntax assignment && assignment.Left == target
            && assignment.IsKind(SyntaxKind.SimpleAssignmentExpression) && !IsPlaceholder(assignment.Right)
            && !SyntaxFactory.AreEquivalent(target, assignment.Right);

    // `x = ...`, `x |= ...`, `x ??= ...`, `x++`, `(x, y) = ...`, handed over as `out x` or `ref x`, or given a second name (`ref var y = ref x`)
    static bool IsWritten(ExpressionSyntax target)
    {
        if (target.Parent is ArgumentSyntax argument)
            return argument.Parent is TupleExpressionSyntax tuple ? IsWritten(tuple) : argument.RefKindKeyword.IsKind(SyntaxKind.OutKeyword) || argument.RefKindKeyword.IsKind(SyntaxKind.RefKeyword);
        return (target.Parent is AssignmentExpressionSyntax assignment && assignment.Left == target) || target.Parent is RefExpressionSyntax
            || target.Parent.IsKind(SyntaxKind.PreIncrementExpression) || target.Parent.IsKind(SyntaxKind.PreDecrementExpression)
            || target.Parent.IsKind(SyntaxKind.PostIncrementExpression) || target.Parent.IsKind(SyntaxKind.PostDecrementExpression);
    }

    // The first write must run on every fall-through path through this statement. An out argument in a lambda,
    // conditional expression or conditional access can leave the field at its default even at the stage's top level.
    static bool IsSetAtTopLevel(IdentifierNameSyntax identifier, StatementSyntax statement)
    {
        SyntaxNode target = Whole(identifier);
        if (target.Parent is AssignmentExpressionSyntax assignment)
            return assignment.Left == target && assignment.IsKind(SyntaxKind.SimpleAssignmentExpression)
                && statement is ExpressionStatementSyntax expression && expression.Expression == assignment;

        if (target.Parent is not ArgumentSyntax argument || !argument.RefKindKeyword.IsKind(SyntaxKind.OutKeyword)
            || argument.Parent?.Parent is not InvocationExpressionSyntax call)
            return false;

        if (statement is LocalDeclarationStatementSyntax local)
            return local.Declaration.Variables.Any(variable => variable.Initializer?.Value == call);

        return statement is ExpressionStatementSyntax expressionStatement
            && (expressionStatement.Expression == call || expressionStatement.Expression is AssignmentExpressionSyntax outer
                && outer.IsKind(SyntaxKind.SimpleAssignmentExpression) && outer.Right == call);
    }
}
