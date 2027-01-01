// GlbDisconnectedParts.FuseRun.cs — one fuse group planned, stage by stage (PlanFuse).
//
// Until 2026-12-27 this was ONE method, PlanFuseCore, of 2,280 lines: seven numbered stages and twenty-six local
// functions over some two hundred and forty local variables. The stages are methods now, run by Run() in the order
// they always ran, and what they share is the fields below, each listed under the stage that sets it. The code was
// MOVED, by a script that rewrote nothing but the declarations of what became a field (`var pos = ...` is `pos = ...`):
// the statements, their order and their comments are the method's. The dates and names in the comments say why each
// rule is there - most of them are a ship that came out wrong.
//
//   GlbDisconnectedParts.FuseRun.cs            the run, its fields; the file read, the gather, the weld distance
//   GlbDisconnectedParts.FuseRun.Weld.cs       2-3: weld classes, islands, mirrored parts, lap strips
//   GlbDisconnectedParts.FuseRun.Exposure.cs   what lies above, below and beside a face, against the whole model
//   GlbDisconnectedParts.FuseRun.Sheets.cs     4: orientation sheets, made consistent
//   GlbDisconnectedParts.FuseRun.Direction.cs  5: which way each sheet faces; hidden twins; layers lifted
//   GlbDisconnectedParts.FuseRun.Output.cs     the report; 6-7: normals and the written vertices
//
// A stage reads what earlier stages left and may be reordered only with that in mind: nothing here checks it.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Newtonsoft.Json.Linq;

public static partial class GlbDisconnectedParts
{
    sealed partial class FuseRun
    {
        // ---- what PlanFuse was asked
        readonly byte[] source; readonly IList<int> nodeIndices; readonly double weldFraction; readonly string fusedName;
        readonly bool checkMirrored; readonly bool? runVerdict; readonly bool liftLayers, cornerNormals, turnDoubleWalls;
        readonly List<IDisposable> native;   // what the plan must release when it ends (PlanFuse disposes it on every exit)
        readonly OccluderCache shared;       // the file's occluders read once for every group of a FuseGroups run; null for a single plan

