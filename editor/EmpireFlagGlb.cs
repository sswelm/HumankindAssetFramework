// EmpireFlagGlb.cs - the flag of a STATIC bake, marked in the model file before the converter sees it. No Unity
// (UniversalBaker calls these; Tests/EmpireFlagGlbTests.cs locks them).
//
// WHY (2026-12-15). "Flags in the owner's colour" found its flag by the rig's Flag bone, and a static bake has no rig:
// the converter evaluates the Vehicle Lab's GLB at its bind pose and writes plain geometry, grouped by material. The
// user's sailing ships - the models that carry the flags - are static bakes, so the box did nothing on them (seen in the
// game on the SailFrigate: registry flag mask 0,0,0,0, the flag grey).
//
// The Lab's GLB still names the flag: a part whose faces all ride the Flag bone. So before the converter runs, the faces
// of that part are moved to COPIES of their materials, named with a marker. The converter keeps a material's name, so
// the extracted model carries the mark through the OBJ, Unity's import and a reused extraction, and the atlas packer
// gives each marked material a cell of its own: texels no other part can use. The bake then masks those cells
// (EmpireFlagMask.CellCoverage). Only the file's JSON changes - two material indices and the appended copies; the
// binary chunk (vertices, images) is carried byte for byte, and the JSON is written with exact floats (the tests hold
// that to the bit) and read back against the edited tree before it is used.
//
// SET ASIDE, by name in the result's notes: a piece with only SOME faces on the Flag bone (it would need its index
// buffer split; the Lab writes one part per bone, so it does not make one) and a mesh two nodes share.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

/// <summary>Marks the Vehicle Lab's flag part in a GLB so a static bake can find it (UniversalBaker calls these).</summary>
public static class EmpireFlagGlb
{
    /// <summary>What a flag material's name starts with in the marked file.</summary>
    public const string Marker = "HAFFlag_";

    public sealed class Marked
    {
        /// <summary>The file with the flag's faces on materials of their own, or null: nothing was marked.</summary>
        public byte[] Glb;
        /// <summary>Pieces (glTF primitives) and faces moved to a marked material.</summary>
        public int Pieces, Faces;
        /// <summary>The marked materials' names, in the order they were appended.</summary>
        public readonly List<string> Materials = new List<string>();
        /// <summary>The material indices assigned by this marking pass.</summary>
        public readonly List<int> MaterialIndices = new List<int>();
        /// <summary>What carries a Flag bone and was left as it is, and why.</summary>
        public readonly List<string> Notes = new List<string>();
        /// <summary>True when the file has a joint the Lab would name Flag.</summary>
        public bool HasFlagBone;
    }

    /// <summary>
    /// True for the name the converter gives a marked material: "mat" + its index + "_" + the marker ("mat61_HAFFlag_Cloth").
    /// The index must also come from the marking pass that produced the extraction.
    /// </summary>
    public static bool IsFlagMaterial(string name, ISet<int> markedMaterials)
    {
        if (name == null || !name.StartsWith("mat", StringComparison.Ordinal)) return false;
        int i = 3;
        while (i < name.Length && name[i] >= '0' && name[i] <= '9') i++;
        return i > 3 && i < name.Length && name[i] == '_' &&
               string.CompareOrdinal(name, i + 1, Marker, 0, Marker.Length) == 0 &&
               int.TryParse(name.Substring(3, i - 3), NumberStyles.None, CultureInfo.InvariantCulture, out int index) &&
               markedMaterials.Contains(index);
    }

