using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Xunit;

// WHAT AN EDITOR WINDOW DRAWS, AS A LIST (2026-12-31). A window writes no file a test could compare, so this reads its
// source as C# syntax and writes OnGUI down as an outline, one line a statement, in the order it runs:
//     cur.turnRate = Slider(«Turn ease — rate (deg/s)», cur.turnRate, 0f, 720f)
// with the conditions, disabled groups and rows it stands in as indentation, and under a button what a click does.
// A call to a method of the window that draws is followed: its lines are in the call's place, so the list is the same
// whether the window is one method or many. So are the methods named in `clicks` (they draw nothing). Where a cut would
// change what happens and not the lines, the reader refuses: a method that sets a parameter only it sees, or that takes a
// field of the window under its own name (a copy, which stays as it was when a click changes the field).
// A function inside a method is listed where it stands, line by line; the methods named in `helpers` (they decide what is
// drawn and draw nothing; a property as well) the same way, after the drawing. `OnlyNamed` says which of the window's own
// methods the list names without showing what is in them.
// A text with values in it begins with $. Last come the window's own constants the lines name (choices of a popup,
// limits, captions), each with its value.
// Left out: tooltips, widths and heights, comments, the type of a local, and of a text all but its first 48 characters and
// the values in it; of a text joined from pieces the first piece, $… for a later one with values in it, and what is no text. A local is
// shown by its name: renaming one changes a line. Anything else of the window's own is one line with its call.
// It reads syntax, not meaning: `using X = EditorGUILayout;`, or a control drawn by another class, is not seen as a control.
sealed class WindowOutline
{
    readonly ClassDeclarationSyntax window;
    readonly HashSet<string> followed;
    readonly Dictionary<string, string> until;
    readonly string[] helpers;
    readonly List<string> lines = new List<string>();
    readonly Stack<string> inside = new Stack<string>();
    bool sparse;   // below `until`: only the statements that draw or leave

    /// <summary>The window's methods that draw a control, themselves or through one another (OnGUI among them).</summary>
    public HashSet<string> Drawing { get; }

    /// <param name="clicks">methods that hold what one click does, cut out of the drawing</param>
    /// <param name="until">per method, the beginning of the statement after which its lines are no longer listed</param>
    /// <param name="helpers">methods that decide what is drawn and draw nothing, listed after the drawing</param>
    public WindowOutline(ClassDeclarationSyntax window, IEnumerable<string> clicks = null, Dictionary<string, string> until = null, IEnumerable<string> helpers = null)
    {
        this.window = window;
        this.helpers = (helpers ?? Enumerable.Empty<string>()).ToArray();
        this.until = until ?? new Dictionary<string, string>();
        var methods = window.Members.OfType<MethodDeclarationSyntax>().ToArray();
        Drawing = new HashSet<string>(methods.Where(method => method.DescendantNodes().Any(IsControl)).Select(method => method.Identifier.ValueText));
        for (int before = 0; before < Drawing.Count;)
        {
            before = Drawing.Count;
            Drawing.UnionWith(methods.Where(method => method.DescendantNodes().Any(node => Called(node, Drawing))).Select(method => method.Identifier.ValueText).ToArray());
        }
        followed = new HashSet<string>(Drawing.Concat(clicks ?? Enumerable.Empty<string>()));
    }

    static bool Called(SyntaxNode node, HashSet<string> names) =>
        node is InvocationExpressionSyntax call && call.Expression is IdentifierNameSyntax word && names.Contains(word.Identifier.ValueText);

