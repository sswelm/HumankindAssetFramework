using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Xunit;

// The .fbx door of the Model Cutter and the Model Fuser (editor/FbxConvert.cs, 2026-11-28) and the TGA pixels the FBX
// reader now produces (BlenderTga in editor/FbxMaterials.cs). Scenes are built in memory in the shapes of
// FbxMaterialsTests; the texture files live in a temp directory. The TGA rules pinned here are the ones tools/tga_drill.sh
// measured against Blender 5.1 (the push runs no Blender drill: these hold them in the gate).
public class FbxConvertTests : IDisposable
{
    // ---- builders (FbxMaterialsTests' shapes, plus a UV layer) -------------------------------------------------------
    static FbxNode N(string name, params object[] props) { var n = new FbxNode { Name = name }; n.Properties.AddRange(props); return n; }
    static FbxNode With(FbxNode n, params FbxNode[] children) { n.Children.AddRange(children); return n; }
    static FbxNode P(string name, string kind, string sub, params object[] values) { var p = N("P", name, kind, sub, ""); p.Properties.AddRange(values); return p; }
    static FbxNode Props70(params FbxNode[] ps) => With(N("Properties70"), ps);
    static FbxNode Object(string cls, long id, string name, string sub, params FbxNode[] children) => With(N(cls, id, name + "\0\u0001" + cls, sub), children);
    static FbxNode C(long src, long dst) => N("C", "OO", src, dst);
    static FbxNode Link(long src, long dst, string prop) => N("C", "OP", src, dst, prop);
    static FbxNode Material(long id, string name, double r = 0.8, double g = 0.8, double b = 0.8)
        => Object("Material", id, name, "", N("ShadingModel", "phong"), Props70(P("DiffuseColor", "Color", "", r, g, b)));
    static FbxNode Texture(long id, string name, string relative, params FbxNode[] props)
    {
        var children = new List<FbxNode> { N("Type", "TextureVideoClip") };
        if (props.Length > 0) children.Add(Props70(props));
        children.Add(N("RelativeFilename", relative));
        return Object("Texture", id, name, "", children.ToArray());
    }
    static readonly double[] QuadV = { 0, 0, 0, 1, 0, 0, 1, 1, 0, 0, 1, 0 };
    static FbxNode Quad(long id, bool uv)
    {
        var g = Object("Geometry", id, "Geo" + id, "Mesh", N("Vertices", QuadV), N("PolygonVertexIndex", new[] { 0, 1, 2, ~3 }), N("GeometryVersion", 124));
        if (uv) g.Children.Add(With(N("LayerElementUV", 0), N("Name", "map1"), N("MappingInformationType", "ByPolygonVertex"), N("ReferenceInformationType", "Direct"), N("UV", new double[] { 0, 0, 1, 0, 1, 1, 0, 1 })));
        return g;
    }
    static List<FbxNode> Header()
    {
        var settings = Props70(P("UpAxis", "int", "Integer", 1), P("UpAxisSign", "int", "Integer", 1), P("FrontAxis", "int", "Integer", 2), P("FrontAxisSign", "int", "Integer", 1),
            P("CoordAxis", "int", "Integer", 0), P("CoordAxisSign", "int", "Integer", 1), P("UnitScaleFactor", "double", "Number", 1.0));
        var template = With(N("PropertyTemplate", "FbxNode"), Props70(P("Lcl Translation", "Lcl Translation", "", 0.0, 0.0, 0.0), P("Lcl Rotation", "Lcl Rotation", "", 0.0, 0.0, 0.0),
            P("Lcl Scaling", "Lcl Scaling", "", 1.0, 1.0, 1.0), P("RotationActive", "bool", "", 0), P("RotationOrder", "enum", "", 0)));
        return new List<FbxNode> { With(N("FBXHeaderExtension"), N("FBXHeaderVersion", 1003), N("FBXVersion", 7400), N("Creator", "tests")),
            With(N("GlobalSettings"), N("Version", 1000), settings), With(N("Definitions"), With(N("ObjectType", "Model"), template)) };
    }
    /// <summary>One quad object per material (ids 1.., geometries 30..); `uv[i]` false leaves quad i without UVs.</summary>
    FbxImport.Scene Scene(FbxNode[] materials, FbxNode[] extras, FbxNode[] links, bool[] uv = null, int budget = FbxMaterials.TextureSearch.DefaultBudget)
    {
        var objects = new List<FbxNode>(materials); objects.AddRange(extras);
        var conns = new List<FbxNode>(links);
        for (int i = 0; i < materials.Length; i++)
        {
            long mat = (long)materials[i].Properties[0];
            objects.Add(Object("Model", 1 + i, "Obj" + i, "Mesh")); objects.Add(Quad(30 + i, uv == null || uv[i]));
            conns.Add(C(1 + i, 0)); conns.Add(C(30 + i, 1 + i)); conns.Add(C(mat, 1 + i));
        }
        var d = new FbxDocument { Version = 7400 };
        d.Nodes.AddRange(Header());
        d.Nodes.Add(With(N("Objects"), objects.ToArray())); d.Nodes.Add(With(N("Connections"), conns.ToArray()));
        return FbxImport.Build(d, dir, budget);
    }

    // ---- files -----------------------------------------------------------------------------------------------------
    readonly string dir = Path.Combine(Path.GetTempPath(), "haf-fbxdoor-" + Guid.NewGuid().ToString("N"));
    public FbxConvertTests() { Directory.CreateDirectory(Path.Combine(dir, "tex")); }
    public void Dispose() { try { Directory.Delete(dir, true); } catch { } }
    string Write(string name, byte[] data) { string p = Path.Combine(dir, "tex", name); File.WriteAllBytes(p, data); return p.Replace('\\', '/'); }
    string Glb => Path.Combine(dir, "boat_fbx.glb").Replace('\\', '/');

    /// <summary>A plain 24-bit TGA, bottom-up rows (the usual origin), BGR pixels from `rgb` (top-down RGB triples).</summary>
    static byte[] Tga24(int w, int h, byte[] rgbTopDown)
    {
        var b = new List<byte> { 0, 0, 2, 0, 0, 0, 0, 0, 0, 0, 0, 0, (byte)w, (byte)(w >> 8), (byte)h, (byte)(h >> 8), 24, 0 };
        for (int y = h - 1; y >= 0; y--) for (int x = 0; x < w; x++) { int i = 3 * (y * w + x); b.Add(rgbTopDown[i + 2]); b.Add(rgbTopDown[i + 1]); b.Add(rgbTopDown[i]); }
        return b.ToArray();
    }
    static byte[] SomeRgb(int w, int h, int seed) { var p = new byte[w * h * 3]; for (int i = 0; i < p.Length; i++) p[i] = (byte)(i * 37 + seed * 11 + 5); return p; }
    static byte[] Png(int w, int h, int seed) { var rgba = new byte[w * h * 4]; for (int i = 0; i < rgba.Length; i++) rgba[i] = (i % 4 == 3) ? (byte)255 : (byte)(i * 13 + seed); return PngCodec.Encode(w, h, rgba, false); }

    // ---- the rows ----------------------------------------------------------------------------------------------------

    [Fact]
    public void Rows_say_what_the_fbx_gives_each_material()
    {
        Write("hull.tga", Tga24(2, 2, SomeRgb(2, 2, 1)));
        var scene = Scene(new[] { Material(100, "Hull"), Material(101, "Deck"), Material(102, "Paint", 0.25, 0.5, 0.75) },
            new[] { Texture(60, "hull", "tex\\hull.tga"), Texture(61, "deck", "tex\\gone.png") },
            new[] { Link(60, 100, "DiffuseColor"), Link(61, 101, "DiffuseColor") });
        var m = FbxConvert.Read(scene, out var rows, out string leave);
        Assert.Null(leave);
        Assert.Equal(new[] { "Hull", "Deck", "Paint" }, FbxConvert.MaterialRows(rows).Select(r => r.Material));   // the part rows follow
        Assert.Equal("found", rows[0].FbxState); Assert.EndsWith("tex/hull.tga", rows[0].FromFbx);
        Assert.Equal("missing", rows[1].FbxState);
        Assert.Equal("", rows[2].FbxState); Assert.Equal("", rows[2].FromFbx);
        Assert.All(rows, r => Assert.True(r.HasUv)); Assert.All(rows, r => Assert.Equal(2, r.Triangles));
        Assert.Equal(new[] { 0.25f, 0.5f, 0.75f }, rows[2].OwnColour);
        Assert.Contains("MISSING", rows[1].Describe());
        // the found TGA is IN the model, as a PNG of its pixels (Blender's re-encoding)
        Assert.Equal(0, m.Materials[0].BaseColorTexture);
        var img = m.Images[m.Textures[0].Source];
        Assert.Equal("image/png", img.MimeType);
        var px = PngCodec.Decode(img.Bytes, out var info, out _);
        Assert.Equal(2, info.ColorType);   // RGB: a 24-bit TGA has 24 planes
        var rgb = SomeRgb(2, 2, 1);
        for (int i = 0; i < 4; i++) Assert.Equal(new[] { rgb[3 * i], rgb[3 * i + 1], rgb[3 * i + 2], (byte)255 }, px.Skip(4 * i).Take(4).ToArray());
    }

    [Fact]
    public void A_material_without_uvs_is_marked_and_its_pick_refused()
    {
        string tex = Write("t.png", Png(2, 2, 3));
        var scene = Scene(new[] { Material(100, "Bare") }, new FbxNode[0], new FbxNode[0], new[] { false });
        var m = FbxConvert.Read(scene, out var rows, out _);
        Assert.False(rows[0].HasUv);
        rows[0].Picked = tex;
        var e = Assert.Throws<InvalidDataException>(() => FbxConvert.ApplyPicks(m, rows));
        Assert.Contains("no UVs", e.Message); Assert.Contains("Bare", e.Message);
    }

    // ---- the picks -----------------------------------------------------------------------------------------------------

    [Fact]
    public void A_pick_on_a_flat_material_becomes_its_colour_and_a_png_passes_through()
    {
        byte[] png = Png(3, 2, 7);
        string tex = Write("deck.png", png);
        var m = FbxConvert.Read(Scene(new[] { Material(100, "Deck", 0.2, 0.2, 0.2) }, new FbxNode[0], new FbxNode[0]), out var rows, out _);
        Assert.Equal(-1, m.Materials[0].BaseColorTexture);
        rows[0].Picked = tex;
        var lines = FbxConvert.ApplyPicks(m, rows);
        var mat = m.Materials[0];
        Assert.Equal(0, mat.BaseColorTexture);
        Assert.Equal(new[] { 1.0, 1.0, 1.0, 1.0 }, mat.BaseColorFactor);   // glTF multiplies the factor in: the texture IS the colour
        Assert.Equal(png, m.Images[m.Textures[0].Source].Bytes);
        Assert.Equal("deck", m.Images[0].Name);
        Assert.Equal("{\"magFilter\":9729,\"minFilter\":9987}", m.Samplers[m.Textures[0].Sampler]);
        Assert.Contains("deck.png", Assert.Single(lines));
    }

    [Fact]
    public void A_pick_replaces_the_fbx_texture_and_the_old_image_is_left_out()
    {
        Write("old.tga", Tga24(2, 2, SomeRgb(2, 2, 1)));
        string tex = Write("new.tga", Tga24(1, 1, new byte[] { 9, 99, 199 }));
        var m = FbxConvert.Read(Scene(new[] { Material(100, "Hull"), Material(101, "Keep") },
            new[] { Texture(60, "old", "tex\\old.tga"), Texture(61, "keep", "tex\\old.tga") },
            new[] { Link(60, 100, "DiffuseColor"), Link(61, 101, "ReflectionFactor") }), out var rows, out _);
        int before = m.Images.Count;
        rows[0].Picked = tex;
        FbxConvert.ApplyPicks(m, rows);
        var hull = m.Materials[0];
        var px = PngCodec.Decode(m.Images[m.Textures[hull.BaseColorTexture].Source].Bytes, out _, out _);
        Assert.Equal(new byte[] { 9, 99, 199, 255 }, px);
        // what no material reads any more is gone; the other material's texture is renumbered, not lost
        Assert.True(m.Images.Count <= before);
        Assert.All(m.Materials, x => Assert.True(x.MetallicRoughnessTexture < m.Textures.Count));
        Assert.True(m.Materials[1].MetallicRoughnessTexture >= 0);
        Assert.All(m.Textures, t => Assert.InRange(t.Source, 0, m.Images.Count - 1));
    }

    [Fact]
    public void None_removes_the_texture_and_shows_the_fbx_colour()
    {
        Write("hull.tga", Tga24(2, 2, SomeRgb(2, 2, 1)));
        var m = FbxConvert.Read(Scene(new[] { Material(100, "Hull", 0.5, 0.25, 0.125) }, new[] { Texture(60, "hull", "tex\\hull.tga") }, new[] { Link(60, 100, "DiffuseColor") }), out var rows, out _);
        Assert.Equal(0, m.Materials[0].BaseColorTexture);
        rows[0].PickedNone = true;
        FbxConvert.ApplyPicks(m, rows);
        Assert.Equal(-1, m.Materials[0].BaseColorTexture);
        Assert.Equal(new[] { 0.5, 0.25, 0.125, 1.0 }, m.Materials[0].BaseColorFactor.Select(v => Math.Round(v, 6)).ToArray());
        Assert.Empty(m.Images); Assert.Empty(m.Textures);
    }

    [Theory]
    [InlineData("notes.png", "not a PNG, JPEG or TGA")]
    [InlineData("cut.tga", "a TGA that cannot be read")]
    [InlineData("absent.png", "cannot be read")]
    public void A_pick_that_is_not_a_readable_picture_is_refused_by_name(string file, string expected)
    {
        if (file == "notes.png") Write(file, System.Text.Encoding.ASCII.GetBytes("these are not pixels at all, just words"));
        if (file == "cut.tga") { var t = Tga24(4, 4, SomeRgb(4, 4, 2)); Write(file, t.Take(t.Length - 5).ToArray()); }
        var m = FbxConvert.Read(Scene(new[] { Material(100, "Hull") }, new FbxNode[0], new FbxNode[0]), out var rows, out _);
        rows[0].Picked = Path.Combine(dir, "tex", file).Replace('\\', '/');
        var e = Assert.Throws<InvalidDataException>(() => FbxConvert.ApplyPicks(m, rows));
        Assert.Contains(expected, e.Message); Assert.Contains("Hull", e.Message);
    }

