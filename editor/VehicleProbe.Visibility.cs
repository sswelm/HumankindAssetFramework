// VehicleProbe.Visibility.cs - the PART row's visibility verdict (field 6), as vehicle_rig.py's probe computes it
// (step 3b of replacing Blender, 2026-10-02). A part is EXTERNAL (1) when any sampled vertex can shoot a straight ray
// to infinity without meeting other geometry; INTERIOR (0) when every sample is blocked in every direction - cockpit
// gear, engine guts, provably never seen - which the Lab strips for the triangle budget. The script's rules, kept:
//   * ONE BVH over every part's polygons in world space, the mesh DATA vertices (`matrix_world @ v.co`) - for a
//     skinned part the importer's bind pose, not the posed vertices the PART box is read from;
//   * samples: every n-th vertex of the part, n = max(1, vertices / 30), in Blender's vertex order (BlenderIslands
//     for a loose part; the importer's order otherwise); the first sample that escapes decides;
//   * directions, in order: the vertex's NORMAL through matrix_world's 3x3 (normalized; skipped when shorter than
//     0.5), then 6 axes and 8 cube diagonals in Blender's Z-up frame;
//   * the ray starts eps along its direction - eps = max(1e-4, 1e-3 x the largest box size of any part) - so a point
//     clears its own surface; any hit at t >= 0 blocks it (BVHTree.ray_cast: the watertight ray-triangle test, a hit
//     on an edge or a vertex counts, no back-face culling).
// The vertex NORMAL is the one Blender holds for the vertex after import. A glTF mesh with a NORMAL attribute gets it as
// custom corner normals, and `vertex.normal` is then the angle-weighted mix of the vertex's corner normals - which for
// a glTF vertex, whose corners all carry the file's normal, IS the file's normal (measured on the Ehrhardt: 13 sliver
// quads differed with computed normals, none with the file's) - for a skinned vertex the file's normal skinned into the
// bind pose as the importer skins it (skin_into_bind_pose: the skinning matrix's 3x3, normalized). Without a NORMAL attribute Blender computes the vertex
// normal from the faces (angle-weighted face normals; a vertex without faces: its position's direction).
// Measured: 10,498 parts on 118 files agree with Blender's probe, 1,171 of them interior.
using System;
using System.Collections.Generic;
using System.Linq;

public static partial class VehicleProbe
{
    /// <summary>One part as Blender holds its mesh DATA: the vertices in Blender's order, in world space and Blender's
    /// frame, the direction each one's normal ray takes there, and its triangles (into those vertices).</summary>
    public sealed class PartMesh
    {
        public float[] World;        // 3 per vertex, world space, Blender's frame (what the rays sample)
        public float[] Normal;       // 3 per vertex: the normal ray's direction, normalized, Blender's frame
        public float[] PreviewNormal; // 3 per vertex: surface normals through the inverse transpose, Blender's frame
        public float[] Local;        // the mesh data as Blender holds it (float32, glTF frame; the bind pose for a skinned part) - the inside-out verdict reads it (step 3c)
        public int[] Tris;           // 3 corners per face, into the vertices
        public int Count;
        public float[] Uv;           // 2 per vertex: the UV set the material's base colour selects, as the file has it (glTF: origin top-left) - the Lab's preview
        public int[] TriMaterial;    // per face: the primitive's material index into its model's Materials, or -1
        public int Source;           // 0 the first model, 1 the second
        public bool Mirrored;        // the part's node mirrors (a negative determinant) and Tris is the STORED order: the rig flips such a part's faces at transform_apply, so whoever draws it must too (the Lab's preview)
    }   // Local: the mesh data as Blender holds it (float32, glTF frame; the bind pose for a skinned part) - the inside-out verdict reads it (step 3c)

