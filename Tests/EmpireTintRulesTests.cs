using System;
using Xunit;
using R = HumankindAssetFramework.EmpireTintRules;

namespace HumankindAssetFramework.Tests
{
    // The game's empire-colour rule as numbers (Patches/EmpireTintRules.cs). The expected values here are the GAME's:
    // the shader's constants (31.875; the 0.25 / 0.5 / 0.75 mode steps) and the palette code's (two pixels per row;
    // mode bytes 0 / 96 / 160 / 255 from CharacterPaletteColorEntry.EncodedColorMode), not values the rules returned.
    public class EmpireTintRulesTests
    {
        [Fact]
        public void EveryRowsAlphaIsReadBackAsThatRow()
        {
            for (int row = 0; row <= 31; row++)
            {
                byte a = R.PartIdAlpha(row);
                Assert.Equal(row * 8, a);
                Assert.Equal(row, R.RowFromAlpha(a));
            }
        }

        [Theory]
        // The shader's decode, worked by hand from its constants: alpha/255 * 31.875 = alpha/8, rounded to the nearest row.
        [InlineData(0, 0)]      // 0
        [InlineData(3, 0)]      // 0.375
        [InlineData(5, 1)]      // 0.625
        [InlineData(11, 1)]     // 1.375
        [InlineData(13, 2)]     // 1.625
        [InlineData(141, 18)]   // 17.625
        [InlineData(147, 18)]   // 18.375
        [InlineData(149, 19)]   // 18.625
        [InlineData(250, 31)]   // 31.25
        [InlineData(255, 32)]   // 31.875: past every part; a full-alpha texture names no row that exists
        public void AnAlphaBetweenTwoRowsReadsAsTheNearerOne(int alpha, int row)
        {
            Assert.Equal(row, R.RowFromAlpha((byte)alpha));
        }

        [Fact]
        public void ARowOutsideTheFiveBitsIsRefused()
        {
            Assert.Throws<ArgumentOutOfRangeException>(() => R.PartIdAlpha(32));   // alpha 256 does not exist
            Assert.Throws<ArgumentOutOfRangeException>(() => R.PartIdAlpha(-1));
        }

        [Fact]
        public void ThePartTableIsTheGamesInItsOrder()
        {
            Assert.Equal(18, R.Parts.Length);
            Assert.Equal("hair", R.RowName(1));
            Assert.Equal("body", R.RowName(2));
            Assert.Equal("cape", R.RowName(3));
            Assert.Equal("sash", R.RowName(18));
            Assert.Equal("no row", R.RowName(0));
            Assert.Equal("?", R.RowName(19));
        }

        [Fact]
        public void TheTestNeverUsesHairOrBody()
        {
            // On rows 1 and 2 the shader swaps the empire colours for the pawn's hair and skin colours.
            Assert.Equal(3, R.FirstRow);
            Assert.Equal(18, R.LastRow);
            Assert.Equal(3, R.ClampRow(1));
            Assert.Equal(3, R.ClampRow(2));
            Assert.Equal(18, R.ClampRow(40));
            Assert.Equal(7, R.ClampRow(7));
            Assert.InRange(R.DefaultRow, R.FirstRow, R.LastRow);
        }

        [Fact]
        public void TheSlidersLowestStopNamesNoRow()
        {
            // "No row" (alpha 0) is the comparison look: the model's own texture, no palette colour at all.
            Assert.Equal(0, R.NoRow);
            Assert.Equal(0, R.ClampRow(0));
            Assert.Equal(0, R.ClampRow(-4));
            Assert.Equal(2, R.SliderMin);                       // one stop below cape
            Assert.Equal(0, R.SliderToRow(2));
            Assert.Equal(2, R.RowToSlider(0));
            for (int row = R.FirstRow; row <= R.LastRow; row++)
            {
                Assert.Equal(row, R.SliderToRow(row));
                Assert.Equal(row, R.RowToSlider(row));
            }
            Assert.Equal(0, R.PartIdAlpha(R.NoRow));
        }

        // ---- what the test does to a material ----

        [Fact]
        public void OnAMaterialHoldingTheHostsTextureIsRememberedThenBound()
        {
            // on, holds something that is not the test's: with or without a record it is remembered (again) and bound
            Assert.Equal(R.MaterialStep.RememberAndBind, R.MaterialDecision(on: true, holdsTestTexture: false, hasRecord: false));
            Assert.Equal(R.MaterialStep.RememberAndBind, R.MaterialDecision(on: true, holdsTestTexture: false, hasRecord: true));
        }

        [Fact]
        public void OnATestTextureIsNeverRememberedAsWhatTheMaterialHeld()
        {
            // The row moved, or the record was cleared by a new session: the texture on the material is OURS. Recording
            // it would put a test texture "back" at switch-off.
            Assert.Equal(R.MaterialStep.Bind, R.MaterialDecision(on: true, holdsTestTexture: true, hasRecord: true));
            Assert.Equal(R.MaterialStep.Bind, R.MaterialDecision(on: true, holdsTestTexture: true, hasRecord: false));
        }

