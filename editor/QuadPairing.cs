// QuadPairing.cs — the PURE half of the Factory's "Pack mesh for the game" (2026-12-24).
// No Unity types: production compiles this in the editor assembly, Tests/HumankindAssetFramework.Tests.csproj compiles
// the same source Unity-free (the QuadEstimate / EditorRules pattern).
//
// WHY. The game stores a unit mesh as QUADS, four indices each, in one index buffer shared by every unit type, and that
// buffer stops at 16,777,216 indices (BufferRules.IndexCeiling: the mesh handle packs the start index into 24 bits).
// The SDK makes the quads at bake time (FxComponentMeshContentManager.ContentLayer.BuildStripificationQuad): it walks
// the triangles in their STORED order and gives each one the lowest later triangle that shares two of its vertex
// INDICES; a triangle that finds none costs a whole quad alone. Two things leave triangles alone that need not be:
//   - the order: the first-come pass takes a partner another triangle needed more;
//   - copies: two vertices that are equal in every attribute but stored twice share no index, so the triangles on
//     either side of them cannot pair (the importer's weld is off, to keep the converter's UV seams).
// Measured 2026-12-24 on the baked assets: the SailFrigate 80,882 quads -> 79,002 (2.3 %), the MotorTorpedoBoats
// 126,471 -> 121,298 (4.1 %) and 360,673 vertices -> 286,443. What is left over the half is triangles whose shared
// corners differ in their NORMAL (hard edges): merging those would change the shading, and this file does not.
//
// HOW. Pack() merges the vertices that are copies of an earlier one, bit for bit in every attribute (WeldRecords),
// then orders the triangles so the SDK's own pass pairs as many as can be paired (Reorder): the SDK cannot be told
// which triangles to pair, but its pass is decided by the order alone - a triangle stored directly before its partner
// takes that partner, because every earlier triangle is used by then and the partner is the lowest one left. So: the
// largest set of pairs (a maximum matching on "these two triangles share an edge and face the same way"), each pair
// as two consecutive triangles, then the triangles without a partner, then the degenerate ones. Triangles are only
// moved, never changed: same corners, same winding, same count.
//
// THE GUARD. GameQuadList models the SDK's pass (on the 267 baked mesh assets of one project it gives
// the quadCount the SDK stored, to the quad; three of them are Tests/sdk_quad_counts.txt). Pack runs it on the mesh as
// it is and on every candidate. A candidate may use no more quads, lose no correctly drawn triangle and add no new
// unexpected triangle. The comparison includes winding and multiplicity. The SDK redraws a partner
// with the winding of the first triangle, so a pair that faces opposite ways shows one of them flipped; a degenerate
// triangle can swallow a real one; two triangles that became the same after a merge draw as a front and a back; a
// quad whose fourth vertex is vertex 65,535 loses its second triangle. Anything else returns the mesh untouched, with
// the reason. The baker then holds the SDK to the prediction (UniversalBaker.CheckPackedQuads).
using System;
using System.Collections.Generic;

public static class QuadPairing
{
    /// <summary>The SDK's "no fourth vertex" mark (FxComponentMeshContentManager.CutStripIndex). It is a plain vertex
    /// index too: a quad whose fourth vertex IS vertex 65,535 loses its second triangle, and a lone triangle whose
    /// third corner is vertex 65,535 makes no quad at all. The port keeps both. Only a mesh of more than 65,535
    /// vertices can meet it, which a piece within the 16,320-quad draw ceiling cannot be.</summary>
    public const int CutStripIndex = 65535;

    // a triangle packs into one long, 21 bits a vertex
    const int MaxVertices = 1 << 21;

    // THE SAME TRAP AS QuadEstimate's (2026-09-13), walked into again and found by the review of PR #403: .NET's and
    // Mono's hash of a long is `low ^ high`, and a key packed from two or three NEARBY vertex indices collapses to a
    // handful of values - every lookup walks a chain. A piece of 28,800 triangles took 2.4 s to find its edge
    // neighbours and 34 ms with the bits mixed first (same result). Every dictionary of this file keyed by packed
    // indices uses this comparer.
    sealed class MixedLong : IEqualityComparer<long>
    {
        public bool Equals(long x, long y) => x == y;
        public int GetHashCode(long k)
        {
            unchecked { ulong z = (ulong)k; z ^= z >> 33; z *= 0xFF51AFD7ED558CCDUL; z ^= z >> 33; return (int)z ^ (int)(z >> 32); }
        }
    }
    static readonly MixedLong Mixed = new MixedLong();

    public sealed class Result
    {
        public int[] Triangles;          // the order to store: the new one when Applied, the given array otherwise
        public bool Applied;
        public int TriangleCount, QuadsBefore, QuadsAfter, Pairs;
        public int NotDrawnBefore, NotDrawnAfter;   // triangles of the mesh the SDK's quads do not draw as modelled (flipped or swallowed)
        public bool Maximum;             // false: the search stopped at its work budget, the pairs are fewer than possible
        public string Why;               // when not Applied: the reason, for the bake log
    }

