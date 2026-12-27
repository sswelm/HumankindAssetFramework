// GlbDisconnectedParts.FuseRun.Weld.cs — stages 2 and 3 of a fuse run (GlbDisconnectedParts.FuseRun.cs): the weld classes and
// what the weld cost, the islands, the mirrored parts judged by their plain neighbours, the lap strips.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Newtonsoft.Json.Linq;

public static partial class GlbDisconnectedParts
{
    sealed partial class FuseRun
    {
        // 2) weld classes — union-find over vertices within `weld` (a hash grid, the 27 neighbouring cells)
        void Weld()
        {
            double[] weldFlat = null;   // the positions flat for the native weld, built once for both passes (pos does not move between them)
            int[] coincident = WeldClasses(rounding, ref weldFlat);   // coincident positions only: what the source already connects (kept: the weld's cost below is counted against it)
            result.IslandsBefore = Islands(coincident, out _, out _, out _, out _).Count;
            classes = weld == rounding ? (int[])coincident.Clone() : WeldClasses(weld, ref weldFlat);
            List<Vec3> baseline = null;
            if (weld != rounding && !coincident.SequenceEqual(classes))
            {
                baseline = new List<Vec3>(pos);
                SplitTwins(coincident, null);
                MoveToCentroids(baseline, coincident);
            }
            // DOUBLE-SIDED BY DUPLICATION (2026-09-24, SMS Wespe's gun). A part that carries every face TWICE, wound both
            // ways, each copy with its own vertices - 6,000 of the gun's 6,053 faces. Welded by position, the two copies
            // share every class, so every edge becomes a FOUR-face edge, no face has a partner, the sheet walk pairs nothing
            // (62,928 sheets for 68,974 faces), and each face is judged alone by the radial score - the copies come out with
            // scrambled windings. Then the emission shares output vertices where attributes agree, both copies land on one
            // index triple, and Blender's importer - every Lab probe and every bake runs through it - drops duplicate
            // polygons, keeping one copy at random. Renders: a clean solid before the fuse, holes through the reinforce and
            // breech after. The cure is to keep the copies apart, as the source had them: a face whose three classes match
            // another's WITH THE OPPOSITE ORIENTATION is the second copy, and its vertices get classes of their own (offset
            // past every real class; classes are only ever compared and used as keys). Each copy is then its own manifold
            // sheet, judged whole, emitted on its own vertices. Same-way duplicates (a z-fighting copy) are left welded: an
            // importer dropping one of those loses nothing. A vertex used by BOTH a second-copy face and an unpaired face
            // stays welded, so a copy that shares vertices with its neighbour is not torn from it.
            twinFace = new bool[faceCount];   // BOTH copies of every opposite-wound coincident pair: authored two-sided, never turned (see the flip stage)
            SplitTwins(classes, twinFace);
            Mark("weld");   // charge the weld classes and the baseline geometry here
            // ONE position per welded class. Connectivity is by class, but output vertices are emitted separately wherever
            // UV, normal or material differ, and each kept its own authored position: two plates 0.01 apart across a UV
            // seam reported one island and still rendered the 0.01 gap (review of 4e748c1). Every vertex of a class now
            // sits at the class centroid — at weld 0 a move within float rounding, at 0.5‰ exactly what was asked for —
            // and every judgement below (winding, direction, vertex normals) sees the geometry that will be written.
            // WHAT THE WELD COST (2026-11-24, RSS Centurion; user: "Group U gets all messed up", "group K is missing", "the
            // chains are also missing"). The dial stood at 2.288‰ and nobody had seen it: the distance is a share of the
            // GROUP's length, so a group of small parts spread along a 5,252-long ship welded within 12.0 — wider than its
            // 11.8-thick parts. Group C (anchor chains) kept 0 of 156,344 square units, K (davits) 1,532 of 43,094, and the
            // summary's "collapsed" count said 652 of K's 7,212 faces where 7,148 had no area left: it counts a face whose
            // THREE corners weld together, and a face is gone as soon as TWO do. So the surface is measured here, on the
            // actual positions the writer uses at each weld distance.
            // PER PART as well (review of the first cut): both thresholds are shares of the GROUP, and one davit of 80 faces
            // beside a 20,000-face deck vanished without a word. Compare with dial 0, whose coincident weld already
            // moves vertices, and use only faces with baseline area in the face-loss percentages.
            MoveToCentroids(pos, classes);
            // Both centroid passes have finished replaying the source primitives and their shared accessors.
            gathered = null;
            ghostBlocks = null;
            {
                int measuredParts = partNames.Count;
                var partFaces = new int[measuredParts]; var partFlat = new int[measuredParts]; var partBefore = new double[measuredParts]; var partAfter = new double[measuredParts];
                for (int f = 0; f < faceCount; f++)
                {
                    double after = FaceArea(f, pos), before = baseline == null ? after : FaceArea(f, baseline);
                    int p = partOf[tris[f * 3]];
                    result.SurfaceBefore += before; result.SurfaceAfter += after;
                    partBefore[p] += before; partAfter[p] += after;
                    if (!(before > 0)) continue;   // already flat at dial 0
                    result.FacesMeasured++;
                    partFaces[p]++;
                    // two corners in one class sit on one centroid: exactly zero, no tolerance to choose
                    if (after == 0) { result.FacesFlattened++; partFlat[p]++; }
                }
                for (int p = 0; p < measuredParts; p++)
                {
                    if (partFaces[p] == 0) continue;
                    result.PartsMeasured++;
                    if (PartMostlyGone(partFaces[p], partFlat[p], partBefore[p], partAfter[p])) result.PartsFlattened.Add(partNames[p]);
                }
            }
            result.WeldDamaged = WeldDamaged(weldFraction, result.FacesMeasured, result.FacesFlattened, result.SurfaceBefore, result.SurfaceAfter, result.PartsFlattened.Count);
            if (result.WeldDamaged)
            {
                const int named = 5;
                string partsGone = result.PartsFlattened.Count == 0 ? "" : string.Format(System.Globalization.CultureInfo.InvariantCulture,
                    "; {0} of {1} part(s) lost at least half their faces or their surface ({2}{3})", result.PartsFlattened.Count, result.PartsMeasured,
                    string.Join(", ", result.PartsFlattened.Take(named).Select(n => "'" + n + "'")), result.PartsFlattened.Count > named ? ", +" + (result.PartsFlattened.Count - named) + " more" : "");
                result.Warnings.Add(string.Format(System.Globalization.CultureInfo.InvariantCulture,
                    "The weld flattened {0:N0} of {1:N0} face(s) to nothing and the group kept {2:0.#}% of its surface{6}: its weld distance, {3:0.####} ({4:0.###}‰ of the group's length {5:0.#}), is wider than the spacing of the vertices in these parts. Set the weld to 0 (or lower it) and fuse again.",
                    result.FacesFlattened, result.FacesMeasured, result.SurfaceBefore > 0 ? 100.0 * result.SurfaceAfter / result.SurfaceBefore : 100.0, weld, weldFraction * 1000.0, longest, partsGone));
            }
        }

