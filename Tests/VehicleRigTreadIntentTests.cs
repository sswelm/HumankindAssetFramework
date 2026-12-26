using System;
using System.Collections.Generic;
using System.Linq;
using Xunit;

/// <summary>"Links per track" (treadlinks=&lt;n&gt;, PR #405): three rules that nothing held to their INTENT (the ninth critical
/// review, 2026-12-26). A defect planted identically in vehicle_rig.py and in its port passed every gate: the parity drill
/// compares the two, and equal rows of a wrong rule are equal rows. Each test here states the rule in words, derives its expected
/// value BY HAND in a comment - never by calling the code under test - and fails on the planted defect. They drive the port; the
/// vehicle_rig drill holds the script to the port, so the script is held with it.
///
///   (a) THE DIAL'S SPEED on a counted track (vehicle_rig.py `round(4.0 * _nl / tread_adv_cells)`, BlenderVehicleRig.Tread.cs
///       `PyRound(4.0 * nl / a.TreadAdvCells)`): planted 4.0 -> 2.0 on both sides, a belt at twice the dial's speed, all green.
///   (b) THE FALLBACK for a ground run the band does not cover (`elif not _covered[_tj]` / `else if (!covered[tj])`): its ordering
///       reversed on both sides, or the branch disabled in the port, all green.
///   (c) THE COMPLETENESS CHECK (`_counted and len(set(_instanced_cells)) != _NC` / the port's `!= NC) return null`): deleted in
///       the port, all green.</summary>
public class VehicleRigTreadIntentTests
{
    // ---- (a) the dial's speed on a counted track -------------------------------------------------------------------------

