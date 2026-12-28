// The fuse and skinned parts (2026-12-27, a WW1 anti-tank gun whose 47 parts are all bound to one skin of 8 joints;
// user: "it seems I'm unable to fuse" - every group was refused with "fuse static parts only"). A skinned part is fused
// in the pose the file's skeleton holds it - where a viewer and the Vehicle Lab show it - and the shell is a static
// part (editor/GlbDisconnectedParts.Skin.cs).
using System;
using System.Collections.Generic;
using System.Linq;
using Newtonsoft.Json.Linq;
using Xunit;

public partial class GlbFuseTests
{
    // ---- fixtures ----

    static int SkAccessor(RvDoc d, byte[] data, int componentType, string type, int count)
    {
        while ((d.Bin.Count & 3) != 0) d.Bin.Add(0);
        int off = d.Bin.Count; d.Bin.AddRange(data);
        var views = (JArray)d.Root["bufferViews"]; views.Add(new JObject { ["buffer"] = 0, ["byteOffset"] = off, ["byteLength"] = data.Length });
        d.Accessors.Add(new JObject { ["bufferView"] = views.Count - 1, ["componentType"] = componentType, ["count"] = count, ["type"] = type });
        return d.Accessors.Count - 1;
    }

    static byte[] SkBytes(float[] f) { var b = new byte[f.Length * 4]; Buffer.BlockCopy(f, 0, b, 0, b.Length); return b; }

    // A skeleton of two joints, J0 a scene root and J1 its child. The default stands AWAY from its bind place: J0 is 5
    // up, J1 a further 3 along X, the inverse bind matrices are the identity, and a vertex is bound half to each - so
    // the skeleton holds every bound vertex 1.5 along X and 5 up from its stored place, wherever the part's node is.
    sealed class SkRig
    {
        public double[] J0Translation = { 0, 5, 0 }, J0Rotation, J1Translation = { 3, 0, 0 };
        public float[] Ibm0, Ibm1;   // column-major, null = the identity
        public float W0 = 0.5f, W1 = 0.5f;
        public bool SecondSet;   // the second joint's influence in JOINTS_1 / WEIGHTS_1 (a vertex with more than four influences has such a set)
        public bool SecondFirst;  // the second joint named FIRST in JOINTS_0 (so "the first joint" is not joint 0)
        public bool NoIbm;        // the skin has no inverseBindMatrices (the identity)
        public bool Packed;       // ushort joints and weights as normalized unsigned bytes, as exporters write them
        public bool BadJoint;     // a third influence of weight 0.5 on a joint the skin does not have
        public string Clip;       // "linear" or "cubic": the file's first animation puts J0 at (0, 20, 0) turned a sixth round and scales J1 (1, 2, 1) at time 0
        public static SkRig AtBind => new SkRig { J0Translation = new double[] { 0, 0, 0 }, J1Translation = new double[] { 0, 0, 0 } };
    }

    // A real skin on the file `BuildGlb` wrote: the rig's joints after the parts, and every vertex of each named part
    // bound to both (ubyte JOINTS_0, float WEIGHTS_0). `skinOnNode` false leaves the joint data and the skin in the file
    // and takes the part's `skin` away: a static part that carries stray joint data, which the fuse always took.
    static byte[] SkWithSkin(byte[] glb, bool skinOnNode, SkRig rig, params int[] parts)
    {
        var d = RvOpen(glb);
        int j0 = d.Nodes.Count;
        var joint0 = new JObject { ["name"] = "J0", ["translation"] = new JArray(rig.J0Translation), ["children"] = new JArray(j0 + 1) };
        if (rig.J0Rotation != null) joint0["rotation"] = new JArray(rig.J0Rotation);
        d.Nodes.Add(joint0);
        d.Nodes.Add(new JObject { ["name"] = "J1", ["translation"] = new JArray(rig.J1Translation) });
        ((JArray)d.Root["scenes"][0]["nodes"]).Add(j0);
        var identity = new float[16]; for (int k = 0; k < 4; k++) identity[k * 5] = 1f;
        var skin = new JObject { ["joints"] = new JArray(j0, j0 + 1) };
        if (!rig.NoIbm) skin["inverseBindMatrices"] = SkAccessor(d, SkBytes((rig.Ibm0 ?? identity).Concat(rig.Ibm1 ?? identity).ToArray()), 5126, "MAT4", 2);
        d.Root["skins"] = new JArray(skin);
        if (rig.Clip != null)
        {
            bool cubic = rig.Clip == "cubic";
            // two keys, at 0 and 1; a cubic key is in-tangent, value, out-tangent (the tangents are junk a reader must not take for the value)
            float[] Keys(float[] first, float[] second) => cubic ? Enumerable.Repeat(9f, first.Length).Concat(first).Concat(Enumerable.Repeat(9f, first.Length)).Concat(Enumerable.Repeat(7f, first.Length)).Concat(second).Concat(Enumerable.Repeat(7f, first.Length)).ToArray() : first.Concat(second).ToArray();
            int times = SkAccessor(d, SkBytes(new float[] { 0, 1 }), 5126, "SCALAR", 2); int per = cubic ? 6 : 2;
            int tr = SkAccessor(d, SkBytes(Keys(new float[] { 0, 20, 0 }, new float[] { 0, 30, 0 })), 5126, "VEC3", per);
            int ro = SkAccessor(d, SkBytes(Keys(new float[] { 0, 0, 0.5f, (float)Math.Sqrt(0.75) }, new float[] { 0, 0, 0, 1 })), 5126, "VEC4", per);
            int sc = SkAccessor(d, SkBytes(Keys(new float[] { 1, 2, 1 }, new float[] { 1, 1, 1 })), 5126, "VEC3", per);
            string how = cubic ? "CUBICSPLINE" : "LINEAR";
            d.Root["animations"] = new JArray(new JObject {
                ["samplers"] = new JArray(new JObject { ["input"] = times, ["output"] = tr, ["interpolation"] = how }, new JObject { ["input"] = times, ["output"] = ro, ["interpolation"] = how }, new JObject { ["input"] = times, ["output"] = sc, ["interpolation"] = how }),
                ["channels"] = new JArray(
                    new JObject { ["sampler"] = 0, ["target"] = new JObject { ["node"] = j0, ["path"] = "translation" } },
                    new JObject { ["sampler"] = 1, ["target"] = new JObject { ["node"] = j0, ["path"] = "rotation" } },
                    new JObject { ["sampler"] = 2, ["target"] = new JObject { ["node"] = j0 + 1, ["path"] = "scale" } }) });
        }
        foreach (int part in parts)
        {
            var node = (JObject)d.Nodes[part]; int mesh = node.Value<int>("mesh");
            var attrs = (JObject)d.Prim(mesh)["attributes"];
            int count = d.Accessors[attrs.Value<int>("POSITION")].Value<int>("count");
            var joints = new byte[count * 4]; var weights = new float[count * 4];
            var joints1 = new byte[count * 4]; var weights1 = new float[count * 4];
            for (int v = 0; v < count; v++)
            {
                if (rig.SecondFirst) { joints[v * 4] = 1; weights[v * 4] = rig.W1; weights[v * 4 + 1] = rig.W0; continue; }   // (1, 0, ..): the second joint first
                weights[v * 4] = rig.W0;
                if (rig.SecondSet) { joints1[v * 4] = 1; weights1[v * 4] = rig.W1; } else { joints[v * 4 + 1] = 1; weights[v * 4 + 1] = rig.W1; }
                if (rig.BadJoint) { joints[v * 4 + 2] = 9; weights[v * 4 + 2] = 0.5f; }
            }
            if (rig.Packed)
            {
                var wide = new byte[count * 8]; for (int i = 0; i < count * 4; i++) wide[i * 2] = joints[i];
                attrs["JOINTS_0"] = SkAccessor(d, wide, 5123, "VEC4", count);
                attrs["WEIGHTS_0"] = SkAccessor(d, weights.Select(w => (byte)Math.Round(w * 255)).ToArray(), 5121, "VEC4", count);
                ((JObject)d.Accessors[attrs.Value<int>("WEIGHTS_0")])["normalized"] = true;
            }
            else
            {
                attrs["JOINTS_0"] = SkAccessor(d, joints, 5121, "VEC4", count);
                attrs["WEIGHTS_0"] = SkAccessor(d, SkBytes(weights), 5126, "VEC4", count);
            }
            if (rig.SecondSet) { attrs["JOINTS_1"] = SkAccessor(d, joints1, 5121, "VEC4", count); attrs["WEIGHTS_1"] = SkAccessor(d, SkBytes(weights1), 5126, "VEC4", count); }
            if (skinOnNode) node["skin"] = 0; else node.Remove("skin");
        }
        return d.Write();
    }