    [Fact]
    public void A_texture_folder_fills_the_missing_textures_by_file_name()
    {
        string folder = Path.Combine(dir, "shop"); Directory.CreateDirectory(Path.Combine(folder, "maps", "deep"));
        File.WriteAllBytes(Path.Combine(folder, "maps", "HULL.png"), Png(2, 2, 1));               // another case, one level down
        File.WriteAllBytes(Path.Combine(folder, "maps", "deep", "hull.png"), Png(2, 2, 2));       // deeper: the shallower one wins
        File.WriteAllBytes(Path.Combine(folder, "deck.tga"), Tga24(1, 1, new byte[] { 1, 2, 3 }));  // the FBX names deck.png
        var rows = new List<FbxTextureRow>
        {
            new FbxTextureRow { Material = "Hull", FromFbx = "D:/3D/TurbosquidModel/hull.png", FbxState = "missing", HasUv = true },
            new FbxTextureRow { Material = "Deck", FromFbx = "C:\\seller\\deck.png", FbxState = "unreadable", HasUv = true },
            new FbxTextureRow { Material = "Gone", FromFbx = "gone.png", FbxState = "missing", HasUv = true },
            new FbxTextureRow { Material = "Found", FromFbx = "C:/x/hull.png", FbxState = "found", HasUv = true },        // the FBX's own: left
            new FbxTextureRow { Material = "Mine", FromFbx = "hull.png", FbxState = "missing", HasUv = true, Picked = "C:/mine.png" },   // the user's: left
            new FbxTextureRow { Material = "Bare", FromFbx = "hull.png", FbxState = "missing", HasUv = false },          // no UVs: left
        };
        var lines = FbxConvert.PickFromFolder(rows, folder);
        Assert.Equal(Path.Combine(folder, "maps", "HULL.png").Replace('\\', '/'), rows[0].Picked);
        Assert.Equal(Path.Combine(folder, "deck.tga").Replace('\\', '/'), rows[1].Picked);
        Assert.Equal("", rows[2].Picked);
        Assert.Equal("", rows[3].Picked); Assert.Equal("C:/mine.png", rows[4].Picked); Assert.Equal("", rows[5].Picked);
        Assert.Equal(3, lines.Count); Assert.Contains(lines, l => l.StartsWith("Gone: gone.png not found"));
        Assert.Equal("no texture is missing", Assert.Single(FbxConvert.PickFromFolder(new[] { rows[3] }, folder)));
    }

    [Fact]
    public void A_texture_folder_skips_unsupported_and_unreadable_candidates()
    {
        string folder = Path.Combine(dir, "tex");
        Write("deck.bmp", new byte[] { 0x42, 0x4d });
        string deck = Write("deck.png", Png(2, 2, 1));
        // A PNG with valid chunk CRCs and an invalid scanline filter, from the FBX material drill.
        var damagedPng = Convert.FromBase64String("iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAIAAACQd1PeAAAADElEQVR42mMV0bABAADgAH5mTH9rAAAAAElFTkSuQmCC");
        Assert.NotNull(PngCodec.ReadInfo(damagedPng));
        Write("hull.png", damagedPng);
        string hull = Write("hull.tga", Tga24(1, 1, new byte[] { 1, 2, 3 }));
        var rows = new[]
        {
            new FbxTextureRow { Material = "Deck", FromFbx = "deck.bmp", FbxState = "unsupported", HasUv = true },
            new FbxTextureRow { Material = "Hull", FromFbx = "hull.png", FbxState = "unreadable", HasUv = true }
        };
        FbxConvert.PickFromFolder(rows, folder);
        Assert.Equal(deck, rows[0].Picked);
        Assert.Equal(hull, rows[1].Picked);
    }

    [Fact]
    public void A_texture_folder_also_caps_the_search_in_a_single_directory()
    {
        for (int i = 0; i < 4; i++) Write("notes" + i + ".txt", new byte[] { 1 });
        var row = new FbxTextureRow { Material = "Deck", FromFbx = "deck.png", FbxState = "missing", HasUv = true };
        Assert.Contains(FbxConvert.PickFromFolder(new[] { row }, Path.Combine(dir, "tex"), 2),
            line => line.StartsWith("(the search stopped after 2 files and folders", StringComparison.Ordinal));
    }

    [Fact]
    public void A_sidecar_version_outside_the_supported_range_is_ignored()
    {
        var row = new FbxTextureRow { Material = "Deck" };
        string sidecar = FbxConvert.SidecarPath(Glb);
        File.WriteAllText(sidecar, "{\"version\":9999999999999999999999999,\"textures\":{\"Deck\":\"wood.png\"}}");
        Assert.False(FbxConvert.LoadPicks(sidecar, new[] { row }));
        Assert.Empty(row.Picked);
    }

    // ---- the review of PR #328 (2026-11-28) ----------------------------------------------------------------------------

    [Fact]
    public void A_kept_pick_whose_file_went_away_is_ignored_not_fatal()
    {
        Write("hull.tga", Tga24(2, 2, SomeRgb(2, 2, 1)));
        string deck = Write("deck.png", Png(2, 2, 4));
        var first = FbxConvert.Read(Boat(), out var rows, out _);
        var picks = rows.Select(r => new FbxTextureRow { Material = r.Material }).ToList();
        picks[1].Picked = deck;
        Assert.True(FbxConvert.Convert(Boat(), Glb, picks, () => true, out _, out _, out _, out _));
        File.Delete(deck);   // the user moved the model's folder: the sidecar's absolute path is stale
        Assert.True(FbxConvert.Convert(Boat(), Glb, null, () => true, out rows, out _, out string leave, out string report));
        Assert.Null(leave);
        Assert.Contains("IGNORED a kept pick", report); Assert.Contains("Deck", report);
        Assert.Equal("", rows[1].Picked);
        Assert.False(File.Exists(FbxConvert.SidecarPath(Glb)));   // the stale pick is gone from the sidecar too
        // a hand-edited sidecar of any shape is ignored, never thrown
        File.WriteAllText(FbxConvert.SidecarPath(Glb), "{\"version\":\"one\",\"textures\":{\"Deck\":\"x.png\"}}");
        Assert.True(FbxConvert.Convert(Boat(), Glb, null, () => true, out rows, out _, out _, out _));
        Assert.Equal("", rows[1].Picked);
    }

    [Fact]
    public void A_picked_file_that_went_away_still_refuses_when_picked_now()
    {
        Write("hull.tga", Tga24(2, 2, SomeRgb(2, 2, 1)));
        FbxConvert.Read(Boat(), out var rows, out _);
        var picks = rows.Select(r => new FbxTextureRow { Material = r.Material }).ToList();
        picks[1].Picked = Path.Combine(dir, "tex", "never.png");
        Assert.Throws<InvalidDataException>(() => FbxConvert.Convert(Boat(), Glb, picks, () => true, out _, out _, out _, out _));   // the rows stay to correct it
        Assert.False(File.Exists(Glb));
    }

    [Fact]
    public void None_on_a_missing_texture_shows_the_fbx_colour_not_white()
    {
        var m = FbxConvert.Read(Scene(new[] { Material(100, "Hull", 0.5, 0.25, 0.125) }, new[] { Texture(60, "hull", "tex\\gone.png") }, new[] { Link(60, 100, "DiffuseColor") }), out var rows, out _);
        Assert.Equal("missing", rows[0].FbxState);
        Assert.Equal(-1, m.Materials[0].BaseColorTexture);
        rows[0].PickedNone = true;
        FbxConvert.ApplyPicks(m, rows);
        Assert.Equal(new[] { 0.5, 0.25, 0.125 }, m.Materials[0].BaseColorFactor.Take(3).Select(v => Math.Round(v, 6)).ToArray());
    }

    [Fact]
    public void A_texture_the_reader_cannot_write_is_left_out_by_the_door_and_can_be_replaced()
    {
        // a BMP (Blender reads it; this reader cannot write it as Blender would): the parity path leaves the file to Blender,
        // the door leaves only the texture out, marks the row and takes a pick over it
        var bmp = new byte[] { (byte)'B', (byte)'M' }.Concat(new byte[60]).ToArray();
        Write("hull.bmp", bmp);
        FbxImport.Scene S() => Scene(new[] { Material(100, "Hull"), Material(101, "Deck") }, new[] { Texture(60, "hull", "tex\\hull.bmp") }, new[] { Link(60, 100, "DiffuseColor") });
        Assert.Null(FbxModel.Build(S(), out string why)); Assert.NotNull(why);
        var m = FbxConvert.Read(S(), out var rows, out string leave);
        Assert.Null(leave);
        Assert.Equal("unsupported", rows[0].FbxState); Assert.True(rows[0].NeedsPick); Assert.Contains("UNSUPPORTED", rows[0].Describe());
        Assert.Equal(-1, m.Materials[0].BaseColorTexture);
        rows[0].Picked = Write("hull.png", Png(2, 2, 5));
        FbxConvert.ApplyPicks(m, rows);
        Assert.True(m.Materials[0].BaseColorTexture >= 0);
        Assert.True(FbxConvert.Convert(S(), Glb, null, () => true, out _, out _, out _, out string report));
        Assert.Contains("Left out", report); Assert.Contains("Hull (Base Color)", report);
    }

    [Fact]
    public void A_tga_shape_blender_was_not_measured_on_is_left_to_blender_not_dropped()
    {
        // 16-bit grey (grey + alpha): OpenImageIO reads it, this decoder does not - by name, never "no pixels"
        Write("ga.tga", TgaHeader(3, 16, 0x08, 1, 1).Concat(new byte[] { 9, 200 }).ToArray());
        Write("cut.tga", Tga24(4, 4, SomeRgb(4, 4, 1)).Take(30).ToArray());   // truncated: measured, Blender holds no pixels
        FbxImport.Scene S(string f) => Scene(new[] { Material(100, "Hull") }, new[] { Texture(60, "hull", "tex\\" + f) }, new[] { Link(60, 100, "DiffuseColor") });
        Assert.Null(FbxModel.Build(S("ga.tga"), out string why)); Assert.Contains("TGA shape this reader does not model", why);
        var m = FbxModel.Build(S("cut.tga"), out why); Assert.Null(why); Assert.Equal(-1, m.Materials[0].BaseColorTexture);
    }

    [Fact]
    public void A_sidecar_that_cannot_be_written_does_not_unsay_the_conversion()
    {
        Write("hull.tga", Tga24(2, 2, SomeRgb(2, 2, 1)));
        string deck = Write("deck.png", Png(2, 2, 4));
        FbxConvert.Read(Boat(), out var rows, out _);
        File.WriteAllText(FbxConvert.SidecarPath(Glb), "{}");
        File.SetAttributes(FbxConvert.SidecarPath(Glb), FileAttributes.ReadOnly);
        try
        {
            var picks = rows.Select(r => new FbxTextureRow { Material = r.Material }).ToList();
            picks[1].Picked = deck;
            Assert.True(FbxConvert.Convert(Boat(), Glb, picks, () => true, out _, out _, out _, out string report));
            Assert.True(File.Exists(Glb));
            Assert.Contains("WARNING: the copy was written", report);
            Assert.Equal("{}", File.ReadAllText(FbxConvert.SidecarPath(Glb)));
            Assert.Empty(Directory.GetFiles(dir, "*.tmp"));
        }
        finally { File.SetAttributes(FbxConvert.SidecarPath(Glb), FileAttributes.Normal); }
    }

    [Fact]
    public void An_alpha_the_old_texture_drove_goes_with_it()
    {
        HafModel Blend() { var m = new HafModel(); m.Images.Add(new HafImage { Name = "a", MimeType = "image/png", Bytes = Png(1, 1, 1) }); m.Textures.Add(new HafTexture { Source = 0, Sampler = -1 });
            m.Materials.Add(new HafMaterial { Name = "Sail", BaseColorTexture = 0, AlphaMode = "BLEND" }); return m; }
        FbxTextureRow Row() => new FbxTextureRow { Material = "Sail", HasUv = true, FbxState = "found" };
        var none = Blend(); var r = Row(); r.PickedNone = true; FbxConvert.ApplyPicks(none, new[] { r });
        Assert.Equal("OPAQUE", none.Materials[0].AlphaMode);
        var opaque = Blend(); r = Row(); r.Picked = Write("rgb.png", Png(2, 2, 3)); FbxConvert.ApplyPicks(opaque, new[] { r });
        Assert.Equal("OPAQUE", opaque.Materials[0].AlphaMode);
        var rgba = new byte[16]; for (int i = 0; i < 16; i++) rgba[i] = (byte)(i % 4 == 3 ? 100 : 50);
        var see = Blend(); r = Row(); r.Picked = Write("rgba.png", PngCodec.Encode(2, 2, rgba, true)); FbxConvert.ApplyPicks(see, new[] { r });
        Assert.Equal("BLEND", see.Materials[0].AlphaMode);
        var faded = Blend(); faded.Materials[0].BaseColorFactor = new[] { 1, 1, 1, 0.5 }; r = Row(); r.PickedNone = true; FbxConvert.ApplyPicks(faded, new[] { r });
        Assert.Equal("BLEND", faded.Materials[0].AlphaMode);   // the factor's own alpha still blends
    }

    [Fact]
    public void A_folder_search_stops_at_its_cap_and_says_so()
    {
        string folder = Path.Combine(dir, "big"); for (int i = 0; i < 6; i++) Directory.CreateDirectory(Path.Combine(folder, "d" + i));
        var rows = new[] { new FbxTextureRow { Material = "Hull", FromFbx = "hull.png", FbxState = "missing", HasUv = true } };
        var lines = FbxConvert.PickFromFolder(rows, folder, 3);
        Assert.Contains(lines, l => l.StartsWith("(the search stopped after"));
    }

    // ---- part picks (2026-11-28: the Schnellboot's wooden planks share their material with the lifeboats) ------------

    /// <summary>Two parts (Lifeboat, Bridge) drawing one material, and a third (Spare) drawing the Bridge's very mesh.</summary>
    FbxImport.Scene Shared()
    {
        var objects = new List<FbxNode> { Material(100, "Green", 0.4, 0.6, 0.4),
            Object("Model", 1, "Lifeboat", "Mesh"), Quad(30, true), Object("Model", 2, "Bridge", "Mesh"), Quad(31, true), Object("Model", 3, "Spare", "Mesh") };
        var conns = new List<FbxNode> { C(1, 0), C(30, 1), C(100, 1), C(2, 0), C(31, 2), C(100, 2), C(3, 0), C(31, 3), C(100, 3) };
        var d = new FbxDocument { Version = 7400 };
        d.Nodes.AddRange(Header());
        d.Nodes.Add(With(N("Objects"), objects.ToArray())); d.Nodes.Add(With(N("Connections"), conns.ToArray()));
        return FbxImport.Build(d, dir);
    }

    [Fact]
    public void A_part_pick_gives_that_part_alone_its_own_material()
    {
        var m = FbxConvert.Read(Shared(), out var rows, out _);
        Assert.Equal(new[] { "Green" }, FbxConvert.MaterialRows(rows).Select(r => r.Material));
        var bridge = Assert.Single(rows, r => r.Part == "Bridge");
        Assert.Equal("Green", bridge.Material); Assert.True(bridge.HasUv); Assert.Equal(2, bridge.Triangles);
        Assert.Contains(rows, r => r.Part == "Lifeboat"); Assert.Contains(rows, r => r.Part == "Spare");
        bridge.Picked = Write("wood.png", Png(2, 2, 9));
        var lines = FbxConvert.ApplyPicks(m, rows);
        Assert.Contains(lines, l => l.StartsWith("Green on Bridge: wood.png"));
        HafNode Node(string n) => m.Nodes.Single(x => x.Name == n);
        HafMaterial MatOf(string n) => m.Materials[m.Meshes[Node(n).Mesh].Primitives[0].Material];
        Assert.Equal("Green @ Bridge", MatOf("Bridge").Name); Assert.True(MatOf("Bridge").BaseColorTexture >= 0);
        Assert.Equal("Green", MatOf("Lifeboat").Name); Assert.Equal(-1, MatOf("Lifeboat").BaseColorTexture);
        // the Spare drew the Bridge's mesh: it keeps the original - the Bridge got its own copy of the mesh
        Assert.Equal("Green", MatOf("Spare").Name);
        Assert.NotEqual(Node("Bridge").Mesh, Node("Spare").Mesh);
        Assert.Equal(new[] { 0.4, 0.6, 0.4 }, MatOf("Lifeboat").BaseColorFactor.Take(3).Select(v => Math.Round(v, 6)).ToArray());
    }

