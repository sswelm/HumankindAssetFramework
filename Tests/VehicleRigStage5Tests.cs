using System;
using System.Collections.Generic;
using System.Linq;
using Xunit;

public class VehicleRigStage5Tests
{
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Finishing_doubles_role_meshes_and_keeps_preserved_meshes_single(bool global)
    {
        var m = Model(); Box(m, "Hull", 0, 0, 0); Box(m, "Banner", 0, 3, 0); Box(m, "Keep", 2, 0, 0);
        var a = Args(); a.DoubleSided = global; Mark(a, "flags", "Banner"); Mark(a, "preserve", "Keep");
        var s = Stage4(m, a); var x = Export(s, a);
        Assert.Equal(global ? 16 : 8, Mesh(s, "Mesh_Root").Vertices); Assert.Equal(16, Mesh(s, "Mesh_Flag").Vertices); Assert.Equal(8, Mesh(s, "Mesh___keep__Keep").Vertices);
        Assert.All(s.Objects.Where(o => o.Type == "MESH"), o => Assert.All(o.Mesh.DefWeight, w => Assert.Equal(new[] { 1f }, w)));
        Assert.Contains(x.Animations, name => name == "Furl"); Assert.Contains(x.Animations, name => name == "Spin");
        Assert.All(x.Meshes.SelectMany(me => me.Primitives), p => Assert.All(Enumerable.Range(0, p.VertexCount), v => Assert.Equal(1f, p.Weights.Skip(4 * v).Take(4).Sum())));
    }

    // 2026-12-15, the Banner role: a flag in everything the rig does, on a bone of its own under the Flag bone - since 2026-12-26
    // only under bannerhide=on (the Deploy section's "Hide banners while moving")
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void A_hidden_banner_is_a_flag_on_its_own_bone_under_the_Flag_bone(bool fold)
    {
        var m = Model(); Box(m, "Hull", 0, 0, 0); Box(m, "Ensign", 0, 3, 0); Box(m, "Streamer", 1, 5, 0);
        var argv = Enumerable.Repeat("", 76).ToList(); argv[0] = "rig"; argv[1] = "scene.glb"; argv[2] = "out.glb"; argv[7] = "15"; argv[8] = "-360"; argv[17] = "0"; argv[21] = "0";
        argv[55] = "Ensign"; argv.Add("banners=Streamer"); argv.Add("bannerhide=on"); if (fold) argv.Add("flagfold=90|6");
        var a = BlenderVehicleRig.ParseArgs(argv);
        var s = Stage4(m, a); var x = Export(s, a);
        Assert.Equal(16, Mesh(s, "Mesh_Flag").Vertices); Assert.Equal(16, Mesh(s, "Mesh_Banner").Vertices);   // a mesh each, both doubled
        Assert.Equal(new[] { "Banner" }, Mesh(s, "Mesh_Banner").Groups); Assert.Equal(new[] { "Flag" }, Mesh(s, "Mesh_Flag").Groups);
        Assert.Contains(s.Logs3, line => line.StartsWith("VEHICLE FLAG: 2 part(s) on one Flag bone"));            // a flag in the flags' count
        Assert.Contains(s.Logs3, line => line.StartsWith("VEHICLE BANNER: 1 of them on the Banner bone, a child of the Flag bone"));
        // never keyed: every curve of the Furl stance and the Spin hold is the Flag bone's, none the Banner bone's
        var curves = s.Actions.SelectMany(action => action.Slots).SelectMany(slot => slot.FCurves).ToList();
        Assert.Contains(curves, fc => fc.Bone == "Flag"); Assert.DoesNotContain(curves, fc => fc.Bone == "Banner");
        // the exported skin: Banner a joint, the child of Flag - it moves as the Flag bone moves
        var nodes = x.Nodes; int flag = nodes.FindIndex(n => n.Name == "Flag"), banner = nodes.FindIndex(n => n.Name == "Banner");
        Assert.True(flag >= 0 && banner >= 0);
        Assert.True(nodes[flag].Joint && nodes[banner].Joint);
        Assert.Equal(flag, nodes[banner].Parent); Assert.Contains(banner, nodes[flag].Children);
    }

