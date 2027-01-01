# Capabilities — what the Factory does (proven in-game)

This is the detailed capability reference, including engine constraints and known limitations. It records what HAF
can do; it is not an ordered tutorial. Start with [Getting started](Getting-Started.md) to build something, or use the
[Factory Manual](Factory-Manual.md) to look up controls.

## Models and visible behavior

- **Animated custom models — a first, now one-click.** A **quadcopter drone** injected onto a land-vehicle unit renders
  full-size and textured **and spins its own propellers from its own baked animation** — no engine mod, no GPU-skinning
  hang. Authored in the **Animation Lab** (Tools ▸ HAF ▸ Animation Lab, docked beside the Factory — the Factory owns the
  model, the Lab owns the animation) and a single Bake does it all: Blender slims the rigged model (keep armature +
  chosen clip, strip to the chosen bones, auto-clamp the frame range), then it bakes an Amplitude `Skeleton` +
  `ClipCollection` + atlas and writes the registry; at runtime the clip is registered and a `PawnManager.AddPawnEntry`
  hook drives the pawn's pose onto it — normalized by clip duration so it plays at real speed. Works for **any number of
  instances**. Clip/bone/hide-donor fields are **Pick-driven** (read from the model's glTF + the plugin log).

- **STATE-DRIVEN characters (2026-07-19, verified in-game):** a model can play different clips per state — Idle
  standing, a Movement loop while traveling (the Combine soldier RUNS), an optional After-movement one-shot on
  stopping, an ATTACK clip when the unit actually fires (hooked into the game's per-pawn ranged-fire sequence, with
  an Attack-repeats knob that loops a short pop into sustained fire — runtime-only, no re-bake), and a COMBAT-IDLE
  stance while the army is locked in a battle. Priority attack > move > after > combat > idle. Configured in the
  Animation Lab (State-driven toggle + five clip pickers); all roles bake against one shared skeleton in a single
  pass; the runtime switches the pawn's Pose0 clip from a ~20×/s state poll that samples map armies AND
  battle-deployed units (a battle spawns a second presentation unit per combatant on its combat tile).
- **A full HUMANOID character from a raw auto-rig (2026-07-19).** A Sketchfab **Combine soldier** (62-bone ValveBiped)
  replaces a vehicle unit: right-sized, upright, head on, **turning with movement**, idling on its own clip, and still
  launching its kamikaze-drone projectile. Enabled by the automatic **raw-rig conversion** (Factory-Manual §16):
  auto-rigs whose clips *assemble the body from a scrambled rest via location keys* — unplayable through the
  default rotation-only bake — are **rest-normalized and visually re-baked** at bake time (assembled pose becomes the
  rest; the whole clip re-derived as pure rotations, in-bake verified), plus unit-clean export, topological bone
  renaming (the engine sorts bones alphabetically and needs parents first), and no-op root collapse. Verified with a
  **litmus rig** (12-deep chain of cubes) that exonerates the runtime for clean rigs.
- **A district's building — model, texture, AND its own strategic footprint (2026-08-15).** A custom district renders
  your 3D building on every tile it's built (other districts untouched), and — zoomed out to the strategic map — shows
  **that same building as its footprint** instead of a generic decal, optionally **black-and-white** and **flattened to a
  sheet**. The close-up↔strategic fade is a per-element GPU render-feature gate (not a camera swap), so the mesh is simply
  kept drawing in every zoom band. Any district **migrates onto the scoped render path with one Bake**, multiple custom
  districts **coexist independently**, and composed "pizza" districts (a building + a grove) render with **alpha-cutout
  foliage** past the 255-primitive cap. All settings are authored per-district in the **District Factory**. Deep dive:
  [District-Dedicated-Visual.md](District-Dedicated-Visual.md).
- **Deploy-when-stopped — a model that reacts to *movement*.** Tick **Deploy when stopped** and the model **plays its deploy
  clip forward** when the unit stops (e.g. an M114 howitzer's trail legs spread + barrel elevates) and **snaps folded** while it
  travels — a per-unit *held state* driven by movement, not an event. It reuses the fire-on-attack sim→presentation bridge but
  triggers off the unit's **actual render-position change between polls** (real tile traversal), so it's concurrency/AI-safe
  (only *visible*, our-model units). **Rest holds deployed, folds instantly** — two hard-won details: (1) detect travel by
  position delta, NOT the game's `IsMoving`/`IsAnyPawnMoving` (the wait-to-idle/turn settle after stopping reads as "moving" and
  drops the deployed pose) — the settle doesn't move the tile, so a position check is instant to fold *and* settle-immune; (2)
  the pose sampler does `Mathf.Repeat(Time,1)`, so poseTime **exactly 1.0 wraps to 0.0 = the folded frame** — the deploy target
  is clamped to 0.999 (and bake `deployPoseTime` ≤ 0.99) so it holds the last real frame. **Gradual + tunable:** the
  deploy ramps at the clip's authored speed × a **Deploy speed** slider; **Deployed pose time** sets how far it opens (also the
  live barrel-angle knob when the clip is baked with an over-range elevation). **Real deploy clips from rigid-part-animated
  models:** `Tools/deploy_convert.py` converts a model animated by *moving parts* (node transforms, no skinning — common in
  Maya/Sketchfab exports) into a bone-per-part skinned armature the bake can consume: strips soft-skinned crew (they collapse the
  bake), retargets the trail-leg spread (scale) and barrel elevation (amplify past the source's max), and — critically — **binds
  the mesh at the rest frame** so it isn't baked pre-posed and double-deformed. Args: `in out start end strip readyFrame legScale
  barrelScale [recoilSrcStart recoilSrcEnd step mag arcR]` (all recoil-shape knobs are script args, not Factory sliders — only
  **Recoil speed** is in the GUI). **Donor-aim override:** artillery donors aim their barrel via a procedural
  `PawnEntry.BoneRotation` layer that twisted the injected barrel; the pose hook zeros it so only our clip drives the skeleton.
  *(Known limitation: the Factory's static **preview** shows the folded bind pose, not the deployed pose — judge the result
  in-game.)* See [Firing-On-Attack.md](Firing-On-Attack.md).
- **Deploy + recoil on ONE model (kickback-on-fire).** Deploy-when-stopped and Fire-on-attack now combine on a single clip — no
  multi-clip system. Author the clip as `deploy [0 .. deployPoseTime]` + `recoil tail [deployPoseTime .. 1]`; at rest it holds the
  deployed pose, and when the unit **bombards** the pose hook sweeps once through the recoil tail (per-instance — only the gun that
  fired), then returns to the deployed hold. The **Recoil speed** slider (`recoilSpeed`, runtime) tunes how fast the kick plays.
  **The real slide:** by default the clip bake keeps per-bone **rotation only and discards per-bone translation** (verified:
  animating a bone to slide left its baked position bbox unchanged). Tick **Keep bone translations** and the source's authored
  hydro-pneumatic *slide* bakes and plays as true translation (verified on the M114, 2026-07-26 — see
  [Factory-Manual.md](Factory-Manual.md) ▸ "THE REAL KICKBACK"). For a source with no authored slide,
  `deploy_convert.py` fakes one with an **FK-arc** — a hidden far-pivot `RecoilArm` bone the tube hangs off, rotated a few
  degrees so the tube swings on a long arc that *reads* as a near-straight backward slide (the arm's rotation bakes; FK rebuilds
  the motion). It keeps a slight swing — a perfectly straight glide is NOT reachable this way (counter-rotating to straighten it
  needs translation → the default bake drops it → the model explodes; that is what Keep bone translations is for). A plain rotation muzzle-jolt is the simpler fallback. See [Firing-On-Attack.md](Firing-On-Attack.md).
- **A reduced model keeps its texture in place (Vehicle Lab, 2027-01-01).** With a reduce dial's **texture**
  box ticked, that group's cut counts how far the picture slides and carries the shading stored in the file, so plating and planking stay straight.
  Off by default, C# Generate only. See [Vehicle-Lab-Quickstart](Vehicle-Lab-Quickstart.md#keep-the-texture-in-place).
- **The whole gun rolls back when it fires (Vehicle Lab, 2026-12-28).** The Lab's **Roll back (fraction of tube)** adds
  the carriage's own travel to the `Recoil` clip: the model rolls back on its wheels, stands a moment and rolls forward
  again to where it stood, the wheels on the ground turning by the distance. It is the barrel's FK-arc applied to the
  whole rig: a hidden far arm (`RootRoll`) carries a second body bone (`RootRollBody`) and everything on it, so the
  motion is rotation only. Works alone or beside the barrel's recoil. Measured in the generated file and after the
  bake's rig step; not run in Unity, not seen in game. See [Vehicle-Lab-Quickstart.md](Vehicle-Lab-Quickstart.md), *The whole gun rolls back when it fires*.
- **Fire-on-attack — a model that animates when the unit *fires*.** Tick **Fire on attack** and the baked clip plays
  **once, on the combat action**, instead of looping: the model rests, then plays a single pass the moment the unit
  attacks and returns to rest. Proven with a **howitzer whose barrel elevates only when it bombards**. The plugin
  subscribes to Humankind's own combat event bus (`SimulationEvent_ArtilleryStrikeStarted`), matches the firing unit's
  `UnitDefinition` to the injected model, and triggers a single `0→1` playthrough of its clip — re-entrant, so rapid fire
  restarts cleanly. Author the clip to start *and* end at rest. Extensible to bombers (`AirStrikeStarted`) and melee
  (`BattleStarted`) the same way. See [Firing-On-Attack.md](Firing-On-Attack.md).
- **Multiple static models live**, each added with no new code: a **Zeppelin**, an **LCAC Hovercraft**, and a
  fully-textured **USS Zumwalt stealth cruiser** (first textured naval-combat unit) — correct orientation, correct skin,
  sitting at the waterline.
- **Match the donor to your model.** A model rides a donor unit's skeleton + animation, so pick a donor whose *moving
  parts* match yours: a custom **helicopter** body (modelled rotor-less) borrows the donor's spinning rotor for free; a
  drone/ground model wants a donor with **no animated sub-parts and a full idle/move animation set** (a land vehicle is
  ideal). The one thing injection **can't** do: *remove* a donor's *animated* sub-part (a rotor, spinning wheels) — those
  are baked into the pawn at spawn. But it **can** give your model **its own** animation (see the animated bullet above),
  which overrides the donor's. And for a **static** model that only suffers the donor's *whole-body* idle/move bob (e.g. a
  rigid airship on a hovering drone donor), the **Freeze donor animation** runtime flag pins the donor's pose so the mesh
  holds rigid while still gliding tile-to-tile — no re-bake. Choose the donor accordingly; see the drone case study in the docs.

## Geometry, materials, and textures

- **Any number of materials — GLB *and* FBX, STATIC and ANIMATED.** A model with N materials (the Zeppelin has 4; the
  AH-1 Cobra has **51**; the M114 howitzer has 6) is packed into one atlas and each sub-mesh's UVs are remapped into its
  rect — no per-model code, no material cap. The `glbconv` converter emits per-material `usemtl` groups + a `.mtl` (and an
  8×8 solid-colour swatch for any flat, textureless material) so a **multi-material GLB keeps its per-material split**,
  just like FBX. The **animated** path supports this too now (it was single-material only before — an open model like a
  towed gun would texture its wheels/legs/barrel wrong): `rig_anim.py` keeps the material slots, the atlas packs them, the
  skinned mesh's UVs are remapped per-submesh then merged to one draw. For animated bakes, **Material mode** selects a
  single texture or packs an atlas when multiple albedos are available. Near-black UV dead-zones are filled neutral.
  Tick **Keep black** to preserve dark materials such as rubber tyres and glossy canopies.
  **Tint Flag in owner's colour** (animated and static bakes, seen in the game on a static bake on 2026-12-15) bakes
  parts marked **Flag** pale with a mask texture. The game multiplies the masked areas by the owning empire's first
  colour. Parts marked **Banner** use the owner's colour in either setting, and that colour alone: the bake paints
  them plain white, so no picture shows under it (2026-12-27; [Factory Manual](Factory-Manual.md)).
  **A nation's own flag on the Flag part** (static bakes; seen in the game 2026-12-16): tick the
  Model Factory's **Nation flag on the Flag part** and a unit of that model shows the flag of the nation that owns it -
  the picture set for that nation in the editor's Nation Flags window, kept in the pack. The bake puts the picture's
  left edge at the flagstaff, with a box to mirror it by hand. If the game cannot show the picture, the Flag part uses
  its baked appearance. The nation picture applies only to the Flag part
  ([Factory Manual](Factory-Manual.md), [Editor Tools](Editor-Tools.md#nation-flags--tools--haf--nation-flags)).
- **Heavy or single-sided/CAD meshes, handled.** A built-in **vertex reducer** (Blender quadric decimation, per-object
  so thin parts survive) shrinks oversized models to fit the engine's shared mesh buffer. A **winding fix** rewinds
  faces outward so single-sided / CAD "sketch" meshes render single-sided instead of culling to invisible (e.g. a
  hovercraft skirt); a **double-sided** toggle is the heavier fallback for genuinely non-convex thin shells (a mixed
  model — convex hull + non-convex fans — can use both). And **height-gradient UVs** map a simple vertical-gradient albedo by
  height (black skirt low, grey hull high) so an untextured CAD model gets a usable skin without UV-unwrapping.
- **Know the ceiling — it's vertices, not megabytes.** Custom meshes pack into a shared per-layer GPU buffer; the pawn
  layer (`MeshWithSkeletonParticleIndexBuffer`) is **~1,000,000 vertices / 6,500,000 indices / 2,500 meshes** as
  **measured live** (the `100000` in the decompiled source is only a default initializer — the runtime sizes it 10×
  larger; don't trust the constant). Each **unique mesh is stored once** and drawn for every pawn via GPU **instancing**
  (`DrawMeshInstancedIndirect`) — so **copies are free**: 1 or 100 of the same unit cost one mesh. The budget is
  **Σ vertices of each *distinct loaded model type*** (not units on screen, not the whole catalog — only *loaded* types).
  Overflow doesn't crash — it logs `"Unable to store mesh … vertex buffer is not large enough"` and **silently drops the
  mesh** (the vanished-rotor-mast bug). Because file size compresses (~5:1 in the shipped bundle) but vertices don't,
  **lean meshes = more model types fit**, not smaller files. **Full details, the live-measurement tool (F8 / Shift+F8),
  and the Industrial/Contemporary era-clustering budget → [Vertex-Budget.md](Vertex-Budget.md).**
- **Any format in:** GLB / glTF / OBJ / FBX, and **`.blend`** (auto-converted via an auto-detected Blender install).
- **Correct textures out of the box:** custom skins land right-side-up — the bug that put the Zumwalt's markings on the
  superstructure (a glTF-V-top vs OBJ/Unity-V-bottom mismatch) is fixed in `glbconv` by flipping V (`1 - v`) on OBJ
  write. `glbconv` also **normalizes non-[0,1] UV tiles**: a model that maps into a higher tile (e.g. the whole Zeppelin
  hull sits in V 1→2, relying on texture *wrap* to repeat its skin) has its UVs **integer-shifted** back into [0,1]
  before the flip — because the atlas packs each texture into a fixed rect and can't wrap, so un-shifted tiled UVs would
  sample outside the rect and the skin would vanish (fine in Blender, blank in-engine). Integer shift, so tile-crossing
  triangles never tear. `glbconv`'s shift is a single **global** offset (right when the whole model shares one tile), so
  the **atlas remapper also folds** as each sub-mesh's UVs are placed into its rect — this
  catches a **multi-material** model whose materials each sit in a *different* tile, which no single global shift can
  gather. Proven on the AH-1 Cobra: 51 materials spread across U 0→23 / V −11→0 (100% outside [0,1]) baked **black** until
  the fold; an island wholly in one tile subtracts a uniform integer (lossless). The static bake folds **face by face**
  since 2026-12-19 (`AtlasFoldRules`: the three corners of a face lose the same whole tiles, so a face mapped 0 to 1
  exactly keeps both edges, and only a face that itself crosses a tile edge is held at the cell's border); the animated
  bake still folds per vertex (`u -= floor(u)`), where a face that touches a tile edge can collapse onto one line of
  its picture. Genuine *repeat*-tiling (a small texture spanning [0,N]) cannot wrap in an atlas: the run is baked into
  the cell instead (the tiled material, next).
  Two special cases are recognised before packing: a **tiled** material (its UV span exceeds 1.5 tiles, measured over
  the triangles that stretch the texture no more than 50× the material's median, so a broken edge-strip projection
  cannot make a part tiled) gets the
  range of its texture that the span covers inside its cell, and the span mapped linearly across it (since 2026-12-29,
  `AtlasTileRules`: every part reads the picture where it was painted, whatever else uses the picture - until then the cell
  held a whole number of repeats from the picture's edge, and an Sd.Kfz. 251's wheels, which share a picture with its
  track band, drew pieces of each other's pictures; a span with more tiles than the texture has 48 px strips - 16 px strips
  for a span of up to 4 tiles - still gets capped whole repeats), and a **point-UV** material (every UV
  inside one texel of its texture — a ripped model using the texture as a colour picker, like the Romanic's deck)
  packs as an 8 px swatch of that texel pinned to the cell centre, so neither the cell edge nor the mip average of
  the whole image darkens it.
- **Texture isolation:** each model gets a private `FxOutputLayer` clone, so its skin never bleeds onto the vanilla donor
  unit — proven on screen with a custom cruiser and its donor corvette side-by-side, each keeping its own skin.
- **Texture-only reskins (no bake).** Two registry-only overrides ride that same layer isolation, keeping the vanilla
  mesh: **`desaturate`** paints a desaturated copy of the unit's *own* atlas with the civ-colour tint neutralised (a
  bland grey Common copy of an emblematic unit — proven on GreyStealthCorvette), and **`textureFile`** hot-loads a
  hand-painted PNG from `BepInEx\config\haf_skins\` (paint over the unit's own atlas dump from the in-game F8 ▸ Dump
  Atlases tool). Managed by the **Unit Retexture** editor window; no bake, no mod rebuild, original unit untouched.
  **(2026-07-20)** `textureFile` + adjustments work on **custom (baked) model entries** too — the plugin hot-loads the
  PNG *in place of the baked atlas*, so a custom model is recoloured without a re-bake (adjust-only needs a PNG: the
  baked atlas isn't CPU-readable) — and the window gained a **live preview** of the exact skin it will inject (same
  pixel math as the plugin's `AdjustSkin`). **(2026-07-21)** A **Brightness (gamma)** adjustment (`brightness`, 1 =
  unchanged) joins desaturate/tint — multiplicative, endpoint-pinned, the knob that actually lightens a dark skin
  (the additive RGB offsets wash out first). See the manual's §12.
- **Skin controls at bake time.** The injection ships a *flat* albedo (donor PBR — normal/metallic/roughness —
  neutralized so the donor's camo can't bleed through), which reads muddy for a source that leaned on shine or a dark
  texture. **Albedo brightness** and **Albedo saturation** sliders correct that into the baked atlas; a **Keep black**
  toggle preserves an intentionally black material (glass canopy) that the default near-black→grey dead-zone neutralize
  would otherwise flatten.
- **Small shipped bundle.** Bake *inputs* (the source model + extracted OBJ/albedos) live in `Assets/FactorySource/`,
  which is **not** part of the shipped mod — so licensed source models are never redistributed. The baked atlas is capped
  by a configurable **Atlas size** (256 / 512 / 1024 / 2048 / 4096 / 8192, default 512) and block-compressed. A
  square albedo atlas uses 128 KiB at 512 or 32 MiB at 8192 with DXT1. DXT5 doubles that when the bake preserves
  source alpha. A static bake can keep its large pictures out of the atlas (**Full-size pictures**): each becomes a
  texture of its own, at its own size up to the Atlas size, drawn on its own layer in the game - a ship with three
  8192 px sheets shows each at 4096 px at Atlas size 4096, where one atlas holds them at 1728 px.
- **Room in the game's unit buffer.** The game's shared index buffer for unit models stops at 16,777,216. Per model,
  **Pack mesh for the game** stores the same triangles in fewer quads (copied vertices merged, triangles ordered for
  the SDK's pairing; 2.4 % fewer quads over the 54 packable models of one project), and **Disable in game** keeps a model out of the
  game without a re-bake. See [Vertex-Budget](Vertex-Budget.md).

## What runs without Blender (updated 2026-11-08)

Blender used to do every model import and every rig. Most of that work now runs inside the Unity editor, in C#, and
is held to Blender's own output bit for bit by the parity drills ([Testing](Testing.md)). Blender stays installed for
the cases each tool names in the console; for those the tool switches to it on its own. A C# Generate that times out
or cannot write its output stops with an error instead.

- **The Vehicle Lab generates in C# by default** (since 2026-10-27), with C++ kernels for the heavy steps when
  available. Probe, preview and Generate all read a `.glb`, a `.gltf` or a static `.fbx` in process. A model whose
  meshes hang from bones - below a joint, like a canoe's cloth and rope, or placed on the joint node itself, like a
  turret mesh on its bone - probes in C# too (2026-11-08); Generate still hands a mesh placed on the joint node itself
  to Blender. Each tool names its case in the console; the common ones:
  - **both**: a skinned or animated `.fbx`, and `.blend` and `.obj` sources (their probe uses Blender without a reason
    line);
  - **the probe**: a skinned mesh on an animated model or with a placed part, morph targets, an animated second model,
    a part placement on a model with bone-hung meshes, a model with bone-hung meshes whose first clip has CUBICSPLINE
    keys, and a mesh with a skin but no joint weights;
  - **Generate**: a skinned or animated `.fbx` source (with or without **Use source skeleton (fast path)**, which itself
    runs in C# on a glTF source since 2026-11-16); a moving tread also marked Two-sided or Flip, a polygon tread requesting
    a shell for its Sail/Flag/Rudder role with global Double-sided off, or a tread missing a sprocket/idler cluster (a moving tread
    itself - carrier bones, link bones, Rigid links, with Double-sided, Fix inside-out or Two-sided parts beside it -
    runs in C# since 2026-11-16; **Static tracks (no movement)** always did); and a mesh placed on a joint node.
- **FBX is read natively** (2026-11-02). A static `.fbx` goes through the same in-process path as a `.glb`: the
  Factory's static bake, its prep, the clip-range picker and the Model Reader, unless the console names a limit of
  the reader (a camera, shape keys, ...). The Vehicle Lab's Generate is the exception: since 2026-12-09 (#355) it builds
  the scene Blender's DIRECT FBX import makes (control points welded, polygons kept), not the `.glb` path, and leaves
  to Blender by name what that import is not modelled for - a JPEG inside a composed texture, `KHR_texture_transform`,
  a single mesh of polygons the loose-part split would cut, meshes whose UV layers differ in name or order, a mesh
  with no usable Edges list. On the owner's 19 `.fbx` files (2026-12-20) 6 reach C#, 13 go to Blender by name. A skinned or animated `.fbx` keeps Blender's FBX route in the
  Vehicle Lab, the rig route and the deploy conversion, because Blender's direct FBX import poses it differently from a
  converted file.
- **Animated bakes can run in C#** through the GLB rig route: choose it per model in the Animation Lab (**Rig route (this recipe)**),
  or for every recipe as **Rig route (editor default)**. Blender stays the default until the remaining in-game checks of that route are done. A skinned
  or animated `.fbx` stays on the FBX route either way.
- **The deploy conversion** (`deploy_convert.py`) runs in process, held to Blender's output byte for byte by a Bake
  Tests row. A shape the port does not model goes to Blender with a "deploy conversion: using Blender because ..."
  line; a crash of the port is a warning, and the bake still finishes through Blender.

## Runtime controls and authoring safety

- **Freeze the donor's animation (static models).** A rigid model on an animated ground/hover donor inherits the donor's
  idle/move bob. The **Freeze donor animation** runtime flag pins the donor's pose so the mesh holds still while the pawn
  still glides tile-to-tile — matched across every instance the same way animated models are (descriptor + forced
  skeleton), so it holds for the 2nd, 3rd… unit, not just the first. Static models only; no re-bake.
- **RESIZE ANY UNIT — vanilla included, no bake (2026-07-29, verified in-game).** A `unitScales` rule (**Resize Lab**,
  Tools ▸ HAF ▸ Resize Lab) names a pawn definition and a factor, and that unit renders at the new size with its
  animation intact — an Era-1 Bireme at ×2 keeps hull, oars and mast in proportion and still rows. It works by
  scaling the unit's **vertex data in the live Fx content buffer** (once per unit type) plus `ObjectSpace.Scale` per
  pawn for part placement — the two things the GPU actually honours, established by disassembling the game's own
  shaders (`tools/ShaderDump`): the animation pass writes bone scale as a literal 1.0 and the draw shader applies
  scale only to bind-pose offsets, so **no transform can ever grow geometry**. Free on the vertex budget (it edits
  geometry already loaded, no clone). Human-presentation units are excluded by design. Per unit *type*, not per
  instance. **Units age with the world (Global Era Lab):** a grid of (unit era × world era) modifiers multiplies each
  ruled unit's scale, so an Ancient hull and an Industrial one recede differently once the Contemporary age arrives.
  The era comes from `Sandbox.Timeline.GetGlobalEraIndex()` (the game-wide era across all empires); scaling is applied
  as a *ratio* against what a mesh already carries, so an era change resizes the unit live instead of compounding.
  Grid defaults are 1.0 — the runtime invents no curve — and only units with a Resize Lab rule are ever touched.
  Verified: a ×4 bireme rule rendered ×0.8 in era 5. Full detail: [Unit-Size.md](Unit-Size.md).
- **Restyle the map's tile yield icons, no bake (first run in the game 2026-12-10).** Your own PNG per yield
  (food, industry, money, science, influence, faith, stability) in place of the game's flat glyphs, and your own
  size and colours for the disc behind each icon and the number beside it. Set in a dialog in the game (F8, then
  **Yield icons**) with the map following each slider; saved to `haf_yield_icons.json`. Switched off it leaves
  nothing on the game's materials. **Small amounts as icons (seen in the game 2026-12-10):** a box in the
  same dialog shows an amount of 1 to 5 as that many icons without a number, the way Civilization VI does; a larger
  amount keeps the one icon with its number. **HAF's own shader (seen in the game 2026-12-10):** one more
  box draws those icons with a shader of HAF's own in place of the game's: they can stand up and face the camera,
  and a larger amount becomes one large icon with its number written over it, in the same style. Direct3D 11 only.
  **In the Unity editor (2026-12-11):** `Tools ▸ HAF ▸ Yield Icons` makes the same settings without the game
  running, with a preview of the clusters and the single icon painted by the code that paints the game's sheet; it
  writes the game's own `haf_yield_icons.json`. **Knowing where vanilla is, and getting back (2026-12-12):** the
  editor window shows percentages against Humankind's own values where comparable ("118 % of vanilla"; an
  unticked comparable row reads 100 %). Colours, positions and the automatically sized number disc have no
  percentage. The game's own display can be tweaked a little and restored: unticking a row puts the game's value
  back, **Game's look** does so for all of them, and **Defaults** (in both dialogs) puts the cluster and shader sliders back to
  HAF's starting values. Editor resets require **Save**, then **Back to saved** in F8 ▸ Yield icons if the game
  is running. Every editor setting has mouse-over help with what it does, its range and where it starts.
  Full detail: [Yield-Icons.md](Yield-Icons.md).
- **Add a model = bake it.** The Factory writes the registry; the plugin picks it up on next launch.
- **The registry can't be lost.** Atomic writes (no truncation on an interrupted save), a corrupt-file guard (an
  unparseable registry is copied aside and never overwritten), and a **git-tracked versioned backup with
  auto-restore** — after a game reinstall or "verify files", just opening the Factory restores the registry into
  `BepInEx\config` automatically.

## Runtime guarantees

The injection layer is built to be cheap and safe by construction — the properties below hold for every model, and
the mechanics are detailed in [Animated-Runtime §3b](Animated-Runtime.md#3b-runtime-cost--why-the-per-frame-drive-stays-cheap).

- **Cheap per frame.** There is no managed per-frame per-bone loop. The per-frame pose hook writes a handful of
  `PawnEntry` fields per animated pawn (via a cached-reflection funnel); the actual bone skinning is done by the
  engine's **GPU sampler**, which is instanced. All expensive detection (movement/state, deploy/recoil ramps,
  formation and respawn scans, audio) is **throttled to ~10–20×/s**, not run every frame. Clips resolve to cached
  `int` ids once per session — no hot-path clip lookups.
- **Free per instance, budgeted per type.** GPU cost scales with the number of distinct model **types** loaded, not
  units on screen — a hundred instances of one model is free. The real ceiling is the shared mesh buffer; see
  [Vertex-Budget](Vertex-Budget.md).
- **Bounded memory over long sessions.** Custom assets (skeletons, meshes, atlases) are registered **once per model
  type** at load, so the game creating and destroying thousands of unit *instances* across a campaign allocates
  nothing new in HAF. The only per-pawn state is small bookkeeping dictionaries (movement, deploy, phase), and they're
  **pruned when a pawn despawns** (`PruneGone`), so state can't accumulate; per-hit FX one-shots self-destruct on clip
  end. There's no per-instance asset streaming to leak or fragment.
- **A loaded game looks as you left it (map view 2026-12-17).** The game's save holds neither the direction units face
  nor the camera. HAF keeps both in side-files per save: every army's heading
  ([Facing-Persistence](Facing-Persistence.md)), and the map position, zoom and (since 2026-12-28) heading, so a load opens where you saved instead
  of on your capital ([Camera-Persistence](Camera-Persistence.md); seen in the game 2026-12-18). Each has its own
  switch in the config, both on by default; the map view also has a box in the in-game F8 window, so it can be
  switched off while you play.
- **The map camera can turn all the way round (the turning seen in the game 2026-12-28, then switched on by hand).** The game turns the map about
  30 degrees and springs back. With HAF the same keys turn it without limit and it stays turned; the game's own
  reset rotation key faces north. On by default, with a config switch and an F8 box to get the game's own turn back
  ([Camera-Rotation](Camera-Rotation.md)).
- **The tile yield icons turn with a turned map (built 2026-12-29, not yet seen in the game).** The game draws them
  facing north, so from behind they are upside down. HAF keeps each one on its tile and upright on the screen at any
  heading. On by default with free rotation; `TurnYieldIconsWithMap = false` in the config leaves them as the game
  draws them ([Camera-Rotation → The yield icons](Camera-Rotation.md#the-yield-icons)).
- **Ships, aircraft and spies can have a detection value of their own (2026-12-30; run on the game's own stealth code, the
  rule not yet seen in the game).** The game wears every hidden army down with one detection value. With
  `haf_naval_stealth.json` there are up to four (land, naval, air, security: the police): the file says which finds which units (per class: land,
  sea, air; and per unit: one of them, or the highest of several) and who gives the added ones (per class a
  share of the regular detection, per unit, district or infrastructure a fixed value). A strike by
  hidden aircraft is anonymous unless hostile air detection at the target finds them (nuclear
  strikes are left alone): the unmodded game never looks at the detection there. In the unmodded game only the best
  unit in a territory detects; a factor in the file (`unitQuantity.diminishingFactor`, one for all or one per value) makes every further unit count
  for that part of the one before it, for all the values. A threshold per hidden unit (`stealthThreshold`) is taken off every
  detector first, so that outdated ones no longer find a modern submarine. And a detector can fail for a turn or detect double
  (`criticalDetection`: two chances and two multipliers). The Intelligence screen shows them with the regular one. Not covered: the AI's
  planning, the breakdown lines of the stealth tooltip, the stealth-activity warning
  when a submarine and a spy share a territory, and a bonus to naval or air detection alone
  ([Naval-Stealth-Detection](Naval-Stealth-Detection.md)).
- **Late-game saves load.** Loading a 180-turn save no longer crashes the game (2026-11-05): the drop watch's weak table
  used a Mono collection that throws under the game's runtime, and was replaced by HAF's own weak-keyed store.
- **Fail-soft.** Every injection path (repoint, register, clip-reload, pose hook) is individually try/catch-wrapped:
  a failure disables only that one pawn/model, logs once, and increments an error counter surfaced by the F8 smoke
  test. A bone that doesn't match is a **no-op**, not an exception.
- **Save-safe.** The whole system writes only **presentation** state (pawn entries, poses, `ObjectSpace`, atlases,
  audio) — never the simulation model or serialized save data. So it does **not corrupt saved games** or alter the
  deterministic simulation, and uninstalling the plugin returns every unit to vanilla. (It is still a runtime patch: a
  plugin *bug* can throw or, rarely, crash the process — every injection path is try/catch-isolated to keep that rare
  and localized — but it can't silently rewrite your save.) By the same token it **should not cause multiplayer
  desync** — it changes what a unit *looks like*, not what the deterministic simulation computes (Humankind combat is
  tile/data-based, not mesh-raycast). Treat that as an architectural expectation, not a tested guarantee: it hasn't
  been stress-tested across asymmetric host/client pack setups.
  **Two opt-in exceptions.** *The Tech Requires All list (2026-11-20).* It is one of the two HAF features that change the
  simulation (the other is naval stealth detection, below), and it is inert until `haf_tech_requires_all.json` names a technology. With a list, a named technology
  stays locked until all its prerequisites are researched, and the research queue is planned differently. Three
  consequences follow, none of which the paragraph above covers: in multiplayer every player needs the same list (a
  different list is a different simulation); a research queue planned under a list is written into the save with
  extra ordering constraints; and such a save, loaded with the plugin **uninstalled**, can throw in the game's own
  code when a queued prerequisite shared by two queued branches is removed — clear the research queue before
  uninstalling. Seen in one game session (2026-11-21: the lock and the queue plan, one technology); removing and
  dragging in the queue, the AI and multiplayer are not. See
  [Editor Tools → Tech Requires All](Editor-Tools.md#utilities-diagnostics--safety).
  *Naval stealth detection (2026-12-29).* Inert until `haf_naval_stealth.json` exists. With the file, which
  detection value wears a hidden army down depends on its units, and the number of detecting units can count, so in multiplayer every player needs the same file.
  Unlike the list it leaves nothing in a save: the naval and air values are computed when they are asked for, and a save made with
  the file loads as a vanilla game without it. See [Naval-Stealth-Detection](Naval-Stealth-Detection.md).
- **Game updates fail loud, not silent.** HAF binds to the game's types by name via reflection (the cost of no source
  access), so a game update *could* rename one. Rather than misbehave silently, a startup **compatibility report**
  (`GameBinding`) resolves a catalog of **game types + their hot-path members** (including the army-walk
  root that respawn / facing / class-scan / census all hang off; 174 types on 2026-12-21 - the catalog grows with the
  features, and the first line of `BepInEx/config/haf_bindings_report.txt` gives the count of the build you run) and
  logs exactly what's missing — `[GameBinding] … type(s) + member(s) NOT FOUND (game update?)`, naming each one —
  stamped with the running game version against the last **verified** build (`GameBinding.VerifiedGameVersion`,
  currently `1.31`). With per-hook fail-soft degradation on top, a
  game-update break is *localized and named*: the log tells you which binding drifted, instead of a silent malfunction.
  (Rationale and full arc in [Framework-Review](Framework-Review.md) — the "reflection fragility" entries.)

## Known limitations

- **Editor-only texture preview:** right after a multi-material bake, Unity may show the baked atlas stale until the
  source textures are touched (open them in the Project view, return to the model). The shipped/in-game result is
  correct — a Unity editor texture-residency quirk, not a bake defect.
- **Resource-name folder casing (cosmetic):** the source folder `Assets/FactorySource/<name>/` is case-insensitively matched
  by Windows/Unity — if a differently-cased asset with that name already exists (e.g. a vanilla `attackHelicopter512.png`
  portrait), a new `AttackHelicopter/` folder inherits the existing lowercase spelling. Bake-time only; the baked assets,
  the registry, and in-game loading (by GUID) are all correctly cased. Pick a non-colliding `resourceName` if it bothers you.
- **Flat-albedo lighting artifacts (cosmetic, inherent to the technique):** the injection neutralizes the donor's PBR maps
  (normal/metallic/roughness) so the donor's camo can't bleed onto the skin — but that also means an injected model doesn't
  get the full PBR response a vanilla unit does. Two visible consequences:
  - **Dark shadow side.** The face turned away from the (fixed) sun falls off to near-black instead of being lifted by fill,
    most obvious on big smooth surfaces (an airship flank). Nudge **Albedo brightness** up to soften it (lightens both sides).
  - **Grazing-angle shimmer.** On flat surfaces at a specific sun-relative heading (e.g. a ship's hull travelling *east*),
    the shading can shimmer/flicker as if effects fight — the neutralized surface interacting with the engine's
    reflection/depth passes at grazing angles. Confirmed **not** fixable from the mod side by the reachable levers: changing
    **Normals mode** and forcing the surface fully matte (roughness 1.0) both left it unchanged, so it's the engine's render
    passes, not our material. Diagnosing further needs a live GPU frame capture (RenderDoc). Worst on ships (they sit in the
    reflective water); subtle on round/small models. Treated as a technique limitation rather than a bug.
- **Animated bake unit scale (auto-prefilled per-model toggle):** some rigged FBX exports embed a Blender-metres→centimetres
  unit scale that makes the model bake ~100× too big and float high (fine in the Factory preview, wrong only in-game); others
  don't, and the two need *opposite* handling. There is **no single rule** — so it's a per-model checkbox, **Fix 100× oversize
  (FBX unit scale)**, that the Factory **auto-prefills** when you pick a GLB/glTF by reading the model's true size (accessor
  extent × node scale): metre-scale → on, tiny-authored (e.g. a 0.0025u drone with a 0.01 root node scale) → off. Best-effort
  and overridable; for FBX/.blend/OBJ (unreadable cheaply) it makes no guess and you set it by hand. On = measure the FBX at
  true scale then bake with the unit scale on, so Size = in-game units; off = normal import. The *static* path is unaffected.
  **Note (2026-07-19):** models going through the **raw-rig conversion** (the "Convert raw rig" checkbox in the
  Animation Lab) export unit-clean — for those, leave Fix-100× **off** (a live file-scale would re-poison the skeleton
  with a 0.01-bindpose/×100-root sandwich that displaces deep bone chains; the toggle now matters mainly for legacy
  rigs with the conversion off, like the howitzer).
- **HAF's clip bake is ROTATION-ONLY by default.** The engine's clip format can carry per-bone translation
  (`RotationTranslation`, 16-bit-quantized into the bone's bbox; vanilla tanks use it), but the default bake drops
  location keys. Rigs that animate positions can't play as-is on the default — the automatic conversion
  (Factory-Manual §16) re-expresses them as rotations (rest normalization + visual rebake). Genuine translation
  *motion* (a sliding recoil, tread links) plays with **Keep bone translations** ticked; the far-pivot rotation trick
  (`deploy_convert.py`) remains for sources without a real slide.
- **Preview orientation ≠ game orientation for animated models:** the embedded preview applies fixed display flips —
  judge orientation IN-GAME only, probing Rotation one axis at a time. The conversion path is selected by the explicit
  **"Convert raw rig"** checkbox (2026-07-18 gate refactor — it used to trigger on any non-zero Rotation, forcing a
  `360,0,0` identity trick for no-net-rotation conversions; Rotation is just a rotation again).