    [Fact]
    public void Part_and_material_names_with_tabs_still_get_separate_rows()
    {
        var scene = Scene(new[] { Material(100, "Oak"), Material(101, "Deck\tOak") }, new FbxNode[0], new FbxNode[0]);
        scene.Objects.Single(x => x.Name == "Obj0").Name = "Bow\tDeck";
        scene.Objects.Single(x => x.Name == "Obj1").Name = "Bow";
        FbxConvert.Read(scene, out var rows, out _);
        Assert.Contains(rows, r => r.Part == "Bow\tDeck" && r.Material == "Oak");
        Assert.Contains(rows, r => r.Part == "Bow" && r.Material == "Deck\tOak");
    }

    [Fact]
    public void A_part_pick_starts_from_its_material_as_the_material_row_left_it()
    {
        var m = FbxConvert.Read(Shared(), out var rows, out _);
        FbxConvert.MaterialRows(rows).Single().Picked = Write("deck.png", Png(2, 2, 1));
        rows.Single(r => r.Part == "Lifeboat").PickedNone = true;   // the material is textured now; this part alone goes back to its colour
        FbxConvert.ApplyPicks(m, rows);
        var lifeboat = m.Materials[m.Meshes[m.Nodes.Single(x => x.Name == "Lifeboat").Mesh].Primitives[0].Material];
        var bridge = m.Materials[m.Meshes[m.Nodes.Single(x => x.Name == "Bridge").Mesh].Primitives[0].Material];
        Assert.Equal("Green @ Lifeboat", lifeboat.Name); Assert.Equal(-1, lifeboat.BaseColorTexture);
        Assert.Equal(new[] { 0.4, 0.6, 0.4 }, lifeboat.BaseColorFactor.Take(3).Select(v => Math.Round(v, 6)).ToArray());
        Assert.Equal("Green", bridge.Name); Assert.True(bridge.BaseColorTexture >= 0);
    }

    [Fact]
    public void Part_picks_are_kept_beside_the_copy_and_a_vanished_part_drops_its_pick()
    {
        FbxConvert.Read(Shared(), out var rows, out _);
        var picks = rows.Select(r => new FbxTextureRow { Part = r.Part, Material = r.Material }).ToList();
        picks.Single(r => r.Part == "Bridge").Picked = Write("wood.png", Png(2, 2, 9));
        Assert.True(FbxConvert.Convert(Shared(), Glb, picks, () => true, out _, out _, out _, out string report));
        Assert.Contains("Per part:", report);
        string json = File.ReadAllText(FbxConvert.SidecarPath(Glb));
        Assert.Contains("\"parts\"", json); Assert.Contains("\"Bridge\"", json);
        Assert.True(FbxConvert.Convert(Shared(), Glb, null, () => true, out rows, out bool unchanged, out _, out _));
        Assert.True(unchanged);
        Assert.EndsWith("wood.png", rows.Single(r => r.Part == "Bridge").Picked);
        // a part the file no longer has: its row is gone, so is its pick (nothing thrown)
        var stale = new List<FbxTextureRow> { new FbxTextureRow { Part = "Gone", Material = "Green", Picked = Write("w2.png", Png(1, 1, 1)), HasUv = true } };
        var m = FbxConvert.Read(Shared(), out _, out _);
        int before = m.Materials.Count;
        FbxConvert.ApplyPicks(m, stale);
        Assert.Equal(before, m.Materials.Count); Assert.Equal("", stale[0].Picked);
    }

    [Fact]
    public void A_part_without_a_material_takes_a_texture_of_its_own()
    {
        // the SchnellBoat's wooden planks (wood_plane_*) draw no material at all: listed nowhere before 2026-11-28
        var objects = new List<FbxNode> { Material(100, "Green"), Object("Model", 1, "Lifeboat", "Mesh"), Quad(30, true), Object("Model", 2, "Plank", "Mesh"), Quad(31, true) };
        var conns = new List<FbxNode> { C(1, 0), C(30, 1), C(100, 1), C(2, 0), C(31, 2) };
        var d = new FbxDocument { Version = 7400 };
        d.Nodes.AddRange(Header());
        d.Nodes.Add(With(N("Objects"), objects.ToArray())); d.Nodes.Add(With(N("Connections"), conns.ToArray()));
        var m = FbxConvert.Read(FbxImport.Build(d, dir), out var rows, out _);
        var plank = Assert.Single(rows, r => r.Part == "Plank");
        Assert.Equal("", plank.Material); Assert.True(plank.HasUv);
        Assert.DoesNotContain(FbxConvert.MaterialRows(rows), r => r.Material == "");
        plank.Picked = Write("wood.png", Png(2, 2, 3));
        int before = m.Materials.Count;
        var lines = FbxConvert.ApplyPicks(m, rows);
        Assert.Contains(lines, l => l.StartsWith("(no material) on Plank: wood.png"));
        var mat = m.Materials[m.Meshes[m.Nodes.Single(x => x.Name == "Plank").Mesh].Primitives[0].Material];
        Assert.Equal("(no material) @ Plank", mat.Name); Assert.True(mat.BaseColorTexture >= 0);
        Assert.Equal(before + 1, m.Materials.Count);
        Assert.Equal("Green", m.Materials[m.Meshes[m.Nodes.Single(x => x.Name == "Lifeboat").Mesh].Primitives[0].Material].Name);
        Assert.Contains("\"Plank\"", FbxConvert.PicksJson(rows));
    }

    // ---- the second review of PR #328 (2026-11-29) ----------------------------------------------------------------------

    FbxImport.Scene LifeboatAndPlanks()
    {
        var objects = new List<FbxNode> { Material(100, "Green"), Object("Model", 1, "Lifeboat", "Mesh"), Quad(30, true),
            Object("Model", 2, "PlankA", "Mesh"), Quad(31, true), Object("Model", 3, "PlankB", "Mesh"), Quad(32, true) };
        var conns = new List<FbxNode> { C(1, 0), C(30, 1), C(100, 1), C(2, 0), C(31, 2), C(3, 0), C(32, 3) };
        var d = new FbxDocument { Version = 7400 };
        d.Nodes.AddRange(Header());
        d.Nodes.Add(With(N("Objects"), objects.ToArray())); d.Nodes.Add(With(N("Connections"), conns.ToArray()));
        return FbxImport.Build(d, dir);
    }

    [Fact]
    public void A_material_every_user_of_which_got_its_own_copy_is_left_out()
    {
        var m = FbxConvert.Read(LifeboatAndPlanks(), out var rows, out _);
        rows.Single(r => r.Part == "Lifeboat" && r.Material == "Green").Picked = Write("wood.png", Png(2, 2, 3));
        FbxConvert.ApplyPicks(m, rows);
        Assert.Equal(new[] { "Green @ Lifeboat" }, m.Materials.Select(x => x.Name));   // the undrawn original is gone
        Assert.All(m.Meshes.SelectMany(me => me.Primitives), p => Assert.InRange(p.Material, -1, m.Materials.Count - 1));
        Assert.Equal("Green @ Lifeboat", m.Materials[m.Meshes[m.Nodes.Single(x => x.Name == "Lifeboat").Mesh].Primitives[0].Material].Name);
    }

    [Fact]
    public void One_file_picked_for_several_parts_is_one_image()
    {
        var m = FbxConvert.Read(LifeboatAndPlanks(), out var rows, out _);
        string wood = Write("wood.png", Png(2, 2, 3));
        rows.Single(r => r.Part == "PlankA" && r.Material == "").Picked = wood;
        rows.Single(r => r.Part == "PlankB" && r.Material == "").Picked = wood;
        FbxConvert.ApplyPicks(m, rows);
        Assert.Single(m.Images); Assert.Single(m.Textures);
        var a = m.Materials.Single(x => x.Name == "(no material) @ PlankA"); var b = m.Materials.Single(x => x.Name == "(no material) @ PlankB");
        Assert.Equal(a.BaseColorTexture, b.BaseColorTexture);
    }

    [Fact]
    public void Rows_with_parts_read_the_fbx_and_keep_the_window_s_picks_without_writing()
    {
        Write("hull.tga", Tga24(2, 2, SomeRgb(2, 2, 1)));
        string deck = Write("deck.png", Png(2, 2, 4)), wood = Write("wood.png", Png(1, 1, 2));
        string sidecar = FbxConvert.SidecarPath(Glb);
        File.WriteAllText(sidecar, "{\"version\":1,\"textures\":{\"Deck\":\"stale.png\"},\"parts\":{\"Obj0\":{\"Hull\":\"" + wood.Replace("\\", "/") + "\"}}}");
        string before = File.ReadAllText(sidecar);
        // the window holds a waiting material pick, in rows made before part rows existed
        var current = new List<FbxTextureRow> { new FbxTextureRow { Material = "Hull" }, new FbxTextureRow { Material = "Deck", Picked = deck } };
        var rows = FbxConvert.RowsWithParts(Boat(), sidecar, current);
        Assert.Equal(deck, rows.Single(r => r.Part == "" && r.Material == "Deck").Picked);          // the window's pick, not the sidecar's
        Assert.EndsWith("wood.png", rows.Single(r => r.Part == "Obj0" && r.Material == "Hull").Picked);   // the sidecar's part pick
        Assert.Contains(rows, r => r.Part == "Obj1");
        Assert.False(File.Exists(Glb)); Assert.Equal(before, File.ReadAllText(sidecar));   // read only: nothing written
    }

    [Theory]
    [InlineData("\"x\"")]
    [InlineData("9999999999999999999999999")]
    public void A_malformed_material_index_costs_the_preview_its_look_not_the_part(string invalidIndex)
    {
        // a GLB whose primitive names its material by a string: the part still extracts, its material reads -1
        Write("hull.png", Png(2, 2, 1));
        var m = FbxModel.Build(Scene(new[] { Material(100, "Hull") }, new FbxNode[0], new FbxNode[0]), out string why);
        Assert.Null(why);
        byte[] glb = GlbWriter.Write(m);
        int jl = BitConverter.ToInt32(glb, 12);
        string json = System.Text.Encoding.UTF8.GetString(glb, 20, jl).TrimEnd(' ');
        Assert.Contains("\"material\":0", json);
        json = json.Replace("\"material\":0", "\"material\":" + invalidIndex);
        while (Encoding(json).Length % 4 != 0) json += " ";
        byte[] js = Encoding(json), bin = glb.Skip(20 + jl).ToArray();
        var outp = new List<byte>(); outp.AddRange(glb.Take(8)); outp.AddRange(BitConverter.GetBytes(12 + 8 + js.Length + bin.Length));
        outp.AddRange(BitConverter.GetBytes(js.Length)); outp.AddRange(BitConverter.GetBytes(0x4E4F534A)); outp.AddRange(js); outp.AddRange(bin);
        var parts = GlbDisconnectedParts.ExtractAll(outp.ToArray(), previewMaterials: true);
        var part = Assert.Single(parts);
        Assert.Equal(-1, part.PrimitiveMaterial[0]);
    }
    static byte[] Encoding(string s) => System.Text.Encoding.UTF8.GetBytes(s);

    [Fact]
    public void The_texture_folder_fills_material_rows_only()
    {
        string folder = Path.Combine(dir, "shop2"); Directory.CreateDirectory(folder);
        File.WriteAllBytes(Path.Combine(folder, "hull.png"), Png(1, 1, 1));
        var rows = new List<FbxTextureRow>
        {
            new FbxTextureRow { Material = "Hull", FromFbx = "hull.png", FbxState = "missing", HasUv = true },
            new FbxTextureRow { Part = "Bow", Material = "Hull", FromFbx = "hull.png", FbxState = "missing", HasUv = true },
        };
        FbxConvert.PickFromFolder(rows, folder);
        Assert.NotEqual("", rows[0].Picked); Assert.Equal("", rows[1].Picked);   // the part follows its material
    }

    [Fact]
    public void Textures_referenced_by_an_extension_are_never_renumbered()
    {
        var m = new HafModel();
        m.Images.Add(new HafImage { Name = "a" }); m.Images.Add(new HafImage { Name = "b" });
        m.Textures.Add(new HafTexture { Source = 0 }); m.Textures.Add(new HafTexture { Source = 1 });
        m.Materials.Add(new HafMaterial { Name = "M", BaseColorTexture = 1, ExtensionsJson = "{\"KHR_materials_specular\":{\"specularTexture\":{\"index\":0}}}" });
        FbxConvert.DropUnused(m);
        Assert.Equal(2, m.Textures.Count); Assert.Equal(1, m.Materials[0].BaseColorTexture);
        m.Materials[0].ExtensionsJson = null;
        FbxConvert.DropUnused(m);
        Assert.Single(m.Textures); Assert.Equal(0, m.Materials[0].BaseColorTexture); Assert.Equal("b", m.Images[m.Textures[0].Source].Name);
    }

    // ---- a colour texture the FBX does not name (2026-12-29, the Sd.Kfz. 251: Blender's FBX export leaves out a colour
    // picture that reaches Base Color through a Mix node; the FBX names the normal, roughness, metallic and opacity only) ----

    /// <summary>One material "Hull" that names a normal and a roughness picture and no colour.</summary>
    FbxImport.Scene Colourless(string normal = "tex\\Hull_Normal_OpenGL.png", string rough = "tex\\Hull_Roughness.png")
        => Scene(new[] { Material(100, "Hull"), Material(101, "Paint", 0.25, 0.5, 0.75) }, new[] { Texture(60, "n", normal), Texture(61, "r", rough) },
            new[] { Link(60, 100, "NormalMap"), Link(61, 100, "ShininessExponent") });

    [Fact]
    public void A_colour_picture_beside_the_other_textures_is_used_when_the_fbx_names_none()
    {
        Write("Hull_Normal_OpenGL.png", Png(2, 2, 1)); Write("Hull_Roughness.png", Png(2, 2, 2));
        byte[] colour = Png(2, 2, 9);
        string beside = Write("Hull_Base_color.png", colour);
        Write("Paint_Base_color.png", Png(2, 2, 3));   // a material that names NO texture has nothing to look beside: left flat
        var m = FbxConvert.Read(Colourless(), out var rows, out string leave);
        Assert.Null(leave);
        Assert.Equal("beside", rows[0].FbxState); Assert.Equal(beside, rows[0].FromFbx, ignoreCase: true);
        Assert.Equal("Hull_Base_color.png - found beside the FBX's other textures", rows[0].Describe());
        Assert.Equal(new[] { "Hull_Normal_OpenGL.png", "Hull_Roughness.png" }, rows[0].OtherTextures);
        Assert.False(rows[0].NeedsPick); Assert.False(FbxConvert.WantsFolder(rows[0]));
        Assert.Equal("", rows[1].FbxState); Assert.Equal("none (a flat colour)", rows[1].Describe()); Assert.False(FbxConvert.WantsFolder(rows[1]));
        // the reader's model is Blender's: no colour texture, the flat colour - the DOOR puts the picture on
        Assert.Equal(-1, m.Materials[0].BaseColorTexture);
        var lines = FbxConvert.ApplyPicks(m, rows);
        var hull = m.Materials[0];
        Assert.Equal(colour, m.Images[m.Textures[hull.BaseColorTexture].Source].Bytes);
        Assert.Equal(new[] { 1.0, 1.0, 1.0, 1.0 }, hull.BaseColorFactor);
        Assert.Equal("OPAQUE", hull.AlphaMode);
        Assert.Equal(-1, m.Materials[1].BaseColorTexture);
        Assert.Contains("found beside its other textures", Assert.Single(lines));
        // not a pick: nothing is kept for it (it is found again), and the conversion says where it came from
        Assert.Null(FbxConvert.PicksJson(rows));
        Assert.True(FbxConvert.Convert(Colourless(), Glb, null, () => true, out _, out _, out _, out string report, _ => throw new Exception("every colour is known")));
        Assert.False(File.Exists(FbxConvert.SidecarPath(Glb)));
        Assert.Contains("Hull: Hull_Base_color.png - found beside the FBX's other textures", report);
        Assert.True(GlbReader.Read(Glb).Materials[0].BaseColorTexture >= 0);
    }