    static readonly double[][] FixedDirections = MakeFixedDirections();
    /// <summary>The fixed directions as mathutils normalizes them (Vector((1, 1, 1)).normalized(): double length, 1.0f / float(sqrt)).</summary>
    static readonly float[][] FixedF32 = MakeFixedF32();
    static float[][] MakeFixedF32()
    {
        var raw = new[] { new float[] { 1, 0, 0 }, new float[] { -1, 0, 0 }, new float[] { 0, 1, 0 }, new float[] { 0, -1, 0 }, new float[] { 0, 0, 1 }, new float[] { 0, 0, -1 },
            new float[] { 1, 1, 1 }, new float[] { 1, 1, -1 }, new float[] { 1, -1, 1 }, new float[] { 1, -1, -1 }, new float[] { -1, 1, 1 }, new float[] { -1, 1, -1 }, new float[] { -1, -1, 1 }, new float[] { -1, -1, -1 } };
        foreach (var d in raw) NormalizeVn(ref d[0], ref d[1], ref d[2]);
        return raw;
    }
    static double[][] MakeFixedDirections()
    {
        var raw = new[] { new double[] { 1, 0, 0 }, new double[] { -1, 0, 0 }, new double[] { 0, 1, 0 }, new double[] { 0, -1, 0 }, new double[] { 0, 0, 1 }, new double[] { 0, 0, -1 },
            new double[] { 1, 1, 1 }, new double[] { 1, 1, -1 }, new double[] { 1, -1, 1 }, new double[] { 1, -1, -1 }, new double[] { -1, 1, 1 }, new double[] { -1, 1, -1 }, new double[] { -1, -1, 1 }, new double[] { -1, -1, -1 } };
        foreach (var d in raw) { double l = Math.Sqrt(d[0] * d[0] + d[1] * d[1] + d[2] * d[2]); d[0] /= l; d[1] /= l; d[2] /= l; }
        return raw;
    }

    /// <summary>A part under this many vertices keys its faces as packed longs (FaceSet); a larger one in the tuple set. Internal
    /// for the test that runs both on one mesh.</summary>
    internal static int PackedFaceLimit = 1 << 21;

