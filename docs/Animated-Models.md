# What kinds of animated models can HAF import?

> **Which animation page do I want?**
> - **Can HAF import *my* model, and how do I bake it?** → [**Animated-Models.md**](Animated-Models.md) *(start here)*
> - **It baked, but it looks wrong / broke** → [**Animation-Pitfalls.md**](Animation-Pitfalls.md) — the failure catalogue
> - **How the engine drives the pose frame by frame** (extending the plugin) → [**Animated-Runtime.md**](Animated-Runtime.md)
> - **Fly the donor's own clip on your rig** → [Donor-Clip-Flight.md](Donor-Clip-Flight.md) · **turn, aim, fire** → [Turn-Ease.md](Turn-Ease.md)

The short answer: **more than the community thinks is possible.** The public consensus is still "anything moving is
not possible" in Humankind modding — HAF has shipped a spinning-prop drone, a folding/firing howitzer, and a full
humanoid character (a raw Sketchfab auto-rig) that **idles standing and runs while moving** as working in-game units.

This page is the plain-language front door. If you just want to know whether *your* model can work, read this; the
deep technical treatment lives in [Factory-Manual.md §16](Factory-Manual.md) (how the conversion works) and
[Animated-Runtime.md](Animated-Runtime.md) (how the engine plays it back).

## The one engine rule that shapes everything

Humankind's animation engine plays **bone rotations only**. Clips that move bones by *position* (location keys)
don't survive; scale animation doesn't either. Everything HAF does for animated models is about getting your model's
motion expressed as pure rotations — automatically where possible.

## The three levels

### Level 1 — Clean, purpose-made rigs *(easiest: works out of the box)*

A model with a proper armature, a sane rest pose, and rotation-driven animation — typical of models authored by an
actual rigger, or anything you rig yourself.

- **Examples shipped:** the ReconDrone (spinning propeller loop).
- **What you do:** pick the model and the clip in the Factory / Animation Lab, Bake. Done.
- **Settings:** "Convert raw rig" **OFF**. "Fix 100× oversize" per model (tick it if the bake comes out ~100× too
  big — the Lab auto-suggests it for GLB files).
- **Rig route** (Animation Lab, 2026-10-14): which pipeline slims the rig at bake time. "Blender (rig_anim.py FBX)" is
  the shipped route; "C# in-process (GLB)" runs the same steps inside Unity without Blender and writes one GLB with
  every clip (`editor/BlenderRigAnimInProcess.cs`, held to the script row for row by the rig_anim drill). Per recipe,
  with an editor-wide default that stays Blender until the Bake Tests row "Does the in-process rig slim match
  Blender's GLB export?" has passed on every rig; a shape the port cannot do goes to Blender anyway and the Console
  says why. Re-bake after changing it (the slim cache is keyed on the route).

### Level 2 — Rigid-part animations *(vehicles, artillery, machines)*

Models animated by **moving separate parts** (nodes) rather than a skinned skeleton — a howitzer's folding trail
legs, landing gear, a crane, turrets. Very common for Sketchfab vehicles.

> **SUPERSEDED FOR NEW WORK (2026-08-22).** Everything below still describes what the *converter* route can do, and
> the shipped TowedGunHowitzers still runs on it. But a deploy-converted rig **cannot carry authored bone motion** —
> its clips do not share a frame with its own rest pose — so anything you want to *add* (wheels that roll, a gun that
> raises) has to be built on a clean rig instead. The M114 was rebuilt that way and is the worked example: see
> **[Editor-Tools.md](Editor-Tools.md) ▸ Vehicle Lab** for the roles and dials, and
> **[Animation-Pitfalls.md](Animation-Pitfalls.md) ▸ "Authoring INTO a converted rig"** for why. Reach for the
> converter when a source *already has* the motion baked in (the T-62); reach for the Vehicle Lab when you are
> authoring it yourself.

- **Examples shipped:** the TowedGunHowitzers — folds for travel, deploys when it stops, recoils when it bombards.
  And since 2026-07-26, the **T-62** — a full tracked vehicle (spinning wheels, crawling track links) straight
  from a Sketchfab object-baked drive animation, zero rigging: `deploy_convert` now enforces the decoded engine
  contract end-to-end (bind == frame 0, delta-form clips, unit normalization + recentering, root-motion
  anchoring for sources that drive across their scene, bone slimming, the 128-bone-index budget). A source with
  BAKED animation is now the *cheapest* kind of vehicle to bring in — full recipe + every law learned the hard
  way in `Animation-Pitfalls.md` ▸ "The engine contract".
