using System;
using System.Collections.Generic;
using System.Linq;
using Newtonsoft.Json.Linq;
using Xunit;

// A CORNER'S NORMAL FOLLOWS ITS OWN FACE (2026-12-25, the Heavy Xebec's lateen sails). The fuse keeps a vertex's authored
// normal with ONE sign, by the sum of the vertex's faces - and a vertex can be shared by faces that end up facing opposite
// ways. A sail built as a thin pillow (two skins a hair apart, authored facing each other) pinches shut at its corners:
// the two skins' last triangles lie in one place, wound opposite ways, a doubled pair that keeps its authored winding
// while the skins are turned outward, and each of them shares two vertices with the next face of its own skin. The
// smaller side of each shared vertex was written with the normal of the far side. Now a corner whose vertex normal points
// more than 120 degrees away from its own face carries that normal turned over, on an output vertex of its own.
// Every expectation below is derived from the fixture and the rule as stated in GlbDisconnectedParts.cs ("a corner's
// normal follows its own face"), never from what the code writes.
public partial class GlbFuseTests
{
    // One part: two skins over x 0..10, y 7..17, standing over the hull box, at z = 3 (A) and z = 3.02 (B), that meet on the
    // line x = 10 (P at y 7, Q at y 17, z = 3.01) and each run on into one tip triangle to T = (tipX, 12, 3.01): the two tips
    // lie in one place.
    //   vertices  A: 0 (0,7) 1 (0,17) 2 P 3 Q 4 T      B: 5 (0,7) 6 (0,17) 7 P 8 Q 9 T
    //   faces     0, 1 skin A   2, 3 skin B   4 tip A   5 tip B
    // inward: the skins face each other (A looks +Z at B, B looks -Z at A), the way the sail was authored; otherwise away from
    //         each other. Each tip is wound like the skin it shares its vertices with, and every vertex carries its skin's
    //         authored normal.
    // uvShiftB: skin B's texture coordinates are skin A's moved by this much (0: a vertex of B and the vertex of A in the same
    //         place carry the same coordinates).
    static Part PinchedSail(bool inward, float tipX = 14f, float uvShiftB = 0f)
    {
        var pos = new float[]
        {
            0, 7, 3f,   0, 17, 3f,   10, 7, 3.01f,   10, 17, 3.01f,   tipX, 12, 3.01f,
            0, 7, 3.02f,   0, 17, 3.02f,   10, 7, 3.01f,   10, 17, 3.01f,   tipX, 12, 3.01f,
        };
        var nrm = new List<float>(); var uvs = new List<float>();
        for (int i = 0; i < 10; i++)
        {
            bool skinA = i < 5;
            nrm.AddRange(new[] { 0f, 0f, skinA == inward ? 1f : -1f });   // A below B: facing each other is A up (+Z), B down
            uvs.Add(pos[i * 3] / 40f + (skinA ? 0f : uvShiftB)); uvs.Add(pos[i * 3 + 1] / 40f);
        }
        // +Z as written: (0, 2, 3) and (0, 3, 1) for a skin, (3, 2, 4) for its tip (it runs along P-Q the other way: wound alike)
        int[] Wound(bool up, int a, int b, int c) => up ? new[] { a, b, c } : new[] { a, c, b };
        var idx = new List<int>();
        bool aUp = inward, bUp = !inward;
        idx.AddRange(Wound(aUp, 0, 2, 3)); idx.AddRange(Wound(aUp, 0, 3, 1));
        idx.AddRange(Wound(bUp, 5, 7, 8)); idx.AddRange(Wound(bUp, 5, 8, 6));
        idx.AddRange(Wound(aUp, 3, 2, 4));
        idx.AddRange(Wound(bUp, 8, 7, 9));
        return new Part { Name = "Sail", Positions = pos, Normals = nrm.ToArray(), Uvs = uvs.ToArray(), Indices = idx.ToArray() };
    }

