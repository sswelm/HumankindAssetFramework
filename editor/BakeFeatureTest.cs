// BakeFeatureTest.cs — INTEGRATION test for the baker's FEATURE knobs (run via Tools ▸ HAF ▸ Bake Tests…).
//
// The Bake Smoke Test proves every registered model still bakes into valid assets. This complements it by proving each
// BAKER FEATURE actually does what it claims: it bakes a self-contained synthetic cube with one knob toggled at a time
// and asserts a feature-specific invariant on the baked mesh/atlas (not just "assets exist"). Fully self-contained (no
// external model file) and NON-DESTRUCTIVE — everything bakes under throwaway "__feat_*" names that are cleaned up after.
//
// Geometry assertions (doubleSided/faceted/heightUV/size/position/normals) are exact & robust. Atlas pixel assertions
// (brightness/saturation) are BEST-EFFORT: the baked atlas is DXT1-compressed and may not be CPU-readable, so those
// report SKIP rather than fail if GetPixels32 throws. Tier 1 = the static path; Blender-dependent (targetTris, stripParts)
// and animated (animClip/animateBones/animUnitFix) features are a planned Tier 2 that needs a rigged fixture.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using UnityEditor;
using UnityEngine;

public static class BakeFeatureTest
{
    internal const string Prefix = "__feat_";   // internal since 2026-08-23: the delete guard excludes fixtures BY THIS CONSTANT, not by a copy of it

