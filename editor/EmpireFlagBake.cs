using System;
using System.Collections.Generic;
using UnityEngine;

// Bake the atlas and mask together after resizing, while the atlas is still writable.
internal static class EmpireFlagBake
{
    sealed class Faces
    {
        internal float[] uv;
        internal int[] triangles;
        internal bool[] flagVertices;
    }

    const int Gutter = 2;
    // A packed cell has two texels of padding to the next cell: the flag takes the one on its side and leaves the
    // other, which the neighbouring material's edge samples read.
    const int CellGutter = 1;

    internal static Texture2D Apply(GameObject root, Texture2D atlas, string name)
    {
        var meshes = Collect(root, out int flagVertices);
        string log = $"[Factory] {name} flags in the owner's colour";
        if (flagVertices == 0)
        {
            Debug.LogWarning($"{log}: no vertex rides a Flag bone. Mark the flag as Flag in the Vehicle Lab and generate the rig again.");
            return null;
        }
        return Bake((width, height) => Coverage(meshes, width, height), Gutter, atlas, name);
    }

    /// <summary>
    /// The static bake: the flag is the atlas CELLS of the materials the extraction marked (EmpireFlagGlb), whole, since
    /// no other part can sample a marked material's cell. `cells` are the packer's rectangles, one per material.
    /// </summary>
    internal static Texture2D ApplyCells(Rect[] cells, bool[] flagCell, Texture2D atlas, string name)
    {
        var numbers = new float[4 * cells.Length];
        for (int i = 0; i < cells.Length; i++)
        {
            numbers[4 * i] = cells[i].x; numbers[4 * i + 1] = cells[i].y;
            numbers[4 * i + 2] = cells[i].width; numbers[4 * i + 3] = cells[i].height;
        }
        return Bake((width, height) => EmpireFlagMask.CellCoverage(numbers, flagCell, width, height), CellGutter, atlas, name);
    }

    // `coverageAt` gives the Flag / Other raster at a size; the atlas is made pale and the mask built from it.
    static Texture2D Bake(Func<int, int, byte[]> coverageAt, int gutter, Texture2D atlas, string name)
    {
        string log = $"[Factory] {name} flags in the owner's colour";
        int w = atlas.width, h = atlas.height;
        var coverage = coverageAt(w, h);
        var pale = EmpireFlagMask.PaleSet(coverage, w, h, gutter, out int flagOnly, out int shared);
        int mw = EmpireFlagMask.MaskSide(w), mh = EmpireFlagMask.MaskSide(h);
        var maskCoverage = w == 2 * mw && h == 2 * mh ? coverage : coverageAt(2 * mw, 2 * mh);
        var mask = EmpireFlagMask.HalfMask(maskCoverage, 2 * mw, 2 * mh);
        int masked = 0;
        foreach (byte value in mask) if (value != 0) masked++;
        if (flagOnly == 0 || masked == 0)
        {
            Debug.LogWarning($"{log}: no exclusive flag region at the {mw}x{mh} mask resolution " +
                             $"({shared} shared atlas texel(s)). The atlas keeps its original colours. " +
                             "Give the flag its own texture area or try a larger Atlas size.");
            return null;
        }

        // A linear single channel preserves exact zeros in the mask beside a flag.
        var texture = new Texture2D(mw, mh, TextureFormat.R8, false, true)
        {
            name = name + "_TintMask",
            wrapMode = TextureWrapMode.Repeat,
            filterMode = FilterMode.Bilinear
        };
        try
        {
            texture.SetPixelData(mask, 0);
            texture.Apply(false);

            var pixels = atlas.GetPixels32();
            for (int i = 0; i < pixels.Length; i++)
                if (pale[i])
                {
                    var pixel = pixels[i];
                    byte grey = EmpireFlagMask.Pale(pixel.r, pixel.g, pixel.b);
                    pixels[i] = new Color32(grey, grey, grey, pixel.a);
                }
            atlas.SetPixels32(pixels);
            atlas.Apply();
        }
        catch
        {
            UnityEngine.Object.DestroyImmediate(texture);
            throw;
        }
        Debug.Log($"{log}: {flagOnly} exclusive atlas texel(s), {shared} shared and kept, {masked} mask texel(s) on");
        return texture;
    }

    static List<Faces> Collect(GameObject root, out int flagVertices)
    {
        var meshes = new List<Faces>();
        flagVertices = 0;
        foreach (var renderer in root.GetComponentsInChildren<SkinnedMeshRenderer>(true))
        {
            var mesh = renderer.sharedMesh;
            if (mesh == null) continue;
            var bones = renderer.bones;
            var isFlagBone = new bool[bones.Length];
            for (int i = 0; i < bones.Length; i++)
                isFlagBone[i] = bones[i] != null && EmpireFlagMask.IsFlagBone(bones[i].name);
            var flags = new bool[mesh.vertexCount];
            var weights = mesh.boneWeights;
            for (int i = 0; i < weights.Length; i++)
            {
                var weight = weights[i];
                // The Vehicle Lab assigns weight 1. A majority also handles weights renormalized on import.
                float onFlag = (IsFlag(isFlagBone, weight.boneIndex0) ? weight.weight0 : 0f) +
                               (IsFlag(isFlagBone, weight.boneIndex1) ? weight.weight1 : 0f) +
                               (IsFlag(isFlagBone, weight.boneIndex2) ? weight.weight2 : 0f) +
                               (IsFlag(isFlagBone, weight.boneIndex3) ? weight.weight3 : 0f);
                if (onFlag > 0.5f) { flags[i] = true; flagVertices++; }
            }
            meshes.Add(ReadFaces(mesh, flags));
        }
        foreach (var filter in root.GetComponentsInChildren<MeshFilter>(true))
        {
            var mesh = filter.sharedMesh;
            if (mesh != null) meshes.Add(ReadFaces(mesh, new bool[mesh.vertexCount]));
        }
        return meshes;
    }

    static bool IsFlag(bool[] bones, int index) => (uint)index < (uint)bones.Length && bones[index];

    static Faces ReadFaces(Mesh mesh, bool[] flags)
    {
        var uv = mesh.uv;
        var coordinates = new float[2 * mesh.vertexCount];
        // A mesh with no UVs samples (0,0).
        for (int i = 0; i < uv.Length; i++)
        {
            coordinates[2 * i] = uv[i].x;
            coordinates[2 * i + 1] = uv[i].y;
        }
        return new Faces { uv = coordinates, triangles = mesh.triangles, flagVertices = flags };
    }

    static byte[] Coverage(List<Faces> meshes, int width, int height)
    {
        var coverage = new byte[width * height];
        foreach (var mesh in meshes)
            EmpireFlagMask.Rasterize(mesh.uv, mesh.triangles, mesh.flagVertices, width, height, coverage);
        return coverage;
    }
}
