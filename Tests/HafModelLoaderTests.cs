using System;
using System.IO;
using System.Linq;
using Xunit;

// Step 6e of the native FBX reader: editor/HafModelLoader.cs - the one loader of a model source for the in-process ports - and
// the routes that read through it (BlenderVehicleRig.SourceFallback, BlenderVehicleRigInProcess.ExpectedFallback,
// BlenderRigAnim.RunStage1). The FBX reader itself is held to Blender by tools/fbx_model_drill.sh and the Fbx*Tests.
public class HafModelLoaderTests
{
    [Fact]
    public void The_loader_reads_gltf_and_fbx_and_names_the_rest()
    {
        Assert.True(HafModelLoader.CanRead("a.glb")); Assert.True(HafModelLoader.CanRead("A.GLTF")); Assert.True(HafModelLoader.CanRead(" x.fbx "));
        Assert.False(HafModelLoader.CanRead("a.obj")); Assert.False(HafModelLoader.CanRead("a.blend")); Assert.False(HafModelLoader.CanRead(null)); Assert.False(HafModelLoader.CanRead(""));
        Assert.True(HafModelLoader.IsFbx("D:/3DModels/robo.FBX")); Assert.False(HafModelLoader.IsFbx("robo.glb"));
        Assert.Throws<NotSupportedException>(() => HafModelLoader.Read("model.obj", out _));
        // a missing file is the reader's own exception, not a named leave
        string missing = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N") + ".fbx");
        Assert.ThrowsAny<IOException>(() => HafModelLoader.Read(missing, out _));
        Assert.True(HafModelLoader.IsNamedFbxLeave(HafModelLoader.FbxLeavePrefix + "a camera or light"));
        Assert.False(HafModelLoader.IsNamedFbxLeave("the C# reader cannot handle this input: x")); Assert.False(HafModelLoader.IsNamedFbxLeave(null));
    }

