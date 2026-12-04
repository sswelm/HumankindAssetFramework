// GlbDisconnectedParts.Layers.cs - the fuse's optional "Fix z-fighting" pass (2026-12-04).
//
// TWO SURFACES IN ONE PLACE, LOOKING THE SAME WAY. A painted band lying on the hull, a plate on a deck: the model carries
// both, a hair apart or exactly on each other, and every renderer has to pick one per pixel - streaks and ragged edges
// that change with the camera (the user, 2026-12-04, on the PreDreadnought's bow: "there is some Z fighting going on ...
// it is also visible in the preview"; "we need an optional checkbox which can fix those z fighting issues when fusing").
// Measured on that ship: in the download itself 21 square units of same-way faces lie within 0.0104 units (0.0005 game
// units) of a face covering them, most of it one fuse group's lighter band on its darker hull at the bow; out to 0.09
// units (0.004 game units, the gap the game needed between a face and its reversed copy) it is 118.
//
// THE RULE (the box ticked, weld 0). Faces joined through shared vertices are a SHEET. Where a face of one sheet lies
// within `gap` of a face of another that looks the same way (5 degrees) and covers it (its middle, or one of three
// points towards its corners), the two sheets are LAYERS, and one must end `gap` in front of the other:
//   - the one that already lies in front, where the model says so by more than its rounding;
//   - else - exactly on each other - the one more of whose surface lies on the other (a band lies on a hull, the hull
//     does not lie on the band); the smaller of the two when that is even; the later one when that is even too.
// The layer on top is lifted along its own faces' direction by what is missing to the gap, a layer on a lifted layer by
// that much more (three deep in one look; the pass looks again on the moved corners, four times at most, and says what
// is still within the gap at the end). Only the faces that lie on the other layer move, with their vertices; the rest of
// their sheet follows at the shared vertices, by a hair. A sheet lying on ITSELF (a fold, a doubled face on shared
// vertices) is not parted here, and neither are faces looking OPPOSITE ways (a wall and its other side: the hidden-twin
// pass above, and the bake's CoincidentTwinGap for the game).
// `gap` is 0.06 % of the model's longest side: 0.004 game units on a ship baked to size 7.
//
// No Unity type and no reading of the file: PlanFuseCore hands over the final corners and gets back a shift per vertex.
using System;
using System.Collections.Generic;

public static partial class GlbDisconnectedParts
{
    /// <summary>The gap between two layers, as a share of the model's longest side.</summary>
    internal const double LayerGapOfLongest = 0.0006;

    internal sealed class LayerLift
    {
        /// <summary>3 per source vertex: how far it moves. Null when nothing does.</summary>
        public double[] Shift;
        /// <summary>Pairs of sheets found lying on each other; sheets lifted; rings of sheets each on top of the next (left).</summary>
        public int LayerPairs, Parted, Rings;
        /// <summary>Faces that lie on another sheet's face (both layers counted); faces and vertices moved; sheets with a face moved.</summary>
        public int FacesFound, FacesMoved, VerticesMoved, SheetsMoved;
        /// <summary>Faces lying on a face of their OWN sheet: found, not parted.</summary>
        public int OwnSheetFaces;
        public double AreaMoved, HighestLift;
        /// <summary>Looks that lifted something (four at most); pairs of sheets and faces still within the gap after the last lift.</summary>
        public int Rounds, LeftPairs, LeftFaces;
        public long Ms;
    }

