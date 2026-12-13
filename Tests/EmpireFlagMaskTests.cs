using System;
using System.Linq;
using Xunit;
using M = EmpireFlagMask;

namespace HumankindAssetFramework.Tests
{
    // Which texels of an atlas are the flag's (editor/EmpireFlagMask.cs). Every expected count here is worked from the
    // geometry stated in the test, on rasters small enough to check by eye.
    public class EmpireFlagMaskTests
    {
        // A quad (two faces) over [u0,u1] x [v0,v1]; `flag` per corner.
        static void Quad(double u0, double v0, double u1, double v1, bool flag, int w, int h, byte[] cov, bool[] corners = null)
        {
            var uv = new[] { (float)u0, (float)v0, (float)u1, (float)v0, (float)u1, (float)v1, (float)u0, (float)v1 };
            var tris = new[] { 0, 1, 2, 0, 2, 3 };
            M.Rasterize(uv, tris, corners ?? new[] { flag, flag, flag, flag }, w, h, cov);
        }

        static string Rows(byte[] cov, int w, int h) =>
            string.Join("/", Enumerable.Range(0, h).Select(y => string.Concat(Enumerable.Range(0, w).Select(x => cov[x + y * w].ToString()))));

        [Theory]
        [InlineData("Flag", true)]
        [InlineData("b012_Flag", true)]      // the converted rig's names
        [InlineData("A003_Flag", true)]
        [InlineData("Flagpole", false)]
        [InlineData("FlagStaff", false)]
        [InlineData("MyFlag", false)]        // only the rig's own suffix
        [InlineData("flag", false)]
        [InlineData("Sail", false)]
        [InlineData("", false)]
        [InlineData(null, false)]
        public void OnlyTheRigsFlagBoneIsAFlagBone(string name, bool yes) => Assert.Equal(yes, M.IsFlagBone(name));

        [Fact]
        public void AFlagQuadOnTexelBoundariesCoversExactlyItsTexels()
        {
            // 8 x 8 texels, the quad over 0.25..0.75: texels 2..5 in x and in y. Touching a texel's edge is not covering it.
            var cov = new byte[64];
            Quad(0.25, 0.25, 0.75, 0.75, true, 8, 8, cov);
            Assert.Equal("00000000/00000000/00111100/00111100/00111100/00111100/00000000/00000000", Rows(cov, 8, 8));
        }

        [Fact]
        public void BothWindingsCoverTheSameTexels()
        {
            var a = new byte[64]; var b = new byte[64];
            var uv = new[] { 0.25f, 0.25f, 0.75f, 0.25f, 0.75f, 0.75f };
            M.Rasterize(uv, new[] { 0, 1, 2 }, new[] { true, true, true }, 8, 8, a);
            M.Rasterize(uv, new[] { 0, 2, 1 }, new[] { true, true, true }, 8, 8, b);
            Assert.Equal(Rows(a, 8, 8), Rows(b, 8, 8));
            Assert.Equal(10, a.Count(v => v == M.Flag));   // the lower-right half of the 4 x 4 block: 4 + 3 + 2 + 1 texels the face overlaps
        }

        [Fact]
        public void AFaceThatCoversNoTexelCentreStillMarksTheTexelsItOverlaps()
        {
            // a sliver along the bottom of texel row 3, 0.1 texel high: no centre inside, three texels overlapped
            var cov = new byte[64];
            var uv = new[] { 2.2f / 8, 3.05f / 8, 4.8f / 8, 3.05f / 8, 4.8f / 8, 3.15f / 8 };
            M.Rasterize(uv, new[] { 0, 1, 2 }, new[] { true, true, true }, 8, 8, cov);
            Assert.Equal("00000000/00000000/00000000/00111000/00000000/00000000/00000000/00000000", Rows(cov, 8, 8));
        }

