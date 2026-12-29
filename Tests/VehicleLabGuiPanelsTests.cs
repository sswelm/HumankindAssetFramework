using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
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
// places where one panel leans on another, in the parts section); a list changed in place (Sort, RemoveAll); the
// parts that several panels ask the window for themselves (ActiveParts, `parts`), as they did as sections; a helper
// that is not in the list below; and a panel started by its name in a string, which is how the Unity drills under
// tools/ reach the window's private methods.
public class VehicleLabGuiPanelsTests
{
    const string FileName = "VehicleLabWindow.cs";

    // Every panel: the method that draws it, and what it takes. Nothing but the part list goes from one to the next.
    // (DrawTurntablePreview was a method before the split; it is drawn from the list like the others.)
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

    static SyntaxNode Root(bool unityEditor = true)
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

    // The statement as written, without the comments around it and with one way of spacing.
    static string Text(SyntaxNode node) => node.WithoutTrivia().NormalizeWhitespace().ToString();

    // Each statement against its line of the list: the whole statement, or - where the line ends in "…" - its beginning
    // (a help text or a tooltip may be reworded; which control stands where may not, without this list saying so).
    static void AssertStatements(string[] expected, IEnumerable<StatementSyntax> statements)
    {
        var actual = statements.Select(Text).ToArray();
        Assert.True(expected.Length == actual.Length, "expected " + expected.Length + " statements, found " + actual.Length + ":\n" + string.Join("\n", actual.Select(text => text.Split('\n')[0].TrimEnd())));
        for (int i = 0; i < expected.Length; i++)
        {
            if (expected[i].EndsWith("…")) Assert.StartsWith(expected[i].Substring(0, expected[i].Length - 1), actual[i]);
            else Assert.Equal(expected[i], actual[i]);
        }
    }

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

