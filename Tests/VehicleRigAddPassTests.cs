using System;
using System.Collections.Generic;
using System.Linq;
using Xunit;

/// <summary>The ADD pass (2026-12-02: a weld tier's reduce dial below zero adds vertices and rounds the part) as the C# models it -
/// BlenderVehicleRig.PyDial / AddAngle / AddPlan / AddPass. The parity drill holds these to Blender's own run of vehicle_rig.py,
/// bit for bit, on the fx_a_ fixtures; the tests here hold what the pass DECIDES on shapes a unit test can hold (the same shapes
/// Tests/test_vehicle_rig_math.py puts to the script's _add_plan).</summary>
public class VehicleRigAddPassTests
{
    static List<string> Argv(Dictionary<int, string> overrides = null, params string[] tags)
    {
        var argv = Enumerable.Repeat("", 76).ToList();
        argv[0] = "rig"; argv[1] = "D:/m/a.glb"; argv[2] = "D:/m/a_Spin.glb"; argv[6] = "AUTO"; argv[7] = "15"; argv[8] = "-360";
        if (overrides != null) foreach (var kv in overrides) argv[kv.Key] = kv.Value;
        argv.AddRange(tags);
        return argv;
    }

    [Fact]
    public void A_weld_dial_reads_minus_100_to_95_and_a_rope_dial_stops_at_zero()
    {
        Assert.Equal(-50.0, BlenderVehicleRig.PyDial(-50.0)); Assert.Equal(-100.0, BlenderVehicleRig.PyDial(-400.0)); Assert.Equal(-100.0, BlenderVehicleRig.PyDial(-100.5));   // the dial's end: at most twice the vertices
        Assert.Equal(-100.0, BlenderVehicleRig.PyDial(double.NegativeInfinity)); Assert.Equal(95.0, BlenderVehicleRig.PyDial(120.0));
        Assert.Equal(95.0, BlenderVehicleRig.PyDial(double.PositiveInfinity));
        Assert.Equal(0.0, BlenderVehicleRig.PyDial(double.NaN));   // max(-100.0, nan) alone would be -100: a whole ADD pass from a typo
        // the positional dials: rigging (argv[50]) is a rope tier, the nine others weld
        var a = BlenderVehicleRig.ParseArgs(Argv(new Dictionary<int, string> { [50] = "-50", [52] = "-50", [54] = "-400", [61] = "-0.5", [62] = "nan", [64] = "-inf", [65] = "-12.5", [67] = "-300", [68] = "-1", [70] = "40" }));
        Assert.Null(a.NamesDie);
        Assert.Equal(0.0, a.Reduce["rigging"]); Assert.Equal(-50.0, a.Reduce["structure"]); Assert.Equal(-100.0, a.Reduce["bodies"]); Assert.Equal(-0.5, a.Reduce["oars"]);
        Assert.Equal(0.0, a.Reduce["sails"]); Assert.Equal(-100.0, a.Reduce["rudders"]); Assert.Equal(-12.5, a.Reduce["wheels"]); Assert.Equal(-100.0, a.Reduce["flip"]);
        Assert.Equal(-1.0, a.Reduce["preserve"]); Assert.Equal(40.0, a.Reduce["detail"]);
        // the tags: shroud, railing and chain are rope tiers; default, gun, turret, window, deck and secondaries weld
        var b = BlenderVehicleRig.ParseArgs(Argv(null, "defaultreduce=|-60", "shroudreduce=|-5", "gunreduce=-20", "turretreduce=-450", "windowreduce=|-3", "railingreduce=|-61.5", "chainreduce=|-88", "deckreduce=|-150", "secondariesreduce=|-40"));
        Assert.Null(b.TagError);
        Assert.Equal(-60.0, b.Reduce["default"]); Assert.Equal(0.0, b.Reduce["shroud"]); Assert.Equal(-20.0, b.Reduce["guns"]); Assert.Equal(-100.0, b.Reduce["turrets"]);
        Assert.Equal(-3.0, b.Reduce["window"]); Assert.Equal(0.0, b.Reduce["railing"]); Assert.Equal(0.0, b.Reduce["chain"]); Assert.Equal(-100.0, b.Reduce["deck"]); Assert.Equal(-40.0, b.Reduce["secondaries"]);
        // a tag's percent that is not finite is still the script's error, negative or not
        Assert.StartsWith("VEHICLE ERROR: malformed turretreduce argument", BlenderVehicleRig.ParseArgs(Argv(null, "turretreduce=-inf")).TagError);
    }