- **What you do (2026-07-19, fully recipe-driven):** point the entry's Model file at the **raw original** and tick
  **"Deploy conversion (rigid-parts source)"** in the Animation Lab. The bake then runs the converter automatically
  (cached; re-runs only when a knob, the source, or the tool changed) and generates **ready-made state clips** —
  `deployed` / `folded` / `unfold` / `fold` / `recoil` — cut from two frame numbers you provide (deploy start/end,
  found by scrubbing the raw file in the ▶ clip picker; recoil range likewise). Assign them to the state-driven
  roles, Bake. Nothing is hand-run; the whole pipeline reproduces from the registry entry. The legacy hand-run
  `Tools/deploy_convert.py` invocation still works but is no longer the recommended path.
- **THE authoring default — HAF's clip bake is ROTATION-ONLY unless you opt in.** The engine's clip format can
  carry per-bone translation (`RotationTranslation`; vanilla tanks use it for tread shuttles and gun recoil), but
  HAF's bake keeps only rotation unless **Keep bone translations** is ticked — then genuine slides bake and play
  (the M114's recoil slide, the tread links; see [Animation-Pitfalls.md](Animation-Pitfalls.md) ▸ the 2026-07-25
  revision). Without it, any part whose source motion *translates* must be re-expressed as rotation, or the game
  plays it pivoting about the wrong point (the M114's trail legs — which spread by rotation **plus** a slide —
  swept inward/under instead of out; a preview can look perfect and the game still mangles it, because previews
  play the full curves). Two converter knobs exist precisely for this:
  - **Leg spread scale** — empty keeps the source leg curves verbatim (fine only for purely-rotational legs);
    a number re-keys `*leg*` parts as a clean travel→spread pure rotation (`1` = full source width — what the
    proven howitzer uses; `0.5` = half as wide). If a sliding part isn't named "leg", rename it or expect drift.
  - the hidden far-pivot **"RecoilArm"** — fakes the barrel's recoil slide as a long-arc rotation automatically.
- **Skinned vehicles with spinning parts (wheels, turret, rotor-on-bone):** the Ehrhardt armored car (Era5
  Armoured Car) is a purpose-made **skinned** rig — 4 wheel bones + a turret bone — whose **wheels spin in place
  while moving and are still when parked** (state-driven: Idle = a held frame `Spin[0..0]`, Movement = a slice
  `Spin[5..15]`). Author the spin in Blender by rotating each wheel bone about its own axle axis (LINEAR = seamless
  loop). **The non-obvious trap:** rotating bones **fling off in-game** on the legacy path even though the rig is
  clean and previews perfectly — the metre→centimetre export sandwich. Bake such a rig with **Convert raw rig ON +
  Fix 100× oversize OFF** — Browse guesses that box from the model's size, except for a Vehicle Lab `_Spin.glb`, which it
  leaves OFF since 2026-10-20 (re-browsing the galley's fused output had armed it and the bake came out a hundredth of its size) (full explanation: [Animation-Pitfalls](Animation-Pitfalls.md) → "the rotating-bone
  fling"). It sits on the terrain by itself: every animated bake centres the model's box on the
  origin and drops its lowest point (the tyre contact) to it — the same placement the static bake applies, so a
  model baked either way lands in the same spot. Self-correcting and **size-proof** (no manual Position-offset
  dial, and it stays grounded if you change Size). Verified end-to-end on the Ehrhardt.

#### Authoring the spin rig — the Vehicle Lab (automatic) or by hand

**Automatic: `Tools ▸ HAF ▸ Vehicle Lab` — VERIFIED end-to-end 2026-07-25; the shipped ArmouredCar now runs a
Lab-generated rig.** Browse the static model → **Probe parts** (headless Blender lists the mesh parts; a single
combined mesh is split into loose parts; roles auto-guessed from names) → mark the **Wheels** (and Turret) →
**Generate rig**. The GLB path lands on your clipboard; bake settings are printed on success. The review scales to
real game-rips (the Ehrhardt probes into 3,350 shards in ~7 s since 2026-08-20 — it was 2 minutes: the
escape-ray visibility pass now shoots through one combined BVH and the preview exports unskinned):

- **Review UI** — click a row to zoom + yellow-highlight that part in the turntable (on the source-skeleton fast
  path a **bone** row highlights every shard weighted to that bone — since 2026-08-20; bone rows never could before); **↑/↓** walk the list;
  **W/T/B/I** mark Wheel/Turret/Body/Ignore, **C** = Caterpillar (tread loop — see the treadize section below),
  **G** = Gun (the elevation assembly, rides the Turret when there is one; recoil can add a child `Barrel`), **H** = Shroud (standing rigging: the soup reduction, stays standing while the sail furls), **A** = Railing (deck railings: the soup reduction with its own dial), **N** = Chain (anchor chains: the soup reduction with its own dial), **K** = Deck (the decks: the weld reduction with its own dial), **Y** = Secondaries (the secondary armament: the weld reduction with its own dial, rigid with the hull), **D** = Default
  (undecided), **E** = Edgecase ("not sure, revisit later" — rigs static like Body and stays visible in the
  undecided filter). Four hide sliders (min verts, min
  size, height-below, height-above — the height pair brackets a horizontal slab: turret-only or chassis-only
  views) plus a **Show only** classification filter with auto-advance (marking a part out of the active filter
  steps straight to the next row).
- **Recipes** — Save/Load the whole configuration (source, output, per-part roles, knobs) as JSON; all window
  state also survives domain reloads, so a recompile can never eat a marking session, and a saved recipe
  reproduces the rig exactly.
- **Verify** — a non-blocking report that previews the *exact* wheel bones Generate rig would build (same
  clustering as the rig script) and flags stray clusters, axle disagreement, unpaired wheels, turret outliers
  and undecided leftovers; every flagged part has a **Show** button that jumps both preview and list to it.
  Without a wheel it lists what Generate builds from the other marks (sails, flags and banners, rudders, trails, the gun,
  oars, Wave rock, two-sided parts). Its statistics start with the raw model's vertices, triangles and
  estimated quads, the unit of the game's 16,320-quad draw ceiling (after a **Probe parts** in the editor;
  a probe that ran in Blender shows vertices only). The report is a window of its own and opens on the screen the
  Lab is on: one left on another screen is brought over the Lab at each press of Verify, one whose middle is on the
  Lab's screen stays where you put it.