    // the written faces of a fused node: the three corners' places, texture coordinates and stored normals, the winding's
    // normal, and how many of the three corners carry a stored normal that looks behind the face (lit from the wrong side)
    sealed class WrittenFace
    {
        public double[][] P, Uv, N; public double[] Winding; public uint[] Index;
        public int CornersBehind(double cosine = 0.0)
        {
            double wl = Math.Sqrt(Winding[0] * Winding[0] + Winding[1] * Winding[1] + Winding[2] * Winding[2]); int behind = 0;
            foreach (double[] n in N)
            {
                double nl = Math.Sqrt(n[0] * n[0] + n[1] * n[1] + n[2] * n[2]);
                if (Winding[0] * n[0] + Winding[1] * n[1] + Winding[2] * n[2] < cosine * wl * nl) behind++;
            }
            return behind;
        }
        public bool At(params double[][] places) => places.All(q => P.Any(p => Math.Abs(p[0] - q[0]) < 1e-3 && Math.Abs(p[1] - q[1]) < 1e-3 && Math.Abs(p[2] - q[2]) < 5e-3));
    }
    static List<WrittenFace> WrittenFaces(GlbDisconnectedParts.Result r, string node)
    {
        var g = Read(r.Bytes); var faces = new List<WrittenFace>();
        foreach (JObject prim in g.Primitives(g.Node(node)))
        {
            var attrs = (JObject)prim["attributes"];
            float[] p = g.Floats(attrs.Value<int>("POSITION"), 3), n = g.Floats(attrs.Value<int>("NORMAL"), 3);
            float[] uv = attrs["TEXCOORD_0"] != null ? g.Floats(attrs.Value<int>("TEXCOORD_0"), 2) : null;
            uint[] ix = g.Indices(prim.Value<int>("indices"));
            for (int t = 0; t < ix.Length; t += 3)
            {
                double[] V(float[] a, int c, int comps) => Enumerable.Range(0, comps).Select(k => (double)a[ix[t + c] * comps + k]).ToArray();
                double[] a0 = V(p, 0, 3), b0 = V(p, 1, 3), c0 = V(p, 2, 3);
                double[] e1 = { b0[0] - a0[0], b0[1] - a0[1], b0[2] - a0[2] }, e2 = { c0[0] - a0[0], c0[1] - a0[1], c0[2] - a0[2] };
                faces.Add(new WrittenFace
                {
                    P = new[] { a0, b0, c0 }, N = new[] { V(n, 0, 3), V(n, 1, 3), V(n, 2, 3) },
                    Uv = uv == null ? null : new[] { V(uv, 0, 2), V(uv, 1, 2), V(uv, 2, 2) },
                    Winding = new[] { e1[1] * e2[2] - e1[2] * e2[1], e1[2] * e2[0] - e1[0] * e2[2], e1[0] * e2[1] - e1[1] * e2[0] },
                    Index = new[] { ix[t], ix[t + 1], ix[t + 2] },
                });
            }
        }
        return faces;
    }
    static readonly double[] SailP = { 10, 7, 3.01 }, SailQ = { 10, 17, 3.01 }, SailA0 = { 0, 7, 3 }, SailB0 = { 0, 7, 3.02 };
    static GlbDisconnectedParts.Result FuseSail(Part sail) => GlbDisconnectedParts.FuseNodes(BuildGlb(Box("Hull", 6, 0, 0, 0, inward: false), sail), new[] { 1 }, 0.0);
    static int WrittenVertices(GlbDisconnectedParts.Result r, string node) { var g = Read(r.Bytes); return VertexCount(g, g.Node(node)); }