    /// <summary>corners: 9 per face (three corners, the FINAL winding); tris: 3 source vertices per face; drop: faces left
    /// out of the output (they shape nothing). gap: the distance two layers must end apart; rounding: under this the model
    /// does not say which of two faces lies in front.</summary>
    internal static LayerLift FindLayerLift(double[] corners, int[] tris, int vertexCount, bool[] drop, double gap, double rounding)
    {
        // ROUNDS. One look lifts each layer clear of what lay under it; that can carry it to within the gap of a sheet
        // that lay just over the gap above, and a face that follows a lifted neighbour at a shared vertex can come to lie
        // on something. So: look, lift, look again on the moved corners - four times at most - and say what is still
        // within the gap after the last lift (LeftFaces: a ring of sheets, a sheet on itself, a fourth layer).
        var now = (double[])corners.Clone(); LayerLift total = null; double[] shift = null;
        var movedFace = new HashSet<int>(); var movedVertex = new HashSet<int>(); var movedSheet = new HashSet<int>();
        for (int round = 0; round < 5; round++)
        {
            LayerLift one = LayerRound(now, tris, vertexCount, drop, gap, rounding, movedFace, movedSheet);
            if (total == null) total = one;
            else { total.Ms += one.Ms; total.Rings = one.Rings; total.OwnSheetFaces = one.OwnSheetFaces; total.Parted += one.Parted; }
            total.LeftPairs = one.LayerPairs; total.LeftFaces = one.FacesFound;
            if (one.Shift == null || round == 4) break;
            total.Rounds = round + 1;
            if (shift == null) shift = new double[3 * vertexCount];
            for (int v = 0; v < vertexCount; v++)
            {
                if (one.Shift[3 * v] == 0.0 && one.Shift[3 * v + 1] == 0.0 && one.Shift[3 * v + 2] == 0.0) continue;
                shift[3 * v] += one.Shift[3 * v]; shift[3 * v + 1] += one.Shift[3 * v + 1]; shift[3 * v + 2] += one.Shift[3 * v + 2]; movedVertex.Add(v);
            }
            for (int i = 0; i < tris.Length; i++)
            {
                int v = tris[i];
                now[3 * i] = corners[3 * i] + shift[3 * v]; now[3 * i + 1] = corners[3 * i + 1] + shift[3 * v + 1]; now[3 * i + 2] = corners[3 * i + 2] + shift[3 * v + 2];
            }
        }
        total.Shift = shift; total.FacesMoved = movedFace.Count; total.VerticesMoved = movedVertex.Count; total.SheetsMoved = movedSheet.Count;
        total.HighestLift = 0.0;
        if (shift != null) foreach (int v in movedVertex) { double l = Math.Sqrt(shift[3 * v] * shift[3 * v] + shift[3 * v + 1] * shift[3 * v + 1] + shift[3 * v + 2] * shift[3 * v + 2]); if (l > total.HighestLift) total.HighestLift = l; }
        return total;
    }