    [Fact]
    public void The_arctangent_follows_atan2_within_1e7()
    {
        double worst = 0.0;
        for (int i = 1; i < 2000; i++)
        {
            double a = Math.PI * i / 2000.0;
            foreach (double r in new[] { 1e-9, 0.37, 1.0, 5e6 })
                worst = Math.Max(worst, Math.Abs(BlenderVehicleRig.AddAngle(r * Math.Sin(a), r * Math.Cos(a)) - a));
        }
        Assert.True(worst < 1e-7, worst.ToString("R"));
        Assert.Equal(0.0, BlenderVehicleRig.AddAngle(0.0, 0.0)); Assert.Equal(0.0, BlenderVehicleRig.AddAngle(0.0, 2.0));
        Assert.Equal(3.141592653589793, BlenderVehicleRig.AddAngle(0.0, -2.0)); Assert.Equal(1.5707963267948966, BlenderVehicleRig.AddAngle(1.0, 0.0));
        // the script's own values (python: _add_angle(1.0, 1.0), _add_angle(0.3, -0.7)), to the bit: the two sides share the
        // arithmetic, not a C runtime (math.atan2(0.3, -0.7) is 2.7367008673047097)
        Assert.Equal(BitConverter.DoubleToInt64Bits(0.7853981634), BitConverter.DoubleToInt64Bits(BlenderVehicleRig.AddAngle(1.0, 1.0)));
        Assert.Equal(BitConverter.DoubleToInt64Bits(2.736700864583387), BitConverter.DoubleToInt64Bits(BlenderVehicleRig.AddAngle(0.3, -0.7)));
    }

    /// <summary>An open tube of n flat sides, radius 1 and height 1: the vertices, the triangles, and the edges in the order the
    /// corners first name them with each edge's faces (as the Python test builds them).</summary>
    static void Tube(int n, out double[] P, out int[] FV, out int[] EV, out int[] EFn, out int[] EF1, out int[] EF2)
    {
        var p = new List<double>();
        for (int z = 0; z < 2; z++) for (int i = 0; i < n; i++) { p.Add(Math.Cos(2 * Math.PI * i / n)); p.Add(Math.Sin(2 * Math.PI * i / n)); p.Add(z); }
        var fv = new List<int>();
        for (int i = 0; i < n; i++) { int j = (i + 1) % n; fv.AddRange(new[] { i, j, n + j, i, n + j, n + i }); }
        P = p.ToArray(); FV = fv.ToArray();
        Edges(FV, out EV, out EFn, out EF1, out EF2);
    }

    static void Edges(int[] FV, out int[] EV, out int[] EFn, out int[] EF1, out int[] EF2)
    {
        var ev = new List<int>(); var faces = new List<List<int>>(); var index = new Dictionary<(int, int), int>();
        for (int f = 0; f < FV.Length / 3; f++)
            for (int k = 0; k < 3; k++)
            {
                int a = FV[3 * f + k], b = FV[3 * f + (k + 1) % 3]; var key = (Math.Min(a, b), Math.Max(a, b));
                if (!index.TryGetValue(key, out int e)) { e = faces.Count; index[key] = e; ev.Add(a); ev.Add(b); faces.Add(new List<int>()); }
                faces[e].Add(f);
            }
        EV = ev.ToArray(); EFn = faces.Select(x => x.Count).ToArray();
        EF1 = faces.Select(x => x.Count > 0 ? x[0] : -1).ToArray(); EF2 = faces.Select(x => x.Count > 1 ? x[1] : -1).ToArray();
    }

    static bool[] All(int n, bool v) => Enumerable.Repeat(v, n).ToArray();

