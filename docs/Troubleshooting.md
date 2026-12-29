# Troubleshooting HAF

Start here when you know the **symptom**, but not which HAF subsystem owns it. This page is a router: it points to
the maintained diagnosis and fix instead of copying detailed recipes that would drift from their source.

## Start with evidence, not settings

Before changing a bake or registry field, check these surfaces in order:

| Evidence | What it tells you |
|---|---|
| **Unity Console** immediately after Save/Bake | Whether authoring succeeded, which helper/path was used, and the first actionable failure. |
| **Ship Status** (`Tools ▸ HAF ▸ Ship Status`) | Whether the baked assets or registry are newer than the bundle the game is actually loading. |
| **F8 → Smoke Test** in-game | Whether HAF loaded, its hooks resolved, the registry parsed, assets registered, and live pawns/districts use them. |
| `BepInEx/config/haf_load_report.txt` | Which packs loaded, their order, skipped dependencies, conflicts, declared overrides, and model counts. |
| `BepInEx/LogOutput.log` | The detailed runtime failure and the model, pawn, hook, or asset it belongs to. |
| `BepInEx/config/haf_bindings_report.txt` | Whether a Humankind update renamed a reflected type/member that HAF needs. |

The most common wasted cycle is editing the model when the game is still loading an old bundle. Check Ship Status
before changing geometry.

## Installation and authoring tools