    [Theory]
    // A tip of 20 (the triangle P, Q, (14, 12)) beside skin faces of 50 each: at P and at Q the skin outvotes the tip, and the
    // TIP's two corners there get the far side's normal - 2 corners of 1 face per skin.
    [InlineData(14f, 4, 2)]
    // A tip of 120 (to (34, 12)), as on the Xebec, where the tip was the larger: at P it outvotes the one skin face there (50),
    // at Q the two (100), and the SKIN's corners get the far side's normal - face 0 at P and Q, face 1 at Q: 3 corners of 2
    // faces per skin.
    [InlineData(34f, 6, 4)]
    public void A_corner_beside_a_doubled_tip_is_not_lit_from_behind(float tipX, int corners, int ofFaces)
    {
        var r = FuseSail(PinchedSail(inward: true, tipX: tipX));
        Assert.Contains(r.Details, d => d.StartsWith("twins: 1 face(s) coincide with another face wound the other way", StringComparison.Ordinal));
        var faces = WrittenFaces(r, "Sail_Fused");
        Assert.Equal(6, faces.Count);
        // the fixture's point: the passes turn both skins outward (A, at z = 3, down; B, at z = 3.02, up)...
        var skinA = faces.Where(f => f.At(SailA0)).ToList(); var skinB = faces.Where(f => f.At(SailB0)).ToList();
        Assert.Equal(2, skinA.Count); Assert.Equal(2, skinB.Count);
        Assert.All(skinA, f => Assert.True(f.Winding[2] < 0, "skin A was authored facing B and must be turned away from it"));
        Assert.All(skinB, f => Assert.True(f.Winding[2] > 0, "skin B was authored facing A and must be turned away from it"));
        Assert.Equal(4, r.FacesRewound);
        // ...and the pair of tips keeps its authored winding, one each way
        double[] tip = { tipX, 12, 3.01 };
        var tips = faces.Where(f => f.At(SailP, SailQ, tip)).ToList();
        Assert.Equal(2, tips.Count);
        Assert.Equal(1, tips.Count(f => f.Winding[2] > 0)); Assert.Equal(1, tips.Count(f => f.Winding[2] < 0));
        // no corner of any face carries a normal that looks behind its face
        Assert.All(faces, f => Assert.Equal(0, f.CornersBehind()));
        Assert.Contains(r.Details, d => d.StartsWith($"normals: {corners} corner(s) of {ofFaces} face(s) carry their vertex's normal turned over", StringComparison.Ordinal));
        // every one of them at P or Q, where the passes turned the skin's faces and left the tip's: none was wound so in the source
        Assert.Contains(r.Details, d => d.StartsWith("normals:", StringComparison.Ordinal) && d.EndsWith($"({corners} at a vertex the winding passes turned some faces of and not others, 0 wound that way in the source)", StringComparison.Ordinal));
        // every written vertex still carries the texture coordinates of its place (x / 40, y / 40 on both skins)
        Assert.All(faces, f => { for (int c = 0; c < 3; c++) { Assert.Equal(f.P[c][0] / 40.0, f.Uv[c][0], 5); Assert.Equal(f.P[c][1] / 40.0, f.Uv[c][1], 5); } });
        // A turned-over normal is a vertex of its own only where the place has no vertex like it already: here skin B's vertex
        // at P carries what tip A's corner at P needs (the same place, the same coordinates, the normal that looks up), and so
        // on round - the ten vertices the part came with are the ten that are written
        Assert.Equal(10, WrittenVertices(r, "Sail_Fused"));
    }

    [Fact]
    public void A_turned_over_normal_is_written_on_a_vertex_of_its_own_when_the_place_has_none_like_it()
    {
        // The same sail with skin B's texture coordinates moved: B's vertices at P and Q no longer stand in for the corners of
        // skin A's tip, and the other way round - each of the four corners gets a vertex: 10 + 4
        var r = FuseSail(PinchedSail(inward: true, uvShiftB: 0.25f));
        var faces = WrittenFaces(r, "Sail_Fused");
        Assert.All(faces, f => Assert.Equal(0, f.CornersBehind()));
        Assert.Contains(r.Details, d => d.StartsWith("normals: 4 corner(s) of 2 face(s)", StringComparison.Ordinal));
        Assert.Equal(14, WrittenVertices(r, "Sail_Fused"));
        // each face keeps its own skin's coordinates: A's are x / 40, B's x / 40 + 0.25 - a tip's corner did not borrow the other skin's
        var tips = faces.Where(f => f.At(SailP, SailQ, new double[] { 14, 12, 3.01 })).ToList();
        Assert.Equal(2, tips.Count);
        foreach (WrittenFace f in tips)
        {
            double shift = f.Uv[0][0] - f.P[0][0] / 40.0;
            Assert.True(Math.Abs(shift) < 1e-5 || Math.Abs(shift - 0.25) < 1e-5, "a tip's coordinates are one skin's");
            for (int c = 0; c < 3; c++) Assert.Equal(f.P[c][0] / 40.0 + shift, f.Uv[c][0], 5);
        }
        Assert.Equal(1, tips.Count(f => Math.Abs(f.Uv[0][0] - f.P[0][0] / 40.0) < 1e-5));   // one tip is skin A's, one skin B's
    }

