// GlbDisconnectedParts.FuseRun.Exposure.cs — what a fuse run (GlbDisconnectedParts.FuseRun.cs) asks of the WHOLE model: is
// anything above a face, below it, beside it; does it lie on a front. Built on first use, read by stages 4 and 5.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Newtonsoft.Json.Linq;

public static partial class GlbDisconnectedParts
{
    sealed partial class FuseRun
    {
        // FROM ABOVE (2026-09-24, the Wespe's deck plating round the hatch): is anything of the MODEL above a face's
        // centroid? Every mesh node of the file is an occluder, as the belly sampler reads every node - measured on
        // the ship, the group alone read 57 ceilings as "exposed" whose decks belong to other groups. The group's
        // OWN faces come from the welded geometry (`pos`, the class centroids), never from the file (review of PR
        // #83, P2): a weld moves a face, and its pre-weld copy read from the file sat above the welded face and
        // shaded it - a 0.005 seam under a 0.01 weld turned a well's floor. A column grid over (x, z), built on first
        // use; a vertical ray from the model's top, Möller-Trumbore per candidate; the face itself and a copy
        // coincident with it (a doubled surface) are not occluders. Entries >= 0 index `occluders` (other nodes,
        // three corners each); entries < 0 are the group's own faces, -1 - f.
        // A LADDER OF GRIDS, NOT ONE (2026-09-27, the Saleg's Revenge). One grid a 256th of the model across means a
        // cell metres wide on a ship, holding every triangle stacked at that spot: the walk below examined 4,220
        // candidates per query, 3.9 billion ray tests in one group. A triangle is registered instead in the FINEST
        // grid whose cell it still fits inside, so it lands in at most four cells wherever it sits on the ladder, and
        // a query reads one cell per rung. The candidate set is the same superset it always was - every triangle whose
        // footprint covers the ray is in the cell the ray lands in - so the answer does not change; there is simply far
        // less of the model in the way of the question.
        const int ColumnLevels = 7;   // the coarsest is master's 256th of the model, the finest a 16,384th

        void PrepareExposure()
        {
            columns = null; columnCells = new double[ColumnLevels];
            sideColumns = null;
            sideCells = new double[ColumnLevels];
            occluders = null; columnCell = 1; modelTop = 0; modelBottom = 0;
            occluderCache = fileCache;   // the parse above; a lone group's cache keeps its own source corners out of the read
            // BUILT ON FIRST USE, AND ONLY THEN (outside review of PR #96). Reading every mesh node of the file and
            // transforming its triangles is not cheap - on a 230 MB ship it is ten seconds and hundreds of megabytes - and
            // a group whose sheets are all closed and consistently wound never asks the column a thing. A first cut of the
            // parallel pass below built the index up front to keep the lazy build off the worker threads, which made every
            // group pay for it whether or not it asked: measured on the Steam Frigate's 23 groups, 112 s of stage time
            // became 129 s. Lazily still, then, behind a lock, with the finished array published last so a thread that
            // sees it non-null sees everything the build wrote.
            columnsGate = new object();
            columnIndex = null;   // the ladder flattened for the native query, built with the grids when the DLL is there
            sideIndex = null; ladderFaces = null;   // the side ladder likewise, on first use, over the same face corners
            skipArrays = new Dictionary<HashSet<int>, int[]>();   // a sheet's skip set as the sorted array the native query reads, once per set
            // …AND EVERY FACE IS ASKED ONCE. The parity pass asks the minority faces of a two-coloured sheet what they show
            // the sky, and the direction pass asks the faces of a sheet it is about to reverse the same thing - the same
            // faces, twice over, and the positions do not move between them (the passes change winding, which this walk
            // stopped reading in PR #93). A byte per face per direction; a race in the parallel pass below can only
            // recompute the same answer.
            exposedMemo = new sbyte[2 * faceCount];   // 0 = not asked, 1 = exposed, -1 = something in the way
            flipAtJudge = null; ownFronts = null; ownFrontsGate = new object(); ownNodeSkip = null;
        }

