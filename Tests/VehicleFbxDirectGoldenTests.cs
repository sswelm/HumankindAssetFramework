using System;
using System.IO;
using System.Linq;
using Xunit;

// The Vehicle Lab's direct FBX import (#355) end to end in the unit suite: HafModelLoader -> BlenderVehicleRigInProcess.Run
// on a static .fbx, against Blender's own vehicle_rig.py output for the same file (Tests/Fixtures/fbx_vehicle/README.md).
// Review 7 (2026-12-10) planted two defects that every gate passed: the loader no longer handing the scene to the vehicle
// route (`m.FbxSource = scene` removed: the glTF round trip again, the Bradley's 53,007 triangles against 35,039) and
// SetWorld's XYZ Euler branch removed (every world through the quaternion path). Both change this output.
public class VehicleFbxDirectGoldenTests
{
    static string Fixture(string name) => Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "Fixtures", "fbx_vehicle", name);

    [Fact]
    public void A_static_fbx_reaches_the_vehicle_route_as_its_direct_import()
    {
        var model = HafModelLoader.ReadForVehicle(Fixture("two_parts.fbx"), out string leave);
        Assert.Null(leave);
        Assert.IsType<FbxImport.Scene>(model.FbxSource);
    }

    [Fact]
    public void Generate_on_a_static_fbx_writes_Blenders_output_byte_for_byte()
    {
        string output = Path.Combine(Path.GetTempPath(), "haf-fbxgolden-" + Guid.NewGuid().ToString("N") + ".glb");
        try
        {
            var argv = Enumerable.Repeat("", 76).ToArray();
            argv[0] = "rig"; argv[1] = Fixture("two_parts.fbx"); argv[2] = output; argv[6] = "AUTO"; argv[7] = "15"; argv[8] = "-360";
            var run = BlenderVehicleRigInProcess.Run(argv);
            Assert.True(run.Written, run.UseBlender ?? run.Error ?? run.ScriptError);
            byte[] got = File.ReadAllBytes(output), want = File.ReadAllBytes(Fixture("two_parts_Spin.blender.glb"));
            int common = Math.Min(got.Length, want.Length), first = common;
            for (int i = 0; i < common; i++) if (got[i] != want[i]) { first = i; break; }
            Assert.True(got.SequenceEqual(want), $"the C# output differs from Blender's: {got.Length} bytes against {want.Length}, first difference at byte {first}. "
                + "If vehicle_rig.py changed on purpose, make the golden again with Blender (Tests/Fixtures/fbx_vehicle/README.md) before judging the C#");
        }
        finally { try { File.Delete(output); } catch { } }
    }
}
