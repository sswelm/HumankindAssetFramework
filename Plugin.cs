using System.Collections.Generic;
using System.Linq;
using BepInEx;
using BepInEx.Configuration;
using BepInEx.Logging;
using HarmonyLib;
using UnityEngine;

namespace HumankindAssetFramework
{
    // First BepInEx mod: prove we can (1) load, (2) hook the game, (3) read the live registry
    // AND the configured target mod's own assets — with a config file + an in-game feedback window.
    [BepInPlugin(GUID, "Humankind Asset Framework", "0.1.0")]
    public class Plugin : BaseUnityPlugin
    {
        // Neutral framework identity (2026-07-19; pre-adoption, so no compat shim needed — the old
        // community.humankind.encaccessproof cfg was copied to the new name once, by hand, on this machine).
        public const string GUID = "community.humankind.haf";

        internal static ManualLogSource Log;

        // BUILD IDENTITY (2026-08-23). Every output that a drill is read from names the build that produced it.
        // The trigger: an in-game F8 smoke PASS and a 43-test bake suite PASS were both taken as verification of
        // two fixes that were not in the deployed DLL at all — it was the previous day's build. Nothing on screen,
        // in the log, or in either report said which build was talking, so a green run proved something about code
        // nobody was looking at. The stamp is compiled in (see the csproj's HafBuildStamp), so it describes THIS
        // CODE and cannot be reset by a copy or a backup restore; the file's own timestamp is only the fallback,
        // and says so, because a file time answers "when was this copied", not "what is in it".
        [ProcessLived("immutable build identity")] static string buildStamp;
        internal static string BuildStamp => buildStamp ?? (buildStamp = ReadBuildStamp());
        internal static string VersionLine => "HAF " + PluginVersion + " (built " + BuildStamp + ")";
        public const string PluginVersion = "0.1.0";

        static string ReadBuildStamp()
        {
            try
            {
                var asm = typeof(Plugin).Assembly;
                foreach (var a in asm.GetCustomAttributes(typeof(System.Reflection.AssemblyMetadataAttribute), false))
                    if (a is System.Reflection.AssemblyMetadataAttribute m &&
                        string.Equals(m.Key, "HafBuildStamp", System.StringComparison.Ordinal)) return m.Value;
                var loc = asm.Location;
                if (!string.IsNullOrEmpty(loc) && System.IO.File.Exists(loc))
                    return System.IO.File.GetLastWriteTimeUtc(loc).ToString("yyyy-MM-dd HH:mm", System.Globalization.CultureInfo.InvariantCulture) + " UTC (file time — no build stamp)";
            }
            catch { }
            return "unknown";
        }
        internal static ConfigEntry<bool>   VerboseLog;      // gate the chatty per-model/per-pawn bring-up logs; OFF = a quiet load (summaries + warnings/errors only)
        internal static ConfigEntry<bool>   SmokeOnLoad;     // run the load-tier smoke test once, on the first frame after the loading screen hides

        // Gated diagnostic log: per-model/per-pawn bring-up detail that's a useful trace when investigating but noise in a
        // normal run. OFF by default -> quiet. Summaries ("loaded N models"), warnings and errors stay on Log directly.
        internal static void Diag(string msg) { if (VerboseLog != null && VerboseLog.Value) Log?.LogInfo(msg); }

        // ---- LOGGING HYGIENE (2026-08-19 logging audit) ----
        // LOG-ONCE, systematized: the codebase had grown 16 hand-rolled `static bool xLogged` guards, and the
        // pattern's failure mode is forgetting one (the corrupt-source error spammed dozens of Console lines the
        // day it shipped). One keyed gate replaces them: Once(key) is true exactly once per process per key.
        [ProcessLived("once-per-process log keys")] static readonly System.Collections.Generic.HashSet<string> onceKeys = new System.Collections.Generic.HashSet<string>();
        internal static bool Once(string key) { lock (onceKeys) return onceKeys.Add(key); }
        internal static void DiagOnce(string key, string msg) { if (Once(key)) Diag(msg); }
        internal static void LogOnceInfo(string key, string msg) { if (Once(key)) Log?.LogInfo(msg); }
        internal static void LogOnceWarning(string key, string msg) { if (Once(key)) Log?.LogWarning(msg); }
        // INVARIANT FORMATTING, by policy: C# string interpolation formats with the CURRENT culture at the call
        // site, so a wrapper cannot retro-fix `$"…{someFloat}…"` (the combatZ line printed "-0,13" on a Dutch
        // locale). POLICY: any log line or file that interpolates a float/double/Vector uses Inv($"…") — it
        // formats the whole interpolation invariantly. Files HAF machine-reads are already invariant (verified
        // in the audit: config parses all pass InvariantCulture; the report writers emit ints or pre-formatted
        // strings). Console lines migrate opportunistically as they're touched.
        internal static string Inv(System.FormattableString f) => System.FormattableString.Invariant(f);

        // INVARIANT READING, by policy — the mirror of Inv() above, and the reason it exists (2026-08-23 review).
        // `float x = 0.17f; float.TryParse(cfg, …, out x);` READS as "0.17 unless the config overrides it" and MEANS
        // "0 unless the config parses": `out` is definitely-assigned, so a failed parse writes 0 over the initializer
        // and the default is dead code. Four sites had the shape; two were live (the footprint flat height, which
        // then handed 0 to a consumer whose own setter clamps to [0.02, 1] — a value the rest of the system calls
        // illegal), one was rescued by a range check on the next line, one was harmless only because its fallback
        // happened to equal 0. Nothing catches it: it is silent, it is a plausible number, and it survives every
        // guard HAF has because nothing throws.
        // POLICY: config text becomes a number ONLY through here. The fallback is a return value, never an out-param.
        // Pure and unit-tested (CfgParseTests) — the ConfigEntry overload is the one line that isn't.
        internal static float ParseFloat(string text, float fallback)
        {
            return float.TryParse(text, System.Globalization.NumberStyles.Float,
                                  System.Globalization.CultureInfo.InvariantCulture, out float v) ? v : fallback;
        }
        // Null-safe read of a string-typed config entry. Null entry (pre-Bind, or a [Debug] key that never bound) and
        // unparseable text are the SAME answer — the caller's default — because to a reader they are the same event.
        internal static float CfgFloat(ConfigEntry<string> e, float fallback) => ParseFloat(e?.Value, fallback);
        // Same null-safety for the typed bools. BepInEx has already done the parsing by the time we read .Value, so
        // the only question left here is "was this entry ever bound?" — and the answer must be the caller's default,
        // not `false`, because two of these five default to TRUE and a null-coalesce to false would silently invert
        // them during the window before Bind runs.
        internal static bool CfgBool(ConfigEntry<bool> e, bool fallback) => e?.Value ?? fallback;

        internal static ConfigEntry<string> AssetNameFilter; // [Debug] substring filter for the ENCProof scan dumps (Prober.RunScan)
        internal static ConfigEntry<KeyCode> ToggleKey;      // open/close the feedback window (Shift+ToggleKey = dump GPU mesh-buffer usage)
        internal static ConfigEntry<bool>   UniversalInjectOn; // registry-driven universal injector (Model Factory)
        // (UnitMeshDensityBoost removed 2026-09-05, the day it was built: the pawn compute shader's 64-primitive
        // sub-particle stride is compiled in — a raised output-layer PPC re-encodes correctly, the descriptor
        // snapshot follows, and the pawn still shreds. The 255x64=16,320-quad ceiling is per FRAGMENT; the way
        // past it is multiple meshes/fragments per unit, not a bigger stride.)
        internal static ConfigEntry<bool>   GhostHunt;        // [Debug] the 2026-08-03 ghost-rotor investigation tools (descriptor zeroing, slice crush, haf_ghostbisect.txt): they write to SHARED donor data, so off unless hunting
        internal static ConfigEntry<string> DumpPawnRig;      // CATERPILLAR investigation: pawn-name substring (e.g. "MediumTanks"); when that VANILLA addon loads, dump its skeleton bone tables + clip fields once (how do vanilla tank treads roll?). "" = off.
        internal static ConfigEntry<int>    RespawnDelayFrames; // frames to wait after a borrowed-rotor unit renders before re-spawning it (first-instance rotor fix)
        internal static ConfigEntry<string> SkinRoughness;      // neutral _RoughnessMap value painted on injected-model materials (0..1); live-tunable from the F8 window (angle-dependent sky-sheen fix)
        internal static ConfigEntry<bool>   PersistCameraView;  // keep the map position, zoom and (with FreeCameraRotation) heading of each save in a HAF side-file and open the save there (the game opens every load on the capital)
        internal static ConfigEntry<bool>   FreeCameraRotation; // the map camera turns all the way round with the game's rotate keys and stays there (Patches/CameraFreeRotate.cs); on by default, false = the game's own 30 degree turn that springs back
        internal static ConfigEntry<bool>   TurnYieldIconsWithMap; // with FreeCameraRotation on: the map's tile yield icons turn with the map and stay upright on the screen (Patches/CameraIconTurn.cs); on by default
        internal static ConfigEntry<KeyCode> CameraFaceNorthKey; // with FreeCameraRotation on: an optional second key that turns the map camera back to north (None by default: the game has its own)
        internal static ConfigEntry<bool>   PersistUnitFacing;  // persist each army's on-screen facing to a HAF side-file on save and restore it on load (the standard save has no facing field)
        // --- EXPERIMENTAL: district visual repoint (the second injection axis; see docs/District-Visuals.md) ---
        internal static ConfigEntry<bool>   DistrictRepointOn;   // master enable for the district-visual repoint hook
        internal static ConfigEntry<string> DistrictName;        // which district's on-map visual to replace (ConstructibleDefinitionName), e.g. Villages_StoneQuarry
        internal static ConfigEntry<string> DistrictAffinity;    // ZERO-BAKE proof: swap the district's visualAffinity to another vanilla one (renders an existing building; no custom asset needed)
        internal static ConfigEntry<string> DistrictEvolverGuid; // CUSTOM MODEL: an FxEvolverMaterial GUID (our baked quarry) as 4 ints "a,b,c,d"; SetChannel points the district's mesh channel at it
        internal static ConfigEntry<string> DistrictFxMeshGuid;  // MESH-SWAP: our baked FxMesh GUID; keep the district's own working material, swap only its mesh to ours (best render odds)
        internal static ConfigEntry<int>    DistrictBufferHeadroom; // extra vertices to add to the big (Visual) GPU mesh buffer at init, so custom district meshes fit even in a full late-game city. 0 = off (leave the buffer as the game sizes it).
        internal static ConfigEntry<int>    DistrictMeshDensityBoost; // multiplier on the private layer's PrimitivePerParticleCount — raises the per-mesh 255-sub-particle render ceiling so high-poly composed districts (grove pizzas) draw fully. 0/1 = vanilla.
        internal static ConfigEntry<int>    TerrainHexagonBufferMultiplier; // [Terrain] EXPERIMENTAL: multiply the terrain renderer's VisibleHexagonsBufferSize/DrawCommandBufferSize (the suspected ~21k-tile render ceiling; 65,535 = 21,845 tiles x 3 parts). 0/1 = vanilla; the probe log line prints the shipped values either way.
        internal static ConfigEntry<string> DistrictGroundMaterial; // force a GroundMaterialDefinition (grass field) under custom districts — the terrain paint a wonder's affinity lacks. Blank = off. DistrictDebug logs the valid names.
        internal static ConfigEntry<string> DistrictHexSculpt; // force a HexagonSculptingDefinition (raised platform + strategic footprint) under custom wonders. Blank = off. Per-entry field overrides.
        internal static ConfigEntry<bool>   DistrictIsolate;         // scope the mesh-swap to only the target district's own tile (private per-instance leaf) instead of the shared-global swap
        internal static ConfigEntry<bool>   DistrictDebug;           // investigation diagnostics ([District] saw / [DistrictMat] / [DistrictSub] dumps) — off in normal play, they reflect on every district update
        internal static ConfigEntry<string> WonderNativeRows;        // wonder cell fill: fill empty cells in the ArtificialWonder repo database, "WonderName=a,b,c,d;..." (FxEvolverMaterial guid)
        internal static ConfigEntry<string> DistrictMainRows;        // shared-cell district path (alternative to DistrictSelectorTile): fill */District/Main.Level1+2 cells for an affinity -> our baked CityMapSelector, "AffinityName=a,b,c,d;..."
        internal static ConfigEntry<string> DistrictSelectorTile;    // SCOPED dedicated-visual: put our baked selector on ONLY the named district's tile (keeps shared affinity + fallback), "ConstructibleDefinitionName=a,b,c,d;..."
        internal static ConfigEntry<string> DistrictFootprint;       // RUNTIME footprint choice: graft a chosen donor selector's DECALS onto the scoped district (building stays ours), "ConstructibleDefinitionName=a,b,c,d;..." (donor = any */District/Main selector GUID)
        internal static ConfigEntry<string> DistrictFootprintDrop;   // comma-separated decal NAME substrings to DROP from the grafted footprint (the rock/rubble "surface texture" layers); blank = keep ALL donor decals
        internal static ConfigEntry<string> DistrictFootprintMask;   // EXPERIMENTAL: path to a PNG silhouette mask -> a UNIQUE strategic footprint matching the district's own layout (injected into a private clone of the SchematicView mask atlas)
        internal static ConfigEntry<string> DistrictFootprintMaskSize; // tuning: world size (units) of the injected silhouette footprint decal; default 3.0
        internal static ConfigEntry<string> DistrictFootprintMaskRotation; // tuning: rotate the footprint decal N degrees clockwise; default 0
        // TYPED bool, not "true"-as-a-string (2026-08-23). These five were ConfigEntry<string> compared with
        // `== "true"` at seven sites, which silently answers FALSE to every value that is not exactly that token:
        // blank, `True`, `1`, `yes`, a stray space. Same failure family as the dead-default parse — a wrong answer
        // that throws nothing. As ConfigEntry<bool>, BepInEx parses the file itself and a junk value is a WARNING
        // in the log plus the declared default, instead of a silent false. Existing cfgs keep working: the values
        // already on disk are the tokens `true`/`false`, which is exactly what the bool converter accepts.
        internal static ConfigEntry<bool> DistrictFootprintMaskCut;        // cut the footprint to the PNG's shape (may render faint via SchematicView); default false = solid block (skip mask)
        internal static ConfigEntry<bool> DistrictFootprintMesh;           // keep the district's own 3D BUILDING MESH rendering at strategic zoom (RenderFeatureSelector.SelectionFlags0=0 -> AlwaysEnabled) so the footprint IS the real geometry, not a flat decal
        internal static ConfigEntry<bool> DistrictFootprintMeshBW;         // when the persistent mesh footprint is on the STRATEGIC map (zoomed out), bind a GREYSCALE copy of its albedo so the reactor reads black-and-white; full colour up close. Needs DistrictFootprintMesh=true
        internal static ConfigEntry<bool> DistrictFootprintMeshFlat;       // SQUASH the persistent mesh flat (size.y -> ~0) while on the strategic map, so the footprint reads as a FLAT reactor-shaped sheet instead of a 3D model; full height up close. Needs DistrictFootprintMesh=true
        internal static ConfigEntry<bool> DistrictFootprintMeshHideDecal;  // default true = when the mesh footprint is on, DROP the template's baked footprint DECAL item(s) (the inherited donor outline that shows beneath the mesh). Needs DistrictFootprintMesh=true
        internal static ConfigEntry<string> DistrictFootprintMeshFlatHeight; // flatten HEIGHT (size.y multiplier) on the strategic map: ~0.02 = paper-flat (edges can drown in rising terrain), up toward 1 = full 3D. Tune in the F8 window until it reads flat yet clears the ground
        // --- EXPERIMENTAL: generic GPU mesh-buffer overrides (units, districts, any content layer) ---
        internal static ConfigEntry<bool>   LoadOnFirstUse;      // store a model's meshes in the pawn layer when its unit first appears (LazyMeshes)
        internal static ConfigEntry<string> BufferOverrides;     // per-layer overrides "<layerName>:verts=+N,idx=+N,meshes=+N,maxtris=N;..." applied at layer creation (BufferRules)
        internal static ConfigEntry<int>    SkeletonBoneBudget;  // shared per-frame animated-bone pool size (vanilla 65,535; high-bone customs overflow it -> spike plague)
        internal static ConfigEntry<string> SilenceAudioEvents;  // comma-separated Wwise event-name SUBSTRINGS to drop at AudioManager.PostEvent (test/POC for era-audio) — "" = silence nothing
        // --- EXPERIMENTAL: pawn prop/attachment axis (custom weapons & gear; see the sling experiment) ---
        internal static ConfigEntry<bool>   PropRegisterOn;      // register our baked MeshCollections with the AnimationManager (the fragment render gate)
        internal static ConfigEntry<string> PropCollectionGuids; // semicolon-separated "a,b,c,d" GUIDs of MeshCollection/Skeleton assets to register
        internal static ConfigEntry<string> PropCollectionNames; // semicolon-separated asset NAMES (same order as the GUIDs) — fallback loader when the Amplitude catalog misses the GUID

