using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Xunit;

// THE DEPLOY CONVERSION, STEP BY STEP (2027-01-01). BlenderDeploy.Decide was one method of 1,370 lines until that date; it
// is three classes of steps now: Conversion, RecoilTail (5d) and RoleClips (7c). What a conversion IS stays held to
// Blender by tools/deploy_drill.sh and by BlenderDeployTests. These hold what the split made possible and the compiler
// does not see: a step that is not started, or out of turn; a refusal nobody listens to (`StripParts();` for
// `if (!StripParts()) return;` builds, and the conversion goes on with a file it refused); a local with a field's name, so
// that the step sets the local; and a field read by a step before the one that sets it, which was a compiler error while
// it was a local. They read syntax, not meaning: the order of the statements INSIDE a step is not held, nor that the right
// value goes into the right field, nor that a list one step makes is filled before another reads it.
//
// TO CHANGE A STEP. A line inside it: nothing to do here. A new step: call it from the class's list and add it to Steps
// below. A step that can refuse the file answers bool, and its caller stops on false. One that can meet what the port leaves
// to Blender by throwing NotPortedException is started through Ported(...) and named in the list of those below.
public class BlenderDeployStepsTests
{
    // the class, the method that lists its steps, and the steps in the order the script takes them: a later one reads what
    // an earlier one set, and the scene is left on the frame the last one put it on
    static readonly (string type, string list, string[] steps)[] Steps =
    {
        ("Conversion", "Steps", new[]
        {
            "ImportSource", "ReadRecoilSwitch", "BuildScene", "StripParts", "SetFrameRange", "NormalizeUnits", "CollectParts",
            "CullDegenerateParts", "RideCoMovers", "MergeNeighbours", "RequireParts", "BuildArmature", "AnchorRootMotion",
            "SampleBake", "KeepBakedKeys", "RebaseToBindFrame", "ReadFireSegments", "SnapshotFireWindow",
            "CheckRetarget", "RetargetBarrel", "ScaleLegs", "RunRecoil", "BindMeshes", "HandOver"
        }),
        ("RecoilTail", "Run", new[] { "ReadWindow", "ReadSourceMotion", "PickTube", "MeasureSlide", "ReadArcRadius", "PlacePivot", "AddArmBone", "KeyArc" }),
        ("RoleClips", "Run", new[] { "ReadRequest", "SnapshotPoses", "UnfoldAndFold", "Folded", "MakeRole", "Recoil", "Close" }),
    };

    public static IEnumerable<object[]> Types() => Steps.Select(step => new object[] { step.type });

