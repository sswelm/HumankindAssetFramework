using System;
using System.Collections.Generic;
using UnityEngine;
using Xunit;

// The static bake's steps that the review of 2026-12-20 found held only by searches of the source text
// (editor/StaticBakeSteps.cs): here they run as the bake runs them.
public class StaticBakeStepsTests
{
    [Fact]
    public void The_flag_cell_is_tinted_where_the_packer_put_it_counting_rows_from_the_bottom()
    {
        // The packer's rectangles (Texture2D.PackTextures, origin at the bottom left): the flag in the TOP left quarter,
        // the body in the bottom right. The raster is read like GetPixels32, row 0 at the bottom.
        var cells = new[] { new Rect(0f, 0.5f, 0.5f, 0.5f), new Rect(0.5f, 0f, 0.5f, 0.5f) };
        var coverage = StaticBakeSteps.FlagCellCoverage(cells, new[] { true, false }, 8, 8);
        for (int y = 0; y < 8; y++)
            for (int x = 0; x < 8; x++)
            {
                byte expected = x < 4 && y >= 4 ? EmpireFlagMask.Flag : x >= 4 && y < 4 ? EmpireFlagMask.Other : (byte)0;
                Assert.True(expected == coverage[y * 8 + x], $"texel ({x},{y}): {coverage[y * 8 + x]}, expected {expected}");
            }
    }

    [Fact]
    public void The_flag_cell_keeps_its_place_and_shape_on_an_atlas_that_is_not_square()
    {
        // a flag in a wide band near the top of a 16 x 8 atlas - half the width, a quarter of the height: columns 4 to 11,
        // rows 6 and 7. Width and height differ in texture space too, so a cell read on its side lands elsewhere.
        var cells = new[] { new Rect(0.25f, 0.75f, 0.5f, 0.25f) };
        var coverage = StaticBakeSteps.FlagCellCoverage(cells, new[] { true }, 16, 8);
        var flagged = new List<(int, int)>();
        for (int i = 0; i < coverage.Length; i++) if (coverage[i] == EmpireFlagMask.Flag) flagged.Add((i % 16, i / 16));
        Assert.Equal(16, flagged.Count);
        Assert.All(flagged, t => Assert.True(t.Item1 >= 4 && t.Item1 < 12 && t.Item2 >= 6, $"flag texel at {t}"));
    }

    [Fact]
    public void A_banner_cell_is_plain_and_the_tinted_flag_cell_beside_it_only_pale()
    {
        // The static bake's two rasters as EmpireFlagBake.ApplyCells asks for them (2026-12-27): three cells in a row of a
        // 12 x 4 atlas with a one-texel gap between them - a flag (columns 0..2), a banner (4..6), the body (8..10).
        var cells = new[] { new Rect(0f, 0f, 0.25f, 1f), new Rect(4f / 12f, 0f, 0.25f, 1f), new Rect(8f / 12f, 0f, 0.25f, 1f) };
        bool[] tinted = { true, true, false }, banner = { false, true, false };
        var coverage = StaticBakeSteps.FlagCellCoverage(cells, tinted, 12, 4);
        var banners = StaticBakeSteps.FlagCellCoverage(cells, banner, 12, 4);
        var pale = EmpireFlagMask.PaleSet(coverage, 12, 4, 1, out int flagOnly, out int shared);
        var plain = EmpireFlagMask.PlainSet(coverage, banners, pale, 12, 4, 1);
        Assert.Equal(24, flagOnly);
        Assert.Equal(0, shared);
        for (int y = 0; y < 4; y++)
            for (int x = 0; x < 12; x++)
            {
                // column 3 lies between the flag and the banner: pale for both, and the banner's white wins the tie;
                // column 7 is the banner's gutter; 11 is the flag's, round the atlas's edge; the body is neither
                bool expectedPale = x <= 7 || x == 11, expectedPlain = x >= 3 && x <= 7;
                Assert.True(expectedPale == pale[y * 12 + x], $"pale at ({x},{y}): {pale[y * 12 + x]}");
                Assert.True(expectedPlain == plain[y * 12 + x], $"plain at ({x},{y}): {plain[y * 12 + x]}");
            }
        // with no banner cell nothing is plain: a tinted flag keeps the trace of its picture
        Assert.All(EmpireFlagMask.PlainSet(coverage, StaticBakeSteps.FlagCellCoverage(cells, new bool[3], 12, 4), pale, 12, 4, 1), p => Assert.False(p));
    }