    [Fact]
    public void A_part_whose_normals_all_agree_with_their_faces_gets_no_normals_line()
    {
        // the sail authored the right way round: nothing to turn, no corner behind its face, nothing reported, nothing added
        var r = FuseSail(PinchedSail(inward: false));
        Assert.Equal(0, r.FacesRewound);
        Assert.DoesNotContain(r.Details, d => d.StartsWith("normals:", StringComparison.Ordinal));
        Assert.All(WrittenFaces(r, "Sail_Fused"), f => Assert.Equal(0, f.CornersBehind()));
        Assert.Equal(10, WrittenVertices(r, "Sail_Fused"));
    }

    // Two triangles over one edge, folded: F2 lies flat (winding normal +Y) and F1 is turned about the shared edge until its
    // winding normal stands `degrees` away from F2's. Both vertices of the shared edge carry F2's normal, F1's own corner
    // carries F1's; the two faces are wound alike (they run along the shared edge in opposite directions).
    // upsideDown: the same sheet wound the other way, normals and all (so that one of the two is a sheet the passes turn).
    static Part Fold(double degrees, bool upsideDown = false)
    {
        double a = degrees * Math.PI / 180.0;
        // the edge along X at y = 8, z = 0..; F2 spans to +Z; F1 is F2's mirror in the edge, lifted by the fold: its normal
        // (0, cos a, sin a) for a wing pointing (0, sin a, -cos a)
        float wy = (float)Math.Sin(a), wz = (float)-Math.Cos(a);
        var pos = new float[] { 0, 8, 0,   4, 8, 0,   2, 8, 3,   2, 8 + 3 * wy, 3 * wz };
        var nrm = new float[] { 0, 1, 0,   0, 1, 0,   0, 1, 0,   0, (float)Math.Cos(a), (float)Math.Sin(a) };
        // F2 = (0, 2, 1): (2,0,3) x (4,0,0) = (0*0 - 3*0, 3*4 - 2*0, 0) = (0, 12, 0): +Y.  F1 = (0, 1, 3) runs 0 -> 1 where F2 runs 1 -> 0.
        if (upsideDown) for (int i = 0; i < nrm.Length; i++) nrm[i] = -nrm[i];
        return new Part { Name = "Fold", Positions = pos, Normals = nrm, Indices = upsideDown ? new[] { 0, 1, 2,   0, 3, 1 } : new[] { 0, 2, 1,   0, 1, 3 } };
    }

    [Theory]
    [InlineData(100.0, 0, false)]   // a sharp crease with a smooth normal: 100 degrees from F1 is short of 120 - left alone
    [InlineData(119.0, 0, false)]
    [InlineData(121.0, 2, false)]   // past 120 the normal is nearer F1's back than its side: F1's two corners on the edge are turned over
    [InlineData(170.0, 2, false)]
    [InlineData(119.0, 0, true)]    // ...and the same for the sheet wound the other way
    [InlineData(121.0, 2, true)]
    [InlineData(170.0, 2, true)]
    public void A_normal_is_turned_over_only_past_120_degrees_from_its_face(double degrees, int corners, bool upsideDown)
    {
        var r = GlbDisconnectedParts.FuseNodes(BuildGlb(Box("Hull", 6, 0, 0, 0, inward: false), Fold(degrees, upsideDown)), new[] { 1 }, 0.0);
        Assert.True(r.FacesRewound == 0 || r.FacesRewound == 2, "the sheet is one sheet: kept whole or turned whole");
        var faces = WrittenFaces(r, "Fold_Fused");
        Assert.Equal(2, faces.Count);
        // whichever way the passes left the sheet, its two faces are still wound alike: the angle between their winding
        // normals is the fold's
        double[] n0 = faces[0].Winding, n1 = faces[1].Winding;
        double cos = (n0[0] * n1[0] + n0[1] * n1[1] + n0[2] * n1[2]) / Math.Sqrt((n0[0] * n0[0] + n0[1] * n0[1] + n0[2] * n0[2]) * (n1[0] * n1[0] + n1[1] * n1[1] + n1[2] * n1[2]));
        Assert.Equal(Math.Cos(degrees * Math.PI / 180.0), cos, 4);
        if (corners == 0)
        {
            Assert.DoesNotContain(r.Details, d => d.StartsWith("normals:", StringComparison.Ordinal));
            Assert.Equal(4, WrittenVertices(r, "Fold_Fused"));
            // the crease keeps ONE normal on its edge: the face it stands behind is lit from there, as authored
            Assert.Equal(2, faces.Sum(f => f.CornersBehind()));
        }
        else
        {
            Assert.Contains(r.Details, d => d.StartsWith($"normals: {corners} corner(s) of 1 face(s)", StringComparison.Ordinal));
            // kept whole or turned whole, no vertex has faces of both kinds: the fold is the source's
            Assert.Contains(r.Details, d => d.StartsWith("normals:", StringComparison.Ordinal) && d.EndsWith($"(0 at a vertex the winding passes turned some faces of and not others, {corners} wound that way in the source)", StringComparison.Ordinal));
            Assert.Equal(6, WrittenVertices(r, "Fold_Fused"));
            Assert.All(faces, f => Assert.Equal(0, f.CornersBehind()));
        }
    }

