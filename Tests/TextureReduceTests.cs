using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Xunit;

/// <summary>The Vehicle Lab's "Keep the texture in place" (editor/TextureReduce.cs, 2027-01-01): a tier's cut through stage 2
/// itself, on plates written as a file holds them (one vertex per texture side and per hard edge). Blender has no such collapse to
/// compare with, so each promise is checked on the result - and the same check is shown to FAIL on Blender's cut of the same plate
/// at the same dial, so that a check which cannot see the fault does not pass for the fix.</summary>
public class TextureReduceTests
{
    // ---------------------------------------------------------------- the plates

    const int Nx = 24, Ny = 16;            // cells; the middle column is the seam or the ridge
    sealed class Plate { public BlenderRigAnim.MeshData Mesh; public Func<double, double, double> Height; }

    /// <summary>A plate of jittered cells over [0, 24] x [0, 16]. The left and the right half have vertices of their own on the
    /// line x = 12, each with its half's texture map, as an exporter writes a seam.</summary>
    static Plate Make(Func<double, double, double> height, Func<int, double, double, (double u, double v)> map, Func<int, double, double, double[]> normal = null, bool lone = false)
    {
        var rnd = new Random(5); var P = new List<float>(); var vertexUv = new List<(double u, double v)>(); var N = new List<float>(); var F = new List<int>();
        var x = new double[Nx + 1, Ny + 1]; var y = new double[Nx + 1, Ny + 1];
        for (int i = 0; i <= Nx; i++) for (int j = 0; j <= Ny; j++)
        {
            x[i, j] = i + (i == 0 || i == Nx || i == Nx / 2 ? 0 : .6 * (rnd.NextDouble() - .5)); y[i, j] = j + (j == 0 || j == Ny ? 0 : .6 * (rnd.NextDouble() - .5));
        }
        for (int half = 0; half < 2; half++)
        {
            int i0 = half * Nx / 2, first = P.Count / 3, rows = Ny + 1;
            for (int i = i0; i <= i0 + Nx / 2; i++) for (int j = 0; j <= Ny; j++)
            {
                P.Add((float)x[i, j]); P.Add((float)y[i, j]); P.Add((float)height(x[i, j], y[i, j])); vertexUv.Add(map(half, x[i, j], y[i, j]));
                if (normal != null) foreach (double n in normal(half, x[i, j], y[i, j])) N.Add((float)n);
            }
            for (int i = 0; i < Nx / 2; i++) for (int j = 0; j < Ny; j++)
            {
                int a = first + i * rows + j, b = a + rows;
                F.AddRange((i + j) % 2 == 0 ? new[] { a, b, b + 1, a, b + 1, a + 1 } : new[] { a, b, a + 1, b, b + 1, a + 1 });
            }
        }
        if (lone)   // a small triangle with its own back on the same three vertices: an edge whose two faces share every vertex
        {
            int a = P.Count / 3; P.AddRange(new[] { 30f, 0, 0, 30.1f, 0, 0, 30f, .1f, 0 }); for (int k = 0; k < 3; k++) vertexUv.Add((0, 0));
            F.AddRange(new[] { a, a + 1, a + 2, a, a + 2, a + 1 });
        }
        var faces = F.ToArray(); var edges = new List<int>(); var seen = new HashSet<(int, int)>();
        for (int c = 0; c < faces.Length; c++) { int a = faces[c], b = faces[c - c % 3 + (c % 3 + 1) % 3]; if (seen.Add((Math.Min(a, b), Math.Max(a, b)))) { edges.Add(a); edges.Add(b); } }
        var uv = new float[2 * faces.Length]; for (int c = 0; c < faces.Length; c++) { uv[2 * c] = (float)vertexUv[faces[c]].u; uv[2 * c + 1] = (float)vertexUv[faces[c]].v; }
        var m = new BlenderRigAnim.MeshData { Vertices = P.Count / 3, Positions = P.ToArray(), Faces = faces, Edges = edges.ToArray(), FaceMaterial = new int[faces.Length / 3], FaceSharp = new bool[faces.Length / 3],
                                              Uv = uv, UvAll = new List<float[]> { uv }, Materials = new List<string> { "Hull" } };
        if (normal != null)
        {
            var (d0, d1) = VehicleProbe.EncodeCustomShorts(m.Positions, faces, N.ToArray(), m.FaceSharp);
            m.CustomNormal = new short[2 * faces.Length]; for (int c = 0; c < faces.Length; c++) { m.CustomNormal[2 * c] = d0[c]; m.CustomNormal[2 * c + 1] = d1[c]; }
        }
        return new Plate { Mesh = m, Height = height };
    }

    /// <summary>The plate through stage 2 as one Body part.</summary>
    static (BlenderRigAnim.MeshData mesh, BlenderRigAnim.Stage1 stage) Cut(Plate p, double dial, bool keep, string role = "bodies", Action checkpoint = null, string kept = null)
    {
        var s = new BlenderRigAnim.Stage1(); var o = new BlenderRigAnim.SceneObject { Name = "Hull", Type = "MESH", DataName = "Hull", Mesh = p.Mesh }; s.Objects.Add(o);
        s.Names = new BlenderNames.Result { MeshPool = new BlenderNames.NamePool() }; s.Names.MeshPool.Unique("Hull");
        var a = new BlenderVehicleRig.Args(); if (keep) a.KeepTexture.Add(kept ?? role); a.Names[role] = new List<string> { "Hull" }; a.Reduce[role] = dial;
        BlenderVehicleRig.RunStage2(s, a, checkpoint);
        Assert.Null(s.Dies); Assert.Null(s.Fallback);
        return (o.Mesh, s);
    }

    static double Flat(double x, double y) => 0;
    // two halves of a picture that lie apart and turned in the texture, 100 units of plate to one of texture
    static (double u, double v) TwoCharts(int half, double x, double y) => half == 0 ? (.1 + .01 * x, .2 + .01 * y) : (.9 - .01 * y, .5 + .01 * (x - 12));
    static (double u, double v) TwoColours(int half, double x, double y) => half == 0 ? (.25, .25) : (.75, .75);

    static IEnumerable<(int half, int[] corners)> Faces(BlenderRigAnim.MeshData m)
    {
        for (int f = 0; f < m.Faces.Length / 3; f++)
        {
            var c = new[] { 3 * f, 3 * f + 1, 3 * f + 2 };
            yield return (c.Average(k => (double)m.Positions[3 * m.Faces[k]]) < 12 ? 0 : 1, c);
        }
    }

    /// <summary>How far the texture sits from where the source had it, in plate units: the worst corner.</summary>
    static double WorstSlide(BlenderRigAnim.MeshData m) => Faces(m).Max(f => f.corners.Max(c =>
    {
        int v = m.Faces[c]; var (u, w) = TwoCharts(f.half, m.Positions[3 * v], m.Positions[3 * v + 1]);
        return 100 * Math.Max(Math.Abs(m.Uv[2 * c] - u), Math.Abs(m.Uv[2 * c + 1] - w));
    }));

    // ---------------------------------------------------------------- the promises

    [Theory]
    [InlineData(30)]
    [InlineData(60)]
    [InlineData(85)]
    public void A_flat_plates_texture_stays_where_it_was_on_both_sides_of_a_seam(double dial)
    {
        var (kept, s) = Cut(Make(Flat, TwoCharts), dial, keep: true); var (blender, _) = Cut(Make(Flat, TwoCharts), dial, keep: false);
        Assert.True(WorstSlide(kept) < 1e-3, "the texture slid " + WorstSlide(kept));
        Assert.True(WorstSlide(blender) > .3, "the check sees no slide in Blender's cut either: " + WorstSlide(blender));
        // the dial means what it meant: the same number of faces, to the two a last collapse takes together
        Assert.InRange(kept.Faces.Length / 3, blender.Faces.Length / 3 - 2, blender.Faces.Length / 3 + 2);
        Assert.True(kept.Faces.Length < Nx * Ny * 2 * 3);
        Assert.Contains(s.Logs2, l => l.StartsWith("VEHICLE BODY 'Hull':", StringComparison.Ordinal));
    }

