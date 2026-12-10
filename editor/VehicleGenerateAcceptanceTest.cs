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
                    bool a = VehicleLabWindow.GenerateHeadless(recipe, runRelative + "/blender", "blender", out string logA, out string statusA, out string pathA, out string routeA, out _);
                    bool b = VehicleLabWindow.GenerateHeadless(recipe, runRelative + "/csharp", "csharp", out string logB, out string statusB, out string pathB, out string routeB, out string fallback);
                    if (!a || !b) { result.fail++; retain = true; lines.Add("FAIL " + name + ": Generate failed: " + (!a ? statusA : statusB)); continue; }
                    var problems = CompareOutputs(pathA, logA, pathB, logB, out var snapshot, ComposedImageNames(source));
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

    // JPEG's implicit alpha is 1. Verify the decoded RGBA exactly, then retain strict JSON/non-image
    // buffer comparison. A MIME change never creates a blanket exemption for textures, meshes or animations.
    // A PNG on both sides is pixel-verified only when the source's FBX reader composed it (`composedNames`, Bredley_Low's
    // metallic-roughness pair, 2026-12-09); any other PNG must keep its bytes.
    internal static string ImageEncodingDifference(HafModel left, HafModel right, byte[] a, byte[] b, ISet<string> composedNames = null)
    {
        if (left.Images.Count != right.Images.Count) return "image counts differ";
        var verified = new HashSet<int>(); var pngToPng = new HashSet<int>();
        for (int i = 0; i < left.Images.Count; i++)
        {
            var x = left.Images[i]; var y = right.Images[i];
            if (x.Bytes == null || y.Bytes == null) return "image bytes unavailable";
            if (x.Bytes.SequenceEqual(y.Bytes)) continue;
            bool composedPng = composedNames != null && x.Name == y.Name && composedNames.Contains(x.Name) && x.MimeType == "image/png" && y.MimeType == "image/png";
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

    /// <summary>GlbReader.Read of a GLB whose extensionsRequired is set aside (the JSON chunk rewritten without it, the BIN
    /// chunk as it was): the reader's structural checks on a file it would refuse by name. Throws as Read throws.</summary>
    static HafModel ReadSettingRequiredAside(byte[] glb)
    {
        if (glb.Length < 20 || BitConverter.ToUInt32(glb, 0) != 0x46546C67) throw new System.IO.InvalidDataException("not a GLB");
        int jsonLength = BitConverter.ToInt32(glb, 12);
        if (jsonLength < 0 || 20 + jsonLength > glb.Length || BitConverter.ToUInt32(glb, 16) != 0x4E4F534A) throw new System.IO.InvalidDataException("a GLB without a JSON chunk first");
        var json = Newtonsoft.Json.Linq.JObject.Parse(System.Text.Encoding.UTF8.GetString(glb, 20, jsonLength));
        json.Remove("extensionsRequired");
        var text = new List<byte>(System.Text.Encoding.UTF8.GetBytes(json.ToString(Newtonsoft.Json.Formatting.None)));
        while (text.Count % 4 != 0) text.Add((byte)' ');
        var output = new List<byte>(glb.Length);
        output.AddRange(BitConverter.GetBytes(0x46546C67)); output.AddRange(BitConverter.GetBytes(2)); output.AddRange(BitConverter.GetBytes(12 + 8 + text.Count + (glb.Length - 20 - jsonLength)));
        output.AddRange(BitConverter.GetBytes(text.Count)); output.AddRange(BitConverter.GetBytes(0x4E4F534A)); output.AddRange(text);
        output.AddRange(glb.Skip(20 + jsonLength));
        return GlbReader.Read(output.ToArray());
    }

    internal static List<string> CompareOutputs(string pathA, string logA, string pathB, string logB, out string[] snapshot, ISet<string> composedNames = null)
    {
        var problems = new List<string>();
        var a = File.ReadAllBytes(pathA); var b = File.ReadAllBytes(pathB);
        // validate both written files. One that requires an extension the reader does not implement is LEFT by name, as the
        // Factory's prep leaves it to Blender: the Lab's Blender route writes such files (an .fbx's texture placement becomes
        // KHR_texture_transform - BARBAROS_FBX's two outputs threw here and failed the row, Bake Tests 2026-12-09). It is still
        // read for its structure (accessors, buffers, images) with its extensionsRequired set aside, and compared by its bytes:
        // the extension's meaning is what the reader cannot model, not the file around it (review of #354)
        string leftA = GlbReader.RequiredExtensionRefusal(pathA), leftB = GlbReader.RequiredExtensionRefusal(pathB);
        var modelA = leftA == null ? GlbReader.Read(pathA) : null; var modelB = leftB == null ? GlbReader.Read(pathB) : null;
        if (leftA != null) ReadSettingRequiredAside(a); if (leftB != null) ReadSettingRequiredAside(b);
        if (leftA != leftB) problems.Add(leftA != null && leftB != null ? "the outputs require different extensions: " + leftA + " | " + leftB : "one output requires an extension the other does not: " + (leftA ?? leftB));
        else if (!a.SequenceEqual(b))
        {
            string imageDifference = modelA == null ? "the reader leaves both files, so their images cannot be compared by pixels (" + leftA + ")"
                : ImageEncodingDifference(modelA, modelB, a, b, composedNames);
            if (imageDifference != null) problems.Add("output GLB differs: " + imageDifference);
        }
        GlbDisconnectedParts.RigSummary(a, out int skins, out int joints, out int meshes, out int meshNodes, out int rigged);
        if (rigged == 0 || joints > 256) problems.Add("the written GLB lacks a bound rig or exceeds 256 joints");
        var linesA = BakeGoldenRules.LabSnapshotLines(logA); var linesB = BakeGoldenRules.LabSnapshotLines(logB);
        if (!linesA.SequenceEqual(linesB)) problems.Add("VEHICLE summary lines differ");
        int announced = BakeGoldenRules.ArmatureBones(linesA);
        if (announced >= 0 && announced != joints) problems.Add("announced bone total differs from the written skin");
        string sideA = pathA + ".gun.txt", sideB = pathB + ".gun.txt";
        if (File.Exists(sideA) != File.Exists(sideB) || (File.Exists(sideA) && !File.ReadAllBytes(sideA).SequenceEqual(File.ReadAllBytes(sideB)))) problems.Add("gun span sidecars differ");
        snapshot = linesA.Concat(new[] { $"GLB skins={skins} joints={joints} meshes={meshes} meshNodes={meshNodes} rigged={rigged}" }).ToArray();
        return problems;
    }
}
