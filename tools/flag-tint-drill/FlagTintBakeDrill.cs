using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using UnityEditor;
using UnityEngine;

// The flag tint bake (editor/EmpireFlagBake.Apply) run in a real Unity editor: skinned
// meshes with bone weights, a readable atlas, the mask texture, its asset and its read-back.
// The static extraction selection also runs through UniversalBaker.Build with SDK stand-ins.
// The STATIC bake's step too (EmpireFlagBake.ApplyCells): material albedos packed by Unity's own packer, as the static
// path packs them, the flag's a flat 8 x 8 swatch. And, when HAF_FLAG_DRILL_GLB names a Vehicle Lab .glb, the marking
// of its Flag part (EmpireFlagGlb.Mark) on Unity's Mono, with HAF_FLAG_DRILL_GLB_SHA256 = the hash the marked file
// must have (what another runtime wrote).
// And two calls of the static bake that this drill let through until 2026-12-26, on a model made for them
// (StaticCellsAndFoldSeam): which materials of one picture share an atlas cell, and one normal across a vertex the
// fold wrote twice.
public static class FlagTintBakeDrill
{
    static readonly System.Text.StringBuilder log = new System.Text.StringBuilder();
    static int failed;
    static void Check(string name, bool ok) { log.AppendLine((ok ? "PASS " : "FAIL ") + name); if (!ok) failed++; }

    // A model of two quads under `root`: a hull quad on bone "Root" and a flag quad on `flagBone`, each over its own UV box.
    static GameObject Model(string flagBone, float[] hullUv, float[] flagUv, bool twoRenderers = false, float[] bannerUv = null)
    {
        var root = new GameObject("drill_model");
        var bRoot = new GameObject("Root").transform; bRoot.SetParent(root.transform);
        var bFlag = new GameObject(flagBone).transform; bFlag.SetParent(bRoot);
        var bBanner = bannerUv == null ? null : new GameObject("Banner").transform;
        if (bBanner != null) bBanner.SetParent(bFlag);
        var bones = bBanner != null ? new[] { bRoot, bFlag, bBanner } : new[] { bRoot, bFlag };
        Mesh Quads(params (float[] uv, int bone)[] quads)
        {
            var v = new List<Vector3>(); var uv = new List<Vector2>(); var bw = new List<BoneWeight>(); var t = new List<int>();
            foreach (var q in quads)
            {
                int o = v.Count;
                v.Add(new Vector3(0, 0, o)); v.Add(new Vector3(1, 0, o)); v.Add(new Vector3(1, 1, o)); v.Add(new Vector3(0, 1, o));
                uv.Add(new Vector2(q.uv[0], q.uv[1])); uv.Add(new Vector2(q.uv[2], q.uv[1])); uv.Add(new Vector2(q.uv[2], q.uv[3])); uv.Add(new Vector2(q.uv[0], q.uv[3]));
                for (int i = 0; i < 4; i++) bw.Add(new BoneWeight { boneIndex0 = q.bone, weight0 = 1f });
                t.AddRange(new[] { o, o + 1, o + 2, o, o + 2, o + 3 });
            }
            var m = new Mesh { name = "drill_mesh" };
            m.SetVertices(v); m.SetUVs(0, uv); m.boneWeights = bw.ToArray(); m.SetTriangles(t, 0);
            var bindposes = new Matrix4x4[bones.Length];
            for (int i = 0; i < bindposes.Length; i++) bindposes[i] = Matrix4x4.identity;
            m.bindposes = bindposes;
            return m;
        }
        void Add(string n, Mesh m)
        {
            var go = new GameObject(n); go.transform.SetParent(root.transform);
            var smr = go.AddComponent<SkinnedMeshRenderer>();
            smr.bones = bones; smr.sharedMesh = m;
        }
        if (bBanner != null) Add("merged", Quads((hullUv, 0), (flagUv, 1), (bannerUv, 2)));
        else if (twoRenderers) { Add("hull", Quads((hullUv, 0))); Add("Mesh_Flag", Quads((flagUv, 1))); }
        else Add("merged", Quads((hullUv, 0), (flagUv, 1)));
        return root;
    }

    // 64 x 64, RGBA32, readable: brown where the hull samples, a red flag with a white band, mid grey elsewhere.
    static Texture2D Atlas()
    {
        var t = new Texture2D(64, 64, TextureFormat.RGBA32, false) { name = "drill_Atlas" };
        var px = new Color32[64 * 64];
        for (int y = 0; y < 64; y++)
            for (int x = 0; x < 64; x++)
            {
                Color32 c = new Color32(128, 128, 128, 255);
                if (x < 24 && y < 24) c = new Color32(120, 80, 40, 255);                       // hull: uv 0..0.375
                else if (x >= 32 && y >= 32) c = y >= 44 && y < 52 ? new Color32(255, 255, 255, 255) : new Color32(200, 20, 20, 255);   // flag: uv 0.5..1
                px[x + y * 64] = c;
            }
        t.SetPixels32(px); t.Apply();
        return t;
    }

    static bool Same(Color32[] a, Color32[] b)
    {
        for (int i = 0; i < a.Length; i++) if (a[i].r != b[i].r || a[i].g != b[i].g || a[i].b != b[i].b || a[i].a != b[i].a) return false;
        return true;
    }

    static void CheckAnimatedAtlasSharing()
    {
        // Both materials sample the same area of their image, so sharing would leave no exclusive flag texels.
        float[] uv = { 0.125f, 0.125f, 0.875f, 0.875f };
        var shader = Shader.Find("Standard");
        var hull = new Material(shader) { name = "hull" };
        var cloth = new Material(shader) { name = "cloth" };

        void Bake(string bone, bool tint, bool share)
        {
            var root = Model(bone, uv, uv, twoRenderers: true);
            var renderers = root.GetComponentsInChildren<SkinnedMeshRenderer>();
            renderers[0].sharedMaterial = hull;
            renderers[1].sharedMaterial = cloth;
            var sources = new List<KeyValuePair<string, Texture2D>>
            {
                new KeyValuePair<string, Texture2D>(hull.name, Atlas()),
                new KeyValuePair<string, Texture2D>(cloth.name, Atlas())
            };
            string id = AtlasCellRules.AlbedoContentId(sources[0].Value.EncodeToPNG(), tga: false);
            var cfg = new BakeConfig { atlasMaxDim = 128, empireFlags = tint, albedoBrightness = 1, albedoSaturation = 1 };
            var atlas = UniversalBaker.BuildSharedAtlasAndRemap(root, sources, new[] { id, id }, "drill-repeat", cfg, null, out var meshes);
            bool uvShared = meshes.Count == 2 && meshes[0].uv.SequenceEqual(meshes[1].uv);
            var mask = EmpireFlagBake.Apply(root, atlas, "drill-repeat", tint);
            string mode = bone + (tint ? " with tint on" : " with tint off");
            Check("animated duplicate cloth: " + mode + (share ? " shares the cell" : " keeps separate cells and produces a mask"),
                atlas.width == (share ? 64 : 128) && uvShared == share && (mask != null) == !share);
        }

        Bake("Flag", false, true);
        Bake("Flag", true, false);
        Bake("Banner", false, false);
    }

    static void CheckAnimatedSharedBanner(float[] hullUv, float[] clothUv)
    {
        const string prefix = "[Factory] drill-banner-overlap ";
        const string hint = "Ticking \"Tint Flag in owner's colour\"";
        string warning = null;
        void Capture(string message, string stack, LogType type)
        {
            if (type == LogType.Warning && message.StartsWith(prefix, StringComparison.Ordinal)) warning = message;
        }
        Application.logMessageReceived += Capture;
        try
        {
            var flagOverlap = Model("Flag", hullUv, clothUv, bannerUv: clothUv);
            Check("animated: overlap with Flag prevents Banner tint and the warning names the box",
                EmpireFlagBake.Apply(flagOverlap, Atlas(), "drill-banner-overlap", false) == null && warning?.Contains(hint) == true);
            var sharedCloth = Atlas();
            Check("animated: enabling Flag tint masks the shared cloth",
                EmpireFlagBake.Apply(flagOverlap, sharedCloth, "drill-banner-overlap", true) != null);
            var sharedTexel = sharedCloth.GetPixels32()[40 + 36 * 64];
            Check("animated: cloth a banner and a tinted flag share is plain white, the banner's rule (" + sharedTexel.r + ")",
                sharedTexel.r == 255 && sharedTexel.g == 255 && sharedTexel.b == 255 && sharedTexel.a == 255);

            var hullOverlap = Model("Flag", hullUv, clothUv, bannerUv: hullUv);
            warning = null;
            Check("animated: overlap with the hull gives no Flag hint, even when the mesh has a Flag part",
                EmpireFlagBake.Apply(hullOverlap, Atlas(), "drill-banner-overlap", false) == null &&
                warning?.Contains("shared atlas texel") == true && !warning.Contains(hint));
        }
        finally { Application.logMessageReceived -= Capture; }
    }

    static void CheckAnimatedLargeAtlas()
    {
        float[] uv = { 0.125f, 0.125f, 0.875f, 0.875f };
        var root = Model("Flag", uv, uv, twoRenderers: true);
        var renderers = root.GetComponentsInChildren<SkinnedMeshRenderer>();
        var shader = Shader.Find("Standard");
        renderers[0].sharedMaterial = new Material(shader) { name = "hull" };
        renderers[1].sharedMaterial = new Material(shader) { name = "cloth" };

        // A wide, short texture exercises the 8192 limit while keeping the fixture small.
        var hullColor = new Color32(40, 100, 180, 255);
        var clothColor = new Color32(128, 40, 100, 255);
        Texture2D Solid(int width, Color32 color)
        {
            var texture = new Texture2D(width, 32, TextureFormat.RGBA32, false);
            texture.SetPixels32(Enumerable.Repeat(color, width * texture.height).ToArray());
            texture.Apply();
            return texture;
        }
        var sources = new List<KeyValuePair<string, Texture2D>>
        {
            new KeyValuePair<string, Texture2D>("hull", Solid(8192, hullColor)),
            new KeyValuePair<string, Texture2D>("cloth", Solid(32, clothColor))
        };
        var cfg = new BakeConfig { atlasMaxDim = 8192, albedoBrightness = 1, albedoSaturation = 1 };
        var atlas = UniversalBaker.BuildSharedAtlasAndRemap(root, sources, null, "drill-atlas-8192", cfg, null, out var meshes);
        Check($"animated atlas uses the 8192 size ({atlas.width}x{atlas.height})",
            Mathf.Max(atlas.width, atlas.height) == 8192 && atlas.mipmapCount == 1);
        bool Samples(Mesh mesh, Color32 expected)
        {
            var center = mesh.uv.Aggregate(Vector2.zero, (sum, point) => sum + point) / mesh.vertexCount;
            Color32 actual = atlas.GetPixelBilinear(center.x, center.y);
            return actual.Equals(expected);
        }
        Check("animated 8192 atlas UVs sample each material's own cell", meshes.Count == 2 &&
            Samples(meshes[0], hullColor) && Samples(meshes[1], clothColor));
    }

