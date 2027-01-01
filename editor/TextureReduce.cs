// TextureReduce.cs - the texture-true collapse behind the Vehicle Lab's "Keep the texture in place" (2027-01-01, user, on the
// Iowa's hull: "detailed texture on a surface that gets reduced tends to get distorted quite ugly"). HAF's own: Blender has no
// counterpart, so no Blender output is its oracle (Tests/TextureReduceTests.cs holds it to what it promises).
//
// WHY BLENDER'S COLLAPSE SMEARS (BlenderDecimate, bmesh_decimate_collapse.cc). Its cost is the SHAPE alone, and a hull side is
// flat: every collapse there costs nothing, so the plating is thinned in any order and to any place. Two things then go wrong.
// A vertex on a texture seam carries one coordinate per side; when it slides into one side, the corners of the other side keep
// the old coordinate at the new place, and that side is stretched over the gap. And the kept vertex goes to the quadric's
// optimum, off the edge, while its coordinate is blended ALONG the edge. Measured on the Iowa at the user's dials: the surface
// moved a centimetre, the texture more than 25 cm on 23 % of the hull.
//
// WHAT THIS DOES INSTEAD
//   * A vertex only ever moves onto a NEIGHBOUR (a half-edge collapse): every vertex that is left stands where the source had
//     it, with the coordinates the source gave it there. Nothing is blended.
//   * The corners of a vertex that agree on everything painted (each UV layer, each corner colour, the material) are one WEDGE;
//     a vertex on a seam has two or more. Collapsing v into u along an edge moves a wedge of v onto the wedge of u that lies in
//     the same face of that edge. Along a seam both sides are carried; across a seam one is not, and its corners stay behind.
//   * The cost is shape plus SLIDE, both in squared model units. Each face is, for each texture axis, a linear map from
//     position to coordinate; a wedge sums (map(p) - coordinate)^2 over the faces it came from, scaled by how much surface one
//     texture unit covers there. So a wedge left behind is charged the distance its texture is stretched, by the same sum.
//   * A seam edge adds the plane through it, upright on the face, to both its ends (Garland and Heckbert's constraint for a
//     discontinuity, as Blender does for an open border): a seam - also one between two flat colours, whose maps are constant and
//     charge nothing - keeps its line.
//   * A collapse that turns a face over on the surface is refused. One that turns it over in the TEXTURE pays as much as leaving an open border
//     by the length of the edge. It was refused too, until the review after the merge: the KMS Schnellboot's deck has a texture map that
//     folds back on itself, the refusals left nothing harmless to collapse, and the cut ate 58 % of the deck to reach its count.
//   * Among ropes and railings (`lines`) so is one that makes the surface round the vertex larger by a fifth. Welded, a ladder is rails
//     and rungs on shared vertices, and a junction sliding along its rail stays in every plane it was in: free, while the rung is pulled
//     out into a sheet over the gap. The USS Midway's mast wires and ladder came out as two black walls (305 units of surface became
//     502; 271 with the rule, and 211 by the dissolve, which loses wires). On closed bodies the rule refused harmless collapses and won nothing.
// THE SHADING GOES ALONG. A file's normals are stored as angles against the corner's fan of faces; the weld and the collapse
// change the fans, so the stored angles then mean another direction - the light and dark smears on the reduced Iowa's deck, its
// gun tubs shaded as if melted. TakeNormals reads every corner's direction while the fans are still the file's and leaves a
// NUMBER in the corner's place, which the weld and the triangulation carry as they carried the angles; a collapse gives a moved
// corner the direction its surface has at the new place; PutNormals marks the edges where two directions meet as sharp and
// stores the directions against the fans as they are at the end.
// The topology is BlenderDecimate's (the same degenerate test, the same edge collapse on the BMesh), and so is the target.
using System;
using System.Collections.Generic;

public static class TextureReduce
{
    const float SameUv = 1e-5f;             // corners within this on both axes carry the same coordinate
    const double BorderWeight = 100.0;      // an open border's plane: BOUNDARY_PRESERVE_WEIGHT
    const double SeamWeight = 10.0;         // a texture seam's plane
    const double MirrorWeight = 100.0;      // of the squared edge length: a face turned over in the texture
    const double LengthWeight = 1e-6;       // of the squared edge length: orders the free collapses, short edges first
    const double MaxDensity = 4.0;          // a face's surface per texture unit counts up to this many times the mesh's median
    const double FlipCos = 0.2;             // a face may not turn further than this (about 78 degrees) in one collapse
    const double LineGrowth = 1.2;          // among lines, the surface round a vertex may not grow past this in one collapse

