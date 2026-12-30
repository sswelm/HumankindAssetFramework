// UniversalBaker.AnimatedBake.cs - one animated bake, stage by stage (UniversalBaker.BuildAnimated, through
// BuildAnimatedInner): every unit with a rig.
//
// Until 2026-12-30 this was ONE method, BuildAnimatedInner, of 852 lines: the steps its comments number 1 to 6 and
// everything that grew between them. The steps are methods now, run by Run() in the order they always ran, and what
// they share is the fields below, each listed under the stage that sets it first. The code was MOVED, by a script that
// rewrote nothing but the declarations of what became a field (`string name = ...` is `name = ...`): the statements and
// their order are the method's. So are the comments, but for a few put beside the code they are about. The dates and
// names in the comments say why each rule is there.
//
// A stage returns null to go on, or the bake's result to end it, so every `return Fail(...)` of the one method stands
// in a stage word for word. The timing lines (Lap) name the same spans as before: a lap may end in a later stage than
// the one its name suggests, which is how the one method counted them.
//
// TWO ROUTES run through these stages, and `glbRoute` says which: the C# rig (a GLB with every clip) and Blender's
// (an FBX, one more per role). CheckSlimCache and SlimRig can turn a bake from the first to the second.
//
// The static bake is UniversalBaker.StaticBake.cs.

using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using UnityEditor;
using UnityEngine;
using Debug = UnityEngine.Debug;

public static partial class UniversalBaker
{
    sealed class AnimatedBake
    {
        BakeConfig cfg;
        // ConvertForDeploy
        System.Diagnostics.Stopwatch lapWatch; System.Diagnostics.Stopwatch lapTotal; bool glbRoute;
        // PrepareFolders
        string name; float size; string resDir; string animDir; string projRoot; string fsDir; string staticKey; string sharedMtl;
        bool legacyFlagExtract; bool canExtractMaterials;
        // NameOutputs
        string fbxRel; string fbxFull; string glbRel; string glbFull; string rolesSidecarFull; string slimOut; string moveFbxRel; string afterFbxRel;
        string attackFbxRel; string combatFbxRel; string preMoveFbxRel; string idleFbxRel; string idleAltFbxRel; string idleAlt2FbxRel;
        bool wantAfter; bool wantAttack; bool wantCombat; bool wantPreMove; bool wantIdle; bool wantIdleAlt; bool wantIdleAlt2; bool roleFbxMissing;
        // CheckSlimCache
        bool toolNewer; bool srcNewer; string slimArgsKey; string slimArgsFull; bool argsChanged; bool sidecarMissing; bool rigFellBack;
        string rigFallbackWhy; string slimArgsKeyFallback;
        // ExtractMaterials
        string fsResDir;
        // LoadAlbedos
        List<string> albedoIds; List<KeyValuePair<string, Texture2D>> orderedAlb; bool multiMat;
        // LoadSurfaceDetail
        DetailSource animatedDetail; bool[] animatedShaded;
        // ImportRig
        GameObject fbxGo; string rigRel; Dictionary<string, UnityEngine.Object> glbClipByRole; List<Mesh> glbMeshes;
        // MakeAtlas
        List<Mesh> previewMeshes; Texture2D atlas; Texture2D tintMask;
        // SplitForTheGame
        GameObject skelSource; Dictionary<string, int[]> packedQuads;
        // BakeSkeleton
        ScriptableObject skel;
        // FindClipCollection
        Type clipType; Type adbType; object skelGuidObj; FieldInfo skelField;
        // BakeClips
        UnityEngine.Object clipColl; UnityEngine.Object clipMoveColl; UnityEngine.Object clipAfterColl; UnityEngine.Object clipAttackColl;
        UnityEngine.Object clipCombatColl; UnityEngine.Object clipPreMoveColl; UnityEngine.Object clipIdleColl; UnityEngine.Object clipIdleAltColl;
        UnityEngine.Object clipIdleAlt2Coll;
        // CheckGuids
        string skelGuid; string atlasGuid; string clipGuid; string tintMaskGuid;
        // CheckRoleGuids
        string clipMoveGuid; string clipAfterGuid; string clipAttackGuid; string clipCombatGuid; string clipPreMoveGuid; string clipIdleGuid;
        string clipIdleAltGuid; string clipIdleAlt2Guid;

        internal AnimatedBake(BakeConfig cfg) { this.cfg = cfg; }

        // The stages, in the order the one method ran them. A stage returns null to go on, or the result that ends the bake.
        // [lap "x"] = the stage writes the Console's timing line of that name.
        internal BakeResult Run()
        {
            return CheckName()             // a plain resource name
                ?? ConvertForDeploy()      // the C# route or Blender's; a rigid-parts source converted to a rig   [lap "deploy conversion (cached, or in process)"]
                ?? PrepareFolders()        // the unit's earlier outputs deleted; its folders; the extraction's files
                ?? NameOutputs()           // the slim's files on either route; the roles asked for
                ?? CheckSlimCache()        // is the slim older than its source or tool, or made with other settings? May turn to Blender's route
                ?? SlimRig()               // 1) the rig slimmed (not when it is reused): in C#, or by Blender when the C# route leaves the model to it
                ?? ImportSlim()            // the slim is there; Unity imports the FBX
                ?? SweepDroppedRoles()     // the files of roles the recipe no longer has
                ?? ImportRoleClips()       // the FBX route: a file per role
                ?? ExtractMaterials()      // the materials' pictures into FactorySource
                ?? LoadAlbedos()           // the pictures; one atlas picture or a packed atlas
                ?? LoadSurfaceDetail()     // the Bake surface detail box: the source's maps read   [lap "1) rig slim (in process or Blender) + role imports"]
                ?? ImportRig()             // 2) the rig in Unity, at the size asked for   [lap "2) rig import (ModelImporter, or the GLB rig)"]
                ?? MakeAtlas()             // 3) the atlas, the tint mask
                ?? SplitForTheGame()       // 3b) draw pieces under the quad ceiling; Pack mesh   [lap "3) atlas + multi-fragment split"]
                ?? BakeSkeleton()          // 4) the game's skeleton, and its quads against the ceiling   [lap "4) skeleton (SDK SetPrefab/Reimport)"]
                ?? FindClipCollection()    // 5) the game's clip collection type, and its field for the skeleton
                ?? BakeClips()             // a collection for the primary clip and for each role   [lap "5) clip collections (SetFromDirectory/Reimport)"]
                ?? MakePreview()           // 6) the preview's prefab
                ?? CheckGuids()            // the GUIDs; the bake ends if the skeleton's, the clip's or the flag mask's is empty
                ?? CheckRoleGuids()        // the roles' GUIDs, checked
                ?? Finish();               // the result   [lap "6) preview + prop-fit prefabs"]
        }

        // STAGE TIMING (2026-11-09, "it takes way too long compared to other bakes"): the static path has had one console
        // line per stage since 2026-09-13; the animated path had none, so a slow animated bake named nothing. Same shape:
        // one line per stage, every bake - the deploy conversion first (its own laps come from BlenderDeployInProcess).
        void Lap(string stage)
        {
            Debug.Log($"[Factory] {cfg.resourceName} timing: {stage,-44} {lapWatch.Elapsed.TotalSeconds,6:0.0}s   (total {lapTotal.Elapsed.TotalSeconds:0.0}s)");
            lapWatch.Restart();
        }

        // A plain resource name: it is a folder name, a file prefix and an argument to Blender.
        BakeResult? CheckName()
        {
            if (string.IsNullOrEmpty(cfg.resourceName)) return Fail("resourceName is required");
            // Same up-front name validation as the static path (it was missing here): the name is a folder name, a
            // filename prefix, and a quoted Blender argument — a space/quote fails cryptically deep in a shell-out.
            foreach (char c in cfg.resourceName)
                if (!(char.IsLetterOrDigit(c) || c == '_' || c == '-'))
                    return Fail($"resource name '{cfg.resourceName}' contains an invalid character ('{c}'). " +
                                "Use letters, digits, '_' or '-' only — no spaces (e.g. 'AttackHelicopter').");
            return null;
        }

        // Which route slims the rig, and a rigid-parts source converted to a rig first (the deploy recipe).
        BakeResult? ConvertForDeploy()
        {
            lapWatch = System.Diagnostics.Stopwatch.StartNew();
            lapTotal = System.Diagnostics.Stopwatch.StartNew();
            glbRoute = UseGlbRigRoute(cfg.rigRoute);   // step (g): the in-process port's GLB, or rig_anim.py's FBX
            if (!glbRoute && !BlenderAvailable()) return Fail("Animated import needs Blender installed (auto-detected, or set EditorPrefs 'HAF.BlenderPath').");
            if (cfg.deployConvert)
            {
                // recipe-driven pre-step: convert the raw rigid-parts source, then bake the CONVERTED rig. Overwriting
                // cfg.modelFile (a struct copy) routes every downstream step — the source-newer cache buster included —
                // through the converted file, so a knob change reconverts AND re-slims with no extra plumbing.
                string conv = EnsureDeployConverted(cfg, out string convErr);
                if (conv == null) return Fail(convErr);
                cfg.modelFile = conv;
                Lap("deploy conversion (cached, or in process)");
            }
            return null;
        }

