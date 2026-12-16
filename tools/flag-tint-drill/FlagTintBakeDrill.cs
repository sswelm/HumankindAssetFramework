using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using UnityEditor;
using UnityEngine;

// The Unity side of "Flags in the owner's colour" (editor/EmpireFlagBake.Apply) run in a real Unity editor: skinned
// meshes with bone weights, a readable atlas, the mask texture, its asset and its read-back.
// The static extraction selection also runs through UniversalBaker.Build with SDK stand-ins.
// The STATIC bake's step too (EmpireFlagBake.ApplyCells): material albedos packed by Unity's own packer, as the static
// path packs them, the flag's a flat 8 x 8 swatch. And, when HAF_FLAG_DRILL_GLB names a Vehicle Lab .glb, the marking
// of its Flag part (EmpireFlagGlb.Mark) on Unity's Mono, with HAF_FLAG_DRILL_GLB_SHA256 = the hash the marked file
// must have (what another runtime wrote).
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

    static void CheckAnimatedSharedBanner(float[] hullUv, float[] clothUv)
    {
        const string prefix = "[Factory] drill-banner-overlap ";
        const string hint = "Ticking 'Flags in the owner's colour'";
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
            Check("animated: enabling Flag tint masks the shared cloth",
                EmpireFlagBake.Apply(flagOverlap, Atlas(), "drill-banner-overlap", true) != null);

            var hullOverlap = Model("Flag", hullUv, clothUv, bannerUv: hullUv);
            warning = null;
            Check("animated: overlap with the hull gives no Flag hint, even when the mesh has a Flag part",
                EmpireFlagBake.Apply(hullOverlap, Atlas(), "drill-banner-overlap", false) == null &&
                warning?.Contains("shared atlas texel") == true && !warning.Contains(hint));
        }
        finally { Application.logMessageReceived -= Capture; }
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
        var mask = EmpireFlagBake.ApplyCells(cells, flagCell, atlas, "drill-cells");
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

        var atlasN = new Texture2D(2, 2, TextureFormat.RGBA32, false);
        var cellsN = atlasN.PackTextures(Albedos(), 2, 4096);
        var beforeN = atlasN.GetPixels32();
        Check("static: no marked material: no mask, the atlas unchanged", EmpireFlagBake.ApplyCells(cellsN, new bool[5], atlasN, "drill-cells-none") == null && Same(beforeN, atlasN.GetPixels32()));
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
        var flagCell = new bool[names.Count];
        int flags = 0;
        for (int i = 0; i < names.Count; i++)
        {
            flagCell[i] = EmpireFlagGlb.IsFlagMaterial(names[i], markedMaterials) || EmpireFlagGlb.IsBannerMaterial(names[i], realBanners);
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
            var mask = EmpireFlagBake.ApplyCells(cells, flagCell, atlas, "drill-real-" + max);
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
        var atlas = Solid(4, 4, new Color32(200, 200, 200, 255));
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

            material.SetFloat("_Mode", 1f);
            material.EnableKeyword("_ALPHATEST_ON");
            material.color = new Color(1f, 1f, 1f, 0f);
            var cutout = Draw();
            Check("preview: the tint material respects Standard's alpha cutoff", cutout.hull.r < hull.r - 0.2f);
            material.color = Color.white;
            material.DisableKeyword("_ALPHATEST_ON");
            material.SetFloat("_Mode", 0f);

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
                maskB != null && Same(px, atlasB.GetPixels32()) && Same(mask.GetPixels32(), maskB.GetPixels32()));
            var atlasB2 = Atlas();
            Check("a converted rig's b013_Banner bone with the box ticked: the same",
                EmpireFlagBake.Apply(Model("b013_Banner", hull, flag, twoRenderers: true), atlasB2, "drill-banner-converted", true) != null && atlasB2.GetPixels32()[40 + 36 * 64].r == red);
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
        try { StaticExtractionSelection(); }
        catch (Exception ex) { log.AppendLine("FAIL exception: " + ex); failed++; }
        try { StaticCells(); PackRealExtraction(MarkRealFile()); }
        catch (Exception ex) { log.AppendLine("FAIL exception: " + ex); failed++; }
        try { FactoryPreview(); }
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
        public void SetPrefab(GameObject prefab) { }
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
