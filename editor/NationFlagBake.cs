// NationFlagBake.cs (HAF editor) - the Model Factory's "Nation flag on the Flag part", the Unity half.
//
// Takes the static bake's finished mesh (rigged, in its final frame, texture coordinates in the atlas) and cuts it in
// three: the body without the Flag part, the Flag part as a draw piece of its own (<name>_ModelMesh_Flag, drawn like
// every overflow chunk), and a copy of the Flag part whose texture coordinates run across a flag picture
// (<name>_NationFlagMesh, which the plugin draws on the layer of the owner's nation). Which faces and which
// coordinates: NationFlagCut.cs, which has no Unity in it and is what the tests run.

using System.Collections.Generic;
using System.Linq;
using UnityEngine;

internal static class NationFlagBake
{
    internal sealed class Pieces
    {
        public Mesh Body, Chunk, Picture;
        public int Faces, PartsByMapping, PartsProjected;
    }

    /// <summary>The model's up axis in the static bake's mesh frame (the keel sits on z = 0).</summary>
    internal const int UpAxis = 2;

    /// <summary>Null, with the reason logged, when the mesh cannot be cut: the bake then goes on whole.</summary>
    /// <param name="ownMapping">per cell: the material's texture coordinates were carried into the cell unfolded
    /// (NationFlagCut.WithinOneTile, or a tiled axis), so a face's place in the cell is its own mapping</param>
    /// <param name="mirror">the Factory's "Mirror the nation flag": the picture is turned left to right after all else</param>
    internal static Pieces Cut(Mesh mesh, string name, Rect[] cells, bool[] flagCells, bool[] flatCells, bool[] ownMapping, int quadCeiling, bool mirror = false)
    {
        string log = $"[Factory] {name} nation flag";
        var uvs = mesh.uv; var tris = mesh.triangles; var verts = mesh.vertices;
        if (uvs == null || uvs.Length != verts.Length || cells == null || flagCells == null || cells.Length != flagCells.Length)
        { Debug.LogWarning($"{log}: the mesh has no texture coordinates in the atlas, so the Flag part cannot be told from the body. The model is baked whole."); return null; }
        var uv = new float[uvs.Length * 2];
        for (int i = 0; i < uvs.Length; i++) { uv[i * 2] = uvs[i].x; uv[i * 2 + 1] = uvs[i].y; }
        var rects = new float[cells.Length * 4];
        for (int i = 0; i < cells.Length; i++) { rects[i * 4] = cells[i].x; rects[i * 4 + 1] = cells[i].y; rects[i * 4 + 2] = cells[i].width; rects[i * 4 + 3] = cells[i].height; }
        int[] cellOf = NationFlagCut.Classify(uv, tris, rects, flagCells, out int flagFaces);
        int total = tris.Length / 3;
        if (flagFaces == 0)
        { Debug.LogWarning($"{log}: no face of the mesh lies in the Flag part's atlas cell. The model is baked whole."); return null; }
        if (flagFaces == total)
        { Debug.LogWarning($"{log}: every face of the model is its Flag part, so there is no body to keep. The model is baked whole."); return null; }

        // every flag material on its own: its faces show the whole picture, by their own mapping where they have
        // one, else by projection
        var picture = new float[uv.Length];
        var pos = new float[verts.Length * 3];
        for (int i = 0; i < verts.Length; i++) { pos[i * 3] = verts[i].x; pos[i * 3 + 1] = verts[i].y; pos[i * 3 + 2] = verts[i].z; }
        int staffKnown = 0, staffUnknown = 0, mirrored = 0, upsideDown = 0; float near = 0f, far = 0f;
        int byMapping = 0, byProjection = 0; var crossing = new List<int>(); var unmapped = new List<int>();
        for (int c = 0; c < flagCells.Length; c++)
        {
            if (!flagCells[c] || !cellOf.Contains(c)) continue;
            bool carried = ownMapping != null && c < ownMapping.Length && ownMapping[c];
            if (carried && NationFlagCut.PictureFromCells(uv, tris, cellOf, rects, picture, c)) { byMapping++; Turn(c); continue; }
            if (!NationFlagCut.PictureFromProjection(pos, tris, cellOf, picture, UpAxis, c))
            { Debug.LogWarning($"{log}: a part of the Flag part has no texture mapping of its own and no extent to project a picture on. The model is baked whole."); return null; }
            byProjection++; (carried ? unmapped : crossing).Add(c); Turn(c);
        }
        // the picture's left edge at the flagstaff, its top up
        void Turn(int c)
        {
            var side = NationFlagCut.AtStaff(pos, tris, cellOf, picture, UpAxis, c);
            if (!side.Known) staffUnknown++;
            else { staffKnown++; near = side.Near; far = side.Far; if (side.Mirrored) mirrored++; if (side.UpsideDown) upsideDown++; }
        }
        if (mirror) for (int i = 0; i < picture.Length; i += 2) picture[i] = 1f - picture[i];   // the body's are not read

        var bodyFaces = new List<int>(total - flagFaces); var flagList = new List<int>(flagFaces);
        for (int t = 0; t < total; t++) (cellOf[t] < 0 ? bodyFaces : flagList).Add(t);
        int quads = QuadEstimate.EstimateQuads(tris, flagList);
        if (quads > quadCeiling)
        { Debug.LogWarning($"{log}: the Flag part alone is an estimated {quads:N0} quads, over the {quadCeiling:N0} one draw piece can hold. The model is baked whole; reduce the flag in the Vehicle Lab."); return null; }

        var pieces = new Pieces { Faces = flagFaces, PartsByMapping = byMapping, PartsProjected = byProjection };
        pieces.Body = Subset(mesh, tris, bodyFaces, mesh.name, null, null, null, null);
        // the flag as the atlas draws it: a flat-colour cell is read at its centre, as the bake reads every flat material
        pieces.Chunk = Subset(mesh, tris, flagList, NationFlagRules.FlagChunkOf(name), cellOf, cells, flatCells, null);
        pieces.Picture = Subset(mesh, tris, flagList, NationFlagRules.PictureMeshOf(name), null, null, null, picture);
        pieces.Chunk.RecalculateTangents();
        pieces.Picture.RecalculateTangents();
        string how = byProjection == 0 ? "by the part's own texture mapping"
                   : (byMapping > 0 ? $"{byMapping} material(s) by the part's own texture mapping, {byProjection} by projection" : "by projection") +
                     (unmapped.Count > 0 ? ": " + (byMapping > 0 || crossing.Count > 0 ? $"{unmapped.Count} material(s) have" : "the part has") + " no texture mapping of its own" : "") +
                     (crossing.Count > 0 ? (unmapped.Count > 0 ? "; " : ": ") + (byMapping > 0 || unmapped.Count > 0 ? $"the mapping of {crossing.Count} material(s) crosses" : "the part's texture mapping crosses") + " a tile edge" : "") +
                     ", so there the picture stands upright across the longest side";
        int parts = staffKnown + staffUnknown;
        string Of(int n) => parts > 1 ? $" on {n} of {parts} materials" : "";
        string staff = staffKnown == 0 ? " Neither side of the flag is clearly nearer to the rest of the model, so the picture's left and right were not turned to a flagstaff."
                     : $" The picture's left edge is on the side nearest to the rest of the model, taken for the flagstaff's{Of(staffKnown)} ({near:0.###} away, the other side {far:0.###})" +
                       (mirrored > 0 ? "; it was mirrored for that" + Of(mirrored) : "") + (upsideDown > 0 ? "; it was upside down and was turned up" + Of(upsideDown) : "") + ".";
        if (mirror) staff += " 'Mirror the nation flag' is ticked: the picture was then mirrored.";
        Debug.Log($"{log}: {flagFaces:N0} face(s) of the Flag part are a draw piece of their own ({pieces.Chunk.name}, ~{quads:N0} quads), with a copy mapped for a flag picture ({pieces.Picture.name}) {how}.{staff} " +
                  "Each of the part's materials shows the whole picture. A unit shows the flag of its owner's nation when the pack's flags folder holds that nation's picture.");
        return pieces;
    }

