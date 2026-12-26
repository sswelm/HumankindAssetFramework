// UniversalBaker.cs (ENC editor) — the ENC Model Factory's bake core. Takes any model file (.glb via the bundled
// converter, or .obj/.fbx natively) + ALL the knobs we discovered while getting models to work (rotation, position,
// size, normals mode, smoothing angle, conversion grid) and bakes an Amplitude Skeleton (+ atlas) for the runtime
// UniversalInject patch. Generalizes StealthCruiserModel; every "thing we did to make it work" is a parameter here.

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

public enum NormalsMode { KeepModel = 0, Recalculate = 1, Faceted = 2 }

public struct BakeConfig
{
    public string resourceName;     // unique id — names all baked assets
    public string modelFile;        // .glb/.obj/.fbx; empty = reuse the OBJ already in the resource dir
    public string pawnDescription;  // target unit substring (registry only)
    public Vector3 rotationEuler;   // rotation offset on top of the auto longest-axis -> forward align
    public Vector3 positionOffset;  // x sway, y fore/aft, z waterline (− sinks)
    public float   size;            // world length of the model's longest axis
    public NormalsMode normals;     // KeepModel | Recalculate(smoothing) | Faceted
    public float   smoothingAngle;  // hard-edge threshold for Recalculate
    public int     convertGrid;     // GLB->OBJ: 0 = faithful (preserve UV seams), >0 = vertex-cluster decimate
    public bool    reuseExtracted;  // true = reuse the existing OBJ/albedo (skip re-import) — lets the modder hand-edit the extracted texture and keep it
    public bool    doubleSided;     // true = add a reversed back face to every triangle (single-sided/CAD repair) so backface-culled parts render in-game
    public bool    windingFix;      // true = rewind primary faces outward from the origin, keeping authored twins opposite
    public bool    multiMesh;       // true = a bake over the per-fragment quad ceiling splits into _ModelMesh_B.. chunks, on EITHER path (static since 2026-09-13, animated since 2026-09-20; opt-in, off = classic warn-and-clip). Costs vertices in the shared pawn vertex buffer: each chunk duplicates its seam, by as much as the cut decides (the frigate: +26% static, +1% animated).
    public bool    heightUV;        // true = override UVs with U=length, V=height so a vertical-gradient albedo maps by height (black skirt low, grey hull high)
    public float   albedoBrightness; // multiply the baked atlas RGB (1 = unchanged). >1 lifts a dark skin — the injection path ships FLAT albedo (donor PBR neutralized), so shiny/dark models read muddy in-game; this compensates at bake time
    public float   albedoSaturation; // scale colour vividness around per-pixel luminance (1 = unchanged, 0 = greyscale, >1 = punchier). Fixes desaturated albedos (game lighting can't add colour back)
    public bool    bakeSurfaceDetail; // the Factory's "Bake surface detail": each material's glTF occlusion, normal and metal maps baked into its albedo before packing
    public float   occlusionStrength, reliefStrength, sheenStrength; // 0..1 each (BakerRules.Occlude / ReliefFactor / Sheen); 0 = that part off
    public bool    opaqueAlbedo;     // the Factory's "Solid atlas (ignore texture alpha)": the atlas is opaque whatever alpha the source albedos carry (BakerRules.KeepsAlpha)
    public bool    opaquePreview;    // this bake is NOT drawn by the game's unit shader (a district, a prop, a projectile): the materials saved for the editor's previews stay opaque. Off = a unit: they cut at PreviewRules.GameAlphaCut (CutAsTheGame)
    public bool    keepBlack;        // MULTI-MATERIAL only: skip the near-black->grey remap so an intentionally black material (glossy canopy, dark cockpit) stays black. Default false = neutralize (hides UV dead-zones / packing gaps)
    public bool    empireFlags;      // the Factory's "Tint Flag in owner's colour". When enabled, the Vehicle Lab's Flag part is made pale in the atlas and named in <name>_TintMask.asset; the game then multiplies it by the owner's first colour. Animated: the faces on the rig's Flag bone (EmpireFlagBake.Apply). Static: the part is marked in the .glb before extraction and its atlas cells are the flag (EmpireFlagGlb, EmpireFlagBake.ApplyCells). The parts on the Banner bone are tinted with this false too (2026-12-15)
    public bool    nationFlags;      // the Factory's "Nation flag on the Flag part" (static bakes). The Vehicle Lab's Flag part is cut out of the body as a draw piece of its own (<name>_ModelMesh_Flag) and shipped a second time mapped for a flag picture (<name>_NationFlagMesh); the plugin draws that copy with the picture of the nation that owns the unit (the Nation Flags window, <pack>/flags). Off = the bake is what it was.
    public bool    texturePages;     // the Factory's "Full-size pictures" (STATIC bakes): a large picture gets a texture of its own, at its own size up to the Atlas size, instead of a cell in the atlas; the faces that use it become draw pieces of their own (TexturePageRules.cs). Off = one atlas, as ever
    public bool    packMesh;         // the Factory's "Pack mesh for the game": exact-copy vertices merged and triangles ordered for the SDK's quad pairing on every body piece the bake builds (QuadPairing.cs; PackForGame below). Off = the pieces as they are
    public bool    nationFlagMirror; // the Factory's "Mirror the nation flag": the picture turned left to right after the bake has put its left edge at the side it takes for the flagstaff's
    public MaterialMode materialMode; // Animated bakes only. Auto and Multi pack an atlas when multiple albedos are available. Single uses one texture.
    public int     atlasMaxDim;      // maximum albedo atlas width or height in pixels (0 = default 512)
    public int     targetTris;      // >0 = quadric-decimate the source to ~this many triangles (Blender) before baking, to fit the engine's shared vertex/index buffer
    public string  stripParts;      // bake-time (Blender): comma-separated object-name substrings to DELETE from the source before baking (e.g. a helicopter's own rotor so the donor's spinning rotor shows through). Empty = keep everything.
    public bool    animated;        // true = ANIMATED path: bake from the model's OWN armature + clip (Skeleton + ClipCollection), not the procedural vehicle rig
    public string  animClip;        // ANIMATED only: name of the clip to bake when the model has several (e.g. "hover"); empty = the assigned/first action
    public string  animateBones;    // ANIMATED only: comma-separated bone-name prefixes to keep animation on (e.g. "prop,rotor"); empty = keep the whole clip
    public string  staticParts;     // ANIMATED only (conversion path): mesh/material-name substrings kept WEIGHTLESS (static, root-bone) instead of bone-bound — rigid decor whose animated skeleton frame disagrees with the static layout (the canoe sail). rig_anim argv[13].
    public bool    localNodeAnim;   // ANIMATED only (conversion path): transplant object-level node animation into local-delta bones (one bone per animated node at its static placement, own-wiggle keys only) — node-animated models that scatter under full-hierarchy replay (the canoe). rig_anim argv[14].
    public bool    animUnitFix;     // ANIMATED only: if the model bakes ~100x too big & floats (a metre->cm FBX unit scale), tick this — the baker measures the FBX at its true scale (useFileScale off) then bakes with the unit scale on, so Size = in-game units. Per-model because different rig exports embed different unit scales (some need it, some break with it).
    public bool    convertRig;      // ANIMATED only: route the Blender step through the RAW-RIG CONVERSION (rest-normalize + rebake, root collapse, topological rename, rotation/scale fold, clean-unit export). THE pipeline switch — rotationEuler is just a rotation again (applied only on this path; the legacy path stays byte-identical).
    public bool    autoGroundWheels;// ANIMATED only: auto-sit a rigged VEHICLE on the terrain — drop the model's lowest point (tyre contact) to the skeleton origin (keel→z=0), so no manual Position-offset dial. Self-correcting; opt-in (a flyer/hover model would be pinned down).
    public bool    keepTranslations;// ANIMATED only (conversion path): keep genuinely translation-animated bone location curves (caterpillar shuttle bones etc.) — otherwise the historical rotation-only strip applies.
    public string  socketBones;     // DONOR SOCKETS: "DonorName=OurBoneSubstr[@x,y,z];..." — bake exact-named zero-weight socket bones so the donor's fire/VFX lookups resolve natively (rig_anim argv[11]; switches the rename prefix to A###_).
    public bool    deployConvert;   // ANIMATED only: run Tools/deploy_convert.py on modelFile first (rigid-parts source -> bone-per-part rig) and bake the converted GLB. All knobs below mirror ModelDef.deploy* (see ModelRegistry.cs for semantics).
    public int     deployStart, deployEnd;
    public string  deployStrip, deployReadyFrame, deployLegScale, deployBarrelScale, deployRecoil, deployRecoilStep, deployRecoilMag, deployArcR, deployRecoilReturn, deploySlamDeg, deploySlamSettle;
    public string  deployWheelBones, deployWheelAxis, deployWheelFrames, deployWheelDegrees;   // wheel roll keyed into the 'folded' role (deploy_convert argv[17..20])
    public string  deployStripExtra;   // deployConvert: parts to remove ON TOP of the default kill-list (deploy_convert argv[16]) — the picked control wheels etc. Empty = defaults only.
    public string  rigRoute;        // ANIMATED only (BAKE-TIME): "" (the editor's default), "blender" or "csharp" - UniversalBaker.UseGlbRigRoute
    public bool    animStateDriven; // ANIMATED only (Phase 2): bake one ClipCollection PER ROLE (idle = animClip, move = animClipMove, optional after = animClipAfter), all sharing the ONE baked skeleton — the runtime picks per state.
    public string  animClipMove;    // STATE-DRIVEN only: the MOVEMENT clip name (required when animStateDriven)
    public string  animClipAfter;   // STATE-DRIVEN only: the optional AFTER-MOVEMENT one-shot clip name ("" = none)
    public string  animClipAttack;  // STATE-DRIVEN only: the optional ATTACK one-shot clip name ("" = none) — played once when the unit ranged-attacks
    public string  animClipCombat;  // STATE-DRIVEN only: the optional COMBAT-IDLE stance clip name ("" = none) — replaces Idle while the army is in a battle
    public string  animClipPreMove; // STATE-DRIVEN only: the optional PRE-MOVEMENT one-shot clip name ("" = none) — played once when the unit starts moving
    public string  animClipIdle;    // STATE-DRIVEN only: the optional IDLE-OVERRIDE clip ("" = idle plays animClip). For stance idles — the primary stays the FULL reference clip; see ModelRegistry.animClipIdle.
    public string  animClipIdleAlt; // STATE-DRIVEN only: optional IDLE-ALT flavor one-shot (the tiger's howl) — played occasionally while plain-idle on the idleAltInterval cadence ("" = none).
    public string  animClipIdleAlt2;// STATE-DRIVEN only: optional SECOND idle-alt flavor clip (eat/groom); each firing picks randomly between the two ("" = none).
    public bool    keepTexture;     // ANIMATED only: when the Blender step re-runs, DON'T regenerate the extracted albedo (protects hand-edited textures). This is the 'Reuse extracted files' checkbox's ONLY effect on the animated path — geometry caching is automatic (the windows re-slim exactly when a Blender-step setting changed).
}

public struct BakeResult
{
    public bool ok; public string error; public string skeletonGuid, atlasGuid, clipGuid; public Vector3 bbox;
    public string[] pageAtlasGuids;         // "Full-size pictures": the textures of slots 1.. ({name}_Atlas_P{slot}.asset), in slot order; null/empty = the model has one atlas
    public int packedPieces;                // "Pack mesh for the game": the pieces whose quad indices were checked against the SDK (0: the box was off, or nothing was packed)
    public string tintMaskGuid;             // the flag mask (<name>_TintMask.asset), or null/empty: no flag or banner is tinted
    public string rigRoute, rigRouteNote;   // ANIMATED only (step (h)): "blender", "csharp", or "csharp-fallback" with the port's reason in the note
    public bool commitFailed;   // the bake itself succeeded, but the caller's commit (the registry write) did not — the outputs were rolled back...
    public bool commitUnsettled;   // ...unless the save could not be settled (the source MAY hold it): then the new outputs are kept and this says so
    public bool rollbackFailed;
    public string rollbackBackup;  // recovery copy after an unsettled commit or failed restore
    public string clipMoveGuid, clipAfterGuid, clipAttackGuid, clipCombatGuid, clipPreMoveGuid, clipIdleGuid, clipIdleAltGuid, clipIdleAlt2Guid;   // STATE-DRIVEN only: the per-role ClipCollection GUIDs ("" when not baked)
}

public static class UniversalBaker
{
    public static BakeResult Build(BakeConfig cfg) => Build(cfg, null);

    // THE REGISTRY WRITE IS PART OF THE BAKE (review 2026-09-27; the district path got the same fix in PR #77). The
    // backup used to be discarded the moment the bake succeeded — BEFORE the caller's Upsert. A save that then failed
    // (a transient lock on pack.json: File.Replace's "unable to remove the replaced file", seen 2026-09-27) kept the
    // NEW assets while the registry kept the OLD entry, whose GUIDs name the assets the bake had just replaced: the
    // unit was dead in-game after the next build. `commit` runs INSIDE the rollback — a Refused save restores
    // the previous outputs and reports commitFailed; a throw or Unknown outcome (a replace that could not be
    // settled, so the source MAY hold this save) keeps the new outputs, because rolling them back could strand an entry
    // that names them, retains the old recovery copy and reports commitUnsettled. Null = no commit (props, projectiles,
    // districts, the bake tests).
    public static BakeResult Build(BakeConfig cfg, Func<BakeResult, RegistryRules.SaveOutcome> commit)
    {
        LastPrepSourceTris = -1;   // per-BUILD, not per-prep: a no-reduce bake must not inherit the previous bake's source count
        if (!string.IsNullOrEmpty(cfg.modelFile))
        {
            string problem = EmpireFlagGlb.ModelFileProblem(cfg.modelFile);
            if (problem != null) return Fail(problem);
        }
        (string path, bool marked) extraction = default;
        var result = Transact(cfg, commit, config => BuildInner(config, out extraction));
        if (result.ok)
        {
            try { EmpireFlagGlb.RecordExtraction(extraction.path, extraction.marked); }
            catch (Exception e) when (e is IOException || e is UnauthorizedAccessException)
            {
                Debug.LogWarning($"[Factory] {cfg.resourceName}: could not remember this bake's extraction: {e.Message}");
            }
        }
        return result;
    }

    // E5: snapshot the existing baked outputs BEFORE the (delete-first) bake, and restore them if it — or the commit
    // after it — fails, so a partway-failed re-bake can't leave the registry pointing at now-deleted assets.
    static BakeResult Transact(BakeConfig cfg, Func<BakeResult, RegistryRules.SaveOutcome> commit, Func<BakeConfig, BakeResult> inner)
    {
        if (!BackupRules.IsPlainName(cfg.resourceName))
            return new BakeResult { error = "resourceName must be a plain name; refusing to snapshot or restore paths by it" };
        var backup = BackupOutputs(cfg.resourceName);
        if (backup.error != null)
            return new BakeResult { error = "the bake was not started: its rollback snapshot failed; the previous outputs are untouched. " + backup.error };
        BakeResult r;
        try { r = inner(cfg); }
        catch (OperationCanceledException) { RestoreOutputs(backup); throw; }   // a bake-test cancel: roll back exactly like a failure, but the RUNNER must see the cancel, not a failed bake (review of 8cff051)
        catch (Exception e) { Debug.LogError("[Factory] " + e); r = new BakeResult { ok = false, error = e.Message }; }
        if (r.ok && commit != null)
        {
            RegistryRules.SaveOutcome outcome;
            try { outcome = commit(r); }
            catch (OperationCanceledException)
            {
                Debug.LogWarning("[Factory] commit cancelled with an unknown write outcome: keeping the new outputs and recovery backup at '" + backup.dir + "'. Inspect the registry before restoring.");
                throw;
            }
            catch (Exception e) { Debug.LogError("[Factory] " + cfg.resourceName + ": the registry write threw (it may already have written): " + e); outcome = RegistryRules.SaveOutcome.Unknown; }
            var verdict = BakerRules.AfterCommit(outcome);
            if (verdict != BakerRules.CommitVerdict.Committed)
            {
                r.ok = false; r.commitFailed = true; r.commitUnsettled = verdict == BakerRules.CommitVerdict.Unsettled;
                r.error = BakerRules.CommitError(verdict);
            }
            if (r.commitUnsettled)
            {
                r.rollbackBackup = backup.files.Count > 0 ? backup.dir : null;
                if (r.rollbackBackup != null) r.error += ". The previous assets are preserved at '" + backup.dir + "' for recovery after inspecting the registry";
                return r;
            }
        }
        if (r.ok) DiscardBackup(backup);
        else if (!RestoreOutputs(backup))
        {
            r.rollbackFailed = true; r.rollbackBackup = backup.dir;
            r.error = "the bake/save failed, and restoring the previous outputs also FAILED. The output folder may contain a partial bake. " +
                "Recover the assets and .meta files from '" + backup.dir + "' before baking again (see Console)";
        }
        return r;
    }

    // ANIMATED bake — a parallel pipeline that keeps the model's OWN armature + clip instead of the procedural
    // single-bone vehicle rig. Blender slims the rigged model (join+decimate, keep armature, clamp frame range, optional
    // bone strip, export albedo), Unity imports the FBX, then we bake an Amplitude Skeleton (from the FBX) and a
    // ClipCollection (from the folder) via the same reflected editor methods the SDK inspector uses. Returns skel + clip
    // + atlas guids for the registry ("clip" makes the runtime drive the pawn's pose onto our animation).
    public static BakeResult BuildAnimated(BakeConfig cfg) => BuildAnimated(cfg, null);
    public static BakeResult BuildAnimated(BakeConfig cfg, Func<BakeResult, RegistryRules.SaveOutcome> commit) => Transact(cfg, commit, BuildAnimatedInner);   // E5 + the commit, as in Build

    // ---- E5: re-bake rollback protection --------------------------------------------------------------------------
    // Both bake paths DELETE the model's baked outputs before the fallible steps (Blender, glbconv, the Amplitude
    // skeleton/clip bake). Without this, a re-bake that throws or produces an empty GUID partway leaves those assets
    // gone while the registry still references them — "re-bake failed, old model destroyed". So we copy the existing
    // outputs (each .asset AND its .meta, so the GUIDs survive) to a temp dir OUTSIDE the project before the bake, and
    // restore them on failure. The delete-first stale-cache fix is untouched — this only wraps it.
    // OUTSIDE Assets/ is essential: a copy under Assets/ would import as a DUPLICATE-GUID asset and corrupt the original.
    // UNIT paths only. The DISTRICT path's outputs (_DistrictMesh, _FxMesh, _Element, CityMapSelector_<name>) are
    // deliberately NOT here, and their absence is not an oversight (2026-09-21 review): this array also drives
    // SweepAllOutputs, which DELETES, and which both unit bake paths and the Factory's Remove call. A unit and a
    // district may legitimately share a resourceName — SweepAllOutputs warns about exactly that layering a few lines
    // down — so folding them in would make baking or removing a UNIT destroy a same-named DISTRICT's assets. The
    // district path has its own list and its own rollback: BakerRules.DistrictOutputBasenames + BackupDistrictOutputs.
    // The FULL union of both paths' shipped outputs. Used by the E5 backup/rollback AND the cross-path sweep below —
    // "_ClipsPoseData.bytes" (the clip's baked pose stream, written by ClipCollection.Reimport next to _Clips) was
    // missing from this list, so a failed animated re-bake could restore an OLD _Clips next to NEW pose bytes.
    static readonly string[] FixedOutputSuffixes = { "_ModelMesh.asset", "_Atlas.asset", "_Mat.mat", "_Model.prefab", "_Skeleton.asset", "_Clips.asset", "_ClipsPoseData.bytes",
                                                // Multi-mesh split overflow chunks (2026-09-13, the Bremen): a bake over the 16,320-quad
                                                // per-fragment ceiling ships extra _ModelMesh_B.. meshes in the same collection.
                                                "_ModelMesh_B.asset", "_ModelMesh_C.asset", "_ModelMesh_D.asset", "_ModelMesh_E.asset",
                                                "_ModelMesh_F.asset", "_ModelMesh_G.asset", "_ModelMesh_H.asset",
                                                // The animated split's prefab (2026-09-20, PR #71 review P2). The baked Skeleton REFERENCES
                                                // it, so losing it orphans a restored skeleton: a failed re-bake would put back the old
                                                // _Skeleton.asset pointing at a prefab the bake had already deleted, and re-creating that
                                                // prefab gives it a NEW guid the restored skeleton cannot resolve. It is listed here (and
                                                // therefore lives in Resources, not FactorySource) so backup/restore carries it WITH its
                                                // .meta — the same reason the static path's _Model.prefab is on this list.
                                                "_Split.prefab",
                                                // Nation flags (2026-12-16): the Flag part as a draw piece of its own and its copy mapped for
                                                // a flag picture (NationFlagBake). Listed so a bake with the box cleared again sweeps them and
                                                // a failed re-bake puts them back beside the skeleton that names them.
                                                "_ModelMesh_Flag.asset", "_NationFlagMesh.asset",
                                                "_ClipsMove.asset", "_ClipsMovePoseData.bytes", "_ClipsAfter.asset", "_ClipsAfterPoseData.bytes",
                                                "_ClipsAttack.asset", "_ClipsAttackPoseData.bytes",
                                                "_ClipsCombat.asset", "_ClipsCombatPoseData.bytes",
                                                "_ClipsPreMove.asset", "_ClipsPreMovePoseData.bytes",
                                                "_ClipsIdleAlt.asset", "_ClipsIdleAltPoseData.bytes",
                                                "_ClipsIdleAlt2.asset", "_ClipsIdleAlt2PoseData.bytes",
                                                "_ClipsIdle.asset", "_ClipsIdlePoseData.bytes",     // state-driven role collections
                                                // Surface atlases (static multi-material path) — MISSED until 2026-09-02: a failed
                                                // re-bake's E5 rollback restored the OLD _Atlas but kept the NEW _NormalAtlas with
                                                // different packing rects (shipped normal map silently indexing wrong rects), and
                                                // Remove/sweep orphaned all three in force-shipped Resources.
                                                "_NormalAtlas.asset", "_RoughAtlas.asset", "_NormalAtlasPrev.asset",
                                                // Rebuild the flag mask on either bake path. It can cover Banner parts
                                                // even when Flag tint is off.
                                                "_TintMask.asset" };
    // The whole list: the names above and, generated, the outputs of "Full-size pictures" for every slot a bake can make.
    // (Declared after FixedOutputSuffixes: static fields are filled in the order they are written.)
    internal static readonly string[] OutputSuffixes = FixedOutputSuffixes.Concat(TexturePageOutputs()).ToArray();
    // "Full-size pictures" (TexturePageRules.cs): a slot's texture, editor material and draw pieces. Listed for every slot
    // a bake can make, so a bake with the box cleared again sweeps them and a failed re-bake puts them back.
    static IEnumerable<string> TexturePageOutputs()
    {
        for (int slot = 1; slot <= TexturePageRules.MaxPages; slot++)
        {
            string tag = TexturePageRules.MeshTag(slot);
            yield return "_Atlas" + tag + ".asset";
            yield return "_Mat" + tag + ".mat";
            yield return "_ModelMesh" + tag + ".asset";
            for (char c = 'B'; c < 'A' + MaxMeshChunks; c++) yield return "_ModelMesh" + tag + "_" + c + ".asset";
        }
    }

    // CROSS-PATH SWEEP: each bake path deletes-then-recreates only its OWN assets, so re-baking a model on the OTHER
    // path (animated <-> static) used to orphan the previous path's outputs in shipped Resources — Unity force-ships
    // everything there (multi-MB bundle bloat), and a stale ClipCollection kept referencing a dead skeleton GUID.
    // Sweeping the full union up front makes a path flip clean; the E5 backup (taken before this) still restores
    // everything on a failed bake.
    // internal: the Factory's Remove flow offers this as the ONLY sanctioned baked-asset cleanup — an exact
    // whitelist of bake outputs, NEVER a name wildcard. Unit-side files share the model's prefix (the AntiTank
    // Halftrack's card portrait '<name>512.png' died to a manual 'rm <name>*' on 2026-07-27 — magenta unit card).
    internal static void SweepAllOutputs(string name)
    {
        // PLAIN NAMES ONLY (review of PR #102, sixth round): these paths are built from the name as it is, and a name with
        // path components would reach outside Assets/Resources. A registry entry can carry any name; the file system can't.
        if (!BackupRules.IsPlainName(name)) throw new ArgumentException($"'{name}' is not a plain resource name (path characters) - refusing to delete files by it");
        // A district entry with the same resourceName LAYERS on these outputs by design (its bake reads the model's
        // _Atlas and overwrites _Atlas/_NormalAtlas/_RoughAtlas with processed versions), so sweeping them is
        // sometimes exactly right (a re-bake rebuilds them raw) — but never silently.
        try
        {
            var districts = DistrictRegistry.Load();
            if (DistrictRegistry.LastLoadFailed)   // an empty list for want of a read is not "no district uses this model"
                Debug.LogWarning($"[Factory] {name}: could not check whether a DISTRICT layers on this model's outputs — the district registry {DistrictRegistry.LastLoadProblem}.");
            else if (districts.Any(d => string.Equals(d.resourceName, name, StringComparison.OrdinalIgnoreCase)))
                Debug.LogWarning($"[Factory] {name}: a DISTRICT entry layers on this model's baked outputs (shared _Atlas / _NormalAtlas / _RoughAtlas) — re-bake the district after this, or it keeps pointing at raw or missing atlases.");
        }
        catch (OperationCanceledException) { throw; }   // a bake-test cancel passes through every wrapper (review of 610711c)
        catch (Exception e) { Debug.LogWarning($"[Factory] {name}: district-layering check skipped ({e.Message})."); }
        foreach (var s in OutputSuffixes)
            AssetDatabase.DeleteAsset("Assets/Resources/" + name + s);
    }

    // Copy the EXACT same whitelist SweepAllOutputs deletes (incl. .meta so GUIDs survive a round trip) into destDir.
    // The Factory's Remove uses it to make removal UNDOABLE (recycle-bin semantics — 2026-08-17 recovery-drill finding:
    // recovery must not depend on a manual backup happening to exist). Returns the number of files copied.
    internal static int CopyAllOutputs(string name, string destDir)
    {
        if (!BackupRules.IsPlainName(name)) throw new ArgumentException($"'{name}' is not a plain resource name (path characters) - refusing to copy files by it");   // see SweepAllOutputs
        int n = 0;
        string res = ResourcesFull();
        foreach (var s in OutputSuffixes)
            foreach (var ext in new[] { "", ".meta" })
            {
                string src = Path.Combine(res, name + s + ext);
                if (!File.Exists(src)) continue;
                Directory.CreateDirectory(destDir);
                File.Copy(src, Path.Combine(destDir, name + s + ext), true);
                n++;
            }
        return n;
    }

    // `all` = every basename this backup is responsible for; `files` = the subset that actually existed and was
    // copied. Restore needs BOTH: it wipes the partial NEW outputs (all) before copying the old ones back (files).
    // Carrying `all` on the backup is what lets one implementation serve the unit paths and the district path,
    // whose outputs are not expressible as one suffix list (see BakerRules.DistrictOutputBasenames).
    internal class OutputBackup
    {
        public string name = ""; public string dir = "";
        public string error;
        public readonly List<string> all = new List<string>();
        public readonly List<string> files = new List<string>();
    }

    static string ResourcesFull() => Path.Combine(Directory.GetParent(Application.dataPath).FullName, "Assets", "Resources");

    // Copy whatever outputs currently exist for `name` (+ their .meta) to a fresh temp dir. Never throws.
    // The directory is UNIQUE PER ATTEMPT (external review of PR #22, 2026-09-07): the old deterministic
    // path was deleted at the start of every backup — so after a FAILED restore (whose backup is deliberately
    // kept as the sole surviving copy of the previous bake), simply retrying the bake destroyed that kept
    // backup and replaced it with the broken, partially-restored current state. A kept backup is now never
    // touched by later attempts; DiscardBackup removes only its own attempt's directory.
    static OutputBackup BackupOutputs(string name) =>
        BackupBasenames(name, (name ?? "").Length == 0 ? new List<string>() : OutputSuffixes.Select(s => name + s).ToList());

    // The DISTRICT path's rollback (2026-09-21 review; scope corrected by the PR #77 review). Same machinery, over
    // the UNION of everything one district bake disturbs: the unit outputs its base bake re-mints — including the
    // atlases the district ENTRY references by guid — plus its own four. Backing up only the latter restored the
    // previous building while leaving the registry's atlas guids pointing at assets that no longer existed. See
    // BakerRules.DistrictBakeBasenames, and DistrictOutputBasenames for why the district names are still NOT in
    // OutputSuffixes (that array also drives the unit paths' DELETE sweep).
    internal static OutputBackup BackupDistrictBake(string name) =>
        BackupBasenames(name, BakerRules.DistrictBakeBasenames(name, OutputSuffixes));

    static OutputBackup BackupBasenames(string name, List<string> basenames)
    {
        var b = new OutputBackup { name = name ?? "" };
        if (!BackupRules.IsPlainName(name)) { b.error = "not a plain resource name"; return b; }
        if (string.IsNullOrEmpty(name) || basenames == null || basenames.Count == 0) return b;
        b.all.AddRange(basenames);
        b.dir = Path.Combine(Path.GetTempPath(), "haf_rebake_backup",
                             name + "_" + DateTime.UtcNow.ToString("yyyyMMdd_HHmmssfff"));
        try
        {
            string res = ResourcesFull();
            foreach (var bn in b.all)
                foreach (var ext in new[] { "", ".meta" })
                {
                    string src = Path.Combine(res, bn + ext);
                    if (!File.Exists(src)) continue;
                    Directory.CreateDirectory(b.dir);
                    File.Copy(src, Path.Combine(b.dir, bn + ext), true);
                    b.files.Add(bn + ext);
                }
        }
        catch (OperationCanceledException) { throw; }   // a bake-test cancel passes through every wrapper (review of 610711c)
        catch (Exception e) { b.error = e.Message; Debug.LogWarning("[Factory] re-bake backup failed: " + e.Message); }
        return b;
    }

    internal static void DiscardBackup(OutputBackup b)
    {
        try { if (b != null && !string.IsNullOrEmpty(b.dir) && Directory.Exists(b.dir)) Directory.Delete(b.dir, true); } catch { }
    }

    // Restore the backed-up outputs (called only on a FAILED bake): wipe any partial new outputs, copy the backups back
    // verbatim (asset + meta -> original GUIDs), and reimport. A first bake restores the originally empty output set.
    // The backup is discarded ONLY after a successful restore — a failed restore is the one moment the backup is
    // the sole surviving copy (the old outputs are already deleted here), so it is KEPT and its path logged.
    internal static bool RestoreOutputs(OutputBackup b)
    {
        if (b == null) return true;
        if (b.error != null) return false;   // never wipe outputs when the snapshot is incomplete
        try
        {
            string res = ResourcesFull();
            // `b.all`, not OutputSuffixes: the wipe must cover exactly the outputs THIS backup owns, so the district
            // path clears its own four partial assets and does not reach into the unit path's (or vice versa).
            foreach (var bn in b.all)
                foreach (var ext in new[] { "", ".meta" })
                { string p = Path.Combine(res, bn + ext); if (File.Exists(p)) File.Delete(p); }
            foreach (var f in b.files) File.Copy(Path.Combine(b.dir, f), Path.Combine(res, f), true);
            AssetDatabase.Refresh();
            int n = b.files.Count(f => !f.EndsWith(".meta"));
            Debug.LogWarning($"[Factory] {b.name}: re-bake FAILED — restored the previous {n} baked asset(s) from backup. Your working model is intact (the registry was not changed).");
        }
        catch (OperationCanceledException) { throw; }   // a bake-test cancel passes through every wrapper (review of 610711c)
        catch (Exception e)
        {
            Debug.LogError($"[Factory] re-bake RESTORE failed mid-copy — the backup is KEPT at '{b.dir}'. Close whatever locks the files, then copy its contents into 'Assets/Resources' (assets + .meta, overwriting) and let Unity refresh; or recover from git: " + e);
            return false;   // keep the backup: it is now the only copy of the previous bake
        }
        DiscardBackup(b);
        return true;
    }

    // DEPLOY CONVERSION AS PART OF THE RECIPE (2026-07-19, user-designed): run Tools/deploy_convert.py on the RAW
    // source and return the converted GLB path — every knob lives on the entry, so the whole pipeline (raw Sketchfab
    // file -> bone-per-part rig -> bake) reproduces from the registry alone; no hand-run Blender commands whose
    // arguments only live in someone's shell history (the M114's leg re-key was exactly such a lost step).
    // Cached on an args+source+tool fingerprint (sidecar .args.txt) — reconverts exactly when an input changed.
    // Returns cfg.modelFile untouched when deployConvert is off; null + error on failure.
    public static string DeployConvertedPath(string resourceName) =>
        Path.Combine(Application.dataPath, "FactorySource", resourceName ?? "", "deploy_converted.glb");