    [Fact]
    public void Every_vertex_left_is_one_of_the_sources_with_the_sources_coordinates()
    {
        double Wave(double x, double y) => .8 * Math.Sin(.5 * x) * Math.Cos(.4 * y);
        var plate = Make(Wave, TwoCharts); var source = new HashSet<(float, float, float, float, float)>();
        void Corners(BlenderRigAnim.MeshData m, Action<(float, float, float, float, float)> each)
        { for (int c = 0; c < m.Faces.Length; c++) { int v = m.Faces[c]; each((m.Positions[3 * v], m.Positions[3 * v + 1], m.Positions[3 * v + 2], m.Uv[2 * c], m.Uv[2 * c + 1])); } }
        Corners(plate.Mesh, c => source.Add(c));
        var (kept, _) = Cut(plate, 60, keep: true); int strange = 0; Corners(kept, c => { if (!source.Contains(c)) strange++; });
        Assert.Equal(0, strange);
        var (blender, _) = Cut(Make(Wave, TwoCharts), 60, keep: false); Corners(blender, c => { if (!source.Contains(c)) strange++; });
        Assert.True(strange > 100);
    }

    /// <summary>Two flat colours: a face's texture is one point, so nothing ever slides - the line between them is held by the
    /// seam's own plane. Each colour keeps its half of the plate.</summary>
    [Fact]
    public void The_line_between_two_flat_colours_stays_on_its_line()
    {
        double Left(BlenderRigAnim.MeshData m)
        {
            double area = 0;
            foreach (var (_, c) in Faces(m))
            {
                if (c.Count(k => m.Uv[2 * k] < .5f) < 2) continue;
                int a = m.Faces[c[0]], b = m.Faces[c[1]], e = m.Faces[c[2]]; var P = m.Positions;
                area += Math.Abs((P[3 * b] - P[3 * a]) * (double)(P[3 * e + 1] - P[3 * a + 1]) - (P[3 * b + 1] - P[3 * a + 1]) * (double)(P[3 * e] - P[3 * a])) / 2;
            }
            return area;
        }
        Assert.Equal(12 * 16, Left(Cut(Make(Flat, TwoColours), 70, keep: true).mesh), 2);
        Assert.True(Math.Abs(Left(Cut(Make(Flat, TwoColours), 70, keep: false).mesh) - 12 * 16) > 1);
    }

    /// <summary>A ridge of 30 degrees the file shades hard: under the tier's own 40, so Blender's cut smooths over it, and the
    /// stored normals then mean something else. Every corner keeps its slope's direction.</summary>
    [Theory]
    [InlineData(60)]
    [InlineData(.6)]    // the weld alone already loses them: a dial that cuts next to nothing
    public void The_files_shading_survives_the_weld_and_the_cut(double dial)
    {
        double t = Math.Tan(15 * Math.PI / 180), c = Math.Cos(15 * Math.PI / 180), n = Math.Sin(15 * Math.PI / 180);
        double Ridge(double x, double y) => -t * Math.Abs(x - 12);
        double[] Slope(int half, double x = 0, double y = 0) => new[] { half == 0 ? -n : n, 0, c };
        double Worst(BlenderRigAnim.MeshData m)
        {
            var N = Normals(m);
            return Faces(m).Min(f => f.corners.Min(k => { var w = Slope(f.half); return N[3 * k] * w[0] + N[3 * k + 1] * w[1] + N[3 * k + 2] * w[2]; }));
        }
        Assert.True(Worst(Make(Ridge, TwoCharts, Slope).Mesh) > .99999);                      // the file itself
        Assert.True(Worst(Cut(Make(Ridge, TwoCharts, Slope), dial, keep: true).mesh) > .9999);
        Assert.True(Worst(Cut(Make(Ridge, TwoCharts, Slope), dial, keep: false).mesh) < .99);
    }

    /// <summary>A picture that is drawn twice as wide to the right of x = 7 and three times to the right of 17, without a seam: the
    /// surface is flat and every vertex there is free, so only the slide's own cost knows that the two bends must stay.
    /// Measured over the whole surface: the picture at every face's middle against where the source had it.</summary>
    [Theory]
    [InlineData(60)]
    [InlineData(85)]
    public void A_picture_that_bends_without_a_seam_is_held_by_the_slide_alone(double dial)
    {
        double Bend(double x) => .005 * (x + Math.Max(0, x - 7) + Math.Max(0, x - 17));
        (double, double) Map(int half, double x, double y) => (Bend(x), .01 * y);
        double Mean(BlenderRigAnim.MeshData m)
        {
            double sum = 0, all = 0;
            foreach (var (_, c) in Faces(m))
            {
                double X(int k) => m.Positions[3 * m.Faces[c[k]]]; double Y(int k) => m.Positions[3 * m.Faces[c[k]] + 1];
                double area = Math.Abs((X(1) - X(0)) * (Y(2) - Y(0)) - (Y(1) - Y(0)) * (X(2) - X(0))) / 2, u = (m.Uv[2 * c[0]] + m.Uv[2 * c[1]] + m.Uv[2 * c[2]]) / 3.0;
                sum += area * Math.Abs(u - Bend((X(0) + X(1) + X(2)) / 3)) / .01; all += area;
            }
            return sum / all;
        }
        double kept = Mean(Cut(Make(Flat, Map), dial, keep: true).mesh), blender = Mean(Cut(Make(Flat, Map), dial, keep: false).mesh);
        Assert.True(kept < .006 && blender > .012, "kept " + kept + ", Blender's " + blender);
    }

    /// <summary>A cut in the texture that ends in the middle of the plate. The vertex it ends at has one coordinate, its neighbour
    /// on the cut two: the end may not move down the cut, where one side would take the other side's coordinate.</summary>
    [Theory]
    [InlineData(60)]
    [InlineData(90)]
    [InlineData(97)]
    public void A_seam_that_ends_inside_the_plate_keeps_its_two_sides_apart(double dial)
    {
        (double, double) Map(int half, double x, double y) => (.01 * x + (half == 1 ? .02 * Math.Max(0, 8 - y) : 0), .01 * y);
        var plate = Make(Flat, Map); var source = new HashSet<(int, float, float, float, float)>(); int strange = 0;
        void Corners(BlenderRigAnim.MeshData m, Action<(int, float, float, float, float)> each)
        { foreach (var (half, cs) in Faces(m)) foreach (int c in cs) { int v = m.Faces[c]; each((half, m.Positions[3 * v], m.Positions[3 * v + 1], m.Uv[2 * c], m.Uv[2 * c + 1])); } }
        Corners(plate.Mesh, c => source.Add(c));
        Corners(Cut(plate, dial, keep: true).mesh, c => { if (c.Item2 == 12 && !source.Contains(c)) strange++; });
        Assert.Equal(0, strange);
    }

