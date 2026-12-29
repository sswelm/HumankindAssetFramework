// UniversalBaker.StaticBake.cs - one static bake, stage by stage (UniversalBaker.Build, through BuildInner).
//
// Until 2026-12-28 this was ONE method, BuildInner, of 913 lines: the steps its comments number 0 to 6 and everything
// that grew between them. The steps are methods now, run by Run() in the order they always ran, and what they share
// is the fields below, each listed under the stage that sets it. The code was MOVED, by a script that rewrote nothing
// but the declarations of what became a field (`string name = ...` is `name = ...`): the statements, their order and
// their comments are the method's. The dates and names in the comments say why each rule is there.
//
// A stage returns null to go on, or the bake's result to end it, so every `return Fail(...)` of the one method stands
// in a stage word for word. The timing lines (Lap) name the same spans as before: a lap may end in a later stage than
// the one its name suggests, which is how the one method counted them.
//
// This is the STATIC bake only (units baked without a rig, districts, props, projectiles). The animated bake is
// BuildAnimatedInner in UniversalBaker.cs.

using Newtonsoft.Json.Linq;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using UnityEditor;
using UnityEngine;
using Debug = UnityEngine.Debug;
using VertexAttribute = UnityEngine.Rendering.VertexAttribute;

public static partial class UniversalBaker
{
    sealed class StaticBake
    {
        BakeConfig cfg;
        internal (string path, bool marked) extraction;   // which extraction a bake that SUCCEEDED read; Build remembers it
        // CheckName
        string name; float size; float smoothing;
        // PrepareFolders
        System.Diagnostics.Stopwatch lapWatch; System.Diagnostics.Stopwatch lapTotal; string sourceDir; string projRoot; bool wantStrip;
        bool wantReduce; string flagDir; bool noModelFile; string selectionPath; string flagStamp; string sharedStamp; bool canTint;
        // ChooseExtraction
        bool wantFlags; bool useMarked; bool sourceBanner; bool markFlags; string resDir; string objPath; string fsResDir; bool haveObj;
        // CheckExtractionCache
        System.DateTime cacheTime; bool toolNewer; bool srcNewer; string extractArgsKey; string extractArgsFull; string cachedArgs;
        HashSet<int> markedMaterials; HashSet<int> markedBanners; bool argsChanged; StaticPreparation preparedSource; string staticDetailPath;
        // ImportSource
        DetailSource staticDetail; GameObject src;
        // ListMaterials
        List<Material> matList; bool facesWithoutMaterial; bool[] bannerCells; bool[] tintCells; bool[] nationCells; bool anyNationCell;
        bool packMaterials; bool[] nationOwnMapping;
        // PackAtlas
        Texture2D packedAtlas; Rect[] atlasRects; TexturePageRules.Plan pagePlan; Texture2D[] slotTextures; bool[] flatSwatch; TileSpan[] tileSpans;
        // CombineMeshes
        List<int> seamOf; Mesh mesh;
        // ScaleAndRotate
        Vector3 dims;
        // SaveAtlas
        Texture2D atlas; Texture2D tintMask;
        // BuildRig
        GameObject root; GameObject bone;
        // CutNationFlag
        NationFlagBake.Pieces flagPieces;
        // SplitForTheGame
        int[] chunkSlot; List<Mesh> chunks; int bodyChunks; Dictionary<string, int[]> packedQuads;
        // SaveMaterials
        Material mat; List<Material> slotMats;
        // SavePrefab
        GameObject prefab;
        // BakeSkeleton
        ScriptableObject skel;

        internal StaticBake(BakeConfig cfg) { this.cfg = cfg; }

        // The stages, in the order the one method ran them. A stage returns null to go on, or the result that ends the bake.
        // [lap "x"] = the stage writes the Console's timing line of that name.
        internal BakeResult Run()
        {
            try
            {
                return CheckName()               // a plain resource name; size and smoothing with their defaults
                    ?? PrepareFolders()          // Assets/Resources and FactorySource/<name>; the stamp files
                    ?? ChooseExtraction()        // the shared extraction, or the one with the Flag part's materials marked
                    ?? CheckExtractionCache()    // is the extracted model older than its source, its tools or its settings?
                    ?? ExtractSource()           // 0) the model file into FactorySource (not when the extraction is reused)
                    ?? ImportSource()            // 1) Unity's import, read with the normals asked for
                    ?? ListMaterials()           // the materials, and which cells are tinted or a nation flag's   [lap "extract + source import"]
                    ?? PackAtlas()               // more than one material: their pictures in one atlas, or full-size pictures
                    ?? CombineMeshes()           // every source mesh into one, each vertex into its material's cell   [lap "albedo atlas pack"]
                    ?? ScaleAndRotate()          // 2) centred, the longest side to Size, the registry Rotation
                    ?? Place()                   // 3) the box centred, the keel on the ground, the registry offset
                    ?? FixWinding()              // 3.4) the Winding fix box
                    ?? MapUVsByHeight()          // 3.45) the Height-based UVs box
                    ?? AddBackFaces()            // 3.5) the Double-sided box
                    ?? SaveAtlas()               // 4) the atlas, the tint mask, the full-size pictures, the surface maps   [lap "combine + transforms + atlas DXT/surface"]
                    ?? UnweldForFacets()         // 5) Faceted normals: a vertex per corner
                    ?? PartTwins()               // 5.5) a reversed copy on a face moves a hair off it; normals rebuilt   [lap "coincident twins parted"]
                    ?? BuildRig()                // 6) the one bone every vertex hangs on   [lap "rig + bind + tangents"]
                    ?? CutNationFlag()           // the Flag part leaves the body   [lap "nation flag cut"]
                    ?? SplitForTheGame()         // draw pieces under the quad ceiling; Pack mesh   [lap "multi-mesh split", "pack mesh for the game"]
                    ?? SaveMeshAssets()          // the old outputs deleted, the pieces saved
                    ?? SaveMaterials()           // the preview's materials
                    ?? SavePrefab()              // the prefab, re-imported   [lap "mesh assets + prefab (imports)"]
                    ?? BakeSkeleton()            // the game's skeleton, and its quads against the ceiling   [lap "skeleton (SDK SetPrefab/Reimport)"]
                    ?? Finish();                 // the GUIDs, checked   [lap "quad report + finish"]
            }
            finally { preparedSource?.Dispose(); }   // `using var` in the one method: released at every exit, as it was
        }

        // STAGE TIMING (2026-09-13, "the last bake took a real long time"): the bake's cost lives in stages the
        // Editor.log never names (asset imports all read as milliseconds while the bake holds the editor for
        // minutes). Same medicine as the Vehicle Lab's `VEHICLE timing:` lines, which unmasked a 71-second
        // Blender op the same day: one console line per stage, every bake, so a slow bake names its whale.
        void Lap(string stage)
        {
            Debug.Log($"[Factory] {name} timing: {stage,-36} {lapWatch.Elapsed.TotalSeconds,6:0.0}s   (total {lapTotal.Elapsed.TotalSeconds:0.0}s)");
            lapWatch.Restart();
            TestPoll();   // a bake-test cancel point at every phase boundary
        }

        // The name every output is called by, and the two dials that have a default.
        BakeResult? CheckName()
        {
            extraction = default;
            if (string.IsNullOrEmpty(cfg.resourceName)) return Fail("resourceName is required");
            // The resource name is used as a folder name, a filename prefix, AND an unquoted-friendly converter argument.
            // A space (or other path-hostile char) breaks the glbconv arg split — "Attack Helicopter" made glbconv parse
            // "Helicopter" as the grid int (FormatException). Reject it up front with a clear message instead of failing
            // cryptically deep in a shell-out. Convention: single token, e.g. "StealthHelicopter" (matches every model).
            foreach (char c in cfg.resourceName)
                if (!(char.IsLetterOrDigit(c) || c == '_' || c == '-'))
                    return Fail($"resource name '{cfg.resourceName}' contains an invalid character ('{c}'). " +
                                "Use letters, digits, '_' or '-' only — no spaces (e.g. 'AttackHelicopter').");
            name = cfg.resourceName;
            size = cfg.size > 0f ? cfg.size : 5f;
            smoothing = cfg.smoothingAngle > 0f ? cfg.smoothingAngle : 20f;
            return null;
        }

        // The folders the bake writes to and reads from, and the files that remember the last extraction.
        BakeResult? PrepareFolders()
        {
            lapWatch = System.Diagnostics.Stopwatch.StartNew();
            lapTotal = System.Diagnostics.Stopwatch.StartNew();
            if (!AssetDatabase.IsValidFolder("Assets/Resources")) AssetDatabase.CreateFolder("Assets", "Resources");
            SweepAllOutputs(name);   // cross-path sweep: a previous ANIMATED bake's _Clips/_ClipsPoseData must not ship alongside
            // Bake INPUTS (OBJ / albedos / preview prefab) go OUTSIDE Resources, into Assets/FactorySource. Unity force-
            // includes EVERYTHING under a Resources folder in the build — even unreferenced source — which bloated the mod
            // bundle (416MB) AND shipped the raw extractable source of licensed assets (a Fab-license breach). The baked
            // OUTPUTS (_Skeleton/_Atlas/_ModelMesh/_Mat/_Model.prefab) stay in Resources ROOT: they're self-contained
            // (reference only each other, never the source) and MUST ship + load by GUID. FactorySource is not shipped.
            sourceDir = "Assets/FactorySource/" + name;
            if (!AssetDatabase.IsValidFolder("Assets/FactorySource")) AssetDatabase.CreateFolder("Assets", "FactorySource");
            if (!AssetDatabase.IsValidFolder(sourceDir)) AssetDatabase.CreateFolder("Assets/FactorySource", name);
            projRoot = Directory.GetParent(Application.dataPath).FullName;
            wantStrip = !string.IsNullOrWhiteSpace(cfg.stripParts);
            wantReduce = cfg.targetTris > 0;
            // The marked OBJ and its albedos use different material identities from the shared extraction.
            // Keep both sets of files so switching to an animated or untinted bake preserves hand edits.
            flagDir = sourceDir + "/static-flags";
            noModelFile = string.IsNullOrEmpty(cfg.modelFile);
            selectionPath = Path.Combine(projRoot, sourceDir, name + ".extract.last.txt");
            flagStamp = Path.Combine(projRoot, flagDir, name + ".extract.args.txt");
            sharedStamp = Path.Combine(projRoot, sourceDir, name + ".extract.args.txt");
            canTint = cfg.convertGrid <= 0 && !cfg.heightUV;
            return null;
        }

