using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using Xunit;

public class GlbDisconnectedPartsTests
{
    [Fact]
    public void Preview_reads_the_materials_uv_set_separately_for_each_primitive()
    {
        var model = new HafModel();
        model.Materials.Add(new HafMaterial { BaseColorTexture = 0, BaseColorTexCoord = 1 });
        model.Images.Add(new HafImage { MimeType = "image/png", Bytes = PngCodec.Encode(1, 1, new byte[] { 100, 120, 255, 255 }, false) });
        model.Textures.Add(new HafTexture { Source = 0 });
        model.Nodes.Add(new HafNode { Name = "Hull", Mesh = 0 });
        var mesh = new HafMesh();
        float[] uv0 = { 0, 0, 1, 0, 0, 1 };
        float[] uv1 = { 0.25f, 0.5f, 0.75f, 0.5f, 0.25f, 0.75f };
        HafPrimitive Triangle(float[] otherSet) => new HafPrimitive
        {
            Material = 0, VertexCount = 3, Positions = new float[] { 0, 0, 0, 1, 0, 0, 0, 1, 0 }, Uv0 = uv0, Uv1 = otherSet
        };
        mesh.Primitives.Add(Triangle(null));
        mesh.Primitives.Add(Triangle(uv1));
        model.Meshes.Add(mesh);
        var scene = new HafScene();
        scene.Nodes.Add(0);
        model.Scenes.Add(scene);
        model.Scene = 0;

        byte[] source = GlbWriter.Write(model);
        var preview = Assert.Single(GlbDisconnectedParts.ExtractAll(source, previewMaterials: true));
        Assert.Equal(new[] { false, true }, preview.PrimitiveHasUv);
        Assert.Equal(new float[6].Concat(uv1), preview.Uvs);
        Assert.Null(Assert.Single(GlbDisconnectedParts.ExtractAll(source)).Uvs);
    }

