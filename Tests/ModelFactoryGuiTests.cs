using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Xunit;

// THE MODEL FACTORY'S WINDOW (2026-12-31). What it draws is held as a list, Tests/ModelFactoryWindow.outline.txt: its
// controls in their order, with captions, the setting each shows and sets, limits and conditions, and what a click does
// (WindowOutline.cs says how the list is made and what it leaves out). Of the 3D preview only its row of controls.
//
// TO CHANGE THE WINDOW: change it, run these tests, and read the lines the first one reports. If they are the change you
// meant, copy the new list over the old one (the message gives both paths); the difference in the commit then shows a
// reviewer what the window gained or lost. A new section is any private method that draws: it needs no line here.
public class ModelFactoryGuiTests
{
    const string FileName = "ModelFactoryWindow.cs";
    static readonly string[] Clicks = { "CloneForm", "RemoveSelectedEntry" };   // what one button does, cut out of the row it stands in

    static readonly Lazy<ClassDeclarationSyntax> Window = new Lazy<ClassDeclarationSyntax>(() => WindowOutline.Read(FileName, "ModelFactoryWindow"));
    static readonly Lazy<WindowOutline> outline = new Lazy<WindowOutline>(() => new WindowOutline(Window.Value, Clicks,
        new Dictionary<string, string> { { "DrawPreview", "var r = GUILayoutUtility.GetRect(" } }));   // after it: the mouse and the 3D picture
    static string Text(SyntaxNode node) => WindowOutline.Text(node);

    [Fact]
    public void The_window_draws_the_controls_of_its_list_in_that_order()
    {
        string kept = Path.Combine(Path.GetDirectoryName(Path.GetDirectoryName(WindowOutline.EditorFile(FileName))), "Tests", "ModelFactoryWindow.outline.txt");
        string[] expected = File.ReadAllText(kept).Replace("\r\n", "\n").TrimEnd('\n').Split('\n'), actual = outline.Value.Of("OnGUI");
        if (expected.SequenceEqual(actual)) return;
        string now = Path.Combine(AppContext.BaseDirectory, "ModelFactoryWindow.outline.txt");
        File.WriteAllText(now, string.Join("\r\n", actual) + "\r\n");
        int at = 0;
        while (at < expected.Length && at < actual.Length && expected[at] == actual[at]) at++;
        string Around(string[] lines) => string.Join("\n", lines.Skip(at).Take(3).DefaultIfEmpty("(the list ends here)"));
        Assert.True(false, "the Model Factory window draws something else than its list says, from line " + (at + 1) + " on.\nthe list:\n" + Around(expected) + "\nthe window:\n" + Around(actual)
            + "\nIf that is the change you meant, copy\n  " + now + "\nover\n  " + kept);
    }

    // A SETTING'S CONTROL SHOWS WHAT IT SETS. `cur.a = Slider("A", cur.b, ...)` compiles, and copies one setting over
    // another each time the window is drawn. The list would hold that too once somebody accepted it; this does not.
    [Fact]
    public void Every_setting_is_set_from_its_own_value()
    {
        var settings = Window.Value.DescendantNodes().OfType<AssignmentExpressionSyntax>().Where(set => Regex.IsMatch(Text(set.Left), @"^cur\.\w+$") && set.Right.DescendantNodesAndSelf().Any(WindowOutline.IsControl)).ToArray();
        Assert.True(settings.Length > 30, "only " + settings.Length + " settings were found in the window: they are not being read as they should");
        Assert.Empty(settings.Where(set => !Regex.IsMatch(Text(set.Right), Regex.Escape(Text(set.Left)) + @"\b")).Select(set => Text(set.Left) + " is set by a control that does not show it, at line " + LineOf(set)));
    }

    static int LineOf(SyntaxNode node) => node.GetLocation().GetLineSpan().StartLinePosition.Line + 1;

    static InvocationExpressionSyntax Call(SyntaxNode where, string starts)
    {
        var calls = where.DescendantNodes().OfType<InvocationExpressionSyntax>().Where(call => Text(call).StartsWith(starts, StringComparison.Ordinal)).ToArray();
        Assert.True(calls.Length == 1, calls.Length + " calls begin with `" + starts + "`, not one");
        return calls[0];
    }