    [Fact]
    public void None_refuses_the_picture_found_beside_and_a_pick_replaces_it()
    {
        Write("Hull_Normal_OpenGL.png", Png(2, 2, 1)); Write("Hull_Roughness.png", Png(2, 2, 2)); Write("Hull_Base_color.png", Png(2, 2, 9));
        var m = FbxConvert.Read(Colourless(), out var rows, out _);
        rows[0].PickedNone = true;
        FbxConvert.ApplyPicks(m, rows);
        Assert.Equal(-1, m.Materials[0].BaseColorTexture);
        Assert.Equal(new[] { 0.8, 0.8, 0.8, 1.0 }, m.Materials[0].BaseColorFactor.Select(v => Math.Round(v, 6)).ToArray());
        Assert.Contains("\"Hull\": \"\"", FbxConvert.PicksJson(rows));
        byte[] other = Png(1, 1, 77);
        m = FbxConvert.Read(Colourless(), out rows, out _);
        rows[0].Picked = Write("mine.png", other);
        FbxConvert.ApplyPicks(m, rows);
        Assert.Equal(other, m.Images[m.Textures[m.Materials[0].BaseColorTexture].Source].Bytes);
        Assert.DoesNotContain(m.Images, i => i.Name == "Hull_Base_color");
    }

    [Theory]
    [InlineData("Sdkfz251_Base_color", "Sdkfz251")]
    [InlineData("hull-albedo", "hull")]
    [InlineData("Hull.Diffuse", "Hull")]
    [InlineData("My_Model_BaseColor", "My_Model")]
    [InlineData("Hull Colour", "Hull")]
    [InlineData("Hull_BaseColor_4K", "Hull")]  // a size or a UDIM tile at the end is set aside
    [InlineData("hull_diff_2048", "hull")]
    [InlineData("Hull_BaseColor.1001", "Hull")]
    [InlineData("Hull_Albedo_2k.1012", "Hull")]
    [InlineData("Hull_4K_Albedo", "Hull_4K")]
    [InlineData("T_Tank_BC", "T_Tank")]
    [InlineData("T_Tank_D", "T_Tank")]
    [InlineData("T_Tank_B_C", null)]           // a short code is one word
    [InlineData("Hull_Albedo_3K", null)]       // not a size
    [InlineData("Hull_Albedo_1100", null)]     // nor a tile
    [InlineData("Hull_Albedo_2K_4K", null)]
    [InlineData("Hull_4K", null)]
    [InlineData("Hull_Normal_OpenGL", null)]   // no colour word
    [InlineData("Hull_Mixed_AO", null)]
    [InlineData("HullAlbedo", null)]           // no separator before the word
    [InlineData("albedo", null)]               // nothing shared
    [InlineData("_albedo", null)]
    public void A_colour_picture_is_told_by_the_last_word_of_its_name(string stem, string shared)
        => Assert.Equal(shared, FbxConvert.ColourBase(stem, out _));

    [Fact]
    public void The_colour_picture_of_a_texture_set_is_the_one_named_as_the_set()
    {
        string For(string[] others, params string[] candidates) => FbxConvert.ColourFor(others, candidates, out _);
        var hull = new[] { "D:/t/Hull_Normal_OpenGL.png", "D:/t/Hull_Roughness.png" };
        Assert.Equal("D:/t/Hull_Base_color.png", For(hull, "D:/t/Hull_Base_color.png", "D:/t/Tracks_Base_color.png", "D:/t/Hull_Mixed_AO.png", "D:/t/Hull_Roughness.png"));
        Assert.Equal("D:/t/hull_ALBEDO.TGA", For(hull, "D:/t/hull_ALBEDO.TGA"));                  // case is ignored
        Assert.Null(For(hull, "D:/t/Hullo_Base_color.png", "D:/t/Hul_Base_color.png", "D:/t/Hull_Base_color.bmp", "D:/t/Hull_Base_color.png.txt"));
        Assert.Null(For(new[] { "Hull.png" }, "D:/t/Hull_Base_color.png"));                       // "Hull" alone is not "Hull" plus a word
        // the texture's own name must go on with a MAP word after the shared part: another set's picture is not taken
        Assert.Equal("D:/t/Wheel_Front_Albedo.png", For(new[] { "Wheel_Front_Normal.png" }, "D:/t/Wheel_Albedo.png", "D:/t/Wheel_Front_Albedo.png"));
        Assert.Null(For(new[] { "Wheel_Front_Normal.png" }, "D:/t/Wheel_Albedo.png"));
        Assert.Equal("D:/t/Wheel_Albedo.png", For(new[] { "Wheel_Normal.png" }, "D:/t/Wheel_Albedo.png", "D:/t/Wheel_Front_Albedo.png"));
        Assert.Null(For(new[] { "Material.001_Normal.png" }, "D:/t/Material_Base_color.png"));
        Assert.Null(For(new[] { "T_Tank_Body_N.png" }, "D:/t/T_Diffuse.png", "D:/t/T_Tank_Diffuse.png"));
        Assert.Equal("D:/t/T_Tank_Body_Diffuse.png", For(new[] { "T_Tank_Body_N.png" }, "D:/t/T_Diffuse.png", "D:/t/T_Tank_Body_Diffuse.png"));
        Assert.Equal("D:/t/Hull_Albedo.png", For(new[] { "Hull_NormalOpenGL.png" }, "D:/t/Hull_Albedo.png"));      // a long map word may start the next word
        Assert.Equal("D:/t/Hull_Albedo.png", For(new[] { "Hull__metallic-roughness.png" }, "D:/t/Hull_Albedo.png"));
        Assert.Null(For(new[] { "Hull_Nose_Normal.png" }, "D:/t/Hull_Albedo.png"));                               // "n" is a map word only as the whole word
        Assert.Null(For(new[] { "Wheel_R_Normal.png" }, "D:/t/Wheel_Albedo.png"));                                // ... and only as the LAST word: R is the right wheel
        Assert.Null(For(new[] { "Track_A_Normal.png" }, "D:/t/Track_Albedo.png"));
        Assert.Equal("D:/t/Wheel_R_Albedo.png", For(new[] { "Wheel_R_Normal.png" }, "D:/t/Wheel_Albedo.png", "D:/t/Wheel_R_Albedo.png"));
        Assert.Null(For(new[] { "Roof_Metal_Normal.png" }, "D:/t/Roof_Albedo.png"));
        Assert.Equal("D:/t/Roof_Metal_Albedo.png", For(new[] { "Roof_Metal_Normal.png" }, "D:/t/Roof_Albedo.png", "D:/t/Roof_Metal_Albedo.png"));
        Assert.Equal("D:/t/Hull_Albedo.png", For(new[] { "Hull_R.png" }, "D:/t/Hull_Albedo.png"));
        // one of the material's OTHER textures is never its colour, whatever its name ends in
        Assert.Equal("D:/t/Hull_Base_color.png", For(new[] { "D:/t/Hull_Normal.png", "D:/t/Hull_Specular_Color.png" }, "D:/t/Hull_Specular_Color.png", "D:/t/Hull_Base_color.png"));
        Assert.Null(For(new[] { "D:/t/Hull_Normal.png", "D:/t/Hull_Specular_Color.png" }, "D:/t/hull_specular_color.png"));
        Assert.Null(For(new[] { "D:/t/Hull_Glow_Normal.png", "D:/t/Hull_Glow_Color.png" }, "D:/t/Hull_Glow_Color.png"));   // named like a set's colour, and already another slot's picture
        Assert.Equal("D:/t/Hull_Glow_Albedo.png", For(new[] { "D:/t/Hull_Glow_Normal.png", "D:/t/Hull_Glow_Color.png" }, "D:/t/Hull_Glow_Color.png", "D:/t/Hull_Glow_Albedo.png"));
        // the shared name ends at a separator: "Hull" is not the set of "Hullmetal_Normal"
        Assert.Null(For(new[] { "Hullmetal_Normal.png" }, "D:/t/Hull_Albedo.png"));
        // a name an FBX gives may hold what a path cannot: no throw, and the others still count
        Assert.Equal("D:/t/Hull_Albedo.png", For(new[] { "Hull|Rough<.png", "tex\\Hull_Normal.png" }, "D:/t/Hull_Albedo.png"));
        // two sets, one inside the other: the longer name
        Assert.Equal("D:/t/Wheel_Front_Albedo.png", For(new[] { "Wheel_Normal.png", "Wheel_Front_Roughness.png" }, "D:/t/Wheel_Albedo.png", "D:/t/Wheel_Front_Albedo.png"));
        // one name, several pictures: the colour word's order, then the extension's, then the shallowest folder
        Assert.Equal("D:/t/Hull_Base_color.jpg", For(hull, "D:/t/Hull_Diffuse.png", "D:/t/Hull_Base_color.jpg", "D:/t/Hull_Color.png"));
        Assert.Equal("D:/t/Hull_Albedo.png", For(hull, "D:/t/Hull_Albedo.tga", "D:/t/Hull_Albedo.jpg", "D:/t/Hull_Albedo.png"));
        Assert.Equal("D:/t/Hull_Albedo.png", For(hull, "D:/t/4k/Hull_Albedo.png", "D:/t/Hull_Albedo.png", "D:/a/b/Hull_Albedo.png"));
        // two sets that are not one inside the other (a normal map shared with another model's): not told apart, by name
        Assert.Null(FbxConvert.ColourFor(new[] { "Hull_Normal.png", "Common_Roughness.png" }, new[] { "D:/t/Hull_Albedo.png", "D:/t/Common_Albedo.png" }, out string unclear));
        Assert.Equal("Common_Albedo.png, Hull_Albedo.png", unclear);
        // the same picture name at the same depth in two folders (the seller's 2K and 4K sets): the folder is the user's to say
        Assert.Null(FbxConvert.ColourFor(hull, new[] { "D:/t/Texture/Hull_Albedo.png", "D:/t/4K Texture/Hull_Albedo.png", "D:/t/Texture/Hull_Diffuse.png" }, out unclear));
        Assert.Equal("4K Texture/Hull_Albedo.png, Texture/Hull_Albedo.png", unclear);
        // two spellings in ONE folder are one set: the first by name, as before
        Assert.Equal("D:/t/Hull_BaseColor.png", FbxConvert.ColourFor(hull, new[] { "D:/t/Hull_Base_color.png", "D:/t/Hull_BaseColor.png" }, out unclear));
        Assert.Null(unclear);
    }

    [Fact]
    public void A_size_or_a_tile_at_the_end_of_a_name_is_set_aside_and_tells_two_pictures_apart()
    {
        string For(string[] others, params string[] candidates) => FbxConvert.ColourFor(others, candidates, out _);
        // the names the folder question could not find before (review of PR #425)
        Assert.Equal("D:/t/Hull_BaseColor_4K.png", For(new[] { "Hull_Normal.png" }, "D:/t/Hull_BaseColor_4K.png"));
        Assert.Equal("D:/t/hull_diff_4k.png", For(new[] { "hull_nor_gl_4k.png", "hull_rough_4k.png" }, "D:/t/hull_diff_4k.png"));
        Assert.Equal("D:/t/T_Tank_BC.png", For(new[] { "T_Tank_N.png" }, "D:/t/T_Tank_BC.png", "D:/t/T_Tank_D.png"));
        Assert.Equal("D:/t/T_Tank_D.png", For(new[] { "T_Tank_N.png" }, "D:/t/T_Tank_D.png"));
        Assert.Equal("D:/t/T_Tank_D_4K.png", For(new[] { "T_Tank_N_4K.png" }, "D:/t/T_Tank_D_4K.png"));   // N is the last word once the size is set aside
        Assert.Equal("D:/t/Hull_Color.png", For(new[] { "Hull_Normal.png" }, "D:/t/Hull_D.png", "D:/t/Hull_Color.png"));   // a full word before a short code
        Assert.Null(For(new[] { "T_Tank_Body_N.png" }, "D:/t/T_Tank_D.png"));                             // still another set
        // several sizes: the texture's own, else none, else the largest
        Assert.Equal("D:/t/Hull_Albedo_2K.png", For(new[] { "Hull_Normal_2K.png" }, "D:/t/Hull_Albedo_4K.png", "D:/t/Hull_Albedo.png", "D:/t/Hull_Albedo_2K.png"));
        Assert.Equal("D:/t/Hull_Albedo.png", For(new[] { "Hull_Normal.png" }, "D:/t/Hull_Albedo_4K.png", "D:/t/Hull_Albedo.png"));
        Assert.Equal("D:/t/Hull_Albedo.png", For(new[] { "Hull_Normal_2K.png" }, "D:/t/Hull_Albedo_4K.png", "D:/t/Hull_Albedo.png"));
        Assert.Equal("D:/t/Hull_Albedo_4096.png", For(new[] { "Hull_Normal.png" }, "D:/t/Hull_Albedo_1K.png", "D:/t/Hull_Albedo_4096.png", "D:/t/Hull_Albedo_2K.png"));
        // a tile's picture belongs to that tile's textures
        Assert.Equal("D:/t/Hull_BaseColor.1002.png", For(new[] { "Hull_Normal.1002.png" }, "D:/t/Hull_BaseColor.1001.png", "D:/t/Hull_BaseColor.png", "D:/t/Hull_BaseColor.1002.png"));
        Assert.Equal("D:/t/Hull_BaseColor_1002.png", For(new[] { "Hull_Normal_1002.png" }, "D:/t/Hull_BaseColor.png", "D:/t/Hull_BaseColor_1002.png"));   // by the rule: the path's order would give the other
        Assert.Null(For(new[] { "Hull_Normal.1002.png" }, "D:/t/Hull_BaseColor.1001.png"));
        Assert.Null(For(new[] { "Hull_Normal.png" }, "D:/t/Hull_BaseColor.1001.png"));
        Assert.Equal("D:/t/Hull_BaseColor.png", For(new[] { "Hull_Normal.1002.png" }, "D:/t/Hull_BaseColor.png"));
        var multiTile = new[] { "Hull_Normal.1001.png", "Hull_Roughness.1002.png" };
        Assert.Null(For(multiTile, "D:/t/Hull_BaseColor.1001.png", "D:/t/Hull_BaseColor.1002.png"));
        Assert.Equal("D:/t/Hull_BaseColor.png", For(multiTile, "D:/t/Hull_BaseColor.png", "D:/t/Hull_BaseColor.1001.png"));
        // one name and one size in two folders is still the user's to say
        Assert.Null(FbxConvert.ColourFor(new[] { "Hull_Normal.png" }, new[] { "D:/t/a/Hull_Albedo_4K.png", "D:/t/b/Hull_Albedo_4K.png" }, out string unclear));
        Assert.Equal("a/Hull_Albedo_4K.png, b/Hull_Albedo_4K.png", unclear);
    }