    [Fact]
    public void An_eight_sided_tube_is_rounded_whole_or_not_at_all()
    {
        Tube(8, out var P, out var FV, out var EV, out var EFn, out var EF1, out var EF2);
        int ne = EFn.Length;
        var take = BlenderVehicleRig.AddPlan(P, FV, EV, EFn, EF1, EF2, All(ne, true), true, 1000, 1e-4, out var hard, out var mid);
        var rims = Enumerable.Range(0, ne).Where(e => EFn[e] == 1).ToList();
        var uprights = Enumerable.Range(0, ne).Where(e => Math.Abs(EV[2 * e] - EV[2 * e + 1]) == 8).ToList();
        var diagonals = Enumerable.Range(0, ne).Where(e => !rims.Contains(e) && !uprights.Contains(e)).ToList();
        Assert.Equal((16, 8, 8), (rims.Count, uprights.Count, diagonals.Count));
        Assert.Equal(rims.Concat(diagonals).OrderBy(x => x), take);   // ascending: the operator's own order
        foreach (int e in uprights) Assert.Equal(0, hard[e]);        // 45 degrees between two sides: smooth, and straight along the axis
        foreach (int e in rims)
        {
            Assert.Equal(-1, hard[e]);                                // one face: an open border, no verdict to write
            double r = Math.Sqrt(mid[3 * e] * mid[3 * e] + mid[3 * e + 1] * mid[3 * e + 1]);
            Assert.InRange(r, 0.99, 1.0005);                          // the chord's middle is at 0.9239
            Assert.True(mid[3 * e + 2] == 0.0 || mid[3 * e + 2] == 1.0);
        }
        foreach (int e in diagonals)
        {
            Assert.Equal(0, hard[e]);
            Assert.InRange(Math.Sqrt(mid[3 * e] * mid[3 * e] + mid[3 * e + 1] * mid[3 * e + 1]), 0.99, 1.0005);
            Assert.InRange(mid[3 * e + 2], 0.5 - 1e-12, 0.5 + 1e-12);
        }
        // a dial with three vertices left rounds nothing: three sides of eight would be a dent, not a rounder funnel
        foreach (int budget in new[] { 0, 3, 23 })
            Assert.Empty(BlenderVehicleRig.AddPlan(P, FV, EV, EFn, EF1, EF2, All(ne, true), true, budget, 1e-4, out _, out _));
        Assert.Equal(24, BlenderVehicleRig.AddPlan(P, FV, EV, EFn, EF1, EF2, All(ne, true), true, 24, 1e-4, out _, out _).Count);
        // a later pass reads the smooth flags instead of measuring: every edge hard = eight flat panels, only the outline rounds
        var again = BlenderVehicleRig.AddPlan(P, FV, EV, EFn, EF1, EF2, All(ne, false), false, 1000, 1e-4, out var hard2, out _);
        Assert.Null(hard2);
        Assert.Equal(rims, again);
    }

    [Fact]
    public void A_regular_dome_takes_whole_rings_when_the_pass_may_relax()
    {
        // 3 rings of 8 panels and an apex, welded: 25 vertices, 64 edges in eight classes of 8. "Down to half the threshold" makes
        // one group of the five most bent classes: 40 edges or nothing. A pass that may relax groups within 25 %, then 10 %.
        int n = 8; var P = new List<double>();
        for (int k = 0; k < 3; k++)
        {
            double a = 30.0 * k * Math.PI / 180.0;
            for (int i = 0; i < n; i++) { P.Add(Math.Cos(a) * Math.Cos(2 * Math.PI * i / n)); P.Add(Math.Cos(a) * Math.Sin(2 * Math.PI * i / n)); P.Add(Math.Sin(a)); }
        }
        P.AddRange(new[] { 0.0, 0.0, 1.0 });
        var FV = new List<int>();
        for (int k = 0; k < 2; k++)
            for (int i = 0; i < n; i++) { int j = (i + 1) % n; FV.AddRange(new[] { k * n + i, k * n + j, (k + 1) * n + j, k * n + i, (k + 1) * n + j, (k + 1) * n + i }); }
        for (int i = 0; i < n; i++) FV.AddRange(new[] { 2 * n + i, 2 * n + (i + 1) % n, 3 * n });
        Edges(FV.ToArray(), out var EV, out var EFn, out var EF1, out var EF2);
        string Class(int e)
        {
            int a = EV[2 * e], b = EV[2 * e + 1];
            if (Math.Max(a, b) == 3 * n) return "spoke";
            if (a / n == b / n) return "ring" + a / n;
            return (a % n == b % n ? "up" : "diag") + Math.Min(a / n, b / n);
        }
        string Plan(int budget, bool relax) => string.Join(" ", BlenderVehicleRig.AddPlan(P.ToArray(), FV.ToArray(), EV, EFn, EF1, EF2, All(EFn.Length, true), true, budget, 1e-4, out _, out _, relax)
            .GroupBy(Class).OrderBy(g => g.Key, StringComparer.Ordinal).Select(g => g.Key + ":" + g.Count()));
        foreach (int budget in new[] { 8, 16, 25, 33, 39 }) Assert.Equal("", Plan(budget, false));
        Assert.Equal("diag0:8 diag1:8 ring0:8 ring1:8 spoke:8", Plan(40, false));
        Assert.Equal("", Plan(8, true));                          // the two most bent classes are 3 % apart: 16 or nothing
        Assert.Equal("diag0:8 ring0:8", Plan(16, true));
        Assert.Equal("diag0:8 diag1:8 ring0:8", Plan(25, true));
        Assert.Equal("diag0:8 diag1:8 ring0:8 ring1:8", Plan(33, true));
        Assert.Equal(Plan(40, false), Plan(40, true));            // where the first grouping fits, relaxing changes nothing
        // the eight-sided tube's rim and diagonals are 5 % apart: still 24 or nothing, relaxed or not
        Tube(8, out var tp, out var tf, out var tev, out var tn, out var t1, out var t2);
        Assert.Empty(BlenderVehicleRig.AddPlan(tp, tf, tev, tn, t1, t2, All(tn.Length, true), true, 23, 1e-4, out _, out _, true));
    }

