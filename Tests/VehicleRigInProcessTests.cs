using System;
using System.IO;
using System.Linq;
using Xunit;

public class VehicleRigInProcessTests : IDisposable
{
    readonly string dir = Path.Combine(Path.GetTempPath(), "vehicle-wrapper-" + Guid.NewGuid().ToString("N"));
    public VehicleRigInProcessTests() { Directory.CreateDirectory(dir); }
    public void Dispose() { Directory.Delete(dir, true); }
    string[] Args()
    {
        string src = Path.Combine(dir, "source.glb");
        var m = new HafModel { Scene = 0 }; m.Scenes.Add(new HafScene()); m.Scenes[0].Nodes.Add(0);
        m.Nodes.Add(new HafNode { Name = "Hull", Mesh = 0 }); var mesh = new HafMesh { Name = "Hull" }; m.Meshes.Add(mesh);
        mesh.Primitives.Add(new HafPrimitive { VertexCount = 3, Positions = new float[] { -1,0,0, 1,0,0, 0,1,1 }, Indices = new[] { 0,1,2 } });
        GlbWriter.Write(m, src);
        var a = Enumerable.Repeat("",76).ToArray(); a[0]="rig"; a[1]=src; a[2]=Path.Combine(dir,"out.glb"); a[7]="15"; a[8]="-360"; a[17]="0"; a[21]="0"; return a;
    }

    [Fact]
    public void Sail_only_generate_with_all_reduce_dials_at_zero_writes_a_doubled_canvas_and_Furl()
    {
        var argv = Args(); argv[48] = "Hull"; argv[50] = "0"; argv[52] = "0";
        var parsed = BlenderVehicleRig.ParseArgs(argv.ToList());
        Assert.All(parsed.Reduce.Values, value => Assert.Equal(0d, value));
        Assert.False(parsed.SailFold); Assert.False(parsed.DoubleSided);
        Assert.True(VehicleRigArgLine.IsRigWorkAlone(VehicleRigArgLine.RoleOfNamesFile["sails"], false));

        var outcome = BlenderVehicleRigInProcess.Run(argv);
        Assert.True(outcome.Written, outcome.Error ?? outcome.UseBlender);
        Assert.Null(outcome.UseBlender); Assert.False(outcome.ScriptExit);
        var model = GlbReader.Read(argv[2]);
        Assert.Contains(model.Nodes, node => node.Name == "Sail");
        Assert.Contains(model.Animations, animation => animation.Name == "Furl");
        Assert.Equal(2, model.Meshes.SelectMany(mesh => mesh.Primitives).Sum(p => p.Indices.Length / 3));
        Assert.Contains(outcome.Log, line => line.Contains("VEHICLE SAIL: 1 part(s)"));
        Assert.StartsWith("VEHICLE RIG DONE:", outcome.Log.Last());
    }
    // 2026-12-18, the Sail and Rudder rows' 2-sided box: "sometimes the sails are already double sided so there should be an
    // ability to untick the double sided checkbox so it won't get an extra layer wasting quads and vertices". The source is ONE
    // triangle, so the written file's triangle count is the layer count: 2 with the role's doubling, 1 without - under the
    // Double-sided switch too. The other role's tag changes nothing for this role.
    [Theory]
    [InlineData(48, null, false, 2)]                 // a sail, as every recipe before: doubled
    [InlineData(48, "saildouble=off", false, 1)]     // the box unticked: as authored
    [InlineData(48, "saildouble=off", true, 1)]      // ... and the Double-sided switch leaves it alone as well
    [InlineData(48, "rudderdouble=off", false, 2)]   // the Rudder's tag is not the Sail's
    [InlineData(48, null, true, 2)]                  // the switch alone: one copy, as before
    [InlineData(60, null, false, 2)]                 // a rudder: doubled
    [InlineData(60, "rudderdouble=off", false, 1)]
    [InlineData(60, "rudderdouble=off", true, 1)]
    [InlineData(60, "saildouble=off", false, 2)]
    [InlineData(60, null, true, 2)]
    public void An_unticked_Sail_or_Rudder_box_writes_the_part_as_authored(int namesArg, string tag, bool globalDouble, int triangles)
    {
        var args = Args(); args[namesArg] = "Hull"; args[50] = "0"; args[52] = "0"; if (globalDouble) args[41] = "1";
        var argv = tag == null ? args : args.Concat(new[] { tag }).ToArray();
        var parsed = BlenderVehicleRig.ParseArgs(argv.ToList());
        Assert.Equal(tag != "saildouble=off", parsed.SailDouble); Assert.Equal(tag != "rudderdouble=off", parsed.RudderDouble);

        var outcome = BlenderVehicleRigInProcess.Run(argv);
        Assert.True(outcome.Written, outcome.Error ?? outcome.UseBlender);
        Assert.Null(outcome.UseBlender); Assert.False(outcome.ScriptExit);
        var model = GlbReader.Read(argv[2]);
        Assert.Equal(triangles, model.Meshes.SelectMany(mesh => mesh.Primitives).Sum(p => p.Indices.Length / 3));
        Assert.Equal(namesArg == 48, model.Nodes.Any(node => node.Name == "Sail"));                       // the Sail bone does not depend on the box
        Assert.Equal(namesArg == 48, model.Animations.Any(animation => animation.Name == "Furl"));        // nor does the Furl stance
        bool off = (namesArg == 48 && tag == "saildouble=off") || (namesArg == 60 && tag == "rudderdouble=off");
        string roleLine = outcome.Log.Single(line => line.StartsWith(namesArg == 48 ? "VEHICLE SAIL:" : "VEHICLE RUDDER:"));
        Assert.Equal(off, roleLine.Contains("not doubled") && roleLine.Contains("(" + tag + ")"));
        Assert.Equal(!off, roleLine.Contains("double-sided"));
        Assert.Equal(off, outcome.Log.Any(line => line.StartsWith("VEHICLE not doubled: 1 mesh(es) skipped - the role's doubling is switched off (" + tag + ")")));
        Assert.Equal(triangles == 2, outcome.Log.Any(line => line.StartsWith("VEHICLE double-sided: 1 mesh(es) made two-sided at the source")));
        Assert.StartsWith("VEHICLE RIG DONE:", outcome.Log.Last());
    }