    /// <summary>The data vertices of one part (the node's whole mesh, or one island of it) in Blender's order, its
    /// triangles, and its normal rays - from the object's local space through `mb` into Blender's frame.
    /// Vertices go directly into flat Blender-frame buffers, through the bind pose when a skinner is supplied.
    /// The matrix scratch belongs to this part, never the shared skinner (several part workers can use it).</summary>
    internal static PartMesh BuildPartMesh(HafModel m, int node, int onlyPrim, int[] onlyVerts, BlenderSkinner skinner, float[] mb, float[] bake)
    {
        var mesh = m.Meshes[m.Nodes[node].Mesh];
        int total = 0, totalFaces = 0;
        for (int pi = 0; pi < mesh.Primitives.Count; pi++)
        {
            if (onlyPrim >= 0 && pi != onlyPrim) continue;
            var p = mesh.Primitives[pi]; total += (onlyVerts ?? Used(p)).Length;
            int corners = p.Indices != null ? p.Indices.Length : p.VertexCount;
            totalFaces += p.Mode == 4 ? corners / 3 : p.Mode == 5 || p.Mode == 6 ? Math.Max(0, corners - 2) : 0;
        }
        // A loose part may retain only one face of a million-face primitive. Reserve from its selected vertices instead;
        // lists and the packed set grow with faces actually kept, including unusually dense/non-manifold parts.
        int faceCapacity = onlyVerts == null ? totalFaces : (int)Math.Min(totalFaces, 2L * total);
        var Pb = new float[total * 3]; var Nb = new float[total * 3];
        var skinScratch = skinner == null ? null : new float[16]; bool anyFileNormal = false;
        var tris = new List<int>(faceCapacity * 3); var uv = new List<float>(total * 2); var triMaterial = new List<int>(faceCapacity);
        // mesh.validate() drops a second face over the same three vertices, whichever way it winds: the FIRST stays
        var faces = total < PackedFaceLimit ? null : new HashSet<(int, int, int)>();
        var packed = faces == null ? new FaceSet(faceCapacity) : null;
        int offset = 0;
        for (int pi = 0; pi < mesh.Primitives.Count; pi++)
        {
            if (onlyPrim >= 0 && pi != onlyPrim) continue;
            var p = mesh.Primitives[pi];
            int[] verts = onlyVerts ?? Used(p);
            var rank = new int[p.VertexCount]; for (int i = 0; i < rank.Length; i++) rank[i] = -1;
            // the UV set the material's base colour selects (the preview maps its texture through it); glTF's origin is top-left
            var uvSet = p.Material >= 0 && p.Material < m.Materials.Count && m.Materials[p.Material].BaseColorTexCoord == 1 && p.Uv1 != null ? p.Uv1 : p.Uv0;
            for (int k = 0; k < verts.Length; k++)
            {
                rank[verts[k]] = offset + k;
                int at = (offset + k) * 3, src = verts[k] * 3;
                if (skinner != null) skinner.Vertex(p, verts[k], skinScratch, Pb, Nb, at);
                else
                {
                    Pb[at] = p.Positions[src]; Pb[at + 1] = -p.Positions[src + 2]; Pb[at + 2] = p.Positions[src + 1];
                    if (p.Normals == null) Nb[at] = Nb[at + 1] = Nb[at + 2] = float.NaN;
                    else { Nb[at] = p.Normals[src]; Nb[at + 1] = -p.Normals[src + 2]; Nb[at + 2] = p.Normals[src + 1]; }
                }
                // A missing (or NaN) custom normal marks all three components, as the former double-buffer path did.
                if (float.IsNaN(Nb[at])) Nb[at] = Nb[at + 1] = Nb[at + 2] = float.NaN;
                else anyFileNormal = true;
                if (uvSet != null) { uv.Add(uvSet[verts[k] * 2]); uv.Add(uvSet[verts[k] * 2 + 1]); } else { uv.Add(0f); uv.Add(0f); }
            }
            int count = p.Indices != null ? p.Indices.Length : p.VertexCount;
            int At(int i) => p.Indices != null ? p.Indices[i] : i;
            void Tri(int a, int b, int c)
            {
                if (a < 0 || b < 0 || c < 0 || a >= rank.Length || b >= rank.Length || c >= rank.Length) return;
                int ra = rank[a], rb = rank[b], rc = rank[c];
                if (ra < 0 || rb < 0 || rc < 0 || ra == rb || rb == rc || ra == rc) return;   // another island's, or degenerate (mesh.validate drops it)
                int lo = Math.Min(ra, Math.Min(rb, rc)), hi = Math.Max(ra, Math.Max(rb, rc)), mid = ra + rb + rc - lo - hi;
                // a duplicate (external review of PR #115: two twins wound against each other summed to no normal at all)
                if (packed != null ? !packed.Add(((long)lo << 42) | ((long)mid << 21) | (uint)hi) : !faces.Add((lo, mid, hi))) return;
                tris.Add(ra); tris.Add(rb); tris.Add(rc); triMaterial.Add(p.Material);
            }
            switch (p.Mode)   // the importer's points_edges_tris: strips and fans become triangles, lines and points no polygon
            {
                case 4: for (int t = 0; t + 2 < count; t += 3) Tri(At(t), At(t + 1), At(t + 2)); break;
                case 5: for (int t = 0; t + 2 < count; t++) { if ((t & 1) == 0) Tri(At(t), At(t + 1), At(t + 2)); else Tri(At(t), At(t + 2), At(t + 1)); } break;
                case 6: for (int t = 1; t + 1 < count; t++) Tri(At(0), At(t), At(t + 1)); break;
            }
            offset += verts.Length;
        }
        int n = offset;
        var pm = new PartMesh { Count = n, World = new float[n * 3], Normal = new float[n * 3], PreviewNormal = new float[n * 3], Local = new float[n * 3], Tris = tris.ToArray(), Uv = uv.ToArray(), TriMaterial = triMaterial.ToArray() };
        // A mirrored node of the first model, unskinned: Generate flips its faces when it applies the transform (BlenderVehicleRig, "a mirrored
        // object's faces flipped at transform_apply"), and Tris here stays as stored - the verdicts read it through the node's own matrix.
        // The second model's mirror is flipped into Tris below, with its bake; a skinned part's node transform is not applied at all.
        pm.Mirrored = bake == null && skinner == null && mb != null && Determinant4(mb) < 0f;
        if (!anyFileNormal) Nb = null;
        float[] blenderN;
        if (bake == null)
            // a mesh with file normals: Blender's vertex.normal is the file's normal through its two-short custom-normal encoding and the
            // corner-angle mix (VehicleProbe.CustomNormals.cs), not the file's normal itself; without file normals it is the computed one
            blenderN = BlenderVertexNormals(Pb, pm.Tris, Nb);
        else
        {
            // the second model's mesh after the merge baked its target matrix into it (VehicleProbe.Merge.cs): the custom normals were
            // SET against the imported geometry and are READ against the moved one - Mesh.transform leaves the shorts alone -, and a
            // mirroring matrix flips every face, each corner's shorts travelling with it
            bool[] sharp = null; short[] d0 = null, d1 = null;
            if (Nb != null) { sharp = SharpFaces(Pb, pm.Tris, Nb); (d0, d1) = EncodeCustomShorts(Pb, pm.Tris, Nb, sharp); }
            var moved = new float[n * 3];
            for (int i = 0; i < n; i++) TransformPoint(bake, Pb[i * 3], Pb[i * 3 + 1], Pb[i * 3 + 2], out moved[i * 3], out moved[i * 3 + 1], out moved[i * 3 + 2]);
            if (Determinant4(bake) < 0f) pm.Tris = FlipFaces(pm.Tris, d0, d1);
            Pb = moved;
            blenderN = Nb != null ? DecodeCustomShorts(Pb, pm.Tris, sharp, d0, d1) : BlenderVertexNormals(Pb, pm.Tris, null);
        }
        var inverse = InvertedSafe(mb);
        int workers = Math.Min(8, Environment.ProcessorCount);
        if (n >= 16384 && workers > 1)
            System.Threading.Tasks.Parallel.For(0, workers, new System.Threading.Tasks.ParallelOptions { MaxDegreeOfParallelism = workers }, block => VertexRange((int)((long)n * block / workers), (int)((long)n * (block + 1) / workers)));
        else VertexRange(0, n);
        void VertexRange(int first, int last)
        {
        // native/hafkernels.cpp: MatRow, NormalizeVn and the inverse-transpose preview normal, the same float32 steps (HafNativeKernels.cs)
        if (HafNativeKernels.Available) { HafNativeKernels.WorldTransform(Pb, blenderN, mb, inverse, first, last, pm.Local, pm.World, pm.Normal, pm.PreviewNormal); return; }
        for (int i = first; i < last; i++)
        {
            float bx = Pb[i * 3], by = Pb[i * 3 + 1], bz = Pb[i * 3 + 2];
            pm.Local[i * 3] = bx; pm.Local[i * 3 + 1] = bz; pm.Local[i * 3 + 2] = -by;   // glTF's frame: (x, z, -y) of Blender's - exact
            // the script: p = matrix_world @ co, d = (matrix_world.to_3x3() @ normal).normalized() - mathutils' float32 products summed
            // in double (MatRow), NOT the inverse transpose
            pm.World[i * 3] = MatRow(mb, 0, 4, bx, by, bz, 1f); pm.World[i * 3 + 1] = MatRow(mb, 1, 4, bx, by, bz, 1f); pm.World[i * 3 + 2] = MatRow(mb, 2, 4, bx, by, bz, 1f);
            float nbx = blenderN[i * 3], nby = blenderN[i * 3 + 1], nbz = blenderN[i * 3 + 2];
            float wx = MatRow(mb, 0, 3, nbx, nby, nbz, 0f), wy = MatRow(mb, 1, 3, nbx, nby, nbz, 0f), wz = MatRow(mb, 2, 3, nbx, nby, nbz, 0f);
            NormalizeVn(ref wx, ref wy, ref wz);
            pm.Normal[i * 3] = wx; pm.Normal[i * 3 + 1] = wy; pm.Normal[i * 3 + 2] = wz;
            // The script's normal RAY above deliberately uses the forward matrix. A rendered surface normal needs
            // its inverse transpose instead, or a non-uniformly scaled panel is lit as if its normal were a tangent.
            wx = (float)((double)inverse[0] * nbx + (double)inverse[4] * nby + (double)inverse[8] * nbz);
            wy = (float)((double)inverse[1] * nbx + (double)inverse[5] * nby + (double)inverse[9] * nbz);
            wz = (float)((double)inverse[2] * nbx + (double)inverse[6] * nby + (double)inverse[10] * nbz);
            NormalizeVn(ref wx, ref wy, ref wz);
            pm.PreviewNormal[i * 3] = wx; pm.PreviewNormal[i * 3 + 1] = wy; pm.PreviewNormal[i * 3 + 2] = wz;
        }
        }
        return pm;
    }