        // ---- what the stages and their helpers share, under the stage that sets it
        // ReadFile
        System.Diagnostics.Stopwatch stageClock; List<string> timing; OccluderCache fileCache; JObject root; JArray nodes; JArray meshes;
        Accessors reader; FusePlan plan; Result result;
        // Gather
        List<int> picked; List<GatheredPrimitive> gathered; List<Vec3> pos; List<Vec3?> nrm; List<int> mat; List<double> uv; List<bool> hasUv;
        List<int> partOf; List<string> extraNames; List<int> extraComps; List<List<double>> extraValues; List<List<bool>> extraHas; List<int> tris;
        List<string> partNames; List<bool> partMirrored; List<bool> partCorrected; HashSet<int> fusedMeshes; int realCount; int faceCount;
        // KeepGhostVertices
        List<GhostBlock> ghostBlocks; int[] ghostWeight;
        // MeasureWeldDistance
        double[] mn; double[] mx; double longest; double rounding; double weld;
        // Weld
        int[] classes; bool[] twinFace;
        // FindIslands
        List<List<int>> allIslands; long[] fEdgeKeys; bool[] fEdgeDir; Dictionary<long, List<int>> fEdgeFaces; int collapsedFaces;
        // JudgeMirroredParts
        bool[] boxWouldUnreverse; bool ownVerdictOff; bool[] normalsWouldUnreverse;
        // FindStitchedParts
        string stitchedLine;
        // PrepareExposure
        Dictionary<long, List<int>>[] columns; double[] columnCells; Dictionary<long, List<int>>[] sideColumns; double[] sideCells;
        OccluderView occluders; double columnCell; double modelTop; double modelBottom; OccluderCache occluderCache; object columnsGate;
        HafNativeKernels.ColumnIndex columnIndex; HafNativeKernels.SideIndex sideIndex; double[] ladderFaces;
        Dictionary<HashSet<int>, int[]> skipArrays; sbyte[] exposedMemo; bool[] flipAtJudge; TriBvh ownFronts; object ownFrontsGate;
        bool[] ownNodeSkip;
        // FindSheets
        int lengthAxis; int widthAxis; double centreW; double bellyY; double floorY; bool[] flip; int sideJoinsKept; int islandsMadeConsistent;
        int islandsNotOrientable; int asAuthoredSheets; int doubleWallsTurned, doubleWallsLeft; int fromAboveKept; int reversalsVetoed; int sideReversalsVetoed; int undersidesKept;
        int[] partner; List<List<int>> sheets; int[] sheetOf; int[] parityOf; Dictionary<long, bool> edgeSame;
        // MakeSheetsConsistent
        string[] islandConflict; int[] joinMinor; bool[] notOrientable;
        // BuildTwinGrid
        int openJudged; int openReversed; int closedReversed; string[] islandRule; double twinReach; double twinCell; float twinPad;
        Dictionary<PositionKey, List<int>> twinCells; Dictionary<PositionKey, float[]> twinPacked; Vec3[] twinCentres; Vec3?[] twinUnit;
        double[] twinRadius; double[] twinBest; double[] twinProj; int[] twinBestG; System.Collections.Concurrent.ConcurrentBag<int[]> twinSeenPool;
        // MeasureTwins
        int[][] twinStats; bool[] deckDownSheet; bool[] doubleWallSheet; double[] twinDist; double[] twinStraight; int[] enclosingIsland;
        // LeaveOutHiddenTwins
        bool[] drop;
        // LiftLayersClear
        double[] layerShift;
        // Report
        string rewoundByPart; string largestIslands;
        // SignVertexNormals
        List<int>[] incident; Vec3[] finalNormal;
        // TurnCornerNormals
        bool[] otherSide;
        // EmitVertices
        Dictionary<int, FusePrimitive> primitiveOf; int[] vertexMap; int[] vertexMapOther; Dictionary<long, List<int>> reps;

        public FuseRun(byte[] source, IList<int> nodeIndices, double weldFraction, string fusedName, bool checkMirrored, bool? runVerdict, List<IDisposable> native, OccluderCache shared, bool liftLayers, bool cornerNormals, bool turnDoubleWalls)
        {
            this.source = source; this.nodeIndices = nodeIndices; this.weldFraction = weldFraction; this.fusedName = fusedName;
            this.checkMirrored = checkMirrored; this.runVerdict = runVerdict; this.native = native; this.shared = shared;
            this.liftLayers = liftLayers; this.cornerNormals = cornerNormals; this.turnDoubleWalls = turnDoubleWalls;
        }

        /// <summary>The plan, stage by stage. Each line is one stage; the words after it are the report's timing marks
        /// set in it (FusePlan.Timing). A mark charges everything since the mark before it, and two do not stand at
        /// a stage's end: "weld" is set inside Weld, before the classes move to their centroids, and "islands" is the
        /// first statement of FindStitchedParts - so "islands" is the rest of Weld, FindIslands and JudgeMirroredParts.</summary>
        public FusePlan Run()
        {
            ReadFile();                    // "parse"
            if (!Gather()) return plan;    // 1) no triangle in the chosen parts: the plan is Empty, and nothing below has anything to read
            KeepGhostVertices();
            MeasureWeldDistance();         // "gather"
            Weld();                        // 2) "weld"
            FindIslands();                 // 3)
            JudgeMirroredParts();          // 3b)
            FindStitchedParts();           // "islands", "stitched"
            PrepareExposure();
            FindSheets();                  // 4)
            MakeSheetsConsistent();        // "sheets"
            BuildTwinGrid();               // 5) "belly+twin grid"
            MeasureTwins();                // "twin stats"
            JudgeDirections();             // "direction"
            LeaveOutHiddenTwins();         // "hidden twins"
            LiftLayersClear();             // "layers", with the box ticked
            Report();                      // "report"
            SignVertexNormals();           // 6)
            TurnCornerNormals();           // "normals"
            EmitVertices();                // 7) "vertices"
            FillPlan();
            return plan;
        }

