using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using UnityEditor;
using UnityEngine;

public static class UnityVehicleGenerateTests
{
    static readonly List<string> Rows = new List<string>(); static int failed; static string output, fixtures;
    static string Arg(string key) { var a=Environment.GetCommandLineArgs();int i=Array.IndexOf(a,key);return i>=0&&i+1<a.Length?a[i+1]:null; }
    static void Row(string text) { Rows.Add(text);File.WriteAllLines(output,Rows); }
    static void Check(string name,bool ok,string detail) { Row((ok?"PASS ":"FAIL ")+name+": "+detail);if(!ok)failed++; }
    static FieldInfo Field(string name)=>typeof(VehicleLabWindow).GetField(name,BindingFlags.Instance|BindingFlags.NonPublic|BindingFlags.Public);
    static MethodInfo Method(string name)=>typeof(VehicleLabWindow).GetMethod(name,BindingFlags.Instance|BindingFlags.NonPublic);
    static void ParallelNormals()
    {
        bool Same(float[] a, float[] b)
        {
            if (a.Length != b.Length) return false;
            var x = new byte[4 * a.Length]; var y = new byte[4 * b.Length];
            Buffer.BlockCopy(a, 0, x, 0, x.Length); Buffer.BlockCopy(b, 0, y, 0, y.Length);
            return x.SequenceEqual(y);
        }
        foreach (float scale in new[] { 1f, 1e-18f })
        {
            const int size = 129;
            var points = new List<float>(); var normals = new List<float>(); var faces = new List<int>();
            for (int y = 0; y <= size; y++) for (int x = 0; x <= size; x++)
            {
                points.AddRange(new[] { x * scale, y * scale, (float)((x % 3 - y % 4) * .125) * scale });
                normals.AddRange((x + y) % 11 == 0 ? new[] { float.NaN, float.NaN, float.NaN } : new[] { .25f, -.5f, 1f });
            }
            points.AddRange(new[] { -0f, 0f, 0f, 2f, 3f, 4f }); normals.AddRange(new[] { 0f, 0f, 0f, 0f, 0f, 1f });
            for (int y = 0; y < size; y++) for (int x = 0; x < size; x++)
            {
                int a = y * (size + 1) + x, b = a + 1, c = a + size + 1, d = c + 1;
                faces.AddRange(new[] { a, b, d, a, d, c });
            }
            var p = points.ToArray(); var f = faces.ToArray(); var n = normals.ToArray();
            var sharp = Enumerable.Range(0, f.Length / 3).Select(i => i % 7 == 0).ToArray();
            var encoded = VehicleProbe.EncodeCustomShorts(p, f, n, sharp, 1);
            var decoded = VehicleProbe.DecodeCustomShorts(p, f, sharp, encoded.d0, encoded.d1, threads: 1);
            var corners = VehicleProbe.BlenderCornerNormals(p, f, sharp, encoded.d0, encoded.d1, threads: 1);
            var data = new short[2 * f.Length]; for (int i = 0; i < f.Length; i++) { data[2 * i] = encoded.d0[i]; data[2 * i + 1] = encoded.d1[i]; }
            var vectors = VehicleProbe.DecodeBMeshCustomNormals(p, f, sharp, data, 1);
            var bmesh = VehicleProbe.EncodeBMeshCustomNormals(p, f, sharp, vectors, 1);
            foreach (int workers in new[] { 2, 4, 8, 0 })
            {
                var actual = VehicleProbe.EncodeCustomShorts(p, f, n, sharp, workers);
                bool equal = encoded.d0.SequenceEqual(actual.d0) && encoded.d1.SequenceEqual(actual.d1)
                    && Same(decoded, VehicleProbe.DecodeCustomShorts(p, f, sharp, actual.d0, actual.d1, threads: workers))
                    && Same(corners, VehicleProbe.BlenderCornerNormals(p, f, sharp, actual.d0, actual.d1, threads: workers))
                    && Same(vectors, VehicleProbe.DecodeBMeshCustomNormals(p, f, sharp, data, workers))
                    && bmesh.SequenceEqual(VehicleProbe.EncodeBMeshCustomNormals(p, f, sharp, vectors, workers));
                Check("parallel normals " + scale + " workers=" + workers, equal, "serial and parallel shorts and float bits agree");
            }
        }
    }

    static void NativeRigMeshPersistence()
    {
        string folder = "Assets/__haf_native_mesh_" + Guid.NewGuid().ToString("N");
        AssetDatabase.CreateFolder("Assets", Path.GetFileName(folder));
        GameObject root = null; var clones = new List<Mesh>();
        try
        {
            root = new GameObject("Root");
            var source = new Mesh { name = "Source" };
            source.vertices = new[] { Vector3.zero, Vector3.right, Vector3.up }; source.triangles = new[] { 0, 1, 2 };
            source.uv = new[] { Vector2.zero, Vector2.right, Vector2.up }; source.bindposes = new[] { Matrix4x4.identity };
            source.boneWeights = Enumerable.Repeat(new BoneWeight { boneIndex0 = 0, weight0 = 1 }, 3).ToArray();
            AssetDatabase.CreateAsset(source, folder + "/test_rigmesh0.asset");
            var rigid = UnityEngine.Object.Instantiate(source); rigid.name = "Rigid";
            AssetDatabase.CreateAsset(rigid, folder + "/test_rigmesh1.asset");
            var unused = UnityEngine.Object.Instantiate(source);
            AssetDatabase.CreateAsset(unused, folder + "/test_rigmesh3.asset"); // a gap is not the end of the owned set
            var rigidChild = new GameObject("Rigid"); rigidChild.transform.SetParent(root.transform, false);
            rigidChild.AddComponent<MeshFilter>().sharedMesh = rigid; rigidChild.AddComponent<MeshRenderer>();
            for (int i = 0; i < 2; i++)
            {
                var child = new GameObject("Body" + i); child.transform.SetParent(root.transform, false);
                var smr = child.AddComponent<SkinnedMeshRenderer>(); smr.sharedMesh = source; smr.bones = new[] { root.transform }; smr.rootBone = root.transform;
            }
            string path = folder + "/rig.prefab"; var prefab = PrefabUtility.SaveAsPrefabAsset(root, path);
            UnityEngine.Object.DestroyImmediate(root); root = null;
            var renderers = prefab.GetComponentsInChildren<SkinnedMeshRenderer>(true);
            for (int i = 0; i < renderers.Length; i++)
            {
                var clone = UnityEngine.Object.Instantiate(renderers[i].sharedMesh); clones.Add(clone);
                clone.uv = i == 0 ? new[] { new Vector2(.25f, .75f), Vector2.right, Vector2.up } : new Vector2[0];
                renderers[i].sharedMesh = clone;
            }
            Check("native rig persists every transient mesh", UniversalBaker.PersistNativeRigMeshes(prefab, folder, "test") == 2, "both UV and no-UV clones become assets");
            Check("native rig retains rigid mesh assets", AssetDatabase.LoadAssetAtPath<Mesh>(folder + "/test_rigmesh1.asset") != null,
                "MeshFilter references keep their original mesh alive");
            Check("native rig removes replaced originals across gaps", AssetDatabase.LoadAssetAtPath<Mesh>(folder + "/test_rigmesh0.asset") == null && AssetDatabase.LoadAssetAtPath<Mesh>(folder + "/test_rigmesh3.asset") == null,
                "only unused numbered import meshes are removed");
            AssetDatabase.SaveAssets(); AssetDatabase.Refresh();
            AssetDatabase.ImportAsset(path, ImportAssetOptions.ForceUpdate | ImportAssetOptions.ForceSynchronousImport);
            var loaded = AssetDatabase.LoadAssetAtPath<GameObject>(path); renderers = loaded.GetComponentsInChildren<SkinnedMeshRenderer>(true);
            bool intact = renderers.Length == 2 && renderers.All(r => r.sharedMesh != null && AssetDatabase.Contains(r.sharedMesh) && r.sharedMesh.vertexCount == 3);
            Check("native rig meshes survive prefab reload", intact, "SDK source retains persistent mesh references");
            Check("native rig rigid mesh survives prefab reload", loaded.GetComponentInChildren<MeshFilter>(true)?.sharedMesh != null,
                "rigid geometry remains on the saved prefab");
            if (intact)
            {
                Check("native rig remapped UVs survive", renderers[0].sharedMesh.uv[0] == new Vector2(.25f, .75f) && renderers[1].sharedMesh.uv.Length == 0, "data preserved across SaveAssets and reimport");
                Check("native rig persistence is idempotent", UniversalBaker.PersistNativeRigMeshes(loaded, folder, "test") == 0, "existing assets are retained");
                // Exercise the real preview writer: the rig cache is disposable, the preview's copied meshes are independent.
                string previewDir = folder + "/Preview"; AssetDatabase.CreateFolder(folder, "Preview");
                var atlas = new Texture2D(2, 2); AssetDatabase.CreateAsset(atlas, previewDir + "/atlas.asset");
                var originals = renderers.Select(r => r.sharedMesh).ToList();
                var originalPaths = originals.Select(AssetDatabase.GetAssetPath).ToArray();
                typeof(UniversalBaker).GetMethod("GeneratePreviewPrefab", BindingFlags.Static | BindingFlags.NonPublic)
                    .Invoke(null, new object[] { "test", previewDir, path, atlas, Vector3.zero, originals });
                var copies = Enumerable.Range(0, originals.Count).Select(i => AssetDatabase.LoadAssetAtPath<Mesh>(UniversalBaker.PreviewMeshPath(previewDir, "test", i))).ToArray();
                bool copied = copies.All(m => m != null) && copies.Zip(originals, (copy, original) => copy != original && copy.vertices.SequenceEqual(original.vertices) && copy.uv.SequenceEqual(original.uv) && copy.bindposes.SequenceEqual(original.bindposes)).All(equal => equal);
                Check("native preview copies persistent meshes", copied && originalPaths.All(p => AssetDatabase.LoadAssetAtPath<Mesh>(p) != null), "all preview meshes are independent assets with the rig's data");
                foreach (string originalPath in originalPaths) AssetDatabase.DeleteAsset(originalPath);
                string previewPath = previewDir + "/test_Preview.prefab";
                AssetDatabase.SaveAssets(); AssetDatabase.Refresh();
                AssetDatabase.ImportAsset(previewPath, ImportAssetOptions.ForceUpdate | ImportAssetOptions.ForceSynchronousImport);
                var preview = AssetDatabase.LoadAssetAtPath<GameObject>(previewPath);
                Check("native preview survives rig cache deletion", preview != null && preview.GetComponentInChildren<MeshFilter>()?.sharedMesh != null && copies.All(m => m != null && m.vertexCount == 3), "saved preview and every substitute survive deletion of their rig sources");
            }
        }
        finally
        {
            if (root != null) UnityEngine.Object.DestroyImmediate(root);
            foreach (var mesh in clones) if (mesh != null && !AssetDatabase.Contains(mesh)) UnityEngine.Object.DestroyImmediate(mesh);
            AssetDatabase.DeleteAsset(folder);
        }
    }