    public static BakeTestSection RunTier1Section()
    {
        var res = new List<string>();
        int pass = 0, fail = 0, skip = 0;
        string tmp = Path.Combine(Path.GetTempPath(), "haf_feattest");
        var used = new List<string>();
        BakeTestSection Section() => new BakeTestSection
        { title = "Features — baker options (synthetic)", pass = pass, fail = fail, skip = skip, body = string.Join("\n", res) };

        try
        {
            UniversalBaker.QuietDialogs = true;   // fixtures bake over-ceiling/multi-fragment ON PURPOSE — no modal per fixture
            if (Directory.Exists(tmp)) Directory.Delete(tmp, true);
            Directory.CreateDirectory(tmp);
            string cube1 = WriteCube(tmp, "cube1", false);            // single-material
            string cube2 = WriteCube(tmp, "cube2", true);             // two-material
            string cubeIn = WriteCube(tmp, "cubein", false, insideOut: true);   // every face wound inward — the windingFix fixture
            string cube3 = WriteCube(tmp, "cube3", true, true);       // two flat-colour materials (8x8 .tga swatches)

            // ---- baseline (KeepModel, no features) — the reference for ratio/relative checks ----
            var mBase = Bake(Cfg("base", cube1), used, out var rBase);
            if (mBase == null) { res.Add("FAIL: baseline bake did not produce a mesh (" + rBase.error + ") — aborting"); fail++; return Section(); }
            int T0 = mBase.triangles.Length / 3, V0 = mBase.vertexCount;
            res.Add($"(baseline: {V0} verts, {T0} tris)");

            // ---- doubleSided: appends a reversed copy of every triangle -> exactly 2x tris ----
            {
                var c = Cfg("ds", cube1); c.doubleSided = true;
                var m = Bake(c, used, out _);
                int t = m != null ? m.triangles.Length / 3 : -1;
                Check(res, ref pass, ref fail, "doubleSided doubles triangles", m != null && t == 2 * T0, $"{T0} -> {t} (expected {2 * T0})");
            }

            // ---- Faceted normals: unwelds so each triangle corner is its own vertex -> vertexCount == index count ----
            {
                var c = Cfg("faceted", cube1); c.normals = NormalsMode.Faceted;
                var m = Bake(c, used, out _);
                Check(res, ref pass, ref fail, "Faceted normals unweld (vertexCount == triangles.Length)",
                    m != null && m.vertexCount == m.triangles.Length, m != null ? $"verts={m.vertexCount}, idx={m.triangles.Length}" : "no mesh");
            }

            // ---- Recalculate normals: mesh carries a full normal set ----
            {
                var c = Cfg("recalc", cube1); c.normals = NormalsMode.Recalculate; c.smoothingAngle = 30f;
                var m = Bake(c, used, out _);
                bool ok = m != null && m.normals != null && m.normals.Length == m.vertexCount && m.vertexCount > 0;
                Check(res, ref pass, ref fail, "Recalculate normals produces a full normal set", ok, m != null ? $"normals={(m.normals != null ? m.normals.Length : 0)}/{m.vertexCount}" : "no mesh");
            }

            // ---- heightUV: overrides UVs with V = normalized HEIGHT. Assert V actually TRACKS vertex height, not merely
            //      that V spans [0,1] — the cube's own UVs already span [0,1], so a range check would pass even if heightUV
            //      regressed to a no-op. The baker sets V = (z - minZ)/(maxZ - minZ) on the baked verts with no later
            //      vertex move (heightUV-only bake), so the baked mesh must satisfy uv.v == normalizedHeight per vertex;
            //      the stock per-face UVs (0/1, independent of height) would deviate far. ----
            {
                var c = Cfg("heightuv", cube1); c.heightUV = true;
                var m = Bake(c, used, out _);
                bool ok = false; string d = "no mesh";
                if (m != null && m.uv != null && m.uv.Length == m.vertexCount && m.vertexCount > 0)
                {
                    var vs = m.vertices; var uv = m.uv;
                    float mnz = float.MaxValue, mxz = float.MinValue;
                    foreach (var v in vs) { mnz = Mathf.Min(mnz, v.z); mxz = Mathf.Max(mxz, v.z); }
                    float hz = Mathf.Max(1e-4f, mxz - mnz);
                    float maxDev = 0f;
                    for (int i = 0; i < vs.Length; i++) maxDev = Mathf.Max(maxDev, Mathf.Abs(uv[i].y - (vs[i].z - mnz) / hz));
                    ok = maxDev < 0.02f;   // heightUV sets V = normalized Z exactly; a no-op (stock face UVs) would deviate ~1
                    d = $"max |V - normalizedHeight| = {maxDev:0.000}";
                }
                Check(res, ref pass, ref fail, "heightUV maps V to vertex height (not just [0,1])", ok, d);
            }

            // ---- atlasMaxDim: caps the baked atlas (source albedo is 512, so 256 must downscale) ----
            {
                var c = Cfg("atlas256", cube1); c.atlasMaxDim = 256;
                var t = BakeAtlas(c, used);
                Check(res, ref pass, ref fail, "atlasMaxDim=256 caps the atlas", t != null && t.width <= 256 && t.height <= 256, t != null ? $"{t.width}x{t.height}" : "no atlas");
                var c2 = Cfg("atlas1024", cube1); c2.atlasMaxDim = 1024;
                var t2 = BakeAtlas(c2, used);
                // EXACT, not a range (review 2026-09-14): `128 <= width <= 1024` let a regression capping everything at
                // 256 pass both atlas rows. The single-material 512 source under a 1024 cap must come out as 512.
                Check(res, ref pass, ref fail, "atlasMaxDim=1024 keeps the 512 source", t2 != null && t2.width == 512 && t2.height == 512, t2 != null ? $"{t2.width}x{t2.height} (expected 512x512)" : "no atlas");
            }

            // ---- size: scales the model's longest axis to `size` ----
            {
                var c = Cfg("size", cube1); c.size = 10f;
                var m = Bake(c, used, out _);
                float longest = m != null ? Mathf.Max(m.bounds.size.x, Mathf.Max(m.bounds.size.y, m.bounds.size.z)) : -1;
                Check(res, ref pass, ref fail, "size scales the longest axis", m != null && Mathf.Abs(longest - 10f) < 1.5f, $"longest={longest:0.0} (expected ~10)");
            }

            // ---- positionOffset.z: keel is raised to 0 then offset -> min.z ~= offset.z ----
            {
                var c = Cfg("posz", cube1); c.positionOffset = new Vector3(0, 0, 5f);
                var m = Bake(c, used, out _);
                float minz = m != null ? m.bounds.min.z : float.NaN;
                Check(res, ref pass, ref fail, "positionOffset.z raises the model", m != null && Mathf.Abs(minz - 5f) < 1.0f, $"min.z={minz:0.00} (expected ~5)");
            }

            // ---- windingFix: rewinds faces outward from the origin (the model raised to keel z=0). Three rows
            //      (2026-09-14; the old single row asserted nothing and passed for months over an INSIDE-OUT cube):
            //      the corrected cube bakes outward with no fix (metric + fixture sane), the inside-out cube bakes
            //      inward with no fix (the premise — the fix row can fail), and the fix turns it outward. Faces ON
            //      the keel plane are excluded and reported: an origin-based rule cannot decide them (documented).
            {
                var cs = Cfg("windingsane", cube1); cs.windingFix = false;
                var ms = Bake(cs, used, out var rs);
                int inS = ms != null ? InwardFaces(ms, out int keelS) : -1;
                Check(res, ref pass, ref fail, "the corrected cube fixture bakes outward without windingFix", ms != null && rs.ok && inS == 0, ms != null ? $"{inS} inward triangle(s) above the keel plane" : rs.error);
                var c0 = Cfg("windingoff", cubeIn); c0.windingFix = false;
                var m0 = Bake(c0, used, out var r0);
                int in0 = m0 != null ? InwardFaces(m0, out int keel0) : -1;
                Check(res, ref pass, ref fail, "premise: the inside-out fixture bakes inward without windingFix", m0 != null && r0.ok && in0 == 10, m0 != null ? $"{in0} inward triangle(s) above the keel plane (expected 10 = 12 minus the 2 on the keel)" : r0.error);
                var c = Cfg("winding", cubeIn); c.windingFix = true;
                var m = Bake(c, used, out var r);
                int keel = -1; int inward = m != null ? InwardFaces(m, out keel) : -1;
                Check(res, ref pass, ref fail, "windingFix turns every face above the keel plane outward", m != null && r.ok && m.triangles.Length == 36 && inward == 0,
                    m != null ? $"{inward} inward triangle(s) of {m.triangles.Length / 3}; {keel} on the keel plane (undecidable from the origin by design, not judged)" : r.error);
            }

            // Bake a cube with its inward faces first and the reverses appended. Winding fix must repair
            // the first faces and still leave a reverse for the gap pass to move inward.
            {
                string cubeTwin = WriteCube(tmp, "cubetwin", false, insideOut: true, twins: true);
                var c = Cfg("windtwin", cubeTwin);
                c.windingFix = true;
                var m = Bake(c, used, out var r);
                var (outer, inner) = m != null ? TopTwinFaces(m, mBase.bounds.max.z) : (0, 0);
                Check(res, ref pass, ref fail, "winding fix leaves the authored cube top and parts its inward copies",
                    m != null && r.ok && m.triangles.Length == 72 && outer == 2 && inner == 2,
                    m != null ? $"{outer} outward faces at the cube top, {inner} inward faces one gap below" : r.error);
            }

            // Two slightly bent triangles meet at a UV wrap seam. Their reversed copies must offset together,
            // then smooth across the seam on their own side while retaining their separate atlas UVs.
            {
                var mesh = new Mesh();
                try
                {
                    var a = Vector3.zero;
                    var b = Vector3.up;
                    mesh.vertices = new[] { a, b, Vector3.left, a, new Vector3(1f, 0f, 0.25f), b };
                    var uv = new[] { Vector2.right, Vector2.one, new Vector2(0.5f, 0.5f),
                        Vector2.zero, new Vector2(0.5f, 0.5f), Vector2.up };
                    mesh.uv = uv;
                    var triangles = new[] { 0, 1, 2, 3, 4, 5, 0, 2, 1, 3, 5, 4 };
                    mesh.triangles = triangles;
                    var seams = new List<int> { 0, 1, 2, 0, 4, 1 };
                    bool parted = UniversalBaker.PartCoincidentTwins(mesh, Prefix + "atlas_seam_twins", seams);
                    UniversalBaker.RecalculateNormalsAcrossSeams(mesh, seams);

                    var mapped = mesh.triangles;
                    var points = mesh.vertices;
                    var normals = mesh.normals;
                    var remappedUv = mesh.uv;
                    bool intact = parted && points[mapped[0]] == a && points[mapped[1]] == b
                        && points[mapped[6]] == points[mapped[9]] && points[mapped[8]] == points[mapped[10]]
                        && points[mapped[6]].z < 0f && normals[mapped[6]].z < 0f && normals[mapped[0]].z > 0f
                        && normals[mapped[0]] == normals[mapped[3]] && normals[mapped[1]] == normals[mapped[5]]
                        && normals[mapped[6]] == normals[mapped[9]] && normals[mapped[8]] == normals[mapped[10]]
                        && Enumerable.Range(0, triangles.Length).All(i => remappedUv[mapped[i]] == uv[triangles[i]]);
                    Check(res, ref pass, ref fail, "parted copies stay joined and smooth across an atlas seam", intact,
                        $"{mesh.vertexCount} vertices, reversed edge gaps {(points[mapped[6]] - points[mapped[9]]).magnitude:G3} and {(points[mapped[8]] - points[mapped[10]]).magnitude:G3}");
                }
                finally { UnityEngine.Object.DestroyImmediate(mesh); }
            }

            // ---- MULTI-MESH SPLIT (2026-09-13, the Bremen): a bake over the 16,320-quad per-fragment ceiling
            //      must ship overflow chunks (_ModelMesh_B..) instead of silently not drawing the tail in-game.
            //      The 70,844-tri grid is about 35,400 quads -> 3 chunks (4 by halving, until 2026-11-25); assert every chunk fits,
            //      nothing was lost (triangle sum), and the shipped Skeleton carries one skinnedMeshInfos entry
            //      per chunk — the entries the plugin's fragment discovery appends draw calls for. ----
            {
                string grid = WriteDenseGrid(tmp, "grid", 200, 179);   // (199*178)*2 = 70,844 tris
                // default (opt-in OFF): the classic behavior — ONE over-ceiling mesh, no chunk assets
                var cOff = Cfg("splitoff", grid);
                var mOff = Bake(cOff, used, out var rOff);
                bool offClassic = rOff.ok && mOff != null && mOff.triangles.Length / 3 == 70844
                    && AssetDatabase.LoadAssetAtPath<Mesh>("Assets/Resources/" + cOff.resourceName + "_ModelMesh_B.asset") == null;
                Check(res, ref pass, ref fail, "multi-mesh split is OPT-IN (default bakes one over-ceiling mesh)",
                    offClassic, mOff != null ? $"tris={mOff.triangles.Length / 3:N0}, _B exists={!offClassic}" : "no mesh (" + rOff.error + ")");
                var c = Cfg("split", grid); c.multiMesh = true;
                var m = Bake(c, used, out var rs);
                var chunkList = new List<Mesh>();
                if (m != null) chunkList.Add(m);
                for (char ch = 'B'; ch <= 'H'; ch++)
                {
                    var mc = AssetDatabase.LoadAssetAtPath<Mesh>("Assets/Resources/" + c.resourceName + "_ModelMesh_" + ch + ".asset");
                    if (mc != null) chunkList.Add(mc);
                }
                int sum = 0, worst = -1;
                foreach (var x in chunkList) { int t = x.triangles.Length / 3; sum += t; worst = Mathf.Max(worst, t); }
                bool fits = chunkList.Count >= 3 && worst <= 255 * 64 * 2 && sum == 70844;
                Check(res, ref pass, ref fail, "over-ceiling bake splits into fitting chunks",
                    rs.ok && fits, $"chunks={chunkList.Count}, worst={worst:N0} tris (cap {255 * 64 * 2:N0}), sum={sum:N0}/70,844");
                var skelObj = AssetDatabase.LoadAssetAtPath<UnityEngine.Object>("Assets/Resources/" + c.resourceName + "_Skeleton.asset");
                int smiCount = -1;
                if (skelObj != null)
                    for (var st = skelObj.GetType(); st != null && smiCount < 0; st = st.BaseType)
                        if (st.GetField("skinnedMeshInfos", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.DeclaredOnly)?.GetValue(skelObj) is Array smiArr)
                            smiCount = smiArr.Length;
                Check(res, ref pass, ref fail, "split skeleton carries one mesh entry per chunk",
                    smiCount == chunkList.Count && chunkList.Count > 1, $"skinnedMeshInfos={smiCount}, chunk assets={chunkList.Count}");
            }

            // ---- FACETED + multi-mesh (review P1): unwelded triangles share NO edges, so the SDK pairs
            //      nothing — quads == tris, and the old tris/2 budget shipped a 19,838-tri faceted mesh as one
            //      19,838-quad "fitting" chunk (3,518 over the ceiling). The quad-aware budget must split it. ----
            {
                string grid2 = WriteDenseGrid(tmp, "grid2", 110, 92);   // (109*91)*2 = 19,838 tris — fits a tris/2 budget, OVER as faceted quads
                var c = Cfg("splitfacet", grid2); c.multiMesh = true; c.normals = NormalsMode.Faceted;
                var m = Bake(c, used, out var rf);
                var fchunks = new List<Mesh>();
                if (m != null) fchunks.Add(m);
                for (char ch = 'B'; ch <= 'H'; ch++)
                {
                    var mc = AssetDatabase.LoadAssetAtPath<Mesh>("Assets/Resources/" + c.resourceName + "_ModelMesh_" + ch + ".asset");
                    if (mc != null) fchunks.Add(mc);
                }
                int fsum = 0, fworst = -1;
                foreach (var x in fchunks) { int t = x.triangles.Length / 3; fsum += t; fworst = Mathf.Max(fworst, t); }
                // faceted quads == tris: every chunk must fit the QUAD ceiling measured in TRIANGLES
                Check(res, ref pass, ref fail, "Faceted over-ceiling bake splits by real quad cost (quads == tris)",
                    rf.ok && fchunks.Count >= 2 && fworst <= 255 * 64 && fsum == 19838,
                    $"chunks={fchunks.Count}, worst={fworst:N0} tris (cap {255 * 64:N0} as quads), sum={fsum:N0}/19,838");

                // ---- PACK MESH FOR THE GAME (2026-12-24, QuadPairing.cs): the same faceted grid with the box ticked.
                //      The pieces are rebuilt by the bake (copies merged, triangles re-ordered) before the SDK reads them:
                //      no triangle may be lost, the SDK must not count more quads than without the box, and its count
                //      of every piece must be the one the port of its pass gives for the mesh that was saved. ----
                var plainQuads = UniversalBaker.BakedQuadCounts(AssetDatabase.LoadAssetAtPath<UnityEngine.Object>("Assets/Resources/" + c.resourceName + "_Skeleton.asset"));
                var cp = Cfg("packfacet", grid2); cp.multiMesh = true; cp.normals = NormalsMode.Faceted; cp.packMesh = true;
                var mp = Bake(cp, used, out var rp);
                var pchunks = new List<Mesh>();
                if (mp != null) pchunks.Add(mp);
                for (char ch = 'B'; ch <= 'H'; ch++)
                {
                    var mc = AssetDatabase.LoadAssetAtPath<Mesh>("Assets/Resources/" + cp.resourceName + "_ModelMesh_" + ch + ".asset");
                    if (mc != null) pchunks.Add(mc);
                }
                var packedSkeleton = AssetDatabase.LoadAssetAtPath<UnityEngine.Object>("Assets/Resources/" + cp.resourceName + "_Skeleton.asset");
                var packedQuads = UniversalBaker.BakedQuadCounts(packedSkeleton);
                int psum = 0, pverts = 0, fverts = 0, ported = 0; long before = 0, after = 0;
                foreach (var x in fchunks) fverts += x.vertexCount;
                foreach (var q in plainQuads.Values) before += q;
                foreach (var q in packedQuads.Values) after += q;
                foreach (var x in pchunks)
                {
                    psum += x.triangles.Length / 3; pverts += x.vertexCount;
                    if (packedQuads.TryGetValue(x.name, out int sdk) && sdk == QuadPairing.GameQuads(x.vertexCount, x.triangles)) ported++;
                }
                // rp.packedPieces: the pack examined every piece, and the bake held each to the SDK's count (it fails otherwise) -
                // without it this row passed with the pack step removed (review of PR #403)
                Check(res, ref pass, ref fail, "packed bake keeps every triangle, the SDK counts no more quads, and every piece was examined",
                    rp.ok && rp.packedPieces == pchunks.Count && pchunks.Count == fchunks.Count && psum == 19838 && plainQuads.Count == fchunks.Count && packedQuads.Count == pchunks.Count && after > 0 && after <= before && pverts <= fverts,
                    $"pieces={pchunks.Count}/{fchunks.Count} (examined {rp.packedPieces}), tris={psum:N0}/19,838, SDK quads {before:N0} -> {after:N0}, verts {fverts:N0} -> {pverts:N0}" + (rp.ok ? "" : " (" + rp.error + ")"));
                Check(res, ref pass, ref fail, "the SDK's quad count of every packed piece is the port's (QuadPairing.GameQuads)",
                    pchunks.Count > 0 && ported == pchunks.Count, $"{ported} of {pchunks.Count} piece(s) agree");
                var indices = mp != null ? QuadPairing.GameQuadList(mp.vertexCount, mp.triangles) : Array.Empty<int>();
                string mismatch = null;
                if (indices.Length >= 4)
                {
                    int first = indices[0];
                    indices[0] = indices[1];
                    indices[1] = first;
                    mismatch = UniversalBaker.CheckPackedQuads(packedSkeleton, cp.resourceName, new Dictionary<string, int[]> { { mp.name, indices } });
                }
                Check(res, ref pass, ref fail, "quad verification rejects different indices with the same count",
                    rp.ok && mismatch != null && mismatch.Contains("quad indices could not be verified"), mismatch ?? "the mismatch was not detected");
            }

            // ---- PACK MESH FOR THE GAME, the Unity half on meshes whose gain is CERTAIN (review of PR #403: the grid
            //      above gains only if Unity's recalculated normals and tangents happen to be bit-equal). Four meshes
            //      built here, every attribute set by hand:
            //        A - four flat cells, every triangle on three vertices of its own: all copies -> 24 vertices become
            //            10 and 8 lone triangles become 4 quads (the REBUILD branch: a new Mesh replaces the old one);
            //        B - a welded strip stored B, C, A, D: 3 quads become 2 (the ORDER branch: the same Mesh object);
            //        C - mesh A with vertex colours: a channel the rebuild does not copy, so nothing is merged;
            //        D - mesh A with ONE stored corner whose UV has another V (what the atlas fold writes on a tile
            //            edge): that vertex is no copy, 24 vertices become 11 and the quads stay 4.
            //      THE VALUES ARE COMPARED, NOT THE LENGTHS (ninth review, 2026-12-26: every vertex had the same normal,
            //      tangent and weight, the UV followed the position, and only array lengths were checked - a rebuild
            //      that copied the UV of the wrong vertex passed). Each of the ten places now has a normal, a tangent, a
            //      UV and bone weights of its own, and Corners compares every one of them corner by corner.
            //      Tests/PackMeshRulesTests.cs runs the same two meshes through the pure half (10 and 11 vertices). ----
            {
                Mesh Cells(string n, bool colours, bool fold = false)
                {
                    var pv = new List<Vector3>(); var pt = new List<int>();
                    for (int x = 0; x < 4; x++)
                        foreach (var corner in new[] { new Vector3(x, 0, 0), new Vector3(x + 1, 0, 0), new Vector3(x, 1, 0), new Vector3(x, 1, 0), new Vector3(x + 1, 0, 0), new Vector3(x + 1, 1, 0) })
                        { pt.Add(pv.Count); pv.Add(corner); }
                    var mesh = new Mesh { name = n };
                    mesh.SetVertices(pv);
                    // every number is a small binary fraction (exact as a float), and two stored corners in one place get the same ones
                    mesh.SetNormals(pv.Select(p => new Vector3(p.y * 0.5f, p.x * 0.125f, 1f)).ToList());
                    mesh.SetTangents(pv.Select(p => new Vector4(1f, p.x * 0.0625f, p.y * 0.25f, (int)p.x % 2 == 0 ? 1f : -1f)).ToList());
                    var uvs = pv.Select(p => new Vector2((int)p.x * 3 % 5 * 0.125f, p.y * 0.5f + p.x * 0.03125f)).ToList();
                    if (fold) uvs[6] = new Vector2(uvs[6].x, uvs[6].y + 0.25f);   // the first corner of the second cell, at (1,0,0): the same place as vertices 1 and 4, another V
                    mesh.SetUVs(0, uvs);
                    mesh.boneWeights = pv.Select(p => new BoneWeight { weight0 = 1f - p.x * 0.0625f, weight1 = p.x * 0.0625f, boneIndex0 = (int)p.y, boneIndex1 = p.x > 0f ? 1 - (int)p.y : 0 }).ToArray();
                    mesh.bindposes = new[] { Matrix4x4.identity, Matrix4x4.identity };
                    if (colours) mesh.SetColors(pv.Select(_ => Color.white).ToList());
                    mesh.SetTriangles(pt, 0);
                    return mesh;
                }
                string Corners(Mesh mesh)   // the triangles by EVERY attribute of their corners (position, normal, UV, tangent, bone weights), whatever their order
                {
                    var vs = mesh.vertices; var ts = mesh.triangles; var rows = new List<string>();
                    var ns = mesh.normals; var us = mesh.uv; var tg = mesh.tangents; var ws = mesh.boneWeights;
                    string At(int i) => vs[i].ToString("F3")
                        + (ns.Length == vs.Length ? "n" + ns[i].ToString("F4") : "")
                        + (us.Length == vs.Length ? "u" + us[i].ToString("F5") : "")
                        + (tg.Length == vs.Length ? "t" + tg[i].ToString("F4") : "")
                        + (ws.Length == vs.Length ? $"w{ws[i].weight0:F4}/{ws[i].weight1:F4}/{ws[i].weight2:F4}/{ws[i].weight3:F4}b{ws[i].boneIndex0}/{ws[i].boneIndex1}/{ws[i].boneIndex2}/{ws[i].boneIndex3}" : "");
                    for (int i = 0; i + 2 < ts.Length; i += 3)
                    {
                        var c = new[] { At(ts[i]), At(ts[i + 1]), At(ts[i + 2]) };
                        int low = Array.IndexOf(c, c.OrderBy(q => q, StringComparer.Ordinal).First());
                        rows.Add(c[low] + c[(low + 1) % 3] + c[(low + 2) % 3]);
                    }
                    rows.Sort(StringComparer.Ordinal);
                    return string.Join("|", rows);
                }
                string pn = Prefix + "packmesh";
                var a = Cells(pn + "_ModelMesh", false);
                var b = new Mesh { name = pn + "_ModelMesh_B" };
                b.SetVertices(new List<Vector3> { new Vector3(0, 0, 0), new Vector3(1, 0, 0), new Vector3(0, 1, 0), new Vector3(1, 1, 0), new Vector3(0, 2, 0), new Vector3(1, 2, 0) });
                b.SetTriangles(new[] { 2, 1, 3,  2, 3, 4,  0, 1, 2,  4, 3, 5 }, 0);
                var cMesh = Cells(pn + "_ModelMesh_C", true);
                var dMesh = Cells(pn + "_ModelMesh_D", false, fold: true);
                string aCorners = Corners(a), bCorners = Corners(b), dCorners = Corners(dMesh);
                var list = new List<Mesh> { a, b, cMesh, dMesh };
                var predicted = UniversalBaker.PackForGame(list, list.Count, pn);
                var a2 = list[0];
                // Corners(a2) == aCorners holds the VALUES of all five attributes at every corner of every triangle; the lengths say the channels came along at all
                bool rebuilt = !ReferenceEquals(a2, a) && a == null && a2.name == pn + "_ModelMesh" && a2.vertexCount == 10 && a2.triangles.Length == 24
                    && QuadPairing.GameQuads(a2.vertexCount, a2.triangles) == 4 && Corners(a2) == aCorners
                    && a2.bindposes.Length == 2 && a2.boneWeights.Length == 10
                    && a2.normals.Length == 10 && a2.tangents.Length == 10 && a2.uv.Length == 10;
                Check(res, ref pass, ref fail, "pack rebuilds a mesh of copied vertices: 24 -> 10 vertices, 8 -> 4 quads, every attribute and triangle kept",
                    rebuilt, $"new object={!ReferenceEquals(a2, a)}, old destroyed={a == null}, name='{a2.name}', verts={a2.vertexCount}, quads={QuadPairing.GameQuads(a2.vertexCount, a2.triangles)}, " +
                             $"triangles and attributes kept={Corners(a2) == aCorners}, bindposes={a2.bindposes.Length}, boneWeights={a2.boneWeights.Length}");
                var d2 = list[3];
                bool apart = !ReferenceEquals(d2, dMesh) && d2.vertexCount == 11 && d2.triangles.Length == 24
                    && QuadPairing.GameQuads(d2.vertexCount, d2.triangles) == 4 && Corners(d2) == dCorners;
                Check(res, ref pass, ref fail, "pack keeps two vertices in one place apart when only the V of their UV differs: 24 -> 11 vertices, 8 -> 4 quads, every attribute kept",
                    apart, $"new object={!ReferenceEquals(d2, dMesh)}, verts={d2.vertexCount}, quads={QuadPairing.GameQuads(d2.vertexCount, d2.triangles)}, triangles and attributes kept={Corners(d2) == dCorners}");
                bool ordered = ReferenceEquals(list[1], b) && b != null && b.vertexCount == 6 && QuadPairing.GameQuads(6, b.triangles) == 2 && Corners(b) == bCorners;
                Check(res, ref pass, ref fail, "pack re-orders a welded mesh in place: 3 -> 2 quads, the same Mesh, the same triangles",
                    ordered, $"same object={ReferenceEquals(list[1], b)}, verts={(b != null ? b.vertexCount : -1)}, quads={(b != null ? QuadPairing.GameQuads(6, b.triangles) : -1)}");
                bool kept = ReferenceEquals(list[2], cMesh) && cMesh != null && cMesh.vertexCount == 24 && QuadPairing.GameQuads(24, cMesh.triangles) == 8 && cMesh.colors.Length == 24;
                Check(res, ref pass, ref fail, "pack merges nothing on a mesh with a channel it does not copy (vertex colours)",
                    kept, $"same object={ReferenceEquals(list[2], cMesh)}, verts={(cMesh != null ? cMesh.vertexCount : -1)}");
                bool said = predicted.Count == 4 && predicted.TryGetValue(pn + "_ModelMesh", out var qa) && qa.Length == 4 * 4
                    && predicted.TryGetValue(pn + "_ModelMesh_B", out var qb) && qb.Length == 2 * 4 && predicted.TryGetValue(pn + "_ModelMesh_C", out var qc) && qc.Length == 8 * 4
                    && predicted.TryGetValue(pn + "_ModelMesh_D", out var qd) && qd.Length == 4 * 4;
                Check(res, ref pass, ref fail, "pack predicts the SDK's count for every piece it examined, changed or not",
                    said, string.Join(", ", predicted.Select(kv => kv.Key.Substring(pn.Length) + "=" + kv.Value.Length / 4)));
                foreach (var made in list) if (made != null) UnityEngine.Object.DestroyImmediate(made);
            }

            // ---- THE BAKE'S REVISION (2026-12-26, ninth review): seven models were baked from an unmerged branch and a
            //      bake recorded only its date. ApplyBakeGuids - the one writer the Factory, the Animation Lab and the CLI
            //      share - now writes `bakedRev` beside `bakedUtc`: the full commit of the checkout this package is compiled
            //      from. Held here where the real pieces run: the stamp is a commit id (or empty), in a home checkout it is
            //      the commit the goldens' header names, the registry's JSON keeps it, and an entry written before the key
            //      still loads. The reading itself (GitStamp) is unit-tested on built folders. ----
            {
                var d = new ModelDef { resourceName = Prefix + "rev", bakedRev = "stale" };
                ModelFactoryWindow.ApplyBakeGuids(d, default(BakeConfig), default(BakeResult));
                string rev = d.bakedRev ?? "<null>", shortRev = BakeGoldenFiles.EditorStamp();
                bool wellFormed = rev == "" || GitStamp.FullId(rev) == rev;
                // what the bake itself goes by (HafPackageContext.BakedRev): the id read when this code was loaded, when
                // the checkout is still there - and NO id when it moved since (a commit that reloaded nothing: an empty
                // stamp is the honest one, and this row must not fail for it)
                bool atHead = HafPackageContext.LoadedRev.StartsWith(shortRev, StringComparison.Ordinal);
                bool named = HafPackageContext.RunningAsPackage || shortRev == "unknown" || (atHead ? rev == HafPackageContext.LoadedRev : rev == "");
                var back = JsonUtility.FromJson<ModelDef>(JsonUtility.ToJson(d));
                var old = JsonUtility.FromJson<ModelDef>("{\"resourceName\":\"Old\",\"bakedUtc\":\"2026-11-19T00:02:11Z\"}");
                Check(res, ref pass, ref fail, "a bake records the commit of the editor code beside its date, the registry's JSON keeps it, and an entry without the key loads",
                    wellFormed && named && !string.IsNullOrEmpty(d.bakedUtc) && back.bakedRev == rev && back.bakedUtc == d.bakedUtc
                        && old.bakedRev == "" && old.bakedUtc == "2026-11-19T00:02:11Z" && old.resourceName == "Old",
                    $"bakedRev='{rev}' (the goldens' stamp: '{shortRev}'), after the JSON round trip '{back.bakedRev}', an entry without the key '{old.bakedRev}'");
            }

            // ---- materialMode Multi on a 2-material model: packs an atlas, bake succeeds (packing detail covered by real models) ----
            {
                // Both source materials must actually reach the packed atlas (review 2026-09-14: `atlas != null` alone
                // passed a packer that dropped a material). Proven the way the .tga swatch row proves it — nearest-texel
                // colour distance to each source's flat albedo — not by atlas size, which the cap decides: Cfg() pins
                // atlasMaxDim = 512, under which a correct 2×512² bake is downscaled to 512² (second review of PR #50).
                // The cap is raised for this fixture so downscaling cannot blur the two colours together.
                var c = Cfg("multi", cube2); c.materialMode = MaterialMode.Multi; c.atlasMaxDim = 1024;
                var t = BakeAtlas(c, used);
                // WriteAlbedo paints tint × (0.3..0.8) by row, so the target is each tint at the MID row (b = 0.55): a texel
                // of exactly that colour exists in each source. The two are far apart on the channel each lacks (matA's
                // blue ≤ 41, matB's red ≤ 62), so one material's gradient cannot satisfy the other's target within 40.
                var matA = new Color32(140, 77, 28, 255);    // (1, 0.55, 0.2) × 0.55
                var matB = new Color32(42, 70, 140, 255);    // (0.3, 0.5, 1) × 0.55
                if (t == null) Check(res, ref pass, ref fail, "materialMode=Multi packs BOTH materials into the atlas", false, "no atlas");
                else if (TryNearestColour(t, matA, out float dA) && TryNearestColour(t, matB, out float dB2))
                    Check(res, ref pass, ref fail, "materialMode=Multi packs BOTH materials into the atlas",
                        dA <= 40f && dB2 <= 40f, $"atlas {t.width}x{t.height}; nearest-texel Δ matA={dA:0}, matB={dB2:0} (tolerance 40)");
                else { Skip(res, "materialMode=Multi packs BOTH materials", "baked atlas not CPU-readable"); skip++; }
            }

            // Two material slots with byte-identical albedos. Height UVs sample the whole layout.
            {
                string twin = WriteCube(tmp, "cube_shared_albedo", true);
                string twinDir = Path.GetDirectoryName(twin);
                File.Copy(Path.Combine(twinDir, "cube_shared_albedoA_albedo.png"), Path.Combine(twinDir, "cube_shared_albedoB_albedo.png"), true);
                var c = Cfg("shared_albedo", twin); c.materialMode = MaterialMode.Multi; c.atlasMaxDim = 1024;
                var t = BakeAtlas(c, used);
                Check(res, ref pass, ref fail, "two materials with the same picture share one atlas cell",
                    t != null && t.width == 512 && t.height == 512,
                    t == null ? "no atlas" : $"atlas {t.width}x{t.height}");

                c.resourceName = Prefix + "shared_albedo_height_uv";
                c.heightUV = true;
                var full = BakeAtlas(c, used);
                Check(res, ref pass, ref fail, "height UVs retain both atlas cells for the same picture",
                    full != null && full.width == 1024 && full.height == 1024,
                    full == null ? "no atlas" : $"atlas {full.width}x{full.height}");
            }

            // ---- Full-size pictures (2026-12-19, TexturePageRules.cs): two materials with a large picture each. Without the
            //      box both share one atlas, each at half its size; with it each is a texture of its own at its own size,
            //      and the faces that use the second are a draw piece of their own, shown with that texture. ----
            {
                string paged = WriteCube(tmp, "cube_pages", true);
                string pagedDir = Path.GetDirectoryName(paged);
                WriteAlbedo(Path.Combine(pagedDir, "cube_pagesA_albedo.png"), new Color(1f, 0.55f, 0.2f), TexturePageRules.MinPictureSide);
                WriteAlbedo(Path.Combine(pagedDir, "cube_pagesB_albedo.png"), new Color(0.3f, 0.5f, 1f), TexturePageRules.MinPictureSide);
                var c = Cfg("pages", paged); c.materialMode = MaterialMode.Multi; c.atlasMaxDim = 1024; c.texturePages = true;
                Bake(c, used, out BakeResult paged0);
                string rn = c.resourceName;
                var slot0 = AssetDatabase.LoadAssetAtPath<Texture2D>("Assets/Resources/" + TexturePageRules.TextureName(rn, 0) + ".asset");
                var slot1 = AssetDatabase.LoadAssetAtPath<Texture2D>("Assets/Resources/" + TexturePageRules.TextureName(rn, 1) + ".asset");
                var piece1 = AssetDatabase.LoadAssetAtPath<Mesh>("Assets/Resources/" + rn + "_ModelMesh" + TexturePageRules.MeshTag(1) + ".asset");
                var pagedPrefab = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Resources/" + rn + "_Model.prefab");
                var shown = pagedPrefab != null && piece1 != null ? pagedPrefab.GetComponentsInChildren<SkinnedMeshRenderer>(true).FirstOrDefault(s => s.sharedMesh == piece1) : null;
                var pictureA = new Color32(140, 77, 28, 255);    // the two materials' mid rows, as in the Multi row above
                var pictureB = new Color32(42, 70, 140, 255);
                bool whole = slot0 != null && slot1 != null && slot0.width == 1024 && slot0.height == 1024 && slot1.width == 1024 && slot1.height == 1024;
                var piece0 = AssetDatabase.LoadAssetAtPath<Mesh>("Assets/Resources/" + rn + "_ModelMesh.asset");
                bool coversImage = CoversPicture(piece0) && CoversPicture(piece1);
                bool ownMaterial = shown != null && shown.sharedMaterial != null && shown.sharedMaterial.mainTexture == slot1;
                bool named = paged0.ok && paged0.pageAtlasGuids != null && paged0.pageAtlasGuids.Length == 1;
                // each texture is ONE picture: its own colour is in it, the other's is not
                float a0 = 999f, b0 = 999f, a1 = 999f, b1 = 999f;
                bool read = whole && TryNearestColour(slot0, pictureA, out a0) && TryNearestColour(slot0, pictureB, out b0) && TryNearestColour(slot1, pictureA, out a1) && TryNearestColour(slot1, pictureB, out b1);
                bool expectedColours = !read || (a0 <= 40f && b0 > 40f && b1 <= 40f && a1 > 40f);
                Check(res, ref pass, ref fail, "Full-size pictures: each picture is a texture of its own, shown by its own draw piece",
                    named && whole && coversImage && ownMaterial && expectedColours,
                    !paged0.ok ? "bake failed: " + paged0.error
                    : $"pictures named {paged0.pageAtlasGuids?.Length ?? 0}; slot 0 {(slot0 != null ? slot0.width + "x" + slot0.height : "missing")}, slot 1 {(slot1 != null ? slot1.width + "x" + slot1.height : "missing")}; " +
                      $"both pieces span their picture {coversImage}, slot 1 on its own material {ownMaterial}; " +
                      (read ? $"nearest-texel Δ slot 0 A={a0:0} B={b0:0}, slot 1 A={a1:0} B={b1:0}" : "colour sampling unavailable"));
            }

            // ---- flat-colour .tga swatches (0.5.2): glbconv writes untextured materials as 8x8 TGAs, which
            //      Texture2D.LoadImage cannot decode — before the shared decoder they baked as Unity's red
            //      placeholder (animated path) or the grey tile (static). Assert both swatch COLOURS actually
            //      reach the packed atlas: a decode failure makes both distances huge and this fails loudly. ----
            {
                var c = Cfg("flat", cube3); c.materialMode = MaterialMode.Multi;
                var t = BakeAtlas(c, used);
                if (t == null) { Check(res, ref pass, ref fail, "flat-swatch (.tga) 2-material model bakes", false, "no atlas"); }
                else if (TryNearestColour(t, SwatchGreen, out float dG) && TryNearestColour(t, SwatchBlue, out float dB))
                    Check(res, ref pass, ref fail, "flat .tga swatch colours reach the atlas (TGA decode + pack)",
                        dG <= 40f && dB <= 40f, $"nearest-texel Δ green={dG:0}, blue={dB:0} (tolerance 40; red placeholder / grey tile = decode failed)");
                else { Skip(res, "flat .tga swatches", "baked atlas not CPU-readable"); skip++; }
            }

            // ---- A PICTURE ONE PART REPEATS AND ANOTHER DOES NOT (2026-12-29, AtlasTileRules.cs; the Sd.Kfz. 251
            //      half-track, whose wheels drew pieces of other wheels' pictures): one material, one picture of four
            //      colour bands. A band-shaped part runs 1.85 tiles along V (so the material is TILED), a second part
            //      lies inside one tile, on the green band. The tiled cell must hold the picture's own range: the bake
            //      that put round(1.85) = 2 whole repeats in the cell drew the second part blue. Read from the shipped
            //      mesh and atlas: the texel under each part, against the band it was mapped on. Every place read is
            //      the middle of a colour band, so the row tells a shift of more than an eighth of the picture, not a
            //      texel. Once with the run along V (the half-track's), once along U (the cell's columns), and once
            //      with a 64 px picture: too small for two repeats of 48 px, it used to be spread once over the run. ----
            foreach (var (alongU, side) in new[] { (false, 256), (true, 256), (false, 64) })
            {
                string tag = (alongU ? "tiledpartu" : "tiledpartv") + (side < 96 ? "small" : "");
                string sheet = WriteTiledSheet(tmp, tag, alongU, side);
                string surfaceDir = Path.Combine(Path.GetDirectoryName(sheet), "Textures");
                Directory.CreateDirectory(surfaceDir);
                WriteBandPicture(Path.Combine(surfaceDir, "bands_Normal.png"), TiledNormalBands, alongU, 128);
                WriteBandPicture(Path.Combine(surfaceDir, "bands_Roughness.png"), TiledRoughBands, alongU, 128);
                var c = Cfg(tag, sheet); c.materialMode = MaterialMode.Multi;
                var m = Bake(c, used, out var rSheet);
                string fixture = "(along " + (alongU ? "U" : "V") + (side < 96 ? ", a " + side + " px picture" : "") + ")";
                foreach (var (suffix, label, expected, tolerance) in new[]
                {
                    ("_Atlas", "a part reads its own place in a picture that another part repeats", TiledSheetBands, 60f),
                    ("_NormalAtlas", "the normal atlas follows the tiled albedo", TiledNormalAtlasBands, 30f),
                    ("_RoughAtlas", "the roughness atlas follows the tiled albedo", TiledRoughBands, 30f),
                })
                {
                    string row = label + " " + fixture;
                    var t = AssetDatabase.LoadAssetAtPath<Texture2D>("Assets/Resources/" + c.resourceName + suffix + ".asset");
                    if (m == null || t == null)
                    {
                        Check(res, ref pass, ref fail, row, false, "no mesh or no atlas (" + rSheet.error + ")");
                        continue;
                    }
                    string fault = TiledSheetFault(m, t, alongU, expected, tolerance, out bool readable);
                    if (!readable) { Skip(res, row, "baked atlas not CPU-readable"); skip++; }
                    else Check(res, ref pass, ref fail, row, fault == null,
                        fault ?? "the part inside one tile and five places along the 1.85-tile strip show their mapped bands");
                }
            }

            // ---- PARTS STACKED ON DIFFERENT TILES OF ONE PICTURE (2026-12-31, AtlasTileRules.FoldFaces; the Iowa's
            //      railings, whose wires went invisible): eight strips, each inside its own tile, over eight tiles of a
            //      128 px picture. That run is too long for a window; the bake used to squeeze it into two repeats, and
            //      most strips read another part of the picture. Every strip must show its own. ----
            foreach (bool alongU in new[] { false, true })
            {
                string tag = "stacked" + (alongU ? "u" : "v");
                string row = "parts stacked on different tiles of a picture each show their own place in it (along " + (alongU ? "U" : "V") + ")";
                var c = Cfg(tag, WriteStackedSheet(tmp, tag, alongU, 128)); c.materialMode = MaterialMode.Multi;
                var m = Bake(c, used, out var rStacked);
                var t = AssetDatabase.LoadAssetAtPath<Texture2D>("Assets/Resources/" + c.resourceName + "_Atlas.asset");
                if (m == null || t == null) { Check(res, ref pass, ref fail, row, false, "no mesh or no atlas (" + rStacked.error + ")"); continue; }
                string fault = StackedSheetFault(m, t, alongU, out bool readable);
                if (!readable) { Skip(res, row, "baked atlas not CPU-readable"); skip++; }
                else Check(res, ref pass, ref fail, row, fault == null, fault ?? "all eight strips preserve their mapped colours and cutout");
            }

            {
                const string tag = "stackedoutlier";
                var c = Cfg(tag, WriteStackedSheet(tmp, tag, false, 128, crossingOutlier: true));
                c.materialMode = MaterialMode.Multi;
                var m = Bake(c, used, out var rStacked);
                float ratio = float.NaN;
                if (m != null)
                {
                    float[] positions = StackedSheetPositions(m);
                    Vector2[] uv = m.uv;
                    float SpanV(float x)
                    {
                        var values = Enumerable.Range(0, uv.Length).Where(i => Mathf.Abs(positions[i] - x) < 0.6f)
                            .Select(i => uv[i].y).ToArray();
                        return values.Length < 4 ? float.NaN : values.Max() - values.Min();
                    }
                    ratio = SpanV(16f) / SpanV(0.5f);
                }
                float expected = (StackedStrips - 0.1f) / 0.9f;
                Check(res, ref pass, ref fail, "a face excluded from the UV span still prevents folding when it crosses a tile",
                    Mathf.Abs(ratio - expected) < 0.05f, m == null ? rStacked.error : $"crossing strip to ordinary strip UV span ratio {ratio:0.00}, expected {expected:0.00}");
            }

            // Both height-mapped bakes should pack the same images. The 64 px colour sheet had only one repeat
            // before windows were introduced, even with the tiled source UVs.
            {
                var tiled = Cfg("heighttiled", WriteTiledSheet(tmp, "heighttiled", false, 64));
                var control = Cfg("heightuntiled", WriteTiledSheet(tmp, "heightuntiled", false, 64, tiled: false));
                tiled.materialMode = control.materialMode = MaterialMode.Multi;
                tiled.heightUV = control.heightUV = true;
                var tiledAtlas = BakeAtlas(tiled, used);
                var controlAtlas = BakeAtlas(control, used);
                const string label = "height-based mapping keeps the atlas independent of short tiled source UVs";
                if (tiledAtlas == null || controlAtlas == null)
                    Check(res, ref pass, ref fail, label, false, "one of the bakes produced no atlas");
                else if (!tiledAtlas.isReadable || !controlAtlas.isReadable)
                { Skip(res, label, "baked atlas not CPU-readable"); skip++; }
                else
                {
                    bool equal = tiledAtlas.width == controlAtlas.width && tiledAtlas.height == controlAtlas.height
                        && tiledAtlas.GetPixels32().SequenceEqual(controlAtlas.GetPixels32());
                    Check(res, ref pass, ref fail, label, equal, equal ? "identical atlas pixels" : "the atlases differ");
                }
            }

            // Four transparent rows are over 1% in the source sheet but under 1% in its 1.85-tile window.
            {
                const string tag = "tiledcutout";
                string sheet = WriteTiledSheet(tmp, tag, false, 256);
                WriteBandPicture(Path.Combine(Path.GetDirectoryName(sheet), tag + "_bands.png"), TiledSheetBands, false, 256,
                    cutoutRows: (152, 156));
                var c = Cfg(tag, sheet); c.materialMode = MaterialMode.Multi;
                var t = BakeAtlas(c, used);
                Check(res, ref pass, ref fail, "a tiled cutout keeps its source alpha", t != null && t.format == TextureFormat.DXT5,
                    t != null ? "atlas format " + t.format : "no atlas");
            }

            // Tiny translucent materials can survive packing yet land entirely between the final alpha samples.
            // A real bake must keep the swatch's alpha by default and discard it when Solid atlas is ticked.
            {
                string cubeAlpha = WriteCube(tmp, "cubealpha", true);
                var swatch = new Texture2D(2, 2, TextureFormat.RGBA32, false);
                try
                {
                    swatch.SetPixels32(Enumerable.Repeat(new Color32(206, 87, 53, 120), 4).ToArray());
                    swatch.Apply();
                    File.WriteAllBytes(Path.Combine(Path.GetDirectoryName(cubeAlpha), "cubealphaB_albedo.png"), swatch.EncodeToPNG());
                }
                finally { UnityEngine.Object.DestroyImmediate(swatch); }

                var transparent = BakeAtlas(Cfg("atlas_alpha", cubeAlpha), used);
                Check(res, ref pass, ref fail, "A tiny translucent material keeps atlas alpha",
                    transparent != null && transparent.format == TextureFormat.DXT5,
                    transparent != null ? transparent.format.ToString() : "no atlas");
                var solid = Cfg("atlas_solid", cubeAlpha); solid.opaqueAlbedo = true;
                var opaque = BakeAtlas(solid, used);
                Check(res, ref pass, ref fail, "Solid atlas makes the same bake opaque",
                    opaque != null && opaque.format == TextureFormat.DXT1,
                    opaque != null ? opaque.format.ToString() : "no atlas");
            }

            // ---- albedoBrightness (best-effort pixel read): brighter atlas than baseline ----
            {
                var tB = BakeAtlas(Cfg("lum_base", cube1), used);
                var cb = Cfg("lum_bright", cube1); cb.albedoBrightness = 2f;
                var t2 = BakeAtlas(cb, used);
                if (TryMeanLuminance(tB, out float l0) && TryMeanLuminance(t2, out float l1))
                    Check(res, ref pass, ref fail, "albedoBrightness=2 brightens the atlas", l1 > l0 + 4f, $"mean lum {l0:0} -> {l1:0}");
                else { Skip(res, "albedoBrightness", "baked atlas not CPU-readable (DXT1)"); skip++; }
            }

            // ---- albedoSaturation=0 (best-effort): atlas is grayscale (r≈g≈b) ----
            {
                var c = Cfg("gray", cube1); c.albedoSaturation = 0f;
                var t = BakeAtlas(c, used);
                if (TryMaxChannelSpread(t, out float spread))
                    Check(res, ref pass, ref fail, "albedoSaturation=0 greyscales the atlas", spread < 24f, $"max channel spread {spread:0}");
                else { Skip(res, "albedoSaturation", "baked atlas not CPU-readable (DXT1)"); skip++; }
            }

            // ---- E5 rollback: a FAILED re-bake must RESTORE the previous baked assets, not lose them. Exercises the E5
            //      safety net end-to-end (its restore path is otherwise never hit at runtime). After a good bake, re-baking
            //      the SAME resource with a missing model file fails -> E5's BackupOutputs captured the good outputs, so
            //      RestoreOutputs deletes the outputs and copies the backups back. We assert the assets return with their
            //      ORIGINAL Unity GUIDs (the registry resolves by GUID) + mesh content — which also catches a non-atomic
            //      or GUID-losing restore (a broken restore leaves the asset missing or with a fresh GUID). ----
            {
                // The fixture is the TWO-material cube with a Textures/ normal map, so the good bake also packs the
                // surface atlases (_NormalAtlas trio) — the whitelist entries a critical review found missing from the
                // rollback (2026-09-02): a failed re-bake restored the old colour atlas beside the NEW normal atlas.
                // A cube1 fixture would leave those list entries forever untested.
                string texDir = Path.Combine(Path.GetDirectoryName(cube2), "Textures");
                Directory.CreateDirectory(texDir);
                WriteAlbedo(Path.Combine(texDir, "matA_Normal.png"), new Color(0.7f, 0.4f, 1f));
                var good = Cfg("e5", cube2); good.materialMode = MaterialMode.Multi;
                var m0 = Bake(good, used, out var r0);
                string skelPath = "Assets/Resources/" + good.resourceName + "_Skeleton.asset";
                string atlasPath = "Assets/Resources/" + good.resourceName + "_Atlas.asset";
                string normPath = "Assets/Resources/" + good.resourceName + "_NormalAtlas.asset";
                string skelGuid0 = AssetDatabase.AssetPathToGUID(skelPath);
                string atlasGuid0 = AssetDatabase.AssetPathToGUID(atlasPath);
                string normGuid0 = AssetDatabase.AssetPathToGUID(normPath);
                int verts0 = m0 != null ? m0.vertexCount : -1;
                if (m0 == null || string.IsNullOrEmpty(skelGuid0))
                    Check(res, ref pass, ref fail, "E5 rollback restores a failed re-bake", false, "setup bake produced no assets (" + r0.error + ")");
                else if (string.IsNullOrEmpty(normGuid0))
                    Check(res, ref pass, ref fail, "E5 rollback restores a failed re-bake", false, "setup bake packed no _NormalAtlas — the surface-atlas half of this test can't run (Textures/matA_Normal.png fixture broken?)");
                else
                {
                    // Force a deterministic failure of the SAME resource: a missing model file makes Build throw at the
                    // File.Copy in extraction -> ok:false, well after E5's BackupOutputs ran. Same resourceName => same
                    // output paths the good bake owns, so RestoreOutputs must bring them back.
                    var bad = Cfg("e5", cube2); bad.materialMode = MaterialMode.Multi; bad.modelFile = Path.Combine(tmp, "does_not_exist.obj");
                    var rBad = UniversalBaker.Build(bad);
                    var mR = AssetDatabase.LoadAssetAtPath<Mesh>("Assets/Resources/" + good.resourceName + "_ModelMesh.asset");
                    string skelGuid1 = AssetDatabase.AssetPathToGUID(skelPath);
                    string atlasGuid1 = AssetDatabase.AssetPathToGUID(atlasPath);
                    string normGuid1 = AssetDatabase.AssetPathToGUID(normPath);
                    bool restored = !rBad.ok && mR != null && mR.vertexCount == verts0
                                    && skelGuid1 == skelGuid0 && atlasGuid1 == atlasGuid0 && normGuid1 == normGuid0;
                    Check(res, ref pass, ref fail, "E5 rollback restores a failed re-bake (GUIDs + content, surface atlases incl.)", restored,
                        $"rebakeFailed={!rBad.ok}, verts {verts0}->{(mR != null ? mR.vertexCount : -1)}, skelGuidKept={skelGuid1 == skelGuid0}, atlasGuidKept={atlasGuid1 == atlasGuid0}, normalAtlasGuidKept={normGuid1 == normGuid0}");

                    // THE SPLIT PREFAB MUST BE SOMEWHERE ROLLBACK LOOKS (PR #71 review P2). The animated split writes
                    // <name>_Split.prefab and the baked Skeleton references it; the bake deletes it BEFORE the fallible
                    // split and skeleton steps. Written under FactorySource — as it first was — a failed re-bake
                    // restored the old skeleton with its source prefab GONE, and re-creating it later yields a guid the
                    // restored skeleton cannot resolve, while the rollback message claims everything is intact. This is
                    // a structural check, not a bake: it fails the moment the prefab moves out of Resources or the
                    // suffix leaves the whitelist. (A cube never splits, so no fixture here can reach it.)
                    string splitPath = UniversalBaker.SplitPrefabPath("e5probe");
                    bool splitInResources = splitPath.StartsWith("Assets/Resources/", StringComparison.Ordinal);
                    bool splitSuffixListed = UniversalBaker.OutputSuffixes.Any(s => splitPath.EndsWith(s, StringComparison.Ordinal));
                    Check(res, ref pass, ref fail, "the animated split's prefab is covered by the E5 rollback whitelist",
                        splitInResources && splitSuffixListed,
                        "path=" + splitPath + ", inResources=" + splitInResources + ", suffixListed=" + splitSuffixListed);

                }
            }
        }
        catch (OperationCanceledException) { res.Add("CANCELLED by the user — the fixtures above are complete, the rest did not run (not a failure)"); }
        catch (Exception e) { res.Add("FAIL: harness exception — " + e.Message); fail++; }
        finally
        {
            UniversalBaker.QuietDialogs = false;
            Cleanup(used);
            try { if (Directory.Exists(tmp)) Directory.Delete(tmp, true); } catch { }
            AssetDatabase.Refresh();
        }
        return Section();
    }

