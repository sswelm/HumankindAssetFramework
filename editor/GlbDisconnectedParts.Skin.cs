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
// same places in the list, with skinned positions and normals stored directly in world space and joint data removed.
// The fuse cache uses identity for those mesh buffers while keeping the original hierarchy for other nodes.
// Every skinned part of the FILE is posed, not only the group's: a group's exposure tests read the parts round it, and
// they must stand in the same pose. The shell a plan makes is then appended to the file itself, whose other skinned
// parts keep their skin; the fused sources lose theirs with their mesh (ApplyPlan). A file whose groups hold no skinned
// part never reaches this file: it is read, planned and written as it always was, to the byte.
//
// THE POSE is the one HAF's reader and the Lab's probe evaluate (HafTransforms.PoseAt, VehicleProbe: "animation 0 at
// time 0"): each joint's translation, rotation and scale as the file's FIRST animation has them at time 0 - the
// channel's first key, a CUBICSPLINE key's value - and the node's stored transform where that animation has no channel
// or the file no animation. On the gun the two are the same pose (every first key is the stored value); a first cut
// read the stored transforms alone, and a file whose first clip starts elsewhere then got its shells where the Lab
// does not look for the parts (review of PR #415). The part's OWN node is read as stored, as the gather reads it.
//
// A MIRRORED NODE REVERSES NOTHING HERE. A posed part is placed by its joints, so the gather and the ray tree wind
// it as stored, as the Lab's probe does (VehicleProbe.Visibility.cs: a skinned part is never `Mirrored`). The first cut
// reversed it like a static part's and wrote a sound sheet inside out (same review). Whether the MODEL hangs under a
// mirror ("no plain part to ask") is still asked of every part's node, a posed part's included.
//
// WHAT CANNOT BE POSED. A part of a GROUP whose joint data the blend cannot read is refused by name (PoseRefused). A
// skinned part in NO group is only something for the groups to be judged against: when it cannot be read it stays
// where its node places it - as every such part was read until this change - and the report says so, once.
//
// THE BLEND is HafTransforms.BlendMatrix's, rule for rule: both influence sets, a weight of zero or less and a joint the
// skin does not have left out, the sum normalized when it is more than a millionth off 1, a vertex without weight on
// its first JOINTS_0 joint; a primitive without joint data in a mesh that has a skinned one rides joint 0; a mesh
// with no skinned primitive at all, or a skin that cannot be read, is handled as unposeable. The children the
// Cutter split from one mesh point into their parent's vertex buffers: the posed buffers are made once for each set of
// source accessors and skin and shared the same way, so the gather's "a buffer once, not once per part"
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
    /// <summary>A plan met a skinned part. The words are the refusal's of old; FuseNodes and FuseGroups plan on the
    /// posed twin instead of passing it on.</summary>
    internal sealed class SkinnedPartRefusal : Exception   // (InvalidDataException, the refusal's type until now, is sealed)
    {
        public SkinnedPartRefusal(string message) : base(message) { }
    }

    /// <summary>A file's posed twin: every skinned mesh node a static one in the pose the file's joints stand in.</summary>
    internal sealed class PosedSkins
    {
        public byte[] Bytes;   // the twin (nodes, materials and every source accessor as in the file; meshes and accessors appended)
        public readonly HashSet<int> Nodes = new HashSet<int>();   // mesh buffers stored in world space
        public readonly Dictionary<int, int> SourceMeshOf = new Dictionary<int, int>();   // a posed copy's mesh -> the mesh of the file it was made from
        public readonly Dictionary<int, double> Moved = new Dictionary<int, double>();    // per skinned node: how far the farthest vertex its triangles name stands from where the node alone would place it
        public readonly Dictionary<int, string> Names = new Dictionary<int, string>();
        public readonly List<string> LeftUnposed = new List<string>();   // skinned parts in no group that could not be read: left where their nodes place them
    }

    const string PoseRefusalKey = "haf.pose-refused";

    /// <summary>Was this the fuse refusing a skinned part of a group because its joint data cannot be read?</summary>
    public static bool PoseRefused(Exception e) => e is InvalidDataException && e.Data.Contains(PoseRefusalKey);

    static InvalidDataException PoseRefusal(string name, string what)
    {
        var e = new InvalidDataException("'" + name + "' " + what);
        e.Data[PoseRefusalKey] = true;
        return e;
    }

    static bool UnreadablePoseData(Exception e) => e is InvalidDataException || e is FormatException || e is InvalidCastException
        || e is ArgumentException || e is OverflowException || e is InvalidOperationException;

    /// <summary>A plan made on the twin, made ready for the file: its meshes named as the file numbers them, and what
    /// it fused of skinned parts said (Result.SkinnedPartsFused, SkinnedMoved and the report's line). `sayUnposed`: this
    /// plan carries the run's one line about the parts in no group that were left unposed.</summary>
    static void DescribePosed(PosedSkins posed, FusePlan plan, bool sayUnposed)
    {
        if (plan == null || plan.Empty || plan.Picked == null) return;
        if (plan.FusedMeshes != null) plan.FusedMeshes = new HashSet<int>(plan.FusedMeshes.Select(mi => posed.SourceMeshOf.TryGetValue(mi, out int of) ? of : mi));
        if (sayUnposed && posed.LeftUnposed.Count > 0)
            plan.UnposedLine = string.Format(System.Globalization.CultureInfo.InvariantCulture,
                "{0} skinned part(s) in no group could not be posed and were read where their own nodes place them, as before: {1}",
                posed.LeftUnposed.Count, string.Join("; ", posed.LeftUnposed.Take(4)) + (posed.LeftUnposed.Count > 4 ? "; ..." : ""));
        var skinned = plan.Picked.Where(posed.Moved.ContainsKey).ToList();
        if (skinned.Count == 0) return;
        double moved = skinned.Max(ni => posed.Moved[ni]);
        if (!(moved > 1e-5 * plan.Longest)) moved = 0;   // float noise of a skeleton in its bind pose is not a distance
        plan.Result.SkinnedPartsFused = skinned.Count; plan.Result.SkinnedMoved = moved;
        plan.SkinnedLine = SkinnedNote(skinned.Count, moved) + " (" + string.Join(", ", skinned.Take(8).Select(ni => posed.Names[ni])) + (skinned.Count > 8 ? ", ..." : "") + ")";
    }

    // the fuse report's line for a group that took skinned parts (the Fuser's status says it once for the run: WorkshopRules.SkinnedFuseSummary)
    static string SkinnedNote(int parts, double moved) => string.Format(System.Globalization.CultureInfo.InvariantCulture,
        "{0} skinned part(s) fused in the pose the file's skeleton holds them (its first clip at its start), where a glTF viewer and the Vehicle Lab show the model: {1}. The shell is a static part: it carries no joint weights, and the model's skeleton and animation no longer move it",
        parts, moved > 0 ? string.Format(System.Globalization.CultureInfo.InvariantCulture, "up to {0:0.####} from where the Workshop's preview draws them (it draws a skinned part unposed)", moved) : "where the Workshop's preview draws them too");

    /// <summary>
    /// Each node's local matrix in the pose of the file's first animation at time 0, or null for a node that animation
    /// does not touch (HafTransforms.PoseAt(m, 0, 0), from the JSON): the value of the channel's key at time 0 - the
    /// last key whose time is not after 0, the first one in a file that keeps glTF's rule of times from 0 up; of a
    /// CUBICSPLINE key its value, between the tangents - over the node's stored translation, rotation and scale (of a
    /// node stored as a matrix: its translation, and no rotation or scale, as that reader has it). A later channel of
    /// the same node and path wins. Unreadable channels are reported when a skin uses their target's transform.
    /// </summary>
    static Dictionary<int, double[]> ClipStartLocals(JObject root, JArray nodes, Accessors reader, Dictionary<int, Exception> unreadable)
    {
        var locals = new Dictionary<int, double[]>();
        if (!((root["animations"] as JArray)?.FirstOrDefault() is JObject animation) || !(animation["channels"] is JArray channels)) return locals;
        JArray samplers = animation["samplers"] as JArray ?? new JArray();
        var t = new Dictionary<int, double[]>(); var r = new Dictionary<int, double[]>(); var s = new Dictionary<int, double[]>();
        foreach (JObject channel in channels.OfType<JObject>())
        {
            if (!(channel["target"] is JObject target) || !TryMeshIndex(target["node"], out int ni) || ni < 0 || ni >= nodes.Count) continue;
            string path = (string)target["path"]; int components = path == "rotation" ? 4 : path == "translation" || path == "scale" ? 3 : 0;
            if (components == 0) continue;
            try
            {
                if (!TryMeshIndex(channel["sampler"], out int si) || si < 0 || si >= samplers.Count || !(samplers[si] is JObject sampler))
                    throw new InvalidDataException("Animation channel references a missing sampler.");
                if (!TryMeshIndex(sampler["input"], out int input) || !TryMeshIndex(sampler["output"], out int output))
                    throw new InvalidDataException("Animation sampler has an invalid accessor index.");
                int keys = reader.Count(input);
                if (keys <= 0) throw new InvalidDataException("Animation sampler has no keyframes.");
                reader.Vector(input, 0, 1);
                int key = 0;
                while (key + 1 < keys && reader.Vector(input, (uint)(key + 1), 1)[0] <= 0.0) key++;
                bool cubic = (string)sampler["interpolation"] == "CUBICSPLINE";
                double[] value = reader.Vector(output, (uint)(cubic ? key * 3 + 1 : key), components);
                if (value.Length != components) throw new InvalidDataException("Animation output has the wrong number of components.");
                (path == "rotation" ? r : path == "translation" ? t : s)[ni] = value;
            }
            catch (Exception e) when (UnreadablePoseData(e))
            {
                unreadable[ni] = e;
            }
        }
        foreach (int ni in t.Keys.Concat(r.Keys).Concat(s.Keys).Distinct().ToList())
        {
            if (unreadable.ContainsKey(ni)) continue;
            try
            {
                var node = nodes[ni] as JObject; var posedNode = new JObject();
                bool matrix = node?["matrix"] is JArray m16 && m16.Count == 16;
                posedNode["translation"] = t.TryGetValue(ni, out double[] tv) ? new JArray(tv) : matrix ? new JArray(((JArray)node["matrix"]).Skip(12).Take(3)) : node?["translation"]?.DeepClone();
                posedNode["rotation"] = r.TryGetValue(ni, out double[] rv) ? new JArray(rv) : matrix ? null : node?["rotation"]?.DeepClone();
                posedNode["scale"] = s.TryGetValue(ni, out double[] sv) ? new JArray(sv) : matrix ? null : node?["scale"]?.DeepClone();
                locals[ni] = LocalMatrix(posedNode);
            }
            catch (Exception e) when (UnreadablePoseData(e))
            {
                unreadable[ni] = e;
            }
        }
        return locals;
    }

    /// <summary>
    /// The posed twin of a file (see the head of this file). `picked`: the nodes the fuse's groups name. For one of
    /// those, joint data the blend cannot read throws an InvalidDataException that names the part (PoseRefused): more
    /// than eight influences a vertex, one of JOINTS_1 / WEIGHTS_1 without the other, a count that is not the
    /// positions', or an accessor that cannot be read. Any other skinned part that
    /// cannot be read is left where its node places it and listed (LeftUnposed).
    /// </summary>
    internal static PosedSkins PoseSkins(byte[] source, ISet<int> picked)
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

        // the joints' world matrices in the pose (the first clip's start over the stored transforms); a part's own node as stored
        var parentOf = new Dictionary<int, int>();
        for (int i = 0; i < nodes.Count; i++)
            if ((nodes[i] as JObject)?["children"] is JArray kids)
                foreach (JToken kid in kids) { if (TryMeshIndex(kid, out int ci) && !parentOf.ContainsKey(ci)) parentOf.Add(ci, i); }   // the first parent that names it, as NodeWorldMatrix reads it
        Dictionary<int, double[]> clipStart = null;
        var unreadableChannels = new Dictionary<int, Exception>();
        var posedWorldOf = new Dictionary<int, double[]>();
        double[] PosedWorld(int ni)
        {
            if (posedWorldOf.TryGetValue(ni, out double[] known)) return known;
            if (clipStart == null) clipStart = ClipStartLocals(root, nodes, reader, unreadableChannels);
            var chain = new List<int>(); var seen = new HashSet<int>(); int walk = ni;
            while (true)
            {
                if (!seen.Add(walk)) throw new InvalidDataException("Node parent chain contains a cycle.");
                if (unreadableChannels.TryGetValue(walk, out Exception error))
                    throw new InvalidDataException("Cannot read the first animation for node " + walk + ": " + error.Message, error);
                chain.Add(walk);
                if (!parentOf.TryGetValue(walk, out walk)) break;
            }
            double[] world = Identity();
            for (int i = chain.Count - 1; i >= 0; i--) world = Mul(world, clipStart.TryGetValue(chain[i], out double[] local) ? local : LocalMatrix(nodes[chain[i]] as JObject));
            return posedWorldOf[ni] = world;
        }
        var jointsOf = new Dictionary<int, double[][]>();   // per skin: jointWorld x inverseBind for each joint; null = a skin that cannot pose anything
        double[][] JointMatrices(int skinIndex)
        {
            if (jointsOf.TryGetValue(skinIndex, out double[][] done)) return done;
            double[][] jm = null;
            if (skinIndex >= 0 && skinIndex < skins.Count && skins[skinIndex] is JObject skin && skin["joints"] is JArray joints && joints.Count > 0)
            {
                jm = new double[joints.Count][];
                int ibmAcc = -1;
                if (skin["inverseBindMatrices"] != null && (!TryMeshIndex(skin["inverseBindMatrices"], out ibmAcc) || ibmAcc < 0))
                    throw new InvalidDataException("Invalid inverseBindMatrices accessor index.");
                for (int j = 0; j < joints.Count; j++)
                {
                    if (!TryMeshIndex(joints[j], out int jn) || jn < 0 || jn >= nodes.Count) throw new InvalidDataException("skin " + skinIndex + " names a joint node the file does not have.");
                    jm[j] = ibmAcc < 0 ? PosedWorld(jn) : Mul(PosedWorld(jn), reader.Matrix(ibmAcc, (uint)j));
                }
            }
            return jointsOf[skinIndex] = jm;
        }

        // Share world-space buffers for the same source accessors and skin, including across split parts and instances.
        var posedAccessors = new Dictionary<string, (int pos, int nrm)>();
        var posedMeshes = new Dictionary<(int mesh, int skin), int>();
        var blend = new double[16]; var element = new double[4];
        var posedPositionBytes = new byte[12];

        // One skinned node: its posed mesh copy and how far its geometry moved relative to the preview.
        int PoseNode(int ni, int mi, int skinIndex, string name, out double movedHere)
        {
            movedHere = 0;
            if (mi < 0 || mi >= sourceMeshes || !(meshes[mi] is JObject mesh) || !(mesh["primitives"] is JArray primitives))
                throw PoseRefusal(name, "references a mesh without primitives.");
            double[][] jm = JointMatrices(skinIndex);
            if (jm == null) throw PoseRefusal(name, "references a missing skin or a skin without joints.");
            bool HasJoints(JToken p) => p is JObject o && o["attributes"] is JObject at && at["JOINTS_0"] != null && at["WEIGHTS_0"] != null;
            if (!primitives.Any(HasJoints)) throw PoseRefusal(name, "has no primitive with both JOINTS_0 and WEIGHTS_0.");
            double[] world = NodeWorldMatrix(nodes, ni);
            var meshKey = (mi, skinIndex);
            if (!posedMeshes.TryGetValue(meshKey, out int copyIndex))
            {
                var copy = (JObject)mesh.DeepClone(); var copyPrims = (JArray)copy["primitives"];
                for (int k = 0; k < copyPrims.Count; k++)
                {
                    if (!(copyPrims[k] is JObject prim) || !(prim["attributes"] is JObject attrs) || attrs["POSITION"] == null) continue;
                    if (attrs["JOINTS_2"] != null || attrs["WEIGHTS_2"] != null) throw PoseRefusal(name, "has more than eight influences per vertex (JOINTS_2) — the fuse does not carry them.");
                    if ((attrs["JOINTS_0"] == null) != (attrs["WEIGHTS_0"] == null)) throw PoseRefusal(name, "has one of JOINTS_0 / WEIGHTS_0 without the other.");
                    if ((attrs["JOINTS_1"] == null) != (attrs["WEIGHTS_1"] == null)) throw PoseRefusal(name, "has one of JOINTS_1 / WEIGHTS_1 without the other.");
                    int posAcc = attrs.Value<int>("POSITION"); int count = reader.Count(posAcc);
                    int nAcc = attrs["NORMAL"] == null ? -1 : attrs.Value<int>("NORMAL");
                    if (nAcc >= 0 && reader.Count(nAcc) != count) nAcc = -1;   // the gather does not read such normals either: they are left as they are
                    bool skinnedPrim = HasJoints(prim);
                    if (!skinnedPrim && attrs["JOINTS_1"] != null) throw PoseRefusal(name, "has JOINTS_1 / WEIGHTS_1 without JOINTS_0 / WEIGHTS_0.");
                    int j0 = skinnedPrim ? attrs.Value<int>("JOINTS_0") : -1, w0 = skinnedPrim ? attrs.Value<int>("WEIGHTS_0") : -1;
                    int j1 = skinnedPrim && attrs["JOINTS_1"] != null ? attrs.Value<int>("JOINTS_1") : -1, w1 = j1 >= 0 ? attrs.Value<int>("WEIGHTS_1") : -1;
                    if (skinnedPrim && (j0 < 0 || w0 < 0 || (attrs["JOINTS_1"] != null && (j1 < 0 || w1 < 0))))
                        throw PoseRefusal(name, "references a negative joint data accessor index.");
                    foreach (int acc in new[] { j0, w0, j1, w1 })
                        if (acc >= 0 && reader.Count(acc) != count) throw PoseRefusal(name, "has joint data for " + reader.Count(acc) + " vertices and positions for " + count + ".");
                    string key = posAcc + "|" + nAcc + "|" + j0 + "|" + w0 + "|" + j1 + "|" + w1 + "|" + skinIndex;
                    if (!posedAccessors.TryGetValue(key, out var made))
                    {
                        if (count > 0) reader.Position(posAcc, (uint)(count - 1)); // check the BIN bounds before allocating
                        var positions = new List<float>(Math.Max(0, count) * 3); var normals = nAcc >= 0 ? new List<float>(Math.Max(0, count) * 3) : null;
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
                            Vec3 held = XForm(m, reader.Position(posAcc, v));
                            if (!(Math.Abs(held.X) <= float.MaxValue && Math.Abs(held.Y) <= float.MaxValue && Math.Abs(held.Z) <= float.MaxValue))
                                throw PoseRefusal(name, "has a posed position outside the range of a glTF float.");
                            positions.Add((float)held.X); positions.Add((float)held.Y); positions.Add((float)held.Z);
                            if (normals != null)
                            {
                                reader.Vector(nAcc, v, 3, element);
                                double[] n = HafTransforms.ApplyNormal(m, element[0], element[1], element[2]);
                                normals.Add((float)n[0]); normals.Add((float)n[1]); normals.Add((float)n[2]);
                            }
                        }
                        made = (AppendFloats(root, bin, positions, 3, "VEC3", true), normals == null ? -1 : AppendFloats(root, bin, normals, 3, "VEC3", false));
                        posedAccessors[key] = made;
                    }
                    attrs["POSITION"] = made.pos;
                    if (made.nrm >= 0) attrs["NORMAL"] = made.nrm;
                    foreach (string jointData in attrs.Properties().Select(x => x.Name).Where(x => x.StartsWith("JOINTS_", StringComparison.Ordinal) || x.StartsWith("WEIGHTS_", StringComparison.Ordinal)).ToList()) attrs.Remove(jointData);
                }
                copyIndex = meshes.Count; meshes.Add(copy);
                posed.SourceMeshOf[copyIndex] = mi; posedMeshes[meshKey] = copyIndex;
            }
            // how far THIS part moved: over the vertices its own triangles name (a child the Cutter split points into its parent's whole buffer)
            double maxDistanceSquared = 0;
            var copyPrimitives = (JArray)meshes[copyIndex]["primitives"];
            for (int k = 0; k < primitives.Count; k++)
            {
                if (!(primitives[k] is JObject prim) || !(prim["attributes"] is JObject attrs) || attrs["POSITION"] == null) continue;
                int posAcc = attrs.Value<int>("POSITION"), count = reader.Count(posAcc);
                int posedAcc = copyPrimitives[k]["attributes"].Value<int>("POSITION");
                int view = root["accessors"][posedAcc].Value<int>("bufferView");
                int offset = root["bufferViews"][view].Value<int>("byteOffset");
                int indexAcc = prim.Value<int?>("indices") ?? -1;
                int indexCount = indexAcc < 0 ? count : reader.Count(indexAcc);
                for (uint i = 0; i < indexCount; i++)
                {
                    uint v = indexAcc < 0 ? i : reader.Index(indexAcc, i);
                    if (v >= count) continue;
                    bin.CopyTo(offset + (int)v * 12, posedPositionBytes, 0, 12);
                    Vec3 drawn = XForm(world, reader.Position(posAcc, v));
                    var delta = new Vec3 { X = BitConverter.ToSingle(posedPositionBytes, 0) - drawn.X,
                        Y = BitConverter.ToSingle(posedPositionBytes, 4) - drawn.Y, Z = BitConverter.ToSingle(posedPositionBytes, 8) - drawn.Z };
                    maxDistanceSquared = Math.Max(maxDistanceSquared, FDot(delta, delta));
                }
            }
            movedHere = Math.Sqrt(maxDistanceSquared);
            return copyIndex;
        }

        for (int ni = 0; ni < nodes.Count; ni++)
        {
            if (!(nodes[ni] is JObject node) || node["skin"] == null || !TryMeshIndex(node["mesh"], out int mi)) continue;
            string name = (string)node["name"] ?? ("node " + ni);
            bool inGroup = picked != null && picked.Contains(ni);
            int skinIndex = TryMeshIndex(node["skin"], out int si) ? si : -1;
            node.Remove("skin");   // in the twin every such node is a static part, whatever follows
            int copyIndex; double movedHere;
            try { copyIndex = PoseNode(ni, mi, skinIndex, name, out movedHere); }
            catch (Exception e) when (UnreadablePoseData(e))
            {
                // A part of a group is refused, by name. A part in no group is only read: it stays where its node places it.
                if (inGroup) { if (PoseRefused(e)) throw; throw PoseRefusal(name, "is skinned and cannot be posed: " + e.Message); }
                posed.LeftUnposed.Add(PoseRefused(e) ? e.Message : "'" + name + "': " + e.Message);
                continue;
            }
            posed.Names[ni] = name; posed.Moved[ni] = movedHere;
            node["mesh"] = copyIndex;
            posed.Nodes.Add(ni);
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
        if (total > int.MaxValue) throw new InvalidDataException("The posed copy of the file is too large to hold in a byte array.");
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
}