        // Deletes the unit's earlier outputs (a bake that fails gets them back from the transaction round it), then the folders
        // the bake writes to and reads from, and whether the shared extraction can be used.
        BakeResult? PrepareFolders()
        {
            name = cfg.resourceName;
            size = cfg.size > 0f ? cfg.size : 5f;

            if (!AssetDatabase.IsValidFolder("Assets/Resources")) AssetDatabase.CreateFolder("Assets", "Resources");
            SweepAllOutputs(name);   // cross-path sweep: a previous STATIC bake's mesh/prefab must not ship alongside
            // Bake INPUTS (OBJ / albedos / preview prefab) go OUTSIDE Resources, into Assets/FactorySource. Unity force-
            // includes EVERYTHING under a Resources folder in the build — even unreferenced source — which bloated the mod
            // bundle (416MB) AND shipped the raw extractable source of licensed assets (a Fab-license breach). The baked
            // OUTPUTS (_Skeleton/_Atlas/_ModelMesh/_Mat/_Model.prefab) stay in Resources ROOT: they're self-contained
            // (reference only each other, never the source) and MUST ship + load by GUID. FactorySource is not shipped.
            resDir = "Assets/FactorySource/" + name;
            if (!AssetDatabase.IsValidFolder("Assets/FactorySource")) AssetDatabase.CreateFolder("Assets", "FactorySource");
            if (!AssetDatabase.IsValidFolder(resDir)) AssetDatabase.CreateFolder("Assets/FactorySource", name);
            // Bake the FBX into a DEDICATED subfolder that holds ONLY our clip. The ClipCollection's SetFromDirectory scans a
            // whole folder for animation FBX, so if we dropped it in resDir it would also pick up any OTHER fbx there (e.g. a
            // hand-made drone_rigged_slim.fbx) and bake a 2-clip collection — the runtime then resolves the wrong clip and the
            // model tears apart. Isolating the fbx makes the bake correct regardless of what else is in the resource folder.
            animDir = resDir + "/anim";
            if (!AssetDatabase.IsValidFolder(animDir)) AssetDatabase.CreateFolder(resDir, "anim");
            projRoot = Directory.GetParent(Application.dataPath).FullName;
            fsDir = Path.Combine(Application.dataPath, "FactorySource", name);
            Directory.CreateDirectory(fsDir);
            staticKey = Path.Combine(fsDir, name + ".extract.args.txt");
            // Earlier review builds wrote marked materials into the shared folder. Protect existing edits, but
            // don't let that material table remap a rig whose material names don't carry the flag marker.
            sharedMtl = Path.Combine(fsDir, name + ".mtl");
            legacyFlagExtract = File.Exists(staticKey) && File.ReadAllText(staticKey).EndsWith(":flags1", StringComparison.Ordinal)
                && File.Exists(sharedMtl) && File.ReadLines(sharedMtl).Any(line => System.Text.RegularExpressions.Regex.IsMatch(
                    line, @"^newmtl mat[0-9]+_" + EmpireFlagGlb.Marker));
            canExtractMaterials = (cfg.materialMode == MaterialMode.Multi || cfg.materialMode == MaterialMode.Auto)
                && !string.IsNullOrEmpty(cfg.modelFile) && File.Exists(cfg.modelFile) && HafModelLoader.CanRead(cfg.modelFile);
            if (legacyFlagExtract && (cfg.keepTexture || !canExtractMaterials))
                return Fail($"{name}: the shared extraction has the old static flag layout. Select a readable model and Auto or Multi material mode, then bake once with 'Keep extracted texture' off.");
            return null;
        }

        // The files the rig slim writes, on either route, and which roles the recipe asks for.
        BakeResult? NameOutputs()
        {
            fbxRel = animDir + "/" + name + "_anim.fbx";
            fbxFull = Path.Combine(projRoot, fbxRel);
            // the GLB route's outputs (step (g)): ONE file with every clip, and the roles sidecar naming the primary's and each role's animation
            glbRel = animDir + "/" + name + "_anim.glb";
            glbFull = Path.Combine(projRoot, glbRel);
            rolesSidecarFull = Path.Combine(fsDir, name + "_anim.roles.txt");
            slimOut = glbRoute ? glbFull : fbxFull;
            // STATE-DRIVEN role outputs (Phase 2): rig_anim exports each role's clip to a sibling anim_<role>/ folder —
            // one FBX per folder, so each ClipCollection folder-scan sees exactly one clip.
            if (cfg.animStateDriven && string.IsNullOrWhiteSpace(cfg.animClipMove))
                return Fail("state-driven: the MOVEMENT clip is required (pick it in the Animation Lab).");
            moveFbxRel = resDir + "/anim_move/" + name + "_anim.fbx";
            afterFbxRel = resDir + "/anim_after/" + name + "_anim.fbx";
            attackFbxRel = resDir + "/anim_attack/" + name + "_anim.fbx";
            combatFbxRel = resDir + "/anim_combat/" + name + "_anim.fbx";
            preMoveFbxRel = resDir + "/anim_premove/" + name + "_anim.fbx";
            idleFbxRel = resDir + "/anim_idle/" + name + "_anim.fbx";
            idleAltFbxRel = resDir + "/anim_idlealt/" + name + "_anim.fbx";
            idleAlt2FbxRel = resDir + "/anim_idlealt2/" + name + "_anim.fbx";
            wantAfter = cfg.animStateDriven && !string.IsNullOrWhiteSpace(cfg.animClipAfter);
            wantAttack = cfg.animStateDriven && !string.IsNullOrWhiteSpace(cfg.animClipAttack);
            wantCombat = cfg.animStateDriven && !string.IsNullOrWhiteSpace(cfg.animClipCombat);
            wantPreMove = cfg.animStateDriven && !string.IsNullOrWhiteSpace(cfg.animClipPreMove);
            wantIdle = cfg.animStateDriven && !string.IsNullOrWhiteSpace(cfg.animClipIdle);
            wantIdleAlt = cfg.animStateDriven && !string.IsNullOrWhiteSpace(cfg.animClipIdleAlt);
            wantIdleAlt2 = cfg.animStateDriven && !string.IsNullOrWhiteSpace(cfg.animClipIdleAlt2);
            roleFbxMissing = !glbRoute && RoleFbxMissing();
            return null;
        }

        bool RoleFbxMissing() => cfg.animStateDriven &&
            (!File.Exists(Path.Combine(projRoot, moveFbxRel)) || (wantAfter && !File.Exists(Path.Combine(projRoot, afterFbxRel)))
                                                              || (wantAttack && !File.Exists(Path.Combine(projRoot, attackFbxRel)))
                                                              || (wantCombat && !File.Exists(Path.Combine(projRoot, combatFbxRel)))
                                                              || (wantPreMove && !File.Exists(Path.Combine(projRoot, preMoveFbxRel)))
                                                              || (wantIdle && !File.Exists(Path.Combine(projRoot, idleFbxRel)))
                                                              || (wantIdleAlt && !File.Exists(Path.Combine(projRoot, idleAltFbxRel)))
                                                              || (wantIdleAlt2 && !File.Exists(Path.Combine(projRoot, idleAlt2FbxRel))));

        // Can the slim of an earlier bake be reused? Not when a tool, the source or a setting changed since. The last block turns
        // the bake to Blender's route when the C# route left this model to Blender at the same settings last time.
        BakeResult? CheckSlimCache()
        {
            // TOOL-VERSION CACHE-BUSTER (2026-07-19): a cached slim FBX older than rig_anim.py itself is stale — a
            // pipeline fix would otherwise be silently skipped by the reuse path and re-wrap the old (possibly broken)
            // FBX (exactly how the frozen-runner fix got bypassed on its first bake).
            string rigScript = HafPackageContext.ToolPath("rig_anim.py");
            toolNewer = File.Exists(rigScript) && File.Exists(slimOut) &&
                             File.GetLastWriteTimeUtc(rigScript) > File.GetLastWriteTimeUtc(slimOut);
            if (toolNewer) Debug.Log($"[Factory] {name}: rig_anim.py is newer than the cached slim FBX — re-slimming (tool changed).");
            // SOURCE-FILE CACHE-BUSTER (2026-07-19): same trap class as the tool buster — the slim cache keyed only on
            // SETTINGS, so replacing the source model file with identical settings silently reused the OLD slim (the
            // howitzer re-baked from a stale migration-era FBX after its GLB was restored). Re-slim when the source
            // model is newer than the cached FBX.
            srcNewer = !string.IsNullOrEmpty(cfg.modelFile) && File.Exists(cfg.modelFile) && File.Exists(slimOut) &&
                            File.GetLastWriteTimeUtc(cfg.modelFile) > File.GetLastWriteTimeUtc(slimOut);
            if (srcNewer) Debug.Log($"[Factory] {name}: the source model file is newer than the cached slim FBX — re-slimming (source changed).");
            // SETTINGS-FINGERPRINT CACHE-BUSTER (2026-08-01, review MED): the busters above catch a changed TOOL or SOURCE
            // FILE, but the slim FBX was never keyed on the rig_anim ARGUMENTS — so with 'Reuse extracted' on, changing the
            // clip / rotation / bone-strip / convert-rig / any state-role clip silently reused a slim baked with the OLD
            // settings (baking the wrong clip or orientation). Mirror the deploy path's .args.txt sidecar: re-slim when the
            // fingerprint differs — or is absent (a pre-fix FBX re-slims once, harmlessly identical when nothing changed).
            var inv = System.Globalization.CultureInfo.InvariantCulture;
            slimArgsKey = string.Join("|",
                cfg.modelFile ?? "",   // also catches a switch to a DIFFERENT source file whose mtime isn't newer than the cached FBX (srcNewer only sees a newer mtime)
                cfg.targetTris > 0 ? cfg.targetTris.ToString() : "0",
                (cfg.animateBones ?? "").Trim(), (cfg.animClip ?? "").Trim(),
                cfg.materialMode != MaterialMode.Single ? "keepmats" : "single",
                $"{cfg.rotationEuler.x.ToString("0.###", inv)},{cfg.rotationEuler.y.ToString("0.###", inv)},{cfg.rotationEuler.z.ToString("0.###", inv)}",
                cfg.convertRig ? "1" : "0", cfg.autoGroundWheels ? "1" : "0", (cfg.socketBones ?? "").Trim(),
                cfg.keepTranslations ? "1" : "0", (cfg.staticParts ?? "").Trim(), cfg.localNodeAnim ? "1" : "0",
                cfg.animStateDriven ? "1" : "0",
                (cfg.animClipMove ?? "").Trim(), (cfg.animClipAfter ?? "").Trim(), (cfg.animClipAttack ?? "").Trim(),
                (cfg.animClipCombat ?? "").Trim(), (cfg.animClipPreMove ?? "").Trim(), (cfg.animClipIdle ?? "").Trim(),
                (cfg.animClipIdleAlt ?? "").Trim(), (cfg.animClipIdleAlt2 ?? "").Trim(),
                glbRoute ? "route=csharp:" + BlenderRigAnimInProcess.CacheRevision : "route=blender");   // the route and the C# port's revision: a switch re-slims, and so does a changed port
            slimArgsFull = Path.Combine(fsDir, name + "_anim.args.txt");
            argsChanged = File.Exists(slimOut) && (!File.Exists(slimArgsFull) || File.ReadAllText(slimArgsFull) != slimArgsKey);
            sidecarMissing = glbRoute && !File.Exists(rolesSidecarFull);   // the GLB without its roles sidecar is half an output
            if (argsChanged) Debug.Log($"[Factory] {name}: a slim setting changed (clip/rotation/rig args) — re-slimming.");
            // THE PORT'S LAST WORD (review of step (g)): a bake on the GLB route that the port left to Blender stamps the FBX it got
            // with the FALLBACK key - the same settings and port revision take the FBX route up front next time (the port is
            // deterministic: its decline would be the same) and reuse that FBX; a changed setting or a bumped CacheRevision asks
            // the port again. Without it the next bake found the csharp stamp and a GLB of an OLDER key beside it, and reused that.
            rigFellBack = false; rigFallbackWhy = null;   // the port's reason when this bake takes the FBX route in its place (the result says so)
            slimArgsKeyFallback = slimArgsKey.Replace("route=csharp:", "route=csharp-fallback:");
            if (glbRoute && BakerRules.CanReuseRigFallback(cfg.reuseExtracted, File.Exists(fbxFull),
                File.Exists(slimArgsFull) && File.ReadAllText(slimArgsFull) == slimArgsKeyFallback,
                File.Exists(rigScript) && File.Exists(fbxFull) && File.GetLastWriteTimeUtc(rigScript) > File.GetLastWriteTimeUtc(fbxFull),
                !string.IsNullOrEmpty(cfg.modelFile) && File.Exists(cfg.modelFile) && File.Exists(fbxFull) && File.GetLastWriteTimeUtc(cfg.modelFile) > File.GetLastWriteTimeUtc(fbxFull)))
            {
                Debug.Log($"[Factory] {name}: the C# rig port left this model to Blender at these settings (its last bake) - taking the FBX route up front; a changed setting or a changed port asks it again.");
                glbRoute = false; slimOut = fbxFull; rigFellBack = true; rigFallbackWhy = "the port left this model to Blender at these settings on its last bake";
                argsChanged = false; sidecarMissing = false; roleFbxMissing = RoleFbxMissing();
                toolNewer = File.Exists(rigScript) && File.GetLastWriteTimeUtc(rigScript) > File.GetLastWriteTimeUtc(fbxFull);
                srcNewer = !string.IsNullOrEmpty(cfg.modelFile) && File.Exists(cfg.modelFile) && File.GetLastWriteTimeUtc(cfg.modelFile) > File.GetLastWriteTimeUtc(fbxFull);
            }
            return null;
        }

