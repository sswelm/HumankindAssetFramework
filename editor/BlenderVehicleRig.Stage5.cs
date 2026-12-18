// vehicle_rig.py's finishing and GLB export, stage 5. BMesh ordering follows Blender 5.1.2:
// bmo_dupe.cc, bmesh_core.cc (loop_reverse), bmesh_mesh_normals.cc. The existing GLB exporter
// supplies structure, materials, sampling and serialization with vehicle-specific preparation.
using System;
using System.Collections.Generic;
using System.Linq;
using Newtonsoft.Json.Linq;

public static partial class BlenderVehicleRig
{
    static bool OarMesh(BlenderRigAnim.SceneObject o) => o.Mesh.Groups.Any(g => g.StartsWith("Oar_", StringComparison.Ordinal));
    static bool CanvasMesh(BlenderRigAnim.SceneObject o) => o.Mesh.Groups.Any(g => g == "Sail" || g == "Flag" || g == "Banner");
    // The script's _role_doubled: does a joined mesh get the every-face doubling of its ROLE? The canvas of a role whose doubling
    // is on (Sail - `sail` -, Flag and Banner always) or a rudder (`rudder`); never the rigging on the Sail bone. Both true is the
    // rule every recipe before 2026-12-18 ran (the tags saildouble=off / rudderdouble=off switch one off).
    static bool RoleDoubled(BlenderRigAnim.SceneObject o, bool sail, bool rudder)
        => (((sail || o.Name == "Mesh_Flag" || o.Name == "Mesh_Banner") && o.Mesh.Groups.Any(g => g == "Sail"))   // the Flag and Banner bones' meshes have no box, whatever groups a part listed twice brought
            || o.Mesh.Groups.Any(g => g == "Flag" || g == "Banner") || (rudder && o.Name.StartsWith("Mesh___rud__", StringComparison.Ordinal)))
           && !o.Name.StartsWith("Mesh___rigsail__", StringComparison.Ordinal);

    // BM_mesh_normals_update: disk edges then radial loops, angle-weighted face normals; loose/zero
    // normals fall back to the vertex coordinate. This differs from Mesh's vertex-normal accumulation.
    /// <summary>BM_face_normal_update on every face of any size (BM_face_calc_normal): a triangle normal_tri_v3, a quad normal_quad_v3
    /// (the cross of its diagonals), a larger face Newell's sum from its last corner (bm_face_calc_poly_normal); normalize_v3.</summary>
    static void FaceNormalsAny(BMesh bm, Action checkpoint = null)
    {
        var P = bm.VCo;
        for (int f = 0; f < bm.FaceCount; f++)
        {
            if ((f & 127) == 0) checkpoint?.Invoke();
            if (!bm.FAlive[f]) continue;
            int n = bm.FLen[f], l0 = bm.FLFirst[f]; var no = new float[3];
            if (n == 3)
            {
                int l1 = bm.LNext[l0], l2 = bm.LNext[l1];
                BlenderDecimate.NormalTri(P, bm.LV[l0], bm.LV[l1], bm.LV[l2], out no[0], out no[1], out no[2]);
            }
            else if (n == 4)
            {
                int l1 = bm.LNext[l0], l2 = bm.LNext[l1], l3 = bm.LNext[l2]; int v1 = 3 * bm.LV[l0], v2 = 3 * bm.LV[l1], v3 = 3 * bm.LV[l2], v4 = 3 * bm.LV[l3];
                float ax = (float)(P[v1] - P[v3]), ay = (float)(P[v1 + 1] - P[v3 + 1]), az = (float)(P[v1 + 2] - P[v3 + 2]);
                float bx = (float)(P[v2] - P[v4]), by = (float)(P[v2 + 1] - P[v4 + 1]), bz = (float)(P[v2 + 2] - P[v4 + 2]);
                no[0] = (float)((float)(ay * bz) - (float)(az * by)); no[1] = (float)((float)(az * bx) - (float)(ax * bz)); no[2] = (float)((float)(ax * by) - (float)(ay * bx));
                NormalizeF(no);
            }
            else
            {
                int prev = 3 * bm.LV[bm.LPrev[l0]], l = l0;
                do
                {
                    int cur = 3 * bm.LV[l];
                    no[0] = (float)(no[0] + (float)((float)(P[prev + 1] - P[cur + 1]) * (float)(P[prev + 2] + P[cur + 2])));
                    no[1] = (float)(no[1] + (float)((float)(P[prev + 2] - P[cur + 2]) * (float)(P[prev] + P[cur])));
                    no[2] = (float)(no[2] + (float)((float)(P[prev] - P[cur]) * (float)(P[prev + 1] + P[cur + 1])));
                    prev = cur; l = bm.LNext[l];
                } while (l != l0);
                NormalizeF(no);
            }
            bm.FNo[3 * f] = no[0]; bm.FNo[3 * f + 1] = no[1]; bm.FNo[3 * f + 2] = no[2];
        }
    }

    static void BmNormals(BMesh bm, Action checkpoint = null)
    {
        FaceNormalsAny(bm, checkpoint);
        for (int v = 0; v < bm.VertCount; v++)
        {
            if ((v & 127) == 0) checkpoint?.Invoke();
            if (!bm.VAlive[v]) continue;
            var no = new float[3]; int first = bm.VE[v];
            if (first >= 0)
            {
                int e = first;
                do
                {
                    int l0 = bm.EL[e];
                    if (l0 >= 0)
                    {
                        var d2 = BmUnit(Sub(BmCo(bm, bm.EV1[e]), BmCo(bm, bm.EV2[e])));
                        int l = l0;
                        do
                        {
                            if (bm.LV[l] == v)
                            {
                                int prev = bm.LPrev[l], ep = bm.LE[prev];
                                var d1 = BmUnit(Sub(BmCo(bm, bm.EV1[ep]), BmCo(bm, bm.EV2[ep])));
                                float dot = (float)((float)((float)(d1[0] * d2[0]) + (float)(d1[1] * d2[1])) + (float)(d1[2] * d2[2]));
                                if ((bm.EV1[ep] == bm.LV[prev]) ^ (bm.EV1[e] == bm.LV[l])) dot = -dot;
                                float fac = VehicleProbe.SafeAcosApprox(-dot);
                                for (int k = 0; k < 3; k++) no[k] = (float)(no[k] + (float)(bm.FNo[3 * bm.LF[l] + k] * fac));
                            }
                            l = bm.LRadialNext[l];
                        } while (l != l0);
                    }
                    e = bm.EDiskNext[2 * e + (bm.EV1[e] == v ? 0 : 1)];
                } while (e != first);
            }
            no = BmUnit(no); if (no.All(x => x == 0f)) no = BmUnit(BmCo(bm, v));
            Array.Copy(no, 0, bm.VNo, 3 * v, 3);
        }
    }
    static float[] BmCo(BMesh bm, int v) => new[] { bm.VCo[3 * v], bm.VCo[3 * v + 1], bm.VCo[3 * v + 2] };
    static float[] BmUnit(float[] v)
    {
        float d = (float)((float)((float)(v[0] * v[0]) + (float)(v[1] * v[1])) + (float)(v[2] * v[2]));
        return d > 1e-35f ? Scale(v, (float)(1f / (float)Math.Sqrt(d))) : new float[3];
    }

