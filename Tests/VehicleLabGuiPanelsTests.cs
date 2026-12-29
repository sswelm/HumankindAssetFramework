using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Text;
using Xunit;

// THE VEHICLE LAB'S WINDOW, PANEL BY PANEL (2026-12-29). OnGUI of editor/VehicleLabWindow.cs was one method of 1,254
// lines until that date; it is a list of calls now, and every row and section is a method of the window (a "panel").
// A window writes no file that a test could compare, and IMGUI numbers every control by the ORDER it is drawn in, so
// what these hold is the order of the panels and the things the split made possible and the compiler does not see: a
// panel drawn twice, or no more, or from somewhere else than its place in the window; another list handed to it than
// the one its caller made; and a panel that sets its own `list` - while the window was one method that changed the
// list for every section after it, and now it would change it for that panel alone, and still build.
// They read syntax, not meaning (the rules of StaticBakeStagesTests, FuseRunStagesTests and VehicleRigStage3RunTests,
// on a window), and they stop at a panel's door. NOT held here: what a panel draws inside itself (but for the three
// places where one panel leans on another, in the parts section), so not a row moved from one panel to another, two
// bodies exchanged under their names, a `return` in a panel that draws no other, or GUI.enabled and the indent left
// changed for the next; what the rows' loop does with a part; a list changed in place (Sort, Reverse, RemoveAll - and
// `list` is the window's own list, so that changes the marking) or through a `ref` to it; the parts that several
// panels ask the window for themselves (ActiveParts, `parts`), as they did as sections; a helper not named Draw…; and
// a panel started by its name in a string, which is how the Unity drills under tools/ reach the window's methods.
//
// TO CHANGE THE WINDOW. A row inside a panel: nothing to do here. A new panel, or a piece cut out of one: name it
// Draw…, declare it where it is drawn, give it a line in Panels (that is asked for: a Draw… method that is not there
// fails), and if OnGUI calls it a line in the first test. Another name or another parameter: the same two places. A
// helper that several panels call is not a panel: give it another name (Section and RolePopup are such).
// Written one way only, and refused otherwise: a panel is called by its bare name (`DrawGunSection();`, not
// `this.DrawGunSection();`), its name is used for nothing else in the file, a method of a nested window included; no
// `#if` in it or round it; and in the parts section the Visibility popup and the rows' `foreach` stand as they do, the
// rows between BeginScrollView and EndScrollView, with one loop over `shown`.
public class VehicleLabGuiPanelsTests
{
    const string FileName = "VehicleLabWindow.cs";

    // Every panel in the order they are drawn: the method that draws it, and what it takes. Nothing but the part list goes
    // from one to the next today. (DrawTurntablePreview was a method before the split; it is drawn like the others.)
    static readonly (string name, string caller, string parameters)[] Panels =
    {
        ("DrawRecipeRow", "OnGUI", ""),
        ("DrawSourceRows", "OnGUI", ""),
        ("DrawSecondModelSection", "OnGUI", ""),
        ("DrawActionsRow", "OnGUI", ""),
        ("DrawPartsSection", "OnGUI", "List<Part> list"),
        ("DrawPartFilters", "DrawPartsSection", "List<Part> list"),
        ("HandlePartKeys", "DrawPartsSection", "List<Part> shown"),
        ("DrawPartPlacement", "DrawPartsSection", ""),
        ("DrawTurntablePreview", "OnGUI", ""),
        ("DrawOrientationSection", "OnGUI", ""),
        ("DrawSpinSection", "OnGUI", "List<Part> list"),
        ("DrawVerticesSection", "OnGUI", "List<Part> list"),
        ("DrawDeploySection", "OnGUI", ""),
        ("DrawGunSection", "OnGUI", ""),
        ("DrawOarsSection", "OnGUI", ""),
        ("DrawWaveSection", "OnGUI", ""),
        ("DrawGenerateRow", "OnGUI", "List<Part> list"),
    };