        Dictionary<long, List<int>>[] EnsureOccluders()
        {
            var built = System.Threading.Volatile.Read(ref columns);
            if (built != null) return built;
            lock (columnsGate) { if (columns == null) BuildOccluders(); return columns; }
        }

        void BuildOccluders()
        {
            var grids = new Dictionary<long, List<int>>[ColumnLevels];
            for (int k = 0; k < ColumnLevels; k++) grids[k] = new Dictionary<long, List<int>>();
            var lo = new[] { double.PositiveInfinity, double.PositiveInfinity, double.PositiveInfinity }; var hi = new[] { double.NegativeInfinity, double.NegativeInfinity, double.NegativeInfinity };
            var fusedNodes = new HashSet<int>(picked);
            // every other node of the file, read once per fuse and shared between its groups (GlbDisconnectedParts.Occluders.cs);
            // the group's own faces are added below, welded
            occluders = occluderCache.View(fusedNodes, lo, hi);
            for (int f = 0; f < faceCount; f++) for (int c = 0; c < 3; c++) UpdateBounds(lo, hi, P(f, c));
            modelTop = hi[1]; modelBottom = lo[1];
            columnCell = Math.Max(Math.Max(hi[0] - lo[0], hi[2] - lo[2]) / 256.0, 1e-9);
            for (int k = 0; k < ColumnLevels; k++) columnCells[k] = columnCell / (1 << k);
            void Register(int id, Vec3 a, Vec3 b, Vec3 c)
            {
                double mnX = Math.Min(a.X, Math.Min(b.X, c.X)), mxX = Math.Max(a.X, Math.Max(b.X, c.X));
                double mnZ = Math.Min(a.Z, Math.Min(b.Z, c.Z)), mxZ = Math.Max(a.Z, Math.Max(b.Z, c.Z));
                int lev = ColumnLevels - 1;   // the finest rung whose cell the triangle still fits inside (level 0 takes the rest)
                while (lev > 0 && (mxX - mnX > columnCells[lev] || mxZ - mnZ > columnCells[lev])) lev--;
                double cell = columnCells[lev];
                long x0 = (long)Math.Floor(mnX / cell), x1 = (long)Math.Floor(mxX / cell);
                long z0 = (long)Math.Floor(mnZ / cell), z1 = (long)Math.Floor(mxZ / cell);
                if (lev == 0 && (x1 - x0 > 256 || z1 - z0 > 256)) return;   // wider than the model: a stray sliver, not an occluder
                Dictionary<long, List<int>> grid = grids[lev];
                for (long x = x0; x <= x1; x++) for (long z = z0; z <= z1; z++)
                { long key = (x << 32) ^ (z & 0xffffffffL); if (!grid.TryGetValue(key, out List<int> l)) grid.Add(key, l = new List<int>()); l.Add(id); }
            }
            if (HafNativeKernels.Available)
            {
                // native/hafcolumn.cpp registers the same ladder from the shared segments and answers the queries; the dictionaries stay empty
                ladderFaces = new double[faceCount * 9];
                for (int f = 0; f < faceCount; f++) for (int c = 0; c < 3; c++) { Vec3 v = P(f, c); ladderFaces[9 * f + 3 * c] = v.X; ladderFaces[9 * f + 3 * c + 1] = v.Y; ladderFaces[9 * f + 3 * c + 2] = v.Z; }
                columnIndex = new HafNativeKernels.ColumnIndex(columnCells, occluders.Segments, ladderFaces, modelTop, modelBottom);
                lock (native) native.Add(columnIndex);   // released by PlanFuse when the plan ends
            }
            else
            {
                for (int t = 0; t < occluders.Count; t += 3) Register(t, occluders[t], occluders[t + 1], occluders[t + 2]);
                for (int f = 0; f < faceCount; f++) Register(-1 - f, P(f, 0), P(f, 1), P(f, 2));
            }
            System.Threading.Volatile.Write(ref columns, grids);   // published last: a thread that sees this sees the whole build
        }