    // TIER 2 — the knobs a cube can't exercise: Blender-dependent (targetTris/stripParts) via generated high-poly / named
    // fixtures, and the ANIMATED pipeline via a real rigged model borrowed from the registry (SKIP if none on disk). Slower
    // (real Blender bakes) and fixture-dependent, so it's a separate row from the fast, self-contained Tier 1.
    public static BakeTestSection RunTier2Section()
    {
        var res = new List<string>(); int pass = 0, fail = 0, skip = 0;
        var used = new List<string>();
        string tmp = Path.Combine(Path.GetTempPath(), "haf_feattest2");
        BakeTestSection Section() => new BakeTestSection
        { title = "Features — Blender + animated", pass = pass, fail = fail, skip = skip, body = string.Join("\n", res) };
        if (!UniversalBaker.BlenderAvailable())
        {
            // Installed package: Blender absent is a missing prerequisite, not a broken pipeline — a clean
            // install must not go red for it. Home: the dev machine lost Blender, keep the loud FAIL.
            if (HafPackageContext.RunningAsPackage)
            { skip++; res.Add("SKIP: Blender was not found — targetTris / stripParts / animated need it. Install it or set EditorPrefs 'HAF.BlenderPath'; everything else bakes without it."); return Section(); }
            fail++; res.Add("FAIL: Blender not found — targetTris / stripParts / animated need it. Install it or set EditorPrefs 'HAF.BlenderPath'."); return Section();
        }
        try
        {
            UniversalBaker.QuietDialogs = true;   // same as Tier 1: fixture bakes must not raise modals
            if (Directory.Exists(tmp)) Directory.Delete(tmp, true);
            Directory.CreateDirectory(tmp);

            // ---- targetTris: Blender quadric-decimates a high-poly source toward the ceiling -> far fewer tris ----
            {
                string grid = WriteGrid(tmp, "grid", 50);   // 50x50 quads = 5000 tris, gently displaced
                var cf = Cfg("tt_full", grid); cf.targetTris = 0;
                var mf = Bake(cf, used, out _); int Tfull = mf != null ? mf.triangles.Length / 3 : -1;
                var cr = Cfg("tt_red", grid); cr.targetTris = 600;
                var mr = Bake(cr, used, out var rr); int Tred = mr != null ? mr.triangles.Length / 3 : -1;
                Check(res, ref pass, ref fail, "targetTris decimates via Blender",
                    mf != null && mr != null && Tfull > 2000 && Tred > 0 && Tred < Tfull / 2, $"{Tfull} -> {Tred} tris (target 600)");
            }

            // ---- stripParts: Blender removes the named object (+children) before baking -> less geometry ----
            {
                string two = WriteTwoObjects(tmp, "twoobj");
                var cf = Cfg("sp_full", two);
                var mf = Bake(cf, used, out _); int Tfull = mf != null ? mf.triangles.Length / 3 : -1;
                var cs = Cfg("sp_strip", two); cs.stripParts = "rotorpart";
                var ms = Bake(cs, used, out var rs); int Tstrip = ms != null ? ms.triangles.Length / 3 : -1;
                Check(res, ref pass, ref fail, "stripParts drops the named object",
                    mf != null && ms != null && Tstrip > 0 && Tstrip < Tfull * 0.75f, $"{Tfull} -> {Tstrip} tris after strip 'rotorpart'");
            }

            // ---- animated pipeline: borrow a real rigged model from the registry, bake via the ANIMATED path ----
            var animFx = ModelRegistry.Load().Where(m => m.animated && !string.IsNullOrEmpty(m.modelFile) && File.Exists(m.modelFile))
                                             .GroupBy(m => m.resourceName).Select(g => g.First()).Take(2).ToList();
            if (animFx.Count == 0) { Skip(res, "animated pipeline", "no animated registry model with an existing source file on disk"); skip++; }
            foreach (var fx in animFx)
            {
                // Route through ModelFactoryWindow.ConfigFor — the SAME config path the Bake button and the smoke
                // test use. The old hand-built BakeConfig silently dropped convertRig + rotationEuler (and
                // keepBlack/keepTexture), so a conversion-path model (the Combine soldier) was baked through the
                // LEGACY pipeline here — exercising a pipeline that model never ships on (review 2026-07-19).
                var clone = JsonUtility.FromJson<ModelDef>(JsonUtility.ToJson(fx));   // never mutate the real entry
                clone.resourceName = Prefix + "anim_" + San(fx.resourceName);
                var c = ModelFactoryWindow.ConfigFor(clone);
                used.Add(c.resourceName);
                var r = UniversalBaker.BuildAnimated(c);
                bool clipAsset = AssetDatabase.LoadAssetAtPath<UnityEngine.Object>("Assets/Resources/" + c.resourceName + "_Clips.asset") != null;
                bool ok = r.ok && !EmptyGuid(r.skeletonGuid) && !EmptyGuid(r.clipGuid) && clipAsset;
                Check(res, ref pass, ref fail, $"animated bake '{fx.resourceName}' -> skeleton + clip", ok,
                    ok ? $"skel {r.skeletonGuid}, clip {r.clipGuid}" : (r.ok ? "guids/clip asset missing" : r.error));
            }
        }
        catch (OperationCanceledException) { res.Add("CANCELLED by the user — the fixtures above are complete, the rest did not run (not a failure)"); }
        catch (Exception e) { res.Add("FAIL: harness exception — " + e.Message); fail++; }
        finally
        {
            UniversalBaker.QuietDialogs = false;
            Cleanup(used);
            try { if (Directory.Exists(tmp)) Directory.Delete(tmp, true); } catch { }
            AssetDatabase.Refresh();
        }
        return Section();
    }

