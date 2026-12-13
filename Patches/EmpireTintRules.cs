using System;

namespace HumankindAssetFramework
{
    // THE GAME'S EMPIRE-COLOUR RULE, as numbers. No Unity and no game types here: the unit tests run these.
    //
    // Read from the game's unit shader (`Amplitude/ParticleSkinnedMeshRender Implementation`, the DXBC of its lit
    // pixel variants, 2026-12-12; all 64 of them hold the same block) and from the game's own palette code
    // (`CharacterPaletteColorEntries`, `CharacterPaletteManagerAsset`):
    //
    //   0. The block runs only when the material's `_UseColorMask` is above 0.5 and the game's palette texture exists.
    //      The game's code never sets `_UseColorMask`, `_ColorMask` or `_PartId`: they are what the material asset holds.
    //   1. The `_PartId` texture's ALPHA names a palette row: `row = round(alpha * 31.875)`, so alpha byte = 8 * row.
    //      Row 0 leaves the pixel alone. Row N is entry N-1 of the game's part-name table (hair, body, cape, ...).
    //   2. The palette texture holds two pixels per row, left to right: the row's first column at
    //      `x = paletteX + 2*row - 2`, its second column one pixel further, both at `y = paletteY`. `paletteX/Y` is the
    //      pawn definition's own place in the texture (the shipped texture is 128 wide, 64 pixels per definition).
    //   3. A palette pixel's ALPHA is its mode: below 0.25 the owner's first colour, 0.25 to 0.5 the second, 0.5 to 0.75
    //      the third, above that a plain colour. Its RGB is a swatch (sRGB, made linear) the colour is multiplied by.
    //   4. `_ColorMask` red weights the first column, green the second: `out = lerp(lerp(albedo, albedo * second,
    //      mask.g), albedo * first, mask.r)`. A MULTIPLY onto the model's own texture: it can only darken, a white
    //      colour changes nothing, and a mask of zero leaves the texture alone.
    //   5. Rows 1 (hair) and 2 (body) are special, at exactly alpha 8 and 16: on hair the three "empire" colours are
    //      the pawn's main, secondary and main hair colour, on body all three are its skin colour.
    //   6. The owner's colours reach the shader per pawn, as bytes, with no gamma step: a tint reads paler than the
    //      colour in the game's UI, and an empire whose first colour is white or very light shows next to nothing.
    //
    // The F8 "empire tint test" (UniversalInject.TintTest.cs) is the first thing built on this. It exists to check the
    // reading above in the game: nothing here has been seen working there yet.
    internal static class EmpireTintRules
    {
        // The game's `CharacterPaletteColorEntries.PartName`, in its order. Row N of the palette = Parts[N - 1].
        [ProcessLived("the game's palette part names, fixed")] internal static readonly string[] Parts =
        {
            "hair", "body", "cape", "coat", "belt", "plastron", "dress", "loinclothe", "glove", "boot",
            "shirt", "pants", "accessory", "accessory 2", "helmets", "weapons", "shield", "sash",
        };

        // The rows the test may name. Hair and body are out (rule 5): on them "first empire" is not the empire's colour.
        // Row 0 is in: "no row", the model's own texture with no palette colour at all, to compare the others with.
        internal const int NoRow = 0;
        internal const int FirstRow = 3;
        internal static int LastRow => Parts.Length;
        internal const int DefaultRow = 18;   // sash
        // The row a model's FLAG names ("Flags in the owner's colour"). Any row but hair and body would do: a painted
        // material carries our own part-id, so nothing else of the model names it. Sash, the last one.
        internal const int FlagRow = 18;

        internal static int ClampRow(int row) => row <= NoRow ? NoRow : row < FirstRow ? FirstRow : row > LastRow ? LastRow : row;