    // The review of the box (2026-12-18): a source can model both sides as two faces in ONE place. A reduce dial's weld merges
    // their vertices and one of the two faces is dropped; with the role's doubling on, the doubling gave the back again. With
    // the box unticked the part would ship one-sided while the log said "as authored" - so the tier says what its weld removed.
    // The source: a hull of one triangle (a part of its own, or the script would split a single mesh into its loose pieces and
    // the two sides would be two parts) and a cloth of one triangle with its back on vertices of their own at the same positions.
    // The cloth's written triangles: 2 when nothing welds (dial 0), 1 once a dial welds with the box unticked (and the WARNING),
    // 2 with the box ticked (the one face left, doubled).
    [Theory]
    [InlineData(48, 62, "0", "saildouble=off", 2, false)]      // dial 0: no weld, both sides ship, nothing to say
    [InlineData(48, 62, "30", "saildouble=off", 1, true)]      // the weld drops the back: said
    [InlineData(48, 62, "-50", "saildouble=off", 1, true)]     // the ADD pass welds too: said
    [InlineData(48, 62, "30", null, 2, false)]                 // ticked: the doubling restores a back, no line
    [InlineData(48, 62, "30", "rudderdouble=off", 2, false)]   // the other role's tag is not this role's
    [InlineData(60, 64, "30", "rudderdouble=off", 1, true)]    // a rudder alike
    [InlineData(60, 64, "30", null, 2, false)]
    public void An_unticked_role_whose_weld_drops_a_back_side_on_its_fronts_positions_says_so(int namesArg, int dialArg, string dial, string tag, int triangles, bool warned)
    {
        string src = Path.Combine(dir, "twin.glb");
        var m = new HafModel { Scene = 0 }; m.Scenes.Add(new HafScene()); m.Scenes[0].Nodes.Add(0); m.Scenes[0].Nodes.Add(1);
        m.Nodes.Add(new HafNode { Name = "Hull", Mesh = 0 }); var hull = new HafMesh { Name = "Hull" }; m.Meshes.Add(hull);
        hull.Primitives.Add(new HafPrimitive { VertexCount = 3, Positions = new float[] { -1,0,-3, 1,0,-3, 0,1,-3 }, Indices = new[] { 0,1,2 } });
        m.Nodes.Add(new HafNode { Name = "Cloth", Mesh = 1 }); var mesh = new HafMesh { Name = "Cloth" }; m.Meshes.Add(mesh);
        mesh.Primitives.Add(new HafPrimitive { VertexCount = 6, Positions = new float[] { -1,0,0, 1,0,0, 0,1,1,  -1,0,0, 1,0,0, 0,1,1 }, Indices = new[] { 0,1,2, 3,5,4 } });
        GlbWriter.Write(m, src);
        var args = Args(); args[1] = src; args[namesArg] = "Cloth"; args[50] = "0"; args[52] = "0"; args[dialArg] = dial;
        var argv = tag == null ? args : args.Concat(new[] { tag }).ToArray();

        var outcome = BlenderVehicleRigInProcess.Run(argv);
        Assert.True(outcome.Written, outcome.Error ?? outcome.UseBlender);
        Assert.Null(outcome.UseBlender); Assert.False(outcome.ScriptExit);
        Assert.Equal(1 + triangles, GlbReader.Read(argv[2]).Meshes.SelectMany(x => x.Primitives).Sum(p => p.Indices.Length / 3));   // the hull's one
        string role = namesArg == 48 ? "SAIL" : "RUDDER";
        var warnings = outcome.Log.Where(line => line.StartsWith("VEHICLE *** WARNING: " + role + " 'Cloth': ")).ToList();
        Assert.Equal(warned ? 1 : 0, warnings.Count);
        if (warned)
        {
            Assert.Contains("the reduce dial's weld removed 1 face(s) that lay exactly on another face", warnings[0]);
            Assert.Contains("The " + (namesArg == 48 ? "Sail" : "Rudder") + " row's 2-sided box is unticked (" + tag + ")", warnings[0]);
            Assert.Contains("tick the box, or set the dial to 0.", warnings[0]);
            // after the tier's own lines: the part's line, the tier's total, then the warning
            int at = outcome.Log.ToList().IndexOf(warnings[0]);
            Assert.StartsWith("VEHICLE " + role + ": 1 part(s) ", outcome.Log.ElementAt(at - 1));
        }
        Assert.DoesNotContain(outcome.Log, line => line.StartsWith("VEHICLE *** WARNING: ") && !line.StartsWith("VEHICLE *** WARNING: " + role + " 'Cloth': "));
    }

