using System;
using System.Collections.Generic;
using Xunit;

/// <summary>vehicle_rig.py's _hull_length_axis in C# (BlenderVehicleRig.HullLengthAxis): which way the hull runs, for the wave
/// rock's roll axis and for the oars' banks (2026-12-23, the Galliot: the oars read Y as the beam whatever the hull did, and a
/// galley modelled along Y had its oarlocks scattered along the hull). The dial when it names an axis, else the longer horizontal
/// extent of the boxes (centre, size); X on a tie and with no box at all.</summary>
public class VehicleRigHullAxisTests
{
    static (float[] c, float[] size) Box(float cx, float cy, float cz, float sx, float sy, float sz) => (new[] { cx, cy, cz }, new[] { sx, sy, sz });
    // an iterator: it throws when it is ENUMERATED, not when it is passed
    static IEnumerable<(float[] c, float[] size)> NeverRead()
    {
        bool read = true;
        if (read) throw new InvalidOperationException("a forced axis measures no box");
        yield break;
    }

    [Theory]
    [InlineData("X", 0, "forced X")]
    [InlineData("Y", 1, "forced Y")]
    public void TheDialDecidesWithoutMeasuring(string forced, int axis, string why)
    {
        Assert.Equal(axis, BlenderVehicleRig.HullLengthAxis(forced, NeverRead(), out string got));
        Assert.Equal(why, got);
    }

    [Fact]
    public void AutoTakesTheLongerHorizontalExtent()
    {
        Assert.Equal(0, BlenderVehicleRig.HullLengthAxis("AUTO", new[] { Box(0.75f, 0f, 0.8f, 4f, 1.6f, 1.6f) }, out string x));
        Assert.Equal("auto (X longer: 4.00 vs 1.60)", x);
        Assert.Equal(1, BlenderVehicleRig.HullLengthAxis("AUTO", new[] { Box(0f, 0.75f, 0.8f, 1.6f, 4f, 1.6f) }, out string y));
        Assert.Equal("auto (Y longer: 4.00 vs 1.60)", y);
        // height never counts: a mast taller than the hull is long
        Assert.Equal(1, BlenderVehicleRig.HullLengthAxis("AUTO", new[] { Box(0f, 0f, 10f, 1f, 2f, 20f) }, out _));
    }

    [Fact]
    public void AutoMeasuresTheBoxesTogether()
    {
        // two small boxes 5 apart along Y: each is a cube, together they run along Y
        var boxes = new[] { Box(0f, 0f, 0f, 1f, 1f, 1f), Box(0f, 5f, 0f, 1f, 1f, 1f) };
        Assert.Equal(1, BlenderVehicleRig.HullLengthAxis("AUTO", boxes, out string why));
        Assert.Equal("auto (Y longer: 6.00 vs 1.00)", why);
    }

    [Fact]
    public void ATieAndNoBoxAreX()
    {
        Assert.Equal(0, BlenderVehicleRig.HullLengthAxis("AUTO", new[] { Box(0f, 0f, 0f, 2f, 2f, 1f) }, out string tie));
        Assert.Equal("auto (X longer: 2.00 vs 2.00)", tie);
        Assert.Equal(0, BlenderVehicleRig.HullLengthAxis("AUTO", new (float[] c, float[] size)[0], out _));
        // any text that is not X or Y measures (the script compares the upper-cased argument with "X" and "Y" only)
        Assert.Equal(1, BlenderVehicleRig.HullLengthAxis("", new[] { Box(0f, 0f, 0f, 1f, 3f, 1f) }, out _));
    }
}