    static void ReverseBmFace(BMesh bm, int f)
    {
        int first = bm.FLFirst[f], prevEdge = bm.LE[bm.LPrev[first]], pn = bm.LRadialNext[bm.LPrev[first]], pp = bm.LRadialPrev[bm.LPrev[first]];
        bool boundary = pn == bm.LRadialNext[pn]; int l = first;
        do
        {
            int e = bm.LE[l], rn = bm.LRadialNext[l], rp = bm.LRadialPrev[l]; bool nextBoundary = rn == bm.LRadialNext[rn];
            if (boundary) { bm.LRadialNext[l] = l; bm.LRadialPrev[l] = l; }
            else { bm.LRadialNext[l] = pn; bm.LRadialPrev[l] = pp; bm.LRadialPrev[pn] = l; bm.LRadialNext[pp] = l; }
            if (bm.EL[e] == l) bm.EL[e] = bm.LNext[l];
            bm.LE[l] = prevEdge; (bm.LNext[l], bm.LPrev[l]) = (bm.LPrev[l], bm.LNext[l]);
            prevEdge = e; pn = rn; pp = rp; boundary = nextBoundary;
            l = bm.LPrev[l];
        } while (l != first);
        for (int k = 0; k < 3; k++) bm.FNo[3 * f + k] = -bm.FNo[3 * f + k];
    }

    // A BMesh round trip keeps deform weights and raw custom-normal shorts as custom data. The stage-2
    // converter predates skinning; restore those layers here, including duplicates in discovery order.
    static BlenderRigAnim.MeshData FinishBm(BMesh bm, BlenderWeld.Layers layers, BlenderRigAnim.MeshData old, List<int> vertexSource)
    {
        var d = old.PolyStart != null ? ToMeshDataPolygons(bm, layers, old) : ToMeshData(bm, layers, old); d.Groups = new List<string>(old.Groups); d.ArmatureModifier = old.ArmatureModifier;
        if (old.DefNr != null)
        {
            d.DefNr = vertexSource.Select(v => new List<int>(old.DefNr[v])).ToArray();
            d.DefWeight = vertexSource.Select(v => new List<float>(old.DefWeight[v])).ToArray();
        }
        return d;
    }

    static BlenderRigAnim.MeshData FinishMesh(BlenderRigAnim.MeshData d, bool insideOut, bool flip, double? inset, out int reversed, out int kept, IList<int> twoSided = null, Action checkpoint = null)
    {
        checkpoint?.Invoke();
        reversed = kept = 0;
        var layers = new BlenderWeld.Layers(); var bm = FromMeshData(d, layers, true, false, checkpoint);
        var vs = Enumerable.Range(0, d.Vertices).ToList(); // Python bmesh.from_mesh keeps raw custom-normal shorts.
        if (inset.HasValue) BmNormals(bm, checkpoint);
        if (insideOut)
        {
            var ys = Enumerable.Range(0, d.Vertices).Select(v => d.Positions[3 * v + 1]).ToArray();
            double cy = .5 * ((double)ys.Min() + ys.Max()); int step = Math.Max(1, d.Vertices / 5000);
            var zs = Enumerable.Range(0, d.Vertices).Where(v => v % step == 0).Select(v => d.Positions[3 * v + 2]).OrderBy(z => z).ToArray(); double cz = zs[zs.Length / 4];
            var seen = new HashSet<int>();
            for (int f = 0; f < bm.FaceCount; f++)
            {
                if ((f & 127) == 0) checkpoint?.Invoke();
                if (!seen.Add(f)) continue;
                var stack = new Stack<int>(); stack.Push(f); var island = new List<int>(); double sum = 0; int n = 0;
                while (stack.Count > 0)
                {
                    if ((island.Count & 127) == 0) checkpoint?.Invoke();
                    int face = stack.Pop(); island.Add(face); int first = bm.FLFirst[face], l = first; var center = new float[3];
                    do { for (int k = 0; k < 3; k++) center[k] = (float)(center[k] + bm.VCo[3 * bm.LV[l] + k]); l = bm.LNext[l]; } while (l != first);
                    center = Scale(center, (float)(1.0f / (float)bm.FLen[face])); /* calc_center_median: the corners' sum times 1.0f / len */ var rad = new[] { 0f, (float)(center[1] - cy), (float)(center[2] - cz) };
                    if (VecLength(rad) > 1e-6) { var rn = Normalized(rad); sum += Dot(new[] { bm.FNo[3 * face], bm.FNo[3 * face + 1], bm.FNo[3 * face + 2] }, rn); n++; }
                    do
                    {
                        int r0 = bm.EL[bm.LE[l]], r = r0;
                        do { int other = bm.LF[r]; if (seen.Add(other)) stack.Push(other); r = bm.LRadialNext[r]; } while (r != r0);
                        l = bm.LNext[l];
                    } while (l != first);
                }
                if (n > 0 && sum / n < -.25)
                {
                    for (int i = 0; i < island.Count; i++) { if ((i & 127) == 0) checkpoint?.Invoke(); ReverseBmFace(bm, island[i]); }
                    reversed++;
                }
                else kept++;
            }
        }
        if (flip) { for (int f = 0; f < bm.FaceCount; f++) { if ((f & 127) == 0) checkpoint?.Invoke(); ReverseBmFace(bm, f); } }
        // bmesh.ops.duplicate on faces: every face of the mesh (the whole-part doubling, its copies then inset along the
        // vertex normals) or the Two-sided pass's chosen faces (twoSided: the copies stay on the originals' positions)
        if (inset.HasValue || twoSided != null)
        {
            for (int i = 0; i < layers.PointColor.Count; i++) { var a = layers.PointColor[i]; Array.Resize(ref a, 8 * d.Vertices); layers.PointColor[i] = a; }
            int nf = bm.FaceCount; var vm = new Dictionary<int, int>(); var em = new Dictionary<int, int>(); var copies = new List<int>();
            int CopyV(int v)
            {
                if (vm.TryGetValue(v, out int dst)) return dst;
                dst = bm.VertCreate(bm.VCo[3 * v], bm.VCo[3 * v + 1], bm.VCo[3 * v + 2]); vm[v] = dst; vs.Add(v);
                for (int i = 0; i < layers.PointColor.Count; i++) { var a = layers.PointColor[i]; Array.Copy(a, 4 * v, a, 4 * dst, 4); }
                return dst;
            }
            int copied = 0;
            foreach (int f in twoSided ?? (IList<int>)Enumerable.Range(0, nf).ToList())
            {
                if ((copied++ & 127) == 0) checkpoint?.Invoke();
                int l0 = bm.FLFirst[f], l = l0; var loops = new List<int>();
                do { loops.Add(l); CopyV(bm.LV[l]); l = bm.LNext[l]; } while (l != l0);
                foreach (int src in loops)
                {
                    int e = bm.LE[src]; if (!em.ContainsKey(e)) em[e] = bm.EdgeCreate(vm[bm.EV1[e]], vm[bm.EV2[e]], e);
                }
                var newLoops = new int[loops.Count]; int copy = bm.FaceCreate(loops.Select(x => vm[bm.LV[x]]).ToArray(), loops.Select(x => em[bm.LE[x]]).ToArray(), loops.Count, f, newLoops); copies.Add(copy);
                for (int k = 0; k < loops.Count; k++) { layers.CopyLoop(loops[k], newLoops[k]); }   // a face of any size: a tread's polygons keep every corner
            }
            if (inset.HasValue)
            {
                BmNormals(bm, checkpoint); // duplicate's NORMALS_CALC finish precedes the displacement
                float offset = (float)inset.Value;
                int moved = 0;
                foreach (int v in vm.Values)
                {
                    if ((moved++ & 127) == 0) checkpoint?.Invoke();
                    for (int k = 0; k < 3; k++) bm.VCo[3 * v + k] = (float)(bm.VCo[3 * v + k] - (float)(bm.VNo[3 * v + k] * offset));
                }
            }
            for (int i = 0; i < copies.Count; i++) { if ((i & 127) == 0) checkpoint?.Invoke(); ReverseBmFace(bm, copies[i]); }
        }
        checkpoint?.Invoke();
        var result = FinishBm(bm, layers, d, vs);
        checkpoint?.Invoke();
        return result;
    }