        internal static ConfigEntry<string> ProjectileOverrides;  // EXPERIMENTAL projectile axis: "<pawnDefGuid>=<projectileGuid>;..." — point a unit's fired projectile at our baked ProjectileAsset (the kamikaze drone)

        internal static ConfigEntry<bool>   FormationOverrideOn;  // FORMATION axis: haf_formations.json (Formation Override window) — inject custom formations + repoint units (pawn count per unit)
        internal static ConfigEntry<bool>   FormationReinstantiateOn; // FORMATION axis: after apply, re-instantiate already-spawned units of a repointed type so they reach the new pawn count (fixes the load-race undercount)
        internal static ConfigEntry<bool>   TechRequireAllOn;     // TECHNOLOGIES: haf_tech_requires_all.json (Tech Requires All window) — listed technologies unlock only when ALL their prerequisites are completed
        internal static ConfigEntry<string> TechRequireAllMark;    // TECHNOLOGIES: the tech screen's mark in front of a listed technology's title (display only)
        internal static ConfigEntry<string> TechRequireAllTooltip; // TECHNOLOGIES: the line added to a listed technology's tooltip when it has two prerequisites, {0} and {1} (display only)
        internal static ConfigEntry<bool>   NavalStealthOn;       // STEALTH: haf_naval_stealth.json - a naval and an air detection value that wear hidden ships and aircraft down (Patches/NavalStealthPatch.cs)
        internal static ConfigEntry<string> NavalStealthPinText;   // STEALTH: how the Intelligence screen's round pin shows the naval and air values under the game's own, {0}, {1} and {2} (display only)
        internal static ConfigEntry<string> NavalStealthLabelText; // STEALTH: the same for the pin's popup and the selected territory's line (display only)
        internal static ConfigEntry<bool>   YieldIconsOn;         // YIELD ICONS: haf_yield_icons.json (the F8 window's Yield icons dialog) - restyle the map's tile yield icons
        internal static ConfigEntry<string> TechRequireAllTooltipMany; // TECHNOLOGIES: the same line for three or more prerequisites, {0} = all but the last, {1} = the last (display only)
        internal static ConfigEntry<bool>   TechLinkElbows;       // TECHNOLOGIES: a tech screen link between cards that are close together keeps its elbow (vanilla: a straight line from centre to centre); display only
        internal static ConfigEntry<bool>   TechCardImageOffsets; // TECHNOLOGIES: haf_tech_card_art.json (the Tech Tree window's Offset row) - the image of a tech screen card is moved by its technology's offset; display only

        private bool show;
        private bool cameraSettingWriteFailed;
        private Rect winRect = new Rect(60, 60, 520, 420);
        // True while the cursor is over the (open) F8 window, in GUI coordinates — read by Hk_MouseCoverExtend so the
        // game treats our window like one of its own (map input suppressed under it). Written every OnGUI event.
        internal static bool WindowHovered;
        private Vector2 scroll;
        // THE UNIT TABLE (2026-11-19): a second window, opened by the "Units" button. Its rows are read when it opens and
        // on Refresh - never per frame (the reads are reflection).
        private bool showUnits;
        private Rect unitsRect = new Rect(60, 60, 1340, 600);   // wide enough for every column (1,188 px of columns + margins, scroll bar and frame): no sideways scroll bar at the first size
        private bool unitsResizing; private Vector2 unitsResizeGrab;   // dragging the corner grip: where in the grip the mouse took hold
        private Vector2 unitsScroll;
        private List<UnitRow> unitRows = new List<UnitRow>();
        private int unitsSortColumn; private bool unitsSortDescending;
        private GUIStyle unitsSummaryStyle;
        [ProcessLived("literal column widths")] private static readonly int[] UnitColumnWidths = { 190, 78, 92, 56, 118, 70, 70, 50, 92, 44, 210, 118 };
        private string atlasFilter = "";   // Dump Atlases: only layers whose name contains this (blank = all)
        private string previewEvent = "";  // F8 audition: Wwise event name to post via Play Event