    [Fact]
    public void A_box_keeps_its_edges_and_gains_nothing()
    {
        var P = new List<double>();
        for (int z = 0; z < 2; z++) for (int y = 0; y < 2; y++) for (int x = 0; x < 2; x++) { P.Add(x); P.Add(y); P.Add(z); }
        var quads = new[] { (0, 2, 3, 1), (4, 5, 7, 6), (0, 1, 5, 4), (2, 6, 7, 3), (0, 4, 6, 2), (1, 3, 7, 5) };
        var FV = new List<int>();
        foreach (var (a, b, c, d) in quads) FV.AddRange(new[] { a, b, c, a, c, d });
        Edges(FV.ToArray(), out var EV, out var EFn, out var EF1, out var EF2);
        var take = BlenderVehicleRig.AddPlan(P.ToArray(), FV.ToArray(), EV, EFn, EF1, EF2, All(EFn.Length, true), true, 1000, 1e-4, out var hard, out _);
        Assert.Empty(take);
        Assert.Equal(12, hard.Count(h => h == 1));   // the box's edges, 90 degrees
        Assert.Equal(6, hard.Count(h => h == 0));    // the six diagonals, flat
    }

    [Fact]
    public void An_outline_rounds_through_a_shallow_turn_and_keeps_a_corner()
    {
        // a flat fan of eight triangles: the rim turns 45 degrees at every vertex - an outline, rounded; the spokes are flat
        var P = new List<double> { 0, 0, 0 };
        for (int i = 0; i < 8; i++) { P.Add(Math.Cos(Math.PI * i / 4)); P.Add(Math.Sin(Math.PI * i / 4)); P.Add(0); }
        var FV = new List<int>();
        for (int i = 0; i < 8; i++) FV.AddRange(new[] { 0, 1 + i, 1 + (i + 1) % 8 });
        Edges(FV.ToArray(), out var EV, out var EFn, out var EF1, out var EF2);
        var take = BlenderVehicleRig.AddPlan(P.ToArray(), FV.ToArray(), EV, EFn, EF1, EF2, All(EFn.Length, true), true, 1000, 1e-4, out _, out var mid);
        Assert.Equal(Enumerable.Range(0, EFn.Length).Where(e => EFn[e] == 1), take);
        foreach (int e in take) { Assert.True(Math.Sqrt(mid[3 * e] * mid[3 * e] + mid[3 * e + 1] * mid[3 * e + 1]) > 0.99); Assert.Equal(0.0, mid[3 * e + 2]); }
        // a flat square of two triangles: every corner of its outline turns 90 degrees - kept, and nothing to add
        var sq = new double[] { 0, 0, 0, 1, 0, 0, 1, 1, 0, 0, 1, 0 }; var sf = new[] { 0, 1, 2, 0, 2, 3 };
        Edges(sf, out EV, out EFn, out EF1, out EF2);
        Assert.Empty(BlenderVehicleRig.AddPlan(sq, sf, EV, EFn, EF1, EF2, All(EFn.Length, true), true, 1000, 1e-4, out _, out _));
    }

    /// <summary>A welded dome as a stage mesh: 3 rings of n flat panels and an apex, radius 1 (25 vertices at n = 8).</summary>
    static BlenderRigAnim.MeshData DomeMesh(int n = 8)
    {
        var P = new List<float>();
        for (int k = 0; k < 3; k++)
        {
            double a = 30.0 * k * Math.PI / 180.0;
            for (int i = 0; i < n; i++) { P.Add((float)(Math.Cos(a) * Math.Cos(2 * Math.PI * i / n))); P.Add((float)(Math.Cos(a) * Math.Sin(2 * Math.PI * i / n))); P.Add((float)Math.Sin(a)); }
        }
        P.AddRange(new[] { 0f, 0f, 1f });
        var FV = new List<int>();
        for (int k = 0; k < 2; k++)
            for (int i = 0; i < n; i++) { int j = (i + 1) % n; FV.AddRange(new[] { k * n + i, k * n + j, (k + 1) * n + j, k * n + i, (k + 1) * n + j, (k + 1) * n + i }); }
        for (int i = 0; i < n; i++) FV.AddRange(new[] { 2 * n + i, 2 * n + (i + 1) % n, 3 * n });
        Edges(FV.ToArray(), out var EV, out _, out _, out _);
        return new BlenderRigAnim.MeshData { Vertices = 3 * n + 1, Positions = P.ToArray(), Faces = FV.ToArray(), FaceMaterial = new int[FV.Count / 3], FaceSharp = new bool[FV.Count / 3], Edges = EV };
    }