    /// <summary>_turret_floor_ears(px, py): triangulate a simple counter-clockwise outline, or return null.
    /// An ear turns left and contains no other point in or on its triangle. Doubles, in the script's order.</summary>
    internal static List<(int a, int b, int c)> TurretFloorEars(IList<double> px, IList<double> py, Action checkpoint = null)
    {
        if (px.Count < 3 || TurretFloorEdgesMeet(px, py, checkpoint)) return null;
        var V = Enumerable.Range(0, px.Count).ToList(); var tris = new List<(int, int, int)>(); double cr;
        while (V.Count > 3)
        {
            int m = V.Count, cut = -1, flat = -1;
            for (int i = 0; i < m; i++)
            {
                int a = V[(i + m - 1) % m], b = V[i], c = V[(i + 1) % m];
                cr = (px[b] - px[a]) * (py[c] - py[a]) - (px[c] - px[a]) * (py[b] - py[a]);
                if (cr == 0.0) { if (flat < 0) flat = i; continue; }
                if (cr < 0.0) continue;
                bool ok = true;
                for (int j = 0; j < m; j++)
                {
                    int p = V[j];
                    if (p == a || p == b || p == c) continue;
                    if ((px[b] - px[a]) * (py[p] - py[a]) - (px[p] - px[a]) * (py[b] - py[a]) >= 0.0 &&
                        (px[c] - px[b]) * (py[p] - py[b]) - (px[p] - px[b]) * (py[c] - py[b]) >= 0.0 &&
                        (px[a] - px[c]) * (py[p] - py[c]) - (px[p] - px[c]) * (py[a] - py[c]) >= 0.0) { ok = false; break; }
                }
                if (ok) { cut = i; break; }
            }
            if (cut >= 0) { tris.Add((V[(cut + m - 1) % m], V[cut], V[(cut + 1) % m])); V.RemoveAt(cut); }
            else if (flat >= 0) V.RemoveAt(flat);
            else return null;
        }
        {
            int a = V[0], b = V[1], c = V[2];
            cr = (px[b] - px[a]) * (py[c] - py[a]) - (px[c] - px[a]) * (py[b] - py[a]);
            if (cr < 0.0) return null;
            if (cr > 0.0) tris.Add((a, b, c));
        }
        return tris.Count > 0 ? tris : null;
    }

    static bool TurretFloorEdgesMeet(IList<double> px, IList<double> py, Action checkpoint)
    {
        int n = px.Count;
        // Check non-neighbouring edges whose boxes overlap. A crossing, a self-touch or a collinear overlap
        // makes the interior ambiguous, even if ear clipping would return positive-area triangles.
        var edges = Enumerable.Range(0, n).Select(a =>
        {
            int b = (a + 1) % n;
            return (a, b, minX: Math.Min(px[a], px[b]), maxX: Math.Max(px[a], px[b]),
                minY: Math.Min(py[a], py[b]), maxY: Math.Max(py[a], py[b]));
        }).OrderBy(e => e.minX).ToArray();
        double Side(int a, int b, int c) => (px[b] - px[a]) * (py[c] - py[a]) - (px[c] - px[a]) * (py[b] - py[a]);
        bool SameSide(double a, double b) => (a > 0 && b > 0) || (a < 0 && b < 0);
        for (int i = 0; i < n; i++)
        {
            if ((i & 127) == 0) checkpoint?.Invoke();
            var first = edges[i];
            for (int j = i + 1; j < n && edges[j].minX <= first.maxX; j++)
            {
                var second = edges[j];
                if (first.b == second.a || first.a == second.b || first.maxY < second.minY || second.maxY < first.minY) continue;
                if (!SameSide(Side(first.a, first.b, second.a), Side(first.a, first.b, second.b)) &&
                    !SameSide(Side(second.a, second.b, first.a), Side(second.a, second.b, first.b))) return true;
            }
        }
        return false;
    }