        // The slim: by the C# port on the C# route, by Blender on the other or when the port leaves the model to it.
        // --- 1) Blender: slim the rigged model (keep armature + clip, clamp frame range, optional bone strip, albedo) ---
        BakeResult? SlimRig()
        {
            if (!string.IsNullOrEmpty(cfg.modelFile) && (!cfg.reuseExtracted || !File.Exists(slimOut) || roleFbxMissing || sidecarMissing || toolNewer || srcNewer || argsChanged))
            {
                // 0 = decimation OFF, honoring the Factory's "(0 = off)" label — it silently meant 12,000 here for
                // years, which shredded the tank's subdivided link-cell treads into cross-cell spikes (2026-07-26).
                // High-poly models are now the modder's deliberate choice; the shared-buffer budget is theirs to mind.
                int target = cfg.targetTris > 0 ? cfg.targetTris : 0;
                string albedoOut = Path.Combine(fsDir, name + "_albedo.png");
                // 'Keep texture': skip regenerating an existing extracted albedo (rig_anim skips export on an empty path),
                // so a hand-edited texture survives geometry re-slims. A missing albedo is always (re)extracted.
                if (cfg.keepTexture && File.Exists(albedoOut))
                { Debug.Log($"[Factory] {name}: keeping the existing extracted albedo (hand-edit protection)."); albedoOut = ""; }
                string albedoStamp = Path.Combine(fsDir, name + ".albedo.src");
                DateTime oldAlbedoTime = File.Exists(albedoOut) ? File.GetLastWriteTimeUtc(albedoOut) : DateTime.MinValue;
                bool keepMats = cfg.materialMode != MaterialMode.Single;   // Auto/Multi keep the material slots so the atlas step can pack them (Single collapses to 1, the old default)
                // state roles for rig_anim's argv[9]: "move=<clip>[;after=<clip>]" — one shared rest, one FBX per role
                string stateRoles = RigAnimStateRoles(cfg);
                // The args sidecar is a SUCCESS stamp. Invalidate it before Blender starts: a failed run may leave a
                // newer primary and every role filename on disk, making the timestamp and presence checks (CheckSlimCache) pass
                // on the next bake even though the last role FBX may be only partly written.
                if (File.Exists(slimArgsFull)) File.Delete(slimArgsFull);
                bool slimOk = false;
                if (glbRoute)
                {
                    // THE SLIM IN C# (step (g) of replacing Blender, 2026-10-14; BlenderRigAnimInProcess): the port runs the script's
                    // four stages and writes the GLB its stage 4 scene exports to - every stage and the file held to Blender by
                    // tools/riganim_drill.sh. What it names as Blender's (a Fallback) takes the FBX route for THIS bake, said in the
                    // Console; the script's own exits stop the bake here as they would there.
                    try
                    {
                        EditorUtility.DisplayProgressBar("Model Factory", "Rig slim (in process): the clip, the rig, the join, the export…", 0.3f);
                        var swRig = System.Diagnostics.Stopwatch.StartNew();
                        void RigCheckpoint()
                        {
                            try { BakeTestRunnerWindow.Progress.Heartbeat(); } catch { }
                            BakeTestRunnerWindow.Progress.ThrowIfCancelled();
                            if (swRig.ElapsedMilliseconds >= ProcTimeoutMs) throw new TimeoutException("the in-process rig slim exceeded " + (ProcTimeoutMs / 1000) + " seconds");
                        }
                        var inProc = BlenderRigAnimInProcess.Run(cfg.modelFile, glbFull, RigAnimArgv(cfg, target, albedoOut, keepMats), RigCheckpoint);
                        foreach (var line in inProc.Log) Debug.Log("[rig_anim] " + line.Trim());
                        foreach (var w in inProc.Log.Where(l => l.Contains("RIGANIM WARN"))) Debug.LogWarning("[Factory] " + w.Trim());   // as on the Blender route: the script's own warnings raised
                        if (inProc.Written)
                        {
                            if (inProc.AlbedoBytes != null && !WriteAlbedoPng(inProc, out string albErr)) return Fail($"{name}: the rig slim's albedo could not be written - {albErr}");
                            File.WriteAllText(rolesSidecarFull, BlenderRigAnimInProcess.RolesSidecar(inProc.PrimaryAction, inProc.RoleActions));
                            slimOk = true;
                        }
                        else if (inProc.ScriptExit)
                        {
                            LastRigAnimError = inProc.Log.LastOrDefault(l => l.Contains("RIGANIM ERROR"))?.Trim() ?? "";
                            return Fail(LastRigAnimError.Length > 0 ? "rig slim failed: " + LastRigAnimError : "rig slim failed: the script stops before writing (see the [rig_anim] log).");
                        }
                        else
                        {
                            // a shape the port NAMES is Blender's by design, said at info level; a port that CRASHED is a warning - the
                            // bake still goes through Blender, but a regression in the port must not hide behind a working script
                            if (inProc.UseBlender.StartsWith("the C# rig run failed", StringComparison.Ordinal))
                                Debug.LogWarning("[Factory] rig slim: the C# port CRASHED, using Blender's FBX route instead - " + inProc.UseBlender + ". A crash is not a named shape: report it with the model.");
                            else Debug.Log("[Factory] rig slim: using Blender's FBX route because " + inProc.UseBlender + ".");
                            if (!BlenderAvailable()) return Fail("rig slim: " + inProc.UseBlender + ". That leaves this model to Blender, which is not installed (it is auto-detected, or set EditorPrefs 'HAF.BlenderPath').");
                            glbRoute = false; slimOut = fbxFull;
                            rigFellBack = !inProc.UseBlender.StartsWith("the C# rig run failed", StringComparison.Ordinal);   // transient crashes retry the port next bake
                            rigFallbackWhy = inProc.UseBlender;
                            // a GLB and sidecar of an earlier key must not survive the fallback: the next bake would find them under the csharp stamp
                            foreach (var stale in new[] { glbFull, rolesSidecarFull })
                                try { if (File.Exists(stale)) File.Delete(stale); } catch (Exception ex) { Debug.LogWarning("[Factory] could not remove the stale slim GLB output " + stale + ": " + ex.Message); }
                        }
                    }
                    catch (OperationCanceledException) { throw; }
                    finally { EditorUtility.ClearProgressBar(); }
                }
                if (!glbRoute)
                try
                {
                    slimOk = RigAnimViaBlender(cfg.modelFile, fbxFull, target, cfg.animateBones ?? "", cfg.animClip ?? "", albedoOut, keepMats, cfg.rotationEuler, cfg.convertRig, stateRoles, cfg.autoGroundWheels, cfg.socketBones, cfg.keepTranslations, cfg.staticParts ?? "", cfg.localNodeAnim);
                }
                finally
                {
                    // The primary is also a reuse signal when the user later bakes without a model file. Never leave
                    // a file from a failed or cancelled run eligible for that path.
                    if (!slimOk && File.Exists(fbxFull))
                    {
                        try { File.Delete(fbxFull); }
                        catch (Exception ex) { Debug.LogWarning("[Factory] could not remove the failed slim FBX: " + ex.Message); }
                    }
                }
                if (!slimOk)
                    return Fail(LastRigAnimError.Length > 0
                        ? "Blender animated slim failed: " + LastRigAnimError
                        : "Blender animated slim failed (see console). Is the model rigged with the named animation clip(s)?");
                if (File.Exists(albedoOut) && File.GetLastWriteTimeUtc(albedoOut) != oldAlbedoTime)
                {
                    try { File.WriteAllText(albedoStamp, DetailStamp(cfg.modelFile)); }
                    catch (IOException e) { Debug.LogWarning($"[Factory] {name}: could not record the extracted albedo's source ({e.Message})."); }
                }
                AssetDatabase.Refresh();   // the role folders are new on disk — let Unity discover them before importing
                try { File.WriteAllText(slimArgsFull, rigFellBack ? slimArgsKeyFallback : slimArgsKey); } catch { }   // restore the success stamp only after the slim completes (the fallback key when the port declined)
            }
            return null;
        }

