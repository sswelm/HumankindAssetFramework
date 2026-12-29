using System;
using System.Collections.Generic;
using System.Linq;
using Xunit;

/// <summary>The tread rig in C# (part d6, 2026-11-16): what the stage models do with LIVE tracks. Parity with Blender is the
/// vehicle_rig drill's (fx_r_tracks_fallback and fx_r_tracks_recoil: every stage row and the GLB's bytes); these hold the
/// shape of the result and the branches that are still left to Blender BY NAME.</summary>
public class VehicleRigTreadTests
{
    static readonly string[] Carriers = { "Bot", "Top", "RampF", "RampR", "RampRT", "WrapF", "WrapR", "WrapGF", "WrapGR" };

    /// <summary>The drill fixture's layout: a hull, two wheels of 0.8 on the belt's side, two of 0.6 on the other, and a belt
    /// of 8 vertices (4 long, 0.1 high) - no link pitch, so the carrier skinning.</summary>
    static HafModel Tracked()
    {
        var m = Model(); Box(m, "Hull", 0, 0, 0, 3, 2, 2);
        Box(m, "W0", 1.6f, 0, 1.2f, .8f, .8f, .25f); Box(m, "W1", -1.6f, 0, 1.2f, .8f, .8f, .25f);
        Box(m, "W2", 1.6f, 0, -1.2f, .6f, .6f, .25f); Box(m, "W3", -1.6f, 0, -1.2f, .6f, .6f, .25f);
        Box(m, "Belt", 0, -.3f, 1.25f, 4, .1f, .2f);
        return m;
    }

    static BlenderVehicleRig.Args TrackedArgs(params string[] tags)
    {
        var a = Args(tags, wheelNames: "W0;W1;W2;W3"); Mark(a, "tracks", "Belt"); return a;
    }
    /// <summary>TrackedArgs at Tread detail 1: one cell, so one bone, per link.</summary>
    static BlenderVehicleRig.Args OneCell(params string[] tags)
    {
        var a = Args(tags, wheelNames: "W0;W1;W2;W3", detail: "1"); Mark(a, "tracks", "Belt"); return a;
    }

    [Fact]
    public void An_oversized_secondary_wheel_spins_without_changing_the_tread_advance_or_weights()
    {
        var baseline = Stages(Tracked(), TrackedArgs(), 4);
        var model = Tracked();
        Box(model, "Tail", -4, 0, 1.2f, 1.4f, 1.4f, .25f);   // larger than the 0.8 sprocket
        var withTail = Stages(model, TrackedArgs("secwheels=Tail"), 4);
        Assert.Null(withTail.Fallback);
        string Advance(BlenderRigAnim.Stage1 s) => Assert.Single(s.Logs4.Where(l => l.StartsWith("VEHICLE tread 'Belt' advance:", StringComparison.Ordinal)));
        Assert.Contains("quantum fallback", Advance(baseline));
        Assert.Equal(Advance(baseline), Advance(withTail));
        var originalBelt = Mesh(baseline, "Mesh___track__Belt");
        var belt = Mesh(withTail, "Mesh___track__Belt");
        Assert.Equal(originalBelt.DefNr.SelectMany(w => w), belt.DefNr.SelectMany(w => w));
        Assert.Equal(originalBelt.DefWeight.SelectMany(w => w), belt.DefWeight.SelectMany(w => w));

        var rig = (BlenderVehicleRig.RigState)withTail.VehicleState;
        int tail = Assert.Single(rig.OffTrack);
        Assert.Equal("Tail", Assert.Single(rig.Clusters[tail].names));
        var spin = Assert.Single(withTail.Actions.Where(x => x.Name == "Spin"));
        Assert.Contains(spin.Slots.SelectMany(slot => slot.FCurves),
            curve => curve.Bone == rig.ClusterBones[tail] && curve.Keys.Last().Value != curve.Keys.First().Value);
    }

    [Fact]
    public void Moving_treads_with_only_secondary_wheels_explain_which_role_is_needed()
    {
        var a = Args(new[] { "secwheels=W0;W1;W2;W3" });
        Mark(a, "tracks", "Belt");
        var s = Stages(Tracked(), a, 2);
        BlenderVehicleRig.RunStage3(s, a);
        Assert.Null(s.Fallback);
        Assert.StartsWith("RuntimeError: Moving treads need a Wheel cluster.", s.Dies);
        Assert.Contains("Mark the tread's wheels as Wheel or enable Static tracks.", s.Logs3.Last());
    }

    /// <summary>Tracked() with its hull along Blender's Y: every box turned a quarter turn about the vertical (glTF (x, y, z) ->
    /// (z, y, -x), the sizes with it). The belt is then 0.2 along X and 4 along Y.</summary>
    static HafModel TrackedAlongY()
    {
        var m = Model();
        void Turned(string name, float x, float y, float z, float sx, float sy, float sz) => Box(m, name, z, y, -x, sz, sy, sx);
        Turned("Hull", 0, 0, 0, 3, 2, 2);
        Turned("W0", 1.6f, 0, 1.2f, .8f, .8f, .25f); Turned("W1", -1.6f, 0, 1.2f, .8f, .8f, .25f);
        Turned("W2", 1.6f, 0, -1.2f, .6f, .6f, .25f); Turned("W3", -1.6f, 0, -1.2f, .6f, .6f, .25f);
        Turned("Belt", 0, -.3f, 1.25f, 4, .1f, .2f);
        return m;
    }

    // 2026-12-26, the Sd.Kfz. 251/22 (a half-track whose hull imports along Y): the tread rig reads x as the band's travel, so it
    // laid the path round the band's cross-section and wrote that rig. A moving tread along Y is refused by name, with the cure.
    [Fact]
    public void A_moving_tread_along_Y_is_refused_by_name_with_orientation_advice()
    {
        var a = TrackedArgs();
        var s = Stages(TrackedAlongY(), a, 2);
        BlenderVehicleRig.RunStage3(s, a);
        Assert.Null(s.Fallback);
        Assert.Equal("RuntimeError: Track 'Belt' runs along Y. Moving treads need the hull along X. Adjust Orientation to align the hull with X, or enable Static tracks.", s.Dies);
        Assert.Equal("VEHICLE ERROR: " + s.Dies.Substring("RuntimeError: ".Length), s.Logs3.Last());
        Assert.Contains("a moving tread along Y: the script's own refusal", s.Notes);
    }

    [Fact]
    public void Static_tracks_and_an_X_aligned_orientation_both_rig_the_model()
    {
        // Static tracks: no tread is moved, so no axis is read
        var still = Args(null, tracksStatic: true, wheelNames: "W0;W1;W2;W3"); Mark(still, "tracks", "Belt");
        Assert.Null(Stages(TrackedAlongY(), still, 3).Fallback);
        // the Orientation dial, a quarter turn either way: the rig of the model along X - the nine carriers, the tread skinned
        foreach (double yaw in new[] { 90.0, -90.0 })
        {
            var a = TrackedArgs(); a.ModelRot = new[] { 0.0, 0.0, yaw };
            var s = Stages(TrackedAlongY(), a, 3);
            Assert.Null(s.Fallback);
            Assert.Equal(9, s.Armature.BoneNodes.Select(b => s.Names.BoneOfJoint[b]).Count(n => n.StartsWith("Track_00_", StringComparison.Ordinal)));
            Assert.Contains(s.Logs3, l => l.StartsWith("VEHICLE tread 'Belt' skinned (carrier blend fallback): ", StringComparison.Ordinal));
            Assert.DoesNotContain("a moving tread along Y: the script's own refusal", s.Notes);
        }
        // and the model along X is not refused when it is turned ONTO Y by the dial: the rule reads the turned model
        var wrong = TrackedArgs(); wrong.ModelRot = new[] { 0.0, 0.0, 90.0 };
        var t = BlenderVehicleRig.RunStage1(Tracked(), wrong); BlenderVehicleRig.RunStage2(t, wrong); BlenderVehicleRig.RunStage3(t, wrong);
        Assert.StartsWith("RuntimeError: Track 'Belt' runs along Y.", t.Dies);
    }

    [Fact]
    public void A_tread_part_wider_than_long_whose_wheels_are_spread_along_X_is_not_refused()
    {
        // both tracks of a short, wide hull in ONE part: 4 long, 5 across - the wheels stand 3.2 apart along X and 2.4 across
        var m = Model(); Box(m, "Hull", 0, 0, 0, 3, 2, 2);
        Box(m, "W0", 1.6f, 0, 1.2f, .8f, .8f, .25f); Box(m, "W1", -1.6f, 0, 1.2f, .8f, .8f, .25f);
        Box(m, "W2", 1.6f, 0, -1.2f, .6f, .6f, .25f); Box(m, "W3", -1.6f, 0, -1.2f, .6f, .6f, .25f);
        Box(m, "Belt", 0, -.3f, 0, 4, .1f, 5);
        var s = Stages(m, TrackedArgs(), 3);
        Assert.Null(s.Fallback);
        Assert.Contains("a tread part wider than long whose wheels are spread along X (not refused)", s.Notes);
        Assert.Contains(s.Logs3, l => l.StartsWith("VEHICLE tread 'Belt' skinned (carrier blend fallback): ", StringComparison.Ordinal));
        // the wheels asked are the TREAD's: a Secondary wheel far out to the side (6 across with it) spins and says nothing here
        Box(m, "Far", 0, 0, 4.8f, .8f, .8f, .25f);
        var withFar = Stages(m, TrackedArgs("secwheels=Far"), 3);
        Assert.Null(withFar.Fallback);
        Assert.Contains("a tread part wider than long whose wheels are spread along X (not refused)", withFar.Notes);
        // the ordinary belt takes neither note
        var plain = Stages(Tracked(), TrackedArgs(), 3);
        Assert.DoesNotContain(plain.Notes, n => n.Contains("along Y") || n.Contains("wider than long"));
    }

    // THE RULE (vehicle_rig.py's _tread_runs_along_y; the same table is in Tests/test_vehicle_rig_math.py): the size of the part's
    // world box, then the wheels' centres as x0,y0;x1,y1;...
    [Theory]
    [InlineData(3.65f, 0.28f, 0.89f, "", false)]                          // along X: every tracked vehicle so far
    [InlineData(0.28f, 3.65f, 0.89f, "", true)]                           // the half-track's band, no wheel marked
    [InlineData(0.28f, 3.65f, 0.89f, "0.8,1.6", true)]                    // one wheel says nothing
    [InlineData(0.28f, 3.65f, 0.89f, "0.8,-1.25;0.8,1.61;-0.8,-1.25;-0.8,1.61", true)]   // its wheels: 1.6 across, 2.86 along Y
    [InlineData(4f, 5f, 0.1f, "1.6,1.2;-1.6,1.2;1.6,-1.2;-1.6,-1.2", false)]            // wider than long, the wheels along X
    [InlineData(4f, 5f, 0.1f, "1.2,1.2;-1.2,1.2;1.2,-1.2;-1.2,-1.2", true)]             // the wheels say neither: the part decides
    [InlineData(4f, 5f, 0.1f, "1.6,0;-1.6,0", false)]                     // two wheels in line along X
    [InlineData(0.28f, 3.65f, 0.89f, "0.8,-1.25;-0.8,-1.25", true)]       // only the two sprockets marked: one axle is spread ACROSS the hull, and a band 0.28 wide does not span 1.6
    [InlineData(2f, 5f, 0.1f, "1.6,1.2;-1.6,1.2;1.6,-1.2;-1.6,-1.2", true)]             // wheels along X, but the part does not reach them: 2 long under a spread of 3.2
    [InlineData(3.2f, 5f, 0.1f, "1.6,1.2;-1.6,1.2;1.6,-1.2;-1.6,-1.2", false)]          // a part exactly as long as its wheels are spread reaches them
    [InlineData(4f, 5f, 0.1f, "1,1;0,1E-08", false)]                      // the spreads are doubles: 1 against 1 - 1e-8 (in float32 a tie, which would refuse)
    [InlineData(2f, 2f, 0.5f, "", false)]                                 // a tie is X, as the hull's length axis is
    [InlineData(0.28f, 0.89f, 3.65f, "", false)]                          // a band on end: another fault, not this one
    [InlineData(0.28f, 3.65f, 3.65f, "", true)]                           // as high as long still runs along Y
    public void A_tread_runs_along_Y_when_its_box_does_and_its_wheels_do_not_say_X(float sx, float sy, float sz, string wheels, bool alongY)
    {
        var centres = wheels.Split(new[] { ';' }, StringSplitOptions.RemoveEmptyEntries)
            .Select(w => w.Split(',').Select(v => float.Parse(v, System.Globalization.CultureInfo.InvariantCulture)).Concat(new[] { 0.4f }).ToArray()).ToList();
        Assert.Equal(alongY, BlenderVehicleRig.TreadRunsAlongY(sx, sy, sz, centres));
    }

    [Fact]
    public void The_Lab_names_the_track_along_Y_before_a_Generate_and_a_quarter_turn_of_the_dial_clears_it()
    {
        // the Sd.Kfz. 251/22's part list: two bands 0.28 x 3.65 x 0.89, the wheels 1.6 apart across and 2.9 apart along the hull
        var tracks = new List<(string name, float[] size)> { ("Object_3", new[] { 0.28f, 3.6536f, 0.8934f }), ("Object_7", new[] { 0.28f, 3.6536f, 0.8934f }) };
        var wheels = new List<float[]> { new[] { -0.8f, -1.25f, 0.48f }, new[] { -0.81f, 1.61f, 0.43f }, new[] { 0.8f, -1.25f, 0.48f }, new[] { 0.73f, 1.61f, 0.43f } };
        Assert.Equal("Object_3", BlenderVehicleRig.TrackAlongYInLab(tracks, wheels, 0, 0, 0));
        Assert.Null(BlenderVehicleRig.TrackAlongYInLab(tracks, wheels, 0, 0, 90));
        Assert.Null(BlenderVehicleRig.TrackAlongYInLab(tracks, wheels, 0, 0, -90));
        Assert.Equal("Object_3", BlenderVehicleRig.TrackAlongYInLab(tracks, wheels, 0, 0, 180));   // half a turn is the same axis
        Assert.Null(BlenderVehicleRig.TrackAlongYInLab(tracks, wheels, 90, 0, 0));                 // rolled onto its side: on end, not along Y
        // the second track is named when the first is fine, and no track is no finding
        var mixed = new List<(string name, float[] size)> { ("Ahead", new[] { 3.65f, 0.28f, 0.89f }), ("Across", new[] { 0.28f, 3.65f, 0.89f }) };
        Assert.Equal("Across", BlenderVehicleRig.TrackAlongYInLab(mixed, new List<float[]>(), 0, 0, 0));
        Assert.Equal("Ahead", BlenderVehicleRig.TrackAlongYInLab(mixed, new List<float[]>(), 0, 0, 90));
        Assert.Null(BlenderVehicleRig.TrackAlongYInLab(new List<(string name, float[] size)>(), wheels, 0, 0, 0));
        // the dial's order is the script's, the yaw first: a band along X is yawed onto Y and then rolled on end - not along Y
        // (the roll first would leave it along X, and the yaw would then lay it along Y)
        Assert.Null(BlenderVehicleRig.TrackAlongYInLab(mixed.Take(1).ToList(), new List<float[]>(), 90, 0, 90));
        // the wheels turn with the model: along X as imported, a part wider than long is cleared by them - and named once turned
        var wide = new List<(string name, float[] size)> { ("Both", new[] { 4f, 5f, 0.1f }) };
        var four = new List<float[]> { new[] { 1.6f, 1.2f, 0f }, new[] { -1.6f, 1.2f, 0f }, new[] { 1.6f, -1.2f, 0f }, new[] { -1.6f, -1.2f, 0f } };
        Assert.Null(BlenderVehicleRig.TrackAlongYInLab(wide, four, 0, 0, 0));
        Assert.Null(BlenderVehicleRig.TrackAlongYInLab(wide, four, 0, 0, 90));     // turned: 5 long, 4 across - along X by its box
        var long4 = new List<(string name, float[] size)> { ("Both", new[] { 5f, 4f, 0.1f }) };
        Assert.Equal("Both", BlenderVehicleRig.TrackAlongYInLab(long4, four, 0, 0, 90));   // turned onto Y, its wheels with it
        // all three angles at once (computed apart from the code under test, Rx @ Ry @ Rz): at (20, 30, 10) the box is 4.21 x 5.84 and
        // two wheels on a diagonal come out 2.37 apart along X and 3.21 along Y - named; at (25, 35, -15) the box is 4.28 x 4.73 and
        // two wheels come out 2.16 along X and 0.94 along Y - cleared. A wrong sign in one of the matrix's mixed terms swaps both.
        Assert.Equal("Both", BlenderVehicleRig.TrackAlongYInLab(wide, new List<float[]> { new[] { 1.6f, 1.2f, 0f }, new[] { -1.6f, -1.2f, 0f } }, 20, 30, 10));
        Assert.Null(BlenderVehicleRig.TrackAlongYInLab(wide, new List<float[]> { new[] { 1.5f, -0.5f, 0f }, new[] { -1.5f, 0.5f, 0f } }, 25, 35, -15));
        // a wheel's HEIGHT reaches the turned y under a roll: two wheels 3 apart in height and 1 apart along X, the model rolled
        // a quarter turn - they are then 3 apart along Y, and a part 4 x 5 that spans the 1 along X is not cleared by them;
        // without the roll they are 0 apart along Y and clear it
        var stacked = new List<float[]> { new[] { 0.5f, 0f, 1.5f }, new[] { -0.5f, 0f, -1.5f } };
        Assert.Null(BlenderVehicleRig.TrackAlongYInLab(wide, stacked, 0, 0, 0));
        var flat = new List<(string name, float[] size)> { ("Both", new[] { 4f, 0.1f, 5f }) };          // rolled: 4 x 5 x 0.1
        Assert.Equal("Both", BlenderVehicleRig.TrackAlongYInLab(flat, stacked, 90, 0, 0));
    }