    /// <summary>_turret_floor(o) (2026-12-03, user: "regarding turret, I think they should always be closed if it's detected they are
    /// open on the underside so you won't see the deck"; 2026-12-04: only with the Turret group's 2-sided box): every shell of a two-sided mesh on the Turret bone (faces joined through vertices on
    /// one position) with an OPEN UNDERSIDE - a closed ring of one-face edges in the bottom tenth of the shell's height, at least a
    /// quarter of its footprint box, on a shell that is no flat plate - gets a FLOOR: a level cut through its wall AT the lowest
    /// point of its lowest other opening, the sill of its ports (cracks under 5 % of the height do not count; a tenth up without
    /// one; up to three levels tried, the first whose cut is one closed outline the ear clipping can cut up), cut into triangles by TurretFloorEars on vertices of its
    /// own, facing up; an opening whose lowest point lies in the shell's upper half - an open top, a hatch - is no port (a floor at
    /// its sill is a lid). The floor is ONE colour: the wall face under the outline's first point gives the material, the middle of
    /// its UVs every corner's UV, its corner there the corner colours and its vertex the vertices' data; the file's normals are not taken. The script's function line for line: exact positions as keys, doubles, the same walks in the same order;
    /// bm.verts.new(co, example) and bm.faces.new(verts, example) as BM_vert_create / BM_face_create_verts make them (the edges
    /// ensured (v2 v0), (v0 v1), (v1 v2)). A mesh with no floor is not written back.</summary>
    static void TurretFloor(BlenderRigAnim.Stage1 s, BlenderRigAnim.SceneObject o, Action checkpoint)
    {
        checkpoint?.Invoke();
        var d = o.Mesh; var layers = new BlenderWeld.Layers(); var bm = FromMeshData(d, layers, true, false, checkpoint);
        var vs = Enumerable.Range(0, d.Vertices).ToList();
        var it = VehicleProbe.ToRowMajor(o.World);
        var key = new Dictionary<(float, float, float), int>(); var kof = new int[bm.VertCount]; var wk = new List<double[]>(); var lk = new List<double[]>();
        for (int v = 0; v < bm.VertCount; v++)
        {
            float x = bm.VCo[3 * v], y = bm.VCo[3 * v + 1], z = bm.VCo[3 * v + 2];
            var k = (x + 0f, y + 0f, z + 0f);   // a Python tuple holds -0.0 and 0.0 as one key
            if (!key.TryGetValue(k, out int id))
            {
                id = key.Count; key[k] = id;
                wk.Add(new double[] { MulPointRow(it, 0, x, y, z), MulPointRow(it, 1, x, y, z), MulPointRow(it, 2, x, y, z) }); lk.Add(new double[] { x, y, z });
            }
            kof[v] = id;
        }
        var par = Enumerable.Range(0, key.Count).ToArray();
        int Find(int x) { while (par[x] != x) { par[x] = par[par[x]]; x = par[x]; } return x; }
        long EKey(int a, int b) => a < b ? ((long)a << 32) | (uint)b : ((long)b << 32) | (uint)a;
        var uses = new Dictionary<long, int>();
        for (int f = 0; f < bm.FaceCount; f++)
        {
            if ((f & 127) == 0) checkpoint?.Invoke();
            int l0 = bm.FLFirst[f], l = l0, r0 = Find(kof[bm.LV[l0]]);
            do
            {
                int a = kof[bm.LV[l]], b = kof[bm.LV[bm.LNext[l]]], ra = Find(a);
                if (ra != r0) par[ra] = r0;
                if (a != b) { long e = EKey(a, b); uses[e] = (uses.TryGetValue(e, out int n) ? n : 0) + 1; }
                l = bm.LNext[l];
            } while (l != l0);
        }
        var bound = new List<(int a, int b)>(); var outOf = new Dictionary<int, List<int>>();
        for (int f = 0; f < bm.FaceCount; f++)
        {
            int l0 = bm.FLFirst[f], l = l0;
            do
            {
                int a = kof[bm.LV[l]], b = kof[bm.LV[bm.LNext[l]]];
                if (a != b && uses[EKey(a, b)] == 1)
                {
                    if (!outOf.TryGetValue(a, out var list)) outOf[a] = list = new List<int>();
                    list.Add(bound.Count); bound.Add((a, b));
                }
                l = bm.LNext[l];
            } while (l != l0);
        }
        var box = new Dictionary<int, double[]>();   // per shell: the world box of its positions
        for (int k = 0; k < wk.Count; k++)
        {
            int r = Find(k); var w = wk[k];
            if (!box.TryGetValue(r, out var bx)) box[r] = new[] { w[0], w[0], w[1], w[1], w[2], w[2] };
            else
            {
                if (w[0] < bx[0]) bx[0] = w[0];
                if (w[0] > bx[1]) bx[1] = w[0];
                if (w[1] < bx[2]) bx[2] = w[1];
                if (w[1] > bx[3]) bx[3] = w[1];
                if (w[2] < bx[4]) bx[4] = w[2];
                if (w[2] > bx[5]) bx[5] = w[2];
            }
        }
        // the open rings: each walk along edges of one face, from the first not yet walked; ok = it closed without a fork
        var used = new bool[bound.Count]; var rings = new List<(List<int> chain, int root)>();
        var ringsByShell = new Dictionary<int, List<List<int>>>();
        int walks = 0;
        for (int i0 = 0; i0 < bound.Count; i0++)
        {
            if (used[i0]) continue;
            var chain = new List<int>(); int i = i0; bool ok = true;
            while (true)
            {
                if (used[i]) { ok = false; break; }
                used[i] = true; chain.Add(i);
                if (!outOf.TryGetValue(bound[i].b, out var nx) || nx.Count != 1) { ok = false; break; }
                i = nx[0];
                if (i == i0) break;
            }
            walks++;
            if (!ok || chain.Count < 3) continue;
            int root = Find(bound[chain[0]].a);
            rings.Add((chain, root));
            if (!ringsByShell.TryGetValue(root, out var ownRings)) ringsByShell[root] = ownRings = new List<List<int>>();
            ownRings.Add(chain);
        }
        var floors = new List<(List<(int a, int b, int c)> tris, List<double[]> lp, List<int> src)>(); var at = new List<int>(); int found = 0; var done = new HashSet<int>();
        Dictionary<int, List<int>> shell = null;   // per shell its faces, in the mesh's order: made at the first open underside
        foreach (var (chain, root) in rings)
        {
            checkpoint?.Invoke();
            if (done.Contains(root)) continue;
            var bx = box[root];
            double h = bx[5] - bx[4], foot = (bx[1] - bx[0]) * (bx[3] - bx[2]);
            if (!(h > 0.0 && h * h >= 0.01 * foot)) continue;   // a flat plate has an outline, not an underside
            int n = chain.Count; double top = wk[bound[chain[0]].a][2], a2 = 0.0;
            for (int q = 0; q < n; q++)
            {
                var p = wk[bound[chain[q]].a]; var pn = wk[bound[chain[(q + 1) % n]].a];
                if (p[2] > top) top = p[2];
                a2 += p[0] * pn[1] - pn[0] * p[1];
            }
            if (top > bx[4] + 0.1 * h) continue;                 // not at the bottom: a port, a hatch
            if (Math.Abs(a2) < 0.5 * foot || a2 == 0.0) continue;   // under a quarter of the footprint box
            found++; done.Add(root);
            // the floor's height: under the lowest other opening of this shell that is no crack
            bool hasZp = false; double zp = 0.0;
            foreach (var other in ringsByShell[root])
            {
                if (other == chain) continue;
                var p = wk[bound[other[0]].a]; var lo = new[] { p[0], p[1], p[2] }; var hi = new[] { p[0], p[1], p[2] };
                foreach (int q in other)
                {
                    p = wk[bound[q].a];
                    for (int ax = 0; ax < 3; ax++) { if (p[ax] < lo[ax]) lo[ax] = p[ax]; if (p[ax] > hi[ax]) hi[ax] = p[ax]; }
                }
                if (Math.Max(hi[0] - lo[0], Math.Max(hi[1] - lo[1], hi[2] - lo[2])) < 0.05 * h) continue;   // a crack
                if (lo[2] > bx[4] + 0.5 * h) continue;   // in the upper half: an open top or a hatch, no port - a floor at its sill is a lid
                if (!hasZp || lo[2] < zp) { zp = lo[2]; hasZp = true; }
            }
            double zlo = top + 0.1 * h; double[] levels;
            if (!hasZp) levels = new[] { zlo };
            else levels = zp > zlo ? new[] { zp, 0.5 * (zp + zlo), zlo } : new[] { zp };   // at the sill itself: a corner AT the level counts as above it
            if (shell == null)
            {
                shell = new Dictionary<int, List<int>>();
                for (int f = 0; f < bm.FaceCount; f++)
                {
                    if ((f & 127) == 0) checkpoint?.Invoke();
                    int r = Find(kof[bm.LV[bm.FLFirst[f]]]);
                    if (!shell.TryGetValue(r, out var fl)) shell[r] = fl = new List<int>();
                    fl.Add(f);
                }
            }
            var own = shell[root];
            foreach (double zf in levels)   // (a level at the ring itself - another opening reaching down to it - cuts no wall: no floor)
            {
                // the cut: every face of the shell with corners on both sides of the level gives one piece, from the edge that
                // climbs through it (below -> not below) to the edge that comes back down
                var segs = new Dictionary<long, (int lu, long kd)>(); var order = new List<long>(); bool bad = false;
                for (int fi = 0; fi < own.Count; fi++)
                {
                    if ((fi & 127) == 0) checkpoint?.Invoke();
                    int l0 = bm.FLFirst[own[fi]], l = l0;
                    int lu = BMesh.None, ld = BMesh.None, cross = 0;
                    do
                    {
                        bool ba = wk[kof[bm.LV[l]]][2] < zf, bb = wk[kof[bm.LV[bm.LNext[l]]]][2] < zf;
                        if (ba != bb) { cross++; if (ba) lu = l; else ld = l; }
                        l = bm.LNext[l];
                    } while (l != l0);
                    if (cross == 0) continue;
                    if (cross != 2 || lu == BMesh.None || ld == BMesh.None) { bad = true; break; }
                    long ku = EKey(kof[bm.LV[lu]], kof[bm.LV[bm.LNext[lu]]]), kd = EKey(kof[bm.LV[ld]], kof[bm.LV[bm.LNext[ld]]]);
                    if (segs.ContainsKey(ku)) { bad = true; break; }   // two faces climb through one edge: not one skin
                    segs[ku] = (lu, kd); order.Add(ku);
                }
                if (bad || order.Count < 3) continue;
                var loop = new List<long>(); long kk = order[0];
                while (true)
                {
                    if (!segs.TryGetValue(kk, out var sg) || loop.Count >= order.Count) { bad = true; break; }
                    loop.Add(kk); kk = sg.kd;
                    if (kk == order[0]) break;
                }
                if (bad || loop.Count != order.Count) continue;   // the cut is not one closed outline
                // the outline's points, each once (a cut through a vertex gives the same point on every edge into it)
                var px = new List<double>(); var py = new List<double>(); var lp = new List<double[]>(); var src = new List<int>();
                foreach (long k in loop)
                {
                    int k0 = (int)(k >> 32), k1 = (int)(uint)k;   // the lower-numbered position first, as the script's key tuple
                    // an end of the edge AT the level is the point itself (a + (b - a) * 1 need not come to b, and the edges into one
                    // corner must give one point); else the point between its ends
                    int e = wk[k1][2] == zf ? k1 : wk[k0][2] == zf ? k0 : -1;
                    double x, y; double[] l3;
                    if (e >= 0) { x = wk[e][0]; y = wk[e][1]; l3 = lk[e]; }
                    else
                    {
                        double za = wk[k0][2], t = (zf - za) / (wk[k1][2] - za);
                        x = wk[k0][0] + (wk[k1][0] - wk[k0][0]) * t; y = wk[k0][1] + (wk[k1][1] - wk[k0][1]) * t;
                        l3 = new[] { lk[k0][0] + (lk[k1][0] - lk[k0][0]) * t, lk[k0][1] + (lk[k1][1] - lk[k0][1]) * t, lk[k0][2] + (lk[k1][2] - lk[k0][2]) * t };
                    }
                    if (px.Count > 0 && px[px.Count - 1] == x && py[py.Count - 1] == y) continue;
                    px.Add(x); py.Add(y); src.Add(segs[k].lu); lp.Add(l3);
                }
                if (px.Count > 1 && px[px.Count - 1] == px[0] && py[py.Count - 1] == py[0]) { px.RemoveAt(px.Count - 1); py.RemoveAt(py.Count - 1); lp.RemoveAt(lp.Count - 1); src.RemoveAt(src.Count - 1); }
                n = px.Count;
                if (n < 3) continue;
                a2 = 0.0;
                for (int q = 0; q < n; q++) a2 += px[q] * py[(q + 1) % n] - px[(q + 1) % n] * py[q];
                if (a2 == 0.0) continue;
                if (a2 < 0.0) { px.Reverse(); py.Reverse(); lp.Reverse(); src.Reverse(); }   // clockwise seen from above: turned, so the triangles face up
                // a point on the straight line between its neighbours adds only a sliver: out, when the sine of its turn is under a
                // millionth and it does not fold back
                for (int q = 0; px.Count > 3 && q < px.Count;)
                {
                    int m2 = px.Count, a = (q + m2 - 1) % m2, c = (q + 1) % m2;
                    double ux = px[q] - px[a], uy = py[q] - py[a], vx = px[c] - px[q], vy = py[c] - py[q];
                    double cr = ux * vy - uy * vx;
                    if (cr * cr <= 1e-12 * (ux * ux + uy * uy) * (vx * vx + vy * vy) && ux * vx + uy * vy > 0.0)
                    {
                        px.RemoveAt(q); py.RemoveAt(q); lp.RemoveAt(q); src.RemoveAt(q);
                        if (q > 0) q--;   // its predecessor may be straight now
                    }
                    else q++;
                }
                var tris = TurretFloorEars(px, py, checkpoint);
                if (tris == null) continue;
                floors.Add((tris, lp, src)); at.Add((int)(100.0 * (zf - bx[4]) / h));
                break;
            }
        }
        int v0 = bm.TotVert, nf = 0;
        if (floors.Count > 0)
        {
            int added = floors.Sum(fl => fl.lp.Count);
            for (int i = 0; i < layers.PointColor.Count; i++) { var a = layers.PointColor[i]; Array.Resize(ref a, 4 * (d.Vertices + added)); layers.PointColor[i] = a; }
        }
        var vtri = new int[3]; var etri = new int[3]; var slots = new int[3];
        foreach (var (tris, lp, src) in floors)
        {
            checkpoint?.Invoke();
            // ONE colour for the whole floor: the wall face under the outline's first point gives the material, the middle of its
            // UVs (summed in doubles in the face's corner order, stored as floats) every corner's UV, its corner there the corner
            // colours and its vertex every vertex's data. The file's normals are NOT taken: a new corner's shorts are 0, the
            // corner's own normal.
            int one = src[0], wf = bm.LF[one], example = bm.LV[one];   // bm.verts.new(co, example): the double coordinates stored as float32, the example's weights and point colours
            var nv = new int[lp.Count];
            for (int q = 0; q < lp.Count; q++)
            {
                nv[q] = bm.VertCreate((float)lp[q][0], (float)lp[q][1], (float)lp[q][2]); vs.Add(example);
                for (int i = 0; i < layers.PointColor.Count; i++) { var a = layers.PointColor[i]; Array.Copy(a, 4 * example, a, 4 * nv[q], 4); }
            }
            var mid = new float[layers.Uv.Count][];
            for (int i = 0; i < layers.Uv.Count; i++)
            {
                var u = layers.Uv[i]; double su = 0.0, sv = 0.0; int cnt = 0, l0 = bm.FLFirst[wf], l = l0;
                do { su += u[2 * l]; sv += u[2 * l + 1]; cnt++; l = bm.LNext[l]; } while (l != l0);
                mid[i] = new[] { (float)(su / cnt), (float)(sv / cnt) };
            }
            foreach (var (ta, tb, tc) in tris)
            {
                vtri[0] = nv[ta]; vtri[1] = nv[tb]; vtri[2] = nv[tc];
                // BM_face_create_verts: the three edges ensured (NO_DOUBLE) in the order (v2 v0), (v0 v1), (v1 v2)
                for (int k = 0, kPrev = 2; k < 3; kPrev = k++)
                {
                    int e = bm.EdgeExists(vtri[kPrev], vtri[k]);
                    if (e == BMesh.None) e = bm.EdgeCreate(vtri[kPrev], vtri[k]);
                    etri[kPrev] = e;
                }
                bm.FaceCreate(vtri, etri, 3, wf, slots);
                foreach (int slot in slots)
                {
                    layers.EnsureLoop(slot);
                    for (int i = 0; i < layers.Uv.Count; i++) { layers.Uv[i][2 * slot] = mid[i][0]; layers.Uv[i][2 * slot + 1] = mid[i][1]; }
                    foreach (var c in layers.CornerColor) for (int k = 0; k < 4; k++) c[4 * slot + k] = c[4 * one + k];
                    if (layers.CustomNormal != null) { layers.CustomNormal[2 * slot] = 0; layers.CustomNormal[2 * slot + 1] = 0; }
                }
                nf++;
            }
        }
        int v1 = bm.TotVert;
        if (floors.Count > 0) o.Mesh = FinishBm(bm, layers, d, vs);
        s.Logs5.Add("VEHICLE turret floor '" + o.Name + "': " + floors.Count + " of " + found + " open underside(s) closed with " + nf + " face(s)" +
            (at.Count > 0 ? " at " + string.Join(", ", at) + "% of the shell's height" : "") + "; " + walks + " open ring(s); " + v0 + " -> " + v1 + " verts");
    }

