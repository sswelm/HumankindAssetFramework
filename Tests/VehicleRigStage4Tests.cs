using System;
using System.Collections.Generic;
using System.Linq;
using Xunit;

public class VehicleRigStage4Tests
{
    // A ten-unit hull and three wheels. Blender's last frame_set evaluates the preceding rock key; assigning
    // the final sample afterwards restores the original pose, but leaves the evaluated hull below the wheels.
    [Theory]
    [InlineData(15, true)]
    [InlineData(2, true)]  // several rock samples replace the key at the last frame
    [InlineData(15, false)]
    public void Ground_contact_uses_the_evaluated_pose_and_the_final_pose_keeps_the_last_sample(int frames, bool rock)
    {
        var m = new HafModel { Scene = 0 }; m.Scenes.Add(new HafScene());
        Box(m, "Hull", 0, .5f, 0, 10, 1, 2);
        Box(m, "Big0", 3, .4f, 1.2f, .8f, .8f, .2f);
        Box(m, "Big1", -3, .4f, 1.2f, .8f, .8f, .2f);
        Box(m, "Small", 0, .22f, 1.2f, .3f, .3f, .2f);
        var argv = Enumerable.Repeat("", 76).ToList();
        argv[0] = "rig"; argv[1] = "scene.glb"; argv[2] = "scene_Spin.glb";
        argv[6] = "AUTO"; argv[7] = frames.ToString(); argv[8] = "-360";
        argv[17] = "0"; argv[18] = frames.ToString(); argv[21] = rock ? "20" : "0"; argv[24] = "0";
        var a = BlenderVehicleRig.ParseArgs(argv);
        a.Names["wheels"] = new List<string> { "Big0", "Big1", "Small" };
        foreach (var n in a.Names["wheels"]) a.Marked.Add(n);
        var s = BlenderVehicleRig.RunStage1(m, a);
        BlenderVehicleRig.RunStage2(s, a); BlenderVehicleRig.RunStage3(s, a); BlenderVehicleRig.RunStage4(s, a);
        Assert.Null(s.Fallback); Assert.Null(s.Dies); Assert.False(s.Exits);
        var spin = Assert.Single(s.Actions);
        var small = Assert.Single(Assert.Single(spin.Slots).FCurves.Where(fc => fc.Bone == "Wheel_02" && fc.Prop == "rotation_euler" && fc.Index == 1));
        // Blender-measured native fixtures fx_e_groundeval{,_dense,_off}: rock leaves every wheel airborne;
        // without rock the small wheel rolls 0.8 / 0.3 times as fast as the largest wheels.
        float last = small.Keys.Last().Value;
        Assert.InRange(Math.Abs(last - (rock ? -2 * Math.PI : -960 * (Math.PI / 180))), 0, 1e-4);
        if (rock)
        {
            Assert.Contains(s.Logs4, l => l.StartsWith("VEHICLE rolling-contact: 3 wheel(s) above"));
            int body = ((BlenderVehicleRig.RigState)s.VehicleState).BoneId["RootHull"];
            Assert.All(s.Armature.PoseEuler[body], v => Assert.InRange(Math.Abs(v), 0f, 1e-6f));
        }
    }

    [Theory]
    [InlineData(false, false, false)]
    [InlineData(false, false, true)]
    [InlineData(true, false, false)]
    [InlineData(true, false, true)]
    [InlineData(false, true, false)]
    [InlineData(false, true, true)]
    [InlineData(true, true, false)]
    [InlineData(true, true, true)]
    public void Furl_is_separate_and_Spin_holds_sails_raised_and_flags_struck_or_folded(bool fold, bool flagFold, bool wheel)
    {
        var m = new HafModel { Scene = 0 }; m.Scenes.Add(new HafScene());
        Box(m, "Hull", 0, .5f, 0, 4, 1, 2);
        Box(m, "Canvas", 0, 3, 0, .04f, 3, 4);
        Box(m, "Banner", 0, 5, 0, .04f, 1, 2);
        var a = E2Args();
        a.SailFold = fold; a.SailFoldFrames = 7; a.SailFoldAngle = 180; a.SailFoldSag = .5;
        a.FlagFoldOn = flagFold; a.FlagFoldDeg = 110; a.FlagFoldFrames = 17;
        Mark(a, "sails", "Canvas"); Mark(a, "flags", "Banner");
        if (wheel) { Box(m, "Wheel", 2, .3f, 1.3f, .6f, .6f, .1f); Mark(a, "wheels", "Wheel"); }
        var s = Rig(m, a);
        Assert.Equal(wheel ? 15 : 1, s.FrameCurrent); // authoring Furl/holds never calls frame_set
        var spin = Assert.Single(s.Actions.Where(x => x.Name == "Spin"));
        var furl = Assert.Single(s.Actions.Where(x => x.Name == "Furl"));
        Assert.Equal(flagFold ? 17f : fold ? 7f : 1f, furl.FrameEnd);
        Assert.Equal(15f, spin.FrameEnd);
        var all = s.Actions.SelectMany(x => x.Slots).SelectMany(x => x.FCurves).SelectMany(x => x.Keys);
        Assert.All(all, k => Assert.Equal("LINEAR", k.Interpolation));
        Assert.All(Curve(spin, "Sail", 0).Keys, k => Assert.Equal(1f, k.Value));
        Assert.Equal(1f, Curve(furl, "Flag", 0).Keys[0].Value);
        if (fold) Assert.NotEqual(1f, Curve(furl, "SailF1", 0).Keys.Last().Value);
        var state = (BlenderVehicleRig.RigState)s.VehicleState;
        var flag = s.Armature.PoseProps[state.BoneId["Flag"]][1];
        if (wheel) Assert.True(Math.Abs(flag[0]) < .99f); else Assert.Equal(new[] { 1f, 0f, 0f, 0f }, flag);
        // Constant signed-zero Spin channels must not overwrite the original +0 left by the explicit identity reset.
        Assert.All(flag.Where(v => v == 0f), v => Assert.Equal(0, BitConverter.ToInt32(BitConverter.GetBytes(v), 0)));
    }

    [Fact]
    public void Rowing_keys_every_frame_of_the_shared_clip_without_changing_the_current_frame()
    {
        var m = new HafModel { Scene = 0 }; m.Scenes.Add(new HafScene());
        Box(m, "Hull", 0, .5f, 0, 4, 1, 2);
        Box(m, "Left", 0, 1.2f, 2, .03f, .03f, 2);
        Box(m, "Right", 0, 1.2f, -2, .03f, .03f, 2);
        var a = E2Args(); a.OarSweep = 48; a.OarDip = 12; a.OarLift = 15; a.OarRake = -20;
        Mark(a, "oars", "Left", "Right");
        var s = Rig(m, a); var state = (BlenderVehicleRig.RigState)s.VehicleState;
        Assert.Equal(2, state.Oars.Count); Assert.Equal(1, s.FrameCurrent); Assert.Equal(24, s.FrameEnd);
        var spin = Assert.Single(s.Actions);
        foreach (var oar in state.Oars)
            for (int c = 0; c < 4; c++)
            {
                var curve = Curve(spin, oar.bone, c); Assert.Equal(25, curve.Keys.Count);
                Assert.All(curve.Keys, k => Assert.Equal("LINEAR", k.Interpolation));
                Assert.Equal(curve.Keys.Last().Value, s.Armature.PoseProps[state.BoneId[oar.bone]][1][c]);
            }
    }

