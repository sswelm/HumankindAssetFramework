// EmpireFlagBake.cs - the Unity side of "flags in the owner's colour" (UniversalBaker's animated path calls it). The
// decisions are in EmpireFlagMask.cs, which needs no Unity and is unit-tested; this file only reads meshes and writes
// textures.
//
// The bake does two things for a model whose Model Factory entry has the box ticked:
//   1. before the atlas is finalised: the texels only the flag's faces use are turned PALE (EmpireFlagMask.Pale);
//   2. after it: `<name>_TintMask.asset`, half the atlas' size, red = "this texel is flag".
// The plugin binds the mask as the game's `_ColorMask` beside a part-id that names one palette row, and holds that
// row at "first empire": the game's shader then multiplies the pale flag by its owner's first colour.
using System;
using System.Collections.Generic;
using UnityEditor;
using UnityEngine;

internal static class EmpireFlagBake
{
    internal sealed class Faces { public float[] uv; public int[] tris; public bool[] flag; }

    // Texels the pale set and the mask grow into the unused gutter round a flag island (EmpireFlagMask.PaleSet).
    const int Grow = 2;

    /// <summary>
    /// Every skinned mesh under `root` as (uv, faces, which vertices ride a Flag bone). null when no vertex does:
    /// the model has no part marked Flag in the Vehicle Lab (or was baked without its rig). Says so in the log.
    /// </summary>
    internal static List<Faces> Collect(GameObject root, string name)
    {
        var list = new List<Faces>();
        int flagVerts = 0; var boneNames = new SortedSet<string>(StringComparer.Ordinal);
        foreach (var smr in root.GetComponentsInChildren<SkinnedMeshRenderer>(true))
        {
            var mesh = smr.sharedMesh;
            if (mesh == null) continue;
            var uv = mesh.uv; var bw = mesh.boneWeights; var bones = smr.bones;
            int n = mesh.vertexCount;
            if (uv == null || uv.Length != n) continue;   // no UVs: nothing of this mesh is in the atlas by its own coordinates
            var isFlagBone = new bool[bones != null ? bones.Length : 0];
            for (int b = 0; b < isFlagBone.Length; b++)
                if (bones[b] != null && EmpireFlagMask.IsFlagBone(bones[b].name)) { isFlagBone[b] = true; boneNames.Add(bones[b].name); }
            var f = new Faces { uv = new float[2 * n], tris = mesh.triangles, flag = new bool[n] };
            for (int v = 0; v < n; v++)
            {
                f.uv[2 * v] = uv[v].x; f.uv[2 * v + 1] = uv[v].y;
                if (bw != null && bw.Length == n)
                {
                    // the rig weights a flag vertex 1.0 to the Flag bone; "more than half" also takes a re-normalised weight
                    var w = bw[v];
                    float onFlag = (Is(isFlagBone, w.boneIndex0) ? w.weight0 : 0f) + (Is(isFlagBone, w.boneIndex1) ? w.weight1 : 0f)
                                 + (Is(isFlagBone, w.boneIndex2) ? w.weight2 : 0f) + (Is(isFlagBone, w.boneIndex3) ? w.weight3 : 0f);
                    if (onFlag > 0.5f) { f.flag[v] = true; flagVerts++; }
                }
            }
            list.Add(f);
        }
        if (flagVerts == 0)
        {
            Debug.LogWarning($"[Factory] {name} flags in the owner's colour: no vertex rides a Flag bone, so nothing is tinted. " +
                             "Mark the flag as Flag in the Vehicle Lab (not Delete), Generate, and bake that file.");
            return null;
        }
        Debug.Log($"[Factory] {name} flags in the owner's colour: {flagVerts} vertices on {string.Join(", ", boneNames)}");
        return list;
    }

    static bool Is(bool[] isFlagBone, int index) => index >= 0 && index < isFlagBone.Length && isFlagBone[index];

