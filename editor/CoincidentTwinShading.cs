// CoincidentTwinShading.cs - a reversed copy lying exactly on a face is shaded like that face (2026-12-04).
//
// THE GAME DRAWS IT WRONG OTHERWISE. A two-sided wall is a face and a reversed copy on the same three positions: the Vehicle
// Lab's Two-sided pass makes them, rips carry them. Unity's previews draw the copy only from behind. The game draws it over
// the face it lies on, lit by its own normal - the opposite one. On the PreDreadnought's turret domes (889 such pairs on the
// turret part, 3,750 on the ship) that gave black and white triangle patches in game while the Factory preview was clean
// (the user, 2026-12-04: "it doesn't look that good in game"). Measured the same day with one treatment per dome in one
// bake: the copies given the outer face's normals - clean in game; the copies moved 0.002 game units off the face - still
// patched; so it is the shading that has to agree, not the place. Why the game draws the back-facing copy is not established.
//
// THE RULE. Every pair - two triangles on the same three positions, wound opposite ways - ends with ONE normal per corner
// on both. Which of the two: the side the game's camera sees. From each pair's middle, rays leave towards the camera's
// directions (above the horizon); a ray that meets nothing counts for the side it left from. Pairs joined along an edge
// form a sheet, and a sheet decides as a whole (its faces' counts added, each on the sheet's own two sides), so one wall
// never ends half one way and half the other. A sheet seen as much from one side as the other - a free-standing rail, a
// flag - keeps the LATER face's normals: that is what the game showed before this rule, so such a sheet does not change.
// The face that gives way takes, corner by corner, the other's normal at the same position; a vertex it shares with faces
// that keep theirs is split.
//
// No Unity type: the baker hands over arrays (UniversalBaker.ShadeCoincidentTwinsAlike), the tests drive it directly.
using System;
using System.Collections.Generic;

public static class CoincidentTwinShading
{
    public sealed class Result
    {
        /// <summary>3 per vertex; longer than the input by VerticesAdded.</summary>
        public float[] Normals;
        /// <summary>The triangles, with the corners that moved to a split vertex renumbered.</summary>
        public int[] Triangles;
        /// <summary>Per added vertex (number = the input's count + its place here): the vertex it copies everything but the normal from.</summary>
        public int[] AddedFrom = new int[0];
        /// <summary>Pairs found; of those, already alike; made alike on the earlier face's normals; on the later's.</summary>
        public int Pairs, AlreadyAlike, EarlierWon, LaterWon;
        /// <summary>Sheets (pairs joined along edges); of those, seen from one side as much as from the other (the later face's normals kept).</summary>
        public int Sheets, SheetsUndecided;
        public int VerticesChanged, Rays;
        public bool Changed => VerticesChanged > 0 || AddedFrom.Length > 0;
    }

    /// <summary>What Apply did, as one sentence for the bake's log.</summary>
    public static string Summary(Result r) =>
        r.Pairs + " reversed cop" + (r.Pairs == 1 ? "y lies" : "ies lie") + " exactly on a face, in " + r.Sheets + " sheet(s); each pair now carries the normals of the side the camera sees: " +
        r.EarlierWon + " cop" + (r.EarlierWon == 1 ? "y" : "ies") + " took the first face's, " + r.LaterWon + " first face(s) took the copy's, " + r.AlreadyAlike + " were alike already (" +
        r.SheetsUndecided + " sheet(s) seen alike from both sides kept the copy's); " + r.VerticesChanged + " vertices changed, " + r.AddedFrom.Length + " added; " + r.Rays + " rays";

    /// <summary>The directions towards the game's camera: 16 round the compass at 30, 45, 60 and 75 degrees above the horizon
    /// (the camera looks down at 28 to 80 degrees), about the given up axis (0 = x, 1 = y, 2 = z).</summary>
    public static float[] CameraDirections(int upAxis)
    {
        var d = new float[3 * 64]; int a1 = (upAxis + 1) % 3, a2 = (upAxis + 2) % 3, k = 0;
        foreach (double elev in new[] { 30.0, 45.0, 60.0, 75.0 })
            for (int i = 0; i < 16; i++, k++)
            {
                double az = 2.0 * Math.PI * i / 16.0, ce = Math.Cos(elev * Math.PI / 180.0), se = Math.Sin(elev * Math.PI / 180.0);
                d[3 * k + upAxis] = (float)se; d[3 * k + a1] = (float)(ce * Math.Cos(az)); d[3 * k + a2] = (float)(ce * Math.Sin(az));
            }
        return d;
    }