    static bool EmptyGuid(string g) => string.IsNullOrEmpty(g) || g == "0,0,0,0";
    static string San(string s) { var sb = new StringBuilder(); foreach (var ch in s ?? "") sb.Append(char.IsLetterOrDigit(ch) || ch == '_' ? ch : '_'); return sb.ToString(); }

    // ---- bake helpers ----
    static BakeConfig Cfg(string tag, string obj) => new BakeConfig
    {
        resourceName = Prefix + tag, modelFile = obj, size = 5f, normals = NormalsMode.KeepModel, smoothingAngle = 20f,
        convertGrid = 0, materialMode = MaterialMode.Auto, atlasMaxDim = 512, albedoBrightness = 1f, albedoSaturation = 1f,
    };

    static Mesh Bake(BakeConfig c, List<string> used, out BakeResult r)
    {
        used.Add(c.resourceName);
        r = UniversalBaker.Build(c);
        return r.ok ? AssetDatabase.LoadAssetAtPath<Mesh>("Assets/Resources/" + c.resourceName + "_ModelMesh.asset") : null;
    }
    static Texture2D BakeAtlas(BakeConfig c, List<string> used)
    {
        used.Add(c.resourceName);
        var r = UniversalBaker.Build(c);
        return r.ok ? AssetDatabase.LoadAssetAtPath<Texture2D>("Assets/Resources/" + c.resourceName + "_Atlas.asset") : null;
    }