        // THE hook list. Every [HarmonyPatch] class the plugin applies, and the one place a new one must be added: a
        // class left out is never patched and nothing says so (patched/total counts what was attempted). Pinned by
        // Tests/HookListTests.cs against the assembly's [HarmonyPatch] classes (2026-10-12) - the last hand-list the
        // general review found with no gate at any tier.
        [ProcessLived("the Harmony hook list: fixed at compile time, read once in Awake")] internal static readonly System.Type[] Hooks = {
                typeof(UniRegisterHook), typeof(UniRepointHook), typeof(UniPawnPoseHook),
                typeof(Hk_ArtilleryStrike),   // firing-on-attack: bombard -> play the model's clip once (docs/Firing-On-Attack.md)
                typeof(Hk_PawnRangedFight),   // state-driven ATTACK: every pawn ranged shot arms the attack-clip window (per-pawn, main thread)
                typeof(Hk_PawnMeleeFight),    // state-driven MELEE ATTACK: close-combat pawns (the Abomination animal) arm the attack-clip window (2026-07-22)
                typeof(Hk_SilenceAudio),      // silenceDonorAudio: drop the borrowed donor's Wwise posts (idle growl + combat maul) on opted-in pawns (2026-07-23)
                typeof(Hk_EarlyAttackSound),  // early attack roar: UnitActionFaceEnemy.StartUnitAction -> TryEarlyAttackSound, the earliest "our unit commits to the strike" seam (2026-07-21)
                typeof(Hk_PawnDeath),         // death cue: one-shot as a pawn of ours starts dying (2026-07-23)
                typeof(Hk_SilenceVfx),        // donor VFX suppression: drop misplaced donor muzzle flashes, sounds untouched (2026-07-24)
                typeof(Hk_FireProjStash),     // muzzle offset stash: bracket AlterationFireProjectile.StartEvent so the bone redirect can pre-compensate the donor's barrel offset (2026-07-24)
                typeof(Hk_BattleStarted),     // battle-start war cry: sim-thread match -> main-thread camera-anchored one-shot (2026-07-23)
                typeof(Hk_AudioTrace),        // diagnostic: live-trace Wwise PostEvent (gated behind the F8 Audio Trace toggle)
                typeof(Hk_SilenceEvents),     // silence-by-event-name: drop any Wwise post whose name matches Audio/SilenceAudioEvents (POC for era-audio; no-op when empty)
                typeof(Hk_DistrictRepoint),   // EXPERIMENTAL: replace one district's on-map visual (docs/District-Visuals.md)
                typeof(Hk_DistrictBufferHeadroom), // EXPERIMENTAL: enlarge the shared 'Visual' mesh buffer so custom district meshes fit (opt-in)
                typeof(Hk_MeshDropWatch),          // a mesh a GPU layer REFUSES to store is named, with the fill and the remedy; the budget readout and the capacity check carry the count (2026-10-31)
                typeof(Hk_LazyMeshes),             // [Buffers] LoadOnFirstUse: number a held skeleton without storing its meshes; inert while the setting is off (2027-01-01)
                typeof(Hk_LazyMeshUpload),         // ...and say in the log what the upload after a first use cost (2027-01-01)
                typeof(Hk_LazyMeshLayerGone),      // ...and let the models seen in a game wait again when that game is left (2027-01-01)
                typeof(Hk_TerrainHexagonHeadroom), // EXPERIMENTAL: probe + multiply the terrain visible-hexagon/draw-command buffer sizes (the ~21k-tile ceiling lead)
                typeof(Hk_DistrictGroundMaterial), // EXPERIMENTAL: force a ground material (grass field) under a custom district
                typeof(Hk_GroundApplyProbe),       // DIAGNOSTIC: log the ground index each district resolves (find the Industry "deadzone")
                typeof(Hk_DistrictHexSculpt),      // EXPERIMENTAL: force hexagon sculpting (raised platform + strategic footprint) under a custom wonder
                typeof(Hk_AnimatedBonePoolHeadroom), // enlarge the shared per-frame animated-bone pool (65,535 vanilla) — the spike-plague fix
                typeof(Hk_PropRegister),           // EXPERIMENTAL: register our prop MeshCollections at AnimationLoad, before pawn resolution (opt-in)
                typeof(Hk_ProjectileOverride),     // EXPERIMENTAL: re-point a unit's Projectile at our baked ProjectileAsset (kamikaze drone) at AnimationLoad (opt-in)
                typeof(Hk_MuzzleRelocate),         // muzzleBone: redirect the muzzle-flash bone lookup (donor weapon socket missing on our renamed rig) to OUR bone (2026-07-24)
                typeof(Hk_FormationPrefabExtend),  // FORMATION axis: grow Formation3DPrefab's dummy pool before the pool clones it, so >9-pawn custom formations fit (2026-07-27)
                typeof(Hk_FormationInstanceExtend),// FORMATION axis: top up a live pooled Formation3D when its definition outgrows it (belt-and-braces for the prefab surgery) (2026-07-27)
                typeof(Hk_FormationSpawnDiag),     // FORMATION axis TEMP diagnostic: log dummies/pawns/health at InstantiatePawns for >9-dummy formations (2026-07-27)
                typeof(Hk_FormationPawnScale),     // FORMATION axis: per-model Scale from the registry link (pawn root localScale -> GPU TRS) (2026-07-28)
                typeof(Hk_SandboxSave), typeof(Hk_SandboxLoad),  // FACING PERSIST: capture each army's FormationAngle on save, restore on load (the standard save has no facing) (2026-08-01)
                typeof(Hk_CameraStartupFocus), typeof(Hk_CameraGameStarted), typeof(Hk_CameraSaveDescriptor), typeof(Hk_CameraSequenceStart),  // CAMERA PERSIST: reopen each save on its saved map position and zoom
                typeof(Hk_CameraMatrixBound), typeof(Hk_CameraMatrixBoundPlain), typeof(Hk_IconPassFetched),  // ICON TURN: the tile yield icons turn with a turned map (CameraIconTurn.cs, 2026-12-29)
                typeof(Hk_ArtilleryAimPrep),  // BATTLE TURN: arm the strike's aim overrides + ONE shared release clock before flip/teleport/schedules — keeps anim, sound, smoke, shell in lockstep (2026-08-05)
                typeof(Hk_ArtilleryLaunchPose), // BATTLE TURN: re-capture + re-aim the shell's spawn pose at FIRE time (vanilla captures it pre-pivot; the transform never turns with the eased model) (2026-08-05)
                typeof(Hk_StrikeShellLend),   // MAP BOMBARD: a unit whose pawn definition has no second shell bombards with its normal one (vanilla launches a null shell and then throws every frame) (2027-01-01)
                typeof(Hk_ArtilleryHold),     // BATTLE TURN (verified): MAP BOMBARD — add the striker's remaining turn-ease time to the artillery launch/hit schedules (2026-08-05, docs/Turn-Ease.md)
                typeof(Hk_BombardAnimHold),   // BATTLE TURN (verified): defer the bombard's TeleportToSimpleAttack so the donor muzzle flash + shot SOUND also wait for the turn (2026-08-05)
                typeof(Hk_BattleHullAim),     // BATTLE TURN: arm the aim override for OUR turretless land/ship models when a battle volley is choreographed — vanilla never hull-aims vehicles (2026-08-06)
                typeof(Hk_BattleHoldFire),    // BATTLE TURN experimental (hold=1): hold a BATTLE ranged attack until the turn completes (rotation FSM OR the hull-aim alignment) (2026-08-05)
                typeof(Hk_BattleAttackGate),  // BATTLE TURN experimental (hold=1): dynamic gate on the attack FSM's delay step for battle volleys (2026-08-05)
                typeof(Hk_BattleTurnProbe),   // BATTLE TURN forensics (diag=1): log RotationFSM turn starts (2026-08-05)
                typeof(Hk_BattleTurnStep),    // BATTLE TURN forensics (diag=1): log StepTurning route (animated vs unanimated) + start/end angles (2026-08-05)
                typeof(Hk_PivotMoveHold),     // PIVOT IN PLACE: defer a pawn's vanilla move start while its eased yaw turns to the new facing (2026-08-22, docs/Turn-Ease.md)
                typeof(Hk_MouseCoverExtend),  // F8 window click-through fix: hovering our window counts as the game's own mouse-covered (map stops panning under it) (2026-08-17)
                typeof(Hk_TechRequireAllCheck),  // TECHNOLOGIES: a listed technology stays locked until ALL its prerequisites are completed (vanilla: any one) (2026-11-20)
                typeof(Hk_TechRequireAllQueue),  // TECHNOLOGIES: queueing a locked technology puts EVERY missing prerequisite of a listed one in front (vanilla: one chain) (2026-11-20)
                typeof(Hk_TechRequireAllRemove), // TECHNOLOGIES: the game's removal cascade survives a technology queued behind two prerequisites; NOT gated on the list, the constraints are in the save (2026-11-20)
                typeof(Hk_TechRequireAllMark),   // TECHNOLOGIES: the tech screen marks a listed technology and its tooltip names the prerequisites it waits for; display only, main thread (2026-11-21)
                typeof(Hk_TechLinkRoute),        // TECHNOLOGIES: a tech screen link between cards that are close together keeps its elbow or runs upright (vanilla: one straight line from centre to centre); display only, main thread (2026-12-12)
                typeof(Hk_TechLinkViewport),     // TECHNOLOGIES: keep a rerouted link visible when it crosses the viewport, including links to the left
                typeof(Hk_TechLinkUnbind),       // TECHNOLOGIES: an unbound link's kept extent goes with its path (2026-12-12)
                typeof(Hk_TechCardArt),          // TECHNOLOGIES: the image of a tech screen card stands where the Tech Tree window put it (haf_tech_card_art.json); display only, main thread (2026-12-20)
                typeof(Hk_YieldClusterRecode),   // YIELD ICONS: small amounts as that many icons - a recoded copy of the packed tile yields goes to the GPU; the game's own array is never written (2026-12-10)
                typeof(Hk_NavalStealthRule),     // STEALTH: a hidden army loses stealth to the regular detection, the naval one, the air one or the highest of those that find its units (haf_naval_stealth.json); inert without the file (2026-12-29)
                typeof(Hk_NavalStealthAirStrike), // STEALTH: a strike by hidden aircraft is seen when hostile air detection at the target finds them, and it costs them that much stealth; inert without the file (2026-12-31)
                typeof(Hk_NavalStealthStrikeReport), // STEALTH: the report of a strike that nobody found is anonymous also when anti-air or a patrol fired at it (the game then names the striker); inert without the file (2026-12-31)
                typeof(Hk_NavalStealthLandShown), // STEALTH: the land value the game copies for its screens, and the empire it names, count the NUMBER of units ("unitQuantity" in the file; the game counts the best unit alone); inert while that is 0 (2026-12-30)
                typeof(Hk_NavalStealthTable),    // STEALTH: every empire's naval and air detection per territory, computed on the simulation thread in front of the game's copy for the Intelligence screen; and the check of the file's names (2026-12-29)
                typeof(Hk_NavalStealthPin),      // STEALTH: the Intelligence screen's pin shows the naval and air values under the regular one; display only, main thread (2026-12-29)
                typeof(Hk_NavalStealthPopupAsk), // STEALTH: remembers which territory the pin's popup asked about (the game clears the request before it fills the popup); display only, main thread (2026-12-30)
                typeof(Hk_NavalStealthLabels),   // STEALTH: the same in the pin's popup, with a line that says which value finds what, and in the selected territory's line; display only, main thread (2026-12-29)
                typeof(Hk_NavalStealthMoveHint), // STEALTH: the hint under the cursor when a hidden army is given a move ("will be discovered in N turns") counts with the value that finds that army; display only, main thread (2026-12-30)
        };

