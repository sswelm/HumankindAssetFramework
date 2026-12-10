// The Vehicle Lab Generate acceptance's comparison of two written outputs (VehicleGenerateAcceptanceTest, the Bake Tests
// row), outside Unity so the unit suite runs it: review 7 (2026-12-10) disabled #354's "one side requires an extension
// the other does not" check in VehicleGenerateAcceptanceTest.cs, a file no test compiles, and every gate stayed green.
// The images' pixel check needs Unity's decoders and stays there: the caller passes it as `pixelDifference`.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

public static class VehicleGenerateAcceptanceRules
{
    /// <summary>GlbReader.Read of a GLB whose extensionsRequired is set aside (the JSON chunk rewritten without it, the BIN
    /// chunk as it was): the reader's structural checks on a file it would refuse by name. Throws as Read throws.</summary>
    public static HafModel ReadSettingRequiredAside(byte[] glb)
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

    public static List<string> CompareOutputs(string pathA, string logA, string pathB, string logB, out string[] snapshot,
                                              Func<HafModel, HafModel, byte[], byte[], string> pixelDifference)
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
                : pixelDifference(modelA, modelB, a, b);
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
