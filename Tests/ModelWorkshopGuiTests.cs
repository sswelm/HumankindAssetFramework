using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Xunit;

// THE MODEL CUTTER'S AND THE MODEL FUSER'S WINDOW (2027-01-01): one class draws both, and `Fusing` says which it is. What
// it draws is held as a list, Tests/ModelWorkshopWindow.outline.txt, as the Model Factory's is (ModelFactoryGuiTests.cs
// says how to change a window that has one; WindowOutline.cs how the list is made and what it leaves out).
public class ModelWorkshopGuiTests
{
    const string FileName = "ModelWorkshopWindow.cs";
    // listed where they are called: the merge row, which also answers whether its value was changed; what a changed file or
    // setting does to the rows; and the keys
    static readonly string[] Clicks = { "MergePctField", "RecountOrDropTheRows", "HandleMarkKeys" };
    // listed after the drawing: which rows are shown, where the highlight goes when its row is not, what a mark changes, what
    // the lines and captions say, and whether the rows still describe the file
    static readonly string[] Helpers = { "Centre", "PassesFilters", "PartHiddenByView", "FlatOk", "ResetFilters", "AdvanceIfHidden", "AssignFuseGroup", "GroupName", "SetGroupName",
        "DropRowsIfTheFileChanged", "RowsDescribeTheFile", "MergeTypingPending", "CutModeActive", "SelectRow", "RevealRow", "ExitCutMode", "MarkTinyPartsForDeletion", "LooseOf", "SizeOf", "ZfightGroupsInUse", "UnseenGroupsInUse",
        "SamePath", "TookFbx", "SyncFbxPicks", "LoadSavedGroups" };
    // named in the list and not shown in it: what a button sets going, the marks files, and the picture
    static readonly string[] OnlyNamed = { "Analyze", "ApplyFuseSidecar", "ApplyMarksSidecar", "BuildFlatShareIFN", "CutBaseDir", "DestroyPreview", "DoPlaneCut", "EnterCutMode", "FbxPicksStamp", "FlipPreviewX",
        "FuseMarked", "FuseSidecarPath", "Fusing", "HandlePreviewInput", "MarksSidecarPath", "Probe", "SetInstVisible", "SplitChecked", "StampOf", "UpdateCutPartition",
        "UpdatePreviewVisibility", "WrappedButton", "WriteFuseSidecar", "WriteMarksSidecar" };

    static readonly Lazy<ClassDeclarationSyntax> Window = new Lazy<ClassDeclarationSyntax>(() => WindowOutline.Read(FileName, "ModelWorkshopWindow"));
    static readonly Lazy<WindowOutline> outline = new Lazy<WindowOutline>(() => new WindowOutline(Window.Value, Clicks,
        new Dictionary<string, string> { { "RenderPreview", "if (pru == null " } }, Helpers));   // after it: the 3D picture
    static string Text(SyntaxNode node) => WindowOutline.Text(node);

    [Fact]
    public void The_window_draws_the_controls_of_its_list_in_that_order() =>
        WindowRules.DrawsItsList(FileName, "ModelWorkshopWindow.outline.txt", "the Model Workshop window", outline.Value);

    [Fact]
    public void Every_setting_is_set_from_its_own_value() => WindowRules.EverySettingIsSetFromItsOwnValue(Window.Value, 25);

    [Fact]
    public void What_draws_is_a_private_method_called_as_a_statement_of_the_drawing() => WindowRules.WhatDrawsIsCalledAsAStatement(Window.Value, outline.Value, Clicks);

    // A method that decides what is drawn and is in neither table could be turned round without a line in the list.
    [Fact]
    public void What_the_list_names_and_does_not_show_is_named_here()
    {
        string[] now = outline.Value.OnlyNamed();
        Assert.True(OnlyNamed.SequenceEqual(now), "the list names methods of the window without showing what they do. New: " + string.Join(", ", now.Except(OnlyNamed)) + "; gone: " + string.Join(", ", OnlyNamed.Except(now))
            + ".\nOne that decides what is drawn, or what a mark or a click changes in the rows, belongs in `Helpers` (and then in the list); one that only sets work going, in `OnlyNamed`.");
        foreach (string helper in Helpers) WindowRules.IsInEveryBuild(Window.Value, outline.Value.Member(helper), helper);
    }

    static IEnumerable<InvocationExpressionSyntax> CallsOf(params string[] names) =>
        Window.Value.DescendantNodes().OfType<InvocationExpressionSyntax>().Where(call => names.Contains(Text(call.Expression)));
    static string In(SyntaxNode node) => node.Ancestors().OfType<MethodDeclarationSyntax>().First().Identifier.ValueText;

