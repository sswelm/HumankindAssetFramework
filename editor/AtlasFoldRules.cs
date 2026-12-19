// AtlasFoldRules.cs (HAF editor) - where a texture coordinate lands in its atlas cell when the picture is not tiled.
//
// WHY. A model's picture repeats: a viewer draws coordinate 3.25 where it draws 0.25. An atlas cell does not repeat,
// so the static bake folds every coordinate into the cell. It folded each VERTEX on its own (u - floor(u)), and that
// goes wrong wherever a face touches a tile edge:
//
//   - a face mapped across the whole picture, 0 to 1 exactly: the corners at 1 fold to 0, and so do the corners at
//     0. The face is left with one row or column of the picture (2026-12-19, the Cog's windows: every window drew
//     the dark frame at the picture's edge and nothing else);
//   - a face whose mapping runs a hair past the edge, 2.008 to 3.007: the corners land at 0.008 and 0.007, and the
//     face shows one column of the picture drawn out over its whole surface (the same ship's stern panel: a carpet
//     picture drawn as cream stripes, its border column).
//
// A face is drawn from its three corners together, so the fold has to take the SAME number of whole tiles off all
// three. Which number: the tile that holds the middle of the face's run. A face inside one tile keeps exactly the
// coordinates the vertex fold gave it; a face that ends on a tile edge keeps that edge at the far side of the cell
// instead of the near side; a face that crosses an edge is held at the cell's border past it (a cell cannot wrap) and
// is otherwise in place. One vertex can then need two places - the last face of one repeat and the first of the next
// meet at it - so the bake keeps a corner per (vertex, tiles taken off): Corner is that key.
//
// No Unity in this file: the tests run it.

using System;
using System.Collections.Generic;

public static class AtlasFoldRules
{
    /// <summary>The whole tiles to take off a triangle's three coordinates along one axis: the tile its run's middle
    /// lies in. A coordinate that is not a number folds by nothing.</summary>
    public static double Tile(float a, float b, float c)
    {
        double lo = Math.Min(a, Math.Min(b, c)), hi = Math.Max(a, Math.Max(b, c));
        double tile = Math.Floor(lo + (hi - lo) * 0.5);
        return double.IsNaN(tile) || double.IsInfinity(tile) ? 0.0 : tile;
    }

    /// <summary>A coordinate's place in its cell, 0..1, once `tile` whole tiles are taken off. Past the cell's border
    /// it is held at the border; a coordinate that is not a number goes to 0.</summary>
    public static float Place(float u, double tile)
    {
        double place = u - tile;
        return place > 0.0 ? (place < 1.0 ? (float)place : 1f) : 0f;
    }

    /// <summary>The corners one material's faces are written with. `uv`: two per vertex, or null for a mesh without
    /// a mapping. `triangles`: three vertex numbers per face. `foldU` / `foldV`: is that axis folded face by face (not
    /// on a tiled axis, a flat colour, or a mapping carried whole). Fills `corners` in the order the faces first use
    /// them and returns, per entry of `triangles`, its corner's number in that list. Indices left over after the
    /// last whole face are written as they are.</summary>
    public static int[] Corners(float[] uv, int[] triangles, bool foldU, bool foldV, List<Corner> corners)
    {
        if (triangles == null) throw new ArgumentNullException(nameof(triangles));
        if (corners == null) throw new ArgumentNullException(nameof(corners));
        corners.Clear();
        var written = new Dictionary<Corner, int>();
        var cornerOf = new int[triangles.Length];
        int whole = triangles.Length - triangles.Length % 3;
        for (int t = 0; t < triangles.Length; t += 3)
        {
            double tileU = 0.0, tileV = 0.0;
            if (uv != null && t < whole)
            {
                int a = triangles[t] * 2, b = triangles[t + 1] * 2, c = triangles[t + 2] * 2;
                if (foldU) tileU = Tile(uv[a], uv[b], uv[c]);
                if (foldV) tileV = Tile(uv[a + 1], uv[b + 1], uv[c + 1]);
            }
            for (int k = t; k < t + 3 && k < triangles.Length; k++)
            {
                var corner = new Corner(triangles[k], tileU, tileV);
                if (!written.TryGetValue(corner, out int number)) { number = corners.Count; written[corner] = number; corners.Add(corner); }
                cornerOf[k] = number;
            }
        }
        return cornerOf;
    }

    /// <summary>One corner the bake writes: a source vertex and the tiles taken off it along each axis. Two faces
    /// share the written corner only when they share all three.</summary>
    public readonly struct Corner : IEquatable<Corner>
    {
        public readonly int Vertex;
        public readonly double TileU, TileV;
        public Corner(int vertex, double tileU, double tileV) { Vertex = vertex; TileU = tileU; TileV = tileV; }
        public bool Equals(Corner other) => Vertex == other.Vertex && TileU == other.TileU && TileV == other.TileV;
        public override bool Equals(object obj) => obj is Corner other && Equals(other);
        public override int GetHashCode() => unchecked((Vertex * 397) ^ (TileU.GetHashCode() * 31) ^ TileV.GetHashCode());
    }
}