    // 2026-12-26 (user: "a checkbox ... that will explicitly hide the banner while moving, meaning by default it will always show
    // at the same location"): without bannerhide=on the Banner bone hangs from the body bone and no clip keys it. The flag beside
    // it is struck or folded as ever - by its OWN box: the banner is out of the Flag bone's count, hinge and keys.
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void A_banner_is_always_shown_by_default_on_a_bone_under_the_body(bool fold)
    {
        HafModel Scene() { var m = Model(); Box(m, "Hull", 0, 0, 0); Box(m, "Ensign", 0, 3, 0); Box(m, "Streamer", 1, 5, 0); return m; }
        List<string> Line(params string[] tags)
        {
            var argv = Enumerable.Repeat("", 76).ToList(); argv[0] = "rig"; argv[1] = "scene.glb"; argv[2] = "out.glb"; argv[7] = "15"; argv[8] = "-360"; argv[17] = "0"; argv[21] = "0";
            argv[55] = "Ensign"; argv.AddRange(tags); if (fold) argv.Add("flagfold=90|6");
            return argv;
        }
        var a = BlenderVehicleRig.ParseArgs(Line("banners=Streamer"));
        Assert.False(a.BannerHide);
        var s = Stage4(Scene(), a); var x = Export(s, a);
        Assert.Equal(16, Mesh(s, "Mesh_Flag").Vertices); Assert.Equal(16, Mesh(s, "Mesh_Banner").Vertices);   // a mesh each, both doubled as before
        Assert.Equal(new[] { "Banner" }, Mesh(s, "Mesh_Banner").Groups); Assert.Equal(new[] { "Flag" }, Mesh(s, "Mesh_Flag").Groups);
        Assert.Contains(s.Logs3, line => line.StartsWith("VEHICLE FLAG: 1 part(s) on one Flag bone"));          // the flag alone rides it
        Assert.Contains(s.Logs3, line => line.StartsWith("VEHICLE BANNER: 1 part(s) on the Banner bone, a child of the body bone — always shown, keyed in no clip"));
        var curves = s.Actions.SelectMany(action => action.Slots).SelectMany(slot => slot.FCurves).ToList();
        Assert.Contains(curves, fc => fc.Bone == "Flag"); Assert.DoesNotContain(curves, fc => fc.Bone == "Banner");
        // the exported skin: Banner a joint beside Flag, both children of the one body joint - nothing that moves is above it
        var nodes = x.Nodes; int flag = nodes.FindIndex(n => n.Name == "Flag"), banner = nodes.FindIndex(n => n.Name == "Banner");
        Assert.True(flag >= 0 && banner >= 0 && nodes[flag].Joint && nodes[banner].Joint);
        Assert.NotEqual(flag, nodes[banner].Parent); Assert.Equal(nodes[flag].Parent, nodes[banner].Parent);
        Assert.DoesNotContain(banner, nodes[flag].Children);
        // the Flag bone is the flag's own: the same bone, to the float, as the model with no banner marked at all
        var alone = BlenderVehicleRig.ParseArgs(Line()); var sa = Stage4(Scene(), alone); var xa = Export(sa, alone);
        var flagAlone = xa.Nodes.Single(n => n.Name == "Flag");
        Assert.Equal(flagAlone.Translation, nodes[flag].Translation); Assert.Equal(flagAlone.Rotation, nodes[flag].Rotation);
        // and under bannerhide=on the banner moves that bone: the box and the hinge are the riders'
        var hide = BlenderVehicleRig.ParseArgs(Line("banners=Streamer", "bannerhide=on")); var sh = Stage4(Scene(), hide); var xh = Export(sh, hide);
        Assert.NotEqual(flagAlone.Translation, xh.Nodes.Single(n => n.Name == "Flag").Translation);
        // the flag clip's log line names what is held: "flags" beside banners that stay (the line above it in the log says they are
        // always shown), and its word since 2026-09-05, "banners", everywhere else - a flag recipe's Lab golden holds that line
        string Held(BlenderRigAnim.Stage1 r) => r.Logs4.Single(line => line.StartsWith("VEHICLE FLAG clip: "));
        Assert.StartsWith("VEHICLE FLAG clip: flags ", Held(s)); Assert.EndsWith(" (the banners stay shown)", Held(s));
        Assert.StartsWith("VEHICLE FLAG clip: banners ", Held(sh)); Assert.EndsWith("idle only", Held(sh));
        Assert.StartsWith("VEHICLE FLAG clip: banners ", Held(sa)); Assert.EndsWith("idle only", Held(sa));
    }