    static void StaticExtractionSelection()
    {
        const string name = "__flag_drill_static";
        const string cache = "Assets/FactorySource/" + name + "/";
        const string marked = cache + "static-flags/";
        const string selection = cache + name + ".extract.last.txt";
        const string markedStamp = marked + name + ".extract.args.txt";
        const string geometry = "\nv 0 0 0\nv 1 0 0\nv 0 1 0\nvt 0 0\nvt 1 0\nvt 0 1\nf 1/1 2/2 3/3\n";
        string bannerSource = Path.GetFullPath("flag-drill-banner.glb");
        var model = new HafModel { Scene = 0 };
        model.Materials.Add(new HafMaterial { Name = "Cloth", BaseColorFactor = new[] { 0.75, 0.2, 0.2, 1.0 } });
        model.Meshes.Add(new HafMesh
        {
            Name = "Cloth",
            Primitives = { new HafPrimitive
            {
                Material = 0, VertexCount = 3, Indices = new[] { 0, 1, 2 },
                Positions = new float[] { 0, 0, 0, 1, 0, 0, 0, 1, 0 },
                Uv0 = new float[] { 0, 0, 1, 0, 0, 1 },
                Joints = new ushort[12], Weights = new float[] { 1, 0, 0, 0, 1, 0, 0, 0, 1, 0, 0, 0 }
            } }
        });
        model.Nodes.Add(new HafNode { Name = "Cloth", Mesh = 0, Skin = 0 });
        model.Nodes.Add(new HafNode { Name = "Banner" });
        model.Skins.Add(new HafSkin { Joints = new[] { 1 } });
        model.Scenes.Add(new HafScene { Nodes = { 0, 1 } });
        GlbWriter.Write(model, bannerSource);

        var cfg = new BakeConfig { resourceName = name, modelFile = bannerSource, reuseExtracted = true, atlasMaxDim = 128 };
        var banner = UniversalBaker.Build(cfg);
        Check("static Factory: a Banner GLB extracts into the marked folder and bakes a mask with the box clear",
            banner.ok && !string.IsNullOrEmpty(banner.tintMaskGuid) && File.Exists(selection) && File.ReadAllText(selection) == "static-flags");
        if (!banner.ok) throw new InvalidOperationException(banner.error);
        // the bake end to end: the banner's material is a red colour (0.75, 0.2, 0.2), and the SAVED atlas holds white there
        var bakedAtlas = AssetDatabase.LoadAssetAtPath<Texture2D>("Assets/Resources/" + name + "_Atlas.asset");
        if (bakedAtlas == null) Check("static Factory: the banner bake saved an atlas", false);
        else
        {
            var target = RenderTexture.GetTemporary(bakedAtlas.width, bakedAtlas.height, 0, RenderTextureFormat.ARGB32, RenderTextureReadWrite.sRGB);
            var previous = RenderTexture.active;
            Graphics.Blit(bakedAtlas, target);
            RenderTexture.active = target;
            var copy = new Texture2D(bakedAtlas.width, bakedAtlas.height, TextureFormat.RGBA32, false);
            copy.ReadPixels(new Rect(0, 0, bakedAtlas.width, bakedAtlas.height), 0, 0); copy.Apply();
            RenderTexture.active = previous; RenderTexture.ReleaseTemporary(target);
            var saved = copy.GetPixels32(); int white = 0;
            foreach (var c in saved) if (c.r >= 250 && c.g >= 250 && c.b >= 250) white++;
            var mid = saved[bakedAtlas.width / 2 + (bakedAtlas.height / 2) * bakedAtlas.width];
            Check("static Factory: the saved atlas of a banner with a red material is plain white where the banner samples (" +
                  bakedAtlas.width + " x " + bakedAtlas.height + " " + bakedAtlas.format + ", centre " + mid.r + "," + mid.g + "," + mid.b + ", white texels " + white + " of " + saved.Length + ")",
                mid.r >= 250 && mid.g >= 250 && mid.b >= 250 && white > 0);
            UnityEngine.Object.DestroyImmediate(copy);
        }

        string editedAlbedo = Directory.GetFiles(marked, "*_albedo.tga")[0];
        byte[] editedPixels = File.ReadAllBytes(editedAlbedo);
        editedPixels[18] ^= 0x40; // edit the first pixel after the TGA header
        File.WriteAllBytes(editedAlbedo, editedPixels);
        string previousStamp = File.ReadAllText(markedStamp);
        string previousMtl = File.ReadAllText(marked + name + ".mtl");
        string broken = Path.GetFullPath("flag-drill-broken.glb");
        File.WriteAllText(broken, "broken GLB");
        cfg.modelFile = broken;
        cfg.empireFlags = true;
        var failedConversion = UniversalBaker.Build(cfg);
        Check("static Factory: a failed converter leaves the marked stamp, material table and edited albedo intact",
            !failedConversion.ok && failedConversion.error?.Contains("GLB conversion failed") == true &&
            File.Exists(markedStamp) && File.ReadAllText(markedStamp) == previousStamp &&
            File.Exists(marked + name + ".mtl") && File.ReadAllText(marked + name + ".mtl") == previousMtl &&
            File.Exists(editedAlbedo) && File.ReadAllBytes(editedAlbedo).SequenceEqual(editedPixels));

        string plain = Path.GetFullPath("flag-drill-plain.obj");
        File.WriteAllText(plain, geometry);
        cfg.modelFile = plain;
        cfg.empireFlags = false;
        var shared = UniversalBaker.Build(cfg);
        Check("static Factory: baking a plain source records the shared extraction",
            shared.ok && string.IsNullOrEmpty(shared.tintMaskGuid) && File.Exists(selection) && File.ReadAllText(selection) == "shared");

        using (new FileStream(plain, FileMode.Open, FileAccess.Read, FileShare.None))
        {
            var rejected = UniversalBaker.Build(cfg);
            Check("static Factory: a locked named source fails even with a reusable cache",
                !rejected.ok && rejected.error?.Contains("cannot be opened") == true && File.ReadAllText(selection) == "shared");
        }

        File.SetLastWriteTimeUtc(markedStamp, DateTime.UtcNow.AddMinutes(5));
        cfg.modelFile = "";
        var reused = UniversalBaker.Build(cfg);
        Check("static Factory: an empty source ignores the newer Banner stamp and reuses the last successful extraction",
            reused.ok && string.IsNullOrEmpty(reused.tintMaskGuid) && File.ReadAllText(selection) == "shared");

        cfg.empireFlags = true;
        var refused = UniversalBaker.Build(cfg, _ => RegistryRules.SaveOutcome.Refused);
        Check("static Factory: a registry refusal leaves the last successful extraction selected",
            refused.commitFailed && File.ReadAllText(selection) == "shared");
    }

    // NATION FLAGS (the Factory's "Nation flag on the Flag part"): a Vehicle Lab shaped file - a hull on the Root joint, a
    // cloth on the Flag joint with a mapping of its own - through the Factory's static bake, the box off and on.
    // `cloth`: "flat" = a flat-colour material (its atlas cell is one colour, read at its centre), "textured" = a material
    // with a picture, mapped exactly 0..1, "inset" = the same picture mapped 0.1..0.9, "unmapped" = flat with every
    // texture coordinate at one point (the picture is projected), "wrapped" = textured with a mapping that crosses a
    // tile edge (0.5..1.5: the picture is projected). "shared" uses the same inset picture for the hull and cloth.
    static string NationSource(string cloth)
    {
        string path = Path.GetFullPath("flag-drill-nation-" + cloth + ".glb");
        var model = new HafModel { Scene = 0 };
        model.Materials.Add(new HafMaterial { Name = "Hull", BaseColorFactor = new[] { 0.3, 0.25, 0.2, 1.0 } });
        var clothMaterial = new HafMaterial { Name = "Cloth", BaseColorFactor = new[] { 0.9, 0.9, 0.9, 1.0 } };
        bool sharedPicture = cloth == "shared";
        bool cutoutPage = cloth == "cutout-page";
        float[] insetUv = { 0.1f, 0.9f, 0.9f, 0.9f, 0.9f, 0.1f, 0.1f, 0.1f };
        if (cloth == "textured" || cloth == "inset" || cloth == "wrapped" || sharedPicture || cutoutPage || cloth.StartsWith("staff", StringComparison.Ordinal))
        {
            int width = cutoutPage ? TexturePageRules.MinPictureSide : 32;
            var picture = new Texture2D(width, 16, TextureFormat.RGBA32, false);
            var px = new Color32[width * 16];
            for (int i = 0; i < px.Length; i++)
                px[i] = i / width < 8 ? new Color32(200, 30, 30, cutoutPage ? (byte)32 : (byte)255) : new Color32(30, 30, 200, 255);
            picture.SetPixels32(px); picture.Apply();
            model.Images.Add(new HafImage { Name = "cloth", MimeType = "image/png", Bytes = picture.EncodeToPNG() });
            UnityEngine.Object.DestroyImmediate(picture);
            model.Textures.Add(new HafTexture { Source = 0 });
            clothMaterial.BaseColorFactor = new[] { 1.0, 1.0, 1.0, 1.0 };
            clothMaterial.BaseColorTexture = 0;
            if (sharedPicture)
            {
                model.Materials[0].BaseColorFactor = clothMaterial.BaseColorFactor;
                model.Materials[0].BaseColorTexture = 0;
            }
        }
        model.Materials.Add(clothMaterial);
        ushort[] On(int joint, int vertices) { var j = new ushort[vertices * 4]; for (int i = 0; i < vertices; i++) j[i * 4] = (ushort)joint; return j; }
        float[] Full(int vertices) { var w = new float[vertices * 4]; for (int i = 0; i < vertices; i++) w[i * 4] = 1f; return w; }
        // the file is Y up: the hull lies on the ground and stands one high, the cloth flies above it, two wide and one high
        var ship = new HafMesh { Name = "Ship" };
        model.Meshes.Add(ship);
        // "alone": a model that is nothing but its flag - the cut is refused (there would be no body) and the bake goes on whole
        if (cloth != "alone")
            ship.Primitives.Add(
                new HafPrimitive
                {
                    Material = 0, VertexCount = 8, Indices = new[] { 0, 1, 2, 0, 2, 3, 4, 5, 6, 4, 6, 7 },
                    Positions = new float[] { -2, 0, -1, 2, 0, -1, 2, 0, 1, -2, 0, 1,   -2, 0, 0, 2, 0, 0, 2, 1, 0, -2, 1, 0 },
                    Uv0 = sharedPicture ? insetUv.Concat(insetUv).ToArray()
                        : new float[] { 0, 0, 1, 0, 1, 1, 0, 1,   0, 0, 1, 0, 1, 1, 0, 1 },
                    Joints = On(0, 8), Weights = Full(8)
                });
        // a flagstaff at the cloth's left side as the file maps it (x = 0) or at its right (x = 2): a pole of one face
        if (cloth.StartsWith("staff", StringComparison.Ordinal))
        {
            float x = cloth == "staff-right" ? 2f : 0f;
            ship.Primitives.Add(
                new HafPrimitive
                {
                    Material = 0, VertexCount = 3, Indices = new[] { 0, 1, 2 }, Positions = new float[] { x, 0, 0.01f, x, 4, 0.01f, x, 4, 0.02f },
                    Uv0 = new float[] { 0, 0, 1, 0, 1, 1 }, Joints = On(0, 3), Weights = Full(3)
                });
        }
        ship.Primitives.Add(
                new HafPrimitive
                {
                    Material = 1, VertexCount = 4, Indices = new[] { 0, 1, 2, 0, 2, 3 },
                    Positions = new float[] { 0, 2, 0, 2, 2, 0, 2, 3, 0, 0, 3, 0 },
                    // a glTF picture's top row is v = 0: the cloth's upper edge (y = 3) is the picture's top
                    Uv0 = cloth == "unmapped" ? new float[8]
                        : cloth == "inset" || sharedPicture ? insetUv
                        : cloth == "staff-turned" ? new float[] { 0, 0, 1, 0, 1, 1, 0, 1 }   // upside down
                        : cloth == "wrapped" ? new float[] { 0.5f, 1, 1.5f, 1, 1.5f, 0, 0.5f, 0 }
                        : new float[] { 0, 1, 1, 1, 1, 0, 0, 0 },
                    Joints = On(1, 4), Weights = Full(4)
                });
        model.Nodes.Add(new HafNode { Name = "Ship", Mesh = 0, Skin = 0 });
        model.Nodes.Add(new HafNode { Name = "Root", Children = { 2 } });   // the joints of one skin hang under one root
        model.Nodes.Add(new HafNode { Name = "Flag", Parent = 1 });
        model.Skins.Add(new HafSkin { Joints = new[] { 1, 2 } });
        model.Scenes.Add(new HafScene { Nodes = { 0, 1 } });
        GlbWriter.Write(model, path);
        return path;
    }

    // Every triangle of the meshes as text: its three corners (position and texture coordinate), the corners in a fixed order.
    static List<string> Soup(params Mesh[] meshes) => Soup(true, meshes);
    static List<string> Soup(bool withUv, params Mesh[] meshes)
    {
        var all = new List<string>();
        foreach (var m in meshes)
        {
            if (m == null) continue;
            var v = m.vertices; var u = m.uv; var t = m.triangles;
            for (int i = 0; i + 2 < t.Length; i += 3)
            {
                var corners = new List<string>();
                for (int k = 0; k < 3; k++)
                {
                    int vi = t[i + k];
                    corners.Add(v[vi].x.ToString("0.0000") + "," + v[vi].y.ToString("0.0000") + "," + v[vi].z.ToString("0.0000") + (withUv ? "|" + u[vi].x.ToString("0.00000") + "," + u[vi].y.ToString("0.00000") : ""));
                }
                corners.Sort(StringComparer.Ordinal);
                all.Add(string.Join(" ", corners));
            }
        }
        all.Sort(StringComparer.Ordinal);
        return all;
    }

    static Mesh Baked(string name, string suffix) => AssetDatabase.LoadAssetAtPath<Mesh>("Assets/Resources/" + name + suffix + ".asset");
    static List<string> Renderers(string path)
    {
        var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(path);
        return prefab == null ? null : prefab.GetComponentsInChildren<SkinnedMeshRenderer>(true).Select(r => r.sharedMesh != null ? r.sharedMesh.name : "(none)").OrderBy(n => n, StringComparer.Ordinal).ToList();
    }

    static void StaticSharedFlagAlbedo()
    {
        const string name = "__flag_drill_shared_picture";
        var cfg = new BakeConfig { resourceName = name, modelFile = NationSource("shared"), atlasMaxDim = 128 };
        (Vector2 hull, Vector2 flag) CellCenters()
        {
            var mesh = Baked(name, "_ModelMesh");
            var vertices = mesh.vertices;
            var uv = mesh.uv;
            // The fixture's hull sits below the middle of its height and the flag sits above it.
            float split = mesh.bounds.center.z;
            Vector2 Center(IEnumerable<int> indices)
            {
                var coords = indices.Select(i => uv[i]).ToArray();
                return new Vector2((coords.Min(p => p.x) + coords.Max(p => p.x)) / 2f,
                    (coords.Min(p => p.y) + coords.Max(p => p.y)) / 2f);
            }
            var all = Enumerable.Range(0, vertices.Length);
            return (Center(all.Where(i => vertices[i].z < split)), Center(all.Where(i => vertices[i].z > split)));
        }

        var original = UniversalBaker.Build(cfg);
        if (!original.ok) throw new InvalidOperationException(original.error);
        var (originalHull, originalFlag) = CellCenters();
        Check("static Factory: untinted hull and flag using the same picture share a cell",
            (originalHull - originalFlag).sqrMagnitude < 1e-8f && string.IsNullOrEmpty(original.tintMaskGuid));

        cfg.empireFlags = true;
        var tinted = UniversalBaker.Build(cfg);
        if (!tinted.ok) throw new InvalidOperationException(tinted.error);
        var (hull, flag) = CellCenters();
        var mask = AssetDatabase.LoadAssetAtPath<Texture2D>("Assets/Resources/" + name + "_TintMask.asset");
        float hullMask = mask == null ? -1f : mask.GetPixelBilinear(hull.x, hull.y).r;
        float flagMask = mask == null ? -1f : mask.GetPixelBilinear(flag.x, flag.y).r;
        Check($"static Factory: the shared picture gets a mask on the flag only (hull {hullMask:G3}, flag {flagMask:G3})",
            (hull - flag).sqrMagnitude > 1e-8f && !string.IsNullOrEmpty(tinted.tintMaskGuid) && hullMask == 0f && flagMask == 1f);
    }

