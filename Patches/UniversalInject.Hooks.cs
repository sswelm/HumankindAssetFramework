using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text.RegularExpressions;
using BepInEx;
using HarmonyLib;
using Newtonsoft.Json.Linq;             // provided by the game (mod.io); robust registry parse where JsonUtility no-ops in the game runtime

namespace HumankindAssetFramework
{
    // The load-seam seal, deliberately OUTSIDE any [HarmonyPatch] class: LoadSeamTests exercises Step, and merely
    // touching a Harmony-attributed type from the test host loads HarmonyLib, whose runtime StackTrace fix then
    // breaks Exception.ToString on dynamic frames — failing UNRELATED tests by ordering luck (CI caught
    // PollIsolationTests NRE'ing inside StackTraceFixes.GetMethodFix, 2026-09-02, while the same suite passed
    // locally). Tests must be able to reach the seal without waking Harmony.
    internal static class LoadSeam
    {
        // A throwing step must neither propagate (this runs inside the game's own load path) nor stop later steps.
        internal static void Step(string what, Action a)
        {
            try { a(); }
            catch (Exception e) { Plugin.Log?.LogError($"[Uni] load-seam step '{what}' FAILED — the remaining steps still run, but this session's {what} may be degraded: {e}"); }
        }
    }

    [HarmonyPatch]
    internal static class UniRegisterHook
    {
        static MethodBase TargetMethod()
        {
            var t = GameBinding.AnimationManager;
            return t != null ? AccessTools.Method(t, "AnimationLoad") : null;
        }
        static bool hookLogged;
        // THE LOAD SEAM, SEALED PER STEP (review 2026-09-02): this postfix rides the game's own AnimationLoad — the
        // most critical once-per-session chain in the plugin — and was its LAST unguarded call chain (an AUDITED
        // fact, not an assertion — the previous "only unguarded body" comment below was never verified and was
        // false: all ~40 other patch bodies were checked this date and each opens with try or delegates to a
        // whole-body-sealed callee): one throw
        // inside the re-arm aborted registration, the formation apply AND preflight for the whole session, then
        // propagated into the game's load path. Each step now fails alone and LOUD, and the rest still run — they
        // tolerate a degraded predecessor (registration latches lazily, preflight validates whatever exists). The
        // seal lives HERE, at the hook, so it holds structurally even if a callee's internal guard regresses.
        static void Postfix(object __instance)
        {
            if (!hookLogged) { hookLogged = true; Plugin.Diag("[Uni] UniRegisterHook POSTFIX fired"); }
            Prober.AnimMgr = __instance;
            LoadSeam.Step("model re-arm", () => UniversalInject.RearmModelRegistration());
            LoadSeam.Step("registration", () => UniversalInject.EnsureRegistered(__instance));
            LoadSeam.Step("formation overrides", FormationOverride.OnAnimationLoad);
            LoadSeam.Step("preflight", UniversalInject.RunPreflight);   // pre-flight AFTER registration: skeletons + clip ids exist to validate against
        }
    }

    [HarmonyPatch]
    internal static class UniRepointHook
    {
        static MethodBase TargetMethod()
        {
            var addon = GameBinding.PresentationPawnDefinitionAddOn;
            var animMgr = GameBinding.AnimationManager;
            return (addon != null && animMgr != null) ? AccessTools.Method(addon, "Load", new[] { animMgr }) : null;
        }
        // Sealed like UniRegisterHook (both callees also guard internally — this is the structural layer): a throw
        // here would break the game's own PresentationPawnDefinitionAddOn.Load. Fires per definition, so log once.
        static void Postfix(object __instance, object __0)
        {
            try { UniversalInject.RepointMatch(__instance, __0); FormationOverride.MaybeScaleFragments(__instance, __0); }
            catch (Exception e) { Plugin.LogOnceWarning("repoint-hook-seal", "[Uni] repoint hook FAILED (sealed, logged once): " + e); }
        }
    }

    // muzzleBone: the donor's fire clip fires the muzzle flash from ITS weapon socket (e.g. an AA gun's "Canon"); that bone
    // name is absent on our renamed rig, so AlterationFireProjectile falls back to the pawn root + the donor's offset and the
    // flash lands off-side. Redirect the bone lookup to OUR muzzle bone. A PREFIX so we skip the original ONLY on the
    // donor-name miss (no "Unable to find bone …" log spam); every real lookup and every non-muzzle unit runs untouched.
    // Returns a TRS (value type) — read/written as boxed object (the plugin's established boxed-TRS pattern, see ObjectSpace).
    [HarmonyPatch]
    internal static class Hk_MuzzleRelocate
    {
        static MethodBase _getBoneTRS;
        static MethodBase TargetMethod()
        {
            var t = GameBinding.PresentationSubPawn;
            _getBoneTRS = t != null ? AccessTools.Method(t, "GetBoneTRS", new[] { typeof(string) }) : null;
            return _getBoneTRS;
        }
        static bool Prefix(object __instance, string boneName, ref object __result)
            => !UniversalInject.MuzzleRedirect(__instance, boneName, _getBoneTRS, ref __result);
        // battle-turn: while the pawn's strike aim override is live, every TRS handed out is rotated onto the
        // true bearing — muzzle smoke, flash and the shell's fire-time recapture all align with the visible barrel.
        static void Postfix(object __instance, ref object __result)
            => UniversalInject.AimRotateBoneTRS(__instance, __result);
    }