    static void ImageEncodingParity()
    {
        string recipe = Path.Combine(fixtures, "recipes", "fx_e2_stances.json");
        bool ok = VehicleLabWindow.GenerateHeadless(recipe, "Logs/image_encoding/source", "csharp", out string log, out string status, out string source, out string route, out _);
        Check("image encoding source", ok && route == "csharp", status); if (!ok || route != "csharp") return;
        var model = GlbReader.Read(source);
        if (model.Images.Count == 0) model.Images.Add(new HafImage { Name = "Encoding" });
        var image = model.Images[0]; image.Uri = "";
        var texture = new Texture2D(8, 8, TextureFormat.RGBA32, false);
        var decoded = new Texture2D(2, 2, TextureFormat.RGBA32, false);
        try
        {
            var colors = Enumerable.Range(0, 64).Select(i => new Color32((byte)(i * 3), (byte)(255 - i * 2), (byte)(i * 4), 255)).ToArray();
            texture.SetPixels32(colors); texture.Apply(); byte[] jpeg = ImageConversion.EncodeToJPG(texture, 95);
            if (!ImageConversion.LoadImage(decoded, jpeg)) throw new Exception("Synthetic JPEG did not decode.");
            byte[] png = ImageConversion.EncodeToPNG(decoded);
            string a = source + ".png.glb", b = source + ".jpeg.glb";
            void Write(string path, string mime, byte[] bytes) { image.MimeType = mime; image.Bytes = bytes; GlbWriter.Write(model, path); }
            Write(a, "image/png", png); Write(b, "image/jpeg", jpeg);
            Check("image encoding exact RGBA control", VehicleGenerateAcceptanceTest.CompareOutputs(a, log, b, log, out _).Count == 0, "source JPEG and PNG decoded from it match, all other bytes held");
            texture.SetPixels32(decoded.GetPixels32()); texture.Apply();
            Write(b, "image/jpeg", ImageConversion.EncodeToPNG(texture));
            Check("image encoding MIME mutation", VehicleGenerateAcceptanceTest.CompareOutputs(a, log, b, log, out _).Count > 0, "equal-pixel PNG payload falsely labelled JPEG is rejected");
            colors = Enumerable.Repeat(new Color32(240, 10, 20, 255), 64).ToArray(); texture.SetPixels32(colors); texture.Apply();
            Write(b, "image/jpeg", ImageConversion.EncodeToJPG(texture, 95));
            Check("image encoding RGB mutation", VehicleGenerateAcceptanceTest.CompareOutputs(a, log, b, log, out _).Count > 0, "different JPEG pixels rejected");
            Write(b, "image/jpeg", jpeg); var pixels = decoded.GetPixels32(); pixels[0].a = 127; texture.SetPixels32(pixels); texture.Apply();
            Write(a, "image/png", ImageConversion.EncodeToPNG(texture));
            Check("image encoding alpha mutation", VehicleGenerateAcceptanceTest.CompareOutputs(a, log, b, log, out _).Count > 0, "lost alpha rejected");
            Write(a, "image/png", png); image.Name += " changed"; Write(b, "image/jpeg", jpeg);
            Check("image encoding metadata mutation", VehicleGenerateAcceptanceTest.CompareOutputs(a, log, b, log, out _).Count > 0, "renamed image rejected");
            image.Name = image.Name.Substring(0, image.Name.Length - " changed".Length);
            model.Meshes[0].Primitives[0].Positions[0] += .125f; Write(b, "image/jpeg", jpeg);
            Check("image encoding mesh mutation", VehicleGenerateAcceptanceTest.CompareOutputs(a, log, b, log, out _).Count > 0, "geometry change beside equal pixels rejected");
            // outputs the reader LEAVES by name (a required KHR_texture_transform, as BARBAROS_FBX's tiling is written - Bake
            // Tests 2026-12-09, where the identical pair threw): compared by their bytes, and nothing throws
            string ta = source + ".tt-a.glb", tb = source + ".tt-b.glb", tc = source + ".tt-c.glb";
            RequireExtension(a, ta, "KHR_texture_transform"); File.Copy(ta, tb, true); RequireExtension(b, tc, "KHR_texture_transform");
            int Problems(string x, string y) { try { return VehicleGenerateAcceptanceTest.CompareOutputs(x, log, y, log, out _).Count; } catch { return -1; } }
            Check("left output identical", Problems(ta, tb) == 0, "byte-identical files the reader leaves pass, without a throw");
            Check("left output changed", Problems(ta, tc) > 0, "two left files that differ (geometry and image) are a problem, not a throw");
            // a left file is still read for its structure: one whose BIN chunk is cut short is refused, not passed on its bytes
            string td = source + ".tt-d.glb", te = source + ".tt-e.glb";
            byte[] cut = File.ReadAllBytes(ta); int jl = BitConverter.ToInt32(cut, 12); int binLength = BitConverter.ToInt32(cut, 20 + jl);
            if (binLength > 8) { Array.Copy(BitConverter.GetBytes(binLength - 8), 0, cut, 20 + jl, 4); Array.Copy(BitConverter.GetBytes(cut.Length - 8), 0, cut, 8, 4); Array.Resize(ref cut, cut.Length - 8); }
            File.WriteAllBytes(td, cut); File.Copy(td, te, true);
            Check("left output damaged", binLength > 8 && Problems(td, te) != 0, "a left file with a short buffer is refused although both copies are identical");
            Check("left output on one side", Problems(ta, a) > 0 && Problems(a, ta) > 0, "a file left on one side only is a problem, not a throw");
            // a PNG the FBX reader COMPOSED (Bredley_Low's metallic-roughness pair, 2026-12-09): Blender encodes it with another PNG
            // encoder, so the pair is judged by its pixels - only under that image's name, and only while the pixels agree
            string pa = source + ".composed-a.glb", pb = source + ".composed-b.glb";
            Write(pa, "image/png", png); Write(pb, "image/png", WithTextChunk(png));
            var composedName = new HashSet<string> { image.Name };
            Check("composed PNG by pixels", VehicleGenerateAcceptanceTest.CompareOutputs(pa, log, pb, log, out _, composedName).Count == 0, "a composed image another encoder wrote passes on equal pixels");
            Check("plain PNG keeps its bytes", VehicleGenerateAcceptanceTest.CompareOutputs(pa, log, pb, log, out _).Count > 0, "the same pair without the composed name is rejected");
            RequireExtension(pa, ta, "KHR_texture_transform"); RequireExtension(pb, tb, "KHR_texture_transform");
            Check("left composed PNG keeps its bytes", VehicleGenerateAcceptanceTest.CompareOutputs(ta, log, tb, log, out _, composedName).Count > 0,
                "an unsupported required extension keeps byte comparison even for a composed image with equal pixels");
            Write(pb, "image/png", ImageConversion.EncodeToPNG(texture));
            Check("composed PNG pixel mutation", VehicleGenerateAcceptanceTest.CompareOutputs(pa, log, pb, log, out _, composedName).Count > 0, "a composed image whose pixels differ is rejected");
            // a PNG the EXPORTER composed for a metallic-roughness slot (a specular-glossiness texture's roughness, 2026-12-11): judged
            // by its pixels only while it is that slot's image on both sides and its bytes are none of the sources' own
            if (model.Materials.Count == 0) model.Materials.Add(new HafMaterial { Name = "Encoding" });
            int mrTexture = model.Textures.FindIndex(t => t.Source == 0);
            if (mrTexture < 0) { model.Textures.Add(new HafTexture { Source = 0 }); mrTexture = model.Textures.Count - 1; }
            int oldMr = model.Materials[0].MetallicRoughnessTexture;
            var noSource = new HashSet<string>(); var ownBytes = new HashSet<string> { VehicleGenerateAcceptanceTest.Sha256(png) };
            model.Materials[0].MetallicRoughnessTexture = mrTexture;
            Write(pa, "image/png", png); Write(pb, "image/png", WithTextChunk(png));
            Check("exporter-composed PNG by pixels", VehicleGenerateAcceptanceTest.CompareOutputs(pa, log, pb, log, out _, null, noSource).Count == 0, "a metallic-roughness PNG no source holds passes on equal pixels");
            Check("source metallic-roughness PNG keeps its bytes", VehicleGenerateAcceptanceTest.CompareOutputs(pa, log, pb, log, out _, null, ownBytes).Count > 0, "the same pair whose bytes are a source's own image is rejected");
            Write(pb, "image/png", ImageConversion.EncodeToPNG(texture));
            Check("exporter-composed PNG pixel mutation", VehicleGenerateAcceptanceTest.CompareOutputs(pa, log, pb, log, out _, null, noSource).Count > 0, "a composed metallic-roughness image whose pixels differ is rejected");
            model.Materials[0].MetallicRoughnessTexture = oldMr;
            bool mrElsewhere = model.Materials.Any(mat => mat.MetallicRoughnessTexture >= 0 && model.Textures[mat.MetallicRoughnessTexture].Source == 0);
            Write(pa, "image/png", png); Write(pb, "image/png", WithTextChunk(png));
            Check("non-metallic-roughness PNG keeps its bytes", !mrElsewhere && VehicleGenerateAcceptanceTest.CompareOutputs(pa, log, pb, log, out _, null, noSource).Count > 0,
                mrElsewhere ? "NOT TESTED: the fixture's image is a metallic-roughness image already" : "an image outside the metallic-roughness slot is held to its bytes");
        }
        finally { UnityEngine.Object.DestroyImmediate(texture); UnityEngine.Object.DestroyImmediate(decoded); }
    }

