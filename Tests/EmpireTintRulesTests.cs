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
        // The shader's own decode, written a second time from its disassembly: mul by 31.875, round half to even.
        static int ShaderRow(byte alpha) => (int)Math.Round((double)((alpha / 255f) * 31.875f), MidpointRounding.ToEven);

        [Fact]
        public void EveryRowsAlphaIsReadBackAsThatRowByTheShader()
        {
            for (int row = 0; row <= 31; row++)
            {
                byte a = R.PartIdAlpha(row);
                Assert.Equal(row * 8, a);
                Assert.Equal(row, ShaderRow(a));
                Assert.Equal(row, R.RowFromAlpha(a));
            }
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
            Assert.Equal("?", R.RowName(0));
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
