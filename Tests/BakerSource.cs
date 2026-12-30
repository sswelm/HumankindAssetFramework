using System;
using System.IO;
using Xunit;

static class BakerSource
{
    public static string Main() => Read("UniversalBaker.cs");
    public static string StaticBake() => Read("UniversalBaker.StaticBake.cs");
    public static string AnimatedBake() => Read("UniversalBaker.AnimatedBake.cs");

    // For assertions that count or locate text across both bakes: what they share, the animated bake, the static bake. The
    // static bake stays last: EmpireFlagGlbTests looks for the last resize of an atlas and the static mask behind it.
    public static string ReadBoth() => Main() + Environment.NewLine + AnimatedBake() + Environment.NewLine + StaticBake();

    static string Read(string file)
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir != null && !File.Exists(Path.Combine(dir.FullName, "editor", "UniversalBaker.cs"))) dir = dir.Parent;
        Assert.True(dir != null, "could not find editor/UniversalBaker.cs above the test assembly");
        return File.ReadAllText(Path.Combine(dir.FullName, "editor", file));
    }
}