    [Fact]
    public void A_pair_doubled_on_one_set_of_vertices_gets_a_normal_for_each_side()
    {
        // An upright plate over the hull, doubled the cheap way: four vertices, the two triangles once in each order. Every
        // vertex has two faces looking +Z and two looking -Z, their sum is nothing, and the authored normal (+Z) stays - so
        // the -Z copy was written lit from the far side, on the +Z copy's very index triples (which an importer that drops
        // duplicate polygons reduces to one side). The -Z copy's six corners are turned over, on four vertices of their own.
        // (Upright because a LEVEL pair in the open loses its underside to the hidden-twin pass: nothing sees it.)
        var plate = new Part
        {
            Name = "Plate", Positions = new float[] { 0, 9, 3,   4, 9, 3,   4, 13, 3,   0, 13, 3 }, Normals = new float[] { 0, 0, 1,   0, 0, 1,   0, 0, 1,   0, 0, 1 },
            Indices = new[] { 0, 1, 2,   0, 2, 3,   0, 2, 1,   0, 3, 2 },   // (0, 1, 2): (4,0,0) x (4,4,0) = (0, 0, 16): +Z; then the same two the other way
        };
        var r = GlbDisconnectedParts.FuseNodes(BuildGlb(Box("Hull", 6, 0, 0, 0, inward: false), plate), new[] { 1 }, 0.0);
        Assert.Equal(0, r.HiddenFacesRemoved);   // the fixture's point: both copies are written (a pair in the open shows on both sides)
        var faces = WrittenFaces(r, "Plate_Fused");
        Assert.Equal(4, faces.Count);
        Assert.Equal(2, faces.Count(f => f.Winding[2] > 0)); Assert.Equal(2, faces.Count(f => f.Winding[2] < 0));
        Assert.All(faces, f => Assert.Equal(0, f.CornersBehind()));
        Assert.Contains(r.Details, d => d.StartsWith("normals: 6 corner(s) of 2 face(s)", StringComparison.Ordinal));
        Assert.Equal(0, r.FacesRewound);   // the passes turned nothing: all six are the source's own
        Assert.Contains(r.Details, d => d.StartsWith("normals:", StringComparison.Ordinal) && d.EndsWith("(0 at a vertex the winding passes turned some faces of and not others, 6 wound that way in the source)", StringComparison.Ordinal));
        Assert.Equal(8, WrittenVertices(r, "Plate_Fused"));
        // and no two written faces stand on one set of vertices any more
        for (int i = 0; i < faces.Count; i++) for (int j = i + 1; j < faces.Count; j++)
            Assert.False(new HashSet<uint>(faces[i].Index).SetEquals(faces[j].Index), "two faces on one index triple: an importer keeps one");
    }