    // TWO CALLS OF THE STATIC BAKE that only Unity compiles, each held by what the bake WRITES (the critical review of
    // 2026-12-26 planted a one-line defect at both and no drill failed; the rules behind them are the unit suite's):
    // PackCells' "same repeats" (UniversalBaker.PackCells: materials of one picture share a cell only with the same
    // repeats on BOTH axes) and the join of the corners the fold wrote twice (UniversalBaker.RecalculateNormalsAcrossSeams,
    // which the bake reaches only where it works normals out itself: here the winding fix). One model, file Y up,
    // front to back along Z:
    //   Wall, Wall2  one picture (32 x 96), each a quad mapped 0..1 x 0..1                  -> one cell for both
    //   Tower        the same picture, mapped 0..1 across and 0..3 down: tiled down; three tiles are more than the
    //                96 px picture has 48 px strips, so its cell holds 2 whole repeats (no range of the picture:
    //                AtlasTileRules.Window says no, and the window is no part of its key) -> a cell of its own, by
    //                its repeats alone. (Mapped 0..2 it sat on the window's own limit since 2026-12-29: a cell of
    //                its own by its window too, and "same repeats" was no longer what this drill held.)
    //   Roof         a picture of its own on two slopes that meet at a ridge; the mapping runs 0.5..1 up one slope and
    //                1..1.5 down the other, so the ridge lies on a tile edge and the fold writes its two vertices twice
    static string CellsAndSeamSource()
    {
        string path = Path.GetFullPath("flag-drill-cells-seam.glb");
        var model = new HafModel { Scene = 0 };
        byte[] Picture(int w, int h, Color32 top, Color32 bottom)
        {
            var picture = new Texture2D(w, h, TextureFormat.RGBA32, false);
            var px = new Color32[w * h];
            for (int i = 0; i < px.Length; i++) px[i] = (i / w) < h / 2 ? bottom : top;
            picture.SetPixels32(px); picture.Apply();
            byte[] png = picture.EncodeToPNG();
            UnityEngine.Object.DestroyImmediate(picture);
            return png;
        }
        model.Images.Add(new HafImage { Name = "wall", MimeType = "image/png", Bytes = Picture(32, 96, new Color32(200, 30, 30, 255), new Color32(30, 30, 200, 255)) });
        model.Images.Add(new HafImage { Name = "roof", MimeType = "image/png", Bytes = Picture(32, 32, new Color32(40, 160, 60, 255), new Color32(220, 200, 40, 255)) });
        model.Textures.Add(new HafTexture { Source = 0 });
        model.Textures.Add(new HafTexture { Source = 1 });
        foreach (string material in new[] { "Wall", "Wall2", "Tower" }) model.Materials.Add(new HafMaterial { Name = material, BaseColorTexture = 0 });
        model.Materials.Add(new HafMaterial { Name = "Roof", BaseColorTexture = 1 });
        var body = new HafMesh { Name = "Body" };
        model.Meshes.Add(body);
        // the three walls: a quad each at the model's front (z = 1), one above the other, facing forward
        for (int wall = 0; wall < 3; wall++)
        {
            float y0 = wall * 2f, y1 = y0 + 1f, vTop = wall == 2 ? 3f : 1f;
            body.Primitives.Add(new HafPrimitive
            {
                Material = wall, VertexCount = 4, Indices = new[] { 0, 1, 2, 0, 2, 3 },
                Positions = new float[] { 0, y0, 1, 1, y0, 1, 1, y1, 1, 0, y1, 1 },
                Normals = new float[] { 0, 0, 1, 0, 0, 1, 0, 0, 1, 0, 0, 1 },
                Uv0 = new float[] { 0, vTop, 1, vTop, 1, 0, 0, 0 }
            });
        }
        // the roof: eaves at y = 6 (z = -1 and z = 1), the ridge at y = 7 along x; the two slopes cut the same way
        // seen from the ridge, so whatever weight a face has in a normal, the ridge's is straight up
        const float s = 0.70710678f;
        body.Primitives.Add(new HafPrimitive
        {
            Material = 3, VertexCount = 6, Indices = new[] { 0, 2, 3, 0, 3, 1, 4, 3, 2, 4, 5, 3 },
            Positions = new float[] { 0, 6, -1, 1, 6, -1,   0, 7, 0, 1, 7, 0,   0, 6, 1, 1, 6, 1 },
            Normals = new float[] { 0, s, -s, 0, s, -s,   0, 1, 0, 0, 1, 0,   0, s, s, 0, s, s },
            Uv0 = new float[] { 0.5f, 0.25f, 0.5f, 0.75f,   1f, 0.25f, 1f, 0.75f,   1.5f, 0.25f, 1.5f, 0.75f }
        });
        model.Nodes.Add(new HafNode { Name = "Body", Mesh = 0 });
        model.Scenes.Add(new HafScene { Nodes = { 0 } });
        GlbWriter.Write(model, path);
        return path;
    }

    static void StaticCellsAndFoldSeam()
    {
        const string name = "__flag_drill_cells_seam";
        string cellsLine = null;
        void Hear(string message, string stack, LogType type) { if (message.StartsWith("[Factory] " + name + " one atlas cell per picture", StringComparison.Ordinal)) cellsLine = message; }
        Application.logMessageReceived += Hear;
        BakeResult result;
        try { result = UniversalBaker.Build(new BakeConfig { resourceName = name, modelFile = CellsAndSeamSource(), atlasMaxDim = 256, windingFix = true }); }
        finally { Application.logMessageReceived -= Hear; }
        var mesh = result.ok ? Baked(name, "_ModelMesh") : null;
        if (mesh == null) { Check("static cells and seam: the bake of the four-material model succeeds (" + result.error + ")", false); return; }
        var v = mesh.vertices; var uv = mesh.uv; var n = mesh.normals;
        float height = mesh.bounds.max.z;   // the bake stands the model on z = 0, its height (7 in the file) along z
        // a part's vertices by how high they stand: walls at 0..1, 2..3, 4..5 of 7, the roof from 6 up
        List<int> Part(float from, float to) => Enumerable.Range(0, v.Length).Where(i => v[i].z >= height * from / 7f - 1e-3f && v[i].z <= height * to / 7f + 1e-3f).ToList();
        Vector2 Centre(List<int> part) => part.Count == 0 ? new Vector2(-1f, -1f)
            : new Vector2((part.Min(i => uv[i].x) + part.Max(i => uv[i].x)) * 0.5f, (part.Min(i => uv[i].y) + part.Max(i => uv[i].y)) * 0.5f);
        List<int> wall = Part(0f, 1f), wall2 = Part(2f, 3f), tower = Part(4f, 5f), roof = Part(6f, 7f);
        Vector2 cWall = Centre(wall), cWall2 = Centre(wall2), cTower = Centre(tower);
        Check("static cells: two materials of one picture with the same repeats share a cell, and the one with two repeats of the same picture down its cell has a cell of its own (centres " +
              cWall.ToString("0.0000") + " " + cWall2.ToString("0.0000") + " " + cTower.ToString("0.0000") + "; " + (cellsLine ?? "no line about shared cells") + ")",
            wall.Count > 0 && wall2.Count > 0 && tower.Count > 0 && (cWall - cWall2).sqrMagnitude < 1e-8f && (cTower - cWall).sqrMagnitude > 1e-4f);

        // the ridge: the two highest places of the model, each written twice by the fold (one corner per slope, with
        // texture coordinates of its own), and the two corners of a place carry ONE normal, across both slopes
        var ridge = roof.Where(i => v[i].z > height - 1e-3f).ToList();
        var places = ridge.GroupBy(i => Mathf.RoundToInt(v[i].x * 1000f) + "," + Mathf.RoundToInt(v[i].y * 1000f)).ToList();
        bool twice = places.Count == 2 && places.All(g => g.Count() == 2 && (uv[g.First()] - uv[g.Last()]).sqrMagnitude > 1e-6f);
        bool oneNormal = twice && places.All(g => (n[g.First()] - n[g.Last()]).sqrMagnitude < 1e-8f && n[g.First()].z > 0.999f);
        bool slopes = roof.Count == 8 && roof.Except(ridge).All(i => n[i].z > 0.6f && n[i].z < 0.8f);   // the eaves keep their slope's own normal (0.707 up)
        Check("static seam: the fold wrote the roof's two ridge vertices twice (" + ridge.Count + " corners at " + places.Count + " places, " + roof.Count + " roof vertices), and with the winding fix both corners of each carry one normal, straight up between the slopes (z " +
              string.Join(" ", ridge.Select(i => n[i].z.ToString("0.000", System.Globalization.CultureInfo.InvariantCulture))) + "; eaves " +
              string.Join(" ", roof.Except(ridge).Select(i => n[i].z.ToString("0.000", System.Globalization.CultureInfo.InvariantCulture))) + ")",
            twice && oneNormal && slopes);
    }

