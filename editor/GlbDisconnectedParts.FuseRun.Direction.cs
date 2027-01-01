// GlbDisconnectedParts.FuseRun.Direction.cs — stage 5 of a fuse run (GlbDisconnectedParts.FuseRun.cs): which way each sheet
// faces, and after it the hidden twins left out and the layers lifted clear.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Newtonsoft.Json.Linq;

public static partial class GlbDisconnectedParts
{
    sealed partial class FuseRun
    {
        // 5) direction. The signed volume about the ORIGIN was wrong for anything with a boundary: it is the volume of
        // a cone from the origin over the surface, so it reads where the surface sits, not which way it faces (a
        // correct deck under y=0 came back reversed whole — review of 4e748c1). Judged about the island's own
        // centroid instead, and trusted only where the per-face cones AGREE (|sum| / sum|v| > 0.5): a closed shell,
        // a thin slab with holes, a convex plating region all read ±1; a flat sheet reads 0/0 (the centroid lies in
        // its plane) and falls to the inside-out score against the hull's belly axis. Measured on the Teutonic the
        // same day: "closed = no boundary edge at all" was tried first and lost the 3,907-face plating island (21 %
        // boundary, a thin solid the radial score cannot see, authored inward by a 51 % majority) — its side plating
        // fell from 96 % outward to 78 %; the agreement rule keeps that call and still leaves the deck alone.
        // The belly axis is the MODEL's, never the group's (2026-09-16, the Teutonic's deck strips): a group made only
        // of deck strips has its own bounding box as its world, its belly line runs through the strips themselves,
        // and a deck facing down scores ~0 — undecidable, kept as authored. Sampled over every mesh node in the file
        // through its world matrix (masts and funnels do not move a percentile the way they move a bounding box);
        // the group's own vertices are the fallback for a file with nothing else in it.
        void BuildTwinGrid()
        {
            openJudged = 0; openReversed = 0; closedReversed = 0;
            islandRule = new string[sheets.Count];   // per island, for the "largest islands" line: what was measured and what decided
            // DOUBLE-SKIN twin grid, built ONCE over every face of the group (the two skins of a thin solid are usually separate
            // islands, so a twin must be searched across islands): each face registered in every cell its bounding box
            // touches, the cell the larger of the reach and the median triangle size (a coarse mesh registers in a handful of
            // cells, a fine one in one), the 27-cell search around a face's centroid still covering the reach.
            // THE REACH IS 0.5 % OF THE LENGTH (was 1 %; 2026-09-19, the Romanic's bridge deck). Measured on the ship, every
            // genuine double skin has its twin within a third of the old reach — the hull skins at 0.03-0.34 of it, the
            // deckhouse skins at 0.05-0.13, the test fixture at 0.20 — while a 39-face roof region that is correct as
            // authored found 74 "twins in front" at 0.72 of it: the deckhouse's undersides a metre and more above, neighbours,
            // not a skin. The twin rule then turned the roof over (its own inside-out score read +0.55, plainly outward).
            // Half the reach keeps every skin and loses every neighbour; a deck and the ceiling below it sit at 1.4 %+.
            twinReach = longest * 0.005;
            // WHAT A FLOAT COSTS *HERE* (outside review of PR #96, P1). The packed test below is only sound while it is
            // looser than the exact one behind it, and a float's error is a fraction of the MAGNITUDE it holds, not of the
            // model's size: two centroids 0.02 apart at x = 100,000,004 land on the same float 8 apart, and a pad taken
            // from a ten-unit model would throw the pair out before the exact test ever saw it. So the slack is read off
            // the coordinates the group actually occupies as well as its extent - about a fiftieth of a float's step at
            // that magnitude, which leaves the filter untouched on a model near the origin and, on one placed far from
            // it, widens until it rejects nothing and the exact test decides everything, which is the safe way to fail.
            double twinFar = 0;
            for (int c = 0; c < 3; c++) twinFar = Math.Max(twinFar, Math.Max(Math.Abs(mn[c]), Math.Abs(mx[c])));
            twinPad = (float)((longest + twinFar) * 1e-5);
            twinCells = new Dictionary<PositionKey, List<int>>();
            // …and the same cells packed for the search: seven floats a candidate, its centroid, its corner radius and
            // its unit normal, in the order the cell is walked (see the packing below).
            twinPacked = new Dictionary<PositionKey, float[]>();
            twinCentres = new Vec3[faceCount];
            // per face, once: its unit normal (null when degenerate) and the radius of its corners about the centroid — a
            // candidate whose centroid lies farther than reach + its radius cannot hold a point within reach, and is skipped
            // before any cross product or closest-point test (the 27-cell search around a dense superstructure returned
            // thousands of candidates per face; group Q's direction pass took 44 s)
            twinUnit = new Vec3?[faceCount]; twinRadius = new double[faceCount];
            for (int f = 0; f < faceCount; f++)
            {
                Vec3 n = FaceNormal(f); double l = FLen(n); if (l >= 1e-12) twinUnit[f] = FScale(n, 1.0 / l);
                Vec3 a = P(f, 0), b = P(f, 1), cc = P(f, 2), cen = FScale(FAdd(FAdd(a, b), cc), 1.0 / 3.0);
                twinRadius[f] = Math.Max(FLen(FSub(a, cen)), Math.Max(FLen(FSub(b, cen)), FLen(FSub(cc, cen))));
            }
            // EVERY FACE'S TWIN IS ITS OWN QUESTION, SO THEY ARE ASKED AT ONCE (2026-09-27, the Saleg's Revenge: 21
            // groups, 12 minutes). Asking each face which face lies a hair's breadth in front of it or behind it is by far
            // the longest thing the fuse does - 412 of the 557 seconds the largest group took on its own - because the
            // reach is half a percent of the model and a ship is dense at that size: 43 billion candidates over three
            // million faces, 14,470 apiece.
            // Each face's answer is read out of the finished grid and depends on nothing another face decides, so they are
            // asked on every core - PER FACE, not per sheet. Per sheet was tried first and gained NOTHING (50.4 s against
            // 52 s on one thread, for fourteen times the processor time): the sheets are wildly uneven, one of them holds
            // most of a group, and eleven workers sat waiting on the twelfth. Per face it is 412 s -> 19.7 s.
            // The answers are kept per face and the statistics gathered from them afterwards, in sheet order, so the sums
            // are added up in exactly the order one thread would have added them.
            twinBest = new double[faceCount]; twinProj = new double[faceCount]; twinBestG = new int[faceCount];
            // stamp: seen[g] == f + 1 when g was already tested for face f. One array per worker, borrowed from a bag: a
            // stamp array shared between threads would be a write to the same cache line for every candidate.
            twinSeenPool = new System.Collections.Concurrent.ConcurrentBag<int[]>();
            {
                var sizes = new List<double>(faceCount);
                for (int f = 0; f < faceCount; f++)
                {
                    Vec3 a = P(f, 0), b = P(f, 1), cc = P(f, 2);
                    twinCentres[f] = FScale(FAdd(FAdd(a, b), cc), 1.0 / 3.0);
                    sizes.Add(Math.Max(Math.Max(a.X, Math.Max(b.X, cc.X)) - Math.Min(a.X, Math.Min(b.X, cc.X)), Math.Max(Math.Max(a.Y, Math.Max(b.Y, cc.Y)) - Math.Min(a.Y, Math.Min(b.Y, cc.Y)), Math.Max(a.Z, Math.Max(b.Z, cc.Z)) - Math.Min(a.Z, Math.Min(b.Z, cc.Z)))));
                }
                sizes.Sort(); twinCell = Math.Max(twinReach, sizes.Count > 0 ? sizes[sizes.Count / 2] : twinReach);
                // native/haftwin.cpp builds this grid itself (HafNativeKernels.Twin.cs): the managed one stays empty then
                if (!HafNativeKernels.Available) for (int f = 0; f < faceCount; f++)
                {
                    Vec3 a = P(f, 0), b = P(f, 1), cc = P(f, 2);
                    PositionKey lo = CellOf(new Vec3 { X = Math.Min(a.X, Math.Min(b.X, cc.X)), Y = Math.Min(a.Y, Math.Min(b.Y, cc.Y)), Z = Math.Min(a.Z, Math.Min(b.Z, cc.Z)) }, twinCell);
                    PositionKey hi = CellOf(new Vec3 { X = Math.Max(a.X, Math.Max(b.X, cc.X)), Y = Math.Max(a.Y, Math.Max(b.Y, cc.Y)), Z = Math.Max(a.Z, Math.Max(b.Z, cc.Z)) }, twinCell);
                    long x1 = Math.Min(hi.X, lo.X + 40), y1 = Math.Min(hi.Y, lo.Y + 40), z1 = Math.Min(hi.Z, lo.Z + 40);   // a triangle 40x the median size is capped (a stray sliver)
                    for (long x = lo.X; x <= x1; x++) for (long y = lo.Y; y <= y1; y++) for (long z = lo.Z; z <= z1; z++)
                    { var k = new PositionKey { X = x, Y = y, Z = z }; if (!twinCells.TryGetValue(k, out List<int> l)) twinCells.Add(k, l = new List<int>()); l.Add(f); }
                }
                // THE CELL'S CANDIDATES, SIDE BY SIDE (2026-09-27, the Saleg's Revenge: 43 billion candidates in one
                // group, and the longest thing the fuse did). Two questions throw almost every candidate out - could any
                // point of it lie within reach, and does it face the other way - and both were answered by reaching into
                // three-million-entry arrays through the candidate's index: four cache misses per candidate, the loop
                // waiting on memory rather than on arithmetic. The same numbers are packed here in the order the cell is
                // walked, so the throwing-out reads straight down memory and only what survives it is looked up. In
                // float, and widened by what a float costs at the model's size, so it can only ever let a candidate
                // THROUGH to the exact tests, which are untouched and still decide.
                foreach (KeyValuePair<PositionKey, List<int>> kv in twinCells)
                {
                    List<int> l = kv.Value; var packed = new float[l.Count * 7];
                    for (int j = 0; j < l.Count; j++)
                    {
                        int g = l[j]; Vec3 tc = twinCentres[g]; Vec3 tu = twinUnit[g] ?? default(Vec3);
                        packed[j * 7] = (float)tc.X; packed[j * 7 + 1] = (float)tc.Y; packed[j * 7 + 2] = (float)tc.Z;
                        packed[j * 7 + 3] = (float)twinRadius[g];
                        packed[j * 7 + 4] = (float)tu.X; packed[j * 7 + 5] = (float)tu.Y; packed[j * 7 + 6] = (float)tu.Z;   // (0,0,0) for a degenerate face: the dot below then rejects it, as the null check does
                    }
                    twinPacked.Add(kv.Key, packed);
                }
            }
            Mark("belly+twin grid");
        }

