// GlbDisconnectedParts.Layers.cs - the fuse's optional "Fix z-fighting" pass (2026-12-04).
//
// TWO SURFACES IN ONE PLACE, LOOKING THE SAME WAY. A painted band lying on the hull, a plate on a deck: the model carries
// both, a hair apart or exactly on each other, and every renderer has to pick one per pixel - streaks and ragged edges
// that change with the camera (the user, 2026-12-04, on the PreDreadnought's bow: "there is some Z fighting going on ...
// it is also visible in the preview"; "we need an optional checkbox which can fix those z fighting issues when fusing").
// Measured on that ship (a census in Blender, parallel within 5 degrees, a face whose middle another covers): in the
// fused file 13.1 square units of same-way faces lie within 0.0104 units (0.0005 game units) of a face covering them,
// 6.2 of it one fuse group's lighter band on its darker hull at the bow; out to 0.08 units it is 74.2.
//
// THE RULE (the box ticked, weld 0). Faces joined through shared vertices are a SHEET. Where a face of one sheet lies
// within `gap` of a face of another that looks the same way (5 degrees) and covers it (its middle, or one of three
// points towards its corners), the two sheets are LAYERS, and one must end `gap` in front of the other:
//   - the one that already lies in front, where the model says so plainly: at most a tenth of what was measured lies
//     ON the other (within a fiftieth of the gap), and the rest agrees on which sheet is in front;
//   - else the one more of whose own surface lies on the other (a band lies on a hull, the hull does not lie on the
//     band); the smaller of the two when that is even; the later one when that is even too - "even" to a billionth.
// The layer on top is lifted along its own faces' direction to a twentieth over the gap, a layer on a lifted layer by
// that much more (3.15 gaps at most in one look; the pass looks again on the moved corners, and lifts
// at four looks at most, so a vertex can end up to 12.6 gaps from where it was; the line says what is still within the
// gap at the end). Only the faces that lie on the other layer are moved, by their vertices: the rest of their sheet
// follows at the shared vertices and changes shape there. A sheet lying on ITSELF (a fold, a doubled face on shared
// vertices) is not parted here, and neither are faces looking OPPOSITE ways (a wall and its other side: the hidden-twin
// pass above, and the bake's CoincidentTwinGap for the game).
// `gap` is 0.06 % of the model's longest side: 0.004 game units on a ship baked to size 7.
//
// Opposing height measurements and circular dependencies are reported and skipped. Remaining limits (docs/Review-Backlog.md):
//   - a hull stored in small sheets (loose triangles): a piece wholly under a band lies on it with ALL its surface,
//     the band with a sliver, so the hull piece is lifted over the band;
//   - a hard-edged plate (its lid on vertices of its own) leaves its walls behind: a slit; a lip on shared vertices
//     can be turned over by the plate rising past it;
//   - a stack needing more than the four lifting looks can still have layers left within the gap;
//   - two faces of like size overlapping in part can pass between the four points and are not found.
//
// No Unity type and no reading of the file: the fuse run (FuseRun.LiftLayersClear) hands over the final corners and gets back a shift per vertex.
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
        /// <summary>Pairs of sheets found at the first look. Conflict counts are the largest seen in any look.</summary>
        public int LayerPairs, ConflictingPairs, BlockedSheets;
        /// <summary>Faces that lie on another sheet's face at the first look (both layers counted); faces and vertices moved over all looks; sheets with a face moved.</summary>
        public int FacesFound, FacesMoved, VerticesMoved, SheetsMoved;
        /// <summary>Faces lying on a face of their OWN sheet at the first look: found, not parted.</summary>
        public int OwnSheetFaces;
        /// <summary>The farthest any vertex ended from where it was, over all looks.</summary>
        public double HighestLift;
        /// <summary>Looks that lifted something (four at most); pairs of sheets and faces still within the gap after the last lift.</summary>
        public int Rounds, LeftPairs, LeftFaces;
        public long Ms;
    }

    /// <summary>corners: 9 per face (three corners, the FINAL winding); tris: 3 source vertices per face; drop: faces left
    /// out of the output (they shape nothing). gap: the distance two layers must end apart; rounding: the model's own
    /// (two sheets within a fiftieth of the gap, or within this if it is more, lie ON each other).</summary>
    internal static LayerLift FindLayerLift(double[] corners, int[] tris, int vertexCount, bool[] drop, double gap, double rounding)
    {
        // ROUNDS. One look lifts each layer clear of what lay under it; that can carry it to within the gap of a sheet
        // that lay just over the gap above, and a face that follows a lifted neighbour at a shared vertex can come to lie
        // on something. So: look, lift, look again on the moved corners - four times at most - and say what is still
        // within the gap after the last lift. TRIS MUST NAME THE CORNERS IN THE CORNERS' ORDER: the second look
        // moves corner i by the shift of tris[i] (a rewound face handed over with its source order moved two wrong corners).
        var now = (double[])corners.Clone(); LayerLift total = null; double[] shift = null;
        var movedFace = new HashSet<int>(); var movedVertex = new HashSet<int>(); var movedSheet = new HashSet<int>();
        for (int round = 0; round < 5; round++)
        {
            LayerLift one = LayerRound(now, tris, vertexCount, drop, gap, rounding, movedFace, movedSheet);
            if (total == null) total = one;
            else
            {
                total.Ms += one.Ms;
                total.ConflictingPairs = Math.Max(total.ConflictingPairs, one.ConflictingPairs);
                total.BlockedSheets = Math.Max(total.BlockedSheets, one.BlockedSheets);
            }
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
        // ON EACH OTHER: within a fiftieth of the gap. (The model's rounding was the first band: one corner three roundings
        // low - 0.000003 of the model's length - then counted as "the hull lies above the band" and lifted the whole hull.)
        double band = Math.Max(rounding, gap / 50.0);
        const double SameWay = 0.9961946980917455;   // the cosine of 5 degrees: LAYERS. (At 20 degrees the pass took surfaces that cross at a shallow angle for layers - thousands of faces on the PreDreadnought, shifts of 0.8 units, a band's straight edge turned wavy: a crossing is geometry, not z-fighting.)
        var touches = new bool[nf];                  // the face lies on a face of ANOTHER sheet
        var pairs = new Dictionary<(int, int), double[]>();   // (lower sheet number, higher): [0] the area where the lower lies ABOVE the higher by more than the band, [1] where the higher lies above, [2] how much of the lower's own surface lies within the gap of the higher, [3] of the higher's within the gap of the lower, [4] the least distance seen, [5] the area where they lie ON each other (within the band)
        var partner = new List<int>[nf];             // per face: the other sheets it lies on
        double[] w = { 1.0 / 3, 1.0 / 3, 1.0 / 3, 2.0 / 3, 1.0 / 6, 1.0 / 6, 1.0 / 6, 2.0 / 3, 1.0 / 6, 1.0 / 6, 1.0 / 6, 2.0 / 3 };
        var own = new bool[nf];
        var sampleHits = new Dictionary<int, double>();   // one area vote per sample and neighbouring sheet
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
            if (bv < 1e-9 || bw < 1e-9 || bv + bw > 1.0 - 1e-9) return;   // (a point exactly on u's edge is not on u: two quads cut along opposite diagonals put every middle there)
            int st = sheet[t], su = sheet[u];
            if (st == su) { own[t] = true; return; }
            touches[t] = true; touches[u] = true;
            if (partner[t] == null) partner[t] = new List<int>(2); if (!partner[t].Contains(su)) partner[t].Add(su);
            if (partner[u] == null) partner[u] = new List<int>(2); if (!partner[u].Contains(st)) partner[u].Add(st);
            if (!sampleHits.TryGetValue(su, out double previous) || Math.Abs(pd) < Math.Abs(previous) ||
                (Math.Abs(pd) == Math.Abs(previous) && pd < previous)) sampleHits[su] = pd;
        }
        for (int t = 0; t < nf; t++)
        {
            if (!live[t]) continue;
            int o = 9 * t;
            for (int s = 0; s < 4; s++)
            {
                sampleHits.Clear();
                double px = w[3 * s] * corners[o] + w[3 * s + 1] * corners[o + 3] + w[3 * s + 2] * corners[o + 6];
                double py = w[3 * s] * corners[o + 1] + w[3 * s + 1] * corners[o + 4] + w[3 * s + 2] * corners[o + 7];
                double pz = w[3 * s] * corners[o + 2] + w[3 * s + 1] * corners[o + 5] + w[3 * s + 2] * corners[o + 8];
                long k = ((long)Cx(px) << 40) | ((long)Cy(py) << 20) | (uint)Cz(pz);
                if (grid.TryGetValue(k, out var near)) foreach (int u in near) Against(t, u, px, py, pz);
                foreach (int u in wide) Against(t, u, px, py, pz);
                foreach (var hit in sampleHits)
                {
                    int st = sheet[t], su = hit.Key;
                    bool tIsLow = st < su;
                    var key = tIsLow ? (st, su) : (su, st);
                    if (!pairs.TryGetValue(key, out var e)) pairs[key] = e = new[] { 0.0, 0.0, 0.0, 0.0, double.MaxValue, 0.0 };
                    double pd = hit.Value, share = area[t] / 4.0;
                    e[tIsLow ? 2 : 3] += share;
                    if (pd > band) e[tIsLow ? 0 : 1] += share;
                    else if (pd < -band) e[tIsLow ? 1 : 0] += share;
                    else e[5] += share;
                    e[4] = Math.Min(e[4], Math.Abs(pd));
                }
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
            // Both orders were observed beyond the coincidence band. A whole-sheet lift cannot resolve that pair.
            if (e[0] > 0.0 && e[1] > 0.0) { r.ConflictingPairs++; continue; }
            // The model's own order counts where it is plain: nearly none of the two lies ON the other.
            // Else the one more of whose own surface lies on the other is on top (a band
            // lies on a hull, the hull does not lie on the band), then the smaller, then the later - each "more" by more
            // than a billionth, so that two equal sheets are not told apart by the order their areas were summed in.
            double above = e[0] + e[1]; bool measured = above > 0.0 && e[5] <= 0.1 * (above + e[5]);
            if (measured) loOnTop = e[0] > e[1];
            else
            {
                double fl = e[2] / sheetArea[lo], fh = e[3] / sheetArea[hi];
                if (Math.Abs(fl - fh) > 1e-9 * Math.Max(fl, fh)) loOnTop = fl > fh;
                else if (Math.Abs(sheetArea[lo] - sheetArea[hi]) > 1e-9 * Math.Max(sheetArea[lo], sheetArea[hi])) loOnTop = sheetArea[lo] < sheetArea[hi];
                else loOnTop = sheetFirst[lo] > sheetFirst[hi];
            }
            int top = loOnTop ? lo : hi, under = loOnTop ? hi : lo;
            // (to a twentieth over the gap: a layer lifted to the gap exactly would be found within it again at the next look)
            double need = 1.05 * gap - (measured ? e[4] : 0.0);
            if (!over.TryGetValue(top, out var l)) over[top] = l = new List<(int, double)>();
            l.Add((under, need));
        }
        // Resolve heights from the bottom up. A sheet becomes ready only when every sheet under it has a height.
        // A circle and the sheets depending on it never become ready. Other stacks can still be lifted.
        var lift = new Dictionary<int, double>();
        var remaining = new Dictionary<int, int>();   // unresolved supports per sheet
        var supported = new Dictionary<int, List<int>>();
        foreach (var entry in over)
        {
            remaining[entry.Key] = entry.Value.Count;
            foreach (var (under, _) in entry.Value)
            {
                if (!supported.TryGetValue(under, out var tops)) supported[under] = tops = new List<int>();
                tops.Add(entry.Key);
            }
        }
        var ready = new Queue<int>();
        foreach (int under in supported.Keys) if (!over.ContainsKey(under)) { lift[under] = 0.0; ready.Enqueue(under); }
        int resolved = 0;
        while (ready.Count > 0)
        {
            if (!supported.TryGetValue(ready.Dequeue(), out var tops)) continue;
            foreach (int top in tops)
            {
                if (--remaining[top] > 0) continue;
                double height = 0.0;
                foreach (var (under, need) in over[top]) height = Math.Max(height, lift[under] + need);
                lift[top] = Math.Min(height, 3.15 * gap);
                ready.Enqueue(top);
                resolved++;
            }
        }
        r.BlockedSheets = over.Count - resolved;

        // the faces of a lifted sheet that lie on a sheet under it move, with their vertices, along their own direction
        var acc = new double[3 * vertexCount]; var high = new double[vertexCount]; var candidates = new List<int>();
        for (int f = 0; f < nf; f++)
        {
            if (!touches[f] || partner[f] == null) continue;
            int s = sheet[f];
            if (!lift.TryGetValue(s, out double h) || !(h > 0.0)) continue;
            bool onAnUnder = false;
            foreach (var (under, need) in over[s]) if (partner[f].Contains(under)) { onAnUnder = true; break; }
            if (!onAnUnder) continue;
            candidates.Add(f);
            for (int c = 0; c < 3; c++)
            {
                int v = tris[3 * f + c];
                acc[3 * v] += nx[f]; acc[3 * v + 1] += ny[f]; acc[3 * v + 2] += nz[f];
                if (h > high[v]) high[v] = h;
            }
        }
        if (candidates.Count > 0)
        {
            var shift = new double[3 * vertexCount]; var moved = new bool[vertexCount]; bool any = false;
            for (int v = 0; v < vertexCount; v++)
            {
                if (!(high[v] > 0.0)) continue;
                double l = Math.Sqrt(acc[3 * v] * acc[3 * v] + acc[3 * v + 1] * acc[3 * v + 1] + acc[3 * v + 2] * acc[3 * v + 2]);
                if (!(l > 1e-9)) continue;   // faces looking opposite ways on one vertex (a face wound both ways): no direction to go
                shift[3 * v] = high[v] * acc[3 * v] / l; shift[3 * v + 1] = high[v] * acc[3 * v + 1] / l; shift[3 * v + 2] = high[v] * acc[3 * v + 2] / l;
                moved[v] = true; any = true;
            }
            if (any)
            {
                r.Shift = shift;
                foreach (int f in candidates)
                    if (moved[tris[3 * f]] || moved[tris[3 * f + 1]] || moved[tris[3 * f + 2]]) { r.FacesMoved++; movedFaces.Add(f); movedSheetsAll.Add(sheet[f]); }
            }
        }
        r.Ms = clock.ElapsedMilliseconds;
        return r;
    }

    /// <summary>The pass's line for the fuse report and the Console.</summary>
    internal static string LayerLiftLine(LayerLift l, double gap)
    {
        var c = System.Globalization.CultureInfo.InvariantCulture;
        if (l.LayerPairs == 0 && l.OwnSheetFaces == 0) return string.Format(c, "z-fighting: no two sheets of this group lie within {0:0.####} of each other looking the same way", gap);
        string own = l.OwnSheetFaces > 0 ? string.Format(c, "; {0} face(s) lie on a face of their own sheet and are left", l.OwnSheetFaces) : "";
        string conflicts = (l.ConflictingPairs > 0 ? string.Format(c, "; {0} pair(s) with conflicting heights", l.ConflictingPairs) : "") +
            (l.BlockedSheets > 0 ? string.Format(c, "; {0} sheet(s) blocked by a circular order", l.BlockedSheets) : "");
        if (l.FacesMoved == 0)
            return string.Format(c, "z-fighting: {0} pair(s) of sheets lie within {1:0.####} of each other looking the same way ({2} face(s)); none parted{3}{4}",
                l.LayerPairs, gap, l.FacesFound, conflicts, own);
        return string.Format(c, "z-fighting: {0} pair(s) of sheets lay within {1:0.####} of each other looking the same way ({2} face(s)); the one on top lifted clear: {3} face(s) of {4} sheet(s), {5} vertices, by up to {6:0.####}, in {7} look(s); after it {8} face(s) of {9} pair(s) still lie within that of another sheet{10}{11}; {12} ms",
            l.LayerPairs, gap, l.FacesFound, l.FacesMoved, l.SheetsMoved, l.VerticesMoved, l.HighestLift, l.Rounds, l.LeftFaces, l.LeftPairs,
            conflicts, own, l.Ms);
    }
}