    // The review of PR #422 (2026-12-28): the button "Turn the model 90° (Yaw Z)" adds a quarter turn to the dial's Yaw Z, and
    // the dial applies the yaw FIRST. Each expected turned box below is worked out by hand from that order: yaw about the
    // file's Z, then pitch about Y, then roll about X.
    [Theory]
    // the Sd.Kfz. 251/22 as imported: 0.28 x 3.65 x 0.89 -> yawed 3.65 x 0.28 x 0.89, along X
    [InlineData(0.28f, 3.65f, 0.89f, 0f, 0f, 0f, true, 90f)]
    [InlineData(0.28f, 3.65f, 0.89f, 0f, 0f, 180f, true, -90f)]      // the dial wraps: 180 + 90 is -90
    [InlineData(0.28f, 3.65f, 0.89f, 0f, 0f, -180f, true, -90f)]
    [InlineData(0.28f, 3.65f, 0.89f, 0f, 0f, 90f, false, -180f)]     // already along X: one more quarter lays it along Y again
    // the band's length along the FILE's Z (a model standing on its nose), laid down with Roll X 90: the yaw turns it about
    // its own length, so it lies along Y at every yaw (0.28 x 3.65 x 0.89, then 0.89 x 3.65 x 0.28, ...)
    [InlineData(0.28f, 0.89f, 3.65f, 90f, 0f, 0f, false, 90f)]
    [InlineData(0.28f, 0.89f, 3.65f, 90f, 0f, 90f, false, -180f)]
    [InlineData(0.28f, 0.89f, 3.65f, 90f, 0f, -90f, false, 0f)]
    // 0.89 x 3.65 x 0.28 under Pitch Y 90 reads 0.28 x 3.65 x 0.89, along Y; one quarter of yaw first makes the file's box
    // 3.65 x 0.89 x 0.28 and the pitch then stands its length up: 0.28 x 0.89 x 3.65, on end - no warning would name it
    [InlineData(0.89f, 3.65f, 0.28f, 0f, 90f, 0f, false, 90f)]
    // the same pitch with the dial at -90: the turn brings the yaw to 0, where the pitch alone stands 3.65 x 0.28 x 0.89 up
    // (0.89 x 0.28 x 3.65); as the dial stands it reads 0.89 x 3.65 x 0.28, along Y and not on end - stood on end BY the turn
    [InlineData(3.65f, 0.28f, 0.89f, 0f, 90f, -90f, false, 0f)]
    // a tie is not on end: 0.5 x 2 x 2 under Pitch Y 90 reads 2 x 2 x 0.5 now and 2 x 0.5 x 2 after the turn - as high as long
    [InlineData(0.5f, 2f, 2f, 0f, 90f, 0f, true, 90f)]
    public void A_quarter_turn_of_Yaw_Z_is_offered_only_where_it_lays_the_track_along_X(float sx, float sy, float sz, float rx, float ry, float rz, bool cures, float yaw)
    {
        var tracks = new List<(string name, float[] size)> { ("T", new[] { sx, sy, sz }) };
        Assert.Equal(cures, BlenderVehicleRig.QuarterYawCuresInLab(tracks, new List<float[]>(), rx, ry, rz, out float turned));
        Assert.Equal(yaw, turned);
    }

    [Fact]
    public void The_quarter_turn_is_judged_on_every_track_and_with_the_wheels()
    {
        // one track is cured by the turn and the other is laid along Y by it: not offered
        var mixed = new List<(string name, float[] size)> { ("Ahead", new[] { 3.65f, 0.28f, 0.89f }), ("Across", new[] { 0.28f, 3.65f, 0.89f }) };
        Assert.False(BlenderVehicleRig.QuarterYawCuresInLab(mixed, new List<float[]>(), 0, 0, 0, out _));
        // the half-track's own part list (two bands, its four wheels): offered, and the dial then holds 90
        var tracks = new List<(string name, float[] size)> { ("Object_3", new[] { 0.28f, 3.6536f, 0.8934f }), ("Object_7", new[] { 0.28f, 3.6536f, 0.8934f }) };
        var wheels = new List<float[]> { new[] { -0.8f, -1.25f, 0.48f }, new[] { -0.81f, 1.61f, 0.43f }, new[] { 0.8f, -1.25f, 0.48f }, new[] { 0.73f, 1.61f, 0.43f } };
        Assert.True(BlenderVehicleRig.QuarterYawCuresInLab(tracks, wheels, 0, 0, 0, out float yaw));
        Assert.Equal(90f, yaw);
        // both tracks of a short, wide hull in one part, 5 long and 4 across with its wheels: along X as it stands; turned, the
        // wheels turn with it and no longer clear a part that is then wider than long - the turn is not a cure (nor is it asked for)
        var long4 = new List<(string name, float[] size)> { ("Both", new[] { 5f, 4f, 0.1f }) };
        var four = new List<float[]> { new[] { 1.6f, 1.2f, 0f }, new[] { -1.6f, 1.2f, 0f }, new[] { 1.6f, -1.2f, 0f }, new[] { -1.6f, -1.2f, 0f } };
        Assert.False(BlenderVehicleRig.QuarterYawCuresInLab(long4, four, 0, 0, 0, out _));
        // no track at all: nothing to cure, nothing stood on end
        Assert.True(BlenderVehicleRig.QuarterYawCuresInLab(new List<(string name, float[] size)>(), wheels, 0, 0, 0, out _));
        // the wheels are part of the judgement: the belt 4 long and 5 across with the dial at -90 comes to Yaw Z 0 by the turn,
        // where its four wheels (3.2 apart along X, 2.4 across) clear it - and without them its box alone runs along Y
        var wide = new List<(string name, float[] size)> { ("Both", new[] { 4f, 5f, 0.1f }) };
        Assert.True(BlenderVehicleRig.QuarterYawCuresInLab(wide, four, 0, 0, -90, out float back, useWheelCentres: true));
        Assert.Equal(0f, back);
        Assert.False(BlenderVehicleRig.QuarterYawCuresInLab(wide, new List<float[]>(), 0, 0, -90, out _, useWheelCentres: true));
    }

    [Fact]
    public void An_oblique_yaw_can_turn_a_diagonal_belt_onto_Y_even_if_its_box_predicts_a_cure()
    {
        var model = Model();
        Box(model, "Wheel", 0, 0, 0);
        Box(model, "Diagonal", 0, 0, 0, .2f, .3f, 4f);
        var vertices = model.Meshes[1].Primitives[0].Positions;
        // In the rig's axes the belt runs diagonally with x = -y/2, plus its own .2 width.
        for (int i = 0; i < vertices.Length; i += 3) vertices[i] += vertices[i + 2] / 2f;
        var tracks = new[] { ("Diagonal", new[] { 2.2f, 4f, .3f }) };
        var wheels = new[] { new[] { 0f, 0f, 0f } };
        Assert.Equal("Diagonal", BlenderVehicleRig.TrackAlongYInLab(tracks, wheels, 0, 0, 30f));
        Assert.Null(BlenderVehicleRig.TrackAlongYInLab(tracks, wheels, 0, 0, 120f));

        var args = Args(wheelNames: "Wheel");
        Mark(args, "tracks", "Diagonal");
        args.ModelRot = new[] { 0.0, 0.0, 30.0 };
        Assert.Null(Stages(model, args, 3).Fallback);
        args.ModelRot[2] = 120.0;
        var turned = Stages(model, args, 2);
        BlenderVehicleRig.RunStage3(turned, args);
        Assert.StartsWith("RuntimeError: Track 'Diagonal' runs along Y.", turned.Dies);

        Assert.False(BlenderVehicleRig.QuarterYawCuresInLab(tracks, wheels, 0, 0, 30f, out _));
    }

    // The second review (2026-12-29): the first form withheld the button for ANY track on end after the turn.
    [Fact]
    public void A_part_already_on_end_does_not_withhold_the_turn_and_one_stood_on_end_by_it_does_whichever_track_it_is()
    {
        // a band 3.65 long along Y and an end piece of the track that stands on end as imported (0.28 x 0.5 x 0.9): the turn
        // lays the band along X, and the end piece stands as it stood
        var withEnd = new List<(string name, float[] size)> { ("Run", new[] { 0.28f, 3.65f, 0.2f }), ("Arc", new[] { 0.28f, 0.5f, 0.9f }) };
        Assert.Equal("Run", BlenderVehicleRig.TrackAlongYInLab(withEnd, new List<float[]>(), 0, 0, 0));
        Assert.True(BlenderVehicleRig.QuarterYawCuresInLab(withEnd, new List<float[]>(), 0, 0, 0, out float yaw));
        Assert.Equal(90f, yaw);
        // under Pitch Y 90 the SECOND track is the one the turn stands on end (0.89 x 3.65 x 0.28 -> 0.28 x 0.89 x 3.65); the
        // first (0.3 x 0.9 x 3.65 -> 3.65 x 0.3 x 0.9) is laid along X by it
        var second = new List<(string name, float[] size)> { ("Fine", new[] { 0.3f, 0.9f, 3.65f }), ("Up", new[] { 0.89f, 3.65f, 0.28f }) };
        Assert.False(BlenderVehicleRig.QuarterYawCuresInLab(second, new List<float[]>(), 0, 90, 0, out _));
        Assert.True(BlenderVehicleRig.QuarterYawCuresInLab(second.Take(1).ToList(), new List<float[]>(), 0, 90, 0, out _));
    }

    [Fact]
    public void Wheel_parts_can_clear_a_wide_belt_only_if_they_are_rigged_as_individual_wheels()
    {
        var model = Model();
        Box(model, "WheelA", 0, 0, -.5f, 2f, 2f, 2f);
        Box(model, "WheelB", 0, 0, .5f, 2f, 2f, 2f);
        Box(model, "Across", 0, 0, 0, .25f, .1f, 5f);
        Box(model, "Wide", 0, 0, 0, 5f, .1f, 4f);
        var tracks = new[] { ("Across", new[] { .25f, 5f, .1f }), ("Wide", new[] { 5f, 4f, .1f }) };
        var wheels = new[] { new[] { 0f, .5f, 0f }, new[] { 0f, -.5f, 0f } };
        Assert.Equal("Across", BlenderVehicleRig.TrackAlongYInLab(tracks, wheels, 0, 0, 0f));
        Assert.Null(BlenderVehicleRig.TrackAlongYInLab(tracks, wheels, 0, 0, 90f));

        var args = Args(wheelNames: "WheelA;WheelB");
        Mark(args, "tracks", "Across", "Wide");
        args.ModelRot[2] = 90.0;
        var grouped = Stages(model, args, 2);
        BlenderVehicleRig.RunStage3(grouped, args);
        Assert.StartsWith("RuntimeError: Track 'Wide' runs along Y.", grouped.Dies);
        Assert.False(BlenderVehicleRig.QuarterYawCuresInLab(tracks, wheels, 0, 0, 0f, out _));

        args.WheelGroupPart = true;
        Assert.Null(Stages(model, args, 3).Fallback);
        Assert.True(BlenderVehicleRig.QuarterYawCuresInLab(tracks, wheels, 0, 0, 0f, out _, useWheelCentres: true));
    }

    // Two cases the review's plants passed: the rule asked of the FIRST track only, and its height argument given the length.
    [Fact]
    public void The_second_moving_track_is_refused_when_only_it_runs_along_Y()
    {
        // Tracked()'s belt along X on one side, and a second belt of the same section turned onto Y on the other
        var m = Tracked(); Box(m, "BeltAcross", 0, -.3f, -1.25f, .2f, .1f, 4);
        var a = Args(null, wheelNames: "W0;W1;W2;W3"); Mark(a, "tracks", "Belt", "BeltAcross");
        var s = Stages(m, a, 2);
        BlenderVehicleRig.RunStage3(s, a);
        Assert.StartsWith("RuntimeError: Track 'BeltAcross' runs along Y.", s.Dies);
    }

    [Fact]
    public void A_band_higher_than_it_is_long_or_wide_is_not_called_along_Y()
    {
        // 0.2 long, 0.5 across, 4 high: wider than long, and on end - another fault, which the rule does not name. With the
        // length given for the height (0.2) the part would read as along Y and be refused.
        var m = Model(); Box(m, "Hull", 0, 0, 0, 3, 2, 2);
        Box(m, "W0", 1.6f, 0, 1.2f, .8f, .8f, .25f); Box(m, "W1", -1.6f, 0, 1.2f, .8f, .8f, .25f);
        Box(m, "Belt", 0, 0, 1.25f, .2f, 4, .5f);
        var a = Args(null, wheelNames: "W0;W1"); Mark(a, "tracks", "Belt");
        var s = Stages(m, a, 2);
        BlenderVehicleRig.RunStage3(s, a);
        Assert.True(s.Dies == null || !s.Dies.Contains("runs along Y"), s.Dies);
        Assert.DoesNotContain("a moving tread along Y: the script's own refusal", s.Notes);
    }

    [Fact]
    public void Live_tracks_get_nine_bones_after_the_wheels_and_a_subdivided_mesh_of_polygons()
    {
        var a = TrackedArgs(); var s = Stages(Tracked(), a, 3);
        Assert.Null(s.Fallback);
        var bones = s.Armature.BoneNodes.Select(b => s.Names.BoneOfJoint[b]).ToList();
        // the belt sits at Blender y = -1.25: the R side; track 0
        Assert.Equal(new[] { "Root", "Wheel_00", "Wheel_01", "Wheel_02", "Wheel_03" }.Concat(Carriers.Select(c => "Track_00_R_" + c)), bones);
        var belt = Mesh(s, "Mesh___track__Belt");
        Assert.NotNull(belt.PolyStart);                       // the subdivision leaves quads and larger faces
        Assert.True(belt.Vertices > 8);
        Assert.Equal(belt.Faces.Length, belt.PolyStart[belt.FaceCount]);
        Assert.All(Enumerable.Range(0, belt.FaceCount), f => Assert.True(belt.CornerCount(f) >= 3));
        Assert.Contains(Enumerable.Range(0, belt.FaceCount), f => belt.CornerCount(f) > 3);
        // a group per carrier bone, by name; every vertex's weights make one
        Assert.Equal(Carriers.Select(c => "Track_00_R_" + c).OrderBy(n => n, StringComparer.Ordinal), belt.Groups);
        // the smoothing normalizes a vertex to 1 and then drops each share of 0.005 or less (at most 8 of the 9 groups): what stays
        // is each above 0.005 and together within 0.04 under 1
        Assert.All(Enumerable.Range(0, belt.Vertices), v => Assert.InRange(belt.DefWeight[v].Sum(), 1f - 8 * .005f, 1f + 1e-5f));
        Assert.All(Enumerable.Range(0, belt.Vertices), v => Assert.All(belt.DefWeight[v], w => Assert.True(w > .005f)));
        Assert.All(Enumerable.Range(0, belt.Vertices), v => Assert.Equal(belt.DefNr[v].Count, belt.DefNr[v].Distinct().Count()));
        Assert.Contains(s.Logs3, l => l.StartsWith("VEHICLE tread 'Belt' subdivided: 8 -> " + belt.Vertices + " verts", StringComparison.Ordinal));
        Assert.Contains(s.Logs3, l => l.StartsWith("VEHICLE tread 'Belt' skinned (carrier blend fallback): ", StringComparison.Ordinal));
        // every other part keeps its triangles
        Assert.All(s.Objects.Where(o => o.Type == "MESH" && o.Name != "Mesh___track__Belt"), o => Assert.Null(o.Mesh.PolyStart));
    }

    [Fact]
    public void The_conveyor_keys_the_wrap_bones_rotation_and_the_carriers_location_and_the_polygons_export_as_triangles()
    {
        var a = TrackedArgs(); var s = Stages(Tracked(), a, 4);
        Assert.Null(s.Fallback);
        var spin = Assert.Single(s.Actions.Where(x => x.Name == "Spin"));
        var curves = spin.Slots.SelectMany(sl => sl.FCurves).ToList();
        foreach (string c in new[] { "WrapF", "WrapR", "WrapGF", "WrapGR" })
            Assert.Equal(3, curves.Count(fc => fc.Bone == "Track_00_R_" + c && fc.Prop == "rotation_euler"));
        foreach (string c in new[] { "Bot", "Top", "RampF", "RampR", "RampRT" })
        {
            Assert.Equal(3, curves.Count(fc => fc.Bone == "Track_00_R_" + c && fc.Prop == "location"));
            Assert.DoesNotContain(curves, fc => fc.Bone == "Track_00_R_" + c && fc.Prop != "location");
        }
        // the bottom run and the top run slide by the same distance, opposite ways (their bones stand alike)
        float End(string bone, int index) => curves.Single(fc => fc.Bone == bone && fc.Prop == "location" && fc.Index == index).Keys.Last().Value;
        var bot = Enumerable.Range(0, 3).Select(i => End("Track_00_R_Bot", i)).ToArray(); var top = Enumerable.Range(0, 3).Select(i => End("Track_00_R_Top", i)).ToArray();
        Assert.Contains(bot, v => v != 0f);
        Assert.Equal(bot.Select(v => -v), top);
        Assert.Contains(s.Logs4, l => l.StartsWith("VEHICLE tread conveyor v5: 1 tread(s), tread quantum -120.0 deg (wheels -360.0)", StringComparison.Ordinal));

        var belt = Mesh(s, "Mesh___track__Belt"); int tris = belt.Faces.Length - 2 * belt.FaceCount;   // a face of n corners makes n - 2 triangles
        var x = BlenderVehicleRig.RunStage5(s, a);
        Assert.Null(s.Fallback); Assert.NotNull(x); Assert.Null(x.Fallback);
        // the exported meshes carry their datablock names; the belt is the one that is not a box of 12 triangles
        var exported = Assert.Single(x.Meshes.Where(me => me.Primitives.Sum(p => p.Indices.Length) / 3 != 12));
        Assert.Equal(tris, exported.Primitives.Sum(p => p.Indices.Length) / 3);
        int all = s.Objects.Where(o => o.Type == "MESH").Sum(o => o.Mesh.Faces.Length - 2 * o.Mesh.FaceCount);
        Assert.Contains(s.Logs5, l => l.Contains(", " + all + " tris across 6 mesh(es)"));
    }

    /// <summary>The whole-model doubling on a tread mesh of polygons: every face gets a copy of its own size on vertices of its own.</summary>
    [Fact]
    public void Double_sided_doubles_a_polygon_tread_face_for_face()
    {
        var a = TrackedArgs(); a.DoubleSided = true;
        var s = Stages(Tracked(), a, 4); Assert.Null(s.Fallback);
        var before = Mesh(s, "Mesh___track__Belt"); int nv = before.Vertices, nf = before.FaceCount, nc = before.Faces.Length;
        var sizes = Enumerable.Range(0, nf).Select(f => before.CornerCount(f)).ToArray();
        var x = BlenderVehicleRig.RunStage5(s, a);
        Assert.Null(s.Fallback); Assert.NotNull(x); Assert.Null(x.Fallback);
        var after = Mesh(s, "Mesh___track__Belt");
        Assert.NotNull(after.PolyStart);
        Assert.Equal(2 * nv, after.Vertices); Assert.Equal(2 * nf, after.FaceCount); Assert.Equal(2 * nc, after.Faces.Length);
        Assert.Equal(sizes.Concat(sizes), Enumerable.Range(0, after.FaceCount).Select(f => after.CornerCount(f)));   // the copies after the originals, each its source's size
        Assert.All(Enumerable.Range(nc, nc), c => Assert.True(after.Faces[c] >= nv));                                 // a copy stands on copied vertices only
        Assert.Contains(s.Logs5, l => l.StartsWith("VEHICLE double-sided 'Mesh___track__Belt': " + nv + " -> " + 2 * nv + " verts", StringComparison.Ordinal));
    }

