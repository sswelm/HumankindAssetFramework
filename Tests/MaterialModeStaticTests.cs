using System;
using System.IO;
using Xunit;

// Material mode is an ANIMATED-bake setting. 2026-12-19: a user baked a static galleon in Single and in Multi, saw no
// difference and took it for a texture fault. The Factory now greys the control out on a static model. These tests pin
// both halves of that, from the sources: the premise (the static bake does not read the setting) and the window's answer.
public class MaterialModeStaticTests
{
    [Fact]
    public void The_static_bake_does_not_read_the_material_mode_and_the_animated_bake_does()
    {
        string baker = File.ReadAllText(Path.Combine(RepoRoot(), "editor", "UniversalBaker.cs"));
        int animated = baker.IndexOf("static BakeResult BuildAnimatedInner(BakeConfig cfg)", StringComparison.Ordinal);
        int still = baker.IndexOf("static BakeResult BuildInner(BakeConfig cfg,", StringComparison.Ordinal);
        Assert.True(animated > 0 && still > animated, "the animated bake is expected above the static bake in UniversalBaker.cs");
        Assert.Contains("cfg.materialMode", baker.Substring(animated, still - animated));
        // If this fails because a static single-texture path was added: re-enable the Factory's control for static models.
        Assert.DoesNotContain("materialMode", baker.Substring(still));
    }

    [Fact]
    public void The_factory_greys_the_material_mode_out_on_a_static_model_and_says_why_in_the_label()
    {
        string window = File.ReadAllText(Path.Combine(RepoRoot(), "editor", "ModelFactoryWindow.cs")).Replace("\r\n", "\n");
        int scope = window.IndexOf("using (new EditorGUI.DisabledScope(!cur.animated))\n            cur.materialMode = (MaterialMode)EditorGUILayout.EnumPopup(cur.animated", StringComparison.Ordinal);
        Assert.True(scope > 0, "the Material mode popup is expected inside a scope disabled for a static model");
        string control = window.Substring(scope, window.IndexOf("cur.materialMode);", scope, StringComparison.Ordinal) - scope);
        Assert.Contains("new GUIContent(\"Material mode (animated bakes only)\"", control);
        Assert.Contains("a static bake does not read this setting", control);
        // one popup only: no second, always-enabled copy of the control
        Assert.Equal(window.IndexOf("EditorGUILayout.EnumPopup(cur.animated", StringComparison.Ordinal),
            window.LastIndexOf("cur.materialMode = (MaterialMode)EditorGUILayout.EnumPopup(", StringComparison.Ordinal) + "cur.materialMode = (MaterialMode)".Length);
    }

    static string RepoRoot()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir != null && !File.Exists(Path.Combine(dir.FullName, "editor", "UniversalBaker.cs"))) dir = dir.Parent;
        Assert.NotNull(dir);
        return dir.FullName;
    }
}