    static bool TryMeanLuminance(Texture2D t, out float lum)
    {
        lum = 0f;
        if (t == null) return false;
        try { var px = t.GetPixels32(); if (px.Length == 0) return false; double s = 0; foreach (var p in px) s += p.r * 0.299 + p.g * 0.587 + p.b * 0.114; lum = (float)(s / px.Length); return true; }
        catch { return false; }
    }
    static bool TryMaxChannelSpread(Texture2D t, out float spread)
    {
        spread = 0f;
        if (t == null) return false;
        try
        {
            var px = t.GetPixels32(); if (px.Length == 0) return false;
            int step = Mathf.Max(1, px.Length / 4096);   // sample up to ~4k px
            float mx = 0f;
            for (int i = 0; i < px.Length; i += step)
            { int hi = Mathf.Max(px[i].r, Mathf.Max(px[i].g, px[i].b)), lo = Mathf.Min(px[i].r, Mathf.Min(px[i].g, px[i].b)); mx = Mathf.Max(mx, hi - lo); }
            spread = mx; return true;
        }
        catch { return false; }
    }

    static void Check(List<string> res, ref int pass, ref int fail, string label, bool ok, string detail)
    {
        res.Add((ok ? "PASS" : "FAIL") + ": " + label + (string.IsNullOrEmpty(detail) ? "" : "  (" + detail + ")"));
        if (ok) pass++; else fail++;
    }
    static void Skip(List<string> res, string label, string why) => res.Add("SKIP: " + label + "  (" + why + ")");