    /// <summary>The SDK's BuildStripificationQuad: the quads it makes of `tris` in this order,
    /// four vertex indices each.</summary>
    public static int[] GameQuadList(int vertexCount, int[] tris)
    {
        if (tris == null) throw new ArgumentNullException(nameof(tris));
        if (tris.Length % 3 != 0) throw new ArgumentException("the index list is not whole triangles", nameof(tris));
        int n = tris.Length / 3;
        var used = new byte[n];                       // internalBuffer0
        // Index occurrences in stored order so looking up an edge does not scan both vertices' entire fan.
        // A degenerate edge (v,v) can pair with any triangle containing v, as in the SDK's vertex lookup.
        var edgeHeads = new Dictionary<long, int>(tris.Length, Mixed);
        var vertexHeads = new int[vertexCount];
        for (int v = 0; v < vertexCount; v++) vertexHeads[v] = -1;
        var nextEdge = new int[tris.Length];
        var nextVertex = new int[tris.Length];
        for (int t = n - 1; t >= 0; t--)
        {
            for (int k = 0; k < 3; k++)
            {
                int slot = t * 3 + k;
                int a = tris[slot], b = tris[t * 3 + (k + 1) % 3];
                nextVertex[slot] = vertexHeads[a];
                vertexHeads[a] = slot;
                if (a == b) continue;
                long edgeKey = EdgeKey(a, b);
                nextEdge[slot] = edgeHeads.TryGetValue(edgeKey, out int head) ? head : -1;
                edgeHeads[edgeKey] = slot;
            }
        }

        int Other(int a, int b)
        {
            if (a == b)
                return FirstUnused(ref vertexHeads[a], nextVertex, used);

            long edgeKey = EdgeKey(a, b);
            int head = edgeHeads[edgeKey], oldHead = head;
            int other = FirstUnused(ref head, nextEdge, used);
            if (head != oldHead) edgeHeads[edgeKey] = head;
            return other;
        }

        var quads = new int[n * 4];
        int count = 0;
        for (int j = 0; j < n; j++)
        {
            if (used[j] != 0) continue;
            used[j] = 1;
            int f0 = tris[j * 3], f1 = tris[j * 3 + 1], f2 = tris[j * 3 + 2];
            int m0 = Other(f0, f1);
            int m1 = Other(f1, f2);
            int m2 = Other(f2, f0);
            int mate = -1, edge = -1, e0 = -1, e1 = -1;
            bool found = false;
            if (m0 >= 0) { mate = m0; edge = 0; e0 = f0; e1 = f1; found = true; }
            if (m1 >= 0 && (mate == -1 || m1 < mate)) { mate = m1; edge = 1; e0 = f1; e1 = f2; found = true; }
            if (m2 >= 0 && (mate == -1 || m2 < mate)) { mate = m2; edge = 2; e0 = f2; e1 = f0; found = true; }
            int fourth = -1;
            if (mate >= 0)
            {
                int p0 = tris[mate * 3], p1 = tris[mate * 3 + 1], p2 = tris[mate * 3 + 2];
                fourth = (p0 != e0 && p0 != e1) ? p0 : ((p1 == e0 || p1 == e1) ? p2 : p1);
            }
            int q = count * 4;
            if (found)
            {
                switch (edge)
                {
                    case 0: quads[q] = fourth; quads[q + 1] = f1; quads[q + 2] = f0; quads[q + 3] = f2; break;
                    case 1: quads[q] = f0; quads[q + 1] = f1; quads[q + 2] = f2; quads[q + 3] = fourth; break;
                    default: quads[q] = fourth; quads[q + 1] = f0; quads[q + 2] = f2; quads[q + 3] = f1; break;
                }
                used[mate] = 2;
            }
            else { quads[q] = f0; quads[q + 1] = f1; quads[q + 2] = f2; quads[q + 3] = CutStripIndex; }
            int a = quads[q], b = quads[q + 1], c = quads[q + 2], d = quads[q + 3];
            // the SDK warns "Encoding mesh produce a degenerated quad" and does not count it: the next quad overwrites
            // the slot, and a partner it had taken stays used - that triangle is gone
            if (!(a == b || a == c || b == c || c == d)) count++;
        }
        var result = new int[count * 4];
        Array.Copy(quads, result, result.Length);
        return result;
    }

    /// <summary>How many quads the SDK makes of `tris` in this order - the number the baked skeleton stores as quadCount.</summary>
    public static int GameQuads(int vertexCount, int[] tris) => GameQuadList(vertexCount, tris).Length / 4;

    static long EdgeKey(int a, int b) => ((long)Math.Min(a, b) << 32) | (uint)Math.Max(a, b);

    static int FirstUnused(ref int head, int[] next, byte[] used)
    {
        while (head >= 0 && used[head / 3] != 0) head = next[head];
        return head >= 0 ? head / 3 : -1;
    }

    // a triangle as one number, whichever vertex it starts at: rotated so its lowest vertex leads (winding kept)
    static long Key(int a, int b, int c)
    {
        if (b < a && b <= c) { int t = a; a = b; b = c; c = t; }
        else if (c < a && c < b) { int t = a; a = c; c = b; b = t; }
        return ((long)a << 42) | ((long)b << 21) | (uint)c;
    }