        // ...and from BELOW, the same column upward from the model's bottom: what tells a well's floor (the hull
        // beneath it) from an upturned boat's bottom (nothing beneath it) - both face up and both see the sky.
        // THE COLUMN, walked ONCE (2026-09-26, review of PR #93). Two walkers over the same grid with epsilons
        // anchored at opposite ends of the ray could disagree about the same thin gap; this is the only one. From the
        // face's own centroid, straight up or down: the distance to the nearest thing (+inf when the column holds
        // nothing that way) and whether that thing SHOWS ITS FRONT to the ray - a floor seen from above, a ceiling
        // seen from below - as against its back, the inside of a hull's bottom plating.
        //   * DISTANCE ONLY, never which way the thing faces (review of PR #93, second round). Reading the hit's
        //     winding was tried and is a trap from both ends: the group's own faces carry whatever the passes have
        //     done to them so far, so the answer depends on which sheet was judged first; and reading them as
        //     AUTHORED instead is wrong wherever the source itself is miswound - measured on the Svea, whose deck
        //     under the mast is authored upside down and which the pass corrects (386 see-through cells against 54).
        //     A surface doubled by duplication and a mirrored instance both stop mattering for the same reason.
        //   * `skip` is the sheet being judged: a sheet is not evidence about what lies under it.
        double Column(int f, bool upward, HashSet<int> skip)
        {
            Dictionary<long, List<int>>[] grids = EnsureOccluders();
            if (columnIndex != null)
            {
                int[] skipSorted = null;
                if (skip != null)
                {
                    lock (skipArrays)
                    {
                        if (!skipArrays.TryGetValue(skip, out skipSorted)) skipArrays[skip] = skipSorted = columnIndex.SkipArray(skip);
                    }
                }
                return columnIndex.Query(f, upward, skipSorted);
            }
            Vec3 c = FScale(FAdd(FAdd(P(f, 0), P(f, 1)), P(f, 2)), 1.0 / 3.0);
            var d = new Vec3 { X = 0, Y = upward ? 1 : -1, Z = 0 };
            double best = double.PositiveInfinity, skin = 1e-6 * Math.Max(1.0, modelTop - modelBottom);
            for (int k = 0; k < ColumnLevels; k++)
            {
                double cell = columnCells[k];
                long key = ((long)Math.Floor(c.X / cell) << 32) ^ ((long)Math.Floor(c.Z / cell) & 0xffffffffL);
                if (!grids[k].TryGetValue(key, out List<int> l)) continue;
                foreach (int t in l)
                {
                    Vec3 a, b, cc;
                    if (t >= 0) { a = occluders[t]; b = occluders[t + 1]; cc = occluders[t + 2]; }
                    else { int g = -1 - t; if (g == f || (skip != null && skip.Contains(g))) continue; a = P(g, 0); b = P(g, 1); cc = P(g, 2); }
                    if (!InColumn(a, b, cc, c, upward, skin, best)) continue;
                    double hit = RayTriangle(c, d, a, b, cc);
                    if (hit > skin && hit < best) best = hit;
                }
            }
            return best;
        }

