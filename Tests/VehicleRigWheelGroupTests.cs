using System;
using System.Collections.Generic;
using System.Linq;
using Xunit;

/// <summary>The Vehicle Lab's Wheel parts setting (vehicle_rig.py's tagged argument <c>wheelgroup=part</c>, 2026-12-14; a battering
/// ram whose front wheels orbited its rear axle). The expectations come from the INPUT, not from the code: two axles, each one part
/// with both its wheels, 1.0 apart and 0.52 thick, are two wheels - each turns about its own centre - although they stand closer
/// together than 3/4 of their length, which is what the grouping by distance measures. The drill (tools/vehiclerig_drill.sh,
/// fx_r_wheel_group*) holds the same branches against Blender.</summary>
public class VehicleRigWheelGroupTests
{
    const string Tag = "wheelgroup=part";

    // Blender's frame (glTF x, -z, y): the rear axle at y -0.5, the front at y +0.5, both 0.26 above the ground, long along X
    static readonly float[] RearCentre = { 0f, -0.5f, 0.26f }, FrontCentre = { 0f, 0.5f, 0.26f };

    [Fact]
    public void By_distance_two_axles_closer_than_they_are_long_turn_about_one_centre()
    {
        // the defect as reported, held as what the default still does (a wheel in shards relies on it)
        var s = Stages(RamModel(), RamArgs());
        Assert.Equal(new[] { "Wheel_00" }, WheelBones(s));
        Equal3(RearCentre, Head(s, "Wheel_00"));                        // the bigger part's centre: the front axle orbits it
        Assert.Equal(16, Mesh(s, "Mesh_Wheel_00").Mesh.Vertices);       // both axles in the one wheel's mesh
        Assert.DoesNotContain(s.Logs3, l => l.Contains("wheel grouping"));
    }

    [Fact]
    public void The_tag_gives_each_axle_its_own_bone_at_its_own_centre()
    {
        var s = Stages(RamModel(), RamArgs(Tag));
        Assert.Equal(new[] { "Wheel_00", "Wheel_01" }, WheelBones(s));
        Equal3(RearCentre, Head(s, "Wheel_00"));                        // the biggest first, as before
        Equal3(FrontCentre, Head(s, "Wheel_01"));
        Assert.Equal(new[] { 1f, 0f, 0f }, Axis(s, "Wheel_00")); Assert.Equal(new[] { 1f, 0f, 0f }, Axis(s, "Wheel_01"));
        Assert.Equal(8, Mesh(s, "Mesh_Wheel_00").Mesh.Vertices); Assert.Equal(8, Mesh(s, "Mesh_Wheel_01").Mesh.Vertices);
        Assert.Equal("VEHICLE wheel grouping: every part its own wheel - 2 wheel(s)",
            Assert.Single(s.Logs3.Where(l => l.StartsWith("VEHICLE wheel grouping:", StringComparison.Ordinal))));
    }

    [Fact]
    public void Only_the_grouping_changes()
    {
        var byDistance = Stages(RamModel(), RamArgs()); var perPart = Stages(RamModel(), RamArgs(Tag));
        Assert.Equal(Head(byDistance, "Root"), Head(perPart, "Root"));
        Assert.Equal(Head(byDistance, "Wheel_00"), Head(perPart, "Wheel_00"));          // the rear axle's bone is where it was
        Assert.Equal(Axis(byDistance, "Wheel_00"), Axis(perPart, "Wheel_00"));
        Assert.Equal(Mesh(byDistance, "Mesh_Root").Mesh.Positions, Mesh(perPart, "Mesh_Root").Mesh.Positions);   // the hull
    }

    [Fact]
    public void A_part_listed_twice_is_still_one_wheel()
    {
        var a = Args(Tag, "X"); Mark(a, "wheels", "Rear", "Front", "Rear");
        var s = Stages(RamModel(), a);
        Assert.Equal(new[] { "Wheel_00", "Wheel_01" }, WheelBones(s));
        Assert.Equal(8, Mesh(s, "Mesh_Wheel_00").Mesh.Vertices); Assert.Equal(8, Mesh(s, "Mesh_Wheel_01").Mesh.Vertices);   // joined once, not twice
        Assert.Equal("VEHICLE wheel grouping: every part its own wheel - 2 wheel(s)",
            Assert.Single(s.Logs3.Where(l => l.StartsWith("VEHICLE wheel grouping:", StringComparison.Ordinal))));
    }

