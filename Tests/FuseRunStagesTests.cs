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

    static string EditorDir()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir != null && !File.Exists(Path.Combine(dir.FullName, "editor", "GlbDisconnectedParts.FuseRun.cs"))) dir = dir.Parent;
        Assert.True(dir != null, "could not find editor/GlbDisconnectedParts.FuseRun.cs above the test assembly");
        return Path.Combine(dir.FullName, "editor");
    }

    static IEnumerable<ClassDeclarationSyntax> Classes(string file, string name)
    {
        var options = new CSharpParseOptions(LanguageVersion.CSharp9, preprocessorSymbols: new[] { "UNITY_EDITOR" });
        var tree = CSharpSyntaxTree.ParseText(File.ReadAllText(file), options, file);
        Assert.Empty(tree.GetDiagnostics().Where(diagnostic => diagnostic.Severity == DiagnosticSeverity.Error));
        return tree.GetRoot().DescendantNodes().OfType<ClassDeclarationSyntax>().Where(declaration => declaration.Identifier.ValueText == name);
    }

    // The class is partial: its members are those of every part, in every file that holds one.
    static MemberDeclarationSyntax[] FuseRunMembers()
    {
        string[] files = Directory.GetFiles(EditorDir(), "GlbDisconnectedParts.FuseRun*.cs").OrderBy(file => file, StringComparer.Ordinal).ToArray();
        Assert.Equal(6, files.Length);                          // a seventh file is a decision: change this number with it
        var parts = files.SelectMany(file => Classes(file, "FuseRun")).ToArray();
        Assert.Equal(files.Length, parts.Length);               // one part in each
        return parts.SelectMany(part => part.Members).ToArray();
    }

    static MethodDeclarationSyntax[] Methods() => FuseRunMembers().OfType<MethodDeclarationSyntax>().ToArray();

    static void AssertCode(string expected, SyntaxNode actual)
    {
        Assert.NotNull(actual);
        Assert.Equal(SyntaxFactory.ParseStatement(expected).DescendantTokens().Select(token => token.Text),
            actual.DescendantTokens().Select(token => token.Text));
    }

    [Fact]
    public void PlanFuseCore_runs_the_fuse_run_with_every_argument_it_was_given()
    {
        var fuser = Assert.Single(Classes(Path.Combine(EditorDir(), "GlbDisconnectedParts.cs"), "GlbDisconnectedParts"));
        var plan = Assert.Single(fuser.Members.OfType<MethodDeclarationSyntax>(), method => method.Identifier.ValueText == "PlanFuseCore");
        // the method's own parameters, in its own order, are the run's arguments: none dropped, none swapped
        string arguments = string.Join(", ", plan.ParameterList.Parameters.Select(parameter => parameter.Identifier.ValueText));
        Assert.Equal(10, plan.ParameterList.Parameters.Count);
        AssertCode("{ return new FuseRun(" + arguments + ").Run(); }", plan.Body);
        var constructor = Assert.Single(FuseRunMembers().OfType<ConstructorDeclarationSyntax>());
        Assert.Equal(plan.ParameterList.Parameters.Select(parameter => parameter.Type.ToString() + " " + parameter.Identifier.ValueText),
            constructor.ParameterList.Parameters.Select(parameter => parameter.Type.ToString() + " " + parameter.Identifier.ValueText));
        // and the constructor keeps each one in the field of its name
        foreach (var parameter in constructor.ParameterList.Parameters)
            Assert.Contains(constructor.Body.Statements.OfType<ExpressionStatementSyntax>(),
                statement => statement.Expression.ToString() == "this." + parameter.Identifier.ValueText + " = " + parameter.Identifier.ValueText);
    }

    [Fact]
    public void Run_starts_the_stages_in_fuse_order_and_only_an_empty_gather_ends_it_early()
    {
        var run = Assert.Single(Methods(), method => method.Identifier.ValueText == "Run");
        var expected = new List<string>();
        foreach (string stage in Stages) expected.Add(stage == "Gather" ? "if (!Gather()) return plan;" : stage + "();");
        AssertCode("{ " + string.Join(" ", expected) + " return plan; }", run.Body);
    }

    [Fact]
    public void Every_stage_is_declared_once_takes_nothing_and_is_started_from_Run_alone()
    {
        var methods = Methods();
        foreach (string name in Stages)
        {
            var stage = Assert.Single(methods, method => method.Identifier.ValueText == name);
            Assert.Empty(stage.ParameterList.Parameters);
            Assert.Null(stage.TypeParameterList);
            Assert.Equal(name == "Gather" ? "bool" : "void", stage.ReturnType.WithoutTrivia().ToString());
        }
        // A stage named anywhere else - called from another method, or handed on as a delegate - would run twice, or out of turn.
        var namedOutsideRun = methods.Where(method => method.Identifier.ValueText != "Run")
            .SelectMany(method => method.DescendantNodes().OfType<IdentifierNameSyntax>())
            .Where(name => Stages.Contains(name.Identifier.ValueText) && !(name.Parent is MemberAccessExpressionSyntax access && access.Name == name && !(access.Expression is ThisExpressionSyntax)))
            .Select(name => $"{name.Identifier.ValueText} at {Path.GetFileName(name.SyntaxTree.FilePath)}:{name.GetLocation().GetLineSpan().StartLinePosition.Line + 1}");
        Assert.Empty(namedOutsideRun);
    }

    // A method that nothing in the class names is a stage Run() forgot, or a helper whose last caller went: it builds
    // without a warning either way (the class is private, and so are its methods).
    [Fact]
    public void Every_method_but_Run_is_named_somewhere_in_the_class()
    {
        var methods = Methods();
        Assert.Equal(48, methods.Length);                       // Run, the 21 stages, 26 that were local functions of the one method
        var named = new HashSet<string>(FuseRunMembers().SelectMany(member => member.DescendantNodes().OfType<IdentifierNameSyntax>()).Select(name => name.Identifier.ValueText));
        Assert.Empty(methods.Select(method => method.Identifier.ValueText).Where(name => name != "Run" && !named.Contains(name)));
    }

    [Fact]
    public void No_method_of_the_fuse_run_shadows_a_field()
    {
        var members = FuseRunMembers();
        var fields = new HashSet<string>(members.OfType<FieldDeclarationSyntax>().SelectMany(field => field.Declaration.Variables).Select(variable => variable.Identifier.ValueText));
        Assert.Equal(130, fields.Count);                        // the run's arguments and what its stages share
        Assert.Contains("pos", fields); Assert.Contains("classes", fields); Assert.Contains("plan", fields);

        // (the constructor's parameters carry the fields' names on purpose: it is `this.x = x`, held by the first test)
        var shadowing = members.OfType<MethodDeclarationSyntax>()
            .SelectMany(method => method.DescendantNodes())
            .Select(DeclaredName)
            .Where(identifier => fields.Contains(identifier.ValueText))
            .Select(identifier => $"{identifier.ValueText} at {Path.GetFileName(identifier.SyntaxTree.FilePath)}:{identifier.GetLocation().GetLineSpan().StartLinePosition.Line + 1}");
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
