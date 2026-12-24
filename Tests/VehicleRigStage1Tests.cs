using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Xunit;

/// <summary>vehicle_rig.py's stage 1 in C# (BlenderVehicleRig): the argument reading, the bone-shape signature and the split's
/// radial order - the rules the drill holds against Blender, pinned here on the shapes a unit test can hold.</summary>
public class VehicleRigStage1Tests
{
    static List<string> Argv(Dictionary<int, string> overrides = null)
    {
        var argv = Enumerable.Repeat("", 76).ToList();
        argv[0] = "rig"; argv[1] = "D:/m/a.glb"; argv[2] = "D:/m/a_Spin.glb"; argv[3] = ""; argv[4] = ""; argv[5] = ""; argv[6] = "AUTO"; argv[7] = "15"; argv[8] = "-360";
        if (overrides != null) foreach (var kv in overrides) argv[kv.Key] = kv.Value;
        return argv;
    }

    [Fact]
    public void Names_come_from_the_files_and_the_tracks_static_line_is_printed_at_argument_time()
    {
        string f = Path.GetTempFileName();
        try
        {
            File.WriteAllLines(f, new[] { "Tread_L", "  Tread_R  ", "" });
            var a = BlenderVehicleRig.ParseArgs(Argv(new Dictionary<int, string> { [10] = "@" + f, [16] = "1" }));
            Assert.Equal(new[] { "Tread_L", "Tread_R" }, a.Names["tracks"]);
            Assert.True(a.TracksStatic);
            Assert.Equal(new[] { "VEHICLE tracks STATIC (isolation): 2 tread part(s) rigged rigid to Root, no link bones" }, a.Logs);
            Assert.DoesNotContain("Tread_L", a.Marked);   // static: track_names is emptied before _role_marked is built
            var b = BlenderVehicleRig.ParseArgs(Argv(new Dictionary<int, string> { [10] = "@" + f, [16] = "0" }));
            Assert.Empty(b.Logs);
        }
        finally { File.Delete(f); }
    }

    [Fact]
    public void A_bad_orientation_is_a_warning_and_a_good_one_is_read_padded_or_cut_to_three()
    {
        var a = BlenderVehicleRig.ParseArgs(Argv(new Dictionary<int, string> { [23] = "30,x,0" }));
        Assert.Equal(new[] { 0.0, 0.0, 0.0 }, a.ModelRot);
        Assert.Equal(new[] { "VEHICLE WARN: bad orientation arg '30,x,0' — ignoring" }, a.Logs);
        var b = BlenderVehicleRig.ParseArgs(Argv(new Dictionary<int, string> { [23] = "30,10,-20" }));
        Assert.Equal(new[] { 30.0, 10.0, -20.0 }, b.ModelRot); Assert.Empty(b.Logs);
        // [float(v) for v in split(",")] + [0, 0, 0], cut to three: two values are read, a fourth is dropped, a blank arg is nothing
        Assert.Equal(new[] { 30.0, 10.0, 0.0 }, BlenderVehicleRig.ParseArgs(Argv(new Dictionary<int, string> { [23] = "30,10" })).ModelRot);
        Assert.Equal(new[] { 30.0, 10.0, -20.0 }, BlenderVehicleRig.ParseArgs(Argv(new Dictionary<int, string> { [23] = "30,10,-20,5" })).ModelRot);
        Assert.Equal(new[] { 0.0, 0.0, 0.0 }, BlenderVehicleRig.ParseArgs(Argv(new Dictionary<int, string> { [23] = "  " })).ModelRot);
        Assert.Equal(new[] { "VEHICLE WARN: bad orientation arg '30,10,-20,q' — ignoring" }, BlenderVehicleRig.ParseArgs(Argv(new Dictionary<int, string> { [23] = "30,10,-20,q" })).Logs);
    }

    [Fact]
    public void Static_tracks_leave_the_marked_set_as_the_script_empties_track_names_first()
    {
        string f = Path.GetTempFileName();
        try
        {
            File.WriteAllLines(f, new[] { "Tread_L" });
            Assert.DoesNotContain("Tread_L", BlenderVehicleRig.ParseArgs(Argv(new Dictionary<int, string> { [10] = "@" + f, [16] = "1" })).Marked);
            Assert.Contains("Tread_L", BlenderVehicleRig.ParseArgs(Argv(new Dictionary<int, string> { [10] = "@" + f, [16] = "0" })).Marked);
        }
        finally { File.Delete(f); }
    }