    // Banners alone, always shown: no Flag bone, no Furl clip, no key on the Banner bone - the rig holds them still. Hidden, the
    // same model authors the Flag bone and its strike for them, as every banner recipe did before 2026-12-26.
    [Theory]
    [InlineData(false, false)]
    [InlineData(false, true)]
    [InlineData(true, false)]
    [InlineData(true, true)]
    public void Banners_alone_make_a_Flag_bone_only_when_they_are_hidden(bool hide, bool fold)
    {
        var m = Model(); Box(m, "Hull", 0, 0, 0); Box(m, "Streamer", 1, 5, 0);
        var argv = Enumerable.Repeat("", 76).ToList(); argv[0] = "rig"; argv[1] = "scene.glb"; argv[2] = "out.glb"; argv[7] = "15"; argv[8] = "-360"; argv[17] = "0"; argv[21] = "0";
        argv.Add("banners=Streamer"); if (hide) argv.Add("bannerhide=on"); if (fold) argv.Add("flagfold=90|6");
        var a = BlenderVehicleRig.ParseArgs(argv);
        var s = Stage4(m, a); var x = Export(s, a);
        Assert.Equal(16, Mesh(s, "Mesh_Banner").Vertices); Assert.DoesNotContain(s.Objects, o => o.Name == "Mesh_Flag");
        Assert.Contains(x.Nodes, n => n.Name == "Banner" && n.Joint);
        Assert.Equal(hide, x.Nodes.Any(n => n.Name == "Flag"));
        Assert.Equal(hide, x.Animations.Contains("Furl"));
        // with nothing else that moves the shown banner leaves NO clip at all (Spin too): an animated bake of such a model stops
        // until the box is ticked - the docs say so; the hidden one has both, as every banner model had
        Assert.Equal(hide ? new[] { "Furl", "Spin" } : new string[0], x.Animations.OrderBy(name => name, StringComparer.Ordinal).ToArray());
        Assert.Equal(hide, s.Logs3.Any(line => line.StartsWith("VEHICLE FLAG: 1 part(s) on one Flag bone")));
        Assert.Equal(hide, s.Logs4.Any(line => line.StartsWith("VEHICLE FLAG clip: banners held ")));
        Assert.Equal(!hide, s.Logs3.Any(line => line.StartsWith("VEHICLE BANNER: 1 part(s) on the Banner bone, a child of the body bone")));
        var curves = s.Actions.SelectMany(action => action.Slots).SelectMany(slot => slot.FCurves).ToList();
        Assert.Equal(hide, curves.Any(fc => fc.Bone == "Flag")); Assert.DoesNotContain(curves, fc => fc.Bone == "Banner");
    }

    [Fact]
    public void Without_the_banners_tag_no_Banner_bone_is_made()
    {
        var m = Model(); Box(m, "Hull", 0, 0, 0); Box(m, "Ensign", 0, 3, 0); Box(m, "Streamer", 1, 5, 0);
        var a = Args(); Mark(a, "flags", "Ensign", "Streamer");
        var s = Stage4(m, a); var x = Export(s, a);
        Assert.Equal(32, Mesh(s, "Mesh_Flag").Vertices); Assert.DoesNotContain(s.Objects, o => o.Name == "Mesh_Banner");
        Assert.DoesNotContain(x.Nodes, n => n.Name == "Banner"); Assert.DoesNotContain(s.Logs3, line => line.StartsWith("VEHICLE BANNER"));
    }