    // The conditions a line stands under inside its method, the nearest first; "else: …" for the other branch.
    static string[] Under(SyntaxNode node) =>
        node.Ancestors().TakeWhile(ancestor => !(ancestor is MemberDeclarationSyntax)).OfType<IfStatementSyntax>()
            .Where(choice => !choice.Condition.Span.Contains(node.Span)).Select(choice => (choice.Else != null && choice.Else.Span.Contains(node.Span) ? "else: " : "") + Text(choice.Condition)).ToArray();

    // REMOVE DELETES FILES, SO ITS ORDER IS HELD: the entry is the one selected in the list (not the name typed in the
    // field); its undo copy is complete, or the click ends; only then the registry; and the baked files go only after a
    // removal that happened, and only when the person chose the button that says so. The window's undo is offered, and the
    // undo copy thrown away, only when it is certain which of the two applies.
    [Fact]
    public void Remove_takes_its_undo_copy_first_and_deletes_files_only_after_a_removal_that_happened()
    {
        // the method that asks the person is the one that removes
        var method = Call(Window.Value, "EditorUtility.DisplayDialogComplex(\"Remove model\"").Ancestors().OfType<MethodDeclarationSyntax>().First();
        var remove = Call(method, "ModelRegistry.RemoveEntry(");
        Assert.Equal("ModelRegistry.RemoveEntry(name)", Text(remove));
        var name = Assert.Single(method.DescendantNodes().OfType<VariableDeclaratorSyntax>(), variable => variable.Identifier.ValueText == "name");
        Assert.Equal("selected > 0 && selected < existing.Length ? existing[selected] : null", Text(name.Initializer.Value));

        var steps = new (string call, string under)[]
        {
            ("EditorUtility.DisplayDialogComplex(\"Remove model\"", "!string.IsNullOrEmpty(name)"),
            ("BackupRules.IsPlainName(name)", "choice != 1"),
            ("BackupRules.ReserveFolder(backupRoot, ", "choice != 1"),
            ("File.WriteAllText(Path.Combine(undoDir, BackupRules.AttemptedMarker)", "choice != 1"),
            ("File.WriteAllText(Path.Combine(undoDir, \"entry.json\"), JsonUtility.ToJson(defSnap, true))", "choice != 1"),
            ("UniversalBaker.CopyAllOutputs(name, undoDir)", "choice == 0"),
            ("ModelRegistry.RemoveEntry(name)", "choice != 1"),
            ("File.Delete(Path.Combine(undoDir, BackupRules.AttemptedMarker))", "removed"),
            ("UniversalBaker.SweepAllOutputs(name)", "removed && choice == 0"),
        };
        int last = -1;
        foreach (var (call, under) in steps)
        {
            var step = Call(method, call);
            Assert.True(step.SpanStart > last, "`" + call + "` stands before the step it has to follow");
            Assert.True(under == Under(step).FirstOrDefault(), "`" + call + "` stands under `" + Under(step).FirstOrDefault() + "`, not under `" + under + "`");
            last = step.SpanStart;
        }
        // the buttons in the order Unity numbers them: 0, 1, 2
        Assert.Equal(new[] { "\"Remove + delete files\"", "\"Cancel\"", "\"Remove, keep files\"" }, Call(method, "EditorUtility.DisplayDialogComplex(").ArgumentList.Arguments.Skip(2).Select(Text));
        string Made(string local) => Text(Assert.Single(method.DescendantNodes().OfType<VariableDeclaratorSyntax>(), variable => variable.Identifier.ValueText == local).Initializer.Value);
        Assert.Equal("ModelRegistry.Load().FirstOrDefault(d => d.resourceName == name)", Made("defSnap"));
        Assert.Equal("result == RegistryRules.RemoveResult.Unknown", Made("unknown"));
        Assert.Equal("removed", Under(Assert.Single(method.DescendantNodes().OfType<AssignmentExpressionSyntax>(), set => Text(set) == "lastRemovedName = name")).First());
        var thrownAway = method.DescendantNodes().OfType<InvocationExpressionSyntax>().Where(call => Text(call) == "Directory.Delete(undoDir, true)").Select(call => string.Join(" / ", Under(call).Take(3))).ToArray();
        Assert.Equal(new[] { "undoDir != null && BackupRules.IsRemovedSnapshotInside(backupRoot, undoDir) / choice != 1 / !string.IsNullOrEmpty(name)",
            "else: !BackupRules.IsRemovedSnapshotInside(backupRoot, undoDir) / !unknown / else: removed" }, thrownAway);
        Assert.Equal("result == RegistryRules.RemoveResult.Removed", Text(Assert.Single(method.DescendantNodes().OfType<VariableDeclaratorSyntax>(), variable => variable.Identifier.ValueText == "removed").Initializer.Value));
        // a name with a path in it is refused before any folder is made or read by it
        var refused = Call(method, "BackupRules.IsPlainName(name)").Ancestors().OfType<IfStatementSyntax>().First();
        Assert.Equal("!BackupRules.IsPlainName(name)", Text(refused.Condition));
        Assert.Equal("GUIUtility.ExitGUI();", Text(Assert.IsType<BlockSyntax>(refused.Statement).Statements.Last()));

        // the copy is made in a `try` whose every way out but the last line ends the click: an aborted one is passed on,
        // and any other failure says so and leaves the pass before the registry is touched
        var copying = Call(method, "BackupRules.ReserveFolder(").Ancestors().OfType<TryStatementSyntax>().First();
        Assert.Same(copying, Call(method, "UniversalBaker.CopyAllOutputs(").Ancestors().OfType<TryStatementSyntax>().First());
        Assert.True(remove.SpanStart > copying.Span.End, "the entry is removed inside the `try` that makes its undo copy");
        Assert.Equal(new[] { "ExitGUIException", "Exception" }, copying.Catches.Select(one => Text(one.Declaration.Type)));
        Assert.Equal("throw;", Text(Assert.Single(copying.Catches[0].Block.Statements)));
        Assert.Equal("GUIUtility.ExitGUI();", Text(copying.Catches[1].Block.Statements.Last()));
        foreach (string aborted in new[] { "ModelRegistry.LastLoadFailed", "defSnap == null" })
            Assert.EndsWith("GUIUtility.ExitGUI(); }", Text(Assert.Single(copying.Block.Statements.OfType<IfStatementSyntax>(), one => Text(one.Condition) == aborted)));
    }

