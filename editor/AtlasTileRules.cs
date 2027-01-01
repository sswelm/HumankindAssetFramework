// AtlasTileRules.cs (HAF editor) - what a TILED material's atlas cell holds.
//
// WHY. A material whose texture coordinates run over more than BakerRules.TiledSpan tiles is "tiled": its whole run
// is mapped linearly across its atlas cell (UniversalBaker.TileSpan.Cell), and the cell's image is made to match
// (UniversalBaker.PreTileAlbedos). The image used to be the picture repeated a WHOLE number of times from its own
// origin: round(run) repeats. That keeps a plain grain continuous (2026-09-17, the Teutonic's decks), and it is wrong
// for anything else, because the run is not a whole number of tiles and does not start on a tile edge:
//
//   2026-12-29, the Sd.Kfz. 251 half-track. One picture ("Tracks") holds the track strip AND the wheel faces. The
//   track band runs V -0.546 .. 1.303 (1.85 tiles); the wheels use the picture once, V 0 .. 1. The cell got the
//   picture twice, and every coordinate was spread over the 1.85-tile run: a wheel at V 0.5 read the picture at
//   2 x (0.5 + 0.546) / 1.849 = 1.13, that is 0.13. Every wheel drew parts of other wheels' pictures, 8 % stretched.
//
// THE RULE. While the picture has the pixels for it, the cell holds the WINDOW of the wrapped picture that the run
// covers: cell row y shows the picture at start + (y + 0.5) / pixels x run. The linear map then lands every
// coordinate on the texel it was authored on, whatever shares the picture (to the cell's own pixel: a cell pixel
// shows ONE source pixel, the one under its centre, so a coordinate reads at most half a run of source pixels beside
// its own). A run too long for the picture (a tile
// of it would get fewer than `minRepeatPx` of the picture's pixels: 105 tiles of deck grain on a 769 px picture; a run
// of up to four tiles may go down to 16 px a tile) keeps the capped whole repeats, as before: there the picture cannot be kept and a continuous grain is the best a cell can
// do.
// (2026-12-31, the Iowa's railings: one picture holds ONE wire, a stripe across it, and every rail reads its own
// strip of it. The rails are stacked over 8 tiles of V on a 128 px picture, too long for a window, so the cell got two
// repeats squeezed under 8 tiles and most wires read the clear part: cut away, in the preview and in game. No face of
// it needs more than its own tile, so such an axis is FOLDED face by face, as an untiled one is: `FoldFaces`.)
// (The half-track's figures are from its rigged file and a one-off bake drill: Testing.md, "A tiled cell holds the
// picture's own range".)
//
// No Unity in this file: the tests run it.

using System;
using System.Globalization;

public static class AtlasTileRules
{
    /// <summary>A run of at most this many tiles is SHORT: what uses the picture is a part's own drawing about as often
    /// as a grain, and its place matters more than its sharpness.</summary>
    public const double ShortRunTiles = 4.0;
    /// <summary>What a tile of a short run must keep of the picture's pixels (a longer run: `minRepeatPx`). An 8 px
    /// colour swatch never does.</summary>
    public const int ShortRunMinPx = 16;

    /// <summary>Does a tiled axis keep its picture exactly (its cell holds the window the run covers)? When the run is
    /// no longer than the picture has strips of `minRepeatPx` pixels (BakerRules.TileRepeats' cap): a tile of the run
    /// then keeps at least that many of the picture's pixels. A short run needs only `ShortRunMinPx` a tile
    /// (2026-12-29, a stealth helicopter's eight 32 px pictures over 1.65 tiles: too small for two repeats, each was
    /// spread once over the run, and every part read it in the wrong place). Where the run starts has no say.</summary>
    public static bool Window(bool tiled, double span, int texPixels, int minRepeatPx)
    {
        if (!tiled || double.IsNaN(span) || double.IsInfinity(span) || span <= 0) return false;
        int cap = Math.Max(1, texPixels / Math.Max(1, minRepeatPx));
        return span <= cap || (span <= ShortRunTiles && span * ShortRunMinPx <= texPixels);
    }

    /// <summary>How far a face may run past its own tile's edge on an axis that is folded instead of tiled: that much
    /// of the face is held at the cell's border.</summary>
    public const double FoldEdgeSlack = 0.05;

    /// <summary>Is a tiled axis folded face by face after all? When its cell cannot hold the run's window and no face
    /// needs more than its own tile (`pastEdge`: the furthest any counted face runs past it, AtlasFoldRules.PastEdge).
    /// The run is then only parts laid out on different tiles, and the picture once, unsqueezed, serves them all.</summary>
    public static bool FoldFaces(bool tiled, bool window, double pastEdge) => tiled && !window && pastEdge <= FoldEdgeSlack;

    /// <summary>The Console line of an axis folded that way, after "tiled material ".</summary>
    public static string FoldLine(string label, string axis, float span) => string.Format(CultureInfo.InvariantCulture,
        "'{0}': UVs run over {1:0.#} tiles along {2}, but every face lies inside one -> folded face by face, its cell holds the picture once along {2}", label, span, axis);