    // the one thing the fuse still refuses of a part that moves by itself: morph targets on a primitive
    static byte[] SkWithMorphTargets(byte[] glb, int part)
    {
        var d = RvOpen(glb);
        int mesh = ((JObject)d.Nodes[part]).Value<int>("mesh");
        var prim = d.Prim(mesh);
        prim["targets"] = new JArray(new JObject { ["POSITION"] = ((JObject)prim["attributes"]).Value<int>("POSITION") });
        return d.Write();
    }

    static (float lo, float hi) SkRange(float[] p, int axis) => (Enumerable.Range(0, p.Length / 3).Min(i => p[i * 3 + axis]), Enumerable.Range(0, p.Length / 3).Max(i => p[i * 3 + axis]));

    // a fused shell's geometry, primitive by primitive: what two fuses must agree on when their files differ in everything else
    static List<string> SkShell(byte[] glb, string name)
    {
        var g = Read(glb); var lines = new List<string>();
        foreach (JObject prim in g.Primitives(g.Node(name)))
        {
            var attrs = (JObject)prim["attributes"];
            lines.Add("attributes " + string.Join(",", attrs.Properties().Select(x => x.Name).OrderBy(x => x, StringComparer.Ordinal)));
            lines.Add("positions " + string.Join(" ", g.Floats(attrs.Value<int>("POSITION"), 3).Select(x => x.ToString("R", System.Globalization.CultureInfo.InvariantCulture))));
            lines.Add("normals " + string.Join(" ", g.Floats(attrs.Value<int>("NORMAL"), 3).Select(x => x.ToString("R", System.Globalization.CultureInfo.InvariantCulture))));
            lines.Add("indices " + string.Join(" ", g.Indices(prim.Value<int>("indices"))));
        }
        return lines;
    }

    // ---- the rules ----

    [Fact]
    public void A_skinned_part_is_fused_where_its_skeleton_holds_it_and_the_shell_is_static()
    {
        // S is stored at x 0..1, y 0..1 under a node 10 along X; its skeleton holds it at x 1.5..2.5, y 5..6, and there
        // it abuts B, a static part
        var s = Quad("S", 0, 1, 0, 1, 0); s.Translation = new double[] { 10, 0, 0 };
        var b = Quad("B", 2.5f, 3.5f, 5, 6, 0);
        byte[] src = SkWithSkin(BuildGlb(s, b), true, new SkRig(), 0);
        Assert.Equal(0, (int)Read(src).Node("S")["skin"]);   // the fixture: S is bound to the skin

        var r = GlbDisconnectedParts.FuseNodes(src, new[] { 0, 1 }, 0.001);

        Assert.True(r.Changed);
        Assert.Equal(1, r.SkinnedPartsFused);
        Assert.Equal(Math.Sqrt(8.5 * 8.5 + 5 * 5), r.SkinnedMoved, 5);   // from (10..11, 0..1), where its node alone would place it
        Assert.Equal(4, r.SourceTriangles); Assert.Equal(4, r.OutputTriangles);
        Assert.Equal(1, r.IslandsAfter);
        Assert.Equal(8, r.VerticesBefore); Assert.Equal(6, r.VerticesAfter);   // welded to its static neighbour along the seam
        string line = Assert.Single(r.Details, x => x.Contains("skinned part(s)"));
        Assert.StartsWith("1 skinned part(s) fused in the pose the file's skeleton holds them (its first clip at its start), where a glTF viewer and the Vehicle Lab show the model: up to 9.8615 from where the Workshop's preview draws them (it draws a skinned part unposed). The shell is a static part", line);
        Assert.EndsWith("(S)", line);

        var g = Read(r.Bytes);
        var fused = g.Node("S_Fused");
        Assert.Null(fused["skin"]);
        var prim = (JObject)Assert.Single(g.Primitives(fused));
        Assert.Equal(new[] { "NORMAL", "POSITION" }, ((JObject)prim["attributes"]).Properties().Select(x => x.Name).OrderBy(x => x, StringComparer.Ordinal).ToArray());   // no JOINTS_0, no WEIGHTS_0
        float[] p = g.Floats(((JObject)prim["attributes"]).Value<int>("POSITION"), 3);
        Assert.Equal((1.5f, 3.5f), SkRange(p, 0));
        Assert.Equal((5f, 6f), SkRange(p, 1));
        Assert.Equal((0f, 0f), SkRange(p, 2));
        // the source loses its skin with its mesh (a skin without a mesh is invalid glTF); the skeleton stays in the file as it was
        Assert.Null(g.Node("S")["mesh"]); Assert.Null(g.Node("S")["skin"]);
        Assert.Null(g.Node("B")["mesh"]);
        Assert.Equal(new[] { 10.0, 0.0, 0.0 }, g.Node("S")["translation"].Select(x => (double)x).ToArray());
        var skin = (JObject)Assert.Single((JArray)g.Root["skins"]);
        Assert.Equal(2, ((JArray)skin["joints"]).Count);
        Assert.Equal(new[] { 0.0, 5.0, 0.0 }, g.Node("J0")["translation"].Select(x => (double)x).ToArray());
        // nothing of the twin the plan read is in the file: one mesh was added, the shell's
        Assert.Equal(((JArray)Read(src).Root["meshes"]).Count - 2 + 1, ((JArray)g.Root["meshes"]).Count);   // S's and B's left out by the compaction, the shell's added
    }