        // what only a probed model has: the fast path's box, then OnGUI's reading of the part list, then the sections
        var probed = Assert.IsType<IfStatementSyntax>(onGui.Body.Statements[6]);
        Assert.Equal("parts.Count > 0 || boneParts.Count > 0", Text(probed.Condition));
        Assert.Null(probed.Else);
        AssertStatements(new[]
        {
            "if (boneParts.Count > 0)…",
            "var list = ActiveParts;",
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
        // the box sets the fast path BEFORE the list is read, and is one assignment: no panel hides in it
        var box = Assert.IsType<IfStatementSyntax>(Assert.IsType<BlockSyntax>(probed.Statement).Statements[0]);
        Assert.Null(box.Else);
        Assert.StartsWith("useSourceRig = EditorGUILayout.ToggleLeft(", Text(box.Statement));
        // the status line under everything is one help box
        var status = Assert.IsType<IfStatementSyntax>(onGui.Body.Statements[7]);
        Assert.Null(status.Else);
        Assert.Equal("EditorGUILayout.HelpBox(status, MessageType.None);", Text(status.Statement));
    }

    // THE PARTS SECTION draws three panels of its own, between its own rows, and they lean on each other. The filters
    // come first; the list the keys act on is the FILTERED one, made after the filters and the Visibility popup were
    // drawn; the keys are read before the rows are drawn, and the selected part's placement stands under the rows.
    // Rows between these may come and go. And the filters panel opens by taking an arrow key away from a filter that
    // holds the keyboard, before any filter is drawn: that is done for the keys panel (2026-11-18, "these sliders keep
    // getting shifted unrequested"), and nothing in either method's own lines says the other needs it.
    [Fact]
    public void The_parts_section_draws_its_filters_reads_its_keys_and_places_the_selected_part_in_that_order()
    {
        var section = Method("DrawPartsSection");
        // the section's own statements: what it counts for the header, then the one `if` that is the section when open
        var open = Assert.IsType<IfStatementSyntax>(section.Body.Statements.Last());
        Assert.All(section.Body.Statements.Take(section.Body.Statements.Count - 1), statement => Assert.IsType<LocalDeclarationStatementSyntax>(statement));
        Assert.StartsWith("Section(ref foldParts, ", Text(open.Condition));
        Assert.Null(open.Else);
        var rows = Assert.IsType<BlockSyntax>(open.Statement).Statements.Select(Text).ToList();

        var marks = new[]
        {
            @"^DrawPartFilters\(list\);$",
            @"^visFilter = EditorGUILayout\.Popup\(",
            @"^var shown = list\.Where\(",
            @"^HandlePartKeys\(shown\);$",
            @"^partsScroll = EditorGUILayout\.BeginScrollView\(partsScroll, ",
            @"^foreach \(var \w+ in shown\)",
            @"^EditorGUILayout\.EndScrollView\(\);$",
            @"^DrawPartPlacement\(\);$",
        };
        int last = -1;
        foreach (string mark in marks)
        {
            var at = Enumerable.Range(0, rows.Count).Where(i => Regex.IsMatch(rows[i], mark)).ToArray();
            Assert.True(at.Length == 1, "`" + mark + "` matches " + at.Length + " of the rows of the parts section, not one");
            Assert.True(at[0] > last, "`" + mark + "` stands before the row it should follow");
            last = at[0];
        }
        Assert.Matches(marks[0], rows[0]);

        // the filters panel: the arrow key is taken from a filter first, in a block of its own, and no control is drawn before it
        var first = Assert.IsType<BlockSyntax>(Method("DrawPartFilters").Body.Statements.First());
        Assert.Contains("GUIUtility.keyboardControl = 0;", Text(first));
        Assert.DoesNotContain("GUILayout.", Text(first));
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
    // (The file has no `#if` today: the second reading and the search of switched-off text are for the day it gets one.)
    [Fact]
    public void Every_panel_is_a_plain_private_method_of_the_window_drawn_once_and_from_its_own_place()
    {
        Assert.DoesNotContain(Window().Modifiers, modifier => modifier.IsKind(SyntaxKind.PartialKeyword));
        Assert.Equal(Panels.Length, Panels.Select(panel => panel.name).Distinct().Count());

        foreach (var (name, caller, parameters) in Panels)
        {
            var method = Method(name);
            // private, said or not; not static (it draws THIS window), not public (a drill or another window would draw it)
            Assert.True(method.Modifiers.All(modifier => modifier.IsKind(SyntaxKind.PrivateKeyword)), name + " is declared `" + method.Modifiers + "`: a panel is a private method of the window it draws");
            Assert.Equal("void", method.ReturnType.ToString());
            Assert.Empty(method.AttributeLists);
            Assert.Null(method.TypeParameterList);
            Assert.NotNull(method.Body);
            Assert.Equal(parameters, string.Join(", ", method.ParameterList.Parameters.Select(Text)));
        }

        foreach (bool unityEditor in new[] { true, false })
        {
            var root = Root(unityEditor);
            foreach (var (name, caller, parameters) in Panels)
            {
                Assert.Empty(root.DescendantTrivia().Where(trivia => trivia.IsKind(SyntaxKind.DisabledTextTrivia) && trivia.ToString().Contains(name))
                    .Select(trivia => name + " in text switched off at line " + (trivia.GetLocation().GetLineSpan().StartLinePosition.Line + 1)));
                // the caller hands on its own local of the parameter's name: `list` to a `list`, `shown` to `shown`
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
        var holders = Panels.Where(panel => panel.parameters.Length > 0)
            .ToDictionary(panel => panel.name, panel => new List<string> { panel.parameters.Split(' ').Last() + " as Parameter of MethodDeclaration" });
        holders["OnGUI"] = new List<string> { "list as VariableDeclarator of LocalDeclarationStatement" };
        holders["DrawPartsSection"].Add("shown as VariableDeclarator of LocalDeclarationStatement");
        Assert.Equal(7, holders.Count);

        foreach (var holder in holders)
        {
            var method = Method(holder.Key);
            var set = method.DescendantNodes().OfType<IdentifierNameSyntax>()
                .Where(word => (word.Identifier.ValueText == "list" || word.Identifier.ValueText == "shown") && Sets(word))
                .Select(word => holder.Key + " sets `" + word.Identifier.ValueText + "` at line " + (word.GetLocation().GetLineSpan().StartLinePosition.Line + 1));
            Assert.Empty(set);
            // and no second variable of the name inside it. The compiler lets one through: the parameter of a lambda or of
            // a local function, which hides the list from the lines of that lambda.
            var declared = method.DescendantTokens().Where(token => token.IsKind(SyntaxKind.IdentifierToken) && (token.ValueText == "list" || token.ValueText == "shown")
                    && (token.Parent is VariableDeclaratorSyntax || token.Parent is ParameterSyntax || token.Parent is SingleVariableDesignationSyntax || token.Parent is ForEachStatementSyntax))
                .Select(token => token.ValueText + " as " + token.Parent.Kind() + " of " + token.Parent.Parent.Parent.Kind()).ToArray();
            Assert.Equal(holder.Value, declared);
        }
    }
}