    // CLONE AND REMOVE PUT THE LIST BACK TO <New>, and with it `sel`, what the list showed when this pass began. The row
    // ends in `if (sel != selected) SelectEntry(sel);`: with the old number still in it the entry just cloned is loaded
    // over the clone, or a neighbour of the removed one is opened.
    [Fact]
    public void Clone_and_Remove_leave_the_list_on_New()
    {
        var back = Window.Value.DescendantNodes().OfType<AssignmentExpressionSyntax>().Where(set => Text(set) == "sel = 0").ToArray();
        Assert.Equal(new[] { "Clone", "Remove" }, back.Select(set => Regex.Match(string.Join(" ", set.Ancestors().OfType<IfStatementSyntax>().Select(choice => Text(choice.Condition))), @"GUILayout\.Button\((?:new GUIContent\()?""(\w+)""").Groups[1].Value));
        var applied = Call(Window.Value, "SelectEntry(sel)");
        Assert.Equal("sel != selected", Under(applied).First());
        Assert.True(back.All(set => set.SpanStart < applied.SpanStart), "the list's choice is applied before Clone or Remove set it");
        // Remove says whether it did: yes only behind the dialog's Cancel, once the window stands on <New>
        Assert.Equal("RemoveSelectedEntry()", Text(back[1].Ancestors().OfType<IfStatementSyntax>().First().Condition));
        var answers = outline.Value.Method("RemoveSelectedEntry").DescendantNodes().OfType<ReturnStatementSyntax>().ToArray();
        Assert.Equal(new[] { "return true; under choice != 1", "return false; under " }, answers.Select(answer => Text(answer) + " under " + Under(answer).FirstOrDefault()));
        Assert.True(answers[0].SpanStart > Call(outline.Value.Method("RemoveSelectedEntry"), "SelectEntry(0)").SpanStart, "Remove answers yes before the window is put on <New>");
    }

