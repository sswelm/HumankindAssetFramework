// Generate on both backends through the actual window entry point. The Blender run owns the
// golden's provenance; an automatic fallback is reported, never counted as C# acceptance.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEngine;

public static class VehicleGenerateAcceptanceTest
{
    public static BakeTestSection RunSection()
    {
        string project = Directory.GetParent(Application.dataPath).FullName;
        string recipes = Path.Combine(project, "Assets/FactorySource/VehicleLab/Recipes");
        if (!Directory.Exists(recipes)) return new BakeTestSection { title = "Vehicle Generate backend acceptance", skip = 1, body = "SKIP: no saved Vehicle Lab recipes" };
        return RunRecipes(Directory.GetFiles(recipes, "*.json"), "Logs/bake_tests/lab_routes", Path.Combine(project, "Tools/lab_golden"));
    }

    internal static BakeTestSection RunRecipes(IEnumerable<string> recipes, string workRelative, string goldenDir)
    {
        var result = new BakeTestSection { title = "Vehicle Generate: Blender and C# outputs, logs, gun sidecars and Lab goldens" };
        var lines = new List<string>();
        if (!UniversalBaker.BlenderAvailable() || !File.Exists(HafPackageContext.ToolPath("vehicle_rig.py")))   // FindBlender never returns empty (review of #188)
        { result.fail++; result.body = "FAIL: Blender and vehicle_rig.py are required for backend acceptance"; return result; }
        var jobs = recipes.OrderBy(p => Path.GetFileName(p), StringComparer.OrdinalIgnoreCase).ToList();
        string project = Path.GetFullPath(Directory.GetParent(Application.dataPath).FullName);
        string runRelative = workRelative.TrimEnd('/', '\\') + "/" + Guid.NewGuid().ToString("N");
        string work = Path.GetFullPath(Path.Combine(project, runRelative));
        if (!work.StartsWith(project + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase)) throw new ArgumentException("acceptance output must stay in the project");
        bool retain = false; int expectedFallbacks = 0;
        try
        {
            foreach (string recipe in jobs)
            {
                string name = Path.GetFileNameWithoutExtension(recipe);
                try
                {
                    if (!VehicleLabWindow.ReadRecipe(recipe, out string source, out _) || !File.Exists(source))
                    { result.skip++; lines.Add("SKIP " + name + ": source unavailable"); continue; }
                    BakeTestRunnerWindow.Progress.Step(name + " — Generate on both backends", (float)jobs.IndexOf(recipe) / Math.Max(1, jobs.Count));
                    bool a = VehicleLabWindow.GenerateHeadless(recipe, runRelative + "/blender", "blender", out string logA, out string statusA, out string pathA, out string routeA, out _, blendersCut: true);
                    bool b = VehicleLabWindow.GenerateHeadless(recipe, runRelative + "/csharp", "csharp", out string logB, out string statusB, out string pathB, out string routeB, out string fallback, blendersCut: true);
                    if (!a || !b) { result.fail++; retain = true; lines.Add("FAIL " + name + ": Generate failed: " + (!a ? statusA : statusB)); continue; }
                    var problems = CompareOutputs(pathA, logA, pathB, logB, out var snapshot, ComposedImageNames(source), SourceImageHashes(recipe, source));
                    if (routeA != "blender") problems.Add("the reference run did not use Blender");
                    bool usedFallback = routeB != "csharp";
                    // a Blender fallback passes only where the C# cannot run at all (a source it does not read); any other reason - a
                    // reader refusal, the material preflight, a stage's named limit, a crash - is C# coverage LOST, and fails here rather
                    // than passing as a skip (review of #188/#191: 22 C# recipes could have dropped to 1 under "0 failures")
                    if (usedFallback && !BlenderVehicleRigInProcess.ExpectedFallback(source, fallback))
                        problems.Add((string.IsNullOrEmpty(fallback) || fallback.StartsWith("the C# rig run failed", StringComparison.Ordinal) ? "C# failed unexpectedly: " : "C# coverage lost - the recipe fell back to Blender: ") + fallback);
                    if (problems.Count > 0) { result.fail++; retain = true; lines.Add("FAIL " + name + ": " + string.Join("; ", problems)); continue; }
                    string golden = Path.Combine(goldenDir, name + ".txt");
                    var inputs = GoldenInputs(recipe, source);
                    if (!File.Exists(golden))
                    { BakeGoldenFiles.Capture(golden, snapshot, inputs); result.skip++; lines.Add("CAPTURED " + name + ": backend outputs match; first Blender golden captured, rerun to verify"); continue; }
                    var verdict = BakeGoldenFiles.Judge(golden, snapshot, inputs, out string reason, out string note);
                    if (verdict != BakeGoldenRules.GoldenVerdict.Match)
                    {
                        string candidate = Path.Combine(work, name + ".candidate.txt"); BakeGoldenFiles.Capture(candidate, snapshot, inputs);
                        result.fail++; retain = true; lines.Add("FAIL " + name + ": Lab golden — " + reason + "; candidate " + candidate); continue;
                    }
                    if (usedFallback) { result.skip++; expectedFallbacks++; lines.Add("FALLBACK " + name + ": expected (a source the C# does not read) — Blender outputs and golden match; C# acceptance not exercised — " + fallback); continue; }
                    result.pass++; lines.Add("PASS " + name + ": GLB matches (byte-identical or pixel-verified source JPEG), diagnostics and gun sidecar; read-back rig and Lab golden match" + note);
                }
                catch (OperationCanceledException) { throw; }
                catch (Exception e) { result.fail++; retain = true; lines.Add("FAIL " + name + ": " + e.GetType().Name + ": " + e.Message); }
                BakeTestRunnerWindow.Progress.ThrowIfCancelled();
            }
        }
        finally
        {
            if (!retain && Directory.Exists(work)) try { Directory.Delete(work, true); } catch (IOException e) { lines.Add("Cleanup retained " + work + ": " + e.Message); }
        }
        if (jobs.Count == 0) { result.skip++; lines.Add("SKIP: no recipes"); }
        else lines.Add(result.pass + " recipe(s) generated in C# and accepted, " + expectedFallbacks + " expected Blender fallback(s); any other fallback is a FAIL above");
        if (retain) lines.Add("Evidence retained in " + work);
        result.body = string.Join("\n", lines); return result;
    }