    /// <summary>When the cut is refused: the flag's vertices were carried into their cells un-pinned for it, and go back
    /// to the centre of a flat-colour cell - where the bake reads every flat material, so that the cell's edge never
    /// bleeds a neighbour's colour at a small size. The tangents are made again from the pinned coordinates.</summary>
    internal static void PinFlatCells(Mesh mesh, Rect[] cells, bool[] flagCells, bool[] flatCells)
    {
        var uvs = mesh.uv; var tris = mesh.triangles;
        if (uvs == null || uvs.Length != mesh.vertexCount || cells == null || flagCells == null || flatCells == null || cells.Length != flagCells.Length) return;
        var uv = new float[uvs.Length * 2];
        for (int i = 0; i < uvs.Length; i++) { uv[i * 2] = uvs[i].x; uv[i * 2 + 1] = uvs[i].y; }
        var rects = new float[cells.Length * 4];
        for (int i = 0; i < cells.Length; i++) { rects[i * 4] = cells[i].x; rects[i * 4 + 1] = cells[i].y; rects[i * 4 + 2] = cells[i].width; rects[i * 4 + 3] = cells[i].height; }
        int[] cellOf = NationFlagCut.Classify(uv, tris, rects, flagCells, out int flagFaces);
        if (flagFaces == 0) return;
        bool pinned = false;
        for (int t = 0; t < cellOf.Length; t++)
        {
            int c = cellOf[t];
            if (c < 0 || c >= flatCells.Length || !flatCells[c]) continue;
            var centre = new Vector2(cells[c].x + cells[c].width * 0.5f, cells[c].y + cells[c].height * 0.5f);
            for (int k = 0; k < 3; k++) uvs[tris[t * 3 + k]] = centre;
            pinned = true;
        }
        if (!pinned) return;
        mesh.uv = uvs;
        mesh.RecalculateTangents();
    }