    [Theory]
    [InlineData(-1.0)]
    [InlineData(-25.0)]
    [InlineData(-100.0)]
    public void A_closed_dome_stays_closed_with_consistent_winding_after_smoothing(double dial)
    {
        var d = DomeMesh();
        int centre = d.Vertices++;
        d.Positions = d.Positions.Concat(new[] { 0f, 0f, 0f }).ToArray();
        var faces = d.Faces.ToList();
        for (int i = 0; i < 8; i++) faces.AddRange(new[] { centre, (i + 1) % 8, i });
        d.Faces = faces.ToArray(); d.FaceMaterial = new int[faces.Count / 3]; d.FaceSharp = new bool[faces.Count / 3];
        Edges(d.Faces, out d.Edges, out _, out _, out _);
        var o = new BlenderRigAnim.SceneObject { Name = "Closed dome", Type = "MESH", Mesh = d };
        BlenderVehicleRig.AddVertices(o, dial, out int v0, out int v1, out int target, null);
        if (dial == -100.0) Assert.True(v1 > v0);
        Assert.InRange(v1, v0, target);

        // A boundary or a same-direction pair exposes a hole or a flipped face, even when both backends agree on it.
        var uses = new Dictionary<(int, int), (int count, int winding)>();
        d = o.Mesh;
        for (int f = 0; f < d.Faces.Length; f += 3)
        {
            int a = d.Faces[f], b = d.Faces[f + 1], c = d.Faces[f + 2];
            double ax = d.Positions[3 * b] - d.Positions[3 * a], ay = d.Positions[3 * b + 1] - d.Positions[3 * a + 1], az = d.Positions[3 * b + 2] - d.Positions[3 * a + 2];
            double bx = d.Positions[3 * c] - d.Positions[3 * a], by = d.Positions[3 * c + 1] - d.Positions[3 * a + 1], bz = d.Positions[3 * c + 2] - d.Positions[3 * a + 2];
            double nx = ay * bz - az * by, ny = az * bx - ax * bz, nz = ax * by - ay * bx;
            Assert.True(nx * nx + ny * ny + nz * nz > 1e-12, "a degenerate triangle after smoothing");
            for (int k = 0; k < 3; k++)
            {
                int u = d.Faces[f + k], v = d.Faces[f + (k + 1) % 3];
                var key = (Math.Min(u, v), Math.Max(u, v));
                uses.TryGetValue(key, out var use);
                uses[key] = (use.count + 1, use.winding + (u < v ? 1 : -1));
            }
        }
        Assert.All(uses.Values, use => Assert.Equal((2, 0), use));
    }