    /// <summary>A picture that runs fast, slow and fast again: a corner moved to its neighbour's coordinate can turn its face over in
    /// the texture while the face on the plate stays upright - the picture would be mirrored there.</summary>
    [Theory]
    [InlineData(85)]
    [InlineData(95)]
    public void No_face_is_mirrored_in_the_texture(double dial)
    {
        (double, double) Map(int half, double x, double y) => (.01 * (x + Math.Sin(.9 * y)), .01 * (y + Math.Sin(.9 * x)));
        int Mirrored(BlenderRigAnim.MeshData m, bool inSpace) => Faces(m).Count(f =>
        {
            double A(Func<int, double> a, Func<int, double> b) => (a(1) - a(0)) * (b(2) - b(0)) - (b(1) - b(0)) * (a(2) - a(0));
            double tex = A(k => m.Uv[2 * f.corners[k]], k => m.Uv[2 * f.corners[k] + 1]), space = A(k => m.Positions[3 * m.Faces[f.corners[k]]], k => m.Positions[3 * m.Faces[f.corners[k]] + 1]);
            return inSpace ? space <= 0 : tex * space <= 0;
        });
        var plate = Make(Flat, Map); int before = Mirrored(plate.Mesh, false); var (kept, _) = Cut(plate, dial, keep: true);
        Assert.Equal(0, before); Assert.Equal(0, Mirrored(kept, true)); Assert.Equal(0, Mirrored(kept, false));
    }

    /// <summary>A dome shaded as the round surface it stands for. A corner moved to another place takes the direction the surface has
    /// there, not the one it came with.</summary>
    [Theory]
    [InlineData(60)]
    [InlineData(85)]
    public void A_moved_corner_is_shaded_as_its_new_place(double dial)
    {
        double Dome(double x, double y) => -.02 * ((x - 12) * (x - 12) + (y - 8) * (y - 8));
        double[] Round(int half, double x, double y) { double a = .04 * (x - 12), b = .04 * (y - 8), l = Math.Sqrt(a * a + b * b + 1); return new[] { a / l, b / l, 1 / l }; }
        double Worst(BlenderRigAnim.MeshData m)
        {
            var N = Normals(m); double worst = 1;
            for (int c = 0; c < m.Faces.Length; c++) { var w = Round(0, m.Positions[3 * m.Faces[c]], m.Positions[3 * m.Faces[c] + 1]); worst = Math.Min(worst, N[3 * c] * w[0] + N[3 * c + 1] * w[1] + N[3 * c + 2] * w[2]); }
            return worst;
        }
        double kept = Worst(Cut(Make(Dome, TwoCharts, Round), dial, keep: true).mesh), blender = Worst(Cut(Make(Dome, TwoCharts, Round), dial, keep: false).mesh);
        Assert.True(kept > .99999 && blender < .9995, "kept " + kept + ", Blender's " + blender);
    }

    /// <summary>The corners' directions as the stored shorts mean them on this mesh.</summary>
    static float[] Normals(BlenderRigAnim.MeshData m)
    {
        int nc = m.Faces.Length; var d0 = new short[nc]; var d1 = new short[nc]; for (int k = 0; k < nc; k++) { d0[k] = m.CustomNormal[2 * k]; d1[k] = m.CustomNormal[2 * k + 1]; }
        return VehicleProbe.BlenderCornerNormals(m.Positions, m.Faces, m.FaceSharp, d0, d1, VehicleProbe.SharpEdgeSet(m.Edges, m.EdgeSharp));
    }

    /// <summary>Refusals do not pile up: a steep dial on a rough surface with a seam still gets the faces it asked for.</summary>
    [Theory]
    [InlineData(90)]
    [InlineData(96)]
    public void A_steep_dial_on_a_rough_surface_reaches_its_count(double dial)
    {
        double Rough(double x, double y) => 1.2 * Math.Sin(1.7 * x) * Math.Cos(1.3 * y);
        int faces = Cut(Make(Rough, TwoCharts), dial, keep: true).mesh.Faces.Length / 3, asked = (int)Math.Round(Nx * Ny * 2 * (1 - dial / 100));
        Assert.InRange(faces, asked - 2, asked);
    }

    /// <summary>The end of a cut in the corner colours, which the slide knows nothing of: one wedge at the end, two beside it. Moved
    /// down the line, the end would give one side the other side's colour.</summary>
    [Theory]
    [InlineData(60)]
    [InlineData(90)]
    public void A_colour_line_that_ends_inside_the_plate_keeps_its_colours_apart(double dial)
    {
        (double, double) Map(int half, double x, double y) => (.01 * x, .01 * y);
        var plate = Make(Flat, Map); var m = plate.Mesh; var paint = new byte[4 * m.Faces.Length];
        foreach (var (half, cs) in Faces(m)) foreach (int c in cs)
        {
            bool below = m.Positions[3 * m.Faces[c] + 1] < 8.5f;     // white above; below it the left is red and the right is blue
            paint[4 * c] = (byte)(!below || half == 0 ? 255 : 0); paint[4 * c + 1] = (byte)(below ? 0 : 255); paint[4 * c + 2] = (byte)(!below || half == 1 ? 255 : 0); paint[4 * c + 3] = 255;
        }
        m.Colors.Add(("Col", false, paint));
        var cut = Cut(plate, dial, keep: true).mesh; var now = cut.Colors.Single().bytes; int red = 0, blue = 0, wrong = 0;
        foreach (var (half, cs) in Faces(cut)) foreach (int c in cs)
        {
            bool r = now[4 * c] > 0 && now[4 * c + 2] == 0, b = now[4 * c] == 0 && now[4 * c + 2] > 0;
            if (r) red++; if (b) blue++; if (half == 0 ? b : r) wrong++;
        }
        Assert.True(red > 0 && blue > 0); Assert.Equal(0, wrong);
    }

    /// <summary>A flat star whose middle may move onto none of its points (some face would turn over) while one point, almost on the
    /// middle, may move there: the same edge from its other end. Else the cut takes a point off the outline, at a hundred
    /// times the cost. Without this the Carrack's surface moved a quarter further.</summary>
    [Fact]
    public void A_collapse_refused_one_way_is_tried_the_other_way()
    {
        var at = new[] { 0f, 0, 8.9f, 7.8f, 3.4f, 8.3f, -.3f, .6f, -9.5f, 6.3f, -7.6f, .4f, -.9f, -.1f, -9.7f, -2.3f, .9f, -2.2f };
        var P = new List<float>(); var F = new List<int>(); var E = new List<int>();
        for (int v = 0; v < 9; v++) { P.Add(at[2 * v]); P.Add(at[2 * v + 1]); P.Add(0); }
        for (int k = 0; k < 8; k++) { F.AddRange(new[] { 0, 1 + k, 1 + (k + 1) % 8 }); E.AddRange(new[] { 0, 1 + k, 1 + k, 1 + (k + 1) % 8 }); }
        var uv = F.SelectMany(v => new[] { .01f * at[2 * v], .01f * at[2 * v + 1] }).ToArray();
        var star = new BlenderRigAnim.MeshData { Vertices = 9, Positions = P.ToArray(), Faces = F.ToArray(), Edges = E.ToArray(), FaceMaterial = new int[8], FaceSharp = new bool[8], Uv = uv, UvAll = new List<float[]> { uv }, Materials = new List<string> { "Hull" } };
        var (m, _) = Cut(new Plate { Mesh = star }, 12.5, keep: true);
        Assert.Equal(6, m.Faces.Length / 3);
        Assert.Equal(Enumerable.Range(0, 9).Where(v => v != 6).Select(v => at[2 * v]).OrderBy(x => x), Enumerable.Range(0, m.Vertices).Select(v => m.Positions[3 * v]).OrderBy(x => x));
    }