    /// <summary>A copy of a GLB whose JSON also uses and requires the extension (the BIN chunk as it was).</summary>
    static void RequireExtension(string from, string to, string extension)
    {
        byte[] g = File.ReadAllBytes(from);
        int jsonLength = BitConverter.ToInt32(g, 12);
        var json = Newtonsoft.Json.Linq.JObject.Parse(System.Text.Encoding.UTF8.GetString(g, 20, jsonLength));
        json["extensionsUsed"] = new Newtonsoft.Json.Linq.JArray(extension); json["extensionsRequired"] = new Newtonsoft.Json.Linq.JArray(extension);
        var text = new List<byte>(System.Text.Encoding.UTF8.GetBytes(json.ToString(Newtonsoft.Json.Formatting.None)));
        while (text.Count % 4 != 0) text.Add((byte)' ');
        var rest = g.Skip(20 + jsonLength).ToArray();
        var output = new List<byte>();
        output.AddRange(BitConverter.GetBytes(0x46546C67)); output.AddRange(BitConverter.GetBytes(2)); output.AddRange(BitConverter.GetBytes(12 + 8 + text.Count + rest.Length));
        output.AddRange(BitConverter.GetBytes(text.Count)); output.AddRange(BitConverter.GetBytes(0x4E4F534A)); output.AddRange(text); output.AddRange(rest);
        File.WriteAllBytes(to, output.ToArray());
    }

    /// <summary>The PNG with a tEXt chunk after IHDR: other bytes, the same pixels (another encoder's file, in effect).</summary>
    static byte[] WithTextChunk(byte[] png)
    {
        byte[] body = System.Text.Encoding.ASCII.GetBytes("tEXtComment\0another encoder");
        uint crc = 0xFFFFFFFF;
        foreach (byte x in body) { crc ^= x; for (int k = 0; k < 8; k++) crc = (crc & 1) != 0 ? (crc >> 1) ^ 0xEDB88320u : crc >> 1; }
        crc ^= 0xFFFFFFFF;
        var chunk = new List<byte>();
        int len = body.Length - 4;
        chunk.AddRange(new[] { (byte)(len >> 24), (byte)(len >> 16), (byte)(len >> 8), (byte)len });
        chunk.AddRange(body);
        chunk.AddRange(new[] { (byte)(crc >> 24), (byte)(crc >> 16), (byte)(crc >> 8), (byte)crc });
        return png.Take(33).Concat(chunk).Concat(png.Skip(33)).ToArray();   // signature (8) + IHDR (25)
    }