    internal static Dictionary<string,string> GoldenInputs(string recipe, string source)
    {
        var inputs = new Dictionary<string,string> { ["source"] = BakeGoldenRules.InputHash(File.ReadAllBytes(source)), ["recipe"] = BakeGoldenRules.InputHash(File.ReadAllBytes(recipe)) };
        string second = ((string)Newtonsoft.Json.Linq.JObject.Parse(File.ReadAllText(recipe))["srcFile2"] ?? "").Trim();
        if (second.Length > 0 && File.Exists(second)) inputs["source2"] = BakeGoldenRules.InputHash(File.ReadAllBytes(second));
        return inputs;
    }

    /// <summary>The names of the images the FBX reader COMPOSES for an .fbx source (a metallic-roughness texture packed from
    /// two files): Blender encodes those itself, another PNG encoder than the C#'s, so they are judged by their pixels - as the
    /// vehicle drill judges them (PIXELS rows). Empty for any other source.</summary>
    internal static HashSet<string> ComposedImageNames(string source)
    {
        var names = new HashSet<string>(StringComparer.Ordinal);
        if (!HafModelLoader.IsFbx(source)) return names;
        var m = HafModelLoader.ReadForVehicle(source, out _, out var composed);
        if (m != null && composed != null) foreach (int i in composed) if (i >= 0 && i < m.Images.Count) names.Add(m.Images[i].Name);
        return names;
    }

    /// <summary>The SHA-256 of every image of the recipe's sources (the model and its second model): an output image with none
    /// of these bytes was ENCODED by the exporter itself. Null when a source does not read.</summary>
    internal static HashSet<string> SourceImageHashes(string recipe, string source)
    {
        var shas = new HashSet<string>(StringComparer.Ordinal);
        var paths = new List<string> { source };
        string second = ((string)Newtonsoft.Json.Linq.JObject.Parse(File.ReadAllText(recipe))["srcFile2"] ?? "").Trim();
        if (second.Length > 0) paths.Add(second);
        foreach (string path in paths)
        {
            if (!File.Exists(path)) return null;
            HafModel m; try { m = HafModelLoader.ReadForVehicle(path, out _, out _); } catch (Exception) { return null; }
            if (m == null) return null;
            foreach (var im in m.Images) if (im.Bytes != null) shas.Add(Sha256(im.Bytes));
        }
        return shas;
    }

    internal static string Sha256(byte[] b) { using (var h = System.Security.Cryptography.SHA256.Create()) return BitConverter.ToString(h.ComputeHash(b)); }