        int[] WeldClasses(double distance, ref double[] weldFlat)
        {
            double cellSize = distance > 0 ? distance : longest * 1e-7;
            double thresh2 = distance > 0 ? distance * distance : 0.0;
            if (HafNativeKernels.Available)   // native/hafweld.cpp: the same cells in the same order, the same unions (HafNativeKernels.Weld.cs)
            {
                if (weldFlat == null)
                {
                    weldFlat = new double[3 * pos.Count];
                    for (int i = 0; i < pos.Count; i++) { Vec3 p = pos[i]; weldFlat[3 * i] = p.X; weldFlat[3 * i + 1] = p.Y; weldFlat[3 * i + 2] = p.Z; }
                }
                return HafNativeKernels.WeldClasses(weldFlat, pos.Count, cellSize, thresh2);
            }
            var parent = new int[pos.Count];
            for (int i = 0; i < parent.Length; i++) parent[i] = i;
            int Find(int i) { while (parent[i] != i) { parent[i] = parent[parent[i]]; i = parent[i]; } return i; }
            // flat: no List per cell (GlbDisconnectedParts.Weld.cs); each cell is walked in ascending vertex order, as the Lists were
            var grid = new CellGrid(pos, cellSize); int[] members = grid.Members; long[] keys = grid.Keys; bool wide = grid.Wide;
            for (int i = 0; i < pos.Count; i++)
            {
                grid.Cell(i, out long kx, out long ky, out long kz);
                for (long dx = -1; dx <= 1; dx++) for (long dy = -1; dy <= 1; dy++) for (long dz = -1; dz <= 1; dz++)
                {
                    long key = grid.Range(kx + dx, ky + dy, kz + dz, out int from, out int to);
                    for (int s = from; s < to; s++)
                    {
                        int j = members[s];
                        if (j <= i || keys[j] != key || (wide && !grid.SameCell(j, kx + dx, ky + dy, kz + dz))) continue;
                        if (FDist2(pos[i], pos[j]) <= thresh2) { int a = Find(i), b = Find(j); if (a != b) parent[a] = b; }
                    }
                }
            }
            var cls = new int[pos.Count];
            for (int i = 0; i < cls.Length; i++) cls[i] = Find(i);
            return cls;
        }

