// GlbDisconnectedParts.Skin.cs - a skinned part fused in the pose the file's skeleton holds it (2026-12-27).
//
// A WW1 anti-tank gun, a Sketchfab download of an animated .fbx: one skin of 8 joints, 47 mesh parts, every one bound to
// it. The user split it in the Model Cutter, gave its parts five fuse letters and pressed Fuse: "it seems I'm unable to
// fuse" - every group was refused with "'Object_31' is skinned - fuse static parts only", as the fuse had refused any
// skinned part since its first day.
//
// WHICH POSE. A skinned part has two places. glTF draws it through its joints - vertex = sum of weight x (the joint's
// world matrix x its inverse bind matrix) x the stored position - and ignores the part's own node; that is what a
// viewer shows, what Blender's import shows once evaluated, and what HAF's own reader computes
// (HafTransforms.WorldPositions). The Workshop reads a part as its stored vertices placed by its own node: the UNPOSED
// part. On that gun the two differ by one lift of the whole model: every joint below the root stands 25.4898 above its
// bind place, the unposed gun hangs from Y = -25.34 to -8.94 and the posed one stands on the ground, from 0.15 to
// 16.55 (measured 2026-12-27, by hand: the joint matrices from the file, and Blender 5.1's import of it, whose
// evaluated boxes are the posed ones and whose mesh data the unposed ones). The fuse writes the POSED part: it is where
// the Vehicle Lab finds a part of that model that was left unfused, so a shell and the parts beside it stay together.
// A first cut fused the parts where the Workshop draws them: 25.49 below where the Lab's probe places an unfused part.
//
// HOW. The plan is not touched. A plan that meets a skinned part refuses it as before (SkinnedPartRefusal, the old
// words); FuseNodes and FuseGroups answer by planning again on the file's POSED TWIN: the same file, same nodes in the
// same places in the list, in which every skinned part is a static part whose stored vertices put it, through its own
// node, where the skeleton holds it (v' = inverse(node world) x posed v, the normal likewise), with no joint data.
// Every skinned part of the FILE is posed, not only the group's: a group's exposure tests read the parts round it, and
// they must stand in the same pose. The shell a plan makes is then appended to the file itself, whose other skinned
// parts keep their skin; the fused sources lose theirs with their mesh (ApplyPlan). A file whose groups hold no skinned
// part never reaches this file: it is read, planned and written as it always was, to the byte.
//
// THE BLEND is HafTransforms.BlendMatrix's, rule for rule: both influence sets, a weight of zero or less and a joint the
// skin does not have left out, the sum normalized when it is more than a millionth off 1, a vertex without weight on
// its first JOINTS_0 joint; a primitive without joint data in a mesh that has a skinned one rides joint 0; a mesh
// with no skinned primitive at all, or a skin that cannot be read, stays where its node places it. The children the
// Cutter split from one mesh point into their parent's vertex buffers: the posed buffers are made once for each set of
// source accessors, skin and node matrix and shared the same way, so the gather's "a buffer once, not once per part"
// holds on the twin as it does on the file.
//
// NOT DONE: the Workshop's own preview, size column, mirror finder, Plane Cut and Split still read a skinned part
// unposed. On a file whose skeleton stands in its bind pose that is the same place. On the gun it is not: fuse some of
// its parts, probe the output, and the shells are drawn 25.49 above the parts left unfused, though the Lab shows them
// together. The fuse report and the Fuser's status say how far, whenever it is more than nothing.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

public static partial class GlbDisconnectedParts
{
    /// <summary>A plan met a skinned part. The words are the refusal's of old; FuseNodes and FuseGroups plan again on the
    /// posed twin instead of passing it on.</summary>
    internal sealed class SkinnedPartRefusal : Exception   // (InvalidDataException, the refusal's type until now, is sealed)
    {
        public SkinnedPartRefusal(string message) : base(message) { }
    }

