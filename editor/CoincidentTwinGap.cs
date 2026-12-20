// CoincidentTwinGap.cs - a reversed copy lying exactly on a face is moved a hair off it (2026-12-04).
//
// THE GAME DRAWS IT WRONG OTHERWISE. A two-sided wall is a face and a reversed copy on the same three positions: the Vehicle
// Lab's Two-sided pass makes them, rips carry them. Unity's previews draw the copy only from behind. In game the two fight:
// on the PreDreadnought's turret domes (889 such pairs on the turret part, 3,750 on the ship) that gave black and white
// triangle patches while the Factory preview was clean (the user, 2026-12-04: "it doesn't look that good in game").
//
// WHAT THE GAME SHOWED, one bake with a treatment per dome, looked at by the user:
//   - the copies moved 0.002 game units inward, off the faces they lay on: CLEAN;
//   - the copies left in place but given the outer faces' normals: STILL PATCHED. (I first read the two domes the wrong way
//     round and built that second treatment into the bake; the next look in game showed the patches unchanged.)
// So the two faces must not lie in one place. Why the game misdraws them when they do is not established; the baker's own
// double-sided option already keeps its back shell off the front one for it.
//
// THE RULE. Where triangles lie on the same three positions wound opposite ways, the place belongs to the first of them;
// every later one wound the other way is a COPY and moves `gap` along its own facing direction, away from the first. The first face and every face outside a pair stay where they are,
// to the bit: the Lab's Two-sided pass appends its copies, so what moves is the copy and the surface the model was
// authored with is not touched. (A first cut moved both faces half the way each. A review measured what that did to the
// ship: 823 joins between a moved outer face and a neighbour on vertices of its own opened by 0.002, and 2,198 faces
// outside any pair were tilted by a moved corner - half the ship's triangles have an edge under 0.002.)
// A moving face takes its vertices with it. Copies that share a vertex and look nearly the same way (within 30 degrees
// of the first of them) move together along their mean direction, so a smooth wall of copies stays one sheet and each of
// them ends at least half the gap off its face at that corner; a copy looking elsewhere - round a crease, at a cone's tip
// - gets a vertex of its own there and moves its own way. A vertex that anything else uses (the first face of a pair
// built on the same vertices, a face outside any pair) is left to them: the copies' corners move to a new one.
// Normals, UVs and everything else stay as they are. A copy without area has no direction and is left.
//
// No Unity type: the baker hands over arrays (UniversalBaker.PartCoincidentTwins), the tests drive it directly.
using System;
using System.Collections.Generic;

public static class CoincidentTwinGap
{
    /// <summary>How far the copy ends from the face it lay on, in the bake's units (the game's). 0.002 was the copies' shift
    /// in the bake that looked clean in game on 2026-12-04 (0.044 file units on a ship of 147.89 baked to size 7); a copy
    /// that shares a vertex with copies up to 30 degrees off its own direction keeps at least half the gap at that corner,
    /// which is that tested 0.002.</summary>
    public const float Gap = 0.004f;
    /// <summary>The cosine of 30 degrees: copies on one vertex within this of the first of their group move together.</summary>
    const double Together = 0.8660254037844386;

    public sealed class Result
    {
        /// <summary>3 per vertex; longer than the input by AddedFrom.Length. The first face of every pair and every face
        /// outside a pair keep their positions to the bit.</summary>
        public float[] Positions;
        /// <summary>The triangles, with the corners that moved to a new vertex renumbered.</summary>
        public int[] Triangles;
        /// <summary>Per added vertex (number = the input's count + its place here): the vertex it copies everything but the position from.</summary>
        public int[] AddedFrom = new int[0];
        /// <summary>After parting atlas seams, the first render vertex at each resulting logical vertex.</summary>
        internal int[] SeamOf;
        /// <summary>Reversed copies found; of those moved; of those left because they have no area.</summary>
        public int Pairs, Moved, Flat;
        /// <summary>Vertices moved where they were (only copies used them).</summary>
        public int VerticesMoved;
        public float GapUsed;
        public bool Changed => VerticesMoved > 0 || AddedFrom.Length > 0;
    }

    /// <summary>What Apply did, as one sentence for the bake's log.</summary>
    public static string Summary(Result r) =>
        r.Pairs + " reversed cop" + (r.Pairs == 1 ? "y lay" : "ies lay") + " exactly on a face; " + r.Moved + " moved " + r.GapUsed.ToString("0.####", System.Globalization.CultureInfo.InvariantCulture) +
        " off " + (r.Moved == 1 ? "its face" : "their faces") + " along " + (r.Moved == 1 ? "its" : "their") + " own facing direction" + (r.Flat > 0 ? ", " + r.Flat + " without area left" : "") +
        "; the faces they lay on are untouched: " + r.VerticesMoved + " vertices moved, " + r.AddedFrom.Length + " added";

