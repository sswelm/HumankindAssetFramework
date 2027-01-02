using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text.RegularExpressions;
using BepInEx;
using HarmonyLib;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;             // provided by the game (mod.io); robust registry parse where JsonUtility no-ops in the game runtime

namespace HumankindAssetFramework
{
    // Generic, registry-driven model injector — the runtime half of the Universal Baker. Reads haf_models.json from
    // BepInEx/config (written by the editor), registers every baked skeleton, and on each unit's AddOn.Load repoints
    // the matching pawn definition onto its skeleton using the proven self-discovery (read the host's body mesh name,
    // rename ours to match, resolve, skin via <bodyMesh>_OutputLayer). One patch handles any number of models.
    // One pawn's published movement state (STATE-DRIVEN models, Phase 2): written by the main-thread poll
    // (ProcessAnimStates), read by the per-frame pose hook via nearest-position match (the deploy poll's approximation).
    internal struct StateSample { public UnityEngine.Vector3 pos; public bool moving; public float stoppedAt; public float moveStartedAt; public bool combat; public float combatChangedAt; }

    /// <summary>One fragment the plugin appended to a pawn definition addon's FragmentEntries.</summary>
    internal sealed class AppendedFragment
    {
        public WeakReference Addon;   // the PresentationPawnDefinitionAddOn (the game owns it)
        public int Index;             // its place in that addon's FragmentEntries
        public string Name;           // its mesh name
        public bool HandProp;         // the hand prop (its mesh lives in the PROP's collection), else an overflow chunk
        public int DefId = -1;        // the definition's descriptor id, set where the descriptor arrays were readable: the smoke judges only those
    }

    internal class ModelEntry : Haf.Schema.HafModelSchema   // the ~64 shared behavioral/sound/prop fields live in Haf.Schema now (one definition, inherited); only GUID (sa/sb/..), runtime-state, and non-shared fields stay below
    {
        public string coreDesc = "";     // pawnDescription minus the trailing _NN instance suffix, computed ONCE at registry publish. The per-frame movement polls + the sim-thread FindEntryForUnitDefinition matched units by re-running Regex.Replace(pawnDescription,"_[0-9]+$","") per entry per unit — pure garbage since it's a load-time constant. Read-only after publish (safe from any thread).
        public string bakedUtc = "";     // when the Factory last baked this entry (UTC, ISO 8601; "" = baked before 2026-11-19, when the registry began to keep it). Shown in the F8 unit table; nothing else reads it.
        public int sa, sb, sc, sd, ta, tb, tc, td;   // skeleton + atlas Amplitude guid components
        public int ma, mb, mc, md;                   // The baked Flag and Banner tint mask's Amplitude GUID (registry `tintMask`, all 0 = none).
        public UnityEngine.Texture2D flagMaskTex;    // that mask, loaded (a bundle asset: never Destroy it). null = this model tints nothing
        public bool flagMaskTried;                   // one load attempt per session
        // FULL-SIZE PICTURES (UniversalInject.Pages.cs): the registry's `pageAtlas`, four numbers (an Amplitude GUID) per slot from 1 on;
        // null or empty = the model has one atlas. NOT named after the key: a whitelisted key binds to a public field of its name.
        public int[] pageGuids;
        public UnityEngine.Texture2D[] pageTex;      // those textures, loaded (bundle assets: never Destroy them); [slot - 1], null = did not load
        public bool pageTexTried;                    // one load attempt per session
        public object[] pageLayers;                  // [slot - 1]: our clone of the model's layer that shows that slot's texture (ours to Destroy on re-arm)
        public object skeleton;
        public object hostOutputLayer;
        public UnityEngine.Texture2D tex;
        public bool texOwned;            // true only when `tex` is a texture WE created (LoadSkinPng / BuildAdjustedAtlas) and may Destroy on re-arm. FALSE when `tex` is the raw bundle atlas from LoadAtlas — Destroying that unloads the shared asset so AssetDatabase.LoadAsset then returns NULL (the organ-gun-goes-red-on-reload bug).
        public string layerHint = "";
        public object isolatedLayer;     // our private clone of the host output layer (texture isolation)
        // ---- CLIP ROLES: ONE TABLE (Cut A, 2026-08-21; see ClipRoles.cs). The PRIMARY role is the model's own clip (a
        // drone's spinning-prop 'hover'; not authored = static model, no pose override). The eight STATE-DRIVEN roles
        // (Phase 2, 2026-07-19) each hold their own baked ClipCollection sharing the one skeleton: MOVE plays while the
        // unit travels, AFTER once on stopping, ATTACK once per ranged attack, COMBAT replaces idle while the army is
        // locked in battle, PRE-MOVE once when the unit starts moving (the howitzer folding), IDLE-OVERRIDE is a stance
        // baked as a role (the stance-as-PRIMARY trap encodes ~identity and renders as REST — the howitzer's "forgot to
        // deploy"), IDLE-ALT / IDLE-ALT-2 are occasional flavor one-shots (the tiger's howl / groom) on the jittered
        // idleAltInterval cadence. Guids come from the pack's clip* arrays (both parse paths fill the table); the
        // collection, animId and duration are resolved at registration. Every "all roles" site loops ClipRoles.All.
        public readonly ClipBinding[] Roles = ClipRoles.NewTable();
        public ClipBinding Role(ClipRole r) => Roles[(int)r];
        // Named accessors — sugar INTO the table for the per-role call sites (the pose hook reads `e.attackAnimId`, not
        // `e.Roles[3].animId`). They cannot drift from the table because they ARE the table.
        public object clipColl     { get => Roles[0].coll; set => Roles[0].coll = value; }
        public int    animId       { get => Roles[0].animId; set => Roles[0].animId = value; }
        public float  animDuration { get => Roles[0].dur; set => Roles[0].dur = value; }   // clip duration (s); PawnEntryPose.Time is NORMALIZED (Mathf.Repeat(Time,1) = one loop), so Time = seconds/duration plays it at real speed with every frame
        public object moveClipColl     { get => Roles[1].coll; set => Roles[1].coll = value; }
        public object afterClipColl    { get => Roles[2].coll; set => Roles[2].coll = value; }
        public object attackClipColl   { get => Roles[3].coll; set => Roles[3].coll = value; }
        public object combatClipColl   { get => Roles[4].coll; set => Roles[4].coll = value; }
        public object preMoveClipColl  { get => Roles[5].coll; set => Roles[5].coll = value; }
        public object idleClipColl     { get => Roles[6].coll; set => Roles[6].coll = value; }
        public object idleAltClipColl  { get => Roles[7].coll; set => Roles[7].coll = value; }
        public object idleAlt2ClipColl { get => Roles[8].coll; set => Roles[8].coll = value; }
        public int moveAnimId     { get => Roles[1].animId; set => Roles[1].animId = value; }
        public int afterAnimId    { get => Roles[2].animId; set => Roles[2].animId = value; }
        public int attackAnimId   { get => Roles[3].animId; set => Roles[3].animId = value; }
        public int combatAnimId   { get => Roles[4].animId; set => Roles[4].animId = value; }
        public int preMoveAnimId  { get => Roles[5].animId; set => Roles[5].animId = value; }
        public int idleAnimId     { get => Roles[6].animId; set => Roles[6].animId = value; }
        public int idleAltAnimId  { get => Roles[7].animId; set => Roles[7].animId = value; }
        public int idleAlt2AnimId { get => Roles[8].animId; set => Roles[8].animId = value; }
        public float moveDur     { get => Roles[1].dur; set => Roles[1].dur = value; }
        public float afterDur    { get => Roles[2].dur; set => Roles[2].dur = value; }
        public float attackDur   { get => Roles[3].dur; set => Roles[3].dur = value; }
        public float combatDur   { get => Roles[4].dur; set => Roles[4].dur = value; }
        public float preMoveDur  { get => Roles[5].dur; set => Roles[5].dur = value; }
        public float idleDur     { get => Roles[6].dur; set => Roles[6].dur = value; }
        public float idleAltDur  { get => Roles[7].dur; set => Roles[7].dur = value; }
        public float idleAlt2Dur { get => Roles[8].dur; set => Roles[8].dur = value; }
        // The state machine (StatePose / ProcessAnimStates) must run whenever ANY state role resolved — NOT just move.
        // Gating on moveAnimId alone meant a move-less state-driven model (idle+attack, no move clip) armed fires that
        // never animated — StatePose was never entered (critical-review #8). A loop over the table cannot repeat that.
        public bool AnyStateRole { get { for (int i = 1; i < Roles.Length; i++) if (Roles[i].animId >= 0) return true; return false; } }
        // Per-pawn phase, TRACKED BY POSITION. The pawn entry carries no stable identity (only poses, bone
        // rotations and ObjectSpace), and its array slot is NOT stable: changing camera zoom swaps LODs, the
        // engine re-adds every pawn, and slot-derived phases jump — the animation visibly snapped on every zoom.
        // Position is intrinsic to the pawn, so a nearest-match tracker survives the rebuild AND follows the pawn
        // as it sails. Match radius is deliberately small (well under formation spacing, far over per-frame travel).
        internal class PawnPhase { public UnityEngine.Vector3 pos; public float phase; public float seen; }
        [Locked("per-pawn phase list mutated and read inside the pose hook — Architecture.md 2")] public readonly List<PawnPhase> phaseTracks = new List<PawnPhase>();
        public float phaseLogAt = 0f;        // throttle for the [Phase] census
        public float idleAltNextAt, idleAltStart = -1f, idleAltChosenDur = 1f;   // session cadence state (per entry = one voice per unit type)
        public int idleAltChosenId = -1;
        public UnityEngine.Vector3 idleAltPos;   // which pawn is performing this firing (nearest-match, same 4u radius class)
        // HAND PROP (weapon axis, 2026-07-19): a rigid Prop-Lab mesh glued to a bone of OUR skeleton — the soldier's
        // gun. The donor (an APC) has no weapon slots, so the plugin CONSTRUCTS the FragmentEntry itself at repoint
        // time instead of riding the vanilla slot path. All four are runtime-only registry strings.
        public string rotorSpinBones = "";  // reclaim rotor bones the donor clip hijacks: "BoneName@axis;BoneName@axis" (axis 0/1/2, per-model like turretAxis). Each named bone gets a BoneRotation slot with a constantly-advancing angle — the aim-layer override outranks the clip's channel, so the rotor spins flat about the chosen axis while the donor clip drives the body.
        public float rotorSpinSpeed = 720f; // rotor spin rate, degrees/second (720 = 120 RPM)
        public int[] rotorIdx; public int[] rotorAxis;   // resolved bone indices + axes (cached once)
        public int[] rotorTrimIdx = new int[0], rotorTrimAxis = new int[0]; public float[] rotorTrimDeg = new float[0]; public string rotorTrimSig;   // rotor-trim dial lines resolved to THIS rig's bone slots, re-resolved only when the dial file changes (perf 2026-08-21)
        public bool vfxSilencedLogged;    // session flag: log the first suppressed event once per entry
        public int turretBoneIdx = -2;    // cached bone index for turretBone (-2 = not resolved yet, -1 = not found). Resolved once from e.skeleton.BoneInfos.
        public int gunElevBoneIdx = -2;   // cached bone index (-2 = unresolved, -1 = not found)
        public string muzzleBoneName;     // cached FULL bone name resolved from muzzleBone (null = not resolved yet, "" = not found on our skeleton).
        public UnityEngine.Vector3 muzzleOffsetV; public bool muzzleOffsetParsed;   // parsed once per session
        public bool attackOpenLogged;   // diagnostic: log the attack clip's first frame once per shot
        public float turnEaseLoggedRate = float.NaN;   // session: the rate the [TurnEase] easing line last reported for this entry (NaN = never)
        public bool turretSlotLogged;     // session flag: the [Turret] heading line, once per entry
        public bool donorAimSettled;      // the donor-bone warning (DonorAimWarning): this model has had its line, or is known to need none
        public float donorAimLookAt;      // ... and while it is watched: the hook's clock at which to look again
        public float donorAimLookNow = float.NaN;   // ... and the clock of the frame in which a look is running: every donor-made pawn of the model looks in that frame (NaN = none yet)
        public float donorAimLookGap = 1f;          // ... and the seconds to the look after the next one: 1, 2, 4 ... 32 (DonorAimLookMax)
        public bool muzzlePinLogged;      // session flag: log the first StartVFXEvent pin once per entry
        public object handPropLayer;      // session-scoped: our PRIVATE clone of the borrowed weapon output layer, painted with the prop's own atlas (<prop>_Atlas)
        public UnityEngine.Texture2D propAtlasTex;   // session-scoped: the prop atlas — repainted EVERY TICK like the unit retexture (the game resets the material; a one-shot paint flip-flopped between sessions)
        [MainThread("ProcessAnimStates poll")] public readonly Dictionary<long, UnityEngine.Vector3> stateLastPos = new Dictionary<long, UnityEngine.Vector3>();  // MAIN thread poll: unit GUID -> last render pos
        [MainThread("ProcessAnimStates poll")] public readonly Dictionary<long, bool> stateMoving = new Dictionary<long, bool>();                                 // unit GUID -> was moving last poll (detects the moving->stopped flip)
        [MainThread("ProcessAnimStates poll")] public readonly Dictionary<long, float> stateStoppedAt = new Dictionary<long, float>();                            // unit GUID -> Time.time the unit stopped moving
        [MainThread("ProcessAnimStates poll")] public readonly Dictionary<long, float> stateMoveStartedAt = new Dictionary<long, float>();                       // unit GUID -> Time.time the unit STARTED moving (the PRE-MOVEMENT one-shot window, e.g. the howitzer folding)
        [MainThread("ProcessAnimStates poll")] public readonly Dictionary<long, bool> stateCombat = new Dictionary<long, bool>();                               // unit GUID -> was battle-locked last poll (detects the combat flip)
        [MainThread("ProcessAnimStates poll")] public readonly Dictionary<long, float> stateCombatChangedAt = new Dictionary<long, float>();                    // unit GUID -> Time.time combat last FLIPPED (the combatZ ease ramp start)
        [Locked("published by ProcessAnimStates, read by the pose hook — Architecture.md 2")] public readonly List<StateSample> stateSamples = new List<StateSample>();   // published for the pose hook (lock on it); pos = pawn render position
        public int skeletonId = -1;      // runtime AnimationManager skeleton index of our registered skeleton (to match PawnManager.PawnEntry.SkeletonId)
        public int descId = -1;          // runtime PawnDescriptorId of our unit (learned from the correctly-skinned pawn), to spot the wrong-skeleton twin the game spawns for the same unit
        // THE FRAGMENTS WE APPENDED (hand prop, multi-mesh chunks), each by IDENTITY: the addon it was appended to (weak -
        // the game owns it), its index in that addon's FragmentEntries, and its mesh name as the guard for an array the
        // game has rebuilt since. ReloadFragments leaves the hand prop's entry alone on the addon's later Loads,
        // InjectHandProp knows by it that the prop is already there, and the F8 smoke reads the RECORDED entry and
        // checks its encoded id against the descriptor's live block.
        // Not by name alone (two reviews of PR #113): a donor fragment may carry the name, and a live namesake made a
        // dead prop read as held. Not by encoding: FormationOverride.MaybeScaleFragments (`scaleMode="data"`)
        // re-encodes every fragment IN PLACE in the same Load hook (review of PR #53). Not by block position: the
        // game's registration moves the block (2026-09-14: two healthy units flagged). The index on the ADDON is
        // stable: both of our appends go to the end and nothing reorders the array.
        // PER ADDON: a model entry serves every pawn definition its pawnDescription fits (LongestMatch is a substring
        // match - the _01, _02 variants of one unit), each with its own addon. Cleared on re-arm.
        [MainThread("the injection sites (addon Load hook) write, ReloadFragments and the F8 smoke read, RearmModelRegistration clears")] public readonly List<AppendedFragment> appended = new List<AppendedFragment>();
        public bool fragsLogged;         // one-shot: dump the donor's fragment mesh names once, so the modder can find hide targets
        public bool nationFlagReady;     // session-scoped: the bake shipped the Flag part as a piece of its own plus its picture copy, and the piece is in the unit's draw list (UniversalInject.NationFlags.cs). Cleared on re-arm.
        public bool repointed;
        public float lastPoseHookAt = -1f;   // Time.time the pose hook last matched a live pawn to this entry (smoke: pose-hook liveness); -1 = never this session
        // PER-INSTANCE fire, so only the howitzer that actually bombarded animates (not every howitzer of the type):
        [Concurrent("the ONE ModelEntry field the SIM-thread hooks touch: Hk_ArtilleryStrike enqueues, ProcessFireQueues drains on the main thread — Architecture.md 2")] public readonly System.Collections.Concurrent.ConcurrentQueue<long> fireGuidQueue = new System.Collections.Concurrent.ConcurrentQueue<long>();  // SIM thread enqueues the firing unit's SimulationEntityGUID; Plugin.Update (main thread) drains it (no Unity access on the sim thread).
        [Locked("armed by OnPawnAttack, read + pruned by the pose hook and ProcessFireQueues — Architecture.md 2")] public readonly List<FireInstance> activeFires = new List<FireInstance>();  // MAIN/render thread only (locked): each firing pawn's render position + start time; the pose hook plays the clip on the pawn nearest an active fire.
        // DEPLOY-ON-STOP (a HELD state, not a one-shot): the clip rests at the DEPLOYED pose by default and snaps to the
        // UNDEPLOYED pose while the unit is moving. Pure function of "is this pawn's unit moving right now" — no state machine,
        // AI/concurrency-safe. Plugin.Update polls PresentationUnit.IsAnyPawnMoving and records the moving pawns' positions.
        // GRADUAL deploy: instead of snapping, ramp each unit's pose time toward its target (0 while moving, deployPoseTime
        // when stopped) at the clip's authored speed, so the legs visibly spread/fold. Progress is per-unit (stateful) so it
        // survives across polls and units entering/leaving view; the pose hook reads the ramped value matched by position.
        [MainThread("ProcessDeployState poll")] public readonly Dictionary<long, float> deployProgress = new Dictionary<long, float>();  // MAIN thread: unit GUID -> current normalized pose time (ramps toward target)
        [MainThread("ProcessDeployState poll")] public readonly Dictionary<long, UnityEngine.Vector3> deployLastPos = new Dictionary<long, UnityEngine.Vector3>();  // MAIN thread: unit GUID -> last render position; movement = the position actually changed (instant fold, settle-immune)
        [Locked("published by ProcessDeployState, read by the pose hook — Architecture.md 2")] public readonly List<DeploySample> deploySamples = new List<DeploySample>();             // MAIN thread only (locked): each pawn's render position + its unit's current (ramped) pose time; the pose hook holds that pose on the nearest pawn.
        public float deployLastPoll;          // Time.time of the last deploy poll, for a framerate-independent ramp step
        // ENGINE AUDIO: our injected units never FIRE the per-ship move sound (Play_UNIT_Vehicles_<Type>_Start/_Stop) — it
        // rides the service path tied to the vanilla unit's move state, which our re-loaded units don't trigger. When set,
        // the plugin detects each instance starting/stopping (render-position delta, like deployOnStop) and posts the
        // captured Start/Stop AudioEventHandle onto that pawn's AudioEmitter, restoring the missing engine sound.
        public int lastPawnFrame = -1;   // duplicate-pawn hide (hideSubPawns): Time.frameCount of the last pawn add for this entry
        [MainThread("the pose hook, OnPawnAdded")] public readonly List<UnityEngine.Vector3> pawnKeptPos = new List<UnityEngine.Vector3>();   // hideSubPawns: positions of the pawns KEPT this frame — one per distinct UNIT (a unit's stacked squadron duplicates share a position; different units are tiles apart). Keeping per-position, not a per-type count, lets two units of the same model coexist.
        public int profCat = -1;             // runtime: the unit's TYPE category (human/land/turret/air/ship) off its capability profile at addon load — drives the category default rates.
        public UnityEngine.Vector3 tiltLastPos; public float tiltCur; public float tiltLastTime;   // move-tilt runtime state
        public UnityEngine.AudioClip customClip, customStartClip, customStopClip, customIdleClip, customAttackClip, customDeathClip, customBattleClip;    // loaded once from the files
        public float deathSoundNextAt, battleCryNextAt;   // per-entry min-gap clocks (a wiped stack / double battle shouldn't chorus)
        [MainThread("OnPawnAttack / TryEarlyAttackSound — presentation hooks, main thread")] public readonly Dictionary<long, float> attackSoundNextAt = new Dictionary<long, float>();   // attacking-pawn id -> earliest Time.time it may play the attack sound again (min-gap)
        public bool customClipTried;                                                 // don't retry a failed load every poll
        [MainThread("ProcessEngineAudio poll")] public readonly Dictionary<int, float> idleNextAt = new Dictionary<int, float>();   // sub-pawn instance id -> Time.time of its next idle growl (jittered)
        [MainThread("ProcessEngineAudio poll")] public readonly List<KeyValuePair<UnityEngine.Vector3, float>> idleRecent = new List<KeyValuePair<UnityEngine.Vector3, float>>();  // recent growls (pos, Time.time) for group de-dup — pruned each poll
        public string assetDir = "";     // owning pack's asset root (set at registry load, never parsed from JSON): WAVs/PNGs resolve from <assetDir>/sounds|skins first, then the legacy shared haf_sounds/haf_skins
        [MainThread("ProcessEngineAudio poll")] public readonly Dictionary<int, UnityEngine.AudioSource> customSources = new Dictionary<int, UnityEngine.AudioSource>();  // sub-pawn instance id -> our looping AudioSource (played while moving)
        [MainThread("ProcessEngineAudio poll")] public readonly Dictionary<int, float> loopHoldUntil = new Dictionary<int, float>();   // instance id -> Time.time to hold the travel loop off until (so the spool-up one-shot isn't masked)
        [MainThread("ProcessEngineAudio poll")] public readonly Dictionary<int, UnityEngine.Vector3> engineLastPos = new Dictionary<int, UnityEngine.Vector3>();  // sub-pawn instance id -> last render pos
        [MainThread("ProcessEngineAudio poll")] public readonly Dictionary<int, bool> engineMoving = new Dictionary<int, bool>();                                  // sub-pawn instance id -> was moving last poll
        [MainThread("ProcessEngineAudio poll")] public readonly Dictionary<int, ulong> engineEmitterGuids = new Dictionary<int, ulong>();                          // sub-pawn instance id -> its Wwise game-object id, cached WHILE ALIVE so a unit that despawns mid-move (e.g. into a battle) can have its looping Wwise _Start Stopped even after the emitter GameObject is destroyed
        [MainThread("ProcessEngineAudio poll")] public readonly Dictionary<int, float> engineLoudSince = new Dictionary<int, float>();                            // sub-pawn instance id -> Time.time we last SAW it alive this poll (watchdog heartbeat); if a loop is still flagged active long after this goes stale, the unit vanished and we force-stop it
        [MainThread("ProcessEngineAudio poll")] public readonly Dictionary<int, uint> enginePlayingIds = new Dictionary<int, uint>();                             // sub-pawn instance id -> the Wwise PLAYING id returned when we posted its _Start loop; StopPlayingID cuts THAT voice regardless of whether the emitter game-object still exists (the reliable despawn stop; StopAll(guid) no-ops once the object is unregistered)
    }