        // The slim's file is there; on the FBX route Unity imports it.
        BakeResult? ImportSlim()
        {
            if (!glbRoute)
            {
                if (!File.Exists(fbxFull)) return Fail("no slim FBX at " + fbxRel + " — bake with a Model file first (Reuse extracted needs an existing one).");
                AssetDatabase.ImportAsset(fbxRel, ImportAssetOptions.ForceUpdate);
            }
            else if (!File.Exists(glbFull) || !File.Exists(rolesSidecarFull)) return Fail("no slim GLB (with its roles sidecar) at " + glbRel + " — bake with a Model file first (Reuse extracted needs an existing one).");
            TestPoll();
            return null;
        }

        // ROLES THIS RECIPE NO LONGER WANTS (review of PR #107): rig_anim clears the previous run's clip for every role it is
        // about to write; a role DROPPED from the recipe (or state-driven mode switched off) is not among those, and its
        // FBX under FactorySource stayed, referenced by nothing. Swept here, after the run, by the same role table
        // (BakerRules.Roles); FactorySource is a delete-guard root, so a copy is kept. The role's _Clips<Role> collection
        // is NOT swept: the registry entry on disk references it until this bake's save succeeds, and a failure after
        // this point rolls back only the whitelisted outputs (third review of PR #107).
        BakeResult? SweepDroppedRoles()
        {
            {
                var wantedRoles = new List<string>();
                if (cfg.animStateDriven) wantedRoles.Add("move");
                if (wantAfter) wantedRoles.Add("after"); if (wantAttack) wantedRoles.Add("attack"); if (wantCombat) wantedRoles.Add("combat");
                if (wantPreMove) wantedRoles.Add("premove"); if (wantIdle) wantedRoles.Add("idle"); if (wantIdleAlt) wantedRoles.Add("idlealt"); if (wantIdleAlt2) wantedRoles.Add("idlealt2");
                var swept = new List<string>();
                foreach (var rel in BakerRules.StaleRoleFbx(resDir, name, wantedRoles))
                    if (File.Exists(Path.Combine(projRoot, rel)) && AssetDatabase.DeleteAsset(rel)) swept.Add(rel);
                if (swept.Count > 0) Debug.Log($"[Factory] {name}: removed the FBX of {swept.Count} role(s) this recipe no longer uses (the delete guard keeps a copy): {string.Join(", ", swept)}");
            }
            return null;
        }

        // The FBX route's file per role: there, and imported.
        BakeResult? ImportRoleClips()
        {
            if (cfg.animStateDriven && !glbRoute)   // the FBX route's role files; the GLB carries every role in one file
            {
                if (!File.Exists(Path.Combine(projRoot, moveFbxRel))) return Fail("state-driven: the Blender step produced no Movement FBX (" + moveFbxRel + ") — check the Movement clip name.");
                AssetDatabase.ImportAsset(moveFbxRel, ImportAssetOptions.ForceUpdate);
                if (wantAfter)
                {
                    if (!File.Exists(Path.Combine(projRoot, afterFbxRel))) return Fail("state-driven: the Blender step produced no After FBX (" + afterFbxRel + ") — check the After clip name.");
                    AssetDatabase.ImportAsset(afterFbxRel, ImportAssetOptions.ForceUpdate);
                }
                if (wantAttack)
                {
                    if (!File.Exists(Path.Combine(projRoot, attackFbxRel))) return Fail("state-driven: the Blender step produced no Attack FBX (" + attackFbxRel + ") — check the Attack clip name.");
                    AssetDatabase.ImportAsset(attackFbxRel, ImportAssetOptions.ForceUpdate);
                }
                if (wantCombat)
                {
                    if (!File.Exists(Path.Combine(projRoot, combatFbxRel))) return Fail("state-driven: the Blender step produced no Combat FBX (" + combatFbxRel + ") — check the Combat-idle clip name.");
                    AssetDatabase.ImportAsset(combatFbxRel, ImportAssetOptions.ForceUpdate);
                }
                if (wantPreMove)
                {
                    if (!File.Exists(Path.Combine(projRoot, preMoveFbxRel))) return Fail("state-driven: the Blender step produced no Pre-movement FBX (" + preMoveFbxRel + ") — check the Pre-movement clip name.");
                    AssetDatabase.ImportAsset(preMoveFbxRel, ImportAssetOptions.ForceUpdate);
                }
                if (wantIdle)
                {
                    if (!File.Exists(Path.Combine(projRoot, idleFbxRel))) return Fail("state-driven: the Blender step produced no Idle-override FBX (" + idleFbxRel + ") — check the Idle clip name.");
                    AssetDatabase.ImportAsset(idleFbxRel, ImportAssetOptions.ForceUpdate);
                }
                if (wantIdleAlt)
                {
                    if (!File.Exists(Path.Combine(projRoot, idleAltFbxRel))) return Fail("state-driven: the Blender step produced no Idle-alt FBX (" + idleAltFbxRel + ") — check the Idle-alt clip name.");
                    AssetDatabase.ImportAsset(idleAltFbxRel, ImportAssetOptions.ForceUpdate);
                }
                if (wantIdleAlt2)
                {
                    if (!File.Exists(Path.Combine(projRoot, idleAlt2FbxRel))) return Fail("state-driven: the Blender step produced no Idle-alt-2 FBX (" + idleAlt2FbxRel + ") — check the Idle-alt 2 clip name.");
                    AssetDatabase.ImportAsset(idleAlt2FbxRel, ImportAssetOptions.ForceUpdate);
                }
            }
            return null;
        }

        // The materials' pictures, extracted from the source (not when the extraction is reused).
        BakeResult? ExtractMaterials()
        {
            fsResDir = Path.Combine(Directory.GetParent(Application.dataPath).FullName, resDir);
            // The MTL + per-material albedos come from the glbconv extraction — which the ANIMATED path never ran: it
            // silently piggybacked on files left behind by an earlier static-style extraction (the original howitzer had
            // them; a FRESH resource dir does not, and the bake quietly fell back to a single atlas — every part sampled
            // material 0: the sandbox howitzer's borked wheel/legs). Generate them here when Multi/Auto needs them,
            // stale-checked against the (possibly deploy-converted) model file; 'Keep extracted texture' protects
            // hand-edited albedos exactly like the single-albedo path.
            if (canExtractMaterials)
            {
                string mtlPath = sharedMtl;
                // SOURCE-IDENTITY CACHE-BUSTER (canoe finding 2026-07-30, same trap class as the slim-FBX busters):
                // mtime alone can't tell WHICH model file produced the extraction — toggling deployConvert OFF left the
                // deploy_converted.glb's 3-material MTL (written later) looking "fresh" for the raw 4-material GLB, so
                // the Cloth submesh never got an atlas rect (sail sampled Bark / unmapped grey). Stamp the extraction
                // with its source path+mtime and re-extract on any mismatch.
                string stampPath = mtlPath + ".src";
                string stamp = DetailStamp(cfg.modelFile) + "|" + HafModelLoader.CacheRevision;
                // FRESHNESS BY STAMP, PRESENCE BY EITHER SHAPE (review finding 2, 2026-09-07). glbconv writes an MTL
                // only for MULTI-material sources, so the old "MTL exists and is newer" freshness test read PERMANENTLY
                // stale for a 1-material GLB — the hygiene below then deleted <name>_albedo.png and re-ran glbconv on
                // EVERY bake. Worse, the keepTexture bypass also demanded the MTL, so the checkbox could never protect
                // a single-material model's hand-edited albedo: it was deleted and re-extracted pristine each bake —
                // the exact loss the checkbox exists to prevent. The stamp (source path + mtime, written after every
                // successful extraction regardless of shape) is the freshness test for both shapes now.
                string singleAlbPath = Path.Combine(fsResDir, name + "_albedo.png");
                bool extractedExists = File.Exists(mtlPath) || File.Exists(singleAlbPath);
                bool stampMatches = !legacyFlagExtract && File.Exists(stampPath) && File.ReadAllText(stampPath).Trim() == stamp;
                // The decision itself is the pure kernel BakerRules.DecideExtraction (locked by BakerRulesTests) —
                // this site only gathers the facts and acts on the verdict.
                var extractionAction = BakerRules.DecideExtraction(extractedExists, stampMatches, cfg.keepTexture);
                if (extractionAction == BakerRules.ExtractionAction.KeepProtected)
                    Debug.LogWarning($"[Factory] {name}: 'Reuse extracted files' is ON but the extraction on disk was made from a different (or older) source than '{cfg.modelFile}' — baking with the KEPT files anyway. Untick it for one bake if you want a fresh extraction.");
                if (extractionAction == BakerRules.ExtractionAction.ReExtract)
                {
                    // STALE-EXTRACTION HYGIENE (the Bell H-13 chimera, 2026-09-02). Extracting a 1-material model over
                    // a 10-material extraction leaves the old MTL claiming the new source, mixing two models'
                    // extractions in one directory, silently consumed by the next bake. On a source change, remove
                    // every derived artifact before re-extracting; keepTexture (checked above) still protects
                    // hand-edited files by skipping this whole block.
                    // Each delete takes its .meta along — File.Delete bypasses the AssetDatabase, and a left-behind meta
                    // makes Unity's next refresh print one "asset can't be found" line per file.
                    DeleteExtractionFile(stampPath);
                    DeleteExtractionFile(mtlPath);
                    DeleteExtractionFile(staticKey);
                    foreach (var stale in Directory.GetFiles(fsResDir, name + "_mat*_albedo.*"))
                        if (!stale.EndsWith(".meta")) DeleteExtractionFile(stale);
                    if (File.Exists(singleAlbPath)) { DeleteExtractionFile(singleAlbPath); Debug.Log($"[Factory] {name}: source model changed — removed the stale extracted albedo (it belonged to the previous source)."); }
                    Debug.Log($"[Factory] {name}: extracting per-material albedos (glbconv) for the multi-material animated atlas…");
                    // A FAILED EXTRACTION MUST FAIL THE BAKE (review finding 3, 2026-09-07): the hygiene above has
                    // already deleted every extracted albedo, so continuing from here bakes a flat-grey atlas and
                    // reports SUCCESS — the old warning even promised a "single atlas" fallback whose inputs were
                    // just deleted. Silent wrong output is the one failure class this project does not tolerate.
                    // glbconv supersedes the rig's canonical albedo and its provenance.
                    string singleStamp = Path.Combine(fsResDir, name + ".albedo.src");
                    DeleteExtractionFile(singleStamp);
                    string extractionSource = cfg.modelFile, temporaryFbxGlb = null;
                    try
                    {
                        if (HafModelLoader.IsFbx(extractionSource))
                        {
                            if (!FbxInProcessToGlb(extractionSource, name, out temporaryFbxGlb, out string fbxWhy))
                            {
                                if (!BlenderAvailable()) return Fail("FBX material extraction needs Blender: " + fbxWhy);
                                temporaryFbxGlb = Path.Combine(Path.GetTempPath(), name + "_" + Guid.NewGuid().ToString("N") + "_materials.glb");
                                if (!ConvertFbxToGlbViaBlender(extractionSource, temporaryFbxGlb))
                                    return Fail("FBX material extraction failed (Blender's FBX to GLB export; see console)");
                            }
                            extractionSource = temporaryFbxGlb;
                        }
                        if (!ConvertGlb(extractionSource, fsResDir, name, 0))
                            return Fail("glbconv albedo extraction failed, and the previous extraction was already removed — continuing would bake a flat-grey atlas. See the [glbconv] Console error (missing dotnet/glbconv, or a broken GLB), then re-bake.");
                    }
                    finally { DeleteTemporaryFbxGlb(temporaryFbxGlb); }
                    File.WriteAllText(stampPath, stamp);
                }
            }
            return null;
        }