        // The F8 slider runs FirstRow - 1 .. LastRow; its lowest stop is "no row".
        internal static int SliderMin => FirstRow - 1;
        internal static int RowToSlider(int row) => row == NoRow ? SliderMin : ClampRow(row);
        internal static int SliderToRow(int stop) => stop < FirstRow ? NoRow : ClampRow(stop);

        internal static string RowName(int row) => row == NoRow ? "no row" : row >= 1 && row <= Parts.Length ? Parts[row - 1] : "?";

        // Rule 1, written: the alpha byte that names a row. 31 is the last row a byte can name on purpose (alpha 248).
        internal static byte PartIdAlpha(int row)
        {
            if (row < 0 || row > 31) throw new ArgumentOutOfRangeException(nameof(row), "a palette row is 0..31: the part-id alpha has 5 bits of rows");
            return (byte)(row * 8);
        }

        // Rule 1, read: what the shader makes of an alpha byte. `round_ne` is round-half-to-even; the sample is a float.
        // (Alpha 255 reads as row 32: past every part, in the unfilled end of the definition's own 64 pixels.)
        internal static int RowFromAlpha(byte alpha)
        {
            float a = alpha / 255f;
            return (int)Math.Round((double)(a * 31.875f), MidpointRounding.ToEven);
        }

        // Rule 2. False when the pixel is outside the texture: the shader would read nothing there (black, alpha 0),
        // which is the first-empire mode with a black swatch, so the tint would come out BLACK. Never write there.
        internal static bool PalettePixel(int paletteX, int paletteY, int row, bool secondColumn, int texWidth, int texHeight, out int x, out int y)
        {
            x = paletteX + 2 * row - 2 + (secondColumn ? 1 : 0);
            y = paletteY;
            return row >= 1 && x >= 0 && x < texWidth && y >= 0 && y < texHeight;
        }

        // Rule 3: the pixel that says "the owner's first colour, unchanged": a white swatch, alpha 0.
        internal const byte FirstEmpireR = 255, FirstEmpireG = 255, FirstEmpireB = 255, FirstEmpireA = 0;

        internal static bool IsFirstEmpirePixel(byte r, byte g, byte b, byte a) =>
            r == FirstEmpireR && g == FirstEmpireG && b == FirstEmpireB && a == FirstEmpireA;

        // Rule 3, read, for the F8 status line: what a palette pixel's alpha byte means.
        internal static string ModeName(byte alpha)
        {
            float a = alpha / 255f;
            return a < 0.25f ? "first empire" : a < 0.5f ? "second empire" : a < 0.75f ? "third empire" : "plain colour";
        }

        // ---- what the test does to a material and to a palette pixel, as decisions (the Unity calls are in TintTest) ----

        internal enum MaterialStep
        {
            Standing,          // the test is off: the material carries its standing part-id (and gets back what the test changed on it). That names NO palette row - or the flag row, for a model with a baked flag mask.
            RememberAndBind,   // on, the material holds something that is NOT the test's: remember what the test is about to change, then bind
            Bind,              // on, the material already holds a test texture (an older row's): bind the current one, the record stays
        }

        // Off is one answer whatever the material holds - the host's own part-id texture included. Leaving that one in
        // place is what multiplied every injected ship by the host's palette colours (the brown SailFrigate, 2026-12-13).
        internal static MaterialStep MaterialDecision(bool on, bool holdsTestTexture)
        {
            if (!on) return MaterialStep.Standing;
            return holdsTestTexture ? MaterialStep.Bind : MaterialStep.RememberAndBind;
        }

        // While on: a palette pixel that is not the test's value is remembered (again, if the game rewrote it) and written.
        internal static bool PixelNeedsWrite(byte r, byte g, byte b, byte a) => !IsFirstEmpirePixel(r, g, b, a);

        // At restore: only a pixel that STILL holds the test's value goes back. One the game rewrote since is the game's.
        internal static bool PixelGoesBack(byte r, byte g, byte b, byte a) => IsFirstEmpirePixel(r, g, b, a);
    }
}