    // Per-pawn-per-frame: after the game writes a PawnEntry, let us override its pose for our animated models.
    [HarmonyPatch]
    internal static class UniPawnPoseHook
    {
        static MethodBase TargetMethod()
        {
            var t = GameBinding.PawnManager;
            return t != null ? AccessTools.Method(t, "AddPawnEntry") : null;
        }
        static void Postfix(object __instance)   // timed per pawn-add (FrameCost): vanilla pawns (the early-out path) and OUR pawns (the full pose path) in separate buckets
        { long t0 = FrameCost.Begin(); UniversalInject.OnPawnAdded(__instance); FrameCost.End(UniversalInject.lastPawnMatched ? FrameCost.PoseOurs : FrameCost.PoseHook, t0); }
    }

    // Live trace of every Wwise PostEvent — see exactly what the game posts on the AUDIBLE vanilla unit's emitter vs
    // ours during a move. Gated behind UniversalInject.AudioTraceOn (+ name filter), toggled from the F8 window, so it's
    // free until enabled. The recipe extracted here is what we reproduce to give our units real movement sound.
    // SILENCE-BY-EVENT-NAME: a Prefix on the SAME service sink the trace watches. Any posted event whose name contains a
    // configured substring (Audio/SilenceAudioEvents) is dropped (return false = skip the original post). No-op while the
    // config is empty (ShouldSilenceEvent fast-returns). The POC building block for era-audio: silence the wrong sound,
    // then (later) post the right one.
    [HarmonyPatch]
    internal static class Hk_SilenceEvents
    {
        static MethodBase TargetMethod()
        {
            var t = GameBinding.AudioManager;
            return t?.GetMethods().FirstOrDefault(m => m.Name == "PostEvent"
                && m.GetParameters().Length == 2
                && m.GetParameters()[0].ParameterType.Name == "AudioEventHandle"
                && m.GetParameters()[1].ParameterType.Name == "AudioEntityGUID");
        }
        static bool Prefix(object __0)
        {
            try { if (__0 is UnityEngine.Object eo && eo != null && UniversalInject.ShouldSilenceEvent(eo.name)) return false; }
            catch { }
            return true;
        }
    }

    [HarmonyPatch]
    internal static class Hk_AudioTrace
    {
        // Patch the SERVICE-level sink AudioManager.PostEvent(AudioEventHandle, AudioEntityGUID): both emitter sounds AND
        // service-direct sounds (the unit voice, etc.) funnel through here, so it enumerates the FULL sound palette a unit
        // uses — including whatever path the audible engine actually takes (the emitter-level trace only saw the idle).
        static MethodBase TargetMethod()
        {
            var t = GameBinding.AudioManager;
            return t?.GetMethods().FirstOrDefault(m => m.Name == "PostEvent"
                && m.GetParameters().Length == 2
                && m.GetParameters()[0].ParameterType.Name == "AudioEventHandle"
                && m.GetParameters()[1].ParameterType.Name == "AudioEntityGUID");
        }
        static void Postfix(object __0)
        {
            // Hot path: this runs on EVERY sound the game posts. Once we're not tracing and the fallback handles are all
            // captured, there is nothing to do — bail before any string work.
            try
            {
                if (!UniversalInject.AudioTraceOn && UniversalInject.StashedEngineHandle != null
                    && UniversalInject.StashedLoudHandle != null && UniversalInject.StashedStopHandle != null) return;
                if (!(__0 is UnityEngine.Object eo) || eo == null) return;
                string en = eo.name;
                // Auto-capture (free) the two engine sounds we replay: the idle loop, and the per-ship move-START one-shot
                // (e.g. 'Play_UNIT_Vehicles_StealthCorvette_Start' — the distinct engine sound the audible boats fire on move,
                // which our units never get because it takes the service path, not the emitter's PostEvent).
                if (UniversalInject.StashedEngineHandle == null && en.IndexOf("ModernBoat_Idle", StringComparison.OrdinalIgnoreCase) >= 0)
                    UniversalInject.StashedEngineHandle = __0;
                if (en.IndexOf("Vehicles", StringComparison.OrdinalIgnoreCase) >= 0 && en.IndexOf("_Start", StringComparison.OrdinalIgnoreCase) >= 0)
                { UniversalInject.StashedLoudHandle = __0; UniversalInject.StashedLoudName = en; }
                if (en.IndexOf("Vehicles", StringComparison.OrdinalIgnoreCase) >= 0 && en.IndexOf("_Stop", StringComparison.OrdinalIgnoreCase) >= 0)
                    UniversalInject.StashedStopHandle = __0;
                if (!UniversalInject.AudioTraceOn) return;
                if (UniversalInject.SeenEvents.Add(en)) Plugin.Diag($"[AudioTrace] NEW event: '{en}'");
            }
            // Sits inside the game's own audio call path — a destroyed handle whose .name throws must never break
            // AudioManager.PostEvent (review 2026-07-19). NOTE: this comment once claimed to mark "the ONLY unguarded
            // patch body" — that was false while UniRegisterHook's load chain ran bare (found 2026-09-02, now sealed).
            catch { }
        }
    }