    [Fact]
    public void A_malformed_flagfold_is_the_scripts_exit_before_the_import_and_an_infinite_frame_count_its_death()
    {
        var argv = Argv(); argv.Add("flagfold=a|b");
        var a = BlenderVehicleRig.ParseArgs(argv);
        Assert.Equal("malformed flagfold argument", a.Problem); Assert.Equal(new[] { "VEHICLE ERROR: malformed flagfold argument: flagfold=a|b" }, a.Logs);
        argv = Argv(); argv.Add("flagfold=|");
        Assert.Null(BlenderVehicleRig.ParseArgs(argv).Problem);
        argv = Argv(); argv.Add("flagfold=10|inf");
        var d = BlenderVehicleRig.ParseArgs(argv);
        Assert.Null(d.Problem); Assert.StartsWith("OverflowError", d.PreDie);
        Assert.Equal(d.PreDie, BlenderVehicleRig.RunStage1(null, d).Dies);
    }

    [Theory]
    [InlineData("defaultreduce=nopipe", "VEHICLE ERROR: malformed defaultreduce argument: defaultreduce=nopipe (not enough values to unpack (expected 2, got 1))")]
    [InlineData("shroudreduce=|abc", "VEHICLE ERROR: malformed shroudreduce argument: shroudreduce=|abc (could not convert string to float: 'abc')")]
    [InlineData("gunreduce=abc", "VEHICLE ERROR: malformed gunreduce argument: could not convert string to float: 'abc'")]
    [InlineData("gunreduce=inf", "VEHICLE ERROR: malformed gunreduce argument: not a finite percent: 'gunreduce=inf'")]
    [InlineData("turretreduce=abc", "VEHICLE ERROR: malformed turretreduce argument: could not convert string to float: 'abc'")]
    [InlineData("turretreduce=-inf", "VEHICLE ERROR: malformed turretreduce argument: not a finite percent: 'turretreduce=-inf'")]
    [InlineData("turretreduce=can't", "VEHICLE ERROR: malformed turretreduce argument: could not convert string to float: \"can't\"")]
    [InlineData("turretreduce=\u00a0inf", "VEHICLE ERROR: malformed turretreduce argument: not a finite percent: 'turretreduce=\\xa0inf'")]
    [InlineData("turretreduce=x\u200b", "VEHICLE ERROR: malformed turretreduce argument: could not convert string to float: 'x\\u200b'")]
    [InlineData("turretreduce=\u001c3", "VEHICLE ERROR: malformed turretreduce argument: could not convert string to float: '\\x1c3'")]
    [InlineData("turretreduce=nan\u00a0", "VEHICLE ERROR: malformed turretreduce argument: not a finite percent: 'turretreduce=nan\\xa0'")]
    [InlineData("windowreduce=nopipe", "VEHICLE ERROR: malformed windowreduce argument: no '|' between the names and the percent: 'windowreduce=nopipe'")]
    [InlineData("windowreduce=|nan", "VEHICLE ERROR: malformed windowreduce argument: not a finite percent: 'windowreduce=|nan'")]
    [InlineData("railingreduce=nopipe", "VEHICLE ERROR: malformed railingreduce argument: no '|' between the names and the percent: 'railingreduce=nopipe'")]
    [InlineData("railingreduce=|inf", "VEHICLE ERROR: malformed railingreduce argument: not a finite percent: 'railingreduce=|inf'")]
    [InlineData("railingreduce=|abc", "VEHICLE ERROR: malformed railingreduce argument: could not convert string to float: 'abc'")]
    [InlineData("chainreduce=nopipe", "VEHICLE ERROR: malformed chainreduce argument: no '|' between the names and the percent: 'chainreduce=nopipe'")]
    [InlineData("chainreduce=|nan", "VEHICLE ERROR: malformed chainreduce argument: not a finite percent: 'chainreduce=|nan'")]
    [InlineData("chainreduce=|abc", "VEHICLE ERROR: malformed chainreduce argument: could not convert string to float: 'abc'")]
    [InlineData("deckreduce=nopipe", "VEHICLE ERROR: malformed deckreduce argument: no '|' between the names and the percent: 'deckreduce=nopipe'")]
    [InlineData("deckreduce=|inf", "VEHICLE ERROR: malformed deckreduce argument: not a finite percent: 'deckreduce=|inf'")]
    [InlineData("deckreduce=|abc", "VEHICLE ERROR: malformed deckreduce argument: could not convert string to float: 'abc'")]
    [InlineData("secondariesreduce=nopipe", "VEHICLE ERROR: malformed secondariesreduce argument: no '|' between the names and the percent: 'secondariesreduce=nopipe'")]
    [InlineData("secondariesreduce=|inf", "VEHICLE ERROR: malformed secondariesreduce argument: not a finite percent: 'secondariesreduce=|inf'")]
    [InlineData("secondariesreduce=|abc", "VEHICLE ERROR: malformed secondariesreduce argument: could not convert string to float: 'abc'")]
    [InlineData("caterpillarreduce=abc", "VEHICLE ERROR: malformed caterpillarreduce argument: could not convert string to float: 'abc'")]
    [InlineData("caterpillarreduce=nan", "VEHICLE ERROR: malformed caterpillarreduce argument: not a finite percent: 'caterpillarreduce=nan'")]
    [InlineData("caterpillarreduce=-inf", "VEHICLE ERROR: malformed caterpillarreduce argument: not a finite percent: 'caterpillarreduce=-inf'")]
    public void A_malformed_reduce_tag_is_the_scripts_error_line_after_the_merge(string token, string line)
    {
        var argv = Argv(); argv.Add(token);
        var a = BlenderVehicleRig.ParseArgs(argv);
        Assert.Null(a.Problem); Assert.Equal(line, a.TagError);
        argv = Argv(); argv.Add("shroudreduce=|0.0"); argv.Add("windowreduce=|12.5"); argv.Add("gunreduce=30");
        Assert.Null(BlenderVehicleRig.ParseArgs(argv).TagError);
    }