        // the twin statistics of every island, measured BEFORE any direction flip (an island turned earlier in the loop
        // would present same-way normals to its twin island — the inner skin saw an already-turned outer skin)
        void MeasureTwins()
        {
            twinStats = new int[sheets.Count][];
            doubleWallSheet = new bool[sheets.Count];   // sheets ShowsOnlyItsBacks turned, for KeepDoubleWallFacesOnAFront
            deckDownSheet = new bool[sheets.Count];   // sheets the deck-wound-down rule turned; each sheet writes its own entry
            twinDist = new double[sheets.Count]; twinStraight = new double[sheets.Count];   // for the sheet's report line: mean twin distance as a fraction of the reach, mean |along| / distance (1 = straight in front or behind) — a skin reads ≤ 0.35 and ~0.9, a neighbour 0.7+
            // ENCLOSURE evidence (review of 7307fe2: six inward cubes around a seventh across air gaps gave the centre a twin
            // behind every face): the twins behind a cavity shell all belong to ONE other island whose bounding box contains
            // the shell — six neighbours are six twin islands, none containing the centre. Recorded here per island.
            var islandOf = sheetOf;   // the twins' owner is a SHEET (the enclosing skin is one sheet even where it meets its decks)
            var islandLo = new double[sheets.Count][]; var islandHi = new double[sheets.Count][];
            for (int ii = 0; ii < sheets.Count; ii++)
            {
                islandLo[ii] = new[] { double.PositiveInfinity, double.PositiveInfinity, double.PositiveInfinity }; islandHi[ii] = new[] { double.NegativeInfinity, double.NegativeInfinity, double.NegativeInfinity };
                foreach (int f in sheets[ii]) for (int c = 0; c < 3; c++) UpdateBounds(islandLo[ii], islandHi[ii], P(f, c));
            }
            enclosingIsland = new int[sheets.Count];   // the island holding the twins behind, when one island holds ≥ 90 % of them and its box contains this one; else -1
            if (HafNativeKernels.Available)
            {
                var faceFlat = new double[faceCount * 9];
                for (int f = 0; f < faceCount; f++) for (int c = 0; c < 3; c++) { Vec3 v = P(f, c); faceFlat[9 * f + 3 * c] = v.X; faceFlat[9 * f + 3 * c + 1] = v.Y; faceFlat[9 * f + 3 * c + 2] = v.Z; }
                HafNativeKernels.TwinCensus(faceFlat, flip, twinCell, twinReach, twinPad, FuseParallel.MaxDegreeOfParallelism, twinBest, twinProj, twinBestG);
            }
            else System.Threading.Tasks.Parallel.For(0, faceCount, FuseParallel,
                () => { int[] seen; return twinSeenPool.TryTake(out seen) ? seen : new int[faceCount]; },
                (f, loop, seen) => { TwinOfFace(f, seen); return seen; },
                seen => twinSeenPool.Add(seen));
            // The census has joined all workers. The remaining passes only need its results.
            twinCells = null;
            twinPacked = null;
            twinCentres = null;
            twinUnit = null;
            twinRadius = null;
            twinSeenPool = null;
            for (int ii = 0; ii < sheets.Count; ii++)
            {
                int partnered = 0, twinInFront = 0, twinBehind = 0;
                double distSum = 0, straightSum = 0;
                var behindBy = new Dictionary<int, int>();   // twin island -> twins-behind count
                foreach (int f in sheets[ii])
                {
                    int bestG = twinBestG[f];
                    if (bestG >= 0)
                    {
                        double best = twinBest[f], proj = twinProj[f];
                        partnered++; distSum += best / twinReach; straightSum += Math.Abs(proj) / best;
                        if (proj > 0) twinInFront++;
                        else { twinBehind++; int ti = islandOf[bestG]; behindBy[ti] = behindBy.TryGetValue(ti, out int bc) ? bc + 1 : 1; }
                    }
                }
                twinStats[ii] = new[] { partnered, twinInFront, twinBehind };
                twinDist[ii] = partnered > 0 ? distSum / partnered : 0; twinStraight[ii] = partnered > 0 ? straightSum / partnered : 0;
                enclosingIsland[ii] = -1;
                if (twinBehind > 0)
                {
                    int dom = -1, domCount = 0; foreach (KeyValuePair<int, int> kv in behindBy) if (kv.Value > domCount) { dom = kv.Key; domCount = kv.Value; }
                    if (dom >= 0 && dom != ii && domCount * 10 >= twinBehind * 9)
                    {
                        double pad = twinReach;   // the box of the enclosing island must contain this island's box (a skin's thickness of slack)
                        bool contains = true;
                        for (int c = 0; c < 3; c++) if (islandLo[dom][c] > islandLo[ii][c] + pad || islandHi[dom][c] < islandHi[ii][c] - pad) contains = false;
                        if (contains) enclosingIsland[ii] = dom;
                    }
                }
            }
            twinBest = null;
            Mark("twin stats");
        }

        void TwinOfFace(int f, int[] twinSeen)
        {
            twinBestG[f] = -1;
            if (twinUnit[f] == null) return;
            Vec3 nf = twinUnit[f].Value;
            Vec3 c = twinCentres[f]; PositionKey k = CellOf(c, twinCell); double best = double.PositiveInfinity; double proj = 0; int bestG = -1;
                int stamp = f + 1;
                float cxF = (float)c.X, cyF = (float)c.Y, czF = (float)c.Z;
                float nxF = (float)nf.X, nyF = (float)nf.Y, nzF = (float)nf.Z, reachF = (float)twinReach;
                for (long dx = -1; dx <= 1; dx++) for (long dy = -1; dy <= 1; dy++) for (long dz = -1; dz <= 1; dz++)
                {
                    var cellKey = new PositionKey { X = k.X + dx, Y = k.Y + dy, Z = k.Z + dz };
                    if (!twinCells.TryGetValue(cellKey, out List<int> l)) continue;
                    float[] packed = twinPacked[cellKey];
                    for (int j = 0; j < l.Count; j++)
                    {
                        int o = j * 7;
                        float pdx = packed[o] - cxF, pdy = packed[o + 1] - cyF, pdz = packed[o + 2] - czF;
                        float plim = reachF + packed[o + 3] + twinPad;
                        if (pdx * pdx + pdy * pdy + pdz * pdz > plim * plim) continue;         // nothing of it can lie within reach
                        if (nxF * packed[o + 4] + nyF * packed[o + 5] + nzF * packed[o + 6] > -0.94f) continue;   // not facing back at this face (the exact -0.95 decides below; this only lets more through)
                        int g = l[j];
                        if (g == f || twinSeen[g] == stamp) continue;
                        twinSeen[g] = stamp;
                        if (twinUnit[g] == null) continue;
                        Vec3 gc = twinCentres[g]; double reachG = twinReach + twinRadius[g];
                        double ddx = gc.X - c.X, ddy = gc.Y - c.Y, ddz = gc.Z - c.Z;
                        if (ddx * ddx + ddy * ddy + ddz * ddz > reachG * reachG) continue;   // too far for any point of g to lie within reach
                        if (FDot(nf, twinUnit[g].Value) > -0.95) continue;
                        Vec3 q = ClosestPointOnTriangle(c, P(g, 0), P(g, 1), P(g, 2)); Vec3 d = FSub(q, c); double dist = FLen(d);
                        if (dist < 1e-9 || dist > twinReach) continue;
                        double along = FDot(d, nf);
                        if (Math.Abs(along) < 0.5 * dist) continue;   // the twin must lie along the normal, not beside the face
                        if (dist < best) { best = dist; proj = along; bestG = g; }
                    }
                }
            twinBest[f] = best; twinProj[f] = proj; twinBestG[f] = double.IsPositiveInfinity(best) ? -1 : bestG;
        }