    /// <summary>Make every coincident opposite pair of triangles one in its normals. positions and normals: 3 per vertex;
    /// triangles: 3 vertex numbers each, in the order the mesh draws them. Nothing is returned by reference: the input
    /// arrays are not written.</summary>
    public static Result Apply(float[] positions, float[] normals, int[] triangles, int upAxis)
    {
        int nv = positions.Length / 3, nt = triangles.Length / 3;
        var r = new Result { Normals = normals, Triangles = triangles };
        if (nt == 0 || normals == null || normals.Length != positions.Length) return r;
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
        var earlier = new List<int>();
        for (int t = 0; t < nt; t++)
        {
            if (partner[t] >= 0 || Flat(t) || !byKey.TryGetValue(Key(t, true), out var opp)) continue;
            foreach (int u in opp)
                if (u > t && partner[u] < 0) { partner[t] = u; partner[u] = t; earlier.Add(t); break; }
        }
        r.Pairs = earlier.Count;
        if (earlier.Count == 0) return r;

        // each pair's count: rays from its middle towards the camera that meet nothing, by the side of the EARLIER face they leave from
        float lox = float.MaxValue, loy = float.MaxValue, loz = float.MaxValue, hix = float.MinValue, hiy = float.MinValue, hiz = float.MinValue;
        for (int v = 0; v < nv; v++)
        {
            float x = positions[3 * v], y = positions[3 * v + 1], z = positions[3 * v + 2];
            if (x < lox) lox = x; if (x > hix) hix = x; if (y < loy) loy = y; if (y > hiy) hiy = y; if (z < loz) loz = z; if (z > hiz) hiz = z;
        }
        double size = Math.Sqrt((double)(hix - lox) * (hix - lox) + (double)(hiy - loy) * (hiy - loy) + (double)(hiz - loz) * (hiz - loz));
        float step = (float)(1e-4 * size);   // the ray starts this far out along its own direction: off the pair's plane, on the side it counts for
        var bvh = new BlenderBvh(positions, triangles); var dirs = CameraDirections(upAxis);
        var front = new int[earlier.Count]; var back = new int[earlier.Count];
        for (int e = 0; e < earlier.Count; e++)
        {
            int t = earlier[e], a = triangles[3 * t], b = triangles[3 * t + 1], c = triangles[3 * t + 2];
            double ax = positions[3 * a], ay = positions[3 * a + 1], az = positions[3 * a + 2];
            double ux = positions[3 * b] - ax, uy = positions[3 * b + 1] - ay, uz = positions[3 * b + 2] - az;
            double vx = positions[3 * c] - ax, vy = positions[3 * c + 1] - ay, vz = positions[3 * c + 2] - az;
            double gx = uy * vz - uz * vy, gy = uz * vx - ux * vz, gz = ux * vy - uy * vx, gl = Math.Sqrt(gx * gx + gy * gy + gz * gz);
            if (!(gl > 0.0)) continue;
            gx /= gl; gy /= gl; gz /= gl;
            float mx = (float)(ax + (ux + vx) / 3.0), my = (float)(ay + (uy + vy) / 3.0), mz = (float)(az + (uz + vz) / 3.0);
            for (int k = 0; k < dirs.Length / 3; k++)
            {
                float dx = dirs[3 * k], dy = dirs[3 * k + 1], dz = dirs[3 * k + 2];
                double side = gx * dx + gy * dy + gz * dz;
                if (Math.Abs(side) < 0.05) continue;   // along the face: it counts for neither side
                r.Rays++;
                if (bvh.RayCast(mx + dx * step, my + dy * step, mz + dz * step, dx, dy, dz, float.MaxValue, out _) >= 0) continue;
                if (side > 0.0) front[e]++; else back[e]++;
            }
        }

        // sheets: pairs joined along an edge; `turn` = +1 when the earlier face is wound as the sheet's first one, -1 when against it
        var edgeUsers = new Dictionary<(int, int), List<(int e, bool forward)>>();
        for (int e = 0; e < earlier.Count; e++)
        {
            int t = earlier[e];
            for (int k = 0; k < 3; k++)
            {
                int p = pid[triangles[3 * t + k]], q = pid[triangles[3 * t + (k + 1) % 3]];
                var ek = p < q ? (p, q) : (q, p);
                if (!edgeUsers.TryGetValue(ek, out var l)) edgeUsers[ek] = l = new List<(int, bool)>();
                l.Add((e, p < q));
            }
        }
        var sheet = new int[earlier.Count]; var turn = new int[earlier.Count];
        for (int e = 0; e < earlier.Count; e++) sheet[e] = -1;
        var votes = new List<long>(); var twisted = new List<bool>(); var queue = new Queue<int>();
        for (int e0 = 0; e0 < earlier.Count; e0++)
        {
            if (sheet[e0] >= 0) continue;
            int s = votes.Count; long vote = 0; bool twist = false;
            sheet[e0] = s; turn[e0] = 1; queue.Enqueue(e0);
            while (queue.Count > 0)
            {
                int e = queue.Dequeue(), t = earlier[e];
                vote += (long)turn[e] * (front[e] - back[e]);
                for (int k = 0; k < 3; k++)
                {
                    int p = pid[triangles[3 * t + k]], q = pid[triangles[3 * t + (k + 1) % 3]]; bool fwd = p < q;
                    foreach (var (o, ofwd) in edgeUsers[p < q ? (p, q) : (q, p)])
                    {
                        if (o == e) continue;
                        int want = ofwd != fwd ? turn[e] : -turn[e];   // neighbours wound alike run their shared edge opposite ways
                        if (sheet[o] < 0) { sheet[o] = s; turn[o] = want; queue.Enqueue(o); }
                        else if (turn[o] != want) twist = true;        // no two sides to it (three walls on one edge, a Moebius band)
                    }
                }
            }
            votes.Add(vote); twisted.Add(twist);
        }
        r.Sheets = votes.Count;
        for (int s = 0; s < votes.Count; s++) if (!twisted[s] && votes[s] == 0) r.SheetsUndecided++;

        // who gives way: on a sheet with two sides, the faces looking to its unseen side; equal or twisted: the earlier face
        // (the later face's normals are what the game showed before this rule)
        var target = new Dictionary<int, List<(int corner, float x, float y, float z)>>();   // per vertex: the corners that must change, and to what
        for (int e = 0; e < earlier.Count; e++)
        {
            int t = earlier[e], u = partner[t], s = sheet[e];
            bool earlierWins;
            if (twisted[s]) earlierWins = front[e] > back[e];
            else earlierWins = (long)turn[e] * votes[s] > 0;
            int win = earlierWins ? t : u, lose = earlierWins ? u : t; bool alike = true;
            for (int k = 0; k < 3; k++)
            {
                int lv = triangles[3 * lose + k], wv = -1;
                for (int j = 0; j < 3; j++) if (pid[triangles[3 * win + j]] == pid[lv]) wv = triangles[3 * win + j];
                float x = normals[3 * wv], y = normals[3 * wv + 1], z = normals[3 * wv + 2];
                if (normals[3 * lv] == x && normals[3 * lv + 1] == y && normals[3 * lv + 2] == z) continue;
                alike = false;
                if (!target.TryGetValue(lv, out var l)) target[lv] = l = new List<(int, float, float, float)>();
                l.Add((3 * lose + k, x, y, z));
            }
            if (alike) r.AlreadyAlike++; else if (earlierWins) r.EarlierWon++; else r.LaterWon++;
        }
        if (target.Count == 0) return r;

        // a vertex whose every corner changes to ONE normal changes in place; else each new normal gets a vertex of its own
        var keeps = new bool[nv];   // a corner on this vertex keeps the vertex's normal
        var changing = new HashSet<int>();
        foreach (var l in target.Values) foreach (var c in l) changing.Add(c.corner);
        for (int i = 0; i < triangles.Length; i++) if (!changing.Contains(i)) keeps[triangles[i]] = true;
        var outN = (float[])normals.Clone(); var outT = (int[])triangles.Clone();
        var addedFrom = new List<int>(); var addedN = new List<float>();
        var order = new List<int>(target.Keys); order.Sort();
        foreach (int v in order)
        {
            var made = new List<(float x, float y, float z, int vertex)>();
            foreach (var c in target[v])
            {
                int nvx = -1;
                foreach (var m in made) if (m.x == c.x && m.y == c.y && m.z == c.z) { nvx = m.vertex; break; }
                if (nvx < 0)
                {
                    if (!keeps[v] && made.Count == 0) { nvx = v; outN[3 * v] = c.x; outN[3 * v + 1] = c.y; outN[3 * v + 2] = c.z; r.VerticesChanged++; }
                    else { nvx = nv + addedFrom.Count; addedFrom.Add(v); addedN.Add(c.x); addedN.Add(c.y); addedN.Add(c.z); }
                    made.Add((c.x, c.y, c.z, nvx));
                }
                outT[c.corner] = nvx;
            }
        }
        if (addedFrom.Count > 0)
        {
            Array.Resize(ref outN, 3 * (nv + addedFrom.Count));
            for (int i = 0; i < addedN.Count; i++) outN[3 * nv + i] = addedN[i];
        }
        r.Normals = outN; r.Triangles = outT; r.AddedFrom = addedFrom.ToArray();
        return r;
    }
}