    static void NationFlagBakes()
    {
        foreach (string cloth in new[] { "flat", "textured", "inset", "unmapped", "wrapped" })
        {
            string name = "__flag_drill_nation_" + cloth;
            string chunkName = NationFlagRules.FlagChunkOf(name), pictureName = NationFlagRules.PictureMeshOf(name);
            string model = "Assets/Resources/" + name + "_Model.prefab", split = UniversalBaker.SplitPrefabPath(name);
            var cfg = new BakeConfig { resourceName = name, modelFile = NationSource(cloth), reuseExtracted = true, atlasMaxDim = 128, empireFlags = true };

            // A: the owner's colour alone - the bake as it was
            var a = UniversalBaker.Build(cfg);
            if (!a.ok) { Check("nation " + cloth + ": the bake with the box clear succeeds (" + a.error + ")", false); continue; }
            var whole = Baked(name, "_ModelMesh");
            var soupA = Soup(whole); var placesA = Soup(false, whole);
            int facesA = whole.triangles.Length / 3;
            byte[] atlasA = AssetDatabase.LoadAssetAtPath<Texture2D>("Assets/Resources/" + name + "_Atlas.asset").GetRawTextureData();
            Check("nation " + cloth + ": box clear - one mesh of 6 faces, no flag piece, no picture copy, the skeleton baked from the model's own prefab",
                facesA == 6 && Baked(name, "_ModelMesh_Flag") == null && Baked(name, "_NationFlagMesh") == null && !File.Exists(split) &&
                Amplitude.Mercury.Animation.Skeleton.LastPrefab == name + "_Model");

            // B: both boxes
            cfg.nationFlags = true;
            var b = UniversalBaker.Build(cfg);
            if (!b.ok) { Check("nation " + cloth + ": the bake with the box ticked succeeds (" + b.error + ")", false); continue; }
            Mesh body = Baked(name, "_ModelMesh"), chunk = Baked(name, "_ModelMesh_Flag"), picture = Baked(name, "_NationFlagMesh");
            bool three = body != null && chunk != null && picture != null;
            Check("nation " + cloth + ": box ticked - the body (4 faces), the flag piece (2) and its picture copy (2), named as the plugin looks for them",
                three && body.triangles.Length == 12 && chunk.triangles.Length == 6 && picture.triangles.Length == 6 && chunk.name == chunkName && picture.name == pictureName && body.name == name + "_ModelMesh");
            if (!three) continue;
            // a flag mapped exactly 0..1: the bake's fold puts its far edge on the near edge of the cell (with the box clear,
            // every corner of this cloth reads one texel). The flag piece is placed without the fold, so there the texture
            // coordinates differ, on purpose; everywhere else the two bakes agree to the coordinate.
            if (cloth == "textured")
                Check("nation " + cloth + ": body and flag piece together are, face for face, the mesh the bake made with the box clear (a flag mapped exactly 0..1: its texture coordinates are not folded onto one edge)",
                    Soup(false, body, chunk).SequenceEqual(placesA));
            else
                Check("nation " + cloth + ": body and flag piece together are, face for face and coordinate for coordinate, the mesh the bake made with the box clear",
                    Soup(body, chunk).SequenceEqual(soupA));
            Check("nation " + cloth + ": the atlas and the flag mask are what they were",
                AssetDatabase.LoadAssetAtPath<Texture2D>("Assets/Resources/" + name + "_Atlas.asset").GetRawTextureData().SequenceEqual(atlasA) && b.tintMaskGuid == a.tintMaskGuid && !string.IsNullOrEmpty(b.tintMaskGuid));
            var pv = picture.vertices; var pu = picture.uv; var cv = chunk.vertices;
            Check("nation " + cloth + ": the picture copy has the flag piece's vertices, bone weights and bind pose",
                pv.Length == cv.Length && pv.Zip(cv, (p, c) => (p - c).sqrMagnitude < 1e-10f).All(same => same) &&
                picture.boneWeights.Length == pv.Length && picture.bindposes.Length == 1 && chunk.bindposes.Length == 1 && body.bindposes.Length == 1);
            float minU = pu.Min(x => x.x), maxU = pu.Max(x => x.x), minV = pu.Min(x => x.y), maxV = pu.Max(x => x.y);
            int top = Enumerable.Range(0, pv.Length).OrderByDescending(i => pv[i].z).First(), bottom = Enumerable.Range(0, pv.Length).OrderBy(i => pv[i].z).First();
            Check("nation " + cloth + ": its texture coordinates run 0..1 across the picture, the picture's top on the cloth's upper edge (" + minU + ".." + maxU + ", " + minV + ".." + maxV + ")",
                Mathf.Abs(minU) < 1e-3f && Mathf.Abs(maxU - 1f) < 1e-3f && Mathf.Abs(minV) < 1e-3f && Mathf.Abs(maxV - 1f) < 1e-3f && pu[top].y > 0.999f && pu[bottom].y < 0.001f);
            var cu = chunk.uv;
            bool onePoint = cu.All(x => (x - cu[0]).sqrMagnitude < 1e-12f);
            bool flatCell = cloth == "flat" || cloth == "unmapped";
            float spanU = cu.Max(x => x.x) - cu.Min(x => x.x), spanV = cu.Max(x => x.y) - cu.Min(x => x.y);
            // "wrapped" is left to the comparison above: across a tile edge the fold stands as the bake makes it, and this
            // cloth's corners (0.5 and 1.5, 0 and 1) all fold onto one texel, with the box clear as with it ticked
            if (cloth != "wrapped")
                Check("nation " + cloth + ": the flag piece reads the atlas " + (flatCell ? "at one point, the centre of its flat cell" : "across its cell (" + spanU + " x " + spanV + ")"),
                    flatCell ? onePoint : spanU > 0.1f && spanV > 0.1f);
            var inModel = Renderers(model); var inSplit = Renderers(split);
            Check("nation " + cloth + ": the model's prefab draws the body and the flag piece, never the picture copy; the skeleton is baked from a second prefab that holds all three",
                inModel != null && inSplit != null && inModel.SequenceEqual(new[] { name + "_ModelMesh", chunkName }.OrderBy(n => n, StringComparer.Ordinal)) &&
                inSplit.SequenceEqual(new[] { name + "_ModelMesh", chunkName, pictureName }.OrderBy(n => n, StringComparer.Ordinal)) &&
                Amplitude.Mercury.Animation.Skeleton.LastPrefab == name + "_Split");

            // C: the nation's flag alone - the Flag part is cut out and not tinted
            cfg.empireFlags = false;
            var c = UniversalBaker.Build(cfg);
            Check("nation " + cloth + ": with only this box ticked the flag piece and its copy are still shipped, and nothing takes the owner's colour",
                c.ok && string.IsNullOrEmpty(c.tintMaskGuid) && Baked(name, "_ModelMesh_Flag") != null && Baked(name, "_NationFlagMesh") != null &&
                Baked(name, "_ModelMesh").triangles.Length == 12);
            var placesC = c.ok ? Soup(false, Baked(name, "_ModelMesh"), Baked(name, "_ModelMesh_Flag")) : null;

            // D: both clear again - the pieces of the earlier bake do not outlive it
            cfg.nationFlags = false;
            var d = UniversalBaker.Build(cfg);
            Check("nation " + cloth + ": with the box cleared again the model is one mesh and the flag piece, its copy and the second prefab are gone",
                d.ok && Baked(name, "_ModelMesh") != null && Baked(name, "_ModelMesh").triangles.Length == 18 &&
                Baked(name, "_ModelMesh_Flag") == null && Baked(name, "_NationFlagMesh") == null && !File.Exists(split) &&
                Amplitude.Mercury.Animation.Skeleton.LastPrefab == name + "_Model");
            // geometry only: with every flag box clear the flag is not marked, so the materials, the atlas and the texture
            // coordinates are another bake's - the faces and where they stand are the same
            Check("nation " + cloth + ": this box alone moved no face - body and flag piece stand where the mesh of the bake with every box clear stands",
                d.ok && placesC != null && placesC.SequenceEqual(Soup(false, Baked(name, "_ModelMesh"))));
        }

        // The picture's left edge at the flagstaff (2026-12-16: a Soviet flag flew with its hammer and sickle at the loose
        // end): the same cloth with its staff on the mapping's left, on its right, and mapped upside down.
        foreach (string cloth in new[] { "staff-left", "staff-right", "staff-turned", "staff-mirror" })
        {
            string name = "__flag_drill_nation_" + cloth;
            string said = null;
            void Hear(string message, string stack, LogType type) { if (message.StartsWith("[Factory] " + name + " nation flag: ", StringComparison.Ordinal)) said = message; }
            Application.logMessageReceived += Hear;
            BakeResult r;
            try { r = UniversalBaker.Build(new BakeConfig { resourceName = name, modelFile = NationSource(cloth), reuseExtracted = true, atlasMaxDim = 128, nationFlags = true, nationFlagMirror = cloth == "staff-mirror" }); }
            finally { Application.logMessageReceived -= Hear; }
            Mesh body = r.ok ? Baked(name, "_ModelMesh") : null, picture = r.ok ? Baked(name, "_NationFlagMesh") : null;
            if (body == null || picture == null) { Check("nation " + cloth + ": the bake cuts the flag out (" + r.error + ")", false); continue; }
            // the pole's top is the highest corner of the body; the cloth's corners nearest to it across the ground are the staff's side
            var bv = body.vertices; var top = bv.OrderByDescending(v => v.z).First();
            var pv = picture.vertices; var pu = picture.uv;
            float Away(Vector3 v) => new Vector2(v.x - top.x, v.y - top.y).magnitude;
            float reach = pv.Max(Away), mid = (pv.Max(v => v.z) + pv.Min(v => v.z)) * 0.5f;
            bool right = Enumerable.Range(0, pv.Length).All(i => Mathf.Abs(pu[i].x - (Away(pv[i]) < reach * 0.5f != (cloth == "staff-mirror") ? 0f : 1f)) < 1e-3f && Mathf.Abs(pu[i].y - (pv[i].z > mid ? 1f : 0f)) < 1e-3f);
            Check("nation " + cloth + ": the picture's left edge is " + (cloth == "staff-mirror" ? "at the loose end, as the mirror box asks," : "at the flagstaff") + " and its top is up", right);
            Check("nation " + cloth + ": the bake log says so, and what it turned", said != null && said.Contains("taken for the flagstaff's") &&
                said.Contains("it was mirrored for that") == (cloth == "staff-right") && said.Contains("'Mirror the nation flag' is ticked") == (cloth == "staff-mirror") && said.Contains("upside down") == (cloth == "staff-turned"));
        }

        // A cut the bake refuses: the model is nothing but its flag. "Baked whole" must be the mesh the bake makes with
        // the box clear - the flat-colour cell read at its centre, not across its eight texels.
        {
            const string name = "__flag_drill_nation_alone";
            var cfg = new BakeConfig { resourceName = name, modelFile = NationSource("alone"), reuseExtracted = true, atlasMaxDim = 128, empireFlags = true };
            var a = UniversalBaker.Build(cfg);
            var soupA = a.ok ? Soup(Baked(name, "_ModelMesh")) : null;
            cfg.nationFlags = true;
            var b = UniversalBaker.Build(cfg);
            var whole = b.ok ? Baked(name, "_ModelMesh") : null;
            Check("nation alone: a model that is only its flag is baked whole - no flag piece, no copy, the mesh of the bake with the box clear to the coordinate (" + (a.ok && b.ok ? "ok" : a.error + " / " + b.error) + ")",
                a.ok && b.ok && whole != null && whole.triangles.Length == 6 && Baked(name, "_ModelMesh_Flag") == null && Baked(name, "_NationFlagMesh") == null &&
                Soup(whole).SequenceEqual(soupA) && whole.uv.All(x => (x - whole.uv[0]).sqrMagnitude < 1e-12f));
        }
    }

    // A REAL Vehicle Lab file through the same bake, by hand:
    //   HAF_FLAG_DRILL_NATION_GLB=<file.glb> [HAF_FLAG_DRILL_NATION_PICTURE=<flag.png> HAF_FLAG_DRILL_NATION_OUT=<folder>]
    //   [HAF_FLAG_DRILL_NATION_ROTATION=<y degrees>] [HAF_FLAG_DRILL_NATION_ATLAS=<max side>]
    // Says what the bake found, and how the picture lies on the Flag part: its extent, how much of the picture the
    // faces cover (1 = once, 2 = a part with two sides) and the longest edge of any face across the picture (a face
    // that spans the picture from side to side is a smear). With a picture it draws the copy from both sides.
    static void NationRealFile()
    {
        string glb = Environment.GetEnvironmentVariable("HAF_FLAG_DRILL_NATION_GLB");
        if (string.IsNullOrEmpty(glb)) return;
        const string name = "__flag_drill_nation_real";
        float.TryParse(Environment.GetEnvironmentVariable("HAF_FLAG_DRILL_NATION_ROTATION") ?? "0", System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out float yaw);
        if (!int.TryParse(Environment.GetEnvironmentVariable("HAF_FLAG_DRILL_NATION_ATLAS") ?? "", out int atlasMax)) atlasMax = 2048;
        var cfg = new BakeConfig { resourceName = name, modelFile = glb, reuseExtracted = false, atlasMaxDim = atlasMax, multiMesh = true, empireFlags = true, nationFlags = true, size = 4.5f, rotationEuler = new Vector3(0f, yaw, 0f) };
        var started = DateTime.UtcNow;
        var result = UniversalBaker.Build(cfg);
        Check("real file: the static bake with both flag boxes succeeds (" + (result.ok ? (DateTime.UtcNow - started).TotalSeconds.ToString("0") + " s" : result.error) + ")", result.ok);
        if (!result.ok) return;
        Mesh chunk = Baked(name, "_ModelMesh_Flag"), picture = Baked(name, "_NationFlagMesh");
        Check("real file: the Flag part was cut out and its picture copy made", chunk != null && picture != null);
        if (chunk == null || picture == null) return;
        var u = picture.uv; var t = picture.triangles;
        double covered = 0, longest = 0;
        for (int i = 0; i + 2 < t.Length; i += 3)
        {
            Vector2 a = u[t[i]], b = u[t[i + 1]], c = u[t[i + 2]];
            covered += Math.Abs((b.x - a.x) * (c.y - a.y) - (c.x - a.x) * (b.y - a.y)) * 0.5;
            longest = Math.Max(longest, Math.Max((b - a).magnitude, Math.Max((c - b).magnitude, (a - c).magnitude)));
        }
        var bodyMeshes = AssetDatabase.FindAssets(name + "_ModelMesh t:Mesh", new[] { "Assets/Resources" }).Select(g => AssetDatabase.LoadAssetAtPath<Mesh>(AssetDatabase.GUIDToAssetPath(g))).Where(m => m != null).ToList();
        log.AppendLine("INFO real file: " + (t.Length / 3) + " flag face(s), " + picture.vertexCount + " vertice(s); draw pieces " + string.Join(", ", bodyMeshes.Select(m => m.name.Substring(name.Length) + "=" + (m.triangles.Length / 3))) +
                       "; picture extent u " + u.Min(x => x.x).ToString("0.###") + ".." + u.Max(x => x.x).ToString("0.###") + " v " + u.Min(x => x.y).ToString("0.###") + ".." + u.Max(x => x.y).ToString("0.###") +
                       "; picture covered " + covered.ToString("0.###") + " time(s); longest face edge across the picture " + longest.ToString("0.###") +
                       "; flag piece bounds " + chunk.bounds.size.ToString("0.###"));
        string picturePath = Environment.GetEnvironmentVariable("HAF_FLAG_DRILL_NATION_PICTURE"), outDir = Environment.GetEnvironmentVariable("HAF_FLAG_DRILL_NATION_OUT");
        if (string.IsNullOrEmpty(picturePath) || string.IsNullOrEmpty(outDir)) return;
        var flag = new Texture2D(2, 2, TextureFormat.RGBA32, true) { wrapMode = TextureWrapMode.Clamp };
        flag.LoadImage(File.ReadAllBytes(picturePath));
        var flagMaterial = new Material(Shader.Find("Unlit/Texture")) { mainTexture = flag };
        var hullMaterial = new Material(Shader.Find("Unlit/Texture")) { mainTexture = AssetDatabase.LoadAssetAtPath<Texture2D>("Assets/Resources/" + name + "_Atlas.asset") };
        // the unit as the game draws it for a nation with a picture: every draw piece but the baked flag piece, and the picture copy
        var hull = bodyMeshes.Where(m => m.name != chunk.name).ToList();
        var whole = hull[0].bounds; foreach (var m in hull) whole.Encapsulate(m.bounds); whole.Encapsulate(picture.bounds);
        // the bake's frame: z is up. The view runs along the model's thinner horizontal side (its beam).
        Vector3 along = whole.size.x < whole.size.y ? Vector3.right : Vector3.up;
        Directory.CreateDirectory(outDir);
        foreach (string view in new[] { "ship", "flag" })
        {
            var framed = view == "ship" ? whole : picture.bounds;
            float half = Mathf.Max(framed.extents.z, whole.size.x < whole.size.y ? framed.extents.y : framed.extents.x) * 1.08f;
            foreach (float side in new[] { 1f, -1f })
            {
                var rt = new RenderTexture(1000, 1000, 24, RenderTextureFormat.ARGB32);
                var previous = RenderTexture.active;
                RenderTexture.active = rt;
                GL.Clear(true, true, new Color(0.35f, 0.4f, 0.45f, 1f));
                var eye = Matrix4x4.TRS(framed.center + along * side * (whole.size.magnitude + 1f), Quaternion.LookRotation(-along * side, Vector3.forward), Vector3.one);
                GL.PushMatrix();
                // not "for a render texture": ReadPixels below reads the texture back the right way up as it is (with the
                // flip the ship came out keel up, 2026-12-16)
                GL.LoadProjectionMatrix(GL.GetGPUProjectionMatrix(Matrix4x4.Ortho(-half, half, -half, half, 0.01f, whole.size.magnitude * 2f + 2f), false));
                GL.modelview = Matrix4x4.Scale(new Vector3(1f, 1f, -1f)) * eye.inverse;
                hullMaterial.SetPass(0);
                foreach (var m in hull) Graphics.DrawMeshNow(m, Matrix4x4.identity);
                flagMaterial.SetPass(0);
                Graphics.DrawMeshNow(picture, Matrix4x4.identity);
                GL.PopMatrix();
                var shot = new Texture2D(1000, 1000, TextureFormat.RGBA32, false);
                shot.ReadPixels(new Rect(0, 0, 1000, 1000), 0, 0); shot.Apply();
                RenderTexture.active = previous;
                File.WriteAllBytes(Path.Combine(outDir, "nation_" + view + "_" + (side > 0 ? "a" : "b") + ".png"), shot.EncodeToPNG());
                UnityEngine.Object.DestroyImmediate(shot); rt.Release();
            }
        }
        log.AppendLine("INFO real file: the unit with the picture copy in place of its baked flag piece, drawn from both sides, whole and close on the flag, into " + outDir);
    }