    [Fact]
    public void The_inside_out_fix_walks_a_polygon_tread_and_leaves_an_outward_one_alone()
    {
        var a = TrackedArgs(); a.FixInsideOut = true;
        var s = Stages(Tracked(), a, 4); Assert.Null(s.Fallback);
        var before = (int[])Mesh(s, "Mesh___track__Belt").Faces.Clone();
        var x = BlenderVehicleRig.RunStage5(s, a);
        Assert.Null(s.Fallback); Assert.NotNull(x); Assert.Null(x.Fallback);
        Assert.Equal(before, Mesh(s, "Mesh___track__Belt").Faces);   // the belt box faces outward: kept as authored
        Assert.Contains(s.Logs5, l => l.StartsWith("VEHICLE inside-out fix: 0 island(s) reversed (interior-facing), 6 kept as authored", StringComparison.Ordinal));
    }

    /// <summary>Both newly enabled finishing passes must observe Generate's callback while processing a polygon mesh.</summary>
    [Theory]
    [InlineData(false, false)] [InlineData(false, true)]
    [InlineData(true, false)] [InlineData(true, true)]
    public void Polygon_finishing_observes_cancellation_and_deadlines_before_committing_the_mesh(bool doubleSided, bool cancel)
    {
        var a = TrackedArgs(); a.DoubleSided = doubleSided; a.FixInsideOut = !doubleSided;
        var s = Stages(Tracked(), a, 4);
        // Isolate the subdivided tread, so the polls exercise polygon finishing rather than
        // stopping on one of the small triangular parts that normally precedes it.
        s.Objects.RemoveAll(o => o.Type == "MESH" && o.Mesh.PolyStart == null);
        var before = Mesh(s, "Mesh___track__Belt"); var positions = (float[])before.Positions.Clone(); var faces = (int[])before.Faces.Clone();
        int polls = 0, caller = System.Threading.Thread.CurrentThread.ManagedThreadId;
        Action checkpoint = () => {
            Assert.Equal(caller, System.Threading.Thread.CurrentThread.ManagedThreadId);
            if (++polls != 3) return;
            if (cancel) throw new OperationCanceledException();
            throw new TimeoutException("deadline");
        };
        if (cancel) Assert.Throws<OperationCanceledException>(() => BlenderVehicleRig.RunStage5(s, a, checkpoint: checkpoint));
        else Assert.Throws<TimeoutException>(() => BlenderVehicleRig.RunStage5(s, a, checkpoint: checkpoint));
        Assert.Equal(3, polls); Assert.Same(before, Mesh(s, "Mesh___track__Belt"));
        Assert.Equal(positions, before.Positions); Assert.Equal(faces, before.Faces);
        Assert.DoesNotContain(s.Logs5, l => l.StartsWith("VEHICLE double-sided '", StringComparison.Ordinal) || l.StartsWith("VEHICLE inside-out fix:", StringComparison.Ordinal));
        Assert.Null(s.Fallback); Assert.Null(s.Dies);
    }