    // The oracle is the fuse as it always was: the same parts as STATIC parts under nodes that put them where the
    // skeleton holds the skinned ones. Two closed boxes (one wound inward) and a quad: the winding passes have work to do.
    [Fact]
    public void Skinned_parts_fuse_to_the_shell_their_static_twins_at_the_posed_place_do()
    {
        Part[] Parts()
        {
            var a = Box("A", 1, 0, 0, 0, inward: false); var b = Box("B", 1, 1, 0, 0, inward: true); var c = Quad("C", 5, 6, 0, 1, 0);
            return new[] { a, b, c };
        }
        byte[] skinned = SkWithSkin(BuildGlb(Parts()), true, new SkRig(), 0, 1);
        var moved = Parts(); moved[0].Translation = new double[] { 1.5, 5, 0 }; moved[1].Translation = new double[] { 1.5, 5, 0 };
        byte[] twin = BuildGlb(moved);

        var rs = GlbDisconnectedParts.FuseNodes(skinned, new[] { 0, 1, 2 }, 0.001);
        var rt = GlbDisconnectedParts.FuseNodes(twin, new[] { 0, 1, 2 }, 0.001);

        Assert.Equal(2, rs.SkinnedPartsFused); Assert.Equal(0, rt.SkinnedPartsFused); Assert.Equal(0.0, rt.SkinnedMoved);
        Assert.True(rs.FacesRewound > 0, "the fixture: the inward box is turned");
        Assert.Equal(SkShell(rt.Bytes, "A_Fused"), SkShell(rs.Bytes, "A_Fused"));
        Assert.DoesNotContain(rt.Details, x => x.Contains("skinned"));
        // and nothing else is said differently: every line but the skinned one, the timing and the compaction (the files differ in size)
        bool Stable(string x) => !x.StartsWith("timing: ", StringComparison.Ordinal) && !x.Contains("skinned part(s)") && !x.StartsWith("compact", StringComparison.OrdinalIgnoreCase);
        Assert.Equal(rt.Details.Where(Stable), rs.Details.Where(Stable));
        Assert.Equal(rt.Warnings, rs.Warnings);
        Assert.Equal(new[] { rt.VerticesBefore, rt.VerticesAfter, rt.IslandsBefore, rt.IslandsAfter, rt.FacesRewound, rt.OutputTriangles }, new[] { rs.VerticesBefore, rs.VerticesAfter, rs.IslandsBefore, rs.IslandsAfter, rs.FacesRewound, rs.OutputTriangles });
    }

    // A skeleton standing in its bind pose under a part with no transform of its own: posed and unposed are one place,
    // the fuse says so, and the shell is the one the part gives with its `skin` taken away - the file the fuse always took.
    [Fact]
    public void A_skeleton_in_its_bind_pose_moves_nothing_and_says_so()
    {
        byte[] plain = BuildGlb(Box("A", 1, 0, 0, 0, inward: false), Quad("B", 1, 2, 0, 1, 0));
        var rs = GlbDisconnectedParts.FuseNodes(SkWithSkin(plain, true, SkRig.AtBind, 0, 1), new[] { 0, 1 }, 0.001);
        var rt = GlbDisconnectedParts.FuseNodes(SkWithSkin(plain, false, SkRig.AtBind, 0, 1), new[] { 0, 1 }, 0.001);

        Assert.Equal(2, rs.SkinnedPartsFused); Assert.Equal(0.0, rs.SkinnedMoved);
        Assert.Contains("show the model: where the Workshop's preview draws them too. The shell is a static part", Assert.Single(rs.Details, x => x.Contains("skinned part(s)")));
        Assert.Equal(0, rt.SkinnedPartsFused);
        Assert.Equal(SkShell(rt.Bytes, "A_Fused"), SkShell(rs.Bytes, "A_Fused"));
        Assert.Equal(rt.Bytes, rs.Bytes);   // the sources differ only in the `skin` the fuse takes away
        // and a run of one group, which meets the skinned part as FuseNodes does, writes the same file
        byte[] run = GlbDisconnectedParts.FuseGroups(SkWithSkin(plain, true, SkRig.AtBind, 0, 1), new List<GlbDisconnectedParts.FuseJob> { new GlbDisconnectedParts.FuseJob { NodeIndices = new[] { 0, 1 } } }, 0.001, out var one);
        Assert.Equal(rs.Bytes, run); Assert.Equal(2, one[0].SkinnedPartsFused);
    }

    // A skeleton a ten-millionth off its bind place (the gun's joints differ among themselves by three millionths): the
    // shell is where the preview draws the parts, and the report does not call that a distance.
    [Fact]
    public void Float_noise_of_a_resting_skeleton_is_not_a_distance()
    {
        byte[] plain = BuildGlb(Box("A", 1, 0, 0, 0, inward: false), Quad("B", 1, 2, 0, 1, 0));
        var rig = new SkRig { J0Translation = new double[] { 0, 2e-7, 0 }, J1Translation = new double[] { 0, 0, 0 } };
        var r = GlbDisconnectedParts.FuseNodes(SkWithSkin(plain, true, rig, 0, 1), new[] { 0, 1 }, 0.001);
        Assert.Equal(2, r.SkinnedPartsFused); Assert.Equal(0.0, r.SkinnedMoved);
        Assert.Contains("where the Workshop's preview draws them too", Assert.Single(r.Details, x => x.Contains("skinned part(s)")));
    }