    static Texture2D Solid(int w, int h, Color32 c)
    {
        var t = new Texture2D(w, h, TextureFormat.RGBA32, false);
        var px = new Color32[w * h];
        for (int i = 0; i < px.Length; i++) px[i] = c;
        t.SetPixels32(px); t.Apply();
        return t;
    }

    // The static bake: one albedo per material, packed by Unity's packer with the baker's own call (padding 2), the flag's
    // material a flat 8 x 8 swatch whose faces all sample the cell's centre - the frigate's flag.
    static void StaticCells()
    {
        Color32 brown = new Color32(120, 80, 40, 255), red = new Color32(200, 20, 20, 255), black = new Color32(10, 10, 10, 255), cream = new Color32(230, 230, 220, 255);
        Color32[] colours = { brown, red, black, cream, black };
        Texture2D[] Albedos() => new[] { Solid(64, 64, brown), Solid(8, 8, red), Solid(8, 8, black), Solid(32, 32, cream), Solid(8, 8, black) };
        bool[] flagCell = { false, true, false, false, false };
        byte pale = EmpireFlagMask.Pale(200, 20, 20);

        var atlas = new Texture2D(2, 2, TextureFormat.RGBA32, false) { name = "cells_Atlas" };
        var cells = atlas.PackTextures(Albedos(), 2, 4096);
        int w = atlas.width, h = atlas.height;
        var before = atlas.GetPixels32();
        var mask = EmpireFlagBake.ApplyCells(cells, flagCell, new bool[5], atlas, "drill-cells");
        Check("static: the packer gave five cells on a " + w + " x " + h + " atlas and ApplyCells returns a mask of half its size", cells.Length == 5 && mask != null && mask.width == w / 2 && mask.height == h / 2);
        if (mask == null) return;
        var after = atlas.GetPixels32();
        // The mask as the game's sampler reads it: bilinear, repeating, a texel's centre at its half. (Texture2D.GetPixelBilinear
        // is NOT that: it puts the centre on the whole number, half a mask texel off - measured here, 0.25 where the sampler reads 1.)
        var maskPixels = mask.GetPixels32(); int mw = mask.width, mh = mask.height;
        float Read(float u, float v)
        {
            double x = (double)u * mw - 0.5, y = (double)v * mh - 0.5;
            int x0 = (int)Math.Floor(x), y0 = (int)Math.Floor(y); double fx = x - x0, fy = y - y0;
            double At(int ix, int iy) => maskPixels[((ix % mw) + mw) % mw + (((iy % mh) + mh) % mh) * mw].r / 255.0;
            return (float)((At(x0, y0) * (1 - fx) + At(x0 + 1, y0) * fx) * (1 - fy) + (At(x0, y0 + 1) * (1 - fx) + At(x0 + 1, y0 + 1) * fx) * fy);
        }

        bool flagPale = true, othersKept = true, othersUnmasked = true; int strayed = 0; float flagLeast = 1f; string strays = "";
        for (int c = 0; c < cells.Length; c++)
        {
            int x0 = Mathf.RoundToInt(cells[c].x * w), y0 = Mathf.RoundToInt(cells[c].y * h), x1 = Mathf.RoundToInt(cells[c].xMax * w), y1 = Mathf.RoundToInt(cells[c].yMax * h);
            for (int y = y0; y < y1; y++)
                for (int x = x0; x < x1; x++)
                {
                    var p = after[x + y * w];
                    if (flagCell[c]) flagPale &= p.r == pale && p.g == pale && p.b == pale && p.a == 255;
                    else othersKept &= p.r == colours[c].r && p.g == colours[c].g && p.b == colours[c].b && p.a == before[x + y * w].a;
                }
            // the mask as the game's sampler reads it (bilinear, half size), across the cell and ON its edges
            for (int sy = 0; sy <= 8; sy++)
                for (int sx = 0; sx <= 8; sx++)
                {
                    float u = Mathf.Lerp(cells[c].x, cells[c].xMax, sx / 8f), v = Mathf.Lerp(cells[c].y, cells[c].yMax, sy / 8f);
                    float value = Read(u, v);
                    if (!flagCell[c]) othersUnmasked &= value == 0f;
                    else if (sx >= 1 && sx <= 7 && sy >= 1 && sy <= 7) flagLeast = Mathf.Min(flagLeast, value);   // one swatch texel inside the edge: full
                }
        }
        Check("static: every texel of the flag's cell became the pale grey of the rule (" + pale + ")", flagPale);
        Check("static: every texel of every other cell kept its colour", othersKept);
        // (a sample exactly one texel inside lies on a mask texel's centre line: the float sum may be a hair under 1)
        Check("static: the flag's cell reads a full mask from one texel inside its edge (least " + flagLeast.ToString("R") + "), and exactly 1 at its centre", flagLeast > 0.9999f && Read(cells[1].center.x, cells[1].center.y) == 1f);
        Check("static: no other cell reads any mask, on its edges either", othersUnmasked);
        int fx0 = Mathf.RoundToInt(cells[1].x * w), fy0 = Mathf.RoundToInt(cells[1].y * h), fx1 = Mathf.RoundToInt(cells[1].xMax * w), fy1 = Mathf.RoundToInt(cells[1].yMax * h);
        for (int y = 0; y < h; y++)
            for (int x = 0; x < w; x++)
            {
                var a = after[x + y * w]; var b = before[x + y * w];
                bool changed = a.r != b.r || a.g != b.g || a.b != b.b || a.a != b.a;
                // one texel round the cell, counted round the atlas's edge as the repeating sampler counts it
                bool nearX = false, nearY = false;
                for (int d = -1; d <= 1; d++) { int nx = ((x + d) % w + w) % w, ny = ((y + d) % h + h) % h; nearX |= nx >= fx0 && nx < fx1; nearY |= ny >= fy0 && ny < fy1; }
                if (changed && !(nearX && nearY)) { strayed++; if (strays.Length < 80) strays += " " + x + "," + y; }
            }
        Check("static: nothing changed further than one texel from the flag's cell at " + fx0 + ".." + fx1 + " x " + fy0 + ".." + fy1 + " (" + strayed + strays + ")", strayed == 0);
        // ... and that one texel IS the flag's (the critical review of 2026-12-26 planted a gutter of 0 at the static
        // bake's call and no check failed: every check above holds with the padding left as the packer made it). The packer leaves two texels
        // between cells; the flag takes the one on its side wherever no cell covers it, by the rule's 4-neighbour
        // growth round the atlas's edges (EmpireFlagMask.PaleSet), and that texel reads the pale of what it held.
        bool Covered(int x, int y)
        {
            for (int c = 0; c < cells.Length; c++)
                if (x >= Mathf.RoundToInt(cells[c].x * w) && x < Mathf.RoundToInt(cells[c].xMax * w) && y >= Mathf.RoundToInt(cells[c].y * h) && y < Mathf.RoundToInt(cells[c].yMax * h)) return true;
            return false;
        }
        int ring = 0, ringPale = 0, ringMoved = 0;
        void Ring(int x, int y)
        {
            x = (x % w + w) % w; y = (y % h + h) % h;
            if (Covered(x, y)) return;
            ring++;
            var was = before[x + y * w]; var now = after[x + y * w];
            byte want = EmpireFlagMask.Pale(was.r, was.g, was.b);
            if (now.r == want && now.g == want && now.b == want && now.a == was.a) ringPale++;
            if (now.r != was.r || now.g != was.g || now.b != was.b) ringMoved++;
        }
        for (int x = fx0; x < fx1; x++) { Ring(x, fy0 - 1); Ring(x, fy1); }
        for (int y = fy0; y < fy1; y++) { Ring(fx0 - 1, y); Ring(fx1, y); }
        Check("static: the texel of padding on each side of the flag's cell is pale with it, wherever no cell lies there (" + ringPale + " of " + ring + " pale, " + ringMoved + " changed)",
            ring > 0 && ringPale == ring && ringMoved > 0);

        var atlasN = new Texture2D(2, 2, TextureFormat.RGBA32, false);
        var cellsN = atlasN.PackTextures(Albedos(), 2, 4096);
        var beforeN = atlasN.GetPixels32();
        Check("static: no marked material: no mask, the atlas unchanged", EmpireFlagBake.ApplyCells(cellsN, new bool[5], new bool[5], atlasN, "drill-cells-none") == null && Same(beforeN, atlasN.GetPixels32()));

        // A BANNER IS PLAIN (2026-12-27, the Motor Torpedo Boat). Its albedo is a PICTURE here - two colours, as an ensign
        // has - and a tinted flag sits in the same atlas: the banner's cell must come out white throughout, the flag's pale.
        var ensign = new Texture2D(32, 32, TextureFormat.RGBA32, false);
        var ensignPixels = new Color32[32 * 32];
        for (int i = 0; i < ensignPixels.Length; i++) ensignPixels[i] = (i % 32) < 16 ? red : black;
        ensign.SetPixels32(ensignPixels); ensign.Apply();
        var atlasP = new Texture2D(2, 2, TextureFormat.RGBA32, false) { name = "banner_Atlas" };
        var cellsP = atlasP.PackTextures(new[] { Solid(64, 64, brown), Solid(8, 8, red), Solid(8, 8, black), ensign, Solid(8, 8, black) }, 2, 4096);
        bool[] tintP = { false, true, false, true, false }, bannerP = { false, false, false, true, false };
        int wp = atlasP.width, hp = atlasP.height;
        var beforeP = atlasP.GetPixels32();
        var maskP = EmpireFlagBake.ApplyCells(cellsP, tintP, bannerP, atlasP, "drill-cells-banner");
        var afterP = atlasP.GetPixels32();
        int bannerTexels = 0, bannerNotWhite = 0, flagNotPale = 0, otherChanged = 0, bannerHadPicture = 0;
        for (int c = 0; c < cellsP.Length; c++)
        {
            int x0 = Mathf.RoundToInt(cellsP[c].x * wp), y0 = Mathf.RoundToInt(cellsP[c].y * hp), x1 = Mathf.RoundToInt(cellsP[c].xMax * wp), y1 = Mathf.RoundToInt(cellsP[c].yMax * hp);
            for (int y = y0; y < y1; y++)
                for (int x = x0; x < x1; x++)
                {
                    var a = afterP[x + y * wp]; var b = beforeP[x + y * wp];
                    if (bannerP[c]) { bannerTexels++; if (b.r != 255) bannerHadPicture++; if (a.r != 255 || a.g != 255 || a.b != 255 || a.a != b.a) bannerNotWhite++; }
                    else if (tintP[c]) { if (a.r != pale || a.g != pale || a.b != pale) flagNotPale++; }
                    else if (a.r != b.r || a.g != b.g || a.b != b.b || a.a != b.a) otherChanged++;
                }
        }
        Check("static: a banner's cell holding a picture (" + bannerHadPicture + " of " + bannerTexels + " texels coloured) became white throughout (" + bannerNotWhite + " not)",
            maskP != null && bannerTexels == 32 * 32 && bannerHadPicture == bannerTexels && bannerNotWhite == 0);
        Check("static: the tinted flag beside it is the pale grey of the rule, every other cell its own colour (" + flagNotPale + ", " + otherChanged + ")", flagNotPale == 0 && otherChanged == 0);
        if (maskP != null)
        {
            var mp = maskP.GetPixels32();
            var centre = cellsP[3].center;
            Check("static: the banner's cell is masked at its centre, as a flag's is", mp[(int)(centre.x * maskP.width) + (int)(centre.y * maskP.height) * maskP.width].r == 255);
        }
    }