    /// <summary>The picture's pixel that a cell pixel shows along one axis. With a window: the pixel under the cell
    /// pixel's centre, the picture wrapping as the source viewer wrapped it. Without: `repeats` whole repeats from the
    /// picture's origin (1 = the picture as it is).</summary>
    public static int SourcePixel(int cellPixel, int pixels, bool window, double start, double span, int repeats)
    {
        if (pixels <= 0) return 0;
        if (!window) return (int)((long)cellPixel * Math.Max(1, repeats) % pixels);
        double at = start + (cellPixel + 0.5) / pixels * span;
        double inTile = at - Math.Floor(at);
        int pixel = (int)(inTile * pixels);
        return pixel < 0 ? 0 : pixel >= pixels ? pixels - 1 : pixel;   // a guard: no input of the tests reaches either side
    }

    /// <summary>Source texel bounds for the surface-map box filter. Windowed axes use the albedo's UV window at the
    /// surface map's own resolution. Indices beyond its size wrap when the caller reads the map.</summary>
    internal static (int first, int end) SurfacePixelRange(int cellPixel, int cellPixels, int sourcePixels, bool window, double start, double span)
    {
        if (!window)
        {
            int wholeFirst = cellPixel * sourcePixels / cellPixels;
            return (wholeFirst, Math.Max(wholeFirst + 1, (cellPixel + 1) * sourcePixels / cellPixels));
        }

        double phase = start - Math.Floor(start);
        double step = span / cellPixels;
        double left = (phase + cellPixel * step) * sourcePixels;
        double right = (phase + (cellPixel + 1) * step) * sourcePixels;
        int first = (int)left, end = (int)right;
        if (right - left >= 1.0 && end > first) return (first, end);

        int centre = (int)((left + right) * 0.5);
        return (centre, centre + 1);
    }

    /// <summary>What two materials of one picture must have in common to share a cell that holds a window: the same
    /// run on every windowed axis, to the bit. Null when no axis has a window (the repeats alone say it then).</summary>
    public static string WindowKey(bool windowU, float startU, float spanU, bool windowV, float startV, float spanV)
    {
        if (!windowU && !windowV) return null;
        return (windowU ? Bits(startU) + "+" + Bits(spanU) : "-") + "/" + (windowV ? Bits(startV) + "+" + Bits(spanV) : "-");
    }

    /// <summary>The Console line of a tiled material, after "tiled material ": one of three, with one meaning per
    /// figure. Every tiled axis keeps its picture; none does (the line as it always was: "coarser" there is the
    /// grain's scale, run / repeats); or one of each, said axis by axis.</summary>
    public static string TiledLine(string label, bool tiledU, bool tiledV, bool windowU, bool windowV, float u0, float u1, float v0, float v1, int repeatsU, int repeatsV)
    {
        var inv = CultureInfo.InvariantCulture;
        float spanU = u1 - u0, spanV = v1 - v0;
        bool cappedU = tiledU && !windowU, cappedV = tiledV && !windowV;
        if (!cappedU && !cappedV)
            return string.Format(inv, "'{0}': UVs span {1:0.#} x {2:0.#} tiles -> its cell holds that range of the picture (U {3}, V {4}): every part reads the picture where it was painted",
                label, spanU, spanV, TileRange(tiledU, u0, u1), TileRange(tiledV, v0, v1));
        if (!windowU && !windowV)
            return string.Format(inv, "'{0}': UVs span {1:0.#} x {2:0.#} tiles -> {3} x {4} repeat(s) baked into its cell (grain continuous, {5:0.#}x coarser along the length)",
                label, spanU, spanV, repeatsU, repeatsV, Math.Max(spanU / repeatsU, spanV / repeatsV));
        return string.Format(inv, "'{0}': UVs span {1:0.#} x {2:0.#} tiles -> its cell holds along U {3}, along V {4}",
            label, spanU, spanV, TileAxis(tiledU, windowU, u0, u1, repeatsU), TileAxis(tiledV, windowV, v0, v1, repeatsV));
    }

    static string TileRange(bool tiled, float from, float to) =>
        tiled ? string.Format(CultureInfo.InvariantCulture, "{0:0.###} .. {1:0.###}", from, to) : "one tile";
    static string TileAxis(bool tiled, bool window, float from, float to, int repeats) =>
        !tiled ? "one tile"
        : window ? "the picture's own range " + TileRange(true, from, to)
        : string.Format(CultureInfo.InvariantCulture, "{0} repeat(s) for a run of {1:0.#} tiles (grain continuous, {2:0.#}x coarser; a part that uses the picture once is drawn shifted)", repeats, to - from, (to - from) / repeats);

    static string Bits(float value) => BitConverter.ToInt32(BitConverter.GetBytes(value == 0f ? 0f : value), 0).ToString("x8", CultureInfo.InvariantCulture);   // -0 is 0
}