    /// <summary>One look: the layers as the corners stand, and the shift that lifts each clear of what it lies on.</summary>
    static LayerLift LayerRound(double[] corners, int[] tris, int vertexCount, bool[] drop, double gap, double rounding, HashSet<int> movedFaces, HashSet<int> movedSheetsAll)
    {
        var clock = System.Diagnostics.Stopwatch.StartNew();
        int nf = tris.Length / 3; var r = new LayerLift();
        var nx = new double[nf]; var ny = new double[nf]; var nz = new double[nf]; var area = new double[nf]; var live = new bool[nf];
        double lox = double.MaxValue, loy = double.MaxValue, loz = double.MaxValue, hix = double.MinValue, hiy = double.MinValue, hiz = double.MinValue;
        for (int f = 0; f < nf; f++)
        {
            if (drop != null && drop[f]) continue;
            int o = 9 * f;
            double ux = corners[o + 3] - corners[o], uy = corners[o + 4] - corners[o + 1], uz = corners[o + 5] - corners[o + 2];
            double vx = corners[o + 6] - corners[o], vy = corners[o + 7] - corners[o + 1], vz = corners[o + 8] - corners[o + 2];
            double gx = uy * vz - uz * vy, gy = uz * vx - ux * vz, gz = ux * vy - uy * vx, gl = Math.Sqrt(gx * gx + gy * gy + gz * gz);
            if (!(gl > 0.0) || double.IsInfinity(gl)) continue;
            nx[f] = gx / gl; ny[f] = gy / gl; nz[f] = gz / gl; area[f] = 0.5 * gl; live[f] = true;
            for (int c = 0; c < 3; c++)
            {
                double x = corners[o + 3 * c], y = corners[o + 3 * c + 1], z = corners[o + 3 * c + 2];
                if (x < lox) lox = x; if (x > hix) hix = x; if (y < loy) loy = y; if (y > hiy) hiy = y; if (z < loz) loz = z; if (z > hiz) hiz = z;
            }
        }
        if (!(hix >= lox) || !(gap > 0.0)) { r.Ms = clock.ElapsedMilliseconds; return r; }

        // sheets: faces joined through shared source vertices
        var parent = new int[vertexCount]; for (int v = 0; v < vertexCount; v++) parent[v] = v;
        int Find(int x) { while (parent[x] != x) { parent[x] = parent[parent[x]]; x = parent[x]; } return x; }
        for (int f = 0; f < nf; f++)
        {
            if (!live[f]) continue;
            int a = Find(tris[3 * f]), b = Find(tris[3 * f + 1]), c = Find(tris[3 * f + 2]);
            if (b != a) parent[b] = a;
            c = Find(c); if (c != a) parent[c] = a;
        }
        var sheet = new int[nf]; var sheetArea = new Dictionary<int, double>(); var sheetFirst = new Dictionary<int, int>();
        for (int f = 0; f < nf; f++)
        {
            if (!live[f]) { sheet[f] = -1; continue; }
            int s = Find(tris[3 * f]); sheet[f] = s;
            sheetArea[s] = (sheetArea.TryGetValue(s, out double sa) ? sa : 0.0) + area[f];
            if (!sheetFirst.ContainsKey(s)) sheetFirst[s] = f;
        }

        // a grid over the faces' boxes (grown by the gap); a face over too many cells is kept apart and asked every time
        double size = Math.Max(hix - lox, Math.Max(hiy - loy, hiz - loz));
        double cell = Math.Max(size / 96.0, 4.0 * gap);
        int gxn = (int)Math.Min(1024, Math.Floor((hix - lox) / cell) + 1), gyn = (int)Math.Min(1024, Math.Floor((hiy - loy) / cell) + 1), gzn = (int)Math.Min(1024, Math.Floor((hiz - loz) / cell) + 1);
        var grid = new Dictionary<long, List<int>>(); var wide = new List<int>();
        int Cx(double x) { int i = (int)Math.Floor((x - lox) / cell); return i < 0 ? 0 : i >= gxn ? gxn - 1 : i; }
        int Cy(double y) { int i = (int)Math.Floor((y - loy) / cell); return i < 0 ? 0 : i >= gyn ? gyn - 1 : i; }
        int Cz(double z) { int i = (int)Math.Floor((z - loz) / cell); return i < 0 ? 0 : i >= gzn ? gzn - 1 : i; }
        for (int f = 0; f < nf; f++)
        {
            if (!live[f]) continue;
            int o = 9 * f;
            double ax = Math.Min(corners[o], Math.Min(corners[o + 3], corners[o + 6])) - gap, bx = Math.Max(corners[o], Math.Max(corners[o + 3], corners[o + 6])) + gap;
            double ay = Math.Min(corners[o + 1], Math.Min(corners[o + 4], corners[o + 7])) - gap, by = Math.Max(corners[o + 1], Math.Max(corners[o + 4], corners[o + 7])) + gap;
            double az = Math.Min(corners[o + 2], Math.Min(corners[o + 5], corners[o + 8])) - gap, bz = Math.Max(corners[o + 2], Math.Max(corners[o + 5], corners[o + 8])) + gap;
            int x0 = Cx(ax), x1 = Cx(bx), y0 = Cy(ay), y1 = Cy(by), z0 = Cz(az), z1 = Cz(bz);
            if ((long)(x1 - x0 + 1) * (y1 - y0 + 1) * (z1 - z0 + 1) > 4096) { wide.Add(f); continue; }
            for (int ix = x0; ix <= x1; ix++) for (int iy = y0; iy <= y1; iy++) for (int iz = z0; iz <= z1; iz++)
            {
                long k = ((long)ix << 40) | ((long)iy << 20) | (uint)iz;
                if (!grid.TryGetValue(k, out var l)) grid[k] = l = new List<int>();
                l.Add(f);
            }
        }

        // every face's four points against the faces near them
        const double SameWay = 0.9961946980917455;   // the cosine of 5 degrees: LAYERS. (At 20 degrees the pass took surfaces that cross at a shallow angle for layers - thousands of faces on the PreDreadnought, shifts of 0.8 units, a band's straight edge turned wavy: a crossing is geometry, not z-fighting.)
        var touches = new bool[nf];                  // the face lies on a face of ANOTHER sheet
        var pairs = new Dictionary<(int, int), double[]>();   // (lower sheet number, higher): [area where the lower lies above, where the higher lies above, where they are on each other counted from the lower, from the higher, the least distance seen]
        var partner = new List<int>[nf];             // per face: the other sheets it lies on
        double[] w = { 1.0 / 3, 1.0 / 3, 1.0 / 3, 2.0 / 3, 1.0 / 6, 1.0 / 6, 1.0 / 6, 2.0 / 3, 1.0 / 6, 1.0 / 6, 1.0 / 6, 2.0 / 3 };
        var own = new bool[nf];
        void Against(int t, int u, double px, double py, double pz)
        {
            if (u == t || !live[u] || nx[t] * nx[u] + ny[t] * ny[u] + nz[t] * nz[u] < SameWay) return;
            int o = 9 * u;
            double pd = (px - corners[o]) * nx[u] + (py - corners[o + 1]) * ny[u] + (pz - corners[o + 2]) * nz[u];   // the point's height over u's plane
            if (Math.Abs(pd) > gap) return;
            // the point, dropped onto u's plane, inside u?
            double qx = px - pd * nx[u] - corners[o], qy = py - pd * ny[u] - corners[o + 1], qz = pz - pd * nz[u] - corners[o + 2];
            double e0x = corners[o + 3] - corners[o], e0y = corners[o + 4] - corners[o + 1], e0z = corners[o + 5] - corners[o + 2];
            double e1x = corners[o + 6] - corners[o], e1y = corners[o + 7] - corners[o + 1], e1z = corners[o + 8] - corners[o + 2];
            double d00 = e0x * e0x + e0y * e0y + e0z * e0z, d01 = e0x * e1x + e0y * e1y + e0z * e1z, d11 = e1x * e1x + e1y * e1y + e1z * e1z;
            double d20 = qx * e0x + qy * e0y + qz * e0z, d21 = qx * e1x + qy * e1y + qz * e1z, den = d00 * d11 - d01 * d01;
            if (!(den > 0.0)) return;
            double bv = (d11 * d20 - d01 * d21) / den, bw = (d00 * d21 - d01 * d20) / den;
            if (bv < 0.0 || bw < 0.0 || bv + bw > 1.0) return;
            int st = sheet[t], su = sheet[u];
            if (st == su) { own[t] = true; return; }
            touches[t] = true; touches[u] = true;
            if (partner[t] == null) partner[t] = new List<int>(2); if (!partner[t].Contains(su)) partner[t].Add(su);
            if (partner[u] == null) partner[u] = new List<int>(2); if (!partner[u].Contains(st)) partner[u].Add(st);
            var key = st < su ? (st, su) : (su, st);
            if (!pairs.TryGetValue(key, out var e)) pairs[key] = e = new[] { 0.0, 0.0, 0.0, 0.0, double.MaxValue, 0.0, 0.0, 0.0, 0.0 };
            double share = area[t] / 4.0; bool tIsLow = st < su;
            if (pd > rounding) { e[tIsLow ? 0 : 1] += share; e[tIsLow ? 7 : 8] += share; }   // t's sheet lies above u's here (slots 7/8: this much of the lower-/higher-numbered sheet's own surface seen above the other)
            else if (pd < -rounding) { e[tIsLow ? 1 : 0] += share; e[tIsLow ? 5 : 6] += share; }   // u's sheet lies above t's (and this much of t's lies under it)
            else e[tIsLow ? 2 : 3] += share;                       // on each other: this much of t's sheet lies on u's
            if (Math.Abs(pd) < e[4]) e[4] = Math.Abs(pd);
        }
        for (int t = 0; t < nf; t++)
        {
            if (!live[t]) continue;
            int o = 9 * t;
            for (int s = 0; s < 4; s++)
            {
                double px = w[3 * s] * corners[o] + w[3 * s + 1] * corners[o + 3] + w[3 * s + 2] * corners[o + 6];
                double py = w[3 * s] * corners[o + 1] + w[3 * s + 1] * corners[o + 4] + w[3 * s + 2] * corners[o + 7];
                double pz = w[3 * s] * corners[o + 2] + w[3 * s + 1] * corners[o + 5] + w[3 * s + 2] * corners[o + 8];
                long k = ((long)Cx(px) << 40) | ((long)Cy(py) << 20) | (uint)Cz(pz);
                if (grid.TryGetValue(k, out var near)) foreach (int u in near) Against(t, u, px, py, pz);
                foreach (int u in wide) Against(t, u, px, py, pz);
            }
        }
        for (int f = 0; f < nf; f++) { if (touches[f]) r.FacesFound++; else if (own[f]) r.OwnSheetFaces++; }
        r.LayerPairs = pairs.Count;
        if (pairs.Count == 0) { r.Ms = clock.ElapsedMilliseconds; return r; }

        // per pair: which sheet ends on top, and how much is missing to the gap
        var over = new Dictionary<int, List<(int under, double need)>>();
        var keys = new List<(int, int)>(pairs.Keys); keys.Sort();
        foreach (var key in keys)
        {
            var e = pairs[key]; int lo = key.Item1, hi = key.Item2; bool loOnTop;
            if (e[0] > 0.0 || e[1] > 0.0) loOnTop = e[0] > e[1] || (e[0] == e[1] && sheetArea[lo] <= sheetArea[hi]);
            else
            {
                double fl = e[2] / sheetArea[lo], fh = e[3] / sheetArea[hi];   // how much of each lies on the other
                if (fl != fh) loOnTop = fl > fh;
                else if (sheetArea[lo] != sheetArea[hi]) loOnTop = sheetArea[lo] < sheetArea[hi];
                else loOnTop = sheetFirst[lo] > sheetFirst[hi];
            }
            int top = loOnTop ? lo : hi, under = loOnTop ? hi : lo;
            // (to a twentieth over the gap: a layer lifted to the gap exactly would be found within it again at the next look)
            double need = 1.05 * gap - (e[0] > 0.0 || e[1] > 0.0 ? Math.Min(e[4], gap) : 0.0);
            if (!(need > 0.0)) continue;
            if (!over.TryGetValue(top, out var l)) over[top] = l = new List<(int, double)>();
            l.Add((under, need));
        }
        // a layer's lift: what it needs over the highest layer under it; three layers deep in one look, and a ring of sheets
        // each on top of the next is left as it is
        var lift = new Dictionary<int, double>(); var state = new Dictionary<int, int>();
        double Height(int s, int depth)
        {
            if (lift.TryGetValue(s, out double known)) return known;
            if (!over.TryGetValue(s, out var unders)) return lift[s] = 0.0;
            if (state.TryGetValue(s, out int st) && st == 1) { r.Rings++; return 0.0; }   // came back to itself
            state[s] = 1; double h = 0.0;
            foreach (var (under, need) in unders) h = Math.Max(h, (depth < 3 ? Height(under, depth + 1) : 0.0) + need);
            state[s] = 2;
            return lift[s] = Math.Min(h, 3.15 * gap);
        }
        var tops = new List<int>(over.Keys); tops.Sort();
        foreach (int s in tops) if (Height(s, 0) > 0.0) r.Parted++;

        // the faces of a lifted sheet that lie on a sheet under it move, with their vertices, along their own direction
        var acc = new double[3 * vertexCount]; var high = new double[vertexCount]; var movedSheets = new HashSet<int>();
        for (int f = 0; f < nf; f++)
        {
            if (!touches[f] || partner[f] == null) continue;
            int s = sheet[f];
            if (!lift.TryGetValue(s, out double h) || !(h > 0.0)) continue;
            bool onAnUnder = false;
            foreach (var (under, need) in over[s]) if (partner[f].Contains(under)) { onAnUnder = true; break; }
            if (!onAnUnder) continue;
            r.FacesMoved++; r.AreaMoved += area[f]; movedSheets.Add(s); movedFaces.Add(f); movedSheetsAll.Add(s);
            for (int c = 0; c < 3; c++)
            {
                int v = tris[3 * f + c];
                acc[3 * v] += nx[f]; acc[3 * v + 1] += ny[f]; acc[3 * v + 2] += nz[f];
                if (h > high[v]) high[v] = h;
            }
        }
        if (r.FacesMoved > 0)
        {
            r.Shift = new double[3 * vertexCount];
            for (int v = 0; v < vertexCount; v++)
            {
                if (!(high[v] > 0.0)) continue;
                double l = Math.Sqrt(acc[3 * v] * acc[3 * v] + acc[3 * v + 1] * acc[3 * v + 1] + acc[3 * v + 2] * acc[3 * v + 2]);
                if (!(l > 1e-9)) continue;
                r.Shift[3 * v] = high[v] * acc[3 * v] / l; r.Shift[3 * v + 1] = high[v] * acc[3 * v + 1] / l; r.Shift[3 * v + 2] = high[v] * acc[3 * v + 2] / l;
                r.VerticesMoved++; if (high[v] > r.HighestLift) r.HighestLift = high[v];
            }
        }
        r.SheetsMoved = movedSheets.Count;
        r.Ms = clock.ElapsedMilliseconds;
        return r;
    }