    /// <summary>A file's posed twin: every skinned mesh node a static one in the pose the file's joints stand in.</summary>
    internal sealed class PosedSkins
    {
        public byte[] Bytes;   // the twin (nodes, materials and every source accessor as in the file; meshes and accessors appended)
        public readonly Dictionary<int, int> SourceMeshOf = new Dictionary<int, int>();   // a posed copy's mesh -> the mesh of the file it was made from
        public readonly Dictionary<int, double> Moved = new Dictionary<int, double>();    // per skinned node: how far the farthest vertex its triangles name stands from where the node alone would place it
        public readonly Dictionary<int, string> Names = new Dictionary<int, string>();

    }

    /// <summary>A plan made on the twin, made ready for the file: its meshes named as the file numbers them, and what
    /// it fused of skinned parts said (Result.SkinnedPartsFused, SkinnedMoved and the report's line).</summary>
    static void DescribePosed(PosedSkins posed, FusePlan plan)
    {
        if (plan == null || plan.Empty || plan.Picked == null) return;
        if (plan.FusedMeshes != null) plan.FusedMeshes = new HashSet<int>(plan.FusedMeshes.Select(mi => posed.SourceMeshOf.TryGetValue(mi, out int of) ? of : mi));
        var skinned = plan.Picked.Where(posed.Moved.ContainsKey).ToList();
        if (skinned.Count == 0) return;
        double moved = skinned.Max(ni => posed.Moved[ni]);
        if (!(moved > 1e-5 * plan.Longest)) moved = 0;   // float noise of a skeleton in its bind pose is not a distance
        plan.Result.SkinnedPartsFused = skinned.Count; plan.Result.SkinnedMoved = moved;
        plan.SkinnedLine = SkinnedNote(skinned.Count, moved) + " (" + string.Join(", ", skinned.Take(8).Select(ni => posed.Names[ni])) + (skinned.Count > 8 ? ", ..." : "") + ")";
    }

    // the fuse report's line for a group that took skinned parts (the Fuser's status says it once for the run: WorkshopRules.SkinnedFuseSummary)
    static string SkinnedNote(int parts, double moved) => string.Format(System.Globalization.CultureInfo.InvariantCulture,
        "{0} skinned part(s) fused in the pose the file's skeleton holds them, where a glTF viewer and the Vehicle Lab show the model: {1}. The shell is a static part: it carries no joint weights, and the model's skeleton and animation no longer move it",
        parts, moved > 0 ? string.Format(System.Globalization.CultureInfo.InvariantCulture, "up to {0:0.####} from where the Workshop's preview draws them (it draws a skinned part unposed)", moved) : "where the Workshop's preview draws them too");