    /// <summary>
    /// Step 1, on the atlas as built (before it is resized and compressed): the flag's own texels turned pale, in
    /// place. False when the flag has no texel of its own (it shares all of them with other parts) or the atlas
    /// cannot be written: then nothing was changed and no mask must be written.
    /// </summary>
    internal static bool PaleFlagTexels(Texture2D atlas, List<Faces> faces, string name)
    {
        try
        {
            int w = atlas.width, h = atlas.height;
            var cov = new byte[w * h];
            foreach (var f in faces) EmpireFlagMask.Rasterize(f.uv, f.tris, f.flag, w, h, cov);
            var pale = EmpireFlagMask.PaleSet(cov, w, h, Grow, out int flagOnly, out int shared);
            if (flagOnly == 0)
            {
                Debug.LogWarning($"[Factory] {name} flags in the owner's colour: the flag has no texel of its own in the {w}x{h} atlas " +
                                 $"({shared} texel(s) it uses are also used by other parts - a flat colour the hull shares, or overlapping UVs). " +
                                 "Tinting them would tint those parts too, so nothing is tinted. Give the flag its own material or texture area.");
                return false;
            }
            var px = atlas.GetPixels32();
            for (int i = 0; i < px.Length; i++)
                if (pale[i]) { byte g = EmpireFlagMask.Pale(px[i].r, px[i].g, px[i].b); px[i] = new Color32(g, g, g, px[i].a); }
            atlas.SetPixels32(px);
            atlas.Apply();
            Debug.Log($"[Factory] {name} flags in the owner's colour: {flagOnly} atlas texel(s) made pale" +
                      (shared > 0 ? $"; {shared} texel(s) the flag shares with other parts were left alone (they keep their colour and are not tinted)" : ""));
            return true;
        }
        catch (Exception e) when (!(e is OperationCanceledException))
        {
            Debug.LogWarning($"[Factory] {name} flags in the owner's colour: the atlas could not be changed ({e.Message}) - nothing is tinted.");
            return false;
        }
    }

    /// <summary>
    /// Step 2, for the FINAL atlas size: the mask texture (red = flag), half the atlas, block-compressed. null when
    /// no mask texel is on (a flag too small to hold a mask texel of its own).
    /// </summary>
    internal static Texture2D BuildMask(int atlasWidth, int atlasHeight, List<Faces> faces, string name)
    {
        int mw = EmpireFlagMask.MaskSide(atlasWidth), mh = EmpireFlagMask.MaskSide(atlasHeight);
        int w = 2 * mw, h = 2 * mh;
        var cov = new byte[w * h];
        foreach (var f in faces) EmpireFlagMask.Rasterize(f.uv, f.tris, f.flag, w, h, cov);
        var pale = EmpireFlagMask.PaleSet(cov, w, h, Grow, out _, out _);
        var mask = EmpireFlagMask.HalfMask(pale, cov, w, h);
        int on = 0;
        var px = new Color32[mw * mh];
        for (int i = 0; i < px.Length; i++) { px[i] = new Color32(mask[i], 0, 0, 255); if (mask[i] != 0) on++; }
        if (on == 0)
        {
            Debug.LogWarning($"[Factory] {name} flags in the owner's colour: no texel of the {mw}x{mh} mask is the flag's alone - nothing is tinted (the flag stays pale). A larger Atlas size gives the flag more texels.");
            return null;
        }
        // linear: the red channel is a weight, not a colour. Repeat, as the atlas is sampled.
        var tex = new Texture2D(mw, mh, TextureFormat.RGB24, false, true) { name = name + "_TintMask", wrapMode = TextureWrapMode.Repeat, filterMode = FilterMode.Bilinear };
        tex.SetPixels32(px);
        tex.Apply(false, false);
        EditorUtility.CompressTexture(tex, TextureFormat.DXT1, TextureCompressionQuality.Normal);   // MaskSide gives multiples of 4
        tex.Apply(false, false);
        Debug.Log($"[Factory] {name} flags in the owner's colour: mask {mw}x{mh}, {on} texel(s) on");
        return tex;
    }
}