    /// <summary>From the review of PR 290, the two rows no fixture proves yet: a tread part also marked Flip, or a rudder (its own shell).</summary>
    [Theory]
    [InlineData("flip", "stage 5: the winding flip of a mesh of polygons (a subdivided tread, or a direct FBX import's part) is not modelled yet")]
    [InlineData("rudder", "stage 5: the double-sided shell of a mesh of polygons (a subdivided tread, or a direct FBX import's part) is not modelled yet")]
    public void A_pass_no_fixture_proves_leaves_a_polygon_tread_by_name(string pass, string reason)
    {
        var a = TrackedArgs();
        Mark(a, pass == "rudder" ? "rudders" : "flip", "Belt");
        var s = Stages(Tracked(), a, 4); Assert.Null(s.Fallback);
        Assert.Null(BlenderVehicleRig.RunStage5(s, a));
        Assert.Equal(reason, s.Fallback);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void A_polygon_rudder_exports_without_doubling_when_its_box_is_unticked(bool globalDouble)
    {
        var a = TrackedArgs("rudderdouble=off");
        a.DoubleSided = globalDouble;
        Mark(a, "rudders", "Belt");
        var s = Stages(Tracked(), a, 4);
        Assert.Null(s.Fallback);
        const string name = "Mesh___rud__Belt";
        var rudder = Mesh(s, name);
        Assert.NotNull(rudder.PolyStart);

        var export = BlenderVehicleRig.RunStage5(s, a);

        Assert.Null(s.Fallback);
        Assert.NotNull(export);
        Assert.Null(export.Fallback);
        Assert.Same(rudder, Mesh(s, name));
        Assert.Contains(s.Logs5, line => line.StartsWith("VEHICLE not doubled: 1 mesh(es)", StringComparison.Ordinal));
        Assert.DoesNotContain(s.Logs5, line => line.StartsWith("VEHICLE double-sided '" + name + "'", StringComparison.Ordinal));
    }

    /// <summary>The one case still named: a part marked both a live tread and Two-sided keeps the Two-sided mesh name, so the pass's
    /// own faces would be polygons.</summary>
    [Fact]
    public void A_part_that_is_a_live_tread_and_Two_sided_is_left_by_name()
    {
        var a = TrackedArgs(); Mark(a, "twosided", "Belt");
        var s = Stages(Tracked(), a, 4); Assert.Null(s.Fallback);
        Assert.NotNull(Mesh(s, "Mesh___two__Belt").PolyStart);
        Assert.Null(BlenderVehicleRig.RunStage5(s, a));
        Assert.Equal("stage 5: the Two-sided pass on a mesh of polygons (a subdivided tread, or a direct FBX import's part) is not modelled yet", s.Fallback);
    }

    [Fact]
    public void Rigid_links_only_count_on_tracks_that_run_and_a_belt_without_a_pitch_keeps_its_carriers()
    {
        var stat = Args(new[] { "treadmode=links" }, tracksStatic: true); Mark(stat, "wheels", "W0", "W1", "W2", "W3"); Mark(stat, "tracks", "Belt");
        Assert.True(stat.TracksStatic); Assert.False(stat.TreadLinks);   // the mode only counts on tracks that run
        var s = Stages(Tracked(), stat, 3);
        Assert.Null(s.Fallback);
        Assert.DoesNotContain(s.Armature.BoneNodes, b => s.Names.BoneOfJoint[b].StartsWith("Track_", StringComparison.Ordinal));
        Assert.DoesNotContain(s.Objects, o => o.Mesh?.PolyStart != null);

        // live tracks, rigid links asked, but the 8-vertex belt has no link pitch: nothing to instance, the nine carriers stay
        var links = TrackedArgs("treadmode=links"); Assert.True(links.TreadLinks);
        var live = Stages(Tracked(), links, 4);
        Assert.Null(live.Fallback);
        Assert.Equal(Carriers.Select(c => "Track_00_R_" + c), live.Armature.BoneNodes.Select(b => live.Names.BoneOfJoint[b]).Where(n => n.StartsWith("Track_", StringComparison.Ordinal)));
        Assert.Equal(15, live.FrameEnd);   // no link job: the clip is not stretched to a circuit
    }

    /// <summary>Rigid links on a belt with a link pitch: one bone per link, no shuttles; the band is rebuilt from copies of one link
    /// (so a link's vertices all sit on its own bone, and the source's custom normals are gone); every link keyed as a quaternion on
    /// every frame of a clip that is a whole number of spin cycles long.</summary>
    [Fact]
    public void Rigid_links_give_one_bone_per_link_and_key_the_whole_circuit()
    {
        var m = Tracked(); Ladder(m);
        var a = TrackedArgs("treadmode=links"); var s = Stages(m, a, 4);
        Assert.Null(s.Fallback);
        var bones = s.Armature.BoneNodes.Select(b => s.Names.BoneOfJoint[b]).ToList();
        var links = bones.Where(n => n.StartsWith("Track_00_R_L", StringComparison.Ordinal)).ToList();
        Assert.NotEmpty(links);
        Assert.Equal(new[] { "Root", "Wheel_00", "Wheel_01", "Wheel_02", "Wheel_03" }.Concat(links), bones);   // no carriers, no shuttles
        Assert.True(bones.Count <= 126);
        Assert.Contains(s.Logs3, l => l.StartsWith("VEHICLE tread 'Belt' RIGID LINKS instanced: " + links.Count + " link(s) x 1 cell(s), each a copy of link ", StringComparison.Ordinal));
        // A LEAN LINK (2026-12-07): the template is cut from the band as modelled, not from the band the tread step subdivided to
        // measure it (the Mk I: 42 links of 1,728 triangles from a 312-triangle band)
        string log3 = string.Join("\n", s.Logs3);
        var sub = System.Text.RegularExpressions.Regex.Match(log3, @"VEHICLE tread 'Belt' subdivided: (\d+) -> (\d+) verts");
        var inst = System.Text.RegularExpressions.Regex.Match(log3, @"VEHICLE tread 'Belt' RIGID LINKS instanced: .*the band as modelled (\d+) -> (\d+) verts");
        Assert.True(sub.Success && inst.Success);
        Assert.Equal(sub.Groups[1].Value, inst.Groups[1].Value);
        Assert.NotEqual(sub.Groups[1].Value, sub.Groups[2].Value);   // the fixture's band IS subdivided: the check above tells the two apart
        var mesh = Mesh(s, "Mesh___track__Belt");
        Assert.Null(mesh.CustomNormal);
        Assert.All(Enumerable.Range(0, mesh.Vertices), v => Assert.Equal(new[] { 1f }, mesh.DefWeight[v]));
        // rigid: no face spans two links
        for (int f = 0; f < mesh.FaceCount; f++)
            Assert.Single(Enumerable.Range(mesh.CornerStart(f), mesh.CornerCount(f)).Select(c => mesh.DefNr[mesh.Faces[c]][0]).Distinct());
        // the clip: the spin's 15 frames times a whole number of cycles; every link keyed on every frame, location and quaternion
        Assert.True(s.FrameEnd >= 15 && s.FrameEnd % 15 == 0);
        var curves = s.Actions.Single(x => x.Name == "Spin").Slots.SelectMany(sl => sl.FCurves).ToList();
        foreach (string n in links)
        {
            var mine = curves.Where(fc => fc.Bone == n).ToList();
            Assert.Equal(new[] { "location", "location", "location", "rotation_quaternion", "rotation_quaternion", "rotation_quaternion", "rotation_quaternion" }, mine.Select(fc => fc.Prop));
            Assert.All(mine, fc => Assert.Equal(s.FrameEnd + 1, fc.Keys.Count));
            // the whole loop: a link is back where it started on the last frame
            foreach (var fc in mine.Where(c => c.Prop == "location")) Assert.Equal(fc.Keys[0].Value, fc.Keys[fc.Keys.Count - 1].Value, 4);
        }
        Assert.Contains(s.Logs4, l => l.StartsWith("VEHICLE tread 'Belt' RIGID LINKS circuit: " + links.Count + " link bones, the whole loop ", StringComparison.Ordinal));
    }

    /// <summary>The rigid links' pace (2026-12-07, a T-28 with the speed dial at its top: "the tracks even at highest speed are
    /// moving at a snail pace"): under treadpace=wheels the loop takes the whole number of spin cycles nearest to what the drive
    /// wheel's rim travels in one at the dialed Spin degrees; without the tag, and on the conveyor, the dial's pace as before.</summary>
    [Theory]
    [InlineData("-360")] [InlineData("180")] [InlineData("-45")]
    public void Rigid_links_keep_pace_with_the_drive_wheel_when_asked(string degrees)
    {
        BlenderVehicleRig.Args Deg(params string[] tags)
        {
            var argv = Enumerable.Repeat("", 76).ToList(); argv[0] = "rig"; argv[1] = "scene.glb"; argv[2] = "out.glb"; argv[7] = "15"; argv[8] = degrees; argv[17] = "0"; argv[21] = "0";
            argv[4] = "W0;W1;W2;W3"; argv[12] = "8"; argv.AddRange(tags);
            var a = BlenderVehicleRig.ParseArgs(argv); Mark(a, "tracks", "Belt"); return a;
        }
        BlenderVehicleRig.TreadJob Job(BlenderRigAnim.Stage1 st) => Assert.Single(((BlenderVehicleRig.RigState)st.VehicleState).Tracks).Job;
        var dialArgs = Deg("treadmode=links"); Assert.False(dialArgs.TreadFollowWheels);
        var m1 = Tracked(); Ladder(m1); var dial = Stages(m1, dialArgs, 4);
        var wheelArgs = Deg("treadmode=links", "treadpace=wheels"); Assert.True(wheelArgs.TreadFollowWheels);
        var m2 = Tracked(); Ladder(m2); var wheels = Stages(m2, wheelArgs, 4);
        Assert.Null(dial.Fallback); Assert.Null(wheels.Fallback);
        Assert.DoesNotContain(dial.Logs3, l => l.Contains("RIGID LINKS pace:"));

        var rig = (BlenderVehicleRig.RigState)wheels.VehicleState; var job = Job(wheels);
        Assert.Equal(0.8, rig.TreadDriveDiameter, 6);                                          // W0/W1, the belt's own wheels
        double rim = Math.PI * rig.TreadDriveDiameter * (Math.Abs(wheelArgs.Degrees) / 360.0);
        int cycles = Math.Max(1, (int)Math.Round(job.L / rim, MidpointRounding.ToEven));
        Assert.Equal(cycles, job.CircuitCycles);
        Assert.Equal(15 * cycles, wheels.FrameEnd);
        Assert.Equal(Job(dial).L, job.L);                                                       // the same belt, another pace
        Assert.True(job.CircuitCycles < Job(dial).CircuitCycles, "the dial's top is two molded links a cycle: slower than any of these rims");
        Assert.Equal(job.L / cycles, job.AdvCells * job.CellL, 9);                             // what the ground wheels roll against
        Assert.Contains(wheels.Logs3, l => l.StartsWith("VEHICLE tread 'Belt' RIGID LINKS pace: the wheels' (drive d=0.80 at ", StringComparison.Ordinal)
                                           && l.EndsWith(" per spin cycle)", StringComparison.Ordinal));
        Assert.Contains(wheels.Logs4, l => l.StartsWith("VEHICLE tread 'Belt' RIGID LINKS circuit: ", StringComparison.Ordinal)
                                           && l.Contains(" in " + 15 * cycles + " frames (") && !l.Contains(" times in "));
        // every link is back at its own place on the last frame, as at the dial's pace
        var curves = wheels.Actions.Single(x => x.Name == "Spin").Slots.SelectMany(sl => sl.FCurves).Where(fc => fc.Bone.StartsWith("Track_00_R_L", StringComparison.Ordinal) && fc.Prop == "location").ToList();
        Assert.NotEmpty(curves);
        Assert.All(curves, fc => { Assert.Equal(wheels.FrameEnd + 1, fc.Keys.Count); Assert.Equal(fc.Keys[0].Value, fc.Keys[fc.Keys.Count - 1].Value, 4); });
        // THE BELT MOVES AT THAT PACE (review, 2026-12-08: a belt that stood still, or ran two circuits, passed everything above).
        // Over one spin cycle a link on a straight run travels the advance per cycle; no link travels further.
        double Travel(BlenderRigAnim.Stage1 st, int frame)
        {
            var byBone = st.Actions.Single(x => x.Name == "Spin").Slots.SelectMany(sl => sl.FCurves)
                .Where(fc => fc.Bone.StartsWith("Track_00_R_L", StringComparison.Ordinal) && fc.Prop == "location").GroupBy(fc => fc.Bone);
            return byBone.Max(g => Math.Sqrt(g.Sum(fc => { double dv = fc.Keys[frame].Value - fc.Keys[0].Value; return dv * dv; })));
        }
        double advance = job.L / cycles;
        if (advance < 3.5)   // the fixture's straight run is 4 long: a longer step leaves it within one cycle
            Assert.InRange(Travel(wheels, 15), 0.97 * advance, 1.001 * advance);
        Assert.InRange(Travel(dial, 15), 0.9 * Job(dial).L / Job(dial).CircuitCycles, 1.001 * Job(dial).L / Job(dial).CircuitCycles);
    }

    /// <summary>The whole circuits a rigid-link belt runs over the clip (review, 2026-12-08): one when the clip is its own circuit,
    /// the number nearest the pace when something else made the clip longer (the wave rock's 120 frames over a 45-frame circuit ran
    /// the belt at 38 % of the pace), one per spin cycle at most, and never a number the two implementations could round apart.</summary>
    [Theory]
    [InlineData(9.45, 3.142, 3, 1, 3.15)]            // the clip is the circuit
    [InlineData(9.45, 3.142, 8, 3, 3.54375)]         // a wave rock of 8 spin cycles: 8 x 3.142 / 9.45 = 2.66 circuits asked, 3 run
    [InlineData(9.45, 3.142, 4, 1, 2.3625)]          // 1.33 asked
    [InlineData(6.65, 3.142, 3, 1, 2.2166666666666667)]   // a second, shorter track: 1.42 asked, one circuit (two would be 41 % fast)
    [InlineData(4.0, 3.142, 3, 2, 2.6666666666666665)]    // a track under two thirds of the other: 2.36 asked, twice round
    [InlineData(9.45, 314.159, 4, 4, 9.45)]          // 36000 degrees: one circuit per spin cycle is the ceiling
    [InlineData(9.45, 1e300, 4, 4, 9.45)]
    [InlineData(9.45, 0.0001, 4, 1, 2.3625)]
    [InlineData(9.45, double.NaN, 4, 1, 2.3625)]
    [InlineData(9.45, 3.142, 0, 1, 9.45)]            // a clip of no spin cycle counts as one
    public void A_rigid_belt_runs_the_whole_circuits_nearest_its_pace(double loop, double pace, int spinRepeats, int circuits, double advance)
    {
        var job = new BlenderVehicleRig.TreadJob { L = loop, Pace = pace };
        Assert.Equal(advance, BlenderVehicleRig.LinkAdvance(job, spinRepeats, out int c), 12);
        Assert.Equal(circuits, c);
    }

    [Theory]
    [InlineData(9.6, 6.6, 2, 1)]
    [InlineData(9.6, 8.0, 1, 1)]
    [InlineData(9.6, 3.2, 3, 3)]
    [InlineData(9.6, 20.0, 1, 1)]
    public void Wheel_pace_fits_the_closest_speed_while_the_dial_keeps_its_cycle_fit(double length, double pace,
        int wheelCycles, int dialCycles)
    {
        Assert.Equal(wheelCycles, BlenderVehicleRig.TreadCircuitCycles(length, pace, true));
        Assert.Equal(dialCycles, BlenderVehicleRig.TreadCircuitCycles(length, pace, false));
    }

    [Fact]
    public void Road_wheels_follow_the_rigid_belt_on_their_own_side()
    {
        var m = Tracked();
        Ladder(m);
        Box(m, "OppositeBelt", 0, -.3f, -1.25f, 4, .1f, .2f);
        Ladder(m, "OppositeBelt", -1f);
        Box(m, "GroundRight", 0, -.8f, 1.25f, .4f, .4f, .25f);
        Box(m, "GroundLeft", 0, -.8f, -1.25f, .4f, .4f, .25f);
        var a = Args(new[] { "treadmode=links", "treadpace=wheels" }, wheelNames: "W0;W1;W2;W3;GroundRight;GroundLeft");
        a.RoadSpeedMul = 1.1;   // Disable spoke snapping so the keyed wheel rotation exposes its exact input speed.
        Mark(a, "tracks", "Belt", "OppositeBelt");
        var stage = Stages(m, a, 4);
        Assert.Null(stage.Fallback);
        var rig = (BlenderVehicleRig.RigState)stage.VehicleState;
        int repeats = stage.FrameEnd / 15;
        var curves = stage.Actions.Single(action => action.Name == "Spin").Slots.SelectMany(slot => slot.FCurves).ToList();
        double Expected(int ci)
        {
            var belt = Assert.Single(rig.Tracks.Where(track => track.SideCls.Contains(ci))).Job;
            return BlenderVehicleRig.LinkAdvance(belt, repeats, out _) * a.RoadSpeedMul * repeats / (rig.Clusters[ci].m * 0.5);
        }
        double Actual(int ci) => Math.Abs(curves.Single(curve => curve.Bone == rig.ClusterBones[ci] &&
            curve.Prop == "rotation_euler" && curve.Index == 1).Keys.Last().Value);
        int right = rig.Clusters.FindIndex(cluster => cluster.names.Contains("GroundRight"));
        int left = rig.Clusters.FindIndex(cluster => cluster.names.Contains("GroundLeft"));
        Assert.True(right >= 0 && left >= 0);
        Assert.NotEqual(Expected(right), Expected(left), 2);
        Assert.Equal(Expected(right), Actual(right), 4);
        Assert.Equal(Expected(left), Actual(left), 4);
    }

    /// <summary>The wave rock makes the clip longer than the belt's circuit: the belt keeps the wheels' pace by running the loop
    /// more than once, and the ground wheels roll against what the belt really does.</summary>
    [Fact]
    public void Rigid_links_under_a_longer_wave_rock_keep_the_pace_by_whole_circuits()
    {
        BlenderVehicleRig.Args Rock(bool rock)
        {
            var argv = Enumerable.Repeat("", 76).ToList(); argv[0] = "rig"; argv[1] = "scene.glb"; argv[2] = "out.glb"; argv[7] = "15"; argv[8] = "-360"; argv[17] = rock ? "3" : "0"; argv[18] = "105"; argv[21] = "0";
            argv[4] = "W0;W1;W2;W3;G0"; argv.Add("treadmode=links"); argv.Add("treadpace=wheels");
            var a = BlenderVehicleRig.ParseArgs(argv); Mark(a, "tracks", "Belt"); return a;
        }
        // G0: a wheel 0.4 across standing on the model's lowest level (the hull's underside), on the side without a belt - a ground wheel
        HafModel WithGroundWheel() { var m = Tracked(); Ladder(m); Box(m, "G0", 0f, -.8f, -1.2f, .4f, .4f, .25f); return m; }
        BlenderVehicleRig.TreadJob Job(BlenderRigAnim.Stage1 st) => Assert.Single(((BlenderVehicleRig.RigState)st.VehicleState).Tracks).Job;
        var rockArgs = Rock(true); Assert.True(rockArgs.RockOn);
        var calm = Stages(WithGroundWheel(), Rock(false), 4);
        var rocked = Stages(WithGroundWheel(), rockArgs, 4);
        Assert.Null(calm.Fallback); Assert.Null(rocked.Fallback);
        int cycles = Job(calm).CircuitCycles; Assert.Equal(15 * cycles, calm.FrameEnd);
        Assert.True(rocked.FrameEnd == 105 && 105 > calm.FrameEnd, "the fixture: the rock's 105 frames are longer than the circuit's " + calm.FrameEnd);
        double asked = Job(rocked).Pace, loop = Job(rocked).L;
        int circuits = (int)Math.Round(7 * asked / loop, MidpointRounding.ToEven); Assert.True(circuits > 1);
        Assert.Contains(rocked.Logs4, l => l.StartsWith("VEHICLE tread 'Belt' RIGID LINKS circuit: ", StringComparison.Ordinal) && l.Contains(" " + circuits + " times in 105 frames ("));
        // every link back at its own place, after going round more than once
        var loc = rocked.Actions.Single(x => x.Name == "Spin").Slots.SelectMany(sl => sl.FCurves).Where(fc => fc.Bone.StartsWith("Track_00_R_L", StringComparison.Ordinal) && fc.Prop == "location").ToList();
        Assert.All(loc, fc => Assert.Equal(fc.Keys[0].Value, fc.Keys[fc.Keys.Count - 1].Value, 4));
        double perCycle = loop * circuits / 7;
        double travel = loc.GroupBy(fc => fc.Bone).Max(g => Math.Sqrt(g.Sum(fc => { double dv = fc.Keys[15].Value - fc.Keys[0].Value; return dv * dv; })));
        Assert.InRange(travel, 0.97 * perCycle, 1.001 * perCycle);
        Assert.InRange(perCycle / asked, 0.8, 1.25);   // within the fit of whole circuits, where one circuit in the rock's clip was about half of it
        // the ground wheel (G0) rolls against THAT advance, not against the circuit the
        // belt would run alone: the two differ here (seven spin cycles for two loops against four for one)
        Assert.NotEqual(Job(calm).L / cycles, perCycle, 2);
        string Roll(BlenderRigAnim.Stage1 st) => Assert.Single(st.Logs4.Where(l => l.StartsWith("VEHICLE rolling-contact speeds", StringComparison.Ordinal)));
        double Deg(BlenderRigAnim.Stage1 st) => double.Parse(System.Text.RegularExpressions.Regex.Match(Roll(st), @"Wheel_\d+=(-?[\d.]+)").Groups[1].Value, System.Globalization.CultureInfo.InvariantCulture);
        Assert.InRange(Math.Abs(Deg(rocked)), perCycle / 0.2 * (180.0 / Math.PI) - 46.0, perCycle / 0.2 * (180.0 / Math.PI) + 46.0);   // within a spoke-symmetry step of the rim's roll
        Assert.NotEqual(Deg(calm), Deg(rocked));
    }

    [Fact]
    public void The_wheels_pace_is_only_for_rigid_links_and_never_slower_than_the_dials_first_step()
    {
        // the conveyor and static tracks: the tag is inert
        Assert.False(TrackedArgs("treadpace=wheels").TreadFollowWheels);
        var stat = Args(new[] { "treadmode=links", "treadpace=wheels" }, tracksStatic: true); Assert.False(stat.TreadFollowWheels);
        var m0 = Tracked(); Ladder(m0); var conveyor = Stages(m0, TrackedArgs(), 4);
        var m1 = Tracked(); Ladder(m1); var tagged = Stages(m1, TrackedArgs("treadpace=wheels"), 4);
        Assert.Equal(conveyor.FrameEnd, tagged.FrameEnd);
        Assert.Equal(conveyor.Logs3, tagged.Logs3); Assert.Equal(conveyor.Logs4, tagged.Logs4);

        // a Spin of a hundredth of a degree: the rim travels next to nothing, the loop takes what the dial's first step takes
        BlenderVehicleRig.Args Slow(string dialStep, params string[] tags)
        {
            var argv = Enumerable.Repeat("", 76).ToList(); argv[0] = "rig"; argv[1] = "scene.glb"; argv[2] = "out.glb"; argv[7] = "15"; argv[8] = "0.01"; argv[17] = "0"; argv[21] = "0";
            argv[4] = "W0;W1;W2;W3"; argv[12] = dialStep; argv.AddRange(tags);
            var a = BlenderVehicleRig.ParseArgs(argv); Mark(a, "tracks", "Belt"); return a;
        }
        BlenderVehicleRig.TreadJob Job(BlenderRigAnim.Stage1 st) => Assert.Single(((BlenderVehicleRig.RigState)st.VehicleState).Tracks).Job;
        var m2 = Tracked(); Ladder(m2); var first = Stages(m2, Slow("1", "treadmode=links"), 3);
        var m3 = Tracked(); Ladder(m3); var crawl = Stages(m3, Slow("8", "treadmode=links", "treadpace=wheels"), 3);
        Assert.Equal(Job(first).CircuitCycles, Job(crawl).CircuitCycles);
    }

    /// <summary>The pace is taken from the tread's own carriers (review, 2026-12-08: a part marked Rotor, 2.4 across on the roof, was
    /// "the drive wheel" and the belt ran at more than twice its sprocket's rim). A larger wheel that is not this tread's front or
    /// rear wheel changes nothing.</summary>
    [Fact]
    public void The_wheels_pace_reads_the_treads_own_carriers_not_the_largest_wheel_of_the_vehicle()
    {
        BlenderRigAnim.Stage1 Run(bool big)
        {
            var m = Tracked(); Ladder(m);
            if (big) Box(m, "Big", 0f, 1.6f, -1.2f, 1.6f, 1.6f, .25f);   // on the side without a belt, twice the belt's wheels
            var a = Args(new[] { "treadmode=links", "treadpace=wheels" }, wheelNames: big ? "W0;W1;W2;W3;Big" : "W0;W1;W2;W3"); Mark(a, "tracks", "Belt");
            return Stages(m, a, 3);
        }
        BlenderVehicleRig.TreadJob Job(BlenderRigAnim.Stage1 st) => Assert.Single(((BlenderVehicleRig.RigState)st.VehicleState).Tracks).Job;
        var plain = Run(false); var with = Run(true);
        Assert.Null(plain.Fallback); Assert.Null(with.Fallback);
        Assert.Equal(1.6, ((BlenderVehicleRig.RigState)with.VehicleState).TreadDriveDiameter, 6);   // the vehicle's largest wheel IS the other one
        Assert.Contains(with.Logs3, l => l.StartsWith("VEHICLE tread 'Belt' RIGID LINKS pace: the wheels' (drive d=0.80 at ", StringComparison.Ordinal));
        Assert.Equal(Job(plain).Pace, Job(with).Pace);
        Assert.Equal(Job(plain).CircuitCycles, Job(with).CircuitCycles);
    }

    /// <summary>A road wheel that does not reach the band (review, 2026-12-08): the same loop from below. It is left out of the path
    /// like the roller; the two carriers never are.</summary>
    [Fact]
    public void A_road_wheel_short_of_the_band_is_passed_under()
    {
        BlenderRigAnim.Stage1 Run(bool wheel)
        {
            var m = Tracked(); Ladder(m);
            if (wheel) Box(m, "R0", 0f, -.05f, 1.2f, .2f, .2f, .25f);   // under the track's centre (0.05), its rim at -0.15 above the band's -0.35
            var a = Args(new[] { "treadmode=links" }, wheelNames: wheel ? "W0;W1;W2;W3;R0" : "W0;W1;W2;W3"); Mark(a, "tracks", "Belt");
            return Stages(m, a, 3);
        }
        BlenderVehicleRig.TreadJob Job(BlenderRigAnim.Stage1 st) => Assert.Single(((BlenderVehicleRig.RigState)st.VehicleState).Tracks).Job;
        var plain = Run(false); var with = Run(true);
        Assert.Null(plain.Fallback); Assert.Null(with.Fallback);
        Assert.Contains(with.Logs3, l => l == "VEHICLE tread 'Belt' road wheel at x=0.00 does not reach the belt's line between its neighbours: the path passes under it (no wrap round it)");
        Assert.DoesNotContain(with.Logs3, l => l.Contains("top roller at"));
        Assert.Equal(Job(plain).L, Job(with).L, 6);
    }

    /// <summary>A top roller the belt cannot bear on (2026-12-07, the T-28's first and last return rollers: "something weird going
    /// on at some of the wheels"). The belt path is tangent lines and arcs round the wheels in turn; a roller whose top lies under
    /// the line between its neighbours asked for a bend the other way and got all but a full turn - a loop of links round it. It is
    /// left out of the path; a roller that stands proud of that line is wrapped as before.</summary>
    [Theory]
    [InlineData(0.15f, true)]     // its top under the line between the two wheels' tops: passed over
    [InlineData(1.00f, false)]    // proud of it (the wheels' band circles reach 0.72): the belt bends over the roller
    public void A_top_roller_under_the_belts_line_is_passed_over(float height, bool under)
    {
        BlenderRigAnim.Stage1 Run(bool roller)
        {
            var m = Tracked(); Ladder(m);
            if (roller) Box(m, "R0", 0f, height, 1.2f, .2f, .2f, .25f);
            var a = Args(new[] { "treadmode=links" }, wheelNames: roller ? "W0;W1;W2;W3;R0" : "W0;W1;W2;W3"); Mark(a, "tracks", "Belt");
            return Stages(m, a, 3);
        }
        BlenderVehicleRig.TreadJob Job(BlenderRigAnim.Stage1 st) => Assert.Single(((BlenderVehicleRig.RigState)st.VehicleState).Tracks).Job;
        var plain = Run(false); var with = Run(true);
        Assert.Null(plain.Fallback); Assert.Null(with.Fallback);
        Assert.DoesNotContain(plain.Logs3, l => l.Contains("top roller at"));
        if (under)
        {
            Assert.Contains(with.Logs3, l => l == "VEHICLE tread 'Belt' top roller at x=0.00 lies under the belt's line between its neighbours: the path passes over it (no wrap round it)");
            Assert.Equal(Job(plain).L, Job(with).L, 6);          // the belt of the model without the roller: no loop round it
        }
        else
        {
            Assert.DoesNotContain(with.Logs3, l => l.Contains("top roller at"));
            // (the finished path is pulled onto the band's own centre line, and this band has no vertices up there: its length says
            // only that no loop was made - a loop adds a full turn of the roller's circle)
            Assert.InRange(Job(with).L, Job(plain).L - 0.05, Job(plain).L + 0.5);
        }
    }

    [Fact]
    public void The_rigid_template_levels_its_ends_and_keeps_a_face_that_crosses_the_entire_cell()
    {
        // A 6 by 2 rectangular path. The source faces lie on the bottom straight, sloping relative to it.
        var distances = Enumerable.Range(0, 513).Select(i => i / 32.0).ToArray();
        var path = distances.Take(512).Select(s => s < 6 ? new[] { (float)s, 0f, 0f }
            : s < 8 ? new[] { 6f, 0f, (float)(s - 6) }
            : s < 14 ? new[] { (float)(14 - s), 0f, 2f }
            : new[] { 0f, 0f, (float)(16 - s) }).ToArray();
        var corners = new[] { (1.75f, 0f), (2.25f, .4f), (2.75f, 0f), (2.4f, 0f), (2.8f, .4f), (3.35f, 0f),
            (1.1f, .6f), (1.1f, 1f), (3.2f, .8f) };
        var source = new BlenderRigAnim.MeshData
        {
            Vertices = corners.Length,
            Positions = corners.SelectMany(p => new[] { p.Item1, p.Item2, .2f + .2f * (p.Item1 - 2.5f) }).ToArray(),
            Faces = Enumerable.Range(0, corners.Length).ToArray(),
            Edges = new[] { 0, 1, 1, 2, 2, 0, 3, 4, 4, 5, 5, 3, 6, 7, 7, 8, 8, 6 },
            FaceMaterial = new[] { 0, 0, 1 },
        };
        var mesh = BlenderVehicleRig.TreadInstanceLinks(new BlenderRigAnim.SceneObject { Name = "Belt" }, source, source,
            new List<string>(), path, distances, 16, 16, 16, 1, 1, 0, out var cells, null);
        var inCell = Enumerable.Range(0, cells.Length).Where(v => cells[v] == 2).ToArray();
        Assert.All(inCell, v => Assert.Equal(.2f, mesh.Positions[3 * v + 2], 5));
        Assert.Equal(2f, inCell.Min(v => mesh.Positions[3 * v]), 5);
        Assert.Equal(3f, inCell.Max(v => mesh.Positions[3 * v]), 5);
        // The extra face has a centre in cell 1 and all three vertices lie outside cell 2.
        Assert.Equal(16, mesh.FaceMaterial.Count(m => m == 1));
    }

    [Fact]
    public void Rigid_subcells_keep_both_arms_of_a_concave_face_crossing_their_boundary()
    {
        var distances = Enumerable.Range(0, 513).Select(i => i / 32.0).ToArray();
        var path = distances.Take(512).Select(s => s < 6 ? new[] { (float)s, 0f, 0f }
            : s < 8 ? new[] { 6f, 0f, (float)(s - 6) }
            : s < 14 ? new[] { (float)(14 - s), 0f, 2f }
            : new[] { 0f, 0f, (float)(16 - s) }).ToArray();
        // The C-shaped polygon crosses the X=3 cutting plane four times. Beyond it, the two arms are separate.
        var polygon = new[] { (1.5f, 0f), (3.5f, 0f), (3.5f, .4f), (1.8f, .4f),
                              (1.8f, .6f), (3.5f, .6f), (3.5f, 1f), (1.5f, 1f) };
        var source = new BlenderRigAnim.MeshData
        {
            Vertices = polygon.Length,
            Positions = polygon.SelectMany(p => new[] { p.Item1, p.Item2, .15f }).ToArray(),
            Faces = Enumerable.Range(0, polygon.Length).ToArray(),
            PolyStart = new[] { 0, polygon.Length },
            Edges = Enumerable.Range(0, polygon.Length).SelectMany(v => new[] { v, (v + 1) % polygon.Length }).ToArray(),
            FaceMaterial = new[] { 1 },
        };
        var mesh = BlenderVehicleRig.TreadInstanceLinks(new BlenderRigAnim.SceneObject { Name = "Belt" }, source, source,
            new List<string>(), path, distances, 16, 16, 8, 2, 1, 0, out var cells, null);
        Assert.NotNull(mesh);
        Assert.Equal(16, cells.Distinct().Count());
        var areas = new double[16];
        for (int f = 0; f < mesh.FaceCount; f++)
        {
            int start = mesh.CornerStart(f), count = mesh.CornerCount(f);
            int cell = cells[mesh.Faces[start]];
            double twiceArea = 0;
            for (int k = 0; k < count; k++)
            {
                int a = mesh.Faces[start + k], b = mesh.Faces[start + (k + 1) % count];
                Assert.Equal(cell, cells[a]);
                twiceArea += mesh.Positions[3 * a] * mesh.Positions[3 * b + 1] - mesh.Positions[3 * b] * mesh.Positions[3 * a + 1];
            }
            areas[cell] += Math.Abs(twiceArea) * .5;
        }
        Assert.Equal(.8, areas[2], 5);
        Assert.Equal(.4, areas[3], 5);
    }

    // THE CATERPILLAR DIAL ON RIGID LINKS (2026-12-24, user: "could you make the catapilar a reducable group"): the template link
    // is cut before it is copied. What must hold whatever the collapse chooses: every link is still a copy of ONE link, a copy
    // still spans its cell from end to end (the band stays closed), nothing of the band's surface is lost on a flat band, and a
    // dial the script reads as off (0.5 or less) changes nothing.
    [Fact]
    public void The_caterpillar_dial_cuts_the_template_link_and_every_copy_still_spans_its_cell()
    {
        var distances = Enumerable.Range(0, 513).Select(i => i / 32.0).ToArray();
        var path = distances.Take(512).Select(s => s < 6 ? new[] { (float)s, 0f, 0f }
            : s < 8 ? new[] { 6f, 0f, (float)(s - 6) }
            : s < 14 ? new[] { (float)(14 - s), 0f, 2f }
            : new[] { 0f, 0f, (float)(16 - s) }).ToArray();
        // a flat strip on the bottom straight, x 0.5 .. 5.5 in steps of an eighth, one unit wide in five rows, 0.15 above the path
        const int nx = 41, ny = 5;
        var pos = new List<float>(); var faces = new List<int>(); var edges = new List<int>(); var seen = new HashSet<(int, int)>();
        for (int i = 0; i < nx; i++) for (int j = 0; j < ny; j++) pos.AddRange(new[] { .5f + i * .125f, j * .25f, .15f });
        void Tri(int a, int b, int c)
        {
            faces.AddRange(new[] { a, b, c });
            foreach (var (u, v) in new[] { (a, b), (b, c), (c, a) }) if (seen.Add((Math.Min(u, v), Math.Max(u, v)))) { edges.Add(u); edges.Add(v); }
        }
        for (int i = 0; i + 1 < nx; i++) for (int j = 0; j + 1 < ny; j++)
        {
            int a = i * ny + j, b = (i + 1) * ny + j, c = (i + 1) * ny + j + 1, d = i * ny + j + 1;
            Tri(a, b, c); Tri(a, c, d);
        }
        BlenderRigAnim.MeshData Source() => new BlenderRigAnim.MeshData
        {
            Vertices = nx * ny, Positions = pos.ToArray(), Faces = faces.ToArray(), Edges = edges.ToArray(),
            FaceMaterial = new int[faces.Count / 3], FaceSharp = new bool[faces.Count / 3],
        };
        (BlenderRigAnim.MeshData mesh, int[] cells, List<string> log) Run(double dial)
        {
            var log = new List<string>();
            var m = BlenderVehicleRig.TreadInstanceLinks(new BlenderRigAnim.SceneObject { Name = "Belt" }, Source(), Source(), log, path, distances, 16, 16, 16, 1, 1, 0, out var cells, null, dial);
            return (m, cells, log);
        }
        double Area(BlenderRigAnim.MeshData m, int[] cells, int cell)
        {
            double total = 0;
            for (int f = 0; f < m.FaceCount; f++)
            {
                int c0 = m.CornerStart(f), n = m.CornerCount(f);
                if (cells[m.Faces[c0]] != cell) continue;
                for (int k = 1; k + 1 < n; k++)   // a fan: the faces here are convex
                {
                    int a = 3 * m.Faces[c0], b = 3 * m.Faces[c0 + k], c = 3 * m.Faces[c0 + k + 1];
                    double ux = m.Positions[b] - m.Positions[a], uy = m.Positions[b + 1] - m.Positions[a + 1], uz = m.Positions[b + 2] - m.Positions[a + 2];
                    double vx = m.Positions[c] - m.Positions[a], vy = m.Positions[c + 1] - m.Positions[a + 1], vz = m.Positions[c + 2] - m.Positions[a + 2];
                    double x = uy * vz - uz * vy, y = uz * vx - ux * vz, z = ux * vy - uy * vx;
                    total += .5 * Math.Sqrt(x * x + y * y + z * z);
                }
            }
            return total;
        }
        var plain = Run(0.0); var off = Run(0.5); var cut = Run(60.0);
        Assert.NotNull(plain.mesh); Assert.NotNull(cut.mesh);
        // 0.5 or less is the dial off, as every tier reads it: the same mesh, and no CATERPILLAR line
        Assert.Equal(plain.mesh.Positions, off.mesh.Positions); Assert.Equal(plain.mesh.Faces, off.mesh.Faces); Assert.Equal(plain.cells, off.cells);
        Assert.DoesNotContain(off.log, l => l.StartsWith("VEHICLE CATERPILLAR"));
        // the dial at 60: the link's line, with the tier's own arithmetic - 45 welded vertices, target max(8, int(45 * 0.4)) = 18
        string line = Assert.Single(cut.log, l => l.StartsWith("VEHICLE CATERPILLAR 'Belt' link cell "));
        Assert.EndsWith(" verts (welded from 45 raw; dial 60% = target 18)", line);
        Assert.Contains(": 45 -> ", line);
        Assert.Null(cut.mesh.PolyStart);   // triangles only
        Assert.Equal(16, cut.cells.Distinct().Count());
        var perCell = Enumerable.Range(0, 16).Select(c => cut.cells.Count(x => x == c)).ToArray();
        Assert.All(perCell, n => Assert.Equal(perCell[0], n));                         // every link a copy of ONE link
        Assert.True(perCell[0] < 45 && perCell[0] >= 8, "a link of " + perCell[0] + " vertices");
        Assert.True(cut.mesh.Vertices < plain.mesh.Vertices && cut.mesh.FaceCount < plain.mesh.FaceCount);
        for (int f = 0; f < cut.mesh.FaceCount; f++)                                   // no face joins two links
            Assert.Equal(1, Enumerable.Range(0, 3).Select(k => cut.cells[cut.mesh.Faces[3 * f + k]]).Distinct().Count());
        // a copy spans its cell from end to end, at the band's height, and keeps the whole surface of a flat band (1 x 1)
        var inCell = Enumerable.Range(0, cut.cells.Length).Where(v => cut.cells[v] == 2).ToArray();
        Assert.Equal(2f, inCell.Min(v => cut.mesh.Positions[3 * v]), 5);
        Assert.Equal(3f, inCell.Max(v => cut.mesh.Positions[3 * v]), 5);
        Assert.All(inCell, v => Assert.Equal(.15f, cut.mesh.Positions[3 * v + 2], 5));
        for (int c = 0; c < 16; c++) Assert.Equal(1.0, Area(cut.mesh, cut.cells, c), 4);
        for (int c = 0; c < 16; c++) Assert.Equal(1.0, Area(plain.mesh, plain.cells, c), 4);   // the control: the undialled link covers the same
    }

    // WHAT A TEXTURED LINK CARRIES (the review, 2026-12-24: every test and fixture above is a bare mesh, so the copies' UVs, colours
    // and materials were held by nothing in the repository). A flat strip whose UV is its own (x, y), in two materials, with a
    // corner colour layer and a point colour layer of one colour each. A collapse in a plane blends a linear UV exactly, so in
    // every copy on the bottom run a corner's UV is still the template link's (x, y) at that corner; a copy whose layers were
    // written at the wrong place holds zeros or its neighbour's values.
    [Fact]
    public void A_cut_links_copies_carry_its_uvs_colours_and_materials()
    {
        var distances = Enumerable.Range(0, 513).Select(i => i / 32.0).ToArray();
        var path = distances.Take(512).Select(s => s < 6 ? new[] { (float)s, 0f, 0f }
            : s < 8 ? new[] { 6f, 0f, (float)(s - 6) }
            : s < 14 ? new[] { (float)(14 - s), 0f, 2f }
            : new[] { 0f, 0f, (float)(16 - s) }).ToArray();
        const int nx = 41, ny = 5;
        var pos = new List<float>(); var faces = new List<int>(); var edges = new List<int>(); var seen = new HashSet<(int, int)>(); var mats = new List<int>();
        for (int i = 0; i < nx; i++) for (int j = 0; j < ny; j++) pos.AddRange(new[] { .5f + i * .125f, j * .25f, .15f });
        void Tri(int a, int b, int c, int mat)
        {
            faces.AddRange(new[] { a, b, c }); mats.Add(mat);
            foreach (var (u, v) in new[] { (a, b), (b, c), (c, a) }) if (seen.Add((Math.Min(u, v), Math.Max(u, v)))) { edges.Add(u); edges.Add(v); }
        }
        for (int i = 0; i + 1 < nx; i++) for (int j = 0; j + 1 < ny; j++)
        {
            int a = i * ny + j, b = (i + 1) * ny + j, c = (i + 1) * ny + j + 1, d = i * ny + j + 1;
            Tri(a, b, c, j < 2 ? 0 : 1); Tri(a, c, d, j < 2 ? 0 : 1);
        }
        BlenderRigAnim.MeshData Source()
        {
            var uv = new float[2 * faces.Count]; var corner = new byte[4 * faces.Count]; var point = new byte[4 * nx * ny];
            for (int c = 0; c < faces.Count; c++)
            {
                uv[2 * c] = pos[3 * faces[c]]; uv[2 * c + 1] = pos[3 * faces[c] + 1];
                corner[4 * c] = 10; corner[4 * c + 1] = 20; corner[4 * c + 2] = 30; corner[4 * c + 3] = 255;
            }
            for (int v = 0; v < nx * ny; v++) { point[4 * v] = 40; point[4 * v + 1] = 50; point[4 * v + 2] = 60; point[4 * v + 3] = 255; }
            var d = new BlenderRigAnim.MeshData
            {
                Vertices = nx * ny, Positions = pos.ToArray(), Faces = faces.ToArray(), Edges = edges.ToArray(),
                FaceMaterial = mats.ToArray(), FaceSharp = new bool[faces.Count / 3], Uv = uv, ActiveColor = 0,
            };
            d.UvAll.Add(uv); d.Materials.Add("Paint"); d.Materials.Add("Rubber");
            d.Colors.Add(("Corner", false, corner)); d.Colors.Add(("Point", true, point));
            return d;
        }
        var log = new List<string>();
        var mesh = BlenderVehicleRig.TreadInstanceLinks(new BlenderRigAnim.SceneObject { Name = "Belt" }, Source(), Source(), log, path, distances, 16, 16, 16, 1, 1, 0, out var cells, null, 60.0);
        Assert.NotNull(mesh);
        string line = Assert.Single(log, l => l.StartsWith("VEHICLE CATERPILLAR 'Belt' link cell "));
        int template = int.Parse(line.Substring("VEHICLE CATERPILLAR 'Belt' link cell ".Length).Split(':')[0]);
        Assert.InRange(template, 1, 4);   // a whole link of the bottom run, where a cell's place is its number along x
        Assert.Null(mesh.PolyStart);
        Assert.Equal(new[] { "Paint", "Rubber" }, mesh.Materials);
        Assert.Single(mesh.UvAll); Assert.Equal(3 * mesh.FaceCount * 2, mesh.UvAll[0].Length);
        Assert.Equal(2, mesh.Colors.Count);
        Assert.Equal(("Corner", false, 4 * 3 * mesh.FaceCount), (mesh.Colors[0].name, mesh.Colors[0].point, mesh.Colors[0].bytes.Length));
        Assert.Equal(("Point", true, 4 * mesh.Vertices), (mesh.Colors[1].name, mesh.Colors[1].point, mesh.Colors[1].bytes.Length));
        for (int c = 0; c < 3 * mesh.FaceCount; c++) Assert.Equal((10, 20, 30, 255), (mesh.Colors[0].bytes[4 * c], mesh.Colors[0].bytes[4 * c + 1], mesh.Colors[0].bytes[4 * c + 2], mesh.Colors[0].bytes[4 * c + 3]));
        for (int v = 0; v < mesh.Vertices; v++) Assert.Equal((40, 50, 60, 255), (mesh.Colors[1].bytes[4 * v], mesh.Colors[1].bytes[4 * v + 1], mesh.Colors[1].bytes[4 * v + 2], mesh.Colors[1].bytes[4 * v + 3]));
        // the bottom run's copies (cells 0 .. 5 lie along x, cell c from c to c + 1): each corner's UV is the template link's (x, y) there
        int checkedCorners = 0;
        for (int f = 0; f < mesh.FaceCount; f++)
        {
            int cell = cells[mesh.Faces[3 * f]];
            if (cell > 5) continue;
            for (int k = 0; k < 3; k++)
            {
                int c = 3 * f + k, v = mesh.Faces[c];
                Assert.Equal(mesh.Positions[3 * v] - cell + template, mesh.UvAll[0][2 * c], 4);
                Assert.Equal(mesh.Positions[3 * v + 1], mesh.UvAll[0][2 * c + 1], 4);
                checkedCorners++;
            }
        }
        Assert.True(checkedCorners >= 6 * 3 * 8, checkedCorners + " corners checked");
        // every copy holds the same faces of each material, and both materials are there
        var perCell = Enumerable.Range(0, 16).Select(c => Enumerable.Range(0, mesh.FaceCount).Where(f => cells[mesh.Faces[3 * f]] == c).Select(f => mesh.FaceMaterial[f]).ToArray()).ToArray();
        Assert.All(perCell, m => Assert.Equal(perCell[0], m));
        Assert.Contains(0, perCell[0]); Assert.Contains(1, perCell[0]);
    }

    // A link with relief: the collapse places a merged vertex where its planes meet, and on a ribbed link that point can lie a
    // little PAST the cell's end (measured without the clamp, on this strip: 2 - 0.00097 .. 3 + 0.00057 at 95, 3 + 0.00017 at 50).
    // A copy that reaches past its end overlaps its neighbour, so every copy is held to its cell. And the tier's floor: a link is
    // never cut below 8 vertices, whatever the dial asks.
    [Theory]
    [InlineData(50.0, 31)] [InlineData(95.0, 8)]   // a link of 62 welded vertices: int(62 * 0.5) = 31; int(62 * 0.05) = 3, under the floor
    public void A_collapsed_link_never_reaches_past_its_cell_and_keeps_the_tiers_floor(double dial, int target)
    {
        var distances = Enumerable.Range(0, 513).Select(i => i / 32.0).ToArray();
        var path = distances.Take(512).Select(s => s < 6 ? new[] { (float)s, 0f, 0f }
            : s < 8 ? new[] { 6f, 0f, (float)(s - 6) }
            : s < 14 ? new[] { (float)(14 - s), 0f, 2f }
            : new[] { 0f, 0f, (float)(16 - s) }).ToArray();
        // the strip of the test above, its stations nudged along the band and a rib rising between every two whole units
        const int nx = 41, ny = 5;
        var pos = new List<float>(); var faces = new List<int>(); var edges = new List<int>(); var seen = new HashSet<(int, int)>();
        for (int i = 0; i < nx; i++) for (int j = 0; j < ny; j++)
        {
            float x = .5f + i * .125f + .03f * (float)Math.Sin(7 * i + j);
            pos.AddRange(new[] { x, j * .25f, .15f + .1f * (float)Math.Abs(Math.Sin(Math.PI * x)) });
        }
        void Tri(int a, int b, int c)
        {
            faces.AddRange(new[] { a, b, c });
            foreach (var (u, v) in new[] { (a, b), (b, c), (c, a) }) if (seen.Add((Math.Min(u, v), Math.Max(u, v)))) { edges.Add(u); edges.Add(v); }
        }
        for (int i = 0; i + 1 < nx; i++) for (int j = 0; j + 1 < ny; j++)
        {
            int a = i * ny + j, b = (i + 1) * ny + j, c = (i + 1) * ny + j + 1, d = i * ny + j + 1;
            Tri(a, b, c); Tri(a, c, d);
        }
        BlenderRigAnim.MeshData Source() => new BlenderRigAnim.MeshData
        {
            Vertices = nx * ny, Positions = pos.ToArray(), Faces = faces.ToArray(), Edges = edges.ToArray(),
            FaceMaterial = new int[faces.Count / 3], FaceSharp = new bool[faces.Count / 3],
        };
        var log = new List<string>();
        var mesh = BlenderVehicleRig.TreadInstanceLinks(new BlenderRigAnim.SceneObject { Name = "Belt" }, Source(), Source(), log, path, distances, 16, 16, 16, 1, 1, 0, out var cells, null, dial);
        Assert.NotNull(mesh);
        string line = Assert.Single(log, l => l.StartsWith("VEHICLE CATERPILLAR 'Belt' link cell "));
        Assert.EndsWith(" raw; dial " + dial.ToString("0", System.Globalization.CultureInfo.InvariantCulture) + "% = target " + target + ")", line);
        var inCell = Enumerable.Range(0, cells.Length).Where(v => cells[v] == 2).ToArray();
        Assert.InRange(inCell.Min(v => mesh.Positions[3 * v]), 2f - 1e-5f, 2f + 1e-5f);
        Assert.InRange(inCell.Max(v => mesh.Positions[3 * v]), 3f - 1e-5f, 3f + 1e-5f);
    }

    // The dial through the stages: it reaches what it says and nothing else. The conveyor's tread is the tread without the dial
    // (the script says so in its log); rigid links keep their whole job - the loop, the cells, the pace: the dial changes a link,
    // never the motion -; static tracks are cut by the CATERPILLAR tier in stage 2, a live tread never is.
    [Fact]
    public void The_caterpillar_dial_is_a_tier_for_static_tracks_cuts_the_link_of_rigid_links_and_leaves_the_conveyor()
    {
        BlenderRigAnim.Stage1 Run(string[] tags, bool still = false, bool ladder = true)
        {
            var m = Tracked(); if (ladder) Ladder(m);
            // the belt named at argv[10], as the Lab sends it: the argument-time lines are written while the arguments are read
            var argv = Enumerable.Repeat("", 76).ToList(); argv[0] = "rig"; argv[1] = "scene.glb"; argv[2] = "out.glb"; argv[7] = "15"; argv[8] = "-360"; argv[17] = "0"; argv[21] = "0";
            argv[4] = "W0;W1;W2;W3"; argv[10] = "Belt";
            if (still) argv[16] = "1";
            if (tags != null) argv.AddRange(tags);
            var a = BlenderVehicleRig.ParseArgs(argv);
            return Stages(m, a, still ? 2 : 3);   // static tracks: the tier is stage 2, and stage 3 joins the belt into the hull's mesh
        }
        BlenderVehicleRig.TreadJob Job(BlenderRigAnim.Stage1 st) => Assert.Single(((BlenderVehicleRig.RigState)st.VehicleState).Tracks).Job;
        // the tread's object after stage 3 is Mesh___track__Belt; a static belt at stage 2 is still Belt
        bool Cat(string l) => l.StartsWith("VEHICLE CATERPILLAR", StringComparison.Ordinal);

        var conveyor = Run(null); var conveyorDial = Run(new[] { "caterpillarreduce=60" });
        Assert.Null(conveyor.Fallback); Assert.Null(conveyorDial.Fallback);
        Assert.Equal(Mesh(conveyor, "Mesh___track__Belt").Positions, Mesh(conveyorDial, "Mesh___track__Belt").Positions);
        Assert.Equal(Mesh(conveyor, "Mesh___track__Belt").Faces, Mesh(conveyorDial, "Mesh___track__Belt").Faces);
        Assert.Single(conveyorDial.Logs, l => l.StartsWith("VEHICLE CATERPILLAR: the reduce dial (60%) is not applied to a conveyor tread", StringComparison.Ordinal));
        Assert.DoesNotContain(conveyorDial.Logs2, Cat); Assert.DoesNotContain(conveyorDial.Logs3, Cat);
        Assert.DoesNotContain(conveyor.Logs, Cat);

        var links = Run(new[] { "treadmode=links" }); var linksDial = Run(new[] { "treadmode=links", "caterpillarreduce=60" });
        Assert.Null(links.Fallback); Assert.Null(linksDial.Fallback);
        Assert.Contains(linksDial.Logs3, l => l.StartsWith("VEHICLE CATERPILLAR 'Belt' link cell ", StringComparison.Ordinal));
        Assert.DoesNotContain(linksDial.Logs, Cat); Assert.DoesNotContain(linksDial.Logs2, Cat);   // no note, no tier: the tread step has it
        Assert.DoesNotContain(links.Logs3, Cat);
        Assert.Equal(Job(links).NC, Job(linksDial).NC); Assert.Equal(Job(links).L, Job(linksDial).L); Assert.Equal(Job(links).CellL, Job(linksDial).CellL);
        Assert.Equal(Job(links).Cells, Job(linksDial).Cells); Assert.Equal(Job(links).Pace, Job(linksDial).Pace); Assert.Equal(Job(links).CircuitCycles, Job(linksDial).CircuitCycles);
        Assert.Equal(Job(links).SRest, Job(linksDial).SRest);

        // rigid links asked of a belt without a link pitch (the 8-vertex box): no link to cut, the band stays on its carriers - said
        var plainBox = Run(new[] { "treadmode=links" }, ladder: false); var boxDial = Run(new[] { "treadmode=links", "caterpillarreduce=60" }, ladder: false);
        Assert.Single(boxDial.Logs3, l => l == "VEHICLE CATERPILLAR 'Belt': the reduce dial (60%) is not applied - this tread has no measurable link pitch, so it is not rebuilt from one link and keeps its band on the carriers");
        Assert.DoesNotContain(plainBox.Logs3, Cat);
        Assert.Equal(Mesh(plainBox, "Mesh___track__Belt").Positions, Mesh(boxDial, "Mesh___track__Belt").Positions);

        var still = Run(null, still: true); var stillDial = Run(new[] { "caterpillarreduce=60" }, still: true);
        Assert.DoesNotContain(still.Logs2, Cat);
        Assert.Contains(stillDial.Logs2, l => l.StartsWith("VEHICLE CATERPILLAR 'Belt': ", StringComparison.Ordinal) && l.Contains("dial 60% = target "));
        Assert.Contains(stillDial.Logs2, l => l.StartsWith("VEHICLE CATERPILLAR: 1 part(s) reduced, ", StringComparison.Ordinal));
        Assert.DoesNotContain(stillDial.Logs, Cat);   // static tracks: no conveyor note
        Assert.True(Mesh(stillDial, "Belt").Vertices < Mesh(still, "Belt").Vertices, Mesh(stillDial, "Belt").Vertices + " of " + Mesh(still, "Belt").Vertices);
    }

    [Theory]
    [InlineData(false)] [InlineData(true)]
    public void Rigid_link_skinning_can_stop_after_subdivision_before_instancing_finishes(bool cancel)
    {
        var m = Tracked(); Ladder(m); var a = TrackedArgs("treadmode=links");
        var s = Stages(m, a, 2);
        Action run = () => BlenderVehicleRig.RunStage3(s, a, () => {
            if (!s.Notes.Contains("a tread subdivided for its wrap arcs")) return;
            if (cancel) throw new OperationCanceledException();
            throw new TimeoutException("deadline");
        });
        if (cancel) Assert.Throws<OperationCanceledException>(run); else Assert.Throws<TimeoutException>(run);
        Assert.DoesNotContain("rigid links: the band rebuilt from copies of one link", s.Notes);
        Assert.Null(s.Dies); Assert.Null(s.Fallback);
    }

    [Theory]
    [InlineData(false)] [InlineData(true)]
    public void Generate_interrupted_inside_tread_skinning_keeps_the_previous_output(bool cancel)
    {
        string dir = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "rigid-cancel-" + Guid.NewGuid().ToString("N"));
        System.IO.Directory.CreateDirectory(dir);
        try
        {
            string source = System.IO.Path.Combine(dir, "source.glb"), output = System.IO.Path.Combine(dir, "out.glb");
            var m = Tracked(); Ladder(m);
            foreach (var primitive in m.Meshes.SelectMany(me => me.Primitives)) primitive.VertexCount = primitive.Positions.Length / 3;
            GlbWriter.Write(m, source);
            var argv = Enumerable.Repeat("", 76).ToList();
            argv[0] = "rig"; argv[1] = source; argv[2] = output; argv[4] = "W0;W1;W2;W3";
            argv[7] = "15"; argv[8] = "-360"; argv[10] = "Belt"; argv[17] = "0"; argv[21] = "0"; argv.Add("treadmode=links");
            System.IO.File.WriteAllText(output, "previous rig"); int ticks = 0;
            // Four wrapper polls precede skinning; the next must occur within that stage,
            // before the stage completes and its timing/log lines are appended.
            Action checkpoint = () => {
                if (++ticks != 5) return;
                if (cancel) throw new OperationCanceledException();
                throw new TimeoutException("deadline");
            };
            if (cancel) Assert.Throws<OperationCanceledException>(() => BlenderVehicleRigInProcess.Run(argv, checkpoint));
            else
            {
                var result = BlenderVehicleRigInProcess.Run(argv, checkpoint);
                Assert.False(result.Written); Assert.Null(result.UseBlender); Assert.Contains("deadline", result.Error);
                Assert.DoesNotContain(result.Log, l => l.StartsWith("VEHICLE timing: rig + skin + join", StringComparison.Ordinal));
                Assert.DoesNotContain(result.Log, l => l.StartsWith("VEHICLE RIG DONE:", StringComparison.Ordinal));
            }
            Assert.Equal(5, ticks); Assert.Equal("previous rig", System.IO.File.ReadAllText(output));
            Assert.Empty(System.IO.Directory.GetFiles(dir, "*.tmp"));
        }
        finally { System.IO.Directory.Delete(dir, true); }
    }