    /// <summary>A set of packed face keys (three 21-bit vertex ranks, sorted) with open addressing: Add is false for a key seen
    /// before. The table stays at most half full and grows when its initial estimate is exceeded; -1 marks an empty slot.</summary>
    sealed class FaceSet
    {
        long[] slots; int mask, count;
        public FaceSet(int faces) { int cap = 16; while (cap < 2L * faces) cap = checked(cap * 2); Allocate(cap); }
        void Allocate(int capacity) { slots = new long[capacity]; mask = capacity - 1; for (int i = 0; i < capacity; i++) slots[i] = -1; }
        int Slot(long key)
        {
            ulong h = (ulong)key * 0x9E3779B97F4A7C15UL; int i = (int)(h >> 40) & mask;
            while (slots[i] != -1 && slots[i] != key) i = (i + 1) & mask;
            return i;
        }
        public bool Add(long key)
        {
            int i = Slot(key);
            if (slots[i] == key) return false;
            if (count == slots.Length / 2)
            {
                var previous = slots; Allocate(checked(previous.Length * 2));
                foreach (long old in previous) if (old != -1) slots[Slot(old)] = old;
                i = Slot(key);
            }
            slots[i] = key; count++; return true;
        }
    }

    // ---------------------------------------------------------------- one BVH over every part's triangles

