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
// A call to a method of the window that draws is followed wherever it stands: its lines are in the call's place, so the
// list is the same whether the window is one method or many. So are the methods named in `clicks` (they draw nothing).
// Last come the window's own constants the lines name (choices of a popup, limits, captions), each with its value.
// Left out: tooltips, widths and heights, comments, the type of a local, and of a text all but its first 48 characters;
// of a text joined from pieces the first piece and what is no text. A local is shown by its name: renaming one changes a
// line. Anything else of the window's own is one line with its call.
// It reads syntax, not meaning: `using X = EditorGUILayout;`, or a control drawn by another class, is not seen as a control.
sealed class WindowOutline
{
    readonly ClassDeclarationSyntax window;
    readonly HashSet<string> followed;
    readonly Dictionary<string, string> until;
    readonly List<string> lines = new List<string>();
    readonly Stack<string> inside = new Stack<string>();

    /// <summary>The window's methods that draw a control, themselves or through one another (OnGUI among them).</summary>
    public HashSet<string> Drawing { get; }

    /// <param name="clicks">methods that hold what one click does, cut out of the drawing</param>
    /// <param name="until">per method, the beginning of the statement after which its lines are no longer listed</param>
    public WindowOutline(ClassDeclarationSyntax window, IEnumerable<string> clicks = null, Dictionary<string, string> until = null)
    {
        this.window = window;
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
        Assert.True(named.Length == 1, "the window declares " + named.Length + " methods named " + name + ", not one");
        return named[0];
    }

    public string[] Of(string method)
    {
        lines.Clear();
        Follow(method, 0);
        foreach (var field in window.Members.OfType<FieldDeclarationSyntax>().Where(field => field.Modifiers.Any(SyntaxKind.ConstKeyword) || field.Modifiers.Any(SyntaxKind.StaticKeyword) && field.Modifiers.Any(SyntaxKind.ReadOnlyKeyword)))
            foreach (var one in field.Declaration.Variables.Where(one => one.Initializer != null))
                if (lines.Any(line => Regex.IsMatch(line, @"(?<![\w.])" + one.Identifier.ValueText + @"\b"))) Line(0, "constant " + one.Identifier.ValueText + " = " + Say(one.Initializer.Value));
        return lines.ToArray();
    }

    // ---- what is a control ----

    static readonly Regex imgui = new Regex(@"^(?:UnityEditor\.|UnityEngine\.)?(?:EditorGUILayout|GUILayout|EditorGUI|GUI|GUILayoutUtility)\.(\w+)$");
    static readonly Regex option = new Regex(@"^(?:UnityEngine\.)?GUILayout\.(Width|Height|MinWidth|MinHeight|MaxWidth|MaxHeight|ExpandWidth|ExpandHeight)$");

    /// <summary>A call into IMGUI that draws, or takes room (not a size option, the last rectangle or the keyboard focus).</summary>
    public static bool IsControl(SyntaxNode node) =>
        node is InvocationExpressionSyntax call && imgui.Match(Text(call.Expression)) is Match match && match.Success
        && !option.IsMatch(Text(call.Expression)) && match.Groups[1].Value != "FocusControl" && match.Groups[1].Value != "GetLastRect";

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
        static ExpressionSyntax Words(string words)
        {
            words = Regex.Replace(words, @"\s+", " ").Trim();
            return SyntaxFactory.IdentifierName("«" + (words.Length <= 48 ? words : words.Substring(0, 48).TrimEnd() + "…") + "»");
        }

        static bool IsWords(ExpressionSyntax expression) => expression is InterpolatedStringExpressionSyntax || expression.IsKind(SyntaxKind.StringLiteralExpression);

        public override SyntaxNode VisitLiteralExpression(LiteralExpressionSyntax node) => IsWords(node) ? Words(node.Token.ValueText) : node;
        public override SyntaxNode VisitInterpolatedStringExpression(InterpolatedStringExpressionSyntax node) => Words(node.Contents.ToString());

        public override SyntaxNode VisitObjectCreationExpression(ObjectCreationExpressionSyntax node) =>
            Text(node.Type) == "GUIContent" && node.ArgumentList?.Arguments.Count > 0 ? Visit(node.ArgumentList.Arguments[0].Expression) : base.VisitObjectCreationExpression(node);

        public override SyntaxNode VisitArgumentList(ArgumentListSyntax node) =>
            base.VisitArgumentList(node.WithArguments(SyntaxFactory.SeparatedList(node.Arguments.Where(argument => !(argument.Expression is InvocationExpressionSyntax call && option.IsMatch(Text(call.Expression)))))));