    // ... and a back side on ANOTHER material is not welded to its front (the tier welds within a material): faces lie in one
    // place, the weld removes none, both sides ship and there is nothing to warn of.
    [Theory]
    [InlineData(false, 6, 6)]
    [InlineData(true, 9, 8)]
    public void A_back_side_on_another_material_survives_the_weld_and_is_not_warned_of(bool sliver, int rawVertices, int weldedVertices)
    {
        string src = Path.Combine(dir, "lined.glb");
        var m = new HafModel { Scene = 0 }; m.Scenes.Add(new HafScene()); m.Scenes[0].Nodes.Add(0); m.Scenes[0].Nodes.Add(1);
        m.Materials.Add(new HafMaterial { Name = "Canvas" }); m.Materials.Add(new HafMaterial { Name = "Lining" });
        m.Nodes.Add(new HafNode { Name = "Hull", Mesh = 0 }); var hull = new HafMesh { Name = "Hull" }; m.Meshes.Add(hull);
        hull.Primitives.Add(new HafPrimitive { Material = 0, VertexCount = 3, Positions = new float[] { -1,0,-3, 1,0,-3, 0,1,-3 }, Indices = new[] { 0,1,2 } });
        m.Nodes.Add(new HafNode { Name = "Cloth", Mesh = 1 }); var mesh = new HafMesh { Name = "Cloth" }; m.Meshes.Add(mesh);
        float[] canvas = { -1,0,0, 1,0,0, 0,1,1 };
        if (sliver) canvas = canvas.Concat(new float[] { 2,0,0, 2.000001f,0,0, 2,1,0 }).ToArray();
        mesh.Primitives.Add(new HafPrimitive { Material = 0, VertexCount = canvas.Length / 3, Positions = canvas, Indices = sliver ? new[] { 0,1,2, 3,4,5 } : new[] { 0,1,2 } });
        mesh.Primitives.Add(new HafPrimitive { Material = 1, VertexCount = 3, Positions = new float[] { -1,0,0, 1,0,0, 0,1,1 }, Indices = new[] { 0,2,1 } });
        GlbWriter.Write(m, src);
        var args = Args(); args[1] = src; args[48] = "Cloth"; args[50] = "0"; args[52] = "0"; args[62] = "30";
        var argv = args.Concat(new[] { "saildouble=off" }).ToArray();

        var outcome = BlenderVehicleRigInProcess.Run(argv);
        Assert.True(outcome.Written, outcome.Error ?? outcome.UseBlender);
        Assert.Null(outcome.UseBlender); Assert.False(outcome.ScriptExit);
        Assert.Equal(1 + 2, GlbReader.Read(argv[2]).Meshes.SelectMany(x => x.Primitives).Sum(p => p.Indices.Length / 3));   // the hull's one, the cloth's two
        Assert.Contains(outcome.Log, line => line.Contains($"(welded from {rawVertices} raw;") && line.StartsWith($"VEHICLE SAIL 'Cloth': {weldedVertices} -> "));
        Assert.DoesNotContain(outcome.Log, line => line.StartsWith("VEHICLE *** WARNING: "));
    }