    /// <summary>A bounding-volume tree over triangles, for one question: does a ray meet any of them?</summary>
    internal sealed class TriangleBvh
    {
        readonly float[] v;    // world vertices, 3 per vertex
        readonly int[] t;      // triangles, 3 vertex indices each, in leaf order
        readonly float[] bmin, bmax; readonly int[] left, start, count;   // per node: bounds; an inner node's left child (right = left + 1); a leaf's triangles

        public TriangleBvh(float[] vertices, int[] triangles)
        {
            v = vertices;
            int nt = triangles.Length / 3;
            if (HafNativeKernels.Available)
            {
                // native/hafkernels.cpp: the same centroids, slots, median splits and leaf bounds (HafNativeKernels.cs)
                int capacity = Math.Max(1, 2 * nt - 1);
                bmin = new float[capacity * 3]; bmax = new float[capacity * 3]; left = new int[capacity]; start = new int[capacity]; count = new int[capacity];
                t = new int[triangles.Length];
                HafNativeKernels.BvhBuild(v, triangles, Math.Min(8, Environment.ProcessorCount), bmin, bmax, left, start, count, t);
                return;
            }
            var cx = new float[nt]; var cy = new float[nt]; var cz = new float[nt];
            int workers = Math.Min(8, Environment.ProcessorCount);
            PerTriangle(nt, workers, (first, last) =>
            {
                for (int i = first; i < last; i++)
                {
                    int a = triangles[i * 3] * 3, b = triangles[i * 3 + 1] * 3, c = triangles[i * 3 + 2] * 3;
                    cx[i] = (v[a] + v[b] + v[c]) / 3f; cy[i] = (v[a + 1] + v[b + 1] + v[c + 1]) / 3f; cz[i] = (v[a + 2] + v[b + 2] + v[c + 2]) / 3f;
                }
            });
            var order = new int[nt]; for (int i = 0; i < nt; i++) order[i] = i;
            // the slots: node 0 is the root; a subtree over n triangles owns exactly 2n - 2 slots for its descendants (a tree with
            // L leaves has 2L - 1 nodes, and a split's children hold two triangles or more, so L <= n), handed down as the two
            // children, then the left child's 2 n_l - 2, then the right child's - the numbering depends on the data alone
            int cap = Math.Max(1, 2 * nt - 1);
            bmin = new float[cap * 3]; bmax = new float[cap * 3]; left = new int[cap]; start = new int[cap]; count = new int[cap];
            var centroid = new[] { cx, cy, cz };
            // one node over order[lo..hi): its bounds; a leaf (four triangles or fewer, or no centroid extent), or the median split
            // with its children allocated at next and next + 1
            bool Node(int node, int lo, int hi, int next, out int mid)
            {
                mid = -1;
                float x0 = float.PositiveInfinity, y0 = x0, z0 = x0, x1 = float.NegativeInfinity, y1 = x1, z1 = x1;
                float c0x = x0, c0y = x0, c0z = x0, c1x = x1, c1y = x1, c1z = x1;
                for (int i = lo; i < hi; i++)
                {
                    int tri = order[i];
                    for (int k = 0; k < 3; k++)
                    {
                        int vi = triangles[tri * 3 + k] * 3;
                        if (v[vi] < x0) x0 = v[vi]; if (v[vi] > x1) x1 = v[vi];
                        if (v[vi + 1] < y0) y0 = v[vi + 1]; if (v[vi + 1] > y1) y1 = v[vi + 1];
                        if (v[vi + 2] < z0) z0 = v[vi + 2]; if (v[vi + 2] > z1) z1 = v[vi + 2];
                    }
                    if (cx[tri] < c0x) c0x = cx[tri]; if (cx[tri] > c1x) c1x = cx[tri];
                    if (cy[tri] < c0y) c0y = cy[tri]; if (cy[tri] > c1y) c1y = cy[tri];
                    if (cz[tri] < c0z) c0z = cz[tri]; if (cz[tri] > c1z) c1z = cz[tri];
                }
                // BLI_bvhtree_new clamps even epsilon=0 to FLT_EPSILON; insertion inflates every leaf by it.
                const float padding = 1.1920929e-7f;
                bmin[node * 3] = (float)(x0 - padding); bmin[node * 3 + 1] = (float)(y0 - padding); bmin[node * 3 + 2] = (float)(z0 - padding);
                bmax[node * 3] = (float)(x1 + padding); bmax[node * 3 + 1] = (float)(y1 + padding); bmax[node * 3 + 2] = (float)(z1 + padding);
                int n = hi - lo;
                float ex = c1x - c0x, ey = c1y - c0y, ez = c1z - c0z;
                int axis = ex >= ey && ex >= ez ? 0 : ey >= ez ? 1 : 2;
                float extent = axis == 0 ? ex : axis == 1 ? ey : ez;
                if (n <= 4 || !(extent > 0)) { start[node] = lo; count[node] = n; return false; }
                mid = lo + n / 2;
                Select(order, centroid[axis], lo, hi - 1, mid);   // median split on the widest axis of the centroids
                left[node] = next; count[node] = 0;
                return true;
            }
            // the subtree at node over order[lo..hi), its descendants in the slots from `next`: the children at next and next + 1,
            // the left child's descendants from next + 2, the right child's from next + 2 n_l. The two children of a large node
            // build on two cores (the shape is the data's: a node's bounds and split depend on its triangles alone, and AnyHit
            // asks for ANY hit, so the order of the work changes nothing); the median split halves the range, so the depth is log2 n
            int grain = Math.Max(4096, nt / (8 * workers));
            void Build(int node, int lo, int hi, int next)
            {
                if (!Node(node, lo, hi, next, out int mid)) return;
                int l = left[node], nextLeft = next + 2, nextRight = next + 2 * (mid - lo);
                if (hi - lo >= grain && workers > 1)
                    System.Threading.Tasks.Parallel.Invoke(() => Build(l, lo, mid, nextLeft), () => Build(l + 1, mid, hi, nextRight));
                else { Build(l, lo, mid, nextLeft); Build(l + 1, mid, hi, nextRight); }
            }
            Build(0, 0, nt, 1);
            t = new int[triangles.Length];
            PerTriangle(nt, workers, (first, last) => { for (int i = first; i < last; i++) { t[i * 3] = triangles[order[i] * 3]; t[i * 3 + 1] = triangles[order[i] * 3 + 1]; t[i * 3 + 2] = triangles[order[i] * 3 + 2]; } });
        }