    // One in-flight one-shot: the world position of a pawn that just fired + when it started. The pose hook matches a
    // pawn to the nearest active fire by ObjectSpace position (both are Unity render coords), so only the firer animates.
    // waitAlign (battle-turn spike): the fire is armed but its clip clock is HELD (startTime pinned to now each
    // frame) until the pawn's turn-ease yaw reaches the game's target — the recoil then fires exactly when the
    // barrel faces the enemy. armTime bounds the hold (4 s failsafe). Only set by the artillery arm when turn
    // ease is active; default(false) everywhere else = exact old behavior.
    internal struct FireInstance { public UnityEngine.Vector3 pos; public float startTime; public long pawnId; public bool waitAlign; public float armTime; public bool lateAlignLogged; }
    // A pawn's render position + the (ramped) normalized pose time its unit should currently hold, for the gradual deploy.
    internal struct DeploySample { public UnityEngine.Vector3 pos; public float poseTime; }

    internal static partial class UniversalInject
    {
        internal const BindingFlags BF = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
        [ProcessLived("the model registry; rebuilt by LoadRegistry")] static List<ModelEntry> entries;
        static bool loaded, registered, repointActiveLogged, stLogged, greyWaitLogged;
        static int loadAttempts;   // failed-load counter: latch `loaded` only after a success or a few tries, so a TRANSIENT read/parse error (AV scan, sharing violation at startup) retries instead of disabling injection for the whole session
        static volatile bool reloadRearmPending;   // set by the per-session seams (Sandbox.Load / PawnManager.Load, possibly off the main thread); consumed on the main-thread Update tick so RearmModelRegistration's Unity Destroys run safely
        static volatile bool districtResetSync;    // Sandbox.Load requested its own district reset (via districtResetPending) for the pending rearm — the deferred consume then skips a redundant district reset (a New Game leaves this false so the consume does it)
        static volatile bool districtResetPending; // Sandbox.Load (possibly off the main thread) asks for the district reset; CONSUMED on the main thread — by the next Update tick or by the first district presentation hook of the rebuild, whichever comes first (review 2026-08-21: the reset used to run inline on the sim thread, Clear()ing ~13 collections the main thread reads per frame)
        static UnityEngine.Texture2D _flatN, _white, _black, _grey;   // neutral overlay maps (kill the host's detail/camo)

        // A discovered mod PACK: one registry file's wrapper metadata + its models. HAF (Humankind Asset Framework)
        // multi-mod support merges many packs into `entries`, so ENC is just one mod among many — any modder ships their
        // own pack (config + assets) to join. The wrapper keys (modId/schemaVersion/dependsOn/loadAfter/overrides) sit
        // BESIDE the existing "models" array, so a legacy bare { "models": [...] } file still parses — with default metadata.
        internal class Pack
        {
            public string modId = "", file = "";
            public string assetDir = "";              // per-pack ASSET ROOT (2026-07-19): file-based assets (WAVs in sounds/, PNGs in skins/) resolve here FIRST, then fall back to the legacy shared haf_sounds/haf_skins — so a third-party pack ships self-contained instead of feeling like an ENC extension. "" (the base pack) = legacy folders only.
            public int schemaVersion;
            public string moduleName = "";           // HK LOAD ORDER (2026-08-16): the Humankind runtime module this pack extends. Packs load in the SAME order the game loads their modules. Defaults to the pack's own folder (subdir pack) / filename (flat) — == the module Name by convention, INDEPENDENT of modId (ENC's modId is "enc" but its folder/module is "ENCReload"); an explicit "module" key overrides.
            public string moduleGuid = "";           // optional explicit HK module GUID; wins over moduleName when it matches (stable across a module rename/retitle).
            public List<string> dependsOn = new List<string>();
            public List<string> loadAfter = new List<string>();
            public List<PackOverride> overrides = new List<PackOverride>();   // ENFORCED since 2026-07-19: an explicit, declared replacement of another pack's entry
            public List<ModelEntry> models = new List<ModelEntry>();
            public string text = "";                 // the raw pack JSON (2026-08-21): the tuning tables parse from the RESOLVED pack, not the file list
        }
        // A declared cross-pack replacement: "this pack intentionally replaces <modId>'s entry on <pawnDescription>".
        // Declared = consensual under the HAF conflict philosophy (an UNdeclared clash is still first-loaded-wins, loud).
        internal class PackOverride { public string modId = "", pawn = ""; }

