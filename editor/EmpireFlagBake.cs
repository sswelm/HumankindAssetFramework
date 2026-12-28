using System;
using System.Collections.Generic;
using UnityEngine;

// Bake the atlas and mask together after resizing, while the atlas is still writable.
internal static class EmpireFlagBake
{
    internal const string FlagTintLabel = "Tint Flag in owner's colour";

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

    /// <summary>
    /// The animated bake covers faces skinned to a Banner bone and includes the Flag bone when Flag tint is enabled.
    /// A rig with neither asked for costs a look at its bone names and nothing more.
    /// </summary>
    internal static Texture2D Apply(GameObject root, Texture2D atlas, string name, bool flags)
    {
        if (!Asked(root, flags)) return null;   // nothing asked for: no banner on the rig, the box clear
        var meshes = Collect(root, flags, out int flagVertices);
        string log = $"[Factory] {name} flags in the owner's colour";
        if (flagVertices == 0)
        {
            Debug.LogWarning(flags
                ? $"{log}: no vertex rides a Flag or Banner bone. Mark the flag as Flag (or Banner) in the Vehicle Lab and generate the rig again."
                : $"{log}: the rig has a Banner bone but no vertex rides it. Mark the banner as Banner in the Vehicle Lab and generate the rig again.");
            return null;
        }
        // Check the effect of enabling Flag tint only if the mask failed due to shared texels.
        Func<int, int, byte[]> withFlags = flags ? null : (width, height) => Coverage(Collect(root, true, out _), width, height);
        // Reuse the coverage when only banners are tinted. Collect banner-only faces lazily for a mixed bake.
        Func<int, int, byte[], byte[]> bannersOf = null;
        if (!flags) bannersOf = (width, height, coverage) => coverage;
        else if (HasBannerBone(root)) bannersOf = (width, height, coverage) => Coverage(Collect(root, false, out _), width, height);
        return Bake((width, height) => Coverage(meshes, width, height), bannersOf, Gutter, atlas, name, withFlags);
    }

    /// <summary>Will <see cref="Apply"/> look for faces to tint on this rig (its own first test: the Flag box ticked, or
    /// a Banner bone)? The atlas packing asks before the atlas exists: a flag is tinted by the texels its faces cover,
    /// and a texel another part reads as well is left alone, so on such a rig no two materials share a cell
    /// (UniversalBaker.PackCells).</summary>
    internal static bool Asked(GameObject root, bool flags) => flags || HasBannerBone(root);

    static bool HasBannerBone(GameObject root)
    {
        foreach (var renderer in root.GetComponentsInChildren<SkinnedMeshRenderer>(true))
            foreach (var bone in renderer.bones)
                if (bone != null && EmpireFlagMask.IsBannerBone(bone.name)) return true;
        return false;
    }

    /// <summary>
    /// The static bake: the flag is the atlas CELLS of the materials the extraction marked (EmpireFlagGlb), whole, since
    /// no other part can sample a marked material's cell. `cells` are the packer's rectangles, one per material;
    /// `flagCell` names the cells to tint (banners, and flags under the box), `bannerCell` those of them that are a
    /// banner's and are made plain.
    /// </summary>
    internal static Texture2D ApplyCells(Rect[] cells, bool[] flagCell, bool[] bannerCell, Texture2D atlas, string name)
    {
        if (flagCell == null || bannerCell == null || bannerCell.Length != flagCell.Length)
            throw new ArgumentException("one banner entry per tinted cell entry");
        bool anyBanner = false, anyFlag = false;
        for (int i = 0; i < flagCell.Length; i++)
        {
            if (bannerCell[i] && !flagCell[i]) throw new ArgumentException("a banner cell must be tinted", nameof(bannerCell));
            anyBanner |= bannerCell[i];
            anyFlag |= flagCell[i] && !bannerCell[i];
        }
        Func<int, int, byte[], byte[]> bannersOf = null;
        if (anyBanner)
            bannersOf = (width, height, coverage) => anyFlag ? StaticBakeSteps.FlagCellCoverage(cells, bannerCell, width, height) : coverage;
        return Bake((width, height) => StaticBakeSteps.FlagCellCoverage(cells, flagCell, width, height),
            bannersOf, CellGutter, atlas, name);
    }

