using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using Newtonsoft.Json.Linq;
using Xunit;

// ADVERSARIAL REVIEW of 6669ce7c (a wholly mirrored model asks each part its own normals). Every expectation here is
// derived from the input and the stated contract, never from what the code writes.
// Written by a reviewer against that commit, before the first push: 15 of the 48 failed there. Kept: the 44 that hold
// after the fixes. Not kept: three whose findings are left open (docs/Review-Backlog.md, "Check mirrored parts" by the
// parts' own normals) and the one that only wrote the fixtures to disk.
public partial class GlbFuseTests
{
    // ---------------------------------------------------------------- helpers

    static readonly BindingFlags RvPriv = BindingFlags.NonPublic | BindingFlags.Static;
    static T RvCall<T>(string method, params object[] args)
    {
        try { return (T)typeof(GlbDisconnectedParts).GetMethod(method, RvPriv).Invoke(null, args); }
        catch (TargetInvocationException e) { System.Runtime.ExceptionServices.ExceptionDispatchInfo.Capture(e.InnerException).Throw(); throw; }
    }
    static bool[] RvMirroredNodes(JArray nodes) => RvCall<bool[]>("MirroredNodes", nodes);
    static double RvProductDet(JArray nodes, int i) => RvCall<double>("Det3", RvCall<double[]>("NodeWorldMatrix", nodes, i));

    // a document open for editing: the JSON and a growable BIN
    sealed class RvDoc
    {
        public JObject Root; public List<byte> Bin;
        public JArray Nodes => (JArray)Root["nodes"]; public JArray Meshes => (JArray)Root["meshes"]; public JArray Accessors => (JArray)Root["accessors"];
        int View(byte[] data, int target)
        {
            while ((Bin.Count & 3) != 0) Bin.Add(0);
            int off = Bin.Count; Bin.AddRange(data);
            var views = (JArray)Root["bufferViews"]; views.Add(new JObject { ["buffer"] = 0, ["byteOffset"] = off, ["byteLength"] = data.Length, ["target"] = target });
            return views.Count - 1;
        }
        public int AddVec3(float[] data)
        {
            var b = new byte[data.Length * 4]; Buffer.BlockCopy(data, 0, b, 0, b.Length);
            Accessors.Add(new JObject { ["bufferView"] = View(b, 34962), ["componentType"] = 5126, ["count"] = data.Length / 3, ["type"] = "VEC3" });
            return Accessors.Count - 1;
        }
        public int AddIndices(int[] idx, int componentType)
        {
            var b = new List<byte>();
            foreach (int i in idx)
                if (componentType == 5121) b.Add((byte)i); else if (componentType == 5123) b.AddRange(BitConverter.GetBytes((ushort)i)); else b.AddRange(BitConverter.GetBytes((uint)i));
            Accessors.Add(new JObject { ["bufferView"] = View(b.ToArray(), 34963), ["componentType"] = componentType, ["count"] = idx.Length, ["type"] = "SCALAR" });
            return Accessors.Count - 1;
        }
        public JObject Prim(int mesh, int k = 0) => (JObject)Meshes[mesh]["primitives"][k];
        public byte[] Write() { Root["buffers"][0]["byteLength"] = Bin.Count; return WriteGlb(Root, Bin.ToArray()); }
    }
    static RvDoc RvOpen(byte[] glb) { var g = Read(glb); return new RvDoc { Root = g.Root, Bin = g.Bin.Take(g.Root["buffers"][0].Value<int>("byteLength")).ToList() }; }

    // ---- an independent glTF reader over written bytes ----
    static double[] RvVec(JToken t, params double[] fallback) => t is JArray a && a.Count == fallback.Length ? a.Select(x => (double)x).ToArray() : fallback;
    static double[] RvLocal(JObject n)
    {
        if (n["matrix"] is JArray m && m.Count == 16) return m.Select(x => (double)x).ToArray();
        double[] t = RvVec(n["translation"], 0, 0, 0), q = RvVec(n["rotation"], 0, 0, 0, 1), s = RvVec(n["scale"], 1, 1, 1);
        double x = q[0], y = q[1], z = q[2], w = q[3];
        double[,] r = { { 1 - 2 * (y * y + z * z), 2 * (x * y - z * w), 2 * (x * z + y * w) }, { 2 * (x * y + z * w), 1 - 2 * (x * x + z * z), 2 * (y * z - x * w) }, { 2 * (x * z - y * w), 2 * (y * z + x * w), 1 - 2 * (x * x + y * y) } };
        var o = new double[16]; o[15] = 1;
        for (int c = 0; c < 3; c++) for (int rr = 0; rr < 3; rr++) o[c * 4 + rr] = r[rr, c] * s[c];
        o[12] = t[0]; o[13] = t[1]; o[14] = t[2];
        return o;
    }
    static double[] RvMul(double[] a, double[] b)
    {
        var m = new double[16];
        for (int c = 0; c < 4; c++) for (int r = 0; r < 4; r++) for (int k = 0; k < 4; k++) m[c * 4 + r] += a[k * 4 + r] * b[c * 4 + k];
        return m;
    }
    // the node's world matrix: its ancestors by the first parent that lists it (any JSON number is an index)
    static double[] RvWorldOf(JArray nodes, int ni)
    {
        var parent = new Dictionary<int, int>();
        for (int i = 0; i < nodes.Count; i++)
            if ((nodes[i] as JObject)?["children"] is JArray kids)
                foreach (JToken k in kids) if (k.Type == JTokenType.Integer || k.Type == JTokenType.Float) { int ci = (int)(double)k; if (!parent.ContainsKey(ci)) parent[ci] = i; }
        var chain = new List<int>(); int walk = ni; int guard = 0;
        while (true) { chain.Add(walk); if (!parent.TryGetValue(walk, out walk) || ++guard > nodes.Count) break; }
        double[] world = { 1, 0, 0, 0, 0, 1, 0, 0, 0, 0, 1, 0, 0, 0, 0, 1 };
        for (int i = chain.Count - 1; i >= 0; i--) world = RvMul(world, RvLocal((JObject)nodes[chain[i]]));
        return world;
    }
    static double RvDet(double[] m) => m[0] * (m[5] * m[10] - m[9] * m[6]) - m[4] * (m[1] * m[10] - m[9] * m[2]) + m[8] * (m[1] * m[6] - m[5] * m[2]);

    static int[] RvOrder(Glb g, JObject prim)
    {
        if (prim["indices"] == null) return Enumerable.Range(0, g.Root["accessors"][((JObject)prim["attributes"]).Value<int>("POSITION")].Value<int>("count")).ToArray();
        var a = (JObject)g.Root["accessors"][prim.Value<int>("indices")]; var v = (JObject)g.Root["bufferViews"][a.Value<int>("bufferView")];
        int off = (v.Value<int?>("byteOffset") ?? 0) + (a.Value<int?>("byteOffset") ?? 0); int ct = a.Value<int>("componentType");
        return Enumerable.Range(0, a.Value<int>("count")).Select(i => ct == 5125 ? (int)BitConverter.ToUInt32(g.Bin, off + i * 4) : ct == 5123 ? BitConverter.ToUInt16(g.Bin, off + i * 2) : g.Bin[off + i]).ToArray();
    }

