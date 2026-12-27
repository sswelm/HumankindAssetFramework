using System;
using System.Collections.Generic;
using System.Linq;
using Newtonsoft.Json.Linq;
using Xunit;

/// <summary>BlenderMaterialExport: a material as it comes back out of Blender (part 8a-ii). tools/deploy_drill.sh holds whole
/// files to the materials Blender writes; here each rule on a material small enough to read.</summary>
public class BlenderMaterialExportTests
{
    static readonly byte[] Png = { 0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A, 0, 0, 0, 13, 0x49, 0x48, 0x44, 0x52, 0, 0, 0, 4, 0, 0, 0, 2, 8, 6, 0, 0, 0, 1, 2, 3, 4 };
    static readonly byte[] Jpeg = { 0xFF, 0xD8, 0xFF, 0xE0, 0, 16, 0x4A, 0x46, 0x49, 0x46, 0, 1, 1, 0, 0, 1, 0, 1, 0, 0, 0xFF, 0xC0, 0, 17, 8, 0, 2, 0, 4, 3, 1, 0x22, 0, 2, 0x11, 1, 3, 0x11, 1, 0xFF, 0xD9 };

    sealed class File
    {
        public readonly HafModel M = new HafModel();
        public int Image(string name, byte[] bytes) { M.Images.Add(new HafImage { Name = name, MimeType = "", Bytes = bytes }); return M.Images.Count - 1; }
        public int Texture(int image, int sampler = -1) { M.Textures.Add(new HafTexture { Source = image, Sampler = sampler }); return M.Textures.Count - 1; }
        public int Sampler(string json) { M.Samplers.Add(json); return M.Samplers.Count - 1; }
        public HafMaterial Material(string name, bool absent = false)
        {
            var mat = new HafMaterial { Name = name, NameAbsent = absent };
            M.Materials.Add(mat);
            // a triangle that uses it, so the walk lists the material
            var p = new HafPrimitive { VertexCount = 3, Positions = new float[] { 0, 0, 0, 1, 0, 0, 0, 1, 0 }, Material = M.Materials.Count - 1 };
            var mesh = new HafMesh { Name = "m" + M.Meshes.Count }; mesh.Primitives.Add(p); M.Meshes.Add(mesh);
            M.Nodes.Add(new HafNode { Name = "N" + M.Nodes.Count, Mesh = M.Meshes.Count - 1 });
            return mat;
        }
        public BlenderMaterialExport.Result Build(bool preserveJpegAlpha = false, bool composeRoughness = true)
        {
            if (M.Scenes.Count == 0) { var sc = new HafScene(); sc.Nodes.AddRange(Enumerable.Range(0, M.Nodes.Count)); M.Scenes.Add(sc); M.Scene = 0; }
            return BlenderMaterialExport.Build(M, BlenderNames.Compute(M), preserveJpegAlpha, composeRoughness);
        }
    }

    static string Json(JObject j) => MaterialDrillCanonical(j);
    /// <summary>The drill's comparison: both sides through one canonical form and one formatter (the runtime's double
    /// formatting is not Python's shortest repr; the drill never compares digits across formatters).</summary>
    static void AssertJson(string expected, JObject actual) => Assert.Equal(Json(JObject.Parse(expected)), Json(actual));
    static void AssertJson(string expected, JToken actual) => Assert.Equal(MaterialDrillCanonical(new JObject { ["v"] = JToken.Parse(expected) }), MaterialDrillCanonical(new JObject { ["v"] = actual }));
    static string MaterialDrillCanonical(JObject j)
    {
        // the drill's canonical form: integral numbers as integers, keys sorted
        JToken C(JToken t)
        {
            switch (t)
            {
                case JObject o: { var r = new JObject(); foreach (var p in o.Properties().OrderBy(p => p.Name, StringComparer.Ordinal)) r.Add(p.Name, C(p.Value)); return r; }
                case JArray a: return new JArray(a.Select(C));
                case JValue v when v.Type == JTokenType.Float: { double d = (double)v; return d == Math.Floor(d) ? new JValue((long)d) : new JValue(d); }
                default: return t.DeepClone();
            }
        }
        return C(j).ToString(Newtonsoft.Json.Formatting.None);
    }

    [Fact]
    public void Factors_come_back_as_float32_and_their_defaults_are_left_out()
    {
        var f = new File();
        var mat = f.Material("paint"); mat.BaseColorFactor = new double[] { 0.8, 0.1, 0.1, 1 }; mat.MetallicFactor = 1f; mat.RoughnessFactor = 0.3f; mat.DoubleSided = true;
        var all = f.Material("defaults", absent: true);
        var x = f.Build();
        Assert.Null(x.Fallback);
        AssertJson("{\"doubleSided\":true,\"name\":\"paint\",\"pbrMetallicRoughness\":{\"baseColorFactor\":[0.800000011920929,0.10000000149011612,0.10000000149011612,1],\"roughnessFactor\":0.30000001192092896}}", (JObject)(x.Materials[0]));
        AssertJson("{\"name\":\"Material_1\"}", (JObject)(x.Materials[1]));   // metallic 1, roughness 1, white: nothing but the name; an empty pbr object is dropped
        Assert.Equal(1, x.Unnamed);
    }