    /// <summary>A palette's single point as some files write it, off by the last bit here and there, is one colour and not a tiny
    /// picture: the cut is the one of the exact point.</summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]    // the other half of the part has a real picture, which says what a texture unit is worth
    public void Rounding_in_a_flat_colour_is_not_a_picture(bool beside)
    {
        double Dome(double x, double y) => -.02 * ((x - 12) * (x - 12) + (y - 8) * (y - 8)); var rnd = new Random(3);
        var exact = Cut(Make(Dome, (half, x, y) => beside && half == 0 ? TwoCharts(0, x, y) : (.5, .5)), 80, keep: true).mesh;
        var noisy = Cut(Make(Dome, (half, x, y) => beside && half == 0 ? TwoCharts(0, x, y) : (.5 + 1e-7 * (rnd.Next(3) - 1), .5 + 1e-7 * (rnd.Next(3) - 1))), 80, keep: true).mesh;
        Assert.Equal(exact.Positions, noisy.Positions); Assert.Equal(exact.Faces, noisy.Faces);
    }

    /// <summary>Coordinates that are no number: the part is still cut to its dial.</summary>
    [Theory]
    [InlineData(float.NaN)]
    [InlineData(float.PositiveInfinity)]
    public void A_broken_coordinate_does_not_disable_the_dial(float broken)
    {
        var plate = Make(Flat, TwoCharts); for (int k = 0; k < plate.Mesh.Uv.Length; k += 7) plate.Mesh.Uv[k] = broken;
        Assert.InRange(Cut(plate, 75, keep: true).mesh.Faces.Length / 3, 190, 192);
    }

    /// <summary>A corner's number is wider than one of the two shorts it travels in: 57 domes in one mesh, 131,328 corners.</summary>
    [Fact]
    public void The_normals_of_a_mesh_of_more_than_65536_corners_come_back()
    {
        double[] Round(int half, double x, double y) { double a = .04 * (x - 12), b = .04 * (y - 8), l = Math.Sqrt(a * a + b * b + 1); return new[] { a / l, b / l, 1 / l }; }
        var one = Make((x, y) => -.02 * ((x - 12) * (x - 12) + (y - 8) * (y - 8)), TwoCharts, Round).Mesh; const int times = 57;
        T[] Repeat<T>(T[] a, Func<T, int, int, T> at) { var r = new T[a.Length * times]; for (int i = 0; i < r.Length; i++) r[i] = at(a[i % a.Length], i % a.Length, i / a.Length); return r; }
        var all = new BlenderRigAnim.MeshData { Vertices = one.Vertices * times, Positions = Repeat(one.Positions, (v, i, k) => i % 3 == 0 ? v + 32 * k : v), Faces = Repeat(one.Faces, (v, i, k) => v + k * one.Vertices), Edges = Repeat(one.Edges, (v, i, k) => v + k * one.Vertices),
                                                FaceMaterial = new int[one.FaceMaterial.Length * times], FaceSharp = new bool[one.FaceSharp.Length * times], CustomNormal = Repeat(one.CustomNormal, (v, i, k) => v), Materials = one.Materials };
        Assert.True(all.Faces.Length > 2 * 65536);
        var before = Normals(all); var d = all; var table = TextureReduce.TakeNormals(ref d); var after = Normals(TextureReduce.PutNormals(d, table)); double worst = 1;
        for (int c = 0; c < all.Faces.Length; c++) worst = Math.Min(worst, before[3 * c] * (double)after[3 * c] + before[3 * c + 1] * (double)after[3 * c + 1] + before[3 * c + 2] * (double)after[3 * c + 2]);
        Assert.True(worst > .99999, "" + worst);
    }

    /// <summary>A hub whose every face has a piece of the picture of its own. Each collapse at it weighs all its edges again;
    /// looking each piece up among the others made that the cube of their number (2,000 spokes: 14 s).</summary>
    [Fact]
    public void A_hub_of_many_pieces_is_cut_in_reasonable_time()
    {
        const int n = 2000; var P = new List<float> { 0, 0, 0 }; var F = new List<int>(); var E = new List<int>(); var uv = new List<float>();
        for (int k = 0; k < n; k++) { double a = 2 * Math.PI * k / n; P.AddRange(new[] { (float)(50 * Math.Cos(a)), (float)(50 * Math.Sin(a)), 0 }); }
        for (int k = 0; k < n; k++)
        {
            F.AddRange(new[] { 0, 1 + k, 1 + (k + 1) % n }); E.AddRange(new[] { 0, 1 + k, 1 + k, 1 + (k + 1) % n });
            float u = .02f * (k % 50), v = .02f * (k / 50); uv.AddRange(new[] { u, v, u + .01f, v, u, v + .01f });
        }
        var fan = new BlenderRigAnim.MeshData { Vertices = n + 1, Positions = P.ToArray(), Faces = F.ToArray(), Edges = E.ToArray(), FaceMaterial = new int[n], FaceSharp = new bool[n], Uv = uv.ToArray(), UvAll = new List<float[]> { uv.ToArray() }, Materials = new List<string> { "Hull" } };
        var clock = System.Diagnostics.Stopwatch.StartNew(); var (m, _) = Cut(new Plate { Mesh = fan }, 80, keep: true);
        Assert.InRange(m.Faces.Length / 3, n / 5 - 2, n / 5);
        Assert.True(clock.Elapsed.TotalSeconds < 6, clock.Elapsed.TotalSeconds + " s");
    }

    [Fact]
    public void A_mesh_without_normals_of_its_own_gets_none()
        => Assert.Null(Cut(Make(Flat, TwoCharts), 60, keep: true).mesh.CustomNormal);

    /// <summary>An edge whose two faces are each other's back is one the edge collapse declines (met on the Iowa): the cut goes on
    /// round it.</summary>
    [Fact]
    public void A_triangle_with_its_own_back_does_not_stop_the_cut()
    {
        var (m, _) = Cut(Make(Flat, TwoCharts, lone: true), 60, keep: true);
        Assert.InRange(m.Faces.Length / 3, 1, Nx * Ny);
        Assert.Contains(Enumerable.Range(0, m.Vertices), v => m.Positions[3 * v] > 29);
    }

    /// <summary>A round plate of eighteen triangles with two vertices inside, close together. The rim's corners lie in the texture on one line, by
    /// turns at its two ends, and the inner two on either side of it: whichever inner one moves, every face it brings turns over in the
    /// texture. Refused, such a collapse left only the rim to cut - the KMS Schnellboot's deck, whose map folds back on itself, lost
    /// 58 % of its surface that way. Now it pays, and the inner two are joined.</summary>
    [Fact]
    public void A_texture_folded_on_itself_does_not_cost_the_surface()
    {
        var P = new List<float>(); for (int k = 0; k < 16; k++) P.AddRange(new[] { (float)Math.Cos(k * Math.PI / 8), (float)Math.Sin(k * Math.PI / 8), 0 });
        P.AddRange(new[] { -.02f, 0, 0, .02f, 0, 0 }); const int a = 16, b = 17;      // a holds the left half of the rim, b the right
        var F = new List<int> { a, b, 4, b, a, 12 }; for (int k = 0; k < 16; k++) F.AddRange(new[] { k >= 4 && k < 12 ? a : b, k, (k + 1) % 16 });
        var m = Loose(P, F, true).Mesh;
        for (int c = 0; c < F.Count; c++) { m.Uv[2 * c] = F[c] == a ? .49f : F[c] == b ? .51f : .5f; m.Uv[2 * c + 1] = F[c] >= 16 ? .5f : F[c] % 2; }
        var r = BlenderVehicleRig.TextureTrue(m, null, .89f, false, null);
        Assert.Equal(16, r.Faces.Length / 3); Assert.InRange(TextureReduce.Surface(r) / TextureReduce.Surface(m), .999, 1.001);
    }

