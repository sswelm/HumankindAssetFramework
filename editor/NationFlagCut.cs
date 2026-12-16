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
//     flag's longest horizontal run is the picture's width;
//   - a picture's LEFT edge belongs at the flagstaff (2026-12-16, the first Soviet flag seen in the game: "the hammer and
//     sickle is always displayed near the flag pole"). A model's mapping says nothing about that - the frigate's runs
//     from the loose end to the staff, which the symmetrical Dutch flag could not show - so AtStaff measures it: the side
//     of the cloth nearer to the rest of the model is taken for the staff's. Where neither side clearly is, the mapping
//     stays. Nearness is not proof (a loose end beside a sail, a staff that is part of the Flag part): the Factory's
//     "Mirror the nation flag" box turns the result round by hand.
//     A cloth is seen from both sides: from one the picture reads as drawn, from the other reversed, as on a real flag.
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

    /// <summary>What AtStaff found: no side of the cloth clearly at the staff (nothing changed), or the staff's side
    /// known - with the picture turned left to right, and top to bottom, where the mapping had it the other way.</summary>
    public struct StaffSide { public bool Known, Mirrored, UpsideDown; public float Near, Far; }

    /// <summary>The staff's side is known when it is this much nearer to the rest of the model than the loose one.</summary>
    const double StaffNearer = 0.5;
    const int StaffSamples = 24;

    /// <summary>Puts the picture's left edge at the flagstaff and its top up, for the faces of cell `cell`, whose picture
    /// coordinates (0..1 over the part) are already in `picture`. The staff's side is the left or right edge that lies
    /// nearer to the BODY's faces (cell -1: the back of the cloth or a second stripe on a flag material of its own is no
    /// staff): the median distance of 24 points along each edge to the nearest face. Needs the near side within half the
    /// far side's distance, and the far side a tenth of the cloth's width away; else nothing is touched and Known is
    /// false.</summary>
    public static StaffSide AtStaff(float[] positions, int[] triangles, int[] cellOf, float[] picture, int upAxis, int cell)
    {
        if (upAxis < 0 || upAxis > 2) throw new ArgumentOutOfRangeException(nameof(upAxis));
        var side = new StaffSide();
        var seen = new bool[picture.Length / 2];
        var mine = new System.Collections.Generic.List<int>(); var others = new System.Collections.Generic.List<int>();
        for (int t = 0; t < cellOf.Length; t++)
        {
            if (cellOf[t] < 0) { others.Add(t); continue; }
            if (cellOf[t] != cell) continue;
            for (int k = 0; k < 3; k++) { int vi = triangles[t * 3 + k]; if (!seen[vi]) { seen[vi] = true; mine.Add(vi); } }
        }
        if (mine.Count == 0 || others.Count == 0) return side;
        int[] left = Edge(mine, picture, false), right = Edge(mine, picture, true);
        if (left.Length == 0 || right.Length == 0) return side;
        double[] pl = Along(left, positions, picture), pr = Along(right, positions, picture);
        double l = MedianDistance(pl, positions, triangles, others), r = MedianDistance(pr, positions, triangles, others);
        side.Near = (float)Math.Min(l, r); side.Far = (float)Math.Max(l, r);
        double wide = 0;
        for (int k = 0; k < 3; k++) { double d = 0; for (int i = k; i < pl.Length; i += 3) d += pr[i] - pl[i]; d /= StaffSamples; wide += d * d; }
        if (!(side.Near < side.Far * StaffNearer) || !(side.Far > 0.1 * Math.Sqrt(wide))) return side;
        side.Known = true; side.Mirrored = r < l;
        // along the staff the picture's top is the higher end: the mean height of the edge's upper half against its lower
        double up = 0, down = 0; int ups = 0, downs = 0;
        foreach (int vi in side.Mirrored ? right : left)
            if (picture[vi * 2 + 1] >= 0.5f) { up += positions[vi * 3 + upAxis]; ups++; } else { down += positions[vi * 3 + upAxis]; downs++; }
        side.UpsideDown = ups > 0 && downs > 0 && up / ups < down / downs;
        foreach (int vi in mine)
        {
            if (side.Mirrored) picture[vi * 2] = 1f - picture[vi * 2];
            if (side.UpsideDown) picture[vi * 2 + 1] = 1f - picture[vi * 2 + 1];
        }
        return side;
    }

    // the corners in the outer tenth of the picture on one side, from its bottom to its top
    static int[] Edge(System.Collections.Generic.List<int> vertices, float[] picture, bool right)
    {
        var all = vertices.FindAll(vi => right ? picture[vi * 2] >= 0.9f : picture[vi * 2] <= 0.1f);
        all.Sort((a, b) => { int by = picture[a * 2 + 1].CompareTo(picture[b * 2 + 1]); return by != 0 ? by : a.CompareTo(b); });
        return all.ToArray();
    }

    // points spread evenly along an edge from its bottom to its top, between its corners too: a flag of one quad has
    // only two corners there, and is measured as the same flag cut finer is
    static double[] Along(int[] edge, float[] positions, float[] picture)
    {
        var points = new double[StaffSamples * 3];
        float lo = picture[edge[0] * 2 + 1], hi = picture[edge[edge.Length - 1] * 2 + 1];
        for (int i = 0, at = 0; i < StaffSamples; i++)
        {
            double v = lo + (double)(hi - lo) * i / (StaffSamples - 1);
            while (at + 2 < edge.Length && picture[edge[at + 1] * 2 + 1] < v) at++;
            int a = edge[at], b = edge[Math.Min(at + 1, edge.Length - 1)];
            double va = picture[a * 2 + 1], vb = picture[b * 2 + 1], f = vb > va ? Math.Max(0, Math.Min(1, (v - va) / (vb - va))) : 0;
            for (int k = 0; k < 3; k++) points[i * 3 + k] = positions[a * 3 + k] + f * ((double)positions[b * 3 + k] - positions[a * 3 + k]);
        }
        return points;
    }

    static double MedianDistance(double[] points, float[] p, int[] triangles, System.Collections.Generic.List<int> faces)
    {
        var d = new double[points.Length / 3];
        for (int i = 0; i < d.Length; i++)
        {
            double best = double.PositiveInfinity;
            foreach (int t in faces)
            {
                int a = triangles[t * 3] * 3, b = triangles[t * 3 + 1] * 3, c = triangles[t * 3 + 2] * 3;
                // a face whose box is already farther than the best is not measured
                double box = 0;
                for (int k = 0; k < 3 && box < best; k++)
                {
                    double q = points[i * 3 + k]; float lo = Math.Min(p[a + k], Math.Min(p[b + k], p[c + k])), hi = Math.Max(p[a + k], Math.Max(p[b + k], p[c + k]));
                    double off = q < lo ? lo - q : q > hi ? q - hi : 0; box += off * off;
                }
                if (box < best) best = Math.Min(best, SquaredDistance(points, i * 3, p, a, b, c));
            }
            d[i] = Math.Sqrt(best);
        }
        Array.Sort(d);
        return (d[(d.Length - 1) / 2] + d[d.Length / 2]) * 0.5;
    }

    // point to triangle, squared (Ericson, Real-Time Collision Detection 5.1.5); `o` into the points, the corners into p
    static double SquaredDistance(double[] points, int o, float[] p, int a, int b, int c)
    {
        double abx = (double)p[b] - p[a], aby = (double)p[b + 1] - p[a + 1], abz = (double)p[b + 2] - p[a + 2];
        double acx = (double)p[c] - p[a], acy = (double)p[c + 1] - p[a + 1], acz = (double)p[c + 2] - p[a + 2];
        double apx = points[o] - p[a], apy = points[o + 1] - p[a + 1], apz = points[o + 2] - p[a + 2];
        double d1 = abx * apx + aby * apy + abz * apz, d2 = acx * apx + acy * apy + acz * apz;
        double ab2 = abx * abx + aby * aby + abz * abz, ac2 = acx * acx + acy * acy + acz * acz, abac = abx * acx + aby * acy + abz * acz;
        if (ab2 == 0)   // a face collapsed to the edge AC (or to a point): measured as that edge
        { double f = ac2 > 0 ? Math.Max(0, Math.Min(1, d2 / ac2)) : 0, ex = apx - f * acx, ey = apy - f * acy, ez = apz - f * acz; return ex * ex + ey * ey + ez * ez; }
        double d3 = d1 - ab2, d4 = d2 - abac, d5 = d1 - abac, d6 = d2 - ac2, s, w;
        double vc = d1 * d4 - d3 * d2, vb = d5 * d2 - d1 * d6, va = d3 * d6 - d5 * d4;
        if (d1 <= 0 && d2 <= 0) { s = 0; w = 0; }
        else if (d3 >= 0 && d4 <= d3) { s = 1; w = 0; }
        else if (vc <= 0 && d1 >= 0 && d3 <= 0) { s = d1 / (d1 - d3); w = 0; }
        else if (d6 >= 0 && d5 <= d6) { s = 0; w = 1; }
        else if (vb <= 0 && d2 >= 0 && d6 <= 0) { s = 0; w = d2 / (d2 - d6); }
        else if (va <= 0 && d4 - d3 >= 0 && d5 - d6 >= 0) { w = (d4 - d3) / (d4 - d3 + (d5 - d6)); s = 1 - w; }
        else { double sum = va + vb + vc; s = vb / sum; w = vc / sum; }
        if (double.IsNaN(s) || double.IsNaN(w)) { s = 0; w = 0; }   // a face without area: its corner stands for it
        double x = apx - s * abx - w * acx, y = apy - s * aby - w * acy, z = apz - s * abz - w * acz;
        return x * x + y * y + z * z;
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
