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
    internal static partial class UniversalInject
    {
        // WHAT ONE BoneRotation SLOT IS, read off the game's own code (PresentationSubPawn.InitAmpliAnimation,
        // decompiled 2026-12-25):
        //   - one slot per RotationTransformInfo, FIRST, AxisIndex 1, Angle = that transform's local yaw (0..360,
        //     relative to the body): the HEADING (the unit's turret or gun mount, turned by the game's aim);
        //   - then one slot per WheelInfo, AxisIndex 0, Angle = the wheel's roll, growing with the distance driven;
        //   - the rest: AxisIndex 0, SkeletonBoneIndex 65535, Angle 0.
        // The bone index is `addon.Skeleton.GetBoneIndex(<the donor's bone name>)`, asked ONCE when the pawn is made.
        // Asked of OUR skeleton it finds no such name and returns -1 (the 0xFFFFFFFF "no bone" that Turretize was
        // written for). But the game also makes pawns on the DONOR's skeleton (ForceOurSkeleton exists for those):
        // then the answer is a real DONOR index, which on our skeleton names an arbitrary bone. So a slot's AXIS says
        // what it is, and its bone index says nothing about our rig at all.
        //
        // The half-track (2026-12-25) is the second kind: `BR0 bone=1 axis=1` is its gun's heading (on our rig the
        // Root bone), `BR1-3 bone=36, 40, 35 axis=0` its wheels (on our rig three links of the right track). The old
        // rule zeroed every slot with a real index, heading included, so its turret could not be made to track. (The
        // same donor indices were the T-62 hunt of 2026-07-26: a tread link pushed off the wheels, the idle
        // micro-twitch, the phantom "bone ceiling" — rig size shifts which bone is the victim.)
        //
        // The game hands the hook a FRESH copy of the pawn's entry every frame (AddPawnEntry copies the sub-pawn's
        // own struct by value; the hook edits the copy), so no slot ever arrives carrying an earlier frame's edit:
        // what is in a slot is the game's, or what this frame's ApplyGunElevation wrote.
        internal enum AimSlot { Leave, Zero, Turret }
        // elevSlot: ApplyGunElevation wrote slot 3 of this pawn on this frame.
        // headingTaken: an earlier slot of this pawn already went to the turret. A unit with two rotation transforms
        //   would otherwise turn the one turret bone by both angles, one after the other.
        // turretFound: the Turret bone's name resolved. Without it there is nowhere to send a heading, and the
        //   donor's angles still must not reach our bones.
        internal static AimSlot TurretSlotRule(long axis, bool elevSlot, bool headingTaken, bool turretFound)
        {
            if (elevSlot) return AimSlot.Leave;
            return axis == 1 && !headingTaken && turretFound ? AimSlot.Turret : AimSlot.Zero;
        }

        // WHICH of the three a model gets, and why there are three (the record the per-call comment used to hold):
        // the layer is CLEARED for the artillery behaviors (it twists the howitzer's barrel as the game aims) and on
        // the explicit per-model knob; a model with a Turret bone has the game's heading moved onto that bone; every
        // other animated model keeps the layer, because clearing it was SEEN to freeze a soldier to one compass
        // direction (in-game, 2026-07; the game's code read on 2026-12-25 puts facing in ObjectSpace, so what that
        // observation was is open — but it is an observation, and SanitizeAimLayer is what answered it: it only
        // zeroes roll angles that arrive with no bone).
        // wroteElevation: ApplyGunElevation's result for THIS pawn on THIS frame. Any future feature that writes a
        // slot before the aim layer runs must be carried here the same way, or the clear erases it.
        // How a heading slot arrived, for the `[Turret]` line: 4294967295 (and -1, the same read signed) is
        // GetBoneIndex finding no such name on OUR skeleton; anything else on an axis-1 slot is a DONOR index.
        // 65535 is the game's filler for an unused slot, which never has axis 1; it reads "no bone" if it ever does.
        internal static string AimSlotSource(long from)
            => from == long.MinValue ? "unreadable bone index"
             : from < 0 || from == ushort.MaxValue || from == uint.MaxValue ? "no bone"
             : Plugin.Inv($"donor bone {from}");

        // The three, as one answer, because two places ask: the dispatch below, and the once-per-model warning about
        // donor bone numbers (DonorAimVerdict), which must describe the step the model really gets.
        // Explicit clear and legacy artillery behaviors take precedence over turret retargeting.
        internal enum AimStep { Clear, Turret, Sanitize }
        internal static AimStep AimStepFor(ModelEntry e)
            => e.clearAimLayer || (!e.animStateDriven && (e.fireOnAttack || e.deployOnStop)) ? AimStep.Clear
             : !string.IsNullOrEmpty(e.turretBone) ? AimStep.Turret
             : AimStep.Sanitize;

        internal static void ApplyAimLayer(object entry, ModelEntry e, bool wroteElevation)
        {
            // In game, one bombard proves the hand-off end to end: `[Elev] ... APPLYING` and then this line. APPLYING
            // without it means the write was made and the aim layer was not told (the 2026-08-22 fault again).
            if (wroteElevation) Plugin.DiagOnce("elev-kept-" + e.resourceName, $"[Elev] '{e.resourceName}': slot 3 kept through the aim layer");
            switch (AimStepFor(e))
            {
                case AimStep.Clear: ClearAimLayer(entry, wroteElevation); break;
                case AimStep.Turret: TurretizeAimLayer(entry, e, wroteElevation); break;
                default: SanitizeAimLayer(entry); break;
            }
        }

        // ---- DONOR BONE NUMBERS ON A RIG OF OURS: SAID ONCE PER MODEL (2026-12-26) ----
        // A pawn the game made on the DONOR's skeleton keeps the donor's bone numbers in its slots for life (see the
        // top of this file), and the engine applies a slot to the bone of OUR skeleton whose LocalIndex equals that
        // number (AnimationManager.ApplyBoneRotation: an exact match, nothing else). Clear and Turretize deal with
        // every slot. The sanitize leaves a real number alone, and a static or frozen model never reaches the aim
        // layer step at all, so on those the donor's wheel rolls turn whatever bones carry the numbers — the
        // half-track's "links missing from one track" — and until this date nothing said so outside the verbose,
        // animated-only `[PawnLive]` line. A model that plays the DONOR's clip is left out: there the donor moving our
        // bones by number is the feature the modder chose.
        internal enum DonorAim { Settled, Watch, Warn }
        // boneCount: how many bones OUR skeleton has (-1 = could not be read: any number the game treats as a bone counts).
        internal static bool NamesABoneOfOurs(long bone, int boneCount)
            => bone >= 0 && bone < ushort.MaxValue && (boneCount < 0 || bone < boneCount);
        // Settled: nothing to say for this model, ever (its step deals with every slot, or no slot names a bone of ours).
        // Watch: a slot names a bone of ours and reads 0 for now (a heading before the unit aims, a wheel before it drives).
        // Warn: a slot is turning a bone of ours right now.
        internal static DonorAim DonorAimVerdict(PoseKind pose, AimStep step, long[] bones, float[] angles, int boneCount)
        {
            if (pose == PoseKind.DonorClip) return DonorAim.Settled;
            if (pose == PoseKind.Animated && step != AimStep.Sanitize) return DonorAim.Settled;
            bool named = false;
            for (int i = 0; i < 4; i++)
            {
                if (!NamesABoneOfOurs(bones[i], boneCount)) continue;
                if (angles[i] != 0f) return DonorAim.Warn;
                named = true;
            }
            return named ? DonorAim.Watch : DonorAim.Settled;
        }

        // The slots as the game left them, for the look below: main thread only (the pose hook), so one pair of
        // arrays serves every pawn and the look allocates nothing of its own.
        [ProcessLived("scratch of the donor-aim look, overwritten on every look")] static readonly long[] donorAimBones = new long[4];
        [ProcessLived("scratch of the donor-aim look, overwritten on every look")] static readonly float[] donorAimAngles = new float[4];
        // A watched model is looked at after 1 s, then 2, 4 ... up to every 32 s (ModelEntry.donorAimLookGap): a look
        // reads four slots by reflection for every donor-made pawn of the model in that frame (measured on .NET
        // Framework, not Unity's Mono: about 1.5 to 2 microseconds and 321 bytes a pawn), and a unit that never drives or
        // aims stays watched for the whole session. A wheel that has rolled keeps its angle, so a later look still finds it.
        const float DonorAimLookMax = 32f;

        /// <summary>The warning a model is owed, or null. Call it for every pawn of ours BEFORE anything of ours
        /// writes a slot. After the model's line (or once it is known to need none) the cost is two tests for a
        /// donor-made pawn and one for any other; while a model is watched its donor-made pawns read their four slots
        /// in one frame every 1, 2, 4 ... 32 seconds, not in every frame.</summary>
        /// <param name="donorMade">the game made this pawn on the donor's skeleton (PawnOwner.DonorMade)</param>
        /// <param name="now">the hook's clock for this pawn (it has just read it)</param>
        internal static string DonorAimWarning(object entry, ModelEntry e, bool donorMade, float now)
        {
            if (!donorMade || e.donorAimSettled) return null;
            // EVERY donor-made pawn of the model looks in the frame a look is due, not only the first (review of this
            // change, 2026-12-26): the hook's clock is one value for a whole frame, and with the look given to the
            // first pawn alone a model whose first unit on screen is parked was never reported while a second one
            // drove (36,000 frames in the reviewer's probe). `now == donorAimLookNow` is that frame's other pawns.
            if (now != e.donorAimLookNow)
            {
                if (now < e.donorAimLookAt) return null;
                e.donorAimLookNow = now;
                e.donorAimLookAt = now + e.donorAimLookGap;
                if (e.donorAimLookGap < DonorAimLookMax) e.donorAimLookGap *= 2f;
            }
            try
            {
                for (int i = 0; i < 4; i++)
                {
                    donorAimBones[i] = long.MinValue; donorAimAngles[i] = 0f;   // unreadable = names nothing
                    var br = GetMember(entry, BoneRotationNames[i]);
                    if (br == null || !TryMemberLong(br, "SkeletonBoneIndex", out long bone) || !TryMemberFloat(br, "Angle", out float angle)) continue;
                    donorAimBones[i] = bone; donorAimAngles[i] = angle;
                }
                var ourBones = e.skeleton == null ? null : GetMember(e.skeleton, "BoneInfos") as Array;
                var pose = PoseKindFor(e.useDonorClip, e.freezeDonorAnim, e.animId);
                var verdict = DonorAimVerdict(pose, AimStepFor(e), donorAimBones, donorAimAngles, ourBones?.Length ?? -1);
                if (verdict == DonorAim.Watch) return null;
                e.donorAimSettled = true;
                return verdict == DonorAim.Warn ? DonorAimText(e.resourceName, pose, donorAimBones, donorAimAngles, ourBones) : null;
            }
            // A diagnostic must never cost the pawn its pose: the hook's own catch would end this pawn's frame.
            catch (Exception ex) { e.donorAimSettled = true; return "[Aim] '" + e.resourceName + "': the donor-bone check failed and is off for this model: " + ex.Message; }
        }

        // The line. Built once per model, so it can afford to name the bones.
        internal static string DonorAimText(string model, PoseKind pose, long[] bones, float[] angles, Array ourBones)
        {
            var slots = new System.Text.StringBuilder();
            for (int i = 0; i < 4; i++)
            {
                if (!NamesABoneOfOurs(bones[i], ourBones?.Length ?? -1) || angles[i] == 0f) continue;
                if (slots.Length > 0) slots.Append(", ");
                slots.Append(Plugin.Inv($"slot {i} bone {bones[i]}"));
                string name = ourBones == null ? null : GetMember(ourBones.GetValue((int)bones[i]), "Name")?.ToString();
                if (!string.IsNullOrEmpty(name)) slots.Append(" '").Append(name).Append('\'');
                slots.Append(Plugin.Inv($" at {angles[i]:0.#}°"));
            }
            string remedy = pose == PoseKind.Animated
                ? "Animation Lab: for a vehicle or a gun tick 'Clear aim layer (artillery)' (stops every slot; leave it off for a character, whose facing the layer carries), or name the model's 'Turret bone (aims at target)' if it has a turret (the heading then turns the turret and the other slots are stopped)."
                : "This model is static (it plays no clip of its own) and the plugin runs no aim-layer step for a static model: 'Clear aim layer (artillery)' and 'Turret bone (aims at target)' do nothing for it, and no setting stops these angles today.";
            return $"[Aim] '{model}': the game made this model's pawn on the donor's skeleton, so the donor's bone numbers are turning bones of the model's own rig as the unit drives or aims ({slots}) — parts that spin, lean or go missing. {remedy}";
        }

        // TURRETIZE: aim a vehicle turret at the target by hijacking the game's OWN aim layer. The engine streams a
        // HEADING angle (AxisIndex 1 = up) into a BoneRotation slot whose SkeletonBoneIndex is not a bone of ours
        // (the INVALID sentinel, or a DONOR index — see TurretSlotRule). We repoint that slot at OUR turret bone —
        // the engine's aim yaw then rotates the turret, no per-frame trig. Wheel-spin junk (axis 0) is zeroed (our
        // wheels are baked). The turret bone index is resolved once from the skeleton's BoneInfos (same substring
        // match as the hand prop).
        static void TurretizeAimLayer(object entry, ModelEntry e, bool wroteElevation)
        {
            if (e.turretBoneIdx == -2)   // resolve once
            {
                e.turretBoneIdx = -1;
                if (e.skeleton != null && GetMember(e.skeleton, "BoneInfos") is Array bones)
                    for (int i = 0; i < bones.Length; i++)
                    {
                        var n = GetMember(bones.GetValue(i), "Name")?.ToString() ?? "";
                        if (n.IndexOf(e.turretBone, StringComparison.OrdinalIgnoreCase) >= 0) { e.turretBoneIdx = i; break; }
                    }
                Plugin.Diag($"[Turret] '{e.resourceName}' turret bone '{e.turretBone}' -> skeleton index {e.turretBoneIdx}");
                // Said whatever the verbose setting: a mistyped name used to fall back to SanitizeAimLayer, which
                // leaves every real bone index alone — so the turret stood still AND the donor's wheel angles kept
                // turning whatever bones their numbers named, with one verbose-only line to say why.
                if (e.turretBoneIdx < 0)
                    Plugin.Log?.LogWarning($"[Turret] '{e.resourceName}': no bone of the model's skeleton has '{e.turretBone}' in its name — the turret will not track (Animation Lab > Turret bone > Pick lists the names)");
            }
            bool turretFound = e.turretBoneIdx >= 0, headingTaken = false;
            for (int i = 0; i < 4; i++)
            {
                var br = GetMember(entry, BoneRotationNames[i]);
                if (br == null) continue;
                // `continue` = "cannot read this slot, leave it ALONE". The old try/catch never delivered that:
                // Convert.ToInt64(null) is 0, not a throw, so an unreadable member read as 0 and the slot was
                // treated as something it was not.
                if (!TryMemberLong(br, "AxisIndex", out long axis)) continue;
                switch (TurretSlotRule(axis, i == 3 && wroteElevation, headingTaken, turretFound))
                {
                    case AimSlot.Leave: continue;
                    case AimSlot.Zero:
                        if (!TryMemberFloat(br, "Angle", out float a)) continue;
                        if (a != 0f) { SetMember(br, "Angle", 0f); SetMember(entry, BoneRotationNames[i], br); }
                        continue;
                }
                // AimSlot.Turret: the HEADING channel -> aim our turret
                bool logHeading = !e.turretSlotLogged && Plugin.VerboseLog?.Value == true && Plugin.Log != null;
                long from = logHeading ? MemberLong(br, "SkeletonBoneIndex", long.MinValue) : 0;
                if (!SetMember(br, "SkeletonBoneIndex", (uint)e.turretBoneIdx))
                {
                    // The bone could not be written (the game's struct changed shape): the heading is still on
                    // the DONOR's bone number, so it must not stay live and must not get the axis dial. Zero it,
                    // and say so whatever the verbose setting — the turret will not track.
                    if (TryMemberFloat(br, "Angle", out float ha) && ha != 0f) { SetMember(br, "Angle", 0f); SetMember(entry, BoneRotationNames[i], br); }
                    if (Plugin.Once("turret-write-" + e.resourceName))
                        Plugin.Log?.LogWarning($"[Turret] '{e.resourceName}': could not write the turret bone into BoneRotation slot {i} — the heading is zeroed and the turret will not track");
                    // (headingTaken stays as it was: a later axis-1 slot meets the same refusal and is zeroed here too)
                    continue;
                }
                if (e.turretAxis >= 0)                                  // override the rotation axis (yaw for a turret, pitch for an artillery barrel)
                {
                    object curAx = GetMember(br, "AxisIndex"); Type axT = curAx?.GetType();
                    object newAx = (axT != null && axT.IsEnum) ? Enum.ToObject(axT, e.turretAxis)
                                 : (axT != null) ? Convert.ChangeType((long)e.turretAxis, axT)
                                 : (object)(uint)e.turretAxis;
                    SetMember(br, "AxisIndex", newAx);
                }
                SetMember(entry, BoneRotationNames[i], br);
                headingTaken = true;
                if (logHeading)
                {
                    e.turretSlotLogged = true;
                    Plugin.Diag(Plugin.Inv($"[Turret] '{e.resourceName}' slot {i} heading angle {MemberFloat(br, "Angle", 0f):0.#}° ({AimSlotSource(from)}) -> bone {e.turretBoneIdx}, axis {(e.turretAxis >= 0 ? e.turretAxis.ToString() : "keep")}"));
                }
            }
        }

        // ---- MUZZLE-RELOCATE (2026-07-24) — anchor the weapon muzzle-flash on OUR unit ----
        // The donor's fire clip fires the muzzle via a FireProjectile mecanim event; AlterationFireProjectile.StartEvent does
        //   startPosition = SubPawn.GetBoneTRS(mecanimEvent.ParentNameToLaunchVFXPosition).Transform(PositionToLaunchVFX)
        // where that bone name is the DONOR's weapon socket (an AA gun's "Canon"). RepointMatch put OUR skeleton on the addon,
        // so that donor name isn't found -> GetBoneTRS falls back to the pawn ROOT (+ the donor's socket-local offset) and the
        // flash lands off-side. We redirect the lookup: when a SubPawn of ours asks GetBoneTRS for a bone absent from our rig
        // and the entry carries a muzzleBone, hand back OUR muzzle bone's TRS instead (found -> the real path, no re-redirect).
        static MethodBase gocaMethod;   // PresentationPawnDefinitionAddOn.GetOrCreateAddOn(PresentationPawnDefinition)
        static bool gocaResolved, muzzleErrLogged;
        [ProcessLived("diagnostic: first distinct bone names")] static readonly HashSet<string> muzzleSeen = new HashSet<string>();   // diagnostic: first distinct bone names through the hook
        [ProcessLived("method cache")] static readonly Dictionary<Type, MethodBase> boneIdxMethods = new Dictionary<Type, MethodBase>();

        // Full bone name for e.muzzleBone (substring) against OUR skeleton, cached in e.muzzleBoneName. null = unset / not found.
        static string ResolveMuzzleBoneName(ModelEntry e)
        {
            if (e.muzzleBoneName != null) return e.muzzleBoneName.Length == 0 ? null : e.muzzleBoneName;
            e.muzzleBoneName = "";
            if (e.skeleton != null && !string.IsNullOrEmpty(e.muzzleBone) && GetMember(e.skeleton, "BoneInfos") is Array bones)
                for (int i = 0; i < bones.Length; i++)
                {
                    var n = GetMember(bones.GetValue(i), "Name")?.ToString() ?? "";
                    if (n.IndexOf(e.muzzleBone, StringComparison.OrdinalIgnoreCase) >= 0) { e.muzzleBoneName = n; break; }
                }
            Plugin.Diag($"[Muzzle] '{e.resourceName}' muzzle bone '{e.muzzleBone}' -> '{(e.muzzleBoneName.Length == 0 ? "(not found)" : e.muzzleBoneName)}'");
            return e.muzzleBoneName.Length == 0 ? null : e.muzzleBoneName;
        }

        // True if boneName resolves on this Amplitude skeleton (GetBoneIndex >= 0).
        static bool SkelHasBone(object skel, string boneName)
        {
            if (skel == null || string.IsNullOrEmpty(boneName)) return false;
            var t = skel.GetType();
            if (!boneIdxMethods.TryGetValue(t, out var m)) { m = AccessTools.Method(t, "GetBoneIndex", new[] { typeof(string) }); boneIdxMethods[t] = m; }
            if (m == null) return false;
            try { return Convert.ToInt32(m.Invoke(skel, new object[] { boneName })) >= 0; } catch { return false; }
        }

        // The entry (with a muzzleBone) whose skeleton this SubPawn renders on. RepointMatch set addon.Skeleton = e.skeleton,
        // so a reference match is exact and only our repointed pawns qualify.
        static ModelEntry MuzzleEntryForSubPawn(object subPawn)
        {
            // NAME MATCH first — proven live by the [Muzzle] diagnostic: the fire path asked for the donor socket
            // ('Canon_Up_left') on sub-pawn "'64727-32-0'- Era5_Common_ArmouredCar_01" with entry=none — the AddOn
            // skeleton reference walk below does NOT round-trip for the firing sub-pawn, but its GameObject name
            // carries the pawn description (the same match the audio poll relies on).
            string goName = (subPawn as UnityEngine.Component)?.gameObject?.name;
            if (!string.IsNullOrEmpty(goName))
                for (int i = 0; i < entries.Count; i++)
                {
                    var en = entries[i];
                    if (!string.IsNullOrEmpty(en.muzzleBone) && !string.IsNullOrEmpty(en.pawnDescription)
                        && goName.IndexOf(en.pawnDescription, StringComparison.OrdinalIgnoreCase) >= 0) return en;
                }
            var pawnDef = GetMember(subPawn, "PresentationPawnDefinition");
            if (pawnDef == null) return null;
            if (!gocaResolved)
            {
                gocaResolved = true;
                var addOnT = GameBinding.PresentationPawnDefinitionAddOn;
                gocaMethod = addOnT != null ? AccessTools.Method(addOnT, "GetOrCreateAddOn") : null;
            }
            if (gocaMethod == null) return null;
            object addOn; try { addOn = gocaMethod.Invoke(null, new[] { pawnDef }); } catch { return null; }
            var skel = GetMember(addOn, "Skeleton");
            if (skel == null) return null;
            for (int i = 0; i < entries.Count; i++)
            {
                var e = entries[i];
                if (!string.IsNullOrEmpty(e.muzzleBone) && ReferenceEquals(e.skeleton, skel)) return e;
            }
            return null;
        }

        // Hook body: if this GetBoneTRS(boneName) is a donor socket missing on our rig, answer with OUR muzzle bone's TRS.
        // Returns true if handled (result set, caller skips the original); false to run the original untouched.
        static bool muzzleReentry;   // the native-socket branch re-invokes GetBoneTRS with the SAME name — without this the prefix re-enters itself forever (stack overflow, hard crash to desktop; 2026-07-24 field incident)
        // TRUE-BEARING FX ROTATION (smoke fix 2026-08-06): while a strike's aim override is active for this
        // subpawn, rotate EVERY bone TRS it hands out from the transform's hex-quantized yaw onto the aim.
        // The transform skeleton never turns with the eased GPU model, so anything spawned off bone lookups —
        // the mecanim muzzle SMOKE, and the shell recapture via PrepareArtilleryStrikeFX — sat at the stale
        // angle. One seam rotates them all consistently (pivot = the subpawn root, ≈ the pawn root).
        internal static void AimRotateBoneTRS(object subPawn, object trs)
        {
            try
            {
                if (trs == null || aimOverrides.Count == 0) return;
                var st = (subPawn as UnityEngine.Component)?.transform;
                if (st == null || !TryAimAt(st.position, out float aim)) return;
                if (!trsFieldsResolved)
                {
                    trsFieldsResolved = true;
                    var tt = trs.GetType();
                    trsTranslation = tt.GetField("Translation"); trsRotation = tt.GetField("Rotation"); trsScale = tt.GetField("Scale");
                }
                if (trsTranslation == null || trsRotation == null) return;
                float delta = UnityEngine.Mathf.DeltaAngle(st.eulerAngles.y, aim);
                if (UnityEngine.Mathf.Abs(delta) < 0.5f) return;
                var rot = UnityEngine.Quaternion.Euler(0f, delta, 0f);
                var t = (UnityEngine.Vector3)trsTranslation.GetValue(trs);
                var r = (UnityEngine.Quaternion)trsRotation.GetValue(trs);
                trsTranslation.SetValue(trs, st.position + rot * (t - st.position));
                trsRotation.SetValue(trs, rot * r);
            }
            catch { }
        }

        internal static bool MuzzleRedirect(object subPawn, string boneName, MethodBase getBoneTRS, ref object result)
        {
            try
            {
                if (muzzleReentry) return false;   // inner call from our own branch below — run the original untouched
                if (string.IsNullOrEmpty(boneName) || entries == null || entries.Count == 0) return false;
                if (anyMuzzle == null) anyMuzzle = entries.Any(x => !string.IsNullOrEmpty(x.muzzleBone));   // cached early-out (was an entries loop on EVERY GetBoneTRS/VFX lookup during combat); reset on registry publish
                if (!anyMuzzle.Value) return false;
                var e = MuzzleEntryForSubPawn(subPawn);
                // DIAGNOSTIC (temporary, first 12 distinct names): what does the fire path actually ask GetBoneTRS for,
                // and does the sub-pawn->entry match work? Zero [Muzzle] lines while flashes stay off-side = the redirect
                // never engages; this shows whether the CALL is missing or the MATCH is failing.
                if (muzzleSeen.Count < 12 && muzzleSeen.Add(boneName))
                    Plugin.Log.LogInfo($"[Muzzle] GetBoneTRS('{boneName}') subPawn='{(subPawn as UnityEngine.Component)?.gameObject?.name ?? "?"}' entry={(e?.resourceName ?? "none")}");   // LogInfo while hunting the battle flash-at-center (max 12/session)
                if (e == null) return false;
                if (SkelHasBone(e.skeleton, boneName))
                {
                    // NATIVE SOCKET HIT (post-socketBones rebake): the donor's socket name now EXISTS on our rig, so
                    // the lookup succeeds natively — but AlterationFireProjectile still adds the donor's barrel-length
                    // offset ON TOP, flinging flash AND tracer start off the gun (field result: the smoke [small
                    // offsets] sat on the turret while flash+tracers [the canon offset] flew to the corner /
                    // vanished). Inside StartEvent, hand back the REAL socket TRS pre-compensated so the caller's
                    // own "+offset" lands exactly on the socket. Gated on the entry carrying muzzleBone — on
                    // socketed models that knob doubles as the compensation enable.
                    if (pendingMuzzleActive && boneName == pendingMuzzlePosName)
                    {
                        muzzleReentry = true;
                        try { result = getBoneTRS.Invoke(subPawn, new object[] { boneName }); }
                        finally { muzzleReentry = false; }
                        if (result != null) { CompensateDonorOffset(result, e, boneName, subPawn, donorComp: true); return true; }
                    }
                    return false;      // any other real-bone lookup — genuine, leave it
                }
                var mn = ResolveMuzzleBoneName(e);
                if (mn == null) return false;
                muzzleReentry = true;   // belt-and-braces: the mn lookup exits via the found-bone branch today, but that branch is no longer a plain pass-through
                try { result = getBoneTRS.Invoke(subPawn, new object[] { mn }); }
                finally { muzzleReentry = false; }
                // The muzzle-offset DIAL now applies to EVERY redirected lookup (flash, tracer AND smoke — the
                // smoke lived outside the StartEvent bracket and sat at the raw bone); the donor-offset
                // SUBTRACTION still only counters the caller's own +offset inside StartEvent's position socket.
                if (result != null)
                    CompensateDonorOffset(result, e, mn, subPawn, donorComp: pendingMuzzleActive && boneName == pendingMuzzlePosName);
                return true;
            }
            catch (Exception ex) { if (!muzzleErrLogged) { muzzleErrLogged = true; Plugin.Log.LogError("[Muzzle] redirect failed (disabled): " + ex); } return false; }
        }

        // Subtract the donor's socket-local offset from a boxed TRS (Translation -= Rotation * (offset * Scale)) so the
        // caller's own Transform(offset) returns to the bone. Per-shot diagnostic log stays on while this calibrates.
        static void CompensateDonorOffset(object trs, ModelEntry e, string boneLabel, object subPawn, bool donorComp = true)
        {
            if (!trsFieldsResolved)
            {
                trsFieldsResolved = true;
                var tt = trs.GetType();
                trsTranslation = tt.GetField("Translation"); trsRotation = tt.GetField("Rotation"); trsScale = tt.GetField("Scale");
            }
            if (trsTranslation == null || trsRotation == null || trsScale == null) return;
            var tr = (UnityEngine.Vector3)trsTranslation.GetValue(trs);
            var rot = (UnityEngine.Quaternion)trsRotation.GetValue(trs);
            float sc = Convert.ToSingle(trsScale.GetValue(trs));
            // RUNTIME DIAL muzzleOffset "x,y,z" (world units): the empirical fix for a rig whose gun-bone head sits
            // at the base — the pinned origin (flash + tracer) is shifted without any re-bake. Save + relaunch to dial.
            if (!e.muzzleOffsetParsed)
            {
                e.muzzleOffsetParsed = true;
                var p = (e.muzzleOffset ?? "").Split(',');
                if (p.Length == 3
                    && float.TryParse(p[0], System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var ox)
                    && float.TryParse(p[1], System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var oy)
                    && float.TryParse(p[2], System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var oz))
                    e.muzzleOffsetV = new UnityEngine.Vector3(ox, oy, oz);
            }
            // dial is BONE-LOCAL now (rotated by the bone's live rotation, aim + elevation included): a FORWARD
            // offset finally reaches the barrel END and stays there as the hull turns — a world-space dial only
            // ever worked for vertical shifts (the ArmouredCar's 0,2.6,0 is yaw-invariant, so it is unaffected).
            trsTranslation.SetValue(trs, tr - (donorComp ? rot * (pendingMuzzleOffset * sc) : UnityEngine.Vector3.zero) + rot * e.muzzleOffsetV);
            // Verified recipe (ArmouredCar 2026-07-24): sockets Move_bloc/Canon_Up_left on the gun + dial 0,2.6,0 —
            // flash, smoke and tracer all on the tracking turret. Log ONCE per entry (was per-shot while calibrating).
            if (!e.muzzlePinLogged)
            {
                e.muzzlePinLogged = true;
                var pawnTr = (subPawn as UnityEngine.Component)?.transform;
                Plugin.Diag($"[Muzzle] '{e.resourceName}' fire origin pinned to '{boneLabel}' T={tr.ToString("0.0")} +dial={e.muzzleOffsetV.ToString("0.00")} scale={sc:0.###} donorOff={pendingMuzzleOffset.ToString("0.00")} pawnWorld={(pawnTr != null ? pawnTr.position.ToString("0.0") : "?")}");
            }
        }

        // Clear the procedural AIM layer (PawnEntry.BoneRotation0-3 = SkeletonBoneIndex/AxisIndex/Angle): the game aims an
        // artillery barrel by layering a bone rotation ON TOP of the pose, which twists our barrel (most visible while moving,
        // as the aim swings). Zero the angles so ONLY our baked clip drives the skeleton. No-op for un-aimed models.
        // SANITIZE the bone-rotation layer without killing it: on slots whose SkeletonBoneIndex is INVALID (the
        // 0xFFFFFFFF sentinel some donors emit), wrap the runaway accumulated Angle (1558°…) into 0..360 — the same
        // orientation, but a sane magnitude, so whatever downstream math consumes the raw value stops tearing the rig
        // apart (the Combine soldier's head). Slots with REAL bone indices are left untouched (genuine game layers).
        static bool sanitizeLogged;
        static void SanitizeAimLayer(object entry)
        {
            for (int i = 0; i < 4; i++)
            {
                var br = GetMember(entry, BoneRotationNames[i]);
                if (br == null) continue;
                if (!TryMemberLong(br, "SkeletonBoneIndex", out long boneIdx)) continue;
                if (boneIdx >= 0 && boneIdx < 100000) continue;        // a real bone — the game's own layer, keep it
                // Invalid-bone slots, by axis (observed on the Humvee donor): axis=1 (up) ≈ the HEADING channel — keep
                // it, it turns the pawn. axis=0 (roll) = the donor's WHEEL SPIN, accumulating as the unit travels —
                // on a humanoid rig those land on head/neck bones and wind them up (the ripped-off head). Zero them:
                // our model has no wheels to roll. (Magnitude-wrapping alone was tried first and didn't help — even a
                // sane 250° on the wrong bone tears the rig.)
                // Unreadable = leave the slot alone. The old catch never fired (Convert.ToInt64(null) is 0), so a
                // renamed AxisIndex read as axis 0 — "not heading" — and this sanitize would have zeroed the very
                // heading slot the `axis == 1` test exists to protect.
                if (!TryMemberLong(br, "AxisIndex", out long axis)) continue;
                if (axis == 1) continue;                                // heading — leave alone
                if (!TryMemberFloat(br, "Angle", out float a)) continue;
                if (a == 0f) continue;
                SetMember(br, "Angle", 0f);
                SetMember(entry, BoneRotationNames[i], br);
                if (!sanitizeLogged) { sanitizeLogged = true; Plugin.Diag($"[Uni] aim-layer sanitize: slot {i} bone={boneIdx} axis={axis} angle {a:0.#} -> 0 (donor wheel-spin on an invalid bone)"); }
            }
        }

        static float lastAimLog;
        // Its own method, never inlined: it names UnityEngine.Time, and a method that names an engine call cannot be
        // compiled outside the engine at all — which would put ClearAimLayer itself beyond the unit tests.
        [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.NoInlining)]
        static void DumpStreamedAim(object br, int i)
        {
            // DIAGNOSTIC (bombard face-plant, 2026-07-19): log what the game streamed into the aim layer BEFORE
            // we flatten it — angle + which of OUR bones the donor-meant index lands on. Throttled to 1/s.
            try
            {
                float ang = Convert.ToSingle(GetMember(br, "Angle"));
                if (ang != 0f && UnityEngine.Time.time - lastAimLog > 1f)
                {
                    lastAimLog = UnityEngine.Time.time;
                    // dump EVERY field of the BoneRotation struct — the first probe guessed member names
                    // (BoneIndex/Axis) and read nothing, and the index decides whether this runaway angle
                    // lands on a real bone (the diver) or the invalid 0xFFFFFFFF sentinel (a red herring).
                    var t = br.GetType();
                    var dump = string.Join(" ", t.GetFields(System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance)
                        .Select(fi => fi.Name + "=" + fi.GetValue(br)));
                    Plugin.Diag($"[Aim] streamed slot{i} ({t.Name}): {dump} (cleared)");
                }
            }
            catch (Exception ex) { Plugin.Log.LogWarning("[Aim] dump: " + ex.Message); }
        }

        // Zero the donor's streamed aim angles. It clears ALL FOUR BoneRotation slots — which is right for the junk
        // it exists to kill (runaway angles at the invalid bone sentinel) and WRONG for a slot we deliberately wrote
        // ourselves. ApplyGunElevation owns slot 3, and it runs EARLIER in the same frame, so clearing slot 3
        // unconditionally zeroed the gun elevation before it could ever render: measured 2026-08-22 as a live
        // 12.8deg write on the correct bone with no visible movement at all. Skip the slot the elevation owns —
        // on the frames it WROTE it, and on no other. "Slot 3 of any model with an elevation" (the
        // rule until 2026-12-25) also kept whatever the game had put there on every frame without a bombard: on the
        // half-track a donor wheel's roll on `bone=35`, a link of the right track, which would have come back
        // spinning the day that model was given a gun elevation.
        static void ClearAimLayer(object entry, bool wroteElevation)
        {
            bool verbose = Plugin.VerboseLog != null && Plugin.VerboseLog.Value;   // the dump below is verbose-only: do not read the slot for it otherwise
            for (int i = 0; i < 4; i++)
            {
                if (i == 3 && wroteElevation) continue;
                var br = GetMember(entry, BoneRotationNames[i]);
                if (br == null) continue;
                if (verbose) DumpStreamedAim(br, i);
                SetMember(br, "Angle", 0f);
                SetMember(entry, BoneRotationNames[i], br);
            }
        }

        // Runtime position offset. Static models bake position into the mesh — i.e. in the MODEL'S OWN FRAME, so it
        // turns with the unit. The animated path can't bake it, so it must match that semantic here: rotate the
        // planar (x = sideways, y = fore/aft) part by the pawn's FACING before adding. The old code added constant
        // WORLD axes, which pointed a fixed compass direction — the offset visibly drifted around the model as the
        // unit turned ("works for static, inconsistent in all directions when moving" bug). z (height) stays world-up
        // (Y). Re-applied each frame on the game's fresh world position, so it never accumulates. Logged once.
        // COMBAT HEIGHT OFFSET (2026-08-19, user design: "in combat they would be actually submerged"): while the
        // unit's army is battle-locked (deployment→resolution; the same per-pawn proximity samples the state-driven
        // clip machine reads), add combatZ to world height — negative dives a submarine, positive lifts. Eased over
        // CombatZEaseSecs BOTH ways via the sampler's flip timestamp (no per-pawn identity needed at this seam).
        // Runs for STATIC and animated entries alike: statics bake their Position offset into the mesh, but a
        // state-dependent offset can only ever be runtime — this is the one legitimate runtime translate they get.
        // Re-applied each frame on the game's fresh world position, so it never accumulates. Logged once.
        const float CombatZEaseSecs = 2f;
        static void ApplyCombatZ(ModelEntry e, object entry)
        {
            if (e.combatZ == 0f) return;
            if (!TryGetTranslation(entry, out var tr)) return;
            bool combat = false; float changedAt = -1f; bool matched = false;
            lock (e.stateSamples)
            {
                const float R2 = 4f * 4f;   // same match radius class as the state/fire hooks
                float best = float.MaxValue;
                for (int i = 0; i < e.stateSamples.Count; i++)
                {
                    var s = e.stateSamples[i];
                    float d = (s.pos - tr).sqrMagnitude;
                    if (d >= R2 || d >= best) continue;
                    best = d; combat = s.combat; changedAt = s.combatChangedAt; matched = true;
                }
            }
            if (!matched) return;   // no sample near this pawn — no stance information, add nothing
            float t = changedAt > 0f ? UnityEngine.Mathf.Clamp01((UnityEngine.Time.time - changedAt) / CombatZEaseSecs) : 1f;
            float off = combat ? e.combatZ * t : e.combatZ * (1f - t);   // never-flipped: changedAt<0 → t=1 → in-combat full, out-of-combat exactly 0
            if (off == 0f) return;
            tr.y += off;
            SetTranslation(entry, tr);   // ObjectSpace is a BOXED STRUCT: the write-back lives INSIDE SetTranslation (fast path writes
                                         // straight into the entry). Drill-caught 2026-08-19 ("I did not see any change!!" while the
                                         // engaged log fired: the log proved the COMPUTATION, not the write) — the Lab-port omission family.
            // the Once/Inv exemplar (2026-08-19 logging audit): keyed one-shot + invariant interpolation — the
            // pattern for NEW log-once sites (the 15 legacy static-bool guards stay: several are load-bearing state)
            Plugin.DiagOnce("combatZ", Plugin.Inv($"[Uni] {e.resourceName} combatZ {e.combatZ} engaged (combat={combat}, eased {CombatZEaseSecs}s)"));
        }

        static void ApplyPositionOffset(ModelEntry e, object entry)
        {
            if (e.position == UnityEngine.Vector3.zero) return;
            if (!TryGetTranslation(entry, out var tr)) return;         // renamed member -> skip the offset instead of throwing per pawn per frame
            var planar = new UnityEngine.Vector3(e.position.x, 0f, e.position.y);   // registry y (fore/aft) -> local Z
            bool rotated = TryGetRotation(entry, out var rot);   // PawnFast or reflection
            if (rotated) planar = rot * planar;                        // pawn frame; else fall back to world axes
            tr += planar; tr.y += e.position.z;                        // registry z (height) -> world Y (up)
            if (!posLogged) { posLogged = true; Plugin.Diag($"[Uni] {e.resourceName} position offset {e.position} applied in {(rotated ? "PAWN frame (turns with the unit)" : "world axes (Rotation unreadable)")}, z->up Y"); }
            SetTranslation(entry, tr);
        }

        // MOVE TILT (2026-08-04, user request — "helicopter-ness" after the ghost-rotor sprite was silenced): pitch the
        // model nose-down while it MOVES (the classic forward-flight attitude), ease back level at rest. Movement =
        // frame-to-frame planar delta of the pawn's own Translation (the settle-immune signal). Applied as a LOCAL
        // pitch on top of the game's facing each frame (never accumulates — recomputed from the game's fresh rotation).
        // Per-entry state is fine: tilt targets single-pawn hero units (multi-pawn units share one tilt, acceptable).
        static void ApplyMoveTilt(ModelEntry e, object entry)
        {
            if (e.moveTilt == 0f) return;
            if (!TryGetTranslation(entry, out var tr)) return;
            float now = UnityEngine.Time.time;
            float dt = UnityEngine.Mathf.Clamp(now - e.tiltLastTime, 0f, 0.1f);
            var dp = tr - e.tiltLastPos; dp.y = 0f;
            bool moving = e.tiltLastTime > 0f && dt > 0f && dp.magnitude / UnityEngine.Mathf.Max(dt, 1e-4f) > 0.5f;   // > 0.5 world units/s
            e.tiltLastPos = tr; e.tiltLastTime = now;
            e.tiltCur = UnityEngine.Mathf.MoveTowards(e.tiltCur, moving ? e.moveTilt : 0f, 60f * dt);   // ease 60 deg/s
            if (UnityEngine.Mathf.Abs(e.tiltCur) < 0.01f) return;
            if (!TryGetRotation(entry, out var rot)) return;
            var tilted = rot * UnityEngine.Quaternion.Euler(e.tiltCur, 0f, 0f);   // local pitch; negative registry value = nose-up if the axis reads inverted
            SetRotation(entry, tilted);
        }

        // TURN EASE (spike/turn-ease 2026-08-04, "make it more fluent"): the engine writes a pawn's FACING as an
        // instant SNAP when a move order changes heading (spotted by shakee on the Comanche video). Smooth it:
        // keep a per-pawn eased yaw, advance it toward the game's fresh target yaw at a capped rate, and BANK a
        // few degrees into the turn. Live-tunable via BepInEx/config/haf_turnease.txt (`rate=180` deg/s,
        // `bank=6` deg, `snap=120` deg) polled ~1/s like the rotor trim; rate 0 or no file = fully off. Runs
        // BEFORE ApplyMoveTilt so the nose-down composes on top of the eased heading. State is position-matched
        // (nearest within 4u — the deploy poll's approximation) so multiple units smooth independently; a
        // stacked squadron shares one state harmlessly (same spot, same heading). Every yaw angle eases, 180s
        // included; teleports/battle placement snap naturally by MISSING the position match (fresh state = target yaw).
        // PIVOT-IN-PLACE (2026-08-22, user request: "a non-helicopter unit that has to turn more than 90° should
        // first turn in the heading direction before moving"): `pivotDeg` is published here per state so the
        // move-start hold (ShouldHoldMoveStart) reads the threshold off the same position-joined state the easing
        // uses — one source of truth, like `rate`. `pos` is ALWAYS the game's translation.
        class TurnState { public UnityEngine.Vector3 pos; public float yaw; public float targetYaw; public float bank; public float lastT; public float rate; public float pivotDeg; public float lastMovedT = -10f; }
        [SessionScoped] static readonly List<TurnState> turnStates = new List<TurnState>();
        internal static float turnRate = 0f, turnBank = 0f;   // file-driven while spiking

        // THE one place that answers "how fast does this entry turn?" — per-model, else category, else the legacy
        // global. Extracted 2026-08-22 because the answer was spelled out inline in ApplyTurnEase while the fire
        // arming asked a SHORTER question (`turnRate > 0 || e.turnRate > 0`) that missed the CATEGORY dial entirely.
        // A land unit eased purely by `land=180` therefore armed its recoil UNHELD: the muzzle flash waited for the
        // turn and the kickback fired instantly, at the moment the order was given (user, 2026-08-22).
        internal static float EffectiveTurnRate(ModelEntry e)
            => EntryTurnRate(e.turnRate, LinkTurnRateForDesc(e.descId), e.profCat == CatPlane,
                             CategoryRateForDesc(e.descId, EntryBaseCat(e)), turnRate);
        // The rate one of OUR models turns at (docs/Turn-Ease.md): per-model > the Formation Lab link on its unit >
        // category default > global rate; a plane eases only from its own per-model rate (the unit side,
        // TurnRateForUnitDef, has always excluded a plane model from the link too). The LINK is here since
        // 2026-12-25: until then only the vanilla branch of the pawn hook read it, so it reached a model's pawn
        // only when the game had made that pawn on the donor's skeleton (eased there as a vanilla unit, see
        // EasesAsVanilla) and never a pawn on our own — while TurnRateForUnitDef, which times the strike, fell
        // through to the link for either. One formula for both sides now.
        internal static float EntryTurnRate(float perModel, float link, bool plane, float category, float global)
            => perModel > 0f ? perModel
             : plane ? 0f
             : link > 0f ? link
             : category > 0f ? category
             : global;
        internal static float LinkTurnRateForDesc(int descId)
            => descId >= 0 && vanillaTurnByDesc.TryGetValue(descId, out float r) ? r : 0f;
        // THE UNIT SIDE's first question (TurnRateForUnitDef, which times the strike): does the unit's own model
        // settle the rate? Yes with its rate when the pawn side's formula gives one (per-model > link > category >
        // global — EffectiveTurnRate, so the two sides cannot differ); yes with 0 for a plane (planes stay excluded
        // even from the name-based fallbacks); no for no model, and no for a model whose formula gives nothing.
        // That last "no" is the regression fix of 2026-08: an entry with no per-model rate and an unset or stale
        // profCat/descId used to DEAD-END here at 0 while the pose side happily eased the rendered pawn via its own
        // desc-keyed category — the howitzer turned but the strike chain never armed. The caller's name-based
        // fallbacks answer for it instead.
        // Its own function since 2026-12-26: TurnRateForUnitDef names the engine's clock and cannot run in the unit
        // suite, and inline there `EffectiveTurnRate(e)` could be swapped for `e.turnRate` (the link lost on the
        // unit side only) or the plane line dropped with every test green.
        internal static bool OwnTurnRateSettles(ModelEntry e, out float rate)
        {
            rate = 0f;
            if (e == null) return false;
            float er = EffectiveTurnRate(e);
            if (er > 0f) { rate = er; return true; }
            return e.profCat == CatPlane;
        }
        internal static float turnPivot = 90f;                // pivot-in-place threshold, deg (dial `pivot=`; 0 = off)
        const float PivotFailsafeSec = 4f;                    // a move start is never held longer than this

        // TRUE-BEARING AIM (2026-08-05, "turn to the exact angle needed to realistically shoot"): a vanilla map
        // bombard flips the unit to a HEX-QUANTIZED angle (GetHexagonAngleToPosition = one of six directions, up
        // to 30 deg off the target) — invisible at snap speed, glaring on an eased turn. While a strike is in
        // progress an override registered here (position-matched, like everything in this system) replaces the
        // ease TARGET with the real bearing to the target tile; the barrel lays ON the target, and after the
        // override expires the unit eases back to the game's quantized facing (the crew re-laying the gun).
        // releaseAt is THE strike's one shared clock (sync fix 2026-08-05): the attack pose teleport, the shot
        // sound/smoke and the shell schedule all fire off this single timestamp — mixing a dynamic release
        // (aligned-within-8°) with static scheduler delays desynced the bang from the recoil by ~0.25 s.
        class AimOverride { public UnityEngine.Vector3 pos; public float yaw; public float until; public float releaseAt; public float createdAt; public float dist; public bool settled; }
        [SessionScoped] static readonly List<AimOverride> aimOverrides = new List<AimOverride>();
        internal static void SetAimOverride(UnityEngine.Vector3 pos, float yaw, float duration, float releaseAt = 0f, float dist = 0f)
        {
            float now = UnityEngine.Time.time;
            for (int i = aimOverrides.Count - 1; i >= 0; i--) if (now > aimOverrides[i].until) aimOverrides.RemoveAt(i);
            foreach (var o in aimOverrides)
            { var d = o.pos - pos; d.y = 0f; if (d.sqrMagnitude < 4f) { o.pos = pos; o.yaw = yaw; o.until = now + duration; o.releaseAt = releaseAt; o.createdAt = now; o.dist = dist; o.settled = false; return; } }
            aimOverrides.Add(new AimOverride { pos = pos, yaw = yaw, until = now + duration, releaseAt = releaseAt, createdAt = now, dist = dist });
        }

        // FACING PERSISTENCE (2026-08-06, v2 — user: after the attack, settle on the CLOSEST facing in the
        // direction it shot): the override holds the aim through and after the shot, and a few seconds later
        // QUANTIZES to the nearest 30° — the hull glides the last few degrees onto a tidy facing aligned with
        // where it fired, and stays there. No yaw-change yield (v1's yield could not tell a real new order
        // from the battle choreography's own post-fight facing reset — which yanked the hull home); the
        // override releases on the NATURAL signals instead: the unit MOVES (position mismatch), the next
        // attack re-arms it, or the long-stop prune fires.
        static bool AimMaintain(UnityEngine.Vector3 pos, float rawGameYaw, out float yaw)
        {
            yaw = 0f; float now = UnityEngine.Time.time; AimOverride o = null; float best = 16f;
            for (int i = 0; i < aimOverrides.Count; i++)
            {
                if (now > aimOverrides[i].until) continue;
                var d = aimOverrides[i].pos - pos; d.y = 0f;
                if (d.sqrMagnitude < best) { best = d.sqrMagnitude; o = aimOverrides[i]; }
            }
            if (o == null) return false;
            if (!o.settled && now > (o.releaseAt > o.createdAt ? o.releaseAt : o.createdAt) + 3f)
            { o.yaw = UnityEngine.Mathf.Round(o.yaw / 30f) * 30f; o.settled = true; }   // post-shot: nearest clean facing toward the shot
            yaw = o.yaw; return true;
        }

        // GUN ELEVATION envelope (2026-08-06, user spec: "raised depending on distance to configurable max
        // angle"): for the strike override nearest `pos`, the target DISTANCE plus a 0→1 envelope — rising
        // over the turn hold (the barrel comes up while the hull lays), holding through the strike, easing
        // back down over the last 2 s of the override window (the crew lowering the gun).
        internal static bool TryAimElevAt(UnityEngine.Vector3 pos, out float dist, out float envelope, float rise, float hold, float fall)
        {
            dist = 0f; envelope = 0f;
            float now = UnityEngine.Time.time; AimOverride o = null; float best = 16f;
            for (int i = 0; i < aimOverrides.Count; i++)
            {
                if (now > aimOverrides[i].until || aimOverrides[i].dist <= 0f) continue;
                var d = aimOverrides[i].pos - pos; d.y = 0f;
                if (d.sqrMagnitude < best) { best = d.sqrMagnitude; o = aimOverrides[i]; }
            }
            if (o == null) return false;
            float relEnd = o.releaseAt > o.createdAt ? o.releaseAt : o.createdAt + 0.5f;
            // GOING UP. By default the raise TRACKS THE TURN: it ramps from the moment the aim is set to the moment
            // the turn hold releases, so the gun finishes elevating exactly as it finishes slewing — arriving aimed
            // and elevated together, ready to fire. That is why `rise` defaults to 0 and means "track the turn": a
            // fixed time cannot do this (on a long turn the gun would sit waiting at full elevation; on a short one
            // it would still be climbing when the shot went off). A positive `rise` overrides it for models that
            // want a deliberately slow, cranked-up look regardless of how far the unit had to turn.
            float upDur = rise > 0.01f ? rise : UnityEngine.Mathf.Max(0.3f, relEnd - o.createdAt);
            float up = UnityEngine.Mathf.Clamp01((now - o.createdAt) / upDur);
            // lower the barrel a few seconds after the SHOT (releaseAt), not when the override dies — with
            // facing persistence the override outlives the strike, but the gun shouldn't stay elevated forever
            // COMING BACK DOWN (2026-08-22): hold the elevation past the shot, then ease it back to the resting
            // angle. The hold was 4 s with a 2 s fall — six seconds of a gun sitting at maximum elevation after a
            // 0.67 s recoil, which reads as the gun forgetting to stand down. The hold only has to outlast the
            // attack clip so the barrel cannot start dropping mid-recoil; 1.5 s clears that with margin (and still
            // clears a lead-in of ~24 frames should one be dialled back in).
            float down = 1f - UnityEngine.Mathf.Clamp01((now - (relEnd + UnityEngine.Mathf.Max(0f, hold))) / UnityEngine.Mathf.Max(0.05f, fall));
            envelope = UnityEngine.Mathf.Min(up, down);
            dist = o.dist;
            return envelope > 0.001f;
        }
        // The strike's shared release time for the pawn nearest `pos` (false = no armed strike there).
        internal static bool TryAimRelease(UnityEngine.Vector3 pos, out float releaseAt)
        {
            releaseAt = 0f; float now = UnityEngine.Time.time; float best = 16f; bool found = false;
            for (int i = 0; i < aimOverrides.Count; i++)
            {
                if (now > aimOverrides[i].until || aimOverrides[i].releaseAt <= 0f) continue;
                var d = aimOverrides[i].pos - pos; d.y = 0f;
                if (d.sqrMagnitude < best) { best = d.sqrMagnitude; releaseAt = aimOverrides[i].releaseAt; found = true; }
            }
            return found;
        }
        static bool TryAimAt(UnityEngine.Vector3 pos, out float yaw)
        {
            yaw = 0f; float now = UnityEngine.Time.time; float best = 16f; bool found = false;
            for (int i = 0; i < aimOverrides.Count; i++)
            {
                if (now > aimOverrides[i].until) continue;
                var d = aimOverrides[i].pos - pos; d.y = 0f;
                if (d.sqrMagnitude < best) { best = d.sqrMagnitude; yaw = aimOverrides[i].yaw; found = true; }
            }
            return found;
        }

        // How far (deg) the pawn nearest `pos` still has to turn (eased yaw vs the game's target). 0 = aligned,
        // no state, or easing off. Main-thread only (pose hook + Plugin.Update), like every turnStates consumer.
        // Battle-turn spike: lets the fire-clip arm HOLD the recoil until the barrel actually faces the enemy.
        internal static float TurnMisalignAt(UnityEngine.Vector3 pos)
        {
            float now = UnityEngine.Time.time; TurnState st = null; float best = 16f;
            for (int i = turnStates.Count - 1; i >= 0; i--)
            {
                if (now - turnStates[i].lastT > 10f) continue;   // stale — pruning is ApplyTurnEase's job
                var d = turnStates[i].pos - pos; d.y = 0f;
                if (d.sqrMagnitude < best) { best = d.sqrMagnitude; st = turnStates[i]; }
            }
            if (st == null) return 0f;
            // measure against the LIVE aim override when armed: TurnState.targetYaw only refreshes on the NEXT
            // pose frame, so a battle volley checked the same frame its aim was armed read misalign 0 and fired
            // mid-turn (the map's v3/v4 race, replayed in battle)
            float target = TryAimAt(pos, out float ay) ? ay : st.targetYaw;
            return UnityEngine.Mathf.Abs(UnityEngine.Mathf.DeltaAngle(st.yaw, target));
        }

        // Seconds until the pawn nearest `pos` finishes its eased turn — OUR entries only (vanilla pawns don't
        // ease, so they keep vanilla attack pacing). Feeds the AttackFSM delay patch so the attack animation and
        // its FireProjectile mecanim event (the shell!) wait for the barrel to face the target.
        // The eased yaw of the pawn nearest `pos`, if a live turn-ease state exists there. Lets the artillery
        // hold compute remaining-turn against a target read from the (already flipped) pawn Transform — no
        // dependence on TurnState.targetYaw, which only refreshes on the NEXT pose frame (the v3/v4 race).
        internal static bool TryTurnYawAt(UnityEngine.Vector3 pos, out float yaw)
        {
            yaw = 0f;
            return TryTurnStateAt(pos, out yaw, out _);
        }

        // The eased yaw AND the ground-truth easing rate of the pawn nearest `pos`.
        internal static bool TryTurnStateAt(UnityEngine.Vector3 pos, out float yaw, out float rate)
        {
            yaw = 0f; rate = 0f;
            float now = UnityEngine.Time.time; TurnState st = null; float best = 16f;
            for (int i = turnStates.Count - 1; i >= 0; i--)
            {
                if (now - turnStates[i].lastT > 10f) continue;
                var d = turnStates[i].pos - pos; d.y = 0f;
                if (d.sqrMagnitude < best) { best = d.sqrMagnitude; st = turnStates[i]; }
            }
            if (st == null) return false;
            yaw = st.yaw; rate = st.rate; return true;
        }

        // The turn-ease rate an attacking pawn is governed by: our entry's (dial override first), else a
        // Formation Lab per-unit link — the VANILLA route (unitDef here is the simulation name, e.g.
        // "LandUnit_Era5_Common_LineInfantry (…)"; the link stores the presentation name inside it, so
        // case-insensitive contains bridges the two). 0 = no easing, vanilla pacing.
        static float rateTraceAt;
        // family-governance priority: the heaviest equipment in a unit decides its turn behavior
        static int CatPriority(int cat) => cat == CatHover ? 4 : cat == CatTurret ? 3 : cat == CatShip ? 2 : cat == CatLand ? 1 : cat == CatHuman ? 0 : -1;
        internal static float TurnRateForUnitDef(string unitDef)
        {
            var e = FindEntryForUnitDefinition(unitDef);
            if (OwnTurnRateSettles(e, out float own)) return own;
            if (string.IsNullOrEmpty(unitDef)) return 0f;
            foreach (var kv in FormationOverride.TurnRateByUnit)
                if (TurnLinkMatches(unitDef, kv.Key)) return kv.Value;   // incl. the culture-variant relaxation
            if (AnyCatRate)
            {
                // vanilla category fallback: find a pawn definition belonging to this unit and use its
                // category rate. Match BOTH directions (measured necessity): the pawn name may sit INSIDE the
                // unit name ("Era5_Common_SiegeHowitzers_01" in "LandUnit_Era5_Common_SiegeHowitzers"), or
                // EXTEND the unit core — on the map artillery renders its LIMBERED pawn
                // ("Era5_Common_SiegeHowitzersCar_01"), whose name the unit string does not contain.
                string ucore = unitDef;
                int sp = ucore.IndexOf(' ');                                   // drop " (Amplitude…Definition)"
                if (sp > 0) ucore = ucore.Substring(0, sp);
                int up = ucore.IndexOf("Unit_", StringComparison.OrdinalIgnoreCase);   // drop the LandUnit_/NavalUnit_/… domain prefix
                if (up >= 0) ucore = ucore.Substring(up + 5);
                // among the unit's pawn FAMILY the heaviest equipment governs the unit's turn behavior:
                // hover > turret > ship > land > human — a mortar's family is its GUN plus human SERVANT
                // crew, and returning the first match let the crew (human, rate 0) answer for the gun.
                int bestEff = -1; string fam = null;
                foreach (var ad in addonDefIds)
                {
                    var nm = ad.Key;
                    int us = nm.LastIndexOf('_');
                    if (us > 0 && us + 1 < nm.Length)
                    {
                        bool digits = true;
                        for (int i = us + 1; i < nm.Length; i++) if (!char.IsDigit(nm[i])) { digits = false; break; }
                        if (digits) nm = nm.Substring(0, us);
                    }
                    if (nm.Length < 6) continue;
                    bool match = unitDef.IndexOf(nm, StringComparison.OrdinalIgnoreCase) >= 0 ||
                                 (ucore.Length >= 6 && nm.IndexOf(ucore, StringComparison.OrdinalIgnoreCase) >= 0);
                    if (!match || !vanillaCatByDesc.TryGetValue(ad.Value, out int cat)) continue;
                    int eff = EffectiveCat(ad.Value, cat);
                    fam = (fam == null ? "" : fam + ", ") + $"{ad.Key}:cat{eff}";
                    if (CatPriority(eff) > CatPriority(bestEff)) bestEff = eff;
                }
                if (bestEff >= 0)
                {
                    float r = CategoryRate(bestEff);
                    if (r > 0f) return r;
                }
                if (fam != null && UnityEngine.Time.time > rateTraceAt)
                {
                    rateTraceAt = UnityEngine.Time.time + 1f;
                    Plugin.Log.LogInfo($"[TurnEase] rate 0 for '{unitDef}': family [{fam}] -> best cat {bestEff} rate 0");
                    return 0f;
                }
            }
            // resolution trace (throttled): everything above came up empty — name the state so a dead strike
            // chain is diagnosable from one log line instead of another instrumented round-trip
            if (UnityEngine.Time.time > rateTraceAt)
            {
                rateTraceAt = UnityEngine.Time.time + 1f;
                Plugin.Log.LogInfo($"[TurnEase] rate 0 for '{unitDef}': entry={(e != null ? $"{e.resourceName} (turnRate={e.turnRate}, profCat={e.profCat}, descId={e.descId})" : "-")}, links={FormationOverride.TurnRateByUnit.Count}, catRates={(AnyCatRate ? "on" : "off")}, addons={addonDefIds.Count}");
            }
            return 0f;
        }

        // Like TurnHoldSeconds, but the target is the pawn's TRANSFORM yaw — valid the same frame a bombard's
        // FlipPawnsGrid(Teleport) snaps it, when TurnState.targetYaw hasn't refreshed yet (next pose frame).
        internal static float TurnHoldTransformSeconds(object pawn)
        {
            if (!(GetMember(pawn, "Transform") is UnityEngine.Transform tr)) return 0f;
            if (!TryTurnStateAt(tr.position, out float eased, out float rate)) return 0f;
            if (rate <= 0f)   // state without a live rate (shouldn't happen) — name-resolution fallback
            {
                var unit = GetMember(pawn, "PresentationUnit");
                rate = TurnRateForUnitDef(GetMember(unit, "UnitDefinition")?.ToString() ?? "");
                if (rate <= 0f) return 0f;
            }
            // an active true-bearing override IS the aim the shot should wait for; the flipped transform
            // (hex-quantized) is the fallback when no strike override exists
            float target = TryAimAt(tr.position, out float ay) ? ay : tr.eulerAngles.y;
            float miss = UnityEngine.Mathf.Abs(UnityEngine.Mathf.DeltaAngle(eased, target));
            return miss >= 8f ? UnityEngine.Mathf.Min(miss / rate + 0.2f, 3f) : 0f;
        }

        static float holdLogAt;
        internal static float TurnHoldSeconds(object pawn, UnityEngine.Vector3 pos)
        {
            var unit = GetMember(pawn, "PresentationUnit");
            string unitDef = GetMember(unit, "UnitDefinition")?.ToString() ?? "";
            float rate = TurnRateForUnitDef(unitDef);
            if (rate <= 0f) return 0f;
            float miss = TurnMisalignAt(pos);
            float hold = miss >= 8f ? UnityEngine.Mathf.Min(miss / rate + 0.15f, 3f) : 0f;
            // eased units attack rarely — a throttled trace here is the ground truth for WHY an attack
            // did or didn't wait (rate resolution, measured misalignment, resulting hold)
            if (UnityEngine.Time.time > holdLogAt)
            { holdLogAt = UnityEngine.Time.time + 0.5f; Plugin.Log.LogInfo($"[BattleTurn] hold check '{unitDef}': rate={rate} misalign={miss:F0}deg -> hold {hold:F2}s"); }
            return hold;
        }

        static void ApplyTurnEase(ModelEntry e, object entry)
        {
            // PRECEDENCE (2026-08-06, user design): per-model Factory value > CATEGORY default (human/land/
            // turret/hover/ship, from the dial) > global `rate`. The old file-overrides-model rule surprised
            // the user ("the howitzer turned despite not being configured") — an explicit per-model value is
            // now always authoritative, and the dial provides type-level DEFAULTS instead of a blanket
            // override. PLANES (CatPlane) never ease from category OR global — the engine flies fixed-wing
            // aircraft on natural curved paths (user rule); only their own per-model rate can opt them in.
            if (e.profCat == CatLand && AnyCatRate && e.descId >= 0 &&
                GetMember(entry, "ObjectSpace") is object eos &&
                GetMember(eos, "Translation") is UnityEngine.Vector3 epos)
                TryLearnClass(e.descId, epos);   // our land-profile models refine to hover/turret too (the Comanche IS a Hover unit)
            // a model that configures HAF's own turret aim (turretBone) SELF-DECLARES as turreted — the entry's
            // declaration is a characteristic (the Jagdpanzer lesson: a stray turretBone made a casemate gun
            // traverse while the scan rightly saw no engine azimuth and called it turretless)
            float rate = EffectiveTurnRate(e);
            // Said once per model per rate: the vanilla branch has always logged its rate (`easing vanilla desc N`),
            // an entry never did, and on 2026-12-25 that line was the only way to see that a pawn of ours was being
            // eased at two rates.
            if (rate > 0f && rate != e.turnEaseLoggedRate)
            {
                e.turnEaseLoggedRate = rate;
                Plugin.Log?.LogInfo(Plugin.Inv($"[TurnEase] easing '{e.resourceName}' (desc {e.descId}) at {rate} deg/s (per-model {e.turnRate}, link {LinkTurnRateForDesc(e.descId)}, category {CategoryRateForDesc(e.descId, EntryBaseCat(e))}{(EntryBaseCat(e) != e.profCat ? " as turreted: a Turret bone is named" : "")}, global {turnRate})"));
            }
            // bank: per-model wins; then the CATEGORY bank (hoverbank/shipbank — a chopper banks, a ship
            // heels, a truck does neither); the legacy file `bank` covers models eased per-model/global-rate.
            float catBank = CategoryBank(EffectiveCat(e.descId, EntryBaseCat(e)));
            float bank = e.turnBank != 0f ? e.turnBank
                       : catBank != 0f ? catBank
                       : e.turnRate > 0f || turnRate > 0f ? turnBank
                       : 0f;
            // pivot-in-place is for things that roll, walk or sail: a helicopter translates while it yaws, a
            // plane never eases at all (the rate above is 0 unless per-model, and even then it flies a curve)
            // PER-UNIT OVERRIDE (user request 2026-08-22: "some units should completely turn, others only at large
            // angles" — configured in the Formation Override so VANILLA units get it too): a link's turnPivot > 0
            // is this unit's own threshold (1 = always turn fully first; even opts a helicopter in), < 0 = never;
            // no link = the dial under the category rule. Keyed by the entry's (vanilla) descriptor.
            ApplyTurnEaseCore(rate, bank, entry, PivotThresholdForDesc(e.descId, EffectiveCat(e.descId, EntryBaseCat(e))));
        }

        // The entry-declared base category (turretBone lifts land to turret) — shared with TurnRateForUnitDef.
        static int EntryBaseCat(ModelEntry e) => e.profCat == CatLand && !string.IsNullOrEmpty(e.turretBone) ? CatTurret : e.profCat;

        // Core easing, rate/bank already resolved — shared by our model entries and VANILLA pawns whose unit
        // carries a Formation Lab turn-ease link (rate from vanillaTurnByDesc, bank always 0 for those).
        // `pivotDeg` = this unit's PIVOT-IN-PLACE threshold (0 = never), PUBLISHED on the state for the move-start
        // hold (ShouldHoldMoveStart) — the easing itself never touches position any more.
        internal static void ApplyTurnEaseCore(float rate, float bank, object entry, float pivotDeg = 0f)
        {
            if (rate <= 0f) return;
            if (!TryGetTranslation(entry, out var tr) || !TryGetRotation(entry, out var rot)) return;   // PawnFast or reflection
            // true-bearing aim: an active strike/battle override replaces the game's yaw as the target — and
            // PERSISTS until the game itself changes facing intent (AimMaintain), so the unit stays laid on
            // its target after the shot instead of springing back to the pre-attack facing
            bool aimed = AimMaintain(tr, rot.eulerAngles.y, out float aimYaw);
            float target = aimed ? aimYaw : rot.eulerAngles.y;
            float now = UnityEngine.Time.time;
            TurnState st = null; float best = 16f;   // nearest live state within 4 world units
            for (int i = turnStates.Count - 1; i >= 0; i--)
            {
                if (now - turnStates[i].lastT > 10f) { turnStates.RemoveAt(i); continue; }
                var d = turnStates[i].pos - tr; d.y = 0f;
                if (d.sqrMagnitude < best) { best = d.sqrMagnitude; st = turnStates[i]; }
            }
            if (st == null) { st = new TurnState { pos = tr, yaw = target, lastT = now }; turnStates.Add(st); }
            float dt = UnityEngine.Mathf.Clamp(now - st.lastT, 0f, 0.1f);
            { var mv = tr - st.pos; mv.y = 0f; if (mv.sqrMagnitude > 0.02f * 0.02f) st.lastMovedT = now; }   // "is the unit rolling?" — the move-start hold only fires from standstill
            st.pos = tr; st.lastT = now; st.targetYaw = target; st.rate = rate; st.pivotDeg = pivotDeg;   // published for the holds: target for misalign, rate as GROUND TRUTH (whatever path resolved it — the strike side must never re-derive and disagree), pivotDeg for the move-start hold
            float diff = UnityEngine.Mathf.DeltaAngle(st.yaw, target);
            // NO yaw-size guard (user verdict: every angle eases, incl. full 180s). Teleports/battle placement
            // still snap NATURALLY: a pawn that jumps >4u misses its position-matched state and the fresh state
            // starts AT the target yaw. The old `snap` threshold was redundant and ate legitimate 180-turns.
            st.yaw = UnityEngine.Mathf.MoveTowardsAngle(st.yaw, target, rate * dt);
            float wantBank = UnityEngine.Mathf.Clamp(diff / 45f, -1f, 1f) * bank;   // bank ~ how hard we're turning
            st.bank = UnityEngine.Mathf.MoveTowards(st.bank, wantBank, (UnityEngine.Mathf.Abs(bank) * 3f + 30f) * dt);
            if (!aimed && UnityEngine.Mathf.Abs(UnityEngine.Mathf.DeltaAngle(st.yaw, target)) < 0.01f && UnityEngine.Mathf.Abs(st.bank) < 0.05f)
                return;   // converged on the game's own value — leave it (while AIMED we must keep writing: the game re-writes the quantized yaw every frame)
            var eased = UnityEngine.Quaternion.Euler(rot.eulerAngles.x, st.yaw, st.bank);   // keep the game's pitch; z = our bank
            SetRotation(entry, eased);   // straight into the entry (PawnFast), or the boxed TRS round-trip on reflection
        }

        // PIVOT IN PLACE = HOLD THE ARMY'S MOVE START (2026-08-22, the seventh and eighth drills): the sim feeds
        // PresentationArmy a growing positionHistory; PresentationArmy.UpdateWaitForReadyToMove (called every frame
        // from OnUpdate) hands it to the unit as DoMoveAlongTiles when the unit is idle, or EXTENDS a running move with
        // ChangeMoveTiles. A prefix that says "not yet" while the unit is idle defers the WHOLE presentation move —
        // unit holder and every pawn together — so the chunk pipeline stays in sync (holding only the pawns put them
        // 1.8 s behind the holder: the army could not extend the path, the first chunk ran to Finalize, and the unit
        // stood 1.5 s at the intermediate tile — "turns, moves, turns again, pauses"). Meanwhile the history keeps
        // growing, so on release the unit gets the longer path at once and rolls through. The pawns' facing is OURS
        // during the hold: an aim override at the unit centre with the bearing to the next history tile — the same
        // hex direction FlipPawnsGrid will stamp on release, so the ease hands over seamlessly. One hold per start.
        class MoveHold { public float releaseAt; public float armedAt; }
        [SessionScoped] static readonly Dictionary<object, MoveHold> moveHoldByUnit = new Dictionary<object, MoveHold>();
        static System.Reflection.MethodInfo miTileToVector3;
        internal static bool ShouldHoldArmyMove(object army)
        {
            if (turnStates.Count == 0) return false;
            if (!(GetMember(army, "doMoveWhenReady") is bool pending) || !pending) return false;   // nothing queued — the cheap exit every frame
            var unit = GetMember(army, "PresentationUnit");
            if (unit == null) return false;
            float now = UnityEngine.Time.time;
            if (moveHoldByUnit.TryGetValue(unit, out var h))
            {
                if (now < h.releaseAt) return true;
                // released: this frame's call starts the move. The entry lingers half a second so IsMoveHeld bridges the
                // gap until the position actually changes — else the state poll sees held->not-moving->moving, and the
                // howitzer UNFOLDS (its AFTER clip) for a frame and folds again
                if (now < h.releaseAt + 0.5f) return false;
                moveHoldByUnit.Remove(unit);
                return false;
            }
            if (Convert.ToInt32(GetMember(unit, "MoveAlongTilesState")) != 0) return false;   // not idle (Setup/MoveLoop/Finalize): an EXTENSION of a running move — vanilla
            if (!(GetMember(GetMember(unit, "PresentationEntityHolder"), "Transform") is UnityEngine.Transform ut)) return false;
            var upos = ut.position;
            TurnState st = null; float best = 16f;
            for (int i = turnStates.Count - 1; i >= 0; i--)
            {
                if (now - turnStates[i].lastT > 1f) continue;   // a live, currently-rendered state only
                var d = turnStates[i].pos - upos; d.y = 0f;
                if (d.sqrMagnitude < best) { best = d.sqrMagnitude; st = turnStates[i]; }
            }
            if (moveHoldByUnit.Count > 64)
                foreach (var k in new List<object>(moveHoldByUnit.Keys)) if (now - moveHoldByUnit[k].armedAt > 20f) moveHoldByUnit.Remove(k);
            // TWO REASONS TO HOLD, each on its own terms; the hold is the longer of the two:
            //   TURN — the unit eases (rate > 0), pivots (pivotDeg > 0) and must turn >= pivotDeg to face the next tile
            //   FOLD — the model is state-driven with a PRE-MOVE clip (the howitzer's legs): ANY move start waits for the
            //          fold, turn or no turn (user 2026-08-22: "any time a unit plays a deploy animation"). The state
            //          polls count a held unit as moving (IsMoveHeld), so the clip plays during the hold.
            string uname = GetMember(GetMember(unit, "UnitDefinition"), "Name")?.ToString() ?? "";
            var ent = uname.Length > 0 ? FindEntryForUnitDefinition(uname) : null;
            bool hasFold = ent != null && ent.animStateDriven && ent.preMoveAnimId >= 0 && ent.preMoveDur > 0f;
            bool canTurn = st != null && st.rate > 0f && st.pivotDeg > 0f;
            if (!hasFold && !canTurn) return false;
            // FROM A REAL STOP ONLY — a unit that just rolled in keeps rolling (the chunk boundary). The turn state knows
            // when the unit last moved; a model with no turn state falls back to the state poll's moving flag.
            if (st != null) { if (now - st.lastMovedT < 1f) return false; }
            else if (ent != null && ent.stateMoving.TryGetValue(GuidToLong(GetMember(unit, "GUID")), out bool mv) && mv) return false;   // map-army key (salt 0L in ProcessAnimStates)
            // the bearing from the current history tile to the next one (tile centres -> Unity world via the strike aim's ToVector3)
            float turnHold = 0f, diff = 0f, yaw = 0f; bool haveYaw = false; int idx = -1, count = 0;
            var hist = GetMember(army, "positionHistory");
            if (hist != null && GetMember(army, "currentIndexInHistory") is int ix && GetMember(hist, "Steps") is Array steps && GetMember(hist, "StepCount") is int cnt &&
                ix >= 0 && ix + 1 < cnt && ix + 1 < steps.Length)
            {
                idx = ix; count = cnt;
                var wpT = GameBinding.WorldPosition; var extT = GameBinding.WorldPositionExtensions;
                if (wpT != null && extT != null)
                {
                    if (miTileToVector3 == null) miTileToVector3 = AccessTools.Method(extT, "ToVector3");
                    int tFrom = Convert.ToInt32(GetMember(steps.GetValue(idx), "TileIndex")), tTo = Convert.ToInt32(GetMember(steps.GetValue(idx + 1), "TileIndex"));
                    if (miTileToVector3 != null &&
                        miTileToVector3.Invoke(null, new object[] { Activator.CreateInstance(wpT, tFrom), false }) is UnityEngine.Vector3 from &&
                        miTileToVector3.Invoke(null, new object[] { Activator.CreateInstance(wpT, tTo), false }) is UnityEngine.Vector3 to)
                    {
                        var dir = to - from; dir.y = 0f;
                        if (dir.sqrMagnitude >= 0.25f && dir.sqrMagnitude <= 400f)   // not the same tile / a wrapped-world artefact
                        { yaw = UnityEngine.Mathf.Atan2(dir.x, dir.z) * UnityEngine.Mathf.Rad2Deg; haveYaw = true; }
                    }
                }
            }
            if (canTurn && haveYaw)
            {
                diff = UnityEngine.Mathf.Abs(UnityEngine.Mathf.DeltaAngle(st.yaw, yaw));
                if (diff >= st.pivotDeg) turnHold = UnityEngine.Mathf.Min(diff / st.rate + 0.1f, PivotFailsafeSec);
            }
            float foldHold = hasFold ? UnityEngine.Mathf.Min(ent.preMoveDur + 0.1f, PivotFoldCapSec) : 0f;
            float hold = UnityEngine.Mathf.Max(turnHold, foldHold);
            if (hold <= 0f) return false;
            if (turnHold > 0f) SetAimOverride(upos, yaw, hold);   // the ease target for the hold: the next tile's bearing (AimMaintain reads it; it expires with the hold)
            moveHoldByUnit[unit] = new MoveHold { releaseAt = now + hold, armedAt = now };
            Plugin.Log.LogInfo($"[Pivot] holding army move {hold:F2} s: " +
                (turnHold > 0f ? $"turn {diff:F0} deg to the next tile at {st.rate:F0} deg/s (threshold {st.pivotDeg:F0})" : "no turn") +
                (hasFold ? $", pre-move fold {ent.preMoveDur:F1} s" : "") +
                $" | stood {(st != null ? (now - st.lastMovedT).ToString("F1") : "?")} s, history {idx + 1}/{count}");
            return true;
        }
        const float PivotFoldCapSec = 8f;   // a pre-move clip can be longer than a turn; still never park a unit longer than this
        // Is HAF currently holding this unit's move start? Read by the state/deploy polls so a turning unit already
        // counts as moving (its pre-move fold plays during the turn).
        internal static bool IsMoveHeld(object unit)
            => unit != null && moveHoldByUnit.TryGetValue(unit, out var h) && UnityEngine.Time.time < h.releaseAt + 0.5f;   // + the bridge to the first real step

        // TERRAIN HUG (spike/terrain-hug 2026-08-04): the engine already flies air units at a terrain-RELATIVE
        // altitude (user-verified), but that altitude ignores BUILDINGS — hence the registry position.z lift that
        // clears a city skyline. Flying that high everywhere wastes the terrain-following: this drops the unit
        // back down (`drop`, negative) whenever no district is under/ahead of it, and eases the lift back in as
        // it approaches one. Districts are enumerated from live PresentationDistrict components (cached ~3s —
        // they're static) and matched on the horizontal plane only. The probe point LEADS the unit along its own
        // movement vector (`lookahead`), so it climbs BEFORE the buildings, like a pilot, instead of reacting.
        // Runs AFTER ApplyPositionOffset: position.z stays the city-clearing height, this subtracts over open
        // ground. Live-tuned via BepInEx/config/haf_hugterrain.txt; drop 0 or no file = off.
        internal static float hugDrop = 0f, hugRadius = 0f, hugLookahead = 3f, hugEase = 4f, hugCliff = 1f;
        [ProcessLived("dial-driven list, rebuilt from the dial")] internal static readonly List<string> hugOnly = new List<string>();   // name whitelist (empty = all)
        [ProcessLived("dial-driven list, rebuilt from the dial")] internal static readonly List<string> hugSkip = new List<string>();   // name blacklist (farms, exploitations)
        // BUILT-IN default blacklist: these district kinds are FLAT (cultivated tiles — fields, vineyards, mines —
        // and rubble), so they must never make an aircraft climb. It's a property of Humankind's data, not a user
        // preference, so it applies whenever the dial file specifies no filter of its own — deleting the file
        // can't resurrect the "cruises high over farmland" bug.
        [ProcessLived("constant")] static readonly List<string> hugSkipDefault = new List<string> { "Exploitation", "Ruin" };
        [ProcessLived("per-scan scratch")] static readonly List<UnityEngine.Vector3> districtPts = new List<UnityEngine.Vector3>();
        static float districtNextScan, districtMinNext, tileSpacing; static bool hugDirty = true;
        class HugState { public UnityEngine.Vector3 pos; public UnityEngine.Vector3 dir; public float cur; public float lastT; public float cliff; public int cliffFrame = -100; }
        [SessionScoped] static readonly List<HugState> hugStates = new List<HugState>();

        internal static void RearmDistrictScan() { hugDirty = true; hugScanLogged = false; }   // a district was built / the session reset: refresh the hug map on the next tick (3 s min spacing)

        // Ground height under a world point via a downward physics raycast (float.MinValue = nothing hit).
        // One-shot log of the first hit so we know WHAT we're standing on — and, if nothing ever hits, that the
        // terrain is collider-less and cliff anticipation needs the tile-elevation route instead.
        static bool cliffProbeLogged;
        static float GroundHeight(UnityEngine.Vector3 p)
        {
            try
            {
                // RaycastAll + take the LOWEST hit, skipping units: the first version used a plain Raycast and
                // measured the helicopter's OWN army collider ("hit 'PresentationArmy #64685'"), i.e. it compared
                // unit heights instead of ground and the cliff climb was noise. Armies/units sit on layer 10 and
                // are named Presentation*; the ground is whatever remains underneath them.
                var hits = UnityEngine.Physics.RaycastAll(new UnityEngine.Vector3(p.x, p.y + 80f, p.z),
                                                          UnityEngine.Vector3.down, 400f);
                float best = float.MinValue; string bestName = null; int bestLayer = -1;
                for (int i = 0; i < hits.Length; i++)
                {
                    var col = hits[i].collider;
                    if (col == null) continue;
                    var nm = col.name ?? "";
                    if (col.gameObject.layer == 10 || nm.StartsWith("Presentation", StringComparison.Ordinal)) continue;
                    if (best == float.MinValue || hits[i].point.y < best)   // lowest = the ground, not rooftops
                    { best = hits[i].point.y; bestName = nm; bestLayer = col.gameObject.layer; }
                }
                if (!cliffProbeLogged)
                {
                    cliffProbeLogged = true;
                    var all = string.Join(", ", hits.Select(h => $"{h.collider?.name}(L{h.collider?.gameObject.layer},y{h.point.y:0.#})").Take(6));
                    Plugin.Log.LogInfo(best > float.MinValue
                        ? $"[Hug] cliff probe: ground '{bestName}' (layer {bestLayer}) at y={best:0.##}, unit y={p.y:0.##} | all hits: {all}"
                        : $"[Hug] cliff probe: NO ground collider (only units/none) — cliff anticipation inert. Hits: {(hits.Length == 0 ? "none" : all)}");
                }
                return best;
            }
            catch { }
            return float.MinValue;
        }

        static void RescanDistricts()
        {
            float now = UnityEngine.Time.time;
            // FindObjectsOfType(PresentationDistrict) is a ~50 ms scene scan; at 3 s it cost ~0.5 ms/frame, charged to the
            // helicopter whose frame triggered it (FrameCost 2026-08-21, PoseDonor). Districts change only when something is
            // BUILT — and the district hook sees every build (RearmDistrictScan marks the list dirty) — so: rescan when dirty
            // (no sooner than 3 s after the last scan) or after 30 s, whichever first.
            if (!hugDirty && now < districtNextScan) return;
            if (now < districtMinNext) return;
            districtNextScan = now + 30f; districtMinNext = now + 3f; hugDirty = false;
            // OWN BUCKET (2026-08-23). Everything below is a FindObjectsOfType scene walk — a one-off stall, not a
            // per-frame cost — and it was being charged to whichever helicopter's frame happened to trigger it.
            // Measured that way it read as 492 µs of DonorWorld's 496 µs and made the donor branch look like the
            // pose hook's problem; the donor's real per-pawn cost is ~4 µs. Timing it here separates the stall from
            // the pose, so both numbers mean what they say.
            long tScan = FrameCost.Begin();
            try
            {
                var dt = GameBinding.PresentationDistrict;
                if (dt == null) return;
                districtPts.Clear();
                var names = new List<string>();
                foreach (var o in UnityEngine.Object.FindObjectsOfType(dt))
                {
                    if (!(o is UnityEngine.Component c) || c == null) continue;
                    // NOT every PresentationDistrict is a BUILDING: Humankind renders cultivated tiles
                    // (farms, vineyards, mines) as districts too, and lifting over farmland defeats the
                    // whole feature. Filter by name — `only=` (whitelist) or `skip=` (blacklist), both
                    // live-tunable substrings, so the classification is dialed without a rebuild.
                    // The GameObject is always "PresentationDistrict(Clone)" — useless. The real identity is the
                    // private `constructibleDefinitionName` (e.g. Extension_Base_CityCenter, an Exploitation_*
                    // for a cultivated tile), which is exactly the built-vs-farmed distinction we need.
                    string nm = GetMember(c, "constructibleDefinitionName")?.ToString();
                    if (string.IsNullOrEmpty(nm)) nm = c.gameObject.name ?? "";
                    if (!hugScanLogged && names.Count < 40) names.Add(nm);
                    var skip = hugSkip.Count > 0 || hugOnly.Count > 0 ? hugSkip : hugSkipDefault;
                    if (hugOnly.Count > 0 && !hugOnly.Any(s => nm.IndexOf(s, StringComparison.OrdinalIgnoreCase) >= 0)) continue;
                    if (skip.Count > 0 && skip.Any(s => nm.IndexOf(s, StringComparison.OrdinalIgnoreCase) >= 0)) continue;
                    districtPts.Add(c.transform.position);
                }
                if (names.Count > 0)
                    Plugin.Log.LogInfo("[Hug] district names seen: " + string.Join(" | ", names.Distinct().Take(40)));
                // TILE SCALE, measured not guessed: the median nearest-neighbour distance between districts IS
                // the tile spacing (adjacent districts sit one tile apart). `radius` then means "this tile only"
                // instead of an arbitrary world distance — the difference between climbing OVER the buildings and
                // climbing for the whole neighbourhood around them.
                // TILE SPACING IS MEASURED ONCE, NOT EVERY RESCAN (2026-08-23).
                // This is O(n²): every district's distance to every other, to take the median nearest-neighbour gap.
                // At the district counts this map actually reaches — the SelectorTile fix measured 2,668 tracked
                // districts — that is ~7 MILLION distance computations, re-run on every rescan (dirty, min 3 s
                // apart) for the whole session. And it re-derives a CONSTANT: tile spacing is a property of the
                // map's hex grid, identical on the first scan and the fiftieth. Districts get built; the grid they
                // sit on does not move.
                // A SAMPLE is also enough for a median: the pairwise loop is capped so a large empire costs the same
                // as a small one. Both guards, not one — measuring once bounds the frequency, sampling bounds the
                // size, and a 200-district sample of a hex grid gives the same median as 2,668 of them.
                if (tileSpacing <= 0.01f && districtPts.Count > 1)
                {
                    const int SpacingSample = 200;
                    int n = districtPts.Count < SpacingSample ? districtPts.Count : SpacingSample;
                    var nn = new List<float>(n);
                    for (int i = 0; i < n; i++)
                    {
                        float b = float.MaxValue;
                        for (int j = 0; j < districtPts.Count; j++)   // nearest over ALL, sampled over the first n
                        {
                            if (i == j) continue;
                            float dx = districtPts[i].x - districtPts[j].x, dz = districtPts[i].z - districtPts[j].z;
                            float d2 = dx * dx + dz * dz;
                            if (d2 < b) b = d2;
                        }
                        if (b < float.MaxValue) nn.Add(UnityEngine.Mathf.Sqrt(b));
                    }
                    if (nn.Count > 0) { nn.Sort(); tileSpacing = nn[nn.Count / 2]; }
                }
                if (!hugScanLogged)
                {
                    hugScanLogged = true;
                    Plugin.Log.LogInfo($"[Hug] district scan: {districtPts.Count} PresentationDistrict(s), tile spacing ~{tileSpacing:0.##} " +
                                       $"=> auto radius {tileSpacing * 0.55f:0.##} (radius<=0 in the dial file uses this)");
                }
            }
            catch (Exception ex) { Plugin.Log.LogWarning("[Hug] district scan: " + ex.Message); }
            finally { FrameCost.End(FrameCost.HugScan, tScan); }
        }
        static bool hugScanLogged, hugWasOver;

        static void ApplyTerrainHug(ModelEntry e, object entry)
        {
            // PER-MODEL first (the Factory's "Terrain hug — drop"), with the live dial file as an OVERRIDE for
            // in-game tuning: a non-zero haf_hugterrain.txt `drop` wins so a session can be dialed by feel, and
            // clearing it (drop=0/no file) falls back to whatever each model shipped with.
            float drop = hugDrop != 0f ? hugDrop : e.hugDrop;
            float lookahead = hugDrop != 0f ? hugLookahead : e.hugLookahead;
            if (drop == 0f) return;
            RescanDistricts();
            if (!TryGetTranslation(entry, out var tr)) return;
            float now = UnityEngine.Time.time;
            HugState st = null; float best = 16f;
            for (int i = hugStates.Count - 1; i >= 0; i--)
            {
                if (now - hugStates[i].lastT > 10f) { hugStates.RemoveAt(i); continue; }
                var d = hugStates[i].pos - tr; d.y = 0f;
                if (d.sqrMagnitude < best) { best = d.sqrMagnitude; st = hugStates[i]; }
            }
            if (st == null) { st = new HugState { pos = tr, cur = 0f, lastT = now }; hugStates.Add(st); }
            float dt = UnityEngine.Mathf.Clamp(now - st.lastT, 0f, 0.1f);
            var step = tr - st.pos; step.y = 0f;
            if (step.sqrMagnitude > 1e-6f) st.dir = UnityEngine.Vector3.Lerp(st.dir, step.normalized, 0.25f);   // smoothed heading
            st.pos = tr; st.lastT = now;
            // probe AHEAD of the unit so the climb anticipates the skyline
            var probe = tr + st.dir * lookahead;
            // radius <= 0 => AUTO: a bit over half the measured tile spacing, i.e. "this district's own tile".
            // A wider radius lifts the unit for every field and forest NEXT to the city (observed: cruising high
            // over farmland with one building two tiles away).
            float rad = hugRadius > 0f ? hugRadius : (tileSpacing > 0.01f ? tileSpacing * 0.55f : 3f);
            bool overDistrict = false;
            float r2 = rad * rad, nearest2 = float.MaxValue;
            for (int i = 0; i < districtPts.Count; i++)
            {
                float dx = districtPts[i].x - probe.x, dz = districtPts[i].z - probe.z;
                float d2 = dx * dx + dz * dz;
                if (d2 < nearest2) nearest2 = d2;
                if (d2 < r2) { overDistrict = true; break; }
            }
            // calibration aid: log only when the verdict FLIPS (not per frame), with the distance that decided it
            if (overDistrict != hugWasOver)
            {
                hugWasOver = overDistrict;
                Plugin.Log.LogInfo($"[Hug] {(overDistrict ? "OVER district -> climbing" : "open ground -> descending")} " +
                                   $"(nearest district {UnityEngine.Mathf.Sqrt(nearest2):0.##}, radius {rad:0.##}, tile ~{tileSpacing:0.##})");
            }
            // CLIFF ANTICIPATION (user request): the engine's terrain following is tied to the tile the unit is
            // ON, so a step up in the ground arrives at the cell boundary — the aircraft rises INTO the cliff
            // instead of over it. Probe the ground under the same lead point: if it stands higher than the
            // ground here, add that difference NOW so the climb starts before the edge; on arrival the engine's
            // own altitude catches up and the extra decays to zero. Climb-only (a descent handled early would
            // fly us at the LOWER level while still over the high ground). Uses a physics raycast — if the
            // terrain has no collider the probe simply finds nothing and the feature no-ops (logged once).
            float cliff = 0f;
            if (hugCliff > 0f)
            {
                // TWO Physics.RaycastAll per pawn per FRAME was the helicopters' whole cost (FrameCost 2026-08-21: ~50 µs
                // per pawn, plus a hit-array alloc each). The probe is eased through st.cur anyway, so sample it at ~5 Hz
                // per pawn state (every 15 frames = 0.5 s at 30 fps) and hold the value between samples — the climb still starts before the edge.
                int fr = UnityEngine.Time.frameCount;
                if (fr - st.cliffFrame >= 15)
                {
                    st.cliffFrame = fr;
                    float gHere = GroundHeight(tr), gAhead = GroundHeight(probe);
                    st.cliff = gHere > float.MinValue && gAhead > float.MinValue && gAhead > gHere ? UnityEngine.Mathf.Min(gAhead - gHere, 12f) * hugCliff : 0f;
                }
                cliff = st.cliff;
            }
            // target: 0 near a district (keep the full position.z lift) or `drop` over open ground, plus any
            // cliff pre-climb
            st.cur = UnityEngine.Mathf.MoveTowards(st.cur, (overDistrict ? 0f : drop) + cliff, hugEase * dt);
            if (UnityEngine.Mathf.Abs(st.cur) < 0.001f) return;
            tr.y += st.cur;
            SetTranslation(entry, tr);
        }

        // ObjectSpace.Rotation as a UnityEngine.Quaternion: it may BE one, or an Amplitude quaternion type with the
        // same x/y/z/w layout — read the components reflectively in that case. False (identity) if unreadable.
        // Same shape as TryQuaternion, for the TRANSLATION half of a decoded pose — [AnimDiag] needs it to answer
        // "did a kept location curve survive to the GPU?", which rotation-only reporting could never show.
        static bool TryVector3(object o, out UnityEngine.Vector3 v)
        {
            if (o is UnityEngine.Vector3 uv) { v = uv; return true; }
            try
            {
                v = new UnityEngine.Vector3(
                    Convert.ToSingle(GetMember(o, "x")), Convert.ToSingle(GetMember(o, "y")),
                    Convert.ToSingle(GetMember(o, "z")));
                return true;
            }
            catch { v = UnityEngine.Vector3.zero; return false; }
        }

        static bool TryQuaternion(object o, out UnityEngine.Quaternion q)
        {
            if (o is UnityEngine.Quaternion uq) { q = uq; return true; }
            try
            {
                q = new UnityEngine.Quaternion(
                    Convert.ToSingle(GetMember(o, "x")), Convert.ToSingle(GetMember(o, "y")),
                    Convert.ToSingle(GetMember(o, "z")), Convert.ToSingle(GetMember(o, "w")));
                return true;
            }
            catch { q = UnityEngine.Quaternion.identity; return false; }
        }

        // Runtime scale multiplier: fix an animated model baked at the wrong scale WITHOUT a re-bake (the howitzer's 100x FBX
        // unit-conversion oversize -> scale 0.01). Multiplies the pawn's ObjectSpace.Scale each frame.
        static void ApplyScale(ModelEntry e, object entry)
        {
            if (e.scale == 1f || e.scale <= 0f) return;
            if (PawnFast.Scale != null && PawnFast.SetScale != null) { PawnFast.SetScale(entry, PawnFast.Scale(entry) * e.scale); if (!scaleLogged) { scaleLogged = true; Plugin.Diag($"[Uni] {e.resourceName} runtime scale x{e.scale} (fast path)"); } return; }
            var oss = GetMember(entry, "ObjectSpace");
            var scObj = GetMember(oss, "Scale");
            if (scObj is float sf) SetMember(oss, "Scale", sf * e.scale);
            else if (scObj is UnityEngine.Vector3 sv) SetMember(oss, "Scale", sv * e.scale);
            else if (scObj != null) { try { SetMember(oss, "Scale", Convert.ToSingle(scObj) * e.scale); } catch { } }
            SetMember(entry, "ObjectSpace", oss);
            if (!scaleLogged) { scaleLogged = true; Plugin.Diag($"[Uni] {e.resourceName} runtime scale x{e.scale} (ObjectSpace.Scale was {scObj})"); }
        }

        // Diagnostic: dump the pawn's runtime transform once per model — a zero/huge Scale or an off Translation explains a
        // model that's fine in the editor preview but invisible in-game (docs/Firing-On-Attack.md).
        static void LogPoseHookOnce(PawnCtx ctx, ModelEntry e)
        {
            if (poseHookSeen == null) poseHookSeen = new HashSet<string>();
            if (!poseHookSeen.Add(e.resourceName)) return;
            var pose0 = GetMember(ctx.entry, "Pose0");   // one-shot per entry: reflection is fine here
            var osd = GetMember(ctx.entry, "ObjectSpace");
            Plugin.Diag($"[Uni] pose hook: '{e.resourceName}' -> Pose0 anim {e.animId} (skelId {ctx.skelId} -> {e.skeletonId}, desc {ctx.descId}); " +
                $"ObjectSpace T={GetMember(osd, "Translation")} S={GetMember(osd, "Scale")} R={GetMember(osd, "Rotation")} poseW={GetMember(pose0, "Weight")}");
        }

    }
}