    [Fact]
    public void An_fbx_source_is_no_longer_left_by_extension_and_a_named_fbx_leave_is_an_expected_fallback()
    {
        Assert.Null(BlenderVehicleRig.SourceFallback(new BlenderVehicleRig.Args { Input = "tank.fbx" }));
        Assert.Null(BlenderVehicleRig.SourceFallback(new BlenderVehicleRig.Args { Input = "tank.glb" }));
        Assert.Equal("a .obj source: Blender's own importer", BlenderVehicleRig.SourceFallback(new BlenderVehicleRig.Args { Input = "tank.obj" }));
        Assert.Equal("a .blend source: Blender's own importer", BlenderVehicleRig.SourceFallback(new BlenderVehicleRig.Args { Input = "tank.blend" }));
        // the vehicle acceptance expects a source the C# does not read, and an .fbx the FBX reader leaves by name; nothing else
        Assert.True(BlenderVehicleRigInProcess.ExpectedFallback("tank.obj", "a .obj source: Blender's own importer"));
        Assert.True(BlenderVehicleRigInProcess.ExpectedFallback("tank.fbx", HafModelLoader.FbxLeavePrefix + "shape keys (not modelled)"));
        Assert.False(BlenderVehicleRigInProcess.ExpectedFallback("tank.fbx", "a .fbx source: Blender's own importer, until the native reader"));
        Assert.False(BlenderVehicleRigInProcess.ExpectedFallback("tank.glb", "the C# reader cannot handle this input: Draco"));
        // rig_anim's stage 1 declines a .blend source by its extension still, an .fbx no longer (the model decides)
        var m = new HafModel { Generator = "test" };
        var blend = BlenderRigAnim.RunStage1(m, BlenderRigAnim.ParseArgs(new[] { "rig.blend", "out.glb", "0", "", "", "0", "0", "0,0,0", "0", "", "0", "", "0", "", "0" }));
        Assert.Equal("a .blend source: Blender's own importer", blend.Fallback);
        var fbx = BlenderRigAnim.RunStage1(m, BlenderRigAnim.ParseArgs(new[] { "rig.fbx", "out.glb", "0", "", "", "0", "0", "0,0,0", "0", "", "0", "", "0", "", "0" }));
        Assert.DoesNotContain(".fbx source", fbx.Fallback ?? "");
    }
    static string Fixture(string name) => Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "Fixtures", "fbx_loader", name + ".fbx");

    [Fact]
    public void Static_fbx_loads_for_the_Factory_and_the_vehicle_probe()
    {
        var model = HafModelLoader.ReadForVehicle(Fixture("static"), out string leave);
        Assert.Null(leave); Assert.NotNull(model); Assert.Single(model.Meshes);
        Assert.Equal("Mesh", Assert.Single(VehicleProbe.Run(model).Parts).Name);
    }

    [Fact]
    public void A_skinned_animated_fbx_still_loads_for_the_Factory_but_the_vehicle_route_names_its_pose_limit()
    {
        string path = Fixture("animated_skin");
        var model = HafModelLoader.Read(path, out string leave);
        Assert.Null(leave); Assert.NotEmpty(model.Skins); Assert.NotEmpty(model.Animations);
        Assert.Null(HafModelLoader.ReadForVehicle(path, out leave));
        Assert.StartsWith(HafModelLoader.FbxVehicleLeavePrefix, leave);
        Assert.True(BlenderVehicleRigInProcess.ExpectedFallback(path, leave));
        Assert.Throws<NotSupportedException>(() => HafModelLoader.ReadForVehicleOrThrow(path));
        string output = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N") + ".glb");
        var argv = Enumerable.Repeat("", 76).ToArray();
        argv[0] = "rig"; argv[1] = path; argv[2] = output; argv[7] = "15"; argv[8] = "-360"; argv[17] = "0"; argv[21] = "0";
        var run = BlenderVehicleRigInProcess.Run(argv);
        Assert.Equal(leave, run.UseBlender); Assert.False(run.Written); Assert.False(File.Exists(output));
        // The same context guard applies to merge2: the primary can be glTF while the declined second input is FBX.
        Assert.True(BlenderVehicleRigInProcess.ExpectedFallback("primary.glb", leave));
    }

    [Theory]
    [InlineData("source.fbx", true, false, true)]
    [InlineData("source.FBX", false, true, true)]
    [InlineData("source.fbx", false, false, false)]
    [InlineData("source.glb", true, true, false)]
    [InlineData("source.gltf", true, true, false)]
    public void The_vehicle_limit_is_specific_to_FBX_skin_or_animation(string source, bool skin, bool animation, bool declines)
    {
        var model = new HafModel();
        if (skin) model.Skins.Add(new HafSkin());
        if (animation) model.Animations.Add(new HafAnimation());
        Assert.Equal(declines, HafModelLoader.VehicleImportFallback(source, model) != null);
    }

    // The rig route's direct-import limit (2026-11-03, the light assault mech): rig_anim.py on the FBX route imports the .fbx
    // directly, the reader is Blender's glTF round trip of it, and the two rigs are not the same - the GLB route baked scattered
    // pieces. A skinned or animated .fbx leaves to the FBX route by name; a static one is read as before.
    [Theory]
    [InlineData("source.fbx", true, false, true)]
    [InlineData("source.FBX", false, true, true)]
    [InlineData("source.fbx", false, false, false)]
    [InlineData("source.glb", true, true, false)]
    [InlineData("source.gltf", true, true, false)]
    public void The_rig_limit_is_specific_to_FBX_skin_or_animation(string source, bool skin, bool animation, bool declines)
    {
        var model = new HafModel();
        if (skin) model.Skins.Add(new HafSkin());
        if (animation) model.Animations.Add(new HafAnimation());
        string why = HafModelLoader.RigImportFallback(source, model);
        Assert.Equal(declines, why != null);
        if (declines) { Assert.StartsWith(HafModelLoader.FbxRigLeavePrefix, why); Assert.True(HafModelLoader.IsNamedFbxLeave(why)); }
    }

    [Fact]
    public void A_skinned_animated_fbx_leaves_the_rig_route_to_Blender_by_name_and_a_static_one_does_not()
    {
        Assert.NotNull(HafModelLoader.ReadForRig(Fixture("static"), out string leave)); Assert.Null(leave);
        string path = Fixture("animated_skin");
        Assert.NotNull(HafModelLoader.Read(path, out leave)); Assert.Null(leave);   // the reader itself takes it
        Assert.Null(HafModelLoader.ReadForRig(path, out leave));
        Assert.StartsWith(HafModelLoader.FbxRigLeavePrefix, leave);
        Assert.True(HafModelLoader.IsNamedFbxLeave(leave));   // an EXPECTED fallback for the Factory's route bookkeeping, not a crash
        // the in-process run names it before any stage runs: no file, no RIGANIM line, the Factory takes its FBX route
        string output = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N") + ".glb");
        var argv = BlenderRigAnimInProcess.Argv(0, "", "", "", true, "0,0,0", true, "", false, "", false, "", false);
        var run = BlenderRigAnimInProcess.Run(path, output, argv);
        Assert.Equal(leave, run.UseBlender); Assert.False(run.Written); Assert.False(run.ScriptExit); Assert.Empty(run.Log); Assert.False(File.Exists(output));
        // deploy_convert.py imports an .fbx directly too: the same leave, before any step
        var deploy = BlenderDeployInProcess.Run(path, output, BlenderDeployInProcess.Argv("0", "24", "", "", "", "", "", "", "", "", "", "", "", "", "", "", "", "", ""));
        Assert.Equal(leave, deploy.UseBlender); Assert.False(deploy.Written); Assert.False(File.Exists(output));
    }

    [Fact]
    public void A_stopped_texture_search_is_remembered_for_the_file_as_it_was_read_and_the_refusal_names_a_way_that_works()
    {
        // search_cut.fbx: its colour texture names nowhere\deck.png, which is searched for. search_cut_leave.fbx: the same,
        // and a metallic texture repeating four times - a named leave of the reader (Blender writes it as
        // KHR_texture_transform, found or not: a metallic map that is not found is still written, white).
        // Review of PR #329: none of this had a test.
        string dir = Path.Combine(Path.GetTempPath(), "haf-loader-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(Path.Combine(dir, "sub"));
        string name = "boat-" + Guid.NewGuid().ToString("N") + ".fbx", fbx = Path.Combine(dir, name);
        var said = new System.Collections.Generic.List<string>(); var before = HafModelLoader.Notice;
        try
        {
            File.Copy(Fixture("search_cut"), fbx);
            HafModelLoader.Notice = m => { if (m.StartsWith(name, StringComparison.Ordinal)) lock (said) said.Add(m); };
            Assert.Null(HafModelLoader.SearchCutOf(Path.Combine(dir, "boat.glb")));       // another kind of file
            Assert.Null(HafModelLoader.SearchCutOf(Path.Combine(dir, "absent.fbx")));     // one the reader cannot read: Blender's to judge
            Assert.Null(HafModelLoader.BlenderSearchRefusal(Path.Combine(dir, "absent.fbx")));

            HafModelLoader.SearchBudgetOverride = 1;   // the folder itself, the .fbx and sub are three entries: the walk stops
            string cut = HafModelLoader.SearchCutOf(fbx, out string leave);
            Assert.Contains("1 texture file(s) not found in the first 1 files and folders of " + dir + " (deck.png)", cut);
            Assert.Null(leave);
            Assert.Equal(new[] { name + ": " + cut }, said.ToArray());                    // said once, by the read
            string refusal = HafModelLoader.BlenderSearchRefusal(fbx);
            Assert.StartsWith(name + " goes to Blender here, and Blender would search a whole drive", refusal);
            Assert.Contains("Open the .fbx in the Model Cutter or the Model Fuser instead", refusal);
            Assert.EndsWith("\n\n" + cut, refusal);

            // the last read's answer while the file is as that read found it: no second read (nothing is said again) ...
            HafModelLoader.SearchBudgetOverride = 1000;
            Assert.Equal(cut, HafModelLoader.SearchCutOf(fbx));
            Assert.Single(said);
            // ... and a file written since is read again: at this budget the walk ends, the texture is simply not there
            File.SetLastWriteTimeUtc(fbx, File.GetLastWriteTimeUtc(fbx).AddMinutes(1));
            Assert.Null(HafModelLoader.SearchCutOf(fbx));
            Assert.Null(HafModelLoader.BlenderSearchRefusal(fbx));

            // a file the reader leaves by name is one the door refuses too: the refusal does not send the user there
            File.Copy(Fixture("search_cut_leave"), fbx, true);
            File.SetLastWriteTimeUtc(fbx, File.GetLastWriteTimeUtc(fbx).AddMinutes(2));
            HafModelLoader.SearchBudgetOverride = 1;
            Assert.Null(HafModelLoader.Read(fbx, out string named));
            Assert.Contains("KHR_texture_transform", named);
            cut = HafModelLoader.SearchCutOf(fbx, out leave);
            Assert.Contains("2 texture file(s) not found in the first 1 files and folders of " + dir + " (deck.png, metal.png)", cut); Assert.Contains("KHR_texture_transform", leave);
            refusal = HafModelLoader.BlenderSearchRefusal(fbx);
            Assert.StartsWith(name + " is left to Blender by name (", refusal);
            Assert.Contains("The Model Cutter and the Model Fuser cannot convert it either", refusal);
            Assert.DoesNotContain("instead", refusal);
            Assert.EndsWith("\n\n" + cut, refusal);
        }
        finally
        {
            HafModelLoader.SearchBudgetOverride = null; HafModelLoader.Notice = before;
            try { Directory.Delete(dir, true); } catch { }
        }
    }
    // The scene's frame rate (2026-12-10, review 7: 183_P.fbx at 30 fps ended its clips at 0.625 s on the C# route, 0.5 s in
    // Blender). bpy.ops.import_scene.fbx sets render.fps = round(real_fps) and fps_base = fps / real_fps from the file, and the
    // glTF exporter divides every key's frame by fps * fps_base; the glTF importer never sets it (24). The ends below are
    // Blender 5.1's: vehicle_rig.py on these fixtures, AUTO, Spin 0..15 -360 (static_24fps = TimeMode 11, static_30fps = TimeMode 6,
    // static_2997fps = TimeMode 9; one cube, tools/fbx-drill/fbx_fps_fixtures.py).
    [Theory]
    [InlineData("static_24fps", 24.0, 0.625)]
    [InlineData("static_30fps", 30.0, 0.5)]
    [InlineData("static_2997fps", 30.0 * (double)(float)(30.0 / (30.0 / 1.001)), 0.4995004761821399)]
    public void A_static_fbx_exports_its_clips_at_the_files_frame_rate_through_the_loader(string name, double sceneFps, double end)
    {
        string path = Fixture(name);
        var model = HafModelLoader.ReadForVehicle(path, out string leave);
        Assert.Null(leave);
        Assert.Equal(sceneFps, model.SceneFps);
        string output = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N") + ".glb");
        try
        {
            var argv = Enumerable.Repeat("", 76).ToArray();
            argv[0] = "rig"; argv[1] = path; argv[2] = output; argv[6] = "AUTO"; argv[7] = "15"; argv[8] = "-360";
            var run = BlenderVehicleRigInProcess.Run(argv);
            Assert.True(run.Written, run.UseBlender ?? run.Error);
            var samplers = SamplerInputs(output);
            Assert.Equal(6, samplers.Count);
            Assert.All(samplers, smp =>
            {
                Assert.Equal(end, smp.max);   // the accessor's max: the Python double frame / (fps * fps_base)
                // every key time: (float)(frame / (fps * fps_base)) of a whole frame in 0..15, the last one frame 15
                Assert.All(smp.times, t =>
                {
                    double frame = Math.Round(t * sceneFps);
                    Assert.InRange(frame, 0.0, 15.0);
                    Assert.Equal((float)(frame / sceneFps), t);
                });
                Assert.Equal((float)(15.0 / sceneFps), smp.times[smp.times.Length - 1]);
            });
        }
        finally { try { File.Delete(output); } catch { } }
    }

    [Fact]
    public void A_gltf_keeps_the_startup_scenes_frame_rate()
        => Assert.Equal(BlenderChannelExport.DefaultFps, new HafModel().SceneFps);

    // every animation sampler's input accessor as written: its max and its float times (read from the BIN chunk)
    static System.Collections.Generic.List<(double max, float[] times)> SamplerInputs(string glb)
    {
        byte[] b = File.ReadAllBytes(glb);
        int n = BitConverter.ToInt32(b, 12);
        var j = Newtonsoft.Json.Linq.JObject.Parse(System.Text.Encoding.UTF8.GetString(b, 20, n));
        int bin = 20 + n + 8;   // the BIN chunk's data, after its length and type
        var list = new System.Collections.Generic.List<(double, float[])>();
        foreach (var a in j["animations"])
            foreach (var smp in a["samplers"])
            {
                var acc = j["accessors"][(int)smp["input"]];
                var view = j["bufferViews"][(int)acc["bufferView"]];
                int at = bin + ((int?)view["byteOffset"] ?? 0) + ((int?)acc["byteOffset"] ?? 0);
                var times = new float[(int)acc["count"]];
                for (int i = 0; i < times.Length; i++) times[i] = BitConverter.ToSingle(b, at + 4 * i);
                list.Add(((double)acc["max"][0], times));
            }
        return list;
    }
}