    // The marking of a real Vehicle Lab file on THIS runtime (Unity's Mono reads and writes floats its own way).
    static HashSet<int> MarkRealFile()
    {
        string glb = Environment.GetEnvironmentVariable("HAF_FLAG_DRILL_GLB"), expected = Environment.GetEnvironmentVariable("HAF_FLAG_DRILL_GLB_SHA256");
        if (string.IsNullOrEmpty(glb)) { log.AppendLine("NOTE no HAF_FLAG_DRILL_GLB: the marking of a real file was not run here"); return null; }
        var marked = EmpireFlagGlb.Mark(File.ReadAllBytes(glb));
        string hash = marked.Glb == null ? "" : BitConverter.ToString(System.Security.Cryptography.SHA256.Create().ComputeHash(marked.Glb)).Replace("-", "").ToLowerInvariant();
        log.AppendLine("NOTE " + Path.GetFileName(glb) + ": " + marked.Pieces + " piece(s), " + marked.Faces + " face(s), materials [" + string.Join(", ", marked.Materials) + "], notes " + marked.Notes.Count + ", sha256 " + hash);
        Check("real file: its Flag part is marked on Unity's Mono", marked.Glb != null && marked.Pieces > 0);
        if (!string.IsNullOrEmpty(expected)) Check("real file: the marked file is byte for byte what the other runtime wrote", hash == expected.Trim().ToLowerInvariant());
        // the banners' materials beside the flags': a banner's cell is tinted like a flag's (PackRealExtraction reads both)
        if (marked.BannerPieces > 0) log.AppendLine("NOTE   of them " + marked.BannerPieces + " piece(s), " + marked.BannerFaces + " face(s) on the Banner bone, materials [" + string.Join(", ", marked.BannerMaterials) + "]");
        realBanners = new HashSet<int>(marked.BannerMaterialIndices);
        return new HashSet<int>(marked.MaterialIndices);
    }
    static HashSet<int> realBanners = new HashSet<int>();

    // A real extraction (the converter's <name>.mtl and albedos in HAF_FLAG_DRILL_EXTRACT) through Unity's packer with the
    // baker's own call: the size mix of a real ship makes the packer SHRINK its cells, which no hand-built case does.
    // The albedos are packed as extracted (the baker's tiling and detail passes are not run).
    static void PackRealExtraction(HashSet<int> markedMaterials)
    {
        string dir = Environment.GetEnvironmentVariable("HAF_FLAG_DRILL_EXTRACT");
        if (string.IsNullOrEmpty(dir)) { log.AppendLine("NOTE no HAF_FLAG_DRILL_EXTRACT: a real extraction was not packed here"); return; }
        if (markedMaterials == null) { Check("HAF_FLAG_DRILL_EXTRACT requires HAF_FLAG_DRILL_GLB for material indices", false); return; }
        var names = new List<string>(); var files = new List<string>();
        foreach (string line in File.ReadAllLines(Directory.GetFiles(dir, "*.mtl")[0]))
        {
            if (line.StartsWith("newmtl ")) names.Add(line.Substring(7).Trim());
            else if (line.StartsWith("map_Kd ")) files.Add(Path.Combine(dir, line.Substring(7).Trim()));
        }
        var albedos = new Texture2D[files.Count]; long texels = 0;
        for (int i = 0; i < files.Count; i++)
        {
            var bytes = File.ReadAllBytes(files[i]);
            if (files[i].EndsWith(".tga", StringComparison.OrdinalIgnoreCase))
            {
                int tw = bytes[12] | bytes[13] << 8, th = bytes[14] | bytes[15] << 8, bpp = bytes[16] / 8;   // the converter's swatch: uncompressed, no id, no palette
                var px = new Color32[tw * th];
                for (int k = 0; k < px.Length; k++) px[k] = new Color32(bytes[18 + k * bpp + 2], bytes[18 + k * bpp + 1], bytes[18 + k * bpp], 255);
                albedos[i] = new Texture2D(tw, th, TextureFormat.RGBA32, false); albedos[i].SetPixels32(px); albedos[i].Apply();
            }
            else { albedos[i] = new Texture2D(2, 2, TextureFormat.RGBA32, false); albedos[i].LoadImage(bytes); }
            texels += (long)albedos[i].width * albedos[i].height;
        }
        var flagCell = new bool[names.Count]; var bannerCell = new bool[names.Count];
        int flags = 0;
        for (int i = 0; i < names.Count; i++)
        {
            bannerCell[i] = EmpireFlagGlb.IsBannerMaterial(names[i], realBanners);
            flagCell[i] = EmpireFlagGlb.IsFlagMaterial(names[i], markedMaterials) || bannerCell[i];
            if (flagCell[i]) flags++;
        }
        Check("real extraction: the converted material table contains every appended flag and banner material", flags > 0 && flags == markedMaterials.Count + realBanners.Count);
        foreach (int max in new[] { 4096, 2048, 1024 })
        {
            var atlas = new Texture2D(2, 2, TextureFormat.RGBA32, false) { name = "real_Atlas" };
            var cells = atlas.PackTextures(albedos, 2, max);
            int w = atlas.width, h = atlas.height, offGrid = 0; double least = double.MaxValue;
            foreach (var c in cells)
            {
                double[] edges = { (double)c.x * w, (double)c.y * h, (double)c.xMax * w, (double)c.yMax * h };
                foreach (double e in edges) if (Math.Abs(e - Math.Round(e)) > 1e-3) { offGrid++; break; }
                least = Math.Min(least, Math.Min((double)c.width * w, (double)c.height * h));
            }
            log.AppendLine("NOTE real extraction at max " + max + ": " + names.Count + " materials, " + texels + " source texels -> atlas " + w + " x " + h + "; cells off the texel grid " + offGrid + "; smallest cell side " + least.ToString("0.###"));
            var packed = atlas.GetPixels32();
            var mask = EmpireFlagBake.ApplyCells(cells, flagCell, bannerCell, atlas, "drill-real-" + max);
            var tinted = atlas.GetPixels32();
            for (int i = 0; i < cells.Length; i++)
            {
                if (!bannerCell[i]) continue;
                // a banner's cell, texel by texel: what the picture held before, and that nothing of it is left
                int x0 = (int)Math.Ceiling((double)cells[i].x * w - 1e-3), y0 = (int)Math.Ceiling((double)cells[i].y * h - 1e-3);
                int x1 = (int)Math.Floor((double)cells[i].xMax * w + 1e-3), y1 = (int)Math.Floor((double)cells[i].yMax * h + 1e-3);
                int texelsIn = 0, coloured = 0, notWhite = 0;
                for (int y = y0; y < y1; y++)
                    for (int x = x0; x < x1; x++)
                    {
                        var b = packed[x + y * w]; var a = tinted[x + y * w];
                        texelsIn++;
                        if (b.r != 255 || b.g != 255 || b.b != 255) coloured++;
                        if (a.r != 255 || a.g != 255 || a.b != 255 || a.a != b.a) notWhite++;
                    }
                log.AppendLine("NOTE   banner cell " + names[i] + " at max " + max + ": " + texelsIn + " texel(s), " + coloured + " of them not white before the tint step, " + notWhite + " not white after");
                Check("real extraction, max " + max + ": the banner cell " + names[i] + " is plain white throughout (" + notWhite + " of " + texelsIn + " texels not)", mask != null && texelsIn > 0 && notWhite == 0);
            }
            var maskPixels = mask != null ? mask.GetPixels32() : null; int mw = mask != null ? mask.width : 1, mh = mask != null ? mask.height : 1;
            double Read(double u, double v)
            {
                if (maskPixels == null) return 0;
                double x = u * mw - 0.5, y = v * mh - 0.5; int x0 = (int)Math.Floor(x), y0 = (int)Math.Floor(y); double fx = x - x0, fy = y - y0;
                double At(int ix, int iy) => maskPixels[((ix % mw) + mw) % mw + (((iy % mh) + mh) % mh) * mw].r / 255.0;
                return (At(x0, y0) * (1 - fx) + At(x0 + 1, y0) * fx) * (1 - fy) + (At(x0, y0 + 1) * (1 - fx) + At(x0 + 1, y0 + 1) * fx) * fy;
            }
            for (int i = 0; i < cells.Length; i++)
            {
                // the baker's own centre: r.x + r.width * 0.5 in floats (a flat swatch pins every vertex there)
                float cu = cells[i].x + cells[i].width * 0.5f, cv = cells[i].y + cells[i].height * 0.5f;
                double value = Read(cu, cv);
                if (flagCell[i])
                {
                    log.AppendLine("NOTE   flag cell " + names[i] + ": x " + ((double)cells[i].x * w).ToString("0.###") + " y " + ((double)cells[i].y * h).ToString("0.###") + " size " + ((double)cells[i].width * w).ToString("0.###") + " x " + ((double)cells[i].height * h).ToString("0.###") + ", mask at its centre " + value.ToString("0.###"));
                    Check("real extraction, max " + max + ": the flag cell " + names[i] + " reads a full mask at its centre", value > 0.9999);
                }
                else if (value != 0) Check("real extraction, max " + max + ": " + names[i] + " reads NO mask at its centre (" + value + ")", false);
            }
            UnityEngine.Object.DestroyImmediate(atlas);
        }
    }

    static bool CutsAsTheGame(Material material) => material != null && material.shader.name == "Standard" &&
        PreviewRules.GameAlphaCut == 0.5f && material.GetFloat("_Mode") == 1f && material.GetFloat("_Cutoff") == 0.5f &&
        material.IsKeywordEnabled("_ALPHATEST_ON") && material.GetInt("_ZWrite") == 1 && material.renderQueue == 2450 &&
        material.GetInt("_SrcBlend") == (int)UnityEngine.Rendering.BlendMode.One &&
        material.GetInt("_DstBlend") == (int)UnityEngine.Rendering.BlendMode.Zero;

    static void StaticPreviewCut()
    {
        const string name = "__flag_drill_preview_page";
        const string prefix = "Assets/Resources/" + name;
        var model = new ModelDef
        {
            resourceName = name, modelFile = NationSource("cutout-page"), atlasMaxDim = 128,
            texturePages = true, reuseExtracted = true
        };
        Material BakePage(BakeConfig cfg)
        {
            var result = UniversalBaker.Build(cfg);
            if (!result.ok) throw new InvalidOperationException(result.error);
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(prefix + "_Model.prefab");
            return prefab.GetComponentsInChildren<SkinnedMeshRenderer>()
                .Single(renderer => renderer.sharedMesh.name == name + "_ModelMesh_P1").sharedMaterial;
        }

        var page = BakePage(ModelFactoryWindow.ConfigFor(model));
        var atlasMaterial = AssetDatabase.LoadAssetAtPath<Material>(prefix + "_Mat.mat");
        Check("static Factory: the prefab's atlas and full-size picture materials both cut at half alpha",
            CutsAsTheGame(atlasMaterial) && CutsAsTheGame(page));
        var picture = page.mainTexture as Texture2D;
        Check("static Factory: the full-size picture keeps its source alpha",
            picture != null && picture.format == TextureFormat.DXT5 && picture.GetPixels32().Any(pixel => pixel.a < 128));

        var sharedPage = BakePage(new BakeConfig
        {
            resourceName = name, modelFile = model.modelFile, atlasMaxDim = model.atlasMaxDim,
            texturePages = true, reuseExtracted = true
        });
        var sharedPicture = sharedPage.mainTexture as Texture2D;
        Check("shared static bake: cutoff is opt-in and keeping source alpha alone leaves the preview opaque",
            sharedPage.GetFloat("_Mode") == 0f && !sharedPage.IsKeywordEnabled("_ALPHATEST_ON") &&
            sharedPicture != null && sharedPicture.format == TextureFormat.DXT5);

        model.opaqueAlbedo = true;
        var solidPage = BakePage(ModelFactoryWindow.ConfigFor(model));
        var solidPicture = solidPage.mainTexture as Texture2D;
        Check("static Factory: Solid atlas removes source alpha from full-size pictures on rebake",
            solidPicture != null && solidPicture.format == TextureFormat.DXT1);
    }

