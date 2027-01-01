using System;
using Xunit;

public class AtlasTileRulesTests
{
    const int MinRepeatPx = 48;

    [Fact]
    public void A_tiled_axis_keeps_its_picture_while_a_tile_of_the_run_has_the_pixels()
    {
        Assert.True(AtlasTileRules.Window(true, 1.849, 2048, MinRepeatPx));    // the half-track's Tracks picture
        Assert.True(AtlasTileRules.Window(true, 13.2, 769, MinRepeatPx));      // 769 px hold 16 strips of 48
        Assert.True(AtlasTileRules.Window(true, 15.2, 769, MinRepeatPx));
        Assert.True(AtlasTileRules.Window(true, 16.0, 769, MinRepeatPx));      // 16 tiles on 16 strips: the last that fits
        Assert.False(AtlasTileRules.Window(true, 16.1, 769, MinRepeatPx));
        Assert.True(AtlasTileRules.Window(true, 1.849, 100, MinRepeatPx));     // 2 strips: a tile keeps 54 px
        // a short run (up to 4 tiles) may go down to 16 px a tile
        Assert.True(AtlasTileRules.Window(true, 2.1, 100, MinRepeatPx));
        Assert.True(AtlasTileRules.Window(true, 1.65, 32, MinRepeatPx));       // the stealth helicopter's 32 px pictures
        Assert.True(AtlasTileRules.Window(true, 2.0, 32, MinRepeatPx));        // 16 px a tile: the last that fits
        Assert.False(AtlasTileRules.Window(true, 2.01, 32, MinRepeatPx));
        Assert.True(AtlasTileRules.Window(true, 4.0, 128, MinRepeatPx));       // 4 tiles: the longest short run
        Assert.False(AtlasTileRules.Window(true, 4.1, 128, MinRepeatPx));      // 31 px a tile, but no short run: 2 repeats
        Assert.False(AtlasTileRules.Window(true, 2.36, 8, MinRepeatPx));       // a colour swatch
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

    // The linear map of UniversalBaker.TileSpan.Cell, restated in doubles (the baker's own is float and needs Unity):
    // where a coordinate lands in its cell, as a pixel. Only the Bake Tests' row runs the two real halves together.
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
        // one cell pixel covers `span` picture pixels and shows the one under its centre: at most half of them off
        int tolerance = (int)Math.Ceiling(span / 2);
        for (int k = 0; k <= 2000; k++)
        {
            double v = start + span * k / 2000.0;
            int shown = AtlasTileRules.SourcePixel(CellPixel(v, start, span, pixels), pixels, true, start, span, 99);
            Assert.InRange(shown, 0, pixels - 1);
            Assert.True(Apart(shown, Wrapped(v, pixels), pixels) <= tolerance, $"v {v}: the cell shows picture pixel {shown}, painted at {Wrapped(v, pixels)}");
        }
    }

    [Fact]
    public void A_cell_pixel_shows_the_picture_under_its_centre()
    {
        // runs whose arithmetic is exact in binary, so the pixel is known to the unit
        for (int y = 0; y < 64; y++)
        {
            Assert.Equal((4 * y + 2) % 64, AtlasTileRules.SourcePixel(y, 64, true, 0.0, 4.0, 1));     // four tiles: every fourth row, the one under the centre
            Assert.Equal((4 * y + 2) % 64, AtlasTileRules.SourcePixel(y, 64, true, -3.0, 4.0, 1));    // a whole-tile start changes nothing
            Assert.Equal(y, AtlasTileRules.SourcePixel(y, 64, true, 0.0, 1.0, 1));                    // one tile from the origin: the picture as it is
            Assert.Equal((y + 48) % 64, AtlasTileRules.SourcePixel(y, 64, true, -0.25, 1.0, 1));      // a quarter tile before the picture
            Assert.Equal((2 * y + 17) % 64, AtlasTileRules.SourcePixel(y, 64, true, 0.25, 2.0, 1));   // two tiles from a quarter in
        }
    }

