// NationFlagCut.cs (HAF editor) - which faces of a baked mesh are its Flag part, and where a flag picture lies on them.
//
// WHY. A unit shows its owner's nation flag by drawing its Flag part with another picture (the plugin's
// UniversalInject.NationFlags.cs). For that the bake must ship the Flag part as a draw piece of its own, and a copy of
// it whose texture coordinates run 0..1 across a flag picture. The static bake packs every material into a cell of
// one atlas, and the Lab's Flag part has materials of its own by then (EmpireFlagGlb marks them), so:
//
//   - a face is a flag face when its three corners lie in the atlas cell of a flag material. Every material has a
//     cell to itself, so that is exact - and it survives every later step of the bake (the scale, the doubling, the
//     unweld), which move and copy vertices but never their texture coordinates;
//   - the picture coordinate of a corner is its place inside that cell: the model's own mapping of the flag, which
//     the bake carried into the cell. Stretched to the box of the corners in that cell, so a flag mapped onto a part
//     of a texture sheet still shows the whole picture - and cell by cell, so a ship with an ensign and a jack on
//     materials of their own shows the whole picture on each (measured on a frigate whose Flag part is a stern flag
//     and a pennant: stretched together, the pennant got the middle stripe of the tricolour and nothing else). The bake folds a coordinate into its tile (u - floor(u)), which
//     sends the far edge of a flag mapped exactly 0..1 back to the near edge; a flag's cell is therefore filled by
//     PlaceInTile instead, whenever the mapping lies in one tile (WithinOneTile);
//   - a flag whose corners all share one coordinate along an axis (a flat colour with no mapping) has no picture
//     coordinate of its own. It is given one by projection: height in the model is the picture's height, the
//     flag's longest horizontal run is the picture's width.
//
// No Unity in this file: the tests run it.

using System;

public static class NationFlagCut
{
    /// <summary>How far outside its cell a corner may lie and still count as inside: the bake computes a corner as
    /// cell origin + fraction * cell size in single precision.</summary>
    public const float CellSlack = 1e-6f;

    /// <summary>Below this extent of the corners' places in the cell, along an axis, the flag has no mapping of its own.</summary>
    public const float FlatExtent = 1e-4f;

    /// <summary>Does a material's whole run of one texture coordinate lie inside one tile, k..k+1? Then the flag's
    /// place in its cell can be carried without the bake's fold, which sends a coordinate of exactly k+1 - the far
    /// edge of a flag mapped 0..1 - to the near edge of the cell. A run that crosses a tile edge has no such place:
    /// the picture is projected instead.</summary>
    public static bool WithinOneTile(float rawMin, float rawMax) =>
        rawMax >= rawMin && rawMax - (float)Math.Floor(rawMin) <= 1f + CellSlack;

    /// <summary>The place, 0..1, of a coordinate in the tile its material's run starts in.</summary>
    public static float PlaceInTile(float u, float rawMin) => Clamp01(u - (float)Math.Floor(rawMin));

    /// <summary>The flag cell that holds all three corners of each triangle, or -1 for a face of the body.
    /// `uv`: two per vertex. `cells`: x, y, width, height per material. `flag`: which cells are a flag's.</summary>
    public static int[] Classify(float[] uv, int[] triangles, float[] cells, bool[] flag, out int flagTriangles)
    {
        if (uv == null) throw new ArgumentNullException(nameof(uv));
        if (triangles == null) throw new ArgumentNullException(nameof(triangles));
        if (cells == null || flag == null || cells.Length != flag.Length * 4) throw new ArgumentException("four numbers per cell, one flag mark per cell");
        int n = triangles.Length / 3;
        var cellOf = new int[n];
        flagTriangles = 0;
        for (int t = 0; t < n; t++)
        {
            cellOf[t] = -1;
            for (int c = 0; c < flag.Length; c++)
            {
                if (!flag[c]) continue;
                if (Inside(uv, triangles[t * 3], cells, c) && Inside(uv, triangles[t * 3 + 1], cells, c) && Inside(uv, triangles[t * 3 + 2], cells, c))
                { cellOf[t] = c; flagTriangles++; break; }
            }
        }
        return cellOf;
    }

    static bool Inside(float[] uv, int vertex, float[] cells, int c)
    {
        float u = uv[vertex * 2], v = uv[vertex * 2 + 1];
        float x = cells[c * 4], y = cells[c * 4 + 1], w = cells[c * 4 + 2], h = cells[c * 4 + 3];
        return u >= x - CellSlack && u <= x + w + CellSlack && v >= y - CellSlack && v <= y + h + CellSlack;
    }