    // The game's unit shader draws nothing of a pixel whose atlas alpha is under one half and draws the rest solid
    // (PreviewRules.GameAlphaCut). The preview material an animated bake saves is drawn here over an atlas whose left
    // half is one alpha step under the cut (127 of 255) and whose right half is the first step at it (128).
    static void PreviewCut()
    {
        const string name = "__flag_drill_cut";
        const string dir = "Assets/FactorySource/" + name;
        Directory.CreateDirectory(dir);
        AssetDatabase.Refresh();
        var atlas = new Texture2D(4, 4, TextureFormat.RGBA32, false) { filterMode = FilterMode.Point };
        var texels = new Color32[16];
        for (int i = 0; i < texels.Length; i++) texels[i] = new Color32(200, 200, 200, (byte)(i % 4 < 2 ? 127 : 128));
        atlas.SetPixels32(texels);
        atlas.Apply(false);
        AssetDatabase.CreateAsset(atlas, dir + "/" + name + "_Atlas.asset");
        var mesh = new Mesh();
        mesh.SetVertices(new List<Vector3> { new Vector3(-1, -1, 0), new Vector3(1, -1, 0), new Vector3(1, 1, 0), new Vector3(-1, 1, 0) });
        mesh.SetUVs(0, new List<Vector2> { new Vector2(0, 0), new Vector2(1, 0), new Vector2(1, 1), new Vector2(0, 1) });
        mesh.SetNormals(new List<Vector3> { Vector3.back, Vector3.back, Vector3.back, Vector3.back });
        mesh.SetTriangles(new[] { 0, 3, 2, 0, 2, 1 }, 0);
        typeof(UniversalBaker).GetMethod("GeneratePreviewPrefab", BindingFlags.Static | BindingFlags.NonPublic)
            .Invoke(null, new object[] { name, dir, null, atlas, Vector3.zero, new List<Mesh> { mesh } });
        var saved = AssetDatabase.LoadAssetAtPath<Material>(dir + "/" + name + "_PreviewMat.mat");
        Check("animated: the preview material the bake saves cuts at the game's half alpha, depth written, over the bake's atlas",
            CutsAsTheGame(saved) && saved.mainTexture == atlas);
        if (saved == null) return;

        // what the previews drew before: the same material, opaque
        var opaque = new Material(saved);
        opaque.SetFloat("_Mode", 0f);
        opaque.DisableKeyword("_ALPHATEST_ON");
        opaque.SetOverrideTag("RenderType", "");
        opaque.renderQueue = -1;
        var render = new PreviewRenderUtility();
        try
        {
            var camera = render.camera;
            camera.transform.position = new Vector3(0, 0, -5);
            camera.orthographic = true;
            camera.orthographicSize = 1f;
            camera.clearFlags = CameraClearFlags.SolidColor;
            camera.backgroundColor = new Color(0f, 0f, 1f, 1f);
            render.lights[0].transform.rotation = Quaternion.identity;
            render.lights[0].intensity = 1f;
            render.lights[1].intensity = 0f;
            render.ambientColor = new Color(0.3f, 0.3f, 0.3f);
            (Color under, Color at) Draw(Material material)
            {
                render.BeginStaticPreview(new Rect(0, 0, 64, 64));
                render.DrawMesh(mesh, Matrix4x4.identity, material, 0);
                camera.Render();
                var pixels = render.EndStaticPreview();
                try { return (pixels.GetPixel(16, 32), pixels.GetPixel(48, 32)); }
                finally { UnityEngine.Object.DestroyImmediate(pixels); }
            }
            bool Grey(Color color) => color.r > 0.2f && Mathf.Abs(color.r - color.g) < 0.03f && Mathf.Abs(color.r - color.b) < 0.03f;
            bool Empty(Color color) => color.b > 0.9f && color.r < 0.05f && color.g < 0.05f;
            var before = Draw(opaque);
            Check($"preview cut: the same material without the cut paints alpha 127 and alpha 128 alike ({before.under}, {before.at})",
                Grey(before.under) && Grey(before.at) && Mathf.Abs(before.under.r - before.at.r) < 0.02f);
            var after = Draw(saved);
            Check($"preview cut: the bake's material draws nothing at alpha 127 and draws alpha 128 solid ({after.under}, {after.at})",
                Empty(after.under) && Grey(after.at) && Mathf.Abs(after.at.r - before.at.r) < 0.02f);
        }
        finally
        {
            render.Cleanup();
            UnityEngine.Object.DestroyImmediate(opaque);
        }
    }

    static void FactoryPreview()
    {
        var shader = Shader.Find("Hidden/HAF/FlagPreview");
        bool supported = shader != null && shader.isSupported && !ShaderUtil.ShaderHasError(shader);
        Check("preview: the stand-in colour shader is found, supported and compiles without an error", supported);
        if (!supported) return;
        const string name = "FlagPreviewDrill";
        const string prefix = "Assets/Resources/" + name;
        Directory.CreateDirectory("Assets/Resources");
        AssetDatabase.Refresh();
        var atlas = new Texture2D(4, 4, TextureFormat.RGBA32, false) { filterMode = FilterMode.Point };
        var texels = new Color32[16];
        for (int i = 0; i < texels.Length; i++) texels[i] = new Color32(200, 200, 200, (byte)(i % 4 < 2 ? 127 : 128));
        atlas.SetPixels32(texels);
        atlas.Apply(false);
        AssetDatabase.CreateAsset(atlas, prefix + "_Atlas.asset");
        var mask = new Texture2D(2, 1, TextureFormat.R8, false, true) { filterMode = FilterMode.Point, wrapMode = TextureWrapMode.Clamp };
        mask.SetPixelData(new byte[] { 0, 255 }, 0);
        mask.Apply(false);
        AssetDatabase.CreateAsset(mask, prefix + "_TintMask.asset");
        var material = new Material(Shader.Find("Standard")) { mainTexture = atlas };
        material.SetFloat("_Glossiness", 0f);
        AssetDatabase.CreateAsset(material, prefix + "_Mat.mat");
        var mesh = new Mesh();
        mesh.SetVertices(new List<Vector3> { new Vector3(-1, -1, 0), new Vector3(1, -1, 0), new Vector3(1, 1, 0), new Vector3(-1, 1, 0) });
        mesh.SetUVs(0, new List<Vector2> { new Vector2(0, 0), new Vector2(1, 0), new Vector2(1, 1), new Vector2(0, 1) });
        mesh.SetNormals(new List<Vector3> { Vector3.back, Vector3.back, Vector3.back, Vector3.back });
        mesh.SetTangents(new List<Vector4> { new Vector4(1, 0, 0, 1), new Vector4(1, 0, 0, 1), new Vector4(1, 0, 0, 1), new Vector4(1, 0, 0, 1) });
        mesh.SetTriangles(new[] { 0, 3, 2, 0, 2, 1 }, 0);
        AssetDatabase.CreateAsset(mesh, prefix + "_ModelMesh.asset");
        var quad = new GameObject(name);
        quad.AddComponent<MeshFilter>().sharedMesh = mesh;
        quad.AddComponent<MeshRenderer>().sharedMaterial = material;
        var prefab = PrefabUtility.SaveAsPrefabAsset(quad, prefix + "_Model.prefab");
        UnityEngine.Object.DestroyImmediate(quad);
        AssetDatabase.SaveAssets();
        string originalMaterial = File.ReadAllText(prefix + "_Mat.mat");

        const string configPref = "HAF.BepInExConfig";
        const string migrationPref = "HAF.Registry.SingleSource";
        const string waterPref = "HAF.Preview.WaterY";
        bool hadConfig = EditorPrefs.HasKey(configPref);
        string previousConfig = EditorPrefs.GetString(configPref);
        bool hadMigration = EditorPrefs.HasKey(migrationPref), previousMigration = EditorPrefs.GetBool(migrationPref);
        bool hadWater = EditorPrefs.HasKey(waterPref);
        float previousWater = EditorPrefs.GetFloat(waterPref);
        var render = new PreviewRenderUtility();
        ModelFactoryWindow window = null;
        try
        {
            ModelRegistry.ConfigDirOverride = Path.GetFullPath("IsolatedDrillConfig");
            EditorPrefs.SetBool(migrationPref, true);
            var entry = new ModelDef { resourceName = name, atlas = new[] { 1, 0, 0, 0 }, tintMask = new[] { 2, 0, 0, 0 } };
            void SaveRegistry()
            {
                string json = JsonUtility.ToJson(new RegistryFile { models = new List<ModelDef> { entry } });
                foreach (string path in new[] { ModelRegistry.SourcePath, ModelRegistry.RegistryPath })
                {
                    Directory.CreateDirectory(Path.GetDirectoryName(path));
                    File.WriteAllText(path, json);
                }
            }
            SaveRegistry();
            window = ScriptableObject.CreateInstance<ModelFactoryWindow>();
            const BindingFlags flags = BindingFlags.Instance | BindingFlags.NonPublic;
            void Factory(string method, params object[] args) => typeof(ModelFactoryWindow).GetMethod(method, flags).Invoke(window, args);
            var twins = (Dictionary<Material, Material>)typeof(ModelFactoryWindow).GetField("previewFlagMats", flags).GetValue(window);
            var camera = render.camera;
            camera.transform.position = new Vector3(0, 0, -5);
            camera.orthographic = true;
            camera.orthographicSize = 1f;
            camera.clearFlags = CameraClearFlags.SolidColor;
            camera.backgroundColor = Color.blue;
            render.lights[0].transform.rotation = Quaternion.identity;
            render.lights[0].intensity = 1f;
            render.lights[1].intensity = 0f;
            render.ambientColor = new Color(0.3f, 0.3f, 0.3f);
            (Color hull, Color flag) Draw()
            {
                render.BeginStaticPreview(new Rect(0, 0, 64, 64));
                Factory("RenderPreviewModel", render, Matrix4x4.identity);
                var pixels = render.EndStaticPreview();
                try { return (pixels.GetPixel(16, 32), pixels.GetPixel(48, 32)); }
                finally { UnityEngine.Object.DestroyImmediate(pixels); }
            }
            bool Grey(Color color) => color.r > 0.2f && Mathf.Abs(color.r - color.g) < 0.03f && Mathf.Abs(color.r - color.b) < 0.03f;
            bool Pink(Color hull, Color flag) => flag.r > 0.2f && Mathf.Abs(flag.r - hull.r) < 0.06f && flag.g < 0.55f * flag.r && flag.b > flag.g && flag.b < flag.r;

            Factory("LoadPreview", name, false);
            var (hull, flag) = Draw();
            Check($"preview: Factory's first frame shows a grey hull and pink flag ({hull}, {flag})", Grey(hull) && Pink(hull, flag));
            var twin = twins.TryGetValue(material, out var cached) ? cached : null;
            Check("preview: material swap is transient and leaves the saved material untouched", twin != null &&
                twin.hideFlags == HideFlags.HideAndDontSave && !EditorUtility.IsPersistent(twin) &&
                material.shader.name == "Standard" && !EditorUtility.IsDirty(material) && File.ReadAllText(prefix + "_Mat.mat") == originalMaterial);

            material.color = new Color(0.5f, 0.5f, 0.5f);
            var (darker, _) = Draw();
            Check("preview: a material edit is visible on the next draw", darker.r < hull.r - 0.08f);
            material.color = Color.white;

            UniversalBaker.CutAsTheGame(material);
            var cutout = Draw();
            Check("preview: the tint material discards alpha 127 and still tints alpha 128",
                cutout.hull.b > 0.9f && cutout.hull.r < 0.05f && cutout.hull.g < 0.05f && Pink(hull, cutout.flag));
            material.DisableKeyword("_ALPHATEST_ON");
            material.SetFloat("_Mode", 0f);
            material.SetOverrideTag("RenderType", "");
            material.renderQueue = -1;

            material.mainTexture = Solid(4, 4, new Color32(200, 200, 200, 255));
            var unrelated = Draw();
            Check("preview: materials using another texture stay untinted", Grey(unrelated.flag));
            UnityEngine.Object.DestroyImmediate(material.mainTexture);
            material.mainTexture = atlas;

            var clip = new AnimationClip();
            Factory("BuildDrawListPosed", prefab, clip, material, null);
            var posed = Draw();
            Check("preview: the posed draw path uses the same flag mask", Grey(posed.hull) && Pink(posed.hull, posed.flag));
            UnityEngine.Object.DestroyImmediate(clip);

            entry.tintMask[0] = 3;
            SaveRegistry();
            Factory("LoadPreview", name, false);
            var stale = Draw();
            Check("preview: a mask with a different GUID stays untinted and releases the previous twin",
                Grey(stale.flag) && twins.Count == 0 && twin == null);

            entry.tintMask[0] = 2;
            entry.atlas[0] = 3;
            SaveRegistry();
            Factory("LoadPreview", name, false);
            Check("preview: an atlas with a different GUID stays untinted", Grey(Draw().flag));

            entry.atlas[0] = 1;
            entry.tintMask = null;
            SaveRegistry();
            Factory("LoadPreview", name, false);
            Check("preview: a file left beside a registry entry without a mask stays untinted", Grey(Draw().flag));
        }
        finally
        {
            if (window != null) UnityEngine.Object.DestroyImmediate(window);
            render.Cleanup();
            if (hadConfig) EditorPrefs.SetString(configPref, previousConfig); else EditorPrefs.DeleteKey(configPref);
            if (hadMigration) EditorPrefs.SetBool(migrationPref, previousMigration); else EditorPrefs.DeleteKey(migrationPref);
            if (hadWater) EditorPrefs.SetFloat(waterPref, previousWater);
        }
    }