    /// <summary>One wedge's texture error: the sum over its faces, for both axes, of scale^2 (g.p + d - s)^2, held as a
    /// quadric in p plus, per axis, the terms in the coordinate s.</summary>
    struct WedgeError
    {
        BlenderDecimate.Quadric q;
        double ux, uy, uz, ud, uu, vx, vy, vz, vd, vv;

        public void AddFace(double gx, double gy, double gz, double d, double scale2, bool second)
        {
            var p = BlenderDecimate.Quadric.FromPlane(gx, gy, gz, d); p.Mul(scale2); q.Add(p);
            if (second) { vx += scale2 * gx; vy += scale2 * gy; vz += scale2 * gz; vd += scale2 * d; vv += scale2; }
            else { ux += scale2 * gx; uy += scale2 * gy; uz += scale2 * gz; ud += scale2 * d; uu += scale2; }
        }
        public void Add(in WedgeError b)
        {
            q.Add(b.q);
            ux += b.ux; uy += b.uy; uz += b.uz; ud += b.ud; uu += b.uu; vx += b.vx; vy += b.vy; vz += b.vz; vd += b.vd; vv += b.vv;
        }
        public double At(double x, double y, double z, double u, double v)
            => Math.Max(0.0, q.Evaluate(x, y, z) - 2 * u * (ux * x + uy * y + uz * z + ud) + u * u * uu
                                                 - 2 * v * (vx * x + vy * y + vz * z + vd) + v * v * vv);
    }

    /// <summary>The mesh reduced to BlenderDecimate.FaceTarget(faces, factor), as BlenderDecimate.Collapse: triangles only, the
    /// face normals in place. Without a UV layer the slide is nothing and the shape alone decides. normals: TakeNormals' table,
    /// when d.CustomNormal holds its numbers. lines: the mesh is ropes or railings, whose gaps must stay open.</summary>
    public static void Collapse(BMesh bm, float factor, BlenderDecimate.MeshData d, float[] normals = null, Action checkpoint = null, bool lines = false)
        => new Run(bm, d, normals, lines).Reduce(factor, checkpoint);

    /// <summary>The surface of a mesh of triangles.</summary>
    internal static double Surface(BlenderRigAnim.MeshData d)
    {
        double sum = 0; var P = d.Positions;
        for (int c = 0; c + 2 < d.Faces.Length; c += 3)
        {
            int a = 3 * d.Faces[c], b = 3 * d.Faces[c + 1], e = 3 * d.Faces[c + 2];
            double x1 = (double)P[b] - P[a], y1 = (double)P[b + 1] - P[a + 1], z1 = (double)P[b + 2] - P[a + 2], x2 = (double)P[e] - P[a], y2 = (double)P[e + 1] - P[a + 1], z2 = (double)P[e + 2] - P[a + 2];
            double x = y1 * z2 - z1 * y2, y = z1 * x2 - x1 * z2, z = x1 * y2 - y1 * x2; sum += Math.Sqrt(x * x + y * y + z * z) / 2;
        }
        return sum;
    }

    const double SheetGrowth = 1.05;        // a part whose surface grew past this in the cut has gaps drawn shut

    /// <summary>The plain cut, unless it drew gaps shut: then the part is cut again as ropes are, and the cut whose surface is nearer the
    /// source's is taken, as a factor - half as large is as far off as twice as large. (A Rodina wire part: 2.4 of its surface by the
    /// plain cut and 0.8 by the rope's; the Great Eastern's paddle wheel 1.11 and 0.35.)</summary>
    internal static BlenderRigAnim.MeshData UnlessGrown(BlenderRigAnim.MeshData source, BlenderRigAnim.MeshData plain, Func<BlenderRigAnim.MeshData> asRopes)
    {
        double was = Surface(source), now = Surface(plain);
        if (!(now > SheetGrowth * was)) return plain;
        var ropes = asRopes(); double then = Surface(ropes);
        return Math.Max(then / was, was / then) < now / was ? ropes : plain;
    }

    // ---------------------------------------------------------------- the normals

    const double SameNormal = 0.9994;       // two directions within 2 degrees are one surface
    const double NearNormal = 0.766;        // ... and within 40 the nearest thing to it at the new place

    static int Number(short[] s, int corner) => (ushort)s[2 * corner] | (s[2 * corner + 1] << 16);