        // EVERY SHEET IS JUDGED ON ITS OWN, SO THEY ARE JUDGED AT ONCE (2026-09-27, the Saleg's Revenge: the group of
        // 87 parts spent 80 s of its 557 here, while the other twenty groups were long finished and seven cores sat
        // idle - a fuse is as long as its largest group). A sheet reads its own faces' winding and the shared,
        // finished tables (the twin statistics, measured before any flip; the parity colours; the column grid), and
        // writes its own faces' flips, its own report line and six run counters. Nothing it writes is read by another
        // sheet: the column walk stopped reading winding in PR #93, which is what makes the sheets independent. The
        // counters are per sheet, so the totals do not depend on the order they arrive in. 80 s -> 1.1 s.
        void JudgeSheet(int ii)
        {
            List<int> isl = sheets[ii];
            // a sheet's boundary is every face-edge without a partner: the rim, and the junctions where this sheet is the
            // branching face (a deck ends at the hull side; a hull side continues through it) — such a sheet is open
            var keys = new HashSet<long>(PairKeyComparer.Instance); int boundary = 0;
            foreach (int f in isl) for (int e = 0; e < 3; e++) { long key = fEdgeKeys[f * 3 + e]; if (key < 0) continue; keys.Add(key); if (partner[f * 3 + e] < 0) boundary++; }
            bool closed = boundary == 0 && keys.Count > 0;
            // signed volume about the island's own centroid, and how much the per-face cones agree on its sign
            var centroid = new Vec3 { X = 0, Y = 0, Z = 0 };
            foreach (int f in isl) centroid = FAdd(centroid, FAdd(FAdd(P(f, 0), P(f, 1)), P(f, 2)));
            centroid = FScale(centroid, 1.0 / (3.0 * isl.Count));
            double volume = 0, absVolume = 0, area = 0;
            foreach (int f in isl)
            {
                double v = FDot(FSub(P(f, 0), centroid), FCross(FSub(P(f, 1), centroid), FSub(P(f, 2), centroid))) / 6.0;
                if (flip[f]) v = -v;
                volume += v; absVolume += Math.Abs(v); area += 0.5 * FLen(FaceNormal(f));
            }
            double agreement = absVolume > 1e-12 * longest * longest * longest ? volume / absVolume : 0.0;
            // how much volume for its surface: a thin solid of thickness t over area A holds ~tA, so this is ~t/sqrt(A) —
            // a lap strip 0.01 over a 2x1 plate reads 0.001, a real plating region far more. Below the gate the
            // "volume" is a sheet's tiny curl and no judgement of facing.
            double thickness = area > 0 ? volume / Math.Pow(area, 1.5) : 0.0;
            // the inside-out score against the belly axis (what a flat sheet is judged by)
            double sum = 0; int n = 0;
            foreach (int f in isl)
            {
                Vec3 c = FScale(FAdd(FAdd(P(f, 0), P(f, 1)), P(f, 2)), 1.0 / 3.0);
                var radial = new Vec3 { X = 0, Y = c.Y - bellyY, Z = 0 };
                if (widthAxis == 0) radial.X = c.X - centreW; else radial.Z = c.Z - centreW;
                double rl = FLen(radial), nl = FLen(FaceNormal(f));
                if (rl < 1e-9 || nl < 1e-12) continue;
                sum += FDot(FaceNormal(f), radial) / (rl * nl); n++;
            }
            double score = n > 0 ? sum / n : 0.0;
            // HOW LEVEL, AND HOW HIGH (2026-09-20, the Confederate frigate's gun deck): area-weighted, so a big flat
            // surface decides and a few skirting faces do not.
            double upSum = 0, upArea = 0, ySum = 0, floorLowY = double.PositiveInfinity;
            foreach (int f in isl)
            {
                Vec3 nf = FaceNormal(f); double nlen = FLen(nf); if (nlen < 1e-12) continue;
                double a = 0.5 * nlen, up = nf.Y / nlen, cy = FScale(FAdd(FAdd(P(f, 0), P(f, 1)), P(f, 2)), 1.0 / 3.0).Y;
                upSum += up * a; upArea += a; ySum += cy * a;
                if (up > 0.5) floorLowY = Math.Min(floorLowY, Math.Min(P(f, 0).Y, Math.Min(P(f, 1).Y, P(f, 2).Y)));   // the FLOOR's lowest point
            }
            double upness = upArea > 0 ? upSum / upArea : 0.0;      // +1 = every face points up, -1 = down
            double islandY = upArea > 0 ? ySum / upArea : 0.0;
            // THE DECK'S HEIGHT IS WHERE ITS FLOOR REACHES DOWN TO (PR #80 review, two P2s). The whole sheet's mean
            // counts the rim in, and a rim lifts it: an inverted shallow hull averaged to just above floorY and read as
            // a deck. The floor faces' MEAN is no better: a V-bottom's panels slope up from the keel, their mean clears
            // the floor, and they are the hull bottom all the same. What a hull's floor does that a deck's never does
            // is reach the model's floor - so the evidence is the lowest VERTEX of the up-facing faces.
            double floorFaceY = double.IsPositiveInfinity(floorLowY) ? islandY : floorLowY;
            // DOUBLE-SKINNED SOLIDS (2026-09-17, the SS Romanic): the hull is two skins a few centimetres apart with
            // opposite normals, wound inside-out as a whole. Both rules above read ~0 on it (the cones of the two skins
            // cancel: agreement -0.01, thickness -0.0005; the radial score cancels the same way). What does not cancel:
            // for every face, on which side its twin lies. Material lies BEHIND an outward face, so a partnered face
            // whose twin sits in FRONT of it (along +normal, within `twinReach`) faces into the solid. The island is
            // double-skinned when at least half its faces have a twin; the majority of front-vs-behind decides.
            int partnered = twinStats[ii][0], twinInFront = twinStats[ii][1], twinBehind = twinStats[ii][2];
            bool doubleSkin = partnered * 2 >= isl.Count && partnered > 0 && Math.Abs(twinInFront - twinBehind) * 10 > partnered * 4;   // decided when 70/30 or clearer
            // ENCLOSED: a twin BEHIND at least 90 % of the faces — the containment a cavity shell has (the outer skin
            // surrounds it on every side) and a neighbouring solid never has (twins only on the sides that touch: four
            // inward cubes 5 mm apart gave the central one twins behind 6 of 12 faces, and the veto kept it inside out —
            // review of a043f8e). Only an enclosed island may veto a volume reversal.
            bool enclosed = twinBehind * 10 >= isl.Count * 9 && enclosingIsland[ii] >= 0;   // …AND one enclosing island holds those twins and boxes this one in
            bool reverse = false, asAuthored = false, reversalVetoed = false; string vetoNote = "";
            bool deckRule = false, doubleRule = false; List<int> keptOnFront = null;   // the deck-wound-down rule turned this sheet; its faces that lie on a front and keep their winding
            if (notOrientable[ii]) { }   // kept as authored means KEPT: no whole-island reversal either — a volume or score read off a surface with no consistent winding is noise (review of 0097bd5: the reversed Möbius band came back "6 of 6 rewound")
            // the twin rule is a TIE-BREAKER (review of 9cacd9f): from inside a gap, air between two solids looks exactly
            // like a skin of material, so four cubes 5 mm apart read "twin in front" on every facing side. A closed
            // island's volume and an open island's confident volume decide first; only where both are inconclusive
            // does the twin evidence speak, and after it the inside-out score.
            // …and the one thing twin evidence MAY do against a confident volume is VETO a reversal: a closed cavity
            // shell (the inner skin of a hollow solid) has a negative volume yet every twin BEHIND it — it already faces
            // away from the material, and turning it would point it into the wall (review of e595844).
            else if (closed) { reverse = volume < 0 && !enclosed; if (reverse) System.Threading.Interlocked.Increment(ref closedReversed); }
            else
            {
                System.Threading.Interlocked.Increment(ref openJudged);
                bool volumeConfident = Math.Abs(agreement) > 0.5 && Math.Abs(thickness) > VolumeThicknessGate;
                // THE LAST RESORT, and where a deck used to be lost (2026-09-20). The radial score asks "does this
                // point away from the hull's belly line", which is right for plating and wrong for a deck BELOW that
                // line: the frigate's belly sits at 2.59 (a quarter up a model whose sails own most of its height and
                // area) while its three gun-deck islands lie at 0.61, 2.06 and 2.53, every face pointing up — they
                // scored -0.67 and were reversed whole, 88 % of the deck see-through from above. A LEVEL sheet above
                // the hull's floor and ALREADY FACING UP is therefore not asked that question: it is a deck and needs no
                // correction. The rule is deliberately one-sided. Turning every level sheet up was tried first and was
                // too strong: the frigate's two 11.4 x 5.2 zero-thickness plates over the boat deck are authored facing
                // DOWN, to be seen from below, and facing them up draped a blank sheet over the deck (user: "the flat
                // blanket"). Keeping every level sheet as authored was tried next and was too weak: it left the sheets
                // that genuinely face a hull's interior uncorrected, which four of this file's own tests pin down.
                // Down-facing level sheets therefore keep going through the evidence that was there before.
                // Below the floor (bottom plating) and for anything not level, the radial score stands. Twin evidence
                // still decides first, so a double-skinned deck keeps its underside.
                //
                // A DECK WITH A RIM (2026-09-22, SMS Wespe's gun platform: 242 of the 251 see-through cells on the whole
                // fused deck came from this one 281-face sheet). Bulwark and coaming faces make a deck sheet a shallow
                // TRAY, and a tray seen from above is the same surface as an open box wound inside out: its floor faces
                // its own centroid, so the signed volume is confidently NEGATIVE ("volume agreement -1.00 thickness
                // -0.0533, inside-out score +0.51: reversed whole") and the rim drags the area-weighted levelness under
                // the 0.8 gate (0.57 here). What tells the two apart is HEIGHT: a hull wound inside out lies at the
                // model's floor, below the belly line by construction (the belly is the 25th height percentile); a
                // rimmed deck above the belly line is a deck. So above the belly, "facing up on balance" is enough, and
                // a deck by either reading is exempt from a NEGATIVE volume verdict - only that one. A confident
                // POSITIVE volume still settles a deck as kept, ahead of the twin rule: on the Romanic, seven decks
                // reading "agreement +1.00, score +0.63" were turned over the moment the volume stopped protecting
                // them, by a twin-in-front majority. And the exemption never reaches past the twin rule, which a
                // double-skinned slab's underside still needs (A_double_skinned_solid_is_judged_by_which_side...).
                // `floorY` is a percentile, not the minimum, so "above the floor" carries a margin of a twentieth
                // of the floor-to-belly rise: a hull's own bottom plating never clears it, the frigate's gun deck at
                // 0.61 over a floor of -5 clears it by a mile.
                double floorMargin = 0.05 * Math.Max(0.0, bellyY - floorY);
                bool deckFacingUp = (upness > 0.8 && floorFaceY > floorY + floorMargin) || (upness > 0.5 && floorFaceY > bellyY);
                bool doubleWall = partnered * 2 >= isl.Count && partnered > 0;   // twinned on most faces; doubleSkin is this AND a decided vote
                // the undecided double wall is asked FIRST, ahead of the volume: its volume is as much noise as its
                // score (the deck plating round the Wespe's hatch, 96 faces, 48 twins in front / 48 behind, read a
                // confident -0.70 and was reversed whole - see below)
                // ...AND ONLY WHILE ITS AUTHOR CAN BE BELIEVED (2026-12-31, the Rodina's secondary turrets, user: "some of the
                // secondary turrets remain partially transparent after fusion"). See ShowsOnlyItsBacks.
                if (doubleWall && !doubleSkin)
                {
                    // TURNED ONLY WITH THE BOX ("Turn double walls stored inside out", off by default). Always on, it moved 13 goldens of
                    // the Bake Tests' Workshop row. Without it the sheet is kept, written as it always was, and counted for the report.
                    double backShare = 0; bool showsBacks = joinMinor[ii] < 0 && ShowsOnlyItsBacks(isl, out backShare);
                    if (showsBacks && !turnDoubleWalls) System.Threading.Interlocked.Increment(ref doubleWallsLeft);
                    if (showsBacks && turnDoubleWalls)
                    {
                        reverse = doubleRule = true;
                        vetoNote = string.Format(System.Globalization.CultureInfo.InvariantCulture, " (a double wall wound inside out: seen from outside it shows its backs, {0:0}% of its surface, and next to no fronts)", 100.0 * backShare);
                    }
                    else asAuthored = true;
                }
                else if (volumeConfident && (volume >= 0 || !deckFacingUp)) reverse = volume < 0 && !enclosed;
                else if (doubleSkin) reverse = twinInFront > twinBehind;
                else if (deckFacingUp) reverse = false;         // a deck, already facing up: nothing to correct
                else
                {
                    reverse = score < -0.25;
                    // AN UNDERSIDE (2026-09-26, HMS Svea's fighting top, user: "the crow's nest is transparent from
                    // below after the fuse"). The radial score asks "does this face point away from the hull's belly
                    // line", and every face high above that line that points DOWN answers no: the flared underside of
                    // the mast top - 742 faces, all facing down, split into 660 sheets of one or two faces at the exact
                    // weld - scored -1.00 apiece and was reversed whole (351 faces turned up; measured on the fuse, and
                    // a wider weld turned more, not fewer). But what makes it an underside is plain in the geometry:
                    // the platform's floor lies a few units ABOVE it and the deck lies far BENEATH it, and a face is
                    // seen from the side with the room. So before a down-facing sheet above the belly is turned on the
                    // score alone, its down-facing faces are asked what is above and below them, along the column:
                    // a ceiling close above and at least three times that much air beneath is an underside, and it
                    // keeps its authored facing. A FLOOR MUST ACTUALLY BE THERE (review of PR #93, and an outside
                    // reviewer's, independently): an empty column beneath reads as +inf, which cleared a "three times
                    // as much air" test trivially and kept a wrongly wound sheet cantilevered past the hull - and the
                    // report then printed a floor distance nothing had been hit at. No floor, no underside.
                    // AND WHAT IT LANDS ON MUST BE ABOVE THE BELLY LINE (the Teutonic's
                    // promenade deck, the same day's drill): a deck authored facing down under a higher deck also has a
                    // ceiling close above and room below it - but that room is the hull's INSIDE. The ray down from it
                    // lands on the bottom plating, and that plating is read as authored: its back on a hull wound the
                    // right way, its FRONT on one wound inside out or on the inner skin of a double hull (the Teutonic's
                    // group U: 185 faces kept on a "floor 9.9 beneath" that was the hull's bottom). What a hull's bottom
                    // always is, is LOW: at the model's floor, below the belly line by construction. The deck under the
                    // Svea's flare lies far above it. So the thing beneath must show its front AND lie above the belly
                    // line, or the sheet is a deck and the score turns it, as master did (684 faces on the Teutonic's
                    // X, see-through from above with the distance test alone). Deliberately one-sided and narrow: a
                    // deck authored facing down has the sky above it (no ceiling), an inside-out hull bottom faces up,
                    // side plating is not level - all still go through the score exactly as before. Faces are sampled
                    // evenly, at most 64 of them.
                    // THE GATES STAY WHERE THE GEOMETRY PUT THEM (review of PR #93, measured). Two tightenings were
                    // tried and reverted, because a mast top's flare is a shallow CONE: its faces point down and
                    // outward together, so neither the sheet nor the face reads as level by the 0.5 gate deckFacingUp
                    // uses, and the platform above the lower part of the flare is tens of units up. Asking for 0.5
                    // cost 142 of the Svea's 226 recovered ray cells and a ceiling bounded to a fiftieth of the
                    // model's height cost another 44; the rule's real guard is what lies beneath, which costs nothing.
                    if (reverse && upness < -0.3 && islandY > bellyY)
                    {
                        var own = new HashSet<int>(isl);   // a stepped underside must not see its own lower faces beneath it
                        int keepVotes = 0, turnVotes = 0, insideBelow = 0, noFloor = 0, stride = (isl.Count + 63) / 64;
                        double aboveSum = 0, belowSum = 0;
                        for (int k = 0; k < isl.Count; k += stride)
                        {
                            int f = isl[k]; Vec3 nf = FaceNormal(f); double nl = FLen(nf);
                            if (nl < 1e-12 || nf.Y > -0.3 * nl) continue;
                            double above = Column(f, true, own), below = Column(f, false, own);
                            if (double.IsPositiveInfinity(above)) { turnVotes++; continue; }   // nothing over it: a deck wound down, not an underside
                            if (double.IsPositiveInfinity(below)) { noFloor++; turnVotes++; continue; }               // nothing beneath at all: no evidence either way, and never an underside
                            double landingY = (P(f, 0).Y + P(f, 1).Y + P(f, 2).Y) / 3.0 - below;
                            if (landingY <= bellyY) { insideBelow++; turnVotes++; continue; }                         // it lands on the hull's bottom, which is low by construction: a deck, not an underside
                            if (below >= 3.0 * above) { keepVotes++; aboveSum += above; belowSum += below; } else turnVotes++;
                        }
                        if (keepVotes > 0 && keepVotes >= 2 * turnVotes)
                        {
                            reverse = false; reversalVetoed = true; System.Threading.Interlocked.Increment(ref undersidesKept);
                            vetoNote = string.Format(System.Globalization.CultureInfo.InvariantCulture, " (an underside: {0} of {1} down-facing faces have a ceiling {2:0.#} above and a floor {3:0.#} beneath)", keepVotes, keepVotes + turnVotes, aboveSum / keepVotes, belowSum / keepVotes);
                        }
                        else if (noFloor > 0 && noFloor >= insideBelow)
                            vetoNote = string.Format(System.Globalization.CultureInfo.InvariantCulture, " (not an underside: {0} of {1} down-facing faces have nothing beneath them)", noFloor, keepVotes + turnVotes);
                        else if (insideBelow > 0)
                            vetoNote = string.Format(System.Globalization.CultureInfo.InvariantCulture, " (not an underside: {0} of {1} down-facing faces have the hull's inside beneath them)", insideBelow, keepVotes + turnVotes);
                    }
                    // A DECK WOUND DOWN THAT THE SCORE KEEPS (2026-12-01, the Bomb Ketch's brig, user: "the deck has
                    // become transparent"). The mirror of the 2026-09-20 rule above: the belly line lies at 7.45 on a
                    // ship whose weather deck lies at 4.51 (its masts and open sails are most of its height), and below
                    // that line a face pointing DOWN points away from it - "outward", score +0.90, kept. The deck is
                    // authored facing down under double-sided materials. Its volume reads +0.96 of agreement, which
                    // would keep it too, on a thickness of 0.0082, under the 0.01 gate; it has no twin; and the last
                    // resort left it as it was: 991 of the fused ship's 1,292 see-through ray cells from above (a grid
                    // of 0.25). The comment below says a sheet showing its backs, "a deck authored down", is still
                    // turned; below the belly line nothing turned it.
                    // What a deck wound down shows is the view from above, against the whole model: its backs lie OPEN
                    // TO THE SKY, and something lies BENEATH them - the hull it closes. Bottom plating has the decks
                    // over it, or it is the lowest thing in its column (an open boat, a hold open to the sky): nothing
                    // beneath, kept; and where it has a keel plank beneath it, it lies at the model's floor, which this
                    // rule does not reach (by the sheet's mean height, as the underside rule above reads it; a sheet
                    // level enough to be asked has no rim to speak of). So a level sheet facing down, above the floor,
                    // that the score would keep is asked face by face, at the face's centroid:
                    //   * nothing over it, something beneath it: a vote to turn;
                    //   * the other skin of a slab close behind it (a twin BEHIND, the double-skin rule's evidence, read
                    //     face by face), or nothing over it and nothing beneath it: a vote to keep;
                    //   * it lies on a face that shows the sky its front (LiesOnAFront; a copy doubled on the same
                    //     corners is the plainest case): no vote, and not turned with its sheet either - the pair
                    //     already shows the sky a front, and the hidden-twin pass leaves the face out as before;
                    //   * anything else over it: no vote. Covered is no evidence. A rim does not vote.
                    // Turned when the surface voting to turn is three times the surface voting to keep AND a quarter of
                    // the sheet's down-facing surface. By area: a deck is a few large faces.
                    // WHAT THE DRILLS AND THE REVIEW OF PR #330 REFUSED, each a fixture now:
                    //   * The Steam Frigate: a 40-face underside of a slab, 12 of its faces with the slab's top a hair
                    //     behind them, turned whole on ONE face past the edge. Hence the twin's vote.
                    //   * One open face turned a hundred covered ones where the slab's top lay beyond the twin reach or
                    //     in another group, and where the slab's edge band was in the sheet the band came out facing
                    //     INWARD (a platform's fascia). Hence the quarter. The brig's deck is open on 38 % of its
                    //     surface, with sails over much of the rest; the reviewer's slabs on 1.5 to 7 %.
                    //   * HMS Roberts: down-facing faces lying in the plane of an up-facing deck read as open, because
                    //     the column does not see what is nearer than its skin. The hidden-twin pass undid the turn where
                    //     the face lay wholly on a deck of its own group at weld 0, and nowhere else: 0.01 past the
                    //     deck's edge, a deck in another group, any non-zero weld - each gave two surfaces facing the sky
                    //     in one plane. Hence LiesOnAFront.
                    //   * An UNDERSIDE the rule above has just kept is not asked again: its veto holds with up to a
                    //     third of the sampled faces past the edge of their ceiling.
                    //   * The veto below ("seen from above it shows more fronts than backs") counts FACES and took back
                    //     the turn of a deck with a finely cut ledge. It is not asked of this rule's turn, which has
                    //     asked the view from above itself, by area.
                    // WHAT IT COSTS: a plate authored facing down ON PURPOSE over a deck, to be seen from below (the
                    // frigate's "flat blanket"), is the same picture and is turned up, as it already was above the belly
                    // line. The Model Cutter's X mark removes one that is in the way; the Vehicle Lab's Flip role turns
                    // a part back. WHAT IT DOES NOT REACH: a sheet under cover (a sail overhead is cover), a sheet whose
                    // volume is confident, a deck that carries its rim in its sheet (levelness short of -0.8).
                    if (!reverse && !reversalVetoed && upness < -0.8 && islandY > floorY + floorMargin)
                    {
                        double openOver = 0, honest = 0, downArea = 0; int openFaces = 0, levelFaces = 0;
                        foreach (int f in isl)
                        {
                            Vec3 nf = FaceNormal(f); double nl = FLen(nf);
                            if (nl < 1e-12 || nf.Y > -0.5 * nl) continue;                     // a rim does not vote: the question is asked of the faces that face down
                            levelFaces++; downArea += 0.5 * nl;
                            if (twinBestG[f] >= 0 && twinProj[f] < 0) { honest += 0.5 * nl; continue; }   // material behind it: the underside of a slab, facing out of it
                            if (!Exposed(f, true)) continue;                                  // something over it: no evidence
                            if (LiesOnAFront(f)) continue;                                      // it lies on a front, not open to the sky
                            if (Exposed(f, false)) { honest += 0.5 * nl; continue; }          // the lowest thing there: plating that honestly faces down
                            openOver += 0.5 * nl; openFaces++;
                        }
                        if (openOver > 0 && openOver >= 3.0 * honest && 4.0 * openOver >= downArea)
                        {
                            reverse = true; deckRule = true;
                            // Voting only asks exposed faces. Once the sheet turns, preserve EVERY down-facing face
                            // on an opaque front, including those under cover or with a twin behind them. Only a
                            // confirmed turn pays for these additional queries.
                            foreach (int f in isl)
                            {
                                Vec3 nf = FaceNormal(f); double nl = FLen(nf);
                                if (nl < 1e-12 || nf.Y >= 0 || !LiesOnAFront(f)) continue;
                                if (keptOnFront == null) keptOnFront = new List<int>();
                                keptOnFront.Add(f);
                            }
                            vetoNote = string.Format(System.Globalization.CultureInfo.InvariantCulture, " (a deck wound down: {0} of {1} down-facing faces, {2:0}% of that surface, lie open to the sky with the model beneath them)", openFaces, levelFaces, 100.0 * openOver / downArea);
                        }
                    }
                }
                // SEEN FROM ABOVE BEFORE REVERSED (2026-09-24, the Wespe's stern companionway, group G): a 47-face
                // open well - walls facing into the well, floor and steps facing up, as the source has it - whose
                // cones about its own centroid read a confident -0.85, and the volume rule reversed it whole: walls
                // into the deck, floor down, 3,733 ray cells see-through, the stairs visible through the wall (on
                // master too; the user's regrouping did not touch it). A well is judged by what it shows the sky, as
                // a deck is: as it stands it shows up-facing faces to the sky and no backs, and turning it would turn
                // every one of them down. So a reversal of an open sheet is vetoed when the sheet already shows more
                // fronts than backs from above (level faces, against the whole model). An up-facing face counts only
                // when something lies BELOW it as well: an upturned boat's bottom faces up and sees the sky exactly as a
                // well's floor does, and what tells them apart is the hull beneath the well (the tray-at-the-floor and
                // V-bottom fixtures: exposed from below, still turned). The deck exemption above stays - it needs no
                // exposure query - and a sheet showing its backs (a deck authored down) is still turned.
                // A JOIN MINORITY IS NOT TURNED WITH ITS SHEET (2026-09-25, the Teutonic's groups T and D): a minority
                // the parity walk kept because it shows its front to the sky is right by that evidence, and a reversal
                // the direction pass then applies to the whole sheet is judged on the majority - on master the two
                // wrongs cancelled (minority recoloured, then reversed back up); with the join kept, reversing it whole
                // turned the kept faces down (18 cells). So the reversal skips the kept minority, and the veto below
                // counts only the faces the reversal would turn.
                // NOT ASKED OF A DECK WOUND DOWN (2026-12-01, review of PR #330): that rule has just asked the view from
                // above itself, by AREA, and this veto counts faces - a deck of two faces with a narrow ledge cut into six
                // read six fronts against two backs, and the turn was taken back (64 of surface against 3.2).
                // NOR OF A DOUBLE WALL STORED INSIDE OUT (2027-01-01, review of PR #436): that rule has asked thirty views by area; two
                // faces of a brim, a hundredth of the sheet, took its turn back here, and the unticked report had promised it.
                if (reverse && !deckRule && !doubleRule)
                {
                    int upExposed = 0, downExposed = 0;
                    foreach (int f in isl)
                    {
                        if (joinMinor[ii] >= 0 && parityOf[f] == joinMinor[ii]) continue;
                        Vec3 nf = FaceNormal(f); double nl = FLen(nf); if (nl < 1e-12 || Math.Abs(nf.Y) < 0.5 * nl) continue;
                        if (!Exposed(f, true)) continue;
                        if (nf.Y > 0) { if (!Exposed(f, false)) upExposed++; } else downExposed++;
                    }
                    // DECISIVE, three to one: the frigate's 6,559-face gun-deck sheet read 358 up-facing against 332
                    // backs and the veto kept it where master's reversal had been the better call (measured, +5 cells);
                    // the well read 15 against 0. A near-even vote is no evidence and the verdict above stands.
                    if (upExposed >= 3 * downExposed && upExposed > 0) { reverse = false; reversalVetoed = true; System.Threading.Interlocked.Increment(ref reversalsVetoed); vetoNote = string.Format(System.Globalization.CultureInfo.InvariantCulture, " (seen from above it shows {0} up-facing faces and {1} backs: a reversal would turn them down)", upExposed, downExposed); }
                }
                // A folded broadside is a shallow tray seen horizontally: its own centroid gives a negative
                // volume even when it already faces the exterior (Protected Cruiser's rectangular hull opening).
                // Ask the side actually exposed to the outside, not the radial score alone. Hidden cavity walls
                // do not vote; inward-facing hull sides show backs and remain eligible for reversal.
                if (reverse && !doubleRule && volumeConfident && volume < 0)
                {
                    double frontArea = 0, backArea = 0; int fronts = 0, backs = 0;
                    foreach (int f in isl)
                    {
                        if (joinMinor[ii] >= 0 && parityOf[f] == joinMinor[ii]) continue;
                        Vec3 nf = FaceNormal(f); double nl = FLen(nf), nw = Horizontal(nf, widthAxis);
                        if (nl < 1e-12 || Math.Abs(nw) < 0.5 * nl) continue;
                        Vec3 c = FScale(FAdd(FAdd(P(f, 0), P(f, 1)), P(f, 2)), 1.0 / 3.0);
                        double side = Horizontal(c, widthAxis) - centreW;
                        if (Math.Abs(side) < 1e-9 || !ExposedFromSide(f, widthAxis, side > 0)) continue;
                        if (nw * side > 0) { frontArea += nl; fronts++; } else { backArea += nl; backs++; }
                    }
                    if (frontArea > 0 && frontArea >= 3 * backArea)
                    {
                        reverse = false; reversalVetoed = true;
                        System.Threading.Interlocked.Increment(ref sideReversalsVetoed);
                        vetoNote = string.Format(System.Globalization.CultureInfo.InvariantCulture,
                            " (seen from the side it shows {0} fronts and {1} backs, at least 3:1 by area: a reversal would turn the exterior inward)", fronts, backs);
                    }
                }
                if (reverse) System.Threading.Interlocked.Increment(ref openReversed);
                if (reverse && doubleRule) { doubleWallSheet[ii] = true; System.Threading.Interlocked.Increment(ref doubleWallsTurned); }
            }
            // A DOUBLE WALL WITH AN UNDECIDED VOTE IS LEFT AS AUTHORED (unless ShowsOnlyItsBacks and the box is ticked), parity flips included (2026-09-24, the Wespe's
            // companionway). The stairwell is doubled the way the gun was (every face has an opposite partner a
            // quarter of the reach away) but the copies are not coincident, so the coincidence rule does not see
            // them; and as on the gun's ring, the copies swap roles at the fold: the landing's up-facing faces belong
            // to the copy that faces the well on the walls. Two things then went wrong at once. The parity walk read
            // each copy as inconsistent at the fold and turned 38 of its 77 faces; and the twin vote (33 in front /
            // 44 behind, short of 70/30) fell through to the radial score, -0.27 against the -0.25 line, which turned
            // the sheet whole - walls in, landing back up: the stairwell showed the hull's insides from above. Keeping
            // the sheet but not the parity flips left the landing facing down instead (49 ray cells, measured).
            // The radial score judges a SINGLE skin, and parity a surface with ONE right side; a sheet the twin
            // evidence already describes as double-walled is neither. Its author saw the skin that is visible, and
            // the source, which is the reference, renders it. So every face keeps its authored winding.
            // And the VOLUME is no better a judge of it (the same day, the user's regrouping): the deck plating round
            // the hatch came out as a 96-face sheet, 48 twins in front / 48 behind, whose signed volume read a
            // confident -0.70 - half of it is one copy and half the other, wound opposite ways, so the cones agree
            // on a sign that means nothing - and the volume rule, which comes first for a single skin, reversed it
            // whole: 146 ray cells of deck see-through from above. An undecided double wall is asked before the
            // volume. A DECIDED vote (doubleSkin) still goes to the volume first, as the tie-breaker note says: from
            // inside a gap, air between two solids looks like a skin, and those all vote one way.
            if (asAuthored)
            {
                foreach (int f in isl) flip[f] = false;
                System.Threading.Interlocked.Increment(ref asAuthoredSheets);
            }
            if (reverse) foreach (int f in isl) { if (joinMinor[ii] >= 0 && parityOf[f] == joinMinor[ii]) continue; flip[f] = !flip[f]; }
            if (reverse && deckRule)
            {
                // the faces of a deck wound down that lie on a front keep the winding they had (see the rule), and the sheet
                // is marked for the count only here, where the verdict is final
                if (keptOnFront != null) foreach (int f in keptOnFront) { if (joinMinor[ii] >= 0 && parityOf[f] == joinMinor[ii]) continue; flip[f] = !flip[f]; }
                deckDownSheet[ii] = true;
            }
            islandRule[ii] = string.Format(System.Globalization.CultureInfo.InvariantCulture, "{0}, volume agreement {1:+0.00;-0.00} thickness {2:+0.0000;-0.0000}, inside-out score {3:+0.00;-0.00}, level {6:+0.00;-0.00} at y {7:0.##}{5}: {4}",
                closed ? "closed" : "open", agreement, thickness, score, notOrientable[ii] ? "not judged" : reverse ? "reversed whole" + vetoNote : asAuthored ? "double wall, kept as authored" : reversalVetoed ? "kept" + vetoNote : "kept",
                partnered > 0 ? string.Format(System.Globalization.CultureInfo.InvariantCulture, ", double skin {0:0}% twinned ({1} twin in front / {2} behind, at {3:0.00} of reach, {4:0.00} straight)", 100.0 * partnered / isl.Count, twinInFront, twinBehind, twinDist[ii], twinStraight[ii]) : "", upness, islandY);
        }

