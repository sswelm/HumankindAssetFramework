using System;
using System.Collections.Generic;
using System.Linq;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Xunit;

// THE ANIMATION LAB'S WINDOW (2027-01-01). What it draws is held as a list, Tests/AnimationLabWindow.outline.txt, as the
// Model Factory's is (ModelFactoryGuiTests.cs says how to change a window that has one; WindowOutline.cs how the list is
// made and what it leaves out).
public class AnimationLabGuiTests
{
    const string FileName = "AnimationLabWindow.cs";
    static readonly string[] Clicks = { };

    static readonly Lazy<ClassDeclarationSyntax> Window = new Lazy<ClassDeclarationSyntax>(() => WindowOutline.Read(FileName, "AnimationLabWindow"));
    static readonly Lazy<WindowOutline> outline = new Lazy<WindowOutline>(() => new WindowOutline(Window.Value, Clicks,
        new Dictionary<string, string> { { "DrawFitPreview", "if (fitPRU == null) " } }));   // after it: the 3D picture

    [Fact]
    public void The_window_draws_the_controls_of_its_list_in_that_order() =>
        WindowRules.DrawsItsList(FileName, "AnimationLabWindow.outline.txt", "the Animation Lab window", outline.Value);

    [Fact]
    public void Every_setting_is_set_from_its_own_value() => WindowRules.EverySettingIsSetFromItsOwnValue(Window.Value, 25);

    [Fact]
    public void What_draws_is_a_private_method_called_as_a_statement_of_the_drawing() => WindowRules.WhatDrawsIsCalledAsAStatement(Window.Value, outline.Value, Clicks);

    static string Text(SyntaxNode node) => WindowOutline.Text(node);
    static string Home(SyntaxNode node) => node.Ancestors().OfType<MethodDeclarationSyntax>().FirstOrDefault()?.Identifier.ValueText;   // null: in no method
    static string At(SyntaxNode node) => "line " + WindowRules.LineOf(node) + ": ";
    static IEnumerable<IdentifierNameSyntax> Named(string name) => Window.Value.DescendantNodes().OfType<IdentifierNameSyntax>().Where(word => word.Identifier.ValueText == name);
    // the settings a piece of code names, and those it sets
    static string[] Settings(SyntaxNode where) => where.DescendantNodesAndSelf().OfType<MemberAccessExpressionSyntax>().Where(name => Text(name.Expression) == "cur").Select(Text).Distinct().ToArray();
    static string[] Sets(SyntaxNode where) => where.DescendantNodesAndSelf().OfType<AssignmentExpressionSyntax>().Select(set => Text(set.Left)).Where(name => name.StartsWith("cur.", StringComparison.Ordinal)).ToArray();
    static string Few(int found, string what) => "only " + found + " " + what + " were found: either most are gone, or this test no longer sees them";

    // THE WIDTH OF THE CAPTIONS IS ONE NUMBER FOR THE WHOLE EDITOR. OnGUI sets it for this window; a row that needs another
    // one borrows it, and a row that does not give it back narrows every caption drawn after it.
    [Fact]
    public void A_row_that_borrows_the_caption_width_gives_it_back()
    {
        const string width = "EditorGUIUtility.labelWidth";
        bool Keeps(VariableDeclaratorSyntax local) => local.Initializer != null && Text(local.Initializer.Value) == width;
        // giving back is setting it from a local that began as the width; anything else borrows
        bool GivesBack(AssignmentExpressionSyntax set) => set.Right is IdentifierNameSyntax kept && Window.Value.DescendantNodes().OfType<VariableDeclaratorSyntax>()
            .Any(local => local.Identifier.ValueText == kept.Identifier.ValueText && Home(local) == Home(set) && Keeps(local));
        var borrowed = Window.Value.DescendantNodes().OfType<AssignmentExpressionSyntax>().Where(set => Text(set.Left) == width && !GivesBack(set) && Home(set) != "OnGUI").ToArray();
        Assert.True(borrowed.Length >= 4, Few(borrowed.Length, "rows that borrow the width"));
        foreach (var set in borrowed)
        {
            Assert.True(set.Parent.Parent is BlockSyntax, At(set) + "the width is set under a condition without braces. Put keeping it, setting it and giving it back in one { }");
            var statements = ((BlockSyntax)set.Parent.Parent).Statements;
            int at = statements.IndexOf((StatementSyntax)set.Parent);
            string kept = statements.Take(at).OfType<LocalDeclarationStatementSyntax>().SelectMany(local => local.Declaration.Variables).LastOrDefault(Keeps)?.Identifier.ValueText;
            Assert.True(kept != null, At(set) + "the width it replaces is not kept first, in the same { }");
            string back = width + " = " + kept + ";";
            var between = statements.Skip(at + 1).TakeWhile(statement => Text(statement) != back && !(statement is TryStatementSyntax tried && tried.Finally != null && tried.Finally.Block.Statements.Any(last => Text(last) == back))).ToArray();
            Assert.True(at + 1 + between.Length < statements.Count, At(set) + "the width is not given back in the same { }");
            Assert.True(!between.Any(statement => statement.DescendantNodesAndSelf().Any(node => node is ReturnStatementSyntax)), At(set) + "a return leaves with the borrowed width");
        }
    }