        // Which extraction this bake reads: the shared one, or the one whose Flag part has materials of its own.
        BakeResult? ChooseExtraction()
        {
            // The Flag part is given materials of its own for either of two boxes: to take the owner's colour, or to be cut
            // out for a nation's flag. The tint itself stays the first box's alone (tintCells below).
            wantFlags = cfg.empireFlags || cfg.nationFlags;
            sourceBanner = false;
            if (noModelFile)
            {
                bool HaveExtract(string dir) => File.Exists(Path.Combine(projRoot, dir, name + ".obj")) ||
                                                File.Exists(Path.Combine(projRoot, dir, name + ".fbx"));
                useMarked = EmpireFlagGlb.UseMarkedExtraction(selectionPath, flagStamp, sharedStamp,
                    HaveExtract(flagDir), HaveExtract(sourceDir), wantFlags && canTint);
            }
            else
            {
                bool? probe = EmpireFlagGlb.ProbeBannerJoint(cfg.modelFile);
                if (!probe.HasValue) return Fail($"could not read the Model file: {cfg.modelFile}");
                sourceBanner = probe.Value;
                useMarked = (wantFlags || sourceBanner) && canTint &&
                    (wantStrip || wantReduce || Path.GetExtension(cfg.modelFile).Equals(".glb", StringComparison.OrdinalIgnoreCase));
            }
            markFlags = useMarked && canTint;
            resDir = useMarked ? flagDir : sourceDir;
            if (resDir == flagDir && !AssetDatabase.IsValidFolder(flagDir)) AssetDatabase.CreateFolder(sourceDir, "static-flags");
            objPath = resDir + "/" + name + ".obj";
            fsResDir = Path.Combine(projRoot, resDir);
            haveObj = File.Exists(Path.Combine(projRoot, objPath)) || File.Exists(Path.Combine(projRoot, resDir + "/" + name + ".fbx"));
            return null;
        }

        // STATIC EXTRACTION CACHE-BUSTERS (review #5 — mirror BuildAnimatedInner's slim busters). With 'Reuse
        // extracted' on, the block below was skipped whenever the OBJ merely EXISTED, so a changed SOURCE FILE, a
        // changed CONVERTER, or a changed CONVERT ARG (grid / strip / reduce / double-sided — all of which shape the
        // extracted OBJ) was silently ignored and a stale OBJ re-baked (the "rotation doesn't respond" trap). Re-
        // extract when any of them changed, exactly as the animated path does for its slim FBX.
        BakeResult? CheckExtractionCache()
        {
            string cachedFull = File.Exists(Path.Combine(projRoot, objPath)) ? Path.Combine(projRoot, objPath)
                              : File.Exists(Path.Combine(projRoot, resDir + "/" + name + ".fbx")) ? Path.Combine(projRoot, resDir + "/" + name + ".fbx")
                              : null;
            cacheTime = cachedFull != null ? File.GetLastWriteTimeUtc(cachedFull) : System.DateTime.MinValue;
            // tool buster: glbconv (glb/gltf/blend) or prep_model.py (when strip/reduce runs) newer than the cached model
            string glbconvExe = HafPackageContext.ToolPath("glbconv", "glbconv.exe");
            string glbconvDll = HafPackageContext.ToolPath("glbconv", "glbconv.dll");
            string prepScript = HafPackageContext.ToolPath("prep_model.py");
            toolNewer = cachedFull != null &&
                ((File.Exists(glbconvExe) && File.GetLastWriteTimeUtc(glbconvExe) > cacheTime) ||
                 (File.Exists(glbconvDll) && File.GetLastWriteTimeUtc(glbconvDll) > cacheTime) ||
                 (File.Exists(prepScript) && File.GetLastWriteTimeUtc(prepScript) > cacheTime));
            if (toolNewer) Debug.Log($"[Factory] {name}: the converter/prep tool is newer than the extracted model — re-extracting (tool changed).");
            // source buster: the picked model file newer than the cached extract
            srcNewer = !string.IsNullOrEmpty(cfg.modelFile) && File.Exists(cfg.modelFile) && cachedFull != null &&
                            File.GetLastWriteTimeUtc(cfg.modelFile) > cacheTime;
            if (srcNewer) Debug.Log($"[Factory] {name}: the source model file is newer than the extracted model — re-extracting (source changed).");
            // settings-fingerprint buster: the extract-shaping args, stamped in a sidecar next to the OBJ (mirrors the
            // animated .args.txt). Also catches a SWITCH to a different source whose mtime isn't newer than the cache.
            var sinv = System.Globalization.CultureInfo.InvariantCulture;
            extractArgsKey = string.Join("|",
                cfg.modelFile ?? "",
                cfg.convertGrid.ToString(sinv),
                (cfg.stripParts ?? "").Trim(),
                cfg.targetTris > 0 ? cfg.targetTris.ToString(sinv) : "0",
                cfg.doubleSided ? "1" : "0",    // double-sided halves the reduce target -> shapes the OBJ
                "v3",   // extractor-convention stamp: v3 = single Z-up frame + skinned bind-pose evaluation (2026-09-12)
                BlenderPrep.CacheRevision + (HafModelLoader.CanRead(cfg.modelFile) ? ":" + HafModelLoader.CacheRevision : "")   // C# prep and either reader invalidate reused extracts; the Python script's mtime cannot see them
                    + (markFlags ? (wantFlags ? ":flags4" : ":banners4") : ""));   // 4: keep material groups even when the sole material is marked
            extractArgsFull = useMarked ? flagStamp : sharedStamp;
            string[] extractStamp = File.Exists(extractArgsFull) ? File.ReadAllLines(extractArgsFull) : Array.Empty<string>();
            cachedArgs = extractStamp.FirstOrDefault();
            markedMaterials = new HashSet<int>();   // the flags' material indices, as the marking pass gave them
            markedBanners = new HashSet<int>();     // the banners': stamped as "banner <index>" lines
            if (useMarked) EmpireFlagGlb.ReadStamp(extractStamp, markedMaterials, markedBanners);
            if (!canTint)
            {
                if (sourceBanner || markedBanners.Count > 0)
                    Debug.LogWarning($"[Factory] {name}: the model has parts marked Banner, but " +
                        (cfg.convertGrid > 0 ? "Convert grid above 0 merges the materials" : "Height-based UVs replace the model's texture coordinates") +
                        ", so they cannot take the owner's colour in this bake.");
                markedMaterials.Clear();
                markedBanners.Clear();
            }
            argsChanged = cachedFull != null && cachedArgs != extractArgsKey;
            preparedSource = new StaticPreparation(name);
            staticDetailPath = null;
            if (argsChanged && !noModelFile) Debug.Log($"[Factory] {name}: an extract input or C# prep revision changed — re-extracting.");
            return null;
        }