    // The posed twin against HAF's own reader (GlbReader + HafTransforms.WorldPositions / WorldNormals at the pose that
    // reader and the Lab's probe evaluate - the first animation at time 0, HafTransforms.PoseAt; the blend a viewer
    // draws): the twin stands where that reader's skinning puts the source - under a joint
    // turned an eighth round with a bind matrix of its own, weights that are not halves, and a part whose node is scaled
    // unevenly and moved (which the pose ignores and the twin must undo; the turned normal lies along none of the
    // scale's axes - turned a quarter it lay along X, and a normal not taken back through the node passed).
    [Theory]
    [InlineData(0.25f, 0.75f, "")]             // uneven weights
    [InlineData(0.2f, 0.2f, "")]               // summing to less than one: normalized
    [InlineData(0f, 1f, "")]                   // all on the second joint
    [InlineData(0f, 0f, "")]                   // none at all: the vertex rides its first JOINTS_0 joint...
    [InlineData(0f, 0f, "second-first")]       // ...which is not joint 0 here (review: the row above could not tell the two apart)
    [InlineData(0.25f, 0.75f, "second-set")]   // the second joint's influence in JOINTS_1 / WEIGHTS_1
    [InlineData(0.25f, 0.75f, "no-ibm")]       // a skin without inverse bind matrices
    [InlineData(0.25f, 0.75f, "packed")]       // ushort joints, weights as normalized bytes
    [InlineData(0.25f, 0.75f, "bad-joint")]    // an influence on a joint the skin does not have: left out, the rest normalized
    [InlineData(0.25f, 0.75f, "linear")]       // the first animation holds the joints elsewhere at time 0 than their stored transforms
    [InlineData(0.25f, 0.75f, "cubic")]        // the same as CUBICSPLINE keys: the value, not a tangent
    public void The_posed_twin_stands_where_the_model_readers_skinning_puts_the_part(float w0, float w1, string variant)
    {
        // a quad in the XZ plane (normal +Y) and a box, both bound; a static part beside them that must not change
        var s = new Part { Name = "S", Positions = new float[] { 0, 0, 0, 2, 0, 0, 2, 0, 1, 0, 0, 1 }, Indices = new[] { 0, 2, 1, 0, 3, 2 }, Normals = new float[] { 0, 1, 0, 0, 1, 0, 0, 1, 0, 0, 1, 0 } };
        s.Translation = new double[] { 10, -3, 2 }; s.Scale = new double[] { 2, 1, 0.5 };
        var k = Box("K", 1, 4, 0, 0, inward: false);
        var plain = Quad("P", 7, 8, 0, 1, 0); plain.Translation = new double[] { 0, 0, 3 };
        bool clip = variant == "linear" || variant == "cubic";
        var rig = new SkRig { J0Rotation = new[] { 0, 0, Math.Sin(Math.PI / 8), Math.Cos(Math.PI / 8) }, Ibm0 = new float[] { 1, 0, 0, 0, 0, 1, 0, 0, 0, 0, 1, 0, -1, 0.5f, 0, 1 }, W0 = w0, W1 = w1,
            SecondSet = variant == "second-set", SecondFirst = variant == "second-first", NoIbm = variant == "no-ibm", Packed = variant == "packed", BadJoint = variant == "bad-joint", Clip = clip ? variant : null };
        byte[] src = SkWithSkin(BuildGlb(s, k, plain), true, rig, 0, 1);

        var posed = GlbDisconnectedParts.PoseSkins(src, null);

        HafModel before = GlbReader.Read(src), after = GlbReader.Read(posed.Bytes);
        Assert.Equal(clip, HafTransforms.PoseAt(before, 0, 0.0) != null);
        // Match the fuse cache, which uses identity for mesh buffers that already contain world-space geometry.
        double[][] worldBefore = HafTransforms.WorldMatrices(before, HafTransforms.PoseAt(before, 0, 0.0)), worldAfter = HafTransforms.WorldMatrices(after);
        var twin = new GlbDisconnectedParts.OccluderCache(posed.Bytes, posedNodes: posed.Nodes);
        foreach (int ni in posed.Nodes) worldAfter[ni] = twin.MeshWorldMatrix((JArray)twin.Document.Root["nodes"], ni);
        double[][] storedBefore = HafTransforms.WorldMatrices(before);
        Assert.Equal(before.Nodes.Count, after.Nodes.Count);
        foreach (int ni in new[] { 0, 1, 2 })
        {
            Assert.Equal(ni < 2 ? 0 : -1, before.Nodes[ni].Skin); Assert.Equal(-1, after.Nodes[ni].Skin);
            var pb = before.Meshes[before.Nodes[ni].Mesh].Primitives[0]; var pa = after.Meshes[after.Nodes[ni].Mesh].Primitives[0];
            Assert.False(pa.Skinned);
            double[] want = HafTransforms.WorldPositions(before, ni, pb, worldBefore), got = HafTransforms.WorldPositions(after, ni, pa, worldAfter);
            Assert.Equal(want.Length, got.Length);
            for (int i = 0; i < want.Length; i++) Assert.True(Math.Abs(want[i] - got[i]) < 1e-5, "node " + ni + " position " + i + ": " + got[i] + ", the reader's skinning gives " + want[i]);
            double[] wantN = HafTransforms.WorldNormals(before, ni, pb, worldBefore), gotN = HafTransforms.WorldNormals(after, ni, pa, worldAfter);
            Assert.Equal(wantN == null, gotN == null);
            if (wantN != null) for (int i = 0; i < wantN.Length; i++) Assert.True(Math.Abs(wantN[i] - gotN[i]) < 1e-5, "node " + ni + " normal " + i + ": " + gotN[i] + ", the reader's skinning gives " + wantN[i]);
            // how far the part moved: against the same vertices placed by the node alone
            double far = 0;
            for (int v = 0; v < pb.VertexCount; v++)
            {
                double[] drawn = HafTransforms.Apply(storedBefore[ni], pb.Positions[v * 3], pb.Positions[v * 3 + 1], pb.Positions[v * 3 + 2], 1);
                far = Math.Max(far, Math.Sqrt(Enumerable.Range(0, 3).Sum(a => (want[v * 3 + a] - drawn[a]) * (want[v * 3 + a] - drawn[a]))));
            }
            if (ni < 2) { Assert.True(far > 1, "the fixture: the skeleton holds node " + ni + " away from its node's place"); Assert.Equal(far, posed.Moved[ni], 3); }
            else Assert.False(posed.Moved.ContainsKey(ni));
        }
        // the fixture turns: S's normal, +Y as stored, lies along none of the node's scale axes where the skeleton holds it
        double[] turned = HafTransforms.WorldNormals(before, 0, before.Meshes[before.Nodes[0].Mesh].Primitives[0], worldBefore);
        Assert.True(Math.Abs(turned[0]) > 0.1 && Math.Abs(turned[1]) > 0.1, "the fixture: the joint turns S's normal off the axes (" + turned[0] + ", " + turned[1] + ", " + turned[2] + ")");
        if (!clip) Assert.True(Math.Abs(turned[0] + Math.Sqrt(0.5)) < 1e-6 && Math.Abs(turned[1] - Math.Sqrt(0.5)) < 1e-6, "the fixture: an eighth round");
        Assert.Equal(variant == "second-set", before.Meshes[before.Nodes[0].Mesh].Primitives[0].Joints1 != null);
        // a clip moves the part: where the stored joints alone would hold it is somewhere else
        if (clip)
        {
            double[] stored = HafTransforms.WorldPositions(before, 0, before.Meshes[before.Nodes[0].Mesh].Primitives[0], storedBefore);
            double[] started = HafTransforms.WorldPositions(before, 0, before.Meshes[before.Nodes[0].Mesh].Primitives[0], worldBefore);
            Assert.True(Enumerable.Range(0, stored.Length).Max(i => Math.Abs(stored[i] - started[i])) > 5, "the fixture: the clip's start is not the stored pose");
        }
        // the static part is the file's own: same mesh, same accessors
        var sourceNodes = (JArray)Read(src).Root["nodes"]; var twinNodes = (JArray)Read(posed.Bytes).Root["nodes"];
        Assert.Equal((int)sourceNodes[2]["mesh"], (int)twinNodes[2]["mesh"]);
        Assert.Equal(new Dictionary<int, int> { { (int)twinNodes[0]["mesh"], 0 }, { (int)twinNodes[1]["mesh"], 1 } }, posed.SourceMeshOf);
    }