    [Theory]
    [InlineData(false)] [InlineData(true)]
    public void Rigid_link_animation_can_stop_during_the_circuit(bool cancel)
    {
        var m = Tracked(); Ladder(m); var a = TrackedArgs("treadmode=links");
        var s = Stages(m, a, 3);
        Action run = () => BlenderVehicleRig.RunStage4(s, a, () => {
            if (s.FrameCurrent != 2) return;
            if (cancel) throw new OperationCanceledException();
            throw new TimeoutException("deadline");
        });
        if (cancel) Assert.Throws<OperationCanceledException>(run); else Assert.Throws<TimeoutException>(run);
        Assert.Equal(2, s.FrameCurrent); Assert.True(s.FrameCurrent < s.FrameEnd);
        Assert.DoesNotContain(s.Logs4, l => l.Contains("RIGID LINKS circuit:"));
        Assert.Null(s.Dies); Assert.Null(s.Fallback);
    }

    /// <summary>The script's own error: with fewer than four bones left for a track's links it prints a VEHICLE ERROR and dies. 122
    /// wheels far apart leave (126 - (1 root + 122 wheels + 9 carriers) + 9) // 1 = 3.</summary>
    [Fact]
    public void Rigid_links_without_four_bones_to_spare_die_as_the_script_does()
    {
        var m = Tracked(); Ladder(m);
        var extra = new List<string>();
        for (int i = 0; i < 118; i++) { string n = "X" + i; Box(m, n, 10f + 3f * i, 0, 1.2f, .5f, .5f, .25f); extra.Add(n); }
        var a = Args(new[] { "treadmode=links" }); Mark(a, "wheels", new[] { "W0", "W1", "W2", "W3" }.Concat(extra).ToArray()); Mark(a, "tracks", "Belt");
        var s = BlenderVehicleRig.RunStage1(m, a); BlenderVehicleRig.RunStage2(s, a); BlenderVehicleRig.RunStage3(s, a);
        Assert.Null(s.Fallback);
        const string err = "rigid links need at least 4 bones per track; the 126-bone budget leaves 3. Mark fewer separate animated parts.";
        Assert.Equal("RuntimeError: " + err, s.Dies);
        Assert.Equal("VEHICLE ERROR: " + err, s.Logs3.Last());
    }