        // 3) faces -> edges by welded class; islands by edge adjacency
        // A face whose three corners weld to ONE class has collapsed (a rivet smaller than the weld distance). It is
        // kept in the output — triangles are preserved exactly — but it has no edges, so it joins no island and is
        // never judged: the first run on the Teutonic counted 1,570 of them as "open sheets" and the island count
        // went UP after welding (151 -> 1,721), the opposite of the weld's purpose. Blender deletes them; we keep them.
        List<List<int>> Islands(int[] cls, out long[] edgeKeys, out bool[] edgeDir, out Dictionary<long, List<int>> edgeFaces, out int collapsed)
        {
            edgeKeys = new long[faceCount * 3]; edgeDir = new bool[faceCount * 3];
            edgeFaces = new Dictionary<long, List<int>>(PairKeyComparer.Instance);
            collapsed = 0;
            var degenerate = new bool[faceCount];
            for (int f = 0; f < faceCount; f++)
            {
                int ca = cls[tris[f * 3]], cb = cls[tris[f * 3 + 1]], cc = cls[tris[f * 3 + 2]];
                if (ca == cb && cb == cc) { degenerate[f] = true; collapsed++; edgeKeys[f * 3] = edgeKeys[f * 3 + 1] = edgeKeys[f * 3 + 2] = -1; continue; }
                for (int e = 0; e < 3; e++)
                {
                    int a = cls[tris[f * 3 + e]], b = cls[tris[f * 3 + (e + 1) % 3]];
                    if (a == b) { edgeKeys[f * 3 + e] = -1; continue; }   // one collapsed edge (a needle): no adjacency through it
                    long key = a < b ? ((long)a << 32) | (uint)b : ((long)b << 32) | (uint)a;
                    edgeKeys[f * 3 + e] = key; edgeDir[f * 3 + e] = a < b;   // true = walked from the smaller class to the larger
                    if (!edgeFaces.TryGetValue(key, out List<int> lf)) edgeFaces.Add(key, lf = new List<int>());
                    lf.Add(f);
                }
            }
            var island = new int[faceCount];
            for (int f = 0; f < faceCount; f++) island[f] = -1;
            var islands = new List<List<int>>();
            for (int f0 = 0; f0 < faceCount; f0++)
            {
                if (island[f0] >= 0 || degenerate[f0]) continue;
                var members = new List<int>(); var stack = new Stack<int>();
                island[f0] = islands.Count; stack.Push(f0);
                while (stack.Count > 0)
                {
                    int f = stack.Pop(); members.Add(f);
                    for (int e = 0; e < 3; e++)
                    {
                        long key = edgeKeys[f * 3 + e]; if (key < 0) continue;
                        foreach (int g in edgeFaces[key]) if (island[g] < 0) { island[g] = islands.Count; stack.Push(g); }
                    }
                }
                islands.Add(members);
            }
            return islands;
        }

        void SplitTwins(int[] weldClasses, bool[] pairedFaces)
        {
            var byTriple = new TripleIndex(weldClasses, tris, faceCount);   // flat: no List per face (GlbDisconnectedParts.Weld.cs); a collapsed or needle face has no triple and pairs with nothing
            // ...and COINCIDE (review of PR #82, P2): the classes say "within the weld radius", which at a non-zero weld
            // is not the same thing - a thin plate's two skins 0.05 apart under a 0.08 weld share every class, wound the
            // opposite way, and are not a doubled face but the very seam the weld was asked to close. A twin is a copy
            // at the SAME position: every corner of one within `rounding` (a millionth of the model) of a corner of the
            // other. `pos` still holds the authored positions here; the class centroids are applied below.
            double coincide2 = rounding * rounding;
            bool Coincident(int fa, int fb)
            {
                for (int cb = 0; cb < 3; cb++)
                {
                    Vec3 q = pos[tris[fb * 3 + cb]]; bool hit = false;
                    for (int ca = 0; ca < 3 && !hit; ca++) hit = FDist2(pos[tris[fa * 3 + ca]], q) <= coincide2;
                    if (!hit) return false;
                }
                return true;
            }
            // Pair by coincidence WITHIN the group, every face against every earlier one (second review of PR #82, P2):
            // comparing only against the group's first face let a nearby, non-coincident face in front hide the genuine
            // pair behind it - three quads, 12 vertices, welded to 4, one copy rewound, duplicate faces left for the
            // importer. A face that already is somebody's second copy is not paired again.
            var secondFace = new bool[faceCount]; int twinFaces = 0;
            var group = new List<int>();   // the faces on one triple, ascending; one list reused for every group
            for (int lead = 0; lead < faceCount; lead++)
            {
                if (!byTriple.Registered(lead) || byTriple.First(lead) != lead) continue;   // a group is read once, at its lowest face, in the order the Dictionary's insertion gave
                group.Clear(); for (int m = lead; m >= 0; m = byTriple.Next(m)) group.Add(m);
                if (group.Count < 2) continue;
                for (int gi = 1; gi < group.Count; gi++)
                {
                    int g = group[gi]; if (secondFace[g]) continue;
                    bool og = ClassOrientation(weldClasses, tris, g);
                    for (int fi = 0; fi < gi; fi++)
                    {
                        int f = group[fi];
                        if (secondFace[f] || ClassOrientation(weldClasses, tris, f) == og || !Coincident(f, g)) continue;
                        secondFace[g] = true;
                        if (pairedFaces != null) { pairedFaces[g] = true; pairedFaces[f] = true; }
                        twinFaces++; break;
                    }
                }
            }
            if (twinFaces > 0)
            {
                var onlySecond = new bool[pos.Count]; var touched = new bool[pos.Count];
                for (int f = 0; f < faceCount; f++) for (int c = 0; c < 3; c++)
                {
                    int v = tris[f * 3 + c];
                    if (!touched[v]) { touched[v] = true; onlySecond[v] = secondFace[f]; }
                    else if (!secondFace[f]) onlySecond[v] = false;
                }
                int split = 0;
                for (int v = 0; v < pos.Count; v++) if (onlySecond[v]) { weldClasses[v] += pos.Count; split++; }
                if (pairedFaces != null)
                    plan.TwinsLine = string.Format(System.Globalization.CultureInfo.InvariantCulture,
                        "twins: {0} face(s) coincide with another face wound the other way (a part double-sided by duplication); the second copy keeps its own {1} vertices, so each copy is judged and emitted whole", twinFaces, split);
            }
        }