    [Theory]
    [InlineData(null,null,true)] [InlineData("", "csharp",true)] [InlineData("blender","csharp",false)]
    [InlineData("csharp","blender",true)] [InlineData(" CSharp ","blender",true)] [InlineData("unknown", "bad",true)]
    public void Route_precedence_preserves_explicit_choices_and_uses_the_factory_default(string recipe,string editor,bool expected)
        => Assert.Equal(expected,BlenderVehicleRigInProcess.UseCSharp(recipe,editor));
    // the factory default - neither the recipe nor the preference names a backend - is the C# route (2026-10-27); a recipe pinned
    // to Blender still wins over it
    [Fact]
    public void The_factory_default_backend_is_csharp_and_a_pinned_recipe_still_wins()
    {
        Assert.Equal("csharp", BlenderVehicleRigInProcess.FactoryDefaultRoute);
        Assert.True(BlenderVehicleRigInProcess.UseCSharp("", BlenderVehicleRigInProcess.FactoryDefaultRoute));
        Assert.True(BlenderVehicleRigInProcess.UseCSharp(null, BlenderVehicleRigInProcess.FactoryDefaultRoute));
        Assert.False(BlenderVehicleRigInProcess.UseCSharp("blender", BlenderVehicleRigInProcess.FactoryDefaultRoute));
    }
    [Theory]
    [InlineData(null, null)]
    [InlineData("", "")]
    [InlineData(" ", " ")]
    [InlineData("unknown", "invalid")]
    public void Missing_or_unrecognized_routes_reach_the_factory_default(string recipe, string preference)
        => Assert.True(BlenderVehicleRigInProcess.UseCSharp(recipe, preference));

