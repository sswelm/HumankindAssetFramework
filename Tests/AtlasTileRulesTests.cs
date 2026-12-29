using System;
using Xunit;

public class AtlasTileRulesTests
{
    const int MinRepeatPx = 48;

    [Fact]
    public void A_tiled_axis_keeps_its_picture_while_every_started_tile_has_the_pixels()
    {
        Assert.True(AtlasTileRules.Window(true, 1.849, 2048, MinRepeatPx));    // the half-track's Tracks picture
        Assert.True(AtlasTileRules.Window(true, 13.2, 769, MinRepeatPx));      // 14 started tiles, 16 fit
        Assert.True(AtlasTileRules.Window(true, 15.2, 769, MinRepeatPx));      // 16 started tiles, 16 fit
        Assert.False(AtlasTileRules.Window(true, 16.1, 769, MinRepeatPx));     // 17 started tiles
        Assert.False(AtlasTileRules.Window(true, 104.7, 769, MinRepeatPx));    // deck grain: capped repeats, as before
        Assert.False(AtlasTileRules.Window(true, 1036.0, 8, MinRepeatPx));     // a swatch never holds two tiles
        Assert.False(AtlasTileRules.Window(false, 1.849, 4096, MinRepeatPx));  // not tiled: the fold stays
        Assert.False(AtlasTileRules.Window(true, double.NaN, 4096, MinRepeatPx));
        Assert.False(AtlasTileRules.Window(true, double.PositiveInfinity, 4096, MinRepeatPx));
        Assert.False(AtlasTileRules.Window(true, 0, 4096, MinRepeatPx));
    }

    [Fact]
    public void Without_a_window_the_cell_holds_whole_repeats_from_the_pictures_origin()
    {
        foreach (int repeats in new[] { 1, 2, 5, 16 })
            for (int y = 0; y < 769; y++)
                Assert.Equal((int)((long)y * repeats % 769), AtlasTileRules.SourcePixel(y, 769, false, -0.303, 1.849, repeats));
        Assert.Equal(7, AtlasTileRules.SourcePixel(7, 64, false, 0, 0, 0));   // no repeat count: the picture as it is
        Assert.Equal(0, AtlasTileRules.SourcePixel(7, 0, true, 0, 1, 1));
    }

    // The linear map of UniversalBaker.TileSpan.Cell: where a coordinate lands in its cell, as a pixel.
    static int CellPixel(double v, double start, double span, int pixels) =>
        Math.Min(pixels - 1, (int)((v - start) / span * pixels));

    static int Wrapped(double v, int pixels) => Math.Min(pixels - 1, (int)((v - Math.Floor(v)) * pixels));

    static int Apart(int a, int b, int pixels) { int d = Math.Abs(a - b) % pixels; return Math.Min(d, pixels - d); }

    [Theory]
    [InlineData(-0.546, 1.849, 2048)]   // the half-track: a band V -0.546 .. 1.303 and wheels V 0 .. 1 on one picture
    [InlineData(0.0, 2.0, 1024)]
    [InlineData(2.008, 2.999, 512)]
    [InlineData(-11.25, 3.5, 769)]
    [InlineData(0.4, 1.51, 96)]
    public void With_a_window_every_coordinate_of_the_run_reads_the_texel_it_was_painted_on(double start, double span, int pixels)
    {
        // one cell pixel covers `span` picture pixels and shows the one under its centre
        int tolerance = (int)Math.Ceiling(span / 2) + 1;
        for (int k = 0; k <= 2000; k++)
        {
            double v = start + span * k / 2000.0;
            int shown = AtlasTileRules.SourcePixel(CellPixel(v, start, span, pixels), pixels, true, start, span, 99);
            Assert.InRange(shown, 0, pixels - 1);
            Assert.True(Apart(shown, Wrapped(v, pixels), pixels) <= tolerance, $"v {v}: the cell shows picture pixel {shown}, painted at {Wrapped(v, pixels)}");
        }
    }