    /// <summary>
    /// The posed twin of a file (see the head of this file). Throws InvalidDataException, naming the part, for joint
    /// data the blend cannot read: more than eight influences a vertex, one of JOINTS_1 / WEIGHTS_1 without the other,
    /// a count that is not the positions', a skinned part under a node flattened to nothing.
    /// </summary>
    internal static PosedSkins PoseSkins(byte[] source)
    {
        if (source == null) throw new ArgumentNullException(nameof(source));
        Document document = Parse(source);
        JObject root = document.Root;
        JArray nodes = root["nodes"] as JArray ?? new JArray();
        JArray meshes = root["meshes"] as JArray ?? throw new InvalidDataException("GLB has no meshes array.");
        JArray skins = root["skins"] as JArray ?? new JArray();
        JArray buffers = root["buffers"] as JArray;
        Accessors reader = BinReader(document, root, out byte[] originalData);
        var bin = new List<byte>(originalData);
        var posed = new PosedSkins();
        int sourceMeshes = meshes.Count;

        var worldOf = new Dictionary<int, double[]>();
        double[] World(int ni) => worldOf.TryGetValue(ni, out double[] w) ? w : worldOf[ni] = NodeWorldMatrix(nodes, ni);
        var jointsOf = new Dictionary<int, double[][]>();   // per skin: jointWorld x inverseBind for each joint; null = a skin that cannot be read
        double[][] JointMatrices(int skinIndex)
        {
            if (jointsOf.TryGetValue(skinIndex, out double[][] done)) return done;
            double[][] jm = null;
            if (skinIndex >= 0 && skinIndex < skins.Count && skins[skinIndex] is JObject skin && skin["joints"] is JArray joints && joints.Count > 0)
            {
                jm = new double[joints.Count][];
                int ibmAcc = TryMeshIndex(skin["inverseBindMatrices"], out int a) ? a : -1;
                for (int j = 0; j < joints.Count; j++)
                {
                    int jn = joints[j].Value<int>();
                    if (jn < 0 || jn >= nodes.Count) throw new InvalidDataException("Skin " + skinIndex + " names joint node " + jn + ", which the file does not have.");
                    jm[j] = ibmAcc < 0 ? World(jn) : Mul(World(jn), reader.Matrix(ibmAcc, (uint)j));
                }
            }
            return jointsOf[skinIndex] = jm;
        }

        // per set of source accessors, skin and node matrix: the posed POSITION and NORMAL accessors and each vertex's distance
        var posedAccessors = new Dictionary<string, (int pos, int nrm, float[] moved)>();
        var posedMeshes = new Dictionary<string, int>();
        var inv = System.Globalization.CultureInfo.InvariantCulture;
        var blend = new double[16]; var element = new double[4];
        for (int ni = 0; ni < nodes.Count; ni++)
        {
            if (!(nodes[ni] is JObject node) || node["skin"] == null || !TryMeshIndex(node["mesh"], out int mi)) continue;
            string name = (string)node["name"] ?? ("node " + ni);
            posed.Names[ni] = name; posed.Moved[ni] = 0;
            int skinIndex = TryMeshIndex(node["skin"], out int si) ? si : -1;
            node.Remove("skin");   // in the twin every such node is a static part, whatever follows
            if (mi < 0 || mi >= sourceMeshes || !(meshes[mi] is JObject mesh) || !(mesh["primitives"] is JArray primitives)) continue;
            double[][] jm = JointMatrices(skinIndex);
            if (jm == null) continue;   // a skin that cannot be read: the part stays where its node places it (HafTransforms.BlendJoints)
            bool HasJoints(JToken p) => p is JObject o && o["attributes"] is JObject at && at["JOINTS_0"] != null && at["WEIGHTS_0"] != null;
            if (!primitives.Any(HasJoints)) continue;   // a mesh with a skin and no joint data: where its node places it (as above)
            double[] world = World(ni);
            double[] back = InverseAffine(world) ?? throw new InvalidDataException("'" + name + "' is skinned under a node flattened to nothing — it has no pose to fuse.");
            string worldKey = string.Join(",", world.Select(x => x.ToString("R", inv)));
            string meshKey = mi + "|" + skinIndex + "|" + worldKey;
            double movedHere = 0;
            if (!posedMeshes.TryGetValue(meshKey, out int copyIndex))
            {
                var copy = (JObject)mesh.DeepClone(); var copyPrims = (JArray)copy["primitives"];
                for (int k = 0; k < copyPrims.Count; k++)
                {
                    if (!(copyPrims[k] is JObject prim) || !(prim["attributes"] is JObject attrs) || attrs["POSITION"] == null) continue;
                    if (attrs["JOINTS_2"] != null || attrs["WEIGHTS_2"] != null) throw new InvalidDataException("'" + name + "' has more than eight influences per vertex (JOINTS_2) — the fuse does not carry them.");
                    if ((attrs["JOINTS_1"] == null) != (attrs["WEIGHTS_1"] == null)) throw new InvalidDataException("'" + name + "' has one of JOINTS_1 / WEIGHTS_1 without the other.");
                    int posAcc = attrs.Value<int>("POSITION"); int count = reader.Count(posAcc);
                    int nAcc = attrs["NORMAL"] == null ? -1 : attrs.Value<int>("NORMAL");
                    if (nAcc >= 0 && reader.Count(nAcc) != count) nAcc = -1;   // the gather does not read such normals either: they are left as they are
                    bool skinnedPrim = HasJoints(prim);
                    int j0 = skinnedPrim ? attrs.Value<int>("JOINTS_0") : -1, w0 = skinnedPrim ? attrs.Value<int>("WEIGHTS_0") : -1;
                    int j1 = skinnedPrim && attrs["JOINTS_1"] != null ? attrs.Value<int>("JOINTS_1") : -1, w1 = j1 >= 0 ? attrs.Value<int>("WEIGHTS_1") : -1;
                    foreach (int acc in new[] { j0, w0, j1, w1 })
                        if (acc >= 0 && reader.Count(acc) != count) throw new InvalidDataException("'" + name + "' has joint data for " + reader.Count(acc) + " vertices and positions for " + count + ".");
                    string key = posAcc + "|" + nAcc + "|" + j0 + "|" + w0 + "|" + j1 + "|" + w1 + "|" + skinIndex + "|" + worldKey;
                    if (!posedAccessors.TryGetValue(key, out var made))
                    {
                        var positions = new List<float>(Math.Max(0, count) * 3); var normals = nAcc >= 0 ? new List<float>(Math.Max(0, count) * 3) : null;
                        var moved = new float[Math.Max(0, count)];
                        for (uint v = 0; v < count; v++)
                        {
                            double[] m = jm[0];   // a primitive without joint data beside a skinned one rides joint 0 (HafTransforms.BlendMatrices)
                            if (skinnedPrim)
                            {
                                Array.Clear(blend, 0, 16); double sum = 0; int first = -1;
                                for (int set = 0; set < 2; set++)
                                {
                                    int ja = set == 0 ? j0 : j1, wa = set == 0 ? w0 : w1;
                                    if (ja < 0) continue;
                                    reader.Vector(ja, v, 4, element); int a0 = (int)element[0], a1 = (int)element[1], a2 = (int)element[2], a3 = (int)element[3];
                                    if (set == 0) first = a0;
                                    reader.Vector(wa, v, 4, element);
                                    for (int i = 0; i < 4; i++)
                                    {
                                        double w = element[i]; int j = i == 0 ? a0 : i == 1 ? a1 : i == 2 ? a2 : a3;
                                        if (!(w > 0) || j < 0 || j >= jm.Length) continue;
                                        double[] joint = jm[j];
                                        for (int e = 0; e < 16; e++) blend[e] += w * joint[e];
                                        sum += w;
                                    }
                                }
                                if (!(sum > 0)) m = jm[first >= 0 && first < jm.Length ? first : 0];
                                else { if (Math.Abs(sum - 1.0) > 1e-6) for (int e = 0; e < 16; e++) blend[e] /= sum; m = blend; }
                            }
                            Vec3 stored = reader.Position(posAcc, v);
                            Vec3 held = XForm(m, stored), drawn = XForm(world, stored), local = XForm(back, held);
                            positions.Add((float)local.X); positions.Add((float)local.Y); positions.Add((float)local.Z);
                            moved[v] = (float)Math.Sqrt((held.X - drawn.X) * (held.X - drawn.X) + (held.Y - drawn.Y) * (held.Y - drawn.Y) + (held.Z - drawn.Z) * (held.Z - drawn.Z));
                            if (normals != null)
                            {
                                reader.Vector(nAcc, v, 3, element);
                                // the normal through the blend (its inverse transpose), then back through the node so that the
                                // gather's inverse transpose of the node's matrix gives it again: n' = transpose(world) x n
                                Vec3 n = XFormDir(NormalMatrix(m), new Vec3 { X = element[0], Y = element[1], Z = element[2] });
                                Vec3 nl = FUnit(new Vec3 { X = world[0] * n.X + world[1] * n.Y + world[2] * n.Z, Y = world[4] * n.X + world[5] * n.Y + world[6] * n.Z, Z = world[8] * n.X + world[9] * n.Y + world[10] * n.Z });
                                normals.Add((float)nl.X); normals.Add((float)nl.Y); normals.Add((float)nl.Z);
                            }
                        }
                        made = (AppendFloats(root, bin, positions, 3, "VEC3", true), normals == null ? -1 : AppendFloats(root, bin, normals, 3, "VEC3", false), moved);
                        posedAccessors[key] = made;
                    }
                    attrs["POSITION"] = made.pos;
                    if (made.nrm >= 0) attrs["NORMAL"] = made.nrm;
                    foreach (string jointData in attrs.Properties().Select(x => x.Name).Where(x => x.StartsWith("JOINTS_", StringComparison.Ordinal) || x.StartsWith("WEIGHTS_", StringComparison.Ordinal)).ToList()) attrs.Remove(jointData);
                }
                copyIndex = meshes.Count; meshes.Add(copy);
                posed.SourceMeshOf[copyIndex] = mi; posedMeshes[meshKey] = copyIndex;
            }
            node["mesh"] = copyIndex;
            // how far THIS part moved: over the vertices its own triangles name (a child the Cutter split points into its parent's whole buffer)
            var copyPrimitives = (JArray)((JObject)meshes[copyIndex])["primitives"];
            for (int k = 0; k < primitives.Count; k++)
            {
                if (!(primitives[k] is JObject prim) || !(prim["attributes"] is JObject attrs) || attrs["POSITION"] == null) continue;
                int madePos = ((JObject)copyPrimitives[k])["attributes"].Value<int>("POSITION");
                float[] moved = posedAccessors.Values.First(x => x.pos == madePos).moved;
                if (prim["indices"] == null) { foreach (float d in moved) if (d > movedHere) movedHere = d; continue; }
                int indexAcc = prim.Value<int>("indices"); int indexCount = reader.Count(indexAcc);
                for (uint i = 0; i < indexCount; i++) { uint v = reader.Index(indexAcc, i); if (v < moved.Length && moved[v] > movedHere) movedHere = moved[v]; }
            }
            posed.Moved[ni] = movedHere;
        }
        if (buffers != null && buffers.Count > 0) buffers[0]["byteLength"] = bin.Count;
        document.Chunks[document.BinIndex].Data = bin.ToArray();
        posed.Bytes = WriteAsIs(document);
        return posed;
    }