    /// <summary>The faces `faces` of `src` as a mesh of their own, every vertex attribute carried over. `pinCells`
    /// (with `cellOf`, `cells`): a vertex of a face in a flat-colour cell reads that cell's centre. `picture`: the
    /// texture coordinates to give instead (two per vertex of `src`).</summary>
    static Mesh Subset(Mesh src, int[] tris, List<int> faces, string meshName, int[] cellOf, Rect[] cells, bool[] pinCells, float[] picture)
    {
        var v = src.vertices; var n = src.normals; var u = src.uv; var t4 = src.tangents;
        var bw = src.boneWeights; var bp = src.bindposes;
        bool hasN = n != null && n.Length == v.Length, hasU = u != null && u.Length == v.Length,
             hasT = t4 != null && t4.Length == v.Length, hasB = bw != null && bw.Length == v.Length;
        var map = new Dictionary<int, int>();
        var cv = new List<Vector3>(); var cn = new List<Vector3>(); var cu = new List<Vector2>();
        var ct4 = new List<Vector4>(); var cbw = new List<BoneWeight>();
        var ct = new List<int>(faces.Count * 3);
        foreach (int ti in faces)
            for (int k = 0; k < 3; k++)
            {
                int oldIdx = tris[ti * 3 + k];
                if (!map.TryGetValue(oldIdx, out int newIdx))
                {
                    newIdx = cv.Count; map.Add(oldIdx, newIdx);
                    cv.Add(v[oldIdx]);
                    if (hasN) cn.Add(n[oldIdx]);
                    if (hasU)
                    {
                        Vector2 uv = u[oldIdx];
                        if (picture != null) uv = new Vector2(picture[oldIdx * 2], picture[oldIdx * 2 + 1]);
                        else if (pinCells != null && cellOf[ti] >= 0 && cellOf[ti] < pinCells.Length && pinCells[cellOf[ti]])
                        { var r = cells[cellOf[ti]]; uv = new Vector2(r.x + r.width * 0.5f, r.y + r.height * 0.5f); }
                        cu.Add(uv);
                    }
                    if (hasT) ct4.Add(t4[oldIdx]);
                    if (hasB) cbw.Add(bw[oldIdx]);
                }
                ct.Add(newIdx);
            }
        var m = new Mesh { name = meshName, indexFormat = UnityEngine.Rendering.IndexFormat.UInt32 };
        m.SetVertices(cv);
        if (hasN) m.SetNormals(cn);
        if (hasU) m.SetUVs(0, cu);
        if (hasT) m.SetTangents(ct4);
        if (hasB) m.boneWeights = cbw.ToArray();
        if (bp != null && bp.Length > 0) m.bindposes = bp;
        m.SetTriangles(ct, 0);
        m.RecalculateBounds();
        return m;
    }
}
