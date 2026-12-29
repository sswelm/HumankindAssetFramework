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
// coordinate on the texel it was authored on, whatever shares the picture. A run too long for the picture (a tile
// of it would get fewer than `minRepeatPx` of the picture's pixels: 105 tiles of deck grain on a 769 px picture) keeps
// the capped whole repeats, as before: there the picture cannot be kept and a continuous grain is the best a cell can
// do. (The half-track's figures are from its rigged file and a one-off bake drill: Testing.md, "A tiled cell holds the
// picture's own range".)
//
// No Unity in this file: the tests run it.

using System;
using System.Globalization;

public static class AtlasTileRules
{
    /// <summary>Does a tiled axis keep its picture exactly (its cell holds the window the run covers)? When the run is
    /// no longer than the picture has strips of `minRepeatPx` pixels (BakerRules.TileRepeats' cap): a tile of the run
    /// then keeps at least that many of the picture's pixels. Where the run starts has no say.</summary>
    public static bool Window(bool tiled, double span, int texPixels, int minRepeatPx)
    {
        if (!tiled || double.IsNaN(span) || double.IsInfinity(span) || span <= 0) return false;
        int cap = Math.Max(1, texPixels / Math.Max(1, minRepeatPx));
        return span <= cap;
    }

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

    /// <summary>What two materials of one picture must have in common to share a cell that holds a window: the same
    /// run on every windowed axis, to the bit. Null when no axis has a window (the repeats alone say it then).</summary>
    public static string WindowKey(bool windowU, float startU, float spanU, bool windowV, float startV, float spanV)
    {
        if (!windowU && !windowV) return null;
        return (windowU ? Bits(startU) + "+" + Bits(spanU) : "-") + "/" + (windowV ? Bits(startV) + "+" + Bits(spanV) : "-");
    }

    static string Bits(float value) => BitConverter.ToInt32(BitConverter.GetBytes(value == 0f ? 0f : value), 0).ToString("x8", CultureInfo.InvariantCulture);   // -0 is 0
}