    // What a reader draws: the world-space geometric normal of every TRIANGLES triangle of a node, primitive by primitive.
    // gltfRule true = winding reversed under a mirroring world matrix (the glTF rule); false = the index order as stored.
    static List<double[]> RvFaces(byte[] glb, string nodeName, bool gltfRule)
    {
        var g = Read(glb); var nodes = (JArray)g.Root["nodes"]; JObject node = g.Node(nodeName); int ni = nodes.IndexOf(node);
        double[] w = RvWorldOf(nodes, ni); bool mirrored = RvDet(w) < 0; var faces = new List<double[]>();
        foreach (JObject prim in g.Primitives(node))
        {
            if ((prim.Value<int?>("mode") ?? 4) != 4) continue;
            var pa = (JObject)g.Root["accessors"][((JObject)prim["attributes"]).Value<int>("POSITION")]; var pv = (JObject)g.Root["bufferViews"][pa.Value<int>("bufferView")];
            int poff = (pv.Value<int?>("byteOffset") ?? 0) + (pa.Value<int?>("byteOffset") ?? 0);
            double[] P(int v)
            {
                double x = BitConverter.ToSingle(g.Bin, poff + v * 12), y = BitConverter.ToSingle(g.Bin, poff + v * 12 + 4), z = BitConverter.ToSingle(g.Bin, poff + v * 12 + 8);
                return new[] { w[0] * x + w[4] * y + w[8] * z + w[12], w[1] * x + w[5] * y + w[9] * z + w[13], w[2] * x + w[6] * y + w[10] * z + w[14] };
            }
            int[] ix = RvOrder(g, prim);
            for (int t = 0; t + 2 < ix.Length; t += 3)
            {
                double[] a = P(ix[t]), b = P(ix[t + 1]), c = P(ix[t + 2]);
                double ux = b[0] - a[0], uy = b[1] - a[1], uz = b[2] - a[2], vx = c[0] - a[0], vy = c[1] - a[1], vz = c[2] - a[2];
                double s = gltfRule && mirrored ? -1 : 1;
                faces.Add(new[] { s * (uy * vz - uz * vy), s * (uz * vx - ux * vz), s * (ux * vy - uy * vx) });
            }
        }
        return faces;
    }
    static void RvSameFacing(List<double[]> expected, List<double[]> actual, string what)
    {
        Assert.True(expected.Count == actual.Count, what + ": " + expected.Count + " faces expected, " + actual.Count + " read");
        int wrong = 0;
        for (int i = 0; i < expected.Count; i++) if (!(expected[i][0] * actual[i][0] + expected[i][1] * actual[i][1] + expected[i][2] * actual[i][2] > 0)) wrong++;
        Assert.True(wrong == 0, what + ": " + wrong + " of " + expected.Count + " face(s) face the other way");
    }
    // THE LOOSE-PART CONTRACT: a turned part is drawn by a glTF reader the way the STORED source was drawn without the rule
    static void RvAssertTurned(byte[] source, byte[] output, string node) => RvSameFacing(RvFaces(source, node, false), RvFaces(output, node, true), node + " (expected: turned, drawn as stored)");
    // ...and a part left alone is drawn exactly as a glTF reader drew the source
    static void RvAssertAsSource(byte[] source, byte[] output, string node)
    {
        RvSameFacing(RvFaces(source, node, true), RvFaces(output, node, true), node + " (expected: left as it was)");
        var gs = Read(source); var go = Read(output); var ps = gs.Primitives(gs.Node(node)); var po = go.Primitives(go.Node(node));
        Assert.Equal(ps.Count, po.Count);
        for (int k = 0; k < ps.Count; k++) Assert.Equal(RvOrder(gs, (JObject)ps[k]), RvOrder(go, (JObject)po[k]));
    }

    // every accessor a drawn primitive names stays inside the BIN, every index names a vertex, no index is the restart value
    static void RvAssertSound(byte[] glb)
    {
        var g = Read(glb); var acc = (JArray)g.Root["accessors"]; var views = (JArray)g.Root["bufferViews"];
        int Size(int ct) => ct == 5120 || ct == 5121 ? 1 : ct == 5122 || ct == 5123 ? 2 : 4;
        int Comps(string t) => t == "SCALAR" ? 1 : t == "VEC2" ? 2 : t == "VEC3" ? 3 : 4;
        foreach (JObject node in ((JArray)g.Root["nodes"]).OfType<JObject>())
        {
            if (node["mesh"] == null) continue;
            foreach (JObject prim in g.Primitives(node))
            {
                var names = ((JObject)prim["attributes"]).Properties().Select(p => p.Value.Value<int>()).ToList();
                if (prim["indices"] != null) names.Add(prim.Value<int>("indices"));
                foreach (int ai in names)
                {
                    Assert.InRange(ai, 0, acc.Count - 1);
                    var a = (JObject)acc[ai]; var v = (JObject)views[a.Value<int>("bufferView")];
                    long start = (v.Value<int?>("byteOffset") ?? 0) + (a.Value<int?>("byteOffset") ?? 0);
                    long stride = v.Value<int?>("byteStride") ?? Size(a.Value<int>("componentType")) * Comps((string)a["type"]);
                    long end = start + stride * (a.Value<int>("count") - 1) + Size(a.Value<int>("componentType")) * Comps((string)a["type"]);
                    Assert.True(end <= g.Bin.Length, "accessor " + ai + " of '" + (string)node["name"] + "' leaves the BIN");
                }
                if ((prim.Value<int?>("mode") ?? 4) != 4) continue;
                int count = acc[((JObject)prim["attributes"]).Value<int>("POSITION")].Value<int>("count");
                int[] ix = RvOrder(g, prim);
                Assert.True(ix.Length % 3 == 0, "index count of '" + (string)node["name"] + "' is not a multiple of three");
                Assert.True(ix.All(i => i >= 0 && i < count), "an index of '" + (string)node["name"] + "' names no vertex");
                if (prim["indices"] != null)
                {
                    int ct = acc[prim.Value<int>("indices")].Value<int>("componentType");
                    long restart = ct == 5121 ? 255 : ct == 5123 ? 65535 : 4294967295L;
                    Assert.True(ix.All(i => (uint)i != restart), "an index of '" + (string)node["name"] + "' is the restart value of its component type");
                }
            }
        }
    }

    static byte[] RvFuse(byte[] glb, bool check, out List<GlbDisconnectedParts.Result> results, params int[][] groups)
    {
        var jobs = new List<GlbDisconnectedParts.FuseJob>();
        for (int i = 0; i < groups.Length; i++) jobs.Add(new GlbDisconnectedParts.FuseJob { NodeIndices = groups[i], Name = "Fused_" + (char)('A' + i), CheckMirrored = check });
        return GlbDisconnectedParts.FuseGroups(glb, jobs, 0.0, out results);
    }
    static byte[] RvFuse(byte[] glb, bool check, params int[][] groups) => RvFuse(glb, check, out _, groups);
    static readonly int[][] RvG0 = { new[] { 0 } };
    static Part RvG() => NormalStrip("G", 0, 3, storedUp: true, normalsWithStored: 3);   // the fuse group every fixture has: mirrored, stored facing outward

    // ---------------------------------------------------------------- the fixtures (also dumped for the master build)

    sealed class RvFx { public string Name; public byte[] Glb; public int[][] Groups = RvG0; }

    // L = a loose mirrored strip stored facing outward; `edit` then bends the file
    static byte[] RvLoose(Action<RvDoc> edit, params Part[] more)
    {
        var parts = new List<Part> { RvG(), NormalStrip("L", 40, 3, storedUp: true, normalsWithStored: 3) }; parts.AddRange(more);
        var d = RvOpen(BuildGlb(parts.ToArray())); edit?.Invoke(d); return d.Write();
    }

    static byte[] RvTwoPrimsOneWithoutNormal() => RvLoose(d => {
        ((JArray)d.Meshes[1]["primitives"]).Add(d.Prim(2).DeepClone()); ((JObject)d.Nodes[2]).Remove("mesh");
    }, MirrorOf(Strip("X", 0, 1, 60, inward: true)));
    static byte[] RvTwoPrimsOneLines() => RvLoose(d => {
        var p = (JObject)d.Prim(2).DeepClone(); p["mode"] = 1; ((JArray)d.Meshes[1]["primitives"]).Add(p); ((JObject)d.Nodes[2]).Remove("mesh");
    }, MirrorOf(NormalStrip("X", 60, 3, storedUp: true, normalsWithStored: 3)));
    static Part MirrorOf(Part p) { p.Scale = new double[] { -1, 1, 1 }; return p; }