    /// <summary>How many triangles of the mesh the quads do NOT draw as modelled. A quad is a strip of four vertices:
    /// (q0,q1,q2) and (q2,q1,q3), the second one absent when q3 is the cut mark. Degenerate triangles draw nothing on
    /// either side and are not counted.</summary>
    public static int NotDrawn(int[] tris, int[] quads) => Total(Missing(tris, quads, out _));

    // WHICH triangles of the mesh the quads do not draw as modelled: triangle (Key) -> how many copies of it are missing
    static Dictionary<long, int> Missing(int[] tris, int[] quads, out Dictionary<long, int> unexpected, int[] remap = null)
    {
        var drawn = new Dictionary<long, int>(quads.Length / 2, Mixed);
        void Add(int a, int b, int c)
        {
            if (remap != null) { a = remap[a]; b = remap[b]; c = remap[c]; }
            if (a == b || b == c || a == c) return;
            long k = Key(a, b, c);
            drawn.TryGetValue(k, out int have); drawn[k] = have + 1;
        }
        for (int q = 0; q + 3 < quads.Length; q += 4)
        {
            Add(quads[q], quads[q + 1], quads[q + 2]);
            // FillIndexBufferContentFromQuad: a fourth vertex equal to the cut mark becomes the third (no second triangle)
            if (quads[q + 3] != CutStripIndex) Add(quads[q + 2], quads[q + 1], quads[q + 3]);
        }
        var missing = new Dictionary<long, int>(Mixed);
        for (int t = 0; t + 2 < tris.Length; t += 3)
        {
            int a = tris[t], b = tris[t + 1], c = tris[t + 2];
            if (remap != null) { a = remap[a]; b = remap[b]; c = remap[c]; }
            if (a == b || b == c || a == c) continue;
            long k = Key(a, b, c);
            if (drawn.TryGetValue(k, out int have))
            {
                if (have == 1) drawn.Remove(k);
                else drawn[k] = have - 1;
            }
            else { missing.TryGetValue(k, out int gone); missing[k] = gone + 1; }
        }
        unexpected = drawn;
        return missing;
    }

    static int Total(Dictionary<long, int> counts) { int n = 0; foreach (var kv in counts) n += kv.Value; return n; }

    // how many triangles are missing `after` that were not already missing `before` (as a multiset: a second missing
    // copy of a triangle that had one missing copy counts)
    static int NewlyWrong(Dictionary<long, int> after, Dictionary<long, int> before)
    {
        int n = 0;
        foreach (var kv in after) { before.TryGetValue(kv.Key, out int had); if (kv.Value > had) n += kv.Value - had; }
        return n;
    }

    /// <summary>The same triangles in the order that makes the SDK pair as many of them as possible. See the file
    /// header. `workBudget` bounds the search (edge visits and blossom walks); past it the pairs found so far
    /// are used.</summary>
    public static Result Reorder(int vertexCount, int[] tris, long workBudget = DefaultWorkBudget)
    {
        if (tris == null) throw new ArgumentNullException(nameof(tris));
        if (tris.Length % 3 != 0) throw new ArgumentException("the index list is not whole triangles", nameof(tris));
        int n = tris.Length / 3;
        // past the limit a triangle no longer packs into one number: nothing is judged, so nothing is changed or counted
        if (vertexCount > MaxVertices)
        {
            int quads = GameQuads(vertexCount, tris);
            return new Result { Triangles = tris, TriangleCount = n, Maximum = true, Why = $"more than {MaxVertices:n0} vertices", QuadsBefore = quads, QuadsAfter = quads };
        }

        var before = GameQuadList(vertexCount, tris);
        var missingBefore = Missing(tris, before, out var unexpectedBefore);
        return Reorder(vertexCount, tris, workBudget, before.Length / 4, missingBefore, unexpectedBefore);
    }

    static Result Reorder(int vertexCount, int[] tris, long workBudget, int quadsBefore,
        Dictionary<long, int> missingBefore, Dictionary<long, int> unexpectedBefore)
    {
        int n = tris.Length / 3;
        var r = new Result { Triangles = tris, TriangleCount = n, Maximum = true };
        r.QuadsBefore = r.QuadsAfter = quadsBefore;
        r.NotDrawnBefore = r.NotDrawnAfter = Total(missingBefore);
        if (n < 2) { r.Why = "fewer than two triangles"; return r; }

        var orders = Orders(vertexCount, tris, workBudget, out int pairs, out bool maximum);
        r.Pairs = pairs; r.Maximum = maximum;
        foreach (var moved in orders)
        {
            var after = GameQuadList(vertexCount, moved);
            var missingAfter = Missing(moved, after, out var unexpectedAfter);
            int quads = after.Length / 4, wrong = Total(missingAfter);
            string why = WhyNot(r.QuadsBefore, quads, r.NotDrawnBefore, wrong, NewlyWrong(missingAfter, missingBefore));
            if (why == null && NewlyWrong(unexpectedAfter, unexpectedBefore) > 0)
                why = "the new order would draw an unexpected triangle";
            if (why != null) { if (!r.Applied) r.Why = why; continue; }
            if (r.Applied && (quads > r.QuadsAfter || (quads == r.QuadsAfter && wrong >= r.NotDrawnAfter))) continue;
            r.Triangles = moved; r.Applied = true; r.QuadsAfter = quads; r.NotDrawnAfter = wrong; r.Why = null;
        }
        return r;
    }