        [Fact]
        public void OffEveryMaterialStillHoldingATestTextureLosesIt()
        {
            Assert.Equal(R.MaterialStep.PutBack, R.MaterialDecision(on: false, holdsTestTexture: true, hasRecord: true));
            Assert.Equal(R.MaterialStep.BindNoRow, R.MaterialDecision(on: false, holdsTestTexture: true, hasRecord: false));   // never left on a test texture
        }

        [Fact]
        public void OffAMaterialThatHoldsNothingOfTheTestsIsLeftAlone()
        {
            // also with a stale record: the game made the material again, or put its own texture back
            Assert.Equal(R.MaterialStep.Nothing, R.MaterialDecision(on: false, holdsTestTexture: false, hasRecord: false));
            Assert.Equal(R.MaterialStep.Nothing, R.MaterialDecision(on: false, holdsTestTexture: false, hasRecord: true));
        }

        // ---- what the test does to a palette pixel ----

        [Fact]
        public void OnlyAPixelThatIsNotAlreadyFirstEmpireIsWritten()
        {
            Assert.False(R.PixelNeedsWrite(255, 255, 255, 0));    // already "first empire, white swatch": nothing to remember, nothing to put back
            Assert.True(R.PixelNeedsWrite(255, 255, 255, 255));   // plain white, what an unused row holds
            Assert.True(R.PixelNeedsWrite(255, 255, 255, 96));    // second empire
            Assert.True(R.PixelNeedsWrite(200, 255, 255, 0));     // first empire with a tinted swatch is not the test's pixel
        }

        [Fact]
        public void OnlyAPixelStillHoldingTheTestsValueGoesBack()
        {
            Assert.True(R.PixelGoesBack(255, 255, 255, 0));
            Assert.False(R.PixelGoesBack(255, 255, 255, 255));    // the game rewrote it since: it is the game's
            Assert.False(R.PixelGoesBack(10, 20, 30, 160));
        }

        [Fact]
        public void ARowsTwoPixelsSitWhereTheGameFillsThem()
        {
            // The game's FillColor: pixels[(px + py*width) + entryIndex*2] = first column, +1 = second column, with
            // entryIndex = row - 1. The shader loads (px + 2*row - 2, py) and (px + 2*row - 1, py).
            Assert.True(R.PalettePixel(0, 5, 1, false, 64, 16, out int x, out int y));
            Assert.Equal(0, x); Assert.Equal(5, y);
            Assert.True(R.PalettePixel(0, 5, 1, true, 64, 16, out x, out y));
            Assert.Equal(1, x); Assert.Equal(5, y);
            Assert.True(R.PalettePixel(0, 5, 18, false, 64, 16, out x, out y));
            Assert.Equal(34, x); Assert.Equal(5, y);
            Assert.True(R.PalettePixel(32, 2, 3, true, 128, 16, out x, out y));
            Assert.Equal(37, x); Assert.Equal(2, y);
        }

        [Fact]
        public void APixelOutsideTheTextureIsNotOffered()
        {
            // 18 rows need 36 pixels. In a texture 32 wide, row 18 of a palette at x = 0 is pixel 34: outside.
            Assert.False(R.PalettePixel(0, 0, 18, false, 32, 64, out int x, out _));
            Assert.Equal(34, x);                                                    // still reported, for the status line
            Assert.True(R.PalettePixel(0, 0, 16, true, 32, 64, out x, out _));      // row 16, second column = pixel 31: the last one inside
            Assert.Equal(31, x);
            Assert.False(R.PalettePixel(0, 64, 3, false, 32, 64, out _, out _));    // below the last line
            Assert.False(R.PalettePixel(0, 0, 0, false, 32, 64, out _, out _));     // row 0 is "no tint": it has no pixel
        }

        [Fact]
        public void TheFirstEmpirePixelIsAWhiteSwatchInFirstEmpireMode()
        {
            Assert.Equal(255, R.FirstEmpireR); Assert.Equal(255, R.FirstEmpireG); Assert.Equal(255, R.FirstEmpireB);
            Assert.Equal(0, R.FirstEmpireA);                        // the game's EncodedColorMode(FirstEmpire)
            Assert.Equal("first empire", R.ModeName(R.FirstEmpireA));
        }

        [Fact]
        public void TheGamesFourModeBytesReadAsTheirModes()
        {
            Assert.Equal("first empire", R.ModeName(0));
            Assert.Equal("second empire", R.ModeName(96));
            Assert.Equal("third empire", R.ModeName(160));
            Assert.Equal("plain colour", R.ModeName(255));
            // the shader's steps: < 0.25, < 0.5, < 0.75
            Assert.Equal("first empire", R.ModeName(63));
            Assert.Equal("second empire", R.ModeName(64));
            Assert.Equal("second empire", R.ModeName(127));
            Assert.Equal("third empire", R.ModeName(128));
            Assert.Equal("third empire", R.ModeName(191));
            Assert.Equal("plain colour", R.ModeName(192));
        }
    }
}