        static void PerTriangle(int nt, int workers, Action<int, int> range)
        {
            if (nt >= 16384 && workers > 1) System.Threading.Tasks.Parallel.For(0, workers, new System.Threading.Tasks.ParallelOptions { MaxDegreeOfParallelism = workers }, block => range((int)((long)nt * block / workers), (int)((long)nt * (block + 1) / workers)));
            else range(0, nt);
        }

        static void Select(int[] order, float[] key, int lo, int hi, int k)   // quickselect: order[k] takes the k-th smallest key, the rest partition around it
        {
            while (lo < hi)
            {
                float pivot = key[order[(lo + hi) >> 1]];
                int i = lo, j = hi;
                while (i <= j)
                {
                    while (key[order[i]] < pivot) i++;
                    while (key[order[j]] > pivot) j--;
                    if (i <= j) { int tmp = order[i]; order[i] = order[j]; order[j] = tmp; i++; j--; }
                }
                if (k <= j) hi = j; else if (k >= i) lo = i; else return;
            }
        }

        /// <summary>Does the ray from (ox, oy, oz) along (dx, dy, dz) meet any triangle, as BLI_bvhtree_ray_cast decides it? Its
        /// arithmetic is Blender's, float32 step for step: normalize_v3 on the direction (float32 dot, sqrtf, times 1.0f / length),
        /// the watertight precalc (the dominant axis - ties go to x, then y - kx/ky swapped under a negative direction, the shear
        /// constants from 1.0f / dir[kz]), per leaf the box test fast_ray_nearest_hit (bounds minus origin times 1 / dir, NaN
        /// never culls) and isect_ray_tri_watertight_v3 (Woop, Benthin, Wald 2013: an edge or vertex hit counts, from either
        /// side; a parallel triangle - determinant zero - does not). This tree's own double slab test, lenient by 1e-6, only
        /// finds the candidates; Blender's tests decide each one. A grazing ray along a face edge is decided by the last
        /// float32 bit, so nothing here may be computed in double (the re-fused Dragon, 2026-10-02).</summary>
        public bool AnyHit(float ox, float oy, float oz, float dx, float dy, float dz)
        {
            float dd = (float)((float)((float)(dx * dx) + (float)(dy * dy)) + (float)(dz * dz));
            if (dd > 1.0e-35f) { dd = (float)Math.Sqrt(dd); float s = (float)(1.0f / dd); dx = (float)(dx * s); dy = (float)(dy * s); dz = (float)(dz * s); }
            else { dx = 0f; dy = 0f; dz = 0f; }
            float[] dir = { dx, dy, dz };
            float xn = Math.Abs(dx), yn = Math.Abs(dy), zn = Math.Abs(dz);
            int kz = (xn >= yn && xn >= zn) ? 0 : (yn >= xn && yn >= zn) ? 1 : 2;
            int kx = kz != 2 ? kz + 1 : 0; int ky = kx != 2 ? kx + 1 : 0;
            if (dir[kz] < 0f) { int tmp = kx; kx = ky; ky = tmp; }
            float inv = (float)(1.0f / dir[kz]);
            float sx = (float)(dir[kx] * inv), sy = (float)(dir[ky] * inv), sz = inv;
            var idot = new float[3]; var near = new int[3];
            // bvhtree_ray_cast_data_precalc: a direction component below FLT_EPSILON makes the reciprocal FLT_MAX, not infinity - so
            // an origin exactly on a box's far plane gives t = 0 there and the box is culled (the Dragon's decal corners under deck
            // vertices). The leaf bounds are inflated by FLT_EPSILON, which can round away at larger coordinates.
            for (int i = 0; i < 3; i++) { idot[i] = Math.Abs(dir[i]) < 1.1920929e-7f ? float.MaxValue : (float)(1.0f / dir[i]); near[i] = idot[i] < 0f ? 1 : 0; }
            float[] o = { ox, oy, oz };
            double ix = dx != 0 ? 1.0 / dx : double.PositiveInfinity, iy = dy != 0 ? 1.0 / dy : double.PositiveInfinity, iz = dz != 0 ? 1.0 / dz : double.PositiveInfinity;
            var stack = new int[128]; int sp = 0; stack[sp++] = 0;
            var A = new float[3]; var B = new float[3]; var C = new float[3]; var t1s = new float[3]; var t2s = new float[3];
            while (sp > 0)
            {
                int node = stack[--sp];
                double t0 = 0, t1 = double.PositiveInfinity;
                double a = (bmin[node * 3] - ox) * ix, b = (bmax[node * 3] - ox) * ix;
                if (dx == 0) { if (ox < bmin[node * 3] || ox > bmax[node * 3]) continue; } else { if (a > b) { double tmp = a; a = b; b = tmp; } if (a > t0) t0 = a; if (b < t1) t1 = b; }
                a = (bmin[node * 3 + 1] - oy) * iy; b = (bmax[node * 3 + 1] - oy) * iy;
                if (dy == 0) { if (oy < bmin[node * 3 + 1] || oy > bmax[node * 3 + 1]) continue; } else { if (a > b) { double tmp = a; a = b; b = tmp; } if (a > t0) t0 = a; if (b < t1) t1 = b; }
                a = (bmin[node * 3 + 2] - oz) * iz; b = (bmax[node * 3 + 2] - oz) * iz;
                if (dz == 0) { if (oz < bmin[node * 3 + 2] || oz > bmax[node * 3 + 2]) continue; } else { if (a > b) { double tmp = a; a = b; b = tmp; } if (a > t0) t0 = a; if (b < t1) t1 = b; }
                if (t0 > t1 * (1 + 1e-6) + 1e-6) continue;
                if (count[node] == 0) { stack[sp++] = left[node]; stack[sp++] = left[node] + 1; continue; }
                for (int i = start[node]; i < start[node] + count[node]; i++)
                {
                    int ia = t[i * 3] * 3, ib = t[i * 3 + 1] * 3, ic = t[i * 3 + 2] * 3;
                    // The leaf's box through fast_ray_nearest_hit: BLI_bvhtree_insert inflates it even for epsilon=0.
                    bool culled = false;
                    for (int ax = 0; ax < 3; ax++)
                    {
                        float mn = Math.Min(v[ia + ax], Math.Min(v[ib + ax], v[ic + ax])), mx = Math.Max(v[ia + ax], Math.Max(v[ib + ax], v[ic + ax]));
                        mn = (float)(mn - 1.1920929e-7f); mx = (float)(mx + 1.1920929e-7f);
                        float bvNear = near[ax] == 0 ? mn : mx, bvFar = near[ax] == 0 ? mx : mn;
                        t1s[ax] = (float)((float)(bvNear - o[ax]) * idot[ax]); t2s[ax] = (float)((float)(bvFar - o[ax]) * idot[ax]);
                    }
                    if ((t1s[0] > t2s[1] || t2s[0] < t1s[1] || t1s[0] > t2s[2] || t2s[0] < t1s[2] || t1s[1] > t2s[2] || t2s[1] < t1s[2]) || (t2s[0] < 0f || t2s[1] < 0f || t2s[2] < 0f)) culled = true;
                    if (culled) continue;
                    if (Math.Max(t1s[0], Math.Max(t1s[1], t1s[2])) >= float.MaxValue) continue;
                    // isect_ray_tri_watertight_v3
                    A[0] = (float)(v[ia] - ox); A[1] = (float)(v[ia + 1] - oy); A[2] = (float)(v[ia + 2] - oz);
                    B[0] = (float)(v[ib] - ox); B[1] = (float)(v[ib + 1] - oy); B[2] = (float)(v[ib + 2] - oz);
                    C[0] = (float)(v[ic] - ox); C[1] = (float)(v[ic + 1] - oy); C[2] = (float)(v[ic + 2] - oz);
                    float Ax = (float)(A[kx] - (float)(sx * A[kz])), Ay = (float)(A[ky] - (float)(sy * A[kz]));
                    float Bx = (float)(B[kx] - (float)(sx * B[kz])), By = (float)(B[ky] - (float)(sy * B[kz]));
                    float Cx = (float)(C[kx] - (float)(sx * C[kz])), Cy = (float)(C[ky] - (float)(sy * C[kz]));
                    float U = (float)((float)(Cx * By) - (float)(Cy * Bx)), V = (float)((float)(Ax * Cy) - (float)(Ay * Cx)), W = (float)((float)(Bx * Ay) - (float)(By * Ax));
                    if ((U < 0f || V < 0f || W < 0f) && (U > 0f || V > 0f || W > 0f)) continue;
                    float det = (float)((float)(U + V) + W);
                    if (det == 0f || float.IsNaN(det) || float.IsInfinity(det)) continue;
                    float T = (float)((float)((float)((float)(U * A[kz]) + (float)(V * B[kz])) + (float)(W * C[kz])) * sz);
                    bool detNeg = det < 0f || (det == 0f && 1f / det < 0f);
                    float signT = detNeg ? -T : T;
                    if (signT < 0f) continue;
                    float dist = (float)(T * (float)(1.0f / det));
                    if (dist >= 0f && dist < float.MaxValue) return true;
                }
            }
            return false;
        }
    }