    [Fact]
    public void Whole_repeats_put_the_half_tracks_wheels_a_third_of_the_picture_off()
    {
        // what the bake did before: round(1.849) = 2 repeats from the picture's origin under the same linear map
        const double start = -0.546, span = 1.849; const int pixels = 2048;
        int shown = AtlasTileRules.SourcePixel(CellPixel(0.5, start, span, pixels), pixels, false, start, span, 2);
        Assert.InRange(Apart(shown, Wrapped(0.5, pixels), pixels), 700, 800);   // 0.37 of the picture
        int kept = AtlasTileRules.SourcePixel(CellPixel(0.5, start, span, pixels), pixels, true, start, span, 2);
        Assert.InRange(Apart(kept, Wrapped(0.5, pixels), pixels), 0, 2);
    }

    [Fact]
    public void A_window_is_shared_only_by_the_same_run_to_the_bit()
    {
        Assert.Null(AtlasTileRules.WindowKey(false, 1f, 2f, false, 3f, 4f));
        string key = AtlasTileRules.WindowKey(false, 0f, 1f, true, -0.303f, 1.849f);
        Assert.NotNull(key);
        Assert.Equal(key, AtlasTileRules.WindowKey(false, 9f, 9f, true, -0.303f, 1.849f));   // an axis without a window has no say
        Assert.NotEqual(key, AtlasTileRules.WindowKey(false, 0f, 1f, true, -0.3030001f, 1.849f));
        Assert.NotEqual(key, AtlasTileRules.WindowKey(false, 0f, 1f, true, -0.303f, 1.8490001f));
        Assert.NotEqual(key, AtlasTileRules.WindowKey(true, -0.303f, 1.849f, false, 0f, 1f));   // the other axis
        Assert.NotEqual(AtlasTileRules.WindowKey(true, 0f, 2f, false, 0f, 0f), AtlasTileRules.WindowKey(true, 0f, 2f, true, 0f, 2f));
    }

    [Fact]
    public void Materials_of_one_picture_share_a_cell_only_with_the_same_window()
    {
        var ids = new[] { "a", "a", "a", "a" };
        (int, int, int, int) shape = (64, 64, 1, 2);
        string run = AtlasTileRules.WindowKey(false, 0f, 1f, true, -0.303f, 1.849f);
        string other = AtlasTileRules.WindowKey(false, 0f, 1f, true, 0f, 1.849f);
        Assert.Equal(new[] { 0, 0, 2, 3 }, AtlasCellRules.CellOwners(new bool[4], ids, _ => shape, i => i < 2 ? run : i == 2 ? other : null));
        Assert.Equal(new[] { 0, 0, 0, 0 }, AtlasCellRules.CellOwners(new bool[4], ids, _ => shape, _ => run));
        Assert.Equal(new[] { 0, 0, 0, 0 }, AtlasCellRules.CellOwners(new bool[4], ids, _ => shape));
        Assert.Equal(AtlasCellRules.CellShareKey(false, "a", 64, 64, 1, 2), AtlasCellRules.CellShareKey(false, "a", 64, 64, 1, 2, null));
        Assert.Null(AtlasCellRules.CellShareKey(true, "a", 64, 64, 1, 2, run));
    }

    // A last guard on the three places of the baker that the rules above only serve when called (the Bake Tests' row
    // "a part reads its own place in a picture that another part repeats" is the one that bakes).
    [Fact]
    public void The_baker_fills_a_tiled_cell_by_the_rule_and_shares_it_by_its_window()
    {
        string baker = BakerSource.Main();
        Assert.Contains("ts.WindowU = AtlasTileRules.Window(ts.TiledU, ts.SpanU, a.width, TileMinRepeatPx);", baker);
        Assert.Contains("ts.WindowV = AtlasTileRules.Window(ts.TiledV, ts.SpanV, a.height, TileMinRepeatPx);", baker);
        Assert.Contains("sx[x] = AtlasTileRules.SourcePixel(x, w, ts.WindowU, ts.U0, ts.SpanU, ts.RU);", baker);
        Assert.Contains("int sy = AtlasTileRules.SourcePixel(y, h, ts.WindowV, ts.V0, ts.SpanV, ts.RV);", baker);
        Assert.Contains("dst[y * w + x] = src[sy * w + sx[x]];", baker);
        Assert.Contains("public string WindowKey => AtlasTileRules.WindowKey(WindowU, U0, SpanU, WindowV, V0, SpanV);", baker);
        Assert.Contains("(albs[i].width, albs[i].height, spans[i].RU, spans[i].RV), i => spans[i].WindowKey);", baker);
    }
}