    static void Availability()
    {
        bool native = HafNativeKernels.Available;
        try
        {
            foreach(bool available in new[]{false,true})
            foreach(bool blender in new[]{false,true})
            foreach(string editorDefault in new[]{"csharp","blender","","invalid"})
            {
                HafNativeKernels.Available=available;
                var labels=VehicleLabWindow.GenerateBackendLabels(blender,editorDefault);
                bool csharpDefault=editorDefault!="blender";
                Check("backend labels native="+available+" blender="+blender+" default="+editorDefault,
                    labels[2].Contains("C++")==available && labels[2].Contains("managed")==!available
                    && labels[2].Contains("unavailable")==!blender
                    && labels[1].Contains("unavailable")==!blender && labels[0].Contains("unavailable")==!blender
                    && labels[0].Contains("C#")==csharpDefault
                    && (!csharpDefault || labels[0].Contains("C++")==available)
                    && (!blender || (labels[2].Contains("fallback to Blender") && (!csharpDefault || labels[0].Contains("fallback to Blender")))),string.Join("; ",labels));
            }
        }
        finally { HafNativeKernels.Available=native; }
        bool hadPreference=EditorPrefs.HasKey(VehicleLabWindow.GenerateRouteDefaultPref);
        string oldPreference=EditorPrefs.GetString(VehicleLabWindow.GenerateRouteDefaultPref,"");
        var w=ScriptableObject.CreateInstance<VehicleLabWindow>();
        try
        {
            Field("headless").SetValue(w,true);Field("headlessDir").SetValue(w,"Logs/availability");
            Field("findBlender").SetValue(w,new Func<string>(()=>null));
            Method("LoadRecipeFromPath").Invoke(w,new object[]{Path.Combine(fixtures,"recipes/fx_e2_stances.json")});
            string path=Path.GetFullPath("Logs/availability/rig.glb");Field("outGlb").SetValue(w,path);Field("generateRoute").SetValue(w,"");
            EditorPrefs.SetString(VehicleLabWindow.GenerateRouteDefaultPref,"");
            Method("Vehicleize").Invoke(w,null);
            string generatedStatus=(string)Field("status").GetValue(w);
            Check("factory default without Blender",w.lastGenerateRoute=="csharp"&&File.Exists(path)&&generatedStatus.Contains("DONE"),generatedStatus);
            Check("result native availability",generatedStatus.Contains("C++")==native && (native || generatedStatus.Contains("managed")),generatedStatus);
            if(!File.Exists(path))return;
            byte[] original=File.ReadAllBytes(path);
            string unsupported=Path.Combine(fixtures,"no_blender.fbx");File.WriteAllText(unsupported,"not launched");Field("srcFile").SetValue(w,unsupported);
            Method("Vehicleize").Invoke(w,null);string status=(string)Field("status").GetValue(w);
            // the reason names the FBX: since the native FBX reader it is the reader's own refusal ("not a binary FBX"), no longer
            // an ".fbx needs Blender" - the check asked for ".fbx" and failed on master (2026-12-09)
            Check("unavailable fallback explains why",w.lastGenerateRoute=="csharp"&&status.Contains("Blender fallback is unavailable")&&status.IndexOf("fbx",StringComparison.OrdinalIgnoreCase)>=0&&!status.Contains("DONE"),status);
            Check("unavailable fallback preserves output",original.SequenceEqual(File.ReadAllBytes(path)),"previous GLB remains intact");
            Field("generateRoute").SetValue(w,"blender");Method("Vehicleize").Invoke(w,null);status=(string)Field("status").GetValue(w);
            Check("direct Blender unavailable",status.Contains("Blender is unavailable")&&!status.Contains("DONE")&&original.SequenceEqual(File.ReadAllBytes(path)),status);
        }
        finally
        {
            try { UnityEngine.Object.DestroyImmediate(w); }
            finally { if(hadPreference)EditorPrefs.SetString(VehicleLabWindow.GenerateRouteDefaultPref,oldPreference);else EditorPrefs.DeleteKey(VehicleLabWindow.GenerateRouteDefaultPref); }
        }
    }
    static void Recipes(string label,string[] jobs,string golden)
    {
        var captured=jobs.Where(j=>!File.Exists(Path.Combine(golden,Path.GetFileNameWithoutExtension(j)+".txt"))).ToArray();
        var r=VehicleGenerateAcceptanceTest.RunRecipes(jobs,"Logs/acceptance/"+label,golden);foreach(string l in r.body.Split('\n'))Row(label+" "+l);failed+=r.fail;
        Check(label+" exercised",r.pass+captured.Length>0,r.pass+" passed, "+r.fail+" failed, "+r.skip+" fallback/captured");
        if(captured.Length>0)
        {
            var again=VehicleGenerateAcceptanceTest.RunRecipes(captured,"Logs/acceptance/"+label+"_captured",golden);foreach(string l in again.body.Split('\n'))Row(label+" verified "+l);failed+=again.fail;
            Check(label+" captured goldens verified",again.pass>0&&again.fail==0,again.pass+" passes");
        }
    }
    static void Persistence(string recipe)
    {
        var w=ScriptableObject.CreateInstance<VehicleLabWindow>();
        try
        {
            Method("LoadRecipeFromPath").Invoke(w,new object[]{recipe});Field("generateRoute").SetValue(w,"csharp");
            string json=JsonUtility.ToJson(Method("BuildRecipe").Invoke(w,null));Check("recipe saves route",json.Contains("\"generateRoute\":\"csharp\""),"C# is recipe state");
            string saved=Path.Combine(fixtures,"route_saved.json");File.WriteAllText(saved,json);Method("LoadRecipeFromPath").Invoke(w,new object[]{saved});
            Check("recipe loads route",(string)Field("generateRoute").GetValue(w)=="csharp","explicit backend survives reload");
            Method("LoadRecipeFromPath").Invoke(w,new object[]{recipe});Check("old recipe clears route",(string)Field("generateRoute").GetValue(w)=="","absent backend returns to editor default");
            Field("generateRoute").SetValue(w,"csharp");Method("NewModel").Invoke(w,null);Check("new model clears route",(string)Field("generateRoute").GetValue(w)=="","no previous recipe backend leak");
        }
        finally{UnityEngine.Object.DestroyImmediate(w);}
    }
    // Wheel parts (2026-12-14, wheelgroup=part) through the WINDOW: a recipe that names the setting generates a wheel per part and
    // one that does not groups by distance (GenerateHeadless also holds the window's argument line to the recipe reader's); the
    // setting is recipe state - saved, loaded, cleared by a recipe without it and by New model; under the setting Verify counts
    // four wheels with the forced-axle diameter, and grouped by distance it reports two wheels with the largest extent.
    static void WheelGrouping()
    {
        string on=Path.Combine(fixtures,"recipes","fx_r_wheel_group.json"),off=Path.Combine(fixtures,"recipes","fx_r_wheel_group_off.json");
        bool a=VehicleLabWindow.GenerateHeadless(on,"Logs/wheel_group/on","csharp",out string la,out string sa,out _,out string ra,out string fa);
        Check("wheel parts: every part its own wheel generates",a&&ra=="csharp"&&la.Contains("VEHICLE wheel grouping: every part its own wheel - 4 wheel(s)")&&la.Contains(" clustered into 4 wheel(s)"),sa+" | route "+ra+" "+fa);
        bool b=VehicleLabWindow.GenerateHeadless(off,"Logs/wheel_group/off","csharp",out string lb,out string sb,out _,out string rb,out string fb);
        Check("wheel parts: grouped by distance generates",b&&rb=="csharp"&&!lb.Contains("VEHICLE wheel grouping")&&lb.Contains(" clustered into 2 wheel(s)"),sb+" | route "+rb+" "+fb);
        var w=ScriptableObject.CreateInstance<VehicleLabWindow>();
        string verify=null;
        Application.LogCallback capture=(message,trace,type)=>{if(message.StartsWith("[VehicleLab] Verify:",StringComparison.Ordinal))verify=message;};
        Application.logMessageReceived+=capture;
        try
        {
            Method("LoadRecipeFromPath").Invoke(w,new object[]{on});
            Check("wheel parts: the recipe's setting loads",(int)Field("wheelGroup").GetValue(w)==1,"wheelGroup "+Field("wheelGroup").GetValue(w));
            string json=JsonUtility.ToJson(Method("BuildRecipe").Invoke(w,null));Check("wheel parts: the setting saves",json.Contains("\"wheelGroup\":1"),"recipe state");
            string saved=Path.Combine(fixtures,"wheel_group_saved.json");File.WriteAllText(saved,json);
            Method("LoadRecipeFromPath").Invoke(w,new object[]{off});Check("wheel parts: a recipe without the setting groups by distance",(int)Field("wheelGroup").GetValue(w)==0,"wheelGroup "+Field("wheelGroup").GetValue(w));
            Method("LoadRecipeFromPath").Invoke(w,new object[]{saved});Check("wheel parts: the saved setting survives a reload",(int)Field("wheelGroup").GetValue(w)==1,"wheelGroup "+Field("wheelGroup").GetValue(w));
            verify=null;try{Method("VerifySelection").Invoke(w,null);}catch(Exception e){Row("NOTE wheel parts: Verify's report window did not open in batch mode ("+(e.InnerException??e).GetType().Name+"); its log line is read instead");}
            Check("wheel parts: Verify counts a wheel per part with its across-axle diameter",
                verify!=null&&verify.Contains("5 spinning part(s) \u2192 4 spin bone(s)")&&verify.Contains("wheel \u2300"+0.52f.ToString("0.00"))
                &&verify.Contains("Wheel parts = Every part its own wheel: no part joins another")&&!verify.Contains("stray shard")&&!verify.Contains("anchors disagree"),
                verify??"no Verify line");
            Method("LoadRecipeFromPath").Invoke(w,new object[]{off});
            verify=null;try{Method("VerifySelection").Invoke(w,null);}catch(Exception){}
            Check("wheel parts: Verify by distance names the setting when parts share a centre",
                verify!=null&&verify.Contains("5 spinning part(s) \u2192 2 spin bone(s)")&&verify.Contains("wheel \u2300"+1.81f.ToString("0.00"))
                &&verify.Contains("set Wheel parts = Every part its own wheel"),verify??"no Verify line");
            Field("wheelGroup").SetValue(w,1);Method("NewModel").Invoke(w,null);Check("wheel parts: New model returns to grouped by distance",(int)Field("wheelGroup").GetValue(w)==0,"no previous recipe's setting leaks");
        }
        finally{Application.logMessageReceived-=capture;UnityEngine.Object.DestroyImmediate(w);}
    }
    // The Sail and Rudder rows' 2-sided box (2026-12-18, saildouble=off / rudderdouble=off) through the WINDOW: a recipe with both
    // boxes unticked generates the canvas and the rudder as authored - the rig's own lines say so - and one without the keys doubles
    // them as before (GenerateHeadless also holds the window's argument line to the recipe reader's); the boxes are recipe state -
    // saved, loaded, cleared by a recipe without them and by New model; Verify says what ships.
    // The Deploy section's "Hide banners while moving" (2026-12-26, bannerhide=on) through the WINDOW: a recipe without the key
    // generates its banner always shown - the Banner bone under the body bone, and with no flag beside it no Flag bone and no Furl
    // clip -, one with bannerHide generates it under the Flag bone as every banner was before (GenerateHeadless also holds the
    // window's argument line to the recipe reader's); the box is recipe state - saved, loaded, cleared by a recipe without it and
    // by New model; Verify says which of the two it will be; the Blender backend refuses a project script from before the box.
    static void BannerBox()
    {
        string shown=Path.Combine(fixtures,"recipes","fx_e2_banner_alone.json"),hidden=Path.Combine(fixtures,"recipes","fx_e2_banner_alone_hide.json");
        bool a=VehicleLabWindow.GenerateHeadless(shown,"Logs/banner_box/shown","csharp",out string la,out string sa,out _,out string ra,out string fa);
        Check("banner box: a recipe without the key generates the banner always shown, with no Flag bone",a&&ra=="csharp"
            &&la.Contains("VEHICLE BANNER: 1 part(s) on the Banner bone, a child of the body bone")&&!la.Contains("VEHICLE FLAG:")
            &&!la.Contains("VEHICLE FLAG clip:")&&!la.Contains("VEHICLE 'Furl' stance:"),sa+" | route "+ra+" "+fa);
        bool b=VehicleLabWindow.GenerateHeadless(hidden,"Logs/banner_box/hidden","csharp",out string lb,out string sb,out _,out string rb,out string fb);
        Check("banner box: bannerHide generates the banner under the Flag bone, struck through Spin",b&&rb=="csharp"
            &&lb.Contains("VEHICLE BANNER: 1 of them on the Banner bone, a child of the Flag bone")&&lb.Contains("VEHICLE FLAG: 1 part(s) on one Flag bone")
            &&lb.Contains("VEHICLE FLAG clip: banners held below the keel through Spin"),sb+" | route "+rb+" "+fb);
        var w=ScriptableObject.CreateInstance<VehicleLabWindow>();
        string verify=null;
        Application.LogCallback capture=(message,trace,type)=>{if(message.StartsWith("[VehicleLab] Verify:",StringComparison.Ordinal))verify=message;};
        Application.logMessageReceived+=capture;
        try
        {
            bool Hide()=>(bool)Field("bannerHide").GetValue(w);
            Method("LoadRecipeFromPath").Invoke(w,new object[]{hidden});
            Check("banner box: the recipe's ticked box loads",Hide(),"bannerHide "+Hide());
            string json=JsonUtility.ToJson(Method("BuildRecipe").Invoke(w,null));
            Check("banner box: the ticked box saves",json.Contains("\"bannerHide\":true"),"recipe state");
            string saved=Path.Combine(fixtures,"banner_box_saved.json");File.WriteAllText(saved,json);
            verify=null;try{Method("VerifySelection").Invoke(w,null);}catch(Exception e){Row("NOTE banner box: Verify's report window did not open in batch mode ("+(e.InnerException??e).GetType().Name+"); its log line is read instead");}
            Check("banner box: Verify says a hidden banner rides the Flag bone and is struck",
                verify!=null&&verify.Contains("banner part(s) on the Banner bone under Flag, every face two-sided. Fly at idle and strike below the keel while moving."),verify??"no Verify line");
            Method("LoadRecipeFromPath").Invoke(w,new object[]{shown});
            Check("banner box: a recipe without the key shows the box unticked",!Hide(),"bannerHide "+Hide());
            verify=null;try{Method("VerifySelection").Invoke(w,null);}catch(Exception){}
            Check("banner box: Verify says a banner is always shown, and Generate is available for it alone",
                verify!=null&&!verify.Contains("Generate unavailable")&&verify.Contains("banner part(s) on the Banner bone under the body, every face two-sided. Always shown, in the same place on the model: no clip moves them on their own")
                &&!verify.Contains("strike below the keel"),verify??"no Verify line");
            // A FLAG BESIDE A SHOWN BANNER (the Laurore frigate's shape): the log names the flags as what is struck, and Verify says
            // whose motion is whose. Then the same banner model through the BLENDER route with the real script: the box's default
            // is the script's own too, not only its port's.
            string mixed=Path.Combine(fixtures,"recipes","fx_e2_banner_flying.json");
            bool m=VehicleLabWindow.GenerateHeadless(mixed,"Logs/banner_box/mixed","csharp",out string lm,out string sm,out _,out string rm,out string fm);
            Check("banner box: beside a shown banner the flag clip's line names the flags",m&&rm=="csharp"
                &&lm.Contains("VEHICLE BANNER: 1 part(s) on the Banner bone, a child of the body bone")&&lm.Contains("VEHICLE FLAG: 1 part(s) on one Flag bone")
                &&lm.Contains("VEHICLE FLAG clip: flags held below the keel through Spin")&&lm.Contains("idle only (the banners stay shown)")
                &&!lm.Contains("VEHICLE FLAG clip: banners"),sm+" | route "+rm+" "+fm);
            Method("LoadRecipeFromPath").Invoke(w,new object[]{mixed});
            verify=null;try{Method("VerifySelection").Invoke(w,null);}catch(Exception){}
            Check("banner box: Verify says the flag is struck and the banner beside it stays",
                verify!=null&&verify.Contains(" flag part(s) on the Flag bone and ")   // the counts are the recipe's marked ROWS (this fixture marks a ghost and a doubly listed name too), not the rig's
                &&verify.Contains(" banner part(s) on the Banner bone under the body, every face two-sided. The flag part(s) fly at idle and strike below the keel while moving. The banner part(s) are always shown, in the same place on the model (Deploy: Hide banners while moving is off)."),verify??"no Verify line");
            bool viaBlender=VehicleLabWindow.GenerateHeadless(shown,"Logs/banner_box/shown_blender","blender",out string lbl,out string sbl,out _,out string rbl,out string fbl);
            Check("banner box: the Blender route with the real script shows the banner too",viaBlender&&rbl=="blender"
                &&lbl.Contains("VEHICLE BANNER: 1 part(s) on the Banner bone, a child of the body bone")&&!lbl.Contains("VEHICLE FLAG:"),sbl+" | route "+rbl+" "+fbl);
            Method("LoadRecipeFromPath").Invoke(w,new object[]{saved});Check("banner box: the saved box survives a reload",Hide(),"bannerHide "+Hide());
            // THE BLENDER BACKEND WITH A PROJECT SCRIPT FROM BEFORE THE BOX: it knows banners= and hangs every banner under the Flag bone,
            // so it is refused by name whenever a part is marked Banner - with the box unticked as much as ticked. The script is this
            // drill project's own copy (Tools/vehicle_rig.py), put back afterwards.
            string script=HafPackageContext.ToolPath("vehicle_rig.py"),projectTools=Path.Combine(Directory.GetParent(Application.dataPath).FullName,"Tools");
            if(!Path.GetFullPath(script).StartsWith(Path.GetFullPath(projectTools),StringComparison.OrdinalIgnoreCase))Check("banner box: the script under test is the drill project's copy",false,script);
            else
            {
                byte[] kept=File.ReadAllBytes(script);
                try
                {
                    const string ran = "VEHICLE OLD SCRIPT RAN";
                    File.WriteAllText(script, "# banners=@<names file>  bannerhide=on\nprint('" + ran + "')\n");
                    foreach (string key in new[] { "fx_e2_banner_alone", "fx_e2_banner_alone_hide" })
                    {
                        bool written = VehicleLabWindow.GenerateHeadless(Path.Combine(fixtures, "recipes", key + ".json"), "Logs/banner_box/blender", "blender", out string stdout, out string refusal, out _, out _, out _);
                        Check("banner box: Generate refuses the script from before the box on " + key,
                            !written && string.IsNullOrEmpty(stdout) && refusal.Contains("Hide banners while moving") && refusal.Contains("vehicle_rig.py"), refusal);
                    }
                    VehicleLabWindow.GenerateHeadless(Path.Combine(fixtures, "recipes", "fx_e2_flag_flying.json"), "Logs/banner_box/blender", "blender", out string flagStdout, out string flagStatus, out _, out _, out _);
                    Check("banner box: Generate invokes the same script when no part is marked Banner", flagStdout?.Contains(ran) == true, flagStatus);
                }
                finally{File.WriteAllBytes(script,kept);}
            }
            Method("LoadRecipeFromPath").Invoke(w,new object[]{saved});
            Method("NewModel").Invoke(w,null);Check("banner box: New model returns to the box unticked",!Hide(),"no previous recipe's box leaks");
        }
        finally{Application.logMessageReceived-=capture;UnityEngine.Object.DestroyImmediate(w);}
    }
    // The Gun section's "Roll back (fraction of tube)" and "Roll-back frames" (2026-12-28, rollback=<permille>|<frames>) through the
    // WINDOW: a recipe with the dials generates the far arm, the carried body bone and the carriage's travel in the Recoil clip - the
    // rig's own lines say so, with the distance, the frame split and the wheels' turn read off the fixture (a 4-unit tube at 0.8 =
    // 3.20 units; 20 frames = 6 back, 2 standing, 12 forward; 3.2 on a wheel radius of 0.4 = 458.4 degrees) -, one without the keys
    // makes none, and without a barrel recoil the Recoil clip is the roll's alone (GenerateHeadless also holds the window's argument
    // line to the recipe reader's); the dials are recipe state - saved, loaded, cleared by a recipe without them and by New model;
    // Verify says what Generate will do.
    static void RollBack()
    {
        string on=Path.Combine(fixtures,"recipes","fx_roll_gun.json"),off=Path.Combine(fixtures,"recipes","fx_e3_deploy.json"),alone=Path.Combine(fixtures,"recipes","fx_roll_only.json");
        bool a=VehicleLabWindow.GenerateHeadless(on,"Logs/roll_back/gun","csharp",out string la,out string sa,out _,out string ra,out string fa);
        Check("roll back: a recipe with the dials generates the arm and the carriage's travel beside the barrel's recoil",a&&ra=="csharp"
            &&la.Contains("for a 3.20-unit roll (0.800 of a 4.0-unit tube, residual tilt 2.0 deg) below the wheels' middle")
            &&la.Contains("VEHICLE ROLLBACK clip: the carriage rolls 3.20 units back over 6 frame(s), stands 2, rolls forward over 12, from frame 3 of 'Recoil'; 2 wheel(s) turn with it (deg): Wheel_00=458.4, Wheel_01=458.4")
            &&la.Contains("VEHICLE RECOIL clip:")&&!la.Contains("will play backwards"),sa+" | route "+ra+" "+fa);
        bool b=VehicleLabWindow.GenerateHeadless(off,"Logs/roll_back/none","csharp",out string lb,out string sb,out _,out string rb,out string fb);
        Check("roll back: a recipe without the keys makes no roll-back",b&&rb=="csharp"&&!lb.Contains("ROLLBACK")&&lb.Contains("VEHICLE RECOIL clip:"),sb+" | route "+rb+" "+fb);
        bool c=VehicleLabWindow.GenerateHeadless(alone,"Logs/roll_back/alone","csharp",out string lc,out string sc,out _,out string rc,out string fc);
        Check("roll back: without a barrel recoil the Recoil clip is the roll's alone, below the gun's trunnion",c&&rc=="csharp"
            &&lc.Contains("below the gun's trunnion")
            &&lc.Contains("VEHICLE ROLLBACK clip: the carriage rolls 6.00 units back over 2 frame(s), stands 1, rolls forward over 6, from frame 4 of 'Recoil'; no wheel on the ground to turn")
            &&!lc.Contains("VEHICLE RECOIL clip:"),sc+" | route "+rc+" "+fc);
        var w=ScriptableObject.CreateInstance<VehicleLabWindow>();
        string verify=null;
        Application.LogCallback capture=(message,trace,type)=>{if(message.StartsWith("[VehicleLab] Verify:",StringComparison.Ordinal))verify=message;};
        Application.logMessageReceived+=capture;
        try
        {
            float Roll()=>(float)Field("rollBack").GetValue(w); int Frames()=>(int)Field("rollFrames").GetValue(w);
            Method("LoadRecipeFromPath").Invoke(w,new object[]{on});
            Check("roll back: the recipe's dials load",Math.Abs(Roll()-.8f)<1e-6f&&Frames()==20,"rollBack "+Roll()+" rollFrames "+Frames());
            string json=JsonUtility.ToJson(Method("BuildRecipe").Invoke(w,null));
            Check("roll back: the dials save",json.Contains("\"rollBack\":0.8")&&json.Contains("\"rollFrames\":20"),"recipe state");
            string saved=Path.Combine(fixtures,"roll_back_saved.json");File.WriteAllText(saved,json);
            verify=null;try{Method("VerifySelection").Invoke(w,null);}catch(Exception e){Row("NOTE roll back: Verify's report window did not open in batch mode ("+(e.InnerException??e).GetType().Name+"); its log line is read instead");}
            Check("roll back: Verify says the whole model rolls back and forward again in the Recoil clip",
                verify!=null&&verify.Contains("Roll back: when it fires, the whole model rolls back "+0.8f.ToString("0.##")+" of the tube's length and forward again over 20 frames of the Recoil clip, on two added bones (RootRoll, RootRollBody)"),verify??"no Verify line");   // the window writes its numbers in the machine's culture, as its other lines do
            Method("LoadRecipeFromPath").Invoke(w,new object[]{off});
            Check("roll back: a recipe without the keys shows the dial at 0 and the frames at their default",Roll()==0f&&Frames()==96,"rollBack "+Roll()+" rollFrames "+Frames());
            verify=null;try{Method("VerifySelection").Invoke(w,null);}catch(Exception){}
            Check("roll back: Verify says nothing of a roll-back that is not set",verify!=null&&!verify.Contains("Roll back"),verify??"no Verify line");
            Method("LoadRecipeFromPath").Invoke(w,new object[]{saved});
            Check("roll back: the saved dials survive a reload",Math.Abs(Roll()-.8f)<1e-6f&&Frames()==20,"rollBack "+Roll()+" rollFrames "+Frames());
            Field("rollBack").SetValue(w,1.5f);Field("rollFrames").SetValue(w,40);Method("NewModel").Invoke(w,null);
            Check("roll back: New model returns to no roll-back",Roll()==0f&&Frames()==96,"no previous recipe's dials leak");
        }
        finally{Application.logMessageReceived-=capture;UnityEngine.Object.DestroyImmediate(w);}
    }
    static void RoleDoubling()
    {
        string on=Path.Combine(fixtures,"recipes","fx_f_both_single.json"),off=Path.Combine(fixtures,"recipes","fx_f_roles.json");
        bool a=VehicleLabWindow.GenerateHeadless(on,"Logs/role_doubling/on","csharp",out string la,out string sa,out _,out string ra,out string fa);
        Check("role doubling: both boxes unticked generates the canvas and the rudder as authored",a&&ra=="csharp"
            &&la.Contains("VEHICLE not doubled: 2 mesh(es) skipped - the role's doubling is switched off (saildouble=off, rudderdouble=off)")
            &&la.Contains("(not doubled (saildouble=off) at export;")&&la.Contains("not doubled at export (rudderdouble=off)")
            &&la.Contains("VEHICLE double-sided: 1 mesh(es) made two-sided at the source"),sa+" | route "+ra+" "+fa);   // the banner alone: flags have no box
        bool b=VehicleLabWindow.GenerateHeadless(off,"Logs/role_doubling/off","csharp",out string lb,out string sb,out _,out string rb,out string fb);
        Check("role doubling: a recipe without the keys doubles both roles",b&&rb=="csharp"&&!lb.Contains("VEHICLE not doubled")
            &&lb.Contains("(double-sided at export;")&&lb.Contains("double-sided at export, always visible")
            &&lb.Contains("VEHICLE double-sided: 3 mesh(es) made two-sided at the source"),sb+" | route "+rb+" "+fb);
        var w=ScriptableObject.CreateInstance<VehicleLabWindow>();
        string verify=null;
        Application.LogCallback capture=(message,trace,type)=>{if(message.StartsWith("[VehicleLab] Verify:",StringComparison.Ordinal))verify=message;};
        Application.logMessageReceived+=capture;
        try
        {
            bool Sail()=>(bool)Field("sailSingleSided").GetValue(w); bool Rudder()=>(bool)Field("rudderSingleSided").GetValue(w);
            Method("LoadRecipeFromPath").Invoke(w,new object[]{on});
            Check("role doubling: the recipe's unticked boxes load",Sail()&&Rudder(),"sail "+Sail()+" rudder "+Rudder());
            string json=JsonUtility.ToJson(Method("BuildRecipe").Invoke(w,null));
            Check("role doubling: the unticked boxes save",json.Contains("\"sailSingleSided\":true")&&json.Contains("\"rudderSingleSided\":true"),"recipe state");
            string saved=Path.Combine(fixtures,"role_doubling_saved.json");File.WriteAllText(saved,json);
            verify=null;try{Method("VerifySelection").Invoke(w,null);}catch(Exception e){Row("NOTE role doubling: Verify's report window did not open in batch mode ("+(e.InnerException??e).GetType().Name+"); its log line is read instead");}
            Check("role doubling: Verify says the unticked roles skip doubling",
                verify!=null&&verify.Contains("1 sail part(s) on the Sail bone, not doubled (the Sail row's 2-sided box is unticked: no back faces added)")
                &&verify.Contains("1 rudder part(s), not doubled (the Rudder row's 2-sided box is unticked: no back faces added)."),verify??"no Verify line");
            // These recipes keep the default 75% Rigging reduction: the eight rope vertices project to two.
            Check("role doubling: Verify projects only the flag's back faces with both boxes unticked",
                verify!=null&&verify.Contains("Full back-face copies add ~8 projected verts.")&&verify.Contains("TOTAL: 64 verts → projected ~66"),verify??"no Verify line");
            Method("LoadRecipeFromPath").Invoke(w,new object[]{off});
            Check("role doubling: a recipe without the keys shows both boxes ticked",!Sail()&&!Rudder(),"sail "+Sail()+" rudder "+Rudder());
            verify=null;try{Method("VerifySelection").Invoke(w,null);}catch(Exception){}
            Check("role doubling: Verify says the ticked roles are two-sided",
                verify!=null&&verify.Contains("1 sail part(s) on the Sail bone, every face two-sided.")&&verify.Contains("1 rudder part(s), every face two-sided.")&&!verify.Contains("shipped as authored"),verify??"no Verify line");
            Check("role doubling: Verify projects the sail, rudder and flag back faces with the global switch off",
                verify!=null&&verify.Contains("Full back-face copies add ~24 projected verts.")&&verify.Contains("TOTAL: 64 verts → projected ~82"),verify??"no Verify line");
            Method("LoadRecipeFromPath").Invoke(w,new object[]{Path.Combine(fixtures,"recipes","fx_f_global_single.json")});
            verify=null;try{Method("VerifySelection").Invoke(w,null);}catch(Exception){}
            Check("role doubling: Verify leaves both unticked roles out with the global switch on",
                verify!=null&&verify.Contains("Full back-face copies add ~26 projected verts.")&&verify.Contains("TOTAL: 64 verts → projected ~84"),verify??"no Verify line");
            Method("LoadRecipeFromPath").Invoke(w,new object[]{saved});Check("role doubling: the saved boxes survive a reload",Sail()&&Rudder(),"sail "+Sail()+" rudder "+Rudder());
            // A LONE RUDDER (the review, 2026-12-18): with its box unticked nothing is doubled and nothing else is asked for, so the
            // gate stays shut and says which box; ticked, the doubled mesh is rig work and Generate opens. Verify asks the button's gate.
            Method("LoadRecipeFromPath").Invoke(w,new object[]{Path.Combine(fixtures,"recipes_gate","fx_g_rudder_alone_single.json")});
            verify=null;try{Method("VerifySelection").Invoke(w,null);}catch(Exception){}
            Check("role doubling: a lone rudder with its box unticked does not open Generate",
                verify!=null&&verify.Contains("\u2717 Generate unavailable: ")&&verify.Contains("Rudder (with its 2-sided box ticked)"),verify??"no Verify line");
            Method("LoadRecipeFromPath").Invoke(w,new object[]{Path.Combine(fixtures,"recipes_gate","fx_g_rudder_alone.json")});
            verify=null;try{Method("VerifySelection").Invoke(w,null);}catch(Exception){}
            Check("role doubling: a lone rudder with its box ticked opens Generate",verify!=null&&!verify.Contains("Generate unavailable")&&verify.Contains("1 rudder part(s), every face two-sided."),verify??"no Verify line");
            // THE BLENDER BACKEND WITH AN OUT-OF-DATE PROJECT SCRIPT: refused by name while a part of an unticked role is marked, not asked
            // about otherwise. The script is this drill project's own copy (Tools/vehicle_rig.py), put back afterwards.
            string script=HafPackageContext.ToolPath("vehicle_rig.py"),projectTools=Path.Combine(Directory.GetParent(Application.dataPath).FullName,"Tools");
            if(!Path.GetFullPath(script).StartsWith(Path.GetFullPath(projectTools),StringComparison.OrdinalIgnoreCase))Check("role doubling: the script under test is the drill project's copy",false,script);
            else
            {
                byte[] kept=File.ReadAllBytes(script);
                bool GenerateWithBlender(string key, out string stdout, out string status) =>
                    VehicleLabWindow.GenerateHeadless(Path.Combine(fixtures, "recipes", key + ".json"),
                        "Logs/role_doubling/blender", "blender", out stdout, out status, out _, out _, out _);
                try
                {
                    const string ran = "VEHICLE OLD SCRIPT RAN";
                    File.WriteAllText(script, "print('" + ran + "')\n");
                    foreach (string role in new[] { "sail", "rudder" })
                    {
                        bool written = GenerateWithBlender("fx_f_" + role + "_single", out string stdout, out string refusal);
                        Check("role doubling: Generate refuses the old script with only the " + role + " box unticked",
                            !written && string.IsNullOrEmpty(stdout) && refusal.Contains("2-sided box is unticked") &&
                            refusal.Contains("vehicle_rig.py"), refusal);
                    }
                    GenerateWithBlender("fx_f_roles", out string acceptedStdout, out string acceptedStatus);
                    Check("role doubling: Generate invokes the same script with both boxes ticked", acceptedStdout?.Contains(ran) == true, acceptedStatus);
                    File.WriteAllText(script, "# saildouble=off rudderdouble=off\nprint('" + ran + "')\n");
                    bool writtenTwin = GenerateWithBlender("fx_f_twin_single", out string twinStdout, out string weldRefusal);
                    Check("role doubling: Generate refuses a script without the weld warning", !writtenTwin &&
                        string.IsNullOrEmpty(twinStdout) && weldRefusal.Contains("cannot warn"), weldRefusal);
                }
                finally{File.WriteAllBytes(script,kept);}
                bool current = GenerateWithBlender("fx_f_twin_single", out _, out string currentStatus);
                Check("role doubling: Generate succeeds with the packaged script and a box unticked", current, currentStatus);
            }
            Method("LoadRecipeFromPath").Invoke(w,new object[]{saved});
            Method("NewModel").Invoke(w,null);Check("role doubling: New model returns to both boxes ticked",!Sail()&&!Rudder(),"no previous recipe's box leaks");
        }
        finally{Application.logMessageReceived-=capture;UnityEngine.Object.DestroyImmediate(w);}
    }
    static List<Vector3> Expected(HafModel model,int animation,double time)
    {
        var world=HafTransforms.WorldMatrices(model,animation<0?null:HafTransforms.PoseAt(model,animation,time));var points=new List<Vector3>();
        for(int n=0;n<model.Nodes.Count;n++)if(model.Nodes[n].Mesh>=0)
            foreach(var primitive in model.Meshes[model.Nodes[n].Mesh].Primitives)
            {
                var values=HafTransforms.WorldPositions(model,n,primitive,world);
                for(int v=0;v<values.Length;v+=3)points.Add(new Vector3((float)-values[v],(float)values[v+1],(float)values[v+2]));
            }
        return points;
    }
    static List<Vector3> Rendered(GameObject root)
    {
        var points=new List<Vector3>();
        foreach(var renderer in root.GetComponentsInChildren<SkinnedMeshRenderer>())
        {
            var mesh=new Mesh();try{renderer.BakeMesh(mesh);points.AddRange(mesh.vertices.Select(v=>renderer.transform.TransformPoint(v)));}finally{UnityEngine.Object.DestroyImmediate(mesh);}
        }
        foreach(var filter in root.GetComponentsInChildren<MeshFilter>())points.AddRange(filter.sharedMesh.vertices.Select(v=>filter.transform.TransformPoint(v)));
        return points;
    }
    static void GeneratedPlayback()
    {
        foreach (string backend in new[] { "csharp", "blender" })
        {
            var w = ScriptableObject.CreateInstance<VehicleLabWindow>();
            string clipboard = EditorGUIUtility.systemCopyBuffer;
            string playback = null;
            Application.LogCallback capture = (message, trace, type) => { if (message.StartsWith("[VehicleLab] preview:", StringComparison.Ordinal)) playback = message; };
            Application.logMessageReceived += capture;
            try
            {
                Method("LoadRecipeFromPath").Invoke(w, new object[] { Path.Combine(fixtures, "recipes/fx_r_wheels.json") });
                string path = Path.GetFullPath("Logs/playback/" + backend + "/fresh.glb");
                Directory.CreateDirectory(Path.GetDirectoryName(path));
                Field("outGlb").SetValue(w, path);
                Field("generateRoute").SetValue(w, backend);
                Field("previewPaused").SetValue(w, true);
                Field("spinT").SetValue(w, 17f);
                Field("lastTick").SetValue(w, EditorApplication.timeSinceStartup - 120.0);
                double started = EditorApplication.timeSinceStartup;
                Method("Vehicleize").Invoke(w, null);
                var go = (GameObject)Field("inst").GetValue(w);
                var clip = (AnimationClip)Field("spinClip").GetValue(w);
                Check(backend + " Generate builds a playable preview", go != null && clip != null && File.Exists(path), (string)Field("status").GetValue(w));
                if (go == null || clip == null) continue;
                Check(backend + " Generate resumes and rewinds", !(bool)Field("previewPaused").GetValue(w) && (float)Field("spinT").GetValue(w) == 0f, "old pause and playhead cleared");
                Check(backend + " Generate logs the actual preview clip", playback != null && playback.Contains("playing '" + clip.name + "'"), playback ?? "no preview diagnostic");
                double clock = (double)Field("lastTick").GetValue(w);
                Check(backend + " Generate rebases the preview clock", clock >= started, "clock is " + (EditorApplication.timeSinceStartup - clock).ToString("0.###") + " seconds old");
                Method("Tick").Invoke(w, null);
                float time = (float)Field("spinT").GetValue(w);
                Check(backend + " first tick starts at the fresh clip", time >= 0f && time < 1f, "playhead " + time.ToString("0.###") + " seconds");
                clip.SampleAnimation(go, 0f); var rest = Rendered(go);
                clip.SampleAnimation(go, clip.length * .25f); var moving = Rendered(go);
                Check(backend + " generated preview actually moves", rest.Count == moving.Count && rest.Zip(moving, (a, b) => (a - b).sqrMagnitude).Any(d => d > 1e-8f), "sampled skinned vertices change");
            }
            finally
            {
                Application.logMessageReceived -= capture;
                EditorGUIUtility.systemCopyBuffer = clipboard;
                Method("DestroyPreview").Invoke(w, null); UnityEngine.Object.DestroyImmediate(w);
            }
        }
    }
    static void Preview(string key)
    {
        string recipe=Path.Combine(fixtures,"recipes",key+".json");
        bool a=VehicleLabWindow.GenerateHeadless(recipe,"Logs/preview/"+key+"/blender","blender",out string la,out string sa,out string pa,out _,out _);
        bool b=VehicleLabWindow.GenerateHeadless(recipe,"Logs/preview/"+key+"/csharp","csharp",out string lb,out string sb,out string pb,out string route,out string fallback);
        Check(key+" preview runs",a&&b&&route=="csharp",!a?sa:!b?sb:route+" "+fallback);if(!a||!b||route!="csharp")return;
        var w=ScriptableObject.CreateInstance<VehicleLabWindow>();
        try
        {
            // Blender's actual GLB is the reference. Its reader samples poses independently of
            // Unity's clips/skinning and the window's preview wiring; no FBX unit conventions enter.
            var reference=GlbReader.Read(pa);w.BuildGlbPreview(pb);var go=(GameObject)Field("inst").GetValue(w);var clips=(List<AnimationClip>)Field("previewClips").GetValue(w);
            Check(key+" GLB preview",go!=null&&go.GetComponentsInChildren<SkinnedMeshRenderer>().Length>0,"live skinned preview");
            Check(key+" action names",clips.Select(c=>c.name).OrderBy(x=>x).SequenceEqual(reference.Animations.Select(c=>c.Name).OrderBy(x=>x)),string.Join(",",clips.Select(c=>c.name)));
            if(clips.Any(c=>c.name=="Spin"))Check(key+" Spin first",clips[0].name=="Spin",string.Join(",",clips.Select(c=>c.name)));
            var rest=Expected(reference,-1,0);var box=new Bounds(rest[0],Vector3.zero);foreach(var point in rest)box.Encapsulate(point);float tolerance=Mathf.Max(.0001f,box.size.magnitude*.0001f);
            Check(key+" rest preview",RigRouteAcceptanceTest.ComparePositionSets(rest,Rendered(go),tolerance,out _)==null,"Unity skinned vertices match Blender GLB read-back");
            foreach(var clip in clips)
            {
                int index=reference.Animations.FindIndex(an=>an.Name==clip.name);double duration=reference.Animations[index].Duration;string problem=null;int samples=0;
                for(int f=0;f<=Math.Ceiling(duration*24);f++)
                {
                    double time=Math.Min(duration,f/24.0);clip.SampleAnimation(go,(float)time);samples++;
                    problem=RigRouteAcceptanceTest.ComparePositionSets(Expected(reference,index,time),Rendered(go),tolerance,out _);if(problem!=null)break;
                }
                Check(key+" "+clip.name+" sampled preview",problem==null&&Math.Abs(clip.length-duration)<.001,samples+" frames: "+problem);
            }
            if(clips.Count>0)clips[0].SampleAnimation(go,0);
            var expected=Expected(reference,clips.Count>0?reference.Animations.FindIndex(an=>an.Name==clips[0].name):-1,0);
            go.transform.localScale*=1.1f;Check(key+" preview scale mutation",RigRouteAcceptanceTest.ComparePositionSets(expected,Rendered(go),tolerance,out _)!=null,"incorrect preview placement/scale rejected");go.transform.localScale=Vector3.one;
            Check(key+" no auxiliary FBX",!File.Exists(Path.Combine(Path.GetDirectoryName(pb),key+"_Spin_preview.fbx")),"C# preview consumes its GLB");
            string copy=pb+".compare.glb";File.Copy(pb,copy,true);string gun=pb+".gun.txt";if(File.Exists(gun))File.Copy(gun,copy+".gun.txt",true);else if(File.Exists(copy+".gun.txt"))File.Delete(copy+".gun.txt");
            Check("acceptance intact control",VehicleGenerateAcceptanceTest.CompareOutputs(pb,lb,copy,lb,out _).Count==0,"real written rig");
            Check("acceptance log mutation",VehicleGenerateAcceptanceTest.CompareOutputs(pb,lb,copy,lb.Replace("VEHICLE export totals:","VEHICLE export totals: changed"),out _).Count>0,"changed diagnostics rejected");
            File.WriteAllText(copy+".gun.txt","changed");Check("acceptance gun mutation",VehicleGenerateAcceptanceTest.CompareOutputs(pb,lb,copy,lb,out _).Count>0,"changed or spurious gun span rejected");
            var bytes=File.ReadAllBytes(copy);bytes[bytes.Length-1]^=1;File.WriteAllBytes(copy,bytes);
            bool caught=false;try{caught=VehicleGenerateAcceptanceTest.CompareOutputs(pb,lb,copy,lb,out _).Count>0;}catch{caught=true;}Check("acceptance file mutation",caught,"changed GLB rejected");
        }
        finally{Method("DestroyPreview").Invoke(w,null);UnityEngine.Object.DestroyImmediate(w);}
    }
    static void SecondSourceFingerprint()
    {
        string recipe=Path.Combine(fixtures,"recipes/fx_f_merge_textures.json");var json=Newtonsoft.Json.Linq.JObject.Parse(File.ReadAllText(recipe));string source=(string)json["srcFile"],second=(string)json["srcFile2"];
        var before=VehicleGenerateAcceptanceTest.GoldenInputs(recipe,source);Check("second source fingerprint",before.ContainsKey("source2"),"merged model belongs to golden provenance");
        byte[] bytes=File.ReadAllBytes(second);try{var changed=(byte[])bytes.Clone();changed[changed.Length-1]^=1;File.WriteAllBytes(second,changed);var after=VehicleGenerateAcceptanceTest.GoldenInputs(recipe,source);Check("second source mutation",before["source2"]!=after["source2"]&&before["recipe"]==after["recipe"],"changed second model invalidates provenance without a recipe edit");}finally{File.WriteAllBytes(second,bytes);}
    }