    [Fact]
    public void A_texture_folder_replaces_a_colour_found_beside_but_never_a_pick()
    {
        // the half-track's own case (user: "how to make use of the 4K Texture folder instead?"): Texture and 4K Texture
        Write("Hull_Normal_OpenGL.png", Png(2, 2, 1)); Write("Hull_Roughness.png", Png(2, 2, 2));
        string beside = Write("Hull_Base_color.png", Png(2, 2, 3));
        string big = Path.Combine(dir, "4K"); Directory.CreateDirectory(big);
        byte[] large = Png(4, 4, 9); File.WriteAllBytes(Path.Combine(big, "Hull_Base_color.png"), large);
        string largePath = Path.Combine(big, "Hull_Base_color.png").Replace('\\', '/');
        FbxConvert.Read(Colourless(), out var rows, out _);
        Assert.Equal("beside", rows[0].FbxState);
        // the same folder, one without a picture for it, and the parent of both: the found one stays, and the line says why
        Assert.Equal("Hull: keeps Hull_Base_color.png, found beside its other textures (the same file)", Assert.Single(FbxConvert.PickFromFolder(rows, Path.GetDirectoryName(beside))));
        string empty = Path.Combine(dir, "empty"); Directory.CreateDirectory(empty);
        Assert.Contains("(no colour picture for it here)", Assert.Single(FbxConvert.PickFromFolder(rows, empty)));
        Assert.Contains("(not told apart here: 4K/Hull_Base_color.png, tex/Hull_Base_color.png)", Assert.Single(FbxConvert.PickFromFolder(rows, dir)));
        Assert.Equal("", rows[0].Picked);
        // the 4K folder: its picture is the material's, and is kept like any pick
        Assert.Contains(" -> " + largePath, Assert.Single(FbxConvert.PickFromFolder(rows, big)));
        Assert.Equal(largePath, rows[0].Picked);
        Assert.True(FbxConvert.Convert(Colourless(), Glb, rows, () => true, out rows, out _, out _, out _));
        var glb = GlbReader.Read(Glb);
        Assert.Equal(large, glb.Images[glb.Textures[glb.Materials[0].BaseColorTexture].Source].Bytes);
        Assert.Contains(largePath, File.ReadAllText(FbxConvert.SidecarPath(Glb)));
        // a pick, and None, are the user's: another folder leaves them and the line says how to take them back
        Assert.Equal("no texture is missing, and 1 material keeps its pick (FBX in a row takes a pick back)", Assert.Single(FbxConvert.PickFromFolder(rows, Path.GetDirectoryName(beside))));
        Assert.Equal(largePath, rows[0].Picked);
        rows[0].Picked = ""; rows[0].PickedNone = true;
        FbxConvert.PickFromFolder(rows, big);
        Assert.Equal("", rows[0].Picked); Assert.True(rows[0].PickedNone);
    }

    [Fact]
    public void A_texture_folder_never_costs_a_found_colour_the_opacity_it_goes_under()
    {
        Write("Decal_Opacity.png", Png(2, 2, 40)); Write("Decal_Base_color.png", Png(2, 2, 9));
        FbxConvert.Read(Decal(), out var rows, out _);
        Assert.Equal("beside", rows[0].FbxState);
        string other = Path.Combine(dir, "other"); Directory.CreateDirectory(other);
        File.WriteAllBytes(Path.Combine(other, "Decal_Base_color.png"), Png(7, 5, 9));   // not the opacity's size
        string line = Assert.Single(FbxConvert.PickFromFolder(rows, other));
        Assert.Contains(": keeps Decal_Base_color.png", line); Assert.Contains("it is 7 x 5 and the FBX's opacity picture", line);
        Assert.Equal("", rows[0].Picked);
        // the next candidate that does go under it is taken
        // A folder match preserves the FBX's alpha even when the new file has its own, including on reopen.
        string replacement = Path.Combine(other, "Decal_Albedo.png");
        File.WriteAllBytes(replacement, PngCodec.Encode(2, 2, Enumerable.Repeat((byte)100, 16).ToArray(), true));
        FbxConvert.PickFromFolder(rows, other);
        Assert.EndsWith("/other/Decal_Albedo.png", rows[0].Picked);
        byte[] opacity = Alpha(FbxConvert.Read(Decal(), out _, out _), 0);
        Assert.True(FbxConvert.Convert(Decal(), Glb, rows, () => true, out rows, out _, out _, out _));
        Assert.Equal(opacity, Alpha(GlbReader.Read(Glb), 0));
        Assert.True(FbxConvert.Convert(Decal(), Glb, null, null, out rows, out bool unchanged, out _, out _));
        Assert.True(unchanged);
        Assert.True(rows[0].PickedFromFolder);
        File.WriteAllBytes(replacement, Png(4, 4, 9));
        Assert.True(FbxConvert.Convert(Decal(), Glb, null, () => true, out rows, out _, out _, out string report));
        Assert.Contains("IGNORED a kept pick", report);
        Assert.Equal("beside", rows[0].FbxState);
        Assert.Equal(opacity, Alpha(GlbReader.Read(Glb), 0));
    }

    [Fact]
    public void Two_colour_pictures_that_are_not_told_apart_are_named_in_the_row_and_none_is_used()
    {
        Write("Hull_Normal.png", Png(2, 2, 1)); Write("Common_Roughness.png", Png(2, 2, 2)); Write("Hull_Albedo.png", Png(2, 2, 3)); Write("Common_Albedo.png", Png(2, 2, 4));
        var m = FbxConvert.Read(Colourless("tex\\Hull_Normal.png", "tex\\Common_Roughness.png"), out var rows, out _);
        Assert.Equal("", rows[0].FbxState); Assert.Equal("", rows[0].FromFbx);
        Assert.Contains("Common_Albedo.png, Hull_Albedo.png", rows[0].Describe()); Assert.Contains("pick one", rows[0].Describe());
        Assert.True(FbxConvert.WantsFolder(rows[0]));
        Assert.Empty(FbxConvert.ApplyPicks(m, rows));
        Assert.Equal(-1, m.Materials[0].BaseColorTexture);
        // Texture folder… settles it: the same two in the folder are still not told apart, a folder with one is taken
        Assert.Contains("is not told apart", Assert.Single(FbxConvert.PickFromFolder(rows, Path.Combine(dir, "tex"))));
        string one = Path.Combine(dir, "one"); Directory.CreateDirectory(one); File.WriteAllBytes(Path.Combine(one, "Hull_Albedo.png"), Png(2, 2, 3));
        Assert.True(FbxConvert.Convert(Colourless("tex\\Hull_Normal.png", "tex\\Common_Roughness.png"), Glb, null, () => true,
            out rows, out _, out _, out _, unknown => FbxConvert.PickFromFolder(unknown, one)));
        Assert.EndsWith("/one/Hull_Albedo.png", rows[0].Picked);
    }

    [Fact]
    public void A_damaged_picture_found_beside_never_fails_the_conversion()
    {
        Write("Hull_Normal_OpenGL.png", Png(2, 2, 1)); Write("Hull_Roughness.png", Png(2, 2, 2));
        Write("Hull_Base_color.png", Png(2, 2, 9).Take(20).ToArray());   // a PNG signature and little else
        var m = FbxConvert.Read(Colourless(), out var rows, out _);
        Assert.Equal("", rows[0].FbxState);
        Assert.True(FbxConvert.WantsFolder(rows[0]));
        Assert.Empty(FbxConvert.ApplyPicks(m, rows));
        Assert.Equal(-1, m.Materials[0].BaseColorTexture);
        Assert.All(rows.Where(r => r.Material == "Hull"), r => Assert.Equal("", r.FbxState));   // its part row too
        Assert.Contains("Hull_Base_color.png", rows[0].Describe());
        Assert.Contains("damaged PNG", rows[0].Describe());
        Assert.True(FbxConvert.Convert(Colourless(), Glb, null, () => true, out _, out _, out _, out string report));
        // said once, by the row (the dialog lists such rows): not a second time as a warning line
        Assert.Contains("Hull: none (a flat colour;", report);
        Assert.Contains("Hull_Base_color.png", report);
        Assert.DoesNotContain("WARNING", report); Assert.DoesNotContain("NOT USED", report);
    }

    [Fact]
    public void A_damaged_beside_candidate_neither_hides_a_valid_one_nor_creates_a_tie()
    {
        Write("Hull_Normal_OpenGL.png", Png(2, 2, 1));
        Write("Common_Roughness.png", Png(2, 2, 2));
        Write("Hull_Base_color.png", Png(2, 2, 3).Take(20).ToArray());
        Write("Common_Albedo.png", Png(2, 2, 4).Take(20).ToArray());
        string valid = Write("Hull_Diffuse.png", Png(2, 2, 5));
        var m = FbxConvert.Read(Colourless("tex\\Hull_Normal_OpenGL.png", "tex\\Common_Roughness.png"), out var rows, out _);
        Assert.Equal(valid, rows[0].FromFbx, ignoreCase: true);
        FbxConvert.ApplyPicks(m, rows);
        Assert.Equal(File.ReadAllBytes(valid), m.Images[m.Textures[m.Materials[0].BaseColorTexture].Source].Bytes);
    }

    [Fact]
    public void A_kept_pick_gone_stale_on_a_found_row_leaves_the_found_picture_on()
    {
        Write("Hull_Normal_OpenGL.png", Png(2, 2, 1)); Write("Hull_Roughness.png", Png(2, 2, 2));
        byte[] colour = Png(2, 2, 9); Write("Hull_Base_color.png", colour);
        File.WriteAllText(FbxConvert.SidecarPath(Glb), "{\"version\":1,\"textures\":{\"Hull\":\"C:/nowhere/gone.png\"}}");
        Assert.True(FbxConvert.Convert(Colourless(), Glb, null, () => true, out var rows, out _, out _, out string report));
        Assert.Contains("IGNORED a kept pick", report); Assert.Contains("Hull: Hull_Base_color.png - found beside the FBX's other textures", report);
        // what the report says is what the copy holds
        var written = GlbReader.Read(Glb);
        Assert.Equal(colour, written.Images[written.Textures[written.Materials[0].BaseColorTexture].Source].Bytes);
        Assert.Equal("", rows[0].Picked); Assert.False(File.Exists(FbxConvert.SidecarPath(Glb)));
        Assert.True(FbxConvert.Convert(Colourless(), Glb, null, () => throw new Exception("the same bytes"), out _, out bool unchanged, out _, out _));
        Assert.True(unchanged);
    }

    [Fact]
    public void A_texture_name_a_path_cannot_hold_does_not_fail_the_read()
    {
        Write("Hull_Normal_OpenGL.png", Png(2, 2, 1)); string beside = Write("Hull_Base_color.png", Png(2, 2, 9));
        FbxConvert.Read(Colourless("tex\\Hull_Normal_OpenGL.png", "tex\\Hull|Rough<.png"), out var rows, out string leave);
        Assert.Null(leave);
        Assert.Equal("beside", rows[0].FbxState); Assert.Equal(beside, rows[0].FromFbx, ignoreCase: true);
        Assert.Contains("Hull|Rough<.png", rows[0].OtherTextures);
    }

    /// <summary>A material whose only texture from the FBX is its opacity (the half-track's Decal).</summary>
    FbxImport.Scene Decal() => Scene(new[] { Material(100, "Decal") }, new[] { Texture(60, "o", "tex\\Decal_Opacity.png") }, new[] { Link(60, 100, "TransparentColor") });
    static byte[] Alpha(HafModel m, int material) => PngCodec.Decode(m.Images[m.Textures[m.Materials[material].BaseColorTexture].Source].Bytes, out _, out _).Where((v, i) => i % 4 == 3).ToArray();
    static byte[] Rgb(HafModel m, int material) => PngCodec.Decode(m.Images[m.Textures[m.Materials[material].BaseColorTexture].Source].Bytes, out _, out _).Where((v, i) => i % 4 != 3).ToArray();

    [Fact]
    public void A_colour_goes_under_the_opacity_picture_the_fbx_gives_found_or_picked()
    {
        Write("Decal_Opacity.png", Png(2, 2, 40));
        byte[] colour = Png(2, 2, 9);
        string beside = Write("Decal_Base_color.png", colour);
        var m = FbxConvert.Read(Decal(), out var rows, out _);
        Assert.Equal("BLEND", m.Materials[0].AlphaMode);
        byte[] opacity = Alpha(m, 0);
        Assert.Contains(opacity, a => a != 255);   // the written texture is there for its alpha
        Assert.Equal("beside", rows[0].FbxState);
        var lines = FbxConvert.ApplyPicks(m, rows);
        Assert.Contains("under the FBX's opacity picture", Assert.Single(lines));
        Assert.Equal("BLEND", m.Materials[0].AlphaMode);
        Assert.Equal(opacity, Alpha(m, 0));
        Assert.Equal(PngCodec.Decode(colour, out _, out _).Where((v, i) => i % 4 != 3).ToArray(), Rgb(m, 0));
        Assert.Equal(new[] { 1.0, 1.0, 1.0, 1.0 }, m.Materials[0].BaseColorFactor);   // was the flat grey: it would darken the picture
        Assert.Single(m.Images);   // the opacity-only picture is left out
        // the same file PICKED: the same texture
        var picked = FbxConvert.Read(Decal(), out rows, out _);
        rows[0].Picked = beside;
        FbxConvert.ApplyPicks(picked, rows);
        Assert.Equal(m.Images[0].Bytes, picked.Images[0].Bytes); Assert.Equal("BLEND", picked.Materials[0].AlphaMode);
        // a part's own colour goes under the same opacity
        var part = FbxConvert.Read(Decal(), out rows, out _);
        var partRow = rows.Single(r => r.Part == "Obj0");
        partRow.Picked = Write("other.png", Png(2, 2, 70));
        FbxConvert.ApplyPicks(part, rows);
        var own = part.Materials.FindIndex(x => x.Name == "Decal @ Obj0");
        Assert.Equal(opacity, Alpha(part, own)); Assert.Equal("BLEND", part.Materials[own].AlphaMode);
        // a picture with an alpha of its own replaces both, as before
        var rgba = new byte[16]; for (int i = 0; i < 16; i++) rgba[i] = (byte)(i % 4 == 3 ? 100 : 50);
        var see = FbxConvert.Read(Decal(), out rows, out _);
        rows[0].Picked = Write("rgba.png", PngCodec.Encode(2, 2, rgba, true));
        FbxConvert.ApplyPicks(see, rows);
        Assert.All(Alpha(see, 0), a => Assert.Equal(100, a));
        // ... a picture FOUND never does: the FBX names the opacity, nobody chose the picture's own alpha
        Write("Decal_Base_color.png", PngCodec.Encode(2, 2, rgba, true));
        var foundAlpha = FbxConvert.Read(Decal(), out rows, out _);
        Assert.Equal("beside", rows[0].FbxState);
        FbxConvert.ApplyPicks(foundAlpha, rows);
        Assert.Equal(opacity, Alpha(foundAlpha, 0)); Assert.All(Rgb(foundAlpha, 0), v => Assert.Equal(50, v));
    }

    [Fact]
    public void None_is_no_colour_texture_and_leaves_the_opacity_the_fbx_gives()
    {
        Write("Decal_Opacity.png", Png(2, 2, 40)); Write("Decal_Base_color.png", Png(2, 2, 9));
        var asGiven = FbxConvert.Read(Decal(), out _, out _);
        byte[] opacity = Alpha(asGiven, 0); byte[] white = Rgb(asGiven, 0);
        // None on the material: exactly what the FBX gives - the flat colour under its opacity, not an opaque grey
        var m = FbxConvert.Read(Decal(), out var rows, out _);
        rows[0].PickedNone = true;
        var lines = FbxConvert.ApplyPicks(m, rows);
        Assert.Contains("the FBX's opacity picture stays", Assert.Single(lines));
        Assert.Equal("BLEND", m.Materials[0].AlphaMode); Assert.Equal(opacity, Alpha(m, 0)); Assert.Equal(white, Rgb(m, 0));
        Assert.Equal(asGiven.Materials[0].BaseColorFactor, m.Materials[0].BaseColorFactor);
        Assert.Equal(asGiven.Images[0].Bytes, Assert.Single(m.Images).Bytes);
        // None on a PART of a material that got its colour: that part alone is back to the flat colour under the opacity
        var part = FbxConvert.Read(Decal(), out rows, out _);
        rows.Single(r => r.Part == "Obj0").PickedNone = true;
        FbxConvert.ApplyPicks(part, rows);
        int own = part.Materials.FindIndex(x => x.Name == "Decal @ Obj0");
        Assert.Equal("BLEND", part.Materials[own].AlphaMode); Assert.Equal(opacity, Alpha(part, own)); Assert.Equal(white, Rgb(part, own));
        Assert.Equal(asGiven.Materials[0].BaseColorFactor, part.Materials[own].BaseColorFactor);
    }