        static void LoadRegistry()
        {
            if (loaded) return;
            // Build into a LOCAL list and publish `entries` once, fully populated (reference assignment is atomic).
            // The old code published the empty list first and Add()ed into it — the sim-thread combat hook
            // (FindEntryForUnitDefinition) could then foreach over it mid-Add and throw (review 2026-07-19).
            entries = new List<ModelEntry>();   // readers see empty while we build
            // BREADCRUMB for the catch below (2026-08-23). A throw anywhere past discovery aborts before
            // WriteLoadReport runs, so haf_load_report.txt is never written and the only artefact is a stack trace
            // that names no pack. Carrying the discovered file list out to the handler means the modder always gets
            // the candidate set to bisect, even when the failure is one we haven't anticipated.
            string discovered = "(discovery did not complete)";
            try
            {
                // DISCOVERY: every *.json / <mod>/pack.json a modder drops in haf_packs/ (+ a legacy haf_models.json base
                // file if present). Each file is a PACK — the content-extension of a Humankind runtime MODULE; a joining
                // modder ships their own pack instead of editing ours. Packs are then ORDERED to match the game's own
                // module load order (see the HK-ORDER step below), so first-loaded-wins conflicts resolve exactly as the
                // player's mod order dictates — the framework borrows HK's ordering instead of inventing one.
                var basePath = Path.Combine(Paths.ConfigPath, "haf_models.json");
                var files = new List<string>();
                if (File.Exists(basePath)) files.Add(basePath);
                var packDir = Path.Combine(Paths.ConfigPath, "haf_packs");
                if (Directory.Exists(packDir))
                {
                    var found = new List<string>(Directory.GetFiles(packDir, "*.json"));
                    // Subdirectory packs (2026-07-19): haf_packs/<mymod>/pack.json — the pack's own folder is its
                    // asset root (sounds/, skins/ inside it), so a pack ships as ONE self-contained directory.
                    foreach (var dir in Directory.GetDirectories(packDir))
                    {
                        var pj = Path.Combine(dir, "pack.json");
                        if (File.Exists(pj)) found.Add(pj);
                    }
                    files.AddRange(found.OrderBy(f => f, StringComparer.OrdinalIgnoreCase));
                }
                if (files.Count == 0) { Plugin.Diag("[Uni] no registry at " + basePath + " and no haf_packs/*.json"); loaded = true; return; }
                discovered = string.Join(", ", files.Select(f => Path.GetFileName(Path.GetDirectoryName(f)) + "/" + Path.GetFileName(f)));

                var packs = new List<Pack>();
                foreach (var file in files)
                {
                    // One unreadable pack must not sink the others — skip it loudly and keep going.
                    try { var pk = ParsePack(file, file == basePath); pk.text = File.ReadAllText(file); packs.Add(pk); }   // text kept: the tuning tables parse from the resolved pack
                    catch (Exception ex) { Plugin.Log.LogWarning($"[Uni] pack '{Path.GetFileName(file)}' failed to parse ({ex.Message}); skipped"); }
                }
                if (packs.Count == 0) throw new Exception("no packs could be read");   // transient (lock/AV) — retry, don't latch

                // PACK RESOLUTION (enforced 2026-07-19): duplicate modIds rejected, dependsOn validated, load order
                // topologically sorted over dependsOn + loadAfter (stable — no declared constraints = the old
                // base-first + filename order, byte-identical), cycles fall back loudly. See ResolvePacks.
                var resolution = new List<string>();

                // HK-ORDER (2026-08-16): a HAF pack is the content-extension of a Humankind runtime module, so packs load
                // in the SAME order the game loaded their modules (the player's mod order). Match each pack to its module
                // by explicit moduleGuid, else explicit/auto moduleName (== the pack's folder/file name by convention);
                // matched packs sort by the module's load-order INDEX, unmatched packs keep alphabetical order after them.
                // OrderBy is a STABLE sort, so the alphabetical seed order is preserved within an equal key. If the game's
                // module list can't be read (called too early, game update), packs stay alphabetical — the prior behavior.
                var rawMods = GetRuntimeModulesRaw();
                if (rawMods != null && rawMods.Length > 0)
                {
                    var nameIdx = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
                    var guidIdx = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
                    for (int i = 0; i < rawMods.Length; i++)
                    {
                        var parts = (rawMods[i] ?? "").Split('\\');   // "Name\GUID\Version\CRC32\UID\GameVersion"
                        if (parts.Length > 0 && parts[0].Length > 0 && !nameIdx.ContainsKey(parts[0])) nameIdx[parts[0]] = i;
                        if (parts.Length > 1 && parts[1].Length > 0 && !guidIdx.ContainsKey(parts[1])) guidIdx[parts[1]] = i;
                    }
                    Func<Pack, int> orderOf = p =>
                    {
                        if (!string.IsNullOrEmpty(p.moduleGuid) && guidIdx.TryGetValue(p.moduleGuid, out var gi)) return gi;
                        if (!string.IsNullOrEmpty(p.moduleName) && nameIdx.TryGetValue(p.moduleName, out var ni)) return ni;
                        return int.MaxValue;   // unmatched -> alphabetical tail after all module-matched packs
                    };
                    packs = packs.OrderBy(orderOf).ToList();
                    resolution.Add("HK module order: " + string.Join(" → ", packs.Select(p =>
                        { int o = orderOf(p); return p.modId + (o == int.MaxValue ? " (no matching module — alphabetical)" : " #" + o + "→" + p.moduleName); })));
                }
                else resolution.Add("Humankind module order unavailable — packs kept alphabetical");

                packs = ResolvePacks(packs, resolution);
                if (packs.Count == 0) throw new Exception("no packs survived resolution (see haf_load_report.txt)");

                // SCHEMA CONTRACT (2026-08-23): every surviving pack's declared version is checked against the one
                // this build implements. Advisory only — see CheckSchema. Runs AFTER resolution so a pack that was
                // already skipped doesn't also get told its schema is wrong.
                foreach (var pk in packs)
                {
                    var sn = CheckSchema(pk.modId, pk.schemaVersion);
                    if (sn == null) continue;
                    resolution.Add(sn.Text);
                    if (sn.Warn) Plugin.Log.LogWarning("[Uni] " + sn.Text);
                    else Plugin.Diag("[Uni] " + sn.Text);
                }

                // MERGE — the pure MergeModels below (extracted 2026-08-21 so the `disabled` rule is testable).
                var merged = MergeModels(packs);
                var built = merged.Built; var conflicts = merged.Conflicts; var applied = merged.Applied;
                resolution.AddRange(merged.Notes);
                // SWITCHED OFF, AND SAID SO (2026-12-24, review of PR #403): a disabled entry never reaches `entries`, so
                // the F8 Units table and the smoke test cannot show it. With "Disable in game" in Model Factory the
                // switch is a way to keep models out of the mesh buffer, and the user must be able to see which are off.
                if (merged.Disabled.Count > 0)
                {
                    string off = $"DISABLED in the registry, not loaded ({merged.Disabled.Count}): {string.Join(", ", merged.Disabled)}";
                    resolution.Add(off);
                    Plugin.Log.LogInfo("[Uni] " + off + " - the original unit shows (or the model of another pack that owns the pawn). Untick 'Disable in game' in Model Factory to bring one back.");
                }

                Plugin.Log.LogInfo($"[Uni] loaded {packs.Count} pack(s), {built.Count} model(s), {conflicts.Count} conflict(s), {applied.Count} override(s) [" + string.Join(", ", packs.Select(p => p.modId + "×" + p.models.Count)) + "]");
                // PACK TUNING TABLES (unitScales / eraGrid / formationThresholds) — parsed from the RESOLVED packs in load
                // order by the pure PackTuning.Parse (2026-08-21). They used to be regex-scraped from the raw discovery
                // list: a pack resolution had REJECTED still resized units, "later wins" meant alphabetical rather than
                // mod order, and two packs' unitScales on one unit composed silently. Cross-pack interactions are now
                // NOTES in haf_load_report.txt (and a warning each); the tables themselves are unchanged in shape.
                var tuning = PackTuning.Parse(packs.Select(p => new KeyValuePair<string, string>(p.modId, p.text)).ToList());
                foreach (var w in tuning.Warnings) Plugin.Log.LogWarning("[Resize] " + w);
                foreach (var n in tuning.Notes)
                    if (tuning.Chosen.Contains(n)) Plugin.Log.LogInfo("[Resize] " + n);
                    else Plugin.Log.LogWarning("[Resize] cross-pack: " + n);
                resolution.AddRange(tuning.Notes.Select(n => "TUNING: " + n));
                unitScaleRules.Clear(); unitScaleRules.AddRange(tuning.ScaleRules);
                eraGridRows.Clear(); foreach (var kv in tuning.EraGridRows) eraGridRows[kv.Key] = kv.Value;
                eraGridDisabled = tuning.EraGridDisabled;
                formationBySize.Clear(); formationBySize.AddRange(tuning.FormationBySize);
                if (unitScaleRules.Count > 0)
                    Plugin.Diag($"[Resize] {unitScaleRules.Count} unit-scale rule(s): " + string.Join(", ", unitScaleRules.Select(r => $"'{r.match}'x{r.scale:0.###}" + (r.era > 0 ? $" (era {r.era})" : ""))));
                if (eraGridRows.Count > 0)
                    Plugin.Diag("[Resize] era grid: " + string.Join(" | ", eraGridRows.OrderBy(k => k.Key)
                        .Select(k => $"unit era {k.Key} -> [" + string.Join(",", k.Value.Select(v => v.ToString("0.##", System.Globalization.CultureInfo.InvariantCulture)).ToArray()) + "]")));
                if (formationBySize.Count > 0)
                    Plugin.Diag("[Resize] formation-by-size: " + string.Join(", ",
                        formationBySize.Select(t => $"<= x{t.Key.ToString("0.###", System.Globalization.CultureInfo.InvariantCulture)} -> {t.Value}")));
                WriteLoadReport(packs, built.Count, conflicts, applied, resolution);   // AFTER the tuning notes joined `resolution`
                foreach (var e in built) e.coreDesc = CoreDesc(e.pawnDescription);   // cache the _NN-stripped match key ONCE (read every frame by the movement polls); done before publish so readers never see it unset
                entries = built;   // publish fully built — never mutated after this point
                // Invalidate the pawn-hook early-out caches: if pawns spawned during a transient-failure retry window
                // they latched anyAnimated/anyFreeze against the EMPTY list — without this, a recovered retry would
                // repoint meshes but leave every animated/freeze behavior dead for the session (review round 2).
                anyAnimated = null; anyMuzzle = null; anyFreeze = null; anyRescuable = null;
                loaded = true;
            }
            catch (Exception e)
            {
                // Do NOT latch `loaded` on a failure — a transient hiccup (AV scan, sharing violation while the game is
                // still flushing a file) would otherwise disable ALL injection for the session. Retry on the next few
                // pawn loads; give up (latch) only after 3 tries so a genuinely broken file doesn't re-parse forever.
                entries = new List<ModelEntry>();
                if (++loadAttempts >= 3) { loaded = true; Plugin.Log.LogError($"[Uni] registry load failed 3x, giving up for this session — NO custom content will inject. Packs discovered: {discovered}. " + e); }
                else Plugin.Log.LogWarning($"[Uni] registry load failed (attempt {loadAttempts}/3), will retry on next pawn. Packs discovered: {discovered}. " + e.Message);
            }
        }

        // Read Humankind's ordered ACTIVE runtime-module list — one encoded string per module IN LOAD ORDER
        // ("Name\GUID\Version\CRC32\UID\GameVersion"). Path: Amplitude.Framework.Services.GetService(IRuntimeService)
        // -> Amplitude.Mercury.Runtime.IRuntimeService.GetRuntimeModules(). Fully reflected + guarded: returns null if
        // the API can't be reached (game update, or called before the runtime is up) so the caller falls back to
        // alphabetical pack order. The game sorts modules Standalone→Conversion→Extension, stable within the player's
        // selection, so index 0 is vanilla and higher indices are later-loaded mods.
        static string[] GetRuntimeModulesRaw()
        {
            try
            {
                // Types resolved via GameBinding accessors — the ONE place their names live, and the startup binding
                // report validates them (haf_bindings_report.txt). This is the reflection-drift-net migration pattern:
                // no raw Type.GetType at the call site, so a game rename surfaces in the report instead of silently here.
                var servicesT = GameBinding.FrameworkServices;
                var iRuntime  = GameBinding.RuntimeService;
                if (servicesT == null || iRuntime == null) return null;
                var svc = servicesT.GetMethod("GetService", new[] { typeof(Type) })?.Invoke(null, new object[] { iRuntime });
                if (svc == null) return null;
                return iRuntime.GetMethod("GetRuntimeModules")?.Invoke(svc, null) as string[];
            }
            catch (Exception ex) { Plugin.Diag("[Uni] runtime-module order unavailable (" + ex.Message + ") — packs stay alphabetical."); return null; }
        }

        // One wrapper-metadata string, or null when the key gives us nothing usable — in which case the caller keeps
        // the value it computed from the file name.
        //
        // BLANK IS NOT BROKEN, AND THE DIFFERENCE IS PER-KEY (in-game drill, 2026-08-23). The first cut warned on
        // anything unusable, which put TWO warnings in every clean load: the editor writes `"module": ""` and
        // `"moduleGuid": ""` on every pack it bakes — empty is its idiom for "no explicit override, use the auto
        // match" — so the reference pack itself tripped the guard. A warning that fires on the reference pack has
        // stopped meaning anything by the second load, which is the same disease as the silence it replaced.
        //   * absent            — silent. The computed default is the answer.
        //   * blank, and blank is this key's normal "not set" (module/moduleGuid) — Diag only; a quiet load stays quiet.
        //   * blank, where nothing writes it blank on purpose (modId) — WARN: the pack's IDENTITY just changed to a
        //     file name, and other packs' dependsOn/overrides are written against that identity.
        //   * wrong TYPE (number, bool, object, array) — WARN always. Nothing emits `"modId": 3` by accident twice.
        static string WrapperStr(JToken t, string file, string key, bool blankIsNormal)
        {
            if (t == null) return null;                                   // absent — the computed default stands, silently
            if (t.Type == JTokenType.String || t.Type == JTokenType.Null)
            {
                var s = ((string)t ?? "").Trim();
                if (s.Length > 0) return s;
                if (blankIsNormal) Plugin.Diag($"[Uni] pack '{Path.GetFileName(file)}': \"{key}\" is empty — using the file-name default (normal).");
                else Plugin.Log.LogWarning($"[Uni] pack '{Path.GetFileName(file)}': \"{key}\" is empty or null — falling back to the file-name default '{Path.GetFileNameWithoutExtension(file)}'. Other packs depend on and override you by that id, so set it explicitly.");
                return null;
            }
            Plugin.Log.LogWarning($"[Uni] pack '{Path.GetFileName(file)}': \"{key}\" is {t.Type}, not a string — ignored; the file-name default is used instead.");
            return null;
        }

        // Parse one pack file into its wrapper metadata + models. The wrapper is OPTIONAL: a legacy bare { "models": [...] }
        // yields default metadata (modId = "enc" for the base file, else the filename). Throws only if the file can't be read.
        internal static Pack ParsePack(string file, bool isBase)
        {
            var text = File.ReadAllText(file);
            bool isDirPack = !isBase && string.Equals(Path.GetFileName(file), "pack.json", StringComparison.OrdinalIgnoreCase);
            var pk = new Pack
            {
                file = file,
                // default modId: the DIRECTORY name for a subdirectory pack (every one is named pack.json — the
                // filename would collide as "pack"), else the filename; an explicit "modId" key overrides below.
                modId = isBase ? "enc" : isDirPack ? Path.GetFileName(Path.GetDirectoryName(file)) : Path.GetFileNameWithoutExtension(file),
                // asset root: the pack's own directory for a subdirectory pack; for a flat haf_packs/<name>.json, a
                // sibling folder of the same name (may not exist — resolution then falls through to the legacy
                // shared folders); the base pack keeps the legacy haf_sounds/haf_skins.
                assetDir = isBase ? "" : isDirPack ? Path.GetDirectoryName(file)
                                                   : Path.Combine(Path.GetDirectoryName(file), Path.GetFileNameWithoutExtension(file)),
                // module match key (auto): the pack's own folder (subdir pack) or filename (flat) — the HK module Name
                // by convention. Computed INDEPENDENTLY of modId so ENC (modId "enc", folder "ENCReload") still maps.
                moduleName = isBase ? "" : isDirPack ? Path.GetFileName(Path.GetDirectoryName(file))
                                                     : Path.GetFileNameWithoutExtension(file),
            };
            try
            {
                var root = JObject.Parse(text);
                // A wrapper key that is PRESENT but not a usable string keeps the computed default (review 2026-08-23).
                // `(string)root["modId"]` returns C# null for `"modId": null` WITHOUT throwing, so it slipped past the
                // catch below and reached ResolvePacks' dictionary as a NULL KEY — an ArgumentNullException whose only
                // handler resets `entries` and disables injection for the whole session. One malformed third-party pack
                // therefore took every OTHER pack down with it (the reference pack included), named no file, and wrote
                // no load report. The regex recovery path below had guarded exactly this shape since it was written
                // (`.Groups[1].Value.Length > 0`); the primary path never did.
                // blankIsNormal: the editor bakes `"module": ""` / `"moduleGuid": ""` into every pack as its "no
                // explicit override" idiom, so blank there is routine. A blank `modId` is not — it silently renames
                // the pack to its file name, and that name is what other packs' dependsOn/overrides are written to.
                var wModId  = WrapperStr(root["modId"],      file, "modId",      blankIsNormal: false); if (wModId  != null) pk.modId      = wModId;
                var wModule = WrapperStr(root["module"],     file, "module",     blankIsNormal: true);  if (wModule != null) pk.moduleName = wModule;   // explicit override of the folder-name auto-match
                var wGuid   = WrapperStr(root["moduleGuid"], file, "moduleGuid", blankIsNormal: true);  if (wGuid   != null) pk.moduleGuid = wGuid;
                // schemaVersion: only a real integer counts. A null/string/garbage value used to THROW on the cast,
                // which dropped the whole header into the regex recovery below and logged "header didn't JSON-parse"
                // against a file whose JSON was in fact well-formed — a misleading diagnosis for a one-key mistake.
                var svTok = root["schemaVersion"];
                if (svTok != null && svTok.Type == JTokenType.Integer) pk.schemaVersion = (int)svTok;
                else if (svTok != null)
                    Plugin.Log.LogWarning($"[Uni] pack '{Path.GetFileName(file)}': \"schemaVersion\" is {svTok.Type}, not an integer — ignored.");
                pk.dependsOn = StrList(root["dependsOn"]);
                pk.loadAfter = StrList(root["loadAfter"]);
                if (root["overrides"] is JArray ovs)
                    foreach (var ov in ovs)
                    {
                        string om = ((string)ov["modId"] ?? "").Trim(), op = ((string)ov["pawnDescription"] ?? "").Trim();
                        if (om.Length > 0 && op.Length > 0) pk.overrides.Add(new PackOverride { modId = om, pawn = op });
                    }
            }
            catch (Exception ex)
            {
                // The wrapper JSON didn't parse — almost always the SAME hand-edit typo that also drops the MODELS parse
                // (below) to its regex fallback. Without recovering the header here, a declared cross-pack `overrides`
                // silently vanished and the merge downgraded it to a first-loaded-wins conflict. Recover by regex + WARN
                // loudly so the modder knows to fix the JSON (models still load, so nothing else signals the header loss).
                Plugin.Log.LogWarning($"[Uni] pack '{Path.GetFileName(file)}' header didn't JSON-parse ({ex.Message}) — recovering modId/dependsOn/loadAfter/overrides by regex. Fix the JSON syntax to be safe.");
                pk.overrides.Clear();   // in case the try partially populated before throwing
                var mid = Regex.Match(text, "\"modId\"\\s*:\\s*\"([^\"]*)\"");
                if (mid.Success && mid.Groups[1].Value.Trim().Length > 0) pk.modId = mid.Groups[1].Value.Trim();
                var sv = Regex.Match(text, "\"schemaVersion\"\\s*:\\s*(\\d+)");
                if (sv.Success && int.TryParse(sv.Groups[1].Value, out var svi)) pk.schemaVersion = svi;
                var mm = Regex.Match(text, "\"module\"\\s*:\\s*\"([^\"]*)\"");
                if (mm.Success && mm.Groups[1].Value.Trim().Length > 0) pk.moduleName = mm.Groups[1].Value.Trim();
                var mg = Regex.Match(text, "\"moduleGuid\"\\s*:\\s*\"([^\"]*)\"");
                if (mg.Success && mg.Groups[1].Value.Trim().Length > 0) pk.moduleGuid = mg.Groups[1].Value.Trim();
                pk.dependsOn = RegexStrArray(text, "dependsOn");
                pk.loadAfter = RegexStrArray(text, "loadAfter");
                var ovBlock = Regex.Match(text, "\"overrides\"\\s*:\\s*\\[(.*?)\\]", RegexOptions.Singleline);
                if (ovBlock.Success)
                    foreach (Match ovm in Regex.Matches(ovBlock.Groups[1].Value, "\\{[^}]*\\}"))
                    {
                        var om = Regex.Match(ovm.Value, "\"modId\"\\s*:\\s*\"([^\"]*)\"");
                        var op = Regex.Match(ovm.Value, "\"pawnDescription\"\\s*:\\s*\"([^\"]*)\"");
                        if (om.Success && op.Success && om.Groups[1].Value.Trim().Length > 0 && op.Groups[1].Value.Trim().Length > 0)
                            pk.overrides.Add(new PackOverride { modId = om.Groups[1].Value.Trim(), pawn = op.Groups[1].Value.Trim() });
                    }
            }
            // POST-CONDITION: a Pack never leaves here without a usable modId. Even with the guards above the COMPUTED
            // defaults can come out blank (a file literally named ".json", a pack.json sitting at a drive root), and
            // every downstream consumer keys on this string — the duplicate-id dictionary, dependsOn matching, the
            // override ledger, the conflict lines. A named placeholder keeps all of them working AND keeps the pack
            // loadable, instead of trading one silent failure for another.
            if (string.IsNullOrWhiteSpace(pk.modId))
            {
                pk.modId = "unnamed-pack:" + (Path.GetFileName(file) ?? "?");
                Plugin.Log.LogWarning($"[Uni] pack '{Path.GetFileName(file)}' has no usable modId — using '{pk.modId}' for this session. Give it a unique \"modId\" so other packs can depend on it or declare an override against it.");
            }
            pk.models = ParseModels(text);
            return pk;
        }

        // TRIM SYMMETRY (2026-08-23). WrapperStr trims the id a pack declares for ITSELF, so every place another pack
        // NAMES that id has to trim too or the two sides stop matching: a `"modId": "enc "` typo would otherwise be
        // repaired on one side only, and the dependant that faithfully copied the same trailing space would go from
        // silently-working to loudly-skipped. Ids are trimmed everywhere they are written or compared, or nowhere.
        static List<string> StrList(JToken t) =>
            (t as JArray)?.Select(x => ((string)x ?? "").Trim()).Where(s => s.Length > 0).ToList() ?? new List<string>();

        // REGEX recovery of a wrapper string-array ("dependsOn"/"loadAfter") when JObject.Parse failed — same resilience
        // the models parse already has. These keys are wrapper-only (never in a model entry), so matching the whole file is safe.
        internal static List<string> RegexStrArray(string text, string field)
        {
            var list = new List<string>();
            var m = Regex.Match(text, "\"" + field + "\"\\s*:\\s*\\[(.*?)\\]", RegexOptions.Singleline);
            if (m.Success)
                foreach (Match s in Regex.Matches(m.Groups[1].Value, "\"([^\"]*)\""))
                { var v = s.Groups[1].Value.Trim(); if (v.Length > 0) list.Add(v); }   // trimmed like StrList — the recovery twin must agree with the primary
            return list;
        }

        // Write a human-readable load report next to the registry — packs discovered, model counts, reserved metadata, and
        // any conflicts. This is what makes a multi-pack setup DEBUGGABLE (the early slice of HAF runtime diagnostics) and is
        // the first thing a joining modder checks to confirm their pack was seen.
        // PACK RESOLUTION (2026-07-19, was reserved-and-logged): enforce what the wrapper declares, in this order —
        // duplicate modIds rejected (first file keeps the id), dependsOn validated (a missing dependency SKIPS the
        // pack; iterated to a fixpoint since a skip can strand a dependent), then a STABLE topological sort over
        // dependsOn + loadAfter edges. Stability matters: ready packs are picked in SEED order (base first, then
        // filename order), so with no declared constraints the result is byte-identical to the pre-resolution order —
        // today's single-pack setup is provably unaffected. loadAfter naming an absent modId is soft (ignored);
        // a dependency cycle appends its members in seed order with a loud warning. `notes` feeds the load report.
        // THE SCHEMA ADVISORY (2026-08-23). PURE: what a pack's declared `schemaVersion` earns against the version
        // this build implements. Returns null when there is nothing worth saying — the ordinary in-range pack, which
        // is very nearly every pack — so the load report keeps talking about conflicts instead of restating a number
        // it already prints on the pack's own line.
        //
        // FAIL-SOFT, ALWAYS: nothing here refuses a pack. That is the house rule the boot pre-flight already states
        // ("fail-soft stands, nothing is ever blocked"), and the ADDITIVE contract is what makes it the correct rule
        // rather than merely the lenient one. A pack from the future is a pack whose extra keys this build strips
        // (registryConfigKeys) and whose known keys it reads exactly as the author intended. Refusing it would break
        // something that demonstrably works, to protect an author who would far rather a dial degrade than lose the
        // whole unit. What was missing was never enforcement — it was ever SAYING SO.
        internal sealed class SchemaNote
        {
            public bool Warn;     // true = a real LogWarning; false = a quiet line in the report's RESOLUTION section
            public string Text;
        }

        internal static SchemaNote CheckSchema(string modId, int declared)
        {
            const int ours = Haf.Schema.HafSchema.Version, oldest = Haf.Schema.HafSchema.MinReadable;
            if (declared == Haf.Schema.HafSchema.Unversioned)
                return new SchemaNote { Warn = false, Text = $"schema: '{modId}' declares no schemaVersion (legacy bare pack or hand-written) — read as schema {ours}; additive evolution means it still loads correctly." };
            if (declared > ours)
                return new SchemaNote { Warn = true, Text = $"schema: '{modId}' targets schema {declared} but this HAF implements {ours}. The pack LOADS and every key this build knows still works — but any key introduced after schema {ours} is stripped and IGNORED, so dials the author set may silently do nothing. Update HAF to get them." };
            if (declared < oldest)
                return new SchemaNote { Warn = true, Text = $"schema: '{modId}' targets schema {declared}, older than the oldest this HAF can read ({oldest}). It still loads, but a field whose MEANING changed since then may be misread — re-bake the pack." };
            return null;   // oldest..ours — the contract holds, and the pack's own report line already prints the number
        }

        internal static List<Pack> ResolvePacks(List<Pack> packs, List<string> notes)
        {
            // -- duplicate modIds --
            var byId = new Dictionary<string, Pack>(StringComparer.OrdinalIgnoreCase);
            var kept = new List<Pack>();
            foreach (var pk in packs)
            {
                // DEFENCE IN DEPTH (2026-08-23). ParsePack now guarantees a usable modId, but this method is the pure,
                // separately-tested entry point and must not depend on that: `Dictionary.TryGetValue(null)` throws
                // ArgumentNullException, and the only handler above resets `entries` and disables injection for the
                // whole session. A pack that reaches here without an id gets the same treatment as any other broken
                // pack — SKIPPED, loudly, by name — so the blast radius is one pack instead of all of them.
                if (string.IsNullOrWhiteSpace(pk.modId))
                {
                    notes.Add($"SKIPPED '{Path.GetFileName(pk.file)}': no usable modId");
                    Plugin.Log.LogWarning($"[Uni] pack '{Path.GetFileName(pk.file)}' skipped: its \"modId\" is missing or not a string. Every other pack still loads.");
                    continue;
                }
                if (byId.TryGetValue(pk.modId, out var first))
                {
                    notes.Add($"SKIPPED '{Path.GetFileName(pk.file)}': duplicate modId '{pk.modId}' (kept '{Path.GetFileName(first.file)}')");
                    Plugin.Log.LogWarning($"[Uni] pack '{Path.GetFileName(pk.file)}' skipped: duplicate modId '{pk.modId}' — already claimed by '{Path.GetFileName(first.file)}'.");
                    continue;
                }
                byId[pk.modId] = pk; kept.Add(pk);
            }
            // -- dependsOn (hard requirement, fixpoint) --
            bool removedAny = true;
            while (removedAny)
            {
                removedAny = false;
                for (int i = kept.Count - 1; i >= 0; i--)
                    foreach (var dep in kept[i].dependsOn)
                        if (!kept.Any(x => string.Equals(x.modId, dep, StringComparison.OrdinalIgnoreCase)))
                        {
                            notes.Add($"SKIPPED '{kept[i].modId}': dependsOn '{dep}' is not loaded");
                            Plugin.Log.LogWarning($"[Uni] pack '{kept[i].modId}' skipped: dependsOn '{dep}' is not loaded.");
                            kept.RemoveAt(i); removedAny = true; break;
                        }
            }
            // -- stable topological order (Kahn, seed-order picks) --
            var ordered = new List<Pack>();
            var pending = new List<Pack>(kept);
            while (pending.Count > 0)
            {
                Pack pick = null;
                foreach (var pk in pending)
                {
                    bool ready = true;
                    foreach (var pre in pk.dependsOn.Concat(pk.loadAfter))
                        if (pending.Any(x => !ReferenceEquals(x, pk) && string.Equals(x.modId, pre, StringComparison.OrdinalIgnoreCase)))
                        { ready = false; break; }
                    if (ready) { pick = pk; break; }
                }
                if (pick == null)   // every pending pack waits on another pending pack = a cycle
                {
                    notes.Add("CYCLE in dependsOn/loadAfter among: " + string.Join(", ", pending.Select(p => p.modId)) + " — file order used for these");
                    Plugin.Log.LogWarning("[Uni] pack ordering CYCLE among: " + string.Join(", ", pending.Select(p => p.modId)) + " — falling back to file order.");
                    ordered.AddRange(pending);
                    break;
                }
                ordered.Add(pick); pending.Remove(pick);
            }
            for (int i = 0; i < ordered.Count; i++)
                if (!ReferenceEquals(ordered[i], kept[i])) { notes.Add("load order (after sort): " + string.Join(" → ", ordered.Select(p => p.modId))); break; }
            return ordered;
        }

        // Pack -> the validator's input DTO. Kept as an explicit mapping rather than making `Pack` implement a shared
        // shape: `Pack` is the plugin's runtime object (it carries `file`, `text`, `assetDir`, the parsed models), and
        // the validator must stay a pure rule core with no dependency on it.
        static Haf.Schema.PackValidator.PackWrapper WrapperOf(Pack p) => new Haf.Schema.PackValidator.PackWrapper
        {
            ModId = p.modId,
            SchemaVersion = p.schemaVersion,
            DependsOn = p.dependsOn,
            LoadAfter = p.loadAfter,
            Overrides = p.overrides.Select(o => new Haf.Schema.PackValidator.PackOverrideRef { ModId = o.modId, Pawn = o.pawn }).ToList(),
        };

        static void WriteLoadReport(List<Pack> packs, int total, List<string> conflicts, List<string> applied, List<string> resolution)
        {
            try
            {
                var sb = new System.Text.StringBuilder();
                sb.AppendLine("HAF load report  (regenerated every load)");
                sb.AppendLine(Plugin.VersionLine);   // which build wrote this file — a stale DLL's report is indistinguishable without it
                // The implemented version sits in the HEADER so it reads directly against each pack's own
                // `schemaVersion=` line below — the comparison a modder is actually making when they open this file.
                sb.AppendLine($"packs={packs.Count}  models={total}  conflicts={conflicts.Count}  overrides applied={applied.Count}  schema implemented={Haf.Schema.HafSchema.Version} (reads {Haf.Schema.HafSchema.MinReadable}+)");
                sb.AppendLine();
                int wrapperIssues = 0;
                foreach (var p in packs)
                {
                    sb.AppendLine($"[{p.modId}]  schemaVersion={p.schemaVersion}  models={p.models.Count}  file={Path.GetFileName(p.file)}");
                    if (p.dependsOn.Count > 0) sb.AppendLine("    dependsOn: " + string.Join(", ", p.dependsOn));
                    if (p.loadAfter.Count > 0) sb.AppendLine("    loadAfter: " + string.Join(", ", p.loadAfter));
                    if (p.overrides.Count > 0) sb.AppendLine("    overrides declared: " + string.Join(", ", p.overrides.Select(o => o.modId + ":" + o.pawn)));
                    // WRAPPER VALIDATION (2026-08-23). The shared rule core had ~30 rules for entry CONTENT and none for
                    // the wrapper, so a broken modId/dependsOn/overrides failed soft at runtime and was never named
                    // anywhere the author would look. Reported HERE rather than in the pre-flight pass because the
                    // pre-flight iterates `entries`, and a wrapper mistake bad enough to get the pack SKIPPED
                    // contributes no entries at all — it would be invisible exactly when it matters most.
                    foreach (var vi in Haf.Schema.PackValidator.ValidatePack(WrapperOf(p)))
                    {
                        sb.AppendLine("    " + vi);
                        wrapperIssues++;
                    }
                }
                if (wrapperIssues > 0)
                    Plugin.Log.LogWarning($"[Uni] {wrapperIssues} pack wrapper issue(s) across {packs.Count} pack(s) — see haf_load_report.txt (modId / schemaVersion / dependsOn / loadAfter / overrides).");
                if (resolution.Count > 0) { sb.AppendLine(); sb.AppendLine("RESOLUTION:"); foreach (var r in resolution) sb.AppendLine("  " + r); }
                if (applied.Count > 0) { sb.AppendLine(); sb.AppendLine("OVERRIDES APPLIED (declared replacements):"); foreach (var a in applied) sb.AppendLine("  " + a); }
                if (conflicts.Count > 0) { sb.AppendLine(); sb.AppendLine("CONFLICTS (undeclared — first-loaded kept; declare in `overrides` to replace):"); foreach (var c in conflicts) sb.AppendLine("  " + c); }
                File.WriteAllText(Path.Combine(Paths.ConfigPath, "haf_load_report.txt"), sb.ToString());
            }
            catch { }
        }

        // Parse the "models" array from one registry file's text. PRIMARY: Newtonsoft (object-per-model, robust to a
        // missing/reordered field). FALLBACK: field-by-field regex (index-aligned). Semantics identical to the original
        // single-file loader; lifted into a helper so every pack shares it. The local `entries` intentionally shadows the
        // field to keep the large per-field Add blocks below verbatim.
        // CONFIG-KEY WHITELIST for the generic parse (2026-08-17, verified-review finding): ToObject<ModelEntry>
        // binds ANY name-matching public field — including runtime-state (`repointed`/`descId`/`animId`/`assetDir`/
        // the per-session dictionaries), which a hostile or typo'd pack key could poison before the session re-arm
        // ever runs; worse, a key colliding with a READONLY collection (`phaseTracks`) makes ToObject THROW,
        // silently demoting the whole pack to the fragile index-aligned regex fallback. So every model object is
        // stripped to declared config BEFORE the generic map. Fail-safe by default: a NEW shared field is
        // whitelisted by reflection automatically, and a NEW runtime-state field is protected without anyone
        // remembering an attribute. Plugin-only CONFIG keys (rare — rotorSpin*) must be added here; a new one
        // that's forgotten fails LOUD (the feature's key is stripped, Diag names it). Bake-time-only editor keys
        // (targetTris, convertRig, …) are stripped too — the plugin never read them; Diag-logged, not warned,
        // because every real pack carries ~50 of them by design.
        // These keys are read directly from the parsed object. Keep them out of the generic field binder.
        [ProcessLived("constant")] static readonly HashSet<string> registryHandReadKeys = new HashSet<string>(StringComparer.Ordinal)
        {
            "position",
            "skel", "atlas", "tintMask", "pageAtlas", "clip", "clipMove", "clipAfter", "clipAttack", "clipCombat",
            "clipPreMove", "clipIdle", "clipIdleAlt", "clipIdleAlt2",
        };

        [ProcessLived("constant")] static readonly HashSet<string> registryConfigKeys = BuildRegistryConfigKeys();
        static HashSet<string> BuildRegistryConfigKeys()
        {
            var keys = new HashSet<string>(StringComparer.Ordinal);
            foreach (var f in typeof(Haf.Schema.HafModelSchema).GetFields(BindingFlags.Public | BindingFlags.Instance))
                keys.Add(f.Name);
            keys.UnionWith(new[] {
                "rotorSpinBones", "rotorSpinSpeed",   // plugin-only config (no editor field; parity-allowlisted runtime-only keys)
                "bakedUtc",                           // the date stamp of the bake, for the F8 unit table
            });
            keys.ExceptWith(registryHandReadKeys);
            return keys;
        }

        // Find the first root-level registry array. A same-named property in metadata or a comment is outside
        // the registry. Stop at its opening bracket, before damaged entry text can spoil the nesting count.
        static int RegistryArrayStart(string text, string arrayName, out bool hasColon)
        {
            hasColon = false;
            int root = SkipRegistryTrivia(text, text.Length > 0 && text[0] == '\uFEFF' ? 1 : 0);
            if (root == text.Length || text[root] != '{') return -1;

            int depth = 1;
            char previous = '{';
            for (int i = SkipRegistryTrivia(text, root + 1); i < text.Length; i = SkipRegistryTrivia(text, i + 1))
            {
                char c = text[i];
                if (c == '"')
                {
                    int key = i + 1;
                    i = RegistryStringEnd(text, i);
                    if (depth == 1 && previous != ':' && i - key == arrayName.Length
                        && string.CompareOrdinal(text, key, arrayName, 0, arrayName.Length) == 0)
                    {
                        int next = SkipRegistryTrivia(text, i + 1);
                        bool colon = next < text.Length && text[next] == ':';
                        if (colon) next = SkipRegistryTrivia(text, next + 1);
                        if (next < text.Length && text[next] == '[') { hasColon = colon; return next + 1; }
                    }
                }
                else if (c == '{' || c == '[') depth++;
                else if ((c == '}' || c == ']') && --depth == 0) break;
                previous = c;
            }
            return -1;
        }

        static int RegistryStringEnd(string text, int openingQuote)
        {
            for (int i = openingQuote + 1; i < text.Length; i++)
            {
                if (text[i] == '"') return i;
                if (text[i] == '\\') i++;
            }
            return text.Length;
        }

        static int SkipRegistryTrivia(string text, int start)
        {
            int i = start;
            while (i < text.Length)
            {
                if (char.IsWhiteSpace(text[i])) { i++; continue; }
                if (text[i] == '#' || (text[i] == '/' && i + 1 < text.Length && text[i + 1] == '/'))
                {
                    while (i < text.Length && text[i] != '\r' && text[i] != '\n') i++;
                    continue;
                }
                if (text[i] == '/' && i + 1 < text.Length && text[i + 1] == '*')
                {
                    int end = text.IndexOf("*/", i + 2, StringComparison.Ordinal);
                    i = end < 0 ? text.Length : end + 2;
                    continue;
                }
                break;
            }
            return Math.Min(i, text.Length);
        }

        // A tentative end from the damaged-text scan is enough to clip a brace span when a sibling property
        // follows it. A lone bracket could be an ordinary character in a string in a truncated file.
        static bool RegistryPropertyFollows(string text, int arrayEnd)
        {
            int comma = SkipRegistryTrivia(text, arrayEnd + 1);
            if (comma >= text.Length || text[comma] != ',') return false;
            int key = SkipRegistryTrivia(text, comma + 1);
            if (key >= text.Length || text[key] != '"') return false;
            int colon = SkipRegistryTrivia(text, RegistryStringEnd(text, key) + 1);
            return colon < text.Length && text[colon] == ':';
        }

        // Walk the selected array: each entry as (start, length). `closedAt` is where the walk saw the `]`
        // that closes the array, or -1: it never did, so the array's `]` - if the text has one - lies INSIDE the last
        // entry, which lost its closing brace and was closed by a later one (the document's own) or by nothing. (Or
        // the text has none: a file cut short behind its last entry. A stray `]` in that entry is then taken for the
        // array's - two damages, a known limit.)
        // `unpairedCloseInLast` is where: the first `]` inside the last entry, outside strings, that closes nothing the
        // entry opened (-1: none). `closePaired`: a `[` opened since the array's own was still open at the `]` at
        // `closedAt`, so that `]` may be its partner and not the array's (an entry that a stray `}` closed early, and
        // the `]` of its own `parts`) - or the walk read a string that runs over a line end, which no JSON string
        // does: a quote is lost, the walk has been reading the text inside out, and its count of brackets is worth
        // nothing (two quotes lost in one district of the live registry hid the `[` of its parts, and the `]` of an
        // inner array stood there as the registry's own: 64 of 5,819 double damages lost the district after it).
        // Noting these changes nothing about the entries the walk hands back.
        static List<KeyValuePair<int, int>> RegistryEntrySpans(string text, int from, out int closedAt, out int unpairedCloseInLast, out bool closePaired)
        {
            var outp = new List<KeyValuePair<int, int>>();
            closedAt = -1; unpairedCloseInLast = -1; closePaired = false;
            int open = 0;   // `[` since the array's own, outside strings, not closed again
            bool stringOverLines = false;
            if (from < 0) return outp;
            int i = from, depth = 0, start = -1, brackets = 0, unpaired = -1;
            bool inStr = false, esc = false;
            for (; i < text.Length; i++)
            {
                char c = text[i];
                if (inStr)
                {
                    if (esc) esc = false;
                    else if (c == '\\') esc = true;
                    else if (c == '"') inStr = false;
                    else if (c == '\n' || c == '\r') stringOverLines = true;   // no JSON string holds a line end: a quote is lost
                    continue;
                }
                if (c == '"') { inStr = true; continue; }
                if (c == '{') { if (depth++ == 0) { start = i; brackets = 0; unpaired = -1; } continue; }
                if (c == '}')
                {
                    if (--depth == 0 && start >= 0) { outp.Add(new KeyValuePair<int, int>(start, i - start + 1)); start = -1; unpairedCloseInLast = unpaired; }
                    continue;
                }
                if (c == ']' && depth == 0) { closedAt = i; closePaired = open > 0 || stringOverLines; break; }   // the registry array closed
                if (c == '[') open++;
                else if (c == ']' && open > 0) open--;
                if (start >= 0)
                {
                    if (c == '[') brackets++;
                    else if (c == ']') { if (brackets > 0) brackets--; else if (unpaired < 0) unpaired = i; }
                }
            }
            // An unterminated final entry (a truncated file — the shape the fallback exists for) still yields what
            // it has: better a recovered entry missing its tail than an entry silently dropped.
            if (depth > 0 && start >= 0) { outp.Add(new KeyValuePair<int, int>(start, text.Length - start)); unpairedCloseInLast = unpaired; }
            return outp;
        }

        // THE TEXT OF EACH ENTRY of a registry array in a document that did NOT parse - the model fallback's and the
        // district fallback's one way in (2026-11-24; the district reader had its own for a day, by name only).
        //
        // BY BRACES while they can be trusted: the walk above, one object per entry, exact about strings. It is the
        // first choice and it is not changed: a file whose braces are sound reads as it always did.
        //
        // AROUND EACH NAME when they cannot. A closing quote missing in one entry turns the rest of the array inside
        // out for a walk that respects strings, and a closing brace missing keeps it one level deep: every entry after
        // the damaged one is swallowed into it. A `"models" [` that lost its colon leaves the walk nothing to start
        // from. Measured on the reference pack, each of its 51 models damaged in turn: half the models read right, and
        // none with the colon lost - one lost quote in a hand-edited pack.json took every later unit out of the game.
        //
        // THE TELL is a count. The array's text is searched for the entry's name key ("resourceName", "district"), and
        // the keys are sorted into the objects they stand in - a key in an object that is some key's value, or that
        // is an element of an array the entry opened, is that object's; two keys with no brace between them are one
        // object's; a name between two objects with nothing but its value is a remark.
        // The walk must hand back at least as many objects carrying a name key.
        // When it hands back fewer, each entry is the object AROUND its name key, found from the key itself and
        // without regard to strings (they are what is damaged): back to the brace that encloses the key, forward to
        // the next entry or the array's end. An object that begins after the entry's own closing brace and holds no
        // name key is a neighbour, and ends the entry. So does an object with a name key of its own that the count
        // put into an array of the entry: NO OTHER OBJECT'S VALUES are read as this entry's.
        //
        // The Factory writes the name key first; a hand may write it anywhere, which is why the entry starts at its
        // brace and not at the key.
        //
        // What this mode cannot do. An entry WITHOUT the name key is not found: the docs require the key, and without
        // it nothing in a damaged text says the object is an entry. Its text is kept out of the entry above when that
        // entry closed before it; when the entry above lost its closing brace as well, nothing separates the two, and
        // a key the entry above did not write is read from it. And the text `}, {` INSIDE a string value ends the
        // entry there (its later keys fall to their defaults), because this mode ignores strings.
        //
        // NOT MORE THAN THE DOCUMENT SAYS. The array must still be there: `"models"` and its `[` (the colon between
        // them may be lost). A document whose array is renamed, absent, or not an array (`"models": {`, `null`) loads
        // nothing when it parses, so it loads nothing when it is damaged as well - a recovery that read entries from
        // anywhere in the text would bring a parked `"models_off"` array to life on the day a comma went missing.
        // `namesWithoutArray` counts the name keys of such a text, so the caller can say why nothing loaded.
        //
        // `damage` is null by braces, and what the count found otherwise - the caller logs it under its own tag.
        internal static List<string> RegistryEntryTexts(string text, string arrayName, string nameKey, out string damage, out int namesWithoutArray, out int secondNames)
        {
            text = text ?? "";
            damage = null; namesWithoutArray = 0; secondNames = 0;
            var result = new List<string>();
            string name = Regex.Escape(nameKey), soundKey = "\"" + name + "\"\\s*:";
            // A NAME KEY, ALSO ONE THAT LOST A QUOTE (`resourceName": "B"`, `"resourceName: "B"`). Such an entry has no
            // readable name and is not read, but it must be COUNTED: left out, the entry after it made the count come
            // out even, and was read with this one's values (the reference pack's last model under its own name with
            // the volley gun's pawn and skeleton, without a word in the log).
            string nameKeyPattern = soundKey + "|\"" + name + "\\s*:|(?<![\\w\"])" + name + "\"\\s*:";
            // for the count the caller reports: `"district": [` is the array's key misspelled, not a district's name
            string nameOfAnEntry = soundKey + "(?!\\s*\\[)";
            int from = RegistryArrayStart(text, arrayName, out bool hasColon);
            if (from < 0) { namesWithoutArray = Regex.Matches(text, nameOfAnEntry).Count; return result; }
            int soundKeyLength = nameKey.Length + 2;
            var spans = RegistryEntrySpans(text, hasColon ? from : -1, out int closedAt, out int unpairedCloseInLast, out bool closePaired);

            // WHERE THE ARRAY ENDS.
            // The walk's answer, when two things hold. It saw the array close right behind an entry it had closed
            // (nothing but commas between): with keys lying outside every object, an entry lost its opening brace and
            // the `]` is that entry's own array's. And that `]` is not one of the two the walk takes for the
            // registry's after a stray `}` closed an entry early: the `]` of the entry's own array (a district's
            // `parts`), which has its `[` still open before it, and a stray `]` between two entries, which
            // has the next entry right behind it. Failing that, the walk's answer still stands when no name key lies
            // behind it outside every later array. The walk respects strings, so a bracket inside one cannot move
            // this end. (Until the third review the second condition was the names alone: a parked array further on
            // that lost its `[` then moved the end, and its objects became models.)
            // Otherwise counted without regard to strings: the first `]` that closes nothing opened after the array's
            // own opening, unless an object stands right behind it (`] {`, `], {`: nothing but another entry can
            // follow there, so that `]` is a stray one and the array goes on). The walk has no answer when a quote or
            // a closing brace is lost.
            int to = -1;
            if (closedAt >= 0)
            {
                int afterLast = spans.Count > 0 ? spans[spans.Count - 1].Key + spans[spans.Count - 1].Value : from;
                bool clean = true;
                for (int i = afterLast; i < closedAt && clean; i++) clean = char.IsWhiteSpace(text[i]) || text[i] == ',';
                if (clean && ((!closePaired && !ObjectBehind(text, closedAt)) || !NameKeyBehindOutsideEveryArray(text, closedAt, nameKeyPattern))) to = closedAt;
            }
            if (to < 0)
                for (int i = from, open = 0; i < text.Length; i++)
                {
                    if (text[i] == '[') open++;
                    else if (text[i] == ']' && open-- == 0)
                    {
                        if (ObjectBehind(text, i)) { open = 0; continue; }
                        to = i; break;
                    }
                }
            if (to < 0) to = text.Length;

            // THE ENTRIES THE NAME KEYS SPEAK OF: one per object that holds a name key of its own.
            var starts = new List<int>();     // where each entry's text begins
            var keyEnds = new List<int>();    // the end of its (first) name key
            var readable = new List<bool>();  // one of its name keys has both its quotes
            var inOwnArray = new List<int>(); // objects holding a name key inside an array opened since the entry before
            int floor = from, counted = from, openSince = 0;   // `[` opened in [floor, counted) and not closed again
            bool brokeOut = false;                             // a `}` since the outermost of them closed nothing opened in it
            int bracesIn = 0;
            int backTo = from;                                 // the text before it is known to hold no unpaired brace
            foreach (Match m in Regex.Matches(text, nameKeyPattern))
            {
                if (m.Index < from || m.Index >= to) continue;
                bool sound = m.Value[0] == '"' && m.Value[soundKeyLength - 1] == '"';
                int brace = OpenBraceAround(text, m.Index, backTo, out bool nothingBetween);
                // two name keys with no brace of either kind between them stand in ONE object (a key written twice, a
                // comment that quotes the old one - or two entries that lost the `}, {` between them, which nothing
                // tells from those: the caller is given the count and says so). An entry that lost its opening brace
                // has its neighbour's closing brace before it.
                // A brace INSIDE A STRING between the two keys (`"hideMeshes": "a } b"`) is no brace: read with regard
                // to strings from the first key on, the second is reached outside a string with every brace paired.
                // (Where a quote is lost that reading is inside out, and reaches every later key INSIDE a string.)
                if (starts.Count > 0 && (nothingBetween || SameObjectByStrings(text, backTo, m.Index)))
                {
                    if (sound) { secondNames++; readable[readable.Count - 1] = true; }
                    backTo = m.Index + m.Length;
                    continue;
                }
                int start = brace;
                if (brace >= 0)
                {
                    // a key in an object that is some key's VALUE is that object's, not an entry's
                    if (PrecededBy(text, brace) == ':') continue;
                    // ...and so is a key in an object that is an ELEMENT of an array opened since the entry before (the
                    // entry's own array of objects). An array that looks open may as well have lost its `]`, and then
                    // the objects behind it are the next entries: two adjacent lines deleted at the end of a model (the
                    // `]` of its last array and its `},`) took every later model with them. So the object must look
                    // like an element: no closing brace since the array opened closed nothing opened in it (that one
                    // closed the ENTRY), and a `[` or a comma stands before the object. Counted forward, once.
                    // (Not asked: whether the array holds objects at all. `[ 1, { ... } ]` is an element in a mixed
                    // array and the next model behind three deleted lines, and the first is the sound file.)
                    if (brace < counted) { counted = floor; openSince = 0; }
                    for (; counted < brace; counted++)
                    {
                        char c = text[counted];
                        if (c == '[')
                        {
                            if (openSince++ == 0) { brokeOut = false; bracesIn = 0; }
                        }
                        else if (c == ']') { if (openSince > 0) openSince--; }
                        else if (openSince > 0)
                        {
                            if (c == '{') bracesIn++;
                            else if (c == '}') { if (bracesIn > 0) bracesIn--; else brokeOut = true; }
                        }
                    }
                    char before = PrecededBy(text, brace);
                    if (openSince > 0 && !brokeOut && (before == '[' || before == ','))
                    {
                        // (counted with the second names: a part's closing brace and the `]` of the parts deleted, and
                        // the next entry is one more part - nothing tells that from a part that carries the key)
                        inOwnArray.Add(brace);
                        if (sound) secondNames++;
                        continue;
                    }
                }
                else
                {
                    // NO BRACE AROUND THE KEY. An entry that lost its opening brace - or a remark between two entries
                    // that quotes a name (`}, # old: "resourceName": "Tank1"`), which must not become an entry.
                    if (!BracelessEntry(text, m.Index + m.Length, to)) continue;
                    // The entry begins behind the closing brace of the one before it, not at its name: the keys a hand
                    // wrote before the name are its own, and the entry before must not read them.
                    start = BehindLastUnpairedClose(text, floor, m.Index);
                }
                starts.Add(start);
                keyEnds.Add(m.Index + m.Length);
                readable.Add(sound);
                floor = m.Index + m.Length; counted = floor; openSince = 0; backTo = floor;
            }
            int named = 0;
            foreach (var span in spans) if (Regex.IsMatch(text.Substring(span.Key, span.Value), nameKeyPattern)) named++;

            // an array that is there and holds no name, in a text that holds names elsewhere (the array's key written
            // twice with the empty one first, entries pasted behind the array's end): nothing is read, and the caller
            // must be able to say so
            if (starts.Count == 0 && named == 0)
                foreach (Match m in Regex.Matches(text, nameOfAnEntry)) if (m.Index < from || m.Index >= to) namesWithoutArray++;

            if (named >= starts.Count)
            {
                // BY BRACES. One repair, on a last entry that lost its closing brace: the walk never saw the array
                // close, and the entry ran past the array's `]` to the document's own brace or the end of the file. A
                // key it did not write was read from the arrays after it (the last model of a pack without `scale`
                // took the first `unitScales` rule's). It ends at the array's `]`, which the walk noted: the first one
                // inside the entry, outside strings, that closes nothing the entry opened. (An entry with a stray `]` of
                // its own is not this case while the array's `]` is there: the walk closes the entry at its own brace
                // and sees the array close.)
                for (int s = 0; s < spans.Count; s++)
                {
                    int start = spans[s].Key, length = spans[s].Value;
                    if (closedAt < 0 && s == spans.Count - 1)
                    {
                        if (unpairedCloseInLast >= 0) length = unpairedCloseInLast - start;
                        else if (to > start && to < start + length && RegistryPropertyFollows(text, to)) length = to - start;
                    }
                    result.Add(text.Substring(start, length));
                }
                return result;
            }

            int unnamed = 0;
            foreach (bool r in readable) if (!r) unnamed++;
            damage = starts.Count + " object(s) with a \"" + nameKey + "\" in the text, " + named + " readable by their braces"
                + (unnamed > 0 ? "; " + unnamed + " of them not read, a quote of the \"" + nameKey + "\" key itself is lost" : "");
            for (int n = 0; n < starts.Count; n++)
            {
                if (!readable[n]) continue;   // it has no name to be read under; its text is kept out of the entries around it
                int cap = n + 1 < starts.Count ? starts[n + 1] : to;
                // NO OTHER OBJECT'S VALUES. An object with a name key of its own that was counted into this entry's
                // array ends the entry: if that array is really the entry's (an array of objects), the keys behind it
                // fall to their defaults; if it is not (the entry's `skel` lost its `]`, and the object is the NEXT
                // model), reading on would hand this entry that model's skel and scale.
                foreach (int other in inOwnArray) if (other > keyEnds[n] && other < cap) { cap = other; break; }
                int end = EntryEnd(text, keyEnds[n], cap);
                // what stands between two entries is not part of the first
                while (end > keyEnds[n] && (char.IsWhiteSpace(text[end - 1]) || text[end - 1] == ',')) end--;
                result.Add(text.Substring(starts[n], end - starts[n]));
            }
            return result;
        }

        // The `{` of the object a name key sits in: walking back from the key, the first `{` not closed again before
        // the key. Nested objects written before the key (`"position": { ... }`) open and close on the way and are
        // stepped over. -1 when there is none down to `floor` (the array's opening, or the entry before this one):
        // the entry lost its opening brace. `nothingBetween`: every brace met on the way was paired off, so no
        // object opened or closed between the floor and the key.
        static int OpenBraceAround(string text, int key, int floor, out bool nothingBetween)
        {
            nothingBetween = false;
            int closed = 0;
            for (int i = key - 1; i >= floor; i--)
            {
                if (text[i] == '}') closed++;
                else if (text[i] == '{')
                {
                    if (closed > 0) { closed--; continue; }
                    return i;
                }
            }
            nothingBetween = closed == 0;
            return -1;
        }

        // Read WITH regard to strings from `from` (behind a name key): is `key` reached outside a string, with every
        // brace on the way paired?
        static bool SameObjectByStrings(string text, int from, int key)
        {
            int depth = 0;
            bool inStr = false, esc = false;
            for (int i = from; i < key; i++)
            {
                char c = text[i];
                if (inStr)
                {
                    if (esc) esc = false;
                    else if (c == '\\') esc = true;
                    else if (c == '"') inStr = false;
                    continue;
                }
                if (c == '"') inStr = true;
                else if (c == '{') depth++;
                else if (c == '}') { if (depth == 0) return false; depth--; }
            }
            return !inStr && depth == 0;
        }

        // Is a name key with no brace around it an ENTRY (one that lost its opening brace)? Yes when its own closing
        // brace follows before any other object begins; yes when other keys follow it; and yes when a comma stands
        // between its value and the next object (`"resourceName": "B",` then `{`: the name's line slipped above the
        // brace, two lines swapped, and the object is the entry's). A name with nothing but its value before the next
        // object or the array's end is a remark: `}, # old: "resourceName": "Tank1"` made a 52nd model of the
        // reference pack, with every value at its default.
        static bool BracelessEntry(string text, int from, int cap)
        {
            int braces = 0, brackets = 0;
            bool otherKey = false;
            char last = '\0';
            for (int i = from; i < cap; i++)
            {
                char c = text[i];
                if (c == '{')
                {
                    if (braces == 0 && brackets == 0 && last != ':') return otherKey || last == ',';
                    braces++;
                }
                else if (c == '}') { if (braces == 0) return true; braces--; }
                else if (c == '[') brackets++;
                else if (c == ']') { if (brackets > 0) brackets--; }
                else if (c == ':' && last == '"') otherKey = true;
                if (!char.IsWhiteSpace(c)) last = c;
            }
            return otherKey;
        }

        // Where the text of an entry without its opening brace begins: behind the last `}` between `floor` and its
        // name key that closes nothing opened since the floor (the closing brace of the entry before), and behind
        // the comma after it. `floor` itself when there is none (the first entry of the array).
        static int BehindLastUnpairedClose(string text, int floor, int key)
        {
            int depth = 0, start = floor;
            for (int i = floor; i < key; i++)
            {
                if (text[i] == '{') depth++;
                else if (text[i] == '}') { if (depth > 0) depth--; else start = i + 1; }
            }
            while (start < key && (char.IsWhiteSpace(text[start]) || text[start] == ',')) start++;
            return start;
        }

        // Is there a name key behind `at` that lies in no array opened behind `at`? Counted with regard to strings:
        // this is asked about the text behind an end the walk found, and the walk reads that text the same way.
        static bool NameKeyBehindOutsideEveryArray(string text, int at, string nameKeyPattern)
        {
            int i = at + 1, open = 0;
            bool inStr = false, esc = false;
            foreach (Match m in Regex.Matches(text, nameKeyPattern))
            {
                if (m.Index <= at) continue;
                for (; i < m.Index; i++)
                {
                    char c = text[i];
                    if (inStr)
                    {
                        if (esc) esc = false;
                        else if (c == '\\') esc = true;
                        else if (c == '"') inStr = false;
                        continue;
                    }
                    if (c == '"') inStr = true;
                    else if (c == '[') open++;
                    else if (c == ']' && open > 0) open--;
                }
                // the key's own opening quote is the next character: a key the scan reaches INSIDE a string is no key
                if (!inStr && open == 0) return true;
            }
            return false;
        }

        // Does an object begin right behind the `]` at `at` - `] {` or `], {`, or behind the closing brace after it
        // (`] }, {`: the `]` of an entry's own array whose `[` is lost, the entry's end, the next entry)?
        static bool ObjectBehind(string text, int at)
        {
            int next = at + 1;
            while (next < text.Length && (char.IsWhiteSpace(text[next]) || text[next] == '}')) next++;
            if (next < text.Length && text[next] == ',') { next++; while (next < text.Length && char.IsWhiteSpace(text[next])) next++; }
            return next < text.Length && text[next] == '{';
        }

        // The last character before `at` that is not white space ('\0': none).
        static char PrecededBy(string text, int at)
        {
            int before = at - 1;
            while (before >= 0 && char.IsWhiteSpace(text[before])) before--;
            return before >= 0 ? text[before] : '\0';
        }

        // Where an entry read around its name ends: at `cap` (the next named entry's start, or the array's end), or
        // earlier, at an object that begins once the entry has CLOSED (a `}` that closes nothing opened since the key),
        // outside every array the entry opened, and that is no key's value. That is a NEIGHBOUR - an entry without
        // the name key - and reading on would hand its values to this entry. Neither a closing brace that closes
        // nothing (what follows it before the next entry BEGINS - behind its own closing brace, when that entry lost
        // its opening one - can only be this entry's own keys, a `"position": { }` among them) nor a `{` before the
        // entry closed (a stray one: the keys behind it are the entry's own) ends the entry. Earlier versions cut at
        // those, and one stray brace cost an entry its later keys.
        static int EntryEnd(string text, int from, int cap)
        {
            int braces = 0, brackets = 0;
            bool closed = false;
            for (int i = from; i < cap; i++)
            {
                char c = text[i];
                if (c == '{')
                {
                    if (closed && braces == 0 && brackets == 0 && PrecededBy(text, i) != ':') return i;
                    braces++;
                }
                else if (c == '}') { if (braces > 0) braces--; else closed = true; }
                else if (c == '[') brackets++;
                else if (c == ']')
                {
                    if (brackets > 0) brackets--;
                    // a `]` that closes nothing, behind the entry's closing brace: the registry array's own end, which
                    // the count above missed because an earlier array lost its `]` and took this one for its own
                    else if (closed && braces == 0) return i;
                }
            }
            return cap;
        }

        // ONE PATTERN FOR A NUMBER, for the three regex readers that had the defect below (2026-11-23: this fallback, the
        // district fallback's flat height, the tuning table's unit scale). Until this date the fallback had
        // two, copied from dial to dial: `-?[\d.eE+]+` (no `-` inside, so 1.5e-2 stopped at the `e`, the parse of "1.5e"
        // failed and the dial came back as its DEFAULT) and, on eleven dials, `-?[0-9.]+` (no exponent at all, so 1.5e+2
        // and 1.5e-2 both read 1.5). Plain decimals were right, which is all a test had ever given them.
        //
        // LENIENT ON PURPOSE. These readers exist for a file a hand has damaged, and the token that damaged it is often
        // the number itself: `+1.5` and `0.5f` are not JSON, so they are what sends the file here. The pattern reads the
        // number a token STARTS with - a sign of either kind, digits and points, an exponent when it is complete - and
        // leaves the rest. The first version of this constant refused a token that was not wholly a number (a
        // lookahead): `+1.5` and `0.5f`, which both old patterns or one of them had read, came back as defaults, and in
        // the district reader, which pairs values by position, every later district took its neighbour's height (the
        // review of PR #315). float.TryParse still decides what is a number: 1.2.3 is matched whole and refused.
        internal const string JsonNumber = @"[+-]?[0-9.]+(?:[eE][+-]?[0-9]+)?";

        // A bad component invalidates its whole GUID and leaves the later slots in place.
        // Ignore incomplete and unsupported slots on both parser paths.
        static int[] ParsePageGuids(IEnumerable<string> components)
        {
            var parts = components.Take(TexturePageRules.MaxPages * 4).ToArray();
            int count = parts.Length - parts.Length % 4;
            if (count == 0) return null;
            var guids = new int[count];
            for (int p = 0; p < count; p += 4)
            {
                bool valid = true;
                for (int i = p; i < p + 4; i++)
                    valid &= int.TryParse(parts[i], System.Globalization.NumberStyles.Integer,
                        System.Globalization.CultureInfo.InvariantCulture, out guids[i]);
                if (!valid) Array.Clear(guids, p, 4);
            }
            return guids;
        }

        static int[] ReadPageGuids(JArray pages) => pages == null ? null :
            ParsePageGuids(pages.Select(value => value.Type == JTokenType.Integer ? value.ToString(Formatting.None) : null));

        static int[] RecoverPageGuids(string modelText, int arrayStart)
        {
            string arrayText = modelText.Substring(arrayStart);
            try
            {
                using (var reader = new JsonTextReader(new StringReader(arrayText)))
                    return ReadPageGuids(JArray.Load(reader));
            }
            catch (JsonReaderException)
            {
                // A syntax error inside a flat array can still leave complete GUIDs after a bad component.
                var flat = Regex.Match(arrayText, @"^\[([^\[\]]*)\]");
                return flat.Success ? ParsePageGuids(flat.Groups[1].Value.Split(',')) : null;
            }
        }

        // Match a float in a single capture group, with optional quotes.
        internal const string JsonFloat = "\"?(" + JsonNumber + ")\"?";

        internal static List<ModelEntry> ParseModels(string doc)
        {
            var entries = new List<ModelEntry>();
            JArray parsedModels = null;
                // PRIMARY: Newtonsoft (the game's own copy) parses each model as an OBJECT, so fields stay with their
                // model — robust to a missing/reordered field on any single model, unlike the index-aligned regex below.
                // UnityEngine.JsonUtility silently returns empty in the game's Mono runtime (works only in the editor),
                // so it's not usable here; Newtonsoft works in-process. Regex is kept as a last-resort fallback.
                try
                {
                    parsedModels = JObject.Parse(doc)["models"] as JArray;
                    var models = parsedModels;
                    if (models != null && models.Count > 0)
                    {
                        int A(JToken arr, int k) => (arr is JArray a && k < a.Count) ? (int)a[k] : 0;
                        float Fp(JToken o, string k) => o?[k] != null ? (float)o[k] : 0f;
                        int skipped = 0;
                        for (int mi = 0; mi < models.Count; mi++)
                        {
                            var m = models[mi];
                            // PER ENTRY (2026-09-21 review): a value the generic deserialize can't take — a hand-edited
                            // `"scale": "big"`, a non-numeric guid component — is THAT entry's problem, not the pack's.
                            // It used to throw to the outer catch, which ran entries.Clear() and demoted every OTHER
                            // entry to the index-aligned regex fallback, so one typo in one entry silently changed how
                            // the whole registry was read (and the fallback's defaults do not all match the schema's).
                            // The district twin has isolated per entry since 2026-08-23 — ParseDistrictsRaw, whose own
                            // comment names this codebase's recurring shape: a fix that lands in one of two twins.
                            try
                            {
                                if (!(m is JObject mo)) throw new FormatException("Expected a model object.");
                                // Keep the parsed object intact for recovery if every model fails conversion.
                                var config = new JObject();
                                List<string> stripped = null;
                                foreach (var prop in mo.Properties())
                                {
                                    if (registryConfigKeys.Contains(prop.Name)) config.Add(prop);
                                    else if (!registryHandReadKeys.Contains(prop.Name))
                                        (stripped ?? (stripped = new List<string>())).Add(prop.Name);
                                }
                                if (stripped != null)
                                    Plugin.Diag("[Uni] stripped " + stripped.Count + " non-config key(s) pre-parse: " + string.Join(", ", stripped));
                                // The name-matching config (every string/bool/float/int field, inherited from the shared
                                // HafModelSchema + ModelEntry's own whitelisted keys) deserializes generically — one mapping,
                                // no hand-list to drift against the editor. Absent keys fall to each field's initializer
                                // (the shared defaults); runtime-state fields CANNOT bind — the strip above removed them.
                                var e = config.ToObject<ModelEntry>();
                                // Read the GUID arrays and Unity's Vector3 directly from the original object.
                                var p = m["position"];
                                var s = m["skel"]; var t = m["atlas"]; var c = m["clip"];
                                var cmv = m["clipMove"]; var cfa = m["clipAfter"]; var cat = m["clipAttack"]; var ccb = m["clipCombat"]; var cpv = m["clipPreMove"]; var cid = m["clipIdle"]; var cAlt = m["clipIdleAlt"]; var ca2 = m["clipIdleAlt2"];
                                e.sa = A(s, 0); e.sb = A(s, 1); e.sc = A(s, 2); e.sd = A(s, 3);
                                e.ta = A(t, 0); e.tb = A(t, 1); e.tc = A(t, 2); e.td = A(t, 3);
                                var tmk = m["tintMask"];   // absent in a registry written before 2026-12-13: all zeros, no flag mask
                                e.ma = A(tmk, 0); e.mb = A(tmk, 1); e.mc = A(tmk, 2); e.md = A(tmk, 3);
                                // "Full-size pictures": absent in a registry written before 2026-12-19 and on every model with one atlas
                                e.pageGuids = ReadPageGuids(m["pageAtlas"] as JArray);
                                // clip-role guid quads → the ROLE TABLE. One line per role, each reading its whole array:
                                // no per-component hand-copy (the `alc` class of typo) is possible here.
                                void R(ClipRole r, JToken arr) => e.Role(r).Set(A(arr, 0), A(arr, 1), A(arr, 2), A(arr, 3));
                                R(ClipRole.Primary, c); R(ClipRole.Move, cmv); R(ClipRole.After, cfa); R(ClipRole.Attack, cat); R(ClipRole.Combat, ccb);
                                R(ClipRole.PreMove, cpv); R(ClipRole.IdleOverride, cid); R(ClipRole.IdleAlt, cAlt); R(ClipRole.IdleAlt2, ca2);
                                e.position = new UnityEngine.Vector3(Fp(p, "x"), Fp(p, "y"), Fp(p, "z"));
                                entries.Add(e);
                            }
                            catch (Exception ex)
                            {
                                skipped++;
                                // Name the entry the way its author will recognise it. resourceName is read defensively:
                                // this is the error path, and a second throw here would sink the neighbours after all.
                                string who = null;
                                try { who = m?["resourceName"]?.ToString(); } catch { }
                                Plugin.Log.LogWarning($"[Uni] registry model #{mi + 1} ({(string.IsNullOrEmpty(who) ? "unnamed" : who)}) skipped "
                                    + $"({ex.GetType().Name}: {ex.Message}) — the other entries still load. Fix that entry in pack.json.");
                            }
                        }
                        // Some entry survived: the object parse did its job and the regex fallback must NOT run, or a
                        // recovered-by-index ghost would join the correctly-parsed ones.
                        if (entries.Count > 0)
                        {
                            Plugin.Log.LogInfo($"[Uni] parsed {entries.Count} model(s) via Newtonsoft"
                                + (skipped > 0 ? $" ({skipped} skipped — see the warning(s) above)" : "")
                                + " [" + string.Join(", ", entries.Select(e => e.resourceName + "->" + e.pawnDescription)) + "]");
                            return entries;
                        }
                        // NOTHING survived. That is the case the fallback exists for, so fall through to it rather than
                        // return an empty list — isolation must not swallow a document the regex could still recover.
                        Plugin.Log.LogWarning($"[Uni] all {models.Count} registry model(s) failed the object parse; using regex fallback");
                    }
                    else return entries;
                }
                catch (Exception ex) { Plugin.Log.LogWarning("[Uni] Newtonsoft parse failed (" + ex.Message + "); using regex fallback"); entries.Clear(); }

                // FALLBACK: field-by-field regex, PER MODEL OBJECT (2026-08-23). It used to match each field across the
                // WHOLE document and pair them BY INDEX, which was wrong in three ways that all fire on real packs:
                //   * `overrides` precedes `models` in every pack the Factory writes, and an override object carries a
                //     "pawnDescription" too — so the first model was handed the first OVERRIDE's pawn name and the
                //     fallback REPOINTED THE WRONG UNIT;
                //   * an entry with no `skel`/`atlas` — a runtime-only retexture/tint/sound entry, which Multi-Mod.md
                //     documents as legitimate — shifted every LATER entry's guids onto the wrong model;
                //   * and `n = min(pd, skel, atlas)` then silently DROPPED the tail.
                // Reading each entry's fields from its OWN object text retires index alignment as a concept: a field
                // an entry didn't write simply isn't in its chunk, so it falls to the same default the object path uses.
                // This path runs exactly when the document is already damaged, which is when being right matters most.
                const string i4 = @"\[\s*(-?\d+)\s*,\s*(-?\d+)\s*,\s*(-?\d+)\s*,\s*(-?\d+)\s*\]";
                // Keep the objects already selected by Newtonsoft when only model conversion failed. Re-scanning
                // the document could pick another array with the same name. Recover the structure only when JSON
                // parsing itself failed and no object list is available.
                string structureDamage = null; int namesWithoutArray = 0, secondNames = 0;
                var modelTexts = parsedModels != null
                    ? parsedModels.OfType<JObject>().Select(model => new JObject(model.Properties()
                        .Where(prop => registryConfigKeys.Contains(prop.Name) || registryHandReadKeys.Contains(prop.Name)))
                        .ToString(Newtonsoft.Json.Formatting.None))
                    : RegistryEntryTexts(doc, "models", "resourceName", out structureDamage, out namesWithoutArray, out secondNames);
                if (structureDamage != null)
                    Plugin.Log.LogWarning("[Uni] the structure of the models array is damaged too (" + structureDamage
                        + "): reading each model from the object around its \"resourceName\". A model without that key is not recovered. Fix the JSON syntax to be safe.");
                // the pack that parses says nothing here either, but there the file can be opened and read; a damaged
                // one that loads no model needs its reason said
                if (namesWithoutArray > 0)
                    Plugin.Log.LogWarning("[Uni] the pack holds " + namesWithoutArray + " \"resourceName\" key(s), none of them in a readable \"models\" array (is the key misspelled, or the array written twice?): no model is read from it.");
                if (secondNames > 0)
                    Plugin.Log.LogWarning("[Uni] " + secondNames + " \"resourceName\" key(s) stand inside a model that already has one (in the same object, or in an array of its objects) and are not read as models of their own. If a model is missing, the `}, {` or the `]` before it is lost.");
                foreach (var chunk in modelTexts)
                {
                    var text = chunk;   // every Regex.Matches below reads THIS entry's object, not the document
                var rn = Regex.Matches(text, "\"resourceName\"\\s*:\\s*\"([^\"]*)\"");
                var pd = Regex.Matches(text, "\"pawnDescription\"\\s*:\\s*\"([^\"]*)\"");
                var bu = Regex.Matches(text, "\"bakedUtc\"\\s*:\\s*\"([^\"]*)\"");
                var hm = Regex.Matches(text, "\"hideMeshes\"\\s*:\\s*\"([^\"]*)\"");
                var sk = Regex.Matches(text, "\"skel\"\\s*:\\s*" + i4);
                var at = Regex.Matches(text, "\"atlas\"\\s*:\\s*" + i4);
                var pageArrays = Regex.Matches(text, "\"pageAtlas\"\\s*:\\s*\\[");
                var tmR = Regex.Matches(text, "\"tintMask\"\\s*:\\s*" + i4);   // parity: the baked flag mask guid (written for every model, zeros = none)
                var cl = Regex.Matches(text, "\"clip\"\\s*:\\s*" + i4);   // ClipCollection guid (animated models); absent on static models
                var cmvR = Regex.Matches(text, "\"clipMove\"\\s*:\\s*" + i4);    // parity: STATE-DRIVEN movement ClipCollection guid
                var cfaR = Regex.Matches(text, "\"clipAfter\"\\s*:\\s*" + i4);   // parity: STATE-DRIVEN after-movement ClipCollection guid
                var catR = Regex.Matches(text, "\"clipAttack\"\\s*:\\s*" + i4);  // parity: STATE-DRIVEN attack ClipCollection guid
                var ccbR = Regex.Matches(text, "\"clipCombat\"\\s*:\\s*" + i4);  // parity: STATE-DRIVEN combat-idle ClipCollection guid
                var cpvR = Regex.Matches(text, "\"clipPreMove\"\\s*:\\s*" + i4); // parity: STATE-DRIVEN pre-movement ClipCollection guid
                var cidR = Regex.Matches(text, "\"clipIdle\"\\s*:\\s*" + i4);   // parity: STATE-DRIVEN idle-override ClipCollection guid
                var calR = Regex.Matches(text, "\"clipIdleAlt\"\\s*:\\s*" + i4);   // parity: idle-alt flavor one-shot ClipCollection guid
                var ca2R = Regex.Matches(text, "\"clipIdleAlt2\"\\s*:\\s*" + i4);  // parity: second idle-alt flavor ClipCollection guid
                var iai = Regex.Matches(text, "\"idleAltInterval\"\\s*:\\s*" + JsonFloat);   // parity: avg seconds between idle-alt one-shots
                var aps = Regex.Matches(text, "\"animPhaseSpread\"\\s*:\\s*" + JsonFloat);  // parity: per-instance animation phase spread
                var asd = Regex.Matches(text, "\"animStateDriven\"\\s*:\\s*(true|false)");   // parity: state-driven mode flag
                // position object {x,y,z} — JsonUtility writes Vector3 in x,y,z order. Applied as a runtime world offset for animated models.
                // `[^,}]*` after x and y: what trails a number before its comma (0.5f, 2.5em) is skipped, so one hand-typed
                // suffix does not cost the whole vector. Until 2026-11-23 it did, for x and y (z, the last, was read).
                var po = Regex.Matches(text, "\"position\"\\s*:\\s*\\{\\s*\"x\"\\s*:\\s*" + JsonFloat + "[^,}]*,\\s*\"y\"\\s*:\\s*" + JsonFloat + "[^,}]*,\\s*\"z\"\\s*:\\s*" + JsonFloat);
                var ra = Regex.Matches(text, "\"respawnAfterLoad\"\\s*:\\s*(true|false)");   // parity with the Newtonsoft path (line ~77) — else the first-instance rotor fix silently defaults off here
                var fz = Regex.Matches(text, "\"freezeDonorAnim\"\\s*:\\s*(true|false)");   // parity with the Newtonsoft path — else the donor-animation freeze silently defaults off here
                var cal = Regex.Matches(text, "\"clearAimLayer\"\\s*:\\s*(true|false)");    // parity: per-model aim-layer clear (state-driven artillery)
                var dsb = Regex.Matches(text, "\"disabled\"\\s*:\\s*(true|false)");         // parity: per-model DEBUG disable (show original unit)
                var foa = Regex.Matches(text, "\"fireOnAttack\"\\s*:\\s*(true|false)");     // parity: play the clip once on attack vs loop
                var dos = Regex.Matches(text, "\"deployOnStop\"\\s*:\\s*(true|false)");     // parity: hold deployed when idle, undeploy while moving
                var eng = Regex.Matches(text, "\"engineSound\"\\s*:\\s*(true|false)");      // parity: fire the per-ship engine move sound on our units
                var hsp = Regex.Matches(text, "\"hideSubPawns\"\\s*:\\s*(true|false)");    // parity: strip the donor's secondary sub-pawns (the "GPU rotor")
                var mtl = Regex.Matches(text, "\"moveTilt\"\\s*:\\s*" + JsonFloat);         // parity: nose-down pitch while moving (helicopter attitude)
                var trt = Regex.Matches(text, "\"turnRate\"\\s*:\\s*" + JsonFloat);         // parity: eased facing, deg/s
                var tbk = Regex.Matches(text, "\"turnBank\"\\s*:\\s*" + JsonFloat);         // parity: bank into the turn, degrees
                var gem = Regex.Matches(text, "\"gunElevMax\"\\s*:\\s*" + JsonFloat);       // parity: distance-proportional barrel elevation, max degrees
                var gea = Regex.Matches(text, "\"gunElevAxis\"\\s*:\\s*(-?[0-9]+)");       // parity: elevation local axis index
                var ger = Regex.Matches(text, "\"gunElevRise\"\\s*:\\s*" + JsonFloat);      // parity: seconds to raise (0 = track the turn)
                var geh = Regex.Matches(text, "\"gunElevHold\"\\s*:\\s*" + JsonFloat);      // parity: seconds the barrel holds its firing angle after the shot
                var gef = Regex.Matches(text, "\"gunElevFall\"\\s*:\\s*" + JsonFloat);      // parity: seconds to ease back to the resting elevation
                var hgd = Regex.Matches(text, "\"hugDrop\"\\s*:\\s*" + JsonFloat);          // parity: terrain hug drop, units
                var hgl = Regex.Matches(text, "\"hugLookahead\"\\s*:\\s*" + JsonFloat);     // parity: terrain hug probe lead, units
                var cbz = Regex.Matches(text, "\"combatZ\"\\s*:\\s*" + JsonFloat);          // parity: combat height offset, units (− submerges)
                var sda = Regex.Matches(text, "\"silenceDonorAudio\"\\s*:\\s*(true|false)"); // parity: suppress the borrowed donor's Wwise sound (idle + combat)
                var svx = Regex.Matches(text, "\"silenceDonorVfx\"\\s*:\\s*(true|false)");   // parity: suppress the donor's MecanimEvent VFX (misplaced muzzle flashes)
                var udc = Regex.Matches(text, "\"useDonorClip\"\\s*:\\s*(true|false)");   // parity: donor clip drives the unit
                var rsb = Regex.Matches(text, "\"rotorSpinBones\"\\s*:\\s*\"([^\"]*)\"");  // parity: reclaimed rotor bones
                var rss = Regex.Matches(text, "\"rotorSpinSpeed\"\\s*:\\s*" + JsonFloat);   // parity: rotor spin deg/s
                var esa = Regex.Matches(text, "\"engineStartEvent\"\\s*:\\s*\"([^\"]*)\"");  // parity: Wwise event name posted on move-start
                var eso = Regex.Matches(text, "\"engineStopEvent\"\\s*:\\s*\"([^\"]*)\"");    // parity: Wwise event name posted on move-stop
                var sf = Regex.Matches(text, "\"soundFile\"\\s*:\\s*\"([^\"]*)\"");           // parity: custom WAV loop in haf_sounds/
                var sfa = Regex.Matches(text, "\"soundStartFile\"\\s*:\\s*\"([^\"]*)\"");     // parity: custom WAV one-shot on move-start
                var sfo = Regex.Matches(text, "\"soundStopFile\"\\s*:\\s*\"([^\"]*)\"");      // parity: custom WAV one-shot on move-stop
                var svl = Regex.Matches(text, "\"soundVolume\"\\s*:\\s*" + JsonFloat);       // parity: travel-loop volume
                var svs = Regex.Matches(text, "\"soundStartVolume\"\\s*:\\s*" + JsonFloat);  // parity: start one-shot volume
                var svp = Regex.Matches(text, "\"soundStopVolume\"\\s*:\\s*" + JsonFloat);   // parity: stop one-shot volume
                var sif = Regex.Matches(text, "\"soundIdleFile\"\\s*:\\s*\"([^\"]*)\"");      // parity: custom WAV growl played occasionally while idle
                var siv = Regex.Matches(text, "\"soundIdleVolume\"\\s*:\\s*" + JsonFloat);   // parity: idle-growl one-shot volume
                var sii = Regex.Matches(text, "\"soundIdleInterval\"\\s*:\\s*" + JsonFloat); // parity: avg seconds between idle growls
                var sig = Regex.Matches(text, "\"soundIdleGroupRadius\"\\s*:\\s*" + JsonFloat); // parity: group de-dup radius for idle growls
                var saf = Regex.Matches(text, "\"soundAttackFile\"\\s*:\\s*\"([^\"]*)\"");        // parity: custom WAV one-shot on attack
                var sav = Regex.Matches(text, "\"soundAttackVolume\"\\s*:\\s*" + JsonFloat);    // parity: attack one-shot volume
                var sao = Regex.Matches(text, "\"soundAttackOffset\"\\s*:\\s*" + JsonFloat);    // parity: attack one-shot start offset (s into the WAV)
                var sdf = Regex.Matches(text, "\"soundDeathFile\"\\s*:\\s*\"([^\"]*)\"");         // parity: custom WAV one-shot on death
                var sdv = Regex.Matches(text, "\"soundDeathVolume\"\\s*:\\s*" + JsonFloat);     // parity: death one-shot volume
                var sdo = Regex.Matches(text, "\"soundDeathOffset\"\\s*:\\s*" + JsonFloat);     // parity: death one-shot start offset
                var sbf = Regex.Matches(text, "\"soundBattleFile\"\\s*:\\s*\"([^\"]*)\"");        // parity: custom WAV war cry on battle start
                var sbv = Regex.Matches(text, "\"soundBattleVolume\"\\s*:\\s*" + JsonFloat);    // parity: war-cry volume
                var sbo = Regex.Matches(text, "\"soundBattleOffset\"\\s*:\\s*" + JsonFloat);    // parity: war-cry start offset
                var dpt = Regex.Matches(text, "\"deployPoseTime\"\\s*:\\s*" + JsonFloat); // parity: normalized clip time of the deployed pose (default 1)
                var arp = Regex.Matches(text, "\"attackRepeats\"\\s*:\\s*" + JsonFloat);  // parity: STATE-DRIVEN attack clip replay count per trigger (default 1)
                var dsp = Regex.Matches(text, "\"deploySpeed\"\\s*:\\s*" + JsonFloat);    // parity: gradual-deploy ramp speed multiplier (default 1)
                var rsp = Regex.Matches(text, "\"recoilSpeed\"\\s*:\\s*" + JsonFloat);   // parity: recoil-on-fire playback speed multiplier (default 1)
                var sc = Regex.Matches(text, "\"scale\"\\s*:\\s*" + JsonFloat);           // runtime ObjectSpace scale multiplier (default 1)
                var bri = Regex.Matches(text, "\"brightness\"\\s*:\\s*" + JsonFloat);     // universal skin brightness gamma (default 1 = unchanged)
                var des = Regex.Matches(text, "\"desaturate\"\\s*:\\s*" + JsonFloat);     // texture-only grey strength (default 0 = off)
                var tR = Regex.Matches(text, "\"tintR\"\\s*:\\s*" + JsonFloat);           // universal skin colour offset R (-255..255)
                var tG = Regex.Matches(text, "\"tintG\"\\s*:\\s*" + JsonFloat);           // ... G
                var tB = Regex.Matches(text, "\"tintB\"\\s*:\\s*" + JsonFloat);           // ... B
                var txf = Regex.Matches(text, "\"textureFile\"\\s*:\\s*\"([^\"]*)\"");      // texture-only retexture: PNG filename in haf_skins/
                var hpn = Regex.Matches(text, "\"handPropName\"\\s*:\\s*\"([^\"]*)\"");     // parity: hand-prop resource name
                var hpg = Regex.Matches(text, "\"handPropGuid\"\\s*:\\s*\"([^\"]*)\"");     // parity: hand-prop collection guid csv
                var hpm = Regex.Matches(text, "\"handPropMat\"\\s*:\\s*\"([^\"]*)\"");      // parity: hand-prop borrowed material guid csv
                var hpb = Regex.Matches(text, "\"handPropBone\"\\s*:\\s*\"([^\"]*)\"");     // parity: hand-prop bone-name substring
                var tbn = Regex.Matches(text, "\"turretBone\"\\s*:\\s*\"([^\"]*)\"");       // parity: turret aim bone-name substring
                var tax = Regex.Matches(text, "\"turretAxis\"\\s*:\\s*(-?\\d+)");           // parity: turret aim-axis override
                var mzb = Regex.Matches(text, "\"muzzleBone\"\\s*:\\s*\"([^\"]*)\"");       // parity: muzzle-flash bone-name substring
                var mzo = Regex.Matches(text, "\"muzzleOffset\"\\s*:\\s*\"([^\"]*)\"");     // parity: world-units offset dial on the pinned fire origin
                var hpa = Regex.Matches(text, "\"handPropAngles\"\\s*:\\s*\"([^\"]*)\"");   // parity: hand-prop draw-time import angles csv
                int G(Match m, int g) => int.TryParse(m.Groups[g].Value, out var r) ? r : 0;
                float F(Match m, int g) => float.TryParse(m.Groups[g].Value, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var r) ? r : 0f;
                // clip-role GUID quads (one JSON array each) land in the ROLE TABLE after construction — the same nine keys the
                // Newtonsoft path hand-extracts (parity: check_schema_parity.sh greps the Regex.Matches keys above).
                void Quad(ModelEntry me, ClipRole r, MatchCollection mc, int idx) { if (idx < mc.Count) me.Role(r).Set(G(mc[idx], 1), G(mc[idx], 2), G(mc[idx], 3), G(mc[idx], 4)); }
                {
                    const int i = 0;   // one entry per chunk: every `xx[i]` below now reads THIS entry's own field
                    entries.Add(new ModelEntry
                    {
                        // "" like the object path's field initializer, not "model0": a fallback that invents a
                        // different default quietly changes behaviour on the one day it runs (backlog: "resourceName
                        // default differs"). Parity with the primary path is the whole contract of a fallback.
                        resourceName = i < rn.Count ? rn[i].Groups[1].Value : "",
                        // GUARDED since 2026-08-23. These three were indexed unguarded because `n = min(pd, sk, at)`
                        // guaranteed the count — which is the same min that dropped the tail and misaligned the
                        // guids. With one entry per chunk the count is gone, so each reads its own field or its
                        // own default: absent skel/atlas means zeroes, exactly as the object path leaves them.
                        pawnDescription = i < pd.Count ? pd[i].Groups[1].Value : "",
                        bakedUtc = i < bu.Count ? bu[i].Groups[1].Value : "",
                        hideMeshes = i < hm.Count ? hm[i].Groups[1].Value : "",   // hideMeshes appears once per model in doc order, same as the others
                        sa = i < sk.Count ? G(sk[i], 1) : 0, sb = i < sk.Count ? G(sk[i], 2) : 0, sc = i < sk.Count ? G(sk[i], 3) : 0, sd = i < sk.Count ? G(sk[i], 4) : 0,
                        ta = i < at.Count ? G(at[i], 1) : 0, tb = i < at.Count ? G(at[i], 2) : 0, tc = i < at.Count ? G(at[i], 3) : 0, td = i < at.Count ? G(at[i], 4) : 0,
                        ma = i < tmR.Count ? G(tmR[i], 1) : 0, mb = i < tmR.Count ? G(tmR[i], 2) : 0, mc = i < tmR.Count ? G(tmR[i], 3) : 0, md = i < tmR.Count ? G(tmR[i], 4) : 0,
                        pageGuids = i < pageArrays.Count ? RecoverPageGuids(text, pageArrays[i].Index + pageArrays[i].Length - 1) : null,
                        animStateDriven = i < asd.Count && asd[i].Groups[1].Value == "true",
                        idleAltInterval = i < iai.Count && float.TryParse(iai[i].Groups[1].Value, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var _iai) ? _iai : 25f,   // the schema's default, as the JSON path leaves it: 0 switched the idle-alt one-shots off (2026-11-23)
                        animPhaseSpread = i < aps.Count && float.TryParse(aps[i].Groups[1].Value, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var _aps) ? _aps : 0.5f,
                        position = i < po.Count ? new UnityEngine.Vector3(F(po[i], 1), F(po[i], 2), F(po[i], 3)) : UnityEngine.Vector3.zero,
                        respawnAfterLoad = i < ra.Count && ra[i].Groups[1].Value == "true",
                        freezeDonorAnim = i < fz.Count && fz[i].Groups[1].Value == "true",
                        disabled = i < dsb.Count && dsb[i].Groups[1].Value == "true",
                        clearAimLayer = i < cal.Count && cal[i].Groups[1].Value == "true",
                        fireOnAttack = i < foa.Count && foa[i].Groups[1].Value == "true",
                        deployOnStop = i < dos.Count && dos[i].Groups[1].Value == "true",
                        engineSound = i < eng.Count && eng[i].Groups[1].Value == "true",
                        hideSubPawns = i < hsp.Count && hsp[i].Groups[1].Value == "true",
                        moveTilt = i < mtl.Count && float.TryParse(mtl[i].Groups[1].Value, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var mtv) ? mtv : 0f,
                        turnRate = i < trt.Count && float.TryParse(trt[i].Groups[1].Value, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var trv) ? trv : 0f,
                        turnBank = i < tbk.Count && float.TryParse(tbk[i].Groups[1].Value, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var tbv) ? tbv : 0f,
                        gunElevMax = i < gem.Count && float.TryParse(gem[i].Groups[1].Value, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var gev) ? gev : 0f,
                        gunElevAxis = i < gea.Count && int.TryParse(gea[i].Groups[1].Value, out var gav) ? gav : 0,
                        // Defaults match the schema (1.5s / 2s) so an entry saved before these fields existed still
                        // eases down sensibly rather than snapping or hanging at maximum elevation.
                        gunElevRise = i < ger.Count && float.TryParse(ger[i].Groups[1].Value, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var gerv) ? gerv : 1f,
                        gunElevHold = i < geh.Count && float.TryParse(geh[i].Groups[1].Value, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var gehv) ? gehv : 1f,
                        gunElevFall = i < gef.Count && float.TryParse(gef[i].Groups[1].Value, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var gefv) ? gefv : 1f,
                        hugDrop = i < hgd.Count && float.TryParse(hgd[i].Groups[1].Value, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var hdv) ? hdv : 0f,
                        hugLookahead = i < hgl.Count && float.TryParse(hgl[i].Groups[1].Value, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var hlv) ? hlv : 1.5f,
                        combatZ = i < cbz.Count && float.TryParse(cbz[i].Groups[1].Value, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var cbv) ? cbv : 0f,
                        silenceDonorAudio = i < sda.Count && sda[i].Groups[1].Value == "true",
                        silenceDonorVfx = i < svx.Count && svx[i].Groups[1].Value == "true",
                        useDonorClip = i < udc.Count && udc[i].Groups[1].Value == "true",
                        rotorSpinBones = i < rsb.Count ? rsb[i].Groups[1].Value : "",
                        rotorSpinSpeed = i < rss.Count && float.TryParse(rss[i].Groups[1].Value, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var rsv) ? rsv : 720f,
                        engineStartEvent = i < esa.Count ? esa[i].Groups[1].Value : "",
                        engineStopEvent = i < eso.Count ? eso[i].Groups[1].Value : "",
                        soundFile = i < sf.Count ? sf[i].Groups[1].Value : "",
                        soundStartFile = i < sfa.Count ? sfa[i].Groups[1].Value : "",
                        soundStopFile = i < sfo.Count ? sfo[i].Groups[1].Value : "",
                        soundVolume = i < svl.Count && float.TryParse(svl[i].Groups[1].Value, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var _svl) ? _svl : 1f,
                        soundStartVolume = i < svs.Count && float.TryParse(svs[i].Groups[1].Value, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var _svs) ? _svs : 1f,
                        soundStopVolume = i < svp.Count && float.TryParse(svp[i].Groups[1].Value, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var _svp) ? _svp : 1f,
                        soundIdleFile = i < sif.Count ? sif[i].Groups[1].Value : "",
                        soundIdleVolume = i < siv.Count && float.TryParse(siv[i].Groups[1].Value, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var _siv) ? _siv : 1f,
                        soundIdleInterval = i < sii.Count && float.TryParse(sii[i].Groups[1].Value, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var _sii) ? _sii : 11f,
                        soundIdleGroupRadius = i < sig.Count && float.TryParse(sig[i].Groups[1].Value, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var _sig) ? _sig : 10f,
                        soundAttackFile = i < saf.Count ? saf[i].Groups[1].Value : "",
                        soundAttackVolume = i < sav.Count && float.TryParse(sav[i].Groups[1].Value, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var _sav) ? _sav : 1f,
                        soundAttackOffset = i < sao.Count && float.TryParse(sao[i].Groups[1].Value, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var _sao) ? _sao : 0f,
                        soundDeathFile = i < sdf.Count ? sdf[i].Groups[1].Value : "",
                        soundDeathVolume = i < sdv.Count && float.TryParse(sdv[i].Groups[1].Value, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var _sdv) ? _sdv : 1f,
                        soundDeathOffset = i < sdo.Count && float.TryParse(sdo[i].Groups[1].Value, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var _sdo) ? _sdo : 0f,
                        soundBattleFile = i < sbf.Count ? sbf[i].Groups[1].Value : "",
                        soundBattleVolume = i < sbv.Count && float.TryParse(sbv[i].Groups[1].Value, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var _sbv) ? _sbv : 1f,
                        soundBattleOffset = i < sbo.Count && float.TryParse(sbo[i].Groups[1].Value, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var _sbo) ? _sbo : 0f,
                        deployPoseTime = i < dpt.Count && float.TryParse(dpt[i].Groups[1].Value, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var _dpt) ? _dpt : 1f,
                        attackRepeats = i < arp.Count && int.TryParse(arp[i].Groups[1].Value, out var _arp) ? _arp : 1,
                        deploySpeed = i < dsp.Count && float.TryParse(dsp[i].Groups[1].Value, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var _dsp) ? _dsp : 1f,
                        recoilSpeed = i < rsp.Count && float.TryParse(rsp[i].Groups[1].Value, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var _rsp) ? _rsp : 1f,
                        scale = i < sc.Count && float.TryParse(sc[i].Groups[1].Value, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var _sc) ? _sc : 1f,
                        brightness = i < bri.Count && float.TryParse(bri[i].Groups[1].Value, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var _bri) ? _bri : 1f,
                        desaturate = i < des.Count && float.TryParse(des[i].Groups[1].Value, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var _des) ? _des : 0f,
                        tintR = i < tR.Count && float.TryParse(tR[i].Groups[1].Value, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var _tr) ? _tr : 0f,
                        tintG = i < tG.Count && float.TryParse(tG[i].Groups[1].Value, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var _tg) ? _tg : 0f,
                        tintB = i < tB.Count && float.TryParse(tB[i].Groups[1].Value, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var _tb) ? _tb : 0f,
                        textureFile = i < txf.Count ? txf[i].Groups[1].Value : "",
                        handPropName = i < hpn.Count ? hpn[i].Groups[1].Value : "",
                        handPropGuid = i < hpg.Count ? hpg[i].Groups[1].Value : "",
                        handPropMat = i < hpm.Count ? hpm[i].Groups[1].Value : "",
                        handPropBone = i < hpb.Count ? hpb[i].Groups[1].Value : "",
                        turretBone = i < tbn.Count ? tbn[i].Groups[1].Value : "",
                        turretAxis = i < tax.Count && int.TryParse(tax[i].Groups[1].Value, out var _tax) ? _tax : -1,
                        muzzleBone = i < mzb.Count ? mzb[i].Groups[1].Value : "",
                        muzzleOffset = i < mzo.Count ? mzo[i].Groups[1].Value : "",
                        handPropAngles = i < hpa.Count ? hpa[i].Groups[1].Value : "",
                    });
                    var ne = entries[entries.Count - 1];
                    Quad(ne, ClipRole.Primary, cl, i);        Quad(ne, ClipRole.Move, cmvR, i);     Quad(ne, ClipRole.After, cfaR, i);
                    Quad(ne, ClipRole.Attack, catR, i);       Quad(ne, ClipRole.Combat, ccbR, i);   Quad(ne, ClipRole.PreMove, cpvR, i);
                    Quad(ne, ClipRole.IdleOverride, cidR, i); Quad(ne, ClipRole.IdleAlt, calR, i);  Quad(ne, ClipRole.IdleAlt2, ca2R, i);
                }
                }   // per-model chunk
                Plugin.Log.LogInfo($"[Uni] read {doc.Length} chars; parsed {entries.Count} model(s) via regex [" + string.Join(", ", entries.Select(e => e.resourceName + "->" + e.pawnDescription)) + "]");
                return entries;
        }

        // FIRING-ON-ATTACK: match a firing unit's UnitDefinition text (e.g. "LandUnit_Era6_Common_TowedGunHowitzers …")
        // to one of our injected models by the shared core of its pawnDescription
        // ("Era6_Common_TowedGunHowitzers_01" -> core "Era6_Common_TowedGunHowitzers"). Returns the entry, or null.
        // Match a game NAME to the MOST SPECIFIC entry — the LONGEST `key` that is a substring of `name`, NOT the first
        // in registry order. So a variant entry (pawnDescription "..._Elite") wins over the base it extends, instead of
        // whichever sorts first silently claiming the specialised unit and binding the wrong model. Warns ONCE per name
        // when >1 entry matches, so a nested/ambiguous pawnDescription surfaces in the log instead of mis-binding in
        // silence. Log guard is locked (called from the main pawn hook AND the sim-thread combat hook). Result is
        // IDENTICAL to the old FirstOrDefault when only one entry matches (the common case). Non-capturing key lambdas
        // are cached by the compiler, so no per-call allocation.
        [ProcessLived("diagnostic once-per-name log dedup")] static readonly HashSet<string> _ambigLogged = new HashSet<string>();
        internal static ModelEntry LongestMatch(List<ModelEntry> list, string name, Func<ModelEntry, string> key)
        {
            if (list == null || string.IsNullOrEmpty(name)) return null;
            ModelEntry best = null; int bestLen = -1, count = 0;
            for (int i = 0; i < list.Count; i++)
            {
                var k = key(list[i]);
                if (string.IsNullOrEmpty(k) || name.IndexOf(k, StringComparison.OrdinalIgnoreCase) < 0) continue;
                count++;
                if (k.Length > bestLen) { bestLen = k.Length; best = list[i]; }
            }
            if (count > 1 && best != null)
                lock (_ambigLogged)
                    if (_ambigLogged.Add(name))
                        // `?.` for the same reason as MergeModels' conflict line: LongestMatch is pure and unit-tested,
                        // so it must not require a BepInEx host to be wired (2026-08-23 CI flake).
                        Plugin.Log?.LogWarning($"[Uni] '{name}' matched {count} registry entries by substring — using the most specific ('{key(best)}'). Make nested pawnDescriptions distinct to avoid mis-binding.");
            return best;
        }

        // THE ONE unit→entry matcher. Every per-unit path (repoint, combat/sound, and the movement/deploy/state polls)
        // resolves a unit to its entry through longest-match here, so they never disagree about which entry drives a unit.
        //  1) FULL pawnDescription first (same key the repoint path uses, Inject.cs LongestMatch on pawnDescription): this
        //     distinguishes entries that differ ONLY in the trailing _NN (e.g. Foo_01 vs Foo_02 = two distinct models) —
        //     coreDesc strips _NN, so on its own it collapses them and the winner was registry-order-arbitrary.
        //  2) coreDesc fallback (pawnDescription minus _NN; >4 floor keeps a too-short key from matching everything): a
        //     single entry still covers a unit whose runtime definition name lacks the suffix — the historical behavior.
        // Strictly more precise than the old coreDesc-only match with a safe fallback, so it never regresses a working bind.
        internal static ModelEntry FindEntryForUnitDefinition(string unitDefText)
        {
            // Snapshot the reference: this runs on the SIM thread (combat hook) while the main thread may republish
            // `entries` (LoadRegistry retry). The published list is never mutated after publish, so iterating a
            // snapshot is safe; iterating the field directly was not (review 2026-07-19).
            var snap = entries;
            return LongestMatch(snap, unitDefText, x => x.pawnDescription)
                ?? LongestMatch(snap, unitDefText, x => x.coreDesc.Length > 4 ? x.coreDesc : "");
        }

        // SESSION RE-ARM (review 2026-07-19): AnimationLoad fires per game-session and the manager's collection list is
        // rebuilt — the props axis re-arms on every fire (proven in-game), but the core model axis latched `registered`
        // once per PROCESS: load a second game in the same app run and EnsureRegistered no-ops, leaving our skeletons
        // unregistered and every learned id (skeletonId/animId/descId) stale against the new session's assignments.
        // Called from the AnimationLoad postfix, right before EnsureRegistered re-registers into the fresh manager.
        // A new game session (new game OR save-load) rebuilds the AnimationManager, but AnimationLoad — where the
        // eager re-arm hangs — fires only ONCE PER PROCESS (proven 2026-08-16 by [SessionProbe]). So the re-arm is
        // also requested from the two seams that DO fire per session: Sandbox.Load (save-load only) and
        // PawnManager.Load (EVERY session, incl. a New Game — the seam that closes the new-game gap). Thread-safe
        // flag only; the heavy work (RearmModelRegistration destroys session-1 Unity clones) runs on the main-thread
        // Update tick in ConsumePendingReloadRearm. Multiple triggers per load coalesce into one consume.
        internal static void RequestReloadRearm() => reloadRearmPending = true;

        // Sandbox.Load (save-load): request the district reset. It MUST land before the district presentation hooks
        // bind during the world rebuild, or they bind onto corpse leaves (the Oracle incident) — so the hooks consume
        // the flag themselves on entry (Hooks.cs), and Update consumes it otherwise. It used to run INLINE here,
        // justified as "pure reference-nulling (thread-safe)"; it is not — ResetDistrictSessionState Clear()s
        // trackedDistricts / loadedSelectorByKey / scopedStates / the wonder-template caches, all read (and written)
        // by the main thread's per-frame polls, and this hook may be off the main thread. Clearing a Dictionary
        // under a concurrent TryGetValue is a corruption race, once per save-load. Then request the model re-arm,
        // flagging that districts are handled so the deferred consume won't churn a second reset. A NEW GAME does
        // NOT reach this (no save deserialize) — there the deferred consume resets districts itself.
        internal static void RequestSaveLoadRearm()
        {
            districtResetPending = true;
            districtResetSync = true;
            reloadRearmPending = true;
        }

        // Main thread ONLY (Plugin.Update, and the entry of every district presentation hook). Runs the district reset
        // Sandbox.Load asked for. Idempotent and cheap when nothing is pending — the hooks call it per district build.
        internal static void ConsumePendingDistrictReset()
        {
            if (!districtResetPending) return;
            districtResetPending = false;
            try { DistrictInject.ResetDistrictSessionState(); }
            catch (Exception ex) { Plugin.Log.LogError("[District] deferred session reset: " + ex); }
        }

        // Main thread (Plugin.Update). Runs the deferred full re-arm requested by any per-session seam above.
        internal static void ConsumePendingReloadRearm()
        {
            ConsumePendingDistrictReset();   // before the early return: the district reset must not wait on the model re-arm
            if (!reloadRearmPending) return;
            reloadRearmPending = false;
            bool distDone = districtResetSync; districtResetSync = false;   // Sandbox.Load already reset districts (save-load)? then skip the redundant reset; a New Game needs it done here.
            try { RearmModelRegistration(resetDistricts: !distDone); }
            catch (Exception ex) { Plugin.Log.LogError("[Uni] deferred load re-arm: " + ex); }
        }


        internal sealed class MergeResult
        {
            public readonly List<ModelEntry> Built = new List<ModelEntry>();
            public readonly List<string> Conflicts = new List<string>();   // undeclared clashes (first-loaded kept)
            public readonly List<string> Applied = new List<string>();     // declared overrides applied
            public readonly List<string> Notes = new List<string>();       // e.g. a disabled override that left the owner in place
            public readonly List<string> Disabled = new List<string>();    // every entry the registry switches off, by resourceName: not loaded, and said so (log + haf_load_report.txt)
        }

        // MERGE with explicit conflict detection. A model's identity is its pawnDescription (the physical pawn slot
        // — two skins can't ride one pawn). Policy: a DECLARED override (the pack's `overrides` array names the
        // owning modId + pawn) REPLACES the earlier entry — declared = consensual, logged as an override, not a
        // conflict. An UNdeclared clash stays FIRST-loaded wins, logged LOUD (no silent overrides — the HAF
        // conflict philosophy). `disabled` (the modder's debug switch: "render the original, not my model") is
        // honoured on EVERY path — review finding 2026-08-21: it used to sit on the no-prior-owner branch only, so a
        // disabled DECLARED override still replaced the owner, i.e. the switch died in exactly the case a modder
        // uses it (testing an override against the original). A disabled entry now never enters `built`; when it
        // was a declared override, the prior owner keeps the pawn and the report says so.
        internal static MergeResult MergeModels(List<Pack> packs)
        {
            var r = new MergeResult();
            var ownerMod = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            var ownerIdx = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
            foreach (var pk in packs)
                foreach (var e in pk.models)
                {
                    e.assetDir = pk.assetDir;   // file-based assets (WAV/PNG) resolve pack-relative first
                    string held = null;
                    bool hasOwner = !string.IsNullOrEmpty(e.pawnDescription) && ownerMod.TryGetValue(e.pawnDescription, out held);
                    if (e.disabled)
                    {
                        string where = hasOwner ? $" — '{held}' keeps the pawn" : " (original unit renders)";
                        Plugin.Diag($"[Uni] '{e.resourceName}' -> '{e.pawnDescription}': DISABLED in registry — skipping{where}.");
                        if (hasOwner) r.Notes.Add($"DISABLED: pawn={e.pawnDescription} '{pk.modId}' is disabled; '{held}' keeps the pawn");
                        r.Disabled.Add(e.resourceName);
                        continue;
                    }
                    if (hasOwner)
                    {
                        bool declared = false;
                        foreach (var ov in pk.overrides)
                            if (string.Equals(ov.modId, held, StringComparison.OrdinalIgnoreCase) &&
                                string.Equals(ov.pawn, e.pawnDescription, StringComparison.OrdinalIgnoreCase))
                            { declared = true; break; }
                        if (declared)
                        {
                            r.Built[ownerIdx[e.pawnDescription]] = e;   // replace in place — ownerIdx stays valid
                            ownerMod[e.pawnDescription] = pk.modId;
                            r.Applied.Add($"pawn={e.pawnDescription} '{pk.modId}' replaces '{held}' (declared override)");
                            Plugin.Diag($"[Uni] OVERRIDE: pack '{pk.modId}' replaces '{held}' on pawn '{e.pawnDescription}' (declared).");
                            continue;
                        }
                        r.Conflicts.Add($"pawn={e.pawnDescription} kept={held} dropped={pk.modId}({e.resourceName})");
                        // `?.` — MergeModels is the PURE merge the unit suite covers, and a pure function must not
                        // depend on a BepInEx host being wired. Without the guard this line NREs whenever Plugin.Log
                        // is unset, which on CI made `Undeclared_clash_keeps_first_loaded_and_is_a_conflict` pass or
                        // fail on xunit's scheduling luck (five OTHER test classes seed the log; this one didn't).
                        // The two Diag calls above were already safe — Diag short-circuits on a null config entry.
                        Plugin.Log?.LogWarning($"[Uni] CONFLICT: pack '{pk.modId}' targets pawn '{e.pawnDescription}' already claimed by '{held}' — keeping '{held}' (undeclared; add it to `overrides` if intended).");
                        continue;
                    }
                    if (!string.IsNullOrEmpty(e.pawnDescription)) { ownerMod[e.pawnDescription] = pk.modId; ownerIdx[e.pawnDescription] = r.Built.Count; }
                    r.Built.Add(e);
                }
            return r;
        }

        // Count the models whose baked Flag or Banner tint mask is loaded for the F8 window.
        internal static int FlagMaskModels()
        {
            var list = entries; int n = 0;
            if (list != null) foreach (var e in list) if (e.flagMaskTex != null) n++;
            return n;
        }

        internal static void RearmModelRegistration(bool resetDistricts = true)
        {
            ResetTintTest();   // restore tint bindings and switch off BEFORE the registry discards the backups
            ResetNationFlags();   // the nation layers are clones of this session's layers and the variants sit in its descriptor tables: destroyed and forgotten by hand, in that order
            MarkSubPawnsDirtyAndReverify();   // session-1 sub-pawn components are corpses; the shared scan must refresh (and re-verify the walk once)
            int cleared = SessionState.Reset(SessionScope.Model);   // EVERY [SessionScoped] static collection (the declared registry — Patches/SessionState.cs), incl. the unit->entry cache, every descId-keyed map, the turn/hug/aim states
            Plugin.Diag($"[Session] model re-arm: {cleared} registry-managed collection(s) cleared");
            registered = false;
            lock (InjectionErrorSites) { InjectionErrorSites.Clear(); InjectionErrors = 0; }   // the injection-error ledger is per session (cleared under the same lock the hooks add with)
            poseErrLogged = false;                                   // a recurring error re-logs once per SESSION, not once per process
            anyAnimated = null; anyMuzzle = null; anyFreeze = null; anyRescuable = null;                    // recomputed on the next pawn-add
            cachedEra = -1;   // era is session-scoped (the descriptor maps next to it are registry-cleared above)
            _listenerChecked = false;                                // the AudioListener rode a session-scoped camera
            // DISTRICT runtime state is session-scoped too (the Oracle incident) — reset ONCE, at the end of this method
            // (the canonical call below). Until 2026-08-21 it was also called here, so every re-arm reset districts twice.
            var list = entries;
            if (list != null)
                foreach (var e in list)
                // ONE CORPSE ENTRY CANNOT SKIP THE REST (PR #13 review): Destroy on a half-torn-down session-1 clone
                // can throw mid-loop, and without this seal every entry AFTER it silently kept stale session-1 ids —
                // the mixed state the hook-level seal would then let registration proceed over. Sealed per entry,
                // loud, and the sweep finishes.
                try
                {
                    e.skeletonId = -1; e.animId = -1; e.descId = -1; e.repointed = false; e.lastPoseHookAt = -1f;
                    e.appended.Clear();   // appended fragments belong to the session's addons and descriptor table — cleared with `repointed`   // session-scoped ids re-learn
                    foreach (var b in e.Roles) b.animId = -1;                                   // every clip role's id re-resolves (the table, not a hand-list)
                    e.idleAltNextAt = 0f; e.idleAltStart = -1f; e.idleAltChosenId = -1;   // idle-alt cadence is session-scoped (Time.time resets)
                    e.stateLastPos.Clear(); e.stateMoving.Clear(); e.stateStoppedAt.Clear(); e.stateMoveStartedAt.Clear();
                    e.stateCombat.Clear(); e.stateCombatChangedAt.Clear();
                    lock (e.stateSamples) e.stateSamples.Clear();
                    lock (e.activeFires) e.activeFires.Clear();
                    // ...and its SIM-THREAD twin, which this sweep used to walk straight past (review 2026-08-22).
                    // fireGuidQueue is a ConcurrentQueue, and on net471 that type has no Clear(), so the session-state
                    // rule — which policed "types with a Clear()" — could not see it and nobody noticed the omission.
                    // A strike enqueued in the last frame of one session then survived into the next, where unit GUIDs
                    // restart from zero: the wrong unit's pawns get armed with a recoil clip. Drain, don't reassign:
                    // the sim thread may hold a reference and Hk_ArtilleryStrike enqueues without a lock.
                    while (e.fireGuidQueue.TryDequeue(out long _)) { }                              // session-1 fire windows (positions + Time.time) are meaningless in the new session
                    // Retexture/isolation state is session-scoped too: the isolated layer is a clone of a SESSION-1
                    // output layer and the adjusted atlas was dumped from it — handing either to the new session's
                    // content manager re-injects dead objects. Cheap to re-derive; destroy the texture we created.
                    // DESTROY the Instantiate'd layer CLONES we made (isolatedLayer/handPropLayer): they're runtime clones
                    // the game doesn't track, so nulling alone leaked a native layer object per retexture/prop entry per
                    // reload. The session-1 objects they were cloned from + injected into are torn down by now, so nothing
                    // live references them (the `&& iso` fake-null guard also covers the case teardown already got them).
                    // hostOutputLayer may alias isolatedLayer (same clone, destroyed once); propAtlasTex is a game-owned
                    // bundle asset — only null those two.
                    if (e.isolatedLayer is UnityEngine.Object iso && iso) UnityEngine.Object.Destroy(iso);
                    if (e.handPropLayer is UnityEngine.Object hpl && hpl) UnityEngine.Object.Destroy(hpl);
                    e.isolatedLayer = null; e.hostOutputLayer = null; e.handPropLayer = null; e.propAtlasTex = null;
                    // ONLY destroy a texture WE created (PNG skin / adjusted atlas). A raw bundle atlas (LoadAtlas)
                    // is a shared game asset — Destroying it makes AssetDatabase.LoadAsset return NULL on the next
                    // save-reload, so the model loses its skin and falls back to the donor look (organ gun turned red).
                    if (e.tex != null) { if (e.texOwned) { try { UnityEngine.Object.Destroy(e.tex); } catch { } } e.tex = null; e.texOwned = false; }
                    e.flagMaskTex = null; e.flagMaskTried = false;   // the flag mask is a bundle asset: dropped, never destroyed; loaded again with the next session's atlas
                    UniversalInject.DropPages(e);   // full-size pictures: the layer clones destroyed, the textures dropped
                    // Per-instance state keyed by session-scoped ids (unit GUIDs / sub-pawn instance ids): a new game
                    // can REUSE those ids, so stale entries would feed the first poll wrong moving/deploy decisions,
                    // and the maps otherwise only ever grow. The AudioSources rode session-1 pawn objects (destroyed
                    // with them) — dropping the references is enough.
                    e.deployProgress.Clear(); e.deployLastPos.Clear();
                    e.customSources.Clear(); e.loopHoldUntil.Clear(); e.engineLastPos.Clear(); e.engineMoving.Clear(); e.engineEmitterGuids.Clear(); e.engineLoudSince.Clear(); e.enginePlayingIds.Clear();
                    e.idleNextAt.Clear(); e.attackSoundNextAt.Clear();   // were UNBOUNDED across reloads (never cleared) — session-scoped sub-pawn ids / attacker hashcodes
                }
                catch (Exception ex) { Plugin.Log?.LogError($"[Session] re-arm: entry '{e.resourceName}' reset FAILED — later entries still reset, but this one may keep stale session-1 ids: {ex}"); }
            deployMoveState = null;                                  // diagnostic map, unit GUIDs are session-scoped
            // DISTRICT axis session state (same bug class): the FxManager and each entry's tiles/private clone were
            // captured from session-1 presentation objects — reusing them in a second game points at torn-down GPU
            // state. ONE canonical reset (a hand-rolled copy here had already drifted: it missed the texture bindings
            // and cached bind slots) — DistrictApplyEntries re-derives per district instance as the new session loads.
            if (resetDistricts) DistrictInject.ResetDistrictSessionState();
        }

    }
}
