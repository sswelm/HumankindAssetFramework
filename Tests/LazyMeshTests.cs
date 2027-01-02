using System;
using System.IO;
using System.Linq;
using HumankindAssetFramework;
using Xunit;

// [Buffers] LoadOnFirstUse on engine-shaped records: who is held back, what a held skeleton is given in place of the
// game's Skeleton.Load, and when that ends. The hooks on the game's own classes: tools/lazy_meshes_game_drill.sh.
public class LazyMeshTests
{
    public struct Info { public string MeshName; public uint MeshIndex; }
    public class Skeleton
    {
        public int SkeletonId = -1;
        public Info[] skinnedMeshInfos = { new Info { MeshName = "Body" }, new Info { MeshName = "Body_B" } };
        public uint[] Numbers => skinnedMeshInfos.Select(i => i.MeshIndex).ToArray();
        // what compares equal is not what is the same: a destroyed Unity object equals null, and so each other
        public override bool Equals(object o) => o is Skeleton;
        public override int GetHashCode() => 1;
    }
    sealed class WithoutNumbers { public int SkeletonId = -1; public string[] skinnedMeshInfos = { "Body" }; }

    [Fact]
    public void A_held_skeleton_gets_its_number_and_no_mesh()
    {
        var s = new Skeleton();
        LazyMeshes.Registering(s, on: true);
        Assert.True(LazyMeshes.Skip(s, 41));
        Assert.Equal(41, s.SkeletonId);
        Assert.Equal(new uint[] { 0, 0 }, s.Numbers);
        LazyMeshes.Release(s);
    }

    [Fact]
    public void Mesh_numbers_left_from_an_earlier_layer_are_cleared_on_every_mesh()
    {
        var s = new Skeleton();
        s.skinnedMeshInfos[0].MeshIndex = 900; s.skinnedMeshInfos[1].MeshIndex = 901;
        LazyMeshes.Registering(s, on: true);
        Assert.True(LazyMeshes.Skip(s, 3));
        Assert.Equal(new uint[] { 0, 0 }, s.Numbers);
        Assert.Equal("Body_B", s.skinnedMeshInfos[1].MeshName);
        LazyMeshes.Release(s);
    }

    [Fact]
    public void With_the_setting_off_or_for_a_skeleton_nobody_registered_the_game_loads_it()
    {
        var off = new Skeleton(); LazyMeshes.Registering(off, on: false);
        Assert.False(LazyMeshes.Skip(off, 5));
        Assert.False(LazyMeshes.Skip(new Skeleton(), 5));
        Assert.Equal(-1, off.SkeletonId);
    }

    [Fact]
    public void One_models_unit_releases_that_model_only()
    {
        var a = new Skeleton(); var b = new Skeleton();
        LazyMeshes.Registering(a, on: true); LazyMeshes.Registering(b, on: true);
        Assert.True(LazyMeshes.Release(a));
        Assert.False(LazyMeshes.Skip(a, 1));
        Assert.True(LazyMeshes.Skip(b, 2));
        Assert.False(LazyMeshes.Release(a));   // the second pawn of the same model: nothing was waiting any more
        LazyMeshes.Release(b);
    }

    [Fact]
    public void A_model_whose_unit_appeared_is_not_held_again_by_the_next_registration()
    {
        var s = new Skeleton();
        LazyMeshes.Registering(s, on: true); LazyMeshes.Release(s);
        LazyMeshes.Registering(s, on: true);
        Assert.False(LazyMeshes.Skip(s, 7));
    }

    [Fact]
    public void When_the_layer_goes_with_its_game_the_models_seen_in_it_wait_again()
    {
        LazyMeshes.LayerGone();   // what the other tests stored
        var seen = new Skeleton(); var waiting = new Skeleton();
        LazyMeshes.Registering(seen, on: true); LazyMeshes.Registering(waiting, on: true); LazyMeshes.Release(seen);
        object layer = new object(); LazyMeshes.AwaitUpload(layer);
        Assert.Equal(1, LazyMeshes.LayerGone());   // the one that waited all along is not counted
        Assert.True(LazyMeshes.IsHeld(seen)); Assert.True(LazyMeshes.IsHeld(waiting));
        Assert.False(LazyMeshes.Awaits(layer));    // an upload that never came
        LazyMeshes.Registering(seen, on: true);    // the next game registers every model again
        Assert.True(LazyMeshes.Skip(seen, 3));
        Assert.True(LazyMeshes.Release(seen));     // its unit in the next game: a first use again
        LazyMeshes.Release(waiting); LazyMeshes.LayerGone(); LazyMeshes.Release(seen); LazyMeshes.Release(waiting);
    }

    [Fact]
    public void With_the_setting_off_the_end_of_the_layer_holds_nothing_back()
    {
        var s = new Skeleton();
        LazyMeshes.Registering(s, on: false); LazyMeshes.Release(s);
        Assert.Equal(0, LazyMeshes.LayerGone());
        Assert.False(LazyMeshes.IsHeld(s));
    }