    /// <summary>Find the reversed copies and their first faces, in triangle order.</summary>
    internal static IEnumerable<(int Copy, int Face)> FindCopies(float[] positions, int[] triangles)
    {
        int nv = positions.Length / 3, nt = triangles.Length / 3;
        if (nt == 0) yield break;
        // one number per position (-0 and 0 are one place)
        var place = new Dictionary<(float, float, float), int>(); var pid = new int[nv];
        for (int v = 0; v < nv; v++)
        {
            var key = (positions[3 * v] + 0f, positions[3 * v + 1] + 0f, positions[3 * v + 2] + 0f);
            if (!place.TryGetValue(key, out int id)) { id = place.Count; place[key] = id; }
            pid[v] = id;
        }
        // a place - three positions - belongs to the FIRST triangle drawn on it; every later triangle there wound the other
        // way is a copy (a later one wound the same way is a plain duplicate and stays with the first)
        var first = new Dictionary<(int, int, int), (bool Way, int Face)>();
        for (int t = 0; t < nt; t++)
        {
            int a = pid[triangles[3 * t]], b = pid[triangles[3 * t + 1]], c = pid[triangles[3 * t + 2]];
            if (a == b || b == c || a == c) continue;   // two corners on one place: a line, and a line and its reverse are no pair
            if (b < a && b < c) { int s = a; a = b; b = c; c = s; } else if (c < a && c < b) { int s = a; a = c; c = b; b = s; }   // from the lowest place on, in its own winding
            bool way = b < c; var k = way ? (a, b, c) : (a, c, b);
            if (!first.TryGetValue(k, out var owner)) first[k] = (way, t);
            else if (owner.Way != way) yield return (t, owner.Face);
        }
    }

    /// <summary>Move every reversed copy off its first face. Positions have three values per vertex, and triangles have
    /// three vertex indices each. The input arrays are not written.</summary>
    public static Result Apply(float[] positions, int[] triangles, float gap = Gap)
    {
        int nv = positions.Length / 3, nt = triangles.Length / 3;
        var r = new Result { Positions = positions, Triangles = triangles, GapUsed = gap };
        var copies = new List<(int Copy, int Face)>(FindCopies(positions, triangles));
        r.Pairs = copies.Count;
        if (copies.Count == 0) return r;

        // each copy's own direction; per vertex the copies' corners on it, and whether anything else uses it
        var copy = new bool[nt];
        var dir = new double[3 * nt]; var users = new List<int>[nv]; var kept = new bool[nv];
        foreach (var (t, _) in copies)
        {
            int a = triangles[3 * t], b = triangles[3 * t + 1], c = triangles[3 * t + 2];
            double ux = (double)positions[3 * b] - positions[3 * a], uy = (double)positions[3 * b + 1] - positions[3 * a + 1], uz = (double)positions[3 * b + 2] - positions[3 * a + 2];
            double vx = (double)positions[3 * c] - positions[3 * a], vy = (double)positions[3 * c + 1] - positions[3 * a + 1], vz = (double)positions[3 * c + 2] - positions[3 * a + 2];
            double gx = uy * vz - uz * vy, gy = uz * vx - ux * vz, gz = ux * vy - uy * vx, gl = Math.Sqrt(gx * gx + gy * gy + gz * gz);
            if (!(gl > 0.0)) { r.Flat++; continue; }   // three places on one line: no direction, it stays
            copy[t] = true;
            dir[3 * t] = gx / gl; dir[3 * t + 1] = gy / gl; dir[3 * t + 2] = gz / gl; r.Moved++;
            for (int k = 0; k < 3; k++) { int v = triangles[3 * t + k]; if (users[v] == null) users[v] = new List<int>(); users[v].Add(3 * t + k); }
        }
        if (r.Moved == 0) return r;
        for (int i = 0; i < triangles.Length; i++) if (!copy[i / 3]) kept[triangles[i]] = true;
        var outP = (float[])positions.Clone(); var outT = (int[])triangles.Clone();
        var addedFrom = new List<int>(); var addedP = new List<float>();
        var lead = new List<int>(); var sum = new List<double>(); var groupOf = new List<int>();
        for (int v = 0; v < nv; v++)
        {
            var us = users[v];
            if (us == null) continue;
            // groups: a corner joins the first group whose first copy looks within 30 degrees of its own, or starts one
            lead.Clear(); sum.Clear(); groupOf.Clear();
            foreach (int corner in us)
            {
                int t = corner / 3, g = -1;
                for (int i = 0; i < lead.Count; i++)
                {
                    int l = lead[i];
                    if (dir[3 * t] * dir[3 * l] + dir[3 * t + 1] * dir[3 * l + 1] + dir[3 * t + 2] * dir[3 * l + 2] >= Together) { g = i; break; }
                }
                if (g < 0) { g = lead.Count; lead.Add(t); sum.Add(0.0); sum.Add(0.0); sum.Add(0.0); }
                sum[3 * g] += dir[3 * t]; sum[3 * g + 1] += dir[3 * t + 1]; sum[3 * g + 2] += dir[3 * t + 2];
                groupOf.Add(g);
            }
            for (int g = 0; g < lead.Count; g++)
            {
                double sx = sum[3 * g], sy = sum[3 * g + 1], sz = sum[3 * g + 2], sl = Math.Sqrt(sx * sx + sy * sy + sz * sz);   // (members within 30 degrees of one direction: never near zero)
                float px = (float)(positions[3 * v] + gap * sx / sl), py = (float)(positions[3 * v + 1] + gap * sy / sl), pz = (float)(positions[3 * v + 2] + gap * sz / sl);
                if (g == 0 && !kept[v]) { outP[3 * v] = px; outP[3 * v + 1] = py; outP[3 * v + 2] = pz; r.VerticesMoved++; continue; }
                int nvx = nv + addedFrom.Count; addedFrom.Add(v); addedP.Add(px); addedP.Add(py); addedP.Add(pz);
                for (int i = 0; i < us.Count; i++) if (groupOf[i] == g) outT[us[i]] = nvx;
            }
        }
        if (addedFrom.Count > 0)
        {
            Array.Resize(ref outP, 3 * (nv + addedFrom.Count));
            for (int i = 0; i < addedP.Count; i++) outP[3 * nv + i] = addedP[i];
        }
        r.Positions = outP; r.Triangles = outT; r.AddedFrom = addedFrom.ToArray();
        return r;
    }