    /// <summary>A copy of the mesh whose CustomNormal holds a number per corner into the table returned (3 floats each: the
    /// corner's normal as the file means it); null when the mesh carries no normals of its own, and then nothing is copied.</summary>
    internal static float[] TakeNormals(ref BlenderRigAnim.MeshData d)
    {
        if (d.CustomNormal == null) return null;
        int nc = d.Faces.Length, nf = d.FaceCount; float[] table;
        var sharpFace = d.FaceSharp ?? new bool[nf]; var sharpEdges = VehicleProbe.SharpEdgeSet(d.Edges, d.EdgeSharp);
        if (d.PolyStart != null) table = VehicleProbe.PolygonCornerNormals(d.Positions, d.Faces, d.PolyStart, sharpFace, sharpEdges, d.CustomNormal);
        else
        {
            var d0 = new short[nc]; var d1 = new short[nc];
            for (int c = 0; c < nc; c++) { d0[c] = d.CustomNormal[2 * c]; d1[c] = d.CustomNormal[2 * c + 1]; }
            table = VehicleProbe.BlenderCornerNormals(d.Positions, d.Faces, sharpFace, d0, d1, sharpEdges);
        }
        var copy = d.ShallowCopy(); copy.CustomNormal = new short[2 * nc];
        for (int c = 0; c < nc; c++) { copy.CustomNormal[2 * c] = unchecked((short)c); copy.CustomNormal[2 * c + 1] = (short)(c >> 16); }
        d = copy;
        return table;
    }

    /// <summary>The mesh of triangles with its corners' numbers turned back into normals: every face smooth, an edge sharp where
    /// the two faces' directions differ at one of its ends, the directions stored against the fans that leaves.</summary>
    internal static BlenderRigAnim.MeshData PutNormals(BlenderRigAnim.MeshData d, float[] table)
    {
        int nc = d.Faces.Length, nf = nc / 3; var n = new float[3 * nc];
        for (int c = 0; c < nc; c++) Array.Copy(table, 3 * Number(d.CustomNormal, c), n, 3 * c, 3);
        var seen = new Dictionary<long, int>(nc, BlenderMesh.EdgeKeyComparer.Instance); var sharp = new HashSet<long>(BlenderMesh.EdgeKeyComparer.Instance);   // an edge -> the corner it leaves from in its first face
        for (int c = 0; c < nc; c++)
        {
            int next = c % 3 == 2 ? c - 2 : c + 1; long key = VehicleProbe.SharpEdgeKey(d.Faces[c], d.Faces[next]);
            if (!seen.TryGetValue(key, out int o)) { seen.Add(key, c); continue; }
            int oNext = o % 3 == 2 ? o - 2 : o + 1;
            bool opposed = d.Faces[o] == d.Faces[next];
            if (Dot(n, c, n, opposed ? oNext : o) < SameNormal || Dot(n, next, n, opposed ? o : oNext) < SameNormal) sharp.Add(key);
        }
        var r = d.ShallowCopy(); r.FaceSharp = new bool[nf];
        r.EdgeSharp = sharp.Count == 0 ? null : new bool[d.Edges.Length / 2];
        for (int e = 0; r.EdgeSharp != null && e < r.EdgeSharp.Length; e++) r.EdgeSharp[e] = sharp.Contains(VehicleProbe.SharpEdgeKey(d.Edges[2 * e], d.Edges[2 * e + 1]));
        r.CustomNormal = VehicleProbe.EncodeBMeshCustomNormals(d.Positions, d.Faces, r.FaceSharp, n, sharpEdges: VehicleProbe.SharpEdgeSet(r.Edges, r.EdgeSharp), bmesh: false);
        return r;
    }
    static double Dot(float[] a, int i, float[] b, int j) => (double)a[3 * i] * b[3 * j] + (double)a[3 * i + 1] * b[3 * j + 1] + (double)a[3 * i + 2] * b[3 * j + 2];

