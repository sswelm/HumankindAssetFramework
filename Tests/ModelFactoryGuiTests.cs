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
// (WindowOutline.cs says how the list is made and what it leaves out). Of the 3D preview its row of controls, and below
// that only what draws or leaves the pass.
//
// TO CHANGE THE WINDOW: change it, run these tests, and read the lines the first one reports, all of them: copying the
// new list over the old one (the message gives both paths) accepts every one. The difference in the commit then shows a
// reviewer what the window gained or lost. A new section is any private void method that draws: it needs no line here.
// The code of one click, cut out into a method of its own, does: name it in `Clicks`, or the list holds only its call.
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
        var differ = Differences(expected, actual);
        Assert.True(false, "the Model Factory window draws something else than its list says: " + differ.Count + " lines differ (- the list, + the window).\n" + string.Join("\n", differ)
            + "\nIf ALL of these are changes you meant, copy\n  " + now + "\nover\n  " + kept);
    }

    /// <summary>Every line that is in one list and not in the other, in order, with its number in the list it stands in.</summary>
    static List<string> Differences(string[] was, string[] now)
    {
        var common = new int[was.Length + 1, now.Length + 1];   // the most lines both have, from line i and line j on
        for (int i = was.Length - 1; i >= 0; i--)
            for (int j = now.Length - 1; j >= 0; j--)
                common[i, j] = was[i] == now[j] ? common[i + 1, j + 1] + 1 : Math.Max(common[i + 1, j], common[i, j + 1]);
        var differ = new List<string>();
        for (int i = 0, j = 0; i < was.Length || j < now.Length;)
            if (i < was.Length && j < now.Length && was[i] == now[j]) { i++; j++; }
            else if (j == now.Length || i < was.Length && common[i + 1, j] >= common[i, j + 1]) differ.Add("- " + (i + 1) + ": " + was[i++]);
            else differ.Add("+ " + (j + 1) + ": " + now[j++]);
        return differ;
    }

    [Fact]
    public void Every_line_that_differs_is_reported()
    {
        Assert.Equal(new[] { "- 2: b", "+ 2: x", "- 5: e", "+ 6: f" }, Differences(new[] { "a", "b", "c", "d", "e", "g" }, new[] { "a", "x", "c", "d", "g", "f" }));
        Assert.Empty(Differences(new[] { "a" }, new[] { "a" }));
        Assert.Equal(new[] { "+ 1: a" }, Differences(new string[0], new[] { "a" }));
    }

    // A SETTING'S CONTROL SHOWS WHAT IT SETS. `cur.a = Slider("A", cur.b, ...)` compiles, and copies one setting over
    // another each time the window is drawn. The list would hold that too once somebody accepted it; this does not. So for
    // the window's own fields. What counts is what the control is handed, without its caption and tip and without the
    // condition of an `a ? b : c`; a local handed to it stands for the value it began with. Not seen: a result that goes
    // through a local first (`float bank = Slider(...); cur.turnBank = bank;`); the list alone holds those.
    [Fact]
    public void Every_setting_is_set_from_its_own_value()
    {
        var own = new HashSet<string>(Window.Value.Members.OfType<FieldDeclarationSyntax>().SelectMany(field => field.Declaration.Variables).Select(variable => variable.Identifier.ValueText));
        // a rectangle, a click or "something changed" is no value the person edits
        bool Edits(SyntaxNode node) => WindowOutline.IsControl(node) && !Regex.IsMatch(Text(((InvocationExpressionSyntax)node).Expression), @"\.(GetRect|GetControlRect|GetAspectRect|EndChangeCheck|Button|RepeatButton|DropdownButton)$");
        bool Names(SyntaxNode where, string setting) => Regex.IsMatch(Text(new Handed().Visit(where)), @"(?<![\w.])" + Regex.Escape(setting) + @"\b");
        bool Shows(SyntaxNode control, string setting) => ((InvocationExpressionSyntax)control).ArgumentList.Arguments.Any(argument => Names(argument, setting)
            || argument.DescendantNodes().OfType<IdentifierNameSyntax>().Any(word => control.Ancestors().OfType<MethodDeclarationSyntax>().First().DescendantNodes().OfType<VariableDeclaratorSyntax>()
                .Any(local => local.Identifier.ValueText == word.Identifier.ValueText && local.Initializer != null && Names(local.Initializer.Value, setting))));
        var settings = Window.Value.DescendantNodes().OfType<AssignmentExpressionSyntax>().Where(set => (Regex.IsMatch(Text(set.Left), @"^cur\.\w+$") || own.Contains(Regex.Match(Text(set.Left), @"^\w+").Value)) && set.Right.DescendantNodesAndSelf().Any(Edits)).ToArray();
        Assert.True(settings.Length > 30, "only " + settings.Length + " settings were found in the window: they are not being read as they should");
        var wrong = settings.Where(set => !set.Right.DescendantNodesAndSelf().Where(Edits).Any(control => Shows(control, Text(set.Left)))).Select(set => "line " + LineOf(set) + ": " + Text(set.Left) + " is set by a control that is not handed its value").ToArray();
        Assert.True(wrong.Length == 0, string.Join("\n", wrong) + "\nHand the control the setting it sets: with another value in it, drawing the window alone changes the setting.");
    }

    // What a control is handed as its value: no caption or tip, no condition of an `a ? b : c`.
    sealed class Handed : CSharpSyntaxRewriter
    {
        static SyntaxNode Nothing => SyntaxFactory.IdentifierName("_");
        public override SyntaxNode VisitObjectCreationExpression(ObjectCreationExpressionSyntax node) => Text(node.Type) == "GUIContent" ? Nothing : base.VisitObjectCreationExpression(node);
        public override SyntaxNode VisitInterpolatedStringExpression(InterpolatedStringExpressionSyntax node) => Nothing;
        public override SyntaxNode VisitConditionalExpression(ConditionalExpressionSyntax node) => base.VisitConditionalExpression(node.WithCondition(SyntaxFactory.IdentifierName("_")));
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
        // and files are swept, or copied, nowhere else in the method, by whatever name
        foreach (string once in new[] { "SweepAllOutputs", "CopyAllOutputs", "RemoveEntry" })
            Assert.Single(method.DescendantTokens(), token => token.ValueText == once);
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
        Assert.All(copying.Catches, one => Assert.True(one.Filter == null, "a `when` lets some failures of the undo copy out of the window unsaid: " + (one.Filter == null ? "" : Text(one.Filter))));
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
        // where in the row it happens: at the line itself, or at the call of the method it was cut out to
        var row = applied.Ancestors().OfType<MethodDeclarationSyntax>().First();
        SyntaxNode InRow(SyntaxNode node) => node.Ancestors().Contains(row) ? node : InRow(Call(Window.Value, node.Ancestors().OfType<MethodDeclarationSyntax>().First().Identifier.ValueText + "("));
        Assert.True(back.All(set => InRow(set).SpanStart < applied.SpanStart), "the list's choice is applied before Clone or Remove set it");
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
        int fileWide = Window.Value.SyntaxTree.GetRoot().DescendantTrivia(null, true).Where(trivia => trivia.SpanStart < Window.Value.SpanStart).Sum(trivia => trivia.IsKind(SyntaxKind.IfDirectiveTrivia) ? 1 : trivia.IsKind(SyntaxKind.EndIfDirectiveTrivia) ? -1 : 0);   // an #if round the whole file is no part's
        foreach (string name in drawing.Concat(Clicks))
        {
            var method = outline.Value.Method(name);
            bool click = Clicks.Contains(name);
            Assert.True(!method.Modifiers.Any(modifier => modifier.IsKind(SyntaxKind.PublicKeyword) || modifier.IsKind(SyntaxKind.InternalKeyword)), name + " is `" + method.Modifiers + "`: another class could draw it");
            Assert.True(!method.AttributeLists.Any(list => Text(list).Contains("Conditional")), name + " is [Conditional]: some builds would not call it");
            int open = 0, holds = 0;   // the #if still open where the method begins, and the directives inside it
            foreach (var trivia in method.SyntaxTree.GetRoot().DescendantTrivia(null, true).Where(trivia => trivia.SpanStart < method.Span.End))
            {
                bool begins = trivia.IsKind(SyntaxKind.IfDirectiveTrivia), ends = trivia.IsKind(SyntaxKind.EndIfDirectiveTrivia);
                if (trivia.SpanStart >= method.SpanStart) { if (begins || ends || trivia.IsKind(SyntaxKind.ElseDirectiveTrivia) || trivia.IsKind(SyntaxKind.ElifDirectiveTrivia)) holds++; }
                else open += begins ? 1 : ends ? -1 : 0;
            }
            Assert.True(open == fileWide && holds == 0, name + " stands in, or holds, an #if (at line " + LineOf(method) + "): some builds would not draw it");
            var named = Window.Value.DescendantTokens().Where(token => token.IsKind(SyntaxKind.IdentifierToken) && token.ValueText == name && token.Parent is SimpleNameSyntax && !(token.Parent.Parent is MemberAccessExpressionSyntax)).Select(token => token.Parent).ToArray();
            Assert.True(name == "OnGUI" ? named.Length == 0 : named.Length > 0, name + " is called " + named.Length + " times");
            foreach (var word in named)
            {
                string where = name + " at line " + LineOf(word);
                var caller = word.Ancestors().OfType<MemberDeclarationSyntax>().First();
                Assert.True(caller is MethodDeclarationSyntax from && drawing.Contains(from.Identifier.ValueText), where + " is not called from the drawing");
                Assert.True(!word.Ancestors().TakeWhile(node => node != caller).Any(node => node is AnonymousFunctionExpressionSyntax || node is LocalFunctionStatementSyntax), where + " is called from a lambda or a local function: it draws when that runs");
                Assert.True(word.Parent is InvocationExpressionSyntax call && (call.Parent is ExpressionStatementSyntax || click && call.Parent is IfStatementSyntax), where + " is not a statement of its own, so the list cannot follow it. A method that draws and hands back a value is not supported: let it return nothing and set the field itself");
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
        Assert.Equal(new[] { "switch n", "  case 1", "  default", "    GUILayout.Space(4)", "    break" }, Lines("int n; void OnGUI() { switch (n) { case 1: default: A(); break; } } void A() { GUILayout.Space(4); }"));
        Assert.Equal(new[] { "do, while on", "  GUILayout.Space(4)" }, Lines("void OnGUI() { do A(); while (on); } void A() { GUILayout.Space(4); }"));
        Assert.Equal(new[] { "try", "  using s = new GUILayout.HorizontalScope()", "    with wide = true by default", "    if wide", "      GUILayout.Space(4)", "catch Exception when on", "  Leave(1)" },
            Lines("void OnGUI() { try { using var s = new GUILayout.HorizontalScope(); A(); } catch (Exception) when (on) { Leave(1); } } void A(bool wide = true) { if (wide) GUILayout.Space(4); }"));
        Assert.Equal(new[] { "GUILayout.Space(Gap)", "constant Gap = 4f" }, Lines("const float Gap = 4f, Other = 5f; void OnGUI() { GUILayout.Space(Gap); }"));
        Assert.Equal(new[] { "GUILayout.Space(A)", "constant A = B + 1", "constant B = 4" }, Lines("const int B = 4; const int A = B + 1, Space = 9; void OnGUI() { GUILayout.Space(A); }"));
        // a text with values in it is not the same text without its $, and a word in a caption names no constant
        Assert.Equal(new[] { "GUILayout.Label(«{n} Go»)", "GUILayout.Label($«{n} Go»)" }, Lines("int n; const int Go = 1; void OnGUI() { GUILayout.Label(\"{n} Go\"); GUILayout.Label($\"{n} Go\"); }"));
        Assert.Equal(new[] { "with b = 2, a = 1, c = 3 by default", "GUILayout.Space(a)" }, Lines("void OnGUI() { A(b: 2, a: 1); } void A(int a, int b, int c = 3) { GUILayout.Space(a); }"));
        // a section that sets a parameter only it sees reads like the one method it was cut from, and does something else
        string cut = "void OnGUI() { int n = 1; A(n); if (n == 0) Leave(3); } void A(int n) { if (GUILayout.Button(\"Go\")) n = 0; }";
        Assert.Contains("A sets its parameter `n`", Assert.ThrowsAny<Exception>(() => Lines(cut)).Message);
        Assert.Contains("  n = 0", Lines(cut.Replace("A(n)", "A(ref n)").Replace("A(int n)", "A(ref int n)")));
        // below `until` only what draws or leaves, with every condition it stands under; what a click does there, whole
        var rest = new WindowOutline(WindowOutline.Parse("class W { bool on; int n; void OnGUI() { n = 1; n = 2; if (on) { n = 3; if (n > 1) return; else GUILayout.Space(4); } System.Func<int> f = () => { return 1; }; if (GUILayout.Button(\"Go\")) { n = 5; } A(); } void A() { n = 6; GUILayout.Space(7); } }", "W"), null, new Dictionary<string, string> { { "OnGUI", "n = 1" } }).Of("OnGUI");
        Assert.Equal(new[] { "if on", "  if n > 1", "    return (from OnGUI)", "  else", "    GUILayout.Space(4)", "GUILayout.Button(«Go»)", "  n = 5", "n = 6", "GUILayout.Space(7)" }, rest.Skip(2).Select(line => line.Substring(2)));
        Assert.Contains("LockStatement", Assert.ThrowsAny<Exception>(() => Lines("void OnGUI() { lock (this) { A(); } } void A() { GUILayout.Space(4); }")).Message);
        Assert.Equal(new[] { "GUILayout.Label(«a» + $… + …)" }, Lines("int n; void OnGUI() { GUILayout.Label(\"a\" + $\"{n}\" + \"c\"); }"));
        Assert.Equal(new[] { "GUILayout.Label(«a» + n + (on ? «b» : «») + …)" }, Lines("int n; void OnGUI() { GUILayout.Label(\"a\" + n + \"c\" + (on ? \"b\" : \"\")); }"));
    }
}