| Symptom | Go to |
|---|---|
| Mod Editor stops at **Application Version** with `There is an error in XML document (2, 10)` | [Repair the Mod Editor `version.xml`](Mod-Editor-Version-XML-Recovery.md). A project path in the numeric `Build` field is the known cause; do not upgrade Unity to compensate. |
| A model opened from an **`.fbx` in the Model Cutter or the Model Fuser is one flat colour**, or the texture list says `none (a flat colour)` for a material that has a `Base_color` picture in the folder | The FBX names no colour texture for that material. Since 2026-12-29 the door finds a colour picture named like the material's other textures and asks for the texture folder at the first conversion: [FBX files in the Model Cutter and the Model Fuser](Editor-Tools.md#fbx-files-fbx-in-the-model-cutter-and-the-model-fuser--converted-at-the-door-textures-picked). For a material that names no texture at all, pick the file with **…** in its row and press **Re-convert**. |
| Package Manager shows HAF, but **`Tools ▸ HAF` is missing** or Unity reports compile errors | [Installation → What a correct install looks like](Installation.md#what-a-correct-install-looks-like), then [Updating the tools](Installation.md#updating-the-tools). |
| A parity run (`bash tools/blender_parity.sh`, the Bake Tests row *Do the C# ports still match Blender?*) says `[SKIP] ... drill` with `no usable Blender record ... STALE` | Someone set `HAF_ORACLE=replay`: the parity drills were asked to replay a record of Blender instead of running it. Unset it (the parity mode's default is `live`, Blender runs) or refresh the record with `bash tools/refresh_blender_oracle.sh`. The push gate runs no parity drill since 2026-10-30, so a push never says this. See [Testing](Testing.md#the-fast-gates--two-lanes-checksh-and-ci). |
| A push says `[SKIP] parity stamp` with `parity stamp STALE` (or `no parity stamp`) and names files | A Blender script, a ported `editor/*.cs` or a drill fixture changed since the last parity PASS, so the claim that the C# ports still match Blender is untested. Run `bash tools/blender_parity.sh` (or the Bake Tests row *Do the C# ports still match Blender?*), commit the `tools/parity-stamp.txt` it writes beside the change, and push again. `HAF_ALLOW_SKIP=1 git push` pushes without the claim, meaning it. See [Testing](Testing.md#the-fast-gates--two-lanes-checksh-and-ci). |
| A Fuse, C# Vehicle Lab probe or reduce is **slower** than it was, or the Lab's Console line says `kernels managed (hafkernels.dll answered version N, expected M)` | **Restart Unity after a native DLL update**, including an update that keeps the ABI version: the editor can retain either an incompatible DLL (managed fallback) or an older compatible native implementation. A C# Vehicle Lab probe in the same session logs the backend and fallback reason. A missing DLL, unsupported host or `HAF_NATIVE_KERNELS=0` needs the corresponding package, Windows x86_64 host or launch-setting correction; a restart alone does not fix those causes. Workshop Probe stays managed. See [Editor-Tools](Editor-Tools.md) and [Building → Native kernels](Building.md#native-kernels). |
| After fusing, a triangle of a sail (or of any thin part with two skins) is **lit from the wrong side**: bright on the shadow side, dark on the lit one, usually at a corner where the two skins meet | In the Model Fuser tick **Fix corners lit from behind** (0.5.7, off by default) and fuse again, then Generate again in the Vehicle Lab. A vertex shared by a face the fuse turned and one it kept gets one normal for both; ticked, the fuse gives the corner its own. The report (`<output>.glb.fuse-report.txt`) has a `normals:` line per group that counts such corners whether the box is ticked or not. A patch that stays with the box ticked has one of three causes: its normal stands between 90 and 120 degrees from the face, which the fuse leaves alone (a smooth normal on a sharp crease looks the same); the faces themselves are wound the wrong way (the group's `rewound by part:` line, and [Editor tools](Editor-Tools.md) on what the fuse turns); or two skins pass through each other in the download. |
| A part of the model (ropes, rigging, a flag pole) is **missing in the Model Cutter / Fuser preview** and from the fused model, and its row reads `skipped: Only TRIANGLES primitives can be split safely` | Before 2026-12-19 a part that carried a lines primitive beside its triangles was refused whole (a Sketchfab `.glb` of an `.obj` with loose `l` lines does this; the geometry IS in the file). Update the tools: the part is then read as its triangles, drawn, and takes Split and group letters like any other; its row ends with `+ N point/line primitive(s) not drawn` (a window left open across the update probes again by itself). If you put an ✕ on that row, remove it in the file where you made it - on a split output, open that output in the Fuser and remove it there, or a new Split carries it onto the part again - then give the part a letter in the Fuser. A row that is still skipped holds points or lines only (nothing to draw), or something besides triangles, points and lines (a triangle strip or fan). See [Editor Tools → Model Cutter and Model Fuser](Editor-Tools.md). |
| The Model Fuser or Cutter says **Probe failed: …** | The Console holds the exception with its stack trace (since 2026-10); keep the **first** one. `Specified cast is not valid` from a `ConditionalWeakTable` was a Unity-Mono failure fixed by [PR #208](https://github.com/sswelm/HumankindAssetFramework/pull/208) on 2026-10-27. Update to a revision containing that fix, then restart Unity; follow [Updating the tools](Installation.md#updating-the-tools), and advance the tag/revision if the package is pinned. |
| The **game crashes while a save loads** and Player.log repeats `[Buffers] drop watch: Specified cast is not valid` before `Crash!!!` | The plugin built before 2026-11-05 kept its drop-watch records in a `ConditionalWeakTable`, which Unity's Mono empties under the running game (the same cast failure the editor's probes had in 2026-10). Deploy the current plugin (`dotnet build HumankindAssetFramework.csproj -c Release`, then `bash tools/deploy-plugin.sh`); the F8 overlay shows the build date. |
| HAF cannot find Blender or a conversion helper | [Installation → Blender helpers](Installation.md#blender-helpers) and [Factory settings](Factory-Manual.md#settings--game--blender-path-foldout-at-the-top). Packaged scripts live under `Tools~`; only `blender.exe` is external. |
| Bake fails, produces zero vertices, or reports an import/conversion error | [Factory Manual → Troubleshooting](Factory-Manual.md#8-troubleshooting). Keep the **first** Console error; later Unity errors are often consequences. |
| A model is invisible, see-through, microscopic, enormous, grey, or oriented incorrectly | [Factory Manual → Troubleshooting](Factory-Manual.md#8-troubleshooting) owns the symptom table and corrective bake fields. |
| Vehicle Lab animation works, but the baked vehicle is flat, all black, or has scrambled material regions | [Textures → Failure catalog](Textures.md#failure-catalog--match-your-symptom). Use Auto/Multi and make a control bake with **Reduce to ~tris = 0** before editing textures. |
| The preview or registry changed, but the game did not | Use the [change-to-action matrix](Authoring-State-and-Deployment.md#change--required-actions): baked assets need a mod build; saved runtime settings need a game relaunch. Then use [Ship Status → The trap it closes](Ship-Status.md#the-trap-it-closes) for the Bake → Build boundary. |

## Textures and materials

Use [Textures → Failure catalog](Textures.md#failure-catalog--match-your-symptom) for pale/washed output, white
parts, silver or collaged panels, blurry atlases, missing skins, non-[0,1] UVs, poisoned previews, and magenta UI
images. That page also distinguishes a **baked atlas problem** from a runtime PNG re-skin problem.

Treat the three preview surfaces differently: Vehicle Lab checks rigging (Checker overrides materials), the post-Bake
Factory preview checks atlas mapping but uses editor lighting, and the game is authoritative for final appearance.

If the model is otherwise correct, do not change skeleton or scale fields to fix a texture symptom.

## Animation and skeletons

| Symptom | Go to |
|---|---|
| Model is rigid, rests in the wrong pose, pauses each loop, wobbles, or parts fly apart | [Animation Pitfalls → Symptom index](Animation-Pitfalls.md#symptom-index). |
| Converted rigid-part vehicle has crossed legs, wrong pivots, or no authored wheel/turret motion | [Factory Manual → conversion troubleshooting map](Factory-Manual.md#165-troubleshooting-map-symptoms--cause). |
| A few track links of a big deploy-converted vehicle stand still while the rest crawl past them, or hang off the track one link behind their place and swing at the wheels (a rig over the bone wall, baked before 2026-11-09) | Two fixes on 2026-11-09 (the merged links' vertex group named no bone; then the bone budget merged a link's pin onto the previous link instead of its own pad): re-bake the entry; the deploy conversion runs again (about two minutes for the T-62). Background: [Animated Models → bone budget](Animated-Models.md). |
| Borrowed donor clip plays at the wrong height/axis, freezes, or moves the wrong bones | [Donor Clip Flight → Failure catalog](Donor-Clip-Flight.md#failure-catalog-what-each-symptom-means). |
| The first pawn uses the donor/wrong skeleton or animation works only after a reload | [Animated Runtime → wrong-skeleton net](Animated-Runtime.md#8-the-wrong-skeleton-net-and-why-it-must-be-armed-before-the-first-pawn). |

Animation failures are usually contract failures, not random import failures: clip selection, bind pose, unit scale,
bone order, or the default rotation-only bake. Follow the linked catalog before adding runtime compensation.

## Packs, conflicts, and “nothing loaded”

Open `haf_load_report.txt` first, then use [Multi-Mod → The load report](Multi-Mod.md#the-load-report).

| Report line / symptom | Meaning |
|---|---|
| Pack absent | Wrong `haf_packs` location/name, unreadable JSON, or the game is using another install. |
| `SKIPPED` dependency | A required `modId` did not load; fix the dependency or its identity first. |
| Duplicate `modId` | Two packs claim one identity; the later pack is rejected. |
| Undeclared conflict | Two packs target one `pawnDescription`; first-loaded wins until an override is declared. |
| New field appears ignored | Compare the pack's `schemaVersion` with the implemented version printed in the report; update HAF if the pack is newer. |

Do not debug a skipped pack's model assets: none of its entries reached registration.

## Feature-specific symptoms

| Symptom | Owner |
|---|---|
| Formation count/layout is unchanged, duplicated, or capped | [Formations → Troubleshooting](Formations.md#troubleshooting-read-bepinexlogoutputlog). |
| District model or texture never appears | [District Visuals](District-Visuals.md) for the isolate path; [District Dedicated Visual](District-Dedicated-Visual.md) for scoped/strategic footprints. Run the F8 Smoke Test because it reads both district ledgers. |
| Unit/creature WAV does not play | [Factory Manual → Unit sounds](Factory-Manual.md#13-unit-sounds--engine-audio--the-sound-catalog) and [custom sound files](Factory-Manual.md#14-custom-sound-files--per-clip-volume--the-sound-studio-window). |
| A game-wide Wwise override does not apply | [Game Sound Lab](Game-Sound-Lab.md); audition the exact event name from F8 before authoring the override. |
| A technology in the Tech Requires All list still unlocks on one prerequisite | Search `BepInEx/LogOutput.log` for `[TechAll]`. Three `hooked DepartmentOfScience…` lines at launch mean the patches attached; `N technologies need ALL prerequisites` means the list was read (it is read once, at the first research update: **relaunch** after a Save). No count line: the file is missing from `BepInEx/config`, or `[Technologies] TechRequireAll` is `false`. `is not used:` names a broken file; `listed name(s) are not technologies in this game` and `fewer than two prerequisites` name entries with no effect. A technology already in the research queue when the list was added keeps its place. No mark on the tech screen for a technology that does lock: a fourth line, `hooked TechnologyItem.RefreshTooltips`, means the display hook attached; `the tech screen's mark is off` names what a game update changed (the rule itself is not affected); `[Technologies] TechRequireAllMark` may be empty. See [Editor Tools → Tech Requires All](Editor-Tools.md#utilities-diagnostics--safety). |
| The tech screen draws a slanted line between two technologies where the Tech Tree window shows an elbow or a vertical line | The window draws the links as the game draws them WITH the plugin. Search `BepInEx/LogOutput.log` for `[TechLink]`: `hooked TechnologyScreen_Links.Link.RebuildCurve` at launch, with no `hook 'Hk_TechLinkRoute' failed to apply` after it, means the patch attached, and the first rerouted link is named once. `NOT found` or `the tech screen's links stay the game's own` means a game update changed the link's code; `routing a link failed` names a failure on one link, which then got the game's line; `[Technologies] TechLinkElbows = false` in the plugin's `.cfg` switches it off by choice (the links are built when a game is loaded: a change shows after the next load). Two cards that overlap always get the game's line. |
| A technology's image on the tech screen lies over the card beside it | Move it: in the Tech Tree window select the technology and set the **Offset** under its Image (X to the right, Y down, in the game's units), or hold Shift and drag the card. Save, then relaunch the game. [Editor Tools → Tech Tree](Editor-Tools.md#utilities-diagnostics--safety). |
| An image is moved in the Tech Tree window but not in the game | The window shows the tree as the game draws it WITH the plugin. Search `BepInEx/LogOutput.log` for `[TechArt]`. `hooked TechnologyItem.Bind` at launch, with no `hook 'Hk_TechCardArt' failed to apply` after it, means the patch attached. When the first tech screen card is bound (as a game loads) the list is read and counted: `1 technology has the image of its tech screen card moved, scaled or mirrored`, or `N technologies have the image of their tech screen card moved, scaled or mirrored`. The list is read once per launch: **relaunch** after a Save. No count line: `haf_tech_card_art.json` is missing from `BepInEx/config` (Save in the Tech Tree window deploys it), it holds no offset, or `[Technologies] TechCardImageOffsets` is `false` (the file is then not read). `is not used:` names a file that could not be parsed, `could not be read` one that another program held at that moment, `entries … not an offset` what was left out of it. `the images of the tech screen's cards stay where the game has them` means a game update changed the card: every image is the game's until HAF follows. `moving, scaling or mirroring the image of a tech screen card failed` names one card that kept its place and its picture as they were (a failure while mirroring: its place is the new technology's, its picture as it was); `bound before its images had a transform` names one card that kept its place. `have no texture scale in this game version`: images are moved but not mirrored until HAF follows the game. |
| A link to a technology left of its prerequisite disappears while scrolling | HAF also patches `TechnologyScreen_Links.RefreshViewport` to keep rerouted paths visible. Check for `[TechLink] hooked TechnologyScreen_Links.RefreshViewport` and no `hook 'Hk_TechLinkViewport' failed to apply` afterward. `[Technologies] TechLinkElbows = false` gives the game's paths back when the links are next built (the next load), and the game's culling with them: a path the plugin already drew stays visible until then. |
| A loaded save opens on the capital, not where it was saved | [Camera-Persistence → If a load opens on the capital anyway](Camera-Persistence.md#if-a-load-opens-on-the-capital-anyway): the save has no view yet (made before the feature, without HAF, or with the switch off), or the box in the F8 window is cleared. |
| I want every load to open on the capital again | Press F8 in a loaded game and clear **Open a loaded save on the map position and zoom it was saved at**, or set `PersistCameraView = false` under `[Factory]` in `community.humankind.haf.cfg` with the game closed. See [Camera-Persistence → Turning it off](Camera-Persistence.md#turning-it-off). |
| The map keeps turning and does not spring back, and I want the game's own rotation | That is [free map rotation](Camera-Rotation.md), on by default. Press F8 in a loaded game and clear **Let the map camera turn all the way round and stay there**, or set `FreeCameraRotation = false` under `[Factory]` in `community.humankind.haf.cfg` with the game closed. See [Camera-Rotation → Turning it off](Camera-Rotation.md#turning-it-off). |
| On a turned map the tile yield icons sit off their tiles, lag behind the map, or flicker | HAF turns the icons with the map ([Camera-Rotation → The yield icons](Camera-Rotation.md#the-yield-icons)); this has not been seen in the game yet. Close the game, set `TurnYieldIconsWithMap = false` under `[Factory]` in `community.humankind.haf.cfg`, and start it again: the icons are then drawn by the game alone, facing north. Please report what you saw and at which heading. |
| On a turned map the tile yield icons are upside down or sideways | They face north, as the game draws them: `TurnYieldIconsWithMap` is `false`, or `FreeCameraRotation` is off, in `community.humankind.haf.cfg`. Both are on by default. |
| Frame time grows or the game stutters | [Performance → When a number grows](Performance.md#4-when-a-number-grows); diagnose the named F8 bucket rather than estimating from code. |
| The console says "... using Blender because ..." | Expected for a case the tool names: the probe, Generate, the model prep and the deploy conversion each name what they hand to Blender, for example a skinned or animated `.fbx`, the source-skeleton fast path, or a placement on bone-hung meshes (the rig route says "using Blender's FBX route because ..."; a `.blend`/`.obj` probe uses Blender without a line). If the reason reads "the C# ... failed (...)" or "CRASHED", that is a bug: report it with the model. See [Capabilities → What runs without Blender](Capabilities.md#what-runs-without-blender-updated-2026-11-08). |
| A push says `[SKIP] TechRequireAll game drill` with `Managed dir not found` | The gate's drill of the TechRequireAll hooks reads the installed game's assemblies and did not find them at the default Steam path. Set `HK_MANAGED` to `<Humankind>/Humankind_Data/Managed` (the folder that holds `Assembly-CSharp.dll`). On a machine without the game, `HAF_ALLOW_SKIP=1 git push` pushes without that claim. See [Testing](Testing.md). |
| A push says `[FAIL] TechRequireAll game drill` after a Humankind update, on a change that does not touch the hooks | The update changed a method the hooks patch, so the feature is broken in the game too. Run `bash tools/tech_requires_all_game_drill.sh` by hand to see which check fails, and `bash tools/check-bindings.sh` for the bindings; fix the hooks first. `HAF_ALLOW_SKIP` does not pass a FAIL. |
| A push says `[SKIP] tech link game drill` | The drill of the tech screen's link hook needs the installed game (`HK_MANAGED`, as above) and a Unity 2021.3 editor (`UNITY=<...>/Editor/Data`): it runs on Unity's Mono only, because .NET Framework cannot compile the game's link method. `HAF_ALLOW_SKIP=1` pushes without it. |
| A submarine is still found by a land unit's detection with `haf_naval_stealth.json` in place | Search `BepInEx/LogOutput.log` for `[NavalStealth]`. `hooked 11 detection reads in 9 methods` at launch means the patch is in; the next line says what the file was read as, or why it is not used (a wrong value switches the whole file off and names the line). `NOT hooked` means a game update changed the stealth rule: the feature is off and the game's own rule runs. A unit name that is no unit of the game is named once, when a game session starts. The file is read at launch only. See [Naval-Stealth-Detection](Naval-Stealth-Detection.md). |
| The Intelligence screen shows no second number | It is shown only where the naval value is above 0, for the view the screen's switch selects (your detection, or the hostile one). An empty `[Stealth] NavalStealthPinFormat` hides it. `[NavalStealth] the Intelligence screen shows no naval values` in the log means a game update changed a widget: the rule itself still runs. |
| A push says `[SKIP] naval stealth game drill` | The drill of the naval stealth hooks needs the installed game (`HK_MANAGED`, as above) and a Unity 2021.3 editor (`UNITY=<...>/Editor/Data`): it runs on Unity's Mono only. A `[FAIL]` after a Humankind update, on a change that does not touch the hooks, means the update changed a method the hooks rewrite, so the feature is off in the game too until the hooks follow. |
| The push gate takes far longer than its usual ~14 minutes, its regression step alone minutes | Time `bash.exe -c :` against `sh.exe -c :` from PowerShell; if bash is ~10x slower, **reboot** (a stuck per-file state on `Git\usr\bin\bash.exe`, seen 2026-11-08). See [Building](Building.md#tests). |
| Several unrelated features break after a Humankind update | [Testing → Headless binding drift check](Testing.md#headless-binding-drift-check-toolscheck-bindingssh--for-game-updates), then inspect `haf_bindings_report.txt`. |

## Still stuck: the minimum diagnostic packet

When reporting a problem, include:

1. The **first** Unity Console or `LogOutput.log` error, with its preceding HAF line.
2. The relevant `haf_load_report.txt` pack block.
3. The F8 Smoke Test summary and, after a game update, the missing lines from `haf_bindings_report.txt`.
4. Pack `modId`, model resource name, target `pawnDescription`, and whether the entry is static or animated.
5. What changed since the last known-good result: package update, re-bake, mod rebuild, registry-only edit, or game update.

That packet distinguishes authoring, packaging, load resolution, engine binding, and live injection without asking
someone to reproduce the entire project.