        // The pictures, and whether there are enough for a packed atlas.
        BakeResult? LoadAlbedos()
        {
            albedoIds = new List<string>();
            orderedAlb = LoadOrderedAlbedos(fsResDir, name, albedoIds);   // MTL-ordered (materialName -> albedo texture)
            // Decide multi-material EARLY (from the MTL on disk) — a multi-material bake rebuilds/merges the skinned mesh
            // (BuildMultiAtlasAndRemap, in MakeAtlas) and Amplitude's skeleton importer rejects that rebuilt mesh if tangents were
            // stripped, so the tangent optimization is limited to single-material models (Amplitude reads their mesh as-is).
            // Need >1 REAL albedo to pack a multi-material atlas. Multi/Auto with 0-1 albedos (e.g. a fresh extraction that
            // didn't regenerate the per-material albedos, or a misconfig) falls back to a single atlas instead of building a
            // blank 2x2 and spamming "no atlas rect — left unmapped" for every submesh.
            multiMat = orderedAlb.Count > 1
                            && (cfg.materialMode == MaterialMode.Multi || cfg.materialMode == MaterialMode.Auto);
            // A MULTI-MATERIAL SOURCE BAKED SINGLE MUST SAY SO (2026-09-02). Material mode Single with a 10-material
            // extraction on disk baked one atlas that every part sampled whole — mis-coloured everywhere — and the log
            // said nothing. Silent wrong output is the one failure class this project does not tolerate.
            if (orderedAlb.Count > 1 && !multiMat)
                Debug.LogWarning($"[Factory] {name}: the extraction lists {orderedAlb.Count} materials but Material mode is " +
                                 "Single — baking ONE atlas that every part samples whole. If parts come out mis-coloured, " +
                                 "set Material mode to Multi (or Auto) and re-bake.");
            return null;
        }

        // The Bake surface detail box: the source's maps read, and worked into the pictures when several are packed. With one
        // picture MakeAtlas works them in.
        BakeResult? LoadSurfaceDetail()
        {
            animatedDetail = null;
            animatedShaded = null;
            if (DetailAsked(cfg))
            {
                string mtlStamp = Path.Combine(fsResDir, name + ".mtl.src");
                string stamp = Path.Combine(fsResDir, name + ".albedo.src");
                // Auto with one material can use the glbconv extraction, which stamps even without an MTL.
                if (multiMat || (!File.Exists(stamp) && cfg.materialMode != MaterialMode.Single)) stamp = mtlStamp;
                string detailPath;
                if (multiMat || File.Exists(stamp))
                    detailPath = StampedDetailSource(stamp, cfg.modelFile, name);
                else if (cfg.keepTexture)
                {
                    detailPath = null;
                    Debug.LogWarning($"[Factory] {name}: 'Bake surface detail' could not identify the source of the kept albedo.");
                }
                else
                    detailPath = string.IsNullOrWhiteSpace(cfg.modelFile) ? CachedSourcePath(slimArgsFull) : cfg.modelFile;
                if (!string.IsNullOrEmpty(detailPath)) animatedDetail = LoadDetailSource(detailPath, name);
                if (multiMat && animatedDetail != null) animatedShaded = ApplySurfaceDetailAll(orderedAlb, cfg, animatedDetail, name);
            }

            Lap("1) rig slim (in process or Blender) + role imports");
            return null;
        }

        // --- 2) import the rig: the FBX through Unity's ModelImporter (Generic rig, animation, the Scale Factor), or the GLB
        //        through HafModelRig with the scale folded into the data (step (g), UniversalBaker.ImportGlbRig) ---
        BakeResult? ImportRig()
        {
            fbxGo = null; rigRel = fbxRel;
            glbClipByRole = null; glbMeshes = null;
            if (glbRoute)
            {
                if (cfg.animUnitFix) Debug.Log($"[Factory] {name}: 'Fix 100x oversize' is an FBX import setting - the GLB route folds the scale into the data (clean units) and ignores it.");
                if (!BlenderRigAnimInProcess.ParseRolesSidecar(File.ReadAllText(rolesSidecarFull), out string primaryAction, out var roleActions))
                    return Fail($"{name}: the roles sidecar beside the slim GLB is not readable ({rolesSidecarFull}) - re-bake without 'Reuse extracted'.");
                rigRel = animDir + "/" + name + "_anim.prefab";
                fbxGo = ImportGlbRig(name, animDir, glbFull, size, primaryAction, roleActions, out glbClipByRole, out glbMeshes, out string rigErr);
                if (fbxGo == null) return Fail($"{name}: the GLB rig could not be imported - {rigErr}");
                // ONE ROUTE'S OUTPUT AT A TIME (review of step (g)): the Lab's and the Factory's previews read whichever route's rig is
                // there (RigPreviewPath) - the other route's files go, or a preview would show an earlier bake's rig and clips as this one's
                var fbxGone = new List<string>();
                foreach (var rel in new[] { fbxRel }.Concat(BakerRules.StaleRoleFbx(resDir, name, new string[0])))
                    if (File.Exists(Path.Combine(projRoot, rel)) && AssetDatabase.DeleteAsset(rel)) fbxGone.Add(rel);
                if (fbxGone.Count > 0) Debug.Log($"[Factory] {name}: the GLB route replaced the FBX route's {fbxGone.Count} file(s) (the delete guard keeps a copy): {string.Join(", ", fbxGone)}");
            }
            else
            {
            DeleteGlbRigAssets(animDir);   // the GLB route's prefab, meshes, material and clip containers of an earlier bake (one route's output at a time)
            var imp = AssetImporter.GetAtPath(fbxRel) as ModelImporter;
            if (imp == null) return Fail("could not get ModelImporter for " + fbxRel);
            imp.animationType = ModelImporterAnimationType.Generic;
            imp.importAnimation = true;
            // NO KEYFRAME REDUCTION (2026-11-15): the SDK samples the clip into a per-frame pose stream of a fixed size, so
            // Unity's reduction saves nothing in the game - it can only round the motion off. (Suspected first for the
            // TankDestroyers' 2.074-degree tread link in the rig-route row; the row's census with this OFF still read 2.0743,
            // and a Blender A/B measured the loss in the FBX EXPORT instead: rig_anim.py now exports with
            // bake_anim_simplify_factor=0.) Set explicitly: a prior bake stamps the importer's setting into the .meta.
            imp.animationCompression = ModelImporterAnimationCompression.Off;
            // Tangents: EXPLICITLY set both ways (a prior bake stamps this into the .meta, so a bare "skip" leaves it stuck).
            // Single-material -> None: runtime neutralizes normal maps, so tangents are 16 B/vert of dead weight in the mesh +
            // hex skeleton. Multi-material -> CalculateMikk (the default): its mesh is REBUILT (Instantiate + submesh-merge),
            // and Amplitude's skeleton importer throws IndexOutOfRange on that rebuilt mesh if it has no tangents.
            imp.importTangents = ModelImporterTangents.CalculateMikk;   // ALWAYS keep tangents on the ANIMATED path: its skeleton bake (Amplitude MeshCollection.ImportMeshes on a real skinned mesh) reads them, and stripping them throws IndexOutOfRange (broke the single-material ReconDrone — "worked last night", i.e. before the strip). The tangent-size optimization is safe ONLY on the static path (UniversalBaker.StaticBake.cs).
            imp.globalScale = 1f;
            // "Fix 100x oversize (FBX unit scale)" — PER-MODEL toggle, because different rig exports embed different unit scales.
            // OFF: measure at the file's TRUE scale AND bake with useFileScale OFF — everything folds into globalScale, so
            //   the baked skeleton's BindPose/Local scales are all 1 (like the proven ReconDrone). A live file-scale would
            //   materialize as a 0.01-per-bindpose + x100-root sandwich that Amplitude's uniform-scale TRS composition
            //   mangles on deep bone chains (the Combine soldier's head, depth 8-9, rode ~0.7u off the shoulders).
            // ON: measure at TRUE scale then bake with the unit scale ON (the howitzer needs this; its shallow rig
            //   tolerates the sandwich). No single rule fits both — hence the toggle stays per-model.
            imp.useFileScale = false;   // ALWAYS measure raw; the bake either keeps this (OFF) or re-enables it (ON, below)
            imp.SaveAndReimport();
            fbxGo = AssetDatabase.LoadAssetAtPath<GameObject>(fbxRel);
            float longest = MeasureLongestAxis(fbxGo);
            if (cfg.animUnitFix) imp.useFileScale = true;   // bake with the embedded unit scale on (required for the correct render size)
            if (longest > 1e-4f)
            {
                imp.globalScale = size / longest;   // SDK skeleton uses the FBX native scale, so match `size` via Scale Factor
                imp.SaveAndReimport();
                fbxGo = AssetDatabase.LoadAssetAtPath<GameObject>(fbxRel);
                Debug.Log($"[Factory] {name} FBX scale factor {imp.globalScale:0.###} (native longest {longest:0.###} -> {size} units){(cfg.animUnitFix ? " [unit-fix]" : "")}");
            }
            else if (cfg.animUnitFix) { imp.SaveAndReimport(); fbxGo = AssetDatabase.LoadAssetAtPath<GameObject>(fbxRel); }   // apply useFileScale-on even if too small to rescale
            if (fbxGo == null) return Fail("imported FBX has no GameObject");
            if (cfg.animStateDriven)
            {
                // Mirror the PRIMARY FBX's final import settings onto every role FBX (same rig, different clip): the
                // clip bake samples the imported scene, so scale/rig settings must match the skeleton's source exactly.
                var roleRels = new List<string> { moveFbxRel };
                if (wantAfter) roleRels.Add(afterFbxRel);
                if (wantAttack) roleRels.Add(attackFbxRel);
                if (wantCombat) roleRels.Add(combatFbxRel);
                if (wantPreMove) roleRels.Add(preMoveFbxRel);
                if (wantIdle) roleRels.Add(idleFbxRel);
                if (wantIdleAlt) roleRels.Add(idleAltFbxRel);
                if (wantIdleAlt2) roleRels.Add(idleAlt2FbxRel);
                foreach (var roleRel in roleRels)
                {
                    var rimp = AssetImporter.GetAtPath(roleRel) as ModelImporter;
                    if (rimp == null) return Fail("could not get ModelImporter for " + roleRel);
                    rimp.animationType = ModelImporterAnimationType.Generic;
                    rimp.importAnimation = true;
                    rimp.animationCompression = imp.animationCompression;   // the role clips as faithful as the primary's
                    rimp.importTangents = ModelImporterTangents.CalculateMikk;
                    rimp.useFileScale = imp.useFileScale;
                    rimp.globalScale = imp.globalScale;
                    rimp.SaveAndReimport();
                }
            }
            }

            Lap("2) rig import (ModelImporter, or the GLB rig)");
            return null;
        }