    [Theory]
    [InlineData("OPAQUE", 0.5, 0.5, false, null, null, 1.0)]       // a flat material: a constant alpha, OPAQUE at 1
    [InlineData("MASK", 0.3, 0.3, false, null, null, 1.0)]         // alpha >= cutoff on the JSON doubles: 1, so OPAQUE
    [InlineData("MASK", 0.3, 0.25, false, null, null, 1.0)]        // over the cutoff too: 1, OPAQUE
    [InlineData("MASK", 0.2, 0.5, false, "MASK", null, 0.0)]       // below the cutoff: 0, MASK at the default cutoff
    [InlineData("BLEND", 0.4, 0.5, false, "BLEND", null, 0.4000000059604645)]
    [InlineData("BLEND", 0.99999999, 0.5, false, null, null, 1.0)]  // the factor rounds to 1 in float32: OPAQUE
    [InlineData("BLEND", 1, 0.5, true, "BLEND", null, 1.0)]        // with a texture the alpha is wired: BLEND, no factor node
    [InlineData("MASK", 1, 0.3, true, "MASK", 0.30000001192092896, 1.0)]
    [InlineData("MASK", 1, 0.5, true, "MASK", null, 1.0)]          // the default cutoff is left out
    [InlineData("MASK", 1, 0, true, null, null, 1.0)]              // a cutoff of 0 with a texture: the socket is a constant 1
    [InlineData("MASK", 1, 1.5, true, "MASK", null, 0.0)]          // over 1: a constant 0
    public void The_alpha_as_the_importer_wires_it_and_the_exporter_reads_it(string mode, double alpha, double cutoff, bool textured, string outMode, double? outCutoff, double outAlpha)
    {
        var f = new File();
        var mat = f.Material("m"); mat.AlphaMode = mode; mat.AlphaCutoff = cutoff; mat.BaseColorFactor = new[] { 1, 1, 1, alpha };
        if (textured) mat.BaseColorTexture = f.Texture(f.Image("tex", Png));
        var j = f.Build().Materials[0];
        Assert.Equal(outMode, (string)j["alphaMode"]);
        Assert.Equal(outCutoff, (double?)j["alphaCutoff"]);
        var bc = j["pbrMetallicRoughness"]?["baseColorFactor"];
        Assert.Equal(outAlpha, bc == null ? 1.0 : (double)bc[3]);
    }

    [Fact]
    public void A_jpeg_whose_alpha_is_read_is_left_to_Blender_and_an_opaque_one_passes_through()
    {
        var f = new File();
        var mat = f.Material("glass"); mat.AlphaMode = "BLEND"; mat.BaseColorFactor = new[] { 1, 1, 1, 0.5 }; mat.BaseColorTexture = f.Texture(f.Image("photo.jpg", Jpeg));
        Assert.Contains("a JPEG whose alpha is read", f.Build().Fallback);
        var g = new File();
        var opaque = g.Material("wall"); opaque.BaseColorTexture = g.Texture(g.Image("photo.jpg", Jpeg));
        var x = g.Build();
        Assert.Null(x.Fallback);
        Assert.Equal(("photo", "image/jpeg"), (x.Images[0].name, x.Images[0].mime));   // the name without its extension, the bytes' own type
        Assert.Same(Jpeg, x.Images[0].bytes);
    }

    [Theory]
    [InlineData("BLEND")]
    [InlineData("MASK")]
    public void Native_generation_can_keep_JPEG_RGB_with_implicit_opaque_alpha(string mode)
    {
        var f = new File();
        var mat = f.Material("glass"); mat.AlphaMode = mode; mat.AlphaCutoff = .3;
        mat.BaseColorFactor = new[] { .2, .4, .6, .5 };
        mat.BaseColorTexture = f.Texture(f.Image("photo.jpg", Jpeg));
        Assert.NotNull(f.Build().Fallback); // the Blender-exact oracle still requires PNG
        var x = f.Build(preserveJpegAlpha: true);
        Assert.Null(x.Fallback);
        Assert.Equal(("photo", "image/jpeg"), (x.Images[0].name, x.Images[0].mime));
        Assert.Same(Jpeg, x.Images[0].bytes);
        Assert.Equal(mode, (string)x.Materials[0]["alphaMode"]);
        Assert.Equal(.5, (double)x.Materials[0]["pbrMetallicRoughness"]["baseColorFactor"][3]);
        Assert.Equal(mode == "MASK" ? (double?)(float).3 : null, (double?)x.Materials[0]["alphaCutoff"]);
        Assert.Same(Jpeg, f.M.Images[0].Bytes); Assert.Equal(mode, mat.AlphaMode);
    }