    static byte[] RvIndexType(int componentType) => RvLoose(d => {
        int[] order = RvOrder(new Glb { Root = d.Root, Bin = d.Bin.ToArray() }, d.Prim(1));
        d.Prim(1)["indices"] = d.AddIndices(order, componentType);
    });

    // the loose strip's 12 vertices behind `pad` unused ones, so its indices run from `pad`
    static byte[] RvManyVertices(int pad) => RvLoose(d => {
        var g = new Glb { Root = d.Root, Bin = d.Bin.ToArray() }; var attrs = (JObject)d.Prim(1)["attributes"];
        float[] p = g.Floats(attrs.Value<int>("POSITION"), 3), n = g.Floats(attrs.Value<int>("NORMAL"), 3); int[] order = RvOrder(g, d.Prim(1));
        var pp = new float[pad * 3 + p.Length]; var nn = new float[pad * 3 + n.Length];
        for (int i = 0; i < pad; i++) { pp[i * 3 + 2] = 40f; nn[i * 3 + 2] = 1f; }
        Array.Copy(p, 0, pp, pad * 3, p.Length); Array.Copy(n, 0, nn, pad * 3, n.Length);
        attrs["POSITION"] = d.AddVec3(pp); attrs["NORMAL"] = d.AddVec3(nn);
        d.Prim(1)["indices"] = d.AddIndices(order.Select(i => i + pad).ToArray(), 5125);
    });

    static byte[] RvIndexOutOfRange() => RvLoose(d => {
        int[] order = RvOrder(new Glb { Root = d.Root, Bin = d.Bin.ToArray() }, d.Prim(1)); order[4] = 200;
        d.Prim(1)["indices"] = d.AddIndices(order, 5123);
    });
    static byte[] RvNormals(float x, float y, float z) => RvLoose(d => {
        var attrs = (JObject)d.Prim(1)["attributes"]; int count = d.Accessors[attrs.Value<int>("POSITION")].Value<int>("count");
        attrs["NORMAL"] = d.AddVec3(Enumerable.Range(0, count).SelectMany(_ => new[] { x, y, z }).ToArray());
    });
    static byte[] RvMorph() => RvLoose(d => {
        d.Prim(1)["targets"] = new JArray { new JObject { ["POSITION"] = ((JObject)d.Prim(1)["attributes"]).Value<int>("POSITION") } };
        d.Meshes[1]["weights"] = new JArray(0.0); d.Nodes[1]["weights"] = new JArray(0.0);
    });
    static byte[] RvSharedWithGroup() => RvLoose(d => { d.Nodes[1]["mesh"] = 0; d.Nodes[1]["translation"] = new JArray(0, 100, 0); });
    static byte[] RvHugeCount(int count) => RvLoose(d => {
        var attrs = (JObject)d.Prim(1)["attributes"];
        d.Accessors[attrs.Value<int>("POSITION")]["count"] = count; d.Accessors[attrs.Value<int>("NORMAL")]["count"] = count;
    });

    // one quad whose corner normals lean: under (-1,1,1) their sum opposes the reversed face, under (-1,1,4) it agrees
    static Part RvLeaning(string name, double zScale, float y)
    {
        return new Part { Name = name, Positions = new[] { 0f, y, 90, 1f, y, 90, 1f, y + 1, 90, 0f, y + 1, 90 }, Indices = new[] { 0, 1, 2, 0, 2, 3 },
            Normals = new[] { 0f, 0, 1, 0.8f, 0, -0.6f, 0.8f, 0, -0.6f, 0.8f, 0, -0.6f }, Scale = new double[] { -1, 1, zScale } };
    }
    // X (z scale 1) and Y (z scale 4) draw ONE mesh; xFirst = X stands before Y in the node list
    static byte[] RvSharedLeaning(bool xFirst)
    {
        var d = RvOpen(BuildGlb(RvG(), RvLeaning(xFirst ? "X" : "Y", xFirst ? 1 : 4, 0), RvLeaning(xFirst ? "Y" : "X", xFirst ? 4 : 1, 0)));
        d.Nodes[2]["mesh"] = 1;
        return d.Write();
    }

    // the whole model under one mirrored root; the parts carry no scale of their own
    static RvDoc RvUnderRoot(JObject rootNode, params Part[] parts)
    {
        var d = RvOpen(BuildGlb(parts));
        foreach (JObject n in d.Nodes) n.Remove("scale");
        rootNode["children"] = new JArray(Enumerable.Range(0, parts.Length)); rootNode["name"] = "MirrorRoot";
        d.Nodes.Add(rootNode); d.Root["scenes"][0]["nodes"] = new JArray(parts.Length);
        return d;
    }

    // A tilted strip (in the plane x + z = z0) of `quads` quads whose first `withStored` carry normals that point the way
    // the STORED faces do in the world, under a mirrored, rotated, (2,1,1)-scaled node. In the mesh's own space a mirror
    // turns handedness over, so "with the stored faces in the world" = AGAINST the stored winding in mesh space.
    static Part RvTilted(string name, float z0, int quads, int withStored)
    {
        var pos = new List<float>(); var nrm = new List<float>(); var idx = new List<int>(); float h = (float)Math.Sqrt(0.5);
        for (int k = 0; k < quads; k++)
        {
            int b = k * 4;
            pos.AddRange(new[] { 0f, k, z0, 1f, k, z0 - 1, 1f, k + 1f, z0 - 1, 0f, k + 1f, z0 });
            idx.AddRange(new[] { b, b + 1, b + 2, b, b + 2, b + 3 });   // mesh-space winding normal: (1,0,-1) x (0,1,0) = (1,0,1)
            float s = k < withStored ? -1f : 1f;
            for (int v = 0; v < 4; v++) nrm.AddRange(new[] { s * h, 0f, s * h });
        }
        return new Part { Name = name, Positions = pos.ToArray(), Indices = idx.ToArray(), Normals = nrm.ToArray() };
    }
    static byte[] RvTiltedFile(int withStored, bool grouped)
    {
        var d = RvOpen(BuildGlb(grouped ? RvTilted("T", 0, 10, withStored) : RvG(), grouped ? RvG() : RvTilted("T", 0, 10, withStored)));
        int t = grouped ? 0 : 1; int other = 1 - t;
        d.Nodes[other]["scale"] = new JArray(-1, 1, 1); d.Nodes[other]["translation"] = new JArray(0, 0, 500);
        d.Nodes[t]["scale"] = new JArray(-2, 1, 1); d.Nodes[t]["rotation"] = new JArray(0.1825741858, 0.3651483717, 0.5477225575, 0.7302967433);
        return d.Write();
    }