    /// <summary>THE RULE, as the Lab words its speed dial ("Tread speed (cells/loop)", argv[12], 1 to 8: "Belt advance per Spin
    /// loop, in cells ... 4 cells = one full link") and as vehicle_rig.py says it beside the line: "the belt's advance per spin
    /// cycle: the speed dial's quarter links". On a counted track the link IS the loop over the count, so:
    ///
    ///     one spin cycle moves the belt   dial / 4 links
    ///     the loop is                      n links
    ///     the loop takes                   n / (dial / 4) = 4 n / dial spin cycles,
    ///
    /// rounded to a whole number as Python's round() does (a half goes to the even neighbour), because every link must be back
    /// at its own place on the clip's last frame. The clip of a model with nothing else that moves is that many spin cycles of 15
    /// frames each (argv[7]). By hand:
    ///
    ///     n = 12, dial 3:  48 / 3 = 16          16 cycles   240 frames   (0.75 link a cycle, exactly)
    ///     n = 12, dial 8:  48 / 8 = 6            6 cycles    90 frames   (2 links a cycle, exactly)
    ///     n = 20, dial 3:  80 / 3 = 26.67       27 cycles   405 frames
    ///     n = 20, dial 8:  80 / 8 = 10          10 cycles   150 frames   (2 links a cycle, exactly)
    ///     n = 12, dial 5:  48 / 5 = 9.6         10 cycles   150 frames
    ///     n =  9, dial 8:  36 / 8 = 4.5          4 cycles    60 frames   (the half goes to the even 4)
    ///     n = 11, dial 8:  44 / 8 = 5.5          6 cycles    90 frames   (the half goes to the even 6)
    ///
    /// And the belt MOVES at that speed: over one spin cycle a link on the straight run travels the loop's length over those
    /// cycles (the loop's length is read off the rig; the cycles are the hand's).</summary>
    [Theory]
    [InlineData(12, 3, 16)]
    [InlineData(12, 8, 6)]
    [InlineData(20, 3, 27)]
    [InlineData(20, 8, 10)]
    [InlineData(12, 5, 10)]
    [InlineData(9, 8, 4)]
    [InlineData(11, 8, 6)]
    public void The_speed_dial_moves_a_counted_belt_a_quarter_link_per_step_each_spin_cycle(int links, int dial, int cycles)
    {
        var a = Args(new[] { "treadmode=links", "treadlinks=" + links }, wheelNames: "W0;W1;W2;W3", detail: "1", dial: dial.ToString());
        Mark(a, "tracks", "Belt");
        Assert.True(a.TreadLinks); Assert.False(a.TreadFollowWheels);   // the dial's pace, not the wheels'
        Assert.Equal(links, a.TreadLinkCount); Assert.Equal(dial, a.TreadAdvCells); Assert.Equal(15, a.Frames);
        var s = Stages(Tracked(), a, 4);
        Assert.Null(s.Fallback);
        // the count was taken: that many link bones, one cell each
        var bones = s.Armature.BoneNodes.Select(b => s.Names.BoneOfJoint[b]).Where(n => n.StartsWith("Track_00_R_L", StringComparison.Ordinal)).ToList();
        Assert.Equal(links, bones.Count);
        var job = Assert.Single(((BlenderVehicleRig.RigState)s.VehicleState).Tracks).Job;
        Assert.Equal(cycles, job.CircuitCycles);
        Assert.Equal(15 * cycles, s.FrameEnd);   // the frames of one loop
        // every link keyed on every frame and back at its own place on the last one: the clip IS one loop
        var loc = s.Actions.Single(x => x.Name == "Spin").Slots.SelectMany(sl => sl.FCurves)
            .Where(fc => fc.Bone.StartsWith("Track_00_R_L", StringComparison.Ordinal) && fc.Prop == "location").ToList();
        Assert.Equal(3 * links, loc.Count);
        Assert.All(loc, fc => { Assert.Equal(15 * cycles + 1, fc.Keys.Count); Assert.Equal(fc.Keys[0].Value, fc.Keys[fc.Keys.Count - 1].Value, 4); });
        // THE BELT MOVES AT THE DIAL'S SPEED. A link bone on a straight run is carried along the path without turning, so over
        // one spin cycle (frame 15) it moves the belt's step exactly: the loop over the hand's cycles. (A link that turns in
        // the cycle - entering or leaving a wheel - is no measure: its bone's head swings about the chord's middle and moves a
        // few percent more or less.) The link that turns least is on a run, or all but: it travels the step to a hundredth.
        double perCycle = job.L / cycles;
        var all = s.Actions.Single(x => x.Name == "Spin").Slots.SelectMany(sl => sl.FCurves).Where(fc => fc.Bone.StartsWith("Track_00_R_L", StringComparison.Ordinal)).ToList();
        var steadiest = all.GroupBy(fc => fc.Bone)
            .Select(g => (turn: g.Where(fc => fc.Prop == "rotation_quaternion").Max(fc => Enumerable.Range(0, 16).Max(f => Math.Abs((double)fc.Keys[f].Value - fc.Keys[0].Value))),
                          travel: Math.Sqrt(g.Where(fc => fc.Prop == "location").Sum(fc => { double dv = (double)fc.Keys[15].Value - fc.Keys[0].Value; return dv * dv; }))))
            .OrderBy(x => x.turn).First();
        Assert.True(steadiest.turn < 0.1, "the fixture: no link stays on a straight run for a spin cycle (the least turn is " + steadiest.turn + ")");
        Assert.InRange(steadiest.travel, 0.99 * perCycle, 1.01 * perCycle);
        // and where 4 n / dial is whole, that step is the dial's quarter links to the digit: dial x (loop / n) / 4
        if (4 * links % dial == 0) Assert.Equal(dial * (job.L / links) / 4.0, perCycle, 9);
    }

    // ---- (b) the fallback: no link of the ground run is covered ----------------------------------------------------------