        // --- 3) atlas: SINGLE albedo, or (for a multi-material OPEN model like a towed gun) a PACKED atlas with the skinned
        //        mesh UVs remapped per-submesh. Auto and Multi both pack when multiple albedos are available.
        //        Single makes every part sample one texture, which can mis-map separately textured parts.
        //        (fsResDir / orderedAlb / multiMat were computed up front so the importer could gate tangent-stripping.) ---
        BakeResult? MakeAtlas()
        {
            previewMeshes = null;
            atlas = multiMat
                ? BuildSharedAtlasAndRemap(fbxGo, orderedAlb, albedoIds, name, cfg, animatedShaded, out previewMeshes)   // pack + remap the skinned mesh UVs in place (SetPrefab below reads them)
                : BuildAtlas(resDir, name, cfg, animatedDetail, preferCanonical: true);
            if (glbRoute && multiMat) PersistNativeRigMeshes(fbxGo, animDir, name);
            atlas = ResizeAtlas(atlas, cfg.atlasMaxDim);
            // Establish coverage at shipping resolution while the atlas can still be edited.
            // A Banner part always takes the owner's colour; a Flag part under the box (EmpireFlagBake.Apply reads the rig's bones).
            tintMask = atlas != null ? EmpireFlagBake.Apply(fbxGo, atlas, name, cfg.empireFlags) : null;
            if (cfg.nationFlags)
                Debug.LogWarning($"[Factory] {name} nation flag: the box is for static bakes. An animated bake does not cut the Flag part out, so its units show the flag as baked.");
            FinalizeAtlas(atlas, name);
            string atlasPath = "Assets/Resources/" + name + "_Atlas.asset";
            AssetDatabase.DeleteAsset(atlasPath);
            AssetDatabase.CreateAsset(atlas, atlasPath);
            if (tintMask != null)
            {
                string tintMaskPath = "Assets/Resources/" + name + "_TintMask.asset";
                AssetDatabase.DeleteAsset(tintMaskPath);   // delete-first, like the atlas
                AssetDatabase.CreateAsset(tintMask, tintMaskPath);
            }
            AssetDatabase.SaveAssets();
            return null;
        }

        // --- 3b) MULTI-FRAGMENT SPLIT, ANIMATED (2026-09-20) — the same ceiling and the same cure as the static path.
        // The engine draws at most 16,320 quads per FRAGMENT and the steam frigate bakes 40,891: the overflow
        // SILENTLY does not render (the last-baked parts — masts, rigging — vanish first, with no error anywhere).
        // The static path has split since 2026-09-13; the checkbox did NOTHING on an animated bake, because
        // SplitForQuadCeiling had exactly one call site, in the static builder (user, 2026-09-20: "for unknown
        // reason the Multi-fragment split option no longer works" — on this path it never worked).
        //
        // Almost everything needed already existed. The splitter is general: it carries boneWeights and bindposes,
        // so a skinned chunk skins against our skeleton exactly like the body. The runtime's
        // InjectExtraMeshFragments discovers chunks from the collection BY NAME, with no registry field and no
        // path of its own — it has never cared whether the entry is animated.
        //
        // What this path does need is a PREFAB OF ITS OWN. The imported FBX is an asset, so the extra renderers go
        // on an instantiated copy (the atlas remap in MakeAtlas already mutated the shared meshes, so the copy carries the
        // remapped UVs), and the body mesh is renamed <name>_ModelMesh: that exact tail is what RenameBodyMesh
        // looks for when it retargets our body onto the donor's mesh name. Without the rename, with chunks in the
        // collection, that search falls through to index 0 — which may be a CHUNK, retargeting the wrong renderer.
        //
        // IT COSTS VERTICES, by as much as the cut decides. Every chunk duplicates the vertices along its seam,
        // and all of them share the pawn vertex buffer (1,000,000 vanilla). MEASURED on the same frigate: splitting
        // it STATIC cost 99,676 -> 125,369 verts (+26%), splitting it ANIMATED only 99,676 -> 100,648 (+1%) — the
        // partition falls differently on the two paths' meshes, so do not carry one number over to the other.
        // A full buffer stops the game uploading ANY further mesh: units and districts both stop drawing, with no
        // error anywhere (user, 2026-09-20, after a static split). F8 reports the fill; BufferOverrides raises it.
        BakeResult? SplitForTheGame()
        {
            skelSource = fbxGo;
            for (char c = 'B'; c <= 'H'; c++)   // stale chunks from a previous, bigger bake must not outlive it
                AssetDatabase.DeleteAsset("Assets/Resources/" + name + "_ModelMesh_" + c + ".asset");
            AssetDatabase.DeleteAsset("Assets/Resources/" + name + "_ModelMesh.asset");
            string splitPrefabPath = SplitPrefabPath(name);
            AssetDatabase.DeleteAsset(splitPrefabPath);
            packedQuads = null;   // "Pack mesh for the game": the SDK's expected quad indices by piece
            if (cfg.multiMesh)
            {
                var smrs = fbxGo.GetComponentsInChildren<SkinnedMeshRenderer>();
                if (smrs.Length != 1 || smrs[0].sharedMesh == null)
                    Debug.LogWarning($"[Factory] {name}: Multi-fragment split SKIPPED — the rig carries {smrs.Length} skinned mesh(es) and the split expects the single merged mesh rig_anim bakes. The bake continues unsplit; if it is over the ceiling, lower 'Reduce to ~tris'.");
                else
                {
                    var chunks = SplitForQuadCeiling(smrs[0].sharedMesh, name);
                    if (chunks == null)
                        return Fail(OverFragmentsMessage(name, smrs[0].sharedMesh.triangles));
                    if (chunks.Count > 1)
                    {
                        // PACK MESH FOR THE GAME: the chunks are meshes of this bake's own making, so they can be rebuilt
                        // here, before they become assets (the unsplit rig mesh is the importer's and is left alone).
                        if (cfg.packMesh) packedQuads = PackForGame(chunks, chunks.Count, name);
                        // The chunks must be ASSETS: the prefab below references them, and a mesh that lives only in
                        // memory is gone by the time the skeleton bake reads the prefab back.
                        foreach (var ch in chunks) AssetDatabase.CreateAsset(ch, "Assets/Resources/" + ch.name + ".asset");
                        AssetDatabase.SaveAssets();
                        // A PLAIN clone, not PrefabUtility.InstantiatePrefab: we want an independent hierarchy to save,
                        // not an instance linked to the FBX (which would save as a variant and keep the FBX's meshes).
                        var inst = UnityEngine.Object.Instantiate(fbxGo);
                        var body = inst.GetComponentsInChildren<SkinnedMeshRenderer>()[0];
                        body.sharedMesh = chunks[0];
                        // A chunk must sit in the BODY'S space. Normally the skinned mesh is a child of the FBX root,
                        // so the chunk becomes its sibling and copies its local transform. If the mesh IS the root
                        // (parent null), a sibling would be a second ROOT object and would not be saved into the prefab
                        // at all — the chunk then goes under the root with an identity transform, which is the same space.
                        Transform bodyParent = body.transform.parent;
                        for (int ci = 1; ci < chunks.Count; ci++)
                        {
                            var go = new GameObject(body.gameObject.name + "_" + (char)('A' + ci));
                            go.transform.SetParent(bodyParent != null ? bodyParent : inst.transform, false);
                            if (bodyParent != null)
                            {
                                go.transform.localPosition = body.transform.localPosition;
                                go.transform.localRotation = body.transform.localRotation;
                                go.transform.localScale = body.transform.localScale;
                            }
                            var extra = go.AddComponent<SkinnedMeshRenderer>();
                            // Same bones, same root, same material: a chunk is the body's geometry, not a second model.
                            extra.sharedMesh = chunks[ci];
                            extra.bones = body.bones; extra.rootBone = body.rootBone;
                            extra.sharedMaterials = body.sharedMaterials;
                            extra.updateWhenOffscreen = true;
                        }
                        PrefabUtility.SaveAsPrefabAsset(inst, splitPrefabPath);
                        UnityEngine.Object.DestroyImmediate(inst);
                        AssetDatabase.SaveAssets(); AssetDatabase.Refresh();
                        AssetDatabase.ImportAsset(splitPrefabPath, ImportAssetOptions.ForceUpdate | ImportAssetOptions.ForceSynchronousImport);
                        skelSource = AssetDatabase.LoadAssetAtPath<GameObject>(splitPrefabPath);
                        if (skelSource == null) return Fail($"{name}: the split prefab did not import ({splitPrefabPath}) — the skeleton would bake from the unsplit rig and the overflow would silently not render.");
                        Debug.Log($"[Factory] {name}: ANIMATED multi-fragment split — {chunks.Count} skinned fragment(s) on one skeleton, baked from {System.IO.Path.GetFileName(splitPrefabPath)}; the plugin appends a FragmentEntry per overflow chunk.");
                    }
                }
            }

            if (cfg.packMesh && packedQuads == null)
                Debug.LogWarning($"[Factory] {name}: 'Pack mesh for the game' did NOTHING on this animated bake. It packs the fragments of a Multi-fragment split, and this bake made none: the split is off, was skipped (see above), or the model fits one fragment - that mesh is the importer's own and is left alone.");

            // Double-sided for ANIMATED models is applied AT THE SOURCE — the Vehicle Lab's "Double-sided" option makes
            // vehicle_rig.py export a genuinely two-sided Spin GLB (reversed, inset faces). So there is NO runtime mesh
            // doubling here: the rigged FBX arrives already double-sided, and the rig, the atlas-remapped _PreviewMesh
            // and the baked skeleton all share the same vertex count — which is why the preview needs no special-casing
            // (the runtime doubling's count mismatch was the root of the whole half/grey/transparent preview saga).

            Lap("3) atlas + multi-fragment split");
            return null;
        }