    static bool PrepareExportMaterials(BlenderRigAnim.Stage1 s, Args a, out HafModel combined, out BlenderNames.Result names)
    {
        combined = new HafModel(); var mapped = new Dictionary<(int, int, bool), string>(); var order = new List<string>();
        names = new BlenderNames.Result { MaterialOf = mapped, MaterialsInOrder = order };
        var used = new HashSet<string>(s.Objects.Where(o => o.Type == "MESH").SelectMany(o => o.Mesh.Materials).Where(n => n != null), StringComparer.Ordinal);
        int scopeIndex = 0;
        foreach (var scope in a.MaterialInputs)
        {
            int materialOffset = combined.Materials.Count, textureOffset = combined.Textures.Count, imageOffset = combined.Images.Count, samplerOffset = combined.Samplers.Count;
            int Tex(int index) => index < 0 ? index : index + textureOffset;
            foreach (var kv in scope.names.MaterialOf) mapped[(kv.Key.meshNode < 0 ? -1 : kv.Key.meshNode + scopeIndex * 1000000, kv.Key.material < 0 ? -1 : kv.Key.material + materialOffset, kv.Key.vertexColor)] = kv.Value;
            order.AddRange(scope.names.MaterialsInOrder);
            foreach (var source in scope.model.Materials)
            {
                string extensions = source.ExtensionsJson;
                if (extensions != null && textureOffset != 0)
                {
                    var json = JObject.Parse(extensions);
                    foreach (var property in json.Descendants().OfType<JProperty>().Where(p => p.Name.EndsWith("Texture", StringComparison.Ordinal)))
                        if (property.Value is JObject info && info["index"] != null) info["index"] = (int)info["index"] + textureOffset;
                    extensions = json.ToString(Newtonsoft.Json.Formatting.None);
                }
                var mat = new HafMaterial
                {
                    Name = source.Name, NameAbsent = source.NameAbsent, BaseColorFactor = source.BaseColorFactor == null ? new double[] { 1, 1, 1, 1 } : (double[])source.BaseColorFactor.Clone(),
                    BaseColorTexture = Tex(source.BaseColorTexture), BaseColorTexCoord = source.BaseColorTexCoord,
                    MetallicFactor = source.MetallicFactor, RoughnessFactor = source.RoughnessFactor, MetallicRoughnessTexture = Tex(source.MetallicRoughnessTexture), MetallicRoughnessTexCoord = source.MetallicRoughnessTexCoord,
                    NormalTexture = Tex(source.NormalTexture), NormalTexCoord = source.NormalTexCoord, NormalScale = source.NormalScale,
                    OcclusionTexture = Tex(source.OcclusionTexture), OcclusionTexCoord = source.OcclusionTexCoord, OcclusionStrength = source.OcclusionStrength, OcclusionStrengthJson = source.OcclusionStrengthJson,
                    EmissiveTexture = Tex(source.EmissiveTexture), EmissiveTexCoord = source.EmissiveTexCoord, EmissiveFactor = source.EmissiveFactor, EmissiveFactorJson = source.EmissiveFactorJson,
                    AlphaMode = source.AlphaMode, AlphaCutoff = source.AlphaCutoff, DoubleSided = source.DoubleSided, ExtensionsJson = extensions, ExtrasJson = source.ExtrasJson,
                };
                int index = combined.Materials.Count - materialOffset;
                bool materialUsed = scope.names.MaterialOf.Any(kv => kv.Key.material == index && used.Contains(kv.Value));
                double factor = PyMin(4, PyMax(.2, scope.bright));
                if (materialUsed && Math.Abs(factor - 1) >= 1e-3)
                {
                    var bc = mat.BaseColorFactor; bool plainTexture = source.BaseColorTexture >= 0 && bc.Take(3).All(c => c == 1.0);
                    for (int c = 0; c < 3; c++)
                    {
                        double old = (float)bc[c], next = Math.Min(1.0, old * factor);
                        double residual = plainTexture ? factor : next <= 0 ? 1 : old * factor / next;
                        if (source.BaseColorTexture >= 0 && Math.Abs(residual - 1) >= 1e-3) { s.Fallback = "stage 5: the export of brightness-edited image bytes is not modelled yet"; return false; }
                        bc[c] = (float)next;
                    }
                }
                combined.Materials.Add(mat);
            }
            foreach (var texture in scope.model.Textures) combined.Textures.Add(new HafTexture { Name = texture.Name, Source = texture.Source < 0 ? texture.Source : texture.Source + imageOffset, Sampler = texture.Sampler < 0 ? texture.Sampler : texture.Sampler + samplerOffset });
            for (int i = 0; i < scope.model.Images.Count; i++)
            {
                var image = scope.model.Images[i];
                string name = image.Name;
                if (string.IsNullOrEmpty(name) && (string.IsNullOrEmpty(image.Uri) || image.Uri.StartsWith("data:", StringComparison.Ordinal))) name = "Image_" + i;
                combined.Images.Add(new HafImage { Name = name, Uri = image.Uri, MimeType = image.MimeType, Bytes = image.Bytes });
            }
            combined.Samplers.AddRange(scope.model.Samplers);
            if (scope.model.FbxSource != null) combined.ImageNamesAsWritten = true;   // a direct FBX import (the only scope: no second model beside one)
            foreach (string extension in scope.model.ExtensionsUsed) if (!combined.ExtensionsUsed.Contains(extension)) combined.ExtensionsUsed.Add(extension);
            scopeIndex++;
        }
        return true;
    }