    /// <summary>Whether image `i` is the source of a material's metallic-roughness texture.</summary>
    static bool MetallicRoughnessImage(HafModel m, int i) =>
        m.Materials.Any(mat => mat.MetallicRoughnessTexture >= 0 && mat.MetallicRoughnessTexture < m.Textures.Count && m.Textures[mat.MetallicRoughnessTexture].Source == i);

    // JPEG's implicit alpha is 1. Verify the decoded RGBA exactly, then retain strict JSON/non-image
    // buffer comparison. A MIME change never creates a blanket exemption for textures, meshes or animations.
    // A PNG on both sides is pixel-verified only when it was COMPOSED: by the source's FBX reader (`composedNames`, Bredley_Low's
    // metallic-roughness pair, 2026-12-09), or by the exporter for a metallic-roughness slot - the image on both sides, its
    // bytes none of the sources' own (`sourceImageShas`: a specular-glossiness texture's roughness, 2026-12-11; Blender's PNG
    // encoder is not the C#'s). Any other PNG must keep its bytes. `left` is Blender's output, `right` the C#'s.
    internal static string ImageEncodingDifference(HafModel left, HafModel right, byte[] a, byte[] b, ISet<string> composedNames = null, ISet<string> sourceImageShas = null)
    {
        if (left.Images.Count != right.Images.Count) return "image counts differ";
        var verified = new HashSet<int>(); var pngToPng = new HashSet<int>();
        for (int i = 0; i < left.Images.Count; i++)
        {
            var x = left.Images[i]; var y = right.Images[i];
            if (x.Bytes == null || y.Bytes == null) return "image bytes unavailable";
            if (x.Bytes.SequenceEqual(y.Bytes)) continue;
            bool composedPng = composedNames != null && x.Name == y.Name && composedNames.Contains(x.Name) && x.MimeType == "image/png" && y.MimeType == "image/png";
            if (!composedPng && sourceImageShas != null && x.Name == y.Name && x.MimeType == "image/png" && y.MimeType == "image/png" &&
                MetallicRoughnessImage(left, i) && MetallicRoughnessImage(right, i) && !sourceImageShas.Contains(Sha256(x.Bytes)) && !sourceImageShas.Contains(Sha256(y.Bytes)))
                composedPng = true;
            if (!composedPng && (x.MimeType != "image/png" || y.MimeType != "image/jpeg")) return "image " + i + " is not a PNG to source JPEG change";
            bool pngX = x.Bytes.Length >= 8 && x.Bytes[0] == 0x89 && x.Bytes[1] == 0x50 && x.Bytes[2] == 0x4e && x.Bytes[3] == 0x47;
            bool pngY = y.Bytes.Length >= 8 && y.Bytes[0] == 0x89 && y.Bytes[1] == 0x50 && y.Bytes[2] == 0x4e && y.Bytes[3] == 0x47;
            bool jpegY = y.Bytes.Length >= 3 && y.Bytes[0] == 0xff && y.Bytes[1] == 0xd8 && y.Bytes[2] == 0xff;
            if (!pngX || (composedPng ? !pngY : !jpegY))
                return "image " + i + " MIME type does not match its encoded format";
            var tx = new Texture2D(2, 2, TextureFormat.RGBA32, false);
            var ty = new Texture2D(2, 2, TextureFormat.RGBA32, false);
            try
            {
                if (!ImageConversion.LoadImage(tx, x.Bytes) || !ImageConversion.LoadImage(ty, y.Bytes)) return "image " + i + " cannot be decoded";
                if (tx.width != ty.width || tx.height != ty.height || !tx.GetPixels32().SequenceEqual(ty.GetPixels32()))
                    return "image " + i + " decoded RGBA pixels differ";
                verified.Add(i); if (composedPng) pngToPng.Add(i);
            }
            finally { UnityEngine.Object.DestroyImmediate(tx); UnityEngine.Object.DestroyImmediate(ty); }
        }
        return GlbDisconnectedParts.ImageEncodingDifference(a, b, verified, pngToPng);
    }

    internal static List<string> CompareOutputs(string pathA, string logA, string pathB, string logB, out string[] snapshot, ISet<string> composedNames = null, ISet<string> sourceImageShas = null)
        => VehicleGenerateAcceptanceRules.CompareOutputs(pathA, logA, pathB, logB, out snapshot,
                                                         (left, right, a, b) => ImageEncodingDifference(left, right, a, b, composedNames, sourceImageShas));
}