        private void Awake()
        {
            Log = Logger;

            // --- the config file (auto-written to BepInEx/config/community.humankind.haf.cfg) ---
            ToggleKey       = Config.Bind("General", "ToggleWindowKey", KeyCode.F8,
                                  "Key to toggle the in-game feedback window. Hold SHIFT + this key to instead dump the live " +
                                  "GPU mesh-content buffer usage (verts/indices/meshes per layer vs the 100k/250k/256 ceiling) to the log.");
            SmokeOnLoad     = Config.Bind("General", "SmokeOnLoad", true,
                                  "Run the LOAD tier of the Smoke Test automatically, once per session, on the first frame after the loading " +
                                  "screen hides (bindings, registry, clip roles, assets, sounds, files, GPU budget, district tiles — a few ms, " +
                                  "never per frame). The result goes to the log, the F8 panel and haf_smoke_report.txt tagged [load]. The F8 " +
                                  "button still runs the FULL tier (adds the live-pawn checks). false = button only.");
            VerboseLog      = Config.Bind("General", "VerboseLog", false,
                                  "Log the chatty per-model / per-pawn BRING-UP detail (skeleton repoints, atlas/skin/prop injection, " +
                                  "pose-hook dumps, per-unit state, etc.). OFF (default) keeps a normal load QUIET — only the summary lines " +
                                  "('loaded N models/districts/sounds'), warnings and errors. Turn ON when investigating a specific model.");
            UniversalInjectOn = Config.Bind("Factory", "UniversalInject", true,
                                  "Registry-driven universal model injector (the Model Factory). Reads the model registry JSON " +
                                  "from this config folder and repoints each listed pawn definition onto its baked skeleton.");
            // --- [Debug] (2026-08-21): investigation dials + superseded proof modes live in their own section, so the play-facing
            //     sections stay small. Moving a key between sections resets it to its default for existing .cfg files (BepInEx
            //     orphans the old entry) — deliberate: these should be OFF in normal play. Dead keys (TargetMod,
            //     StateProbePose0Move — bound, never read) were deleted outright. ---
            AssetNameFilter = Config.Bind("Debug", "AssetNameFilter", "Zeppelin",
                                  "Substring that picks which PresentationUnitDefinitions the ENCProof scan (F8 window) dumps in detail.");
            GhostHunt = Config.Bind("Debug", "GhostHunt", false,
                                  "GHOST-ROTOR investigation tools (2026-08-03) for hideSubPawns models: zero every GPU descriptor fragment " +
                                  "that encodes the donor mesh, degenerate the donor mesh's layer-0 slice, and obey haf_ghostbisect.txt. " +
                                  "They write to data the donor's own VANILLA unit draws from (the StealthHelicopter's donor mesh is the " +
                                  "Helicopter Gunship's), and none of them was the fix (silenceDonorVfx was). Off = normal play.");
            DumpPawnRig = Config.Bind("Debug", "DumpPawnRig", "",
                                  "CATERPILLAR investigation: pawn-name substring (e.g. MediumTanks). When a matching VANILLA " +
                                  "pawn addon loads, dump its skeleton bone tables, mesh info and clip-related fields to the log " +
                                  "ONCE — the data that decides how vanilla tank treads roll (track bones vs shader scroll). Empty = off.");
            RespawnDelayFrames = Config.Bind("Factory", "RespawnDelayFrames", 1,
                                  "Frames to wait after a borrowed-rotor unit (a model with respawnAfterLoad set) renders before " +
                                  "the plugin re-spawns it to clear the first-instance low-rotor bug. 1 = near-instant (default). " +
                                  "Increase (e.g. 30 = ~0.5s at 60fps) only if a slower machine briefly shows the low rotor before it corrects.");

            SkinRoughness = Config.Bind("Factory", "SkinRoughness", "0.5",
                                  "Neutral roughness-map value (0..1) painted on every injected model's material when HAF " +
                                  "neutralizes the donor's overlay maps. 0.5 (the old constant) is semi-gloss — big flat " +
                                  "surfaces like a ship's deck mirror the pale sky at some headings and look washed out. " +
                                  "Tune LIVE with the F8 window's slider until the sheen is gone, then this remembers it.");
            UniversalInject.SetNeutralRoughness(CfgFloat(SkinRoughness, 0.5f));

            PersistUnitFacing = Config.Bind("Factory", "PersistUnitFacing", true,
                                  "Persist each army's on-screen facing (FormationAngle) to a HAF side-file " +
                                  "(BepInEx/config/haf_state/facing/<save>.facing) on save, and restore it on load. The game's own " +
                                  "save has NO facing field — units otherwise reset heading on reload. Keyed by the army's serialized " +
                                  "GUID; never touches the standard save. true = on (default).");

            PersistCameraView = CameraPersist.BindSetting(Config);
            CameraFreeRotate.BindSettings(Config);
            CameraIconTurn.BindSettings(Config);

            // --- EXPERIMENTAL district-visual repoint (docs/District-Visuals.md). Off by default; scoped to ONE district by
            //     name so the shared visual affinity other districts borrow is never touched. Two independent modes below. ---
            DistrictRepointOn   = Config.Bind("District", "DistrictRepoint", false,
                                  "EXPERIMENTAL: enable replacing a single district's on-map visual (the second injection axis). " +
                                  "Scoped to the DistrictName below only — other districts sharing the same visual affinity are unaffected.");
            DistrictName        = Config.Bind("District", "DistrictName", "Villages_StoneQuarry",
                                  "The ConstructibleDefinitionName of the district whose on-map building to replace (e.g. ENC's Villages_StoneQuarry).");
            DistrictAffinity    = Config.Bind("Debug", "DistrictAffinityOverride", "",
                                  "ZERO-BAKE proof mode: set to another vanilla visual-affinity name (e.g. DistrictVisualAffinity_Base_Industry) to make the " +
                                  "district render that existing building instead — no custom asset needed. Proves the hook + scoping in-game. Blank = off.");
            DistrictEvolverGuid = Config.Bind("Debug", "DistrictEvolverGuid", "",
                                  "CUSTOM-MODEL mode: an FxEvolverMaterial asset GUID (our baked quarry material) as four ints \"a,b,c,d\". " +
                                  "The hook calls the game's public SetChannel(layer, guid) so the district draws our custom static mesh. Blank = off. " +
                                  "Takes precedence over DistrictAffinityOverride when both are set.");
            DistrictFxMeshGuid  = Config.Bind("District", "DistrictFxMeshGuid", "",
                                  "MESH-SWAP mode (best render odds): our baked FxMesh GUID as four ints \"a,b,c,d\". Instead of loading a whole " +
                                  "foreign material, the hook keeps the district's OWN working material and swaps just its mesh to ours — so our model " +
                                  "renders in the context that already works. Only needs an FxMesh (District step 1), no cloned material. " +
                                  "Takes precedence over the other two modes. Blank = off.");
            DistrictIsolate     = Config.Bind("District", "DistrictIsolate", false,
                                  "SCOPE the mesh-swap to ONLY the DistrictName tile(s), instead of mutating the shared building leaves globally. " +
                                  "Builds ONE private (Instantiated) leaf material pointing at our FxMesh and points just this district's own " +
                                  "channel + particle at it — so other cities' buildings are untouched. Needs DistrictFxMeshGuid set. EXPERIMENTAL.");
            DistrictDebug       = Config.Bind("Debug", "DistrictDebug", false,
                                  "Verbose district-investigation diagnostics: log every district name seen ([District] saw), each district's " +
                                  "resolved material GUID ([DistrictMat]) and the target's sub-material table ([DistrictSub]). These reflect on " +
                                  "every district update — leave OFF in normal play; turn on only when mapping a new district's material chain.");
            WonderNativeRows    = Config.Bind("District", "WonderNativeRows", "",
                                  "Fill a custom Artificial Wonder's EMPTY cell in the game's 'ArtificialWonder' " +
                                  "visual database so the NATIVE wonder affinity renders a completed model. Format: 'WonderName=a,b,c,d;...' " +
                                  "where the guid is an FxEvolverMaterial (vanilla wonder material for a zero-bake proof, or our own baked one).");
            DistrictMainRows    = Config.Bind("District", "DistrictMainRows", "",
                                  "SHARED-CELL district path (the alternative to DistrictSelectorTile): register a DATA-AUTHORED district selector by filling the */District/Main." +
                                  "Level1+Level2 cells for an affinity with our baked CityMapSelector's GUID. Format: 'AffinityName=a,b,c,d;...' " +
                                  "(e.g. DistrictVisualAffinity_Base_Industry=...). The game then resolves + LODs our selector natively.");
            DistrictFootprint = Config.Bind("District", "DistrictFootprint", "",
                                  "RUNTIME footprint choice for a scoped district (DistrictSelectorTile). Grafts the DECALS of a chosen donor selector " +
                                  "onto the reactor's tile — the building stays ours, only the strategic footprint changes. Format: " +
                                  "'ConstructibleDefinitionName=a,b,c,d;...' where the guid is any */District/Main selector (e.g. Base_Industry = " +
                                  "149945011,1306056350,1706429623,-368887441; MissileSilo = -1158439761,1096327552,-1625448046,-477384506). Blank = " +
                                  "keep the footprint baked into the selector. Change it + relaunch to switch footprints, no re-bake. (Note: the strategic " +
                                  "footprint still lazy-builds ~1s on first zoom-out — engine limitation, independent of which footprint.)");
            DistrictFootprintDrop = Config.Bind("District", "DistrictFootprintDrop", "Gravel,CityBricks,Battlement,Destroyed,Dammaged,Damaged",
                                  "SURFACE-TEXTURE filter: comma-separated decal NAME substrings to DROP from the grafted footprint. The default set " +
                                  "removes the gravel + battlement-rubble 'rocks' layers that render at close 3D zoom and TWITCH at the strategic<->3D " +
                                  "zoom boundary (from donors like MissileSilo), leaving only the clean SchematicView footprint. Set BLANK to keep ALL " +
                                  "donor decals (rock texture included), or list your own substrings (case-insensitive). Matches by decal material name.");
            DistrictFootprintMask = Config.Bind("District", "DistrictFootprintMask", "",
                                  "EXPERIMENTAL — UNIQUE footprint: path to a PNG mask (white-on-transparent top-down silhouette of the district's own " +
                                  "layout, e.g. from the model). When set, we build a private 1-entry mask atlas from it, clone the SchematicView output " +
                                  "layer to point its mask atlas at ours, and re-point one of the scoped district's SchematicView decals at it — so the " +
                                  "strategic footprint shows the district's ACTUAL shape instead of a generic donor outline. Blank = off (generic footprint).");
            DistrictFootprintMaskSize = Config.Bind("District", "DistrictFootprintMaskSize", "3.0",
                                  "Tuning for DistrictFootprintMask: the world size (in tile units) of the injected silhouette footprint decal. " +
                                  "Raise if the silhouette is too small on the strategic map, lower if it overflows the hex. Default 3.0.");
            DistrictFootprintMaskRotation = Config.Bind("District", "DistrictFootprintMaskRotation", "0",
                                  "Tuning for DistrictFootprintMask: rotate the footprint decal N degrees CLOCKWISE about the vertical axis. " +
                                  "Negative = counter-clockwise. Default 0.");
            DistrictFootprintMaskCut = Config.Bind("District", "DistrictFootprintMaskCut", false,
                                  "false (default) = draw a SOLID BLOCK (the decal's full quad — bold, instant). true = CUT the " +
                                  "footprint to the PNG mask's shape (e.g. a circle) — but the SchematicView shader tends to render a " +
                                  "cut shape faintly/sketchily. Toggle to compare.");
            DistrictFootprintMesh = Config.Bind("District", "DistrictFootprintMesh", false,
                                  "EXPERIMENTAL — MESH footprint: true keeps the district's own 3D building mesh visible when you zoom out to the " +
                                  "strategic map (instead of it fading to a flat decal). Works by zeroing each building element's RenderFeatureSelector " +
                                  "(AlwaysEnabled), so the same geometry renders in every zoom band. The footprint is then the ACTUAL reactor buildings, " +
                                  "solid and shaped — no sketchy decal. Default false.");
            DistrictFootprintMeshBW = Config.Bind("District", "DistrictFootprintMeshBW", false,
                                  "EXPERIMENTAL — B&W footprint: true makes the persistent MESH footprint render BLACK-AND-WHITE while you're on the " +
                                  "strategic (zoomed-out) map, and full colour up close. Works by binding a greyscale copy of the reactor's albedo whenever " +
                                  "the engine reports the close-up zoom band has faded out (RenderFeatureProvider.ComputeRenderState). Needs " +
                                  "DistrictFootprintMesh=true (there's nothing to grey if the mesh isn't kept at strategic zoom). Default false.");
            DistrictFootprintMeshFlat = Config.Bind("District", "DistrictFootprintMeshFlat", false,
                                  "EXPERIMENTAL — FLAT footprint: true squashes the persistent mesh footprint FLAT (vertical size -> ~0) while you're on the " +
                                  "strategic (zoomed-out) map, so it reads as a flat reactor-shaped sheet on the ground instead of a 3D model poking up; full " +
                                  "height up close. Same schematic-band signal as the B&W option drives the swap (re-emits the element on the crossover). Needs " +
                                  "DistrictFootprintMesh=true. Default false.");
            DistrictFootprintMeshHideDecal = Config.Bind("District", "DistrictFootprintMeshHideDecal", true,
                                  "When the MESH footprint is on, the district's own mesh IS the strategic footprint — so the flat DECAL footprint baked " +
                                  "into its selector (inherited from the donor/template it was built from, e.g. a MissileSilo outline) is redundant and shows " +
                                  "THROUGH/beneath the mesh. 'true' (default) drops those footprint decal item(s) so only the mesh reads. Set 'false' to keep " +
                                  "the decal. Needs DistrictFootprintMesh=true.");
            DistrictFootprintMeshFlatHeight = Config.Bind("District", "DistrictFootprintMeshFlatHeight", "0.17",
                                  "Tuning for DistrictFootprintMeshFlat: the flatten HEIGHT = the size.y multiplier applied on the strategic map. ~0.02 is " +
                                  "paper-flat, but the sheet is then coplanar with the ground so its edges drown where the tile's terrain rises over them; up " +
                                  "toward 1.0 is full 3D. The sweet spot reads flat yet still pokes clear of the terrain. Tune it LIVE in the F8 window " +
                                  "(vertical placement is terrain-owned, so this — not a lift — is the lever). Default 0.17; " +
                                  "blank or unparseable falls back to that same 0.17.");
            DistrictSelectorTile = Config.Bind("District", "DistrictSelectorTile", "",
                                  "SCOPED dedicated-visual: put a DATA-AUTHORED district selector on ONLY the named district's own tile(s) " +
                                  "(matched by ConstructibleDefinitionName), leaving the shared visual affinity — and every other district using " +
                                  "it — untouched. Unlike DistrictMainRows (which fills the shared affinity cell → hits ALL districts of that " +
                                  "affinity), this overrides just the one tile at runtime and keeps the non-plugin fallback intact. The building " +
                                  "element's output layer is bound automatically. Format: 'ConstructibleDefinitionName=a,b,c,d;...' " +
                                  "(e.g. Extension_Base_BreederReactor=...).");
            DistrictBufferHeadroom = Config.Bind("District", "DistrictBufferHeadroom", 0,
                                  "Extra VERTICES to add to the game's big 'Visual' GPU mesh buffer (the shared building buffer, ~3,000,000 by default) " +
                                  "at startup, so custom district meshes fit even when a built-up late-game city has nearly filled it. 0 = off. " +
                                  "e.g. 1000000 = +~48MB VRAM. Applied once at buffer creation; takes effect on the next launch.");
            DistrictGroundMaterial = Config.Bind("District", "DistrictGroundMaterial", "",
                                  "Force a GROUND MATERIAL (the terrain paint — grass, pavement) under EVERY custom district in the registry, " +
                                  "so a custom wonder gets a maintained field instead of bare terrain. The value is a GroundMaterialDefinition " +
                                  "NAME; set DistrictDebug=true and check the log for '[Ground] GroundMaterialDefinition names (...)' to see the " +
                                  "valid options (pick a grass one). Blank = off (vanilla terrain). Uses the game's own terrain paint, blended.");
            DistrictHexSculpt = Config.Bind("District", "DistrictHexSculpt", "",
                                  "Force a HexagonSculptingDefinition under custom districts — the raised terrain PLATFORM a district carves, " +
                                  "which is also its top-down FOOTPRINT at strategic zoom / in battle. A custom wonder's affinity has none, so it " +
                                  "sits flat with no footprint. The value is a HexagonSculptingDefinition NAME; set DistrictDebug=true and check the " +
                                  "log for '[HexSculpt] HexagonSculptingDefinition names (...)' to see the options. Blank = off. Per-entry field overrides.");
            DistrictMeshDensityBoost = Config.Bind("District", "DistrictMeshDensityBoost", 8,
                                  "Multiplier on a custom district's private-layer PrimitivePerParticleCount, raising the PER-MESH primitive ceiling. " +
                                  "A district mesh renders as sub-particles whose count is hard-clamped at 255 (an 8-bit field): a high-poly composed " +
                                  "model (e.g. a temple + a grove of trees) exceeds it and the excess is silently not drawn. The mesh is fully stored; " +
                                  "only the render clamp bites, so multiplying PPC repacks it under the ceiling with the same GPU work. Default 8 (~8x " +
                                  "headroom). 0/1 = vanilla. Applied per district on our private layer clone only.");
            TerrainHexagonBufferMultiplier = Config.Bind("Terrain", "TerrainHexagonBufferMultiplier", 1,
                                  "EXPERIMENTAL — the map-tile render ceiling lead. The terrain renderer's visible-hexagon and draw-command " +
                                  "buffers size from two ints on its technical-settings asset; community reports put the render limit at " +
                                  "~21,000 tiles (21,845 x 3 parts = 65,535). This multiplies both sizes before the buffers are created. " +
                                  "0/1 = vanilla (the [Terrain] probe line still logs the shipped values at load). Raise to 2+ only for " +
                                  "oversized-map testing; whether a shader-side clamp remains downstream is exactly what the test answers.");

            SilenceAudioEvents  = Config.Bind("Audio", "SilenceAudioEvents", "",
                                  "Comma-separated Wwise event-name SUBSTRINGS to SILENCE — any sound whose event name contains one is dropped at the " +
                                  "service sink (AudioManager.PostEvent), the same chokepoint the F8 Audio Trace watches. Case-insensitive. \"\" = silence " +
                                  "nothing (default, no-op). e.g. \"Vehicles_Mortar_Move\" mutes the organ gun's move sound; add a city-ambience event once " +
                                  "the Audio Trace names it. Re-read on every post, so edits take effect without a relaunch (F5-reload the config).");

            // DEFAULT RATIONALE: 262,144 = 4x vanilla (65,535). This is a deliberately generous SAFETY margin, not an
            // empirically-fitted worst case — at 242 bones/instance it is ~1,080 tread-heavy instances of headroom, far
            // more than any observed map has needed, chosen so the spike plague cannot recur rather than to hit a tight
            // bound. It is cheap to over-provision: the pool holds bone entries, so 4x costs only a few MB of VRAM, and
            // it is applied UNCONDITIONALLY (every plugin user pays it, even a pure-reskin setup with no high-bone custom
            // on screen). Both trade-offs are intentional given how small the cost is; shrink it only if VRAM is tight,
            // and re-verify on a dense late-game map (the plague only shows when the pool actually overflows).
            SkeletonBoneBudget  = Config.Bind("Buffers", "SkeletonBoneBudget", 262144,
                                  "Size of the game's shared per-frame ANIMATED-BONE pool (PawnManager's animatedSkeletonEntry buffers; " +
                                  "vanilla = 65,535 entries shared by EVERY pawn on screen). High-bone custom skeletons (tank-destroyer " +
                                  "treads = 242 bones/instance, mech = 240) overflow it on dense late-game maps — overflowing pawns read " +
                                  "other pawns' matrices and stretch into spikes / twitch (INCLUDING vanilla units). Applied at pawn-system " +
                                  "creation. Default 262,144 = 4x vanilla: a generous safety margin (~1,080 tread-instances of headroom), " +
                                  "not a tight bound — costs only a few MB of VRAM, applied to all users. 0 = leave the vanilla size.");

            // --- EXPERIMENTAL: generic GPU mesh-buffer overrides. Every mesh family (pawns, districts, effects) uploads
            //     into per-layer GPU buffers created with serialized sizes AND a per-mesh triangle cap that silently
            //     TRUNCATES any mesh above it (holes in the model, no log). This lifts any of them, per layer. ---
            BufferOverrides     = Config.Bind("Buffers", "BufferOverrides", "",
                                  "Per-layer GPU mesh-buffer overrides, applied once at layer creation. Format: " +
                                  "\"<layerName>:verts=+N,idx=+N,meshes=+N,maxtris=N\" — the key names ONE layer exactly (a trailing * makes it a prefix); " +
                                  "semicolon-separated for several layers. A key no layer carries, or a field that does not parse, is reported in the log. " +
                                  "verts/idx/meshes ADD to the layer's buffer sizes (vertex buffer / index buffer / mesh table); " +
                                  "maxtris SETS the per-mesh triangle cap absolutely (0 = unlimited — quads beyond the cap are otherwise " +
                                  "silently dropped, leaving holes in a detailed model). Layer names: Shift+F8 mesh-budget dump. " +
                                  "e.g. \"MeshWithSkeletonParticleIndexBuffer:verts=+200000,idx=+500000,maxtris=0\" (the pawn layer). Blank = off.");

            LoadOnFirstUse      = Config.Bind("Buffers", "LoadOnFirstUse", false,
                                  "EXPERIMENTAL: store a custom model's meshes in the shared pawn buffer when its unit first appears, instead of " +
                                  "all models at start. The buffer gives no room back during a game, so this helps a game that shows only part of the models. " +
                                  "A unit type that appears for the first time may cause a short hitch; the log's [Buffers] lines give the " +
                                  "milliseconds. Read when the models are registered: restart the game after changing it. false = all at start.");

            // --- EXPERIMENTAL pawn PROP/attachment axis (custom weapons & gear on pawn attachment slots). A
            //     PresentationPawnFragmentMesh (the EQ_* asset a pawn's Attachements slot references) hard-gates on its
            //     ModelPrefab's MeshCollection being REGISTERED with the AnimationManager; this registers ours. ---
            PropRegisterOn      = Config.Bind("Props", "PropRegister", false,
                                  "EXPERIMENTAL: register our baked MeshCollection assets with the game's AnimationManager so a custom " +
                                  "PresentationPawnFragmentMesh (a pawn attachment: weapon/gear, e.g. a sling) can reference our mesh. " +
                                  "Without this the fragment logs 'was not registered to AnimationManager' and draws nothing.");
            PropCollectionGuids = Config.Bind("Props", "PropCollectionGuids", "",
                                  "Semicolon-separated Amplitude GUIDs (each four ints \"a,b,c,d\") of MeshCollection/Skeleton assets from our " +
                                  "mod bundle to register at load. Blank = none.");
            PropCollectionNames = Config.Bind("Props", "PropCollectionNames", "",
                                  "Semicolon-separated asset NAMES matching PropCollectionGuids in order (e.g. Sling_Collection). Used as a " +
                                  "fallback loader: Amplitude's asset catalog misses mod-bundle MeshCollections by GUID, so the plugin pulls " +
                                  "the asset by name from the game's already-loaded Unity bundles instead.");

            // --- EXPERIMENTAL projectile axis (docs/Projectiles.md): a unit's PresentationPawnDefinition.Projectile (a
            //     ProjectileAssetReference, read at attack time to spawn the flying FX) is re-pointed at our baked
            //     ProjectileAsset — whose trail is a cloned mesh-drawer rendering our FxMesh (the kamikaze drone). ---
            ProjectileOverrides = Config.Bind("Projectiles", "ProjectileOverrides", "",
                                  "EXPERIMENTAL: point a unit's fired projectile at our baked ProjectileAsset. Format: " +
                                  "\"<pawnDefGuid>=<projectileGuid>;...\" — each side four ints \"a,b,c,d\". For the PresentationPawnDefinition " +
                                  "with that GUID, set its Projectile to the ProjectileAsset with that GUID (both from Projectile Lab; the pawn " +
                                  "def GUID is the Guid line of the unit in the SDK Asset Picker). Applied at AnimationLoad. Blank = off.");

            // --- FORMATION override (fifth data axis; ZERO baked assets — see Patches/FormationOverridePatch.cs).
            //     Registry-driven and inert without haf_formations.json, so it defaults ON like UniversalInject. ---
            FormationOverrideOn = Config.Bind("Formations", "FormationOverride", true,
                                  "Registry-driven FORMATION override (the Formation Override editor window): reads haf_formations.json, " +
                                  "rebuilds each custom PresentationFormationDefinition at runtime (dummy positions + the six per-orientation " +
                                  "grids), adds it to the live formation database at load, and repoints each linked unit's formation " +
                                  "reference — changing how MANY pawn models the unit displays (pawn count = ceil(health% x dummy count)). " +
                                  "Also grows the Formation3D dummy pool when a custom formation is bigger than the vanilla prefab allows. " +
                                  "No baked assets, fully reversible: remove the registry entry and the game is vanilla on next launch. " +
                                  "Inert when the registry file is absent or empty.");
            FormationReinstantiateOn = Config.Bind("Formations", "FormationReinstantiate", true,
                                  "After the formation override applies, re-run the game's own UpdatePawns on any already-spawned unit of a " +
                                  "repointed type so it rebuilds its pawn grid at the new dummy count. Fixes units (e.g. the player's starting " +
                                  "units) that spawned DURING load, before the override + Formation3D-prefab growth landed, so they were stuck at " +
                                  "the vanilla count. Costs a one-time visible pawn 're-form' pop on those units. Turn off to keep the count units " +
                                  "had when they first rendered.");

            // --- TECHNOLOGIES that need ALL prerequisites (Patches/TechRequireAllPatch.cs). List-driven and inert
            //     without haf_tech_requires_all.json, so it defaults ON like FormationOverride. ---
            TechRequireAllOn = Config.Bind("Technologies", "TechRequireAll", true,
                                  "List-driven prerequisite rule (the Tech Requires All editor window): reads haf_tech_requires_all.json. " +
                                  "A technology named there becomes available only when ALL its prerequisites are completed (the game's own " +
                                  "rule is ANY ONE), and queueing it while locked queues every missing prerequisite in front of it. Changes " +
                                  "the simulation: in multiplayer every player needs the same list. No baked assets: remove a name and that " +
                                  "technology is vanilla on the next launch (a research queue planned with the list keeps its order in the " +
                                  "save). Inert when the file is absent or empty. false = ignore the file.");
            TechRequireAllMark = Config.Bind("Technologies", "TechRequireAllMark", TechRequireAllRules.DefaultMark,
                                  "What the tech screen puts in front of the title of a technology that needs ALL its prerequisites. Plain " +
                                  "text or the game's own text markup: an inline symbol such as [Technology], a colour as <c=FFCC66>&</c>. " +
                                  "Empty = no mark. Display only.");
            TechRequireAllTooltip = Config.Bind("Technologies", "TechRequireAllTooltip", TechRequireAllRules.DefaultTooltip,
                                  "The line added to the tooltip of such a technology on the tech screen when it has exactly TWO " +
                                  "prerequisites: {0} is the first one's title, {1} the second's, {2} the mark above. The game's text markup works (<i>, <b>, " +
                                  "<c=RRGGBB>). Empty = no line. Display only.");
            TechRequireAllTooltipMany = Config.Bind("Technologies", "TechRequireAllTooltipMany", TechRequireAllRules.DefaultTooltipMany,
                                  "The same line for a technology with THREE OR MORE prerequisites: {0} is every title but the last, " +
                                  "comma-separated, {1} the last, {2} the mark. Without {1} the whole list goes into {0}. Empty = no line. Display only.");
            // --- The tech screen's LINKS (Patches/TechLinkPatch.cs). Display only; ON because it changes only the links
            //     the game itself reports as not handled. ---
            TechLinkElbows = Config.Bind("Technologies", "TechLinkElbows", true,
                                  "The tech screen draws a link with one rounded elbow only while the technology's card starts right of the END " +
                                  "of its prerequisite's card. Closer than that (fewer than five columns apart) the game draws one straight line " +
                                  "from the middle of one card to the middle of the other: a slanted line across the tree. true = such a link " +
                                  "gets the elbow all the same where there is room for it (the technology's card starts at least one elbow right " +
                                  "of its prerequisite's MIDDLE), and a vertical line where the two cards sit above each other. Links the game " +
                                  "routes itself are not touched. Display only: nothing is saved, and multiplayer is not affected. false = the " +
                                  "game's own lines.");
            // --- The tech screen's card IMAGES (Patches/TechCardArtPatch.cs). Display only, list-driven and inert without
            //     haf_tech_card_art.json, so it defaults ON. ---
            TechCardImageOffsets = Config.Bind("Technologies", "TechCardImageOffsets", true,
                                  "A card of the tech screen shows its technology's image in a box that stands out of the card's right end, at " +
                                  "the same place on every card. true = a technology named in " + TechCardArtRules.FileName + " (written by the " +
                                  "editor's Tech Tree window, the Offset row) has that image moved by its offset: X to the right and Y down, in " +
                                  "the units of the game's UI (a card is 310 x 116 of them), so it is the same part of a card at every screen " +
                                  "resolution. The faint copy of the image inside the card is not moved. For a card in the left half of the screen " +
                                  "the game opens the card's tooltip beside the image: it moves along (and opens beside the card once the image " +
                                  "no longer reaches past it). An entry can also show that image at 50 to 150 percent of the game's size, about its " +
                                  "own centre (the Scale row), and the picture mirrored, left for right (the Mirror box): " +
                                  "both of the card's images then turn over in their own place. Display " +
                                  "only: nothing is saved, and multiplayer is not affected. Inert when the file is absent or empty. false = the " +
                                  "file is not read and every image is where the game has it.");

            // --- A detection value for ships and one for aircraft (Patches/NavalStealthPatch.cs). File-driven and inert without
            //     haf_naval_stealth.json, so it defaults ON like TechRequireAll. ---
            NavalStealthOn = Config.Bind("Stealth", "NavalStealthDetection", true,
                "File-driven naval, air and security detection: reads " + NavalStealthRules.FileName + " from BepInEx/config. The file says which units are worn " +
                "down by the regular stealth detection (\"land\"), the naval one, the air one, the security one (police, secret services) or the highest of several (per class: land, sea, air; and per " +
                "unit), and who gives naval, air and security detection (a share of the regular detection per class, a fixed value per unit, district or " +
                "infrastructure), whether more units detect more, how hard a hidden unit is to find, and whether a detector can fail. Hidden aircraft are also looked at where they strike. The Intelligence screen shows the values behind the regular one. Changes the simulation: in multiplayer every player " +
                "needs the same file. Nothing is saved: remove the file and the game is vanilla on the next launch. Inert when the file is " +
                "absent. false = ignore the file. See docs/Naval-Stealth-Detection.md.");
            NavalStealthPinText = Config.Bind("Stealth", "NavalStealthPinText", NavalStealthRules.DefaultPinText,
                "How a territory's round pin on the Intelligence screen shows its naval and air detection: {0} is the regular value (the " +
                "game's own text, without its detection sign), {1} the naval value, {2} the air value, {3} the security value (while the file has one; the text below then becomes two rows of two), \\n a new line. Plain text or the game's own text markup: an inline symbol such as " +
                "[StealthDetection] or [DetectionRange], a colour as <c=6EC6FF>..</c>. The pin is small: a line that does not fit is cut by " +
                "the game and ends in a dot. Shown only where one of them is above 0. Empty = not shown on the pin. Display only.");
            NavalStealthLabelText = Config.Bind("Stealth", "NavalStealthLabelText", NavalStealthRules.DefaultLabelText,
                "The same for the pin's popup and for the selected territory's line (the popup's line gets smaller letters when it is too wide). {3} is the security value here too (while the file has one; a text without it gets it at the end). There a value of 0 is shown too. Empty = none of " +
                "the added values and no explanation in the popup, and none in the line. Display only.");

            YieldIconsOn = Config.Bind("YieldIcons", "YieldIconStyle", true,
                "Restyle the map's tile yield icons (food, industry, money, science, influence, faith, stability) from " + YieldIconRules.FileName + " in BepInEx/config: " +
                "your own icon pictures, and the disc and number beside them. Edited in the game: F8, then the Yield icons button. " +
                "The file starts switched off, so this changes nothing until you switch it on in that dialog. false = never touch the yield icons. See docs/Yield-Icons.md.");

            // Patch each hook independently so a single missing Amplitude target (a game update renaming one type) only
            // disables THAT hook -- instead of a null TargetMethod throwing out of PatchAll and failing the whole plugin.
            var harmony = new Harmony(GUID);
            int patched = 0;
            var hooks = Hooks;
            int skipped = 0;
            foreach (var t in hooks)
            {
                try
                {
                    // Patch() returns the methods it ACTUALLY patched. A hook whose TargetMethod returns null (the type/method
                    // wasn't found — Amplitude API drift) patches nothing WITHOUT throwing, so counting "didn't throw" would
                    // report it as patched. Count real patches instead, and warn on a hook that resolved no target.
                    var applied = harmony.CreateClassProcessor(t).Patch();
                    if (applied != null && applied.Count > 0) patched++;
                    else { skipped++; Log.LogWarning($"[Uni] hook '{t.Name}' patched nothing — its TargetMethod found no method (Amplitude API changed, or the hook self-disabled)."); }
                }
                catch (System.Exception ex) { skipped++; Log.LogError($"[Uni] hook '{t.Name}' failed to apply (Amplitude API changed?): {ex.Message}"); }
            }
            Log.LogInfo($"{VersionLine} — plugin loaded ({patched}/{hooks.Length} hooks patched{(skipped > 0 ? $", {skipped} skipped — see warnings above" : "")}). Press {ToggleKey.Value} in-game for the " +
                        $"diagnostic window. UniversalInject={UniversalInjectOn.Value}");
            UniversalInject.HookLoadingScreen();   // load-tier smoke: subscribe to the end-of-loading seam (SmokeOnLoad)
            GameBinding.ValidateAndLog(GameBinding.Catalog);   // compatibility report: warn loudly if a bound game type/member went missing (game update)
        }

