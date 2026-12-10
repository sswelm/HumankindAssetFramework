using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using Xunit;

// editor/VehicleGenerateAcceptanceRules.cs: the Generate acceptance's comparison of a C# and a Blender output, which ran only
// inside Unity until review 7 (2026-12-10) disabled #354's check that both outputs leave the reader alike and every gate
// stayed green. The image decode is Unity's and is passed in; here it records that it was asked.
public class VehicleGenerateAcceptanceRulesTests : IDisposable
{
    readonly string dir = Path.Combine(Path.GetTempPath(), "haf-accept-" + Guid.NewGuid().ToString("N"));
    public VehicleGenerateAcceptanceRulesTests() { Directory.CreateDirectory(dir); }
    public void Dispose() { try { Directory.Delete(dir, true); } catch { } }

    static byte[] Triangle(float x, int joints = 1)
    {
        var m = new HafModel();
        var p = new HafPrimitive { VertexCount = 3, Positions = new float[] { x, 0, 0, 1, 0, 0, 0, 1, 0 }, Indices = new[] { 0, 1, 2 } };
        var mesh = new HafMesh { Name = "hull" }; mesh.Primitives.Add(p); m.Meshes.Add(mesh);
        m.Nodes.Add(new HafNode { Name = "Hull", Parent = -1, Mesh = 0, Skin = joints > 0 ? 0 : -1 });
        var sc = new HafScene(); sc.Nodes.Add(0); m.Scenes.Add(sc); m.Scene = 0;
        if (joints > 0)
        {
            p.Joints = new ushort[12]; p.Weights = new float[] { 1, 0, 0, 0, 1, 0, 0, 0, 1, 0, 0, 0 };
            for (int i = 0; i < joints; i++) { m.Nodes.Add(new HafNode { Name = "Bone" + i }); sc.Nodes.Add(i + 1); }
            m.Skins.Add(new HafSkin { Joints = Enumerable.Range(1, joints).ToArray() });
        }
        return GlbWriter.Write(m);
    }

    // the same GLB with `required` in extensionsUsed and extensionsRequired (the JSON chunk rewritten, the BIN as it was)
    static byte[] Requiring(byte[] glb, string required, Action<Newtonsoft.Json.Linq.JObject> alsoChange = null)
    {
        int n = BitConverter.ToInt32(glb, 12);
        var json = Newtonsoft.Json.Linq.JObject.Parse(Encoding.UTF8.GetString(glb, 20, n));
        json["extensionsUsed"] = new Newtonsoft.Json.Linq.JArray(required);
        json["extensionsRequired"] = new Newtonsoft.Json.Linq.JArray(required);
        alsoChange?.Invoke(json);
        var text = new List<byte>(Encoding.UTF8.GetBytes(json.ToString(Newtonsoft.Json.Formatting.None)));
        while (text.Count % 4 != 0) text.Add((byte)' ');
        var o = new List<byte>();
        o.AddRange(BitConverter.GetBytes(0x46546C67)); o.AddRange(BitConverter.GetBytes(2)); o.AddRange(BitConverter.GetBytes(12 + 8 + text.Count + (glb.Length - 20 - n)));
        o.AddRange(BitConverter.GetBytes(text.Count)); o.AddRange(BitConverter.GetBytes(0x4E4F534A)); o.AddRange(text);
        o.AddRange(glb.Skip(20 + n));
        return o.ToArray();
    }

    List<string> Compare(byte[] a, byte[] b, List<string> asked)
        => Compare(a, b, out _, asked);

    List<string> Compare(byte[] a, byte[] b, out string[] snapshot, List<string> asked = null,
                         string logA = "", string logB = "", string gunA = null, string gunB = null, string imageDifference = "IMAGES")
    {
        string pa = Path.Combine(dir, Guid.NewGuid().ToString("N") + ".glb"), pb = Path.Combine(dir, Guid.NewGuid().ToString("N") + ".glb");
        File.WriteAllBytes(pa, a); File.WriteAllBytes(pb, b);
        if (gunA != null) File.WriteAllText(pa + ".gun.txt", gunA);
        if (gunB != null) File.WriteAllText(pb + ".gun.txt", gunB);
        return VehicleGenerateAcceptanceRules.CompareOutputs(pa, logA, pb, logB, out snapshot,
            (l, r, x, y) => { asked?.Add("images"); Assert.Equal(a, x); Assert.Equal(b, y); return imageDifference; });
    }

    const string Transform = "KHR_texture_transform", Draco = "KHR_draco_mesh_compression";

    [Fact]
    public void An_output_that_requires_an_extension_the_other_does_not_fails_in_either_order()
    {
        byte[] plain = Triangle(0), left = Requiring(plain, Transform);
        foreach (var (a, b) in new[] { (plain, left), (left, plain) })
        {
            var asked = new List<string>();
            var problems = Compare(a, b, asked);
            Assert.Contains(problems, p => p.StartsWith("one output requires an extension the other does not: ", StringComparison.Ordinal) && p.Contains(Transform));
            Assert.DoesNotContain(problems, p => p.StartsWith("output GLB differs", StringComparison.Ordinal));
            Assert.Empty(asked);   // nothing to compare by pixels: the reader leaves one of them
        }
    }