    [Fact]
    public void Timing_labels_describe_the_CSharp_stage_boundaries_and_keep_completion_last()
    {
        var result = BlenderVehicleRigInProcess.Run(Args());
        Assert.True(result.Written, result.UseBlender ?? result.Error);
        var timing = result.Log.Where(l => l.StartsWith("VEHICLE timing:", StringComparison.Ordinal)).ToList();
        var labels = timing.Select(l => System.Text.RegularExpressions.Regex.Match(l,
            @"^VEHICLE timing: (.+?)\s+[0-9]+\.[0-9]s$").Groups[1].Value).ToArray();
        Assert.Equal(new[] { "import", "prep", "reduce", "rig + skin + join", "clips", "mesh + export prep", "export (glb)" }, labels);
        Assert.StartsWith("VEHICLE RIG DONE:", result.Log.Last());
    }
    [Fact]
    public void Writes_and_atomically_replaces_a_readable_rig_with_ordered_completion_log()
    {
        var a=Args(); File.WriteAllText(a[2],"old"); var o=BlenderVehicleRigInProcess.Run(a);
        Assert.True(o.Written,o.UseBlender); Assert.False(o.ScriptExit); Assert.Null(o.UseBlender);
        var back=GlbReader.Read(a[2]); Assert.Single(back.Skins); Assert.Single(back.Meshes);
        Assert.StartsWith("VEHICLE RIG DONE:",o.Log.Last()); Assert.Empty(Directory.GetFiles(dir,"*.tmp"));
    }
    [Fact]
    public void A_failed_final_write_does_not_claim_completion_or_leave_a_temporary_file()
    {
        var a=Args(); Directory.CreateDirectory(a[2]); var o=BlenderVehicleRigInProcess.Run(a);
        Assert.False(o.Written); Assert.Null(o.UseBlender); Assert.Contains("could not be written",o.Error); Assert.DoesNotContain(o.Log,l=>l.StartsWith("VEHICLE RIG DONE:"));
        Assert.True(Directory.Exists(a[2])); Assert.Empty(Directory.GetFiles(dir,"*.tmp"));
    }
    [Theory] [InlineData(false)] [InlineData(true)]
    public void Cancellation_or_deadline_after_temp_write_preserves_the_old_output_and_cleans_up(bool cancel)
    {
        var a=Args(); File.WriteAllText(a[2],"old"); int ticks=0;
        Action checkpoint=()=> { if (++ticks==8) { if(cancel) throw new OperationCanceledException(); throw new TimeoutException("deadline"); } };
        if(cancel) Assert.Throws<OperationCanceledException>(()=>BlenderVehicleRigInProcess.Run(a,checkpoint));
        else { var o=BlenderVehicleRigInProcess.Run(a,checkpoint); Assert.False(o.Written); Assert.Contains("deadline",o.Error); Assert.Null(o.UseBlender); }
        Assert.Equal(8,ticks); Assert.Equal("old",File.ReadAllText(a[2])); Assert.Empty(Directory.GetFiles(dir,"*.tmp"));
    }
    [Theory] [InlineData(false)] [InlineData(true)]
    public void Two_sided_finishing_observes_cancellation_or_deadline_before_completing_the_pass(bool cancel)
    {
        var a = Args().Concat(new[] { "twosided=Hull" }).ToArray();
        File.WriteAllText(a[2], "old"); int ticks = 0;
        // Six checkpoints reach stage 5 with these arguments. The next poll must be inside the
        // new visibility pass, before it finishes, rather than after the entire export is prepared.
        Action checkpoint = () => { if (++ticks == 7) { if (cancel) throw new OperationCanceledException(); throw new TimeoutException("deadline"); } };
        if (cancel) Assert.Throws<OperationCanceledException>(() => BlenderVehicleRigInProcess.Run(a, checkpoint));
        else
        {
            var o = BlenderVehicleRigInProcess.Run(a, checkpoint);
            Assert.False(o.Written); Assert.Contains("deadline", o.Error); Assert.Null(o.UseBlender);
            Assert.DoesNotContain(o.Log, l => l.StartsWith("VEHICLE two-sided '", StringComparison.Ordinal));
        }
        Assert.Equal(7, ticks); Assert.Equal("old", File.ReadAllText(a[2])); Assert.Empty(Directory.GetFiles(dir, "*.tmp"));
    }