    [Theory]
    [InlineData(7, "15.0")]     // int("15.0")
    [InlineData(7, "")]         // argv[7] missing
    [InlineData(8, "x")]        // float("x")
    [InlineData(13, "fast")]
    [InlineData(12, "inf")]     // int(float("inf"))
    [InlineData(22, "nan")]     // int(float("nan"))
    public void A_dial_python_cannot_parse_is_the_scripts_death_before_the_orientation(int index, string value)
    {
        var a = BlenderVehicleRig.ParseArgs(Argv(new Dictionary<int, string> { [index] = value }));
        Assert.NotNull(a.DialsDie); Assert.Null(a.Problem);
        Assert.Null(BlenderVehicleRig.ParseArgs(Argv(new Dictionary<int, string> { [12] = " 3 ", [13] = "1.5", [18] = "24.0", [22] = "2" })).DialsDie);
        Assert.True(BlenderVehicleRig.TryPyInt(" -1_000 ")); Assert.False(BlenderVehicleRig.TryPyInt("1__0")); Assert.False(BlenderVehicleRig.TryPyInt("0x10"));
    }

    [Fact]
    public void A_names_file_that_is_not_there_is_the_scripts_death_after_the_merge()
    {
        var a = BlenderVehicleRig.ParseArgs(Argv(new Dictionary<int, string> { [4] = "@C:/no/such/wheels.txt" }));
        Assert.Equal("FileNotFoundError: [Errno 2] No such file or directory: 'C:/no/such/wheels.txt'", a.NamesDie);
        Assert.Empty(a.Names["wheels"]);
    }

    [Fact]
    public void A_malformed_bright_argument_is_the_scripts_exit()
    {
        var argv = Argv(); argv.Add("bright=1.2|x");
        var a = BlenderVehicleRig.ParseArgs(argv);
        Assert.NotNull(a.Problem);
        Assert.Equal(new[] { "VEHICLE ERROR: malformed bright argument: bright=1.2|x" }, a.Logs);
        var s = BlenderVehicleRig.RunStage1(null, a);
        Assert.True(s.Exits); Assert.Equal(a.Logs, s.Logs);
    }