    /// <summary>A picture along one axis only - a gradient strip, every v the same - is a picture too: no face has an area in the texture, and
    /// the slide used to count for nothing there.</summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void A_picture_along_one_axis_is_held_as_well(bool alongV)
    {
        double Bend(double x) => .005 * (x + Math.Max(0, x - 7) + Math.Max(0, x - 17));
        double Mean(BlenderRigAnim.MeshData m)
        {
            double sum = 0, all = 0; int k = alongV ? 1 : 0;
            for (int c = 0; c < m.Faces.Length; c += 3)
            {
                double X(int i) => m.Positions[3 * m.Faces[c + i]]; double Y(int i) => m.Positions[3 * m.Faces[c + i] + 1];
                double area = Math.Abs((X(1) - X(0)) * (Y(2) - Y(0)) - (Y(1) - Y(0)) * (X(2) - X(0))) / 2, t = (m.Uv[2 * c + k] + m.Uv[2 * c + 2 + k] + m.Uv[2 * c + 4 + k]) / 3.0;
                sum += area * Math.Abs(t - Bend((X(0) + X(1) + X(2)) / 3)) / .01; all += area;
            }
            return sum / all;
        }
        Plate P() => Make(Flat, (half, x, y) => alongV ? (.5, Bend(x)) : (Bend(x), .5));
        double kept = Mean(Cut(P(), 85, keep: true).mesh), blender = Mean(Cut(P(), 85, keep: false).mesh);
        Assert.True(kept < .006 && blender > .012, "kept " + kept + ", Blender's " + blender);
    }

    /// <summary>The plate as an .fbx brings it: quads (MeshData.PolyStart), each corner with its coordinate and its normal.</summary>
    static Plate Quads()
    {
        var P = new List<float>(); var F = new List<int>(); var uv = new List<float>(); int rows = Ny + 1;
        for (int i = 0; i <= Nx; i++) for (int j = 0; j <= Ny; j++) P.AddRange(new[] { (float)i, j, (float)(.02 * i * i) });
        for (int i = 0; i < Nx; i++) for (int j = 0; j < Ny; j++) { int a = i * rows + j; F.AddRange(new[] { a, a + rows, a + rows + 1, a + 1 }); }
        foreach (int v in F) { uv.Add(.01f * P[3 * v]); uv.Add(.01f * P[3 * v + 1]); }
        var edges = new List<int>(); var seen = new HashSet<(int, int)>();
        for (int c = 0; c < F.Count; c++) { int a = F[c], b = F[c - c % 4 + (c % 4 + 1) % 4]; if (seen.Add((Math.Min(a, b), Math.Max(a, b)))) { edges.Add(a); edges.Add(b); } }
        int nf = F.Count / 4; var u = uv.ToArray();
        return new Plate { Mesh = new BlenderRigAnim.MeshData { Vertices = P.Count / 3, Positions = P.ToArray(), Faces = F.ToArray(), PolyStart = Enumerable.Range(0, nf + 1).Select(f => 4 * f).ToArray(), Edges = edges.ToArray(),
            FaceMaterial = new int[nf], FaceSharp = new bool[nf], Uv = u, UvAll = new List<float[]> { u }, CustomNormal = new short[2 * F.Count], Materials = new List<string> { "Hull" } } };
    }

    /// <summary>The weld is ported for triangles alone, so a ticked group on an .fbx with quads stopped the C# Generate and the vehicle went to
    /// Blender, which has no texture box. The quads are cut into triangles first; a picture that runs straight stays exactly in place.</summary>
    [Theory]
    [InlineData("bodies")]
    [InlineData("railing")]
    public void A_part_of_quads_is_cut_too(string role)
    {
        var (m, s) = Cut(Quads(), 60, keep: true, role: role);
        Assert.Null(m.PolyStart); Assert.Contains(s.Logs2, l => l.EndsWith("; texture kept in place)", StringComparison.Ordinal)); Assert.InRange(m.Faces.Length / 3, 1, 2 * Nx * Ny / 2);
        for (int c = 0; c < m.Faces.Length; c++) for (int k = 0; k < 2; k++) Assert.Equal(.01 * m.Positions[3 * m.Faces[c] + k], m.Uv[2 * c + k], 5);
        var n = Normals(m); for (int c = 0; c < m.Faces.Length; c++) Assert.True(n[3 * c + 2] > .6, "corner " + c + " is shaded away from the surface");
    }

    /// <summary>The log says "texture kept in place" of a part that was cut so, and of no other.</summary>
    [Fact]
    public void The_log_names_only_what_was_kept()
    {
        string Line(Plate p) => Assert.Single(Cut(p, 60, keep: true).stage.Logs2, l => l.Contains("'Hull'"));
        Assert.EndsWith("; texture kept in place)", Line(Make(Flat, TwoCharts)));
        Assert.EndsWith("; the texture box's cut, on a part without texture coordinates)", Line(Ladder(12, textured: false)));
        Assert.DoesNotContain("texture", Line(Loose(new List<float> { 0, 0, 0, 1, 0, 0, 1, 1, 0, 0, 1, 0 }, new List<int> { 0, 1, 2, 0, 2, 3 }, true)));
    }

    // ---------------------------------------------------------------- the rope tiers

    /// <summary>A mesh of plain triangles as a plate: no normals of its own; textured: the coordinates follow x and y.</summary>
    static Plate Loose(List<float> P, List<int> F, bool textured)
    {
        var edges = new List<int>(); var seen = new HashSet<(int, int)>();
        for (int c = 0; c < F.Count; c++) { int a = F[c], b = F[c - c % 3 + (c % 3 + 1) % 3]; if (seen.Add((Math.Min(a, b), Math.Max(a, b)))) { edges.Add(a); edges.Add(b); } }
        var uv = F.SelectMany(v => new[] { .01f * P[3 * v], .01f * P[3 * v + 1] }).ToArray();
        return new Plate { Mesh = new BlenderRigAnim.MeshData { Vertices = P.Count / 3, Positions = P.ToArray(), Faces = F.ToArray(), Edges = edges.ToArray(), FaceMaterial = new int[F.Count / 3], FaceSharp = new bool[F.Count / 3],
                                                                Uv = textured ? uv : null, UvAll = textured ? new List<float[]> { uv } : new List<float[]>(), Materials = new List<string> { "Hull" } } };
    }

    /// <summary>A ladder in one piece: two rails 10 apart and a rung every 10, all of them closed bars of 0.1 by 0.1 on shared vertices,
    /// which is what a welded one is.</summary>
    static Plate Ladder(int rungs, bool textured = true)
    {
        var xs = new List<double> { 0, .1, 2.5, 5, 7.5, 10, 10.1 }; var ys = new List<double>(); for (int r = 0; r < rungs; r++) foreach (double y in new[] { 0, .1, 2.5, 5, 7.5 }) ys.Add(10 * r + y); ys.Add(10 * rungs);
        bool Bar(int i, int j) => i >= 0 && j >= 0 && i < xs.Count - 1 && j < ys.Count - 1 && (i == 0 || i == xs.Count - 2 || j % 5 == 0);
        var P = new List<float>(); var F = new List<int>(); var at = new Dictionary<(int, int, int), int>();
        int V(int i, int j, int k) { if (!at.TryGetValue((i, j, k), out int v)) { at[(i, j, k)] = v = P.Count / 3; P.Add((float)xs[i]); P.Add((float)ys[j]); P.Add(.1f * k); } return v; }
        void Quad(int a, int b, int c, int d) => F.AddRange(new[] { a, b, c, a, c, d });
        for (int i = 0; i < xs.Count - 1; i++) for (int j = 0; j < ys.Count - 1; j++)
        {
            if (!Bar(i, j)) continue;
            Quad(V(i, j, 1), V(i + 1, j, 1), V(i + 1, j + 1, 1), V(i, j + 1, 1)); Quad(V(i, j, 0), V(i, j + 1, 0), V(i + 1, j + 1, 0), V(i + 1, j, 0));
            if (!Bar(i, j - 1)) Quad(V(i, j, 0), V(i + 1, j, 0), V(i + 1, j, 1), V(i, j, 1));
            if (!Bar(i, j + 1)) Quad(V(i + 1, j + 1, 0), V(i, j + 1, 0), V(i, j + 1, 1), V(i + 1, j + 1, 1));
            if (!Bar(i - 1, j)) Quad(V(i, j + 1, 0), V(i, j, 0), V(i, j, 1), V(i, j + 1, 1));
            if (!Bar(i + 1, j)) Quad(V(i + 1, j, 0), V(i + 1, j + 1, 0), V(i + 1, j + 1, 1), V(i + 1, j, 1));
        }
        return Loose(P, F, textured);
    }