    // EXPERIMENTAL — the DISTRICT injection axis (docs/District-Visuals.md). A district's on-map building is chosen by a
    // named visual-affinity slot (the district-side analogue of a unit's pawnDescription) resolved to a static FxMesh via
    // FxEvolverMaterial. We patch PresentationDistrict.UpdateLevelBuild (the moment the district builds its asset request
    // and calls SetChannel) and, ONLY for the one district named in config, either swap its affinity to another vanilla
    // one (zero-bake proof) or override the resolved mesh channel with our own baked FxEvolverMaterial GUID (custom model).
    // Scoped by ConstructibleDefinitionName, so the shared affinity every other district borrows is never touched.
    [HarmonyPatch]
    internal static class Hk_DistrictRepoint
    {
        static MethodBase TargetMethod()
        {
            var t = GameBinding.PresentationDistrict;
            // UpdateLevelBuild(HgFxAnchorComponent.EventNameEnum) — the district's own override (fires only for districts).
            return t?.GetMethods(BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly)
                    .FirstOrDefault(m => m.Name == "UpdateLevelBuild" && m.GetParameters().Length == 1);
        }
        // Prefix runs before the request is built, so the affinity swap feeds FillRequest.
        // __0 = the HgFxAnchorComponent.EventNameEnum arg. We stash the last real value so a forced re-resolve
        // (after the */District/Main cell fill lands) can replay a KNOWN-GOOD call instead of guessing the enum.
        // ConsumePendingDistrictReset FIRST on every district hook: a save-load's Sandbox.Load (possibly off-thread) only
        // FLAGS the district reset; the first district to build in the new world performs it here, on the main thread,
        // before anything binds — so the reset still beats the hooks (the Oracle incident) without a cross-thread Clear().
        static void Prefix(object __instance, object __0) { UniversalInject.ConsumePendingDistrictReset(); DistrictInject.CaptureLevelBuildEvent(__0); DistrictInject.DistrictDiag(__instance); DistrictInject.DistrictAffinitySwap(__instance); }
        // Postfix: after UpdateLevelBuild built the request/material — dumps + the registry-driven apply act here.
        static void Postfix(object __instance) { UniversalInject.ConsumePendingDistrictReset(); DistrictInject.DistrictDumpMaterial(__instance); DistrictInject.DistrictDumpSubMaterials(__instance); DistrictInject.DistrictApplyEntries(__instance); DistrictInject.DistrictGuidOverride(__instance); }
    }

    // EXPERIMENTAL — GROUND MATERIAL under a custom district ("maintained grass field"). PresentationDistrict
    // .UpdateGroundMaterial resolves the terrain paint from (Biome × affinity) and calls ApplyGroundMaterialDefinition;
    // our wonder's affinity has no row → bare sand. Postfix forces a chosen ground-material index for our districts.
    [HarmonyPatch]
    internal static class Hk_DistrictGroundMaterial
    {
        static MethodBase TargetMethod()
        {
            var t = GameBinding.PresentationDistrict;
            return t?.GetMethods(BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly)
                    .FirstOrDefault(m => m.Name == "UpdateGroundMaterial");
        }
        static void Postfix(object __instance) { UniversalInject.ConsumePendingDistrictReset(); DistrictInject.DistrictApplyGroundMaterial(__instance); }
    }