        void ReadFile()
        {
            if (source == null) throw new ArgumentNullException(nameof(source));
            if (nodeIndices == null || nodeIndices.Count == 0) throw new ArgumentException("Nothing to fuse — no node indices.", nameof(nodeIndices));
            if (double.IsNaN(weldFraction) || weldFraction < 0) throw new ArgumentOutOfRangeException(nameof(weldFraction));
            // stage timing for the report ("timing: parse 300 ms; gather 120 ms; weld 300 ms; …"): a 99,000-face group took 55 s on
            // 2026-09-18. Each mark is charged to the work since the previous one, the clock running from before the parse.
            stageClock = System.Diagnostics.Stopwatch.StartNew(); timing = new List<string>();
            // The file parsed ONCE per fuse and read by every group (2026-10-27: each of the Saleg's 22 groups parsed the 175 MB
            // file's JSON and copied its BIN for itself, 356 MB of garbage a group). The plan only reads the JSON - the groups'
            // meshes are applied to the caller's own document afterwards (ApplyPlan) - and each group has its own Accessors
            // (its layout cache is not shared). A lone group's cache parses here and reads its occluders from the same parse.
            fileCache = shared ?? new OccluderCache(source, nodeIndices.Distinct());
            Document document = fileCache.Document;
            root = document.Root;
            nodes = root["nodes"] as JArray ?? new JArray();
            meshes = root["meshes"] as JArray ?? throw new InvalidDataException("GLB has no meshes array.");
            byte[] originalData = fileCache.Bin;
            reader = new Accessors(root, originalData);
            plan = new FusePlan { NodeIndices = nodeIndices, FusedName = fusedName, CheckMirrored = checkMirrored, LiftLayers = liftLayers, CornerNormals = cornerNormals, TurnDoubleWalls = turnDoubleWalls }; result = plan.Result;
            Mark("parse");
        }

        void Mark(string what) { timing.Add(what + " " + stageClock.ElapsedMilliseconds.ToString(System.Globalization.CultureInfo.InvariantCulture) + " ms"); stageClock.Restart(); }