    /// <summary>THE RULE (vehicle_rig.py, the counted template): the template link comes from the ground run - its whole link
    /// nearest the middle, else its covered one. When the band covers NO link of the ground run, the measured rule's link stands
    /// if the band covers it; and when it does not ("The measured fallback can also have an empty cell. Look for a usable link
    /// elsewhere on the loop"), the link is, of the covered links of the whole loop,
    ///
    ///     min by (not whole, the link's height, the link's number):
    ///     a WHOLE link before one covered in part; of those the LOWEST; of those the FIRST.
    ///
    /// A link is COVERED when the band covers some path sample in every one of its cells, WHOLE when it covers every sample.
    ///
    /// The fixture: a 6 by 2 rectangular path walked from (0, 0) along the ground - 16 long, 512 samples (32 a unit), 16 cells of
    /// one unit, 8 links of two cells. The links and their heights (a cell's height is the middle of its chord; a link's the sum
    /// over its two cells):
    ///
    ///     link 0, 1, 2   the ground run, x 0..2, 2..4, 4..6            0 + 0     = 0
    ///     link 3         up the right side, z 0..2                     0.5 + 1.5 = 2
    ///     link 4, 5, 6   the top run, x 6..4, 4..2, 2..0               2 + 2     = 4
    ///     link 7         down the left side, z 2..0                    1.5 + 0.5 = 2
    ///
    /// The ground run is the links in the lowest tenth of the height range (0.1 x 4 = 0.4): links 0, 1, 2.
    /// The BAIT, in every case: a fine strip over x 2.25..2.75 (twenty faces, all in cell 2). By face count link 1 is the measured
    /// rule's link; its second cell (cell 3, x 3..4) holds nothing, so link 1 is not covered, no link of the ground run is, and
    /// the measured link is no template: the fallback must choose. Left on link 1, the template has no second cell and the
    /// instancing returns nothing.</summary>
    [Fact]
    public void A_ground_run_the_band_does_not_cover_takes_a_whole_link_then_the_lowest_then_the_first()
    {
        var rectangle = Path((0, 0), (6, 0), (6, 2), (0, 2));
        (float x, float z)[] bait = Enumerable.Range(0, 11).Select(i => (2.25f + .05f * i, .15f)).ToArray();
        // strips 0.15 outside the path, in quarter steps
        (float x, float z)[] rightPart = Enumerable.Range(0, 7).Select(i => (6.15f, .25f + .25f * i)).ToArray();    // z 0.25..1.75: link 3 in part
        (float x, float z)[] leftPart = Enumerable.Range(0, 7).Select(i => (-.15f, 1.75f - .25f * i)).ToArray();    // z 1.75..0.25: link 7 in part
        (float x, float z)[] topPart = Enumerable.Range(0, 7).Select(i => (3.75f - .25f * i, 2.15f)).ToArray();     // x 3.75..2.25: link 5 in part
        // the left side from its first sample to its last (z 2 at s = 14 down to z 1/32 at s = 15 31/32): link 7 whole
        (float x, float z)[] leftWhole = Enumerable.Range(0, 8).Select(i => (-.15f, 2f - .25f * i)).Concat(new[] { (-.15f, .03125f) }).ToArray();

        // 1. WHOLE BEFORE PART. Link 3 in part and link 7 whole, both at height 2: by height and number alone link 3 (the earlier)
        //    would be taken; the whole link is.
        Assert.Equal(7, Template(Strip(bait, rightPart, leftWhole), rectangle));
        // 2. THE LOWEST. Link 5 (height 4) and link 7 (height 2), both in part: by number alone link 5 would be taken; the lower
        //    link is.
        Assert.Equal(7, Template(Strip(bait, topPart, leftPart), rectangle));
        // 3. THE FIRST OF EQUALS. Link 3 and link 7, both in part, both at height 2: the earlier.
        Assert.Equal(3, Template(Strip(bait, rightPart, leftPart), rectangle));
        // the three keys together: whole link 7 before the lower-numbered parts 3 and 5
        Assert.Equal(7, Template(Strip(bait, rightPart, topPart, leftWhole), rectangle));

        // THE CONTROLS. (i) The bait alone: nothing on the loop is covered in both cells of a link - no template at all.
        var alone = Strip(bait);
        Assert.Null(BlenderVehicleRig.TreadInstanceLinks(new BlenderRigAnim.SceneObject { Name = "Belt" }, alone, alone, new List<string>(),
            rectangle.pts, rectangle.S, 16, 16, 8, 2, 1, 0, out _, null, counted: true));
        // (ii) It IS the fallback that chose above, not the ground run's own rule: with the bait stretched over both cells of
        // link 1 (x 2.25..3.75) the ground run holds a covered link and takes it, whatever lies whole elsewhere.
        (float x, float z)[] covering = Enumerable.Range(0, 31).Select(i => (2.25f + .05f * i, .15f)).ToArray();
        Assert.Equal(1, Template(Strip(covering, rightPart, leftWhole), rectangle));
        // (iii) and the measured tread (no count) keeps the link with the most faces: there the fallback does not exist. Its
        // template is one cell of a link of one cell - cell 2, the bait's.
        var measured = Strip(bait, rightPart, leftWhole); var log = new List<string>();
        Assert.NotNull(BlenderVehicleRig.TreadInstanceLinks(new BlenderRigAnim.SceneObject { Name = "Belt" }, measured, measured, log,
            rectangle.pts, rectangle.S, 16, 16, 16, 1, 1, 0, out _, null, counted: false));
        Assert.Contains(log, l => l.Contains("each a copy of link 2;"));
    }

    // ---- (c) the completeness check --------------------------------------------------------------------------------------