    public static string EditorFile(string fileName)
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir != null && !File.Exists(Path.Combine(dir.FullName, "editor", fileName))) dir = dir.Parent;
        Assert.True(dir != null, "could not find editor/" + fileName + " above the test assembly");
        return Path.Combine(dir.FullName, "editor", fileName);
    }

    public static ClassDeclarationSyntax Read(string fileName, string className) => Parse(File.ReadAllText(EditorFile(fileName)), className, EditorFile(fileName));

    public static ClassDeclarationSyntax Parse(string source, string className, string path = "")
    {
        var tree = CSharpSyntaxTree.ParseText(source, new CSharpParseOptions(LanguageVersion.CSharp9, preprocessorSymbols: new[] { "UNITY_EDITOR" }), path);
        Assert.Empty(tree.GetDiagnostics().Where(diagnostic => diagnostic.Severity == DiagnosticSeverity.Error));
        return Assert.Single(tree.GetRoot().DescendantNodes().OfType<ClassDeclarationSyntax>(), declaration => declaration.Identifier.ValueText == className);
    }

    public MethodDeclarationSyntax Method(string name)
    {
        var named = window.Members.OfType<MethodDeclarationSyntax>().Where(method => method.Identifier.ValueText == name).ToArray();
        Assert.True(named.Length == 1, "the window declares " + named.Length + " methods named " + name + ", not one" + (named.Length == 0 ? ": if it was renamed, change its name in the test too (`Clicks` or `Helpers`)" : ""));
        return named[0];
    }

    // a property that is one expression (`bool Cutting => part != null;`)
    PropertyDeclarationSyntax Property(string name) => window.Members.OfType<PropertyDeclarationSyntax>().SingleOrDefault(property => property.Identifier.ValueText == name && property.ExpressionBody != null);

    /// <summary>A method or a property of the window, by its name.</summary>
    public MemberDeclarationSyntax Member(string name) => (MemberDeclarationSyntax)Property(name) ?? Method(name);

    /// <summary>The window's own methods and properties that the list names and shows nothing of.</summary>
    public string[] OnlyNamed()
    {
        var own = new HashSet<string>(window.Members.Select(member => member is MethodDeclarationSyntax method ? method.Identifier.ValueText : member is PropertyDeclarationSyntax property ? property.Identifier.ValueText : "").Where(name => name != ""));
        var listed = new HashSet<string>(followed.Concat(helpers));
        return listed.SelectMany(name => Member(name).DescendantNodes()).OfType<SimpleNameSyntax>()
            .Where(word => !(word.Parent is MemberAccessExpressionSyntax of && of.Name == word && !(of.Expression is ThisExpressionSyntax)) && !(word.Parent is NameColonSyntax) && !(word.Parent is QualifiedNameSyntax))
            .Select(word => word.Identifier.ValueText).Where(name => own.Contains(name) && !listed.Contains(name)).Distinct().OrderBy(name => name, StringComparer.Ordinal).ToArray();
    }

    public string[] Of(string method)
    {
        lines.Clear();
        Follow(method, 0);
        foreach (string helper in helpers)
        {
            if (Property(helper) is PropertyDeclarationSyntax value) { Line(0, "value " + helper); inside.Push(helper); Expression(value.ExpressionBody.Expression, 1); inside.Pop(); continue; }
            var one = Method(helper);
            Function(helper, one.ParameterList, one.Body, one.ExpressionBody, 0);
        }
        // a constant can name another one: once more until nothing is added. A word in a caption names nothing.
        var constants = window.Members.OfType<FieldDeclarationSyntax>().Where(field => field.Modifiers.Any(SyntaxKind.ConstKeyword) || field.Modifiers.Any(SyntaxKind.StaticKeyword) && field.Modifiers.Any(SyntaxKind.ReadOnlyKeyword))
            .SelectMany(field => field.Declaration.Variables).Where(one => one.Initializer != null).ToList();
        for (int before = -1; before != constants.Count;)
        {
            before = constants.Count;
            foreach (var one in constants.ToArray())
            {
                var named = new Regex(@"(?:(?<![\w.])|\b" + window.Identifier.ValueText + @"\.)" + one.Identifier.ValueText + @"\b");
                if (!lines.Any(line => named.IsMatch(WithoutWords(line)))) continue;
                Line(0, "constant " + one.Identifier.ValueText + " = " + Say(one.Initializer.Value));
                constants.Remove(one);
            }
        }
        return lines.ToArray();
    }

    static string WithoutWords(string line) =>
        Regex.Replace(line, "(\\$?)«([^»]*)»", words => words.Groups[1].Value == "" ? "" : string.Join(" ", Regex.Matches(words.Groups[2].Value, @"\{[^}]*").Cast<Match>().Select(value => value.Value)));

    // ---- what is a control ----

    static readonly Regex imgui = new Regex(@"^(?:UnityEditor\.|UnityEngine\.)?(?:EditorGUILayout|GUILayout|EditorGUI|GUI|GUILayoutUtility)\.(\w+)$");
    static readonly Regex option = new Regex(@"^(?:UnityEngine\.)?GUILayout\.(Width|Height|MinWidth|MinHeight|MaxWidth|MaxHeight|ExpandWidth|ExpandHeight)$");

    /// <summary>A call into IMGUI that draws, or takes room (not a size option, the last rectangle or the keyboard focus).</summary>
    public static bool IsControl(SyntaxNode node) =>
        node is InvocationExpressionSyntax call && imgui.Match(Text(call.Expression)) is Match match && match.Success
        && !option.IsMatch(Text(call.Expression)) && match.Groups[1].Value != "FocusControl" && match.Groups[1].Value != "FocusTextInControl" && match.Groups[1].Value != "GetLastRect";

    // ---- text ----

    /// <summary>The code as written, without its comments and with one way of spacing.</summary>
    public static string Text(SyntaxNode node)
    {
        var bare = node.ReplaceTrivia(node.DescendantTrivia().Where(trivia => !trivia.IsKind(SyntaxKind.WhitespaceTrivia) && !trivia.IsKind(SyntaxKind.EndOfLineTrivia)), (was, now) => SyntaxFactory.ElasticMarker);
        return Regex.Replace(bare.WithoutTrivia().NormalizeWhitespace().ToString(), @"\s+", " ");
    }

    // The code as the list shows it: a GUIContent is its caption, a text its first words, a size option nothing.
    sealed class Shown : CSharpSyntaxRewriter
    {
        // `values`: where in the text each value begins, and its code. One that the cut falls in or before is added after it
        static ExpressionSyntax Words(string words, string mark = "", IEnumerable<string> values = null)
        {
            words = Regex.Replace(words, @"\s+", " ").Trim();
            string first = words.Length <= 48 ? words : words.Substring(0, 48).TrimEnd() + "…";
            return SyntaxFactory.IdentifierName(mark + "«" + first + string.Concat((values ?? new string[0]).Select(value => Regex.Replace(value, @"\s+", " ")).Where(value => !first.Contains(value)).Select(value => " " + value)) + "»");
        }

        static bool IsWords(ExpressionSyntax expression) => expression is InterpolatedStringExpressionSyntax || expression.IsKind(SyntaxKind.StringLiteralExpression);

        public override SyntaxNode VisitLiteralExpression(LiteralExpressionSyntax node) => IsWords(node) ? Words(node.Token.ValueText) : node;
        public override SyntaxNode VisitInterpolatedStringExpression(InterpolatedStringExpressionSyntax node) => Words(node.Contents.ToString(), "$", node.Contents.OfType<InterpolationSyntax>().Select(value => value.ToString()));

        public override SyntaxNode VisitObjectCreationExpression(ObjectCreationExpressionSyntax node) =>
            Text(node.Type) == "GUIContent" && node.ArgumentList?.Arguments.Count > 0 ? Visit(node.ArgumentList.Arguments[0].Expression) : base.VisitObjectCreationExpression(node);

        public override SyntaxNode VisitArgumentList(ArgumentListSyntax node) =>
            base.VisitArgumentList(node.WithArguments(SyntaxFactory.SeparatedList(node.Arguments.Where(argument => !(argument.Expression is InvocationExpressionSyntax call && option.IsMatch(Text(call.Expression)))))));

        // a text put together from pieces: its first words, $… for a later piece with values in it, and every piece that is no text
        public override SyntaxNode VisitBinaryExpression(BinaryExpressionSyntax node)
        {
            var pieces = new List<ExpressionSyntax>();
            void Take(ExpressionSyntax piece)
            {
                if (piece is BinaryExpressionSyntax sum && sum.IsKind(SyntaxKind.AddExpression)) { Take(sum.Left); pieces.Add(sum.Right); }
                else pieces.Add(piece);
            }
            Take(node);
            if (!node.IsKind(SyntaxKind.AddExpression) || !pieces.Any(IsWords)) return base.VisitBinaryExpression(node);
            var kept = pieces.Where((piece, i) => i == 0 || !piece.IsKind(SyntaxKind.StringLiteralExpression)).Select((piece, i) => i > 0 && IsWords(piece) ? "$…" : Text(Visit(piece))).ToList();
            if (kept.Count < pieces.Count) kept.Add("…");
            return SyntaxFactory.IdentifierName(string.Join(" + ", kept));
        }
    }

    static string Say(SyntaxNode node) => Text(new Shown().Visit(node)).Replace("EditorGUILayout.", "").TrimEnd(';');

    // ---- the walk ----

    void Line(int depth, string text) => lines.Add((new string(' ', depth * 2) + text).TrimEnd());

    void Follow(string name, int depth)
    {
        Assert.False(inside.Contains(name), name + " draws itself again");
        inside.Push(name);
        var method = Method(name);
        if (method.ExpressionBody != null) Expression(method.ExpressionBody.Expression, depth);
        else
        {
            until.TryGetValue(name, out string end);
            bool ended = end == null, outer = sparse;
            sparse = false;
            foreach (var statement in method.Body.Statements)
            {
                depth = Next(statement, depth);
                if (end == null || !Text(statement).StartsWith(end, StringComparison.Ordinal)) continue;
                Line(depth, "(the rest of " + name + " is not listed, but for what draws or leaves in it:)");
                sparse = true;
                foreach (var later in method.Body.Statements.Where(later => later.SpanStart > statement.SpanStart)) Visit(later, depth + 1);
                ended = true;
                break;
            }
            Assert.True(ended, name + " has no statement that begins with `" + end + "`, after which it is not to be listed: if that statement was changed, change its text in the test that makes this list");
            sparse = outer;
        }
        inside.Pop();
    }

    // A function that is called by its name, from wherever: its own lines under its head.
    void Function(string name, ParameterListSyntax takes, BlockSyntax body, ArrowExpressionClauseSyntax arrow, int depth)
    {
        Line(depth, "function " + name + Text(takes));
        inside.Push(name);
        if (arrow != null) Expression(arrow.Expression, depth + 1); else Visit(body, depth + 1);
        inside.Pop();
    }

    // One statement of a block, and the depth of the next: what follows a `using var` stands inside it.
    int Next(StatementSyntax statement, int depth)
    {
        Visit(statement, depth);
        return statement is LocalDeclarationStatementSyntax local && local.UsingKeyword.IsKind(SyntaxKind.UsingKeyword) ? depth + 1 : depth;
    }

    // Draws, or leaves the method or the pass (a `return` in a lambda leaves only the lambda).
    bool DrawsOrLeaves(SyntaxNode statement) =>
        statement.DescendantNodesAndSelf().Any(node => IsControl(node) || Called(node, followed))
        || statement.DescendantNodesAndSelf(node => !(node is AnonymousFunctionExpressionSyntax || node is LocalFunctionStatementSyntax)).Any(node => node is ReturnStatementSyntax || node is ThrowStatementSyntax
            || node is InvocationExpressionSyntax leaves && Text(leaves.Expression).EndsWith("ExitGUI", StringComparison.Ordinal));

    // `void Row(int sel) { ... sel = 0; }`: the lines are those of the one method it was cut from, but the caller's `sel`
    // keeps its old value.
    static void SetsNoParameterOfItsOwn(MethodDeclarationSyntax method)
    {
        foreach (var own in method.ParameterList.Parameters.Where(parameter => !parameter.Modifiers.Any(SyntaxKind.RefKeyword) && !parameter.Modifiers.Any(SyntaxKind.OutKeyword)).Select(parameter => parameter.Identifier.ValueText))
        {
            bool Is(SyntaxNode node) => node is IdentifierNameSyntax word && word.Identifier.ValueText == own;
            Assert.False(method.DescendantNodes().Any(node => node is AssignmentExpressionSyntax set && set.Left.DescendantNodesAndSelf().Any(left => Is(left) && !(left.Parent is MemberAccessExpressionSyntax || left.Parent is BracketedArgumentListSyntax || left.Parent is ElementAccessExpressionSyntax))
                    || node is PrefixUnaryExpressionSyntax before && (before.IsKind(SyntaxKind.PreIncrementExpression) || before.IsKind(SyntaxKind.PreDecrementExpression)) && Is(before.Operand)
                    || node is PostfixUnaryExpressionSyntax after && (after.IsKind(SyntaxKind.PostIncrementExpression) || after.IsKind(SyntaxKind.PostDecrementExpression)) && Is(after.Operand)
                    || node is ArgumentSyntax given && !given.RefKindKeyword.IsKind(SyntaxKind.None) && !given.RefKindKeyword.IsKind(SyntaxKind.InKeyword) && Is(given.Expression)),
                method.Identifier.ValueText + " sets its parameter `" + own + "`, and its caller does not see that: hand it over as `ref`, or use a local of its own");
        }
    }

    // `void Panel(int count)` called as `Panel(count)` with the window's own `count`, a field or a property: the lines are
    // the same, and a click in Panel that changes it leaves the copy as it was.
    void TakesNoFieldUnderItsName(MethodDeclarationSyntax method)
    {
        var fields = window.Members.OfType<FieldDeclarationSyntax>().SelectMany(field => field.Declaration.Variables).Select(field => field.Identifier.ValueText)
            .Concat(window.Members.OfType<PropertyDeclarationSyntax>().Select(property => property.Identifier.ValueText));
        string both = method.ParameterList.Parameters.Select(parameter => parameter.Identifier.ValueText).Intersect(fields).FirstOrDefault();
        Assert.True(both == null, method.Identifier.ValueText + " takes `" + both + "`, which is also a field or a property of the window: it would read a copy. Read the window's own, or give the parameter a name of its own");
    }

    // A call to a followed method, shown by its lines; what it is handed under another name than its own is said first.
    bool Followed(ExpressionSyntax expression, int depth)
    {
        if (!Called(expression, followed)) return false;
        var call = (InvocationExpressionSyntax)expression;
        string name = ((IdentifierNameSyntax)call.Expression).Identifier.ValueText;
        var parameters = Method(name).ParameterList.Parameters;
        SetsNoParameterOfItsOwn(Method(name));
        TakesNoFieldUnderItsName(Method(name));
        var given = call.ArgumentList.Arguments.Select((argument, i) => (takes: argument.NameColon?.Name.Identifier.ValueText ?? (i < parameters.Count ? parameters[i].Identifier.ValueText : "?"), given: Say(argument.WithNameColon(null)))).ToArray();
        var handed = given.Where(one => one.takes != one.given).Select(one => one.takes + " = " + one.given)
            .Concat(parameters.Where(parameter => parameter.Default != null && given.All(one => one.takes != parameter.Identifier.ValueText)).Select(parameter => parameter.Identifier.ValueText + " = " + Say(parameter.Default.Value) + " by default")).ToArray();
        if (handed.Length > 0) Line(depth, "with " + string.Join(", ", handed));
        Follow(name, depth);
        return true;
    }

    void Expression(ExpressionSyntax expression, int depth) { if (!Followed(expression, depth)) Line(depth, Say(expression)); }

    void Visit(StatementSyntax statement, int depth)
    {
        void Inside(string head, SyntaxNode body) { Line(depth, head); if (body is StatementSyntax one) Visit(one, depth + 1); }
        if (sparse && !DrawsOrLeaves(statement)) return;
        switch (statement)
        {
            case BlockSyntax block: foreach (var one in block.Statements) depth = Next(one, depth); return;
            case EmptyStatementSyntax _: return;
            case ExpressionStatementSyntax expression: Expression(expression.Expression, depth); return;
            case LocalDeclarationStatementSyntax local:
                foreach (var variable in local.Declaration.Variables) Line(depth, (local.UsingKeyword.IsKind(SyntaxKind.UsingKeyword) ? "using " : "let ") + variable.Identifier.ValueText + (variable.Initializer == null ? "" : " = " + Say(variable.Initializer.Value)));
                return;
            case IfStatementSyntax choice:
                if (!Followed(choice.Condition, depth)) Line(depth, choice.Condition.DescendantNodesAndSelf().Any(IsControl) ? Say(choice.Condition) : "if " + Say(choice.Condition));
                bool outer = sparse;
                if (choice.Condition.DescendantNodesAndSelf().Any(node => IsControl(node) || Called(node, followed))) sparse = false;   // what a click does, whole
                Visit(choice.Statement, depth + 1);
                sparse = outer;
                if (choice.Else != null) Inside("else", choice.Else.Statement);
                return;
            case LocalFunctionStatementSyntax function: Function(function.Identifier.ValueText, function.ParameterList, function.Body, function.ExpressionBody, depth); return;
            case UsingStatementSyntax scope:
                string made = scope.Expression != null ? Say(scope.Expression) : string.Join(", ", scope.Declaration.Variables.Select(Say));
                Inside(made == "new HorizontalScope()" ? "row" : Regex.Replace("using " + made, @"^using new EditorGUI\.DisabledScope\((.*)\)$", "greyed when $1"), scope.Statement);
                return;
            case ForEachStatementSyntax loop: Inside("for each " + loop.Identifier.ValueText + " in " + Say(loop.Expression), loop.Statement); return;
            case ForStatementSyntax loop: Inside("for " + Say(loop.WithStatement(SyntaxFactory.EmptyStatement())).Substring(4), loop.Statement); return;
            case WhileStatementSyntax loop: Inside("while " + Say(loop.Condition), loop.Statement); return;
            case DoStatementSyntax loop: Inside("do, while " + Say(loop.Condition), loop.Statement); return;
            case SwitchStatementSyntax choice:
                Line(depth, "switch " + Say(choice.Expression));
                foreach (var section in choice.Sections)
                {
                    foreach (var label in section.Labels) Line(depth + 1, Say(label).TrimEnd(':'));
                    int at = depth + 2;
                    foreach (var one in section.Statements) at = Next(one, at);
                }
                return;
            case TryStatementSyntax attempt:
                Inside("try", attempt.Block);
                foreach (var caught in attempt.Catches) Inside("catch " + (caught.Declaration == null ? "" : Text(caught.Declaration.Type)) + (caught.Filter == null ? "" : " when " + Say(caught.Filter.FilterExpression)), caught.Block);
                if (attempt.Finally != null) Inside("finally", attempt.Finally.Block);
                return;
        }
        Assert.False(statement.DescendantNodes().Any(node => Called(node, followed) && node.Parent is ExpressionStatementSyntax),
            "the list does not look into a " + statement.Kind() + ", and a method that draws is called in one at line " + (statement.GetLocation().GetLineSpan().StartLinePosition.Line + 1) + ": teach WindowOutline.Visit that statement");
        if (statement is ReturnStatementSyntax) Line(depth, Say(statement) + " (from " + inside.Peek() + ")");   // what it skips depends on the method it stands in
        else Line(depth, Say(statement));   // a break, a throw
    }
}