    [Theory]
    [InlineData(false, false)] [InlineData(false, true)]
    [InlineData(true, false)] [InlineData(true, true)]
    public void Interrupted_inside_out_or_double_sided_finishing_preserves_the_previous_output(bool doubleSided, bool cancel)
    {
        var a = Args(); a[doubleSided ? 41 : 46] = "1";
        File.WriteAllText(a[2], "old"); int ticks = 0;
        // Six wrapper polls reach stage 5; poll seven must be within finishing,
        // before its completed mesh and logs are published.
        Action checkpoint = () => {
            if (++ticks != 7) return;
            if (cancel) throw new OperationCanceledException();
            throw new TimeoutException("deadline");
        };
        if (cancel) Assert.Throws<OperationCanceledException>(() => BlenderVehicleRigInProcess.Run(a, checkpoint));
        else
        {
            var result = BlenderVehicleRigInProcess.Run(a, checkpoint);
            Assert.False(result.Written); Assert.Null(result.UseBlender); Assert.Contains("deadline", result.Error);
            Assert.DoesNotContain(result.Log, l => l.StartsWith("VEHICLE inside-out fix:", StringComparison.Ordinal)
                || l.StartsWith("VEHICLE double-sided '", StringComparison.Ordinal)
                || l.StartsWith("VEHICLE RIG DONE:", StringComparison.Ordinal));
        }
        Assert.Equal(7, ticks); Assert.Equal("old", File.ReadAllText(a[2]));
        Assert.Empty(Directory.GetFiles(dir, "*.tmp"));
    }
    [Theory] [InlineData(false)] [InlineData(true)]
    public void Script_exit_and_known_death_do_not_fall_back_or_replace_output(bool dies)
    {
        var a=Args(); File.WriteAllText(a[2],"old"); if(dies)a[7]="15.0";else a[4]="Missing";
        var o=BlenderVehicleRigInProcess.Run(a); Assert.True(o.ScriptExit); Assert.False(o.Written); Assert.Null(o.UseBlender);
        if(dies)Assert.Contains("ValueError",o.ScriptError);else Assert.Contains(o.Log,l=>l.StartsWith("VEHICLE ERROR"));
        Assert.Equal("old",File.ReadAllText(a[2]));
    }
    [Theory] [InlineData("preview")] [InlineData("reader")]
    public void Named_limits_and_reader_failures_preserve_existing_output(string kind)
    {
        var a=Args(); File.WriteAllText(a[2],"old"); if(kind=="preview")a[3]="preview.fbx";else if(kind=="fast")a[0]="rigfast";else File.WriteAllText(a[1],"broken");
        var o=BlenderVehicleRigInProcess.Run(a); Assert.False(o.Written); Assert.False(o.ScriptExit); Assert.NotNull(o.UseBlender); Assert.Equal("old",File.ReadAllText(a[2]));
    }
    // the fast path runs in C# since 2026-11-16: on a source without an armature it is the script's own exit, and the old output stays
    [Fact]
    public void The_fast_path_on_a_source_without_an_armature_is_the_scripts_exit_and_keeps_the_output()
    {
        var a=Args(); File.WriteAllText(a[2],"old"); a[0]="rigfast";
        var o=BlenderVehicleRigInProcess.Run(a); Assert.True(o.ScriptExit); Assert.False(o.Written); Assert.Null(o.UseBlender);
        Assert.Contains(o.Log,l=>l=="VEHICLE ERROR: rigfast requested but the source has no armature"); Assert.Equal("old",File.ReadAllText(a[2]));
    }
    // review of #188: a locked output is a reported write failure, not a Blender run with a fresh five minutes to the same locked file
    [Fact]
    public void A_locked_output_is_a_reported_failure_not_a_Blender_fallback()
    {
        var a=Args(); File.WriteAllText(a[2],"old");
        using(var hold=new FileStream(a[2],FileMode.Open,FileAccess.Read,FileShare.None))
        {
            var o=BlenderVehicleRigInProcess.Run(a);
            Assert.False(o.Written); Assert.False(o.ScriptExit); Assert.Null(o.UseBlender); Assert.Contains("could not be written",o.Error);
        }
        Assert.Equal("old",File.ReadAllText(a[2])); Assert.Empty(Directory.GetFiles(dir,"*.tmp"));
    }
    // review of #188/#191: acceptance expects a Blender fallback only for a source the C# does not read
    [Theory]
    [InlineData("m.fbx","a .fbx source: Blender's own importer, until the native reader",false)]
    [InlineData("m.FBX","a .fbx source: Blender's own importer, until the native reader",false)]   // since 6e an .fbx is read: its old extension fallback is no longer expected
    [InlineData("m.FBX","the FBX reader leaves this file to Blender by name: shape keys (not modelled)",true)]
    [InlineData("m.obj","a .obj source: Blender's own importer",true)]
    [InlineData("m.blend","a .blend source: Blender's own importer",true)]
    [InlineData("m.fbx","the C# rig run failed (Exception: x)",false)]
    [InlineData("m.fbx","a .obj source: Blender's own importer",false)]
    [InlineData("m.obj","x",false)]
    [InlineData("m.glb","the C# reader cannot handle this input: x",false)] [InlineData("m.gltf","the C# rig run failed (Exception: x)",false)]
    [InlineData("m.glb","stage 5: the GLB export (image 3: a JPEG whose alpha is read (the exporter writes it again as PNG)) is not modelled yet",false)]
    [InlineData("m.glb","stage 3: the tread rig is not modelled yet",false)] [InlineData("m.fbx","",false)] [InlineData("m.fbx",null,false)] [InlineData(null,"x",false)]
    public void Only_an_unreadable_source_is_an_expected_fallback(string source,string reason,bool expected) => Assert.Equal(expected,BlenderVehicleRigInProcess.ExpectedFallback(source,reason));
    [Fact]
    public void Merge_uses_the_same_reader_and_a_missing_second_model_is_the_scripts_exit()
    {
        var a=Args(); var merged=a.Concat(new[]{"merge2="+a[1]+"|3,0,0|0,0,0|1"}).ToArray();
        var o=BlenderVehicleRigInProcess.Run(merged); Assert.True(o.Written,o.UseBlender); Assert.Contains(o.Log,l=>l.StartsWith("VEHICLE MERGE:"));
        merged[76]="merge2="+a[1]+".missing|0,0,0|0,0,0|1"; var bad=BlenderVehicleRigInProcess.Run(merged); Assert.True(bad.ScriptExit); Assert.Null(bad.UseBlender);
    }
    [Theory]
    [InlineData(false)] [InlineData(true)]
    public void JPEG_alpha_declines_before_reduction_and_preserves_the_previous_output(bool ignore)
    {
        var a = Args(); var m = GlbReader.Read(a[1]);
        m.Materials.Add(new HafMaterial { Name = "Glass", AlphaMode = "BLEND", BaseColorTexture = 0 });
        m.Textures.Add(new HafTexture { Source = 0 });
        m.Images.Add(new HafImage { Name = "Photo", MimeType = "image/jpeg", Bytes = new byte[] { 255, 216, 255, 224, 0, 0 } });
        m.Meshes[0].Primitives[0].Material = 0;
        if (ignore)
        {
            m.Nodes[0].Name = "Discard"; a[9] = "Discard";
            m.Nodes.Add(new HafNode { Name = "Hull", Mesh = 1 }); m.Scenes[0].Nodes.Add(1);
            var mesh = new HafMesh { Name = "Hull" }; m.Meshes.Add(mesh);
            mesh.Primitives.Add(new HafPrimitive { VertexCount = 3, Positions = new float[] { -1,0,0, 1,0,0, 0,1,1 }, Indices = new[] { 0,1,2 } });
        }
        GlbWriter.Write(m, a[1]); File.WriteAllText(a[2], "old"); int ticks = 0;
        var result = BlenderVehicleRigInProcess.Run(a, () => ticks++);
        if (ignore) { Assert.True(result.Written, result.UseBlender); Assert.Null(result.UseBlender); }
        else
        {
            Assert.Contains("JPEG whose alpha is read", result.UseBlender); Assert.False(result.Written);
            Assert.Equal(2, ticks); Assert.Equal("old", File.ReadAllText(a[2]));
            Assert.DoesNotContain(result.Log, l => l.StartsWith("VEHICLE armature:") || l.StartsWith("VEHICLE RIG DONE:"));
        }
    }