        [Fact]
        public void AFaceWithOneVertexOffTheFlagBoneIsNotAFlagFace()
        {
            var cov = new byte[64];
            Quad(0.25, 0.25, 0.75, 0.75, true, 8, 8, cov, new[] { true, true, false, true });   // corner 2 is in both faces of the quad
            Assert.DoesNotContain(M.Flag, cov);
            Assert.Equal(16, cov.Count(v => v == M.Other));
        }

        [Fact]
        public void UvsOutsideTheFirstTileWrapAsTheSamplerDoes()
        {
            var inTile = new byte[64]; var shifted = new byte[64]; var negative = new byte[64];
            Quad(0.25, 0.25, 0.75, 0.75, true, 8, 8, inTile);
            Quad(3.25, 1.25, 3.75, 1.75, true, 8, 8, shifted);
            Quad(-0.75, -1.75, -0.25, -1.25, true, 8, 8, negative);
            Assert.Equal(Rows(inTile, 8, 8), Rows(shifted, 8, 8));
            Assert.Equal(Rows(inTile, 8, 8), Rows(negative, 8, 8));

            // a quad across the tile's right edge (0.75..1.25) lands on columns 6, 7 and 0, 1
            var across = new byte[64];
            Quad(0.75, 0.25, 1.25, 0.5, true, 8, 8, across);
            Assert.Equal("00000000/00000000/11000011/11000011/00000000/00000000/00000000/00000000", Rows(across, 8, 8));
        }

        [Fact]
        public void AFlatSwatchFlagMarksTheOneTexelItSamples()
        {
            // every vertex pinned to one point (what the bake does for a flat-colour material): the texel under it
            var cov = new byte[64];
            var uv = new[] { 0.3f, 0.6f, 0.3f, 0.6f, 0.3f, 0.6f };
            M.Rasterize(uv, new[] { 0, 1, 2 }, new[] { true, true, true }, 8, 8, cov);
            Assert.Equal(1, cov.Count(v => v != 0));
            Assert.Equal(M.Flag, cov[2 + 4 * 8]);   // u 0.3 * 8 = 2.4, v 0.6 * 8 = 4.8
        }

        [Fact]
        public void SeveralMeshesAddUpInOneRaster()
        {
            var cov = new byte[64];
            Quad(0, 0, 0.5, 0.5, true, 8, 8, cov);
            Quad(0.25, 0.25, 0.75, 0.75, false, 8, 8, cov);
            Assert.Equal(12, cov.Count(v => v == M.Flag));              // 16 less the 4 shared
            Assert.Equal(4, cov.Count(v => v == (M.Flag | M.Other)));   // texels 2..3 x 2..3
            Assert.Equal(12, cov.Count(v => v == M.Other));
        }

        [Fact]
        public void GarbageIsSkippedNotThrown()
        {
            var cov = new byte[64];
            M.Rasterize(new[] { 0f, 0f, float.NaN, 0f, 1f, 1f }, new[] { 0, 1, 2 }, new[] { true, true, true }, 8, 8, cov);
            M.Rasterize(new[] { 0f, 0f, 1f, 0f, 1f, 1f }, new[] { 0, 1, 7 }, new[] { true, true, true }, 8, 8, cov);        // an index past the vertices
            M.Rasterize(new[] { 0f, 0f, 900f, 0f, 900f, 900f }, new[] { 0, 1, 2 }, new[] { true, true, true }, 8, 8, cov);   // a face 900 tiles wide
            Assert.All(cov, v => Assert.Equal(0, v));
            Assert.Throws<ArgumentException>(() => M.Rasterize(new float[6], new[] { 0, 1, 2 }, new bool[3], 8, 8, new byte[10]));
        }

        [Fact]
        public void ThePaleSetIsTheFlagsOwnTexelsAndNeverAnotherParts()
        {
            // row of 8: flag on 2..3, shared on 4, another part on 5, the rest unused
            var cov = new byte[] { 0, 0, M.Flag, M.Flag, M.Flag | M.Other, M.Other, 0, 0 };
            var pale = M.PaleSet(cov, 8, 1, 0, out int flagOnly, out int shared);
            Assert.Equal(2, flagOnly);
            Assert.Equal(1, shared);
            Assert.Equal(new[] { false, false, true, true, false, false, false, false }, pale);
        }