    [Fact]
    public void Retained_JPEG_keeps_the_oracle_image_indices_for_opaque_and_alpha_uses()
    {
        var f = new File(); int texture = f.Texture(f.Image("shared.jpg", Jpeg));
        f.Material("opaque").BaseColorTexture = texture;
        var alpha = f.Material("alpha"); alpha.BaseColorTexture = texture; alpha.AlphaMode = "BLEND";
        var other = f.Material("alpha2"); other.BaseColorTexture = texture; other.AlphaMode = "MASK";
        var x = f.Build(true); Assert.Null(x.Fallback);
        Assert.Equal(2, x.Images.Count);
        Assert.Equal(new[] { 0, 1, 1 }, x.Textures.Select(t => t.image));
        Assert.Equal(new[] { 1 }, x.RetainedJpegAlphaImages);
        Assert.All(x.Images, im => { Assert.Equal("image/jpeg", im.mime); Assert.Same(Jpeg, im.bytes); });
    }

    [Fact]
    public void Retention_does_not_accept_a_truncated_JPEG_or_relax_other_reencoding_limits()
    {
        var f = new File(); var mat = f.Material("broken"); mat.AlphaMode = "BLEND";
        mat.BaseColorTexture = f.Texture(f.Image("broken.jpg", new byte[] { 255, 216, 255, 224 }));
        Assert.Contains("JPEG whose alpha is read", f.Build(true).Fallback);
        f.M.Images[0].Bytes = Jpeg; f.M.Images[0].Uri = "misnamed.png"; mat.AlphaMode = "OPAQUE";
        Assert.Contains("named as a PNG", f.Build(true).Fallback);
        f.M.Images[0].Bytes = Png; f.M.Images[0].Uri = "misnamed.jpg";
        Assert.Contains("named as a JPEG", f.Build(true).Fallback);
    }

    [Theory]
    [InlineData(21, 0xc9)] // arithmetic coding
    [InlineData(24, 12)]   // high precision
    [InlineData(29, 4)]    // CMYK
    [InlineData(26, 0)]    // undeclared height
    public void Native_alpha_does_not_keep_a_nonportable_JPEG_header(int offset, byte value)
    {
        var f = new File(); var image = (byte[])Jpeg.Clone(); image[offset] = value;
        var mat = f.Material("glass"); mat.AlphaMode = "BLEND";
        mat.BaseColorTexture = f.Texture(f.Image("photo.jpg", image));
        Assert.Contains("JPEG whose alpha is read", f.Build(true).Fallback);
    }

    [Theory]
    [InlineData(null, "{\"magFilter\":9729,\"minFilter\":9987}")]
    [InlineData("{\"magFilter\":9729,\"minFilter\":9987,\"wrapS\":10497,\"wrapT\":10497}", "{\"magFilter\":9729,\"minFilter\":9987}")]
    [InlineData("{\"magFilter\":9728,\"minFilter\":9728}", "{\"magFilter\":9728,\"minFilter\":9984}")]
    [InlineData("{\"minFilter\":9984}", "{\"magFilter\":9728,\"minFilter\":9984}")]                  // the only filter given is NEAREST (a mipmap variant)
    [InlineData("{\"magFilter\":9729,\"minFilter\":9728}", "{\"magFilter\":9729,\"minFilter\":9987}")]   // one of two NEAREST: linear
    [InlineData("{\"wrapS\":33071,\"wrapT\":33071}", "{\"magFilter\":9729,\"minFilter\":9987,\"wrapS\":33071,\"wrapT\":33071}")]
    [InlineData("{\"wrapS\":10497,\"wrapT\":33648}", "{\"magFilter\":9729,\"minFilter\":9987,\"wrapS\":10497,\"wrapT\":33648}")]   // mixed: both written, the REPEAT axis too
    public void A_sampler_as_the_importer_sets_the_node_and_the_exporter_reads_it(string source, string written)
    {
        var f = new File();
        var mat = f.Material("m"); mat.BaseColorTexture = f.Texture(f.Image("t", Png), source == null ? -1 : f.Sampler(source));
        var x = f.Build();
        Assert.Single(x.Samplers);
        AssertJson(written, x.Samplers[0]);
        Assert.Equal((0, 0), x.Textures[0]);
    }

    [Fact]
    public void Specular_glossiness_becomes_metallic_roughness_with_a_specular_colour_and_an_ior_of_1000()
    {
        var f = new File();
        var mat = f.Material("old"); mat.ExtensionsJson = "{\"KHR_materials_pbrSpecularGlossiness\":{\"diffuseFactor\":[0.8,0.8,0.8,1],\"specularFactor\":[0.2,0.2,0.2],\"glossinessFactor\":0.4}}";
        var x = f.Build();
        AssertJson("{\"extensions\":{\"KHR_materials_ior\":{\"ior\":1000},\"KHR_materials_specular\":{\"specularColorFactor\":[0.20000000298023224,0.20000000298023224,0.20000000298023224]}},\"name\":\"old\",\"pbrMetallicRoughness\":{\"baseColorFactor\":[0.800000011920929,0.800000011920929,0.800000011920929,1],\"metallicFactor\":0,\"roughnessFactor\":0.6000000238418579}}", (JObject)(x.Materials[0]));
        Assert.Equal(1, x.SpecularGlossiness);
        // a white specular factor leaves the extension empty, and the ior goes with it; a glossiness of 1 is a roughness of 0 (written: 0 is not the default)
        var g = new File();
        g.Material("plain").ExtensionsJson = "{\"KHR_materials_pbrSpecularGlossiness\":{\"glossinessFactor\":1.0}}";
        AssertJson("{\"name\":\"plain\",\"pbrMetallicRoughness\":{\"metallicFactor\":0,\"roughnessFactor\":0}}", (JObject)(g.Build().Materials[0]));
    }