        // --- 0) (re)import the model. Skipped only when "Reuse extracted files" is on, the files exist, AND none of
        //        the busters above fired — so manual OBJ/albedo edits survive a re-bake while a changed source/tool/
        //        arg still re-extracts. Always imports on the first bake, or whenever reuse is off. ---
        BakeResult? ExtractSource()
        {
            if (!string.IsNullOrEmpty(cfg.modelFile) && (!cfg.reuseExtracted || !haveObj || toolNewer || srcNewer || argsChanged))
            {
                string srcFile = cfg.modelFile;
                // Optional PRE-BAKE PREP (strip + reduce) in ONE Blender session: import once, delete named objects (+ their
                // children) so the donor's rotor shows through, then per-object quadric-decimate to ~targetTris (thin parts
                // survive), and export one GLB the rest of the pipeline bakes. Running both in a single Blender process — vs
                // the old two — saves a Blender startup + an intermediate GLB export/import round-trip (~24% off the heavy
                // AH-1's Blender time). Either step is skipped when unset (empty Strip parts / targetTris 0); the survivor
                // runs alone. targetTris is a CEILING, not a quota (a model already under it passes through unchanged);
                // double-sided doubles the baked geometry, so we HALVE the target then (default 24000 -> 12000), keeping the
                // field a single "budget" the user sets once. NOTE: there is NO hard per-model cap in the engine — the real
                // budget is the shared pawn-layer pool (~1M verts; HAF docs/Vertex-Budget.md), so higher targets are fine.
                if (wantStrip || wantReduce)
                {
                    int effTarget = cfg.doubleSided ? Mathf.Max(1, cfg.targetTris / 2) : cfg.targetTris;
                    if (wantReduce && cfg.doubleSided) Debug.Log($"[Factory] reduce target {cfg.targetTris} -> {effTarget} tris (double-sided halves it; it doubles the baked geometry)");
                    if (!preparedSource.Run(srcFile, cfg.stripParts, wantReduce ? effTarget : 0, out string error))
                        return Fail(error);
                    srcFile = preparedSource.Path;
                }
                if (IsDetailSource(cfg.modelFile)) staticDetailPath = srcFile;
                string ext = Path.GetExtension(srcFile).ToLowerInvariant();
                // Invalidate before publishing replacement files. Conversion itself runs outside the existing cache.
                void ClearExtractedFiles()
                {
                    DeleteExtractionFile(extractArgsFull);
                    if (markFlags || cachedArgs?.EndsWith(":flags1", StringComparison.Ordinal) == true)
                    {
                        DeleteExtractionFile(Path.Combine(fsResDir, name + ".mtl"));
                        foreach (string path in Directory.GetFiles(fsResDir, name + "_*_albedo.*"))
                            if (Path.GetFileNameWithoutExtension(path).EndsWith("_albedo", StringComparison.OrdinalIgnoreCase) &&
                                !path.EndsWith(".orig", StringComparison.OrdinalIgnoreCase) &&
                                !path.EndsWith(".meta", StringComparison.OrdinalIgnoreCase)) DeleteExtractionFile(path);
                    }
                    if (!markFlags) DeleteExtractionFile(Path.Combine(fsResDir, name + ".mtl.src"));
                }
                markedMaterials.Clear();
                markedBanners.Clear();
                // THE FBX IN C# (step 6e of the native FBX reader, 2026-11-02): an .fbx read by the native reader - the model Blender's
                // FBX import and glTF export would write - becomes a GLB and takes the .glb path below; one the reader leaves by name
                // takes Unity's own FBX importer as before, said in the Console.
                string fbxGlb = null, fbxLeave = null;
                bool fbxNative = ext == ".fbx" && FbxInProcessToGlb(srcFile, name, out fbxGlb, out fbxLeave);
                using var converted = new StaticConversion();
                bool cacheExtraction = true;
                if (ext == ".blend")
                {
                    // .blend isn't a transfer format — convert it to GLB via headless Blender first, then fall through the
                    // normal GLB path. Needs Blender installed (like GLB needs dotnet). Textures embed if the blend's material
                    // is a normal Principled-BSDF setup; very old materials may export untextured (supply the albedo manually).
                    string tmpGlb = Path.Combine(Path.GetTempPath(), name + "_fromblend.glb");
                    if (!ConvertBlend(srcFile, tmpGlb)) return Fail("Blender .blend -> GLB conversion failed (see console)");
                    if (!ConvertGlb(tmpGlb, converted.OutputDirectory, name, cfg.convertGrid)) return Fail("GLB conversion failed (see console)");
                }
                else if (ext == ".glb" || ext == ".gltf")
                {
                    // FLAGS IN THE OWNER'S COLOUR, STATIC (2026-12-15): the converter writes plain geometry, so the Lab's Flag
                    // part is marked in a copy of the file first - its faces on materials of their own (EmpireFlagGlb).
                    string flagGlb = markFlags ? MarkFlagSource(srcFile, name, wantFlags, markedMaterials, markedBanners, out cacheExtraction) : null;
                    try
                    {
                        if (!ConvertGlb(flagGlb ?? srcFile, converted.OutputDirectory, name, cfg.convertGrid)) return Fail("GLB conversion failed (see console)");
                        string materialTable = Path.Combine(converted.OutputDirectory, name + ".mtl");
                        if (flagGlb != null && !File.Exists(materialTable) &&
                            (!ConvertGlb(flagGlb, converted.OutputDirectory, name, 0, keepMaterials: true) || !File.Exists(materialTable)))
                            return Fail("GLB conversion could not keep the marked material. Update the project's glbconv to the version shipped with the editor.");
                    }
                    finally { DeleteTemporaryFbxGlb(flagGlb); }
                }
                else if (ext == ".fbx" && fbxNative)
                {
                    try
                    {
                        Debug.Log("[Factory] " + name + ": FBX read in process (the native reader) and converted like a GLB.");
                        if (!ConvertGlb(fbxGlb, converted.OutputDirectory, name, cfg.convertGrid)) return Fail("GLB conversion failed (see console)");
                    }
                    finally { DeleteTemporaryFbxGlb(fbxGlb); }
                }
                else if (ext == ".obj" || ext == ".fbx")
                {
                    ClearExtractedFiles();
                    if (ext == ".fbx") Debug.Log("[Factory] " + name + ": FBX through Unity's importer because " + fbxLeave + ".");
                    objPath = resDir + "/" + name + ext;
                    string destFull = Path.GetFullPath(Path.Combine(projRoot, objPath));
                    // Skip the copy when the picked file IS the destination (e.g. resource "Hovercraft" + a source already at
                    // Assets/Resources/Hovercraft/Hovercraft.obj) — copying a file onto itself throws "used by another
                    // process". Its siblings are already in place too, so there's nothing to bring along.
                    if (!string.Equals(Path.GetFullPath(srcFile), destFull, StringComparison.OrdinalIgnoreCase))
                    {
                        File.Copy(srcFile, destFull, true);
                        // Bring the model's sibling assets along: textures (so multi-material albedos resolve on import) and,
                        // for OBJ, its .mtl. Copied under their ORIGINAL names so the material->texture references still match.
                        string srcDir = Path.GetDirectoryName(srcFile);
                        if (!string.IsNullOrEmpty(srcDir) && Directory.Exists(srcDir))
                            foreach (var sib in Directory.GetFiles(srcDir))
                            {
                                string se = Path.GetExtension(sib).ToLowerInvariant();
                                if (se == ".png" || se == ".jpg" || se == ".jpeg" || se == ".tga" || se == ".bmp" || se == ".mtl")
                                    File.Copy(sib, Path.Combine(projRoot, resDir, Path.GetFileName(sib)), true);
                            }
                    }
                }
                else return Fail("unsupported model format: " + ext);
                if (converted.HasOutputDirectory)
                {
                    if (!File.Exists(Path.Combine(converted.OutputDirectory, name + ".obj")))
                        return Fail("GLB conversion produced no OBJ (see console)");
                    ClearExtractedFiles();
                    foreach (string path in Directory.GetFiles(converted.OutputDirectory))
                        File.Copy(path, Path.Combine(fsResDir, Path.GetFileName(path)), true);
                }
                if (cacheExtraction)
                {
                    string pendingStamp = extractArgsFull + "." + Guid.NewGuid().ToString("N") + ".tmp";
                    try
                    {
                        if (markedMaterials.Count == 0 && markedBanners.Count == 0) File.WriteAllText(pendingStamp, extractArgsKey);
                        else File.WriteAllLines(pendingStamp, EmpireFlagGlb.StampLines(extractArgsKey, markedMaterials, markedBanners));
                        File.Move(pendingStamp, extractArgsFull);
                    }
                    catch { /* best-effort: a missing/failed stamp forces a re-extract next bake */ }
                    finally { try { File.Delete(pendingStamp); } catch { } }
                }
                AssetDatabase.Refresh();
            }
            else if (DetailAsked(cfg))
            {
                string[] args = cachedArgs?.Split('|');
                string original = args?.Length > 4 ? args[0] : null;
                // With Model file empty the saved settings describe the OBJ on disk.
                if (IsDetailSource(original) && File.Exists(original) && File.GetLastWriteTimeUtc(original) <= cacheTime
                    && int.TryParse(args[3], out int target))
                {
                    staticDetailPath = original;
                    if (!string.IsNullOrWhiteSpace(args[2]) || target > 0)
                    {
                        if (args[4] == "1" && target > 0) target = Mathf.Max(1, target / 2);
                        if (preparedSource.Run(original, args[2], target, out string error)) staticDetailPath = preparedSource.Path;
                        else
                        {
                            Debug.LogWarning($"[Factory] {name}: could not recover the extracted material table ({error}).");
                            staticDetailPath = null;
                        }
                    }
                }
            }
            return null;
        }

        // Unity's import of the extracted model, and the model as the bake reads it.
        BakeResult? ImportSource()
        {
            staticDetail = DetailAsked(cfg) ? LoadDetailSource(staticDetailPath, name) : null;
            // Force a SYNCHRONOUS import of the freshly-copied model before loading it. AssetDatabase.Refresh() can defer the
            // import to a later editor tick, so LoadAssetAtPath returns null on a first bake — the "no importable model"
            // failure seen on FBX. ForceSynchronousImport guarantees the imported GameObject exists right now.
            if (File.Exists(Path.Combine(projRoot, objPath)))
                AssetDatabase.ImportAsset(objPath, ImportAssetOptions.ForceSynchronousImport);
                TestPoll();
            if (AssetDatabase.LoadAssetAtPath<GameObject>(objPath) == null)
            {
                // Fallback: objPath guessed .obj but the extracted source may be the other supported extension (e.g. a
                // reused FBX whose import block was skipped). Rebuild the asset path from resDir + the found filename —
                // the file is by construction inside resDir. (This used to substring on "/Resources/", a leftover from
                // before sources moved to FactorySource — it threw Substring(-1) instead of recovering.)
                var found = Directory.GetFiles(Path.Combine(Directory.GetParent(Application.dataPath).FullName, resDir))
                    .Select(p => p.Replace('\\', '/')).FirstOrDefault(p => p.EndsWith(name + ".obj") || p.EndsWith(name + ".fbx"));
                objPath = found != null ? resDir + "/" + Path.GetFileName(found) : objPath;
                if (found != null) AssetDatabase.ImportAsset(objPath, ImportAssetOptions.ForceSynchronousImport);
                if (AssetDatabase.LoadAssetAtPath<GameObject>(objPath) == null) return Fail("no importable model at " + resDir);
            }

            // --- 1) configure imported normals, keep UV seams and preserve the order of coincident pairs ---
            src = LoadStaticSource(objPath, cfg.normals, smoothing);
            if (src == null) return Fail("no importable model at " + objPath);
            return null;
        }

        // --- MULTI-MATERIAL detection: gather the model's materials in submesh order. The game draws one atlas per
        // skeleton (a single _MainTex), so a model with >1 material must be packed into ONE atlas and its UVs remapped
        // into each material's sub-rect. A single-material model keeps the proven path below unchanged. ---
        BakeResult? ListMaterials()
        {
            matList = new List<Material>();
            facesWithoutMaterial = false;   // such faces are mapped over the WHOLE atlas: they could not be told from a flag's by their cell (nation flags)
            foreach (var mf in src.GetComponentsInChildren<MeshFilter>())
            {
                var mm = mf.sharedMesh; if (mm == null) continue;
                var mr0 = mf.GetComponent<MeshRenderer>(); var mats0 = mr0 != null ? mr0.sharedMaterials : null;
                int sc = Mathf.Max(1, mm.subMeshCount);
                for (int s = 0; s < sc; s++)
                {
                    var smat = (mats0 != null && mats0.Length > 0) ? mats0[Mathf.Min(s, mats0.Length - 1)] : null;
                    if (smat == null) facesWithoutMaterial = true;
                    if (smat != null && !matList.Contains(smat)) matList.Add(smat);
                }
            }
            // A banner's cell is tinted always and made plain white (the owner's colour alone, 2026-12-27); a flag's under the box, pale.
            bannerCells = matList.Select(m => EmpireFlagGlb.IsBannerMaterial(m.name, markedBanners)).ToArray();
            tintCells = matList.Select((m, i) => bannerCells[i] ||
                (cfg.empireFlags && EmpireFlagGlb.IsFlagMaterial(m.name, markedMaterials))).ToArray();
            // NATION FLAGS: the cells of the Flag part's materials (never a banner's: a banner is the owner's colour, always).
            // Decided HERE, before the meshes are combined: a flag's vertices are carried into their cell un-pinned (below), and a
            // bake that then could not cut the flag out would ship it that way.
            nationCells = matList.Select(m => cfg.nationFlags && canTint && !facesWithoutMaterial &&
                EmpireFlagGlb.IsFlagMaterial(m.name, markedMaterials) && !EmpireFlagGlb.IsBannerMaterial(m.name, markedBanners)).ToArray();
            anyNationCell = nationCells.Any(cell => cell);
            if (cfg.nationFlags && facesWithoutMaterial)
                Debug.LogWarning($"[Factory] {name} nation flag: the model has faces with no material, which are mapped over the whole atlas and cannot be told from the Flag part. The model is baked whole.");
            else if (cfg.nationFlags && !anyNationCell)
                Debug.LogWarning($"[Factory] {name} nation flag: " + (!canTint
                    ? (cfg.convertGrid > 0 ? "Convert grid above 0 merges the materials" : "Height-based UVs replace the model's texture coordinates") + ", so the Flag part cannot be told from the body. The model is baked whole."
                    : "the extracted model has no part marked Flag. Mark the flag as Flag in the Vehicle Lab, generate, and bake that .glb. The model is baked whole." +
                      (noModelFile ? " With the Model file field empty the bake reuses the last extraction, which may be older than this box: choose the model file again." : "")));
            packMaterials = matList.Count > 1 || tintCells.Any(tinted => tinted) || anyNationCell;
            nationOwnMapping = null;   // per material, set once the materials' texture runs are measured (tileSpans, below)
            Lap("extract + source import");
            return null;
        }