    [Fact]
    public void A_singular_oar_bone_requests_Blender_and_skips_the_remaining_action_stages()
    {
        var m = new HafModel { Scene = 0 };
        m.Scenes.Add(new HafScene());
        Box(m, "Hull", 0, .5f, 0, 4, 1, 2);
        Box(m, "Oar", 0, 1.2f, 2, .03f, .03f, 2);
        Box(m, "Banner", 0, 5, 0, .04f, 1, 2);
        var a = E2Args();
        Mark(a, "oars", "Oar");
        Mark(a, "flags", "Banner");
        var s = BlenderVehicleRig.RunStage1(m, a);
        BlenderVehicleRig.RunStage2(s, a);
        BlenderVehicleRig.RunStage3(s, a);
        Assert.Null(s.Fallback);
        var state = Assert.IsType<BlenderVehicleRig.RigState>(s.VehicleState);
        var oar = Assert.Single(state.Oars);
        Assert.True(state.FlagClip);
        s.Armature.Rest.MatrixLocal[state.BoneId[oar.bone]] = new float[16];
        var source = new BlenderRigAnim.ActionData { Name = "Source" };
        s.Actions.Add(source);

        BlenderVehicleRig.RunStage4(s, a);

        Assert.Equal("stage 4: the stance axis of a bone with no inverse is not modelled yet", s.Fallback);
        Assert.Null(s.Dies);
        Assert.False(s.Exits);
        Assert.Contains(source, s.Actions);
        Assert.DoesNotContain(s.Actions, action => action.Name == "Furl");
    }

    [Theory]
    [InlineData("", "", "", "", 12, 270, 0, 24)]
    [InlineData("0", "nan", "inf", "3", 1, 30, 1, 4)]
    [InlineData("7.9", "inf", "nan", "5.9", 7, 360, 0, 5)]
    [InlineData("-2", "-inf", "-inf", "-4", 1, 30, 0, 4)]
    public void E2_dials_follow_Pythons_defaults_truncation_and_clamps(string frames, string angle, string sag, string oarFrames, int sf, double sa, double ss, int of)
    {
        var argv = Enumerable.Repeat("", 76).ToList(); argv[0] = "rig"; argv[1] = "scene.glb"; argv[6] = "AUTO"; argv[7] = "15"; argv[8] = "-360";
        argv[72] = frames; argv[73] = angle; argv[75] = sag; argv[45] = oarFrames;
        var a = BlenderVehicleRig.ParseArgs(argv); Assert.Null(a.FoldDie); Assert.Null(a.NamesDie);
        Assert.Equal(sf, (int)a.SailFoldFrames); Assert.Equal(sa, a.SailFoldAngle); Assert.Equal(ss, a.SailFoldSag); Assert.Equal(of, (int)a.OarFrames);
    }

    [Theory]
    [InlineData(0, 10, false)] // 1.5 rounds to an even two-frame kick; scene remains at frame 1
    [InlineData(5, 30, true)] // 4.5 rounds to four; the current frame is on the return
    [InlineData(24, 16, true)] // current frame is still in the lead-in hold
    public void Recoil_holds_the_deployed_stance_and_evaluates_at_the_existing_frame(int lead, int frames, bool wheel)
    {
        var a = E2Args(); a.RecoilDist = .25; a.GunDeployElev = 32; a.TrailFrames = 13; a.RecoilLead = lead; a.RecoilFrames = frames;
        var s = E3Rig(a, wheel); var st = (BlenderVehicleRig.RigState)s.VehicleState;
        var dep = Assert.Single(s.Actions.Where(x => x.Name == "Deploy")); var rec = Assert.Single(s.Actions.Where(x => x.Name == "Recoil"));
        Assert.Equal("Spin", st.Arm.Action); Assert.Equal(wheel ? 15 : 1, s.FrameCurrent); Assert.Equal(15, s.FrameEnd);
        Assert.Equal(13f, dep.FrameEnd); Assert.Equal((float)(lead + frames), rec.FrameEnd);
        int kick = frames == 10 ? 2 : frames == 30 ? 4 : 2;
        Assert.Equal(lead > 0 ? new float[] { 0, lead, lead + kick, lead + frames } : new float[] { 0, kick, frames }, Curve(rec, "RecoilArm", 0).Keys.Select(k => k.Frame));
        foreach (string bone in new[] { "Trail_00", "Trail_01", "Gun" })
            for (int i = 0; i < 4; i++)
            {
                float q = Curve(dep, bone, i).Keys.Last().Value;
                Assert.All(Curve(rec, bone, i).Keys, k => Assert.Equal(q, k.Value));
                Assert.Equal(q, s.Armature.PoseProps[st.BoneId[bone]][1][i]);
            }
        for (int i = 0; i < 4; i++)
        {
            var keys = Curve(rec, "RecoilArm", i).Keys;
            Assert.Equal(BlenderRigAnim.EvaluateCurve(keys, s.FrameCurrent), s.Armature.PoseProps[st.BoneId["RecoilArm"]][1][i]);
        }
        Assert.All(s.Actions.SelectMany(x => x.Slots).SelectMany(x => x.FCurves).SelectMany(x => x.Keys), k => Assert.Equal("LINEAR", k.Interpolation));
        Assert.All(Assert.Single(s.Actions.Where(x => x.Name == "Spin")).Slots.SelectMany(x => x.FCurves), fc => Assert.DoesNotContain(fc.Bone, new[] { "Gun", "RecoilArm", "Trail_00", "Trail_01" }));
    }

    [Theory]
    [InlineData(0)]
    [InlineData(.01)]
    [InlineData(-35)]
    [InlineData(double.NaN)]
    public void Disabled_spread_skips_Deploy_and_its_gun_hold(double spread)
    {
        var a = E2Args(); a.RecoilDist = .25; a.TrailSpread = spread; a.GunDeployElev = 45;
        var s = E3Rig(a, false);
        Assert.DoesNotContain(s.Actions, x => x.Name == "Deploy");
        Assert.All(Assert.Single(s.Actions.Where(x => x.Name == "Recoil")).Slots.SelectMany(x => x.FCurves), fc => Assert.Equal("RecoilArm", fc.Bone));
    }

    [Fact]
    public void Deploy_without_Recoil_keeps_its_final_assignment_without_moving_the_scene_frame()
    {
        var a = E2Args(); a.GunDeployElev = -24;
        var s = E3Rig(a, false); var st = (BlenderVehicleRig.RigState)s.VehicleState;
        Assert.Equal(1, s.FrameCurrent); Assert.DoesNotContain(s.Actions, x => x.Name == "Recoil");
        var dep = Assert.Single(s.Actions.Where(x => x.Name == "Deploy"));
        foreach (string bone in new[] { "Trail_00", "Trail_01", "Gun" })
            for (int i = 0; i < 4; i++) Assert.Equal(Curve(dep, bone, i).Keys.Last().Value, s.Armature.PoseProps[st.BoneId[bone]][1][i]);
        Assert.DoesNotContain(s.Logs4, l => l.StartsWith("VEHICLE TRAIL *** WARNING:"));
    }