        void MoveToCentroids(List<Vec3> positions, int[] weldClasses)
        {
            var sum = new Dictionary<int, Vec3>(); var count = new Dictionary<int, int>();
            if (ghostWeight == null)
            {
                for (int v = 0; v < positions.Count; v++)
                {
                    int weldClass = weldClasses[v];
                    if (sum.TryGetValue(weldClass, out Vec3 s)) { sum[weldClass] = FAdd(s, positions[v]); count[weldClass]++; }
                    else { sum.Add(weldClass, positions[v]); count.Add(weldClass, 1); }
                }
            }
            else
            {
                // THE SAME SUM, WITHOUT THE COPIES (see the gather). A class's centroid was the sum of every copy in it,
                // added in the order the copies stood in the lists, over their number - and a sum of doubles depends on
                // its order. Where every copy of a class stands in ONE place (nearly all: a vertex and its copies) the
                // order cannot matter and the place is added as many times as there were copies. Where a class holds
                // several places, its copies are added in the old order: primitive by primitive as gathered, each
                // accessor ascending, a vertex the primitive names taken from its own slot and any other from the ghost.
                var first = new Dictionary<int, int>(); var several = new HashSet<int>();
                for (int v = 0; v < positions.Count; v++)
                {
                    int weight = v < realCount ? 1 : ghostWeight[v - realCount];
                    int weldClass = weldClasses[v];
                    if (count.TryGetValue(weldClass, out int n))
                    {
                        count[weldClass] = n + weight;
                        if (!several.Contains(weldClass) && !SameBits(positions[first[weldClass]], positions[v])) several.Add(weldClass);
                    }
                    else { count.Add(weldClass, weight); first.Add(weldClass, v); }
                }
                foreach (KeyValuePair<int, int> one in count)
                {
                    if (several.Contains(one.Key)) continue;
                    Vec3 place = positions[first[one.Key]]; double x = place.X, y = place.Y, z = place.Z;
                    for (int i = 1; i < one.Value; i++) { x += place.X; y += place.Y; z += place.Z; }
                    sum.Add(one.Key, new Vec3 { X = x, Y = y, Z = z });
                }
                if (several.Count > 0)
                {
                    // per ghost block: the accessor vertices any copy of which - the ghost or a primitive's own - is in such a class
                    var inSeveral = new bool[ghostBlocks.Count][];
                    for (int b = 0; b < ghostBlocks.Count; b++)
                    {
                        GhostBlock block = ghostBlocks[b]; if (!block.PartlyRead) continue;
                        inSeveral[b] = new bool[block.VertCount];
                        for (int u = 0; u < block.VertCount; u++) inSeveral[b][u] = block.SlotOf[u] >= 0 && several.Contains(weldClasses[block.SlotOf[u]]);
                    }
                    foreach (GatheredPrimitive g in gathered)
                    {
                        if (g.Block < 0) continue;
                        if (g.Named == null) { for (int u = 0; u < g.VertCount; u++) if (several.Contains(weldClasses[g.BaseV + u])) inSeveral[g.Block][u] = true; }
                        else for (int r = 0; r < g.Named.Length; r++) if (several.Contains(weldClasses[g.BaseV + r])) inSeveral[g.Block][g.Named[r]] = true;
                    }
                    // Replay only these indices per primitive. Scanning the whole parent buffer for each tiny
                    // Split child was expensive even when very few vertices needed ordered summation.
                    var replayIndices = new List<int>[ghostBlocks.Count];
                    for (int b = 0; b < ghostBlocks.Count; b++)
                    {
                        if (inSeveral[b] == null) continue;
                        var indices = new List<int>();
                        for (int u = 0; u < inSeveral[b].Length; u++) if (inSeveral[b][u]) indices.Add(u);
                        replayIndices[b] = indices;
                    }
                    void AddCopy(int v)
                    {
                        int weldClass = weldClasses[v];
                        if (!several.Contains(weldClass)) return;
                        sum[weldClass] = sum.TryGetValue(weldClass, out Vec3 s) ? FAdd(s, positions[v]) : positions[v];
                    }
                    foreach (GatheredPrimitive g in gathered)
                    {
                        if (g.Block < 0) { for (int u = 0; u < g.VertCount; u++) AddCopy(g.BaseV + u); continue; }   // every vertex its own, no ghost of it anywhere
                        GhostBlock block = ghostBlocks[g.Block];
                        foreach (int u in replayIndices[g.Block])
                        {
                            int own = g.Named == null ? u : Array.BinarySearch(g.Named, u);
                            AddCopy(own >= 0 ? g.BaseV + own : block.SlotOf[u]);   // not its own: then not every primitive names it, and it has a ghost
                        }
                    }
                }
            }
            for (int v = 0; v < positions.Count; v++)
            {
                int weldClass = weldClasses[v];
                if (count[weldClass] > 1) positions[v] = FScale(sum[weldClass], 1.0 / count[weldClass]);
            }
        }