        [Fact]
        public void GrowingReachesOnlyUnusedTexels()
        {
            var cov = new byte[] { 0, 0, 0, M.Flag, M.Other, 0, 0, 0 };
            var one = M.PaleSet(cov, 8, 1, 1, out _, out _);
            Assert.Equal(new[] { false, false, true, true, false, false, false, false }, one);    // left into the gutter, not right into the other part
            var three = M.PaleSet(cov, 8, 1, 3, out int flagOnly, out _);
            Assert.Equal(new[] { true, true, true, true, false, false, false, false }, three);    // and never across it
            Assert.Equal(1, flagOnly);                                                            // the count is the flag's own texels, not the grown set
        }

        [Fact]
        public void GrowingGoesUpAndDownToo()
        {
            var cov = new byte[9]; cov[4] = M.Flag;   // the centre of 3 x 3
            var pale = M.PaleSet(cov, 3, 3, 1, out _, out _);
            Assert.Equal(new[] { false, true, false, true, true, true, false, true, false }, pale);   // a plus, not the corners
        }

        [Fact]
        public void TheHalfMaskIsOnWhereABlockHoldsFlagAndNoOtherPart()
        {
            // 4 x 2 raster = two blocks of 2 x 2. Left: one flag texel, three unused. Right: one flag texel, one other part.
            var cov = new byte[] { M.Flag, 0, M.Flag, M.Other,
                                   0,      0, 0,      0 };
            var pale = M.PaleSet(cov, 4, 2, 0, out _, out _);
            Assert.Equal(new byte[] { 255, 0 }, M.HalfMask(pale, cov, 4, 2));
        }

        [Fact]
        public void ABlockWithASharedTexelStaysOff()
        {
            // one flag texel beside a texel the flag SHARES with another part: the shared texel is that part's too
            var cov = new byte[] { M.Flag, M.Flag | M.Other, 0, 0 };
            var pale = M.PaleSet(cov, 2, 2, 0, out _, out _);
            Assert.Equal(new byte[] { 0 }, M.HalfMask(pale, cov, 2, 2));   // off: tinting the block would tint the other part's texel
        }

        [Fact]
        public void TheHalfMaskRefusesAnOddRaster()
        {
            Assert.Throws<ArgumentException>(() => M.HalfMask(new bool[6], new byte[6], 3, 2));
        }

        [Fact]
        public void PaleKeepsWhiteWhiteAndStopsTheDarkestAtTheFloor()
        {
            Assert.Equal(0.65, M.PaleFloor);
            Assert.Equal(255, M.Pale(255, 255, 255));
            Assert.Equal(166, M.Pale(0, 0, 0));          // 255 * 0.65 = 165.75
            Assert.Equal(185, M.Pale(255, 0, 0));        // 255 * (0.65 + 0.35 * 0.2126) = 184.7
            Assert.Equal(230, M.Pale(0, 255, 0));        // 255 * (0.65 + 0.35 * 0.7152) = 229.6
        }

        [Fact]
        public void PaleNeverDarkensBelowTheFloorAndRisesWithBrightness()
        {
            byte last = 0;
            for (int v = 0; v <= 255; v++)
            {
                byte p = M.Pale((byte)v, (byte)v, (byte)v);
                Assert.True(p >= 166 && p >= last, "grey " + v);
                last = p;
            }
        }