    /// <summary>A 16-bit RGB PNG, black (its pixels are not decoded here): IHDR, one stored-deflate IDAT, IEND.</summary>
    static byte[] Png16(int w, int h, bool alpha = false)
    {
        byte[] Chunk(string type, byte[] data)
        {
            var body = System.Text.Encoding.ASCII.GetBytes(type).Concat(data).ToArray();
            uint crc = ~PngCodec.Crc32(body, 0, body.Length, 0xFFFFFFFFu, false);
            return new[] { (byte)(data.Length >> 24), (byte)(data.Length >> 16), (byte)(data.Length >> 8), (byte)data.Length }.Concat(body)
                .Concat(new[] { (byte)(crc >> 24), (byte)(crc >> 16), (byte)(crc >> 8), (byte)crc }).ToArray();
        }
        var raw = new byte[h * (1 + w * (alpha ? 8 : 6))];
        for (int i = 0; i < raw.Length; i++) if (i % (1 + w * (alpha ? 8 : 6)) != 0) raw[i] = 255;   // white, and opaque where there is an alpha
        uint adler = PngCodec.Adler32(raw, false);
        var z = new List<byte> { 0x78, 0x01, 0x01, (byte)raw.Length, (byte)(raw.Length >> 8), (byte)~raw.Length, (byte)(~raw.Length >> 8) };
        z.AddRange(raw); z.AddRange(new[] { (byte)(adler >> 24), (byte)(adler >> 16), (byte)(adler >> 8), (byte)adler });
        var ihdr = new byte[] { (byte)(w >> 24), (byte)(w >> 16), (byte)(w >> 8), (byte)w, (byte)(h >> 24), (byte)(h >> 16), (byte)(h >> 8), (byte)h, 16, (byte)(alpha ? 6 : 2), 0, 0, 0 };
        return new byte[] { 0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A }.Concat(Chunk("IHDR", ihdr)).Concat(Chunk("IDAT", z.ToArray())).Concat(Chunk("IEND", new byte[0])).ToArray();
    }

    [Fact]
    public void A_colour_that_cannot_go_under_the_opacity_is_not_used_by_itself_and_a_pick_of_it_says_what_is_lost()
    {
        Write("Decal_Opacity.png", Png(2, 2, 40));
        string big = Write("Decal_Base_color.png", Png(4, 4, 9));
        var m = FbxConvert.Read(Decal(), out var rows, out _);
        Assert.Equal("", rows[0].FbxState);
        Assert.Contains("it is 4 x 4 and the FBX's opacity picture 2 x 2", rows[0].Describe());
        Assert.True(FbxConvert.WantsFolder(rows[0]));
        Assert.Empty(FbxConvert.ApplyPicks(m, rows));
        Assert.Equal("BLEND", m.Materials[0].AlphaMode);   // as the FBX gives it
        rows[0].Picked = big;
        var lines = FbxConvert.ApplyPicks(m, rows);
        Assert.Equal(2, lines.Count);
        Assert.Contains("the FBX's opacity picture is dropped", lines[0]);
        Assert.StartsWith("WARNING: Decal: Decal_Base_color.png cannot go under the opacity picture the FBX gives the material (", lines[1]); Assert.Contains("4 x 4", lines[1]);
        Assert.Equal("OPAQUE", m.Materials[0].AlphaMode);
        Assert.Equal(new[] { 1.0, 1.0, 1.0, 1.0 }, m.Materials[0].BaseColorFactor);
        // the conversion's report carries the warning as a line of its own (the dialog shows those)
        var picks = rows.Select(r => new FbxTextureRow { Material = r.Material, Part = r.Part }).ToList();
        picks[0].Picked = big;
        Assert.True(FbxConvert.Convert(Decal(), Glb, picks, () => true, out _, out _, out _, out string report));
        Assert.Contains("\nWARNING: Decal: Decal_Base_color.png cannot go under", report.Replace("\r\n", "\n"));
        // a 16-bit PNG has no decoder here either: not used by itself; picked, it is opaque and said - not a BLEND without its opacity
        File.Delete(big);
        string deep = Write("Decal_Base_color.png", Png16(2, 2));
        Assert.NotNull(PngCodec.ReadInfo(File.ReadAllBytes(deep))); Assert.Equal(16, PngCodec.ReadInfo(File.ReadAllBytes(deep)).BitDepth);
        var m16 = FbxConvert.Read(Decal(), out rows, out _);
        Assert.Equal("", rows[0].FbxState); Assert.Contains("a 16-bit or interlaced PNG cannot be combined", rows[0].Describe());
        rows[0].Picked = deep;
        lines = FbxConvert.ApplyPicks(m16, rows);
        Assert.Equal("OPAQUE", m16.Materials[0].AlphaMode); Assert.Contains(lines, l => l.StartsWith("WARNING: Decal: Decal_Base_color.png cannot go under"));
        File.Delete(deep);
        // ... and one WITH an alpha channel, which cannot be read either: it replaces the opacity as any picture with its own
        // alpha does, and that is said - whether it is see-through at all is not known here
        var m16a = FbxConvert.Read(Decal(), out rows, out _);
        rows[0].Picked = Write("mine16.png", Png16(2, 2, alpha: true));
        lines = FbxConvert.ApplyPicks(m16a, rows);
        Assert.Equal("BLEND", m16a.Materials[0].AlphaMode);
        Assert.Contains(lines, l => l.StartsWith("WARNING: Decal: mine16.png has an alpha channel this reader cannot read"));
        // a PART's colour goes under the opacity even when its material's row lost it
        var part = FbxConvert.Read(Decal(), out rows, out _);
        byte[] opacity = Alpha(part, 0);
        rows[0].Picked = Write("big.png", Png(4, 4, 9));
        rows.Single(r => r.Part == "Obj0").Picked = Write("fits.png", Png(2, 2, 70));
        lines = FbxConvert.ApplyPicks(part, rows);
        int own = part.Materials.FindIndex(x => x.Name == "Decal @ Obj0");
        Assert.Equal("BLEND", part.Materials[own].AlphaMode); Assert.Equal(opacity, Alpha(part, own));
        Assert.Contains(lines, l => l.StartsWith("Decal on Obj0: fits.png") && l.Contains("under the FBX's opacity picture"));
        File.Delete(Path.Combine(dir, "tex", "big.png")); File.Delete(Path.Combine(dir, "tex", "fits.png")); File.Delete(Path.Combine(dir, "tex", "mine16.png"));
        // a JPEG has no decoder here: the same answer, from its first bytes
        Write("Decal_Base_color.jpg", new byte[] { 0xFF, 0xD8, 0xFF, 0xE0, 0, 16, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0 });
        FbxConvert.Read(Decal(), out rows, out _);
        Assert.Equal("", rows[0].FbxState); Assert.Contains("a JPEG cannot be combined", rows[0].Describe());
    }

    [Fact]
    public void Replacing_a_found_colour_with_an_incompatible_file_keeps_the_original_opacity()
    {
        Write("Decal_Opacity.png", Png(2, 2, 40));
        string colour = Write("Decal_Base_color.tga", Tga24(2, 2, SomeRgb(2, 2, 9)));
        var m = FbxConvert.Read(Decal(), out var rows, out _);
        Assert.Equal("beside", rows[0].FbxState);
        byte[] opacity = Alpha(m, 0);
        File.WriteAllBytes(colour, Tga24(4, 4, SomeRgb(4, 4, 9)));
        Assert.Contains("4 x 4", Assert.Single(FbxConvert.ApplyPicks(m, rows)));
        Assert.Equal("", rows[0].FbxState);
        Assert.Equal("BLEND", m.Materials[0].AlphaMode);
        Assert.Equal(opacity, Alpha(m, 0));
    }

    // ---- "Where are the textures?": the first conversion of a file whose colour textures are not all known ----------

    [Fact]
    public void The_first_conversion_asks_where_the_textures_are_when_a_colour_is_not_known()
    {
        // the FBX names a normal map that is not where it says, and no colour: the seller's folder holds both. That folder
        // is NOT under the FBX's own: there the reader finds the normal map by its name, and the colour beside it
        string outside = dir + "-shop", shop = Path.Combine(outside, "maps"); Directory.CreateDirectory(shop);
        try
        {
        File.WriteAllBytes(Path.Combine(shop, "Hull_Normal_OpenGL.png"), Png(2, 2, 1));
        byte[] colour = Png(2, 2, 9);
        File.WriteAllBytes(Path.Combine(shop, "Hull_Base_color.png"), colour);
        File.WriteAllBytes(Path.Combine(shop, "Tracks_Base_color.png"), Png(2, 2, 5));
        FbxImport.Scene S() => Scene(new[] { Material(100, "Hull"), Material(101, "Paint") }, new[] { Texture(60, "n", "gone\\Hull_Normal_OpenGL.png") }, new[] { Link(60, 100, "NormalMap") });
        FbxConvert.Read(S(), out var first, out _);
        Assert.Equal("", first[0].FbxState); Assert.Equal(new[] { "Hull_Normal_OpenGL.png" }, first[0].OtherTextures);
        Assert.True(FbxConvert.WantsFolder(first[0])); Assert.False(FbxConvert.WantsFolder(first[1]));
        Assert.All(first.Where(r => r.Part.Length > 0), r => Assert.False(FbxConvert.WantsFolder(r)));
        int asked = 0; List<string> lines = null;
        Assert.True(FbxConvert.Convert(S(), Glb, null, () => true, out var rows, out _, out _, out string report,
            unknown => { asked++; Assert.False(File.Exists(Glb)); lines = FbxConvert.PickFromFolder(unknown, outside); }));
        Assert.Equal(1, asked);
        Assert.Contains("Hull: a colour picture named like Hull_Normal_OpenGL.png -> ", Assert.Single(lines));
        Assert.EndsWith("-shop/maps/Hull_Base_color.png", rows[0].Picked);
        Assert.Contains("Hull_Base_color.png - your choice", report);
        Assert.Contains("Hull_Base_color.png", File.ReadAllText(FbxConvert.SidecarPath(Glb)));   // kept: it is not asked again
        var written = GlbReader.Read(Glb);
        Assert.Equal(colour, written.Images[written.Textures[written.Materials[0].BaseColorTexture].Source].Bytes);
        // the copy is there now: picking the .fbx again asks nothing, even with the pick taken back
        File.Delete(FbxConvert.SidecarPath(Glb));
        Assert.True(FbxConvert.Convert(S(), Glb, null, () => true, out rows, out _, out _, out _, _ => asked++));
        Assert.Equal(1, asked); Assert.True(FbxConvert.WantsFolder(rows[0]));
        }
        finally { try { Directory.Delete(outside, true); } catch { } }
    }

    [Fact]
    public void The_question_is_for_a_first_conversion_with_an_unknown_colour_only()
    {
        Write("hull.tga", Tga24(2, 2, SomeRgb(2, 2, 1)));
        int asked = 0;
        // every colour known (a found texture, a flat colour that names no texture): nothing to ask
        Assert.True(FbxConvert.Convert(Boat(), Glb, null, () => true, out _, out _, out _, out _, _ => asked++));
        Assert.Equal(0, asked);
        File.Delete(Glb);
        // a texture the FBX names and that is not there: asked - and a skipped question converts as before
        FbxImport.Scene Missing() => Scene(new[] { Material(100, "Hull") }, new[] { Texture(60, "hull", "tex\\gone.png") }, new[] { Link(60, 100, "DiffuseColor") });
        Assert.True(FbxConvert.Convert(Missing(), Glb, null, () => true, out var rows, out _, out _, out string report, _ => asked++));
        Assert.Equal(1, asked); Assert.True(File.Exists(Glb)); Assert.Contains("MISSING", report); Assert.False(File.Exists(FbxConvert.SidecarPath(Glb)));
        File.Delete(Glb);
        // picks handed in (Re-convert) and kept picks that settle every row: the user has answered already
        var picks = rows.Select(r => new FbxTextureRow { Material = r.Material, Part = r.Part }).ToList();
        picks[0].PickedNone = true;
        Assert.True(FbxConvert.Convert(Missing(), Glb, picks, () => true, out _, out _, out _, out _, _ => asked++));
        File.Delete(Glb);
        Assert.True(File.Exists(FbxConvert.SidecarPath(Glb)));
        Assert.True(FbxConvert.Convert(Missing(), Glb, null, () => true, out _, out _, out _, out _, _ => asked++));
        Assert.Equal(1, asked);
        File.Delete(Glb);
        File.WriteAllText(FbxConvert.SidecarPath(Glb), "{\"version\":1,\"textures\":{\"Hull\":\"nowhere/gone.png\"}}");
        Assert.True(FbxConvert.Convert(Missing(), Glb, null, () => true, out rows, out _, out _, out report, unknown =>
        {
            asked++;
            Assert.True(FbxConvert.WantsFolder(unknown[0]));
        }));
        Assert.Equal(2, asked);
        Assert.Contains("IGNORED a kept pick", report);
    }

