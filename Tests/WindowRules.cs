using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Xunit;

// WHAT HOLDS FOR EVERY WINDOW THAT HAS A LIST (2026-12-31 in the Model Factory's tests, shared since 2027-01-01): it
// draws its list, its settings are set from their own values, and what draws is called where the list can follow it.
static class WindowRules
{
    static string Text(SyntaxNode node) => WindowOutline.Text(node);

    /// <summary>The window draws the list kept under <paramref name="listName"/>; if not, every line that differs, and where the new list is.</summary>
    public static void DrawsItsList(string fileName, string listName, string called, WindowOutline outline)
    {
        string kept = Path.Combine(Path.GetDirectoryName(Path.GetDirectoryName(WindowOutline.EditorFile(fileName))), "Tests", listName);
        string[] expected = File.Exists(kept) ? File.ReadAllText(kept).Replace("\r\n", "\n").TrimEnd('\n').Split('\n') : new string[0], actual = outline.Of("OnGUI");
        if (expected.SequenceEqual(actual)) return;
        string now = Path.Combine(AppContext.BaseDirectory, listName);
        File.WriteAllText(now, string.Join("\r\n", actual) + "\r\n");
        var differ = Differences(expected, actual);
        Assert.True(false, called + " draws something else than its list says: " + differ.Count + " lines differ (- the list, + the window).\n" + string.Join("\n", differ)
            + "\nIf ALL of these are changes you meant, copy\n  " + now + "\nover\n  " + kept);
    }

    /// <summary>Every line that is in one list and not in the other, in order, with its number in the list it stands in.</summary>
    public static List<string> Differences(string[] was, string[] now)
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

    // A SETTING'S CONTROL SHOWS WHAT IT SETS. `cur.a = Slider("A", cur.b, ...)` compiles, and copies one setting over
    // another each time the window is drawn. The list would hold that too once somebody accepted it; this does not. So for
    // the window's own fields, and for a result that goes through a local first (`bool now = Toggle(tip, a); if (now != a)
    // a = now;`). What counts is what the control is handed, without its caption and tip and without the condition of an
    // `a ? b : c`; a local handed to it stands for the value it began with. Not seen: a result that is worked on in
    // between (`v = Rounded(s); a = v;`); the list alone holds those.
    public static void EverySettingIsSetFromItsOwnValue(ClassDeclarationSyntax window, int atLeast)
    {
        var own = new HashSet<string>(window.Members.OfType<FieldDeclarationSyntax>().SelectMany(field => field.Declaration.Variables).Select(variable => variable.Identifier.ValueText));
        // a rectangle, a click or "something changed" is no value the person edits
        bool Edits(SyntaxNode node) => WindowOutline.IsControl(node) && !Regex.IsMatch(Text(((InvocationExpressionSyntax)node).Expression), @"\.(GetRect|GetControlRect|GetAspectRect|EndChangeCheck|Button|RepeatButton|DropdownButton)$");
        bool Names(SyntaxNode where, string setting) => Regex.IsMatch(Text(new Handed().Visit(where)), @"(?<![\w.])" + Regex.Escape(setting) + @"\b");
        MethodDeclarationSyntax Home(SyntaxNode node) => node.Ancestors().OfType<MethodDeclarationSyntax>().First();
        bool Shows(SyntaxNode control, string setting) => ((InvocationExpressionSyntax)control).ArgumentList.Arguments.Any(argument => Names(argument, setting)
            || new Handed().Visit(argument).DescendantNodes().OfType<IdentifierNameSyntax>().Any(word => Home(control).DescendantNodes().OfType<VariableDeclaratorSyntax>()
                .Any(local => local.Identifier.ValueText == word.Identifier.ValueText && local.Initializer != null && Names(local.Initializer.Value, setting))));
        // the controls a value comes from: those in it, or those that set the local it is
        SyntaxNode[] From(ExpressionSyntax value, SyntaxNode at) => !(value is IdentifierNameSyntax local) ? value.DescendantNodesAndSelf().Where(Edits).ToArray()
            : Home(at).DescendantNodes().Select(node => node is VariableDeclaratorSyntax made && made.Identifier.ValueText == local.Identifier.ValueText ? made.Initializer?.Value
                    : node is AssignmentExpressionSyntax set && Text(set.Left) == local.Identifier.ValueText ? set.Right : null)
                .Where(given => given != null).SelectMany(given => given.DescendantNodesAndSelf().Where(Edits)).ToArray();
        var settings = window.DescendantNodes().OfType<AssignmentExpressionSyntax>().Where(set => set.Ancestors().OfType<MethodDeclarationSyntax>().Any() && (Regex.IsMatch(Text(set.Left), @"^cur\.\w+$") || own.Contains(Regex.Match(Text(set.Left), @"^\w+").Value)))
            .Select(set => (set, controls: From(set.Right, set))).Where(one => one.controls.Length > 0).ToArray();
        Assert.True(settings.Length > atLeast, "only " + settings.Length + " settings were found in the window: they are not being read as they should");
        var wrong = settings.Where(one => !one.controls.Any(control => Shows(control, Text(one.set.Left)))).Select(one => "line " + LineOf(one.set) + ": " + Text(one.set.Left) + " is set by a control that is not handed its value").ToArray();
        Assert.True(wrong.Length == 0, string.Join("\n", wrong) + "\nHand the control the setting it sets: with another value in it, drawing the window alone changes the setting.");
    }