    static void Cleanup(IEnumerable<string> names)
    {
        foreach (var n in names.Distinct())
        {
            // The baker's own whitelist, NOT a copy: this was the third hand-copy of the suffix list, and it had
            // drifted — Tier-2 borrows real state-driven registry models, whose _ClipsMove/_ClipsAttack/… outputs
            // this 7-item copy never deleted, stranding them in the SHIPPED Resources root.
            foreach (var s in UniversalBaker.OutputSuffixes)
                AssetDatabase.DeleteAsset("Assets/Resources/" + n + s);
            AssetDatabase.DeleteAsset("Assets/FactorySource/" + n);
        }
    }

    // The two flat-swatch fixture colours: far from Unity's red decode-failure placeholder and from the grey tile,
    // so a fixed swatch is unmistakable in the atlas and a broken one cannot pass by accident.
    static readonly Color32 SwatchGreen = new Color32(40, 200, 70, 255), SwatchBlue = new Color32(50, 90, 220, 255);

    // ---- synthetic model: a unit cube (single- or two-material) + a 512px vertical-gradient orange albedo.
    //      flatTga swaps the two-material albedos for glbconv-style 8x8 flat-colour TGA swatches (type-2
    //      uncompressed 32-bit, top-left origin) — the exact bytes an untextured GLB material produces, which
    //      Texture2D.LoadImage cannot decode. ----
    // Every triangle's geometric normal (Unity's clockwise-front convention: Cross(b−a, c−a) points out of a front
    // face) must point AWAY from the mesh centre — the property windingFix exists to restore. Returns how many face
    // inward, EXCLUDING triangles lying on the keel plane: windingFix measures "outward" from the ORIGIN with the
    // model raised so its keel sits at z=0 (by design — a hull's low side walls must point out, not down), and on
    // that plane dot(normal, a+b+c) is ~0, so a face lying exactly on it is decided by rounding. `keelPlane` counts
    // those separately so the row can say so instead of failing on a documented limitation.
    static int InwardFaces(Mesh m, out int keelPlane)
    {
        var v = m.vertices; var t = m.triangles; var c = m.bounds.center; int inward = 0; keelPlane = 0;
        float keelZ = m.bounds.min.z + 0.01f;
        for (int i = 0; i + 2 < t.Length; i += 3)
        {
            Vector3 a = v[t[i]], b = v[t[i + 1]], d = v[t[i + 2]];
            Vector3 cen = (a + b + d) / 3f;
            if (cen.z <= keelZ) { keelPlane++; continue; }
            Vector3 n = Vector3.Cross(b - a, d - a);
            if (Vector3.Dot(n, cen - c) < 0f) inward++;
        }
        return inward;
    }

    static (int outer, int inner) TopTwinFaces(Mesh mesh, float top)
    {
        var vertices = mesh.vertices;
        var triangles = mesh.triangles;
        int outer = 0, inner = 0;
        for (int i = 0; i < triangles.Length; i += 3)
        {
            var a = vertices[triangles[i]];
            var b = vertices[triangles[i + 1]];
            var c = vertices[triangles[i + 2]];
            bool At(float z) => Mathf.Abs(a.z - z) < 1e-5f && Mathf.Abs(b.z - z) < 1e-5f && Mathf.Abs(c.z - z) < 1e-5f;
            float direction = Vector3.Cross(b - a, c - a).z;
            if (direction > 0 && At(top)) outer++;
            if (direction < 0 && At(top - CoincidentTwinGap.Gap)) inner++;
        }
        return (outer, inner);
    }

    // THE CUBE WAS INSIDE-OUT (found 2026-09-14 by the first winding row that asserted anything): every face of the
    // fixture as first written was wound inward under Unity's clockwise-front convention, and no row had ever looked
    // at facing, so it passed for months. Now the cube is wound OUTWARD by default; `insideOut` emits every face
    // reversed — the CAD-mesh shape windingFix exists for, and the only fixture on which its row can fail.
    static bool CoversPicture(Mesh piece)
    {
        if (piece == null) return false;
        Vector2[] uv = piece.uv;
        const float slack = 0.001f;
        return uv.Length > 0 && uv.All(p => p.x >= -slack && p.x <= 1f + slack && p.y >= -slack && p.y <= 1f + slack)
            && uv.Min(p => p.x) <= slack && uv.Max(p => p.x) >= 1f - slack
            && uv.Min(p => p.y) <= slack && uv.Max(p => p.y) >= 1f - slack;
    }

    static string WriteCube(string dir, string name, bool twoMats, bool flatTga = false, bool insideOut = false, bool twins = false)
    {
        var d = Path.Combine(dir, name);
        Directory.CreateDirectory(d);
        var sb = new StringBuilder();
        sb.AppendLine("mtllib " + name + ".mtl");
        float[,] v = { { -0.5f, -0.5f, -0.5f }, { 0.5f, -0.5f, -0.5f }, { 0.5f, 0.5f, -0.5f }, { -0.5f, 0.5f, -0.5f },
                       { -0.5f, -0.5f, 0.5f }, { 0.5f, -0.5f, 0.5f }, { 0.5f, 0.5f, 0.5f }, { -0.5f, 0.5f, 0.5f } };
        // INVARIANT culture (caught by the headless lane's FIRST run, 2026-09-08, on a Dutch-locale machine):
        // interpolated floats format with the CURRENT culture, so "v -0,5 -0,5 -0,5" reached the OBJ and
        // Unity's importer refused the whole file — every Tier-1 bake saw 0 vertices.
        var objInv = System.Globalization.CultureInfo.InvariantCulture;
        for (int i = 0; i < 8; i++) sb.AppendLine(string.Format(objInv, "v {0} {1} {2}", v[i, 0], v[i, 1], v[i, 2]));
        sb.AppendLine("vt 0 0"); sb.AppendLine("vt 1 0"); sb.AppendLine("vt 1 1"); sb.AppendLine("vt 0 1");
        int[][] faces = {
            new[]{1,2,3,4}, new[]{5,8,7,6}, new[]{1,4,8,5},   // group A (3 quads)
            new[]{2,6,7,3}, new[]{1,5,6,2}, new[]{4,3,7,8},   // group B (3 quads)
        };
        void Emit(int from, int to, bool reverse = false)
        {
            for (int f = from; f < to; f++)
            {
                var q = faces[f];
                if (insideOut != reverse)
                {   // the original emission order — inward under Unity's convention (see the note above WriteCube)
                    sb.AppendLine($"f {q[0]}/1 {q[1]}/2 {q[2]}/3");
                    sb.AppendLine($"f {q[0]}/1 {q[2]}/3 {q[3]}/4");
                    continue;
                }
                sb.AppendLine($"f {q[2]}/3 {q[1]}/2 {q[0]}/1");
                sb.AppendLine($"f {q[3]}/4 {q[2]}/3 {q[0]}/1");
            }
        }
        var mtl = new StringBuilder();
        if (twoMats)
        {
            sb.AppendLine("usemtl matA"); Emit(0, 3); if (twins) Emit(0, 3, reverse: true);
            sb.AppendLine("usemtl matB"); Emit(3, 6); if (twins) Emit(3, 6, reverse: true);
            string ext = flatTga ? "_albedo.tga" : "_albedo.png";
            mtl.AppendLine("newmtl matA"); mtl.AppendLine("map_Kd " + name + "A" + ext);
            mtl.AppendLine("newmtl matB"); mtl.AppendLine("map_Kd " + name + "B" + ext);
            if (flatTga)
            {
                WriteSwatchTga(Path.Combine(d, name + "A" + ext), SwatchGreen);
                WriteSwatchTga(Path.Combine(d, name + "B" + ext), SwatchBlue);
            }
            else
            {
                WriteAlbedo(Path.Combine(d, name + "A" + ext), new Color(1f, 0.55f, 0.2f));
                WriteAlbedo(Path.Combine(d, name + "B" + ext), new Color(0.3f, 0.5f, 1f));
            }
        }
        else
        {
            sb.AppendLine("usemtl mat"); Emit(0, 6); if (twins) Emit(0, 6, reverse: true);
            mtl.AppendLine("newmtl mat"); mtl.AppendLine("map_Kd " + name + "_albedo.png");
            WriteAlbedo(Path.Combine(d, name + "_albedo.png"), new Color(1f, 0.55f, 0.2f));
        }
        File.WriteAllText(Path.Combine(d, name + ".obj"), sb.ToString());
        File.WriteAllText(Path.Combine(d, name + ".mtl"), mtl.ToString());
        return Path.Combine(d, name + ".obj");
    }