    // THE ROWS NAME PARTS OF THE FILE THAT WAS PROBED, by their numbers in it. Written to a file that has changed since,
    // the marks fall on other parts. So what writes by the rows asks RowsDescribeTheFile first, in the same click. That
    // question is itself in the list (`Helpers`).
    [Fact]
    public void What_writes_by_the_rows_first_asks_whether_they_still_describe_the_file()
    {
        // the three buttons that write a model: refused before anything else is done
        foreach (string write in new[] { "SplitChecked", "FuseMarked", "DoPlaneCut" })
        {
            var first = outline.Value.Method(write).Body.Statements.First(statement => !(statement is LocalDeclarationStatementSyntax local && local.IsConst));
            Assert.Matches(@"^if \(!RowsDescribeTheFile\([^()]+\)\) return;$", Text(first));
            Assert.Single(CallsOf(write));   // its button, and nothing else
        }
        // and no other method writes a file, but those that write the marks and groups (below) and a new model's report
        var writers = Window.Value.DescendantNodes().OfType<InvocationExpressionSyntax>().Where(call => Regex.IsMatch(Text(call.Expression), @"^(System\.IO\.)?File\.(Write|Append|Create|Open(?!Read|Text)|Copy|Move|Replace)|Atomic|^PublishWorkshopOutput$|^new FileStream")).Select(In).Distinct().OrderBy(name => name, StringComparer.Ordinal);
        Assert.Equal("ApplyDeletionsTo CommitOutputSidecars DoPlaneCut FuseMarked PublishWorkshopOutput SplitChecked StageOutputSidecars WriteFuseSidecar WriteMarksSidecar", string.Join(" ", writers));
        // the buttons that write the marks beside the source, Load groups, and the tiny parts. Load marks does not ask, and
        // never did: what it reads lands in the window's rows alone
        var asks = CallsOf("WriteMarksSidecar", "WriteFuseSidecar", "LoadSavedGroups", "MarkTinyPartsForDeletion")
            .Where(call => !new[] { "SplitChecked", "FuseMarked", "DoPlaneCut", "Analyze" }.Contains(In(call))).ToArray();
        Assert.Equal(new[] { "LoadSavedGroups", "MarkTinyPartsForDeletion", "WriteFuseSidecar", "WriteMarksSidecar", "WriteMarksSidecar" }, asks.Select(call => Text(call.Expression)).OrderBy(name => name, StringComparer.Ordinal));
        Assert.All(asks, call => Assert.Matches(@"(^|^(?!.*\|\|).* && )RowsDescribeTheFile\(""[^""]*""\)$", WindowRules.UnderInWindow(Window.Value, call).First()));
    }

    // TWO WINDOWS ARE THIS CLASS. Each says which it is and opens itself; what it drew besides would be in no list.
    [Fact]
    public void The_Cutter_and_the_Fuser_only_say_which_they_are()
    {
        foreach (var (name, fusing) in new[] { ("ModelFuserWindow", "true"), ("ModelSplitterWindow", "false") })
        {
            var one = WindowOutline.Read(name + ".cs", name);
            Assert.Equal("ModelWorkshopWindow", Text(Assert.Single(one.BaseList.Types).Type));
            Assert.Equal(new[] { "Fusing", "Open" }, one.Members.Select(member => member is MethodDeclarationSyntax method ? method.Identifier.ValueText : member is PropertyDeclarationSyntax property ? property.Identifier.ValueText : Text(member)).OrderBy(member => member, StringComparer.Ordinal));
            Assert.Equal(fusing, Text(one.Members.OfType<PropertyDeclarationSyntax>().Single().ExpressionBody.Expression));
            string title = fusing == "true" ? "Model Fuser" : "Model Cutter";   // the class keeps its first name: Unity finds a saved window by it
            Assert.Equal("[MenuItem(\"Tools/HAF/" + title + "\")] static void Open() => GetWindow<" + name + ">(\"" + title + "\");", Text(one.Members.OfType<MethodDeclarationSyntax>().Single()));
        }
    }

    // IMGUI DRAWS A WINDOW TWICE, and counts its controls the first time (Layout). Rows that change in between are an
    // error in the console and a click on the wrong row: so they change on a click, on the Layout pass, or after the pass.
    [Fact]
    public void The_rows_change_only_on_a_click_or_on_the_Layout_pass()
    {
        var changes = CallsOf("Probe", "Analyze", "TookFbx").Concat<SyntaxNode>(Window.Value.DescendantNodes().OfType<InvocationExpressionSyntax>().Where(call => Regex.IsMatch(Text(call.Expression), @"^rows\.(Clear|Add|AddRange|Insert|InsertRange|Remove\w*|Sort|Reverse)$")))
            .Concat(Window.Value.DescendantNodes().OfType<AssignmentExpressionSyntax>().Where(set => Text(set.Left) == "rows")).Where(call => !new[] { "Probe", "Analyze", "DropRowsIfTheFileChanged", "TookFbx" }.Contains(In(call))).ToArray();
        Assert.Equal(9, changes.Length);   // the three of TookFbx are the converter's, which answers after the pass
        Assert.All(changes, call => Assert.True(call.Ancestors().OfType<AnonymousFunctionExpressionSyntax>().Any()
            || WindowRules.UnderInWindow(Window.Value, call).Any(condition => !condition.StartsWith("else", StringComparison.Ordinal) && (condition.Contains("GUILayout.Button(") || !condition.Contains("||") && Regex.IsMatch(condition, @"(^|&& )Event\.current\.type == EventType\.Layout( &&|$)"))),
            "line " + WindowRules.LineOf(call) + ": " + Text(call) + " changes the rows in the middle of a pass"));
        // and the check at the top of OnGUI, which drops them when the file was rewritten, leaves on every other pass
        Assert.Equal("if (Event.current != null && Event.current.type != EventType.Layout) return;", Text(outline.Value.Method("DropRowsIfTheFileChanged").Body.Statements[0]));
        Assert.Equal("DropRowsIfTheFileChanged();", Text(outline.Value.Method("OnGUI").Body.Statements[0]));
    }
}