        // MULTI-MATERIAL: the materials' pictures in one atlas, each in a cell (or full-size pictures of their own).
        BakeResult? PackAtlas()
        {
            packedAtlas = null; atlasRects = null;
            pagePlan = null; slotTextures = null;   // "Full-size pictures": null = one atlas, as ever
            flatSwatch = null;   // per matList index: albedo is a <=8px solid swatch (flat-colour material) — see the animated path's note
            tileSpans = null;   // per matList index: the material's UV span and what its cell holds along it, the picture's own range or whole repeats (tiled materials)
            if (packMaterials)
            {
                var albs = new Texture2D[matList.Count];
                // Height UVs and faces without a material both sample across the whole atlas.
                bool canShareCells = matList.Count > 1 && !cfg.heightUV && !facesWithoutMaterial;
                var albedoIds = canShareCells ? new string[matList.Count] : null;
                bool[] shaded = staticDetail != null ? new bool[matList.Count] : null;
                for (int i = 0; i < matList.Count; i++)
                {
                    var material = matList[i];
                    albs[i] = LoadReadableAlbedo(fsResDir, material, canShareCells, cfg.texturePages, out string albedoPath, out string albedoId);
                    if (albedoIds != null) albedoIds[i] = albedoId;
                    if (staticDetail == null || albedoPath == null || Path.GetExtension(albedoPath).Equals(".tga", StringComparison.OrdinalIgnoreCase)) continue;
                    string materialKey = material.name;
                    shaded[i] = ApplySurfaceDetail(albs[i], DetailMaterialIndex(staticDetail, materialKey, indexed: true), staticDetail, cfg, name, materialKey);
                }
                flatSwatch = albs.Select((a, i) => (shaded == null || !shaded[i]) && a != null && a.width <= 8 && a.height <= 8).ToArray();
                // TILED MATERIALS: the UV span of every material over the source meshes (its in-line triangles: BakerRules.SpanCounts), measured before packing
                tileSpans = matList.Select(_ => new TileSpan()).ToArray();
                foreach (var mf0 in src.GetComponentsInChildren<MeshFilter>())
                {
                    var mm0 = mf0.sharedMesh; if (mm0 == null) continue;
                    var uv0 = mm0.uv; if (uv0 == null || uv0.Length != mm0.vertexCount) continue;
                    var p0 = mm0.vertices; var w0 = mf0.transform.localToWorldMatrix;   // world space: one material's parts may sit at different scales
                    var mr1 = mf0.GetComponent<MeshRenderer>(); var mats1 = mr1 != null ? mr1.sharedMaterials : null;
                    for (int s0 = 0; s0 < Mathf.Max(1, mm0.subMeshCount); s0++)
                    {
                        var smat0 = (mats1 != null && mats1.Length > 0) ? mats1[Mathf.Min(s0, mats1.Length - 1)] : null;
                        int mi0 = smat0 != null ? matList.IndexOf(smat0) : -1; if (mi0 < 0) continue;
                        var t0 = mm0.GetTriangles(s0);
                        for (int k0 = 0; k0 + 2 < t0.Length; k0 += 3)
                            tileSpans[mi0].AddTriangle(uv0[t0[k0]], uv0[t0[k0 + 1]], uv0[t0[k0 + 2]],
                                p0[t0[k0]], p0[t0[k0 + 1]], p0[t0[k0 + 2]], w0);
                    }
                }
                for (int i0 = 0; i0 < tileSpans.Length; i0++)
                {
                    string ol = tileSpans[i0].Resolve(matList[i0] != null ? matList[i0].name : "?");
                    if (ol != null && !flatSwatch[i0]) Debug.Log($"[Factory] {name} span outliers in material {ol}");
                }
                // NATION FLAGS: is a flag material's own mapping one that can be carried into its cell whole? Along each axis
                // it must be tiled (the whole run then fills the cell) or lie inside one tile.
                nationOwnMapping = Enumerable.Range(0, matList.Count).Select(i => nationCells[i] &&
                    (tileSpans[i].TiledU || NationFlagCut.WithinOneTile(tileSpans[i].RawU0, tileSpans[i].RawU1)) &&
                    (tileSpans[i].TiledV || NationFlagCut.WithinOneTile(tileSpans[i].RawV0, tileSpans[i].RawV1))).ToArray();
                foreach (string line in PointSwatches(albs, tileSpans, flatSwatch, matList.Select(mm => mm != null ? mm.name : "?").ToArray())) Debug.Log($"[Factory] {name} point-UV material {line}");
                // Height-based UVs sample the whole atlas in a new coordinate frame. Keep the legacy packed images.
                foreach (string line in PreTileAlbedos(albs, tileSpans, flatSwatch, matList.Select(mm => mm != null ? mm.name : "?").ToArray(), preserveSourceMapping: !cfg.heightUV))
                    Debug.Log($"[Factory] {name} tiled material {line}");
                // Does any source albedo carry REAL transparency (alpha-MASK foliage cards etc.)? Checked BEFORE packing:
                // the old unconditional a=255 below silently flattened cutout foliage into solid triangles (the beech-tree
                // hunt). Opaque-source models keep the exact old behavior, so their re-bakes stay byte-identical.
                bool srcHasAlpha = false;
                foreach (var a in albs)
                {
                    if (cfg.opaqueAlbedo || a == null || srcHasAlpha) continue;
                    var sp = a.GetPixels32(); int tr = 0, seen = 0;
                    for (int i = 0; i < sp.Length; i += 97) { seen++; if (sp[i].a < 250) tr++; }
                    if (BakerRules.KeepsAlpha(cfg.opaqueAlbedo, tr, seen)) srcHasAlpha = true;   // >1% transparent samples = intentional alpha, not noise - unless the entry asks for a solid atlas
                }
                packedAtlas = new Texture2D(2, 2, TextureFormat.RGBA32, false) { name = name + "_Atlas" };
                // A cell of its own for every material a later step reads by its cell: a flat swatch (pinned to its centre), a
                // shaded image, a tinted or a nation flag cell (the flag is told from the body by its cell), and a material with
                // normal or roughness maps (BuildSurfaceAtlases blits them into its rect). The others share one cell per picture.
                var ownCell = canShareCells ? AtlasCellRules.OwnCells(matList.Count, flatSwatch, shaded, tintCells, nationCells,
                    i => HasSurfaceMaps(cfg, matList[i])) : null;
                string[] cellLabels = matList.Select(mm => mm != null ? mm.name : "?").ToArray();
                if (cfg.texturePages) pagePlan = PlanTexturePages(name, cfg, canShareCells, albs, albedoIds, ownCell, tileSpans, nationCells);
                if (pagePlan == null)
                {
                    atlasRects = PackCells(packedAtlas, albs, albedoIds, ownCell, tileSpans, cfg.atlasMaxDim > 0 ? cfg.atlasMaxDim : AtlasMaxDimDefault,   // cap packing at the final size (was 4096) — no need to pack huge then shrink
                        name, cellLabels);
                    foreach (var a in albs) if (a != null) UnityEngine.Object.DestroyImmediate(a);   // E8: free the packed source albedos — Unity objects don't GC, so they leak (tens of MB) per bake until a domain reload
                    FinishPackedAlbedo(packedAtlas, atlasRects, srcHasAlpha, cfg, shaded);
                }
                else
                    // FULL-SIZE PICTURES: the pictures that get a texture of their own leave the packing; what is left is
                    // packed as ever. Their materials get the unit square of their slot (TexturePageRules.SlotOffset).
                    atlasRects = PackTexturePages(pagePlan, ref packedAtlas, albs, albedoIds, ownCell, tileSpans, cfg.atlasMaxDim > 0 ? cfg.atlasMaxDim : AtlasMaxDimDefault,
                        name, cellLabels, srcHasAlpha, cfg, shaded, out slotTextures);
                if (srcHasAlpha) Debug.Log($"[Factory] {name}: source albedo carries transparency — atlas keeps alpha (cutout foliage etc.).");
                Debug.Log($"[Factory] {name} MULTI-MATERIAL: {matList.Count} materials [{string.Join(", ", matList.Select(mm => mm.name))}] -> " +
                    (pagePlan == null ? $"packed atlas {packedAtlas.width}x{packedAtlas.height}"
                     : $"{pagePlan.Slots} texture(s): " + (pagePlan.Atlas ? $"packed atlas {packedAtlas.width}x{packedAtlas.height} and " : "") + $"{pagePlan.Slots - (pagePlan.Atlas ? 1 : 0)} full-size picture(s)"));
            }
            return null;
        }