    // The tiled-sheet fixture (see its row): three upright rectangles side by side along X, at 0, 2 and 6 (the uneven
    // spacing tells the reading which end is which, should a bake mirror the model).
    //   INSIDE (x 0..1, 0.25 high): material `bands`, U 0.6..0.9, V 0.30..0.45 - inside one tile, on band 1 (green);
    //   BAND   (x 2..3, 3 high):    material `bands`, U 0.1..0.2, V -0.30..1.55 - 1.85 tiles;
    //   OTHER  (x 6..7, 1 high):    a second material, so the bake packs an atlas.
    // The bands picture: four bands along V, a quarter of the picture each (TiledSheetBands, from V = 0 up).
    // `alongU`: the same with U and V changed over (the run and the picture's bands along U).
    // Neither material's name is part of the other picture's file name (the albedo lookup falls back on names).
    static readonly Color32[] TiledSheetBands = { new Color32(200, 40, 40, 255), new Color32(40, 200, 70, 255), new Color32(50, 90, 220, 255), new Color32(220, 200, 40, 255) };
    static readonly Color32[] TiledNormalBands = { new Color32(255, 0, 255, 255), new Color32(0, 255, 255, 255), new Color32(0, 0, 255, 255), new Color32(255, 255, 255, 255) };
    // The exported RGB normal atlas has 35% of the source's relief strength.
    static readonly Color32[] TiledNormalAtlasBands = { new Color32(172, 83, 255, 255), new Color32(83, 172, 255, 255), new Color32(83, 83, 255, 255), new Color32(172, 172, 255, 255) };
    static readonly Color32[] TiledRoughBands = { new Color32(24, 24, 24, 255), new Color32(96, 96, 96, 255), new Color32(168, 168, 168, 255), new Color32(240, 240, 240, 255) };
    const float TiledSheetV0 = -0.30f, TiledSheetV1 = 1.55f, TiledSheetInsideV = 0.375f;

    static string WriteTiledSheet(string dir, string name, bool alongU, int side, bool tiled = true)
    {
        var d = Path.Combine(dir, name); Directory.CreateDirectory(d);
        var inv = System.Globalization.CultureInfo.InvariantCulture;
        var sb = new StringBuilder();
        sb.AppendLine("mtllib " + name + ".mtl");
        void Rect(float x, float height, float u0, float u1, float v0, float v1)
        {
            sb.AppendLine(string.Format(inv, "v {0} 0 0", x)); sb.AppendLine(string.Format(inv, "v {0} 0 0", x + 1f));
            sb.AppendLine(string.Format(inv, "v {0} {1} 0", x + 1f, height)); sb.AppendLine(string.Format(inv, "v {0} {1} 0", x, height));
            void Vt(float u, float v) => sb.AppendLine(alongU ? string.Format(inv, "vt {0} {1}", v, u) : string.Format(inv, "vt {0} {1}", u, v));
            Vt(u0, v0); Vt(u1, v0); Vt(u1, v1); Vt(u0, v1);
        }
        Rect(0f, 0.25f, 0.6f, 0.9f, 0.30f, 0.45f);
        Rect(2f, 3f, 0.1f, 0.2f, tiled ? TiledSheetV0 : 0f, tiled ? TiledSheetV1 : 1f);
        Rect(6f, 1f, 0f, 1f, 0f, 1f);
        void Faces(int first) { sb.AppendLine($"f {first}/{first} {first + 1}/{first + 1} {first + 2}/{first + 2}"); sb.AppendLine($"f {first}/{first} {first + 2}/{first + 2} {first + 3}/{first + 3}"); }
        sb.AppendLine("usemtl bands"); Faces(1); Faces(5);
        sb.AppendLine("usemtl plain"); Faces(9);
        File.WriteAllText(Path.Combine(d, name + ".obj"), sb.ToString());
        var mtl = new StringBuilder();
        mtl.AppendLine("newmtl bands"); mtl.AppendLine("map_Kd " + name + "_bands.png");
        mtl.AppendLine("newmtl plain"); mtl.AppendLine("map_Kd " + name + "_plain.png");
        File.WriteAllText(Path.Combine(d, name + ".mtl"), mtl.ToString());
        WriteBandPicture(Path.Combine(d, name + "_bands.png"), TiledSheetBands, alongU, side);
        WriteAlbedo(Path.Combine(d, name + "_plain.png"), new Color(0.6f, 0.6f, 0.62f), side);
        return Path.Combine(d, name + ".obj");
    }

    // The stacked-sheet fixture (see its row): eight unit squares at x 0, 2 .. 14, material `bands`, square k mapped from
    // 0.05 to 0.95 of tile k - 7 along the bands; and a second material at x 20, so the bake packs an atlas and the
    // reading can tell a mirrored model.
    const int StackedStrips = 8;
    static readonly Color32[] StackedSheetBands = TiledSheetBands.Select((c, i) =>
        new Color32(c.r, c.g, c.b, (byte)(i == 1 || i == 2 ? 255 : 0))).ToArray();

    static string WriteStackedSheet(string dir, string name, bool alongU, int side, bool crossingOutlier = false)
    {
        var d = Path.Combine(dir, name); Directory.CreateDirectory(d);
        var inv = System.Globalization.CultureInfo.InvariantCulture;
        var sb = new StringBuilder();
        sb.AppendLine("mtllib " + name + ".mtl");
        void Square(float x, float from, float to, float size = 1f)
        {
            foreach (var (dx, dy) in new[] { (0f, 0f), (1f, 0f), (1f, 1f), (0f, 1f) })
            {
                float across = dx == 0f ? 0.1f : 0.9f, along = dy == 0f ? from : to;
                sb.AppendLine(string.Format(inv, "v {0} {1} 0", x + dx * size, dy * size));
                sb.AppendLine(string.Format(inv, "vt {0} {1}", alongU ? along : across, alongU ? across : along));
            }
        }
        for (int k = 0; k < StackedStrips; k++) Square(2f * k, k - 7 + 0.05f, k - 7 + 0.95f);
        // The small strip exceeds the span estimator's stretch threshold. The bake still renders it.
        if (crossingOutlier) Square(16f, -8f, 2f, 0.05f);
        Square(20f, 0f, 1f);
        void Faces(int first) { sb.AppendLine($"f {first}/{first} {first + 1}/{first + 1} {first + 2}/{first + 2}"); sb.AppendLine($"f {first}/{first} {first + 2}/{first + 2} {first + 3}/{first + 3}"); }
        sb.AppendLine("usemtl bands"); for (int k = 0; k < StackedStrips; k++) Faces(4 * k + 1);
        int next = 4 * StackedStrips + 1;
        if (crossingOutlier) { Faces(next); next += 4; }
        sb.AppendLine("usemtl plain"); Faces(next);
        File.WriteAllText(Path.Combine(d, name + ".obj"), sb.ToString());
        File.WriteAllText(Path.Combine(d, name + ".mtl"), $"newmtl bands\nmap_Kd {name}_bands.png\nnewmtl plain\nmap_Kd {name}_plain.png\n");
        WriteBandPicture(Path.Combine(d, name + "_bands.png"), StackedSheetBands, alongU, side);
        WriteAlbedo(Path.Combine(d, name + "_plain.png"), new Color(0.6f, 0.6f, 0.62f), side);
        return Path.Combine(d, name + ".obj");
    }

    static float[] StackedSheetPositions(Mesh mesh)
    {
        var b = mesh.bounds;
        int axis = b.size.x >= b.size.y && b.size.x >= b.size.z ? 0 : b.size.y >= b.size.z ? 1 : 2;
        var positions = mesh.vertices.Select(p => (p[axis] - b.min[axis]) / b.size[axis] * 21f).ToArray();
        return positions.Any(x => x > 1.5f && x < 3.5f) ? positions : positions.Select(x => 21f - x).ToArray();
    }

    // What is wrong with the stacked-sheet fixture's bake, or null: every strip, read at the middle of the picture's four
    // bands (the baked coordinate rises with the mapped one along a strip).
    static string StackedSheetFault(Mesh mesh, Texture2D atlas, bool alongU, out bool readable)
    {
        readable = false;
        Color32[] px;
        try { px = atlas.GetPixels32(); } catch { return null; }
        if (px.Length == 0) return null;
        readable = true;
        Vector2[] uv = mesh.uv;
        if (uv.Length == 0 || uv.Length != mesh.vertexCount) return "the baked mesh has no texture coordinates";
        float[] at = StackedSheetPositions(mesh);
        for (int k = 0; k < StackedStrips; k++)
        {
            var mine = Enumerable.Range(0, uv.Length).Where(i => at[i] > 2f * k - 0.5f && at[i] < 2f * k + 1.5f).Select(i => uv[i]).ToArray();
            if (mine.Length < 4) return $"strip {k} was not found in the baked mesh";
            Vector2 low = mine.Aggregate(Vector2.Min), high = mine.Aggregate(Vector2.Max);
            for (int band = 0; band < StackedSheetBands.Length; band++)
            {
                float along = ((band + 0.5f) / StackedSheetBands.Length - 0.05f) / 0.9f;
                var where = alongU ? new Vector2(Mathf.Lerp(low.x, high.x, along), (low.y + high.y) * 0.5f) : new Vector2((low.x + high.x) * 0.5f, Mathf.Lerp(low.y, high.y, along));
                Color32 texel = px[Mathf.Clamp((int)(where.y * atlas.height), 0, atlas.height - 1) * atlas.width + Mathf.Clamp((int)(where.x * atlas.width), 0, atlas.width - 1)];
                Color32 want = StackedSheetBands[band];
                if ((texel.a >= 128) != (want.a >= 128)) return $"strip {k} at band {band} has alpha {texel.a}, expected {want.a}";
                if (want.a < 128) continue;
                int off = Mathf.Max(Mathf.Abs(texel.r - want.r), Mathf.Max(Mathf.Abs(texel.g - want.g), Mathf.Abs(texel.b - want.b)));
                if (off > 60) return $"strip {k} at band {band} shows ({texel.r}, {texel.g}, {texel.b}), {off} off";
            }
        }
        return null;
    }

    static void WriteBandPicture(string path, Color32[] bands, bool alongU, int side, (int first, int end) cutoutRows = default)
    {
        var picture = new Texture2D(side, side, TextureFormat.RGBA32, false);
        var px = new Color32[side * side];
        for (int y = 0; y < side; y++)
            for (int x = 0; x < side; x++)
            {
                var colour = bands[(alongU ? x : y) * bands.Length / side];
                if (y >= cutoutRows.first && y < cutoutRows.end) colour.a = 0;
                px[y * side + x] = colour;
            }
        picture.SetPixels32(px); picture.Apply();
        File.WriteAllBytes(path, picture.EncodeToPNG());
        UnityEngine.Object.DestroyImmediate(picture);
    }