    // ---- the diameter: under the tag a forced axle says what it is (stage 4's rolling contact reads it)

    /// <summary>Two axles of unequal length (1.81 and 1.2) carrying the same 0.52 wheels, both on the ground. Wheels of one size
    /// roll at one speed: the Spin clip turns both the dialed 360 degrees and no speed is scaled. Read by their LENGTHS the
    /// shorter axle would turn 1.81 / 1.2 times as fast.</summary>
    static HafModel CartModel()
    {
        var m = Model(); Box(m, "Hull", 0, 1, 0, 1.2f, 0.8f, 6);
        Box(m, "Rear", 0, 0.26f, 2, 1.81f, 0.52f, 0.52f); Box(m, "Front", 0, 0.26f, -2, 1.2f, 0.52f, 0.52f);
        return m;
    }

    static BlenderRigAnim.Stage1 Spun(string tags, string axis)
    {
        var a = Args(tags, axis); Mark(a, "wheels", "Rear", "Front");
        var s = Stages(CartModel(), a); BlenderVehicleRig.RunStage4(s, a);
        Assert.Null(s.Dies); Assert.Null(s.Fallback); Assert.False(s.Exits); return s;
    }

    [Fact]
    public void Under_the_tag_axles_of_unequal_length_with_equal_wheels_turn_alike()
    {
        var s = Spun(Tag, "X");
        Assert.Equal(new[] { "Wheel_00", "Wheel_01" }, WheelBones(s));
        Assert.DoesNotContain(s.Logs4, l => l.StartsWith("VEHICLE rolling-contact speeds", StringComparison.Ordinal));
    }

    [Fact]
    public void On_the_auto_axle_the_diameter_is_the_largest_extent_as_before()
    {
        // the contrast that shows the test above discriminates: by its length the 1.2 axle is the smaller wheel and is given another
        // speed than the dialed one (1.81 / 1.2 times, before the snap to its symmetry); the 1.81 axle, the largest, keeps the dial
        var s = Spun(Tag, "AUTO");
        string line = Assert.Single(s.Logs4.Where(l => l.StartsWith("VEHICLE rolling-contact speeds", StringComparison.Ordinal)));
        Assert.Contains("Wheel_01=", line); Assert.DoesNotContain("Wheel_00=", line);
    }

    /// <summary>A part 2.0 long ALONG the named axis of Blender's frame and 0.3 across it, and a disc 0.4 thick along that axis and
    /// 0.5 across. By its largest extent the long part is the bigger wheel and sorts first; across the axle the disc is. Boxes
    /// are given in glTF's frame: Blender's (x, y, z) sizes are glTF's (x, z, y), and Blender's y is glTF's -z.</summary>
    static HafModel PostModel(int axis)
    {
        var m = Model(); Box(m, "Hull", 0, 3, 0, 1, 1, 1);
        float[] post = { 0.3f, 0.3f, 0.3f }, disc = { 0.5f, 0.5f, 0.5f }; post[axis] = 2f; disc[axis] = 0.4f;
        Box(m, "Post", -4, 1, 0, post[0], post[2], post[1]); Box(m, "Disc", 4, 1, 0, disc[0], disc[2], disc[1]);
        return m;
    }

    [Theory]
    [InlineData("X", 0)]
    [InlineData("Y", 1)]
    [InlineData("Z", 2)]
    public void Under_the_tag_the_larger_wheel_across_each_forced_axle_is_the_first_bone(string axis, int index)
    {
        float[] postAt = { -4f, 0f, 1f }, discAt = { 4f, 0f, 1f };
        var byExtent = Args(null, axis); Mark(byExtent, "wheels", "Post", "Disc");
        var across = Args(Tag, axis); Mark(across, "wheels", "Post", "Disc");
        Equal3(postAt, Head(Stages(PostModel(index), byExtent), "Wheel_00"));   // without the tag: the largest extent, as before
        var s = Stages(PostModel(index), across);
        Equal3(discAt, Head(s, "Wheel_00")); Equal3(postAt, Head(s, "Wheel_01"));
    }

    [Fact]
    public void The_bone_is_as_long_as_before_whatever_the_diameter()
    {
        // the bone's length reads the part's largest extent (1.81 * 0.25), not the diameter: the tail along +X from the head
        var forced = Stages(RamModel(), RamArgs(Tag)); var plain = Stages(RamModel(), RamArgs());
        Assert.Equal(Tail(plain, "Wheel_00"), Tail(forced, "Wheel_00"));
        Equal3(new[] { RearCentre[0] + 1.81f * 0.25f, RearCentre[1], RearCentre[2] }, Tail(forced, "Wheel_00"));
    }