    [Fact]
    public void A_run_counts_the_skinned_parts_of_each_group_and_leaves_the_others_bound()
    {
        // group 0: A and B, both static; group 1: C and D, both skinned; E is skinned and in no group
        var a = Quad("A", 0, 1, 0, 1, 0); var b = Quad("B", 1, 2, 0, 1, 0);
        var c = Quad("C", 0, 1, 3, 4, 0); var dd = Quad("D", 1, 2, 3, 4, 0); var e = Quad("E", 0, 1, 6, 7, 0);
        byte[] src = SkWithSkin(BuildGlb(a, b, c, dd, e), true, new SkRig(), 2, 3, 4);
        var jobs = new List<GlbDisconnectedParts.FuseJob> {
            new GlbDisconnectedParts.FuseJob { NodeIndices = new[] { 0, 1 }, Name = "Fused_A_A" },
            new GlbDisconnectedParts.FuseJob { NodeIndices = new[] { 2, 3 }, Name = "Fused_B_C" } };

        int last = -1;
        byte[] fused = GlbDisconnectedParts.FuseGroups(src, jobs, 0.001, out var results, n => last = n);

        Assert.Equal(2, last);
        Assert.Equal(0, results[0].SkinnedPartsFused); Assert.Equal(2, results[1].SkinnedPartsFused);
        Assert.Equal(0.0, results[0].SkinnedMoved); Assert.Equal(Math.Sqrt(1.5 * 1.5 + 5 * 5), results[1].SkinnedMoved, 5);
        Assert.DoesNotContain(results[0].Details, x => x.Contains("skinned"));
        Assert.EndsWith("(C, D)", Assert.Single(results[1].Details, x => x.Contains("skinned part(s)")));
        var g = Read(fused);
        Assert.Null(g.Node("Fused_A_A")["skin"]); Assert.Null(g.Node("Fused_B_C")["skin"]);
        Assert.Null(g.Node("C")["skin"]); Assert.Null(g.Node("D")["skin"]); Assert.Null(g.Node("C")["mesh"]);
        float[] p = g.Floats(((JObject)((JObject)g.Primitives(g.Node("Fused_B_C"))[0])["attributes"]).Value<int>("POSITION"), 3);
        Assert.Equal((1.5f, 3.5f), SkRange(p, 0)); Assert.Equal((8f, 9f), SkRange(p, 1));   // C and D where the skeleton holds them, welded into one sheet
        Assert.Equal(6, p.Length / 3);
        // the static group is what it is in a file without the skeleton
        var alone = GlbDisconnectedParts.FuseNodes(BuildGlb(a, b), new[] { 0, 1 }, 0.001, "Fused_A_A");
        Assert.Equal(SkShell(alone.Bytes, "Fused_A_A"), SkShell(fused, "Fused_A_A"));
        // the part no group names is as it was: bound, with its mesh and its joint data
        Assert.Equal(0, (int)g.Node("E")["skin"]);
        var eAttrs = (JObject)((JObject)g.Primitives(g.Node("E"))[0])["attributes"];
        Assert.NotNull(eAttrs["JOINTS_0"]); Assert.NotNull(eAttrs["WEIGHTS_0"]);
        float[] ep = g.Floats(eAttrs.Value<int>("POSITION"), 3);
        Assert.Equal((0f, 1f), SkRange(ep, 0)); Assert.Equal((6f, 7f), SkRange(ep, 1));   // its stored vertices, not the twin's
        // a fused output fuses again: nothing in it is a skinned node without a mesh
        foreach (JObject n in g.Root["nodes"].OfType<JObject>()) Assert.True(n["skin"] == null || n["mesh"] != null, (string)n["name"] + " keeps a skin without a mesh");
        // and one group at a time gives the same file as the run (the chain: group 0, then group 1 on its output)
        var first = GlbDisconnectedParts.FuseNodes(src, new[] { 0, 1 }, 0.001, "Fused_A_A");
        var second = GlbDisconnectedParts.FuseNodes(first.Bytes, new[] { 2, 3 }, 0.001, "Fused_B_C");
        Assert.Equal(SkShell(second.Bytes, "Fused_B_C"), SkShell(fused, "Fused_B_C"));
    }

    // A GROUP AND THE PARTS ROUND IT ARE READ IN ONE POSE. A pair of faces lying on each other (a static part, its own
    // group) and a closed case (a skinned part, another group) that is STORED a hundred above the pair and HELD round
    // it by the skeleton. The hidden-twin pass asks what else of the file is in the way of a camera
    // (GlbFuseHiddenTwinTests.Groups_fused_together_see_each_other): with the case where the skeleton holds it, nothing
    // sees the pair; with the same skeleton in its bind pose the case stays above and the pair lies in the open.
    // The third row: the case's own node mirrors. A posed part is wound as stored whatever its node, in the ray tree as
    // in the gather - rewound there, its walls would look inward, stop no ray, and the pair would lie in the open.
    [Theory]
    [InlineData(true, false, "4 buried on both sides")]
    [InlineData(false, false, "kept: 4 whose pair shows on both sides")]
    [InlineData(true, true, "4 buried on both sides")]
    public void A_group_is_judged_against_the_parts_round_it_where_the_skeleton_holds_them(bool held, bool mirroredNode, string expected)
    {
        var pair = new Part { Name = "Pair", Positions = new float[] { 24, 4, 5, 26, 4, 5, 26, 6, 5, 24, 6, 5, 24, 6, 5, 26, 6, 5, 26, 4, 5, 24, 4, 5 }, Indices = new[] { 0, 1, 2, 0, 2, 3, 4, 5, 6, 4, 6, 7 } };
        var caseAbove = Box("Case", 10, 20, 100, 0, inward: false);   // x 20..30, y 100..110, z 0..10
        if (mirroredNode) caseAbove.Scale = new double[] { -1, 1, 1 };
        var rig = held ? new SkRig { J0Translation = new double[] { 0, -100, 0 }, J1Translation = new double[] { 0, 0, 0 } } : SkRig.AtBind;
        byte[] src = SkWithSkin(BuildGlb(pair, caseAbove), true, rig, 1);
        var jobs = new List<GlbDisconnectedParts.FuseJob> {
            new GlbDisconnectedParts.FuseJob { NodeIndices = new[] { 0 }, Name = "Fused_A" },
            new GlbDisconnectedParts.FuseJob { NodeIndices = new[] { 1 }, Name = "Fused_B" } };

        byte[] fused = GlbDisconnectedParts.FuseGroups(src, jobs, 0, out var results);

        Assert.Equal(0, results[0].SkinnedPartsFused); Assert.Equal(1, results[1].SkinnedPartsFused);
        Assert.Equal(!held ? 0.0 : mirroredNode ? Math.Sqrt(60 * 60 + 100 * 100) : 100.0, results[1].SkinnedMoved, 4);   // (its node alone would draw it mirrored, at x -30..-20)
        Assert.Contains(expected, Assert.Single(results[0].Details, x => x.StartsWith("hidden twins:", StringComparison.Ordinal)));
        var g = Read(fused);
        float[] p = g.Floats(((JObject)((JObject)g.Primitives(g.Node("Fused_B"))[0])["attributes"]).Value<int>("POSITION"), 3);
        Assert.Equal(held ? (0f, 10f) : (100f, 110f), SkRange(p, 1));
        Assert.Equal((20f, 30f), SkRange(p, 0));   // not mirrored to -30..-20: a skinned part's own node is ignored
    }