        // 1) gather every triangle of every chosen part in WORLD space, with normal / UV / material per vertex
        // Sized once (by what the indices can name; what is kept for the weld beside that is reserved in one step
        // after the gather) so that no list grows and copies itself on the way, and every vertex
        // attribute kept flat: the gather used to make a double[] per normal, UV and extra attribute of every vertex and
        // allocated 3.7 GB for the Saleg's Revenge's largest group (9.7 million vertices), garbage the editor's
        // stop-the-world collector made every other group wait for (measured 2026-10-27).
        // A BUFFER ONCE, NOT ONCE PER PART (2026-12-02, the Barbaros; user: "it almost caused a system crash").
        // The Workshop's Split writes every child as its own index accessor into the PARENT's vertex accessors, and the
        // gather copied a primitive's whole POSITION accessor: 2,035 children over six buffers, nearly all read as the
        // 138,456, 86,867 or 15,752 vertices of the buffer they point into. 242,683 vertices in the file, 178 million
        // gathered by the 20 groups between them (68,674,176 by the largest, written as 43,601), the editor at 24.6 GB on a 32 GB machine and Windows
        // paging. Now each primitive's indices are read first and only the vertices they name are gathered as the
        // part's own, in ascending order of their index: the order the written vertices always had.
        //   WHAT NO TRIANGLE NAMES WAS NEVER WRITTEN (step 7 drops it) BUT IT WAS WELDED: every copy stood in the
        //   lists, joined a weld class, weighed in its centroid and stretched `longest` - the weld distance, the
        //   coincidence radius, the twin reach, the lap distance - to the box of the whole buffer. Leaving those
        //   vertices out was the first cut of this change and 34 fused ships refused it: 16 came out different, HMS
        //   Roberts by 256 faces, the Espana with a normal turned over (docs/Testing.md). Whether a
        //   vertex of a part that is NOT in the group should weld the group is a question for its own change. Here
        //   the answer stays what it was: such vertices are kept ONCE per accessor and matrix, after the named ones
        //   (GhostVertices below), each with the number of copies the old gather held, and the weld sees the same
        //   places with the same weights. Named by no triangle, they are written nowhere and counted as no part's own.
        bool Gather()
        {
            picked = nodeIndices.Distinct().ToList();
            CountGathered(nodes, meshes, reader, picked, out int totalVertices, out int totalIndices);
            int[] usedStamp = null, usedSlot = null, usedList = null; int usedSerial = 0;   // per source vertex: the primitive that last named it, and its place in the lists; grown to the largest accessor read
            gathered = new List<GatheredPrimitive>();   // every primitive read, in the order read: the order the copies stood in
            pos = new List<Vec3>(totalVertices); nrm = new List<Vec3?>(totalVertices); mat = new List<int>(totalVertices);
            uv = new List<double>(2 * totalVertices); hasUv = new List<bool>(totalVertices);   // two per vertex, (0,0) where the part had no TEXCOORD_0
            partOf = new List<int>(totalVertices);   // which chosen part each vertex came from (the lap-strip warning below)
            // Every OTHER vertex attribute (COLOR_n, TEXCOORD_1.., custom _NAMEs) rides along untouched and takes part in
            // the merge decision — the first fuse silently dropped vertex colours and second UV sets (review of 3052ed0).
            // TANGENT is the one exception: it is derived from winding + UVs, both of which this pass may change, so it is
            // dropped with a warning and left for the importer to recompute. Stray JOINTS_n/WEIGHTS_n are skipped.
            extraNames = new List<string>(); extraComps = new List<int>();
            extraValues = new List<List<double>>(); extraHas = new List<List<bool>>();   // per extra attribute: its components per vertex, and whether the vertex's part carried it
            bool tangentsDropped = false;
            tris = new List<int>(totalIndices);
            partNames = new List<string>();
            partMirrored = new List<bool>();   // per part: its world transform mirrors (the gather reversed its winding)
            partCorrected = new List<bool>();  // this part already has standard indices from a previous fuse
            fusedMeshes = new HashSet<int>();
            int looseLeftOut = 0; var looseParts = new List<string>();   // LINES BESIDE TRIANGLES (TrianglePrimitivesAt): the fused mesh is triangles only
            foreach (int ni in picked)
            {
                JObject node = NodeWithMesh(nodes, ni, out int mi);
                string nodeName = (string)node["name"] ?? ("node " + ni);
                if (node["skin"] != null) throw new SkinnedPartRefusal("'" + nodeName + "' is skinned — fuse static parts only.");
                var mesh = meshes[mi] as JObject ?? throw new InvalidDataException("Mesh is not an object.");
                var primitives = mesh["primitives"] as JArray ?? throw new InvalidDataException("Mesh has no primitives.");
                double[] world = fileCache.MeshWorldMatrix(nodes, ni);
                // glTF: a node whose transform has a negative determinant (a MIRRORED instance) renders its triangles
                // with the front face reversed. Baked to world space on an identity root, that winding must be swapped
                // or the part arrives inside-out — the Teutonic's port half is the starboard meshes under a
                // (0.0254, -0.0254, 0.0254) node, and without this every port island came in inverted (2026-09-15).
                bool mirrored = Det3(world) < 0;
                partNames.Add(nodeName); partMirrored.Add(mirrored); fusedMeshes.Add(mi);
                partCorrected.Add(mirrored && HasCorrectedMirrorWinding(root, primitives));
                int looseHere = LooseBesideTriangles(primitives);
                if (looseHere > 0) { looseLeftOut += looseHere; looseParts.Add(nodeName); }
                foreach (JObject primitive in TrianglePrimitives(primitives))
                {
                    if (primitive["targets"] != null) throw new InvalidDataException("'" + nodeName + "' has morph targets — fuse static parts only.");
                    var attrs = primitive["attributes"] as JObject ?? throw new InvalidDataException("Primitive has no attributes.");
                    int posAcc = attrs.Value<int>("POSITION");
                    int nAcc = attrs["NORMAL"] == null ? -1 : attrs.Value<int>("NORMAL");
                    int uvAcc = attrs["TEXCOORD_0"] == null ? -1 : attrs.Value<int>("TEXCOORD_0");
                    int material = primitive["material"] == null ? -1 : primitive.Value<int>("material");
                    int vertCount = reader.Count(posAcc);
                    if (nAcc >= 0 && reader.Count(nAcc) != vertCount) nAcc = -1;
                    if (uvAcc >= 0 && reader.Count(uvAcc) != vertCount) uvAcc = -1;
                    var extraAcc = new int[extraNames.Count]; for (int k = 0; k < extraAcc.Length; k++) extraAcc[k] = -1;
                    foreach (JProperty attr in attrs.Properties())
                    {
                        string name = attr.Name;
                        if (name == "POSITION" || name == "NORMAL" || name == "TEXCOORD_0") continue;
                        if (name == "TANGENT") { tangentsDropped = true; continue; }
                        if (name.StartsWith("JOINTS_", StringComparison.Ordinal) || name.StartsWith("WEIGHTS_", StringComparison.Ordinal)) continue;
                        int acc = attr.Value.Value<int>();
                        if (vertCount == 0 || reader.Count(acc) != vertCount) continue;
                        int comps = reader.Vector(acc, 0, 1).Length;
                        int k = extraNames.IndexOf(name);
                        if (k < 0)
                        {
                            extraNames.Add(name); extraComps.Add(comps); Array.Resize(ref extraAcc, extraNames.Count); k = extraNames.Count - 1;
                            var values = new List<double>(comps * totalVertices); var has = new List<bool>(totalVertices);
                            for (int v = 0; v < pos.Count; v++) { has.Add(false); for (int c = 0; c < comps; c++) values.Add(0.0); }   // the parts gathered before this attribute appeared lack it
                            extraValues.Add(values); extraHas.Add(has);
                        }
                        else if (extraComps[k] != comps) throw new InvalidDataException("'" + nodeName + "' stores " + name + " with " + comps + " components where an earlier part had " + extraComps[k] + " — fuse parts that agree.");
                        extraAcc[k] = acc;
                    }
                    double[] normalMatrix = NormalMatrix(world);   // inverse transpose: a (2,1,1) scale turned a sloped normal 35° off the surface through the plain matrix (review of 3052ed0)
                    int baseV = pos.Count;
                    var element = new double[4];   // one element's components, decoded in place for every vertex of the primitive
                    // What the gather of every vertex refused, it still refuses, with the same words: an attribute's view,
                    // stride and component errors are raised by its first element and a range that leaves the BIN by its
                    // last, so those two are read for every attribute, in the order the vertices were read, before the indices.
                    if (vertCount > 0)
                        foreach (uint v in vertCount > 1 ? new[] { 0u, (uint)(vertCount - 1) } : new[] { 0u })
                        {
                            reader.Position(posAcc, v);
                            if (nAcc >= 0) reader.Vector(nAcc, v, 3, element);
                            if (uvAcc >= 0) reader.Vector(uvAcc, v, 2, element);
                            for (int k = 0; k < extraAcc.Length; k++) if (extraAcc[k] >= 0) reader.Vector(extraAcc[k], v, extraComps[k], element);
                        }
                    bool indexed = primitive["indices"] != null;
                    int indexAcc = indexed ? primitive.Value<int>("indices") : -1;
                    int indexCount = indexed ? reader.Count(indexAcc) : vertCount;
                    if (indexCount % 3 != 0) throw new InvalidDataException("Triangle primitive index count is not divisible by three.");
                    int triStart = tris.Count;
                    // the indices as stored, and which vertices they name; `tris` holds the SOURCE index until the vertices have their places
                    bool everyVertex = !indexed; int usedCount = indexed ? 0 : vertCount;
                    if (indexed)
                    {
                        // a declared count below zero is refused by the first index below, as it always was (and with no index
                        // at all it gathers nothing): it sizes nothing here
                        if (usedStamp == null || usedStamp.Length < vertCount) { usedStamp = new int[Math.Max(0, vertCount)]; usedSlot = new int[Math.Max(0, vertCount)]; usedSerial = 0; }
                        if (usedList == null || usedList.Length < Math.Min(vertCount, indexCount)) usedList = new int[Math.Max(0, Math.Min(vertCount, indexCount))];
                        usedSerial++;
                        for (uint i = 0; i < indexCount; i++)
                        {
                            uint idx = reader.Index(indexAcc, i);
                            if (idx >= vertCount) throw new InvalidDataException("Primitive index exceeds its POSITION accessor.");
                            if (usedStamp[idx] != usedSerial) { usedStamp[idx] = usedSerial; usedList[usedCount++] = (int)idx; }
                            tris.Add((int)idx);
                        }
                        // (a declared count below zero with no index to refuse it: nothing to gather and nothing to keep,
                        // as it was - "not every vertex named" would size the kept list by that count and throw)
                        everyVertex = usedCount == vertCount || vertCount < 0 || GatherWholeAccessors;
                        if (GatherWholeAccessors) usedCount = Math.Max(0, vertCount);   // the tests' oracle: the accessor from end to end, as it was gathered
                        if (!everyVertex)
                        {
                            // ascending, as the whole accessor was read: a walk of the stamps where the part names a fair share
                            // of the buffer, a sort of its own few vertices where the buffer is the whole ship's
                            if ((long)usedCount * 64 >= vertCount) { int n = 0; for (int v = 0; v < vertCount; v++) if (usedStamp[v] == usedSerial) usedList[n++] = v; }
                            else Array.Sort(usedList, 0, usedCount);
                        }
                    }
                    else for (int i = 0; i < indexCount; i++) tris.Add(i);
                    int[] named = null;
                    if (!everyVertex) { named = new int[usedCount]; Array.Copy(usedList, named, usedCount); }
                    gathered.Add(new GatheredPrimitive { PosAcc = posAcc, World = world, VertCount = vertCount, BaseV = baseV, Named = named });
                    for (int u = 0; u < usedCount; u++)
                    {
                        uint v = everyVertex ? (uint)u : (uint)usedList[u];
                        if (!everyVertex) usedSlot[v] = pos.Count;
                        pos.Add(XForm(world, reader.Position(posAcc, v)));
                        if (nAcc >= 0) { reader.Vector(nAcc, v, 3, element); nrm.Add(XFormDir(normalMatrix, new Vec3 { X = element[0], Y = element[1], Z = element[2] })); }
                        else nrm.Add(null);
                        if (uvAcc >= 0) { reader.Vector(uvAcc, v, 2, element); uv.Add(element[0]); uv.Add(element[1]); hasUv.Add(true); }
                        else { uv.Add(0.0); uv.Add(0.0); hasUv.Add(false); }
                        mat.Add(material);
                        partOf.Add(partNames.Count - 1);
                        for (int k = 0; k < extraAcc.Length; k++)   // every attribute known so far (extraAcc was sized to them above)
                        {
                            List<double> values = extraValues[k]; int comps = extraComps[k];
                            if (extraAcc[k] >= 0) { reader.Vector(extraAcc[k], v, comps, element); for (int c = 0; c < comps; c++) values.Add(element[c]); extraHas[k].Add(true); }
                            else { for (int c = 0; c < comps; c++) values.Add(0.0); extraHas[k].Add(false); }
                        }
                    }
                    for (int t = triStart; t < tris.Count; t++) tris[t] = everyVertex ? baseV + tris[t] : usedSlot[tris[t]];
                    if (mirrored) for (int t = triStart; t + 2 < tris.Count; t += 3) { int tmp = tris[t + 1]; tris[t + 1] = tris[t + 2]; tris[t + 2] = tmp; }
                }
            }
            realCount = pos.Count;   // the vertices a triangle names; what follows in the lists is named by none
            faceCount = tris.Count / 3;
            result.SourceTriangles = faceCount;
            result.VerticesBefore = realCount;
            result.SourceAccessorVertices = gathered.Sum(g => (long)Math.Max(0, g.VertCount));
            if (tangentsDropped) result.Warnings.Add("TANGENT dropped from the fused mesh: tangents follow winding and UVs, which this pass may change — the importer recomputes them.");
            if (looseLeftOut > 0) plan.LooseLine = LooseNote(looseLeftOut) + ", of " + string.Join(", ", looseParts.Take(8)) + (looseParts.Count > 8 ? ", ..." : "");
            if (faceCount == 0) { result.Warnings.Add("Nothing to fuse: the chosen parts carry no triangles."); plan.Empty = true; return false; }
            return true;
        }