    [Theory]
    [InlineData("BLEND")]
    [InlineData("MASK")]
    public void JPEG_alpha_generation_writes_a_native_rig_and_keeps_its_source_encoding(string mode)
    {
        var a = Args(); var m = GlbReader.Read(a[1]);
        m.Materials.Add(new HafMaterial { Name = "Glass", AlphaMode = mode, BaseColorTexture = 0, BaseColorFactor = new[] { 1d,1d,1d,.5 } });
        m.Textures.Add(new HafTexture { Source = 0 });
        byte[] jpeg = { 255,216,255,224,0,16,74,70,73,70,0,1,1,0,0,1,0,1,0,0,255,192,0,17,8,0,2,0,4,3,1,34,0,2,17,1,3,17,1,255,217 };
        m.Images.Add(new HafImage { Name = "Photo", MimeType = "image/jpeg", Bytes = jpeg });
        m.Meshes[0].Primitives[0].Material = 0;
        GlbWriter.Write(m,a[1]); File.WriteAllText(a[2],"old"); a[17] = "2";
        var result = BlenderVehicleRigInProcess.Run(a);
        Assert.True(result.Written,result.UseBlender); Assert.Null(result.UseBlender);
        var written = GlbReader.Read(a[2]);
        Assert.Equal(mode,written.Materials[0].AlphaMode);
        Assert.Equal(.5,written.Materials[0].BaseColorFactor[3]);
        Assert.Single(written.Images); Assert.Equal("image/jpeg",written.Images[0].MimeType);
        Assert.Equal(jpeg,written.Images[0].Bytes);
        Assert.NotEmpty(written.Meshes); Assert.NotEmpty(written.Nodes);
        var slim = BlenderRigAnimInProcess.Run(a[2], a[2] + ".slim.glb",
            BlenderRigAnimInProcess.Argv(0,"","Spin","",true,"0,0,0",true,"",false,"",true,"",false));
        Assert.True(slim.Written, slim.UseBlender ?? string.Join("\n",slim.Log));
        Assert.Single(slim.RetainedJpegAlphaImages);
        var prepared = GlbReader.Read(a[2] + ".slim.glb");
        Assert.Equal(jpeg, prepared.Images[0].Bytes); Assert.Equal("image/jpeg", prepared.Images[0].MimeType);
    }