    /// <summary>THE GUARD of Reorder: null when a new order may replace the stored one, else the reason it may not.
    /// It must draw no triangle wrongly that the stored order draws as modelled (`newlyWrong`: by the set, not by the
    /// count), and it must gain: fewer quads, or as many with fewer triangles drawn wrongly.</summary>
    internal static string WhyNot(int quadsBefore, int quadsAfter, int wrongBefore, int wrongAfter, int newlyWrong)
    {
        if (newlyWrong > 0) return $"the new order would draw {newlyWrong} triangle(s) wrongly that the stored order draws as modelled";
        if (quadsAfter > quadsBefore || (quadsAfter == quadsBefore && wrongAfter >= wrongBefore)) return "the stored order already pairs as well";
        return null;
    }

    /// <summary>THE GUARD of the merge in Pack: a merged candidate is kept when it draws no triangle wrongly that the
    /// stored mesh draws as modelled and makes no more quads (as many is a gain already: it has fewer vertices).</summary>
    internal static bool MergeAllowed(int quadsBefore, int quads, int newlyWrong) => newlyWrong == 0 && quads <= quadsBefore;

    // The candidate orders, best guess first: the pairs of a maximum matching, each as two consecutive triangles; then
    // the triangles without a partner; then the degenerate ones. With degenerate triangles there is a second
    // candidate, degenerate ones BEFORE the unpaired: a real triangle left without a partner beside a degenerate one is
    // paired with it by the SDK, and whether it survives depends on the degenerate one's shape and on which of the two
    // comes first (review of PR #403: (2,1,1) beside (0,1,2) draws in both orders, (2,2,1) only when the real one is
    // first, (0,0,1) in neither). Reorder tries both and the guard chooses.
    static List<int[]> Orders(int vertexCount, int[] tris, long workBudget, out int pairs, out bool maximum)
    {
        int n = tris.Length / 3;
        var mate = Pairs(tris, n, workBudget, out maximum);
        pairs = 0;
        if (mate == null) return new List<int[]>();
        var front = new List<int>(n); var single = new List<int>(); var degenerate = new List<int>();
        for (int t = 0; t < n; t++)
        {
            if (mate[t] > t)
            {
                int a = t, b = mate[t];
                // vertex 65,535 in the fourth slot of the quad loses the second triangle; the other triangle first may avoid it
                if (vertexCount > CutStripIndex && FourthSlot(tris, a, b) == CutStripIndex && FourthSlot(tris, b, a) != CutStripIndex) { a = b; b = t; }
                front.Add(a); front.Add(b); pairs++;
            }
            else if (mate[t] < 0) (Degenerate(tris, t) ? degenerate : single).Add(t);
        }
        var result = new List<int[]> { Build(tris, front, single, degenerate) };
        if (degenerate.Count > 0 && single.Count > 0) result.Add(Build(tris, front, degenerate, single));
        return result;
    }

    static int[] Build(int[] tris, List<int> first, List<int> second, List<int> third)
    {
        var moved = new int[tris.Length];
        int at = 0;
        foreach (var part in new[] { first, second, third })
            foreach (int t in part) { moved[at++] = tris[t * 3]; moved[at++] = tris[t * 3 + 1]; moved[at++] = tris[t * 3 + 2]; }
        return moved;
    }

    // the vertex the SDK puts in the FOURTH slot of the quad it makes of `first` and its partner `second`, stored in
    // that order: the SDK takes the first of the three edges of `first` that reaches the partner
    static int FourthSlot(int[] tris, int first, int second)
    {
        int f0 = tris[first * 3], f1 = tris[first * 3 + 1], f2 = tris[first * 3 + 2];
        int p0 = tris[second * 3], p1 = tris[second * 3 + 1], p2 = tris[second * 3 + 2];
        bool In(int v) => v == p0 || v == p1 || v == p2;
        if (In(f0) && In(f1)) return f2;                                                        // [fourth, f1, f0, f2]
        if (In(f1) && In(f2)) return (p0 != f1 && p0 != f2) ? p0 : ((p1 == f1 || p1 == f2) ? p2 : p1);   // [f0, f1, f2, fourth]
        return f1;                                                                              // [fourth, f0, f2, f1]
    }

    /// <summary>The work the matching may spend (edge visits and blossom walks).
    /// Past it the pairs found by then are used. On the 260 body pieces of one project one piece reached it.</summary>
    public const long DefaultWorkBudget = 30_000_000L;

    public sealed class Packed
    {
        public int[] Triangles;      // the given array when nothing changed
        public int[] Kept;           // null: the vertices are untouched. Else Kept[i] = the old index of new vertex i, and Triangles index the new ones
        public bool Changed;
        public int QuadsBefore, QuadsAfter, VerticesBefore, VerticesAfter, NotDrawnBefore, NotDrawnAfter;
        public bool Maximum = true;  // false: a search stopped at its work budget
        public string Note;          // what was refused and why, for the bake log (null: nothing to say)
    }