    static void StaleBaseline()
    {
        // Own every input: repairing a saved project's golden must not break this regression check.
        string work="Logs/stale_fixture/"+Guid.NewGuid().ToString("N");
        string recipe=Path.Combine(fixtures,"stale_baseline.json"),goldenDir=work+"/goldens";
        string golden=Path.Combine(goldenDir,"stale_baseline.txt");
        var json=Newtonsoft.Json.Linq.JObject.Parse(File.ReadAllText(Path.Combine(fixtures,"recipes/fx_e2_stances.json")));
        File.WriteAllText(recipe,json.ToString());
        var captured=VehicleGenerateAcceptanceTest.RunRecipes(new[]{recipe},work+"/capture",goldenDir);
        Check("stale fixture captured",captured.fail==0&&captured.skip==1&&File.Exists(golden),captured.body);
        if(!File.Exists(golden))return;
        var intact=VehicleGenerateAcceptanceTest.RunRecipes(new[]{recipe},work+"/intact",goldenDir);
        Check("stale fixture intact",intact.fail==0&&intact.pass==1,intact.body);
        byte[] original=File.ReadAllBytes(golden);
        json["degrees"]=-180;File.WriteAllText(recipe,json.ToString());
        var stale=VehicleGenerateAcceptanceTest.RunRecipes(new[]{recipe},work+"/changed",goldenDir);
        Check("stale baseline rejected",stale.fail==1&&stale.body.Contains("stale by input"),stale.body);
        Check("stale golden preserved",original.SequenceEqual(File.ReadAllBytes(golden)),"existing golden is unchanged");
        var candidates=Directory.Exists(work+"/changed")?Directory.GetFiles(work+"/changed","*.candidate.txt",SearchOption.AllDirectories):new string[0];
        Check("stale candidate retained",candidates.Length==1,candidates.FirstOrDefault()??"none");
        if(candidates.Length!=1)return;
        File.Copy(candidates[0],golden,true); // This synthetic golden alone is deliberately refreshed.
        var refreshed=VehicleGenerateAcceptanceTest.RunRecipes(new[]{recipe},work+"/refreshed",goldenDir);
        Check("refreshed baseline verified",refreshed.fail==0&&refreshed.pass==1,refreshed.body);
    }