    [Fact]
    public void A_tread_without_wheels_declines_before_subdivision()
    {
        var a = Args(); Mark(a, "tracks", "Belt");
        var s = Stages(Tracked(), a, 3);
        Assert.Equal("stage 3: the tread without a sprocket or an idler cluster (d6: the script's own ValueError) is not modelled yet", s.Fallback);
        Assert.DoesNotContain(s.Logs3, l => l.StartsWith("VEHICLE tread 'Belt' subdivided:", StringComparison.Ordinal));
    }

    [Theory]
    [InlineData("flip")]
    [InlineData("rudders")]
    public void Triangle_finishing_beside_a_polygon_tread_stays_supported(string role)
    {
        var a = TrackedArgs(); Mark(a, role, "Hull");
        var s = Stages(Tracked(), a, 4);
        Assert.Contains(s.Objects, o => o.Mesh?.PolyStart != null);
        var x = BlenderVehicleRig.RunStage5(s, a);
        Assert.Null(s.Fallback); Assert.NotNull(x); Assert.Null(x.Fallback);
        Assert.Contains(s.Logs5, l => l.StartsWith(role == "flip" ? "VEHICLE FLIP applied:" : "VEHICLE double-sided 'Mesh___rud__Hull':", StringComparison.Ordinal));
    }

    /// <summary>A belt whose bottom run repeats every 0.1 along x has a link pitch: the tread is cut into cells along its path, the
    /// cells on the wraps get a bone each and the straight runs a shuttle bone; the nine carriers are gone.</summary>
    [Fact]
    public void A_tread_with_a_link_pitch_gets_link_and_shuttle_bones_keyed_every_frame()
    {
        var m = Tracked(); Ladder(m);
        var a = TrackedArgs(); var s = Stages(m, a, 4);
        Assert.Null(s.Fallback);
        // the measurement itself: 0.1 is the largest strong period, so the physical link; the pitch is the smallest strong one
        string line = Assert.Single(s.Logs3.Where(l => l.StartsWith("VEHICLE tread 'Belt' link pitch: ", StringComparison.Ordinal)));
        Assert.Contains("physical link 0.100 (from", line);
        var bones = s.Armature.BoneNodes.Select(b => s.Names.BoneOfJoint[b]).ToList();
        Assert.DoesNotContain(bones, n => Carriers.Any(c => n == "Track_00_R_" + c));
        var links = bones.Where(n => n.StartsWith("Track_00_R_L", StringComparison.Ordinal)).ToList(); var shuttles = bones.Where(n => n.StartsWith("Track_00_R_S", StringComparison.Ordinal)).ToList();
        Assert.NotEmpty(links);
        Assert.Equal(new[] { "Root", "Wheel_00", "Wheel_01", "Wheel_02", "Wheel_03" }.Concat(links).Concat(shuttles), bones);   // the new bones after every other, links before shuttles
        Assert.Contains(s.Logs3, l => l == "VEHICLE armature: " + bones.Count + " bones total (budget 126: bone indices break past 127)");
        // every vertex whole on one bone of the rig; no bone without a vertex (a bone without weights is dropped in the game's bake)
        var mesh = Mesh(s, "Mesh___track__Belt");
        Assert.All(Enumerable.Range(0, mesh.Vertices), v => Assert.Equal(new[] { 1f }, mesh.DefWeight[v]));
        Assert.Equal(links.Concat(shuttles).OrderBy(n => n, StringComparer.Ordinal), mesh.Groups.OrderBy(n => n, StringComparer.Ordinal));
        Assert.All(Enumerable.Range(0, mesh.Groups.Count), g => Assert.Contains(Enumerable.Range(0, mesh.Vertices), v => mesh.DefNr[v][0] == g));
        // a link bone is keyed on every frame of the clip (0..15), location and rotation; a shuttle bone at both ends, location only
        var curves = s.Actions.Single(x => x.Name == "Spin").Slots.SelectMany(sl => sl.FCurves).ToList();
        foreach (string n in links)
        {
            var mine = curves.Where(fc => fc.Bone == n).ToList();
            Assert.Equal(new[] { "location", "location", "location", "rotation_euler", "rotation_euler", "rotation_euler" }, mine.Select(fc => fc.Prop));
            Assert.All(mine, fc => Assert.Equal(Enumerable.Range(0, 16).Select(f => (float)f), fc.Keys.Select(k => k.Frame)));
        }
        foreach (string n in shuttles)
        {
            var mine = curves.Where(fc => fc.Bone == n).ToList();
            Assert.Equal(new[] { "location", "location", "location" }, mine.Select(fc => fc.Prop));
            Assert.All(mine, fc => Assert.Equal(new[] { 0f, 15f }, fc.Keys.Select(k => k.Frame)));
        }
        var x = BlenderVehicleRig.RunStage5(s, a);
        Assert.Null(s.Fallback); Assert.NotNull(x); Assert.Null(x.Fallback);
    }

    [Fact]
    public void A_polygon_mesh_the_exporters_validate_would_change_is_refused()
    {
        var me = new BlenderRigAnim.MeshData
        {
            Vertices = 4, Positions = new float[] { 0, 0, 0, 1, 0, 0, 1, 1, 0, 0, 1, 0 }, Faces = new[] { 0, 1, 2, 3, 3, 2, 1, 0 }, PolyStart = new[] { 0, 4, 8 },
            FaceMaterial = new[] { 0, 0 }, FaceSharp = new bool[2], Edges = new[] { 0, 1, 1, 2, 2, 3, 3, 0 },
        };
        Assert.Null(BlenderRigExport.PolygonResult(me, out _, out string why));
        Assert.Contains("validate()", why);
        me.Faces = new[] { 0, 1, 2, 3 }; me.PolyStart = new[] { 0, 4 }; me.FaceMaterial = new[] { 0 }; me.FaceSharp = new bool[1];
        var r = BlenderRigExport.PolygonResult(me, out var normals, out why);
        Assert.Null(why); Assert.Equal(2, r.FaceCount); Assert.Equal(18, normals.Length);
        Assert.Equal(new[] { 0, 1, 2, 0, 2, 3 }, r.Faces);   // a flat quad splits along its first diagonal
        Assert.All(Enumerable.Range(0, 6), c => Assert.Equal(new[] { 0f, 0f, 1f }, normals.Skip(3 * c).Take(3)));
    }

    // LINKS PER TRACK (2026-12-25, a half-track whose tracks are smooth bands with the links only painted on: "I want them to move
    // correctly ... like the other tracked units"). treadlinks=<n> cuts each track into n rigid links whatever the band measures.
    // Before it, such a band had no link to measure and Rigid links left it on the carriers, sagging under the road wheels.
    [Theory]
    [InlineData("treadlinks=49", 49)]
    [InlineData("  treadlinks=7\t", 7)]          // strip(), as every tag
    [InlineData("treadlinks=999", 999)]
    [InlineData("treadlinks=0", 0)]              // 0 is the measured link
    [InlineData("treadlinks=1000", 0)]           // one to three digits; anything else is not this argument
    [InlineData("treadlinks=", 0)]
    [InlineData("treadlinks=4x", 0)]
    [InlineData("treadlinks=-4", 0)]
    [InlineData("treadlinks=+4", 0)]
    [InlineData("treadlinks=４９", 0)]           // full-width digits are not the script's "0123456789"
    [InlineData("xtreadlinks=49", 0)]
    public void The_link_count_is_one_to_three_digits_after_the_tag(string tag, int count)
    {
        Assert.Equal(count, BlenderVehicleRig.TreadLinkCountOf(new[] { "rig", tag }));
        Assert.Equal(count, TrackedArgs("treadmode=links", tag).TreadLinkCount);
    }

    [Fact]
    public void The_link_count_only_counts_on_rigid_links_that_run_and_the_first_well_formed_one_is_taken()
    {
        Assert.Equal(0, TrackedArgs("treadlinks=12").TreadLinkCount);                      // the conveyor: its cells come from the measured pitch
        var stat = Args(new[] { "treadmode=links", "treadlinks=12" }, tracksStatic: true); Mark(stat, "tracks", "Belt");
        Assert.Equal(0, stat.TreadLinkCount);                                               // static tracks are no rigid links
        Assert.Equal(12, BlenderVehicleRig.TreadLinkCountOf(new[] { "treadlinks=x", "treadlinks=12", "treadlinks=30" }));
    }

    [Fact]
    public void A_link_count_cuts_a_band_without_a_pitch_into_that_many_links_and_without_one_the_log_says_what_to_set()
    {
        // the 8-vertex belt has no link pitch: Rigid links leave it on the nine carriers - and now say which setting cuts it
        var plain = Stages(Tracked(), TrackedArgs("treadmode=links"), 4);
        Assert.Contains(plain.Logs3, l => l == "VEHICLE tread 'Belt': no measurable link pitch, so Rigid links did not rebuild it - the band rides the carriers. "
            + "Set 'Links per track' to cut it into that many links (the bone wall leaves 121 per track).");   // 126 - (Root + 4 wheels) on one track
        Assert.Contains("rigid links asked of a tread without a link pitch: the Links per track hint", plain.Notes);
        // the conveyor on the same belt was never asked for links: no hint
        var conveyor = Stages(Tracked(), TrackedArgs(), 4);
        Assert.DoesNotContain(conveyor.Logs3, l => l.Contains("Links per track"));

        var a = OneCell("treadmode=links", "treadlinks=12"); var s = Stages(Tracked(), a, 4);
        Assert.Null(s.Fallback);
        var bones = s.Armature.BoneNodes.Select(b => s.Names.BoneOfJoint[b]).ToList();
        var links = bones.Where(n => n.StartsWith("Track_00_R_L", StringComparison.Ordinal)).ToList();
        Assert.Equal(12, links.Count);
        Assert.Equal(new[] { "Root", "Wheel_00", "Wheel_01", "Wheel_02", "Wheel_03" }.Concat(links), bones);   // no carriers, no shuttles
        Assert.Contains(s.Logs3, l => l.StartsWith("VEHICLE tread 'Belt' RIGID LINKS instanced: 12 link(s) x 1 cell(s), each a copy of link ", StringComparison.Ordinal));
        Assert.Contains(s.Logs3, l => l.StartsWith("VEHICLE tread 'Belt' RIGID LINKS: 12 link bones, one per link, no shuttles (link ", StringComparison.Ordinal));
        Assert.Contains(s.Logs3, l => l == "VEHICLE tread 'Belt' RIGID LINKS count: 12 link(s) asked by 'Links per track'; the measured link was not found");
        Assert.DoesNotContain(s.Logs3, l => l.Contains("no measurable link pitch") || l.Contains("carrier blend fallback"));
        Assert.Contains("rigid links cut by a link count on a band without a link pitch", s.Notes);
        var mesh = Mesh(s, "Mesh___track__Belt");
        Assert.All(Enumerable.Range(0, mesh.Vertices), v => Assert.Equal(new[] { 1f }, mesh.DefWeight[v]));
        Assert.Equal(12, mesh.Groups.Count);
        var perLink = Enumerable.Range(0, 12).Select(g => Enumerable.Range(0, mesh.Vertices).Count(v => mesh.DefNr[v][0] == g)).ToArray();
        Assert.All(perLink, n => Assert.Equal(perLink[0], n));   // every link a copy of ONE link
        Assert.True(perLink[0] > 0);
        // the whole loop in whole spin cycles, as every rigid-links tread
        Assert.True(s.FrameEnd >= 15 && s.FrameEnd % 15 == 0);
        var x = BlenderVehicleRig.RunStage5(s, a);
        Assert.Null(s.Fallback); Assert.NotNull(x); Assert.Null(x.Fallback);
        // Tread detail still splits each link into cells, a bone each, as far as the bone wall lets it (the default dial is 4)
        var split = Stages(Tracked(), TrackedArgs("treadmode=links", "treadlinks=12"), 3);
        Assert.Contains(split.Logs3, l => l.StartsWith("VEHICLE tread 'Belt' RIGID LINKS instanced: 12 link(s) x 4 cell(s), each a copy of link ", StringComparison.Ordinal));
        Assert.Equal(48, split.Armature.BoneNodes.Count(b => split.Names.BoneOfJoint[b].StartsWith("Track_00_R_L", StringComparison.Ordinal)));
    }