    sealed class Run
    {
        readonly BMesh bm; readonly BlenderDecimate.MeshData d; readonly float[] uv, normals; readonly bool lines;
        readonly BlenderDecimate.MeshData vertexOnly;      // what EdgeCollapse carries: the vertex layers; the corners are ours
        readonly BlenderDecimate.Quadric[] shape;          // per vertex
        readonly int[] wedge; readonly List<int> wedgeCorner = new List<int>();   // per corner its wedge; per wedge a corner that was in it at the start
        readonly float[] wedgeUv; readonly WedgeError[] slide;                    // per wedge
        readonly int[] counted; int turn;                  // per wedge: the last Cost that counted it
        readonly BlenderDecimate.Heap heap; readonly int[] node; readonly byte[] way;   // per edge: its heap node, and the direction it is queued for (bits 0-1), those still open to it (2-3), those that pay for a mirrored face (4-5)
        readonly List<int> lv = new List<int>(), lu = new List<int>();
        readonly int[] gone = new int[2];
        const byte KeepV1 = 1, KeepV2 = 2, Both = 3;

        public Run(BMesh bm, BlenderDecimate.MeshData d, float[] normals, bool lines)
        {
            this.bm = bm; this.d = d; this.lines = lines; this.normals = d.CustomNormal == null ? null : normals; uv = d.Uv.Count > 0 ? d.Uv[0] : null;
            vertexOnly = new BlenderDecimate.MeshData { PointColor = d.PointColor, DefNr = d.DefNr, DefWeight = d.DefWeight };
            shape = new BlenderDecimate.Quadric[bm.VertCount];
            wedge = new int[bm.LoopCount];
            FindWedges();
            wedgeUv = new float[2 * wedgeCorner.Count]; slide = new WedgeError[wedgeCorner.Count]; counted = new int[wedgeCorner.Count];
            if (uv != null) for (int w = 0; w < wedgeCorner.Count; w++) { wedgeUv[2 * w] = uv[2 * wedgeCorner[w]]; wedgeUv[2 * w + 1] = uv[2 * wedgeCorner[w] + 1]; }
            heap = new BlenderDecimate.Heap(bm.TotEdge); node = new int[bm.EdgeCount]; way = new byte[bm.EdgeCount];
            for (int e = 0; e < node.Length; e++) node[e] = -1;
        }

        // ------------------------------------------------------------ the wedges

        bool SamePaint(int a, int b)
        {
            if (bm.FMat[bm.LF[a]] != bm.FMat[bm.LF[b]]) return false;
            foreach (var u in d.Uv) if (!(Math.Abs(u[2 * a] - u[2 * b]) <= SameUv && Math.Abs(u[2 * a + 1] - u[2 * b + 1]) <= SameUv)) return false;
            foreach (var c in d.CornerColor) for (int k = 0; k < 4; k++) if (c[4 * a + k] != c[4 * b + k]) return false;
            return true;
        }

        void FindWedges()
        {
            for (int v = 0; v < bm.VertCount; v++)
            {
                if (!bm.VAlive[v] || bm.VE[v] == BMesh.None) continue;
                bm.LoopsOfVert(v, lv); int first = wedgeCorner.Count;
                foreach (int l in lv)
                {
                    int w = first; while (w < wedgeCorner.Count && !SamePaint(wedgeCorner[w], l)) w++;
                    if (w == wedgeCorner.Count) wedgeCorner.Add(l);
                    wedge[l] = w;
                }
            }
        }

        /// <summary>The corner of l's face at v, l being a corner whose edge has v at one end.</summary>
        int CornerAt(int l, int v) => bm.LV[l] == v ? l : bm.LNext[l];

        bool IsSeam(int e)
        {
            if (!bm.EdgeLoopPair(e, out int a, out int b)) return false;
            int v1 = bm.EV1[e], v2 = bm.EV2[e];
            return wedge[CornerAt(a, v1)] != wedge[CornerAt(b, v1)] || wedge[CornerAt(a, v2)] != wedge[CornerAt(b, v2)];
        }

        // ------------------------------------------------------------ what each vertex and wedge starts with

        double Co(int v, int k) => bm.VCo[3 * v + k];