    [Fact]
    public void Switching_the_setting_off_lets_go_of_a_held_model_at_the_next_registration()
    {
        var s = new Skeleton();
        LazyMeshes.Registering(s, on: true); LazyMeshes.Registering(s, on: false);
        Assert.False(LazyMeshes.Skip(s, 7));
    }

    [Fact]
    public void A_skeleton_of_another_shape_is_left_to_the_game()
    {
        var s = new WithoutNumbers();
        LazyMeshes.Registering(s, on: true);
        Assert.False(LazyMeshes.Skip(s, 7));
        Assert.Equal(-1, s.SkeletonId);
        Assert.False(LazyMeshes.IsHeld(s));   // the game stored it: the log and F8 must not count it as waiting
        Assert.False(LazyMeshes.Release(s));
    }

    // The two places the feature hangs on are inside methods that need the running game. Neither shows when it is wrong: a
    // model registered before it is held is stored at start, and one released after its fragments were read draws nothing.
    [Fact]
    public void A_model_is_held_before_it_is_registered_and_released_before_anything_reads_its_mesh_numbers()
    {
        InOrder("internal static void EnsureRegistered(", "bool onFirstUse = Plugin.LoadOnFirstUse?.Value ?? false;", "SetMember(e.skeleton, \"SkeletonId\", -1);", "LazyMeshes.Registering(e.skeleton, onFirstUse);", "reg.Invoke(animMgr, new[] { e.skeleton });");
        InOrder("internal static void RepointMatch(", "EnsureRegistered(animMgr);", "EnsureUploaded(e, animMgr);", "SetMember(addon, \"Skeleton\", e.skeleton);",
                "ReloadFragments(addon, animMgr, e.skeleton, e);", "InjectHandProp(addon, animMgr, e.skeleton, e);", "InjectExtraMeshFragments(addon, animMgr, e.skeleton, e);");
        string upload = Body("internal static void EnsureUploaded(");
        Assert.DoesNotContain("return", upload.Substring(0, upload.IndexOf("LazyMeshes.Release(", StringComparison.Ordinal)));
        InOrder("internal static void EnsureUploaded(", "LazyMeshes.Release(e.skeleton);", "return;", "\"LoadIFN\"");
    }

    // Faults the tests and the drill let through when they were planted (2027-01-01): the setting not asked (the first line above), and on by default.
    [Fact]
    public void The_setting_is_off_by_default()
        => Assert.Contains("LoadOnFirstUse      = Config.Bind(\"Buffers\", \"LoadOnFirstUse\", false,", CodeOf("Plugin.cs"));

    // ...and two more: F8 and the smoke test not saying that models wait, so a fill of 42 % reads as the whole pack's.
    [Fact]
    public void F8_and_the_smoke_test_ask_how_many_models_wait()
    {
        Assert.Contains("if (LazyMeshes.HeldCount > 0) lines.Add(", CodeOf("Patches", "UniversalInject.PropsBudget.cs"));
        Assert.Contains("ModelsWaiting = LazyMeshes.HeldCount", CodeOf("Patches", "UniversalInject.SmokeTest.cs"));
    }

    static string CodeOf(params string[] file)
    {
        var dir = AppDomain.CurrentDomain.BaseDirectory;
        while (dir != null && !File.Exists(Path.Combine(dir, "Plugin.cs"))) dir = Path.GetDirectoryName(dir);
        Assert.NotNull(dir);
        return string.Join("\n", File.ReadAllLines(Path.Combine(new[] { dir }.Concat(file).ToArray()))
            .Select(l => { int c = l.IndexOf("//", StringComparison.Ordinal); return c < 0 ? l : l.Substring(0, c); }));
    }

    static string Body(string method)
    {
        string code = CodeOf("Patches", "UniversalInject.Inject.cs");
        int start = code.IndexOf(method, StringComparison.Ordinal);
        Assert.True(start >= 0, "method not found: " + method);
        int end = code.IndexOf("\n        }", start, StringComparison.Ordinal);   // the method's own closing brace
        return code.Substring(start, end - start);
    }

    static void InOrder(string method, params string[] calls)
    {
        string body = Body(method);
        int from = 0;
        foreach (var call in calls)
        {
            int at = body.IndexOf(call, from, StringComparison.Ordinal);
            Assert.True(at >= 0, method + " no longer has, in this order: " + string.Join("  ->  ", calls) + "   (missing or too early: " + call + ")");
            from = at + call.Length;
        }
    }

    [Fact]
    public void An_upload_is_counted_once_and_only_for_the_layer_that_took_the_models()
    {
        object pawns = new object(), buildings = new object();
        LazyMeshes.AwaitUpload(pawns); LazyMeshes.AwaitUpload(pawns);
        Assert.Equal(0, LazyMeshes.Uploaded(buildings));
        Assert.Equal(2, LazyMeshes.Uploaded(pawns));
        Assert.Equal(0, LazyMeshes.Uploaded(pawns));
        Assert.False(LazyMeshes.Awaits(null));
    }
}
