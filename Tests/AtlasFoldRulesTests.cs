using System;
using System.Collections.Generic;
using System.IO;
using Xunit;

public class AtlasFoldRulesTests
{
    // what the bake did before: each vertex folded on its own
    static float VertexFold(float u) => u - (float)Math.Floor(u);

    static float[] Places(float[] uv, int[] triangles, bool foldU, bool foldV, out int[] cornerOf, out List<AtlasFoldRules.Corner> corners)
    {
        corners = new List<AtlasFoldRules.Corner>();
        cornerOf = AtlasFoldRules.Corners(uv, triangles, foldU, foldV, corners);
        var places = new float[corners.Count * 2];
        for (int i = 0; i < corners.Count; i++)
        {
            places[2 * i] = AtlasFoldRules.Place(uv[corners[i].Vertex * 2], corners[i].TileU);
            places[2 * i + 1] = AtlasFoldRules.Place(uv[corners[i].Vertex * 2 + 1], corners[i].TileV);
        }
        return places;
    }

    [Fact]
    public void A_face_inside_one_tile_keeps_the_vertex_folds_coordinates_to_the_bit()
    {
        var random = new Random(20261219);
        for (int n = 0; n < 20000; n++)
        {
            int tile = random.Next(-30, 30);
            float a = tile + (float)random.NextDouble() * 0.999f, b = tile + (float)random.NextDouble() * 0.999f, c = tile + (float)random.NextDouble() * 0.999f;
            if (Math.Floor(a) != tile || Math.Floor(b) != tile || Math.Floor(c) != tile) continue;   // rounding put it on the next tile's edge
            double taken = AtlasFoldRules.Tile(a, b, c);
            Assert.Equal(tile, taken);
            foreach (float u in new[] { a, b, c })
                Assert.Equal(BitConverter.ToInt32(BitConverter.GetBytes(VertexFold(u)), 0), BitConverter.ToInt32(BitConverter.GetBytes(AtlasFoldRules.Place(u, taken)), 0));
        }
    }

    [Fact]
    public void A_face_mapped_across_the_whole_picture_keeps_both_edges()
    {
        // the Cog's window: a quad mapped 2..3 by -1..0, as the extraction leaves it. Every corner used to fold to 0.
        float[] uv = { 2f, -1f, 3f, -1f, 3f, 0f, 2f, 0f };
        int[] triangles = { 0, 1, 2, 0, 2, 3 };
        foreach (float u in uv) Assert.Equal(0f, VertexFold(u));
        float[] places = Places(uv, triangles, true, true, out int[] cornerOf, out var corners);
        Assert.Equal(4, corners.Count);                                   // nothing is written twice
        Assert.Equal(new[] { 0, 1, 2, 0, 2, 3 }, cornerOf);
        Assert.Equal(new[] { 0f, 0f, 1f, 0f, 1f, 1f, 0f, 1f }, places);
    }

    [Fact]
    public void A_face_running_a_hair_past_the_tile_edge_stays_a_face()
    {
        // the Cog's stern panel: 2.008..3.007 along U. Folded per vertex the two ends lay 0.001 apart.
        float[] uv = { 2.008f, -0.6f, 3.007f, -0.6f, 3.007f, -0.4f, 2.008f, -0.4f };
        Assert.True(Math.Abs(VertexFold(3.007f) - VertexFold(2.008f)) < 0.002f);
        float[] places = Places(uv, new[] { 0, 1, 2, 0, 2, 3 }, true, true, out _, out var corners);
        Assert.Equal(4, corners.Count);
        Assert.Equal(VertexFold(2.008f), places[0]);                      // the near end is where it was
        Assert.Equal(1f, places[2]);                                      // the far end is held at the cell's border
        Assert.Equal(1f, places[4]);
        Assert.Equal(VertexFold(-0.6f), places[1]);
        Assert.Equal(VertexFold(-0.4f), places[5]);
    }

    [Fact]
    public void A_vertex_between_two_repeats_is_written_once_for_each()
    {
        // two faces side by side, 1.5..2 and 2..2.5: the picture's right half, then its left half
        float[] uv = { 1.5f, 0.2f, 2f, 0.2f, 2f, 0.8f, 1.5f, 0.8f, 2.5f, 0.2f, 2.5f, 0.8f };
        int[] triangles = { 0, 1, 2, 0, 2, 3, 1, 4, 5, 1, 5, 2 };
        float[] places = Places(uv, triangles, true, true, out int[] cornerOf, out var corners);
        Assert.Equal(8, corners.Count);                                   // vertices 1 and 2 twice
        Assert.Equal(new[] { 0, 1, 2, 0, 2, 3, 4, 5, 6, 4, 6, 7 }, cornerOf);
        Assert.Equal(new[] { 0.5f, 1f, 1f, 0.5f }, new[] { places[0], places[2], places[4], places[6] });       // first face: 0.5..1
        Assert.Equal(new[] { 0f, 0.5f, 0.5f, 0f }, new[] { places[8], places[10], places[12], places[14] });     // second: 0..0.5
        Assert.Equal(new[] { 1, 4, 5, 2 }, new[] { corners[4].Vertex, corners[5].Vertex, corners[6].Vertex, corners[7].Vertex });
    }