    [Fact]
    public void A_wheel_in_shards_comes_apart_under_the_tag()
    {
        // the trade the setting names: a bolt 0.34 from its tire's centre is inside the tire's reach (0.75) by distance, and a
        // wheel of its own under the tag - turning about its own centre, off the tire's axle
        HafModel M() { var m = Model(); Box(m, "Hull", 0, 1, 0, 1, 1, 1); Box(m, "Tire", 6, 0.5f, 0, 0.2f, 1, 1); Box(m, "Bolt", 6.15f, 0.8f, 0, 0.1f, 0.1f, 0.1f); return m; }
        var a0 = Args(); Mark(a0, "wheels", "Tire", "Bolt"); var a1 = Args(Tag); Mark(a1, "wheels", "Tire", "Bolt");
        var byDistance = Stages(M(), a0); var perPart = Stages(M(), a1);
        Assert.Equal(new[] { "Wheel_00" }, WheelBones(byDistance));
        Assert.Equal(new[] { "Wheel_00", "Wheel_01" }, WheelBones(perPart));
        Equal3(new[] { 6.15f, 0f, 0.8f }, Head(perPart, "Wheel_01"));   // the bolt's own centre
    }

    [Fact]
    public void Parts_far_apart_are_the_same_wheels_either_way()
    {
        HafModel M() { var m = Model(); Box(m, "Hull", 0, 1, 0, 1, 1, 1); Box(m, "A", -3, 0.5f, 0, 0.2f, 1, 1); Box(m, "B", 3, 0.45f, 0, 0.2f, 0.9f, 0.9f); return m; }
        var a0 = Args(); Mark(a0, "wheels", "A", "B"); var a1 = Args(Tag); Mark(a1, "wheels", "A", "B");
        var byDistance = Stages(M(), a0); var perPart = Stages(M(), a1);
        Assert.Equal(new[] { "Wheel_00", "Wheel_01" }, WheelBones(byDistance));
        Assert.Equal(WheelBones(byDistance), WheelBones(perPart));
        Assert.Equal(Head(byDistance, "Wheel_00"), Head(perPart, "Wheel_00")); Assert.Equal(Head(byDistance, "Wheel_01"), Head(perPart, "Wheel_01"));
        Assert.Equal(Axis(byDistance, "Wheel_00"), Axis(perPart, "Wheel_00")); Assert.Equal(Axis(byDistance, "Wheel_01"), Axis(perPart, "Wheel_01"));
    }

    [Fact]
    public void Without_a_wheel_the_tag_says_nothing()
    {
        var m = Model(); Box(m, "Hull", 0, 1, 0, 1, 1, 1);
        var a = Args(Tag); a.Names["wheels"] = new List<string>();
        var s = Stages(m, a);
        Assert.Empty(WheelBones(s));
        Assert.DoesNotContain(s.Logs3, l => l.Contains("wheel grouping"));
    }

    [Theory]
    [InlineData("wheelgroup=part", true)]
    [InlineData(" wheelgroup=part ", true)]        // a.strip()
    [InlineData("wheelgroup=distance", false)]
    [InlineData("wheelgroup=PART", false)]         // the script compares the text as written
    [InlineData("wheelgroup=", false)]
    public void Only_the_exact_tag_turns_it_on(string tag, bool on) => Assert.Equal(on, Args(tag).WheelGroupPart);

    [Fact]
    public void Without_the_tag_it_is_off() => Assert.False(Args().WheelGroupPart);

    // ---- the fixtures

    /// <summary>The ram in small, in glTF's frame (Y up): two axles long along X - the rear 1.81, the front 1.8, both 0.52 thick -
    /// at z +0.5 and -0.5, and a hull above them. 1.0 apart is inside 0.75 of 1.81.</summary>
    static HafModel RamModel()
    {
        var m = Model(); Box(m, "Hull", 0, 1, 0, 1.2f, 0.8f, 2);
        Box(m, "Rear", 0, 0.26f, 0.5f, 1.81f, 0.52f, 0.52f); Box(m, "Front", 0, 0.26f, -0.5f, 1.8f, 0.52f, 0.52f);
        return m;
    }