    [Fact]
    public void A_dial_nearly_spent_is_left_alone_and_a_dial_too_small_still_marks_the_hard_edges()
    {
        // (AddVertices takes the dial as it is given - the parsers stop it at -100 - so the deeper dials here show the rule on a
        // mesh small enough to count by hand.)
        // the regular dome at -150: 37 vertices to spend. The first pass may relax (the whole dial is unspent) and takes four
        // whole rings, 32. Five are left, less than a quarter of 37: the part is left as it is. A relaxed second pass would
        // put those five into PART of a ring (the cut dome's rings no longer agree to the last bit) - the crease this rule is for.
        var o = new BlenderRigAnim.SceneObject { Name = "Dome", Type = "MESH", Mesh = DomeMesh() };
        BlenderVehicleRig.AddVertices(o, -150.0, out int v0, out int v1, out int target, null);
        Assert.Equal((25, 57, 62), (v0, v1, target));
        Assert.Equal(57, o.Mesh.Vertices); Assert.DoesNotContain(true, o.Mesh.FaceSharp);
        var d = DomeMesh(); Assert.Equal(32, BlenderVehicleRig.AddPass(ref d, true, 37, 2e-4, true));
        var strict = d; Assert.Equal(0, BlenderVehicleRig.AddPass(ref strict, false, 5, 2e-4, false));
        var relaxed = d; Assert.Equal(5, BlenderVehicleRig.AddPass(ref relaxed, false, 5, 2e-4, true));   // what relaxing to the end would add
        // -180: 45 to spend, the first grouping fits at once (40), and the 5 left are again under a quarter
        o = new BlenderRigAnim.SceneObject { Name = "Dome", Type = "MESH", Mesh = DomeMesh() };
        BlenderVehicleRig.AddVertices(o, -180.0, out v0, out v1, out target, null);
        Assert.Equal((25, 65, 70), (v0, v1, target));
        // -100: 25 to spend, three whole rings (24) in the relaxed first pass
        o = new BlenderRigAnim.SceneObject { Name = "Dome", Type = "MESH", Mesh = DomeMesh() };
        BlenderVehicleRig.AddVertices(o, -100.0, out v0, out v1, out target, null);
        Assert.Equal((25, 49, 50), (v0, v1, target));
        // a four-sided tube at -1: 8 vertices, a target of 8, nothing to spend - the first pass still runs, so the four
        // uprights (90 degrees) are hard under the smooth faces instead of the whole part shading round
        o = new BlenderRigAnim.SceneObject { Name = "Box", Type = "MESH", Mesh = TubeMesh(4) };
        BlenderVehicleRig.AddVertices(o, -1.0, out v0, out v1, out target, null);
        Assert.Equal((8, 8, 8), (v0, v1, target));
        Assert.NotNull(o.Mesh.EdgeSharp); Assert.Equal(4, o.Mesh.EdgeSharp.Count(x => x)); Assert.DoesNotContain(true, o.Mesh.FaceSharp);
        // the weld distance is 1e-5 of the part's largest extent (2 here): an apex twin 1e-5 away is the apex, one 1e-4 away is not
        foreach (var (gap, welded) in new[] { (1e-5f, 25), (1e-4f, 26) })
        {
            var m = DomeMesh(); m.Positions = m.Positions.Concat(new[] { 0f, 0f, 1f + gap }).ToArray(); m.Vertices = 26;
            m.Faces[m.Faces.Length - 1] = 25;   // the last panel's apex corner
            Edges(m.Faces, out var ev, out _, out _, out _); m.Edges = ev;
            o = new BlenderRigAnim.SceneObject { Name = "Dome", Type = "MESH", Mesh = m };
            BlenderVehicleRig.AddVertices(o, -1.0, out v0, out v1, out target, null);
            Assert.Equal(welded, v0);
        }
        // the file's custom normals are dropped with the first step
        var withNormals = TubeMesh(8); withNormals.CustomNormal = new short[2 * withNormals.Faces.Length];
        o = new BlenderRigAnim.SceneObject { Name = "Tube", Type = "MESH", Mesh = withNormals };
        BlenderVehicleRig.AddVertices(o, -150.0, out v0, out v1, out target, null);
        Assert.Equal((16, 40, 40), (v0, v1, target)); Assert.Null(o.Mesh.CustomNormal); Assert.NotNull(withNormals.CustomNormal);
    }

    [Fact]
    public void A_dial_too_small_is_told_the_smallest_step_and_the_dial_it_needs()
    {
        Tube(8, out var P, out var FV, out var EV, out var EFn, out var EF1, out var EF2);
        foreach (int budget in new[] { 0, 8, 23 })
        {
            Assert.Empty(BlenderVehicleRig.AddPlan(P, FV, EV, EFn, EF1, EF2, All(EFn.Length, true), true, budget, 1e-4, out _, out _, out int need, true));
            Assert.Equal(24, need);
        }
        BlenderVehicleRig.AddPlan(P, FV, EV, EFn, EF1, EF2, All(EFn.Length, true), true, 24, 1e-4, out _, out _, out int none, true);
        Assert.Equal(0, none);                                         // it fits: no step to name
        Assert.Equal(0, BlenderVehicleRig.AddDialFor(16, 24));         // 16 welded vertices, 24 more: -150 %, past the dial's end at -100
        Assert.Equal(25, BlenderVehicleRig.AddDialFor(33, 8));
        foreach (var (v0, need) in new[] { (25, 16), (33, 8), (1722, 1), (7, 3), (1000, 999), (1000, 1000), (16, 16) })
        {
            int p = BlenderVehicleRig.AddDialFor(v0, need);
            Assert.InRange(p, 1, 100);
            Assert.True((int)(v0 * (1.0 - (-p) / 100.0)) - v0 >= need);
            if (p > 1) Assert.True((int)(v0 * (1.0 - (-(p - 1)) / 100.0)) - v0 < need);
        }
        Assert.Equal(0, BlenderVehicleRig.AddDialFor(1000, 1001));     // more than -100 % gives
        // through the part's own entry: the tube at -50 has 8 to spend, the step is 24; a box has nothing to round
        var o = new BlenderRigAnim.SceneObject { Name = "Tube", Type = "MESH", Mesh = TubeMesh(8) };
        BlenderVehicleRig.AddVertices(o, -50.0, out int a0, out int a1, out int target, out int step, null);
        Assert.Equal((16, 16, 24, 24), (a0, a1, target, step));
        o = new BlenderRigAnim.SceneObject { Name = "Box", Type = "MESH", Mesh = TubeMesh(4) };
        BlenderVehicleRig.AddVertices(o, -100.0, out a0, out a1, out target, out step, null);
        Assert.Equal((8, 8, 0), (a0, a1, step));                       // four flat sides, square rims: every turn a corner, nothing to round and no step to name
    }