    /// <summary>The mesh as the game stores it smallest: copies merged, triangles ordered for the SDK's pairing. See
    /// the file header. `records` is every attribute of every vertex as floats, `stride` to a vertex (null: the
    /// vertices are left alone and only the order changes).</summary>
    public static Packed Pack(int vertexCount, int[] tris, float[] records, int stride, long workBudget = DefaultWorkBudget)
    {
        if (tris == null) throw new ArgumentNullException(nameof(tris));
        if (tris.Length % 3 != 0) throw new ArgumentException("the index list is not whole triangles", nameof(tris));
        if (records != null && (stride <= 0 || records.Length != (long)vertexCount * stride))
            throw new ArgumentException("the vertex records do not hold `stride` floats for every vertex", nameof(records));
        var p = new Packed { Triangles = tris, VerticesBefore = vertexCount, VerticesAfter = vertexCount };
        if (vertexCount > MaxVertices)
        {
            p.QuadsBefore = p.QuadsAfter = GameQuads(vertexCount, tris);
            p.Note = $"more than {MaxVertices:n0} vertices: left as it is";
            return p;
        }
        var before = GameQuadList(vertexCount, tris);
        var missingBefore = Missing(tris, before, out var unexpectedBefore);
        p.QuadsBefore = p.QuadsAfter = before.Length / 4;
        p.NotDrawnBefore = p.NotDrawnAfter = Total(missingBefore);
        if (tris.Length < 6) return p;

        var order = Reorder(vertexCount, tris, workBudget, p.QuadsBefore, missingBefore, unexpectedBefore);
        p.Maximum = order.Maximum;
        if (records != null)
        {
            var map = WeldRecords(records, stride, out var kept, tris);
            if (kept.Length < vertexCount)
            {
                var merged = new int[tris.Length];
                for (int i = 0; i < tris.Length; i++) merged[i] = map[tris[i]];
                // Compare both draws in the merged index space, retaining which slots were cut in the original.
                var allowed = Missing(tris, before, out var allowedUnexpected, map);
                // the merged mesh in its stored order, and in the pairing orders
                var candidates = new List<int[]> { merged };
                candidates.AddRange(Orders(kept.Length, merged, workBudget, out _, out bool maximum));
                int[] best = null; int bestQuads = 0, bestWrong = 0, refusedQuads = -1, refusedNew = 0;
                foreach (var candidate in candidates)
                {
                    var quadList = GameQuadList(kept.Length, candidate);
                    var missing = Missing(candidate, quadList, out var unexpected);
                    int quads = quadList.Length / 4, wrong = Total(missing), newly = NewlyWrong(missing, allowed);
                    newly += NewlyWrong(unexpected, allowedUnexpected);
                    if (!MergeAllowed(p.QuadsBefore, quads, newly))
                    { if (refusedQuads < 0 || quads < refusedQuads) { refusedQuads = quads; refusedNew = newly; } continue; }
                    if (best == null || quads < bestQuads || (quads == bestQuads && wrong < bestWrong)) { best = candidate; bestQuads = quads; bestWrong = wrong; }
                }
                p.Maximum &= maximum;
                if (best != null && (!order.Applied || bestQuads < order.QuadsAfter ||
                    (bestQuads == order.QuadsAfter && bestWrong <= order.NotDrawnAfter)))
                {
                    p.Triangles = best; p.Kept = kept; p.Changed = true;
                    p.QuadsAfter = bestQuads; p.VerticesAfter = kept.Length; p.NotDrawnAfter = bestWrong;
                    return p;
                }
                if (best != null)
                    p.Note = "reordering the original vertices gave a better quad or triangle result than merging copies";
                else
                    p.Note = $"{vertexCount - kept.Length:n0} copied vertices were left alone: merged, the game would make {refusedQuads:n0} quad(s) against {p.QuadsBefore:n0} now " +
                             $"and introduce {refusedNew:n0} missing or unexpected triangle(s)";
            }
        }
        if (order.Applied) { p.Triangles = order.Triangles; p.Changed = true; p.QuadsAfter = order.QuadsAfter; p.NotDrawnAfter = order.NotDrawnAfter; }
        return p;
    }