    // Real Generate entry point, including any Blender fallback, in the isolated project. These are measurements,
    // not timing assertions: CPU load changes timings. Every repeated run must keep its route and complete GLB bytes.
    public static void RunPerformance()
    {
        output = Arg("-hafGenerateOutput");
        try
        {
            string recipes = Arg("-hafGenerateRecipes");
            string requested = Arg("-hafGeneratePerformanceModels");
            var keys = (string.IsNullOrEmpty(requested) ? "khelandion_2,triconter_split,salegs_revenge_split_fused,spanish_battleship_espana_split_fused" : requested).Split(',');
            string runsText = Arg("-hafGeneratePerformanceRuns");
            int runs = string.IsNullOrEmpty(runsText) ? 3 : int.Parse(runsText, System.Globalization.CultureInfo.InvariantCulture);
            if (runs < 1 || runs > 10) throw new ArgumentOutOfRangeException("runs", "Use 1 to 10 repetitions.");
            foreach (string key in keys)
            {
                string referenceHash = null, referenceRoute = null;
                for (int i = 0; i < runs; i++)
                {
                    var watch = System.Diagnostics.Stopwatch.StartNew();
                    bool ok = VehicleLabWindow.GenerateHeadless(Path.Combine(recipes, key + ".json"), "Logs/performance/" + key, "csharp",
                        out _, out string status, out string path, out string route, out string fallback);
                    watch.Stop();
                    if (!ok) { Check("performance " + key, false, status); break; }
                    string hash;
                    using (var sha = System.Security.Cryptography.SHA256.Create()) hash = BitConverter.ToString(sha.ComputeHash(File.ReadAllBytes(path))).Replace("-", "");
                    Check("performance " + key + " run " + (i + 1), referenceHash == null || (referenceHash == hash && referenceRoute == route),
                        watch.ElapsedMilliseconds + " ms; route=" + route + "; sha256=" + hash + (string.IsNullOrEmpty(fallback) ? "" : "; fallback=" + fallback));
                    referenceHash = hash; referenceRoute = route;
                }
            }
        }
        catch (Exception e) { Check("exception", false, e.ToString()); }
        Row("TOTAL failed " + failed); EditorApplication.Exit(failed == 0 ? 0 : 1);
    }