        // PER-POLL ISOLATION (2026-08-23). The 08-22 fix put the fan-out in a try/finally so the frame accounting
        // always closed — but the `try` still wrapped ALL ~25 polls, so ONE throwing poll skipped every poll AFTER
        // it, that frame and every frame it kept throwing. A persistently failing TickTexture therefore silently
        // disabled BattleTurn, FacingPersist and Formation — subsystems with nothing to do with textures — behind a
        // single once-per-message warning that had scrolled away hours earlier. The catch's own wording admitted it:
        // "the rest of this frame's polls were skipped".
        //
        // Each step now runs in its own guard: timed into its bucket, its failure named and counted against ITS OWN
        // site, and its neighbours run regardless. The delegate arrives already-constructed (the cached fields
        // below) because a method-group conversion at the call site allocates a new Action per poll per frame —
        // 25 allocations a frame is exactly the kind of cost this file measures rather than assumes.
        //
        // Granularity is the BUCKET, not the individual call: three dial polls share the Dials bucket, so a throw in
        // the second still skips the third. Splitting those would change what the FrameCost buckets mean, and the
        // bug being fixed is cross-SUBSYSTEM silence, not intra-bucket.
        internal static void Poll(int bucket, string name, System.Action run)
        {
            long t = FrameCost.Begin();
            try { run(); }
            catch (System.Exception ex)
            {
                UniversalInject.NoteInjectionError("update:" + name);
                // keyed on poll + exception TYPE only (2026-09-14): with the message in the key, a poll whose message
                // varies (`KeyNotFoundException: 'X' was not present`, Unity's "'X' has been destroyed") logged the
                // full stack EVERY frame and grew onceKeys by a string per frame — the spam this helper exists to stop
                LogOnceWarning("poll:" + name + ":" + ex.GetType().Name,
                               $"[HAF] per-frame poll '{name}' threw — it is skipped every frame it fails, but every OTHER poll still runs (first occurrence logged; later ones may differ in detail): " + ex);
            }
            finally { FrameCost.End(bucket, t); }
        }

