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
        public int Quad(double x0, double x1, double y0, double y1, double z, bool down = false, double tilt = 0.0, bool otherDiagonal = false)
        {
            int f = T.Count / 3, v = Vertices; Vertices += 4;
            double[][] p = { new[] { x0, y0, z }, new[] { x1, y0, z + tilt * (x1 - x0) }, new[] { x1, y1, z + tilt * (x1 - x0) }, new[] { x0, y1, z } };
            int[] order = down ? new[] { 0, 2, 1, 0, 3, 2 } : otherDiagonal ? new[] { 0, 1, 3, 1, 2, 3 } : new[] { 0, 1, 2, 0, 2, 3 };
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
        // each look lifts three layers deep: a stack of seven, largest first, needs a second look
        var m = new Model(); var q = new List<int>();
        for (int i = 0; i < 7; i++) q.Add(m.Quad(i, 14 - i, i, 14 - i, 0));
        var l = m.Run();
        for (int i = 0; i < 7; i++) Assert.Equal(i * Lifted, m.Rise(l, q[i]), 9);
        Assert.Equal((0, 0), (l.LeftPairs, l.LeftFaces));
    }

    [Theory]
    [InlineData(5, 1.0, false)] [InlineData(5, 1.0, true)] [InlineData(5, 0.4, false)] [InlineData(5, 0.4, true)]
    [InlineData(8, 0.4, false)] [InlineData(8, 0.4, true)] [InlineData(12, 0.4, true)] [InlineData(12, 0.4, false)]
    public void Nested_sheets_end_smallest_on_top(int count, double step, bool smallestFirst)
    {
        // The bounded lift is the same in either listing order, even after several looks.
        var m = new Model(); var q = new int[count];
        for (int k = 0; k < count; k++) { int i = smallestFirst ? count - 1 - k : k; double a = i * step / 2; q[i] = m.Quad(a, 14 - a, a, 14 - a, 0); }
        var l = m.Run();
        for (int i = 0; i < count; i++) Assert.Equal(i * Lifted, m.Rise(l, q[i]), 9);
        Assert.Equal((0, 0), (l.LeftPairs, l.LeftFaces));
    }

    [Fact]
    public void A_circular_order_is_left_while_a_separate_stack_still_moves()
    {
        var m = new Model();
        void Sheet(double ax, double ay, double az, double bx, double by, double bz, double peakX, double peakY)
        {
            int a = m.Quad(ax, ax + 2, ay, ay + 2, az);
            int b = m.Quad(bx, bx + 2, by, by + 2, bz);
            m.C.AddRange(new[] { ax, ay, az, bx, by, bz, peakX, peakY, 500.0 });
            m.T.AddRange(new[] { m.T[3 * a], m.T[3 * b], m.Vertices++ });
        }
        // A over B at the origin, B over C at (20, 0), and C over A at (10, 20).
        Sheet(0, 0, 0.03, 10, 20, 0, 5, 10);
        Sheet(0, 0, 0, 20, 0, 0.03, 10, -5);
        Sheet(20, 0, 0, 10, 20, 0.03, 15, 10);
        int cycleVertices = m.Vertices;
        m.Quad(40, 50, 0, 10, 0);
        int plate = m.Quad(42, 44, 2, 4, 0);
        var l = m.Run();
        Assert.All(l.Shift.Take(3 * cycleVertices), shift => Assert.Equal(0.0, shift));
        Assert.Equal(Lifted, m.Rise(l, plate), 9);
        Assert.Equal((3, 3, 12), (l.BlockedSheets, l.LeftPairs, l.LeftFaces));
        Assert.Contains("3 sheet(s) blocked by a circular order", GlbDisconnectedParts.LayerLiftLine(l, Gap));
    }

    [Fact]
    public void Shallower_than_five_degrees_can_still_be_a_crossing()
    {
        var m = new Model();
        m.Quad(0, 10, 0, 10, 0);
        m.Quad(2, 4, 2, 4, -0.03, tilt: 0.03);
        var l = m.Run();
        Assert.Equal((1, 1, 1), (l.LayerPairs, l.ConflictingPairs, l.LeftPairs));
        Assert.Null(l.Shift);
    }

    [Fact]
    public void Opposing_faces_of_thin_closed_plates_cannot_set_a_layer_order()
    {
        var m = new Model();
        void Box(double bottom, double top)
        {
            int v = m.Vertices;
            m.Vertices += 8;
            double[][] points = { new[] { 0.0, 0, bottom }, new[] { 10.0, 0, bottom }, new[] { 10.0, 10, bottom }, new[] { 0.0, 10, bottom },
                                  new[] { 0.0, 0, top }, new[] { 10.0, 0, top }, new[] { 10.0, 10, top }, new[] { 0.0, 10, top } };
            foreach (int i in new[] { 4, 5, 6, 4, 6, 7, 0, 2, 1, 0, 3, 2, 0, 1, 5, 0, 5, 4,
                                      1, 2, 6, 1, 6, 5, 2, 3, 7, 2, 7, 6, 3, 0, 4, 3, 4, 7 })
            {
                m.C.AddRange(points[i]);
                m.T.Add(v + i);
            }
        }
        Box(0, 0.05);
        Box(0.06, 0.11);
        var l = m.Run();
        Assert.Equal(1, l.ConflictingPairs);
        Assert.Null(l.Shift);
        Assert.Contains("1 pair(s) with conflicting heights", GlbDisconnectedParts.LayerLiftLine(l, Gap));
    }

    [Fact]
    public void A_sample_counts_once_against_overlapping_faces_of_the_same_sheet()
    {
        var m = new Model();
        int baseFace = m.Quad(0, 10, 0, 10, 0);
        int overlay = m.Quad(1.65, 8.35, 1.65, 8.35, 0);
        m.C.AddRange(m.C.Skip(9 * overlay).ToArray());
        m.T.AddRange(m.T.Skip(3 * overlay).ToArray());
        // All four samples per base face hit each of two coincident patches of the overlay.
        // The double hit used to give the base a coverage fraction of two and put it on top.
        var l = m.Run();
        Assert.Equal(0.0, m.Rise(l, baseFace), 12);
        Assert.Equal(Lifted, m.Rise(l, overlay), 9);
    }

    [Theory]
    [InlineData(false)] [InlineData(true)]
    public void A_stack_deeper_than_four_lifts_reach_stops_at_their_limit_and_the_line_says_what_is_left(bool smallestFirst)
    {
        // sixteen nested sheets on each other: a look lifts by 3.15 gaps at most and four looks lift, so twelve layers
        // are parted (review of Codex's push to PR #339, 2026-12-05: with the limit of a look planted away the whole
        // stack went up 15.75 gaps in one look and no test said so). The last four end at one height, and are said.
        const int count = 16;
        var m = new Model(); var q = new int[count];
        for (int k = 0; k < count; k++) { int i = smallestFirst ? count - 1 - k : k; double a = i * 0.4 / 2; q[i] = m.Quad(a, 14 - a, a, 14 - a, 0); }
        var l = m.Run();
        for (int i = 0; i < count; i++) Assert.Equal(Math.Min(i, 12) * Lifted, m.Rise(l, q[i]), 9);
        Assert.Equal(12 * Lifted, l.HighestLift, 9);
        Assert.Equal((4, 6, 8), (l.Rounds, l.LeftPairs, l.LeftFaces));
        Assert.Contains("in 4 look(s); after it 8 face(s) of 6 pair(s) still lie within that of another sheet", GlbDisconnectedParts.LayerLiftLine(l, Gap));
    }

    [Fact]
    public void A_point_under_two_faces_of_one_sheet_counts_the_nearer_and_the_three_end_a_gap_apart()
    {
        // one sheet above AND below the hull at the hull face's middle: a patch 0.3 of the gap over it, and 0.8 of the
        // gap under it a long sliver whose own four points lie outside the hull (joined to the patch by an upright
        // face). The middle point counts the nearer face, so the patch is in front and its sheet rises - the sliver
        // with it, to 0.05 of the gap under the hull; the next look lifts the hull off the sliver, the third the patch
        // off the hull. (Counting the farther face, planted, the pair contradicts itself and nothing moves.)
        var m = new Model();
        int hull = m.Quad(0, 10, 0, 10, 0);
        int patchVertex = m.Vertices, patch = m.Quad(6, 7.4, 2.8, 3.9, 0.03);
        int sliverVertex = m.Vertices; m.Vertices += 3;
        m.C.AddRange(new[] { 6.667, -200, -0.08, 7.0, 3.9, -0.08, 6.33, 3.9, -0.08 }); m.T.AddRange(new[] { sliverVertex, sliverVertex + 1, sliverVertex + 2 });
        int foot = m.Vertices++;
        m.C.AddRange(new[] { 6, 2.8, 0.03, 7.0, 3.9, -0.08, 6, 2.8, -5.0 }); m.T.AddRange(new[] { patchVertex, sliverVertex + 1, foot });
        var l = m.Run();
        Assert.Equal((1, 0, 3, 0, 0), (l.LayerPairs, l.ConflictingPairs, l.Rounds, l.LeftPairs, l.LeftFaces));
        Assert.Equal(0.1, m.Rise(l, hull), 9); Assert.Equal(0.0, l.Shift[3 * 3 + 2], 12);   // the hull face under the patch; its neighbour's own corner stays
        Assert.Equal(0.175, m.Rise(l, patch + 1), 9);
        for (int k = 0; k < 3; k++) Assert.Equal(0.075, l.Shift[3 * (sliverVertex + k) + 2], 9);
        // patch 0.205, hull 0.1, sliver -0.005: a gap and a twentieth between each two
    }

    [Fact]
    public void A_contradiction_that_a_lift_brings_about_is_counted_and_said()
    {
        // a plate on a hull, and over the plate a strip just beyond the gap: level at 1.01 gaps over one half, rising
        // to 1.17 over the other. The first look sees one pair and lifts the plate 1.05 gaps - to over the strip's
        // level half and under its rising half. The second look finds that pair, contradicting itself, and leaves it.
        var m = new Model();
        int hull = m.Quad(0, 10, 0, 10, 0), plate = m.Quad(2, 6, 2, 6, 0);
        int s = m.Vertices; m.Vertices += 6;
        double[][] p = { new[] { 2.0, 2, 0.101 }, new[] { 4.0, 2, 0.101 }, new[] { 4.0, 6, 0.101 }, new[] { 2.0, 6, 0.101 }, new[] { 6.0, 2, 0.117 }, new[] { 6.0, 6, 0.117 } };
        foreach (int k in new[] { 0, 1, 2, 0, 2, 3, 1, 4, 5, 1, 5, 2 }) { m.C.AddRange(p[k]); m.T.Add(s + k); }
        var l = m.Run();
        Assert.Equal(Lifted, m.Rise(l, plate), 9); Assert.Equal(0.0, m.Rise(l, hull), 12);
        for (int k = 0; k < 6; k++) Assert.Equal(0.0, l.Shift[3 * (s + k) + 2], 12);
        Assert.Equal((1, 1, 1, 1, 6), (l.LayerPairs, l.ConflictingPairs, l.Rounds, l.LeftPairs, l.LeftFaces));
        Assert.Contains("after it 6 face(s) of 1 pair(s) still lie within that of another sheet; 1 pair(s) with conflicting heights", GlbDisconnectedParts.LayerLiftLine(l, Gap));
    }

    [Fact]
    public void A_copy_of_a_sheet_with_its_faces_in_another_order_is_lifted_when_it_is_the_later_one()
    {
        // a sheet of 72 faces on shared vertices and its exact copy, the copy's faces listed in another order: the same
        // shares, the same areas - to the last place or not, as the sums fall - so the later sheet rises, whichever is it.
        foreach (bool copyFirst in new[] { false, true })
        {
            var m = new Model(); var first = new int[2];
            for (int which = 0; which < 2; which++)
            {
                bool shuffled = (which == 0) == copyFirst; int v = m.Vertices; m.Vertices += 49; first[which] = m.T.Count / 3;
                var faces = new List<int[]>();
                for (int j = 0; j < 6; j++) for (int i = 0; i < 6; i++) { int a = 7 * j + i; faces.Add(new[] { a, a + 1, a + 8 }); faces.Add(new[] { a, a + 8, a + 7 }); }
                for (int k = 0; k < 72; k++)
                    foreach (int a in faces[shuffled ? k * 29 % 72 : k]) { m.C.Add(0.37 + 1.3 * (a % 7)); m.C.Add(0.11 + 0.7 * (a / 7)); m.C.Add(0.0); m.T.Add(v + a); }
            }
            var l = m.Run();
            Assert.Equal(1, l.LayerPairs);
            Assert.Equal(0.0, m.Rise(l, first[0]), 12); Assert.Equal(Lifted, m.Rise(l, first[1]), 9); Assert.Equal(72, l.FacesMoved);
        }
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

    [Theory]
    [InlineData(9.6258)] [InlineData(9.7)] [InlineData(11.31)] [InlineData(13.9)]
    public void The_smaller_of_two_sheets_on_each_other_is_lifted_whatever_its_size_and_place_in_the_list(double side)
    {
        // (review of PR #339: the shares of surface were compared for plain inequality, and a sum taken in quarters differed
        // from the same sum taken whole by one unit in the last place - the LARGE sheet rose over a small one of side 9.6258)
        foreach (bool smallFirst in new[] { false, true })
        {
            var m = new Model(); double a = (14 - side) / 2; int big, small;
            if (smallFirst) { small = m.Quad(a, a + side, a, a + side, 0); big = m.Quad(0, 14, 0, 14, 0); }
            else { big = m.Quad(0, 14, 0, 14, 0); small = m.Quad(a, a + side, a, a + side, 0); }
            var l = m.Run();
            Assert.Equal(Lifted, m.Rise(l, small), 9); Assert.Equal(0.0, m.Rise(l, big), 12);
        }
    }

    [Fact]
    public void Of_two_equal_sheets_on_each_other_the_later_one_is_lifted()
    {
        // two unit quads on the same place, cut along opposite diagonals: every triangle's middle lies exactly on the other
        // quad's diagonal - on an edge, in both of the other's triangles or in neither as the last place of a sum falls.
        // A point on an edge is on no face; the shares are equal, the areas are equal: the later one. At 400 places.
        for (int i = 0; i < 20; i++)
            for (int j = 0; j < 20; j++)
            {
                double x = i * 0.137, y = j * 0.291;
                var m = new Model(); int first = m.Quad(x, x + 1, y, y + 1, 0), later = m.Quad(x, x + 1, y, y + 1, 0, otherDiagonal: true);
                var l = m.Run();
                Assert.True(l.LayerPairs == 1 && m.Rise(l, first) == 0.0 && Math.Abs(m.Rise(l, later) - Lifted) < 1e-9, "at " + x + ", " + y + ": the first rose " + m.Rise(l, first) + ", the later " + m.Rise(l, later));
            }
    }

    [Theory]
    [InlineData(3e-6)] [InlineData(0.004)]
    public void One_corner_a_hair_low_does_not_put_the_hull_on_top_of_the_band(double low)
    {
        // (review of PR #339: a band on a hull with one corner 0.000003 under it. That one corner's point counted as "the
        // hull lies above", the measured order then overruled the shares, and the whole hull - area 100 - was lifted.)
        // At 0.004 - a twenty-fifth of the gap - the point nearest that corner IS under the hull by more than the band of
        // "on each other", the other three of each triangle are not: one point in four does not make an order.
        var m = new Model(); int hull = m.Quad(0, 10, 0, 10, 0), band = m.Quad(2, 4, 2, 4, 0);
        m.C[9 * band + 2] -= low; m.C[9 * (band + 1) + 2] -= low;      // corner 0 of the band, in both its triangles
        var l = m.Run();
        Assert.Equal(0.0, m.Rise(l, hull), 12); Assert.Equal(0.0, m.Rise(l, hull + 1), 12);
        Assert.True(l.Shift[3 * m.T[3 * band + 1] + 2] > Gap, "the band was not lifted");
        Assert.Equal(2, l.FacesMoved);
    }

    [Fact]
    public void A_band_a_hundredth_of_the_gap_under_its_hull_is_on_it_and_is_the_one_lifted()
    {
        // within a fiftieth of the gap two sheets lie ON each other and the shares decide; the model's own order counts
        // beyond that. (With the model's rounding as that band, this band - all of it 0.001 under the hull - made the
        // hull the top layer.)
        var m = new Model(); int hull = m.Quad(0, 10, 0, 10, 0), band = m.Quad(2, 4, 2, 4, -0.001);
        var l = m.Run();
        Assert.Equal(0.0, m.Rise(l, hull), 12); Assert.Equal(Lifted, m.Rise(l, band), 9);
    }

    [Fact]
    public void A_face_wound_both_ways_on_shared_vertices_has_no_way_to_go_and_is_not_counted_as_moved()
    {
        // a hull seen from both sides (two sheets, back to back) and on it one triangle wound both ways on the same three
        // vertices: each winding lies on the hull side that looks its way, and the two pull the vertices opposite ways.
        var m = new Model(); m.Quad(0, 10, 0, 10, 0); m.Quad(0, 10, 0, 10, 0, down: true);
        int v = m.Vertices; m.Vertices += 3;
        double[][] p = { new[] { 2.0, 2, 0 }, new[] { 4.0, 2, 0 }, new[] { 2.0, 4, 0 } };
        foreach (int k in new[] { 0, 1, 2, 1, 0, 2 }) { m.C.AddRange(p[k]); m.T.Add(v + k); }
        var l = m.Run();
        Assert.Equal(0, l.FacesMoved); Assert.Null(l.Shift); Assert.Equal(0, l.Rounds);
        // with a plate beside it that does move: the plate's two faces are the faces moved, the triangle's are not
        int plate = m.Quad(6, 8, 6, 8, 0);
        l = m.Run();
        Assert.Equal(Lifted, m.Rise(l, plate), 9); Assert.Equal(2, l.FacesMoved); Assert.Equal(0.0, l.Shift[3 * v + 2], 12);
    }

    [Fact]
    public void A_second_look_moves_each_corner_by_its_own_vertex()
    {
        // the strip of two quads from above with every triangle handed over in the OTHER winding's corner order - corners and
        // vertex numbers alike, as the fuse hands over a rewound face - and a sheet 1.6 gaps up over its far end. The strip
        // looks down now, so it is no layer of the hull; turned back it is, and what the second look sees must be the strip
        // where the first look put it: the far sheet stays. (Review of PR #339: corners in the final winding with vertex
        // numbers in the source's order lifted that far sheet by 0.42 of the gap.)
        var m = new Model(); int hull = m.Quad(0, 10, 0, 10, 0);
        int v = m.Vertices; m.Vertices += 6;
        double[][] p = { new[] { 8.0, 2, 0 }, new[] { 9.9, 2, 0 }, new[] { 9.9, 4, 0 }, new[] { 8.0, 4, 0 }, new[] { 14.0, 2, 0 }, new[] { 14.0, 4, 0 } };
        int strip = m.T.Count / 3;
        foreach (int k in new[] { 0, 1, 2, 0, 2, 3, 1, 4, 5, 1, 5, 2 }) { m.C.AddRange(p[k]); m.T.Add(v + k); }
        int far = m.Quad(12.5, 13.9, 2.2, 3.8, 1.6 * Gap);
        var l = m.Run();
        Assert.Equal(Lifted, l.Shift[3 * v + 2], 9);
        Assert.Equal(0.0, m.Rise(l, far), 12); Assert.Equal(0.0, m.Rise(l, hull), 12);
        Assert.Equal((1, 0), (l.Rounds, l.LeftFaces));
    }

    [Fact]
    public void The_line_says_what_was_found_lifted_and_left()
    {
        var m = new Model(); m.Quad(0, 10, 0, 10, 0); m.Quad(2, 4, 2, 4, 0);
        string line = GlbDisconnectedParts.LayerLiftLine(m.Run(), Gap);
        Assert.StartsWith("z-fighting: 1 pair(s) of sheets lay within 0.1 of each other looking the same way (4 face(s)); the one on top lifted clear: 2 face(s) of 1 sheet(s), 4 vertices, by up to 0.105, in 1 look(s); after it 0 face(s) of 0 pair(s) still lie within that of another sheet;", line);
        var none = new Model(); none.Quad(0, 10, 0, 10, 0);
        Assert.Equal("z-fighting: no two sheets of this group lie within 0.1 of each other looking the same way", GlbDisconnectedParts.LayerLiftLine(none.Run(), Gap));   // the box was ticked: the report says so
        Assert.Equal(0.0006, GlbDisconnectedParts.LayerGapOfLongest);
    }
}