    /// <summary>A welded ladder's rungs can be pulled out into sheets over the gaps for next to nothing: the USS Midway's mast came out
    /// with two black walls. In a rope tier the gaps stay open; the same ladder in another group shows that the check sees a sheet.</summary>
    [Theory]
    [InlineData("rigging")]
    [InlineData("shroud")]
    [InlineData("railing")]
    [InlineData("chain")]
    public void A_ladder_among_the_ropes_keeps_its_gaps_open(string role)
    {
        double source = TextureReduce.Surface(Ladder(12).Mesh);
        var (rope, s) = Cut(Ladder(12), 90, keep: true, role: role); var other = BlenderVehicleRig.TextureTrue(Ladder(12).Mesh, null, .1f, false, null);
        Assert.InRange(TextureReduce.Surface(rope) / source, .6, 1.1);
        Assert.True(TextureReduce.Surface(other) / source > 5, "the check sees no sheet without the rule either: " + TextureReduce.Surface(other) / source);
        Assert.True(rope.Faces.Length < Ladder(12).Mesh.Faces.Length); Assert.DoesNotContain(s.Logs2, l => l.Contains("WARNING"));
    }

    /// <summary>Lines stand in other groups too: on the Rodina they are in Default, and a wire's surface came out at 2.4 times its size with the
    /// box ticked. A part whose surface grows is cut again by the rope's rule; one that does not grow is left as it came.</summary>
    [Theory]
    [InlineData("default")]
    [InlineData("detail")]
    public void Lines_in_an_ordinary_group_keep_their_gaps_open(string role)
    {
        double source = TextureReduce.Surface(Ladder(12).Mesh); var m = Cut(Ladder(12), 90, keep: true, role: role).mesh;
        Assert.InRange(TextureReduce.Surface(m) / source, .6, 1.1);
        var plate = Cut(Make(Flat, TwoCharts), 80, keep: true, role: role).mesh; Assert.InRange(TextureReduce.Surface(plate) / TextureReduce.Surface(Make(Flat, TwoCharts).Mesh), .99, 1.01);
        Assert.InRange(plate.Faces.Length / 3, 0, (int)(.2 * Make(Flat, TwoCharts).Mesh.Faces.Length / 3) + 1);
    }

    /// <summary>A part that grew is cut a second time and the cut nearer the source's surface is taken, as a factor: the rope's rule can eat what the
    /// plain cut only swelled. One that did not grow is not cut twice. In strips of 20 units of surface each.</summary>
    [Theory]
    [InlineData(20, 48, 16, true)]
    [InlineData(20, 23, 7, false)]
    [InlineData(20, 40, 9, false)]
    [InlineData(20, 26, 22, true)]
    [InlineData(20, 21, 20, null)]
    [InlineData(20, 12, 20, null)]
    public void The_cut_nearer_the_sources_surface_is_taken(int source, int plain, int ropes, bool? second)
    {
        var a = Strips(plain, 0).Mesh; var b = Strips(ropes, 0).Mesh; bool asked = false;
        var taken = TextureReduce.UnlessGrown(Strips(source, 0).Mesh, a, () => { asked = true; return b; });
        Assert.Equal(second != null, asked); Assert.Same(second == true ? b : a, taken);
    }

    /// <summary>... and a part whose surface did not grow is not cut by the rope's rule: it is the plain cut, to the bit.</summary>
    [Fact]
    public void A_part_that_did_not_grow_is_cut_once()
    {
        Plate Rough()
        {
            var rnd = new Random(3); var P = new List<float>(); var F = new List<int>();
            for (int i = 0; i <= 20; i++) for (int j = 0; j <= 20; j++) P.AddRange(new[] { (float)i, j, (float)(1.5 * rnd.NextDouble()) });
            for (int i = 0; i < 20; i++) for (int j = 0; j < 20; j++) { int a = 21 * i + j; F.AddRange(new[] { a, a + 21, a + 22, a, a + 22, a + 1 }); }
            return Loose(P, F, true);
        }
        var src = Rough().Mesh; float ratio = (int)(src.Vertices * (1.0 - 60 / 100.0)) / (float)src.Vertices;
        var plain = BlenderVehicleRig.TextureTrue(src, null, ratio, false, null); var ropes = BlenderVehicleRig.TextureTrue(src, null, ratio, true, null);
        Assert.True(TextureReduce.Surface(ropes) < TextureReduce.Surface(plain), "the two cuts must differ for this to show anything");
        Assert.Equal(plain.Positions, Cut(Rough(), 60, keep: true, role: "detail").mesh.Positions);
    }

    /// <summary>A rope without a texture has nothing the box could hold, and the dissolve keeps its lines better (the Espana's shrouds
    /// lost 62 % of theirs to the other cut): it is cut as it was, and the log says why. So is every rope of a group not ticked.</summary>
    [Fact]
    public void A_rope_without_a_texture_or_a_tick_is_cut_as_before()
    {
        foreach (string role in new[] { "rigging", "shroud", "railing", "chain" })
        {
            var (a, s) = Cut(Ladder(12, textured: false), 60, keep: true, role: role); var (b, t) = Cut(Ladder(12, textured: false), 60, keep: false, role: role);
            Assert.Equal(b.Positions, a.Positions); Assert.Equal(b.Faces, a.Faces);
            Assert.Contains(s.Logs2, l => l.Contains("dissolve pass") && l.EndsWith("; cut as without the texture box: it has no texture coordinates)", StringComparison.Ordinal)); Assert.DoesNotContain(t.Logs2, l => l.Contains("texture"));
            var (_, u) = Cut(Ladder(12), 60, keep: true, role: role, kept: "deck"); Assert.Contains(u.Logs2, l => l.Contains("dissolve pass")); Assert.DoesNotContain(u.Logs2, l => l.Contains("texture"));
        }
    }

    /// <summary>Strips with a back of their own on the same places. The weld joined front and back and dropped one of them, in silence
    /// (the SMS Geier's railings, 40,000 triangles): such a rope is cut as before, and keeps both.</summary>
    static Plate Strips(int n, int backed, float gap = 0f, bool crossed = false)
    {
        var P = new List<float>(); var F = new List<int>();
        for (int i = 0; i < n; i++) for (int side = 0; side < (i < backed ? 2 : 1); side++)
        {
            int a = P.Count / 3; for (int j = 0; j <= 8; j++) P.AddRange(new[] { 2f * i, 2.5f * j, .05f * j * j + side * gap, 2f * i + 1, 2.5f * j, .05f * j * j + side * gap });
            for (int j = 0; j < 8; j++) { int b = a + 2 * j; F.AddRange(side == 0 ? new[] { b, b + 1, b + 3, b, b + 3, b + 2 } : crossed ? new[] { b, b + 2, b + 1, b + 1, b + 2, b + 3 } : new[] { b, b + 3, b + 1, b, b + 2, b + 3 }); }
        }
        return Loose(P, F, true);
    }