        // a text put together from pieces: its first words, and every piece that is no text of its own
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
            var kept = pieces.Where((piece, i) => i == 0 || !IsWords(piece)).Select(piece => Text(Visit(piece))).ToList();
            if (kept.Count < pieces.Count) kept.Add("…");
            return SyntaxFactory.IdentifierName(string.Join(" + ", kept));
        }
    }

    static string Say(SyntaxNode node) => Text(new Shown().Visit(node)).Replace("EditorGUILayout.", "").TrimEnd(';');

    // ---- the walk ----

    void Line(int depth, string text) => lines.Add(new string(' ', depth * 2) + text);

    void Follow(string name, int depth)
    {
        Assert.False(inside.Contains(name), name + " draws itself again");
        inside.Push(name);
        var method = Method(name);
        if (method.ExpressionBody != null) Expression(method.ExpressionBody.Expression, depth);
        else
        {
            until.TryGetValue(name, out string end);
            bool ended = end == null;
            foreach (var statement in method.Body.Statements)
            {
                Visit(statement, depth);
                if (end == null || !Text(statement).StartsWith(end, StringComparison.Ordinal)) continue;
                Line(depth, "(the rest of " + name + " is not listed, but for what draws or leaves in it:)");
                foreach (var node in method.Body.Statements.Where(later => later.SpanStart > statement.SpanStart).SelectMany(later => later.DescendantNodesAndSelf()))
                    if (IsControl(node) || Called(node, followed) || node is ReturnStatementSyntax || node is ThrowStatementSyntax || node is InvocationExpressionSyntax leaves && Text(leaves.Expression).EndsWith("ExitGUI", StringComparison.Ordinal))
                    {
                        var under = node.Ancestors().TakeWhile(ancestor => ancestor != method).OfType<IfStatementSyntax>().FirstOrDefault();
                        Line(depth + 1, Say(node) + (under == null ? "" : " under " + Say(under.Condition)));
                    }
                ended = true;
                break;
            }
            Assert.True(ended, name + " has no statement that begins with `" + end + "`, after which it is not to be listed: if that statement was changed, change its text in the test that makes this list");
        }
        inside.Pop();
    }

    // A call to a followed method, shown by its lines; what it is handed under another name than its own is said first.
    bool Followed(ExpressionSyntax expression, int depth)
    {
        if (!Called(expression, followed)) return false;
        var call = (InvocationExpressionSyntax)expression;
        string name = ((IdentifierNameSyntax)call.Expression).Identifier.ValueText;
        var parameters = Method(name).ParameterList.Parameters;
        var takes = parameters.Select(parameter => parameter.Identifier.ValueText).ToArray();
        var handed = call.ArgumentList.Arguments.Select((argument, i) => (takes: i < takes.Length ? takes[i] : "?", given: Say(argument))).Where(one => one.takes != one.given).Select(one => one.takes + " = " + one.given)
            .Concat(parameters.Skip(call.ArgumentList.Arguments.Count).Where(parameter => parameter.Default != null).Select(parameter => parameter.Identifier.ValueText + " = " + Say(parameter.Default.Value) + " by default")).ToArray();
        if (handed.Length > 0) Line(depth, "with " + string.Join(", ", handed));
        Follow(name, depth);
        return true;
    }

    void Expression(ExpressionSyntax expression, int depth) { if (!Followed(expression, depth)) Line(depth, Say(expression)); }

    void Visit(StatementSyntax statement, int depth)
    {
        void Inside(string head, SyntaxNode body) { Line(depth, head); if (body is StatementSyntax one) Visit(one, depth + 1); }
        switch (statement)
        {
            case BlockSyntax block: foreach (var one in block.Statements) Visit(one, depth); return;
            case EmptyStatementSyntax _: return;
            case ExpressionStatementSyntax expression: Expression(expression.Expression, depth); return;
            case LocalDeclarationStatementSyntax local:
                foreach (var variable in local.Declaration.Variables) Line(depth, (local.UsingKeyword.IsKind(SyntaxKind.UsingKeyword) ? "using " : "let ") + variable.Identifier.ValueText + (variable.Initializer == null ? "" : " = " + Say(variable.Initializer.Value)));
                return;
            case IfStatementSyntax choice:
                if (!Followed(choice.Condition, depth)) Line(depth, choice.Condition.DescendantNodesAndSelf().Any(IsControl) ? Say(choice.Condition) : "if " + Say(choice.Condition));
                Visit(choice.Statement, depth + 1);
                if (choice.Else != null) Inside("else", choice.Else.Statement);
                return;
            case UsingStatementSyntax scope:
                string made = scope.Expression != null ? Say(scope.Expression) : Say(scope.Declaration.Variables.Single());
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
                    foreach (var one in section.Statements) Visit(one, depth + 2);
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
        else Line(depth, Say(statement));   // a break, a throw; a local function whole
    }
}