    [Fact]
    public void Surface_maps_read_the_window_at_their_own_resolution()
    {
        // A cell pixel straddles the wrap seam of an eight-pixel surface map.
        Assert.Equal((7, 9), AtlasTileRules.SurfacePixelRange(2, 8, 8, true, -0.625, 2));
        // When the cell is larger than the source, choose the source texel under its centre.
        Assert.Equal((8, 9), AtlasTileRules.SurfacePixelRange(2, 32, 8, true, -0.15, 2));
        Assert.Equal((2, 4), AtlasTileRules.SurfacePixelRange(1, 4, 8, false, -0.625, 2));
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
        string keyU = AtlasTileRules.WindowKey(true, -0.303f, 1.849f, false, 0f, 1f);
        Assert.Equal(keyU, AtlasTileRules.WindowKey(true, -0.303f, 1.849f, false, 9f, 9f));
        Assert.NotEqual(keyU, AtlasTileRules.WindowKey(true, -0.3030001f, 1.849f, false, 0f, 1f));
        Assert.NotEqual(keyU, AtlasTileRules.WindowKey(true, -0.303f, 1.8490001f, false, 0f, 1f));
        Assert.Equal(AtlasTileRules.WindowKey(true, 0f, 2f, true, 0f, 2f), AtlasTileRules.WindowKey(true, -0f, 2f, true, -0f, 2f));   // -0 is 0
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
        Assert.Contains("ts.WindowU = preserveSourceMapping && AtlasTileRules.Window(ts.TiledU, ts.SpanU, a.width, TileMinRepeatPx);", baker);
        Assert.Contains("ts.WindowV = preserveSourceMapping && AtlasTileRules.Window(ts.TiledV, ts.SpanV, a.height, TileMinRepeatPx);", baker);
        Assert.Contains("sx[x] = AtlasTileRules.SourcePixel(x, w, ts.WindowU, ts.U0, ts.SpanU, ts.RU);", baker);
        Assert.Contains("int sy = AtlasTileRules.SourcePixel(y, h, ts.WindowV, ts.V0, ts.SpanV, ts.RV);", baker);
        Assert.Contains("dst[y * w + x] = src[sy * w + sx[x]];", baker);
        Assert.Contains("public string WindowKey => AtlasTileRules.WindowKey(WindowU, U0, SpanU, WindowV, V0, SpanV);", baker);
        Assert.Contains("(albs[i].width, albs[i].height, spans[i].RU, spans[i].RV), i => spans[i].WindowKey);", baker);
        Assert.Contains("log.Add(AtlasTileRules.TiledLine(label, ts.TiledU, ts.TiledV, ts.WindowU, ts.WindowV, ts.FoldU ? 0f : ts.U0, ts.FoldU ? 1f : ts.U1, ts.FoldV ? 0f : ts.V0, ts.FoldV ? 1f : ts.V1, ts.RU, ts.RV));", baker);
    }

    // 2026-12-31, the Iowa's railings: one wire (rows 56 to 71 of 128) read by rails stacked over 8 tiles of V.
    [Fact]
    public void A_run_of_parts_that_each_stay_in_one_tile_is_folded_and_the_wire_stays_on_its_stripe()
    {
        Assert.False(AtlasTileRules.Window(true, 7.98, 128, 48));
        bool Wire(int row) => row >= 56 && row < 72;
        int squeezed = 0;
        for (int tile = -7; tile < 1; tile++)
        {
            float lo = tile + 0.02f, hi = tile + 0.97f, mid = tile + 0.5f;
            double past = AtlasFoldRules.PastEdge(lo, hi, hi);
            Assert.Equal(0.0, past);
            Assert.True(AtlasTileRules.FoldFaces(true, false, past));
            Assert.True(Wire((int)(AtlasFoldRules.Place(mid, AtlasFoldRules.Tile(lo, hi, hi)) * 128)));
            int cell = (int)((mid + 7.0) / 7.98 * 128);                                    // what the bake did: 2 repeats under the whole run
            if (Wire(AtlasTileRules.SourcePixel(cell, 128, false, -7, 7.98, 2))) squeezed++;
        }
        Assert.InRange(squeezed, 0, 2);                                                    // of the 8 rails
    }

    [Fact]
    public void An_axis_is_folded_only_when_it_is_tiled_without_a_window_and_no_face_leaves_its_tile()
    {
        Assert.True(AtlasTileRules.FoldFaces(true, false, 0.0));
        Assert.True(AtlasTileRules.FoldFaces(true, false, AtlasTileRules.FoldEdgeSlack));
        Assert.False(AtlasTileRules.FoldFaces(true, false, 0.0501));
        Assert.False(AtlasTileRules.FoldFaces(true, true, 0.0));       // the window keeps the picture exactly
        Assert.False(AtlasTileRules.FoldFaces(false, false, 0.0));     // untiled: folded already
        Assert.False(AtlasTileRules.FoldFaces(true, false, double.NaN));
        Assert.Equal(0.25, AtlasFoldRules.PastEdge(2.5f, 3.25f, 2.75f), 6);   // folded by 2, a quarter past 3
        Assert.Equal(0.125, AtlasFoldRules.PastEdge(2.875f, 3.5f, 3.5f), 6);  // folded by 3, an eighth before it
        Assert.Equal(5.0, AtlasFoldRules.PastEdge(0f, 10f, 5f), 6);           // a face over ten tiles
        Assert.Equal(0.0, AtlasFoldRules.PastEdge(3f, 4f, 3.5f));             // edge to edge
        Assert.Equal(0.0, AtlasFoldRules.PastEdge(float.NaN, float.NaN, float.NaN));
    }