    /// <summary>The same with a hair between the two sheets, narrower than the weld reaches (the KMS Schnellboot's railing cables: half of
    /// their surface gone, and no word of it), and with the back's quads cut along the other diagonal (nothing could collapse).</summary>
    [Theory]
    [InlineData(0f, false, "a weld would drop 50% of its surface)")]
    [InlineData(1e-5f, false, "a weld would drop 50% of its surface)")]
    [InlineData(1e-4f, false, "a weld would drop 50% of its surface)")]
    [InlineData(0f, true, "could not be cut)")]
    [InlineData(1e-4f, true, "could not be cut)")]
    public void A_rope_of_sheets_back_to_back_keeps_both(float gap, bool crossed, string why)
    {
        var (a, s) = Cut(Strips(20, 20, gap, crossed), 30, keep: true, role: "railing"); var (b, _) = Cut(Strips(20, 20, gap, crossed), 30, keep: false, role: "railing");
        Assert.Equal(b.Positions, a.Positions); Assert.Equal(b.Faces, a.Faces);
        Assert.InRange(TextureReduce.Surface(a) / TextureReduce.Surface(Strips(20, 20, gap, crossed).Mesh), .9, 1.1);
        string line = Assert.Single(s.Logs2, l => l.Contains("; cut as without the texture box: it is drawn as double sheets, ")); Assert.EndsWith(why, line);
    }

    /// <summary>One strip with a back among two hundred is a stray, not how the part is built; and sheets that stand apart by more than the
    /// weld reaches are two surfaces like any other.</summary>
    [Fact]
    public void A_stray_back_or_a_real_gap_does_not_switch_the_box_off()
    {
        foreach (var p in new[] { Strips(200, 1), Strips(20, 20, .01f) })
        {
            double source = TextureReduce.Surface(p.Mesh); var (m, s) = Cut(p, 30, keep: true, role: "railing");
            Assert.Contains(s.Logs2, l => l.EndsWith("; texture kept in place)", StringComparison.Ordinal)); Assert.InRange(TextureReduce.Surface(m) / source, .9, 1.1);
        }
    }

    /// <summary>The parts of one group each go their own way, and the log says it under the right name.</summary>
    [Fact]
    public void Each_part_of_a_rope_group_decides_for_itself()
    {
        var s = new BlenderRigAnim.Stage1(); s.Names = new BlenderNames.Result { MeshPool = new BlenderNames.NamePool() }; var a = new BlenderVehicleRig.Args();
        void Add(string name, Plate p) { s.Objects.Add(new BlenderRigAnim.SceneObject { Name = name, Type = "MESH", DataName = name, Mesh = p.Mesh }); s.Names.MeshPool.Unique(name); }
        Add("Plain", Ladder(12, textured: false)); Add("Ladder", Ladder(12)); Add("Net", Net()); Add("Double", Strips(20, 20)); Add("Ladder2", Ladder(12));
        a.KeepTexture.Add("chain"); a.Names["chain"] = s.Objects.Select(o => o.Name).ToList(); a.Reduce["chain"] = 85; BlenderVehicleRig.RunStage2(s, a);
        string Line(string part) => Assert.Single(s.Logs2, l => l.StartsWith("VEHICLE CHAIN '" + part + "':", StringComparison.Ordinal));
        Assert.EndsWith("no texture coordinates)", Line("Plain")); Assert.EndsWith("50% of its surface)", Line("Double"));
        foreach (string kept in new[] { "Ladder", "Net", "Ladder2" }) Assert.EndsWith("; texture kept in place)", Line(kept));
        Assert.StartsWith("VEHICLE *** WARNING: CHAIN 'Net': the cut took ", Assert.Single(s.Logs2, l => l.Contains("WARNING")));
    }

    /// <summary>A rope dial below zero does nothing, ticked or not: welding does not make the tier one that adds vertices.</summary>
    [Fact]
    public void A_ticked_rope_tier_never_adds()
    {
        var (m, s) = Cut(Ladder(12), -50, keep: true, role: "shroud");
        Assert.Equal(Ladder(12).Mesh.Positions, m.Positions); Assert.Empty(s.Logs2);
    }

    /// <summary>A net of few large triangles (the Khelandion's) is eaten by a steep dial: the log says how much is gone and what to do.</summary>
    [Fact]
    public void A_ticked_rope_that_lost_its_lines_is_reported()
    {
        var (_, steep) = Cut(Net(), 85, keep: true, role: "shroud"); var (_, light) = Cut(Net(), 10, keep: true, role: "shroud"); var (_, body) = Cut(Net(), 85, keep: true, role: "bodies");
        string line = Assert.Single(steep.Logs2, l => l.Contains("WARNING"));
        Assert.Matches(@"^VEHICLE \*\*\* WARNING: SHROUD 'Hull': the cut took [4-9]\d% of its surface - lines are missing\. Lower the Shroud dial or untick its texture box\.$", line);
        Assert.DoesNotContain(light.Logs2, l => l.Contains("WARNING")); var (_, off) = Cut(Net(), 85, keep: false, role: "bodies"); Assert.DoesNotContain(off.Logs2, l => l.Contains("WARNING"));
        // in an ordinary group one line for the group, however many parts it has
        Assert.Matches(@"^VEHICLE \*\*\* WARNING: BODY: 1 part\(s\) cut with the texture box lost over 40% of their surface, the largest first: 'Hull' [4-9]\d%\. Compare with the box unticked, or lower the dial\.$",
            Assert.Single(body.Logs2, l => l.Contains("WARNING")));
    }

    [Fact]
    public void A_cancel_stops_the_cut_between_two_collapses()
    {
        int polls = 0; Cut(Make(Flat, TwoCharts), 60, keep: true, checkpoint: () => polls++);
        Assert.True(polls > 200, "the collapse itself is not polled: " + polls);
        int left = polls - 50;
        Assert.Throws<OperationCanceledException>(() => Cut(Make(Flat, TwoCharts), 60, keep: true, checkpoint: () => { if (--left == 0) throw new OperationCanceledException(); }));
    }

    // ---------------------------------------------------------------- the box, from the recipe to the argument

    const string Every = "default,turrets,guns,secondaries,window,structure,bodies,deck,oars,sails,rudders,wheels,tracks,flip,detail,preserve";