    /// <summary>An 8-bit PNG header of the given colour type, a chunk named `extra` (or none), then an empty IDAT.</summary>
    static byte[] PngOf(int width, int height, byte colourType, byte depth = 8, string extra = null)
    {
        var d = new List<byte> { 0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A };
        void Chunk(string type, byte[] body)
        {
            d.AddRange(new[] { (byte)(body.Length >> 24), (byte)(body.Length >> 16), (byte)(body.Length >> 8), (byte)body.Length });
            d.AddRange(System.Text.Encoding.ASCII.GetBytes(type)); d.AddRange(body); d.AddRange(new byte[4]);
        }
        Chunk("IHDR", new byte[] { 0, 0, (byte)(width >> 8), (byte)width, 0, 0, (byte)(height >> 8), (byte)height, depth, colourType, 0, 0, 0 });
        if (extra != null) Chunk(extra, new byte[] { 0, 0 });
        Chunk("IDAT", new byte[0]);
        return d.ToArray();
    }

    [Fact]
    public void The_roughness_byte_is_blenders_float32_bake_through_its_byte_clamp()
    {
        // measured in Blender 5.1 (2026-12-11): the cannon at 0.2, the MiG-21 at 0.11748543542989995, and the sweep's edges
        Assert.Equal(204, BlenderMaterialExport.RoughnessByte(0.2));
        Assert.Equal(225, BlenderMaterialExport.RoughnessByte(0.11748543542989995));
        Assert.Equal(0, BlenderMaterialExport.RoughnessByte(1.0));
        Assert.Equal(0, BlenderMaterialExport.RoughnessByte(1.5));
        Assert.Equal(255, BlenderMaterialExport.RoughnessByte(1e-6));
        Assert.Equal(128, BlenderMaterialExport.RoughnessByte(0.5));
        Assert.Equal(0, BlenderMaterialExport.RoughnessByte(0.999));
        // factors whose roughness sits on a byte's rounding edge, (k + 0.5) / 255, and a hair either side: Blender's bytes
        Assert.Equal(1, BlenderMaterialExport.RoughnessByte(0.9980392156862745));
        Assert.Equal(0, BlenderMaterialExport.RoughnessByte(0.9980392166862745));
        Assert.Equal(1, BlenderMaterialExport.RoughnessByte(0.9980392146862745));
        Assert.Equal(5, BlenderMaterialExport.RoughnessByte(0.9823529411764705));
        Assert.Equal(9, BlenderMaterialExport.RoughnessByte(0.9666666666666667));
    }

    [Fact]
    public void A_specular_glossiness_texture_without_alpha_gives_the_specular_colour_texture_and_a_composed_roughness_image()
    {
        var f = new File();
        int sgImage = f.Image("", Jpeg);                       // 4 x 2, opaque: "Image_0"
        int sgTex = f.Texture(sgImage);
        var a = f.Material("a"); a.ExtensionsJson = "{\"KHR_materials_pbrSpecularGlossiness\":{\"specularFactor\":[0.05,0.05,0.05],\"glossinessFactor\":0.2,\"specularGlossinessTexture\":{\"index\":" + sgTex + "}}}";
        var b = f.Material("b"); b.ExtensionsJson = "{\"KHR_materials_pbrSpecularGlossiness\":{\"glossinessFactor\":0.2,\"specularGlossinessTexture\":{\"index\":" + sgTex + "}}}";
        var x = f.Build();
        Assert.Null(x.Fallback);
        // the colour texture first (the extensions), then the roughness (pbr); the factor only beside a non-white JSON factor
        AssertJson("{\"extensions\":{\"KHR_materials_ior\":{\"ior\":1000},\"KHR_materials_specular\":{\"specularColorFactor\":[0.05000000074505806,0.05000000074505806,0.05000000074505806],\"specularColorTexture\":{\"index\":0}}},\"name\":\"a\",\"pbrMetallicRoughness\":{\"metallicFactor\":0,\"metallicRoughnessTexture\":{\"index\":1}}}", x.Materials[0]);
        AssertJson("{\"extensions\":{\"KHR_materials_ior\":{\"ior\":1000},\"KHR_materials_specular\":{\"specularColorTexture\":{\"index\":2}}},\"name\":\"b\",\"pbrMetallicRoughness\":{\"metallicFactor\":0,\"metallicRoughnessTexture\":{\"index\":3}}}", x.Materials[1]);
        // one source image and one composed image, each shared by both materials' textures; the composed one named after the copy "Image_0.001"
        Assert.Equal(2, x.Images.Count);
        Assert.Equal(("Image_0", "image/jpeg"), (x.Images[0].name, x.Images[0].mime));
        Assert.Equal(("Image_0", "image/png"), (x.Images[1].name, x.Images[1].mime));
        Assert.Equal(new[] { 1 }, x.ComposedImages.ToArray());
        Assert.Equal(new[] { 0, 1, 0, 1 }, x.Textures.Select(t => t.image).ToArray());
        var px = PngCodec.Decode(x.Images[1].bytes, out var info, out string why);
        Assert.Null(why); Assert.Equal((4, 2), (info.Width, info.Height));
        for (int i = 0; i < px.Length; i += 4) Assert.Equal(new byte[] { 255, 204, 255, 255 }, px.Skip(i).Take(4).ToArray());
    }