        // A DOUBLE WALL WOUND INSIDE OUT (2026-12-31, the battleship Rodina). Keeping an undecided double wall as authored
        // rests on "its author saw the skin that is visible". That fails where a download is double-sided throughout: its
        // author never saw a winding at all. The Rodina is stored inside out nearly everywhere; the fuse turned the
        // ship round its six secondary turrets and left their shells, 329 faces each with a lining behind part of them
        // and fittings before another part (116 twins in front / 65 behind), "as authored": see-through in the Lab.
        // Neither the volume nor the score may answer for such a sheet (see the note at asAuthored). What may is the view
        // from outside, against the whole model (SeenFrom): from the game's cameras (CoveredViews), from straight below and
        // level from the four sides. A sheet that shows its backs there and next to no fronts is turned,
        // when the Fuser's box asks for it (turnDoubleWalls).
        //   * by area, at each face's centroid, in the AUTHORED winding, a face once as a front and once as a back;
        //   * a face open on both sides (a lone bulwark, the underside of a platform past the edge of its top skin) gives
        //     one front and one back: no evidence for a turn;
        //   * a back that lies on another surface's front is not seen (LiesOnAFront), whoever owns that surface;
        //   * of the backs, as much again as the least share must be seen by a CAMERA: below and level are asked for fronts and add to
        //     the backs, but do not turn a sheet alone. A right deck under a hatch of a hull without a bottom showed its
        //     backs from below, and its fronts through the hatch at no face's centroid (review of PR #436);
        //   * the faces of a turned sheet that lie on a front keep their winding (KeepDoubleWallFacesOnAFront);
        //   * a sheet in which the parity walk turned a face has no single authored side: not asked, kept as before.
        // WHAT THE REVIEW REFUSED (the first cut asked straight up, down and to both sides only, each a fixture now): a
        // right floor under a roof with nothing beneath it showed its backs from below and its fronts to no straight
        // view; the right inner skin of a gun tub that stands above its outer one showed its backs sideways and its
        // fronts only over the far wall; an inner wall whose outer skin lies in the same plane read as open; and of two
        // rings both stored inside out only the outer was seen and turned, which opened a view through both. The materials'
        // doubleSided flag is not read: converters write it either way.
        const double DoubleWallBackShare = 0.05;   // of the sheet's surface: less is a sliver seen past an edge
        static readonly double[] DoubleWallViews = CoveredViews.Concat(new[] { 0.0, -1, 0,  1, 0, 0,  -1, 0, 0,  0, 0, 1,  0, 0, -1 }).ToArray();
        bool ShowsOnlyItsBacks(List<int> isl, out double backShare)
        {
            backShare = 0;
            double fronts = 0, backs = 0, cameraBacks = 0, area = 0;
            foreach (int f in isl) { if (flip[f]) return false; area += FLen(FaceNormal(f)); }
            foreach (int f in isl)
            {
                Vec3 nf = FaceNormal(f); double nl = FLen(nf); if (nl < 1e-12) continue;
                Vec3 unit = FScale(nf, 1.0 / nl); bool front = false, back = false, covered = false, camera = false;
                for (int w = 0; w < DoubleWallViews.Length && !(front && (back || covered)); w += 3)
                {
                    var d = new Vec3 { X = DoubleWallViews[w], Y = DoubleWallViews[w + 1], Z = DoubleWallViews[w + 2] };
                    double facing = FDot(unit, d);
                    if (Math.Abs(facing) < CoveredFacing || (facing > 0 ? front : back || covered) || !SeenFrom(f, d)) continue;
                    if (facing > 0) front = true;
                    else if (LiesOnAFront(f, FScale(unit, -1.0))) covered = true;
                    else { back = true; camera = w < CoveredViews.Length; }   // the cameras are asked first
                }
                if (front) { fronts += nl; if (10.0 * fronts > area) return false; }   // more fronts than any backs could outweigh
                if (back) { backs += nl; if (camera) cameraBacks += nl; }
            }
            if (area <= 0) return false;
            backShare = backs / area;
            return cameraBacks >= DoubleWallBackShare * area && backs >= 10.0 * fronts;
        }