    static string FilePath()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir != null && !File.Exists(Path.Combine(dir.FullName, "editor", FileName))) dir = dir.Parent;
        Assert.True(dir != null, "could not find editor/" + FileName + " above the test assembly");
        return Path.Combine(dir.FullName, "editor", FileName);
    }

    static readonly Dictionary<bool, SyntaxNode> roots = new Dictionary<bool, SyntaxNode>();   // read once (400 KB); xunit runs one class's tests in turn
    static SyntaxNode Root(bool unityEditor = true) => roots.TryGetValue(unityEditor, out var root) ? root : roots[unityEditor] = Parse(unityEditor);

    static SyntaxNode Parse(bool unityEditor)
    {
        var options = new CSharpParseOptions(LanguageVersion.CSharp9, preprocessorSymbols: unityEditor ? new[] { "UNITY_EDITOR" } : Array.Empty<string>());
        var tree = CSharpSyntaxTree.ParseText(File.ReadAllText(FilePath()), options, FilePath());
        Assert.Empty(tree.GetDiagnostics().Where(diagnostic => diagnostic.Severity == DiagnosticSeverity.Error));
        return tree.GetRoot();
    }

    static ClassDeclarationSyntax Window() =>
        Assert.Single(Root().DescendantNodes().OfType<ClassDeclarationSyntax>(), declaration => declaration.Identifier.ValueText == "VehicleLabWindow");

    // A method of the window itself: the nested helper windows have an OnGUI of their own, which is not this one.
    // One of the name and no more: an overload would be a second panel under the first one's name.
    static MethodDeclarationSyntax Method(string name)
    {
        var named = Window().Members.OfType<MethodDeclarationSyntax>().Where(method => method.Identifier.ValueText == name).ToArray();
        Assert.True(named.Length == 1, "the window declares " + named.Length + " methods named " + name + ", not one");
        return named[0];
    }

    static bool IsComment(SyntaxTrivia trivia) =>
        trivia.IsKind(SyntaxKind.SingleLineCommentTrivia) || trivia.IsKind(SyntaxKind.MultiLineCommentTrivia)
        || trivia.IsKind(SyntaxKind.SingleLineDocumentationCommentTrivia) || trivia.IsKind(SyntaxKind.MultiLineDocumentationCommentTrivia);

    // The statement as written, without the comments around it and inside it, and with one way of spacing.
    static string Text(SyntaxNode node)
    {
        var bare = node.ReplaceTrivia(node.DescendantTrivia().Where(IsComment), (was, now) => SyntaxFactory.ElasticMarker);
        return bare.WithoutTrivia().NormalizeWhitespace().ToString();
    }

    // The same with no spacing at all: for the few places held token for token, so that a line break is no change.
    static string Squeezed(string text) => Regex.Replace(text, @"\s+", "");
    static string Squeezed(SyntaxNode node) => Squeezed(Text(node));

    // How many calls in it draw: IMGUI's own (a control, a group, a scope, a space), and the window's own methods that
    // reach one of those (Section, RolePopup, a panel). A second one in a statement that this file reads by its beginning
    // only would be a control that no line of the lists below names. Not counted: a helper of another class.
    static int GuiCalls(SyntaxNode node)
    {
        return node.DescendantNodesAndSelf().Count(part => IsImgui(part)
            || part is InvocationExpressionSyntax call && call.Expression is IdentifierNameSyntax word && drawingMethods.Value.Contains(word.Identifier.ValueText));
    }

    static bool IsImgui(SyntaxNode node) =>
        node is InvocationExpressionSyntax call && Regex.IsMatch(Text(call.Expression), @"(^|[.:])((EditorGUILayout|GUILayout|EditorGUI|GUI|GUILayoutUtility)\.\w+|GUIUtility\.GetControlID)$")
        || node is ObjectCreationExpressionSyntax made && Regex.IsMatch(Text(made.Type), @"(^|[.:])(EditorGUILayout|GUILayout|EditorGUI|GUI)\.\w+$");

    // The window's methods that draw, themselves or through one another.
    static readonly Lazy<HashSet<string>> drawingMethods = new Lazy<HashSet<string>>(DrawingMethods);
    static HashSet<string> DrawingMethods()
    {
        var methods = Window().Members.OfType<MethodDeclarationSyntax>().ToArray();
        var drawing = new HashSet<string>(methods.Where(method => method.DescendantNodes().Any(IsImgui)).Select(method => method.Identifier.ValueText));
        for (int before = 0; before < drawing.Count;)
        {
            before = drawing.Count;
            drawing.UnionWith(methods.Where(method => method.DescendantNodes().OfType<InvocationExpressionSyntax>()
                .Any(call => call.Expression is IdentifierNameSyntax word && drawing.Contains(word.Identifier.ValueText))).Select(method => method.Identifier.ValueText).ToArray());
        }
        return drawing;
    }

    // The stretches of the file between an `#if` and its `#endif`.
    static List<TextSpan> ConditionalStretches(SyntaxNode root)
    {
        var open = new Stack<int>();
        var stretches = new List<TextSpan>();
        foreach (var directive in root.DescendantTrivia().Where(trivia => trivia.IsDirective).OrderBy(trivia => trivia.SpanStart))
            if (directive.IsKind(SyntaxKind.IfDirectiveTrivia)) open.Push(directive.SpanStart);
            else if (directive.IsKind(SyntaxKind.EndIfDirectiveTrivia)) stretches.Add(TextSpan.FromBounds(open.Pop(), directive.Span.End));
        return stretches;
    }

    // The node as the kind it has to be, or a sentence that says what stands there instead.
    static T Is<T>(SyntaxNode node, string what) where T : SyntaxNode
    {
        Assert.True(node is T, what + ", but there stands `" + (node == null ? "nothing" : Text(node).Split('\n')[0].TrimEnd()) + "`");
        return (T)node;
    }

    // `if (x) one;` and `if (x) { one; }` are the same `if`.
    static StatementSyntax Only(StatementSyntax statement) =>
        statement is BlockSyntax block && block.Statements.Count == 1 ? block.Statements[0] : statement;

    // Each statement against its line of the list: the whole statement; or, where the line ends in "…", its beginning
    // (what follows is held below the list); or, where the line begins with "^", a pattern (two ways of writing one
    // declaration).
    static void AssertStatements(string[] expected, IEnumerable<StatementSyntax> statements)
    {
        var actual = statements.Select(Text).ToArray();
        Assert.True(expected.Length == actual.Length, "expected " + expected.Length + " statements, found " + actual.Length + ":\n" + string.Join("\n", actual.Select(text => text.Split('\n')[0].TrimEnd())));
        for (int i = 0; i < expected.Length; i++)
        {
            if (expected[i].EndsWith("…")) Assert.StartsWith(expected[i].Substring(0, expected[i].Length - 1), actual[i]);
            else if (expected[i].StartsWith("^")) Assert.Matches(expected[i], actual[i]);
            else Assert.Equal(expected[i], actual[i]);
        }
    }

    // What leaves a method before its end, a lambda's or a local function's own lines aside: the statements, and the two
    // calls that throw Unity's ExitGUI - the one way this window does leave a pass early, from inside two of its panels.
    static string[] Leaves(MethodDeclarationSyntax method) =>
        method.Body.DescendantNodes(node => !(node is AnonymousFunctionExpressionSyntax) && !(node is LocalFunctionStatementSyntax))
            .Where(node => node is ReturnStatementSyntax || node is GotoStatementSyntax || node is ThrowStatementSyntax || node is ThrowExpressionSyntax || node is YieldStatementSyntax
                || node is InvocationExpressionSyntax call && Regex.IsMatch(Text(call.Expression), @"(^|\.)(ExitGUI|ExitGuiAfterDialogs)$"))
            .Select(node => method.Identifier.ValueText + " has `" + Text(node).Split('\n')[0] + "` at line " + (node.GetLocation().GetLineSpan().StartLinePosition.Line + 1)).ToArray();

    // THE WINDOW IS THIS LIST. A section that is added is a panel and a line here; a control drawn between two calls,
    // a call that moved, or one that stands under a condition of its own, is a window that draws in another order.
    [Fact]
    public void OnGUI_is_the_scroll_view_the_note_and_the_panels_in_the_order_the_window_draws_them()
    {
        var onGui = Method("OnGUI");
        Assert.Empty(onGui.ParameterList.Parameters);
        AssertStatements(new[]
        {
            "windowScroll = EditorGUILayout.BeginScrollView(windowScroll);",
            "EditorGUILayout.HelpBox(…",
            "DrawRecipeRow();",
            "DrawSourceRows();",
            "DrawSecondModelSection();",
            "DrawActionsRow();",
            "if (parts.Count > 0 || boneParts.Count > 0)…",
            "if (!string.IsNullOrEmpty(status))…",
            "EditorGUILayout.EndScrollView();",
        }, onGui.Body.Statements);
        // nothing in OnGUI's own lines ends the window half way: a `return` here would skip every panel after it (what
        // does leave the draw is Unity's ExitGUI, thrown inside two panels after a .max was picked - as before the split)
        Assert.Empty(Leaves(onGui));
        // the note at the top is one help box, and no other control is drawn in its arguments
        var note = Assert.IsType<InvocationExpressionSyntax>(Assert.IsType<ExpressionStatementSyntax>(onGui.Body.Statements[1]).Expression);
        Assert.Equal("EditorGUILayout.HelpBox", Text(note.Expression));
        Assert.Equal(1, GuiCalls(note));

        // what only a probed model has: the fast path's box, then OnGUI's reading of the part list, then the sections
        var probed = Assert.IsType<IfStatementSyntax>(onGui.Body.Statements[6]);
        Assert.Equal("parts.Count > 0 || boneParts.Count > 0", Text(probed.Condition));
        Assert.Null(probed.Else);
        AssertStatements(new[]
        {
            "if (boneParts.Count > 0)…",
            @"^(var|List<Part>) list = ActiveParts;$",
            "DrawPartsSection(list);",
            "DrawTurntablePreview();",
            "DrawOrientationSection();",
            "DrawSpinSection(list);",
            "DrawVerticesSection(list);",
            "DrawDeploySection();",
            "DrawGunSection();",
            "DrawOarsSection();",
            "DrawWaveSection();",
            "EditorGUILayout.Space(4);",
            "DrawGenerateRow(list);",
        }, Assert.IsType<BlockSyntax>(probed.Statement).Statements);
        // the box sets the fast path BEFORE the list is read, and is one assignment of one toggle: no panel and no
        // second control is drawn in its arguments
        var box = Assert.IsType<IfStatementSyntax>(Assert.IsType<BlockSyntax>(probed.Statement).Statements[0]);
        Assert.Equal("boneParts.Count > 0", Text(box.Condition));
        Assert.Null(box.Else);
        var set = Assert.IsType<AssignmentExpressionSyntax>(Assert.IsType<ExpressionStatementSyntax>(Only(box.Statement)).Expression);
        Assert.True(set.IsKind(SyntaxKind.SimpleAssignmentExpression), "the fast path's box is set by `" + set.OperatorToken + "`, not by `=`");
        Assert.Equal("useSourceRig", Text(set.Left));
        var toggle = Assert.IsType<InvocationExpressionSyntax>(set.Right);
        Assert.Equal("EditorGUILayout.ToggleLeft", Text(toggle.Expression));
        Assert.Equal(2, toggle.ArgumentList.Arguments.Count);
        Assert.Equal("useSourceRig", Text(toggle.ArgumentList.Arguments[1].Expression));
        Assert.Equal(1, GuiCalls(set));
        // the status line under everything is one help box
        var status = Assert.IsType<IfStatementSyntax>(onGui.Body.Statements[7]);
        Assert.Equal("!string.IsNullOrEmpty(status)", Text(status.Condition));
        Assert.Null(status.Else);
        Assert.Equal("EditorGUILayout.HelpBox(status, MessageType.None);", Text(Only(status.Statement)));
    }

    // THE PARTS SECTION draws three panels of its own, between its own rows, and they lean on each other. The filters
    // come first; the list the keys act on is the FILTERED one, made after the filters and the Visibility popup were
    // drawn; the keys are read before the rows are drawn, and the selected part's placement stands under the rows.
    // Rows between these may come and go; a `return` or an ExitGUI among them may not (it skips the panels after it). What
    // `shown` holds is spelled out: it is the one thing made here and handed on. And the filters panel opens by taking
    // an arrow key away from whatever control still holds the keyboard - a slider or a popup clicked earlier, never a
    // field being typed in - before any filter is drawn: that is done for the keys panel (2026-11-18, "these sliders
    // keep getting shifted unrequested"), and nothing in either method's own lines says the other needs it. That
    // block is held token for token.
    [Fact]
    public void The_parts_section_draws_its_filters_reads_its_keys_and_places_the_selected_part_in_that_order()
    {
        var section = Method("DrawPartsSection");
        // the section's own statements: what it counts for the header, drawing nothing, then the one `if` that is the
        // section when open, whose condition draws the header and nothing else
        var open = Is<IfStatementSyntax>(section.Body.Statements.Last(), "DrawPartsSection ends in the `if (Section(ref foldParts, ...))` that holds all it draws");
        Assert.All(section.Body.Statements.Take(section.Body.Statements.Count - 1), statement => Is<LocalDeclarationStatementSyntax>(statement, "DrawPartsSection only counts, in locals, before that `if`"));
        Assert.All(section.Body.Statements.Take(section.Body.Statements.Count - 1), statement => Assert.Equal(0, GuiCalls(statement)));
        Is<InvocationExpressionSyntax>(open.Condition, "the parts section is open on its header alone");
        Assert.StartsWith("Section(ref foldParts, ", Text(open.Condition));
        Assert.Equal(1, GuiCalls(open.Condition));
        Assert.Null(open.Else);
        var rows = Assert.IsType<BlockSyntax>(open.Statement).Statements.Select(Text).ToList();

        var marks = new[]
        {
            @"^DrawPartFilters\(list\);$",
            @"^visFilter = EditorGUILayout\.Popup\(",
            @"^(var|List<Part>) shown = list\.Where\(",
            @"^HandlePartKeys\(shown\);$",
            @"^partsScroll = EditorGUILayout\.BeginScrollView\(partsScroll, ",
            @"^foreach \((var|Part) \w+ in shown\)",   // the loop's first line: what it does with a part is not held
            @"^EditorGUILayout\.EndScrollView\(\);$",
            @"^DrawPartPlacement\(\);$",
        };
        int last = -1;
        foreach (string mark in marks)
        {
            var at = Enumerable.Range(0, rows.Count).Where(i => Regex.IsMatch(rows[i], mark)).ToArray();
            Assert.True(at.Length == 1, "`" + mark + "` matches " + at.Length + " of the statements of the parts section, not one (the pattern is in `marks`, in this test)");
            Assert.True(at[0] > last, "`" + mark + "` stands before the statement it should follow (the order is that of `marks`, in this test)");
            last = at[0];
        }
        Assert.Matches(marks[0], rows[0]);
        Assert.Empty(Leaves(section));

        // the filtered list: every part the sliders, Show only and Visibility let through, as a list of its own
        var filtered = Assert.Single(Assert.IsType<BlockSyntax>(open.Statement).Statements.OfType<LocalDeclarationStatementSyntax>()
            .SelectMany(declaration => declaration.Declaration.Variables), variable => variable.Identifier.ValueText == "shown");
        Assert.Equal(Squeezed("list.Where(x => VisiblePart(x) && MatchesFilter(x.role) && MatchesVis(x)).ToList()"), Squeezed(filtered.Initializer.Value));

        // the filters panel: the arrow key is taken away first, in a block of its own, and no control is drawn before it
        var first = Is<BlockSyntax>(Method("DrawPartFilters").Body.Statements.First(), "DrawPartFilters begins with the block that takes the arrow keys from a focused slider or popup");
        Assert.Equal(Squeezed(@"{
            var kev = Event.current;
            if (kev.type == EventType.KeyDown && !EditorGUIUtility.editingTextField && GUIUtility.keyboardControl != 0 &&
                (kev.keyCode == KeyCode.UpArrow || kev.keyCode == KeyCode.DownArrow || kev.keyCode == KeyCode.LeftArrow || kev.keyCode == KeyCode.RightArrow))
                GUIUtility.keyboardControl = 0;
        }"), Squeezed(first));
        Assert.Equal(0, GuiCalls(first));
    }

    static string Place(SyntaxNode node)
    {
        var member = node.AncestorsAndSelf().OfType<MemberDeclarationSyntax>().First();
        string name = member is MethodDeclarationSyntax method ? method.Identifier.ValueText : member.Kind().ToString();
        if (!(member.Parent is ClassDeclarationSyntax owner) || owner.Identifier.ValueText != "VehicleLabWindow") name += " of " + (member.Parent as TypeDeclarationSyntax)?.Identifier.ValueText;
        // a call inside a lambda or a local function runs when THAT runs, if ever; inside a loop, once per turn
        var inside = node.Ancestors().TakeWhile(ancestor => ancestor != member)
            .Where(ancestor => ancestor is AnonymousFunctionExpressionSyntax || ancestor is LocalFunctionStatementSyntax || ancestor is ForStatementSyntax
                || ancestor is CommonForEachStatementSyntax || ancestor is WhileStatementSyntax || ancestor is DoStatementSyntax || ancestor is TryStatementSyntax
                || ancestor is SwitchStatementSyntax)
            .Select(ancestor => ancestor.Kind().ToString()).ToArray();
        return name + (inside.Length > 0 ? " inside " + string.Join(", ", inside) : "");
    }

    // EVERY PANEL IS NAMED IN TWO PLACES AND NO MORE: where it is declared and where its one caller draws it. A second
    // call draws its controls twice; a call from another method draws them outside the window's scroll view, or during
    // another event; a method group handed to a delegate, an overload, a name in text that `#if` switched off - each is
    // a third place. The panels are private and the window is one file, so the code of no other file can name them.
    // (The file has no `#if` today: the second reading and the search of switched-off text are for the day it gets one,
    // elsewhere in the file. In or round OnGUI and the panels there is to be none: `#if !SOMETHING` round a call, or
    // round the methods, reads as plain code both ways here, and is a panel that some builds do not draw.)
    // A method of the window named Draw… IS a panel, and is in the table: a new one that is not would have none of this.
    // And the new panels are DECLARED in the order they are drawn. Older tests read this file as text and compare
    // where two lines stand (VehicleRigArgsTests: the banner box before the flag block, both before the Gun section);
    // that was the order of drawing while the window was one method, and is only while the panels stand in it.
    [Fact]
    public void Every_panel_is_a_plain_private_method_of_the_window_drawn_once_and_from_its_own_place()
    {
        Assert.DoesNotContain(Window().Modifiers, modifier => modifier.IsKind(SyntaxKind.PartialKeyword));
        Assert.Equal(Panels.Length, Panels.Select(panel => panel.name).Distinct().Count());
        var unlisted = Window().Members.OfType<MethodDeclarationSyntax>().Select(method => method.Identifier.ValueText).Where(name => name.StartsWith("Draw") && Panels.All(panel => panel.name != name)).Distinct().ToArray();
        Assert.True(unlisted.Length == 0, "not in the table `Panels` of this file: " + string.Join(", ", unlisted) + ". A Draw... method of the window is a panel: give it a line there, in the order it is drawn (a helper of several panels gets another name)");
        // the window's own OnGUI is Unity's to call: from another method it would be the whole window a second time
        Assert.Empty(Window().DescendantTokens().Where(token => token.IsKind(SyntaxKind.IdentifierToken) && token.ValueText == "OnGUI" && !(token.Parent is MethodDeclarationSyntax))
            .Select(token => "OnGUI named in " + Place(token.Parent) + " at line " + (token.GetLocation().GetLineSpan().StartLinePosition.Line + 1)));

        foreach (var method in Panels.Select(panel => panel.name).Append("OnGUI").Select(Method))
            Assert.Empty(ConditionalStretches(method.SyntaxTree.GetRoot()).Where(stretch => stretch.OverlapsWith(method.Span))
                .Select(stretch => method.Identifier.ValueText + " stands in, or holds, the #if at line " + (method.SyntaxTree.GetLineSpan(stretch).StartLinePosition.Line + 1)));

        // (DrawTurntablePreview was a method before the split, declared after these; where it is declared is not held)
        var drawn = Panels.Select(panel => panel.name).Where(name => name != "DrawTurntablePreview").ToArray();
        for (int i = 1; i < drawn.Length; i++)
            Assert.True(Method(drawn[i - 1]).SpanStart < Method(drawn[i]).SpanStart, drawn[i] + " is declared before " + drawn[i - 1] + ", which `Panels` says is drawn first: declare the panels in the order they are drawn");
        // and each caller draws its panels in the table's order (OnGUI's are held line for line by the first test)
        foreach (var called in Panels.GroupBy(panel => panel.caller, panel => panel.name))
        {
            var calls = Method(called.Key).DescendantNodes().OfType<InvocationExpressionSyntax>().Select(call => Text(call.Expression)).Where(called.Contains).Distinct().ToArray();
            Assert.True(called.SequenceEqual(calls), called.Key + " draws " + string.Join(", ", calls) + "; `Panels` has " + string.Join(", ", called));
        }
        Assert.True(Method("OnGUI").SpanStart < Method(drawn[0]).SpanStart, "OnGUI stands after its first panel");

        foreach (var (name, caller, parameters) in Panels)
        {
            var method = Method(name);
            // private, said or not; not static (it draws THIS window), not public (a drill or another window would draw it)
            Assert.True(method.Modifiers.All(modifier => modifier.IsKind(SyntaxKind.PrivateKeyword)), name + " is declared `" + method.Modifiers + "`: a panel is a private method of the window it draws");
            Assert.True(method.ReturnType.ToString() == "void" && method.TypeParameterList == null && method.Body != null, name + " is not a plain `void " + name + "(...) { ... }`");
            // [Conditional] takes the call away in a build that lacks the symbol, and leaves the method; other attributes are free
            Assert.True(!method.AttributeLists.SelectMany(attributes => attributes.Attributes).Any(attribute => Regex.IsMatch(Text(attribute.Name), @"(^|[.:])Conditional(Attribute)?$")), name + " is [Conditional]: some builds would not draw it");
            string takes = string.Join(", ", method.ParameterList.Parameters.Select(Text));
            Assert.True(parameters == takes, name + " takes (" + takes + "); `Panels` says (" + parameters + ")");
        }

        foreach (bool unityEditor in new[] { true, false })
        {
            var root = Root(unityEditor);
            foreach (var (name, caller, parameters) in Panels)
            {
                Assert.Empty(root.DescendantTrivia().Where(trivia => trivia.IsKind(SyntaxKind.DisabledTextTrivia) && trivia.ToString().Contains(name))
                    .Select(trivia => name + " in text switched off at line " + (trivia.GetLocation().GetLineSpan().StartLinePosition.Line + 1)));
                // the caller hands on its own variable of the parameter's name: `list` to a `list`, `shown` to `shown`
                string arguments = string.Join(", ", parameters.Split(new[] { ", " }, StringSplitOptions.RemoveEmptyEntries).Select(parameter => parameter.Split(' ').Last()));
                var named = root.DescendantTokens().Where(token => token.IsKind(SyntaxKind.IdentifierToken) && token.ValueText == name)
                    .Select(token =>
                        token.Parent is MethodDeclarationSyntax declaration ? "declared in " + (declaration.Parent as TypeDeclarationSyntax)?.Identifier.ValueText
                        : token.Parent is IdentifierNameSyntax word && word.Parent is InvocationExpressionSyntax call && call.Expression == word && call.Parent is ExpressionStatementSyntax statement
                            ? "drawn in " + Place(statement) + ": " + Text(statement)
                        : "named in " + Place(token.Parent) + ": " + token.Parent.Parent.Kind())
                    .OrderBy(place => place, StringComparer.Ordinal).ToArray();
                Assert.Equal(new[] { "declared in VehicleLabWindow", "drawn in " + caller + ": " + name + "(" + arguments + ");" }, named);
            }
        }
    }

    // Is this word the variable itself (not a member of something else, not the label of an argument), and is it SET here?
    static bool Sets(IdentifierNameSyntax word)
    {
        if (word.Parent is MemberAccessExpressionSyntax access && access.Name == word) return false;
        if (word.Parent is NameColonSyntax || word.Parent is NameEqualsSyntax) return false;
        SyntaxNode node = word;
        // `(list, n) = ...` and `((list)) = ...` set it too
        while (node.Parent is ParenthesizedExpressionSyntax || node.Parent is TupleExpressionSyntax || (node.Parent is ArgumentSyntax element && element.Parent is TupleExpressionSyntax)) node = node.Parent;
        if (node.Parent is AssignmentExpressionSyntax assignment && assignment.Left == node) return true;
        if (node.Parent.IsKind(SyntaxKind.PostIncrementExpression) || node.Parent.IsKind(SyntaxKind.PostDecrementExpression)
            || node.Parent.IsKind(SyntaxKind.PreIncrementExpression) || node.Parent.IsKind(SyntaxKind.PreDecrementExpression)) return true;
        // handed on by `ref` or `out`, which may set it (`in` may not)
        return node.Parent is ArgumentSyntax argument && (argument.RefKindKeyword.IsKind(SyntaxKind.RefKeyword) || argument.RefKindKeyword.IsKind(SyntaxKind.OutKeyword));
    }

    // THE LIST A PANEL WAS HANDED IS NEVER SET AGAIN, and its caller makes it in one place. While the window was one
    // method, `list = ...` in one section was the list of every section after it. Now `list` is each panel's own
    // parameter: the same line builds, changes the list for that panel alone, and the next panel draws the old one. The
    // same for `shown`, the filtered list of the parts section, which its keys and its rows must share.
    // (This is about the variable. The panels that take no list ask the window for its parts themselves.)
    [Fact]
    public void No_panel_sets_the_part_list_it_was_handed_and_its_caller_makes_it_once()
    {
        // who holds a list under which name: a panel its parameter, and the two callers the local they make
        var holders = Panels.ToDictionary(panel => panel.name, panel => panel.parameters.Split(new[] { ", " }, StringSplitOptions.RemoveEmptyEntries)
            .Select(parameter => parameter.Split(' ').Last()).Where(name => name == "list" || name == "shown").Select(name => (name, place: "Parameter of MethodDeclaration")).ToList());
        holders["OnGUI"] = new List<(string name, string place)> { ("list", "VariableDeclarator of LocalDeclarationStatement") };
        holders["DrawPartsSection"].Add(("shown", "VariableDeclarator of LocalDeclarationStatement"));

        foreach (var holder in holders)
        {
            var method = Method(holder.Key);
            var names = holder.Value.Select(held => held.name).ToArray();   // in a panel that is handed no `shown`, the word is free
            var set = method.DescendantNodes().OfType<IdentifierNameSyntax>()
                .Where(word => names.Contains(word.Identifier.ValueText) && Sets(word))
                .Select(word => holder.Key + " sets `" + word.Identifier.ValueText + "` at line " + (word.GetLocation().GetLineSpan().StartLinePosition.Line + 1));
            Assert.Empty(set);
            // and no second variable of the name inside it. The compiler lets one through: the parameter of a lambda or of
            // a local function, which hides the list from the lines of that lambda.
            var declared = method.DescendantTokens().Where(token => token.IsKind(SyntaxKind.IdentifierToken) && names.Contains(token.ValueText)
                    && (token.Parent is VariableDeclaratorSyntax || token.Parent is ParameterSyntax || token.Parent is SingleVariableDesignationSyntax || token.Parent is ForEachStatementSyntax))
                .Select(token => token.ValueText + " as " + token.Parent.Kind() + " of " + token.Parent.Parent.Parent.Kind()).ToArray();
            string held = string.Join(", ", holder.Value.Select(one => one.name + " as " + one.place));
            Assert.True(held == string.Join(", ", declared), holder.Key + " declares " + string.Join(", ", declared) + ", not only " + held);
        }
    }
}