    // The children the Model Cutter splits from one skinned mesh point into their parent's vertex buffers, each with
    // its own indices (the gun's 31 wheel and carriage pieces over one buffer of 6,557 vertices). The twin poses that
    // buffer ONCE, and a child's distance is over the vertices its own triangles name.
    [Fact]
    public void Split_children_of_a_skinned_part_share_one_posed_buffer()
    {
        // two far triangles in one part: the Cutter's Split makes each a child over the part's buffers
        var two = new Part { Name = "Two", Positions = new float[] { 0, 0, 0, 1, 0, 0, 0, 1, 0, 50, 0, 0, 51, 0, 0, 50, 1, 0 }, Indices = new[] { 0, 1, 2, 3, 4, 5 } };
        byte[] split = GlbDisconnectedParts.Split(SkWithSkin(BuildGlb(two, Quad("B", 0, 1, 9, 10, 0)), true, new SkRig(), 0), new HashSet<string> { "Two" }, 0).Bytes;
        var gs = Read(split);
        var children = gs.Root["nodes"].OfType<JObject>().Select((n, i) => (n, i)).Where(x => ((string)x.n["name"] ?? "").StartsWith("Two_Part_", StringComparison.Ordinal)).ToList();
        Assert.Equal(2, children.Count);
        Assert.All(children, x => Assert.Equal(0, (int)x.n["skin"]));
        int PositionOf(Glb g, JObject n) => ((JObject)((JObject)g.Primitives(n)[0])["attributes"]).Value<int>("POSITION");
        Assert.Equal(PositionOf(gs, children[0].n), PositionOf(gs, children[1].n));   // the fixture: one buffer for both

        var posed = GlbDisconnectedParts.PoseSkins(split, null);
        var gp = Read(posed.Bytes);
        var twinChildren = children.Select(x => (JObject)gp.Root["nodes"][x.i]).ToList();
        Assert.Equal(PositionOf(gp, twinChildren[0]), PositionOf(gp, twinChildren[1]));
        Assert.NotEqual(PositionOf(gs, children[0].n), PositionOf(gp, twinChildren[0]));
        Assert.Equal(((JArray)gs.Root["accessors"]).Count + 1, ((JArray)gp.Root["accessors"]).Count);   // one posed POSITION accessor for the two children
        Assert.All(children, x => Assert.Equal(Math.Sqrt(1.5 * 1.5 + 5 * 5), posed.Moved[x.i], 5));

        // and both children fuse into one shell where the skeleton holds them
        var r = GlbDisconnectedParts.FuseNodes(split, children.Select(x => x.i).ToList(), 0.0);
        Assert.Equal(2, r.SkinnedPartsFused); Assert.Equal(2, r.OutputTriangles); Assert.Equal(6, r.VerticesAfter);
        var gf = Read(r.Bytes);
        float[] p = gf.Floats(PositionOf(gf, gf.Node(r.FusedNodeName)), 3);
        Assert.Equal((1.5f, 52.5f), SkRange(p, 0)); Assert.Equal((5f, 6f), SkRange(p, 1));
    }

    // The plan of a skinned group is made on the twin, whose skinned parts point at posed COPIES of their meshes; what it
    // says of the file is said in the file's own numbers: a second node that draws the fused part's mesh is still named.
    [Fact]
    public void A_node_that_shares_a_fused_skinned_mesh_is_still_named()
    {
        var d = RvOpen(BuildGlb(Quad("S", 0, 1, 0, 1, 0), Quad("Again", 0, 1, 0, 1, 0), Quad("B", 1, 2, 0, 1, 0)));
        d.Nodes[1]["mesh"] = 0; d.Nodes[1]["translation"] = new JArray(0, 50, 0);
        byte[] src = SkWithSkin(d.Write(), true, new SkRig(), 0);   // S is bound; Again draws the same mesh, unbound, 50 up
        var r = GlbDisconnectedParts.FuseNodes(src, new[] { 0, 2 }, 0.0);
        Assert.Equal(1, r.SkinnedPartsFused);
        Assert.Contains("Node 1 shares a fused part's mesh and keeps the ORIGINAL geometry (instanced part).", r.Warnings);
        Assert.Equal(2, r.MeshesSplit);
        var g = Read(r.Bytes);
        Assert.Equal(0, (int)g.Node("Again")["mesh"]);   // and it does keep it: the file's mesh, not the twin's copy
        Assert.NotNull(((JObject)((JObject)g.Primitives(g.Node("Again"))[0])["attributes"])["JOINTS_0"]);
    }

    // The run's mirrored verdict re-plans the groups that could not see it themselves (2026-09-20, the frigate's deck):
    // a re-plan reads the twin as the first plan did. Group A is the evidence, three plain strips each abutted by a
    // mirrored one stored facing outward; group B is one mirrored strip on its own (static, stored the same way) and a
    // skinned sheet beside it.
    [Fact]
    public void A_group_with_a_skinned_part_follows_the_runs_mirrored_verdict()
    {
        var parts = MirrorPairs(true, true, true).ToList();
        var lone = Strip("Lone", 0, 1, 40, inward: true); lone.Scale = new double[] { -1, 1, 1 };
        parts.Add(lone);
        parts.Add(Quad("Q", 5, 6, 0, 1, 40));
        byte[] src = SkWithSkin(BuildGlb(parts.ToArray()), true, SkRig.AtBind, 7);
        var jobs = new List<GlbDisconnectedParts.FuseJob> {
            new GlbDisconnectedParts.FuseJob { NodeIndices = new[] { 0, 1, 2, 3, 4, 5 }, Name = "Fused_A", CheckMirrored = true },
            new GlbDisconnectedParts.FuseJob { NodeIndices = new[] { 6, 7 }, Name = "Fused_B", CheckMirrored = true } };
        byte[] fused = GlbDisconnectedParts.FuseGroups(src, jobs, 0.0, out var on);
        Assert.Equal(0, on[0].SkinnedPartsFused); Assert.Equal(1, on[1].SkinnedPartsFused);
        Assert.Contains(on[1].Details, x => x.StartsWith("mirrored parts", StringComparison.Ordinal) && x.Contains("undone for 1 part(s)") && x.Contains("the verdict of the other groups"));
        Assert.Single(on[1].Details, x => x.Contains("skinned part(s)"));
        Assert.Equal(0, FacesDown(fused, "Fused_A")); Assert.Equal(0, FacesDown(fused, "Fused_B"));   // the lone strip turned outward by the verdict, the skinned sheet as stored
        Assert.Equal(8, TriangleCount(Read(fused), Read(fused).Node("Fused_B")));
        Assert.Null(Read(fused).Node("Q")["skin"]);
    }

