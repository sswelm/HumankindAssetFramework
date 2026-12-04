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
// THE RULE. Every pair - two triangles on the same three positions, wound opposite ways - is pulled apart: each face moves
// `step` along its own facing direction, so seen from its front each is the nearer of the two, by 2 x step. A vertex moves
// along the mean direction of the pair faces that use it (on one side of a smooth wall that is the wall's normal); faces
// outside any pair that share the vertex move with it, by a hair. Pair faces on one vertex that look opposite ways - the
// two faces of a pair built on the same vertices, a face wound against its neighbours - get a vertex each. Normals, UVs
// and everything else stay as they are.
//
// No Unity type: the baker hands over arrays (UniversalBaker.PartCoincidentTwins), the tests drive it directly.
using System;
using System.Collections.Generic;

public static class CoincidentTwinGap
{
    /// <summary>How far each face of a pair moves, in the bake's units (the game's): the copy's shift in the bake that looked
    /// clean in game on 2026-12-04 (0.044 file units on a ship of 147.89 baked to size 7). Both faces move, so the gap is twice this.</summary>
    public const float Step = 0.002f;

    public sealed class Result
    {
        /// <summary>3 per vertex; longer than the input by AddedFrom.Length.</summary>
        public float[] Positions;
        /// <summary>The triangles, with the corners that moved to a split vertex renumbered.</summary>
        public int[] Triangles;
        /// <summary>Per added vertex (number = the input's count + its place here): the vertex it copies everything but the position from.</summary>
        public int[] AddedFrom = new int[0];
        public int Pairs, VerticesMoved;
        public float StepUsed;
        public bool Changed => VerticesMoved > 0 || AddedFrom.Length > 0;
    }

    /// <summary>What Apply did, as one sentence for the bake's log.</summary>
    public static string Summary(Result r) =>
        r.Pairs + " reversed cop" + (r.Pairs == 1 ? "y lay" : "ies lay") + " exactly on a face; each face of a pair moved " + r.StepUsed.ToString("0.####", System.Globalization.CultureInfo.InvariantCulture) +
        " along its own facing direction (a gap of " + (2f * r.StepUsed).ToString("0.####", System.Globalization.CultureInfo.InvariantCulture) + "): " + r.VerticesMoved + " vertices moved, " + r.AddedFrom.Length + " added";

