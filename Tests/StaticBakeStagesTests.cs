using System.Collections.Generic;
using System.Linq;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Xunit;

public class StaticBakeStagesTests
{
    // Stage order matters because a later stage can read fields set by an earlier one.
    static readonly string[] Stages =
    {
        "CheckName", "PrepareFolders", "ChooseExtraction", "CheckExtractionCache", "ExtractSource",
        "ImportSource", "ListMaterials", "PackAtlas", "CombineMeshes", "ScaleAndRotate", "Place",
        "FixWinding", "MapUVsByHeight", "AddBackFaces", "SaveAtlas", "UnweldForFacets", "PartTwins",
        "BuildRig", "CutNationFlag", "SplitForTheGame", "SaveMeshAssets", "SaveMaterials", "SavePrefab",
        "BakeSkeleton", "Finish"
    };

    static ClassDeclarationSyntax FindClass(string source, string name)
    {
        var options = new CSharpParseOptions(LanguageVersion.CSharp9, preprocessorSymbols: new[] { "UNITY_EDITOR" });
        var tree = CSharpSyntaxTree.ParseText(source, options);
        Assert.Empty(tree.GetDiagnostics().Where(diagnostic => diagnostic.Severity == DiagnosticSeverity.Error));
        return Assert.Single(tree.GetRoot().DescendantNodes().OfType<ClassDeclarationSyntax>(),
            declaration => declaration.Identifier.ValueText == name);
    }

    static ClassDeclarationSyntax StaticBake() => FindClass(BakerSource.StaticBake(), "StaticBake");

    [Fact]
    public void BuildInner_runs_the_static_bake_and_forwards_its_result_and_extraction()
    {
        var baker = FindClass(BakerSource.Main(), "UniversalBaker");
        var build = Assert.Single(baker.Members.OfType<MethodDeclarationSyntax>(),
            method => method.Identifier.ValueText == "BuildInner");
        AssertCode(@"{ extraction = default;
                       var bake = new StaticBake(cfg);
                       BakeResult result = bake.Run();
                       extraction = bake.extraction;
                       return result; }", build.Body);
    }

    [Fact]
    public void Run_short_circuits_in_bake_order_and_always_disposes_the_prepared_source()
    {
        var run = Assert.Single(StaticBake().Members.OfType<MethodDeclarationSyntax>(),
            method => method.Identifier.ValueText == "Run");
        Assert.NotNull(run.Body);
        var guarded = Assert.IsType<TryStatementSyntax>(Assert.Single(run.Body.Statements));
        Assert.Empty(guarded.Catches);
        Assert.NotNull(guarded.Finally);
        AssertCode("preparedSource?.Dispose();", Assert.Single(guarded.Finally.Block.Statements));

        var result = Assert.IsType<ReturnStatementSyntax>(Assert.Single(guarded.Block.Statements)).Expression;
        foreach (string stage in Stages.Take(Stages.Length - 1))
        {
            var next = Assert.IsType<BinaryExpressionSyntax>(result);
            Assert.Equal(SyntaxKind.CoalesceExpression, next.Kind());
            AssertStageCall(stage, next.Left);
            result = next.Right;
        }
        AssertStageCall(Stages.Last(), result);
    }

    static void AssertStageCall(string name, ExpressionSyntax expression)
    {
        var call = Assert.IsType<InvocationExpressionSyntax>(expression);
        Assert.Equal(name, Assert.IsType<IdentifierNameSyntax>(call.Expression).Identifier.ValueText);
        Assert.Empty(call.ArgumentList.Arguments);
    }

    static void AssertCode(string expected, SyntaxNode actual)
    {
        Assert.NotNull(actual);
        Assert.Equal(SyntaxFactory.ParseStatement(expected).DescendantTokens().Select(token => token.Text),
            actual.DescendantTokens().Select(token => token.Text));
    }

    [Fact]
    public void Every_stage_is_declared_once_and_only_Finish_requires_a_result()
    {
        var methods = StaticBake().Members.OfType<MethodDeclarationSyntax>().ToArray();
        var stages = methods.Where(method => method.Identifier.ValueText != "Run" && method.Identifier.ValueText != "Lap");
        Assert.Equal(Stages.OrderBy(name => name), stages.Select(method => method.Identifier.ValueText).OrderBy(name => name));
        foreach (var stage in stages)
        {
            string name = stage.Identifier.ValueText;
            Assert.Empty(stage.ParameterList.Parameters);
            Assert.Null(stage.TypeParameterList);
            Assert.Equal(name == "Finish" ? "BakeResult" : "BakeResult?", stage.ReturnType.WithoutTrivia().ToString());
        }

        // Calls from other methods can repeat a stage or bypass Run's refusal handling.
        var callsOutsideRun = methods.Where(method => method.Identifier.ValueText != "Run")
            .SelectMany(method => method.DescendantNodes().OfType<InvocationExpressionSyntax>())
            .Select(call => call.Expression is MemberAccessExpressionSyntax access && access.Expression is ThisExpressionSyntax
                ? access.Name : call.Expression as SimpleNameSyntax)
            .Where(name => name != null && Stages.Contains(name.Identifier.ValueText));
        Assert.Empty(callsOutsideRun);
    }

    [Fact]
    public void No_bake_method_shadows_a_field()
    {
        var bake = StaticBake();
        var fieldNames = bake.Members.OfType<FieldDeclarationSyntax>()
            .SelectMany(field => field.Declaration.Variables)
            .Select(variable => variable.Identifier.ValueText);
        var fields = new HashSet<string>(fieldNames);
        Assert.NotEmpty(fields);

        // A stage that writes a local with a field's name can leave later stages reading the field's default value.
        var shadowing = bake.Members.OfType<MethodDeclarationSyntax>()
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