    static string SpecularGlossiness(double factor, int texture) => Json(new JObject
    {
        ["KHR_materials_pbrSpecularGlossiness"] = new JObject
        {
            ["glossinessFactor"] = factor,
            ["specularGlossinessTexture"] = new JObject { ["index"] = texture }
        }
    });

    // ONE IMAGE, TWO FACTORS (2026-12-27, a War Thunder S-100 whose Generate went to Blender: "a specular-glossiness image
    // shared by materials of different glossiness (not measured)"). The importer's make_roughness_image caches the baked copy
    // on the IMAGE (pyimg.blender_roughness_image_name) and returns it for every later material whatever its factor; at a
    // factor of 0 it bakes nothing and caches nothing. So the roughness byte is the FIRST baking material's:
    // round(255 * (1 - factor)) = 204 at 0.2, 153 at 0.4 - derived from that source, then measured against Blender.
    [Theory]
    [InlineData(0.2, 0.4, 204)]   // the first material's factor, not the second's
    [InlineData(0.4, 0.2, 153)]   // ... in either order
    [InlineData(0.0, 0.4, 153)]   // a factor of 0 bakes none: the later material bakes its own
    [InlineData(0.4, 0.0, 153)]   // ... and a later 0 takes no texture at all
    public void An_image_shared_at_two_glossiness_factors_has_the_roughness_the_first_material_baked(double first, double second, byte expected)
    {
        var f = new File();
        int t = f.Texture(f.Image("", Jpeg));                  // 4 x 2, opaque
        f.Material("a").ExtensionsJson = SpecularGlossiness(first, t);
        f.Material("b").ExtensionsJson = SpecularGlossiness(second, t);
        var x = f.Build();
        Assert.Null(x.Fallback);
        int composed = Assert.Single(x.ComposedImages);        // one copy for the image, whatever the factors
        var px = PngCodec.Decode(x.Images[composed].bytes, out var info, out string why);
        Assert.Null(why); Assert.Equal((4, 2), (info.Width, info.Height));
        for (int i = 0; i < px.Length; i += 4) Assert.Equal(new byte[] { 255, expected, 255, 255 }, px.Skip(i).Take(4).ToArray());
        // a material at a factor other than 0 is written with THAT image on its roughness and no factor; one at 0 with neither
        // (a roughness of 1 is the default)
        var factors = new[] { first, second };
        for (int k = 0; k < 2; k++)
        {
            var pbr = (JObject)x.Materials[k]["pbrMetallicRoughness"];
            Assert.Null(pbr["roughnessFactor"]);
            if (factors[k] == 0) { Assert.Null(pbr["metallicRoughnessTexture"]); continue; }
            Assert.Equal(composed, x.Textures[(int)pbr["metallicRoughnessTexture"]["index"]].image);
        }
    }

    // WHICH MATERIAL IS FIRST (the review of PR #413: in the rows above the file's order, the importer's order and the
    // export's order are one order, so they cannot tell them apart). The importer makes a material when a mesh first uses
    // it (imp/mesh.py), walking the nodes depth first from the roots, the roots by NODE INDEX (imp/vnode.py: the scene's
    // own list does not order them) - so "first" is that order, not the material's index.
    [Fact]
    public void The_first_material_is_the_first_the_importer_makes_not_the_lowest_index()
    {
        var f = new File();
        int image = f.Image("", Jpeg);
        int linear = f.Texture(image);
        int nearest = f.Texture(image, f.Sampler("{\"magFilter\":9728,\"minFilter\":9728}"));
        f.Material("a").ExtensionsJson = SpecularGlossiness(0.4, linear);  // index 0
        f.Material("b").ExtensionsJson = SpecularGlossiness(0.2, nearest); // index 1
        // the two meshes use each other's material: node 0, met first, carries "b"
        f.M.Meshes[0].Primitives[0].Material = 1; f.M.Meshes[1].Primitives[0].Material = 0;
        var x = f.Build();
        Assert.Null(x.Fallback);
        int composed = Assert.Single(x.ComposedImages);
        var px = PngCodec.Decode(x.Images[composed].bytes, out _, out string why);
        Assert.Null(why);
        Assert.Equal((byte)204, px[1]);                        // b's 0.2 (by index it would be a's 0.4: 153)
        foreach (var material in x.Materials)
        {
            var texture = x.Textures[(int)material["pbrMetallicRoughness"]["metallicRoughnessTexture"]["index"]];
            Assert.Equal(composed, texture.image);
            Assert.Equal((string)material["name"] == "a" ? 9729 : 9728, (int)x.Samplers[texture.sampler]["magFilter"]);
        }
    }

