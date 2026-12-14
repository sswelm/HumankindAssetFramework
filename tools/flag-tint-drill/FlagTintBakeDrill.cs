using System;
using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEngine;

// The Unity side of "Flags in the owner's colour" (editor/EmpireFlagBake.Apply) run in a real Unity editor: skinned
// meshes with bone weights, a readable atlas, the mask texture, its asset and its read-back. It does NOT run the Model
// Factory's bake: the mesh and the atlas here are built by hand, with the shapes the bake hands over.
public static class FlagTintBakeDrill
{
    static readonly System.Text.StringBuilder log = new System.Text.StringBuilder();
    static int failed;
    static void Check(string name, bool ok) { log.AppendLine((ok ? "PASS " : "FAIL ") + name); if (!ok) failed++; }

    // A model of two quads under `root`: a hull quad on bone "Root" and a flag quad on `flagBone`, each over its own UV box.
    static GameObject Model(string flagBone, float[] hullUv, float[] flagUv, bool twoRenderers = false)
    {
        var root = new GameObject("drill_model");
        var bRoot = new GameObject("Root").transform; bRoot.SetParent(root.transform);
        var bFlag = new GameObject(flagBone).transform; bFlag.SetParent(bRoot);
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
            m.bindposes = new[] { Matrix4x4.identity, Matrix4x4.identity };
            return m;
        }
        void Add(string n, Mesh m)
        {
            var go = new GameObject(n); go.transform.SetParent(root.transform);
            var smr = go.AddComponent<SkinnedMeshRenderer>();
            smr.bones = new[] { bRoot, bFlag }; smr.sharedMesh = m;
        }
        if (twoRenderers) { Add("hull", Quads((hullUv, 0))); Add("Mesh_Flag", Quads((flagUv, 1))); }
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
            var mask = EmpireFlagBake.Apply(Model("Flag", hull, flag), atlas, "drill");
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
            var maskC = EmpireFlagBake.Apply(Model("b012_Flag", hull, flag, twoRenderers: true), atlasC, "drill-converted");
            Check("a converted rig's b012_Flag bone, flag and hull in separate renderers: the same flag is found", maskC != null && atlasC.GetPixels32()[40 + 36 * 64].r == red && atlasC.GetPixels32()[10 + 10 * 64].r == 120);

            // ---- nothing marked Flag ----
            var atlasN = Atlas(); var beforeN = atlasN.GetPixels32();
            Check("a model without a Flag bone: no mask, the atlas unchanged", EmpireFlagBake.Apply(Model("Sail", hull, flag), atlasN, "drill-noflag") == null && Same(beforeN, atlasN.GetPixels32()));

            // ---- a flag that shares its texels with the hull: nothing may change ----
            var atlasS = Atlas(); var beforeS = atlasS.GetPixels32();
            Check("a flag sharing every texel with the hull: no mask, the atlas unchanged", EmpireFlagBake.Apply(Model("Flag", new[] { 0.5f, 0.5f, 1f, 1f }, flag), atlasS, "drill-shared") == null && Same(beforeS, atlasS.GetPixels32()));

            // ---- UVs in the next tile (the SailFrigate's third flag material sits at v 1..2) ----
            var atlasW = Atlas();
            Check("a flag whose UVs lie one tile up lands on the same texels", EmpireFlagBake.Apply(Model("Flag", hull, new[] { 0.5f, 1.5f, 1f, 2f }), atlasW, "drill-wrap") != null && atlasW.GetPixels32()[40 + 36 * 64].r == red);

            // ---- a face with a finite but absurd UV on another part: the bake must come back, and tint nothing ----
            var atlasG = Atlas(); var beforeG = atlasG.GetPixels32();
            var started = DateTime.UtcNow;
            var maskG = EmpireFlagBake.Apply(Model("Flag", new[] { 0f, 0f, 6e5f, 6e5f }, flag), atlasG, "drill-garbage");
            Check("a hull face 600,000 tiles wide: Apply returns (in " + (DateTime.UtcNow - started).TotalSeconds.ToString("0.0") + " s), no mask, the atlas unchanged", maskG == null && Same(beforeG, atlasG.GetPixels32()));
        }
        catch (Exception ex) { log.AppendLine("FAIL exception: " + ex); failed++; }
        log.AppendLine("TOTAL failed " + failed);
        File.WriteAllText(output, log.ToString());
        EditorApplication.Exit(failed == 0 ? 0 : 1);
    }
}
