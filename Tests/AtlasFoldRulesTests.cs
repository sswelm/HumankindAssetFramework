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
        Assert.Equal(0.0, AtlasFoldRules.Tile(float.NaN, 0.5f, 0.6f));
        Assert.Equal(0.0, AtlasFoldRules.Tile(float.PositiveInfinity, 0.5f, 0.6f));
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
    }
}