    [Theory]
    [InlineData(0, true)]
    [InlineData(1, true)]
    [InlineData(2, true)]
    [InlineData(3, true)]
    [InlineData(4, false)]
    [InlineData(5, false)]
    [InlineData(6, false)]
    public void Point_and_line_modes_are_triangle_free_but_triangle_strips_and_fans_are_not(int mode, bool expected)
    {
        var source = BuildGlb(new float[] { 0,0,0, 1,0,0, 0,1,0 }, edit: root => root["meshes"][0]["primitives"][0]["mode"] = mode);
        Assert.Equal(expected, Assert.Single(GlbDisconnectedParts.Analyze(source)).TriangleFree);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void A_mixed_line_and_triangle_mesh_is_not_triangle_free(bool lineFirst)
    {
        var source = BuildGlb(new float[] { 0,0,0, 1,0,0, 0,1,0 }, edit: root =>
        {
            var primitives = (JArray)root["meshes"][0]["primitives"];
            primitives.Add(primitives[0].DeepClone());
            primitives[lineFirst ? 0 : 1]["mode"] = 1;
        });
        var info = Assert.Single(GlbDisconnectedParts.Analyze(source));
        Assert.False(info.TriangleFree);   // the tiny-part cleanup's "lines only" must never take a part that has a triangle
        // 2026-12-19: no longer refused for the line beside its triangle (the Hulk's ropes) - read as its one triangle
        Assert.Null(info.Blocked);
        Assert.Equal(1, info.Triangles);
        Assert.Equal(1, info.LoosePrimitives);
    }

    // ---- LINES BESIDE TRIANGLES (2026-12-19, the Hulk: its two rope parts each carried one LINES primitive of 9 loose
    // edges beside 14,520 and 3,744 triangles, and were refused whole - no preview, no split, no group). Two far
    // triangles, and a point or line primitive on the same mesh, before or after them. What every operation reads and
    // writes must be what it reads and writes for the same file WITHOUT that primitive.
    static readonly float[] TwoFarTriangles = { 0f, 0f, 0f, 1f, 0f, 0f, 0f, 1f, 0f,   10f, 0f, 0f, 11f, 0f, 0f, 10f, 1f, 0f };

    static byte[] WithLoose(int mode, bool looseFirst) => BuildGlb(TwoFarTriangles, edit: root =>
    {
        var primitives = (JArray)root["meshes"][0]["primitives"];
        var loose = (JObject)primitives[0].DeepClone(); loose["mode"] = mode; loose["material"] = 3;
        if (looseFirst) primitives.Insert(0, loose); else primitives.Add(loose);
    });

    // every drawn part: its name, its triangles as world positions in the order stored, and its primitives' materials
    static List<string> Drawn(byte[] glb, bool allowLoose = false)
    {
        JObject root = ReadJson(glb); var nodes = (JArray)root["nodes"]; var meshes = (JArray)root["meshes"];
        var rows = new List<string>();
        foreach (GlbDisconnectedParts.PartGeometry g in GlbDisconnectedParts.ExtractAll(glb))
        {
            var prims = ((JArray)meshes[nodes[g.NodeIndex].Value<int>("mesh")]["primitives"]).OfType<JObject>().ToList();
            if (!allowLoose) Assert.All(prims, p => Assert.True(p["mode"] == null || p.Value<int>("mode") == 4, g.NodeName + " carries a primitive of mode " + p["mode"]));
            rows.Add(g.NodeName + " | " + string.Join(" ", g.Triangles.Select(v => g.Positions[3 * v] + "," + g.Positions[3 * v + 1] + "," + g.Positions[3 * v + 2]))
                     + " | materials " + string.Join(",", prims.Select(p => (string)p["material"])));
        }
        return rows;
    }

    public static IEnumerable<object[]> LooseCases() =>
        from mode in new[] { 0, 1, 2, 3 } from first in new[] { true, false } select new object[] { mode, first };

    [Theory]
    [MemberData(nameof(LooseCases))]
    public void A_part_with_points_or_lines_beside_its_triangles_is_read_as_its_triangles(int mode, bool looseFirst)
    {
        byte[] mixed = WithLoose(mode, looseFirst), plain = BuildGlb(TwoFarTriangles);
        var info = Assert.Single(GlbDisconnectedParts.Analyze(mixed)); var plainInfo = Assert.Single(GlbDisconnectedParts.Analyze(plain));
        Assert.Null(info.Blocked);
        Assert.False(info.TriangleFree);
        Assert.Equal(1, info.LoosePrimitives);
        Assert.Equal(0, plainInfo.LoosePrimitives);
        Assert.Equal((plainInfo.Triangles, plainInfo.Islands, plainInfo.Vertices), (info.Triangles, info.Islands, info.Vertices));
        Assert.Equal((2, 2, 6), (info.Triangles, info.Islands, info.Vertices));
        // the preview: the part is drawn (it was left out), and what is drawn is the two triangles
        var drawn = Assert.Single(GlbDisconnectedParts.ExtractAll(mixed)); var plainDrawn = Assert.Single(GlbDisconnectedParts.ExtractAll(plain));
        Assert.Equal(plainDrawn.Positions, drawn.Positions);
        Assert.Equal(plainDrawn.Triangles, drawn.Triangles);
        Assert.Equal(new[] { 0 }, drawn.PrimitiveStart);
    }

    [Theory]
    [MemberData(nameof(LooseCases))]
    public void Split_tear_cut_and_fuse_write_such_a_part_as_they_write_it_without_the_lines(int mode, bool looseFirst)
    {
        byte[] mixed = WithLoose(mode, looseFirst), plain = BuildGlb(TwoFarTriangles);
        const string said = "1 point/line primitive left out";
        void Same(string what, GlbDisconnectedParts.Result m, GlbDisconnectedParts.Result p, int parts)
        {
            Assert.True(m.Changed && p.Changed, what + ": changed " + m.Changed + " / " + p.Changed + " — " + string.Join(" | ", m.Warnings));
            List<string> got = Drawn(m.Bytes), want = Drawn(p.Bytes);
            Assert.Equal(parts, want.Count);
            Assert.Equal(want, got);
            Assert.True(got.All(r => r.EndsWith("materials 7", StringComparison.Ordinal)), what + ": a part took the line primitive's material - " + string.Join(" || ", got));
            Assert.Contains(m.Details, d => d.Contains(said));
            Assert.DoesNotContain(p.Details, d => d.Contains("left out (not triangles"));
            Assert.Equal((p.SourceTriangles, p.OutputTriangles), (m.SourceTriangles, m.OutputTriangles));
        }
        Same("split", GlbDisconnectedParts.Split(mixed), GlbDisconnectedParts.Split(plain), 2);
        // the node sits at x + 2: the plane x = 7 has one triangle on each side
        Same("cut", GlbDisconnectedParts.CutNodeByPlane(mixed, 0, 0, 7.0), GlbDisconnectedParts.CutNodeByPlane(plain, 0, 0, 7.0), 2);
        Same("fuse", GlbDisconnectedParts.FuseNodes(mixed, new[] { 0 }, 0.0, "Fused", false, false), GlbDisconnectedParts.FuseNodes(plain, new[] { 0 }, 0.0, "Fused", false, false), 1);
        // a tear of a part the mirror does not cut is a split of it: the same two pieces, the same way
        GlbDisconnectedParts.Result tornMixed = GlbDisconnectedParts.Tear(mixed, new HashSet<int> { 0 }, 0.0), tornPlain = GlbDisconnectedParts.Tear(plain, new HashSet<int> { 0 }, 0.0);
        Assert.Equal(Drawn(tornPlain.Bytes ?? plain), Drawn(tornMixed.Bytes ?? mixed));
        Assert.Equal(tornPlain.Changed, tornMixed.Changed);
    }

    [Fact]
    public void A_part_nobody_rebuilds_keeps_its_lines()
    {
        // two nodes; only the second is split: the first one's mesh, its line primitive included, is written as it was
        byte[] mixed = BuildGlb(TwoFarTriangles, edit: root =>
        {
            var primitives = (JArray)root["meshes"][0]["primitives"];
            var loose = (JObject)primitives[0].DeepClone(); loose["mode"] = 1; primitives.Add(loose);
            ((JArray)root["meshes"]).Add(new JObject { ["name"] = "OtherMesh", ["primitives"] = new JArray(primitives[0].DeepClone()) });
            ((JObject)root["nodes"][1])["mesh"] = 1;
        });
        GlbDisconnectedParts.Result result = GlbDisconnectedParts.Split(mixed, new HashSet<int> { 1 }, 0.0);
        Assert.True(result.Changed);
        JObject root2 = ReadJson(result.Bytes);
        var kept = (JArray)root2["meshes"][root2["nodes"][0].Value<int>("mesh")]["primitives"];
        Assert.Equal(new int?[] { null, 1 }, kept.Select(p => (int?)p["mode"]).ToArray());
        Assert.DoesNotContain(result.Details, d => d.Contains("left out (not triangles"));
        Assert.Equal(1, GlbDisconnectedParts.Analyze(result.Bytes).Single(p => p.NodeName == "Hull").LoosePrimitives);
    }

    [Theory]
    [InlineData(1, 1)]   // lines alone: nothing to split
    [InlineData(1, 5)]   // a line beside a strip: no TRIANGLES primitive to read
    [InlineData(4, 5)]   // a strip beside triangles: it would have to be rewritten as triangles first
    [InlineData(4, 6)]
    [InlineData(1, 7)]   // a mode glTF does not define
    public void What_is_still_refused_whole(int firstMode, int secondMode)
    {
        byte[] source = BuildGlb(TwoFarTriangles, edit: root =>
        {
            var primitives = (JArray)root["meshes"][0]["primitives"];
            primitives.Add(primitives[0].DeepClone());
            primitives[0]["mode"] = firstMode; primitives[1]["mode"] = secondMode;
        });
        var info = Assert.Single(GlbDisconnectedParts.Analyze(source));
        Assert.Equal("Only TRIANGLES primitives can be split safely.", info.Blocked);
        Assert.Equal(0, info.LoosePrimitives);   // nothing is passed over: the part is refused
        Assert.Empty(GlbDisconnectedParts.ExtractAll(source));
        Assert.False(GlbDisconnectedParts.Split(source).Changed);
    }

    // ---- review of PR #394 ----

    static byte[] WithModes(params object[] modes) => BuildGlb(TwoFarTriangles, edit: root =>
    {
        var primitives = (JArray)root["meshes"][0]["primitives"];
        while (primitives.Count < modes.Length) primitives.Add(primitives[0].DeepClone());
        for (int i = 0; i < modes.Length; i++)
        {
            if (modes[i] is string text && text == "no object") primitives[i] = 7;                      // a token that is no primitive at all
            else if (modes[i] is string huge && huge.StartsWith("9")) primitives[i]["mode"] = JToken.Parse(huge);
            else if (modes[i] == null) ((JObject)primitives[i]).Remove("mode");
            else if (modes[i] is JToken token) primitives[i]["mode"] = token;
            else primitives[i]["mode"] = JToken.FromObject(modes[i]);
        }
    });

    // ONLY a mesh whose every primitive is triangles or points/lines is read as its triangles. With anything else in it
    // nothing is passed over, and the part is refused at its first primitive that is not triangles - so a strip behind a
    // line and a triangle is never dropped in silence (planted: `if (loose > 0) continue;` passed the whole suite before
    // these rows), and the walk never goes past a line into a token it cannot read.
    public static IEnumerable<object[]> MixedWithSomethingElse() => new[]
    {
        new object[] { new object[] { 1, 4, 5 } }, new object[] { new object[] { 4, 1, 5 } }, new object[] { new object[] { 5, 1, 4 } },
        new object[] { new object[] { 1, 4, 6 } }, new object[] { new object[] { 0, 4, 7 } }, new object[] { new object[] { 1, null, 5 } },
        new object[] { new object[] { 1, 4, "abc" } },            // text behind a line: threw FormatException out of the probe
        new object[] { new object[] { 1, 4, 4.0 } },              // a mode written as a float is not passed for triangles
        new object[] { new object[] { 1, 4, "no object" } },
        new object[] { new object[] { 1, 4, "99999999999999999999999" } },   // threw OverflowException out of the probe
        new object[] { new object[] { 5, "99999999999999999999999" } },      // no line in the file at all: the same throw
        new object[] { new object[] { "99999999999999999999999", 1, 4 } },
        new object[] { new object[] { "abc", 1, 4 } },
        new object[] { new object[] { "4" } },
        new object[] { new object[] { 4.1 } },
        new object[] { new object[] { JValue.CreateNull(), 4 } },
    };

    [Theory]
    [MemberData(nameof(MixedWithSomethingElse))]
    public void An_unsupported_mode_is_refused_whole_without_a_throw(object[] modes)
    {
        byte[] source = WithModes(modes);
        var info = Assert.Single(GlbDisconnectedParts.Analyze(source));   // the probe lists the row; it does not fail
        Assert.Equal("Only TRIANGLES primitives can be split safely.", info.Blocked);
        Assert.Equal(0, info.LoosePrimitives);
        Assert.False(info.TriangleFree);
        Assert.Empty(GlbDisconnectedParts.ExtractAll(source));
        GlbDisconnectedParts.Result split = GlbDisconnectedParts.Split(source);
        Assert.False(split.Changed);
        Assert.Contains(split.Warnings, w => w.Contains("Only TRIANGLES"));
        Assert.Contains("Only TRIANGLES", Assert.Throws<InvalidDataException>(() => GlbDisconnectedParts.CutNodeByPlane(source, 0, 0, 7.0)).Message);
        Assert.Contains("Only TRIANGLES", Assert.Throws<InvalidDataException>(() => GlbDisconnectedParts.FuseNodes(source, new[] { 0 }, 0.0, "Fused", false, false)).Message);
    }

    [Fact]
    public void A_part_refused_for_another_reason_passes_nothing_over()
    {
        // lines beside a triangles primitive that has no POSITION: refused for that, and the row counts no line as passed over
        byte[] source = BuildGlb(TwoFarTriangles, edit: root =>
        {
            var primitives = (JArray)root["meshes"][0]["primitives"];
            var lines = (JObject)primitives[0].DeepClone(); lines["mode"] = 1; primitives.Insert(0, lines);
            ((JObject)primitives[1]["attributes"]).Remove("POSITION");
        });
        var info = Assert.Single(GlbDisconnectedParts.Analyze(source));
        Assert.Equal("Primitive has no POSITION attribute.", info.Blocked);
        Assert.Equal(0, info.LoosePrimitives);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    public void A_mixed_mesh_with_a_draco_primitive_is_still_refused(int compressed)
    {
        byte[] source = BuildGlb(TwoFarTriangles, edit: root =>
        {
            var primitives = (JArray)root["meshes"][0]["primitives"];
            primitives.Add(primitives[0].DeepClone());
            primitives[0]["mode"] = 1;
            primitives[compressed]["extensions"] = new JObject { ["KHR_draco_mesh_compression"] = new JObject() };
        });
        var info = Assert.Single(GlbDisconnectedParts.Analyze(source));
        Assert.Equal("Draco-compressed primitives are not supported.", info.Blocked);
        Assert.Equal(0, info.LoosePrimitives);
        Assert.Empty(GlbDisconnectedParts.ExtractAll(source));
    }

    [Fact]
    public void The_row_bounds_exclude_points_that_share_the_triangles_position_accessor()
    {
        float[] positions = TwoFarTriangles.Concat(new[] { 500f, 0f, 0f }).ToArray();
        byte[] source = BuildGlb(positions, edit: root =>
        {
            var accessors = (JArray)root["accessors"];
            accessors[0]["min"] = new JArray(0, 0, 0);
            accessors[0]["max"] = new JArray(500, 1, 0);
            accessors[1]["count"] = 6;
            accessors.Add(new JObject { ["bufferView"] = 1, ["byteOffset"] = 12, ["componentType"] = 5123, ["count"] = 1, ["type"] = "SCALAR" });
            ((JArray)root["meshes"][0]["primitives"]).Add(
                new JObject { ["attributes"] = new JObject { ["POSITION"] = 0 }, ["indices"] = 2, ["mode"] = 0 });
        });
        var info = Assert.Single(GlbDisconnectedParts.Analyze(source));
        var preview = Assert.Single(GlbDisconnectedParts.ExtractAll(source));
        Assert.Null(info.Blocked);
        Assert.Equal(6, info.Vertices);
        Assert.Equal(preview.Min, info.Min);
        Assert.Equal(preview.Max, info.Max);
    }

    // The loose primitives as a converter may write them: LINES first, non-indexed, on a POSITION accessor of their own
    // that claims a box far from the part; then triangles; then POINTS with indices of their own and a second LINES
    // primitive; then triangles on another accessor with another material. `loose: false` is the same file without them.
    static byte[] Rich(bool loose) => BuildGlb(TwoFarTriangles, edit: root =>
    {
        var accessors = (JArray)root["accessors"]; var primitives = (JArray)root["meshes"][0]["primitives"];
        accessors[0]["min"] = new JArray(0, 0, 0); accessors[0]["max"] = new JArray(11, 1, 0);
        accessors.Add(new JObject { ["bufferView"] = 0, ["byteOffset"] = 12, ["componentType"] = 5126, ["count"] = 4, ["type"] = "VEC3", ["min"] = new JArray(500, 0, 0), ["max"] = new JArray(600, 1, 0) });   // 2: the lines' own positions
        accessors.Add(new JObject { ["bufferView"] = 1, ["byteOffset"] = 2, ["componentType"] = 5123, ["count"] = 3, ["type"] = "SCALAR" });                                                            // 3: the points' own indices
        accessors.Add(new JObject { ["bufferView"] = 0, ["componentType"] = 5126, ["count"] = 6, ["type"] = "VEC3", ["min"] = new JArray(0, 0, 0), ["max"] = new JArray(11, 1, 0) });                    // 4: the second triangles' positions
        accessors.Add(new JObject { ["bufferView"] = 1, ["byteOffset"] = 6, ["componentType"] = 5123, ["count"] = 3, ["type"] = "SCALAR" });                                                            // 5: ... and its indices: the far triangle
        accessors[1]["count"] = 3;                                                                                                                                                                  // the first triangles primitive: the near triangle
        var second = new JObject { ["attributes"] = new JObject { ["POSITION"] = 4 }, ["indices"] = 5, ["material"] = 5 };
        if (!loose) { primitives.Add(second); return; }
        primitives.Insert(0, new JObject { ["attributes"] = new JObject { ["POSITION"] = 2 }, ["mode"] = 1, ["material"] = 3 });
        primitives.Add(new JObject { ["attributes"] = new JObject { ["POSITION"] = 0 }, ["indices"] = 3, ["mode"] = 0, ["material"] = 3 });
        primitives.Add(new JObject { ["attributes"] = new JObject { ["POSITION"] = 0 }, ["indices"] = 1, ["mode"] = 3, ["material"] = 3 });
        primitives.Add(second);
    });

    [Fact]
    public void Lines_on_accessors_of_their_own_between_two_triangle_primitives_change_nothing_but_the_count()
    {
        byte[] mixed = Rich(true), plain = Rich(false);
        var info = Assert.Single(GlbDisconnectedParts.Analyze(mixed)); var plainInfo = Assert.Single(GlbDisconnectedParts.Analyze(plain));
        Assert.Null(info.Blocked);
        Assert.Equal(3, info.LoosePrimitives);
        Assert.Equal((2, 2), (plainInfo.Triangles, plainInfo.Islands));
        Assert.Equal((plainInfo.Triangles, plainInfo.Islands, plainInfo.Vertices), (info.Triangles, info.Islands, info.Vertices));
        // the row's size is the size of what is drawn: the lines' accessor claims x 500..600
        Assert.Equal(new[] { 13.0, 4.0, 4.0 }, plainInfo.Max);   // the node sits at (2, 3, 4)
        Assert.Equal(plainInfo.Min, info.Min); Assert.Equal(plainInfo.Max, info.Max);
        Assert.Equal(new[] { "Hull | 2,3,4 3,3,4 2,4,4 12,3,4 13,3,4 12,4,4 | materials 3,7,3,3,5" }, Drawn(mixed, allowLoose: true));
        void Same(string what, GlbDisconnectedParts.Result m, GlbDisconnectedParts.Result p, int parts, string materials)
        {
            Assert.True(m.Changed && p.Changed, what);
            List<string> got = Drawn(m.Bytes), want = Drawn(p.Bytes);
            Assert.Equal(parts, want.Count);
            Assert.Equal(want, got);
            Assert.Equal(materials, string.Join(" ", got.Select(r => r.Substring(r.LastIndexOf(' ') + 1))));
            Assert.Contains(m.Details, d => d.Contains("3 point/line primitives left out (not triangles: nothing draws them)"));
        }
        Same("split", GlbDisconnectedParts.Split(mixed), GlbDisconnectedParts.Split(plain), 2, "7 5");
        Same("cut", GlbDisconnectedParts.CutNodeByPlane(mixed, 0, 0, 7.0), GlbDisconnectedParts.CutNodeByPlane(plain, 0, 0, 7.0), 2, "5 7");
        Same("fuse", GlbDisconnectedParts.FuseNodes(mixed, new[] { 0 }, 0.0, "Fused", false, false), GlbDisconnectedParts.FuseNodes(plain, new[] { 0 }, 0.0, "Fused", false, false), 1, "5,7");   // ApplyPlan writes the fused primitives by material index
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void The_report_says_what_was_left_out_where_the_window_shows_it_and_by_the_parts_name(bool looseFirst)
    {
        byte[] mixed = WithLoose(1, looseFirst);
        // a cut: the window's status shows the FIRST detail line only
        Assert.EndsWith("; 1 point/line primitive left out (not triangles: nothing draws it)", GlbDisconnectedParts.CutNodeByPlane(mixed, 0, 0, 7.0).Details[0]);
        Assert.DoesNotContain("left out (not", GlbDisconnectedParts.CutNodeByPlane(BuildGlb(TwoFarTriangles), 0, 0, 7.0).Details[0]);
        // a split: by the part (the row "Hull"), not its mesh ("HullMesh")
        Assert.Contains("Hull: 1 point/line primitive left out (not triangles: nothing draws it)", GlbDisconnectedParts.Split(mixed).Details);
    }

    [Fact]
    public void Splits_disconnected_triangles_into_child_nodes_and_preserves_materials()
    {
        byte[] source = BuildGlb(new[] {
            0f, 0f, 0f,  1f, 0f, 0f,  0f, 1f, 0f,
            10f, 0f, 0f, 11f, 0f, 0f, 10f, 1f, 0f
        });

        GlbDisconnectedParts.Result result = GlbDisconnectedParts.Split(source);

        Assert.True(result.Changed);
        Assert.Equal(1, result.MeshesSplit);
        Assert.Equal(1, result.NodesSplit);
        Assert.Equal(2, result.ChildPartsCreated);
        Assert.Equal(2, result.SourceTriangles);
        Assert.Equal(2, result.OutputTriangles);

        JObject root = ReadJson(result.Bytes);
        var nodes = (JArray)root["nodes"];
        var parent = (JObject)nodes[0];
        Assert.Null(parent["mesh"]);
        Assert.Equal(new[] { 1, 2, 3 }, ((JArray)parent["children"]).Values<int>().ToArray());
        Assert.Equal("Hull_Part_001", (string)nodes[2]["name"]);
        Assert.Equal("Hull_Part_002", (string)nodes[3]["name"]);

        var meshes = (JArray)root["meshes"];
        var accessors = (JArray)root["accessors"];
        int splitTriangleCount = 0;
        foreach (JObject child in nodes.Skip(2).OfType<JObject>())
        {
            JObject mesh = (JObject)meshes[child.Value<int>("mesh")];
            JObject primitive = (JObject)((JArray)mesh["primitives"])[0];
            Assert.Equal(7, primitive.Value<int>("material"));
            splitTriangleCount += accessors[primitive.Value<int>("indices")].Value<int>("count") / 3;
        }
        Assert.Equal(2, splitTriangleCount);
    }

    [Fact]
    public void Keeps_an_attached_surface_whose_seam_vertices_are_duplicated()
    {
        // Two triangles form one square, but the shared edge uses duplicate indices as happens at UV/normal seams.
        byte[] source = BuildGlb(new[] {
            0f, 0f, 0f,  1f, 0f, 0f,  0f, 1f, 0f,
            1f, 0f, 0f,  1f, 1f, 0f,  0f, 1f, 0f
        });

        GlbDisconnectedParts.Result result = GlbDisconnectedParts.Split(source);

        Assert.False(result.Changed);
        Assert.Equal(0, result.NodesSplit);
        Assert.Equal(0, result.ChildPartsCreated);
    }

    [Fact]
    public void Retargets_morph_weight_animation_to_every_split_child()
    {
        byte[] source = BuildGlb(new[] {
            0f, 0f, 0f,  1f, 0f, 0f,  0f, 1f, 0f,
            10f, 0f, 0f, 11f, 0f, 0f, 10f, 1f, 0f
        }, true);

        JObject root = ReadJson(GlbDisconnectedParts.Split(source).Bytes);
        var channels = (JArray)root["animations"][0]["channels"];

        Assert.Equal(new[] { 2, 3 }, channels.Select(c => c["target"].Value<int>("node")).ToArray());
        Assert.All(channels, c => Assert.Equal("weights", (string)c["target"]["path"]));
        Assert.All(channels, c => Assert.Equal(0, c.Value<int>("sampler")));
    }

    [Fact]
    public void Selective_split_only_touches_named_nodes_and_analyze_reports_islands()
    {
        byte[] source = BuildGlb(new[] {
            0f, 0f, 0f,  1f, 0f, 0f,  0f, 1f, 0f,
            10f, 0f, 0f, 11f, 0f, 0f, 10f, 1f, 0f
        });

        // Analyze: read-only picker data — one row for the Hull node, two islands, two triangles.
        var infos = GlbDisconnectedParts.Analyze(source);
        var hull = Assert.Single(infos, i => i.NodeName == "Hull");
        Assert.Equal(2, hull.Islands);
        Assert.Equal(2, hull.Triangles);
        Assert.Null(hull.Blocked);

        // A filter that names no present node splits nothing — the unchecked part stays whole.
        var none = GlbDisconnectedParts.Split(source, new HashSet<string> { "SomethingElse" });
        Assert.False(none.Changed);
        Assert.Equal(0, none.ChildPartsCreated);

        // Naming the node reproduces the full split exactly.
        var chosen = GlbDisconnectedParts.Split(source, new HashSet<string> { "Hull" });
        Assert.True(chosen.Changed);
        Assert.Equal(2, chosen.ChildPartsCreated);
        Assert.Equal(2, chosen.SourceTriangles);
        Assert.Equal(2, chosen.OutputTriangles);
    }

    [Fact]
    public void Distance_merge_fuses_near_islands_and_keeps_far_junk_separate()
    {
        // Three disconnected triangles: two 0.5 apart (a segmented rope), one 50 away (floating junk).
        byte[] source = BuildGlb(new[] {
            0f, 0f, 0f,    1f, 0f, 0f,    0f, 1f, 0f,
            1.5f, 0f, 0f,  2.5f, 0f, 0f,  1.5f, 1f, 0f,
            50f, 0f, 0f,   51f, 0f, 0f,   50f, 1f, 0f
        });

        // Pure topology: three islands.
        Assert.Equal(3, GlbDisconnectedParts.Analyze(source).Single(i => i.NodeName == "Hull").Islands);

        // 5% of the ~51-unit diagonal ≈ 2.5 merge reach: the rope halves fuse, the junk stays its own part.
        Assert.Equal(2, GlbDisconnectedParts.Analyze(source, 0.05).Single(i => i.NodeName == "Hull").Islands);
        var result = GlbDisconnectedParts.Split(source, new HashSet<string> { "Hull" }, 0.05);
        Assert.Equal(2, result.ChildPartsCreated);
        Assert.Equal(3, result.SourceTriangles);
        Assert.Equal(3, result.OutputTriangles);
    }

    [Fact]
    public void Direction_gate_keeps_parallel_dashed_lines_as_separate_parts()
    {
        // Two parallel dashed lines 0.3 apart: thin slivers along X, two dashes per line (in-line gap 0.5).
        // Distance alone would chain all four into one blob (0.3 < the 5% reach); the direction gate lets a dash
        // reach only ALONG its own axis, so each line chains to itself and the result is exactly two parts.
        byte[] source = BuildGlb(new[] {
            0f, 0f, 0f,     1f, 0f, 0f,     0f, 0.02f, 0f,
            1.5f, 0f, 0f,   2.5f, 0f, 0f,   1.5f, 0.02f, 0f,
            0f, 0.3f, 0f,   1f, 0.3f, 0f,   0f, 0.32f, 0f,
            1.5f, 0.3f, 0f, 2.5f, 0.3f, 0f, 1.5f, 0.32f, 0f
        });

        Assert.Equal(4, GlbDisconnectedParts.Analyze(source).Single(i => i.NodeName == "Hull").Islands);
        Assert.Equal(2, GlbDisconnectedParts.Analyze(source, 0.25).Single(i => i.NodeName == "Hull").Islands);
        var result = GlbDisconnectedParts.Split(source, new HashSet<string> { "Hull" }, 0.25);
        Assert.Equal(2, result.ChildPartsCreated);
        Assert.Equal(4, result.SourceTriangles);
        Assert.Equal(4, result.OutputTriangles);
    }

    // the rope (two triangles 0.5 apart) and the far junk of the distance-merge test: at 5 % two pieces, at 0 % three
    static readonly float[] RopeAndJunk = {
        0f, 0f, 0f,    1f, 0f, 0f,    0f, 1f, 0f,
        1.5f, 0f, 0f,  2.5f, 0f, 0f,  1.5f, 1f, 0f,
        50f, 0f, 0f,   51f, 0f, 0f,   50f, 1f, 0f
    };
    const double RopeX = 2, HalfX = 3.5, JunkX = 52;   // where each piece starts along X in WORLD space: the fixture node sits at (2, 3, 4)
    // (node index, name, where it starts along X) of every mesh-carrying node
    static List<(int node, string name, double minX)> Pieces(byte[] glb) =>
        GlbDisconnectedParts.ExtractAll(glb).Select(g => (g.NodeIndex, g.NodeName, g.Min[0])).ToList();

    [Fact]
    public void Carry_by_geometry_follows_the_triangles_when_a_lower_merge_renumbers_the_pieces()
    {
        // user 2026-11-26: split at 1 %, grouped the pieces in the Fuser, split again lower - and the kept groups
        // landed on "parts that just had the same name"
        byte[] source = BuildGlb(RopeAndJunk);
        byte[] coarse = GlbDisconnectedParts.Split(source, new HashSet<string> { "Hull" }, 0.05).Bytes;
        byte[] fine = GlbDisconnectedParts.Split(source, new HashSet<string> { "Hull" }, 0).Bytes;
        var old = Pieces(coarse); var now = Pieces(fine);
        Assert.Equal(2, old.Count); Assert.Equal(3, now.Count);
        var oldRope = old.Single(p => p.minX == RopeX); var oldJunk = old.Single(p => p.minX == JunkX);
        var values = new Dictionary<int, string> { [oldRope.node] = "A", [oldJunk.node] = "B" };

        // THE PREMISE: the junk's old name now belongs to half of the rope, so a carry by name puts B on the rope
        var sameName = now.Single(p => p.name == oldJunk.name);
        Assert.Equal(HalfX, sameName.minX);

        var carry = GlbDisconnectedParts.Carry(GlbDisconnectedParts.TraceOrigins(coarse, fine), values);
        Assert.Empty(carry.Conflicts);
        Assert.Equal(0, carry.Orphans);
        Assert.False(carry.FoundNothing);
        Assert.Equal(3, carry.Values.Count);
        Assert.Equal("A", carry.Values[now.Single(p => p.minX == RopeX).node]);     // both halves of the rope stay in the rope's group
        Assert.Equal("A", carry.Values[sameName.node]);
        Assert.Equal("B", carry.Values[now.Single(p => p.minX == JunkX).node]);    // and the junk's letter follows the junk
    }

    [Fact]
    public void Carry_by_geometry_leaves_a_piece_unmarked_when_it_joins_pieces_marked_differently()
    {
        byte[] source = BuildGlb(RopeAndJunk);
        byte[] fine = GlbDisconnectedParts.Split(source, new HashSet<string> { "Hull" }, 0).Bytes;
        byte[] coarse = GlbDisconnectedParts.Split(source, new HashSet<string> { "Hull" }, 0.05).Bytes;
        var old = Pieces(fine); var now = Pieces(coarse);
        int half1 = old.Single(p => p.minX == RopeX).node, half2 = old.Single(p => p.minX == HalfX).node, junk = old.Single(p => p.minX == JunkX).node;
        var rope = now.Single(p => p.minX == RopeX); int newJunk = now.Single(p => p.minX == JunkX).node;
        var trace = GlbDisconnectedParts.TraceOrigins(fine, coarse);

        // one half grouped, the other not: the joined rope is nobody's choice
        var carry = GlbDisconnectedParts.Carry(trace, new Dictionary<int, string> { [half1] = "A", [junk] = "B" });
        Assert.False(carry.Values.ContainsKey(rope.node));
        Assert.Equal("B", carry.Values[newJunk]);
        Assert.Single(carry.Conflicts);
        Assert.Equal(new[] { rope.node }, carry.ConflictNodes.ToArray());
        Assert.Contains("'" + rope.name + "' matches geometry from pieces that were unmarked and 'A'", carry.Conflicts[0]);
        Assert.Contains("not carried over", carry.Conflicts[0]);   // never "left unmarked": the source's hand-down may still mark it

        // two different groups: the same
        carry = GlbDisconnectedParts.Carry(trace, new Dictionary<int, string> { [half1] = "A", [half2] = "C" });
        Assert.Empty(carry.Values);
        Assert.Single(carry.Conflicts);
        Assert.False(carry.FoundNothing);   // a conflict is an answer, not "nothing found"

        // both halves in one group: the joined rope keeps it, and nothing is reported
        carry = GlbDisconnectedParts.Carry(trace, new Dictionary<int, string> { [half1] = "A", [half2] = "A" });
        Assert.Equal("A", carry.Values[rope.node]);
        Assert.False(carry.Values.ContainsKey(newJunk));
        Assert.Empty(carry.Conflicts);
    }

    [Fact]
    public void Carry_by_geometry_gives_nothing_to_geometry_the_old_output_did_not_have()
    {
        byte[] other = BuildGlb(new[] { 7f, 0f, 0f, 8f, 0f, 0f, 7f, 1f, 0f });
        byte[] now = BuildGlb(RopeAndJunk);
        int oldNode = Pieces(other).Single().node;
        var carry = GlbDisconnectedParts.Carry(GlbDisconnectedParts.TraceOrigins(other, now), new Dictionary<int, string> { [oldNode] = "A" });
        Assert.Empty(carry.Values);
        Assert.Empty(carry.Conflicts);
        Assert.Equal(1, carry.Orphans);
        Assert.True(carry.FoundNothing);   // the window then asks by name instead of dropping the saved work

        // the same file against itself: every part keeps exactly its own value, reversed winding is another triangle
        byte[] flipped = BuildGlb(new[] { 7f, 0f, 0f, 7f, 1f, 0f, 8f, 0f, 0f });
        Assert.Equal("A", GlbDisconnectedParts.Carry(GlbDisconnectedParts.TraceOrigins(other, other), new Dictionary<int, string> { [oldNode] = "A" }).Values[oldNode]);
        Assert.Empty(GlbDisconnectedParts.Carry(GlbDisconnectedParts.TraceOrigins(other, flipped), new Dictionary<int, string> { [oldNode] = "A" }).Values);
    }

    [Fact]
    public void Carry_by_geometry_moved_model_finds_nothing_and_says_so()
    {
        // review of PR #324, R2: the same model re-exported 1 mm off matches no triangle to the bit. That must read as
        // FoundNothing (the window falls back to the by-name question), never as "carried 0, nothing to say"
        byte[] a = BuildGlb(RopeAndJunk);
        byte[] b = BuildGlb(RopeAndJunk, edit: root => root["nodes"][0]["translation"] = new JArray(2.001, 3, 4));
        var oldAll = Pieces(a).ToDictionary(p => p.node, p => "A");
        var carry = GlbDisconnectedParts.Carry(GlbDisconnectedParts.TraceOrigins(a, b), oldAll);
        Assert.Empty(carry.Values);
        Assert.True(carry.FoundNothing);
        Assert.Equal(oldAll.Count, carry.Orphans);
    }

    [Fact]
    public void Carry_requires_agreement_from_every_old_piece_that_holds_a_shared_triangle()
    {
        float[] two = {
            0f, 0f, 0f, 1f, 0f, 0f, 0f, 1f, 0f,
            1f, 0f, 0f, 1f, 1f, 0f, 0f, 1f, 0f
        };
        byte[] old = BuildGlb(two, edit: root =>
        {
            // The child shares the Hull's second triangle and inherits its transform.
            var accessors = (JArray)root["accessors"];
            var sharedIndices = (JObject)accessors[1].DeepClone();
            sharedIndices["byteOffset"] = 6;
            sharedIndices["count"] = 3;
            accessors.Add(sharedIndices);
            var meshes = (JArray)root["meshes"];
            var sharedMesh = meshes[0].DeepClone();
            sharedMesh["primitives"][0]["indices"] = 2;
            meshes.Add(sharedMesh);
            root["nodes"][1]["mesh"] = 1;
        });
        byte[] regenerated = BuildGlb(two, nodeName: "Regenerated");
        var trace = GlbDisconnectedParts.TraceOrigins(old, regenerated);
        var marks = new Dictionary<int, string> { [0] = "X" };

        var carry = GlbDisconnectedParts.Carry(trace, marks);
        Assert.Empty(carry.Values);
        Assert.Contains(0, carry.ConflictNodes);
        Assert.Contains("unmarked", Assert.Single(carry.Conflicts));
        Assert.False(carry.FoundNothing);

        marks[1] = "X";
        carry = GlbDisconnectedParts.Carry(trace, marks);
        Assert.Equal("X", carry.Values[0]);
        Assert.Empty(carry.Conflicts);
        Assert.Equal(0, carry.Orphans);

        // Byte-identical outputs establish identity directly, including for overlapping pieces.
        marks.Remove(1);
        carry = GlbDisconnectedParts.Carry(GlbDisconnectedParts.TraceOrigins(old, old.ToArray()), marks);
        Assert.Equal("X", carry.Values[0]);
        Assert.False(carry.Values.ContainsKey(1));
        Assert.Empty(carry.Conflicts);
    }

    [Fact]
    public void Carry_hands_on_by_index_and_name_what_the_trace_cannot_read()
    {
        // review of PR #324, R1: a node holding lines (rigging) is left out of ExtractAll, so it was in neither map and
        // lost its Delete mark and its letter in silence. Node 1 here is a lines-only "Rigging" beside the Hull.
        byte[] source = BuildGlb(RopeAndJunk, edit: root =>
        {
            var nodes = (JArray)root["nodes"]; var meshes = (JArray)root["meshes"];
            meshes.Add(new JObject { ["name"] = "RigMesh", ["primitives"] = new JArray(new JObject { ["attributes"] = new JObject { ["POSITION"] = 0 }, ["indices"] = 1, ["mode"] = 1 }) });
            nodes[1]["mesh"] = 1; nodes[1]["name"] = "Rigging";
        });
        Assert.DoesNotContain(GlbDisconnectedParts.ExtractAll(source), g => g.NodeName == "Rigging");   // the premise: the trace cannot read it
        byte[] fine = GlbDisconnectedParts.Split(source, new HashSet<string> { "Hull" }, 0).Bytes;
        byte[] coarse = GlbDisconnectedParts.Split(source, new HashSet<string> { "Hull" }, 0.05).Bytes;
        var oldNames = GlbDisconnectedParts.NodeNames(fine).ToDictionary(kv => kv.Key, kv => kv.Value);
        var newNames = GlbDisconnectedParts.NodeNames(coarse).ToDictionary(kv => kv.Key, kv => kv.Value);
        Assert.Equal("Rigging", oldNames[1]); Assert.Equal("Rigging", newNames[1]);
        var trace = GlbDisconnectedParts.TraceOrigins(fine, coarse);

        var carry = GlbDisconnectedParts.Carry(trace, new Dictionary<int, string> { [1] = "X" }, oldNames, newNames);
        Assert.Equal("X", carry.Values[1]);
        Assert.Equal(1, carry.ByName);
        Assert.Equal(0, carry.Orphans);

        // a different name at that index is not the same node: counted, not guessed
        newNames[1] = "SomethingElse";
        carry = GlbDisconnectedParts.Carry(trace, new Dictionary<int, string> { [1] = "X" }, oldNames, newNames);
        Assert.Empty(carry.Values);
        Assert.Equal(1, carry.Orphans);
    }

    [Fact]
    public void Carry_reports_new_geometry_beside_a_marked_piece_as_such()
    {
        // review of PR #324, R3: a piece that only GAINED triangles joined nothing, and must not be described as joining
        byte[] a = BuildGlb(new[] { 0f, 0f, 0f, 1f, 0f, 0f, 0f, 1f, 0f });
        byte[] b = BuildGlb(new[] { 0f, 0f, 0f, 1f, 0f, 0f, 0f, 1f, 0f,   1f, 0f, 0f, 1f, 1f, 0f, 0f, 1f, 0f });
        int n = Pieces(a).Single().node;
        var carry = GlbDisconnectedParts.Carry(GlbDisconnectedParts.TraceOrigins(a, b), new Dictionary<int, string> { [n] = "A" });
        Assert.Empty(carry.Values);
        Assert.Single(carry.Conflicts);
        Assert.Contains("was 'A' in the previous output and now also holds geometry that output did not have", carry.Conflicts[0]);
        Assert.DoesNotContain("matches geometry from pieces", carry.Conflicts[0]);
    }

    [Fact]
    public void Only_delete_marks_travel_by_geometry_so_an_unchecked_split_stays_unchecked()
    {
        // review of PR #324, R4: Hull split in the OLD run (its pieces carry the source's S), Deck only in the new one.
        // Carried by geometry, the S came back on the whole Hull and the next Probe re-checked it for Split.
        float[] two = { 0f, 0f, 0f, 1f, 0f, 0f, 0f, 1f, 0f, 20f, 0f, 0f, 21f, 0f, 0f, 20f, 1f, 0f };
        byte[] source = BuildGlb(two, edit: root =>
        {
            var nodes = (JArray)root["nodes"]; var meshes = (JArray)root["meshes"];
            meshes.Add(new JObject { ["name"] = "DeckMesh", ["primitives"] = new JArray(new JObject { ["attributes"] = new JObject { ["POSITION"] = 0 }, ["indices"] = 1 }) });
            nodes[1]["mesh"] = 1; nodes[1]["name"] = "Deck"; nodes[1]["translation"] = new JArray(0, 10, 0);   // a second two-island part, elsewhere
        });
        byte[] oldOut = GlbDisconnectedParts.Split(source, new HashSet<int> { 0 }, 0).Bytes;
        byte[] newOut = GlbDisconnectedParts.Split(source, new HashSet<int> { 1 }, 0).Bytes;
        var oldPieces = GlbDisconnectedParts.Analyze(oldOut).Where(p => p.NodeIndex >= 2).Select(p => p.NodeIndex).ToList();
        Assert.Equal(2, oldPieces.Count);
        var marks = oldPieces.ToDictionary(i => i, i => "S");
        marks[1] = "X";   // and a Delete mark on Deck
        var trace = GlbDisconnectedParts.TraceOrigins(oldOut, newOut);

        Assert.Equal("S", GlbDisconnectedParts.Carry(trace, marks).Values[0]);   // THE DEFECT, unfiltered: Hull marked Split again
        var carried = GlbDisconnectedParts.Carry(trace, WorkshopRules.OnlyDeleteMarks(marks)).Values;
        Assert.False(carried.ContainsKey(0));
        Assert.All(carried.Values, v => Assert.Equal("X", v));
        Assert.NotEmpty(carried);   // Deck's Delete mark reached Deck's new pieces
    }

    [Fact]
    public void Direction_gate_keeps_parallel_DIAGONAL_dashed_lines_as_separate_parts()
    {
        // Review finding 7 regression: the fixture above rotated 45° about Z. Rotation preserves every
        // distance, so the correct result is unchanged (4 raw islands, 2 lines after the merge) — but the old
        // axis-aligned bbox aspect saw each diagonal dash with two EQUAL extents (0.72 x 0.72), classified it
        // blobby, skipped the direction gate, and fused all four dashes into ONE part. Elongation judged in
        // the island's own frame (PCA aspect) must keep the two diagonal lines apart.
        byte[] source = BuildGlb(new[] {
            0f, 0f, 0f,             0.70711f, 0.70711f, 0f,   -0.01414f, 0.01414f, 0f,
            1.06066f, 1.06066f, 0f, 1.76777f, 1.76777f, 0f,    1.04652f, 1.07480f, 0f,
            -0.21213f, 0.21213f, 0f, 0.49497f, 0.91924f, 0f,  -0.22627f, 0.22627f, 0f,
            0.84853f, 1.27279f, 0f,  1.55563f, 1.97990f, 0f,   0.83439f, 1.28693f, 0f
        });

        Assert.Equal(4, GlbDisconnectedParts.Analyze(source).Single(i => i.NodeName == "Hull").Islands);
        Assert.Equal(2, GlbDisconnectedParts.Analyze(source, 0.25).Single(i => i.NodeName == "Hull").Islands);
    }

    [Fact]
    public void Merge_uses_surface_distance_not_bounding_boxes()
    {
        // A long diagonal sliver whose bounding box covers the whole area, plus a small triangle floating
        // INSIDE that box but ~8 units from any of the sliver's geometry. The bbox-gap version read the gap
        // as ZERO and merged at every non-zero setting — hiding exactly the floating junk the Workshop exists
        // to expose. True surface distance keeps them apart.
        byte[] source = BuildGlb(new[] {
            0f, 0f, 0f,   10f, 10f, 0f,  0f, 0.05f, 0f,
            8f, 1f, 0f,   8.6f, 1f, 0f,  8f, 1.6f, 0f
        });

        Assert.Equal(2, GlbDisconnectedParts.Analyze(source, 0.05).Single(i => i.NodeName == "Hull").Islands);
    }

    [Fact]
    public void Merge_compares_every_vertex_not_just_a_cell_representative()
    {
        // Review round 3 regression: two islands whose CLOSEST vertices (0.58 and 0.61 — 0.03 apart, well
        // under the ~0.594 threshold) are neither island's first vertex in its grid cell. The per-cell
        // representative shortcut compared only first-comers (0,0,0) vs (0.61,0,0) = 0.61 -> "separate",
        // a false negative. Exact comparison must merge them into one island.
        byte[] source = BuildGlb(new[] {
            0f, 0f, 0f,     0.02f, 0.3f, 0f,  0.58f, 0f, 0f,
            0.61f, 0f, 0f,  1.1f, 0.3f, 0f,   1.15f, 0f, 0f
        });

        Assert.Equal(2, GlbDisconnectedParts.Analyze(source).Single(i => i.NodeName == "Hull").Islands);
        Assert.Equal(1, GlbDisconnectedParts.Analyze(source, 0.5).Single(i => i.NodeName == "Hull").Islands);
    }

    [Fact]
    public void Unnamed_nodes_split_by_index()
    {
        // A node with no name: Analyze must still list it (placeholder name, real index), and splitting by
        // NodeIndex must work — name-based selection can never match null (the review-caught dead end).
        byte[] source = BuildGlb(new[] {
            0f, 0f, 0f,  1f, 0f, 0f,  0f, 1f, 0f,
            10f, 0f, 0f, 11f, 0f, 0f, 10f, 1f, 0f
        }, nodeName: null);

        var info = GlbDisconnectedParts.Analyze(source).Single(i => i.Islands > 1);
        Assert.Equal(0, info.NodeIndex);
        Assert.False(string.IsNullOrEmpty(info.NodeName));   // display placeholder, never null

        var result = GlbDisconnectedParts.Split(source, new HashSet<int> { info.NodeIndex }, 0);
        Assert.True(result.Changed);
        Assert.Equal(2, result.ChildPartsCreated);
        Assert.Equal(2, result.OutputTriangles);
    }

    static byte[] BuildGlb(float[] positions, bool withWeightAnimation = false, string nodeName = "Hull", Action<JObject> edit = null)
    {
        byte[] positionBytes = new byte[positions.Length * 4];
        for (int i = 0; i < positions.Length; i++)
            Buffer.BlockCopy(BitConverter.GetBytes(positions[i]), 0, positionBytes, i * 4, 4);
        ushort[] sourceIndices = Enumerable.Range(0, positions.Length / 3).Select(i => (ushort)i).ToArray();
        byte[] indexBytes = new byte[sourceIndices.Length * 2];
        for (int i = 0; i < sourceIndices.Length; i++)
            Buffer.BlockCopy(BitConverter.GetBytes(sourceIndices[i]), 0, indexBytes, i * 2, 2);
        int indexOffset = (positionBytes.Length + 3) & ~3;
        byte[] bin = new byte[indexOffset + indexBytes.Length];
        Buffer.BlockCopy(positionBytes, 0, bin, 0, positionBytes.Length);
        Buffer.BlockCopy(indexBytes, 0, bin, indexOffset, indexBytes.Length);

        var root = new JObject {
            ["asset"] = new JObject { ["version"] = "2.0" },
            ["scene"] = 0,
            ["scenes"] = new JArray(new JObject { ["nodes"] = new JArray(0) }),
            ["nodes"] = new JArray(
                nodeName == null
                    ? new JObject { ["mesh"] = 0, ["children"] = new JArray(1), ["translation"] = new JArray(2, 3, 4) }
                    : new JObject { ["name"] = nodeName, ["mesh"] = 0, ["children"] = new JArray(1), ["translation"] = new JArray(2, 3, 4) },
                new JObject { ["name"] = "ExistingChild" }),
            ["meshes"] = new JArray(new JObject {
                ["name"] = "HullMesh",
                ["primitives"] = new JArray(new JObject {
                    ["attributes"] = new JObject { ["POSITION"] = 0 }, ["indices"] = 1, ["material"] = 7
                })
            }),
            ["buffers"] = new JArray(new JObject { ["byteLength"] = bin.Length }),
            ["bufferViews"] = new JArray(
                new JObject { ["buffer"] = 0, ["byteOffset"] = 0, ["byteLength"] = positionBytes.Length, ["target"] = 34962 },
                new JObject { ["buffer"] = 0, ["byteOffset"] = indexOffset, ["byteLength"] = indexBytes.Length, ["target"] = 34963 }),
            ["accessors"] = new JArray(
                new JObject { ["bufferView"] = 0, ["componentType"] = 5126, ["count"] = positions.Length / 3, ["type"] = "VEC3" },
                new JObject { ["bufferView"] = 1, ["componentType"] = 5123, ["count"] = sourceIndices.Length, ["type"] = "SCALAR" })
        };
        if (withWeightAnimation)
        {
            root["animations"] = new JArray(new JObject {
                ["samplers"] = new JArray(new JObject { ["input"] = 0, ["output"] = 0 }),
                ["channels"] = new JArray(new JObject {
                    ["sampler"] = 0,
                    ["target"] = new JObject { ["node"] = 0, ["path"] = "weights" }
                })
            });
        }
        edit?.Invoke(root);
        return WriteGlb(root, bin);
    }

    // ---- THE WELD TOLERANCE (2026-10-12): never finer than four float32 ulps at the mesh's coordinate magnitude, and a
    // distance test across neighbouring cells, not a same-cell test. The salegs_revenge source: a child the split had
    // just cut as one island read as two to seven on its own, every "gap" 0.1-1.1 ulp (GlbDisconnectedParts.Explain.cs).
    static float NextFloat(float f) => BitConverter.ToSingle(BitConverter.GetBytes(BitConverter.ToInt32(BitConverter.GetBytes(f), 0) + 1), 0);

    // two triangles that share an edge; the second triangle's copy of the shared vertices sits `dx` further along x
    static float[] TwoTrianglesSharingAnEdge(float at, float dx) => new[] {
        at, 0f, 0f,   at + 1f, 0f, 0f,   at, 1f, 0f,
        at + 1f + dx, 0f, 0f,   at + 1f + dx, 1f, 0f,   at + dx, 1f, 0f };

    [Fact]
    public void A_shared_edge_one_ulp_apart_far_from_the_origin_is_one_island()
    {
        // at x = 600 a float32 ulp is 6.1e-5; the mesh's diagonal is 1.7, whose ten-millionth (1.7e-7) is 360x finer than
        // what the file can hold - before the floor, the two triangles read as two islands
        float ulp = NextFloat(601f) - 601f;
        Assert.InRange(ulp, 6e-5f, 6.2e-5f);
        var parts = GlbDisconnectedParts.Analyze(TwoTriangles(TwoTrianglesSharingAnEdge(600f, ulp)));
        Assert.Equal(1, parts[0].Islands);
        Assert.Contains("islands=1", GlbDisconnectedParts.ExplainIslands(TwoTriangles(TwoTrianglesSharingAnEdge(600f, ulp)), "Hull"));
    }

    [Fact]
    public void A_shared_edge_within_the_tolerance_is_one_island_wherever_the_cell_boundary_falls()
    {
        // at x ~ 1 the tolerance is four ulps = 4.8e-7; offsets of half of it and of two ulps, over a sweep of base
        // positions, must all weld - the old same-cell test split a pair whenever a cell boundary fell between them
        float ulp = NextFloat(1f) - 1f;
        for (int k = 0; k < 40; k++)
        {
            float at = 1f + k * 0.37f;
            foreach (float dx in new[] { ulp, 2 * ulp })
                Assert.Equal(1, GlbDisconnectedParts.Analyze(TwoTriangles(TwoTrianglesSharingAnEdge(at, dx)))[0].Islands);
        }
    }

    [Fact]
    public void A_real_gap_is_still_two_islands_and_is_explained_as_one()
    {
        var bytes = TwoTriangles(TwoTrianglesSharingAnEdge(600f, 0.05f));   // 0.05 at x = 600: ~820 ulps, ~200 cells
        Assert.Equal(2, GlbDisconnectedParts.Analyze(bytes)[0].Islands);
        string why = GlbDisconnectedParts.ExplainIslands(bytes, "Hull");
        Assert.Contains("islands=2", why);
        Assert.Contains("above sampled weld tolerance", why);
        Assert.Contains("float32-ulp=", why);
        Assert.Equal("Nope: no mesh node of that name", GlbDisconnectedParts.ExplainIslands(bytes, "Nope"));
    }

    [Fact]
    public void A_split_child_keeps_its_parents_weld_cells()
    {
        // 2026-12-07, the Workshop golden drill's "split child not one island" (Barbaros, hms_roberts): a child indexes its
        // parent's POSITION accessor, and judged by its own few vertices it got finer weld cells than the Split used. Here
        // a pair 1e-4 apart at x = 10 lies in a buffer reaching x = 1001 (ulp 6.1e-5, cells 2.4e-4): one island for the
        // Split; by the pair's own extent (cells 3.8e-6) it was 26 cells apart, two islands.
        // The parent computes its cells from referenced, decoded positions, independent of declared min/max.
        float[] pos = TwoTrianglesSharingAnEdge(10f, 1e-4f).Concat(new[] { 1000f, 0f, 0f, 1001f, 0f, 0f, 1000f, 1f, 0f }).ToArray();
        Action<JObject> Declare(JArray lo, JArray hi) => r => { var a = (JObject)r["accessors"][0]; a["min"] = lo; a["max"] = hi; };
        foreach (Action<JObject> declared in new Action<JObject>[] {
            null,
            Declare(new JArray(10.0, 0.0, 0.0), new JArray(1001.0, 1.0, 0.0)),
            Declare(new JArray(-1e30, -1e30, -1e30), new JArray(1e30, 1e30, 1e30)),
            Declare(new JArray(10.0, 0.0, 0.0), new JArray(10.5, 0.5, 0.0)),
            Declare(new JArray("x", 0.0, 0.0), new JArray(1001.0, 1.0, 0.0)) })
        {
            var bytes = BuildGlb(pos, edit: declared);
            Assert.Equal(2, GlbDisconnectedParts.Analyze(bytes)[0].Islands);   // the near pair and the far triangle
            var split = GlbDisconnectedParts.Split(bytes);
            var children = GlbDisconnectedParts.Analyze(split.Bytes).Where(p => p.NodeName.Contains("_Part_")).ToList();
            Assert.Equal(2, children.Count);
            Assert.All(children, c => Assert.Equal(1, c.Islands));
            Assert.Contains(children, c => c.Triangles == 2);
        }
    }

    [Fact]
    public void A_split_child_keeps_weld_cells_set_by_a_different_primitive()
    {
        float[] positions = TwoTrianglesSharingAnEdge(10f, 1e-4f)
            .Concat(new[] { 1000f, 0f, 0f, 1001f, 0f, 0f, 1000f, 1f, 0f }).ToArray();
        byte[] source = BuildGlb(positions, edit: root =>
        {
            root["accessors"][0]["count"] = 6;
            root["accessors"][1]["count"] = 6;
            ((JArray)root["accessors"]).Add(new JObject
            {
                ["bufferView"] = 0, ["byteOffset"] = 6 * 3 * sizeof(float), ["componentType"] = 5126,
                ["count"] = 3, ["type"] = "VEC3"
            });
            ((JArray)root["meshes"][0]["primitives"]).Add(new JObject { ["attributes"] = new JObject { ["POSITION"] = 2 } });
        });

        Assert.Equal(2, Assert.Single(GlbDisconnectedParts.Analyze(source)).Islands);
        var split = GlbDisconnectedParts.Split(source);
        var children = GlbDisconnectedParts.Analyze(split.Bytes);
        Assert.Equal(2, children.Count);
        Assert.All(children, child => Assert.Equal(1, child.Islands));
        Assert.Contains(children, child => child.Triangles == 2);
    }

    [Fact]
    public void Unreferenced_positions_do_not_weld_separate_islands()
    {
        float[] positions = TwoTrianglesSharingAnEdge(10f, 1e-4f).Concat(new[] { 1000f, 0f, 0f }).ToArray();
        byte[] source = BuildGlb(positions, edit: root => root["accessors"][1]["count"] = 6);

        Assert.Equal(2, Assert.Single(GlbDisconnectedParts.Analyze(source)).Islands);
        Assert.Equal(2, GlbDisconnectedParts.Split(source).ChildPartsCreated);
    }

    [Theory]
    [InlineData(0.02f)]
    [InlineData(16f)]
    public void A_real_gap_on_a_precise_axis_survives_a_large_other_coordinate(float gap)
    {
        var bytes = TwoTriangles(new[] {
            100000000f, 0f, 0f, 100000512f, 0f, 0f, 100000000f, 512f, 0f,
            100000000f, 512f + gap, 0f, 100000512f, 512f + gap, 0f, 100000000f, 1024f + gap, 0f
        });
        Assert.Equal(2, GlbDisconnectedParts.Analyze(bytes)[0].Islands);
    }

    static byte[] TwoTriangles(float[] positions) => BuildGlb(positions);

    static byte[] WriteGlb(JObject root, byte[] bin)
    {
        byte[] json = Encoding.UTF8.GetBytes(root.ToString(Formatting.None));
        int jsonLength = (json.Length + 3) & ~3;
        int binLength = (bin.Length + 3) & ~3;
        byte[] glb = new byte[12 + 8 + jsonLength + 8 + binLength];
        WriteUInt(glb, 0, 0x46546C67); WriteUInt(glb, 4, 2); WriteUInt(glb, 8, (uint)glb.Length);
        WriteUInt(glb, 12, (uint)jsonLength); WriteUInt(glb, 16, 0x4E4F534A);
        Buffer.BlockCopy(json, 0, glb, 20, json.Length);
        for (int i = json.Length; i < jsonLength; i++) glb[20 + i] = 0x20;
        int binHeader = 20 + jsonLength;
        WriteUInt(glb, binHeader, (uint)binLength); WriteUInt(glb, binHeader + 4, 0x004E4942);
        Buffer.BlockCopy(bin, 0, glb, binHeader + 8, bin.Length);
        return glb;
    }

    static JObject ReadJson(byte[] glb)
    {
        int length = (int)ReadUInt(glb, 12);
        return JObject.Parse(Encoding.UTF8.GetString(glb, 20, length).TrimEnd(' ', '\0'));
    }

    static uint ReadUInt(byte[] bytes, int offset) =>
        (uint)(bytes[offset] | bytes[offset + 1] << 8 | bytes[offset + 2] << 16 | bytes[offset + 3] << 24);

    static void WriteUInt(byte[] bytes, int offset, uint value)
    {
        bytes[offset] = (byte)value; bytes[offset + 1] = (byte)(value >> 8);
        bytes[offset + 2] = (byte)(value >> 16); bytes[offset + 3] = (byte)(value >> 24);
    }
}
