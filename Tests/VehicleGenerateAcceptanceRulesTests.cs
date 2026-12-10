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

    static byte[] Triangle(float x)
    {
        var m = new HafModel();
        var p = new HafPrimitive { VertexCount = 3, Positions = new float[] { x, 0, 0, 1, 0, 0, 0, 1, 0 }, Indices = new[] { 0, 1, 2 } };
        var mesh = new HafMesh { Name = "hull" }; mesh.Primitives.Add(p); m.Meshes.Add(mesh);
        m.Nodes.Add(new HafNode { Name = "Hull", Parent = -1, Mesh = 0 });
        var sc = new HafScene(); sc.Nodes.Add(0); m.Scenes.Add(sc); m.Scene = 0;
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
    {
        string pa = Path.Combine(dir, Guid.NewGuid().ToString("N") + ".glb"), pb = Path.Combine(dir, Guid.NewGuid().ToString("N") + ".glb");
        File.WriteAllBytes(pa, a); File.WriteAllBytes(pb, b);
        return VehicleGenerateAcceptanceRules.CompareOutputs(pa, "", pb, "", out _, (l, r, x, y) => { asked.Add("images"); return "IMAGES"; });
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
        Assert.DoesNotContain(same, p => p.Contains("extension") || p.StartsWith("output GLB differs", StringComparison.Ordinal));
        var differ = Compare(Requiring(Triangle(0), Transform), Requiring(Triangle(0.5f), Transform), asked);
        Assert.Contains(differ, p => p.StartsWith("output GLB differs: the reader leaves both files", StringComparison.Ordinal));
        Assert.Empty(asked);
    }

    [Fact]
    public void Two_read_outputs_that_differ_go_to_the_image_check_and_equal_ones_do_not()
    {
        var asked = new List<string>();
        Assert.DoesNotContain(Compare(Triangle(0), Triangle(0), asked), p => p.StartsWith("output GLB differs", StringComparison.Ordinal));
        Assert.Empty(asked);
        Assert.Contains("output GLB differs: IMAGES", Compare(Triangle(0), Triangle(0.5f), asked));
        Assert.Equal(new[] { "images" }, asked);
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
        => Assert.Contains("the written GLB lacks a bound rig or exceeds 256 joints", Compare(Triangle(0), Triangle(0), new List<string>()));
}