        void AddFaces(Action checkpoint)
        {
            double median = MedianDensity(); var c = new int[3];
            for (int f = 0; f < bm.FaceCount; f++)
            {
                if ((f & 1023) == 0) checkpoint?.Invoke();
                if (!bm.FAlive[f]) continue;
                if (bm.FLen[f] != 3) throw new InvalidOperationException("TextureReduce: a face that is not a triangle");
                c[0] = bm.FLFirst[f]; c[1] = bm.LNext[c[0]]; c[2] = bm.LNext[c[1]];
                int a = bm.LV[c[0]];
                double nx = bm.FNo[3 * f], ny = bm.FNo[3 * f + 1], nz = bm.FNo[3 * f + 2];
                var plane = BlenderDecimate.Quadric.FromPlane(nx, ny, nz, -(nx * Co(a, 0) + ny * Co(a, 1) + nz * Co(a, 2)));
                for (int k = 0; k < 3; k++) shape[bm.LV[c[k]]].Add(plane);
                if (uv == null || !(median > 0)) continue;
                for (int axis = 0; axis < 2; axis++)
                {
                    if (!Gradient(c, axis, out double gx, out double gy, out double gz)) continue;
                    double slope = Math.Sqrt(gx * gx + gy * gy + gz * gz), scale = MaxDensity * median;
                    if (slope * scale > 1.0) scale = 1.0 / slope;                     // the surface one texture unit covers here
                    double off = uv[2 * c[0] + axis] - (gx * Co(a, 0) + gy * Co(a, 1) + gz * Co(a, 2));
                    for (int k = 0; k < 3; k++) slide[wedge[c[k]]].AddFace(gx, gy, gz, off, scale * scale, axis == 1);
                }
            }
        }

        /// <summary>The texture coordinate's slope over a triangle, a vector in its plane; false for a triangle without area.</summary>
        bool Gradient(int[] c, int axis, out double gx, out double gy, out double gz)
        {
            gx = gy = gz = 0;
            int a = bm.LV[c[0]], b = bm.LV[c[1]], e = bm.LV[c[2]];
            double x1 = Co(b, 0) - Co(a, 0), y1 = Co(b, 1) - Co(a, 1), z1 = Co(b, 2) - Co(a, 2), x2 = Co(e, 0) - Co(a, 0), y2 = Co(e, 1) - Co(a, 1), z2 = Co(e, 2) - Co(a, 2);
            double g11 = x1 * x1 + y1 * y1 + z1 * z1, g12 = x1 * x2 + y1 * y2 + z1 * z2, g22 = x2 * x2 + y2 * y2 + z2 * z2, det = g11 * g22 - g12 * g12;
            if (!(det > 1e-12 * g11 * g22)) return false;
            double s1 = (double)uv[2 * c[1] + axis] - uv[2 * c[0] + axis], s2 = (double)uv[2 * c[2] + axis] - uv[2 * c[0] + axis];
            double p = (s1 * g22 - s2 * g12) / det, q = (s2 * g11 - s1 * g12) / det;
            gx = p * x1 + q * x2; gy = p * y1 + q * y2; gz = p * z1 + q * z2;
            return true;
        }

        /// <summary>A triangle whose coordinate is one value along an axis: without an area in the texture, whatever the last bits say.
        /// The rounding of a palette's single point is not a picture: taken as one, it set the density and refused collapses.</summary>
        static bool Flat(double s1, double s2) => Math.Abs(s1) <= SameUv && Math.Abs(s2) <= SameUv;
        bool Pointlike(int a, int b, int c) => Flat((double)uv[2 * b] - uv[2 * a], (double)uv[2 * c] - uv[2 * a]) || Flat((double)uv[2 * b + 1] - uv[2 * a + 1], (double)uv[2 * c + 1] - uv[2 * a + 1]);

        /// <summary>The median over the faces of the length on the surface one texture unit covers. When no face has an area in the texture,
        /// the picture may still run along one axis (a gradient strip, a column of a palette): then that axis' own; 0 without either.</summary>
        double MedianDensity()
        {
            if (uv == null) return 0;
            var all = new List<double>();
            for (int f = 0; f < bm.FaceCount; f++)
            {
                if (!bm.FAlive[f]) continue;
                int c0 = bm.FLFirst[f], c1 = bm.LNext[c0], c2 = bm.LNext[c1], a = bm.LV[c0], b = bm.LV[c1], e = bm.LV[c2];
                double x1 = Co(b, 0) - Co(a, 0), y1 = Co(b, 1) - Co(a, 1), z1 = Co(b, 2) - Co(a, 2), x2 = Co(e, 0) - Co(a, 0), y2 = Co(e, 1) - Co(a, 1), z2 = Co(e, 2) - Co(a, 2);
                double nx = y1 * z2 - z1 * y2, ny = z1 * x2 - x1 * z2, nz = x1 * y2 - y1 * x2, area = Math.Sqrt(nx * nx + ny * ny + nz * nz), tex = Math.Abs(UvArea(c0, c1, c2));
                if (Pointlike(c0, c1, c2)) continue;
                if (area > 0 && tex > 0 && !double.IsInfinity(tex)) all.Add(Math.Sqrt(area / tex));
            }
            if (all.Count == 0) AlongOneAxis(all);
            if (all.Count == 0) return 0;
            all.Sort(); return all[all.Count / 2];
        }

