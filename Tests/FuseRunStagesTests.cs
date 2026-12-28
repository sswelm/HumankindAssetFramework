using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Xunit;

// THE FUSE RUN'S STAGES (2026-12-28). One fuse group was planned by one method until 2026-12-27; it is the class
// GlbDisconnectedParts.FuseRun now, in six files, and Run() starts its 21 stages. What the one method could not get
// wrong, the class can, and the compiler says nothing: a stage that Run() no longer starts, a method nothing calls, and
// a local declared with a field's name - the stage then sets the local, and every later stage reads a field that was
// never set. The review of the static bake's split (StaticBakeStagesTests) found these; the fuse run has the same shape.
public class FuseRunStagesTests
{
    // Stage order matters because a later stage reads fields set by an earlier one.
    static readonly string[] Stages =
    {
        "ReadFile", "Gather", "KeepGhostVertices", "MeasureWeldDistance", "Weld", "FindIslands", "JudgeMirroredParts",
        "FindStitchedParts", "PrepareExposure", "FindSheets", "MakeSheetsConsistent", "BuildTwinGrid", "MeasureTwins",
        "JudgeDirections", "LeaveOutHiddenTwins", "LiftLayersClear", "Report", "SignVertexNormals", "TurnCornerNormals",
        "EmitVertices", "FillPlan"
    };

    static readonly string[] Arguments = { "source", "nodeIndices", "weldFraction", "fusedName", "checkMirrored", "runVerdict", "native", "shared", "liftLayers", "cornerNormals" };