    // Generate can decline known material limits before reduction/rigging. Use only slots referenced by faces
    // after stage 1 (ignored parts are already gone); unused and vertex-only slots cannot force a fallback.
    // This builds the same material context as stage 5 without replacing the import scene's model or name maps.
    internal static string ExportMaterialFallback(BlenderRigAnim.Stage1 s, Args a, bool preserveJpegAlpha = false)
    {
        if (!PrepareExportMaterials(s, a, out var model, out var names)) return s.Fallback;
        var used = new List<string>(); var uvSets = new Dictionary<string, int>(StringComparer.Ordinal);
        foreach (var o in s.Objects.Where(o => o.Type == "MESH"))
        {
            var mesh = o.Mesh;
            foreach (int slot in mesh.FaceMaterial.Distinct())
            {
                string name = slot >= 0 && slot < mesh.Materials.Count ? mesh.Materials[slot] : null;
                if (name == null) continue;
                if (!uvSets.ContainsKey(name)) used.Add(name);
                uvSets[name] = Math.Max(uvSets.TryGetValue(name, out int count) ? count : 0, mesh.UvAll.Count);
            }
        }
        string why = BlenderMaterialExport.Build(model, names, used, uvSets, preserveJpegAlpha, composeRoughness: true).Fallback;
        return why == null ? null : "stage 5: the GLB export (" + why + ") is not modelled yet";
    }