    // WHAT DRAWS IS CALLED WHERE THE LIST CAN FOLLOW IT: as a statement of its own, from OnGUI or a method it draws with.
    // From anywhere else - a lambda, another event, a condition - or in builds that lack a symbol, it would draw or not
    // draw without a line in the list.
    [Fact]
    public void What_draws_is_a_private_method_called_as_a_statement_of_the_drawing()
    {
        var drawing = outline.Value.Drawing;
        Assert.Contains("OnGUI", drawing);
        foreach (string name in drawing.Concat(Clicks))
        {
            var method = outline.Value.Method(name);
            bool click = Clicks.Contains(name);
            Assert.True(!method.Modifiers.Any(modifier => modifier.IsKind(SyntaxKind.PublicKeyword) || modifier.IsKind(SyntaxKind.InternalKeyword)), name + " is `" + method.Modifiers + "`: another class could draw it");
            Assert.True(!method.AttributeLists.Any(list => Text(list).Contains("Conditional")), name + " is [Conditional]: some builds would not call it");
            Assert.Empty(method.DescendantTrivia(null, true).Where(trivia => trivia.IsKind(SyntaxKind.IfDirectiveTrivia) || trivia.IsKind(SyntaxKind.ElseDirectiveTrivia) || trivia.IsKind(SyntaxKind.EndIfDirectiveTrivia))
                .Select(trivia => name + " stands in, or holds, an #if at line " + (trivia.GetLocation().GetLineSpan().StartLinePosition.Line + 1)));
            var named = Window.Value.DescendantTokens().Where(token => token.IsKind(SyntaxKind.IdentifierToken) && token.ValueText == name && token.Parent is SimpleNameSyntax && !(token.Parent.Parent is MemberAccessExpressionSyntax)).Select(token => token.Parent).ToArray();
            Assert.True(name == "OnGUI" ? named.Length == 0 : named.Length > 0, name + " is called " + named.Length + " times");
            foreach (var word in named)
            {
                string where = name + " at line " + LineOf(word);
                var caller = word.Ancestors().OfType<MemberDeclarationSyntax>().First();
                Assert.True(caller is MethodDeclarationSyntax from && drawing.Contains(from.Identifier.ValueText), where + " is not called from the drawing");
                Assert.True(!word.Ancestors().TakeWhile(node => node != caller).Any(node => node is AnonymousFunctionExpressionSyntax || node is LocalFunctionStatementSyntax), where + " is called from a lambda or a local function: it draws when that runs");
                Assert.True(word.Parent is InvocationExpressionSyntax call && (call.Parent is ExpressionStatementSyntax || click && call.Parent is IfStatementSyntax), where + " is not a statement of its own, so the list cannot follow it");
            }
        }
        Assert.DoesNotContain(Window.Value.Modifiers, modifier => modifier.IsKind(SyntaxKind.PartialKeyword));   // the reader reads one file
    }

    // The list is what is drawn, however the window is cut into methods.
    [Fact]
    public void The_list_is_the_same_for_one_method_and_for_many()
    {
        const string rows = "GUILayout.Space(4); if (on) { GUILayout.Label(new GUIContent(\"a\", \"tip\"), GUILayout.Width(3)); }", click = "{ if (on) on = false; Leave(3); }";
        string[] Lines(string members, params string[] clicks) => new WindowOutline(WindowOutline.Parse("class W { bool on; void Leave(int n) { } " + members + " }", "W"), clicks).Of("OnGUI");
        var one = Lines("void OnGUI() { " + rows + " if (GUILayout.Button(\"Go\")) " + click + " }");
        Assert.Equal(new[] { "GUILayout.Space(4)", "if on", "  GUILayout.Label(«a»)", "GUILayout.Button(«Go»)", "  if on", "    on = false", "  Leave(3)" }, one);
        Assert.Equal(one, Lines("void OnGUI() { A(); if (GUILayout.Button(\"Go\")) Go(); } void A() { " + rows + " } void Go() " + click, "Go"));
        // what a section is handed under another name is said, and a loop, a second control or a control in a sum is shown
        Assert.Equal(new[] { "with n = 5", "GUILayout.Space(n)" }, Lines("void OnGUI() { A(5); } void A(int n) => GUILayout.Space(n);"));
        Assert.Equal(new[] { "while on", "  on = GUILayout.Toggle(on, GUILayout.TextField(«x»)) && b" }, Lines("bool b; void OnGUI() { while (on) on = GUILayout.Toggle(on, GUILayout.TextField(\"x\")) && b; }"));
        Assert.Equal(new[] { "GUILayout.Label(«a» + n + (on ? «b» : «») + …)" }, Lines("int n; void OnGUI() { GUILayout.Label(\"a\" + n + \"c\" + (on ? \"b\" : \"\")); }"));
    }
}