    // Ground-material index rewrite at the SINGLE choke point. UpdateGroundMaterial isn't the only caller of
    // ApplyGroundMaterialDefinition — deposit tiles re-resolve directly to natural terrain, reverting the postfix. This
    // PREFIX rewrites the index for our registered districts on EVERY call, so the paint holds (no re-assert, no twitch).
    // Also carries the DistrictDebug probe (what native tiles resolve to — the "deadzone" we wanted to match).
    [HarmonyPatch]
    internal static class Hk_GroundApplyProbe
    {
        static MethodBase TargetMethod()
        {
            var t = GameBinding.PresentationDistrict;
            return t?.GetMethods(BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly)
                    .FirstOrDefault(m => m.Name == "ApplyGroundMaterialDefinition" && m.GetParameters().Length == 1);
        }
        static bool Prefix(object __instance, ref int __0)
        {
            UniversalInject.ConsumePendingDistrictReset();
            DistrictInject.GroundApplyProbe(__instance, __0);            // log the ORIGINAL resolve first (native/deadzone)
            return DistrictInject.GroundApplyOverride(__instance, ref __0); // rewrite+run once, then SKIP redundant calls (false) so the blend settles
        }
    }

    // EXPERIMENTAL — HEXAGON SCULPTING under a custom wonder (the raised platform + strategic-zoom footprint).
    // PresentationDistrict.UpdateHexagonSculpting resolves the sculpt from the ArtificialWonder database; a custom
    // wonder's cell is empty -> flat, no footprint. Postfix forces a chosen index for our districts.
    [HarmonyPatch]
    internal static class Hk_DistrictHexSculpt
    {
        static MethodBase TargetMethod()
        {
            var t = GameBinding.PresentationDistrict;
            return t?.GetMethods(BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly)
                    .FirstOrDefault(m => m.Name == "UpdateHexagonSculpting");
        }
        static void Postfix(object __instance) { UniversalInject.ConsumePendingDistrictReset(); DistrictInject.DumpNativeHexSculpt(__instance); DistrictInject.DistrictApplyHexSculpt(__instance); }
    }

    // THE SPIKE PLAGUE (2026-07-26, first seen the day the 242-bone tank-destroyer shipped): every VISIBLE pawn
    // gets a per-frame slice of ONE shared animated-bone pool (PawnManager.animatedSkeletonEntry buffers, sized
    // from AnimationManager.skeletonBufferSize = 65,535 entries). High-bone custom skeletons (tread links: 242
    // bones/instance; mech: 240) x instances on a dense late-game map overflow the pool — slices past the end
    // read OTHER pawns' matrices, so random pawns (including VANILLA infantry) stretch into spikes, different
    // ones each frame ("twitching"). Bump the field BEFORE PawnManager.Load() creates the buffers from it; the
    // shader-side bound is set from the buffer's actual size, so both stay consistent.
    [HarmonyPatch]
    internal static class Hk_AnimatedBonePoolHeadroom
    {
        static MethodBase TargetMethod()
        {
            var t = GameBinding.PawnManager;
            return t?.GetMethod("Load", BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public);
        }
        static void Prefix()
        {
            // PawnManager.Load is the UNIVERSAL per-session seam: it fires on EVERY game session — save-load, in-session
            // reload, AND a New Game — unlike AnimationLoad (once per process) and Sandbox.Load (save-deserialize only).
            // Requesting the model re-arm here closes the New-Game gap: a new game after a load otherwise never
            // re-registers our skeletons into the rebuilt manager. Idempotent flag; coalesces with Sandbox.Load.
            UniversalInject.RequestReloadRearm();
            try
            {
                int target = Plugin.SkeletonBoneBudget != null ? Plugin.SkeletonBoneBudget.Value : 0;
                if (target <= 0) return;
                var am = GameBinding.AnimationManager;
                var inst = AccessTools.Property(am, "Instance")?.GetValue(null);
                if (inst == null) { Plugin.Log.LogWarning("[Bones] AnimationManager.Instance not ready — pool not enlarged."); return; }
                var f = AccessTools.Field(am, "skeletonBufferSize");
                if (f == null || f.FieldType != typeof(int)) { Plugin.Log.LogWarning("[Bones] skeletonBufferSize field not found."); return; }
                int cur = (int)f.GetValue(inst);
                if (cur >= target) return;
                f.SetValue(inst, target);
                Plugin.Diag($"[Bones] shared animated-bone pool: {cur} -> {target} entries (per-frame skinning budget for ALL pawns).");
            }
            catch (System.Exception ex) { Plugin.Log.LogError("[Bones] pool headroom: " + ex); }
        }
    }