        void AlongOneAxis(List<double> all)
        {
            var c = new int[3];
            for (int f = 0; f < bm.FaceCount; f++)
            {
                if (!bm.FAlive[f]) continue;
                c[0] = bm.FLFirst[f]; c[1] = bm.LNext[c[0]]; c[2] = bm.LNext[c[1]];
                for (int axis = 0; axis < 2; axis++)
                {
                    if (Flat((double)uv[2 * c[1] + axis] - uv[2 * c[0] + axis], (double)uv[2 * c[2] + axis] - uv[2 * c[0] + axis]) || !Gradient(c, axis, out double gx, out double gy, out double gz)) continue;
                    double slope = Math.Sqrt(gx * gx + gy * gy + gz * gz); if (slope > 0 && !double.IsInfinity(slope)) all.Add(1.0 / slope);
                }
            }
        }

        double UvArea(int a, int b, int c) => UvArea(uv[2 * a], uv[2 * a + 1], b, c);
        double UvArea(double u, double v, int b, int c) => (uv[2 * b] - u) * (uv[2 * c + 1] - v) - (uv[2 * b + 1] - v) * (uv[2 * c] - u);

        void AddLines()
        {
            for (int e = 0; e < bm.EdgeCount; e++)
            {
                if (!bm.EAlive[e] || bm.EL[e] == BMesh.None) continue;
                double weight = bm.EdgeIsBoundary(e) ? BorderWeight : IsSeam(e) ? SeamWeight : 0;
                if (weight == 0) continue;
                int first = bm.EL[e], l = first, v1 = bm.EV1[e], v2 = bm.EV2[e];
                double x = Co(v2, 0) - Co(v1, 0), y = Co(v2, 1) - Co(v1, 1), z = Co(v2, 2) - Co(v1, 2);
                do
                {
                    int f = bm.LF[l]; double nx = bm.FNo[3 * f], ny = bm.FNo[3 * f + 1], nz = bm.FNo[3 * f + 2];
                    double px = y * nz - z * ny, py = z * nx - x * nz, pz = x * ny - y * nx, len = Math.Sqrt(px * px + py * py + pz * pz);
                    if (len <= 0) continue;
                    px /= len; py /= len; pz /= len;
                    var q = BlenderDecimate.Quadric.FromPlane(px, py, pz, -(px * Co(v1, 0) + py * Co(v1, 1) + pz * Co(v1, 2))); q.Mul(weight);
                    shape[v1].Add(q); shape[v2].Add(q);
                } while ((l = bm.LRadialNext[l]) != first);
            }
        }

        // ------------------------------------------------------------ the cost of an edge, and its turn

        /// <summary>The wedges the edge's faces hold at v, and where each goes at u: 1 or 2, or 0 when one wedge of v would have to
        /// become two different ones (the end of a seam).</summary>
        int Carried(int e, int v, int u, out int v0, out int u0, out int v1, out int u1)
        {
            int a = bm.EL[e], b = bm.LRadialNext[a];
            v0 = wedge[CornerAt(a, v)]; u0 = wedge[CornerAt(a, u)]; v1 = wedge[CornerAt(b, v)]; u1 = wedge[CornerAt(b, u)];
            if (v0 != v1) return 2;
            return u0 == u1 ? 1 : 0;
        }

        double SlideAt(int w, int at, int paint)
        {
            double c = slide[w].At(Co(at, 0), Co(at, 1), Co(at, 2), wedgeUv[2 * paint], wedgeUv[2 * paint + 1]);
            return c < double.PositiveInfinity ? c : 0;      // a coordinate that is no number has no place to slide from
        }

        /// <summary>What moving v onto u costs: the shape's squared error afterwards and that of the texture v brings along. (u's own
        /// texture stays where it is; counting what it has gathered changed nothing on five models.)</summary>
        double Cost(int e, int v, int u, List<int> atV)
        {
            int n = Carried(e, v, u, out int v0, out int u0, out int v1, out int u1);
            if (n == 0) return double.PositiveInfinity;
            double x = Co(u, 0), y = Co(u, 1), z = Co(u, 2), dx = x - Co(v, 0), dy = y - Co(v, 1), dz = z - Co(v, 2);
            double cost = Math.Abs(shape[v].Evaluate(x, y, z)) + Math.Abs(shape[u].Evaluate(x, y, z)) + LengthWeight * (dx * dx + dy * dy + dz * dz);
            if (uv == null) return cost;
            turn++;
            foreach (int l in atV)
            {
                int w = wedge[l]; if (counted[w] == turn) continue;
                counted[w] = turn; cost += SlideAt(w, u, w == v0 ? u0 : w == v1 ? u1 : w);
            }
            return cost;
        }