    // A LOCKED ENTRY IS ONE SEEN TO BE RIGHT IN THE GAME ("Lock bake"): nothing in this window bakes it. Greyed out stops a
    // click and nothing else, so the click has to be the only thing that starts a bake.
    [Fact]
    public void A_bake_starts_from_its_button_alone_and_not_while_the_entry_is_locked()
    {
        // named once in any form (a call, `this.DoBake`, a delegate), and what it bakes with is named nowhere else
        var named = Named("DoBake").ToArray();
        Assert.True(named.Length == 1, "DoBake is named " + named.Length + " times (" + string.Join("; ", named.Select(At)) + "), not once by its button");
        Assert.Equal("DoBake", Home(Assert.Single(Named("BuildAnimated"))));
        var click = named[0].Ancestors().OfType<IfStatementSyntax>().FirstOrDefault()?.Condition as InvocationExpressionSyntax;
        Assert.True(click != null && Text(click.Expression) == "GUILayout.Button", At(named[0]) + "a bake starts from something else than a click on its button alone");
        ExpressionSyntax Plain(ExpressionSyntax value) => value is ParenthesizedExpressionSyntax round ? Plain(round.Expression)
            : value is IdentifierNameSyntax word && click.Ancestors().OfType<MethodDeclarationSyntax>().First().DescendantNodes().OfType<VariableDeclaratorSyntax>().FirstOrDefault(local => local.Identifier.ValueText == word.Identifier.ValueText)?.Initializer is EqualsValueClauseSyntax made ? Plain(made.Value) : value;
        IEnumerable<string> AnyOf(ExpressionSyntax value) => Plain(value) is BinaryExpressionSyntax either && either.OperatorToken.Text == "||" ? AnyOf(either.Left).Concat(AnyOf(either.Right)) : new[] { Text(Plain(value)) };
        var greyed = click.Ancestors().OfType<UsingStatementSyntax>().Select(use => use.Expression).OfType<ObjectCreationExpressionSyntax>().Where(made => Text(made.Type) == "EditorGUI.DisabledScope").SelectMany(made => AnyOf(made.ArgumentList.Arguments[0].Expression)).ToArray();
        Assert.True(greyed.Contains("cur.bakeLocked"), At(click) + "the button is greyed when " + (greyed.Length == 0 ? "never" : string.Join(" or ", greyed)) + ", not whenever cur.bakeLocked");
    }

    // A CLIP ROW IS HANDED ITS SETTING TWICE, to read and to write, and a Pick button writes what its own row shows. With
    // two names the row shows one setting and changes another. (Rule 2 sees a control's own value, not these lambdas.)
    [Fact]
    public void A_clip_row_and_a_Pick_button_change_the_setting_they_show()
    {
        var rows = Window.Value.DescendantNodes().OfType<InvocationExpressionSyntax>().Where(call => Text(call.Expression) == "ClipRow").ToArray();
        Assert.True(rows.Length >= 5, Few(rows.Length, "clip rows"));
        foreach (var row in rows)
        {
            var shown = Settings(row.ArgumentList.Arguments[2]); var changed = row.ArgumentList.Arguments[3];
            Assert.True(shown.Length == 1 && Settings(changed).SequenceEqual(shown) && Sets(changed).SequenceEqual(shown), At(row) + "a clip row shows " + string.Join(", ", shown) + " and has `" + Text(changed) + "` to set it");
        }
        var picks = Window.Value.DescendantNodes().OfType<LambdaExpressionSyntax>().Where(lambda => outline.Value.Drawing.Contains(Home(lambda)) && Sets(lambda).Length > 0
            && !lambda.Ancestors().OfType<InvocationExpressionSyntax>().Any(call => Text(call.Expression) == "ClipRow")).ToArray();
        Assert.True(picks.Length >= 3, Few(picks.Length, "buttons that set something later"));
        foreach (var pick in picks)
        {
            var row = pick.Ancestors().OfType<UsingStatementSyntax>().FirstOrDefault(use => use.Expression != null && Text(use.Expression).Contains("HorizontalScope("));
            var shown = row == null ? new string[0] : row.DescendantNodes().OfType<AssignmentExpressionSyntax>().Where(set => !set.Ancestors().OfType<LambdaExpressionSyntax>().Any()).SelectMany(Sets).ToArray();
            var other = Settings(pick).Except(shown).ToArray();
            Assert.True(other.Length == 0, At(pick) + "a button works with " + string.Join(", ", other) + (shown.Length == 0 ? " and shares its row with no field" : " beside a field for " + string.Join(", ", shown)));
        }
    }

    // A SAVE STARTS FROM THE ENTRY AS IT IS IN THE REGISTRY and takes over from the form what RebaseOnRegistry names. A
    // setting drawn here (or filled in by Auto-detect) and missing there goes back to its old value at the next save. Each is
    // taken over once and always; only the model file has a condition. "Disable override" goes by SharedSwitchRules, which
    // has tests of its own.
    [Fact]
    public void A_save_keeps_every_setting_the_window_draws()
    {
        var set = outline.Value.Drawing.Concat(new[] { "AutoDetect" }).SelectMany(name => Sets(outline.Value.Method(name))).Distinct().Where(name => name != "cur.disabled").ToArray();
        Assert.True(set.Length >= 50, Few(set.Length, "settings"));
        var rebase = outline.Value.Method("RebaseOnRegistry");
        var given = rebase.DescendantNodes().OfType<AssignmentExpressionSyntax>().ToArray();
        foreach (string name in set)
        {
            var takes = given.Where(one => Text(one.Left) == name).ToArray();
            Assert.True(takes.Length == 1 && Text(takes[0].Right) == "mine." + name.Substring(4) && (takes[0].Parent.Parent == rebase.Body || name == "cur.modelFile"),
                "RebaseOnRegistry has to hold `" + name + " = mine." + name.Substring(4) + ";` once and under no condition; it sets it " + takes.Length + " times" + (takes.Length == 0 ? ", so a save puts the old value back" : ": " + string.Join("; ", takes.Select(Text))));
        }
    }
}