    // ... and not the first material WRITTEN: a material the export leaves out (the vehicle route passes only those still on
    // faces) was imported all the same, and baked the copy. From the importer's source only: no drill has such a pair.
    [Fact]
    public void A_material_that_is_not_exported_still_baked_the_roughness_of_the_image_it_shares()
    {
        var f = new File();
        int t = f.Texture(f.Image("", Jpeg));
        f.Material("a").ExtensionsJson = SpecularGlossiness(0.2, t);
        f.Material("b").ExtensionsJson = SpecularGlossiness(0.4, t);
        var sc = new HafScene(); sc.Nodes.Add(0); sc.Nodes.Add(1); f.M.Scenes.Add(sc); f.M.Scene = 0;
        var x = BlenderMaterialExport.Build(f.M, BlenderNames.Compute(f.M), new[] { "b" }, composeRoughness: true);
        Assert.Null(x.Fallback);
        Assert.Single(x.Materials);
        var px = PngCodec.Decode(x.Images[Assert.Single(x.ComposedImages)].bytes, out _, out string why);
        Assert.Null(why);
        Assert.Equal((byte)204, px[1]);                        // a's 0.2, though only b is written (b's own 0.4: 153)
    }

    [Fact]
    public void A_composed_roughness_keeps_the_copys_name_and_a_factor_of_0_bakes_none()
    {
        var f = new File();
        int t = f.Texture(f.Image("foo.png", PngOf(3, 3, 2)));
        f.Material("m").ExtensionsJson = "{\"KHR_materials_pbrSpecularGlossiness\":{\"glossinessFactor\":0.5,\"specularGlossinessTexture\":{\"index\":" + t + "}}}";
        int t0 = f.Texture(f.Image("zero", PngOf(3, 3, 0)));
        f.Material("z").ExtensionsJson = "{\"KHR_materials_pbrSpecularGlossiness\":{\"glossinessFactor\":0,\"specularGlossinessTexture\":{\"index\":" + t0 + "}}}";
        var x = f.Build();
        Assert.Null(x.Fallback);
        // the colour image "foo" (splitext of "foo.png"), the roughness "foo.png" (splitext of the copy "foo.png.001")
        Assert.Equal(new[] { "foo", "foo.png", "zero" }, x.Images.Select(i => i.name).ToArray());
        Assert.Equal(new[] { 1 }, x.ComposedImages.ToArray());
        AssertJson("{\"extensions\":{\"KHR_materials_ior\":{\"ior\":1000},\"KHR_materials_specular\":{\"specularColorTexture\":{\"index\":2}}},\"name\":\"z\",\"pbrMetallicRoughness\":{\"metallicFactor\":0}}", x.Materials[1]);
    }

    [Fact]
    public void Specular_glossiness_shapes_not_measured_stay_with_blender_by_name()
    {
        string Left(byte[] image, string extra = "", double factor2 = double.NaN)
        {
            var f = new File();
            int t = f.Texture(f.Image("", image));
            var m = f.Material("m"); m.ExtensionsJson = "{\"KHR_materials_pbrSpecularGlossiness\":{\"glossinessFactor\":0.3,\"specularGlossinessTexture\":{\"index\":" + t + "}}}";
            if (extra == "occlusion") { m.OcclusionTexture = f.Texture(f.Image("ao", Jpeg)); }
            if (!double.IsNaN(factor2)) f.Material("n").ExtensionsJson = "{\"KHR_materials_pbrSpecularGlossiness\":{\"glossinessFactor\":" + factor2.ToString(System.Globalization.CultureInfo.InvariantCulture) + ",\"specularGlossinessTexture\":{\"index\":" + t + "}}}";
            return f.Build().Fallback;
        }
        Assert.Contains("an alpha channel", Left(PngOf(2, 2, 6)));
        Assert.Contains("an alpha channel", Left(PngOf(2, 2, 4)));
        Assert.Contains("tRNS", Left(PngOf(2, 2, 3, extra: "tRNS")));
        Assert.Contains("16-bit", Left(PngOf(2, 2, 2, depth: 16)));
        Assert.Contains("4-bit", Left(PngOf(2, 2, 3, depth: 4)));
        Assert.Contains("beside an occlusion texture", Left(Jpeg, "occlusion"));
        Assert.Null(Left(Jpeg, factor2: 0.4));                // another factor: converted since 2026-12-27 (the test below says with which roughness)
        Assert.Null(Left(Jpeg, factor2: 0.3));                // the same factor: one roughness image, measured
        Assert.Null(Left(PngOf(2, 2, 3)));                     // a palette without tRNS: opaque
        // a chunk whose length runs past the file (the review of PR #364: the walk overflowed and threw) is left, not thrown
        var huge = PngOf(2, 2, 2, extra: "zzZZ"); int at = 33; huge[at] = 0x80; huge[at + 1] = 0; huge[at + 2] = 0; huge[at + 3] = 0;
        Assert.Contains("chunks end before its image data", Left(huge));
    }