    /// <summary>
    /// Moves every piece whose faces ALL ride a Flag bone to a marked copy of its material. Throws what the reader throws
    /// for a file it does not read (InvalidDataException, by name).
    /// </summary>
    public static Marked Mark(byte[] glb)
    {
        var result = new Marked();
        var model = GlbReader.Read(glb);

        var users = new int[model.Meshes.Count];
        foreach (var node in model.Nodes) if (node.Mesh >= 0 && node.Mesh < users.Length) users[node.Mesh]++;

        var pieces = new List<KeyValuePair<int, int>>();   // mesh, primitive
        var taken = new HashSet<long>();
        foreach (var node in model.Nodes)
        {
            if (node.Mesh < 0 || node.Mesh >= model.Meshes.Count || node.Skin < 0 || node.Skin >= model.Skins.Count) continue;
            var joints = model.Skins[node.Skin].Joints;
            if (joints == null) continue;
            var flagJoint = new bool[joints.Length];
            bool any = false;
            for (int j = 0; j < joints.Length; j++)
            {
                int n = joints[j];
                flagJoint[j] = n >= 0 && n < model.Nodes.Count && EmpireFlagMask.IsFlagBone(model.Nodes[n].Name);
                any |= flagJoint[j];
            }
            if (!any) continue;
            result.HasFlagBone = true;

            var mesh = model.Meshes[node.Mesh];
            for (int pi = 0; pi < mesh.Primitives.Count; pi++)
            {
                var p = mesh.Primitives[pi];
                if (!p.Skinned) continue;
                var onFlag = new sbyte[p.VertexCount];   // 0 = not asked yet, 1 = on the Flag bone, -1 = not
                int faces = 0, flagFaces = 0;
                foreach (var t in p.Triangles())
                {
                    faces++;
                    if (OnFlag(p, flagJoint, onFlag, t.a) && OnFlag(p, flagJoint, onFlag, t.b) && OnFlag(p, flagJoint, onFlag, t.c)) flagFaces++;
                }
                if (flagFaces == 0) continue;
                string where = $"part '{node.Name}' piece {pi}";
                if (flagFaces < faces)
                {
                    result.Notes.Add($"{where}: {flagFaces} of {faces} face(s) ride the Flag bone. A piece is tinted only when all of its faces do, so it is left as it is");
                    continue;
                }
                if (users[node.Mesh] > 1)
                {
                    result.Notes.Add($"{where}: its mesh is used by {users[node.Mesh]} nodes, so it is left as it is");
                    continue;
                }
                if (!taken.Add(((long)node.Mesh << 32) | (uint)pi)) continue;
                pieces.Add(new KeyValuePair<int, int>(node.Mesh, pi));
                result.Pieces++;
                result.Faces += faces;
            }
        }
        if (pieces.Count == 0) return result;

        // ---- the file's JSON: the copies appended to `materials`, the flag pieces pointed at them ----
        Container(glb, out int jsonAt, out int jsonLength, out int end);
        var root = GlbReader.ParseObject(Encoding.UTF8.GetString(glb, jsonAt, jsonLength));
        var meshes = root["meshes"] as JArray;
        if (meshes == null || meshes.Count != model.Meshes.Count) throw new InvalidDataException("the flag marking read a different mesh list than the reader did");
        var materials = root["materials"] as JArray;
        if (materials == null) { materials = new JArray(); root["materials"] = materials; }
        var copyOf = new Dictionary<int, int>();
        foreach (var piece in pieces)
        {
            var primitives = meshes[piece.Key]["primitives"] as JArray;
            if (primitives == null || primitives.Count != model.Meshes[piece.Key].Primitives.Count)
                throw new InvalidDataException("the flag marking read a different piece list than the reader did");
            var primitive = (JObject)primitives[piece.Value];
            int source = model.Meshes[piece.Key].Primitives[piece.Value].Material;
            if (source >= materials.Count) throw new InvalidDataException($"a flag piece names material {source}, the file has {materials.Count}");
            if (!copyOf.TryGetValue(source, out int copy))
            {
                var made = source >= 0 ? (JObject)materials[source].DeepClone() : new JObject();
                string name = Marker + (source >= 0 ? (string)made["name"] ?? "" : "default");
                made["name"] = name;
                materials.Add(made);
                copy = materials.Count - 1;
                copyOf[source] = copy;
                result.Materials.Add(name);
                result.MaterialIndices.Add(copy);
            }
            primitive["material"] = copy;
        }

        var text = new StringBuilder(jsonLength + 256 * copyOf.Count);
        Write(text, root);
        string json = text.ToString();
        // A guard on the text's shape and values: read back as the reader reads it and held against the edited tree. It
        // does not see a float's last bit or the sign of zero; the writer's exactness is what the tests hold.
        if (!JToken.DeepEquals(GlbReader.ParseObject(json), root)) throw new InvalidDataException("the flag marking could not write the file's JSON back exactly");

        var jsonBytes = Encoding.UTF8.GetBytes(json);
        int pad = (4 - jsonBytes.Length % 4) % 4;
        int rest = end - (jsonAt + jsonLength);          // every chunk after the JSON, as it is
        var output = new byte[12 + 8 + jsonBytes.Length + pad + rest];
        Buffer.BlockCopy(glb, 0, output, 0, 8);           // magic, version
        PutUInt(output, 8, (uint)output.Length);
        PutUInt(output, 12, (uint)(jsonBytes.Length + pad));
        Buffer.BlockCopy(glb, jsonAt - 4, output, 16, 4); // the JSON chunk's type
        Buffer.BlockCopy(jsonBytes, 0, output, 20, jsonBytes.Length);
        for (int i = 0; i < pad; i++) output[20 + jsonBytes.Length + i] = 0x20;
        Buffer.BlockCopy(glb, jsonAt + jsonLength, output, 20 + jsonBytes.Length + pad, rest);
        result.Glb = output;
        return result;
    }