    /// <summary>tools/vehiclerig-drill/vehiclerig_fixtures.py's dome_needle: ring 1's first vertex twice, 0.001 apart, a sliver below
    /// and above; and a flat 10 x 10 sheet under the dome in the same mesh, whose vertices give a dial of -100 room for every edge.</summary>
    static BlenderRigAnim.MeshData DomeNeedleMesh()
    {
        int n = 8; var P = new List<float>();
        for (int k = 0; k < 3; k++)
        {
            double a = 30.0 * k * Math.PI / 180.0;
            for (int i = 0; i < n; i++) { P.Add((float)(Math.Cos(a) * Math.Cos(2 * Math.PI * i / n))); P.Add((float)Math.Sin(a)); P.Add((float)(Math.Cos(a) * Math.Sin(2 * Math.PI * i / n))); }
        }
        int apex = 3 * n; P.AddRange(new[] { 0f, 1f, 0f });
        int q = n, x = 3 * n + 1; P.AddRange(new[] { P[3 * q], P[3 * q + 1], P[3 * q + 2] + 0.001f });
        var idx = new List<int>();
        for (int k = 0; k < 2; k++)
            for (int i = 0; i < n; i++)
            {
                int a = k * n + i, b = k * n + (i + 1) % n, c = (k + 1) * n + (i + 1) % n, d = (k + 1) * n + i;
                if (i == 0) { if (k == 0) d = x; else a = x; }
                idx.AddRange(new[] { a, c, b, a, d, c });
            }
        for (int i = 0; i < n; i++) idx.AddRange(new[] { 2 * n + i, apex, 2 * n + (i + 1) % n });
        idx.AddRange(new[] { 0, q, x, q, 2 * n, x });
        int ballast = 10, first = P.Count / 3;
        for (int j = 0; j < ballast; j++)
            for (int i = 0; i < ballast; i++) P.AddRange(new[] { (float)(-1.0 + 2.0 * i / (ballast - 1)), -0.5f, (float)(-1.0 + 2.0 * j / (ballast - 1)) });
        for (int j = 0; j < ballast - 1; j++)
            for (int i = 0; i < ballast - 1; i++) { int a = first + j * ballast + i; idx.AddRange(new[] { a, a + ballast, a + ballast + 1, a, a + ballast + 1, a + 1 }); }
        Edges(idx.ToArray(), out var EV, out _, out _, out _);
        return new BlenderRigAnim.MeshData { Vertices = P.Count / 3, Positions = P.ToArray(), Faces = idx.ToArray(), FaceMaterial = new int[idx.Count / 3], FaceSharp = new bool[idx.Count / 3], Edges = EV };
    }

    [Fact]
    public void A_needle_face_and_a_doubled_sheet_reach_the_fills_no_clean_mesh_takes()
    {
        // the needle: a sliver whose two long edges are both cut - two cut edges that parallel count as none, the face is left a
        // pentagon and the n-gon triangulation finishes it. Every face a triangle afterwards, every position finite.
        BlenderVehicleRig.AddCensus = new int[BlenderSubdivide.CensusSlots];
        try
        {
            var o = new BlenderRigAnim.SceneObject { Name = "Cupola", Type = "MESH", Mesh = DomeNeedleMesh() };
            BlenderVehicleRig.AddVertices(o, -100.0, out int v0, out int v1, out _, null);
            Assert.Equal(126, v0); Assert.True(v1 > v0);   // 26 on the dome, 100 of ballast
            Assert.True(BlenderVehicleRig.AddCensus[BlenderSubdivide.CensusParallel] > 0, string.Join(",", BlenderVehicleRig.AddCensus));
            Assert.Null(o.Mesh.PolyStart); Assert.Equal(0, o.Mesh.Faces.Length % 3);
            Assert.DoesNotContain(o.Mesh.Positions, p => float.IsNaN(p) || float.IsInfinity(p));
            // the doubled sheet: every triangle twice on the same vertices, so every edge holds four faces - all hard, the outline
            // rule on a grid - and a cut face's fill meets its twin (the join of two new vertices refused, or made across the pair)
            Array.Clear(BlenderVehicleRig.AddCensus, 0, BlenderVehicleRig.AddCensus.Length);
            var P = new List<float>(); var idx = new List<int>();
            for (int j = 0; j < 5; j++) { double a = 20.0 * j * Math.PI / 180.0; P.AddRange(new[] { (float)Math.Sin(a), 0f, (float)Math.Cos(a), (float)Math.Sin(a), 1f, (float)Math.Cos(a) }); }
            for (int j = 0; j < 4; j++) idx.AddRange(new[] { 2 * j, 2 * j + 2, 2 * j + 3, 2 * j, 2 * j + 3, 2 * j + 1 });
            int front = idx.Count;
            for (int t = 0; t < front; t += 3) idx.AddRange(new[] { idx[t], idx[t + 2], idx[t + 1] });
            Edges(idx.ToArray(), out var EV, out var EFn, out _, out _);
            Assert.All(EFn, c => Assert.True(c == 2 || c == 4));           // the rim: a front and a back; inside: two of each
            o = new BlenderRigAnim.SceneObject { Name = "Screen", Type = "MESH", Mesh = new BlenderRigAnim.MeshData { Vertices = 10, Positions = P.ToArray(), Faces = idx.ToArray(), FaceMaterial = new int[idx.Count / 3], FaceSharp = new bool[idx.Count / 3], Edges = EV } };
            BlenderVehicleRig.AddVertices(o, -100.0, out v0, out v1, out _, null);
            Assert.Equal(10, v0); Assert.True(v1 > v0, "the bent rims are an outline and round");
            Assert.Null(o.Mesh.PolyStart); Assert.Equal(0, o.Mesh.Faces.Length % 3);
        }
        finally { BlenderVehicleRig.AddCensus = null; }
    }