        // CAN THIS CANDIDATE POSSIBLY ANSWER? (2026-09-27, the Saleg's Revenge: 930,000 queries in one group, each
        // walking 4,220 candidates - 3.9 billion ray tests.) A column cell is a 256th of the model, which on a ship is
        // metres across and holds every triangle stacked at that spot, and the walk ran a full Moeller-Trumbore
        // against each one. The ray here is
        // VERTICAL, so three comparisons answer what the ray test answers, exactly and far cheaper:
        //   * the ray misses everything whose x/z box does not contain the ray's x/z;
        //   * going up, a hit beyond the skin needs the triangle to reach above the origin (down: below it);
        //   * and a candidate that cannot start before the nearest hit so far cannot improve on it.
        // Rejection only - whatever survives still goes through the same ray test, so the answer is the one master
        // gives, to the bit.
        // The bounds are widened by the skin before they reject anything: the ray test carries its own slack (a
        // barycentric 1e-9, and a t that is not computed as a subtraction of heights), and a filter is only sound
        // while it is looser than what it stands in front of. The skin is a millionth of the model and a cell is a
        // 256th of it, so the widening costs no rejections worth counting.
        static bool InColumn(Vec3 a, Vec3 b, Vec3 cc, Vec3 c, bool upward, double skin, double best)
        {
            if (c.X < Math.Min(a.X, Math.Min(b.X, cc.X)) - skin || c.X > Math.Max(a.X, Math.Max(b.X, cc.X)) + skin) return false;
            if (c.Z < Math.Min(a.Z, Math.Min(b.Z, cc.Z)) - skin || c.Z > Math.Max(a.Z, Math.Max(b.Z, cc.Z)) + skin) return false;
            double loY = Math.Min(a.Y, Math.Min(b.Y, cc.Y)), hiY = Math.Max(a.Y, Math.Max(b.Y, cc.Y));
            if (upward) return hiY > c.Y && (double.IsPositiveInfinity(best) || loY - c.Y <= best + skin);
            return loY < c.Y && (double.IsPositiveInfinity(best) || c.Y - hiY <= best + skin);
        }

        bool ExposedFromAbove(int f) => Exposed(f, true);

        bool Exposed(int f, bool fromAbove)
        {
            int at = fromAbove ? f : faceCount + f;
            sbyte v = exposedMemo[at];
            if (v == 0) exposedMemo[at] = v = double.IsPositiveInfinity(Column(f, fromAbove, null)) ? (sbyte)1 : (sbyte)-1;
            return v > 0;
        }

        // DOES THE FACE LIE ON A FRONT? (2026-12-01, review of PR #330.) The column above cannot say: what is nearer than
        // its skin is no occluder to it, which is right for a face asking about itself and its own doubled copy, and wrong
        // for a plate lying in the plane of a deck. So a ray goes straight up from a hair BENEATH the face's centroid,
        // through two ray trees in which a ray stops only on a triangle that shows its front the way the ray goes - here,
        // one facing up (TriBvh.Hits):
        //   * the group's own faces, where the weld has put them and wound as they stood when the direction pass began
        //     (`flipAtJudge`, taken before the first sheet is judged). Not as the sheets judged so far have left them:
        //     the answer must not depend on which sheet came first. The asking face faces down in that tree, so it does
        //     not stop its own ray. Built on first use: most groups never ask.
        //   * every other node of the file, as stored (the fuse's one ray tree, the hidden-twin pass's; alpha-tested
        //     and blended runs left out, this group's own nodes skipped where the tree holds them).
        // The ray is bounded to a hair on either side of the face's plane: twice the column's skin. This also lets a
        // covered face keep its winding when another part of its sheet votes to turn; a distant ceiling is not a
        // coplanar front. Alpha-tested and blended faces cannot supply that front in either tree.
        bool LiesOnAFront(int f) => LiesOnAFront(f, new Vec3 { X = 0, Y = 1, Z = 0 }, null, coplanarFront: false);

        // ...and the same question toward any side: a ray along `toward` from a hair behind the face.
        // `own`: the group's own faces to ask, null for those as they stood when the direction pass began
        bool LiesOnAFront(int f, Vec3 toward, TriBvh own = null, bool coplanarFront = true)
        {
            Vec3 c = FScale(FAdd(FAdd(P(f, 0), P(f, 1)), P(f, 2)), 1.0 / 3.0);
            EnsureOccluders();
            double hair = 2e-6 * Math.Max(1.0, modelTop - modelBottom);
            if (own == null) own = EnsureOwnFronts();
            Vec3 o = FSub(c, FScale(toward, hair));
            if (own.Blocked(o.X, o.Y, o.Z, toward.X, toward.Y, toward.Z, null, null, 2 * hair, coplanarFront: coplanarFront)) return true;
            return fileCache.RayTree().Blocked(o.X, o.Y, o.Z, toward.X, toward.Y, toward.Z, ownNodeSkip, null, 2 * hair, coplanarFront: coplanarFront);
        }