    // More than half of a vertex's weight on Flag joints: the rule of the animated bake (EmpireFlagBake.Collect).
    static bool OnFlag(HafPrimitive p, bool[] flagJoint, sbyte[] known, int vertex)
    {
        if ((uint)vertex >= (uint)known.Length) return false;
        if (known[vertex] != 0) return known[vertex] > 0;
        float weight = Sum(p.Joints, p.Weights, flagJoint, vertex) + Sum(p.Joints1, p.Weights1, flagJoint, vertex);
        known[vertex] = (sbyte)(weight > 0.5f ? 1 : -1);
        return weight > 0.5f;
    }

    static float Sum(ushort[] joints, float[] weights, bool[] flagJoint, int vertex)
    {
        if (joints == null || weights == null || 4 * vertex + 3 >= joints.Length || 4 * vertex + 3 >= weights.Length) return 0f;
        float sum = 0f;
        for (int k = 0; k < 4; k++)
        {
            int joint = joints[4 * vertex + k];
            if (joint < flagJoint.Length && flagJoint[joint]) sum += weights[4 * vertex + k];
        }
        return sum;
    }

    // The first chunk of a GLB the reader has already accepted: where its JSON lies and where the file's content ends.
    static void Container(byte[] glb, out int jsonAt, out int jsonLength, out int end)
    {
        if (glb == null || glb.Length < 20) throw new InvalidDataException("not a GLB");
        end = (int)Math.Min(BitConverter.ToUInt32(glb, 8), (uint)glb.Length);
        uint length = BitConverter.ToUInt32(glb, 12), type = BitConverter.ToUInt32(glb, 16);
        if (type != 0x4E4F534A) throw new InvalidDataException("the GLB's first chunk is not its JSON");
        if (20L + length > end) throw new InvalidDataException("the GLB's JSON chunk runs past the file");
        jsonAt = 20; jsonLength = (int)length;
    }

    static void PutUInt(byte[] to, int at, uint value)
    {
        to[at] = (byte)value; to[at + 1] = (byte)(value >> 8); to[at + 2] = (byte)(value >> 16); to[at + 3] = (byte)(value >> 24);
    }

    // The tree as JSON text: keys in the file's order, nothing dropped, a float as the shortest text that reads back to
    // the same double (PyFloatRepr - Newtonsoft's own "R" is not exact on every runtime the editor has).
    static void Write(StringBuilder text, JToken token)
    {
        switch (token.Type)
        {
            case JTokenType.Object:
                text.Append('{');
                bool first = true;
                foreach (var property in ((JObject)token).Properties())
                {
                    if (!first) text.Append(',');
                    first = false;
                    text.Append(JsonConvert.ToString(property.Name)).Append(':');
                    Write(text, property.Value);
                }
                text.Append('}');
                break;
            case JTokenType.Array:
                text.Append('[');
                bool start = true;
                foreach (var item in (JArray)token)
                {
                    if (!start) text.Append(',');
                    start = false;
                    Write(text, item);
                }
                text.Append(']');
                break;
            case JTokenType.Integer: text.Append(Convert.ToString(((JValue)token).Value, CultureInfo.InvariantCulture)); break;
            case JTokenType.Float: text.Append(PyFloatRepr.Repr((double)token)); break;
            case JTokenType.Boolean: text.Append((bool)token ? "true" : "false"); break;
            case JTokenType.String: text.Append(JsonConvert.ToString((string)token)); break;
            case JTokenType.Null: text.Append("null"); break;
            default: throw new InvalidDataException("the file's JSON holds a value the flag marking does not write: " + token.Type);
        }
    }
}