    public static void RunChecks()
    {
        output=Arg("-hafGenerateOutput");fixtures=Arg("-hafGenerateFixtures");
        try
        {
            ParallelNormals();NativeRigMeshPersistence();ImageEncodingParity();Availability();SecondSourceFingerprint();foreach(string key in new[]{"fx_e2_stances","fx_e3_deploy","fx_f_layers"})Preview(key);
            StaleBaseline();WheelGrouping();RoleDoubling();BannerBox();RollBack();Preview("fx_roll_short");
        }
        catch(Exception e){Check("exception",false,e.ToString());}
        Row("TOTAL failed "+failed);EditorApplication.Exit(failed==0?0:1);
    }

    // The saved recipes alone, or the subset -hafGenerateOnly names (comma-separated recipe stems): the way a stale Lab golden is
    // re-blessed - the drill deletes the named goldens from ITS copy of the project, this captures them from Blender and verifies
    // the capture by a second generation on both backends (Recipes). Nothing here touches the user's project.
    public static void RunSaved()
    {
        output=Arg("-hafGenerateOutput");fixtures=Arg("-hafGenerateFixtures");
        try
        {
            string saved=Arg("-hafGenerateRecipes");var only=(Arg("-hafGenerateOnly")??"").Split(new[]{','},StringSplitOptions.RemoveEmptyEntries).Select(s=>s.Trim()).Where(s=>s.Length>0).ToArray();
            if(!Directory.Exists(saved))Check("saved recipes",false,"recipes not found");
            else
            {
                var jobs=Directory.GetFiles(saved,"*.json").Where(j=>only.Length==0||only.Contains(Path.GetFileNameWithoutExtension(j),StringComparer.OrdinalIgnoreCase)).ToArray();
                Check("saved recipes selected",jobs.Length>0&&(only.Length==0||jobs.Length==only.Length),jobs.Length+" recipe(s)"+(only.Length>0?" of "+string.Join(",",only):""));
                if(jobs.Length>0)Recipes("saved",jobs,"Tools/lab_golden");
            }
        }
        catch(Exception e){Check("exception",false,e.ToString());}
        Row("TOTAL failed "+failed);EditorApplication.Exit(failed==0?0:1);
    }