    // The document as it stands: no compaction (Write leaves out what no node uses, and the twin's meshes must keep the
    // numbers the file gave them - SourceMeshOf). Never a file on disk: the twin is read by the plans and dropped.
    static byte[] WriteAsIs(Document document)
    {
        document.Chunks[document.JsonIndex].Data = Pad(Encoding.UTF8.GetBytes(document.Root.ToString(Formatting.None)), 0x20);
        document.Chunks[document.BinIndex].Data = Pad(document.Chunks[document.BinIndex].Data, 0x00);
        long total = 12 + document.Chunks.Sum(c => 8L + c.Data.Length);
        if (total > uint.MaxValue) throw new InvalidDataException("The posed copy of the file exceeds the 4 GiB container limit.");
        var output = new byte[(int)total];
        WriteUInt32(output, 0, Magic); WriteUInt32(output, 4, 2); WriteUInt32(output, 8, (uint)total);
        int offset = 12;
        foreach (Chunk chunk in document.Chunks)
        {
            WriteUInt32(output, offset, (uint)chunk.Data.Length); WriteUInt32(output, offset + 4, chunk.Type);
            Buffer.BlockCopy(chunk.Data, 0, output, offset + 8, chunk.Data.Length);
            offset += 8 + chunk.Data.Length;
        }
        return output;
    }

    // the inverse of an affine column-major matrix (its last row 0 0 0 1); null when its 3x3 has no inverse
    static double[] InverseAffine(double[] m)
    {
        double det = Det3(m);
        if (!(Math.Abs(det) > 1e-18) || double.IsInfinity(det)) return null;
        double a = m[0], b = m[4], c = m[8], d = m[1], e = m[5], f = m[9], g = m[2], h = m[6], i = m[10];   // rows [a b c; d e f; g h i]
        double[] r = Identity();
        r[0] = (e * i - f * h) / det; r[4] = (c * h - b * i) / det; r[8] = (b * f - c * e) / det;
        r[1] = (f * g - d * i) / det; r[5] = (a * i - c * g) / det; r[9] = (c * d - a * f) / det;
        r[2] = (d * h - e * g) / det; r[6] = (b * g - a * h) / det; r[10] = (a * e - b * d) / det;
        r[12] = -(r[0] * m[12] + r[4] * m[13] + r[8] * m[14]);
        r[13] = -(r[1] * m[12] + r[5] * m[13] + r[9] * m[14]);
        r[14] = -(r[2] * m[12] + r[6] * m[13] + r[10] * m[14]);
        return r;
    }
}