    /// <summary>Which vertices are copies of an earlier one, every float of the record equal BIT FOR BIT (so +0 and -0
    /// stay apart and a NaN equals itself: nothing that could draw differently is merged). See WeldMap.
    /// With `tris`, a merge that the SDK's pass would turn into a wrongly drawn triangle is not made - the vertices at
    /// that spot keep a place of their own and the rest of the mesh merges (review of PR #403: one face stored twice
    /// made a whole piece refuse its merge). Two spots:
    ///   - two corners of ONE triangle are copies (a sliver of no area): merged it is a degenerate triangle, and the
    ///     SDK loses a real triangle to a degenerate neighbour;
    ///   - two triangles come to run the same edge in the SAME direction (they face opposite ways across it, or are
    ///     the same face stored twice): the SDK pairs them and draws one from the other side.
    /// A face and its own BACK on copied vertices do merge: they run every edge in opposite directions, and the SDK's
    /// quad of the two draws both as modelled.
    /// A vertex kept apart is apart everywhere, which is more than the least possible; it is the same for the same input.</summary>
    public static int[] WeldRecords(float[] records, int stride, out int[] kept, int[] tris = null)
    {
        int count = records.Length / stride;
        var bits = new int[records.Length];
        Buffer.BlockCopy(records, 0, bits, 0, records.Length * 4);
        Func<int, long> hash = v => { ulong h = 14695981039346656037UL; for (int i = v * stride, e = i + stride; i < e; i++) { h ^= (uint)bits[i]; h *= 1099511628211UL; } return (long)h; };
        Func<int, int, bool> same = (x, y) => { for (int i = 0; i < stride; i++) if (bits[x * stride + i] != bits[y * stride + i]) return false; return true; };
        var map = WeldMap(count, hash, same, out kept);
        if (tris == null || kept.Length == count) return map;
        var apart = new bool[count];
        // Keeping vertices apart only removes sharing, so it cannot make a new spot; the loop is for the spots that
        // show only once an earlier one is undone, and ends when a pass marks nothing.
        for (int pass = 0; pass < 16; pass++)
        {
            bool marked = false;
            var keptNow = kept; var mapNow = map;
            // the copies among a triangle's corners get a place of their own; true when one was newly marked
            bool Free(int t, int k0, int k1)
            {
                bool any = false;
                for (int k = k0; k <= k1; k++)
                {
                    int v = tris[t * 3 + k % 3];
                    if (keptNow[mapNow[v]] != v && !apart[v]) { apart[v] = true; any = true; }
                }
                return any;
            }
            var edges = new Dictionary<long, int>(Mixed);                                 // a directed edge -> the first triangle that runs it
            for (int t = 0; t + 2 < tris.Length; t += 3)
            {
                int ti = t / 3;
                int a = tris[t], b = tris[t + 1], c = tris[t + 2];
                int ma = map[a], mb = map[b], mc = map[c];
                // a sliver: the later of two corners that are copies of each other stays apart
                if (a != b && ma == mb && !apart[Math.Max(a, b)]) { apart[Math.Max(a, b)] = true; marked = true; }
                if (b != c && mb == mc && !apart[Math.Max(b, c)]) { apart[Math.Max(b, c)] = true; marked = true; }
                if (a != c && ma == mc && !apart[Math.Max(a, c)]) { apart[Math.Max(a, c)] = true; marked = true; }
                if (ma == mb || mb == mc || ma == mc) continue;
                for (int k = 0; k < 3; k++)
                {
                    int x = map[tris[t + k]], y = map[tris[t + (k + 1) % 3]];
                    long edge = ((long)x << 32) | (uint)y;
                    if (edges.TryGetValue(edge, out int firstEdge))
                    {
                        // already the same two vertices in the same direction in the mesh as it is: not the merge's doing
                        if (!RunsEdge(tris, firstEdge, tris[t + k], tris[t + (k + 1) % 3]) && (Free(ti, k, k + 1) || FreeEdge(tris, firstEdge, x, y, map, kept, apart))) marked = true;
                    }
                    else edges[edge] = ti;
                }
            }
            if (!marked) break;
            map = WeldMap(count, hash, same, out kept, apart);
        }
        return map;
    }

    // does triangle t run the edge a -> b, by the mesh's own indices?
    static bool RunsEdge(int[] tris, int t, int a, int b)
    {
        for (int k = 0; k < 3; k++) if (tris[t * 3 + k] == a && tris[t * 3 + (k + 1) % 3] == b) return true;
        return false;
    }

    // the copies among the two corners of triangle t that lie on the merged edge x -> y get a place of their own
    static bool FreeEdge(int[] tris, int t, int x, int y, int[] map, int[] kept, bool[] apart)
    {
        bool any = false;
        for (int k = 0; k < 3; k++)
        {
            int v = tris[t * 3 + k];
            if ((map[v] == x || map[v] == y) && kept[map[v]] != v && !apart[v]) { apart[v] = true; any = true; }
        }
        return any;
    }

    /// <summary>Which vertices are copies of an earlier one. `hash(v)` and `same(a, b)` are the caller's: the baker
    /// compares every attribute the mesh carries, bit for bit. Returns map[v] = the new index of v; kept vertices keep
    /// their order, and `kept[i]` is the old index of new vertex i.</summary>
    public static int[] WeldMap(int vertexCount, Func<int, long> hash, Func<int, int, bool> same, out int[] kept) =>
        WeldMap(vertexCount, hash, same, out kept, null);