    [Fact]
    public void A_link_count_overrides_a_measured_link_and_the_bone_wall_still_caps_it()
    {
        // the ladder belt measures a link of 0.1; a count of 20 makes 20 links of it all the same
        var m = Tracked(); Ladder(m);
        var measured = Stages(m, OneCell("treadmode=links"), 3);
        int measuredLinks = measured.Armature.BoneNodes.Count(b => measured.Names.BoneOfJoint[b].StartsWith("Track_00_R_L", StringComparison.Ordinal));
        Assert.NotEqual(20, measuredLinks);
        var m2 = Tracked(); Ladder(m2);
        var counted = Stages(m2, OneCell("treadmode=links", "treadlinks=20"), 3);
        Assert.Equal(20, counted.Armature.BoneNodes.Count(b => counted.Names.BoneOfJoint[b].StartsWith("Track_00_R_L", StringComparison.Ordinal)));
        Assert.Contains("rigid links cut by a link count, over a measured link", counted.Notes);
        Assert.Contains(counted.Logs3, l => l == "VEHICLE tread 'Belt' RIGID LINKS count: 20 link(s) asked by 'Links per track'; the measured link is 0.100");
        Assert.DoesNotContain(measured.Logs3, l => l.Contains("RIGID LINKS count:"));
        // the speed dial counts quarter links of the link the count asks for (the loop over 20), not of the measured 0.1
        var mJob = Assert.Single(((BlenderVehicleRig.RigState)measured.VehicleState).Tracks).Job; var cJob = Assert.Single(((BlenderVehicleRig.RigState)counted.VehicleState).Tracks).Job;
        Assert.Equal(3 * 0.1 / 4.0, mJob.Pace, 6);
        Assert.Equal(3 * (cJob.L / 20) / 4.0, cJob.Pace, 12);
        Assert.True(cJob.Pace > 2 * mJob.Pace);
        // 500 links do not fit 126 bones: merged to what the wall leaves, and said
        var m3 = Tracked(); Ladder(m3);
        var over = Stages(m3, OneCell("treadmode=links", "treadlinks=500"), 3);
        Assert.Contains(over.Logs3, l => l == "VEHICLE *** WARNING: tread 'Belt' RIGID LINKS count: the bone limit reduces 500 requested links to 121 per track.");
        Assert.Equal(121, over.Armature.BoneNodes.Count(b => over.Names.BoneOfJoint[b].StartsWith("Track_00_R_L", StringComparison.Ordinal)));
        Assert.Equal(126, over.Armature.BoneNodes.Count);
        // treadlinks=0 is the measured tread, to the vertex
        var m4 = Tracked(); Ladder(m4);
        var zero = Stages(m4, OneCell("treadmode=links", "treadlinks=0"), 3);
        Assert.Equal(Mesh(measured, "Mesh___track__Belt").Positions, Mesh(zero, "Mesh___track__Belt").Positions);
    }

    /// <summary>The template of a counted tread (the half-track: the cell with the most faces was where the rear ramp meets the
    /// idler, and its fitted slope, read off the subdivided band's few vertices, ran from -0.57 to +0.49 over twenty variants of
    /// one flat ground run - every link came out tilted by it). A 6 by 2 rectangular path in 16 cells: the ground run is cells 0
    /// to 5 (the lowest tenth of the loop's height), the right side cells 6 and 7. The run's middle is link (6 - 1) / 2 = 2.
    /// The path has 32 samples a cell; a face covers the samples its vertices span.</summary>
    [Fact]
    public void A_counted_treads_template_comes_from_the_ground_run_and_is_levelled_by_its_own_vertices()
    {
        var distances = Enumerable.Range(0, 513).Select(i => i / 32.0).ToArray();
        var path = distances.Take(512).Select(s => s < 6 ? new[] { (float)s, 0f, 0f }
            : s < 8 ? new[] { 6f, 0f, (float)(s - 6) }
            : s < 14 ? new[] { (float)(14 - s), 0f, 2f }
            : new[] { 0f, 0f, (float)(16 - s) }).ToArray();
        // a flat strip along the ground run (x 0.25 .. 5.75, 0.15 above the path) in quarter steps, and a strip up the right side
        // (0.15 outside the path, z 0.25 .. 1.75); `dense` says where the mesh is finer: a cell there has four times the faces
        BlenderRigAnim.MeshData Band(Func<float, bool> denseGround, bool denseSide, bool sliver, float rise = 0f, Func<float, bool> hole = null, bool stray = false)
        {
            var pos = new List<float>(); var faces = new List<int>(); var edges = new List<int>(); var seen = new HashSet<(int, int)>();
            int V(float x, float y, float z) { pos.AddRange(new[] { x, y, z }); return pos.Count / 3 - 1; }
            void Tri(int a, int b, int c)
            {
                faces.AddRange(new[] { a, b, c });
                foreach (var (u, v) in new[] { (a, b), (b, c), (c, a) }) if (seen.Add((Math.Min(u, v), Math.Max(u, v)))) { edges.Add(u); edges.Add(v); }
            }
            void Quad(Func<float, float, int> at, float s0, float s1, int rows)
            {
                for (int j = 0; j < rows; j++)
                {
                    float y0 = j / (float)rows, y1 = (j + 1) / (float)rows;
                    int a = at(s0, y0), b = at(s1, y0), c = at(s1, y1), d = at(s0, y1);
                    Tri(a, b, c); Tri(a, c, d);
                }
            }
            for (int i = 0; i < 22; i++)
            {
                float x0 = .25f + .25f * i;
                if (hole != null && hole(x0 + .125f)) continue;   // a stretch the artist left out (hidden under a skirt)
                Quad((x, y) => V(x, y, .15f + rise * (x - 2.5f)), x0, x0 + .25f, denseGround(x0 + .125f) ? 4 : 1);
            }
            for (int i = 0; i < 6; i++) { float z0 = .25f + .25f * i; Quad((z, y) => V(6.15f, y, z), z0, z0 + .25f, denseSide ? 4 : 1); }
            // a sliver in the MEASURING mesh only, rising along cell 2: what the fit over the subdivided band's vertices reads
            if (sliver) Tri(V(2.1f, .5f, .15f), V(2.9f, .5f, .45f), V(2.9f, .6f, .45f));
            // a face of the band as modelled 0.51 above the strip, at the low end of cell 2: inside the run's height limit while
            // the band counts as level, outside it once the limit leans with a fitted slope
            if (stray) Tri(V(2.05f, .5f, .66f), V(2.2f, .5f, .66f), V(2.2f, .6f, .66f));
            return new BlenderRigAnim.MeshData
            {
                Vertices = pos.Count / 3, Positions = pos.ToArray(), Faces = faces.ToArray(), Edges = edges.ToArray(),
                FaceMaterial = new int[faces.Count / 3], FaceSharp = new bool[faces.Count / 3],
            };
        }
        (BlenderRigAnim.MeshData mesh, int[] cells, List<string> log) Run(Func<float, bool> denseGround, bool denseSide, bool counted, bool sliver = false, float rise = 0f, Func<float, bool> hole = null, bool stray = false)
        {
            var log = new List<string>();
            var m = BlenderVehicleRig.TreadInstanceLinks(new BlenderRigAnim.SceneObject { Name = "Belt" }, Band(denseGround, denseSide, false, rise, hole, stray), Band(denseGround, denseSide, sliver, rise, hole),
                log, path, distances, 16, 16, 16, 1, 1, 0, out var cells, null, 0.0, counted);
            Assert.True(m != null, "no template: " + string.Join(" | ", log));
            return (m, cells, log);
        }
        int Template((BlenderRigAnim.MeshData mesh, int[] cells, List<string> log) r)
            => int.Parse(System.Text.RegularExpressions.Regex.Match(Assert.Single(r.log, l => l.Contains("RIGID LINKS instanced")), @"each a copy of link (\d+);").Groups[1].Value);
        Func<float, bool> none = x => false;

        // 1. the side is the densest: the measured tread takes it (the most faces), the counted one the middle of the ground run
        Assert.Equal(6, Template(Run(none, true, false)));
        Assert.Equal(2, Template(Run(none, true, true)));
        // 2. a link is WHOLE when the band covers its whole length; the strip runs from 0.25 to 5.75, so links 1 to 4 are and the
        //    run's two end links are not. How many faces a link holds is no preference: the middle link, wherever the mesh is finer
        //    (the measured tread takes the finest link, here the run's end)
        Assert.Equal(2, Template(Run(x => x > 1f && x < 2f, false, true)));
        Assert.Equal(2, Template(Run(x => x > 4f, false, true)));
        Assert.Equal(0, Template(Run(x => x < 1f, false, false)));
        //    the run is read off the path, so a gap in the band does not break it - and a link beside the gap, covered in part, is
        //    not whole. The middle link left out: links 1 and 3 are whole and as near, the earlier one is taken
        Assert.Equal(1, Template(Run(none, false, true, hole: x => x > 2f && x < 3f)));
        Assert.Equal(2, Template(Run(none, false, true, hole: x => x > 4f && x < 5f)));
        //    a gap over most of the run's middle (the second review, 2026-12-25: the template was a quarter of a link, half a link,
        //    or none at all - "empty rigid-link template" - while link 4 lay whole on the same run): link 1 is covered at its
        //    first sample only or not at all, link 3 from its middle on or not at all, and the one whole link is taken
        int Faces((BlenderRigAnim.MeshData mesh, int[] cells, List<string> log) r)
            => int.Parse(System.Text.RegularExpressions.Regex.Match(Assert.Single(r.log, l => l.Contains("rigid template cell")), @": (\d+) face\(s\) cut").Groups[1].Value);
        foreach (var gap in new (float from, float to)[] { (1f, 3.5f), (1.2f, 4f), (.8f, 3.9f), (1f, 4f) })
        {
            var gapped = Run(none, false, true, hole: x => x > gap.from && x < gap.to);
            Assert.True(Template(gapped) == 4 && Faces(gapped) == 8, "a gap from " + gap.from + " to " + gap.to + ": link " + Template(gapped) + ", " + Faces(gapped) + " faces");
        }

        // 3. the slope: the measuring mesh holds a sliver that rises along the template cell. The measured tread fits it and tilts
        //    every copy; the counted one fits the template's own vertices - a flat strip - and every copy stays at the band's height
        var tilted = Run(none, false, false, sliver: true); var level = Run(none, false, true, sliver: true);
        Assert.Equal(Template(tilted), Template(level));
        Assert.DoesNotContain(tilted.log, l => l.Contains("slope 0.0000 levelled") || l.Contains("slope -0.0000 levelled"));
        Assert.Contains(level.log, l => l.Contains("slope 0.0000 levelled") || l.Contains("slope -0.0000 levelled"));
        var ground = Enumerable.Range(0, level.cells.Length).Where(v => level.cells[v] >= 1 && level.cells[v] <= 4).ToArray();
        Assert.All(ground, v => Assert.Equal(.15f, level.mesh.Positions[3 * v + 2], 5));
        var tiltedGround = Enumerable.Range(0, tilted.cells.Length).Where(v => tilted.cells[v] >= 1 && tilted.cells[v] <= 4).ToArray();
        Assert.Contains(tiltedGround, v => Math.Abs(tilted.mesh.Positions[3 * v + 2] - .15f) > 1e-3);   // the control: the old fit does tilt here

        //    until its own fit the counted template takes the band as level: the height limit that says which faces are this
        //    run's does not lean with the sliver's slope. The band as modelled holds one face 0.51 above the strip at the low end
        //    of the cell; level, the limit (the sliver's 0.45 and a quarter cell) holds it, leaning by the fitted 0.115 it does not
        Assert.Equal(8, Faces(level));
        Assert.Equal(9, Faces(Run(none, false, true, sliver: true, stray: true)));
        Assert.Equal(8, Faces(Run(none, false, false, sliver: true, stray: true)));   // the control: the measured tread's limit leans

        // 4. and the fit is a fit: a band that RISES against the path (0.2 per unit) is levelled by its own slope - every copy on
        //    the ground run lies flat at the height the template link has at its middle (cell 2: x 2 .. 3, so 0.15 at 2.5)
        var risen = Run(none, false, true, rise: .2f);
        Assert.Equal(2, Template(risen));
        Assert.Contains(risen.log, l => l.Contains("slope 0.2000 levelled"));
        var risenGround = Enumerable.Range(0, risen.cells.Length).Where(v => risen.cells[v] >= 1 && risen.cells[v] <= 4).ToArray();
        Assert.All(risenGround, v => Assert.Equal(.15f, risen.mesh.Positions[3 * v + 2], 4));
    }

    /// <summary>The rules of the counted template that the rectangle above cannot tell apart, each on a path and a band of its own
    /// (the review, 2026-12-25: five planted defects passed every test).</summary>
    [Fact]
    public void The_counted_template_counts_each_vertex_once_sums_a_links_cells_and_takes_the_first_of_two_equal_runs()
    {
        // a path through corner points, 512 samples; a strip of shared vertices along given stations (x, height), one unit wide
        (float[][] pts, double[] S) Path(params (float x, float z)[] corners)
        {
            var seg = new List<double> { 0.0 };
            for (int i = 0; i < corners.Length; i++) { var a = corners[i]; var b = corners[(i + 1) % corners.Length]; seg.Add(seg[i] + Math.Sqrt((b.x - a.x) * (b.x - a.x) + (b.z - a.z) * (b.z - a.z))); }
            double total = seg[corners.Length]; var pts = new float[512][]; var S = new double[513];
            for (int m = 0; m <= 512; m++) S[m] = m * total / 512;
            for (int m = 0; m < 512; m++)
            {
                int k = 0; while (k + 1 < corners.Length && seg[k + 1] <= S[m]) k++;
                var a = corners[k]; var b = corners[(k + 1) % corners.Length]; double t = (S[m] - seg[k]) / (seg[k + 1] - seg[k]);
                pts[m] = new[] { (float)(a.x + (b.x - a.x) * t), 0f, (float)(a.z + (b.z - a.z) * t) };
            }
            return (pts, S);
        }
        BlenderRigAnim.MeshData Strip(params (float x, float z)[][] runs)
        {
            var pos = new List<float>(); var faces = new List<int>(); var edges = new List<int>(); var seen = new HashSet<(int, int)>();
            void Tri(int a, int b, int c)
            {
                faces.AddRange(new[] { a, b, c });
                foreach (var (u, v) in new[] { (a, b), (b, c), (c, a) }) if (seen.Add((Math.Min(u, v), Math.Max(u, v)))) { edges.Add(u); edges.Add(v); }
            }
            foreach (var run in runs)
            {
                int v0 = pos.Count / 3;
                foreach (var (x, z) in run) { pos.AddRange(new[] { x, 0f, z }); pos.AddRange(new[] { x, 1f, z }); }
                for (int i = 0; i + 1 < run.Length; i++) { int a = v0 + 2 * i, b = a + 2, c = a + 3, d = a + 1; Tri(a, b, c); Tri(a, c, d); }
            }
            return new BlenderRigAnim.MeshData
            {
                Vertices = pos.Count / 3, Positions = pos.ToArray(), Faces = faces.ToArray(), Edges = edges.ToArray(),
                FaceMaterial = new int[faces.Count / 3], FaceSharp = new bool[faces.Count / 3],
            };
        }
        (float x, float z)[] Flat(float from, float to, float step = .25f) => Enumerable.Range(0, (int)Math.Round((to - from) / step) + 1).Select(i => (from + i * step, .15f)).ToArray();
        (int template, string slope, List<string> log) Run(BlenderRigAnim.MeshData band, (float[][] pts, double[] S) p, int nc, int nl, int kph, double off)
        {
            var log = new List<string>();
            var m = BlenderVehicleRig.TreadInstanceLinks(new BlenderRigAnim.SceneObject { Name = "Belt" }, band, band, log, p.pts, p.S, p.S[512], nc, nl, kph, p.S[512] / nc, off, out _, null, 0.0, true);
            Assert.True(m != null, "no template: " + string.Join(" | ", log));
            return (int.Parse(System.Text.RegularExpressions.Regex.Match(log.Single(l => l.Contains("RIGID LINKS instanced")), @"each a copy of link (\d+);").Groups[1].Value),
                    System.Text.RegularExpressions.Regex.Match(log.First(l => l.Contains("rigid template cell")), @"slope (-?[0-9.]+) levelled").Groups[1].Value, log);
        }
        var rectangle = Path((0, 0), (6, 0), (6, 2), (0, 2));

        // EACH VERTEX ONCE. Shared vertices: stations at x = 1, 2, 2.75, 3 and 4, level at 0.15 up to 2.75 and at 0.35 from 3.
        // Cell 2 (x 2 .. 3) is the one the most faces reach. Its link holds three stations of two vertices: (-0.5, 0.15),
        // (0.25, 0.15), (0.5, 0.35) from the cell's middle. The least-squares slope over those is 0.0833 / 0.5417 = 0.1538; counted
        // per face corner the middle station weighs double and the slope is 0.1333.
        var kinked = Run(Strip(new[] { (1f, .15f), (2f, .15f), (2.75f, .15f), (3f, .35f), (4f, .35f) }), rectangle, 16, 16, 1, 0);
        Assert.Equal(2, kinked.template);
        Assert.Equal("0.1538", kinked.slope);

        // A LINK'S HEIGHT IS ITS CELLS' SUMMED. Two cells per link, the cut phase a whole cell: link 3 is cells 6 and 7, the last of
        // the ground run and the first up the side. Summed (0 + 0.5) it is above the low tenth (0.4 of a range of 4), so the run
        // is links 1 and 2 and its middle is link 1; by its first cell alone link 3 would join and the middle would be link 2.
        Assert.Equal(1, Run(Strip(Flat(.25f, 5.75f)), rectangle, 16, 8, 2, 1.0).template);

        // THE FIRST OF TWO EQUAL RUNS. A path with a step in its ground line: cells 0..2 and 7..9 lie at the bottom, three each,
        // a plateau one unit up between them. Both stretches carry the same strip; the template is the first one's middle, link 1.
        var stepped = Path((0, 0), (3, 0), (3, 1), (5, 1), (5, 0), (8, 0), (8, 3), (0, 3));
        Assert.Equal(1, Run(Strip(Flat(.25f, 2.75f), Flat(5.25f, 7.75f)), stepped, 24, 24, 1, 0).template);

        // EVERY LINK LOW. A path that runs out and back along one line has no height at all: the run is the whole loop, from link
        // 0, and its middle is link (16 - 1) / 2 = 7 (the cut phase of half a cell keeps that cell clear of the turn at x = 8).
        var flatLoop = Path((0, 0), (8, 0));
        Assert.Equal(7, Run(Strip(Flat(.25f, 7.75f)), flatLoop, 16, 16, 1, 0.5).template);

        // A LINK SHORTER THAN THE BAND'S FACES (the first review's case: from 32 links up on a smooth band the template came off a
        // wheel). ONE quad along the whole ground run, x 0.5 .. 5.5, on cells an eighth long: its two triangles have their
        // centres in two cells (x 2.17 and 3.83), and they cover every sample from 0.5 to 5.5: cells 4 to 43 are whole. The low
        // tenth is cells 126..49 (two cells up each side as well), 52 links; the middle link is 23, and it is cut from the two
        // triangles though neither has its centre within six cells of it.
        var fine = Run(Strip(new[] { (.5f, .15f), (5.5f, .15f) }), rectangle, 128, 128, 1, 0);
        Assert.Equal(23, fine.template);
        Assert.Contains(fine.log, l => l.StartsWith("VEHICLE tread 'Belt' rigid template cell 23: 2 face(s) cut from the band at the cell's ends ("));
        Assert.Equal("0.0000", fine.slope.TrimStart('-'));

        // ACROSS THE LOOP'S SEAM. The same rectangle walked from the middle of its ground line: the path's start, sample 0, lies
        // at x = 3, the ground run is cells 13..15 and 0..2, and the long quad's vertices project to s = 13.5 and s = 2.5 - more
        // than half the loop apart, so it covers the samples from 13.5 up to the last and on from the first to 2.5. Cells 14, 15,
        // 0 and 1 are whole; the run starts at 13, its middle is link 15. Read the other way round the quad would cover the
        // rest of the loop and the template would be link 13, covered in part.
        var seamed = Path((3, 0), (6, 0), (6, 2), (0, 2), (0, 0));
        Assert.Equal(15, Run(Strip(new[] { (.5f, .15f), (5.5f, .15f) }), seamed, 16, 16, 1, 0).template);

        // THE LOWEST TENTH, no more. A path whose right side is a ramp (from (6, 0) up to (10, 2)), in 22 cells: the ground run is
        // cells 0..5 and its middle link 2. The ramp's first two cells lie 0.29 and 0.74 up, and the left side's last 0.51: all
        // above the tenth (0.2 of a height of 2). A wider band of heights would take them in - nine links from 21 on, the
        // middle link 3.
        Assert.Equal(2, Run(Strip(Flat(.25f, 5.75f)), Path((0, 0), (6, 0), (10, 2), (0, 2)), 22, 22, 1, 0).template);

        // A FACE COVERS THE SAMPLES ITS VERTICES PROJECT TO, both ends included. A strip from x = 1 to the last sample of cell 2
        // (x = 3 - 1/32): links 1 and 2 are whole and the middle one, 2, is taken; were the strip's last sample not counted,
        // link 2 would be covered in part.
        Assert.Equal(2, Run(Strip(new[] { (1f, .15f), (2f, .15f), (2.96875f, .15f) }), rectangle, 16, 16, 1, 0).template);

        // A LINK OF TWO CELLS IS WHOLE WHEN BOTH ARE. Eight links of two cells; the ground run is links 0, 1 and 2. A strip from
        // x = 0 to 3.5 and one from 4 to 6: link 1's first cell is covered and its second in part, so links 0 and 2 are whole,
        // as near the middle link, and the earlier is taken; by its first cell alone link 1 would count.
        Assert.Equal(0, Run(Strip(Flat(0f, 3.5f), Flat(4f, 6f)), rectangle, 16, 8, 2, 0).template);

        // NO WHOLE LINK ON THE RUN: the covered link nearest the middle. Cells half a unit long (32 of them; the ground run is
        // links 0..11, its middle link 5); two scraps of band, one in link 0 and one in link 8. Link 8 is three from the middle,
        // link 0 five.
        Assert.Equal(8, Run(Strip(Flat(.1f, .35f), Flat(4.1f, 4.35f)), rectangle, 32, 32, 1, 0).template);

        // The middle ground link has only its first cell. An earlier link has material in both cells.
        Assert.Equal(0, Run(Strip(Flat(.25f, 1.75f), Flat(2.25f, 2.75f)), rectangle, 16, 8, 2, 0).template);
        var singleCell = Strip(Flat(2.25f, 2.75f));
        Assert.Null(BlenderVehicleRig.TreadInstanceLinks(new BlenderRigAnim.SceneObject { Name = "Belt" },
            singleCell, singleCell, new List<string>(), rectangle.pts, rectangle.S, 16, 16, 8, 2, 1, 0,
            out _, null, counted: true));

        // NOTHING OF THE BAND ON THE RUN: the measured rule's link stands. A strip along the top line only (x 1 .. 5, 0.15 above
        // it): by face centres the cells 9..12 hold eight faces each, all as high, and the first is taken.
        Assert.Equal(9, Run(Strip(Enumerable.Range(0, 17).Select(i => (1f + .25f * i, 2.15f)).ToArray()), rectangle, 16, 16, 1, 0).template);
    }