    [Fact]
    public void Authored_oars_are_excluded_from_global_doubling()
    {
        var m = Model(); Box(m, "Hull", 0, 0, 0); Box(m, "Oar", 0, 1, 2, .03f, .03f, 2);
        var a = Args(); a.DoubleSided = true; Mark(a, "oars", "Oar");
        var s = Stage4(m, a); int before = Mesh(s, "Mesh___oar__Oar").Vertices; Export(s, a);
        Assert.Equal(before, Mesh(s, "Mesh___oar__Oar").Vertices);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Marked_flip_composes_as_XOR_with_the_inside_out_fix(bool fix)
    {
        var m = Model(); Box(m, "Hull", 0, 0, 0); Box(m, "Deck", 3, 0, 0);
        // Reverse an outward box in the source; both passes together restore its authored winding.
        var tri = m.Meshes[1].Primitives[0].Indices; for (int i = 0; i < tri.Length; i += 3) (tri[i + 1], tri[i + 2]) = (tri[i + 2], tri[i + 1]);
        var a = Args(); a.FixInsideOut = fix; Mark(a, "flip", "Deck"); var s = Stage4(m, a);
        var before = (int[])Mesh(s, "Mesh___flip__Deck").Faces.Clone(); Export(s, a); var after = Mesh(s, "Mesh___flip__Deck").Faces;
        if (fix) Assert.Equal(before, after); else Assert.NotEqual(before, after);
    }

    [Fact]
    public void Export_keeps_the_scene_range_and_writes_the_full_longer_Furl_action()
    {
        var m = Model(); Box(m, "Hull", 0, 0, 0); Box(m, "Banner", 0, 3, 0);
        var a = Args(); Mark(a, "flags", "Banner"); a.FlagFoldOn = true; a.FlagFoldDeg = 110; a.FlagFoldFrames = 100;
        var s = Stage4(m, a); int frame = s.FrameCurrent; var x = Export(s, a);
        Assert.Equal(15, s.FrameEnd); Assert.Equal(frame, s.FrameCurrent);
        var furl = Assert.Single(x.ChannelRows.Animations.Where(an => an.Name == "Furl")); Assert.All(furl.Channels, c => Assert.Equal(100.0 / 24.0, c.MaxTime));
    }

    [Fact]
    public void Export_clears_an_empty_Spin_when_switching_to_the_only_keyed_action()
    {
        var m = Model(); Box(m, "Hull", 0, 0, 0); Box(m, "Tube", 0, 1.5f, -2, .2f, .2f, 4);
        var a = Args(); Mark(a, "guns", "Tube"); a.RecoilDist = .3;
        var s = Stage4(m, a); Assert.Equal("Spin", ((BlenderVehicleRig.RigState)s.VehicleState).Arm.Action);
        var x = Export(s, a); Assert.Equal("Recoil", Assert.Single(x.Animations)); Assert.Null(((BlenderVehicleRig.RigState)s.VehicleState).Arm.Action);
    }

    [Fact]
    public void Sharp_edges_split_exported_normals_even_on_smooth_faces()
    {
        var m = Model(); Box(m, "Hull", 0, 0, 0); var a = Args(); var s = Stage4(m, a); var mesh = Mesh(s, "Mesh_Root");
        mesh.EdgeSharp = Enumerable.Repeat(true, mesh.Edges.Length / 2).ToArray();
        var x = Export(s, a); Assert.Equal(24, Assert.Single(Assert.Single(x.Meshes).Primitives).VertexCount);
    }

    [Fact]
    public void Export_applies_flat_brightness_without_mutating_the_source_material()
    {
        var m = Model(); m.Materials.Add(new HafMaterial { Name = "Paint", BaseColorFactor = new double[] { .2, .4, .6, 1 } }); Box(m, "Hull", 0, 0, 0); m.Meshes[0].Primitives[0].Material = 0;
        var a = Args(); a.Bright1 = 1.5; var x = Export(Stage4(m, a), a);
        var color = x.MaterialRows.Materials[0]["pbrMetallicRoughness"]["baseColorFactor"];
        Assert.Equal((double)(float)((double)(float).2 * 1.5), (double)color[0]); Assert.Equal(.2, m.Materials[0].BaseColorFactor[0]);
    }

    [Fact]
    public void FBX_preview_is_an_explicit_decline()
    {
        var m = Model(); Box(m, "Hull", 0, 0, 0); var a = Args(); a.PreviewFbx = "preview.fbx";
        var s = Stage4(m, a); Assert.Null(BlenderVehicleRig.RunStage5(s, a)); Assert.Contains("FBX preview", s.Fallback);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Sampled_RNA_writeback_distinguishes_constant_zero_from_a_nonzero_to_zero_transition(bool moves)
    {
        var m = Model(); Box(m, "Hull", 0, 0, 0); var a = Args(); var s = Stage4(m, a); var st = (BlenderVehicleRig.RigState)s.VehicleState;
        var action = new BlenderRigAnim.ActionData { Name = "Sample" }; var slot = new BlenderRigAnim.SlotData { Identifier = "OB" + st.Arm.Name, Object = st.Arm }; action.Slots.Add(slot);
        var curve = new BlenderRigAnim.FCurveData { Bone = "Root", Prop = "rotation_quaternion", Index = 1 };
        curve.Keys.Add(new BlenderRigAnim.KeyData { Frame = 0, Value = 0f, Interpolation = "LINEAR" }); curve.Keys.Add(new BlenderRigAnim.KeyData { Frame = 1, Value = moves ? .25f : 0f, Interpolation = "LINEAR" }); curve.Keys.Add(new BlenderRigAnim.KeyData { Frame = 2, Value = -0f, Interpolation = "LINEAR" });
        slot.FCurves.Add(curve); s.Actions.Add(action); st.Arm.Action = "Sample"; st.Arm.Slot = slot.Identifier;
        BlenderVehicleRig.EvaluateExportFrame(s, 2, 0);
        Assert.Equal(moves ? int.MinValue : 0, BitConverter.ToInt32(BitConverter.GetBytes(s.Armature.PoseProps[st.BoneId["Root"]][1][1]), 0));
    }

    [Fact]
    public void Brightness_that_requires_pixel_changes_declines_explicitly()
    {
        var m = Model(); m.Materials.Add(new HafMaterial { Name = "Paint", BaseColorTexture = 0 }); m.Textures.Add(new HafTexture { Source = 0 });
        m.Images.Add(new HafImage { Name = "Pixel", MimeType = "image/png", Bytes = Convert.FromBase64String("iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAQAAAC1HAwCAAAAC0lEQVR42mNk+A8AAQUBAScY42YAAAAASUVORK5CYII=") });
        Box(m, "Hull", 0, 0, 0); m.Meshes[0].Primitives[0].Material = 0; var a = Args(); a.Bright1 = 1.5;
        var s = Stage4(m, a); Assert.Null(BlenderVehicleRig.RunStage5(s, a)); Assert.Contains("brightness-edited image bytes", s.Fallback);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void BMesh_finishing_activates_an_inactive_joined_UV_layer(bool finish)
    {
        var m = Model(); Box(m, "Hull", 0, 0, 0); Box(m, "Panel", 3, 0, 0);
        m.Meshes[1].Primitives[0].Uv0 = new float[16];
        var a = Args(); a.DoubleSided = finish; var s = Stage4(m, a); var mesh = Mesh(s, "Mesh_Root");
        Assert.Null(mesh.Uv); Assert.Single(mesh.UvAll); Export(s, a); mesh = Mesh(s, "Mesh_Root");
        if (finish) Assert.Same(mesh.UvAll[0], mesh.Uv); else Assert.Null(mesh.Uv);
    }

    [Fact]
    public void Finishing_switches_use_Pythons_strip_rules()
    {
        var argv = Enumerable.Repeat("", 76).ToList(); argv[0] = "rig"; argv[1] = "scene.glb"; argv[7] = "15"; argv[8] = "-360"; argv[41] = "\u001c1\u001f"; argv[46] = " 1 ";
        var a = BlenderVehicleRig.ParseArgs(argv); Assert.True(a.DoubleSided); Assert.True(a.FixInsideOut);
    }

    // The Two-sided role (2026-11-16, the C# pass): ONE part of a closed box wound outward, a free-standing sheet, and an
    // authored pair (a quad and its reverse on their own vertices at the same positions). Only the sheet's two triangles
    // show their back: they get a reversed copy on new vertices at the same positions; the box (every back ray meets the
    // box, and the air inside sees no sky) and the pair (each face already has a twin) are left. The live drill holds the
    // same pass to Blender's on vehiclerig_fixtures.py's two_sided fixtures; this holds the rule in the unit suite.
    [Theory]
    [InlineData(false)]
    [InlineData(true)]    // the global Double-sided switch leaves a Two-sided part to its own pass
    public void Two_sided_doubles_only_the_faces_whose_back_shows(bool global)
    {
        var m = Model(); Box(m, "Hull", 0, -3, 0, 8, 1, 8);
        var points = new List<float>(); var indices = new List<int>();
        foreach (int dx in new[] { -1, 1 }) foreach (int dy in new[] { -1, 1 }) foreach (int dz in new[] { -1, 1 }) points.AddRange(new[] { dx * .5f, dy * .5f, dz * .5f });
        indices.AddRange(new[] { 0,1,3,0,3,2,4,6,7,4,7,5,0,4,5,0,5,1,2,3,7,2,7,6,0,2,6,0,6,4,1,5,7,1,7,3 });
        void Quad(float x, bool reversed)
        {
            int b = points.Count / 3; points.AddRange(new[] { x, -.5f, -.5f, x, .5f, -.5f, x, .5f, .5f, x, -.5f, .5f });
            indices.AddRange(reversed ? new[] { b, b + 2, b + 1, b, b + 3, b + 2 } : new[] { b, b + 1, b + 2, b, b + 2, b + 3 });
        }
        Quad(2f, false);                       // the sheet: faces 12, 13
        Quad(3.5f, false); Quad(3.5f, true);   // the authored pair: faces 14..17
        var mesh = new HafMesh { Name = "Tower" }; mesh.Primitives.Add(new HafPrimitive { Positions = points.ToArray(), Indices = indices.ToArray() });
        m.Nodes.Add(new HafNode { Name = "Tower", Mesh = m.Meshes.Count }); m.Meshes.Add(mesh); m.Scenes[0].Nodes.Add(m.Nodes.Count - 1);
        var a = Args(); a.DoubleSided = global; Mark(a, "twosided", "Tower");
        var s = Stage4(m, a);
        Assert.Contains("VEHICLE TWO-SIDED: 1 part(s) — a face whose back shows is doubled at export, every other face left", s.Logs3);
        var before = Mesh(s, "Mesh___two__Tower"); Assert.Equal(20, before.Vertices); Assert.Equal(18 * 3, before.Faces.Length);
        var oldFaces = (int[])before.Faces.Clone(); var oldPositions = (float[])before.Positions.Clone();
        Export(s, a);
        var after = Mesh(s, "Mesh___two__Tower");
        Assert.Contains("VEHICLE two-sided 'Mesh___two__Tower': 2 face(s) doubled (the back shows), 16 left; 4 authored twin(s) kept; 20 -> 24 verts", s.Logs5);
        Assert.Equal(24, after.Vertices); Assert.Equal(20 * 3, after.Faces.Length);
        Assert.Equal(oldFaces, after.Faces.Take(18 * 3));                    // nothing reversed in place
        Assert.Equal(oldPositions, after.Positions.Take(20 * 3));
        float[] At(int v) => after.Positions.Skip(3 * v).Take(3).ToArray();
        for (int f = 0; f < 2; f++)
        {
            int[] src = after.Faces.Skip(3 * (12 + f)).Take(3).ToArray(), copy = after.Faces.Skip(3 * (18 + f)).Take(3).ToArray();
            Assert.All(copy, v => Assert.True(v >= 20));                     // on its own vertices
            // the copy holds the source's positions, wound the other way round
            var srcPoints = src.Select(At).ToList(); var copyPoints = copy.Select(At).ToList();
            int start = srcPoints.FindIndex(p => p.SequenceEqual(copyPoints[0])); Assert.True(start >= 0);
            for (int k = 1; k < 3; k++) Assert.Equal(srcPoints[(start + 3 - k) % 3], copyPoints[k]);
        }
        Assert.Equal(global ? 16 : 8, Mesh(s, "Mesh_Root").Vertices);       // the hull: doubled by the switch alone
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Two_sided_face_batches_poll_on_the_caller_and_propagate_deadlines_and_cancellation(bool cancel)
    {
        var m = Model(); Box(m, "Hull", 0, -3, 0);
        var points = new List<float>();
        for (int i = 0; i < 300; i++) points.AddRange(new[] { 2f * i, 0f, 0f, 2f * i + 1, 0f, 0f, 2f * i, 1f, 0f });
        var panel = new HafMesh { Name = "Panel" };
        panel.Primitives.Add(new HafPrimitive { Positions = points.ToArray(), Indices = Enumerable.Range(0, points.Count / 3).ToArray() });
        m.Nodes.Add(new HafNode { Name = "Panel", Mesh = m.Meshes.Count }); m.Meshes.Add(panel); m.Scenes[0].Nodes.Add(m.Nodes.Count - 1);
        var a = Args(); Mark(a, "twosided", "Panel");
        var s = Stage4(m, a); var before = Mesh(s, "Mesh___two__Panel");
        var faces = (int[])before.Faces.Clone(); var positions = (float[])before.Positions.Clone();
        int polls = 0, caller = System.Threading.Thread.CurrentThread.ManagedThreadId;
        Action checkpoint = () =>
        {
            Assert.Equal(caller, System.Threading.Thread.CurrentThread.ManagedThreadId);
            if (++polls != 3) return;   // after the scene build and the first face batch, before committing copies
            if (cancel) throw new OperationCanceledException();
            throw new TimeoutException("deadline");
        };
        if (cancel) Assert.Throws<OperationCanceledException>(() => BlenderVehicleRig.RunStage5(s, a, checkpoint: checkpoint));
        else Assert.Throws<TimeoutException>(() => BlenderVehicleRig.RunStage5(s, a, checkpoint: checkpoint));
        Assert.Equal(3, polls); Assert.Same(before, Mesh(s, "Mesh___two__Panel"));
        Assert.Equal(faces, before.Faces); Assert.Equal(positions, before.Positions);
        Assert.DoesNotContain(s.Logs5, l => l.StartsWith("VEHICLE two-sided '", StringComparison.Ordinal));
    }

    static BlenderDeployExport.Result Export(BlenderRigAnim.Stage1 s, BlenderVehicleRig.Args a)
    {
        var x = BlenderVehicleRig.RunStage5(s, a); Assert.Null(s.Fallback); Assert.NotNull(x); Assert.Null(x.Fallback); return x;
    }
    static BlenderRigAnim.MeshData Mesh(BlenderRigAnim.Stage1 s, string name) => Assert.Single(s.Objects.Where(o => o.Name == name)).Mesh;
    static HafModel Model() { var m = new HafModel { Scene = 0 }; m.Scenes.Add(new HafScene()); return m; }
    static BlenderVehicleRig.Args Args()
    {
        var argv = Enumerable.Repeat("", 76).ToList(); argv[0] = "rig"; argv[1] = "scene.glb"; argv[2] = "out.glb"; argv[7] = "15"; argv[8] = "-360"; argv[17] = "0"; argv[21] = "0";
        return BlenderVehicleRig.ParseArgs(argv);
    }
    static void Mark(BlenderVehicleRig.Args a, string role, params string[] names) { a.Names[role] = names.ToList(); foreach (string name in names) a.Marked.Add(name); }
    static BlenderRigAnim.Stage1 Stage4(HafModel m, BlenderVehicleRig.Args a)
    {
        var s = BlenderVehicleRig.RunStage1(m, a); BlenderVehicleRig.RunStage2(s, a); BlenderVehicleRig.RunStage3(s, a); BlenderVehicleRig.RunStage4(s, a);
        Assert.Null(s.Fallback); Assert.Null(s.Dies); return s;
    }
    static void Box(HafModel m, string name, float x, float y, float z, float sx = 1, float sy = 1, float sz = 1)
    {
        var points = new List<float>(); foreach (int dx in new[] { -1,1 }) foreach (int dy in new[] { -1,1 }) foreach (int dz in new[] { -1,1 }) points.AddRange(new[] { x + dx * sx / 2, y + dy * sy / 2, z + dz * sz / 2 });
        var mesh = new HafMesh { Name = name }; mesh.Primitives.Add(new HafPrimitive { Positions = points.ToArray(), Indices = new[] { 0,1,3,0,3,2,4,6,7,4,7,5,0,4,5,0,5,1,2,3,7,2,7,6,0,2,6,0,6,4,1,5,7,1,7,3 } });
        m.Nodes.Add(new HafNode { Name = name, Mesh = m.Meshes.Count }); m.Meshes.Add(mesh); m.Scenes[0].Nodes.Add(m.Nodes.Count - 1);
    }
}