    public static string EnsureDeployConverted(BakeConfig cfg, out string error)
    {
        error = "";
        if (!cfg.deployConvert) return cfg.modelFile;
        if (string.IsNullOrWhiteSpace(cfg.modelFile) || !File.Exists(cfg.modelFile))
        { error = "deploy conversion: the model file must point at the RAW source (.glb) — not found: " + cfg.modelFile; return null; }
        if (cfg.deployEnd <= 0)
        { error = "deploy conversion: 'Deploy end frame' is required (the source frame where the deploy motion completes — scrub the raw file in the ▶ picker to find it)."; return null; }
        string projRoot = Directory.GetParent(Application.dataPath).FullName;
        string script = HafPackageContext.ToolPath("deploy_convert.py");
        if (!File.Exists(script)) { error = "deploy conversion: Tools/deploy_convert.py not found."; return null; }
        string outDir = Path.Combine(Application.dataPath, "FactorySource", cfg.resourceName);
        Directory.CreateDirectory(outDir);
        string outFull = Path.Combine(outDir, "deploy_converted.glb");
        string sidecar = Path.Combine(outDir, "deploy_converted.args.txt");

        // the script's argv[2:], one list for both paths - and the cache key's fields, in the same order (DeployArgv,
        // shared with the Bake Tests' deploy row since 2026-10-13: the row judges the port on the argv the Factory hands it)
        string[] argv = DeployArgv(cfg, out string argvErr);
        if (argv == null) { error = argvErr; return null; }
        string key = string.Join("|", new[] { cfg.modelFile, File.GetLastWriteTimeUtc(cfg.modelFile).Ticks.ToString(), File.GetLastWriteTimeUtc(script).Ticks.ToString() }
            .Concat(argv).Concat(new[] { BlenderDeployInProcess.CacheRevision }));   // a changed C# port converts again; the script's mtime cannot see it
        if (File.Exists(outFull) && File.Exists(sidecar) && File.ReadAllText(sidecar) == key)
            return outFull;   // unchanged inputs — reuse (the slim step's own source-newer buster keys off this file's mtime)
        // THE CONVERSION IN C# (2026-10-11, parts 1-8c of replacing Blender, BlenderDeployInProcess): the port writes the file
        // the script writes - tools/deploy_drill.sh holds it to the script bit for bit -, and names whatever it cannot
        // (a Fallback): Blender converts that one, as before. The script's own exits stop the bake here as they would there.
        try
        {
            EditorUtility.DisplayProgressBar("Model Factory", "Deploy conversion (in process): rigid parts → bone-per-part rig…", 0.3f);
            // bounded as the in-process prep is: a bake-test cancel passes through, the deadline (the Blender path's five
            // minutes) leaves the model to Blender; the port itself refuses an animation past its frame cap
            var sw = System.Diagnostics.Stopwatch.StartNew();
            void Checkpoint()
            {
                try { BakeTestRunnerWindow.Progress.Heartbeat(); } catch { }
                BakeTestRunnerWindow.Progress.ThrowIfCancelled();
                if (sw.ElapsedMilliseconds >= 300000) throw new TimeoutException("the in-process deploy conversion exceeded 300 seconds");
            }
            var inProc = BlenderDeployInProcess.Run(cfg.modelFile, outFull, argv, Checkpoint);
            foreach (var line in inProc.Log) Debug.Log("[Factory] " + line.Trim());
            foreach (var t in inProc.Timing) Debug.Log("[Factory] " + cfg.resourceName + " deploy timing: " + t);   // one line per phase of the port (its bake walks every frame on this thread)
            if (inProc.Written) { File.WriteAllText(sidecar, key); return outFull; }
            if (inProc.ScriptExit) { error = "deploy conversion FAILED (the script stops before writing — see the DEPLOY log in the Console)."; return null; }
            if (!BlenderAvailable()) { error = "deploy conversion: " + inProc.UseBlender + ". That leaves this model to Blender, which is not installed (it is auto-detected, or set EditorPrefs 'HAF.BlenderPath')."; return null; }
            // a shape the port NAMES is Blender's by design, said at info level; a port that CRASHED is a warning - the
            // bake still succeeds through Blender, but a regression in the port must not hide behind a working script
            // (2026-10-13; the Bake Tests' deploy row counts the same case as a FAIL)
            if (inProc.UseBlender.StartsWith("the C# conversion failed", StringComparison.Ordinal))
                Debug.LogWarning("[Factory] deploy conversion: the C# port CRASHED, using Blender instead - " + inProc.UseBlender + ". A crash is not a named shape: report it with the model.");
            else Debug.Log("[Factory] deploy conversion: using Blender because " + inProc.UseBlender + ".");
        }
        catch (OperationCanceledException) { throw; }
        finally { EditorUtility.ClearProgressBar(); }

        try
        {
            EditorUtility.DisplayProgressBar("Model Factory", "Deploy conversion (Blender): rigid parts → bone-per-part rig…", 0.3f);
            if (!DeployViaBlender(cfg.modelFile, outFull, argv, out string so, out error)) return null;
            foreach (var line in so.Split('\n')) if (line.StartsWith("DEPLOY")) Debug.Log("[Factory] " + line.Trim());
            File.WriteAllText(sidecar, key);
            return outFull;
        }
        catch (OperationCanceledException) { throw; }   // a bake-test cancel is not a conversion failure
        catch (Exception e) { error = "deploy conversion: " + e.Message; return null; }
        finally { EditorUtility.ClearProgressBar(); }
    }

    /// <summary>deploy_convert.py's argv[2:] for an entry, as the Factory hands them to both the in-process port and
    /// the script: the frames, the strip lists, the dials, and the recoil field as CSV starts and ends
    /// (BakerRules.DeployRecoilRanges). Null with the Factory's error text for a malformed recoil field.</summary>
    internal static string[] DeployArgv(BakeConfig cfg, out string error)
    {
        if (!BakerRules.DeployRecoilRanges(cfg.deployRecoil, out string rs, out string re, out error)) return null;
        error = "";
        return BlenderDeployInProcess.Argv(cfg.deployStart.ToString(), cfg.deployEnd.ToString(), cfg.deployStrip, cfg.deployReadyFrame, cfg.deployLegScale, cfg.deployBarrelScale,
            rs, re, cfg.deployRecoilStep, cfg.deployRecoilMag, cfg.deployArcR, cfg.deployRecoilReturn, cfg.deploySlamDeg, cfg.deploySlamSettle, cfg.deployStripExtra,
            cfg.deployWheelBones, cfg.deployWheelAxis, cfg.deployWheelFrames, cfg.deployWheelDegrees);
    }

    /// <summary>Blender's deploy_convert.py on `src` into `outGlb` with the script's argv[2:], bounded to five minutes,
    /// both pipes drained. True only on the script's own final marker: Blender exits 0 even when the python dies on an
    /// exception, and a crashed conversion once left the OLD converted GLB in place for the bake to slim stale roles
    /// (the reversed-recoil incident). `stdout` holds the DEPLOY log either way.</summary>
    internal static bool DeployViaBlender(string src, string outGlb, string[] argv, out string stdout, out string error)
    {
        var run = RunDeployViaBlender(src, outGlb, argv);
        stdout = run.Stdout; error = run.Error;
        if (!run.Written && run.Completed) Debug.LogError("[Factory] deploy_convert output:\n" + run.Stdout + "\n" + run.Stderr);
        return run.Written;
    }

    internal static BakerRules.DeployBlenderRun RunDeployViaBlender(string src, string outGlb, string[] argv)
    {
        var run = new BakerRules.DeployBlenderRun();
        string script = HafPackageContext.ToolPath("deploy_convert.py");
        if (!File.Exists(script)) { run.Error = "deploy conversion: Tools/deploy_convert.py not found."; return run; }
        using (var p = new System.Diagnostics.Process())
        {
            p.StartInfo.FileName = FindBlender();
            p.StartInfo.Arguments = $"{BakerRules.BlenderScript(script)} -- \"{src}\" \"{outGlb}\" " + string.Join(" ", argv.Select(a => "\"" + a + "\""));
            p.StartInfo.UseShellExecute = false; p.StartInfo.CreateNoWindow = true;
            p.StartInfo.RedirectStandardOutput = true; p.StartInfo.RedirectStandardError = true;
            p.Start();
            // Drain both pipes concurrently; retain stderr to distinguish a script exit from a Python traceback.
            bool exited = RunBounded(p, 300000, out run.Stdout, out run.Stderr, out bool pipesDrained);
            run.Completed = exited && pipesDrained;
            if (!exited) { run.Error = "deploy conversion: Blender timed out (5 min)."; return run; }
            run.ExitCode = p.ExitCode;
            if (!pipesDrained) { run.Error = "deploy conversion: Blender's output pipes did not finish draining."; return run; }
            run.Written = File.Exists(outGlb) && run.ExitCode == 0 && run.Stdout.Contains("DEPLOY wrote:");
            if (!run.Written) run.Error = "deploy conversion FAILED (script did not complete — see Console for the DEPLOY log / traceback).";
            return run;
        }
    }

