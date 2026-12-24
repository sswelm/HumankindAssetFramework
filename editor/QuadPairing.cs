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
// THE GUARD. GameQuadList is the SDK's pass, ported line by line (on 14 baked meshes it gives the quadCount the SDK
// stored, to the quad). Pack runs it on the mesh as it is and on the result, and keeps the result only when it makes
// no more quads and draws the model's triangles at least as faithfully (the SDK redraws a partner with the winding of
// the first triangle, so a pair that faces opposite ways shows one of them flipped; a degenerate triangle can swallow
// a real one; two triangles that became the same after a merge draw as a front and a back). Anything else returns the
// mesh untouched, with the reason.
using System;
using System.Collections.Generic;

public static class QuadPairing
{
    /// <summary>The SDK's "no fourth vertex" mark (FxComponentMeshContentManager.CutStripIndex). It is a plain vertex
    /// index too: a quad whose fourth vertex IS vertex 65,535 loses its second triangle. The port keeps that.</summary>
    public const int CutStripIndex = 65535;

    // a triangle packs into one long, 21 bits a vertex
    const int MaxVertices = 1 << 21;

    public sealed class Result
    {
        public int[] Triangles;          // the order to store: the new one when Applied, the given array otherwise
        public bool Applied;
        public int TriangleCount, QuadsBefore, QuadsAfter, Pairs;
        public int NotDrawnBefore, NotDrawnAfter;   // triangles of the mesh the SDK's quads do not draw as modelled (flipped or swallowed)
        public bool Maximum;             // false: the search stopped at its work budget, the pairs are fewer than possible
        public string Why;               // when not Applied: the reason, for the bake log
    }

