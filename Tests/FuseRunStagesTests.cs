using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Operations;
using Newtonsoft.Json.Linq;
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

    static readonly string[] Arguments = { "source", "nodeIndices", "weldFraction", "fusedName", "checkMirrored", "runVerdict", "native", "shared", "liftLayers", "cornerNormals", "turnDoubleWalls" };

    static string EditorDir()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir != null && !File.Exists(Path.Combine(dir.FullName, "editor", "GlbDisconnectedParts.FuseRun.cs"))) dir = dir.Parent;
        Assert.True(dir != null, "could not find editor/GlbDisconnectedParts.FuseRun.cs above the test assembly");
        return Path.Combine(dir.FullName, "editor");
    }

    static SyntaxTree[] ReadEditorSources(bool unityEditor)
    {
        var options = new CSharpParseOptions(LanguageVersion.CSharp9,
            preprocessorSymbols: unityEditor ? new[] { "UNITY_EDITOR" } : Array.Empty<string>());
        return Directory.EnumerateFiles(EditorDir(), "*.cs", SearchOption.AllDirectories)
            .OrderBy(file => file, StringComparer.Ordinal)
            .Select(file => CSharpSyntaxTree.ParseText(File.ReadAllText(file), options, file)).ToArray();
    }

    static readonly Lazy<SyntaxTree[]> EditorSources = new Lazy<SyntaxTree[]>(() => ReadEditorSources(unityEditor: true));

    static IEnumerable<ClassDeclarationSyntax> FuserParts(IEnumerable<SyntaxTree> trees) => trees
        .SelectMany(tree => ((CompilationUnitSyntax)tree.GetRoot()).Members.OfType<ClassDeclarationSyntax>())
        .Where(part => part.Identifier.ValueText == "GlbDisconnectedParts");

    static IEnumerable<ClassDeclarationSyntax> FuseRunParts(IEnumerable<SyntaxTree> trees) => FuserParts(trees)
        .SelectMany(part => part.Members.OfType<ClassDeclarationSyntax>()).Where(part => part.Identifier.ValueText == "FuseRun");

    static IEnumerable<MemberDeclarationSyntax> FuseRunMembers() => FuseRunParts(EditorSources.Value).SelectMany(part => part.Members);

    static MethodDeclarationSyntax[] Methods() => FuseRunMembers().OfType<MethodDeclarationSyntax>().ToArray();

    static CSharpCompilation BindFuser()
    {
        var trees = FuserParts(EditorSources.Value).Select(part => part.SyntaxTree)
            .Concat(EditorSources.Value.Where(tree => Path.GetFileName(tree.FilePath).StartsWith("HafNativeKernels", StringComparison.Ordinal)))
            .Distinct();
        var json = typeof(JObject).Assembly;
        var assemblies = new[] { typeof(object).Assembly, typeof(Enumerable).Assembly, typeof(System.Diagnostics.Stopwatch).Assembly, json };
        // Local game references may supply a .NET Standard Newtonsoft.Json; CI uses its .NET Framework build.
        var facades = json.GetReferencedAssemblies().Where(reference => reference.Name == "netstandard").Select(Assembly.Load);
        var references = assemblies.Concat(facades).Select(assembly => assembly.Location).Distinct()
            .Select(path => MetadataReference.CreateFromFile(path));
        return CSharpCompilation.Create("FuseRunWiring", trees, references,
            new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary));
    }

    static readonly Lazy<CSharpCompilation> FuserCompilation = new Lazy<CSharpCompilation>(BindFuser);

    static string Where(SyntaxToken token) => $"{token.ValueText} at {Path.GetFileName(token.SyntaxTree.FilePath)}:{token.GetLocation().GetLineSpan().StartLinePosition.Line + 1}";

    static void AssertCode(string expected, SyntaxNode actual)
    {
        Assert.NotNull(actual);
        Assert.False(actual.ContainsDirectives);
        Assert.Equal(SyntaxFactory.ParseStatement(expected).DescendantTokens().Select(token => token.Text),
            actual.DescendantTokens().Select(token => token.Text));
    }

    [Fact]
    public void The_fuse_run_is_six_files_with_one_part_each_and_no_part_or_switch_elsewhere()
    {
        string[] files = Directory.GetFiles(EditorDir(), "GlbDisconnectedParts.FuseRun*.cs");
        Assert.Equal(6, files.Length);
        foreach (var sources in new[] { EditorSources.Value, ReadEditorSources(unityEditor: false) })
        {
            var parts = FuseRunParts(sources).ToArray();
            Assert.Equal(files.OrderBy(file => file, StringComparer.Ordinal),
                parts.Select(part => part.SyntaxTree.FilePath).OrderBy(file => file, StringComparer.Ordinal));
            foreach (var part in parts)
            {
                Assert.Equal(new[] { SyntaxKind.SealedKeyword, SyntaxKind.PartialKeyword }, part.Modifiers.Select(modifier => modifier.Kind()));
                Assert.False(part.SyntaxTree.GetRoot().ContainsDirectives, Path.GetFileName(part.SyntaxTree.FilePath) + " contains a preprocessor directive");
                Assert.Empty(part.SyntaxTree.GetDiagnostics().Where(diagnostic => diagnostic.Severity == DiagnosticSeverity.Error));
            }
        }
        // only methods, fields and the one constructor: a property or an event would be read by none of the tests below
        var otherKinds = FuseRunMembers().Where(member => !(member is MethodDeclarationSyntax) && !(member is FieldDeclarationSyntax) && !(member is ConstructorDeclarationSyntax))
            .Select(member => member.Kind().ToString());
        Assert.Empty(otherKinds);
    }

    [Fact]
    public void The_eleven_arguments_reach_the_run_in_order_from_PlanFuse_through_PlanFuseCore_to_the_fields()
    {
        var parts = FuserParts(EditorSources.Value).ToArray();
        var methods = parts.SelectMany(part => part.Members.OfType<MethodDeclarationSyntax>());
        var plan = Assert.Single(methods.Where(method => method.Identifier.ValueText == "PlanFuse" && method.ParameterList.Parameters.Count == Arguments.Length - 1));
        var core = Assert.Single(methods.Where(method => method.Identifier.ValueText == "PlanFuseCore"));
        Assert.False(plan.ContainsDirectives);
        Assert.False(core.ContainsDirectives);
        Assert.Equal(Arguments.Where(name => name != "native"), plan.ParameterList.Parameters.Select(parameter => parameter.Identifier.ValueText));
        Assert.Equal(Arguments, core.ParameterList.Parameters.Select(parameter => parameter.Identifier.ValueText));
        string arguments = string.Join(", ", Arguments);
        AssertCode($@"{{ var native = new List<IDisposable>();
                         try {{ return PlanFuseCore({arguments}); }}
                         finally {{ foreach (var owned in native) owned.Dispose(); }} }}", plan.Body);
        AssertCode($"{{ return new FuseRun({arguments}).Run(); }}", core.Body);

        // Bind construction and entry-point references across the outer class, including qualified and target-typed new.
        var compilation = FuserCompilation.Value;
        var coreSymbol = compilation.GetSemanticModel(core.SyntaxTree).GetDeclaredSymbol(core);
        var run = Assert.Single(Methods(), method => method.Identifier.ValueText == "Run");
        var runSymbol = compilation.GetSemanticModel(run.SyntaxTree).GetDeclaredSymbol(run);
        var coreReferences = new List<SimpleNameSyntax>();
        var runReferences = new List<SimpleNameSyntax>();
        var constructions = new List<BaseObjectCreationExpressionSyntax>();
        foreach (var part in parts)
        {
            var model = compilation.GetSemanticModel(part.SyntaxTree);
            foreach (var name in part.DescendantNodes().OfType<SimpleNameSyntax>())
            {
                if (name.Identifier.ValueText == "PlanFuseCore" && SymbolEqualityComparer.Default.Equals(model.GetSymbolInfo(name).Symbol, coreSymbol))
                    coreReferences.Add(name);
                if (name.Identifier.ValueText == "Run" && SymbolEqualityComparer.Default.Equals(model.GetSymbolInfo(name).Symbol, runSymbol))
                    runReferences.Add(name);
            }
            constructions.AddRange(part.DescendantNodes().OfType<BaseObjectCreationExpressionSyntax>()
                .Where(creation => SymbolEqualityComparer.Default.Equals(model.GetTypeInfo(creation).Type, runSymbol.ContainingType)));
        }
        Assert.Same(plan, Assert.Single(coreReferences).FirstAncestorOrSelf<MethodDeclarationSyntax>());
        Assert.Same(core, Assert.Single(runReferences).FirstAncestorOrSelf<MethodDeclarationSyntax>());
        Assert.Same(core, Assert.Single(constructions).FirstAncestorOrSelf<MethodDeclarationSyntax>());

        // the constructor takes the same ten, of the same types, and does nothing but keep each in the field of its name
        var constructor = Assert.Single(FuseRunMembers().OfType<ConstructorDeclarationSyntax>());
        Assert.Null(constructor.Initializer);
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
        var graph = FuseRunCalls.Value;
        var referencedOutsideRun = graph.Where(entry => entry.Key.MethodKind != MethodKind.Ordinary || entry.Key.Name != "Run")
            .SelectMany(entry => entry.Value.Where(target => target.MethodKind == MethodKind.Ordinary && Stages.Contains(target.Name))
                .Select(target => $"{entry.Key.Name} references {target.Name}"));
        Assert.Empty(referencedOutsideRun);
    }

    [Fact]
    public void Every_helper_and_stage_is_reachable_from_Run()
    {
        var graph = FuseRunCalls.Value;
        var pending = new Stack<IMethodSymbol>();
        var reached = new HashSet<IMethodSymbol>(SymbolEqualityComparer.Default);
        pending.Push(Assert.Single(graph.Keys, method => method.MethodKind == MethodKind.Ordinary && method.Name == "Run"));
        while (pending.Count != 0)
        {
            var method = pending.Pop();
            if (!reached.Add(method)) continue;
            foreach (var target in graph[method]) pending.Push(target);
        }
        Assert.Empty(graph.Keys.Where(method => method.MethodKind == MethodKind.Ordinary && !reached.Contains(method))
            .Select(method => method.ToDisplayString()));
    }

    static readonly Lazy<Dictionary<IMethodSymbol, HashSet<IMethodSymbol>>> FuseRunCalls =
        new Lazy<Dictionary<IMethodSymbol, HashSet<IMethodSymbol>>>(ReadFuseRunCalls);

    static Dictionary<IMethodSymbol, HashSet<IMethodSymbol>> ReadFuseRunCalls()
    {
        var compilation = FuserCompilation.Value;
        var edges = new Dictionary<IMethodSymbol, HashSet<IMethodSymbol>>(SymbolEqualityComparer.Default);
        foreach (var part in FuseRunParts(EditorSources.Value))
        {
            var model = compilation.GetSemanticModel(part.SyntaxTree);
            Assert.Empty(model.GetDiagnostics(part.Span).Where(diagnostic => diagnostic.Severity == DiagnosticSeverity.Error));
            foreach (var method in part.Members.OfType<MethodDeclarationSyntax>())
            {
                var symbol = model.GetDeclaredSymbol(method);
                var body = model.GetOperation(method);
                Assert.NotNull(body);
                edges.Add(symbol, new HashSet<IMethodSymbol>(SymbolEqualityComparer.Default));
                CollectCalls(body, symbol, edges);
            }
        }
        return edges;
    }

    static void CollectCalls(IOperation operation, IMethodSymbol caller, Dictionary<IMethodSymbol, HashSet<IMethodSymbol>> edges)
    {
        if (operation is INameOfOperation) return;
        // A local function's references are reached only through a reference to that local function.
        if (operation is ILocalFunctionOperation local)
        {
            caller = local.Symbol;
            edges.Add(caller, new HashSet<IMethodSymbol>(SymbolEqualityComparer.Default));
        }
        var target = operation switch
        {
            IInvocationOperation invocation => invocation.TargetMethod,
            IMethodReferenceOperation reference => reference.Method,
            _ => null
        };
        if (target != null && SymbolEqualityComparer.Default.Equals(caller.ContainingType, target.ContainingType))
            edges[caller].Add(target.OriginalDefinition);
        foreach (var child in operation.ChildOperations) CollectCalls(child, caller, edges);
    }

    [Fact]
    public void No_method_of_the_fuse_run_shadows_a_field()
    {
        var members = FuseRunMembers();
        var fields = new HashSet<string>(members.OfType<FieldDeclarationSyntax>().SelectMany(field => field.Declaration.Variables).Select(variable => variable.Identifier.ValueText));
        foreach (string argument in Arguments) Assert.Contains(argument, fields);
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
}