    // `coverageAt` gives the Flag / Other raster at a size; `bannersOf` the same raster with only the BANNERS as its Flag
    // (it is handed the first raster, which is its answer when everything tinted is a banner's), or null for no banner.
    // The atlas is made pale where a flag is tinted and plain white where a banner is, and the mask built from the first.
    static Texture2D Bake(Func<int, int, byte[]> coverageAt, Func<int, int, byte[], byte[]> bannersOf, int gutter, Texture2D atlas, string name,
        Func<int, int, byte[]> withFlags = null)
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
            string hint = shared > 0 && withFlags != null && FlagTintFreesSharedTexels(coverage, withFlags(w, h))
                ? $" Ticking \"{FlagTintLabel}\" makes the shared Flag and Banner region eligible for tint."
                : "";
            Debug.LogWarning($"{log}: no exclusive flag region at the {mw}x{mh} mask resolution " +
                             $"({shared} shared atlas texel(s)). The atlas keeps its original colours. " +
                             "Give the cloth its own texture area or try a larger Atlas size." + hint);
            return null;
        }

        var bannerCoverage = bannersOf?.Invoke(w, h, coverage);
        bool[] plain = null;
        if (bannerCoverage == coverage) plain = pale;
        else if (bannerCoverage != null) plain = EmpireFlagMask.PlainSet(coverage, bannerCoverage, pale, w, h, gutter);

        // A linear single channel preserves exact zeros in the mask beside a flag.
        var texture = new Texture2D(mw, mh, TextureFormat.R8, false, true)
        {
            name = name + "_TintMask",
            wrapMode = TextureWrapMode.Repeat,
            filterMode = FilterMode.Bilinear
        };
        int plainTexels = 0;
        try
        {
            texture.SetPixelData(mask, 0);
            texture.Apply(false);

            var pixels = atlas.GetPixels32();
            for (int i = 0; i < pixels.Length; i++)
                if (pale[i])
                {
                    var pixel = pixels[i];
                    bool banner = plain != null && plain[i];
                    if (banner && coverage[i] == EmpireFlagMask.Flag) plainTexels++;
                    byte grey = EmpireFlagMask.TintBase(pixel.r, pixel.g, pixel.b, banner);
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
        Debug.Log($"{log}: {flagOnly} exclusive atlas texel(s), {shared} shared and kept, {masked} mask texel(s) on" +
                  (plainTexels > 0 ? $"; {plainTexels} of the exclusive atlas texel(s) are a banner's and were made plain white" : ""));
        return texture;
    }

    static bool FlagTintFreesSharedTexels(byte[] bannerCoverage, byte[] withFlags)
    {
        for (int i = 0; i < bannerCoverage.Length; i++)
            if (bannerCoverage[i] == (EmpireFlagMask.Flag | EmpireFlagMask.Other) && withFlags[i] == EmpireFlagMask.Flag)
                return true;
        return false;
    }

    static List<Faces> Collect(GameObject root, bool flags, out int flagVertices)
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
                isFlagBone[i] = bones[i] != null && EmpireFlagMask.IsTintBone(bones[i].name, flags);
            var onCloth = new bool[mesh.vertexCount];
            var weights = mesh.boneWeights;
            for (int i = 0; i < weights.Length; i++)
            {
                var weight = weights[i];
                // The Vehicle Lab assigns weight 1. A majority also handles weights renormalized on import.
                float onFlag = (IsFlag(isFlagBone, weight.boneIndex0) ? weight.weight0 : 0f) +
                               (IsFlag(isFlagBone, weight.boneIndex1) ? weight.weight1 : 0f) +
                               (IsFlag(isFlagBone, weight.boneIndex2) ? weight.weight2 : 0f) +
                               (IsFlag(isFlagBone, weight.boneIndex3) ? weight.weight3 : 0f);
                if (onFlag > 0.5f) { onCloth[i] = true; flagVertices++; }
            }
            meshes.Add(ReadFaces(mesh, onCloth));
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