    [Fact]
    public void A_face_crossing_a_tile_edge_is_held_at_the_border_on_the_side_of_its_middle()
    {
        Assert.Equal(2.0, AtlasFoldRules.Tile(2.4f, 3.4f, 2.4f));         // middle 2.9
        Assert.Equal(1f, AtlasFoldRules.Place(3.4f, 2.0));
        Assert.Equal(3.0, AtlasFoldRules.Tile(2.9f, 3.3f, 3.3f));         // middle 3.1
        Assert.Equal(0f, AtlasFoldRules.Place(2.9f, 3.0));
        Assert.Equal(-1.0, AtlasFoldRules.Tile(-0.25f, -0.5f, -0.75f));
        Assert.Equal(0.75f, AtlasFoldRules.Place(-0.25f, -1.0));
        Assert.Equal(3.0, AtlasFoldRules.Tile(3f, 3f, 3f));                // a strip lying ON the edge: the tile it starts
        Assert.Equal(0f, AtlasFoldRules.Place(3f, 3.0));
    }

    [Fact]
    public void Every_corner_of_the_face_counts_and_the_middle_is_the_runs_not_the_corners()
    {
        Assert.Equal(1.0, AtlasFoldRules.Tile(0.9f, 0.95f, 1.3f));        // the third corner moves the middle to 1.1
        Assert.Equal(1.0, AtlasFoldRules.Tile(1.3f, 0.9f, 0.95f));
        Assert.Equal(1.0, AtlasFoldRules.Tile(0.95f, 1.3f, 0.9f));
        Assert.Equal(0.0, AtlasFoldRules.Tile(0.6f, 1.3f, 1.3f));         // run 0.6..1.3, middle 0.95; the corners' mean is 1.07
        Assert.Equal(1.0, AtlasFoldRules.Tile(0.8f, 0.8f, 1.3f));         // middle 1.05; the corners' mean is 0.97
    }

    [Fact]
    public void A_vertex_between_two_repeats_along_V_is_written_once_for_each()
    {
        // the same two faces as along U, turned: 1.5..2 and 2..2.5 along V
        float[] uv = { 0.2f, 1.5f, 0.2f, 2f, 0.8f, 2f, 0.8f, 1.5f, 0.2f, 2.5f, 0.8f, 2.5f };
        int[] triangles = { 0, 1, 2, 0, 2, 3, 1, 4, 5, 1, 5, 2 };
        float[] places = Places(uv, triangles, true, true, out int[] cornerOf, out var corners);
        Assert.Equal(8, corners.Count);
        Assert.Equal(new[] { 0, 1, 2, 0, 2, 3, 4, 5, 6, 4, 6, 7 }, cornerOf);
        Assert.Equal(new[] { 0.5f, 1f, 1f, 0.5f }, new[] { places[1], places[3], places[5], places[7] });
        Assert.Equal(new[] { 0f, 0.5f, 0.5f, 0f }, new[] { places[9], places[11], places[13], places[15] });
        // with V not folded nothing is written twice, whatever V does
        Assert.Equal(6, Places(uv, triangles, true, false, out _, out corners).Length / 2);
        foreach (var corner in corners) Assert.Equal(0.0, corner.TileV);
    }

    [Fact]
    public void Two_corners_are_one_only_when_vertex_and_both_tiles_agree()
    {
        var corner = new AtlasFoldRules.Corner(7, 2.0, -1.0);
        Assert.True(corner.Equals(new AtlasFoldRules.Corner(7, 2.0, -1.0)));
        Assert.Equal(corner.GetHashCode(), new AtlasFoldRules.Corner(7, 2.0, -1.0).GetHashCode());
        Assert.False(corner.Equals(new AtlasFoldRules.Corner(8, 2.0, -1.0)));
        Assert.False(corner.Equals(new AtlasFoldRules.Corner(7, 3.0, -1.0)));
        Assert.False(corner.Equals(new AtlasFoldRules.Corner(7, 2.0, 0.0)));
        Assert.False(corner.Equals((object)"corner"));
        Assert.True(corner.Equals((object)new AtlasFoldRules.Corner(7, 2.0, -1.0)));
    }