    // What a control is handed as its value: no caption or tip, no condition of an `a ? b : c`.
    sealed class Handed : CSharpSyntaxRewriter
    {
        static SyntaxNode Nothing => SyntaxFactory.IdentifierName("_");
        public override SyntaxNode VisitObjectCreationExpression(ObjectCreationExpressionSyntax node) => WindowOutline.Text(node.Type) == "GUIContent" ? Nothing : base.VisitObjectCreationExpression(node);
        public override SyntaxNode VisitInterpolatedStringExpression(InterpolatedStringExpressionSyntax node) => Nothing;
        public override SyntaxNode VisitConditionalExpression(ConditionalExpressionSyntax node) => base.VisitConditionalExpression(node.WithCondition(SyntaxFactory.IdentifierName("_")));
    }

    public static int LineOf(SyntaxNode node) => node.GetLocation().GetLineSpan().StartLinePosition.Line + 1;

    public static InvocationExpressionSyntax Call(SyntaxNode where, string starts)
    {
        var calls = where.DescendantNodes().OfType<InvocationExpressionSyntax>().Where(call => Text(call).StartsWith(starts, StringComparison.Ordinal)).ToArray();
        Assert.True(calls.Length == 1, calls.Length + " calls begin with `" + starts + "`, not one");
        return calls[0];
    }

    // The conditions a line stands under inside its method, the nearest first; "else: …" for the other branch.
    public static string[] Under(SyntaxNode node) =>
        node.Ancestors().TakeWhile(ancestor => !(ancestor is MemberDeclarationSyntax)).OfType<IfStatementSyntax>()
            .Where(choice => !choice.Condition.Span.Contains(node.Span)).Select(choice => (choice.Else != null && choice.Else.Span.Contains(node.Span) ? "else: " : "") + Text(choice.Condition)).ToArray();

    /// <summary>The conditions a line stands under, from its own method out to OnGUI, through the calls of the methods it was cut out to.</summary>
    public static string[] UnderInWindow(ClassDeclarationSyntax window, SyntaxNode node)
    {
        var method = node.Ancestors().OfType<MethodDeclarationSyntax>().First();
        if (method.Identifier.ValueText == "OnGUI") return Under(node);
        var calls = window.DescendantNodes().OfType<InvocationExpressionSyntax>().Where(call => call.Expression is IdentifierNameSyntax word && word.Identifier.ValueText == method.Identifier.ValueText).ToArray();
        return calls.Length == 1 ? Under(node).Concat(UnderInWindow(window, calls[0])).ToArray() : Under(node);
    }

    /// <summary>The method or property is in every build as the list shows it: not [Conditional], no #if round it or in it.</summary>
    public static void IsInEveryBuild(ClassDeclarationSyntax window, MemberDeclarationSyntax member, string name)
    {
        int fileWide = window.SyntaxTree.GetRoot().DescendantTrivia(null, true).Where(trivia => trivia.SpanStart < window.SpanStart).Sum(trivia => trivia.IsKind(SyntaxKind.IfDirectiveTrivia) ? 1 : trivia.IsKind(SyntaxKind.EndIfDirectiveTrivia) ? -1 : 0);   // an #if round the whole file is no part's
        Assert.True(!member.AttributeLists.Any(list => Text(list).Contains("Conditional")), name + " is [Conditional]: some builds would not call it");
        int open = 0, holds = 0;   // the #if still open where the method begins, and the directives inside it
        foreach (var trivia in member.SyntaxTree.GetRoot().DescendantTrivia(null, true).Where(trivia => trivia.SpanStart < member.Span.End))
        {
            bool begins = trivia.IsKind(SyntaxKind.IfDirectiveTrivia), ends = trivia.IsKind(SyntaxKind.EndIfDirectiveTrivia);
            if (trivia.SpanStart >= member.SpanStart) { if (begins || ends || trivia.IsKind(SyntaxKind.ElseDirectiveTrivia) || trivia.IsKind(SyntaxKind.ElifDirectiveTrivia)) holds++; }
            else open += begins ? 1 : ends ? -1 : 0;
        }
        Assert.True(open == fileWide && holds == 0, name + " stands in, or holds, an #if (at line " + LineOf(member) + "): some builds would do something else than the list says");
    }

    // WHAT DRAWS IS CALLED WHERE THE LIST CAN FOLLOW IT: as a statement of its own, from OnGUI or a method it draws with.
    // From anywhere else - a lambda, another event, a condition - or in builds that lack a symbol, it would draw or not
    // draw without a line in the list. A method named in `clicks` may also be the condition of an `if`.
    public static void WhatDrawsIsCalledAsAStatement(ClassDeclarationSyntax window, WindowOutline outline, string[] clicks)
    {
        var drawing = outline.Drawing;
        Assert.Contains("OnGUI", drawing);
        foreach (string name in drawing.Concat(clicks))
        {
            var method = outline.Method(name);
            bool click = clicks.Contains(name);
            Assert.True(!method.Modifiers.Any(modifier => modifier.IsKind(SyntaxKind.PublicKeyword) || modifier.IsKind(SyntaxKind.InternalKeyword) || modifier.IsKind(SyntaxKind.ProtectedKeyword) || modifier.IsKind(SyntaxKind.VirtualKeyword)), name + " is `" + method.Modifiers + "`: another class could draw it, or draw something else in its place");
            IsInEveryBuild(window, method, name);
            var named = window.DescendantTokens().Where(token => token.IsKind(SyntaxKind.IdentifierToken) && token.ValueText == name && token.Parent is SimpleNameSyntax && !(token.Parent.Parent is MemberAccessExpressionSyntax)).Select(token => token.Parent).ToArray();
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
        Assert.DoesNotContain(window.Modifiers, modifier => modifier.IsKind(SyntaxKind.PartialKeyword));   // the reader reads one file
    }
}
