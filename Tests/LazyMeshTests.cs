using System;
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
        LazyMeshes.Release(s);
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