    // Two faces of a roof meeting at its ridge. The atlas fold wrote the ridge's two corners twice (render indices 3 and
    // 4 repeat 0 and 1), as it does where a face crosses a tile edge of its picture.
    static readonly Vector3[] Roof =
    {
        new Vector3(0, 0, 0), new Vector3(0, 0, 1), new Vector3(-1, -1, 0.5f),
        new Vector3(0, 0, 0), new Vector3(0, 0, 1), new Vector3(1, -1, 0.5f),
    };
    static readonly int[] RoofTriangles = { 0, 2, 1, 3, 4, 5 };
    static readonly int[] RoofSeams = { 0, 1, 2, 0, 1, 5 };

    // Unity's RecalculateNormals as far as these faces go: per render index, the sum of the normals of its faces, normalized.
    static Vector3[] FaceNormalsPerIndex(Vector3[] p, int[] triangles)
    {
        var n = new Vector3[p.Length];
        for (int t = 0; t < triangles.Length; t += 3)
        {
            Vector3 a = p[triangles[t]], b = p[triangles[t + 1]], c = p[triangles[t + 2]];
            var face = Vector3.Cross(b - a, c - a);
            n[triangles[t]] += face; n[triangles[t + 1]] += face; n[triangles[t + 2]] += face;
        }
        for (int i = 0; i < n.Length; i++) { float m = (float)Math.Sqrt(n[i].x * n[i].x + n[i].y * n[i].y + n[i].z * n[i].z); if (m > 0) n[i] = n[i] / m; }
        return n;
    }

    static void Near(Vector3 expected, Vector3 actual, string what)
    {
        Assert.True(Math.Abs(expected.x - actual.x) < 1e-5 && Math.Abs(expected.y - actual.y) < 1e-5 && Math.Abs(expected.z - actual.z) < 1e-5,
            $"{what}: ({actual.x}, {actual.y}, {actual.z}), expected ({expected.x}, {expected.y}, {expected.z})");
    }

    [Fact]
    public void Corners_the_fold_wrote_twice_get_one_smooth_normal_across_the_seam()
    {
        // the fixture creases without the join (the engine's normals over the faces as written): what the join is for
        var creased = FaceNormalsPerIndex(Roof, RoofTriangles);
        Assert.True(Math.Abs(creased[0].x - creased[3].x) > 1, "the fixture must crease without the join");
        int[] first = StaticBakeSteps.SeamFirsts(Roof, RoofSeams);
        Assert.Equal(new[] { 0, 1, 2, 0, 1, 5 }, first);
        var normals = StaticBakeSteps.NormalsAcrossSeams(RoofTriangles, first, joined => FaceNormalsPerIndex(Roof, joined));
        // the ridge: both sides of the seam the roof's smooth normal, straight up - not each face's own (a crease)
        foreach (int i in new[] { 0, 1, 3, 4 }) Near(new Vector3(0, 1, 0), normals[i], "ridge corner " + i);
        float h = (float)(1 / Math.Sqrt(2));
        Near(new Vector3(-h, h, 0), normals[2], "the left eave");
        Near(new Vector3(h, h, 0), normals[5], "the right eave");
    }

    [Fact]
    public void A_seam_joins_only_corners_at_the_same_place_and_none_means_no_join()
    {
        Assert.Null(StaticBakeSteps.SeamFirsts(Roof, new[] { 0, 1, 2, 3, 4, 5 }));   // every corner its own first
        Assert.Null(StaticBakeSteps.SeamFirsts(Roof, null));
        // index 5 named as a copy of 2: another place (the other eave), so not joined
        Assert.Null(StaticBakeSteps.SeamFirsts(Roof, new[] { 0, 1, 2, 3, 4, 2 }));
        // out of range is ignored
        Assert.Null(StaticBakeSteps.SeamFirsts(Roof, new[] { 0, 1, 2, -1, 9, 5 }));
        // a copy one hair off on any single axis is another place (a twin moved off its face, PartCoincidentTwins)
        var near = new[] { new Vector3(1, 2, 3), new Vector3(1.001f, 2, 3), new Vector3(1, 2.001f, 3), new Vector3(1, 2, 3.001f), new Vector3(1, 2, 3) };
        Assert.Null(StaticBakeSteps.SeamFirsts(near, new[] { 0, 0, 0, 0, 4 }));
        Assert.Equal(new[] { 0, 1, 2, 3, 0 }, StaticBakeSteps.SeamFirsts(near, new[] { 0, 0, 0, 0, 0 }));
    }
}