        // THE FACES OF A TURNED DOUBLE WALL THAT LIE ON A FRONT KEEP THEIR WINDING (2027-01-01, review of PR #436), as a deck's do:
        // turned, they would look the same way as that front in one plane. The review's room has its outer skin in its
        // own plane, with one wall of that skin missing: the open wall's backs turned the sheet, and the three walls under the
        // skin with it. Asked once every sheet is judged, on the winding they all have then, and the faces this rule turned
        // are no front for one another: two skins in one plane, both stored inside out, must not both be turned back.
        int KeepDoubleWallFacesOnAFront()
        {
            if (doubleWallsTurned == 0) return 0;
            var turned = new bool[faceCount]; var asked = new List<int>();
            for (int ii = 0; ii < sheets.Count; ii++) if (doubleWallSheet[ii]) foreach (int f in sheets[ii]) if (flip[f]) { turned[f] = true; asked.Add(f); }
            TriBvh fronts = BuildFronts(flip, turned);
            var keep = new bool[asked.Count];
            System.Threading.Tasks.Parallel.For(0, asked.Count, FuseParallel, k =>
            {
                Vec3 nf = FaceNormal(asked[k]); double nl = FLen(nf);   // as turned: does a front look the same way here?
                keep[k] = nl >= 1e-12 && LiesOnAFront(asked[k], FScale(nf, 1.0 / nl), fronts);
            });
            int kept = 0;
            for (int k = 0; k < keep.Length; k++) if (keep[k]) { flip[asked[k]] = false; kept++; }
            return kept;
        }