    [Fact]
    public void Off_the_vehicle_route_a_specular_glossiness_texture_stays_with_blender()
    {
        // the prep, the deploy conversion and rig_anim compare images by their bytes: there the texture is left, as before
        var f = new File();
        int t = f.Texture(f.Image("", Jpeg));
        f.Material("m").ExtensionsJson = "{\"KHR_materials_pbrSpecularGlossiness\":{\"glossinessFactor\":0.2,\"specularGlossinessTexture\":{\"index\":" + t + "}}}";
        Assert.Contains("vehicle route only", f.Build(composeRoughness: false).Fallback);
        Assert.Null(f.Build(composeRoughness: true).Fallback);
    }

    [Theory]
    [InlineData("KHR_materials_clearcoat", "{\"clearcoatFactor\":0.7,\"clearcoatRoughnessFactor\":0.2}")]
    [InlineData("KHR_materials_clearcoat", "{\"clearcoatTexture\":{\"index\":0}}")]
    [InlineData("KHR_materials_transmission", "{\"transmissionFactor\":0.3,\"transmissionTexture\":{\"index\":0}}")]
    [InlineData("KHR_materials_volume", "{\"thicknessFactor\":0.4}")]
    [InlineData("KHR_materials_sheen", "{\"sheenColorFactor\":[0.2,0.3,0.4]}")]
    [InlineData("KHR_materials_anisotropy", "{\"anisotropyStrength\":0.6}")]
    public void Specular_glossiness_ignores_extensions_of_the_metallic_roughness_shader(string extension, string value)
    {
        // BlenderMaterial.create chooses pbr_specular_glossiness instead of pbr_metallic_roughness:
        // these extensions never wire any sockets, even when they reference a texture.
        var f = new File();
        int t = f.Texture(f.Image("specular", PngOf(2, 2, 2)));
        var mat = f.Material("m");
        var extensions = JObject.Parse("{\"KHR_materials_pbrSpecularGlossiness\":{\"glossinessFactor\":0.2,\"specularGlossinessTexture\":{\"index\":" + t + "}}}");
        mat.ExtensionsJson = extensions.ToString();
        var expected = f.Build();
        extensions[extension] = JObject.Parse(value);
        mat.ExtensionsJson = extensions.ToString();
        var actual = f.Build();
        Assert.Null(actual.Fallback);
        AssertJson(expected.Materials[0].ToString(), actual.Materials[0]);
        Assert.Equal(expected.Textures.ToArray(), actual.Textures.ToArray());
        Assert.Equal(expected.Images.Select(i => i.name).ToArray(), actual.Images.Select(i => i.name).ToArray());
    }

    [Fact]
    public void Specular_and_emission_fold_as_the_exporter_folds_them()
    {
        var f = new File();
        var mat = f.Material("glow"); mat.EmissiveFactor = new[] { 1f, 0.5f, 0f }; mat.EmissiveFactorJson = new[] { 1.0, 0.5, 0.0 }; mat.ExtensionsJson = "{\"KHR_materials_emissive_strength\":{\"emissiveStrength\":4.0},\"KHR_materials_specular\":{\"specularFactor\":0.5}}";
        var j = f.Build().Materials[0];
        AssertJson("[1,0.5,0]", j["emissiveFactor"]);
        Assert.Equal(4.0, (double)j["extensions"]["KHR_materials_emissive_strength"]["emissiveStrength"]);
        Assert.Equal(0.5, (double)j["extensions"]["KHR_materials_specular"]["specularFactor"]);
        // a grey emissive factor folds into the strength (and back): [0.3, 0.3, 0.3] in float32; a specular factor over 1 moves into the colour
        var g = new File();
        var grey = g.Material("grey"); grey.EmissiveFactor = new[] { 0.3f, 0.3f, 0.3f }; grey.EmissiveFactorJson = new[] { 0.3, 0.3, 0.3 }; grey.ExtensionsJson = "{\"KHR_materials_specular\":{\"specularFactor\":1.5,\"specularColorFactor\":[0.5,0.5,0.5]}}";
        var k = g.Build().Materials[0];
        AssertJson("[0.30000001192092896,0.30000001192092896,0.30000001192092896]", k["emissiveFactor"]);
        Assert.Null(k["extensions"]["KHR_materials_specular"]["specularFactor"]);
        AssertJson("[0.75,0.75,0.75]", k["extensions"]["KHR_materials_specular"]["specularColorFactor"]);
    }