    /// <summary>The pass's line for the fuse report and the Console.</summary>
    internal static string LayerLiftLine(LayerLift l, double gap, Func<int, string> partOfFace = null)
    {
        var c = System.Globalization.CultureInfo.InvariantCulture;
        if (l.LayerPairs == 0 && l.OwnSheetFaces == 0) return null;
        string own = l.OwnSheetFaces > 0 ? string.Format(c, "; {0} face(s) lie on a face of their own sheet and are left", l.OwnSheetFaces) : "";
        if (l.FacesMoved == 0)
            return string.Format(c, "z-fighting: {0} pair(s) of sheets lie within {1:0.####} of each other looking the same way ({2} face(s)); none parted{3}{4}",
                l.LayerPairs, gap, l.FacesFound, l.Rings > 0 ? string.Format(c, " - {0} ring(s) of sheets each on top of the next", l.Rings) : "", own);
        return string.Format(c, "z-fighting: {0} pair(s) of sheets lay within {1:0.####} of each other looking the same way ({2} face(s)); the one on top lifted clear: {3} face(s) of {4} sheet(s), {5} vertices, by up to {6:0.####}, in {7} look(s); after it {8} face(s) of {9} pair(s) still lie within that of another sheet{10}{11}; {12} ms",
            l.LayerPairs, gap, l.FacesFound, l.FacesMoved, l.SheetsMoved, l.VerticesMoved, l.HighestLift, l.Rounds, l.LeftFaces, l.LeftPairs,
            l.Rings > 0 ? string.Format(c, " ({0} ring(s) of sheets each on top of the next)", l.Rings) : "", own, l.Ms);
    }
}