    [Theory]
    [InlineData("", "")]                                                          // every recipe before the boxes
    [InlineData(",\"keepTexture\":\"bodies,deck\"", "bodies,deck")]
    [InlineData(",\"keepTexture\":\"deck, bodies,deck,rigging,nonsense\"", "rigging,bodies,deck")]   // known groups, each once, in the window's order
    [InlineData(",\"keepTexture\":true", "")]                                     // not a list: never a guess
    [InlineData(",\"reduceKeepTexture\":true", Every)]                            // the first day's one box: every group it reached, the ropes were not among them
    [InlineData(",\"reduceKeepTexture\":1", "")]
    [InlineData(",\"reduceKeepTexture\":true,\"keepTexture\":\"detail\"", "detail")]
    public void A_recipe_names_the_groups_and_the_tag_is_the_only_difference(string field, string groups)
    {
        VehicleRigArgs Read(string f) => VehicleRigArgLine.RigArgsFromRecipe("{\"srcFile\":\"D:/m/a.glb\",\"outGlb\":\"D:/m/a_Spin.glb\",\"frames\":15" + f + ",\"parts\":[]}").args;
        List<string> Line(VehicleRigArgs x) { foreach (var r in VehicleRigArgLine.NamesRoles) x.namesFiles[r] = "C:/p/" + r + ".txt"; return VehicleRigArgLine.RigArgv(x).Select(v => v.value).ToList(); }
        var a = Read(field); Assert.Equal(groups, a.keepTexture);
        var line = Line(a); string tag = "reducetexture=" + groups;
        Assert.Equal(groups.Length > 0 ? new[] { tag } : new string[0], line.Where(v => v.StartsWith("reducetexture", StringComparison.Ordinal)));
        Assert.Equal(Line(Read("")), line.Where(v => v != tag));
        a.fast = true; Assert.DoesNotContain(tag, Line(a));     // the fast path reduces nothing
    }

    [Theory]
    [InlineData("reducetexture=bodies,deck", "bodies,deck")]
    [InlineData(" reducetexture=bodies, deck,\t", "bodies,deck")]
    [InlineData("reducetexture=", "")]
    [InlineData("reducetextures=bodies", "")]
    public void The_tag_is_read_as_a_list(string tag, string groups)
    {
        var argv = Enumerable.Repeat("", 76).ToList(); argv[0] = "rig"; argv[1] = "model.glb"; argv[7] = "15"; argv[8] = "0"; argv.Add(tag);
        Assert.Equal(groups, string.Join(",", BlenderVehicleRig.ParseArgs(argv).KeepTexture.OrderBy(x => x)));
    }

    /// <summary>A box is its own group's: each group the window offers cuts texture-true when it is named, says so in the log, and is
    /// cut as before when another one is.</summary>
    [Fact]
    public void Only_the_named_group_is_cut_texture_true()
    {
        foreach (var (key, _) in VehicleRigArgLine.KeepTextureGroups)
        {
            if (key == "tracks") continue;      // a tier for static tracks only: below
            string other = key == "deck" ? "bodies" : "deck";
            var (named, s) = Cut(Make(Flat, TwoCharts), 60, keep: true, role: key); var (not, t) = Cut(Make(Flat, TwoCharts), 60, keep: true, role: key, kept: other); var (off, _) = Cut(Make(Flat, TwoCharts), 60, keep: false, role: key);
            Assert.True(WorstSlide(named) < 1e-3, key); Assert.Equal(off.Positions, not.Positions); Assert.Equal(off.Uv, not.Uv);
            Assert.Single(s.Logs2, l => l.EndsWith("; texture kept in place)", StringComparison.Ordinal)); Assert.DoesNotContain(t.Logs2, l => l.Contains("texture"));
        }
    }

    static Plate Net()
    {
        var P = new List<float>(); var F = new List<int>();
        for (int i = 0; i < 40; i++) { int a = P.Count / 3; P.AddRange(new[] { 2f * i, 0, 0, 2f * i + 1, 0, 0, 2f * i + 1, 20, 0, 2f * i, 20, 0 }); F.AddRange(new[] { a, a + 1, a + 2, a, a + 2, a + 3 }); }
        return Loose(P, F, true);
    }

    static string Repo(params string[] path)
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir != null && !File.Exists(Path.Combine(dir.FullName, "editor", "VehicleLabWindow.cs"))) dir = dir.Parent;
        Assert.NotNull(dir);
        return File.ReadAllText(Path.Combine(new[] { dir.FullName }.Concat(path).ToArray()));
    }

    [Fact]
    public void The_window_carries_the_box_through_save_load_reset_and_the_argument_line()
    {
        string w = Repo("editor", "VehicleLabWindow.cs");
        Assert.Contains("[SerializeField] string keepTexture = \"\";", w);
        Assert.Contains("public string keepTexture = \"\";", w);                                        // the recipe: an absent key is Blender's collapse
        Assert.Contains("        keepTexture = keepTexture, reduceKeepTexture = false,", w);             // save
        Assert.Contains("bannerHide = bannerHide, keepTexture = keepTexture,", w);                      // the argument line
        Assert.Contains("keepTexture = VehicleRigArgLine.KeepTextureOf(r.keepTexture, r.reduceKeepTexture);", w);   // load
        Assert.Contains("bannerHide = false; keepTexture = \"\";", w);                                  // New model
        // one box on the row of each group's own dial; All leaves the ropes as they are
        Assert.Equal(Every, VehicleRigArgLine.AllKeepTexture); Assert.Equal(Every.Replace("default,", "default,rigging,shroud,railing,chain,"), string.Join(",", VehicleRigArgLine.KeepTextureGroups.Select(g => g.key)));
        Assert.Contains("keepTexture = VehicleRigArgLine.KeepTextureOf(VehicleRigArgLine.AllKeepTexture + \",\" + keepTexture);", w);
        var boxes = System.Text.RegularExpressions.Regex.Matches(w, "(\\w+) reduce \\(%\\)\"(?:(?!reduce \\(%\\)\")[\\s\\S])*?KeepTextureBox\\(\"(\\w+)\"\\);").Cast<System.Text.RegularExpressions.Match>()
            .ToDictionary(m => m.Groups[1].Value.ToLowerInvariant(), m => m.Groups[2].Value);
        foreach (var (key, label) in VehicleRigArgLine.KeepTextureGroups) Assert.Equal(key, boxes[label]);
        Assert.Equal(VehicleRigArgLine.KeepTextureGroups.Length, boxes.Count);
    }

    /// <summary>Blender has no such cut. Its script says so, and the three places that hold a recipe against Blender's output run
    /// it without the box - a ticked recipe is compared on everything else, not failed for a difference that is meant.</summary>
    [Fact]
    public void The_Blender_route_says_it_does_not_have_it_and_comparisons_leave_it_out()
    {
        string script = Repo("editor", "Tools~", "vehicle_rig.py");
        Assert.Contains("if any(a.strip().startswith(\"reducetexture=\") and a.strip() != \"reducetexture=\" for a in argv):\n    print(\"VEHICLE *** WARNING:", script.Replace("\r\n", "\n"));
        Assert.Contains("if (blendersCut) w.keepTexture = \"\";", Repo("editor", "VehicleLabWindow.cs"));
        Assert.Equal(2, Repo("editor", "VehicleGenerateAcceptanceTest.cs").Split(new[] { "blendersCut: true" }, StringSplitOptions.None).Length - 1);
        Assert.Contains("blendersCut: true", Repo("editor", "VehicleLabGateTest.cs"));

        string root = Path.Combine(Path.GetTempPath(), "haf-texreduce-" + Guid.NewGuid().ToString("N").Substring(0, 8)), recipes = Path.Combine(root, "r"); Directory.CreateDirectory(recipes);
        try
        {
            string source = Path.Combine(root, "a.glb").Replace('\\', '/'); File.WriteAllBytes(source, new byte[16]);
            File.WriteAllText(Path.Combine(recipes, "a.json"), "{\"srcFile\":\"" + source + "\",\"outGlb\":\"" + source + "_Spin.glb\",\"frames\":15,\"keepTexture\":\"bodies,deck\",\"parts\":[]}");
            var output = new StringWriter(); Assert.Equal(0, VehicleRigJobs.Run(new[] { recipes, Path.Combine(root, "w") }, output));
            Assert.StartsWith("JOB\ta\t", output.ToString()); Assert.DoesNotContain("reducetexture", output.ToString());
        }
        finally { Directory.Delete(root, true); }
    }
}