    // EXPERIMENTAL (opt-in) — enlarge the shared 'Visual' GPU mesh buffer so custom district meshes fit even in a full
    // late-game city. ContentLayer.LoadEncodingVertexAndBuffer() creates the vertex buffer from baseVertexBufferSize; we
    // bump that field for the BIG layer (only, to avoid touching the tiny Emitter/default layers) by DistrictBufferHeadroom.
    [HarmonyPatch]
    internal static class Hk_DistrictBufferHeadroom
    {
        static MethodBase TargetMethod()
        {
            var layer = GameBinding.ContentLayer;
            return layer?.GetMethod("LoadEncodingVertexAndBuffer", BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public);
        }
        static void Prefix(object __instance)
        {
            try
            {
                var t = __instance.GetType();
                var nm = (t.GetProperty("Name", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic)?.GetValue(__instance)
                          ?? t.GetField("name", BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public)?.GetValue(__instance)) as string ?? "";

                // legacy single-purpose knob: enlarge only the building 'Visual' layer (where district meshes go)
                int extra = Plugin.DistrictBufferHeadroom != null ? Plugin.DistrictBufferHeadroom.Value : 0;
                if (extra > 0 && nm.IndexOf("Visual", StringComparison.OrdinalIgnoreCase) >= 0)
                    BumpIntField(__instance, "baseVertexBufferSize", extra, nm, "[District]");

                // generic per-layer overrides: "<layerName>:verts=+N,idx=+N,meshes=+N,maxtris=N;..." (BufferRules: the key
                // names ONE layer exactly, or a prefix with a trailing '*'; it was a substring until 2026-10-31, and
                // "MeshWithSkeleton" enlarged the unrelated layer of that name beside the pawn layer). verts/idx/meshes
                // ADD to buffer sizes; maxtris SETS the per-mesh triangle cap (0 = unlimited — otherwise quads beyond it
                // are SILENTLY dropped at encode, leaving holes in detailed models). The spec is parsed once, its
                // problems said once; a key no layer carries is said once the layers exist (WarnUnmatchedOnce).
                foreach (var o in Parsed())
                {
                    if (!BufferRules.Matches(o, nm)) continue;
                    if (o.Verts != 0) BumpIntField(__instance, "baseVertexBufferSize", o.Verts, nm, "[Buffers]");
                    if (o.Idx != 0) BumpIndexField(__instance, o.Idx, nm);
                    if (o.Meshes != 0) BumpIntField(__instance, "maxMeshCount", o.Meshes, nm, "[Buffers]");
                    if (o.MaxTris >= 0) SetIntField(__instance, "maxMeshTriangleCount", o.MaxTris, nm, "[Buffers]");
                }
                // Also enforce the packed-handle ceiling for a pre-enlarged base or an idx=0 override.
                var indexField = t.GetField("baseIndexBufferSize", BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public);
                if (indexField?.GetValue(__instance) is int size && size > BufferRules.IndexCeiling)
                    BumpIndexField(__instance, 0, nm);
            }
            catch (System.Exception ex) { Plugin.Log.LogError("[Buffers] layer override: " + ex); }
        }

        [ProcessLived("the config spec parsed once; the config is read at layer creation and layers outlive a session")] static List<BufferRules.Override> parsed;
        [ProcessLived("one unmatched-keys warning per process")] static bool unmatchedWarned;
        static List<BufferRules.Override> Parsed()
        {
            if (parsed != null) return parsed;
            var problems = new List<string>();
            parsed = BufferRules.Parse(Plugin.BufferOverrides?.Value ?? "", problems);
            foreach (var p in problems) Plugin.Log.LogWarning("[Buffers] BufferOverrides, NOT applied: " + p);
            return parsed;
        }

        // Called with every layer's name once they exist (the first live budget read): a key that enlarged no layer is a
        // typo or a layer this game does not create - the one case the substring match hid completely.
        internal static void WarnUnmatchedOnce(IEnumerable<string> layerNames)
        {
            if (unmatchedWarned || parsed == null) return;
            unmatchedWarned = true;
            var missing = BufferRules.Unmatched(parsed, layerNames);
            if (missing.Count == 0) return;
            Plugin.Log.LogWarning($"[Buffers] BufferOverrides key(s) that name NO layer, so nothing was enlarged: {string.Join(", ", missing)}. " +
                                  $"The layers are: {string.Join(", ", layerNames.Where(n => n != null))} (Shift+F8 prints them with their fill).");
        }

        // the index buffer, held under the 24-bit start-index ceiling (BufferRules.IndexCeiling; the encode does not mask it)
        static void BumpIndexField(object o, int extra, string layer)
        {
            var f = o.GetType().GetField("baseIndexBufferSize", BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public);
            if (f == null || f.FieldType != typeof(int)) { Plugin.Log.LogWarning("[Buffers] field 'baseIndexBufferSize' not found on ContentLayer."); return; }
            int cur = (int)f.GetValue(o);
            int next = BufferRules.ClampedIndexSize(cur, extra, out string note);
            f.SetValue(o, next);
            Plugin.Diag($"[Buffers] '{layer}' baseIndexBufferSize: {cur} -> {next} (+{next - cur}).");
            if (note != null) Plugin.Log.LogWarning($"[Buffers] '{layer}' idx=+{extra}: {note}.");
        }