    [Fact]
    public void Two_vertices_in_one_place_share_one_turned_over_normal()
    {
        // The upright doubled plate twice over, the second on four more vertices in the same four places: eight faces, four
        // looking each way. The second set's vertices are the first's to the fuse (one place, one normal, no coordinates), and
        // so are their turned-over normals: four vertices look +Z, four -Z, and each face stands on the four of its side.
        var plate = new Part
        {
            Name = "Plate",
            Positions = new float[] { 0, 9, 3,   4, 9, 3,   4, 13, 3,   0, 13, 3,   0, 9, 3,   4, 9, 3,   4, 13, 3,   0, 13, 3 },
            Normals = new float[] { 0, 0, 1,   0, 0, 1,   0, 0, 1,   0, 0, 1,   0, 0, 1,   0, 0, 1,   0, 0, 1,   0, 0, 1 },
            Indices = new[] { 0, 1, 2,   0, 2, 3,   0, 2, 1,   0, 3, 2,   4, 5, 6,   4, 6, 7,   4, 6, 5,   4, 7, 6 },
        };
        var r = GlbDisconnectedParts.FuseNodes(BuildGlb(Box("Hull", 6, 0, 0, 0, inward: false), plate), new[] { 1 }, 0.0);
        Assert.Equal(0, r.HiddenFacesRemoved); Assert.Equal(0, r.FacesRewound);   // the fixture's point: all eight are written as authored
        var faces = WrittenFaces(r, "Plate_Fused");
        Assert.Equal(8, faces.Count);
        Assert.Equal(4, faces.Count(f => f.Winding[2] > 0)); Assert.Equal(4, faces.Count(f => f.Winding[2] < 0));
        Assert.All(faces, f => Assert.Equal(0, f.CornersBehind()));
        Assert.Contains(r.Details, d => d.StartsWith("normals: 12 corner(s) of 4 face(s)", StringComparison.Ordinal));
        Assert.Equal(8, WrittenVertices(r, "Plate_Fused"));
    }

    [Fact]
    public void A_face_left_out_asks_for_no_normal()
    {
        // The same doubled plate lying LEVEL over the hull, in the open: nothing sees its underside, and the hidden-twin pass
        // leaves the down copy out. What is written is the up copy on its four vertices with their authored normals - the
        // faces left out turn no normal over and add no vertex.
        var plate = new Part
        {
            Name = "Plate", Positions = new float[] { 0, 9, 0,   4, 9, 0,   4, 9, 4,   0, 9, 4 }, Normals = new float[] { 0, 1, 0,   0, 1, 0,   0, 1, 0,   0, 1, 0 },
            Indices = new[] { 0, 2, 1,   0, 3, 2,   0, 1, 2,   0, 2, 3 },   // (0, 2, 1): (4,0,4) x (4,0,0) = (0, 16, 0): up; then the same two the other way
        };
        var r = GlbDisconnectedParts.FuseNodes(BuildGlb(Box("Hull", 6, 0, 0, 0, inward: false), plate), new[] { 1 }, 0.0);
        Assert.Equal(2, r.HiddenFacesRemoved);   // the fixture's point
        var faces = WrittenFaces(r, "Plate_Fused");
        Assert.Equal(2, faces.Count);
        Assert.All(faces, f => { Assert.True(f.Winding[1] > 0); Assert.Equal(0, f.CornersBehind()); });
        Assert.DoesNotContain(r.Details, d => d.StartsWith("normals:", StringComparison.Ordinal));
        Assert.Equal(4, WrittenVertices(r, "Plate_Fused"));
    }

    [Fact]
    public void A_face_without_area_asks_for_no_normal()
    {
        // The upright doubled plate again with a needle on its diagonal (0, 2, 2): it has no side to be lit from. The count is the
        // plate's own, and the needle is written on the vertices it names.
        var plate = new Part
        {
            Name = "Plate", Positions = new float[] { 0, 9, 3,   4, 9, 3,   4, 13, 3,   0, 13, 3 }, Normals = new float[] { 0, 0, 1,   0, 0, 1,   0, 0, 1,   0, 0, 1 },
            Indices = new[] { 0, 1, 2,   0, 2, 3,   0, 2, 1,   0, 3, 2,   0, 2, 2 },
        };
        var r = GlbDisconnectedParts.FuseNodes(BuildGlb(Box("Hull", 6, 0, 0, 0, inward: false), plate), new[] { 1 }, 0.0);
        Assert.Equal(5, r.OutputTriangles);
        Assert.Contains(r.Details, d => d.StartsWith("normals: 6 corner(s) of 2 face(s)", StringComparison.Ordinal));
        Assert.Equal(8, WrittenVertices(r, "Plate_Fused"));
    }
}