        // Read meshes STRAIGHT FROM THE IMPORTED ASSET — not an Instantiate'd copy. Unity has a known bug where a
        // DUPLICATED imported model returns scrambled UVs (Unity issuetracker: "broken UV mapping when the imported
        // model is duplicated"). Proven here: MeshDumper reads the asset directly and is UV-clean, while the bake's
        // Instantiate produced a mesh with the deck markings mapped onto the superstructure. Combine manually
        // (concatenate verts/UVs/normals, remap triangles) so every vertex keeps its own UV.
        BakeResult? CombineMeshes()
        {
            var rootInv = src.transform.worldToLocalMatrix;
            // ONE FRAME FOR EVERY SOURCE (PR #35 review, own finding 2): glbconv-extracted geometry arrives in the
            // baker's Z-up frame, but a DIRECT .obj/.fbx static source never passes through the converter — Unity
            // imports it Y-up, and with the auto-align gone it would bake pitched 90°. Apply the identical +90°X
            // (x,y,z)->(x,-z,y) here for those sources so the unified frame and the registry Rotation semantics hold
            // regardless of format. The gate mirrors the EXTRACT routing exactly: glb/gltf/blend go through glbconv,
            // and so does ANY source with strip/reduce prep (prep exports a GLB first) — only a plain, un-prepped
            // .obj/.fbx is imported directly. (det +1: winding untouched; normals ride the same rotation via `local`.)
            string srcExtFrame = Path.GetExtension(cfg.modelFile ?? "").ToLowerInvariant();
            // A cached marked OBJ still came from glbconv when the Model file field is empty.
            bool viaGlbconv = resDir == flagDir || srcExtFrame == ".glb" || srcExtFrame == ".gltf" || srcExtFrame == ".blend"
                           || !string.IsNullOrWhiteSpace(cfg.stripParts) || cfg.targetTris > 0;
            Matrix4x4 srcToBaker = viaGlbconv ? Matrix4x4.identity : Matrix4x4.Rotate(Quaternion.AngleAxis(90f, new Vector3(1f, 0f, 0f)));
            var cVerts = new List<Vector3>(); var cUV = new List<Vector2>(); var cNorm = new List<Vector3>(); var cTris = new List<int>();
            seamOf = new List<int>();   // per written vertex: the first one written for its source vertex (AtlasFoldRules.SeamOf)
            bool haveUV = false, haveNorm = false;
            foreach (var mf in src.GetComponentsInChildren<MeshFilter>())
            {
                var m = mf.sharedMesh; if (m == null) continue;
                var local = srcToBaker * rootInv * mf.transform.localToWorldMatrix;
                var v = m.vertices; var uv = m.uv; var nr = m.normals;
                bool mUV = uv != null && uv.Length == v.Length, mNorm = nr != null && nr.Length == v.Length;
                if (!packMaterials)
                {
                    int baseIdx = cVerts.Count;
                    for (int i = 0; i < v.Length; i++)
                    {
                        cVerts.Add(local.MultiplyPoint3x4(v[i]));
                        cUV.Add(mUV ? uv[i] : Vector2.zero);
                        cNorm.Add(mNorm ? local.MultiplyVector(nr[i]).normalized : Vector3.up);
                        seamOf.Add(baseIdx + i);
                    }
                    haveUV |= mUV; haveNorm |= mNorm;
                    var tris = m.triangles;
                    for (int i = 0; i < tris.Length; i++) cTris.Add(baseIdx + tris[i]);
                }
                else
                {
                    // Per submesh, remap each vertex UV into its material's atlas rect: uv' = rect.xy + uv * rect.wh.
                    // Verts are split per submesh (a vertex shared by two materials needs two different atlas UVs).
                    var mr = mf.GetComponent<MeshRenderer>(); var mats = mr != null ? mr.sharedMaterials : null;
                    int sc = Mathf.Max(1, m.subMeshCount);
                    float[] uvFlat = null;   // two per vertex, for the fold (AtlasFoldRules has no Unity types)
                    if (mUV) { uvFlat = new float[uv.Length * 2]; for (int i = 0; i < uv.Length; i++) { uvFlat[2 * i] = uv[i].x; uvFlat[2 * i + 1] = uv[i].y; } }
                    for (int s = 0; s < sc; s++)
                    {
                        var smat = (mats != null && mats.Length > 0) ? mats[Mathf.Min(s, mats.Length - 1)] : null;
                        int mi = smat != null ? matList.IndexOf(smat) : -1;
                        Rect r = (mi >= 0 && atlasRects != null && mi < atlasRects.Length) ? atlasRects[mi] : new Rect(0, 0, 1, 1);
                        // Flat-colour material: the source UVs carry nothing — pin every vertex to the rect centre
                        // (same reasoning and detection as the animated path's flatSwatch note).
                        bool flat = flatSwatch != null && mi >= 0 && mi < flatSwatch.Length && flatSwatch[mi];
                        // NATION FLAGS: a flag's vertices keep their place inside the cell even when the cell is one flat
                        // colour - that place is the flag's own mapping, which the picture copy is made from after the last
                        // step that moves vertices (NationFlagBake.Cut pins the atlas copy back to the centre).
                        bool nationHere = anyNationCell && mi >= 0 && nationCells[mi];
                        if (nationHere) flat = false;
                        var tris = m.GetTriangles(s);
                        // Atlas cells have no texture WRAP, but many source models park each material's UV
                        // island in a distant integer tile (this AH-1 runs U up to ~23) relying on wrap. Fold
                        // every UV into its cell so it lands inside its packed rect instead of flying into the black
                        // gaps between islands. The fold is per FACE, not per vertex (AtlasFoldRules): the three
                        // corners of a face lose the same whole tiles, so a face that ends on a tile edge - a window
                        // mapped 0..1 exactly - keeps both its edges; a vertex where one repeat ends and the next
                        // begins is written once for each. Only a face that crosses a tile edge is held at the
                        // cell's border, which is unavoidable when emulating wrap on a packed atlas.
                        // (a TILED axis maps the material's whole span across the cell instead - TileSpan.Cell)
                        var ts0 = (tileSpans != null && mi >= 0 && mi < tileSpans.Length) ? tileSpans[mi] : null;
                        // A full picture or flag mapped exactly 0..1 needs both edges, and its place in the cell is
                        // read back later (NationFlagCut, the page split): its mapping is carried whole wherever the
                        // material's run fits within a single tile, by the two lines in the loop below.
                        bool carried = ts0 != null && ((nationHere && nationOwnMapping != null && nationOwnMapping[mi])
                                                    || (pagePlan != null && pagePlan.WholeTexture[mi]));
                        // (height-based UVs overwrite the mapping after the combine: nothing to fold, no vertex written twice)
                        bool foldU = AtlasFoldRules.Folds(mUV, flat, cfg.heightUV, ts0 != null, ts0 != null && ts0.TiledU, carried && NationFlagCut.WithinOneTile(ts0.RawU0, ts0.RawU1));
                        bool foldV = AtlasFoldRules.Folds(mUV, flat, cfg.heightUV, ts0 != null, ts0 != null && ts0.TiledV, carried && NationFlagCut.WithinOneTile(ts0.RawV0, ts0.RawV1));
                        var corners = new List<AtlasFoldRules.Corner>();
                        int[] cornerOf = AtlasFoldRules.Corners(uvFlat, tris, foldU, foldV, corners);
                        int firstCorner = cVerts.Count;
                        foreach (var corner in corners)
                        {
                            int oldI = corner.Vertex;
                            cVerts.Add(local.MultiplyPoint3x4(v[oldI]));
                            Vector2 u = mUV ? uv[oldI] : Vector2.zero;
                            Vector2 inCell = flat ? new Vector2(r.x + r.width * 0.5f, r.y + r.height * 0.5f)
                                           : ts0 != null ? ts0.Cell(u, r, corner.TileU, corner.TileV)
                                           : new Vector2(r.x + AtlasFoldRules.Place(u.x, corner.TileU) * r.width, r.y + AtlasFoldRules.Place(u.y, corner.TileV) * r.height);
                            if (carried)
                            {
                                if (!ts0.TiledU && NationFlagCut.WithinOneTile(ts0.RawU0, ts0.RawU1)) inCell.x = r.x + NationFlagCut.PlaceInTile(u.x, ts0.RawU0) * r.width;
                                if (!ts0.TiledV && NationFlagCut.WithinOneTile(ts0.RawV0, ts0.RawV1)) inCell.y = r.y + NationFlagCut.PlaceInTile(u.y, ts0.RawV0) * r.height;
                            }
                            cUV.Add(inCell);
                            cNorm.Add(mNorm ? local.MultiplyVector(nr[oldI]).normalized : Vector3.up);
                        }
                        foreach (int number in cornerOf) cTris.Add(firstCorner + number);
                        foreach (int first in AtlasFoldRules.SeamOf(corners)) seamOf.Add(firstCorner + first);
                        haveUV |= mUV; haveNorm = true;
                    }
                }
            }
            // E3: a rigged/skinned-only FBX imports as SkinnedMeshRenderers, which this static combine (MeshFilter-only) never
            // sees -> cVerts is empty. Without this guard the bake would complete and ship a 0-vertex, INVISIBLE unit with a
            // valid-looking registry entry (only trace: "verts=0" in a log). Fail loudly; rigged models belong on the Animated path.
            if (cVerts.Count == 0)
                return Fail($"{name}: the static combine found no mesh geometry (0 vertices) — the model likely imports as " +
                            "skinned meshes (a rigged FBX) the static path can't read. Use the Animated bake, or check the model imported correctly.");
            Lap("albedo atlas pack");
            mesh = new Mesh { name = name + "_ModelMesh", indexFormat = UnityEngine.Rendering.IndexFormat.UInt32 };
            mesh.SetVertices(cVerts);
            if (haveUV) mesh.SetUVs(0, cUV);
            if (haveNorm) mesh.SetNormals(cNorm);
            mesh.SetTriangles(cTris, 0);
            return null;
        }

