using System;
using System.IO;
using System.Text.RegularExpressions;
using Xunit;

// THE BAKE CORE'S SOURCE, AS ONE TEXT (2026-12-28). The static bake was one method of UniversalBaker.cs, BuildInner, until
// that date; its stages are a file of their own now (UniversalBaker.StaticBake.cs). The tests that hold a line of the
// bake by its text - and the order of two such lines - read both files through here: the stages stand where the one
// method stood, right after BuildInner (which only starts them now), so "this line comes before that one" means what it
// meant. A line that declared a local which is a field now reads without its type (`chunks = ...`, not `var chunks = ...`).
static class BakerSource
{
    // UniversalBaker.cs with the static bake's stages where BuildInner's body was.
    public static string Read()
    {
        string main = File.ReadAllText(Path.Combine(EditorDir(), "UniversalBaker.cs"));
        var method = Regex.Match(main, @"(?ms)^    static BakeResult BuildInner\(.*?\)\s*\{.*?^    \}\r?\n");
        Assert.True(method.Success, "could not locate BuildInner in UniversalBaker.cs");
        int after = method.Index + method.Length;
        return main.Substring(0, after) + StaticBake() + main.Substring(after);
    }

    // The static bake alone: every stage of it, nothing of the animated bake.
    public static string StaticBake() => File.ReadAllText(Path.Combine(EditorDir(), "UniversalBaker.StaticBake.cs"));

    static string EditorDir()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir != null && !File.Exists(Path.Combine(dir.FullName, "editor", "UniversalBaker.cs"))) dir = dir.Parent;
        Assert.True(dir != null, "could not find editor/UniversalBaker.cs above the test assembly");
        return Path.Combine(dir.FullName, "editor");
    }
}