    [Fact]
    public void Outputs_that_require_different_extensions_fail()
    {
        var problems = Compare(Requiring(Triangle(0), Transform), Requiring(Triangle(0), Draco), new List<string>());
        Assert.Contains(problems, p => p.StartsWith("the outputs require different extensions: ", StringComparison.Ordinal) && p.Contains(Transform) && p.Contains(Draco));
    }

    [Fact]
    public void Two_left_outputs_are_compared_by_their_bytes()
    {
        var asked = new List<string>();
        var same = Compare(Requiring(Triangle(0), Transform), Requiring(Triangle(0), Transform), asked);
        Assert.Empty(same);
        var differ = Compare(Requiring(Triangle(0), Transform), Requiring(Triangle(0.5f), Transform), asked);
        Assert.Contains(differ, p => p.StartsWith("output GLB differs: the reader leaves both files", StringComparison.Ordinal));
        Assert.Empty(asked);
    }

    [Fact]
    public void Two_read_outputs_that_differ_go_to_the_image_check_and_equal_ones_do_not()
    {
        var asked = new List<string>();
        Assert.Empty(Compare(Triangle(0), Triangle(0), asked));
        Assert.Empty(asked);
        Assert.Contains("output GLB differs: IMAGES", Compare(Triangle(0), Triangle(0.5f), asked));
        Assert.Equal(new[] { "images" }, asked);
        asked.Clear();
        Assert.Empty(Compare(Triangle(0), Triangle(0.5f), out _, asked, imageDifference: null));
        Assert.Equal(new[] { "images" }, asked); // the comparison callback's success reaches the acceptance verdict
    }

    // a left output is still read for its structure, its extensionsRequired set aside (review of #354): two equal files whose
    // accessor runs past its buffer view must not pass on their equal bytes (review of the seams PR: no test fed one)
    [Fact]
    public void Two_equal_left_outputs_that_are_damaged_inside_still_fail()
    {
        var broken = Requiring(Triangle(0), Transform, j => j["accessors"][0]["count"] = 1000);
        Assert.ThrowsAny<Exception>(() => Compare(broken, broken, new List<string>()));
    }

    [Fact]
    public void An_output_without_a_bound_rig_fails()
        => Assert.Equal(new[] { "the written GLB lacks a bound rig or exceeds 256 joints" }, Compare(Triangle(0, 0), Triangle(0, 0), new List<string>()));

    [Theory]
    [InlineData(1)]
    [InlineData(256)]
    [InlineData(257)]
    public void A_bound_rig_passes_up_to_the_joint_cap_and_its_snapshot_describes_the_written_file(int joints)
    {
        byte[] glb = Triangle(0, joints);
        string log = $"VEHICLE armature: {joints} bones total (Amplitude cap 256)\nVEHICLE timing: export 1s\nVEHICLE RIG DONE: rig -> C:/out.glb";
        var problems = Compare(glb, glb, out var snapshot, logA: log, logB: log);
        Assert.Equal(joints > 256 ? new[] { "the written GLB lacks a bound rig or exceeds 256 joints" } : new string[0], problems);
        Assert.Equal(new[] { $"VEHICLE armature: {joints} bones total (Amplitude cap 256)", "VEHICLE RIG DONE: rig",
                            $"GLB skins=1 joints={joints} meshes=1 meshNodes=1 rigged=1" }, snapshot);
    }

    [Fact]
    public void Matching_outputs_still_fail_when_their_logs_disagree_or_the_announced_rig_is_wrong()
    {
        byte[] glb = Triangle(0);
        const string log = "VEHICLE armature: 1 bones total (Amplitude cap 256)";
        Assert.Equal(new[] { "VEHICLE summary lines differ" }, Compare(glb, glb, out _, logA: log, logB: log + "\nVEHICLE export totals: changed"));
        Assert.Equal(new[] { "announced bone total differs from the written skin" }, Compare(glb, glb, out _, logA: log.Replace("1 bones", "2 bones"), logB: log.Replace("1 bones", "2 bones")));
    }

    [Theory]
    [InlineData(null, null, false)]
    [InlineData("span", "span", false)]
    [InlineData("span", null, true)]
    [InlineData(null, "span", true)]
    [InlineData("span", "changed", true)]
    public void Gun_sidecars_must_agree_in_both_presence_and_content(string a, string b, bool different)
    {
        byte[] glb = Triangle(0);
        Assert.Equal(different ? new[] { "gun span sidecars differ" } : new string[0], Compare(glb, glb, out _, gunA: a, gunB: b));
    }
}
