# Code map — the HAF repository

Where things live in HAF. The repository contains both the BepInEx runtime and the installable Unity editor package;
ENCReload is a consumer and reference pack, not the editor source.

## Top level

| File | Role |
|---|---|
| `Plugin.cs` | BepInEx entry point. Config binds, the Harmony hook **registration list** (every `Hk_*` / `Uni*Hook` must be listed here or it silently never patches), the per-frame `Update()` pump, and the F8 diagnostic window. |
| `Prober.cs` | Standalone reflection prober / dev spelunking. |
| `Haf.Schema/HafModelSchema.cs` | The **shared model schema** (netstandard2.0 DLL): the fields stored identically by the editor's `ModelDef` and the plugin's `ModelEntry`, defined ONCE. Both classes **inherit** it (de-duplicated, no hot-path churn); ships next to the plugin (`ProjectReference`) — deploy both via `tools/deploy-plugin.sh`. GUID/bake/runtime-state fields stay on the two classes (divergent by design). |
| `editor/` | The authoritative installable Unity editor package: Model Factory, Labs, registry writer, packaged helpers under `Tools~`, and its compile/hand-list guards. |
| `Patches/GameBinding.cs` | Startup compatibility report + the one place each game-type NAME lives (call sites bind via `GameBinding.<Type>`, not a scattered `Type.GetType`). Resolves the catalogued game types/members HAF binds to — including hot-path structs derived from anchor members rather than guessed by name — logs `[GameBinding] OK` or a specific `NOT FOUND`, and writes `haf_bindings_report.txt` every launch. Plain `System.Reflection`, unit-tested. |
| `Patches/DialConfig.cs` | The **pure parse half of the four live `haf_*.txt` dials** (rotor trim, turn ease, terrain hug, battle turn). No Unity, no file I/O, no reflection: text in, typed config + a list of human-readable problems out. The `Poll*` methods keep the I/O and log the problems, so an unrecognised line names its own line number instead of being silently dropped. Unit-tested (`Tests/DialParseTests.cs`) with a legacy-parity oracle (`Tests/DialLegacyParityTests.cs`). Adding a dial key = one `case` + one word in that dial's `Known` list. |
| `Patches/PoseMath.cs` | The **pure per-frame pose decisions**: which clip a pawn plays and where in it. The proximity-weighted state vote (`PickState`), the attack/after/pre-move windows, the nearest-fire match, the deploy ramp and the recoil sweep. No reflection, no `Time.time`, no locking — the `Poll`/`Pose` callers still take the lock and pass the list in. **The three match radii are NOT the same** (state 4u, fire 4u, deploy 3u); read the constants before touching a call site. Unit-tested (`Tests/PoseMathTests.cs`) with a legacy-parity oracle (`Tests/PoseMathLegacyParityTests.cs`). |
| `Patches/` | The injection engine + Harmony patches (below). |
| `native/` | The C++ behind the editor package's one native plugin, `editor/Plugins/x86_64/hafkernels.dll` (Windows x86_64): the Lab probe's custom-normal encode/decode, BVH build and world transform, the reduce's edge collapse, the Workshop fuse's exposure ladders, twin census and weld classes, the Vehicle Lab reduce stage's BMesh build, double search and limited dissolve (`hafbmesh.cpp`), the PNG codec's rows, packing, checksums, composition fills and zlib compression plus SHA-256 through CNG for the FBX reader's textures (`hafpng.cpp`; `libdeflate/` is libdeflate 1.26, vendored). Built deterministically by `tools/build_native_kernels.sh`; every kernel has a managed twin in `editor/` (`HafNativeKernels*.cs` load, validate and call it). See [Building → Native kernels](Building.md#native-kernels). |
| `Tests/` | xUnit suite over the pure registry/parse/era layer. See `docs/Testing.md`. |
| `baker/` | Source/build inputs for pipeline helpers such as `glbconv/` and `reactor_silhouette.py`; packaged runnable copies are under `editor/Tools~`. The old editor-script snapshot was deleted 2026-08-21. |