    static readonly Lazy<SyntaxNode> root = new Lazy<SyntaxNode>(() =>
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir != null && !File.Exists(Path.Combine(dir.FullName, "editor", "BlenderDeploy.cs"))) dir = dir.Parent;
        Assert.True(dir != null, "could not find editor/BlenderDeploy.cs above the test assembly");
        var tree = CSharpSyntaxTree.ParseText(File.ReadAllText(Path.Combine(dir.FullName, "editor", "BlenderDeploy.cs")), new CSharpParseOptions(LanguageVersion.CSharp9));
        Assert.Empty(tree.GetDiagnostics().Where(diagnostic => diagnostic.Severity == DiagnosticSeverity.Error));
        return tree.GetRoot();
    });

    static ClassDeclarationSyntax Type(string name) =>
        Assert.Single(root.Value.DescendantNodes().OfType<ClassDeclarationSyntax>(), declaration => declaration.Identifier.ValueText == name);
    static Dictionary<string, MethodDeclarationSyntax> Methods(string type) =>
        Type(type).Members.OfType<MethodDeclarationSyntax>().ToDictionary(method => method.Identifier.ValueText);   // an overload fails here
    static (string list, string[] steps) Of(string type) { var step = Steps.Single(s => s.type == type); return (step.list, step.steps); }
    static int Line(SyntaxNode node) => node.GetLocation().GetLineSpan().StartLinePosition.Line + 1;
    static string Code(SyntaxNode node) => string.Join(" ", node.DescendantTokens().Select(token => token.Text));

    // the class's own members a piece of code names: `x.Keys` is another object's, `this.Keys` its own
    static IEnumerable<IdentifierNameSyntax> Own(SyntaxNode code) => code.DescendantNodesAndSelf().OfType<IdentifierNameSyntax>()
        .Where(name => !(name.Parent is MemberAccessExpressionSyntax access && access.Name == name && !(access.Expression is ThisExpressionSyntax))
            && !(name.Parent is MemberBindingExpressionSyntax) && !(name.Parent is NameColonSyntax) && !(name.Parent is NameEqualsSyntax)
            && !(name.Parent is AssignmentExpressionSyntax set && set.Left == name && set.Parent is InitializerExpressionSyntax));

    [Fact]
    public void Decide_makes_one_conversion_and_runs_it()
    {
        var decide = Assert.Single(Type("BlenderDeploy").Members.OfType<MethodDeclarationSyntax>(),
            method => method.Identifier.ValueText == "Decide" && method.ParameterList.Parameters.Count == 5);
        Assert.Equal("new Conversion ( m , args , names , bake , maxFrames ) . Run ( )", Code(decide.ExpressionBody.Expression));
        foreach (string type in new[] { "Conversion", "RecoilTail", "RoleClips" })
            Assert.Single(root.Value.DescendantNodes().OfType<ObjectCreationExpressionSyntax>(), made => made.Type.ToString() == type);
    }

    [Theory, MemberData(nameof(Types))]
    public void The_steps_are_started_in_the_scripts_order_and_each_once(string type)
    {
        var (list, steps) = Of(type);
        var methods = Methods(type);
        Assert.Equal(steps, Own(methods[list].Body).Select(name => name.Identifier.ValueText).Where(name => methods.ContainsKey(name) && name != "Ported"));
        // and from nowhere else (MakeRole is a step and what the other role steps are made with)
        var elsewhere = methods.Values.Where(method => method.Identifier.ValueText != list)
            .SelectMany(method => Own(method)).Where(name => name.Identifier.ValueText != "MakeRole" && steps.Contains(name.Identifier.ValueText));
        Assert.Empty(elsewhere.Select(name => $"{name} at line {Line(name)}"));
        // every other method is used
        var named = new HashSet<string>(root.Value.DescendantNodes().OfType<IdentifierNameSyntax>().Select(name => name.Identifier.ValueText));
        Assert.Empty(methods.Keys.Where(name => !named.Contains(name)));
    }

    // A step answers false where the one method returned. C# lets a caller drop the answer.
    [Theory, MemberData(nameof(Types))]
    public void No_answer_of_a_step_is_dropped(string type)
    {
        var methods = Methods(type);
        var dropped = Type(type).DescendantNodes().OfType<ExpressionStatementSyntax>()
            .Select(statement => statement.Expression as InvocationExpressionSyntax)
            .Where(call => call?.Expression is IdentifierNameSyntax name && methods.TryGetValue(name.Identifier.ValueText, out var method) && method.ReturnType.ToString() == "bool");
        Assert.Empty(dropped.Select(call => $"{call} at line {Line(call)}"));
    }

    [Fact]
    public void The_conversion_stops_at_the_first_step_that_refuses()
    {
        var methods = Methods("Conversion");
        var ends = new List<string>(); string before = null;
        foreach (var statement in methods["Steps"].Body.Statements)
        {
            if (statement is ExpressionStatementSyntax plain) { before = Code(plain); continue; }   // a step that cannot refuse: the test above
            var guard = Assert.IsType<IfStatementSyntax>(statement);
            Assert.Null(guard.Else);
            Assert.Equal("return ;", Code(guard.Statement));
            string condition = Code(guard.Condition);
            bool stops = methods.Any(method => method.Value.ReturnType.ToString() == "bool" && (condition == $"! {method.Key} ( )" || condition == $"! Ported ( {method.Key} )"));
            if (!stops) ends.Add(before + ", " + condition);
            before = Own(guard.Condition).Last().Identifier.ValueText;
        }
        // where no bake is asked for the decisions are the answer, before a frame of it is sampled; a recoil without a tube is
        // the script's own exit, before the bind (each with the step it follows)
        Assert.Equal(new[] { "AnchorRootMotion, ! bake", "RunRecoil, ! r . ExitAtRecoil && ! Ported ( BindMeshes )" }, ends);
        // only these steps are caught: a NotPortedException anywhere else in Decide is a fault and leaves it
        Assert.Equal(new[] { "CheckRetarget", "RetargetBarrel", "ScaleLegs", "BindMeshes", "new RecoilTail(this).Run" },
            Type("Conversion").DescendantNodes().OfType<InvocationExpressionSyntax>().Where(call => call.Expression.ToString() == "Ported")
                .Select(call => call.ArgumentList.Arguments.Single().ToString()));
    }

    static IEnumerable<VariableDeclaratorSyntax> Fields(string type) => Type(type).Members.OfType<FieldDeclarationSyntax>().SelectMany(field => field.Declaration.Variables);

    [Theory, MemberData(nameof(Types))]
    public void No_method_hides_a_field_behind_a_local(string type)
    {
        var fields = new HashSet<string>(Fields(type).Select(field => field.Identifier.ValueText));
        Assert.NotEmpty(fields);
        // (the constructor's parameters carry the fields' names on purpose; a static method sees no field)
        var hiding = Type(type).Members.OfType<MethodDeclarationSyntax>().Where(method => !method.Modifiers.Any(SyntaxKind.StaticKeyword))
            .SelectMany(method => method.DescendantNodes()).Select(DeclaredName).Where(name => fields.Contains(name.ValueText));
        Assert.Empty(hiding.Select(name => $"{name.ValueText} at line {name.GetLocation().GetLineSpan().StartLinePosition.Line + 1}"));
    }

    static SyntaxToken DeclaredName(SyntaxNode node) => node switch
    {
        VariableDeclaratorSyntax variable => variable.Identifier,
        SingleVariableDesignationSyntax variable => variable.Identifier,
        ParameterSyntax parameter => parameter.Identifier,
        ForEachStatementSyntax loop => loop.Identifier,
        CatchDeclarationSyntax exception => exception.Identifier,
        LocalFunctionStatementSyntax function => function.Identifier,
        _ => default
    };

    // The first step that names a field - itself, or through a method it calls - is one that sets it: a step moved up in the
    // list would read null, or 0.
    [Theory, MemberData(nameof(Types))]
    public void A_field_is_set_by_the_first_step_that_names_it(string type)
    {
        var (_, steps) = Of(type);
        var methods = Methods(type);
        var made = new HashSet<string>(Fields(type).Where(field => field.Initializer != null).Select(field => field.Identifier.ValueText));
        foreach (var name in Type(type).Members.OfType<ConstructorDeclarationSyntax>().SelectMany(c => c.DescendantNodes().OfType<AssignmentExpressionSyntax>()).Select(SetName)) made.Add(name);
        // set where it is used and told apart by null, in KeyTheta: the turn keyed last
        if (type == "RecoilTail") made.Add("prevQ");
        var early = new List<string>();
        foreach (string field in Fields(type).Select(f => f.Identifier.ValueText).Where(f => !made.Contains(f)))
        {
            string first = steps.FirstOrDefault(step => Reached(methods, step).Any(method => !methods[method].Modifiers.Any(SyntaxKind.StaticKeyword) && Own(methods[method]).Any(name => name.Identifier.ValueText == field)));
            if (first == null) { early.Add(field + ": no step names it"); continue; }
            bool sets = Reached(methods, first).Where(method => !methods[method].Modifiers.Any(SyntaxKind.StaticKeyword)).SelectMany(method => methods[method].DescendantNodes()).Any(node => node is AssignmentExpressionSyntax set && SetName(set) == field
                || node is ArgumentSyntax argument && argument.RefOrOutKeyword.IsKind(SyntaxKind.OutKeyword) && argument.Expression.ToString() == field);
            if (!sets) early.Add($"{field}: named first in {first}, which does not set it");
        }
        Assert.Empty(early);
    }

    static string SetName(AssignmentExpressionSyntax set) => !set.IsKind(SyntaxKind.SimpleAssignmentExpression) ? "" : set.Left is IdentifierNameSyntax name ? name.Identifier.ValueText
        : set.Left is MemberAccessExpressionSyntax access && access.Expression is ThisExpressionSyntax ? access.Name.Identifier.ValueText : "";

    static HashSet<string> Reached(Dictionary<string, MethodDeclarationSyntax> methods, string from)
    {
        var reached = new HashSet<string> { from }; var queue = new Queue<string>(reached);
        while (queue.Count > 0)
            foreach (string next in Own(methods[queue.Dequeue()]).Select(name => name.Identifier.ValueText).Where(methods.ContainsKey))
                if (reached.Add(next)) queue.Enqueue(next);
        return reached;
    }
}
