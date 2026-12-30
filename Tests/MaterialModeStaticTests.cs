using System;
using System.IO;
using System.Text.RegularExpressions;
using Xunit;

// The unit test project runs outside Unity, so these checks cover how the editor wires Material mode to the bake path.
public class MaterialModeStaticTests
{
    [Fact]
    public void The_static_bake_does_not_read_the_material_mode_and_the_animated_bake_does()
    {
        string baker = BakerSource.Main();
        // (the animated bake is a file of its own since 2026-12-30)
        Assert.Matches(@"\bmultiMat = [^;]*\bcfg\.materialMode\b[^;]*;", BakerSource.AnimatedBake());
        // If this fails because a static single-texture path was added: re-enable the Factory's control for static models.
        // (the static bake is a file of its own since 2026-12-28: every stage of it, and BuildInner, which starts them)
        Assert.DoesNotContain("cfg.materialMode", BakeBody(baker, "BuildInner"));
        string staticBake = BakerSource.StaticBake();
        Assert.Contains("BakeResult? ExtractSource()", staticBake);   // the file read IS the bake
        Assert.DoesNotContain("cfg.materialMode", staticBake);
    }

    [Fact]
    public void The_factory_material_mode_uses_the_form_and_saved_animation_state()
    {
        string window = File.ReadAllText(Path.Combine(RepoRoot(), "editor", "ModelFactoryWindow.cs"));
        Assert.Matches(@"var\s+savedEntry\s*=\s*FindSavedEntry\(saved\);\s*" +
            @"bool\s+bakeAnimated\s*=\s*cur\.animated\s*\|\|\s*\(savedEntry\s*!=\s*null\s*&&\s*" +
            @"\(savedEntry\.animated\s*\|\|\s*LooksAnimated\(savedEntry\)\)\);", window);
        const string popup = @"cur\.materialMode\s*=\s*\(MaterialMode\)\s*EditorGUILayout\.EnumPopup\(";
        Assert.Single(Regex.Matches(window, popup));
        Assert.Matches(@"using\s*\(new EditorGUI\.DisabledScope\(!bakeAnimated\)\)\s*" + popup +
            @"\s*bakeAnimated\s*\?\s*AnimatedMaterialModeLabel\s*:\s*StaticMaterialModeLabel,\s*cur\.materialMode\);", window);
        Assert.Contains("new GUIContent(\"Material mode (animated bakes only)\"", window);
    }

    static string BakeBody(string source, string method)
    {
        var match = Regex.Match(source, @"(?ms)^    static BakeResult " + method + @"\(.*?\)\s*\{(?<body>.*?)^    \}");
        Assert.True(match.Success, $"Could not locate {method} in UniversalBaker.cs");
        return match.Groups["body"].Value;
    }

    static string RepoRoot()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir != null && !File.Exists(Path.Combine(dir.FullName, "editor", "UniversalBaker.cs"))) dir = dir.Parent;
        Assert.NotNull(dir);
        return dir.FullName;
    }
}