    static int[] WeldMap(int vertexCount, Func<int, long> hash, Func<int, int, bool> same, out int[] kept, bool[] apart)
    {
        var map = new int[vertexCount];
        var firstOf = new Dictionary<long, int>(vertexCount);   // hash -> the first old vertex with it
        var nextSame = new int[vertexCount];                    // old vertex -> the next KEPT old vertex with the same hash
        var keep = new List<int>(vertexCount);
        for (int v = 0; v < vertexCount; v++)
        {
            if (apart != null && apart[v])
            {
                map[v] = keep.Count;
                keep.Add(v);
                continue;
            }
            long h = hash(v);
            int found = -1;
            if (firstOf.TryGetValue(h, out int head))
                for (int o = head; o >= 0; o = nextSame[o]) if (same(o, v)) { found = o; break; }
            if (found >= 0) { map[v] = map[found]; nextSame[v] = -1; continue; }
            map[v] = keep.Count; keep.Add(v);
            nextSame[v] = HeadOrNone(firstOf, h); firstOf[h] = v;
        }
        kept = keep.ToArray();
        return map;
    }
    static int HeadOrNone(Dictionary<long, int> firstOf, long h) => firstOf.TryGetValue(h, out int head) ? head : -1;

    static bool Degenerate(int[] tris, int t)
    {
        int a = tris[t * 3], b = tris[t * 3 + 1], c = tris[t * 3 + 2];
        return a == b || b == c || a == c;
    }

    // mate[t] = the triangle t is paired with, or -1. Two triangles may pair when one has an edge x->y and the other
    // y->x: they face the same way across it. That includes a triangle and its own back on the same three vertices -
    // the SDK's quad of the two, (c,b,a,c), draws both as modelled. A second copy of a triangle in the SAME direction
    // is never a partner: the SDK draws it from behind.
    static int[] Pairs(int[] tris, int n, long workBudget, out bool maximum)
    {
        // every directed edge -> the triangles that have it
        var head = new Dictionary<long, int>(n * 3, Mixed);
        var next = new int[n * 3];
        for (int t = 0; t < n; t++)
        {
            if (Degenerate(tris, t)) continue;
            for (int e = 0; e < 3; e++)
            {
                long k = ((long)tris[t * 3 + e] << 32) | (uint)tris[t * 3 + (e + 1) % 3];
                next[t * 3 + e] = head.TryGetValue(k, out int h) ? h : -1;
                head[k] = t * 3 + e;
            }
        }
        var adjStart = new int[n + 1];
        var adj = new List<int>(n * 3);
        var seen = new int[n];
        // A nonmanifold edge can connect every forward face to every reverse face. Bound graph construction
        // independently of the search budget so those edges cannot allocate a quadratic adjacency list.
        const int adjacencyBudget = 1_000_000;
        int visits = 0;
        for (int t = 0; t < n; t++)
        {
            adjStart[t] = adj.Count;
            if (Degenerate(tris, t)) continue;
            for (int e = 0; e < 3; e++)
            {
                int x = tris[t * 3 + e], y = tris[t * 3 + (e + 1) % 3];
                if (!head.TryGetValue(((long)y << 32) | (uint)x, out int slot)) continue;
                for (; slot >= 0; slot = next[slot])
                {
                    if (++visits > adjacencyBudget) { maximum = false; return null; }
                    int w = slot / 3;
                    if (w == t || seen[w] == t + 1) continue;
                    seen[w] = t + 1;
                    adj.Add(w);
                }
            }
        }
        adjStart[n] = adj.Count;
        return MaximumMatching(n, adjStart, adj.ToArray(), workBudget, out maximum);
    }