    public static BlenderDeployExport.Result RunStage5(BlenderRigAnim.Stage1 s, Args a, bool preserveJpegAlpha = false, Action checkpoint = null)
    {
        if (s.Fallback != null || s.Exits || s.Dies != null) return null;
        if (!PrepareExportMaterials(s, a, out var materials, out var materialNames)) return null;
        s.Model = materials; s.Names.MaterialOf = materialNames.MaterialOf; s.Names.MaterialsInOrder = materialNames.MaterialsInOrder;
        if (VehicleProbe.Input.PyStrip(a.PreviewFbx).Length > 0) { s.Fallback = "stage 5: the FBX preview export is not modelled yet"; return null; }
        var st = (RigState)s.VehicleState;
        var meshes = s.Objects.Where(o => o.Type == "MESH" && o.Mesh.Faces.Length > 0).ToList();
        // a subdivided tread holds polygons: the inside-out fix and the doubling walk a BMesh of any face size; the Two-sided pass
        // reads a polygon mesh as the model around its parts (its loop triangles), not as a part of its own
        bool Poly(BlenderRigAnim.SceneObject o) => o.Mesh.PolyStart != null;
        if (meshes.Any(Poly))
        {
            // a part that is a live tread AND Two-sided keeps its Two-sided mesh name: the pass's own faces would be polygons
            if (meshes.Any(o => Poly(o) && o.Name.StartsWith("Mesh___two__", StringComparison.Ordinal))) { s.Fallback = "stage 5: the Two-sided pass on a mesh of polygons (a subdivided tread, or a direct FBX import's part) is not modelled yet"; return null; }
            // NOT PROVEN ON POLYGONS, kept from the review of PR 290: a tread part that is also marked Flip or a rudder/canvas (its own
            // shell outside Double-sided) - no fixture holds either against Blender, so each is left by name
            bool windingFlip = meshes.Any(o => Poly(o) && o.Name.StartsWith("Mesh___flip__", StringComparison.Ordinal));
            bool partShell = !a.DoubleSided && meshes.Any(o => Poly(o) && RoleDoubled(o, a.SailDouble, a.RudderDouble));
            string pass = windingFlip ? "the winding flip" : partShell ? "the double-sided shell" : null;
            if (pass != null) { s.Fallback = "stage 5: " + pass + " of a mesh of polygons (a subdivided tread, or a direct FBX import's part) is not modelled yet"; return null; }
        }
        int reversed = 0, kept = 0;
        if (a.FixInsideOut)
        {
            foreach (var o in meshes)
            {
                if (OarMesh(o) || CanvasMesh(o) || o.Name.StartsWith("Mesh___rud__", StringComparison.Ordinal) || o.Name.StartsWith("Mesh___keep__", StringComparison.Ordinal) || o.Name.StartsWith("Mesh___two__", StringComparison.Ordinal)) continue;
                o.Mesh = FinishMesh(o.Mesh, true, false, null, out int r, out int k, checkpoint: checkpoint); reversed += r; kept += k;
            }
            s.Logs5.Add("VEHICLE inside-out fix: " + reversed + " island(s) reversed (interior-facing), " + kept + " kept as authored; Sail/Oar meshes untouched");
        }
        int flipped = 0;
        foreach (var o in meshes.Where(o => o.Name.StartsWith("Mesh___flip__", StringComparison.Ordinal))) { o.Mesh = FinishMesh(o.Mesh, false, true, null, out _, out _, checkpoint: checkpoint); flipped++; }
        if (flipped > 0) s.Logs5.Add("VEHICLE FLIP applied: " + flipped + " part(s) winding reversed once" + (a.FixInsideOut ? " (on top of the inside-out fix — cancelling where it flipped)" : ""));
        // the turret floor (2026-12-03): a shell on the Turret bone that is open underneath gets a floor, before the Two-sided pass
        // measures against the model (the script's loop over scene.objects: the meshes in order)
        foreach (var o in meshes.Where(o => st.OnTurret.Contains(o.Name)).ToList()) TurretFloor(s, o, checkpoint);
        // the Two-sided parts first: the model they are measured against holds no copies yet
        var twoTargets = meshes.Where(o => o.Name.StartsWith("Mesh___two__", StringComparison.Ordinal)).ToList();
        if (twoTargets.Count > 0) TwoSidedPass(s, twoTargets, meshes, checkpoint);
        // a canvas or a rudder whose role's doubling is switched off (2026-12-18): its role would double it, the tags say no - left by BOTH paths
        var single = new HashSet<string>(meshes.Where(o => RoleDoubled(o, true, true) && !RoleDoubled(o, a.SailDouble, a.RudderDouble)).Select(o => o.Name), StringComparer.Ordinal);
        if (single.Count > 0)
        {
            s.Logs5.Add("VEHICLE not doubled: " + single.Count + " mesh(es) left as authored - the role's doubling is switched off (" + string.Join(", ", new[] { a.SailDouble ? null : "saildouble=off", a.RudderDouble ? null : "rudderdouble=off" }.Where(t => t != null)) + ")");
            Note(s, "a role's doubling switched off (saildouble=off / rudderdouble=off)");
        }
        var targets = a.DoubleSided ? meshes.Where(o => !OarMesh(o) && !o.Name.StartsWith("Mesh___keep__", StringComparison.Ordinal) && !o.Name.StartsWith("Mesh___two__", StringComparison.Ordinal) && !single.Contains(o.Name)).ToList()
            : meshes.Where(o => RoleDoubled(o, a.SailDouble, a.RudderDouble)).ToList();
        if (targets.Count > 0)
        {
            // Bound boxes come from the evaluated modifier state, not necessarily the original's final pose.
            var pose = st.EvaluatedPose;
            var corners = meshes.SelectMany(o => DeformedCorners(o, st.Arm, s.Armature, pose, st)).ToList();
            double dim = Enumerable.Range(0, 3).Max(k => (double)corners.Max(p => p[k]) - corners.Min(p => p[k])); double offset = Math.Max(1e-5, dim * .0015);
            foreach (var o in targets)
            {
                VehicleProbe.Mat4ToLocRotSize(o.World, out _, out _, out var scale);
                double avg = (Math.Abs((double)scale[0]) + Math.Abs((double)scale[1]) + Math.Abs((double)scale[2])) / 3.0;
                double local = avg > 1e-9 ? offset / avg : offset; int old = o.Mesh.Vertices;
                o.Mesh = FinishMesh(o.Mesh, false, false, local, out _, out _, checkpoint: checkpoint);
                s.Logs5.Add("VEHICLE double-sided '" + o.Name + "': " + old + " -> " + o.Mesh.Vertices + " verts (back shell inset " + BlenderRigAnim.PyFixed(local, 4) + " local)");
            }
            s.Logs5.Add("VEHICLE double-sided: " + targets.Count + " mesh(es) made two-sided at the source (whole-model inset " + BlenderRigAnim.PyFixed(offset, 4) + " world)");
        }
        var all = s.Objects.Where(o => o.Type == "MESH" && o.Mesh.Vertices > 0).ToList(); int verts = all.Sum(o => o.Mesh.Vertices), tris = all.Sum(o => o.Mesh.Faces.Length - 2 * o.Mesh.FaceCount);   // len(loop_triangles): corners - 2 per face
        s.Logs5.Add("VEHICLE export totals: " + verts + " verts, " + tris + " tris across " + all.Count + " mesh(es)");
        // the script's _bone_wall_check(arm): every rig, past the 126-bone budget, says so (the Lab shows *** WARNING lines)
        if (s.Armature.BoneNodes.Count > 126)
            s.Logs5.Add("VEHICLE *** WARNING: " + s.Armature.BoneNodes.Count + " bones — past the 126-bone budget (bone indices break past 127 in-game: the geometry on the last bones collapses or spikes). Lower Tread detail (the bones dial) or mark fewer separate parts.");
        // rigid links: a track without a measurable pitch keeps its carriers, so the finished rig is checked before anything is written
        if (a.TreadLinks && s.Armature.BoneNodes.Count > 126)
        {
            string err = "rigid links exceed the 126-bone budget (" + s.Armature.BoneNodes.Count + " bones); mark fewer separate animated parts.";
            s.Logs5.Add("VEHICLE ERROR: " + err); s.Dies = "RuntimeError: " + err; Note(s, "rigid links past the bone wall: the script's own error");
            return null;
        }
        int current = s.FrameCurrent;
        var x = BlenderRigExport.BuildVehicle(s, f => EvaluateExportFrame(s, f), preserveJpegAlpha);
        if (x.Fallback != null) { s.Fallback = "stage 5: the GLB export (" + x.Fallback + ") is not modelled yet"; return x; }
        // The exporter validates the original mesh; totals above were printed before that validation.
        foreach (var o in all)
        {
            var me = o.Mesh;
            if (me.PolyStart != null) continue;   // the export refused a polygon mesh its validate() would change
            var r = new BlenderReduce.Result { VertexCount = me.Vertices, FaceCount = me.Faces.Length / 3, Positions = me.Positions, Faces = me.Faces, Edges = me.Edges, FaceMaterial = me.FaceMaterial, FaceSharp = me.FaceSharp, CustomNormal = me.CustomNormal };
            r.Uv.AddRange(me.UvAll); r.Colors.AddRange(me.Colors);
            var v = BlenderExport.Validated(r);
            if (!ReferenceEquals(v, r)) { me.Faces = v.Faces; me.FaceMaterial = v.FaceMaterial; me.FaceSharp = v.FaceSharp; me.CustomNormal = v.CustomNormal; me.UvAll = v.Uv; me.Uv = me.Uv == null ? null : v.Uv.FirstOrDefault(); me.Colors = v.Colors; }
        }
        // gun_names as the script builds it (1691-1692): the tube = guns + the muzzles not among them, + the cradles not among those; a
        // name repeated within one list stays repeated ("Tube;Tube" prints 2 gun parts - Distinct printed 1; review of #187)
        int Count(string role)
        {
            if (role != "guns") return a.Names[role].Count;
            var tube = a.Names["guns"].Concat(a.Names["muzzles"].Where(m => !a.Names["guns"].Contains(m))).ToList();
            return tube.Count + a.Names["cradles"].Count(c => !tube.Contains(c));
        }
        string F(float v) => PyFloatRepr.Repr(v);
        var axes = new List<string>();
        for (int i = 0; i < st.ClusterBones.Count; i++) axes.Add(PyStrRepr(st.ClusterBones[i]) + ": (" + string.Join(", ", st.WheelAxes[i].Select(F)) + ")");
        int repeats = (int)Math.Max(1, PyRound((double)s.FrameEnd / (double)System.Numerics.BigInteger.Max(1, a.RockFrames)));
        s.Logs5.Add("VEHICLE RIG DONE: " + Count("wheels") + " wheel part(s) clustered into " + st.Clusters.Count + " wheel(s) {" + string.Join(", ", axes) + "}, " + Count("turrets") + " turret part(s) on one Turret bone, " + Count("guns") + " gun part(s) on one Gun bone"
            + (Count("guns") > 0 && Count("turrets") > 0 ? " (child of Turret)" : "") + ", " + (a.TracksStatic ? 0 : Count("tracks")) + " track loop(s) on own static bones, Spin 0.." + s.FrameEnd + " " + BlenderRigAnim.PyFixed(a.Degrees, 0) + " deg"
            + (a.RockOn ? ", wave rock " + BlenderRigAnim.PyFixed(a.RockDeg, 1) + " deg x" + repeats + " fitted cycle(s)" : "") + ", exported " + verts + " verts / " + tris + " tris -> " + a.OutGlb);
        var visited = s.Actions.Where(act => act.Slots.Any(sl => sl.FCurves.Any(fc => fc.Bone != null))).OrderBy(act => BlenderRigAnim.PyLower(act.Name), BlenderRigAnim.PyStringOrder).ToList();
        if (visited.Count > 1 || (visited.Count > 0 && visited[0].Name != st.Arm.Action))
            foreach (int b in s.Armature.BoneNodes) { s.Armature.PoseProps[b] = new[] { new float[3], new[] { 1f, 0f, 0f, 0f }, new[] { 1f, 1f, 1f } }; 
                // matrix_basis.identity() on an XYZ bone reads the identity back as the Euler (0, -0, 0) (atan2f(-m[0][2], cy)); a keyed channel
                // is written over at the next evaluation, an unkeyed one (a tread carrier's rotation) keeps it
                // (a QUATERNION bone's Euler is not touched by the reset: a rigid link, set to XYZ once and then keyed as a quaternion, keeps the (0, -0, 0) of that)
                if (s.Armature.RotMode.TryGetValue(b, out var rmode) && rmode == "XYZ") s.Armature.PoseEuler[b] = new[] { 0f, -0f, 0f };
                else if (!s.Armature.PoseEuler.ContainsKey(b)) s.Armature.PoseEuler[b] = new float[3]; }
        if (visited.Count > 0 && visited.Last().Name == st.Arm.Action)
        {
            var range = BlenderRigExport.ActionRange(visited.Last());
            EvaluateExportFrame(s, range.end, range.start);
        }
        if (visited.Count > 0 && st.Arm.Slot == null) { st.Arm.Action = null; st.Arm.Slot = null; }
        EvaluateExportFrame(s, current);
        return x;
    }