        void Queue(int e, int open, int paid = 0)
        {
            bool can = bm.EL[e] != BMesh.None && (bm.EdgeIsManifold(e) || bm.EdgeIsBoundary(e));
            double keep1 = double.PositiveInfinity, keep2 = double.PositiveInfinity;
            if (can)
            {
                int v1 = bm.EV1[e], v2 = bm.EV2[e];
                double x = Co(v2, 0) - Co(v1, 0), y = Co(v2, 1) - Co(v1, 1), z = Co(v2, 2) - Co(v1, 2), mirror = MirrorWeight * (x * x + y * y + z * z);
                bm.LoopsOfVert(v1, lv); bm.LoopsOfVert(v2, lu);
                if ((open & KeepV1) != 0) keep1 = Cost(e, v2, v1, lu) + ((paid & KeepV1) != 0 ? mirror : 0);
                if ((open & KeepV2) != 0) keep2 = Cost(e, v1, v2, lv) + ((paid & KeepV2) != 0 ? mirror : 0);
            }
            double best = Math.Min(keep1, keep2);
            if (!(best < BlenderDecimate.CostInvalid)) { Drop(e); return; }
            way[e] = (byte)((keep1 <= keep2 ? KeepV1 : KeepV2) | open << 2 | paid << 4);
            heap.InsertOrUpdate(ref node[e], (float)best, e);
        }
        void Drop(int e) { if (node[e] != -1) { heap.Remove(node[e]); node[e] = -1; } }

        enum Verdict { Fits, Mirrors, Refused }

        /// <summary>Would moving v onto u turn a face over on the surface - or, among lines, draw a sheet over a gap? Then it is refused. Or over
        /// in the texture alone? Then it mirrors, and has to pay.</summary>
        Verdict Judge(int e, int v, int u)
        {
            int n = Carried(e, v, u, out int v0, out int u0, out int v1, out int u1); bool mirrors = false;
            if (n == 0) return Verdict.Refused;
            bm.LoopsOfVert(v, lv); double before3 = 0, after3 = 0;     // the surface round v
            foreach (int l in lv)
            {
                int ln = bm.LNext[l], lp = bm.LPrev[l], b = bm.LV[ln], c = bm.LV[lp];
                Cross(v, b, c, out double ox, out double oy, out double oz); double old = Math.Sqrt(ox * ox + oy * oy + oz * oz); before3 += old;
                if (bm.LE[l] == e || bm.LE[bm.LPrev[l]] == e) continue;
                Cross(u, b, c, out double nx, out double ny, out double nz); double now = Math.Sqrt(nx * nx + ny * ny + nz * nz); after3 += now;
                if (old > 0 && ox * nx + oy * ny + oz * nz <= FlipCos * old * now) return Verdict.Refused;
                if (uv == null) continue;
                int w = wedge[l], to = w == v0 ? u0 : w == v1 ? u1 : w;
                if (to == w || Pointlike(l, ln, lp)) continue;
                double before = UvArea(l, ln, lp), after = UvArea(wedgeUv[2 * to], wedgeUv[2 * to + 1], ln, lp);
                if (before != 0 && before * after <= 0) mirrors = true;
            }
            return lines && after3 > LineGrowth * before3 ? Verdict.Refused : mirrors ? Verdict.Mirrors : Verdict.Fits;
        }
        void Cross(int a, int b, int c, out double x, out double y, out double z)
        {
            double x1 = Co(b, 0) - Co(a, 0), y1 = Co(b, 1) - Co(a, 1), z1 = Co(b, 2) - Co(a, 2), x2 = Co(c, 0) - Co(a, 0), y2 = Co(c, 1) - Co(a, 1), z2 = Co(c, 2) - Co(a, 2);
            x = y1 * z2 - z1 * y2; y = z1 * x2 - x1 * z2; z = x1 * y2 - y1 * x2;
        }

        /// <summary>The edge's two faces are on the same three vertices: EdgeCollapse declines it.</summary>
        bool BackToBack(int e) => bm.EdgeLoopPair(e, out int a, out int b) && bm.LV[bm.LPrev[a]] == bm.LV[bm.LPrev[b]];