    [Fact]
    public void A_texture_folder_gives_a_colourless_material_the_picture_named_as_its_other_textures()
    {
        string folder = Path.Combine(dir, "shop"); Directory.CreateDirectory(Path.Combine(folder, "4k"));
        File.WriteAllBytes(Path.Combine(folder, "4k", "Hull_Base_color.png"), Png(2, 2, 1));
        File.WriteAllBytes(Path.Combine(folder, "Hull_Base_color.png"), Png(2, 2, 2).Take(20).ToArray());   // damaged: it must not hide the next one
        File.WriteAllBytes(Path.Combine(folder, "Deck_Albedo.png"), Png(2, 2, 3)); File.WriteAllBytes(Path.Combine(folder, "Common_Albedo.png"), Png(2, 2, 4));
        var rows = new List<FbxTextureRow>
        {
            new FbxTextureRow { Material = "Hull", HasUv = true, OtherTextures = new[] { "Hull_Normal.png" } },
            new FbxTextureRow { Material = "Deck", HasUv = true, OtherTextures = new[] { "Deck_Normal.png", "Common_Roughness.png" } },   // two sets: not told apart
            new FbxTextureRow { Material = "Mast", HasUv = true, OtherTextures = new[] { "Mast_Normal.png" } },                          // nothing named like it
            new FbxTextureRow { Material = "Flat", HasUv = true },                                                                       // names no texture: left
            new FbxTextureRow { Material = "Bare", HasUv = false, OtherTextures = new[] { "Hull_Normal.png" } },                         // no UVs: left
            new FbxTextureRow { Material = "Mine", HasUv = true, OtherTextures = new[] { "Hull_Normal.png" }, PickedNone = true },       // the user's: left
            new FbxTextureRow { Material = "Known", HasUv = true, OtherTextures = new[] { "Other_Normal.png" }, BesideNote = "known, not used" },
            new FbxTextureRow { Material = "Old", HasUv = true, OtherTextures = null },                                                 // a row kept from before the field existed
            new FbxTextureRow { Part = "Obj0", Material = "Hull", HasUv = true, OtherTextures = new[] { "Hull_Normal.png" } },           // a part row follows its material
        };
        var lines = FbxConvert.PickFromFolder(rows, folder);
        Assert.Equal(Path.Combine(folder, "4k", "Hull_Base_color.png").Replace('\\', '/'), rows[0].Picked);
        Assert.All(rows.Skip(1), r => Assert.Equal("", r.Picked));
        Assert.Equal(4, lines.Count);
        Assert.Contains(lines, l => l.StartsWith("Deck: ") && l.Contains("is not told apart (Common_Albedo.png, Deck_Albedo.png)"));
        Assert.Contains(lines, l => l == "Mast: a colour picture named like Mast_Normal.png not found");
        // the same picture in two folders of one depth (the seller's 2K and 4K sets): not chosen for the user
        Directory.CreateDirectory(Path.Combine(folder, "2k")); File.WriteAllBytes(Path.Combine(folder, "2k", "Hull_Base_color.png"), Png(2, 2, 6));
        rows[0].Picked = "";
        lines = FbxConvert.PickFromFolder(rows, folder);
        Assert.Equal("", rows[0].Picked);
        Assert.Contains(lines, l => l.StartsWith("Hull: ") && l.Contains("is not told apart (2k/Hull_Base_color.png, 4k/Hull_Base_color.png)"));
        Assert.Equal(Path.Combine(folder, "4k", "Hull_Base_color.png").Replace('\\', '/'), Pick(Path.Combine(folder, "4k")));   // the folder itself says which
        // a texture missing by its name and a colourless material in one search
        string Pick(string where) { rows[0].Picked = ""; FbxConvert.PickFromFolder(rows, where); return rows[0].Picked; }
        var both = new List<FbxTextureRow>
        {
            new FbxTextureRow { Material = "Deck", FromFbx = "C:/seller/Deck_Albedo.png", FbxState = "missing", HasUv = true },
            new FbxTextureRow { Material = "Mast", HasUv = true, OtherTextures = new[] { "Common_Normal.png" } },
        };
        lines = FbxConvert.PickFromFolder(both, folder);
        Assert.EndsWith("/Deck_Albedo.png", both[0].Picked); Assert.EndsWith("/Common_Albedo.png", both[1].Picked); Assert.Equal(2, lines.Count);
        both[0].Picked = both[1].Picked = "";
        both[1].OtherTextures = new[] { "Deck_Normal.png" };
        FbxConvert.PickFromFolder(both, folder);
        Assert.Equal(both[0].Picked, both[1].Picked);
        Assert.EndsWith("/Deck_Albedo.png", both[1].Picked);
        // a name the FBX gives that a path cannot hold: looked for by its text, not found, nothing thrown (the search runs
        // inside the first conversion now)
        var odd = new List<FbxTextureRow> { new FbxTextureRow { Material = "Odd", FromFbx = "tex/Hu|ll<.png", FbxState = "missing", HasUv = true } };
        Assert.Equal("Odd: Hu|ll<.png not found", Assert.Single(FbxConvert.PickFromFolder(odd, folder)));
        // a damaged twin in the folder next door does not make two of one that can be read
        string twins = Path.Combine(dir, "twins"); Directory.CreateDirectory(Path.Combine(twins, "a")); Directory.CreateDirectory(Path.Combine(twins, "b"));
        File.WriteAllBytes(Path.Combine(twins, "a", "Hull_Base_color.png"), Png(2, 2, 2).Take(20).ToArray()); File.WriteAllBytes(Path.Combine(twins, "b", "Hull_Base_color.png"), Png(2, 2, 2));
        Assert.Equal(Path.Combine(twins, "b", "Hull_Base_color.png").Replace('\\', '/'), Pick(twins));
    }


    [Fact]
    public void A_capped_folder_search_does_not_guess_at_the_colour()
    {
        Write("Hull_Albedo.png", Png(2, 2, 1));
        string folder = Path.Combine(dir, "tex");
        Directory.CreateDirectory(Path.Combine(folder, "other"));
        var row = new FbxTextureRow { Material = "Hull", HasUv = true, OtherTextures = new[] { "Hull_Normal.png" } };
        Assert.Contains("the search stopped", Assert.Single(FbxConvert.PickFromFolder(new[] { row }, folder, 3)));
        Assert.Empty(row.Picked);
        FbxConvert.PickFromFolder(new[] { row }, folder, 4);
        Assert.EndsWith("/Hull_Albedo.png", row.Picked);
    }

    // ---- the copy and the picks beside it ------------------------------------------------------------------------------

    FbxImport.Scene Boat() => Scene(new[] { Material(100, "Hull"), Material(101, "Deck", 0.3, 0.3, 0.3) },
        new[] { Texture(60, "hull", "tex\\hull.tga") }, new[] { Link(60, 100, "DiffuseColor") });

    [Fact]
    public void Picks_are_kept_beside_the_copy_and_a_second_pick_of_the_fbx_changes_nothing()
    {
        Write("hull.tga", Tga24(2, 2, SomeRgb(2, 2, 1)));
        string deck = Write("deck.png", Png(2, 2, 4));
        // first conversion: no picks, no sidecar
        Assert.True(FbxConvert.Convert(Boat(), Glb, null, () => throw new Exception("nothing to replace"), out var rows, out bool unchanged, out string leave, out string report));
        Assert.Null(leave); Assert.False(unchanged); Assert.True(File.Exists(Glb));
        Assert.False(File.Exists(FbxConvert.SidecarPath(Glb)));
        Assert.Contains("hull.tga - from the FBX", report);
        // the user picks a texture for the deck: the copy is replaced (asked), the pick kept beside it
        var picks = rows.Select(r => new FbxTextureRow { Material = r.Material }).ToList();
        picks[1].Picked = deck;
        int asked = 0;
        Assert.True(FbxConvert.Convert(Boat(), Glb, picks, () => { asked++; return true; }, out rows, out unchanged, out _, out report));
        Assert.Equal(1, asked); Assert.False(unchanged);
        string sidecar = File.ReadAllText(FbxConvert.SidecarPath(Glb));
        Assert.Contains("\"Deck\"", sidecar); Assert.DoesNotContain("\"Hull\"", sidecar);
        Assert.Contains("deck.png - your choice", report);
        var written = File.ReadAllBytes(Glb); var stamp = File.GetLastWriteTimeUtc(Glb);
        // picking the same .fbx again (no picks handed in): the sidecar's picks give the same bytes, nothing is asked or written
        Assert.True(FbxConvert.Convert(Boat(), Glb, null, () => { asked++; return true; }, out rows, out unchanged, out _, out _));
        Assert.True(unchanged); Assert.Equal(1, asked);
        Assert.Equal(written, File.ReadAllBytes(Glb)); Assert.Equal(stamp, File.GetLastWriteTimeUtc(Glb));
        Assert.Equal(deck, rows[1].Picked);
        // every pick taken back: the sidecar goes
        Assert.True(FbxConvert.Convert(Boat(), Glb, rows.Select(r => new FbxTextureRow { Material = r.Material }).ToList(), () => true, out _, out _, out _, out _));
        Assert.False(File.Exists(FbxConvert.SidecarPath(Glb)));
    }

    [Fact]
    public void A_declined_overwrite_leaves_the_copy_and_the_picks_as_they_were()
    {
        Write("hull.tga", Tga24(2, 2, SomeRgb(2, 2, 1)));
        string deck = Write("deck.png", Png(2, 2, 4));
        Assert.True(FbxConvert.Convert(Boat(), Glb, null, () => true, out var rows, out _, out _, out _));
        var before = File.ReadAllBytes(Glb);
        var picks = rows.Select(r => new FbxTextureRow { Material = r.Material }).ToList();
        picks[1].Picked = deck;
        Assert.False(FbxConvert.Convert(Boat(), Glb, picks, () => false, out _, out bool unchanged, out string leave, out _));
        Assert.False(unchanged); Assert.Null(leave);
        Assert.Equal(before, File.ReadAllBytes(Glb));
        Assert.False(File.Exists(FbxConvert.SidecarPath(Glb)));
    }

    [Fact]
    public void A_file_the_reader_leaves_to_blender_writes_nothing()
    {
        Write("hull.png", Png(2, 2, 1));
        // a texture turned about Z: the exporter would write KHR_texture_transform, which the model does not carry - and the
        // door does not write a rotation into the UVs (a translation or a scaling it does, since 2026-11-30)
        var scene = Scene(new[] { Material(100, "Hull") },
            new[] { Texture(60, "hull", "tex\\hull.png", P("Rotation", "Vector", "", 0.0, 0.0, 30.0)) }, new[] { Link(60, 100, "DiffuseColor") });
        Assert.False(FbxConvert.Convert(scene, Glb, null, () => true, out var rows, out _, out string leave, out _));
        Assert.NotNull(leave); Assert.Contains("KHR_texture_transform", leave);
        Assert.Null(rows);
        Assert.False(File.Exists(Glb)); Assert.False(File.Exists(FbxConvert.SidecarPath(Glb)));
    }

    [Fact]
    public void The_copy_sits_beside_the_fbx_named_after_it()
    {
        Assert.Equal("C:/models/boat/Sultan_fbx.glb", FbxConvert.DefaultGlbPath("C:\\models\\boat\\Sultan.FBX"));
        Assert.Equal("C:/models/boat/Sultan_fbx.textures.json", FbxConvert.SidecarPath("C:/models/boat/Sultan_fbx.glb"));
        Assert.True(FbxConvert.IsFbx(" a.Fbx ")); Assert.False(FbxConvert.IsFbx("a.glb"));
    }

    // ---- the TGA rules Blender 5.1 showed (tools/tga_drill.sh) ----------------------------------------------------------

    static byte[] TgaHeader(int type, int bpp, int desc, int w, int h, int mapType = 0, int mapFirst = 0, int mapLen = 0, int mapBits = 0)
        => new byte[] { 0, (byte)mapType, (byte)type, (byte)mapFirst, (byte)(mapFirst >> 8), (byte)mapLen, (byte)(mapLen >> 8), (byte)mapBits, 0, 0, 0, 0, (byte)w, (byte)(w >> 8), (byte)h, (byte)(h >> 8), (byte)bpp, (byte)desc };

    [Fact]
    public void Tga_16_bit_channels_widen_by_bit_replication_and_lose_the_attribute_bit()
    {
        // r 5, g 26, b 27 with the attribute bit set: Blender holds 41, 214, 222 opaque (x * 255 / 31 would give 213 for g)
        int v = 0x8000 | (5 << 10) | (26 << 5) | 27;
        var t = TgaHeader(2, 16, 0x01, 1, 1).Concat(new[] { (byte)v, (byte)(v >> 8) }).ToArray();
        Assert.True(BlenderTga.Decode(t, out _, out _, out var px, out int planes, out _));
        Assert.Equal(new byte[] { 41, 214, 222, 255 }, px); Assert.Equal(24, planes);
    }

    [Fact]
    public void Tga_32_bit_keeps_its_alpha_whatever_the_descriptor_says()
    {
        var t = TgaHeader(2, 32, 0x00, 1, 1).Concat(new byte[] { 30, 20, 10, 0 }).ToArray();   // no alpha bits declared, alpha 0
        Assert.True(BlenderTga.Decode(t, out _, out _, out var px, out int planes, out _));
        Assert.Equal(new byte[] { 10, 20, 30, 0 }, px); Assert.Equal(32, planes);
    }

    [Fact]
    public void Tga_origins_put_the_first_stored_pixel_where_the_descriptor_says()
    {
        // 2 x 2, stored pixels A B / C D in file order
        byte[] body = { 1, 1, 1, 2, 2, 2, 3, 3, 3, 4, 4, 4 };
        byte[] Corner(int desc) { BlenderTga.Decode(TgaHeader(2, 24, desc, 2, 2).Concat(body).ToArray(), out _, out _, out var px, out _, out _); return new[] { px[0], px[4], px[8], px[12] }; }
        Assert.Equal(new byte[] { 3, 4, 1, 2 }, Corner(0x00));   // bottom-left: the first stored row is the bottom one
        Assert.Equal(new byte[] { 1, 2, 3, 4 }, Corner(0x20));   // top-left
        Assert.Equal(new byte[] { 4, 3, 2, 1 }, Corner(0x10));   // bottom-right
        Assert.Equal(new byte[] { 2, 1, 4, 3 }, Corner(0x30));   // top-right
    }

    [Fact]
    public void Tga_colour_maps_drop_a_32_bit_entry_alpha_and_refuse_offsets_and_stray_indices()
    {
        byte[] map = { 10, 20, 30, 40, 50, 60, 70, 80 };   // two 32-bit BGRA entries
        var ok = TgaHeader(1, 8, 0x00, 2, 1, 1, 0, 2, 32).Concat(map).Concat(new byte[] { 1, 0 }).ToArray();
        Assert.True(BlenderTga.Decode(ok, out _, out _, out var px, out int planes, out _));
        Assert.Equal(new byte[] { 70, 60, 50, 255, 30, 20, 10, 255 }, px); Assert.Equal(24, planes);
        var offset = TgaHeader(1, 8, 0x00, 2, 1, 1, 1, 2, 32).Concat(map).Concat(new byte[] { 1, 2 }).ToArray();
        Assert.False(BlenderTga.Decode(offset, out _, out _, out _, out _, out string why)); Assert.Contains("starts at entry 1", why);
        var stray = TgaHeader(1, 8, 0x00, 2, 1, 1, 0, 2, 32).Concat(map).Concat(new byte[] { 1, 2 }).ToArray();
        Assert.False(BlenderTga.Decode(stray, out _, out _, out _, out _, out why)); Assert.Contains("past the map", why);
    }

    [Fact]
    public void Tga_grey_is_8_planes_and_written_as_a_grey_png()
    {
        var t = TgaHeader(3, 8, 0x20, 2, 1).Concat(new byte[] { 7, 200 }).ToArray();
        Assert.Equal("image/png", FbxConvert.Encode(t, out byte[] png, out _));
        var px = PngCodec.Decode(png, out var info, out _);
        Assert.Equal(0, info.ColorType);
        Assert.Equal(new byte[] { 7, 7, 7, 255, 200, 200, 200, 255 }, px);
    }

    [Fact]
    public void Tga_runs_may_cross_a_row_end_and_a_truncated_file_holds_no_pixels()
    {
        // 3 x 2 packed: one run of 4 (crossing the row end), then 2 raw pixels
        var body = new byte[] { 0x83, 1, 2, 3, 0x01, 4, 5, 6, 7, 8, 9 };
        var t = TgaHeader(10, 24, 0x20, 3, 2).Concat(body).ToArray();
        Assert.True(BlenderTga.Decode(t, out _, out _, out var px, out _, out _));
        Assert.Equal(new byte[] { 3, 2, 1, 255, 3, 2, 1, 255, 3, 2, 1, 255, 3, 2, 1, 255, 6, 5, 4, 255, 9, 8, 7, 255 }, px);
        Assert.False(BlenderTga.Decode(t.Take(t.Length - 2).ToArray(), out _, out _, out _, out _, out string why));
        Assert.Contains("past the file", why);
    }