        void FindIslands()
        {
            allIslands = Islands(classes, out fEdgeKeys, out fEdgeDir, out fEdgeFaces, out collapsedFaces);
            result.IslandsAfter = allIslands.Count;
        }

        // 3b) MIRRORED PARTS JUDGED BY THEIR PLAIN NEIGHBOURS (2026-09-19, the Confederate frigate; an OPTION, off by
        // default, user: "make it an option"). The gather reverses every mirrored part, as glTF requires of a
        // negative-determinant node, and that is what the Teutonic needed. The frigate's file stores its mirrored hull
        // half ALREADY facing outward, so the same reversal turned that whole side inward: 94.8 % of the fused hull
        // rendered back-facing from that side, 0.1 % for the same 60 parts unfused. Welded to the correct half in one
        // island, the two halves cancelled every direction signal (volume +0.00, inside-out +0.00, twins 3605 / 3514)
        // and the island was left as it stood. A PLAIN part's winding is never in doubt (no rule touched it), so it
        // is the reference: a mirrored part whose shared two-face edges run the SAME way as its plain neighbours' is
        // inside-out relative to them, and its reversal is undone. Parts that touch only other mirrored parts inherit
        // the verdict ring by ring; a part with too little evidence keeps the glTF rule. Evaluated always, so the
        // report can say when it would matter; applied only when asked.
        void JudgeMirroredParts()
        {
            boxWouldUnreverse = null; ownVerdictOff = false;   // option off: see the end of the winding passes
            normalsWouldUnreverse = null;   // option off, a file with no plain part: the parts whose own normals would have the box un-reverse them, counted there too
            if (partMirrored.Contains(true))
            {
                int nParts = partNames.Count;
                bool CanUndo(int p) => partMirrored[p] && !partCorrected[p];
                var decided = new bool[nParts]; var undo = new bool[nParts];
                int Part(int face) => partOf[tris[face * 3]];
                bool Walk(int face, long key) { for (int e = 0; e < 3; e++) if (fEdgeKeys[face * 3 + e] == key) return fEdgeDir[face * 3 + e]; return false; }
                bool progress = true;
                while (progress)
                {
                    progress = false;
                    var agree = new long[nParts]; var conflict = new long[nParts];
                    foreach (KeyValuePair<long, List<int>> kv in fEdgeFaces)
                    {
                        List<int> lf = kv.Value; if (lf.Count != 2) continue;   // only a clean two-face seam is evidence
                        int f = lf[0], g = lf[1]; int pf = Part(f), pg = Part(g);
                        if (pf == pg) continue;
                        bool df = Walk(f, kv.Key) ^ (decided[pf] && undo[pf]), dg = Walk(g, kv.Key) ^ (decided[pg] && undo[pg]);
                        bool same = df == dg;   // both faces walk the shared edge the same way: one of them is inside-out…
                        // …unless they are a LAP, the consistency pass's own rule below (the Teutonic's Object_8, 671 strips): a strip
                        // lying ON its plate, stitched along one edge and facing the same way, walks that edge the same way as the
                        // plate on purpose. Same traversal AND surfaces already facing the same way = consistent as authored. Without
                        // it, three mirrored lap strips gave a unanimous "already facing outward" verdict and 18 correct faces were
                        // turned inward (review of PR #67). A decided part about to be undone is judged as it will be written.
                        if (same)
                        {
                            Vec3 na = FCross(FSub(pos[tris[f * 3 + 1]], pos[tris[f * 3]]), FSub(pos[tris[f * 3 + 2]], pos[tris[f * 3]]));
                            Vec3 nb = FCross(FSub(pos[tris[g * 3 + 1]], pos[tris[g * 3]]), FSub(pos[tris[g * 3 + 2]], pos[tris[g * 3]]));
                            if (decided[pf] && undo[pf]) na = FScale(na, -1.0);
                            if (decided[pg] && undo[pg]) nb = FScale(nb, -1.0);
                            double la = FLen(na), lb = FLen(nb);
                            if (la > 1e-12 && lb > 1e-12 && FDot(na, nb) / (la * lb) > 0.9) same = false;
                        }
                        bool refF = !CanUndo(pf) || decided[pf], refG = !CanUndo(pg) || decided[pg];
                        if (CanUndo(pf) && !decided[pf] && refG) { if (same) conflict[pf]++; else agree[pf]++; }
                        if (CanUndo(pg) && !decided[pg] && refF) { if (same) conflict[pg]++; else agree[pg]++; }
                    }
                    for (int p = 0; p < nParts; p++)
                        if (CanUndo(p) && !decided[p] && agree[p] + conflict[p] >= 3)
                        { decided[p] = true; undo[p] = conflict[p] > agree[p]; progress = true; }
                }
                // A VERDICT ONLY WHEN THE GROUP GIVES A CLEAR ONE. How mirrored parts are stored is a property of the program
                // that exported the file, not of each part: on the frigate all 5 mirrored parts with plain neighbours already
                // faced outward, and one of the 14 without neighbours (Object_961) then carried 2,443 of the 2,462 back-facing
                // cells left on the fused hull. But a single part's seam evidence is not enough on its own: the Romanic's
                // group H judged 1 pre-flipped against 2 not, and undoing that one part made the group WORSE (2,667 -> 2,955
                // back-facing cells from the beam). So nothing is undone unless at least three parts were judged and nine in
                // ten of them agree the file is pre-flipped. Then every mirrored part is undone, those without evidence
                // following the convention, except a part whose own evidence says it needs the glTF reversal. Mixed or thin
                // evidence changes nothing at all.
                int judgedUndo = 0, judgedKeep = 0;
                for (int p = 0; p < nParts; p++) if (decided[p]) { if (undo[p]) judgedUndo++; else judgedKeep++; }
                int judgedAll = judgedUndo + judgedKeep;
                plan.MirroredJudgedUndo = judgedUndo; plan.MirroredJudgedKeep = judgedKeep; plan.MirroredParts = Enumerable.Range(0, nParts).Count(CanUndo);
                // with the option off: the parts it would un-reverse if the file's verdict holds - every mirrored part but a
                // judged dissenter. Whether the winding passes below turn them back anyway is counted at the end (see there).
                if (!checkMirrored)
                {
                    boxWouldUnreverse = new bool[nParts];
                    for (int p = 0; p < nParts; p++) boxWouldUnreverse[p] = CanUndo(p) && !(decided[p] && !undo[p]);
                }
                // A GROUP OFTEN CANNOT SEE THE ANSWER. How mirrored parts are stored is a property of the FILE, but the
                // evidence (a mirrored part welded to a plain one) lives wherever it happens to live: on the frigate, group
                // A has five such parts and the deck group has none, so the deck kept the glTF reversal and half of it
                // rendered see-through. FuseGroups pools the run's evidence and hands the verdict back here; a group fused
                // on its own still decides for itself.
                bool clear = runVerdict ?? (judgedAll >= 3 && judgedUndo * 10 >= judgedAll * 9);
                // NO PLAIN PART TO ASK: THE PART'S OWN NORMALS (2026-12-07, a T-28 whose 72 parts ALL sit under one mirrored
                // node; user: "the fuser seem to have had trouble preventing the tank getting transparent"). The check above
                // needs a mirrored part welded to a plain one; that file has no plain part, so it judged 0 of 35, every part
                // kept the glTF reversal, and the turret's main island (1,275 faces, every direction signal weak) stayed
                // inside out: 1,128 of 1,321 cells see-through from above. The file answers per part all the same: a part
                // stored already facing outward carries normals that point the way its STORED faces do, so they oppose the
                // faces the gather reversed. Measured on that file from ten directions: the 64 parts whose normals oppose the
                // reversal show the stored front in 67,019 cells and the back in 6; the 8 whose normals agree with it show the
                // stored back in 2,729 cells and the front in none. Asked ONLY of a file whose every mesh part is mirrored -
                // there no seam can ever judge. A file with a plain part keeps the seams as its only witness, however few
                // they judge: the España judges 1 part of 930, and the same answer from its normals changed 1,855 parts and
                // not one of 318,244 cells seen from those ten directions; the Teutonic's normals point with stored faces that
                // show their BACK twice as often as their front (3,301 / 6,317 cells). A part answers when nine in ten of
                // its faces agree; without normals it has no answer and keeps the glTF rule.
                var normalsUndo = new bool[nParts]; int normalsUndoCount = 0;
                plan.NoPlainPart = EveryMeshNodeMirrored(nodes, meshes);
                if (plan.NoPlainPart)
                {
                    var opposed = new int[nParts]; var asked = new int[nParts];
                    for (int f = 0; f < faceCount; f++)
                    {
                        int va = tris[f * 3], vb = tris[f * 3 + 1], vc = tris[f * 3 + 2]; int p = partOf[va];
                        if (!CanUndo(p)) continue;
                        Vec3? na = nrm[va], nb = nrm[vb], nc = nrm[vc];
                        if (!na.HasValue || !nb.HasValue || !nc.HasValue) continue;
                        double side = FDot(FCross(FSub(pos[vb], pos[va]), FSub(pos[vc], pos[va])), FAdd(FAdd(na.Value, nb.Value), nc.Value));
                        if (!(side > 0.0) && !(side < 0.0)) continue;   // a flat face or normals that cancel (or NaN): no answer
                        asked[p]++; if (side < 0.0) opposed[p]++;
                    }
                    for (int p = 0; p < nParts; p++)
                        if (CanUndo(p) && asked[p] > 0 && (long)opposed[p] * 10 >= (long)asked[p] * 9) { normalsUndo[p] = true; normalsUndoCount++; }
                }
                bool byNormals = !clear && normalsUndoCount > 0;   // (no plain part: nothing was judged, so no verdict of seams exists to be clear)
                if (!checkMirrored && byNormals) normalsWouldUnreverse = normalsUndo;
                var undoSet = new HashSet<int>(); var undoNames = new List<string>(); int byConvention = 0;
                if (clear)
                    for (int p = 0; p < nParts; p++)
                    {
                        if (!CanUndo(p) || (decided[p] && !undo[p])) continue;   // a judged dissenter keeps the glTF rule
                        undoSet.Add(p); undoNames.Add(partNames[p]);
                        if (!decided[p]) byConvention++;
                    }
                else if (byNormals)
                    for (int p = 0; p < nParts; p++) if (normalsUndo[p]) { undoSet.Add(p); undoNames.Add(partNames[p]); }
                int mirroredCount = partMirrored.Count(m => m);
                if (undoSet.Count > 0 && checkMirrored)
                {
                    for (int f = 0; f < faceCount; f++)
                        if (undoSet.Contains(Part(f))) { int t = tris[f * 3 + 1]; tris[f * 3 + 1] = tris[f * 3 + 2]; tris[f * 3 + 2] = t; }
                    allIslands = Islands(classes, out fEdgeKeys, out fEdgeDir, out fEdgeFaces, out collapsedFaces);   // winding changed: re-read edge directions
                }
                var inv3 = System.Globalization.CultureInfo.InvariantCulture;
                string names = string.Join(", ", undoNames.Take(8)) + (undoNames.Count > 8 ? ", ..." : "");
                if (checkMirrored)
                    plan.MirroredLine = !clear && plan.NoPlainPart
                        ? string.Format(inv3,
                            "mirrored parts checked: this file has no plain part to compare a mirrored part with, so each of this group's {0} answered by its own normals: {1} part(s) carry normals that point the way their stored faces do and had the glTF reversal undone{2}; {3} keep it",
                            mirroredCount, undoSet.Count, undoSet.Count > 0 ? " (" + names + ")" : "", mirroredCount - undoSet.Count)
                        : clear
                        ? string.Format(inv3,
                            "mirrored parts checked against their plain neighbours: {0} of {1} judged say this file already stores them facing outward{6}, so the glTF reversal is undone for {2} part(s) ({3}){4}{5}",
                            judgedUndo, judgedAll, undoSet.Count, names,
                            byConvention > 0 ? string.Format(inv3, "; {0} of them had no plain neighbour and follow that convention", byConvention) : "",
                            judgedKeep > 0 ? string.Format(inv3, "; {0} whose own seams disagree keep the reversal", judgedKeep) : "",
                            runVerdict.HasValue && judgedAll < 3 ? " (the verdict of the other groups in this fuse)" : "")
                        : judgedAll >= 3 && judgedKeep * 10 >= judgedAll * 9
                        ? string.Format(inv3,
                            "mirrored parts checked against their plain neighbours: {0} of {1} judged confirm the glTF reversal is right (a file stored the standard way), nothing changed",
                            judgedKeep, judgedAll)
                        : string.Format(inv3,
                            "mirrored parts checked against their plain neighbours: {0} of {1} mirrored part(s) judged ({2} say already facing outward, {3} say the glTF reversal is right), not enough agreement to act on, nothing changed",
                            judgedAll, mirroredCount, judgedUndo, judgedKeep);
                else if (clear)
                {
                    ownVerdictOff = true;
                    result.MirroredCheckWouldUndo = undoSet.Count;   // the parts the box would un-reverse (FuseGroups sets it for the groups that cannot see the answer themselves)
                }
                else if (byNormals) result.MirroredCheckWouldUndo = undoSet.Count;
            }
        }