    // UV copies share the original vertex's offset decision. Project the separated geometry back onto the
    // render vertices so each corner keeps its own UV and only deliberate geometric splits break smoothing.
    internal static Result ApplyAcrossSeams(float[] positions, int[] triangles, IReadOnlyList<int> seamOf, float gap = Gap)
    {
        int vertexCount = positions.Length / 3;
        if (seamOf == null || seamOf.Count != vertexCount) return Apply(positions, triangles, gap);
        int firstSeam = 0;
        while (firstSeam < vertexCount && seamOf[firstSeam] == firstSeam) firstSeam++;
        if (firstSeam == vertexCount) return Apply(positions, triangles, gap);

        var joined = new int[triangles.Length];
        for (int i = 0; i < joined.Length; i++) joined[i] = seamOf[triangles[i]];
        var result = Apply(positions, joined, gap);
        var points = result.Triangles;
        result.Triangles = triangles;
        if (!result.Changed) return result;

        var rendered = new int[triangles.Length];
        var pointOf = new List<int>(vertexCount);
        for (int i = 0; i < vertexCount; i++) pointOf.Add(-1);
        // Keep the original render index for corners the gap pass left on their original logical vertex,
        // even when a moved corner uses the same render index earlier in the triangle list.
        for (int i = 0; i < triangles.Length; i++)
        {
            int vertex = triangles[i];
            if (points[i] == seamOf[vertex]) pointOf[vertex] = points[i];
        }
        var addedFrom = new List<int>();
        var split = new Dictionary<(int Vertex, int Point), int>();
        for (int i = 0; i < triangles.Length; i++)
        {
            int vertex = triangles[i], point = points[i];
            if (pointOf[vertex] == -1) pointOf[vertex] = point;
            if (point == pointOf[vertex])
            {
                rendered[i] = vertex;
                continue;
            }
            if (!split.TryGetValue((vertex, point), out int index))
            {
                index = pointOf.Count;
                split.Add((vertex, point), index);
                pointOf.Add(point);
                addedFrom.Add(vertex);
            }
            rendered[i] = index;
        }

        var separated = new float[pointOf.Count * 3];
        var representatives = new int[result.Positions.Length / 3];
        var separatedSeams = new int[pointOf.Count];
        int moved = 0;
        for (int i = 0; i < pointOf.Count; i++)
        {
            int point = pointOf[i];
            separatedSeams[i] = i;
            if (point == -1)
            {
                Array.Copy(positions, 3 * i, separated, 3 * i, 3);
                continue;
            }
            Array.Copy(result.Positions, 3 * point, separated, 3 * i, 3);
            if (representatives[point] == 0) representatives[point] = i + 1;
            separatedSeams[i] = representatives[point] - 1;
            if (i < vertexCount && (positions[3 * i] != separated[3 * i] ||
                positions[3 * i + 1] != separated[3 * i + 1] || positions[3 * i + 2] != separated[3 * i + 2])) moved++;
        }

        result.Positions = separated;
        result.Triangles = rendered;
        result.AddedFrom = addedFrom.ToArray();
        result.VerticesMoved = moved;
        result.SeamOf = separatedSeams;
        return result;
    }
}