    static BakeResult BuildAnimatedInner(BakeConfig cfg)
    {
        if (string.IsNullOrEmpty(cfg.resourceName)) return Fail("resourceName is required");
        // Same up-front name validation as the static path (it was missing here): the name is a folder name, a
        // filename prefix, and a quoted Blender argument — a space/quote fails cryptically deep in a shell-out.
        foreach (char c in cfg.resourceName)
            if (!(char.IsLetterOrDigit(c) || c == '_' || c == '-'))
                return Fail($"resource name '{cfg.resourceName}' contains an invalid character ('{c}'). " +
                            "Use letters, digits, '_' or '-' only — no spaces (e.g. 'AttackHelicopter').");
        // STAGE TIMING (2026-11-09, "it takes way too long compared to other bakes"): the static path has had one console
        // line per stage since 2026-09-13; the animated path had none, so a slow animated bake named nothing. Same shape:
        // one line per stage, every bake - the deploy conversion first (its own laps come from BlenderDeployInProcess).
        var lapWatch = System.Diagnostics.Stopwatch.StartNew();
        var lapTotal = System.Diagnostics.Stopwatch.StartNew();
        void Lap(string stage)
        {
            Debug.Log($"[Factory] {cfg.resourceName} timing: {stage,-44} {lapWatch.Elapsed.TotalSeconds,6:0.0}s   (total {lapTotal.Elapsed.TotalSeconds:0.0}s)");
            lapWatch.Restart();
        }
        bool glbRoute = UseGlbRigRoute(cfg.rigRoute);   // step (g): the in-process port's GLB, or rig_anim.py's FBX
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
        string name = cfg.resourceName;
        float size = cfg.size > 0f ? cfg.size : 5f;

        if (!AssetDatabase.IsValidFolder("Assets/Resources")) AssetDatabase.CreateFolder("Assets", "Resources");
        SweepAllOutputs(name);   // cross-path sweep: a previous STATIC bake's mesh/prefab must not ship alongside
        // Bake INPUTS (OBJ / albedos / preview prefab) go OUTSIDE Resources, into Assets/FactorySource. Unity force-
        // includes EVERYTHING under a Resources folder in the build — even unreferenced source — which bloated the mod
        // bundle (416MB) AND shipped the raw extractable source of licensed assets (a Fab-license breach). The baked
        // OUTPUTS (_Skeleton/_Atlas/_ModelMesh/_Mat/_Model.prefab) stay in Resources ROOT: they're self-contained
        // (reference only each other, never the source) and MUST ship + load by GUID. FactorySource is not shipped.
        string resDir = "Assets/FactorySource/" + name;
        if (!AssetDatabase.IsValidFolder("Assets/FactorySource")) AssetDatabase.CreateFolder("Assets", "FactorySource");
        if (!AssetDatabase.IsValidFolder(resDir)) AssetDatabase.CreateFolder("Assets/FactorySource", name);
        // Bake the FBX into a DEDICATED subfolder that holds ONLY our clip. The ClipCollection's SetFromDirectory scans a
        // whole folder for animation FBX, so if we dropped it in resDir it would also pick up any OTHER fbx there (e.g. a
        // hand-made drone_rigged_slim.fbx) and bake a 2-clip collection — the runtime then resolves the wrong clip and the
        // model tears apart. Isolating the fbx makes the bake correct regardless of what else is in the resource folder.
        string animDir = resDir + "/anim";
        if (!AssetDatabase.IsValidFolder(animDir)) AssetDatabase.CreateFolder(resDir, "anim");
        string projRoot = Directory.GetParent(Application.dataPath).FullName;
        string fsDir = Path.Combine(Application.dataPath, "FactorySource", name);
        Directory.CreateDirectory(fsDir);
        string staticKey = Path.Combine(fsDir, name + ".extract.args.txt");
        // Earlier review builds wrote marked materials into the shared folder. Protect existing edits, but
        // don't let that material table remap a rig whose material names don't carry the flag marker.
        string sharedMtl = Path.Combine(fsDir, name + ".mtl");
        bool legacyFlagExtract = File.Exists(staticKey) && File.ReadAllText(staticKey).EndsWith(":flags1", StringComparison.Ordinal)
            && File.Exists(sharedMtl) && File.ReadLines(sharedMtl).Any(line => System.Text.RegularExpressions.Regex.IsMatch(
                line, @"^newmtl mat[0-9]+_" + EmpireFlagGlb.Marker));
        bool canExtractMaterials = (cfg.materialMode == MaterialMode.Multi || cfg.materialMode == MaterialMode.Auto)
            && !string.IsNullOrEmpty(cfg.modelFile) && File.Exists(cfg.modelFile) && HafModelLoader.CanRead(cfg.modelFile);
        if (legacyFlagExtract && (cfg.keepTexture || !canExtractMaterials))
            return Fail($"{name}: the shared extraction has the old static flag layout. Select a readable model and Auto or Multi material mode, then bake once with 'Keep extracted texture' off.");

        string fbxRel = animDir + "/" + name + "_anim.fbx";
        string fbxFull = Path.Combine(projRoot, fbxRel);
        // the GLB route's outputs (step (g)): ONE file with every clip, and the roles sidecar naming the primary's and each role's animation
        string glbRel = animDir + "/" + name + "_anim.glb";
        string glbFull = Path.Combine(projRoot, glbRel);
        string rolesSidecarFull = Path.Combine(fsDir, name + "_anim.roles.txt");
        string slimOut = glbRoute ? glbFull : fbxFull;
        // STATE-DRIVEN role outputs (Phase 2): rig_anim exports each role's clip to a sibling anim_<role>/ folder —
        // one FBX per folder, so each ClipCollection folder-scan sees exactly one clip.
        if (cfg.animStateDriven && string.IsNullOrWhiteSpace(cfg.animClipMove))
            return Fail("state-driven: the MOVEMENT clip is required (pick it in the Animation Lab).");
        string moveFbxRel = resDir + "/anim_move/" + name + "_anim.fbx";
        string afterFbxRel = resDir + "/anim_after/" + name + "_anim.fbx";
        string attackFbxRel = resDir + "/anim_attack/" + name + "_anim.fbx";
        string combatFbxRel = resDir + "/anim_combat/" + name + "_anim.fbx";
        string preMoveFbxRel = resDir + "/anim_premove/" + name + "_anim.fbx";
        string idleFbxRel = resDir + "/anim_idle/" + name + "_anim.fbx";
        string idleAltFbxRel = resDir + "/anim_idlealt/" + name + "_anim.fbx";
        string idleAlt2FbxRel = resDir + "/anim_idlealt2/" + name + "_anim.fbx";
        bool wantAfter = cfg.animStateDriven && !string.IsNullOrWhiteSpace(cfg.animClipAfter);
        bool wantAttack = cfg.animStateDriven && !string.IsNullOrWhiteSpace(cfg.animClipAttack);
        bool wantCombat = cfg.animStateDriven && !string.IsNullOrWhiteSpace(cfg.animClipCombat);
        bool wantPreMove = cfg.animStateDriven && !string.IsNullOrWhiteSpace(cfg.animClipPreMove);
        bool wantIdle = cfg.animStateDriven && !string.IsNullOrWhiteSpace(cfg.animClipIdle);
        bool wantIdleAlt = cfg.animStateDriven && !string.IsNullOrWhiteSpace(cfg.animClipIdleAlt);
        bool wantIdleAlt2 = cfg.animStateDriven && !string.IsNullOrWhiteSpace(cfg.animClipIdleAlt2);
        bool RoleFbxMissing() => cfg.animStateDriven &&
            (!File.Exists(Path.Combine(projRoot, moveFbxRel)) || (wantAfter && !File.Exists(Path.Combine(projRoot, afterFbxRel)))
                                                              || (wantAttack && !File.Exists(Path.Combine(projRoot, attackFbxRel)))
                                                              || (wantCombat && !File.Exists(Path.Combine(projRoot, combatFbxRel)))
                                                              || (wantPreMove && !File.Exists(Path.Combine(projRoot, preMoveFbxRel)))
                                                              || (wantIdle && !File.Exists(Path.Combine(projRoot, idleFbxRel)))
                                                              || (wantIdleAlt && !File.Exists(Path.Combine(projRoot, idleAltFbxRel)))
                                                              || (wantIdleAlt2 && !File.Exists(Path.Combine(projRoot, idleAlt2FbxRel))));
        bool roleFbxMissing = !glbRoute && RoleFbxMissing();
        // TOOL-VERSION CACHE-BUSTER (2026-07-19): a cached slim FBX older than rig_anim.py itself is stale — a
        // pipeline fix would otherwise be silently skipped by the reuse path and re-wrap the old (possibly broken)
        // FBX (exactly how the frozen-runner fix got bypassed on its first bake).
        string rigScript = HafPackageContext.ToolPath("rig_anim.py");
        bool toolNewer = File.Exists(rigScript) && File.Exists(slimOut) &&
                         File.GetLastWriteTimeUtc(rigScript) > File.GetLastWriteTimeUtc(slimOut);
        if (toolNewer) Debug.Log($"[Factory] {name}: rig_anim.py is newer than the cached slim FBX — re-slimming (tool changed).");
        // SOURCE-FILE CACHE-BUSTER (2026-07-19): same trap class as the tool buster — the slim cache keyed only on
        // SETTINGS, so replacing the source model file with identical settings silently reused the OLD slim (the
        // howitzer re-baked from a stale migration-era FBX after its GLB was restored). Re-slim when the source
        // model is newer than the cached FBX.
        bool srcNewer = !string.IsNullOrEmpty(cfg.modelFile) && File.Exists(cfg.modelFile) && File.Exists(slimOut) &&
                        File.GetLastWriteTimeUtc(cfg.modelFile) > File.GetLastWriteTimeUtc(slimOut);
        if (srcNewer) Debug.Log($"[Factory] {name}: the source model file is newer than the cached slim FBX — re-slimming (source changed).");
        // SETTINGS-FINGERPRINT CACHE-BUSTER (2026-08-01, review MED): the busters above catch a changed TOOL or SOURCE
        // FILE, but the slim FBX was never keyed on the rig_anim ARGUMENTS — so with 'Reuse extracted' on, changing the
        // clip / rotation / bone-strip / convert-rig / any state-role clip silently reused a slim baked with the OLD
        // settings (baking the wrong clip or orientation). Mirror the deploy path's .args.txt sidecar: re-slim when the
        // fingerprint differs — or is absent (a pre-fix FBX re-slims once, harmlessly identical when nothing changed).
        var inv = System.Globalization.CultureInfo.InvariantCulture;
        string slimArgsKey = string.Join("|",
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
        string slimArgsFull = Path.Combine(fsDir, name + "_anim.args.txt");
        bool argsChanged = File.Exists(slimOut) && (!File.Exists(slimArgsFull) || File.ReadAllText(slimArgsFull) != slimArgsKey);
        bool sidecarMissing = glbRoute && !File.Exists(rolesSidecarFull);   // the GLB without its roles sidecar is half an output
        if (argsChanged) Debug.Log($"[Factory] {name}: a slim setting changed (clip/rotation/rig args) — re-slimming.");
        // THE PORT'S LAST WORD (review of step (g)): a bake on the GLB route that the port left to Blender stamps the FBX it got
        // with the FALLBACK key - the same settings and port revision take the FBX route up front next time (the port is
        // deterministic: its decline would be the same) and reuse that FBX; a changed setting or a bumped CacheRevision asks
        // the port again. Without it the next bake found the csharp stamp and a GLB of an OLDER key beside it, and reused that.
        bool rigFellBack = false; string rigFallbackWhy = null;   // the port's reason when this bake takes the FBX route in its place (the result says so)
        string slimArgsKeyFallback = slimArgsKey.Replace("route=csharp:", "route=csharp-fallback:");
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

        // --- 1) Blender: slim the rigged model (keep armature + clip, clamp frame range, optional bone strip, albedo) ---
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
            // newer primary and every role filename on disk, making the timestamp and presence checks above pass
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
        if (!glbRoute)
        {
            if (!File.Exists(fbxFull)) return Fail("no slim FBX at " + fbxRel + " — bake with a Model file first (Reuse extracted needs an existing one).");
            AssetDatabase.ImportAsset(fbxRel, ImportAssetOptions.ForceUpdate);
        }
        else if (!File.Exists(glbFull) || !File.Exists(rolesSidecarFull)) return Fail("no slim GLB (with its roles sidecar) at " + glbRel + " — bake with a Model file first (Reuse extracted needs an existing one).");
        TestPoll();
        // ROLES THIS RECIPE NO LONGER WANTS (review of PR #107): rig_anim clears the previous run's clip for every role it is
        // about to write; a role DROPPED from the recipe (or state-driven mode switched off) is not among those, and its
        // FBX under FactorySource stayed, referenced by nothing. Swept here, after the run, by the same role table
        // (BakerRules.Roles); FactorySource is a delete-guard root, so a copy is kept. The role's _Clips<Role> collection
        // is NOT swept: the registry entry on disk references it until this bake's save succeeds, and a failure after
        // this point rolls back only the whitelisted outputs (third review of PR #107).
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

        // Decide multi-material EARLY (from the MTL on disk) — a multi-material bake rebuilds/merges the skinned mesh
        // (BuildMultiAtlasAndRemap below) and Amplitude's skeleton importer rejects that rebuilt mesh if tangents were
        // stripped, so the tangent optimization is limited to single-material models (Amplitude reads their mesh as-is).
        string fsResDir = Path.Combine(Directory.GetParent(Application.dataPath).FullName, resDir);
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
        var albedoIds = new List<string>();
        var orderedAlb = LoadOrderedAlbedos(fsResDir, name, albedoIds);   // MTL-ordered (materialName -> albedo texture)
        // Need >1 REAL albedo to pack a multi-material atlas. Multi/Auto with 0-1 albedos (e.g. a fresh extraction that
        // didn't regenerate the per-material albedos, or a misconfig) falls back to a single atlas instead of building a
        // blank 2x2 and spamming "no atlas rect — left unmapped" for every submesh.
        bool multiMat = orderedAlb.Count > 1
                        && (cfg.materialMode == MaterialMode.Multi || cfg.materialMode == MaterialMode.Auto);
        // A MULTI-MATERIAL SOURCE BAKED SINGLE MUST SAY SO (2026-09-02). Material mode Single with a 10-material
        // extraction on disk baked one atlas that every part sampled whole — mis-coloured everywhere — and the log
        // said nothing. Silent wrong output is the one failure class this project does not tolerate.
        if (orderedAlb.Count > 1 && !multiMat)
            Debug.LogWarning($"[Factory] {name}: the extraction lists {orderedAlb.Count} materials but Material mode is " +
                             "Single — baking ONE atlas that every part samples whole. If parts come out mis-coloured, " +
                             "set Material mode to Multi (or Auto) and re-bake.");

        DetailSource animatedDetail = null;
        bool[] animatedShaded = null;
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
        // --- 2) import the rig: the FBX through Unity's ModelImporter (Generic rig, animation, the Scale Factor), or the GLB
        //        through HafModelRig with the scale folded into the data (step (g), ImportGlbRig below) ---
        GameObject fbxGo = null; string rigRel = fbxRel;
        Dictionary<string, UnityEngine.Object> glbClipByRole = null; List<Mesh> glbMeshes = null;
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
        imp.importTangents = ModelImporterTangents.CalculateMikk;   // ALWAYS keep tangents on the ANIMATED path: its skeleton bake (Amplitude MeshCollection.ImportMeshes on a real skinned mesh) reads them, and stripping them throws IndexOutOfRange (broke the single-material ReconDrone — "worked last night", i.e. before the strip). The tangent-size optimization is safe ONLY on the static path below.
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
        // --- 3) atlas: SINGLE albedo, or (for a multi-material OPEN model like a towed gun) a PACKED atlas with the skinned
        //        mesh UVs remapped per-submesh. Auto and Multi both pack when multiple albedos are available.
        //        Single makes every part sample one texture, which can mis-map separately textured parts.
        //        (fsResDir / orderedAlb / multiMat were computed up front so the importer could gate tangent-stripping.) ---
        List<Mesh> previewMeshes = null;
        Texture2D atlas = multiMat
            ? BuildSharedAtlasAndRemap(fbxGo, orderedAlb, albedoIds, name, cfg, animatedShaded, out previewMeshes)   // pack + remap the skinned mesh UVs in place (SetPrefab below reads them)
            : BuildAtlas(resDir, name, cfg, animatedDetail, preferCanonical: true);
        if (glbRoute && multiMat) PersistNativeRigMeshes(fbxGo, animDir, name);
        atlas = ResizeAtlas(atlas, cfg.atlasMaxDim);
        // Establish coverage at shipping resolution while the atlas can still be edited.
        // A Banner part always takes the owner's colour; a Flag part under the box (EmpireFlagBake.Apply reads the rig's bones).
        Texture2D tintMask = atlas != null ? EmpireFlagBake.Apply(fbxGo, atlas, name, cfg.empireFlags) : null;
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
        // on an instantiated copy (the atlas remap above already mutated the shared meshes, so the copy carries the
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
        GameObject skelSource = fbxGo;
        for (char c = 'B'; c <= 'H'; c++)   // stale chunks from a previous, bigger bake must not outlive it
            AssetDatabase.DeleteAsset("Assets/Resources/" + name + "_ModelMesh_" + c + ".asset");
        AssetDatabase.DeleteAsset("Assets/Resources/" + name + "_ModelMesh.asset");
        string splitPrefabPath = SplitPrefabPath(name);
        AssetDatabase.DeleteAsset(splitPrefabPath);
        Dictionary<string, int[]> packedQuads = null;   // "Pack mesh for the game": the SDK's expected quad indices by piece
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
        // --- 4) bake Skeleton from the FBX's own armature + skinned mesh (SetPrefab + Reimport, as the SDK inspector does) ---
        var skelType = FindAmpType("Amplitude.Mercury.Animation.Skeleton");
        if (skelType == null) return Fail("Amplitude Skeleton type not found");
        string skelPath = "Assets/Resources/" + name + "_Skeleton.asset";
        AssetDatabase.DeleteAsset(skelPath);
        var skel = ScriptableObject.CreateInstance(skelType);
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
        // --- 5) bake ClipCollection: set its skeleton guid, SetFromDirectory (populate clips), Reimport (bake poseData) ---
        var clipType = FindAmpType("Amplitude.Mercury.Animation.ClipCollection");
        if (clipType == null) return Fail("Amplitude ClipCollection type not found");
        // the ClipCollection references its skeleton by Amplitude guid — set the private serialized field directly.
        // STATE-DRIVEN models bake one collection PER ROLE (idle = anim/, move = anim_move/, after = anim_after/) —
        // every collection binds the SAME skeleton guid, and every folder holds exactly one FBX (rig_anim exported
        // them from ONE shared rest), so the runtime's index-0 clip resolution stays valid for each role.
        var adbType = FindAmpType("Amplitude.Framework.Asset.AssetDatabase");
        var skelGuidObj = adbType?.GetMethod("GetAssetGUID", new[] { typeof(UnityEngine.Object) })?.Invoke(null, new object[] { skel });
        var skelField = clipType.GetField("skeleton", BindingFlags.NonPublic | BindingFlags.Instance);
        if (skelField == null || skelGuidObj == null) return Fail("could not bind ClipCollection.skeleton (field/guid missing)");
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
        string cerr = RoleCollection("primary", animDir, "_Clips", out var clipColl);
        if (cerr != null) return Fail(cerr);
        UnityEngine.Object clipMoveColl = null, clipAfterColl = null, clipAttackColl = null, clipCombatColl = null, clipPreMoveColl = null, clipIdleColl = null, clipIdleAltColl = null, clipIdleAlt2Coll = null;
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
        // --- 6) preview aid: a STATIC textured prefab (the baked mesh + the atlas skin) you can select to inspect in
        //        Unity's preview window and to judge the (decimated) vertex count. NOT written to the registry, so the
        //        runtime ignores it entirely — it's purely a modeling aid.
        // Rotation is now baked INTO the rig by rig_anim.py (cfg.rotationEuler passed to the Blender step above), so
        // the preview must NOT apply it again — pass zero. What the preview shows is now what the game gets.
        GeneratePreviewPrefab(name, resDir, rigRel, atlas, Vector3.zero, previewMeshes ?? glbMeshes);   // the GLB route's meshes are assets already (ImportGlbRig)

        string skelGuid = AmplitudeGuid(skel), atlasGuid = AmplitudeGuid(atlas), clipGuid = AmplitudeGuid(clipColl);
        string tintMaskGuid = tintMask != null ? AmplitudeGuid(tintMask) : "";
        // an empty GUID means the SDK skeleton/clip bake produced nothing — fail loudly rather than write a dead registry entry.
        if (string.IsNullOrEmpty(skelGuid) || skelGuid == "0,0,0,0") return Fail($"{name}: skeleton bake produced an empty GUID (SetPrefab/Reimport did nothing).");
        if (string.IsNullOrEmpty(clipGuid) || clipGuid == "0,0,0,0") return Fail($"{name}: ClipCollection GUID is empty — the model has no bakeable clip (check the Clip name / that it's actually animated).");
        if (tintMask != null && (string.IsNullOrEmpty(tintMaskGuid) || tintMaskGuid == "0,0,0,0"))
            return Fail($"{name}: the flag mask asset produced an empty GUID.");
        string clipMoveGuid = "", clipAfterGuid = "", clipAttackGuid = "", clipCombatGuid = "", clipPreMoveGuid = "", clipIdleGuid = "", clipIdleAltGuid = "", clipIdleAlt2Guid = "";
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
        Lap("6) preview + prop-fit prefabs");
        Debug.Log($"[Factory] {name} ANIMATED DONE. skeleton={skelGuid} clip={clipGuid} atlas={atlasGuid}" +
                  (cfg.animStateDriven ? $" [state-driven: move={clipMoveGuid}{(wantAfter ? " after=" + clipAfterGuid : "")}{(wantAttack ? " attack=" + clipAttackGuid : "")}{(wantCombat ? " combat=" + clipCombatGuid : "")}{(wantPreMove ? " premove=" + clipPreMoveGuid : "")}{(wantIdle ? " idle=" + clipIdleGuid : "")}{(wantIdleAlt ? " idlealt=" + clipIdleAltGuid : "")}{(wantIdleAlt2 ? " idlealt2=" + clipIdleAlt2Guid : "")}]" : ""));
        return new BakeResult { ok = true, skeletonGuid = skelGuid, atlasGuid = atlasGuid, clipGuid = clipGuid, bbox = Vector3.zero, packedPieces = packedQuads?.Count ?? 0,
                                tintMaskGuid = tintMaskGuid,
                                rigRoute = glbRoute ? "csharp" : rigFallbackWhy != null ? "csharp-fallback" : "blender", rigRouteNote = rigFallbackWhy ?? "",
                                clipMoveGuid = clipMoveGuid, clipAfterGuid = clipAfterGuid, clipAttackGuid = clipAttackGuid, clipCombatGuid = clipCombatGuid, clipPreMoveGuid = clipPreMoveGuid, clipIdleGuid = clipIdleGuid, clipIdleAltGuid = clipIdleAltGuid, clipIdleAlt2Guid = clipIdleAlt2Guid };
    }

    /// <summary>The GLB route's albedo (step (g)): the source's PNG bytes as they are, a JPEG encoded as a PNG - what the script's
    /// image.save leaves at argv[5].</summary>
    internal static bool WriteAlbedoPng(BlenderRigAnimInProcess.Outcome o, out string error)
    {
        error = null;
        try
        {
            byte[] png = o.AlbedoBytes;
            if (o.AlbedoMime != "image/png")
            {
                var tex = new Texture2D(2, 2, TextureFormat.RGBA32, false);
                bool ok = tex.LoadImage(o.AlbedoBytes);
                png = ok ? tex.EncodeToPNG() : null;
                UnityEngine.Object.DestroyImmediate(tex);
                if (png == null) { error = "the albedo image could not be decoded (" + o.AlbedoMime + ")"; return false; }
            }
            File.WriteAllBytes(o.AlbedoPath, png);
            return true;
        }
        catch (Exception e) { error = e.Message; return false; }
    }

    /// <summary>The GLB route's import (step (g)): the file the in-process port wrote, as a Unity rig through HafModelRig (the frame
    /// Unity's FBX import of a Blender export lands in: X mirrored), the Scale Factor's work folded into the DATA as the FBX
    /// importer folds it - positions, node translations, bindpose translations and position curves times k, every node scale
    /// 1 (no scaled root: Amplitude's uniform-scale TRS composition mangles a sandwich on deep chains) -, then persisted under
    /// anim/ as a prefab with its meshes, one plain material (the atlas step dresses the mesh) and one clip asset per role:
    /// the glTF animation named after the role's action (the roles sidecar), held by a container clip whose name begins with
    /// '_' (the SDK ignores such sub-asset names and reads the clip through the container's guid - the C# clip slice's way).
    /// Returns the prefab's GameObject (what the atlas, the split and the skeleton bake read, as they read the FBX's).</summary>
    /// <summary>The GLB route's persisted rig under anim/ - the prefab, the meshes, the material, the clip containers - removed
    /// (the FBX route's .fbx files are not under these extensions).</summary>
    static void DeleteGlbRigAssets(string animDir)
    {
        if (!AssetDatabase.IsValidFolder(animDir)) return;
        // one asset-database pass for the lot (2026-11-09): outside a batch every delete is its own import pass, and the
        // T-62's rig carries a material per source material - a hundred passes before the hundred creates below
        AssetDatabase.StartAssetEditing();
        try { foreach (var guid in AssetDatabase.FindAssets("", new[] { animDir })) DeleteGlbRigAsset(guid); }
        finally { AssetDatabase.StopAssetEditing(); }
    }

    static void DeleteGlbRigAsset(string guid)
    {
        // the one rule shared with the delete guard (BackupRules.IsRegeneratedRigAsset): the rig prefab, meshes, materials and
        // clip containers under anim/ - regenerated below, so the guard does not snapshot them (2026-11-09)
        string old = AssetDatabase.GUIDToAssetPath(guid);
        if (BackupRules.IsRegeneratedRigAsset(old, AssetDatabase.IsValidFolder(old))) AssetDatabase.DeleteAsset(old);
    }

    // A native rig is an editable prefab asset. Atlas remapping assigns transient mesh clones;
    // persist every such SMR mesh before SaveAssets/Refresh can serialize a missing mesh reference.
    internal static int PersistNativeRigMeshes(GameObject prefab, string animDir, string name)
    {
        int count = 0;
        var seen = new HashSet<Mesh>();
        foreach (var renderer in prefab.GetComponentsInChildren<SkinnedMeshRenderer>(true))
        {
            var mesh = renderer.sharedMesh;
            if (mesh == null) throw new InvalidOperationException("Native rig renderer '" + renderer.name + "' has no mesh before atlas persistence.");
            if (AssetDatabase.Contains(mesh) || !seen.Add(mesh)) continue;
            mesh.hideFlags = HideFlags.None;
            string path = animDir + "/" + name + "_rigmesh_atlas" + count++ + ".asset";
            AssetDatabase.DeleteAsset(path);
            AssetDatabase.CreateAsset(mesh, path);
        }
        PrefabUtility.SavePrefabAsset(prefab);
        // the meshes the clones replaced (ImportGlbRig's <name>_rigmeshN.asset, numbered from 0) are referenced by nothing now: gone,
        // or they sit beside the rig as stale copies until the next bake (review of #193)
        var referenced = new HashSet<Mesh>(prefab.GetComponentsInChildren<SkinnedMeshRenderer>(true).Select(r => r.sharedMesh)
            .Concat(prefab.GetComponentsInChildren<MeshFilter>(true).Select(f => f.sharedMesh)));
        string prefix = animDir + "/" + name + "_rigmesh";
        foreach (string guid in AssetDatabase.FindAssets("t:Mesh", new[] { animDir }))
        {
            string old = AssetDatabase.GUIDToAssetPath(guid);
            if (!old.StartsWith(prefix, StringComparison.Ordinal) || !old.EndsWith(".asset", StringComparison.Ordinal)) continue;
            string number = old.Substring(prefix.Length, old.Length - prefix.Length - ".asset".Length);
            if (number.Length == 0 || number.Any(c => c < '0' || c > '9')) continue;
            var mesh = AssetDatabase.LoadAssetAtPath<Mesh>(old);
            if (mesh != null && !referenced.Contains(mesh)) AssetDatabase.DeleteAsset(old);
        }
        return count;
    }

    /// <summary>The baked rig a preview reads for a role folder ("anim" = the primary clip, "anim_&lt;role&gt;" = a state role): the
    /// FBX route's file in that folder with its clip, else the GLB route's prefab under anim/ with the role's clip from its
    /// container (step (g); the bake leaves one route's output at a time). Null when that role is not baked.</summary>
    internal static string RigPreviewPath(string res, string roleDir, out AnimationClip clip)
    {
        clip = null;
        string fbx = $"Assets/FactorySource/{res}/{roleDir}/{res}_anim.fbx";
        if (AssetDatabase.LoadAssetAtPath<GameObject>(fbx) != null)
        {
            clip = AssetDatabase.LoadAllAssetsAtPath(fbx).OfType<AnimationClip>().FirstOrDefault(c => c != null && !c.name.StartsWith("__preview", StringComparison.Ordinal));
            return fbx;
        }
        string prefab = $"Assets/FactorySource/{res}/anim/{res}_anim.prefab";
        if (AssetDatabase.LoadAssetAtPath<GameObject>(prefab) == null) return null;
        string role = roleDir == "anim" ? "primary" : roleDir.StartsWith("anim_", StringComparison.Ordinal) ? roleDir.Substring(5) : roleDir;
        string container = $"Assets/FactorySource/{res}/anim/_{res}_Clip_{role}.asset";
        if (AssetDatabase.LoadMainAssetAtPath(container) == null) return null;   // this role is not baked on the GLB route
        clip = AssetDatabase.LoadAllAssetsAtPath(container).OfType<AnimationClip>().FirstOrDefault(c => c != null && AssetDatabase.IsSubAsset(c));
        return prefab;
    }

    static GameObject ImportGlbRig(string name, string animDir, string glbFull, float size, string primaryAction, List<(string role, string action)> roleActions,
                                   out Dictionary<string, UnityEngine.Object> clipByRole, out List<Mesh> meshes, out string error)
    {
        clipByRole = new Dictionary<string, UnityEngine.Object>(StringComparer.Ordinal); meshes = new List<Mesh>(); error = null;
        var temp = new List<UnityEngine.Object>();
        GameObject root = null;
        try
        {
            // sub-stage laps (2026-11-09): the rig import was 7.4 of the T-62's 11.5 s with one line for the lot
            var lap = System.Diagnostics.Stopwatch.StartNew();
            void Lap(string what) { Debug.Log($"[Factory] {name} rig import timing: {what,-44} {lap.Elapsed.TotalSeconds,6:0.0}s"); lap.Restart(); }
            var m = GlbReader.Read(glbFull);
            var rig = HafModelRig.Build(m, temp, forFactory: true);
            root = rig.Root;
            Lap("read the GLB + build the rig (HafModelRig)");
            if (rig.SkinnedMeshes == 0) { error = "the GLB rig has no skinned mesh"; return null; }
            // A UNIFORMLY SCALED WRAPPER above the whole rig (2026-10-27, the ReconDrone: an FBX-born glTF keeps its 'RootNode' at
            // 0.01) is folded into what it wraps: the FBX route has no such node (the script exports armatures and meshes only,
            // and the dropped empty's scale lands in the armature's matrix), and the SDK's skeleton composes uniform-scale TRS
            // per bone - a 0.01 root over x100 bind poses is the sandwich UniversalBaker's unit-fix notes warn about. The world
            // geometry is unchanged: every descendant's translation and every bind pose's rows scale by the wrapper's factor.
            foreach (string folded in FoldScaledWrappers(m, rig)) Debug.Log($"[Factory] {name} GLB rig: {folded}");
            float longest = MeasureLongestAxis(root);
            float k = longest > 1e-4f ? size / longest : 1f;
            foreach (var tr in root.GetComponentsInChildren<Transform>(true)) if (tr != root.transform) tr.localPosition *= k;
            var seen = new HashSet<Mesh>();
            foreach (var r in root.GetComponentsInChildren<Renderer>(true))
            {
                var mesh = r is SkinnedMeshRenderer smr ? smr.sharedMesh : r.GetComponent<MeshFilter>()?.sharedMesh;
                if (mesh == null || !seen.Add(mesh)) continue;
                var v = mesh.vertices; for (int i = 0; i < v.Length; i++) v[i] *= k; mesh.vertices = v;
                var bp = mesh.bindposes;
                for (int i = 0; i < bp.Length; i++) { var b = bp[i]; b.m03 *= k; b.m13 *= k; b.m23 *= k; bp[i] = b; }
                if (bp.Length > 0) mesh.bindposes = bp;
                mesh.RecalculateBounds();
            }
            foreach (var clip in rig.Clips)
                foreach (var b in AnimationUtility.GetCurveBindings(clip))
                {
                    if (!b.propertyName.StartsWith("m_LocalPosition", StringComparison.Ordinal)) continue;
                    var c = AnimationUtility.GetEditorCurve(clip, b); var keys = c.keys;
                    for (int i = 0; i < keys.Length; i++) { keys[i].value *= k; keys[i].inTangent *= k; keys[i].outTangent *= k; }
                    c.keys = keys; AnimationUtility.SetEditorCurve(clip, b, c);
                }
            // THE CLIP'S ZERO (review of step (g)): Blender's exporter writes absolute times (frame / fps, no slide to zero) and
            // HafModelRig samples each clip from 0 to its last key, so an UNSLICED action whose first key is at frame F would hold its
            // first pose for F frames and run F frames long - the FBX route's take starts at the action's first frame and Unity's
            // import at 0 (a slice is re-keyed from 0 by the script and has no prefix). Each clip is rebased on its animation's
            // first key: the sampled keys before it are dropped, the rest shifted.
            if (rig.Clips.Length != m.Animations.Count) { error = $"the rig builder made {rig.Clips.Length} clip(s) of {m.Animations.Count} animation(s) - the clips cannot be matched to their first keys"; return null; }
            var rebased = new List<string>();
            for (int ci = 0; ci < rig.Clips.Length; ci++)
            {
                var anim = m.Animations[ci]; var clip = rig.Clips[ci];
                float t0 = float.MaxValue;
                foreach (var ch in anim.Channels)
                    if (ch.Sampler >= 0 && ch.Sampler < anim.Samplers.Count && anim.Samplers[ch.Sampler].KeyCount > 0) t0 = Math.Min(t0, anim.Samplers[ch.Sampler].Times[0]);
                float eps = 0.5f / Math.Max(1f, clip.frameRate);
                if (t0 == float.MaxValue || t0 <= eps) continue;
                foreach (var b in AnimationUtility.GetCurveBindings(clip))
                {
                    var c = AnimationUtility.GetEditorCurve(clip, b);
                    var kept = c.keys.Where(key => key.time >= t0 - eps).Select(key => { key.time = Math.Max(0f, key.time - t0); return key; }).ToArray();
                    if (kept.Length == 0) { var last = c.keys[c.keys.Length - 1]; last.time = 0f; kept = new[] { last }; }
                    c.keys = kept; AnimationUtility.SetEditorCurve(clip, b, c);
                }
                rebased.Add(FormattableString.Invariant($"{clip.name} from {t0:0.###} s"));
            }
            if (rebased.Count > 0) Debug.Log($"[Factory] {name} GLB rig: {rebased.Count} clip(s) rebased on their first key (Blender's exporter writes absolute times): {string.Join(", ", rebased)}");
            // THE PREFAB'S POSE IS THE PRIMARY CLIP'S FIRST FRAME (2026-10-27): rig_anim.py pins every FBX it exports at its clip's
            // first frame ("the REFERENCE the engine encodes clips against"), and Blender's FBX exporter writes that posed matrix
            // as each bone's default; the glTF exporter writes the armature's rest instead. The SDK's skeleton takes its per-bone
            // Local from this prefab and encodes every role's clip relative to it (ClipCollection.Reimport), so the GLB route's
            // prefab is posed the same way before it is saved - the primary clip sampled at 0, as the Factory's skeleton bake reads it.
            int primaryIndex = Array.IndexOf(rig.ClipNames, primaryAction);
            if (primaryIndex >= 0) rig.Clips[primaryIndex].SampleAnimation(root, 0f);
            Debug.Log($"[Factory] {name} GLB rig: scale {k:0.###} folded into the data (native longest {longest:0.###} -> {size} units), {rig.SkinnedMeshes} skinned mesh(es), {rig.Clips.Length} clip(s): {string.Join(", ", rig.ClipNames)}{(primaryIndex >= 0 ? "; the prefab posed at the primary clip's first frame" : "")}{(rig.Note.Length > 0 ? "; " + rig.Note : "")}");
            Lap("fold scaled wrappers + measure");
            DeleteGlbRigAssets(animDir);   // a previous bake's rig assets under anim/ go first (the FBX route's .fbx goes after the import, by the caller)
            Lap("delete the previous bake's rig assets");
            // the meshes, a material per source material and a clip container per role in ONE asset-database pass
            // (2026-11-09): outside a batch each CreateAsset is its own import pass - the T-62's bake made 211 of them
            // in this step alone (Editor.log: "Asset Pipeline Refresh" after every material). The prefab is saved after
            // the batch closes: SaveAsPrefabAsset needs the import pipeline running.
            AssetDatabase.StartAssetEditing();
            try
            {
            int n = 0;
            foreach (var mesh in seen) { mesh.hideFlags = HideFlags.None; AssetDatabase.CreateAsset(mesh, animDir + "/" + name + "_rigmesh" + (n++) + ".asset"); meshes.Add(mesh); }
            // Atlas rects are selected by the exported material names, which may have a different order from the
            // original extraction. Persist a plain material per source identity, retaining each renderer's slot order.
            var plainOf = new Dictionary<Material, Material>();
            foreach (var r in root.GetComponentsInChildren<Renderer>(true))
            {
                var slots = r.sharedMaterials;
                for (int si = 0; si < slots.Length; si++)
                {
                    var source = slots[si];
                    if (!plainOf.TryGetValue(source, out var plain))
                    {
                        plain = new Material(Shader.Find("Standard")) { name = source.name };
                        string materialPath = animDir + "/" + name + "_rigmat" + plainOf.Count + ".mat";
                        AssetDatabase.CreateAsset(plain, materialPath);
                        // CreateAsset makes Unity's main-asset name follow the filename; restore the material identity.
                        plain.name = source.name; EditorUtility.SetDirty(plain);
                        plainOf[source] = plain;
                    }
                    slots[si] = plain;
                }
                r.sharedMaterials = slots;
            }
            foreach (var tr in root.GetComponentsInChildren<Transform>(true)) tr.gameObject.hideFlags = HideFlags.None;
            root.name = name + "_anim";
            if (root.GetComponent<Animator>() == null) root.AddComponent<Animator>();
            var wanted = new List<(string role, string action)> { ("primary", primaryAction) }; wanted.AddRange(roleActions);
            var used = new HashSet<AnimationClip>();
            foreach (var (role, action) in wanted)
            {
                int ci = Array.IndexOf(rig.ClipNames, action);
                if (ci < 0) { error = "the GLB has no animation named '" + action + "' for the role '" + role + "' (it carries: " + string.Join(", ", rig.ClipNames) + ")"; return null; }
                var clip = rig.Clips[ci];
                if (!used.Add(clip)) { var dup = UnityEngine.Object.Instantiate(clip); dup.name = clip.name; temp.Add(dup); clip = dup; }   // two roles on one action: a copy each (a clip is one container's sub-asset)
                // The SDK skips every asset name beginning with underscore, including a legitimate source action.
                if (clip.name.StartsWith("_", StringComparison.Ordinal)) clip.name = "HAF" + clip.name;
                clip.legacy = false; clip.hideFlags = HideFlags.None;
                var container = new AnimationClip { name = "_" + name + "_" + role };
                AssetDatabase.CreateAsset(container, animDir + "/_" + name + "_Clip_" + role + ".asset");
                AssetDatabase.AddObjectToAsset(clip, container);
                clipByRole[role] = container;
            }
            }
            finally { AssetDatabase.StopAssetEditing(); }
            Lap("meshes, materials, clip containers (one batch)");
            var prefab = PrefabUtility.SaveAsPrefabAsset(root, animDir + "/" + name + "_anim.prefab");
            AssetDatabase.SaveAssets();
            Lap("rig prefab save + SaveAssets");
            if (prefab == null) { error = "Unity did not save the rig prefab"; return null; }
            return prefab;
        }
        catch (Exception e) { error = e.GetType().Name + ": " + e.Message; return null; }
        finally
        {
            if (root != null) UnityEngine.Object.DestroyImmediate(root);
            foreach (var a in temp) if (a != null && !AssetDatabase.Contains(a)) UnityEngine.Object.DestroyImmediate(a);
        }
    }

    /// <summary>A node with a uniform, non-unit scale, no mesh, no joint role and no animation channel that wraps every joint
    /// and renderer of the rig (an FBX-born glTF's 'RootNode' at 0.01, the ReconDrone) has its scale folded into what it wraps:
    /// the node's scale becomes 1, every descendant's local translation, every clip's position curve under it and the three
    /// rows of every bind pose of a bone under it are multiplied by the factor. World positions, rotations and skinning are
    /// unchanged; no bone carries the scale any more, as on the FBX route. Outermost first, so nested wrappers compose.
    /// Returns one line per folded wrapper.</summary>
    internal static List<string> FoldScaledWrappers(HafModel m, HafModelRig.Result rig)
    {
        var lines = new List<string>();
        var joints = new HashSet<Transform>(m.Skins.SelectMany(s => s.Joints).Where(j => j >= 0 && j < rig.Nodes.Length).Select(j => rig.Nodes[j]));
        var animated = new HashSet<int>(m.Animations.SelectMany(a => a.Channels).Select(ch => ch.Node));
        var skinned = rig.Root.GetComponentsInChildren<SkinnedMeshRenderer>(true).Where(r => r.sharedMesh != null).ToList();
        // what a wrapper must hold: every joint, every bone a skinned mesh rides, every rigid mesh (the skinned hosts sit under the root at identity)
        var targets = joints.Concat(skinned.SelectMany(r => r.bones).Where(b => b != null))
            .Concat(rig.Root.GetComponentsInChildren<MeshFilter>(true).Select(f => f.transform)).Distinct().ToList();
        if (targets.Count == 0) return lines;
        int Depth(Transform t) { int d = 0; for (var p = t.parent; p != null; p = p.parent) d++; return d; }
        foreach (int i in Enumerable.Range(0, Math.Min(m.Nodes.Count, rig.Nodes.Length)).Where(i => rig.Nodes[i] != null).OrderBy(i => Depth(rig.Nodes[i])))
        {
            var t = rig.Nodes[i]; if (t == null) continue;   // a wrapper removed below
            var s = t.localScale;
            float scaleTolerance = Mathf.Max(Mathf.Abs(s.x), Mathf.Max(Mathf.Abs(s.y), Mathf.Abs(s.z))) * 1e-6f;
            bool uniform = Mathf.Abs(s.x - s.y) <= scaleTolerance && Mathf.Abs(s.y - s.z) <= scaleTolerance, unit = Mathf.Abs(s.x - 1f) <= 1e-6f;
            if (!uniform || unit || s.x <= 0f || joints.Contains(t) || m.Nodes[i].Mesh >= 0 || animated.Contains(i)) continue;
            if (!targets.All(x => x != t && x.IsChildOf(t))) continue;
            float f = s.x;
            t.localScale = Vector3.one;
            int moved = 0;
            foreach (var d in t.GetComponentsInChildren<Transform>(true)) if (d != t) { d.localPosition *= f; moved++; }
            int poses = 0;
            var posedMeshes = new HashSet<Mesh>();
            foreach (var r in skinned)
            {
                if (!posedMeshes.Add(r.sharedMesh)) continue;
                var bp = r.sharedMesh.bindposes; bool any = false;
                for (int bi = 0; bi < bp.Length && bi < r.bones.Length; bi++)
                {
                    if (r.bones[bi] == null || !r.bones[bi].IsChildOf(t)) continue;
                    var b = bp[bi];
                    b.m00 *= f; b.m01 *= f; b.m02 *= f; b.m03 *= f; b.m10 *= f; b.m11 *= f; b.m12 *= f; b.m13 *= f; b.m20 *= f; b.m21 *= f; b.m22 *= f; b.m23 *= f;
                    bp[bi] = b; any = true; poses++;
                }
                if (any) r.sharedMesh.bindposes = bp;
            }
            var rigid = new HashSet<Mesh>();
            foreach (var mf in t.GetComponentsInChildren<MeshFilter>(true))
            {
                if (mf.sharedMesh == null || !rigid.Add(mf.sharedMesh)) continue;
                var v = mf.sharedMesh.vertices; for (int k = 0; k < v.Length; k++) v[k] *= f; mf.sharedMesh.vertices = v; mf.sharedMesh.RecalculateBounds();
            }
            int curves = 0;
            foreach (var clip in rig.Clips)
                foreach (var b in AnimationUtility.GetCurveBindings(clip))
                {
                    if (!b.propertyName.StartsWith("m_LocalPosition", StringComparison.Ordinal)) continue;
                    if (!(AnimationUtility.GetAnimatedObject(rig.Root, b) is Transform bound) || !bound.IsChildOf(t) || bound == t) continue;
                    var c = AnimationUtility.GetEditorCurve(clip, b); var keys = c.keys;
                    for (int k = 0; k < keys.Length; k++) { keys[k].value *= f; keys[k].inTangent *= f; keys[k].outTangent *= f; }
                    c.keys = keys; AnimationUtility.SetEditorCurve(clip, b, c); curves++;
                }
            // THE NODE ITSELF GOES (2026-10-28, the acceptance row's second run): the FBX route has no such transform, and the SDK's
            // skeleton counts every transform under the root as a bone - the ReconDrone's pose stream held 89 bones on this route
            // against 88 on the FBX route with the folded 'RootNode' still in the chain. Its children move up to its parent at its
            // place, world transforms kept (the wrapper's own translation and rotation compose into theirs, as the dropped empty's
            // did into the armature on the FBX route), the clips' curve paths lose its segment, and the node is destroyed.
            string wrapperPath = AnimationUtility.CalculateTransformPath(t, rig.Root.transform);
            var parent = t.parent; int place = t.GetSiblingIndex();
            var children = new List<Transform>(); for (int c = 0; c < t.childCount; c++) children.Add(t.GetChild(c));
            // Reparenting keeps the current pose; animation must also carry the wrapper's static TR into each
            // direct child's local curves. Descendants retain their local frame. The scale was folded above.
            foreach (var child in children)
            {
                string childPath = AnimationUtility.CalculateTransformPath(child, rig.Root.transform);
                foreach (var clip in rig.Clips)
                {
                    ComposeWrapperCurves(clip, childPath, "m_LocalPosition", 3, child.localPosition,
                        v => t.localPosition + t.localRotation * (Vector3)v);
                    ComposeWrapperCurves(clip, childPath, "m_LocalRotation", 4,
                        new Vector4(child.localRotation.x, child.localRotation.y, child.localRotation.z, child.localRotation.w),
                        v => { var q = t.localRotation * new Quaternion(v.x, v.y, v.z, v.w); return new Vector4(q.x, q.y, q.z, q.w); });
                }
                child.SetParent(parent, true); child.SetSiblingIndex(place++);
            }
            // A glTF skin's optional skeleton root need not be a joint, so it can name the removed wrapper.
            // Keep a live common ancestor of the skin's bones in the new hierarchy.
            foreach (var renderer in skinned.Where(r => r.rootBone == t))
            {
                var bones = renderer.bones.Where(b => b != null).ToArray();
                var common = bones.FirstOrDefault() ?? parent;
                while (common != null && !bones.All(b => b == common || b.IsChildOf(common))) common = common.parent;
                renderer.rootBone = common ?? parent;
            }
            string parentPath = AnimationUtility.CalculateTransformPath(parent, rig.Root.transform);
            string prefix = parentPath.Length == 0 ? "" : parentPath + "/";
            int repathed = 0;
            foreach (var clip in rig.Clips)
                foreach (var b in AnimationUtility.GetCurveBindings(clip))
                {
                    if (!b.path.StartsWith(wrapperPath + "/", StringComparison.Ordinal)) continue;
                    var c = AnimationUtility.GetEditorCurve(clip, b);
                    AnimationUtility.SetEditorCurve(clip, b, null);
                    var moved2 = b; moved2.path = prefix + b.path.Substring(wrapperPath.Length + 1);
                    AnimationUtility.SetEditorCurve(clip, moved2, c); repathed++;
                }
            string wrapperName = t.name; UnityEngine.Object.DestroyImmediate(t.gameObject); rig.Nodes[i] = null;
            lines.Add(FormattableString.Invariant($"the wrapper '{wrapperName}' at uniform scale {f:0.####} folded into the rig and removed: {moved} node translation(s), {poses} bind pose(s), {rigid.Count} rigid mesh(es), {curves} position curve(s), {children.Count} child(ren) up to its place, {repathed} curve path(s)"));
        }
        return lines;
    }

    // HafModelRig emits complete position/quaternion component groups with linear keys. A static TR is an
    // affine map of those components, so transforming their union of key times preserves subframe interpolation.
    static void ComposeWrapperCurves(AnimationClip clip, string path, string property, int components,
        Vector4 fallback, Func<Vector4, Vector4> transform)
    {
        string[] axes = { ".x", ".y", ".z", ".w" };
        var bindings = Enumerable.Range(0, components).Select(k => EditorCurveBinding.FloatCurve(path, typeof(Transform), property + axes[k])).ToArray();
        var curves = bindings.Select(b => AnimationUtility.GetEditorCurve(clip, b)).ToArray();
        var times = curves.Where(c => c != null).SelectMany(c => c.keys.Select(k => k.time)).Distinct().OrderBy(t => t).ToArray();
        if (times.Length == 0) return;
        var keys = Enumerable.Range(0, components).Select(_ => new Keyframe[times.Length]).ToArray();
        for (int i = 0; i < times.Length; i++)
        {
            var v = fallback;
            for (int k = 0; k < components; k++) if (curves[k] != null) v[k] = curves[k].Evaluate(times[i]);
            v = transform(v);
            for (int k = 0; k < components; k++) keys[k][i] = new Keyframe(times[i], v[k]);
        }
        for (int k = 0; k < components; k++)
        {
            for (int i = 0; i < times.Length; i++)
            {
                var key = keys[k][i];
                key.inTangent = i > 0 ? (key.value - keys[k][i - 1].value) / Mathf.Max(1e-6f, times[i] - times[i - 1]) : 0f;
                key.outTangent = i + 1 < times.Length ? (keys[k][i + 1].value - key.value) / Mathf.Max(1e-6f, times[i + 1] - times[i]) : 0f;
                keys[k][i] = key;
            }
            AnimationUtility.SetEditorCurve(clip, bindings[k], new AnimationCurve(keys[k]));
        }
    }

    // Longest axis of the FBX's combined mesh bounds (native scale), so we can compute the Scale Factor that hits `size`.
    static float MeasureLongestAxis(GameObject go)
    {
        if (go == null) return 0f;
        Bounds? b = null;
        foreach (var smr in go.GetComponentsInChildren<SkinnedMeshRenderer>())
            if (smr.sharedMesh != null) b = b == null ? smr.sharedMesh.bounds : Encapsulate(b.Value, smr.sharedMesh.bounds);
        foreach (var mf in go.GetComponentsInChildren<MeshFilter>())
            if (mf.sharedMesh != null) b = b == null ? mf.sharedMesh.bounds : Encapsulate(b.Value, mf.sharedMesh.bounds);
        if (b == null) return 0f;
        var s = b.Value.size;
        return Mathf.Max(s.x, Mathf.Max(s.y, s.z));
    }
    static Bounds Encapsulate(Bounds a, Bounds add) { a.Encapsulate(add); return a; }

    static Type FindAmpType(string fullName) =>
        AppDomain.CurrentDomain.GetAssemblies().SelectMany(SafeTypes).FirstOrDefault(t => t.FullName == fullName);

    // Emit a static, textured, INSPECTABLE prefab (<name>_Preview) from the baked FBX mesh + the atlas skin. Purely a
    // modeling aid for Unity's preview window + judging the decimated vertex count — it is NOT in the registry, so the
    // runtime never touches it. Uses the same mesh that gets injected, so its vert count is the real one; logs it so you
    // can see the effect of 'Reduce to ~tris' and cut further.
    // The _PreviewMesh asset paths, index 0 keeping the historical un-numbered name (existing single-SMR bakes and
    // their loaders stay valid): <name>_PreviewMesh.asset, <name>_PreviewMesh1.asset, … Shared by the persist below
    // and LoadPreviewSubstitutes so the two ends can never disagree on naming.
    internal static string PreviewMeshPath(string resDir, string name, int i) =>
        resDir + "/" + name + (i == 0 ? "_PreviewMesh.asset" : "_PreviewMesh" + i + ".asset");

    // MULTI-SMR SLICE loader (2026-08-19): every persisted atlas-remapped clone, in bake order. Used by BOTH preview
    // windows (Factory LoadPreview + Lab fit preview) — one loader, so a naming change can't strand one of them
    // (the pattern-copy lesson). Empty list = single-material bake (no substitution needed).
    internal static List<Mesh> LoadPreviewSubstitutes(string name)
    {
        var list = new List<Mesh>();
        string resDir = "Assets/FactorySource/" + name;
        for (int i = 0; i < 32; i++)
        {
            var m = AssetDatabase.LoadAssetAtPath<Mesh>(PreviewMeshPath(resDir, name, i));
            if (m == null) { if (i == 0) continue; break; }   // index 0 may be absent while 1+ exist only transiently; past 0, a gap ends the set
            list.Add(m);
        }
        return list;
    }

    static float[] FlattenPositions(Vector3[] vertices)
    {
        var positions = new float[3 * vertices.Length];
        for (int i = 0; i < vertices.Length; i++)
        {
            positions[3 * i] = vertices[i].x;
            positions[3 * i + 1] = vertices[i].y;
            positions[3 * i + 2] = vertices[i].z;
        }
        return positions;
    }

    internal static GameObject LoadStaticSource(string path, NormalsMode normals, float smoothing)
    {
        var source = AssetDatabase.LoadAssetAtPath<GameObject>(path);
        if (source == null || !(AssetImporter.GetAtPath(path) is ModelImporter importer)) return source;

        var wantNormals = normals == NormalsMode.Recalculate ? ModelImporterNormals.Calculate : ModelImporterNormals.Import;
        // The gap pass uses the first face as the authored surface. Polygon optimization can move a Lab copy
        // ahead of that face. Preserve source polygon order on extracted models that actually have reverses.
        bool preserveOrder = importer.optimizeMeshPolygons && source.GetComponentsInChildren<MeshFilter>().Any(filter =>
        {
            var mesh = filter.sharedMesh;
            return mesh != null && CoincidentTwinGap.FindCopies(FlattenPositions(mesh.vertices), mesh.triangles).Any();
        });
        if (importer.importNormals != wantNormals || Mathf.Abs(importer.normalSmoothingAngle - smoothing) > 0.5f ||
            importer.weldVertices || importer.importTangents != ModelImporterTangents.None || preserveOrder)
        {
            importer.importNormals = wantNormals;
            importer.normalSmoothingAngle = smoothing;
            importer.weldVertices = false;   // keep the converter's UV seams
            importer.importTangents = ModelImporterTangents.None;   // runtime ignores normal maps
            if (preserveOrder) importer.optimizeMeshPolygons = false;
            importer.SaveAndReimport();
            source = AssetDatabase.LoadAssetAtPath<GameObject>(path);
        }
        return source;
    }

    internal static int FixStaticWinding(Mesh mesh)
    {
        var vertices = mesh.vertices;
        var triangles = mesh.triangles;
        var copies = CoincidentTwinGap.FindCopies(FlattenPositions(vertices), triangles).ToList();
        var flipped = new bool[triangles.Length / 3];
        int nextCopy = 0, count = 0;
        for (int triangle = 0; triangle < flipped.Length; triangle++)
        {
            int i = 3 * triangle;
            bool flip;
            if (nextCopy < copies.Count && copies[nextCopy].Copy == triangle)
            {
                // A reversed copy follows the winding repair of the face it belongs to.
                flip = flipped[copies[nextCopy].Face];
                nextCopy++;
            }
            else
            {
                var a = vertices[triangles[i]];
                var b = vertices[triangles[i + 1]];
                var c = vertices[triangles[i + 2]];
                flip = Vector3.Dot(Vector3.Cross(b - a, c - a), a + b + c) < 0f;
            }
            if (!flip) continue;
            (triangles[i + 1], triangles[i + 2]) = (triangles[i + 2], triangles[i + 1]);
            flipped[triangle] = true;
            count++;
        }
        mesh.SetTriangles(triangles, 0);
        return count;
    }

    // Normals over the faces that meet at a vertex - also where the atlas fold wrote that vertex twice, once for each
    // repeat of the picture (AtlasFoldRules). `seamOf`: per vertex, the first render index at its logical vertex. Unity
    // averages per index, so the two corners would each get the normal of their own faces and a smooth surface a
    // crease along every tile edge of its picture (and the Double-sided back shell, moved along the normal, a gap).
    // The corners are joined for the calculation and get its one normal. PartCoincidentTwins updates the seam
    // map when it moves copies away from their original faces.
    // The joining is StaticBakeSteps' (run by the unit suite); here only the engine's calculation around it.
    internal static void RecalculateNormalsAcrossSeams(Mesh mesh, IList<int> seamOf)
    {
        int[] first = StaticBakeSteps.SeamFirsts(mesh.vertices, seamOf);
        if (first == null || mesh.subMeshCount != 1) { mesh.RecalculateNormals(); return; }
        var tris = mesh.triangles;
        mesh.normals = StaticBakeSteps.NormalsAcrossSeams(tris, first, joined =>
        {
            mesh.SetTriangles(joined, 0, calculateBounds: false);
            try
            {
                mesh.RecalculateNormals();
                return mesh.normals;
            }
            finally
            {
                mesh.SetTriangles(tris, 0, calculateBounds: false);
            }
        });
    }

    /// <summary>Move coincident reversed copies off their original faces. Copies sharing a logical vertex move
    /// together across atlas seams when their facing directions agree. The seam map follows the parted geometry.</summary>
    internal static bool PartCoincidentTwins(Mesh mesh, string name, List<int> seamOf = null)
    {
        if (mesh.subMeshCount != 1 || mesh.GetTopology(0) != MeshTopology.Triangles) return false;
        var t = mesh.triangles;
        if (t.Length == 0) return false;
        int vertexCount = mesh.vertexCount;
        var res = CoincidentTwinGap.ApplyAcrossSeams(FlattenPositions(mesh.vertices), t, seamOf);
        if (res.Pairs == 0) return false;
        string line = CoincidentTwinGap.Summary(res);
        if (!res.Changed)
        {
            Debug.Log($"[Factory] {name} coincident twins: {line}");
            return false;
        }
        int add = res.AddedFrom.Length;
        if (add > 0 && mesh.GetVertexAttributes().Any(attr => attr.attribute != VertexAttribute.Position &&
            attr.attribute != VertexAttribute.Normal && (attr.attribute != VertexAttribute.TexCoord0 || attr.dimension != 2)))
        {
            Debug.LogWarning($"[Factory] {name} coincident twins: left reversed triangles in place because splitting vertices would lose mesh attributes.");
            return false;
        }
        var nv = new Vector3[vertexCount + add];
        for (int i = 0; i < nv.Length; i++) nv[i] = new Vector3(res.Positions[3 * i], res.Positions[3 * i + 1], res.Positions[3 * i + 2]);
        if (add == 0) mesh.vertices = nv;
        else
        {
            var n = mesh.normals; var uv = mesh.uv; bool hasN = n.Length == vertexCount, hasUV = uv.Length == vertexCount;
            var nn = new Vector3[hasN ? nv.Length : 0]; var nu = new Vector2[hasUV ? nv.Length : 0];
            if (hasN) Array.Copy(n, nn, vertexCount);
            if (hasUV) Array.Copy(uv, nu, vertexCount);
            for (int i = 0; i < add; i++)
            {
                if (hasN) nn[vertexCount + i] = n[res.AddedFrom[i]];
                if (hasUV) nu[vertexCount + i] = uv[res.AddedFrom[i]];
            }
            mesh.Clear(); mesh.indexFormat = UnityEngine.Rendering.IndexFormat.UInt32;
            mesh.SetVertices(nv); if (hasN) mesh.SetNormals(nn); if (hasUV) mesh.SetUVs(0, nu); mesh.SetTriangles(res.Triangles, 0);
        }
        if (res.SeamOf != null)
        {
            seamOf.Clear();
            seamOf.AddRange(res.SeamOf);
        }
        Debug.Log($"[Factory] {name} coincident twins: {line}");
        return true;
    }

    // THE PREVIEW MATERIALS OF A UNIT CUT AS THE GAME DOES (PreviewRules.GameAlphaCut, 2026-12-26): the game draws
    // nothing of a unit's pixel whose atlas alpha is under one half. The Standard materials a bake saves for the editor
    // (<name>_PreviewMat of an animated bake; <name>_Mat and the full-size pictures' materials of a static one) were
    // opaque and ignored that alpha, so a kept glass or leaf card showed solid in every preview and was gone in game.
    // Standard's cutout mode is the same rule: clip(alpha - _Cutoff). The Factory's flag twin copies it (FlagPreview.shader).
    // <name>_Mat lies in Resources and so in the mod's bundle; the plugin loads no material from it. A bake that is not a
    // unit's (BakeConfig.opaquePreview: a district, a prop, a projectile - other shaders in game) keeps the opaque material.
    /// <summary>Puts the game's alpha cut on a Standard material: cutout at PreviewRules.GameAlphaCut, depth written.</summary>
    internal static void CutAsTheGame(Material mat)
    {
        mat.SetFloat("_Mode", 1f);
        mat.SetOverrideTag("RenderType", "TransparentCutout");
        mat.SetInt("_SrcBlend", (int)UnityEngine.Rendering.BlendMode.One);
        mat.SetInt("_DstBlend", (int)UnityEngine.Rendering.BlendMode.Zero);
        mat.SetInt("_ZWrite", 1);
        mat.SetFloat("_Cutoff", PreviewRules.GameAlphaCut);
        mat.EnableKeyword("_ALPHATEST_ON");
        mat.renderQueue = (int)UnityEngine.Rendering.RenderQueue.AlphaTest;
    }

    static void GeneratePreviewPrefab(string name, string resDir, string fbxRel, Texture2D atlas, Vector3 rotationEuler, List<Mesh> overrideMeshes = null)
    {
        try
        {
            // multi-material bake hands us the already-remapped, single-submesh meshes (ONE PER SKINNED RENDERER —
            // the multi-SMR slice) so the preview shows all parts with the right UVs; otherwise load the largest
            // mesh from the FBX (the body). The inspectable prefab displays the largest clone; ALL clones persist.
            Mesh mesh;
            // Sweep the whole numbered set FIRST, on EVERY animated bake: a re-bake with fewer renderers must not leave
            // stale clones that could vertex-match a future mesh by accident, and a re-bake on the single-material route
            // (no clones of its own) must not leave the previous multi-material bake's set for both preview loaders to
            // substitute against - that paired old geometry with the new atlas, or reported UNMATCHED and advised a
            // re-bake that did not clear it (follow-up from the review of #248, 2026-11-05).
            for (int i = 0; i < 32; i++) AssetDatabase.DeleteAsset(PreviewMeshPath(resDir, name, i));
            if (overrideMeshes != null && overrideMeshes.Count > 0)
            {
                // Persist every clone. A runtime clone can't be referenced
                // by the saved prefab -> it becomes the _PreviewMesh asset; a mesh that is an asset ALREADY (the GLB route's rig meshes
                // under anim/, a folder the next bake of either route empties first) is COPIED into one, so the preview never points
                // into that folder - a bake failing midway left the preview with missing meshes (review of #193)
                var persisted = new List<Mesh>(); int copied = 0;
                for (int i = 0; i < overrideMeshes.Count; i++)
                {
                    var m = overrideMeshes[i];
                    if (AssetDatabase.Contains(m)) { var copy = UnityEngine.Object.Instantiate(m); copy.name = m.name; m = copy; copied++; }
                    AssetDatabase.CreateAsset(m, PreviewMeshPath(resDir, name, i)); persisted.Add(m);
                }
                AssetDatabase.SaveAssets();
                if (persisted.Count > 1 || copied > 0) Debug.Log($"[Factory] {name}: persisted {persisted.Count} atlas-remapped preview meshes (one per skinned renderer{(copied > 0 ? $"; {copied} copied from rig assets" : "")})");
                mesh = persisted.OrderByDescending(m => m.vertexCount).First();
            }
            else mesh = AssetDatabase.LoadAllAssetsAtPath(fbxRel).OfType<Mesh>().OrderByDescending(m => m.vertexCount).FirstOrDefault();
            if (mesh == null) { Debug.LogWarning("[Factory] preview: no mesh found in " + fbxRel); return; }
            var mat = new Material(Shader.Find("Standard")) { name = name + "_PreviewMat", mainTexture = atlas };
            mat.SetFloat("_Glossiness", 0f); mat.SetFloat("_Metallic", 0f);   // matte (Standard defaults to 0.5 smoothness -> glossy on dark textures, e.g. tyres)
            CutAsTheGame(mat);
            string matPath = resDir + "/" + name + "_PreviewMat.mat";
            AssetDatabase.DeleteAsset(matPath); AssetDatabase.CreateAsset(mat, matPath);
            // Mesh on a CHILD: the registry Rotation offset, then a fixed 180° world-X flip so the preview lands upright
            // (the offset alone flattens the model but upside-down). Preview-only — the game orients animated units via the pawn.
            var root = new GameObject(name + "_Preview");
            var child = new GameObject("Mesh");
            child.transform.SetParent(root.transform);
            child.transform.localRotation = Quaternion.Euler(0f, 90f, 0f) * Quaternion.Euler(180f, 0f, 0f) * Quaternion.Euler(rotationEuler);
            child.AddComponent<MeshFilter>().sharedMesh = mesh;
            // ONE MATERIAL PER SUBMESH: Unity renders only as many submeshes as the renderer has materials, so a
            // multi-material mesh (the drone keeps 75 slots) with a single material previewed as just submesh 0 —
            // one propeller blade. Repeat the atlas material across every slot so the whole model shows.
            var mr = child.AddComponent<MeshRenderer>();
            var mats = new Material[Mathf.Max(1, mesh.subMeshCount)];
            for (int i = 0; i < mats.Length; i++) mats[i] = mat;
            mr.sharedMaterials = mats;
            string prefabPath = resDir + "/" + name + "_Preview.prefab";
            AssetDatabase.DeleteAsset(prefabPath);
            PrefabUtility.SaveAsPrefabAsset(root, prefabPath);
            UnityEngine.Object.DestroyImmediate(root);
            Debug.Log($"[Factory] {name} preview prefab -> {prefabPath}  (STATIC, textured, NOT injected). " +
                $"Mesh = {mesh.vertexCount} verts / {mesh.triangles.Length / 3} tris — select it to inspect; " +
                "lower 'Reduce to ~tris' + re-bake to cut further.");
        }
        catch (OperationCanceledException) { throw; }   // a bake-test cancel passes through every wrapper (review of 610711c)
        catch (Exception e) { Debug.LogWarning("[Factory] preview prefab: " + e.Message); }
    }

    // ---- SURFACE-MAP ATLASES (v1, the temple arc — docs/Wonder-Spike.md) --------------------------------------------
    // The albedo often isn't where a PBR model keeps its beauty (the temple's wall albedo is pure white; the marble is
    // 879 KB of normal map). Pack the source's normal/roughness sheets with the SAME rects as the albedo atlas, so the
    // remapped UVs index them for free. v1 source: a "Textures/" folder next to the model file holding
    // "<Material>_Normal.png" / "<Material>_Roughness.png" (the Sketchfab original-format layout); materials without a
    // file keep the neutral fill. Outputs (Assets/Resources/):
    //   <name>_NormalAtlas   — standard-RGB tangent normals, DXT5 (the game's district shader; encoding empirical)
    //   <name>_RoughAtlas    — roughness, DXT1
    //   <name>_NormalAtlasPrev — DXT5nm-swizzled copy (x->A, y->G) for the STANDARD-shader editor preview material
    static void BuildSurfaceAtlases(string name, BakeConfig cfg, List<Material> matList, Rect[] rects, int w, int h)
    {
        try
        {
            if (rects == null || matList == null || w <= 0 || h <= 0) return;
            string texDir = SurfaceMapDir(cfg);
            if (!Directory.Exists(texDir)) { Debug.Log($"[Factory] {name}: no Textures/ folder next to the model — surface atlases skipped."); return; }

            // Avoid two full-size mipmapped textures when the source only has albedos or unrelated maps.
            var stems = matList.Take(rects.Length).Select(SurfaceMapStem).ToArray();
            if (!stems.Any(stem => File.Exists(Path.Combine(texDir, stem + SurfaceNormalSuffix))))
            {
                Debug.Log($"[Factory] {name}: Textures/ has no matching *_Normal.png — surface atlases skipped.");
                return;
            }

            var normal = FilledTex(w, h, new Color32(128, 128, 255, 255));   // flat tangent normal
            var rough = FilledTex(w, h, new Color32(140, 140, 140, 255));    // matte
            int found = 0;
            for (int i = 0; i < stems.Length; i++)
            {
                if (BlitFileIntoRect(Path.Combine(texDir, stems[i] + SurfaceNormalSuffix), normal, rects[i])) found++;
                BlitFileIntoRect(Path.Combine(texDir, stems[i] + SurfaceRoughSuffix), rough, rects[i]);
            }
            if (found == 0)
            {
                Debug.Log($"[Factory] {name}: Textures/ has no readable *_Normal.png — surface atlases skipped.");
                UnityEngine.Object.DestroyImmediate(normal); UnityEngine.Object.DestroyImmediate(rough);
                return;
            }

            // RELIEF CALIBRATION baked into the data (user-verified: full-strength read as chaos on dense maps, ~1/3
            // reads as believable stone): every pixel lerped toward flat by the same factor, so the PREVIEW (scale 1)
            // and the GAME (no scale knob on its shader) show the identical calmed relief — WYSIWYG by construction.
            const float ReliefStrength = 0.35f;
            {
                var np = normal.GetPixels32();
                for (int i = 0; i < np.Length; i++)
                {
                    np[i].r = (byte)(128 + (np[i].r - 128) * ReliefStrength);
                    np[i].g = (byte)(128 + (np[i].g - 128) * ReliefStrength);
                    np[i].b = (byte)(255 + (np[i].b - 255) * ReliefStrength);
                }
                normal.SetPixels32(np);
            }

            // GROUND-TRUTH DUMP (debug): the packed normal sheet as a plain PNG, pre-compression — inspectable in any
            // image viewer and statistically analyzable, bypassing the Inspector's preview cache entirely.
            try
            {
                string dbgDir = "Assets/FactorySource/" + name;
                if (Directory.Exists(dbgDir))
                    File.WriteAllBytes(Path.Combine(dbgDir, name + "_dbg_normalatlas.png"), normal.EncodeToPNG());
            }
            catch { }

            // preview swizzle FIRST (needs the raw pixels): Unity Standard's desktop UnpackNormal reads DXT5nm (x=A, y=G).
            // GREEN INVERTED (A/B-convicted in the preview): the source maps are DirectX-Y (green down); un-flipped they
            // lit every bump as a dent — the exact "corrupt" look from the in-game incident, reproduced and cured here.
            var raw = normal.GetPixels32();
            var prev = new Texture2D(w, h, TextureFormat.RGBA32, true) { name = name + "_NormalAtlasPrev" };
            var sw = new Color32[raw.Length];
            for (int i = 0; i < raw.Length; i++) sw[i] = new Color32(255, (byte)(255 - raw[i].g), 255, raw[i].r);
            prev.SetPixels32(sw); prev.Apply(true);
            EditorUtility.CompressTexture(prev, TextureFormat.DXT5, TextureCompressionQuality.Normal);

            normal.Apply(true); EditorUtility.CompressTexture(normal, TextureFormat.DXT5, TextureCompressionQuality.Normal);
            rough.Apply(true); EditorUtility.CompressTexture(rough, TextureFormat.DXT1, TextureCompressionQuality.Normal);
            foreach (var pair in new[] { (tex: normal, sfx: "_NormalAtlas"), (tex: rough, sfx: "_RoughAtlas"), (tex: prev, sfx: "_NormalAtlasPrev") })
            {
                string p = "Assets/Resources/" + name + pair.sfx + ".asset";
                AssetDatabase.DeleteAsset(p);
                pair.tex.name = name + pair.sfx;
                AssetDatabase.CreateAsset(pair.tex, p);
            }
            Debug.Log($"[Factory] {name}: surface atlases packed ({found}/{matList.Count} materials had maps) -> _NormalAtlas / _RoughAtlas (+ preview swizzle)");
        }
        catch (OperationCanceledException) { throw; }   // a bake-test cancel passes through every wrapper (review of 610711c)
        catch (Exception e) { Debug.LogWarning("[Factory] surface atlases: " + e.Message); }
    }

    static Texture2D FilledTex(int w, int h, Color32 c)
    {
        var t = new Texture2D(w, h, TextureFormat.RGBA32, true);
        var px = new Color32[w * h]; for (int i = 0; i < px.Length; i++) px[i] = c;
        t.SetPixels32(px);
        return t;
    }

    // Load a PNG (any size, readable via LoadImage) and AREA-AVERAGE it into the atlas rect (normalized).
    // A single bilinear tap per destination pixel ALIASES high-frequency content into rainbow static (the temple's
    // dense normal maps, measured) — each destination pixel must average its whole source box, like a mip chain would.
    // Where a material's normal and roughness maps are looked for: read by BuildSurfaceAtlases, and by the albedo packing,
    // which gives a material that has such a map a cell of its own (its maps are blitted into its rect).
    const string SurfaceNormalSuffix = "_Normal.png", SurfaceRoughSuffix = "_Roughness.png";
    static string SurfaceMapDir(BakeConfig cfg) => Path.Combine(Path.GetDirectoryName(cfg.modelFile ?? "") ?? "", "Textures");
    static string SurfaceMapStem(Material material) => System.Text.RegularExpressions.Regex.Replace(material != null ? material.name : "", @"^mat\d+_", "");
    static bool HasSurfaceMaps(BakeConfig cfg, Material material)
    {
        try
        {
            string dir = SurfaceMapDir(cfg), stem = SurfaceMapStem(material);
            return Directory.Exists(dir) && (File.Exists(Path.Combine(dir, stem + SurfaceNormalSuffix)) || File.Exists(Path.Combine(dir, stem + SurfaceRoughSuffix)));
        }
        catch { return false; }   // no model file to look beside: BuildSurfaceAtlases stops on the same path
    }

    static bool BlitFileIntoRect(string file, Texture2D atlas, Rect r)
    {
        if (!File.Exists(file)) return false;
        var src = new Texture2D(2, 2, TextureFormat.RGBA32, false);
        if (!src.LoadImage(File.ReadAllBytes(file))) { UnityEngine.Object.DestroyImmediate(src); return false; }
        int x0 = Mathf.RoundToInt(r.x * atlas.width), y0 = Mathf.RoundToInt(r.y * atlas.height);
        int rw = Mathf.Max(1, Mathf.RoundToInt(r.width * atlas.width)), rh = Mathf.Max(1, Mathf.RoundToInt(r.height * atlas.height));
        var sp = src.GetPixels32();
        int sw2 = src.width, sh2 = src.height;
        var dst = new Color32[rw * rh];
        for (int y = 0; y < rh; y++)
        {
            int sy0 = y * sh2 / rh, sy1 = Mathf.Max(sy0 + 1, (y + 1) * sh2 / rh);
            for (int x = 0; x < rw; x++)
            {
                int sx0 = x * sw2 / rw, sx1 = Mathf.Max(sx0 + 1, (x + 1) * sw2 / rw);
                long rSum = 0, gSum = 0, bSum = 0, aSum = 0; int n = 0;
                for (int sy = sy0; sy < sy1; sy++)
                    for (int sx = sx0; sx < sx1; sx++)
                    { var c = sp[sy * sw2 + sx]; rSum += c.r; gSum += c.g; bSum += c.b; aSum += c.a; n++; }
                dst[y * rw + x] = new Color32((byte)(rSum / n), (byte)(gSum / n), (byte)(bSum / n), (byte)(aSum / n));
            }
        }
        atlas.SetPixels32(x0, y0, rw, rh, dst);
        UnityEngine.Object.DestroyImmediate(src);
        return true;
    }

    // Blender: slim a rigged/animated model into a decimated FBX that keeps its armature + one clip (Tools/rig_anim.py).
    // `rotation` (degrees; x = pitch/stand-up, y = heading, z = roll) is baked INTO THE RIG — the game orients animated
    // units by the rig, so a rig that round-trips lying down (the Combine soldier) can only be fixed here, at bake time.
    // `convertRig` is the EXPLICIT pipeline switch: true routes through the raw-rig conversion (rest-normalize, rename,
    // scale fold, clean-unit export) — it used to be inferred from rotation != 0, which made Rotation a landmine.
    static string LastRigAnimError = "";   // the last RIGANIM ERROR line — so failure summaries can name the real cause

    // NOTE (2026-08-07): Position offset deliberately does NOT pass through here. It briefly did (argv[15]/[16],
    // the heli-centering arc) — and DOUBLE-APPLIED: the runtime plugin has always added the registry `position` to
    // the pawn each frame (UniversalInject ApplyPositionOffset — pawn frame, z = world-up), so baking it too made
    // every animated model carry the offset twice (the helicopter flew at exactly 2x its dialed height). The runtime
    // mechanism is the keeper: correct frame (turns with the unit), true game units, and no re-bake to nudge.
    /// <summary>rig_anim's argv[9] from the recipe: "move=&lt;clip&gt;[;after=&lt;clip&gt;...]" when state-driven, "" otherwise - one
    /// shared rest, one clip per role.</summary>
    internal static string RigAnimStateRoles(BakeConfig cfg)
    {
        if (!cfg.animStateDriven) return "";
        string stateRoles = "move=" + (cfg.animClipMove ?? "").Trim();
        if (!string.IsNullOrWhiteSpace(cfg.animClipAfter)) stateRoles += ";after=" + cfg.animClipAfter.Trim();
        if (!string.IsNullOrWhiteSpace(cfg.animClipAttack)) stateRoles += ";attack=" + cfg.animClipAttack.Trim();
        if (!string.IsNullOrWhiteSpace(cfg.animClipCombat)) stateRoles += ";combat=" + cfg.animClipCombat.Trim();
        if (!string.IsNullOrWhiteSpace(cfg.animClipPreMove)) stateRoles += ";premove=" + cfg.animClipPreMove.Trim();
        if (!string.IsNullOrWhiteSpace(cfg.animClipIdle)) stateRoles += ";idle=" + cfg.animClipIdle.Trim();
        if (!string.IsNullOrWhiteSpace(cfg.animClipIdleAlt)) stateRoles += ";idlealt=" + cfg.animClipIdleAlt.Trim();
        if (!string.IsNullOrWhiteSpace(cfg.animClipIdleAlt2)) stateRoles += ";idlealt2=" + cfg.animClipIdleAlt2.Trim();
        return stateRoles;
    }

    /// <summary>rig_anim.py's argv[2..14] as the Factory hands them to both routes (step (g)): the slim block's and the Bake
    /// Tests row's one source, so the row judges the port on the arguments a bake would use. `albedoOut` is "" when no
    /// albedo is to be written (the 'Keep texture' case).</summary>
    internal static string[] RigAnimArgv(BakeConfig cfg, int targetTris, string albedoOut, bool keepMaterials)
    {
        var inv = System.Globalization.CultureInfo.InvariantCulture;   // never the OS locale — a Dutch comma-decimal would corrupt the arg
        string rotArg = string.Format(inv, "{0:0.###},{1:0.###},{2:0.###}", cfg.rotationEuler.x, cfg.rotationEuler.y, cfg.rotationEuler.z);
        return BlenderRigAnimInProcess.Argv(targetTris, cfg.animateBones ?? "", cfg.animClip ?? "", albedoOut ?? "", keepMaterials, rotArg, cfg.convertRig, RigAnimStateRoles(cfg),
                                            cfg.autoGroundWheels, cfg.socketBones ?? "", cfg.keepTranslations, cfg.staticParts ?? "", cfg.localNodeAnim);
    }

    /// <summary>The GLB route's oracle (step (g)): Blender runs Tools/rig_anim_glb.py - rig_anim.py's own source cut before
    /// its FBX export, then the one glTF export the rig_anim drill's dump runs - on `src` with the script's argv[2..14] into
    /// `outGlb`. Written when the file is there, Blender exited 0 and the export said so.</summary>
    internal static BakerRules.DeployBlenderRun RunRigAnimGlbViaBlender(string src, string outGlb, string[] argv)
    {
        var run = new BakerRules.DeployBlenderRun();
        string script = HafPackageContext.ToolPath("rig_anim_glb.py"), rig = HafPackageContext.ToolPath("rig_anim.py");
        if (!File.Exists(script)) { run.Error = "rig slim: Tools/rig_anim_glb.py not found."; return run; }
        if (!File.Exists(rig)) { run.Error = "rig slim: Tools/rig_anim.py not found."; return run; }
        if (rig.IndexOf('"') >= 0 || src.IndexOf('"') >= 0 || outGlb.IndexOf('"') >= 0 || argv.Any(a => a.IndexOf('"') >= 0)) { run.Error = "rig slim: an argument contains a quote."; return run; }
        using (var p = new System.Diagnostics.Process())
        {
            p.StartInfo.FileName = FindBlender();
            p.StartInfo.Arguments = $"{BakerRules.BlenderScript(script)} -- \"{rig}\" \"{src}\" \"{outGlb}\" " + string.Join(" ", argv.Select(a => "\"" + a + "\""));
            p.StartInfo.UseShellExecute = false; p.StartInfo.CreateNoWindow = true;
            p.StartInfo.RedirectStandardOutput = true; p.StartInfo.RedirectStandardError = true;
            try { if (File.Exists(outGlb)) File.Delete(outGlb); } catch { }
            p.Start();
            bool exited = RunBounded(p, 600000, out run.Stdout, out run.Stderr, out bool pipesDrained);
            run.Completed = exited && pipesDrained;
            if (!exited) { run.Error = "rig slim: Blender timed out (10 min)."; return run; }
            run.ExitCode = p.ExitCode;
            if (!pipesDrained) { run.Error = "rig slim: Blender's output pipes did not finish draining."; return run; }
            run.Written = File.Exists(outGlb) && run.ExitCode == 0 && run.Stdout.Contains("RIGANIM glb wrote ");
            if (!run.Written) run.Error = "rig slim FAILED in Blender (exit " + run.ExitCode + "; " + (run.Stdout.Split('\n').Select(l => l.Trim()).LastOrDefault(l => l.StartsWith("RIGANIM ERROR", StringComparison.Ordinal)) ?? "no RIGANIM ERROR line - see the Console for the traceback") + ").";
            return run;
        }
    }

    static bool RigAnimViaBlender(string src, string outFbx, int targetTris, string bonePrefixes, string clipName, string albedoOut, bool keepMaterials, Vector3 rotation, bool convertRig, string stateRoles = "", bool autoGround = false, string socketBones = "", bool keepTranslations = false, string staticParts = "", bool localNodeAnim = false)
    {
        string proj = Directory.GetParent(Application.dataPath).FullName;
        string script = HafPackageContext.ToolPath("rig_anim.py");
        if (!File.Exists(script)) { Debug.LogError("[Factory] bundled rig_anim.py missing: " + script); return false; }
        string blender = FindBlender();
        var inv = System.Globalization.CultureInfo.InvariantCulture;   // never the OS locale — a Dutch comma-decimal would corrupt the arg
        string rotArg = string.Format(inv, "{0:0.###},{1:0.###},{2:0.###}", rotation.x, rotation.y, rotation.z);
        string args = $"{BakerRules.BlenderScript(script)} -- \"{src}\" \"{outFbx}\" {Mathf.Max(0, targetTris)} \"{bonePrefixes ?? ""}\" \"{clipName ?? ""}\" \"{albedoOut ?? ""}\" {(keepMaterials ? "1" : "0")} \"{rotArg}\" {(convertRig ? "1" : "0")} \"{stateRoles ?? ""}\" {(autoGround ? "1" : "0")} \"{socketBones ?? ""}\" {(keepTranslations ? "1" : "0")} \"{staticParts ?? ""}\" {(localNodeAnim ? "1" : "0")}";   // argv[10]: auto-ground; argv[11]: donor sockets; argv[12]: keep translations; argv[13]: static (weightless) parts; argv[14]: local-delta node animation
        var psi = new System.Diagnostics.ProcessStartInfo(blender, args)
        { UseShellExecute = false, RedirectStandardOutput = true, RedirectStandardError = true, CreateNoWindow = true };
        try
        {
            if (File.Exists(outFbx)) File.Delete(outFbx);
            using (var p = System.Diagnostics.Process.Start(psi))
            {
                if (!RunBounded(p, ProcTimeoutMs, out string o, out string e))
                { Debug.LogError($"[Factory] a bake sub-process timed out (~{ProcTimeoutMs / 1000}s) and was killed (stuck process or over-heavy model)."); return false; }
                if (!string.IsNullOrWhiteSpace(o)) Debug.Log("[rig_anim] " + o.Trim());
                if (!string.IsNullOrWhiteSpace(e)) Debug.LogWarning("[rig_anim] " + e.Trim());
                // The script's own warnings (the bone-index wall, a grounding that lifted the model a quarter of its
                // height) rode inside the info-level dump above, i.e. nowhere anyone reads — raise each one.
                foreach (string w in (o ?? "").Split('\n').Where(l => l.Contains("RIGANIM WARN")))
                    Debug.LogWarning("[Factory] " + w.Trim());
                if (p.ExitCode != 0 || !File.Exists(outFbx))
                {
                    // Surface the ACTUAL reason in the error itself — the RIGANIM ERROR line was buried in the
                    // info-level [rig_anim] dump while the error said only "no FBX" (a socket-bone mismatch
                    // looked like "is the model rigged?").
                    LastRigAnimError = o?.Split('\n').LastOrDefault(l => l.Contains("RIGANIM ERROR"))?.Trim()
                                     ?? o?.Split('\n').LastOrDefault(l => l.TrimStart().StartsWith("Error:"))?.Trim()
                                     ?? "";
                    // The FBX may EXIST with a non-zero exit (BakerRules.BlenderScript): the primary is written first and the
                    // role clips last, so a crash among the roles leaves the primary beside roles rig_anim cleared up front.
                    Debug.LogError("[Factory] rig_anim " + (File.Exists(outFbx) ? "FAILED after writing the primary FBX" : "produced no FBX") + " (exit " + p.ExitCode + ")." +
                        (LastRigAnimError.Length > 0 ? "\nREASON: " + LastRigAnimError : " See the [rig_anim] log above for Blender's output."));
                    return false;
                }
                LastRigAnimError = "";
                return true;
            }
        }
        catch (OperationCanceledException) { throw; }   // a bake-test cancel passes through every wrapper (review of 610711c)
        catch (Exception ex) { Debug.LogError("[Factory] could not run Blender rig_anim ('" + blender + "'): " + ex.Message); return false; }
    }

    static BakeResult BuildInner(BakeConfig cfg, out (string path, bool marked) extraction)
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
        string name = cfg.resourceName;
        float size = cfg.size > 0f ? cfg.size : 5f;
        float smoothing = cfg.smoothingAngle > 0f ? cfg.smoothingAngle : 20f;

        // STAGE TIMING (2026-09-13, "the last bake took a real long time"): the bake's cost lives in stages the
        // Editor.log never names (asset imports all read as milliseconds while the bake holds the editor for
        // minutes). Same medicine as the Vehicle Lab's `VEHICLE timing:` lines, which unmasked a 71-second
        // Blender op the same day: one console line per stage, every bake, so a slow bake names its whale.
        var lapWatch = System.Diagnostics.Stopwatch.StartNew();
        var lapTotal = System.Diagnostics.Stopwatch.StartNew();
        void Lap(string stage)
        {
            Debug.Log($"[Factory] {name} timing: {stage,-36} {lapWatch.Elapsed.TotalSeconds,6:0.0}s   (total {lapTotal.Elapsed.TotalSeconds:0.0}s)");
            lapWatch.Restart();
            TestPoll();   // a bake-test cancel point at every phase boundary
        }

        if (!AssetDatabase.IsValidFolder("Assets/Resources")) AssetDatabase.CreateFolder("Assets", "Resources");
        SweepAllOutputs(name);   // cross-path sweep: a previous ANIMATED bake's _Clips/_ClipsPoseData must not ship alongside
        // Bake INPUTS (OBJ / albedos / preview prefab) go OUTSIDE Resources, into Assets/FactorySource. Unity force-
        // includes EVERYTHING under a Resources folder in the build — even unreferenced source — which bloated the mod
        // bundle (416MB) AND shipped the raw extractable source of licensed assets (a Fab-license breach). The baked
        // OUTPUTS (_Skeleton/_Atlas/_ModelMesh/_Mat/_Model.prefab) stay in Resources ROOT: they're self-contained
        // (reference only each other, never the source) and MUST ship + load by GUID. FactorySource is not shipped.
        string sourceDir = "Assets/FactorySource/" + name;
        if (!AssetDatabase.IsValidFolder("Assets/FactorySource")) AssetDatabase.CreateFolder("Assets", "FactorySource");
        if (!AssetDatabase.IsValidFolder(sourceDir)) AssetDatabase.CreateFolder("Assets/FactorySource", name);
        string projRoot = Directory.GetParent(Application.dataPath).FullName;
        bool wantStrip = !string.IsNullOrWhiteSpace(cfg.stripParts);
        bool wantReduce = cfg.targetTris > 0;
        // The marked OBJ and its albedos use different material identities from the shared extraction.
        // Keep both sets of files so switching to an animated or untinted bake preserves hand edits.
        string flagDir = sourceDir + "/static-flags";
        bool noModelFile = string.IsNullOrEmpty(cfg.modelFile);
        string selectionPath = Path.Combine(projRoot, sourceDir, name + ".extract.last.txt");
        string flagStamp = Path.Combine(projRoot, flagDir, name + ".extract.args.txt");
        string sharedStamp = Path.Combine(projRoot, sourceDir, name + ".extract.args.txt");
        bool canTint = cfg.convertGrid <= 0 && !cfg.heightUV;
        // The Flag part is given materials of its own for either of two boxes: to take the owner's colour, or to be cut
        // out for a nation's flag. The tint itself stays the first box's alone (tintCells below).
        bool wantFlags = cfg.empireFlags || cfg.nationFlags;
        bool useMarked;
        bool sourceBanner = false;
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
        bool markFlags = useMarked && canTint;
        string resDir = useMarked ? flagDir : sourceDir;
        if (resDir == flagDir && !AssetDatabase.IsValidFolder(flagDir)) AssetDatabase.CreateFolder(sourceDir, "static-flags");
        string objPath = resDir + "/" + name + ".obj";
        string fsResDir = Path.Combine(projRoot, resDir);
        bool haveObj = File.Exists(Path.Combine(projRoot, objPath)) || File.Exists(Path.Combine(projRoot, resDir + "/" + name + ".fbx"));

        // STATIC EXTRACTION CACHE-BUSTERS (review #5 — mirror BuildAnimatedInner's slim busters). With 'Reuse
        // extracted' on, the block below was skipped whenever the OBJ merely EXISTED, so a changed SOURCE FILE, a
        // changed CONVERTER, or a changed CONVERT ARG (grid / strip / reduce / double-sided — all of which shape the
        // extracted OBJ) was silently ignored and a stale OBJ re-baked (the "rotation doesn't respond" trap). Re-
        // extract when any of them changed, exactly as the animated path does for its slim FBX.
        string cachedFull = File.Exists(Path.Combine(projRoot, objPath)) ? Path.Combine(projRoot, objPath)
                          : File.Exists(Path.Combine(projRoot, resDir + "/" + name + ".fbx")) ? Path.Combine(projRoot, resDir + "/" + name + ".fbx")
                          : null;
        System.DateTime cacheTime = cachedFull != null ? File.GetLastWriteTimeUtc(cachedFull) : System.DateTime.MinValue;
        // tool buster: glbconv (glb/gltf/blend) or prep_model.py (when strip/reduce runs) newer than the cached model
        string glbconvExe = HafPackageContext.ToolPath("glbconv", "glbconv.exe");
        string glbconvDll = HafPackageContext.ToolPath("glbconv", "glbconv.dll");
        string prepScript = HafPackageContext.ToolPath("prep_model.py");
        bool toolNewer = cachedFull != null &&
            ((File.Exists(glbconvExe) && File.GetLastWriteTimeUtc(glbconvExe) > cacheTime) ||
             (File.Exists(glbconvDll) && File.GetLastWriteTimeUtc(glbconvDll) > cacheTime) ||
             (File.Exists(prepScript) && File.GetLastWriteTimeUtc(prepScript) > cacheTime));
        if (toolNewer) Debug.Log($"[Factory] {name}: the converter/prep tool is newer than the extracted model — re-extracting (tool changed).");
        // source buster: the picked model file newer than the cached extract
        bool srcNewer = !string.IsNullOrEmpty(cfg.modelFile) && File.Exists(cfg.modelFile) && cachedFull != null &&
                        File.GetLastWriteTimeUtc(cfg.modelFile) > cacheTime;
        if (srcNewer) Debug.Log($"[Factory] {name}: the source model file is newer than the extracted model — re-extracting (source changed).");
        // settings-fingerprint buster: the extract-shaping args, stamped in a sidecar next to the OBJ (mirrors the
        // animated .args.txt). Also catches a SWITCH to a different source whose mtime isn't newer than the cache.
        var sinv = System.Globalization.CultureInfo.InvariantCulture;
        string extractArgsKey = string.Join("|",
            cfg.modelFile ?? "",
            cfg.convertGrid.ToString(sinv),
            (cfg.stripParts ?? "").Trim(),
            cfg.targetTris > 0 ? cfg.targetTris.ToString(sinv) : "0",
            cfg.doubleSided ? "1" : "0",    // double-sided halves the reduce target -> shapes the OBJ
            "v3",   // extractor-convention stamp: v3 = single Z-up frame + skinned bind-pose evaluation (2026-09-12)
            BlenderPrep.CacheRevision + (HafModelLoader.CanRead(cfg.modelFile) ? ":" + HafModelLoader.CacheRevision : "")   // C# prep and either reader invalidate reused extracts; the Python script's mtime cannot see them
                + (markFlags ? (wantFlags ? ":flags4" : ":banners4") : ""));   // 4: keep material groups even when the sole material is marked
        string extractArgsFull = useMarked ? flagStamp : sharedStamp;
        string[] extractStamp = File.Exists(extractArgsFull) ? File.ReadAllLines(extractArgsFull) : Array.Empty<string>();
        string cachedArgs = extractStamp.FirstOrDefault();
        var markedMaterials = new HashSet<int>();   // the flags' material indices, as the marking pass gave them
        var markedBanners = new HashSet<int>();     // the banners': stamped as "banner <index>" lines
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
        bool argsChanged = cachedFull != null && cachedArgs != extractArgsKey;
        using var preparedSource = new StaticPreparation(name);
        string staticDetailPath = null;
        if (argsChanged && !noModelFile) Debug.Log($"[Factory] {name}: an extract input or C# prep revision changed — re-extracting.");

        // --- 0) (re)import the model. Skipped only when "Reuse extracted files" is on, the files exist, AND none of
        //        the busters above fired — so manual OBJ/albedo edits survive a re-bake while a changed source/tool/
        //        arg still re-extracts. Always imports on the first bake, or whenever reuse is off. ---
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
        var staticDetail = DetailAsked(cfg) ? LoadDetailSource(staticDetailPath, name) : null;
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
        var src = LoadStaticSource(objPath, cfg.normals, smoothing);
        if (src == null) return Fail("no importable model at " + objPath);
        // --- MULTI-MATERIAL detection: gather the model's materials in submesh order. The game draws one atlas per
        // skeleton (a single _MainTex), so a model with >1 material must be packed into ONE atlas and its UVs remapped
        // into each material's sub-rect. A single-material model keeps the proven path below unchanged. ---
        var matList = new List<Material>();
        bool facesWithoutMaterial = false;   // such faces are mapped over the WHOLE atlas: they could not be told from a flag's by their cell (nation flags)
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
        var tintCells = matList.Select(m =>
            EmpireFlagGlb.IsBannerMaterial(m.name, markedBanners) ||
            (cfg.empireFlags && EmpireFlagGlb.IsFlagMaterial(m.name, markedMaterials))).ToArray();
        // NATION FLAGS: the cells of the Flag part's materials (never a banner's: a banner is the owner's colour, always).
        // Decided HERE, before the meshes are combined: a flag's vertices are carried into their cell un-pinned (below), and a
        // bake that then could not cut the flag out would ship it that way.
        var nationCells = matList.Select(m => cfg.nationFlags && canTint && !facesWithoutMaterial &&
            EmpireFlagGlb.IsFlagMaterial(m.name, markedMaterials) && !EmpireFlagGlb.IsBannerMaterial(m.name, markedBanners)).ToArray();
        bool anyNationCell = nationCells.Any(cell => cell);
        if (cfg.nationFlags && facesWithoutMaterial)
            Debug.LogWarning($"[Factory] {name} nation flag: the model has faces with no material, which are mapped over the whole atlas and cannot be told from the Flag part. The model is baked whole.");
        else if (cfg.nationFlags && !anyNationCell)
            Debug.LogWarning($"[Factory] {name} nation flag: " + (!canTint
                ? (cfg.convertGrid > 0 ? "Convert grid above 0 merges the materials" : "Height-based UVs replace the model's texture coordinates") + ", so the Flag part cannot be told from the body. The model is baked whole."
                : "the extracted model has no part marked Flag. Mark the flag as Flag in the Vehicle Lab, generate, and bake that .glb. The model is baked whole." +
                  (noModelFile ? " With the Model file field empty the bake reuses the last extraction, which may be older than this box: choose the model file again." : "")));
        bool packMaterials = matList.Count > 1 || tintCells.Any(tinted => tinted) || anyNationCell;
        bool[] nationOwnMapping = null;   // per material, set once the materials' texture runs are measured (tileSpans, below)
        Lap("extract + source import");
        Texture2D packedAtlas = null; Rect[] atlasRects = null;
        TexturePageRules.Plan pagePlan = null; Texture2D[] slotTextures = null;   // "Full-size pictures": null = one atlas, as ever
        bool[] flatSwatch = null;   // per matList index: albedo is a <=8px solid swatch (flat-colour material) — see the animated path's note
        TileSpan[] tileSpans = null;   // per matList index: the material's UV span and the repeats baked into its cell (tiled materials)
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
            foreach (string line in PreTileAlbedos(albs, tileSpans, flatSwatch, matList.Select(mm => mm != null ? mm.name : "?").ToArray())) Debug.Log($"[Factory] {name} tiled material {line}");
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

        // Read meshes STRAIGHT FROM THE IMPORTED ASSET — not an Instantiate'd copy. Unity has a known bug where a
        // DUPLICATED imported model returns scrambled UVs (Unity issuetracker: "broken UV mapping when the imported
        // model is duplicated"). Proven here: MeshDumper reads the asset directly and is UV-clean, while the bake's
        // Instantiate produced a mesh with the deck markings mapped onto the superstructure. Combine manually
        // (concatenate verts/UVs/normals, remap triangles) so every vertex keeps its own UV.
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
        var seamOf = new List<int>();   // per written vertex: the first one written for its source vertex (AtlasFoldRules.SeamOf)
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
        var mesh = new Mesh { name = name + "_ModelMesh", indexFormat = UnityEngine.Rendering.IndexFormat.UInt32 };
        mesh.SetVertices(cVerts);
        if (haveUV) mesh.SetUVs(0, cUV);
        if (haveNorm) mesh.SetNormals(cNorm);
        mesh.SetTriangles(cTris, 0);

        // --- 2) normalize: recenter, scale longest axis -> size, align longest -> Y (+ rotationEuler) ---
        mesh.RecalculateBounds();
        var bb = mesh.bounds; var dims = bb.size;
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

        // --- 3) position: box centred horizontally, keel -> z=0, then the configured offset (z = waterline) ---
        // ONE PLACEMENT DEFINITION FOR BOTH PATHS (2026-09-20, user: "switching between static and animated should
        // give the same result in both facing and offset"). rig_anim.py now places the animated rig the same way and
        // measures after ITS rotation fold, so this measures after the rotation too, on the same box. Step 2 already
        // centred the box BEFORE rotating, and for every axis-aligned rotation (0, +-90, 180) the rotated box still
        // has its centre on the origin — so this adds nothing for the entries people actually dial, and no existing
        // static bake moves. At an odd angle the two definitions genuinely differ, and the rotated box's own centre
        // is the one rig_anim can see, so that is the one both paths use.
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

        // --- 3.4) winding fix (optional): CAD/"sketch" meshes have inconsistent face winding, so the engine culls half
        // their faces and parts render invisible (e.g. a hovercraft skirt). Rewind primary faces OUTWARD, keeping each
        // authored twin opposite its own face. Measured from
        // the ORIGIN, which after step 3 sits BELOW the raised model — so "outward" points horizontally out for low
        // side-walls like the skirt (not downward, as a model-CENTRE reference wrongly would). This is the exact test
        // from the retired HovercraftModel builder (Dot(geoNormal, a+b+c) < 0 => flip). Lighter than double-sided (no
        // extra geometry); assumes a roughly convex hull (true for vehicles). Preferred for CAD hulls; use double-sided
        // for genuinely non-convex thin shells.
        if (cfg.windingFix)
        {
            int flipped = FixStaticWinding(mesh);
            if (cfg.doubleSided) RecalculateNormalsAcrossSeams(mesh, seamOf);   // the legacy back shell needs normals for its offset
            Debug.Log($"[Factory] {name} winding fix flipped {flipped}/{mesh.GetIndexCount(0) / 3} tris");
        }

        // --- 3.45) height-based UVs (optional): override the mesh UVs with U = position along the length (Y after align),
        // V = normalized height (Z). A vertical-gradient albedo then reads by HEIGHT regardless of the source/CAD UVs —
        // e.g. a black skirt low + grey hull high. The documented recipe (retired HovercraftModel builder).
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

        // --- 3.5) double-sided (optional): the engine culls backfaces, so single-sided / CAD "sketch" meshes whose faces
        // are wound inward render INVISIBLE in-game (e.g. a hovercraft skirt). Append a REVERSED copy of every triangle,
        // on duplicated verts with flipped normals, so every surface has a face on BOTH sides. Non-destructive; doubles
        // the triangle count. The back shell is nudged slightly inward so it isn't coincident with the front (coincident
        // faces make the game's alpha-to-coverage shader read ~50% transparent).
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

        // --- 4) atlas (multi-material: the packed atlas built above; single: pick the one extracted albedo) ---
        var atlas = packMaterials ? packedAtlas : BuildAtlas(resDir, name, cfg, staticDetail);
        atlas = ResizeAtlas(atlas, cfg.atlasMaxDim);
        // Tint the marked Banner cells and, when enabled, the marked Flag cells while the atlas is writable.
        if (wantFlags && markFlags && noModelFile &&
            (cachedArgs?.EndsWith(":banners4", StringComparison.Ordinal) == true ||
             cachedArgs?.EndsWith(":banners3", StringComparison.Ordinal) == true))
            Debug.LogWarning($"[Factory] {name} flags in the owner's colour: the extracted model was made with the box clear, so only its banners are marked. " +
                             "Choose the model file again and bake to tint the flags too.");
        Texture2D tintMask = (cfg.empireFlags || markedBanners.Count > 0) && atlas != null
            ? StaticFlagMask(atlas, name, cfg, AtlasOnly(atlasRects, pagePlan), AtlasOnly(tintCells, pagePlan)) : null;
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
        if (matList.Count > 1) BuildSurfaceAtlases(name, cfg, pagePlan == null ? matList : AtlasOnly(matList.ToArray(), pagePlan).ToList(), AtlasOnly(atlasRects, pagePlan), atlas.width, atlas.height);   // normal/roughness packed with the SAME rects (docs/Wonder-Spike.md)
        Lap("combine + transforms + atlas DXT/surface");

        // --- 5) Faceted shading: unweld so each triangle gets its own face normal ---
        if (cfg.normals == NormalsMode.Faceted)
        {
            var sv = mesh.vertices; var suv = mesh.uv; var st = mesh.triangles;
            bool hasUV = suv != null && suv.Length == sv.Length;
            var nv = new Vector3[st.Length]; var nuv = new Vector2[st.Length]; var nt = new int[st.Length];
            for (int i = 0; i < st.Length; i++) { nv[i] = sv[st[i]]; if (hasUV) nuv[i] = suv[st[i]]; nt[i] = i; }
            mesh.Clear(); mesh.indexFormat = UnityEngine.Rendering.IndexFormat.UInt32;
            mesh.vertices = nv; if (hasUV) mesh.uv = nuv; mesh.triangles = nt;
        }

        // --- 5.5) a reversed copy lying exactly on a face is moved a hair off it (CoincidentTwinGap: the game misdraws two
        // faces in one place - black and white triangles on a two-sided turret in game, 2026-12-04, while every Unity
        // preview was clean). May add vertices, so before the rig. Compute faceted normals on their original faces.
        // For a welded pair, defer rebuilding missing normals or normals after winding repair until the two sides
        // have separate vertices and their normals can no longer cancel on a shared corner.
        bool faceted = cfg.normals == NormalsMode.Faceted;
        if (faceted) mesh.RecalculateNormals();
        bool parted = PartCoincidentTwins(mesh, name, faceted ? null : seamOf);
        if (!faceted && ((cfg.windingFix && (!cfg.doubleSided || parted)) || !mesh.HasVertexAttribute(VertexAttribute.Normal)))
            RecalculateNormalsAcrossSeams(mesh, seamOf);
        Lap("coincident twins parted");

        // --- 6) rig + bake skeleton (the proven vehicle rig) ---
        var root  = new GameObject(name + "_Model");
        var dummy = new GameObject("Dummy_Root"); dummy.transform.SetParent(root.transform); dummy.transform.localPosition = Vector3.zero;
        var bone  = new GameObject("Base");       bone.transform.SetParent(dummy.transform);  bone.transform.localPosition = Vector3.zero;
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
        // NATION FLAGS: the Flag part leaves the body here - after the last step that moves or copies vertices, before
        // the body is split for the quad ceiling. The body keeps the name the plugin renames onto the donor's.
        NationFlagBake.Pieces flagPieces = null;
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
        // FULL-SIZE PICTURES: every slot's faces become draw pieces of their own, each cut for the quad ceiling as the
        // whole body is without the box. chunkSlot: per draw piece, the slot whose texture it shows.
        int[] chunkSlot = null; string pageRefusal = null;
        var chunks = pagePlan != null ? SplitTexturePages(mesh, name, pagePlan.Slots, cfg.multiMesh, out chunkSlot, out pageRefusal)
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
        int bodyChunks = chunks.Count;
        // PACK MESH FOR THE GAME (QuadPairing.cs): the body pieces, after the last step that cuts them and before they
        // become assets. The flag piece is added after it and is not packed: its twin for the nation's picture is cut
        // from the same faces, and the two stay as the cut made them.
        Dictionary<string, int[]> packedQuads = null;
        if (cfg.packMesh) { packedQuads = PackForGame(chunks, bodyChunks, name); Lap("pack mesh for the game"); }
        if (flagPieces != null) chunks.Add(flagPieces.Chunk);   // a draw piece like the overflow chunks: asset, renderer in the prefab, fragment in the game
        // Re-bake = clean slate: delete prior outputs so nothing is overwritten IN PLACE. In-place overwrite leaves Unity
        // serving a stale cached mesh/prefab to the skeleton bake below -> the shipped skeleton lags a bake behind and the
        // ship renders 90 deg off in-game even though the (force-reimported) preview looks right. Fresh assets == first bake.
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

        var mat = new Material(Shader.Find("Standard")) { name = name + "_Mat", mainTexture = atlas };
        mat.SetFloat("_Glossiness", 0f); mat.SetFloat("_Metallic", 0f);   // matte (Standard defaults to 0.5 smoothness -> glossy on dark textures, e.g. tyres)
        if (!cfg.opaquePreview) CutAsTheGame(mat);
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
        var slotMats = new List<Material> { mat };
        for (int slot = 1; pagePlan != null && slot < slotTextures.Length; slot++)
        {
            var slotMat = new Material(Shader.Find("Standard")) { name = TexturePageRules.MaterialName(name, slot), mainTexture = slotTextures[slot] };
            slotMat.SetFloat("_Glossiness", 0f); slotMat.SetFloat("_Metallic", 0f);
            if (!cfg.opaquePreview) CutAsTheGame(slotMat);
            AssetDatabase.CreateAsset(slotMat, "Assets/Resources/" + slotMat.name + ".mat");
            slotMats.Add(slotMat);
        }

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
        var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(skeletonPrefabPath);
        if (prefab == null && flagPieces != null) return Fail($"{name}: the prefab the skeleton is baked from did not import ({skeletonPrefabPath}).");
        Lap("mesh assets + prefab (imports)");

        var skelType = AppDomain.CurrentDomain.GetAssemblies().SelectMany(SafeTypes)
            .FirstOrDefault(t => t.FullName == "Amplitude.Mercury.Animation.Skeleton");
        if (skelType == null) return Fail("Amplitude Skeleton type not found");
        string skelPath = "Assets/Resources/" + name + "_Skeleton.asset";
        var skel = ScriptableObject.CreateInstance(skelType);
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

    // QUAD REPORT (2026-09-06, "how to see the quads after bake?"): the engine draws AT MOST 16,320 quads per baked
    // mesh — 255 sub-particles (an 8-bit descriptor field) x 64 primitives each, the 64 hardcoded in the pawn compute
    // shader — and the overrun is SILENT in-game: the mesh stores fully, the tail (whatever baked last: the galley's
    // masts and sails) simply never draws. Say the number right after the skeleton bake, where the dial that fixes it
    // (Reduce to ~tris) lives — so dialing to the limit needs no game launch, just this line after each Bake.
    const int EngineQuadCeiling = QuadEstimate.EngineQuadCeiling;   // 16,320 — per FRAGMENT; the multi-mesh split below gets this budget per chunk
    // QUIET flag for the in-editor test harness (2026-09-13, "the Budget tester is popping up for every
    // validation"): the bake-test fixtures deliberately bake over-ceiling and multi-fragment models, so an
    // interactive Tools ▸ HAF ▸ Bake Tests run raised a MODAL per fixture — the batch-mode guard only covers
    // the headless lane. The harness sets this around its sections; console warnings still log either way,
    // and a real user bake keeps its dialogs.
    internal static bool QuietDialogs;
    // Belt over the QuietDialogs braces (2026-09-13 round 3: a convgate bake mid-run — started before the
    // runner-level flag compiled — still popped the dialog): every test harness bakes under a "__"-prefixed
    // throwaway name (__feat_, __smoketest__, __convgate__, …), so the dialogs also key on the name itself —
    // immune to flag state, domain reloads, and future test rows nobody remembers to flag.
    static bool IsTestBakeName(string n) => n != null && n.StartsWith("__");
    const int MaxMeshChunks = 8;   // chunk letters A..H — far past any sane unit budget
    // QUAD-AWARE BUDGET (review P1, 2026-09-13): the SDK does NOT turn every two triangles into one quad — it
    // pairs only triangles SHARING AN EDGE, and every unpaired triangle costs a full quad. A Faceted bake
    // (unwelded: no shared indices at all) encodes quads == tris, so the old tris/2 budget could ship chunks up
    // to 2x over the ceiling; even the welded Bremen paired at 0.6 quads/tri, not 0.5. Chunks are budgeted on
    // ESTIMATED quads (greedy pairing in triangle order — the common quad triangulation emits its pair
    // adjacently) with headroom for estimator/SDK divergence, and the bake VERIFIES the SDK's real counts after
    // the skeleton bake, failing (E5-restored) rather than shipping an over-ceiling chunk.
    const int QuadBudget = 16000;   // 98% of the ceiling
    // The estimator and the BSP partition live in editor/QuadEstimate.cs (pure, unit-tested since 2026-09-14 —
    // the edge-hash story and the tris/2 trap are documented there). This forwarder keeps the baker's call sites.
    static int EstimateQuads(int[] tris, IList<int> cell) => QuadEstimate.EstimateQuads(tris, cell);
    // THE REFUSAL, with the mesh's own numbers (review of PR #322, round 3: the message quoted one ship's figure, "about
    // 127,000", with no unit, under a count of triangles - a reader took it for triangles). The estimate and the room are
    // in QUADS; the share to cut is what would bring the estimate down to that room, at least.
    static string OverFragmentsMessage(string name, int[] tris)
    {
        int n = tris.Length / 3;
        int quads = EstimateQuads(tris, Enumerable.Range(0, n).ToList());
        long room = (long)MaxMeshChunks * QuadBudget;
        double cut = quads > room ? 100.0 * (quads - room) / quads : 0.0;
        return $"{name}: {n:N0} tris, an estimated {quads:N0} quads, do not fit in {MaxMeshChunks} draw fragments of {QuadBudget:N0} " +
               $"estimated quads each ({room:N0} in all, less a few hundred that the cuts between the pieces cost). Lower 'Reduce to ~tris' " +
               (cut > 0 ? $"by at least {cut:0.0} %, and a little more, " : "a little ") + "or the Vehicle Lab dials first.";
    }

    // MULTI-MESH SPLIT (2026-09-13, the Bremen — 51,072 quads on a 16,320 ceiling): partition an over-ceiling mesh
    // into spatial chunks, each a standalone Mesh under the per-fragment budget (measured in ESTIMATED QUADS —
    // see EstimateQuads above; tris/2 was review P1's trap). Chunks of about equal estimated quads, each cut along
    // the longest axis where the two sides' quads balance (whole triangles in centroid order, deterministic;
    // QuadEstimate.PartitionByQuadBudget - until 2026-11-25 a halving at the median triangle), every vertex
    // attribute remapped per chunk. Chunk 0 keeps the plain _ModelMesh name (the body the donor fragment
    // renames onto); overflow chunks get _ModelMesh_B.. and draw through plugin-appended fragments.
    // Returns the input mesh alone when it already fits; null when even 8 chunks can't hold it.
    static List<Mesh> SplitForQuadCeiling(Mesh mesh, string name, string tag = "")   // tag: TexturePageRules.MeshTag of the slot whose faces these are
    {
        int[] tris = mesh.triangles;
        int total = tris.Length / 3;
        var result = new List<Mesh>();
        if (EstimateQuads(tris, Enumerable.Range(0, total).ToList()) <= EngineQuadCeiling) { result.Add(mesh); return result; }
        var v = mesh.vertices; var n = mesh.normals; var u = mesh.uv; var t4 = mesh.tangents;
        var bw = mesh.boneWeights; var bp = mesh.bindposes;
        bool hasN = n != null && n.Length == v.Length, hasU = u != null && u.Length == v.Length,
             hasT = t4 != null && t4.Length == v.Length, hasB = bw != null && bw.Length == v.Length;
        var cent = new float[total * 3];   // flat xyz centroids for the pure partition (QuadEstimate.cs)
        for (int i = 0; i < total; i++)
        {
            var c = (v[tris[i * 3]] + v[tris[i * 3 + 1]] + v[tris[i * 3 + 2]]) / 3f;
            cent[i * 3] = c.x; cent[i * 3 + 1] = c.y; cent[i * 3 + 2] = c.z;
        }
        var cells = QuadEstimate.PartitionByQuadBudget(tris, cent, QuadBudget, MaxMeshChunks);   // null = more than MaxMeshChunks chunks
        if (cells == null) return null;
        var sizes = new List<string>();
        for (int ci = 0; ci < cells.Count; ci++)
        {
            var cell = cells[ci];
            var map = new Dictionary<int, int>();
            var cv = new List<Vector3>(); var cn = new List<Vector3>(); var cu = new List<Vector2>();
            var ct4 = new List<Vector4>(); var cbw = new List<BoneWeight>();
            var ct = new List<int>(cell.Count * 3);
            foreach (int ti in cell)
                for (int k = 0; k < 3; k++)
                {
                    int oldIdx = tris[ti * 3 + k];
                    if (!map.TryGetValue(oldIdx, out int newIdx))
                    {
                        newIdx = cv.Count; map.Add(oldIdx, newIdx);
                        cv.Add(v[oldIdx]);
                        if (hasN) cn.Add(n[oldIdx]);
                        if (hasU) cu.Add(u[oldIdx]);
                        if (hasT) ct4.Add(t4[oldIdx]);
                        if (hasB) cbw.Add(bw[oldIdx]);
                    }
                    ct.Add(newIdx);
                }
            var m2 = new Mesh { name = name + "_ModelMesh" + tag + (ci == 0 ? "" : "_" + (char)('A' + ci)), indexFormat = UnityEngine.Rendering.IndexFormat.UInt32 };
            m2.SetVertices(cv);
            if (hasN) m2.SetNormals(cn);
            if (hasU) m2.SetUVs(0, cu);
            if (hasT) m2.SetTangents(ct4);
            if (hasB) m2.boneWeights = cbw.ToArray();
            if (bp != null && bp.Length > 0) m2.bindposes = bp;
            m2.SetTriangles(ct, 0);
            m2.RecalculateBounds();
            result.Add(m2);
            sizes.Add($"{m2.name.Substring(name.Length)}: {cell.Count:N0} tris (~{EstimateQuads(tris, cell):N0} quads)");
        }
        Debug.Log($"[Factory] {name}: {total:N0} tris exceed the {EngineQuadCeiling:N0}-quad per-fragment ceiling — split into " +
                  $"{result.Count} meshes ({string.Join(", ", sizes)}); the plugin draws each overflow chunk as its own fragment.");
        return result;
    }
    // The SDK's own quad count of every mesh of a baked skeleton, by mesh name (the Bake Tests' pack row reads it).
    internal static Dictionary<string, int> BakedQuadCounts(UnityEngine.Object skel)
    {
        var counts = new Dictionary<string, int>();
        foreach (var mesh in BakedMeshContents(skel))
            if (mesh.Value != null && FindFieldDeep(mesh.Value.GetType(), "quadCount")?.GetValue(mesh.Value) is int count)
                counts.Add(mesh.Key, count);
        return counts;
    }

    static Dictionary<string, object> BakedMeshContents(UnityEngine.Object skel)
    {
        var meshes = new Dictionary<string, object>();
        if (skel == null || !(FindFieldDeep(skel.GetType(), "skinnedMeshInfos")?.GetValue(skel) is System.Collections.IEnumerable smis)) return meshes;
        foreach (var smi in smis)
        {
            if (smi == null) continue;
            var smiT = smi.GetType();
            string mn = FindFieldDeep(smiT, "MeshName")?.GetValue(smi) as string;
            var fmc = FindFieldDeep(smiT, "FxMeshContent")?.GetValue(smi);
            if (mn == null || fmc == null) continue;
            // Ambiguous names cannot verify the intended piece.
            if (meshes.ContainsKey(mn)) meshes[mn] = null;
            else meshes.Add(mn, fmc);
        }
        return meshes;
    }

    // The topology guard relies on the SDK emitting the predicted indices. Equal counts can hide different pairs
    // and winding, so compare every quad index, including the cut marks for solo triangles.
    internal static string CheckPackedQuads(UnityEngine.Object skel, string name, Dictionary<string, int[]> predicted)
    {
        var meshes = BakedMeshContents(skel);
        var wrong = new List<string>();
        foreach (var kv in predicted)
        {
            if (!meshes.TryGetValue(kv.Key, out var mesh) || mesh == null)
            {
                wrong.Add($"'{kv.Key}' could not be identified in the baked skeleton");
                continue;
            }
            var type = mesh.GetType();
            int expected = kv.Value.Length / 4;
            if (!(FindFieldDeep(type, "quadCount")?.GetValue(mesh) is int sdk))
                wrong.Add($"'{kv.Key}': the SDK's quad count could not be read");
            else if (sdk != expected)
                wrong.Add($"'{kv.Key}': the SDK counts {sdk:N0} quads, {expected:N0} were predicted");
            else if (!(FindFieldDeep(type, "Quads")?.GetValue(mesh) is int[] indices) || !kv.Value.SequenceEqual(indices))
                wrong.Add($"'{kv.Key}': the SDK's quad indices could not be verified against the prediction");
        }
        if (wrong.Count == 0)
        {
            Debug.Log($"[Factory] {name} PACKED: the SDK's quad indices match the prediction on all {predicted.Count} examined piece(s).");
            return null;
        }
        return $"{name}: 'Pack mesh for the game' could not be verified - {string.Join("; ", wrong)}. The prediction is what says a packed piece draws the same triangles, " +
               "so the bake is refused and the previous bake restored. Untick 'Pack mesh for the game' and re-bake, and please report this with the model.";
    }

    // PACK MESH FOR THE GAME (2026-12-24; the Factory's checkbox, cfg.packMesh). The game's shared unit index buffer
    // stops at 16,777,216 indices and stores four per QUAD; QuadPairing.Pack merges the vertices that are exact copies
    // and orders the triangles so the SDK's pass pairs more of them - the same triangles, fewer quads. This is the
    // Unity half: the attributes of a piece flattened to floats for the pure kernel, and the piece rebuilt from its
    // answer. The pieces are the first `count` of `chunks`; a piece whose vertices changed is REPLACED in the list
    // (a new Mesh of the same name, built as SplitForQuadCeiling builds one), so call it before anything holds them.
    // Returns the quad indices the SDK is expected to write for each examined piece.
    // A piece is left alone when it is an imported asset (not this bake's to rebuild), has more than one sub-mesh, or
    // would still be over the draw ceiling: there the SDK clips the tail of the stored order, and a new order would
    // clip scattered unpaired triangles instead of "the parts baked last" that the warning names.
    internal static Dictionary<string, int[]> PackForGame(List<Mesh> chunks, int count, string name)
    {
        var predicted = new Dictionary<string, int[]>();
        long quads0 = 0, quads1 = 0, verts0 = 0, verts1 = 0, indices0 = 0, indices1 = 0;
        var lines = new List<string>();
        var sw = System.Diagnostics.Stopwatch.StartNew();
        for (int ci = 0; ci < count && ci < chunks.Count; ci++)
        {
            var m = chunks[ci];
            if (m == null) continue;
            string tag = m.name.StartsWith(name) ? m.name.Substring(name.Length) : m.name;
            if (AssetDatabase.Contains(m)) { lines.Add($"{tag}: left alone (an asset, not a mesh of this bake)"); continue; }
            if (m.subMeshCount != 1) { lines.Add($"{tag}: left alone ({m.subMeshCount} sub-meshes)"); continue; }
            int[] tris = m.triangles;
            var v = m.vertices; var n = m.normals; var u = m.uv; var t4 = m.tangents; var bw = m.boneWeights; var bp = m.bindposes;
            bool hasN = n != null && n.Length == v.Length, hasU = u != null && u.Length == v.Length,
                 hasT = t4 != null && t4.Length == v.Length, hasB = bw != null && bw.Length == v.Length;
            // the copies are merged only when EVERY attribute the mesh carries is compared: a mesh with a channel this
            // function does not copy (colours, a second UV set, blend shapes) keeps its vertices and only its order changes
            // (also a UV of more than two components, or more than four bone influences: `uv` and `boneWeights` read less)
            bool plain = m.blendShapeCount == 0 && !m.HasVertexAttribute(UnityEngine.Rendering.VertexAttribute.Color)
                && m.GetVertexAttributeDimension(UnityEngine.Rendering.VertexAttribute.TexCoord0) <= 2
                && m.GetVertexAttributeDimension(UnityEngine.Rendering.VertexAttribute.BlendWeight) <= 4
                && m.GetVertexAttributeDimension(UnityEngine.Rendering.VertexAttribute.BlendIndices) <= 4;
            for (var a = UnityEngine.Rendering.VertexAttribute.TexCoord1; plain && a <= UnityEngine.Rendering.VertexAttribute.TexCoord7; a++)
                if (m.HasVertexAttribute(a)) plain = false;
            float[] records = null; int stride = 3 + (hasN ? 3 : 0) + (hasU ? 2 : 0) + (hasT ? 4 : 0) + (hasB ? 8 : 0);
            if (plain)
            {
                records = new float[v.Length * stride];
                for (int i = 0, o = 0; i < v.Length; i++)
                {
                    records[o++] = v[i].x; records[o++] = v[i].y; records[o++] = v[i].z;
                    if (hasN) { records[o++] = n[i].x; records[o++] = n[i].y; records[o++] = n[i].z; }
                    if (hasU) { records[o++] = u[i].x; records[o++] = u[i].y; }
                    if (hasT) { records[o++] = t4[i].x; records[o++] = t4[i].y; records[o++] = t4[i].z; records[o++] = t4[i].w; }
                    if (hasB)
                    {
                        records[o++] = bw[i].weight0; records[o++] = bw[i].weight1; records[o++] = bw[i].weight2; records[o++] = bw[i].weight3;
                        records[o++] = bw[i].boneIndex0; records[o++] = bw[i].boneIndex1; records[o++] = bw[i].boneIndex2; records[o++] = bw[i].boneIndex3;
                    }
                }
            }
            var p = QuadPairing.Pack(v.Length, tris, records, stride);
            bool stillOver = p.Changed && p.QuadsAfter > EngineQuadCeiling;
            bool changed = p.Changed && !stillOver;
            quads0 += p.QuadsBefore; quads1 += changed ? p.QuadsAfter : p.QuadsBefore;
            verts0 += p.VerticesBefore; verts1 += changed ? p.VerticesAfter : p.VerticesBefore;
            indices0 += IndexCost(p.QuadsBefore); indices1 += IndexCost(changed ? p.QuadsAfter : p.QuadsBefore);
            string line = changed
                ? $"{tag}: {p.QuadsBefore:N0} -> {p.QuadsAfter:N0} quads" + (p.Kept != null ? $", {p.VerticesBefore:N0} -> {p.VerticesAfter:N0} verts" : "")
                : $"{tag}: left as it was ({p.QuadsBefore:N0} quads)";
            if (stillOver) line += $" (packed it would still be over the {EngineQuadCeiling:N0}-quad draw ceiling, at {p.QuadsAfter:N0}, and a new order would change which part is clipped)";
            if (!plain) line += " (vertices not merged: the mesh carries a channel this step does not copy)";
            if (p.Note != null) line += " (" + p.Note + ")";
            if (!p.Maximum) line += " (pairing stopped at its work budget)";
            lines.Add(line);
            predicted.Add(m.name, changed ? QuadPairing.GameQuadList(p.VerticesAfter, p.Triangles) : QuadPairing.GameQuadList(v.Length, tris));
            if (!changed) continue;
            if (p.Kept == null) m.SetTriangles(p.Triangles, 0, calculateBounds: false);
            else
            {
                int k = p.Kept.Length;
                var cv = new Vector3[k]; var cn = hasN ? new Vector3[k] : null; var cu = hasU ? new Vector2[k] : null;
                var ct4 = hasT ? new Vector4[k] : null; var cbw = hasB ? new BoneWeight[k] : null;
                for (int i = 0; i < k; i++)
                {
                    int o = p.Kept[i];
                    cv[i] = v[o];
                    if (hasN) cn[i] = n[o];
                    if (hasU) cu[i] = u[o];
                    if (hasT) ct4[i] = t4[o];
                    if (hasB) cbw[i] = bw[o];
                }
                var m2 = new Mesh { name = m.name, indexFormat = UnityEngine.Rendering.IndexFormat.UInt32 };
                m2.SetVertices(cv);
                if (hasN) m2.SetNormals(cn);
                if (hasU) m2.SetUVs(0, cu);
                if (hasT) m2.SetTangents(ct4);
                if (hasB) m2.boneWeights = cbw;
                if (bp != null && bp.Length > 0) m2.bindposes = bp;
                m2.SetTriangles(p.Triangles, 0);
                m2.RecalculateBounds();
                chunks[ci] = m2;
                UnityEngine.Object.DestroyImmediate(m);
            }
        }
        double saved = quads0 > 0 ? 100.0 * (quads0 - quads1) / quads0 : 0.0;
        Debug.Log($"[Factory] {name}: packed for the game in {sw.Elapsed.TotalSeconds:0.0} s - {quads0:N0} -> {quads1:N0} quads ({saved:0.0} % fewer, " +
                  $"{indices0 - indices1:N0} indices of the game's shared 16,777,216), {verts0:N0} -> {verts1:N0} vertices. {string.Join("; ", lines)}.");
        return predicted;
    }
    // what a mesh of `quads` quads takes of the game's index buffer: four indices a quad, and the game pads every mesh
    // to a whole number of 64 quads (FxMeshContent.FillIndexBufferContentFromQuad) - so a piece's saving shows in steps of 256
    static long IndexCost(int quads) => (quads + 63L) / 64 * 64 * 4;
    // GetField does NOT see a base class's private fields — skinnedMeshInfos lives on Skeleton's BASE type
    // (MeshCollection), so the flat lookup returned null and the first version of this report silently did
    // nothing through an entire evening of over-ceiling bakes. Walk the hierarchy, and fail LOUDLY.
    static FieldInfo FindFieldDeep(Type t, string fieldName)
    {
        for (; t != null; t = t.BaseType)
        {
            var f = t.GetField(fieldName, BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly);
            if (f != null) return f;
        }
        return null;
    }
    // Returns how many meshes MEASURED over the ceiling (0 when all fit or when nothing could be verified —
    // read failures stay warn-only, matching this report's original advisory role).
    // WHERE THE ANIMATED SPLIT'S PREFAB LIVES. In Assets/Resources ON PURPOSE: OutputSuffixes carries
    // "_Split.prefab", and the E5 backup/restore only looks in Resources — a prefab under FactorySource would be
    // deleted before the fallible split/skeleton steps and never come back (PR #71 review P2).
    internal static string SplitPrefabPath(string name) => "Assets/Resources/" + name + "_Split.prefab";

    static int ReportBakedQuads(Type skelType, UnityEngine.Object skel, string name)
    {
        try
        {
            var smisF = FindFieldDeep(skelType, "skinnedMeshInfos");
            if (!(smisF?.GetValue(skel) is System.Collections.IEnumerable smis))
            {
                Debug.LogWarning($"[Factory] {name}: quad report could not read skinnedMeshInfos on {skelType.FullName} — the {EngineQuadCeiling:N0}-quad ceiling was NOT verified this bake.");
                return 0;
            }
            var over = new List<string>();
            int meshCount = 0; long totalQuads = 0;
            foreach (var smi in smis)
            {
                var smiT = smi.GetType();
                string mn = FindFieldDeep(smiT, "MeshName")?.GetValue(smi) as string ?? "?";
                var fmc = FindFieldDeep(smiT, "FxMeshContent")?.GetValue(smi);
                if (fmc == null) { Debug.LogWarning($"[Factory] {name}: quad report found no FxMeshContent on '{mn}' — that mesh was NOT verified."); continue; }
                var fmcT = fmc.GetType();
                int qc = (int)(FindFieldDeep(fmcT, "quadCount")?.GetValue(fmc) ?? 0);
                int vc = (int)(FindFieldDeep(fmcT, "vertexCount")?.GetValue(fmc) ?? 0);
                if (qc == 0) { Debug.LogWarning($"[Factory] {name}: quad report read 0 quads on '{mn}' (field missing or empty mesh) — NOT verified."); continue; }
                meshCount++; totalQuads += qc;
                if (qc > EngineQuadCeiling)
                {
                    Debug.LogWarning($"[Factory] {name} BAKED MESH '{mn}': {qc:N0} quads / {vc:N0} verts — OVER the engine's {EngineQuadCeiling:N0}-quad draw ceiling by {qc - EngineQuadCeiling:N0}: that geometry will SILENTLY NOT RENDER in-game (the last-baked parts vanish first). Lower 'Reduce to ~tris' until this says 'fits'.");
                    over.Add($"'{mn}': {qc:N0} quads ({qc - EngineQuadCeiling:N0} over)");
                }
                else
                    Debug.Log($"[Factory] {name} BAKED MESH '{mn}': {qc:N0} quads / {vc:N0} verts — fits the engine's {EngineQuadCeiling:N0}-quad draw ceiling ({EngineQuadCeiling - qc:N0} to spare).");
            }
            // MULTI-FRAGMENT BUDGET WARNING (2026-09-13, user request): the split makes every chunk say "fits",
            // which silences the very signal that used to say "this unit is heavy". A unit past the normal
            // one-fragment budget still costs that many times the draw work of a vanilla-sized unit — say so,
            // loudly, every bake, so shipping a multi-fragment unit stays a conscious, informed choice.
            if (meshCount > 1 && totalQuads > EngineQuadCeiling)
            {
                double factor = (double)totalQuads / EngineQuadCeiling;
                Debug.LogWarning($"[Factory] {name} MULTI-FRAGMENT UNIT: {totalQuads:N0} quads across {meshCount} fragments — " +
                                 $"{factor:0.0}x the engine's normal {EngineQuadCeiling:N0}-quad per-unit budget. It renders fully, " +
                                 "but costs that many times the draw work of a vanilla-sized unit; reduce further if the frame rate matters.");
                if (!Application.isBatchMode && !QuietDialogs && !IsTestBakeName(name))
                    EditorUtility.DisplayDialog("Multi-fragment unit — heavy draw budget",
                        $"{name}: {totalQuads:N0} quads across {meshCount} draw fragments — {factor:0.0}× the engine's normal " +
                        $"{EngineQuadCeiling:N0}-quad per-unit budget.\n\nThe whole model renders (that's what the Multi-fragment " +
                        "split checkbox is for), but every fragment is a separate draw pass: this unit costs roughly " +
                        $"{factor:0.0}× the render work of a vanilla-sized one. If the map will carry many of these, " +
                        "reduce harder in the Vehicle Lab dials or 'Reduce to ~tris'.",
                        "Understood");
            }
            // A DIALOG, not just a console line (user request 2026-09-06): the in-game failure is SILENT — a
            // console warning scrolled past is how the galley shipped without masts through five bakes. The bake
            // still succeeds (the asset is valid; only the overflow won't draw), so this informs rather than
            // aborts. Skipped in batch mode so automated bake tests never block on a modal.
            if (over.Count > 0 && !Application.isBatchMode && !QuietDialogs && !IsTestBakeName(name))
                EditorUtility.DisplayDialog("Mesh over the engine's draw ceiling",
                    $"{name}: the baked mesh exceeds the engine's per-mesh draw ceiling of {EngineQuadCeiling:N0} quads " +
                    "(255 sub-particles × 64 primitives).\n\n" + string.Join("\n", over) +
                    "\n\nThe overflow will SILENTLY not render in-game — the last-baked parts (masts, rigging…) vanish " +
                    "first, with no error anywhere. Lower 'Reduce to ~tris' and re-bake until the console line says 'fits'.",
                    "Understood");
            return over.Count;
        }
        catch (Exception qex) { Debug.LogWarning("[Factory] quad report: " + qex.Message); return 0; }
    }

    // A readable albedo for one material, for multi-material atlas packing. Prefer the extracted png on disk whose name
    // matches the material's texture (so hand-edits still flow in); else copy the imported texture; else a grey tile.
    static Texture2D LoadReadableAlbedo(string fsDir, Material mat, bool identifyAlbedo, bool texturePages, out string png, out string albedoId)
    {
        albedoId = null;
        string texName = mat != null && mat.mainTexture != null ? mat.mainTexture.name : (mat != null ? mat.name : null);
        png = null;
        if (Directory.Exists(fsDir) && !string.IsNullOrEmpty(texName))
        {
            // Match png/jpg/jpeg (decodable by Texture2D.LoadImage) plus .tga — glbconv's solid-colour swatches, which
            // LoadAlbedoFile decodes itself. Before that decoder existed a flat material fell through to mainTexture,
            // which a flat (untextured) material doesn't HAVE, and landed on the grey tile — colour lost silently.
            var pngs = Directory.GetFiles(fsDir)
                .Where(p => { var e = Path.GetExtension(p).ToLowerInvariant(); return e == ".png" || e == ".jpg" || e == ".jpeg" || e == ".tga"; })
                .Where(p => { var f = Path.GetFileNameWithoutExtension(p).ToLowerInvariant(); return !f.Contains("backup") && !f.Contains("orig"); })
                .OrderBy(p => Path.GetExtension(p).ToLowerInvariant() == ".tga" ? 1 : 0)   // on an ambiguous Contains match, a real texture outranks a swatch
                .ToArray();
            png = pngs.FirstOrDefault(p => Path.GetFileNameWithoutExtension(p).Equals(texName, StringComparison.OrdinalIgnoreCase))
               ?? pngs.FirstOrDefault(p => Path.GetFileNameWithoutExtension(p).IndexOf(texName, StringComparison.OrdinalIgnoreCase) >= 0)
               ?? pngs.FirstOrDefault(p => texName.IndexOf(Path.GetFileNameWithoutExtension(p), StringComparison.OrdinalIgnoreCase) >= 0);
        }
        if (png != null && File.Exists(png))
        {
            var t = LoadAlbedoFile(png, texName ?? Path.GetFileNameWithoutExtension(png), identifyAlbedo, out albedoId);
            Debug.Log($"[Factory]   material '{(mat != null ? mat.name : "?")}' -> albedo {Path.GetFileName(png)}");
            return t;
        }
        if (mat != null && mat.mainTexture is Texture2D mt)
        {
            // Embedded albedos have no extracted bytes. Use the source texture's identity within this bake.
            if (identifyAlbedo && texturePages)
                albedoId = "unity-texture:" + mt.GetInstanceID().ToString(System.Globalization.CultureInfo.InvariantCulture);
            Debug.Log($"[Factory]   material '{mat.name}' -> imported texture '{mt.name}'");
            return ReadableCopy(mt);
        }
        Debug.LogWarning($"[Factory]   material '{(mat != null ? mat.name : "?")}' has no albedo -> grey tile");
        var g = new Texture2D(64, 64, TextureFormat.RGBA32, false) { name = texName ?? "grey" };
        var gpx = new Color[64 * 64]; for (int i = 0; i < gpx.Length; i++) gpx[i] = new Color(0.62f, 0.64f, 0.67f, 1f);
        g.SetPixels(gpx); g.Apply();
        return g;
    }

    /// <summary>With the atlas keeping alpha: every texel outside the packed cells made opaque (BakerRules.InsideCells: the
    /// gaps were alpha 0, and mip levels blurred them into the cells - the SchnellBoat drawn see-through in game).</summary>
    static void OpaqueGaps(Color32[] apx, int width, int height, Rect[] rects)
    {
        if (rects == null) return;
        var inside = BakerRules.InsideCells(width, height, rects.Distinct().Select(r => new double[] { r.x, r.y, r.width, r.height }).ToList());
        int made = 0;
        for (int i = 0; i < apx.Length && i < inside.Length; i++) if (!inside[i] && apx[i].a < 255) { apx[i].a = 255; made++; }
        if (made > 0) Debug.Log($"[Factory] atlas gaps made opaque: {made:N0} texels ({100.0 * made / apx.Length:0.#}% of the atlas) - only the materials' own transparency is kept");
    }

    // ---- FULL-SIZE PICTURES (TexturePageRules.cs, 2026-12-19) ----
    // Which materials get a texture of their own, or null: one atlas, as without the box (the log says why).
    // A picture can leave the atlas when nothing reads it by its cell (ownCell: a flat colour, a shaded image, a tinted
    // or nation flag cell, a material with surface maps) and its material does not tile.
    static TexturePageRules.Plan PlanTexturePages(string name, BakeConfig cfg, bool canShareCells, Texture2D[] albs, IReadOnlyList<string> albedoIds, bool[] ownCell, TileSpan[] spans, bool[] nationCells)
    {
        string log = $"[Factory] {name} full-size pictures";
        if (!canShareCells || albedoIds == null || ownCell == null)
        {
            Debug.LogWarning($"{log}: " + (cfg.heightUV ? "Height-based UVs replace the model's texture coordinates" : albs.Length < 2 ? "the model has one material, which fills its atlas already"
                : "the model has faces with no material, which are mapped over the whole atlas") + ". One atlas, as without the box.");
            return null;
        }
        int n = albs.Length;
        var keys = new string[n]; var side = new int[n];
        for (int i = 0; i < n; i++)
        {
            if (albs[i] == null) continue;
            var span = spans[i];
            bool tiles = span.RU != 1 || span.RV != 1 || span.TiledU || span.TiledV;
            side[i] = Mathf.Max(albs[i].width, albs[i].height);
            keys[i] = tiles ? null : AtlasCellRules.CellShareKey(ownCell[i], albedoIds[i], albs[i].width, albs[i].height, 1, 1);
        }
        var plan = TexturePageRules.PlanPages(keys, side, nationCells: nationCells);
        if (plan.Slots < 2)
        {
            Debug.Log($"{log}: " + (plan.Atlas ? $"no picture of {TexturePageRules.MinPictureSide} px or more can leave the atlas while preserving its required cells and primary fragment"
                : "every material uses the one picture, which fills the atlas already") + ". One atlas, as without the box.");
            return null;
        }
        if (plan.Refused > 0)
            Debug.LogWarning($"{log}: {plan.Refused} more picture(s) of {TexturePageRules.MinPictureSide} px or more stay in the atlas - a model gets at most {TexturePageRules.MaxPages} textures of its own, the largest pictures first.");
        return plan;
    }

    // Packs the atlas of the materials that keep a cell and readies every other slot's picture: one rect per material,
    // as PackCells gives - an atlas cell, or the unit square of the material's slot. slotTextures[0] is the atlas, or
    // the first picture when no material needs one (it then takes the atlas's place and name).
    static Rect[] PackTexturePages(TexturePageRules.Plan plan, ref Texture2D packedAtlas, Texture2D[] albs, IReadOnlyList<string> albedoIds, bool[] ownCell, TileSpan[] spans, int maxDim,
        string name, string[] labels, bool srcHasAlpha, BakeConfig cfg, bool[] shaded, out Texture2D[] slotTextures)
    {
        int n = albs.Length;
        var rects = new Rect[n];
        slotTextures = new Texture2D[plan.Slots];
        if (plan.Atlas)
        {
            var inAtlas = Enumerable.Range(0, n).Where(i => !plan.WholeTexture[i]).ToArray();
            var cells = PackCells(packedAtlas, inAtlas.Select(i => albs[i]).ToArray(), inAtlas.Select(i => albedoIds[i]).ToArray(), inAtlas.Select(i => ownCell[i]).ToArray(),
                inAtlas.Select(i => spans[i]).ToArray(), maxDim, name, inAtlas.Select(i => labels[i]).ToArray());
            if (cells != null)
            {
                for (int k = 0; k < inAtlas.Length; k++) rects[inAtlas[k]] = cells[k];
                FinishPackedAlbedo(packedAtlas, cells, srcHasAlpha, cfg, shaded != null ? inAtlas.Select(i => shaded[i]).ToArray() : null);
            }
            else foreach (int i in inAtlas) rects[i] = new Rect(0, 0, 1, 1);   // as the UV remap reads a missing rect
            slotTextures[0] = packedAtlas;
        }
        for (int slot = plan.Atlas ? 1 : 0; slot < plan.Slots; slot++)
        {
            var users = Enumerable.Range(0, n).Where(i => plan.WholeTexture[i] && plan.Slot[i] == slot).ToArray();
            var picture = albs[users[0]]; albs[users[0]] = null;   // kept: it is the slot's texture; every other albedo is freed below
            picture.name = TexturePageRules.TextureName(name, slot);
            FinishPackedAlbedo(picture, null, srcHasAlpha, cfg, null);   // a whole picture has no packed-cell gaps
            slotTextures[slot] = picture;
            foreach (int i in users) rects[i] = new Rect(TexturePageRules.SlotOffset(slot), 0f, 1f, 1f);
            Debug.Log($"[Factory] {name} full-size pictures: slot {slot} = {picture.width}x{picture.height} ({string.Join(" = ", users.Select(i => labels[i]))})");
        }
        if (!plan.Atlas) { UnityEngine.Object.DestroyImmediate(packedAtlas); packedAtlas = slotTextures[0]; packedAtlas.name = name + "_Atlas"; }
        foreach (var a in albs) if (a != null) UnityEngine.Object.DestroyImmediate(a);
        return rects;
    }

    // The entries of the materials that have a cell in the ATLAS, for the steps that read the atlas's pixels by cell
    // (the flag mask, the surface atlases). Without a plan, or with every material in the atlas: the array itself.
    static T[] AtlasOnly<T>(T[] perMaterial, TexturePageRules.Plan plan)
    {
        if (plan == null || perMaterial == null || perMaterial.Length != plan.WholeTexture.Length) return perMaterial;
        return perMaterial.Where((_, i) => !plan.WholeTexture[i]).ToArray();
    }

    // Cuts the baked mesh into its slots' draw pieces. A face says which slot it reads by where its texture coordinates
    // lie (TexturePageRules.SlotOfU); each slot's faces move back into the unit square and are cut for the quad ceiling
    // as a whole body is. Slot 0's first piece keeps the body's name. null + `refusal`: the bake cannot ship this.
    static List<Mesh> SplitTexturePages(Mesh mesh, string name, int slots, bool multiMesh, out int[] chunkSlot, out string refusal)
    {
        chunkSlot = null; refusal = null;
        int[] tris = mesh.triangles;
        var v = mesh.vertices; var nr = mesh.normals; var u = mesh.uv; var t4 = mesh.tangents;
        var bw = mesh.boneWeights; var bp = mesh.bindposes;
        bool hasN = nr != null && nr.Length == v.Length, hasU = u != null && u.Length == v.Length,
             hasT = t4 != null && t4.Length == v.Length, hasB = bw != null && bw.Length == v.Length;
        if (!hasU) { refusal = $"{name}: full-size pictures need the model's texture coordinates, and the baked mesh has none."; return null; }
        var faces = Enumerable.Range(0, slots).Select(_ => new List<int>()).ToArray();
        for (int f = 0; f < tris.Length / 3; f++)
            faces[Mathf.Min(slots - 1, TexturePageRules.SlotOfU(u[tris[f * 3]].x))].Add(f);
        if (faces[0].Count == 0)
        {
            refusal = $"{name}: with full-size pictures no face is left for the unit's body piece (the atlas's materials have no faces). Clear the 'Full-size pictures' box and bake again.";
            return null;
        }
        var result = new List<Mesh>(); var slotOf = new List<int>();
        for (int slot = 0; slot < slots; slot++)
        {
            if (faces[slot].Count == 0) continue;   // a picture no face reads: its texture ships unused
            float back = TexturePageRules.SlotOffset(slot);
            var map = new Dictionary<int, int>();
            var cv = new List<Vector3>(); var cn = new List<Vector3>(); var cu = new List<Vector2>();
            var ct4 = new List<Vector4>(); var cbw = new List<BoneWeight>();
            var ct = new List<int>(faces[slot].Count * 3);
            foreach (int f in faces[slot])
                for (int k = 0; k < 3; k++)
                {
                    int oldIdx = tris[f * 3 + k];
                    if (!map.TryGetValue(oldIdx, out int newIdx))
                    {
                        newIdx = cv.Count; map.Add(oldIdx, newIdx);
                        cv.Add(v[oldIdx]);
                        if (hasN) cn.Add(nr[oldIdx]);
                        cu.Add(new Vector2(u[oldIdx].x - back, u[oldIdx].y));
                        if (hasT) ct4.Add(t4[oldIdx]);
                        if (hasB) cbw.Add(bw[oldIdx]);
                    }
                    ct.Add(newIdx);
                }
            string tag = TexturePageRules.MeshTag(slot);
            var piece = new Mesh { name = name + "_ModelMesh" + tag, indexFormat = UnityEngine.Rendering.IndexFormat.UInt32 };
            piece.SetVertices(cv);
            if (hasN) piece.SetNormals(cn);
            piece.SetUVs(0, cu);
            if (hasT) piece.SetTangents(ct4);
            if (hasB) piece.boneWeights = cbw.ToArray();
            if (bp != null && bp.Length > 0) piece.bindposes = bp;
            piece.SetTriangles(ct, 0);
            piece.RecalculateBounds();
            var cut = multiMesh ? SplitForQuadCeiling(piece, name, tag) : new List<Mesh> { piece };
            if (cut == null)
            {
                refusal = OverFragmentsMessage(name + " (the faces of one full-size picture)", piece.triangles);
                UnityEngine.Object.DestroyImmediate(piece);
                foreach (var chunk in result) UnityEngine.Object.DestroyImmediate(chunk);
                return null;
            }
            if (cut[0] != piece) UnityEngine.Object.DestroyImmediate(piece);
            foreach (var chunk in cut) { result.Add(chunk); slotOf.Add(slot); }
        }
        int room = MaxMeshChunks + slots - 1;   // the whole body's budget, and one more piece for every cut between two pictures
        if (result.Count > room)
        {
            foreach (var chunk in result) UnityEngine.Object.DestroyImmediate(chunk);
            refusal = $"{name}: with full-size pictures the model needs {result.Count} draw pieces, and {room} is the most a model with {slots} textures may have. " +
                      "Lower 'Reduce to ~tris' or the Vehicle Lab dials, or clear the 'Full-size pictures' box.";
            return null;
        }
        chunkSlot = slotOf.ToArray();
        Debug.Log($"[Factory] {name} full-size pictures: {result.Count} draw piece(s) - " + string.Join(", ", result.Select((chunk, i) => $"{chunk.name.Substring(name.Length)} (slot {slotOf[i]}, {chunk.triangles.Length / 3:N0} tris)")));
        return result;
    }

    // Packs one cell per eligible albedo and expands the result back to one rect per material.
    // Materials with different repeats, or cells used individually by a later bake step, stay separate.
    static Rect[] PackCells(Texture2D atlas, Texture2D[] albs, IReadOnlyList<string> albedoIds, bool[] ownCell, TileSpan[] spans, int maxDim, string name, string[] labels)
    {
        if (albedoIds == null) return atlas.PackTextures(albs, 2, maxDim);

        int n = albs.Length;
        int[] owner = AtlasCellRules.CellOwners(ownCell, albedoIds, i => (albs[i].width, albs[i].height, spans[i].RU, spans[i].RV));
        var groups = Enumerable.Range(0, n).GroupBy(i => owner[i]).ToArray();
        if (groups.Length == n) return atlas.PackTextures(albs, 2, maxDim);

        var packed = atlas.PackTextures(groups.Select(g => albs[g.Key]).ToArray(), 2, maxDim);
        if (packed == null) return null;
        var rects = new Rect[n];
        for (int i = 0; i < groups.Length; i++)
            foreach (int material in groups[i]) rects[material] = packed[i];

        var shared = groups.Where(g => g.Count() > 1).Select(g => string.Join(" = ", g.Select(i => labels[i])));
        Debug.Log($"[Factory] {name} one atlas cell per picture: {n} materials in {groups.Length} cell(s) ({string.Join("; ", shared)})");
        return rects;
    }

    static void FinishPackedAlbedo(Texture2D atlas, Rect[] rects, bool srcHasAlpha, BakeConfig cfg, bool[] shaded)
    {
        var pixels = atlas.GetPixels32();
        AdjustAlbedo(pixels, cfg.albedoBrightness, cfg.albedoSaturation);
        if (srcHasAlpha) OpaqueGaps(pixels, atlas.width, atlas.height, rects);
        // Keep intentional dark detail where maps were baked. Continue neutralizing dark unused areas and
        // gaps elsewhere, and maintain the original alpha handling.
        bool[] shadedPixels = null;
        if (!cfg.keepBlack && shaded != null && shaded.Any(value => value))
            shadedPixels = BakerRules.InsideCells(atlas.width, atlas.height, rects
                .Where((rect, i) => shaded[i]).Select(rect => new double[] { rect.x, rect.y, rect.width, rect.height }).ToList());
        for (int i = 0; i < pixels.Length; i++)
        {
            if (!srcHasAlpha) pixels[i].a = 255;
            else if (pixels[i].a < 250) continue;
            if (!cfg.keepBlack && !(shadedPixels != null && shadedPixels[i])
                && pixels[i].r < 32 && pixels[i].g < 32 && pixels[i].b < 32)
                pixels[i] = new Color32(160, 160, 168, pixels[i].a);
        }
        atlas.SetPixels32(pixels);
        atlas.Apply();
    }

    // ---- TILED MATERIALS (2026-09-17): see BakerRules.TileRepeats. Per atlas cell: the material's UV span, whether each
    // axis is tiled, and the repeats baked into the cell image. Both atlas paths (static below, animated in
    // BuildMultiAtlasAndRemap) measure BEFORE packing, pre-tile the cell image, and remap linearly on tiled axes. ----
    sealed class TileSpan
    {
        public float U0 = float.PositiveInfinity, U1 = float.NegativeInfinity, V0 = float.PositiveInfinity, V1 = float.NegativeInfinity;
        public int RU = 1, RV = 1;
        // the span over EVERY triangle (no outliers left out): the point-UV test reads it, as it did before the outlier rule
        public float RawU0 = float.PositiveInfinity, RawU1 = float.NegativeInfinity, RawV0 = float.PositiveInfinity, RawV1 = float.NegativeInfinity;
        public bool Any => !float.IsInfinity(U0);
        public float SpanU => U1 - U0; public float SpanV => V1 - V0;
        public bool TiledU => Any && SpanU > (float)BakerRules.TiledSpan;
        public bool TiledV => Any && SpanV > (float)BakerRules.TiledSpan;
        // the triangles, gathered first: the span counts only those whose texture stretch is in line with the
        // material's median (BakerRules.SpanCounts — a broken edge-strip projection must not make a part "tiled")
        readonly List<Vector2> triUv = new List<Vector2>();
        readonly List<double> stretchU = new List<double>(), stretchV = new List<double>(), area = new List<double>();
        public void AddTriangle(Vector2 a, Vector2 b, Vector2 c, Vector3 pa, Vector3 pb, Vector3 pc, Matrix4x4 localToWorld)
        {
            triUv.Add(a); triUv.Add(b); triUv.Add(c);
            // Transform edges so a large world translation cannot round away small distances between points.
            Vector3 ab = localToWorld.MultiplyVector(pb - pa);
            Vector3 bc = localToWorld.MultiplyVector(pc - pb);
            Vector3 ac = localToWorld.MultiplyVector(pc - pa);
            double lab = ab.magnitude, lbc = bc.magnitude, lca = ac.magnitude;
            stretchU.Add(Math.Max(BakerRules.EdgeStretch((double)b.x - a.x, lab), Math.Max(BakerRules.EdgeStretch((double)c.x - b.x, lbc), BakerRules.EdgeStretch((double)a.x - c.x, lca))));
            stretchV.Add(Math.Max(BakerRules.EdgeStretch((double)b.y - a.y, lab), Math.Max(BakerRules.EdgeStretch((double)c.y - b.y, lbc), BakerRules.EdgeStretch((double)a.y - c.y, lca))));
            area.Add(0.5 * Vector3.Cross(ab, ac).magnitude);
        }
        // Measure the span from the gathered triangles. Returns a log line when outliers were left out of it, else null.
        public string Resolve(string label)
        {
            var cu = BakerRules.SpanCounts(stretchU, area); var cv = BakerRules.SpanCounts(stretchV, area);
            float ru0 = float.PositiveInfinity, ru1 = float.NegativeInfinity, rv0 = float.PositiveInfinity, rv1 = float.NegativeInfinity;
            int outU = 0, outV = 0;
            for (int t = 0; t < cu.Length; t++)
                for (int k = 0; k < 3; k++)
                {
                    var uv = triUv[3 * t + k];
                    if (uv.x < ru0) ru0 = uv.x; if (uv.x > ru1) ru1 = uv.x; if (uv.y < rv0) rv0 = uv.y; if (uv.y > rv1) rv1 = uv.y;
                    if (cu[t]) { if (uv.x < U0) U0 = uv.x; if (uv.x > U1) U1 = uv.x; }
                    if (cv[t]) { if (uv.y < V0) V0 = uv.y; if (uv.y > V1) V1 = uv.y; }
                }
            for (int t = 0; t < cu.Length; t++) { if (!cu[t]) outU++; if (!cv[t]) outV++; }
            RawU0 = ru0; RawU1 = ru1; RawV0 = rv0; RawV1 = rv1;
            // both axes or neither: Any reads U0 alone, and every counted axis needs a value (SpanCounts keeps >= 1 triangle)
            if (float.IsInfinity(U0) || float.IsInfinity(V0)) { U0 = ru0; U1 = ru1; V0 = rv0; V1 = rv1; }
            // Remapping only needs the resolved bounds. Release the buffers before atlas and mesh allocation.
            triUv.Clear(); triUv.TrimExcess();
            stretchU.Clear(); stretchU.TrimExcess();
            stretchV.Clear(); stretchV.TrimExcess();
            area.Clear(); area.TrimExcess();
            // say so only when it changes the bake: a span moved on an axis that was or is tiled (an untiled axis folds
            // each UV and never reads the bounds; flat swatches are skipped by the callers)
            bool movedU = ru1 - ru0 != SpanU && (ru1 - ru0 > (float)BakerRules.TiledSpan || TiledU);
            bool movedV = rv1 - rv0 != SpanV && (rv1 - rv0 > (float)BakerRules.TiledSpan || TiledV);
            if (!movedU && !movedV) return null;
            return string.Format(System.Globalization.CultureInfo.InvariantCulture,
                "'{0}': {1} / {2} triangle(s) stretch the texture more than {3}x the material's median on U / V (a broken projection, e.g. edge strips) — left out of the span: U {4:0.#} -> {5:0.#}, V {6:0.#} -> {7:0.#} tiles",
                label, outU, outV, BakerRules.SpanOutlierStretch, ru1 - ru0, SpanU, rv1 - rv0, SpanV);
        }
        // the UV inside its cell: a tiled axis maps the whole span across the cell once (clamped: an outlier left out of the
        // span stays inside its own cell), an untiled axis folds as before
        // the same, with an untiled axis folded by the whole tiles its FACE loses (AtlasFoldRules: the static bake)
        public Vector2 Cell(Vector2 uv, Rect r, double tileU, double tileV)
        {
            float fu = TiledU ? Mathf.Clamp01((uv.x - U0) / SpanU) : AtlasFoldRules.Place(uv.x, tileU);
            float fv = TiledV ? Mathf.Clamp01((uv.y - V0) / SpanV) : AtlasFoldRules.Place(uv.y, tileV);
            return new Vector2(r.x + fu * r.width, r.y + fv * r.height);
        }
        public Vector2 Cell(Vector2 uv, Rect r)
        {
            float fu = TiledU ? Mathf.Clamp01((uv.x - U0) / SpanU) : uv.x - Mathf.Floor(uv.x);
            float fv = TiledV ? Mathf.Clamp01((uv.y - V0) / SpanV) : uv.y - Mathf.Floor(uv.y);
            return new Vector2(r.x + fu * r.width, r.y + fv * r.height);
        }
    }
    const int TileMinRepeatPx = 48;

    // POINT-UV MATERIALS (see BakerRules.PointUv): a textured material whose whole UV span fits inside one texel is a
    // solid colour — that texel. Replace its albedo with an 8 px swatch of it and mark it flat, so the remap pins its
    // vertices to the cell centre instead of an edge the bilinear tap and every mip would blend with the neighbours.
    // Runs after the spans are measured and before PreTileAlbedos (a point is never tiled). Returns the log lines.
    static List<string> PointSwatches(Texture2D[] albs, TileSpan[] spans, bool[] flatSwatch, string[] labels)
    {
        var log = new List<string>();
        for (int i = 0; i < albs.Length; i++)
        {
            var a = albs[i]; var ts = spans[i];
            if (a == null || ts == null || !ts.Any || (flatSwatch != null && i < flatSwatch.Length && flatSwatch[i])) continue;
            if (!BakerRules.PointUv(ts.RawU1 - ts.RawU0, ts.RawV1 - ts.RawV0, a.width, a.height)) continue;   // the unfiltered span (see BakerRules.SpanOutlierStretch)
            float fu = ts.RawU0 - Mathf.Floor(ts.RawU0), fv = ts.RawV0 - Mathf.Floor(ts.RawV0);   // the texture wraps, as the source viewer wrapped it
            int px = Mathf.Clamp((int)(fu * a.width), 0, a.width - 1), py = Mathf.Clamp((int)(fv * a.height), 0, a.height - 1);
            Color32 c = a.GetPixel(px, py);
            int aw = a.width, ah = a.height; string an = a.name;   // read BEFORE the destroy below: a destroyed Texture2D throws on every access
            var t = FilledTex(8, 8, c); t.name = an + "_point";
            UnityEngine.Object.DestroyImmediate(a); albs[i] = t;
            if (flatSwatch != null && i < flatSwatch.Length) flatSwatch[i] = true;
            log.Add(string.Format(System.Globalization.CultureInfo.InvariantCulture, "'{0}': every UV at ({1:0.###}, {2:0.###}) — one texel of a {3}x{4} texture, packed as the flat colour ({5}, {6}, {7})",
                labels != null && i < labels.Length ? labels[i] : "material " + i, ts.RawU0, ts.RawV0, aw, ah, c.r, c.g, c.b));
        }
        return log;
    }

    // Decide the repeats for every cell and replace the tiled ones' albedo with the pre-tiled image (same pixel size:
    // the repeats share the texture's own resolution). Swatches and untiled cells are untouched. Returns the log lines.
    static List<string> PreTileAlbedos(Texture2D[] albs, TileSpan[] spans, bool[] flatSwatch, string[] labels)
    {
        var log = new List<string>();
        for (int i = 0; i < albs.Length; i++)
        {
            var a = albs[i]; var ts = spans[i];
            if (a == null || ts == null || !ts.Any || (flatSwatch != null && i < flatSwatch.Length && flatSwatch[i])) continue;
            if (!ts.TiledU && !ts.TiledV) continue;
            ts.RU = BakerRules.TileRepeats(ts.SpanU, a.width, TileMinRepeatPx);
            ts.RV = BakerRules.TileRepeats(ts.SpanV, a.height, TileMinRepeatPx);
            if (ts.RU == 1 && ts.RV == 1) continue;   // tiled but the texture is too small to hold a repeat
            var src = a.GetPixels32(); int w = a.width, h = a.height;
            var dst = new Color32[src.Length];
            for (int y = 0; y < h; y++)
            {
                int sy = (int)((long)y * ts.RV % h);
                for (int x = 0; x < w; x++) dst[y * w + x] = src[sy * w + (int)((long)x * ts.RU % w)];
            }
            var t = new Texture2D(w, h, TextureFormat.RGBA32, false) { name = a.name + "_tiled" };
            t.SetPixels32(dst); t.Apply();
            UnityEngine.Object.DestroyImmediate(a); albs[i] = t;
            log.Add(string.Format(System.Globalization.CultureInfo.InvariantCulture, "'{0}': UVs span {1:0.#} x {2:0.#} tiles -> {3} x {4} repeat(s) baked into its cell (grain continuous, {5:0.#}x coarser along the length)",
                labels != null && i < labels.Length ? labels[i] : "material " + i, ts.SpanU, ts.SpanV, ts.RU, ts.RV, Mathf.Max(ts.SpanU / ts.RU, ts.SpanV / ts.RV)));
        }
        return log;
    }

    // The submesh -> atlas-cell match by material name (raw exact, simplified exact, simplified substring, index):
    // one ladder for the measuring pass and the remap pass of the animated path.
    static int RectIndexFor(Material sm, int s, string[] baseNames, string[] baseRaw)
    {
        int ri = -1;
        if (sm != null)
        {
            string bnRaw = SanitizeMatLower(sm.name);
            if (bnRaw.Length > 0)
            {
                ri = System.Array.FindIndex(baseRaw, b => b.Length > 0 && b == bnRaw);
                if (ri >= 0 && s < baseRaw.Length && baseRaw[s] == bnRaw) ri = s;   // duplicate-name tie: prefer the submesh's own index
            }
            string bn = SimplifyMat(sm.name);
            if (ri < 0 && bn.Length > 0)
            {
                ri = System.Array.FindIndex(baseNames, b => b.Length > 0 && b == bn);
                if (ri >= 0 && s < baseNames.Length && baseNames[s] == bn) ri = s;
                if (ri < 0) ri = System.Array.FindIndex(baseNames, b => b.Length > 0 && (bn.Contains(b) || b.Contains(bn)));
            }
        }
        if (ri < 0) ri = s;   // fall back to index (submesh order == MTL order)
        return ri;
    }

    // BAKE-TEST CANCEL POINTS (2026-09-17): during a test run, redraw the runner's cancelable bar and honour a pressed
    // Cancel by throwing out of the bake (the runner turns that into a CANCELLED row, the section cleans its throwaway
    // assets in its finally). Called at phase boundaries — after every synchronous import, where Unity's own modal
    // has just given the screen back. A no-op outside a bake-test run: the bar is not drawn and the flag is never set.
    static void TestPoll()
    {
        try { BakeTestRunnerWindow.Progress.Poll(); } catch { }
        BakeTestRunnerWindow.Progress.ThrowIfCancelled();
    }

    // Imported textures are usually not CPU-readable (needed by PackTextures); blit through a RenderTexture to copy.
    static Texture2D ReadableCopy(Texture2D srcTex)
    {
        var rt = RenderTexture.GetTemporary(srcTex.width, srcTex.height, 0, RenderTextureFormat.ARGB32, RenderTextureReadWrite.sRGB);
        Graphics.Blit(srcTex, rt);
        var prev = RenderTexture.active; RenderTexture.active = rt;
        var t = new Texture2D(srcTex.width, srcTex.height, TextureFormat.RGBA32, false) { name = srcTex.name };
        t.ReadPixels(new Rect(0, 0, srcTex.width, srcTex.height), 0, 0); t.Apply();
        RenderTexture.active = prev; RenderTexture.ReleaseTemporary(rt);
        return t;
    }

    // Bake-time albedo tone control. The injection path ships a FLAT albedo (the donor's PBR normal/metallic/roughness
    // maps are neutralized so its camo can't bleed through), so a model that relied on shiny metal or lived in a dark
    // texture reads muddy in-game. brightness multiplies RGB; saturation scales colour around per-pixel luminance
    // (0 = greyscale, 1 = unchanged, >1 = punchier). Both default to 1 (no-op — existing bakes are byte-identical).
    static void AdjustAlbedo(Color32[] px, float brightness, float saturation)
    {
        float b = brightness <= 0f ? 1f : brightness;   // guard bad/zero config
        float s = saturation < 0f ? 1f : saturation;
        if (Mathf.Approximately(b, 1f) && Mathf.Approximately(s, 1f)) return;
        bool doS = !Mathf.Approximately(s, 1f), doB = !Mathf.Approximately(b, 1f);
        for (int i = 0; i < px.Length; i++)
        {
            float r = px[i].r, g = px[i].g, bl = px[i].b;
            if (doS) { float lum = r * 0.299f + g * 0.587f + bl * 0.114f; r = lum + (r - lum) * s; g = lum + (g - lum) * s; bl = lum + (bl - lum) * s; }
            if (doB) { r *= b; g *= b; bl *= b; }
            px[i].r = (byte)Mathf.Clamp(Mathf.RoundToInt(r), 0, 255);
            px[i].g = (byte)Mathf.Clamp(Mathf.RoundToInt(g), 0, 255);
            px[i].b = (byte)Mathf.Clamp(Mathf.RoundToInt(bl), 0, 255);
        }
    }

    // Shrink + compress the baked atlas before it's saved. The runtime path builds the atlas UNCOMPRESSED (RGBA32) and
    // packing can reach 4096x8192 -> a single _Atlas.asset hit 128MB, dominating the shipped bundle. A unit is ~80px at
    // map zoom, so cap the longest side at AtlasMaxDim and block-compress (DXT1: 6:1; our atlas is opaque so no alpha is
    // needed). UVs are fractional, so downscaling never disturbs them. Net: a 128MB atlas -> ~1MB, no visible loss.
    const int AtlasMaxDimDefault = 512;
    static Texture2D ResizeAtlas(Texture2D atlas, int maxDim)
    {
        if (atlas == null) return atlas;
        if (maxDim <= 0) maxDim = AtlasMaxDimDefault;   // guard unset/old-registry
        int w = atlas.width, h = atlas.height, mx = Mathf.Max(w, h);
        if (mx > maxDim)
        {
            float s = maxDim / (float)mx;
            int nw = Mathf.Max(4, (Mathf.RoundToInt(w * s) / 4) * 4);   // multiple of 4 for block compression
            int nh = Mathf.Max(4, (Mathf.RoundToInt(h * s) / 4) * 4);
            var rt = RenderTexture.GetTemporary(nw, nh, 0, RenderTextureFormat.ARGB32, RenderTextureReadWrite.sRGB);
            var prev = RenderTexture.active; Graphics.Blit(atlas, rt); RenderTexture.active = rt;
            var scaled = new Texture2D(nw, nh, TextureFormat.RGBA32, false) { name = atlas.name };
            scaled.ReadPixels(new Rect(0, 0, nw, nh), 0, 0); scaled.Apply();
            RenderTexture.active = prev; RenderTexture.ReleaseTemporary(rt);
            UnityEngine.Object.DestroyImmediate(atlas);
            atlas = scaled;
        }
        return atlas;
    }

    static void FinalizeAtlas(Texture2D atlas, string name)
    {
        if (atlas == null) return;
        int w = atlas.width, h = atlas.height;
        if ((w % 4) == 0 && (h % 4) == 0)   // block compression needs multiple-of-4 dims; tiny odd atlases stay uncompressed
        {
            // Choose the format from the finished pixels. Source sampling already decided whether to keep alpha;
            // stepping through the packed pixels again can miss an entire small translucent material.
            bool hasAlpha = false;
            var apx = atlas.GetPixels32();
            for (int i = 0; i < apx.Length; i++) if (apx[i].a != byte.MaxValue) { hasAlpha = true; break; }
            EditorUtility.CompressTexture(atlas, hasAlpha ? TextureFormat.DXT5 : TextureFormat.DXT1, TextureCompressionQuality.Normal);
            atlas.Apply(false, false);
        }
        Debug.Log($"[Factory] {name} atlas finalized -> {atlas.width}x{atlas.height} {atlas.format}");
    }

    static Texture2D BuildAtlas(string resDir, string name, BakeConfig cfg, DetailSource detail, bool preferCanonical = false)
    {
        // Read the extracted albedo straight off disk. With "Reuse extracted files" on, this is the modder's hand-edited
        // copy (e.g. a texture fix done in paint.net), so their edits flow into the atlas untouched.
        string fsDir = Path.Combine(Directory.GetParent(Application.dataPath).FullName, resDir);
        // Pick the canonical albedo png. Exclude sidecar copies (a hand-made "-backup", or the converter's ".orig") and
        // prefer the shortest matching name so "<mat>_albedo.png" wins over "<mat>_albedo-backup.png" regardless of
        // directory order — a stray backup used to sort first ('-' < '.') and silently get baked instead.
        var candidates = Directory.Exists(fsDir)
            ? Directory.GetFiles(fsDir)
                .Where(p => { var e = Path.GetExtension(p).ToLowerInvariant(); return e == ".png" || e == ".jpg" || e == ".jpeg"; })
                .Where(p => { var f = Path.GetFileNameWithoutExtension(p).ToLowerInvariant(); return f.Contains("albedo") && !f.Contains("backup") && !f.Contains("orig"); })
                .OrderBy(p => Path.GetFileName(p).Length)
                .ToArray()
            : Array.Empty<string>();
        string albedo = candidates.FirstOrDefault();
        int singleUsed = -1;
        if (detail != null && preferCanonical)
        {
            string canonical = Path.Combine(fsDir, name + "_albedo.png");
            if (File.Exists(canonical)) albedo = canonical;
        }
        else if (detail != null)
        {
            // glbconv exports albedos for unused material definitions too. A single-material OBJ
            // with a spare material must use the texture attached to its geometry.
            singleUsed = SingleGeometryMaterial(detail);
            if (singleUsed >= 0 && detail.J["materials"]?[singleUsed] is JObject mat)
            {
                string expected = name + "_" + DetailMaterialLabel(mat) + "_albedo";
                albedo = candidates.FirstOrDefault(p => Path.GetFileNameWithoutExtension(p) == expected) ?? albedo;
            }
        }
        Texture2D atlas;
        if (albedo != null && File.Exists(albedo))
        {
            atlas = new Texture2D(2, 2, TextureFormat.RGBA32, false) { name = name + "_Atlas" };
            byte[] albedoBytes = File.ReadAllBytes(albedo);
            bool loaded = atlas.LoadImage(albedoBytes);
            if (detail != null && loaded)
            {
                string stem = Path.GetFileNameWithoutExtension(albedo);
                string key = stem.Substring(stem.StartsWith(name + "_", StringComparison.Ordinal) ? name.Length + 1 : 0);
                if (key.EndsWith("_albedo", StringComparison.Ordinal)) key = key.Substring(0, key.Length - "_albedo".Length);
                int mi = stem == name + "_albedo"
                    ? DetailMaterialFromAlbedo(detail, albedoBytes)
                    : DetailMaterialIndex(detail, key, indexed: false);
                if (singleUsed < 0 || mi == singleUsed) ApplySurfaceDetail(atlas, mi, detail, cfg, name, key);
                else Debug.LogWarning($"[Factory] {name}: 'Bake surface detail' could not match the extracted albedo to the material used by the mesh.");
            }
            var px = atlas.GetPixels32();
            AdjustAlbedo(px, cfg.albedoBrightness, cfg.albedoSaturation);   // optional brightness/saturation lift (baked in)
            // Cutout-alpha detection (review finding 4, 2026-09-07): the beech-tree fix covered only the static
            // multi-material branch — this shared single-material path still forced a=255 on every texel,
            // flattening cutout foliage into solid triangles and steering FinalizeAtlas to DXT1. Same rule as
            // there: >1% transparent samples = intentional alpha; opaque sources keep the exact old behavior.
            int tr = 0, seen = 0;
            if (!cfg.opaqueAlbedo)
                for (int i = 0; i < px.Length; i += 97) { seen++; if (px[i].a < 250) tr++; }
            bool srcHasAlpha = BakerRules.KeepsAlpha(cfg.opaqueAlbedo, tr, seen);
            if (!srcHasAlpha) for (int i = 0; i < px.Length; i++) px[i].a = 255;
            else Debug.Log($"[Factory] {name}: source albedo carries transparency — atlas keeps alpha (cutout foliage etc.).");
            atlas.SetPixels32(px); atlas.Apply();
            Debug.Log($"[Factory] {name} albedo: {atlas.width}x{atlas.height} ({Path.GetFileName(albedo)})");
        }
        else
        {
            atlas = new Texture2D(64, 64, TextureFormat.RGBA32, false) { name = name + "_Atlas" };
            var px = new Color[64 * 64];
            for (int i = 0; i < px.Length; i++) px[i] = new Color(0.62f, 0.64f, 0.67f, 1f);
            atlas.SetPixels(px); atlas.Apply();
            Debug.Log($"[Factory] {name} no albedo -> flat grey");
        }
        return atlas;
    }

    // ---- SURFACE DETAIL BAKED INTO THE ALBEDO (2026-12-07, the Mk I heavy tank: "the web version looks to have more contrast/detail",
    // "making it look more like this") ----
    // Sketchfab draws a glTF material with its occlusion map, its normal map and its metal reflections; the game takes the albedo
    // alone and the model went flat. The Factory's "Bake surface detail" bakes the three into each material's albedo before packing:
    //   occlusion  colour x (1 - s + s x ao)                       the occlusionTexture's RED channel (BakerRules.Occlude)
    //   relief     colour x (1 + s x 0.6 x (n.L - flat.L))         the normalTexture lit from the upper front (BakerRules.ReliefFactor)
    //   sheen      colour toward a silver grey by metallic x (1 - roughness)   the metallicRoughnessTexture's B and G (BakerRules.Sheen)
    // Each map is read from the source GLB/glTF by the albedo's glTF material index and sampled at the albedo texel's normalized
    // position (glbconv writes the albedo as the source image's own bytes, so the maps share its UV frame). Left out by name, map by
    // map: no such map, a map on another UV set than the colour, a KHR_texture_transform on either, an image that cannot be read;
    // and whole: FBX sources (their extraction runs through a temporary GLB), flat-colour swatches.
    sealed class DetailSource
    {
        public JObject J;
        public string Path;
        public long BinOffset;
        public long BinLength;

        public byte[] ReadImage(JObject texInfo)
        {
            var texture = J["textures"][(int)texInfo["index"]];
            var image = J["images"][(int)texture["source"]];
            if (image["bufferView"] == null)
                return ReadUri((string)image["uri"]);
            var view = J["bufferViews"][(int)image["bufferView"]];
            int bufferIndex = (int)view["buffer"];
            var buffer = J["buffers"][bufferIndex];
            int offset = (int?)view["byteOffset"] ?? 0, length = (int)view["byteLength"];
            int declared = (int)buffer["byteLength"];
            if (offset < 0 || length < 0 || (long)offset + length > declared)
                throw new InvalidDataException("image buffer view exceeds its declared buffer");
            string uri = (string)buffer["uri"];
            if (uri == null)
            {
                if (bufferIndex != 0 || declared > BinLength)
                    throw new InvalidDataException("image buffer has no matching GLB BIN chunk");
                return ReadRange(Path, BinOffset + offset, length);
            }
            if (!uri.StartsWith("data:", StringComparison.Ordinal))
                return ReadRange(LocalPath(uri), offset, length);
            var bytes = ReadUri(uri);
            if ((long)offset + length > bytes.Length)
                throw new InvalidDataException("image buffer view exceeds its data URI");
            var result = new byte[length];
            Buffer.BlockCopy(bytes, offset, result, 0, length);
            return result;
        }

        string LocalPath(string uri) => System.IO.Path.Combine(System.IO.Path.GetDirectoryName(Path), Uri.UnescapeDataString(uri));

        byte[] ReadUri(string uri)
        {
            if (string.IsNullOrEmpty(uri)) throw new InvalidDataException("image has no URI");
            if (!uri.StartsWith("data:", StringComparison.Ordinal)) return File.ReadAllBytes(LocalPath(uri));
            int comma = uri.IndexOf(',');
            if (comma < 0 || !uri.Substring(0, comma).EndsWith(";base64", StringComparison.Ordinal))
                throw new InvalidDataException("image data URI must be base64");
            return Convert.FromBase64String(uri.Substring(comma + 1));
        }

        static byte[] ReadRange(string path, long offset, int length)
        {
            using (var reader = new BinaryReader(File.OpenRead(path)))
            {
                if (offset + length > reader.BaseStream.Length)
                    throw new InvalidDataException("image buffer view exceeds the file");
                reader.BaseStream.Position = offset;
                var bytes = reader.ReadBytes(length);
                if (bytes.Length != length) throw new EndOfStreamException("truncated image buffer view");
                return bytes;
            }
        }
    }

    static bool IsDetailSource(string path)
    {
        string ext = Path.GetExtension(path);
        return string.Equals(ext, ".glb", StringComparison.OrdinalIgnoreCase) || string.Equals(ext, ".gltf", StringComparison.OrdinalIgnoreCase);
    }

    static DetailSource LoadDetailSource(string modelFile, string name)
    {
        if (string.IsNullOrEmpty(modelFile) || !File.Exists(modelFile))
        {
            Debug.LogWarning($"[Factory] {name}: 'Bake surface detail' found no source model for the extracted albedo.");
            return null;
        }
        if (!IsDetailSource(modelFile))
        {
            Debug.LogWarning($"[Factory] {name}: 'Bake surface detail' requires a GLB or glTF source.");
            return null;
        }
        try
        {
            var src = new DetailSource { Path = Path.GetFullPath(modelFile) };
            if (string.Equals(Path.GetExtension(modelFile), ".gltf", StringComparison.OrdinalIgnoreCase))
            {
                src.J = GlbReader.ParseObject(File.ReadAllText(modelFile));
                return src;
            }
            // Read only the JSON. Large models can hold hundreds of megabytes of geometry in BIN.
            using (var reader = new BinaryReader(File.OpenRead(modelFile)))
            {
                var stream = reader.BaseStream;
                if (reader.ReadUInt32() != 0x46546C67u || reader.ReadUInt32() != 2u)
                    throw new InvalidDataException("expected a glTF 2.0 binary container");
                long length = reader.ReadUInt32();
                if (length != stream.Length) throw new InvalidDataException("GLB length does not match the file");
                while (stream.Position < length)
                {
                    uint chunkLength = reader.ReadUInt32(), type = reader.ReadUInt32();
                    long end = stream.Position + chunkLength;
                    if (end > length) throw new InvalidDataException("truncated GLB chunk");
                    if (type == 0x4E4F534Au && src.J == null)
                        src.J = GlbReader.ParseObject(System.Text.Encoding.UTF8.GetString(reader.ReadBytes(checked((int)chunkLength))));
                    else if (type == 0x004E4942u && src.BinOffset == 0)
                    {
                        src.BinOffset = stream.Position;
                        src.BinLength = chunkLength;
                    }
                    stream.Position = end;
                }
            }
            if (src.J == null) throw new InvalidDataException("no JSON chunk");
            return src;
        }
        catch (Exception e) when (!(e is OperationCanceledException))
        {
            Debug.LogWarning($"[Factory] {name}: 'Bake surface detail' could not read '{Path.GetFileName(modelFile)}' ({e.Message}).");
            return null;
        }
    }

    static string DetailStamp(string source) =>
        source.Replace('\\', '/') + "|" + File.GetLastWriteTimeUtc(source).Ticks.ToString(System.Globalization.CultureInfo.InvariantCulture);

    static string CachedSourcePath(string stamp) =>
        File.Exists(stamp) ? File.ReadAllText(stamp).Split('|')[0] : null;

    static string StampedDetailSource(string stamp, string modelFile, string name)
    {
        if (File.Exists(stamp))
        {
            string[] parts = File.ReadAllText(stamp).Split('|');
            string original = parts[0];
            if (parts.Length >= 2 && File.Exists(original)
                && (string.IsNullOrWhiteSpace(modelFile) || string.Equals(Path.GetFullPath(original), Path.GetFullPath(modelFile), StringComparison.OrdinalIgnoreCase))
                && long.TryParse(parts[1], out long ticks) && ticks == File.GetLastWriteTimeUtc(original).Ticks)
                return original;
        }
        Debug.LogWarning($"[Factory] {name}: the extracted albedo source could not be verified. 'Bake surface detail' was skipped for the kept files.");
        return null;
    }

    static string DetailMaterialLabel(JObject material) =>
        new string(((string)material["name"] ?? "mat").Select(ch => char.IsLetterOrDigit(ch) || ch == '_' ? ch : '_').ToArray());

    static int SingleGeometryMaterial(DetailSource src)
    {
        if (!(src.J["meshes"] is JArray meshes) || !(src.J["nodes"] is JArray nodes)) return -1;
        int? material = null;
        foreach (int mesh in nodes.Select(n => (int?)n["mesh"] ?? -1).Where(i => i >= 0 && i < meshes.Count).Distinct())
        {
            if (!(meshes[mesh]["primitives"] is JArray primitives)) continue;
            foreach (var primitive in primitives)
            {
                int mode = (int?)primitive["mode"] ?? 4;
                if (mode < 4 || mode > 6 || primitive["attributes"]?["POSITION"] == null) continue;
                int index = (int?)primitive["material"] ?? -1;
                if (material.HasValue && material.Value != index) return -1;
                material = index;
            }
        }
        return material ?? -1;
    }

    // glbconv prefixes indexed keys, and uses the sanitized name alone in its single-atlas extraction.
    static int DetailMaterialIndex(DetailSource src, string key, bool indexed)
    {
        var mats = src.J["materials"] as JArray;
        if (mats == null) return -1;
        int keyIndex = BakerRules.MaterialIndexOfKey(key);
        if (indexed && (keyIndex < 0 || keyIndex >= mats.Count)) return -1;
        int found = -1;
        for (int i = indexed ? keyIndex : 0; i < (indexed ? keyIndex + 1 : mats.Count); i++)
        {
            if (!(mats[i] is JObject mat)) continue;
            string label = DetailMaterialLabel(mat);
            string indexedLabel = "mat" + i + "_" + label;
            if (key != indexedLabel && (indexed || key != label)) continue;
            if (found >= 0) return -1;
            found = i;
        }
        return found;
    }

    // A slim rig can export an unnamed albedo from a multi-material model. Resolve it by the actual
    // image when possible, and skip shared images whose material cannot be identified.
    static int DetailMaterialFromAlbedo(DetailSource src, byte[] albedo)
    {
        if (!(src.J["materials"] is JArray mats)) return -1;
        var textured = Enumerable.Range(0, mats.Count)
            .Where(i => mats[i]?["pbrMetallicRoughness"]?["baseColorTexture"] is JObject).ToArray();
        if (textured.Length == 1) return textured[0];
        int found = -1;
        foreach (int i in textured)
        {
            var info = (JObject)mats[i]["pbrMetallicRoughness"]["baseColorTexture"];
            try
            {
                if (!albedo.SequenceEqual(src.ReadImage(info))) continue;
            }
            catch (Exception e) when (e is IOException || e is ArgumentException || e is FormatException || e is InvalidOperationException)
            {
                continue;
            }
            if (found >= 0) return -1;
            found = i;
        }
        return found;
    }

    /// <summary>One of a material's maps, decoded and resampled to the albedo's size (bilinear, edges clamped); null with `why`.</summary>
    static Color32[] ReadDetailMap(DetailSource src, Newtonsoft.Json.Linq.JObject texInfo, int colourSet, bool colourTransform, string what, int w, int h, out string size, out string why)
    {
        size = null; why = null;
        if (texInfo == null) { why = "no " + what + " map"; return null; }
        var t = new Texture2D(2, 2, TextureFormat.RGBA32, false, true);
        try
        {
            int set = (int?)texInfo["texCoord"] ?? 0;
            if (set != colourSet) { why = $"its {what} map is on UV set {set}, the colour on {colourSet}"; return null; }
            if (colourTransform || texInfo["extensions"]?["KHR_texture_transform"] != null) { why = $"a texture transform on the colour or the {what} map"; return null; }
            if (!t.LoadImage(src.ReadImage(texInfo))) { why = $"its {what} image could not be decoded"; return null; }
            size = t.width + "x" + t.height;
            var sp = t.GetPixels32(); int sw = t.width, sh = t.height;
            if (sw == w && sh == h) return sp;
            var res = new Color32[w * h];
            for (int y = 0; y < h; y++)
            {
                float fy = Mathf.Clamp((y + 0.5f) * sh / h - 0.5f, 0f, sh - 1); int y0 = (int)fy, y1 = Mathf.Min(y0 + 1, sh - 1); float ty = fy - y0;
                for (int x = 0; x < w; x++)
                {
                    float fx = Mathf.Clamp((x + 0.5f) * sw / w - 0.5f, 0f, sw - 1); int x0 = (int)fx, x1 = Mathf.Min(x0 + 1, sw - 1); float tx = fx - x0;
                    Color32 a = sp[y0 * sw + x0], b = sp[y0 * sw + x1], c = sp[y1 * sw + x0], d = sp[y1 * sw + x1];
                    byte Mix(byte p, byte q, byte r, byte u) => (byte)Mathf.Clamp(Mathf.RoundToInt((p * (1f - tx) + q * tx) * (1f - ty) + (r * (1f - tx) + u * tx) * ty), 0, 255);
                    res[y * w + x] = new Color32(Mix(a.r, b.r, c.r, d.r), Mix(a.g, b.g, c.g, d.g), Mix(a.b, b.b, c.b, d.b), 255);
                }
            }
            return res;
        }
        catch (Exception e) when (!(e is OperationCanceledException))
        {
            why = $"its {what} image could not be read ({e.Message})";
            return null;
        }
        finally { UnityEngine.Object.DestroyImmediate(t); }
    }

    /// <summary>Bake material `mi`'s occlusion, relief and sheen into `alb` (readable RGBA32), each at its strength; the Console
    /// names what was baked and what was left out.</summary>
    static bool ApplySurfaceDetail(Texture2D alb, int mi, DetailSource src, BakeConfig cfg, string name, string label)
    {
        if (alb == null) return false;
        var mats = src.J["materials"] as Newtonsoft.Json.Linq.JArray;
        if (mi < 0 || mats == null || mi >= mats.Count) { Debug.Log($"[Factory] {name}: 'Bake surface detail', material {label}: no material {mi} in the source - left as it is."); return false; }
        var mat = mats[mi] as JObject;
        var pbr = mat?["pbrMetallicRoughness"] as JObject;
        var col = pbr?["baseColorTexture"] as JObject;
        if (col == null) return false;   // flat-colour swatch, or a colour source without a known UV frame
        int colSet = (int?)col["texCoord"] ?? 0;
        bool colTx = col["extensions"]?["KHR_texture_transform"] != null;
        int w = alb.width, h = alb.height; var px = alb.GetPixels32();
        var done = new List<string>(); var left = new List<string>();
        if (cfg.occlusionStrength > 0f)
        {
            var info = mat["occlusionTexture"] as JObject;
            float strength = Mathf.Clamp01((float?)info?["strength"] ?? 1f) * Mathf.Clamp01(cfg.occlusionStrength);
            var m = ReadDetailMap(src, info, colSet, colTx, "occlusion", w, h, out string size, out string why);
            if (m == null) left.Add(why);
            else if (strength > 0f)
            {
                for (int i = 0; i < px.Length; i++) { var c = px[i]; byte a = m[i].r; px[i] = new Color32(BakerRules.Occlude(c.r, a, strength), BakerRules.Occlude(c.g, a, strength), BakerRules.Occlude(c.b, a, strength), c.a); }
                done.Add($"occlusion {strength:0.##} (map {size})");
            }
        }
        if (cfg.reliefStrength > 0f)
        {
            var info = mat["normalTexture"] as Newtonsoft.Json.Linq.JObject; float scale = (float?)info?["scale"] ?? 1f;
            var m = ReadDetailMap(src, info, colSet, colTx, "normal", w, h, out string size, out string why);
            if (m == null) left.Add(why);
            else
            {
                for (int i = 0; i < px.Length; i++) { var c = px[i]; double f = BakerRules.ReliefFactor(m[i].r, m[i].g, m[i].b, scale, cfg.reliefStrength); px[i] = new Color32(BakerRules.Scale(c.r, f), BakerRules.Scale(c.g, f), BakerRules.Scale(c.b, f), c.a); }
                done.Add($"relief {cfg.reliefStrength:0.##} (map {size})");
            }
        }
        if (cfg.sheenStrength > 0f)
        {
            float mf = (float?)pbr?["metallicFactor"] ?? 1f, rf = (float?)pbr?["roughnessFactor"] ?? 1f;
            var m = ReadDetailMap(src, pbr?["metallicRoughnessTexture"] as Newtonsoft.Json.Linq.JObject, colSet, colTx, "metal/roughness", w, h, out string size, out string why);
            if (m == null) left.Add(why);
            else
            {
                for (int i = 0; i < px.Length; i++)
                {
                    var c = px[i]; byte metal = (byte)Mathf.Clamp(Mathf.RoundToInt(m[i].b * mf), 0, 255), rough = (byte)Mathf.Clamp(Mathf.RoundToInt(m[i].g * rf), 0, 255);
                    px[i] = new Color32(BakerRules.Sheen(c.r, metal, rough, cfg.sheenStrength), BakerRules.Sheen(c.g, metal, rough, cfg.sheenStrength), BakerRules.Sheen(c.b, metal, rough, cfg.sheenStrength), c.a);
                }
                done.Add($"sheen {cfg.sheenStrength:0.##} (map {size})");
            }
        }
        if (done.Count > 0) { alb.SetPixels32(px); alb.Apply(); Debug.Log($"[Factory] {name}: surface detail baked into material {label}: {string.Join(", ", done)}; albedo {w}x{h}"); }
        if (left.Count > 0) Debug.Log($"[Factory] {name}: 'Bake surface detail', material {label}: {string.Join("; ", left)} - left out.");
        return done.Count > 0;
    }

    static bool DetailAsked(BakeConfig cfg) => cfg.bakeSurfaceDetail && (cfg.occlusionStrength > 0f || cfg.reliefStrength > 0f || cfg.sheenStrength > 0f);

    /// <summary>The bake's surface-detail pass over its albedos (key = glbconv's "mat&lt;index&gt;_name"), when the entry asks for it.</summary>
    static bool[] ApplySurfaceDetailAll(List<KeyValuePair<string, Texture2D>> albs, BakeConfig cfg, DetailSource src, string name)
    {
        return albs.Select(kv => ApplySurfaceDetail(kv.Value, DetailMaterialIndex(src, kv.Key, indexed: true), src, cfg, name, kv.Key)).ToArray();
    }

    // MTL order determines atlas order. An empty list selects the single-texture fallback.
    static List<KeyValuePair<string, Texture2D>> LoadOrderedAlbedos(string fsResDir, string name, List<string> albedoIds)
    {
        var list = new List<KeyValuePair<string, Texture2D>>();
        string mtl = Path.Combine(fsResDir, name + ".mtl");
        if (!File.Exists(mtl)) return list;
        // Any material that yields no texture still SHIFTS every later material's rect (list order == rect order),
        // so both drop paths below warn: glbconv guarantees a map_Kd per material, but a hand-edited MTL may not.
        string cur = null;
        foreach (var raw in File.ReadAllLines(mtl))
        {
            var t = raw.Trim();
            if (t.StartsWith("newmtl "))
            {
                if (cur != null) Debug.LogWarning($"[Factory] MTL material '{cur}' has no map_Kd line — dropped from the atlas order; every later material shifts one rect.");
                cur = t.Substring(7).Trim();
            }
            else if (t.StartsWith("map_Kd ") && cur != null)
            {
                string p = Path.Combine(fsResDir, t.Substring(7).Trim());
                if (File.Exists(p))
                {
                    var albedo = LoadAlbedoFile(p, cur, true, out string albedoId);
                    list.Add(new KeyValuePair<string, Texture2D>(cur, albedo));
                    albedoIds.Add(albedoId);
                }
                else Debug.LogWarning($"[Factory] MTL references missing albedo '{Path.GetFileName(p)}' — material '{cur}' dropped from the atlas order; every later material shifts one rect.");
                cur = null;
            }
        }
        if (cur != null) Debug.LogWarning($"[Factory] MTL material '{cur}' has no map_Kd line — dropped from the atlas order.");
        return list;
    }

    // Decode one albedo file from disk into a readable texture. Texture2D.LoadImage handles ONLY png/jpg — feed it a
    // .tga and it returns false, leaving Unity's 8x8 RED placeholder, which then packs into the atlas as if it were
    // the material's colour. glbconv writes exactly such .tga files for flat-colour (untextured) materials, so every
    // multi-material bake with flat parts shipped red/wrong since those swatches existed (the all-red Bell H-13,
    // 2026-09-02). Swatches are glbconv's own type-2 uncompressed TGAs — decoded here; any undecodable file WARNS
    // instead of silently baking the placeholder.
    static Texture2D LoadAlbedoFile(string path, string texName, bool identifyAlbedo, out string albedoId)
    {
        var bytes = File.ReadAllBytes(path);
        var tex = new Texture2D(2, 2, TextureFormat.RGBA32, false) { name = texName };
        bool tga = string.Equals(Path.GetExtension(path), ".tga", StringComparison.OrdinalIgnoreCase);
        bool ok = tga ? TryDecodeTga(bytes, tex) : tex.LoadImage(bytes);
        // Fingerprint the bytes we decoded. Reopening the file here could pick up a newer edit.
        albedoId = identifyAlbedo && ok ? AtlasCellRules.AlbedoContentId(bytes, tga) : null;
        if (!ok) Debug.LogWarning($"[Factory] could not decode '{Path.GetFileName(path)}' (TGA support covers uncompressed 24/32-bit only) — this material will bake as the red placeholder.");
        return tex;
    }

    static bool TryDecodeTga(byte[] b, Texture2D tex)
    {
        try
        {
            if (b.Length < 18 || b[2] != 2) return false;               // type 2 = uncompressed true-colour (what glbconv writes)
            int idLen = b[0], w = b[12] | (b[13] << 8), h = b[14] | (b[15] << 8), bpp = b[16];
            if (w <= 0 || h <= 0 || (bpp != 24 && bpp != 32)) return false;
            int stride = bpp / 8, off = 18 + idLen;
            if (b.Length < off + (long)w * h * stride) return false;
            bool topLeftOrigin = (b[17] & 0x20) != 0;                   // Texture2D rows run bottom-up
            var px = new Color32[w * h];
            for (int y = 0; y < h; y++)
            {
                int srcRow = topLeftOrigin ? (h - 1 - y) : y;
                for (int x = 0; x < w; x++)
                {
                    int i = off + (srcRow * w + x) * stride;            // pixel order is BGR(A)
                    px[y * w + x] = new Color32(b[i + 2], b[i + 1], b[i], stride == 4 ? b[i + 3] : (byte)255);
                }
            }
            tex.Reinitialize(w, h);
            tex.SetPixels32(px); tex.Apply();
            return true;
        }
        catch { return false; }
    }

    static string SimplifyMat(string s) => (s ?? "").ToLowerInvariant().Replace("material", "").Replace("mat", "").Replace("_", "").Replace(" ", "").Replace(":", "");
    // The RAW normalization: glbconv's Sanitize (every non-alphanumeric -> '_') plus lowercase, nothing dropped —
    // 'Material.005' and the key fragment 'Material_005' both become 'material_005'. Digits survive, so names
    // that SimplifyMat collapses ('Material' -> "") stay distinct and order-independent here.
    static string SanitizeMatLower(string s)
    {
        var sb = new System.Text.StringBuilder();
        foreach (var ch in (s ?? "").ToLowerInvariant()) sb.Append(char.IsLetterOrDigit(ch) ? ch : '_');
        return sb.ToString().Trim('_');
    }

    // Pack the per-material albedos into ONE atlas and remap the FBX's SKINNED mesh UVs per-submesh into their packed rect,
    // so each part samples its own texture. The mesh is CLONED (we never mutate the imported asset) and re-assigned to the
    // renderer, so the skeleton bake (SetPrefab, run after this) reads the remapped UVs. Submesh->rect is matched by material
    // base-name, falling back to submesh index (submesh order == MTL order for a glbconv/rig_anim pair from the same GLB).
    // The drills call this with preloaded textures and no content IDs.
    static Texture2D BuildMultiAtlasAndRemap(GameObject fbxGo, List<KeyValuePair<string, Texture2D>> orderedAlb, string name, BakeConfig cfg, bool[] shaded, out List<Mesh> remappedPreviewMeshes)
        => BuildSharedAtlasAndRemap(fbxGo, orderedAlb, null, name, cfg, shaded, out remappedPreviewMeshes);

    internal static Texture2D BuildSharedAtlasAndRemap(GameObject fbxGo, List<KeyValuePair<string, Texture2D>> orderedAlb, IReadOnlyList<string> albedoIds, string name, BakeConfig cfg, bool[] shaded, out List<Mesh> remappedPreviewMeshes)
    {
        remappedPreviewMeshes = new List<Mesh>();
        // Tinting needs exclusive texels where the flag or banner geometry samples the atlas.
        if (albedoIds != null && EmpireFlagBake.Asked(fbxGo, cfg.empireFlags)) albedoIds = null;
        var albs = orderedAlb.Select(kv => kv.Value).ToArray();
        // FLAT-COLOUR SWATCHES (the Bell H-13 class, 2026-09-02): a textureless material's "albedo" is glbconv's
        // 8x8 solid swatch — pure colour, no image content. Sampling it like a texture is all downside: the source
        // UVs are whatever the DCC left (SketchUp parks islands anywhere, including outside 0..1 — the glbconv
        // UDIM warning), the fold-to-[0,1) stretches every part across a tiny rect, and part EDGES then
        // bilinear-sample the padding between rects (grey fringes; wrong-colour faces when UVs strayed). The
        // ONLY correct way to sample a solid colour is one interior point, so such submeshes get every vertex
        // pinned to the CENTRE of their rect below — immune to garbage UVs, seam folds, padding bleed and mip
        // averaging. This is exactly what the external "flat-colour atlas" workaround did by hand; now the bake
        // does it. Detected by size (<=8 px per side, precisely what glbconv writes for factor-only materials);
        // hand-editing an extracted swatch into a larger real texture automatically returns that part to normal
        // UV mapping.
        var flatSwatch = albs.Select((a, i) => (shaded == null || !shaded[i]) && a != null && a.width <= 8 && a.height <= 8).ToArray();
        // Cutout-alpha detection, MIRRORING the static multi branch (review finding 4, 2026-09-07: the beech-tree
        // fix landed only there — this path still forced a=255, flattening animated cutout foliage into solid
        // triangles and steering FinalizeAtlas to DXT1). Opaque sources keep the exact old behavior.
        bool srcHasAlpha = false;
        foreach (var a in albs)
        {
            if (cfg.opaqueAlbedo || a == null || srcHasAlpha) continue;
            var sp = a.GetPixels32(); int tr = 0, seen = 0;
            for (int i = 0; i < sp.Length; i += 97) { seen++; if (sp[i].a < 250) tr++; }
            if (BakerRules.KeepsAlpha(cfg.opaqueAlbedo, tr, seen)) srcHasAlpha = true;   // >1% transparent samples = intentional alpha, not noise - unless the entry asks for a solid atlas
        }
        var atlas = new Texture2D(2, 2, TextureFormat.RGBA32, false) { name = name + "_Atlas" };
        // the submesh -> cell names (see the ladder note below) are needed BEFORE packing now: tiled materials are
        // measured over the skinned meshes and their cell image pre-tiled, then packed
        var baseNames = orderedAlb.Select(kv => SimplifyMat(System.Text.RegularExpressions.Regex.Replace(kv.Key ?? "", @"^mat\d+_", ""))).ToArray();
        var baseRaw = orderedAlb.Select(kv => SanitizeMatLower(System.Text.RegularExpressions.Regex.Replace(kv.Key ?? "", @"^mat\d+_", ""))).ToArray();
        var tileSpans = albs.Select(_ => new TileSpan()).ToArray();
        foreach (var smr0 in fbxGo.GetComponentsInChildren<SkinnedMeshRenderer>())
        {
            var m0 = smr0.sharedMesh; if (m0 == null) continue;
            var uv0 = m0.uv; if (uv0 == null || uv0.Length != m0.vertexCount) continue;
            var p0 = m0.vertices; var w0 = smr0.transform.localToWorldMatrix;   // bind space through the renderer: a stretch RATIO only needs one scale per part
            var mats0 = smr0.sharedMaterials;
            for (int s0 = 0; s0 < m0.subMeshCount; s0++)
            {
                int ri0 = RectIndexFor((mats0 != null && s0 < mats0.Length) ? mats0[s0] : null, s0, baseNames, baseRaw);
                if (ri0 < 0 || ri0 >= tileSpans.Length)
                {
                    // This submesh keeps its source UVs and samples the whole atlas.
                    albedoIds = null;
                    continue;
                }
                var t0 = m0.GetTriangles(s0);
                for (int k0 = 0; k0 + 2 < t0.Length; k0 += 3)
                    tileSpans[ri0].AddTriangle(uv0[t0[k0]], uv0[t0[k0 + 1]], uv0[t0[k0 + 2]],
                        p0[t0[k0]], p0[t0[k0 + 1]], p0[t0[k0 + 2]], w0);
            }
        }
        for (int i0 = 0; i0 < tileSpans.Length; i0++)
        {
            string ol = tileSpans[i0].Resolve(orderedAlb[i0].Key);
            if (ol != null && !flatSwatch[i0]) Debug.Log($"[Factory] {name} span outliers in material {ol}");
        }
        foreach (string line in PointSwatches(albs, tileSpans, flatSwatch, orderedAlb.Select(kv => kv.Key).ToArray())) Debug.Log($"[Factory] {name} point-UV material {line}");
        foreach (string line in PreTileAlbedos(albs, tileSpans, flatSwatch, orderedAlb.Select(kv => kv.Key).ToArray())) Debug.Log($"[Factory] {name} tiled material {line}");
        // a flat swatch (pinned to its cell's centre) and a shaded image keep a cell of their own
        var ownCell = albedoIds != null ? albs.Select((a, i) => flatSwatch[i] || (shaded != null && shaded[i])).ToArray() : null;
        var rects = PackCells(atlas, albs, albedoIds, ownCell, tileSpans, cfg.atlasMaxDim > 0 ? cfg.atlasMaxDim : AtlasMaxDimDefault,
            name, orderedAlb.Select(kv => kv.Key).ToArray());
        FinishPackedAlbedo(atlas, rects, srcHasAlpha, cfg, shaded);
        if (srcHasAlpha) Debug.Log($"[Factory] {name}: source albedo carries transparency — atlas keeps alpha (cutout foliage etc.).");
        Debug.Log($"[Factory] {name} ANIMATED MULTI-MATERIAL: {albs.Length} materials [{string.Join(", ", orderedAlb.Select(kv => kv.Key))}] -> packed atlas {atlas.width}x{atlas.height}");
        foreach (var a in albs) if (a != null) UnityEngine.Object.DestroyImmediate(a);   // E8: free the packed source albedos (packing copied them into the atlas); only orderedAlb's KEYS are used below

        // Strip the extraction's "matNN_" prefix BEFORE simplifying (2026-07-27, the Universal Tank's silver
        // wheels): with the prefix, SimplifyMat left a leading index digit ('mat81_tank_tracks_13' ->
        // '81tanktracks13') so the EXACT match below could never fire for ANY material — everything fell to
        // the Contains fallback, where prefix families collide ('tank_tracks' matched 'tank_tracks_13' first).
        // (baseNames / baseRaw are computed above, before packing — the tiled-material measuring pass needs them)
        // RAW names too (PR #36 review P1): the simplified names are LOSSY — a material literally named 'Material'
        // simplifies to "" and can only ride the submesh-index fallback, whose "submesh order == MTL order"
        // assumption Blender's join can break (the joined mesh's slot list starts from the ACTIVE object, not the
        // glTF logical order). The raw name, normalized exactly the way glbconv sanitizes it into the key (every
        // non-alphanumeric -> '_', lowercased, DIGITS KEPT), is a stable identifier: 'Material' stays distinct from
        // 'Material_005' and matches its cell regardless of slot order. Ladder: raw-exact -> simplified-exact ->
        // simplified-substring -> index.
        foreach (var smr in fbxGo.GetComponentsInChildren<SkinnedMeshRenderer>())
        {
            var srcMesh = smr.sharedMesh;
            if (srcMesh == null) continue;
            var mesh = UnityEngine.Object.Instantiate(srcMesh); mesh.name = srcMesh.name;
            var uv = mesh.uv;
            if (uv == null || uv.Length != mesh.vertexCount) { smr.sharedMesh = mesh; continue; }
            var mats = smr.sharedMaterials;
            var doneVert = new bool[uv.Length];   // remap each vertex once (parts don't share verts across submeshes after a join)
            for (int s = 0; s < mesh.subMeshCount; s++)
            {
                var sm = (mats != null && s < mats.Length) ? mats[s] : null;
                int ri = RectIndexFor(sm, s, baseNames, baseRaw);   // raw exact -> simplified exact -> substring -> index (the ladder's history is on RectIndexFor)
                if (ri < 0 || ri >= rects.Length) { Debug.LogWarning($"[Factory] {name} submesh {s} ('{(sm != null ? sm.name : "null")}') no atlas rect — left unmapped"); continue; }
                var r = rects[ri];
                if (ri < flatSwatch.Length && flatSwatch[ri])
                {
                    // Solid colour: pin to the rect centre (see flatSwatch above) — the source UVs carry nothing.
                    var cuv = new Vector2(r.x + r.width * 0.5f, r.y + r.height * 0.5f);
                    foreach (int vi in mesh.GetTriangles(s)) if (!doneVert[vi]) { uv[vi] = cuv; doneVert[vi] = true; }
                    Debug.Log($"[Factory]   submesh {s} '{(sm != null ? sm.name : "null")}' -> rect[{ri}] '{orderedAlb[ri].Key}' (flat swatch — UVs pinned to rect centre)");
                    continue;
                }
                // Fold each UV into [0,1) first: atlas cells have no wrap, but source models often park a material's
                // island in a distant integer tile relying on texture wrap — unfolded it flies outside its rect into
                // the black gaps. Whole-in-one-tile islands subtract a uniform integer (no distortion); see the static path.
                // (a TILED axis maps the material's whole span across the cell instead — TileSpan.Cell)
                var ts = ri < tileSpans.Length ? tileSpans[ri] : null;
                foreach (int vi in mesh.GetTriangles(s)) if (!doneVert[vi]) { uv[vi] = ts != null ? ts.Cell(uv[vi], r) : new Vector2(r.x + (uv[vi].x - Mathf.Floor(uv[vi].x)) * r.width, r.y + (uv[vi].y - Mathf.Floor(uv[vi].y)) * r.height); doneVert[vi] = true; }
                Debug.Log($"[Factory]   submesh {s} '{(sm != null ? sm.name : "null")}' -> rect[{ri}] '{orderedAlb[ri].Key}'");
            }
            mesh.uv = uv;
            // MERGE the submeshes into ONE so the whole mesh draws with the single atlas material. A renderer (and the game's
            // skeleton draw) only renders submesh i if a material slot i exists, and we supply ONE atlas material -> otherwise
            // every submesh past 0 goes invisible (only the barrel showed). UVs are already remapped, so one submesh is correct.
            var allTris = new List<int>();
            for (int s = 0; s < mesh.subMeshCount; s++) allTris.AddRange(mesh.GetTriangles(s));
            mesh.subMeshCount = 1;
            mesh.SetTriangles(allTris, 0);
            // Amplitude's skeleton importer reads tangents off this REBUILT mesh; regenerate them (aligned to the remapped
            // UVs) so it never gets an empty tangent array -> IndexOutOfRange. Needs normals+UVs, both present here.
            mesh.RecalculateTangents();
            smr.sharedMaterials = new[] { mats != null && mats.Length > 0 ? mats[0] : null };   // one slot to match the one submesh
            smr.sharedMesh = mesh;
            // MULTI-SMR SLICE (2026-08-19): collect EVERY remapped clone — this used to be a single out-param the
            // loop overwrote, so only the LAST skinned renderer's clone was persisted and a multi-SMR rig's other
            // renderers replayed the corrupt-texture pairing on every fresh preview. The preview substitution
            // consumes these per-renderer by vertex count.
            remappedPreviewMeshes.Add(mesh);
        }
        return atlas;
    }

    internal static bool ConvertGlb(string glb, string outDir, string name, int grid, bool keepMaterials = false)
    {
        string proj = Directory.GetParent(Application.dataPath).FullName;
        string tools = keepMaterials ? HafPackageContext.PackageToolPath("glbconv") ?? HafPackageContext.ToolPath("glbconv")
                                     : HafPackageContext.ToolPath("glbconv");
        string exe = Path.Combine(tools, "glbconv.exe");
        string dll = Path.Combine(tools, "glbconv.dll");
        // glbconv always emits the baker's Z-up frame and evaluates skinned meshes at their bind pose (the single
        // static convention, 2026-09-12) — the static and animated paths share one frame, Rotation means the same
        // thing on both, and a rigged Vehicle Lab GLB extracts assembled.
        string args = $"\"{glb}\" \"{outDir}\" \"{name}\" {Mathf.Max(0, grid)}" + (keepMaterials ? " materials" : "");

        System.Diagnostics.ProcessStartInfo psi;
        if (File.Exists(exe))
            // Preferred: self-contained single-file exe — carries its own .NET runtime, so NO .NET install is needed.
            psi = new System.Diagnostics.ProcessStartInfo(exe, args);
        else if (File.Exists(dll))
        {
            // Dev fallback: framework-dependent dll run through an installed dotnet (needs the .NET runtime/SDK).
            string dotnet = EditorPrefs.GetString("ENC.dotnetPath", "dotnet");
            psi = new System.Diagnostics.ProcessStartInfo(dotnet, $"\"{dll}\" " + args);
        }
        else { Debug.LogError("[Factory] converter missing: no glbconv.exe or glbconv.dll in " + tools); return false; }

        psi.UseShellExecute = false; psi.RedirectStandardOutput = true; psi.RedirectStandardError = true; psi.CreateNoWindow = true;
        try
        {
            using (var p = System.Diagnostics.Process.Start(psi))
            {
                if (!RunBounded(p, ProcTimeoutMs, out string o, out string e))
                { Debug.LogError($"[Factory] a bake sub-process timed out (~{ProcTimeoutMs / 1000}s) and was killed (stuck process or over-heavy model)."); return false; }
                if (!string.IsNullOrWhiteSpace(o)) Debug.Log("[glbconv] " + o.Trim());
                if (!string.IsNullOrWhiteSpace(e)) Debug.LogWarning("[glbconv] " + e.Trim());
                return p.ExitCode == 0;
            }
        }
        catch (OperationCanceledException) { throw; }   // a bake-test cancel passes through every wrapper (review of 610711c)
        catch (Exception ex) { Debug.LogError("[Factory] could not run converter ('" + psi.FileName + "'): " + ex.Message + "\n(GLB path uses Tools/glbconv/glbconv.exe; the dev fallback needs a dotnet on PATH or EditorPrefs 'ENC.dotnetPath'.)"); return false; }
    }

    // Hard cap on any Blender/glbconv shell-out (ms). A stuck child (bad model, driver stall, a modal dialog it shows
    // despite --background) would otherwise block the editor's main thread on the pipe read FOREVER; this kills it and
    // fails the bake cleanly instead. 3 min is well above any legit bake (they finish in seconds); bump it if a genuinely
    // heavy decimation on a slow machine ever trips it.
    const int ProcTimeoutMs = 180000;

    // Run an already-configured redirected process with that hard timeout. BOTH streams are drained on pool threads
    // (reading stdout-then-stderr on this thread deadlocks: the child fills its ~4KB stderr pipe buffer, blocks writing,
    // never exits, stdout never EOFs, and we hang forever). The wait is bounded, so a hung child can't freeze the editor.
    // Returns false (after killing the child) on timeout; otherwise the process has exited and stdout/stderr are filled.
    internal static bool RunBounded(System.Diagnostics.Process p, int timeoutMs, out string stdout, out string stderr)
        => RunBounded(p, timeoutMs, out stdout, out stderr, out _);

    internal static bool RunBounded(System.Diagnostics.Process p, int timeoutMs, out string stdout, out string stderr, out bool pipesDrained)
    {
        stdout = ""; stderr = ""; pipesDrained = false;
        var outTask = System.Threading.Tasks.Task.Run(() => p.StandardOutput.ReadToEnd());
        var errTask = System.Threading.Tasks.Task.Run(() => p.StandardError.ReadToEnd());
        var sw = System.Diagnostics.Stopwatch.StartNew();
        // SLICED wait instead of one blocking WaitForExit: a Blender step runs for MINUTES, and the bake-test
        // progress bars sat frozen the whole time ("it still could be improved if it was more smooth"). Waiting in
        // 250 ms slices lets the heartbeat re-render the bars with live elapsed time between slices — a no-op
        // outside a bake-test run, so a Factory-button bake behaves exactly as before. Same timeout semantics.
        bool exited = false;
        while (sw.ElapsedMilliseconds < timeoutMs)
        {
            if (p.WaitForExit(250)) { exited = true; break; }
            try { BakeTestRunnerWindow.Progress.Heartbeat(); } catch { }   // cosmetic — must never kill a bake
            // a bake-test run the user cancelled (the bar's Cancel button, read by Heartbeat): kill the step now rather
            // than let a minutes-long Blender finish first. Outside a run CancelRequested is never set (2026-09-17).
            if (BakeTestRunnerWindow.Progress.CancelRequested) { try { p.Kill(); } catch { } BakeTestRunnerWindow.Progress.ThrowIfCancelled(); }   // killed by the user: a CANCEL, never a "timed out" failure (review of 8cff051)
        }
        if (!exited && !p.WaitForExit(0)) { try { p.Kill(); } catch { } return false; }   // the process itself hung -> killed
        // E4: WaitForExit(timeout) returns as soon as the PROCESS exits, but stdout/stderr stay open until EVERY handle to
        // their write end is closed — including one a grandchild (a Blender helper) may have inherited. ReadToEnd only
        // returns at pipe EOF, so awaiting the drain tasks UNBOUNDED (the old GetResult()) could hang the editor main
        // thread forever — the exact freeze this timeout exists to prevent. Bound the drain to the remaining budget too;
        // on timeout, take whatever was captured and move on (the process already exited cleanly).
        int remaining = Math.Max(3000, timeoutMs - (int)sw.ElapsedMilliseconds);
        bool drained; try { drained = System.Threading.Tasks.Task.WaitAll(new[] { outTask, errTask }, remaining); } catch { drained = true; }
        stdout = outTask.Status == System.Threading.Tasks.TaskStatus.RanToCompletion ? outTask.Result : "";
        stderr = errTask.Status == System.Threading.Tasks.TaskStatus.RanToCompletion ? errTask.Result : "";
        pipesDrained = drained && outTask.Status == System.Threading.Tasks.TaskStatus.RanToCompletion && errTask.Status == System.Threading.Tasks.TaskStatus.RanToCompletion;
        if (!drained)
        {
            // reads are still blocked on an inherited-open pipe; don't hang. Observe any eventual fault (the caller
            // disposes the process, which closes the streams and makes the leaked ReadToEnd throw) so it isn't unobserved.
            outTask.ContinueWith(t => { var _ = t.Exception; }, System.Threading.Tasks.TaskContinuationOptions.OnlyOnFaulted);
            errTask.ContinueWith(t => { var _ = t.Exception; }, System.Threading.Tasks.TaskContinuationOptions.OnlyOnFaulted);
            Debug.LogWarning("[Factory] a bake sub-process exited but left its output pipe open (a grandchild likely inherited it); continued with partial output instead of hanging.");
        }
        return true;   // the process exited cleanly; report success even if a stray pipe kept us from fully draining it
    }

    // Locate blender.exe with zero config: explicit EditorPrefs override, else the newest install under Program Files,
    // else fall back to "blender" on PATH. So .blend import "just works" whenever Blender is installed.
    /// <summary>The editor-wide rig route for a recipe that says "" (EditorPrefs): "blender" until the GLB route has passed its
    /// Unity acceptance (the Bake Tests row), "csharp" after.</summary>
    public const string RigRouteDefaultPref = "HAF.RigRouteDefault";

    /// <summary>Whether an animated bake takes the GLB route (BlenderRigAnimInProcess) for a recipe's rigRoute: "csharp" yes,
    /// "blender" no, "" the editor's default. A shape the port names goes to Blender whatever this says.</summary>
    public static bool UseGlbRigRoute(string rigRoute)
    {
        string r = (rigRoute ?? "").Trim();
        if (r == "csharp") return true;
        if (r == "blender") return false;
        return EditorPrefs.GetString(RigRouteDefaultPref, "blender") == "csharp";
    }

    public static string FindBlender()
    {
        // Neutral key first; the historical "ENC.blenderPath" still read so an existing setup keeps working.
        string pref = EditorPrefs.GetString("HAF.BlenderPath", "");
        if (string.IsNullOrEmpty(pref)) pref = EditorPrefs.GetString("ENC.blenderPath", "");
        if (!string.IsNullOrEmpty(pref) && File.Exists(pref)) return pref;
        foreach (var root in new[] { @"C:\Program Files\Blender Foundation", @"C:\Program Files (x86)\Blender Foundation" })
        {
            if (!Directory.Exists(root)) continue;
            var exe = Directory.GetDirectories(root, "Blender*")
                .Select(d => Path.Combine(d, "blender.exe")).Where(File.Exists)
                .OrderByDescending(p => p).FirstOrDefault();   // newest version folder wins ("Blender 5.1" > "Blender 4.2")
            if (exe != null) return exe;
        }
        return BlenderExecutable.FindOnPath(Environment.GetEnvironmentVariable("PATH")) ?? "blender";
    }

    public static bool BlenderAvailable()
    {
        string b = FindBlender();
        return File.Exists(b);
    }

    // prep_model.py — strip named objects (+ their children) AND/OR per-object quadric-decimate to ~targetTris, all in
    // ONE headless Blender session, exporting a single GLB the Factory then bakes. This replaces the old two-pass
    // strip-then-reduce (two Blender startups + an intermediate GLB round-trip) with one, cutting ~24% off a heavy
    // model's Blender time. substrings "" = skip strip; targetTris <= 0 = skip reduce (so either step can run alone).
    // Source (pre-decimation) triangle count of the LAST prep run, parsed from prep_model.py's
    // "PREP reduce: tris <before> -> <after>" line, or the in-process prep's own count. -1 = no reduce was asked or the prep failed
    // (a model under the ceiling still reports its count: the ratio is 1 then).
    internal static int LastPrepSourceTris = -1;

    /// <summary>prep_model.py's strip and reduce in this process (BlenderPrep), for a .glb/.gltf source and a reduce target.
    /// True when the prepared file is written; false with the reason Blender has to do it - a shape BlenderPrep names
    /// (Result.Fallback), an input the C# reader refuses, or anything that went wrong here: Blender's prep is the
    /// reference, so a failure of this path never fails the bake. Logs what prep_model.py logs.</summary>
    sealed class StaticPreparation : IDisposable
    {
        public readonly string Path;

        public StaticPreparation(string name) =>
            Path = System.IO.Path.Combine(System.IO.Path.GetTempPath(), name + "_" + Guid.NewGuid().ToString("N") + "_prepped.glb");

        public bool Run(string source, string strip, int target, out string error)
        {
            error = null;
            if (PrepInProcess(source, Path, strip ?? "", target, out string useBlender)) return true;
            if (!BlenderAvailable())
            {
                error = "model prep (strip / reduce): " + useBlender +
                    ". That leaves this model to Blender, which is not installed (it is auto-detected, or set EditorPrefs 'HAF.BlenderPath').";
                return false;
            }
            Debug.Log("[Factory] model prep: using Blender because " + useBlender + ".");
            if (PrepViaBlender(source, Path, strip ?? "", target)) return true;
            error = "model prep (strip / reduce) failed (see console)";
            return false;
        }

        public void Dispose() => DeleteTemporaryFbxGlb(Path);
    }

    internal static bool PrepInProcess(string src, string outGlb, string substrings, int targetTris, out string useBlender)
    {
        useBlender = null; LastPrepSourceTris = -1;
        string ext = Path.GetExtension(src ?? "").ToLowerInvariant();
        if (!HafModelLoader.CanRead(src)) { useBlender = HafModelLoader.NotReadable; return false; }
        if (targetTris <= 0) { useBlender = "no reduce is asked (a strip alone keeps instanced meshes shared in Blender, which the C# prep does not model)"; return false; }
        if (!File.Exists(src)) { useBlender = "the model file is not there"; return false; }   // PrepViaBlender reports it
        var sw = System.Diagnostics.Stopwatch.StartNew();
        try
        {
            // Cooperatively bound the prep and poll Bake Tests cancellation during stages and the collapse loop.
            // Keep this on the editor thread: the port's arithmetic and Unity progress UI run in their usual runtime.
            long nextPoll = 0;
            void Checkpoint()
            {
                long elapsed = sw.ElapsedMilliseconds;
                if (elapsed < nextPoll) return;
                nextPoll = elapsed + 250;
                try { BakeTestRunnerWindow.Progress.Heartbeat(); } catch { }   // cosmetic, as in RunBounded
                BakeTestRunnerWindow.Progress.ThrowIfCancelled();
                if (elapsed >= ProcTimeoutMs) throw new TimeoutException("the in-process prep exceeded " + ProcTimeoutMs / 1000 + " seconds");
            }
            if (!QuietDialogs) EditorUtility.DisplayProgressBar("Model Factory", "Preparing " + Path.GetFileName(src) + " in process (strip / reduce)...", 0.2f);
            Checkpoint();
            var model = HafModelLoader.Read(src, out string leave);
            if (model == null) { useBlender = leave; return false; }
            Checkpoint();
            var r = BlenderPrep.Prepare(model, targetTris, strip: substrings ?? "", checkpoint: Checkpoint);
            if (r.Model == null) { useBlender = r.Fallback ?? "the C# prep gave no file"; return false; }
            Checkpoint();
            GlbWriter.Write(r.Model, outGlb);   // a temporary file, then a replace: never half a file
            sw.Stop();
            LastPrepSourceTris = (int)Math.Min(int.MaxValue, r.SourceTriangles);
            if (r.StripSubstrings.Count > 0)
            {
                var removed = r.Stripped.OrderBy(x => x, StringComparer.Ordinal).ToList();
                Debug.Log($"[prep] PREP strip: removed {removed.Count} object(s) for [{string.Join(", ", r.StripSubstrings)}]: {string.Join(", ", removed.Take(50))}");
                if (removed.Count == 0) Debug.LogWarning($"[prep] PREP WARNING: no object name matched [{string.Join(", ", r.StripSubstrings)}] — nothing was stripped (check the names)");
            }
            Debug.Log($"[prep] PREP reduce: tris {r.SourceTriangles} -> {r.Triangles} (target {targetTris}, ratio {r.Ratio.ToString("0.0000", System.Globalization.CultureInfo.InvariantCulture)})   (C#, in-process, {sw.Elapsed.TotalSeconds.ToString("0.00", System.Globalization.CultureInfo.InvariantCulture)}s)");
            return true;
        }
        catch (OperationCanceledException) { throw; }   // a bake-test cancel passes through every wrapper
        catch (Exception e)
        {
            try { if (File.Exists(outGlb)) File.Delete(outGlb); } catch { }
            LastPrepSourceTris = -1;
            // the C# reader deliberately refuses what it cannot interpret (Draco, a missing image): that is an ordinary reason
            if (e is InvalidDataException || e is NotSupportedException) useBlender = "the C# reader cannot handle this input: " + e.Message;
            else { useBlender = "the C# prep failed (" + e.GetType().Name + ": " + e.Message + ")"; Debug.LogWarning("[Factory] the in-process model prep failed on " + src + "; Blender does it instead.\n" + e); }
            return false;
        }
        finally { if (!QuietDialogs) EditorUtility.ClearProgressBar(); }
    }

    internal static bool PrepViaBlender(string src, string outGlb, string substrings, int targetTris)
    {
        LastPrepSourceTris = -1;
        if (!File.Exists(src)) { Debug.LogError("[Factory] prep: model file not found: " + src); return false; }
        string proj = Directory.GetParent(Application.dataPath).FullName;
        string script = HafPackageContext.ToolPath("prep_model.py");
        if (!File.Exists(script)) { Debug.LogError("[Factory] bundled prep_model.py missing: " + script); return false; }
        string blender = FindBlender();
        var psi = new System.Diagnostics.ProcessStartInfo(blender,
            $"{BakerRules.BlenderScript(script)} -- \"{src}\" \"{outGlb}\" \"{substrings ?? ""}\" {Mathf.Max(0, targetTris)}")
        { UseShellExecute = false, RedirectStandardOutput = true, RedirectStandardError = true, CreateNoWindow = true };
        try
        {
            if (File.Exists(outGlb)) File.Delete(outGlb);
            using (var p = System.Diagnostics.Process.Start(psi))
            {
                if (!RunBounded(p, ProcTimeoutMs, out string o, out string e))
                { Debug.LogError($"[Factory] model prep timed out (~{ProcTimeoutMs / 1000}s) and was killed (stuck process or over-heavy model)."); return false; }
                if (!string.IsNullOrWhiteSpace(o)) Debug.Log("[prep] " + o.Trim());
                if (!string.IsNullOrWhiteSpace(e)) Debug.LogWarning("[prep] " + e.Trim());
                var m = System.Text.RegularExpressions.Regex.Match(o ?? "", @"PREP reduce: tris (\d+) -> \d+");
                if (m.Success && int.TryParse(m.Groups[1].Value, out int srcTris)) LastPrepSourceTris = srcTris;
                if (p.ExitCode != 0 || !File.Exists(outGlb))
                {
                    // the script's own reason ("PREP_ERR ...") rode inside the info-level [prep] dump above - raise it into the error
                    string why = o?.Split('\n').LastOrDefault(l => l.Contains("PREP_ERR"))?.Trim();
                    Debug.LogError("[Factory] Blender prep " + (File.Exists(outGlb) ? "FAILED" : "produced no GLB") + " (exit " + p.ExitCode + ")." + (why != null ? "\nREASON: " + why : ""));
                    return false;
                }
                return true;
            }
        }
        catch (OperationCanceledException) { throw; }   // a bake-test cancel passes through every wrapper (review of 610711c)
        catch (Exception ex) { Debug.LogError("[Factory] could not run Blender prep ('" + blender + "'): " + ex.Message); return false; }
    }

    // Convert a .blend to GLB via headless Blender + the bundled export script, so the normal GLB path can take over.
    /// <summary>The native FBX reader's model of `src` written as a GLB under the temp folder (step 6e): true with its path;
    /// false with the reason it is left - a shape the reader names, or a file it refuses (Unity's importer then).</summary>
    static bool FbxInProcessToGlb(string src, string name, out string glb, out string leave)
    {
        glb = null; leave = null;
        try
        {
            var m = HafModelLoader.Read(src, out leave);
            if (m == null) return false;
            glb = Path.Combine(Path.GetTempPath(), name + "_" + Guid.NewGuid().ToString("N") + "_fromfbx.glb");
            GlbWriter.Write(m, glb);
            return true;
        }
        catch (OperationCanceledException) { DeleteTemporaryFbxGlb(glb); throw; }
        catch (Exception e) when (e is InvalidDataException || e is NotSupportedException) { DeleteTemporaryFbxGlb(glb); glb = null; leave = "the C# reader cannot handle this input: " + e.Message; return false; }
        catch (Exception e) { DeleteTemporaryFbxGlb(glb); glb = null; leave = "the native FBX read failed (" + e.GetType().Name + ": " + e.Message + ")"; return false; }
    }

    static void DeleteTemporaryFbxGlb(string path)
    {
        if (path != null) try { File.Delete(path); } catch { }   // best effort: never mask conversion failure or cancellation
    }

    sealed class StaticConversion : IDisposable
    {
        string directory;

        public bool HasOutputDirectory => directory != null;

        public string OutputDirectory => directory ??=
            Directory.CreateDirectory(Path.Combine(Path.GetTempPath(), "haf-static-" + Guid.NewGuid().ToString("N"))).FullName;

        public void Dispose()
        {
            if (directory != null)
                try { Directory.Delete(directory, true); } catch (IOException) { } catch (UnauthorizedAccessException) { }
        }
    }

    static void DeleteExtractionFile(string path)
    {
        File.Delete(path);
        File.Delete(path + ".meta");
    }

    /// <summary>Creates a temporary GLB with the cloth on its own materials. The caller deletes the copy.</summary>
    static string MarkFlagSource(string glb, string name, bool flags, HashSet<int> markedMaterials, HashSet<int> markedBanners, out bool cacheExtraction)
    {
        cacheExtraction = true;
        string log = $"[Factory] {name} flags in the owner's colour";
        try
        {
            var marked = EmpireFlagGlb.Mark(File.ReadAllBytes(glb), flags);
            foreach (string note in marked.Notes) Debug.LogWarning($"{log}: {note}.");
            int flagPieces = marked.Pieces - marked.BannerPieces, flagFaces = marked.Faces - marked.BannerFaces;
            // the box asked for the flags and none was marked: say why (a banner needs no box and no word when absent)
            if (flags && flagPieces == 0 && marked.BannerPieces > 0)
                Debug.Log($"{log}: the box is ticked and no Flag pieces could be marked, so only the banners take the owner's colour.");
            if (flags && flagPieces == 0 && marked.BannerPieces == 0 && marked.Notes.Count == 0)
                Debug.LogWarning(marked.HasFlagBone
                    ? $"{log}: the model file has a Flag bone but no face rides it. Mark the flag as Flag in the Vehicle Lab and generate again."
                    : $"{log}: the model file has no Flag bone, so no flag is tinted. Mark the flag as Flag in the Vehicle Lab, generate, and bake that file.");
            if (marked.HasBannerBone && marked.BannerPieces == 0 && marked.Notes.Count == 0)
                Debug.LogWarning($"{log}: the model has a Banner joint but no complete piece weighted to it. Check the Banner role in the Vehicle Lab and generate the rig again.");
            if (marked.Glb == null) return null;
            string path = Path.Combine(Path.GetTempPath(), name + "_" + Guid.NewGuid().ToString("N") + "_flagged.glb");
            try { File.WriteAllBytes(path, marked.Glb); }
            catch { DeleteTemporaryFbxGlb(path); throw; }   // a write that fails midway leaves no partial copy behind
            markedMaterials.UnionWith(marked.MaterialIndices);
            markedBanners.UnionWith(marked.BannerMaterialIndices);
            if (flagPieces > 0)
                Debug.Log($"{log}: {flagFaces:N0} face(s) in {flagPieces} piece(s) ride the Flag bone; they take material(s) of their own [{string.Join(", ", marked.Materials)}]");
            if (marked.BannerPieces > 0)
                Debug.Log($"{log}: {marked.BannerFaces:N0} face(s) in {marked.BannerPieces} piece(s) ride the Banner bone; they take material(s) of their own [{string.Join(", ", marked.BannerMaterials)}] and always the owner's colour");
            return path;
        }
        catch (OperationCanceledException) { throw; }
        catch (Exception e)
        {
            cacheExtraction = false;
            Debug.LogWarning($"{log}: the flag could not be marked in the model file ({e.Message}). The bake goes on without it.");
            return null;
        }
    }

    /// <summary>
    /// The flag mask of a static bake covers the atlas cells of the marked materials.
    /// </summary>
    static Texture2D StaticFlagMask(Texture2D atlas, string name, BakeConfig cfg, Rect[] cells, bool[] tintCells)
    {
        string log = $"[Factory] {name} flags in the owner's colour";
        if (cfg.convertGrid > 0 || cfg.heightUV)
        {
            Debug.LogWarning(cfg.convertGrid > 0
                ? $"{log}: Convert grid above 0 merges the materials. Use Convert grid 0 to keep a flag cell."
                : $"{log}: Height-based UVs replace the model's texture coordinates, so the flag's atlas cell is not sampled and nothing is tinted.");
            return null;
        }
        if (cells == null || cells.Length != tintCells.Length || !tintCells.Any(tinted => tinted))
        {
            Debug.LogWarning($"{log}: the extraction has no packed flag or banner cell. Choose a Vehicle Lab .glb with a part marked Flag or Banner.");
            return null;
        }
        return EmpireFlagBake.ApplyCells(cells, tintCells, atlas, name);
    }

    /// <summary>Blender's own FBX import and glTF export of `fbx` into `outGlb` (Tools/fbx_export.py, every option at its default):
    /// the file the native reader's model is held to, the rig-slim row's oracle source for an .fbx entry.</summary>
    internal static bool ConvertFbxToGlbViaBlender(string fbx, string outGlb)
    {
        string script = HafPackageContext.ToolPath("fbx_export.py");
        if (!File.Exists(script)) { Debug.LogError("[Factory] bundled fbx exporter missing: " + script); return false; }
        string blender = FindBlender();
        var psi = new System.Diagnostics.ProcessStartInfo(blender, $"{BakerRules.BlenderScript(script)} -- \"{fbx}\" \"{outGlb}\"")
        { UseShellExecute = false, RedirectStandardOutput = true, RedirectStandardError = true, CreateNoWindow = true };
        try
        {
            if (File.Exists(outGlb)) File.Delete(outGlb);
            using (var p = System.Diagnostics.Process.Start(psi))
            {
                if (!RunBounded(p, ProcTimeoutMs, out string o, out string e))
                { Debug.LogError($"[Factory] Blender's FBX export timed out (~{ProcTimeoutMs / 1000}s) and was killed."); return false; }
                if (!string.IsNullOrWhiteSpace(e)) Debug.LogWarning("[blender] " + e.Trim());
                if (p.ExitCode != 0) { Debug.LogError("[Factory] Blender's FBX export failed (exit " + p.ExitCode + ")\n" + o); return false; }
            }
        }
        catch (OperationCanceledException) { throw; }   // RunBounded killed the process: preserve the user's cancellation
        catch (Exception e) { Debug.LogError("[Factory] Blender's FBX export could not run: " + e.Message); return false; }
        return File.Exists(outGlb);
    }

    static bool ConvertBlend(string blend, string outGlb)
    {
        string proj = Directory.GetParent(Application.dataPath).FullName;
        string script = HafPackageContext.ToolPath("blend_export.py");
        if (!File.Exists(script)) { Debug.LogError("[Factory] bundled blend exporter missing: " + script); return false; }
        string blender = FindBlender();
        var psi = new System.Diagnostics.ProcessStartInfo(blender, $"\"{blend}\" {BakerRules.BlenderScript(script)} -- \"{outGlb}\"")
        { UseShellExecute = false, RedirectStandardOutput = true, RedirectStandardError = true, CreateNoWindow = true };
        try
        {
            if (File.Exists(outGlb)) File.Delete(outGlb);
            using (var p = System.Diagnostics.Process.Start(psi))
            {
                if (!RunBounded(p, ProcTimeoutMs, out string o, out string e))
                { Debug.LogError($"[Factory] a bake sub-process timed out (~{ProcTimeoutMs / 1000}s) and was killed (stuck process or over-heavy model)."); return false; }
                if (!string.IsNullOrWhiteSpace(o)) Debug.Log("[blender] " + o.Trim());
                if (!string.IsNullOrWhiteSpace(e)) Debug.LogWarning("[blender] " + e.Trim());
                if (p.ExitCode != 0 || !File.Exists(outGlb)) { Debug.LogError("[Factory] Blender produced no GLB (exit " + p.ExitCode + ")."); return false; }
                return true;
            }
        }
        catch (OperationCanceledException) { throw; }   // a bake-test cancel passes through every wrapper (review of 610711c)
        catch (Exception ex) { Debug.LogError("[Factory] could not run Blender ('" + blender + "'): " + ex.Message + "\nInstall Blender, or set EditorPrefs 'HAF.BlenderPath' to blender.exe."); return false; }
    }

    internal static string AmplitudeGuid(UnityEngine.Object asset)
    {
        var adbType = AppDomain.CurrentDomain.GetAssemblies().SelectMany(SafeTypes)
            .FirstOrDefault(t => t.FullName == "Amplitude.Framework.Asset.AssetDatabase");
        var getGuid = adbType?.GetMethod("GetAssetGUID", new[] { typeof(UnityEngine.Object) });
        var g = getGuid?.Invoke(null, new object[] { asset });
        if (g == null) return "";
        var bf = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance;
        object A = g.GetType().GetField("a", bf)?.GetValue(g), B = g.GetType().GetField("b", bf)?.GetValue(g),
               Cc = g.GetType().GetField("c", bf)?.GetValue(g), D = g.GetType().GetField("d", bf)?.GetValue(g);
        return $"{A},{B},{Cc},{D}";
    }

    static BakeResult Fail(string msg) { Debug.LogError("[Factory] " + msg); return new BakeResult { ok = false, error = msg }; }

    // Invoke a required reflected SDK method, or report failure. A missing method (Amplitude API rename) must NOT silently
    // no-op via `?.Invoke` and let the bake ship an empty asset with ok=true — the caller returns Fail(err) instead.
    static bool InvokeReq(Type t, string name, Type[] sig, object target, object[] args, out string err)
    {
        var m = t?.GetMethod(name, sig);
        if (m == null) { err = $"reflected SDK method not found: {(t == null ? "?" : t.Name)}.{name} — Amplitude API changed? Bake aborted (nothing written)."; return false; }
        m.Invoke(target, args);
        err = null;
        return true;
    }
    static Type[] SafeTypes(Assembly a) { try { return a.GetTypes(); } catch (ReflectionTypeLoadException e) { return e.Types.Where(t => t != null).ToArray(); } catch { return Array.Empty<Type>(); } }

    [Serializable] class GltfNameNode { public string name; }
    [Serializable] class GltfNameDoc { public GltfNameNode[] nodes; }
    // Object/node names in a GLB/glTF model, for the Strip-parts Pick. Editor-side, so UnityEngine.JsonUtility is fine
    // (its empty-result quirk is only the GAME's Mono runtime). Other formats -> empty (type names by hand). Drops the
    // glTF "Object_NN" import wrappers and dedupes, so the Pick list is the meaningful part names.
    public static string[] ListModelObjectNames(string modelFile)
    {
        if (string.IsNullOrWhiteSpace(modelFile) || !File.Exists(modelFile)) return new string[0];
        string ext = Path.GetExtension(modelFile).ToLowerInvariant();
        try
        {
            string json;
            if (ext == ".glb")
            {
                var b = File.ReadAllBytes(modelFile);
                if (b.Length < 20) return new string[0];
                int jsonLen = BitConverter.ToInt32(b, 12);
                json = System.Text.Encoding.UTF8.GetString(b, 20, Mathf.Min(jsonLen, b.Length - 20));
            }
            else if (ext == ".gltf") json = File.ReadAllText(modelFile);
            else return new string[0];
            var doc = JsonUtility.FromJson<GltfNameDoc>(json);
            if (doc == null || doc.nodes == null) return new string[0];
            return doc.nodes.Where(n => n != null && !string.IsNullOrEmpty(n.name)
                                        && !n.name.StartsWith("Object_", StringComparison.OrdinalIgnoreCase))
                            .Select(n => n.name).Distinct().OrderBy(s => s).ToArray();
        }
        catch (OperationCanceledException) { throw; }   // a bake-test cancel passes through every wrapper (review of 610711c)
        catch (Exception e) { Debug.LogWarning("[Factory] list object names: " + e.Message); return new string[0]; }
    }
}