- **The generated rig** — wheel parts **cluster per hub**: the biggest part (the tire) anchors each wheel — its
  bbox center is the axle point, its thinnest extent the axle direction — and every member shard (spokes, rim,
  bolts) skins to that ONE bone, so off-center wheel furniture is safe to mark Wheel *by design*. A screw or
  propeller with an ODD number of blades is the exception to "bbox center = axle point": set **Wheel centre =
  Surface centroid** (2026-11-23, [Vehicle Lab Quickstart ▸ 4](Vehicle-Lab-Quickstart.md#4-tune-and-generate)) -
  under that setting every member is weighed, so off-center furniture is NOT safe to mark Wheel. Parts that are whole
  wheels already and stand closer together than they are long (two axles, each fused with both its wheels) would
  share one hub: set **Wheel parts = Every part its own wheel** (2026-12-14, same section) and no part joins
  another. All Turret
  parts share a single `Turret` bone. Shards are then **joined to one mesh per bone** (a 3,350-object GLB times
  out the bake's Blender step; 6 meshes fly), the source file's own stowaway skeleton/helpers are stripped
  (`SKM_` rips carry one), and the LINEAR `Spin` action exports as `<name>_Spin.glb` with a turntable preview
  playing the spin. Part lists pass via `@file` (hundreds of names overflow the Windows command line).

**Generated-rig conventions (they differ from a hand rig):** bones are `Root`, `Wheel_00…`, `Turret`. The **spin
sign depends on the nose direction** — +360 = forward for a +X-nosed model; check the preview and negate if the
wheels roll backward. At bake/runtime: **turret aim axis = Y** (the bone is built tail-up), `socketBones` /
`muzzleBone` must reference `Turret` (a config naming a missing bone fails the bake loudly, listing the rig's
bones), and the muzzle offset is re-dialed from the turret's center — registry-only, so each iteration is
Save (no bake) + relaunch.

**If the rip is already rigged — the SKM fast path (built 2026-07-25):** the probe detects an armature with
≥90% of vertices weighted (`SKM_` prefix is the tell) and the Lab flips into **bone-marking mode** (a toggle;
on by default when detected): the list shows the source skeleton's deform bones with their weighted-vert counts
and bounds, wheel-named bones pre-marked, and **Generate rig (fast path)** authors the Spin action directly on the
marked bones — per bone the local axis closest to the world axle, signed so mirrored left/right bones turn the
same world way — shipping the artist skeleton unchanged (pivots, weights, weapon/socket bones like the
Ehrhardt's four `MW_*` mounts all kept, so the hand-rig-era fire-effect calibration applies verbatim). The
honest trade: the fast path **inherits the artist's weighting, good and sloppy** — on the Ehrhardt the original
artist weighted the front steering knuckles to the wheel bones, so they visibly rotate with the wheel ("bumping"
axle). When that matters, toggle the fast path off: the shard flow lets you decide every part's fate, which is
why the shipped ArmouredCar runs the shard-path rig.

#### Caterpillar tracks — treadize (path-instanced rigid links, 2026-07-26)

Tanks and halftracks add a part no wheel bone can carry: the **tread loop**. Mark it **C (Caterpillar)** in the
review (the gun barrel gets **G (Gun)** — one bone, parented to `Turret` when there is one, else `Root`;
casemate guns like the Jagdpanzer hang off Root; recoil can split the tube onto a child `Barrel`, and **Roll back**
puts the whole rig under a far arm, `RootRoll` → `RootRollBody`, so that the gun runs back when it fires). Generate rig then
builds the tread the way the industry's
"curve/path-based instancing" recipe does, translated to bakeable skeletal form:

A wheel beside the tread that the tread does not wrap - a steering tail wheel behind it (the Mk I heavy tank), a
half-track's front wheels before it - is marked **Secondary wheel** (2026-12-06), not Wheel: it spins and rolls like a
wheel but never becomes the tread's sprocket, idler, road wheel or return roller. When the conveyor cannot measure a link
pitch, its fallback advance uses the largest tread wheel. The tread takes the frontmost eligible wheel on its side as
the sprocket and the rearmost as the idler, so a Wheel-marked tail wheel became the Mk I's idler and the belt
path was built round it: the loop came out 18.85 for a 17.3 band and the extra length bunched up at the rear.

1. **Link pitch is measured from the mesh** — circular autocorrelation of the cleat x-positions along the
   bottom run finds the physical link length (Jagdpanzer: 0.498) and its strong sub-grids.
2. **Long tread edges are subdivided** (shape-preserving midpoint cuts) so the low-poly band can articulate.
3. **The loop path is constructed analytically** — the classic *belt around pulleys*: the wheel centers plus
   the tread-band radius measured at each wrap wheel (sprocket, idler, ramp-end road wheels, return rollers)
   joined by external tangents and wrap arcs. Exact straights, exact arcs, immune to concave loops — every
   approximation tried first (θ-around-centroid, radius smoothing) failed on the raised idler's concavity.
4. **The loop is cut into QUARTER-LINK cells** along the path, at the cut phase crossed by the fewest mesh
   edges (so hinges land in the cleat gaps where possible). **Every cell gets its own bone** — no skin
   blending anywhere; each piece is 100 % one bone and moves rigidly (wrap facets ≈ 15°).
5. **Every link bone is keyed riding the path** (location + rotation per frame). The advance is the
   **Tread speed (cells/loop)** slider in the Lab (saved in the recipe): 4 cells = one full link, exact
   sprocket sync; **3 (default) runs slightly slower, near-syncing the eight road wheels** — whose
   spoke-symmetry snap puts them below true rolling speed — which the eye prefers. Restarts stay invisible
   at any setting (the pattern maps onto the cleat sub-grid). The path itself is the belt **plus the
   wide-smoothed deviation of the mesh's own centerline** — sag and standoffs from the artist's line
   survive, cleat noise cancels.

**Why rigid links:** a continuous-band skinning (blended carrier bones) was driven through eleven refinement
rounds — measured tears fell 0.43 → 0.03 — and *still* read as a loose rubber hose, because molded links
visibly bending IS what the eye calls slack. Real tracks (and the vanilla pair/impair treads) are rigid links
articulating at pins; only instancing reproduces that.

**Bake requirements:** `Keep bone translations` **✓** (the links are translation curves — without it the tread
freezes), Convert rig ON, Fix 100× OFF, Idle `Spin[0..0]`, Movement `Spin[1..15]`. Wheel
speeds are **fully automatic** (each proven with a manual dial first, then automated): the drive sprocket
keeps the user's spin degrees (pick one matching its spoke symmetry — 60° for a six-spoke — so its restart
is invisible); the rear idler targets the same speed but snaps to ITS OWN spoke-symmetry grid's nearest
point (a wheel restarting mid-pattern pops visibly — Jagdpanzer: 14-fold, 60→51.4°); road wheels and return
rollers get **belt-continuity speed** (rim surface = the belt's advance), each snapped to its own detected
symmetry (angular autocorrelation of rim verts). Only *Spin degrees* and *Tread speed* are exposed.
Bone budget: quarter-link cells push the Jagdpanzer well past the wall (~108 bones/track, both tracks ≈ 216) —
link mode deletes the unused legacy tread bones and the deploy path merges instanced parts down to **≤126** to fit:
since 2026-11-09 an instanced part first rides a part it **moves with** (the T-62's track is a pad and a pin per link,
60 + 60: every pin rides its pad's bone, and no vertex strays more than 0.5% of the model over the clip - invisible),
and only what is still over is **pair-merged** onto its numeric neighbour's bone (a dropped link rides it rigidly: one
pitch behind and swinging at the wraps - lossy, so last). A deploy-converted vehicle baked before that day wants a
re-bake: until then the merged links stood still (their vertex group named no bone) and, that fixed, the merged pins
hung off the track. The wall is Amplitude's GPU
crowd-skinning vertex format: per-vertex bone **indices break past 127 — NOT 256** (proven on the 222-bone mech;
see *The 128-bone-index GPU wall* in Animation-Pitfalls), engine-side and not stretchable, so a further cell
halving is off the table.

**Lab dials:** *Tread speed (cells/loop)* — belt advance; *Tread detail (cells/link)* — THE BONES dial
(4 = quarter-link ≈ 108 bones/track, 1 = one bone per molded link ≈ 27); *Static tracks* — rig the loops
rigid to the hull (no link bones/conveyor; wheels still spin) for debugging or a cheap LOD-style rig.
**Reduce to ~tris must be 0** for link treads — decimation merges verts across rigid cells and tears the
band (0 genuinely means off since 2026-07-26).

**Tread type: Rigid links (2026-11-10, a second kind beside the conveyor; the Lab's *Tread type* popup, saved in the
recipe as `treadMode`, the script's tagged argument `treadmode=links`).** Learned from the T-62, whose track works in
the game. Measured on its source: 30 pads and 30 pins per side, each its OWN mesh on its own bone, every link
travelling one FULL circuit over the 378-frame clip. Measured on the Jagdpanzer's conveyor: the cells are rigid per
vertex but about 2,900 edges per track join two bones, up to 420 of them stretch more than a tenth of a link per
frame, and the 15-frame loop snaps back onto a band that misses its own start by up to 0.23 units. Rigid links
removes each cause, and three renders of a full circuit shaped it:

1. *A link is its own piece of mesh* - faces shared by two cells stretch.
2. *A link is flat*, laid on the chord between its two pins - a band modelled in place has every link pre-bent to
   where it sits, and a piece of the sprocket's arc stays an arc when it reaches the ground.
3. *Every link is a copy of ONE complete link* of the ground run - the source band has stretches with next to no
   geometry (hidden under the side skirts), and a full circuit carries them into view.

The template is **cut from the band as modelled** (2026-12-07). The tread step subdivides the band to measure it (the
cells, the template link, its slope), but the link itself is cut from the source faces: each end of the cell is the
plane through the path's point there, square to the path, every face crossing it is split exactly on it (UVs and colours
blended at the cut), and the pieces between the two planes are the link. A face can span the cell with every vertex
outside it (the Mk I's flat band has faces two metres long), and its middle piece is kept. The cutter triangulates
concave faces with multiple crossings so each section can be clipped separately. The band's slope against the path
is levelled out and the cut vertices sit on the cell's ends, so neighbouring copies meet end to end. Before this the
template was taken from the subdivided band: the Mk I's 312-triangle band became 42 links of 1,728 triangles each
(145,152 for the two tracks); cut from the source it is 144 per link, the Jagdpanzer's 16,227 per track 2,160.

So the loop is cut into its molded links (the pattern's period, so a copy fits every place), the template link is
copied onto each, every copy rides its own bone along the same belt-around-pulleys path (pins on the path, the link
on the chord), there are no shuttles, and the clip runs one full circuit in a whole number of spin cycles: every
link ends where it began, nothing snaps. On the Jagdpanzer: 27 links per track, 84 bones, a 540-frame clip (25 links, 80 bones and 495 frames from its next
Generate: the roller rule of 2026-12-07 takes a loop round one roller out of its path), zero
edges between bones, zero stretch, exact loop closure. *Tread detail* asks for bones per link as far as the 126-bone
wall allows (the Jagdpanzer's 28 wheels leave room for one). *Tread speed* sets the advance per spin cycle in quarter
molded links. With **Tracks keep pace with the wheels** ticked (recipe `treadFollowWheels`, argument `treadpace=wheels`),
each belt targets the rim travel of its larger front or rear wheel, using π × diameter × |Spin degrees| / 360.
Generate picks the closest advance that fits whole spin cycles per circuit. Road wheels follow the advance keyed
for their own belt, including when the two belts run at different speeds. The T-28 advances 0.4 per spin cycle at
the *Tread speed* dial's highest setting and about 5.2 with wheel pacing. The cost:
a longer clip, a polygon round each wheel (one flat facet per link), and the hand-modelled look of the band where it
sat. A new model starts on Rigid links with the wheels' pace. Saved recipes retain their tread type, with Conveyor
as the default for recipes without a tread type.

**The hull along X** (2026-12-26). Both tread types read x as the way the band travels and y as its side. A track part
that is longer along Y than along X (and no shorter than it is high) is refused at Generate, by name: `Track '<name>'
runs along Y. Moving treads need the hull along X: turn the model a quarter turn (Orientation, Yaw Z 90) or enable
Static tracks.` The Lab shows the same finding under *Static tracks* before the run, with a button that adds the
quarter turn to **Orientation ▸ Yaw Z**. One shape is let through: a part wider than long whose tread wheels are spread
wider along X than along Y and that is itself as long along X as they are spread, which is both tracks of a short,
wide hull in one part. Before this the rig was written anyway, with the belt's path laid round the band's
cross-section (a half-track, hull along Y: loops of 2.45 and 1.70 on tracks 3.65 long). Either quarter turn satisfies
the rule, and which end then points along +X sets the sign of *Spin degrees*. The two turns need not give the same
tread: on that half-track 90 gave two equal tracks and -90 one track 8% longer than the other
([Testing](Testing.md), *A moving tread runs along X*), so look at both tracks in the preview after the turn.

**Links per track** (2026-12-25; the Lab's field under *Tread type*, recipe `treadLinkCount`, argument
`treadlinks=<n>`, Rigid links only). At 0 the loop is cut by the link the Lab measures on the ground run, as above.
Any other number cuts each track into that many links, whatever it measures. Three cases call for it:

- **A smooth band with the links only painted on.** There is nothing to measure. Without a count, Rigid links leave
  such a band on the carrier bones, where it sags under the road wheels in the middle of the loop; the Generate log
  says `no measurable link pitch`, names this setting and says how many links the bone wall leaves a track.
- **A model that is not in metres.** The measurement reads link lengths of 0.04 to 0.5 units. A count has no unit.
- **A measured count that is off, or links you want shorter.** More links wrap the wheels more smoothly and cost a
  bone each; a link about half as long as the smallest wrap wheel's radius is a good start.

A counted track is built by three rules of its own. Its centre line is the middle of the band's thickness (the point
half way between the lowest and the highest vertex near each path sample, a few stray vertices clipped first), where a
measured track uses the vertices' mean: on a band with few vertices the mean follows whichever layer a sample happens
to hold. Its template link comes from the middle of the ground run: the ground run is the longest stretch of
neighbouring links in the lowest tenth of the loop's height, read off the path alone, and the template is the link
nearest its middle that the band covers along its whole length (so not a link beside a gap in the band). And the
template is levelled by its own vertices. *Tread detail* splits each link into cells, and the Caterpillar reduce dial
cuts the template link. If the template cannot supply geometry for every cell, Generate reports the error and
suggests lowering *Tread detail*. The requested count is 4 to 126. Under the Generate button, `RIGID LINKS count:`
reports the request and measured pitch, and shows any reduction required by the bone limit.
A half-track whose two smooth bands per side were fused to one part in the Model Fuser runs on 49
links per side at 119 bones, at its own scale of 138 units, its top and bottom runs straight.

C# Generate supports both tread types. The status shows the backend and any fallback reason for the shapes listed
in [Capabilities.md](Capabilities.md). The parity drill checks rigid motion, loop closure and the 126-bone limit, including
auxiliary animated roles and carrier fallback. Allocation counts every existing role bone; fewer than four available
link bones per track, or an over-budget finished rig, refuses export with an error. Seen in game on the Jagdpanzer
(2026-11-11, its skirts hide most of the track) and the Mk I (2026-12-07); on the T-28 and the Bradley, whose tracks
are in plain view, in the Lab's preview only (2026-12-08).

**Status (2026-07-26):** IN-GAME: the tread renders complete and the conveyor plays (the 211-translation-curve
move clip verified in the shipped clip data and on the map) after the five-layer spike-plague fix chain — see
Animation-Pitfalls → "The spike plague". OPEN: a residual idle micro-twitch triggered by the link system
(mesh/bones/state machine all eliminated by isolation launches); current suspect split: link bones vs
RotationTranslation playback.

**By hand** — the recipe the tool automates (still worth knowing when a model needs judgment):

1. **Import** the static model (`File ▸ Import`). Delete junk (stray spheres, ground planes).
2. **Add an armature** (`Add ▸ Armature`), enter Edit Mode on it, and create one bone per moving part:
   a **Root** at the origin, one bone per **wheel** (head at the wheel's CENTER — snap the 3D cursor to the wheel
   mesh: select it, `Shift+S ▸ Cursor to Selected`, then in the armature `Shift+A` a bone there), and a **Turret**
   bone at the turret ring if there is one. Parent wheels/turret bones to Root (in Edit Mode: select child, then
   Root, `Ctrl+P ▸ Keep Offset`).
3. **Name the bones** what you'll reference later: `Root`, `Wheel_F_L`, `Wheel_F_R`, `Wheel_R_L`, `Wheel_R_R`,
   `Turret`, `MW_T`… (these names are what `turretBone`/`muzzleBone`/`socketBones` substring-match).
4. **Skin rigidly** — no weight painting: select a wheel MESH, then the armature, `Ctrl+P ▸ Armature Deform`
   (empty groups), then in the mesh's Vertex Groups panel add ALL its vertices to its wheel-bone's group at
   weight 1. Repeat per part; everything that doesn't move gets full weight on `Root`. (Separate loose parts
   first if the model is one mesh: Edit Mode, hover a wheel, `L` to select linked, `P ▸ Selection`.)
5. **Author the `Spin` action**: Animation tab, new Action named `Spin`. Frame 0: keyframe every wheel bone's
   rotation at 0 (`I ▸ Rotation`). Frame 15: rotate each wheel bone **about its axle axis** (usually local X —
   `R X X` then the angle) by e.g. `-360°` and keyframe. Set ALL keyframe interpolation to **LINEAR**
   (select keys in the Dope Sheet, `T ▸ Linear`) — constant speed = a seamless loop when sliced.
   Frame 0 is deliberately the rest pose: `Spin[0..0]` becomes the motionless Idle.
6. **Export GLB** (`File ▸ Export ▸ glTF 2.0`), include the animation.
7. **Factory/Lab**: Animated + State-driven, Idle/reference `Spin[0..0]`, Movement `Spin[5..15]` (or any slice —
   the speed step controls apparent speed), **Convert raw rig ON + Fix 100× OFF** (the rotating-bone fling trap,
   see Pitfalls). Bake.

The wheel-spin *rate* never needs to be physically right in the source — slice steps (`/N`) tune it at bake, and
the wheels only play while moving anyway.

### Level 3 — Full character rigs, including messy auto-rigs *(the breakthrough)*

Humanoids and creatures with real skeletons — including **auto-rigged downloads whose rest pose is scrambled** and
whose clips assemble the body every frame with location keys (typical of Sketchfab auto-rigs; these are unplayable
in the engine as-is, which is where the "not possible" consensus came from).

- **Examples shipped:** the Combine soldier (62-bone ValveBiped) — stands, turns with movement, **idles standing,
  runs while moving**, attacks.
- **What you do:** tick **"Convert raw rig"** in the Animation Lab and bake. The conversion is automatic: it makes
  the clip's first visual pose the new rest pose, re-derives the entire animation as pure rotations, renames bones
  so the engine's sorting can't scramble them, and exports unit-clean (usually with "Fix 100×" OFF).
- **If the result is mis-oriented:** add a Rotation and probe one axis at a time — and judge **in-game**, not in the
  preview (the preview's orientation is meaningless for animated models).
- **Connected bone chains place exactly** (fixed 2026-11-03). A rig whose bones share joints, like a mech's legs, no
  longer stretches when placed; the light assault mech's legs stand on the ground again.

## State-driven characters (idle / run / after-move / combat / attack)

A character can play **different clips per state**: tick **"State-driven"** in the Animation Lab and pick
an **Idle clip** (plays standing), a **Movement clip** (loops while the unit travels — a run cycle), and optionally
an **After-movement clip** (played once on stopping, then back to Idle), an **Attack clip** (played when the unit
fires a ranged attack — the runtime hooks the game's own per-pawn fire sequence, so the exact shooting pawn
animates in battles and bombards alike), and a **Combat-idle clip** (a weapon-raised stance that replaces Idle
while the army is locked in a battle, from deployment to resolution — a single-frame pose clip works and is
auto-padded at bake time). Priority: attack > movement > after-move > combat-idle > idle.

Source clips are often authored as a single trigger-pull pop (the soldier's `shootAR2s` is 0.17 s) — the sim fires
once per attack, so at face value that's a blip. The **Attack repeats** slider replays the clip N times per trigger
(window = N × clip duration; 18 ≈ 3 s of sustained fire) and is **runtime-only**: change it, *Save (no bake)*,
rebuild the mod — no re-bake.

**Stance idles & pacing (artillery — 2026-07-19):** two rules make a deploy-style unit work, both data-only.
(1) The primary clip is the **reference** — keep the FULL motion there and put the deployed hold in
**Idle stance (override)** (`deploy[179..180]`); a stance baked as the primary renders as the travel pose in-game.
(2) Pacing is a **slice speed step** — `deploy[179..0/12]` folds at 12× (~0.6 s); an *empty* Pre-movement clip is
the legacy instant snap. The full worked recipe and every trap behind these rules:
[Animation-Pitfalls.md](Animation-Pitfalls.md).

All clips come from the same model file and bake against **one shared skeleton** in a single pass — pick, bake,
done. This is what makes a humanoid read as a *unit* instead of a statue gliding across the map.

**Wheels on a deploy-converted vehicle** — *the tooling below works, but only for a rig whose clips share a
frame with its rest pose. On the M114 howitzer it does NOT: its converted clips sit 90° rotated (and the legacy
one at 2× scale) from its own rest, so an authored wheel roll pivots about the wrong point in-game no matter
how correct the input. Read [Animation-Pitfalls ▸ "Authoring INTO a converted rig"](Animation-Pitfalls.md)
before using this. A source that animates its own wheels — the T-62 — needs none of it.* Its clips are
poses (fold / folded / unfold), so nothing rolled the wheels while it travelled. The fix is **baked, in the
Lab**: the deploy section's **Wheel bones (roll while moving)** (`deployWheelBones`, pick the wheel parts),
**Axle axis** (empty = AUTO: each wheel's thinnest skinned extent), **Loop frames** (15) and **Degrees**
(−360) make the converter key a LINEAR roll of those bones into the **`folded`** role clip — the travel
stance becomes a 16-frame loop — and the **Movement clip is `folded[1..15]`**: folded legs + rolling wheels,
one baked clip, previewable like any other. A model converted before this existed is retrofitted in place
without re-converting: `blender -b -P Tools/add_role_clips.py -- <deploy_converted.glb> 0.999 "" "l_wheel,r_wheel"
AUTO 15 -360 wheelsonly` (rebuilds only `folded`; a `.bak` is written), then set the Movement clip and Bake.

*Never re-orient the wheel bone.* The converter keys the roll about the **local axis nearest the axle** and
leaves the bone's rest exactly as built (its head is already at the wheel centre). Pointing the tail along the
axle — the convention the Vehicle Lab uses for rigs it *builds* — gives the bone a non-identity rest rotation,
and Amplitude's skeleton bake then mangles that bone's offset: measured on this rig, a clean FBX
`local T = (21.096, 0, 0)` came out of the bake as `(-0.00932, 0, -0.00466)`, putting one wheel's pivot ~0.93
**below** its hub and the other the same distance above, so the wheels rotated about a point at ground level
and swept underground. Identity-rest bones (the trail legs) bake symmetric and correct — that contrast is the
diagnostic (drill 2026-08-22).

**Verify a wheel bake without launching the game:** parse `Assets/Resources/<name>_Skeleton.asset` (plain YAML)
and compose each bone's `Local` TRS up its `ParentIndex` chain — a left/right wheel pair must come out
symmetric, differing only in the sideways axis. Asymmetric heights mean the pivot is wrong and no amount of
in-game staring will explain it. If the wheels roll the wrong way, flip the sign of **Degrees** in the Lab and
re-bake; the preview's ground arrow shows which way is forward.

**Watch it move — in the Lab** (2026-08-22): the Lab's model preview draws the rig's *bind pose* (no skinning),
and the raw-model `▶` picker scrubs the **untextured** source, where a dark wheel against a dark hull reads as
motionless. So the preview now has a **Play clip** row: pick a baked role clip (Idle / Movement / After-move /
Pre-move / Attack), and it plays **textured and skinned** in the same view — Pause, a scrub slider and a speed
slider (slow a 0.5 s wheel loop down to judge the roll). It plays the *baked* FBX, so it is the honest preview
of what the game will play; re-Bake to refresh it after changing a clip range.

### Clip slicing — one long clip, many states

Any clip field accepts a **frame range**: `deploy[0..180]`. The slice is cut from the source clip at bake time —
no Blender work needed. `start > end` plays the segment **reversed** (a fold from an unfold); a single frame
(`deploy[180..180]`) becomes a **held stance**. Many downloadable models ship one long clip containing several
motions in sequence — slicing turns that single timeline into a full state set.

**Worked recipe — artillery on one clip** (a deploy timeline `0..180` with a recoil tail `180..250`):

| State | Clip spec | Meaning |
|---|---|---|
| Idle | `deploy[180..180]` | held deployed stance |
| Movement | `deploy[0..0]` | held folded/travel stance |
| Pre-movement | `deploy[180..0]` | folds when it starts moving (reversed) |
| After-movement | `deploy[0..180]` | unfolds when it stops |
| Attack | `deploy[180..250]` + Attack repeats 1 | the recoil kick on fire |

Plus **Clear aim layer (artillery) ON** — vehicle/artillery donors stream aim & wheel junk into the game's
procedural bone layer that must be cleared (characters leave it OFF; that layer carries their facing).

## What this unlocks

New infantry, animated creatures, robots, crewed artillery, fantasy units, nonstandard skeletons — anything whose
motion can be expressed (or re-expressed) as bone rotations.

## Current limits, honestly

- **Translation *motion* plays only with Keep bone translations** (HAF's bake is rotation-only by default; the engine
  itself carries per-bone translation, 16-bit-quantized into the bone's bbox). Without it, sliding parts need the
  far-pivot rotation trick.
- **Keep bone translations with Convert raw rig off** keeps the attack clip's slides and the move clip's slides larger
  than 0.5 units, whether the clip is a whole action or a slice of one (`Clip[10..40]`, since 2026-11-07). Each clip
  keeps its own sliding bones, except that a bone whose keys are garbage (NaN or huge) in any clip loses them in all.
- **Multiple armatures in one file:** only the first is used.
- **Morph targets / shape keys** aren't supported on the conversion path.
- Keep models to a sensible triangle budget (the "Reduce to ~tris" field; ~24k default) — the whole roster shares
  one GPU pool ([Vertex-Budget.md](Vertex-Budget.md)).

## "Is it my model or the pipeline?"

Run the *Is rig conversion still correct? (control rig)* row in `Tools ▸ HAF ▸ Bake Tests…`: it synthesizes a known-good rig, bakes it through
the full pipeline, and verifies every engine invariant. If the litmus passes, the pipeline is fine — the problem is
in your model, and the symptom table in [Factory-Manual.md §16.5](Factory-Manual.md) maps what you see in-game to
what's wrong with the rig.