    [Fact]
    public void The_corners_of_one_vertex_are_named_as_one_point()
    {
        float[] uv = { 1.5f, 0.2f, 2f, 0.2f, 2f, 0.8f, 1.5f, 0.8f, 2.5f, 0.2f, 2.5f, 0.8f };
        var corners = new List<AtlasFoldRules.Corner>();
        AtlasFoldRules.Corners(uv, new[] { 0, 1, 2, 0, 2, 3, 1, 4, 5, 1, 5, 2 }, true, true, corners);
        // corners 4 and 7 are vertices 1 and 2 again: one point each with corners 1 and 2
        Assert.Equal(new[] { 0, 1, 2, 3, 1, 5, 6, 2 }, AtlasFoldRules.SeamOf(corners));
        AtlasFoldRules.Corners(uv, new[] { 0, 1, 2, 0, 2, 3 }, true, true, corners);
        Assert.Equal(new[] { 0, 1, 2, 3 }, AtlasFoldRules.SeamOf(corners));   // nothing written twice: every corner its own
        Assert.Throws<ArgumentNullException>(() => AtlasFoldRules.SeamOf(null));
    }

    [Fact]
    public void An_axis_is_folded_only_where_a_fold_is_what_places_it()
    {
        // mapped, flat, overwritten, measured, tiled, carried
        Assert.True(AtlasFoldRules.Folds(true, false, false, true, false, false));     // a picture, not tiled, not carried
        Assert.True(AtlasFoldRules.Folds(true, false, false, false, false, false));    // a face without a material's run
        Assert.True(AtlasFoldRules.Folds(true, false, false, false, true, true));      // not measured: tiled and carried say nothing
        Assert.False(AtlasFoldRules.Folds(false, false, false, true, false, false));   // no mapping
        Assert.False(AtlasFoldRules.Folds(true, true, false, true, false, false));     // a flat colour, pinned to the centre
        Assert.False(AtlasFoldRules.Folds(true, false, true, true, false, false));     // height-based UVs replace the mapping
        Assert.False(AtlasFoldRules.Folds(true, false, false, true, true, false));     // a tiled axis fills the cell with its run
        Assert.False(AtlasFoldRules.Folds(true, false, false, true, false, true));     // a flag's or page's mapping, carried whole
    }

    [Fact]
    public void An_axis_that_is_not_folded_takes_no_tiles_and_splits_nothing()
    {
        float[] uv = { 1.5f, 0.2f, 2f, 0.2f, 2f, 0.8f, 2.5f, 0.2f };
        int[] triangles = { 0, 1, 2, 1, 3, 2 };
        var corners = new List<AtlasFoldRules.Corner>();
        Assert.Equal(new[] { 0, 1, 2, 1, 3, 2 }, AtlasFoldRules.Corners(uv, triangles, false, true, corners));
        Assert.Equal(4, corners.Count);
        foreach (var corner in corners) { Assert.Equal(0.0, corner.TileU); Assert.Equal(0.0, corner.TileV); }
        Assert.Equal(new[] { 0, 1, 2, 1, 3, 2 }, AtlasFoldRules.Corners(null, triangles, true, true, corners));   // no mapping at all
        Assert.Equal(4, corners.Count);
        Assert.Equal(6, AtlasFoldRules.Corners(uv, triangles, true, true, corners).Length);
        Assert.Equal(6, corners.Count);                                   // folded along U, vertices 1 and 2 are written twice
    }

    [Fact]
    public void Corners_come_in_the_order_the_faces_first_use_them()
    {
        // the bake's vertex order when nothing is split: first use, as its remap table gave it
        float[] uv = { 0.1f, 0.1f, 0.2f, 0.1f, 0.2f, 0.2f, 0.1f, 0.2f, 0.3f, 0.3f };
        var corners = new List<AtlasFoldRules.Corner>();
        Assert.Equal(new[] { 0, 1, 2, 2, 3, 1, 0, 4 }, AtlasFoldRules.Corners(uv, new[] { 4, 2, 0, 0, 3, 2, 4, 1 }, true, true, corners));
        Assert.Equal(new[] { 4, 2, 0, 3, 1 }, corners.ConvertAll(c => c.Vertex).ToArray());   // the two left over after the last whole face too
    }

