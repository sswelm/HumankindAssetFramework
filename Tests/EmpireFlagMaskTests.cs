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

        // A Banner bone triggers tint with the box clear, so only accept the raw name and prefixes the slimmer emits.
        [Theory]
        [InlineData("Banner", true)]
        [InlineData("b013_Banner", true)]
        [InlineData("A003_Banner", true)]
        [InlineData("A005_b013_Banner", true)]
        [InlineData("Tactical_Banner", false)]
        [InlineData("b013_Tactical_Banner", false)]
        [InlineData("b12_Banner", false)]
        [InlineData("Bannerpole", false)]
        [InlineData("MyBanner", false)]
        [InlineData("banner", false)]
        [InlineData("Flag", false)]
        [InlineData("", false)]
        [InlineData(null, false)]
        public void OnlyTheRigsBannerBoneIsABannerBone(string name, bool yes)
        {
            Assert.Equal(yes, M.IsBannerBone(name));
            Assert.Equal(yes, M.IsTintBone(name, flags: false));           // a banner always
            Assert.Equal(yes || M.IsFlagBone(name), M.IsTintBone(name, flags: true));   // a flag under the box
        }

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

        [Theory]
        // every vertex pinned to one point (what the bake does for a flat-colour material): the texels a FILTERED sample
        // at that point reads - two along an axis, one when the point is on a texel's centre
        [InlineData(2.4, 4.8, "1,4 2,4 1,5 2,5")]     // between centres on both axes
        [InlineData(2.5, 4.5, "2,4")]                 // on a texel's centre: that texel alone
        [InlineData(4.0, 4.0, "3,3 4,3 3,4 4,4")]     // a swatch cell's centre is the corner four texels share
        [InlineData(2.5, 4.0, "2,3 2,4")]
        public void AFlatSwatchFlagMarksTheTexelsAFilteredSampleReads(double x, double y, string texels)
        {
            var cov = new byte[64];
            var uv = new[] { (float)(x / 8), (float)(y / 8), (float)(x / 8), (float)(y / 8), (float)(x / 8), (float)(y / 8) };
            M.Rasterize(uv, new[] { 0, 1, 2 }, new[] { true, true, true }, 8, 8, cov);
            var marked = Enumerable.Range(0, 64).Where(i => cov[i] != 0).Select(i => (i % 8) + "," + (i / 8));
            Assert.Equal(texels.Split(' ').OrderBy(t => t), marked.OrderBy(t => t));
            Assert.All(cov, v => Assert.True(v == 0 || v == M.Flag));
        }

        [Theory]
        [InlineData(10)]
        [InlineData(11)]
        public void AFlatSwatchFlagOfAnAnimatedBakeReadsAFullMaskAtItsPoint(int left)
        {
            // The animated bake's coverage is by FACE. A flat-colour flag's faces all sit on the centre of its 8 x 8 cell,
            // and another flat-colour part sits on the centre of the next cell. Marking only the texel under the point
            // gave a mask the sampler read at a quarter when the cell began on an even texel.
            const int side = 64, cell = 8, bottom = 20;
            var cov = new byte[side * side];
            void Point(double px, double py, bool flag)
            {
                var uv = new[] { (float)(px / side), (float)(py / side), (float)(px / side), (float)(py / side), (float)(px / side), (float)(py / side) };
                M.Rasterize(uv, new[] { 0, 1, 2 }, new[] { flag, flag, flag }, side, side, cov);
            }
            double fx = left + cell / 2.0, fy = bottom + cell / 2.0, ox = left + cell + 2 + cell / 2.0;
            Point(fx, fy, true);
            Point(ox, fy, false);
            var mask = M.HalfMask(cov, side, side);
            double Read(double x, double y)
            {
                double mx = x / 2 - 0.5, my = y / 2 - 0.5;
                int x0 = (int)Math.Floor(mx), y0 = (int)Math.Floor(my); double ax = mx - x0, ay = my - y0;
                double At(int ix, int iy) => mask[ix + iy * (side / 2)] / 255.0;
                return (At(x0, y0) * (1 - ax) + At(x0 + 1, y0) * ax) * (1 - ay) + (At(x0, y0 + 1) * (1 - ax) + At(x0 + 1, y0 + 1) * ax) * ay;
            }
            Assert.Equal(1.0, Read(fx, fy));
            Assert.Equal(0.0, Read(ox, fy));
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

        // A BANNER IS PLAIN (2026-12-27, the Motor Torpedo Boat's ensign seen through the owner's colour). `cov` is the raster
        // of everything tinted, `banner` the same raster with only the banners as its Flag.
        [Fact]
        public void ThePlainSetIsTheBannersTexelsAmongThePaleOnes()
        {
            // row of 10: a tinted flag on 1..2, a banner on 4..5, a banner texel shared with another part on 7, a part on 8
            var cov = new byte[] { 0, M.Flag, M.Flag, 0, M.Flag, M.Flag, 0, M.Flag | M.Other, M.Other, 0 };
            var banner = new byte[] { 0, M.Other, M.Other, 0, M.Flag, M.Flag, 0, M.Flag | M.Other, M.Other, 0 };
            var pale = M.PaleSet(cov, 10, 1, 0, out _, out _);
            var plain = M.PlainSet(cov, banner, pale, 10, 1, 0);
            // the banner's own texels and no other: not the flag's (pale, a trace of its picture kept), not the shared one
            // (never tinted, so never repainted)
            Assert.Equal(new[] { false, false, false, false, true, true, false, false, false, false }, plain);
            Assert.Equal(255, M.Plain);
        }

        [Fact]
        public void ThePlainSetGrowsIntoTheBannersGutterAndNotIntoAFlag()
        {
            // flag 0..1, gutter 2..3, banner 4, gutter 5..6, another part 7
            var cov = new byte[] { M.Flag, M.Flag, 0, 0, M.Flag, 0, 0, M.Other };
            var banner = new byte[] { M.Other, M.Other, 0, 0, M.Flag, 0, 0, M.Other };
            var pale = M.PaleSet(cov, 8, 1, 1, out _, out _);
            Assert.Equal(new[] { true, true, true, true, true, true, false, false }, pale);
            // one texel each way from the banner: 3 and 5. Texel 2 is the FLAG's gutter (pale, not plain); the flag itself
            // stays pale however far the banner's gutter grows
            Assert.Equal(new[] { false, false, false, true, true, true, false, false }, M.PlainSet(cov, banner, pale, 8, 1, 1));
            Assert.Equal(new[] { false, false, true, true, true, true, false, false }, M.PlainSet(cov, banner, pale, 8, 1, 5));
        }

        [Fact]
        public void ATexelABannerAndATintedFlagShareIsPlain()
        {
            // the box ticked, the banner and the flag on one texel (2): tinted for both, and the banner's rule is the strict one
            var cov = new byte[] { 0, M.Flag, M.Flag, M.Flag, 0 };
            var banner = new byte[] { 0, M.Other, M.Flag | M.Other, M.Flag, 0 };
            var pale = M.PaleSet(cov, 5, 1, 0, out _, out _);
            Assert.Equal(new[] { false, false, true, true, false }, M.PlainSet(cov, banner, pale, 5, 1, 0));
        }

        [Fact]
        public void ThePlainSetsGutterGoesRoundTheAtlasEdgeAsTheSamplerDoes()
        {
            // a banner on the last column of a 6 x 1 atlas: its gutter is column 4 and, round the edge, column 0
            var cov = new byte[] { 0, 0, M.Other, 0, 0, M.Flag };
            var pale = M.PaleSet(cov, 6, 1, 1, out _, out _);
            Assert.Equal(new[] { true, false, false, false, true, true }, pale);
            Assert.Equal(new[] { true, false, false, false, true, true }, M.PlainSet(cov, cov, pale, 6, 1, 1));
            // and upwards round the top edge: a banner on the top row of a 1 x 4 column reaches row 0
            var column = new byte[] { 0, 0, 0, M.Flag };
            var paleColumn = M.PaleSet(column, 1, 4, 1, out _, out _);
            Assert.Equal(new[] { true, false, true, true }, M.PlainSet(column, column, paleColumn, 1, 4, 1));
        }

        [Fact]
        public void ATintedTexelIsWrittenPlainForABannerAndPaleForAFlag()
        {
            // the bake's one write (EmpireFlagBake.Bake asks TintBase): a banner's texel is white whatever it held, a flag's
            // the pale grey of its own colour
            Assert.Equal(255, M.TintBase(200, 20, 20, true));
            Assert.Equal(255, M.TintBase(0, 0, 0, true));
            Assert.Equal(M.Pale(200, 20, 20), M.TintBase(200, 20, 20, false));
            Assert.Equal(M.Pale(0, 0, 0), M.TintBase(0, 0, 0, false));
            Assert.True(M.TintBase(200, 20, 20, false) < 255);
            // and the bake asks it, with the banners' own raster: the lines a wrong or missing call would pass every unit test
            var dir = new System.IO.DirectoryInfo(AppContext.BaseDirectory);
            while (dir != null && !System.IO.File.Exists(System.IO.Path.Combine(dir.FullName, "editor", "EmpireFlagBake.cs"))) dir = dir.Parent;
            Assert.NotNull(dir);
            string bake = System.IO.File.ReadAllText(System.IO.Path.Combine(dir.FullName, "editor", "EmpireFlagBake.cs"));
            Assert.Contains("byte grey = EmpireFlagMask.TintBase(pixel.r, pixel.g, pixel.b, plain[i]);", bake);
            Assert.Contains("pixels[i] = new Color32(grey, grey, grey, pixel.a);", bake);
            Assert.Contains("var plain = bannerCoverage != null ? EmpireFlagMask.PlainSet(coverage, bannerCoverage, pale, w, h, gutter) : new bool[pale.Length];", bake);
            Assert.Contains("if (!flags) bannersOf = (width, height, coverage) => coverage;", bake);
            Assert.Contains("(width, height, coverage) => anyBanner ? StaticBakeSteps.FlagCellCoverage(cells, bannerCell, width, height) : null,", bake);
        }

        [Fact]
        public void ThePlainSetOfAModelWithNoBannerIsEmptyAndItRefusesRastersOfAnotherSize()
        {
            var cov = new byte[] { 0, M.Flag, M.Flag, 0 };
            var pale = M.PaleSet(cov, 4, 1, 1, out _, out _);
            Assert.All(M.PlainSet(cov, new byte[] { 0, M.Other, M.Other, 0 }, pale, 4, 1, 2), p => Assert.False(p));
            Assert.Throws<ArgumentException>(() => M.PlainSet(cov, new byte[3], pale, 4, 1, 1));
            Assert.Throws<ArgumentException>(() => M.PlainSet(cov, new byte[4], new bool[5], 4, 1, 1));
            Assert.Throws<ArgumentNullException>(() => M.PlainSet(cov, null, pale, 4, 1, 1));
        }

        [Fact]
        public void TheHalfMaskIsOnWhereABlockHoldsFlagAndNoOtherPart()
        {
            // 4 x 2 raster = two blocks of 2 x 2. Left: one flag texel, three unused. Right: one flag texel, one other part.
            var cov = new byte[] { M.Flag, 0, M.Flag, M.Other,
                                   0,      0, 0,      0 };
            // Column 3 is also in the left block's bilinear footprint across the repeat seam.
            Assert.Equal(new byte[] { 0, 0 }, M.HalfMask(cov, 4, 2));
        }

        [Fact]
        public void ABlockWithASharedTexelStaysOff()
        {
            // one flag texel beside a texel the flag SHARES with another part: the shared texel is that part's too
            var cov = new byte[] { M.Flag, M.Flag | M.Other, 0, 0 };
            Assert.Equal(new byte[] { 0 }, M.HalfMask(cov, 2, 2));
        }

        [Theory]
        [InlineData(2, 0)]
        [InlineData(3, 255)]
        [InlineData(7, 0)]
        public void TheHalfMaskGuardsTheBilinearFootprint(int otherColumn, byte flagWeight)
        {
            var cov = new byte[8 * 2];
            cov[0] = M.Flag;
            cov[otherColumn] = M.Other;
            Assert.Equal(new byte[] { flagWeight, 0, 0, 0 }, M.HalfMask(cov, 8, 2));
        }

        [Fact]
        public void TheHalfMaskRefusesAnOddRaster()
        {
            Assert.Throws<ArgumentException>(() => M.HalfMask(new byte[6], 3, 2));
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

        // The wiring from the Model Factory through the baked assets to the plugin's registry and paint sites.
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

            int resize = baker.IndexOf("atlas = ResizeAtlas(atlas, cfg.atlasMaxDim);", StringComparison.Ordinal);
            int flag = baker.IndexOf("Texture2D tintMask = atlas != null ? EmpireFlagBake.Apply(fbxGo, atlas, name, cfg.empireFlags) : null;", StringComparison.Ordinal);
            int finalize = baker.IndexOf("FinalizeAtlas(atlas, name);", StringComparison.Ordinal);
            Assert.True(resize >= 0 && flag > resize && finalize > flag, "the flag bake uses the final resolution before compression");
            Assert.Contains("\"_TintMask.asset\" };", baker);                             // swept with the other outputs: a re-bake with the box cleared leaves none
            Assert.Contains("string tintMaskGuid = tintMask != null ? AmplitudeGuid(tintMask) : \"\";", baker);
            Assert.Contains("tintMaskGuid = tintMaskGuid,", baker);
            Assert.Contains("d.tintMask = string.IsNullOrEmpty(r.tintMaskGuid) ? new int[4] : ModelRegistry.ParseGuid(r.tintMaskGuid);", window);
            Assert.Contains("clone.tintMask = new int[4];", window);                    // a clone owns no mask until its own bake

            Assert.Contains("\"skel\", \"atlas\", \"tintMask\",", parse);                 // keys kept out of the generic field binder
            Assert.Contains("var tmk = m[\"tintMask\"];", parse);                         // the Newtonsoft read
            Assert.Contains("Regex.Matches(text, \"\\\"tintMask\\\"", parse);              // the regex fallback
            Assert.Contains("OurBindingsDrifted(mat, e.tex, e.flagMaskTex)", paint);       // the model's paint checks against ITS mask
            Assert.Contains("ExpectedColorMask(mat, e.flagMaskTex)", paint);
            Assert.Contains("ApplyTintBindings(mat, e.flagMaskTex);", paint);
        }

        // ---- the static bake: whole atlas cells (CellCoverage) ----

        [Fact]
        public void ACellIsItsMaterials_ThePaddingIsNobodys()
        {
            // 16 x 2: the flag's cell on texels 0..5, two texels of padding, another material on 8..15.
            var cov = M.CellCoverage(new[] { 0f, 0f, 6 / 16f, 1f, 8 / 16f, 0f, 8 / 16f, 1f }, new[] { true, false }, 16, 2);
            Assert.Equal("1111110022222222/1111110022222222", Rows(cov, 16, 2));
        }

        [Fact]
        public void ACellOffTheTexelGrid_GivesTheFlagWholeTexelsOnly_AndAnotherPartEveryTexelItTouches()
        {
            // An atlas resized after packing: the flag's cell spans 2.5..5.5, the next one 5.5..8.5 (of 12 texels).
            var cov = M.CellCoverage(new[] { 2.5f / 12, 0f, 3f / 12, 1f, 5.5f / 12, 0f, 3f / 12, 1f }, new[] { true, false }, 12, 1);
            Assert.Equal("000112222000", Rows(cov, 12, 1));          // texel 2 is nobody's (the flag covers half of it); texel 5, half each, is the other part's
        }

        [Theory]
        [InlineData(4096, 1234, 8)]
        [InlineData(4096, 4088, 8)]       // the last cell of the row
        [InlineData(2048, 1, 1021)]
        [InlineData(8192, 8191, 1)]
        public void APackedCellsFloatFractionIsItsWholeTexels(int side, int left, int width)
        {
            // The packer's rectangle is whole texels written as float fractions: neither edge may lose or gain a texel.
            var cov = M.CellCoverage(new[] { left / (float)side, 0f, width / (float)side, 1f }, new[] { true }, side, 1);
            Assert.Equal(width, cov.Count(c => c == M.Flag));
            Assert.Equal(M.Flag, cov[left]);
            Assert.Equal(M.Flag, cov[left + width - 1]);
            var other = M.CellCoverage(new[] { left / (float)side, 0f, width / (float)side, 1f }, new[] { false }, side, 1);
            Assert.Equal(width, other.Count(c => c == M.Other));
        }

        [Theory]
        [InlineData(10)]      // the cell starts on an even texel
        [InlineData(11)]      // and on an odd one: its edge blocks straddle the padding
        public void AFlatColourFlagCellIsTintedWhole_AndItsNeighbourNotAtAll(int left)
        {
            // The frigate's case: the flag's material is a flat colour, so its cell is an 8 x 8 swatch and every flag vertex
            // samples the cell's CENTRE. Another material's cell lies two texels of padding to each side.
            const int side = 64, cell = 8, bottom = 20;
            float F(int v) => v / (float)side;
            var cells = new[] { F(left), F(bottom), F(cell), F(cell),
                                F(left - 2 - cell), F(bottom), F(cell), F(cell),
                                F(left + cell + 2), F(bottom), F(cell), F(cell) };
            var cov = M.CellCoverage(cells, new[] { true, false, false }, side, side);
            var mask = M.HalfMask(cov, side, side);

            // a bilinear read of the half-size mask at an atlas position: the mask texels it blends with a weight above zero
            bool AllOn(double x, double y, bool expected)
            {
                double mx = x / 2 - 0.5, my = y / 2 - 0.5;
                int x0 = (int)Math.Floor(mx), y0 = (int)Math.Floor(my);
                for (int dy = 0; dy <= (my > y0 ? 1 : 0); dy++)
                    for (int dx = 0; dx <= (mx > x0 ? 1 : 0); dx++)
                        if ((mask[x0 + dx + (y0 + dy) * (side / 2)] != 0) != expected) return false;
                return true;
            }
            Assert.True(AllOn(left + cell / 2.0, bottom + cell / 2.0, true), "the cell's centre reads a full mask");
            // From one texel inside its edge the cell reads a full mask. AT the edge it may read half: there the mask texel
            // over the padding is also what the neighbour's edge reads, and the neighbour comes first.
            for (double y = bottom + 1; y <= bottom + cell - 1; y += 0.25)
                for (double x = left + 1; x <= left + cell - 1; x += 0.25)
                    Assert.True(AllOn(x, y, true), $"flag cell position {x},{y} reads a full mask");
            for (double y = bottom; y <= bottom + cell; y += 0.25)
                for (double x = 0; x <= cell; x += 0.25)
                {
                    Assert.True(AllOn(left - 2 - cell + x, y, false), "the cell to the left reads no mask");
                    Assert.True(AllOn(left + cell + 2 + x, y, false), "the cell to the right reads no mask");
                }

            // pale: the cell and ONE texel of the padding round it - the padding texel beside a neighbour stays as packed
            var pale = M.PaleSet(cov, side, side, 1, out int flagOnly, out int shared);
            Assert.Equal(cell * cell, flagOnly);
            Assert.Equal(0, shared);
            Assert.Equal((cell + 2) * (cell + 2) - 4, pale.Count(p => p));          // a ring of one, without its corners
            Assert.True(pale[left - 1 + bottom * side] && !pale[left - 2 + bottom * side]);
            Assert.True(pale[left + cell + bottom * side] && !pale[left + cell + 1 + bottom * side]);
        }

        [Fact]
        public void CellCoverageRefusesListsThatDoNotMatch()
        {
            Assert.Throws<ArgumentException>(() => M.CellCoverage(new float[7], new bool[2], 8, 8));
            Assert.Throws<ArgumentException>(() => M.CellCoverage(new float[8], new bool[2], 0, 8));
            Assert.Throws<ArgumentNullException>(() => M.CellCoverage(null, new bool[2], 8, 8));
        }

        [Theory]
        [InlineData(2048, 1024)]
        [InlineData(1024, 512)]
        [InlineData(512, 256)]
        [InlineData(100, 50)]
        [InlineData(8, 4)]
        [InlineData(7, 3)]
        [InlineData(1, 1)]
        public void TheMaskIsHalfTheAtlas(int atlasSide, int maskSide) => Assert.Equal(maskSide, M.MaskSide(atlasSide));
    }
}