        static void BumpIntField(object o, string field, int extra, string layer, string tag)
        {
            var f = o.GetType().GetField(field, BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public);
            if (f == null || f.FieldType != typeof(int)) { Plugin.Log.LogWarning($"{tag} field '{field}' not found on ContentLayer."); return; }
            int cur = (int)f.GetValue(o);
            int next = BufferRules.AddedSize(cur, extra, out string note);
            if (note != null) { Plugin.Log.LogWarning($"{tag} '{layer}' {field}: {note}."); return; }
            f.SetValue(o, next);
            Plugin.Diag($"{tag} '{layer}' {field}: {cur} -> {next} (+{extra}).");
        }

        static void SetIntField(object o, string field, int val, string layer, string tag)
        {
            var f = o.GetType().GetField(field, BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public);
            if (f == null || f.FieldType != typeof(int)) { Plugin.Log.LogWarning($"{tag} field '{field}' not found on ContentLayer."); return; }
            int cur = (int)f.GetValue(o);
            f.SetValue(o, val);
            Plugin.Diag($"{tag} '{layer}' {field}: {cur} -> {val}{(field == "maxMeshTriangleCount" && val == 0 ? " (unlimited)" : "")}.");
        }
    }

    // [Buffers] LoadOnFirstUse: a held skeleton is numbered without storing its meshes (LazyMeshes.cs has the reasons).
    // Applied always, inert while nothing is held; a failure lets the game load the skeleton as it always did.
    [HarmonyPatch]
    internal static class Hk_LazyMeshes
    {
        static MethodBase TargetMethod()
        {
            var t = GameBinding.SkeletonAsset;   // DeclaredMethod: Skeleton's own override, not the MeshCollection.Load below it that props use
            return t != null ? AccessTools.DeclaredMethod(t, "Load") : null;
        }
        static bool Prefix(object __instance, int __2)
        {
            try { return !LazyMeshes.Skip(__instance, __2); }
            catch (Exception ex) { Plugin.LogOnceWarning("lazy-meshes", "[Buffers] LoadOnFirstUse: a skeleton could not be held back and is loaded as usual (logged once): " + ex); return true; }
        }
    }

    // ...and what the first use costs on the frame: the time the layer takes to send its content to the GPU. Said in the log
    // only for an upload that follows a first use. It is the call's time on the main thread; the GPU's own copy is not in it.
    [HarmonyPatch]
    internal static class Hk_LazyMeshUpload
    {
        static MethodBase TargetMethod()
        {
            var t = GameBinding.ContentLayer;
            return t != null ? AccessTools.DeclaredMethod(t, "Apply", Type.EmptyTypes) : null;
        }
        static void Prefix(object __instance, out long __state)
            => __state = LazyMeshes.Awaits(__instance) ? System.Diagnostics.Stopwatch.GetTimestamp() : 0L;
        static void Postfix(object __instance, long __state)
        {
            if (__state == 0L) return;
            double ms = (System.Diagnostics.Stopwatch.GetTimestamp() - __state) * 1000.0 / System.Diagnostics.Stopwatch.Frequency;
            int models = LazyMeshes.Uploaded(__instance);
            Plugin.Log?.LogInfo(Plugin.Inv($"[Buffers] the pawn layer was sent to the GPU again for {models} model(s) on first use: {ms:0.0} ms on the main thread"));
        }
    }

    // ...and the end of the layer: leaving a game destroys its presentation, the layer's buffers with it. The models seen in that
    // game wait for their unit again, or the next game would start with all of them stored.
    [HarmonyPatch]
    internal static class Hk_LazyMeshLayerGone
    {
        static MethodBase TargetMethod()
        {
            var t = GameBinding.ContentLayer;
            return t != null ? AccessTools.DeclaredMethod(t, "Unload", Type.EmptyTypes) : null;
        }
        static void Postfix(object __instance)
        {
            try
            {
                if (UniversalInject.GetMember(__instance, "name") as string != BufferRules.PawnLayer) return;
                int n = LazyMeshes.LayerGone();
                if (n > 0) Plugin.Log?.LogInfo($"[Buffers] LoadOnFirstUse: the pawn layer was emptied with its game; {n} stored model(s) wait for their unit again");
            }
            catch (Exception ex) { Plugin.LogOnceWarning("lazy-meshes-gone", "[Buffers] LoadOnFirstUse: the models of the game that was left stay stored in the next one (logged once): " + ex); }
        }
    }