    [Fact]
    public void A_texture_search_stopped_at_its_budget_is_a_warning_in_the_report_and_a_missing_row()
    {
        // the file is two folders down, the budget ends the walk before it (FbxMaterials.TextureSearch)
        Directory.CreateDirectory(Path.Combine(dir, "far", "down"));
        File.WriteAllBytes(Path.Combine(dir, "far", "down", "deck.png"), PngCodec.Encode(2, 2, new byte[16], false));
        FbxImport.Scene S(int budget) => Scene(new[] { Material(100, "Deck") }, new[] { Texture(60, "deck", "nowhere\\deck.png") }, new[] { Link(60, 100, "DiffuseColor") }, null, budget);
        Assert.True(FbxConvert.Convert(S(1), Glb, null, () => true, out var rows, out _, out string leave, out string report));
        Assert.Null(leave);
        Assert.Contains("\nWARNING: 1 texture file(s) not found in the first 1 files and folders of " + dir + " (deck.png): read as missing.", report);
        Assert.Equal("missing", rows.Single(r => r.Material == "Deck" && r.Part.Length == 0).FbxState);
        // inside the budget the same file is found, and nothing is said
        Assert.True(FbxConvert.Convert(S(FbxMaterials.TextureSearch.DefaultBudget), Glb, null, () => true, out rows, out _, out _, out report));
        Assert.DoesNotContain("WARNING", report);
        Assert.Equal("found", rows.Single(r => r.Material == "Deck" && r.Part.Length == 0).FbxState);
    }

    // ---- a texture's Translation / Scaling: the door writes it into the UVs (FbxMaterials.Writer.BakePlacement) ------
    FbxImport.Scene Placed(FbxNode[] woodProps, bool metal = false, FbxNode[] metalProps = null)
    {
        File.WriteAllBytes(Path.Combine(dir, "wood.png"), PngCodec.Encode(2, 2, new byte[16], false));
        File.WriteAllBytes(Path.Combine(dir, "metal.png"), PngCodec.Encode(2, 2, Enumerable.Repeat((byte)200, 16).ToArray(), false));
        var extras = new List<FbxNode> { Texture(60, "wood", "wood.png", woodProps) };
        var links = new List<FbxNode> { Link(60, 100, "DiffuseColor") };
        if (metal) { extras.Add(Texture(61, "metal", "metal.png", metalProps ?? new FbxNode[0])); links.Add(Link(61, 100, "ReflectionFactor")); }
        return Scene(new[] { Material(100, "Wood") }, extras.ToArray(), links.ToArray());
    }
    static FbxNode Scaling(double x, double y) => P("Scaling", "Vector3D", "Vector", x, y, 1.0);
    static FbxNode Translation(double x, double y) => P("Translation", "Vector3D", "Vector", x, y, 0.0);

    [Fact]
    public void The_door_writes_a_textures_repeat_into_the_uvs_where_the_parity_path_leaves_the_file()
    {
        // 2026-11-30, the user's Barbaros: its wood repeats six times, the Cutter and the Fuser refused the file
        float[] plain = FbxConvert.Read(Placed(new FbxNode[0]), out _, out string leave).Meshes[0].Primitives[0].Uv0;
        Assert.Null(leave);
        // the path held to Blender still leaves it: Blender's exporter writes KHR_texture_transform, which the model cannot carry
        Assert.Null(FbxModel.Build(Placed(new[] { Scaling(6, 3), Translation(0.25, 0.5) }), out string why));
        Assert.Contains("KHR_texture_transform", why);
        // the door: the transform Blender writes for it - scale 6 x 3, offset -0.25 * 6 and 1 - (-0.5 * 3) - 3 (measured
        // against Blender 5.1's export: offset [-1.5, -0.4999999], scale [5.9999998, 2.9999999]) - applied to the UVs
        var scene = Placed(new[] { Scaling(6, 3), Translation(0.25, 0.5) });
        var m = FbxConvert.Read(scene, out var rows, out leave, out var dropped);
        Assert.Null(leave); Assert.Empty(dropped);
        float[] uv = m.Meshes[0].Primitives[0].Uv0;
        Assert.Equal(plain.Length, uv.Length);
        for (int v = 0; v < uv.Length; v += 2)
        {
            Assert.Equal(-1.5 + 6.0 * plain[v], uv[v], 5);
            Assert.Equal(-0.5 + 3.0 * plain[v + 1], uv[v + 1], 5);
        }
        Assert.Equal(0, m.Materials[0].BaseColorTexture);
        Assert.Empty(m.ExtensionsUsed); Assert.Empty(m.ExtensionsRequired);                // the copy needs no extension
        Assert.Equal("{\"magFilter\":9729,\"minFilter\":9987}", m.Samplers[m.Textures[0].Sampler]);   // and its sampler repeats
        Assert.Equal(new[] { "Wood: repeats 6 x 3, moved (1 mesh part(s))" }, scene.Placed);
        Assert.Equal("found", rows.Single(r => r.Part.Length == 0).FbxState);
        // the conversion says so, and what it writes reads back with the moved UVs
        Assert.True(FbxConvert.Convert(Placed(new[] { Scaling(6, 6) }), Glb, null, () => true, out _, out _, out _, out string report));
        Assert.Contains("Texture repeats written into the UVs", report); Assert.Contains("Wood: repeats 6 x 6 (1 mesh part(s))", report);
        float[] back = GlbReader.Read(Glb).Meshes[0].Primitives[0].Uv0;
        for (int v = 0; v < back.Length; v += 2) { Assert.Equal(6.0 * plain[v], back[v], 5); Assert.Equal(-5.0 + 6.0 * plain[v + 1], back[v + 1], 5); }
    }

    [Fact]
    public void A_second_texture_placed_differently_is_left_out_by_name_and_a_rotated_one_still_leaves_the_file()
    {
        float[] plain = FbxConvert.Read(Placed(new FbxNode[0]), out _, out _).Meshes[0].Primitives[0].Uv0;
        // the colour repeats, the metallic map does not: one UV set cannot hold both, the colour's placement wins
        var m = FbxConvert.Read(Placed(new[] { Scaling(4, 4) }, true), out _, out string leave, out var dropped);
        Assert.Null(leave);
        var d = Assert.Single(dropped);
        Assert.Equal("Wood", d.material); Assert.Equal("Metallic", d.socket); Assert.Contains("placed differently from the material's colour texture", d.why);
        Assert.Equal(0, m.Materials[0].BaseColorTexture); Assert.Equal(-1, m.Materials[0].MetallicRoughnessTexture);
        Assert.Equal(4.0 * plain[0], m.Meshes[0].Primitives[0].Uv0[0], 5);
        // both placed alike: both kept, the UVs moved once
        m = FbxConvert.Read(Placed(new[] { Scaling(4, 4) }, true, new[] { Scaling(4, 4) }), out _, out leave, out dropped);
        Assert.Null(leave); Assert.Empty(dropped);
        Assert.True(m.Materials[0].BaseColorTexture >= 0); Assert.True(m.Materials[0].MetallicRoughnessTexture >= 0);
        for (int v = 0; v < plain.Length; v += 2) Assert.Equal(4.0 * plain[v], m.Meshes[0].Primitives[0].Uv0[v], 5);
        // the colour plain, the metallic map placed: the metallic map is the one left out, and no UV moves
        m = FbxConvert.Read(Placed(new FbxNode[0], true, new[] { Scaling(4, 4) }), out _, out leave, out dropped);
        Assert.Null(leave); Assert.Single(dropped); Assert.Equal(plain, m.Meshes[0].Primitives[0].Uv0);
        // a texture turned about Z is not taken (its conventions are not measured): the file is left by name, as before
        Assert.Null(FbxConvert.Read(Placed(new[] { P("Rotation", "Vector3D", "Vector", 0.0, 0.0, 30.0) }), out _, out leave));
        Assert.Contains("KHR_texture_transform", leave);
    }

    // ---- the review of PR #329: what the tests above did not hold --------------------------------------------------------
    static float[] UvOf(HafModel m, string material)
    {
        int mi = m.Materials.FindIndex(x => x.Name == material);
        return m.Meshes.SelectMany(x => x.Primitives).Single(p => p.Material == mi).Uv0;
    }
    static void AssertPlaced(float[] plain, float[] uv, double ox, double oy, double sx, double sy)
    {
        Assert.Equal(plain.Length, uv.Length);
        for (int v = 0; v < uv.Length; v += 2) { Assert.Equal(ox + sx * plain[v], uv[v], 5); Assert.Equal(oy + sy * plain[v + 1], uv[v + 1], 5); }
    }

    [Fact]
    public void A_placement_moves_the_primitives_of_its_own_material_and_no_other()
    {
        // every door test had one material: a build that moved EVERY primitive's UVs passed them all
        File.WriteAllBytes(Path.Combine(dir, "wood.png"), PngCodec.Encode(2, 2, new byte[16], false));
        File.WriteAllBytes(Path.Combine(dir, "iron.png"), PngCodec.Encode(2, 2, Enumerable.Repeat((byte)90, 16).ToArray(), false));
        FbxImport.Scene S(params FbxNode[] woodProps) => Scene(new[] { Material(100, "Wood"), Material(101, "Iron") },
            new[] { Texture(60, "wood", "wood.png", woodProps), Texture(61, "iron", "iron.png") }, new[] { Link(60, 100, "DiffuseColor"), Link(61, 101, "DiffuseColor") });
        var plain = FbxConvert.Read(S(), out _, out _);
        float[] wood0 = (float[])UvOf(plain, "Wood").Clone(), iron0 = (float[])UvOf(plain, "Iron").Clone();
        var scene = S(Scaling(6, 6));
        var m = FbxConvert.Read(scene, out _, out string leave);
        Assert.Null(leave);
        Assert.Equal(iron0, UvOf(m, "Iron"));
        AssertPlaced(wood0, UvOf(m, "Wood"), 0, -5, 6, 6);
        Assert.Equal(new[] { "Wood: repeats 6 x 6 (1 mesh part(s))" }, scene.Placed);
    }

    [Fact]
    public void A_colour_texture_that_is_not_found_keeps_its_placement_for_the_file_the_user_picks()
    {
        // a material whose colour texture was missing got no placement, so the file picked for it was drawn once where the
        // .fbx repeats it six times
        FbxImport.Scene S(params FbxNode[] props) => Scene(new[] { Material(100, "Wood") }, new[] { Texture(60, "wood", "gone\\absent.png", props) }, new[] { Link(60, 100, "DiffuseColor") });
        float[] plain = (float[])FbxConvert.Read(S(), out _, out _).Meshes[0].Primitives[0].Uv0.Clone();
        var scene = S(Scaling(6, 6));
        var m = FbxConvert.Read(scene, out var rows, out string leave);
        Assert.Null(leave);
        Assert.Equal("missing", rows.Single(r => r.Part.Length == 0).FbxState);
        Assert.Equal(-1, m.Materials[0].BaseColorTexture);
        Assert.Equal(new[] { "Wood: repeats 6 x 6 (1 mesh part(s))" }, scene.Placed);
        AssertPlaced(plain, m.Meshes[0].Primitives[0].Uv0, 0, -5, 6, 6);
        rows[0].Picked = Write("picked.tga", Tga24(1, 1, new byte[] { 9, 99, 199 }));
        FbxConvert.ApplyPicks(m, rows);
        Assert.True(m.Materials[0].BaseColorTexture >= 0);
        AssertPlaced(plain, m.Meshes[0].Primitives[0].Uv0, 0, -5, 6, 6);   // the pick is drawn with the .fbx's repeat
    }

    [Fact]
    public void The_colours_placement_holds_for_the_materials_other_textures_found_or_not_and_two_repeats_do_not_pass_for_one()
    {
        File.WriteAllBytes(Path.Combine(dir, "wood.png"), PngCodec.Encode(2, 2, new byte[16], false));
        File.WriteAllBytes(Path.Combine(dir, "metal.png"), PngCodec.Encode(2, 2, Enumerable.Repeat((byte)200, 16).ToArray(), false));
        FbxImport.Scene S(string colourFile, FbxNode[] colour, FbxNode[] metal) => Scene(new[] { Material(100, "Wood") },
            new[] { Texture(60, "wood", colourFile, colour), Texture(61, "metal", "metal.png", metal) }, new[] { Link(60, 100, "DiffuseColor"), Link(61, 100, "ReflectionFactor") });
        var none = new FbxNode[0];
        // the colour texture is not found and plain: the metallic map is kept, nothing moves
        var m = FbxConvert.Read(S("gone\\absent.png", none, none), out _, out string leave, out var dropped);
        Assert.Null(leave); Assert.DoesNotContain(dropped, x => x.socket == "Metallic"); Assert.True(m.Materials[0].MetallicRoughnessTexture >= 0);
        float[] plain = (float[])m.Meshes[0].Primitives[0].Uv0.Clone();
        // not found, and repeating four times: the UVs take that repeat (the pick will be drawn with it), so the plain
        // metallic map cannot stay on the same UV set - left out by name
        m = FbxConvert.Read(S("gone\\absent.png", new[] { Scaling(4, 4) }, none), out _, out leave, out dropped);
        Assert.Null(leave);
        Assert.Contains(dropped, x => x.material == "Wood" && x.socket == "Metallic" && x.why.Contains("placed differently from the material's colour texture"));
        Assert.Equal(-1, m.Materials[0].MetallicRoughnessTexture);
        AssertPlaced(plain, m.Meshes[0].Primitives[0].Uv0, 0, -3, 4, 4);
        // ... and kept when it repeats as the colour does
        m = FbxConvert.Read(S("gone\\absent.png", new[] { Scaling(4, 4) }, new[] { Scaling(4, 4) }), out _, out leave, out dropped);
        Assert.DoesNotContain(dropped, x => x.socket == "Metallic"); Assert.True(m.Materials[0].MetallicRoughnessTexture >= 0);
        AssertPlaced(plain, m.Meshes[0].Primitives[0].Uv0, 0, -3, 4, 4);
        // two DIFFERENT repeats are not one: the colour's four holds, the map repeating twice is left out
        m = FbxConvert.Read(S("wood.png", new[] { Scaling(4, 4) }, new[] { Scaling(2, 2) }), out _, out leave, out dropped);
        Assert.Null(leave);
        var d = Assert.Single(dropped); Assert.Equal("Metallic", d.socket);
        Assert.True(m.Materials[0].BaseColorTexture >= 0); Assert.Equal(-1, m.Materials[0].MetallicRoughnessTexture);
        AssertPlaced(plain, m.Meshes[0].Primitives[0].Uv0, 0, -3, 4, 4);
    }

    [Fact]
    public void A_placement_reaches_the_uvs_of_a_material_whose_only_texture_lives_in_an_extension()
    {
        // the specular texture is written into KHR_materials_specular, not into one of the material's texture fields: its
        // placement was recorded and then skipped ("nothing reads the UVs")
        File.WriteAllBytes(Path.Combine(dir, "wood.png"), PngCodec.Encode(2, 2, Enumerable.Repeat((byte)120, 16).ToArray(), false));
        FbxImport.Scene S(params FbxNode[] props) => Scene(new[] { Material(100, "Wood") }, new[] { Texture(60, "spec", "wood.png", props) }, new[] { Link(60, 100, "SpecularFactor") });
        var plainModel = FbxConvert.Read(S(), out _, out string leave);
        Assert.Null(leave);
        Assert.Contains("specularTexture", plainModel.Materials[0].ExtensionsJson ?? "");
        Assert.Equal(-1, plainModel.Materials[0].BaseColorTexture);
        float[] plain = (float[])plainModel.Meshes[0].Primitives[0].Uv0.Clone();
        var scene = S(Scaling(4, 4));
        var m = FbxConvert.Read(scene, out _, out leave);
        Assert.Null(leave);
        Assert.Contains("specularTexture", m.Materials[0].ExtensionsJson ?? "");
        AssertPlaced(plain, m.Meshes[0].Primitives[0].Uv0, 0, -3, 4, 4);
        Assert.Equal(new[] { "Wood: repeats 4 x 4 (1 mesh part(s))" }, scene.Placed);
    }
}
