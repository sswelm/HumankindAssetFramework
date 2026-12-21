// StaticBakeSteps.cs (HAF editor) - steps of the static bake that take Unity's value types (Rect, Vector3) but no engine
// object (no Mesh, no Texture2D), so the unit suite runs them as the bake does. UniversalBaker and EmpireFlagBake keep
// only the engine calls around them.
//
// WHY (review 8, 2026-12-20). These lines sat inside the Unity-only files, held by tests that searched the source text
// for them. A defect on the line beside a searched one passed every gate: flag tint written over the wrong atlas rows,
// and the atlas fold's seams left unjoined (a crease along every tile edge of a picture on a smooth hull). Here a test
// runs them.
using System;
using System.Collections.Generic;
using UnityEngine;

internal static class StaticBakeSteps
{
    /// <summary>
    /// The flag's raster for the static bake (EmpireFlagBake.ApplyCells): `cells` are the atlas packer's rectangles, one
    /// per material, in texture space with the origin at the BOTTOM left (Texture2D.PackTextures); the raster is indexed
    /// like Texture2D.GetPixels32, row 0 at the bottom. EmpireFlagMask.CellCoverage reads the same convention.
    /// </summary>
    internal static byte[] FlagCellCoverage(IList<Rect> cells, bool[] flagCell, int width, int height)
    {
        if (cells == null) throw new ArgumentNullException(nameof(cells));
        var numbers = new float[4 * cells.Count];
        for (int i = 0; i < cells.Count; i++)
        {
            numbers[4 * i] = cells[i].x; numbers[4 * i + 1] = cells[i].y;
            numbers[4 * i + 2] = cells[i].width; numbers[4 * i + 3] = cells[i].height;
        }
        return EmpireFlagMask.CellCoverage(numbers, flagCell, width, height);
    }

    /// <summary>
    /// Per vertex, the vertex whose normal it takes: the first render index at its logical vertex (`seamOf`, from the
    /// atlas fold) when the two lie at the same place, else itself. Null when no vertex is joined to another.
    /// </summary>
    internal static int[] SeamFirsts(Vector3[] p, IList<int> seamOf)
    {
        int[] first = null;
        for (int i = 0; seamOf != null && i < seamOf.Count && i < p.Length; i++)
        {
            int f = seamOf[i];
            if (f == i || f < 0 || f >= p.Length || p[f].x != p[i].x || p[f].y != p[i].y || p[f].z != p[i].z) continue;
            if (first == null) { first = new int[p.Length]; for (int k = 0; k < first.Length; k++) first[k] = k; }
            first[i] = f;
        }
        return first;
    }

    /// <summary>
    /// Normals over the faces that meet at a vertex, also where the atlas fold wrote that vertex twice. `normalsFor`
    /// is the engine's own calculation (Mesh.RecalculateNormals) over a triangle list: it is given the triangles with
    /// every joined corner replaced by its first, so the faces on both sides of a seam count for one vertex, and the
    /// joined corners then take that one normal.
    /// </summary>
    internal static Vector3[] NormalsAcrossSeams(int[] triangles, int[] first, Func<int[], Vector3[]> normalsFor)
    {
        var joined = new int[triangles.Length];
        for (int i = 0; i < triangles.Length; i++) joined[i] = first[triangles[i]];
        var normals = normalsFor(joined);
        for (int i = 0; i < first.Length; i++) if (first[i] != i) normals[i] = normals[first[i]];
        return normals;
    }
}