    // THE DROP, SEEN WHERE IT HAPPENS (2026-10-31). ContentLayer.Register hands every mesh to the encoder; a mesh the
    // vertex or index buffer cannot hold (or one the encoder rejects) comes back as FxOneMeshStruct.DefaultValue() -
    // VertexCount 0 - and the layer stores THAT: the mesh never draws, the engine's own error goes to its Diagnostics,
    // not to this log, and a capacity refusal need not move the binding cursor, so CheckPawnBufferCapacity
    // kept reading "nearly full" while units vanished (the 2026-10-20 session). The adapter also observes exceptions:
    // a mesh-table overflow throws at the array write before a postfix runs. State/diagnosis live in MeshDropWatch.
    [HarmonyPatch]
    internal static class Hk_MeshDropWatch
    {
        static MethodBase TargetMethod()
        {
            var layer = GameBinding.ContentLayer;
            return layer?.GetMethod("Register", BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public);
        }
        static void Prefix(object __instance, object[] __args, out MeshDropWatch.Snapshot __state)
        {
            __state = null;
            try
            {
                int chunk = GameBinding.FxComponentMeshContentManager?.GetField("IntBufferChunkSize", BindingFlags.Public | BindingFlags.Static)?.GetValue(null) is int n ? n : 0;
                __state = MeshDropWatch.Before(__instance, __args[1], chunk);
            }
            catch (Exception ex) { Plugin.Log?.LogWarning("[Buffers] drop watch snapshot: " + ex.Message); }
        }
        static void Postfix(int __result, object __instance, string meshName, MeshDropWatch.Snapshot __state)
            => MeshDropWatch.After(__result, __instance, meshName, __state);
        static Exception Finalizer(Exception __exception, object __instance, string meshName, MeshDropWatch.Snapshot __state)
        {
            if (__exception != null) MeshDropWatch.After(-1, __instance, meshName, __state, __exception);
            return __exception;   // observe the engine failure; never swallow or replace it
        }

    }