        // --- 2) normalize: recenter, scale longest axis -> size, align longest -> Y (+ rotationEuler) ---
        BakeResult? ScaleAndRotate()
        {
            mesh.RecalculateBounds();
            var bb = mesh.bounds; dims = bb.size;
            float longest = Mathf.Max(dims.x, Mathf.Max(dims.y, dims.z));
            float scl = longest > 0f ? size / longest : 1f;
            // Single static convention (2026-09-12): the geometry arrives from glbconv already in the baker's Z-up
            // frame (skinned sources evaluated at bind pose), so there is NO auto-align — Rotation is the only
            // orientation knob, exactly like the animated path. (The old longest-axis heuristic guessed by dims,
            // which made the legacy static frame model-dependent on top of being pitched; every pre-2026-09-12
            // static entry re-bakes into the unified frame and may need its Rotation re-dialed once.)
            // REGISTRY ROTATION SEMANTICS (PR #35 review P1 — ChatGPT caught it, the (0,0,0) acceptance test
            // couldn't): the fields mean X = pitch, Y = HEADING/yaw, Z = roll, and rig_anim.py applies them in the
            // Blender Z-up world as Rz(Y) @ Rx(X) @ Ry(Z) (rig_anim.py "registry semantics" block). This mesh is in
            // the SAME Z-up frame, so a plain Quaternion.Euler(x,y,z) would spin Y about the FORE/AFT axis (a roll)
            // — the paths would disagree at every nonzero rotation. Replicate rig_anim's composition on the frame's
            // component axes: apply Ry(Z) first, then Rx(X), then Rz(Y).
            // MIRROR CONJUGATION (drilled 2026-09-12, the (0,45,0) cross-bake: the two noses swung to OPPOSITE
            // sides): both importers x-flip the data (RH file -> LH Unity), but the animated rotation is baked in
            // Blender BEFORE that flip while this one is applied AFTER it — so this rotation must be the mirror
            // conjugate, F·R·F⁻¹: same axes, NEGATED yaw and roll angles, pitch (about the mirror axis) unchanged.
            Quaternion rot = Quaternion.AngleAxis(-cfg.rotationEuler.y, new Vector3(0f, 0f, 1f))   // registry Y = yaw, about frame UP (z) — mirror-negated
                           * Quaternion.AngleAxis(cfg.rotationEuler.x, new Vector3(1f, 0f, 0f))    // registry X = pitch, about frame SWAY (x) — the mirror axis, unchanged
                           * Quaternion.AngleAxis(-cfg.rotationEuler.z, new Vector3(0f, 1f, 0f));  // registry Z = roll, about frame FORE/AFT (y) — mirror-negated
            var vv = mesh.vertices; var nrm = mesh.normals;
            for (int i = 0; i < vv.Length; i++) vv[i] = rot * ((vv[i] - bb.center) * scl);
            mesh.vertices = vv;
            if (nrm != null && nrm.Length == vv.Length) { for (int i = 0; i < nrm.Length; i++) nrm[i] = rot * nrm[i]; mesh.normals = nrm; }
            return null;
        }

        // --- 3) position: box centred horizontally, keel -> z=0, then the configured offset (z = waterline) ---
        // ONE PLACEMENT DEFINITION FOR BOTH PATHS (2026-09-20, user: "switching between static and animated should
        // give the same result in both facing and offset"). rig_anim.py now places the animated rig the same way and
        // measures after ITS rotation fold, so this measures after the rotation too, on the same box. Step 2 already
        // centred the box BEFORE rotating, and for every axis-aligned rotation (0, +-90, 180) the rotated box still
        // has its centre on the origin — so this adds nothing for the entries people actually dial, and no existing
        // static bake moves. At an odd angle the two definitions genuinely differ, and the rotated box's own centre
        // is the one rig_anim can see, so that is the one both paths use.
        BakeResult? Place()
        {
            mesh.RecalculateBounds();
            var placed = mesh.bounds;
            BakerRules.Placement(placed.min.x, placed.max.x, placed.min.y, placed.max.y, placed.min.z,
                                 out double swayD, out double foreD, out double raiseD);
            float raise = (float)raiseD, sway = (float)swayD, fore = (float)foreD;
            var vr = mesh.vertices;
            for (int i = 0; i < vr.Length; i++)
                vr[i] = new Vector3(vr[i].x + sway + cfg.positionOffset.x, vr[i].y + fore + cfg.positionOffset.y, vr[i].z + raise + cfg.positionOffset.z);
            mesh.vertices = vr;
            Debug.Log($"[Factory] {name}: verts={mesh.vertexCount}, rawBox={dims}, size={size}, offset={cfg.positionOffset}, normals={cfg.normals}");
            return null;
        }

        // --- 3.4) winding fix (optional): CAD/"sketch" meshes have inconsistent face winding, so the engine culls half
        // their faces and parts render invisible (e.g. a hovercraft skirt). Rewind primary faces OUTWARD, keeping each
        // authored twin opposite its own face. Measured from
        // the ORIGIN, which after step 3 sits BELOW the raised model — so "outward" points horizontally out for low
        // side-walls like the skirt (not downward, as a model-CENTRE reference wrongly would). This is the exact test
        // from the retired HovercraftModel builder (Dot(geoNormal, a+b+c) < 0 => flip). Lighter than double-sided (no
        // extra geometry); assumes a roughly convex hull (true for vehicles). Preferred for CAD hulls; use double-sided
        // for genuinely non-convex thin shells.
        BakeResult? FixWinding()
        {
            if (cfg.windingFix)
            {
                int flipped = FixStaticWinding(mesh);
                if (cfg.doubleSided) RecalculateNormalsAcrossSeams(mesh, seamOf);   // the legacy back shell needs normals for its offset
                Debug.Log($"[Factory] {name} winding fix flipped {flipped}/{mesh.GetIndexCount(0) / 3} tris");
            }
            return null;
        }

        // --- 3.45) height-based UVs (optional): override the mesh UVs with U = position along the length (Y after align),
        // V = normalized height (Z). A vertical-gradient albedo then reads by HEIGHT regardless of the source/CAD UVs —
        // e.g. a black skirt low + grey hull high. The documented recipe (retired HovercraftModel builder).
        BakeResult? MapUVsByHeight()
        {
            if (cfg.heightUV)
            {
                var vp = mesh.vertices;
                float mnz = float.MaxValue, mxz = float.MinValue, mny = float.MaxValue, mxy = float.MinValue;
                foreach (var p in vp) { if (p.z < mnz) mnz = p.z; if (p.z > mxz) mxz = p.z; if (p.y < mny) mny = p.y; if (p.y > mxy) mxy = p.y; }
                float hz = Mathf.Max(1e-4f, mxz - mnz), ly = Mathf.Max(1e-4f, mxy - mny);
                var uv = new Vector2[vp.Length];
                for (int i = 0; i < vp.Length; i++) uv[i] = new Vector2((vp[i].y - mny) / ly, (vp[i].z - mnz) / hz);
                mesh.uv = uv;
                Debug.Log($"[Factory] {name} height-based UVs (V=height): vertical-gradient albedo maps low->high");
            }
            return null;
        }

        // --- 3.5) double-sided (optional): the engine culls backfaces, so single-sided / CAD "sketch" meshes whose faces
        // are wound inward render INVISIBLE in-game (e.g. a hovercraft skirt). Append a REVERSED copy of every triangle,
        // on duplicated verts with flipped normals, so every surface has a face on BOTH sides. Non-destructive; doubles
        // the triangle count. The back shell is nudged slightly inward so it isn't coincident with the front (coincident
        // faces make the game's alpha-to-coverage shader read ~50% transparent).
        BakeResult? AddBackFaces()
        {
            if (cfg.doubleSided)
            {
                var sv = mesh.vertices; var sn = mesh.normals; var su = mesh.uv; var st = mesh.triangles;
                bool hasN = sn != null && sn.Length == sv.Length;
                bool hasU = su != null && su.Length == sv.Length;
                int vn = sv.Length;
                float off = Mathf.Max(0.002f, size * 0.004f);
                var nv = new Vector3[vn * 2]; var nn = new Vector3[vn * 2]; var nu = new Vector2[vn * 2];
                for (int i = 0; i < vn; i++)
                {
                    nv[i] = sv[i];
                    nv[vn + i] = hasN ? sv[i] - sn[i].normalized * off : sv[i];
                    if (hasN) { nn[i] = sn[i]; nn[vn + i] = -sn[i]; }
                    if (hasU) { nu[i] = su[i]; nu[vn + i] = su[i]; }
                }
                var nt = new int[st.Length * 2];
                System.Array.Copy(st, nt, st.Length);
                for (int i = 0; i < st.Length; i += 3)
                { nt[st.Length + i] = st[i] + vn; nt[st.Length + i + 1] = st[i + 2] + vn; nt[st.Length + i + 2] = st[i + 1] + vn; }
                mesh.Clear(); mesh.indexFormat = UnityEngine.Rendering.IndexFormat.UInt32;
                mesh.SetVertices(nv); if (hasN) mesh.SetNormals(nn); if (hasU) mesh.SetUVs(0, nu); mesh.SetTriangles(nt, 0);
                if (seamOf.Count == vn) for (int i = 0; i < vn; i++) seamOf.Add(vn + seamOf[i]);   // the back shell's corners pair up as the front's do
                Debug.Log($"[Factory] {name} double-sided: {st.Length / 3} -> {nt.Length / 3} tris");
            }
            return null;
        }