    // A SKINNED PART UNDER A MIRRORED NODE IS NOT A MIRRORED PART. It is placed by its joints; its own node - mirror and
    // all - is ignored, so nothing reverses its faces. The Lab's probe reads it so (VehicleProbe.Visibility.cs), and so
    // does HAF's reader. (Review of PR #415: the first cut reversed it as a static part's and wrote a sound sheet
    // facing down, with a warning that blamed the file.)
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void A_skinned_part_under_a_mirrored_node_keeps_its_faces(bool checkMirrored)
    {
        var s = Quad("S", 0, 1, 0, 1, 0); s.Normals = new float[] { 0, 0, 1, 0, 0, 1, 0, 0, 1, 0, 0, 1 }; s.Scale = new double[] { -1, 1, 1 };
        byte[] src = SkWithSkin(BuildGlb(s, Quad("B", 1, 2, 0, 1, 0)), true, SkRig.AtBind, 0);
        // the reader's posed part: where it is stored (x 0..1, not mirrored to -1..0), facing +Z as stored
        HafModel m = GlbReader.Read(src); var prim = m.Meshes[m.Nodes[0].Mesh].Primitives[0]; var world = HafTransforms.WorldMatrices(m);
        double[] want = HafTransforms.WorldPositions(m, 0, prim, world);
        Assert.Equal(0.0, Enumerable.Range(0, 4).Min(v => want[v * 3]), 6); Assert.Equal(1.0, Enumerable.Range(0, 4).Max(v => want[v * 3]), 6);

        var r = GlbDisconnectedParts.FuseNodes(src, new[] { 0, 1 }, 0.0, null, checkMirrored);

        var g = Read(r.Bytes); var fusedPrim = (JObject)Assert.Single(g.Primitives(g.Node("S_Fused")));
        Assert.All(FaceNormals(g, fusedPrim), n => Assert.True(n[2] > 0, "a face of the shell looks down"));
        float[] p = g.Floats(((JObject)fusedPrim["attributes"]).Value<int>("POSITION"), 3), nrm = g.Floats(((JObject)fusedPrim["attributes"]).Value<int>("NORMAL"), 3);
        Assert.Equal((0f, 2f), SkRange(p, 0));   // S at x 0..1, welded to B at 1..2
        Assert.Equal(6, p.Length / 3); Assert.Equal(0, r.FacesRewound);
        for (int i = 0; i < nrm.Length / 3; i++) Assert.True(nrm[i * 3 + 2] > 0.99f, "vertex " + i + " is lit from below");
        Assert.DoesNotContain(r.Warnings, w => w.Contains("mirrored"));
        Assert.DoesNotContain(r.Details, d => d.StartsWith("mirrored parts", StringComparison.Ordinal));
        Assert.Equal(0, r.MirroredStillReversedFaces);
    }

    // The fuse writes the pose of the first clip's start, as the reader and the Lab's probe evaluate it - not the joints'
    // stored transforms (review of PR #415: a file whose clip keys the joint to 20 up got its shell 5 up).
    [Fact]
    public void A_skinned_part_is_fused_where_the_first_clip_starts()
    {
        var s = Quad("S", 0, 1, 0, 1, 0);
        byte[] stored = SkWithSkin(BuildGlb(s, Quad("B", 5, 6, 0, 1, 0)), true, new SkRig(), 0);
        byte[] clipped = SkWithSkin(BuildGlb(s, Quad("B", 5, 6, 0, 1, 0)), true, new SkRig { Clip = "linear" }, 0);
        float[] Shell(byte[] src)
        {
            var r = GlbDisconnectedParts.FuseNodes(src, new[] { 0 }, 0.0);
            var g = Read(r.Bytes);
            return g.Floats(((JObject)((JObject)g.Primitives(g.Node("S_Fused"))[0])["attributes"]).Value<int>("POSITION"), 3);
        }
        Assert.Equal((5f, 6f), SkRange(Shell(stored), 1));   // J0 stored 5 up
        // the clip: J0 at (0, 20, 0) turned a sixth round, J1 (3 along J0's X) scaled; what the reader makes of that
        HafModel m = GlbReader.Read(clipped); var prim = m.Meshes[m.Nodes[0].Mesh].Primitives[0];
        double[] want = HafTransforms.WorldPositions(m, 0, prim, HafTransforms.WorldMatrices(m, HafTransforms.PoseAt(m, 0, 0.0)));
        float[] got = Shell(clipped);
        Assert.Equal(want.Length, got.Length);
        Assert.True(Enumerable.Range(0, 4).Min(v => want[v * 3 + 1]) > 19, "the fixture: the clip holds the part about 20 up");
        foreach (int axis in new[] { 0, 1, 2 })
        {
            Assert.Equal(Enumerable.Range(0, 4).Min(v => want[v * 3 + axis]), SkRange(got, axis).lo, 4);
            Assert.Equal(Enumerable.Range(0, 4).Max(v => want[v * 3 + axis]), SkRange(got, axis).hi, 4);
        }
    }

    // One mesh on two skinned nodes that stand in different places: both are held in ONE place by the skeleton (a
    // skinned part's own node is ignored), with one posed buffer, and each is as far from where its
    // node would draw it as that node says.
    [Fact]
    public void One_mesh_on_two_skinned_nodes_shares_posed_geometry()
    {
        var d = RvOpen(BuildGlb(Quad("S", 0, 1, 0, 1, 0), Quad("Again", 0, 1, 0, 1, 0), Quad("B", 7, 8, 0, 1, 0)));
        d.Nodes[1]["mesh"] = 0; d.Nodes[1]["translation"] = new JArray(0, 50, 0); d.Nodes[1]["scale"] = new JArray(2, 2, 2);
        byte[] src = SkWithSkin(d.Write(), true, new SkRig(), 0, 1);
        var posed = GlbDisconnectedParts.PoseSkins(src, null);
        HafModel before = GlbReader.Read(src), after = GlbReader.Read(posed.Bytes);
        double[][] wb = HafTransforms.WorldMatrices(before);
        Assert.Equal(after.Nodes[0].Mesh, after.Nodes[1].Mesh);
        foreach (int ni in new[] { 0, 1 })
        {
            double[] want = HafTransforms.WorldPositions(before, ni, before.Meshes[before.Nodes[ni].Mesh].Primitives[0], wb);
            float[] got = after.Meshes[after.Nodes[ni].Mesh].Primitives[0].Positions;
            for (int i = 0; i < want.Length; i++) Assert.True(Math.Abs(want[i] - got[i]) < 1e-5, "node " + ni + " position " + i + ": " + got[i] + " for " + want[i]);
        }
        Assert.Equal(Math.Sqrt(1.5 * 1.5 + 5 * 5), posed.Moved[0], 5);
        Assert.True(posed.Moved[1] > 40, "Again's node draws it 50 up and twice the size: " + posed.Moved[1]);
    }

    // A skinned part in NO group is only something the groups are judged against. When it cannot be posed the fuse goes
    // on, reads it where its node places it - as every skinned part was read until this change - and says so once
    // (review of PR #415: such a part refused the whole fuse, where a static group of the same file fused).
    [Theory]
    [InlineData("JOINTS_2", "'X' has more than eight influences per vertex (JOINTS_2)")]
    [InlineData("missing-skin", "'X' references a missing skin or a skin without joints.")]
    [InlineData("sparse", "'X': Sparse accessors are not supported by this splitter.")]
    public void A_skinned_part_in_no_group_that_cannot_be_posed_does_not_stop_the_fuse(string kind, string said)
    {
        var x = Quad("X", 0, 1, 20, 21, 0);
        var d = RvOpen(SkWithSkin(BuildGlb(Quad("C", 0, 1, 0, 1, 0), Quad("B", 1.5f, 2.5f, 5, 6, 0), x), true, new SkRig(), 0, 2));
        var attrs = (JObject)d.Prim(2)["attributes"];
        if (kind == "JOINTS_2") attrs["JOINTS_2"] = attrs.Value<int>("JOINTS_0");
        if (kind == "missing-skin") d.Nodes[2]["skin"] = 7;
        if (kind == "sparse") ((JObject)d.Accessors[attrs.Value<int>("JOINTS_0")])["sparse"] = new JObject { ["count"] = 1 };
        byte[] src = d.Write();
        foreach (bool run in new[] { false, true })
        {
            GlbDisconnectedParts.Result r; byte[] bytes;
            if (run)
            {
                bytes = GlbDisconnectedParts.FuseGroups(src, new List<GlbDisconnectedParts.FuseJob> { new GlbDisconnectedParts.FuseJob { NodeIndices = new[] { 0 }, Name = "One" }, new GlbDisconnectedParts.FuseJob { NodeIndices = new[] { 1 }, Name = "Two" } }, 0.0, out var results);
                r = results[1]; Assert.DoesNotContain(results[0].Details, y => y.Contains("could not be posed"));   // said once, with the last shell
                Assert.Equal(1, results[0].SkinnedPartsFused);
            }
            else { r = GlbDisconnectedParts.FuseNodes(src, new[] { 0, 1 }, 0.0); bytes = r.Bytes; Assert.Equal(1, r.SkinnedPartsFused); Assert.Equal(1, r.IslandsAfter); }
            string line = Assert.Single(r.Details, y => y.Contains("could not be posed"));
            Assert.StartsWith("1 skinned part(s) in no group could not be posed and were read where their own nodes place them, as before: " + said, line);
            var g = Read(bytes);
            Assert.Equal((int)d.Nodes[2]["skin"], (int)g.Node("X")["skin"]);
            Assert.NotNull(g.Node("X")["mesh"]);
        }
    }