    /// <summary>THE RULE (vehicle_rig.py: `if not _instanced_cells or (_counted and len(set(_instanced_cells)) != _NC)`): a
    /// counted tread's copies must land in EVERY cell of the loop, or the tread is refused - "an incomplete rigid-link template".
    /// A link whose template lacks one of its cells would rig a band with every second cell missing, and its bones would hold no
    /// vertex (the game drops such bones and every index above them shifts).
    ///
    /// The fixture: the rectangle of (b), 8 links of two cells. One strip from x = 2 to x = 2.99, a hundredth short of cell 3
    /// (x 3..4). The path has a sample every 1/32 = 0.03125: the vertex at 2.99 lies 0.01 from the sample at 3.0 and 0.02125
    /// from the one at 2.96875, so it projects to s = 3.0 - the first sample of cell 3. Link 1 (cells 2 and 3) therefore counts as
    /// COVERED in both cells, it is the ground run's only covered link, and it is the template. But the band as modelled holds
    /// nothing between the ends of cell 3: the cut finds no face there, the copies land in cells 0, 2, 4 .. 14 - 8 cells of the
    /// 16 - and the tread must be refused, not returned half filled.</summary>
    [Fact]
    public void A_counted_template_that_misses_one_of_its_cells_is_refused_not_returned_half_filled()
    {
        var rectangle = Path((0, 0), (6, 0), (6, 2), (0, 2));
        var shortBand = Strip(new[] { (2f, .15f), (2.25f, .15f), (2.5f, .15f), (2.75f, .15f), (2.99f, .15f) });
        var log = new List<string>();
        var refused = BlenderVehicleRig.TreadInstanceLinks(new BlenderRigAnim.SceneObject { Name = "Belt" }, shortBand, shortBand, log,
            rectangle.pts, rectangle.S, 16, 16, 8, 2, 1, 0, out _, null, counted: true);
        // the fixture is what the comment says: the first cell of link 1 WAS cut (cell 2), and no cell after it
        Assert.Contains(log, l => l.StartsWith("VEHICLE tread 'Belt' rigid template cell 2: 8 face(s) cut from the band at the cell's ends", StringComparison.Ordinal));
        Assert.DoesNotContain(log, l => l.Contains("rigid template cell 3:"));
        Assert.Null(refused);
        Assert.DoesNotContain(log, l => l.Contains("RIGID LINKS instanced"));

        // THE CONTROL: the same strip one hundredth PAST the cell's end (x = 3.01) has a sliver inside cell 3; both cells are cut,
        // every one of the 16 cells gets its copy and the tread is instanced.
        var longBand = Strip(new[] { (2f, .15f), (2.25f, .15f), (2.5f, .15f), (2.75f, .15f), (3.01f, .15f) });
        var log2 = new List<string>();
        var made = BlenderVehicleRig.TreadInstanceLinks(new BlenderRigAnim.SceneObject { Name = "Belt" }, longBand, longBand, log2,
            rectangle.pts, rectangle.S, 16, 16, 8, 2, 1, 0, out int[] cells, null, counted: true);
        Assert.True(made != null, "the control was refused: " + string.Join(" | ", log2));
        Assert.Equal(Enumerable.Range(0, 16), cells.Distinct().OrderBy(c => c));
        Assert.Contains(log2, l => l.Contains("RIGID LINKS instanced: 8 link(s) x 2 cell(s), each a copy of link 1;"));
    }

    /// <summary>And the refusal reaches the user as the script's own death, in its words: a track whose band is a scrap under the
    /// middle of the ground run (0.6 long on a loop of about 9), asked for 4 links of 4 cells. A link is a quarter of the loop;
    /// the scrap covers a fraction of one, so no link is covered in all of its cells and there is no template. Stage 3 dies with
    /// "an incomplete rigid-link template" - not with the measured tread's "an empty" one, and not by rigging the scrap.</summary>
    [Fact]
    public void A_counted_tread_without_a_complete_template_dies_with_the_incomplete_template_message()
    {
        var m = Tracked();
        var pts = new List<float>(); var idx = new List<int>();
        for (int i = 0; i <= 6; i++) foreach (float w in new[] { 1.15f, 1.35f }) pts.AddRange(new[] { -.3f + .1f * i, -.35f, w });
        for (int i = 0; i < 6; i++) { int q = 2 * i; idx.AddRange(new[] { q, q + 2, q + 1, q + 1, q + 2, q + 3 }); }
        var belt = m.Meshes.Single(me => me.Name == "Belt").Primitives[0]; belt.Positions = pts.ToArray(); belt.Indices = idx.ToArray();
        var a = Args(new[] { "treadmode=links", "treadlinks=4" }, wheelNames: "W0;W1;W2;W3"); Mark(a, "tracks", "Belt");
        var s = BlenderVehicleRig.RunStage1(m, a); BlenderVehicleRig.RunStage2(s, a); BlenderVehicleRig.RunStage3(s, a);
        Assert.Null(s.Fallback);
        Assert.Equal("RuntimeError: tread 'Belt' has an incomplete rigid-link template. Check the band geometry, lower Tread detail, or use Conveyor.", s.Dies);
        Assert.Contains("VEHICLE ERROR: tread 'Belt' has an incomplete rigid-link template. Check the band geometry, lower Tread detail, or use Conveyor.", s.Logs3);
        Assert.DoesNotContain(s.Logs3, l => l.Contains("RIGID LINKS instanced"));
    }