        // --- 4) atlas (multi-material: the packed atlas built above; single: pick the one extracted albedo) ---
        BakeResult? SaveAtlas()
        {
            atlas = packMaterials ? packedAtlas : BuildAtlas(resDir, name, cfg, staticDetail);
            atlas = ResizeAtlas(atlas, cfg.atlasMaxDim);
            // Tint the marked Banner cells and, when enabled, the marked Flag cells while the atlas is writable.
            if (wantFlags && markFlags && noModelFile &&
                (cachedArgs?.EndsWith(":banners4", StringComparison.Ordinal) == true ||
                 cachedArgs?.EndsWith(":banners3", StringComparison.Ordinal) == true))
                Debug.LogWarning($"[Factory] {name} flags in the owner's colour: the extracted model was made with the box clear, so only its banners are marked. " +
                                 "Choose the model file again and bake to tint the flags too.");
            tintMask = (cfg.empireFlags || markedBanners.Count > 0) && atlas != null
                ? StaticFlagMask(atlas, name, cfg, AtlasOnly(atlasRects, pagePlan), AtlasOnly(tintCells, pagePlan), AtlasOnly(bannerCells, pagePlan)) : null;
            FinalizeAtlas(atlas, name);
            // delete-first like the animated path: CreateAsset over an existing _Atlas.asset can keep the STALE atlas (old
            // skin) on a re-bake -- the same in-place-overwrite trap the mesh/prefab/skeleton delete-first block below fixes.
            AssetDatabase.DeleteAsset("Assets/Resources/" + name + "_Atlas.asset");
            AssetDatabase.CreateAsset(atlas, "Assets/Resources/" + name + "_Atlas.asset");
            if (tintMask != null)
            {
                string tintMaskPath = "Assets/Resources/" + name + "_TintMask.asset";
                AssetDatabase.DeleteAsset(tintMaskPath);   // delete-first, like the atlas
                AssetDatabase.CreateAsset(tintMask, tintMaskPath);
            }
            // FULL-SIZE PICTURES: slot 0 is the atlas asset above (the atlas, or the first picture when nothing needs one);
            // every further slot's picture is capped at the Atlas size, compressed and saved the same way.
            foreach (string stale in TexturePageOutputs()) AssetDatabase.DeleteAsset("Assets/Resources/" + name + stale);
            if (pagePlan != null)
            {
                slotTextures[0] = atlas;
                for (int slot = 1; slot < slotTextures.Length; slot++)
                {
                    var picture = ResizeAtlas(slotTextures[slot], cfg.atlasMaxDim);
                    picture.name = TexturePageRules.TextureName(name, slot);
                    FinalizeAtlas(picture, name);
                    AssetDatabase.CreateAsset(picture, "Assets/Resources/" + picture.name + ".asset");
                    slotTextures[slot] = picture;
                }
                Debug.Log($"[Factory] {name} full-size pictures: " + string.Join(", ", slotTextures.Select((tex, slot) =>
                    $"{tex.name} {tex.width}x{tex.height} {tex.format}" + (slot == 0 && pagePlan.Atlas ? " (the atlas)" : ""))));
            }
            if (matList.Count > 1)
                BuildSurfaceAtlases(name, cfg, AtlasOnly(matList.ToArray(), pagePlan), AtlasOnly(atlasRects, pagePlan),
                    AtlasOnly(tileSpans, pagePlan), atlas.width, atlas.height);
            Lap("combine + transforms + atlas DXT/surface");
            return null;
        }

        // --- 5) Faceted shading: unweld so each triangle gets its own face normal ---
        BakeResult? UnweldForFacets()
        {
            if (cfg.normals == NormalsMode.Faceted)
            {
                var sv = mesh.vertices; var suv = mesh.uv; var st = mesh.triangles;
                bool hasUV = suv != null && suv.Length == sv.Length;
                var nv = new Vector3[st.Length]; var nuv = new Vector2[st.Length]; var nt = new int[st.Length];
                for (int i = 0; i < st.Length; i++) { nv[i] = sv[st[i]]; if (hasUV) nuv[i] = suv[st[i]]; nt[i] = i; }
                mesh.Clear(); mesh.indexFormat = UnityEngine.Rendering.IndexFormat.UInt32;
                mesh.vertices = nv; if (hasUV) mesh.uv = nuv; mesh.triangles = nt;
            }
            return null;
        }

        // --- 5.5) a reversed copy lying exactly on a face is moved a hair off it (CoincidentTwinGap: the game misdraws two
        // faces in one place - black and white triangles on a two-sided turret in game, 2026-12-04, while every Unity
        // preview was clean). May add vertices, so before the rig. Compute faceted normals on their original faces.
        // For a welded pair, defer rebuilding missing normals or normals after winding repair until the two sides
        // have separate vertices and their normals can no longer cancel on a shared corner.
        BakeResult? PartTwins()
        {
            bool faceted = cfg.normals == NormalsMode.Faceted;
            if (faceted) mesh.RecalculateNormals();
            bool parted = PartCoincidentTwins(mesh, name, faceted ? null : seamOf);
            if (!faceted && ((cfg.windingFix && (!cfg.doubleSided || parted)) || !mesh.HasVertexAttribute(VertexAttribute.Normal)))
                RecalculateNormalsAcrossSeams(mesh, seamOf);
            Lap("coincident twins parted");
            return null;
        }

        // --- 6) rig + bake skeleton (the proven vehicle rig) ---
        BakeResult? BuildRig()
        {
            root = new GameObject(name + "_Model");
            var dummy = new GameObject("Dummy_Root"); dummy.transform.SetParent(root.transform); dummy.transform.localPosition = Vector3.zero;
            bone = new GameObject("Base");       bone.transform.SetParent(dummy.transform);  bone.transform.localPosition = Vector3.zero;
            var bind = new Matrix4x4();
            bind.SetRow(0, new Vector4(1f, 0f, 0f, 0f));
            bind.SetRow(1, new Vector4(0f, 0f, 1f, 0.101f));
            bind.SetRow(2, new Vector4(0f, -1f, 0f, -0.069f));
            bind.SetRow(3, new Vector4(0f, 0f, 0f, 1f));
            mesh.boneWeights = Enumerable.Repeat(new BoneWeight { boneIndex0 = 0, weight0 = 1f }, mesh.vertexCount).ToArray();
            mesh.bindposes = new[] { bind };
            mesh.RecalculateBounds();
            mesh.RecalculateTangents();
            // MULTI-MESH SPLIT (2026-09-13, the Bremen): the engine's 16,320-quad draw ceiling is per FRAGMENT
            // (the pawn compute shader's 255x64 stride is compiled in — raising it shreds pawns; unit-mesh-render-clamp
            // notes). With the entry's OPT-IN checkbox on, a mesh over the ceiling splits into spatial chunks, one
            // SkinnedMeshRenderer each in the same prefab — the SDK's Skeleton.Reimport turns every SMR into its own
            // skinnedMeshInfos entry, and the plugin appends a FragmentEntry per overflow chunk (<name>_ModelMesh_B..)
            // so the whole ship draws. Off (the default) keeps the classic single mesh + warn-and-clip: extra fragments
            // are extra draw work, so going multi-fragment stays a conscious per-model choice.
            Lap("rig + bind + tangents");
            return null;
        }

        // NATION FLAGS: the Flag part leaves the body here - after the last step that moves or copies vertices, before
        // the body is split for the quad ceiling. The body keeps the name the plugin renames onto the donor's.
        BakeResult? CutNationFlag()
        {
            flagPieces = null;
            if (anyNationCell)
            {
                flagPieces = NationFlagBake.Cut(mesh, name, atlasRects, nationCells, flatSwatch, nationOwnMapping, EngineQuadCeiling, cfg.nationFlagMirror);
                if (flagPieces != null)
                {
                    UnityEngine.Object.DestroyImmediate(mesh);
                    mesh = flagPieces.Body;
                }
                // a cut that was refused (the log says why): "baked whole" must be the bake's own mesh, so the flag's vertices
                // go back to the centre of a flat-colour cell, where the bake reads every flat material (review of PR #381)
                else NationFlagBake.PinFlatCells(mesh, atlasRects, nationCells, flatSwatch);
                Lap("nation flag cut");
            }
            return null;
        }

        // FULL-SIZE PICTURES: every slot's faces become draw pieces of their own, each cut for the quad ceiling as the
        // whole body is without the box. chunkSlot: per draw piece, the slot whose texture it shows.
        BakeResult? SplitForTheGame()
        {
            chunkSlot = null; string pageRefusal = null;
            chunks = pagePlan != null ? SplitTexturePages(mesh, name, pagePlan.Slots, cfg.multiMesh, out chunkSlot, out pageRefusal)
                       : cfg.multiMesh ? SplitForQuadCeiling(mesh, name) : new List<Mesh> { mesh };
            Lap("multi-mesh split");
            // The split returns new meshes. Keep only the pieces that will become assets.
            if (pagePlan != null)
            {
                UnityEngine.Object.DestroyImmediate(mesh);
                if (chunks == null)
                {
                    if (flagPieces != null)
                    {
                        UnityEngine.Object.DestroyImmediate(flagPieces.Chunk);
                        UnityEngine.Object.DestroyImmediate(flagPieces.Picture);
                    }
                    return Fail(pageRefusal);
                }
            }
            if (chunks == null)
                return Fail(OverFragmentsMessage(name, mesh.triangles));
            bodyChunks = chunks.Count;
            // PACK MESH FOR THE GAME (QuadPairing.cs): the body pieces, after the last step that cuts them and before they
            // become assets. The flag piece is added after it and is not packed: its twin for the nation's picture is cut
            // from the same faces, and the two stay as the cut made them.
            packedQuads = null;
            if (cfg.packMesh) { packedQuads = PackForGame(chunks, bodyChunks, name); Lap("pack mesh for the game"); }
            if (flagPieces != null) chunks.Add(flagPieces.Chunk);   // a draw piece like the overflow chunks: asset, renderer in the prefab, fragment in the game
            return null;
        }

        // Re-bake = clean slate: delete prior outputs so nothing is overwritten IN PLACE. In-place overwrite leaves Unity
        // serving a stale cached mesh/prefab to the skeleton bake below -> the shipped skeleton lags a bake behind and the
        // ship renders 90 deg off in-game even though the (force-reimported) preview looks right. Fresh assets == first bake.
        BakeResult? SaveMeshAssets()
        {
            foreach (var old in new[] { "_ModelMesh.asset", "_Mat.mat", "_Model.prefab", "_Skeleton.asset" })
                AssetDatabase.DeleteAsset("Assets/Resources/" + name + old);
            for (char c = 'B'; c <= 'H'; c++)   // stale overflow chunks from a previous (bigger) bake must not outlive it
                AssetDatabase.DeleteAsset("Assets/Resources/" + name + "_ModelMesh_" + c + ".asset");
            // E7: a prior ANIMATED bake left <name>_Preview.prefab (+ _PreviewMesh/_PreviewMat) in FactorySource, and the
            // window's LoadPreview PREFERS that over the static _Model.prefab whenever it exists — so without this a static
            // re-bake would keep showing the OLD animated model in the preview. The static path has no _Preview of its own
            // (its preview IS the _Model prefab), so delete the stale animated-preview assets to fall through to it.
            for (int i = 1; i < 32; i++) AssetDatabase.DeleteAsset(PreviewMeshPath(sourceDir, name, i));   // numbered multi-SMR clones swept with the rest
            foreach (var pv in new[] { "_Preview.prefab", "_PreviewMesh.asset", "_PreviewMat.mat" })
                AssetDatabase.DeleteAsset(sourceDir + "/" + name + pv);
            foreach (var chunk in chunks)
                AssetDatabase.CreateAsset(chunk, "Assets/Resources/" + chunk.name + ".asset");
            if (flagPieces != null) AssetDatabase.CreateAsset(flagPieces.Picture, "Assets/Resources/" + flagPieces.Picture.name + ".asset");
            return null;
        }