        // Multi-call steps that share one FrameCost bucket, named so the cached delegates below can point at them.
        static void StepRearm()         { UniversalInject.ConsumePendingReloadRearm(); DistrictInject.DrainDistrictDestroys(); }
        static void StepDials()         { UniversalInject.PollRotorTrim(); UniversalInject.PollTurnEase(); UniversalInject.PollTerrainHug(); }
        static void StepDistrictDiag()  { DistrictInject.PollRepoDump(); DistrictInject.ProbeAxisGrowth(); }
        static void StepBattleTurn()    { BattleTurn.Poll(); Hk_BombardAnimHold.Tick(); }

        // Built once at type-init; `readonly` so the session-state rule correctly leaves them alone.
        static readonly System.Action
            pRearm = StepRearm,
            pTickTexture = UniversalInject.TickTexture,
            pRespawnPostLoad = UniversalInject.MaybeRespawnPostLoad,
            pFireQueues = UniversalInject.ProcessFireQueues,
            pDeployState = UniversalInject.ProcessDeployState,
            pAnimStates = UniversalInject.ProcessAnimStates,
            pEngineAudio = UniversalInject.ProcessEngineAudio,
            pSubPawnVisuals = UniversalInject.ProcessSubPawnVisuals,
            pBattleCries = UniversalInject.ProcessBattleCries,
            pDials = StepDials,
            pClassScan = UniversalInject.PollClassScan,
            pDistrictMeshSwap = DistrictInject.TickDistrictMeshSwap,
            pDistrictDiag = StepDistrictDiag,
            pWonderRows = DistrictInject.PollWonderRows,
            pMainRows = DistrictInject.PollDistrictMainRows,
            pSelectorTile = DistrictInject.PollDistrictSelectorTile,
            pHexDial = DistrictInject.PollHexSculptDial,
            pBattleTurn = StepBattleTurn,
            pFacingPersist = FacingPersist.Tick,
            pCameraPersist = CameraPersist.Tick,
            pCameraFreeRotate = CameraFreeRotate.Tick,
            pCameraIconTurn = CameraIconTurn.Tick,
            pPropRegister = UniversalInject.TickPropRegister,
            pFormation = FormationOverride.Tick,
            pYieldIcons = YieldIconStyle.Tick;