    /// <summary>Every part's verdict, in place: 1 when any sampled vertex has a ray that escapes everything, else 0.</summary>
    static void Visibility(IList<Part> parts, IList<PartMesh> meshes)
    {
        int totalVerts = meshes.Sum(pm => pm.Count), totalTris = meshes.Sum(pm => pm.Tris.Length);
        var v = new float[totalVerts * 3]; var t = new int[totalTris];
        int vo = 0, to = 0;
        foreach (var pm in meshes)
        {
            Array.Copy(pm.World, 0, v, vo * 3, pm.Count * 3);
            for (int i = 0; i < pm.Tris.Length; i++) t[to + i] = pm.Tris[i] + vo;
            vo += pm.Count; to += pm.Tris.Length;
        }
        var swv = System.Diagnostics.Stopwatch.StartNew();
        var bvh = new TriangleBvh(v, t);
        Time(swv, $"  bvh build ({totalTris / 3} tris)");
        double largest = 0; foreach (var p in parts) largest = Math.Max(largest, Math.Max(p.Size[0], Math.Max(p.Size[1], p.Size[2])));
        double eps = Math.Max(1e-4, largest * 1e-3);
        for (int pi = 0; pi < parts.Count; pi++)
        {
            var pm = meshes[pi];
            int step = Math.Max(1, pm.Count / 30);
            bool seen = false;
            for (int i = 0; i < pm.Count && !seen; i += step)
            {
                double px = pm.World[i * 3], py = pm.World[i * 3 + 1], pz = pm.World[i * 3 + 2];
                for (int k = -1; k < FixedF32.Length && !seen; k++)
                {
                    float dx, dy, dz;
                    if (k < 0) { dx = pm.Normal[i * 3]; dy = pm.Normal[i * 3 + 1]; dz = pm.Normal[i * 3 + 2]; if (Math.Sqrt(DotVn(dx, dy, dz, dx, dy, dz)) < 0.5) continue; }
                    else { dx = FixedF32[k][0]; dy = FixedF32[k][1]; dz = FixedF32[k][2]; }
                    // the script: _bvh.ray_cast(_p + _d * _eps, _d) - the offset in float32 (eps goes through a float), the cast in Blender's
                    float e = (float)eps;
                    float ox = (float)((float)px + (float)(dx * e)), oy = (float)((float)py + (float)(dy * e)), oz = (float)((float)pz + (float)(dz * e));
                    if (!bvh.AnyHit(ox, oy, oz, dx, dy, dz)) seen = true;
                }
            }
            parts[pi].Vis = seen ? 1 : 0;
        }
        Time(swv, "  rays");
    }
}
