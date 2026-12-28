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
// Every expectation below is derived from the fixture and the rule as stated in GlbDisconnectedParts.FuseRun.Output.cs ("a corner's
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
    // The Fuser's "Fix corners lit from behind" box, ticked: every fixture below is fused with it unless it says otherwise.
    static GlbDisconnectedParts.Result FuseTicked(byte[] glb, int[] nodes, bool liftLayers = false) => GlbDisconnectedParts.FuseNodes(glb, nodes, 0.0, null, false, liftLayers, true);
    static GlbDisconnectedParts.Result FuseSail(Part sail) => FuseTicked(BuildGlb(Box("Hull", 6, 0, 0, 0, inward: false), sail), new[] { 1 });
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
        Assert.Contains(r.Details, d => d.StartsWith("normals:", StringComparison.Ordinal) && d.EndsWith($"({corners} at a vertex the winding passes turned some faces of and not others, 0 that stood so in the source)", StringComparison.Ordinal));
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
        var r = FuseTicked(BuildGlb(Box("Hull", 6, 0, 0, 0, inward: false), Fold(degrees, upsideDown)), new[] { 1 });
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
            Assert.Contains(r.Details, d => d.StartsWith("normals:", StringComparison.Ordinal) && d.EndsWith($"(0 at a vertex the winding passes turned some faces of and not others, {corners} that stood so in the source)", StringComparison.Ordinal));
            Assert.Equal(6, WrittenVertices(r, "Fold_Fused"));
            Assert.All(faces, f => Assert.Equal(0, f.CornersBehind()));
        }
    }

    [Fact]
    public void A_pair_doubled_on_one_set_of_vertices_gets_a_normal_for_each_side()
    {
        // An upright plate over the hull, doubled the cheap way: four vertices, the two triangles once in each order. Every
        // vertex has as many faces looking +Z as -Z, their sum is nothing, and the authored normal (+Z) stays - so
        // the -Z copy was written lit from the far side, on the +Z copy's very index triples (which an importer that drops
        // duplicate polygons reduces to one side). The -Z copy's six corners are turned over, on four vertices of their own.
        // (Upright because a LEVEL pair in the open loses its underside to the hidden-twin pass: nothing sees it.)
        var plate = new Part
        {
            Name = "Plate", Positions = new float[] { 0, 9, 3,   4, 9, 3,   4, 13, 3,   0, 13, 3 }, Normals = new float[] { 0, 0, 1,   0, 0, 1,   0, 0, 1,   0, 0, 1 },
            Indices = new[] { 0, 1, 2,   0, 2, 3,   0, 2, 1,   0, 3, 2 },   // (0, 1, 2): (4,0,0) x (4,4,0) = (0, 0, 16): +Z; then the same two the other way
        };
        var r = FuseTicked(BuildGlb(Box("Hull", 6, 0, 0, 0, inward: false), plate), new[] { 1 });
        Assert.Equal(0, r.HiddenFacesRemoved);   // the fixture's point: both copies are written (a pair in the open shows on both sides)
        var faces = WrittenFaces(r, "Plate_Fused");
        Assert.Equal(4, faces.Count);
        Assert.Equal(2, faces.Count(f => f.Winding[2] > 0)); Assert.Equal(2, faces.Count(f => f.Winding[2] < 0));
        Assert.All(faces, f => Assert.Equal(0, f.CornersBehind()));
        Assert.Contains(r.Details, d => d.StartsWith("normals: 6 corner(s) of 2 face(s)", StringComparison.Ordinal));
        Assert.Equal(0, r.FacesRewound);   // the passes turned nothing: all six are the source's own
        Assert.Contains(r.Details, d => d.StartsWith("normals:", StringComparison.Ordinal) && d.EndsWith("(0 at a vertex the winding passes turned some faces of and not others, 6 that stood so in the source)", StringComparison.Ordinal));
        Assert.Equal(8, WrittenVertices(r, "Plate_Fused"));
        // and no two written faces stand on one set of vertices any more (here: a turned-over corner that finds a vertex of
        // the other copy within the emission's tolerance shares it, and two copies whose normals stand 119 and 121 degrees
        // from their faces can so meet on one triple - a reviewer's fixture; not found on 56 real models)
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
        var r = FuseTicked(BuildGlb(Box("Hull", 6, 0, 0, 0, inward: false), plate), new[] { 1 });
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
        var r = FuseTicked(BuildGlb(Box("Hull", 6, 0, 0, 0, inward: false), plate), new[] { 1 });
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
        var r = FuseTicked(BuildGlb(Box("Hull", 6, 0, 0, 0, inward: false), plate), new[] { 1 });
        Assert.Equal(5, r.OutputTriangles);
        Assert.Contains(r.Details, d => d.StartsWith("normals: 6 corner(s) of 2 face(s)", StringComparison.Ordinal));
        Assert.Equal(8, WrittenVertices(r, "Plate_Fused"));
    }

    // ---- from the review of the first cut (2026-12-25, before its push) ----

    static int UnreferencedVertices(GlbDisconnectedParts.Result r, string node)
    {
        var g = Read(r.Bytes); int unreferenced = 0;
        foreach (JObject prim in g.Primitives(g.Node(node)))
        {
            int count = g.Floats(((JObject)prim["attributes"]).Value<int>("POSITION"), 3).Length / 3;
            var used = new bool[count]; foreach (uint i in g.Indices(prim.Value<int>("indices"))) used[i] = true;
            unreferenced += used.Count(u => !u);
        }
        return unreferenced;
    }

    [Theory]
    [InlineData(0.0007, 0.0013, 0.0009, 0.1, 0.2, 0.3)]
    [InlineData(0.0003, 0.0011, 0.0007, 0.37, 0.21, 0.53)]
    [InlineData(0.00013, 0.00017, 0.00019, 0.4, 0.1, 0.04)]
    // ...and the same line made large: what the rounding leaves is then far longer than the 1e-18 under which a face signs
    // nothing, and only its SHAPE says that it has no side
    [InlineData(700.0, 1300.0, 900.0, 0.1, 0.2, 0.3)]
    [InlineData(311.0, 1117.0, 703.0, 37.3, 21.1, 53.7)]
    [InlineData(13000.0, 17000.0, 19000.0, 0.4, 0.1, 0.04)]
    public void A_face_whose_three_vertices_stand_in_a_line_asks_for_no_normal(double sx, double sy, double sz, double tx, double ty, double tz)
    {
        // Three vertices exactly in a line, (1,2,3) (2,3,4) (3,4,5): a face with no area in the source. Its node scales and
        // moves it (a line stays a line), and the fuse places the vertices through that matrix in doubles: each lands within
        // rounding of the line, and the cross product of the two edges is whatever the rounding left - nothing, or a vector
        // some 1e-20 long looking anywhere. The face six times over, each copy on three vertices of its own with one of the
        // six axis normals: whichever way such a vector looks, one of the six stands more than 120 degrees from it. A needle
        // has no side: no corner is turned over, and - as in every file the fuse writes - no vertex is left that no face
        // names (the first cut turned 32 such corners on one real model and left 17 vertices behind).
        var pos = new List<float>(); var nrm = new List<float>(); var idx = new List<int>();
        float[][] axes = { new float[] { 1, 0, 0 }, new float[] { -1, 0, 0 }, new float[] { 0, 1, 0 }, new float[] { 0, -1, 0 }, new float[] { 0, 0, 1 }, new float[] { 0, 0, -1 } };
        foreach (float[] n in axes) { int first = pos.Count / 3; pos.AddRange(new float[] { 1, 2, 3,   2, 3, 4,   3, 4, 5 }); for (int k = 0; k < 3; k++) nrm.AddRange(n); idx.AddRange(new[] { first, first + 1, first + 2 }); }
        // (a real plate beside it, so that the group has a size and the file a face with a side)
        var plate = Quad("Plate", 0, 1, 0, 1, 0); plate.Normals = new float[] { 0, 0, 1,   0, 0, 1,   0, 0, 1,   0, 0, 1 };
        var line = new Part { Name = "Line", Positions = pos.ToArray(), Normals = nrm.ToArray(), Indices = idx.ToArray(), Scale = new[] { sx, sy, sz }, Translation = new[] { tx, ty, tz } };
        var r = FuseTicked(BuildGlb(line, plate), new[] { 0, 1 });
        Assert.Equal(8, r.OutputTriangles);
        Assert.DoesNotContain(r.Details, d => d.StartsWith("normals:", StringComparison.Ordinal));
        // the six copies on three vertices each and the plate's four - where the line is small. Made large, what the rounding
        // leaves is long enough to SIGN the copies' vertices (the per-vertex rule, as it always was), copies that then carry
        // one normal are written as one, and how many is the rounding's to say.
        if (sx < 1) Assert.Equal(22, WrittenVertices(r, "Line_Fused"));
        Assert.Equal(0, UnreferencedVertices(r, "Line_Fused"));
    }

    // The pinched sail as two parts: SailA = skin A and its tip (vertices 0..4), SailB = skin B and its tip. The tips still lie
    // in one place, wound opposite ways, and each still shares P and Q with its own skin - and with nothing of the other part.
    static Part[] SailInTwo(bool coloursOnA, int materialA, int materialB)
    {
        Part s = PinchedSail(inward: true);
        var a = new Part { Name = "SailA", Material = materialA, Positions = s.Positions.Take(15).ToArray(), Normals = s.Normals.Take(15).ToArray(), Uvs = s.Uvs.Take(10).ToArray(), Indices = s.Indices.Take(6).Concat(s.Indices.Skip(12).Take(3)).ToArray() };
        var b = new Part { Name = "SailB", Material = materialB, Positions = s.Positions.Skip(15).ToArray(), Normals = s.Normals.Skip(15).ToArray(), Uvs = s.Uvs.Skip(10).ToArray(), Indices = s.Indices.Skip(6).Take(6).Concat(s.Indices.Skip(15).Take(3)).Select(i => i - 5).ToArray() };
        if (coloursOnA) { var c = new List<float>(); for (int i = 0; i < 5; i++) c.AddRange(new[] { (i + 1) * 40 / 255f, 51 / 255f, 153 / 255f, 1f }); a.Colors = c.ToArray(); }
        return new[] { a, b };
    }

    [Theory]
    // One material, nothing but coordinates: the two parts are one sail to the fuse, and each turned-over corner finds the other
    // skin's vertex in its place: 10 vertices.
    [InlineData(false, -1, -1, 10)]
    // Vertex colours on SailA only. A's tip needs, at P and at Q, a vertex that looks +Z: B's does, but B's carries no colour and
    // A's corner does, so the corner gets a vertex of its own with A's colour - and B's tip the same the other way round, its new
    // vertices padded white as B's others are: 10 + 4.
    [InlineData(true, -1, -1, 14)]
    // Two materials: a vertex is never shared across primitives: 10 + 4.
    [InlineData(false, 0, 1, 14)]
    public void A_turned_over_corner_keeps_its_own_parts_attributes(bool colours, int materialA, int materialB, int vertices)
    {
        Part[] parts = SailInTwo(colours, materialA, materialB);
        var r = FuseTicked(BuildGlb(Box("Hull", 6, 0, 0, 0, inward: false), parts[0], parts[1]), new[] { 1, 2 });
        Assert.Contains(r.Details, d => d.StartsWith("normals: 4 corner(s) of 2 face(s)", StringComparison.Ordinal));
        Assert.Equal(vertices, WrittenVertices(r, "SailA_Fused"));
        Assert.Equal(0, UnreferencedVertices(r, "SailA_Fused"));
        var g = Read(r.Bytes); int faces = 0;
        foreach (JObject prim in g.Primitives(g.Node("SailA_Fused")))
        {
            var attrs = (JObject)prim["attributes"];
            float[] p = g.Floats(attrs.Value<int>("POSITION"), 3), n = g.Floats(attrs.Value<int>("NORMAL"), 3);
            float[] col = attrs["COLOR_0"] != null ? g.Floats(attrs.Value<int>("COLOR_0"), 4) : null;
            Assert.Equal(colours, col != null);
            uint[] ix = g.Indices(prim.Value<int>("indices"));
            for (int t = 0; t < ix.Length; t += 3, faces++)
            {
                // the face's side: +Z or -Z by its winding; A's faces are skin A (turned to look -Z, at z = 3 on the mast side) and
                // the tip that looks +Z (a doubled pair keeps its authored winding, and A was authored looking up at B)
                float[] V(int c) => new[] { p[ix[t + c] * 3], p[ix[t + c] * 3 + 1], p[ix[t + c] * 3 + 2] };
                float[] a0 = V(0), b0 = V(1), c0 = V(2);
                double gz = (double)(b0[0] - a0[0]) * (c0[1] - a0[1]) - (double)(b0[1] - a0[1]) * (c0[0] - a0[0]);
                bool isTip = new[] { a0, b0, c0 }.Any(q => q[0] > 13);
                bool ofA = isTip ? gz > 0 : new[] { a0, b0, c0 }.Any(q => q[0] < 1 && Math.Abs(q[2] - 3f) < 1e-4);
                if (materialA != materialB) Assert.Equal(ofA ? materialA : materialB, prim.Value<int>("material"));
                for (int c = 0; c < 3; c++)
                {
                    Assert.True(gz * n[ix[t + c] * 3 + 2] > 0, "a corner's normal looks behind its face");
                    if (col == null) continue;
                    // A's vertex in this place: 0 (0,7) 1 (0,17) 2 P 3 Q 4 T - red is (v + 1) * 40 / 255; B's are padded white
                    float[] q = V(c); int v = q[0] < 1 ? (q[1] < 12 ? 0 : 1) : q[0] < 11 ? (q[1] < 12 ? 2 : 3) : 4;
                    Assert.Equal(ofA ? (v + 1) * 40 / 255.0 : 1.0, col[ix[t + c] * 4], 3);
                }
            }
        }
        Assert.Equal(6, faces);
    }

    [Theory]
    [InlineData(false, 12)]
    [InlineData(true, 16)]
    public void A_turned_over_corner_does_not_follow_a_lifted_vertex(bool liftLayers, int vertices)
    {
        // The upright plate doubled on four vertices (x 0..4, y 9..13, z 3, normals +Z), and a strip of three quads in the same
        // plane on eight vertices of its own, x -4..8, looking -Z with normals -Z: its middle quad lies exactly on the plate.
        // The plate's -Z copy has its six corners turned over. Without the Z-fighting box, each of the four places already has
        // a vertex of the strip looking -Z with nothing to tell it apart: the copy is written on the strip's vertices, 4 + 8.
        // With the box, the plate's -Z copy and the strip's middle quad are two sheets in one place looking the same way and
        // one is lifted off the other: a turned-over corner of the plate and the strip's vertex then stand in two places,
        // and the corner gets a vertex of its own - 16.
        var pos = new List<float> { 0, 9, 3,   4, 9, 3,   4, 13, 3,   0, 13, 3 }; var nrm = new List<float> { 0, 0, 1,   0, 0, 1,   0, 0, 1,   0, 0, 1 };
        var idx = new List<int> { 0, 1, 2,   0, 2, 3,   0, 2, 1,   0, 3, 2 };
        // the strip: 4 (-4,9) 5 (0,9) 6 (4,9) 7 (8,9) 8 (8,13) 9 (4,13) 10 (0,13) 11 (-4,13)
        pos.AddRange(new float[] { -4, 9, 3,   0, 9, 3,   4, 9, 3,   8, 9, 3,   8, 13, 3,   4, 13, 3,   0, 13, 3,   -4, 13, 3 });
        for (int k = 0; k < 8; k++) nrm.AddRange(new float[] { 0, 0, -1 });
        idx.AddRange(new[] { 4, 10, 5,   4, 11, 10,     5, 9, 6,   5, 10, 9,     6, 8, 7,   6, 9, 8 });   // (a, c, b), (a, d, c) of each quad a b c d: -Z
        var part = new Part { Name = "Plate", Positions = pos.ToArray(), Normals = nrm.ToArray(), Indices = idx.ToArray() };
        var r = FuseTicked(BuildGlb(Box("Hull", 6, 0, 0, 0, inward: false), part), new[] { 1 }, liftLayers);
        var faces = WrittenFaces(r, "Plate_Fused");
        Assert.Equal(10, faces.Count); Assert.Equal(0, r.FacesRewound); Assert.Equal(0, r.HiddenFacesRemoved);   // the fixture's premises: ten faces, as authored
        Assert.Equal(liftLayers, faces.Any(f => f.P.Any(q => Math.Abs(q[2] - 3.0) > 1e-4)));                    // ...and the box lifts a sheet, or nothing moves
        Assert.Contains(r.Details, d => d.StartsWith("normals: 6 corner(s) of 2 face(s)", StringComparison.Ordinal));
        Assert.All(faces, f => Assert.Equal(0, f.CornersBehind()));
        Assert.Equal(vertices, WrittenVertices(r, "Plate_Fused"));
        Assert.Equal(0, UnreferencedVertices(r, "Plate_Fused"));
    }

    [Fact]
    public void Corners_of_both_kinds_in_one_group_are_counted_apart()
    {
        // The upright doubled plate (at z = 5, clear of the sail) and the pinched sail fused as one group: the plate's six
        // corners stood behind their faces in the source, the sail's four stand so because the passes turned its skins and
        // left its tips. One line, ten corners of four faces, six and four.
        var plate = new Part
        {
            Name = "Plate", Positions = new float[] { 0, 9, 5,   4, 9, 5,   4, 13, 5,   0, 13, 5 }, Normals = new float[] { 0, 0, 1,   0, 0, 1,   0, 0, 1,   0, 0, 1 },
            Indices = new[] { 0, 1, 2,   0, 2, 3,   0, 2, 1,   0, 3, 2 },
        };
        var r = FuseTicked(BuildGlb(Box("Hull", 6, 0, 0, 0, inward: false), plate, PinchedSail(inward: true)), new[] { 1, 2 });
        Assert.Equal(4, r.FacesRewound);   // the fixture's premise: the sail's four skin faces, and nothing of the plate
        Assert.Contains(r.Details, d => d.StartsWith("normals: 10 corner(s) of 4 face(s)", StringComparison.Ordinal)
            && d.EndsWith("(4 at a vertex the winding passes turned some faces of and not others, 6 that stood so in the source)", StringComparison.Ordinal));
        Assert.All(WrittenFaces(r, "Plate_Fused"), f => Assert.Equal(0, f.CornersBehind()));
    }

    [Fact]
    public void A_face_too_small_to_sign_its_vertex_does_not_overrule_it()
    {
        // One well-shaped triangle, alone in its group, under a node that makes it 1e-10 long, with normals that look behind
        // it. Its area vector is some 1e-20 long: under the 1e-18 below which the fuse does not let a face sign its vertex, so
        // the vertices keep their authored normal - and the face, which could not sign them, does not turn them over either.
        // Were it to, its three corners would move to three new vertices and the three it came with would be written with
        // no face to name them.
        var speck = new Part
        {
            Name = "Speck", Positions = new float[] { 0, 0, 0,   1, 0, 0,   0, 1, 0 }, Normals = new float[] { 0, 0, -1,   0, 0, -1,   0, 0, -1 },
            Indices = new[] { 0, 1, 2 }, Scale = new[] { 1e-10, 1e-10, 1e-10 }, Translation = new[] { 0.0, 9.0, 0.0 },
        };
        var r = FuseTicked(BuildGlb(Box("Hull", 6, 0, 0, 0, inward: false), speck), new[] { 1 });
        Assert.Equal(1, r.OutputTriangles);
        Assert.DoesNotContain(r.Details, d => d.StartsWith("normals:", StringComparison.Ordinal));
        Assert.Equal(3, WrittenVertices(r, "Speck_Fused"));
        Assert.Equal(0, UnreferencedVertices(r, "Speck_Fused"));
    }

    [Theory]
    // 100 long and 0.00002 high: five million times longer than high. A needle: it asks for nothing.
    [InlineData(0.00002f, 0)]
    // 100 long and 0.01 high: slim, and a face - its three corners are turned over. (In this group, 50,000 long, its height
    // is under the fuse's rounding of 0.05: a needle is told by its shape, not by the size of the group it is in.)
    [InlineData(0.01f, 3)]
    public void A_needle_is_told_by_its_shape(float height, int corners)
    {
        // A triangle A (0,0) B (100,0) C (50, height) wound +Z, and three large faces wound -Z that each touch one of its
        // vertices and none of its edges; every vertex carries the normal -Z. The large faces sign the three vertices (-Z),
        // and the triangle stands dead against them - if it has a side. A plate 50,000 away makes the group that long.
        var slim = new Part
        {
            Name = "Slim",
            Positions = new float[] { 0, 0, 0,   100, 0, 0,   50, height, 0,     -10, -50, 0,   -60, -10, 0,     160, -10, 0,   110, -50, 0,     40, 60, 0,   60, 60, 0 },
            Normals = Enumerable.Repeat(new float[] { 0, 0, -1 }, 9).SelectMany(n => n).ToArray(),
            // (0,1,2): (100,0) x (50,h) = +100h: +Z.   (0,3,4): (-10,-50) x (-60,-10) = 100 - 3000: -Z.   (1,5,6): (60,-10) x (10,-50) = -3000 + 100: -Z.
            // (2,7,8): (-10, 60-h) x (10, 60-h) = -20 (60-h): -Z.
            Indices = new[] { 0, 1, 2,   0, 3, 4,   1, 5, 6,   2, 7, 8 },
        };
        var far = Quad("Far", 50000, 50001, 0, 1, 0); far.Normals = new float[] { 0, 0, 1,   0, 0, 1,   0, 0, 1,   0, 0, 1 };
        var r = FuseTicked(BuildGlb(slim, far), new[] { 0, 1 });
        var faces = WrittenFaces(r, "Slim_Fused");
        Assert.Equal(6, faces.Count);
        // the fixture's premise: the triangle is written looking +Z and the three large faces -Z, whatever the passes thought
        var triangle = faces.Single(f => f.At(new double[] { 0, 0, 0 }, new double[] { 100, 0, 0 }));
        Assert.True(triangle.Winding[2] > 0, "the fixture's premise: the slim triangle looks +Z");
        Assert.Equal(3, faces.Count(f => f.Winding[2] < 0 && f.P.Any(q => Math.Abs(q[1]) > 5 && q[0] < 1000)));
        if (corners == 0) { Assert.DoesNotContain(r.Details, d => d.StartsWith("normals:", StringComparison.Ordinal)); Assert.Equal(13, WrittenVertices(r, "Slim_Fused")); }
        else
        {
            Assert.Contains(r.Details, d => d.StartsWith($"normals: {corners} corner(s) of 1 face(s)", StringComparison.Ordinal));
            Assert.Equal(16, WrittenVertices(r, "Slim_Fused"));
            Assert.All(triangle.N, n => Assert.True(n[2] > 0.99));
        }
        Assert.Equal(0, UnreferencedVertices(r, "Slim_Fused"));
    }

    // ---- the box: off by default, and off the fuse writes what it always wrote ----

    [Fact]
    public void Unticked_the_corners_are_reported_and_written_as_they_were()
    {
        // The pinched sail through the fuse as every caller before the box calls it. The skins are turned outward as ever,
        // the tips keep their winding, and the tip's two corners at P and Q carry their skin's normal: four corners lit from
        // behind, on the ten vertices the part came with - and the report says so and names the box.
        var r = GlbDisconnectedParts.FuseNodes(BuildGlb(Box("Hull", 6, 0, 0, 0, inward: false), PinchedSail(inward: true)), new[] { 1 }, 0.0);
        var faces = WrittenFaces(r, "Sail_Fused");
        Assert.Equal(4, r.FacesRewound);
        Assert.Equal(4, faces.Sum(f => f.CornersBehind()));
        Assert.Equal(2, faces.Count(f => f.CornersBehind() == 2));
        Assert.Equal(10, WrittenVertices(r, "Sail_Fused"));
        Assert.Contains(r.Details, d => d.StartsWith("normals: 4 corner(s) of 2 face(s) are written with a normal more than 120 degrees from their face", StringComparison.Ordinal)
            && d.Contains("(4 at a vertex the winding passes turned some faces of and not others, 0 that stood so in the source)")
            && d.EndsWith("tick 'Fix corners lit from behind' and fuse again to give each a normal of its own", StringComparison.Ordinal));
        Assert.DoesNotContain(r.Details, d => d.Contains("turned over"));
        // every overload that does not name the box leaves it off: the same bytes
        byte[] glb = BuildGlb(Box("Hull", 6, 0, 0, 0, inward: false), PinchedSail(inward: true));
        byte[] plain = GlbDisconnectedParts.FuseNodes(glb, new[] { 1 }, 0.0).Bytes;
        Assert.True(plain.SequenceEqual(GlbDisconnectedParts.FuseNodes(glb, new[] { 1 }, 0.0, null, false, false).Bytes));
        Assert.True(plain.SequenceEqual(GlbDisconnectedParts.FuseNodes(glb, new[] { 1 }, 0.0, null, false, false, false).Bytes));
        Assert.False(plain.SequenceEqual(GlbDisconnectedParts.FuseNodes(glb, new[] { 1 }, 0.0, null, false, false, true).Bytes));
    }

    [Fact]
    public void Unticked_a_pair_doubled_on_one_set_of_vertices_stays_on_it()
    {
        // The upright plate doubled on four vertices: as before the box, both copies on the four vertices, the -Z copy's six
        // corners lit from the far side, each pair of faces on one index triple.
        var plate = new Part
        {
            Name = "Plate", Positions = new float[] { 0, 9, 3,   4, 9, 3,   4, 13, 3,   0, 13, 3 }, Normals = new float[] { 0, 0, 1,   0, 0, 1,   0, 0, 1,   0, 0, 1 },
            Indices = new[] { 0, 1, 2,   0, 2, 3,   0, 2, 1,   0, 3, 2 },
        };
        var r = GlbDisconnectedParts.FuseNodes(BuildGlb(Box("Hull", 6, 0, 0, 0, inward: false), plate), new[] { 1 }, 0.0);
        var faces = WrittenFaces(r, "Plate_Fused");
        Assert.Equal(4, faces.Count);
        Assert.Equal(4, WrittenVertices(r, "Plate_Fused"));
        Assert.Equal(6, faces.Sum(f => f.CornersBehind()));
        Assert.All(faces, f => Assert.All(f.N, n => Assert.True(n[2] > 0.99)));
        Assert.Contains(r.Details, d => d.StartsWith("normals: 6 corner(s) of 2 face(s) are written with a normal", StringComparison.Ordinal));
    }

    [Fact]
    public void The_box_is_each_groups_own_in_a_fuse_of_several()
    {
        // Two sails in one file, a fuse group each: the first with the box, the second without. Each group's line and
        // vertices are its own job's.
        Part first = PinchedSail(inward: true), second = PinchedSail(inward: true);
        first.Name = "First"; second.Name = "Second";
        for (int i = 0; i < second.Positions.Length; i += 3) second.Positions[i] += 40;   // 40 along X, clear of the first
        for (int i = 0; i < second.Uvs.Length; i += 2) second.Uvs[i] = second.Positions[i / 2 * 3] / 40f;
        byte[] glb = BuildGlb(Box("Hull", 6, 0, 0, 0, inward: false), first, second);
        var jobs = new List<GlbDisconnectedParts.FuseJob>
        {
            new GlbDisconnectedParts.FuseJob { NodeIndices = new[] { 1 }, Name = "First_Fused", CornerNormals = true },
            new GlbDisconnectedParts.FuseJob { NodeIndices = new[] { 2 }, Name = "Second_Fused" },
        };
        byte[] fused = GlbDisconnectedParts.FuseGroups(glb, jobs, 0.0, out List<GlbDisconnectedParts.Result> results);
        Assert.Contains(results[0].Details, d => d.StartsWith("normals: 4 corner(s) of 2 face(s) carry their vertex's normal turned over", StringComparison.Ordinal));
        Assert.Contains(results[1].Details, d => d.StartsWith("normals: 4 corner(s) of 2 face(s) are written with a normal", StringComparison.Ordinal));
        var whole = new GlbDisconnectedParts.Result { Bytes = fused };
        Assert.All(WrittenFaces(whole, "First_Fused"), f => Assert.Equal(0, f.CornersBehind()));
        Assert.Equal(4, WrittenFaces(whole, "Second_Fused").Sum(f => f.CornersBehind()));
    }

    [Fact]
    public void A_group_planned_again_for_the_mirrored_verdict_keeps_its_box()
    {
        // The fixture of "a group with evidence of its own against the verdict": nine pre-flipped mirrored pairs in group A, a
        // lone pre-flipped mirrored strip in group C, which has no evidence of its own and is planned a second time with the
        // run's verdict. Here group C also holds the upright doubled plate, far from the strip, and has the box ticked: the
        // second plan is still a plan with the box.
        var parts = MirrorPairs(true, true, true, true, true, true, true, true, true).ToList();   // nodes 0..17
        var lone = Strip("LC", 0, 1, 240, inward: true); lone.Scale = new double[] { -1, 1, 1 };
        parts.Add(lone);                                                                            // node 18
        parts.Add(new Part
        {
            Name = "Plate", Positions = new float[] { 500, 9, 3,   504, 9, 3,   504, 13, 3,   500, 13, 3 }, Normals = new float[] { 0, 0, 1,   0, 0, 1,   0, 0, 1,   0, 0, 1 },
            Indices = new[] { 0, 1, 2,   0, 2, 3,   0, 2, 1,   0, 3, 2 },
        });                                                                                         // node 19
        var jobs = new List<GlbDisconnectedParts.FuseJob>
        {
            new GlbDisconnectedParts.FuseJob { NodeIndices = Enumerable.Range(0, 18).ToArray(), Name = "Fused_A", CheckMirrored = true },
            new GlbDisconnectedParts.FuseJob { NodeIndices = new[] { 18, 19 }, Name = "Fused_C", CheckMirrored = true, CornerNormals = true },
        };
        GlbDisconnectedParts.FuseGroups(BuildGlb(parts.ToArray()), jobs, 0.0, out var results);
        Assert.Contains(results[1].Details, d => d.StartsWith("mirrored parts", StringComparison.Ordinal) && d.Contains("undone for 1 part(s)"));   // the fixture's premise: planned again
        Assert.Contains(results[1].Details, d => d.StartsWith("normals: 6 corner(s) of 2 face(s) carry their vertex's normal turned over", StringComparison.Ordinal));
    }

    // ---- from the review of the box (2026-12-26, after the merge): each wire held in BOTH directions. Four plants had passed:
    // a group planned again GAINING the box, taking its Check-mirrored tick for it, an unticked group with the Z-fighting tick
    // turned over all the same, and a ticked one with that tick losing the box.

    static Part DoubledPlateAt(float x) => new Part
    {
        Name = "Plate", Positions = new float[] { x, 9, 3,   x + 4, 9, 3,   x + 4, 13, 3,   x, 13, 3 }, Normals = new float[] { 0, 0, 1,   0, 0, 1,   0, 0, 1,   0, 0, 1 },
        Indices = new[] { 0, 1, 2,   0, 2, 3,   0, 2, 1,   0, 3, 2 },
    };

    [Fact]
    public void A_group_planned_again_without_the_box_stays_without_it()
    {
        // The fixture of A_group_planned_again_for_the_mirrored_verdict_keeps_its_box, with the box NOT ticked on group C.
        var parts = MirrorPairs(true, true, true, true, true, true, true, true, true).ToList();   // nodes 0..17
        var lone = Strip("LC", 0, 1, 240, inward: true); lone.Scale = new double[] { -1, 1, 1 };
        parts.Add(lone);                                                                            // node 18
        parts.Add(DoubledPlateAt(500));                                                        // node 19
        var jobs = new List<GlbDisconnectedParts.FuseJob>
        {
            new GlbDisconnectedParts.FuseJob { NodeIndices = Enumerable.Range(0, 18).ToArray(), Name = "Fused_A", CheckMirrored = true },
            new GlbDisconnectedParts.FuseJob { NodeIndices = new[] { 18, 19 }, Name = "Fused_C", CheckMirrored = true },
        };
        byte[] fused = GlbDisconnectedParts.FuseGroups(BuildGlb(parts.ToArray()), jobs, 0.0, out var results);
        Assert.Contains(results[1].Details, d => d.StartsWith("mirrored parts", StringComparison.Ordinal) && d.Contains("undone for 1 part(s)"));   // the premise: planned again
        Assert.Contains(results[1].Details, d => d.StartsWith("normals: 6 corner(s) of 2 face(s) are written with a normal", StringComparison.Ordinal));
        Assert.Equal(6, WrittenFaces(new GlbDisconnectedParts.Result { Bytes = fused }, "Fused_C").Sum(f => f.CornersBehind()));
    }

    static byte[] PlateOnStrip()
    {
        var pos = new List<float> { 0, 9, 3,   4, 9, 3,   4, 13, 3,   0, 13, 3 }; var nrm = new List<float> { 0, 0, 1,   0, 0, 1,   0, 0, 1,   0, 0, 1 };
        var idx = new List<int> { 0, 1, 2,   0, 2, 3,   0, 2, 1,   0, 3, 2 };
        pos.AddRange(new float[] { -4, 9, 3,   0, 9, 3,   4, 9, 3,   8, 9, 3,   8, 13, 3,   4, 13, 3,   0, 13, 3,   -4, 13, 3 });
        for (int k = 0; k < 8; k++) nrm.AddRange(new float[] { 0, 0, -1 });
        idx.AddRange(new[] { 4, 10, 5,   4, 11, 10,     5, 9, 6,   5, 10, 9,     6, 8, 7,   6, 9, 8 });
        var part = new Part { Name = "Plate", Positions = pos.ToArray(), Normals = nrm.ToArray(), Indices = idx.ToArray() };
        return BuildGlb(Box("Hull", 6, 0, 0, 0, inward: false), part);
    }

    [Theory]
    [InlineData(false, true, 0.0)]    // the Z-fighting box alone
    [InlineData(true, false, 0.0)]    // Check mirrored parts alone
    [InlineData(false, false, 0.002)] // a weld alone
    [InlineData(true, true, 0.002)]
    public void Unticked_stays_unticked_whatever_the_other_boxes(bool checkMirrored, bool liftLayers, double weld)
    {
        byte[] glb = PlateOnStrip();
        var off = GlbDisconnectedParts.FuseNodes(glb, new[] { 1 }, weld, null, checkMirrored, liftLayers);
        var on = GlbDisconnectedParts.FuseNodes(glb, new[] { 1 }, weld, null, checkMirrored, liftLayers, true);
        Assert.Contains(off.Details, d => d.StartsWith("normals: 6 corner(s) of 2 face(s) are written with a normal", StringComparison.Ordinal));
        Assert.Contains(on.Details, d => d.StartsWith("normals: 6 corner(s) of 2 face(s) carry their vertex's normal turned over", StringComparison.Ordinal));
        Assert.Equal(6, WrittenFaces(off, "Plate_Fused").Sum(f => f.CornersBehind()));
        Assert.Equal(0, WrittenFaces(on, "Plate_Fused").Sum(f => f.CornersBehind()));
        Assert.Equal(0, UnreferencedVertices(off, "Plate_Fused"));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void The_box_and_the_z_fighting_tick_are_two_ticks_in_a_fuse_of_several(bool liftLayers)
    {
        // two groups, each the upright doubled plate; the first with the box and the second without, both with or without the Z-fighting tick
        var a = DoubledPlateAt(0); a.Name = "A"; var b = DoubledPlateAt(100); b.Name = "B";
        var jobs = new List<GlbDisconnectedParts.FuseJob>
        {
            new GlbDisconnectedParts.FuseJob { NodeIndices = new[] { 1 }, Name = "A_Fused", LiftLayers = liftLayers, CornerNormals = true },
            new GlbDisconnectedParts.FuseJob { NodeIndices = new[] { 2 }, Name = "B_Fused", LiftLayers = liftLayers },
        };
        byte[] fused = GlbDisconnectedParts.FuseGroups(BuildGlb(Box("Hull", 6, 0, 0, 0, inward: false), a, b), jobs, 0.0, out var results);
        var whole = new GlbDisconnectedParts.Result { Bytes = fused };
        Assert.Equal(0, WrittenFaces(whole, "A_Fused").Sum(f => f.CornersBehind()));
        Assert.Equal(6, WrittenFaces(whole, "B_Fused").Sum(f => f.CornersBehind()));
        Assert.Contains(results[0].Details, d => d.StartsWith("normals: 6 corner(s) of 2 face(s) carry", StringComparison.Ordinal));
        Assert.Contains(results[1].Details, d => d.StartsWith("normals: 6 corner(s) of 2 face(s) are written", StringComparison.Ordinal));
    }
}