        void JudgeDirections()
        {
            flipAtJudge = (bool[])flip.Clone();   // the winding the direction pass starts from, for LiesOnAFront: read by every sheet, changed by none
            System.Threading.Tasks.Parallel.For(0, sheets.Count, FuseParallel, JudgeSheet);
            twinProj = null;
            twinBestG = null;
            Mark("direction");
            // TWINS KEEP THEIR AUTHORED WINDING (2026-09-24, the Wespe's gun, second cut). Kept apart, the two copies were
            // still judged as two sheets - and each copy is only MOSTLY one way: at the reinforce ring, where the surface
            // folds back into the barrel, the outward face belongs to the other copy than everywhere else, and the parity
            // walk sees that fold as consistent. Reversing copy B whole (volume -0.92) turned its ring faces in beside copy
            // A's, and the ring's underside vanished from below. But an authored opposite pair IS already two-sided: one
            // face each way at every position, whichever copy holds which. No reversal can improve it and any reversal of
            // one copy alone breaks it. So a twin face keeps exactly the winding it was authored with - consistency pass
            // and direction verdict both undone - and the part renders as its source did, which is the reference.
            // Done HERE, before any count is taken (review of PR #82, P3): FacesRewound and the per-part line count what
            // is actually turned in the output.
            int twinsRestored = 0;
            for (int f = 0; f < faceCount; f++) if (twinFace[f] && flip[f]) { flip[f] = false; twinsRestored++; }
            int doubleWallFacesKept = KeepDoubleWallFacesOnAFront();
            if (fromAboveKept + reversalsVetoed > 0) plan.FromAboveLine = string.Format(System.Globalization.CultureInfo.InvariantCulture,
                "from above: {0} sheet(s) whose parity minority shows its authored front to the sky keep their authored winding - a join is not a winding error; {1} reversal(s) of an open sheet vetoed because the sheet already shows more fronts than backs to the sky", fromAboveKept, reversalsVetoed);
            if (sideReversalsVetoed > 0) plan.FromAboveLine = (plan.FromAboveLine == null ? "" : plan.FromAboveLine + "\n") +
                "from the side: " + sideReversalsVetoed + " open-volume reversal(s) vetoed because the exposed broadside already faces outward";
            if (sideJoinsKept > 0) plan.FromAboveLine = (plan.FromAboveLine == null ? "" : plan.FromAboveLine + "\n") +
                "side joins: " + sideJoinsKept + " sheet(s) keep their authored parity minority because the exposed broadside already faces outward";
            if (undersidesKept > 0) plan.UndersideLine = string.Format(System.Globalization.CultureInfo.InvariantCulture,
                "undersides: {0} down-facing sheet(s) above the belly line keep their authored facing - a ceiling close above and air beneath is what an underside looks like, not an inside-out skin", undersidesKept);
            if (doubleWallsTurned > 0) plan.FromAboveLine = (plan.FromAboveLine == null ? "" : plan.FromAboveLine + "\n") +
                "double walls wound inside out: " + doubleWallsTurned + " sheet(s) that show the outside their backs and next to no fronts are turned whole" +
                (doubleWallFacesKept > 0 ? ", but for " + doubleWallFacesKept + " face(s) lying on another surface's front, which keep their winding" : "");
            if (doubleWallsLeft > 0) plan.FromAboveLine = (plan.FromAboveLine == null ? "" : plan.FromAboveLine + "\n") +
                "double walls wound inside out: " + doubleWallsLeft + " sheet(s) show the outside their backs and next to no fronts and keep their authored winding - tick 'Turn double walls stored inside out' and fuse again to turn them";
            if (asAuthoredSheets > 0) plan.AsAuthoredLine = string.Format(System.Globalization.CultureInfo.InvariantCulture,
                "double walls: {0} sheet(s) twinned on most faces with an undecided vote keep their authored winding - the radial score and the parity walk judge single skins", asAuthoredSheets);
            if (twinsRestored > 0) plan.TwinsRestoredLine = string.Format(System.Globalization.CultureInfo.InvariantCulture,
                "twins: {0} face(s) of doubled pairs had been turned by the winding passes and keep their authored winding instead - a pair wound both ways is already two-sided", twinsRestored);
        }