    [Theory]
    [InlineData("", "", "", "", "", 35, 12, 0, 16, 0)]
    [InlineData("-2", "1.9", "-30", "2.9", "-2.9", -2, 2, -30, 3, 0)]
    [InlineData("nan", "7.9", "45", "30.9", "5.9", double.NaN, 7, 45, 30, 5)]
    public void E3_dials_follow_Python_defaults_and_integer_clamps(string spread, string tf, string elev, string rf, string lead, double es, int et, double ee, int er, int el)
    {
        var argv = Enumerable.Repeat("", 76).ToList(); argv[0] = "rig"; argv[1] = "scene.glb"; argv[7] = "15"; argv[8] = "-360";
        argv[32] = spread; argv[33] = tf; argv[35] = elev; argv[39] = rf; argv[40] = lead;
        var a = BlenderVehicleRig.ParseArgs(argv); Assert.Null(a.NamesDie);
        Assert.Equal(es, a.TrailSpread); Assert.Equal(et, (int)a.TrailFrames); Assert.Equal(ee, a.GunDeployElev); Assert.Equal(er, (int)a.RecoilFrames); Assert.Equal(el, (int)a.RecoilLead);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void E3_limits_apply_only_to_an_enabled_action(bool enabled)
    {
        var m = new HafModel { Scene = 0 }; m.Scenes.Add(new HafScene()); Box(m, "Hull", 0, .5f, 0, 2, 1, 2); Box(m, "Trail", .7f, .3f, 2, .2f, .2f, 4);
        var a = E2Args(); Mark(a, "trails", "Trail"); a.TrailFrames = 100001; a.TrailSpread = enabled ? 35 : 0;
        var s = BlenderVehicleRig.RunStage1(m, a); BlenderVehicleRig.RunStage2(s, a); BlenderVehicleRig.RunStage3(s, a); BlenderVehicleRig.RunStage4(s, a);
        if (enabled) Assert.StartsWith("stage 4: the Deploy or Recoil clip", s.Fallback); else Assert.Null(s.Fallback);
    }

    [Fact]
    public void An_object_that_is_neither_a_part_nor_the_armature_is_taken_out_before_the_export()
    {
        // no saved recipe and no drill fixture leaves one: stage 3 joins or deletes what it does not keep
        var m = new HafModel { Scene = 0 }; m.Scenes.Add(new HafScene()); Box(m, "Hull", 0, .5f, 0, 2, 1, 2); Box(m, "Wheel", 1.2f, .4f, 0, .2f, .8f, .8f);
        var a = E2Args(); Mark(a, "wheels", "Wheel");
        var s = BlenderVehicleRig.RunStage1(m, a); BlenderVehicleRig.RunStage2(s, a); BlenderVehicleRig.RunStage3(s, a);
        var kept = s.Objects.Select(o => o.Name).ToArray();
        var one = new[] { 1f, 0, 0, 0, 0, 1f, 0, 0, 0, 0, 1f, 0, 0, 0, 0, 1f };
        string name = s.Names.ObjectPool.Unique("Stray");
        s.Objects.Add(new BlenderRigAnim.SceneObject { Name = name, Type = "EMPTY", World = one, Local = (float[])one.Clone() });
        BlenderVehicleRig.RunStage4(s, a);
        Assert.Null(s.Fallback); Assert.Null(s.Dies);
        Assert.Equal(kept, s.Objects.Select(o => o.Name));
        Assert.Equal("Stray", s.Names.ObjectPool.Unique("Stray"));   // and its name is free again
    }

    [Fact]
    public void Zero_span_tube_warns_in_stage_three_and_authors_no_recoil()
    {
        // until 2026-11-07 the script died in stage 4 dividing by the zero radius (ZeroDivisionError); now it says so in stage 3 and makes no arm
        var m = new HafModel { Scene = 0 }; m.Scenes.Add(new HafScene()); Box(m, "Hull", 0, .5f, 0, 2, 1, 2); Box(m, "Dot", 1.5f, 1.2f, 0, 0, 0, 0);
        var a = E2Args(); Mark(a, "guns", "Dot"); a.RecoilDist = .4;
        var s = BlenderVehicleRig.RunStage1(m, a); BlenderVehicleRig.RunStage2(s, a); BlenderVehicleRig.RunStage3(s, a);
        Assert.Null(s.Dies); Assert.Null(s.Fallback);
        Assert.Contains(s.Logs3, l => l.StartsWith("VEHICLE RECOIL *** WARNING: the tube's breech and muzzle coincide (a zero span)"));
        Assert.DoesNotContain(s.Logs3, l => l.StartsWith("VEHICLE RECOIL ARM:"));
        BlenderVehicleRig.RunStage4(s, a);
        Assert.Null(s.Fallback); Assert.Null(s.Dies); Assert.DoesNotContain(s.Actions, x => x.Name == "Recoil");
    }

    [Fact]
    public void Breech_clearance_is_measured_on_the_barrel_mesh()
    {
        // the hull's floor at Blender z -1; a 4-unit tube along +Y at z -0.1..0.1, a 0.25 stroke (1 unit) along the bore: the barrel's
        // lowest point stays at -0.1, 0.9 above the floor. Until 2026-11-07 the script searched Mesh_RecoilArm and printed nothing.
        var m = new HafModel { Scene = 0 }; m.Scenes.Add(new HafScene()); Box(m, "Hull", 0, 0, 0, 2, 2, 2); Box(m, "Tube", 0, 0, -3, .2f, .2f, 4);
        var a = E2Args(); Mark(a, "guns", "Tube"); a.RecoilDist = .25;
        var s = Rig(m, a);
        Assert.Contains("VEHICLE RECOIL breech clearance at full recoil: 0.90 above the model's lowest static point (Z -1.00)", s.Logs4);
    }

    [Theory]
    [InlineData(0.0, 45.0)]
    [InlineData(0.5, 45.0)]
    [InlineData(1.0, 45.0)]
    [InlineData(0.0, -45.0)]
    [InlineData(0.5, -45.0)]
    [InlineData(1.0, -45.0)]
    public void Deploy_elevates_the_bore_even_when_the_trunnion_is_at_the_muzzle(double pivot, double elevation)
    {
        var m = new HafModel { Scene = 0 }; m.Scenes.Add(new HafScene());
        Box(m, "Hull", 0, 0, 0, 2, 2, 2); Box(m, "Tube", 0, 0, -3, .2f, .2f, 4); Box(m, "Trail", 0, 0, 3, .2f, .2f, 4);
        var a = E2Args(); Mark(a, "guns", "Tube"); Mark(a, "trails", "Trail");
        a.RecoilDist = .25; a.GunPivot = pivot; a.GunDeployElev = elevation; a.TrailSpread = 30; a.TrailFrames = 10;
        var s = Rig(m, a);
        var deploy = Assert.Single(s.Actions.Where(x => x.Name == "Deploy"));
        var q = Enumerable.Range(0, 4).Select(i => Curve(deploy, "Gun", i).Keys.Last().Value).ToArray();
        // The input bore is Blender +Y. Its deployed direction must acquire sin(elevation) in +Z at every pivot,
        // including 1.0 where the trunnion-to-muzzle vector is exactly zero. Gun's local X is world X in this fixture.
        var direction = System.Numerics.Vector3.Transform(System.Numerics.Vector3.UnitY,
            new System.Numerics.Quaternion(q[1], q[2], q[3], q[0]));
        Assert.InRange(Math.Abs(direction.Z - Math.Sin(elevation * Math.PI / 180)), 0, 1e-5);
        if (pivot == 1.0 && elevation > 0)
            Assert.Contains(s.Logs4, l => l.StartsWith("VEHICLE RECOIL *** WARNING: at full recoil the breech reaches Z -3.64, 2.64 BELOW"));
        if (pivot == 1.0 && elevation < 0)
            Assert.Contains("VEHICLE RECOIL breech clearance at full recoil: 1.61 above the model's lowest static point (Z -1.00)", s.Logs4);
    }

    [Fact]
    public void Breech_clearance_warns_when_the_deployed_stroke_goes_below_the_floor()
    {
        // the trunnion at the breech (pivot 0) is the breech VERTEX, the first extreme point along the tube: the corner (-0.1, 1, -0.1).
        // 45 degrees of lift about world +X and a 0.75 stroke (3 units): that corner slides to (0, -3, 0) relative to the trunnion and
        // raised lands 3 sin45 = 2.12 below it, at z -2.22, 1.22 below the floor at -1
        var m = new HafModel { Scene = 0 }; m.Scenes.Add(new HafScene()); Box(m, "Hull", 0, 0, 0, 2, 2, 2); Box(m, "Tube", 0, 0, -3, .2f, .2f, 4); Box(m, "Trail", 0, 0, 3, .2f, .2f, 4);
        var a = E2Args(); Mark(a, "guns", "Tube"); Mark(a, "trails", "Trail"); a.RecoilDist = .75; a.GunPivot = 0; a.GunDeployElev = 45; a.TrailSpread = 30; a.TrailFrames = 10;
        var s = Rig(m, a);
        Assert.Contains(s.Logs4, l => l.StartsWith("VEHICLE RECOIL *** WARNING: at full recoil the breech reaches Z -2.22, 1.22 BELOW the model's lowest static point (Z -1.00)"));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Recoil_view_layer_update_does_not_advance_unrelated_object_animation(bool frameSet)
    {
        var m = new HafModel { Scene = 0 }; m.Scenes.Add(new HafScene()); Box(m, "Hull", 0, .5f, 0, 2, 1, 2); Box(m, "Tube", 0, 1.5f, -2, .25f, .25f, 4); Box(m, "Mast", 0, 2, 0, .1f, .1f, .1f);
        var a = E2Args(); a.RecoilDist = .25; Mark(a, "guns", "Tube"); Mark(a, "preserve", "Mast");
        var anim = new HafAnimation { Name = "Deploy" }; anim.Samplers.Add(new HafSampler { Times = new[] { 0f, 2f }, Values = new[] { 0f, 0f, 0f, .3f, 0f, 0f }, Components = 3 });
        anim.Channels.Add(new HafChannel { Node = 2, Sampler = 0, Path = "translation" }); m.Animations.Add(anim);
        if (frameSet) { Box(m, "Wheel", 1.2f, .4f, 0, .2f, .8f, .8f); Mark(a, "wheels", "Wheel"); }
        var s = Rig(m, a); var mast = Assert.Single(s.Objects.Where(o => o.Name == "Mesh___keep__Mast"));
        // Native probes 022, 055, 077: no frame_set keeps zero. A wheel does advance the object action.
        Assert.Equal(frameSet ? .09375f : 0f, mast.World[12]);
    }

    // ---- the ROLL-BACK (rollback=<permille>|<frames>, 2026-12-28): the whole carriage rolls back and forward again in the Recoil clip.
    // The rig: a hull, a 4-unit tube along Blender +y (1 .. 5) with a cradle, two wheels 0.8 across on the ground, axle x.
    static BlenderRigAnim.Stage1 RollRig(BlenderVehicleRig.Args a, bool gun = true, bool wheels = true, bool trails = false, bool upright = false)
    {
        var m = new HafModel { Scene = 0 }; m.Scenes.Add(new HafScene());
        Box(m, "Hull", 0, 1, 0, 2, 1, 2);
        if (gun)
        {
            if (upright) Box(m, "Tube", 0, 3.5f, 0, .25f, 4, .25f); else Box(m, "Tube", 0, 1.6f, -3, .25f, .25f, 4);
            Box(m, "Cradle", 0, 1.4f, -1.5f, .4f, .2f, 1.5f); Mark(a, "guns", "Tube"); Mark(a, "cradles", "Cradle");
        }
        if (wheels) { Box(m, "WheelR", 1.3f, .4f, 0, .2f, .8f, .8f); Box(m, "WheelL", -1.3f, .4f, 0, .2f, .8f, .8f); Mark(a, "wheels", "WheelR", "WheelL"); }
        if (trails) { Box(m, "Left", -.6f, .3f, 2.5f, .2f, .2f, 3); Box(m, "Right", .6f, .3f, 2.5f, .2f, .2f, 3); Mark(a, "trails", "Left", "Right"); }
        return Rig(m, a);
    }
    static BlenderVehicleRig.Args RollArgs(int permille, int frames) { var a = E2Args(); a.RollPermille = permille; a.RollFrames = frames; return a; }
    static BlenderRigAnim.FCurveData Euler(BlenderRigAnim.ActionData a, string bone, int c)
        => Assert.Single(Assert.Single(a.Slots).FCurves.Where(fc => fc.Bone == bone && fc.Prop == "rotation_euler" && fc.Index == c));
    // where a point carried by the RootRoll arm stands when the arm's four curves hold the given frame: the arm's keyed
    // quaternion is in the bone's own rest frame (matrix_local's rotation, row-major)
    static double[] Carried(BlenderRigAnim.Stage1 s, BlenderVehicleRig.RigState st, BlenderRigAnim.ActionData rec, float frame, float[] point)
    {
        var q = Enumerable.Range(0, 4).Select(i => (double)Curve(rec, "RootRoll", i).Keys.Single(k => k.Frame == frame).Value).ToArray();
        var ml = s.Armature.Rest.MatrixLocal[st.BoneId["RootRoll"]];
        double[] R(int r) => new[] { (double)ml[4 * r], ml[4 * r + 1], ml[4 * r + 2] };
        var pivot = s.Armature.Rest.EditHead[st.BoneId["RootRoll"]];   // where the bone IS, not where the stage says it put it
        var d = new double[3]; for (int k = 0; k < 3; k++) d[k] = point[k] - pivot[k];
        var l = new double[3]; for (int c = 0; c < 3; c++) l[c] = R(0)[c] * d[0] + R(1)[c] * d[1] + R(2)[c] * d[2];   // into the bone's frame (the transpose)
        double w = q[0], x = q[1], y = q[2], z = q[3];
        var t = new[] { 2 * (y * l[2] - z * l[1]), 2 * (z * l[0] - x * l[2]), 2 * (x * l[1] - y * l[0]) };
        var rl = new[] { l[0] + w * t[0] + (y * t[2] - z * t[1]), l[1] + w * t[1] + (z * t[0] - x * t[2]), l[2] + w * t[2] + (x * t[1] - y * t[0]) };
        var o = new double[3]; for (int r = 0; r < 3; r++) o[r] = pivot[r] + R(r)[0] * rl[0] + R(r)[1] * rl[1] + R(r)[2] * rl[2];
        return o;
    }

    [Theory]
    [InlineData(0, 10, 20)]   // the roll longer than the barrel's recoil: the clip is the roll's length
    [InlineData(3, 10, 20)]   // a lead-in holds both
    [InlineData(0, 30, 8)]    // the roll shorter than the recoil: the clip holds the barrel at rest for the final sample
    [InlineData(3, 21, 20)]   // the barrel returns on the roll's extra rest frame
    public void Roll_back_carries_the_whole_rig_back_by_the_asked_distance_and_home_again(int lead, int recoilFrames, int rollFrames)
    {
        var a = RollArgs(800, rollFrames); a.RecoilDist = .25; a.RecoilLead = lead; a.RecoilFrames = recoilFrames;
        var s = RollRig(a); var st = (BlenderVehicleRig.RigState)s.VehicleState; var ad = s.Armature;
        // the chain: Root -> RootRoll (the arm) -> RootRollBody (the body bone), and everything else under the body
        int arm = st.BoneId["RootRoll"], body = st.BoneId["RootRollBody"];
        Assert.Equal("RootRollBody", st.BodyBone); Assert.Equal(st.BoneId["Root"], ad.Rest.Parent[arm]); Assert.Equal(arm, ad.Rest.Parent[body]);
        foreach (string bone in new[] { "Wheel_00", "Wheel_01", "Gun" }) Assert.Equal(body, ad.Rest.Parent[st.BoneId[bone]]);
        Assert.Contains(s.Objects, o => o.Name == "Mesh_RootRollBody"); Assert.DoesNotContain(s.Objects, o => o.Name == "Mesh_Root");
        // the distance: 0.8 of the 4-unit tube = 3.2; the radius 3.2 / tan(2 deg) = 91.636; the pivot that far below (0.4 - 91.636 = -91.236) the wheels' middle
        Assert.Equal(3.2, st.RollDist, 5); Assert.Equal(3.2 / Math.Tan(2.0 * Math.PI / 180.0), st.RollRadius, 3);
        Assert.Equal(new[] { 0f, 0f, .4f }, st.RollAnchor.Select(v => (float)Math.Round(v, 5)));
        Assert.Equal(new[] { 0f, -1f, 0f }, st.RollDir.Select(v => (float)Math.Round(v, 5)));   // away from the muzzle (the tube runs to +y)
        Assert.Equal(.4 - st.RollRadius, st.RollPivot[2], 3);
        // the arm bone itself stands on that pivot (left at the origin, the rig would only tilt in place). Its tail lies along +Y, as
        // Root's and the body bone's: the three share one rest orientation, so the game's clip encoder stores the arm's rest as no turn
        Assert.Equal(st.RollPivot, ad.Rest.EditHead[arm]);
        Assert.Equal(new[] { st.RollPivot[0], st.RollPivot[1] + 1f, st.RollPivot[2] }, ad.Rest.EditTail[arm]);
        foreach (int b in new[] { st.BoneId["Root"], arm, body })
            for (int r = 0; r < 3; r++) for (int c = 0; c < 3; c++) Assert.Equal(r == c ? 1f : 0f, ad.Rest.MatrixLocal[b][4 * r + c]);
        Assert.Equal(new[] { 0f, 0f, 0f }, ad.Rest.EditHead[body]);
        Assert.Contains(s.Logs3, l => l.StartsWith("VEHICLE ROLLBACK ARM: pivot (0.00, 0.00, -91.24), R=91.6 for a 3.20-unit roll (0.800 of a 4.0-unit tube, residual tilt 2.0 deg) below the wheels' middle (0.00, 0.00, 0.40)"));
        var rec = Assert.Single(s.Actions.Where(x => x.Name == "Recoil"));
        // one more frame at rest after the roll's last: the game's importer samples frames 0 .. n - 1 of a clip, never its last key
        Assert.Equal((float)(lead + Math.Max(recoilFrames, rollFrames) + 1), rec.FrameEnd);
        int fb = Math.Max(1, rollFrames * 3 / 10), fh = Math.Max(fb, rollFrames * 4 / 10);
        // every frame of the roll keyed, a hold key at 0 under a lead-in; rest at both ends
        var frames = Curve(rec, "RootRoll", 0).Keys.Select(k => k.Frame).ToArray();
        Assert.Equal((lead > 0 ? new[] { 0f } : new float[0]).Concat(Enumerable.Range(lead, rollFrames + 2).Select(f => (float)f)), frames);
        foreach (float f in new[] { frames.First(), (float)lead, (float)(lead + rollFrames), (float)(lead + rollFrames + 1) })
            Assert.Equal(new[] { 1f, 0f, 0f, 0f }, Enumerable.Range(0, 4).Select(i => Curve(rec, "RootRoll", i).Keys.Single(k => k.Frame == f).Value));
        Assert.All(Assert.Single(rec.Slots).FCurves.SelectMany(fc => fc.Keys), k => Assert.Equal("LINEAR", k.Interpolation));
        // WHERE THE ANCHOR STANDS: back by the distance while the carriage stands at the far end, home at the end, never further
        for (int f = 0; f <= rollFrames; f++)
        {
            var p = Carried(s, st, rec, lead + f, st.RollAnchor);
            double back = -(p[1] - st.RollAnchor[1]);
            Assert.InRange(back, -1e-4, 3.2 + 1e-4); Assert.InRange(Math.Abs(p[0] - st.RollAnchor[0]), 0, 1e-4);
            if (f >= fb && f <= fh) { Assert.Equal(3.2, back, 2); Assert.InRange(st.RollAnchor[2] - p[2], 0.05, 0.06); }   // the arc: R sin(theta) back, R (1 - cos(theta)) = 0.056 down
            if (f == 0 || f == rollFrames) Assert.Equal(0.0, back, 5);
            if (f == rollFrames - 1) Assert.True(back > 1e-3);   // still on its way on the frame before: the last SAMPLED frame of a clip that ended here
        }
        // the hull's front edge (Blender y +1, z 1.5) rises as the muzzle does: the model tilts 2 degrees about the anchor, muzzle up
        var front = Carried(s, st, rec, lead + fb, new[] { 0f, 1f, 1.5f }); var rear = Carried(s, st, rec, lead + fb, new[] { 0f, -1f, 1.5f });
        Assert.Equal(2.0, Math.Atan2(front[2] - rear[2], front[1] - rear[1]) * 180.0 / Math.PI, 2);
        // THE WHEELS: 3.2 units on a radius of 0.4 = 8 rad = 458.4 degrees. The way round is the one a wheel pushed back rolls, by
        // contact: below, the point of the rim that stands on the ground at rest is followed through the keys (a cycloid)
        Assert.Contains(s.Logs4, l => l == "VEHICLE ROLLBACK clip: the carriage rolls 3.20 units back over " + fb + " frame(s), stands " + (fh - fb) + ", rolls forward over " + (rollFrames - fh)
            + ", from frame " + lead + " of 'Recoil'; 2 wheel(s) turn with it (deg): Wheel_00=458.4, Wheel_01=458.4");
        var spin = Assert.Single(s.Actions.Where(x => x.Name == "Spin"));
        foreach (string wheel in new[] { "Wheel_00", "Wheel_01" })
        {
            Assert.True(Euler(spin, wheel, 1).Keys.Last().Value < 0);
            var keys = Euler(rec, wheel, 1).Keys; Assert.Equal(frames, keys.Select(k => k.Frame));
            Assert.Equal(8f, keys.Max(k => k.Value), 4); Assert.Equal(0f, keys.First().Value); Assert.Equal(0f, keys.Last().Value); Assert.All(keys, k => Assert.InRange(k.Value, 0f, 8.0001f));
            for (int f = 0; f <= rollFrames; f++)
            {
                // the wheel's turn times its radius is the carriage's travel along the ground, frame by frame (the arc's chord within 0.1%)
                var p = Carried(s, st, rec, lead + f, st.RollAnchor);
                double travel = -(p[1] - st.RollAnchor[1]), turn = keys.Single(k => k.Frame == lead + f).Value;
                Assert.Equal(travel, turn * .4, 2);
                // ROLLING, NOT SLIDING: the rim point that stood on the ground at rest. The bone's axle is its head -> tail (+x here);
                // turned by `turn` about it, the point 0.4 below the axle goes to -0.4 (cos up + sin (axle x up)), and the axle has
                // travelled `travel` back (-y). A wheel that rolls leaves that point travel - r sin(travel / r) behind its start;
                // turned the other way it would be travel + r sin(travel / r) behind.
                var wh = ad.Rest.EditHead[st.BoneId[wheel]]; var wt = ad.Rest.EditTail[st.BoneId[wheel]];
                Assert.True(wt[0] - wh[0] > 0 && Math.Abs(wt[1] - wh[1]) < 1e-6 && Math.Abs(wt[2] - wh[2]) < 1e-6);   // the axle is +x
                double pointBack = travel - .4 * Math.Sin(turn);   // (+x) x (+z) = -y, so -0.4 sin (axle x up) points to +y: forward of the axle
                Assert.Equal(travel - .4 * Math.Sin(travel / .4), pointBack, 2);
            }
            foreach (int c in new[] { 0, 2 }) Assert.All(Euler(rec, wheel, c).Keys, k => Assert.Equal(0f, k.Value));
        }
        // Spin holds no curve of the arm; the barrel's own recoil is still there
        Assert.DoesNotContain(Assert.Single(spin.Slots).FCurves, fc => fc.Bone == "RootRoll" || fc.Bone == "RootRollBody");
        bool padBarrel = recoilFrames > rollFrames;
        Assert.Equal((lead > 0 ? 4 : 3) + (padBarrel ? 1 : 0), Curve(rec, "RecoilArm", 0).Keys.Count);
        for (int i = 0; i < 4; i++)
        {
            var keys = Curve(rec, "RecoilArm", i).Keys;
            var returned = keys[padBarrel ? keys.Count - 2 : keys.Count - 1];
            Assert.Equal((float)(lead + recoilFrames), returned.Frame);
            Assert.True(returned.Frame <= rec.FrameEnd - 1);
            Assert.Equal(i == 0 ? 1f : 0f, returned.Value);
            Assert.Equal(returned.Value, keys.Last().Value);
        }
    }

    [Fact]
    public void Roll_back_adds_curves_and_leaves_every_pose_as_it_was()
    {
        // the same rig with and without the roll: the pose bones hold the same values (the script puts each back after its keys),
        // and the clips that are not Recoil are the same
        var with = RollArgs(800, 20); with.RecoilDist = .25; var without = RollArgs(0, 0); without.RecoilDist = .25;
        var s1 = RollRig(with); var s0 = RollRig(without);
        var st1 = (BlenderVehicleRig.RigState)s1.VehicleState; var st0 = (BlenderVehicleRig.RigState)s0.VehicleState;
        Assert.False(st0.BoneId.ContainsKey("RootRoll")); Assert.Equal("Root", st0.BodyBone); Assert.Null(st0.RollPivot);
        Assert.DoesNotContain(s0.Logs3.Concat(s0.Logs4), l => l.Contains("ROLLBACK"));
        foreach (string bone in st0.BoneId.Keys)
        {
            int b0 = st0.BoneId[bone], b1 = st1.BoneId[bone];
            for (int k = 0; k < 3; k++) Assert.Equal(s0.Armature.PoseProps[b0][k], s1.Armature.PoseProps[b1][k]);
            Assert.Equal(s0.Armature.PoseEuler.TryGetValue(b0, out var e0) ? e0 : null, s1.Armature.PoseEuler.TryGetValue(b1, out var e1) ? e1 : null);
            Assert.Equal(s0.Armature.RotMode.TryGetValue(b0, out var m0) ? m0 : null, s1.Armature.RotMode.TryGetValue(b1, out var m1) ? m1 : null);
        }
        foreach (string bone in new[] { "RootRoll", "RootRollBody" })
        {
            Assert.Equal(new[] { 1f, 0f, 0f, 0f }, s1.Armature.PoseProps[st1.BoneId[bone]][1]); Assert.False(s1.Armature.RotMode.ContainsKey(st1.BoneId[bone]));
        }
        string Keys(BlenderRigAnim.Stage1 s, string action) => string.Join("|", Assert.Single(Assert.Single(s.Actions.Where(x => x.Name == action)).Slots).FCurves
            .Select(fc => fc.DataPath + "#" + fc.Index + ":" + string.Join(",", fc.Keys.Select(k => k.Frame + "=" + BitConverter.ToInt32(BitConverter.GetBytes(k.Value), 0)))));
        Assert.Equal(Keys(s0, "Spin"), Keys(s1, "Spin"));
        Assert.Equal(s0.FrameCurrent, s1.FrameCurrent); Assert.Equal("Spin", st1.Arm.Action);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(4)]
    public void Roll_back_alone_is_the_Recoil_clip_and_holds_the_deployed_stance(int lead)
    {
        // no barrel recoil, no wheel: the Recoil clip is the roll's, the pivot below the gun's trunnion, the trails and the raised gun held
        var a = RollArgs(1500, 9); a.RecoilLead = lead; a.GunDeployElev = 20; a.TrailSpread = 30; a.TrailFrames = 7;
        var s = RollRig(a, wheels: false, trails: true); var st = (BlenderVehicleRig.RigState)s.VehicleState;
        Assert.False(st.Recoil); Assert.False(st.BoneId.ContainsKey("RecoilArm"));
        var rec = Assert.Single(s.Actions.Where(x => x.Name == "Recoil")); var dep = Assert.Single(s.Actions.Where(x => x.Name == "Deploy"));
        Assert.Equal((float)(lead + 10), rec.FrameEnd); Assert.Equal(6.0, st.RollDist, 5);
        Assert.Equal(st.GunAxis[0], st.RollAnchor);
        Assert.Contains(s.Logs3, l => l.Contains("below the gun's trunnion"));
        Assert.Contains(s.Logs4, l => l.StartsWith("VEHICLE ROLLBACK clip: the carriage rolls 6.00 units back over 2 frame(s), stands 1, rolls forward over 6, from frame " + lead + " of 'Recoil'; no wheel on the ground to turn"));
        Assert.DoesNotContain(s.Logs4, l => l.StartsWith("VEHICLE RECOIL"));
        foreach (string bone in new[] { "Trail_00", "Trail_01", "Gun" })
            for (int i = 0; i < 4; i++)
            {
                float q = Curve(dep, bone, i).Keys.Last().Value; var keys = Curve(rec, bone, i).Keys;
                Assert.Equal(new float[] { 0, lead + 10 }, keys.Select(k => k.Frame)); Assert.All(keys, k => Assert.Equal(q, k.Value));
            }
        var back = Carried(s, st, rec, lead + 2, st.RollAnchor);
        Assert.Equal(6.0, -(back[1] - st.RollAnchor[1]), 2);
        // the pose bones are as a rig without the roll leaves them
        var plain = RollArgs(0, 0); plain.RecoilLead = lead; plain.GunDeployElev = 20; plain.TrailSpread = 30; plain.TrailFrames = 7;
        var s0 = RollRig(plain, wheels: false, trails: true); var st0 = (BlenderVehicleRig.RigState)s0.VehicleState;
        Assert.DoesNotContain(s0.Actions, x => x.Name == "Recoil");
        foreach (string bone in st0.BoneId.Keys) Assert.Equal(s0.Armature.PoseProps[st0.BoneId[bone]][1], s.Armature.PoseProps[st.BoneId[bone]][1]);
    }

    [Theory]
    [InlineData(false, false, "VEHICLE ROLLBACK *** WARNING: no gun tube to roll back from (mark the barrel Gun) — no roll-back")]
    [InlineData(true, true, "VEHICLE ROLLBACK *** WARNING: the tube has no length along the ground (it points straight up, or its breech and muzzle coincide) — no roll-back")]
    public void Roll_back_without_a_tube_along_the_ground_preserves_the_original_rig(bool gun, bool upright, string warning)
    {
        var s = RollRig(RollArgs(800, 20), gun: gun, upright: upright); var st = (BlenderVehicleRig.RigState)s.VehicleState;
        Assert.Contains(warning, s.Logs3); Assert.Null(st.RollPivot);
        Assert.DoesNotContain(s.Actions, x => x.Name == "Recoil"); Assert.DoesNotContain(s.Logs4, l => l.Contains("ROLLBACK"));
        var plain = RollRig(RollArgs(0, 0), gun: gun, upright: upright);
        var plainRig = (BlenderVehicleRig.RigState)plain.VehicleState;
        Assert.Equal(plainRig.BodyBone, st.BodyBone);
        Assert.Equal(plainRig.BoneId, st.BoneId);
        Assert.Contains(s.Objects, o => o.Name == "Mesh_Root");
    }

    [Theory]
    [InlineData(-360.0)]
    [InlineData(360.0)]   // Spin set the other way round
    [InlineData(0.0)]     // Spin switched off (the Lab sends 0)
    public void Roll_back_turns_the_wheels_by_rolling_contact_whatever_the_Spin_dial_says(double degrees)
    {
        // the same rig, the same way back: the wheels turn the same way round under every Spin setting - 4 units on a radius of
        // 0.4 = +10 rad about the +x axle (the first test follows the rim's ground point through such keys)
        var a = RollArgs(1000, 12); a.Degrees = degrees;
        var s = RollRig(a); var rec = Assert.Single(s.Actions.Where(x => x.Name == "Recoil"));
        var spin = Euler(Assert.Single(s.Actions.Where(x => x.Name == "Spin")), "Wheel_00", 1).Keys.Last().Value;
        Assert.Equal(Math.Sign(degrees), Math.Sign(spin));
        foreach (string wheel in new[] { "Wheel_00", "Wheel_01" })
        {
            Assert.Equal(10f, Euler(rec, wheel, 1).Keys.Max(k => k.Value), 4); Assert.Equal(0f, Euler(rec, wheel, 1).Keys.Min(k => k.Value));
        }
        Assert.Contains(s.Logs4, l => l.EndsWith("2 wheel(s) turn with it (deg): Wheel_00=573.0, Wheel_01=573.0"));
    }

    [Fact]
    public void Roll_back_of_a_gun_set_across_its_carriage_slides_and_a_wheel_too_fast_for_its_frames_is_named()
    {
        // the tube along the wheels' axle (+x): the way back is -x, (axle x up) . back = 0 - the carriage slides, the wheels' turn is 0
        var m = new HafModel { Scene = 0 }; m.Scenes.Add(new HafScene());
        Box(m, "Hull", 0, 1, 0, 2, 1, 2); Box(m, "Tube", 3, 1.6f, 0, 4, .25f, .25f);
        Box(m, "WheelR", 1.3f, .4f, 0, .2f, .8f, .8f); Box(m, "WheelL", -1.3f, .4f, 0, .2f, .8f, .8f);
        var a = RollArgs(800, 12); Mark(a, "guns", "Tube"); Mark(a, "wheels", "WheelR", "WheelL");
        var s = Rig(m, a); var st = (BlenderVehicleRig.RigState)s.VehicleState; var rec = Assert.Single(s.Actions.Where(x => x.Name == "Recoil"));
        Assert.Equal(new[] { -1f, 0f, 0f }, st.RollDir.Select(v => (float)Math.Round(v, 5)));
        Assert.All(Euler(rec, "Wheel_00", 1).Keys, k => Assert.Equal(0f, k.Value));
        var p = Carried(s, st, rec, 3, st.RollAnchor); Assert.Equal(3.2, -(p[0] - st.RollAnchor[0]), 2);
        Assert.DoesNotContain(s.Logs4, l => l.Contains("will play backwards"));
        // three tube lengths (12 units) in eight frames on a radius of 0.4: 30 rad, and three quarters of it in the first frame
        // (fb = 2: 1 - (1/2)^2) - 1289 degrees between two frames, which baked quaternions play the short way round
        var fast = RollArgs(3000, 8); var sf = RollRig(fast);
        Assert.Contains("VEHICLE ROLLBACK *** WARNING: a wheel turns more than 170 degrees in the first frame (deg: Wheel_00=1289, Wheel_01=1289) and will play backwards there — raise Roll-back frames or lower Roll back", sf.Logs4);
        Assert.DoesNotContain(RollRig(RollArgs(800, 96)).Logs4, l => l.Contains("will play backwards"));   // 458 degrees over 96 frames: 31 in the first
    }

    [Theory]
    [InlineData(30.0)]
    [InlineData(-115.0)]
    public void Roll_back_goes_the_way_the_tube_points_away_from_when_the_model_is_turned(double yaw)
    {
        // the model turned about the vertical: the tube no longer lies on an axis, so the arm's axis is no rest axis of its bone
        // (a matrix read transposed, or the world axis keyed as the bone's own, passes every rig that lies along y)
        var argv = Enumerable.Repeat("", 76).ToList(); argv[0] = "rig"; argv[1] = "scene.glb"; argv[6] = "AUTO"; argv[7] = "15"; argv[8] = "-360"; argv[17] = "0"; argv[21] = "0";
        argv[23] = "0,0," + yaw.ToString(System.Globalization.CultureInfo.InvariantCulture); argv.Add("rollback=800|20");
        var a = BlenderVehicleRig.ParseArgs(argv); Assert.True(a.RollOn);
        var s = RollRig(a); var st = (BlenderVehicleRig.RigState)s.VehicleState; var rec = Assert.Single(s.Actions.Where(x => x.Name == "Recoil"));
        // the way back from the measured tube itself: muzzle -> breech, laid flat
        var bore = st.GunBore; double bx = bore[0][0] - bore[1][0], by = bore[0][1] - bore[1][1], bl = Math.Sqrt(bx * bx + by * by);
        Assert.InRange(Math.Abs(bx / bl), 0.3, 0.95); Assert.InRange(Math.Abs(by / bl), 0.3, 0.95);   // really off both axes
        Assert.Equal(bx / bl, st.RollDir[0], 4); Assert.Equal(by / bl, st.RollDir[1], 4); Assert.Equal(0f, st.RollDir[2]);
        double tube = Math.Sqrt(bx * bx + by * by + Math.Pow(bore[0][2] - bore[1][2], 2)), dist = tube * .8;
        Assert.Equal(dist, st.RollDist, 4);
        int fb = 6;
        var p = Carried(s, st, rec, fb, st.RollAnchor);
        Assert.Equal(dist * st.RollDir[0], p[0] - st.RollAnchor[0], 2); Assert.Equal(dist * st.RollDir[1], p[1] - st.RollAnchor[1], 2);
        Assert.Equal(21f, rec.FrameEnd);
        var home = Carried(s, st, rec, 20, st.RollAnchor);
        for (int k = 0; k < 3; k++) Assert.Equal(st.RollAnchor[k], home[k], 4);
    }

    [Theory]
    [InlineData("rollback=800|20", 800, 20, true)]
    [InlineData("  rollback=1|4\t", 1, 4, true)]          // strip() first
    [InlineData("rollback=3000|400", 3000, 400, true)]
    [InlineData("rollback=0|20", 0, 20, false)]           // no distance: off
    [InlineData("rollback=800|3", 800, 3, false)]         // under four frames: off
    [InlineData("rollback=12345|20", 0, 0, false)]        // five digits: not this argument
    [InlineData("rollback=800|2000", 0, 0, false)]
    [InlineData("rollback=800", 0, 0, false)]
    [InlineData("rollback=800|20|1", 0, 0, false)]
    [InlineData("rollback=8.5|20", 0, 0, false)]
    [InlineData("rollback=-8|20", 0, 0, false)]
    [InlineData("rollback=|20", 0, 0, false)]
    [InlineData("Rollback=800|20", 0, 0, false)]
    [InlineData("", 0, 0, false)]
    public void Roll_back_argument_is_two_whole_numbers_or_not_this_argument(string tag, int permille, int frames, bool on)
    {
        var argv = Enumerable.Repeat("", 76).ToList(); argv[0] = "rig"; argv[1] = "scene.glb"; argv[6] = "AUTO"; argv[7] = "15"; argv[8] = "-360"; argv.Add(tag);
        var a = BlenderVehicleRig.ParseArgs(argv);
        Assert.Equal(permille, a.RollPermille); Assert.Equal(frames, a.RollFrames); Assert.Equal(on, a.RollOn);
        // the first argument that READS is the one: a malformed one before it is passed over, a second well-formed one ignored
        argv.Insert(76, "rollback=x|1"); argv.Add("rollback=7|9");
        var b = BlenderVehicleRig.ParseArgs(argv);
        Assert.Equal(permille == 0 && frames == 0 ? 7 : permille, b.RollPermille); Assert.Equal(permille == 0 && frames == 0 ? 9 : frames, b.RollFrames);
    }

    static BlenderRigAnim.Stage1 E3Rig(BlenderVehicleRig.Args a, bool wheel)
    {
        var m = new HafModel { Scene = 0 }; m.Scenes.Add(new HafScene());
        Box(m, "Hull", 0, .5f, 0, 2, 1, 2); Box(m, "Tube", 0, 1.5f, -2, .25f, .25f, 4);
        Box(m, "Left", -.7f, .3f, 2, .2f, .2f, 4); Box(m, "Right", .7f, .3f, 2, .2f, .2f, 4);
        Mark(a, "guns", "Tube"); Mark(a, "trails", "Left", "Right");
        if (wheel) { Box(m, "Wheel", 1.2f, .4f, 0, .2f, .8f, .8f); Mark(a, "wheels", "Wheel"); }
        return Rig(m, a);
    }

    static BlenderVehicleRig.Args E2Args()
    {
        var argv = Enumerable.Repeat("", 76).ToList(); argv[0] = "rig"; argv[1] = "scene.glb"; argv[6] = "AUTO"; argv[7] = "15"; argv[8] = "-360"; argv[17] = "0"; argv[21] = "0";
        return BlenderVehicleRig.ParseArgs(argv);
    }
    [Theory]
    [InlineData(true, true)]
    [InlineData(true, false)]
    [InlineData(false, true)]
    [InlineData(false, false)]
    public void E2_limits_decline_only_when_the_corresponding_parts_exist(bool rowing, bool parts)
    {
        var m = new HafModel { Scene = 0 }; m.Scenes.Add(new HafScene()); Box(m, "Hull", 0, .5f, 0, 4, 1, 2);
        var a = E2Args();
        if (rowing)
        {
            a.OarSweep = double.NaN;
            if (parts) { Box(m, "Oar", 0, 1.2f, 2, .03f, .03f, 2); Mark(a, "oars", "Oar"); }
        }
        else
        {
            a.FlagFoldOn = true; a.FlagFoldFrames = 100001;
            if (parts) { Box(m, "Banner", 0, 5, 0, .04f, 1, 2); Mark(a, "flags", "Banner"); }
        }
        var s = BlenderVehicleRig.RunStage1(m, a); BlenderVehicleRig.RunStage2(s, a); BlenderVehicleRig.RunStage3(s, a); BlenderVehicleRig.RunStage4(s, a);
        Assert.Null(s.Dies);
        if (parts) Assert.StartsWith(rowing ? "stage 4: the rowing stroke" : "stage 4: the Furl clip", s.Fallback); else Assert.Null(s.Fallback);
    }
    static void Mark(BlenderVehicleRig.Args a, string role, params string[] names) { a.Names[role] = names.ToList(); foreach (string n in names) a.Marked.Add(n); }
    static BlenderRigAnim.Stage1 Rig(HafModel m, BlenderVehicleRig.Args a)
    {
        var s = BlenderVehicleRig.RunStage1(m, a); BlenderVehicleRig.RunStage2(s, a); BlenderVehicleRig.RunStage3(s, a); BlenderVehicleRig.RunStage4(s, a);
        Assert.Null(s.Fallback); Assert.Null(s.Dies); Assert.False(s.Exits); return s;
    }
    static BlenderRigAnim.FCurveData Curve(BlenderRigAnim.ActionData a, string bone, int c)
        => Assert.Single(Assert.Single(a.Slots).FCurves.Where(fc => fc.Bone == bone && fc.Prop == "rotation_quaternion" && fc.Index == c));

    static void Box(HafModel m, string name, float x, float y, float z, float sx, float sy, float sz)
    {
        var p = new List<float>();
        foreach (int dx in new[] { -1, 1 }) foreach (int dy in new[] { -1, 1 }) foreach (int dz in new[] { -1, 1 })
            p.AddRange(new[] { x + dx * sx / 2, y + dy * sy / 2, z + dz * sz / 2 });
        var mesh = new HafMesh { Name = name };
        mesh.Primitives.Add(new HafPrimitive { Positions = p.ToArray(), Indices = new[] { 0, 1, 3, 0, 3, 2, 4, 6, 7, 4, 7, 5, 0, 4, 5, 0, 5, 1, 2, 3, 7, 2, 7, 6, 0, 2, 6, 0, 6, 4, 1, 5, 7, 1, 7, 3 } });
        m.Nodes.Add(new HafNode { Name = name, Mesh = m.Meshes.Count }); m.Meshes.Add(mesh); m.Scenes[0].Nodes.Add(m.Nodes.Count - 1);
    }
}