        // The preview's materials: one for the atlas, one more for every full-size picture.
        BakeResult? SaveMaterials()
        {
            mat = new Material(Shader.Find("Standard")) { name = name + "_Mat", mainTexture = atlas };
            mat.SetFloat("_Glossiness", 0f); mat.SetFloat("_Metallic", 0f);   // matte (Standard defaults to 0.5 smoothness -> glossy on dark textures, e.g. tyres)
            if (cfg.unitPreviewAlphaCut) CutAsTheGame(mat);
            // surface-map atlases (when packed above): the swizzled PREVIEW variant (never the game-RGB _NormalAtlas — the
            // Standard shader decodes the swizzle) at a calibrated scale. Full strength read as chaos on the dense temple
            // maps (user-verified: fine at low scale, "crap" at 1.0 after every re-bake reset) — 0.35 is the shipped
            // default; taste-tune the Normal Map scale on <name>_Mat freely, the next Bake restores 0.35.
            var bumpPrev = AssetDatabase.LoadAssetAtPath<Texture2D>("Assets/Resources/" + name + "_NormalAtlasPrev.asset");
            if (bumpPrev != null)
            {
                mat.SetTexture("_BumpMap", bumpPrev);   // the swizzled PREVIEW variant — relief strength is baked into the data
                mat.EnableKeyword("_NORMALMAP");
                Debug.Log($"[Factory] {name} preview bump bound: {bumpPrev.name} (relief baked at 35%)");
            }
            AssetDatabase.CreateAsset(mat, "Assets/Resources/" + name + "_Mat.mat");
            // FULL-SIZE PICTURES: a material per slot, so every preview in the editor (they draw this prefab's renderers with
            // their own materials) shows each draw piece with its picture, as the plugin does in the game.
            slotMats = new List<Material> { mat };
            for (int slot = 1; pagePlan != null && slot < slotTextures.Length; slot++)
            {
                var slotMat = new Material(Shader.Find("Standard")) { name = TexturePageRules.MaterialName(name, slot), mainTexture = slotTextures[slot] };
                slotMat.SetFloat("_Glossiness", 0f); slotMat.SetFloat("_Metallic", 0f);
                if (cfg.unitPreviewAlphaCut) CutAsTheGame(slotMat);
                AssetDatabase.CreateAsset(slotMat, "Assets/Resources/" + slotMat.name + ".mat");
                slotMats.Add(slotMat);
            }
            return null;
        }

        // A renderer per draw piece, the prefab, and the prefab the skeleton is baked from.
        BakeResult? SavePrefab()
        {
            for (int ci = 0; ci < chunks.Count; ci++)
            {
                var meshGO = new GameObject("Unit_" + name + (ci == 0 ? "" : ci >= bodyChunks ? "_Flag" : "_" + (char)('A' + ci))); meshGO.transform.SetParent(root.transform);
                meshGO.transform.localRotation = Quaternion.Euler(270f, 0f, 0f);
                var smr = meshGO.AddComponent<SkinnedMeshRenderer>();
                smr.sharedMesh = chunks[ci]; smr.bones = new[] { bone.transform }; smr.rootBone = bone.transform; smr.updateWhenOffscreen = true;
                smr.sharedMaterial = chunkSlot != null && ci < chunkSlot.Length ? slotMats[chunkSlot[ci]] : mat;   // the flag piece, added after the split, reads the atlas
            }

            var anim = root.AddComponent<Animator>();
            anim.avatar = AvatarBuilder.BuildGenericAvatar(root, "");
            string prefabPath = "Assets/Resources/" + name + "_Model.prefab";
            PrefabUtility.SaveAsPrefabAsset(root, prefabPath);
            // NATION FLAGS: the skeleton is baked from a second prefab that also holds the picture copy of the Flag part, so
            // the copy is in the unit's mesh collection without being in <name>_Model.prefab - every preview in the editor
            // draws that prefab's renderers, and the copy lies exactly on the flag with texture coordinates that mean
            // nothing on the atlas. The animated split's prefab (SplitPrefabPath) is the precedent and the same file name.
            string skeletonPrefabPath = prefabPath;
            if (flagPieces != null)
            {
                var pictureGO = new GameObject("Unit_" + name + "_NationFlag"); pictureGO.transform.SetParent(root.transform);
                pictureGO.transform.localRotation = Quaternion.Euler(270f, 0f, 0f);
                var pictureSmr = pictureGO.AddComponent<SkinnedMeshRenderer>();
                pictureSmr.sharedMesh = flagPieces.Picture; pictureSmr.bones = new[] { bone.transform }; pictureSmr.rootBone = bone.transform; pictureSmr.sharedMaterial = mat; pictureSmr.updateWhenOffscreen = true;
                skeletonPrefabPath = SplitPrefabPath(name);
                PrefabUtility.SaveAsPrefabAsset(root, skeletonPrefabPath);
            }
            UnityEngine.Object.DestroyImmediate(root);
            AssetDatabase.SaveAssets(); AssetDatabase.Refresh();
            TestPoll();
            // A re-bake overwrites the mesh/prefab IN PLACE, so LoadAssetAtPath below can return Unity's STALE cached copy --
            // which makes the skeleton bake from last bake's geometry and ship a skeleton lagging a bake behind (wrong
            // orientation in-game while the preview looks right). Force a synchronous reimport so the skeleton reads fresh.
            foreach (var chunk in chunks)
                AssetDatabase.ImportAsset("Assets/Resources/" + chunk.name + ".asset", ImportAssetOptions.ForceUpdate | ImportAssetOptions.ForceSynchronousImport);
            AssetDatabase.ImportAsset(prefabPath, ImportAssetOptions.ForceUpdate | ImportAssetOptions.ForceSynchronousImport);
            if (flagPieces != null)
            {
                AssetDatabase.ImportAsset("Assets/Resources/" + flagPieces.Picture.name + ".asset", ImportAssetOptions.ForceUpdate | ImportAssetOptions.ForceSynchronousImport);
                AssetDatabase.ImportAsset(skeletonPrefabPath, ImportAssetOptions.ForceUpdate | ImportAssetOptions.ForceSynchronousImport);
            }
            prefab = AssetDatabase.LoadAssetAtPath<GameObject>(skeletonPrefabPath);
            if (prefab == null && flagPieces != null) return Fail($"{name}: the prefab the skeleton is baked from did not import ({skeletonPrefabPath}).");
            Lap("mesh assets + prefab (imports)");
            return null;
        }

        // The game's skeleton asset from the prefab (the SDK's SetPrefab and Reimport), and what it measured.
        BakeResult? BakeSkeleton()
        {
            var skelType = AppDomain.CurrentDomain.GetAssemblies().SelectMany(SafeTypes)
                .FirstOrDefault(t => t.FullName == "Amplitude.Mercury.Animation.Skeleton");
            if (skelType == null) return Fail("Amplitude Skeleton type not found");
            string skelPath = "Assets/Resources/" + name + "_Skeleton.asset";
            skel = ScriptableObject.CreateInstance(skelType);
            AssetDatabase.CreateAsset(skel, skelPath);
            if (!InvokeReq(skelType, "SetPrefab", new[] { typeof(GameObject) }, skel, new object[] { prefab }, out var err)) return Fail(err);
            if (!InvokeReq(skelType, "Reimport", Type.EmptyTypes, skel, null, out err)) return Fail(err);
            EditorUtility.SetDirty(skel);
            AssetDatabase.SaveAssets(); AssetDatabase.Refresh();
            TestPoll();
            Lap("skeleton (SDK SetPrefab/Reimport)");
            int chunksOverCeiling = ReportBakedQuads(skelType, skel, name);
            if (packedQuads != null) { string packProblem = CheckPackedQuads(skel, name, packedQuads); if (packProblem != null) return Fail(packProblem); }
            // MULTI-MESH VERIFICATION (review P1): the split PROMISED every chunk fits; if the SDK paired fewer
            // triangles than estimated and a chunk still measures over, shipping it would silently clip in-game —
            // fail instead (E5 restores the previous bake) and say what to do. Single-mesh bakes keep the classic
            // warn-only behavior: no promise was made there.
            if (cfg.multiMesh && chunksOverCeiling > 0)
                return Fail($"{name}: {chunksOverCeiling} baked chunk(s) still measure over the {EngineQuadCeiling:N0}-quad " +
                            "ceiling — the SDK paired fewer triangles than the split estimated. The previous bake was restored; " +
                            "lower the detail slightly (dials or 'Reduce to ~tris') and re-bake.");
            return null;
        }

        // The GUIDs the registry entry names, each checked, and the result.
        BakeResult Finish()
        {
            string skelGuid = AmplitudeGuid(skel), atlasGuid = AmplitudeGuid(atlas);
            string tintMaskGuid = tintMask != null ? AmplitudeGuid(tintMask) : "";
            // empty GUID = the SDK skeleton bake produced nothing -> fail loudly instead of writing a dead registry entry.
            if (string.IsNullOrEmpty(skelGuid) || skelGuid == "0,0,0,0") return Fail($"{name}: skeleton bake produced an empty GUID (SetPrefab/Reimport did nothing).");
            if (tintMask != null && (string.IsNullOrEmpty(tintMaskGuid) || tintMaskGuid == "0,0,0,0"))
                return Fail($"{name}: the flag mask asset produced an empty GUID.");
            Lap("quad report + finish");
            string[] pageGuids = pagePlan != null ? slotTextures.Skip(1).Select(AmplitudeGuid).ToArray() : null;
            if (pageGuids != null && pageGuids.Any(guid => string.IsNullOrEmpty(guid) || guid == "0,0,0,0"))
                return Fail($"{name}: a full-size picture was saved without a GUID, so the game could not load it.");
            Debug.Log($"[Factory] {name} DONE. skeleton={skelGuid} atlas={atlasGuid}" + (tintMask != null ? $" flagMask={tintMaskGuid}" : "") +
                      (pageGuids != null ? $" pictures={string.Join(" ", pageGuids)}" : ""));
            extraction = (selectionPath, useMarked);
            return new BakeResult { ok = true, packedPieces = packedQuads?.Count ?? 0, skeletonGuid = skelGuid, atlasGuid = atlasGuid, pageAtlasGuids = pageGuids, tintMaskGuid = tintMaskGuid, bbox = dims };
        }
    }
}