    /// <summary>Pull every coincident opposite pair of triangles apart. positions: 3 per vertex; triangles: 3 vertex numbers
    /// each, in the order the mesh draws them. The input arrays are not written.</summary>
    public static Result Apply(float[] positions, int[] triangles, float step = Step)
    {
        int nv = positions.Length / 3, nt = triangles.Length / 3;
        var r = new Result { Positions = positions, Triangles = triangles, StepUsed = step };
        if (nt == 0) return r;
        // one number per position (-0 and 0 are one place)
        var place = new Dictionary<(float, float, float), int>(); var pid = new int[nv];
        for (int v = 0; v < nv; v++)
        {
            var key = (positions[3 * v] + 0f, positions[3 * v + 1] + 0f, positions[3 * v + 2] + 0f);
            if (!place.TryGetValue(key, out int id)) { id = place.Count; place[key] = id; }
            pid[v] = id;
        }
        // a triangle's key: its three places from the lowest on, in its own winding; the reversed triangle has the last two swapped
        (int, int, int) Key(int t, bool reversed)
        {
            int a = pid[triangles[3 * t]], b = pid[triangles[3 * t + 1]], c = pid[triangles[3 * t + 2]];
            if (reversed) { int s = b; b = c; c = s; }
            if (b < a && b < c) { int s = a; a = b; b = c; c = s; } else if (c < a && c < b) { int s = a; a = c; c = b; b = s; }
            return (a, b, c);
        }
        bool Flat(int t) { int a = pid[triangles[3 * t]], b = pid[triangles[3 * t + 1]], c = pid[triangles[3 * t + 2]]; return a == b || b == c || a == c; }
        var byKey = new Dictionary<(int, int, int), List<int>>();
        for (int t = 0; t < nt; t++)
        {
            if (Flat(t)) continue;
            var k = Key(t, false);
            if (!byKey.TryGetValue(k, out var l)) byKey[k] = l = new List<int>();
            l.Add(t);
        }
        // pairs: each triangle with the first later triangle on its places wound the other way that has no partner yet
        var partner = new int[nt]; for (int t = 0; t < nt; t++) partner[t] = -1;
        for (int t = 0; t < nt; t++)
        {
            if (partner[t] >= 0 || Flat(t) || !byKey.TryGetValue(Key(t, true), out var opp)) continue;
            foreach (int u in opp)
                if (u > t && partner[u] < 0) { partner[t] = u; partner[u] = t; r.Pairs++; break; }
        }
        if (r.Pairs == 0) return r;

        // each pair face's own direction, and per vertex the pair faces on it
        var dir = new double[3 * nt]; var users = new List<int>[nv];
        for (int t = 0; t < nt; t++)
        {
            if (partner[t] < 0) continue;
            int a = triangles[3 * t], b = triangles[3 * t + 1], c = triangles[3 * t + 2];
            double ux = (double)positions[3 * b] - positions[3 * a], uy = (double)positions[3 * b + 1] - positions[3 * a + 1], uz = (double)positions[3 * b + 2] - positions[3 * a + 2];
            double vx = (double)positions[3 * c] - positions[3 * a], vy = (double)positions[3 * c + 1] - positions[3 * a + 1], vz = (double)positions[3 * c + 2] - positions[3 * a + 2];
            double gx = uy * vz - uz * vy, gy = uz * vx - ux * vz, gz = ux * vy - uy * vx, gl = Math.Sqrt(gx * gx + gy * gy + gz * gz);
            if (gl > 0.0) { dir[3 * t] = gx / gl; dir[3 * t + 1] = gy / gl; dir[3 * t + 2] = gz / gl; }
            for (int k = 0; k < 3; k++) { int v = triangles[3 * t + k]; if (users[v] == null) users[v] = new List<int>(); users[v].Add(3 * t + k); }
        }
        var outP = (float[])positions.Clone(); var outT = (int[])triangles.Clone();
        var addedFrom = new List<int>(); var addedP = new List<float>();
        for (int v = 0; v < nv; v++)
        {
            var us = users[v];
            if (us == null) continue;
            // pair faces on one vertex that look opposite ways cannot move with it both: those looking against the first one
            // (the other face of a pair using the same vertex, a face wound against its neighbours) get a vertex of their own
            int first = us[0] / 3; bool split = false;
            foreach (int corner in us) { int t = corner / 3; if (dir[3 * t] * dir[3 * first] + dir[3 * t + 1] * dir[3 * first + 1] + dir[3 * t + 2] * dir[3 * first + 2] < 0.0) { split = true; break; } }
            for (int group = 0; group < (split ? 2 : 1); group++)
            {
                double sx = 0.0, sy = 0.0, sz = 0.0; int lead = -1;
                foreach (int corner in us)
                {
                    int t = corner / 3;
                    bool against = dir[3 * t] * dir[3 * first] + dir[3 * t + 1] * dir[3 * first + 1] + dir[3 * t + 2] * dir[3 * first + 2] < 0.0;
                    if ((against ? 1 : 0) != group) continue;
                    if (lead < 0) lead = t;
                    sx += dir[3 * t]; sy += dir[3 * t + 1]; sz += dir[3 * t + 2];
                }
                if (lead < 0) continue;
                double sl = Math.Sqrt(sx * sx + sy * sy + sz * sz);
                if (!(sl > 1e-6)) { sx = dir[3 * lead]; sy = dir[3 * lead + 1]; sz = dir[3 * lead + 2]; sl = Math.Sqrt(sx * sx + sy * sy + sz * sz); }
                if (!(sl > 0.0)) continue;   // (a pair face without area has no direction)
                float px = (float)(positions[3 * v] + step * sx / sl), py = (float)(positions[3 * v + 1] + step * sy / sl), pz = (float)(positions[3 * v + 2] + step * sz / sl);
                if (group == 0) { outP[3 * v] = px; outP[3 * v + 1] = py; outP[3 * v + 2] = pz; r.VerticesMoved++; }
                else
                {
                    int nvx = nv + addedFrom.Count; addedFrom.Add(v); addedP.Add(px); addedP.Add(py); addedP.Add(pz);
                    foreach (int corner in us)
                    {
                        int t = corner / 3;
                        if (dir[3 * t] * dir[3 * first] + dir[3 * t + 1] * dir[3 * first + 1] + dir[3 * t + 2] * dir[3 * first + 2] < 0.0) outT[corner] = nvx;
                    }
                }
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
}