## The injection engine — `UniversalInject` (one `partial class`, split by concern)

`UniversalInject` is a single `internal static partial class` spread across files (Phase-1 split, 2026-08-02).
All partials share one field set and one member namespace — the file boundaries are for navigation only, they
carry no access or lifetime meaning. To find a method, pick the concern:

| File | What's in it |
|---|---|
| `UniversalInjectPatch.cs` | The "home" file: registry load/parse/resolve/conflict-merge (`LoadRegistry`, `ParsePack`, `ParseModels`, `ResolvePacks`), unit↔entry matching (`LongestMatch`, `FindEntryForUnitDefinition`), `RearmModelRegistration`. Also the **standalone types**: `ModelEntry`, `StateSample`, `FireInstance`, `DeploySample`. |
| `UniversalInject.Inject.cs` | Skeleton registration + repoint onto our mesh (`EnsureRegistered`, `RepointMatch`, `EnsureUploaded`), body-mesh discovery/rename, `ReloadFragments`, `InjectHandProp`, and the donor-dump diagnostics. |
| `UniversalInject.Retexture.cs` | Texture-only reskin (keep vanilla mesh): `ApplyTexture`, `ApplyTextureOnly`, `GreyIsolate` (private output-layer clone so the reskin can't bleed onto the emblematic original). |
| `UniversalInject.Clips.cs` | Animated-clip plumbing: `LoadClipCollection`, `InjectClipCollections`, `ResolveAnimId` / `ResolveCollAnimId`. |
| `UniversalInject.PackTuning.cs` | `PackTuning.Parse` — the pure parse of the three pack tuning tables (`unitScales`, `eraGrid`, `formationThresholds`) over the resolved packs in load order, with a note per cross-pack interaction for the load report. |
| `UniversalInject.ScaleEra.cs` | Unit size + era aging: `CurrentEra`/era resolution, `ScaleDescriptorMeshes` (the mesh-scale engine), formation-swap-by-size, `ResizeStatusLines`. |
| `UniversalInject.Pose.cs` | Pawn creation + per-frame pose: `OnPawnAdded`, `ForceOurSkeleton`, `ApplyFreeze`, `ApplyAnimatedPose`, `PhaseFor`, `ComputePoseTime`, `StatePose` (idle/move/after/attack state machine), `DeployPoseTime`, `FireOncePoseTime`. Nested `PawnCtx`. |
| `UniversalInject.Muzzle.cs` | Turret aim + muzzle: `TurretizeAimLayer`, `MuzzleRedirect`/`CompensateDonorOffset`, `SanitizeAimLayer`/`ClearAimLayer`, `ApplyPositionOffset`, `ApplyScale`, `LogPoseHookOnce`. |
| `UniversalInject.Combat.cs` | Combat + post-load: `MaybeRespawnPostLoad` (first-instance rotor race), `ProcessFireQueues`, `TryEarlyAttackSound` (the FaceEnemy roar seam), `OnPawnDeath`/`OnBattleStarted`/`ProcessBattleCries`, `ProcessAnimStates`, `ProcessDeployState`, `TickOne`. |
| `UniversalInject.Audio.cs` | Engine/move audio: `ProcessEngineAudio`, emitter helpers, `PlaySoundTest`, `DumpSoundCatalog`. Also the Game Sound Lab plumbing: `ShouldSilenceEvent`/`EnsureSoundOverrides` (silence vanilla events from `haf_sounds.json`) and `PlayEventByName`/`StopEventAudition` (F8 audition). See `docs/Game-Sound-Lab.md`. |
| `UniversalInject.PropsBudget.cs` | What stayed behind when the district axis moved out (2026-08-21): pawn-prop registration (`RegisterPropCollections`, `TickPropRegister`), projectile overrides, `LoadAmpliAsset`/`ParseGuid4` (shared asset-by-GUID loading), the live GPU mesh budget (`ReadMeshBudget`, `DumpMeshBudget`) and the atlas dump. |
| **`DistrictInject.cs`** | **The district axis — its own static class since 2026-08-21** (was the `UniversalInject.Districts` partial). Registry (`distModels`, nested `DistrictModel`), the ISOLATE path (private leaf, per-tile channel repoint, footprint preservation, deep-clone), texture binding, the mesh strategic footprint (B&W / flatten), `DistrictApplyEntries`, the per-session reset + main-thread destroy queue. Reaches the rest of the plugin only through `using static UniversalInject` (reflection + asset helpers). |
| `DistrictInject.Scoped.cs` | The SCOPED path (was `UniversalInject.RepoDump.cs`): `PollDistrictSelectorTile` / `PollDistrictMainRows`, the reactor footprint graft, wonder cell registration, ground-material + hexagon-sculpting apply, and the `DistrictDebug`-gated repository dumps. Per-district `ScopedState`. |
| `UniversalInject.Reflection.cs` | The one member reader/writer the whole plugin funnels through: `GetMember`/`SetMember`/`MakeGuid` + the `(type,name)` member cache — a `ConcurrentDictionary`, because the sim-thread hooks read through it too (2026-08-21). |
| `ThreadDiscipline.cs` | The **declared thread discipline** for `ModelEntry`'s mutable fields (2026-08-22): `[MainThread]` / `[Locked]` / `[Concurrent]` + the reflection helpers `ModelEntryThreadTests` uses. The per-instance companion to `SessionState.cs`'s per-static lifetimes. |
| `SessionState.cs` | The **declared session-state registry** (2026-08-21): `[SessionScoped]` / `[SessionScoped(Manual=…)]` / `[ProcessLived(…)]` attributes + `SessionState.Reset(scope)`, which clears every registry-managed static collection of a scope. `RearmModelRegistration` calls the `Model` reset, `ResetDistrictSessionState` the `District` one. `Tests/SessionStateTests.cs` fails the build on any undeclared static collection. |
| `FrameCost.cs` | The per-frame cost **meter** (2026-08-21): every `Plugin.Update` call group and the pose hook (vanilla / ours, with sub-buckets) timed into named buckets, 5 s window, F8 line + `[FrameCost]` log line per minute. Pure `Format` is unit-tested. |
| `FastMember.cs` | Compiled `DynamicMethod` accessors for boxed-struct fields/properties with nested paths (`"ObjectSpace.Translation"`), numeric conversion, null = "not available, use reflection". Unit-tested on the CLR; the game's Mono is the second runtime. |
| `UniversalInject.PawnFast.cs` | The `PawnEntry` accessor set built once from the first entry (ids, translation, rotation, scale, the nine poses, the four aim slots) + the wrappers the pose path calls (`TryGetTranslation`, `SetPose`, `SetBoneRotation` …), each with its reflection fallback. |
| `UniversalInject.SubPawnScan.cs` | ONE source for "the live sub-pawns of OUR units": a targeted presentation walk (armies, squadrons, air formations, battle units), self-verified against a full scene scan once per session, 2 s cadence; the scan is the fallback. |
| `ClipRoles.cs` | The clip-role **table** (2026-08-21): `ClipRole` enum (Primary + eight state roles), `ClipBinding` (guid / collection / animId / duration), the name / log-tag / pack-JSON-key per role, `NewTable()`. `ModelEntry.Roles[9]` is built from it; every "all roles" site loops `ClipRoles.All`. Pure, unit-tested. |
| `UniversalInject.SmokeTest.cs` | The in-game smoke harness: `RunSmokeTest` (gathers live binding/registry/injection counts and logs a single PASS/FAIL line, echoed to the F8 panel), the pure **`SmokeVerdict`** (unit-tested), the per-district facts (`GatherDistrictFacts` — both tile ledgers + `DistrictTexState` texture health), and the `InjectionErrors` counter the four injection paths bump. See `docs/Testing.md`. |
| `UniversalInject.Hooks.cs` | The Harmony patch classes that call into the above: `UniRegisterHook`, `UniRepointHook`, `UniPawnPoseHook`, `Hk_MuzzleRelocate`, `Hk_AudioTrace`, `Hk_DistrictRepoint`, `Hk_AnimatedBonePoolHeadroom`, `Hk_DistrictBufferHeadroom`, `Hk_PropRegister`, `Hk_ProjectileOverride`. |

Other patch files (already separate, not part of `UniversalInject`):

| File | Role |
|---|---|
| `Patches/CombatEventPatch.cs` | Sim/presentation combat hooks: `Hk_EarlyAttackSound`, death cue, battle-start, VFX suppression, projectile stash, `FireProbe`. |
| `Patches/PivotHoldPatch.cs` | Pivot in place: `Hk_PivotMoveHold` prefix on `PresentationArmy.UpdateWaitForReadyToMove` defers the whole vanilla move start while the eased yaw turns to the next history tile (`UniversalInject.ShouldHoldArmyMove`, per unit). docs/Turn-Ease.md. |
| `Patches/FormationOverridePatch.cs` | Formation axis: pawn-count + layout override, prefab/instance pool extension. |
| `Patches/TechRequireAllPatch.cs` + `TechRequireAllRules.cs` | Technologies that need ALL their prerequisites (`haf_tech_requires_all.json`, the Tech Requires All window). A transpiler in `DepartmentOfScience.UpdateTechnologiesState` passes the current definition to the availability rule after the game's own prerequisite check. The `AddLockedTechnologyToQueue` prefix queues every missing prerequisite of a listed technology in front. The `RemoveTechnologyFromQueueAt` prefix lets the game's removal cascade survive a technology queued behind two prerequisites, including after the list is disabled, because those constraints are in the save. A postfix on `TechnologyItem.RefreshTooltips` (`Hk_TechRequireAllMark`, main thread, display only) uses the current `TechnologyInfo` snapshot for the title mark and the prerequisite names in the tooltip. `TechRequireAllRules` contains the list parser, the ALL rule, the queue plan and the texts of the mark. |
| `Patches/FacingPersistPatch.cs` | Save/load facing restore (the standard save has no facing field). |
| `Patches/YieldIconStyle.cs` + `YieldIconWindow.cs`, `editor/YieldIconRules.cs` + `editor/YieldIconFile.cs` | The map's tile yield icons restyled (`haf_yield_icons.json`, the F8 window's Yield icons dialog). `YieldIconStyle.Tick` finds the game's `FeedbacksMeshOutput` layer in the renderer's list, keeps each material's own values and sheet the first time it meets it, and every 15th frame writes the chosen disc and number values and binds a copy of the game's full sheet with the author's PNGs in their cells (off: puts the kept values back). The game holds a 64 px stand-in of the sheet until yields are drawn: nothing is made or exported from that. The rules file holds the file format, the file-to-cell matching, the pixel work and when the sheet is made again, with no game or Unity type; the restyle has no Harmony hook. docs/Yield-Icons.md. |
| `Patches/YieldIconClusters.cs`, `editor/YieldClusterRules.cs` | Small tile yield amounts as that many icons (the **Small amounts as icons** box of the Yield icons dialog). `YieldIconClusters.Step`, called from `YieldIconStyle.Walk`, paints a sheet of 35 cluster cells from the yields' icons, adds a copy of the game's layer that has only the icon pass to the game's renderer (`GetLayerIndexAddItIFN`), and replaces `FxComponentFIMS`'s type table with the game's rows plus 35 that point at that layer. `Hk_YieldClusterRecode` (prefix on `FxComponentFIMS.SetTileEncodedContent`) sends a recoded COPY of the packed tiles; the game's array is never written. The rules file holds the recode, the cell layout and the pixel work with no game or Unity type. Drill against the game's assemblies: `tools/yield_cluster_drill.sh`. docs/Yield-Icons.md. |
| `Patches/YieldIconShader.cs` + `shaders/HafYieldIcons.shader`, `.hlsl` | HAF's own shader for the yield icons of HAF's layer (the **Draw them with HAF's own shader** box). The source is the game's icon programs rebuilt from their compiled code, plus standing icons and a number written over a larger amount's icon. A game cannot compile a shader: `tools/yield_shader_build.sh --write` builds the source with a Unity 2021.3 editor into `Patches/Resources/haf_yield_icons.bundle`, which the DLL carries as a resource; `YieldIconShader.Ready` loads it from memory once, `Swap` puts it on a material of HAF's layer and puts the game's back. `tools/check-yield-shader-stamp.sh` (a push step) holds the bundle to the source through `tools/yield-shader-stamp.txt`. `YieldIconClusters.AssertMaterials` is the only caller: it sets the shader's values every walk and tells the recode whether larger amounts may go to HAF's layer. The large icons, the digits (strokes drawn in code) and that recode are rules in `YieldClusterRules.cs`. |
| `editor/YieldIconEditorWindow.cs` + `YieldIconEditorRules.cs` | The editor's **Yield Icons** window (`Tools ▸ HAF ▸ Yield Icons`): the same settings without the game running, written to the game's own `haf_yield_icons.json`. The three rule files above that live in `editor/` (`YieldIconRules.cs`, `YieldClusterRules.cs`, `YieldIconFile.cs`) are ONE source compiled into the plugin (linked in `HumankindAssetFramework.csproj`) and into the editor package, so the window reads, limits and writes the file as the game does; `editor/YieldIconPluginAttributes.cs` gives the editor the plugin's two bookkeeping attributes. The window's preview is `YieldClusterRules.PaintSheet`, the game's own painting of its cluster sheet. Drill: `tools/yield_icons_editor_unity_drill.sh`. |

## Reflection

All reflection member access funnels through **`UniversalInject.GetMember`/`SetMember`** (cached, property-first,
finds non-public), which live — with `MakeGuid` and the member cache — in `UniversalInject.Reflection.cs`.
`FormationOverride.Mem` and `FireProbe.Member` are thin forwarding aliases to `GetMember`. (`FacingPersist` keeps
its own small field-only cache, `CachedField`, for its self-contained use.)

**The cache is shared across threads.** `GetMember` is called from the sim-thread hooks as well as the main thread
(`FireProbe.Member` on `ArtilleryStrikeStarted`, `OnBattleStarted`'s contender walk, `FacingPersist.OnSave/OnLoad`),
and the members those paths touch are touched by nothing on the main thread — so the first use is always an insert.
The cache is therefore a `ConcurrentDictionary` (2026-08-21; it was a plain `Dictionary` annotated "main-thread
only", a freeze-class race). Do not replace it with a `Dictionary` + "main thread only" comment again.

## Conventions

- **A new Harmony hook only fires if it's added to `Plugin.Hooks` in `Plugin.cs`** (since 2026-10-12
  `Tests/HookListTests` fails the build on a `[HarmonyPatch]` class left out, a stray entry or a duplicate) — a missed registration
  is silent. The load line reports `patched/total` counting the methods actually patched (not "didn't throw").
- Adding a **registry field**: the fields stored identically by both classes are the **shared
  `Haf.Schema.HafModelSchema`** — add it there ONCE (default = the field initializer) and both `ModelDef` (editor) and
  `ModelEntry` (plugin) inherit it (compiler-enforced, can't drift). The plugin's primary parse is **generic**
  (`m.ToObject<ModelEntry>()` in `ParseModels`), so a name-matching field maps automatically; only the GUID arrays
  (`skel[]` → `sa/sb/..`) and `position` (Vector3 — Newtonsoft chokes on it, stripped + re-pinned by hand) are explicit.
  What still hand-syncs: the **regex fallback** (malformed-JSON path) hand-lists every field — add the matching
  `Regex.Matches` line there. **Then run the drift guard:** `bash tools/check_schema_parity.sh` — it fails
  loudly if the fallback lags the shared schema or the GUID hand-lists, or reads a key the baker never writes.
- `ModelEntry` **inherits** `Haf.Schema.HafModelSchema` for the shared fields (de-duplicated via inheritance, no
  hot-path churn); the POCO *decomposition* split is still declined. Keep runtime-state / divergent-GUID fields on
  `ModelEntry` itself.