    [Fact]
    public void A_coordinate_that_is_not_a_number_folds_by_nothing_and_lands_at_zero()
    {
        Assert.Equal(0.0, AtlasFoldRules.Tile(float.NaN, float.NaN, float.PositiveInfinity));
        // one bad corner has no say: the face's good corners stay where the vertex fold put them
        Assert.Equal(5.0, AtlasFoldRules.Tile(float.NaN, 5.3f, 5.6f));
        Assert.Equal(5.0, AtlasFoldRules.Tile(5.3f, float.PositiveInfinity, 5.6f));
        Assert.Equal(5.0, AtlasFoldRules.Tile(5.3f, 5.6f, float.NegativeInfinity));
        Assert.Equal(VertexFold(5.3f), AtlasFoldRules.Place(5.3f, 5.0));
        Assert.Equal(0f, AtlasFoldRules.Place(float.NaN, 0.0));
        Assert.Equal(1f, AtlasFoldRules.Place(float.PositiveInfinity, 0.0));
        Assert.Equal(0f, AtlasFoldRules.Place(float.NegativeInfinity, 0.0));
        Assert.Throws<ArgumentNullException>(() => AtlasFoldRules.Corners(null, null, true, true, new List<AtlasFoldRules.Corner>()));
        Assert.Throws<ArgumentNullException>(() => AtlasFoldRules.Corners(null, new int[0], true, true, null));
    }

    [Fact]
    public void The_static_bake_folds_face_by_face()
    {
        string dir = AppContext.BaseDirectory;
        for (int i = 0; i < 8 && !File.Exists(Path.Combine(dir, "editor", "UniversalBaker.cs")); i++) dir = Path.GetDirectoryName(dir);
        string baker = File.ReadAllText(Path.Combine(dir, "editor", "UniversalBaker.cs"));
        Assert.Contains("int[] cornerOf = AtlasFoldRules.Corners(uvFlat, tris, foldU, foldV, corners);", baker);
        Assert.Contains(": ts0 != null ? ts0.Cell(u, r, corner.TileU, corner.TileV)", baker);
        Assert.Contains("foreach (int number in cornerOf) cTris.Add(firstCorner + number);", baker);
        Assert.DoesNotContain("u.x -= Mathf.Floor(u.x)", baker);          // no vertex fold left in the static combine
        // which axes fold is the rule's decision, on the combine's own facts
        Assert.Contains("bool foldU = AtlasFoldRules.Folds(mUV, flat, cfg.heightUV, ts0 != null, ts0 != null && ts0.TiledU, carried && NationFlagCut.WithinOneTile(ts0.RawU0, ts0.RawU1));", baker);
        Assert.Contains("bool foldV = AtlasFoldRules.Folds(mUV, flat, cfg.heightUV, ts0 != null, ts0 != null && ts0.TiledV, carried && NationFlagCut.WithinOneTile(ts0.RawV0, ts0.RawV1));", baker);
        Assert.Contains("Vector2 inCell = flat ? new Vector2(r.x + r.width * 0.5f, r.y + r.height * 0.5f)", baker);
        Assert.Contains("bool carried = ts0 != null && ((nationHere && nationOwnMapping != null && nationOwnMapping[mi])", baker);
        Assert.Contains("float fu = TiledU ? Mathf.Clamp01((uv.x - U0) / SpanU) : AtlasFoldRules.Place(uv.x, tileU);", baker);
        Assert.Contains("float fv = TiledV ? Mathf.Clamp01((uv.y - V0) / SpanV) : AtlasFoldRules.Place(uv.y, tileV);", baker);
        Assert.Contains("cVerts.Add(local.MultiplyPoint3x4(v[oldI]));", baker);
    }

    [Fact]
    public void A_vertex_written_twice_keeps_one_normal()
    {
        string dir = AppContext.BaseDirectory;
        for (int i = 0; i < 8 && !File.Exists(Path.Combine(dir, "editor", "UniversalBaker.cs")); i++) dir = Path.GetDirectoryName(dir);
        string baker = File.ReadAllText(Path.Combine(dir, "editor", "UniversalBaker.cs"));
        Assert.Contains("foreach (int first in AtlasFoldRules.SeamOf(corners)) seamOf.Add(firstCorner + first);", baker);
        Assert.Contains("if (cfg.doubleSided) RecalculateNormalsAcrossSeams(mesh, seamOf);", baker);
        Assert.Contains("if (seamOf.Count == vn) for (int i = 0; i < vn; i++) seamOf.Add(vn + seamOf[i]);", baker);
        // the static bake's two smooth recalculations go across the seams; the faceted one has no shared vertex left
        int build = baker.IndexOf("// --- 3.4) winding fix (optional)", StringComparison.Ordinal), rig = baker.IndexOf("// --- 6) rig + bake skeleton", StringComparison.Ordinal);
        Assert.True(build > 0 && rig > build);
        string steps = baker.Substring(build, rig - build);
        Assert.Equal(2, steps.Split(new[] { "RecalculateNormalsAcrossSeams(mesh, seamOf);" }, StringSplitOptions.None).Length - 1);
        Assert.Equal(1, steps.Split(new[] { "mesh.RecalculateNormals();" }, StringSplitOptions.None).Length - 1);
        Assert.Contains("if (faceted) mesh.RecalculateNormals();", steps);
    }
}