    public static void RunPreview()
    {
        output=Arg("-hafGenerateOutput");fixtures=Arg("-hafGenerateFixtures");
        try { GeneratedPlayback(); SecondSourceFingerprint(); foreach(string key in new[]{"fx_e2_stances","fx_e3_deploy","fx_f_layers"})Preview(key); }
        catch(Exception e){Check("exception",false,e.ToString());}
        Row("TOTAL failed "+failed);EditorApplication.Exit(failed==0?0:1);
    }

    public static void RunAvailability()
    {
        output=Arg("-hafGenerateOutput");fixtures=Arg("-hafGenerateFixtures");
        try{Availability();}catch(Exception e){Check("exception",false,e.ToString());}
        Row("TOTAL failed "+failed);EditorApplication.Exit(failed==0?0:1);
    }

    public static void Run()
    {
        output=Arg("-hafGenerateOutput");fixtures=Arg("-hafGenerateFixtures");
        try
        {
            var keys=new[]{"fx_e2_stances","fx_e3_deploy","fx_f_global","fx_f_layers","fx_f_merge_textures","fx_f_uv_inactive","fx_f_signed_zero"};
            var jobs=keys.Select(k=>Path.Combine(fixtures,"recipes",k+".json")).ToArray();
            ParallelNormals();NativeRigMeshPersistence();ImageEncodingParity();Availability();SecondSourceFingerprint();Persistence(jobs[0]);StaleBaseline();Recipes("fixtures",jobs,"Tools/fixture_goldens");
            GeneratedPlayback(); WheelGrouping(); RoleDoubling(); BannerBox(); RollBack(); foreach(string key in new[]{"fx_e2_stances","fx_e3_deploy","fx_f_layers","fx_roll_short"})Preview(key);
            string saved=Arg("-hafGenerateRecipes");if(Directory.Exists(saved))Recipes("saved",Directory.GetFiles(saved,"*.json"),"Tools/lab_golden");else Check("saved recipes",false,"recipes not found");
        }
        catch(Exception e){Check("exception",false,e.ToString());}
        Row("TOTAL failed "+failed);EditorApplication.Exit(failed==0?0:1);
    }
}