        // GHOST VERTICES: for every accessor some primitive read in part, under every matrix it is read with, each
        // vertex that one of those primitives does NOT name, once - with the number of copies of it the old gather held
        // that no triangle named (the primitives on that accessor and matrix, less those that name it). A vertex every
        // one of them names has no ghost: a large mesh with a handful of loose vertices is not held twice.
        void KeepGhostVertices()
        {
            ghostBlocks = null; ghostWeight = null;
            if (gathered.Exists(g => g.Named != null))
            {
                var partlyRead = new HashSet<int>(); foreach (GatheredPrimitive g in gathered) if (g.Named != null) partlyRead.Add(g.PosAcc);
                var blockOf = new Dictionary<string, int>(); ghostBlocks = new List<GhostBlock>();
                foreach (GatheredPrimitive g in gathered)
                {
                    if (!partlyRead.Contains(g.PosAcc)) continue;
                    var keyText = new System.Text.StringBuilder().Append(g.PosAcc);
                    foreach (double w in g.World) keyText.Append(':').Append(BitConverter.DoubleToInt64Bits(w));
                    string key = keyText.ToString();
                    if (!blockOf.TryGetValue(key, out int id)) { blockOf.Add(key, id = ghostBlocks.Count); ghostBlocks.Add(new GhostBlock { PosAcc = g.PosAcc, World = g.World, VertCount = g.VertCount }); }
                    g.Block = id; ghostBlocks[id].Primitives++; if (g.Named != null) ghostBlocks[id].PartlyRead = true;
                }
                foreach (GatheredPrimitive g in gathered)
                {
                    if (g.Block < 0) continue;
                    GhostBlock block = ghostBlocks[g.Block];
                    if (!block.PartlyRead) { g.Block = -1; continue; }   // the same accessor under another matrix, every vertex named: nothing of it is a ghost
                    if (block.NamedBy == null) block.NamedBy = new int[block.VertCount];
                    if (g.Named == null) for (int u = 0; u < block.VertCount; u++) block.NamedBy[u]++;
                    else foreach (int u in g.Named) block.NamedBy[u]++;
                }
                // the lists were sized for the named vertices; what is kept beside them is counted first and reserved in
                // one step (on the Saleg's Revenge a group keeps up to five times what it names: a list that doubles its
                // way there copies itself each time)
                int kept = 0;
                foreach (GhostBlock block in ghostBlocks) if (block.PartlyRead) for (int u = 0; u < block.VertCount; u++) if (block.NamedBy[u] != block.Primitives) kept = checked(kept + 1);
                int all = checked(pos.Count + kept);
                pos.Capacity = Math.Max(pos.Capacity, all); nrm.Capacity = Math.Max(nrm.Capacity, all); mat.Capacity = Math.Max(mat.Capacity, all);
                uv.Capacity = Math.Max(uv.Capacity, checked(2 * all)); hasUv.Capacity = Math.Max(hasUv.Capacity, all); partOf.Capacity = Math.Max(partOf.Capacity, all);
                for (int k = 0; k < extraNames.Count; k++) { extraValues[k].Capacity = Math.Max(extraValues[k].Capacity, checked(extraComps[k] * all)); extraHas[k].Capacity = Math.Max(extraHas[k].Capacity, all); }
                var weights = new List<int>(kept);
                foreach (GhostBlock block in ghostBlocks)
                {
                    if (!block.PartlyRead) continue;
                    block.SlotOf = new int[block.VertCount];
                    for (int u = 0; u < block.VertCount; u++)
                    {
                        if (block.NamedBy[u] == block.Primitives) { block.SlotOf[u] = -1; continue; }
                        block.SlotOf[u] = pos.Count;
                        pos.Add(XForm(block.World, reader.Position(block.PosAcc, (uint)u)));
                        nrm.Add(null); mat.Add(-1); uv.Add(0.0); uv.Add(0.0); hasUv.Add(false); partOf.Add(0);
                        for (int k = 0; k < extraNames.Count; k++) { for (int c = 0; c < extraComps[k]; c++) extraValues[k].Add(0.0); extraHas[k].Add(false); }
                        weights.Add(block.Primitives - block.NamedBy[u]);
                    }
                }
                ghostWeight = weights.ToArray();
                result.GhostVertices = ghostWeight.Length;
                var keptBuffers = new HashSet<int>(); foreach (GhostBlock block in ghostBlocks) if (block.PartlyRead) keptBuffers.Add(block.PosAcc);
                plan.SharedLine = string.Format(System.Globalization.CultureInfo.InvariantCulture,
                    "shared buffers: {0} vertices named by this group's triangles; {1} more were kept for the weld and are not written ({2} buffer(s), each once per matrix it is read with)", realCount, ghostWeight.Length, keptBuffers.Count);
            }
        }