    /// <summary>A maximum matching of a general graph (Edmonds' blossom algorithm, breadth-first, started from a greedy
    /// matching). `adj[adjStart[v] .. adjStart[v+1])` are v's neighbours. Returns mate[v] or -1. A search that ends
    /// without a path removes its whole tree from the later searches (it can never be part of a path again). Past
    /// `workBudget` edge visits the search stops: `maximum` is then false and the matching is valid but may be short.</summary>
    public static int[] MaximumMatching(int n, int[] adjStart, int[] adj, long workBudget, out bool maximum)
    {
        var mate = new int[n];
        for (int i = 0; i < n; i++) mate[i] = -1;

        // greedy start: the vertices with the fewest neighbours choose first, each the free neighbour with the fewest
        // (a counting sort, so equal degrees keep their index order on every runtime: Array.Sort does not promise one,
        // and the same mesh must come out the same in Unity's Mono and in the test project's .NET)
        var byDegree = new int[n];
        var degree = new int[n];
        int maxDegree = 0;
        for (int i = 0; i < n; i++) { degree[i] = adjStart[i + 1] - adjStart[i]; if (degree[i] > maxDegree) maxDegree = degree[i]; }
        var bucket = new int[maxDegree + 2];
        for (int i = 0; i < n; i++) bucket[degree[i] + 1]++;
        for (int d = 0; d <= maxDegree; d++) bucket[d + 1] += bucket[d];
        for (int i = 0; i < n; i++) byDegree[bucket[degree[i]]++] = i;
        foreach (int v in byDegree)
        {
            if (mate[v] >= 0) continue;
            int best = -1;
            for (int i = adjStart[v]; i < adjStart[v + 1]; i++)
            {
                int w = adj[i];
                if (mate[w] < 0 && w != v && (best < 0 || degree[w] < degree[best] || (degree[w] == degree[best] && w < best))) best = w;
            }
            if (best >= 0) { mate[v] = best; mate[best] = v; }
        }

        // THE SEARCH NEVER LOOPS (2026-12-24): its walks follow `parent` and `mate` pointers, and a wrong pointer would
        // walk in a circle for ever - inside a bake. Every walk is therefore counted, and one that takes more steps than
        // there are vertices ends the search for good: the greedy pairs, which are sound by construction, are returned
        // with `maximum` false. (The first version of this search did hang on real meshes; a planted "blossoms are not
        // folded" hung the test host instead of failing a test.)
        var greedy = (int[])mate.Clone();
        bool broken = false;

        // Edmonds' search in its classic form: `tree` holds what the search from one root has reached (an OUTER vertex is
        // `used`, an INNER one has a `parent`), `baseOf` names the blossom a vertex was folded into. Everything a search
        // sets it sets on tree vertices only, so the reset walks the tree, not the graph.
        var parent = new int[n]; var baseOf = new int[n]; var mark = new int[n];
        var used = new bool[n]; var inBlossom = new bool[n]; var dead = new bool[n];
        for (int i = 0; i < n; i++) { parent[i] = -1; baseOf[i] = i; }
        var queue = new int[n];
        var tree = new List<int>();
        var flagged = new List<int>();
        int stamp = 0;
        long work = 0;
        maximum = true;

        for (int root = 0; root < n; root++)
        {
            if (mate[root] >= 0 || dead[root] || adjStart[root + 1] == adjStart[root]) continue;
            int qHead = 0, qTail = 0;
            tree.Clear();
            used[root] = true; tree.Add(root); queue[qTail++] = root;
            int end = -1;
            while (qHead < qTail && end < 0)
            {
                int v = queue[qHead++];
                for (int i = adjStart[v]; i < adjStart[v + 1]; i++)
                {
                    if (work >= workBudget) { maximum = false; goto done; }
                    int to = adj[i];
                    work++;
                    if (dead[to] || baseOf[v] == baseOf[to] || mate[v] == to) continue;
                    if (to == root || (mate[to] >= 0 && parent[mate[to]] >= 0))
                    {
                        // `to` is an outer vertex too: an odd cycle. Fold it onto the lowest base both sides share.
                        int a = v, b = to, lca;
                        stamp++;
                        int steps = 0; lca = -1;
                        for (; ; ) { a = baseOf[a]; mark[a] = stamp; work++; if (mate[a] < 0) break; a = parent[mate[a]]; if (a < 0 || ++steps > n) { broken = true; break; } }
                        if (broken) goto done;
                        for (steps = 0; ; ) { b = baseOf[b]; work++; if (mark[b] == stamp) { lca = b; break; } if (mate[b] < 0 || parent[mate[b]] < 0 || ++steps > n) { broken = true; break; } b = parent[mate[b]]; }
                        if (broken) goto done;
                        for (int side = 0; side < 2; side++)
                        {
                            int x = side == 0 ? v : to, child = side == 0 ? to : v;
                            steps = 0;
                            while (baseOf[x] != lca)
                            {
                                if (mate[x] < 0 || parent[mate[x]] < 0 || ++steps > n) { broken = true; goto done; }
                                int bx = baseOf[x], bm = baseOf[mate[x]];
                                if (!inBlossom[bx]) { inBlossom[bx] = true; flagged.Add(bx); }
                                if (!inBlossom[bm]) { inBlossom[bm] = true; flagged.Add(bm); }
                                parent[x] = child; child = mate[x]; x = parent[mate[x]];
                            }
                        }
                        work += tree.Count;
                        for (int k = 0; k < tree.Count; k++)
                        {
                            int t = tree[k];
                            if (!inBlossom[baseOf[t]]) continue;
                            baseOf[t] = lca;
                            if (!used[t]) { used[t] = true; queue[qTail++] = t; }
                        }
                        foreach (int f in flagged) inBlossom[f] = false;
                        flagged.Clear();
                    }
                    else if (parent[to] < 0)
                    {
                        parent[to] = v; tree.Add(to);
                        if (mate[to] < 0) { end = to; break; }
                        int m = mate[to];
                        used[m] = true; tree.Add(m); queue[qTail++] = m;
                    }
                }
            }
            if (end >= 0)
            {
                int steps = 0;
                for (int v = end; v != -1; ) { int pv = parent[v]; if (pv < 0 || ++steps > n) { broken = true; goto done; } int ppv = mate[pv]; mate[v] = pv; mate[pv] = v; v = ppv; }
            }
            // a search that found no path: nothing it reached can be on a path of a later search
            foreach (int t in tree) { used[t] = false; parent[t] = -1; baseOf[t] = t; if (end < 0) dead[t] = true; }
        }

        done:
        if (broken) { mate = greedy; maximum = false; }

        // the matching is checked, not trusted: every pair mutual and joined by an edge. A broken one is dropped whole.
        for (int v = 0; v < n; v++)
        {
            int m = mate[v];
            if (m < 0) continue;
            bool ok = m != v && m < n && mate[m] == v;
            if (ok) { ok = false; for (int i = adjStart[v]; i < adjStart[v + 1]; i++) if (adj[i] == m) { ok = true; break; } }
            if (!ok) { for (int i = 0; i < n; i++) mate[i] = -1; maximum = false; break; }
        }
        return mate;
    }
}