    [Fact]
    public void A_source_the_csharp_does_not_read_is_named_before_any_read()
    {
        var a = BlenderVehicleRig.ParseArgs(Argv(new Dictionary<int, string> { [1] = "D:/m/a.obj" }));   // since 6e an .fbx is read (HafModelLoader); .obj and .blend stay Blender's
        Assert.StartsWith("a .obj source", BlenderVehicleRig.SourceFallback(a));
        Assert.Null(BlenderVehicleRig.SourceFallback(BlenderVehicleRig.ParseArgs(Argv())));
        Assert.Null(BlenderVehicleRig.SourceFallback(BlenderVehicleRig.ParseArgs(Argv(new Dictionary<int, string> { [1] = "D:/m/a.fbx" }))));
        var s = BlenderVehicleRig.RunStage1(null, a);
        Assert.StartsWith("a .obj source", s.Fallback);
        // the source-skeleton fast path is no longer left by name (2026-11-16): VehicleRigFastPathTests, and the drill's fast fixtures
    }

    static BlenderRigAnim.MeshData Mesh(int vertices, float[] extents)
    {
        var d = new BlenderRigAnim.MeshData { Vertices = vertices, Positions = new float[3 * vertices], Faces = new int[0], FaceMaterial = new int[0] };
        for (int v = 0; v < vertices; v++) for (int k = 0; k < 3; k++) d.Positions[3 * v + k] = (v % 2 == 0 ? 0f : extents[k]);
        return d;
    }

    [Theory]
    [InlineData("Icosphere", 42, 1f, 1f, 0.85f, true)]
    [InlineData("B_Icosphere.003", 12, 1f, 1f, 1f, true)]
    [InlineData("Icosphere", 42, 1f, 1f, 0.3f, false)]   // a squashed disc: geometry, whatever its name
    [InlineData("Icosphere", 40, 1f, 1f, 1f, false)]     // not an icosphere's vertex count
    [InlineData("Ball", 42, 1f, 1f, 1f, false)]          // not the importer's name
    public void The_bone_shape_signature_is_name_count_and_extents(string name, int vertices, float ex, float ey, float ez, bool expected)
        => Assert.Equal(expected, BlenderVehicleRig.IsIcosphereArtifact(name, Mesh(vertices, new[] { ex, ey, ez })));

    [Fact]
    public void The_radial_cycle_gives_the_last_face_first_then_the_rest_in_creation_order()
    {
        Assert.Equal(new[] { 7 }, BlenderVehicleRig.RadialOrder(new List<int> { 7 }));
        Assert.Equal(new[] { 2, 1 }, BlenderVehicleRig.RadialOrder(new List<int> { 1, 2 }));
        Assert.Equal(new[] { 4, 1, 2, 3 }, BlenderVehicleRig.RadialOrder(new List<int> { 1, 2, 3, 4 }));
    }

    [Fact]
    public void Stage_comparison_rejects_a_changed_exception_with_identical_preceding_logs()
    {
        string path = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N") + ".gltf");
        try
        {
            File.WriteAllText(path, "{\"asset\":{\"version\":\"2.0\"}}");
            var argv = Argv(new Dictionary<int, string> { [1] = path }); argv.Add("flagfold=10|inf");
            var dump = new VehicleRigDump { Key = "DIES:1:flagfold", Argv = argv.ToArray(), StoppedAt = 1,
                Died = "OverflowError: cannot convert float infinity to integer" };
            Assert.True(StageDrill.Compare(dump, dump.Key, 1));
            dump.Died = "ValueError: a different failure";
            Assert.False(StageDrill.Compare(dump, dump.Key, 1));
            dump.Died = "OverflowError: a different failure";
            Assert.False(StageDrill.Compare(dump, dump.Key, 1));
        }
        finally { File.Delete(path); }
    }

    [Fact]
    public void Loose_split_preserves_point_and_corner_color_layers_in_their_own_orders()
    {
        var d = Mesh(6, new[] { 1f, 1f, 1f }); d.Faces = new[] { 0, 1, 2, 3, 4, 5 }; d.FaceMaterial = new[] { 0, 0 }; d.ActiveColor = 1;
        byte[] ColorBytes(int[] values) => values.SelectMany(v => new[] { (byte)v, (byte)v, (byte)v, (byte)255 }).ToArray();
        d.Colors.Add(("Point", true, ColorBytes(new[] { 0, 1, 2, 3, 4, 5 })));
        d.Colors.Add(("Corner", false, ColorBytes(new[] { 10, 11, 12, 13, 14, 15 })));
        var sub = (BlenderRigAnim.MeshData)typeof(BlenderVehicleRig).GetMethod("SubMesh", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Static)
            .Invoke(null, new object[] { d, new List<int> { 5, 3, 4 }, null, null });
        Assert.Equal(2, sub.Colors.Count); Assert.Equal(1, sub.ActiveColor);
        Assert.Equal(("Point", true), (sub.Colors[0].name, sub.Colors[0].point));
        Assert.Equal(ColorBytes(new[] { 5, 3, 4 }), sub.Colors[0].bytes);
        Assert.Equal(("Corner", false), (sub.Colors[1].name, sub.Colors[1].point));
        Assert.Equal(ColorBytes(new[] { 13, 14, 15 }), sub.Colors[1].bytes);
    }