    static BlenderVehicleRig.Args RamArgs(string tags = null) { var a = Args(tags, "X"); Mark(a, "wheels", "Rear", "Front"); return a; }

    static string[] WheelBones(BlenderRigAnim.Stage1 s)
        => s.Armature.BoneNodes.Select(b => s.Names.BoneOfJoint[b]).Where(n => n.StartsWith("Wheel_", StringComparison.Ordinal)).OrderBy(n => n, StringComparer.Ordinal).ToArray();

    static BlenderRigAnim.SceneObject Mesh(BlenderRigAnim.Stage1 s, string name) => Assert.Single(s.Objects.Where(o => o.Name == name));

    static float[] Head(BlenderRigAnim.Stage1 s, string bone)
    {
        var ml = s.Armature.Rest.MatrixLocal[Node(s, bone)];   // row-major: the translation is the last column
        return new[] { ml[3], ml[7], ml[11] };
    }

    static float[] Axis(BlenderRigAnim.Stage1 s, string bone)
    {
        var ml = s.Armature.Rest.MatrixLocal[Node(s, bone)];   // the bone runs along its local Y: the second column
        return new[] { (float)Math.Round(ml[1], 6), (float)Math.Round(ml[5], 6), (float)Math.Round(ml[9], 6) };
    }

    static float[] Tail(BlenderRigAnim.Stage1 s, string bone)
    {
        var t = s.Armature.Rest.EditTail[Node(s, bone)]; return new[] { t[0], t[1], t[2] };   // the edit bone's tail, in the armature's frame
    }

    static void Equal3(float[] expected, float[] actual)
    {
        for (int i = 0; i < 3; i++) Assert.True(Math.Abs(expected[i] - actual[i]) <= 1e-6, "expected (" + string.Join(", ", expected) + "), got (" + string.Join(", ", actual) + ")");
    }

    static int Node(BlenderRigAnim.Stage1 s, string bone) => Assert.Single(s.Armature.BoneNodes.Where(b => s.Names.BoneOfJoint[b] == bone));

    static BlenderRigAnim.Stage1 Stages(HafModel m, BlenderVehicleRig.Args a)
    {
        var s = BlenderVehicleRig.RunStage1(m, a); BlenderVehicleRig.RunStage2(s, a); BlenderVehicleRig.RunStage3(s, a);
        Assert.Null(s.Dies); Assert.Null(s.Fallback); Assert.False(s.Exits); return s;
    }

    static HafModel Model() { var m = new HafModel { Scene = 0 }; m.Scenes.Add(new HafScene()); return m; }

    static BlenderVehicleRig.Args Args(string tags = null, string axis = "AUTO")
    {
        var argv = Enumerable.Repeat("", 76).ToList(); argv[0] = "rig"; argv[1] = "scene.glb"; argv[2] = "out.glb"; argv[6] = axis; argv[7] = "15"; argv[8] = "-360"; argv[17] = "0"; argv[21] = "0";
        if (tags != null) argv.Add(tags);
        return BlenderVehicleRig.ParseArgs(argv);
    }

    static void Mark(BlenderVehicleRig.Args a, string role, params string[] names) { a.Names[role] = names.ToList(); foreach (string name in names) a.Marked.Add(name); }

    static void Raw(HafModel m, string name, float[] positions, int[] indices)
    {
        var mesh = new HafMesh { Name = name }; mesh.Primitives.Add(new HafPrimitive { Positions = positions, Indices = indices });
        m.Nodes.Add(new HafNode { Name = name, Mesh = m.Meshes.Count }); m.Meshes.Add(mesh); m.Scenes[0].Nodes.Add(m.Nodes.Count - 1);
    }

    /// <summary>A box by its centre and sizes, in glTF's frame.</summary>
    static void Box(HafModel m, string name, float x, float y, float z, float sx = 1, float sy = 1, float sz = 1)
    {
        var points = new List<float>(); foreach (int dx in new[] { -1, 1 }) foreach (int dy in new[] { -1, 1 }) foreach (int dz in new[] { -1, 1 }) points.AddRange(new[] { x + dx * sx / 2, y + dy * sy / 2, z + dz * sz / 2 });
        Raw(m, name, points.ToArray(), new[] { 0, 1, 3, 0, 3, 2, 4, 6, 7, 4, 7, 5, 0, 4, 5, 0, 5, 1, 2, 3, 7, 2, 7, 6, 0, 2, 6, 0, 6, 4, 1, 5, 7, 1, 7, 3 });
    }
}
