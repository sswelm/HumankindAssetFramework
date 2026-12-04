using System;
using System.Collections.Generic;
using System.Linq;
using Xunit;

/// <summary>The fuse's "Fix z-fighting" pass (2026-12-04, editor/GlbDisconnectedParts.Layers.cs): a sheet lying within a
/// hair of another that looks the same way is lifted clear of it. The pass is driven directly here, on shapes built in the
/// test with z up: level quads of two triangles on vertices of their own, so each quad is a sheet. GAP is the distance two
/// layers must end apart; the pass lifts to a twentieth over it.</summary>
public class GlbFuseLayerTests
{
    const double Gap = 0.1, Rounding = 1e-6, Lifted = 1.05 * Gap;

    sealed class Model
    {
        public List<double> C = new List<double>(); public List<int> T = new List<int>(); public int Vertices;
        /// <summary>A level quad [x0,x1] x [y0,y1] at height z looking up (or down), on four vertices of its own; returns its first face.</summary>
        public int Quad(double x0, double x1, double y0, double y1, double z, bool down = false, double tilt = 0.0)
        {
            int f = T.Count / 3, v = Vertices; Vertices += 4;
            double[][] p = { new[] { x0, y0, z }, new[] { x1, y0, z + tilt * (x1 - x0) }, new[] { x1, y1, z + tilt * (x1 - x0) }, new[] { x0, y1, z } };
            int[] order = down ? new[] { 0, 2, 1, 0, 3, 2 } : new[] { 0, 1, 2, 0, 2, 3 };
            foreach (int k in order) { C.AddRange(p[k]); T.Add(v + k); }
            return f;
        }
        public GlbDisconnectedParts.LayerLift Run(bool[] drop = null) => GlbDisconnectedParts.FindLayerLift(C.ToArray(), T.ToArray(), Vertices, drop, Gap, Rounding);
        /// <summary>How far the face's three vertices moved along z (they must agree).</summary>
        public double Rise(GlbDisconnectedParts.LayerLift l, int face)
        {
            if (l.Shift == null) return 0.0;
            var z = Enumerable.Range(0, 3).Select(k => l.Shift[3 * T[3 * face + k] + 2]).ToArray();
            Assert.True(Math.Abs(z[0] - z[1]) < 1e-12 && Math.Abs(z[1] - z[2]) < 1e-12, "the face's corners moved by different amounts");
            for (int k = 0; k < 3; k++) { Assert.Equal(0.0, l.Shift[3 * T[3 * face + k]], 12); Assert.Equal(0.0, l.Shift[3 * T[3 * face + k] + 1], 12); }
            return z[0];
        }
    }

    [Fact]
    public void A_small_sheet_lying_exactly_on_a_large_one_is_lifted_and_the_large_one_stays()
    {
        var m = new Model(); int hull = m.Quad(0, 10, 0, 10, 0), band = m.Quad(2, 4, 2, 4, 0);
        var l = m.Run();
        Assert.Equal((1, 4, 2, 1, 0), (l.LayerPairs, l.FacesFound, l.FacesMoved, l.SheetsMoved, l.OwnSheetFaces));
        Assert.Equal(Lifted, m.Rise(l, band), 12); Assert.Equal(Lifted, m.Rise(l, band + 1), 12);
        Assert.Equal(0.0, m.Rise(l, hull), 12); Assert.Equal(0.0, m.Rise(l, hull + 1), 12);
        Assert.Equal(4, l.VerticesMoved); Assert.Equal(Lifted, l.HighestLift, 12);
        Assert.Equal((1, 0, 0), (l.Rounds, l.LeftPairs, l.LeftFaces));         // a second look finds nothing within the gap
        // the same whichever is listed first: it is the one more of whose surface lies on the other, not the later one
        var m2 = new Model(); int band2 = m2.Quad(2, 4, 2, 4, 0), hull2 = m2.Quad(0, 10, 0, 10, 0);
        var l2 = m2.Run();
        Assert.Equal(Lifted, m2.Rise(l2, band2), 12); Assert.Equal(0.0, m2.Rise(l2, hull2), 12);
    }