    /// <summary>The tube as a stage mesh: float positions, per-corner UVs (u around, v up), the edge list.</summary>
    static BlenderRigAnim.MeshData TubeMesh(int n)
    {
        Tube(n, out var P, out var FV, out var EV, out _, out _, out _);
        var d = new BlenderRigAnim.MeshData { Vertices = 2 * n, Positions = P.Select(x => (float)x).ToArray(), Faces = FV, FaceMaterial = new int[FV.Length / 3], FaceSharp = new bool[FV.Length / 3], Edges = EV };
        for (int f = 0; f < d.FaceSharp.Length; f++) d.FaceSharp[f] = true;
        var uv = new float[2 * FV.Length];
        for (int c = 0; c < FV.Length; c++) { int v = FV[c]; uv[2 * c] = (v % n) / (float)n; uv[2 * c + 1] = v / n; }
        d.UvAll.Add(uv); d.Uv = uv;
        return d;
    }

    [Fact]
    public void A_pass_cuts_the_edges_moves_the_new_vertices_and_leaves_triangles()
    {
        var d = TubeMesh(8); var before = (float[])d.Positions.Clone();
        int added = BlenderVehicleRig.AddPass(ref d, true, 1000, 1e-4);
        Assert.Equal(24, added); Assert.Equal(40, d.Vertices);
        Assert.Null(d.PolyStart); Assert.Equal(3 * 48, d.Faces.Length);      // 16 rim cuts add a face each, 8 diagonal cuts two: 16 + 16 + 16
        Assert.Equal(before, d.Positions.Take(before.Length).ToArray());     // the vertices the part had never move
        for (int v = 16; v < 40; v++)
        {
            double r = Math.Sqrt((double)d.Positions[3 * v] * d.Positions[3 * v] + (double)d.Positions[3 * v + 1] * d.Positions[3 * v + 1]);
            Assert.InRange(r, 0.99, 1.0005);                                 // every new vertex out on the round, none left on a chord
        }
        Assert.Null(d.EdgeSharp);                                            // sides 45 degrees apart: nothing marked hard
        Assert.Equal(d.Faces.Length, d.Uv.Length / 2);
        // a rim cut's new corner carries the middle of its edge's two corners: v stays 0 or 1 on the rim
        for (int c = 0; c < d.Faces.Length; c++) if (d.Faces[c] >= 16 && (d.Positions[3 * d.Faces[c] + 2] == 0f || d.Positions[3 * d.Faces[c] + 2] == 1f)) Assert.Equal(d.Positions[3 * d.Faces[c] + 2], d.Uv[2 * c + 1]);
        // the second pass reads the flags the first wrote and finds the 16-sided tube smooth again: more to add, and it fits
        int more = BlenderVehicleRig.AddPass(ref d, false, 1000, 1e-4);
        Assert.True(more > 0); Assert.Equal(40 + more, d.Vertices);
        // a budget of nothing on a FIRST pass still writes the mesh back (the hard edges are marked there)
        var box = TubeMesh(4); var same = box;
        Assert.Equal(0, BlenderVehicleRig.AddPass(ref box, true, 0, 1e-4));
        Assert.NotSame(same, box);
        Assert.NotNull(box.EdgeSharp); Assert.Equal(4, box.EdgeSharp.Count(x => x));   // a four-sided tube: its four uprights, 90 degrees
        var later = box;
        Assert.Equal(0, BlenderVehicleRig.AddPass(ref box, false, 0, 1e-4));
        Assert.Same(later, box);                                             // ... a later pass that adds nothing leaves it alone
    }
}