        // Does anything of the model, whichever way it is wound, stand between the face's centroid and a far camera in
        // direction `d` (a unit vector)? Alpha-tested and blended surfaces are not in the trees: they hide nothing.
        bool SeenFrom(int f, Vec3 d)
        {
            Vec3 c = FScale(FAdd(FAdd(P(f, 0), P(f, 1)), P(f, 2)), 1.0 / 3.0);
            EnsureOccluders();
            Vec3 o = FAdd(c, FScale(d, 1e-6 * Math.Max(1.0, modelTop - modelBottom)));   // past the face itself, as the column's skin
            if (EnsureOwnFronts().Blocked(o.X, o.Y, o.Z, d.X, d.Y, d.Z, null, null, double.PositiveInfinity, true)) return false;
            return !fileCache.RayTree().Blocked(o.X, o.Y, o.Z, d.X, d.Y, d.Z, ownNodeSkip, null, double.PositiveInfinity, true);
        }

        TriBvh EnsureOwnFronts()
        {
            TriBvh own = System.Threading.Volatile.Read(ref ownFronts);
            if (own != null) return own;
            lock (ownFrontsGate)
            {
                if (ownFronts == null)
                {
                    var skipNodes = new bool[nodes.Count]; foreach (int ni in picked) if (ni >= 0 && ni < skipNodes.Length) skipNodes[ni] = true;
                    ownNodeSkip = skipNodes;
                    System.Threading.Volatile.Write(ref ownFronts, BuildFronts(flipAtJudge, null));   // published last
                }
                return ownFronts;
            }
        }

        // The group's faces wound by `turned`, for the questions above; alpha-tested and blended faces and those of `leaveOut` are not in it.
        TriBvh BuildFronts(bool[] turned, bool[] leaveOut)
        {
            var corners = new double[9 * faceCount]; var absent = new bool[faceCount];
            var materialsJson = root["materials"] as JArray;
            for (int g = 0; g < faceCount; g++)
            {
                absent[g] = MaterialUsesAlpha(materialsJson, mat[tris[g * 3]]) || (leaveOut != null && leaveOut[g]);
                for (int k = 0; k < 3; k++)
                {
                    Vec3 v = P(g, turned[g] && k > 0 ? 3 - k : k);
                    corners[9 * g + 3 * k] = v.X; corners[9 * g + 3 * k + 1] = v.Y; corners[9 * g + 3 * k + 2] = v.Z;
                }
            }
            return new TriBvh(new[] { corners }, absent, rounding);
        }

        // The same whole-model exposure question for the broadside. Build its length/height grid only when
        // a parity minority or a negative open-volume verdict would reverse a side plate.
        static double Horizontal(Vec3 p, int axis) => axis == 0 ? p.X : p.Z;