    [Theory]
    [InlineData("JOINTS_2", "'S' has more than eight influences per vertex (JOINTS_2) — the fuse does not carry them.")]
    [InlineData("JOINTS_1", "'S' has one of JOINTS_1 / WEIGHTS_1 without the other.")]
    [InlineData("count", "'S' has joint data for 3 vertices and positions for 4.")]
    [InlineData("sparse", "'S' is skinned and cannot be posed: Sparse accessors are not supported by this splitter.")]
    public void Joint_data_the_blend_cannot_read_is_refused_by_name(string kind, string message)
    {
        var s = Quad("S", 0, 1, 0, 1, 0);
        var d = RvOpen(SkWithSkin(BuildGlb(s, Quad("B", 1, 2, 0, 1, 0)), true, new SkRig(), 0));
        var attrs = (JObject)d.Prim(0)["attributes"];
        if (kind == "JOINTS_2" || kind == "JOINTS_1") attrs[kind] = attrs.Value<int>("JOINTS_0");
        if (kind == "count") attrs["WEIGHTS_0"] = SkAccessor(d, SkBytes(new float[12]), 5126, "VEC4", 3);
        if (kind == "sparse") ((JObject)d.Accessors[attrs.Value<int>("JOINTS_0")])["sparse"] = new JObject { ["count"] = 1 };
        byte[] src = d.Write();
        var thrown = Assert.Throws<System.IO.InvalidDataException>(() => GlbDisconnectedParts.FuseNodes(src, new[] { 0, 1 }, 0.001));
        Assert.Equal(message, thrown.Message);
        Assert.True(GlbDisconnectedParts.PoseRefused(thrown));   // what the Bake Tests' Workshop row skips on
        // a run of groups refuses it the same way, whether it looks first (two groups) or meets it (one)
        foreach (var jobs in new[] { new[] { new[] { 0 }, new[] { 1 } }, new[] { new[] { 0, 1 } } })
            Assert.Equal(message, Assert.Throws<System.IO.InvalidDataException>(() => GlbDisconnectedParts.FuseGroups(src, jobs.Select(j => new GlbDisconnectedParts.FuseJob { NodeIndices = j }).ToList(), 0.001, out _)).Message);
        Assert.False(GlbDisconnectedParts.PoseRefused(new System.IO.InvalidDataException("'S' has morph targets — fuse static parts only.")));
    }

    [Theory]
    [InlineData("noskin", "references a missing skin or a skin without joints.")]
    [InlineData("nojoints", "references a missing skin or a skin without joints.")]
    [InlineData("nodata", "has no primitive with both JOINTS_0 and WEIGHTS_0.")]
    public void A_selected_part_whose_skin_cannot_pose_it_is_refused(string kind, string message)
    {
        var s = Quad("S", 0, 1, 0, 1, 0); s.Translation = new double[] { 10, 0, 0 };
        var d = RvOpen(SkWithSkin(BuildGlb(s, Quad("B", 11, 12, 0, 1, 0)), true, new SkRig(), 0));
        if (kind == "noskin") d.Nodes[0]["skin"] = 7;
        if (kind == "nojoints") d.Root["skins"][0]["joints"] = new JArray();
        if (kind == "nodata") { var attrs = (JObject)d.Prim(0)["attributes"]; attrs.Remove("JOINTS_0"); attrs.Remove("WEIGHTS_0"); }
        var error = Assert.Throws<System.IO.InvalidDataException>(() => GlbDisconnectedParts.FuseNodes(d.Write(), new[] { 0, 1 }, 0.001));
        Assert.Equal("'S' " + message, error.Message);
        Assert.True(GlbDisconnectedParts.PoseRefused(error));
    }

    [Theory]
    [InlineData(0, 0)]
    [InlineData(1, 100000000)]
    public void A_skinned_part_ignores_its_own_singular_or_distant_transform(double yScale, double xTranslation)
    {
        var s = Quad("S", 0, 1, 0, 1, 0);
        s.Translation = new[] { xTranslation, 0.0, 0.0 };
        s.Scale = new[] { 1.0, yScale, 1.0 };
        byte[] source = SkWithSkin(BuildGlb(s, Quad("B", 2.5f, 3.5f, 5, 6, 0)), true, new SkRig(), 0);
        var r = GlbDisconnectedParts.FuseNodes(source, new[] { 0, 1 }, 0.001);
        Assert.Equal(1, r.SkinnedPartsFused);
        var g = Read(r.Bytes);
        float[] p = g.Floats(((JObject)((JObject)g.Primitives(g.Node("S_Fused"))[0])["attributes"]).Value<int>("POSITION"), 3);
        Assert.Equal((1.5f, 3.5f), SkRange(p, 0)); Assert.Equal((5f, 6f), SkRange(p, 1));
        Assert.Equal(6, p.Length / 3);
        Assert.Null(g.Node("S")["skin"]);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void An_unreadable_animation_channel_only_blocks_skins_using_its_target(bool targetsJoint)
    {
        var d = RvOpen(SkWithSkin(BuildGlb(Quad("S", 0, 1, 0, 1, 0), Quad("B", 7, 8, 0, 1, 0)),
            true, new SkRig { Clip = "linear" }, 0));
        JToken animation = d.Root["animations"][0];
        var channel = animation["channels"][0];
        if (!targetsJoint) channel["target"]["node"] = 1;
        int output = animation["samplers"][0].Value<int>("output");
        d.Accessors[output]["sparse"] = new JObject { ["count"] = 1 };
        byte[] source = d.Write();
        if (targetsJoint)
        {
            var error = Assert.Throws<System.IO.InvalidDataException>(() => GlbDisconnectedParts.FuseNodes(source, new[] { 0 }, 0));
            Assert.StartsWith("'S' is skinned and cannot be posed: Cannot read the first animation for node 2", error.Message);
        }
        else
        {
            var result = GlbDisconnectedParts.FuseNodes(source, new[] { 0 }, 0);
            Assert.Equal(1, result.SkinnedPartsFused);
            Assert.NotNull(Read(result.Bytes).Node("S_Fused")["mesh"]);
        }
    }
}