    // ---- the fixtures ------------------------------------------------------------------------------------------------------

    /// <summary>The template link a counted cut of `band` takes on `p`: 16 cells, 8 links of two cells, no cut phase.</summary>
    static int Template(BlenderRigAnim.MeshData band, (float[][] pts, double[] S) p)
    {
        var log = new List<string>();
        var m = BlenderVehicleRig.TreadInstanceLinks(new BlenderRigAnim.SceneObject { Name = "Belt" }, band, band, log, p.pts, p.S, p.S[512], 16, 8, 2, p.S[512] / 16, 0, out int[] cells, null, 0.0, true);
        Assert.True(m != null, "no template: " + string.Join(" | ", log));
        Assert.Equal(16, cells.Distinct().Count());   // every cell of the loop got its copy
        return int.Parse(System.Text.RegularExpressions.Regex.Match(log.Single(l => l.Contains("RIGID LINKS instanced")), @"each a copy of link (\d+);").Groups[1].Value);
    }

    /// <summary>A closed path through corner points (x, z), 512 samples at equal steps, and the samples' distances (513: the last
    /// is the loop's length) - as the tread step hands them to the instancing.</summary>
    static (float[][] pts, double[] S) Path(params (float x, float z)[] corners)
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

    /// <summary>Strips of shared vertices, one unit wide (y 0..1), along the given stations (x, z): two triangles between
    /// neighbouring stations.</summary>
    static BlenderRigAnim.MeshData Strip(params (float x, float z)[][] runs)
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

    /// <summary>VehicleRigTreadTests' vehicle: a hull, two wheels of 0.8 on the belt's side at x = +-1.6, two of 0.6 on the other,
    /// and a belt of 8 vertices (4 long, 0.1 high) - no link pitch, so a count is what cuts it.</summary>
    static HafModel Tracked()
    {
        var m = new HafModel { Scene = 0 }; m.Scenes.Add(new HafScene());
        Box(m, "Hull", 0, 0, 0, 3, 2, 2);
        Box(m, "W0", 1.6f, 0, 1.2f, .8f, .8f, .25f); Box(m, "W1", -1.6f, 0, 1.2f, .8f, .8f, .25f);
        Box(m, "W2", 1.6f, 0, -1.2f, .6f, .6f, .25f); Box(m, "W3", -1.6f, 0, -1.2f, .6f, .6f, .25f);
        Box(m, "Belt", 0, -.3f, 1.25f, 4, .1f, .2f);
        return m;
    }

    static BlenderRigAnim.Stage1 Stages(HafModel m, BlenderVehicleRig.Args a, int upTo)
    {
        var s = BlenderVehicleRig.RunStage1(m, a); BlenderVehicleRig.RunStage2(s, a);
        if (upTo >= 3) BlenderVehicleRig.RunStage3(s, a);
        if (upTo >= 4) BlenderVehicleRig.RunStage4(s, a);
        Assert.Null(s.Dies); return s;
    }

    /// <summary>The script's arguments: 15 frames a spin cycle (argv[7]), -360 degrees (argv[8]), no rock, no rowing; `dial` is
    /// the tread speed dial (argv[12]), `detail` the cells per link (argv[15]).</summary>
    static BlenderVehicleRig.Args Args(string[] tags, string wheelNames = "", string detail = "", string dial = "")
    {
        var argv = Enumerable.Repeat("", 76).ToList(); argv[0] = "rig"; argv[1] = "scene.glb"; argv[2] = "out.glb"; argv[7] = "15"; argv[8] = "-360"; argv[17] = "0"; argv[21] = "0";
        argv[4] = wheelNames;
        if (dial != "") argv[12] = dial;
        if (detail != "") argv[15] = detail;
        argv.AddRange(tags);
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
