using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using System.Text;
using Newtonsoft.Json.Linq;
using Xunit;

// FUSE (2026-09-15): several parts -> one welded shell with consistent winding, at the SOURCE (the Model Workshop).
// Fixtures are hand-built GLBs: a handful of quads whose positions, winding, UVs and materials are chosen so each
// rule has exactly one thing to prove. Outputs are read back from the written bytes, never from the inputs.
// one collection with the native kernel tests: the native/managed comparison below flips HafNativeKernels.Available
[Collection("native kernels switch")]
public partial class GlbFuseTests
{
    // ---- fixtures ----

    sealed class Part
    {
        public string Name; public float[] Positions; public int[] Indices; public float[] Uvs; public float[] Normals; public float[] Colors; public float[] Uvs1;
        public int Material = -1; public double[] Translation; public double[] Scale; public bool Skinned;
    }

    // a unit quad in the XY plane at z, spanning [x0,x1] x [y0,y1]; `inward` winds it so the geometric normal points -Z
    static Part Quad(string name, float x0, float x1, float y0, float y1, float z, bool inward = false, int material = -1)
    {
        var p = new Part { Name = name, Material = material,
            Positions = new[] { x0, y0, z,  x1, y0, z,  x1, y1, z,  x0, y1, z } };
        p.Indices = inward ? new[] { 0, 2, 1,  0, 3, 2 } : new[] { 0, 1, 2,  0, 2, 3 };
        return p;
    }

    // a closed axis-aligned box [0,s]^3 offset by o; `inward` winds every face toward the centre
    static Part Box(string name, float s, float ox, float oy, float oz, bool inward)
    {
        float[] v = {
            ox, oy, oz,  ox + s, oy, oz,  ox + s, oy + s, oz,  ox, oy + s, oz,
            ox, oy, oz + s,  ox + s, oy, oz + s,  ox + s, oy + s, oz + s,  ox, oy + s, oz + s };
        int[][] faces = { new[] { 0, 3, 2, 1 }, new[] { 4, 5, 6, 7 }, new[] { 0, 1, 5, 4 }, new[] { 2, 3, 7, 6 }, new[] { 0, 4, 7, 3 }, new[] { 1, 2, 6, 5 } };   // outward (CCW from outside)
        var idx = new List<int>();
        foreach (int[] q in faces)
        {
            if (inward) { idx.AddRange(new[] { q[0], q[2], q[1], q[0], q[3], q[2] }); }
            else { idx.AddRange(new[] { q[0], q[1], q[2], q[0], q[2], q[3] }); }
        }
        return new Part { Name = name, Positions = v, Indices = idx.ToArray() };
    }

    // a box without its top face (5 faces): an OPEN thin solid's two skins cancel in volume, so the twin rule decides
    static Part OpenBox(string name, float s, float ox, float oy, float oz, bool inward)
    {
        var full = Box(name, s, ox, oy, oz, inward);
        return new Part { Name = name, Positions = full.Positions, Indices = full.Indices.Take(6).Concat(full.Indices.Skip(12)).ToArray() };   // face 1 (top, +Y) dropped
    }

    static byte[] BuildGlb(params Part[] parts)
    {
        var bin = new List<byte>();
        var accessors = new JArray(); var views = new JArray(); var meshes = new JArray(); var nodes = new JArray(); var sceneNodes = new JArray();
        int View(int offset, int length, int target) { views.Add(new JObject { ["buffer"] = 0, ["byteOffset"] = offset, ["byteLength"] = length, ["target"] = target }); return views.Count - 1; }
        foreach (Part part in parts)
        {
            int vcount = part.Positions.Length / 3;
            int off = bin.Count; foreach (float f in part.Positions) bin.AddRange(BitConverter.GetBytes(f));
            double[] mins = { double.MaxValue, double.MaxValue, double.MaxValue }, maxs = { double.MinValue, double.MinValue, double.MinValue };
            for (int i = 0; i < vcount; i++) for (int a = 0; a < 3; a++) { mins[a] = Math.Min(mins[a], part.Positions[i * 3 + a]); maxs[a] = Math.Max(maxs[a], part.Positions[i * 3 + a]); }
            accessors.Add(new JObject { ["bufferView"] = View(off, vcount * 12, 34962), ["componentType"] = 5126, ["count"] = vcount, ["type"] = "VEC3", ["min"] = new JArray(mins), ["max"] = new JArray(maxs) });
            var attrs = new JObject { ["POSITION"] = accessors.Count - 1 };
            if (part.Normals != null)
            {
                off = bin.Count; foreach (float f in part.Normals) bin.AddRange(BitConverter.GetBytes(f));
                accessors.Add(new JObject { ["bufferView"] = View(off, vcount * 12, 34962), ["componentType"] = 5126, ["count"] = vcount, ["type"] = "VEC3" });
                attrs["NORMAL"] = accessors.Count - 1;
            }
            if (part.Uvs != null)
            {
                off = bin.Count; foreach (float f in part.Uvs) bin.AddRange(BitConverter.GetBytes(f));
                accessors.Add(new JObject { ["bufferView"] = View(off, vcount * 8, 34962), ["componentType"] = 5126, ["count"] = vcount, ["type"] = "VEC2" });
                attrs["TEXCOORD_0"] = accessors.Count - 1;
            }
            if (part.Uvs1 != null)
            {
                off = bin.Count; foreach (float f in part.Uvs1) bin.AddRange(BitConverter.GetBytes(f));
                accessors.Add(new JObject { ["bufferView"] = View(off, vcount * 8, 34962), ["componentType"] = 5126, ["count"] = vcount, ["type"] = "VEC2" });
                attrs["TEXCOORD_1"] = accessors.Count - 1;
            }
            if (part.Colors != null)
            {   // stored the compact way real exporters use: normalized unsigned bytes, RGBA
                off = bin.Count; foreach (float f in part.Colors) bin.Add((byte)Math.Round(f * 255));
                while ((bin.Count & 3) != 0) bin.Add(0);
                accessors.Add(new JObject { ["bufferView"] = View(off, vcount * 4, 34962), ["componentType"] = 5121, ["normalized"] = true, ["count"] = vcount, ["type"] = "VEC4" });
                attrs["COLOR_0"] = accessors.Count - 1;
            }
            int[] indices = part.Indices ?? Enumerable.Range(0, vcount).ToArray();
            off = bin.Count; foreach (int i in indices) bin.AddRange(BitConverter.GetBytes((ushort)i));
            while ((bin.Count & 3) != 0) bin.Add(0);
            accessors.Add(new JObject { ["bufferView"] = View(off, indices.Length * 2, 34963), ["componentType"] = 5123, ["count"] = indices.Length, ["type"] = "SCALAR" });
            var prim = new JObject { ["attributes"] = attrs, ["indices"] = accessors.Count - 1 };
            if (part.Material >= 0) prim["material"] = part.Material;
            meshes.Add(new JObject { ["name"] = part.Name + "Mesh", ["primitives"] = new JArray { prim } });
            var node = new JObject { ["name"] = part.Name, ["mesh"] = meshes.Count - 1 };
            if (part.Translation != null) node["translation"] = new JArray(part.Translation);
            if (part.Scale != null) node["scale"] = new JArray(part.Scale);
            if (part.Skinned) node["skin"] = 0;
            nodes.Add(node); sceneNodes.Add(nodes.Count - 1);
        }
        var root = new JObject
        {
            ["asset"] = new JObject { ["version"] = "2.0" }, ["scene"] = 0,
            ["scenes"] = new JArray { new JObject { ["nodes"] = sceneNodes } },
            ["nodes"] = nodes, ["meshes"] = meshes, ["accessors"] = accessors, ["bufferViews"] = views,
            ["buffers"] = new JArray { new JObject { ["byteLength"] = bin.Count } },
            ["materials"] = new JArray { new JObject { ["name"] = "m0" }, new JObject { ["name"] = "m1" } },
        };
        return WriteGlb(root, bin.ToArray());
    }

    static byte[] WriteGlb(JObject root, byte[] bin)
    {
        byte[] json = Encoding.UTF8.GetBytes(root.ToString(Newtonsoft.Json.Formatting.None));
        int jsonPad = (4 - json.Length % 4) % 4, binPad = (4 - bin.Length % 4) % 4;
        var bytes = new List<byte>();
        void U32(uint v) { bytes.AddRange(BitConverter.GetBytes(v)); }
        U32(0x46546C67); U32(2); U32((uint)(12 + 8 + json.Length + jsonPad + 8 + bin.Length + binPad));
        U32((uint)(json.Length + jsonPad)); U32(0x4E4F534A); bytes.AddRange(json); for (int i = 0; i < jsonPad; i++) bytes.Add(0x20);
        U32((uint)(bin.Length + binPad)); U32(0x004E4942); bytes.AddRange(bin); for (int i = 0; i < binPad; i++) bytes.Add(0);
        return bytes.ToArray();
    }

    // ---- readers over the OUTPUT bytes ----

    sealed class Glb
    {
        public JObject Root; public byte[] Bin;
        public JObject Node(string name) => Root["nodes"].OfType<JObject>().First(n => (string)n["name"] == name);
        public JArray Primitives(JObject node) => (JArray)((JObject)Root["meshes"][node.Value<int>("mesh")])["primitives"];
        public float[] Floats(int accessor, int comps)
        {
            var a = (JObject)Root["accessors"][accessor]; var v = (JObject)Root["bufferViews"][a.Value<int>("bufferView")];
            int off = (v.Value<int?>("byteOffset") ?? 0) + (a.Value<int?>("byteOffset") ?? 0); int count = a.Value<int>("count");
            var r = new float[count * comps];
            for (int i = 0; i < r.Length; i++) r[i] = BitConverter.ToSingle(Bin, off + i * 4);
            return r;
        }
        public uint[] Indices(int accessor)
        {
            var a = (JObject)Root["accessors"][accessor]; var v = (JObject)Root["bufferViews"][a.Value<int>("bufferView")];
            int off = (v.Value<int?>("byteOffset") ?? 0) + (a.Value<int?>("byteOffset") ?? 0); int count = a.Value<int>("count");
            Assert.Equal(5125, a.Value<int>("componentType"));
            var r = new uint[count];
            for (int i = 0; i < count; i++) r[i] = BitConverter.ToUInt32(Bin, off + i * 4);
            return r;
        }
    }

    static Glb Read(byte[] glb)
    {
        uint jsonLen = BitConverter.ToUInt32(glb, 12);
        string json = Encoding.UTF8.GetString(glb, 20, (int)jsonLen);
        int binHeader = 20 + (int)jsonLen; uint binLen = BitConverter.ToUInt32(glb, binHeader);
        var bin = new byte[binLen]; Array.Copy(glb, binHeader + 8, bin, 0, binLen);
        return new Glb { Root = JObject.Parse(json), Bin = bin };
    }

    // per-triangle geometric normals of a primitive, from the written positions and indices
    static List<double[]> FaceNormals(Glb g, JObject prim)
    {
        float[] p = g.Floats(((JObject)prim["attributes"]).Value<int>("POSITION"), 3);
        uint[] ix = g.Indices(prim.Value<int>("indices"));
        var r = new List<double[]>();
        for (int t = 0; t < ix.Length; t += 3)
        {
            double ax = p[ix[t] * 3], ay = p[ix[t] * 3 + 1], az = p[ix[t] * 3 + 2];
            double bx = p[ix[t + 1] * 3] - ax, by = p[ix[t + 1] * 3 + 1] - ay, bz = p[ix[t + 1] * 3 + 2] - az;
            double cx = p[ix[t + 2] * 3] - ax, cy = p[ix[t + 2] * 3 + 1] - ay, cz = p[ix[t + 2] * 3 + 2] - az;
            r.Add(new[] { by * cz - bz * cy, bz * cx - bx * cz, bx * cy - by * cx });
        }
        return r;
    }

    static int TriangleCount(Glb g, JObject node) => g.Primitives(node).Sum(p => (int)g.Indices(((JObject)p).Value<int>("indices")).Length / 3);
    static int VertexCount(Glb g, JObject node) => g.Primitives(node).Sum(p => (int)g.Root["accessors"][((JObject)((JObject)p)["attributes"]).Value<int>("POSITION")].Value<int>("count"));

    // ---- the rules ----

    [Fact]
    public void Two_abutting_plates_one_inverted_become_one_consistent_welded_island()
    {
        // A: x 0..1, B: x 1..2, sharing the seam x=1 by POSITION only (separate nodes); B is wound inward.
        byte[] src = BuildGlb(Quad("A", 0, 1, 0, 1, 0), Quad("B", 1, 2, 0, 1, 0, inward: true));
        var r = GlbDisconnectedParts.FuseNodes(src, new[] { 0, 1 }, 0.001);

        Assert.True(r.Changed);
        Assert.Equal(4, r.SourceTriangles); Assert.Equal(4, r.OutputTriangles);
        Assert.Equal(1, r.IslandsBefore);          // the seam vertices coincide EXACTLY, so by position the plates already connect
        Assert.Equal(1, r.IslandsAfter);
        Assert.Equal(8, r.VerticesBefore); Assert.Equal(6, r.VerticesAfter);   // the two seam vertices welded
        Assert.Equal(2, r.FacesRewound);           // one plate's two triangles reversed to agree with the other (a tie: parity 1 goes)
        var g = Read(r.Bytes);
        var fused = g.Node("A_Fused");
        Assert.Null(g.Node("A")["mesh"]); Assert.Null(g.Node("B")["mesh"]);
        var normals = FaceNormals(g, (JObject)g.Primitives(fused)[0]);
        Assert.Equal(4, normals.Count);
        Assert.All(normals, n => Assert.True(Math.Sign(n[2]) == Math.Sign(normals[0][2]), "every face winds the same way"));
        Assert.Contains("1 made consistent", r.Details[0]);
    }

    [Fact]
    public void An_open_sheet_facing_the_hull_interior_is_reversed_a_correct_one_is_kept()
    {
        // Three separate open sheets (nothing touches): a side wall (normal +X, away from the hull centre — kept),
        // a bottom plate at y=0 facing DOWN (a hull bottom: away from the belly a quarter up the model — kept), and a
        // deck at y=5 whose normal points DOWN toward the belly — the one that must be reversed. Y is up.
        var wall = new Part { Name = "Wall", Positions = new float[] { 5, 0, -4,  5, 0, 4,  5, 6, 4,  5, 6, -4 }, Indices = new[] { 0, 3, 2, 0, 2, 1 } };   // (b-a)x(c-a): (0,6,0)x(0,6,8) = (48,0,0): +X, away from the centre
        var floor = new Part { Name = "Floor", Positions = new float[] { -4, 0, -3,  -4, 0, 3,  3, 0, 3,  3, 0, -3 }, Indices = new[] { 0, 2, 1, 0, 3, 2 } };   // wound to face DOWN
        var deck = new Part { Name = "Deck", Positions = new float[] { -4, 5, -3,  3, 5, -3,  3, 5, 3,  -4, 5, 3 }, Indices = new[] { 0, 1, 2, 0, 2, 3 } };   // (b-a)x(c-a): (7,0,0)x(7,0,6) = (0,-42,0): DOWN
        byte[] src = BuildGlb(wall, floor, deck);
        var r = GlbDisconnectedParts.FuseNodes(src, new[] { 0, 1, 2 }, 0.0);   // no welding: three open islands

        Assert.Equal(3, r.IslandsAfter);
        Assert.True(r.FacesRewound == 2, "the deck's two triangles only — " + r.Details[0]);
        var g = Read(r.Bytes);
        var normals = FaceNormals(g, (JObject)g.Primitives(g.Node("Wall_Fused"))[0]);
        Assert.Equal(2, normals.Count(n => n[0] > 0 && Math.Abs(n[1]) < 1e-6));   // wall still +X
        Assert.Equal(2, normals.Count(n => n[1] > 0));                            // deck now UP
        Assert.Equal(2, normals.Count(n => n[1] < 0));                            // the hull bottom still DOWN
        Assert.Contains("3 open sheet(s) judged, 1 reversed", r.Details[0]);
    }

    [Fact]
    public void A_closed_shell_wound_inward_is_reversed_whole_a_correct_one_is_untouched()
    {
        byte[] inverted = BuildGlb(Box("Box", 2, 0, 0, 0, inward: true));
        var r = GlbDisconnectedParts.FuseNodes(inverted, new[] { 0 }, 0.001);
        Assert.Equal(12, r.FacesRewound);
        Assert.Contains("1 closed shell(s) reversed whole", r.Details[0]);
        var g = Read(r.Bytes);
        var normals = FaceNormals(g, (JObject)g.Primitives(g.Node("Box_Fused"))[0]);
        float[] p = g.Floats(((JObject)((JObject)g.Primitives(g.Node("Box_Fused"))[0])["attributes"]).Value<int>("POSITION"), 3);
        uint[] ix = g.Indices(((JObject)g.Primitives(g.Node("Box_Fused"))[0]).Value<int>("indices"));
        for (int t = 0; t < normals.Count; t++)
        {   // outward: the face normal points away from the box centre (1,1,1)
            double cx = (p[ix[t * 3] * 3] + p[ix[t * 3 + 1] * 3] + p[ix[t * 3 + 2] * 3]) / 3 - 1, cy = (p[ix[t * 3] * 3 + 1] + p[ix[t * 3 + 1] * 3 + 1] + p[ix[t * 3 + 2] * 3 + 1]) / 3 - 1, cz = (p[ix[t * 3] * 3 + 2] + p[ix[t * 3 + 1] * 3 + 2] + p[ix[t * 3 + 2] * 3 + 2]) / 3 - 1;
            Assert.True(normals[t][0] * cx + normals[t][1] * cy + normals[t][2] * cz > 0, "face " + t + " must face outward");
        }

        var ok = GlbDisconnectedParts.FuseNodes(BuildGlb(Box("Box", 2, 0, 0, 0, inward: false)), new[] { 0 }, 0.001);
        Assert.Equal(0, ok.FacesRewound);
        Assert.Contains("0 closed shell(s) reversed whole", ok.Details[0]);
    }

    [Fact]
    public void A_UV_seam_keeps_its_vertices_while_connectivity_still_merges_the_plates()
    {
        // same abutting plates, both correctly wound, but the seam vertices carry DIFFERENT UVs on each side
        var a = Quad("A", 0, 1, 0, 1, 0); a.Uvs = new float[] { 0, 0, 0.5f, 0, 0.5f, 1, 0, 1 };
        var b = Quad("B", 1, 2, 0, 1, 0); b.Uvs = new float[] { 0.7f, 0, 1, 0, 1, 1, 0.7f, 1 };   // x=1 edge: 0.7, not 0.5
        var r = GlbDisconnectedParts.FuseNodes(BuildGlb(a, b), new[] { 0, 1 }, 0.001);
        Assert.Equal(1, r.IslandsAfter);            // connected by position
        Assert.Equal(8, r.VerticesAfter);           // but no vertex merged across the UV seam
        Assert.Equal(0, r.FacesRewound);
        var g = Read(r.Bytes);
        var prim = (JObject)g.Primitives(g.Node("A_Fused"))[0];
        Assert.NotNull(((JObject)prim["attributes"])["TEXCOORD_0"]);
        float[] uv = g.Floats(((JObject)prim["attributes"]).Value<int>("TEXCOORD_0"), 2);
        Assert.Contains(0.5f, uv); Assert.Contains(0.7f, uv);
    }

    [Fact]
    public void Materials_become_separate_primitives_of_the_one_fused_mesh()
    {
        var r = GlbDisconnectedParts.FuseNodes(BuildGlb(Quad("A", 0, 1, 0, 1, 0, material: 0), Quad("B", 1, 2, 0, 1, 0, material: 1), Quad("C", 2, 3, 0, 1, 0, material: 0)), new[] { 0, 1, 2 }, 0.001);
        var g = Read(r.Bytes);
        var prims = g.Primitives(g.Node("A_Fused"));
        Assert.Equal(2, prims.Count);
        Assert.Equal(0, ((JObject)prims[0]).Value<int>("material")); Assert.Equal(1, ((JObject)prims[1]).Value<int>("material"));
        Assert.Equal(4, g.Indices(((JObject)prims[0]).Value<int>("indices")).Length / 3);   // A + C
        Assert.Equal(2, g.Indices(((JObject)prims[1]).Value<int>("indices")).Length / 3);   // B
        Assert.Equal(6, r.OutputTriangles);
    }

    [Fact]
    public void The_weld_distance_decides_whether_a_gap_joins()
    {
        // B starts 0.3 past A's edge: a gap of 0.3 on a model 2.3 long
        var far = BuildGlb(Quad("A", 0, 1, 0, 1, 0), Quad("B", 1.3f, 2.3f, 0, 1, 0, inward: true));
        var tight = GlbDisconnectedParts.FuseNodes(far, new[] { 0, 1 }, 0.05);    // 0.05 * 2.3 = 0.115 < 0.3: stays apart
        Assert.Equal(2, tight.IslandsAfter);
        Assert.Equal(8, tight.VerticesAfter);
        var wide = GlbDisconnectedParts.FuseNodes(far, new[] { 0, 1 }, 0.2);      // 0.2 * 2.3 = 0.46 > 0.3: welded, and B's winding follows A's
        Assert.Equal(1, wide.IslandsAfter);
        Assert.Equal(6, wide.VerticesAfter);
        Assert.Equal(2, wide.FacesRewound);
        // closing a real gap is the weld doing its job, not damage: both plates stretch to the seam's midpoint x = 1.15
        // (2 plates x 1.15 x 1 = 2.3 from 2 x 1 x 1 = 2), no face is lost, and the fuse says nothing about the weld
        Assert.Equal(2.0, wide.SurfaceBefore, 5); Assert.Equal(2.3, wide.SurfaceAfter, 5);
        Assert.Equal(0, wide.FacesFlattened); Assert.False(wide.WeldDamaged);
        Assert.DoesNotContain(wide.Warnings, w => w.Contains("flattened"));
    }

    // a square tube along X (a davit, a chain link's bar): `rings` segments of four sides, `w` wide, `len` long, open ends
    static Part Tube(string name, float len, float w, int rings)
    {
        var p = new List<float>(); var idx = new List<int>();
        for (int r = 0; r <= rings; r++)
        {
            float x = len * r / rings;
            p.AddRange(new[] { x, 0, 0,  x, w, 0,  x, w, w,  x, 0, w });
        }
        for (int r = 0; r < rings; r++) for (int k = 0; k < 4; k++)
        {
            int a = r * 4 + k, b = r * 4 + (k + 1) % 4, c = a + 4, d = b + 4;
            idx.AddRange(new[] { a, c, b,  b, c, d });
        }
        return new Part { Name = name, Positions = p.ToArray(), Indices = idx.ToArray() };
    }

    [Fact]
    public void A_weld_wider_than_a_part_flattens_it_and_the_fuse_says_so()
    {
        // RSS Centurion, 2026-11-24: the dial at 2.288 permille welded group K within 2.09, its davits are tubes 5.5 across with
        // ring corners closer than that, and the davits were gone from the fused ship. A tube 100 long, 1 wide, a ring every 10:
        // surface = 4 sides x 100 x 1 = 400, faces = 10 rings x 4 sides x 2 = 80.
        byte[] tube = BuildGlb(Tube("Davit", 100, 1, 10));

        // 0.02 x 100 = 2: wider than a ring (1 across, 1.414 corner to corner), narrower than the 10 between rings.
        // Every ring becomes one point, every face keeps two corners on one point: the tube is a line.
        var wide = GlbDisconnectedParts.FuseNodes(tube, new[] { 0 }, 0.02);
        Assert.Equal(80, wide.SourceTriangles); Assert.Equal(80, wide.OutputTriangles);   // the triangles are all still there...
        Assert.Equal(400.0, wide.SurfaceBefore, 3);
        Assert.Equal(0.0, wide.SurfaceAfter, 9);                                           // ...with nothing left to see
        Assert.Equal(80, wide.FacesFlattened);
        Assert.Contains("0 face(s) smaller than the weld kept collapsed", wide.Details[0]);   // the summary's count sees none of it: no face has all THREE corners on one point
        Assert.True(wide.WeldDamaged);
        Assert.Contains(wide.Warnings, w => w.Contains("flattened 80 of 80 face(s)") && w.Contains("kept 0% of its surface") && w.Contains("Set the weld to 0"));

        // 0.005 x 100 = 0.5: a weld that is on but narrower than the tube harms nothing, and says nothing
        var narrow = GlbDisconnectedParts.FuseNodes(tube, new[] { 0 }, 0.005);
        Assert.Equal(400.0, narrow.SurfaceAfter, 3); Assert.Equal(0, narrow.FacesFlattened); Assert.False(narrow.WeldDamaged);
        Assert.DoesNotContain(narrow.Warnings, w => w.Contains("flattened"));

        // at 0 the tube is untouched
        var exact = GlbDisconnectedParts.FuseNodes(tube, new[] { 0 }, 0.0);
        Assert.Equal(400.0, exact.SurfaceBefore, 3); Assert.Equal(400.0, exact.SurfaceAfter, 3);
        Assert.Equal(0, exact.FacesFlattened); Assert.False(exact.WeldDamaged);
        Assert.DoesNotContain(exact.Warnings, w => w.Contains("flattened"));
    }

    [Fact]
    public void One_part_flattened_inside_a_large_group_is_named()
    {
        // Review of the first cut: the thresholds are shares of the GROUP, so a davit beside a deck passed in silence.
        // A deck of 100 x 100 unit cells (20,000 faces, surface 10,000) at y = -5, and a tube 10 long, 0.1 wide, a ring
        // every 1 (80 faces, surface 4 x 10 x 0.1 = 4). Weld 0.002 x 100 = 0.2: wider than the tube's rings (0.141 corner
        // to corner), narrower than a deck cell and than the 1 between rings. 80 of 20,080 faces is 0.4%, 4 of 10,004 is 0.04%.
        var r = GlbDisconnectedParts.FuseNodes(BuildGlb(Grid("Deck", 100, -5), Tube("Davit", 10, 0.1f, 10)), new[] { 0, 1 }, 0.002);
        Assert.Equal(20080, r.SourceTriangles);
        Assert.Equal(80, r.FacesFlattened);
        Assert.Equal(10004.0, r.SurfaceBefore, 2); Assert.Equal(10000.0, r.SurfaceAfter, 2);
        Assert.Equal(2, r.PartsMeasured); Assert.Equal(new[] { "Davit" }, r.PartsFlattened);
        Assert.True(r.WeldDamaged);
        Assert.Contains(r.Warnings, w => w.Contains("flattened 80 of 20,080 face(s)") && w.Contains("1 of 2 part(s) lost at least half their faces or their surface ('Davit')"));

        // the same pair at 0: nothing flattened, no part named
        var exact = GlbDisconnectedParts.FuseNodes(BuildGlb(Grid("Deck", 100, -5), Tube("Davit", 10, 0.1f, 10)), new[] { 0, 1 }, 0.0);
        Assert.Equal(0, exact.FacesFlattened); Assert.Empty(exact.PartsFlattened); Assert.False(exact.WeldDamaged);
    }

    [Fact]
    public void Surface_lost_without_a_flattened_face_is_reported_too()
    {
        // two unit plates overlapping by 0.2 (A 0..1, B 0.8..1.8), weld 0.2 x 1.8 = 0.36: A's right edge and B's left meet at
        // 0.9, each plate is 0.9 wide, 2.0 becomes 1.8 - a tenth of the surface gone and every face still has area
        var r = GlbDisconnectedParts.FuseNodes(BuildGlb(Quad("A", 0, 1, 0, 1, 0), Quad("B", 0.8f, 1.8f, 0, 1, 0)), new[] { 0, 1 }, 0.2);
        Assert.Equal(2.0, r.SurfaceBefore, 5); Assert.Equal(1.8, r.SurfaceAfter, 5);
        Assert.Equal(0, r.FacesFlattened); Assert.Empty(r.PartsFlattened);   // each plate lost a tenth, not half
        Assert.True(r.WeldDamaged);
        Assert.Contains(r.Warnings, w => w.Contains("flattened 0 of 4 face(s)") && w.Contains("kept 90% of its surface"));
    }

    [Fact]
    public void A_face_already_flat_at_weld_zero_is_not_the_dials_doing()
    {
        // a 5 x 5 plate and, above it, a sliver: two corners ONE FLOAT apart (2 and the next float, 2.4e-7), the third 0.7 away.
        // The coincident weld of dial 0 (a millionth of the 5-long group = 5e-6) joins the two corners: the sliver is flat
        // at 0. Review of the first cut: a dial typed at 0.0005 permille (5e-7 of the length, UNDER that millionth) wrote
        // the bytes of weld 0 and was told the weld had damaged the group and to set it to 0.
        float next = BitConverter.ToSingle(BitConverter.GetBytes(BitConverter.ToInt32(BitConverter.GetBytes(2f), 0) + 1), 0);
        Assert.True(next > 2f && next - 2f < 1e-6f);
        var sliver = new Part { Name = "Sliver", Positions = new[] { 2f, 2f, 1f,  next, 2f, 1f,  2.5f, 2.5f, 1f }, Indices = new[] { 0, 1, 2 } };
        byte[] src = BuildGlb(Quad("Plate", 0, 5, 0, 5, 0), sliver);
        var zero = GlbDisconnectedParts.FuseNodes(src, new[] { 0, 1 }, 0.0);
        var tiny = GlbDisconnectedParts.FuseNodes(src, new[] { 0, 1 }, 5e-7);
        var real = GlbDisconnectedParts.FuseNodes(src, new[] { 0, 1 }, 0.1);   // 0.5: still short of the sliver's third corner (0.707) and of the plate above which it sits (1)
        Assert.Equal(zero.Bytes, tiny.Bytes);
        foreach (var r in new[] { zero, tiny, real })
        {
            Assert.Equal(0, r.FacesFlattened); Assert.Empty(r.PartsFlattened); Assert.False(r.WeldDamaged);
            Assert.DoesNotContain(r.Warnings, w => w.Contains("flattened"));
        }
    }

    [Fact]
    public void Baseline_slivers_do_not_count_as_area_lost_to_the_dial()
    {
        var sliver = new Part
        {
            Name = "Sliver",
            Positions = new[] { 0f, 0f, 100f, 0.00005f, 0f, 100f, 0f, 1f, 100f },
            Indices = new[] { 0, 1, 2 }
        };
        byte[] src = BuildGlb(Quad("Plate", 0, 0.0002f, 0, 1, 0), sliver);
        var zero = GlbDisconnectedParts.FuseNodes(src, new[] { 0, 1 }, 0.0);
        // Test both sides of the distance floor. Neither weld changes the baseline geometry.
        foreach (double dial in new[] { 5e-7, 1.1e-6 })
        {
            var r = GlbDisconnectedParts.FuseNodes(src, new[] { 0, 1 }, dial);
            Assert.Equal(zero.Bytes, r.Bytes);
            Assert.False(r.WeldDamaged);
            Assert.Equal(zero.SurfaceAfter, r.SurfaceBefore);
            Assert.Equal(r.SurfaceBefore, r.SurfaceAfter);
            Assert.Equal(2, r.FacesMeasured);
            Assert.Equal(1, r.PartsMeasured);
        }
    }

    [Fact]
    public void The_weld_measurement_reaches_the_window_through_FuseGroups_one_distance_per_group()
    {
        // the window calls FuseGroups. Two groups at one dial (0.02): the tube is 100 long and welds within 2 (flattened);
        // the unit plate welds within 0.02 (untouched) - the distance is each GROUP's, which is how one dial hit some groups only
        byte[] src = BuildGlb(Tube("Davit", 100, 1, 10), Quad("Plate", 0, 1, 0, 1, 50));
        GlbDisconnectedParts.FuseGroups(src, new List<GlbDisconnectedParts.FuseJob> {
            new GlbDisconnectedParts.FuseJob { NodeIndices = new[] { 0 }, Name = "Fused_A_Davit" },
            new GlbDisconnectedParts.FuseJob { NodeIndices = new[] { 1 }, Name = "Fused_B_Plate" } }, 0.02, out var results);
        Assert.True(results[0].WeldDamaged); Assert.Equal(80, results[0].FacesFlattened); Assert.Equal(new[] { "Davit" }, results[0].PartsFlattened);
        Assert.Equal(400.0, results[0].SurfaceBefore, 3); Assert.Equal(0.0, results[0].SurfaceAfter, 9);
        Assert.False(results[1].WeldDamaged); Assert.Equal(0, results[1].FacesFlattened); Assert.Empty(results[1].PartsFlattened);
        Assert.Equal(1.0, results[1].SurfaceBefore, 6); Assert.Equal(1.0, results[1].SurfaceAfter, 6);
    }

    [Fact]
    public void Weld_damage_is_a_hundredth_of_the_faces_or_of_the_surface_and_never_at_weld_zero()
    {
        Assert.True(GlbDisconnectedParts.WeldDamaged(0.001, 20080, 80, 10004.0, 10000.0, 1));    // one part mostly gone decides, however small its share
        Assert.False(GlbDisconnectedParts.WeldDamaged(0.001, 20080, 80, 10004.0, 10000.0, 0));
        Assert.False(GlbDisconnectedParts.WeldDamaged(0.0, 20080, 80, 10004.0, 10000.0, 1));     // still never at weld 0
        Assert.True(GlbDisconnectedParts.PartMostlyGone(80, 40, 4.0, 4.0));                       // half its faces
        Assert.False(GlbDisconnectedParts.PartMostlyGone(80, 39, 4.0, 2.1));
        Assert.True(GlbDisconnectedParts.PartMostlyGone(80, 0, 4.0, 2.0));                        // half its surface
        Assert.False(GlbDisconnectedParts.PartMostlyGone(0, 0, 0.0, 0.0));                        // a part with no faces is not "gone"
        Assert.False(GlbDisconnectedParts.PartMostlyGone(1, 0, 0.0, 0.0));                        // nor one whose only face never had area
        Assert.False(GlbDisconnectedParts.WeldDamaged(0.0, 100, 100, 1.0, 0.0));        // weld 0: nothing to lower, never a warning
        Assert.True(GlbDisconnectedParts.WeldDamaged(0.001, 100, 1, 1.0, 1.0));         // 1 face in 100
        Assert.False(GlbDisconnectedParts.WeldDamaged(0.001, 101, 1, 1.0, 1.0));        // under a hundredth
        Assert.True(GlbDisconnectedParts.WeldDamaged(0.001, 100, 0, 100.0, 99.0));      // a hundredth of the surface lost
        Assert.False(GlbDisconnectedParts.WeldDamaged(0.001, 100, 0, 100.0, 99.5));
        Assert.False(GlbDisconnectedParts.WeldDamaged(0.001, 100, 0, 100.0, 115.0));    // surface gained: a closed gap, not damage
        Assert.False(GlbDisconnectedParts.WeldDamaged(0.001, 0, 0, 0.0, 0.0));          // nothing fused
    }

    [Fact]
    public void A_lap_strip_lying_on_its_plate_and_facing_with_it_is_not_treated_as_inverted()
    {
        // The Teutonic's Object_8: a riveted strip folded back OVER the plate along a shared edge, both authored +Z.
        // In manifold terms a fold-back must face the other way, so the plain majority rule flipped every strip to
        // face inward and they rendered as dark lines. Same traversal + agreeing normals = a lap: leave it alone.
        var plate = new Part { Name = "Plate", Positions = new float[] { 0, 0, 0,  2, 0, 0,  2, 1, 0,  0, 1, 0 }, Indices = new[] { 0, 1, 2, 0, 2, 3 } };           // +Z
        var strip = new Part { Name = "Strip", Positions = new float[] { 0, 1, 0,  0, 0.6f, 0.01f,  2, 0.6f, 0.01f,  2, 1, 0 }, Indices = new[] { 0, 1, 2, 0, 2, 3 } };   // +Z, shares the y=1 edge, lies over the plate
        var r = GlbDisconnectedParts.FuseNodes(BuildGlb(plate, strip), new[] { 0, 1 }, 0.0);
        Assert.Equal(1, r.IslandsAfter);
        Assert.Equal(0, r.FacesRewound);
        var g = Read(r.Bytes);
        var normals = FaceNormals(g, (JObject)g.Primitives(g.Node("Plate_Fused"))[0]);
        Assert.Equal(4, normals.Count(n => n[2] > 0));   // plate AND strip still face +Z

        // the control: the same strip folded over but authored facing DOWN is a thin solid's LIP — the manifold rule
        // reads a fold-back facing the other way as consistent, and it is left exactly as authored (both cases: the
        // artist's winding wins; only a fold-back that CONTRADICTS the manifold rule and yet agrees in direction is a lap)
        var down = new Part { Name = "Strip", Positions = strip.Positions, Indices = new[] { 0, 2, 1, 0, 3, 2 } };   // -Z
        var r2 = GlbDisconnectedParts.FuseNodes(BuildGlb(plate, down), new[] { 0, 1 }, 0.0);
        // (2026-09-17) that control is a thin solid whose two skins face INTO their own gap — the double-skin rule now reads
        // it as inside-out and turns it whole (plate down, strip up: material behind both), which is the right reading
        Assert.Equal(4, r2.FacesRewound);
        Assert.Contains("double skin", r2.Details[1]);
        var normals2 = FaceNormals(Read(r2.Bytes), (JObject)Read(r2.Bytes).Primitives(Read(r2.Bytes).Node("Plate_Fused"))[0]);
        Assert.Equal(2, normals2.Count(n => n[2] > 0));
        Assert.Equal(2, normals2.Count(n => n[2] < 0));
    }

    [Fact]
    public void A_triangle_smaller_than_the_weld_is_kept_collapsed_and_joins_no_island()
    {
        // a plate plus a rivet-sized triangle far from it; the weld distance (0.2 of the 2-long model = 0.4) swallows the rivet
        var rivet = new Part { Name = "Rivet", Positions = new float[] { 1.9f, 0.5f, 0,  2.0f, 0.5f, 0,  1.95f, 0.6f, 0 }, Indices = new[] { 0, 1, 2 } };
        var r = GlbDisconnectedParts.FuseNodes(BuildGlb(Quad("A", 0, 1, 0, 1, 0), rivet), new[] { 0, 1 }, 0.2);
        Assert.Equal(3, r.SourceTriangles); Assert.Equal(3, r.OutputTriangles);   // preserved, as always
        Assert.Equal(1, r.IslandsAfter);                                          // the collapsed rivet is no island
        Assert.Contains("1 face(s) smaller than the weld kept collapsed", r.Details[0]);
        Assert.StartsWith("largest islands: ", r.Details[1]);
        var g = Read(r.Bytes);
        Assert.Equal(3, TriangleCount(g, g.Node("A_Fused")));
        Assert.Equal(5, VertexCount(g, g.Node("A_Fused")));                       // 4 plate corners + the rivet's one welded vertex
        Assert.Equal(1, r.FacesFlattened); Assert.True(r.WeldDamaged);            // 1 face of 3 gone: the fuse warns
        Assert.Contains(r.Warnings, w => w.Contains("flattened 1 of 3 face(s)"));

        var exact = GlbDisconnectedParts.FuseNodes(BuildGlb(Quad("A", 0, 1, 0, 1, 0), rivet), new[] { 0, 1 }, 0.0);
        Assert.Equal(2, exact.IslandsAfter);                                      // at 0 nothing collapses: the rivet is its own open sheet
        Assert.Contains("0 face(s) smaller than the weld kept collapsed", exact.Details[0]);
    }

    [Fact]
    public void Parent_transforms_are_baked_into_the_fused_world_space_mesh()
    {
        var a = Quad("A", 0, 1, 0, 1, 0); a.Translation = new double[] { 10, 0, 0 };
        var b = Quad("B", 0, 1, 0, 1, 0); b.Translation = new double[] { 11, 0, 0 };   // abuts A at world x=11
        var r = GlbDisconnectedParts.FuseNodes(BuildGlb(a, b), new[] { 0, 1 }, 0.001);
        Assert.Equal(1, r.IslandsAfter);
        var g = Read(r.Bytes);
        var fused = g.Node("A_Fused");
        Assert.Null(fused["translation"]);
        float[] p = g.Floats(((JObject)((JObject)g.Primitives(fused)[0])["attributes"]).Value<int>("POSITION"), 3);
        Assert.Equal(10f, Enumerable.Range(0, p.Length / 3).Min(i => p[i * 3]));
        Assert.Equal(12f, Enumerable.Range(0, p.Length / 3).Max(i => p[i * 3]));
    }

    [Fact]
    public void Refuses_morphing_parts_empty_selections_and_bad_weld_values()
    {
        // (a skinned part was refused here as well until 2026-12-27: GlbFuseTests.Skinned.cs)
        var morphing = new Part { Name = "M", Positions = new float[] { 0, 0, 0, 1, 0, 0, 0, 1, 0 }, Indices = new[] { 0, 1, 2 } };
        var refused = Assert.Throws<System.IO.InvalidDataException>(() => GlbDisconnectedParts.FuseNodes(SkWithMorphTargets(BuildGlb(morphing), 0), new[] { 0 }, 0.001));
        Assert.Equal("'M' has morph targets — fuse static parts only.", refused.Message);
        Assert.Throws<ArgumentException>(() => GlbDisconnectedParts.FuseNodes(BuildGlb(Quad("A", 0, 1, 0, 1, 0)), new int[0], 0.001));
        Assert.Throws<ArgumentOutOfRangeException>(() => GlbDisconnectedParts.FuseNodes(BuildGlb(Quad("A", 0, 1, 0, 1, 0)), new[] { 0 }, -1));
    }

    [Fact]
    public void Vertex_normals_follow_the_final_winding()
    {
        // B authored inward WITH matching inward normals; after the majority flip its normals must point +Z like A's
        var a = Quad("A", 0, 1, 0, 1, 0); a.Normals = new float[] { 0, 0, 1, 0, 0, 1, 0, 0, 1, 0, 0, 1 };
        var b = Quad("B", 1, 2, 0, 1, 0, inward: true); b.Normals = new float[] { 0, 0, -1, 0, 0, -1, 0, 0, -1, 0, 0, -1 };
        var r = GlbDisconnectedParts.FuseNodes(BuildGlb(a, b), new[] { 0, 1 }, 0.001);
        var g = Read(r.Bytes);
        var prim = (JObject)g.Primitives(g.Node("A_Fused"))[0];
        float[] n = g.Floats(((JObject)prim["attributes"]).Value<int>("NORMAL"), 3);
        for (int i = 0; i < n.Length / 3; i++) Assert.True(n[i * 3 + 2] > 0.99f, "vertex " + i + " normal must point +Z after the flip");
    }

    // ---- review of 4e748c1 (2026-09-15) ----

    // a flat n x n grid of quads in the XZ plane at height y, every triangle wound to face +Y
    static Part Grid(string name, int n, float y)
    {
        var p = new List<float>(); var idx = new List<int>();
        for (int r = 0; r <= n; r++) for (int c = 0; c <= n; c++) { p.Add(c); p.Add(y); p.Add(r); }
        for (int r = 0; r < n; r++) for (int c = 0; c < n; c++)
        {
            int a = r * (n + 1) + c, b = a + 1, d = a + (n + 1), e = d + 1;   // (b-a)x(d-a) = (1,0,0)x(0,0,1) = (0,-1,0): so wind a,d,b for +Y
            idx.AddRange(new[] { a, d, b, b, d, e });
        }
        return new Part { Name = name, Positions = p.ToArray(), Indices = idx.ToArray() };
    }

    [Fact]
    public void A_densely_triangulated_open_deck_below_the_origin_is_not_a_closed_shell()
    {
        // 5x5 quads: 20 boundary edges of 85 (23 %) — under a "mostly closed" threshold this was judged by signed
        // volume, and a correct upward deck at y=-1 came back with all 50 triangles reversed. Closed means no boundary edge.
        var r = GlbDisconnectedParts.FuseNodes(BuildGlb(Grid("Deck", 5, -1)), new[] { 0 }, 0.0);
        Assert.Equal(50, r.SourceTriangles);
        Assert.Equal(0, r.FacesRewound);
        Assert.Contains("1 open sheet(s) judged, 0 reversed; 0 closed shell(s) reversed whole", r.Details[0]);
        var g = Read(r.Bytes);
        Assert.All(FaceNormals(g, (JObject)g.Primitives(g.Node("Deck_Fused"))[0]), n => Assert.True(n[1] > 0, "still faces up"));

        // and a genuinely closed shell is still judged by volume wherever it sits: a box entirely below and behind the origin
        var far = GlbDisconnectedParts.FuseNodes(BuildGlb(Box("Box", 2, -10, -10, -10, inward: true)), new[] { 0 }, 0.0);
        Assert.Equal(12, far.FacesRewound);
        Assert.Contains("1 closed shell(s) reversed whole", far.Details[0]);
        var farOk = GlbDisconnectedParts.FuseNodes(BuildGlb(Box("Box", 2, -10, -10, -10, inward: false)), new[] { 0 }, 0.0);
        Assert.Equal(0, farOk.FacesRewound);
    }

    [Fact]
    public void A_gap_inside_the_weld_closes_even_where_a_UV_seam_keeps_separate_vertices()
    {
        // B starts 0.01 past A's edge with DIFFERENT UVs at the seam: connectivity welded them (one island) but the
        // separately emitted seam vertices kept x=1.0 and x=1.01 — a visible crack. One position per welded class.
        var a = Quad("A", 0, 1, 0, 1, 0); a.Uvs = new float[] { 0, 0, 0.5f, 0, 0.5f, 1, 0, 1 };
        var b = Quad("B", 1.01f, 2.01f, 0, 1, 0); b.Uvs = new float[] { 0.7f, 0, 1, 0, 1, 1, 0.7f, 1 };
        var r = GlbDisconnectedParts.FuseNodes(BuildGlb(a, b), new[] { 0, 1 }, 0.05);   // 0.05 * 2.01 = 0.1 > 0.01
        Assert.Equal(1, r.IslandsAfter);
        Assert.Equal(8, r.VerticesAfter);            // the UV seam still keeps its own vertices…
        var g = Read(r.Bytes);
        var prim = (JObject)g.Primitives(g.Node("A_Fused"))[0];
        float[] p = g.Floats(((JObject)prim["attributes"]).Value<int>("POSITION"), 3);
        var xs = Enumerable.Range(0, p.Length / 3).Select(i => p[i * 3]).OrderBy(x => x).ToList();
        Assert.Equal(4, xs.Count(x => Math.Abs(x - 1.005f) < 1e-5f));   // …but all four seam vertices sit on ONE line, the class centroid
        Assert.DoesNotContain(xs, x => Math.Abs(x - 1.0f) < 1e-6f || Math.Abs(x - 1.01f) < 1e-6f);
        Assert.Equal(2, xs.Count(x => x == 0f)); Assert.Equal(2, xs.Count(x => Math.Abs(x - 2.01f) < 1e-6f));   // the far edges untouched

        // at weld 0 nothing inside rounding is touched: the exact-seam plates keep their authored coordinates bit for bit
        var exact = GlbDisconnectedParts.FuseNodes(BuildGlb(Quad("A", 0, 1, 0, 1, 0), Quad("B", 1, 2, 0, 1, 0)), new[] { 0, 1 }, 0.0);
        float[] pe = Read(exact.Bytes).Floats(((JObject)((JObject)Read(exact.Bytes).Primitives(Read(exact.Bytes).Node("A_Fused"))[0])["attributes"]).Value<int>("POSITION"), 3);
        Assert.All(pe, v => Assert.True(v == 0f || v == 1f || v == 2f, "coordinate " + v));
    }

    [Fact]
    public void A_mirrored_instance_keeps_the_facing_it_renders_with()
    {
        // glTF: a node with a negative-determinant transform renders its triangles with the front face reversed. The
        // Teutonic's port half is the starboard meshes under a (0.0254, -0.0254, 0.0254) node; baked to world space with
        // the raw winding it arrived inside-out and the fuse "corrected" it by reversing whole (by luck, per island).
        var a = Quad("A", 0, 1, 0, 1, 0); a.Scale = new double[] { -1, 1, 1 };   // mirrored across X: world x -1..0, raw winding now reads -Z, rendered front is +Z
        var b = Quad("B", 0, 1, 0, 1, 0);                                       // abuts it at x=0, +Z
        var r = GlbDisconnectedParts.FuseNodes(BuildGlb(a, b), new[] { 0, 1 }, 0.0);
        Assert.Equal(1, r.IslandsAfter);
        Assert.Equal(0, r.FacesRewound);   // nothing to correct: both render +Z, and the fused mesh is written that way
        var g = Read(r.Bytes);
        var normals = FaceNormals(g, (JObject)g.Primitives(g.Node("A_Fused"))[0]);
        Assert.Equal(4, normals.Count); Assert.All(normals, n => Assert.True(n[2] > 0, "faces +Z"));
        float[] p = g.Floats(((JObject)((JObject)g.Primitives(g.Node("A_Fused"))[0])["attributes"]).Value<int>("POSITION"), 3);
        Assert.Equal(-1f, Enumerable.Range(0, p.Length / 3).Min(i => p[i * 3]));
    }

    // ---- the mirrored-part check (2026-09-19, the Confederate frigate; option "Check mirrored parts") ----
    // A 1 x 3 strip of quads in the XY plane at z, spanning x0..x1 and y 0..3: its x = x0 column is three edges long, so
    // a strip abutting it shares three seam edges (the check wants at least three before it judges a part). `inward`
    // winds it so the geometric normal points -Z.
    static Part Strip(string name, float x0, float x1, float z, bool inward)
    {
        var pos = new List<float>(); var idx = new List<int>();
        for (int j = 0; j <= 3; j++) { pos.AddRange(new[] { x0, (float)j, z }); pos.AddRange(new[] { x1, (float)j, z }); }
        for (int k = 0; k < 3; k++)
        {
            int v00 = 2 * k, v10 = 2 * k + 1, v11 = 2 * k + 3, v01 = 2 * k + 2;
            idx.AddRange(inward ? new[] { v00, v11, v10, v00, v01, v11 } : new[] { v00, v10, v11, v00, v11, v01 });
        }
        return new Part { Name = name, Positions = pos.ToArray(), Indices = idx.ToArray() };
    }

    // `pairs` plain strips (x 0..1, facing +Z) each abutted at x = 0 by a mirrored strip (scale -1 on X, so world x -1..0).
    // preFlipped[i] true = the file stores that mirrored strip ALREADY facing +Z after the mirror (the frigate's case: the
    // glTF reversal then turns it to -Z); false = stored the standard way (the reversal is what brings it to +Z).
    static Part[] MirrorPairs(params bool[] preFlipped)
    {
        var parts = new List<Part>();
        for (int i = 0; i < preFlipped.Length; i++)
        {
            parts.Add(Strip("P" + i, 0, 1, 10 * i, inward: false));
            var m = Strip("M" + i, 0, 1, 10 * i, inward: preFlipped[i]); m.Scale = new double[] { -1, 1, 1 };
            parts.Add(m);
        }
        return parts.ToArray();
    }

    static int[] AllNodes(int n) => Enumerable.Range(0, n).ToArray();

    static List<double[]> LoneFaces(byte[] fused)
    {
        var g = Read(fused); var prim = (JObject)g.Primitives(g.Node("P0_Fused"))[0];
        float[] p = g.Floats(((JObject)prim["attributes"]).Value<int>("POSITION"), 3);
        uint[] ix = g.Indices(prim.Value<int>("indices"));
        var all = FaceNormals(g, prim); var r = new List<double[]>();
        for (int t = 0; t < ix.Length; t += 3) if (p[ix[t] * 3 + 2] > 39f) r.Add(all[t / 3]);
        Assert.Equal(6, r.Count);   // the lone strip's six triangles
        return r;
    }

    [Fact]
    public void A_file_that_stores_mirrored_parts_pre_flipped_is_fixed_only_with_the_option()
    {
        var parts = MirrorPairs(true, true, true);
        byte[] glb = BuildGlb(parts);
        var off = GlbDisconnectedParts.FuseNodes(glb, AllNodes(parts.Length), 0.0, null, false);
        Assert.DoesNotContain(off.Warnings, w => w.Contains("Check mirrored parts"));
        Assert.DoesNotContain(off.Details, d => d.StartsWith("mirrored parts", StringComparison.Ordinal));
        // (These simple pairs are cleanly orientable, so the consistency stage repairs them even with the option off.
        // The frigate broke because its hull island also held a structure that cannot be oriented, and the fuse then
        // keeps the whole island as it stands. The case the fuse cannot repair alone is reproduced in the lone-strip
        // test below; the real hull is covered by the drill: 94.8 % back-facing off, 0.0 % on.)

        var on = GlbDisconnectedParts.FuseNodes(glb, AllNodes(parts.Length), 0.0, null, true);
        Assert.Contains(on.Details, d => d.StartsWith("mirrored parts", StringComparison.Ordinal) && d.Contains("3 of 3 judged") && d.Contains("undone for 3"));
        var g = Read(on.Bytes);
        var normals = FaceNormals(g, (JObject)g.Primitives(g.Node("P0_Fused"))[0]);
        Assert.Equal(36, normals.Count);                                 // 6 strips x 6 triangles
        Assert.All(normals, n => Assert.True(n[2] > 0, "every face +Z, the mirrored halves included"));
    }

    // the faces of a fused node, as written: how many face -Z (inward for these fixtures, whose plain strips all face +Z)
    static int FacesDown(byte[] fused, string node, Func<float, bool> atZ = null)
    {
        var g = Read(fused); int down = 0;
        foreach (JObject prim in g.Primitives(g.Node(node)))
        {
            float[] p = g.Floats(((JObject)prim["attributes"]).Value<int>("POSITION"), 3);
            uint[] ix = g.Indices(prim.Value<int>("indices"));
            var all = FaceNormals(g, prim);
            for (int t = 0; t < ix.Length; t += 3) if ((atZ == null || atZ(p[ix[t] * 3 + 2])) && all[t / 3][2] < 0) down++;
        }
        return down;
    }

    [Fact]
    public void With_the_option_off_every_group_says_what_is_still_reversed_in_what_it_wrote()
    {
        // RSS Centurion, 2026-11-24: with the box off, 2 of 23 groups warned; the casemate walls' group has no mirrored
        // part welded to a plain one and said nothing, and its walls were see-through in the Vehicle Lab.
        // Group A: three plain strips each abutted by a pre-flipped mirrored one (the evidence). Group B: one mirrored
        // strip on its own, pre-flipped too - it cannot see the answer.
        var parts = MirrorPairs(true, true, true).ToList();
        var lone = Strip("Lone", 0, 1, 40, inward: true); lone.Scale = new double[] { -1, 1, 1 };
        parts.Add(lone);
        byte[] glb = BuildGlb(parts.ToArray());
        List<GlbDisconnectedParts.FuseJob> Jobs(bool check) => new List<GlbDisconnectedParts.FuseJob> {
            new GlbDisconnectedParts.FuseJob { NodeIndices = new[] { 0, 1, 2, 3, 4, 5 }, Name = "Fused_A", CheckMirrored = check },
            new GlbDisconnectedParts.FuseJob { NodeIndices = new[] { 6 }, Name = "Fused_B", CheckMirrored = check } };

        byte[] offBytes = GlbDisconnectedParts.FuseGroups(glb, Jobs(false), 0.0, out var off);
        // A: the box would un-reverse its three mirrored strips - but the consistency pass has already turned them back
        // (each is welded to a plain strip), so nothing of A is see-through and A is not in the status. Read from the file:
        Assert.Equal(0, FacesDown(offBytes, "Fused_A"));
        Assert.Equal(3, off[0].MirroredCheckWouldUndo);
        Assert.Equal(0, off[0].MirroredStillReversedParts); Assert.Equal(0, off[0].MirroredStillReversedFaces);
        Assert.DoesNotContain(off[0].Warnings, w => w.Contains("Check mirrored parts"));
        // B: the lone strip is welded to nothing, no pass turns it, and its six faces are written facing -Z
        Assert.Equal(6, FacesDown(offBytes, "Fused_B"));
        Assert.Equal(1, off[1].MirroredCheckWouldUndo);
        Assert.Equal(1, off[1].MirroredStillReversedParts); Assert.Equal(6, off[1].MirroredStillReversedFaces);
        Assert.Contains(off[1].Warnings, w => w.StartsWith("The groups of this fuse together show", StringComparison.Ordinal) && w.Contains("(3 of 3 judged mirrored parts say so)")
            && w.Contains("6 mirrored face(s) are still reversed in this group's output") && w.Contains("Check mirrored parts"));

        // the box does what was announced: the six faces come out +Z, and then there is nothing left to announce
        byte[] onBytes = GlbDisconnectedParts.FuseGroups(glb, Jobs(true), 0.0, out var on);
        Assert.Equal(0, FacesDown(onBytes, "Fused_A")); Assert.Equal(0, FacesDown(onBytes, "Fused_B"));
        Assert.Contains(on[1].Details, d => d.StartsWith("mirrored parts", StringComparison.Ordinal) && d.Contains("undone for 1 part(s)") && d.Contains("the verdict of the other groups"));
        foreach (var r in on) { Assert.Equal(0, r.MirroredCheckWouldUndo); Assert.Equal(0, r.MirroredStillReversedParts); Assert.Equal(0, r.MirroredStillReversedFaces); }
        Assert.DoesNotContain(on.SelectMany(r => r.Warnings), w => w.Contains("Check mirrored parts"));

        // a file stored the standard way: nothing to announce, in either group
        var std = MirrorPairs(false, false, false).ToList();
        var loneStd = Strip("Lone", 0, 1, 40, inward: false); loneStd.Scale = new double[] { -1, 1, 1 };
        std.Add(loneStd);
        GlbDisconnectedParts.FuseGroups(BuildGlb(std.ToArray()), Jobs(false), 0.0, out var offStd);
        foreach (var r in offStd) { Assert.Equal(0, r.MirroredCheckWouldUndo); Assert.Equal(0, r.MirroredStillReversedFaces); }
        Assert.DoesNotContain(offStd.SelectMany(r => r.Warnings), w => w.Contains("Check mirrored parts"));
    }

    [Fact]
    public void Mirrored_parts_the_winding_passes_turned_back_are_not_announced()
    {
        // Review of the first cut: group B = two mirrored closed boxes stored pre-flipped, no plain neighbour. The gather
        // reverses them, the direction pass sees two inside-out shells and reverses them whole: they are written facing
        // outward, the box would not change a byte - and the first cut announced "2 part(s) inward (see-through)".
        var parts = MirrorPairs(true, true, true).ToList();
        foreach (float oz in new[] { 60f, 80f }) { var b = Box("Box" + oz, 2, 5, 0, oz, inward: true); b.Scale = new double[] { -1, 1, 1 }; parts.Add(b); }
        byte[] glb = BuildGlb(parts.ToArray());
        List<GlbDisconnectedParts.FuseJob> Jobs(bool check) => new List<GlbDisconnectedParts.FuseJob> {
            new GlbDisconnectedParts.FuseJob { NodeIndices = new[] { 0, 1, 2, 3, 4, 5 }, Name = "Fused_A", CheckMirrored = check },
            new GlbDisconnectedParts.FuseJob { NodeIndices = new[] { 6, 7 }, Name = "Fused_B", CheckMirrored = check } };
        byte[] offBytes = GlbDisconnectedParts.FuseGroups(glb, Jobs(false), 0.0, out var off);
        byte[] onBytes = GlbDisconnectedParts.FuseGroups(glb, Jobs(true), 0.0, out _);
        Assert.Equal(offBytes, onBytes);                                                  // the box changes nothing here...
        Assert.Equal(2, off[1].MirroredCheckWouldUndo);                                   // ...though it would un-reverse both boxes
        Assert.Equal(0, off[1].MirroredStillReversedParts); Assert.Equal(0, off[1].MirroredStillReversedFaces);
        Assert.DoesNotContain(off[1].Warnings, w => w.Contains("Check mirrored parts"));  // nothing is see-through: nothing is said
    }

    // STILL REVERSED, AND LEFT OUT AS A HIDDEN TWIN (2026-11-25, the re-land on the master that has the hidden-twin rule):
    // the lone mirrored strip of the test below, with a plain quad lying on it, wound the other way and cut differently
    // (two triangles over the strip's six), and a wall close behind the strip. No camera sees the strip's front and the
    // quad's side is seen, so the strip's six faces are not in the fused shell - and a face that is not written cannot be
    // see-through: nothing is counted and nothing is announced.
    [Fact]
    public void A_mirrored_face_left_out_as_a_hidden_twin_is_not_counted_as_still_reversed()
    {
        GlbDisconnectedParts.Result Fuse(bool cover, bool wall)
        {
            var parts = MirrorPairs(true, true, true).ToList();                                                          // nodes 0..5
            var lone = Strip("Lone", 0, 1, 40, inward: true); lone.Scale = new double[] { -1, 1, 1 }; parts.Add(lone);   // 6: world x -1..0, facing -Z
            parts.Add(cover ? Quad("Cover", -1, 0, 0, 3, 40) : Quad("Cover", 5, 6, 0, 3, 40));                           // 7: +Z, on the strip or beside it
            if (wall) parts.Add(Box("Wall", 12, -6.5f, -3, 27.9f, false));                                               // 8: z 27.9..39.9, not in the group
            return GlbDisconnectedParts.FuseNodes(BuildGlb(parts.ToArray()), AllNodes(8), 0.0, null, false);
        }
        var hidden = Fuse(cover: true, wall: true);
        Assert.Equal(6, hidden.HiddenFacesRemoved); Assert.Equal(0, FacesDown(hidden.Bytes, "P0_Fused"));
        Assert.Equal(0, hidden.MirroredStillReversedFaces); Assert.Equal(0, hidden.MirroredStillReversedParts);
        Assert.DoesNotContain(hidden.Warnings, w => w.Contains("still reversed"));
        // ...the same strip and quad without the wall: both sides show, nothing is left out, and the six faces are announced
        var seen = Fuse(cover: true, wall: false);
        Assert.Equal(0, seen.HiddenFacesRemoved); Assert.Equal(6, FacesDown(seen.Bytes, "P0_Fused"));
        Assert.Equal(6, seen.MirroredStillReversedFaces); Assert.Equal(1, seen.MirroredStillReversedParts);
        Assert.Contains(seen.Warnings, w => w.Contains("6 mirrored face(s) are still reversed"));
        // ...and with the wall but the quad beside the strip there is no twin: the wall alone leaves nothing out
        var noTwin = Fuse(cover: false, wall: true);
        Assert.Equal(0, noTwin.HiddenFacesRemoved); Assert.Equal(6, noTwin.MirroredStillReversedFaces);
    }

    [Fact]
    public void The_count_follows_the_box_for_every_shape_of_evidence()
    {
        // ONE group holding the evidence AND a part without any (the lone strip follows the group's own verdict): the box
        // un-reverses 3 judged + 1 by convention; only the lone strip's six faces are still reversed in the file.
        var seven = MirrorPairs(true, true, true).ToList();
        var lone = Strip("Lone", 0, 1, 40, inward: true); lone.Scale = new double[] { -1, 1, 1 };
        seven.Add(lone);
        var single = GlbDisconnectedParts.FuseNodes(BuildGlb(seven.ToArray()), AllNodes(7), 0.0, null, false);
        Assert.Equal(4, single.MirroredCheckWouldUndo);
        Assert.Equal(6, FacesDown(single.Bytes, "P0_Fused"));
        Assert.Equal(1, single.MirroredStillReversedParts); Assert.Equal(6, single.MirroredStillReversedFaces);

        // a follower with evidence of its own FOR the verdict but too little to act on (one judged pair of the three it
        // needs) plus a lone strip: the box un-reverses both of its mirrored parts
        var parts = MirrorPairs(true, true, true).ToList();                              // nodes 0..5: group A
        parts.Add(Strip("PB", 0, 1, 200, inward: false));                                 // 6
        var mb = Strip("MB", 0, 1, 200, inward: true); mb.Scale = new double[] { -1, 1, 1 }; parts.Add(mb);        // 7
        var lb = Strip("LB", 0, 1, 240, inward: true); lb.Scale = new double[] { -1, 1, 1 }; parts.Add(lb);        // 8
        byte[] glb = BuildGlb(parts.ToArray());
        List<GlbDisconnectedParts.FuseJob> Jobs(bool check) => new List<GlbDisconnectedParts.FuseJob> {
            new GlbDisconnectedParts.FuseJob { NodeIndices = new[] { 0, 1, 2, 3, 4, 5 }, Name = "Fused_A", CheckMirrored = check },
            new GlbDisconnectedParts.FuseJob { NodeIndices = new[] { 6, 7, 8 }, Name = "Fused_B", CheckMirrored = check } };
        byte[] offBytes = GlbDisconnectedParts.FuseGroups(glb, Jobs(false), 0.0, out var off);
        Assert.Equal(2, off[1].MirroredCheckWouldUndo);
        Assert.Equal(6, FacesDown(offBytes, "Fused_B", z => z > 239f));                   // the lone strip, as written
        Assert.Equal(6, FacesDown(offBytes, "Fused_B"));                                  // ...and only it: the pair was turned back
        Assert.Equal(1, off[1].MirroredStillReversedParts); Assert.Equal(6, off[1].MirroredStillReversedFaces);
        GlbDisconnectedParts.FuseGroups(glb, Jobs(true), 0.0, out var on);
        Assert.Contains(on[1].Details, d => d.StartsWith("mirrored parts", StringComparison.Ordinal) && d.Contains("undone for 2 part(s)"));

        // a group that sees the answer itself AND has faces still reversed (the seven nodes above as group A, beside a
        // second group): it says so once, in its own words - the pool does not say it again
        seven.Add(lb);                                                                    // node 7: group B, a lone strip
        GlbDisconnectedParts.FuseGroups(BuildGlb(seven.ToArray()), new List<GlbDisconnectedParts.FuseJob> {
            new GlbDisconnectedParts.FuseJob { NodeIndices = AllNodes(7), Name = "Fused_A" },
            new GlbDisconnectedParts.FuseJob { NodeIndices = new[] { 7 }, Name = "Fused_B" } }, 0.0, out var both);
        Assert.Equal(4, both[0].MirroredCheckWouldUndo); Assert.Equal(6, both[0].MirroredStillReversedFaces);
        Assert.Single(both[0].Warnings, w => w.Contains("Check mirrored parts"));
        Assert.Contains(both[0].Warnings, w => w.Contains("3 of 3 mirrored part(s) that touch plain parts")
            && w.Contains("6 mirrored face(s) are still reversed"));
        Assert.Equal(1, both[1].MirroredCheckWouldUndo); Assert.Equal(6, both[1].MirroredStillReversedFaces);
    }

    [Fact]
    public void A_flat_mirrored_face_does_not_count_as_see_through()
    {
        var parts = MirrorPairs(true, true, true).ToList();
        parts.Add(new Part
        {
            Name = "Flat",
            Scale = new double[] { -1, 1, 1 },
            Positions = new[] { 0f, 0f, 40f, 1f, 0f, 40f, 2f, 0f, 40f },
            Indices = new[] { 0, 1, 2 }
        });
        GlbDisconnectedParts.FuseGroups(BuildGlb(parts.ToArray()), new List<GlbDisconnectedParts.FuseJob>
        {
            new GlbDisconnectedParts.FuseJob { NodeIndices = AllNodes(6), Name = "Fused_A" },
            new GlbDisconnectedParts.FuseJob { NodeIndices = new[] { 6 }, Name = "Fused_B" }
        }, 0.0, out var off);
        Assert.Equal(1, off[1].MirroredCheckWouldUndo);
        Assert.Equal(0, off[1].MirroredStillReversedParts);
        Assert.Equal(0, off[1].MirroredStillReversedFaces);
        Assert.DoesNotContain(off[1].Warnings, w => w.Contains("Check mirrored parts"));
    }

    [Fact]
    public void Retained_two_sided_faces_count_toward_the_mirrored_parts_majority()
    {
        var parts = MirrorPairs(true, true, true).ToList();
        var lone = Strip("Mirrored", 0, 1, 40, inward: true);
        var front = Strip("Front", 0, 1, 60, inward: false);
        var back = Strip("Back", 0, 1, 60, inward: true);
        int vertices = lone.Positions.Length / 3, stripVertices = front.Positions.Length / 3;
        lone.Positions = lone.Positions.Concat(front.Positions).Concat(back.Positions).ToArray();
        lone.Indices = lone.Indices.Concat(front.Indices.Select(i => i + vertices))
            .Concat(back.Indices.Select(i => i + vertices + stripVertices)).ToArray();
        lone.Scale = new double[] { -1, 1, 1 };
        parts.Add(lone);

        GlbDisconnectedParts.FuseGroups(BuildGlb(parts.ToArray()), new List<GlbDisconnectedParts.FuseJob>
        {
            new GlbDisconnectedParts.FuseJob { NodeIndices = AllNodes(6), Name = "Fused_A" },
            new GlbDisconnectedParts.FuseJob { NodeIndices = new[] { 6 }, Name = "Fused_B" }
        }, 0.0, out var off);
        Assert.Equal(18, off[1].OutputTriangles);
        Assert.Equal(1, off[1].MirroredCheckWouldUndo);
        Assert.Equal(6, off[1].MirroredStillReversedFaces);
        Assert.Equal(0, off[1].MirroredStillReversedParts);
    }

    [Fact]
    public void A_hidden_twin_left_out_of_the_output_does_not_count_as_reversed()
    {
        var parts = MirrorPairs(true, true, true).ToList();
        var underside = Level("Mirrored underside", 0, 1, 40, 41, 10, down: true);
        underside.Scale = new double[] { -1, 1, 1 };
        parts.Add(underside);
        // The larger cover shares no vertices with the mirrored face. It can hide it without creating an
        // exact paired triangle or supplying seam evidence about the mirrored part.
        parts.Add(Level("Deck", -2, 1, 39, 42, 10, down: false));

        GlbDisconnectedParts.FuseGroups(BuildGlb(parts.ToArray()), new List<GlbDisconnectedParts.FuseJob>
        {
            new GlbDisconnectedParts.FuseJob { NodeIndices = AllNodes(6), Name = "Fused_A" },
            new GlbDisconnectedParts.FuseJob { NodeIndices = new[] { 6, 7 }, Name = "Fused_B" }
        }, 0.0, out var off);
        Assert.Equal(2, off[1].HiddenFacesRemoved);
        Assert.Equal(2, off[1].OutputTriangles);
        Assert.Equal(1, off[1].MirroredCheckWouldUndo);
        Assert.Equal(0, off[1].MirroredStillReversedFaces);
        Assert.Equal(0, off[1].MirroredStillReversedParts);
        Assert.DoesNotContain(off[1].Warnings, w => w.Contains("Check mirrored parts"));
    }

    [Fact]
    public void A_group_with_evidence_of_its_own_against_the_verdict_is_not_named()
    {
        // The box leaves such a group alone (the Romanic's group H), so the announcement must too. Group A: nine pre-flipped
        // pairs. Group B: one pair stored the standard way - judged, and it says the glTF reversal is right. Group C: a lone
        // pre-flipped strip. Pooled: 9 of 10 say pre-flipped - exactly the nine in ten the verdict needs, which C proves
        // stood; B has contrary evidence of its own.
        var parts = MirrorPairs(true, true, true, true, true, true, true, true, true).ToList();   // nodes 0..17
        parts.Add(Strip("PB", 0, 1, 200, inward: false));
        var mb = Strip("MB", 0, 1, 200, inward: false); mb.Scale = new double[] { -1, 1, 1 };
        parts.Add(mb);
        var lc = Strip("LC", 0, 1, 240, inward: true); lc.Scale = new double[] { -1, 1, 1 };
        parts.Add(lc);
        byte[] glb = BuildGlb(parts.ToArray());
        List<GlbDisconnectedParts.FuseJob> Jobs(bool check) => new List<GlbDisconnectedParts.FuseJob> {
            new GlbDisconnectedParts.FuseJob { NodeIndices = Enumerable.Range(0, 18).ToArray(), Name = "Fused_A", CheckMirrored = check },
            new GlbDisconnectedParts.FuseJob { NodeIndices = new[] { 18, 19 }, Name = "Fused_B", CheckMirrored = check },
            new GlbDisconnectedParts.FuseJob { NodeIndices = new[] { 20 }, Name = "Fused_C", CheckMirrored = check } };
        GlbDisconnectedParts.FuseGroups(glb, Jobs(false), 0.0, out var off);
        Assert.Equal(9, off[0].MirroredCheckWouldUndo);
        Assert.DoesNotContain(off[0].Warnings, w => w.Contains("Check mirrored parts"));
        Assert.Equal(0, off[1].MirroredCheckWouldUndo); Assert.Equal(0, off[1].MirroredStillReversedFaces);
        Assert.DoesNotContain(off[1].Warnings, w => w.Contains("Check mirrored parts"));
        Assert.Equal(1, off[2].MirroredCheckWouldUndo); Assert.Equal(6, off[2].MirroredStillReversedFaces);

        // and the box does leave B alone
        GlbDisconnectedParts.FuseGroups(glb, Jobs(true), 0.0, out var on);
        Assert.Contains(on[1].Details, d => d.Contains("nothing changed"));
        Assert.Contains(on[2].Details, d => d.StartsWith("mirrored parts", StringComparison.Ordinal) && d.Contains("undone for 1 part(s)"));
    }

    [Fact]
    public void A_file_stored_the_standard_way_is_left_exactly_as_before()
    {
        // The Teutonic's case: the glTF reversal is RIGHT. The check must confirm it and change nothing, byte for byte.
        var parts = MirrorPairs(false, false, false);
        byte[] glb = BuildGlb(parts);
        var off = GlbDisconnectedParts.FuseNodes(glb, AllNodes(parts.Length), 0.0, null, false);
        var on = GlbDisconnectedParts.FuseNodes(glb, AllNodes(parts.Length), 0.0, null, true);
        Assert.Equal(off.Bytes, on.Bytes);
        Assert.Contains(on.Details, d => d.StartsWith("mirrored parts", StringComparison.Ordinal) && d.Contains("confirm the glTF reversal"));
        Assert.DoesNotContain(off.Warnings, w => w.Contains("Check mirrored parts"));
    }

    // ---- the parts' own normals (2026-12-07, a T-28 whose 72 parts all sit under one mirrored node) ----
    // A mirrored strip (scale -1 on X, so world x -1..0) of `quads` quads along Y, each on its own four vertices so every
    // quad's normals can be set alone. storedUp true = the file stores it ALREADY facing +Z after the mirror (wound -Z in
    // its own space: a reader's reversal turns it to -Z); false = the standard way (the reversal is what brings it to
    // +Z). The first `normalsWithStored` quads carry normals that point the way the STORED faces do in the world, the
    // rest the other way: a pre-flipped part is (true, all of them), a standard part (false, 0).
    static Part NormalStrip(string name, float z, int quads, bool storedUp, int normalsWithStored)
    {
        var pos = new List<float>(); var nrm = new List<float>(); var idx = new List<int>();
        for (int k = 0; k < quads; k++)
        {
            int b = k * 4;
            pos.AddRange(new[] { 0f, k, z, 1f, k, z, 1f, k + 1f, z, 0f, k + 1f, z });
            idx.AddRange(storedUp ? new[] { b, b + 2, b + 1, b, b + 3, b + 2 } : new[] { b, b + 1, b + 2, b, b + 2, b + 3 });
            float nz = (storedUp ? 1f : -1f) * (k < normalsWithStored ? 1f : -1f);   // a mirror across X leaves a Z normal as it is
            for (int v = 0; v < 4; v++) nrm.AddRange(new[] { 0f, 0f, nz });
        }
        return new Part { Name = name, Positions = pos.ToArray(), Indices = idx.ToArray(), Normals = nrm.ToArray(), Scale = new double[] { -1, 1, 1 } };
    }

    // A part the fuse left on its own node, read the way a glTF reader shows it: the node's scale applied, and the
    // winding reversed when that scale mirrors. Returns how many of its triangles face +Z and how many -Z.
    // the stored index order of a primitive (0, 1, 2, ... where it has none), ushort or uint
    static int[] StoredOrder(Glb g, JObject prim)
    {
        if (prim["indices"] == null) return Enumerable.Range(0, g.Root["accessors"][((JObject)prim["attributes"]).Value<int>("POSITION")].Value<int>("count")).ToArray();
        var a = (JObject)g.Root["accessors"][prim.Value<int>("indices")]; var v = (JObject)g.Root["bufferViews"][a.Value<int>("bufferView")];
        int off = (v.Value<int?>("byteOffset") ?? 0) + (a.Value<int?>("byteOffset") ?? 0); bool wide = a.Value<int>("componentType") == 5125;
        return Enumerable.Range(0, a.Value<int>("count")).Select(i => wide ? (int)BitConverter.ToUInt32(g.Bin, off + i * 4) : BitConverter.ToUInt16(g.Bin, off + i * 2)).ToArray();
    }

    // one loose part's data as the file holds it: positions, normals and index order of its first primitive
    static (float[] positions, float[] normals, int[] order) LooseData(byte[] glb, string nodeName)
    {
        var g = Read(glb); var prim = (JObject)g.Primitives(g.Node(nodeName))[0]; var attrs = (JObject)prim["attributes"];
        return (g.Floats(attrs.Value<int>("POSITION"), 3), attrs["NORMAL"] == null ? null : g.Floats(attrs.Value<int>("NORMAL"), 3), StoredOrder(g, prim));
    }

    static (int up, int down) LooseFacing(byte[] glb, string nodeName)
    {
        var g = Read(glb); JObject node = g.Node(nodeName); int up = 0, down = 0;
        double sx = 1, sy = 1, sz = 1;
        if (node["scale"] is JArray sc) { sx = (double)sc[0]; sy = (double)sc[1]; sz = (double)sc[2]; }
        bool mirrored = sx * sy * sz < 0;
        foreach (JObject prim in g.Primitives(node))
        {
            float[] p = g.Floats(((JObject)prim["attributes"]).Value<int>("POSITION"), 3);
            int[] ix = StoredOrder(g, prim);
            for (int t = 0; t < ix.Length; t += 3)
            {
                double ax = p[ix[t] * 3] * sx, ay = p[ix[t] * 3 + 1] * sy;
                double bx = p[ix[t + 1] * 3] * sx - ax, by = p[ix[t + 1] * 3 + 1] * sy - ay;
                double cx = p[ix[t + 2] * 3] * sx - ax, cy = p[ix[t + 2] * 3 + 1] * sy - ay;
                double nz = (bx * cy - by * cx) * (mirrored ? -1 : 1);
                if (nz > 0) up++; else if (nz < 0) down++;
            }
        }
        return (up, down);
    }

    static int MeshOf(byte[] glb, string nodeName) => Read(glb).Node(nodeName).Value<int>("mesh");

    [Fact]
    public void A_file_whose_every_part_is_mirrored_asks_each_part_its_own_normals()
    {
        // The T-28: no plain part anywhere, so no seam can judge. Its parts answer for themselves - 64 stored facing
        // outward (normals with the stored faces), 8 the standard way - and 37 of them are in no fuse group at all.
        var c0 = Strip("C0", 0, 1, 30, inward: true); c0.Scale = new double[] { -1, 1, 1 };   // pre-flipped, but it carries no normals
        var l2 = Strip("L2", 0, 1, 60, inward: true); l2.Scale = new double[] { -1, 1, 1 };
        byte[] glb = BuildGlb(
            NormalStrip("A0", 0, 3, storedUp: true, normalsWithStored: 3),     // 0  group A: stored facing outward
            NormalStrip("A1", 10, 3, storedUp: false, normalsWithStored: 0),   // 1  group A: the standard way
            NormalStrip("B0", 20, 3, storedUp: true, normalsWithStored: 3),    // 2  group B
            c0,                                                                 // 3  group C
            NormalStrip("L0", 40, 3, storedUp: true, normalsWithStored: 3),    // 4  in no group: stored facing outward
            NormalStrip("L1", 50, 3, storedUp: false, normalsWithStored: 0),   // 5  in no group: the standard way
            l2,                                                                 // 6  in no group, no normals
            NormalStrip("L3", 70, 10, storedUp: true, normalsWithStored: 8));  // 7  in no group: eight quads in ten is no answer
        List<GlbDisconnectedParts.FuseJob> Jobs(bool check) => new List<GlbDisconnectedParts.FuseJob> {
            new GlbDisconnectedParts.FuseJob { NodeIndices = new[] { 0, 1 }, Name = "Fused_A", CheckMirrored = check },
            new GlbDisconnectedParts.FuseJob { NodeIndices = new[] { 2 }, Name = "Fused_B", CheckMirrored = check },
            new GlbDisconnectedParts.FuseJob { NodeIndices = new[] { 3 }, Name = "Fused_C", CheckMirrored = check } };

        // the box off: every pre-flipped strip is written reversed, the groups whose parts can answer say so, nothing loose is touched
        byte[] offBytes = GlbDisconnectedParts.FuseGroups(glb, Jobs(false), 0.0, out var off);
        Assert.Equal(6, FacesDown(offBytes, "Fused_A")); Assert.Equal(6, FacesDown(offBytes, "Fused_A", z => z < 5f));
        Assert.Equal(6, FacesDown(offBytes, "Fused_B")); Assert.Equal(6, FacesDown(offBytes, "Fused_C"));
        Assert.Equal(1, off[0].MirroredCheckWouldUndo); Assert.Equal(1, off[0].MirroredStillReversedParts); Assert.Equal(6, off[0].MirroredStillReversedFaces);
        Assert.Equal(1, off[1].MirroredCheckWouldUndo); Assert.Equal(6, off[1].MirroredStillReversedFaces);
        Assert.Equal(0, off[2].MirroredCheckWouldUndo); Assert.Equal(0, off[2].MirroredStillReversedFaces);
        foreach (int gi in new[] { 0, 1 })
            Assert.Single(off[gi].Warnings, w => w.StartsWith("1 mirrored part(s) carry normals that point the way their stored faces do", StringComparison.Ordinal)
                && w.Contains("6 mirrored face(s) are still reversed") && w.Contains("Check mirrored parts"));
        // the last group cannot answer for its own part (no normals), and carries the warning of the FILE: the loose part the box would turn
        Assert.Single(off[2].Warnings, w => w.Contains("Check mirrored parts"));
        Assert.Single(off[2].Warnings, w => w.StartsWith("1 mirrored part(s) outside every group carry normals", StringComparison.Ordinal) && w.Contains("their 6 face(s)") && w.Contains("(L0)"));
        Assert.DoesNotContain(off.SelectMany(r => r.Details), d => d.StartsWith("mirrored parts", StringComparison.Ordinal));
        foreach (string name in new[] { "L0", "L1", "L2" }) Assert.Equal(LooseData(glb, name).order, LooseData(offBytes, name).order);
        Assert.Equal((0, 6), LooseFacing(offBytes, "L0"));   // what a reader makes of the pre-flipped loose part: its back

        // the box on
        byte[] onBytes = GlbDisconnectedParts.FuseGroups(glb, Jobs(true), 0.0, out var on);
        Assert.Equal(0, FacesDown(onBytes, "Fused_A")); Assert.Equal(0, FacesDown(onBytes, "Fused_B"));
        Assert.Equal(6, FacesDown(onBytes, "Fused_C"));   // no normals: no answer, the glTF rule stays
        Assert.Contains(on[0].Details, d => d.StartsWith("mirrored parts checked", StringComparison.Ordinal) && d.Contains("no plain part to compare a mirrored part with, so each of this group's 2 answered by its own normals")
            && d.Contains("own normals: 1 part(s)") && d.Contains("undone (A0); 1 keep it"));
        Assert.Contains(on[1].Details, d => d.Contains("own normals: 1 part(s)") && d.Contains("undone (B0); 0 keep it"));
        Assert.Contains(on[2].Details, d => d.StartsWith("mirrored parts checked", StringComparison.Ordinal) && d.Contains("own normals: 0 part(s)") && d.EndsWith("undone; 1 keep it", StringComparison.Ordinal));
        foreach (var r in on) { Assert.Equal(0, r.MirroredCheckWouldUndo); Assert.Equal(0, r.MirroredStillReversedFaces); }
        Assert.DoesNotContain(on.SelectMany(r => r.Warnings), w => w.Contains("Check mirrored parts"));
        // the loose parts: the one that says "stored facing outward" reads that way now, on a mesh of its own; the others are as they were
        Assert.Equal((6, 0), LooseFacing(onBytes, "L0"));
        Assert.Equal((6, 0), LooseFacing(onBytes, "L1"));
        Assert.Equal((0, 6), LooseFacing(onBytes, "L2"));
        Assert.Equal((0, 20), LooseFacing(onBytes, "L3"));
        foreach (string name in new[] { "L1", "L2", "L3" }) Assert.Equal(LooseData(glb, name).order, LooseData(onBytes, name).order);
        var before = LooseData(glb, "L0"); var after = LooseData(onBytes, "L0");
        Assert.Equal(Enumerable.Range(0, before.order.Length).Select(i => before.order[i % 3 == 0 ? i : i % 3 == 1 ? i + 1 : i - 1]), after.order);   // every triangle a, c, b
        Assert.Equal(before.positions, after.positions); Assert.Equal(before.normals, after.normals);                                               // vertices and normals untouched
        Assert.Equal(-1.0, (double)Read(onBytes).Node("L0")["scale"][0]);                                                                          // and the node still mirrors
        Assert.Single(on.SelectMany(r => r.Details), d => d.StartsWith("mirrored parts outside every group: 1 of 4", StringComparison.Ordinal) && d.Contains("6 face(s)") && d.Contains("(L0)"));
        Assert.Contains(on[2].Details, d => d.StartsWith("mirrored parts outside every group", StringComparison.Ordinal));   // of the file: said on the last group
    }

    [Fact]
    public void A_group_fused_alone_asks_the_normals_too_and_nine_faces_in_ten_must_agree()
    {
        byte[] lone = BuildGlb(NormalStrip("N", 0, 3, storedUp: true, normalsWithStored: 3));
        var off = GlbDisconnectedParts.FuseNodes(lone, new[] { 0 }, 0.0, null, false);
        Assert.Equal(6, FacesDown(off.Bytes, "N_Fused"));
        Assert.Equal(1, off.MirroredCheckWouldUndo); Assert.Equal(1, off.MirroredStillReversedParts); Assert.Equal(6, off.MirroredStillReversedFaces);
        Assert.Single(off.Warnings, w => w.Contains("carry normals that point the way their stored faces do") && w.Contains("Check mirrored parts"));
        var on = GlbDisconnectedParts.FuseNodes(lone, new[] { 0 }, 0.0, null, true);
        Assert.Equal(0, FacesDown(on.Bytes, "N_Fused"));
        Assert.Contains(on.Details, d => d.Contains("own normals: 1 part(s)"));
        Assert.Equal(0, on.MirroredCheckWouldUndo); Assert.DoesNotContain(on.Warnings, w => w.Contains("Check mirrored parts"));

        // ten quads: nine of them with the stored faces is an answer, eight is not (and then nothing is said or changed)
        var nine = GlbDisconnectedParts.FuseNodes(BuildGlb(NormalStrip("N", 0, 10, storedUp: true, normalsWithStored: 9)), new[] { 0 }, 0.0, null, true);
        Assert.Equal(0, FacesDown(nine.Bytes, "N_Fused"));
        byte[] eightGlb = BuildGlb(NormalStrip("N", 0, 10, storedUp: true, normalsWithStored: 8));
        var eight = GlbDisconnectedParts.FuseNodes(eightGlb, new[] { 0 }, 0.0, null, true);
        Assert.Equal(20, FacesDown(eight.Bytes, "N_Fused"));
        Assert.Contains(eight.Details, d => d.StartsWith("mirrored parts checked", StringComparison.Ordinal) && d.Contains("own normals: 0 part(s)") && d.Contains("1 keep it"));
        var eightOff = GlbDisconnectedParts.FuseNodes(eightGlb, new[] { 0 }, 0.0, null, false);
        Assert.Equal(0, eightOff.MirroredCheckWouldUndo); Assert.DoesNotContain(eightOff.Warnings, w => w.Contains("Check mirrored parts"));

        // a standard part says "the reversal is right" and is written exactly as with the box off
        byte[] std = BuildGlb(NormalStrip("N", 0, 3, storedUp: false, normalsWithStored: 0));
        var stdOff = GlbDisconnectedParts.FuseNodes(std, new[] { 0 }, 0.0, null, false); var stdOn = GlbDisconnectedParts.FuseNodes(std, new[] { 0 }, 0.0, null, true);
        Assert.Equal(0, FacesDown(stdOn.Bytes, "N_Fused")); Assert.Equal(stdOff.Bytes, stdOn.Bytes);
        Assert.Equal(0, stdOff.MirroredCheckWouldUndo); Assert.DoesNotContain(stdOff.Warnings, w => w.Contains("Check mirrored parts"));
    }

    [Fact]
    public void A_file_with_a_plain_part_is_not_asked_its_normals()
    {
        // A ship: three mirrored strips welded to plain ones say "the glTF reversal is right". A part whose normals say
        // otherwise keeps the reversal, in a group and loose, and the file is written as it always was.
        var parts = MirrorPairs(false, false, false).ToList();                                      // nodes 0..5
        parts.Add(NormalStrip("N", 40, 3, storedUp: true, normalsWithStored: 3));                   // 6: in the group
        parts.Add(NormalStrip("L", 50, 3, storedUp: true, normalsWithStored: 3));                   // 7: loose
        byte[] glb = BuildGlb(parts.ToArray());
        List<GlbDisconnectedParts.FuseJob> Jobs(bool check) => new List<GlbDisconnectedParts.FuseJob> {
            new GlbDisconnectedParts.FuseJob { NodeIndices = AllNodes(7), Name = "Fused_A", CheckMirrored = check } };
        byte[] offBytes = GlbDisconnectedParts.FuseGroups(glb, Jobs(false), 0.0, out var off);
        byte[] onBytes = GlbDisconnectedParts.FuseGroups(glb, Jobs(true), 0.0, out var on);
        Assert.Equal(offBytes, onBytes);
        Assert.Equal(6, FacesDown(onBytes, "Fused_A", z => z > 39f));
        Assert.Equal(LooseData(glb, "L").order, LooseData(onBytes, "L").order); Assert.Equal((0, 6), LooseFacing(onBytes, "L"));
        Assert.DoesNotContain(on[0].Details, d => d.Contains("own normals") || d.StartsWith("mirrored parts outside", StringComparison.Ordinal));
        Assert.Contains(on[0].Details, d => d.StartsWith("mirrored parts checked", StringComparison.Ordinal) && d.Contains("confirm the glTF reversal"));
        Assert.DoesNotContain(off[0].Warnings, w => w.Contains("Check mirrored parts"));
        var alone = GlbDisconnectedParts.FuseNodes(glb, AllNodes(7), 0.0, null, true);                // the same seven as a single-group fuse
        Assert.Equal(6, FacesDown(alone.Bytes, "P0_Fused", z => z > 39f));
        Assert.DoesNotContain(alone.Details, d => d.Contains("own normals"));

        // ONE plain part is enough, wherever it is and though no seam judges anything: a plain quad far from two mirrored
        // strips that both say "stored facing outward", one in the group and one loose. As it was: nothing changes.
        byte[] one = BuildGlb(NormalStrip("N", 0, 3, storedUp: true, normalsWithStored: 3), NormalStrip("L", 10, 3, storedUp: true, normalsWithStored: 3),
            Quad("Far", 500, 501, 0, 1, 0));
        List<GlbDisconnectedParts.FuseJob> One(bool check) => new List<GlbDisconnectedParts.FuseJob> {
            new GlbDisconnectedParts.FuseJob { NodeIndices = new[] { 0 }, Name = "Fused_A", CheckMirrored = check } };
        byte[] oneOff = GlbDisconnectedParts.FuseGroups(one, One(false), 0.0, out var oneOffResults);
        byte[] oneOn = GlbDisconnectedParts.FuseGroups(one, One(true), 0.0, out var oneOnResults);
        Assert.Equal(oneOff, oneOn);
        Assert.Equal(6, FacesDown(oneOn, "Fused_A")); Assert.Equal((0, 6), LooseFacing(oneOn, "L"));
        Assert.Contains(oneOnResults[0].Details, d => d.StartsWith("mirrored parts checked", StringComparison.Ordinal) && d.Contains("0 of 1 mirrored part(s) judged") && d.Contains("nothing changed"));
        Assert.Equal(0, oneOffResults[0].MirroredCheckWouldUndo); Assert.DoesNotContain(oneOffResults[0].Warnings, w => w.Contains("Check mirrored parts"));
        // ...and with the plain quad mirrored too the same file IS asked (the quad carries no normals: it has no answer)
        var far = Quad("Far", 500, 501, 0, 1, 0); far.Scale = new double[] { -1, 1, 1 };
        byte[] none = BuildGlb(NormalStrip("N", 0, 3, storedUp: true, normalsWithStored: 3), NormalStrip("L", 10, 3, storedUp: true, normalsWithStored: 3), far);
        byte[] noneOn = GlbDisconnectedParts.FuseGroups(none, One(true), 0.0, out _);
        Assert.Equal(0, FacesDown(noneOn, "Fused_A")); Assert.Equal((6, 0), LooseFacing(noneOn, "L"));
    }

    [Fact]
    public void A_loose_mirrored_part_is_turned_on_a_copy_of_its_mesh()
    {
        // the mesh of "L" is drawn by a second mirrored node as well; "S" stores its triangles without indices; and the
        // whole model hangs under ONE mirrored node, as the T-28 does (the parts carry no scale of their own)
        var soup = new Part { Name = "S",
            Positions = new[] { 0f, 0, 80, 1f, 1, 80, 1f, 0, 80,   0f, 0, 80, 0f, 1, 80, 1f, 1, 80 },   // wound -Z in its own space: stored facing +Z after the mirror
            Normals = Enumerable.Range(0, 6).SelectMany(_ => new[] { 0f, 0f, 1f }).ToArray() };
        var g = Read(BuildGlb(
            NormalStrip("G", 0, 3, storedUp: true, normalsWithStored: 3),     // 0: the one fuse group
            NormalStrip("L", 40, 3, storedUp: true, normalsWithStored: 3),    // 1
            Quad("L_again", 0, 1, 0, 1, 0),                                   // 2: re-pointed at L's mesh below
            soup));                                                           // 3
        var nodes = (JArray)g.Root["nodes"];
        foreach (JObject n in nodes) n.Remove("scale");
        nodes[2]["mesh"] = 1; nodes[2]["translation"] = new JArray(0, 100, 0);
        ((JObject)g.Root["meshes"][3]["primitives"][0]).Remove("indices");
        nodes.Add(new JObject { ["name"] = "MirrorRoot", ["scale"] = new JArray(-1, 1, 1), ["children"] = new JArray(0, 1, 2, 3) });
        g.Root["scenes"][0]["nodes"] = new JArray(4);
        byte[] glb = WriteGlb(g.Root, g.Bin);

        byte[] fused = GlbDisconnectedParts.FuseGroups(glb, new List<GlbDisconnectedParts.FuseJob> {
            new GlbDisconnectedParts.FuseJob { NodeIndices = new[] { 0 }, Name = "Fused_G", CheckMirrored = true } }, 0.0, out var results);
        Assert.Equal(0, FacesDown(fused, "Fused_G"));
        // each loose part: every triangle a, c, b - under the mirrored root a reader turns that back to the stored facing
        foreach (string name in new[] { "L", "L_again", "S" })
        {
            var before = LooseData(glb, name); var after = LooseData(fused, name);
            Assert.Equal(Enumerable.Range(0, before.order.Length).Select(i => before.order[i % 3 == 0 ? i : i % 3 == 1 ? i + 1 : i - 1]), after.order);
            Assert.Equal(before.positions, after.positions); Assert.Equal(before.normals, after.normals);
        }
        Assert.Equal(MeshOf(fused, "L"), MeshOf(fused, "L_again"));                    // one copy for both instances
        Assert.Contains(results[0].Details, d => d.StartsWith("mirrored parts outside every group: 3 of 3", StringComparison.Ordinal) && d.Contains("their 14 face(s)"));   // six for each node of the shared mesh, and the soup's two
        // the box off: the same file is left alone and its group says what is still reversed
        byte[] off = GlbDisconnectedParts.FuseGroups(glb, new List<GlbDisconnectedParts.FuseJob> {
            new GlbDisconnectedParts.FuseJob { NodeIndices = new[] { 0 }, Name = "Fused_G" } }, 0.0, out var offResults);
        foreach (string name in new[] { "L", "L_again", "S" }) Assert.Equal(LooseData(glb, name).order, LooseData(off, name).order);
        Assert.Equal(6, FacesDown(off, "Fused_G")); Assert.Equal(6, offResults[0].MirroredStillReversedFaces);
    }

    [Fact]
    public void Mixed_evidence_changes_nothing()
    {
        // The Romanic's group H judged 1 pre-flipped against 2 standard, and acting on the one made the group worse
        // (2,667 -> 2,955 back-facing cells). One pre-flipped of three is no convention: output identical, no warning.
        var parts = MirrorPairs(true, false, false);
        byte[] glb = BuildGlb(parts);
        var off = GlbDisconnectedParts.FuseNodes(glb, AllNodes(parts.Length), 0.0, null, false);
        var on = GlbDisconnectedParts.FuseNodes(glb, AllNodes(parts.Length), 0.0, null, true);
        Assert.Equal(off.Bytes, on.Bytes);
        Assert.Contains(on.Details, d => d.Contains("not enough agreement to act on"));
        Assert.DoesNotContain(off.Warnings, w => w.Contains("Check mirrored parts"));
    }

    [Fact]
    public void Mirrored_lap_strips_lying_on_their_plates_are_not_mistaken_for_inside_out()
    {
        // Review of PR #67 (76de8e3): a lap strip lies ON its plate, stitched along one edge and facing the same way. Both
        // faces then walk the shared edge the SAME way, legitimately — the consistency pass's lap rule knows this (the
        // Teutonic's Object_8, 671 strips). The first mirrored-part check counted it as a conflict, gave the group a
        // unanimous "already facing outward" verdict, and flipped all 18 lap faces inward.
        var parts = new List<Part>();
        for (int i = 0; i < 3; i++)
        {
            parts.Add(Strip("P" + i, 0, 1, 10 * i, inward: false));                      // the plate, x 0..1, +Z
            var lap = Strip("L" + i, -0.5f, 0, 10 * i, inward: false);                   // local x -0.5..0 -> world 0..0.5: ON the plate
            lap.Scale = new double[] { -1, 1, 1 };                                        // mirrored, stored the standard way: +Z after the glTF reversal
            parts.Add(lap);
        }
        byte[] glb = BuildGlb(parts.ToArray());
        var off = GlbDisconnectedParts.FuseNodes(glb, AllNodes(parts.Count), 0.0, null, false);
        var goff = Read(off.Bytes);
        Assert.All(FaceNormals(goff, (JObject)goff.Primitives(goff.Node("P0_Fused"))[0]), n => Assert.True(n[2] > 0, "off: every face +Z (premise)"));
        var on = GlbDisconnectedParts.FuseNodes(glb, AllNodes(parts.Count), 0.0, null, true);
        Assert.Equal(off.Bytes, on.Bytes);                                               // nothing to change, nothing changed
        Assert.DoesNotContain(on.Details, d => d.Contains("already stores them facing outward"));
        Assert.DoesNotContain(off.Warnings, w => w.Contains("Check mirrored parts"));
    }

    [Fact]
    public void A_mirrored_part_with_no_plain_neighbour_follows_the_files_convention()
    {
        // The frigate's Object_961: no plain neighbour to judge it by, and it kept the reversal, carrying 2,443 of the
        // 2,462 back-facing cells left on the hull. Three judged parts agreeing make the convention; it follows.
        var parts = MirrorPairs(true, true, true).ToList();
        var lone = Strip("Lone", 0, 1, 40, inward: true); lone.Scale = new double[] { -1, 1, 1 };   // pre-flipped, touches nothing
        parts.Add(lone);
        byte[] glb = BuildGlb(parts.ToArray());
        // off: a flat strip on its own gives the direction stage nothing to judge, so it keeps the glTF reversal: -Z,
        // see-through from above. This is the bug, reproduced where the fuse cannot repair it by itself.
        var off = GlbDisconnectedParts.FuseNodes(glb, AllNodes(parts.Count), 0.0, null, false);
        Assert.All(LoneFaces(off.Bytes), n => Assert.True(n[2] < 0, "off: the lone strip is inside-out"));
        var on = GlbDisconnectedParts.FuseNodes(glb, AllNodes(parts.Count), 0.0, null, true);
        Assert.Contains(on.Details, d => d.Contains("undone for 4") && d.Contains("1 of them had no plain neighbour"));
        Assert.All(LoneFaces(on.Bytes), n => Assert.True(n[2] > 0, "on: the lone strip faces +Z"));
        var g = Read(on.Bytes);
        Assert.All(FaceNormals(g, (JObject)g.Primitives(g.Node("P0_Fused"))[0]), n => Assert.True(n[2] > 0, "and every other face too"));
    }

    // ---- level sheets: a deck faces up (2026-09-20, the Confederate frigate's gun deck) ----
    // A horizontal quad at height y spanning x0..x1 by z0..z1; `down` winds it so the normal points -Y.
    static Part Level(string name, float x0, float x1, float z0, float z1, float y, bool down)
    {
        var p = new Part { Name = name, Positions = new[] { x0, y, z0,  x1, y, z0,  x1, y, z1,  x0, y, z1 } };
        p.Indices = down ? new[] { 0, 1, 2,  0, 2, 3 } : new[] { 0, 2, 1,  0, 3, 2 };
        return p;
    }

    // A rig whose SAILS own the model's height and area, which is what puts the belly line above the decks: the fuse
    // takes the belly a quarter of the way up the model, here about +6, while the deck sits at +0.5 — the frigate's
    // case exactly (belly 2.59, deck islands at 0.61, 2.06 and 2.53).
    static Part[] ShipWithSails(Part deck) => new[]
    {
        deck,
        Level("Bottom", 0, 20, 0, 6, -5f, down: true),        // bottom plating, honestly facing down, at the hull's floor
        Quad("Sail", 0, 20, 5, 40, 0),                        // a tall sail: most of the model's height and area
    };

    static List<double[]> FusedNormals(GlbDisconnectedParts.Result r, string node)
    {
        var g = Read(r.Bytes);
        return FaceNormals(g, (JObject)g.Primitives(g.Node(node))[0]);
    }

    [Fact]
    public void A_deck_below_the_belly_line_is_left_facing_up()
    {
        // The gun deck: level, facing up, and BELOW the belly line, so the radial score reads it as pointing inward
        // (-0.67 on the frigate) and the fuse reversed it whole — 88 % of the deck see-through from above, 94 % for
        // the group. A level sheet is not asked the radial question: above the hull's floor it is a deck, facing up.
        var deck = Level("Deck", 2, 18, 1, 5, 0.5f, down: false);
        var r = GlbDisconnectedParts.FuseNodes(BuildGlb(ShipWithSails(deck)), new[] { 0 }, 0.0);
        Assert.Contains(r.Details, d => d.StartsWith("frame:", StringComparison.Ordinal));
        Assert.All(FusedNormals(r, "Deck_Fused"), n => Assert.True(n[1] > 0, "the deck still faces up"));
        Assert.Equal(0, r.FacesRewound);
    }

    // A deck with a RAISED EDGE: a floor at y with a rim of height `rim` all round, every face wound toward the tray's
    // own centre - the floor up, the rim inward - which is how a deck with bulwarks, a hatch coaming or a boat's
    // interior is seen from above. Oriented by construction (each quad turned to face the centre), so the fixture
    // cannot be hand-wound wrong.
    static Part Tray(string name, float x0, float x1, float z0, float z1, float y, float rim)
    {
        var P = new List<float>(); void V(float x, float yy, float z) { P.Add(x); P.Add(yy); P.Add(z); }
        V(x0, y, z0); V(x1, y, z0); V(x1, y, z1); V(x0, y, z1);                       // 0..3 floor
        V(x0, y + rim, z0); V(x1, y + rim, z0); V(x1, y + rim, z1); V(x0, y + rim, z1); // 4..7 rim top
        double cx = (x0 + x1) / 2.0, cy = y + rim / 2.0, cz = (z0 + z1) / 2.0;
        var I = new List<int>();
        void Q(int a, int b, int c, int d)
        {
            double ax = P[3*a], ay = P[3*a+1], az = P[3*a+2];
            double ux = P[3*b]-ax, uy = P[3*b+1]-ay, uz = P[3*b+2]-az, vx = P[3*c]-ax, vy = P[3*c+1]-ay, vz = P[3*c+2]-az;
            double nx = uy*vz - uz*vy, ny = uz*vx - ux*vz, nz = ux*vy - uy*vx;            // normal of (a,b,c)
            bool towardCentre = nx*(cx-ax) + ny*(cy-ay) + nz*(cz-az) > 0;
            if (towardCentre) I.AddRange(new[] { a, b, c, a, c, d }); else I.AddRange(new[] { a, c, b, a, d, c });
        }
        Q(0, 1, 2, 3);                                                   // floor
        Q(0, 1, 5, 4); Q(1, 2, 6, 5); Q(2, 3, 7, 6); Q(3, 0, 4, 7);     // rim walls
        return new Part { Name = name, Positions = P.ToArray(), Indices = I.ToArray() };
    }

    [Theory]
    [InlineData(false, false)]
    [InlineData(false, true)]
    [InlineData(true, false)]
    [InlineData(true, true)]
    public void An_exposed_rimmed_broadside_keeps_facing_outward_despite_negative_open_volume(bool lengthAlongZ, bool negativeSide)
    {
        // Protected Cruiser: the fold gives an open hull panel a negative signed volume about its own centroid,
        // even though its main surface already faces the exterior. Reversing it makes a rectangular hole.
        var hull = Box("Hull", 4, 0, -4, -2, false);
        for (int i = 0; i < hull.Positions.Length; i += 3) hull.Positions[i] *= 20; // length dominates the frame
        var plate = Tray("Plate", 10, 20, 0, 5, 6, 1);
        for (int i = 0; i < plate.Positions.Length; i += 3)
        {
            float y = plate.Positions[i + 1]; plate.Positions[i + 1] = plate.Positions[i + 2];
            plate.Positions[i + 2] = negativeSide ? -y : y;
        }
        // Swapping Y/Z reflects the mesh; a second reflection for the negative side cancels it.
        if (!negativeSide) for (int i = 0; i < plate.Indices.Length; i += 3)
        { int tmp = plate.Indices[i + 1]; plate.Indices[i + 1] = plate.Indices[i + 2]; plate.Indices[i + 2] = tmp; }
        if (lengthAlongZ) foreach (var part in new[] { hull, plate })
            for (int i = 0; i < part.Positions.Length; i += 3)
            { float x = part.Positions[i]; part.Positions[i] = part.Positions[i + 2]; part.Positions[i + 2] = -x; }
        var result = GlbDisconnectedParts.FuseNodes(BuildGlb(hull, plate), new[] { 1 }, 0.0);
        Assert.True(result.Changed);
        var g = Read(result.Bytes); var node = g.Node("Plate_Fused");
        Assert.Equal(10, TriangleCount(g, node));
        var normals = FaceNormals(g, (JObject)g.Primitives(node)[0]);
        int axis = lengthAlongZ ? 0 : 2; double sign = negativeSide ? -1 : 1;
        // The two large floor triangles of the rotated tray are the broadside.
        Assert.Equal(2, normals.Count(n => n[axis] * sign > 1));
        Assert.Contains(result.Details, d => d.Contains("seen from the side"));
    }

    [Fact]
    public void A_hidden_rimmed_wall_does_not_veto_its_negative_volume_reversal()
    {
        var hull = Box("Hull", 4, 0, -4, -2, false);
        for (int i = 0; i < hull.Positions.Length; i += 3) hull.Positions[i] *= 20;
        var plate = Tray("Plate", 10, 20, 0, 5, 6, 1);
        for (int i = 0; i < plate.Positions.Length; i += 3)
        { float y = plate.Positions[i + 1]; plate.Positions[i + 1] = plate.Positions[i + 2]; plate.Positions[i + 2] = y; }
        for (int i = 0; i < plate.Indices.Length; i += 3)
        { int tmp = plate.Indices[i + 1]; plate.Indices[i + 1] = plate.Indices[i + 2]; plate.Indices[i + 2] = tmp; }
        // An unfused exterior wall hides the cavity from the side. Facing toward it is not exterior evidence.
        var outside = Quad("Outside", 0, 40, -1, 10, 8);
        var result = GlbDisconnectedParts.FuseNodes(BuildGlb(hull, plate, outside), new[] { 1 }, 0.0);
        Assert.Contains(result.Details, d => d.Contains("reversed whole"));
        Assert.DoesNotContain(result.Details, d => d.Contains("seen from the side"));
        Assert.Equal(2, FusedNormals(result, "Plate_Fused").Count(n => n[2] < -1));
    }

    [Fact]
    public void A_deck_with_a_raised_edge_is_not_turned_over_by_its_own_volume()
    {
        // SMS Wespe, 2026-09-22: the fuse turned a quarter of the gun deck's faces over, and the Lab showed the hull's
        // insides through the deck. Its deck sheets carry rims - bulwark and coaming faces - so each is a shallow tray
        // whose floor faces up toward its own centroid: a consistent NEGATIVE signed volume, the shape of a bowl seen
        // from inside, and above the thickness gate ("volume agreement -1.00 thickness -0.0533, inside-out score
        // +0.51: reversed whole"). The deck exemption existed for exactly this sheet and was never consulted, because
        // the confident-volume rule ran first. A level sheet already facing up is a deck, whatever its volume says.
        // ABOVE the belly line (ShipWithSails puts it near +6): a raised gun platform, as on the Wespe
        var deck = Tray("Deck", 2, 18, 1, 5, 10f, 1f);
        var r = GlbDisconnectedParts.FuseNodes(BuildGlb(ShipWithSails(deck)), new[] { 0 }, 0.0);
        // the fixture reached the volume rule: a confident, negative volume on an open sheet ...
        Assert.Contains(r.Details, d => d.Contains("open, volume agreement -") && d.Contains("thickness -0.0"));
        // ... and it was KEPT, floor still up
        var normals = FusedNormals(r, "Deck_Fused");
        Assert.All(normals.Where(n => Math.Abs(n[1]) > 0.5), n => Assert.True(n[1] > 0, "the deck floor still faces up"));
        Assert.Equal(0, r.FacesRewound);
    }

    [Fact]
    public void The_same_tray_at_the_floor_is_an_inside_out_hull_and_is_still_turned()
    {
        // The boundary of the exemption above. A bowl seen from inside and an open hull wound inside out are the same
        // surface; what separates them is height. At the model's floor, below the belly line, this is a hull whose
        // plating faces INTO the ship, and the volume verdict must still turn it.
        var hull = Tray("Hull", 0, 20, 0, 6, -5f, 2f);
        var sail = Quad("Sail", 0, 20, 5, 40, 0);
        var r = GlbDisconnectedParts.FuseNodes(BuildGlb(hull, sail), new[] { 0 }, 0.0);
        Assert.Contains(r.Details, d => d.Contains("open, volume agreement -") && d.Contains("reversed whole"));
        Assert.All(FusedNormals(r, "Hull_Fused").Where(n => Math.Abs(n[1]) > 0.5), n => Assert.True(n[1] < 0, "the hull bottom now faces down"));
    }

    [Fact]
    public void An_inverted_shallow_hull_with_a_low_rim_is_still_turned()
    {
        // PR #80 review, P2: the deck exemption judged height by the whole sheet's mean, which a rim lifts - so an
        // inward-wound 20 x 6 hull with a 0.5 rim and nothing else in the model averaged to just above the floor,
        // read as a level deck (its floor is 82 % of its area), and kept its plating pointing into the ship. The
        // height that matters is the FLOOR's: those faces sit at the model's floor, and a hull's own bottom can never
        // be above it.
        var hull = Tray("Hull", 0, 20, 0, 6, -5f, 0.5f);
        var r = GlbDisconnectedParts.FuseNodes(BuildGlb(hull), new[] { 0 }, 0.0);
        Assert.Contains(r.Details, d => d.Contains("open, volume agreement -") && d.Contains("reversed whole"));
        Assert.All(FusedNormals(r, "Hull_Fused").Where(n => Math.Abs(n[1]) > 0.5), n => Assert.True(n[1] < 0, "the hull bottom now faces down"));
    }

    // A V-BOTTOM hull seen from inside: a keel line at keelY along the length, two panels sloping up to edgeY at the
    // sides, a vertical rim to rimY. Every face wound toward the hull's own centre, like Tray.
    static Part VHull(string name, float x0, float x1, float z0, float z1, float keelY, float edgeY, float rimY)
    {
        var P = new List<float>(); void V(float x, float y, float z) { P.Add(x); P.Add(y); P.Add(z); }
        float zm = (z0 + z1) / 2f;
        V(x0, keelY, zm); V(x1, keelY, zm);                       // 0,1 keel
        V(x0, edgeY, z0); V(x1, edgeY, z0); V(x1, edgeY, z1); V(x0, edgeY, z1);   // 2..5 bottom edges
        V(x0, rimY, z0); V(x1, rimY, z0); V(x1, rimY, z1); V(x0, rimY, z1);       // 6..9 rim top
        double cx = (x0 + x1) / 2.0, cy = (keelY + rimY) / 2.0, cz = zm;
        var I = new List<int>();
        void Q(int a, int b, int c, int d)
        {
            double ax = P[3*a], ay = P[3*a+1], az = P[3*a+2];
            double ux = P[3*b]-ax, uy = P[3*b+1]-ay, uz = P[3*b+2]-az, vx = P[3*c]-ax, vy = P[3*c+1]-ay, vz = P[3*c+2]-az;
            double nx = uy*vz - uz*vy, ny = uz*vx - ux*vz, nz = ux*vy - uy*vx;
            bool toward = nx*(cx-ax) + ny*(cy-ay) + nz*(cz-az) > 0;
            if (toward) I.AddRange(new[] { a, b, c, a, c, d }); else I.AddRange(new[] { a, c, b, a, d, c });
        }
        Q(0, 1, 3, 2); Q(0, 5, 4, 1);                            // the two sloping bottom panels
        Q(2, 3, 7, 6); Q(3, 4, 8, 7); Q(4, 5, 9, 8); Q(5, 2, 6, 9); // rim walls
        return new Part { Name = name, Positions = P.ToArray(), Indices = I.ToArray() };
    }

    [Fact]
    public void An_inverted_V_bottom_hull_is_still_turned()
    {
        // PR #80 review, second P2: the floor faces' MEAN height cleared the floor for a V-bottom whose panels slope
        // up from the keel - keel 0, bottom edges 0.3, rim 0.8 - and the hull kept its plating pointing inward. What a
        // hull floor does that a deck never does is reach the model's floor: the evidence is the lowest vertex of the
        // up-facing faces, and this one's is the keel.
        var hull = VHull("Hull", 0, 20, 0, 6, 0f, 0.3f, 0.8f);
        var r = GlbDisconnectedParts.FuseNodes(BuildGlb(hull), new[] { 0 }, 0.0);
        Assert.Contains(r.Details, d => d.Contains("open, volume agreement -") && d.Contains("reversed whole"));
        Assert.All(FusedNormals(r, "Hull_Fused").Where(n => Math.Abs(n[1]) > 0.5), n => Assert.True(n[1] < 0, "the hull bottom now faces down"));
    }

    // ---- parity repair: a face's colour is the one most of its edges support (2026-09-23, SMS Wespe) ----
    [Fact]
    public void A_bridge_face_reached_through_a_reversed_patch_takes_its_neighbours_colour()
    {
        // Faces 0,1 = the correct majority (colour 1); 2 = a reversed patch face (colour 0, joined to the majority by a
        // same-way edge, as a reversed patch is); 3 = the BRIDGE, consistent ("opp") with all three, reached first
        // through the patch and so coloured 0. Its two majority edges are unsatisfied, its patch edge satisfied.
        var parity = new[] { 1, 1, 0, 0 };
        var edges = new List<(int a, int b, bool same)> { (0, 1, false), (2, 0, true), (3, 0, false), (3, 1, false), (3, 2, false) };
        int n = GlbDisconnectedParts.RepairParity(parity, new[] { 0, 1, 2, 3 }, edges);
        Assert.Equal(1, n);
        Assert.Equal(new[] { 1, 1, 0, 1 }, parity);   // the bridge joined the majority; the patch is still the patch
    }

    static int Unsatisfied(int[] parity, IList<(int a, int b, bool same)> edges)
        => edges.Count(e => (parity[e.a] ^ parity[e.b]) != (e.same ? 1 : 0));

    [Fact]
    public void Parity_repair_leaves_a_consistent_sheet_alone_and_only_ever_lowers_the_unsatisfied_count()
    {
        var ok = new[] { 0, 1, 0, 1 };
        Assert.Equal(0, GlbDisconnectedParts.RepairParity(ok, new[] { 0, 1, 2, 3 }, new List<(int, int, bool)> { (0, 1, true), (1, 2, true), (2, 3, true) }));
        Assert.Equal(new[] { 0, 1, 0, 1 }, ok);
        // THE PROPERTY (PR #81 review): every recolouring converts a face's unsatisfied edges to satisfied and its
        // fewer satisfied ones to unsatisfied, so the sheet's count strictly falls with each step - it cannot cycle,
        // the round cap is never what stops it, and the end state has no face with more unsatisfied edges than
        // satisfied. An odd cycle of same-way edges (a Mobius band in three faces) can never reach zero.
        var m = new[] { 0, 1, 0 };
        var cyc = new List<(int a, int b, bool same)> { (0, 1, true), (1, 2, true), (2, 0, true) };
        int before = Unsatisfied(m, cyc);
        int n = GlbDisconnectedParts.RepairParity(m, new[] { 0, 1, 2 }, cyc);
        int after = Unsatisfied(m, cyc);
        Assert.True(after <= before, "the count never rises");
        Assert.True(after >= 1, "an odd cycle cannot be satisfied");
        foreach (int f in new[] { 0, 1, 2 })
        {
            int sat = cyc.Count(e => (e.a == f || e.b == f) && (m[e.a] ^ m[e.b]) == (e.same ? 1 : 0));
            int unsat = cyc.Count(e => (e.a == f || e.b == f) && (m[e.a] ^ m[e.b]) != (e.same ? 1 : 0));
            Assert.True(unsat <= sat, "no face is left outvoted by its own edges");
        }
        Assert.True(n <= before, "at most one recolouring per unit of count removed");
    }


    [Fact]
    public void A_correction_that_travels_against_the_face_order_is_carried_to_the_end()
    {
        // PR #81 review, P2: a flip is seen by later faces in the same round and by earlier faces only in the next, so
        // a cascade running backwards through the order costs one round per step, and a fixed 16-round cap left a
        // 565-face sheet unfinished. The cascade, built to order: a path 0..N where every face also holds one leaf edge
        // it cannot satisfy alone, and the LAST face holds two. Only N is outvoted at first; its flip unsettles N-1,
        // whose flip unsettles N-2 ... and faces are visited 0..N, so each step waits a round. N+1 rounds in all.
        const int N = 40;
        var faces = Enumerable.Range(0, N + 1).ToArray();
        var parity = new int[2 * (N + 1) + 1];                       // faces 0..N, then their leaves (not in `faces`: never recoloured)
        var edges = new List<(int a, int b, bool same)>();
        for (int k = 0; k < N; k++) edges.Add((k, k + 1, false));   // the path: satisfied while parities agree (all 0)
        for (int k = 0; k <= N; k++) edges.Add((k, N + 1 + k, true));   // one leaf each: same-way, parities equal -> unsatisfied
        edges.Add((N, 2 * N + 2, true));                             // the last face's second leaf: it alone is outvoted
        int unsat(int[] pr) => edges.Count(e => (pr[e.a] ^ pr[e.b]) != (e.same ? 1 : 0));
        var capped = (int[])parity.Clone();
        GlbDisconnectedParts.RepairParity(capped, faces, edges, 16);
        Assert.True(unsat(capped) > 0, "with 16 rounds the cascade is cut short (the reviewer's case)");
        var full = (int[])parity.Clone();
        int n = GlbDisconnectedParts.RepairParity(full, faces, edges);
        Assert.Equal(0, unsat(full));                               // run to the end, every edge is satisfied
        Assert.Equal(N + 1, n);                                     // one recolouring per face, no more
        Assert.All(faces, f => Assert.Equal(1, full[f]));
    }

    // ---- double-sided by duplication (2026-09-24, SMS Wespe's gun) ----
    static List<HashSet<uint>> OutputFaceSets(byte[] glb, string node)
    {
        var g = Read(glb); var sets = new List<HashSet<uint>>();
        foreach (JObject prim in g.Primitives(g.Node(node)))
        {
            var idx = g.Indices((int)prim["indices"]);
            for (int t = 0; t + 2 < idx.Length; t += 3) sets.Add(new HashSet<uint> { idx[t], idx[t + 1], idx[t + 2] });
        }
        return sets;
    }

    [Fact]
    public void A_part_doubled_for_two_sidedness_is_fused_as_two_copies_not_one_soup()
    {
        // The gun: every face twice, wound both ways, each copy with its own vertices. Welded together the copies made
        // every edge a four-face edge: no partners, every face its own sheet, each judged alone - and then both copies
        // landed on one output index triple, which Blender's importer collapses to one at random. Kept apart, each copy
        // is one sheet judged whole, and the output carries both on their own vertices.
        var up = Quad("Plate", 0, 4, 0, 4, 1);                   // a 4 x 4 plate at z = 1 facing +Z ...
        var down = Quad("Plate", 0, 4, 0, 4, 1, inward: true);   // ... and the same plate again, wound the other way, its own 4 vertices
        var hull = Box("Hull", 6, -1, -1, -3, inward: false);    // something for the belly axis
        var r = GlbDisconnectedParts.FuseNodes(BuildGlb(hull, up, down), new[] { 1, 2 }, 0.0);
        Assert.Equal(4, r.OutputTriangles);
        Assert.StartsWith("Fused ", r.Details[0], StringComparison.Ordinal);   // the Workshop shows Details[0]: the summary, never a diagnostic (review of PR #82, P3)
        Assert.Contains(r.Details, d => d.StartsWith("twins: 2 face(s)", StringComparison.Ordinal));
        // two sheets of two faces - not four sheets of one
        Assert.Equal(2, r.IslandLines.Count(l => l.TrimStart().StartsWith("2 faces", StringComparison.Ordinal)));
        Assert.DoesNotContain(r.IslandLines, l => l.TrimStart().StartsWith("1 faces", StringComparison.Ordinal));
        // both copies keep their AUTHORED winding: two faces up, two down, whatever the direction rules thought of a
        // flat sheet at this height - an authored opposite pair is already two-sided (the Wespe's reinforce ring)
        var normals = FusedNormals(r, "Plate_Fused");
        Assert.Equal(2, normals.Count(n => n[2] > 0.9)); Assert.Equal(2, normals.Count(n => n[2] < -0.9));
        // the counts describe the OUTPUT (review of PR #82, P3): nothing is turned, so nothing is reported turned
        Assert.Equal(0, r.FacesRewound);
        Assert.Contains(r.Details, d => d.StartsWith("rewound by part: Plate 0/2; Plate 0/2", StringComparison.Ordinal));
        // and no two output faces share a vertex set: nothing for an importer to drop
        var sets = OutputFaceSets(r.Bytes, "Plate_Fused");
        for (int i = 0; i < sets.Count; i++) for (int j = i + 1; j < sets.Count; j++) Assert.False(sets[i].SetEquals(sets[j]));
        // a plate that is NOT doubled is untouched
        Assert.DoesNotContain(GlbDisconnectedParts.FuseNodes(BuildGlb(hull, up), new[] { 1 }, 0.0).Details, d => d.StartsWith("twins:", StringComparison.Ordinal));
        // and a same-way duplicate (a z-fighting copy) is not a twin: welded as before, no line
        var again = Quad("Plate", 0, 4, 0, 4, 1);
        Assert.DoesNotContain(GlbDisconnectedParts.FuseNodes(BuildGlb(hull, up, again), new[] { 1, 2 }, 0.0).Details, d => d.StartsWith("twins:", StringComparison.Ordinal));
    }

    [Fact]
    public void Two_skins_within_the_weld_radius_are_a_seam_to_weld_not_a_doubled_face()
    {
        // Review of PR #82, P2: the twin test compared welded CLASSES, so any opposite-wound faces within the weld
        // radius passed as twins - a thin plate's two skins 0.05 apart under a wider weld were un-welded and exempted
        // from the winding rules, defeating the weld that was asked for. A twin must COINCIDE.
        var top = Quad("Plate", 0, 4, 0, 4, 1.05f, inward: true);   // two skins 0.05 apart, facing EACH OTHER (into the material)
        var bottom = Quad("Plate", 0, 4, 0, 4, 1f);
        var hull = Box("Hull", 6, -1, -1, -3, inward: false);
        // weld fraction 0.02 of the model's length (~10) is ~0.2: wider than the 0.05 gap, so the skins share every class
        var r = GlbDisconnectedParts.FuseNodes(BuildGlb(hull, top, bottom), new[] { 1, 2 }, 0.02);
        Assert.DoesNotContain(r.Details, d => d.StartsWith("twins:", StringComparison.Ordinal));
        Assert.Equal(1, r.IslandsAfter);                        // the weld did its job: one welded island, judged by the ordinary rules
    }

    [Fact]
    public void A_nearby_face_in_front_does_not_hide_a_doubled_pair_behind_it()
    {
        // Second review of PR #82, P2: within a welded-class group every face was compared only with the group's FIRST
        // face. Put a nearby, non-coincident plate first and the coincident opposite pair behind it was never
        // recognised: three quads, 12 vertices welded to 4, one copy rewound, duplicate faces left for the importer.
        var near = Quad("Plate", 0, 4, 0, 4, 1.05f);                // in front, within the weld, NOT coincident
        var up = Quad("Plate", 0, 4, 0, 4, 1f);                     // the doubled pair, coincident, wound both ways
        var down = Quad("Plate", 0, 4, 0, 4, 1f, inward: true);
        var hull = Box("Hull", 6, -1, -1, -3, inward: false);
        var r = GlbDisconnectedParts.FuseNodes(BuildGlb(hull, near, up, down), new[] { 1, 2, 3 }, 0.02);
        Assert.Contains(r.Details, d => d.StartsWith("twins: 2 face(s)", StringComparison.Ordinal));
        var sets = OutputFaceSets(r.Bytes, "Plate_Fused"); var normals = FusedNormals(r, "Plate_Fused");
        Assert.Equal(6, sets.Count);
        // The near plate and the pair's up copy are 0.05 apart under a 0.2 weld: the weld collapses them onto one face,
        // the same way round, and an importer dropping one of THOSE loses nothing. What must never happen is two faces
        // on one vertex set wound OPPOSITE ways - that is the pair collapsed, one side lost.
        for (int i = 0; i < sets.Count; i++) for (int j = i + 1; j < sets.Count; j++)
            if (sets[i].SetEquals(sets[j])) Assert.True(normals[i][2] * normals[j][2] > 0, "a doubled pair collapsed onto one vertex set: one side lost");
        Assert.True(normals.Count(n => n[2] < -0.9) >= 2, "the down copy of the pair is still down");
    }

    // A vertical wall along a polyline path in the XZ plane, from y0 to y1 in ny rows, `cells` quads per segment. Wound so
    // the geometric normal is the path's left-hand side (-dz, 0, dx) - walk the path clockwise seen from above and the
    // wall faces the enclosed side; `flip` turns it the other way. One connected strip: a single island, a single sheet.
    static Part Wall(string name, (float x, float z)[] path, float y0, float y1, int ny, int[] cells, bool flip)
    {
        var P = new List<float>(); var I = new List<int>();
        var cols = new List<(float x, float z)>();
        for (int k = 0; k + 1 < path.Length; k++)
            for (int i = 0; i < cells[k]; i++) cols.Add((path[k].x + (path[k + 1].x - path[k].x) * i / cells[k], path[k].z + (path[k + 1].z - path[k].z) * i / cells[k]));
        cols.Add(path[path.Length - 1]);
        for (int j = 0; j <= ny; j++) foreach (var c in cols) { P.Add(c.x); P.Add(y0 + (y1 - y0) * j / ny); P.Add(c.z); }
        int W = cols.Count;
        for (int j = 0; j < ny; j++) for (int i = 0; i + 1 < W; i++)
        {
            int a = j * W + i, b = a + 1, c = a + W + 1, d = a + W;
            if (flip) I.AddRange(new[] { a, c, b, a, d, c }); else I.AddRange(new[] { a, b, c, a, c, d });
        }
        return new Part { Name = name, Positions = P.ToArray(), Indices = I.ToArray() };
    }

    // every output face of a node as (centroid, geometric normal)
    static List<(double[] c, double[] n)> FusedFaces(GlbDisconnectedParts.Result r, string node)
    {
        var g = Read(r.Bytes); var prim = (JObject)g.Primitives(g.Node(node))[0];
        float[] p = g.Floats(((JObject)prim["attributes"]).Value<int>("POSITION"), 3);
        uint[] ix = g.Indices(prim.Value<int>("indices"));
        var normals = FaceNormals(g, prim); var res = new List<(double[], double[])>();
        for (int t = 0; t < ix.Length; t += 3)
            res.Add((new[] { (p[ix[t] * 3] + p[ix[t + 1] * 3] + p[ix[t + 2] * 3]) / 3.0, (p[ix[t] * 3 + 1] + p[ix[t + 1] * 3 + 1] + p[ix[t + 2] * 3 + 1]) / 3.0, (p[ix[t] * 3 + 2] + p[ix[t + 1] * 3 + 2] + p[ix[t + 2] * 3 + 2]) / 3.0 }, normals[t / 3]));
        return res;
    }

    [Fact]
    public void A_double_wall_with_an_indecisive_twin_vote_is_left_as_authored()
    {
        // The Wespe's companionway (2026-09-24): the stairwell's wall faces the well, and a hidden skin faces away just
        // outside it - but the skin is slightly SKEWED, so along part of the wall it sits behind the visible one and
        // along the rest in front: a twin vote of 33 in front / 44 behind, short of 70/30. The sheet then fell to the
        // radial score, which reads a wall facing the hull's axis as inside out (-0.27 on the ship, -0.97 here), and
        // turned the visible skin whole: the stairwell showed the hull's insides from above. A mostly-twinned sheet
        // with an undecided vote is now left as authored: the radial score judges single skins, and this is not one.
        var hull = Box("Hull", 400, -200, -50, -200, inward: false);            // the frame: two cubes end to end, length along Z
        var hull2 = Box("Hull", 400, -200, -50, 200, inward: false);            // -> width axis X, side centre 0, belly 50
        // the visible wall: the plane x = 120 from z 40 to 120, facing -X (the hull's axis); 10 columns x 4 rows = 80 faces
        var visible = Wall("Well", new (float x, float z)[] { (120f, 40f), (120f, 120f) }, 30, 90, 4, new[] { 10 }, flip: false);
        // the hidden skin: facing +X, 0.3 outside the wall at z = 40 and crossing it at 42 % of the way (0.286 inside at z = 120)
        var hidden = Wall("Well", new (float x, float z)[] { (120.3f, 40f), (120.3f - 0.3f / 0.42f, 120f) }, 30, 90, 4, new[] { 10 }, flip: true);
        var r = GlbDisconnectedParts.FuseNodes(BuildGlb(hull, hull2, visible, hidden), new[] { 2, 3 }, 0.0);
        // both sheets read double-skinned with a 60/40 vote (planar, so no volume to judge by), and neither is turned
        string sheets = r.Details.First(d => d.StartsWith("largest islands:", StringComparison.Ordinal));
        Assert.Contains("inside-out score -0.9", sheets);
        Assert.Equal(2, Regex.Matches(sheets, Regex.Escape("double skin 100% twinned (48 twin in front / 32 behind")).Count);
        Assert.DoesNotContain("reversed whole", sheets);
        Assert.Equal(2, Regex.Matches(sheets, "double wall, kept as authored").Count);
        Assert.Contains(r.Details, d => d.StartsWith("double walls: 2 sheet(s)", StringComparison.Ordinal));
        Assert.Equal(0, r.FacesRewound);
        // every face of the visible wall (exactly on x = 120) still faces the axis; every face of the skin still faces away
        var faces = FusedFaces(r, "Well_Fused");
        Assert.Equal(160, faces.Count);
        foreach (var (c, n) in faces)
        {
            bool onTheWall = Math.Abs(c[0] - 120) < 1e-3;
            Assert.True(onTheWall ? n[0] < 0 : n[0] > 0, "face at x " + c[0] + ", z " + c[2] + " was turned");
        }
    }

    [Fact]
    public void A_double_wall_with_a_confident_volume_and_an_undecided_vote_is_still_left_as_authored()
    {
        // The deck plating round the Wespe's hatch after the user's regrouping: a 96-face sheet, 48 twins in front /
        // 48 behind, whose signed volume read a confident -0.70 (half of it is one copy, half the other) - and the
        // volume rule, asked before the twin evidence, reversed it whole. Here: a U-shaped wall facing the well and a
        // hidden skin facing away, offset so it sits in front on one leg and behind on the other two (32 / 48); the
        // U's cones all agree, volume agreement -1.00, thickness far above the gate. Reversed on master; kept now.
        var hull = Box("Hull", 400, -200, -50, -200, inward: false);
        var hull2 = Box("Hull", 400, -200, -50, 200, inward: false);
        var path = new (float x, float z)[] { (120f, 40f), (120f, 120f), (-120f, 120f), (-120f, 40f) };   // clockwise from above: faces the well
        var visible = Wall("Well", path, 20, 100, 4, new[] { 4, 2, 4 }, flip: false);                     // right 32, back 16, left 32 faces
        var hidden = Wall("Well", path.Select(q => (q.x + 0.3f, q.z + 0.3f)).ToArray(), 20, 100, 4, new[] { 4, 2, 4 }, flip: true);
        var r = GlbDisconnectedParts.FuseNodes(BuildGlb(hull, hull2, visible, hidden), new[] { 2, 3 }, 0.0);
        string sheets = r.Details.First(d => d.StartsWith("largest islands:", StringComparison.Ordinal));
        Assert.Contains("volume agreement -1.00", sheets);
        Assert.Equal(2, Regex.Matches(sheets, Regex.Escape("double skin 100% twinned (32 twin in front / 48 behind")).Count);
        Assert.DoesNotContain("reversed whole", sheets);
        Assert.Equal(0, r.FacesRewound);
        // every visible face (on the authored path) still faces the well's centre; every hidden face still faces away
        foreach (var (c, n) in FusedFaces(r, "Well_Fused"))
        {
            bool authoredVisible = Math.Abs(Math.Abs(c[0]) - 120) < 1e-3 || Math.Abs(c[2] - 120) < 1e-3;
            double toWell = n[0] * (0 - c[0]) + n[2] * (80 - c[2]);
            Assert.True(authoredVisible ? toWell > 0 : toWell < 0, "face at x " + c[0] + ", z " + c[2] + " was turned");
        }
    }

    // The Rodina's secondary turret (2026-12-31) in ten faces: four walls and a roof in one sheet, a lining 0.1 inside two of
    // the walls and a fitting 0.1 outside a third - six faces twinned, four on one side and two on the other, short of
    // 70/30. `insideOut` winds all of it the way the download did.
    static IEnumerable<Part> Turret(bool insideOut) => new[] {
            Wall("Turret", new (float x, float z)[] { (0f, 0f), (0f, 40f), (40f, 40f), (40f, 0f), (0f, 0f) }, 0, 40, 1, new[] { 1, 1, 1, 1 }, flip: insideOut),
            Level("Turret", 0, 40, 0, 40, 40, down: insideOut),
            Wall("Turret", new (float x, float z)[] { (0.1f, 0f), (0.1f, 40f) }, 0, 39, 1, new[] { 1 }, flip: !insideOut),
            Wall("Turret", new (float x, float z)[] { (40f, 39.9f), (0f, 39.9f) }, 0, 39, 1, new[] { 1 }, flip: insideOut),
            Wall("Turret", new (float x, float z)[] { (40f, -0.1f), (0f, -0.1f) }, 0, 40, 1, new[] { 1 }, flip: !insideOut) };
    static byte[] LinedTurret(bool insideOut, params Part[] more)
    {
        var parts = new List<Part> {
            Box("Hull", 400, -200, -450, -400, inward: false), Box("Hull", 400, -200, -450, 0, inward: false), };   // beneath; length along Z, width X
        parts.AddRange(Turret(insideOut));
        parts.AddRange(more);
        return BuildGlb(parts.ToArray());
    }
    // the Fuser's "Turn double walls stored inside out" box, ticked: every fixture here is fused with it unless it says otherwise
    static GlbDisconnectedParts.Result FuseTurning(byte[] glb, int[] nodes) => GlbDisconnectedParts.FuseNodes(glb, nodes, 0.0, null, false, false, false, true);
    static readonly int[] TurretNodes = { 2, 3, 4, 5, 6 };
    static bool OnTheShell(double[] c) => Math.Abs(c[1] - 40) < 1e-3 || Math.Abs(c[0]) < 1e-3 || Math.Abs(c[0] - 40) < 1e-3 || Math.Abs(c[2]) < 1e-3 || Math.Abs(c[2] - 40) < 1e-3;
    static double Outward(double[] c, double[] n) => n[0] * (c[0] - 20) + n[1] * (c[1] - 20) + n[2] * (c[2] - 20);

    [Fact]
    public void A_double_wall_that_shows_the_outside_only_its_backs_is_turned()
    {
        var r = FuseTurning(LinedTurret(insideOut: true), TurretNodes);
        string sheets = r.Details.First(d => d.StartsWith("largest islands:", StringComparison.Ordinal));
        Assert.True(sheets.Contains("double skin 60% twinned (4 twin in front / 2 behind"), sheets);                 // the undecided vote, so the rule under test is the one asked
        Assert.Contains("a double wall wound inside out: seen from outside it shows its backs", sheets);
        Assert.Contains(r.Details, d => d.Contains("double walls wound inside out: 1 sheet(s)"));
        var shell = FusedFaces(r, "Turret_Fused").Where(f => OnTheShell(f.c)).ToList();
        Assert.Equal(10, shell.Count);
        foreach (var (c, n) in shell) Assert.True(Outward(c, n) > 0, "the shell at " + string.Join(",", c) + " still faces in");
    }

    [Theory]
    [InlineData(false, 2.0)]
    [InlineData(true, 2.0)]
    [InlineData(false, 0.02)]
    [InlineData(true, 0.02)]
    public void Fittings_crossing_a_double_wall_do_not_keep_it_facing_inward(bool sameGroup, double rise)
    {
        // A small sloped fitting crosses the roof at each triangle's centroid. Only its intersection is in the roof plane.
        Part Fitting(double x, double z) => Patch("Fitting", D(x - 1, 40 - rise / 2, z - 1), D(2, rise, 0), D(0, 0, 2), D(0, 1, 0), 1, 1);
        byte[] glb = LinedTurret(true, Fitting(40.0 / 3, 80.0 / 3), Fitting(80.0 / 3, 40.0 / 3));
        int[] nodes = sameGroup ? TurretNodes.Concat(new[] { 7, 8 }).ToArray() : TurretNodes;

        var r = FuseTurning(glb, nodes);

        var roof = FusedFaces(r, "Turret_Fused").Where(f => Math.Abs(f.c[1] - 40) < 1e-3).ToList();
        Assert.Equal(2, roof.Count);
        Assert.All(roof, f => Assert.True(f.n[1] > 0, "the roof still faces down"));
    }

    [Fact]
    public void The_same_double_wall_wound_the_right_way_is_left_as_authored()
    {
        var r = FuseTurning(LinedTurret(insideOut: false), TurretNodes);
        string sheets = r.Details.First(d => d.StartsWith("largest islands:", StringComparison.Ordinal));
        Assert.True(sheets.Contains("double skin 60% twinned (2 twin in front / 4 behind"), sheets);
        Assert.Contains("double wall, kept as authored", sheets);
        Assert.DoesNotContain(r.Details, d => d.Contains("double walls wound inside out"));
        foreach (var (c, n) in FusedFaces(r, "Turret_Fused").Where(f => OnTheShell(f.c))) Assert.True(Outward(c, n) > 0, "the shell at " + string.Join(",", c) + " was turned");
    }

    [Fact]
    public void A_double_wall_whose_own_winding_is_mixed_is_left_as_authored()
    {
        // the inside-out turret again, but the wall across the ship is wound outward: the parity walk turns those two faces
        // to agree with the rest, and a sheet it had to turn faces of has no single authored side to be judged by
        var r = FuseTurning(BuildGlb(
            Box("Hull", 400, -200, -450, -400, inward: false), Box("Hull", 400, -200, -450, 0, inward: false),
            Wall("Turret", new (float x, float z)[] { (0f, 0f), (0f, 40f), (40f, 40f), (40f, 0f) }, 0, 40, 1, new[] { 1, 1, 1 }, flip: true),
            Wall("Turret", new (float x, float z)[] { (40f, 0f), (0f, 0f) }, 0, 40, 1, new[] { 1 }, flip: false),
            Level("Turret", 0, 40, 0, 40, 40, down: true),
            Wall("Turret", new (float x, float z)[] { (0.1f, 0f), (0.1f, 40f) }, 0, 39, 1, new[] { 1 }, flip: false),
            Wall("Turret", new (float x, float z)[] { (40f, 39.9f), (0f, 39.9f) }, 0, 39, 1, new[] { 1 }, flip: true),
            Wall("Turret", new (float x, float z)[] { (40f, -0.1f), (0f, -0.1f) }, 0, 40, 1, new[] { 1 }, flip: false)), new[] { 2, 3, 4, 5, 6, 7 });
        string sheets = r.Details.First(d => d.StartsWith("largest islands:", StringComparison.Ordinal));
        Assert.True(sheets.Contains("double skin 60% twinned (4 twin in front / 2 behind"), sheets);
        Assert.Contains("double wall, kept as authored", sheets);
        Assert.DoesNotContain(r.Details, d => d.Contains("double walls wound inside out"));
    }

    // ---- what the review of the double-wall rule refused: right sheets that show a straight view only their backs ----
    // a flat patch p + s*u + t*v in nu x nv quads, facing the way of `want`
    static Part Patch(string name, double[] p, double[] u, double[] v, double[] want, int nu = 4, int nv = 4, int material = -1)
    {
        var P = new List<float>(); var I = new List<int>(); int W = nu + 1;
        for (int j = 0; j <= nv; j++) for (int i = 0; i <= nu; i++) for (int k = 0; k < 3; k++) P.Add((float)(p[k] + u[k] * i / nu + v[k] * j / nv));
        bool ok = (u[1] * v[2] - u[2] * v[1]) * want[0] + (u[2] * v[0] - u[0] * v[2]) * want[1] + (u[0] * v[1] - u[1] * v[0]) * want[2] > 0;
        for (int j = 0; j < nv; j++) for (int i = 0; i < nu; i++)
        {
            int c0 = j * W + i, c1 = c0 + 1, c2 = c0 + W + 1, c3 = c0 + W;
            I.AddRange(ok ? new[] { c0, c1, c2, c0, c2, c3 } : new[] { c0, c2, c1, c0, c3, c2 });
        }
        return new Part { Name = name, Positions = P.ToArray(), Indices = I.ToArray(), Material = material };
    }
    static double[] D(double x, double y, double z) => new[] { x, y, z };
    // four walls 40 x 40 standing at `o` outside the square 0..40, `h` high; k = 1 faces out, -1 in
    static IEnumerable<Part> Ring(string name, double o, double h, double k, int n = 4)
    {
        yield return Patch(name, D(-o, 0, -o), D(0, 0, 40 + 2 * o), D(0, h, 0), D(-k, 0, 0), n, n);
        yield return Patch(name, D(40 + o, 0, -o), D(0, 0, 40 + 2 * o), D(0, h, 0), D(k, 0, 0), n, n);
        yield return Patch(name, D(-o, 0, -o), D(40 + 2 * o, 0, 0), D(0, h, 0), D(0, 0, -k), n, n);
        yield return Patch(name, D(-o, 0, 40 + o), D(40 + 2 * o, 0, 0), D(0, h, 0), D(0, 0, k), n, n);
    }
    // a patch across the ship at z = `z`, facing `k` along Z: a locker's back, a fitting's back
    static Part Across(double z, double k) => Patch("Tub", D(0, 0, z), D(40, 0, 0), D(0, 38, 0), D(0, 0, k));
    // fuses every part after the two hull boxes but the last `left`, and counts the faces standing on the square 0..40 (the inner walls) by facing
    static (GlbDisconnectedParts.Result r, int inward, int outward) FuseTub(IEnumerable<Part> tub, int left = 0)
    {
        var parts = new List<Part> { Box("Hull", 400, -200, -450, -400, inward: false), Box("Hull", 400, -200, -450, 0, inward: false) };
        parts.AddRange(tub);
        var r = FuseTurning(BuildGlb(parts.ToArray()), Enumerable.Range(2, parts.Count - 2 - left).ToArray());
        int inward = 0, outward = 0;
        foreach (var (c, n) in FusedFaces(r, "Tub_Fused"))
        {
            double k = Math.Abs(c[0]) < 1e-3 ? n[0] : Math.Abs(c[0] - 40) < 1e-3 ? -n[0] : Math.Abs(c[2]) < 1e-3 ? n[2] : Math.Abs(c[2] - 40) < 1e-3 ? -n[2] : 0;
            if (k > 0) inward++; else if (k < 0) outward++;
        }
        return (r, inward, outward);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("BLEND")]
    public void A_double_wall_that_is_a_floor_under_a_roof_with_nothing_beneath_is_not_turned(string roofMode)
    {
        // a bridge wing: from above the roof hides its fronts, from below its backs lie open; the cameras look in under the roof
        Part Strip(double x, double y, double up) => Patch("Floor", D(x, y, 0), D(10, 0, 0), D(0, 0, 40), D(0, up, 0), 1, 4);
        byte[] glb = BuildGlb(
            Box("Hull", 400, -600, -450, -400, inward: false), Box("Hull", 400, -600, -450, 0, inward: false),
            Strip(0, 20, 1), Strip(10, 20, 1), Strip(20, 20, 1), Strip(0, 19.9, -1), Strip(10, 20.1, -1),
            Patch("Roof", D(-2, 50, -2), D(34, 0, 0), D(0, 0, 44), D(0, 1, 0), 1, 1, 1));
        if (roofMode != null) { var g = Read(glb); ((JObject)g.Root["materials"][1])["alphaMode"] = roofMode; glb = WriteGlb(g.Root, g.Bin); }
        var r = FuseTurning(glb, new[] { 2, 3, 4, 5, 6 });
        Assert.Contains(r.Details, d => d.Contains("double wall, kept as authored"));
        var floor = FusedFaces(r, "Floor_Fused").Where(f => Math.Abs(f.c[1] - 20) < 1e-3).ToList();
        Assert.Equal(24, floor.Count);
        foreach (var (c, n) in floor) Assert.True(n[1] > 0, "the floor at x " + c[0] + " was turned down");
    }

    [Theory]
    [InlineData(36)]
    [InlineData(30)]
    [InlineData(20)]
    public void A_double_wall_that_stands_above_its_outer_skin_is_not_turned(double outer)
    {
        // a gun tub, right as it stands: over its lower outer skin the inner one shows its backs sideways, its fronts only over the far wall
        var t = FuseTub(Ring("Tub", 0, 40, -1).Concat(Ring("Tub", 0.1, outer, 1)).Concat(new[] { Across(0.08, -1), Across(39.92, 1) }));
        Assert.Contains(t.r.Details, d => d.Contains("double wall, kept as authored"));
        Assert.Equal((128, 0), (t.inward, t.outward));
    }

    [Fact]
    public void A_double_wall_under_a_skin_in_its_own_plane_is_not_turned_whoever_owns_the_skin()
    {
        // a closed room, right as it stands: the outer skin is another part, not fused, lying in the walls' own plane and cut
        // into other triangles. No camera sees the inside, and the backs lie on that skin's fronts.
        var room = Ring("Tub", 0, 40, -1).Concat(new[] { Across(0.08, -1), Across(40.08, 1) });
        var skin = Ring("Skin", 0, 40, 1, 3).Concat(new[] { Patch("Skin", D(0, 40, 0), D(40, 0, 0), D(0, 0, 40), D(0, 1, 0), 3, 3) }).ToList();
        var t = FuseTub(room.Concat(skin), skin.Count);
        Assert.Contains(t.r.Details, d => d.Contains("double wall, kept as authored"));
        Assert.DoesNotContain(t.r.Details, d => d.Contains("double walls wound inside out"));
        Assert.Equal((128, 0), (t.inward, t.outward));
    }

    [Fact]
    public void Both_rings_of_a_double_wall_stored_inside_out_are_turned()
    {
        // turning only the outer ring, the one a level view sees, opened a view through both
        var t = FuseTub(Ring("Tub", 0.1, 40, -1).Concat(Ring("Tub", 0, 40, 1)).Concat(new[] { Across(-0.18, -1), Across(40.18, 1), Across(0.08, 1), Across(39.92, -1) }));
        Assert.Contains(t.r.Details, d => d.Contains("double walls wound inside out: 2 sheet(s)"));
        Assert.Equal((128, 0), (t.inward, t.outward));
        foreach (var (c, n) in FusedFaces(t.r, "Tub_Fused"))
            if (c[0] < -0.05) Assert.True(n[0] < 0, "the outer ring still faces in"); else if (c[0] > 40.05) Assert.True(n[0] > 0, "the outer ring still faces in");
    }

    [Fact]
    public void The_underside_of_a_platform_past_the_edge_of_its_top_skin_is_not_turned()
    {
        // a down-facing sheet in three strips: a top skin just above the first, a plate just below the second, and the third
        // open above and below. From above alone it shows a back and no front; from below it shows its front.
        Part Strip(float x0, float x1, float y, bool down) => Level("Platform", x0, x1, 0, 40, y, down);
        var r = FuseTurning(BuildGlb(
            Box("Hull", 400, -600, -450, -400, inward: false), Box("Hull", 400, -600, -450, 0, inward: false),   // beside it, not beneath
            Strip(0, 10, 20, true), Strip(10, 20, 20, true), Strip(20, 30, 20, true),
            Strip(0, 10, 20.1f, false), Strip(10, 20, 19.9f, false)), new[] { 2, 3, 4, 5, 6 });
        string sheets = r.Details.First(d => d.StartsWith("largest islands:", StringComparison.Ordinal));
        Assert.True(sheets.Contains("6 faces") && sheets.Contains("double skin 67% twinned (2 twin in front / 2 behind"), sheets);
        Assert.DoesNotContain(r.Details, d => d.Contains("double walls wound inside out"));
        var under = FusedFaces(r, "Platform_Fused").Where(f => Math.Abs(f.c[1] - 20) < 1e-3).ToList();
        Assert.Equal(6, under.Count);
        foreach (var (c, n) in under) Assert.True(n[1] < 0, "the underside at x " + c[0] + " was turned up");
    }

    [Fact]
    public void A_double_wall_that_nothing_outside_can_see_is_left_as_authored()
    {
        // the same inside-out shell under a closed cover of another part: no view, no evidence, no turn
        var r = FuseTurning(LinedTurret(true, Box("Cover", 100, -30, -30, -30, inward: false)), TurretNodes);
        string sheets = r.Details.First(d => d.StartsWith("largest islands:", StringComparison.Ordinal));
        Assert.True(sheets.Contains("double skin 60% twinned (4 twin in front / 2 behind"), sheets);
        Assert.Contains("double wall, kept as authored", sheets);
        Assert.DoesNotContain(r.Details, d => d.Contains("double walls wound inside out"));
    }

    [Fact]
    public void A_double_wall_that_shows_the_outside_a_front_as_well_as_a_back_is_left_as_authored()
    {
        // three walls of a room open on its fourth side: the far wall is seen from both sides, a front one way and a back
        // the other, and the two lined walls run across the ship, where no side view asks them
        var r = FuseTurning(BuildGlb(
            Box("Hull", 400, -200, -450, -400, inward: false), Box("Hull", 400, -200, -450, 0, inward: false),
            Wall("Room", new (float x, float z)[] { (40f, 0f), (0f, 0f), (0f, 40f), (40f, 40f) }, 0, 40, 1, new[] { 1, 1, 1 }, flip: true),
            Wall("Room", new (float x, float z)[] { (40f, 39.9f), (0f, 39.9f) }, 0, 40, 1, new[] { 1 }, flip: true),
            Wall("Room", new (float x, float z)[] { (40f, -0.1f), (0f, -0.1f) }, 0, 40, 1, new[] { 1 }, flip: false)), new[] { 2, 3, 4 });
        string sheets = r.Details.First(d => d.StartsWith("largest islands:", StringComparison.Ordinal));
        Assert.True(sheets.Contains("double skin 67% twinned (2 twin in front / 2 behind"), sheets);
        Assert.Contains("double wall, kept as authored", sheets);
        Assert.DoesNotContain(r.Details, d => d.Contains("double walls wound inside out"));
        var far = FusedFaces(r, "Room_Fused").Where(f => Math.Abs(f.c[0]) < 1e-3).ToList();
        Assert.Equal(2, far.Count);
        foreach (var (c, n) in far) Assert.True(n[0] > 0, "the far wall no longer faces into the room");
    }

    // ---- the box: off by default, and off the fuse writes what it always wrote ----
    const string TurnedLine = "double walls wound inside out: 1 sheet(s) that show the outside their backs", LeftLine = "double walls wound inside out: 1 sheet(s) show the outside their backs";
    static int TurretFacesOut(byte[] fused, string node, double x = 0) => FusedFaces(new GlbDisconnectedParts.Result { Bytes = fused }, node)
        .Select(f => (c: new[] { f.c[0] - x, f.c[1], f.c[2] }, f.n)).Count(f => OnTheShell(f.c) && Outward(f.c, f.n) > 0);

    [Theory]
    [InlineData(false, false, false)]
    [InlineData(true, false, false)]
    [InlineData(false, true, false)]
    [InlineData(false, false, true)]
    [InlineData(true, true, true)]
    public void Unticked_a_double_wall_stored_inside_out_is_counted_and_left_whatever_the_other_boxes(bool checkMirrored, bool liftLayers, bool cornerNormals)
    {
        byte[] glb = LinedTurret(insideOut: true);
        var off = GlbDisconnectedParts.FuseNodes(glb, TurretNodes, 0.0, null, checkMirrored, liftLayers, cornerNormals);
        Assert.True(off.Bytes.SequenceEqual(GlbDisconnectedParts.FuseNodes(glb, TurretNodes, 0.0, null, checkMirrored, liftLayers, cornerNormals, false).Bytes));
        Assert.Contains("double wall, kept as authored", off.Details.First(d => d.StartsWith("largest islands:", StringComparison.Ordinal)));
        Assert.Contains(off.Details, d => d.Contains(LeftLine) && d.Contains("tick 'Turn double walls stored inside out' and fuse again to turn them"));
        Assert.Equal(0, TurretFacesOut(off.Bytes, "Turret_Fused"));
        var on = GlbDisconnectedParts.FuseNodes(glb, TurretNodes, 0.0, null, checkMirrored, liftLayers, cornerNormals, true);
        Assert.Contains(on.Details, d => d.Contains(TurnedLine));
        Assert.DoesNotContain(on.Details, d => d.Contains(LeftLine));
        Assert.Equal(10, TurretFacesOut(on.Bytes, "Turret_Fused"));
    }

    [Fact]
    public void The_double_wall_box_of_the_window_is_off_until_ticked_and_reaches_every_group()
    {
        var dir = new System.IO.DirectoryInfo(AppContext.BaseDirectory);
        while (dir != null && !System.IO.File.Exists(System.IO.Path.Combine(dir.FullName, "editor", "ModelWorkshopWindow.cs"))) dir = dir.Parent;
        string window = System.IO.File.ReadAllText(System.IO.Path.Combine(dir.FullName, "editor", "ModelWorkshopWindow.cs"));
        Assert.Contains("[SerializeField] bool turnDoubleWalls = false;", window);
        Assert.Contains("turnDoubleWalls = EditorGUILayout.ToggleLeft(new GUIContent(\"Turn double walls stored inside out\",", window);
        Assert.Contains("TurnDoubleWalls = turnDoubleWalls }", window);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void The_double_wall_box_is_each_groups_own(bool first)
    {
        // two inside-out turrets, 100 apart across the ship, a fuse group each; one has the box
        var more = Turret(true).ToArray();
        foreach (var p in more) for (int i = 0; i < p.Positions.Length; i += 3) p.Positions[i] += 100;
        var jobs = new List<GlbDisconnectedParts.FuseJob> {
            new GlbDisconnectedParts.FuseJob { NodeIndices = TurretNodes, Name = "Fused_A", TurnDoubleWalls = first },
            new GlbDisconnectedParts.FuseJob { NodeIndices = new[] { 7, 8, 9, 10, 11 }, Name = "Fused_B", TurnDoubleWalls = !first } };
        byte[] fused = GlbDisconnectedParts.FuseGroups(LinedTurret(true, more), jobs, 0.0, out var results);
        Assert.Contains(results[0].Details, d => d.Contains(first ? TurnedLine : LeftLine));
        Assert.Contains(results[1].Details, d => d.Contains(first ? LeftLine : TurnedLine));
        Assert.Equal((first ? 10 : 0, first ? 0 : 10), (TurretFacesOut(fused, "Fused_A"), TurretFacesOut(fused, "Fused_B", 100)));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void A_group_planned_again_for_the_mirrored_verdict_keeps_its_double_wall_box_as_it_was(bool ticked)
    {
        // nine pre-flipped mirrored pairs in group A give the run its verdict; group C has a lone pre-flipped strip without evidence of its own, and the turret
        var parts = MirrorPairs(true, true, true, true, true, true, true, true, true).ToList();   // nodes 0..17
        var lone = Strip("LC", 0, 1, 240, inward: true); lone.Scale = new double[] { -1, 1, 1 };
        parts.Add(lone);                                                                            // node 18
        foreach (var p in Turret(true)) { for (int i = 0; i < p.Positions.Length; i += 3) p.Positions[i] += 600; parts.Add(p); }   // nodes 19..23
        var hull = Box("Hull", 400, -200, -450, 0, inward: false); for (int i = 0; i < hull.Positions.Length; i += 3) hull.Positions[i] += 600;
        parts.Add(hull);                                                                            // node 24, in no group: beneath the turret, whose open bottom would show its fronts
        var jobs = new List<GlbDisconnectedParts.FuseJob> {
            new GlbDisconnectedParts.FuseJob { NodeIndices = Enumerable.Range(0, 18).ToArray(), Name = "Fused_A", CheckMirrored = true },
            new GlbDisconnectedParts.FuseJob { NodeIndices = Enumerable.Range(18, 6).ToArray(), Name = "Fused_C", CheckMirrored = true, TurnDoubleWalls = ticked } };
        byte[] fused = GlbDisconnectedParts.FuseGroups(BuildGlb(parts.ToArray()), jobs, 0.0, out var results);
        Assert.Contains(results[1].Details, d => d.StartsWith("mirrored parts", StringComparison.Ordinal) && d.Contains("undone for 1 part(s)"));   // the premise: planned again
        Assert.Contains(results[1].Details, d => d.Contains(ticked ? TurnedLine : LeftLine));
        Assert.Equal(ticked ? 10 : 0, TurretFacesOut(fused, "Fused_C", 600));
    }

    // ---- what the review of PR #436 found with the box ticked ----
    [Fact]
    public void A_narrow_brim_open_to_the_sky_does_not_take_the_turn_of_a_double_wall_back()
    {
        // the inside-out turret with its roof in another part and a brim 1.5 wide on top of one wall: two up-facing faces, a
        // hundredth of the sheet, outvoted thirty views, and the unticked report had promised the turn
        var parts = new List<Part> { Box("Hull", 400, -200, -450, -400, inward: false), Box("Hull", 400, -200, -450, 0, inward: false) };
        parts.AddRange(Turret(true).Where((p, i) => i != 1));
        parts.Add(Level("Turret", -1.5f, 0, 0, 40, 40, down: false));
        parts.Add(Patch("Roof", D(0, 40.5, 0), D(40, 0, 0), D(0, 0, 40), D(0, 1, 0), 1, 1));
        byte[] glb = BuildGlb(parts.ToArray()); int[] nodes = { 2, 3, 4, 5, 6 };
        Assert.Contains(GlbDisconnectedParts.FuseNodes(glb, nodes, 0.0).Details, d => d.Contains(LeftLine));
        var r = FuseTurning(glb, nodes);
        Assert.Contains(r.Details, d => d.Contains(TurnedLine));
        Assert.DoesNotContain(r.Details, d => d.Contains("a reversal would turn them down"));
        var walls = FusedFaces(r, "Turret_Fused").Where(f => OnTheShell(f.c) && Math.Abs(f.n[1]) < 0.5).ToList();
        Assert.Equal(8, walls.Count);
        foreach (var (c, n) in walls) Assert.True(Outward(c, n) > 0, "the wall at " + string.Join(",", c) + " still faces in");
    }

    [Theory]
    [InlineData(0, false, 0.0)]
    [InlineData(1, false, 0.0)]
    [InlineData(2, false, 0.0)]
    [InlineData(0, true, 0.0)]
    [InlineData(0, true, 0.00001)]
    public void The_faces_of_a_turned_double_wall_that_lie_on_a_front_keep_their_winding(int missing, bool sameGroup, double weld)
    {
        // the room under a skin in its own plane, one wall of that skin missing: the open wall shows its backs and turns the
        // sheet; the three walls under the skin must not come to look the same way as the skin in one plane. (Not the wall at z 40: its locker stands before it.)
        var room = Ring("Tub", 0, 40, -1).Concat(new[] { Across(0.08, -1), Across(40.08, 1) }).ToList();
        var skin = Ring("Skin", 0, 40, 1, 3).Concat(new[] { Patch("Skin", D(0, 40, 0), D(40, 0, 0), D(0, 0, 40), D(0, 1, 0), 3, 3) }).ToList();
        skin.RemoveAt(missing);
        var parts = new List<Part> { Box("Hull", 400, -200, -450, -400, inward: false), Box("Hull", 400, -200, -450, 0, inward: false) };
        parts.AddRange(room); parts.AddRange(skin);
        var r = GlbDisconnectedParts.FuseNodes(BuildGlb(parts.ToArray()), Enumerable.Range(2, room.Count + (sameGroup ? skin.Count : 0)).ToArray(), weld, null, false, false, false, true);
        string line = r.Details.First(d => d.Contains("double walls wound inside out: "));
        // the wall without a skin faces out; on the others the inner wall (32 faces of area 50; the skin's 18 are larger) still faces in
        int WallOf(double[] c) => Math.Abs(c[0]) < 1e-3 ? 0 : Math.Abs(c[0] - 40) < 1e-3 ? 1 : Math.Abs(c[2]) < 1e-3 ? 2 : Math.Abs(c[2] - 40) < 1e-3 ? 3 : -1;
        var k = new[] { -1.0, 1.0, -1.0, 1.0 };
        var found = FusedFaces(r, "Tub_Fused").Select(f => (wall: WallOf(f.c), f.n)).Where(f => f.wall >= 0).Select(f => (f.wall, outward: k[f.wall] * (f.wall < 2 ? f.n[0] : f.n[2]) > 0)).ToList();
        Assert.Equal(32, found.Count(f => f.wall == missing && f.outward));
        Assert.Equal(0, found.Count(f => f.wall == missing && !f.outward));
        for (int w = 0; w < 4; w++) if (w != missing) Assert.Equal(sameGroup ? 18 : 0, found.Count(f => f.wall == w && f.outward));
        Assert.Contains("but for 96 face(s) lying on another surface's front, which keep their winding", line);
    }

    [Theory]
    [InlineData(1, false)]
    [InlineData(2, false)]
    [InlineData(4, false)]
    [InlineData(1, true)]
    [InlineData(2, true)]
    public void A_deck_seen_through_a_hatch_is_not_turned_for_what_it_shows_from_below(int cut, bool bottom)
    {
        // a waterline hull: sides, an upper deck with a hatch, no bottom. The right lower deck shows its backs from below, and its
        // fronts through the hatch at no face's centroid when it is cut coarsely
        var parts = new List<Part> { Box("Far", 400, -600, -450, -400, inward: false), Box("Far", 400, -600, -450, 0, inward: false),
            Patch("Floor", D(0, 20, 0), D(40, 0, 0), D(0, 0, 40), D(0, 1, 0), cut, cut),
            Patch("Floor", D(0, 19.9, 0), D(20, 0, 0), D(0, 0, 40), D(0, -1, 0), cut, cut),
            Patch("Floor", D(20, 20.1, 0), D(20, 0, 0), D(0, 0, 40), D(0, -1, 0), cut, cut) };
        parts.AddRange(Ring("Sides", 0, 60, 1, 2));
        parts.Add(Patch("Deck", D(0, 60, 0), D(2, 0, 0), D(0, 0, 40), D(0, 1, 0), 1, 1));
        parts.Add(Patch("Deck", D(12, 60, 0), D(28, 0, 0), D(0, 0, 40), D(0, 1, 0), 1, 1));
        parts.Add(Patch("Deck", D(2, 60, 0), D(10, 0, 0), D(0, 0, 2), D(0, 1, 0), 1, 1));
        parts.Add(Patch("Deck", D(2, 60, 12), D(10, 0, 0), D(0, 0, 28), D(0, 1, 0), 1, 1));
        if (bottom) parts.Add(Patch("Bottom", D(0, 0, 0), D(40, 0, 0), D(0, 0, 40), D(0, -1, 0), 1, 1));
        var r = FuseTurning(BuildGlb(parts.ToArray()), new[] { 2, 3, 4 });
        Assert.Contains(r.Details, d => d.Contains("double wall, kept as authored"));
        Assert.DoesNotContain(r.Details, d => d.Contains("double walls wound inside out"));
        var floor = FusedFaces(r, "Floor_Fused").Where(f => Math.Abs(f.c[1] - 20) < 1e-3).ToList();
        Assert.Equal(2 * cut * cut, floor.Count);
        foreach (var (c, n) in floor) Assert.True(n[1] > 0, "the lower deck at x " + c[0] + " was turned down");
    }

    [Theory]
    [InlineData(true, true)]
    [InlineData(true, false)]
    [InlineData(false, true)]
    [InlineData(false, false)]
    public void The_double_wall_box_reaches_a_skinned_part(bool ticked, bool atBind)
    {
        byte[] glb = SkWithSkin(LinedTurret(true), true, atBind ? SkRig.AtBind : new SkRig(), TurretNodes);
        var r = GlbDisconnectedParts.FuseNodes(glb, TurretNodes, 0.0, null, false, false, false, ticked);
        Assert.Contains(r.Details, d => d.Contains(ticked ? TurnedLine : LeftLine));
    }

    [Fact]
    public void A_deck_joined_to_the_walls_above_it_shows_its_front_to_the_sky_and_is_not_recoloured()
    {
        // The Wespe's deck plating round the hatch: welded to the bottom edge of the walls above it, an up-facing deck
        // walks those edges the SAME way as the outward walls - no winding satisfies a game rip's join - and the size
        // rule turned the deck (the smaller side) face down. Seen from above, the deck shows its authored front, so
        // it is a join, not an error, and the sheet is left as authored. Here: four outward walls from y 0 to 10 and
        // a floor at y 0 facing up, sharing the walls' bottom edges.
        var hull = Box("Hull", 400, -200, -450, -200, inward: false);   // the frame BENEATH: the floor sees the sky and has the hull below it
        var walls = Wall("Tub", new (float x, float z)[] { (0f, 0f), (0f, 10f), (10f, 10f), (10f, 0f), (0f, 0f) }, 0, 10, 1, new[] { 1, 1, 1, 1 }, flip: false);   // facing OUT (measured: flip:true faced in)
        var floor = Level("Tub", 0, 10, 0, 10, 0, down: false);
        var r = GlbDisconnectedParts.FuseNodes(BuildGlb(hull, walls, floor), new[] { 1, 2 }, 0.0);
        Assert.Contains(r.Details, d => d.StartsWith("from above: 1 sheet(s)", StringComparison.Ordinal));
        Assert.Contains(r.Details, d => d.Contains("seen from above the minority shows its front (2 up-facing exposed, 0 down-facing)"));
        Assert.Equal(0, r.FacesRewound);
        foreach (var (c, n) in FusedFaces(r, "Tub_Fused"))
        {
            if (Math.Abs(c[1]) < 1e-3) Assert.True(n[1] > 0, "the floor still faces up");
            else Assert.True(n[0] * (c[0] - 5) + n[2] * (c[2] - 5) > 0, "the wall at " + c[0] + "," + c[2] + " still faces out");
        }
    }

    [Theory]
    [InlineData(false, false)]
    [InlineData(false, true)]
    [InlineData(true, false)]
    [InlineData(true, true)]
    public void A_vertical_wall_join_keeps_its_exposed_authored_front(bool lengthAlongZ, bool negativeSide)
    {
        // Rotate the deck/wall join above into a broadside. Its smaller panel already faces the exterior,
        // although its shared edges run the same way as those of the larger folded surface.
        var hull = Box("Hull", 400, -200, -450, -200, inward: false);
        for (int i = 0; i < hull.Positions.Length; i += 3) hull.Positions[i] *= 20;
        var walls = Wall("Join", new (float x, float z)[] { (0, 0), (0, 10), (10, 10), (10, 0), (0, 0) }, 0, 10, 1, new[] { 1, 1, 1, 1 }, flip: false);
        var panel = Level("Join", 0, 10, 0, 10, 0, down: false);
        float sign = negativeSide ? -1 : 1;
        foreach (var p in new[] { walls, panel }) for (int i = 0; i < p.Positions.Length; i += 3)
        {
            float y = p.Positions[i + 1], z = p.Positions[i + 2];
            p.Positions[i] *= sign; p.Positions[i + 1] = -z; p.Positions[i + 2] = sign * (300 + y);
        }
        if (lengthAlongZ) foreach (var p in new[] { hull, walls, panel }) for (int i = 0; i < p.Positions.Length; i += 3)
        { float x = p.Positions[i]; p.Positions[i] = p.Positions[i + 2]; p.Positions[i + 2] = -x; }
        var r = GlbDisconnectedParts.FuseNodes(BuildGlb(hull, walls, panel), new[] { 1, 2 }, 0.0);
        Assert.Contains(r.Details, d => d.Contains("seen from the side the minority shows 2 fronts and 0 backs"));
        Assert.Equal(0, r.FacesRewound);
        var g = Read(r.Bytes);
        Assert.Equal(10, TriangleCount(g, g.Node("Join_Fused")));
        int axis = lengthAlongZ ? 0 : 2;
        var faces = FusedFaces(r, "Join_Fused").Where(f => Math.Abs(f.c[axis] - sign * 300) < 1e-3).ToArray();
        Assert.Equal(2, faces.Length);
        Assert.All(faces, f => Assert.True(f.n[axis] * sign > 0, "the exposed wall still faces outward"));
    }

    [Theory]
    [InlineData(false, false)]
    [InlineData(false, true)]
    [InlineData(true, false)]
    [InlineData(true, true)]
    public void A_reversed_patch_in_a_vertical_plate_is_still_recoloured(bool lengthAlongZ, bool negativeSide)
    {
        var hull = Box("Hull", 400, -200, -450, -200, inward: false);
        for (int i = 0; i < hull.Positions.Length; i += 3) hull.Positions[i] *= 20;
        float sign = negativeSide ? -1 : 1;
        var parts = new List<Part> { hull };
        for (int i = 0; i < 5; i++) parts.Add(Quad("Plate", i, i + 1, 0, 1, sign * 300, inward: negativeSide ^ (i == 2)));
        if (lengthAlongZ) foreach (var p in parts) for (int i = 0; i < p.Positions.Length; i += 3)
        { float x = p.Positions[i]; p.Positions[i] = p.Positions[i + 2]; p.Positions[i + 2] = -x; }
        var r = GlbDisconnectedParts.FuseNodes(BuildGlb(parts.ToArray()), new[] { 1, 2, 3, 4, 5 }, 0.0);
        Assert.DoesNotContain(r.Details, d => d.Contains("side joins:"));
        Assert.Equal(2, r.FacesRewound);
        int axis = lengthAlongZ ? 0 : 2;
        Assert.All(FusedNormals(r, "Plate_Fused"), n => Assert.True(n[axis] * sign > 0, "every patch faces outward"));
    }

    [Fact]
    public void A_hidden_vertical_join_does_not_veto_the_parity_correction()
    {
        var hull = Box("Hull", 400, -200, -450, -200, inward: false);
        for (int i = 0; i < hull.Positions.Length; i += 3) hull.Positions[i] *= 20;
        var walls = Wall("Join", new (float x, float z)[] { (0, 0), (0, 10), (10, 10), (10, 0), (0, 0) }, 0, 10, 1, new[] { 1, 1, 1, 1 }, flip: false);
        var panel = Level("Join", 0, 10, 0, 10, 0, down: false);
        foreach (var p in new[] { walls, panel }) for (int i = 0; i < p.Positions.Length; i += 3)
        { float y = p.Positions[i + 1], z = p.Positions[i + 2]; p.Positions[i + 1] = -z; p.Positions[i + 2] = 300 + y; }
        var outside = Quad("Outside", -1, 11, -11, 1, 312);
        var r = GlbDisconnectedParts.FuseNodes(BuildGlb(hull, walls, panel, outside), new[] { 1, 2 }, 0.0);
        Assert.DoesNotContain(r.Details, d => d.Contains("side joins:"));
        Assert.Equal(2, r.FacesRewound);
        var faces = FusedFaces(r, "Join_Fused").Where(f => Math.Abs(f.c[2] - 300) < 1e-3).ToArray();
        Assert.Equal(2, faces.Length);
        Assert.All(faces, f => Assert.True(f.n[2] < 0));
    }

    [Fact]
    public void A_reversed_patch_in_a_plate_is_still_recoloured()
    {
        // The rule above must not shelter a genuine error: a strip of quads in one plane with one quad wound the other
        // way shows that quad's BACK to the sky, and the parity walk still turns it.
        var hull = Box("Hull", 400, -200, -50, -200, inward: false);
        var parts = new List<Part> { hull };
        for (int i = 0; i < 5; i++) parts.Add(Level("Plate", i, i + 1, 0, 1, 300, down: i == 2));   // the middle quad faces down
        var r = GlbDisconnectedParts.FuseNodes(BuildGlb(parts.ToArray()), new[] { 1, 2, 3, 4, 5 }, 0.0);
        Assert.DoesNotContain(r.Details, d => d.StartsWith("from above:", StringComparison.Ordinal));
        Assert.Equal(2, r.FacesRewound);
        Assert.All(FusedNormals(r, "Plate_Fused"), n => Assert.True(n[1] > 0, "every quad faces up"));
    }

    [Fact]
    public void An_underside_with_a_floor_close_above_and_air_beneath_is_left_facing_down()
    {
        // HMS Svea's fighting top: the flared underside of the mast top faces down, high above the belly line, with the
        // platform's floor a unit above it and the deck far beneath. The radial score calls every such face inside-out
        // (-1.00) and reversed it whole; from below the top was see-through. A ceiling close above and air beneath is
        // an underside, and it keeps its facing.
        var hull = Box("Hull", 400, -200, -450, -200, inward: false);   // the deck beneath: its top faces up, above the belly line
        var floor = Level("Top", 0, 10, 0, 10, 100, down: false);        // the platform, facing up
        var under = Level("Top", 1, 9, 1, 9, 99, down: true);            // its underside, a unit below, facing down
        var r = GlbDisconnectedParts.FuseNodes(BuildGlb(hull, floor, under), new[] { 1, 2 }, 0.0);
        string sheets = r.Details.First(d => d.StartsWith("largest islands:", StringComparison.Ordinal));
        Assert.Contains("kept (an underside: 2 of 2 down-facing faces have a ceiling 1 above and a floor 149 beneath)", sheets);
        Assert.Contains(r.Details, d => d.StartsWith("undersides: 1 down-facing sheet(s)", StringComparison.Ordinal));
        Assert.Equal(0, r.FacesRewound);
        foreach (var (c, n) in FusedFaces(r, "Top_Fused"))
            if (Math.Abs(c[1] - 99) < 1e-3) Assert.True(n[1] < 0, "the underside still faces down");
            else Assert.True(n[1] > 0, "the floor still faces up");
    }

    [Fact]
    public void A_deck_authored_facing_down_under_a_higher_deck_is_still_turned()
    {
        // The Teutonic's promenade deck (the same day's drill of the rule above): a deck wound the wrong way under a
        // higher deck also has a ceiling close above and room beneath - but the room is the hull's inside, and the ray
        // down from it lands on the BACK of the bottom plating. The distance test alone kept it down (684 faces,
        // see-through from above); the floor-beneath test turns it, as master did.
        var hull = Box("Hull", 400, -200, -450, -200, inward: false);   // the belly line and, under the deck, the hull's inside: its bottom faces down, away from the ray
        var upper = Level("Deck", 0, 10, 0, 10, -60, down: false);      // the higher deck, facing up
        var lower = Level("Deck", 1, 9, 1, 9, -62, down: true);         // the deck under it, authored facing DOWN: wrong
        var r = GlbDisconnectedParts.FuseNodes(BuildGlb(hull, upper, lower), new[] { 1, 2 }, 0.0);
        string sheets = r.Details.First(d => d.StartsWith("largest islands:", StringComparison.Ordinal));
        Assert.Contains("reversed whole (not an underside: 2 of 2 down-facing faces have the hull's inside beneath them)", sheets);
        Assert.DoesNotContain(r.Details, d => d.StartsWith("undersides:", StringComparison.Ordinal));
        Assert.Equal(2, r.FacesRewound);
        Assert.All(FusedNormals(r, "Deck_Fused"), n => Assert.True(n[1] > 0, "both decks face up"));
    }

    [Fact]
    public void A_deck_authored_facing_down_over_an_inside_out_hull_bottom_is_still_turned()
    {
        // The Teutonic's group U (the same drill): the ray down from a deck wound the wrong way lands on the hull's
        // bottom plating, and on a hull wound inside out - or on the inner skin of a double hull - that plating shows
        // its FRONT, exactly like a floor. What it cannot be is high: the hull's bottom lies below the belly line by
        // construction, the deck under a real underside far above it. The floor-beneath test alone kept 185 faces down.
        var hull = Box("Hull", 400, -200, -450, -200, inward: true);    // wound INSIDE OUT: its bottom faces up, a front face to the ray from the deck
        var upper = Level("Deck", 0, 10, 0, 10, -60, down: false);
        var lower = Level("Deck", 1, 9, 1, 9, -62, down: true);         // authored facing DOWN: wrong
        var r = GlbDisconnectedParts.FuseNodes(BuildGlb(hull, upper, lower), new[] { 1, 2 }, 0.0);
        string sheets = r.Details.First(d => d.StartsWith("largest islands:", StringComparison.Ordinal));
        Assert.Contains("reversed whole (not an underside: 2 of 2 down-facing faces have the hull's inside beneath them)", sheets);
        Assert.Equal(2, r.FacesRewound);
        Assert.All(FusedNormals(r, "Deck_Fused"), n => Assert.True(n[1] > 0, "both decks face up"));
    }

    [Fact]
    public void A_down_facing_sheet_with_nothing_beneath_it_is_not_an_underside()
    {
        // Review of PR #93, found twice independently: an empty column beneath reads as +inf, which cleared the
        // "three times as much air beneath" test for free and kept a wrongly wound sheet cantilevered past the hull
        // - and the report printed a floor distance nothing had been hit at. No floor, no underside.
        var hull = Box("Hull", 400, -200, -450, -200, inward: false);
        var roof = Level("Sponson", 300, 320, 0, 20, 100, down: false);   // the ceiling over it, well outboard of the hull
        var under = Level("Sponson", 302, 318, 2, 18, 99, down: true);    // authored facing down, and nothing at all beneath
        var r = GlbDisconnectedParts.FuseNodes(BuildGlb(hull, roof, under), new[] { 1, 2 }, 0.0);
        string sheets = r.Details.First(d => d.StartsWith("largest islands:", StringComparison.Ordinal));
        Assert.Contains("reversed whole (not an underside: 2 of 2 down-facing faces have nothing beneath them)", sheets);
        Assert.DoesNotContain("a floor", sheets);
        Assert.DoesNotContain(r.Details, d => d.StartsWith("undersides:", StringComparison.Ordinal));
        Assert.All(FusedNormals(r, "Sponson_Fused"), n => Assert.True(n[1] > 0, "turned up"));
    }

    [Fact]
    public void A_floor_doubled_by_duplication_beneath_an_underside_still_reads_as_a_floor()
    {
        // Review of PR #93: both copies of a doubled surface return the same distance, so a first-hit answer is
        // decided by whichever the column list holds first - an order that follows the file. Either copy facing the
        // ray makes it a floor. The deck here is authored twice, one face each way, and is NOT in the group.
        var hull = Box("Hull", 400, -200, -450, -200, inward: false);
        var deckUp = Level("Deck", -20, 30, -20, 30, 0, down: false);
        var deckDown = Level("Deck", -20, 30, -20, 30, 0, down: true);    // the same quad, wound the other way
        var ceiling = Level("Top", 0, 10, 0, 10, 100, down: false);
        var under = Level("Top", 1, 9, 1, 9, 99, down: true);
        var r = GlbDisconnectedParts.FuseNodes(BuildGlb(hull, deckUp, deckDown, ceiling, under), new[] { 3, 4 }, 0.0);
        string sheets = r.Details.First(d => d.StartsWith("largest islands:", StringComparison.Ordinal));
        Assert.Contains("an underside: 2 of 2 down-facing faces have a ceiling 1 above and a floor 99 beneath", sheets);
        Assert.Equal(0, r.FacesRewound);
    }

    [Fact]
    public void A_mirrored_floor_beneath_an_underside_is_read_with_the_winding_it_renders()
    {
        // Review of PR #93: an occluder node with a negative determinant draws its triangles reversed, and the gather
        // swaps their corners for exactly that reason - the occluder build did not, because until the underside rule
        // no occluder's winding was ever read. A mirrored deck beneath would report its front as a back and turn a
        // genuine underside up.
        var hull = Box("Hull", 400, -200, -450, -200, inward: false);
        var deck = Level("Deck", -20, 30, -30, 20, 0, down: false);       // authored facing UP under a MIRRORED node: the
        deck.Scale = new double[] { 1, 1, -1 };                            // transform reverses its winding, the renderer reverses the front face back, so it renders facing up
        var ceiling = Level("Top", 0, 10, 0, 10, 100, down: false);
        var under = Level("Top", 1, 9, 1, 9, 99, down: true);
        var r = GlbDisconnectedParts.FuseNodes(BuildGlb(hull, deck, ceiling, under), new[] { 2, 3 }, 0.0);
        string sheets = r.Details.First(d => d.StartsWith("largest islands:", StringComparison.Ordinal));
        Assert.Contains("an underside: 2 of 2 down-facing faces have a ceiling 1 above and a floor 99 beneath", sheets);
        Assert.Equal(0, r.FacesRewound);
    }

    [Fact]
    public void Two_undersides_are_both_kept_and_counted()
    {
        var hull = Box("Hull", 400, -200, -450, -200, inward: false);
        var ceilingA = Level("A", 0, 10, 0, 10, 100, down: false);
        var underA = Level("A", 1, 9, 1, 9, 99, down: true);
        var ceilingB = Level("B", 40, 50, 0, 10, 100, down: false);
        var underB = Level("B", 41, 49, 1, 9, 99, down: true);
        var r = GlbDisconnectedParts.FuseNodes(BuildGlb(hull, ceilingA, underA, ceilingB, underB), new[] { 1, 2, 3, 4 }, 0.0);
        Assert.Contains(r.Details, d => d.StartsWith("undersides: 2 down-facing sheet(s)", StringComparison.Ordinal));
        Assert.Equal(0, r.FacesRewound);
    }

    [Fact]
    public void A_sheet_authored_facing_down_with_only_sky_above_is_still_turned()
    {
        // The one-sidedness of the rule above: the same down-facing sheet with nothing over it is a deck wound the
        // wrong way, and the score still turns it - the underside rule needs a ceiling.
        var hull = Box("Hull", 400, -200, -450, -200, inward: false);
        var under = Level("Top", 1, 9, 1, 9, 99, down: true);
        var r = GlbDisconnectedParts.FuseNodes(BuildGlb(hull, under), new[] { 1 }, 0.0);
        string sheets = r.Details.First(d => d.StartsWith("largest islands:", StringComparison.Ordinal));
        Assert.Contains("reversed whole", sheets);
        Assert.DoesNotContain("underside", sheets);
        Assert.DoesNotContain(r.Details, d => d.StartsWith("decks wound down:", StringComparison.Ordinal));   // the score turned it; the rule for sheets the score KEEPS is not asked and does not count it
        Assert.Equal(2, r.FacesRewound);
        Assert.All(FusedNormals(r, "Top_Fused"), n => Assert.True(n[1] > 0, "turned up"));
    }

    [Fact]
    public void An_underside_that_reaches_past_its_ceiling_is_not_turned_as_a_deck_wound_down()
    {
        // The underside rule keeps a sheet when its keep votes are twice its turn votes, so up to a third of it may
        // reach past the edge of the ceiling: there the sky is over it and the deck beneath it - the picture the rule
        // for a deck wound down turns. An underside just kept is not asked again.
        var hull = Box("Hull", 400, -200, -450, -200, inward: false);
        var ceiling = Level("Top", 0, 20, 0, 10, 100, down: false);
        var parts = new List<Part> { hull, ceiling };
        for (int i = 0; i < 3; i++) parts.Add(Level("Under", 10 * i, 10 * i + 10, 1, 9, 99, down: true));   // x 0..30: the last plate lies past the ceiling
        var r = GlbDisconnectedParts.FuseNodes(BuildGlb(parts.ToArray()), new[] { 2, 3, 4 }, 0.0);
        string sheets = r.Details.First(d => d.StartsWith("largest islands:", StringComparison.Ordinal));
        Assert.Contains("kept (an underside: 4 of 6 down-facing faces have a ceiling 1 above and a floor 149 beneath)", sheets);
        Assert.DoesNotContain(r.Details, d => d.StartsWith("decks wound down:", StringComparison.Ordinal));
        Assert.Equal(0, r.FacesRewound);
        Assert.All(FusedNormals(r, "Under_Fused"), n => Assert.True(n[1] < 0, "still facing down"));
    }

    [Fact]
    public void An_open_well_that_shows_its_floor_to_the_sky_is_not_reversed_by_its_volume()
    {
        // The Wespe's stern companionway: four walls facing into the well and a floor facing up, open at the top - as
        // the source has it, and as a well is seen. Its cones about its own centroid all point inward (volume
        // agreement -1.00), so the volume rule reversed it whole: walls into the deck, floor down, the stairs visible
        // through the wall. Seen from above it shows its floor and no backs; the reversal is vetoed.
        var hull = Box("Hull", 400, -200, -450, -200, inward: false);   // the frame BENEATH: the floor sees the sky and has the hull below it
        var walls = Wall("Well", new (float x, float z)[] { (0f, 0f), (0f, 10f), (10f, 10f), (10f, 0f), (0f, 0f) }, 0, 10, 1, new[] { 1, 1, 1, 1 }, flip: true);   // facing IN
        var floor = Level("Well", 0, 10, 0, 10, 0, down: false);
        var r = GlbDisconnectedParts.FuseNodes(BuildGlb(hull, walls, floor), new[] { 1, 2 }, 0.0);
        string sheets = r.Details.First(d => d.StartsWith("largest islands:", StringComparison.Ordinal));
        Assert.Contains("volume agreement -1.00", sheets);
        Assert.Contains("kept (seen from above it shows 2 up-facing faces and 0 backs: a reversal would turn them down)", sheets);
        Assert.Contains(r.Details, d => d.Contains("1 reversal(s) of an open sheet vetoed"));
        Assert.Equal(0, r.FacesRewound);
        foreach (var (c, n) in FusedFaces(r, "Well_Fused"))
        {
            if (Math.Abs(c[1]) < 1e-3) Assert.True(n[1] > 0, "the floor still faces up");
            else Assert.True(n[0] * (c[0] - 5) + n[2] * (c[2] - 5) < 0, "the wall at " + c[0] + "," + c[2] + " still faces into the well");
        }
    }

    [Fact]
    public void A_join_minority_kept_by_the_view_from_above_is_not_turned_when_its_sheet_is_reversed()
    {
        // The Teutonic's group T: a 144-face sheet whose parity minority was kept (32 up-facing faces to the sky), then
        // reversed whole by the direction pass, which turned the kept faces down. Here: four walls facing IN (an
        // inside-out box the volume rule reverses) and a lip at the top of one wall extending inward and facing up -
        // inconsistent with the inward wall, so the parity minority, and shown to the sky, so kept. The reversal turns
        // the walls out and leaves the lip up.
        var hull = Box("Hull", 400, -200, -450, -200, inward: false);   // the frame beneath
        var walls = Wall("Tub", new (float x, float z)[] { (0f, 0f), (0f, 10f), (10f, 10f), (10f, 0f), (0f, 0f) }, 0, 10, 1, new[] { 1, 1, 1, 1 }, flip: true);   // facing IN
        var lip = Level("Tub", 0, 2, 0, 10, 10, down: false);           // at the top of the x = 0 wall, extending inward, facing up
        var r = GlbDisconnectedParts.FuseNodes(BuildGlb(hull, walls, lip), new[] { 1, 2 }, 0.0);
        string sheets = r.Details.First(d => d.StartsWith("largest islands:", StringComparison.Ordinal));
        Assert.Contains("seen from above the minority shows its front (2 up-facing exposed, 0 down-facing)", sheets);
        Assert.Contains("reversed whole", sheets);
        foreach (var (c, n) in FusedFaces(r, "Tub_Fused"))
        {
            if (Math.Abs(c[1] - 10) < 1e-3) Assert.True(n[1] > 0, "the lip still faces up");
            else Assert.True(n[0] * (c[0] - 5) + n[2] * (c[2] - 5) > 0, "the wall at " + c[0] + "," + c[2] + " now faces out");
        }
    }

    [Fact]
    public void A_welded_face_is_not_shaded_by_its_own_pre_weld_copy()
    {
        // Review of PR #83, P2: the occluders were read from the file at their authored positions while the faces
        // were asked at their WELDED positions, so a weld that moved a face left its pre-weld copy above it, shading
        // it. The well again, its floor 0.005 above the walls' feet under a 0.01 weld: the seam welds halfway, the
        // whole floor moves down 0.0025, and its own authored quad then sat above its welded centroid - "not
        // exposed", no veto, the well reversed. The group's own faces now come from the welded geometry.
        var hull = Box("Hull", 400, -200, -450, -200, inward: false);
        var walls = Wall("Well", new (float x, float z)[] { (0f, 0f), (0f, 10f), (10f, 10f), (10f, 0f), (0f, 0f) }, 0, 10, 1, new[] { 1, 1, 1, 1 }, flip: true);   // facing IN
        var floor = Level("Well", 0, 10, 0, 10, 0.005f, down: false);
        var r = GlbDisconnectedParts.FuseNodes(BuildGlb(hull, walls, floor), new[] { 1, 2 }, 0.001);   // weld 0.01 of a 10-unit group
        string sheets = r.Details.First(d => d.StartsWith("largest islands:", StringComparison.Ordinal));
        Assert.Contains("a reversal would turn them down", sheets);
        Assert.All(FusedFaces(r, "Well_Fused").Where(fc => fc.c[1] < 0.5), fc => Assert.True(fc.n[1] > 0, "the floor still faces up"));
    }

    // The Wespe's davits: a deck of three quads with a plate rising from its middle edge, sharing vertices (no seam to
    // tear at, one island). The mirror side, x < 0, is passed in as separate parts.
    static Part WeldedDeckWithDavit(string name) => new Part { Name = name, Positions = new float[] {
            0, 0, 0,  10, 0, 0,  10, 0, 10,  0, 0, 10,  10, 0, 20,  0, 0, 20,  10, 0, 30,  0, 0, 30,   // the deck, x 0..10, z 0..30
            10, 10, 10,  10, 10, 20 },                                                                  // the davit, sharing vertices 2 and 4
        Indices = new[] { 0, 2, 1,  0, 3, 2,  3, 4, 2,  3, 5, 4,  5, 6, 4,  5, 7, 6,   2, 4, 9,  2, 9, 8 } };
    static readonly float[] MirrorDeck = { 0, 0, 0,  -10, 0, 0,  -10, 0, 10,  0, 0, 10,  -10, 0, 20,  0, 0, 20,  -10, 0, 30,  0, 0, 30 };
    static readonly int[] MirrorDeckIdx = { 0, 1, 2,  0, 2, 3,  3, 2, 4,  3, 4, 5,  5, 4, 6,  5, 6, 7 };
    static Part MirrorDavit() => new Part { Name = "DavitM", Positions = new float[] { -10, 0, 10,  -10, 0, 20,  -10, 10, 10,  -10, 10, 20 }, Indices = new[] { 0, 1, 3,  0, 3, 2 } };

    [Fact]
    public void Tear_cuts_a_welded_part_where_its_mirror_side_is_separate_parts()
    {
        // the mirror side as two parts, deck and davit: the welded part is cut into the same two, through the shared vertices
        var deckMirror = new Part { Name = "DeckM", Positions = MirrorDeck, Indices = MirrorDeckIdx };
        var r = GlbDisconnectedParts.Tear(BuildGlb(WeldedDeckWithDavit("Deck"), deckMirror, MirrorDavit()), new HashSet<int> { 0 }, 0);
        Assert.Equal(1, r.NodesSplit); Assert.Equal(2, r.ChildPartsCreated);
        Assert.Contains(r.Details, d => d.StartsWith("tear 'DeckMesh': 1 island(s), 1 cut by the mirror into 2 piece(s) (8 of 8 faces named by another island", StringComparison.Ordinal));
        // without a mirror side, nothing comes apart
        Assert.False(GlbDisconnectedParts.Tear(BuildGlb(WeldedDeckWithDavit("Deck")), new HashSet<int> { 0 }, 0).Changed);
    }

    // LINES BESIDE TRIANGLES (2026-12-19, review of PR #394): the torn part and both parts of its mirror side each carry a
    // LINES primitive, before or after the triangles. The mirror cut reads primitives[k] for a component's triangles
    // (TearComponents, BuildTearTemplates): it must cut the same two pieces, face for face, as without the lines - and
    // the mirror parts, refused whole before, must still serve as the other side.
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void Tear_cuts_a_part_with_lines_beside_its_triangles_as_it_cuts_it_without_them(bool linesFirst)
    {
        var deckMirror = new Part { Name = "DeckM", Positions = MirrorDeck, Indices = MirrorDeckIdx };
        byte[] plain = BuildGlb(WeldedDeckWithDavit("Deck"), deckMirror, MirrorDavit());
        var d = RvOpen(plain);
        foreach (JObject mesh in d.Meshes)
        {
            var primitives = (JArray)mesh["primitives"]; var lines = (JObject)primitives[0].DeepClone(); lines["mode"] = 1;
            if (linesFirst) primitives.Insert(0, lines); else primitives.Add(lines);
        }
        byte[] mixed = d.Write();
        Assert.All(GlbDisconnectedParts.Analyze(mixed), p => Assert.Equal((null, 1), (p.Blocked, p.LoosePrimitives)));
        var want = GlbDisconnectedParts.Tear(plain, new HashSet<int> { 0 }, 0); var got = GlbDisconnectedParts.Tear(mixed, new HashSet<int> { 0 }, 0);
        Assert.Equal((1, 2), (want.NodesSplit, want.ChildPartsCreated));
        Assert.Equal((want.NodesSplit, want.ChildPartsCreated, want.SourceTriangles, want.OutputTriangles), (got.NodesSplit, got.ChildPartsCreated, got.SourceTriangles, got.OutputTriangles));
        Assert.Equal(want.Details.Single(x => x.StartsWith("tear ", StringComparison.Ordinal)), got.Details.Single(x => x.StartsWith("tear ", StringComparison.Ordinal)));
        Assert.Contains("Deck: 1 point/line primitive left out (not triangles: nothing draws it)", got.Details);
        List<string> Pieces(byte[] glb) => GlbDisconnectedParts.ExtractAll(glb).Where(g => g.NodeName.StartsWith("Deck_Part_", StringComparison.Ordinal))
            .Select(g => g.NodeName + " | " + string.Join(" ", g.Triangles.Select(v => g.Positions[3 * v] + "," + g.Positions[3 * v + 1] + "," + g.Positions[3 * v + 2]))).ToList();
        Assert.Equal(2, Pieces(want.Bytes).Count);
        Assert.Equal(Pieces(want.Bytes), Pieces(got.Bytes));
        // the pieces are triangles only; the mirror parts, which nothing rebuilt, keep their lines
        var root = Read(got.Bytes).Root; var nodes = (JArray)root["nodes"];
        foreach (JObject node in nodes.OfType<JObject>().Where(n => n["mesh"] != null))
        {
            var modes = ((JArray)root["meshes"][node.Value<int>("mesh")]["primitives"]).Select(p => (int?)p["mode"] ?? 4).ToList();
            if (((string)node["name"]).StartsWith("Deck_Part_", StringComparison.Ordinal)) Assert.Equal(new[] { 4 }, modes);
            else Assert.Equal(linesFirst ? new[] { 1, 4 } : new[] { 4, 1 }, modes);
        }
    }

    [Fact]
    public void Tear_does_not_cut_where_the_mirror_side_is_welded_too()
    {
        // the mirror side as ONE welded part (deck and davit sharing vertices, one island): every face mirrors onto the
        // same island, and Tear is Split - one island, nothing to do
        var mirror = new Part { Name = "DeckM", Positions = new float[] {
            0, 0, 0,  -10, 0, 0,  -10, 0, 10,  0, 0, 10,  -10, 0, 20,  0, 0, 20,  -10, 0, 30,  0, 0, 30,  -10, 10, 10,  -10, 10, 20 },
            Indices = new[] { 0, 1, 2,  0, 2, 3,  3, 2, 4,  3, 4, 5,  5, 4, 6,  5, 6, 7,   2, 9, 4,  2, 8, 9 } };
        Assert.False(GlbDisconnectedParts.Tear(BuildGlb(WeldedDeckWithDavit("Deck"), mirror), new HashSet<int> { 0 }, 0).Changed);
    }

    [Fact]
    public void Tear_keeps_the_islands_of_the_part_and_adds_only_the_mirror_cut()
    {
        // the welded deck-with-davit plus a separate island (a hatch cover above the deck) in ONE part, and the mirror
        // side as deck + davit: three pieces - the two islands as Split would make them, and the davit cut off
        var welded = WeldedDeckWithDavit("Deck");
        var P = welded.Positions.Concat(new float[] { 2, 5, 2,  8, 5, 2,  8, 5, 8,  2, 5, 8 }).ToArray();
        var I = welded.Indices.Concat(new[] { 10, 12, 11,  10, 13, 12 }).ToArray();
        var twoIslands = new Part { Name = "Deck", Positions = P, Indices = I };
        var deckMirror = new Part { Name = "DeckM", Positions = MirrorDeck, Indices = MirrorDeckIdx };
        var r = GlbDisconnectedParts.Tear(BuildGlb(twoIslands, deckMirror, MirrorDavit()), new HashSet<int> { 0 }, 0);
        Assert.Equal(3, r.ChildPartsCreated);
        // and Split alone makes two
        Assert.Equal(2, GlbDisconnectedParts.Split(BuildGlb(twoIslands, deckMirror, MirrorDavit()), new HashSet<int> { 0 }, 0).ChildPartsCreated);
    }

    [Fact]
    public void Every_part_leaves_the_cutter_with_a_unique_name()
    {
        // three parts, two of them "Deck": the first keeps its name, the second becomes Deck_2 (no collision with the
        // existing Deck_2 either), the Mast is untouched; a file already unique is left alone
        var glb = BuildGlb(Level("Deck", 0, 1, 0, 1, 0, false), Level("Mast", 0, 1, 0, 1, 1, false), Level("Deck", 0, 1, 0, 1, 2, false), Level("Deck_2", 0, 1, 0, 1, 3, false));
        var r = GlbDisconnectedParts.UniqueNodeNames(glb);
        Assert.True(r.Changed);
        Assert.Equal(1, r.NodesSplit);
        Assert.Contains(r.Details, d => d.StartsWith("Renamed 1 part(s) to unique names: Deck -> Deck_3", StringComparison.Ordinal));
        var names = GlbDisconnectedParts.Analyze(r.Bytes).Select(p => p.NodeName).ToList();
        Assert.Equal(new[] { "Deck", "Mast", "Deck_3", "Deck_2" }, names);
        Assert.False(GlbDisconnectedParts.UniqueNodeNames(r.Bytes).Changed);
    }

    [Fact]
    public void A_deck_authored_facing_down_below_the_belly_line_is_turned_up()
    {
        // The Bomb Ketch's brig (2026-12-01, user: "the deck has become transparent"): the weather deck is authored
        // facing DOWN under double-sided materials, and it lies at 4.51, BELOW a belly line at 7.45 - so the radial
        // score reads "pointing away from the belly" (+0.90) and kept it: 991 of the fused ship's 1,292 see-through
        // cells from above (a grid of 0.25). Until then this very fixture asserted the opposite ("left to the
        // evidence", after the frigate's down-facing plates), on the reading that there was no evidence either way.
        // There is: the sheet's backs lie open to the sky and the hull's bottom lies beneath them.
        var deck = Level("Deck", 2, 18, 1, 5, 0.5f, down: true);
        var r = GlbDisconnectedParts.FuseNodes(BuildGlb(ShipWithSails(deck)), new[] { 0 }, 0.0);
        string sheets = r.Details.First(d => d.StartsWith("largest islands:", StringComparison.Ordinal));
        Assert.Contains("inside-out score +", sheets);   // the score alone would keep it: that is the case under test
        Assert.Contains("reversed whole (a deck wound down: 2 of 2 down-facing faces, 100% of that surface, lie open to the sky with the model beneath them)", sheets);
        Assert.Contains(r.Details, d => d.StartsWith("decks wound down: 1 level sheet(s) facing down were turned up", StringComparison.Ordinal));
        Assert.Equal(2, r.FacesRewound);
        Assert.All(FusedNormals(r, "Deck_Fused"), n => Assert.True(n[1] > 0, "turned up"));
    }

    [Fact]
    public void A_down_facing_sheet_with_a_deck_over_it_is_not_asked_the_sky()
    {
        // Covered is no evidence: a lining under the deck faces down below the belly line with the hull's bottom beneath
        // it, exactly as the deck above does - but nothing of it lies open to the sky, so nothing votes and the score
        // keeps it, as before. Bottom plating under its decks is the same case.
        var deck = Level("Deck", 0, 20, 0, 6, 0.5f, down: false);
        var lining = Level("Lining", 2, 18, 1, 5, -1f, down: true);
        var r = GlbDisconnectedParts.FuseNodes(BuildGlb(ShipWithSails(deck).Concat(new[] { lining }).ToArray()), new[] { 3 }, 0.0);
        Assert.DoesNotContain(r.Details, d => d.StartsWith("decks wound down:", StringComparison.Ordinal));
        Assert.Equal(0, r.FacesRewound);
        Assert.All(FusedNormals(r, "Lining_Fused"), n => Assert.True(n[1] < 0, "still facing down"));
    }

    [Fact]
    public void The_down_copy_of_a_doubled_deck_is_not_a_deck_wound_down()
    {
        // HMS Roberts (the first cut of the rule, fused over the user's ships): a plate authored twice, once each way,
        // is two-sided by duplication. Its down copy has "the sky over it" only because a coincident twin is no occluder
        // to the column, and the hull beneath it; the twin already shows the sky a front, and the twins keep their
        // authored winding whatever a pass decides. Eighteen sheets of nothing but such copies read as decks wound
        // down and were reported turned. The copy lies on a front: it does not vote.
        var up = Level("Deck", 2, 18, 1, 5, 0.5f, down: false);
        var down = Level("Deck", 2, 18, 1, 5, 0.5f, down: true);
        var r = GlbDisconnectedParts.FuseNodes(BuildGlb(ShipWithSails(up).Concat(new[] { down }).ToArray()), new[] { 0, 3 }, 0.0);
        Assert.Contains(r.Details, d => d.StartsWith("twins: 2 face(s) coincide with another face wound the other way", StringComparison.Ordinal));
        Assert.DoesNotContain(r.Details, d => d.StartsWith("decks wound down:", StringComparison.Ordinal));
        Assert.DoesNotContain(r.Details, d => d.Contains("had been turned by the winding passes"));
        Assert.Equal(0, r.FacesRewound);
        Assert.DoesNotContain("a deck wound down", r.Details.First(d => d.StartsWith("largest islands:", StringComparison.Ordinal)));
        // ...and what is written is the up copy alone: the hidden-twin pass leaves the down copy out, as it did before
        Assert.Contains(r.Details, d => d.StartsWith("hidden twins: 2 face(s) lay exactly on a face wound the other way", StringComparison.Ordinal));
        var normals = FusedNormals(r, "Deck_Fused");
        Assert.Equal(2, normals.Count); Assert.All(normals, n => Assert.True(n[1] > 0, "the up copy"));
    }

    [Theory]
    [InlineData(5f, 0.0)]       // the plate wholly on the deck (HMS Roberts' case): the first push turned it and the hidden-twin pass undid that
    [InlineData(6.01f, 0.0)]    // 0.01 past the deck's edge: that pass did NOT undo it, and both came out facing the sky in one plane
    [InlineData(5f, 0.001)]     // any non-zero weld: that pass does not run at all
    public void A_down_facing_plate_lying_in_the_plane_of_an_up_facing_deck_is_not_open_to_the_sky(float plateEdge, double weld)
    {
        // Review of the first push of PR #330 (a reviewer's fixtures, run with the rule on and off). A plate facing down in
        // the plane of a larger deck facing up shares no corners with it, so it is no twin to the split, and the deck -
        // nearer than the column's skin - is no occluder to it: it read as open to the sky and was turned. The rule now
        // asks whether the face lies on a front, and such a face does not vote. The output is the rule-off output in all
        // three rows: the deck alone at weld 0 (the hidden-twin pass leaves the plate out), deck and plate back to back
        // where that pass does not run.
        var up = Level("Deck", 0, 20, 0, 6, 0.5f, down: false);
        var down = Level("Deck", 2, 18, 1, plateEdge, 0.5f, down: true);
        var r = GlbDisconnectedParts.FuseNodes(BuildGlb(ShipWithSails(up).Concat(new[] { down }).ToArray()), new[] { 0, 3 }, weld);
        Assert.DoesNotContain(r.Details, d => d.StartsWith("twins: 2 face(s) coincide", StringComparison.Ordinal));   // the fixture's point: these are NOT twins to the split
        Assert.DoesNotContain("a deck wound down", string.Join("\n", r.IslandLines));
        Assert.DoesNotContain(r.Details, d => d.StartsWith("decks wound down:", StringComparison.Ordinal));
        Assert.DoesNotContain(r.Details, d => d.Contains("the winding passes had turned"));
        Assert.Equal(0, r.FacesRewound);
        var normals = FusedNormals(r, "Deck_Fused");
        Assert.Equal(2, normals.Count(n => n[1] > 0));                    // the deck
        Assert.Equal(weld > 0 ? 2 : 0, normals.Count(n => n[1] < 0));     // the plate: left out by the hidden-twin pass at weld 0, kept facing down without it
    }

    [Fact]
    public void A_down_facing_plate_lying_on_the_deck_of_another_fuse_group_is_not_turned_onto_it()
    {
        // The same pair in two groups (the same review): the hidden-twin pass knows a group's own faces only, so nothing
        // undid the turn and two parts faced the sky in one plane. The question is asked of the whole file.
        byte[] src = BuildGlb(Level("Plate", 2, 18, 1, 5, 0.5f, down: true), Level("ShipDeck", 0, 20, 0, 6, 0.5f, down: false),
            Level("Bottom", 0, 20, 0, 6, -5f, down: true), Quad("Sail", 0, 20, 5, 40, 0));
        byte[] bytes = GlbDisconnectedParts.FuseGroups(src, new List<GlbDisconnectedParts.FuseJob> {
            new GlbDisconnectedParts.FuseJob { NodeIndices = new[] { 0 }, Name = "Fused_A" },
            new GlbDisconnectedParts.FuseJob { NodeIndices = new[] { 1 }, Name = "Fused_B" } }, 0.0, out var results);
        Assert.DoesNotContain(results[0].Details, d => d.StartsWith("decks wound down:", StringComparison.Ordinal));
        var g = Read(bytes);
        Assert.All(FaceNormals(g, (JObject)g.Primitives(g.Node("Fused_A"))[0]), n => Assert.True(n[1] < 0, "the plate still faces down"));
        Assert.All(FaceNormals(g, (JObject)g.Primitives(g.Node("Fused_B"))[0]), n => Assert.True(n[1] > 0, "the deck faces up"));
    }

    [Fact]
    public void The_faces_of_a_deck_wound_down_that_lie_on_a_front_are_not_turned_with_it()
    {
        // Four plates in a row, one sheet, wound down over the bottom; an up-facing patch of the same group lies in their
        // plane under the second (larger than it, so no corner is shared). Three plates are open to the sky: the sheet is
        // a deck wound down and is turned. The second plate lies on a front and keeps its winding - turned with the
        // sheet it would lie on the patch facing the same way. At a non-zero weld, where no later pass tidies the pair.
        var parts = new List<Part>();
        for (int i = 0; i < 4; i++) parts.Add(Level("Deck", 10 * i, 10 * i + 10, 1, 5, 0.5f, down: true));
        parts.Add(Level("Deck", 9, 21, 0.5f, 5.5f, 0.5f, down: false));
        parts.Add(Level("Bottom", 0, 40, 0, 6, -5f, down: true));
        parts.Add(Quad("Sail", 0, 20, 5, 40, 0));
        var r = GlbDisconnectedParts.FuseNodes(BuildGlb(parts.ToArray()), new[] { 0, 1, 2, 3, 4 }, 0.0005);
        Assert.Contains("reversed whole (a deck wound down: 6 of 8 down-facing faces, 75% of that surface, lie open to the sky with the model beneath them)", string.Join("\n", r.IslandLines));
        Assert.Contains(r.Details, d => d.StartsWith("decks wound down: 1 level sheet(s)", StringComparison.Ordinal));
        var faces = FusedFaces(r, "Deck_Fused");
        Assert.Equal(10, faces.Count);
        var stillDown = faces.Where(fc => fc.n[1] < 0).ToList();
        Assert.Equal(2, stillDown.Count);                                             // the second plate, as authored
        Assert.All(stillDown, fc => Assert.True(fc.c[0] > 10 && fc.c[0] < 20, "the plate on the patch, at x " + fc.c[0]));
        Assert.Equal(6, r.FacesRewound);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void A_coplanar_back_face_under_cover_keeps_its_winding_when_the_rest_of_its_deck_turns(bool patchInGroup)
    {
        // The middle plate lies on an up-facing patch AND under a ceiling. Three other plates vote to turn the sheet;
        // being covered must not stop the middle plate from keeping its back-to-back winding with the patch.
        var parts = new List<Part>();
        for (int i = 0; i < 4; i++) parts.Add(Level("Deck", 10 * i, 10 * i + 10, 1, 5, 0.5f, down: true));
        parts.Add(Level("Deck", 9, 21, 0.5f, 5.5f, 0.5f, down: false));
        parts.Add(Level("Ceiling", 9, 21, 0.5f, 5.5f, 2f, down: false));
        parts.Add(Level("Bottom", 0, 40, 0, 6, -5f, down: true));
        parts.Add(Quad("Sail", 0, 20, 5, 40, 0));
        var r = GlbDisconnectedParts.FuseNodes(BuildGlb(parts.ToArray()), Enumerable.Range(0, patchInGroup ? 5 : 4).ToArray(), 0.0005);
        Assert.Contains(r.Details, d => d.StartsWith("decks wound down: 1", StringComparison.Ordinal));
        var down = FusedFaces(r, "Deck_Fused").Where(f => f.n[1] < 0).ToList();
        Assert.Equal(2, down.Count);
        Assert.All(down, f => Assert.InRange(f.c[0], 10.0, 20.0));
        Assert.Equal(6, r.FacesRewound);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void A_ceiling_far_over_a_covered_face_is_not_the_front_it_lies_on(bool ceilingInGroup)
    {
        // The ceiling reaches over the third plate too, which lies on nothing. The ray that asks for a front ends a
        // hair over the face's plane, in the tree of the group's own faces as in the tree of the rest of the file:
        // the third plate turns with its sheet, and only the plate on the patch keeps its winding.
        var parts = new List<Part>();
        for (int i = 0; i < 4; i++) parts.Add(Level("Deck", 10 * i, 10 * i + 10, 1, 5, 0.5f, down: true));
        parts.Add(Level("Deck", 9, 21, 0.5f, 5.5f, 0.5f, down: false));
        parts.Add(Level("Deck", 9, 31, 0.5f, 5.5f, 2f, down: false));
        parts.Add(Level("Bottom", 0, 40, 0, 6, -5f, down: true));
        parts.Add(Quad("Sail", 0, 20, 5, 40, 0));
        var r = GlbDisconnectedParts.FuseNodes(BuildGlb(parts.ToArray()), Enumerable.Range(0, ceilingInGroup ? 6 : 5).ToArray(), 0.0005);
        Assert.Contains(r.Details, d => d.StartsWith("decks wound down: 1", StringComparison.Ordinal));
        var down = FusedFaces(r, "Deck_Fused").Where(f => f.n[1] < 0).ToList();
        Assert.Equal(2, down.Count);
        Assert.All(down, f => Assert.InRange(f.c[0], 10.0, 20.0));
        Assert.Equal(6, r.FacesRewound);
    }

    [Theory]
    [InlineData("BLEND", false)]
    [InlineData("BLEND", true)]
    [InlineData("MASK", false)]
    [InlineData("MASK", true)]
    public void A_transparent_coplanar_patch_does_not_hide_a_deck_in_either_fuse_group(string alphaMode, bool patchInGroup)
    {
        var deck = Level("Deck", 2, 18, 1, 5, 0.5f, down: true);
        var patch = Level("Patch", 0, 20, 0, 6, 0.5f, down: false); patch.Material = 0;
        var parts = ShipWithSails(deck).Concat(new[] { patch }).ToArray();
        var source = Read(BuildGlb(parts));
        source.Root["materials"][0]["alphaMode"] = alphaMode;
        byte[] bytes = WriteGlb(source.Root, source.Bin);
        var r = GlbDisconnectedParts.FuseNodes(bytes, patchInGroup ? new[] { 0, 3 } : new[] { 0 }, 0.0005);
        Assert.Contains(r.Details, d => d.StartsWith("decks wound down: 1", StringComparison.Ordinal));
        Assert.All(FusedNormals(r, "Deck_Fused"), n => Assert.True(n[1] > 0, "an alpha-tested or blended patch cannot supply an opaque deck front"));
        Assert.Equal(2, r.FacesRewound);
    }

    [Fact]
    public void A_sloping_rim_on_a_front_keeps_its_winding_without_voting_on_the_deck()
    {
        var deck = Level("Deck", 0, 10, 1, 5, 0.5f, down: true);
        // The rim's downward normal is only 0.316 of its length: it does not vote, but it still lies back-to-back
        // on a front. Its small area leaves the deck sheet level enough to turn.
        var rim = new Part { Name = "Rim", Positions = new float[] { 10, 0.5f, 1, 10.01f, 0.53f, 1, 10.01f, 0.53f, 5, 10, 0.5f, 5 },
            Indices = new[] { 0, 1, 2, 0, 2, 3 } };
        var patch = new Part { Name = "Patch", Positions = new float[] { 9.999f, 0.497f, 0.5f, 10.011f, 0.533f, 0.5f, 10.011f, 0.533f, 5.5f, 9.999f, 0.497f, 5.5f },
            Indices = new[] { 0, 2, 1, 0, 3, 2 } };
        var parts = ShipWithSails(deck).Concat(new[] { rim, patch }).ToArray();
        var r = GlbDisconnectedParts.FuseNodes(BuildGlb(parts), new[] { 0, 3 }, 0.0005);
        Assert.True(r.Details.Any(d => d.StartsWith("decks wound down: 1", StringComparison.Ordinal)), string.Join("\n", r.Details));
        var faces = FusedFaces(r, "Deck_Fused");
        Assert.Equal(2, faces.Count(f => f.n[1] < 0));
        Assert.Equal(2, r.FacesRewound);
    }

    [Fact]
    public void The_underside_of_a_slab_is_not_turned_for_the_plate_that_reaches_past_its_top()
    {
        // The Steam Frigate (an earlier cut of the rule, fused over the user's ships): a 40-face underside, 12 of its faces with the slab's top a hair
        // above them, was turned whole on ONE face past the edge - the rest was "covered" and kept out of the vote. A twin
        // BEHIND a face is what an outward face has: it votes to keep. Four plates in a row at 0.5, facing down: one under
        // the slab's top (0.1 above, in the group), two under a higher deck (covered, no vote), one open to the sky over
        // the bottom - a quarter of the surface, so the share alone would let it turn. 40 to turn against 40 to keep.
        var parts = new List<Part>();
        for (int i = 0; i < 4; i++) parts.Add(Level("Slab", 10 * i, 10 * i + 10, 1, 5, 0.5f, down: true));
        parts.Add(Level("Slab", 0, 10, 1, 5, 0.6f, down: false));              // the slab's top over the first
        parts.Add(Level("Deck", 10, 30, 0, 6, 3f, down: false));               // a deck over the next two, not in the group
        parts.Add(Level("Bottom", 0, 40, 0, 6, -5f, down: true));
        parts.Add(Quad("Sail", 0, 20, 5, 40, 0));
        var r = GlbDisconnectedParts.FuseNodes(BuildGlb(parts.ToArray()), Enumerable.Range(0, 5).ToArray(), 0.0);
        string under = r.IslandLines.Single(l => l.StartsWith("8 faces", StringComparison.Ordinal));
        Assert.Contains("double skin 25% twinned (0 twin in front / 2 behind", under);   // short of half: not a double skin to the rule further up
        Assert.DoesNotContain("a deck wound down", under);
        Assert.DoesNotContain(r.Details, d => d.StartsWith("decks wound down:", StringComparison.Ordinal));
        Assert.Equal(0, r.FacesRewound);
        foreach (var (c, n) in FusedFaces(r, "Slab_Fused"))
            if (c[1] < 0.55) Assert.True(n[1] < 0, "the underside still faces down"); else Assert.True(n[1] > 0, "the top still faces up");
    }

    [Theory]
    [InlineData(4, null)]                                   // one plate of five open: a fifth, kept
    [InlineData(3, "2 of 8 down-facing faces, 25%")]        // one of four: a quarter, turned
    public void A_sheet_is_turned_only_when_a_quarter_of_its_down_facing_surface_is_open(int covered, string turned)
    {
        // Review of the first push (the reviewer's slabs): covered faces do not vote, so with nothing voting to keep one
        // open face turned a hundred covered ones - the underside of a slab whose top lies beyond the twin reach or in
        // another group - and where the slab's edge band was in the sheet, the band came out facing inward. The open
        // surface must be a real part of the sheet. Here: plates in a row under a deck of another part, the last one past
        // its edge and open to the sky over the bottom.
        var parts = new List<Part>();
        for (int i = 0; i <= covered; i++) parts.Add(Level("Under", 10 * i, 10 * i + 10, 1, 5, 0.5f, down: true));
        parts.Add(Level("Deck", 0, 10 * covered, 0, 6, 3f, down: false));
        parts.Add(Level("Bottom", 0, 10 * covered + 10, 0, 6, -5f, down: true));
        parts.Add(Quad("Sail", 0, 20, 5, 40, 0));
        var r = GlbDisconnectedParts.FuseNodes(BuildGlb(parts.ToArray()), Enumerable.Range(0, covered + 1).ToArray(), 0.0);
        string sheets = string.Join("\n", r.IslandLines);
        if (turned != null)
        {
            Assert.Contains("reversed whole (a deck wound down: " + turned + " of that surface, lie open to the sky with the model beneath them)", sheets);
            Assert.All(FusedNormals(r, "Under_Fused"), n => Assert.True(n[1] > 0, "turned up"));
        }
        else
        {
            Assert.DoesNotContain("a deck wound down", sheets);
            Assert.Equal(0, r.FacesRewound);
            Assert.All(FusedNormals(r, "Under_Fused"), n => Assert.True(n[1] < 0, "still facing down"));
        }
    }

    [Fact]
    public void A_deck_wound_down_is_judged_by_its_surface_not_by_the_face_count_of_a_finely_cut_ledge()
    {
        // The veto "seen from above it shows more fronts than backs" counts FACES, three to one. A deck wound down (two
        // faces, 64 of surface) with a low riser along one edge and a narrow ledge on top of it facing up, cut into six
        // faces (3.2 of surface): six fronts against two backs, and the veto took back the turn the deck rule had just
        // made - while the sheet stood in the count as turned (the same review, the report only). The rule has already
        // asked the view from above, by area; that veto is for the reversals of the volume and the score.
        float[] ry = { 0.5f, 0.5667f, 0.6333f, 0.7f }, lz = { 1f, 1.0667f, 1.1333f, 1.2f };
        var P = new List<float> { 2, 0.5f, 5,  18, 0.5f, 5,  18, 0.5f, 1,  2, 0.5f, 1 };   // the plate: A B C D
        for (int k = 1; k <= 3; k++) P.AddRange(new[] { 2f, ry[k], 1f,  18f, ry[k], 1f });   // the riser's rows above D-C: left, right
        for (int j = 1; j <= 3; j++) P.AddRange(new[] { 2f, 0.7f, lz[j],  18f, 0.7f, lz[j] });   // the ledge's rows inboard of the riser's top
        var I = new List<int> { 3, 2, 1,  3, 1, 0 };                                          // the plate, facing down
        int[] rl = { 3, 4, 6, 8 }, rr = { 2, 5, 7, 9 }, nl = { 8, 10, 12, 14 }, nr = { 9, 11, 13, 15 };
        for (int k = 0; k < 3; k++) I.AddRange(new[] { rr[k], rl[k], rl[k + 1],  rr[k], rl[k + 1], rr[k + 1] });   // the riser, facing outboard (-z)
        for (int j = 0; j < 3; j++) I.AddRange(new[] { nr[j], nl[j], nl[j + 1],  nr[j], nl[j + 1], nr[j + 1] });   // the ledge, facing up
        var deck = new Part { Name = "Deck", Positions = P.ToArray(), Indices = I.ToArray() };
        var r = GlbDisconnectedParts.FuseNodes(BuildGlb(ShipWithSails(deck)), new[] { 0 }, 0.0);
        string sheet = r.IslandLines.Single(l => l.StartsWith("14 faces", StringComparison.Ordinal));   // plate, riser and ledge are one sheet
        Assert.Contains("reversed whole (a deck wound down: 2 of 2 down-facing faces, 100% of that surface, lie open to the sky with the model beneath them)", sheet);
        Assert.DoesNotContain("seen from above it shows", sheet);
        Assert.Contains(r.Details, d => d.StartsWith("decks wound down: 1 level sheet(s)", StringComparison.Ordinal));
        Assert.Equal(14, r.FacesRewound);
        foreach (var (c, n) in FusedFaces(r, "Deck_Fused"))
            if (Math.Abs(c[1] - 0.5) < 1e-3) Assert.True(n[1] > 0, "the plate faces up");
    }

    [Fact]
    public void Bottom_plating_at_the_floor_over_a_keel_plank_keeps_facing_down()
    {
        // The floor gate: an open hull's flat bottom has the sky over it and a keel plank beneath it - the picture of a
        // deck wound down - but it lies at the model's floor, where a level surface honestly faces down.
        var bottom = Level("Bottom", 0, 20, 0, 6, -5f, down: true);
        var keel = Level("Keel", 0, 20, 1, 5, -5.5f, down: true);
        var sail = Quad("Sail", 0, 20, 5, 40, 0);
        var r = GlbDisconnectedParts.FuseNodes(BuildGlb(bottom, keel, sail), new[] { 0 }, 0.0);
        Assert.DoesNotContain(r.Details, d => d.StartsWith("decks wound down:", StringComparison.Ordinal));
        Assert.Equal(0, r.FacesRewound);
        Assert.All(FusedNormals(r, "Bottom_Fused"), n => Assert.True(n[1] < 0, "the hull bottom still faces down"));
    }

    [Fact]
    public void A_wall_with_a_down_facing_lip_is_not_a_deck()
    {
        // The level gate: a side wall facing outboard with a narrow lip at its foot, facing down, the sky over the lip
        // and the bottom beneath it. The lip alone is the picture of a deck wound down; the SHEET is a wall (levelness
        // -0.06), and turning it would face the wall inboard.
        var wall = new Part { Name = "Wall", Positions = new float[] { 0, 0, 1,  20, 0, 1,  20, 4, 1,  0, 4, 1,  0, 0, 1.25f,  20, 0, 1.25f },
            Indices = new[] { 0, 2, 1,  0, 3, 2,   0, 1, 5,  0, 5, 4 } };   // the wall faces -z (outboard of a centre at z = 3), the lip faces down
        var r = GlbDisconnectedParts.FuseNodes(BuildGlb(ShipWithSails(wall)), new[] { 0 }, 0.0);
        Assert.DoesNotContain(r.Details, d => d.StartsWith("decks wound down:", StringComparison.Ordinal));
        Assert.Equal(0, r.FacesRewound);
        foreach (var (c, n) in FusedFaces(r, "Wall_Fused"))
            if (c[1] > 0.5) Assert.True(n[2] < 0, "the wall still faces outboard"); else Assert.True(n[1] < 0, "the lip still faces down");
    }

    [Theory]
    [InlineData("0,10,20,30,40", 30f, "6 of 8 down-facing faces, 75%")]   // three of four equal plates lie over the bottom: three to one, turned
    [InlineData("0,10,20,30,40", 20f, null)]       // two of four: no clear verdict, kept as the score has it
    [InlineData("0,30,32,34,36", 30f, "2 of 8 down-facing faces, 83%")]   // BY AREA: one large plate over the bottom (120) against three small ones over nothing (24) - two faces against six
    [InlineData("0,2,4,6,8,38", 8f, null)]         // ...and the other way round: four small plates over the bottom (32) against one large one over nothing (120) - eight faces against two
    public void A_down_facing_sheet_is_turned_only_when_the_surface_over_the_model_outweighs_the_surface_over_nothing(string breaks, float bottomLength, string turned)
    {
        // The vote, by area, three to one as the vetoes ask: what lies open to the sky over SOMETHING against what lies
        // open to the sky over nothing (the lowest thing in its column - plating that honestly faces down).
        float[] x = breaks.Split(',').Select(v => float.Parse(v, System.Globalization.CultureInfo.InvariantCulture)).ToArray();
        var parts = new List<Part>();
        for (int i = 0; i + 1 < x.Length; i++) parts.Add(Level("Deck", x[i], x[i + 1], 1, 5, 0.5f, down: true));   // one sheet of plates in a row
        int plates = parts.Count;
        parts.Add(Level("Bottom", 0, bottomLength, 0, 6, -5f, down: true));
        parts.Add(Quad("Sail", 0, 20, 5, 40, 0));
        var r = GlbDisconnectedParts.FuseNodes(BuildGlb(parts.ToArray()), Enumerable.Range(0, plates).ToArray(), 0.0);
        string sheets = r.Details.First(d => d.StartsWith("largest islands:", StringComparison.Ordinal));
        Assert.StartsWith("largest islands: " + 2 * plates + " faces", sheets);   // the plates are ONE sheet: the vote is the sheet's
        if (turned != null)
        {
            Assert.Contains("reversed whole (a deck wound down: " + turned + " of that surface, lie open to the sky with the model beneath them)", sheets);
            Assert.All(FusedNormals(r, "Deck_Fused"), n => Assert.True(n[1] > 0, "turned up"));
        }
        else
        {
            Assert.DoesNotContain("a deck wound down", sheets);
            Assert.Equal(0, r.FacesRewound);
            Assert.All(FusedNormals(r, "Deck_Fused"), n => Assert.True(n[1] < 0, "still facing down"));
        }
    }

    [Fact]
    public void A_rim_does_not_vote_on_what_its_sheet_shows_the_sky()
    {
        // The question is asked of the faces that face down. A sheet of two plates, 110 over the bottom and 40 over
        // nothing, is short of three to one and kept; the low rim along the first plate (13.75, facing outboard) also has
        // the sky over it and the bottom beneath it, and counted in it would tip the vote to 123.75 against 120.
        var over = Level("Deck", 0, 27.5f, 1, 5, 0.5f, down: true);
        var beyond = Level("Deck", 27.5f, 37.5f, 1, 5, 0.5f, down: true);
        var rim = new Part { Name = "Deck", Positions = new float[] { 0, 0.5f, 1,  27.5f, 0.5f, 1,  27.5f, 1, 1,  0, 1, 1 }, Indices = new[] { 1, 0, 3,  1, 3, 2 } };   // rising from the plate's z = 1 edge, facing -z
        var bottom = Level("Bottom", 0, 27.5f, 0, 6, -5f, down: true);
        var sail = Quad("Sail", 0, 20, 5, 40, 0);
        var r = GlbDisconnectedParts.FuseNodes(BuildGlb(over, beyond, rim, bottom, sail), new[] { 0, 1, 2 }, 0.0);
        string sheets = r.Details.First(d => d.StartsWith("largest islands:", StringComparison.Ordinal));
        Assert.StartsWith("largest islands: 6 faces", sheets);   // plates and rim are one sheet
        Assert.DoesNotContain("a deck wound down", sheets);
        Assert.Equal(0, r.FacesRewound);
        foreach (var (c, n) in FusedFaces(r, "Deck_Fused"))
            if (c[1] > 0.6) Assert.True(n[2] < 0, "the rim still faces outboard"); else Assert.True(n[1] < 0, "the plates still face down");
    }

    [Fact]
    public void Bottom_plating_above_a_keel_keeps_facing_down()
    {
        // Review of PR #68 at e75a91a: floorY comes from the WHOLE model's height, so a keel hanging below the hull
        // pushes legitimate bottom plating above that line. With the first, two-sided rule ("every level sheet above
        // the floor is a deck") the plating was turned up and its underside vanished under back-face culling. The rule
        // is one-sided now — only sheets ALREADY facing up are left alone — so a down-facing bottom is judged by the
        // evidence that judged it before, and below the belly line that evidence says it is right as it is.
        var bottom = Level("Bottom", 0, 20, 0, 6, 0f, down: true);       // plating at y = 0 …
        var keel = Quad("Keel", 0, 20, -5, 0, 3f);                       // … with a keel hanging to y = -5
        var sail = Quad("Sail", 0, 20, 5, 40, 0);                        // … and a rig up to y = 40
        var r = GlbDisconnectedParts.FuseNodes(BuildGlb(bottom, keel, sail), new[] { 0 }, 0.0);
        Assert.All(FusedNormals(r, "Bottom_Fused"), n => Assert.True(n[1] < 0, "the hull bottom still faces down"));
        Assert.Equal(0, r.FacesRewound);
    }

    [Fact]
    public void Bottom_plating_at_the_hull_floor_keeps_facing_down()
    {
        // The rule must not turn every level sheet upward: at the hull's floor, facing down is right. The bottom plate
        // is node 1 of the fixture, below the floor line, so the radial score decides it as before.
        var r = GlbDisconnectedParts.FuseNodes(BuildGlb(ShipWithSails(Level("Deck", 2, 18, 1, 5, 0.5f, down: false))), new[] { 1 }, 0.0);
        Assert.All(FusedNormals(r, "Bottom_Fused"), n => Assert.True(n[1] < 0, "the hull bottom still faces down"));
        Assert.Equal(0, r.FacesRewound);
    }

    [Fact]
    public void Vertex_colours_and_a_second_UV_set_survive_the_fuse_and_keep_their_own_vertices()
    {
        // review of 3052ed0: the fused mesh kept only POSITION / NORMAL / TEXCOORD_0 — a coloured mesh lost COLOR_0.
        // A is red, B is blue, both carry a second UV set; the seam vertices differ in colour so they must NOT merge.
        var a = Quad("A", 0, 1, 0, 1, 0); a.Colors = Enumerable.Repeat(new[] { 1f, 0f, 0f, 1f }, 4).SelectMany(c => c).ToArray(); a.Uvs1 = new float[] { 0, 0, 1, 0, 1, 1, 0, 1 };
        var b = Quad("B", 1, 2, 0, 1, 0); b.Colors = Enumerable.Repeat(new[] { 0f, 0f, 1f, 1f }, 4).SelectMany(c => c).ToArray(); b.Uvs1 = new float[] { 0, 0, 1, 0, 1, 1, 0, 1 };
        var r = GlbDisconnectedParts.FuseNodes(BuildGlb(a, b), new[] { 0, 1 }, 0.0);
        Assert.Equal(1, r.IslandsAfter);
        Assert.Equal(8, r.VerticesAfter);   // the colour seam keeps its vertices
        var g = Read(r.Bytes);
        var attrs = (JObject)((JObject)g.Primitives(g.Node("A_Fused"))[0])["attributes"];
        Assert.NotNull(attrs["COLOR_0"]); Assert.NotNull(attrs["TEXCOORD_1"]);
        float[] col = g.Floats(attrs.Value<int>("COLOR_0"), 4);
        Assert.Equal(4, Enumerable.Range(0, 8).Count(i => col[i * 4] > 0.99f && col[i * 4 + 2] < 0.01f));   // four red…
        Assert.Equal(4, Enumerable.Range(0, 8).Count(i => col[i * 4 + 2] > 0.99f && col[i * 4] < 0.01f));   // …four blue, nothing blended
        Assert.Equal(16, g.Floats(attrs.Value<int>("TEXCOORD_1"), 2).Length);

        // the same colours (and matching second UVs) on both sides DO merge, as first UVs do
        b.Colors = a.Colors; b.Uvs1 = new float[] { 1, 0, 2, 0, 2, 1, 1, 1 };
        var same = GlbDisconnectedParts.FuseNodes(BuildGlb(a, b), new[] { 0, 1 }, 0.0);
        Assert.Equal(6, same.VerticesAfter);

        // a part without colours fused with one that has them: the attribute stays, the colourless part is white
        var plain = Quad("C", 2, 3, 0, 1, 0);
        var mixed = GlbDisconnectedParts.FuseNodes(BuildGlb(a, plain), new[] { 0, 1 }, 0.0);
        var ga = (JObject)((JObject)Read(mixed.Bytes).Primitives(Read(mixed.Bytes).Node("A_Fused"))[0])["attributes"];
        float[] mc = Read(mixed.Bytes).Floats(ga.Value<int>("COLOR_0"), 4);
        Assert.Equal(4, Enumerable.Range(0, mc.Length / 4).Count(i => mc[i * 4] > 0.99f && mc[i * 4 + 1] > 0.99f && mc[i * 4 + 2] > 0.99f));
    }

    [Fact]
    public void Non_uniform_scale_carries_normals_by_the_inverse_transpose()
    {
        // review of 3052ed0: normals went through the plain world matrix. A triangle with normal (1,1,1)/√3 under scale
        // (2,1,1) has the surface normal (1,2,2)/3; the plain matrix gives (2,1,1)/√6 — 35° off.
        float k = (float)(1 / Math.Sqrt(3));
        var t = new Part { Name = "T", Positions = new float[] { 1, 0, 0, 0, 1, 0, 0, 0, 1 }, Indices = new[] { 0, 1, 2 }, Normals = new[] { k, k, k, k, k, k, k, k, k }, Scale = new double[] { 2, 1, 1 } };
        var r = GlbDisconnectedParts.FuseNodes(BuildGlb(t), new[] { 0 }, 0.0);
        // a lone sloped triangle has no meaningful facing, so the direction rule may or may not rewind it; the claim
        // under test is the DIRECTION of the carried normal up to that sign, and its agreement with the written geometry
        var g = Read(r.Bytes);
        float[] n = g.Floats(((JObject)((JObject)g.Primitives(g.Node("T_Fused"))[0])["attributes"]).Value<int>("NORMAL"), 3);
        for (int i = 0; i < n.Length / 3; i++)
            Assert.True(Math.Abs((n[i * 3] * 1 + n[i * 3 + 1] * 2 + n[i * 3 + 2] * 2) / 3) > 0.999, "vertex " + i + " normal must be ±(1,2,2)/3, got " + n[i * 3] + "," + n[i * 3 + 1] + "," + n[i * 3 + 2]);
        // and the written normal agrees with the written geometry
        var fn = FaceNormals(g, (JObject)g.Primitives(g.Node("T_Fused"))[0])[0];
        double len = Math.Sqrt(fn[0] * fn[0] + fn[1] * fn[1] + fn[2] * fn[2]);
        Assert.True((fn[0] * n[0] + fn[1] * n[1] + fn[2] * n[2]) / len > 0.999);
    }

    [Fact]
    public void A_part_without_UVs_does_not_strip_the_UVs_of_its_material_mates()
    {
        // review of 82088d4: one unmapped contributor made the whole material's primitive drop TEXCOORD_0
        var a = Quad("A", 0, 1, 0, 1, 0); a.Uvs = new float[] { 0, 0, 0.5f, 0, 0.5f, 1, 0, 1 };
        var b = Quad("B", 1, 2, 0, 1, 0);   // no UVs, same (absent) material
        var r = GlbDisconnectedParts.FuseNodes(BuildGlb(a, b), new[] { 0, 1 }, 0.0);
        var g = Read(r.Bytes);
        var prim = (JObject)g.Primitives(g.Node("A_Fused"))[0];
        Assert.NotNull(((JObject)prim["attributes"])["TEXCOORD_0"]);
        float[] uv = g.Floats(((JObject)prim["attributes"]).Value<int>("TEXCOORD_0"), 2);
        Assert.Equal(r.VerticesAfter * 2, uv.Length);
        Assert.Equal(8, r.VerticesAfter);            // A's seam (UV 0.5) and B's seam (no UV) stay separate vertices
        Assert.Equal(2, uv.Count(x => x == 0.5f));   // A's coordinates intact…
        Assert.Equal(4, Enumerable.Range(0, uv.Length / 2).Count(i => uv[i * 2] == 0f && uv[i * 2 + 1] == 0f) - 1);   // …B's four padded (0,0), plus A's own (0,0) corner

        var none = GlbDisconnectedParts.FuseNodes(BuildGlb(Quad("A", 0, 1, 0, 1, 0), b), new[] { 0, 1 }, 0.0);   // nobody has UVs: none written
        Assert.Null(((JObject)((JObject)Read(none.Bytes).Primitives(Read(none.Bytes).Node("A_Fused"))[0])["attributes"])["TEXCOORD_0"]);
    }

    [Fact]
    public void The_lap_warning_names_strips_lying_on_a_plate_and_not_covers_or_rails_that_share_its_edge()
    {
        // 2026-09-16, the lifeboats: vertex sharing alone flagged every gunwale rail and cover (100 % shared by
        // construction). A lap is parallel to the plate AND its face centres sit on it.
        // the plate has a vertex row at y=0.6 so the lap — a riveted strake — coincides with plate vertices along BOTH its
        // long edges, as Object_8's strips do (86 % of their vertices exactly on plate vertices), and lies flat on it
        var plate = new Part { Name = "Plate", Positions = new float[] { 0, 0, 0,  2, 0, 0,  2, 0.6f, 0,  0, 0.6f, 0,  2, 1, 0,  0, 1, 0 }, Indices = new[] { 0, 1, 2, 0, 2, 3, 3, 2, 4, 3, 4, 5 } };   // +Z, 2 x 1
        var lap = new Part { Name = "Lap", Positions = new float[] { 0, 1, 0,  0, 0.6f, 0,  2, 0.6f, 0,  2, 1, 0 }, Indices = new[] { 0, 1, 2, 0, 2, 3 } };                        // over the plate's top strip, +Z
        // a boat-like case: two walls and a cover spanning their top edges — every cover vertex is a wall vertex (100 %
        // shared, like a lifeboat cover on the gunwale) but the cover's faces stand off the walls
        var wallL = new Part { Name = "WallL", Positions = new float[] { 5, 0, 0,  5, 1, 0,  5, 1, 0.5f,  5, 0, 0.5f }, Indices = new[] { 0, 1, 2, 0, 2, 3 } };
        var wallR = new Part { Name = "WallR", Positions = new float[] { 7, 0, 0,  7, 1, 0,  7, 1, 0.5f,  7, 0, 0.5f }, Indices = new[] { 0, 2, 1, 0, 3, 2 } };
        var cover = new Part { Name = "Cover", Positions = new float[] { 5, 0, 0.5f,  7, 0, 0.5f,  7, 1, 0.5f,  5, 1, 0.5f }, Indices = new[] { 0, 1, 2, 0, 2, 3 } };
        var r = GlbDisconnectedParts.FuseNodes(BuildGlb(plate, lap, wallL, wallR, cover), new[] { 0, 1, 2, 3, 4 }, 0.0);
        string warning = r.Warnings.FirstOrDefault(w => w.Contains("lap/trim strip"));
        Assert.NotNull(warning);
        Assert.Contains("'Lap'", warning); Assert.DoesNotContain("'Cover'", warning);
        Assert.Contains("1 lap/trim strip(s)", warning);   // one line for the whole fuse, the parts named in it
        string stitched = r.Details.FirstOrDefault(d => d.StartsWith("stitched parts: "));
        Assert.NotNull(stitched); Assert.Contains("Cover", stitched); Assert.Contains("Lap", stitched);   // both share 100 % of their vertices…
        Assert.Contains("Cover 100% verts shared, 0% of its touching faces lying on them", stitched);       // …only the lap lies on the plate
        Assert.StartsWith("Fused ", r.Details[0]);                   // the summary stays first: it is what the Workshop status shows (review of ce91915)
        Assert.StartsWith("largest islands: ", r.Details[1]);
        Assert.Same(stitched, r.Details[2]);

        // a lap wound the OTHER way is still a lap: same overlap, same crease under reduction (review of ce91915)
        var lapReversed = new Part { Name = "Lap", Positions = lap.Positions, Indices = new[] { 0, 2, 1, 0, 3, 2 } };
        var r2 = GlbDisconnectedParts.FuseNodes(BuildGlb(plate, lapReversed, wallL, wallR, cover), new[] { 0, 1, 2, 3, 4 }, 0.0);   // same fixture: a lap must also be a SMALL part (under a quarter of the vertices)
        Assert.Contains(r2.Warnings, w => w.Contains("lap/trim strip") && w.Contains("'Lap'"));
    }

    [Fact]
    public void Analyze_reports_each_part_s_world_bbox_and_vertex_count_for_the_list_filters()
    {
        var a = Quad("A", 0, 1, 0, 1, 0); a.Translation = new double[] { 10, 0, 0 };
        var b = Quad("B", 0, 2, 0, 1, 0); b.Scale = new double[] { 1, 3, 1 };
        var parts = GlbDisconnectedParts.Analyze(BuildGlb(a, b));
        Assert.Equal(2, parts.Count);
        Assert.Equal(4, parts[0].Vertices);
        Assert.Equal(new double[] { 10, 0, 0 }, parts[0].Min); Assert.Equal(new double[] { 11, 1, 0 }, parts[0].Max);   // through the node transform: world space
        Assert.Equal(new double[] { 0, 0, 0 }, parts[1].Min); Assert.Equal(new double[] { 2, 3, 0 }, parts[1].Max);
    }

    [Fact]
    public void A_deck_group_is_judged_against_the_whole_model_s_belly_not_its_own()
    {
        // 2026-09-16, the Teutonic's deck strips: a group made only of two deck strips (y = 8) has its own belly line
        // at y = 8, so a strip facing DOWN scored ~0 and stayed down. The hull (node 0, NOT in the group) puts the
        // model's belly at its bottom, and the strips must then be reversed to face up.
        var hull = Box("Hull", 6, 0, 0, 0, inward: false);                                                   // y 0..6
        var deck = new Part { Name = "Deck", Positions = new float[] { 1, 8, 1,  5, 8, 1,  5, 8, 5,  1, 8, 5 }, Indices = new[] { 0, 1, 2, 0, 2, 3 } };       // (b-a)x(c-a) = (4,0,0)x(4,0,4) = (0,-16,0): DOWN
        var deck2 = new Part { Name = "Deck2", Positions = new float[] { 1, 8, 6,  5, 8, 6,  5, 8, 9,  1, 8, 9 }, Indices = new[] { 0, 1, 2, 0, 2, 3 } };   // DOWN too, separate island
        var r = GlbDisconnectedParts.FuseNodes(BuildGlb(hull, deck, deck2), new[] { 1, 2 }, 0.0);   // the hull is not fused, only measured
        Assert.Equal(2, r.IslandsAfter);
        Assert.Equal(4, r.FacesRewound);
        Assert.Contains("2 open sheet(s) judged, 2 reversed", r.Details[0]);
        var g = Read(r.Bytes);
        Assert.All(FaceNormals(g, (JObject)g.Primitives(g.Node("Deck_Fused"))[0]), n => Assert.True(n[1] > 0, "faces up"));
        Assert.NotNull(g.Node("Hull")["mesh"]);   // untouched
    }

    [Fact]
    public void An_island_whose_parity_cannot_be_satisfied_is_left_as_authored()
    {
        // 2026-09-17, the Teutonic's propeller blades: a surface with an odd cycle — here a Möbius band of three quads,
        // the third joining back to the first edge with a half twist — has no consistent winding. The old rule flipped
        // the "minority" of a parity assignment that could never be satisfied (198 faces per blade, holes at every tip).
        float r = 3f, w = 1f; var pos = new List<float>(); var idx = new List<int>();
        for (int k = 0; k < 3; k++)
        {
            double a = k * 2 * Math.PI / 3, half = a / 2;   // the half twist
            float cx = (float)(r * Math.Cos(a)), cz = (float)(r * Math.Sin(a));
            float ux = (float)(Math.Cos(half) * Math.Cos(a) * w), uy = (float)(Math.Sin(half) * w), uz = (float)(Math.Cos(half) * Math.Sin(a) * w);
            pos.AddRange(new[] { cx - ux, 5 - uy, cz - uz,  cx + ux, 5 + uy, cz + uz });   // A_k, B_k
        }
        for (int k = 0; k < 3; k++)
        {
            int a0 = 2 * k, b0 = 2 * k + 1, a1, b1;
            if (k < 2) { a1 = 2 * (k + 1); b1 = 2 * (k + 1) + 1; } else { a1 = 1; b1 = 0; }   // the twist: A2->B0, B2->A0
            idx.AddRange(new[] { a0, b0, b1, a0, b1, a1 });
        }
        var band = new Part { Name = "Band", Positions = pos.ToArray(), Indices = idx.ToArray() };
        var hull = Box("Hull", 6, -3, -3, -3, inward: false);   // the model's belly, outside the group
        var res = GlbDisconnectedParts.FuseNodes(BuildGlb(hull, band), new[] { 1 }, 0.0);
        Assert.Equal(1, res.IslandsAfter);
        Assert.Contains("0 made consistent, 1 not orientable by traversal (kept as authored)", res.Details[0]);
        Assert.Contains("not orientable, kept as authored", res.Details[1]);
        Assert.Contains("not judged", res.Details[1]);
        Assert.Contains("unsatisfied after at Band~Band (2-face edge)", res.Details[1]);   // …and WHERE it fails, by part pair (2026-09-18)
        Assert.Equal(0, res.FacesRewound);
        // PR #81 review: the parity REPAIR lowers a sheet's unsatisfied count, and a refused sheet must be refused on
        // the walk's own count — never argued under the threshold by a repair and then majority-flipped. So a refused
        // sheet is not repaired at all: nothing recoloured, exactly as authored.
        Assert.DoesNotContain("recoloured", res.Details[1]);
        // KEPT means kept: the same band wound the other way is not reversed whole by the direction pass either (review of 0097bd5)
        var bandReversed = new Part { Name = "Band", Positions = pos.ToArray(), Indices = idx.Select((v, i) => i % 3 == 1 ? idx[i + 1] : i % 3 == 2 ? idx[i - 1] : v).ToArray() };
        var res2 = GlbDisconnectedParts.FuseNodes(BuildGlb(hull, bandReversed), new[] { 1 }, 0.0);
        Assert.Equal(0, res2.FacesRewound);
        Assert.Contains("1 not orientable by traversal (kept as authored)", res2.Details[0]);
        // and a plain inverted-plate seam (2-colourable) is still fixed: the existing first test covers it
    }

    [Fact]
    public void Every_island_is_listed_for_the_report_while_the_status_keeps_six()
    {
        var parts = Enumerable.Range(0, 7).Select(i => Quad("Q" + i, i * 3, i * 3 + 1, 0, 1, 0)).ToArray();   // seven separate plates
        var r = GlbDisconnectedParts.FuseNodes(BuildGlb(parts), Enumerable.Range(0, 7).ToArray(), 0.0);
        Assert.Equal(7, r.IslandsAfter);
        Assert.Equal(7, r.IslandLines.Count);
        Assert.Equal(6, System.Text.RegularExpressions.Regex.Matches(r.Details[1], @"\d+ faces \(").Count);   // the status line: the largest six
        Assert.All(r.IslandLines, l => Assert.StartsWith("2 faces (", l));
    }

    [Fact]
    public void Analyze_reports_each_part_s_parent_node()
    {
        var a = Quad("A", 0, 1, 0, 1, 0);
        var src = GlbDisconnectedParts.Split(BuildGlb(a, Quad("B", 5, 6, 0, 1, 0)), new HashSet<int> { 1 }, 0.0);   // B has one island: nothing to split, stays as is
        var parts = GlbDisconnectedParts.Analyze(BuildGlb(a));
        Assert.Equal(-1, parts[0].ParentIndex);   // a root node
        var table = GlbDisconnectedParts.NodeParents(BuildGlb(a));
        Assert.Equal(new KeyValuePair<int, int>(0, -1), table[0]);
    }

    [Fact]
    public void A_double_skin_far_from_the_origin_is_judged_the_same_as_one_at_it()
    {
        // Outside review of PR #96 (P1). The twin search throws most candidates out through a float copy of their
        // centroids, and a float's error is a fraction of the MAGNITUDE it holds: two heights 0.02 apart at y = 2^30
        // land on floats 128 apart, because the representable values up there are multiples of 128. A slack taken
        // from the model's SIZE (a ten-unit pair of skins) is a thousand times too small to cover that, and the pair
        // is thrown out before the exact test ever sees it - the skins then read as un-twinned and keep a winding
        // the twin rule would have turned. The pair here is the one the fixture below judges, on a node that places
        // it far out and straddling a float boundary (its two skins round to 2^30 and 2^30 + 128), and the verdict
        // must be the one it gets at the origin.
        const double far = 1073741824.0 + 55.99;   // 2^30 + 55.99: the skins at +8.00 and +8.02 straddle 2^30 + 64
        var hull = Box("Hull", 6, 0, 0, 0, inward: false); hull.Translation = new double[] { 0, far, 0 };
        var top = new Part { Name = "Top", Translation = new double[] { 0, far, 0 }, Positions = new float[] { 0, 8.02f, 0,  10, 8.02f, 0,  10, 8.02f, 10,  0, 8.02f, 10 }, Indices = new[] { 0, 1, 2, 0, 2, 3 } };
        var bottom = new Part { Name = "Bottom", Translation = new double[] { 0, far, 0 }, Positions = new float[] { 0, 8, 0,  10, 8, 0,  10, 8, 10,  0, 8, 10 }, Indices = new[] { 0, 2, 1, 0, 3, 2 } };
        var r = GlbDisconnectedParts.FuseNodes(BuildGlb(hull, top, bottom), new[] { 1, 2 }, 0.0);
        Assert.Contains("double skin 100% twinned", r.Details[1]);
        Assert.True(r.FacesRewound == 4, "both skins must turn, as they do at the origin — " + r.Details[1]);
    }

    [Fact]
    public void A_double_skinned_solid_is_judged_by_which_side_its_other_skin_lies_on()
    {
        // 2026-09-17, the SS Romanic: a hull built as two skins 2 cm apart with opposite normals, wound inside-out as a
        // whole — the volume of the two skins cancels (agreement ~0, thickness ~0) and so does the radial score. The
        // rule that does not cancel: material lies BEHIND an outward face. Outer box 10 m, inner box 2 cm inside it.
        // the rule's domain: THIN sheets, where the volume is inconclusive. Two 10 x 10 skins 2 cm apart above a hull
        // box (the frame), each a flat sheet (volume 0) — wound to face EACH OTHER (into the material): both must turn
        var hull = Box("Hull", 6, 0, 0, 0, inward: false);
        var top = new Part { Name = "Top", Positions = new float[] { 0, 8.02f, 0,  10, 8.02f, 0,  10, 8.02f, 10,  0, 8.02f, 10 }, Indices = new[] { 0, 1, 2, 0, 2, 3 } };   // (b-a)x(c-a) = (10,0,0)x(10,0,10) = (0,-100,0): DOWN, toward the bottom skin
        var bottom = new Part { Name = "Bottom", Positions = new float[] { 0, 8, 0,  10, 8, 0,  10, 8, 10,  0, 8, 10 }, Indices = new[] { 0, 2, 1, 0, 3, 2 } };            // UP, toward the top skin
        var r = GlbDisconnectedParts.FuseNodes(BuildGlb(hull, top, bottom), new[] { 1, 2 }, 0.0);
        Assert.Equal(2, r.IslandsAfter);
        Assert.True(r.FacesRewound == 4, "both skins must turn — " + r.Details[1]);
        Assert.Contains("double skin 100% twinned", r.Details[1]);
        // the same pair wound AWAY from each other (material between them, behind each face) is kept
        var topOk = new Part { Name = "Top", Positions = top.Positions, Indices = bottom.Indices };
        var bottomOk = new Part { Name = "Bottom", Positions = bottom.Positions, Indices = top.Indices };
        var ok = GlbDisconnectedParts.FuseNodes(BuildGlb(hull, topOk, bottomOk), new[] { 1, 2 }, 0.0);
        Assert.Equal(0, ok.FacesRewound);
        // A NESTED CAVITY SHELL (review of e595844): an outward outer box and an inward inner box 2 cm inside it — a
        // hollow solid, correct as authored. The inner shell's volume is negative, but every twin lies BEHIND it: that
        // vetoes the reversal (it already faces away from the material), while it could never cause one
        var hollow = GlbDisconnectedParts.FuseNodes(BuildGlb(Box("Outer", 10, 0, 0, 0, inward: false), Box("Inner", 9.96f, 0.02f, 0.02f, 0.02f, inward: true)), new[] { 0, 1 }, 0.0);
        Assert.Equal(0, hollow.FacesRewound);
        // NEARBY SEPARATE SOLIDS (review of 9cacd9f): four outward cubes 5 mm apart — from inside a gap, air looks like
        // a skin of material; each cube is closed with a confident volume, and that verdict wins over the twin evidence
        var cubes = new[] { Box("C0", 1, 0, 0, 0, inward: false), Box("C1", 1, 1.005f, 0, 0, inward: false), Box("C2", 1, 0, 0, 1.005f, inward: false), Box("C3", 1, -1.005f, 0, 0, inward: false) };
        var gaps = GlbDisconnectedParts.FuseNodes(BuildGlb(cubes), new[] { 0, 1, 2, 3 }, 0.0);
        Assert.Equal(0, gaps.FacesRewound);
        // …and the same four cubes wound INWARD are all corrected (review of a043f8e): the central one has twins behind
        // 6 of its 12 faces only — not enclosed, so no veto — and its negative volume turns it like the other three
        var cubesIn = new[] { Box("C0", 1, 0, 0, 0, inward: true), Box("C1", 1, 1.005f, 0, 0, inward: true), Box("C2", 1, 0, 0, 1.005f, inward: true), Box("C3", 1, -1.005f, 0, 0, inward: true) };
        var gapsIn = GlbDisconnectedParts.FuseNodes(BuildGlb(cubesIn), new[] { 0, 1, 2, 3 }, 0.0);
        Assert.Equal(48, gapsIn.FacesRewound);
        // …and SIX inward cubes around a seventh (review of 7307fe2): the centre has a twin behind every face, but they
        // belong to six islands and none contains it — no enclosure, no veto, all 84 corrected
        var ring = new[] { Box("C", 1, 0, 0, 0, inward: true),
            Box("X+", 1, 1.005f, 0, 0, inward: true), Box("X-", 1, -1.005f, 0, 0, inward: true), Box("Y+", 1, 0, 1.005f, 0, inward: true),
            Box("Y-", 1, 0, -1.005f, 0, inward: true), Box("Z+", 1, 0, 0, 1.005f, inward: true), Box("Z-", 1, 0, 0, -1.005f, inward: true) };
        var ringIn = GlbDisconnectedParts.FuseNodes(BuildGlb(ring), Enumerable.Range(0, 7).ToArray(), 0.0);
        Assert.Equal(84, ringIn.FacesRewound);
    }

    [Fact]
    public void Stray_geometry_far_from_the_model_does_not_move_the_belly()
    {
        // the Romanic's anchor chain: 144 links 3 km away and 190 m up put the belly above the deck. Hull box y 0..6,
        // a deck at y 8 facing DOWN (must be reversed), and a stray part 3 km away and 190 m up that is NOT fused.
        var hull = Box("Hull", 6, 0, 0, 0, inward: false);
        var deck = new Part { Name = "Deck", Positions = new float[] { 1, 8, 1,  5, 8, 1,  5, 8, 5,  1, 8, 5 }, Indices = new[] { 0, 1, 2, 0, 2, 3 } };   // DOWN
        var stray = Box("Stray", 3, 0, 190, 3000, inward: false);
        var r = GlbDisconnectedParts.FuseNodes(BuildGlb(hull, deck, stray), new[] { 1 }, 0.0);
        Assert.Equal(2, r.FacesRewound);
        Assert.Contains("1 open sheet(s) judged, 1 reversed", r.Details[0]);
        string frame = r.Details.First(d => d.StartsWith("frame: "));
        Assert.DoesNotContain("belly height 4", frame);   // ~1.5 (a quarter up 0..6), not ~46
    }

    [Fact]
    public void A_dense_cabin_does_not_outweigh_a_coarse_hull_in_the_belly()
    {
        // review of 9cacd9f: a coarse 10-unit hull (12 triangles) under a cabin and thirty small roof fittings carried enough
        // VERTICES upstairs that vertex-density filtering discarded the hull; the frame is area-weighted now
        var parts = new List<Part> { Box("Hull", 10, 0, 0, 0, inward: false) };                        // y 0..10, area 600
        parts.Add(Box("Cabin", 2, 4, 10, 4, inward: false));                                                  // on the deck
        for (int i = 0; i < 30; i++) parts.Add(Box("Fit" + i, 0.3f, 4.1f + (i % 6) * 0.3f, 12, 4.1f + (i / 6) * 0.3f, inward: false));   // 30 tiny boxes on the cabin roof: 360 tris, little area
        var deck = new Part { Name = "Deck", Positions = new float[] { 1, 10.01f, 1,  9, 10.01f, 1,  9, 10.01f, 9,  1, 10.01f, 9 }, Indices = new[] { 0, 2, 1, 0, 3, 2 } };   // a deck plate facing UP (wound so): must be KEPT
        parts.Add(deck);
        var r = GlbDisconnectedParts.FuseNodes(BuildGlb(parts.ToArray()), new[] { parts.Count - 1 }, 0.0);
        Assert.Equal(0, r.FacesRewound);
        string frame = r.Details.First(d => d.StartsWith("frame: "));
        var m = System.Text.RegularExpressions.Regex.Match(frame, @"belly height (-?[\d.]+)");
        double belly = double.Parse(m.Groups[1].Value, System.Globalization.CultureInfo.InvariantCulture);
        Assert.True(belly > 1 && belly < 5, "belly must sit in the hull, not above the deck at 10 — " + frame);   // ~3: a quarter up 0..12
    }

    [Fact]
    public void A_coarse_tall_box_s_belly_sits_a_quarter_up_its_height_not_at_its_faces_centres()
    {
        // review of e595844: a 100 x 100 x 1 box is six pairs of huge triangles; sampled at their CENTRES the height
        // percentiles ran 33..67 and the belly landed at 42 — an upward platform at 35 then flipped. Corners now.
        var slab = Box("Slab", 1, 0, 0, 0, inward: false);
        slab.Positions = new float[] { 0, 0, 0,  100, 0, 0,  100, 100, 0,  0, 100, 0,  0, 0, 1,  100, 0, 1,  100, 100, 1,  0, 100, 1 };   // 100 x 100 x 1 (y up to 100)
        var platform = new Part { Name = "Platform", Positions = new float[] { 10, 35, 0.5f,  20, 35, 0.5f,  20, 35, 0.6f,  10, 35, 0.6f }, Indices = new[] { 0, 2, 1, 0, 3, 2 } };   // UP: (b-a)x(c-a) with the swapped order = +Y
        var r = GlbDisconnectedParts.FuseNodes(BuildGlb(slab, platform), new[] { 1 }, 0.0);
        Assert.Equal(0, r.FacesRewound);
        string frame = r.Details.First(d => d.StartsWith("frame: "));
        var m = System.Text.RegularExpressions.Regex.Match(frame, @"belly height (-?[\d.]+)");
        double belly = double.Parse(m.Groups[1].Value, System.Globalization.CultureInfo.InvariantCulture);
        Assert.True(belly > 20 && belly < 30, "a quarter up 0..100 — " + frame);
    }

    [Fact]
    public void One_stray_unsatisfied_edge_does_not_refuse_a_whole_hull()
    {
        // 95 % of the same-way edges resolved is orientable enough: a plate seam (2-colourable) plus one T-fin that
        // leaves a single contradiction. The Romanic hull: 1 unsatisfied of 92 same-way in 59,000 edges.
        byte[] src = BuildGlb(Quad("A", 0, 1, 0, 1, 0), Quad("B", 1, 2, 0, 1, 0, inward: true));   // the plain seam: B inverted
        var r = GlbDisconnectedParts.FuseNodes(src, new[] { 0, 1 }, 0.001);
        Assert.Equal(2, r.FacesRewound);
        Assert.DoesNotContain("not orientable", r.Details[0]);
    }

    [Fact]
    public void The_path_guard_refuses_output_equal_to_source()
    {
        Assert.Throws<InvalidOperationException>(() => GlbDisconnectedParts.GuardPaths(@"C:\models\ship.glb", @"C:/models/SHIP.GLB"));
        GlbDisconnectedParts.GuardPaths(@"C:\models\ship.glb", @"C:\models\ship_fused.glb");
    }

    // ---- orientation SHEETS (2026-09-18, the SS Romanic's group D) ----

    // a plate hinged on the cube's top-front edge (a three-face junction) and extending forward at the cube's top height,
    // wound to face DOWN; its 4 corners are the cube's v6/v7 and two new ones
    static Part HingedPlate(string name, bool down)
    {
        var p = new Part { Name = name, Positions = new float[] { 0, 1, 1,  1, 1, 1,  1, 1, 2,  0, 1, 2 } };
        p.Indices = down ? new[] { 0, 1, 3,  1, 2, 3 } : new[] { 0, 3, 1,  1, 3, 2 };
        return p;
    }

    [Fact]
    public void A_branch_at_a_three_face_junction_is_judged_as_its_own_sheet()
    {
        // an outward cube with a downward plate hinged on one of its edges: cube + plate are ONE island (they share the
        // edge) but two sheets (the edge has three faces, so parity crosses it nowhere). Judged as one island the cube's
        // confident volume kept everything and the plate stayed inside out; per sheet the plate (open, no volume) goes to
        // the inside-out score against the belly and is reversed, the cube (open at that edge, confident volume) is kept
        var r = GlbDisconnectedParts.FuseNodes(BuildGlb(Box("Cube", 1, 0, 0, 0, inward: false), HingedPlate("Plate", down: true)), new[] { 0, 1 }, 0.0);
        Assert.Equal(1, r.IslandsAfter);
        Assert.Equal(2, r.FacesRewound);
        Assert.Contains("2 open sheet(s) judged, 1 reversed", r.Details[0]);
        Assert.Contains("rewound by part: Cube 0/12; Plate 2/2", r.Details.First(d => d.StartsWith("rewound by part")));
        // …and the same plate wound UP is left alone, the cube too
        var ok = GlbDisconnectedParts.FuseNodes(BuildGlb(Box("Cube", 1, 0, 0, 0, inward: false), HingedPlate("Plate", down: false)), new[] { 0, 1 }, 0.0);
        Assert.Equal(0, ok.FacesRewound);
        // the island line names the sheets, largest first, and each sheet's line carries its own verdict
        Assert.Equal(2, r.IslandLines.Count);
        Assert.StartsWith("12 faces (", r.IslandLines[0]);
        Assert.Contains("kept", r.IslandLines[0]);
        Assert.StartsWith("2 faces (", r.IslandLines[1]);
        Assert.Contains("reversed whole", r.IslandLines[1]);
    }

    [Fact]
    public void Authored_normals_take_the_sign_of_the_final_winding_not_the_flip_count()
    {
        // The Romanic's port side: a mirrored node whose spec front face points DOWN while its authored normals point UP.
        // The direction pass turns the deck up; "negate the normal when every face flipped" then pointed the normals DOWN
        // — the deck rendered lit from below. The normal keeps the artist's smoothing and takes the sign of the winding.
        // The frame needs a belly below the deck: a tall box elsewhere in the file (not in the group) supplies it.
        var deck = new Part { Name = "Deck", Positions = new float[] { 0, 0.9f, 0,  1, 0.9f, 0,  0, 0.9f, 1,  1, 0.9f, 1 },
            Indices = new[] { 0, 1, 2,  1, 3, 2 },   // local winding faces -Y; under the mirror the spec front face is -Y too (det < 0 flips it back)
            Normals = new float[] { 0, 1, 0,  0, 1, 0,  0, 1, 0,  0, 1, 0 }, Scale = new double[] { -1, 1, 1 } };
        var r = GlbDisconnectedParts.FuseNodes(BuildGlb(deck, Box("Hull", 1, 2, 0, 0, inward: false)), new[] { 0 }, 0.0);
        Assert.Equal(2, r.FacesRewound);   // the deck faced down above the belly: reversed
        var g = Read(r.Bytes);
        var prim = (JObject)g.Primitives(g.Node("Deck_Fused"))[0];
        float[] n = g.Floats(((JObject)prim["attributes"]).Value<int>("NORMAL"), 3);
        for (int i = 0; i < n.Length / 3; i++) Assert.True(n[i * 3 + 1] > 0.99f, "vertex " + i + " normal must point +Y with the final winding, got " + n[i * 3 + 1]);
        var fn = FaceNormals(g, prim);
        foreach (double[] f in fn) Assert.True(f[1] > 0, "the written winding faces +Y");
    }

    [Fact]
    public void Fusing_groups_in_parallel_writes_exactly_what_chaining_them_writes()
    {
        // two groups planned at once and applied in order must give the bytes that FuseNodes(FuseNodes(A)) gives
        var a1 = Quad("A1", 0, 1, 0, 1, 0); var a2 = Quad("A2", 1, 2, 0, 1, 0, inward: true);
        var b1 = Box("B1", 1, 5, 0, 0, inward: true); var b2 = Box("B2", 1, 5, 0, 1.5f, inward: false);
        byte[] src = BuildGlb(a1, a2, b1, b2);
        var chainA = GlbDisconnectedParts.FuseNodes(src, new[] { 0, 1 }, 0.001, "Fused_A_A1");
        var chainB = GlbDisconnectedParts.FuseNodes(chainA.Bytes, new[] { 2, 3 }, 0.001, "Fused_B_B1");
        byte[] both = GlbDisconnectedParts.FuseGroups(src, new List<GlbDisconnectedParts.FuseJob> {
            new GlbDisconnectedParts.FuseJob { NodeIndices = new[] { 0, 1 }, Name = "Fused_A_A1" }, new GlbDisconnectedParts.FuseJob { NodeIndices = new[] { 2, 3 }, Name = "Fused_B_B1" } }, 0.001, out var results, null);
        Assert.Equal(chainB.Bytes, both);
        Assert.Equal(2, results.Count);
        Assert.Equal(chainA.FacesRewound, results[0].FacesRewound); Assert.Equal(chainB.FacesRewound, results[1].FacesRewound);
        Assert.StartsWith("Fused 2 part(s) -> 'Fused_A_A1'", results[0].Details[0]);
        Assert.StartsWith("Fused 2 part(s) -> 'Fused_B_B1'", results[1].Details[0]);
        Assert.True(results[0].Changed && results[1].Changed);
        Assert.Null(results[0].Bytes);   // one output for all: the caller gets the bytes, not each result
        var gb = Read(both);   // each result names its shell by node index and name: the fused output's sidecar is written from these
        Assert.Equal("Fused_A_A1", results[0].FusedNodeName); Assert.Equal("Fused_A_A1", (string)gb.Root["nodes"][results[0].FusedNodeIndex]["name"]);
        Assert.Equal("Fused_B_B1", results[1].FusedNodeName); Assert.Equal("Fused_B_B1", (string)gb.Root["nodes"][results[1].FusedNodeIndex]["name"]);
        // a failing group surfaces its own exception, not an AggregateException
        var morphing = Quad("S", 0, 1, 0, 1, 0);
        Assert.Throws<System.IO.InvalidDataException>(() => GlbDisconnectedParts.FuseGroups(SkWithMorphTargets(BuildGlb(a1, morphing), 1), new List<GlbDisconnectedParts.FuseJob> { new GlbDisconnectedParts.FuseJob { NodeIndices = new[] { 1 } } }, 0.001, out _, null));
        // a node in two groups is refused before anything runs (review of 6d8bb08: it fused twice, four triangles from two)
        var overlap = Assert.Throws<ArgumentException>(() => GlbDisconnectedParts.FuseGroups(src, new List<GlbDisconnectedParts.FuseJob> {
            new GlbDisconnectedParts.FuseJob { NodeIndices = new[] { 0, 1 } }, new GlbDisconnectedParts.FuseJob { NodeIndices = new[] { 1, 2 } } }, 0.001, out _, null));
        Assert.Contains("Node 1 is in group 0 and group 1", overlap.Message);
        // the timing line charges the parse and the weld where they run
        string timingLine = results[0].Details.First(d => d.StartsWith("timing: "));
        Assert.StartsWith("timing: parse ", timingLine); Assert.Contains("; weld ", timingLine);
        // the tick reports the planned count on the calling thread and ends at the total
        int last = -1; int ticks = 0;
        GlbDisconnectedParts.FuseGroups(src, new List<GlbDisconnectedParts.FuseJob> { new GlbDisconnectedParts.FuseJob { NodeIndices = new[] { 0, 1 } } }, 0.001, out _, n => { last = n; ticks++; });
        Assert.Equal(1, last); Assert.True(ticks >= 1);
    }

    [Fact]
    public void RemoveMeshes_strips_the_marked_nodes_meshes_and_nothing_else()
    {
        var a = Quad("A", 0, 1, 0, 1, 0); var b = Quad("B", 2, 3, 0, 1, 0); b.Translation = new double[] { 5, 0, 0 };
        var r = GlbDisconnectedParts.RemoveMeshes(BuildGlb(a, b), new HashSet<int> { 1 });
        Assert.True(r.Changed); Assert.Equal(1, r.NodesSplit);
        Assert.Equal("Removed 1 part(s): B", r.Details[0]);
        var g = Read(r.Bytes);
        Assert.NotNull(g.Node("A")["mesh"]);
        Assert.Null(g.Node("B")["mesh"]); Assert.Equal(5.0, (double)g.Node("B")["translation"][0]);   // the node stays, with its transform
        Assert.Single((JArray)g.Root["meshes"]);              // and its mesh data goes with it: nothing can reach it any more (was left as an orphan until 2026-10-02)
        Assert.StartsWith("Compacted: 1 unused mesh(es)", r.Details[1]);
        // a node without a mesh, or out of range: reported, nothing written
        var none = GlbDisconnectedParts.RemoveMeshes(r.Bytes, new HashSet<int> { 1, 7 });
        Assert.False(none.Changed); Assert.Null(none.Bytes); Assert.Equal(2, none.Warnings.Count);
        Assert.Throws<ArgumentException>(() => GlbDisconnectedParts.RemoveMeshes(r.Bytes, new HashSet<int>()));
    }

    [Fact]
    public void A_neighbour_a_metre_above_a_roof_is_not_its_twin()
    {
        // 2026-09-19, the Romanic's bridge deck: a roof region facing UP and correct as authored found the deckhouse's
        // undersides 0.7 % of the length above it and the twin rule turned it over ("twin in front") while its own
        // inside-out score read +0.55. Every genuine double skin measured on the ship has its twin within a third of the
        // old 1 % reach; the reach is 0.5 % now. Roof 10 x 10 at y = 8 above a hull box (the frame); a downward
        // "ceiling" 0.07 above it — 0.7 % of the 10 m length — is a neighbour: the roof keeps its winding.
        var hull = Box("Hull", 6, 0, 0, 0, inward: false);
        var roof = new Part { Name = "Roof", Positions = new float[] { 0, 8, 0,  10, 8, 0,  10, 8, 10,  0, 8, 10 }, Indices = new[] { 0, 2, 1, 0, 3, 2 } };            // faces UP
        var ceiling = new Part { Name = "Ceiling", Positions = new float[] { 0, 8.07f, 0,  10, 8.07f, 0,  10, 8.07f, 10,  0, 8.07f, 10 }, Indices = new[] { 0, 1, 2, 0, 2, 3 } };   // faces DOWN, 0.07 above
        var r = GlbDisconnectedParts.FuseNodes(BuildGlb(hull, roof, ceiling), new[] { 1, 2 }, 0.0);
        var g = Read(r.Bytes);
        var prim = (JObject)g.Primitives(g.Node("Roof_Fused"))[0];
        // the fused mesh carries both parts; the roof's two triangles are the ones at y = 8 — every one must still face UP
        var fn = FaceNormals(g, prim);
        float[] pos = g.Floats(((JObject)prim["attributes"]).Value<int>("POSITION"), 3);
        var idx = g.Indices(prim.Value<int>("indices"));
        int roofUp = 0, roofDown = 0;
        for (int t = 0; t < fn.Count; t++)
        {
            float y = pos[(int)idx[t * 3] * 3 + 1];
            if (Math.Abs(y - 8f) > 1e-4f) continue;
            if (fn[t][1] > 0) roofUp++; else roofDown++;
        }
        Assert.Equal(2, roofUp); Assert.Equal(0, roofDown);
    }

    // ---- the native column and twin kernels (native/hafcolumn.cpp, native/haftwin.cpp, 2026-10-25) ----

    // Every fixture here fused twice - with the native kernels, then with the managed twins - and the written bytes
    // compared. The set reaches both kernels: the deck that asks the column from above (with a frame of other nodes as
    // occluders), the doubled and open boxes the twin census pairs, inward and outward boxes, and a broadside.
    [Fact]
    public void The_native_column_and_twin_kernels_write_the_managed_fuse_byte_for_byte()
    {
        Assert.True(HafNativeKernels.Available, HafNativeKernels.Status);
        var cases = new List<(byte[] src, int[] nodes, double weld)>
        {
            (BuildGlb(Box("Hull", 400, -200, -450, -200, inward: false),
                      Wall("Tub", new (float x, float z)[] { (0f, 0f), (0f, 10f), (10f, 10f), (10f, 0f), (0f, 0f) }, 0, 10, 1, new[] { 1, 1, 1, 1 }, flip: false),
                      Level("Tub", 0, 10, 0, 10, 0, down: false)), new[] { 1, 2 }, 0.0),
            (BuildGlb(OpenBox("Outer", 2, 0, 0, 0, inward: false), OpenBox("Inner", 1.9f, 0.05f, 0.05f, 0.05f, inward: true)), new[] { 0, 1 }, 0.001),
            (BuildGlb(Box("A", 2, 0, 0, 0, inward: true), Box("B", 2, 3, 0, 0, inward: false)), new[] { 0, 1 }, 0.001),
            (BuildGlb(Box("Roof", 50, -20, 20, -20, inward: false), OpenBox("Tray", 4, 0, 0, 0, inward: true)), new[] { 1 }, 0.001),
        };
        long columnBefore = HafNativeKernels.ColumnIndex.QueryCalls, twinBefore = HafNativeKernels.TwinTicks;
        int builtBefore = HafNativeKernels.ColumnIndex.Built, disposedBefore = HafNativeKernels.ColumnIndex.Disposed;
        long sideBefore = HafNativeKernels.SideIndex.QueryCalls, weldBefore = HafNativeKernels.WeldCalls;
        int sideBuiltBefore = HafNativeKernels.SideIndex.Built, sideDisposedBefore = HafNativeKernels.SideIndex.Disposed;
        foreach (var (src, nodes, weld) in cases)
        {
            byte[] native = GlbDisconnectedParts.FuseNodes(src, nodes, weld).Bytes, managed = null;
            bool was = HafNativeKernels.Available;
            HafNativeKernels.Available = false;
            try { managed = GlbDisconnectedParts.FuseNodes(src, nodes, weld).Bytes; }
            finally { HafNativeKernels.Available = was; }
            Assert.NotNull(native);
            Assert.Equal(managed, native);
        }
        Assert.True(HafNativeKernels.ColumnIndex.QueryCalls > columnBefore, "no fixture asked the native column");
        // every plan released its index on the way out - counted only on the owner's Dispose, so a finalizer that happens to run
        // first cannot stand in for it (a plant that never registered the index passed a live-instance count)
        Assert.True(HafNativeKernels.ColumnIndex.Built > builtBefore, "no column index was built");
        Assert.Equal(HafNativeKernels.ColumnIndex.Built - builtBefore, HafNativeKernels.ColumnIndex.Disposed - disposedBefore);
        Assert.True(HafNativeKernels.TwinTicks > twinBefore, "the native twin census never ran");
        // the weld (native/hafweld.cpp) and the side ladder (hafcolumn.cpp, 2026-10-27) are on the same native path and released the same way
        Assert.True(HafNativeKernels.WeldCalls > weldBefore, "the native weld never ran");
        Assert.True(HafNativeKernels.SideIndex.QueryCalls > sideBefore, "no fixture asked the native side view");
        Assert.True(HafNativeKernels.SideIndex.Built > sideBuiltBefore, "no side index was built");
        Assert.Equal(HafNativeKernels.SideIndex.Built - sideBuiltBefore, HafNativeKernels.SideIndex.Disposed - sideDisposedBefore);
    }

    // ---- the occluders read once per fuse (GlbDisconnectedParts.Occluders.cs, 2026-10-26) ----

    [Fact]
    public void A_cached_empty_frame_uses_each_groups_vertices_without_reading_the_file_again()
    {
        var source = BuildGlb(Enumerable.Range(0, 500).Select(i => new Part {
            Name = "Point" + i, Positions = new float[9], Indices = new[] { 0, 1, 2 }
        }).ToArray());   // triangles exist, but none has area: the frame must use each group's fallback
        var cache = new GlbDisconnectedParts.OccluderCache(source);
        var root = cache.Document.Root; var nodes = (JArray)root["nodes"]; var meshes = (JArray)root["meshes"];
        var first = new List<GlbDisconnectedParts.Vec3> {
            new GlbDisconnectedParts.Vec3(), new GlbDisconnectedParts.Vec3 { X = 4, Y = 2, Z = 1 }, new GlbDisconnectedParts.Vec3()
        };
        cache.Belly(nodes, meshes, new GlbDisconnectedParts.Accessors(root, cache.Bin), first, first.Count, null, out int length, out int width, out double centre, out double belly, out double floor);
        Assert.Equal(0, length); Assert.Equal(2, width); Assert.Equal(0.5, centre, 9); Assert.Equal(0.5, belly, 9); Assert.Equal(0.1, floor, 9);
        var second = new List<GlbDisconnectedParts.Vec3> {
            new GlbDisconnectedParts.Vec3 { Y = 10, Z = 10 }, new GlbDisconnectedParts.Vec3 { X = 1, Y = 18, Z = 30 }, new GlbDisconnectedParts.Vec3 { Y = 10, Z = 10 }
        };
        var reader = new GlbDisconnectedParts.Accessors(root, cache.Bin);
        var allocated = (Func<long>)Delegate.CreateDelegate(typeof(Func<long>), typeof(GC).GetMethod("GetAllocatedBytesForCurrentThread"));
        long before = allocated();
        cache.Belly(nodes, meshes, reader, second, second.Count, null, out length, out width, out centre, out belly, out floor);
        long bytes = allocated() - before;
        Assert.Equal(2, length); Assert.Equal(0, width); Assert.Equal(0.5, centre, 9); Assert.Equal(12, belly, 9); Assert.Equal(10.4, floor, 9);
        Assert.Equal(1, GlbDisconnectedParts.CountsOf(source).BellyReads);
        Assert.InRange(bytes, 0, 32768);   // tiny fallback scratch; resampling 500 nodes allocates hundreds of KB
    }

    // A group sees every other node of the file as segments in node order, numbered as the per-group read numbered them, and
    // its bounds are those nodes' corners only (the group's own pre-weld corners stay out: they would move the skin and the cell).
    [Fact]
    public void A_groups_occluder_view_is_the_other_nodes_in_order_with_their_bounds_alone()
    {
        var src = BuildGlb(Box("A", 1, 0, 0, 0, inward: false), Box("B", 1, 10, 0, 0, inward: false), Box("C", 1, 0, 40, 0, inward: false));
        var cache = new GlbDisconnectedParts.OccluderCache(src);
        var lo = new[] { double.PositiveInfinity, double.PositiveInfinity, double.PositiveInfinity }; var hi = new[] { double.NegativeInfinity, double.NegativeInfinity, double.NegativeInfinity };
        var view = cache.View(new HashSet<int> { 1 }, lo, hi);
        Assert.Equal(new[] { 0, 2 }, view.NodeOf);
        Assert.Equal(2 * 12 * 3, view.Count);                      // two boxes of twelve triangles, three corners each
        Assert.Equal(0.0, view[0].X, 9); Assert.Equal(40.0, view[36].Y, 9);   // corner 36 is node C's first: the segments follow node order
        Assert.Equal(0.0, lo[0], 9); Assert.Equal(1.0, hi[0], 9);  // node B at x 10..11 is the group's own and out of the bounds
        Assert.Equal(0.0, lo[1], 9); Assert.Equal(41.0, hi[1], 9);
        var again = cache.View(new HashSet<int> { 0, 2 }, new[] { double.PositiveInfinity, double.PositiveInfinity, double.PositiveInfinity }, new[] { double.NegativeInfinity, double.NegativeInfinity, double.NegativeInfinity });
        Assert.Equal(new[] { 1 }, again.NodeOf); Assert.Same(view.Segments[0], cache.View(new HashSet<int> { 1 }, lo, hi).Segments[0]);   // read once, shared
    }

    // A private cache must not expand selected geometry that no query will read.
    [Fact]
    public void A_single_groups_cache_does_not_read_or_allocate_its_own_triangles()
    {
        var own = Box("Own", 1, 0, 0, 0, inward: false);
        own.Indices = Enumerable.Range(0, 10000).SelectMany(_ => own.Indices).ToArray();
        var src = BuildGlb(own, Box("Other", 1, 10, 0, 0, inward: false));
        var excluded = new HashSet<int> { 0 };
        GlbDisconnectedParts.OccluderView View() => new GlbDisconnectedParts.OccluderCache(src, excluded).View(
            excluded, new[] { double.PositiveInfinity, double.PositiveInfinity, double.PositiveInfinity },
            new[] { double.NegativeInfinity, double.NegativeInfinity, double.NegativeInfinity });
        View();
        var counter = (Func<long>)Delegate.CreateDelegate(typeof(Func<long>), typeof(GC).GetMethod("GetAllocatedBytesForCurrentThread"));
        long before = counter();
        var view = View();
        long bytes = counter() - before;
        Assert.Equal(new[] { 1 }, view.NodeOf);
        Assert.Equal(36, view.Count);
        // Allow parsing/copying the file and fixed scratch; expanding Own's 120k triangles into double corners costs 25+ MB.
        Assert.True(bytes < 4L * src.Length + 262144, "Excluded triangles allocated " + bytes + " bytes for a " + src.Length + " byte file");
    }

    // Several groups planned at once through one cache fuse to the same bytes as each group planned alone (its own read).
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void Groups_sharing_one_occluder_read_fuse_as_groups_reading_for_themselves(bool nativeKernels)
    {
        bool was = HafNativeKernels.Available;
        Assert.True(was, HafNativeKernels.Status);
        HafNativeKernels.Available = nativeKernels;
        try
        {
            var hull = Box("Hull", 400, -200, -450, -200, inward: false);
            var walls = Wall("Tub", new (float x, float z)[] { (0f, 0f), (0f, 10f), (10f, 10f), (10f, 0f), (0f, 0f) }, 0, 10, 1, new[] { 1, 1, 1, 1 }, flip: false);
            var floor = Level("Tub", 0, 10, 0, 10, 0, down: false);
            var lid = OpenBox("Lid", 4, 20, 0, 20, inward: true);
            var src = BuildGlb(hull, walls, floor, lid);
            var jobs = new List<GlbDisconnectedParts.FuseJob> {
                new GlbDisconnectedParts.FuseJob { NodeIndices = new[] { 1, 2 }, Name = "Tub_Fused" },
                new GlbDisconnectedParts.FuseJob { NodeIndices = new[] { 3 }, Name = "Lid_Fused" } };
            var counts = GlbDisconnectedParts.CountsOf(src); int parsesBefore = counts.Parses, bellyBefore = counts.BellyReads;
            byte[] together = GlbDisconnectedParts.FuseGroups(src, jobs, 0.0, out var results);
            // the source is parsed twice whatever the group count - the groups' shared read and the apply's own (the written
            // file's validation parses the output, another array) - and the model's frame is read once (2026-10-27: every
            // group used to parse the file and sample the frame for itself)
            Assert.Equal(2, counts.Parses - parsesBefore);
            Assert.Equal(1, counts.BellyReads - bellyBefore);
            var aloneTub = GlbDisconnectedParts.FuseNodes(src, new[] { 1, 2 }, 0.0, "Tub_Fused");
            var aloneLid = GlbDisconnectedParts.FuseNodes(src, new[] { 3 }, 0.0, "Lid_Fused");
            Assert.Equal(aloneTub.FacesRewound, results[0].FacesRewound); Assert.Equal(aloneLid.FacesRewound, results[1].FacesRewound);
            Assert.Equal(FusedFaces(aloneTub, "Tub_Fused").Select(f => string.Join(",", f.n.Select(v => v.ToString("R")))).ToList(),
                         FusedFaces(new GlbDisconnectedParts.Result { Bytes = together }, "Tub_Fused").Select(f => string.Join(",", f.n.Select(v => v.ToString("R")))).ToList());
            Assert.Equal(FusedFaces(aloneLid, "Lid_Fused").Select(f => string.Join(",", f.n.Select(v => v.ToString("R")))).ToList(),
                         FusedFaces(new GlbDisconnectedParts.Result { Bytes = together }, "Lid_Fused").Select(f => string.Join(",", f.n.Select(v => v.ToString("R")))).ToList());
            Assert.Equal(aloneTub.Bytes, GlbDisconnectedParts.FuseGroups(src, new[] { jobs[0] }, 0.0, out _));
            Assert.Equal(aloneLid.Bytes, GlbDisconnectedParts.FuseGroups(src, new[] { jobs[1] }, 0.0, out _));
        }
        finally { HafNativeKernels.Available = was; }
    }

    // ---- the groups' schedule (FuseGroups, 2026-10-26): a few workers, largest group first ----

    // The order the groups are planned in cannot change a result: the same eight-group fuse written with one, four and
    // eight workers is the same bytes.
    [Fact]
    public void The_fuse_writes_the_same_bytes_whatever_the_number_of_group_workers()
    {
        var parts = new List<Part>(); var jobs = new List<GlbDisconnectedParts.FuseJob>();
        for (int g = 0; g < 8; g++)
        {
            var nodes = new List<int>();
            for (int k = 0; k <= g % 3; k++) { nodes.Add(parts.Count); parts.Add(k % 2 == 0 ? Box("B" + g + "_" + k, 1 + k, g * 6, 0, 0, inward: g % 2 == 0) : OpenBox("O" + g + "_" + k, 1.5f, g * 6, 0.2f, 0.2f, inward: true)); }
            jobs.Add(new GlbDisconnectedParts.FuseJob { NodeIndices = nodes, Name = "G" + g + "_Fused" });
        }
        byte[] src = BuildGlb(parts.ToArray());
        int was = GlbDisconnectedParts.FuseGroupWorkers;
        try
        {
            var written = new List<byte[]>();
            foreach (int workers in new[] { 1, 4, 8 })
            {
                GlbDisconnectedParts.FuseGroupWorkers = workers;
                written.Add(GlbDisconnectedParts.FuseGroups(src, jobs, 0.001, out var _));
            }
            Assert.Equal(written[0], written[1]); Assert.Equal(written[0], written[2]);
        }
        finally { GlbDisconnectedParts.FuseGroupWorkers = was; }
    }

    // A failure is still reported for the first group in GROUP order, although the largest group is now planned first:
    // group 0 (one bad node index) and group 2 (three parts, one with morph targets) both fail; group 2 fails first in time.
    [Fact]
    public void The_first_failing_group_in_group_order_is_reported_whatever_ran_first()
    {
        var a = Box("A", 1, 0, 0, 0, inward: false); var b = Box("B", 1, 3, 0, 0, inward: false); var c = Box("C", 1, 6, 0, 0, inward: false);
        var d = Box("D", 1, 9, 0, 0, inward: false);
        byte[] src = SkWithMorphTargets(BuildGlb(a, b, c, d), 3);
        var jobs = new List<GlbDisconnectedParts.FuseJob> {
            new GlbDisconnectedParts.FuseJob { NodeIndices = new[] { 999 }, Name = "First_Fused" },
            new GlbDisconnectedParts.FuseJob { NodeIndices = new[] { 0 }, Name = "Fine_Fused" },
            new GlbDisconnectedParts.FuseJob { NodeIndices = new[] { 1, 2, 3 }, Name = "Large_Fused" } };
        int was = GlbDisconnectedParts.FuseGroupWorkers;
        try
        {
            foreach (int workers in new[] { 1, 3 })
            {
                GlbDisconnectedParts.FuseGroupWorkers = workers;
                var thrown = Assert.ThrowsAny<Exception>(() => GlbDisconnectedParts.FuseGroups(src, jobs, 0.001, out var _));
                Assert.Equal("Node index is out of range.", thrown.Message);
            }
        }
        finally { GlbDisconnectedParts.FuseGroupWorkers = was; }
    }

    // ---- parts that share their vertex buffers (2026-12-02, the Barbaros) ----
    // The Workshop's Split writes a child as an index accessor of its own into the PARENT's vertex accessors: 2,035
    // children over six buffers, and the fuse gathered nearly every one as the 138,456, 86,867 or 15,752 vertices of
    // the buffer it points into - 178 million vertices between the 20 groups for a file that holds 242,683, the
    // editor at 24.6 GB. The same parts in that form: ONE
    // POSITION accessor (and one NORMAL accessor when every part has normals) holding every part's vertices one after
    // another, each part a node whose primitive names its own vertices in it.
    static byte[] BuildSharedGlb(params Part[] parts)
    {
        var bin = new List<byte>();
        var accessors = new JArray(); var views = new JArray(); var meshes = new JArray(); var nodes = new JArray(); var sceneNodes = new JArray();
        int View(int offset, int length, int target) { views.Add(new JObject { ["buffer"] = 0, ["byteOffset"] = offset, ["byteLength"] = length, ["target"] = target }); return views.Count - 1; }
        int total = parts.Sum(p => p.Positions.Length / 3);
        foreach (Part part in parts) foreach (float f in part.Positions) bin.AddRange(BitConverter.GetBytes(f));
        accessors.Add(new JObject { ["bufferView"] = View(0, total * 12, 34962), ["componentType"] = 5126, ["count"] = total, ["type"] = "VEC3" });
        int normals = -1;
        if (parts.All(p => p.Normals != null))
        {
            int off = bin.Count; foreach (Part part in parts) foreach (float f in part.Normals) bin.AddRange(BitConverter.GetBytes(f));
            accessors.Add(new JObject { ["bufferView"] = View(off, total * 12, 34962), ["componentType"] = 5126, ["count"] = total, ["type"] = "VEC3" });
            normals = accessors.Count - 1;
        }
        int baseVertex = 0;
        foreach (Part part in parts)
        {
            int vcount = part.Positions.Length / 3;
            int[] indices = part.Indices ?? Enumerable.Range(0, vcount).ToArray();
            int off = bin.Count; foreach (int i in indices) bin.AddRange(BitConverter.GetBytes((ushort)(baseVertex + i)));
            while ((bin.Count & 3) != 0) bin.Add(0);
            accessors.Add(new JObject { ["bufferView"] = View(off, indices.Length * 2, 34963), ["componentType"] = 5123, ["count"] = indices.Length, ["type"] = "SCALAR" });
            var attrs = new JObject { ["POSITION"] = 0 };
            if (normals >= 0) attrs["NORMAL"] = normals;
            var prim = new JObject { ["attributes"] = attrs, ["indices"] = accessors.Count - 1 };
            if (part.Material >= 0) prim["material"] = part.Material;
            meshes.Add(new JObject { ["name"] = part.Name + "Mesh", ["primitives"] = new JArray { prim } });
            var node = new JObject { ["name"] = part.Name, ["mesh"] = meshes.Count - 1 };
            if (part.Translation != null) node["translation"] = new JArray(part.Translation);
            if (part.Scale != null) node["scale"] = new JArray(part.Scale);
            nodes.Add(node); sceneNodes.Add(nodes.Count - 1);
            baseVertex += vcount;
        }
        var root = new JObject
        {
            ["asset"] = new JObject { ["version"] = "2.0" }, ["scene"] = 0,
            ["scenes"] = new JArray { new JObject { ["nodes"] = sceneNodes } },
            ["nodes"] = nodes, ["meshes"] = meshes, ["accessors"] = accessors, ["bufferViews"] = views,
            ["buffers"] = new JArray { new JObject { ["byteLength"] = bin.Count } },
            ["materials"] = new JArray { new JObject { ["name"] = "m0" }, new JObject { ["name"] = "m1" } },
        };
        return WriteGlb(root, bin.ToArray());
    }

    // the written mesh of a fused node, primitive by primitive: positions, normals, indices
    static List<(float[] Positions, float[] Normals, uint[] Indices)> WrittenMesh(byte[] glb, string nodeName)
    {
        var g = Read(glb);
        return g.Primitives(g.Node(nodeName)).OfType<JObject>().Select(p =>
            (g.Floats(((JObject)p["attributes"]).Value<int>("POSITION"), 3), g.Floats(((JObject)p["attributes"]).Value<int>("NORMAL"), 3), g.Indices(p.Value<int>("indices")))).ToList();
    }

    static void AssertSameWrittenMesh(byte[] expected, byte[] actual, string nodeName)
    {
        var e = WrittenMesh(expected, nodeName); var a = WrittenMesh(actual, nodeName);
        Assert.Equal(e.Count, a.Count);
        for (int i = 0; i < e.Count; i++) { Assert.Equal(e[i].Positions, a[i].Positions); Assert.Equal(e[i].Normals, a[i].Normals); Assert.Equal(e[i].Indices, a[i].Indices); }
    }

    // what the fuse says of its result: not how long it took, nor how many of the SOURCE's accessors the written file
    // left out, nor what it held of the buffers beside what it names (one buffer for all or one per part is the very
    // thing these fixtures vary)
    static List<string> DetailsWithoutTimings(GlbDisconnectedParts.Result r) => r.Details.Where(d => !d.StartsWith("timing:") && !d.StartsWith("Compacted: ") && !d.StartsWith("shared buffers: ")).ToList();

    static Part[] FiveQuadsInARow() => Enumerable.Range(0, 5).Select(i => Quad(((char)('A' + i)).ToString(), i, i + 1, 0, 1, 0)).ToArray();

    [Fact]
    public void A_part_is_read_by_the_vertices_its_triangles_name_not_by_the_whole_buffer_it_points_into()
    {
        // five quads in a row, x 0..5, each its own part, every seam coincident: 20 vertices, 12 once welded
        var own = GlbDisconnectedParts.FuseNodes(BuildGlb(FiveQuadsInARow()), new[] { 0, 1, 2, 3, 4 }, 0.0);
        var shared = GlbDisconnectedParts.FuseNodes(BuildSharedGlb(FiveQuadsInARow()), new[] { 0, 1, 2, 3, 4 }, 0.0);
        Assert.Equal(20, own.VerticesBefore); Assert.Equal(12, own.VerticesAfter);
        // five primitives over one 20-vertex accessor were gathered as 100 vertices, 80 of them named by no triangle of the part
        Assert.Equal(20, shared.VerticesBefore); Assert.Equal(12, shared.VerticesAfter);
        Assert.Equal(100L, shared.SourceAccessorVertices);
        Assert.Equal(20L, own.SourceAccessorVertices);
        Assert.Equal(own.IslandsBefore, shared.IslandsBefore); Assert.Equal(1, shared.IslandsAfter);
        AssertSameWrittenMesh(own.Bytes, shared.Bytes, "A_Fused");
        // ...and the lap test counts a part's own vertices: A and E share one edge of two (50 %, no candidate), B, C and
        // D both (100 %), and no face lies on a neighbour. With the buffer's other 16 vertices counted as each part's
        // own, every part read "100% verts shared", A and E among them.
        string stitched = "stitched parts: " + string.Join("; ", new[] { "B", "C", "D" }.Select(n => n + " 100% verts shared, 0% of its touching faces lying on them"));
        Assert.Contains(stitched, own.Details); Assert.Contains(stitched, shared.Details);
        Assert.Equal(DetailsWithoutTimings(own), DetailsWithoutTimings(shared));
        Assert.Equal(own.Warnings, shared.Warnings);
    }

    [Fact]
    public void The_Workshop_filter_counts_referenced_vertices_per_primitive()
    {
        var src = Read(BuildSharedGlb(FiveQuadsInARow()));
        var meshes = (JArray)src.Root["meshes"];
        var first = (JArray)meshes[0]["primitives"];
        // The second primitive of the first mesh reuses the same source vertices, with a different material.
        var second = (JObject)first[0].DeepClone();
        second["material"] = 1;
        first.Add(second);
        // Keep the declared count for an unsupported part, and show zero for a readable empty primitive.
        meshes[3]["primitives"][0]["mode"] = 1;
        int emptyIndices = meshes[4]["primitives"][0].Value<int>("indices");
        src.Root["accessors"][emptyIndices]["count"] = 0;
        byte[] glb = WriteGlb(src.Root, src.Bin);

        var parts = GlbDisconnectedParts.Analyze(glb);
        Assert.Equal(new[] { 8, 4, 4, 20, 0 }, parts.Select(p => p.Vertices).ToArray());
        Assert.NotNull(parts[3].Blocked);
        Assert.Null(parts[4].Blocked);
        Assert.Equal(parts[0].Vertices, GlbDisconnectedParts.FuseNodes(glb, new[] { 0 }, 0.0).VerticesBefore);
    }

    [Fact]
    public void The_Workshop_filter_counts_an_unindexed_part_by_its_buffer()
    {
        // two triangles as six vertices with no index accessor, then the same buffer again through the next part's
        // indices, which name four of the six: 6 + 4 for the row, as a fuse of that part reports
        var soup = new Part { Name = "Soup", Positions = new float[] { 0, 0, 0,  1, 0, 0,  1, 1, 0,   0, 0, 0,  1, 1, 0,  0, 1, 0 }, Indices = new[] { 0, 1, 2, 3, 4, 5 } };
        var src = Read(BuildGlb(soup, Quad("Next", 1, 2, 0, 1, 0)));
        var primitives = (JArray)src.Root["meshes"][0]["primitives"];
        ((JObject)primitives[0]).Remove("indices");
        byte[] alone = WriteGlb(src.Root, src.Bin);
        Assert.Equal(new[] { 6, 4 }, GlbDisconnectedParts.Analyze(alone).Select(p => p.Vertices).ToArray());
        Assert.Equal(6, GlbDisconnectedParts.FuseNodes(alone, new[] { 0 }, 0.0).VerticesBefore);

        var again = (JObject)primitives[0].DeepClone();
        again["indices"] = src.Root["meshes"][1]["primitives"][0].Value<int>("indices");
        primitives.Add(again);
        byte[] both = WriteGlb(src.Root, src.Bin);
        Assert.Equal(new[] { 10, 4 }, GlbDisconnectedParts.Analyze(both).Select(p => p.Vertices).ToArray());
        Assert.Equal(10, GlbDisconnectedParts.FuseNodes(both, new[] { 0 }, 0.0).VerticesBefore);
    }

    [Fact]
    public void An_empty_fuse_does_not_materialize_unnamed_vertices()
    {
        var part = Quad("Empty", 0, 1, 0, 1, 0);
        part.Indices = Array.Empty<int>();
        var result = GlbDisconnectedParts.FuseNodes(BuildSharedGlb(part), new[] { 0 }, 0.0);
        Assert.Equal(0, result.SourceTriangles);
        Assert.Equal(4L, result.SourceAccessorVertices);
        Assert.Equal(0, result.GhostVertices);
        Assert.Contains(result.Warnings, warning => warning.StartsWith("Nothing to fuse"));
    }

    [Fact]
    public void The_fuses_lists_are_sized_by_what_the_indices_can_name()
    {
        // a primitive names no more vertices than it has indices: 5 x min(20, 6), where the accessor counts gave 5 x 20
        foreach (var (glb, vertices) in new[] { (BuildSharedGlb(FiveQuadsInARow()), 30), (BuildGlb(FiveQuadsInARow()), 20) })
        {
            var g = Read(glb);
            GlbDisconnectedParts.CountGathered((JArray)g.Root["nodes"], (JArray)g.Root["meshes"], new GlbDisconnectedParts.Accessors(g.Root, g.Bin), new List<int> { 0, 1, 2, 3, 4 }, out int v, out int i);
            Assert.Equal(vertices, v); Assert.Equal(30, i);
        }
    }

    [Fact]
    public void A_group_cut_from_a_shared_buffer_is_still_measured_by_the_whole_buffers_length()
    {
        // A and B 0.3 apart, and a third part 100 away in the same buffer that is NOT fused. The weld is a share of
        // `longest`, and `longest` was always the box of everything gathered - for a Split child the mesh it was cut
        // from. Every fused file on disk was written by that length and the twin reach and the lap distance were tuned
        // with it, so it stays: 5 permille of 100 is 0.5 and closes the gap...
        Part[] Parts() => new[] { Quad("A", 0, 1, 0, 1, 0), Quad("B", 1.3f, 2.3f, 0, 1, 0), Quad("Far", 99, 100, 0, 1, 0) };
        var shared = GlbDisconnectedParts.FuseNodes(BuildSharedGlb(Parts()), new[] { 0, 1 }, 0.005);
        Assert.Equal(8, shared.VerticesBefore);   // ...while the third part's vertices are in no list
        Assert.Equal(1, shared.IslandsAfter); Assert.Equal(6, shared.VerticesAfter);
        Assert.Contains("5‰ of 100)", shared.Details[0]);
        // ...where the same two parts in buffers of their own are 2.3 long, 5 permille is 0.0115, and they stay apart
        var own = GlbDisconnectedParts.FuseNodes(BuildGlb(Parts()), new[] { 0, 1 }, 0.005);
        Assert.Equal(2, own.IslandsAfter); Assert.Equal(8, own.VerticesAfter);
        Assert.Contains("5‰ of 2.3)", own.Details[0]);
    }

    // the x of every written vertex of a fused node, ascending and distinct to five decimals
    static double[] WrittenXs(byte[] glb, string nodeName) =>
        WrittenMesh(glb, nodeName).SelectMany(m => Enumerable.Range(0, m.Positions.Length / 3).Select(i => Math.Round((double)m.Positions[3 * i], 5))).Distinct().OrderBy(x => x).ToArray();

    [Fact]
    public void Vertices_no_triangle_of_the_group_names_still_take_part_in_the_weld_as_they_always_did()
    {
        // KEPT ON PURPOSE, and locked here so that it changes only when somebody decides it should. A ends at x 1, B
        // starts at 1.2, and a sliver 1.05..1.10 that is NOT in the group lies between them in the same buffer. At 7 %
        // of 2.2 the weld is 0.154: wider than every step along the sliver (0.05, 0.05, 0.1), narrower than the gap
        // itself (0.2). The old gather held the whole buffer once per part, so the sliver's vertices stood in the
        // group's lists and chained A to B: one island, the seam at the mean of the four places, each held twice
        // (two parts read the buffer) - (2x1 + 2x1.05 + 2x1.10 + 2x1.2) / 8 = 1.0875. Leaving such vertices out moved
        // 16 of 34 fused ships (docs/Testing.md), so the buffer is now held ONCE with those weights and the answer is
        // the same.
        Part[] Parts() => new[] { Quad("A", 0, 1, 0, 1, 0), Quad("Sliver", 1.05f, 1.10f, 0, 1, 0), Quad("B", 1.2f, 2.2f, 0, 1, 0) };
        var shared = GlbDisconnectedParts.FuseNodes(BuildSharedGlb(Parts()), new[] { 0, 2 }, 0.07);
        Assert.Equal(8, shared.VerticesBefore);   // the sliver is in no part's count...
        Assert.Equal(1, shared.IslandsAfter); Assert.Equal(6, shared.VerticesAfter);   // ...and welds them all the same
        Assert.Equal(new[] { 0.0, 1.0875, 2.2 }, WrittenXs(shared.Bytes, "A_Fused"));
        Assert.Equal(2.0, shared.SurfaceBefore, 5); Assert.Equal(2.2, shared.SurfaceAfter, 5);
        // the same parts in buffers of their own never had the sliver in their lists: two islands, nothing moved
        var own = GlbDisconnectedParts.FuseNodes(BuildGlb(Parts()), new[] { 0, 2 }, 0.07);
        Assert.Equal(2, own.IslandsAfter);
        Assert.Equal(new[] { 0.0, 1.0, 1.2, 2.2 }, WrittenXs(own.Bytes, "A_Fused"));
    }

    [Fact]
    public void A_vertex_weighs_in_the_weld_by_the_copies_the_old_gather_held_of_it()
    {
        // The same seam with unequal weights. A and C read the buffer under one matrix (two copies of each of its
        // vertices, named or not); B is cut from the same buffer but stands under a matrix of its own, 4 to the left
        // (ONE copy of the buffer, shifted - its other vertices land between x -4 and -2.9, far from the seam).
        // The seam's class: A's corner at 1 twice (its own and C's copy), the sliver's 1.05 and 1.10 twice each, B's
        // corner at 1.2 once - (2x1 + 2x1.05 + 2x1.10 + 1.2) / 7 = 1.07143. Every vertex counted once gives 1.0875.
        var b = Quad("B", 5.2f, 6.2f, 0, 1, 0); b.Translation = new double[] { -4, 0, 0 };
        var parts = new[] { Quad("A", 0, 1, 0, 1, 0), Quad("Sliver", 1.05f, 1.10f, 0, 1, 0), b, Quad("C", 0, 1, 3, 4, 0) };
        // everything gathered spans x -4 (B's copy of A) .. 6.2 (A's copy of B, unshifted): 10.2 long, 1.5 % = 0.153
        var shared = GlbDisconnectedParts.FuseNodes(BuildSharedGlb(parts), new[] { 0, 2, 3 }, 0.015);
        Assert.Equal(12, shared.VerticesBefore);
        Assert.Contains("15‰ of 10.2)", shared.Details[0]);
        Assert.Equal(2, shared.IslandsAfter);   // A with B, and C on its own
        Assert.Equal(new[] { 0.0, 1.0, 1.07143, 2.2 }, WrittenXs(shared.Bytes, "A_Fused"));   // 0 and 1: C's corners, and A's far edge
    }

    [Fact]
    public void A_buffer_is_kept_once_for_the_weld_and_a_vertex_every_part_names_not_at_all()
    {
        // five parts over one 20-vertex buffer: each vertex is named by one of them and stood as a ghost in the other
        // four copies - 20 ghosts, once each, where the old gather held 80
        var five = GlbDisconnectedParts.FuseNodes(BuildSharedGlb(FiveQuadsInARow()), new[] { 0, 1, 2, 3, 4 }, 0.0);
        Assert.Equal(20, five.GhostVertices);
        // ...and the report says what was held, in the last line of the fuse's own: the first counts only what the triangles name
        Assert.Equal("shared buffers: 20 vertices named by this group's triangles; 20 more were kept for the weld and are not written (1 buffer(s), each once per matrix it is read with)", five.Details.Last(d => !d.StartsWith("Compacted: ")));
        // buffers of their own, every vertex named: none, and no such line
        var ownFive = GlbDisconnectedParts.FuseNodes(BuildGlb(FiveQuadsInARow()), new[] { 0, 1, 2, 3, 4 }, 0.0);
        Assert.Equal(0, ownFive.GhostVertices);
        Assert.DoesNotContain(ownFive.Details, d => d.StartsWith("shared buffers: "));
        // two of the five, the first under a matrix of its own: the buffer is kept once for EACH matrix it is read
        // with (2 x 16 it does not name there) - "once" is per buffer and matrix, and per group
        var moved = FiveQuadsInARow(); moved[0].Translation = new double[] { 0, 0, 7 };
        var twoMatrices = GlbDisconnectedParts.FuseNodes(BuildSharedGlb(moved), new[] { 0, 1 }, 0.0);
        Assert.Equal(32, twoMatrices.GhostVertices);
        Assert.Equal("shared buffers: 8 vertices named by this group's triangles; 32 more were kept for the weld and are not written (1 buffer(s), each once per matrix it is read with)", twoMatrices.Details.Last(d => !d.StartsWith("Compacted: ")));
        // a mesh with ONE loose vertex, 100 away: one ghost, not a second copy of the mesh's other four - and it
        // still stretches the length the weld is a share of, as it did when it was gathered with the rest:
        // 5 permille of 100 closes the 0.3 gap to B, where 5 permille of the two plates' own 2.3 would not
        var loose = new Part { Name = "A", Positions = new float[] { 0, 0, 0,  1, 0, 0,  1, 1, 0,  0, 1, 0,  100, 0, 0 }, Indices = new[] { 0, 1, 2,  0, 2, 3 } };
        var r = GlbDisconnectedParts.FuseNodes(BuildGlb(loose, Quad("B", 1.3f, 2.3f, 0, 1, 0)), new[] { 0, 1 }, 0.005);
        Assert.Equal(1, r.GhostVertices);
        Assert.Equal(8, r.VerticesBefore);   // the loose vertex is no part's own: it was counted (9) while it stood in the lists
        Assert.Equal(1, r.IslandsAfter); Assert.Equal(6, r.VerticesAfter);
        Assert.Contains("5‰ of 100)", r.Details[0]);
    }

    [Fact]
    public void The_lap_tests_quarter_of_the_group_is_a_quarter_of_the_vertices_its_triangles_name()
    {
        // three quads in a row: the middle one shares all four vertices, but it is a third of the group - the lap test
        // leaves out a part that holds a quarter of the group's vertices or more (the plate, not the strip). Counted
        // against the lists with the kept vertices in them (12 more) it would be a sixth, and listed. (The old gather
        // did not list it either: there each part held a third of 36.)
        Part[] Parts() => new[] { Quad("A", 0, 1, 0, 1, 0), Quad("B", 1, 2, 0, 1, 0), Quad("C", 2, 3, 0, 1, 0) };
        var shared = GlbDisconnectedParts.FuseNodes(BuildSharedGlb(Parts()), new[] { 0, 1, 2 }, 0.0);
        var own = GlbDisconnectedParts.FuseNodes(BuildGlb(Parts()), new[] { 0, 1, 2 }, 0.0);
        Assert.DoesNotContain(own.Details, d => d.StartsWith("stitched parts: "));
        Assert.DoesNotContain(shared.Details, d => d.StartsWith("stitched parts: "));
        Assert.Equal(DetailsWithoutTimings(own), DetailsWithoutTimings(shared));
    }

    [Theory]
    [InlineData(1)]     // each part names 4 of 16 vertices: the stamps are walked
    [InlineData(200)]   // 4 of 1,608: the part's own few vertices are sorted
    public void Written_vertices_keep_their_source_order_whatever_share_of_its_buffer_a_part_names(int fillersEachSide)
    {
        // P's and Q's triangles name their HIGHEST vertex first, and both parts sit in the middle of the buffer: the
        // written vertices follow the source's order (ascending index), as they did when the whole accessor was read -
        // not the order the indices happen to visit them in
        var p = new Part { Name = "P", Positions = new float[] { 0, 0, 0,  1, 0, 0,  1, 1, 0,  0, 1, 0 }, Indices = new[] { 3, 0, 1,  3, 1, 2 } };
        var q = new Part { Name = "Q", Positions = new float[] { 1, 0, 0,  2, 0, 0,  2, 1, 0,  1, 1, 0 }, Indices = new[] { 2, 3, 0,  2, 0, 1 } };
        Part Filler(int i) => Quad("Filler" + i, 0, 1, 0, 1, 50 + i);
        var parts = Enumerable.Range(0, fillersEachSide).Select(Filler).Concat(new[] { p, q }).Concat(Enumerable.Range(fillersEachSide, fillersEachSide).Select(Filler)).ToArray();
        var group = new[] { fillersEachSide, fillersEachSide + 1 };
        var shared = GlbDisconnectedParts.FuseNodes(BuildSharedGlb(parts), group, 0.0);
        Assert.Equal(8, shared.VerticesBefore);
        var written = WrittenMesh(shared.Bytes, "P_Fused");
        Assert.Single(written);
        // P's four in source order, then Q's two that P does not already hold (x = 2): its vertices 1 and 2
        Assert.Equal(new float[] { 0, 0, 0,  1, 0, 0,  1, 1, 0,  0, 1, 0,  2, 0, 0,  2, 1, 0 }, written[0].Positions);
        Assert.Equal(new uint[] { 3, 0, 1,  3, 1, 2,  5, 2, 1,  5, 1, 4 }, written[0].Indices);
        AssertSameWrittenMesh(GlbDisconnectedParts.FuseNodes(BuildGlb(parts), group, 0.0).Bytes, shared.Bytes, "P_Fused");
    }

    [Fact]
    public void An_attribute_that_leaves_the_file_is_refused_even_where_no_triangle_of_the_part_names_the_place()
    {
        // three quads with normals in shared buffers; the NORMAL accessor is moved so that only its LAST element lies
        // past the BIN. Part A names vertices 0..3 and never reads it - the gather of every vertex did, and refused the
        // file. It still does, with the same words: both ends of every attribute are read before the indices.
        Part WithNormals(Part part) { part.Normals = Enumerable.Repeat(new float[] { 0, 0, 1 }, part.Positions.Length / 3).SelectMany(n => n).ToArray(); return part; }
        var src = Read(BuildSharedGlb(WithNormals(Quad("A", 0, 1, 0, 1, 0)), WithNormals(Quad("B", 1, 2, 0, 1, 0)), WithNormals(Quad("C", 2, 3, 0, 1, 0))));
        var normal = (JObject)src.Root["accessors"][1];
        Assert.Equal(12, normal.Value<int>("count"));
        int viewOffset = src.Root["bufferViews"][normal.Value<int>("bufferView")].Value<int>("byteOffset");
        normal["byteOffset"] = src.Bin.Length - viewOffset - 11 * 12;   // element 10 ends on the BIN's last byte, element 11 starts there
        var error = Assert.Throws<System.IO.InvalidDataException>(() => GlbDisconnectedParts.FuseNodes(WriteGlb(src.Root, src.Bin), new[] { 0 }, 0));
        Assert.Equal("Accessor reads beyond the BIN chunk.", error.Message);
    }

    [Fact]
    public void A_part_without_indices_is_gathered_whole_as_before()
    {
        // two triangles as six vertices, with and without an index accessor saying 0..5: the same written mesh
        Part Soup() => new Part { Name = "Soup", Positions = new float[] { 0, 0, 0,  1, 0, 0,  1, 1, 0,   0, 0, 0,  1, 1, 0,  0, 1, 0 }, Indices = new[] { 0, 1, 2, 3, 4, 5 } };
        byte[] indexedSource = BuildGlb(Soup(), Quad("Next", 1, 2, 0, 1, 0));
        var src = Read(indexedSource);
        ((JObject)src.Root["meshes"][0]["primitives"][0]).Remove("indices");
        var unindexed = GlbDisconnectedParts.FuseNodes(WriteGlb(src.Root, src.Bin), new[] { 0, 1 }, 0.0);
        var indexed = GlbDisconnectedParts.FuseNodes(indexedSource, new[] { 0, 1 }, 0.0);
        Assert.Equal(10, unindexed.VerticesBefore); Assert.Equal(4, unindexed.OutputTriangles);
        AssertSameWrittenMesh(indexed.Bytes, unindexed.Bytes, "Soup_Fused");
        Assert.Equal(DetailsWithoutTimings(indexed), DetailsWithoutTimings(unindexed));
    }

    // a node beside the group whose POSITION accessor is sparse: the file's frame cannot be read (one primitive that
    // throws is enough), and the group is measured on its own gathered vertices instead
    static byte[] WithAnUnreadableNode(byte[] glb)
    {
        var src = Read(glb);
        var accessors = (JArray)src.Root["accessors"];
        var sparse = (JObject)accessors[0].DeepClone();
        sparse["sparse"] = new JObject { ["count"] = 1, ["indices"] = new JObject { ["bufferView"] = 0, ["componentType"] = 5123 }, ["values"] = new JObject { ["bufferView"] = 0 } };
        accessors.Add(sparse);
        var meshes = (JArray)src.Root["meshes"]; var nodes = (JArray)src.Root["nodes"];
        meshes.Add(new JObject { ["name"] = "UnreadableMesh", ["primitives"] = new JArray { new JObject { ["attributes"] = new JObject { ["POSITION"] = accessors.Count - 1 } } } });
        nodes.Add(new JObject { ["name"] = "Unreadable", ["mesh"] = meshes.Count - 1 });
        ((JArray)src.Root["scenes"][0]["nodes"]).Add(nodes.Count - 1);
        return WriteGlb(src.Root, src.Bin);
    }

    [Fact]
    public void The_groups_own_frame_counts_a_kept_vertex_as_the_copies_the_old_gather_held()
    {
        // Two level plates at y 0 that face DOWN, cut from a buffer that also holds twelve vertices no triangle names,
        // 100 below them. The file has a node that cannot be read, so the frame is the group's own vertices: the old
        // gather held the buffer twice (two parts), 16 plate vertices and 24 loose ones - the median is among the loose
        // ones, the plates are strays, the belly and the floor lie at -100, and a level plate 100 above the floor is a
        // deck and is turned to face up. With each kept vertex counted once (16 against 12) the plates were the model,
        // the floor was at their own height, and they stayed as they were.
        var loose = Enumerable.Range(0, 12).SelectMany(i => new float[] { 0.1f * i, -100 + 0.01f * i, 0.5f }).ToArray();
        Part Plate(string name, float x0) => new Part { Name = name, Positions = new float[] { x0, 0, 0,  x0 + 1, 0, 0,  x0 + 1, 0, 1,  x0, 0, 1 }, Indices = new[] { 0, 1, 2,  0, 2, 3 } };
        var a = Plate("A", 0); var b = Plate("B", 2);
        var shared = GlbDisconnectedParts.FuseNodes(WithAnUnreadableNode(BuildSharedGlb(a, b, new Part { Name = "Loose", Positions = loose })), new[] { 0, 1 }, 0.0);
        Assert.Equal(8, shared.VerticesBefore); Assert.Equal(20, shared.GhostVertices);
        Assert.Contains("frame: length along X, side centre 0.5, belly height -99.97 (the model's, fused or not)", shared.Details);
        Assert.Equal(new uint[] { 0, 2, 1,  0, 3, 2,  4, 6, 5,  4, 7, 6 }, WrittenMesh(shared.Bytes, "A_Fused")[0].Indices);   // both turned
        // the oracle: each part with a 20-vertex buffer of its own, every kept vertex one copy - 40 samples either way
        float[] Whole() => a.Positions.Concat(b.Positions).Concat(loose).ToArray();
        var own = GlbDisconnectedParts.FuseNodes(WithAnUnreadableNode(BuildGlb(new Part { Name = "A", Positions = Whole(), Indices = a.Indices }, new Part { Name = "B", Positions = Whole(), Indices = b.Indices.Select(i => i + 4).ToArray() })), new[] { 0, 1 }, 0.0);
        Assert.Equal(32, own.GhostVertices);
        AssertSameWrittenMesh(own.Bytes, shared.Bytes, "A_Fused");
        Assert.Equal(DetailsWithoutTimings(own), DetailsWithoutTimings(shared));
        // ...and without the unreadable node the frame is the file's, whatever the group holds
        var readable = GlbDisconnectedParts.FuseNodes(BuildSharedGlb(a, b, new Part { Name = "Loose", Positions = loose }), new[] { 0, 1 }, 0.0);
        Assert.DoesNotContain(readable.Details, d => d.Contains("belly height -99.97"));
    }

    [Fact]
    public void The_groups_own_frame_counts_its_samples_by_copies_where_it_asks_for_eight()
    {
        // The frame drops stray samples only when it has more than eight, and only if eight remain. A triangle that
        // two parts both name (six copies, each a part's own), and two vertices neither names: one beside the triangle,
        // one 1000 above it - two copies each in the old lists, ten samples. The far one is a stray (the median is on
        // the triangle, 0.71 from its corners), eight remain, and the belly is a quarter of the way from 0 to 0.2.
        // Kept once each they are EIGHT entries: counted as entries nothing is dropped (not more than eight), or the
        // seven that remain are too few, and the belly is at 250.
        float[] five = { 0, 0, 0,  1, 0, 0,  0, 0, 1,   0.5f, 0.2f, 0.5f,   0.5f, 1000, 0.5f };
        // BuildSharedGlb adds the vertices before a part to its indices: B has none of its own and names A's (-5 .. -3)
        var shared = GlbDisconnectedParts.FuseNodes(WithAnUnreadableNode(BuildSharedGlb(
            new Part { Name = "A", Positions = five, Indices = new[] { 0, 1, 2 } }, new Part { Name = "B", Positions = new float[0], Indices = new[] { -5, -3, -4 } })), new[] { 0, 1 }, 0.0);
        Assert.Equal(6, shared.VerticesBefore); Assert.Equal(2, shared.GhostVertices);
        Assert.Contains("frame: length along X, side centre 0.5, belly height 0.05 (the model's, fused or not)", shared.Details);
        // the oracle: a buffer of its own for each part, every kept vertex one copy - ten entries, ten samples
        var own = GlbDisconnectedParts.FuseNodes(WithAnUnreadableNode(BuildGlb(
            new Part { Name = "A", Positions = five, Indices = new[] { 0, 1, 2 } }, new Part { Name = "B", Positions = five, Indices = new[] { 0, 2, 1 } })), new[] { 0, 1 }, 0.0);
        Assert.Equal(4, own.GhostVertices);
        Assert.Equal(own.Details.First(d => d.StartsWith("frame: ")), shared.Details.First(d => d.StartsWith("frame: ")));
        AssertSameWrittenMesh(own.Bytes, shared.Bytes, "A_Fused");
    }

    [Fact]
    public void The_files_frame_counts_its_samples_not_their_areas_where_it_asks_for_eight()
    {
        // ...and the frame read from the FILE stays as it was: its weights are areas, and a sample is one sample. A
        // plate of area 50 and, 500 above it, a part of area 2 that is not fused: six samples, not more than eight,
        // so nothing is dropped as a stray and the height range runs 0..500 (4 % of the area is above the 99th
        // percentile's reach of 1 %) - the belly a quarter up, at 125. Counted by weight (52) the far part would be a
        // stray and the belly 0.
        var plate = new Part { Name = "Plate", Positions = new float[] { 0, 0, 0,  10, 0, 0,  0, 0, 10 }, Indices = new[] { 0, 2, 1 } };
        var above = new Part { Name = "Above", Positions = new float[] { 0, 500, 0,  2, 500, 0,  0, 500, 2 }, Indices = new[] { 0, 2, 1 } };
        var r = GlbDisconnectedParts.FuseNodes(BuildGlb(plate, above), new[] { 0 }, 0.0);
        Assert.Contains("frame: length along X, side centre 5, belly height 125 (the model's, fused or not)", r.Details);
    }

    [Fact]
    public void Shared_buffers_are_fused_to_the_same_bytes_by_the_managed_weld_and_the_native_one()
    {
        // the kept vertices go to the weld as positions like any other, and Unity welds with the native kernel
        // (hafkernels.dll): the fixtures of this section through both, to the byte
        Assert.True(HafNativeKernels.Available, HafNativeKernels.Status);
        var b = Quad("B", 5.2f, 6.2f, 0, 1, 0); b.Translation = new double[] { -4, 0, 0 };
        var cases = new List<(byte[] src, int[] nodes, double weld)>
        {
            (BuildSharedGlb(FiveQuadsInARow()), new[] { 0, 1, 2, 3, 4 }, 0.0),
            (BuildSharedGlb(FiveQuadsInARow()), new[] { 1, 3 }, 0.001),
            (BuildSharedGlb(Quad("A", 0, 1, 0, 1, 0), Quad("Sliver", 1.05f, 1.10f, 0, 1, 0), Quad("B", 1.2f, 2.2f, 0, 1, 0)), new[] { 0, 2 }, 0.07),
            (BuildSharedGlb(Quad("A", 0, 1, 0, 1, 0), Quad("Sliver", 1.05f, 1.10f, 0, 1, 0), b, Quad("C", 0, 1, 3, 4, 0)), new[] { 0, 2, 3 }, 0.015),
            (BuildSharedGlb(Quad("A", 0, 1, 0, 1, 0), Quad("B", 1.3f, 2.3f, 0, 1, 0), Quad("Far", 99, 100, 0, 1, 0)), new[] { 0, 1 }, 0.005),
        };
        long weldBefore = HafNativeKernels.WeldCalls;
        foreach (var (src, nodes, weld) in cases)
        {
            var native = GlbDisconnectedParts.FuseNodes(src, nodes, weld); GlbDisconnectedParts.Result managed = null;
            Assert.True(native.GhostVertices > 0);
            bool was = HafNativeKernels.Available;
            HafNativeKernels.Available = false;
            try { managed = GlbDisconnectedParts.FuseNodes(src, nodes, weld); }
            finally { HafNativeKernels.Available = was; }
            Assert.Equal(managed.Bytes, native.Bytes);
            Assert.Equal(DetailsWithoutTimings(managed), DetailsWithoutTimings(native));
        }
        Assert.True(HafNativeKernels.WeldCalls >= weldBefore + cases.Count, "the native weld did not run");
    }

    [Fact]
    public void A_part_whose_vertex_count_is_below_zero_and_names_nothing_is_gathered_as_nothing()
    {
        // a POSITION accessor that declares -3 elements under an index accessor of none: no index refuses it, nothing
        // is gathered, and the fuse wrote the other part. "Not every vertex is named" sized the kept list by -3.
        var src = Read(BuildGlb(Quad("A", 0, 1, 0, 1, 0), Quad("Empty", 5, 6, 0, 1, 0)));
        var primitive = (JObject)src.Root["meshes"][1]["primitives"][0];
        src.Root["accessors"][primitive["attributes"].Value<int>("POSITION")]["count"] = -3;
        src.Root["accessors"][primitive.Value<int>("indices")]["count"] = 0;
        var r = GlbDisconnectedParts.FuseNodes(WriteGlb(src.Root, src.Bin), new[] { 0, 1 }, 0.0);
        Assert.Equal(4, r.VerticesBefore); Assert.Equal(4, r.VerticesAfter); Assert.Equal(0, r.GhostVertices);
        AssertSameWrittenMesh(GlbDisconnectedParts.FuseNodes(BuildGlb(Quad("A", 0, 1, 0, 1, 0)), new[] { 0 }, 0.0).Bytes, r.Bytes, "A_Fused");
    }

    [Theory]
    [InlineData("TEXCOORD_0")]
    [InlineData("TEXCOORD_1")]   // one of the attributes that ride along
    public void A_texture_coordinate_that_leaves_the_file_is_refused_where_no_triangle_names_the_place(string attribute)
    {
        // the same for the other attributes whose ends are read before the indices: twelve pairs placed so that only
        // the LAST starts past the BIN, on parts that name four vertices each
        var src = Read(BuildSharedGlb(Quad("A", 0, 1, 0, 1, 0), Quad("B", 1, 2, 0, 1, 0), Quad("C", 2, 3, 0, 1, 0)));
        var accessors = (JArray)src.Root["accessors"];
        Assert.Equal(0, src.Root["bufferViews"][0].Value<int>("byteOffset"));
        accessors.Add(new JObject { ["bufferView"] = 0, ["byteOffset"] = src.Bin.Length - 11 * 8, ["componentType"] = 5126, ["count"] = 12, ["type"] = "VEC2" });
        foreach (JObject mesh in (JArray)src.Root["meshes"]) ((JObject)mesh["primitives"][0]["attributes"])[attribute] = accessors.Count - 1;
        var error = Assert.Throws<System.IO.InvalidDataException>(() => GlbDisconnectedParts.FuseNodes(WriteGlb(src.Root, src.Bin), new[] { 0 }, 0));
        Assert.Equal("Accessor reads beyond the BIN chunk.", error.Message);
    }

    // ---- the old gather as the oracle (the review of PR #334) ----
    // A file of one to three vertex buffers and two to seven parts, by seed. The vertices stand on a coarse grid, some
    // exactly, some a small step off it (inside a small weld, or only inside a large one), so that welded classes hold
    // several places; the nodes carry a scale and a translation that make every world coordinate a full double, so
    // that the ORDER a class's places are summed in shows in the last bit. Most nodes share one matrix, as Split
    // children share their parent's; some are shifted, some mirrored. A part names a few triangles of its buffer, or
    // every vertex of it, or has no indices at all.
    static (byte[] Glb, int[] Group, double Weld) SharedBufferCase(int seed)
    {
        var rng = new Random(seed);
        var bin = new List<byte>();
        var accessors = new JArray(); var views = new JArray(); var meshes = new JArray(); var nodes = new JArray(); var sceneNodes = new JArray();
        int View(int offset, int length, int target) { views.Add(new JObject { ["buffer"] = 0, ["byteOffset"] = offset, ["byteLength"] = length, ["target"] = target }); return views.Count - 1; }
        var translations = new[] { new[] { 0.1, 0.2, 0.3 }, new[] { 0.47, 0.2, 0.3 }, new[] { 0.1, 0.2, 0.3 } };
        var scales = new[] { new[] { 0.7, 1.3, 0.9 }, new[] { 0.7, 1.3, 0.9 }, new[] { -0.7, 1.3, 0.9 } };
        double[] steps = { 0.0, 0.0, 3e-4, 2e-2 };
        int buffers = 1 + rng.Next(3);
        var counts = new int[buffers]; var position = new int[buffers];
        for (int b = 0; b < buffers; b++)
        {
            counts[b] = 3 * (2 + rng.Next(10));   // a multiple of three: a part may come without indices
            int off = bin.Count;
            for (int v = 0; v < counts[b]; v++)
            {
                // each axis steps off the grid by itself: two places of one class may differ in one coordinate only
                float[] place = { (float)(rng.Next(3) * 0.37 + (rng.NextDouble() - 0.5) * steps[rng.Next(steps.Length)]), (float)(rng.Next(2) * 0.41 + (rng.NextDouble() - 0.5) * steps[rng.Next(steps.Length)]), (float)(rng.Next(2) * 0.53 + (rng.NextDouble() - 0.5) * steps[rng.Next(steps.Length)]) };
                foreach (float f in place) bin.AddRange(BitConverter.GetBytes(f));
            }
            accessors.Add(new JObject { ["bufferView"] = View(off, counts[b] * 12, 34962), ["componentType"] = 5126, ["count"] = counts[b], ["type"] = "VEC3" });
            position[b] = accessors.Count - 1;
        }
        int parts = 2 + rng.Next(6);
        var group = new List<int>();
        for (int p = 0; p < parts; p++)
        {
            int b = rng.Next(buffers), n = counts[b], kind = rng.Next(10);
            var prim = new JObject { ["attributes"] = new JObject { ["POSITION"] = position[b] } };
            if (kind != 0)   // 0: no indices
            {
                int[] indices;
                if (kind == 1) indices = Enumerable.Range(0, n).ToArray();   // every vertex named
                else
                {
                    indices = new int[3 * (1 + rng.Next(4))];
                    for (int t = 0; t < indices.Length; t += 3)
                    {
                        int i0 = rng.Next(n), i1 = (i0 + 1 + rng.Next(n - 1)) % n, i2 = rng.Next(n);
                        while (i2 == i0 || i2 == i1) i2 = (i2 + 1) % n;
                        indices[t] = i0; indices[t + 1] = i1; indices[t + 2] = i2;
                    }
                }
                int off = bin.Count; foreach (int i in indices) bin.AddRange(BitConverter.GetBytes((ushort)i));
                while ((bin.Count & 3) != 0) bin.Add(0);
                accessors.Add(new JObject { ["bufferView"] = View(off, indices.Length * 2, 34963), ["componentType"] = 5123, ["count"] = indices.Length, ["type"] = "SCALAR" });
                prim["indices"] = accessors.Count - 1;
            }
            meshes.Add(new JObject { ["name"] = "P" + p + "Mesh", ["primitives"] = new JArray { prim } });
            int m = rng.Next(10) < 7 ? 0 : 1 + rng.Next(2);
            nodes.Add(new JObject { ["name"] = "P" + p, ["mesh"] = meshes.Count - 1, ["translation"] = new JArray(translations[m]), ["scale"] = new JArray(scales[m]) });
            sceneNodes.Add(p);
            if (rng.Next(10) < 6) group.Add(p);
        }
        if (group.Count == 0) group.Add(rng.Next(parts));
        double weld = new[] { 0.0, 0.0005, 0.002, 0.02, 0.07 }[rng.Next(5)];
        var root = new JObject
        {
            ["asset"] = new JObject { ["version"] = "2.0" }, ["scene"] = 0,
            ["scenes"] = new JArray { new JObject { ["nodes"] = sceneNodes } },
            ["nodes"] = nodes, ["meshes"] = meshes, ["accessors"] = accessors, ["bufferViews"] = views,
            ["buffers"] = new JArray { new JObject { ["byteLength"] = bin.Count } },
        };
        return (WriteGlb(root, bin.ToArray()), group.ToArray(), weld);
    }

    [Fact]
    public void The_gather_writes_the_file_that_the_gather_of_whole_accessors_wrote()
    {
        // 600 such files, each fused twice: as the fuse gathers now, and with every primitive's whole accessor
        // gathered as its own vertices (GlbDisconnectedParts.GatherWholeAccessors: the fuse until 2026-12-02). The
        // written bytes must be the same - every welded place to the last bit, every face, every refusal.
        int kept = 0, welded = 0, severalParts = 0, refused = 0, weldedTicked = 0;
        for (int seed = 0; seed < 600; seed++)
        {
            var (glb, group, weld) = SharedBufferCase(seed);
            bool mirrored = seed % 3 == 0;
            GlbDisconnectedParts.Result now = null, before = null; string nowError = null, beforeError = null;
            try { now = GlbDisconnectedParts.FuseNodes(glb, group, weld, null, mirrored); } catch (Exception e) { nowError = e.GetType().Name + ": " + e.Message; }
            GlbDisconnectedParts.GatherWholeAccessors = true;
            try { before = GlbDisconnectedParts.FuseNodes(glb, group, weld, null, mirrored); } catch (Exception e) { beforeError = e.GetType().Name + ": " + e.Message; }
            finally { GlbDisconnectedParts.GatherWholeAccessors = false; }
            Assert.True(nowError == beforeError, $"seed {seed}: '{nowError}' where the whole accessors gave '{beforeError}'");
            if (now == null) { refused++; continue; }
            Assert.Equal(0, before.GhostVertices);
            Assert.True(before.VerticesBefore >= now.VerticesBefore, $"seed {seed}: more vertices named than the accessors hold");
            Assert.True(before.Bytes != null && now.Bytes != null && before.Bytes.SequenceEqual(now.Bytes), $"seed {seed}: the written file differs (weld {weld}, group {string.Join(",", group)})");
            // ...and the same with "Fix corners lit from behind" ticked (2026-12-25): the corners that get a vertex of their own are
            // the same corners, on the same vertices, whichever way the file was gathered
            var ticked = GlbDisconnectedParts.FuseNodes(glb, group, weld, null, mirrored, false, true);
            GlbDisconnectedParts.GatherWholeAccessors = true;
            GlbDisconnectedParts.Result tickedBefore;
            try { tickedBefore = GlbDisconnectedParts.FuseNodes(glb, group, weld, null, mirrored, false, true); } finally { GlbDisconnectedParts.GatherWholeAccessors = false; }
            Assert.True(tickedBefore.Bytes.SequenceEqual(ticked.Bytes), $"seed {seed}: the written file differs with the corners' box ticked (weld {weld}, group {string.Join(",", group)})");
            if (ticked.VerticesAfter < ticked.VerticesBefore) weldedTicked++;
            if (now.GhostVertices > 0) kept++;
            if (now.VerticesAfter < now.VerticesBefore) welded++;
            if (group.Length > 1) severalParts++;
        }
        // ...and the files are of the kind that can tell (counted when the generator was written; it is seeded)
        Assert.Equal((554, 321, 476, 0), (kept, welded, severalParts, refused));   // vertices kept beside the named; a weld that merged; a group of several parts; refusals
        // with the box ticked 300 of the 321 still end with fewer vertices than they named: in 21 the corners that carry their
        // vertex's normal turned over, on output vertices of their own, make up for what the weld merged
        Assert.Equal(300, weldedTicked);
    }

    // ---- the gather's and the weld's flat tables (GlbDisconnectedParts.Weld.cs, 2026-10-27) ----

    [Theory]
    [InlineData("POSITION", 1, int.MaxValue)]
    [InlineData("indices", 1, int.MaxValue - 1)]
    [InlineData("POSITION", 2, int.MaxValue)]
    [InlineData("POSITION", 1, -1)]
    [InlineData("indices", 1, -1)]
    public void Impossible_accessor_counts_are_refused_without_reserving_the_declared_arrays(string attribute, int parts, int declaredCount)
    {
        var src = Read(BuildGlb(Enumerable.Range(0, parts).Select(i => Quad("P" + i, 0, 1, 0, 1, i)).ToArray()));
        foreach (JObject mesh in (JArray)src.Root["meshes"])
        {
            var primitive = (JObject)mesh["primitives"][0];
            int accessor = attribute == "indices" ? primitive.Value<int>("indices") : primitive["attributes"].Value<int>(attribute);
            // Above the CLR's array-length limit, so the broken sizing pass throws immediately rather than consuming RAM.
            src.Root["accessors"][accessor]["count"] = declaredCount;
        }
        byte[] malformed = WriteGlb(src.Root, src.Bin);
        var error = Assert.Throws<System.IO.InvalidDataException>(() => GlbDisconnectedParts.FuseNodes(malformed, Enumerable.Range(0, parts).ToArray(), 0));
        if (declaredCount > 0) Assert.Contains("BIN chunk", error.Message);
    }

    [Theory]
    [InlineData(-1)]
    [InlineData(-7)]
    public void A_negative_index_accessor_is_not_treated_as_an_unindexed_primitive(int accessor)
    {
        var src = Read(BuildGlb(new Part { Name = "Triangle", Positions = new float[] { 0, 0, 0, 1, 0, 0, 0, 1, 0 }, Indices = new[] { 0, 1, 2 } }));
        src.Root["meshes"][0]["primitives"][0]["indices"] = accessor;
        var error = Assert.Throws<System.IO.InvalidDataException>(() => GlbDisconnectedParts.FuseNodes(WriteGlb(src.Root, src.Bin), new[] { 0 }, 0));
        Assert.Equal("Accessor index is out of range.", error.Message);
    }

    [Fact]
    public void An_accessor_must_fit_at_both_ends_before_its_count_is_used_as_capacity()
    {
        var src = Read(BuildGlb(Quad("P", 0, 1, 0, 1, 0)));
        int index = src.Root["meshes"][0]["primitives"][0].Value<int>("indices");
        var accessor = (JObject)src.Root["accessors"][index];
        accessor["count"] = int.MaxValue - 1;
        // The last ushort lands at BIN offset zero, while the first is far before the BIN. Checking only the last
        // element would approve a huge allocation even though the original reader refuses its very first read.
        accessor["byteOffset"] = int.MinValue;
        src.Root["bufferViews"][accessor.Value<int>("bufferView")]["byteOffset"] = int.MinValue + 6;
        var error = Assert.Throws<System.IO.InvalidDataException>(() => GlbDisconnectedParts.FuseNodes(WriteGlb(src.Root, src.Bin), new[] { 0 }, 0));
        Assert.Contains("BIN chunk", error.Message);
    }

    // Every cell of the grid lists its vertices in ascending order, the order the Dictionary's Lists held and the order
    // the weld's unions depend on; a cell nobody fell in is empty. Jittered positions with duplicates over a coarse cell
    // (packed keys, as every fuse has them) and over a cell a billionth of the span (the wide keys: 34 bits per axis).
    [Theory]
    [InlineData(0.5, false)]
    [InlineData(1e-9, true)]
    public void The_cell_grid_lists_each_cells_vertices_ascending_as_the_dictionary_did(double cell, bool wide)
    {
        var rng = new Random(7); var pos = new List<GlbDisconnectedParts.Vec3>();
        for (int i = 0; i < 5000; i++)
        {
            var p = new GlbDisconnectedParts.Vec3 { X = rng.NextDouble() * 10 - 5, Y = rng.NextDouble() * 10 - 5, Z = rng.NextDouble() * 10 - 5 };
            pos.Add(p); if (i % 7 == 0) pos.Add(p);   // a duplicate: the same cell, a higher index
        }
        long Floor(double v) => (long)Math.Floor(v / cell);
        var expected = new Dictionary<(long, long, long), List<int>>();
        for (int i = 0; i < pos.Count; i++)
        {
            var k = (Floor(pos[i].X), Floor(pos[i].Y), Floor(pos[i].Z));
            if (!expected.TryGetValue(k, out var l)) expected.Add(k, l = new List<int>());
            l.Add(i);
        }
        var grid = new GlbDisconnectedParts.CellGrid(pos, cell);
        Assert.Equal(wide, grid.Wide);
        int walked = 0;
        for (int i = 0; i < pos.Count; i++)
        {
            grid.Cell(i, out long x, out long y, out long z);
            Assert.Equal((Floor(pos[i].X), Floor(pos[i].Y), Floor(pos[i].Z)), (x, y, z));
            for (long dx = -1; dx <= 1; dx++) for (long dy = -1; dy <= 1; dy++) for (long dz = -1; dz <= 1; dz++)
            {
                var got = new List<int>();
                long key = grid.Range(x + dx, y + dy, z + dz, out int from, out int to);
                for (int s = from; s < to; s++)
                {
                    int j = grid.Members[s];
                    if (grid.Keys[j] == key && (!grid.Wide || grid.SameCell(j, x + dx, y + dy, z + dz))) got.Add(j);
                }
                Assert.Equal(expected.TryGetValue((x + dx, y + dy, z + dz), out var want) ? want : new List<int>(), got);
                walked += got.Count;
            }
        }
        Assert.True(walked > (wide ? pos.Count : pos.Count * 4), "the fixture's cells are too sparse to exercise the buckets");
    }

    // Faces on one sorted class triple come out ascending from their lowest face, however the three classes were ordered
    // on each face; a collapsed or needle face is on no triple.
    [Fact]
    public void The_triple_index_groups_faces_by_sorted_class_triple_ascending()
    {
        var rng = new Random(11); int faces = 3000; var tris = new List<int>(); var classes = new int[faces * 3];
        for (int f = 0; f < faces; f++)
        {
            int a = rng.Next(40), b = rng.Next(40), c = rng.Next(40);   // 40 classes: many faces share a triple, some are needles
            int[] cycle = rng.Next(2) == 0 ? new[] { a, b, c } : new[] { b, c, a };
            for (int k = 0; k < 3; k++) { tris.Add(f * 3 + k); classes[f * 3 + k] = cycle[k]; }
        }
        (int, int, int)? Triple(int f)
        {
            int[] s = { classes[f * 3], classes[f * 3 + 1], classes[f * 3 + 2] }; Array.Sort(s);
            return s[0] == s[1] || s[1] == s[2] ? ((int, int, int)?)null : (s[0], s[1], s[2]);
        }
        var expected = new Dictionary<(int, int, int), List<int>>();
        for (int f = 0; f < faces; f++)
        {
            var t = Triple(f); if (t == null) continue;
            if (!expected.TryGetValue(t.Value, out var l)) expected.Add(t.Value, l = new List<int>());
            l.Add(f);
        }
        var index = new GlbDisconnectedParts.TripleIndex(classes, tris, faces);
        var leaders = new List<int>();
        for (int f = 0; f < faces; f++)
        {
            var t = Triple(f);
            if (t == null) { Assert.False(index.Registered(f)); continue; }
            Assert.True(index.Registered(f));
            var want = expected[t.Value];
            Assert.Equal(want[0], index.First(f));
            if (want[0] != f) continue;
            leaders.Add(f);
            var got = new List<int>(); for (int m = f; m >= 0; m = index.Next(m)) got.Add(m);
            Assert.Equal(want, got);
        }
        Assert.Equal(expected.Values.Select(l => l[0]).OrderBy(x => x).ToList(), leaders);
        Assert.Contains(expected.Values, l => l.Count >= 3);
    }

    // The colour attribute first appears on the SECOND part: the first part's vertices were gathered before the attribute
    // was known and ship white, and the seam keeps the two colours apart (the mixed case above has the coloured part first).
    [Fact]
    public void An_attribute_first_seen_on_a_later_part_pads_the_earlier_parts_vertices()
    {
        var plain = Quad("C", 0, 1, 0, 1, 0);
        var red = Quad("A", 1, 2, 0, 1, 0); red.Colors = Enumerable.Repeat(new[] { 1f, 0f, 0f, 1f }, 4).SelectMany(c => c).ToArray();
        var r = GlbDisconnectedParts.FuseNodes(BuildGlb(plain, red), new[] { 0, 1 }, 0.0);
        Assert.Equal(1, r.IslandsAfter);
        Assert.Equal(8, r.VerticesAfter);   // the seam vertices differ in colour on each side
        var g = Read(r.Bytes);
        var attrs = (JObject)((JObject)g.Primitives(g.Node("C_Fused"))[0])["attributes"];
        float[] col = g.Floats(attrs.Value<int>("COLOR_0"), 4);
        Assert.Equal(4, Enumerable.Range(0, 8).Count(i => col[i * 4] > 0.99f && col[i * 4 + 1] > 0.99f && col[i * 4 + 2] > 0.99f));   // four white
        Assert.Equal(4, Enumerable.Range(0, 8).Count(i => col[i * 4] > 0.99f && col[i * 4 + 1] < 0.01f));   // four red, nothing blended
    }

    // ---- the probe's meshes analysed at once (Analyze, 2026-10-27) ----

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void A_sparse_POSITION_accessor_does_not_allocate_its_whole_vertex_map_for_each_mesh(bool invalidIndexRange)
    {
        var g = Read(BuildGlb(new Part { Name = "Sparse", Positions = new float[] { 0,0,0, 1,0,0, 0,1,0 }, Indices = new[] { 0,1,2 } }));
        const int count = 1000000, positionBytes = count * 12;
        var bin = new byte[positionBytes + 8];
        Buffer.BlockCopy(g.Bin, 0, bin, 0, 36); Buffer.BlockCopy(g.Bin, 36, bin, positionBytes, 6);
        g.Root["accessors"][0]["count"] = count;
        g.Root["bufferViews"][0]["byteLength"] = positionBytes;
        g.Root["bufferViews"][1]["byteOffset"] = positionBytes;
        g.Root["buffers"][0]["byteLength"] = bin.Length;
        if (invalidIndexRange) g.Root["accessors"][1]["count"] = int.MaxValue - 1;
        ((JArray)g.Root["meshes"]).Add(g.Root["meshes"][0].DeepClone()); // distinct meshes share the large POSITION accessor
        ((JArray)g.Root["nodes"]).Add(new JObject { ["name"] = "Other", ["mesh"] = 1 });
        ((JArray)g.Root["scenes"][0]["nodes"]).Add(1);
        byte[] source = WriteGlb(g.Root, bin);
        var allocated = (Func<long>)Delegate.CreateDelegate(typeof(Func<long>), typeof(GC).GetMethod("GetAllocatedBytesForCurrentThread"));
        int was = GlbDisconnectedParts.AnalyzeWorkers;
        try
        {
            GlbDisconnectedParts.AnalyzeWorkers = 1; GlbDisconnectedParts.Analyze(source); // warm
            long before = allocated();
            var rows = GlbDisconnectedParts.Analyze(source);
            long bytes = allocated() - before;
            Assert.Equal(2, rows.Count);
            foreach (var row in rows)
                if (invalidIndexRange) Assert.Equal("Accessor reads beyond the BIN chunk.", row.Blocked);
                else { Assert.Null(row.Blocked); Assert.Equal(1, row.Islands); Assert.Equal(1, row.Triangles); }
            Assert.InRange(bytes, 0, 2L * bin.Length + 1024 * 1024); // parse and BIN prefix; only three vertex IDs are needed
        }
        finally { GlbDisconnectedParts.AnalyzeWorkers = was; }
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void An_invalid_POSITION_range_is_reported_before_allocating_a_declared_giant_vertex_map(bool giantIndexCount)
    {
        var g = Read(BuildGlb(Quad("Bad", 0, 1, 0, 1, 0)));
        g.Root["accessors"][0]["count"] = int.MaxValue;
        g.Root["accessors"][0]["byteOffset"] = g.Bin.Length;
        if (giantIndexCount) g.Root["accessors"][1]["count"] = int.MaxValue - 1;
        var row = GlbDisconnectedParts.Analyze(WriteGlb(g.Root, g.Bin)).Single();
        Assert.Equal("Accessor reads beyond the BIN chunk.", row.Blocked);
    }

    [Theory]
    [InlineData(float.NaN)]
    [InlineData(float.PositiveInfinity)]
    [InlineData(float.NegativeInfinity)]
    public void Non_finite_positions_keep_the_checked_weld_failure(float coordinate)
    {
        var g = Read(BuildGlb(Quad("Bad", 0, 1, 0, 1, 0)));
        Buffer.BlockCopy(BitConverter.GetBytes(coordinate), 0, g.Bin, 0, 4);
        byte[] source = WriteGlb(g.Root, g.Bin);
        Assert.NotNull(GlbDisconnectedParts.Analyze(source).Single().Blocked);
        var split = GlbDisconnectedParts.Split(source);
        Assert.False(split.Changed);
        Assert.Contains(split.Warnings, warning => warning.StartsWith("Skipped 'BadMesh':", StringComparison.Ordinal));
    }

    [Fact]
    public void The_mesh_prepass_defers_malformed_node_extensions_to_node_order()
    {
        var g = Read(BuildGlb(Quad("First", 0, 1, 0, 1, 0), Quad("Later", 2, 3, 0, 1, 0)));
        g.Root["nodes"][0]["mesh"] = -1;
        g.Root["nodes"][1]["extensions"] = 7;
        var error = Assert.Throws<ArgumentOutOfRangeException>(() => GlbDisconnectedParts.Analyze(WriteGlb(g.Root, g.Bin)));
        Assert.Equal("index", error.ParamName);
    }

    // The probe's rows do not depend on how many meshes are analysed at a time: the same file - two quads, a box, a mesh
    // named by two nodes, a far quad, and one mesh whose primitive is lines (blocked, "Only TRIANGLES primitives...") - gives
    // the same rows, in the same order, with the same blocked message, on one worker and on eight.
    [Fact]
    public void The_probe_gives_the_same_rows_whatever_the_number_of_mesh_workers()
    {
        var src = BuildGlb(Quad("A", 0, 1, 0, 1, 0), Quad("B", 1, 2, 0, 1, 0), Box("Box", 2, 5, 0, 0, inward: false), Quad("Far", 50, 51, 0, 1, 0), Quad("Lines", 0, 1, 5, 6, 0));
        var g = Read(src);
        var nodes = (JArray)g.Root["nodes"]; var meshes = (JArray)g.Root["meshes"];
        ((JObject)((JArray)((JObject)meshes[4])["primitives"])[0])["mode"] = 1;                       // the last mesh is lines: blocked
        nodes.Add(new JObject { ["name"] = "A_again", ["mesh"] = 0 });                                   // a second node on the first mesh
        ((JArray)g.Root["scenes"][0]["nodes"]).Add(nodes.Count - 1);
        src = WriteGlb(g.Root, g.Bin);
        int was = GlbDisconnectedParts.AnalyzeWorkers;
        var rows = new Dictionary<int, List<string>>();
        try
        {
            foreach (int workers in new[] { 1, 8 })
            {
                GlbDisconnectedParts.AnalyzeWorkers = workers;
                rows[workers] = GlbDisconnectedParts.Analyze(src, 0.01)
                    .Select(p => p.NodeIndex + "|" + p.NodeName + "|" + p.Triangles + "|" + p.Islands + "|" + p.Blocked + "|" + p.TriangleFree).ToList();
            }
        }
        finally { GlbDisconnectedParts.AnalyzeWorkers = was; }
        Assert.Equal(rows[1], rows[8]);
        Assert.Equal(6, rows[8].Count);
        Assert.Contains(rows[8], r => r.Contains("Only TRIANGLES"));
        Assert.Equal(4, rows[8].Count(r => r.Contains("|2|1|")));   // A, A_again, B and Far: two triangles, one island each
    }

    // The groups planned at once by default: half the logical processors and at least two (2026-10-27, measured on the Saleg's
    // 22 groups: 8 at once beat 4 by a second, 16 and 22 were no faster). The Model Fuser's setting overrides it through
    // FuseGroupWorkers; 0 there means this default.
    [Fact]
    public void The_default_number_of_groups_at_once_is_half_the_processors_and_at_least_two()
    {
        int expected = Math.Max(2, Environment.ProcessorCount / 2);
        Assert.Equal(expected, GlbDisconnectedParts.DefaultFuseGroupWorkers);
        Assert.True(GlbDisconnectedParts.DefaultFuseGroupWorkers >= 2);
    }

    [Fact]
    public void The_z_fighting_box_lifts_a_plate_off_the_deck_it_lies_on_and_changes_nothing_when_off()
    {
        // 2026-12-04 (GlbDisconnectedParts.Layers.cs): a deck 10 x 10 and a plate 2 x 2 lying exactly on it, both looking
        // the same way, as two parts of one group. The gap is 0.06 % of the model's longest side: 0.006 here.
        // The plate sits in the deck's corner: one of its vertices is on the same place as a deck vertex, with the same
        // normal and no UV - the fuse would write the two as ONE vertex, and must not once the plate's has moved.
        byte[] glb = BuildGlb(Quad("Deck", 0, 10, 0, 10, 0), Quad("Plate", 0, 2, 0, 2, 0));
        var plain = GlbDisconnectedParts.FuseNodes(glb, new[] { 0, 1 }, 0.0, "Fused", false);
        var off = GlbDisconnectedParts.FuseNodes(glb, new[] { 0, 1 }, 0.0, "Fused", false, false);
        Assert.Equal(plain.Bytes, off.Bytes); Assert.Equal(0, off.LayerFacesLifted); Assert.DoesNotContain(off.Details, d => d.StartsWith("z-fighting:"));
        var on = GlbDisconnectedParts.FuseNodes(glb, new[] { 0, 1 }, 0.0, "Fused", false, true);
        Assert.Equal(2, on.LayerFacesLifted); Assert.NotEqual(plain.Bytes, on.Bytes);
        Assert.Contains(on.Details, d => d.StartsWith("z-fighting: 1 pair(s) of sheets lay within 0.006 of each other looking the same way (4 face(s)); the one on top lifted clear: 2 face(s) of 1 sheet(s), 4 vertices, by up to 0.0063, in 1 look(s); after it 0 face(s)"));
        Assert.Equal(plain.OutputTriangles, on.OutputTriangles);
        Assert.Equal(7, plain.VerticesAfter); Assert.Equal(8, on.VerticesAfter);   // the shared corner is two vertices now
        // a group job carries the box like the single-group call
        GlbDisconnectedParts.FuseGroups(glb, new List<GlbDisconnectedParts.FuseJob> { new GlbDisconnectedParts.FuseJob { NodeIndices = new[] { 0, 1 }, Name = "Fused", LiftLayers = true } }, 0.0, out var grouped);
        Assert.Equal(2, grouped[0].LayerFacesLifted);
        // at a weld above 0 the pass is not run, and says so
        var welded = GlbDisconnectedParts.FuseNodes(glb, new[] { 0, 1 }, 0.01, "Fused", false, true);
        Assert.Equal(0, welded.LayerFacesLifted); Assert.Contains(welded.Details, d => d.StartsWith("z-fighting: not looked for"));
    }

    [Fact]
    public void The_z_fighting_box_moves_a_face_the_fuse_rewound_by_its_own_vertices()
    {
        // (review of PR #339) a closed beam, 10 long, stored inside out, its top made of two quads on shared vertices. The
        // fuse turns it whole. Its top's first quad then lies 0.3 of the gap over the top of a closed block, the deck,
        // looking the same way: a layer on it (a block and not a sheet: a sheet with the stored beam under it the fuse
        // turns over); the second quad hangs out past the deck's edge. A small sheet lies 1.6 gaps over the beam's far end:
        // beyond the gap of the beam, lifted or not. The second look
        // must see the beam where the first look put it: the pass was handed the corners in the turned order and the
        // vertex numbers in the stored order, moved the wrong two corners of the hanging quad, and lifted the far sheet.
        float g = 0.0006f * 14f;
        var xy = new[] { 4f, 2,  9.9f, 2,  9.9f, 4,  4, 4,  14, 2,  14, 4 };
        var at = new List<float>();
        foreach (float z in new[] { -1f, 0.3f * g }) for (int k = 0; k < 6; k++) { at.Add(xy[2 * k]); at.Add(xy[2 * k + 1]); at.Add(z); }
        int[] outward = { 6, 7, 8,  6, 8, 9,  7, 10, 11,  7, 11, 8,     0, 2, 1,  0, 3, 2,  1, 5, 4,  1, 2, 5,
                          0, 1, 7,  0, 7, 6,  1, 4, 10,  1, 10, 7,      3, 8, 2,  3, 9, 8,  2, 11, 5,  2, 8, 11,
                          0, 6, 9,  0, 9, 3,                            4, 5, 11,  4, 11, 10 };
        var stored = new int[outward.Length];
        for (int t = 0; t < outward.Length; t += 3) { stored[t] = outward[t]; stored[t + 1] = outward[t + 2]; stored[t + 2] = outward[t + 1]; }
        var beam = new Part { Name = "Beam", Positions = at.ToArray(), Indices = stored };
        byte[] glb = BuildGlb(Box("Deck", 10, 0, 0, -10, false), beam, Quad("Far", 12.5f, 13.9f, 2.2f, 3.8f, 1.9f * g));
        var on = GlbDisconnectedParts.FuseNodes(glb, new[] { 0, 1, 2 }, 0.0, "Fused", false, true);
        Assert.Contains(on.Details, d => d.Contains("1 closed shell(s) reversed whole"));
        string line = on.Details.FirstOrDefault(d => d.StartsWith("z-fighting:")) ?? "(no line)";
        Assert.True(line.Contains("the one on top lifted clear: 2 face(s) of 1 sheet(s), 4 vertices") && line.Contains("in 1 look(s); after it 0 face(s)"), line);
        Assert.Equal(2, on.LayerFacesLifted);
    }
}