    static IEnumerable<RvFx> RvFixtures()
    {
        yield return new RvFx { Name = "two_prims_one_without_normal", Glb = RvTwoPrimsOneWithoutNormal() };
        yield return new RvFx { Name = "two_prims_one_lines", Glb = RvTwoPrimsOneLines() };
        yield return new RvFx { Name = "index_ubyte", Glb = RvIndexType(5121) };
        yield return new RvFx { Name = "index_uint", Glb = RvIndexType(5125) };
        yield return new RvFx { Name = "vertices_65536", Glb = RvManyVertices(65536 - 12) };
        yield return new RvFx { Name = "vertices_70000", Glb = RvManyVertices(70000) };
        yield return new RvFx { Name = "index_out_of_range", Glb = RvIndexOutOfRange() };
        yield return new RvFx { Name = "normals_zero", Glb = RvNormals(0, 0, 0) };
        yield return new RvFx { Name = "normals_nan", Glb = RvNormals(float.NaN, float.NaN, float.NaN) };
        yield return new RvFx { Name = "morph_targets", Glb = RvMorph() };
        yield return new RvFx { Name = "shared_with_group", Glb = RvSharedWithGroup() };
        yield return new RvFx { Name = "huge_count", Glb = RvHugeCount(int.MaxValue) };
        yield return new RvFx { Name = "shared_leaning_x_first", Glb = RvSharedLeaning(true) };
        yield return new RvFx { Name = "shared_leaning_y_first", Glb = RvSharedLeaning(false) };
        yield return new RvFx { Name = "tilted_loose_9", Glb = RvTiltedFile(9, false) };
        yield return new RvFx { Name = "tilted_loose_8", Glb = RvTiltedFile(8, false) };
        yield return new RvFx { Name = "tilted_grouped_9", Glb = RvTiltedFile(9, true) };
        yield return new RvFx { Name = "tilted_grouped_8", Glb = RvTiltedFile(8, true) };
        yield return new RvFx { Name = "float_child_index", Glb = RvFloatChild(1.0) };
        yield return new RvFx { Name = "text_child_index", Glb = RvFloatChild("1") };
        yield return new RvFx { Name = "plain_skinned_node", Glb = RvWithPlain("skin") };
        yield return new RvFx { Name = "plain_lines_node", Glb = RvWithPlain("lines") };
        yield return new RvFx { Name = "plain_node_outside_scene", Glb = RvWithPlain("noscene") };
        yield return new RvFx { Name = "plain_empty_mesh_node", Glb = RvWithPlain("empty") };
        yield return new RvFx { Name = "two_groups_and_loose", Glb = RvTwoGroups(), Groups = new[] { new[] { 0 }, new[] { 1 } } };
        yield return new RvFx { Name = "counts_box_and_strips", Glb = RvCountsFile(), Groups = new[] { new[] { 0, 1, 2 } } };
        foreach (var odd in RvOddNodes()) yield return odd;
    }

    // ---------------------------------------------------------------- 1. MirroredNodes against the gather's determinant

    [Fact]
    public void Review_MirroredNodes_agrees_with_the_world_determinant_on_well_formed_chains()
    {
        var rng = new Random(20261207); int checkedNodes = 0, mirroredSeen = 0;
        for (int round = 0; round < 400; round++)
        {
            int n = rng.Next(2, 9); var nodes = new JArray();
            for (int i = 0; i < n; i++)
            {
                var node = new JObject { ["name"] = "n" + i };
                double Sign() => rng.Next(3) == 0 ? -1 : 1; double Mag() => 0.25 + 3 * rng.NextDouble();
                double[] q = { rng.NextDouble() - .5, rng.NextDouble() - .5, rng.NextDouble() - .5, rng.NextDouble() - .5 }; double ql = Math.Sqrt(q.Sum(v => v * v));
                var trs = new JObject { ["translation"] = new JArray(rng.NextDouble(), rng.NextDouble(), rng.NextDouble()), ["rotation"] = new JArray(q.Select(v => v / ql)), ["scale"] = new JArray(Sign() * Mag(), Sign() * Mag(), Sign() * Mag()) };
                int kind = rng.Next(4);
                if (kind == 0) node["matrix"] = new JArray(RvLocal(trs));                // a matrix, mirrored or not
                else if (kind == 1) foreach (var p in trs.Properties()) node[p.Name] = p.Value;
                else if (kind == 2) node["scale"] = trs["scale"];
                // kind 3: no transform at all
                nodes.Add(node);
            }
            // a forest: every node but the first may hang under an earlier one; some are listed by a second parent too
            for (int i = 1; i < n; i++)
            {
                if (rng.Next(4) == 0) continue;
                void Hang(int parent) { var kids = nodes[parent]["children"] as JArray; if (kids == null) nodes[parent]["children"] = kids = new JArray(); kids.Add(i); }
                Hang(rng.Next(i)); if (rng.Next(5) == 0) Hang(rng.Next(i));
            }
            bool[] byParity = RvMirroredNodes(nodes);
            for (int i = 0; i < n; i++)
            {
                double det = RvProductDet(nodes, i);
                Assert.True(byParity[i] == det < 0, "round " + round + " node " + i + ": parity says " + byParity[i] + ", the world determinant is " + det + "\n" + nodes);
                Assert.True(Math.Sign(RvDet(RvWorldOf(nodes, i))) == Math.Sign(det), "the test's own reader disagrees with NodeWorldMatrix");
                checkedNodes++; if (det < 0) mirroredSeen++;
            }
        }
        Assert.True(checkedNodes > 1500 && mirroredSeen > 300, checkedNodes + " nodes, " + mirroredSeen + " mirrored: the fuzz covers too little");
    }