        // THE WIRING, end to end, read from the sources: the box in the Model Factory, its way into the bake, the two
        // bake steps on either side of the atlas being finalised, the mask among the swept outputs, its guid into the
        // registry entry, and the plugin's three reads of it (the key whitelist drops an unknown key in silence).
        [Fact]
        public void TheBoxReachesTheBakeAndTheMaskReachesThePlugin()
        {
            var dir = new System.IO.DirectoryInfo(AppContext.BaseDirectory);
            while (dir != null && !System.IO.File.Exists(System.IO.Path.Combine(dir.FullName, "editor", "UniversalBaker.cs"))) dir = dir.Parent;
            Assert.NotNull(dir);
            string Read(params string[] parts) => System.IO.File.ReadAllText(System.IO.Path.Combine(new[] { dir.FullName }.Concat(parts).ToArray()));
            string baker = Read("editor", "UniversalBaker.cs"), window = Read("editor", "ModelFactoryWindow.cs"), registry = Read("editor", "ModelRegistry.cs");
            string parse = Read("Patches", "UniversalInjectPatch.cs"), paint = Read("Patches", "UniversalInject.Combat.cs");

            Assert.Contains("cur.empireFlags = EditorGUILayout.Toggle(", window);
            Assert.Contains("empireFlags = cur.empireFlags,", window);                  // ConfigFor: the entry into the bake
            Assert.Contains("cur.empireFlags = form.empireFlags;", window);             // RebaseLabOwnedOnRegistry: the Factory owns it
            Assert.Contains("public bool empireFlags = false;", registry);              // an entry saved before the box reads off
            Assert.Contains("public int[] tintMask = new int[4];", registry);

            int collect = baker.IndexOf("cfg.empireFlags && atlas != null ? EmpireFlagBake.Collect(fbxGo, name) : null;", StringComparison.Ordinal);
            int pale = baker.IndexOf("EmpireFlagBake.PaleFlagTexels(atlas, flagFaces, name)", StringComparison.Ordinal);
            int finalize = baker.IndexOf("atlas = FinalizeAtlas(atlas, name, cfg.atlasMaxDim);", pale < 0 ? 0 : pale, StringComparison.Ordinal);
            int mask = baker.IndexOf("EmpireFlagBake.BuildMask(atlas.width, atlas.height, flagFaces, name)", StringComparison.Ordinal);
            Assert.True(collect >= 0 && pale > collect, "the flag's faces are collected, then its texels made pale");
            Assert.True(finalize > pale, "pale BEFORE the atlas is resized and compressed");
            Assert.True(mask > finalize, "the mask AFTER, for the atlas' final size");
            Assert.Contains("\"_TintMask.asset\" };", baker);                             // swept with the other outputs: a re-bake with the box cleared leaves none
            Assert.Contains("tintMaskGuid = tintMask != null ? AmplitudeGuid(tintMask) : \"\",", baker);
            Assert.Contains("d.tintMask = string.IsNullOrEmpty(r.tintMaskGuid) ? new int[4] : ModelRegistry.ParseGuid(r.tintMaskGuid);", window);
            Assert.Contains("clone.tintMask = new int[4];", window);                    // a clone owns no mask until its own bake

            Assert.Contains("\"skel\", \"atlas\", \"tintMask\",", parse);                 // the key whitelist
            Assert.Contains("var tmk = m[\"tintMask\"];", parse);                         // the Newtonsoft read
            Assert.Contains("Regex.Matches(text, \"\\\"tintMask\\\"", parse);              // the regex fallback
            Assert.Contains("OurBindingsDrifted(mat, e.tex, e.tintMask)", paint);       // the model's paint checks against ITS mask
            Assert.Contains("ExpectedColorMaskFor(e.tintMask)); ApplyTintBindings(mat, e.tintMask);", paint);
        }

        [Theory]
        [InlineData(2048, 1024)]
        [InlineData(1024, 512)]
        [InlineData(512, 256)]
        [InlineData(100, 48)]    // 50, down to a multiple of 4
        [InlineData(8, 4)]
        [InlineData(6, 4)]       // never under 4
        [InlineData(1, 4)]
        public void TheMaskIsHalfTheAtlasInMultiplesOfFour(int atlasSide, int maskSide) => Assert.Equal(maskSide, M.MaskSide(atlasSide));
    }
}
