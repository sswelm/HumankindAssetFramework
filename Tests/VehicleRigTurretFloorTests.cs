using System.Collections.Generic;
using System.Linq;
using Xunit;

/// <summary>The turret floor's ear clipping (2026-12-03, BlenderVehicleRig.TurretFloorEars, the port of vehicle_rig.py's
/// _turret_floor_ears): an outline cut through a turret's wall as triangles. The shapes have whole-number corners, so every
/// product and sum is exact and the answer is one list; Tests/test_vehicle_rig_math.py holds the script's function to the
/// SAME lists, which is what keeps the two implementations on one triangulation outside the Blender drill. The floor itself -
/// which shells get one, at which height, with which corner data - is held to Blender by the vehicle_rig drill
/// (fx_turret_floor: blender_two_sided_check.py states the contract, the stage comparison the bytes).</summary>
public class VehicleRigTurretFloorTests
{
    static List<(int a, int b, int c)> Ears(params double[] xy)
        => BlenderVehicleRig.TurretFloorEars(Enumerable.Range(0, xy.Length / 2).Select(i => xy[2 * i]).ToList(), Enumerable.Range(0, xy.Length / 2).Select(i => xy[2 * i + 1]).ToList());

    static string Text(List<(int a, int b, int c)> t) => t == null ? "none" : string.Join(" ", t.Select(x => x.a + "," + x.b + "," + x.c));

    [Theory]
    // a square; a single triangle
    [InlineData("0,0 1,0 1,1 0,1", "3,0,1 1,2,3")]
    [InlineData("0,0 2,0 0,2", "0,1,2")]
    // a horseshoe and a comb: outlines no fan from the middle fills
    [InlineData("0,0 3,0 3,3 2,3 2,1 1,1 1,3 0,3", "1,2,3 1,3,4 0,1,4 0,4,5 7,0,5 5,6,7")]
    [InlineData("0,0 8,0 8,4 7,4 7,1 5,1 5,4 4,4 4,1 2,1 2,4 0,4", "1,2,3 1,3,4 0,1,4 0,4,5 5,6,7 5,7,8 0,5,8 0,8,9 11,0,9 9,10,11")]
    // a point on the straight line between its neighbours is never an ear's tip
    [InlineData("0,0 1,0 2,0 2,2 0,2", "4,0,1 4,1,2 2,3,4")]
    // A doubled-back spike, a positive-area crossing ear clipping used to accept, and a bow tie
    [InlineData("0,0 4,0 4,4 2,4 2,6 2,4 0,4", "none")]
    [InlineData("0,0 3,0 4,2 0,4 2,1 3,4", "none")]
    [InlineData("0,0 1,1 1,0 0,1", "none")]
    // A clockwise outline and three points on a line
    [InlineData("0,0 0,1 1,1 1,0", "none")]
    [InlineData("0,0 1,0 2,0", "none")]
    public void An_outline_is_cut_into_the_scripts_triangles(string outline, string expected)
    {
        var xy = outline.Split(' ').SelectMany(p => p.Split(',')).Select(double.Parse).ToArray();
        Assert.Equal(expected, Text(Ears(xy)));
    }

    [Fact]
    public void The_triangles_cover_the_outline_once_and_all_turn_left()
    {
        // the comb: its area by the shoelace sum, and the triangles' the same
        var xy = new double[] { 0, 0, 8, 0, 8, 4, 7, 4, 7, 1, 5, 1, 5, 4, 4, 4, 4, 1, 2, 1, 2, 4, 0, 4 };
        int n = xy.Length / 2; double a2 = 0;
        for (int i = 0; i < n; i++) { int j = (i + 1) % n; a2 += xy[2 * i] * xy[2 * j + 1] - xy[2 * j] * xy[2 * i + 1]; }
        var tris = Ears(xy); double sum = 0;
        foreach (var (a, b, c) in tris)
        {
            double cr = (xy[2 * b] - xy[2 * a]) * (xy[2 * c + 1] - xy[2 * a + 1]) - (xy[2 * c] - xy[2 * a]) * (xy[2 * b + 1] - xy[2 * a + 1]);
            Assert.True(cr > 0, "a triangle turns right or has no area");
            sum += cr;
        }
        Assert.Equal(a2, sum); Assert.Equal(n - 2, tris.Count);
        Assert.Equal(2 * (32.0 - 6.0 - 6.0), a2);   // 8 x 4, less two notches of 2 x 3 (x 2..4 and x 5..7, from y 1 up)
    }
}