        // --- 4) bake Skeleton from the FBX's own armature + skinned mesh (SetPrefab + Reimport, as the SDK inspector does) ---
        BakeResult? BakeSkeleton()
        {
            var skelType = FindAmpType("Amplitude.Mercury.Animation.Skeleton");
            if (skelType == null) return Fail("Amplitude Skeleton type not found");
            string skelPath = "Assets/Resources/" + name + "_Skeleton.asset";
            AssetDatabase.DeleteAsset(skelPath);
            skel = ScriptableObject.CreateInstance(skelType);
            AssetDatabase.CreateAsset(skel, skelPath);
            // Pre-check the skinned mesh's bone data: a vertex weighted to a bone index the mesh's bone list doesn't have
            // makes Amplitude's SetPrefab/Reimport (MeshCollection.ImportMeshes) throw an opaque IndexOutOfRange. Dump the
            // state and flag any mismatch clearly (this is what breaks the ReconDrone's FRESH bake).
            foreach (var smr in skelSource.GetComponentsInChildren<SkinnedMeshRenderer>())
            {
                var m = smr.sharedMesh; if (m == null) continue;
                int nBones = smr.bones != null ? smr.bones.Length : 0;
                int maxIdx = -1; var bws = m.boneWeights;
                if (bws != null) foreach (var w in bws) maxIdx = Mathf.Max(maxIdx, Mathf.Max(w.boneIndex0, w.boneIndex1), Mathf.Max(w.boneIndex2, w.boneIndex3));
                Debug.Log($"[Factory] {name} SKMESH '{smr.name}': verts={m.vertexCount} subMeshes={m.subMeshCount} mats={(smr.sharedMaterials != null ? smr.sharedMaterials.Length : 0)} bones={nBones} bindposes={(m.bindposes != null ? m.bindposes.Length : 0)} maxBoneIdxUsed={maxIdx} tangents={(m.tangents != null ? m.tangents.Length : 0)}");
                if (maxIdx >= nBones)
                    Debug.LogError($"[Factory] {name}: BONE MISMATCH — a vertex is weighted to bone index {maxIdx} but the mesh lists only {nBones} bones. THIS is the IndexOutOfRange in Amplitude's ImportMeshes (a fresh-extraction rig/decimation issue).");
            }
            if (!InvokeReq(skelType, "SetPrefab", new[] { typeof(GameObject) }, skel, new object[] { skelSource }, out var err)) return Fail(err);
            if (!InvokeReq(skelType, "Reimport", Type.EmptyTypes, skel, null, out err)) return Fail(err);
            EditorUtility.SetDirty(skel);
            AssetDatabase.SaveAssets(); AssetDatabase.Refresh();
            TestPoll();

            int animChunksOver = ReportBakedQuads(skelType, skel, name);
            if (packedQuads != null) { string packProblem = CheckPackedQuads(skel, name, packedQuads); if (packProblem != null) return Fail(packProblem); }
            // THE SPLIT MADE A PROMISE (the static path's review-P1 rule, now here too): every chunk was measured to
            // fit. If the SDK paired fewer triangles than the estimate and one still measures over, shipping it would
            // silently clip in-game — fail instead and say what to do. An unsplit bake keeps the classic warn-only
            // behaviour, because it promised nothing.
            if (cfg.multiMesh && animChunksOver > 0)
                return Fail($"{name}: {animChunksOver} baked chunk(s) still measure over the {EngineQuadCeiling:N0}-quad " +
                            "per-fragment ceiling after the split — lower 'Reduce to ~tris' and re-bake.");

            Lap("4) skeleton (SDK SetPrefab/Reimport)");
            return null;
        }

        // --- 5) bake ClipCollection: its type and its skeleton field here; BakeClips sets the skeleton guid, then
        //        SetFromDirectory (populate clips), Reimport (bake poseData) ---
        BakeResult? FindClipCollection()
        {
            clipType = FindAmpType("Amplitude.Mercury.Animation.ClipCollection");
            if (clipType == null) return Fail("Amplitude ClipCollection type not found");
            // the ClipCollection references its skeleton by Amplitude guid — set the private serialized field directly.
            // STATE-DRIVEN models bake one collection PER ROLE (idle = anim/, move = anim_move/, after = anim_after/) —
            // every collection binds the SAME skeleton guid, and every folder holds exactly one FBX (rig_anim exported
            // them from ONE shared rest), so the runtime's index-0 clip resolution stays valid for each role.
            adbType = FindAmpType("Amplitude.Framework.Asset.AssetDatabase");
            skelGuidObj = adbType?.GetMethod("GetAssetGUID", new[] { typeof(UnityEngine.Object) })?.Invoke(null, new object[] { skel });
            skelField = clipType.GetField("skeleton", BindingFlags.NonPublic | BindingFlags.Instance);
            if (skelField == null || skelGuidObj == null) return Fail("could not bind ClipCollection.skeleton (field/guid missing)");
            return null;
        }

        string BakeClipCollection(string dir, string suffix, out UnityEngine.Object collOut)
        {
            collOut = null;
            string p = "Assets/Resources/" + name + suffix + ".asset";
            AssetDatabase.DeleteAsset(p);
            var cc = ScriptableObject.CreateInstance(clipType);
            AssetDatabase.CreateAsset(cc, p);
            skelField.SetValue(cc, skelGuidObj);
            if (!InvokeReq(clipType, "SetFromDirectory", new[] { typeof(string) }, cc, new object[] { dir }, out var e2)) return e2;   // isolated folder = only that role's fbx -> one clip
            if (!InvokeReq(clipType, "Reimport", Type.EmptyTypes, cc, null, out e2)) return e2;                                        // bakes the pose data
            EditorUtility.SetDirty(cc);
            collOut = cc;
            return null;
        }

        // THE GLB ROUTE'S COLLECTIONS (step (g)): SetFromDirectory scans *.fbx only, so a clip asset is entered by its Amplitude
        // guid and Reimport reads it - the C# clip slice's proven path (PR #151, measured in Unity: frames, bones, Load)
        string BakeClipCollectionFromClip(UnityEngine.Object clipAsset, string suffix, out UnityEngine.Object collOut)
        {
            collOut = null;
            string p = "Assets/Resources/" + name + suffix + ".asset";
            AssetDatabase.DeleteAsset(p);
            var cc = ScriptableObject.CreateInstance(clipType);
            AssetDatabase.CreateAsset(cc, p);
            skelField.SetValue(cc, skelGuidObj);
            var entriesField = clipType.GetField("animationClipEntries", BindingFlags.NonPublic | BindingFlags.Instance);
            if (entriesField == null) return "could not bind ClipCollection.animationClipEntries";
            var clipGuidObj = adbType?.GetMethod("GetAssetGUID", new[] { typeof(UnityEngine.Object) })?.Invoke(null, new object[] { clipAsset });
            if (clipGuidObj == null) return "the clip asset has no Amplitude guid";
            Type entryType = entriesField.FieldType.GetElementType();
            var entries = Array.CreateInstance(entryType, 1);
            object entry = Activator.CreateInstance(entryType);
            var clipField = entryType.GetField("UnityAnimationClip", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance);
            if (clipField == null) return "could not bind the clip entry's UnityAnimationClip";
            clipField.SetValue(entry, clipGuidObj);
            entries.SetValue(entry, 0);
            entriesField.SetValue(cc, entries);
            if (!InvokeReq(clipType, "Reimport", Type.EmptyTypes, cc, null, out var e2)) return e2;
            EditorUtility.SetDirty(cc);
            collOut = cc;
            return null;
        }