    /// <summary>The SDK's BuildStripificationQuad, ported line by line: the quads it makes of `tris` in this order,
    /// four vertex indices each.</summary>
    public static int[] GameQuadList(int vertexCount, int[] tris)
    {
        if (tris == null) throw new ArgumentNullException(nameof(tris));
        if (tris.Length % 3 != 0) throw new ArgumentException("the index list is not whole triangles", nameof(tris));
        int n = tris.Length / 3;
        var used = new byte[n];                       // internalBuffer0
        // FillTriangleData: for every vertex, the triangles that use it, in stored order (a triangle that names a
        // vertex twice is listed twice)
        var start = new int[vertexCount + 1];
        for (int k = 0; k < tris.Length; k++) start[tris[k] + 1]++;
        for (int v = 0; v < vertexCount; v++) start[v + 1] += start[v];
        var usage = new int[tris.Length];
        var fill = new int[vertexCount];
        for (int k = 0; k < tris.Length; k++) { int v = tris[k]; usage[start[v] + fill[v]++] = k / 3; }

        var quads = new int[n * 4];
        int count = 0;
        for (int j = 0; j < n; j++)
        {
            if (used[j] != 0) continue;
            used[j] = 1;
            int f0 = tris[j * 3], f1 = tris[j * 3 + 1], f2 = tris[j * 3 + 2];
            int m0 = Other(j, f0, f1, start, usage, used);
            int m1 = Other(j, f1, f2, start, usage, used);
            int m2 = Other(j, f2, f0, start, usage, used);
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

    // FindTheOtherTriangleThatShareThoseEdges: the lowest unused triangle that uses both vertices
    static int Other(int self, int v0, int v1, int[] start, int[] usage, byte[] used)
    {
        int a0 = start[v0], a1 = start[v0 + 1], b0 = start[v1], b1 = start[v1 + 1];
        for (int i = a0; i < a1; i++)
        {
            int t = usage[i];
            if (t == self || used[t] != 0) continue;
            for (int k = b0; k < b1; k++) if (usage[k] == t) return t;
        }
        return -1;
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
    public static int NotDrawn(int[] tris, int[] quads)
    {
        var drawn = new Dictionary<long, int>(quads.Length / 2);
        void Add(int a, int b, int c)
        {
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
        int missing = 0;
        for (int t = 0; t + 2 < tris.Length; t += 3)
        {
            int a = tris[t], b = tris[t + 1], c = tris[t + 2];
            if (a == b || b == c || a == c) continue;
            long k = Key(a, b, c);
            if (drawn.TryGetValue(k, out int have) && have > 0) drawn[k] = have - 1; else missing++;
        }
        return missing;
    }

    /// <summary>The same triangles in the order that makes the SDK pair as many of them as possible. See the file
    /// header. `workBudget` bounds the search (edge visits); past it the pairs found so far are used.</summary>
    public static Result Reorder(int vertexCount, int[] tris, long workBudget = DefaultWorkBudget)
    {
        if (tris == null) throw new ArgumentNullException(nameof(tris));
        if (tris.Length % 3 != 0) throw new ArgumentException("the index list is not whole triangles", nameof(tris));
        int n = tris.Length / 3;
        var r = new Result { Triangles = tris, TriangleCount = n, Maximum = true };
        if (n < 2) { r.Why = "fewer than two triangles"; r.QuadsBefore = r.QuadsAfter = n == 0 ? 0 : GameQuads(vertexCount, tris); return r; }
        if (vertexCount > MaxVertices) { r.Why = $"more than {MaxVertices:n0} vertices"; r.QuadsBefore = r.QuadsAfter = GameQuads(vertexCount, tris); return r; }

        var before = GameQuadList(vertexCount, tris);
        r.QuadsBefore = r.QuadsAfter = before.Length / 4;
        r.NotDrawnBefore = r.NotDrawnAfter = NotDrawn(tris, before);

        var mate = Pairs(tris, n, workBudget, out bool maximum);
        r.Maximum = maximum;

        // pairs first, each as two consecutive triangles; then the ones without a partner; then the degenerate ones.
        // (A real triangle left without a partner that shares two vertices with a degenerate one is lost in the SDK's
        // pass whichever of the two comes first - the pass pairs them and then refuses the quad. No order saves it;
        // NotDrawn counts it, before and after.)
        var order = new int[n];
        int at = 0;
        for (int t = 0; t < n; t++) if (mate[t] > t) { order[at++] = t; order[at++] = mate[t]; r.Pairs++; }
        for (int t = 0; t < n; t++) if (mate[t] < 0 && !Degenerate(tris, t)) order[at++] = t;
        for (int t = 0; t < n; t++) if (mate[t] < 0 && Degenerate(tris, t)) order[at++] = t;
        var moved = new int[tris.Length];
        for (int i = 0; i < n; i++)
        {
            int s = order[i] * 3;
            moved[i * 3] = tris[s]; moved[i * 3 + 1] = tris[s + 1]; moved[i * 3 + 2] = tris[s + 2];
        }

        var after = GameQuadList(vertexCount, moved);
        int quadsAfter = after.Length / 4, notDrawnAfter = NotDrawn(moved, after);
        r.Why = WhyNot(r.QuadsBefore, quadsAfter, r.NotDrawnBefore, notDrawnAfter);
        if (r.Why != null) return r;
        r.Triangles = moved; r.Applied = true; r.QuadsAfter = quadsAfter; r.NotDrawnAfter = notDrawnAfter;
        return r;
    }

    /// <summary>The work one search may spend (edge visits). About 1.5 s on a piece of 28,000 triangles; the pairs found
    /// by then are used.</summary>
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
        var before = GameQuadList(vertexCount, tris);
        var p = new Packed { Triangles = tris, VerticesBefore = vertexCount, VerticesAfter = vertexCount };
        p.QuadsBefore = p.QuadsAfter = before.Length / 4;
        p.NotDrawnBefore = p.NotDrawnAfter = NotDrawn(tris, before);
        if (tris.Length < 6) return p;

        if (records != null && vertexCount <= MaxVertices)
        {
            var map = WeldRecords(records, stride, out var kept, tris);
            if (kept.Length < vertexCount)
            {
                var merged = new int[tris.Length];
                for (int i = 0; i < tris.Length; i++) merged[i] = map[tris[i]];
                var w = Reorder(kept.Length, merged, workBudget);
                // fewer vertices at the same number of quads is a gain too
                if (w.QuadsAfter <= p.QuadsBefore && w.NotDrawnAfter <= p.NotDrawnBefore)
                {
                    p.Triangles = w.Triangles; p.Kept = kept; p.Changed = true; p.Maximum = w.Maximum;
                    p.QuadsAfter = w.QuadsAfter; p.VerticesAfter = kept.Length; p.NotDrawnAfter = w.NotDrawnAfter;
                    return p;
                }
                p.Note = $"{vertexCount - kept.Length:n0} copied vertices were left alone: merged, the game would make {w.QuadsAfter:n0} quad(s) and draw " +
                         $"{w.NotDrawnAfter:n0} triangle(s) wrongly, against {p.QuadsBefore:n0} and {p.NotDrawnBefore:n0} now";
            }
        }
        var a = Reorder(vertexCount, tris, workBudget);
        p.Maximum = a.Maximum;
        if (a.Applied) { p.Triangles = a.Triangles; p.Changed = true; p.QuadsAfter = a.QuadsAfter; p.NotDrawnAfter = a.NotDrawnAfter; }
        return p;
    }

    /// <summary>Which vertices are copies of an earlier one, every float of the record equal BIT FOR BIT (so +0 and -0
    /// stay apart and a NaN equals itself: nothing that could draw differently is merged). See WeldMap.</summary>
    /// With `tris`, two corners of one triangle are never merged into each other (the later vertex keeps a place of its
    /// own): a triangle of no area whose corners are copies would become a degenerate one, and the SDK's pass loses a
    /// real triangle to a degenerate neighbour.
    public static int[] WeldRecords(float[] records, int stride, out int[] kept, int[] tris = null)
    {
        int count = records.Length / stride;
        var bits = new int[records.Length];
        Buffer.BlockCopy(records, 0, bits, 0, records.Length * 4);
        Func<int, long> hash = v => { ulong h = 14695981039346656037UL; for (int i = v * stride, e = i + stride; i < e; i++) { h ^= (uint)bits[i]; h *= 1099511628211UL; } return (long)h; };
        Func<int, int, bool> same = (x, y) => { for (int i = 0; i < stride; i++) if (bits[x * stride + i] != bits[y * stride + i]) return false; return true; };
        var map = WeldMap(count, hash, same, out kept);
        if (tris == null) return map;
        bool[] apart = null;
        for (int t = 0; t + 2 < tris.Length; t += 3)
            for (int k = 0; k < 3; k++)
            {
                int a = tris[t + k], b = tris[t + (k + 1) % 3];
                if (a != b && map[a] == map[b]) (apart ?? (apart = new bool[count]))[Math.Max(a, b)] = true;
            }
        if (apart == null) return map;
        return WeldMap(count, hash, (x, y) => !apart[x] && !apart[y] && same(x, y), out kept);
    }

    /// <summary>Which vertices are copies of an earlier one. `hash(v)` and `same(a, b)` are the caller's: the baker
    /// compares every attribute the mesh carries, bit for bit. Returns map[v] = the new index of v; kept vertices keep
    /// their order, and `kept[i]` is the old index of new vertex i.</summary>
    public static int[] WeldMap(int vertexCount, Func<int, long> hash, Func<int, int, bool> same, out int[] kept)
    {
        var map = new int[vertexCount];
        var firstOf = new Dictionary<long, int>(vertexCount);   // hash -> the first old vertex with it
        var nextSame = new int[vertexCount];                    // old vertex -> the next KEPT old vertex with the same hash
        var keep = new List<int>(vertexCount);
        for (int v = 0; v < vertexCount; v++)
        {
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

    /// <summary>THE GUARD of Reorder: null when the new order may replace the stored one, else the reason it may not.
    /// Fewer quads, and no more triangles drawn wrongly than the stored order already has.</summary>
    internal static string WhyNot(int quadsBefore, int quadsAfter, int notDrawnBefore, int notDrawnAfter)
    {
        if (quadsAfter >= quadsBefore) return "the stored order already pairs as well";
        if (notDrawnAfter > notDrawnBefore) return $"the new order would draw {notDrawnAfter} triangle(s) wrongly against {notDrawnBefore} now";
        return null;
    }

    static bool Degenerate(int[] tris, int t)
    {
        int a = tris[t * 3], b = tris[t * 3 + 1], c = tris[t * 3 + 2];
        return a == b || b == c || a == c;
    }

    // mate[t] = the triangle t is paired with, or -1. Two triangles may pair when one has an edge x->y and the other
    // y->x (they face the same way across it) and their third vertices differ (not a triangle and its own back).
    static int[] Pairs(int[] tris, int n, long workBudget, out bool maximum)
    {
        // every directed edge -> the triangles that have it
        var head = new Dictionary<long, int>(n * 3);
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
        for (int t = 0; t < n; t++)
        {
            adjStart[t] = adj.Count;
            if (Degenerate(tris, t)) continue;
            int first = adj.Count;
            for (int e = 0; e < 3; e++)
            {
                int x = tris[t * 3 + e], y = tris[t * 3 + (e + 1) % 3], third = tris[t * 3 + (e + 2) % 3];
                if (!head.TryGetValue(((long)y << 32) | (uint)x, out int slot)) continue;
                for (; slot >= 0; slot = next[slot])
                {
                    int w = slot / 3;
                    if (w == t || tris[w * 3 + (slot % 3 + 2) % 3] == third) continue;
                    bool seen = false;
                    for (int i = first; i < adj.Count; i++) if (adj[i] == w) { seen = true; break; }
                    if (!seen) adj.Add(w);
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
            if (work > workBudget) { maximum = false; break; }
            int qHead = 0, qTail = 0;
            tree.Clear();
            used[root] = true; tree.Add(root); queue[qTail++] = root;
            int end = -1;
            while (qHead < qTail && end < 0)
            {
                int v = queue[qHead++];
                for (int i = adjStart[v]; i < adjStart[v + 1]; i++)
                {
                    int to = adj[i];
                    work++;
                    if (dead[to] || baseOf[v] == baseOf[to] || mate[v] == to) continue;
                    if (to == root || (mate[to] >= 0 && parent[mate[to]] >= 0))
                    {
                        // `to` is an outer vertex too: an odd cycle. Fold it onto the lowest base both sides share.
                        int a = v, b = to, lca;
                        stamp++;
                        for (; ; ) { a = baseOf[a]; mark[a] = stamp; work++; if (mate[a] < 0) break; a = parent[mate[a]]; }
                        for (; ; ) { b = baseOf[b]; work++; if (mark[b] == stamp) { lca = b; break; } b = parent[mate[b]]; }
                        for (int side = 0; side < 2; side++)
                        {
                            int x = side == 0 ? v : to, child = side == 0 ? to : v;
                            while (baseOf[x] != lca)
                            {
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
                for (int v = end; v != -1; ) { int pv = parent[v], ppv = mate[pv]; mate[v] = pv; mate[pv] = v; v = ppv; }
            // a search that found no path: nothing it reached can be on a path of a later search
            foreach (int t in tree) { used[t] = false; parent[t] = -1; baseOf[t] = t; if (end < 0) dead[t] = true; }
        }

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