    // What is wrong with the tiled-sheet fixture's bake, or null: the texel under the INSIDE part's middle and under five
    // places along the BAND, each against the picture's band at the coordinate the fixture mapped there.
    static string TiledSheetFault(Mesh mesh, Texture2D atlas, bool alongU, Color32[] bands, float tolerance, out bool readable)
    {
        readable = false;
        Color32[] px;
        try { px = atlas.GetPixels32(); } catch { return null; }
        if (px.Length == 0) return null;
        readable = true;
        Vector3[] v = mesh.vertices; Vector2[] uv = mesh.uv;
        if (v.Length == 0 || uv.Length != v.Length) return "the baked mesh has no texture coordinates";
        var b = mesh.bounds;
        int axis = b.size.x >= b.size.y && b.size.x >= b.size.z ? 0 : b.size.y >= b.size.z ? 1 : 2;
        float low = b.min[axis], length = b.size[axis];
        if (length <= 0f) return "the baked mesh has no length";
        var at = v.Select(p => (p[axis] - low) / length).ToArray();
        // the parts lie at 0..1/7, 2/7..3/7 and 6/7..1 of the length, or mirrored
        bool mirrored = at.Any(s => s > 0.52f && s < 0.76f);
        if (mirrored == at.Any(s => s > 0.24f && s < 0.48f)) return "the fixture's three parts were not found along the model's length";
        var inside = Enumerable.Range(0, v.Length).Where(i => mirrored ? at[i] > 0.8f : at[i] < 0.2f).ToArray();
        var band = Enumerable.Range(0, v.Length).Where(i => at[i] > 0.24f && at[i] < 0.76f).ToArray();
        if (inside.Length == 0 || band.Length == 0) return "a part of the fixture has no vertices in the baked mesh";

        string Shown(Vector2 where, float mappedV, string what)
        {
            int x = Mathf.Clamp((int)(where.x * atlas.width), 0, atlas.width - 1), y = Mathf.Clamp((int)(where.y * atlas.height), 0, atlas.height - 1);
            Color32 texel = px[y * atlas.width + x];
            int want = Mathf.Clamp((int)((mappedV - Mathf.Floor(mappedV)) * bands.Length), 0, bands.Length - 1);
            int best = 0; float bestDistance = float.MaxValue;
            for (int k = 0; k < bands.Length; k++)
            {
                Color32 colour = bands[k];
                float distance = Mathf.Max(Mathf.Abs(texel.r - colour.r), Mathf.Max(Mathf.Abs(texel.g - colour.g), Mathf.Abs(texel.b - colour.b)));
                if (distance < bestDistance) { bestDistance = distance; best = k; }
            }
            return best == want && bestDistance <= tolerance ? null
                : $"{what} (mapped at {(alongU ? "U" : "V")} {mappedV.ToString("0.###", System.Globalization.CultureInfo.InvariantCulture)}, band {want}) shows ({texel.r}, {texel.g}, {texel.b}): band {best}, {bestDistance:0} off";
        }

        Vector2 middle = Vector2.zero; foreach (int i in inside) middle += uv[i]; middle /= inside.Length;
        string fault = Shown(middle, TiledSheetInsideV, "the part inside one tile");
        if (fault != null) return fault;
        // the band's two ends: the baked coordinate rises with the mapped one (the tiled map is linear)
        float Run(Vector2 p) => alongU ? p.x : p.y;
        float Across(Vector2 p) => alongU ? p.y : p.x;
        float bandLow = band.Min(i => Run(uv[i])), bandHigh = band.Max(i => Run(uv[i]));
        if (bandHigh - bandLow <= 0f) return "the band's texture coordinates have no run";
        float bandAcross = band.Average(i => Across(uv[i]));
        foreach (float mappedV in new[] { -0.125f, 0.125f, 0.625f, 1.125f, 1.375f })
        {
            float along = (mappedV - TiledSheetV0) / (TiledSheetV1 - TiledSheetV0);
            float baked = Mathf.Lerp(bandLow, bandHigh, along);
            fault = Shown(alongU ? new Vector2(baked, bandAcross) : new Vector2(bandAcross, baked), mappedV, "the band");
            if (fault != null) return fault;
        }
        return null;
    }

    // Dense single-material grid — the multi-mesh-split fixture, sized to EXCEED the 32,640-tri fragment budget.
    // A gentle sine ripple keeps the surface non-degenerate; one shared vt keeps the OBJ small.
    static string WriteDenseGrid(string dir, string name, int nx, int ny)
    {
        var d = Path.Combine(dir, name);
        Directory.CreateDirectory(d);
        var inv = System.Globalization.CultureInfo.InvariantCulture;
        var sb = new StringBuilder();
        sb.AppendLine("mtllib " + name + ".mtl");
        for (int y = 0; y < ny; y++)
            for (int x = 0; x < nx; x++)
                sb.AppendLine(string.Format(inv, "v {0} {1} {2}", x * 0.05f, y * 0.05f, Mathf.Sin(x * 0.7f) * 0.02f));
        sb.AppendLine("vt 0 0");
        sb.AppendLine("usemtl mat");
        for (int y = 0; y < ny - 1; y++)
            for (int x = 0; x < nx - 1; x++)
            {
                int a = y * nx + x + 1, b = a + 1, c = a + nx, d2 = a + nx + 1;
                sb.AppendLine($"f {a}/1 {b}/1 {d2}/1");
                sb.AppendLine($"f {a}/1 {d2}/1 {c}/1");
            }
        var mtl = new StringBuilder();
        mtl.AppendLine("newmtl mat"); mtl.AppendLine("map_Kd " + name + "_albedo.png");
        WriteAlbedo(Path.Combine(d, name + "_albedo.png"), new Color(0.6f, 0.6f, 0.3f));
        File.WriteAllText(Path.Combine(d, name + ".obj"), sb.ToString());
        File.WriteAllText(Path.Combine(d, name + ".mtl"), mtl.ToString());
        return Path.Combine(d, name + ".obj");
    }

    // glbconv's swatch format, byte for byte: 18-byte header, type 2 (uncompressed true-colour), 8x8, 32bpp,
    // descriptor 0x28 (top-left origin + 8 attribute bits), BGRA pixel order.
    static void WriteSwatchTga(string path, Color32 c)
    {
        const int S = 8;
        var b = new byte[18 + S * S * 4];
        b[2] = 2; b[12] = S; b[14] = S; b[16] = 32; b[17] = 0x28;
        for (int i = 18; i < b.Length; i += 4) { b[i] = c.b; b[i + 1] = c.g; b[i + 2] = c.r; b[i + 3] = 255; }
        File.WriteAllBytes(path, b);
    }

    // Smallest per-channel max-difference between any atlas texel and the target colour (best-effort pixel read).
    static bool TryNearestColour(Texture2D t, Color32 target, out float best)
    {
        best = 255f;
        if (t == null) return false;
        try
        {
            var px = t.GetPixels32(); if (px.Length == 0) return false;
            foreach (var p in px)
            {
                float d = Mathf.Max(Mathf.Abs(p.r - target.r), Mathf.Max(Mathf.Abs(p.g - target.g), Mathf.Abs(p.b - target.b)));
                if (d < best) best = d;
            }
            return true;
        }
        catch { return false; }
    }

    static void WriteAlbedo(string path, Color tint, int size = 512)
    {
        int S = size;
        var t = new Texture2D(S, S, TextureFormat.RGBA32, false);
        var px = new Color32[S * S];
        for (int y = 0; y < S; y++)
        {
            float b = 0.3f + 0.5f * (y / (float)(S - 1));   // 0.3..0.8 by row: mid-bright (headroom for 2x) + colour for saturation
            Color32 c32 = new Color(tint.r * b, tint.g * b, tint.b * b, 1f);
            for (int x = 0; x < S; x++) px[y * S + x] = c32;
        }
        t.SetPixels32(px); t.Apply();
        File.WriteAllBytes(path, t.EncodeToPNG());
        UnityEngine.Object.DestroyImmediate(t);
    }

    // A gently-displaced N×N quad grid (N*N*2 tris) as a single-material OBJ — the high-poly source for the targetTris test.
    static string WriteGrid(string dir, string name, int n)
    {
        var d = Path.Combine(dir, name); Directory.CreateDirectory(d);
        var sb = new StringBuilder();
        sb.AppendLine("mtllib " + name + ".mtl");
        int W = n + 1;
        for (int y = 0; y <= n; y++)
            for (int x = 0; x <= n; x++)
            {
                float fx = x / (float)n, fy = y / (float)n;
                float fz = 0.15f * Mathf.Sin(fx * Mathf.PI * 3f) * Mathf.Sin(fy * Mathf.PI * 3f);   // waves so decimation is curvature-driven, not a trivial plane collapse
                // invariant culture, like WriteCube (PR #26 self-review: the first culture fix claimed the
                // fixtures were covered while these Tier-2 writers still emitted comma decimals)
                sb.AppendLine(string.Format(System.Globalization.CultureInfo.InvariantCulture, "v {0} {1} {2}", fx - 0.5f, fy - 0.5f, fz));
            }
        for (int y = 0; y <= n; y++)
            for (int x = 0; x <= n; x++)
                sb.AppendLine(string.Format(System.Globalization.CultureInfo.InvariantCulture, "vt {0} {1}", x / (float)n, y / (float)n));
        sb.AppendLine("usemtl mat");
        for (int y = 0; y < n; y++)
            for (int x = 0; x < n; x++)
            {
                int a = y * W + x + 1, b = y * W + (x + 1) + 1, c = (y + 1) * W + (x + 1) + 1, e = (y + 1) * W + x + 1;
                sb.AppendLine($"f {a}/{a} {b}/{b} {c}/{c}");
                sb.AppendLine($"f {a}/{a} {c}/{c} {e}/{e}");
            }
        File.WriteAllText(Path.Combine(d, name + ".obj"), sb.ToString());
        var mtl = new StringBuilder(); mtl.AppendLine("newmtl mat"); mtl.AppendLine("map_Kd " + name + "_albedo.png");
        File.WriteAllText(Path.Combine(d, name + ".mtl"), mtl.ToString());
        WriteAlbedo(Path.Combine(d, name + "_albedo.png"), new Color(0.6f, 0.6f, 0.62f));
        return Path.Combine(d, name + ".obj");
    }

    // Two named cube objects ("body" + "rotorpart") in one OBJ, for the stripParts test (strip 'rotorpart' -> body only).
    static string WriteTwoObjects(string dir, string name)
    {
        var d = Path.Combine(dir, name); Directory.CreateDirectory(d);
        var sb = new StringBuilder();
        sb.AppendLine("mtllib " + name + ".mtl");
        sb.AppendLine("vt 0 0"); sb.AppendLine("vt 1 0"); sb.AppendLine("vt 1 1"); sb.AppendLine("vt 0 1");
        int baseV = 0;
        void Cube(string objName, float ox)
        {
            sb.AppendLine("o " + objName);
            float[,] vv = { { -0.5f, -0.5f, -0.5f }, { 0.5f, -0.5f, -0.5f }, { 0.5f, 0.5f, -0.5f }, { -0.5f, 0.5f, -0.5f },
                            { -0.5f, -0.5f, 0.5f }, { 0.5f, -0.5f, 0.5f }, { 0.5f, 0.5f, 0.5f }, { -0.5f, 0.5f, 0.5f } };
            for (int i = 0; i < 8; i++) sb.AppendLine(string.Format(System.Globalization.CultureInfo.InvariantCulture, "v {0} {1} {2}", vv[i, 0] + ox, vv[i, 1], vv[i, 2]));   // invariant culture, like WriteCube
            sb.AppendLine("usemtl mat");
            int[][] q = { new[]{1,2,3,4}, new[]{5,8,7,6}, new[]{1,4,8,5}, new[]{2,6,7,3}, new[]{1,5,6,2}, new[]{4,3,7,8} };
            foreach (var f in q)
            {
                sb.AppendLine($"f {baseV + f[0]}/1 {baseV + f[1]}/2 {baseV + f[2]}/3");
                sb.AppendLine($"f {baseV + f[0]}/1 {baseV + f[2]}/3 {baseV + f[3]}/4");
            }
            baseV += 8;
        }
        Cube("body", 0f);
        Cube("rotorpart", 2f);
        File.WriteAllText(Path.Combine(d, name + ".obj"), sb.ToString());
        var mtl = new StringBuilder(); mtl.AppendLine("newmtl mat"); mtl.AppendLine("map_Kd " + name + "_albedo.png");
        File.WriteAllText(Path.Combine(d, name + ".mtl"), mtl.ToString());
        WriteAlbedo(Path.Combine(d, name + "_albedo.png"), new Color(0.6f, 0.6f, 0.62f));
        return Path.Combine(d, name + ".obj");
    }
}