        private void Update()
        {
            UniversalInject.ConsumePendingLoadSmoke();   // load-tier smoke, the first frame after the loading screen hid (SmokeOnLoad)
            if (Input.GetKeyDown(ToggleKey.Value))
            {
                if (Input.GetKey(KeyCode.LeftShift) || Input.GetKey(KeyCode.RightShift))
                    UniversalInject.DumpMeshBudget();   // Shift+F8 = dump GPU mesh-buffer usage (F9 collided with Humankind quick-load)
                else
                    show = !show;                       // F8 = toggle the feedback window
            }
            // Every per-frame entry point is timed into a FrameCost bucket (F8 panel + a log line per minute) — the
            // per-frame cost of HAF is a measured number, not an estimate. Begin/End are two Stopwatch reads each.
            long tAll = FrameCost.Begin();
            // THE ACCOUNTING MUST CLOSE EVEN WHEN A POLL THROWS (review 2026-08-22). Unity catches per-message, so a
            // throwing poll used to skip the whole TAIL of this method — including the two lines that close the frame.
            // The Update bucket then lost that frame while its sub-buckets kept their ticks, and `frames` stopped
            // incrementing while the window kept aging, so fps read low, frameUs inflated and the percentage collapsed
            // toward zero: THE METER READ ITS HEALTHIEST EXACTLY WHEN HAF WAS MOST BROKEN. try/finally fixes the
            // reporting; the catch names the failure once instead of letting Unity's per-frame spam bury it.
            try
            {
            Poll(FrameCost.Rearm, "Rearm", pRearm);   // main-thread re-arm after an in-session save-reload + the district destroy drain; runs regardless of the injection gate below
            if (UniversalInjectOn.Value)
            {
                Poll(FrameCost.TickTexture,      "TickTexture",      pTickTexture);       // keep registry-driven model atlases applied
                Poll(FrameCost.RespawnPostLoad,  "RespawnPostLoad",  pRespawnPostLoad);   // one-shot post-load re-spawn to clear the first-instance rotor race
                Poll(FrameCost.FireQueues,       "FireQueues",       pFireQueues);        // per-instance fire-on-attack: arm only the pawn that actually bombarded
                Poll(FrameCost.DeployState,      "DeployState",      pDeployState);       // deploy-on-stop: record which of our pawns' units are currently moving
                Poll(FrameCost.AnimStates,       "AnimStates",       pAnimStates);        // state-driven (Phase 2): publish per-unit moving/stopped for the idle/move/after clips
                Poll(FrameCost.EngineAudio,      "EngineAudio",      pEngineAudio);       // engine sound: fire the per-ship Start/Stop move sound on our units
                Poll(FrameCost.SubPawnVisuals,   "SubPawnVisuals",   pSubPawnVisuals);    // hideSubPawns entries only: a 3 s poll re-applying the donor-struct source fix after respawns; hierarchy dump + renderer census once per entry. No-op without hideSubPawns entries
                Poll(FrameCost.BattleCries,      "BattleCries",      pBattleCries);       // battle-start war cries queued by the sim-thread hook
                Poll(FrameCost.Dials,            "Dials",            pDials);             // live dials: rotor trim, turn ease, terrain hug (haf_*.txt)
                Poll(FrameCost.ClassScan,        "ClassScan",        pClassScan);         // category turn ease: sample live units for the Hover ability + azimuth turrets (~3s; only while category rates are active)
                Poll(FrameCost.DistrictMeshSwap, "DistrictMeshSwap", pDistrictMeshSwap);  // DISTRICT AXIS (isolate path): drive each registry entry across its live tiles; no-op with no district entries
                Poll(FrameCost.DistrictPolls,    "DistrictDiag",     pDistrictDiag);      // DIAGNOSTICS, [Debug]-gated AND one-shot latched: two bool reads per frame when off (the default)
                Poll(FrameCost.WonderRows,       "WonderRows",       pWonderRows);        // WONDER CELL FILL (docs/Wonder-Spike.md). Config-gated (blank = off) + latched once every cell is filled
                Poll(FrameCost.MainRows,         "MainRows",         pMainRows);          // SHARED-CELL district path (docs/District-Dedicated-Visual.md). Config-gated (blank = off), then 1-in-30 frames
                Poll(FrameCost.SelectorTile,     "SelectorTile",     pSelectorTile);      // SCOPED dedicated-visual: put our selector on ONLY the named district's tile (keeps shared affinity + fallback)
                Poll(FrameCost.HexDial,          "HexDial",          pHexDial);           // live dial (haf_hexsculpt.txt): re-carve every sculpted district's platform without a relaunch
            }
            Poll(FrameCost.BattleTurn, "BattleTurn", pBattleTurn);   // turn rate + hold-fire for ALL units, plus deferred bombard poses — independent of model injection, so outside the UniversalInject gate
            if (PersistUnitFacing.Value) Poll(FrameCost.FacingPersist, "FacingPersist", pFacingPersist);   // OWN gate — facing is independent of model injection, so turning UniversalInject off must NOT silence it
            if (PersistCameraView.Value) Poll(FrameCost.CameraPersist, "CameraPersist", pCameraPersist);   // the map view the next save keeps
            Poll(FrameCost.CameraFreeRotate, "CameraFreeRotate", pCameraFreeRotate);   // free map rotation. Polled with its switch off too: a switch flipped while the game runs still has to give the camera back as the game made it
            if (PropRegisterOn.Value)    Poll(FrameCost.PropRegister,  "PropRegister",  pPropRegister);    // EXPERIMENTAL (opt-in, [Props] PropRegister=false by default)
            if (FormationOverrideOn.Value) Poll(FrameCost.Formation,   "Formation",     pFormation);       // FORMATION axis: retry inject+repoint if the databases weren't up at AnimationLoad
            // YIELD ICONS: a few bool tests per frame while the restyle is off and its dialog is closed. Polled with the
            // config switch off too: a switch flipped while the game runs still has to put the game's own look back.
            YieldIconStyle.Allowed = YieldIconsOn.Value;
            YieldIconStyle.DialogOpen = YieldIconsOn.Value && show && YieldIconWindow.Open;
            Poll(FrameCost.YieldIcons, "YieldIcons", pYieldIcons);
            // Track the map camera before rendering. The pass hook reads the game's layer and HAF's cluster layer.
            Poll(FrameCost.CameraIconTurn, "CameraIconTurn", pCameraIconTurn);
            }
            catch (System.Exception ex)
            {
                // BACKSTOP ONLY. Every poll is individually guarded above, so reaching here means the fan-out
                // itself threw — a null config entry, a gate read — not a poll. Kept so the frame accounting in
                // `finally` is still the last word, and named distinctly from a poll failure.
                UniversalInject.NoteInjectionError("update:fanout");
                LogOnceWarning("update:" + ex.GetType().Name + ":" + ex.Message,
                               "[HAF] the per-frame fan-out itself threw (not a poll — those are guarded individually): " + ex);
            }
            finally
            {
                FrameCost.End(FrameCost.UpdateTotal, tAll);
                FrameCost.EndFrame(Time.realtimeSinceStartup);
            }
        }

        private void OnGUI()
        {
            WindowHovered = show && (winRect.Contains(Event.current.mousePosition) || (showUnits && unitsRect.Contains(Event.current.mousePosition)) || (YieldIconsOn.Value && YieldIconWindow.Contains(Event.current.mousePosition)));
            if (!show) return;
            // The size is the user's (the corner grip), so it is pinned: GUILayout.Window would otherwise grow the window
            // back to its content on every repaint.
            if (showUnits) DrawUnitsFrame();
            if (YieldIconWindow.Open && YieldIconsOn.Value) YieldIconWindow.Draw(GUID.GetHashCode() + 2);
            // Fixed width: GUILayout.Window otherwise re-measures width from content every repaint, so the label
            // word-wrap "breathed" while dragging — the verdict text visibly reflowing read as instability.
            winRect = GUILayout.Window(GUID.GetHashCode(), winRect, DrawWindow, "Humankind Asset Framework", GUILayout.Width(520));
        }

        private void RefreshUnitRows()
            => unitRows = UnitTableRules.Sorted(UniversalInject.UnitRows(), unitsSortColumn, unitsSortDescending);

        private Rect DrawUnitsFrame()
        {
            var drawn = GUILayout.Window(GUID.GetHashCode() + 1, unitsRect, DrawUnitsWindow, "HAF units", GUILayout.Width(unitsRect.width), GUILayout.Height(unitsRect.height));
            // Window returns its layout size from before the callback. Keep a size requested by the grip during that
            // callback, but retain the returned position so title-bar dragging still works.
            unitsRect = UnitTableRules.WindowResult(drawn, unitsRect);
            return drawn;
        }

        // The unit table: a header of sort buttons, then one line per registry entry. Empty cell = not read (a unit
        // that never loaded has no mesh to count); it is never shown as 0.
        private void DrawUnitsWindow(int id)
        {
            int ceiling = UniversalInject.EngineQuadCeiling;
            if (unitsSummaryStyle == null) unitsSummaryStyle = new GUIStyle(GUI.skin.label) { wordWrap = true };
            using (new GUILayout.HorizontalScope())
            {
                int over = unitRows.Count(r => UnitTableRules.QuadAlarm(r, ceiling) == 2), near = unitRows.Count(r => UnitTableRules.QuadAlarm(r, ceiling) == 1);
                GUILayout.Label($"{unitRows.Count} unit(s). Largest mesh is against the engine's {ceiling:N0}-quad limit per mesh" +
                                (over > 0 ? $" - {over} OVER it (red: the rest of that mesh is not drawn)" : "") + (near > 0 ? $" - {near} at 90% or more (amber)" : "") +
                                ". Empty = not read. Click a column to sort.", unitsSummaryStyle, GUILayout.ExpandWidth(true));
                GUILayout.FlexibleSpace();
                if (GUILayout.Button("Refresh", GUILayout.Width(70))) RefreshUnitRows();
                if (GUILayout.Button("Close", GUILayout.Width(60))) showUnits = false;
            }
            // The header follows the rows sideways: it sits in its own bar-less scroll view at the rows' horizontal
            // offset, so a window narrower than the table keeps each title over its column.
            GUILayout.BeginScrollView(new Vector2(unitsScroll.x, 0f), false, false, GUIStyle.none, GUIStyle.none, GUILayout.Height(26));
            using (new GUILayout.HorizontalScope())
                for (int c = 0; c < UnitTableRules.Columns.Length; c++)
                {
                    string mark = c != unitsSortColumn ? "" : unitsSortDescending ? " v" : " ^";
                    if (GUILayout.Button(UnitTableRules.Columns[c] + mark, GUILayout.Width(UnitColumnWidths[c])))
                    {
                        // A number column starts with the largest first, a text column from A.
                        bool numeric = c >= 3 && c != 10;
                        unitsSortDescending = c == unitsSortColumn ? !unitsSortDescending : numeric;
                        unitsSortColumn = c;
                        unitRows = UnitTableRules.Sorted(unitRows, unitsSortColumn, unitsSortDescending);
                    }
                }
            GUILayout.EndScrollView();
            unitsScroll = GUILayout.BeginScrollView(unitsScroll, GUILayout.ExpandHeight(true));
            var normal = GUI.color;
            foreach (var r in unitRows)
                using (new GUILayout.HorizontalScope())
                    for (int c = 0; c < UnitTableRules.Columns.Length; c++)
                    {
                        int alarm = c == 4 ? UnitTableRules.QuadAlarm(r, ceiling) : 0;
                        GUI.color = alarm == 2 ? new Color(1f, 0.5f, 0.5f) : alarm == 1 ? new Color(1f, 0.85f, 0.5f)
                                  : c == 1 && r.Status == "disabled" ? new Color(0.7f, 0.7f, 0.7f) : normal;
                        string cell = UnitTableRules.Cell(r, c, ceiling);
                        GUILayout.Label(new GUIContent(cell, c == 0 ? r.Pawn : c == 4 ? r.MaxQuadMesh : cell), GUILayout.Width(UnitColumnWidths[c]));
                    }
            GUI.color = normal;
            GUILayout.EndScrollView();
            GUILayout.Space(14);   // a strip of its own for the grip, clear of the scroll bars
            // RESIZE: drag the grip in the bottom-right corner. The hot control keeps the drag alive when the mouse
            // outruns the corner; the mouse position here is in the window's own coordinates.
            {
                var grip = new Rect(unitsRect.width - 18, unitsRect.height - 18, 18, 18);
                GUI.Label(grip, new GUIContent("◢", "Drag to resize"));
                int gripId = GUIUtility.GetControlID(FocusType.Passive);
                var ev = Event.current;
                switch (ev.GetTypeForControl(gripId))
                {
                    case EventType.MouseDown:
                        if (grip.Contains(ev.mousePosition))
                        { unitsResizing = true; unitsResizeGrab = new Vector2(unitsRect.width, unitsRect.height) - ev.mousePosition; GUIUtility.hotControl = gripId; ev.Use(); }
                        break;
                    case EventType.MouseDrag:
                        if (unitsResizing)
                        {
                            unitsRect.width = Mathf.Clamp(ev.mousePosition.x + unitsResizeGrab.x, 420f, Screen.width);
                            unitsRect.height = Mathf.Clamp(ev.mousePosition.y + unitsResizeGrab.y, 160f, Screen.height);
                            ev.Use();
                        }
                        break;
                    case EventType.MouseUp:
                        if (unitsResizing) { unitsResizing = false; if (GUIUtility.hotControl == gripId) GUIUtility.hotControl = 0; ev.Use(); }
                        break;
                }
            }
            GUI.DragWindow(new Rect(0, 0, 10000, 24));
        }