    [Fact]
    public void Where_the_model_says_which_lies_in_front_that_one_is_lifted_by_what_is_missing()
    {
        // the LARGE sheet a third of the gap above the small one: it is in front, so it rises, by the rest
        var m = new Model(); int big = m.Quad(0, 10, 0, 10, 0.03), small = m.Quad(2, 4, 2, 4, 0);
        var l = m.Run();
        Assert.Equal(1, l.LayerPairs);
        Assert.Equal(0.0, m.Rise(l, small), 12);
        Assert.Equal(Lifted - 0.03, m.Rise(l, big), 9);
        Assert.Equal(0, l.LeftFaces);
    }

    [Fact]
    public void Three_layers_on_each_other_end_a_gap_apart_each()
    {
        var m = new Model(); int a = m.Quad(0, 10, 0, 10, 0), b = m.Quad(1, 6, 1, 6, 0), c = m.Quad(2, 3, 2, 3, 0);
        var l = m.Run();
        Assert.Equal(0.0, m.Rise(l, a), 12);
        Assert.Equal(Lifted, m.Rise(l, b), 9);
        Assert.Equal(2 * Lifted, m.Rise(l, c), 9);
        Assert.Equal(0, l.LeftFaces);
    }

    [Fact]
    public void Faces_looking_opposite_ways_a_crossing_and_a_sheet_beyond_the_gap_are_not_layers()
    {
        var back = new Model(); back.Quad(0, 10, 0, 10, 0); back.Quad(2, 4, 2, 4, 0, down: true);
        var l = back.Run(); Assert.Equal(0, l.LayerPairs); Assert.Null(l.Shift);                      // a wall and its other side
        var cross = new Model(); cross.Quad(0, 10, 0, 10, 0); cross.Quad(2, 4, 2, 4, -0.1, tilt: 0.18);   // 10 degrees: it cuts through the large one
        l = cross.Run(); Assert.Equal(0, l.LayerPairs); Assert.Null(l.Shift);
        var far = new Model(); far.Quad(0, 10, 0, 10, 0); far.Quad(2, 4, 2, 4, 1.01 * Gap);
        l = far.Run(); Assert.Equal(0, l.LayerPairs); Assert.Null(l.Shift);
        var beside = new Model(); beside.Quad(0, 10, 0, 10, 0); beside.Quad(10, 12, 0, 10, 0);       // edge to edge: neither covers the other
        l = beside.Run(); Assert.Equal(0, l.LayerPairs); Assert.Null(l.Shift);
    }

    [Fact]
    public void A_sheet_lying_on_itself_is_counted_and_left()
    {
        // two triangles on each other that SHARE a vertex: one sheet. Each has a point the other covers (the large one's
        // point towards the shared corner lies inside the small one), so both are counted
        var m = new Model(); m.Vertices = 5;
        double[][] p = { new[] { 0.0, 0, 0 }, new[] { 4.0, 0, 0 }, new[] { 0.0, 4, 0 }, new[] { 3.0, 0, 0 }, new[] { 0.0, 3, 0 } };
        foreach (int k in new[] { 0, 1, 2, 0, 3, 4 }) { m.C.AddRange(p[k]); m.T.Add(k); }
        var l = m.Run();
        Assert.Equal((0, 2), (l.LayerPairs, l.OwnSheetFaces)); Assert.Null(l.Shift);
        Assert.Contains("2 face(s) lie on a face of their own sheet and are left", GlbDisconnectedParts.LayerLiftLine(l, Gap));
    }

    [Fact]
    public void A_face_left_out_of_the_output_is_no_layer()
    {
        var m = new Model(); int hull = m.Quad(0, 10, 0, 10, 0), band = m.Quad(2, 4, 2, 4, 0);
        var drop = new bool[4]; drop[band] = drop[band + 1] = true;
        var l = m.Run(drop);
        Assert.Equal(0, l.LayerPairs); Assert.Null(l.Shift);
    }