    /// <summary>The picture coordinates of the vertices of the flag faces in cell `cell`, from their places in that
    /// cell, into `picture` (two per vertex; every other vertex is left alone). False when those faces have no
    /// mapping of their own along an axis: nothing usable was written and the caller projects them.</summary>
    public static bool PictureFromCells(float[] uv, int[] triangles, int[] cellOf, float[] cells, float[] picture, int cell)
    {
        float minU = float.PositiveInfinity, maxU = float.NegativeInfinity, minV = float.PositiveInfinity, maxV = float.NegativeInfinity;
        bool any = false;
        for (int t = 0; t < cellOf.Length; t++)
        {
            int c = cellOf[t]; if (c != cell || c < 0) continue;
            float x = cells[c * 4], y = cells[c * 4 + 1], w = cells[c * 4 + 2], h = cells[c * 4 + 3];
            if (!(w > 0f) || !(h > 0f)) return false;
            for (int k = 0; k < 3; k++)
            {
                int vi = triangles[t * 3 + k];
                float fu = Clamp01((uv[vi * 2] - x) / w), fv = Clamp01((uv[vi * 2 + 1] - y) / h);
                picture[vi * 2] = fu; picture[vi * 2 + 1] = fv;
                if (fu < minU) minU = fu; if (fu > maxU) maxU = fu;
                if (fv < minV) minV = fv; if (fv > maxV) maxV = fv;
                any = true;
            }
        }
        if (!any || maxU - minU < FlatExtent || maxV - minV < FlatExtent) return false;
        Stretch(triangles, cellOf, picture, cell, minU, maxU, minV, maxV);
        return true;
    }

    /// <summary>The picture coordinates of the vertices of the flag faces in cell `cell`, by projection.
    /// `positions`: three per vertex; `upAxis`: 0, 1 or 2. Height is the picture's height; the picture's width runs
    /// along those faces' longest horizontal direction, towards the larger coordinate of that direction's main axis.
    /// False for faces with no extent to project on (a single point, or a line).</summary>
    public static bool PictureFromProjection(float[] positions, int[] triangles, int[] cellOf, float[] picture, int upAxis, int cell)
    {
        if (upAxis < 0 || upAxis > 2) throw new ArgumentOutOfRangeException(nameof(upAxis));
        int a = (upAxis + 1) % 3, b = (upAxis + 2) % 3;
        // the horizontal direction of greatest spread: the main axis of the corners' covariance in the ground plane
        double sa = 0, sb = 0; long n = 0;
        for (int t = 0; t < cellOf.Length; t++)
        {
            if (cellOf[t] != cell || cell < 0) continue;
            for (int k = 0; k < 3; k++) { int vi = triangles[t * 3 + k]; sa += positions[vi * 3 + a]; sb += positions[vi * 3 + b]; n++; }
        }
        if (n == 0) return false;
        double ma = sa / n, mb = sb / n, caa = 0, cab = 0, cbb = 0;
        for (int t = 0; t < cellOf.Length; t++)
        {
            if (cellOf[t] != cell) continue;
            for (int k = 0; k < 3; k++)
            {
                int vi = triangles[t * 3 + k];
                double da = positions[vi * 3 + a] - ma, db = positions[vi * 3 + b] - mb;
                caa += da * da; cab += da * db; cbb += db * db;
            }
        }
        double angle = 0.5 * Math.Atan2(2 * cab, caa - cbb);
        double ua = Math.Cos(angle), ub = Math.Sin(angle);
        if (Math.Abs(ua) >= Math.Abs(ub) ? ua < 0 : ub < 0) { ua = -ua; ub = -ub; }   // one answer for one flag: towards the larger coordinate

        float minU = float.PositiveInfinity, maxU = float.NegativeInfinity, minV = float.PositiveInfinity, maxV = float.NegativeInfinity;
        for (int t = 0; t < cellOf.Length; t++)
        {
            if (cellOf[t] != cell) continue;
            for (int k = 0; k < 3; k++)
            {
                int vi = triangles[t * 3 + k];
                float fu = (float)(positions[vi * 3 + a] * ua + positions[vi * 3 + b] * ub), fv = positions[vi * 3 + upAxis];
                picture[vi * 2] = fu; picture[vi * 2 + 1] = fv;
                if (fu < minU) minU = fu; if (fu > maxU) maxU = fu;
                if (fv < minV) minV = fv; if (fv > maxV) maxV = fv;
            }
        }
        if (!(maxU - minU > 0f) || !(maxV - minV > 0f)) return false;
        Stretch(triangles, cellOf, picture, cell, minU, maxU, minV, maxV);
        return true;
    }

    static void Stretch(int[] triangles, int[] cellOf, float[] picture, int cell, float minU, float maxU, float minV, float maxV)
    {
        // a vertex shared by two flag triangles is visited twice: mark each as done by its first visit
        var done = new bool[picture.Length / 2];
        for (int t = 0; t < cellOf.Length; t++)
        {
            if (cellOf[t] != cell) continue;
            for (int k = 0; k < 3; k++)
            {
                int vi = triangles[t * 3 + k];
                if (done[vi]) continue;
                done[vi] = true;
                picture[vi * 2] = Clamp01((picture[vi * 2] - minU) / (maxU - minU));
                picture[vi * 2 + 1] = Clamp01((picture[vi * 2 + 1] - minV) / (maxV - minV));
            }
        }
    }

    static float Clamp01(float v) => v < 0f ? 0f : v > 1f ? 1f : v;
}
