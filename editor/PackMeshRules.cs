// PackMeshRules.cs — the ATTRIBUTE half of the Factory's "Pack mesh for the game" (2026-12-26, ninth review).
// QuadPairing.cs decides which vertices are copies and in which order the triangles are stored; it sees a vertex as a
// row of floats and answers with `Kept` (new vertex i is old vertex Kept[i]). The two seams between a Unity mesh and
// that kernel lived in UniversalBaker.PackForGame, where no test could reach them:
//   - the row itself (Records): which attributes and components say "these two vertices are the same". A component
//     left out merges vertices that differ in it - a dropped UV.v welds the two sides of an atlas tile edge, which is
//     exactly what the atlas fold (PR #395) writes;
//   - the rebuilt mesh (Rebuild): attribute i of the new mesh is attribute Kept[i] of the old one, for all five.
// The review planted `u[i].y -> u[i].x` in the first and `cu[i] = u[i]` in the second and every gate stayed green:
// only positions were compared by value. Both are here now, with the two guards of the same function (Plain,
// StillOverCeiling), and Tests/PackMeshRulesTests.cs holds every component and every attribute apart.
//
// Plain Unity STRUCTS only (Vector2/3/4, BoneWeight, the VertexAttribute enum): no Mesh, no native call, so the
// Tests project compiles this file as it is.
using System;
using UnityEngine;
using UnityEngine.Rendering;

public static class PackMeshRules
{
    /// <summary>The vertex attributes the pack compares and copies. A channel that does not cover the vertices (Unity
    /// answers an empty array for one the mesh does not carry) is absent: null here, not compared and not rebuilt.</summary>
    public sealed class Attributes
    {
        public readonly Vector3[] Vertices;
        public readonly Vector3[] Normals;
        public readonly Vector2[] Uv;
        public readonly Vector4[] Tangents;
        public readonly BoneWeight[] Weights;

        public Attributes(Vector3[] vertices, Vector3[] normals, Vector2[] uv, Vector4[] tangents, BoneWeight[] weights)
        {
            Vertices = vertices ?? throw new ArgumentNullException(nameof(vertices));
            int count = vertices.Length;
            Normals = normals != null && normals.Length == count ? normals : null;
            Uv = uv != null && uv.Length == count ? uv : null;
            Tangents = tangents != null && tangents.Length == count ? tangents : null;
            Weights = weights != null && weights.Length == count ? weights : null;
        }

        /// <summary>Floats to a vertex in Records: 3 for the position, 3 a normal, 2 a UV, 4 a tangent, 8 the bone
        /// weights (four weights, then four bone indices).</summary>
        public int Stride => 3 + (Normals != null ? 3 : 0) + (Uv != null ? 2 : 0) + (Tangents != null ? 4 : 0) + (Weights != null ? 8 : 0);

        /// <summary>Every attribute of every vertex as floats, Stride to a vertex, for QuadPairing.Pack: two vertices
        /// are copies only when ALL of these are equal bit for bit. Every component the mesh draws with is in the
        /// row - position, normal, both UV components, the tangent with its w (the bitangent's sign), each weight and
        /// each bone index.</summary>
        public float[] Records()
        {
            var v = Vertices; var n = Normals; var u = Uv; var t4 = Tangents; var bw = Weights;
            var records = new float[v.Length * Stride];
            for (int i = 0, o = 0; i < v.Length; i++)
            {
                records[o++] = v[i].x; records[o++] = v[i].y; records[o++] = v[i].z;
                if (n != null) { records[o++] = n[i].x; records[o++] = n[i].y; records[o++] = n[i].z; }
                if (u != null) { records[o++] = u[i].x; records[o++] = u[i].y; }
                if (t4 != null) { records[o++] = t4[i].x; records[o++] = t4[i].y; records[o++] = t4[i].z; records[o++] = t4[i].w; }
                if (bw != null)
                {
                    records[o++] = bw[i].weight0; records[o++] = bw[i].weight1; records[o++] = bw[i].weight2; records[o++] = bw[i].weight3;
                    records[o++] = bw[i].boneIndex0; records[o++] = bw[i].boneIndex1; records[o++] = bw[i].boneIndex2; records[o++] = bw[i].boneIndex3;
                }
            }
            return records;
        }

        /// <summary>The attributes of the merged mesh: vertex i of the answer is vertex kept[i] of this one, in every
        /// channel this one carries (QuadPairing.Packed.Kept).</summary>
        public Attributes Rebuild(int[] kept)
        {
            if (kept == null) throw new ArgumentNullException(nameof(kept));
            int k = kept.Length;
            var cv = new Vector3[k]; var cn = Normals != null ? new Vector3[k] : null; var cu = Uv != null ? new Vector2[k] : null;
            var ct4 = Tangents != null ? new Vector4[k] : null; var cbw = Weights != null ? new BoneWeight[k] : null;
            for (int i = 0; i < k; i++)
            {
                int o = kept[i];
                cv[i] = Vertices[o];
                if (cn != null) cn[i] = Normals[o];
                if (cu != null) cu[i] = Uv[o];
                if (ct4 != null) ct4[i] = Tangents[o];
                if (cbw != null) cbw[i] = Weights[o];
            }
            return new Attributes(cv, cn, cu, ct4, cbw);
        }
    }

    /// <summary>May the copies of this mesh be merged? Only when every channel it carries is one Attributes compares
    /// and Rebuild copies: no blend shapes, no vertex colours, no second to eighth UV set, a UV of at most two
    /// components and at most four bone influences (`Mesh.uv` and `Mesh.boneWeights` read no more). A mesh that is not
    /// plain keeps its vertices and only its triangle order changes. `has` and `dimension` are the mesh's
    /// HasVertexAttribute and GetVertexAttributeDimension.</summary>
    public static bool Plain(int blendShapeCount, Func<VertexAttribute, bool> has, Func<VertexAttribute, int> dimension)
    {
        if (blendShapeCount != 0) return false;
        if (has(VertexAttribute.Color)) return false;
        if (dimension(VertexAttribute.TexCoord0) > 2) return false;
        if (dimension(VertexAttribute.BlendWeight) > 4) return false;
        if (dimension(VertexAttribute.BlendIndices) > 4) return false;
        for (var a = VertexAttribute.TexCoord1; a <= VertexAttribute.TexCoord7; a++)
            if (has(a)) return false;
        return true;
    }

    /// <summary>A piece the pack would change, but that would still be over the draw ceiling: left as it is. Over the
    /// ceiling the SDK clips the tail of the STORED order, and a new order would clip scattered unpaired triangles
    /// instead of "the parts baked last" that the bake's warning names. At the ceiling exactly nothing is clipped.</summary>
    public static bool StillOverCeiling(bool changed, int quadsAfter, int quadCeiling) => changed && quadsAfter > quadCeiling;
}