        // HIDDEN TWINS (2026-11-24, the RSS Centurion's upper deck; GlbDisconnectedParts.Covered.cs): where a face lies exactly
        // on a face wound the other way and no camera above the horizon sees its front, the fused mesh carries the visible
        // one only. Judged on the FINAL winding, after every pass above, and before any count is taken: FacesRewound and
        // the per-part line count what is in the output.
        void LeaveOutHiddenTwins()
        {
            if (weld > rounding)
            {
                // not at a non-zero weld (GlbDisconnectedParts.Covered.cs, "AT WELD 0 ONLY")
                drop = new bool[faceCount];
                plan.HiddenTwinsLine = "hidden twins: not looked for - the weld is not 0, and welded parts no longer stand where the model shows them; fuse at weld 0 to have hidden twins left out";
            }
            else
            {
                var finalCorners = new double[9 * faceCount]; var nonOpaque = new bool[faceCount];
                JArray materialsJson = root["materials"] as JArray;
                for (int f = 0; f < faceCount; f++)
                {
                    for (int c = 0; c < 3; c++)
                    {
                        Vec3 v = P(f, flip[f] && c > 0 ? 3 - c : c);
                        finalCorners[9 * f + 3 * c] = v.X; finalCorners[9 * f + 3 * c + 1] = v.Y; finalCorners[9 * f + 3 * c + 2] = v.Z;
                    }
                    nonOpaque[f] = MaterialUsesAlpha(materialsJson, mat[tris[f * 3]]);
                }
                CoveredFaces hiddenTwins = FindCoveredFaces(finalCorners, rounding, nonOpaque, () =>
                {
                    // every other node of the file, as the exposure tests above read them: the fuse's one ray tree, this group's own nodes left out
                    TriBvh file = fileCache.RayTree();
                    var ownNodes = new bool[nodes.Count]; foreach (int ni in picked) if (ni >= 0 && ni < ownNodes.Length) ownNodes[ni] = true;
                    return (ox, oy, oz, dx, dy, dz) => file.Blocked(ox, oy, oz, dx, dy, dz, ownNodes, null);
                }, FuseParallel.MaxDegreeOfParallelism, flip, () => fileCache.Size(mn, mx) / 256.0);   // the model's size: the group's own box and every other node's
                drop = hiddenTwins.Drop; result.HiddenFacesRemoved = hiddenTwins.Removed;
                if (hiddenTwins.Restore != null)
                {
                    for (int f = 0; f < faceCount; f++) if (hiddenTwins.Restore[f]) flip[f] = false;
                    plan.TwinsRestoredLine = (plan.TwinsRestoredLine == null ? "" : plan.TwinsRestoredLine + "\n") + string.Format(System.Globalization.CultureInfo.InvariantCulture,
                        "twins: {0} face(s) the winding passes had turned lie on a face wound the same way that they had not turned - a pair authored wound both ways, cut differently - and keep their authored winding instead", hiddenTwins.Restored);
                }
                if (hiddenTwins.Candidates > 0)
                {
                    var removedOf = new int[picked.Count];
                    for (int f = 0; f < faceCount; f++) if (drop[f]) removedOf[partOf[tris[f * 3]]]++;
                    string byPart = string.Join(", ", Enumerable.Range(0, picked.Count).Where(pp => removedOf[pp] > 0).OrderByDescending(pp => removedOf[pp]).Take(6)
                        .Select(pp => partNames[pp] + " " + removedOf[pp].ToString(System.Globalization.CultureInfo.InvariantCulture)));
                    var culture = System.Globalization.CultureInfo.InvariantCulture;
                    string kept = string.Format(culture, "kept: {0} whose pair shows on both sides (two-sided by duplication), {1} buried on both sides; of {2} coincident face(s), found in {3} ms, rays {4} ms",
                        hiddenTwins.TwoSidedKept, hiddenTwins.BuriedKept, hiddenTwins.Candidates, hiddenTwins.CoincideMs, hiddenTwins.RayMs);
                    plan.HiddenTwinsLine = hiddenTwins.Removed > 0
                        ? string.Format(culture, "hidden twins: {0} face(s) lay exactly on a face wound the other way and no camera above the horizon can see them - left out, so one surface remains{1}; {2}",
                            hiddenTwins.Removed, byPart.Length > 0 ? " (by part: " + byPart + ")" : "", kept)
                          + " - this pass runs last: where a 'twins:' line above says a copy is emitted whole or kept as authored, the faces counted here are the exception"
                        : "hidden twins: none left out; " + kept;
                }
            }
            Mark("hidden twins");
        }