    public static void Run()
    {
        var args = Environment.GetCommandLineArgs(); int at = Array.IndexOf(args, "-hafFlagTintOutput");
        string output = args[at + 1];
        try
        {
            float[] hull = { 0f, 0f, 0.375f, 0.375f }, flag = { 0.5f, 0.5f, 1f, 1f };
            byte red = EmpireFlagMask.Pale(200, 20, 20), grey = EmpireFlagMask.Pale(128, 128, 128);

            // ---- the ordinary case: one merged skinned mesh (what rig_anim hands over), a Flag bone ----
            var atlas = Atlas();
            var mask = EmpireFlagBake.Apply(Model("Flag", hull, flag), atlas, "drill", true);
            Check("Apply returns a 32 x 32 mask for a 64 x 64 atlas", mask != null && mask.width == 32 && mask.height == 32);
            var px = atlas.GetPixels32();
            Color32 At(int x, int y) => px[x + y * 64];
            Check("a red flag texel became the pale grey of the rule (" + red + ")", At(40, 36).r == red && At(40, 36).g == red && At(40, 36).b == red && At(40, 36).a == 255);
            Check("the flag's white band stayed white", At(40, 48).r == 255 && At(40, 48).g == 255 && At(40, 48).b == 255);
            Check("a hull texel kept its colour", At(10, 10).r == 120 && At(10, 10).g == 80 && At(10, 10).b == 40);
            Check("the gutter beside the flag grew pale by two texels and no further", At(31, 40).r == grey && At(30, 40).r == grey && At(29, 40).r == 128);
            Check("the gutter far from the flag is untouched", At(28, 28).r == 128);
            if (mask != null)
            {
                var mp = mask.GetPixels32();
                Color32 M(int x, int y) => mp[x + y * 32];
                Check("mask: full inside the flag (" + M(24, 24).r + ")", M(24, 24).r == 255);
                Check("mask: zero on the hull and in the far gutter", M(5, 5).r == 0 && M(13, 13).r == 0);
                Check("mask: the flag's first block row and column are on (uv 0.5 = mask texel 16)", M(16, 16).r == 255 && M(16, 30).r == 255 && M(30, 16).r == 255);
                int on = 0, partial = 0; foreach (var c in mp) { if (c.r == 255) on++; else if (c.r != 0) partial++; }
                // 16 x 16 blocks hold flag. One is off: the block in the far corner (31,31), whose filtered footprint wraps round
                // both texture edges onto texel (0,0), which is the hull's. A block is on only when every texel the game's
                // bilinear sample of it can reach is clear of other parts (EmpireFlagMask.HalfMask).
                Check("mask: the flag's 16 x 16 blocks less the one whose footprint wraps onto the hull, and no value between 0 and 255 (on " + on + ", between " + partial + ")", on == 16 * 16 - 1 && partial == 0 && M(31, 31).r == 0 && M(30, 31).r == 255 && M(31, 30).r == 255);
                // every on block lies on flag texels that were made pale
                int onNotPale = 0; var orig = Atlas().GetPixels32();
                for (int y = 0; y < 64; y++)
                    for (int x = 0; x < 64; x++)
                    {
                        bool white = orig[x + y * 64].r == 255 && orig[x + y * 64].g == 255;
                        if (M(x / 2, y / 2).r == 255 && !white && px[x + y * 64].r == orig[x + y * 64].r && px[x + y * 64].g == orig[x + y * 64].g) onNotPale++;
                    }
                Check("no texel under an on block kept its colour (" + onNotPale + ")", onNotPale == 0);

                Directory.CreateDirectory("Assets/Resources");
                string path = "Assets/Resources/drill_TintMask.asset";
                AssetDatabase.DeleteAsset(path);
                AssetDatabase.CreateAsset(mask, path);
                AssetDatabase.SaveAssets();
                AssetDatabase.ImportAsset(path, ImportAssetOptions.ForceUpdate);
                var savedFormat = mask.format;
                Resources.UnloadAsset(mask);
                var back = AssetDatabase.LoadAssetAtPath<Texture2D>(path);
                Check("the mask is an asset that loads again as a Texture2D of its size and format (" + (back != null ? back.format.ToString() : "null") + ")", back != null && back.width == 32 && back.height == 32 && back.format == savedFormat);
                Check("it has a guid (what the registry carries)", !string.IsNullOrEmpty(AssetDatabase.AssetPathToGUID(path)));
                Check("it kept repeat wrapping and bilinear filtering", back != null && back.wrapMode == TextureWrapMode.Repeat && back.filterMode == FilterMode.Bilinear);
                if (back != null) { var bp = back.GetPixels32(); Check("its pixels survived the save: full in the flag, none on the hull", bp[24 + 24 * 32].r == 255 && bp[5 + 5 * 32].r == 0); }
            }

            // ---- the converted rig's bone name, and two renderers instead of a merged mesh ----
            var atlasC = Atlas();
            var maskC = EmpireFlagBake.Apply(Model("b012_Flag", hull, flag, twoRenderers: true), atlasC, "drill-converted", true);
            Check("a converted rig's b012_Flag bone, flag and hull in separate renderers: the same flag is found", maskC != null && atlasC.GetPixels32()[40 + 36 * 64].r == red && atlasC.GetPixels32()[10 + 10 * 64].r == 120);

            // ---- the Banner role (2026-12-15): a banner bone is tinted with the box clear; a flag bone only under the box ----
            var atlasB = Atlas();
            var maskB = EmpireFlagBake.Apply(Model("Banner", hull, flag), atlasB, "drill-banner", false);
            Check("a Banner bone with the box clear: the banner is found and masked like a flag under the box",
                maskB != null && Same(mask.GetPixels32(), maskB.GetPixels32()));
            // A BANNER IS PLAIN (2026-12-27): white where the flag above became the pale grey that keeps a trace of its picture
            var pb = atlasB.GetPixels32();
            Color32 B(int x, int y) => pb[x + y * 64];
            bool White(Color32 c) => c.r == 255 && c.g == 255 && c.b == 255 && c.a == 255;
            Check("a Banner's red texel became plain white, not the pale grey " + red + " (" + B(40, 36).r + ")", White(B(40, 36)) && White(B(40, 48)));
            int notWhite = 0;
            for (int y = 32; y < 64; y++) for (int x = 32; x < 64; x++) if (!White(B(x, y))) notWhite++;
            Check("every texel of the banner is white: nothing of its picture is left (" + notWhite + " not)", notWhite == 0);
            Check("the banner's gutter grew white by two texels and no further; the hull kept its colour",
                White(B(31, 40)) && White(B(30, 40)) && B(29, 40).r == 128 && B(10, 10).r == 120 && B(10, 10).g == 80 && B(10, 10).b == 40 && B(28, 28).r == 128);
            var atlasB2 = Atlas();
            Check("a converted rig's b013_Banner bone with the box ticked: the same",
                EmpireFlagBake.Apply(Model("b013_Banner", hull, flag, twoRenderers: true), atlasB2, "drill-banner-converted", true) != null && White(atlasB2.GetPixels32()[40 + 36 * 64]));
            // a flag and a banner side by side under the box: flag on texels 32..43, banner on 52..63, eight unused between
            var atlasFB = Atlas();
            var maskFB = EmpireFlagBake.Apply(Model("Flag", hull, new[] { 0.5f, 0.5f, 0.6875f, 1f }, bannerUv: new[] { 0.8125f, 0.5f, 1f, 1f }), atlasFB, "drill-flag-and-banner", true);
            var pf = atlasFB.GetPixels32();
            Color32 FB(int x, int y) => pf[x + y * 64];
            Check("under the box a flag beside a banner: the flag pale (" + FB(40, 36).r + "), the banner plain white (" + FB(56, 36).r + ")",
                maskFB != null && FB(40, 36).r == red && FB(40, 36).g == red && White(FB(56, 36)));
            Check("each keeps its own gutter: pale beside the flag, white beside the banner, untouched between (" + FB(45, 36).r + ", " + FB(50, 36).r + ", " + FB(47, 36).r + ")",
                FB(44, 36).r == red && FB(45, 36).r == red && White(FB(51, 36)) && White(FB(50, 36)) &&
                FB(46, 36).r == 200 && FB(47, 36).r == 200 && FB(48, 36).r == 200 && FB(49, 36).r == 200);
            // The flag ends at column 43 and the banner starts at 46. Both two-texel gutters reach 44 and 45.
            var closeAtlas = Atlas();
            var closeMask = EmpireFlagBake.Apply(Model("Flag", hull, new[] { 0.5f, 0.5f, 44f / 64f, 1f },
                bannerUv: new[] { 46f / 64f, 0.5f, 1f, 1f }), closeAtlas, "drill-close-flag-and-banner", true);
            var closePixels = closeAtlas.GetPixels32();
            var flagGutter = closePixels[44 + 36 * 64];
            var bannerGutter = closePixels[45 + 36 * 64];
            Check("animated: overlapping gutters keep the colour of the closest cloth (" + flagGutter.r + ", " + bannerGutter.r + ")",
                closeMask != null && flagGutter.r == red && flagGutter.g == red && flagGutter.b == red && White(bannerGutter));
            var atlasFB0 = Atlas();
            var maskFB0 = EmpireFlagBake.Apply(Model("Flag", hull, new[] { 0.5f, 0.5f, 0.6875f, 1f }, bannerUv: new[] { 0.8125f, 0.5f, 1f, 1f }), atlasFB0, "drill-flag-and-banner-clear", false);
            var pf0 = atlasFB0.GetPixels32();
            Check("the same with the box clear: the banner plain white, the flag its own picture",
                maskFB0 != null && White(pf0[56 + 36 * 64]) && pf0[40 + 36 * 64].r == 200 && pf0[40 + 36 * 64].g == 20);
            var atlasF = Atlas(); var beforeF = atlasF.GetPixels32();
            Check("a Flag bone with the box clear: no mask, the atlas unchanged",
                EmpireFlagBake.Apply(Model("Flag", hull, flag), atlasF, "drill-flag-unasked", false) == null && Same(beforeF, atlasF.GetPixels32()));
            CheckAnimatedSharedBanner(hull, flag);

            // ---- nothing marked Flag ----
            var atlasN = Atlas(); var beforeN = atlasN.GetPixels32();
            Check("a model without a Flag bone: no mask, the atlas unchanged", EmpireFlagBake.Apply(Model("Sail", hull, flag), atlasN, "drill-noflag", true) == null && Same(beforeN, atlasN.GetPixels32()));

            // ---- a flag that shares its texels with the hull: nothing may change ----
            var atlasS = Atlas(); var beforeS = atlasS.GetPixels32();
            Check("a flag sharing every texel with the hull: no mask, the atlas unchanged", EmpireFlagBake.Apply(Model("Flag", new[] { 0.5f, 0.5f, 1f, 1f }, flag), atlasS, "drill-shared", true) == null && Same(beforeS, atlasS.GetPixels32()));

            // ---- UVs in the next tile (the SailFrigate's third flag material sits at v 1..2) ----
            var atlasW = Atlas();
            Check("a flag whose UVs lie one tile up lands on the same texels", EmpireFlagBake.Apply(Model("Flag", hull, new[] { 0.5f, 1.5f, 1f, 2f }), atlasW, "drill-wrap", true) != null && atlasW.GetPixels32()[40 + 36 * 64].r == red);

            // ---- a face with a finite but absurd UV on another part: the bake must come back, and tint nothing ----
            var atlasG = Atlas(); var beforeG = atlasG.GetPixels32();
            var started = DateTime.UtcNow;
            var maskG = EmpireFlagBake.Apply(Model("Flag", new[] { 0f, 0f, 6e5f, 6e5f }, flag), atlasG, "drill-garbage", true);
            Check("a hull face 600,000 tiles wide: Apply returns (in " + (DateTime.UtcNow - started).TotalSeconds.ToString("0.0") + " s), no mask, the atlas unchanged", maskG == null && Same(beforeG, atlasG.GetPixels32()));
        }
        catch (Exception ex) { log.AppendLine("FAIL exception: " + ex); failed++; }
        try { CheckAnimatedAtlasSharing(); }
        catch (Exception ex) { log.AppendLine("FAIL exception: " + ex); failed++; }
        try { CheckAnimatedLargeAtlas(); }
        catch (Exception ex) { log.AppendLine("FAIL exception: " + ex); failed++; }
        try { StaticExtractionSelection(); }
        catch (Exception ex) { log.AppendLine("FAIL exception: " + ex); failed++; }
        try { StaticSharedFlagAlbedo(); }
        catch (Exception ex) { log.AppendLine("FAIL exception: " + ex); failed++; }
        try { StaticCellsAndFoldSeam(); }
        catch (Exception ex) { log.AppendLine("FAIL exception: " + ex); failed++; }
        try { StaticPreviewCut(); }
        catch (Exception ex) { log.AppendLine("FAIL exception: " + ex); failed++; }
        try { StaticCells(); PackRealExtraction(MarkRealFile()); }
        catch (Exception ex) { log.AppendLine("FAIL exception: " + ex); failed++; }
        try { NationFlagBakes(); }
        catch (Exception ex) { log.AppendLine("FAIL exception: " + ex); failed++; }
        try { NationRealFile(); }
        catch (Exception ex) { log.AppendLine("FAIL exception: " + ex); failed++; }
        try { FactoryPreview(); }
        catch (Exception ex) { log.AppendLine("FAIL exception: " + ex); failed++; }
        try { PreviewCut(); }
        catch (Exception ex) { log.AppendLine("FAIL exception: " + ex); failed++; }
        log.AppendLine("TOTAL failed " + failed);
        File.WriteAllText(output, log.ToString());
        EditorApplication.Exit(failed == 0 ? 0 : 1);
    }
}

// The temporary project exercises Factory extraction and tinting without installing the game SDK.
namespace Amplitude.Mercury.Animation
{
    public sealed class Skeleton : ScriptableObject
    {
        public static string LastPrefab;   // the prefab the Factory last baked a skeleton from, by name
        public void SetPrefab(GameObject prefab) { LastPrefab = prefab != null ? prefab.name : null; }
        public void Reimport() { }
    }
}

// Stand-in for the SDK in the blank Unity project. The Factory still resolves and compares both asset GUIDs.
namespace Amplitude.Framework.Asset
{
    public static class AssetDatabase
    {
        public struct Guid { public int a, b, c, d; }
        public static Guid GetAssetGUID(UnityEngine.Object asset) => new Guid { a = asset.name.EndsWith("_Atlas", StringComparison.Ordinal) ? 1 : 2 };
    }
}