    [Fact]
    public void A_specular_glossiness_material_generates_in_csharp_with_its_roughness_composed()
    {
        // #364 moved spec-gloss from Blender to C#: the preflight and the export must both compose the roughness, or the
        // model goes back to Blender with nothing to say so (review 8: a plant there passed every gate)
        var a = Args(); var m = GlbReader.Read(a[1]);
        var rgba = new byte[2 * 2 * 4];
        for (int i = 0; i < rgba.Length; i += 4) { rgba[i] = 40; rgba[i + 1] = 40; rgba[i + 2] = 40; rgba[i + 3] = 255; }
        // an opaque PNG, the shape #364 measured (glossiness from the factor; an alpha channel stays with Blender by name)
        m.Images.Add(new HafImage { Name = "SpecGloss", MimeType = "image/png", Bytes = PngCodec.Encode(2, 2, rgba, false) });
        m.Textures.Add(new HafTexture { Source = 0 });
        m.Materials.Add(new HafMaterial { Name = "Paint", ExtensionsJson = "{\"KHR_materials_pbrSpecularGlossiness\":{\"glossinessFactor\":0.25,\"specularGlossinessTexture\":{\"index\":0}}}" });
        m.Meshes[0].Primitives[0].Material = 0;
        GlbWriter.Write(m, a[1]);
        var result = BlenderVehicleRigInProcess.Run(a);
        Assert.True(result.Written, result.UseBlender); Assert.Null(result.UseBlender);
        var written = GlbReader.Read(a[2]);
        var material = Assert.Single(written.Materials);
        Assert.Equal(0.0, material.MetallicFactor);
        Assert.Equal(1.0, material.RoughnessFactor);
        Assert.InRange(material.MetallicRoughnessTexture, 0, written.Textures.Count - 1);
        var texture = written.Textures[material.MetallicRoughnessTexture];
        var pixels = PngCodec.Decode(written.Images[texture.Source].Bytes, out var info, out string why);
        Assert.True(pixels != null, why);
        Assert.Equal((2, 2), (info.Width, info.Height));
        // The roughness is 0.75, which rounds to 191 in the texture's green channel.
        Assert.Equal(Enumerable.Repeat(new byte[] { 255, 191, 255, 255 }, 4).SelectMany(pixel => pixel), pixels);
    }

    [Fact]
    public void Material_preflight_keeps_the_import_context_and_supported_output_unchanged()
    {
        var tokens = Args(); var m = GlbReader.Read(tokens[1]);
        m.Materials.Add(new HafMaterial { Name = "Paint", BaseColorFactor = new double[] { .2,.4,.6,1 } });
        m.Meshes[0].Primitives[0].Material = 0;
        var a = BlenderVehicleRig.ParseArgs(tokens.ToList()); a.Bright1 = 1.5;
        var s = BlenderVehicleRig.RunStage1(m, a); var names = s.Names.MaterialOf; var order = s.Names.MaterialsInOrder;
        Assert.Null(BlenderVehicleRig.ExportMaterialFallback(s, a));
        Assert.Same(m, s.Model); Assert.Same(names, s.Names.MaterialOf); Assert.Same(order, s.Names.MaterialsInOrder);
        Assert.Equal(.2, m.Materials[0].BaseColorFactor[0]);
        BlenderVehicleRig.RunStage2(s, a); BlenderVehicleRig.RunStage3(s, a); BlenderVehicleRig.RunStage4(s, a);
        var export = BlenderVehicleRig.RunStage5(s, a);
        Assert.Null(s.Fallback); Assert.Null(export.Fallback);
        Assert.Equal((double)(float)((double)(float).2 * 1.5), (double)export.MaterialRows.Materials[0]["pbrMetallicRoughness"]["baseColorFactor"][0]);
    }

}