        // Z-FIGHTING (2026-12-04, the PreDreadnought's bow band; GlbDisconnectedParts.Layers.cs): the box ticked, a sheet
        // lying within a hair of another that looks the same way is lifted clear of it. On the FINAL winding and without
        // the faces just left out; the vertices move, so before the normals and before anything is written.
        void LiftLayersClear()
        {
            layerShift = null;
            if (liftLayers)
            {
                double layerGap = LayerGapOfLongest * fileCache.Size(mn, mx);
                if (weld > rounding)
                    plan.LayersLine = "z-fighting: not looked for - the weld is not 0, and welded parts no longer stand where the model shows them; fuse at weld 0 to have layers lifted clear";
                else
                {
                    // the corners in the FINAL winding, and the vertex each of them is - in that same order (a rewound face has
                    // its second and third corner swapped: the pass moves corner i by the shift of the vertex named at i)
                    var layerCorners = new double[9 * faceCount]; var layerTris = new int[3 * faceCount];
                    for (int f = 0; f < faceCount; f++)
                        for (int c = 0; c < 3; c++)
                        {
                            int corner = flip[f] && c > 0 ? 3 - c : c; Vec3 v = P(f, corner);
                            layerCorners[9 * f + 3 * c] = v.X; layerCorners[9 * f + 3 * c + 1] = v.Y; layerCorners[9 * f + 3 * c + 2] = v.Z;
                            layerTris[3 * f + c] = tris[f * 3 + corner];
                        }
                    // a SHEET is what hangs together through the source's own vertex numbers. (Tried and dropped on the
                    // PreDreadnought: sheets by welded place and material. They join a band to the hull it touches wherever the
                    // two share a material, and what lies on its own sheet is left: 1,188 faces of one group, against 2.)
                    LayerLift layers = FindLayerLift(layerCorners, layerTris, pos.Count, drop, layerGap, rounding);
                    plan.LayersLine = LayerLiftLine(layers, layerGap);
                    result.LayerFacesLifted = layers.FacesMoved;
                    if (layers.Shift != null)
                    {
                        layerShift = layers.Shift;
                        for (int v = 0; v < pos.Count; v++)
                            if (layerShift[3 * v] != 0.0 || layerShift[3 * v + 1] != 0.0 || layerShift[3 * v + 2] != 0.0)
                                pos[v] = new Vec3 { X = pos[v].X + layerShift[3 * v], Y = pos[v].Y + layerShift[3 * v + 1], Z = pos[v].Z + layerShift[3 * v + 2] };
                    }
                }
            }
            if (liftLayers) Mark("layers");   // (with the box off the report's timing line is what it was)
        }
    }
}