    [Fact]
    public void An_unlit_material_keeps_its_extension_with_the_exporters_own_constants()
    {
        var f = new File();
        var mat = f.Material("flat"); mat.ExtensionsJson = "{\"KHR_materials_unlit\":{}}"; mat.BaseColorFactor = new double[] { 1.5, 0.5, 0.5, 1 }; mat.MetallicFactor = 0.7f;
        AssertJson("{\"extensions\":{\"KHR_materials_unlit\":{}},\"name\":\"flat\",\"pbrMetallicRoughness\":{\"baseColorFactor\":[1.5,0.5,0.5,1],\"metallicFactor\":0,\"roughnessFactor\":0.9}}", (JObject)(f.Build().Materials[0]));
    }

    [Fact]
    public void Images_are_shared_by_bytes_type_and_name_and_a_texture_is_made_per_slot()
    {
        var f = new File();
        int img = f.Image("shared", Png);
        var a = f.Material("a"); a.BaseColorTexture = f.Texture(img); a.NormalTexture = f.Texture(img); a.NormalScale = 0.8f;
        var b = f.Material("b"); b.BaseColorTexture = f.Texture(f.Image("shared", Png));   // another source image, the same bytes and name: one written image
        var x = f.Build();
        Assert.Equal(3, x.Textures.Count); Assert.Single(x.Images);
        Assert.Equal(0.800000011920929, (double)x.Materials[0]["normalTexture"]["scale"]);
        Assert.Equal("my.texture", BlenderMaterialExport.SplitExtForTest("my.texture.v2"));
        Assert.Equal(".hidden", BlenderMaterialExport.SplitExtForTest(".hidden"));
    }
    [Fact]
    public void Unreferenced_meshes_cannot_choose_a_materials_UV_layer()
    {
        var f = new File(); var mat = f.Material("m");
        mat.BaseColorTexture = f.Texture(f.Image("t", Png)); mat.BaseColorTexCoord = 1;
        f.M.Meshes[0].Primitives[0].Uv0 = new float[6];
        var unused = new HafMesh();
        unused.Primitives.Add(new HafPrimitive { Material = 0, Uv0 = new float[6], Uv1 = new float[6] });
        f.M.Meshes.Add(unused);
        var x = f.Build(); Assert.Null(x.Fallback);
        Assert.Null(x.Materials[0]["pbrMetallicRoughness"]["baseColorTexture"]["texCoord"]);
    }

    [Fact]
    public void Unlit_ignored_slots_do_not_reserve_image_names()
    {
        var f = new File(); var mat = f.Material("m");
        mat.ExtensionsJson = "{\"KHR_materials_unlit\":{}}";
        mat.EmissiveTexture = f.Texture(f.Image("shared.png", Png));
        mat.BaseColorTexture = f.Texture(f.Image("shared.png", Png));
        var x = f.Build(); Assert.Null(x.Fallback);
        Assert.Equal("shared", Assert.Single(x.Images).name);
    }

    [Fact]
    public void An_ORM_image_is_shared_even_when_the_slots_read_different_UV_layers()
    {
        var f = new File(); var mat = f.Material("m");
        int image = f.Image("orm.png", Png);
        mat.OcclusionTexture = f.Texture(image, f.Sampler("{\"magFilter\":9728,\"minFilter\":9728}"));
        mat.MetallicRoughnessTexture = f.Texture(image); mat.MetallicRoughnessTexCoord = 1;
        f.M.Meshes[0].Primitives[0].Uv0 = new float[6]; f.M.Meshes[0].Primitives[0].Uv1 = new float[6];
        var x = f.Build(); Assert.Null(x.Fallback);
        Assert.Single(x.Textures);
        Assert.Equal(9984, (int)x.Samplers[0]["minFilter"]);
        Assert.Null(x.Materials[0]["occlusionTexture"]["texCoord"]);
        Assert.Equal(1, (int)x.Materials[0]["pbrMetallicRoughness"]["metallicRoughnessTexture"]["texCoord"]);
    }

    [Fact]
    public void Vertex_colour_variants_resolve_their_own_UV_layers()
    {
        var f = new File(); var mat = f.Material("paint");
        mat.BaseColorTexture = f.Texture(f.Image("t", Png)); mat.BaseColorTexCoord = 1;
        f.M.Meshes[0].Primitives[0].Uv0 = new float[6];
        f.Material("unused");
        var coloured = f.M.Meshes[1].Primitives[0]; coloured.Material = 0;
        coloured.Colors = new float[12]; coloured.Uv0 = new float[6]; coloured.Uv1 = new float[6];
        var x = f.Build(); Assert.Null(x.Fallback); Assert.Equal(2, x.Materials.Count);
        Assert.Null(x.Materials[0]["pbrMetallicRoughness"]["baseColorTexture"]["texCoord"]);
        Assert.Equal(1, (int)x.Materials[1]["pbrMetallicRoughness"]["baseColorTexture"]["texCoord"]);
    }

}