        Dictionary<long, List<int>>[] EnsureSideOccluders(int width)
        {
            EnsureOccluders();
            var built = System.Threading.Volatile.Read(ref sideColumns);
            if (built != null) return built;
            lock (columnsGate)
            {
                if (sideColumns != null) return sideColumns;
                int length = width == 0 ? 2 : 0;
                var grids = new Dictionary<long, List<int>>[ColumnLevels];
                double baseCell = Math.Max(columnCell, (modelTop - modelBottom) / 256.0);
                for (int k = 0; k < ColumnLevels; k++)
                { grids[k] = new Dictionary<long, List<int>>(); sideCells[k] = baseCell / (1 << k); }
                if (columnIndex != null)
                {
                    // native/hafcolumn.cpp registers the same ladder over (length, height) from the shared segments and answers the
                    // side queries (measured 2026-10-27: 61 s of the Saleg's 22 groups in this view, managed); the dictionaries stay empty
                    sideIndex = new HafNativeKernels.SideIndex(sideCells, occluders.Segments, ladderFaces, modelTop, modelBottom, width);
                    lock (native) native.Add(sideIndex);   // released by PlanFuse when the plan ends
                    System.Threading.Volatile.Write(ref sideColumns, grids);
                    return grids;
                }
                void Register(int id, Vec3 a, Vec3 b, Vec3 c)
                {
                    double low = Math.Min(Horizontal(a, length), Math.Min(Horizontal(b, length), Horizontal(c, length)));
                    double high = Math.Max(Horizontal(a, length), Math.Max(Horizontal(b, length), Horizontal(c, length)));
                    double lowY = Math.Min(a.Y, Math.Min(b.Y, c.Y)), highY = Math.Max(a.Y, Math.Max(b.Y, c.Y));
                    int lev = ColumnLevels - 1;
                    while (lev > 0 && (high - low > sideCells[lev] || highY - lowY > sideCells[lev])) lev--;
                    double cell = sideCells[lev];
                    long x0 = (long)Math.Floor(low / cell), x1 = (long)Math.Floor(high / cell);
                    long y0 = (long)Math.Floor(lowY / cell), y1 = (long)Math.Floor(highY / cell);
                    // The base cell covers both projection axes, bounding even tall triangles to the model grid.
                    for (long x = x0; x <= x1; x++) for (long y = y0; y <= y1; y++)
                    {
                        long key = (x << 32) ^ (y & 0xffffffffL);
                        if (!grids[lev].TryGetValue(key, out List<int> list)) grids[lev].Add(key, list = new List<int>());
                        list.Add(id);
                    }
                }
                for (int t = 0; t < occluders.Count; t += 3) Register(t, occluders[t], occluders[t + 1], occluders[t + 2]);
                for (int f = 0; f < faceCount; f++) Register(-1 - f, P(f, 0), P(f, 1), P(f, 2));
                System.Threading.Volatile.Write(ref sideColumns, grids);
                return grids;
            }
        }

        bool ExposedFromSide(int f, int width, bool positive)
        {
            var grids = EnsureSideOccluders(width); int length = width == 0 ? 2 : 0;
            if (sideIndex != null) return sideIndex.Query(f, positive);
            Vec3 c = FScale(FAdd(FAdd(P(f, 0), P(f, 1)), P(f, 2)), 1.0 / 3.0);
            var d = width == 0 ? new Vec3 { X = positive ? 1 : -1 } : new Vec3 { Z = positive ? 1 : -1 };
            double skin = 1e-6 * Math.Max(1.0, modelTop - modelBottom), along = Horizontal(c, length);
            for (int k = 0; k < ColumnLevels; k++)
            {
                double cell = sideCells[k];
                long key = ((long)Math.Floor(along / cell) << 32) ^ ((long)Math.Floor(c.Y / cell) & 0xffffffffL);
                if (!grids[k].TryGetValue(key, out List<int> list)) continue;
                foreach (int id in list)
                {
                    Vec3 a, b, cc;
                    if (id >= 0) { a = occluders[id]; b = occluders[id + 1]; cc = occluders[id + 2]; }
                    else { int g = -1 - id; if (g == f) continue; a = P(g, 0); b = P(g, 1); cc = P(g, 2); }
                    if (along < Math.Min(Horizontal(a, length), Math.Min(Horizontal(b, length), Horizontal(cc, length))) - skin ||
                        along > Math.Max(Horizontal(a, length), Math.Max(Horizontal(b, length), Horizontal(cc, length))) + skin ||
                        c.Y < Math.Min(a.Y, Math.Min(b.Y, cc.Y)) - skin || c.Y > Math.Max(a.Y, Math.Max(b.Y, cc.Y)) + skin) continue;
                    if (RayTriangle(c, d, a, b, cc) > skin) return false;
                }
            }
            return true;
        }
    }
}