    static string EditorDir()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir != null && !File.Exists(Path.Combine(dir.FullName, "editor", "GlbDisconnectedParts.FuseRun.cs"))) dir = dir.Parent;
        Assert.True(dir != null, "could not find editor/GlbDisconnectedParts.FuseRun.cs above the test assembly");
        return Path.Combine(dir.FullName, "editor");
    }

    static SyntaxNode Root(string file)
    {
        var options = new CSharpParseOptions(LanguageVersion.CSharp9, preprocessorSymbols: new[] { "UNITY_EDITOR" });
        var tree = CSharpSyntaxTree.ParseText(File.ReadAllText(file), options, file);
        Assert.Empty(tree.GetDiagnostics().Where(diagnostic => diagnostic.Severity == DiagnosticSeverity.Error));
        return tree.GetRoot();
    }

    static IEnumerable<ClassDeclarationSyntax> Classes(string file, string name) =>
        Root(file).DescendantNodes().OfType<ClassDeclarationSyntax>().Where(declaration => declaration.Identifier.ValueText == name);

    static string[] FuseRunFiles() => Directory.GetFiles(EditorDir(), "GlbDisconnectedParts.FuseRun*.cs").OrderBy(file => file, StringComparer.Ordinal).ToArray();

    // The class is partial: its members are those of every part, in every file that holds one.
    static MemberDeclarationSyntax[] FuseRunMembers() => FuseRunFiles().SelectMany(file => Classes(file, "FuseRun")).SelectMany(part => part.Members).ToArray();

    static MethodDeclarationSyntax[] Methods() => FuseRunMembers().OfType<MethodDeclarationSyntax>().ToArray();

    static string Where(SyntaxToken token) => $"{token.ValueText} at {Path.GetFileName(token.SyntaxTree.FilePath)}:{token.GetLocation().GetLineSpan().StartLinePosition.Line + 1}";

    static void AssertCode(string expected, SyntaxNode actual)
    {
        Assert.NotNull(actual);
        Assert.Equal(SyntaxFactory.ParseStatement(expected).DescendantTokens().Select(token => token.Text),
            actual.DescendantTokens().Select(token => token.Text));
    }

    // WHERE THE CLASS IS. The tests below read the six FuseRun files. A seventh part written into another file of the
    // fuser would be compiled into the same class and read by none of them; a line switched off by `#if` reads the same
    // to them whichever way the switch stands. So: six files, one part in each, no part anywhere else, no directive.
    [Fact]
    public void The_fuse_run_is_six_files_with_one_part_each_and_no_part_or_switch_elsewhere()
    {
        string[] files = FuseRunFiles();
        Assert.Equal(6, files.Length);                          // a seventh file is a decision: change this number with it
        foreach (string file in files)
        {
            Assert.Single(Classes(file, "FuseRun"));
            Assert.False(Root(file).ContainsDirectives, Path.GetFileName(file) + " holds a preprocessor line: the tests read one branch of it only");
        }
        var elsewhere = Directory.GetFiles(EditorDir(), "GlbDisconnectedParts*.cs").Where(file => !files.Contains(file))
            .Where(file => Classes(file, "FuseRun").Any()).Select(Path.GetFileName);
        Assert.Empty(elsewhere);
        // only methods, fields and the one constructor: a property or an event would be read by none of the tests below
        var otherKinds = FuseRunMembers().Where(member => !(member is MethodDeclarationSyntax) && !(member is FieldDeclarationSyntax) && !(member is ConstructorDeclarationSyntax))
            .Select(member => member.Kind().ToString());
        Assert.Empty(otherKinds);
    }

    [Fact]
    public void The_ten_arguments_reach_the_run_in_order_from_PlanFuse_through_PlanFuseCore_to_the_fields()
    {
        var fuser = Assert.Single(Classes(Path.Combine(EditorDir(), "GlbDisconnectedParts.cs"), "GlbDisconnectedParts"));
        var core = Assert.Single(fuser.Members.OfType<MethodDeclarationSyntax>(), method => method.Identifier.ValueText == "PlanFuseCore");
        Assert.False(core.ContainsDirectives);
        string arguments = string.Join(", ", Arguments);
        // PlanFuseCore's own parameters, in their own order, are the run's arguments: none dropped, none swapped
        Assert.Equal(Arguments, core.ParameterList.Parameters.Select(parameter => parameter.Identifier.ValueText));
        AssertCode("{ return new FuseRun(" + arguments + ").Run(); }", core.Body);
        // the run is made there and nowhere else, and PlanFuseCore is called once, with the same ten names in the same order
        // (two of them are `bool` side by side: swapped, it builds)
        // (looked for in every file of the fuser, not in the one that holds them today)
        var everywhere = Directory.GetFiles(EditorDir(), "GlbDisconnectedParts*.cs").SelectMany(file => Root(file).DescendantNodes()).ToArray();
        var made = Assert.Single(everywhere.OfType<ObjectCreationExpressionSyntax>(), creation => creation.Type.ToString() == "FuseRun");
        Assert.Equal("PlanFuseCore", made.Ancestors().OfType<MethodDeclarationSyntax>().First().Identifier.ValueText);
        var call = Assert.Single(everywhere.OfType<InvocationExpressionSyntax>(), invocation => invocation.Expression.ToString() == "PlanFuseCore");
        Assert.Equal(Arguments, call.ArgumentList.Arguments.Select(argument => argument.ToString()));
        // the constructor takes the same ten, of the same types, and does nothing but keep each in the field of its name
        var constructor = Assert.Single(FuseRunMembers().OfType<ConstructorDeclarationSyntax>());
        Assert.Equal(core.ParameterList.Parameters.Select(parameter => parameter.Type.ToString() + " " + parameter.Identifier.ValueText),
            constructor.ParameterList.Parameters.Select(parameter => parameter.Type.ToString() + " " + parameter.Identifier.ValueText));
        AssertCode("{ " + string.Join(" ", Arguments.Select(name => "this." + name + " = " + name + ";")) + " }", constructor.Body);
    }

    [Fact]
    public void Run_starts_the_stages_in_fuse_order_and_only_an_empty_gather_ends_it_early()
    {
        var run = Assert.Single(Methods(), method => method.Identifier.ValueText == "Run");
        var expected = new List<string>();
        foreach (string stage in Stages) expected.Add(stage == "Gather" ? "if (!Gather()) return plan;" : stage + "();");
        AssertCode("{ " + string.Join(" ", expected) + " return plan; }", run.Body);
    }

    // a name that stands for a member of something else: `plan.Weld` is the plan's field, not the stage
    static bool OfAnotherObject(IdentifierNameSyntax name) =>
        name.Parent is MemberAccessExpressionSyntax access && access.Name == name && access.Expression is IdentifierNameSyntax owner && owner.Identifier.ValueText == "plan";

    [Fact]
    public void Every_stage_is_declared_once_plain_takes_nothing_and_is_started_from_Run_alone()
    {
        var methods = Methods();
        foreach (string name in Stages)
        {
            var stage = Assert.Single(methods, method => method.Identifier.ValueText == name);
            Assert.Empty(stage.ParameterList.Parameters);
            Assert.Null(stage.TypeParameterList);
            Assert.Equal(name == "Gather" ? "bool" : "void", stage.ReturnType.WithoutTrivia().ToString());
            // private, as written: with a modifier it could be started from outside the class (internal), go on without
            // being finished (async), or be compiled away (an attribute)
            Assert.Empty(stage.Modifiers);
            Assert.Empty(stage.AttributeLists);
        }
        // A stage named anywhere else - called from another method, through `this` or another name for the run, or handed
        // on as a delegate - would run twice, or out of turn. The one name let through is the plan's own field, `plan.Weld`.
        var namedOutsideRun = methods.Where(method => method.Identifier.ValueText != "Run")
            .SelectMany(method => method.DescendantNodes().OfType<IdentifierNameSyntax>())
            .Where(name => Stages.Contains(name.Identifier.ValueText) && !OfAnotherObject(name))
            .Select(name => Where(name.Identifier));
        Assert.Empty(namedOutsideRun);
    }

    // A method that nothing else in the class names is a stage Run() forgot, or a helper whose last caller went: it builds
    // without a warning either way (the class is private, and so are its methods). A method's own body does not count
    // (a helper that calls itself, or a kernel of the same name: HafNativeKernels.WeldClasses inside WeldClasses), nor
    // does the same word as a member of another object.
    [Fact]
    public void Every_method_but_Run_is_named_by_another_method_of_the_class()
    {
        var methods = Methods();
        var unnamed = new List<string>();
        foreach (var method in methods.Where(method => method.Identifier.ValueText != "Run"))
        {
            string name = method.Identifier.ValueText;
            bool named = methods.Where(other => other != method).SelectMany(other => other.DescendantNodes().OfType<IdentifierNameSyntax>())
                .Any(identifier => identifier.Identifier.ValueText == name
                    && !(identifier.Parent is MemberAccessExpressionSyntax access && access.Name == identifier && !(access.Expression is ThisExpressionSyntax)));
            if (!named) unnamed.Add(name);
        }
        Assert.Empty(unnamed);
        Assert.Equal(48, methods.Length);                       // Run, the 21 stages, 26 that were local functions of the one method
    }

    [Fact]
    public void No_method_of_the_fuse_run_shadows_a_field()
    {
        var members = FuseRunMembers();
        var fields = new HashSet<string>(members.OfType<FieldDeclarationSyntax>().SelectMany(field => field.Declaration.Variables).Select(variable => variable.Identifier.ValueText));
        Assert.Equal(130, fields.Count);                        // 129 fields - the run's arguments and what its stages share - and one constant
        Assert.Contains("pos", fields); Assert.Contains("classes", fields); Assert.Contains("plan", fields);

        // (the constructor's parameters carry the fields' names on purpose, and its body is held word for word above)
        var shadowing = members.OfType<MethodDeclarationSyntax>()
            .SelectMany(method => method.DescendantNodes())
            .Select(DeclaredName)
            .Where(identifier => fields.Contains(identifier.ValueText))
            .Select(Where);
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