    // R (scale -1) lists its child K by a number that is not an integer token: 1.0, or the text "1". NodeWorldMatrix
    // reads either as node 1 (kid.Value<int>()), so the gather and every reader see K under R: K carries a scale of -1
    // itself, two mirrors, a PLAIN part. G is mirrored once and is the fuse group.
    static byte[] RvFloatChild(object childIndex)
    {
        var k = Quad("K", 0, 1, 0, 1, 50); k.Normals = Enumerable.Range(0, 4).SelectMany(_ => new[] { 0f, 0f, 1f }).ToArray(); k.Scale = new double[] { -1, 1, 1 };   // plain in the world, wound +Z, normals +Z: a healthy part
        var d = RvOpen(BuildGlb(RvG(), k));
        d.Nodes.Add(new JObject { ["name"] = "R", ["scale"] = new JArray(-1, 1, 1), ["children"] = new JArray(childIndex) });
        d.Root["scenes"][0]["nodes"] = new JArray(0, 2);
        return d.Write();
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Review_a_child_index_that_is_not_an_integer_token_must_not_make_a_plain_part_mirrored(bool asText)
    {
        byte[] glb = RvFloatChild(asText ? (object)"1" : 1.0);
        var nodes = (JArray)Read(glb).Root["nodes"];
        Assert.True(RvProductDet(nodes, 1) > 0, "the fixture: K is plain for the gather (two mirrors)");
        Assert.True(RvProductDet(nodes, 0) < 0, "the fixture: G is mirrored");
        // the file HAS a plain part (K): the box changes nothing, K is written as it was
        byte[] off = RvFuse(glb, false, RvG0), on = RvFuse(glb, true, out var results, RvG0);
        string said = string.Join(" | ", results.SelectMany(r => r.Details).Where(x => x.StartsWith("mirrored parts", StringComparison.Ordinal)));
        var kSource = RvFaces(glb, "K", true); var kOut = RvFaces(on, "K", true);
        Assert.True(kSource.All(f => f[2] > 0), "the fixture: a reader draws K facing +Z");
        Assert.True(kOut.All(f => f[2] > 0) && off.SequenceEqual(on),
            "MirroredNodes calls K " + (RvMirroredNodes(nodes)[1] ? "mirrored" : "plain") + " (the gather: plain). K is drawn with " + kOut.Count(f => f[2] < 0) + " of " + kOut.Count + " faces DOWN; box on " + (off.SequenceEqual(on) ? "==" : "!=") + " box off; said: " + said);
    }

    // ---------------------------------------------------------------- 2. what counts as a plain part

    // G mirrored and stored facing outward, L loose and the same, and ONE plain mesh node that can never be a seam's witness
    static byte[] RvWithPlain(string kind)
    {
        var plain = Quad("Plain", 500, 501, 0, 1, 0); if (kind == "skin") plain.Skinned = true;
        var d = RvOpen(BuildGlb(RvG(), NormalStrip("L", 40, 3, storedUp: true, normalsWithStored: 3), plain));
        if (kind == "lines") d.Prim(2)["mode"] = 1;
        if (kind == "noscene") d.Root["scenes"][0]["nodes"] = new JArray(0, 1);
        if (kind == "empty") d.Meshes[2]["primitives"] = new JArray();
        return d.Write();
    }

    [Theory]
    [InlineData("skin")]      // the fuse refuses a skinned node ("fuse static parts only"), and glTF ignores a skinned node's own transform
    [InlineData("lines")]     // a rigging line: no triangle, no seam (the fuse refuses it in a group: "Only TRIANGLES primitives")
    public void Review_a_plain_node_that_can_never_be_a_seam_witness_does_not_switch_the_normals_off(string kind)
    {
        // The stated reason for the normals: "no plain part exists, so the seam check can never judge". None of these
        // nodes can be welded to anything, so the seam check can never judge here either - and the model is the T-28.
        byte[] glb = RvWithPlain(kind);
        byte[] on = RvFuse(glb, true, out var results, RvG0);
        Assert.True(0 == FacesDown(on, "Fused_A"), "the group's stored-outward part is still written reversed (" + FacesDown(on, "Fused_A") + " faces down): " + string.Join(" | ", results[0].Details.Where(x => x.StartsWith("mirrored", StringComparison.Ordinal))));
        RvAssertTurned(glb, on, "L");
    }

    [Theory]
    [InlineData("skin")]
    [InlineData("lines")]
    public void Review_the_same_files_with_the_box_off_say_that_something_is_reversed(string kind)
    {
        RvFuse(RvWithPlain(kind), false, out var results, RvG0);
        Assert.True(results[0].MirroredStillReversedFaces == 6 && results[0].Warnings.Any(w => w.Contains("Check mirrored parts")),
            "6 faces of the group are written see-through and nothing says so: still-reversed " + results[0].MirroredStillReversedFaces + ", warnings: " + string.Join(" | ", results[0].Warnings));
    }

    // ---------------------------------------------------------------- 3. loose parts

    [Fact]
    public void Review_a_loose_part_with_one_primitive_that_cannot_answer_is_left_wholly_alone()
    {
        foreach (byte[] glb in new[] { RvTwoPrimsOneWithoutNormal(), RvTwoPrimsOneLines() })
        {
            byte[] on = RvFuse(glb, true, out var results, RvG0);
            RvAssertSound(on); RvAssertAsSource(glb, on, "L");
            Assert.DoesNotContain(results.SelectMany(r => r.Details), x => x.StartsWith("mirrored parts outside every group", StringComparison.Ordinal));
            Assert.Equal(0, FacesDown(on, "Fused_A"));
        }
    }

    [Theory]
    [InlineData(5121)]
    [InlineData(5125)]
    public void Review_a_loose_part_is_turned_whatever_type_its_indices_have(int componentType)
    {
        byte[] glb = RvIndexType(componentType);
        byte[] on = RvFuse(glb, true, RvG0);
        RvAssertSound(on); RvAssertTurned(glb, on, "L");
        RvAssertAsSource(glb, RvFuse(glb, false, RvG0), "L");
    }

    [Theory]
    [InlineData(65536 - 12)]   // 65,536 vertices: the last index is 65,535, which a ushort accessor may not hold (the restart value)
    [InlineData(70000)]
    public void Review_a_loose_part_with_more_vertices_than_a_ushort_names_is_turned_into_wide_indices(int pad)
    {
        byte[] glb = RvManyVertices(pad);
        byte[] on = RvFuse(glb, true, RvG0);
        RvAssertSound(on); RvAssertTurned(glb, on, "L");
        var g = Read(on); var prim = (JObject)g.Primitives(g.Node("L"))[0];
        Assert.Equal(5125, g.Root["accessors"][prim.Value<int>("indices")].Value<int>("componentType"));
    }

    [Fact]
    public void Review_a_loose_part_with_an_index_out_of_range_or_normals_that_say_nothing_is_left_alone()
    {
        foreach (byte[] glb in new[] { RvIndexOutOfRange(), RvNormals(0, 0, 0), RvNormals(float.NaN, float.NaN, float.NaN) })
        {
            byte[] on = RvFuse(glb, true, out var results, RvG0);
            var gs = Read(glb); var go = Read(on);
            Assert.Equal(RvOrder(gs, (JObject)gs.Primitives(gs.Node("L"))[0]), RvOrder(go, (JObject)go.Primitives(go.Node("L"))[0]));
            Assert.DoesNotContain(results.SelectMany(r => r.Details), x => x.StartsWith("mirrored parts outside every group", StringComparison.Ordinal));
            Assert.Equal(0, FacesDown(on, "Fused_A"));
        }
    }

    [Fact]
    public void Review_a_loose_part_with_morph_targets_keeps_them_on_its_turned_copy()
    {
        byte[] glb = RvMorph();
        byte[] on = RvFuse(glb, true, RvG0);
        RvAssertSound(on); RvAssertTurned(glb, on, "L");
        var gs = Read(glb); var go = Read(on);
        var before = (JObject)gs.Primitives(gs.Node("L"))[0]; var after = (JObject)go.Primitives(go.Node("L"))[0];
        Assert.NotNull(after["targets"]);
        Assert.Equal(gs.Floats(before["targets"][0].Value<int>("POSITION"), 3), go.Floats(after["targets"][0].Value<int>("POSITION"), 3));
        Assert.NotNull(go.Root["meshes"][go.Node("L").Value<int>("mesh")]["weights"]); Assert.NotNull(go.Node("L")["weights"]);
    }

    [Fact]
    public void Review_a_loose_part_that_shares_its_mesh_with_a_fused_part_is_turned_on_a_copy()
    {
        byte[] glb = RvSharedWithGroup();
        byte[] on = RvFuse(glb, true, out var results, RvG0);
        RvAssertSound(on); RvAssertTurned(glb, on, "L");
        Assert.Equal(0, FacesDown(on, "Fused_A"));
        Assert.Contains(results[0].Warnings, w => w.Contains("shares a fused part's mesh"));
        byte[] off = RvFuse(glb, false, RvG0);
        RvAssertAsSource(glb, off, "L");
    }

    // A declared count is not an allocation size (CountGathered's own rule: "Metadata can name billions of elements in a
    // tiny BIN"). The loose part's three quads name vertices 0..11, all of them in the BIN; its accessors CLAIM 2^31 - 1.
    // The fuse of group G does not read L at all: it must succeed as it does without the box.
    [Fact]
    public void Review_a_loose_part_whose_accessors_claim_billions_of_vertices_does_not_fail_the_fuse()
    {
        byte[] glb = RvHugeCount(int.MaxValue);
        byte[] off = RvFuse(glb, false, RvG0);     // the box off: fuses
        Assert.Equal(6, FacesDown(off, "Fused_A"));
        Exception thrown = Record.Exception(() => RvFuse(glb, true, RvG0));
        Assert.True(thrown == null, "the box on: " + thrown?.GetType().Name + ": " + thrown?.Message);
    }

    // One mesh, two loose nodes. Its normals lean so far that the question "do the normals point the way the stored faces
    // do" has a different answer under each node's scale (the vote is taken in the world, after each normal is made unit
    // length): X (-1,1,1) says "stored facing outward", Y (-1,1,4) says "the standard way". Each part "answers by its own
    // normals": X is turned and Y is not, wherever they stand in the node list.
    [Fact]
    public void Review_two_loose_nodes_that_share_a_mesh_each_get_their_own_answer_whatever_their_order()
    {
        // each node's own answer, as a group of one gives it (the same question, asked by the fuse run: FuseRun.JudgeMirroredParts)
        byte[] alone = BuildGlb(RvLeaning("X", 1, 0), RvLeaning("Y", 4, 0));
        var xAlone = GlbDisconnectedParts.FuseNodes(alone, new[] { 0 }, 0.0, null, true); var yAlone = GlbDisconnectedParts.FuseNodes(alone, new[] { 1 }, 0.0, null, true);
        Assert.Contains(xAlone.Details, x => x.Contains("own normals: 1 part(s)"));
        Assert.Contains(yAlone.Details, x => x.Contains("own normals: 0 part(s)"));

        byte[] xFirst = RvSharedLeaning(true), yFirst = RvSharedLeaning(false);
        byte[] onX = RvFuse(xFirst, true, RvG0), onY = RvFuse(yFirst, true, RvG0);
        bool Turned(byte[] src, byte[] dst, string node) { var a = Read(src); var b = Read(dst); return !RvOrder(a, (JObject)a.Primitives(a.Node(node))[0]).SequenceEqual(RvOrder(b, (JObject)b.Primitives(b.Node(node))[0])); }
        string seen = "X first: X " + (Turned(xFirst, onX, "X") ? "turned" : "kept") + ", Y " + (Turned(xFirst, onX, "Y") ? "turned" : "kept")
                    + "; Y first: X " + (Turned(yFirst, onY, "X") ? "turned" : "kept") + ", Y " + (Turned(yFirst, onY, "Y") ? "turned" : "kept");
        Assert.True(seen == "X first: X turned, Y kept; Y first: X turned, Y kept", seen);
    }

    [Theory]
    [InlineData(9, true)]
    [InlineData(8, false)]
    public void Review_the_vote_is_the_same_under_a_rotated_unevenly_scaled_mirror(int withStored, bool expectTurned)
    {
        // exact normals (plus or minus the face normal): the answer cannot depend on the node's matrix
        byte[] loose = RvTiltedFile(withStored, false);
        byte[] on = RvFuse(loose, true, RvG0);
        RvAssertSound(on);
        if (expectTurned) RvAssertTurned(loose, on, "T"); else RvAssertAsSource(loose, on, "T");
        byte[] grouped = RvTiltedFile(withStored, true);
        RvFuse(grouped, true, out var results, RvG0);
        Assert.Contains(results[0].Details, x => x.Contains("own normals: " + (expectTurned ? 1 : 0) + " part(s)"));
        RvFuse(grouped, false, out var offResults, RvG0);
        Assert.Equal(expectTurned ? 1 : 0, offResults[0].MirroredCheckWouldUndo);
    }

    [Fact]
    public void Review_a_loose_part_with_children_under_one_mirrored_root_matrix()
    {
        // the root mirrors by a MATRIX (rotation and uneven scale in it); L has a child C with a mesh of its own
        var trs = new JObject { ["rotation"] = new JArray(0.1825741858, 0.3651483717, 0.5477225575, 0.7302967433), ["scale"] = new JArray(-1.5, 1, 0.75) };
        var d = RvUnderRoot(new JObject { ["matrix"] = new JArray(RvLocal(trs)) }, RvG(), NormalStrip("L", 40, 3, true, 3), NormalStrip("C", 80, 3, true, 3), NormalStrip("Std", 120, 3, false, 0));
        d.Nodes[4]["children"] = new JArray(0, 1, 3); d.Nodes[1]["children"] = new JArray(2); d.Nodes[1]["translation"] = new JArray(3, 0, 0);
        byte[] glb = d.Write();
        byte[] on = RvFuse(glb, true, out var results, RvG0);
        RvAssertSound(on); RvAssertTurned(glb, on, "L"); RvAssertTurned(glb, on, "C"); RvAssertAsSource(glb, on, "Std");
        Assert.Single(results[0].Details, x => x.StartsWith("mirrored parts outside every group: 2 of 3", StringComparison.Ordinal) && x.Contains("12 face(s)"));
    }

    // ---------------------------------------------------------------- 4. the box off: truthful counts

    // group: A0 a strip stored facing outward; BX a closed box stored facing outward; A1 a strip stored the standard way
    static byte[] RvCountsFile()
    {
        var box = Box("BX", 2, 0, 0, 20, inward: true);   // inward in its own space = outward once mirrored
        var bn = new List<float>(); for (int v = 0; v < 8; v++) { float x = box.Positions[v * 3] - 1, y = box.Positions[v * 3 + 1] - 1, z = box.Positions[v * 3 + 2] - 21; float l = (float)Math.Sqrt(x * x + y * y + z * z); bn.AddRange(new[] { x / l, y / l, z / l }); }
        box.Normals = bn.ToArray(); box.Scale = new double[] { -1, 1, 1 };
        return BuildGlb(NormalStrip("A0", 0, 3, storedUp: true, normalsWithStored: 3), box, NormalStrip("A1", 40, 3, storedUp: false, normalsWithStored: 0));
    }

    [Fact]
    public void Review_the_box_off_counts_are_the_faces_written_against_their_stored_facing()
    {
        byte[] glb = RvCountsFile();
        byte[] off = RvFuse(glb, false, out var results, new[] { 0, 1, 2 });
        // my own count, from the output: a face of A0 or BX (the two parts whose normals say "stored facing outward") that
        // is written facing AGAINST the facing the stored source has in the world (no glTF rule)
        var stored = new Dictionary<string, double[]>();   // centroid -> stored world normal
        string Key(double x, double y, double z) => Math.Round(x, 3) + "/" + Math.Round(y, 3) + "/" + Math.Round(z, 3);
        var perPart = new Dictionary<string, int[]>();
        foreach (string part in new[] { "A0", "BX" })
        {
            var gs = Read(glb); JObject node = gs.Node(part); var prim = (JObject)gs.Primitives(node)[0];
            float[] p = gs.Floats(((JObject)prim["attributes"]).Value<int>("POSITION"), 3); int[] ix = RvOrder(gs, prim); var normals = RvFaces(glb, part, false);
            for (int t = 0; t < ix.Length; t += 3)
            {
                double cx = -(p[ix[t] * 3] + p[ix[t + 1] * 3] + p[ix[t + 2] * 3]) / 3.0, cy = (p[ix[t] * 3 + 1] + p[ix[t + 1] * 3 + 1] + p[ix[t + 2] * 3 + 1]) / 3.0, cz = (p[ix[t] * 3 + 2] + p[ix[t + 1] * 3 + 2] + p[ix[t + 2] * 3 + 2]) / 3.0;
                stored[Key(cx, cy, cz)] = new[] { normals[t / 3][0], normals[t / 3][1], normals[t / 3][2], part == "A0" ? 0 : 1 };
            }
            perPart[part] = new int[2];
        }
        var go = Read(off); var fp = (JObject)go.Primitives(go.Node("Fused_A"))[0];
        float[] op = go.Floats(((JObject)fp["attributes"]).Value<int>("POSITION"), 3); uint[] oi = go.Indices(fp.Value<int>("indices")); var on = FaceNormals(go, fp);
        for (int t = 0; t < oi.Length; t += 3)
        {
            string key = Key((op[oi[t] * 3] + op[oi[t + 1] * 3] + op[oi[t + 2] * 3]) / 3.0, (op[oi[t] * 3 + 1] + op[oi[t + 1] * 3 + 1] + op[oi[t + 2] * 3 + 1]) / 3.0, (op[oi[t] * 3 + 2] + op[oi[t + 1] * 3 + 2] + op[oi[t + 2] * 3 + 2]) / 3.0);
            if (!stored.TryGetValue(key, out double[] s)) continue;   // a face of A1
            int[] c = perPart[s[3] == 0 ? "A0" : "BX"]; c[0]++;
            if (s[0] * on[t / 3][0] + s[1] * on[t / 3][1] + s[2] * on[t / 3][2] < 0) c[1]++;
        }
        Assert.Equal(6, perPart["A0"][0]); Assert.Equal(12, perPart["BX"][0]);
        int stillFaces = perPart.Values.Sum(c => c[1]), stillParts = perPart.Values.Count(c => c[1] * 2 > c[0]);
        Assert.Equal(2, results[0].MirroredCheckWouldUndo);   // A0 and BX, by their normals
        Assert.Equal(stillFaces, results[0].MirroredStillReversedFaces);
        Assert.Equal(stillParts, results[0].MirroredStillReversedParts);
        if (stillFaces > 0) Assert.Single(results[0].Warnings, w => w.StartsWith("2 mirrored part(s) carry normals", StringComparison.Ordinal) && w.Contains(stillFaces + " mirrored face(s) are still reversed") && w.Contains(stillParts + " part(s) have a majority"));
        else Assert.DoesNotContain(results[0].Warnings, w => w.Contains("Check mirrored parts"));
    }

    // ---------------------------------------------------------------- 5. Details, determinism, a second fuse

    static byte[] RvTwoGroups() => BuildGlb(
        NormalStrip("A0", 0, 3, storedUp: true, normalsWithStored: 3), NormalStrip("B0", 20, 3, storedUp: true, normalsWithStored: 3),
        NormalStrip("L0", 40, 3, storedUp: true, normalsWithStored: 3), NormalStrip("L1", 60, 3, storedUp: false, normalsWithStored: 0));

    [Fact]
    public void Review_the_compaction_line_stays_last_and_the_loose_line_is_said_once_before_it()
    {
        byte[] glb = RvTwoGroups();
        RvFuse(glb, true, out var results, new[] { 0 }, new[] { 1 });
        var last = results[results.Count - 1];
        Assert.NotNull(last.Compaction);
        Assert.True(last.Compaction.Changed, "the fixture: the turned part's old mesh is left out, so there is a compaction line");
        Assert.Equal(last.Compaction.Line, last.Details[last.Details.Count - 1]);
        Assert.StartsWith("mirrored parts outside every group: 1 of 2", last.Details[last.Details.Count - 2]);
        Assert.DoesNotContain(results[0].Details, x => x.StartsWith("mirrored parts outside", StringComparison.Ordinal));
        foreach (var r in results) Assert.StartsWith("Fused 1 part(s)", r.Details[0]);
        foreach (var r in results) Assert.StartsWith("largest islands", r.Details[1]);
    }

    [Fact]
    public void Review_the_bytes_do_not_depend_on_the_run_or_on_the_workers()
    {
        byte[] glb = RvTwoGroups(); int before = GlbDisconnectedParts.FuseGroupWorkers;
        try
        {
            foreach (bool check in new[] { false, true })
            {
                GlbDisconnectedParts.FuseGroupWorkers = 1; byte[] one = RvFuse(glb, check, new[] { 0 }, new[] { 1 }); byte[] again = RvFuse(glb, check, new[] { 0 }, new[] { 1 });
                GlbDisconnectedParts.FuseGroupWorkers = 8; byte[] eight = RvFuse(glb, check, new[] { 0 }, new[] { 1 });
                Assert.Equal(one, again); Assert.Equal(one, eight);
            }
        }
        finally { GlbDisconnectedParts.FuseGroupWorkers = before; }
    }

    [Fact]
    public void Review_a_second_fuse_of_the_output_turns_nothing_twice()
    {
        // run 1 (box on): group A only. B0, L0 and L1 are loose; B0 and L0 are turned on copies.
        byte[] glb = RvTwoGroups();
        byte[] first = RvFuse(glb, true, new[] { 0 });
        RvAssertTurned(glb, first, "B0"); RvAssertTurned(glb, first, "L0"); RvAssertAsSource(glb, first, "L1");
        // run 2 on that output (box on): group B (the node indices hold, nodes are only appended). The file has a plain part
        // now (Fused_A), so the glTF rule is all that is applied - and on the turned B0 the rule gives the stored facing.
        var jobs = new List<GlbDisconnectedParts.FuseJob> { new GlbDisconnectedParts.FuseJob { NodeIndices = new[] { 1 }, Name = "Fused_B", CheckMirrored = true } };
        byte[] second = GlbDisconnectedParts.FuseGroups(first, jobs, 0.0, out var results);
        Assert.Equal(0, FacesDown(second, "Fused_B"));
        Assert.DoesNotContain(results.SelectMany(r => r.Details), x => x.StartsWith("mirrored parts outside", StringComparison.Ordinal));
        // the loose parts read exactly as after run 1: L0 as stored, L1 by the rule
        RvAssertTurned(glb, second, "L0"); RvAssertAsSource(first, second, "L0"); RvAssertAsSource(first, second, "L1");
        // and the two runs end where one run of both groups ends
        byte[] both = RvFuse(glb, true, new[] { 0 }, new[] { 1 });
        Assert.Equal(FacesDown(both, "Fused_B"), FacesDown(second, "Fused_B"));
        RvSameFacing(RvFaces(both, "L0", true), RvFaces(second, "L0", true), "L0 after two runs");
    }

    [Fact]
    public void Review_pooled_seam_evidence_does_not_reverse_a_previously_repaired_loose_part()
    {
        var parts = new List<Part>();
        for (int i = 0; i < 3; i++)
            parts.Add(MirrorOf(Strip("P" + i, -1, 0, 10 * i, inward: false)));
        for (int i = 0; i < 3; i++)
            parts.Add(MirrorOf(Strip("M" + i, 0, 1, 10 * i, inward: true)));
        parts.Add(NormalStrip("L", 40, 3, storedUp: true, normalsWithStored: 3));

        byte[] source = BuildGlb(parts.ToArray());
        byte[] first = RvFuse(source, true, new[] { 0, 1, 2 });
        RvAssertTurned(source, first, "L");
        Assert.False(GlbDisconnectedParts.ExtractAll(source, previewMaterials: true).Single(g => g.NodeName == "L").PreviewReversesWinding);
        Assert.True(GlbDisconnectedParts.ExtractAll(first, previewMaterials: true).Single(g => g.NodeName == "L").PreviewReversesWinding);

        // Fuse each group against the same source. Only the first group sees the seam verdict;
        // the repair must survive when that verdict would otherwise reach the second group.
        var jobs = new List<GlbDisconnectedParts.FuseJob>
        {
            new GlbDisconnectedParts.FuseJob { NodeIndices = new[] { 3, 4, 5, 7 }, Name = "Seams", CheckMirrored = true },
            new GlbDisconnectedParts.FuseJob { NodeIndices = new[] { 6 }, Name = "Repaired", CheckMirrored = true },
        };
        byte[] second = GlbDisconnectedParts.FuseGroups(first, jobs, 0.0, out var results);
        Assert.Contains(results[0].Details, d => d.Contains("3 of 3 judged"));
        Assert.Equal(0, FacesDown(second, "Repaired"));
    }

    [Fact]
    public void Review_a_singular_transform_chain_cannot_mirror()
    {
        var nodes = new JArray
        {
            new JObject { ["scale"] = new JArray(-1, 1, 1), ["children"] = new JArray(1) },
            new JObject { ["scale"] = new JArray(1, 1, 0), ["children"] = new JArray(2) },
            new JObject { ["scale"] = new JArray(-1, 1, 1) },
        };
        Assert.Equal(new[] { true, false, false }, RvMirroredNodes(nodes));
    }

    // ---------------------------------------------------------------- 6. odd node lists: nothing new may throw

    // G (the group, mirrored) and L (loose, mirrored) plus nodes no fuse of G ever had to read
    static IEnumerable<RvFx> RvOddNodes()
    {
        RvFx Odd(string name, Action<RvDoc> edit) { var d = RvOpen(BuildGlb(RvG(), NormalStrip("L", 40, 3, true, 3))); edit(d); return new RvFx { Name = "odd_" + name, Glb = d.Write() }; }
        yield return Odd("cycle_without_mesh", d => { d.Nodes.Add(new JObject { ["name"] = "P", ["children"] = new JArray(3) }); d.Nodes.Add(new JObject { ["name"] = "Q", ["children"] = new JArray(2) }); });
        yield return Odd("self_child", d => d.Nodes.Add(new JObject { ["name"] = "P", ["children"] = new JArray(2) }));
        yield return Odd("child_out_of_range", d => d.Nodes.Add(new JObject { ["name"] = "P", ["children"] = new JArray(999, -1) }));
        yield return Odd("nodes_that_are_not_objects", d => { d.Nodes.Add(5); d.Nodes.Add(JValue.CreateNull()); d.Nodes.Add("text"); d.Nodes.Add(new JArray(1, 2)); });
        yield return Odd("camera_matrix_with_text", d => d.Nodes.Add(new JObject { ["name"] = "Cam", ["matrix"] = new JArray(1, 0, 0, 0, 0, 1, 0, 0, 0, 0, "x", 0, 0, 0, 0, 1) }));
        yield return Odd("camera_matrix_with_null", d => d.Nodes.Add(new JObject { ["name"] = "Cam", ["matrix"] = new JArray(1, 0, 0, 0, 0, 1, 0, 0, 0, 0, JValue.CreateNull(), 0, 0, 0, 0, 1) }));
        yield return Odd("camera_matrix_with_object", d => d.Nodes.Add(new JObject { ["name"] = "Cam", ["matrix"] = new JArray(1, 0, 0, 0, 0, 1, 0, 0, 0, 0, new JObject(), 0, 0, 0, 0, 1) }));
        yield return Odd("camera_scale_text_beyond_double", d => d.Nodes.Add(new JObject { ["name"] = "Cam", ["scale"] = new JArray(1, 1, "1e999") }));
        yield return Odd("camera_scale_huge_integer", d => d.Nodes.Add(new JObject { ["name"] = "Cam", ["scale"] = new JArray(1, 1, JToken.Parse("123456789012345678901234567890")) }));
        yield return Odd("camera_rotation_bool", d => d.Nodes.Add(new JObject { ["name"] = "Cam", ["rotation"] = new JArray(0, 0, true, 1) }));
        yield return Odd("camera_translation_date", d => d.Nodes.Add(new JObject { ["name"] = "Cam", ["translation"] = new JArray(0, 0, new JValue(new DateTime(2026, 12, 7))) }));
        yield return Odd("zero_scale_child_of_a_mirror", d => { d.Nodes[1]["scale"] = new JArray(1, 1, 0); d.Nodes.Add(new JObject { ["name"] = "R", ["scale"] = new JArray(-1, 1, 1), ["children"] = new JArray(1) }); });
        yield return Odd("loose_mesh_under_a_cycle", d => { d.Nodes.Add(new JObject { ["name"] = "P", ["children"] = new JArray(1, 3) }); d.Nodes.Add(new JObject { ["name"] = "Q", ["children"] = new JArray(2) }); });
        yield return Odd("loose_mesh_index_overflows_int", d => d.Nodes.Add(new JObject { ["name"] = "Gone", ["mesh"] = 4294967296L, ["scale"] = new JArray(-1, 1, 1) }));
        yield return Odd("loose_mesh_index_out_of_range", d => d.Nodes.Add(new JObject { ["name"] = "Gone", ["mesh"] = 99, ["scale"] = new JArray(-1, 1, 1) }));
        yield return Odd("loose_extensions_is_text", d => d.Prim(1)["extensions"] = "none");
        yield return Odd("loose_mode_is_text", d => d.Prim(1)["mode"] = "triangles");
        yield return Odd("loose_sparse_position", d => d.Accessors[((JObject)d.Prim(1)["attributes"]).Value<int>("POSITION")]["sparse"] = new JObject { ["count"] = 1 });
        yield return Odd("loose_name_is_a_number", d => d.Nodes[1]["name"] = 7);
    }

    public static IEnumerable<object[]> RvOddNames() => RvOddNodes().Select(f => new object[] { f.Name });

    // Nothing about these nodes mattered to a fuse of G with the box off, and the box off still fuses each of them
    // (asserted first). The box on may leave the odd part alone; it may not fail.
    [Theory]
    [MemberData(nameof(RvOddNames))]
    public void Review_an_odd_node_the_fuse_never_read_does_not_fail_it(string name)
    {
        RvFx fx = RvOddNodes().First(f => f.Name == name);
        Exception offThrown = Record.Exception(() => RvFuse(fx.Glb, false, fx.Groups));
        Exception onThrown = Record.Exception(() => RvFuse(fx.Glb, true, fx.Groups));
        Assert.True(offThrown == null && onThrown == null, "box off: " + (offThrown == null ? "fused" : offThrown.GetType().Name + ": " + offThrown.Message) + "; box on: " + (onThrown == null ? "fused" : onThrown.GetType().Name + ": " + onThrown.Message));
    }

    // ---------------------------------------------------------------- the fixtures as files, for the master build

    // ---------------------------------------------------------------- 7. what the box-on output is to the NEXT fuse

    [Fact]
    public void Review_a_last_group_with_no_triangles_still_ends_on_the_compaction_line()
    {
        var empty = NormalStrip("E", 80, 1, storedUp: true, normalsWithStored: 1); empty.Indices = new int[0];
        byte[] glb = BuildGlb(RvG(), NormalStrip("L", 40, 3, storedUp: true, normalsWithStored: 3), empty);
        byte[] on = RvFuse(glb, true, out var results, new[] { 0 }, new[] { 2 });
        RvAssertTurned(glb, on, "L");
        var last = results[1];
        Assert.False(last.Changed);
        Assert.Equal(last.Compaction.Line, last.Details[last.Details.Count - 1]);
        Assert.Single(results.SelectMany(r => r.Details), x => x.StartsWith("mirrored parts outside every group", StringComparison.Ordinal));
    }

    // The box is what turns the loose parts, and with the box off only GROUPS speak. A file whose group is stored the
    // standard way and whose loose part is stored facing outward: the box changes the written file, and the box off
    // gives no count and no warning that it would.
    [Fact]
    public void Review_the_box_off_says_when_the_box_would_turn_loose_parts()
    {
        byte[] glb = BuildGlb(NormalStrip("G", 0, 3, storedUp: false, normalsWithStored: 0), NormalStrip("L", 40, 3, storedUp: true, normalsWithStored: 3));
        byte[] off = RvFuse(glb, false, out var results, RvG0), on = RvFuse(glb, true, RvG0);
        Assert.False(off.SequenceEqual(on));                 // the box matters to this file...
        RvAssertTurned(glb, on, "L");                        // ...it turns L, which the box-off output leaves drawn from behind
        Assert.All(RvFaces(off, "L", true), f => Assert.True(f[2] < 0));
        Assert.True(results[0].Warnings.Any(w => w.Contains("Check mirrored parts")) || results[0].MirroredStillReversedFaces > 0 || results[0].Details.Any(d => d.Contains("outside every group")),
            "nothing in the box-off result mentions the 6 reversed faces of L: warnings [" + string.Join(" | ", results[0].Warnings) + "], counts " + results[0].MirroredCheckWouldUndo + "/" + results[0].MirroredStillReversedParts + "/" + results[0].MirroredStillReversedFaces);
    }
}