        string RoleCollection(string role, string dir, string suffix, out UnityEngine.Object coll)
        {
            if (!glbRoute) return BakeClipCollection(dir, suffix, out coll);
            coll = null;
            if (!glbClipByRole.TryGetValue(role, out var c)) return "the GLB route has no clip for the role '" + role + "' (the slim named none: check the clip name)";
            return BakeClipCollectionFromClip(c, suffix, out coll);
        }

        // One clip collection for the primary clip, and one per role.
        BakeResult? BakeClips()
        {
            string cerr = RoleCollection("primary", animDir, "_Clips", out clipColl);
            if (cerr != null) return Fail(cerr);
            clipMoveColl = null; clipAfterColl = null; clipAttackColl = null; clipCombatColl = null; clipPreMoveColl = null; clipIdleColl = null; clipIdleAltColl = null; clipIdleAlt2Coll = null;
            if (cfg.animStateDriven)
            {
                cerr = RoleCollection("move", resDir + "/anim_move", "_ClipsMove", out clipMoveColl);
                if (cerr != null) return Fail("Movement clip collection: " + cerr);
                if (wantAfter)
                {
                    cerr = RoleCollection("after", resDir + "/anim_after", "_ClipsAfter", out clipAfterColl);
                    if (cerr != null) return Fail("After clip collection: " + cerr);
                }
                if (wantAttack)
                {
                    cerr = RoleCollection("attack", resDir + "/anim_attack", "_ClipsAttack", out clipAttackColl);
                    if (cerr != null) return Fail("Attack clip collection: " + cerr);
                }
                if (wantCombat)
                {
                    cerr = RoleCollection("combat", resDir + "/anim_combat", "_ClipsCombat", out clipCombatColl);
                    if (cerr != null) return Fail("Combat clip collection: " + cerr);
                }
                if (wantPreMove)
                {
                    cerr = RoleCollection("premove", resDir + "/anim_premove", "_ClipsPreMove", out clipPreMoveColl);
                    if (cerr != null) return Fail("Pre-movement clip collection: " + cerr);
                }
                if (wantIdle)
                {
                    cerr = RoleCollection("idle", resDir + "/anim_idle", "_ClipsIdle", out clipIdleColl);
                    if (cerr != null) return Fail("Idle-override clip collection: " + cerr);
                }
                if (wantIdleAlt)
                {
                    cerr = RoleCollection("idlealt", resDir + "/anim_idlealt", "_ClipsIdleAlt", out clipIdleAltColl);
                    if (cerr != null) return Fail("Idle-alt clip collection: " + cerr);
                }
                if (wantIdleAlt2)
                {
                    cerr = RoleCollection("idlealt2", resDir + "/anim_idlealt2", "_ClipsIdleAlt2", out clipIdleAlt2Coll);
                    if (cerr != null) return Fail("Idle-alt-2 clip collection: " + cerr);
                }
            }
            AssetDatabase.SaveAssets(); AssetDatabase.Refresh();
            TestPoll();

            Lap("5) clip collections (SetFromDirectory/Reimport)");
            return null;
        }

        // --- 6) preview aid: a STATIC textured prefab (the baked mesh + the atlas skin) you can select to inspect in
        //        Unity's preview window and to judge the (decimated) vertex count. NOT written to the registry, so the
        //        runtime ignores it entirely — it's purely a modeling aid.
        // Rotation is now baked INTO the rig by rig_anim.py (cfg.rotationEuler, passed to it in SlimRig), so
        // the preview must NOT apply it again — pass zero. What the preview shows is now what the game gets.
        BakeResult? MakePreview()
        {
            GeneratePreviewPrefab(name, resDir, rigRel, atlas, Vector3.zero, previewMeshes ?? glbMeshes);   // the GLB route's meshes are assets already (ImportGlbRig)
            return null;
        }

        // The GUIDs the registry entry names. The skeleton's, the clip's and the flag mask's are checked; the atlas's is not.
        BakeResult? CheckGuids()
        {
            skelGuid = AmplitudeGuid(skel); atlasGuid = AmplitudeGuid(atlas); clipGuid = AmplitudeGuid(clipColl);
            tintMaskGuid = tintMask != null ? AmplitudeGuid(tintMask) : "";
            // an empty GUID means the SDK skeleton/clip bake produced nothing — fail loudly rather than write a dead registry entry.
            if (string.IsNullOrEmpty(skelGuid) || skelGuid == "0,0,0,0") return Fail($"{name}: skeleton bake produced an empty GUID (SetPrefab/Reimport did nothing).");
            if (string.IsNullOrEmpty(clipGuid) || clipGuid == "0,0,0,0") return Fail($"{name}: ClipCollection GUID is empty — the model has no bakeable clip (check the Clip name / that it's actually animated).");
            if (tintMask != null && (string.IsNullOrEmpty(tintMaskGuid) || tintMaskGuid == "0,0,0,0"))
                return Fail($"{name}: the flag mask asset produced an empty GUID.");
            return null;
        }

        // The roles' GUIDs, each checked.
        BakeResult? CheckRoleGuids()
        {
            clipMoveGuid = ""; clipAfterGuid = ""; clipAttackGuid = ""; clipCombatGuid = ""; clipPreMoveGuid = ""; clipIdleGuid = ""; clipIdleAltGuid = ""; clipIdleAlt2Guid = "";
            if (cfg.animStateDriven)
            {
                clipMoveGuid = AmplitudeGuid(clipMoveColl);
                if (string.IsNullOrEmpty(clipMoveGuid) || clipMoveGuid == "0,0,0,0") return Fail($"{name}: MOVEMENT ClipCollection GUID is empty — check the Movement clip name.");
                if (wantAfter)
                {
                    clipAfterGuid = AmplitudeGuid(clipAfterColl);
                    if (string.IsNullOrEmpty(clipAfterGuid) || clipAfterGuid == "0,0,0,0") return Fail($"{name}: AFTER ClipCollection GUID is empty — check the After clip name.");
                }
                if (wantAttack)
                {
                    clipAttackGuid = AmplitudeGuid(clipAttackColl);
                    if (string.IsNullOrEmpty(clipAttackGuid) || clipAttackGuid == "0,0,0,0") return Fail($"{name}: ATTACK ClipCollection GUID is empty — check the Attack clip name.");
                }
                if (wantCombat)
                {
                    clipCombatGuid = AmplitudeGuid(clipCombatColl);
                    if (string.IsNullOrEmpty(clipCombatGuid) || clipCombatGuid == "0,0,0,0") return Fail($"{name}: COMBAT ClipCollection GUID is empty — check the Combat-idle clip name.");
                }
                if (wantPreMove)
                {
                    clipPreMoveGuid = AmplitudeGuid(clipPreMoveColl);
                    if (string.IsNullOrEmpty(clipPreMoveGuid) || clipPreMoveGuid == "0,0,0,0") return Fail($"{name}: PRE-MOVEMENT ClipCollection GUID is empty — check the Pre-movement clip name.");
                }
                if (wantIdle)
                {
                    clipIdleGuid = AmplitudeGuid(clipIdleColl);
                    if (string.IsNullOrEmpty(clipIdleGuid) || clipIdleGuid == "0,0,0,0") return Fail($"{name}: IDLE-OVERRIDE ClipCollection GUID is empty — check the Idle clip name.");
                }
                if (wantIdleAlt)
                {
                    clipIdleAltGuid = AmplitudeGuid(clipIdleAltColl);
                    if (string.IsNullOrEmpty(clipIdleAltGuid) || clipIdleAltGuid == "0,0,0,0") return Fail($"{name}: IDLE-ALT ClipCollection GUID is empty — check the Idle-alt clip name.");
                }
                if (wantIdleAlt2)
                {
                    clipIdleAlt2Guid = AmplitudeGuid(clipIdleAlt2Coll);
                    if (string.IsNullOrEmpty(clipIdleAlt2Guid) || clipIdleAlt2Guid == "0,0,0,0") return Fail($"{name}: IDLE-ALT-2 ClipCollection GUID is empty — check the Idle-alt 2 clip name.");
                }
            }
            return null;
        }

        // The result.
        BakeResult Finish()
        {
            Lap("6) preview + prop-fit prefabs");
            Debug.Log($"[Factory] {name} ANIMATED DONE. skeleton={skelGuid} clip={clipGuid} atlas={atlasGuid}" +
                      (cfg.animStateDriven ? $" [state-driven: move={clipMoveGuid}{(wantAfter ? " after=" + clipAfterGuid : "")}{(wantAttack ? " attack=" + clipAttackGuid : "")}{(wantCombat ? " combat=" + clipCombatGuid : "")}{(wantPreMove ? " premove=" + clipPreMoveGuid : "")}{(wantIdle ? " idle=" + clipIdleGuid : "")}{(wantIdleAlt ? " idlealt=" + clipIdleAltGuid : "")}{(wantIdleAlt2 ? " idlealt2=" + clipIdleAlt2Guid : "")}]" : ""));
            return new BakeResult { ok = true, skeletonGuid = skelGuid, atlasGuid = atlasGuid, clipGuid = clipGuid, bbox = Vector3.zero, packedPieces = packedQuads?.Count ?? 0,
                                    tintMaskGuid = tintMaskGuid,
                                    rigRoute = glbRoute ? "csharp" : rigFallbackWhy != null ? "csharp-fallback" : "blender", rigRouteNote = rigFallbackWhy ?? "",
                                    clipMoveGuid = clipMoveGuid, clipAfterGuid = clipAfterGuid, clipAttackGuid = clipAttackGuid, clipCombatGuid = clipCombatGuid, clipPreMoveGuid = clipPreMoveGuid, clipIdleGuid = clipIdleGuid, clipIdleAltGuid = clipIdleAltGuid, clipIdleAlt2Guid = clipIdleAlt2Guid };
        }
    }
}