    [Fact]
    public void Only_the_faces_that_lie_on_the_other_sheet_move_and_their_sheet_follows_at_the_shared_vertices()
    {
        // a strip of two quads on shared vertices: the first lies on the hull, the second - from 9.9 on - has none of its
        // four points over it (the hull ends at 10) and hangs out past its edge
        var m = new Model(); int hull = m.Quad(0, 10, 0, 10, 0);
        int v = m.Vertices; m.Vertices += 6;
        double[][] p = { new[] { 8.0, 2, 0 }, new[] { 9.9, 2, 0 }, new[] { 9.9, 4, 0 }, new[] { 8.0, 4, 0 }, new[] { 12.0, 2, 0 }, new[] { 12.0, 4, 0 } };
        int strip = m.T.Count / 3;
        foreach (int k in new[] { 0, 1, 2, 0, 2, 3, 1, 4, 5, 1, 5, 2 }) { m.C.AddRange(p[k]); m.T.Add(v + k); }
        var l = m.Run();
        Assert.Equal(1, l.LayerPairs);
        Assert.Equal(2, l.FacesMoved);                                            // the two faces over the hull
        foreach (int k in new[] { 0, 1, 2, 3 }) Assert.Equal(Lifted, l.Shift[3 * (v + k) + 2], 12);
        foreach (int k in new[] { 4, 5 }) Assert.Equal(0.0, l.Shift[3 * (v + k) + 2], 12);   // the far end stays; the outer quad bends by a hair
        Assert.Equal(0.0, m.Rise(l, hull), 12);
    }

    [Fact]
    public void Seven_layers_on_each_other_all_end_a_gap_apart()
    {
        // each look lifts three layers deep and there are four looks: a stack of seven needs both
        var m = new Model(); var q = new List<int>();
        for (int i = 0; i < 7; i++) q.Add(m.Quad(i, 14 - i, i, 14 - i, 0));
        var l = m.Run();
        for (int i = 0; i < 7; i++) Assert.Equal(i * Lifted, m.Rise(l, q[i]), 9);
        Assert.Equal((0, 0), (l.LeftPairs, l.LeftFaces));
    }

    [Fact]
    public void A_face_that_only_lies_under_a_sheet_above_it_does_not_move_with_its_sheet()
    {
        // a strip of two quads joined by shared vertices, lying 0.03 over a hull that reaches only under its first quad;
        // a small plate lies 0.03 over the strip's SECOND quad. The strip is lifted where it lies on the hull; its second
        // quad touches only the plate above it and keeps its far corners (the plate is lifted off it in turn).
        var m = new Model(); int hull = m.Quad(0, 10, 0, 10, 0);
        int v = m.Vertices; m.Vertices += 6;
        double[][] p = { new[] { 6.0, 2, 0.03 }, new[] { 9.9, 2, 0.03 }, new[] { 9.9, 4, 0.03 }, new[] { 6.0, 4, 0.03 }, new[] { 14.0, 2, 0.03 }, new[] { 14.0, 4, 0.03 } };
        foreach (int k in new[] { 0, 1, 2, 0, 2, 3, 1, 4, 5, 1, 5, 2 }) { m.C.AddRange(p[k]); m.T.Add(v + k); }
        int plate = m.Quad(11, 13, 2.2, 3.8, 0.06);
        var l = m.Run();
        Assert.Equal(2, l.LayerPairs);
        foreach (int k in new[] { 4, 5 }) Assert.Equal(0.0, l.Shift[3 * (v + k) + 2], 12);      // the strip's far end: not moved
        Assert.True(l.Shift[3 * v + 2] > 0.07, "the strip was not lifted off the hull");
        Assert.True(m.Rise(l, plate) > 0.07, "the plate was not lifted off the strip");
        Assert.Equal(0.0, m.Rise(l, hull), 12);
    }

    [Fact]
    public void The_line_says_what_was_found_lifted_and_left()
    {
        var m = new Model(); m.Quad(0, 10, 0, 10, 0); m.Quad(2, 4, 2, 4, 0);
        string line = GlbDisconnectedParts.LayerLiftLine(m.Run(), Gap);
        Assert.StartsWith("z-fighting: 1 pair(s) of sheets lay within 0.1 of each other looking the same way (4 face(s)); the one on top lifted clear: 2 face(s) of 1 sheet(s), 4 vertices, by up to 0.105, in 1 look(s); after it 0 face(s) of 0 pair(s) still lie within that of another sheet;", line);
        var none = new Model(); none.Quad(0, 10, 0, 10, 0);
        Assert.Null(GlbDisconnectedParts.LayerLiftLine(none.Run(), Gap));
        Assert.Equal(0.0006, GlbDisconnectedParts.LayerGapOfLongest);
    }
}