        private void DrawWindow(int id)
        {
            // WHICH BUILD IS TALKING — first line, above everything, because this panel is what gets screenshotted
            // as evidence that a fix works. A drill against a stale DLL reads exactly like a drill against a fresh
            // one; this is the only line that tells them apart.
            {
                var prev = GUI.color; GUI.color = new Color(0.72f, 0.78f, 0.86f);
                GUILayout.Label(VersionLine);
                GUI.color = prev;
            }
            // FRAGILITY BANNER: HAF binds to the game by reflection, so a game update can silently break a feature. The
            // startup GameBinding report resolves the critical types/members; if any are missing, shout it HERE (top of the
            // window a player actually opens) — not just in the log — with exactly what broke.
            if (GameBinding.HealthMissing > 0)
            {
                var prev = GUI.color; GUI.color = new Color(1f, 0.55f, 0.55f);
                GUILayout.Label($"⚠ GAME BINDING: {GameBinding.HealthSummary}");
                foreach (var d in GameBinding.HealthDetail) GUILayout.Label($"    • {d}");
                GUI.color = prev;
                GUILayout.Space(4);
            }
            // ...and the QUIET case, which used to say nothing at all: every binding resolved, but against a game build
            // the catalog has never been verified on. Resolution proves the NAMES survived the update, not the
            // behaviour — so this is the state where an update-caused oddity gets blamed on HAF. Amber, not red: it is
            // advisory, and it shows only while the versions differ, so a verified build keeps a clean window.
            else if (GameBinding.VersionAdvisory != null)
            {
                var prev = GUI.color; GUI.color = new Color(1f, 0.85f, 0.5f);
                GUILayout.Label($"ℹ GAME BUILD: {GameBinding.VersionAdvisory}");
                GUI.color = prev;
                GUILayout.Space(4);
            }
            using (new GUILayout.HorizontalScope())
            {
                if (GUILayout.Button("Dump Atlases")) UniversalInject.DumpOutputLayerAtlases(atlasFilter);   // Unit Retexture workflow: dump a unit's atlas to paint
                if (GUILayout.Button(new GUIContent("Units", "A table of every unit in the registry: what it costs, its main settings and its bake date."), GUILayout.Width(60)))
                { showUnits = !showUnits; if (showUnits) RefreshUnitRows(); }
                if (YieldIconsOn.Value && GUILayout.Button(new GUIContent("Yield icons", "Restyle the map's tile yield icons: your own pictures, the disc and the number."), GUILayout.Width(90)))
                    YieldIconWindow.Open = !YieldIconWindow.Open;
                if (GUILayout.Button("Smoke Test (full — adds the live-pawn checks)")) UniversalInject.RunSmokeTest();   // adopter check: bindings + registry + injection health -> [SmokeTest] PASS/FAIL
            }
            using (new GUILayout.HorizontalScope())
            {
                GUILayout.Label("Dump name filter — atlas/audio (blank = all):", GUILayout.Width(220));
                atlasFilter = GUILayout.TextField(atlasFilter);   // e.g. "Corvette" -> dumps only that unit's layer, not all 600+
            }
            using (new GUILayout.HorizontalScope())
            {
                if (GUILayout.Button(UniversalInject.AudioTraceOn ? "Audio Trace: ON" : "Audio Trace: OFF"))
                { UniversalInject.AudioTraceOn = !UniversalInject.AudioTraceOn; UniversalInject.AudioTraceFilter = atlasFilter; }
                if (GUILayout.Button("Dump Sound Catalog")) UniversalInject.DumpSoundCatalog();
            }
            using (new GUILayout.HorizontalScope())
            {
                GUILayout.Label("Play Event:", GUILayout.Width(70));   // audition a Wwise event by name (from Dump Sound Catalog) on a live emitter
                previewEvent = GUILayout.TextField(previewEvent);
                if (GUILayout.Button("Play Event", GUILayout.Width(90))) UniversalInject.PlayEventByName(previewEvent);
                if (GUILayout.Button("Stop", GUILayout.Width(50))) UniversalInject.StopEventAudition();   // cut a looping "_Start" audition
            }
            bool cameraViewEnabled = PersistCameraView.Value;
            bool keepCameraView = GUILayout.Toggle(cameraViewEnabled, " Open a loaded save on the map position and zoom it was saved at");
            if (keepCameraView != cameraViewEnabled)
                cameraSettingWriteFailed = !CameraPersist.SetEnabled(keepCameraView);
            bool freeRotation = FreeCameraRotation.Value;   // as this event began: a click that changes it must not change which controls the rest of the event draws
            using (new GUILayout.HorizontalScope())
            {
                bool wantFreeRotation = GUILayout.Toggle(freeRotation, " Let the map camera turn all the way round and stay there");
                if (wantFreeRotation != freeRotation)
                    cameraSettingWriteFailed = !CameraFreeRotate.SetEnabled(wantFreeRotation);
                if (freeRotation && GUILayout.Button("Face north", GUILayout.Width(90))) CameraFreeRotate.AskNorth();
            }
            if (freeRotation)
            {
                bool turnIcons = TurnYieldIconsWithMap.Value;
                bool wantTurnIcons = GUILayout.Toggle(turnIcons, " Turn the tile yield icons with the map (off: they face north, as the game draws them)");
                if (wantTurnIcons != turnIcons)
                    cameraSettingWriteFailed = !CameraIconTurn.SetEnabled(wantTurnIcons);
            }
            if (cameraSettingWriteFailed)
                GUILayout.Label("The last camera setting change could not be saved to disk.");
            GUILayout.Space(4);
            // Unit resize / era ageing (live): the global era drives the Global Era Lab grid, so seeing both the era
            // and each ruled unit's composed size here is what makes an authoring pass verifiable without the log.
            GUILayout.Label("Unit resize — Resize Lab rules x Global Era Lab grid:");
            foreach (var l in UniversalInject.ResizeStatusLines()) GUILayout.Label(l);
            GUILayout.Space(4);
            // Strategic footprint — flatten-height LIVE OVERRIDE across all scoped districts (per-district values are
            // authored in the District Factory; this is a session-wide quick-tune. Reset returns to per-district values).
            GUILayout.Label("Strategic footprint — flatten height (live override, all scoped districts; 0.02 = flat, 1 = full 3D):");
            using (new GUILayout.HorizontalScope())
            {
                bool overriding = DistrictInject.FlatHeightOverriding();
                float h = DistrictInject.FlatHeightOverrideValue();
                GUILayout.Label(overriding ? $"override = {h:0.00}" : "per-district", GUILayout.Width(110));
                if (GUILayout.Button("-0.05", GUILayout.Width(55))) DistrictInject.NudgeFlatHeight(-0.05f);
                if (GUILayout.Button("-0.01", GUILayout.Width(55))) DistrictInject.NudgeFlatHeight(-0.01f);
                if (GUILayout.Button("+0.01", GUILayout.Width(55))) DistrictInject.NudgeFlatHeight(+0.01f);
                if (GUILayout.Button("+0.05", GUILayout.Width(55))) DistrictInject.NudgeFlatHeight(+0.05f);
                float nv = GUILayout.HorizontalSlider(h, 0.02f, 1f, GUILayout.Width(160));
                if (Mathf.Abs(nv - h) > 0.001f) DistrictInject.SetFlatHeight(nv);
                if (overriding && GUILayout.Button("Reset", GUILayout.Width(55))) DistrictInject.ClearFlatHeightOverride();
            }
            GUILayout.Space(4);
            // Injected-skin roughness — the neutral _RoughnessMap HAF paints on every injected model. LIVE:
            // dragging edits the shared 1x1 in place, so all injected units update the same frame. Drag until
            // the angle-dependent sky sheen on big flat surfaces (a ship's deck) disappears; the value persists
            // via the Factory/SkinRoughness config entry.
            using (new GUILayout.HorizontalScope())
            {
                float rq = UniversalInject.NeutralRoughness;
                GUILayout.Label($"Injected-skin roughness (sky-sheen test — drag until the wash is gone): {rq:0.00}", GUILayout.Width(420));
                float nrq = GUILayout.HorizontalSlider(rq, 0f, 1f, GUILayout.Width(180));
                if (Mathf.Abs(nrq - rq) > 0.005f)
                { UniversalInject.SetNeutralRoughness(nrq); SkinRoughness.Value = nrq.ToString(System.Globalization.CultureInfo.InvariantCulture); }
            }
            // EMPIRE TINT TEST (UniversalInject.TintTest.cs): does an injected model take its owner's first colour when its
            // part-id texture names a palette row set to "first empire"? Not saved: off at every game start.
            using (new GUILayout.HorizontalScope())
            {
                bool tt = UniversalInject.TintTestOn; int trow = UniversalInject.TintTestRow;
                bool ntt = GUILayout.Toggle(tt, " Empire tint test: do injected models take their owner's FIRST colour?", GUILayout.Width(420));
                GUILayout.Label(trow == EmpireTintRules.NoRow ? "no palette row" : $"palette row {trow} ({EmpireTintRules.RowName(trow)})", GUILayout.Width(170));
                // the slider's lowest stop names NO row: the model's own texture, to compare with the box cleared
                int nrow = EmpireTintRules.SliderToRow(Mathf.RoundToInt(GUILayout.HorizontalSlider(EmpireTintRules.RowToSlider(trow), EmpireTintRules.SliderMin, EmpireTintRules.LastRow, GUILayout.Width(120))));
                if (ntt != tt || nrow != trow) UniversalInject.SetTintTest(ntt, nrow);
            }
            if (UniversalInject.TintTestOn)
                foreach (var l in UniversalInject.TintTestLines()) GUILayout.Label(l);
            int flagModels = UniversalInject.FlagMaskModels();
            if (flagModels > 0) GUILayout.Label($"Flags in the owner's colour: {flagModels} model(s) carry a baked flag mask");
            string nationFlags = UniversalInject.NationFlagStatus();   // the Model Factory's "Nation flag on the Flag part"
            if (nationFlags != null) GUILayout.Label(nationFlags);
            GUILayout.Space(4);
            GUILayout.Label("GPU mesh buffer (live) — Shift+F8 also logs it:");
            foreach (var l in UniversalInject.MeshBudgetLines()) GUILayout.Label(l);
            GUILayout.Space(6);
            GUILayout.Label("HAF per-frame cost (5 s window; logged every minute as [FrameCost]):");
            GUILayout.Label("  " + (FrameCost.Summary.Length > 0 ? FrameCost.Summary : "measuring…"));
            if (FrameCost.Detail.Length > 0) GUILayout.Label("  top: " + FrameCost.Detail);
            GUILayout.Space(4);
            scroll = GUILayout.BeginScrollView(scroll, GUILayout.Height(320));
            if (Prober.Report.Count == 0)
                GUILayout.Label("Press \"Smoke Test\" to check HAF loaded + injected your mod (result shows here).");
            foreach (var line in Prober.Report)
                GUILayout.Label(line);
            GUILayout.EndScrollView();
            GUI.DragWindow(new Rect(0, 0, 10000, 24));
        }
    }
}