    internal static void EvaluateExportFrame(BlenderRigAnim.Stage1 s, int frame, int? sampledStart = null)
    {
        var st = (RigState)s.VehicleState; var ad = s.Armature;
        var slot = s.Actions.FirstOrDefault(a => a.Name == st.Arm.Action)?.Slots.FirstOrDefault(sl => sl.Identifier == st.Arm.Slot);
        if (slot != null) foreach (var fc in slot.FCurves)
        {
            if (fc.Keys.Count == 0 || fc.Bone == null || !st.BoneId.TryGetValue(fc.Bone, out int b)) continue;
            var values = fc.Prop == "rotation_euler" ? (ad.PoseEuler.TryGetValue(b, out var e) ? e : ad.PoseEuler[b] = new float[3]) : ad.PoseProps[b][BlenderRigAnim.ChannelIndex(fc.Prop)];
            float v = BlenderRigAnim.EvaluateCurve(fc.Keys, frame); bool wroteNonzero = false;
            // Endpoint evaluation is sufficient except when unequal-only RNA write-back crosses zero.
            // Constant zero curves keep the original sign; a prior nonzero sample makes the final zero write.
            if (sampledStart.HasValue && v == 0f && values[fc.Index] == 0f && fc.Keys.Any(k => k.Value != 0f))
            {
                var keys = BlenderRigAnim.ToArm(fc.Keys);
                for (int f = sampledStart.Value; f < frame; f++) if (BlenderFCurve.Evaluate(keys, f, constant: true) != 0f) { wroteNonzero = true; break; }
            }
            if (values[fc.Index] != v || wroteNonzero) values[fc.Index] = v;
        }
        s.FrameCurrent = frame; EvaluateObjects(s, frame); ad.PoseMats = VehiclePoseMats(ad);
    }
}