        // ------------------------------------------------------------ the collapse

        public void Reduce(float factor, Action checkpoint)
        {
            int target = BlenderDecimate.FaceTarget(bm.TotFace, factor);
            AddFaces(checkpoint); AddLines();
            for (int e = 0; e < bm.EdgeCount; e++) { if ((e & 1023) == 0) checkpoint?.Invoke(); if (bm.EAlive[e]) Queue(e, Both); }
            while (bm.TotFace > target && !heap.IsEmpty)
            {
                checkpoint?.Invoke();
                int e = heap.PopMin(); node[e] = -1;
                bool keep1 = (way[e] & KeepV1) != 0; int u = keep1 ? bm.EV1[e] : bm.EV2[e], v = keep1 ? bm.EV2[e] : bm.EV1[e];
                if (BlenderDecimate.IsDegenerateTopology(bm, e) || BackToBack(e)) continue;   // it may fit later: a collapse at either end queues it again
                int way1 = way[e] & Both, open = way[e] >> 2 & Both, paid = way[e] >> 4;
                var verdict = Judge(e, v, u);
                if (verdict == Verdict.Refused) { if (open != way1) Queue(e, open & ~way1, paid); continue; }     // the other direction is still to try
                if (verdict == Verdict.Mirrors && (paid & way1) == 0) { Queue(e, open, paid | way1); continue; }   // at its price, when its turn comes
                Merge(e, v, u);
            }
        }

        /// <summary>The corners of v (in lv) take the direction their surface has at u: the one in the edge's face whose direction
        /// at v is theirs, else the nearest at u within 40 degrees, else they keep their own.</summary>
        void MoveNormals(int e, int v, int u)
        {
            int a = bm.EL[e], b = bm.LRadialNext[a], na = Number(d.CustomNormal, CornerAt(a, v)), nb = Number(d.CustomNormal, CornerAt(b, v)),
                ua = Number(d.CustomNormal, CornerAt(a, u)), ub = Number(d.CustomNormal, CornerAt(b, u));
            bm.LoopsOfVert(u, lu);
            foreach (int l in lv)
            {
                int own = Number(d.CustomNormal, l), take = own;
                bool inA = Dot(normals, own, normals, na) >= SameNormal, inB = Dot(normals, own, normals, nb) >= SameNormal;
                if (inA && inB) take = Dot(normals, own, normals, ua) >= Dot(normals, own, normals, ub) ? ua : ub;
                else if (inA) take = ua;
                else if (inB) take = ub;
                else
                {
                    double best = NearNormal;
                    foreach (int m in lu) { int k = Number(d.CustomNormal, m); double c = Dot(normals, own, normals, k); if (c > best) { best = c; take = k; } }
                }
                d.CustomNormal[2 * l] = unchecked((short)take); d.CustomNormal[2 * l + 1] = (short)(take >> 16);
            }
        }

        void Merge(int e, int v, int u)
        {
            int n = Carried(e, v, u, out int v0, out int u0, out int v1, out int u1);
            int a = CornerAt(bm.EL[e], u), b = CornerAt(bm.LRadialNext[bm.EL[e]], u);
            bm.LoopsOfVert(v, lv);
            if (normals != null) MoveNormals(e, v, u);
            foreach (int l in lv)
            {
                int w = wedge[l], from = w == v0 ? a : w == v1 ? b : -1;
                if (from < 0) continue;                                       // left behind: this side keeps its own coordinate
                wedge[l] = wedge[from];
                foreach (var t in d.Uv) { t[2 * l] = t[2 * from]; t[2 * l + 1] = t[2 * from + 1]; }
                foreach (var c in d.CornerColor) Buffer.BlockCopy(c, 4 * from, c, 4 * l, 4);
            }
            slide[u0].Add(slide[v0]); if (n == 2) slide[u1].Add(slide[v1]);
            shape[u].Add(shape[v]);
            if (!BlenderDecimate.EdgeCollapse(bm, vertexOnly, e, v, gone, 0f)) throw new InvalidOperationException("TextureReduce: an edge that passed the topology test did not collapse");
            for (int i = 0; i < 2; i++) if (gone[i] != -1) Drop(gone[i]);
            if (bm.VE[u] == BMesh.None) return;
            int first = bm.VE[u], at = first;
            do Queue(at, Both); while ((at = bm.DiskEdgeNext(at, u)) != first);
        }
    }
}