    [Fact]
    public void The_static_bake_alone_folds_such_an_axis_and_never_a_nation_flags()
    {
        string baker = BakerSource.Main(), still = BakerSource.StaticBake();
        Assert.Contains("foldFaces: nationCells.Select(nation => !cfg.heightUV && !nation).ToArray()))", still);
        Assert.DoesNotContain("foldFaces:", baker);                    // the animated bake folds per vertex
        Assert.Contains("AtlasTileRules.FoldFaces(ts.TiledU, ts.WindowU, ts.PastU), foldV = AtlasTileRules.FoldFaces(ts.TiledV, ts.WindowV, ts.PastV);", baker);
        Assert.Contains("if (foldU) { ts.FoldU = true; ts.RU = 1;", baker);
        Assert.Contains("if (foldV) { ts.FoldV = true; ts.RV = 1;", baker);
        Assert.Contains("public bool TiledU => Any && !FoldU && ", baker);
        Assert.Contains("public bool TiledV => Any && !FoldV && ", baker);
        Assert.Contains("if (cu[t]) PastU = Math.Max(PastU, AtlasFoldRules.PastEdge(a.x, b.x, c.x)); else outU++;", baker);
        Assert.Contains("if (cv[t]) PastV = Math.Max(PastV, AtlasFoldRules.PastEdge(a.y, b.y, c.y)); else outV++;", baker);
        Assert.Equal("'rail': UVs run over 8 tiles along V, but every face lies inside one -> folded face by face, its cell holds the picture once along V",
            AtlasTileRules.FoldLine("rail", "V", 7.98f));
    }

    // The Console line, after "tiled material ". The second case is the line as it was before 2026-12-29, to the
    // letter: the half-track's own, as the user's Console printed it.
    [Fact]
    public void The_console_line_says_what_each_axis_of_the_cell_holds()
    {
        // every tiled axis keeps its picture (the half-track now)
        Assert.Equal("'mat0_Tracks': UVs span 1 x 1.8 tiles -> its cell holds that range of the picture (U one tile, V -0.546 .. 1.303): every part reads the picture where it was painted",
            AtlasTileRules.TiledLine("mat0_Tracks", false, true, false, true, 0.0009f, 0.9988f, -0.5456f, 1.3033f, 1, 2));
        // no axis does: the old line
        Assert.Equal("'mat0_Tracks': UVs span 1 x 1.8 tiles -> 1 x 2 repeat(s) baked into its cell (grain continuous, 1x coarser along the length)",
            AtlasTileRules.TiledLine("mat0_Tracks", false, true, false, false, 0.0009f, 0.9988f, -0.5456f, 1.3033f, 1, 2));
        Assert.Equal("'deck': UVs span 105 x 0.5 tiles -> 16 x 1 repeat(s) baked into its cell (grain continuous, 6.6x coarser along the length)",
            AtlasTileRules.TiledLine("deck", true, false, false, false, 0f, 105f, 0.25f, 0.75f, 16, 1));
        // one of each: U too long for its picture, V on its own range; and the other way round
        Assert.Equal("'hull': UVs span 40 x 2.5 tiles -> its cell holds along U 16 repeat(s) for a run of 40 tiles (grain continuous, 2.5x coarser; a part that uses the picture once is drawn shifted), along V the picture's own range -0.5 .. 2",
            AtlasTileRules.TiledLine("hull", true, true, false, true, 0f, 40f, -0.5f, 2f, 16, 3));
        Assert.Equal("'hull': UVs span 2.5 x 40 tiles -> its cell holds along U the picture's own range -0.5 .. 2, along V 16 repeat(s) for a run of 40 tiles (grain continuous, 2.5x coarser; a part that uses the picture once is drawn shifted)",
            AtlasTileRules.TiledLine("hull", true, true, true, false, -0.5f, 2f, 0f, 40f, 3, 16));
        // both on their own range
        Assert.Equal("'sail': UVs span 2 x 3 tiles -> its cell holds that range of the picture (U 0 .. 2, V 1 .. 4): every part reads the picture where it was painted",
            AtlasTileRules.TiledLine("sail", true, true, true, true, 0f, 2f, 1f, 4f, 2, 3));
    }
}