        // LAP / TRIM STRIPS (2026-09-15, the Teutonic's Object_8): a part most of whose vertices coincide with OTHER parts'
        // vertices AND whose faces lie flat on those parts' faces is stitched onto their surface — riveted strakes lying
        // on the plates, trim on a wall. Welded in, it becomes a flap attached along the middle of the plate, and a
        // later reduction creases the plate along every strip (the dark lines along the strakes). It is not wrong to
        // fuse it; it is wrong to reduce the result. Say so — ONCE per fuse, naming the parts. Vertex sharing alone was
        // the first test and it was over-eager (2026-09-16, the lifeboats): a gunwale rail or keel band attached along
        // its whole length shares 100 % of its vertices by construction and is not a lap — its faces stand off the hull.
        // A lap's faces are PARALLEL to the plate's faces at the shared vertices (measured: 533 of 656 Object_8 strips).
        void FindStitchedParts()
        {
            Mark("islands");
            stitchedLine = null;
            if (picked.Count > 1)
            {
                var partsInClass = new Dictionary<int, HashSet<int>>();
                // over the vertices the parts' triangles NAME (realCount): the copies of a shared buffer that no triangle of
                // the part named were counted as the part's own, and every part of the Barbaros read "100% verts shared"
                for (int v = 0; v < realCount; v++) { if (!partsInClass.TryGetValue(classes[v], out HashSet<int> set)) partsInClass.Add(classes[v], set = new HashSet<int>()); set.Add(partOf[v]); }
                var vertsOf = new int[picked.Count]; var sharedOf = new int[picked.Count];
                for (int v = 0; v < realCount; v++) { vertsOf[partOf[v]]++; if (partsInClass[classes[v]].Count > 1) sharedOf[partOf[v]]++; }
                // faces with a corner in a shared class, grouped by that class, with unit normals (authored winding is fine: parallel is parallel)
                var facesAtClass = new Dictionary<int, List<int>>();
                var unit = new Vec3?[faceCount];
                for (int f = 0; f < faceCount; f++)
                    for (int c = 0; c < 3; c++)
                    {
                        int cls = classes[tris[f * 3 + c]];
                        if (partsInClass[cls].Count < 2) continue;
                        if (!facesAtClass.TryGetValue(cls, out List<int> lf)) facesAtClass.Add(cls, lf = new List<int>());
                        if (!lf.Contains(f)) lf.Add(f);
                        if (unit[f] == null) { Vec3 n = FCross(FSub(pos[tris[f * 3 + 1]], pos[tris[f * 3]]), FSub(pos[tris[f * 3 + 2]], pos[tris[f * 3]])); unit[f] = FLen(n) > 1e-18 ? FUnit(n) : new Vec3 { X = 0, Y = 0, Z = 0 }; }
                    }
                var touching = new int[picked.Count]; var lying = new int[picked.Count];
                for (int f = 0; f < faceCount; f++)
                {
                    if (unit[f] == null) continue;   // no shared corner
                    int p = partOf[tris[f * 3]]; touching[p]++;
                    // lying = parallel to a face of another part at a shared corner AND its centre sits on that face (within
                    // 1e-3 of the model's length: Object_8's strips sit 1e-4 off their plates; a lifeboat's cover shares the
                    // gunwale's vertices and is parallel to the rim faces there, but its centres are 0.5 m off them — measured 2026-09-16)
                    Vec3 centre = FScale(FAdd(FAdd(pos[tris[f * 3]], pos[tris[f * 3 + 1]]), pos[tris[f * 3 + 2]]), 1.0 / 3.0);
                    bool onSurface = false;
                    for (int c = 0; c < 3 && !onSurface; c++)
                    {
                        if (!facesAtClass.TryGetValue(classes[tris[f * 3 + c]], out List<int> others)) continue;
                        foreach (int g in others)
                            if (partOf[tris[g * 3]] != p && Math.Abs(FDot(unit[f].Value, unit[g].Value)) > 0.9   // parallel either way: a lap wound the other way is still a lap (review of ce91915)
                                && PointTriangleDistance(centre, pos[tris[g * 3]], pos[tris[g * 3 + 1]], pos[tris[g * 3 + 2]]) < longest * 1e-3) { onSurface = true; break; }
                    }
                    if (onSurface) lying[p]++;
                }
                var laps = new List<string>(); var stitching = new List<string>();
                for (int p = 0; p < picked.Count; p++)
                {
                    if (vertsOf[p] == 0 || sharedOf[p] * 5 < vertsOf[p] * 4 || vertsOf[p] * 4 >= realCount) continue;   // >= 80 % of its vertices shared: abutting plates share 50-65 % along their seams and are NOT laps (measured on the Teutonic)
                    double lie = touching[p] > 0 ? 100.0 * lying[p] / touching[p] : 0.0;
                    stitching.Add(string.Format(System.Globalization.CultureInfo.InvariantCulture, "{0} {1:0}% verts shared, {2:0}% of its touching faces lying on them", partNames[p], 100.0 * sharedOf[p] / vertsOf[p], lie));
                    if (lying[p] * 5 >= touching[p] * 4 && touching[p] > 0) laps.Add(partNames[p]);   // >= 80 % of its faces at the seam are parallel to the other part's: it lies ON the surface
                }
                if (stitching.Count > 0) stitchedLine = "stitched parts: " + string.Join("; ", stitching);   // added AFTER the summary and the islands line: Details[0] is what the Workshop status shows (review of ce91915)
                if (laps.Count > 0)
                    result.Warnings.Add(string.Format(System.Globalization.CultureInfo.InvariantCulture,
                        "{0} lap/trim strip(s) lying on the other parts' surface: {1}. Fused in, each becomes a flap along the middle of the plate and a later reduction creases the plate along it (dark lines). Leave them out of the group, or keep the fused part unreduced.",
                        laps.Count, string.Join(", ", laps.Select(n => "'" + n + "'"))));
            }

            Mark("stitched");
        }
    }
}