    /// <summary>Where the centre line of a counted tread lies (the second review, 2026-12-25: the test below measures only how
    /// much it ripples, and the lowest vertex or a height measured straight up passed it). A smooth box-section band, 0.06
    /// thick, round the two wheels of Tracked() at a radius of 0.45: the path runs through the middle of its thickness on the
    /// ground and round the wraps alike - and a stray triangle in the track part does not move it.</summary>
    [Fact]
    public void A_counted_treads_path_runs_through_the_middle_of_the_band_and_a_stray_vertex_does_not_move_it()
    {
        HafModel Loop(bool stray)
        {
            var m = Tracked();
            double r = 0.45, half = 1.6, len = 2 * (2 * half) + 2 * Math.PI * r;
            var sl = new List<double> { 0.0, 2 * half };
            for (int k = 1; k < 8; k++) sl.Add(2 * half + Math.PI * r * k / 8);
            sl.Add(2 * half + Math.PI * r); sl.Add(4 * half + Math.PI * r);
            for (int k = 1; k < 8; k++) sl.Add(4 * half + Math.PI * r + Math.PI * r * k / 8);
            (double x, double y, double nx, double ny) Place(double q)
            {
                if (q < 2 * half) return (-half + q, -r, 0, -1);
                if (q < 2 * half + Math.PI * r) { double an = -Math.PI / 2 + (q - 2 * half) / r; return (half + r * Math.Cos(an), r * Math.Sin(an), Math.Cos(an), Math.Sin(an)); }
                if (q < 4 * half + Math.PI * r) return (half - (q - 2 * half - Math.PI * r), r, 0, 1);
                { double an = Math.PI / 2 + (q - 4 * half - Math.PI * r) / r; return (-half + r * Math.Cos(an), r * Math.Sin(an), Math.Cos(an), Math.Sin(an)); }
            }
            var pts = new List<float>(); var idx = new List<int>(); int ns = sl.Count;
            var ring = new[] { (-.03, 1.15), (.03, 1.15), (.03, 1.35), (-.03, 1.35) };
            foreach (double q in sl) { var (x, y, nx, ny) = Place(q); foreach (var (h, w) in ring) pts.AddRange(new[] { (float)(x + h * nx), (float)(y + h * ny), (float)w }); }
            for (int j = 0; j < ns; j++) for (int q = 0; q < 4; q++)
            {
                int a = j * 4 + q, b = j * 4 + (q + 1) % 4, c = ((j + 1) % ns) * 4 + (q + 1) % 4, d = ((j + 1) % ns) * 4 + q;
                idx.AddRange(new[] { a, b, c, a, c, d });
            }
            if (stray)   // one small triangle 0.2 inside the loop, over the middle of the ground run
            {
                int v0 = pts.Count / 3; pts.AddRange(new[] { -.05f, -.25f, 1.2f, .05f, -.25f, 1.2f, 0f, -.25f, 1.3f }); idx.AddRange(new[] { v0, v0 + 1, v0 + 2 });
            }
            var belt = m.Meshes.Single(me => me.Name == "Belt").Primitives[0]; belt.Positions = pts.ToArray(); belt.Indices = idx.ToArray();
            return m;
        }
        (BlenderVehicleRig.TreadJob job, double slope) Counted(bool stray)
        {
            var s = Stages(Loop(stray), OneCell("treadmode=links", "treadlinks=40"), 3);
            string line = Assert.Single(s.Logs3.Where(l => l.Contains("rigid template cell")));
            return (Assert.Single(((BlenderVehicleRig.RigState)s.VehicleState).Tracks).Job,
                    double.Parse(System.Text.RegularExpressions.Regex.Match(line, @"slope (-?[0-9.]+) levelled").Groups[1].Value, System.Globalization.CultureInfo.InvariantCulture));
        }
        void OnTheMiddleLine(BlenderVehicleRig.TreadJob job, string what)
        {
            foreach (var p in job.Pts)
            {
                // the band's middle line: 0.45 below or above the wheels' height between them, 0.45 from a wheel's centre round it
                double off = Math.Abs(p[0]) <= 1.6 ? Math.Abs(Math.Abs(p[2]) - 0.45) : Math.Abs(Math.Sqrt((Math.Abs(p[0]) - 1.6) * (Math.Abs(p[0]) - 1.6) + (double)p[2] * p[2]) - 0.45);
                Assert.True(off < 0.01, what + ": the path lies " + off + " off the band's middle line at x " + p[0] + ", z " + p[2]);
            }
        }
        var clean = Counted(false);
        OnTheMiddleLine(clean.job, "the band alone");
        Assert.InRange(clean.slope, -0.005, 0.005);
        // the stray: three vertices of some four hundred, past the fifth percentile of the heights - clipped to it
        var strayed = Counted(true);
        OnTheMiddleLine(strayed.job, "a stray triangle inside the loop");
        Assert.InRange(strayed.slope, -0.005, 0.005);
    }

    /// <summary>The centre line of a counted tread    }

    /// <summary>The centre line of a counted tread is the middle of the band's thickness, not the vertices' mean. Two smooth layers
    /// at different heights, their stations a half step apart: per path sample the mean follows whichever layer's vertices the
    /// sample holds and zigzags between the two; the middle between the lowest and the highest vertex near the sample does not.
    /// The links ride chords of this path.</summary>
    [Fact]
    public void A_counted_treads_centre_line_is_the_middle_of_the_bands_thickness()
    {
        HafModel TwoLayers()
        {
            var m = Tracked();
            var pts = new List<float>(); var idx = new List<int>();
            foreach (var (height, shift) in new[] { (-.35f, 0f), (-.25f, .05f) })
            {
                int v0 = pts.Count / 3;
                for (int i = 0; i <= 38; i++) foreach (float w in new[] { 1.15f, 1.35f }) pts.AddRange(new[] { -1.95f + shift + .1f * i, height, w });
                for (int i = 0; i < 38; i++) { int q = v0 + 2 * i; idx.AddRange(new[] { q, q + 2, q + 1, q + 1, q + 2, q + 3 }); }
            }
            int top = pts.Count / 3; pts.AddRange(new[] { -2f, .45f, 1.15f, 2f, .45f, 1.15f, 0f, .45f, 1.35f }); idx.AddRange(new[] { top, top + 1, top + 2 });
            var belt = m.Meshes.Single(me => me.Name == "Belt").Primitives[0]; belt.Positions = pts.ToArray(); belt.Indices = idx.ToArray();
            return m;
        }
        double Ripple(BlenderRigAnim.Stage1 s)
        {
            var job = Assert.Single(((BlenderVehicleRig.RigState)s.VehicleState).Tracks).Job; Assert.NotNull(job);
            double low = job.Pts.Min(p => p[2]), high = job.Pts.Max(p => p[2]), total = 0;
            for (int m = 0; m < 512; m++)
            {
                var p = job.Pts[m]; var before = job.Pts[(m + 511) % 512]; var after = job.Pts[(m + 1) % 512];
                if (Math.Abs(p[0]) > 1.0 || p[2] > low + 0.25 * (high - low)) continue;   // the middle of the ground run
                total += Math.Abs((double)after[2] - 2.0 * p[2] + before[2]);
            }
            return total;
        }
        var measured = Stages(TwoLayers(), OneCell("treadmode=links"), 3);
        string line = Assert.Single(measured.Logs3.Where(l => l.StartsWith("VEHICLE tread 'Belt' RIGID LINKS: ", StringComparison.Ordinal)));
        int n = int.Parse(System.Text.RegularExpressions.Regex.Match(line, @"RIGID LINKS: (\d+) link bones").Groups[1].Value);
        var counted = Stages(TwoLayers(), OneCell("treadmode=links", "treadlinks=" + n), 3);   // the same link length, so the same smoothing window
        double mean = Ripple(measured), middle = Ripple(counted);
        Assert.True(mean > 1e-3, "the fixture's centre line does not ripple as a mean: " + mean);
        Assert.True(middle < 0.1 * mean, "the vertices' mean " + mean + ", the middle of the thickness " + middle);
    }

    /// <summary>A count below four makes four links (a loop needs that many), and the link the window and the speed dial read is
    /// the loop over the links made - not over the count asked. The Lab never sends 1 to 3; a hand-typed argument can.</summary>
    [Fact]
    public void A_count_below_four_makes_four_links_of_a_quarter_loop_each()
    {
        var s = Stages(Tracked(), OneCell("treadmode=links", "treadlinks=2"), 3);
        Assert.Contains(s.Logs3, l => l.StartsWith("VEHICLE tread 'Belt' RIGID LINKS instanced: 4 link(s) x 1 cell(s), each a copy of link ", StringComparison.Ordinal));
        Assert.Equal(4, s.Armature.BoneNodes.Count(b => s.Names.BoneOfJoint[b].StartsWith("Track_00_R_L", StringComparison.Ordinal)));
        var job = Assert.Single(((BlenderVehicleRig.RigState)s.VehicleState).Tracks).Job;
        Assert.Equal(3 * (job.L / 4) / 4.0, job.Pace, 12);
        // and above the bone wall the link is the loop over the links the wall leaves
        var over = Stages(Tracked(), OneCell("treadmode=links", "treadlinks=500"), 3);
        var overJob = Assert.Single(((BlenderVehicleRig.RigState)over.VehicleState).Tracks).Job;
        Assert.Equal(3 * (overJob.L / 121) / 4.0, overJob.Pace, 12);
    }

    /// <summary>The hint names a setting only where setting it can work: with fewer than four bones a track to spare, a count would
    /// end in the "at least 4 bones" error.</summary>
    [Fact]
    public void The_hint_is_not_given_where_the_bone_wall_leaves_a_track_no_four_links()
    {
        var m = Tracked();   // the 8-vertex belt: no link pitch
        var extra = new List<string>();
        for (int i = 0; i < 118; i++) { string n = "X" + i; Box(m, n, 10f + 3f * i, 0, 1.2f, .5f, .5f, .25f); extra.Add(n); }
        var a = Args(new[] { "treadmode=links" }); Mark(a, "wheels", new[] { "W0", "W1", "W2", "W3" }.Concat(extra).ToArray()); Mark(a, "tracks", "Belt");
        var s = Stages(m, a, 3);
        Assert.Contains(s.Logs3, l => l.Contains("skinned (carrier blend fallback)"));
        Assert.DoesNotContain(s.Logs3, l => l.Contains("Links per track"));
    }

    /// <summary>Replaces the belt: a ladder of 41 rungs along x (pitch 0.1) at the bottom, and a top rail far above so the rungs are "the bottom run".</summary>
    static void Ladder(HafModel m, string name = "Belt", float side = 1f)
    {
        var pts = new List<float>(); var idx = new List<int>();
        for (int i = 0; i <= 40; i++) foreach (float w in new[] { 1.15f, 1.35f }) pts.AddRange(new[] { -2f + .1f * i, -.35f, w * side });
        for (int i = 0; i < 40; i++) { int q = 2 * i; idx.AddRange(new[] { q, q + 2, q + 1, q + 1, q + 2, q + 3 }); }
        int top = pts.Count / 3; pts.AddRange(new[] { -2f, .45f, 1.15f * side, 2f, .45f, 1.15f * side, 0f, .45f, 1.35f * side }); idx.AddRange(new[] { top, top + 1, top + 2 });
        var belt = m.Meshes.Single(me => me.Name == name).Primitives[0]; belt.Positions = pts.ToArray(); belt.Indices = idx.ToArray();
    }

    static BlenderRigAnim.Stage1 Stages(HafModel m, BlenderVehicleRig.Args a, int upTo)
    {
        var s = BlenderVehicleRig.RunStage1(m, a); BlenderVehicleRig.RunStage2(s, a);
        if (upTo >= 3) BlenderVehicleRig.RunStage3(s, a);
        if (upTo >= 4) BlenderVehicleRig.RunStage4(s, a);
        Assert.Null(s.Dies); return s;
    }
    static BlenderRigAnim.MeshData Mesh(BlenderRigAnim.Stage1 s, string name) => Assert.Single(s.Objects.Where(o => o.Name == name)).Mesh;
    static HafModel Model() { var m = new HafModel { Scene = 0 }; m.Scenes.Add(new HafScene()); return m; }
    static BlenderVehicleRig.Args Args(string[] tags = null, bool tracksStatic = false, string wheelNames = "", string detail = "")
    {
        var argv = Enumerable.Repeat("", 76).ToList(); argv[0] = "rig"; argv[1] = "scene.glb"; argv[2] = "out.glb"; argv[7] = "15"; argv[8] = "-360"; argv[17] = "0"; argv[21] = "0";
        argv[4] = wheelNames;
        if (tracksStatic) argv[16] = "1";
        if (detail != "") argv[15] = detail;   // Tread detail: cells per link
        if (tags != null) argv.AddRange(tags);
        return BlenderVehicleRig.ParseArgs(argv);
    }
    static void Mark(BlenderVehicleRig.Args a, string role, params string[] names) { a.Names[role] = names.ToList(); foreach (string name in names) a.Marked.Add(name); }
    static void Box(HafModel m, string name, float x, float y, float z, float sx = 1, float sy = 1, float sz = 1)
    {
        var points = new List<float>(); foreach (int dx in new[] { -1, 1 }) foreach (int dy in new[] { -1, 1 }) foreach (int dz in new[] { -1, 1 }) points.AddRange(new[] { x + dx * sx / 2, y + dy * sy / 2, z + dz * sz / 2 });
        var mesh = new HafMesh { Name = name }; mesh.Primitives.Add(new HafPrimitive { Positions = points.ToArray(), Indices = new[] { 0, 1, 3, 0, 3, 2, 4, 6, 7, 4, 7, 5, 0, 4, 5, 0, 5, 1, 2, 3, 7, 2, 7, 6, 0, 2, 6, 0, 6, 4, 1, 5, 7, 1, 7, 3 } });
        m.Nodes.Add(new HafNode { Name = name, Mesh = m.Meshes.Count }); m.Meshes.Add(mesh); m.Scenes[0].Nodes.Add(m.Nodes.Count - 1);
    }
}