    [Fact]
    public void Mirroring_faces_moves_corner_colors_with_the_corners_and_leaves_a_shared_mesh_untouched()
    {
        var d = Mesh(3, new[] { 1f, 1f, 1f }); d.Faces = new[] { 0, 1, 2 };
        var color = new byte[] { 1, 2, 3, 255, 4, 5, 6, 255, 7, 8, 9, 255 };
        d.Colors.Add(("Color", false, color));
        var flags = System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Static;
        var copy = (BlenderRigAnim.MeshData)typeof(BlenderVehicleRig).GetMethod("CloneMesh", flags).Invoke(null, new object[] { d });
        var faces = (int[])typeof(BlenderVehicleRig).GetMethod("FlipFaces", flags).Invoke(null, new object[] { copy });
        Assert.Equal(new[] { 0, 2, 1 }, faces);
        Assert.Equal(new byte[] { 1, 2, 3, 255, 7, 8, 9, 255, 4, 5, 6, 255 }, copy.Colors[0].bytes);
        Assert.Equal(new byte[] { 1, 2, 3, 255, 4, 5, 6, 255, 7, 8, 9, 255 }, d.Colors[0].bytes);
        Assert.NotSame(d.Colors[0].bytes, copy.Colors[0].bytes);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Second_import_action_names_share_the_scene_pool_but_empty_animations_create_no_datablock(bool emptyFirst)
    {
        var m = new HafModel(); m.Nodes.Add(new HafNode { Name = "Animated" });
        if (emptyFirst) m.Animations.Add(new HafAnimation { Name = "Swing" });
        var anim = new HafAnimation { Name = emptyFirst ? "Swing.001" : "Swing" };
        anim.Samplers.Add(new HafSampler { Times = new[] { 0f, 1f }, Values = new[] { 0f, 0f, 0f, 1f, 0f, 0f }, Components = 3 });
        anim.Channels.Add(new HafChannel { Node = 0, Sampler = 0, Path = "translation" }); m.Animations.Add(anim);
        var stage = new BlenderRigAnim.Stage1 { Model = m };
        BlenderRigAnim.ImportScene(m, stage, new List<string>(), false, false, false, existingActions: new[] { "Swing" });
        Assert.Null(stage.Fallback); Assert.Single(stage.Actions); Assert.Equal("Swing.001", stage.Actions[0].Name);
        if (!emptyFirst) Assert.Equal("Swing.001", stage.Objects[0].Action);
    }

    [Fact]
    public void BMeshs_reencode_of_a_measured_panel_moves_beta_one_unit()
    {
        // A two-triangle panel measured in Blender 5.1.2: separate's decode and re-encode moves beta one unit. The split no
        // longer goes through it (2026-12-21: the encoder reads an unset array on a zero-sum fan, so Blender's bytes changed
        // from run to run). Nothing in production calls the encoder pair since; this test and ParallelNormalsTests (serial
        // against parallel) keep it as measured.
        var positions = new[] { 1.4683560132980347f, .8409349918365479f, .8594070076942444f,
            1.4669770002365112f, .8475130200386047f, .8834919929504395f,
            1.2615940570831299f, .8405349850654602f, .8318470120429993f,
            1.2584340572357178f, .8467140197753906f, .856561005115509f };
        var faces = new[] { 1, 0, 2, 2, 3, 1 }; var sharp = new bool[2];
        var before = new short[] { 213, -22835, 254, 28961, 207, -22677, 207, -22677, 245, 30192, 213, -22835 };
        var vectors = VehicleProbe.DecodeBMeshCustomNormals(positions, faces, sharp, before);
        var after = VehicleProbe.EncodeBMeshCustomNormals(positions, faces, sharp, vectors);
        Assert.Equal(new short[] { 213, -22835, 254, 28962, 207, -22677, 207, -22677, 245, 30193, 213, -22835 }, after);
        Assert.NotEqual(before, after);
    }

    [Fact]
    public void The_loose_split_keeps_every_corners_custom_normal_shorts()
    {
        // Two loose copies of the measured panel, the second a COPIED part (the split's group 1), every corner with shorts
        // of its own (the split no longer decodes them, so any values do): each corner of each part must carry exactly the
        // shorts of the source corner it came from - found by its face's vertex positions, in corner order. The re-encode
        // this replaced gave the copy beta 28962/30193 (BMeshs_reencode_of_a_measured_panel_moves_beta_one_unit); the
        // review of PR #400 planted shorts from the next face, from a vertex's first corner and from the other part, and
        // the first form of this test (one set of shorts on both parts, faces compared as a set) passed all three.
        var panel = new[] { 1.4683560132980347f, .8409349918365479f, .8594070076942444f,
            1.4669770002365112f, .8475130200386047f, .8834919929504395f,
            1.2615940570831299f, .8405349850654602f, .8318470120429993f,
            1.2584340572357178f, .8467140197753906f, .856561005115509f };
        var positions = panel.Concat(panel.Select((x, i) => i % 3 == 0 ? x + 5f : x)).ToArray();
        var faces = new[] { 1, 0, 2, 2, 3, 1, 5, 4, 6, 6, 7, 5 };
        var shorts = Enumerable.Range(0, 2 * faces.Length).Select(i => (short)(1000 + 37 * i)).ToArray();   // 12 corners, each its own pair
        var d = new BlenderRigAnim.MeshData
        {
            Vertices = 8, Positions = positions, Faces = faces, FaceMaterial = new int[4],
            Edges = new[] { 0, 1, 1, 2, 2, 0, 2, 3, 3, 1, 4, 5, 5, 6, 6, 4, 6, 7, 7, 5 }, CustomNormal = (short[])shorts.Clone(),
        };
        d.Materials.Add("Paint");
        float[] Identity() => new float[] { 1, 0, 0, 0, 0, 1, 0, 0, 0, 0, 1, 0, 0, 0, 0, 1 };
        var o = new BlenderRigAnim.SceneObject { Name = "Panels", Type = "MESH", DataName = "Panels", Mesh = d,
            Props = new[] { new float[3], new float[] { 1, 0, 0, 0 }, new float[] { 1, 1, 1 } }, Local = Identity(), World = Identity() };
        var s = new BlenderRigAnim.Stage1(); s.Objects.Add(o);
        var names = new BlenderNames.Result { ObjectPool = new BlenderNames.NamePool(), MeshPool = new BlenderNames.NamePool() };
        BlenderVehicleRig.SplitLoose(s, o, names);
        var parts = s.Objects.Where(x => x.Type == "MESH").ToList();
        Assert.Equal(2, parts.Count);
        // the source corner of a part's corner: the source face with the same three vertex positions in the same order
        string Key(float[] p, int[] f, int face) => string.Join(";", Enumerable.Range(0, 3).Select(k => string.Join(",", p.Skip(3 * f[3 * face + k]).Take(3))));
        var sourceFace = Enumerable.Range(0, faces.Length / 3).ToDictionary(f => Key(positions, faces, f), f => f);
        int checkedCorners = 0;
        foreach (var part in parts)
        {
            var m = part.Mesh;
            Assert.NotNull(m.CustomNormal);
            Assert.Equal(2 * m.Faces.Length, m.CustomNormal.Length);
            for (int f = 0; f < m.Faces.Length / 3; f++)
            {
                Assert.True(sourceFace.TryGetValue(Key(m.Positions, m.Faces, f), out int src), part.Name + " face " + f + " matches no source face");
                for (int k = 0; k < 3; k++)
                {
                    Assert.Equal(shorts[2 * (3 * src + k)], m.CustomNormal[2 * (3 * f + k)]);
                    Assert.Equal(shorts[2 * (3 * src + k) + 1], m.CustomNormal[2 * (3 * f + k) + 1]);
                    checkedCorners++;
                }
            }
        }
        Assert.Equal(12, checkedCorners);
    }
}