        void MeasureWeldDistance()
        {
            mn = new double[] { double.PositiveInfinity, double.PositiveInfinity, double.PositiveInfinity };
            mx = new double[] { double.NegativeInfinity, double.NegativeInfinity, double.NegativeInfinity };
            foreach (Vec3 p in pos) UpdateBounds(mn, mx, p);   // the ghosts with them: for a Split child `longest` is the length of the mesh it was cut from, as it has always been
            longest = Math.Max(mx[0] - mn[0], Math.Max(mx[1] - mn[1], mx[2] - mn[2]));
            if (longest <= 0) longest = 1e-9;
            // "0" means coincident within float rounding, never bit-identical: parts carry different node transforms, so
            // the same seam point computed through two matrices differs at the 1e-6 level — with exact equality the
            // Teutonic's eight hull parts stayed eight islands ("islands 73 -> 73", user: "still separated").
            rounding = longest * 1e-6;
            weld = Math.Max(longest * weldFraction, rounding);

            Mark("gather");
        }

        // ---- read by every stage: a face's area, the way it walks an edge, its corners, its normal as wound so far
        double FaceArea(int f, List<Vec3> positions)
        {
            Vec3 a = positions[tris[f * 3]], b = positions[tris[f * 3 + 1]], c = positions[tris[f * 3 + 2]];
            return 0.5 * FLen(FCross(FSub(b, a), FSub(c, a)));
        }

        bool DirOf(int face, long key) { for (int e = 0; e < 3; e++) if (fEdgeKeys[face * 3 + e] == key) return fEdgeDir[face * 3 + e]; return false; }

        long PairKey(int f, int g) => f < g ? ((long)f << 32) | (uint)g : ((long)g << 32) | (uint)f;

        Vec3 P(int f, int corner) => pos[tris[f * 3 + corner]];

        Vec3 FaceNormal(int f)   // area-weighted, with whatever the passes have done to the winding so far
        {
            Vec3 n = FCross(FSub(P(f, 1), P(f, 0)), FSub(P(f, 2), P(f, 0)));
            return flip[f] ? FScale(n, -1.0) : n;
        }
    }
}