    // EXPERIMENTAL (opt-in, [Terrain]) — the TILE render ceiling lead (2026-09-13, shakee's Discord report:
    // tiles beyond ~21,000 stop rendering; 21,845 x 3 = 65,535 smells like a capacity). The terrain renderer
    // is MANAGED (Amplitude.Mercury.Terrain.ProceduralTerrainRenderer) and its visible-hexagons / draw-command
    // buffers size from two plain ints on the loaded TerrainRendererTechnicalSettings asset, read inside
    // CreateOrResizeVisibleHexagonsBuffer / CreateOrResizeDrawCommandsBuffer — the DistrictBufferHeadroom
    // pattern, one asset deeper. This hook does BOTH halves of the investigation:
    //   PROBE (always, once per settings asset): log the shipped values — the next launch confirms or kills
    //   the 65,536 theory without a big map.
    //   OVERRIDE (opt-in): multiply both fields BEFORE the buffers are created. Idempotent per asset instance
    //   (CreateOrResize re-runs on resolution/quality changes; multiplying again would compound).
    // GPU cost is linear and small (a visible-hexagon entry is a few ints); the compute kernels read buffer
    // sizes dynamically, but whether anything DOWNSTREAM (a shader-side ushort, the repack kernel) still
    // clamps is exactly what the big-map field test must answer — this hook is the instrument for that test.
    [HarmonyPatch]
    internal static class Hk_TerrainHexagonHeadroom
    {
        static System.Collections.Generic.IEnumerable<MethodBase> TargetMethods()
        {
            var t = GameBinding.ProceduralTerrainRenderer;
            foreach (var n in new[] { "CreateOrResizeVisibleHexagonsBuffer", "CreateOrResizeDrawCommandsBuffer" })
            {
                var m = t?.GetMethod(n, BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public);
                if (m != null) yield return m;
            }
        }
        [ProcessLived("settings assets already probed/multiplied this session — instance IDs")]
        static readonly System.Collections.Generic.HashSet<int> done = new System.Collections.Generic.HashSet<int>();
        static void Prefix(object __instance)
        {
            try
            {
                var settings = __instance.GetType().GetField("loadedTechnicalSettings", BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public)?.GetValue(__instance) as UnityEngine.Object;
                if (settings == null || !settings || !done.Add(settings.GetInstanceID())) return;
                var st = settings.GetType();
                var visF = st.GetField("VisibleHexagonsBufferSize", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
                var drawF = st.GetField("DrawCommandBufferSize", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
                int vis = visF != null ? (int)visF.GetValue(settings) : -1;
                int draw = drawF != null ? (int)drawF.GetValue(settings) : -1;
                Plugin.Log.LogInfo($"[Terrain] technical settings '{settings.name}': VisibleHexagonsBufferSize={vis:N0} DrawCommandBufferSize={draw:N0} (the ~21k-tile ceiling probe — 65,536 here confirms the capacity theory)");
                int mult = Plugin.TerrainHexagonBufferMultiplier != null ? Plugin.TerrainHexagonBufferMultiplier.Value : 1;
                if (mult > 1)
                {
                    if (visF != null && vis > 0) visF.SetValue(settings, vis * mult);
                    if (drawF != null && draw > 0) drawF.SetValue(settings, draw * mult);
                    Plugin.Log.LogInfo($"[Terrain] hexagon buffer headroom x{mult}: VisibleHexagonsBufferSize {vis:N0} -> {(long)vis * mult:N0}, DrawCommandBufferSize {draw:N0} -> {(long)draw * mult:N0}");
                }
            }
            catch (System.Exception ex) { Plugin.Log.LogError("[Terrain] hexagon headroom: " + ex); }
        }
    }

    // EXPERIMENTAL (opt-in, [Props]) — pawn PROP/attachment axis. Postfix on AnimationManager.AnimationLoad: the exact
    // moment the game rebuilds its collection list and registers its OWN MeshCollections — we append ours right after,
    // BEFORE any pawn definition resolves its fragments. (An Update-tick registration loses that race: the pawn def then
    // fails its Load, never gets a pawn id, and its units draw as pawn definition 0 — a herd of mammoths, memorably.)
    // AnimationLoad runs per game-session and clears the list, so we re-arm the pending set each time it fires.
    [HarmonyPatch]
    internal static class Hk_PropRegister
    {
        static MethodBase TargetMethod()
        {
            var am = GameBinding.AnimationManager;
            return am?.GetMethod("AnimationLoad", BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public);
        }
        static void Postfix(object __instance)
        {
            try
            {
                if (Plugin.PropRegisterOn == null || !Plugin.PropRegisterOn.Value) return;
                UniversalInject.RearmPropRegistration();                     // fresh session list -> register everything again
                UniversalInject.RegisterPropCollections(__instance, loud: true);
            }
            catch (System.Exception ex) { Plugin.Log.LogError("[Props] AnimationLoad postfix: " + ex); }
        }
    }

    // EXPERIMENTAL (opt-in, [Projectiles]) — projectile axis. Postfix on AnimationManager.AnimationLoad (same per-session
    // seam as props, after data is up and before combat spawns a projectile): re-point the configured units' Projectile at
    // our baked ProjectileAsset. Re-armed each session so the swap re-asserts if the game reloads its data.
    [HarmonyPatch]
    internal static class Hk_ProjectileOverride
    {
        static MethodBase TargetMethod()
        {
            var am = GameBinding.AnimationManager;
            return am?.GetMethod("AnimationLoad", BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public);
        }
        static void Postfix()
        {
            try
            {
                var cfg = Plugin.ProjectileOverrides?.Value;
                if (string.IsNullOrWhiteSpace(cfg)) return;
                UniversalInject.RearmProjectileOverrides();
                UniversalInject.ApplyProjectileOverrides(cfg);
            }
            catch (System.Exception ex) { Plugin.Log.LogError("[Projectile] AnimationLoad postfix: " + ex); }
        }
    }

    // F8 WINDOW CLICK-THROUGH FIX (2026-08-17, user report: left-dragging the window panned the map under it). The
    // game's own windows stop map input via the public static UIInteractivityManager.IsMouseCovered — the input
    // pipeline stamps it onto events as Modifiers.MouseCovered and the camera ignores covered drags. SpecificUpdate
    // recomputes the flag every frame from the game's OWN responders (our IMGUI window isn't one), so this postfix
    // ORs in "or over the HAF window" right after that computation: every consumer that respects the game's windows
    // then respects ours — no camera-controller surgery, no input-event swallowing.
    [HarmonyPatch]
    internal static class Hk_MouseCoverExtend
    {
        static MethodBase TargetMethod()
        {
            var t = GameBinding.UIInteractivityManager;
            return t != null ? AccessTools.Method(t, "SpecificUpdate") : null;
        }
        static FieldInfo covered;
        static bool armLogged;
        static void Postfix()
        {
            try
            {
                if (!Plugin.WindowHovered) return;
                if (covered == null) covered = AccessTools.Field(GameBinding.UIInteractivityManager, "IsMouseCovered");
                if (covered == null) return;
                covered.SetValue(null, true);
                if (!armLogged) { armLogged = true; Plugin.Diag("[Uni] Hk_MouseCoverExtend: HAF window hover now counts as mouse-covered (map input suppressed under the window)"); }
            }
            catch { }   // patch body must never break the game's input update
        }
    }
}
