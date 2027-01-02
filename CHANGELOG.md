# HAF — Milestones & project history

A reverse-chronological-ish log of capabilities as they were first proven in-game, with the war stories
behind them. This is the project's memory: what was hard, how it was cracked, and when. For *what HAF does
today*, see the [README](README.md) and the [docs index](docs/README.md); this page is the trail that got us here.

Dates are first-verified-in-game. Many entries pre-date the dating convention and carry no date.

---

## Infrastructure

- **A unit without a second shell bombards with its normal one (2027-01-01, user, on ENC's mortar; the error is gone in the game).**
  A pawn definition has one shell for a battle and a second one for a bombardment on the map, and there is a definition per culture. ENC
  gave the mortar the Bombard ability and the second shell on one definition only. The game then launched nothing and threw a
  `NullReferenceException` every frame from that shot on. HAF now lends such a unit its normal shell while the game
  prepares the strike, and a strike without any shell is not launched. Units that have a second shell are untouched. See
  [Projectiles](docs/Projectiles.md#two-shells-a-battle-and-a-map-bombardment).
- **Every push now runs the map view and rotation drill (2027-01-01).** The saved map view, free rotation and the
  turned yield icons hook the game's own camera and renderer, and the drill that holds them ran only in the Unity mode, which a
  person has to start. It is now the last game drill of the push. Two things came with it: `PollListTests` fails when a
  per-frame poll loses its line in `Plugin.Update` (the drill calls the polls itself, and the unit suite passed without
  the line), and the drills that open Unity on every push now take their temporary project out of Unity Hub's list of recent
  projects. See [Testing](docs/Testing.md).
- **A model can wait for its unit before it takes room on the GPU (2027-01-01; two short runs in the game, 42 % of the buffer filled where it was 91 %; a
  unit type that first appears during play not seen yet).** The pawn layer's index buffer ends at 16,777,216 and gives no room back during a game, and every model of the pack was stored at start. In one late game 45 of
  78 models had no unit on the map and took 49 % of it. `[Buffers] LoadOnFirstUse` (off by default) registers a model with its
  skeleton alone and stores its meshes when its unit first appears; the log gives the milliseconds that costs. Leaving out the
  game's own replaced vehicle bodies, the first idea, would free 2.8 % at most. A review after the merge found that the models seen in one game were stored
  again at the start of the next one in the same run; they now wait again when the game is left (not seen in the game yet). The warning
  about a full buffer now names the setting, and a failed smoke test says how many models wait. See
  [Vertex-Budget](docs/Vertex-Budget.md#load-a-model-when-its-unit-first-appears-loadonfirstuse).
- **Reducing a model no longer has to distort its texture (Vehicle Lab, 2027-01-01).** The reduce dials
  used Blender's collapse, which weighs the shape alone: on a flat hull every vertex is free, so the plating lines were
  dragged out of place. With a dial's **texture** box ticked, that group is cut with HAF's own collapse instead
  (`editor/TextureReduce.cs`): a vertex only moves onto a neighbour, the slide of the picture is part of the cost, and the
  file's stored shading is carried along. On the USS Iowa the surface with a visibly moved picture went from 15.7 % to 0.9 % with every box ticked, and to 1.1 % with three, for a sixth of the extra quads. Off by default. See
  [Vehicle-Lab-Quickstart](docs/Vehicle-Lab-Quickstart.md#keep-the-texture-in-place).
- **The push checks no longer end with one drill running alone (2027-01-01).** The Workshop golden drill judges three
  models at once and starts with the other drills. Measured under the gate's lock on 77 sources: 979 s one after another in a push the same evening, 393 s with
  four at once and no other check beside it, every row the same. Four peaked at 7 GB together and left 0.9 GB of memory free on the 32 GB PC, so the default is three. Every gate also times a start of
  `bash.exe` and warns when it is slow: that, not the checks, had made pushes take 80 to 107 minutes, and a restart of the PC
  cured it. See docs/Testing.md, *Several sources at once* and *The gate times its own shell first*.
- **A Model Fuser box turns double walls that were stored inside out (2026-12-31, user, on the battleship Rodina: "some of the
  secondary turrets remain partially transparent after fusion").** The download is wound inside out nearly everywhere
  under double-sided materials. The fuse turned the ship round its six secondary turrets and kept their shells (329
  faces, 116 twins in front / 65 behind) under the rule of 2026-09-24 that an undecided double wall is left as authored.
  That rule stays. With **Turn double walls stored inside out** ticked (off by default) the fuse first asks what the sheet
  shows the game's cameras, and from below and level from the four sides. Backs and next to no fronts: turned. Unticked,
  the fuse writes what it always wrote and the report counts such sheets. On the Rodina 2,420 sheets; from ten directions 1,069 see-through cells closed and
  none opened. A first cut that asked straight views only was refused by a review before it was pushed: it turned right
  floors under a roof and right inner skins of gun tubs. A second review found three faults with the box ticked, fixed before the merge: a turn the report promised and a
  narrow brim took back, faces turned into the plane of another part's front, and a lower deck turned for what it shows from below. See docs/Testing.md,
  *A double wall stored inside out*.
- **A detector can fail, or detect double (2026-12-31; not yet seen in the game).** `"criticalDetection"` in
  `haf_naval_stealth.json` has four numbers: the chance of a critical failure and what the detection is multiplied by then
  (example: 0.1 and 0), and the same for a critical success (0.1 and 2). Every unit, aircraft on patrol and district rolls for
  itself once a turn, when the game takes the stealth, and again for each air strike; infrastructure does not roll. What rolls is what a
  `stealthThreshold` left. A hidden unit whose detectors all failed loses nothing that turn and regains nothing; an air strike
  whose detectors all failed is anonymous. The screens keep showing the values without the roll. The rolls follow from the map's seed,
  the turn and the detector, so nothing is saved, a loaded save rolls the same and so does every player's game. A file without it means what
  it meant. See [Naval-Stealth-Detection](docs/Naval-Stealth-Detection.md#criticaldetection-can-a-detector-fail).
- **An air strike is anonymous or it is not (2026-12-31; not yet seen in the game).** With `haf_naval_stealth.json` that is now a plain
  yes or no: hostile air detection at the target finds one of the aircraft, and the victim's report says who struck; it finds none,
  and the report says "Anonymous". Before, a bomber stayed anonymous until its stealth was worn down to 0. Being found still costs it that
  stealth. And the report of a strike that nobody found says "Anonymous" also when anti-air fired at it, where the unmodded
  game names the striker. War support for a killed unit still goes to the real striker, as in the unmodded game. A stealth bomber that should pass an old radar gets a `stealthThreshold`. See
  [Naval-Stealth-Detection](docs/Naval-Stealth-Detection.md#an-air-strike).
- **Outdated detectors can miss modern units: the stealth threshold (2026-12-31; not yet seen in the game).** `"stealthThreshold"` in
  `haf_naval_stealth.json` gives a hidden unit (per class, or by name) a number that is taken off every single detector before
  they are added up; one with nothing left does not count, however many there are. A nuclear submarine with 5 loses 5 to a destroyer
  of 10 and nothing to ten destroyers of 5. It holds for land, naval, air and security detection, for districts,
  infrastructure and air strikes, and in the hint for a hidden army's move. 0, the default, is the rule as it was. See
  [Naval-Stealth-Detection](docs/Naval-Stealth-Detection.md#stealththreshold-outdated-detectors).
- **Spies can be found by police: a fourth detection value, security (2026-12-30; seen on the screen, not yet at work in the game).**
  `"securityDetection"` in `haf_naval_stealth.json` says who gives it (units, districts and above all infrastructure: City Watch,
  Police Force, Secret Police), and `"security"` under `revealedBy.units` which units it finds: in the example the spies,
  Commandos, Special Forces and Partisans. Ordinary armies then no longer find those. Scouts do, slowly: the example gives
  each of them 1. The Intelligence screen shows it in violet, only while the file uses it; the land value there is now light brown, and the detection sign makes room for the numbers in the pin and the popup. A file without it means what it meant. See
  [Naval-Stealth-Detection](docs/Naval-Stealth-Detection.md#securitydetection-spies-and-police).
- **More units can detect more (2026-12-30; not yet seen at work in the game).** In the game one unit in a territory detects as
  much as twenty: only the best one counts. `"unitQuantity": { "diminishingFactor": 0.5 }` in `haf_naval_stealth.json`
  makes the others count too, sorted by strength: the strongest in full, the second for half, the third for a quarter
  (strongest + second x r + third x r² ...). Any factor from 0 (the game's rule, and what a file without it means) to 1 (every unit in
  full). One factor for all the values, or one for each; armies and aircraft on patrol are two groups, and of the districts the
  best alone still counts. The land value stays the game's own property with the further units put on top, and
  the Intelligence screen, its popup and the hint for a hidden army's move show it. See
  [Naval-Stealth-Detection](docs/Naval-Stealth-Detection.md#unitquantity-do-more-units-detect-more).
- **Ships and aircraft can have a detection value of their own (2026-12-30; of it only the pin and its popup have been
  seen in the game, with the naval value alone).** The game wears every
  hidden army down with one detection value per territory, so a spy catcher finds a submarine as fast as a destroyer
  does. With `haf_naval_stealth.json` in `BepInEx/config` there are three values: land (the game's own), naval and air.
  The file says which value finds a hidden unit (`land`, `naval`, `air`, or a list of them of which the highest counts;
  per class - land, sea, air - and per unit name), and who gives naval and who gives air detection: per class a share of
  the regular detection a unit or district already has, per unit or district name a fixed value, and per infrastructure
  name a fixed value that every territory of the city that built it gets on top. The
  game checks hidden aircraft only where they are based, so no detection at the target ever told who made an air strike.
  Now hostile air detection where they strike does (missiles from a hidden submarine are judged without taking the submarine's
  stealth; nuclear strikes, which the game announces, are left alone). The Intelligence screen shows the naval and air values with the
  regular one: on a second line of a territory's pin, in its popup, which also says where each value comes from and
  which units it finds, and in the selected territory's line; the look is two config lines, `[Stealth] NavalStealthPinText`
  and `NavalStealthLabelText`. The hint under the cursor for a hidden army's move ("will be discovered in
  N turns") counts with the value that finds that army. Nothing is added to the game's data or to a save: the values are computed
  when they are asked for. One transpiler puts a branch in front of the eleven places the game reads "the best hostile
  detection here" for a hidden army (aircraft and missiles aboard a ship are found the way the ship is, because the
  game unmasks a ship whose squadron is found); without the file the branch falls through to the game's own instructions, and
  a game that changed one of the nine methods switches the whole feature off with one warning, at start-up or
  later. One mistake in the file (a wrong value, a name that is no setting) switches the whole file off and the log
  names the setting. It changes the simulation: in multiplayer every player needs the same file and the same
  switch. Not covered: the AI's planning for its hidden ships, the breakdown lines
  of the stealth tooltip, the stealth-activity warning when a submarine and a spy share a territory, and a bonus to
  naval or air detection alone.
  The push gate runs it on the game's own stealth code (`tools/naval_stealth_game_drill.sh`). See
  [Naval-Stealth-Detection](docs/Naval-Stealth-Detection.md).
- **Vehicle Lab checks the 90° yaw before offering it** (2026-12-29, PR #424). The shortcut requires axis-aligned
  bounds in both poses and clears the along-Y rule without newly standing a track on end. Where a wide belt needs
  wheel spacing to pass, the shortcut uses that spacing only with individual wheel parts and no extra rotor
  clusters. The half-track that prompted the warning still gets the shortcut. Generate names the track and advises
  aligning the hull with X or enabling Static tracks. See [Testing](docs/Testing.md), *A moving tread runs along X*.
- **The slow tiers leave a record, and every push says how far behind master they are (2026-12-28, the tenth
  critical review: the Bake Tests and the Unity drills were seven pull requests behind, the third review in a row
  to find the Bake Tests so).** The Bake Tests' Everything set takes four to five hours and the gate's Unity mode half an hour;
  both run when somebody starts them, and until now a run left nothing behind - the report is overwritten by the next
  one and named no commit, so "which code did the last run see?" was answered from golden headers and file dates. A
  finished run of either now appends one line to `Logs/haf_slow_tier_runs.txt` in the Unity project (the time, the
  verdict and counts, whether it was the whole Everything set, whether it was stopped, whether Blender was there, the
  commit), the Bake Tests
  report has a `Code:` line, and the push gate prints before its verdict, per tier: the last complete run and the
  number of changes merged to master since that touch the code it runs, with the pull requests named
  (`tools/slow_tiers.py`; the summary goes to `PROGRESS.md`). The commit of a Bake Tests run is read three times -
  when Unity loaded the package, at the start and at the end - and a run whose readings differ names no single commit
  and is held to the one furthest behind when all readings are available. Unity gate runs with skipped or unfinished
  drills leave a partial record. The report runs independently of the push verdict: nothing it finds can fail a push.
  **The first push of this counted one short, and a second reader of the pull request found it the same day:** for a
  run on a local merge - what the editor's checkout holds - git's path-limited log drops the first merge after the
  master commit that merge holds, so today's Bake Tests run read "1 behind (#418)" where #417 and #418 both change
  the editor, and exactly one merged pull request read "up to date". The count now reads each commit of master's own
  line against its first parent ("2 behind (#418, #417)" on the same line). From the same reading: a run without
  Blender no longer counts as a whole run; a line is read only whole, and a writer starts a new line after a cut-off
  one; a merged branch the run already held is not counted, and unmerged code the run held is said; the two
  languages share one line file instead of two constants. Checked by 34 unit cases, 62 tests on a repository built
  for them, the gate's own tests, and the Unity drill of the real window (194 checks of the record in its two
  launches, passing 2026-12-28). Not done: no real Everything run or Unity-mode gate has written a line yet, so both
  tiers read "not on record" until the next run of each; a change to a tier's own drills under `tools/` is not
  counted as "behind". Details:
  [Testing](docs/Testing.md), *How far the slow tiers are behind*; the review's findings are in
  [Review-Backlog](docs/Review-Backlog.md), *From the 2026-12-28 critical review*.
- **Vehicle Lab: the whole gun rolls back when it fires, and forward again (2026-12-28, user, on the WW1 anti-tank
  gun's own animation: "I think the cannon need drive physicly backwards and back after firing ... the unit need to
  move in game backwards and forward again like a real gun").** The source animation does two things at the shot: the
  barrel slides back 7.05 units (the tube 4.0 into its jacket, the jacket 3.2 on the carriage), and from frame 73 the
  whole gun rolls back 20.25 units of its 52.4, the wheels turning 179 degrees, and stays there. The Lab had the first
  (`Recoil (fraction of tube)`); nothing moved the carriage. [Animation-Pitfalls](docs/Animation-Pitfalls.md) records
  that a bone's own translation does not show in game and that an ancestor's rotation moves a bone, which is why the
  barrel's recoil is an arc under a far-pivot arm. **Roll back (fraction of tube)** is that construction above a whole
  rig: `RootRoll`, an arm whose pivot sits distance / tan(2 deg) below the middle of the wheels, and `RootRollBody`, a
  second body bone under it that every other bone and the body's own mesh hang from. The `Recoil` clip turns the arm by
  distance / radius times a travel curve - back over 3/10 of **Roll-back frames** (fast at the shot, slowing), held
  to 4/10, forward over the rest, one more frame at rest - and turns each wheel on the ground by rolling contact:
  (distance / radius) x ((axle x up) . back), whatever the Spin dial says. Every frame is keyed. On that gun: Roll back
  1.47 of the 13.7 tube = 20.18 units, the wheels 171.7 degrees; in the exported file the wheels' middle stands 20.18
  back, 0.35 lower, and is exactly home at the end; a wheel's lowest point moves at 1% to 4% of the axle's speed while
  it rolls. The roll works without a barrel recoil (the clip is then the roll's alone), from a Cradle alone, and holds
  the deployed pose as the recoil does. A tracked vehicle keeps its wheels and belts still. The script
  (`rollback=<permille>|<frames>`, two whole numbers, so no float parse to keep in step) and its C# port make the
  same file; the keys leave every pose bone as it was. Absent, nothing changes: no bone, no key. Three reviews of the
  first version changed it: the wheels' direction came from the Spin dial's sign; the arm stood at a quarter turn from
  its parent, which the game's clip encoder would store as a small turn at rest - 0.4 units of the whole model on an
  arm this long; the roll ended on the clip's last frame, which the game's importer never samples; and an upright
  round tube passed for one with a direction. Known and kept: the model tilts 2 degrees at the far end; the encoder's
  first step away from rest is 2% of the travel; the roll follows the tube as the model stands, also on a turret.
  **Not baked in Unity, not seen in game** - where the older bullet of Law 5 ("renders as a small in-place pitch")
  would mean a gun that only tilts. [Testing](docs/Testing.md), *The whole gun rolls back when it fires*.
- **Tech screen: a card's image can be scaled, 50 to 150 percent, per technology (2026-12-28, user, with a screenshot
  of the Tech Tree window: "could you add the ability to scale an image between 50 and 150% size"; drilled, NOT yet
  seen in the game).** A **Scale** row between Offset and Mirror, a slider with a number field and a 100 button. The
  image grows and shrinks about its centre, here and in the game.
  - **How:** the hook sets the size of the image's box through the game's own setter (`UITransform.WidthHeight`) and
    moves the two anchors that hold it by half the growth. The game stretches the picture over that box (UnityPy:
    `stretch` on, no children). The texture scale, which the mirror uses, was not an option: a picture enlarged that
    way is cut off at the box. The faint backdrop keeps its size, as it does for the offset.
  - **One list entry:** `"scale"` beside x, y and mirror in `haf_tech_card_art.json`; absent (an older list) is 100.
  - **The tooltip and the screen edge** count the size in: the X from which the tooltips open beside the card, and the
    note in the side strip on what the game cuts off (at 150 percent an image at X = 0 already loses up to 40 units).
  - **All or nothing:** size and anchors are written as one; a failure in any of the three setters puts all three back.
  - **Measured:** 17 more checks in the game drill (85 in the main run, 155 in all), 15 more in the Tech Tree window
    drill (418), 37 more unit cases.
- **Model Fuser: a skinned part is fused, in the pose its skeleton holds it (2026-12-27, user, on a WW1 anti-tank
  gun from Sketchfab: "it seems I'm unable to fuse").** The gun is an animated `.fbx`: one skeleton of 8 joints and 47
  parts, every one bound to it. The fuse had refused any skinned part since its first day (`'Object_31' is skinned —
  fuse static parts only`), so none of the five groups could be fused, and the status that said so was gone with the
  next **Save groups**. Now a skinned part is fused like any other and the shell is a static part: no joint weights,
  the fused source loses its skin with its mesh, the skeleton and every part left unfused stay as they were.
  **Which pose** took a measurement. The Workshop draws a skinned part as its stored vertices under its own node; glTF
  draws it through its joints. On the gun the two are 25.49 apart: the skeleton lifts the whole model onto the ground
  (Blender 5.1's import of the file: mesh data from Y = -25.34, evaluated from 0.15). A first cut fused the parts
  where the Workshop draws them, 25.49 below where the Vehicle Lab's probe places a part left unfused. The
  fuse writes the posed part, the one HAF's reader computes (`HafTransforms.WorldPositions`), at the pose that
  reader and the Lab's probe evaluate: the joints as the first animation has them at time 0. `FuseNodes` and
  `FuseGroups` plan against world-space posed geometry (`GlbDisconnectedParts.Skin.cs`) so each group and the
  parts around it are evaluated in one pose. The fuse appends the shells to the source document. A fuse whose
  groups hold no skinned part makes no twin and writes the bytes it wrote before. The fuse report says how far the
  skeleton holds each group's parts from where the preview draws them, and the Fuser's status says it once for the
  run. **Not done:** the Workshop's own preview, size column, mirror finder, Plane cut and Split still read a skinned
  part unposed, so a partly fused output of such a model is drawn with its shells apart from the parts left unfused
  ([Review-Backlog](docs/Review-Backlog.md)). A review of the pushed PR changed four things: the pose (it was the
  joints' stored transforms), a skinned part in no group that cannot be read (it refused the whole fuse; it is now
  left where its node places it and named), a skinned part under a mirrored node (its faces were reversed; its own
  node is ignored, mirror and all), and a run of several groups (planned twice; it now looks first). Checked: 16
  new tests in 37 rows - the twin against `GlbReader` + `HafTransforms`, the fuse against the same parts as static
  parts at the posed place, the parts round a group, the Cutter's split children over one buffer - with twenty-four
  planted changes in two rounds: twenty-one refused by name, two that change no result, one withdrawn with its code; on a copy of the gun the five groups fuse in about a second, the shells' boxes are Blender's
  evaluated ones to four decimals and one rendered view differs from the posed source in 183 of 630,000 pixels, and
  the Lab's Blender probe lists a partly fused copy's shells and unfused parts in one frame
  ([Testing](docs/Testing.md)). Not checked: the window in the editor, a
  Vehicle Lab Generate or a bake of such a shell, a skeleton that changes the model's shape.

- **The Animation Lab window in named sections (2027-01-01; no change in behaviour meant, none found).** `OnGUI` of
  `editor/AnimationLabWindow.cs`, one method of 755 lines, is 23 lines that name the sections; each is a private method,
  29 new ones. What the window draws is kept as a list, the same before and after the split, and new
  tests hold that a locked entry cannot be baked, that a clip row sets what it shows and that a save keeps every setting
  the window draws. See
  [Testing.md](docs/Testing.md), "The Animation Lab window in named sections".
- **The Model Workshop window in named sections (2027-01-01; no change in behaviour meant, none found).** `OnGUI` of
  `editor/ModelWorkshopWindow.cs`, one method of 668 lines that draws both the Model Cutter and the Model Fuser, is a
  dozen lines that name the sections; each is a private method, 31 new ones. Tests came first: what the two windows draw
  is kept as a list, as the Model Factory's is, and new tests hold that Split, Fuse, Cut and the marks buttons first ask
  whether the rows still describe the file (all but Load marks, which never did). See [Testing.md](docs/Testing.md), "The Model Workshop window in named
  sections".
- **The Model Factory window in named sections (2026-12-31; no change in behaviour meant, none found).** `OnGUI` of
  `editor/ModelFactoryWindow.cs`, one method of 809 lines, is 38 lines that name the window's rows and sections; each is
  a private method, and so is what a click on Clone or Remove does. Tests came first: everything the window draws is
  kept as a list that is made from the source and is the same before and after the split, but for the lines about the
  dropdown's choice that moved. New is also a test of Remove's order: undo copy, registry, then the files. See
  [Testing.md](docs/Testing.md), "The Model Factory window in named sections".
- **The rig's action stage in named stages (2026-12-30; no change in behaviour meant, none found).** `RunStage4`, the
  810-line method that writes a vehicle's clips (Spin, Furl, Deploy, Recoil), is the class `BlenderVehicleRig.Stage4Run`
  in the same file: 19 stage methods run in the old order, its 14 local functions as methods, 37 shared locals as
  fields, each of its 26 returns a `return false;` that ends the run. Old code and new give the same scene, log and file
  on all 385 jobs of the vehicle_rig drill (77 saved recipes, 308 fixtures; 323 of them run this stage; one-off), and
  Blender parity passes, 14 of 14 steps, with 374 of the 385 equal to Blender through the export and 11 left by name as
  before. Six tests hold what the compiler does not see, by rules now shared with stage 3 (65 planted faults, one-off,
  each fail one by name). Not run in the author's editor on screen or in the game. See [Testing.md](docs/Testing.md),
  "The action stage in named stages".
- **The animated bake in named stages (2026-12-30; no change in behaviour meant, none found).** `BuildAnimatedInner`, the
  852-line method that bakes a unit with a rig, is the class `UniversalBaker.AnimatedBake` in a file of its own: 22
  stage methods run in the old order, 85 shared locals as fields, each of its 57 refusals word for word in its stage.
  Moved by the script that split the static bake. By one-off checks outside the repository: the names mean to the
  compiler what they meant, and 45 cases in Unity (35 bakes of 14 models, 10 meant to be refused) come out the same
  from master's code and this one - meshes, clips, textures, skeletons, prefabs, Console lines. In the repository: six
  tests hold what the compiler no longer sees (one-off: 64 of 70 planted faults fail one by name). Not run in the
  author's editor on screen or in the game. See [Testing.md](docs/Testing.md), "The animated bake in named stages".
- **The Vehicle Lab window in named panels (2026-12-29; no change in behaviour meant, none found).** `OnGUI` of
  the Vehicle Lab, the 1,254-line method that drew the whole window, is 40 lines that call the window's sections in
  order: 16 new private methods of the same class, three of them inside the parts section. Moved by a one-off Roslyn
  tool that asked the compiler's flow analysis about every cut; all that is handed over is the part list (`list`,
  and the filtered `shown` inside the parts section), and no field was added. By one-off checks outside the
  repository: put back together the panels are the 1,237 non-empty lines of the old method's body, in order, and each
  of 2,817 names in them means to the compiler what it meant; a temporary Unity editor drew the old and the new window
  in 50 states over 12 saved recipes, 137 pictures and 50 dumps of its serialized fields, all 187 the same. In the
  repository: four tests hold the order of the panels and what is handed to them (50 planted faults, one-off, each
  fail one by name). Five of the six Unity drills that open the Lab pass; the sixth, the Generate acceptance, fails on
  one recipe saved again that night, whose golden is older ("stale by input, not by code"). No mouse click went
  through the window; not run in the author's editor on screen or in the game. See [Testing.md](docs/Testing.md), "The
  Vehicle Lab window in named panels".
- **The rig stage in named stages (2026-12-28; no change in behaviour).** `RunStage3`, the 1,051-line method that
  builds a vehicle's armature and skins its parts, is the class `BlenderVehicleRig.Stage3Run` in the same file: 19
  stage methods run in the old order, its 11 local functions as methods, 63 shared locals as fields, each of its 26
  returns a `return false;` that ends the run. Moved by the script that split the fuse run and the static bake.
  Blender parity: 14 of 14 steps (Blender 5.1.2); in the vehicle_rig drill 370 of 381 jobs equal to Blender row for row through
  stage 5 (73 saved recipes and 308 fixture jobs; 11 left by name as before, five of them saved recipes), and all 317 export
  jobs equal to Blender's bytes. Old and new were each held to Blender, not to each other.
  Six tests hold what the compiler does not see; 21 planted faults each fail one by name. Not run in the editor on screen or in the game. See
  [Testing.md](docs/Testing.md), "The rig stage in named stages".
- **The static bake in named stages (2026-12-28; no change in behaviour).** `BuildInner`, the 913-line method that
  bakes a model without a rig (static units, districts, props, projectiles), is the class `UniversalBaker.StaticBake`
  in a file of its own: 25 stage methods run in the old order, 66 shared locals as fields, every refusal word for
  word in its stage. The lines were moved by the script that split the fuse run. 29 real bakes in Unity (22 from
  the registry, 3 direct `.obj`/`.fbx` sources, 4 refused) come out the same from master's code and this one - meshes,
  textures, prefab, the SDK's skeleton, Console lines - and the Bake Tests' feature rows read 37 of 37 on both. Not
  run in the editor on screen or in the game. See [Testing.md](docs/Testing.md), "The static bake in named stages".
- **The fuse run in named stages (2026-12-27; no change in behaviour).** `PlanFuseCore`, the 2,280-line method that
  planned one fuse group, is the class `GlbDisconnectedParts.FuseRun`: 21 stage methods run in the old order, the 26
  local functions as methods, 120 shared locals as fields, in six files. The lines were moved by a script that
  rewrote only declarations. The 58 fused models come out byte for byte the same from master's build and this one in
  four option sets (228 pairs), report lines included. Time is unchanged on Unity's standalone Mono; on the .NET
  Framework a welded fuse's lap-strip check runs in about 0.6 of the time. Not run in the Unity editor. See
  [Testing.md](docs/Testing.md), "The fuse run in named stages".
- **One glossiness image at two factors generates in C# (2026-12-27, a War Thunder S-100; user: "it texture only
  becomes visible after baking").** The Vehicle Lab generated that model in Blender on every run - "a
  specular-glossiness image shared by materials of different glossiness (not measured)" - and a Blender Generate shows
  Blender's preview FBX, which for a model with its pictures packed in the GLB has none. Blender's importer caches the baked roughness copy on the image, so
  the first material that bakes one decides it for every later material of that image; the port now does the same
  (`BlenderMaterialExport.RoughnessImage`). The S-100's C# export equals Blender's (the vehicle_rig drill, Blender
  live), five fixture pairs equal Blender's round trip (the deploy drill), and the vehicle_rig parity drill no longer
  fails on that recipe. Unity batch mode confirmed that its generated preview loads all 30 textured materials with
  Checker turned off. See [Testing.md](docs/Testing.md), "One glossiness image, two factors".

- **A banner is the owner's colour and nothing else (2026-12-27, user, on the Motor Torpedo Boat in the Model
  Factory and in the game: "I still see the underlying true flag of the vessel, which is undesirable").** The
  boat's cloth is marked Banner and was tinted as it should be, but the bake made every tinted texel PALE: a grey
  between 65 % and white by the texel's brightness, chosen on 2026-12-13 so a flag keeps "a faint trace of its
  pattern". On a banner whose texture is a whole national ensign that trace is the ensign, in every empire's colour.
  Now the bake paints a banner's texels plain white (`EmpireFlagMask.Plain`, `PlainSet`, `TintBase`), so the game's
  multiply has only the owner's colour to show; the cloth's folds are left to the lighting. A Flag part under **Tint Flag in
  owner's colour** is unchanged (pale, its picture kept as shades), which is now the way to ask for that look. On
  an animated bake the banner's texels are those its faces cover, with the same two-texel gutter; a texel a banner
  and a tinted flag share is white. On a static bake it is the atlas cell of each `HAFBanner_` material
  (`EmpireFlagBake.ApplyCells` takes the banner cells beside the tinted ones). The mask, the extraction and the
  plugin are untouched: **re-bake** a model with a textured banner and rebuild the mod. The extracted albedo keeps
  its picture; only the atlas changes. The bake's log line adds how many texels were a banner's and made white.
  On an animated bake a banner texel the mask cannot reach (a rim beside another part's texture area) is white and
  untinted, where it was pale grey and untinted.
  Checked: 7 new unit tests (the plain set, its gutter, the shared texel, the write itself, the static bake's two rasters); the Unity
  drill (`tools/flag_tint_unity_drill.sh`, 149 checks) on built models and on the boat's own file and extraction,
  where the banner's cell (384,000 texels, 309,554 coloured before) is white throughout at atlas sizes 4096, 2048
  and 1024. Not checked here: the look in the game after a re-bake.

- **Vehicle Lab: a moving tread along Y is refused by name, with the turn one click away (2026-12-26, a half-track
  whose hull imports along Y: "it appears the tracks are moving around along the wrong axis").** The tread rig reads x
  as the way a band travels and y as its side, in `vehicle_rig.py` and in its C# port alike, and nothing checked it.
  The Sd.Kfz. 251/22 (`sd.kfz.25122_war_thunder_split_fused.glb`: each track part 0.28 x 3.65 x 0.89, the gun from
  y 1.81 to y -2.53) was the first tracked model here whose hull runs along Y as imported; all five saved recipes with
  moving tracks run along X. On it the belt's path went round the band's own cross-section - a loop of 2.45 and of 1.70
  on two equal tracks 3.65 long, 5 and 4 links, template slopes up to 3.45 - and the links fanned out under the hull,
  in a rig that was written without a warning. The same job with **Orientation ▸ Yaw Z** at 90 gives loops of 7.78 and
  7.80, 20 links a track (40 link bones) and slopes within 0.05. Now Generate stops on such a track, on both backends
  and with the same sentence: `Track 'Object_3' runs along Y. Moving treads need the hull along X: turn the model a
  quarter turn (Orientation, Yaw Z 90) or enable Static tracks.` The rule (`_tread_runs_along_y` /
  `BlenderVehicleRig.TreadRunsAlongY`): the track part's box is longer along Y than along X and no shorter than it is
  high, unless the tread's own wheels are spread wider along X than along Y and the part is as long along X as they
  are spread (both tracks of a short, wide hull in one part still run along X; the first form of the rule let the
  wheels alone decide, and the review's case - only the two sprockets marked - cleared a band along Y). Static
  tracks, a model with Spin switched off and the source-skeleton fast path move no tread and are not asked. The Lab
  says it before the run: the Spin section's header and a warning under *Static tracks* name it, and a button
  **Turn the model 90° (Yaw Z)** adds the quarter turn to the Orientation dial; a project copy of the Blender script
  from before the check is refused by name when the Lab finds such a track. No saved recipe changes: the five tracked ones and 286 drill fixtures come out byte for byte as
  before (old code against new, 292 jobs). The turn is baked into the generated model like any Orientation, so its
  nose then points along X and the Factory's Rotation sets the facing in game. Details and what was not seen:
  [docs/Testing.md](docs/Testing.md), *A moving tread runs along X*.
- **Vehicle Lab: a banner is always shown; "Hide banners while moving" is a box (2026-12-26, user: "a checkbox (in
  the Vehicle Lab Deploy section) that will explicitly hide the banner while moving, meaning by default it will
  always show at the same location").** Since the Banner role (2026-12-15) the `Banner` bone was a child of the
  `Flag` bone, so a banner was struck below the keel through the whole movement clip like a flag, or folded with it.
  Now that is the Deploy section's box **Hide banners while moving**, off by default (recipe key `bannerHide`,
  tagged argument `bannerhide=on`, sent only beside a marked Banner part and never on the fast path). Off, the
  `Banner` bone is a child of the body bone with its head under the middle of the banners' own box, keyed in no
  clip: the banner stays where the model has it, at idle and while moving. It is no longer in the Flag bone's box,
  hinge or count, so a flag beside it is struck or folded by its own geometry, and a model with banners and no Flag
  part gets no `Flag` bone, no strike and no `Furl` clip of its own. On, the rig is what it was. In `vehicle_rig.py`
  and the C# stages alike: one list of what rides the Flag bone (`flag_riders` / `flagRiders`) decides the bone, the
  Furl keys and the Spin hold. **This changes saved recipes**: the four with a Banner part (cog, hulk, the bomb ketch, the
  Laurore frigate) hid their banners while moving and show them from the next Generate on; none has the key. All
  four are static bakes, which drop the rig and showed the banner all along, so the game shows no difference on
  them; the difference is in the Lab's preview and in an animated bake. The Lab: the box, save / load / New model,
  Verify's wording, the flag block and the Fold-mode gate asked of what rides the Flag bone; on the Blender backend a
  project `vehicle_rig.py` from before the box is refused by name whenever a Banner part is marked, because it would
  strike the banners with the box unticked - so the project's own `Tools/vehicle_rig.py` must be the package's again
  before the next Generate of a banner model on that backend. No log line of a flag changes, so a recipe without a
  Banner part generates the file and the log it did; the Lab goldens of the banner recipes (the frigate, the hulk, the cog,
  the bomb ketch) differ by design and want capturing again. An animated unit whose only flag parts were banners,
  with no sail, loses its `Furl` clip, and with nothing else that moves (no wheel, oar or wave rock either) it has no clip at all, so an animated bake of it stops until the box is ticked (none of the four is one). Beside a shown banner the flag clip's log line reads "flags held ... (the banners stay shown)"; everywhere else it keeps its old word, "banners". The box's tooltip and help line say that it acts on the rig: the Lab's preview and an animated bake, not a static bake. Parity: the five banner fixtures now run the shown branch, two more hold it where the flags' dials have
  nothing to act on (Fold mode with no flag, a curled sail with no flag), four `_hide` twins hold the old rig, and
  the drill fails a run in which every banner took one branch (which closes a Review Backlog item: the banner
  fixtures had no "compared, not left" assertion). First live run: 54 saved recipes and 285 fixture jobs, 277
  exports byte-identical, Blender on the shown branch 10 times and on the hidden one 4. The window in batch Unity:
  `BannerBox` in `UnityVehicleGenerateTests`. Not yet seen in the game.

- **The ninth critical review's second-rank findings (2026-12-26).** The review (five reviewers on `45c80b8d`, each
  headline re-run) found no defect in a bake; what it found was held by nothing, said nowhere, or recorded nowhere.
  One pull request, five parts.
  *Pack mesh for the game.* The row of numbers that says two vertices are the same, and the rebuild of a merged mesh,
  lived in `UniversalBaker.PackForGame` where no test reached them: the review read uv.x for uv.y in the first and
  copied the wrong vertex's UV in the second, and every gate stayed green, because only positions were compared by
  value. A dropped V welds the two sides of an atlas tile edge, which is what the atlas fold writes. Both are
  `editor/PackMeshRules.cs` now, with the function's two guards; 41 cases tell each of a vertex's twenty components
  apart and follow each of the five attributes through the rebuild. The Bake Tests row compares normals, UVs, tangents
  and bone weights corner by corner where it compared array lengths, and a new row keeps two vertices in one place
  apart when only their V differs.
  *Disable in game, and the Lab's tread boxes.* The line that writes the Disable box had to stand after the line that
  restores the registry's entry; moved above it, the suite passed and the box would never have been saved. The restore
  and the write are one function (`SharedSwitchRules.RestoreThenApply`), used by the Model Factory and the Animation
  Lab. The Vehicle Lab window and the argument line each spelled out "static tracks", "rigid links run", "the link
  count is sent", "follow the wheels" and when the Caterpillar dial applies, and only the argument line's copy ran in
  a test: `&&` for `||` or `<` for `>` in the window passed. The conditions are six rules of `VehicleLabRules` now, three
  of them asked by both (41 rows of hand-written truth tables; no behaviour changed).
  *The commit of a bake.* Seven models were baked while the editor's checkout held an unmerged branch, and a bake
  recorded only its date. A bake now writes `bakedRev` beside `bakedUtc`: the forty characters of the commit the
  editor package was compiled from, read from git's own files without starting git (a plain checkout, a worktree,
  packed refs, a detached HEAD), empty when no commit names the code. It is read when Unity loads the code and again
  at the bake, and written only when the two agree: a checkout that moved under the running editor leaves the stamp
  empty, and the Console says so once. Embedded copies without their own checkout also leave it empty. It names committed code only. The plugin does
  not read the key. `tools/bakes-vs-master.sh <pack.json>` ranks every model against the clone's history: never
  landed, unknown, landed but baked before the merged state, no revision, OK. Today all 76 read "no revision"; a model
  gets one at its next bake.
  *The runtime.* A pawn the game makes on the donor's skeleton keeps the donor's bone numbers in its four aim-layer
  slots for life, and the engine turns the bone of our rig that has the number (the half-track's links missing from
  one track). The plugin knew the case and said it in a verbose line only. It says it once per model now, as a
  warning: which slots, which bones by name, and the setting that stops it - *Clear aim layer* (for a vehicle or a gun; a
  character keeps the layer, which carries its facing) or a *Turret bone* for an animated model; for a static model, that neither does anything, because the plugin runs no aim-layer step for a
  static model. That step was NOT added: nothing here could be looked at in the game. Four decisions of PR #406 that
  sat in the pawn hook, where no test runs, are made in functions the suite reaches (whose pawn this is, the unit
  side's turn rate and its plane exclusion, the link in the effective rate); the map view's sessions, capture
  generation and lock are `Patches/CameraSessions.cs`, driven by tests (a view captured before the switch is never
  written after it). The vanilla Resize Lab rule uses the same pawn ownership check as turn easing. The fill warnings
  no longer advise raising the index buffer when it stands at its 16,777,216
  ceiling; they name *Pack mesh for the game* and *Disable in game*. The stray sweep no longer counts the pawn the hook
  is handling as a rescued stray, which is where its twelve log lines went on 12-25.
  *What a green gate claims.* The vehicle_rig drill's default sample was the recipes whose source is under 40 MB: 14
  of the saved recipes (69 today), the Galliot among them, skipped every default parity run while the C# route baked them.
  Every saved recipe is the default; `VEHICLERIG_MAX_MB=<n>` asks for a cap by name. The first run with all 69 (and
  285 fixture jobs) passed: the vehicle_rig step took 1,290 s where the capped sample took about 820 s that day, the
  whole parity mode 24 minutes; the gate's step limit goes from 1,800 to 2,700 s to leave a loaded day room. That is
  the vehicle drill: the rig-animation drill still takes a sample (25 of 31 animated recipes that day, six left for
  their size). The Unity gate mode, run on this branch, found one defect more: a recipe whose name is 70 characters
  long could not be generated under the gate's temp folder - the path of Generate's temporary file was 265
  characters, Windows allows 259. The temporary carries eight characters of its id now, not thirty-two. The parity stamp held the
  Blender's folder and nothing about the population; it carries the version and build hash the run's Blender printed
  and the drill's own count of what it ran. The writer requires consistent counts and checks that the executable's
  size and timestamp match the start of the run. The push notes missing metadata, a capped run or a different
  executable without launching Blender. Three rules of Links per track that a defect planted
  identically in the script and its port passed (the dial's speed, the fallback for a ground run the band does not
  cover, the refusal of a template with a missing cell) are held on the port by tests with hand-derived values. And
  the review's one-line defects at call sites in files only Unity compiles were run against the Unity drills for the
  first time: of twelve, eight were held already and four were not - the padding texel beside a tinted flag cell, cell
  sharing by tile repeats, one normal across a fold seam, the hidden-twin rule - each has a check now that fails under
  its plant by name (the flag drill 119 checks to 122, the Tech Tree drill 402 to 403).
  **Not done, said plainly:** nothing here was seen in the game. The editor part has run in Unity, once, in a
  throw-away project with the real SDK, by the second review of this change - with a one-off harness that is not in
  the repository, so no gate repeats it: the Bake Tests' Feature rows 37 of 37 where master has 35, both of the first
  review's planted defects failing those rows, a Factory bake writing its commit, the empty stamp and its one Console
  line after the checkout moved, and *Disable in game* through both windows' Save and through a Bake (the click on
  the box itself was set by reflection). The Unity gate mode on the final code: 20 of 21 drills passed in 35 minutes; the Vehicle Generate drill failed on a Lab golden stale by input and on the temporary file's path, which is fixed and was run again for that recipe under a temp folder of the gate's length. Nothing of it has
  run in the author's own editor yet; the hook and window lines that CALL the newly tested functions
  are still verified by reading (the hooks cannot run outside the engine); the fallback and the refusal of Links per track are held
  on the port only, no drill fixture taking those branches in the script; the review's process findings (merge pace,
  no required checks, 206 merged branches) are settings and habits, not code. `docs/Review-Backlog.md` has the list.
- **A corner lit from behind after the fuse (2026-12-25, a xebec: "after fusion some of the vertices seem to get
  reverse lighting on the sail").** Three pictures: the sail smooth before the fuse, and after it a bright triangle at
  each end of the foot. Measured on the files: each sail is one 428-face island, two skins a hair apart that close on
  each other at tack and clew, authored facing each other under a double-sided material; the fuse turns them outward,
  and the two tip triangles of each corner, which lie in one place wound both ways, keep their winding as every
  doubled pair does. No face ends up facing the wrong way. What was wrong was one number: a vertex keeps its authored
  normal with ONE sign, by the sum of its faces, each tip shares two vertices with the next face of its skin, and the
  larger of the two outvoted the other. 12 faces over the three sails were written with the far side's normal at two
  corners of three; drawn culled, 1,293 of a sail's 179,634 pixels were lit from behind. The first fix turned the
  doubled pair with its skins. It cleared the sail and was withdrawn the same evening, before any push: fused over the
  56 fused models on the same disk it turned doubled faces on 25, changed what the hidden-twin pass leaves out on 9,
  and a reviewer's fixture showed the price - a house with a deck of another material on its top came out showing the
  house's top, the face count unchanged. The fix that went in leaves every winding alone: a corner whose vertex
  normal points more than 120 degrees away from its own face carries the normal turned over, on a vertex of its own
  or one already written there with that normal. Over the 56 models every face is where it was, wound as it was; 48
  change, by 45,456 corners (29,585 at a vertex the fuse had turned part of, 15,871 that stood so in the download),
  and the corners of real faces beyond 120 degrees go from 30,997 to 2. Short of 120 degrees a corner is left alone,
  a smooth normal on a sharp crease being the same picture. A second review, before the push, found that the rule
  gave a side to faces that have none - three vertices in a line come through a scaling node a rounding apart - and
  left 17 vertices on one model that no face named; the guard it proposed (the face's height against the fuse's
  rounding) was then refused by the same 56 models, where it left 2,470 corners of small, well-shaped faces lit from
  behind on one finely modelled ship. A needle is now told by its shape. `Tests/GlbFuseTests.CornerNormals.cs`, 34
  cases, 32 plants caught. The lesson is in the order of the work, twice: the first rule was written from one ship
  and tested on fixtures made for it, and it took the run over every other ship to show what else it reached; and the
  reviewer's guard was right on the two ships it was tried on. It is a box of the Fuser, *Fix corners lit from
  behind*, off by default: always on, it moved the fused vertex count that 52 of the 61 Workshop goldens record, each
  to be captured again by hand in Unity, and the user asked for a checkbox instead. Unticked, all 56 models are the
  files the fuse wrote before, and each group's report says when the box would act. The user fused the xebec with the
  box ticked the same night: "the corners look good now with the box ticked". Not seen in the game. Details: [Testing](docs/Testing.md), *A corner's normal follows its own
  face*.
- **A turret on a pawn the game made on the donor's skeleton (2026-12-25, the half-track: "let now make the turret
  function").** Its right track was missing links in game and whole in the preview. The `[PawnLive]` line named the
  cause: `BR1 bone=36 axis=0 ang=6882 | BR2 bone=40 | BR3 bone=35`, the donor's wheel angles on bone numbers that are
  links L34, L38 and L33 of that track on this rig's baked skeleton. *Clear aim layer* stopped it (seen in game), at
  the price of a turret that can never track. Naming a Turret bone instead would not have helped: the game
  (`PresentationSubPawn.InitAmpliAnimation`, decompiled) asks the pawn's skeleton for each slot's bone by the DONOR's
  bone name, once; on our skeleton that finds nothing (`4294967295`, the shape the turret retarget was written for,
  and what InfantryTanks shows), but this pawn was made on the donor's skeleton and carries donor indices, heading
  included (`BR0 bone=1 axis=1`, our Root bone), and the retarget zeroed every slot with a real index. The rule is now
  read off the axis alone, which is what the game's own code makes of a slot (1 = a rotation transform's heading, 0 =
  a wheel): `TurretSlotRule`, one function. The first axis-1 slot goes to the turret bone however its index arrived;
  every other slot is zeroed, a second heading and a donor wheel whose number equals the turret's included (the old
  rule left that wheel alone, and moved every no-bone heading onto the one bone). The gun elevation's slot 3 is no
  longer recognised by its contents. The aim layer preserves it after a successful elevation write for that pawn
  on that frame. *Clear aim layer* used to keep slot 3 untouched on any model with an elevation, on every
  frame, so a donor wheel in slot 3 (the half-track has one, on link L33) would have survived the clear the day the
  model got an elevation. A Turret bone name that matches nothing now warns in the log and zeroes the slots; it fell
  back to the path that leaves real indices alone, with one verbose-only line. The `[Turret] ... heading angle` line
  was once per process, so only the first turreted unit on the map ever reported. With verbose logging enabled,
  it runs once per model and reports the source bone index or the game's no-bone sentinel. An independent review
  changed the first version: it kept the elevation by bone
  number (two howitzers have 9-bone rigs with the gun on bone 2, where a donor index can collide), stacked two
  headings, had the fallback above, and named the bones in its notes off the GLB's joint order, which is not the
  baked skeleton's. `TurretAimLayerTests` covers the logged slots, and an elevation write the entry refuses (a fake
  whose bone index is read-only: the game's struct has fields and the game runs the compiled fast path, where the
  write cannot fail, so that test guards a future change of the game's type, not today's).
  A model with neither a Turret bone nor a clear still receives the donor's angles on whatever
  bones those numbers name.
  **Seen in game the same day, with the Turret bone named: the tracks whole, the heading line in the log
  (`slot 0 heading angle 0° (donor bone 1) -> bone 98`), and something new: "after turning to head in the driving
  direction, it is first stuck for 1 second".** The log had it: `[TurnEase] easing vanilla desc 25 at 180 deg/s`
  beside `[Pivot] holding army move 2,10 s: turn 180 deg to the next tile at 90 deg/s`. The pawn hook asked "is this
  pawn one of ours?" by skeleton before easing vanilla units and by skeleton or descriptor after, so a pawn of ours
  on the donor's skeleton was eased twice a frame into one turn state: at the vanilla category's rate (land, 180),
  then by its entry (turret category once a Turret bone is named, 90), whose step is zero because the first has just
  stamped the clock and whose rate is what stays in the state for the move-start hold. A 180 degree turn took 1.0 s
  and the move was held 2.1. Equal rates had hidden it; a per-model turn rate on such a pawn was masked the same way
  whenever its descriptor's vanilla rate was above 0. The vanilla ease now asks by descriptor too (`EasesAsVanilla`,
  `EntryForDescriptor`; 7 tests, 6 plants). The hook's use of them is verified by reading, not by a test: the ease
  needs the engine. Seen in game: the pause gone, no `easing vanilla desc 25` line in that session's log. The fix
  does not shorten the wait: the hold was already computed at 90 deg/s, the hull now takes as long as the hold.
  **A second review (two readers, one per later commit) found no fault in the fixes and four loose ends, closed
  here.** (1) A Formation Lab turn-rate link had only ever reached a model's pawn through that same double ease, so
  removing it took the link from such pawns, against the documented "per-model > link > category": the link is in
  the entry's formula now (`EntryTurnRate`, one function for the pawn side and for `TurnRateForUnitDef`, which
  times the strike and already fell through to the link); no deployed link has a rate today. (2) The turret
  retarget did not check its own write of the bone: refused (a game update changing the field), the heading stayed
  live on the donor's bone number and took the axis dial there; it is zeroed with a warning. (3) The dispatch
  between clear, turret and sanitize, and the `[Turret]` line's word for how a heading arrived, had no test; both
  have one (`ApplyAimLayer`'s ten-row table, `AimSlotSource`). (4) The hand-off of the elevation's write to the aim
  layer runs through two lines of the per-pawn hook that no unit test reaches, and no session had a bombard:
  `[Elev] ... slot 3 kept through the aim layer` now follows `[Elev] ... APPLYING` in the verbose log, so one
  bombard with a howitzer proves it, and an entry's ease rate is logged once per model
  (`[TurnEase] easing '<model>' ... at R deg/s (per-model, link, category, global)`), the line whose absence cost an
  hour here. Not changed, and not seen in game: with the vanilla step gone, `TurnMisalignAt` reports a real
  misalignment for such a pawn while its hull eases (it read about 0 before), so a battle with `hold=1` can now hold
  the half-track's shot until the hull is laid, as it already does for a model on its own skeleton. The Resize
  Lab's vanilla scale a few lines above keeps its by-skeleton test; see the backlog.

- **Vehicle Lab: Links per track (2026-12-25, a half-track with painted links: "I want them to move correctly ... like
  the other tracked units").** Rigid links cut the loop by the link they measure on the ground run, and a smooth band
  has none: `link pitch: 0.000`, the carrier fallback, a band that sags under the road wheels mid-loop. Three things
  stood in the way, found by preparing a copy of the model by hand first (cuts across the flat run, a twenty-run search
  over their spacing and position). The pitch search reads 0.04 to 0.5 units, so it assumes metres, and the model was
  138 units long. The template link is the cell with the most faces, which on a smooth band is where a ramp meets a
  wheel. And the template's slope is fitted over the subdivided band's vertices, each placed by the path's direction
  between two neighbouring samples, while the path itself is pulled onto the vertices' mean per sample: on two smooth
  layers with few vertices both are noise (slopes from -0.57 to +0.49 on a flat ground run). `treadlinks=<n>` (recipe
  `treadLinkCount`, the Lab's *Links per track*) cuts each track into n links whatever it measures, and for such a
  tread only: the centre line is the middle of the band's thickness instead of the vertices' mean (heights clipped to
  their 5th and 95th percentile first), the template is the link nearest the middle of the ground run that the band
  covers whole (the run read off the path, coverage read at the path's samples), and its slope is fitted on its own
  vertices. Without the argument every rule is the one it was. Script and C# port together (`vehicle_rig.py`,
  `BlenderVehicleRig.Tread.cs`). Two independent reviews changed the design twice: the first found that a ground run
  read off face centres broke on links shorter than a face (from 32 links up on a sparse band), the second that the
  lowest and highest vertex had no tolerance for a stray one and that a gap in the band gave a partial template.
  Details and what was not seen: [docs/Testing.md](docs/Testing.md), *Links per track*.
- **Vehicle Lab: a Caterpillar reduce dial (2026-12-24, user: "could you make the catapilar a reducable group").** The
  tread parts had no reduce dial, and on a tank they can be most of the model (a Mark I: 6,048 of 9,668 triangles).
  They could not simply join the reduce tiers: the tread rig measures the link pitch and the belt's path from the
  band's vertex pattern, and a weld of the finished track would join neighbouring links, each of which rides its own
  bone. So `caterpillarreduce=<percent>` (recipe `caterpillarReducePct`, 0 to 95) does three things. **Static tracks**
  are a weld tier (`CATERPILLAR`, after `WHEEL`). **Rigid links** cut the one template link every link is a copy of -
  laid flat, triangulated, welded within each material, collapsed - before it is copied, so the link count, the path
  and the speed are untouched. **The conveyor**, and a track without a measurable link pitch, are left alone and the
  log says so. Script and C# port together (`vehicle_rig.py` `_reduce_link`, `BlenderVehicleRig.ReduceLink`),
  byte-identical on nine fixtures and on the Mark I at 0 and 50. Two findings: the link's DECIMATE modifier is
  evaluated in a scene of its own, because the working scene's depsgraph would evaluate every object mid-skinning; and
  the collapse can put a vertex up to a thousandth of a cell past the cell's end, so every copy is clamped to its two
  ends - found by a planted defect that no test caught. Details: [docs/Testing.md](docs/Testing.md), *The Caterpillar
  reduce dial*. Not seen: the row in the Lab's window, the game.
- **Model Factory: "Pack mesh for the game" and "Disable in game" (2026-12-24, user, at an F8 smoke test that read
  FAIL: "L2 'MeshWithSkeletonParticleIndexBuffer' verts 95% / idx 96%", with 75 models: "I thought we could increase
  the maximum some more").** The index half of the pawn buffer was already at its ceiling of 16,777,216 (the mesh
  handle is `StartIndex | count << 24`, `GetEncodedMeshAndVisualParticleCount`), so no setting is left. What the bake
  can still decide is how many QUADS a mesh costs: the SDK pairs triangles into quads in their stored order
  (`BuildStripificationQuad`: each triangle takes the lowest later one that shares two vertex indices) and a triangle
  left alone costs a whole quad. `editor/QuadPairing.cs` (no Unity) holds a line-by-line port of that pass, the order
  that makes it pair the largest possible set (a maximum matching on "share an edge and face the same way", each pair
  stored as two consecutive triangles), and a merge of vertices that are bit-for-bit copies of an earlier one.
  **Measured** with a one-off harness outside the repository, on the project's baked mesh assets: the port gives the
  `quadCount` the SDK stored for 267 of 267 (every mesh asset of 60 models, props and flag pieces included). On what
  the box packs - the 259 body pieces of 54 of the registry's 75 models; the other 21 are animated models of one
  mesh, which is the importer's - `QuadPairing.Pack` itself gives quads 3,564,895 -> 3,477,484 (2.45 % fewer; 348,672
  indices with the game's padding of every mesh to 64 quads, 2.08 % of the ceiling) and vertices 7,197,740 ->
  7,059,215, in 3.9 s (82 ms for the slowest piece). The figures move a little as models are re-baked: one was,
  between two runs. The first estimate, "3 to 13 %", was wrong: it compared a logged
  quad count with the wrong mesh piece. Most of what lies over the half is triangles whose shared corners differ in
  their NORMAL (43,228 vertices for 27,457 triangles on one SailFrigate piece, 19,493 distinct positions); sharing
  vertices by position and UV alone would give 8.4 % fewer quads, and would change the shading, so it is not done.
  **The guard**: a piece is kept as it was unless the port counts no more quads for the result and the result draws
  the mesh's triangles at least as faithfully (the SDK flips a partner that faces the other way, and loses a real
  triangle to a degenerate neighbour whichever comes first). A merge never makes a degenerate triangle of a sliver
  whose corners are copies. Two things went wrong on the way and are tests now: a compact form of the blossom search
  crashed or hung on the denser graphs of merged meshes (found by the roster run, not by the ten-vertex tests; the
  classic form replaced it, checked against a plain reference on 300 graphs), and "degenerate triangles last" does
  not protect a real one. `Tests/sdk_quad_counts.txt` keeps three real index lists beside the SDK's counts. The bake
  reports each piece's gain, and after the skeleton bake `CheckPackedQuads` holds every examined piece to the
  predicted count. **Not done yet: a bake in Unity and a look in the game** - the editor assembly compiles and the
  kernel is tested, the Unity half has not run. *(Since then: the Bake Tests ran the pack rows on 2026-12-26, all
  passing, and seven models in the registry are baked with the box - 0.5 to 1.0 s over MotorTorpedoBoats' eight
  bakes of that day (80,220 to 123,602 quads) on Unity's Mono. Those runs were the code as it stood before the
  review-9 change above. A look in the game is still not recorded.)* The second box, **Disable in game**, shows the registry's `disabled`
  switch in the Factory (it was in the Animation Lab only): the plugin drops a disabled entry before it loads
  anything of it (`MergeModels`; the skeleton, atlas and clips are loaded for the merged list only), so the model
  costs no buffer room - read from the plugin's code, not yet seen as a drop of the F8 fill.
  **The review of PR #403** (two reviewers, the day it was opened) changed this: (1) the Bake Tests row passed with
  the pack step removed, and its grid gains only if Unity's recalculated normals happen to be bit-equal - there are
  now three meshes built by hand whose gain is certain (24 vertices -> 10 and 8 quads -> 4 through the rebuild, 3
  quads -> 2 through the order alone, nothing merged beside vertex colours), and the bake row requires
  `BakeResult.packedPieces`; (2) a count that differed from the prediction was a Console warning, for changed pieces
  only - now every examined piece is checked and a difference or a piece that cannot be read REFUSES the bake,
  because the prediction is all that says the triangles are drawn as modelled; (3) `disabled` had become a field two
  windows write, so a stale Animation Lab could re-enable what the Factory disabled and the reverse: each window now
  writes it only when its own box was toggled (`disabledEdited`); (4) a piece that would still be over the draw
  ceiling is left alone - a new order would clip scattered unpaired triangles instead of the parts baked last, which
  is what the warning names; (5) the pack skips a mesh that is an asset, and does not merge beside a UV of more than
  two components or more than four bone influences; (6) the plugin names the disabled models in its log and in
  `haf_load_report.txt`, since they never reach the F8 Units table; (7) the measured figures were taken over every
  mesh asset, flag pieces and props included - re-measured on what the box packs (above).
  The second reviewer ran the kernel against a transliteration of the SDK's pass (no difference on 400,303 inputs)
  and fuzzed it, and found: (8) THE GUARD COMPARED COUNTS - an order that mended one triangle and broke another
  passed (5,420 of 39,341 accepted results in the fuzz); it is now the set of wrongly drawn triangles, and nothing may
  be in it that was not before (`NewlyWrong`); (9) the edge lookup was keyed by two vertex indices packed in a long,
  which .NET and Mono hash as `low ^ high` - the trap `QuadEstimate.cs` has documented since 2026-09-13 and I walked
  into again: 2.4 s against 34 ms on 28,800 triangles, and the project's 259 pieces went from 270 s to 3.9 s; (10)
  one face stored twice, or one pair facing apart, made a whole piece refuse its merge (14 of 260 pieces) - the
  vertices at such a spot now keep a place of their own (`WeldRecords`) and the rest merges, 0 of 259 refuse; (11) as
  many quads with a triangle mended is now a gain; (12) a pair is stored the way round that keeps vertex 65,535 out
  of the quad's fourth slot; (13) with degenerate triangles two orders are tried, since which one survives depends on
  the degenerate one's shape; (14) a triangle and its own back are a pair (the SDK's quad draws both). Fifteen
  defects planted in the final kernel: 14 fail a named test, 1 is equivalent (the fallback of the step limit, which
  nothing reaches without a defect). The matching's walks are counted and a walk
  longer than the vertex count ends the search with the greedy pairs: a planted "blossoms are not folded" hung the
  test host before, and fails three tests now. (The crash that started the day was not HAF's: Windows had 117 GiB committed of a 128 GiB limit before
  the game started, and a 267 MB allocation failed during the load.)
- **Vehicle Lab: a galley whose file runs along Y rows like the others (2026-12-23, user, with two screenshots of the
  Galliot: "after generating the oars for the Galliot, they start to fly in the air").** The oar recovery read Y as
  the beam, which is true only for a hull along X. The Galliot (`cgtrader_optimized_galliot`, 24 long in Y, 4.7 wide in
  X) got its "banks" cut as bow half and stern half, a `modelled oar rake` of 90 on both, 44 bones each holding pieces
  of several oars from both sides (44 to 3,765 vertices a bone) and oarlocks up to 389 units from the ship.
  - **Now:** the beam is the horizontal axis across the hull's length axis, and the length axis is the wave rock's rule
    (`_hull_length_axis` in `vehicle_rig.py`, `HullLengthAxis` in C#): the **Hull length axis** dial when it names X or
    Y, else the longer horizontal extent - for the oars measured on the parts that are NOT oars, because run-out oars
    make a short boat wider than it is long (the drill's own `fx_r_oars_roll`: a hull 4.00 long, 6.51 across with its oars). A hull along
    Y is the hull along X turned a quarter turn, its +1 bank on the -X side, so the same dials give the same stroke -
    down to the two fallbacks (a vertical oar's dip axis, a lone oarlock ring's axis), which turn with the hull too.
    The dial is in the **Oars** section too (Wave rock's copy is greyed while the wave is off).
  - **Measured on the Galliot's own file** (a copy; the Lab's recipe with group O marked Oar): 22 oars, one per bone
    (1,986 to 2,024 vertices, 4.14 long, 0.08 thick), rake 0, oarlocks 2.09 to 2.31 from the centre line. The rig is
    the old code's rig of the same model turned to X first (Orientation, Yaw -90), turned back: every oarlock within
    0.000002, every oar's axis at each of the 25 keys within 0.000001. Rendered in Blender at four frames: 11 oars a
    side on the hull, both banks swinging together.
  - **Unchanged:** a hull along X (the Khelandion, the Triconter, every earlier oar fixture) takes the same lines as
    before, bit for bit; a model that is nothing but oars has no hull to measure and is read along X as before. The
    wave rock's own Auto still measures every part, oars included.
  - **One condition on "unchanged": the dial is ONE field.** X or Y chosen for the wave rock is kept while the wave is
    off, and it now decides the oars' banks as well - a forced value that is not the hull's real axis cuts the banks
    bow from stern (the Galliot's defect, the other way round). None of the 69 saved recipes forces it (measured
    2026-12-23), and the dial now shows in the Oars section. On Auto the two readers differ, and the texts say so: the
    oars measure the hull without its oars, the rock every part (`fx_r_oars_roll_wave` holds both lines of one job).
  - **The rule is in the gate, not only the port's agreement with the script.** Equal rows cannot see a defect both
    sides share - that is how this one lived. `tools/vehiclerig-drill/oar_twins.py` reads the exported files: each
    Oar_ joint of a hull along Y must be its twin's along X turned a quarter turn - six pairs, 56 joints, 1,400 keyed
    axes, worst distance 0.00000086 - and the same pair unturned must be far off. Three defects planted in the port
    (the start vector not turned, the bank sign, the vertical oar's fallback) each fail it.
  - **Not covered - still read the hull along X:** the sail strike's flip axis (Furl), the flag held below the keel
    and Fix inside-out faces (`vehicle_rig.py`: `_flipax`, `_gflip`, the inside-out radial). A ship along Y that uses
    those is still better turned with Orientation first.
  - **In the Lab (user, 2026-12-23):** "it works"; with Sweep +24 and Dip +18 the Galliot rows stern first (its
    blades are in the water while they travel toward the bowsprit, at +Y) - make Sweep negative. Not seen in the game.
  - **Two parity drills repaired on the way, both red on master with no code change** (new files of 12-20 to 12-22):
    the GLB writer drill named the largest registry file to Blender although a file over 200 MB is never written there
    (the Cog's 268 MB `_Spin.glb`: "Please select a file") - the sample is now taken from the written ones, and says how
    many fell out; the FBX model drill counted a text-form FBX on the model drive (`Nina_mesh.fbx`) as a failed
    comparison - the reader refuses it by name and so does Blender's importer ("ASCII FBX files are not supported"),
    which is now a named SKIP, with a fixture (`text_form_fallback.fbx`); a text-form file Blender DID import is a DIFF.
    After the review of the PR: the reader tells the text form as Blender's importer does (the file's start reads as
    UTF-8 text - `FbxDocument.IsTextForm`), where a leading `;` was the whole test, so a byte order mark, a blank first
    line or a missing comment header is the same named refusal (`text_form_bom_fallback.fbx`); the drill's verdict
    counts these apart ("read by NEITHER side") instead of under "left to Blender"; and the GLB writer drill carries
    the number of files over 200 MB in its verdict line and FAILS when no registry file at all was written.

- **Vehicle Lab: a single-mesh source gives the same file on every Generate (2026-12-21, review 8).** Blender's
  Separate by loose parts re-encoded the custom normals and read memory it never set where a corner fan's normals sum to
  zero (zero-area faces): HMS_Bellona.fbx gave 5 different GLBs in 5 runs, and the C# could not match any. The split
  now keeps every corner's imported normal (`separate_loose` in `vehicle_rig.py`; `SplitLoose` in C#): 3 of 3 runs
  byte-equal and equal to the C#. Recipes whose source (or second model) is one mesh object change slightly: the organ
  gun exports 4 vertices fewer, and Laurore's second model and the direct `.fbx` imports (BARBAROS, Bredley_Low,
  Ehrhardt) may move; re-bless their Lab goldens in the Bake Tests. Not seen in the game.

- **Tech screen: a card's image can be mirrored, per technology (2026-12-21, user, with a screenshot of the Tech Tree
  window: "add the checkbox that will mirror reverse an image"; drilled, NOT yet seen in the game).** A **Mirror**
  box under the Offset row shows the picture left for right, here and in the game.
  - **How the game flips a picture** (decompiled `Amplitude.UI`, and a UnityPy census of the 6,642 images in
    `AssetBundles/UI_Textures`): an image has its own texture scale (`UIAbstractImage.TextureScale`). The game's
    prefabs mirror 9 images with (-1, 1), turn 4 by pi and zoom 8 with no translation at all, which only stands in
    place if the scale is applied about the image's centre. So only the picture turns over: the box, its anchors,
    its layout and the tooltips opened at it stay. The other way the game mirrors (a transform's `Scale` of -1, used
    on its ornaments) was set aside: it flips the whole box about its pivot, which on the card's box is its top left
    corner (UnityPy), and the box's `GlobalRect`, where the card's tooltips open, would then lie 200 to the right
    of the picture.
  - **One list entry:** the mirror is part of the technology's entry in `haf_tech_card_art.json`, beside x and y
    (`"mirror": true`); a list written before has none and reads as not mirrored. An entry that only mirrors (0, 0)
    is kept. Staged and saved with the offset as one value; the Offset row's 0 button leaves the mirror.
  - **In the game:** `Hk_TechCardArt` turns the X of both of the card's images' texture scale over through the
    game's own setter, the box and the faint backdrop (they show the same picture), after the anchors: a card the
    hook leaves alone is left alone whole. The scale each image had is remembered and given back when a pooled card
    gets a technology that is not mirrored, or with the switch off. A failure while mirroring gives back what it had
    written. Without a `TextureScale` (another game version) the image is still moved and not mirrored, said once.
  - **Measured:** the game drill (`tools/tech_card_art_game_drill.sh`) runs the mirror through the game's own
    `UIImage` setter: 16 more checks (68 in the main run, 138 in all), among them a scale of 1.15 / 0.9 given back to
    the bit, 201 pooled binds that end mirrored once, and a failure planted on the second image that leaves both
    as they were. Two defects planted in the hook (no give-back, no roll-back) each failed a named check. The Tech
    Tree window drill clicks the box as a person does and reads the drawn pixels of a two-colour picture (17 more
    checks, 402).
  - **Its review** (an agent given the code) found one bug: un-mirroring, an image was forgotten as soon as it was
    written, so when a LATER image's setter failed the roll-back put the first one back mirrored while the hook no
    longer knew it, and that pooled card showed it the wrong way round from then on. Now nothing is forgotten until
    every image is written; a failure planted after the write on that path holds it (with the fix taken out, and
    with the roll-back cut one image short, a named check fails). Also from it: a mirrored technology on a card the
    hook leaves alone, and the mirror alone changed outside the window, are now drilled; the log lines name the
    mirror. Not drilled: a game version without `TextureScale` (no such card class to build).

- **Review 8's P2s (2026-12-21).** Every drill is named by a gate mode now: `tools/check.sh` has a Unity mode
  (`HAF_GATE=unity`, and the Bake Tests row "Do the Unity drills still pass?") that runs the 21 drills no gate ran,
  one after another; the push's `drill wiring` step and CI fail a `tools/*drill*.sh` that no mode names. Named is not
  run: the Unity mode runs when someone starts it (the row is in the Everything preset), and it has no stamp. Its first
  run failed 5 of them, all unseen rot: two reflection calls one argument short since 12-18, a 261-character path under
  the gate's temp folder, and the `.max` drills stopped by model files that hold no readable mesh. The parity
  stamp is written only by the parity run that passed (`--write` needs its pass record; four shortcuts are refused
  in the stamp's self-test) and records the Blender and the oracle it ran with. Two tests that failed under the gate's
  load hold their claim without a race (`CheckedReplaceTests`' settle, `BindStallTests`' capture). The docs' stale
  numbers and paths (Capabilities' game version and binding counts, Headless-CLI's paths, the acceptance page's
  Bradley) are corrected, and `docs/Review-Backlog.md` carries reviews 7 and 8.

- **Six seams of the newest features run in the unit suite (2026-12-20, review 8).** The review planted one-line
  defects at the call sites of the features merged since 12-10: six of thirteen passed every automated gate, three of
  them on the static bake the sailing ships take. They sat in Unity-only files, held by tests that searched the source
  text for one line, so the line beside it could break: the flag tint written over the wrong atlas rows, the atlas
  fold's seams left unjoined (a crease along every tile edge of a picture), a tinted flag sharing its cell, the map view
  of another save under the same name, a single-sided Sail not refused by an older Blender script, and a spec-gloss
  model silently handed back to Blender.
  - **What moved:** the steps themselves, out of the files the suite cannot compile, so a test runs them as the bake,
    the Lab and the plugin do. `editor/StaticBakeSteps.cs` (new; Unity's `Rect` and `Vector3`, no `Mesh`): the flag
    cell raster and the join of the fold's seam normals, with the engine's normal calculation passed in.
    `AtlasCellRules.OwnCells` / `CellOwners`: which material needs a cell of its own and which cell each uses.
    `CameraPersist.ViewForLoad`: which save a map view side-file opens. `VehicleRigArgs.RoleSingleSidedAsked`: read
    from the same arguments the run is sent. Behaviour unchanged; the editor compiles headlessly.
  - **Proof:** 12 new tests (4,709 -> 4,721). Each of the six review plants, re-planted where its line now lives,
    fails its test, and so does a seventh (a tint list dropped from the own-cell reasons). The PR's own review planted
    12 more of its own (a cell read on its side, a seam joined across a z offset, the U repeats or the last material
    left out, the save slot compared by reference - the game's is a struct, a fresh box each read - an empty campaign,
    a negative Sail dial, the Rudder on the fast path): 9 passed the first version of the tests and now fail them.
  - **Unity checks:** the flag tint drill bakes a hull and flag using the same image, checks that their UVs sample
    one cell with tint off, and samples the mask on both parts with tint on. The Vehicle Generate drill runs the
    Blender route with an older script and each single-sided role separately. The refusal checks the arguments
    that Generate built for Blender. The spec-gloss unit test also checks the exported roughness pixels.

- **Tech screen: what a technology unlocks can be dragged to another technology (2026-12-20, user, with screenshots
  of the game's tech screen and the Tech Tree window: "drag and drop any visible item inside a tech from one tech to
  another tech, so I don't have to do this manually in the techs").** Not seen in the game yet.
  - **The unit** is one effect of `TechnologyDefinition.SimulationEventEffects`; the card's icons are made from
    those effects (`TechTreeUnlocks.Read`), and every entry now knows its effect. A move is staged as "effect i of A
    goes to B" with the effect's full text (`TechTreeUnlocks.EffectKey`), which every reload and Save compare
    again: an effect that is no longer at its place is not moved.
  - **Hidden effects are applied by the game** (`DepartmentOfScience.ApplyTechnologyEffects` runs every one; only
    the card and tooltip skip them). Chartered Companies holds Bank twice in ENC, once shown and once hidden:
    moving the icon alone would have left Bank unlocked there. A hidden twin saved with the dragged effect moves
    along; a hidden copy the target card already had stays put, so dragging back restores the tree.
  - **The game keeps the list through Odin**, not Unity's serializer: `TechTreeData.SaveEffects` sets the
    object's array (of the field's own element type) and Odin writes it when the asset is saved. Checked on a copy
    of the ENC data by a scratch harness that drags with mouse events: Bank and its twin moved from Chartered
    Companies to Supply Lines, read back from the file after a forced re-import, every effect the same to the last
    field, no other technology's block changed.
  - The window drill drives it with mouse events (`tools/tech_requires_all_unity_drill.sh`, 385 checks),
    on stand-in definitions that keep their effects by `[SerializeReference]`; nine planted defects were each
    caught by the check written for them. A review found two bugs, fixed before the PR: a Save that wrote one move
    out of a technology and kept another shifted the kept one's place, so the reload dropped it (now the moves out
    of one technology are saved all or none); and a definition changed in memory since the last reload could make
    a drag move another effect than the one shown (now refused). The PR review extended the check to changes
    that leave the icon looking the same, kept hidden copies grouped through validation and Save, and verified
    that the move remains staged when its destination cannot be saved.

- **Tech screen: a card's image can be moved, per technology (2026-12-20, user, with a screenshot of the Tech Tree
  window: the boat of Clinker Boat Building lay over the Theology card beside it; "add an offset to the displayed
  image in both the viewer and the game tech tree, it should work consistently regardless of displayed
  resolution").** The game puts the image at the same place on every card and a `TechnologyUIMapper` has no field to
  say otherwise.
  - **What the game has** (the card's prefab in `AssetBundles/UI_Textures`, read with UnityPy): a card is 310 x 116
    in the units the game's UI is laid out in. It holds its image TWICE (`TechnologyItem.artworkImages`): the one
    that stands out of the card, a box of 200 x 200 placed 200 right of the card's left edge and 60 above its top,
    and a faint backdrop (450 x 450, alpha 0.2) centred inside the card. The box is not placed by a position: it
    hangs on the card's right and bottom edges by two anchors (Offset -90 and -24), and the game computes the
    position from them whenever it lays the card out, so a position written directly would be lost again.
  - **The rule** (`editor/TechCardArtRules.cs`, one source for the plugin and the Tech Tree window): an offset is
    two whole numbers in those units, X to the right and Y down, at most 400 either way. The game scales its whole
    UI to the screen, so the same numbers are the same part of a card at every resolution; the window scales them
    with its zoom.
  - **In the editor:** the Tech Tree window's side strip has an **Offset** row under the Image row (X, Y and a
    button back to 0, 0), and Shift + drag on the canvas moves a card's image instead of the card. Staged as one
    pair; Save writes it to a list of its own, `Assets/Databases/haf_tech_card_art.backup.json`, and deploys
    `haf_tech_card_art.json` (the single-source registry engine, like the Tech Requires All list). A list that
    cannot be read is said at the top of the side strip, whatever is selected, with the engine's ways out;
    `RegistryBanner` got a narrow form for that (its three buttons side by side need 400 px, the strip has 272).
  - **In the game:** `Hk_TechCardArt`, a postfix on `TechnologyItem.Bind`, finds the one image that hangs on the
    card's right and bottom edges (by that shape, not by its index), and writes the offset into the two anchors
    through the game's own setters. The backdrop stays. The cards come out of a pool and are bound once per loaded
    game: the anchors of a moved image are remembered as the game had them and put back when the card is bound to
    a technology without an offset. Display only, nothing saved. `[Technologies] TechCardImageOffsets = false`:
    the file is not read and every image is where the game has it.
  - **The card's tooltips** (found by the review, in the prefab): the box is also the transform the game opens
    the card's tooltip, and the tooltip of each icon in its unlock row, at when the card is in the left half of the
    screen (`TechnologyItem.rightTooltipAnchor`, mode Right_Center). So the tooltips follow the image, as the game
    means it: beside the image. From X = -91 to the left the box no longer reaches past the card and the tooltip
    would open on the card itself; there the hook writes the card's own transform into that field (and the box back
    when the image goes back), so the tooltip opens at the card's right edge.
  - **Measured** (`tools/tech_card_art_game_drill.sh`, the hook on the installed game's own code on Unity's Mono,
    122 checks in eight runs): the game's own layout step puts the box where the window's rule draws it, to the
    bit, for -40 / 12, 30 / 0 and the limit both ways; a box with a valid sorting range, as a card under the loaded
    tech screen has, is moved by the game's setter alone; 200 binds of one card through four technologies end where
    they began; binding 215 cards, 162 of them listed, took about 2 ms. Its first run found what no unit test
    could: with NO list the hook allocated 22 bytes on every card bind (a lambda's closure, made at the top of the
    method before the early return); 0 now, measured through the game's own `Bind`, and a check holds it there.
  - **Not covered:** the game hides a whole card once it is 100 units outside the screen. An image moved more
    than 10 to the right or 300 to the left still has a strip on screen then and loses it with the card, a moment
    early while scrolling; moved more than 210 to the right the whole image is still on screen then. The window
    says so for such an X; the game's culling is left alone. The image and the tooltip on the game's screen were
    not looked at by this change: the drill runs the game's layout code, not its renderer. (Since: the game's log of
    2026-12-20 says "[TechArt] 28 technologies have the image of their tech screen card moved" - the hook ran; how the
    images looked is not recorded.) What else is open
    (which of two cards is drawn on top, the tech screen's header over an image moved up, a picture that is not
    square) is in `docs/Review-Backlog.md`.
  - **The review on the real data** (a scratch project with copies of ENC's databases): an offset alone touches
    no technology asset, and one Save with a position, an image, a rule switch and two offsets writes each part
    once. What it found, fixed here: with a list that cannot be read and nothing selected the window said nothing
    (every saved offset was simply drawn as none); a file another program held for a moment stayed "unreadable"
    until Reload, and Save said "cannot be used" about a list with nothing wrong in it (Save reads the list again
    first now, and the window looks again when it gets the focus); a list file deleted outside was rebuilt from the
    game's copy by a Save, because Save's own asset refresh dropped the `.meta` the engine judges by (the same read
    comes before the refresh now). Save preserves externally changed offsets on the first attempt and shows those
    values in the side strip. A second Save applies the staged offsets if the source is unchanged.
  - **The registry engine no longer waits for a file that never was.** Every load of a registry whose source is
    missing waited a quarter of a second, in case another program was saving it by rename. ENC has no card image
    list until the first offset is saved, so each reload of the Tech Tree window cost 637 ms where it had cost 351
    (measured on the real data). The wait now needs something that says there WAS a file: Unity's `.meta`, or a
    deployed copy. With neither, a reload of the drill's small tree takes 23 ms. For every registry on this engine.
  - **The review's planted defects** (144 wrong versions of the new code; 43 passed every check, 4 of them
    indistinguishable from the right code). The ones that mattered: the hook passed the whole game drill as a
    PREFIX, where it would read the name of the technology the card had before (the drill wrote the name ahead of
    the call; its stand-in for the body of `Bind` writes it inside the call now); the Offset row could be taken
    out, its fields swapped or its button half working (the drill set offsets by a call; it types into the row's
    fields and presses its button now); "which image is the box" was held by no card with an image hung on three
    edges or on one. Not closed: the Tech Tree window's drill needs a Unity editor with graphics and is NOT a step
    of the push gate, so on a push the editor side of this is held by the compile check alone.
  - **A drill that left traces:** `tools/tech_requires_all_unity_drill.sh` shows the two tech windows, and Unity
    keeps a floating window's place in preferences every project on the machine shares. Each run saved its own
    places over the user's Tech Tree window and left a temporary project in Unity Hub's list. It now puts both
    back and takes pictures of the window on request (`--picture <prefix>`). Two things the review found in that:
    the launcher's second copy (for a run that is killed) could not write a place back at all - Unity keeps a float
    preference as 8 bytes of type REG_DWORD, which PowerShell's `New-ItemProperty` refuses - and two such drills
    running at once put each other's drill window back as "the place before" (it happened: the user's place was
    replaced, and restored by hand). The bytes are written back as they were now, in
    `tools/vehiclelab_verify_place_unity_drill.sh` too, and both drills take one lock
    (`tools/unity_window_lock.sh`). It also has an expected count of checks now (351), as the game drills have.
- **Static bake: a picture drawn as stripes, a window drawn as its frame (2026-12-19, user, on a Cog baked from a
  Vehicle Lab file: "something is going wrong in the texture of the motif on the back of the ship", then "the
  texture of the windows is not correct for most windows even with 0 tris reduction").** The atlas was right: the
  carpet picture sat in its cell, once. The mapping was not. The stern panel runs 2.008 to 3.007 along U - a hair
  past a tile edge - and each window is mapped across its whole picture, 0 to 1 exactly. The static combine folded
  every VERTEX into the cell on its own (`u - floor(u)`), so the panel's two ends landed at 0.008 and 0.007 and the
  panel drew one column of the carpet, its cream border, as stripes; a window's four corners all landed on 0 and it
  drew the frame's colour. The bow panel (2.07 to 2.91) lay inside one tile and was fine, which is why only the
  stern showed it. **The rule** (`AtlasFoldRules`, pure, in a file of its own): a face is folded by the whole tiles
  that hold the MIDDLE of its run, the same for its three corners; a vertex where one repeat ends and the next
  begins is written once for each; a face that itself crosses an edge is held at the cell's border. Tiled axes, flat
  swatches, and a nation flag's or a full-size picture's carried mapping are as they were; a bake with height-based
  UVs folds nothing (its mapping is replaced). The two corners of a vertex written twice are one point for normals
  (`RecalculateNormalsAcrossSeams`: found by the review - Unity averages per index, so the Winding fix would have
  creased a smooth hull along every tile edge of its picture and the Double-sided shell opened there; measured on
  the Cog baked with Winding fix: 1,616 faces got another normal than master's without it, none with it, and on a
  small two-material fixture baked Double-sided the shell's 16 seam faces moved without it, none with it). Reversed
  copies that share a smooth edge also offset and shade together across atlas UV seams. **Measured** on a
  snapshot of the user's file, the Factory's own static bake run in a temporary Unity project with master's code and
  with the fix: 17,604 of 226,453 faces changed their coordinates - the very number the extraction predicts (faces
  whose corners fold by different tiles on an untiled axis: 15,554 of the hull planking, 750 + 897 + 125 + 70 + 45 +
  43 and the shields) - and the other 208,849 are equal to the bit; 3,573 faces had no picture area before, 16 after;
  151,668 vertices became 151,784. Drawn, the old bake is the user's screenshot and the new one shows the carpet and
  every window's panes. The same pair of bakes with Full-size pictures ticked changes the same 17,604 faces; on a
  frigate with nation flags 783 of 142,043 faces change (774 with Full-size pictures), every other face is equal to
  the bit, and the faces that changed cover a twelfth of the atlas area they did (they had run backwards across
  their cells). **Not done:** the animated bake folds per vertex as before (its skinned mesh cannot take a
  split vertex without more work: `docs/Review-Backlog.md`). Every model baked statically gets these faces right on
  its next bake; a bake already in the pack is unchanged until then.
- **Model Cutter / Fuser: lines beside triangles no longer cost the part (2026-12-19, user, on a Sketchfab `.glb` of
  the Hulk: "appears to be a conversion that is missing some of its parts", then "the ropes that connect the stairs
  to the mast are missing in the glb", and whether the original `.obj` could be imported instead).** The `.glb` was
  whole: 1,118,670 triangles against the `.obj`'s 1,118,692 (fan count), the same bounds, the same 24 materials. What
  was missing was ours. The `.obj` has 8 loose `l` polylines; the converter wrote them as LINES primitives, one on a
  mesh of its own (`Object_3`) and one each on the two rope meshes (`Object_37`, 14,520 triangles, and `Object_39`,
  3,744: 9 loose edges each). `AnalyzeMesh` and `TrianglePrimitives` threw "Only TRIANGLES primitives can be split
  safely" at the first primitive that was not triangles, so a part was refused WHOLE for 18 indices: `ExtractAll`
  left it out of the preview and its row took no Split, Tear, cut or group letter (both rows carry an ✕ in the
  user's sidecars). Measured with the Workshop's own code on a snapshot of the file: master draws 39 parts,
  1,100,406 triangles; the fix draws 41, 1,118,670, and a fuse of the two parts keeps their 18,264. Rendered, the
  18,264 are the ladder's side ropes, the rope bands on the masts, the anchor rope, stays and the flag's pole.
  **The rule** (`GlbDisconnectedParts.TrianglePrimitivesAt`, `LooseBesideTriangles`): a mesh that HAS a triangles
  primitive is read as its triangles; its point and line primitives (modes 0-3) are passed over, and the meshes a
  Split, Tear, plane cut or Fuse writes for it do not carry them (each report counts them). A part nothing rebuilds
  keeps them. Points or lines ALONE, and strips or fans, are refused as before. **Found by the tests, not by
  reading:** the plane cut copied `primitives[n]` by a count of the walk's own primitives, which a line primitive in
  front shifts (the walk now yields each primitive's own place); and the unseen-faces pass emptied a node when
  `emptied == primitives.Count`, so a part that lost every face kept a mesh of lines only (now: every TRIANGLE
  primitive). **Tests:** each operation on a part with a point/line primitive before or after its triangles (modes
  0-3 x both orders) must draw and write what it does for the same file without that primitive; what is still
  refused; a part nobody rebuilds keeps its lines; the unseen pass hides and asks such a part like any other. Four
  planted regressions each failed the cases written for them. **Review of the PR (#394, one independent round, on
  the same day):** (1) `tools/advisor/corpus.py` held its own copy of the rule ("THE PROBE'S PRIMITIVE RULE") and
  still blocked the two rope meshes as rows of 0 triangles; it now passes the lines over, `FEATURES_VERSION` 8, with a
  test that failed on the old rule. (2) Only a mesh whose EVERY primitive is triangles or points/lines is read that
  way: with a strip, a fan, an undefined mode, a mode written as text or a token that is no object anywhere in it,
  nothing is passed over and the part is refused at its first non-triangle primitive, as on master. Before, the walk
  went past a line into a token master never read (`mode: "abc"` threw FormatException out of the probe), and one
  planted `if (loose > 0) continue;` dropped a strip behind a line and a triangle with the whole suite green. The
  predicates no longer cast (a mode of 23 digits threw OverflowException out of `Analyze`, on a file with no line in it).
  (3) A window open across the update kept its restored rows, "skipped" included, until Probe was pressed: the
  restore now probes again once. (4) The plane cut's note was a second detail line and the window shows the first:
  it is part of that line. (5) The Split's note named the mesh (`Object_35` for the row `Object_37`): it names the
  part. (6) A refused row no longer counts lines as passed over; the row's size skips them (lines on an accessor of
  their own reached far outside the triangles). The reviewer also ran, and found equal to the same file without its
  loose primitives: lines non-indexed on their own accessor, points with their own indices between two triangle
  primitives, a mesh shared by two nodes, a mirrored node, `FuseGroups`, and Tear with real mirror cuts on the Hulk;
  the tear with a mirror cut and the own-accessor case are now tests. **Not done:** a native `.obj` reader (not needed for
  this file: the conversion lost 22 triangles of 1.1 million, not looked at further); a LOOSE mirrored part with
  lines beside its triangles, in a file with no plain part, is still left unturned by "Check mirrored parts"
  (`UnmirrorLooseParts` asks every primitive for normals; pinned by `Review_a_loose_part_with_one_primitive_that_
  cannot_answer_is_left_wholly_alone`); the Workshop window's row text was compiled, not looked at.

- **Model Factory: Full-size pictures (2026-12-19, user, after baking the Galeoncete at Atlas size 8192: "in the
  Vehicle Lab I can count the year rings in the wood, on the baked model it is just a blur", then "build the
  per-picture textures"; the bake drilled, the game side NOT seen in game).** The cause was the atlas itself: the
  ship's `.glb` files hold the same three 8192 px JPGs byte for byte, the rings are lines one or two pixels wide in
  them, and an 8192 atlas holds each picture at 3456 px. **The bake** (`UniversalBaker.PlanTexturePages`,
  `PackTexturePages`, `SplitTexturePages`; rules in `editor/TexturePageRules.cs`): with the box, a picture of 1024 px
  or more that nothing reads by its atlas cell and whose material does not tile leaves the packing and becomes
  `<name>_Atlas_P<slot>` at its own size up to the Atlas size; slot 0 stays `<name>_Atlas` - the atlas of what is
  left, or the first picture when nothing is. Its faces are placed in the unit square moved 2 x slot along U, so a
  face says which texture it reads through every later step that copies vertices, and the split cuts them into
  `<name>_ModelMesh_P<slot>[_B..]`, each cut for the quad ceiling. One editor material per slot, so the Factory's
  preview shows each piece with its picture. The registry carries the textures in `pageAtlas`. **The plugin**
  (`Patches/UniversalInject.Pages.cs`): where the overflow chunks are appended, a chunk of slot 1.. gets a clone of
  the model's output layer, painted with the slot's texture and kept painted on the body's recovery clock - the
  hand prop's and the nation flag's mechanism. `docs/Architecture.md` 3c has the five rules.
  **Measured in a throwaway Unity project, on snapshots of two ships, one atlas against full-size pictures:**
  Galeoncete (13 materials, three 8192 px pictures, no atlas left): 3 textures of 4096 px at Atlas size 4096 (one
  atlas: 1728 px a picture) and of 8192 px at 8192; 10 draw pieces against 8; bake 30.3 s against 31.0 s, and
  32.3 s at 8192; every one of 218,340 vertices has the old bake's vertex at its place and normal, and reads a
  colour 6.3 of 255 away on average (p99 32.1) against 68.0 for a random pair; every texture coordinate in 0..1.
  SailFrigate (61 materials, tint and nation flag ticked): the atlas stays with 53 materials in 41 cells, flag mask
  and nation flag cut logged as without the box; 8 pictures of their own (seven of 2048 px, one of 4096 px), 9 more
  of 1024 px or more refused for want of slots; 13 draw pieces against 6; sampled at full resolution every piece
  reads within 3.4 to 7.6 of 255 on average of the one-atlas bake, at most 1.12 % of a piece's vertices over 40.
  (Sampled through three halvings the body read 19.9 % over 40: tiny cells blended with other neighbours in the
  new layout - the full-resolution run settled it, the flag piece going from a constant 21.3 to 0.0.)
  The Bake Tests row "Full-size pictures" passes in that project (26 of 27 rows; the one failure is the SDK
  stand-in's, as before this change). Unit tests 4,578, 27 of them new; eight planted defects each failed a named
  test. **Not done:** animated bakes (the box is greyed out there); tiled materials (they stay in the atlas, where
  a texture of their own could repeat for real); more than 8 pictures; mipmaps. **Ran in the game since** (2026-12-20,
  the BepInEx log: CarracksCannon's two 8192 pictures loaded and "drawn on its own layer"; looked at on screen: not
  recorded). **Not measured at the time:** anything in the
  game - the layer code follows the hand prop's and the nation flag's, which were seen working, but this path was
  not; the bake's peak memory.

- **Model Factory: Material mode greyed out on a static model (2026-12-19).** The Factory labels the disabled
  control "Material mode (animated bakes only)". Static bakes choose an atlas based on the imported materials.
  The control becomes available when an animated setup is saved in the Animation Lab, including when the Factory
  window already has the entry open.

- **Model Factory: Atlas size 8192 (2026-12-19, user: "add the 8192 atlas size option"; drilled, NOT yet seen in the
  user's Factory or in the game).** The Factory's popup now offers 8192 as the maximum atlas dimension.
  **Measured on the Galeoncete snapshot of
  12-18 17:11 in a throwaway Unity project, 4096 against 8192:** both bakes ok; 13 materials in 3 cells in both;
  cell size read from the atlas pictures 1728 px against 3456 px; 221,794 vertices, 0 differ in position or normal,
  UV scale 1.000000 with one shift (spread 0.00024); the colour a vertex reads differs by 1.5 of 255 on average
  (p99 7.1) against 66.8 for a random pair; `_Atlas.asset` 16,778,291 against 67,109,941 bytes; DXT1 without
  mipmaps in both (`mips=1`), so 8 MB against 32 MB of texture data; bake 33.0 s against 36.1 s, and 30.2 s
  against 32.0 s in a second pair of runs. **A ship with flags, the SailFrigate (tint and nation flag ticked, 61
  materials in 49 cells), same pair of sizes:** both bakes ok, the flag and banner lines and the nation flag cut
  the same in both, 215,196 vertices, 0 differ; its pictures are smaller than the galleon's, so they grow by
  1.185 a side, not 2, in an atlas four times the size, and the layout is a different one (22 shifts); the colour
  a vertex reads differs by 5.2 on average (p99 34.8) against 31.7 for a random pair; bake 15.0 s against 17.0 s.
  A picture is never packed larger than its file, so 8192 pays only where 4096 still shrinks the pictures.
  **Not measured:** the bake's peak memory (Unity's Mono reports no peak working set), an animated bake at 8192,
  a bake with surface atlases at 8192, and anything in the game. **Not done:** the District Factory keeps its own list, which ends at 4096. **Found on the way:** no bake
  path writes albedo mipmaps (static and animated albedo atlases both report `mips=1`), where `docs/Textures.md` said "2.7 MB
  with mipmaps" - the page is corrected; whether a large atlas without mipmaps shimmers at map zoom in the game is
  not known.

- **Model Factory: one atlas cell per picture (2026-12-18, user: "in the Vehicle Lab I can still see the wood texture,
  in the Model Factory it seems to get lost despite baking it at the highest resolution"; drilled, NOT yet seen in the
  user's Factory or in the game).** The atlas gave every MATERIAL a cell. The Galeoncete has 13 materials over three
  8192 px pictures (`Galleon1`, `Galleon1.001`, ... - Blender's copies of one material), so its 4096 atlas held each
  picture four or five times at 972 px, with a quarter of the sheet empty; the Lab draws the 8192 px originals.
  Materials whose cell image is the same picture now share one cell (`UniversalBaker.PackCells`, both atlas paths):
  matching decoded inputs by file content, image size, and baked repeats. A cell that another step reads
  by itself keeps its own: a flat swatch, a shaded image, a tinted or nation flag cell, a material with normal or
  roughness maps; and an animated rig whose flag or banner is tinted shares nothing (the tint covers the texels the
  flag's faces read and leaves alone a texel another part reads too). Height-based UVs and faces mapped over the whole
  atlas retain their previous atlas layout. The packer still returns one rect per material for the UV remap.
  **Measured on a copy of the ship's file of 17:11, old against new in a throwaway Unity project:** 13 materials in 3
  cells, 1728 px a picture (1.78 times each way). The baked pieces are the same 221,794 vertices in the same order;
  every vertex's new texture coordinate is its old one times 1.7778 plus one shift per material (spread at most
  0.0004 of the atlas), so each reads the same place of its picture; unlit drawings of both bakes agree and the new
  one is the sharper. **The animated path, on a copy of the TankDestroyers' file** (10 textured materials over 7
  pictures, one of them tiled 5 x 1, an atlas that keeps alpha), baked animated and static, old against new: 7
  cells, the same vertices (51,376 and 60,984), every texture coordinate the old one times 1.3333 plus one shift per
  material. In the user's registry 22 models repeat a picture across textured materials (UniversalTanks 99 materials
  over 5 pictures, AntiTankHalftrack 42 over 2, MotorTorpedoBoats 23 over 7; five are animated): an upper count,
  taken from the extracted files' bytes, of what the next bake of each packs closer. Not done: Unity's packer steps three 8192 px pictures down to 1728 px in a 4096 atlas, a
  quarter of the sheet still empty (whether a closer fit can be had from it was not tried), and the Atlas size list
  still ends at 4096.

- **Vehicle Lab: the Verify report opens on the screen the Lab is on (2026-12-18, user: "the dialog appeared on the
  other window, which made it hard to notice ... should display on the same screen as the verify window is"; drilled on
  the real windows of a hidden batch editor, NOT yet seen in the user's editor).** The report is a utility window of its
  own, and Unity reopens such a window where it was last closed: `ContainerWindow` keeps the rect per window type in the
  editor's preferences. The user's held 3233,1080 on a second screen that starts at x 2560, so a Verify pressed in a Lab
  on the first screen opened its report on the second. Every press now takes the Lab's place. A report whose centre is
  on the Lab's screen stays where it was put, so it can be parked anywhere on that screen. Any other is centred over the
  Lab, inside that screen (`VehicleLabVerification.ReportPlace`, 12 unit cases), and then given the fit Unity gives a
  window it opens, which knows the taskbar. The move waits for the report's next draw: straight after `GetWindow` a new
  window's `position` is still a window-local rect, and Unity writes the place on the screen just before it draws.
  - **What the drill and the review found.** (1) The two screens have different display scales, and a report set onto
    the other arrived with another size in points (611 x 309 became 925 x 483; the cause was not probed): off the Lab's
    centre, and with the Lab at the screen's edge partly off the screen. The rect decided at the first draw is set at
    the following draws too until the window holds it, four sets at most. (2) A second press of Verify while the report
    was arriving took the half-arrived report for a parked one and left it inflated (1057 x 619 for 700 x 400). A press
    during a placement keeps the target if the Lab stayed put. If the Lab moved, the latest press sets a new target
    using the report's size from before the move. (3) A report clamped to the bottom of the screen's bounds had
    its last 48 points under the taskbar; Unity's fit lifts it. The review's worry about a title bar above the screen
    did not hold: Windows keeps it on the screen (read from the native window's own rect).
  - **A drill that reset the report's place.** `tools/vehiclerig_unity_generate_drill.sh` presses Verify in an editor
    without a graphics device. The report window "opened" there with an empty rect and Unity saved it: one run left the
    preferences at 0,0 0x0 (seen 2026-12-18 and repeated on purpose; the user's rect was put back by hand). Verify now
    opens no window without a graphics device, the report being in the log. The place drill below starts with that
    case: a marked rect must come out as it went in, and with the guard removed it reads 0,0,0,0. After the change a
    run of the Generate checks left a marked rect as it was.
  - **Run in Unity:** `bash tools/vehiclelab_verify_place_unity_drill.sh` starts a temporary editor twice. Without a
    graphics device: 5 checks. With graphics it opens the real report and reads the native window: 55 checks on two
    screens, including a second press after moving the Lab to the other screen. The original 49 checks failed
    as follows when faults were planted: a window without a graphics device 3, no placement 14, the rect set once
    only 12, a second press deciding afresh 2, without Unity's fit 1, a placement that never ends 14. On one screen 7
    checks would run and the script ends with SKIP (by the code: this machine has two screens, that path was not run).
    Not exercised: an interactive editor, a real click and a real drag (the editor is a hidden batch one, the drill
    calls `VerifySelection` and moves windows by code); a Lab docked in the main window or maximised (their `position`
    is a screen rect by Unity's code, read and not run); three or more screens; a display scale changed while the
    report is open; the give-up after four sets; and, by unit cases only, a screen the editor cannot name, a report
    straddling two screens and one larger than the screen. See [Testing](docs/Testing.md).

- **Vehicle Lab: the Sail and Rudder rows' 2-sided box can be unticked (2026-12-18, user: "sometimes the sails are
  already double sided so there should be an ability to untick the double sided checkbox so it won't get an extra layer
  wasting quads and vertices"; drilled, NOT yet seen in the game).** The Sail and the Rudder role double every face at
  Generate, and their reduce rows showed the box ticked and greyed. It is a live box now: ticked is the doubling every
  recipe had, and unticked skips the role's extra layer even with the global Double-sided switch on. The Sail bone,
  the `Furl` clip, the fold and a rudder's own mesh stay; flags, banners and the rigging on the Sail bone are as before.
  Recipe keys `sailSingleSided` / `rudderSingleSided` (absent = doubled, so no saved recipe changes), tagged arguments
  `saildouble=off` / `rudderdouble=off`, in `vehicle_rig.py` and the C# stages alike (one rule, `_role_doubled` /
  `RoleDoubled`); a project script older than the tags is refused by name on the Blender backend. Verify and the
  Generate log say which it will be. A Rudder with its box unticked no longer opens Generate on its own.
  **Measured on two of the user's ships** (C# backend, copies of the sources; see-through rays at the game's camera
  tilts): the galleon in the Lab that morning has a two-skinned sail - 0.57 % of the rays see through it as authored -
  and exports 148,720 vertices and 217,901 triangles unticked against 150,059 and 220,173 ticked (the ticked figures
  are those of the user's own Generate of 10:44). The Laurore frigate's sail is one sheet: 27 % see-through as
  authored, 92 to 94 % from behind, so its box stays ticked although unticking would save 7,850 vertices. The Lab does
  not tell the two kinds apart; the box is the user's call. Blender and the C# backend wrote byte-identical files on
  eight new fixtures. See [Vehicle Lab quickstart](docs/Vehicle-Lab-Quickstart.md#sails-and-rudders-that-are-two-sided-already).
  **From the review (same day):** a back side lying exactly on its front is merged away by a reduce dial's weld -
  the role's doubling had always hidden that, and unticked the part would ship one-sided while the log said "as
  authored". The Sail and Rudder tiers now print a `VEHICLE *** WARNING` naming the part when that happens with the
  box unticked. The warning tracks the coincident faces themselves through the weld, including when a separate sliver disappears; the quickstart tells the three kinds of
  "two-sided" source apart. Neither of the two measured ships has such faces. Verify now projects the roles' back
  faces with the Double-sided switch off as well, and a polygon rudder with its box unticked stays in C# (the
  second reviewer's commits).

- **The tile yield icons turn with a turned map (2026-12-29, user, after the first look at a map turned right
  round: "we also need to rotate the surface icons"). NOT yet seen in the game.** The icons lie on the map facing north;
  from behind they were upside down. Neither the icons' directions (constants in the game's kernel, written every
  frame) nor the render shader (compiled) can be changed, but the shader places every corner from five camera values:
  the encoding camera's place and three axes, and the world-to-clip matrix. `Patches/CameraIconTurn.cs` writes, on the
  icon layers' materials alone, the encoding camera turned back by the heading and the matrix times the turn; the
  shader then turns every icon about its own centre, discs, numbers and the district preview included, and HAF's own
  cluster layer with them. Drawn with the game's own shader in a Unity editor (seven rows in
  `tools/yield_shader_build.sh`, 45 in all): both passes draw what icons with turned directions would draw. Three
  hooks in the game's render loop supply the matrix the icon pass will see. A material
  once written keeps HAF's values, so nothing is written before the first turn and the game's own values are written,
  to the bit, whenever the map faces north. `[Factory] TurnYieldIconsWithMap = false` switches it off, and so does
  a box in the F8 window ([Camera-Rotation](docs/Camera-Rotation.md#the-yield-icons)).
  The hooks read the final heading and find the live draw buffers and materials after pre-cull, so a first turn or
  material switch takes effect in the same frame. A pass uses the latest matrix bound for its camera. When free
  rotation is switched off, the icons follow the return to north and stay north through later stock turns.
  The Unity camera drill exercises the hooks against the game's matrix binders and pass fetcher. The shader drill
  checks the draw with an off-axis encoding camera and a material updated after the draw was recorded.

- **The map camera turns all the way round and stays there (2026-12-28, user: "rotate a full 360 degrees and it
  will not return to default view"; seen in the game the same day: "It seems to work realy well", "R seems to
  reset it, which is exactly what it should do"). On by default, as the user asked after seeing it; the config
  and the F8 window switch it off.** The game's rotate keys turn the map
  about 30 degrees and it springs back on release. The limit is the game's own switch: its camera mover has a public
  field `AutoResetRotation`, and with it off the mover's code skips the clamp and the spring-back and wraps the heading
  at 180 degrees. Measured first on the installed game's mover in a headless Unity project: stock stops at 29 degrees
  and is back at north a second after release; with the field off the camera turns 50 degrees a second without end,
  stays put, and panning, focus and zoom follow the turned view. So no hook: `Patches/CameraFreeRotate.cs` holds the
  field off from `Plugin.Update` while `[Factory] FreeCameraRotation` is on (a box in the F8 window). The game's own
  reset rotation key (R in the user's game) turns a turned map back to north, so HAF takes no key of its own by
  default; an F8 button and an optional `CameraFaceNorthKey` write what the game's reset action writes. One thing the measurement found
  shaped the code: putting the limit back while turned clamps the heading in one frame (153 to 34 degrees, the view
  jumping), so switching off first turns the map back and returns the field inside the limit. Twenty-three new checks in
  `tools/camera_view_game_drill.sh` (71 in all) and `Tests/CameraFreeRotateTests.cs`. **A save keeps the heading too (user, the same evening: "it should also save
  it view angle and zoom levle when saving which should be restored at load").** The zoom was already kept; the per-save
  camera file gains the heading as a fifth value, a load sets it on the mover before asking the game's focus for the
  saved point (the focus places the camera from the heading the mover has at that moment), and the mover is taken
  over at once so the game's limit cannot clamp it. A four-value file from before opens facing north, and so does a
  load with free rotation off. Drilled, not yet seen in the game. **Cinematics face north (the review of the
  change, in the game's code):** a cinematic's pans are worked out for heading zero and the era change reveals
  districts by the camera's world x, so on a turned map they would drift the wrong way; stock never met this
  because it always sprang back. One hook, a prefix on `CameraSequenceExecuter.StartSequence`, puts the map north
  and gives the mover back to the game for the cinematic; afterwards HAF turns back to the player's heading.
  Drilled, not yet seen in the game. **The second reader of the change** found that a session without a kept view
  could open still turned (a new mover reads its heading from the camera, which may outlive a session: it now
  opens facing north), that off-then-on in the middle of the turn back still ended at north (the turn owed is now
  dropped, at once), and that a renamed `resetRotationToDo` left the mover free for good after switching off (it
  now snaps to the game's limit with a warning). The drill no longer resets its camera between sessions for these
  rows, so north after a load is the plugin's doing. Open: nothing was reported about how terrain, buildings and fog look from
  behind; on a map that wraps round, the game lays its cities and units out around the camera's own x, which the
  same review flags as possibly leaving the far part of a sideways view empty at middle zooms (not checked)
  ([Camera-Rotation](docs/Camera-Rotation.md)).

- **The map view per save: seen in the game, and a box to switch it off (2026-12-18, user: "it seems to work quite
  well, make sure ... we can configure it somehow (turned off)").** The entry below was first seen working in the game
  on this date, with the build of 2026-12-18 (`cfbbd9ca`). The switch was already there (`[Factory] PersistCameraView`),
  but only as a line in the config file, which the game reads once at start. The in-game F8 window now has the box
  **Open a loaded save on the map position and zoom it was saved at**: it works in the running game and is kept in
  the config file. Switching off invalidates the sampled view and camera captures from saves still in progress.
  If the config write fails, the setting takes effect in the running game and the F8 panel reports the failure.
  The drill covers the switch in 48 total checks, including a read-only config file and disabling camera persistence
  before a save finishes. Clicking the box in the game remains to be verified.
  [Camera-Persistence](docs/Camera-Persistence.md) explains how to turn it off and troubleshoot a load.

- **A loaded game opens on the map position and zoom it was saved at (2026-12-17, user: "the viewer map position and zoom
  level is something that gets reset after every load"; drilled; seen in the game 2026-12-18).** The game's save holds no
  camera: `PresentationStartupController` sends it to the capital at every session start, a load included, once behind
  the loading screen and once as the game appears. HAF keeps the view of each save in
  `haf_state/camera/<save>.camera`, beside the unit headings, and asks for it right after each of those two moves.
  The file identifies the save by the campaign GUID and full timestamp in its serialized descriptor, including for
  same-second overwrites. Each sandbox owns its view. `[Factory] PersistCameraView` is on by default. The map opens straight.
  Drilled in Unity on the installed game's own `PresentationStartupController`, `PresentationCameraController` and
  camera mover with a real `Camera`: without the hooks it opens on the capital; with them the camera came back to
  within 0.001 in the middle of the map, at both ends of the zoom, at the map's edge and after scrolling round the world,
  and was there before the loading screen went. The drill uses a flat map, synthetic zoom curves and input, and
  stand-in save and load bodies that serialize real save descriptors. `tools/camera_view_game_drill.sh` ran 37 checks then (48 since the switch box).
  See [Camera-Persistence](docs/Camera-Persistence.md).

- **Nation flags seen in the game, and the first one flew mirrored; WebP pictures (2026-12-16, user).** The Soviet flag on
  the sailing frigate had its hammer and sickle at the loose end: "it should only display in reverse on the other side ...
  that way the hammer and sickle is always displayed near the flag pole". The frigate's own mapping runs from the loose
  end to the staff (measured on the baked mesh: the picture's right edge 0.04 from the ship, its left edge 0.43), which
  the Dutch flag of the first trial, the same both ways, could not show. `NationFlagCut.AtStaff` measures which side
  lies against the rest of the model and puts the picture's left edge there, its top up; where neither side is
  clearly nearer the mapping stays, and the bake log says which. Nearness is not proof, so "Mirror the nation flag" turns
  the result by hand. From the review before the push: a cloth's back on a material of its own counted as "the rest of
  the model" and hid the staff; a flag of one quad was measured at its two corners only. Not covered: a mapping turned a
  quarter, a cloth whose two sides are each mapped to read normally.
  **WebP:** the user's flag pictures come from a browser, which saves `.webp`. `WebpImage` asks Windows' own decoder
  (WIC, called through its COM tables), so lossy, lossless and transparent files work without a decoder in the package;
  on Unity's Mono its pixels were those of libwebp (Pillow) on the user's four flags and four made files. A PC
  without the Windows component is told what to install.

- **The Model Factory's "Flags in the owner's colour" box is now "Tint Flag in owner's colour" (2026-12-16).**
  The checkbox sets the tint for parts marked Flag. Parts marked Banner use the owner's colour in either setting.
  A nation picture takes precedence on static bakes when the game can display it. Saved settings still use
  `empireFlags`. Older entries below use the previous name.

- **A unit shows the flag of the nation that owns it (2026-12-16, user: "now start on the runtime nation flag";
  built and drilled, NOT yet seen in the game).** The last piece of the user's design of 2026-12-15 ("the Banner
  should always display the primary country colour while the flag should project the country's flag when
  configured, or keep it unchanged"). Two halves that meet on two mesh names.
  **The bake** (the Model Factory's new box **Nation flag on the Flag part**, static bakes): the part marked Flag in
  the Vehicle Lab leaves the body as a draw piece of its own, `<name>_ModelMesh_Flag` - an overflow chunk by its
  name, so a plugin that knows nothing of this draws the model whole - and is shipped a second time as
  `<name>_NationFlagMesh`, with texture coordinates that run 0..1 across a flag picture. Which faces: those whose
  corners lie in the atlas cell of a marked flag material (`NationFlagCut`, no Unity), which survives every step of
  the bake that moves or copies vertices. Where the picture lies: the part's own mapping, carried into its cell and
  stretched per material; a part with no mapping gets a projection. The skeleton is baked from a second prefab so
  the copy is in the unit's mesh collection without being drawn by any preview.
  **The plugin** (`UniversalInject.NationFlags.cs`): the unit shader has no per-pawn texture, but a pawn's descriptor
  id is per pawn and the GPU honours a write to it (seen in the game 2026-07-19). So a pawn of a nation with a
  picture wears a VARIANT of its model's descriptor: the same fragment block with the flag piece replaced by the
  picture copy on an output layer of the nation's own (a clone of the model's layer, painted with
  `<pack>/flags/<nation id>.png`). **Whose pawn it is needed no probe**: the game colours a unit's pawns from
  `Interop.Snapshots.GameSnapshot.PresentationData.EmpireInfo[i]` (`PresentationUnit.UpdatePawnsColors`), and the same
  record names the empire's current nation (`CurrentFactionDefinitionName`), so the three colours in the pawn entry
  are the key; two empires of different nations on the same three colours both keep the baked flag, by name in the
  log. Only the pawn's copy in the manager's array changes, so everything else in the plugin identifies the pawn as
  before. A variant is derived state: once a frame per base descriptor in use the base is compared raw with what its
  variants were written from, and a reload, a hide, a hand prop or a formation scale is followed at the next frame.
  Variant ids start 8,192 above the game's own descriptors, because the game numbers a definition by its list and
  writes the descriptor by its table. [Architecture](docs/Architecture.md) §3b holds the five rules.
  **Checked:** the bake in a real Unity editor on five flag models, each baked with the box clear, with both flag
  boxes, with this one alone and clear again (`tools/flag_tint_unity_drill.sh`: body and flag piece together are the
  mesh of the bake with the owner's-colour box alone, face for face and coordinate for coordinate, its atlas and
  mask unchanged; the faces stand where the bake with every box clear puts them; nothing is left behind when the
  box is cleared), and on a snapshot of the user's frigate (14 s, 4,202 flag faces, the Dutch tricolour red on
  top on both sides, no smeared face); the plugin's code from the hook's call to the pawn's descriptor on stand-ins
  of the game's types (25 tests; eleven planted faults each caught by name), its arithmetic (24 tests), the bake's
  kernel (23 tests), and every game member it names against the installed game (`check-bindings`: 162 of 162).
  **What those runs found.** (1) The frigate's Flag part is a stern flag and a pennant; stretched together, the
  pennant got the white middle stripe of the tricolour and nothing else. Each material of the Flag part now shows
  the whole picture on its own. (2) The static bake folds a texture coordinate into its tile (`u - floor(u)`): a
  flag mapped exactly 0..1 has its far edge sent to the near edge of its cell - every corner of the drill's first
  textured flag read one texel. That fold is old and stays for every other part; the flag piece of this box is placed
  without it, whenever its mapping lies in one tile. (3) Every preview in the editor draws all the renderers of
  `<name>_Model.prefab`, so the picture copy could not live there; it is in `<name>_Split.prefab`, the animated
  split's precedent.
  **Its review (2026-12-16), fixed before the merge.** An independent reading against the game's decompiled code
  found nothing that stops a variant from being drawn (the pawn entry is copied by value and re-added each frame,
  both tables are uploaded whole at their length when dirty, nothing bounds a descriptor id by the registered
  count, a cloned layer starts unloaded with materials of its own) and five defects. (1) **A variant went stale
  for good** when, in the frame after a base changed, the first pawn belonged to a nation with no variant yet: the
  build ended by taking the base's snapshot, which hid the change from the older variants. A base is now brought up
  to date before anything is built on it. (2) Every game logged a false collision: the game gives all independent
  peoples one colour set, and they were compared as nations. Only the game's nations are nations now; a nation on
  THEIR colours still names nobody. (3) A build that threw was retried on every pawn of every frame; it is one
  attempt per retry time. (4) **"Baked whole" was not the bake's own mesh** when the cut was refused: the flag's
  vertices, carried un-pinned for the cut, stayed spread over a flat-colour cell's eight texels. They are pinned
  back, a model with material-less faces is decided before anything is un-pinned, and the drill has the case (a
  model that is only its flag; planted, the row fails by name). (5) A rewrite kept the picture copy's first
  encoding; it is encoded again each time. Smaller: a picture that cannot be decoded left a texture behind and was
  read again at every retry; the variants' room started above the table's LENGTH, so a re-arm on standing tables
  moved it up 8,192 each time; a slot read again when the manager's array is full could teach a model a variant's
  id as its own; and the docs said "the mesh the bake made before" where a model with one material moves to a
  packed atlas, as it does under the other flag box.
  **Not checked, and named as such:** the flag in the game. A descriptor id honoured per pawn was seen with an
  existing descriptor; a variant written by this code has not been seen, and neither has a fragment on a cloned
  layer painted with a file read at run time (the hand prop is the nearest precedent). The shader's own handling of
  a descriptor id some 8,000 above the game's is not in the decompiled code. A nation's layer is cloned from the
  first model that needs it and shared by every model of the pack; whether two host layers differ in a way that
  shows is not known. Not built: animated bakes
  (the Lab's striking and folding flags), a setting to turn or mirror the picture, removing a flag while the game
  runs (it keeps showing until the next load).
- **A Nation Flags window: one flag picture per nation, kept in the pack (2026-12-16, user: "we would need a
  separate dialog to configure every nation flag ... the flag should project the countries flag when configured or
  keep it unchanged").** `Tools ▸ HAF ▸ Nation Flags` lists the game's nations (its cultures: 87 with the four DLCs
  and the default tribe, read from the game's `CivilizationDefinition` assets, plus the `FactionDefinition`s named
  `Civilization_Era<n>_...` that the editor finds in the project by that type or in a `CivilizationDefinition`
  asset) by era, under their name in the game where the project has the game's
  translations. A nation gets a PNG or JPG by **Choose image…** or by a file dragged onto it. **The store is the
  folder**: a nation has a flag when `<pack>/flags/<nation id>.png` exists; there is no settings file, so there is one
  writer, no version and nothing to parse. Every action is immediate (no Save, nothing unsaved across a recompile).
  The picture is written to the project's pack and to the game's `haf_packs/<pack>/flags` when the game is found;
  **Copy to the game** brings that copy back in step. A PNG within 1,024 pixels is stored as the file it is; a JPG or
  a larger picture as a PNG of the stored size. **Nothing read these pictures when the window was built**: the bake
  and the plugin's part (a nation's flag on a unit's Flag part) is the entry above. Rules and store without
  Unity (`NationFlagRules`, `NationFlagStore`, 79 unit tests); the window in a temporary Unity project
  (`tools/nation_flags_unity_drill.sh`, 55 checks). Its first pictures showed two layout faults no check saw: the
  list stayed at its least width (a layout group given a MinWidth stays at it) and the header's path took four
  lines. `TechTreeData.TryLocalizeQuietly` reads the project's translations once for a window that never built the
  tech tree. Not checked: the window in the real project (its nation definitions and translations), a click or a
  drag by hand.
  **Its review (2026-12-16), fixed before the merge.** (1) A script reload restores a window's private fields too:
  the first version came back with its list of nations, so it did not read again, and with no flags - "0 of 88 have
  a flag" until the window was clicked - and with the game not found its folder came back as an empty string and
  read as found. Every field but the six view fields is `[NonSerialized]` now, and the drill holds that rule (its
  first recompile check, a JSON round trip, could not see the fault). (2) A PNG of no bytes in the pack made **Copy
  to the game** throw out of `OnGUI`; such a file is a stranger now, and every action answers a file's or a
  folder's trouble with a status line. (3) A file named like a nation and no listed nation's (a misspelt
  `..._Hollland.png`) was invisible yet copied to the game; it is a row of its own, marked. Letter case aside a
  file is its nation's flag (Windows holds one file for `HOLLAND.png` and `Holland.png`; as two keys a copy would
  have written the one and removed the other, the same file). (4) The game's folder is asked for again at every
  write, so it is written only while its config folder is there. (5) The status line is above the list, where a
  long line of stray files cannot push it out. (6) The names in the game were read by loading every ScriptableObject
  of the project (1,600 assets in the home project) inside the first draw; `TryLocalizeQuietly` now loads the
  translation collections alone, found by their type. A flag is decoded when its row is first in view, and two
  unchanged files are not compared byte for byte again. Named and left: a JPG's EXIF rotation is not applied; a
  config-folder override that names a folder which is not the game's gets a pack folder made in it, as in every
  other window.
- **A Banner role beside Flag in the Vehicle Lab: banners always in the owner's colour (2026-12-15, user: "split up
  the flag group into flag and vaandel", then "we should call it Banner and it should always use the Team Primary
  Color ... while the flag should project the countries flag when configured or keep it unchanged").** The Flag role
  covered every piece of cloth on a ship, and **Flags in the owner's colour** tinted all of it or none: a stern flag
  with a picture of its own could not stay as it is while the masthead pennants show whose ship it is. Role 30,
  **Banner**, marks the second kind. To the rig a banner is a flag in everything (the flags' box and hinge, the fold
  or the strike, the doubling); its names travel as `banners=@file`, sent only when a part is marked, and join the
  flags in the script and in the C# parser. Only the bone differs: a banner rides `Banner`, a child of the `Flag`
  bone with the Flag bone's own head and tail, never keyed, so it moves as the flags move and becomes a mesh of its
  own (`Mesh_Banner`). The bake reads that bone. On an animated bake `EmpireFlagBake.Apply` tints the faces on a
  Banner bone always and those on a Flag bone under the box; on a static bake `EmpireFlagGlb.Mark` gives banner
  pieces materials named `HAFBanner_...` beside the flags' `HAFFlag_...` (the flags' only under the box: a marked
  copy of a textured material takes a second atlas cell), the extraction stamp records both kinds (key `:flags4`,
  or `:banners4` with the box clear), and the mask covers a banner's cells always, a flag's under the box. A model file is asked for a
  Banner joint from its JSON chunk alone (`EmpireFlagGlb.NamesBannerJoint`) before the static bake decides which
  extraction to make. With the box clear and no banner, a bake does what it did. A bone named exactly `Banner` on a rig that
  is not the Lab's is tinted too: the name is the mark (`War_Banner` is not: beside the bare name only the rig
  slimmer's numbered prefixes count, `b012_Banner`). Fixtures `fx_e2_banner_flying`, `_fold`, `_alone` and
  `_stances`; an older project copy of `vehicle_rig.py` is refused by name when a part is marked Banner. Also here:
  the Factory Manual and Capabilities said the flag tint was "not yet seen in the game" - it was, on 2026-12-15, on
  a static bake under two empires. Not built yet: the nation's own flag on a Flag part, and the window that would
  name a flag per nation. Not seen yet: a banner in the game.
  **What a user meets (the review, 2026-12-16).** A part named *banner*, *pennant*, *streamer*, *vaandel* or
  *wimpel* is now GUESSED Banner on a probe with no saved role (banner and pennant used to guess Flag), so it is
  tinted without the box. The new stamp key re-extracts every static model baked with the box ticked once, on its
  next bake with a model file, and replaces the albedos in `static-flags`; on a model with a banner, ticking or
  clearing the box re-extracts each time (the two states mark different pieces), so hand-edited albedos there do
  not survive the toggle. With the Model file field empty and the box clear, a static bake reuses the extraction
  recorded by the last successful static bake, regardless of the extraction stamps' timestamps or material lists.
  Until a successful bake records that choice, existing projects fall back to their extraction stamps. With the box
  ticked and settings that allow tint, an empty field prefers an available marked extraction. A named Model file
  that cannot be opened stops the bake before cache reuse or replacement. Converter output is staged so a failed
  conversion leaves the existing extraction in place. On an animated bake, the warning about
  shared texture area suggests enabling Flag tint only if doing so frees shared texels for the mask.
  With the box ticked and no Flag pieces marked during extraction, the log says that only the banners are tinted. A piece whose
  faces all have corners on both bones is named in the log instead of dropped. Fixture `fx_e2_banner_insideout`
  holds the script's own inside-out exclusion of the Banner group.
- **The Model Factory's preview shows a tinted flag in pink (2026-12-15, asked for by the user: "an uncommon colour
  in the preview so you can already see how it is expected to display in game").** A model baked with **Flags in the
  owner's colour** used to show its flag pale in the preview, and whether the right part would take the colour was
  only seen in the game. The preview now draws such a model with `Hidden/HAF/FlagPreview` (`editor/FlagPreview.shader`):
  the baked atlas, multiplied by a stand-in pink where the flag mask says so - the game's own rule with a colour no
  empire is likely to have. The window swaps an in-memory material in while it draws; the baked material, atlas and
  mask are untouched. The Factory uses the atlas and mask GUIDs in the saved registry, including after an Animation
  Lab rebake. `tools/flag_tint_unity_drill.sh` exercises the Factory's static and posed draw paths in Unity.

- **Flags in the owner's colour did nothing on a static bake - and the sailing ships are static bakes (2026-12-15).
  Seen in the game: the SailFrigate's flag stayed grey with the box ticked.** The bake found the flag by the rig's
  `Flag` bone, and a static bake has no rig: the converter writes the Vehicle Lab's `.glb` out as plain geometry. The
  registry held a flag mask of 0,0,0,0 and the bake log said "a static bake has no Flag bone", which nobody reads.
  - **Now.** Before the converter runs, a static bake with the box ticked reads the Lab's `.glb`, finds every piece
    whose faces all ride the `Flag` bone, and points those pieces at copies of their materials named `HAFFlag_...`
    (`editor/EmpireFlagGlb.cs`). Only the file's JSON changes; the binary chunk is carried byte for byte. The converter
    keeps material names, so the mark survives the extraction, Unity's import and a reused extraction, and the atlas
    packer gives the flag a cell no other part can use. The bake turns that cell pale and writes the same
    `<name>_TintMask.asset` the animated path writes; the plugin needed no change.
  - **A flat-colour flag works.** The frigate's flag has no texture: an 8 x 8 swatch, every vertex on the cell's
    centre. The whole cell is the flag's, so the centre reads a full mask. The animated path had the same flag
    wrong: it marked the one texel under that point, and the centre of a cell is the corner four texels share, so
    the game's filtered read of the mask came to a quarter. A face with no area now marks the texels a filtered
    sample at its points reads (`EmpireFlagMask.Rasterize`); the test read 0.25 before and reads 1 now.
  - **Needs** a `.glb` model file and Convert grid 0. Set aside, each named in the log: a piece with only
    some faces on the Flag bone, a mesh two nodes share, Height-based UVs.
  - **Measured on the SailFrigate's file** (a snapshot of `Laurore_fbx_split_fused_Spin.glb`): 4,202 flag faces in 2
    pieces; the marked file is identical on the .NET Framework and on Unity's Mono; the converter's output for the
    original and the marked file is equal line for line in geometry (631,998 lines) with the flag's faces under the two
    marked materials. Unit tests for the marking and the cell rule; `tools/flag_tint_unity_drill.sh` runs the static
    step on cells from Unity's own packer.
  - **The frigate's real size mix through Unity's packer** (review of PR #375: 61 albedos, 98.7 million texels, into
    4096, 2048 and 1024): the packer shrinks the flag's 8 x 8 swatches to 4 x 4, keeps every cell on the texel grid,
    and both flag cells read a full mask at their centre; no other cell reads any.
  - The static flag extraction has its own `static-flags` folder, so animated bakes can keep their hand-edited
    albedos without picking up a material table with different names. The extraction stamp records the appended
    material indices so an original material whose name begins with `HAFFlag_` keeps its colour.
  - The Model Factory baked the SailFrigate in Unity at atlas size 1024. The saved mask reads full strength on all
    4,202 flag faces and zero on the rest of the baked mesh. Clearing the option removes the mask asset, and
    re-enabling it can reuse the marked extraction. In-game verification is pending.

- **Model Reader preserves Workshop metadata on GLB index accessors.** Saving a split or fused file as GLB
  keeps its weld-cell sizes and mirrored-winding marker for the next Splitter or Cutter operation.
  The GLB writer drill checks that the metadata survives the round trip.

- **Vehicle Lab: a wheel that orbits another wheel - Wheel parts = Every part its own wheel (2026-12-14). Seen
  working by the owner in the Lab and in the Animation Lab's preview of the baked clip; NOT yet seen in the game.**
  A battering ram with two axles, each fused with both its wheels into
  one part marked Wheel: in the preview the rear axle turned in place and the front pair swung round it, over the roof.
  - **Cause.** Parts marked Wheel are grouped into wheels by distance: a part joins the first bigger Wheel part whose
    centre lies within 3/4 of that part's LARGEST size. That size is the diameter of a wheel in shards, which the rule
    was made for. An axle with its wheels is 180 long and 52 thick, and the ram's two axles stand closer together than
    135: both went onto ONE bone at the rear axle. Generate said so (`2 wheel part(s) clustered into 1 wheel(s)`).
  - **The setting** (*Spin — wheels & tracks* ▸ **Wheel parts**, saved in the recipe as `wheelGroup`, sent to the rig
    as the tagged argument `wheelgroup=part`): **Grouped by distance** is what every earlier bake did and stays the
    default; **Every part its own wheel** gives each part marked Wheel its own bone at its own centre, and Generate
    prints `VEHICLE wheel grouping: every part its own wheel - N wheel(s)`. Absent, a recipe's argument line is what
    it was. Verify lists the wheels under either setting and names the setting when parts share a centre.
  - **Why a setting and not a better rule.** The first fix tried was to measure the reach across the axle instead of
    along it. A saved recipe refuted it before it was written: the Dragonne's propeller shaft is cut lengthwise into
    two halves 0.028 long and 0.006 across whose centres lie 0.0056 apart - further than 3/4 of their size across the
    shaft - and they are one wheel only because they group by distance. A reach that keeps those halves together and
    parts the ram's axles could be fitted to these two models; it would be a guess on the third. Which parts are one
    wheel is something the user can see and the Lab can only guess, so it is marked.
  - **The diameter under the setting.** With the Axle axis set, a part's diameter is its largest size ACROSS that axle
    (52 on the ram), where it is the largest size of all otherwise (180): two axles of unequal length with the same
    wheels turn at the same speed. Found by the review of this change: read by their lengths, a 1.8 axle beside a 1.81
    one was given 362 degrees a loop. On Auto, and without the setting, every part reads as before.
  - **What it does not change.** The axle direction (an axle part is longer than it is thick, so Auto reads it wrong:
    set the Axle axis); rotors keep their grouping; the source-skeleton fast path does not send the tag. With the
    Blender backend a project's own older `Tools/vehicle_rig.py` would ignore the tag: Generate refuses by name.
  - **Verification.** On a copy of the reported model, through the C# route the Lab runs: grouped by distance the
    output is byte-identical to the file the Lab had written (one wheel bone), and the wheels' mesh centre travels
    103.7 over the Spin clip on a model 196 long; with the setting there are two wheel bones and the two meshes travel
    0.04 and 0.06 (measured in Blender on the exported GLB, and seen in a render of a quarter turn). Six drill
    fixtures hold the script and its C# port to each other (the tag, the same model without it, the tag on the Auto
    axle, axles of unequal length, the tag beside the wheel centre and a Secondary wheel, the tag on live tracks);
    unit tests run the script's own lines and the C# stages on the ram in small, a part listed twice, a wheel in
    shards, the cut shaft and a cart with axles of unequal length; a batch-Unity check runs the setting through the
    window (Generate, save, load, Verify).
- **Flag mask: the registry key's name was also a field's - every model's position would have read zero
  (2026-12-14). Found by review after PR #372 merged, before it was live.** The Model Factory writes the flag mask's
  guid as `tintMask` for EVERY model (zeros when it has none). The plugin kept the loaded mask texture in a public
  field of the same name on its model entry, and its main registry parser binds a whitelisted key to a public field
  of its name: an int array into a texture throws. Each model then fell to the regex fallback, which has no
  `position` left to read (it was stripped for the main parser) and never reads `bakedUtc`. With the new editor and
  the new plugin together, every position offset (the ships' waterlines among them) would have been zero.
  - **Not live:** the editor checkout in use did not have the flag box yet, the pack had no `tintMask` key, and the
    game's last log shows 65 models parsed by the main parser.
  - **Fix.** The runtime texture is `flagMaskTex`. The parser reads GUID arrays and `position` directly from the
    registry object and gives the generic deserializer only the remaining configuration fields. It preserves the
    original values for regex recovery, including position offsets and bake dates. The tests cover real, zero and
    absent mask GUIDs, plus recovery when the object parser rejects every entry.
  - The plugin loads the mask before skin adjustments so it is available when it registers the definition. A static bake with the box ticked now
    says in the log why nothing is tinted; the manual, the box's tooltip and the Vehicle Lab's Flag row say that the
    Flag role STRIKES its parts while the unit moves, so the colour shows on a unit at rest unless Fold mode (angle
    0) keeps the flag up.
  - **Run in Unity:** `bash tools/flag_tint_unity_drill.sh` runs the bake step (`EmpireFlagBake.Apply`, as merged)
    in a temporary Unity editor project, 20 checks: skinned meshes with a Flag bone (also a converted rig's
    `b012_Flag`, and flag and hull in separate renderers), a real atlas texture made pale with its two texels of
    gutter, the mask's values (full on the flag, zero elsewhere, nothing between; the one corner block whose filtered
    footprint wraps onto the hull stays off), the mask saved as an asset and read back with its guid, a model with no
    flag, a flag sharing its texels, UVs one tile up, and a hull face 600,000 tiles wide (returns at once, tints
    nothing). The manual drill restores recent projects when its launch accounts for the change.
    **Still not run: the Model Factory's own bake of a real model with the box ticked, and nothing in the game.**
- **Flags in the owner's colour: a Model Factory box (2026-12-13). NOT yet seen in the game.** One ship model
  serves every empire, so its national flag was deleted in the Vehicle Lab. Now the flag can stay and take the first
  colour of the empire that owns the unit: at a glance the flag says whose ship it is.
  - **Marking** is the Vehicle Lab's existing **Flag** role: one `Flag` bone, every flag vertex on it.
  - **The box** (`empireFlags`, off by default, beside Keep black; animated bakes only). The bake
    (`editor/EmpireFlagBake.cs`, rules in `editor/EmpireFlagMask.cs`) rasterises the faces on the Flag bone in
    texture space at the final atlas resolution. It writes the half-size `<name>_TintMask.asset` and turns the
    flag's own texels pale before compression. The darkest texels become 65% grey, preserving folds and some
    detail. The mask accounts for bilinear filtering near other parts. If no flag region can take the mask, the
    bake keeps the original albedo and logs why.
  - **The registry** carries the mask's guid as `tintMask` (zeros = none; an older registry without the key reads
    as none).
  - **The plugin** loads the mask with the atlas. A model that has one is the single exception to "no palette row":
    its part-id names one row (sash) everywhere, its colour mask is the baked mask, `_UseColorMask` is 1, and the
    palette pixel of that row is held at "first empire" for its definition, restored when the session ends. Only the
    mask's texels are tinted. The F8 window counts the models that carry a mask; the smoke test reports a mask the
    registry names but the mod build lacks.
  - **Verification:** unit tests cover rasterization and filtered mask coverage. The lifecycle drill checks first
    paint, F8 restoration on detached materials, late-loading palettes and session cleanup. A Unity 2021.3 smoke
    test baked and reloaded a synthetic flag mask and checked that a fully shared region kept its original colours.
    The full SailFrigate bake and in-game tint still need verification.
- **Injected models no longer take the host unit's palette colours: the brown ships (2026-12-13). NOT yet seen in
  the game.** A ship baked with white sails came out light brown all over in the game (the SailFrigate, on the
  vanilla Privateers as its host), while the Model Factory preview showed it right.
  - **Cause.** The game's unit shader multiplies a texel by a palette colour when the material's `_UseColorMask` is
    on and its `_PartId` texture names a palette row there (`Patches/EmpireTintRules.cs`). Most vanilla unit
    materials have that switch on: 1,905 materials in the game's units bundle hold `_UseColorMask` 1, ships and land
    vehicles alike, and they point at 165 shared part-id textures. The Privateers host's is `Unit_Body_ID`, which is
    alpha 16 on every texel: palette row 2, "body", the row on which the shader takes the pawn's SKIN colour. HAF
    replaced the host's albedo and neutralised its normal, occlusion, roughness and metallic maps, but left that
    part-id texture in place and bound a full white colour mask. So the whole injected model was multiplied by one
    skin tone: a light brown over hull and sails alike. Which colour that palette pixel holds for the SailFrigate's
    definition was not read; the uniform row and the skin-colour rule are from the bundle and the shader's code.
  - **Fix.** Every material HAF paints (injected models, hand props, retextured vanilla units) now gets a part-id
    texture that names NO palette row (alpha 0), and the recovery tick holds it there like the other neutral maps.
    The shader skips palette tinting at row zero. HAF leaves `_UseColorMask` at the host's value and binds a shared
    white colour mask outside the F8 tint test.
  - **What changes for you.** Every injected model on a host with the tint on loses the tone it has carried: ships
    and, as far as the bundle shows, most land vehicles too (their host materials have the same switch and the same
    part-id texture; it shows most on white). A model that now reads too pale was being darkened by the host's
    palette: give it its own colour with the Model Factory's albedo brightness and saturation. A **retextured
    vanilla unit** (Unit Retexture) changes as well: it showed the palette colour over its whole texture and now
    shows none, which is what the manual has always said of Desaturate ("also neutralises the civ-colour tint").
    The game builds render materials per output layer. Vanilla layers that HAF does not repaint keep their palettes.
  - **In the log:** `[Uni] host palette: material '<name>' held part-id texture '<name>', _UseColorMask <v>` once
    per material, where the host's part-id is taken off. That line is the record of what was colouring a model.
  - **The F8 colour-mask slider was removed.** HAF ignores existing `[Factory] SkinColorMask` entries. The note of
    2026-09-06 behind them ("a black mask is the full empire tint, a white one is none") had it backwards: the mask
    is the WEIGHT of the palette colour, and at 1 the host's colours were applied in full. That is the open question
    of the entry below, answered. The tint test's "no palette row" stop shows the baked texture, including any
    flag regions made pale during the bake.
  - **Checked without the game:** the lifecycle drill covers row-zero recovery, switching off after a partial material
    reset, and cleanup of copied test bindings. The unit suite passes. The host material's values came from the
    game's bundle.
  - **From the PR's review:** the first write-up said land vehicles ride materials with the tint off and that each
    material has its own part-id texture. Both were wrong and are corrected above.
- **Empire tint test in the F8 window (2026-12-13). NOT yet seen in the game: it is the test.** The question behind
  it: can a ship's flag take the colour of the empire that owns the ship, so the same model reads as a side at a
  glance? The game already has the mechanism, and HAF switches it off on every injected model.
  - **The game's rule**, read from its unit shader (`Amplitude/ParticleSkinnedMeshRender Implementation`, the
    compiled pixel programs) and its palette code: the `_PartId` texture's alpha names a palette row (alpha byte =
    8 x row; row 0 = leave the pixel alone; the rows are the Character Palette of the pawn definition: hair, body,
    cape ... sash), `_ColorMask` red and green weight the row's first and second column, and a row set to
    **First Empire** multiplies the model's texture by the owner's first colour. A multiply: it can only darken, and
    a white or very light first colour shows next to nothing. Hair and body are special: on those two rows "First
    Empire" is the pawn's hair or skin colour. Written out in `Patches/EmpireTintRules.cs`.
  - **The test** (`Patches/UniversalInject.TintTest.cs`): a box in the F8 window, **Empire tint test**, with a slider
    for the palette row (cape to sash). While it is on, every injected model and hand prop gets a 1x1 part-id texture
    naming that row, a full first-column mask and `_UseColorMask` = 1, and the pixel of that row in the game's palette
    texture is held at "first empire, white swatch" for each definition a model was injected into. The whole model is
    multiplied by the owner's first colour: a test, not a look. Nothing an asset holds is changed.
  - **What goes back, and when:** clearing the box puts back each material's own part-id texture and `_UseColorMask`
    and the neutral colour mask and palette pixels at once. Moving the row puts the old row's pixels back and binds
    the new row. On session re-arm the test switches off and restores materials and palette pixels before their
    backups are cleared. Newer game bindings are preserved, including partial resets of a material.
    Not saved: off at every game start.
  - **The slider's lowest stop names no row:** the model's own texture with no palette colour at all. Today an
    injected model keeps its HOST's part-id texture, sampled with our UVs, so "box cleared" (today's look) against
    "no row" shows whether the host's palette is colouring our models now.
  - **The status lines** under the box: what each host material held before the test (its part-id texture and its
    `_UseColorMask`), the palette texture's size, and for each definition the pixel written and what it held.
  - **Checked without the game:** the rules against the game's own palette code (its `CharacterPaletteColorEntries`
    filled palettes for rows 3, 9 and 18 in all four modes: the rules name the pixels the game wrote, 43 checks,
    a one-off harness and not a gate step), 25 unit tests of the rules and of the remember / bind / put back
    decisions, and the five new by-name reads resolve against the installed build (`check-bindings`). The Unity
    side still needs a game run. A 19-check lifecycle drill runs the production controller against CPU storage
    stand-ins in CI and the push gate: toggles, partial rebinds, palette refresh/replacement and re-arm cleanup.
    It does not verify GPU sampling or the in-game appearance.
  - **From the PR's review** (two independent reads, one of the game's code): the rule and the texture slots hold;
    the shipped palette texture is 128 wide with 64 pixels per definition (read from the asset's bytes;
    the F8 line prints the size the game really made), so all 18 rows fit and a write cannot land
    in another definition's palette; nothing in the game rewrites a loaded palette; the game's code never sets
    `_UseColorMask`, so the material asset's value decides. Other parts the game draws under the same definition
    whose own part-id names the chosen row lose their swatch while the box is ticked.
  - **Open:** the galley fix of 2026-09-06 recorded "a black mask is the full tint, a white one is none". By the
    shader's code a mask of zero leaves the texture alone and nothing in the block can lighten a skin. The one
    reading that fits both: the host material has `_UseColorMask` on and its own part-id texture names rows at our
    UVs, so a white mask multiplies our texture by the host's palette colours (the look taken for the true skin)
    and a black mask shows our texture as baked (the look taken for a wash). The status lines and the "no row" stop
    are how this test settles it. HAF's neutral mask is unchanged by this entry.
- **Tech screen: a link between two cards that are close together keeps its elbow (2026-12-12).** The game routes
  a link with one rounded elbow only while the technology's card starts right of the END of its prerequisite's card.
  Closer than that, fewer than five columns apart with the game's card (310 wide, a column 74), its code logs
  "Right-to-left links are not handled (yet?)" and draws one straight line from the middle of one card to the middle
  of the other: a slanted line across the tree (`TechnologyScreen_Links.Link.RebuildCurve`, decompiled).
  - **The rule** (`editor/TechLinkRules.cs`, one source for the plugin and the Tech Tree window): the game's elbow
    starts at the MIDDLE of the first card, so it only needs the second card to start one elbow (40) right of that
    middle: three columns or more. Closer, with one card above the other, the link is one vertical line at the
    middle of the width the cards share, edge to edge. A technology left of its prerequisite gets the mirrored
    elbow or level line. Two cards that overlap keep the game's line from centre to centre.
  - **In the game:** `Hk_TechLinkRoute`, a prefix on the game's private link class, writes that path into the game's
    own path struct with the game's own methods, so the game draws it with its line, colour and fade. Links the game
    routes itself run the game's code untouched; any failure hands the link back to the game. Display only, nothing
    saved. `[Technologies] TechLinkElbows = false` gives the game's lines back.
  - **In the editor:** the Tech Tree window draws its links by the same rule, so a card dragged within five columns
    of a prerequisite shows the elbow or the vertical line the game will draw with the plugin.
  - **Measured:** the saved ENC tree of 2026-12-12 has 334 links, 87 elbows and 247 level lines, and none of them in
    the game's "not handled" case: the cards had been kept five columns apart. `tools/tech_link_game_drill.sh` runs
    the hooks on the installed game's own `RebuildCurve` and `RefreshViewport` on Unity's Mono (32 + 9 + 35 checks; .NET Framework cannot compile
    that method): unhooked, two cards four columns apart get the game's slanted line; hooked, the elbow. Twelve
    planted faults each failed a named check. The push gate runs it.
  - **Viewport:** `Hk_TechLinkViewport` keeps a rerouted link visible when its path crosses the viewport. The game's
    original check assumes the technology is right of its prerequisite and hid mirrored routes while they were on
    screen. The drill reproduces that failure before applying the hook, then checks the mirrored elbow and level
    line, off-screen routes, the game's own routes, failure recovery and the switch.
  - **Tech Tree window: a Vanilla links box (2026-12-12, after the merge).** The canvas drew the links only as the
    game draws them with the plugin. The toolbar's **Vanilla links** box draws them as the game alone does
    (`TechLinkRules.GameAlone`: a slanted line from centre to centre wherever the game gives up, which is a
    technology fewer than five columns right of its prerequisite or anywhere left of it),
    so both views of a placement can be compared. Unticked by default, remembered between sessions, and it changes
    nothing that is saved.
  - **Tech Tree window: Shift works to the left (2026-12-12).** A shift to the left stopped where the nearest card
    right of the selected one, on any row, would reach the selected card's column: in a full tree that is the next
    column, so "-1" moved nothing. Now that cards can stand closer together it stops only where a moving card would
    run into a card that stays (the two would overlap: fewer than five columns apart on rows fewer than six apart)
    or go below column 0, and says which two cards stopped it. Cards on other rows pass each other, so the opposite
    number no longer always takes a shift back: **Take it back**, under the card the shift was made from, puts
    its cards back where the shift found them, leaves alone a card moved since, and stays as long as the shift is
    staged (the review of PR #368: the first form lost it at any undo, Reload or recompile). A technology the game
    shows no card for stops nothing (in the ENC tree the switched-off Future Technology stopped 15 of 1,350 tried
    shifts). On a copy of the ENC tree taken 2026-12-12 at 15:50, Railroad at (181,5), -1 from Railroad moved the
    139 cards right of it; -6 moved them 1 ("'Marine steam engine' would run into 'Railroad'").
    Critical review fixed the take-back record surviving an editor restart, and a row-only move still having its
    column taken back (the original row is now serialized too). Shift arithmetic uses wide intermediates for the
    minimum integer request and extreme coordinate differences; a huge right shift stops the whole group at the
    last representable column instead of wrapping to column 0. The toolbar wraps into two or three rows in narrower
    windows, keeping Vanilla links and Apply reachable at the 500 px minimum width, even with missing staged edits.
    The Unity window drill now checks these cases: 285 checks, 0 failed.
  - **The viewport hook costs nothing per frame (2026-12-12, after the merge).** The game runs `RefreshViewport`
    every frame while the tech screen moves, over every link. The merged hook planned each link the game's test
    hides again at every refresh, by reflection: measured on Unity's Mono with 334 links off screen and none of them
    rerouted (the ENC tree as saved), 0.62 ms and 54 KB of garbage per refresh, against 0.004 ms and nothing for
    the game alone. The game writes a link's path in `RebuildCurve` and clears it in `Link.Unbind`, nowhere else, so
    the hook now keeps the X extent of each path it wrote from that rebuild; every rebuild and, through
    `Hk_TechLinkUnbind`, every unbind forgets it first, so only bound links are held. A refresh is one lookup for a
    hidden link, nothing while no link is rerouted: 0.008 ms, and no allocation the drill can measure (under 2 bytes
    a refresh). The drill holds it: no rectangle read at a refresh, the game's visibility back after a rebuild as
    the game's own route or a failed one, 2,000 refreshes over 334 hidden links of either kind allocating nothing.
    Five of those checks fail on the merged code. From the review of PR #368: the table is not cleared by HAF's
    session re-arm (which is not tied to the tech screen), and visibility follows what is drawn, so a path written
    before the switch was turned off stays visible until its next rebuild.
  - **Not verified in the game:** the drills draw no pixel.
- **Vehicle Lab: a specular-glossiness texture generates in C# (2026-12-11).** The Bake Tests of 2026-12-09 and
  2026-12-11 failed two recipes on "C# coverage lost": the MiG-21 (12 of its 17 materials) and ship_ee, whose second
  model, the Bomb Ketch's mortar, has two. `BlenderMaterialExport` left any `specularGlossinessTexture` to Blender.
  - **What Blender does, read and measured.** The importer puts the texture on Specular Tint (behind a Mix node when
    the specular factor is not white) and bakes the glossiness into a COPY of the image: alpha = 1 - glossinessFactor *
    alpha in numpy float32, stored into the byte buffer through `unit_float_to_uchar_clamp`; once per image, whatever the
    next material's factor. The exporter writes the texture as `KHR_materials_specular.specularColorTexture` (the
    source's own bytes) and composes the copy into a NEW metallic-roughness PNG: a buffer of ones with the copy's alpha
    in green, RGB, named after the copy without its extension (`foo.png.001` -> `foo.png`). At a factor of 0 no copy.
  - **On the vehicle route only.** The prep, the deploy conversion and rig_anim hold an image to its bytes in their
    drills and acceptance, and none was drilled with such a texture: there it stays left by name, as before
    (`Build(..., composeRoughness)`; the review of PR #364).
  - **The port** takes the shapes measured: an image without an alpha channel (any JPEG; an 8-bit grey, RGB or palette
    PNG without tRNS), where the roughness is one byte for the whole image. A 311-material fixture through Blender
    5.1 - factors on both sides of every byte's rounding edge, 1, absent, over 1 - matched that byte on all 311. Left
    to Blender by name: an image with alpha, 16-bit or fewer than 8 bits, an occlusion texture beside it, one image
    shared by materials of different glossiness.
  - **Composed images are judged by their pixels**, as Bredley's FBX composite is: the C# encoder is not Blender's.
    `Result.ComposedImages` names them; the vehicle drill borrows Blender's bytes on equal pixels; the material drill
    reads a new `PIX` row (Blender's decode of a PNG it encoded itself); the Bake Tests' acceptance accepts a
    metallic-roughness PNG on equal pixels only when its bytes are none of the recipe's sources' own images.
  - **Review fix (2026-12-12):** Blender's specular-glossiness importer ignores clearcoat, transmission, volume, sheen
    and anisotropy. The C# export now does too: clearcoat factors previously changed the output's shading, and the
    other shapes needlessly fell back. Six regression cases failed before the fix; six more materials in the Blender
    fixture compare the ignored factors and texture references against Blender's own export.
  - **Measured:** the vehicle drill on 48 recipes and 218 fixtures: 205 exports equal, 16 images by their pixels (the
    MiG-21's 12, the mortar's 2, Bredley's 2), the MiG-21 and ship_ee no longer left. The material drill: 88 files,
    0 failed, 43 composed images equal by their pixels - the new `export_spec_gloss_texture` fixture (44 materials)
    and its `.gltf` twin whose image is a file. The Generate acceptance in a batch Unity: the MiG-21 and ship_ee
    accepted in C#, Bredley_Low still accepted; four new checks (equal pixels pass, changed pixels, a source's own
    image and an image outside the metallic-roughness slot are each held to their bytes).

- **Yield icons: a way back to sane values, and each value beside the game's own (2026-12-12).** Asked for at the
  first use of the editor's window: "what does Humankind use, and how do I get back there?"
  - **Defaults.** The seven cluster and shader sliders had no reset in either dialog. The game has no values for
    them (it draws no clusters), so the button puts HAF's own starting values back and leaves the two tick boxes.
    One rule for both dialogs (`YieldClusterRules.ResetSliders`); the tooltip's values are built from the values.
  - **"% of vanilla"**, in the editor's window, beside every value the game has one value of its own for: each
    single-number row under **Disc and number** against the game's value, and the two icon sizes against the
    game's own icon for the same amount. That one is worked out, not looked up: the game's icon pass draws its
    0.125-wide cell in a window `_IconSize` = 0.076 wide, so its picture is 0.608 of its quad, and the kernel
    sizes that quad by the amount (`YieldClusterRules.SizeShare`). HAF's single icon is drawn in the same quad:
    132 % at the default, for every amount. A cluster's square is the largest quad whatever the amount, so one
    cluster icon is a span: "71 to 135 % of vanilla" at the defaults (against the game's icon for 5 and for 1).
  - **Help on every setting**, asked for in the same sitting: every name, box, button and heading of the editor's
    window has a mouse-over help now (61 of them): what it does, what it runs from and to, where it starts, what
    to expect. The texts are in the window's pure half and build their figures from the rules' own numbers. Tests
    hold that the figures are the guide's, that the window uses every one of the texts, and that its source draws
    no button, box, slider or heading with a bare label or a help typed in place.
  - **Not given a percentage:** spacing, the dark rim, **Up to**, **Stand up**, the number's size (HAF's digits
    and the game's have no common measure here), colours and positions, and the number disc's radius (the game
    sizes it itself). The game's dialog shows no percentages: the map is beside it.
  - **What the review found before the push** (one reader, against the code, nothing run): no crash and no lost
    data; texts and figures the code did not bear out. The first version said both icon sizes against the game's
    icon *at its largest*: wrong for the single icon whenever **Up to** is low (its square follows the amount:
    "132 %" where the icon was 100 % of the game's largest), and unfair for a cluster icon, which stands where
    the game draws a smaller icon (a user dialling "100 %" would have got twice the width of the game's icon for
    an amount of 1). Also: the number sits at the square's bottom edge, not the icon's; **Icon picture shift**
    moves HAF's icons too; the single icon's figure kept rising where the rim holds the icon back; **Detail**
    does nothing without a picture of the author's; "a test holds that no control is without a help" was a
    hand-built list checked against its own count (it is tied to the window's source now); the **Show** button
    opened the folder's parent; a toolbar's captions could come back empty after a script reload.
  - **Review fixes (2026-12-12).** Cluster percentages now use the width actually painted in whole pixels, as
    the single icon already did: size 0.158 paints 40 px and reads "26 to 50 %", rather than "27 to 51 %".
    A label's tooltip did not cover its slider track, number field or colour swatch. Those controls now have
    their own passive help area. Two pixel-width cases and seven Unity hover checks failed before these fixes.
  - **Checked.** 4,106 unit tests (ten new cases for the reset, 35 for the percentages and the help); the
    window drill, 57 checks, saves the reset values and has the plugin's build read them back; a picture of the
    window was looked at; fifteen planted faults were each caught by a named test or row (a slider the reset
    forgets, a box it unticks, a percentage upside down or of a "the game decides" value, a cluster icon said
    against the game's largest again, the single icon's figure taken from the slider and not from the painted
    icon, a help text the window no longer uses, a reset that does nothing or saves at once, among them).
  - **Not checked.** The game's dialog draws its new button in the same IMGUI pass rules as its neighbours, but
    it has not been seen in the game. The hover checks set the repaint event's mouse position and read
    `GUI.tooltip`; the delayed tooltip popup has not been inspected with a physical mouse.
  - The guide also says now what #363's last review fix does: Save asks after the config folder was changed.
  - **The main page did not name the yield icons at all** (the user, after the merge: "you forgot to update the
    wiki with the new capability ... I was referring to the main page"). `README.md` listed seven axes and none of
    the four yield icon PRs had added an eighth; it does now, and so does `llms.txt`. The capability list and the
    docs index name the reset, the percentages and the help, the guide's overview table has a row for them, and the
    guide has a how-to, "Tweak Humankind's own display, and get back", with a table of what each reset puts back.
- **The yield icons can be set in the Unity editor: `Tools > HAF > Yield Icons` (2026-12-11).** Asked for after
  the three steps below had run in the game: a dialog in the editor to configure them, without the game running.
  - **What it is.** One window with every setting of the three steps: the restyle box and a picture per yield
    (**Choose…** copies a PNG into the icon folder), the cluster sliders, HAF's shader and its three sliders, and a
    tick box per value of the game's disc and number. It writes the game's own `haf_yield_icons.json`.
  - **One file, on purpose.** Every other editor tool keeps a git-tracked project file as the source and deploys a
    copy. Not this one: the game's own dialog saves the same file, so a project copy would be wrong after every Save
    over there. The window notices a file that changed under it (read again when nothing is unsaved; otherwise it
    says so, Save asks, and the file written over is kept as `.bak`).
  - **One source for the rules.** The editor has to read, limit and write the file as the game does. A second
    parser held to the first by tests was the other way; instead `YieldIconRules.cs`, `YieldClusterRules.cs` and
    `YieldIconFile.cs` moved from `Patches/` to `editor/` (Unity compiles nothing outside a package) and the
    plugin's project links them. The plugin is the same code as before the move; the editor gets two no-op
    attributes for the plugin's bookkeeping ones. The icon folder rule moved from the game's glue into the rules
    for the same reason.
  - **A preview, and what it is not.** The clusters of 1 to **Up to** and the single icon with a number, for one
    yield on a ground colour, are cells of `YieldClusterRules.PaintSheet`'s sheet: the pixels the game paints. The
    number is laid over the single icon where the shader writes it (`NumberPlace`), scaled by area where the
    shader samples: an edge can differ by a shade. It does not show the map, a size on a tile, or icons standing.
    The game's disc and number have no preview at all: the game's shader draws them.
  - **PR #363 review fixes.** Changing Model Factory's config folder now counts as a different Save target even
    when both settings files have identical bytes. Unsaved changes retain their original target across an editor
    reload, and saving to the new target asks first and keeps its original as `.bak`. Browsing to a drive root
    keeps its separator: `C:\` stays absolute instead of becoming the drive-relative `C:`.
  - **Checked.** 48 unit cases for the window's pure half and the one-source guard;
    `tools/yield_icons_editor_unity_drill.sh` drives the real window in a temporary Unity project (46 checks),
    with every saved file read back by the plugin's build of the rules. Twenty-nine planted faults were each caught
    by a named test or row (a Save that never asks, no backup, a reload over unsaved changes, a config folder made
    where none was, a picture replaced without a yes or not copied, the preview of the wrong yield, a version not
    followed after the window's own Save, among them). Two of them had no row until the list of plants was
    written: the version after the window's own Save, and a backup replaced by the second Save after a file with a
    wrong entry.
  - **What the review of #363 found** (one reader, against the code, nothing run). No corrupting defect; eight
    gaps, all closed before the merge:
    - *Unsaved changes vanished without a word* when Unity built the window anew (a script compile, Play mode) or
      it was closed. Their text is carried over now, and closing asks.
    - ***Show** and **Choose…** made the game's config folder when it was missing*; after that the red box was
      gone and Save wrote a file no game reads, reporting "Saved". The first version's claim "a missing config
      folder is not made" held for Save only. None of the three makes it now, and the window is drawn in that
      state by the drill.
    - *At its own minimum width the preview dropped its last square*, the single icon with its number. The squares
      get smaller now; none is dropped.
    - *A folder picked with **Browse…** could be put back* by the text field when it still had the keyboard.
    - *The protection against the other writer was one-sided.* The game's dialog wrote over a file the editor had
      saved, with no backup. It keeps that file as `.bak` now and says so (it has no question to ask in the middle
      of a game). A plugin change: `YieldIconFile.Version` is the one rule both dialogs use.
    - *Save read its own file back* and trusted the read: a file held by a scanner at that moment would have shown
      the defaults as "saved". The window takes the version of what it wrote from the text it wrote
      (`VersionOfText`, tested against the file's bytes, also for text that is not ASCII).
    - *Drill rows weaker than their names*: "the settings file is untouched" checked a flag, not the file; the
      unreadable-file path was not driven. Both are now.
    - *Small*: a file value outside a slider showed at its end stop without a word (the label says the value
      now); the preview's amount field kept a number the preview did not show; the question before a Save over
      another writer did not say an older `.bak` is replaced; `tools/check-catalog.sh` no longer saw the three
      moved files (it reads the linked files from the project now); the temp sweep did not know the new test
      folders.
  - **What looking at the window found.** The drill can save a picture of the window as the editor drew it
    (`--picture`). The first one showed the preview below the window's edge and an empty preview after new
    pictures were read: the wait meant for a dragged slider also held back everything else. The three parts fold
    now, a picture row is one line, and the preview waits only while a slider is held.
  - **Not checked.** No button was clicked by the drill (the file dialogs behind **Choose…** and **Browse…**), no
    slider or colour field moved by a mouse (so the preview's wait during a drag has never run), the
    question Unity asks when the window is closed with unsaved changes has not been seen, and the window has not
    been used by a person yet.
  - **The three steps below ran in the game on 2026-12-10** (one session, one map; the user's screenshots and the
    BepInEx log). Their entries said "NOT yet seen in the game" until then; what the run showed and what it did
    not is in [docs/Yield-Icons.md](docs/Yield-Icons.md) under each step's status.
    Guide: [docs/Yield-Icons.md](docs/Yield-Icons.md#in-the-unity-editor).
- **HAF's own shader for the tile yield icons: icons that stand up, and a larger amount in the same style
  (2026-12-10, seen in the game that day).** The third step of the Discord request below. HAF's first shader.
  - **Why a shader.** The game's kernel writes two fixed directions along the map into every yield particle, and
    the game's vertex program spans the icon along them: the icons lie flat, and nothing a plugin can set changes
    that. The same program gives no way to leave the number off one icon, which is why the larger amounts stayed
    the game's own at the second step.
  - **What HAF now does.** One more box in the Yield icons dialog. The icons of HAF's own layer are then drawn by
    `shaders/HafYieldIcons.shader`: **Stand up** runs from flat on the ground to facing the camera, turning with
    it; an amount above the cluster limit becomes one large icon with its number written over it, on HAF's layer
    (seven more icon types, the amount kept in the slot); soft edges are no longer darkened. Losses stay the
    game's, and so do the tiles the district placement preview draws itself. Direct3D 11 only; on anything else, or when the shader does not
    load, the dialog says so and the game's shader goes on drawing.
  - **How a plugin ships a shader.** A game cannot compile one. `tools/yield_shader_build.sh --write` builds the
    source with a Unity 2021.3 editor (the game's own version) into an asset bundle of 20 KB that the DLL carries
    as a resource. A push step and a CI step hold the bundle to the source
    (`tools/check-yield-shader-stamp.sh`), since neither starts a Unity.
  - **The shader is the game's own, rebuilt.** Its vertex and icon programs were written from the compiled code
    of `Amplitude/ParticleRenderFeedback Implementation`, every input bound by the name the game sets. The build
    script draws with it beside the game's own shader, read from the installed game, on the same made-up
    particles: with HAF's additions compiled out, not one of 196,608 pixels differs by one step, in three camera
    views and for particles a yield never is (other depth steps, the placement preview's quad, other directions).
  - **What that comparison found.** The first port unpacked a particle's direction with two terms swapped. The
    instruction counts of the two compiled programs matched and the Direct3D compiler was content; drawn beside
    the game's shader, every flat icon lay on its edge. Fixed before anything else was built on it.
  - **And what it did not find.** The shader squeezed each digit to two thirds of its width, and all 31 rows
    passed: none measured a digit's shape. Found by reading the diff; row 32 measures an 8.
  - **What the review of #360 found** (two readers, one against the game's code, one against the change).
    Fixed:
    the kernel's size rule had been misread since the second step (the disassembly's `exp` is a power of two: the
    game's icon for an amount of 1 is half its largest, not two thirds; behaviour unchanged, a test, two figures
    in the guide and a tooltip were wrong); the large icons were painted for everyone (the sheet cost 78 ms where
    it had cost 21; now only with the shader ticked); a digit's rim was cut where two digits met; the standing
    code took the camera's axes straight from a matrix whose projection can be off its centre; a cluster's slot
    carried 9 for the game's shader and 900 for HAF's, so one double failure could have had HAF's shader write a
    9 on every cluster (900 for both now); the stamp could be written for a source edited during the build, and
    CI did not check it; the comparison with the game's shader used one kind of particle and allowed a step of
    difference while the text said none; no row held the order of a number's digits.
  - **A further review of #360 found two toggle transitions.** Enabling the shader could send larger amounts
    while the repaint delay retained a sheet with blank large-icon cells. Shader toggles now repaint immediately;
    size sliders still wait. Disabling it could repaint and remove the shader even when no replacement upload
    was possible. The downgrade now waits for that upload before changing the sheet or materials, including when
    recoding has stopped. Three Unity texture checks and four game-assembly checks cover these transitions;
    the complete transitions in the renderer still need the game.
  - **The digits** are strokes drawn in code, white with the clusters' dark rim: no font file is shipped.
  - **In the game (2026-12-10).** The question this entry left open was whether the game hands HAF's shader the
    inputs it hands its own (a property block and globals, by name). It does: the shader loaded from the DLL
    (21,119 bytes, one pass), 382 yields were drawn on HAF's layer, standing and facing the camera, the larger
    amounts as one icon with their number, and five ticks and unticks of the box each repainted the sheet at once
    (74 to 82 ms) and sent the tiles again, with no error. Not looked at: **Stand up** at 0 against the game's
    own placement, an end of turn, the placement preview with the shader on, the screen's bottom edge.
    Guide: [docs/Yield-Icons.md](docs/Yield-Icons.md#hafs-own-shader).
- **Small tile yield amounts as that many icons, the Civilization VI way (2026-12-10, seen in the game that day).**
  The second step of the Discord request below: 3 food as three food icons and no number.
  - **What stood in the way, read from the game's files.** The kernel makes one particle per yield and nothing in
    its inputs asks for more. The number beside an icon cannot be switched off for one particle: both passes of the
    layer share one material. But a slot's 6-bit icon TYPE picks a row of a table that names the output layer and
    the sheet cell, the table is a plain buffer on `FxComponentFIMS`, and the renderer has a public method that adds
    a layer at run time (`GetLayerIndexAddItIFN`, which also registers the layer's cells).
  - **What HAF now does.** A box in the Yield icons dialog. A sheet of 35 cells (7 yields, amounts 1 to 5), each
    painted with that many copies of the yield's icon and a dark rim; a copy of `FeedbacksMeshOutput` with only its
    icon pass, added to the game's renderer; the game's type table replaced by its own rows plus 35 that point at
    that layer; and one prefix on `FxComponentFIMS.SetTileEncodedContent` that sends a recoded COPY of the packed
    tiles, so a slot of 1 to 5 carries its cluster's type. The game's array is never written: unticking sends it as
    it is. A larger amount, a loss and the district preview keep the game's icon and number.
  - **Checked before recoding.** The game's first seven types must be the seven yields, each drawn by the game's
    layer from the cell of its name, or the feature stays off and says why.
  - **Checked outside the game.** 69 rule tests, with the expected packing written from the game's code. A drill
    against the installed game's assemblies (`tools/yield_cluster_drill.sh`, a push gate step) that runs twice, on
    .NET Framework and on Unity's 64-bit Mono, 53 checks each: tiles the game's own `EncodeTileValue` packed go
    through the game's `SetTileEncodedContent` with the hook applied, HAF's table of cells is read by the game's own
    atlas manager, and the game's own `CopyToEncodedFims` calls the hooked method the way the game does. One recode
    on the largest map (13,200 tiles) costs 0.27 ms on Mono, with the call to the graphics card stubbed. Six planted
    faults each failed the drill; four of them failed no unit test. One of those four is why a cell records "1 x 1
    pictures": left at 0, the game's manager gives every cell the same place without a word.
  - **What the review of #357 found, before anything was merged.** Two readers, one against the game's decompiled
    code and shaders, one against HAF's own.
    - *The drill could not tell whether the game's own call reaches the hook.* It called the 13-byte
      `SetTileEncodedContent` through reflection only; a JIT that inlines it into its one caller would show clusters
      when the box is ticked and numbers again at the next yield update, with every status line healthy. The drill
      now runs the game's own caller, and on Mono that run is part of the gate (it was opt-in, and its absence
      still printed PASS).
    - *Recoded tiles could stay on the graphics card after their layer or table was gone*: a throw during a
      re-binding skipped the one line that sent the game's tiles back. The hook itself now records that the
      renderer holds recoded tiles, and every stop, failure and lost layer sends the game's own first when it does.
    - *After the restyle lost the game's layer once, the feature was dead for the session* with a false "game
      update" message: HAF forgot that the 49-row table in the game's field was its own and counted it as the
      game's. What is bound to a renderer object is now forgotten only when that object is gone.
    - *A changed PNG did not reach the clusters* in the state the clusters themselves create: they were cut from
      the restyle's sheet, which is not made while the game has dropped its own. They are read from the PNG files
      now, and the game's glyphs are cut once and kept.
    - *Every pixel of a slider drag repainted a 1632 px sheet.* The sheet is painted when the sliders rest; the
      rim's shape costs its width now, not its width squared (a 20 px rim on a 256 px icon was 147 million steps
      a picture). Painting takes 21 to 139 ms on Mono, measured in the drill.
    - *Small amounts would vanish for about two frames when switched on*: a layer starts with room for no
      particle and the kernel drops what does not fit. HAF's layer starts with the room the game's has.
    - *"On" without a material*: a layer counts as loaded with a pass that failed to load. Checked now.
    - *Wrong on the page*: the cluster's square is 1.6 times the game's largest icon, not equal to it; the count in
      the status line is the whole map's, not the view's; a fitted cluster had its outer rims cut by the cell.
    - The game-side reader found no place where the game's code contradicts the mechanism: the kernel does not
      bound or branch on the type, a layer added later gets what a start layer gets, both kernels re-bind the
      table before every dispatch, the two materials differ in name only.
  - **Further review of #357: recover after a failed session and stop on missing dependencies.** The poll now
    notices a new renderer before checking the previous failure, clears destroyed Unity wrappers on leaving a game,
    and sends the original tiles back when the renderer or atlas manager disappears. Removing custom PNGs when
    no stock glyphs were cached also restores the original tiles while the native sheet loads, rather than keeping
    that sheet idle behind old clusters forever. Six new game-assembly checks cover these guards and a failure
    staying latched on the same renderer; five failed before the fixes.
  - **In the game (2026-12-10).** The copy of the layer, its registration and the swap of the type table, which
    nothing outside the game could run, worked at the first try: layer 842, the table grown from 14 rows to 56,
    267 yields on the map as clusters, **Up to** moved from 5 to 2 and back with the tiles sent again each time.
    Not looked at: an end of turn or a placed district (does the game's own next update keep the clusters), and
    a relaunch.
    Guide: [docs/Yield-Icons.md](docs/Yield-Icons.md#small-amounts-as-icons).
- **The map's tile yield icons can be restyled, in a dialog in the game (2026-12-10, first run in the game that day).**
  Asked for on Discord: yield symbols "not flat like they are now but rather more like in Civ".
  - **What the game does, read from its files.** `PresentationFimsController` packs seven yields per tile;
    `FxComponentFIMS` hands them to a compute kernel (`CSAddFIMSParticle`) that emits exactly one particle per yield,
    sized by the amount. They are drawn through the output layer `FeedbacksMeshOutput` in two passes. The icon pass
    outputs the colours of a 128 px cell of the layer's 1024 sheet; the disc and the number are drawn by the pixel
    shader from twelve material properties. Found by decompiling `Amplitude.Mercury.Terrain.dll`, reading the
    bundles and disassembling the kernel and `Amplitude/ParticleRenderFeedback Implementation`.
  - **What HAF now does.** `haf_yield_icons.json` and the F8 window's new **Yield icons** dialog: a PNG per yield
    written over its cell in a copy of the game's sheet, and sliders for the disc and the number. The game's own
    values are kept per material the first time it is met and put back when the box is unticked. The file starts
    switched off. No Harmony hook; one new catalogued binding (the renderer's list of layers).
  - **Not part of it.** Several icons for one yield (three wheat for 3 food): the kernel places one particle per
    yield and that placement is not changed here. The icons stay flat on the ground.
  - **Settings survive a failed Save.** The completed JSON replaces the file atomically, so a failed write cannot
    truncate the saved settings or overwrite an earlier backup. Invalid UTF-8 is reported rather than silently
    changing an authored folder path; a later Save keeps those original bytes in `.bak`. File tests cover
    interrupted writes, a locked destination, backups, first-save failure and encoding compatibility.
  - **Checked outside the game.** The rules (the file, which PNG goes in which cell, the pixel work) have their own
    tests (51), and the plugin's own rules were run on the game's real sheet and cell table with seven sample
    pictures, at 1x and 2x: seven cells replaced, 0 pixels changed outside them, all 32 export names distinct and
    placed back. That run's first verdict was FAIL, and it was right: the sample pictures carried black at alpha 1
    and 2 round their soft edge, as paint tools leave it, and the colour fill only treated alpha 0 as transparent,
    so the dark rim it exists to prevent was still there. Pixels under alpha 8 now take the colour beside them
    too.
  - **What the review of the pull request found, against the game's decompiled code and the shader's disassembly
    (each is fixed).** (1) The layer holds a 64 px stand-in of its sheet and loads the full one only while yields
    are drawn: the export would have written 8 px icons, and the sheet would have been made from the stand-in after
    20 seconds. Nothing is made or exported from the stand-in now, and the sheet is kept while the game drops and
    reloads its own. (2) The dialog's tooltip line was drawn only when there was a tooltip, which IMGUI answers
    with an exception on every repaint; it is drawn always. (3) The shader reads the sheet at its full size only,
    so the smaller levels added for "no shimmer" were memory nothing reads: taken out, and Detail 2x is described
    as what it is. (4) `_NumberStroke` has no parameter record in any program of the compiled shader: its slider is
    gone. `_IconAltitude` shifts the picture along the map and is named so. The border width and colour are shared
    by the disc and the number's disc. Slider ranges end where the shader stops drawing (icon size 0.125, disc
    radius 0.1). (5) The poll read `AnimationManager.Instance`, a getter that loads the manager at the main menu,
    and called a missing renderer "a game update?"; it reads the static field behind it and says "no game loaded".
    (6) Save after a read with problems overwrote a hand-edited file; that file is kept as `.bak` first, and a
    value held to its limit is now named. (7) The disc pass draws the picture's shape under the picture in the
    disc's colour, so semi-transparent parts come out darker than painted: the guide says so and how to paint for
    it. **In the game (2026-12-10):** the layer was found in the renderer's list and a sheet with seven pictures from
    the folder was made and bound. **Still not checked:** what each property of the disc and the number does at its
    extremes; the rows were not gone through one by one in that run. The
    dialog and the `[YieldIcons]` log lines report each step. Guide: [docs/Yield-Icons.md](docs/Yield-Icons.md).

- **Model Fuser: a model mirrored as a whole is asked its normals (2026-12-07).** Reported by the user on a T-28
  from Sketchfab, with a Vehicle Lab screenshot of a tank without a turret roof: "the fusor seem to have had trouble
  prevenintg the tank getting transparent".
  - **What the report already said.** `mirrored parts checked against their plain neighbours: 0 of 23 mirrored
    part(s) judged ... not enough agreement to act on, nothing changed`, on every one of the six groups. The box was
    ticked. All 72 mesh nodes of the download have a negative world determinant: one ancestor mirrors the whole model,
    so there is no plain part for the check to compare with.
  - **Neither reading of the file is right.** From ten directions, 73,052 cells: read as glTF asks (every mirrored
    node reversed) the download is see-through in 69,342; as stored in 2,812. The fuse starts from the first and its
    direction passes turned 19,902 of 27,398 faces back. What they left: 12,974 cells in the fused file (the turret
    6,586 of its 8,131, the parts in no group 4,004 of 4,041, the hull 1,614, the tracks 767), and the same ten
    numbers in the Lab's Spin output.
  - **The witness: each part's own normals.** 64 parts carry normals that oppose their stored winding in the mesh's
    own space, which under a mirrored node means they point the way the stored faces do; 8 carry normals that agree
    with it. The 64 show the stored front in 67,019 cells and the back in 6; the 8 show the stored back in 2,729 and
    the front in none. Five ships say the same of their mirrored halves; the Teutonic does not.
  - **The first trigger was refused by the corpus.** "Ask the normals when the seams judge fewer than three parts"
    fixed the tank and also caught the España, whose fuse judges 1 of 930 grouped mirrored parts: 1,855 parts
    changed, the file changed, and not one of 318,244 cells did. The rule now asks only a file with no plain mesh
    part, where no seam can ever judge. With it every other model with a fuse sidecar is written to the bytes it
    had; the numbers are in [Testing](docs/Testing.md#a-model-mirrored-as-a-whole).
  - **The wheels were the second half.** 36 of the 37 parts in no fuse group are wheels. The fuse's answer for a
    group ends at the group, and the Lab reverses every mirrored node it is handed, so with the fused parts repaired
    4,004 of their 4,041 cells still showed a back. A mirrored part outside every group that gives the normals'
    answer now gets a copy of its mesh with each triangle's index order reversed; the node stays mirrored.
  - **The Lab was walked to its end, outside Unity.** `BlenderVehicleRigInProcess.Run` on the old and the new fused
    file: 12,974 and 186 cells in the written Spin GLB, the count's own ten numbers. The same walk found that the
    probe's part meshes keep a mirrored node's triangles in stored order while the rig flips them: the preview before
    Generate drew the 37 loose parts the other way round from the generated unit. `PartMesh.Mirrored` now says so
    and the preview reverses those parts (38,074 of 38,074 triangles then face as the rig's do). The preview gate
    test had compared stored orders on both sides, under the FBX's negative scales; it compares the drawn side now.
  - **A reviewer broke it before the push.** 48 fixtures of its own, 15 failing: a child index written as `1.0`
    made the new mirror parity disagree with the fuse's matrices and a healthy part was written inside out; three
    malformed loose parts and one odd node failed fuses master completes; a plain skinned node switched the rule off.
    All fixed, 44 fixtures kept. Two findings are left open and written down: a second fuse of the output can turn a
    repaired part back when three parts without normals vote, and the box-off warning counts faces, not changes.
  - **The user fused it, and the Lab looked the same.** "the tank is still transparent after fusing", then "did you
    realy fix anything". The file they had fused counted 186 cells; I had said "fixed" from the count without looking
    at what the preview draws. Both materials are `alphaMode: BLEND`, which the very first look at the file had
    printed, and `ModelPreview.MaterialFor` drew BLEND without depth: the interior painted over the deck, whichever
    way the faces point. The faces sample opaque texture (mean alpha 254.7). `PreviewRules.BlendDrawsSolid`: a BLEND
    material is cut out at half coverage with depth unless its factor or a quarter of its texels are really partial.
    With it in their editor: "it looks solit both in the fusor and vehical lab". A count of the file is not a look
    at the preview; say which of the two a claim rests on.
  - **After:** 186 see-through cells of 73,052, turret and loose parts 0; seen solid by the user in the Fuser and in
    the Lab's preview. Not run: Generate inside Unity, the Bake Tests, the game. What is left open is in the
    [Review Backlog](docs/Review-Backlog.md#model-workshop--check-mirrored-parts-by-the-parts-own-normals-left-open-2026-12-07).
- **Model Fuser: a shared vertex buffer is held once, not once per part (2026-12-02).** The report was a second
  fuse of the Barbaros after a crash: "it almost caused a system crash despite CPU not getting higher than 30% but I
  do see a lot of activity on the hard drive". Task Manager showed 31.6 of 31.7 GB in use and the page file's disk at
  100 %; Unity held 24.56 GB of private memory after the fuse had finished. (The page file was on a hard disk; it was
  moved to the SSD the same day. That is the machine, not the tools.)
  - **The cause, read from the fuse report.** `Fused 1 part(s) -> 'Fused_Q_Barbaros_Part_1295': 86867 -> 751 verts`:
    a part of 751 vertices gathered as 86,867. The Model Cutter's Split writes a child as an index accessor of its
    own over the PARENT's vertex accessors, and the fuse's gather copied a primitive's whole POSITION accessor. The
    file's 2,035 parts point into 6 buffers (138,456 vertices used by 983 primitives, 86,867 by 565, 15,752 by 492).
    The file holds 242,683 vertices; the 20 groups gathered 178,013,580 between them, the largest group 68,674,176
    for 43,601 written. Several groups are planned at once (half the logical processors unless the dial says less).
  - **The first cut was refused by the ships.** Gathering only the vertices a part's triangles name made the
    Barbaros 2.6 s and 0.6 GB, and its file differed from the Fuser's in one coordinate by one float step. A
    counterfactual build (master's gather, the weld's centroids taken over named vertices only) reproduced that cut
    byte for byte on the group concerned: the unnamed copies had weighed in the centroid. Over the 34 ships with fuse
    sidecars, at weld 0, the cut left 18 byte-identical, moved vertices or normals on 6 (positions by up to 0.00195,
    on the Espana, where one normal is also turned over) and changed what is written on 10 (faces or vertex counts;
    HMS Roberts 256 faces fewer). A vertex no triangle of the group names was never written, but it stood in the
    weld: it joined classes, weighed in centroids, could chain two parts of the group through a part that is not in
    it, and stretched the length every distance of the fuse is a share of.
  - **What was built instead.** The named vertices are gathered as each part's own, in ascending index order (the
    order the written vertices always had). Every other vertex of a partly read accessor is kept ONCE per accessor
    and matrix, after them, with the number of copies the old gather held (the primitives reading that accessor
    under that matrix, less those that name the vertex). The weld sees the same places. A class's centroid is the same
    sum: where all its copies stand in one place, that place added as many times as there were copies; where it
    holds several places, the copies added in the old order (primitive by primitive, each accessor ascending). A
    vertex every primitive names has no such entry, so a mesh with a few loose vertices is not held twice. "Once" is
    per group, per accessor and per matrix: the Barbaros' 20 groups keep 2,762,859 such vertices beside the 238,658
    they name, a group of one part keeps its whole buffer as before, and children that each stand under a matrix of
    their own save nothing (none of 83 real files censused is like that).
  - **Measured.** All 34 ships byte-identical to master's fuse at weld 0, each fused from a copy with frozen builds of
    both and the native kernels, as in Unity; no report line moved except the gathered count and the lap test's. The
    review added 117 comparisons - other welds (0.2 permille to 2 %), single groups and regrouped parts, a second
    fuse of a fused file, Split aircraft and vehicles, 14 with the managed weld - all byte-identical. The Barbaros of
    the report: byte-identical to the file the Fuser wrote in Unity that afternoon, 1.8 to 2.2 s and 0.8 to 1.1 GB
    at the peak outside Unity (master on that input was run for one group only, H: 35.9 s and 3.3 GB). The 34 ships:
    313.9 s and 293.5 s on master's build over two runs, 210.7 s on this branch's first run and 184.6 to 186.8 s on four later ones. 25 ships
    gathered more than their triangles name, up to 837 times as much. The Saleg's Revenge's peak did not move
    (10.6 to 12.6 thousand MB before, 9.0 to 12.0 after, nine runs): the gather is under 2 % of its largest
    group's peak. Tables in docs/Testing.md ("A shared buffer, held once").
  - **What the report now says.** `VerticesBefore` counts named vertices. A group that points into more than it
    names ends with a `shared buffers:` line that says how many vertices were kept beside them (`Result.GhostVertices`):
    the first line no longer shows what the fuse holds. The lap test counts a part's own vertices, and its
    quarter-of-the-group gate is a quarter of the named vertices: with the buffer's copies counted as each part's
    own, every listed part of the Barbaros read `100% verts shared`. 10 ships name other parts in the warning, seven
    fewer and three more. The report's header says what the weld is a share of for Split children.
  - **The review found two defects and thin tests** (three reviewers: a blind reread with 9,800 generated files
    fused by both builds, thirty planted defects with an audit of this text, the workflow on real files).
    (1) A file with a mesh the reader refuses gives no frame, each group is then measured on its own gathered
    vertices, and a kept vertex weighed one there where it had been several copies: 274 of 2,000 generated files
    with such a node, and a copy of the Project 50 with one added, fused differently from master. The frame now
    weighs and counts a kept vertex by its copies, and those files are byte-identical to master's. None of the 293
    GLBs of the model library takes that path. (2) A POSITION accessor declaring fewer than zero elements under an
    index accessor of none threw `OverflowException` where master fused the file. (3) Of the thirty new planted
    defects seventeen passed the tests, twelve of them changing the written file, most only at a weld above 0 -
    which the 34 ships at weld 0 do not see either. The old gather is now kept behind a test-only switch
    (`GatherWholeAccessors`) as the oracle: 600 generated files are fused both ways and compared to the byte.
    All 55 planted defects (the first 16, 9 in the review's own new lines, the third reviewer's 30) were run against the finished tests, one build each: 50 fail at least one test, and the five that pass change no output in any run made (a comparison of -0.0, a choice between two orderings that agree, a division by a count of one, an array's size, a mark that another line also sets).
  - **The Workshop goldens keep their number.** The Bake Tests' Workshop row recorded `verts=before->after` from
    `VerticesBefore`; run outside Unity on the 45 recipe sources, 39 of 44 rows were identical and five differed in
    that first number alone, two of them with a passing golden (`sikorsky_ilya_muromets_split` 689611 -> 61858,
    `jurassic_the_hunted_gatling_gun_vehiclelab_roundwheels` 11201 -> 8747). Codex's review (2e373c20) did not bless
    them again: the result carries the old figure as `SourceAccessorVertices` (the gathered primitives' declared
    POSITION counts) and the row prints that. Run again on the reviewed head (33820d97, 46 sources): 8 pass, 18 fail,
    20 without a golden - master's standing, both goldens green, and in all 15 failing rows that reach the FUSE line
    the first number is the golden's. `VerticesBefore` itself is under no golden now; `GlbFuseTests` holds it.
  - **Not decided here, and named.** (1) Whether a vertex of a part outside the group should weld the group at all.
    It does, as before; a test locks it with the numbers of the first cut beside it. (2) For a Split child the
    length is the mesh's, not the group's, though the dial said the group's: kept, because the twin reach and the lap
    distance were tuned on ships fused with it. The tooltip, the report's header and Editor-Tools say what it is.
  - **The Fuser's list, found by the first review and closed by Codex's (2e373c20).** The list counted a Split
    child as its whole buffer (`MeasureNode` sums the accessors' counts: the Barbaros' 2,035 rows summed to
    192,945,005 vertices), so "Hide parts under (verts)" could not hide one and the list disagreed with the report.
    `Analyze` now takes the count from `AnalyzeMesh`: per primitive the distinct vertices its indices name, an
    unindexed primitive its accessor's count; a blocked part keeps `MeasureNode`'s figure and a mesh without
    triangles shows 0 (the filter never hides a 0). Checked on copies of four of the user's Split files (Barbaros,
    Ilya Muromets, Khelandion, Gatling gun; 2,357 parts): every row equals a count made without the editor's code,
    and 228 sampled one-part fuses report the same `VerticesBefore`. Those files hold no blocked part, no unindexed
    primitive and no mesh whose primitives share one accessor; the unit test
    `The_Workshop_filter_counts_referenced_vertices_per_primitive` holds the shared, the blocked and the empty case,
    and `The_Workshop_filter_counts_an_unindexed_part_by_its_buffer` (added after it) the unindexed one, alone and
    with an indexed primitive on the same buffer behind it. The same commit ends an empty fuse before it reads the
    unnamed vertices, and replays the weld's ordered sums over the marked vertices only, in the same order (no
    timing was taken; the 600 seeded files still come out to the byte).
  - **Found and not changed.** A coordinate that is not a number, fused with the managed weld, allocates gigabytes
    on master's build as on this one (the native kernels refuse it).
  - **Not shown.** Nothing was run in Unity or drawn in game: Unity's memory and time with the fix are unmeasured,
    and so is Mono. The harness is in scratch (`C:/tmp/haf-build/fusegather`), not in `tools/`.
- **Vehicle Lab: Save asks before another model goes into a loaded recipe (2026-12-02).** Found by a failing drill, not
  by the user: the vehicle_rig drill ran a recipe called `rss_centurion_split_fused` whose source was the Barbaros.
  `SaveRecipe` took the loaded recipe's name as the recipe's identity ("simply save the current recipe", 2026-09-05),
  and browsing to another Raw model does not unload a recipe; the overwrite guard of 2026-09-06 did not fire because the
  recipe HAD been read this session, and its one-deep `.bak~` fell to the second Save.
  The first fix saved under the new model's name whenever the file name differed. Its review stopped it before the
  push: that gesture is the documented "re-point, don't re-classify" flow (Quickstart, step 6; the Browse handler's own
  comment calls it the normal flow), and 8 of the project's 49 recipes live under a name that is not their source's.
  The paths cannot tell a revised export from another vehicle - `BARBAROS_FBX` and `BARBAROS_FBX_fbx_split_fused` are
  two recipes in one folder - so the user says which: Save asks once (re-point / new recipe / cancel) when the source
  the loaded recipe states on disk is not the window's (`VehicleLabRecipeRules`). A re-point keeps the old state in a
  second backup named after the old source, which the next Save does not replace. From the same review: Remove resets
  `recipeReadThisSession`; a recipe name is never empty and never needs `Path` on a pasted string; an unreadable loaded
  recipe is asked about; a new recipe does not keep the other model's Output GLB.
  Held by `tools/vehiclelab_save_unity_drill.sh`, which presses the real Save in a batch Unity project and answers the
  questions through two seams on the window: 25 checks pass, and on the code before the fix the same run fails 20, among
  them "the Centurion's recipe now names .../BARBAROS_fused.glb". The rule sits in a file of its own, outside the
  parity stamp's files.
  The follow-up review added numbered names for same-name models, separate recovery copies for recipes without a source,
  and a check for edits made while Save asks for confirmation. The Unity drill also covers saving and loading a negative
  smoothing dial after merging PR 332.
  A second read-only review, run in parallel on the reworked commit, found three more roads that Codex's round left
  open; they are closed on top of it. (1) The question keys on the recipe's source against the window's, so the Barbaros
  probed and the Centurion's path put back was not asked about - recipe and window agreed - and the recipe would have
  taken the other model's parts: `ProbedFromAnother` reads the probe's own stamp (`probedSourceStamp`, which Generate
  already uses), and Save asks. (2) `SourceChanged` did not count an EMPTY window source as another source: saved
  unasked, the recipe stated none. (3) A recipe that does not parse was copied over its `.bak~` - possibly the last good
  state - on the way to being rewritten; it now goes to the separate backup only, also for a fresh session whose own
  recipe name holds such a file. The dialog's buttons are taken from `VehicleLabRecipeRules.Button` by answer, so a
  label cannot move to another answer's button unnoticed (no test reaches the real dialog).
  The drill now holds 41 checks; on Codex's head (fa7afe74) the same run fails 5, the three roads above. Its Cancel
  check compared file LENGTHS; it compares every file's text now. Not exercised: the real dialogs, Remove, Browse, a
  backup that cannot be written.
- **Vehicle Lab: a negative reduce dial adds vertices - the ADD pass (2026-12-02).** The Barbaros arrived optimised
  too far: each gunhouse a dome of eight flat panels, 573 welded vertices. The user asked for "the opposite of reduce
  ... a negative value to add vertices that smooth the object". A weld tier's dial now reads -100..95 (`_reduce_dial`;
  the four rope tiers stay 0..95), and below -0.5 the tier runs `_add_vertices` instead of the weld and the decimate.
  How it was chosen, on textured renders of the real ship:
  - **The old vertices stay.** A model reduced by somebody else has its vertices on the surface it was cut from, so a
    scheme that averages them (Loop, Catmull-Clark) would shrink the gunhouse off its deck. New vertices go on a cubic
    between two old ones.
  - **Blender's own smooth subdivide was not usable**: it bends every edge by its vertices' single normals, which
    rounds a box and scallops a flat rim. Here a smooth edge follows the normals of its ends' fans of faces (weighted
    by face area times corner angle), and a hard edge - over 65 degrees, an open border, more than two faces - follows
    the outline the hard edges draw, corners kept.
  - **A threshold alone dented the dome**: of a stack of thin rings at its foot, some fell above the cut and some
    below. The selection now takes, with every edge above the threshold, the edges at its ends down to half of it, and
    theirs in turn; the threshold is the lowest whose selection fits the dial.
    On a small regular part that rule makes one group of nearly the whole part (a clean dome of 33 vertices got 8 of
    its 33 at -100, an ellipsoid of 41 none). So a pass that finds no fitting group while a quarter of the dial is
    still unspent groups within 25 %, then within 10 %: whole rings of eight on a regular dome. It is a fallback, not
    the rule: with the narrower groups from the start, the Barbaros' gunhouse at -50 showed a faint crease along its
    foot that the first rule does not.
  - **The first prototype tore the turret apart.** `bmesh.ops.subdivide_edges` makes its new vertices in edge order
    whatever order it is handed; the prototype moved them in the order of its own list.
  The arithmetic is plain doubles in a fixed order (the corner angle from a polynomial arctangent, not the C
  runtime's), so `BlenderVehicleRig.AddPlan` repeats the script to the bit; the cut and the triangulation are the
  operators already ported (`BlenderSubdivide`, `BlenderPolyfill`). Twelve `fx_a_` fixtures hold the two sides
  together in the vehicle_rig drill.
  The dial ended at -300 for an afternoon. The user tried -25 on the gunhouses ("it already looks pretty smooth") and set
  the end at -100: "considering the effect of -25 is huge, I think -100 should be the max smoothing setting". What that
  costs: a small regular part on its own whose smallest step is more than its own vertex count (a lone eight-sided tube:
  24 against 16) can no longer be rounded; its line says so, and fusing it with its neighbours is the way.
  From the review of the pass (two readers, neither found an input where script and port part ways): a part's line
  now ends in what happened - `vertices added`, `none added: the smallest step is N vertices, a dial of -P%`, or `none
  added: nothing to round`; the Lab refuses a Blender run whose project script has no ADD pass (the old script clamps
  the dial to 0 in silence); the gate and Verify read the dial as the argument line sends it (`VehicleLabRules`); and
  fixtures for the roles the later stages read (oars, a wheel, a sail, a window, a Flip part), a needle face and a
  doubled sheet. Known and left: an edge beside a face of no area stays a straight chord; the weld drops the back of
  a sheet modelled as two coincident faces, exactly as the reduce tiers' weld does (12,008 of the Barbaros' 183,014
  faces under either weld, none on the gunhouses); a static .fbx with quads may reach the pass through two
  different triangulations on the two backends, as it would the reduce tiers (read from the code, not measured).
  The PR review also corrected the script guard to allow the source-skeleton fast path (where dials are inert), and
  made Verify and the advisor calculate their vertex projection with the rounded dial Generate receives.
- **The temp sweep tests no longer fail a push because the shell is slow (2026-12-02).** This machine falls now
  and then into a state where `bash.exe` takes 0.5 to 0.9 s to start instead of 0.02 (a reboot clears it). The test's
  sweep of every generated name then ran past its fixed 120 s and failed three push gates in two days, while the
  sweeper was right; the last push went out with `--no-verify`.
  - The limits are now hang guards: the test times an empty sweep and a sweep of four entries as it begins, and
    allows each shell four times the cost expected from that, never less than 120 s.
  - At the guard the whole process tree is stopped. The old limit ended nothing on Windows: a 1 s limit on `sleep 8`
    raised after 8.0 s, because Python waited for the second `bash.exe` behind Git's first.
  - When `bash.exe` starts far slower than `sh.exe` beside it, the gate's log gets a `NOTE temp sweep tests:` line
    that names the state and the reboot.
  - With every `find`, `du`, `rm` and `cut` slowed by 0.7 s, the old file fails as it did in the gate and the new one
    passes. Fourteen of fifteen planted defects caught; the fifteenth removed a check nothing reached. Six more
    cases (20). The other shell tests keep their fixed limits; they are named in
    [docs/Testing.md](docs/Testing.md).

- **Vehicle Lab: Generate re-probes a source that changed since Probe (2026-11-27).** On the Skarv, the Model
  Fuser re-fused the Raw model after a Probe, and the fused group `Fused_P_Material2_11` (marked Wheel) became
  `Fused_P_Material2_11_Part_001`. Generate still used the probed names and stopped with `VEHICLE ERROR: part
  'Fused_P_Material2_11' not found`. A manual re-Probe carried the Wheel over at once.
  - Probe now records the files it read: path, write time and size, taken before the read.
  - When Generate finds either file different, it re-probes first, with the existing carry-overs (by name, by renamed
    fused group, by split child). It generates only when the new parts need no review.
  - Anything else stops Generate before it writes and changes nothing in the session. That covers a marking with
    nowhere to land, a new part that would take a role nobody set (a name guess or a recovered role), and the fast path
    switching. The status names each one.
  - The PR's own review found that the first version replaced the session before it stopped. That dropped the named
    markings, so a second press generated without them. The first version also let two marked members of one fused
    group both "carry" onto one row, and generated name-guessed roles unseen. The group carry-over now gives a row
    claimed by two markings neither role, in a manual Probe too.
  - The second review round found three more defects:
    - A write between Probe's two reads (the second redraws the migrated placements) went in unjudged. The second read
      may now only redraw the same file.
    - A bone the user had cleared from its name guess was guessed again on every probe, so a merely touched rigged
      source stopped every Generate. Bones now keep an explicit Default, as mesh rows do.
    - On the fast path, lost mesh markings were swapped away unnamed. Both lists are now judged on either path.
  - The carry-over check tracks which old marking each new row actually received. A nested split child carries
    the closest marked ancestor's role, and Generate stops if a farther mark would disappear.
  - Each probe checks the source again before publishing its rows and preview. The Blender route stages the FBX
    beside the final preview and publishes it only after the probe is accepted.
  - A recipe-loaded session has no record and runs as before.
  - `tools/vehiclelab_stale_probe_unity_drill.sh` covers the Skarv, the rig generator's skinned fixture, and
    preservation of the imported preview when an OBJ probe is refused.

- **Vehicle Lab: the limited dissolve leaves faces wound against each other apart, as Blender does (2026-11-25).**
  Found by the Blender-parity run: the vehicle_rig drill failed on one recipe, `hms_roberts_1940_split_fused`, on one
  part of its RAILING tier.
  - **The failure.** `Fused_R_Material2_10_Part_005`, 133,133 vertices: after the limited dissolve at 5 degrees the C#
    left 123,842 and Blender 124,369, so the decimate that follows ended at 38,854 against 38,623. Every other part of
    the recipe and every other job of the drill was equal. The recipe had never been in the drill's default sample:
    its source was 45.5 MB against the 40 MB limit until a re-fuse that morning made it 32.2 MB. The source from
    before that re-fuse shows the same defect on the same part (165,706 against 166,270).
  - **The cause: `delimit` is not empty when it is not given.** `vehicle_rig.py` calls `bmesh.ops.dissolve_limit`
    without a `delimit`, and the port read that as delimit 0. Blender gives an operator's unset flag slot the FIRST
    value of its enum (`bmo_op_slots_init`, bmesh_operators.cc), and the dissolve's enum starts with `NORMAL`. So in
    Blender an edge whose two faces are wound against each other is never joined (`bm_edge_is_delimiter`), and a vertex
    with such an edge keeps its plain edge angle instead of the angle scaled by the faces' (`bm_vert_is_delimiter`). The
    port joined those faces: in the part's first cell of 2,230 faces it dissolved six edges Blender keeps, each between
    two triangles wound the opposite way (ten more edges of the cell ended differently around them; all sixteen are
    equal now). The cell split, the faces' centres and the edge and vertex lists handed to each of the 64 cells were
    equal to the bit; only the dissolve differed.
  - **Measured in Blender 5.1.2**, two coplanar triangles sharing an edge, the second wound the other way: two faces
    with the slot unset, two with `delimit={'NORMAL'}`, one quad with `delimit=set()`. The old port gave the quad.
  - **The fix** is in both implementations, `editor/BlenderDissolve.cs` and `native/hafbmesh.cpp` (the DLL is rebuilt;
    a fresh build of `native/` is byte-equal to it). They were wrong alike, so the native kernel's comparison with the
    managed code could not see it.
  - **Held by** `Tests/DissolveDelimitTests.cs`, 14 cases on the managed code and the kernel, each count Blender's on
    the same shape: 12 fail on the code before the fix, the two controls (faces wound alike) pass on both. And by a
    drill fixture, `fx_c_soup_wound`, so the rule no longer depends on one saved recipe staying under the size limit:
    the code before the fix fails it (6 vertices against Blender's 29 on its first part), and with only the vertex half
    of the fix taken out its second part fails (11 against 6).
  - **What changes in a bake:** a part in a soup tier (rigging, shroud, railing and the like) that has faces wound
    against each other comes out as Blender made it. Of the 37 saved recipes the Roberts is the only one that changes:
    the other 36 were equal to Blender through the reduction before the fix and are after it (the eight over the size
    limit were run for this, with both builds).
  - **Verified:** the recipe alone on four copies of its source (the one from before the re-fuse and three re-fuses of
    that day), equal through all five stages with a byte-identical GLB each time, the native kernel and the managed
    code both on the failing copy; the whole drill with Blender live, default sample: 196 of 206 jobs equal, 10 left by
    name as before, no failure; with every recipe (`FULL=1`) and the new fixture: 205 of 215 equal, 10 left by name,
    157 exported files byte-identical; 3,173 unit tests.
  - **A trap met on the way:** the drill reads each source twice, once in Blender and minutes later in C#. The model
    was re-fused between the two in one run, and the drill reported a stage 1 difference on it (3,031 vertices against
    12,843 on one part) that was two different files, not a defect. The run was repeated on a recipes folder whose
    Roberts source is a copy. The drill itself does not guard against this.

- **A damaged pack.json keeps the models after the damage (2026-11-24).** Recorded as not fixed by PR #315, asked
  for by the user the same day.
  - **The defect:** when a pack does not parse, `ParseModels` reads one object per model, found by counting braces
    outside strings (since 2026-08-23). One closing quote or brace missing in one model swallowed every model after
    it into that one, and a `"models" [` that lost its colon left nothing to count. A hand-edited pack with one lost
    quote kept the models above the edit and lost every unit below it.
  - **Measured on the reference pack (51 models), each model damaged in turn, 205 damaged copies:**

    | Damage | Copies | Models read right, before | Now |
    |---|---|---|---|
    | a model's closing brace lost | 51 | 1,326 of 2,601 | 2,601 |
    | a model's opening brace lost | 51 | 1,275 of 2,601, and 102 entries that are no model | 2,601, none |
    | the closing quote of a model's `pawnDescription` lost | 51 | 1,326 of 2,601 | 2,601 |
    | the closing quote of a model's last string lost | 51 | 1,326 of 2,601 | 2,601 |
    | `"models": [` without its colon | 1 | 0 of 51 | 51 |

    "Right" is all 120 values of the model equal to the same model read from a copy whose structure is intact (the
    one field the lost quote damages left out, so 119 for that model in those copies). The undamaged pack, and a
    copy with only a doubled comma, read the same before and after, value for value.
  - **The fix (`UniversalInject.RegistryEntryTexts`, shared with the district fallback):** the brace walk stays the
    first choice and is not changed. It is checked by a count: the array's text is searched for `"resourceName"`
    keys, the keys are sorted into the objects they stand in, and the walk must hand back at least as many objects
    carrying one. When it hands back fewer, each model is the object AROUND its key - back to the brace that
    encloses it, forward to the next model or the array's end - found without regard to strings, since they are
    what is damaged. A warning names the count. Field recovery in a document that parses uses the model objects
    already selected by Newtonsoft.
  - **Array boundaries (review of PR #319):** structural recovery selects the root registry array even when
    metadata or a comment uses the same name. A closing bracket followed by a sibling property can also bound
    the last entry after a lost quote, keeping fields from the tuning table out of the recovered model.
  - **What the recovery must leave alone** took four versions. Two were stopped by review before a push, the third
    was pushed (PR #319, commit 910bae4e) and reviewed again:
    - The first ended the walk at any `]` that closed nothing, so a model whose `skel` lost its `[` cost every model
      after it (1,225 of 2,450 other models read right on the pack as it then was, against 2,450); and it took a
      second `"resourceName"` in one model for a second model (475 of 11,864 generated documents with sound braces
      went through the recovery, which ignores strings).
    - The second trusted the `]` at which the walk stopped whenever it stood right behind a closed entry. A district
      holds a `parts` array of objects; after one stray `}` the walk closes the district early and meets the `]` of
      `parts` exactly so. 250 of 3,497 one-character deletions and insertions of the live district registry lost
      every later district.
    - The third, the pushed one, was measured on single characters and five kinds of damage. Its review damaged
      copies of the real files the way a hand does (a line deleted, two lines swapped, a block commented out,
      merge markers, smart quotes: 64,773 copies of the pack and 1,643 of the district registry), reread the code
      blind, and audited every number written here. It found: a remark that quotes a name between two models
      (`}, # old: "resourceName": "Tank1"`) became a 52nd model with every value at its default; a model written
      name-last that lost its opening brace gave its keys to the model above; a brace inside a string between two
      name keys of one model sent a file with sound braces through the recovery and made a ghost model; an
      unpaired `[` inside a string ("Gun[0") dropped the intact model behind it; two adjacent lines deleted at the
      end of a model (the `]` of its last array and its `},`) still lost every later model without a word, as
      before the fix; a quote lost in the `"resourceName"` key of the last model but one still read the last model
      under its own name with the other one's pawn and skeleton, as before the fix; a parked array that lost its
      `[` moved the models array's end and came to life; `"models"` followed by 20,000 spaces took 5 s; and five
      statements and four denominators in these documents were wrong.
    - **Now.** A name with no brace around it is an entry only when its own closing brace, other keys or a comma
      follow it before the next object; such an entry begins behind the closing brace of the one above. Two name
      keys are one object's also when the only brace between them stands in a string. An object behind an open `[`
      is that array's element only when a `[` or a comma stands before it and no brace since closed the entry. A
      name key that lost a quote is counted, and its entry is not read. The walk's `]` is the array's end when no
      `[` is open before it and no object stands right behind it, unless the walk read a string over a line end.
      The pattern for the array's key is linear.
    - **Measured on the final code**, old reader (master) against new:

      | Check | Result |
      |---|---|
      | the brace walk, generated documents | identical on 39,945, and on 329,742 fuzz documents |
      | documents that parse | read the same: 12,093 + 8,108 generated, 44,162 + 551 hand-edited copies |
      | generated documents with sound braces that take the recovery | 10 of 11,864 (models), 8 of 7,880 (districts); the pushed version 2 and 0 |
      | 64,773 hand-edited copies of the pack, 20,611 of them not parsing | models read right: 3,135,101 before, 3,269,534 now, of 3,303,296; entries that are no model: 3,225 before, 1,666 now |
      | the same copies against the pushed version | none worse, 205 better |
      | 7,107 damaged copies of the pack (one and two characters, cuts) | none gives back fewer right models, 4,731 give back more |
      | 4,031 one-character damages of two test packs | right wherever the old reader was (1,724), better in 1,056, worse in 1 |
      | the live district registry, outside the array's own key: 3,497 one-character deletions and insertions and 133 cuts | none gives back fewer right districts, 4 give back more |
      | the same, 5,819 double damages | 1 gives back fewer, 42 more (the pushed version: 32 and 14) |
      | 1,643 hand-edited copies of the district registry, 1,092 not parsing | 34 give back fewer right districts than the reader of PR #315 (the pushed version: 46), see below |

      The 18 documents with sound braces that take the recovery each hold an object that carries the name key
      inside a model or a district, beside brackets and braces inside strings; no key of the schema holds such an
      object. 153 of the hand-edited pack copies count as worse than before by a script's rule and are not: the old
      reader was "right" there by reading a damaged model's values under the next model's name. On a generated set
      with hand-written key order, brackets and braces inside strings and nested names, single deletions that cost
      an untouched model fell from 4,276 (pushed) to 3,792 of 62,490, and ones that hand a model another object's
      value rose from 271 to 377.
    - **The 34 district copies** against the reader PR #315 had for a day, which read from each `"district"` key
      to the next: 18 damage the array's own key (the decision below); 8 are two or three adjacent lines deleted
      inside or right behind a district's `parts` (the next district reads exactly like one more part); 4 lost the
      `}, {` between two districts or wrote the array's key twice with an empty one first, and now say so in the
      log; 4 are a remark holding `} ]`.
  - **Also fixed:** the last model of a pack without its closing brace ran past the array to the end of the file,
    and a key it did not write was read from the arrays after it (a model without `scale` took the first
    `unitScales` rule's). It ends at the array's `]`.
  - **No other object's values.** A model whose `skel` lost its `]` ends at the next model, and the models after
    it are read (the pushed version lost them). An object with a name key that really is an element of a model's
    own array ends the model there: what the model did not write stays at its default.
  - **What the log says now.** Beside the count of the recovery: how many `resourceName` keys stand inside a model
    that already has one and were passed over (two models that lost the `}, {` between them read as one, and
    nothing tells that from a name written twice); how many entries were not read because a quote of the name key
    itself is lost; and, when no model was read, how many names the file holds outside a readable array (the
    array's key misspelled, or written twice with the empty one first).
  - **Nothing without the array, and it says so.** A pack whose models array is renamed, absent or not an array
    (`"Models"`, `"models_off"`, a bare array, `"models": {`, `null`) loads no models when it parses. It loads none
    when it is damaged either, and the warning above asks whether the key is misspelled. Reading models from
    wherever a name stands would bring a parked array to life on the day a comma went missing.
  - **The district fallback uses the same function,** in place of the version it got earlier this day (PR #315),
    which read from each `"district"` key to the next. Three things change for it. Keys a hand wrote BEFORE the
    name stay with their district (they went to the district above). An object after the array that carries a
    `"district"` key is no district (it was one: an empty `districts` array beside a parked one loaded the parked
    districts). And a registry with no `"districts"` array recovers nothing and says why, where the earlier version
    read districts out of such a file: 17 of the 19 one-character damages to the array's own key in the live
    registry, and 70 of the 87 double ones, now load no district. The live registry, its backup and the corrupt
    backup of 2026-08-20 read the same.
  - **Tests (`Tests/ModelFallbackStructureTests.cs`, 85 cases, and 18 more in
    `Tests/DistrictRegistryParseTests.cs`; the suite is 3,124):** damages after which every model must come back
    with its own pawn, scale, guids and position - seventeen to a three-model pack shaped like the Factory's, each
    held to the way it is read (braces or recovery), and the hand edits of the third review - and files the
    recovery must leave alone: an unpaired bracket in a model, a second name key in one model (eight kinds, three
    of them behind a brace in a string), remarks that quote a name, brackets inside strings, arrays beside the
    models array, a district with `parts`, and ten documents without a models array. 68 defects planted in the final code are each caught by a failing test.
  - **Not handled** (each measured or constructed, [Review-Backlog](docs/Review-Backlog.md)): a model WITHOUT a
    `resourceName` is not found in a damaged structure; three adjacent lines deleted at a model's end (the next
    model reads like an element of a mixed array); a bracket typed for a brace (123 give back one right model fewer (the damaged model itself) and 1,289 more, of 4,404 on the reference pack; 19 of 120 on the
    district registry, the pushed version 51); a remark that carries further keys or stands inside a model above
    its name; a file without line ends that lost two quotes in one district.
- **Model Fuser: mirrored parts the fuse turned inward lead the status (2026-11-24).** Reported by the user on the RSS
  Centurion, the same afternoon as the weld dial below: "in the fuser the space between the upper row of secondary
  guns and the heavier lower secondary guns is displayed correctly but in the vehicle lab it becomes partly
  transparent".
  - **Three causes were open** (a part marked X, the fuse turning a surface, the source wound that way), so every
    spot was attributed by a ray census: rays from both sides at 113,662 cells, in the source and in the fused file, a
    cell solid when any face at the first hit faces the ray. Parts marked X: 26 cells. The source read with the glTF
    rule (mirrored nodes reversed): 9,324 see-through. The source as stored: 5,136. The user's fused file: 6,525.
  - **The cause:** this file stores its mirrored parts already facing outward, and the fuse reversed them as glTF
    asks. The fuse's own report said so, for groups A and E (9 and 8 parts), in the console and the report file. The
    box **Check mirrored parts** was unticked. The Fuser's preview draws the source as stored, without the reversal,
    which is why the wall was solid there and gone in the Lab.
  - **Measured with the box ticked:** 5,109 see-through cells on the whole ship; in the casemate area 15.8% against
    23.4% with it off and 13.4% in the source as stored. Headless renders of both sides with back faces culled: off,
    the wall between the gun rows missing on two casemates, as in the user's screenshot; on, every casemate solid.
    The user fused with the box ticked and confirmed; that file is byte-identical to the drill's box-on output.
  - **What was wrong with the tool:** with the box off only a group that holds the evidence itself warned: two
    groups. Comparing the box-off and box-on files triangle by triangle, the box turns 19,564 faces in seven groups
    (A, B, D, E, N, S, U); the casemates' group U, 5,726 faces, was not one of the two - it has no mirrored part
    welded to a plain one.
  - **The change** writes no different byte. With the box off, `FuseGroups` pools the groups' evidence as it does
    with the box on (jobs that share the setting, which is what the window sends) and gives each group the box would
    act on two numbers: the parts whose reversal the box would undo (`Result.MirroredCheckWouldUndo`), and the parts
    and faces STILL reversed in what was written (`MirroredStillReversedParts/Faces`). A face removed as a hidden
    twin contributes to neither count. Faces retained as a doubled pair contribute to the total output of their
    part when deciding whether a majority of its nondegenerate faces are reversed. The window lists groups with
    reversed faces, most faces first. Groups with evidence against the pooled verdict follow their own evidence.
  - **A review by a second agent changed it before the push.** The first cut announced the parts the box would
    un-reverse as "facing inward": 846 parts in 18 groups on this ship, where the box changes seven. The winding
    passes turn many of them back by themselves; two mirrored closed boxes were announced as see-through in an output
    the box would not have changed by a byte. Hence the second count, taken at the end of the passes.
  - **Proved by:** on the ship, the still-reversed count names eight groups and 21,076 faces against the seven
    groups and 19,564 faces the box actually turns: equal in A and N (450, 66), within a quarter in D, S, U and E (7,406/7,003, 6,202/5,154, 5,246/5,726, 16/20), 1,636
    against 1,145 in B, and one group named that the box leaves as it is (W, 54 faces) - the passes run differently
    once the start changes, so the number is what is reversed in the file, not a promise of what the box turns. The
    parts the box would un-reverse equal the parts it does un-reverse in 23 of 23 groups; the outputs of the build
    before and after are byte-identical, box off and box on. Fixtures, each checked against the faces as written: a
    group that holds the evidence and one that cannot see it; closed boxes the passes turn back; a follower with a
    little evidence of its own; a group that sees the answer and still has faces reversed; a file stored the standard
    way; a group with contrary evidence beside one that proves the nine-in-ten verdict stood. Nine planted defects,
    four of them the reviewer's, fail at least one test each. **Not done:** the remaining 5,109 cells were not broken
    down (they are at the source's own level); the box is still off by default, as the user asked on 2026-09-19; the
    window was compiled, not opened.
- **Model Fuser: a weld that flattens parts says so (2026-11-24).** Reported by the user on the RSS Centurion, a
  pre-dreadnought of 2,164 parts in 23 fuse groups: "something weird is going on with Group U after fusing, where it
  gets all messed up", then "group K is missing", then "the chains are also missing".
  - **The cause was a dial nobody had seen.** The fuse report's first lines: `weld: 2.288 permille`. The 23 fuse
    reports before it on the same machine, Teutonic to Hunley, all say `weld: 0`. The slider sits below the 600-pixel
    preview, is serialized with the window, and so carries from ship to ship. The user fused a second time while this
    was being diagnosed and got the same file: the dial was still out of view.
  - **Why it hit small parts hardest.** The weld distance is the dial times the **group's** longest extent (the
    tooltip and the report said "the model's"). Group U is small parts spread along the whole ship: 5,252 long, so it
    welded within 12.0, and its parts are 11.8 thick. Group K, the davits: 2.09 against tubes 5.5 across.
  - **Measured, weld 0 against 2.288‰, same source, same groups** (surface = sum of triangle areas as written). C,
    the chains: 156,344 to 0. K: 43,094 to 1,532. U, as grouped when reported (111 parts): 14,324,974 to 13,077,506
    with 33,431 of 38,205 faces at zero area. Of the 23 groups, 20 lost faces, four kept no surface at all (C, J, R,
    W), three were untouched (E, F, Z: 0 faces, 100.00%). Headless renders of both outputs: clean at 0; at 2.288‰ the
    user's screenshot, shards along the casemates and no railings, davits or rigging. The fuse at 0 took 4 s for the
    23 groups, at 2.288‰ 143 s. The user then fused at 0 (report: `weld: 0`, 0 faces collapsed) and confirmed the
    ship.
  - **The count that was there understated it.** The summary's "face(s) smaller than the weld kept collapsed" said 652
    for K. It counts a face whose three corners weld into one class; a face has no area as soon as two do, and that was
    7,148 of K's 7,212.
  - **The change** does not alter what a fuse writes. `GlbDisconnectedParts` measures each group's surface on the
    authored positions and on the welded ones (the positions the writer uses) and counts the faces that had area and
    have none, per group and per part; faces two corners of which coincide already (flat at dial 0) are left out.
    `WeldDamaged` is true for a non-zero dial when a hundredth of the faces are flattened, a hundredth of the surface
    is lost, or one part lost half its faces or half its surface, and the group then carries a warning naming up to
    five such parts. Surface gained is not a sign: two plates pulled together across a real gap both grow. The window
    shows a warning box with **Set to 0** under the dial whenever it is above 0, names the weld on the Fuse button, and
    leads the status with the groups concerned, the six worst first (worst = the smaller of surface kept and faces
    kept).
  - **A review by a second agent changed it before the push.** The first cut judged by shares of the group only: a
    davit of 80 faces beside a 20,000-face deck was flattened whole and passed in silence (0.4% of the faces, 0.04%
    of the surface) - hence the per-part rule. It blamed the dial for faces flat at weld 0, so a dial typed below a
    millionth wrote weld 0's bytes and was told to set the weld to 0 - hence the coincident exclusion. It sorted
    "worst" by surface alone, which put a group stretched into shards last. And its wording said parts "thinner than
    the distance", which K contradicts (2.09 against 5.5 across): what matters is the spacing of a part's vertices.
  - **Proved by:** the final guard on the real ship, on the groups as the user had left them by then (U 117 parts):
    20 groups flagged at 2.288‰ with a warning each, 409,086 of 472,105 faces flattened, parts mostly gone in 17 of
    them (all 239 of C, all 14 of K, 116 of 117 of U); none flagged at 0, no face and no part. Fixtures: a tube
    welded wider than itself (80 of 80 faces where "collapsed" says 0), narrower than itself and at 0; the davit
    beside the deck; two overlapping plates (a tenth of the surface, no face); a sliver flat at 0; the gap test
    (surface 2.0 to 2.3, no warning); two groups through `FuseGroups`, one distance each. Three planted defects (a
    mostly-gone part not deciding, coincident faces counted, the surface branch removed) fail two tests each.
    **Not done:** the dial still scales with the group and still persists between ships; a per-group or absolute
    distance, or a reset on a new file, would be a change to the fuse's inputs and is left for a decision. The window
    itself was compiled against Unity's assemblies, not opened; its dial label is longer than the label column and is
    probably cut off there, as the old one was.
- **The regex readers take a number however it is spelled, and the fallback's `idleAltInterval` default is the
  schema's (2026-11-23).** Found by the review of the culture PR, whose fraction test passes because a plain decimal
  was always read right.
  - **The defect:** the fallback of `ParseModels` read floats with two patterns copied from dial to dial.
    `-?[\d.eE+]+` has no `-` inside: on 23 dials `1.5e-2` stopped at the `e`, the parse of `1.5e` failed, and the dial
    came back as its default. `-?[0-9.]+`, on eleven dials, has no exponent: `1.5e+2` and `1.5e-2` both read 1.5. The
    first pattern also sat in the district fallback (`footprintMeshFlatHeight`) and in the pack tuning table's
    `scale`, which is read by pattern on the main path: a rule with `"scale": 2.5e-1` was dropped without a word.
  - **When the fallback runs:** when the document does not parse as JSON, and also when it parses and no entry can be
    mapped (a one-model pack with one refused value), or when `models` sits under a wrapper key.
  - **The fix:** one pattern, `UniversalInject.JsonNumber`, in those three readers (40 captures, 38 of them in
    `ParseModels`: 39 floats and the integer `attackRepeats`, which shared the first pattern). It is lenient on purpose: these readers exist for a file a hand has damaged, and the number is
    often the damage. It reads the number a token starts with: a sign of either kind, digits and points, an exponent
    when it is complete. `+1.5` reads 1.5, `0.5f` reads 0.5, `2.5em` reads 2.5.
  - **Also:** a number in quotes is read (the JSON parser takes `"0.5"` for a float; the fallback never matched one).
    In `position`, a suffix on x or y no longer costs the whole vector. District recovery now reads one object at a
    time from the `districts` array. Omitted or unreadable fields use that district's defaults, and later values
    stay with their own districts.
  - **District recovery when the braces cannot be trusted (2026-11-24):** one object per district is found by
    counting braces, so a closing quote or brace missing in one district swallowed every district after it, and a
    damaged `"districts": [` left nothing to count. Measured on three districts: 1 and 0 recovered, where the reader
    before it (values paired by position) still named all three. The reader now notices (fewer
    named objects than names in the text) and reads each district from its `"district"` key to the next one: all
    three come back, each with its own values. Six such damages are held by
    `Tests/DistrictRegistryParseTests.cs`; four plants in the new code are caught. On the live registry, its backup
    and the corrupt backup of 2026-08-20 the three versions of the reader give the same result. (Replaced the same
    day by the reader shared with the model fallback - the entry above - which also takes back the recovery from a
    registry that has no `"districts"` array.)
  - **A second fix in the same lines:** a pack that needed the fallback and left `idleAltInterval` out got 0 (the
    idle-alt one-shots off) where the JSON path gives the schema's 25. Reviews carried it from 2026-10-12 on; the Review-Backlog had
    marked it fixed on the strength of the JSON path alone. A quoted `"0"` still reads 0.
  - **The first version of this fix was wrong, and the review caught it:** it refused any token that was not wholly
    a number. `+1.5` and `0.5f`, which the old patterns read, came back as defaults, and in the district reader an
    unread height shifted every later district's height by one. It was never merged.
  - **Tests (`Tests/RegexFallbackNumberTests.cs`, 59 cases; the suite is 3,021 with PR #314 merged in):** every float a pack can set, and
    `position`, in fourteen spellings against the runtime's own parse and the JSON parser; six spellings that are not
    JSON; four things that are not numbers; quoted numbers on both paths; `idleAltInterval` with a value that is not
    a number; a parseable document that still takes the fallback; every float dial left out; the district fallback,
    its spellings and its alignment over three districts; the unit-scale rule; `attackRepeats`; one unreadable
    number of `position`. `PackTuningLegacyParityTests` loses
    its `1e-3` row, which held the parser to the legacy loop's defect, and gains it as a second intended divergence.
  - **Old against new, token by token:** over 602,118 tokens (floats over the whole range in five spellings, and
    about 4,500 hand-made shapes) all 597,675 valid numbers read right, where the first old pattern was wrong on
    151,207 and the second on 270,819. Nothing an old pattern read correctly is lost. The one class that went from
    a read to the default: a number past a float's range (`1e39`), which the second old pattern read as 1.
  - **Planted in the fixed code, fourteen defects, all caught:** the lookahead back, the leading `+` removed, either
    sign of the exponent removed, a lower-case `e` only, an exponent without digits accepted, the quotes removed,
    `position`'s comma strict again, `turnRate` and `soundVolume` back on their old patterns, the default back to 0,
    the district capture not optional, the district reader and the tuning table back on the old pattern.
  - **On the real data:** nothing changes. ENC's `pack.json` (50 models) holds no number in exponent form and names
    `idleAltInterval` on every entry. The old and the new readers were run over the source pack, the deployed pack,
    the live district registry, its backup, and a corrupt district backup of 2026-08-20 that only the fallback can
    read: the dump of all five is byte for byte the same. Through the fallback (forced by breaking a copy) the pack
    reads as through the JSON parser: 1,700 dial floats, 150 numbers of `position` and 150 integers, none different
    (a reviewer's count, on 50 models).
  - **Not fixed, recorded in the Review-Backlog:** neither path clamps an extreme value (a `scale` of `1e-30` is now
    read by the fallback as the JSON path always read it); the JSON path reads `1e39` as Infinity where the fallback
    gives the default; the integer dials read `3.0` as their default.
  - **Needs a plugin build and deploy** to reach the game (`tools/deploy-plugin.sh`); not done by this PR.

- **The unit suite runs under a comma-decimal culture on every machine (2026-11-23).** From the critical review of
  that day: the suite took the machine's culture, so a dropped `InvariantCulture` failed on the author's Dutch machine
  and passed on CI's en-US runner.
  - **Measured by the review:** of 15 production files whose `InvariantCulture` → `CurrentCulture` plant failed the
    suite under nl-NL, 12 passed it under en-US.
  - **The change:** `Tests/TestBootstrap.cs` (the module initializer that already seeds `Plugin.Log`) sets `nl-NL` as
    the default culture of every thread in the test domain. The environment variable `HAF_TEST_CULTURE` runs the
    suite under another culture. Its name must be one the runtime lists, as written: Windows makes up a dot-decimal
    culture for any well-formed tag, and under `xx-YY` or `en-UK` the first version of this change ran the whole
    suite green (the PR's review). Any other name now fails the run, and the output says why at `dotnet test`'s
    default verbosity. The push gate removes the variable, in any spelling of its name (PowerShell's
    `$env:haf_test_culture` reaches bash in lower case), before its own run of the suite.
  - **From outside (`Tests/test_culture_override.py`, in the gate and in CI):** a run of `dotnet test` with a listed
    name passes under it, and with `en-UK`, `xx-YY` or `nl_NL` fails and prints the sentence. A module initializer
    that swallowed the refusal passed all 2,923 tests (the PR's second review); no test inside the assembly can
    see that.
  - **New tests (`Tests/TestCultureTests.cs`, 15 cases; the suite is 2,923):** the forced culture, the instance and
    not only its name, is in force on the test thread, a new thread, a thread-pool worker and a parallel loop; the
    default is comma-decimal; an unlisted or misspelled name is refused; and every float a pack can set (the shared
    schema's, the plugin-only `rotorSpinSpeed`, and `position`) reads a fraction the same through the regex fallback
    of `ParseModels` as through the JSON parser. Until now no test gave the fallback a fraction.
  - **Planted:** `CurrentCulture` in the fallback's `scale`, `turnRate`, `rotorSpinSpeed` and `position` reads: each
    fails the suite under the default culture and passes under `HAF_TEST_CULTURE=en-US` (what CI saw before). With
    the bootstrap's culture line removed, the two thread tests fail on the author's Dutch machine too (the first
    version compared names, and both cultures are called nl-NL there). With the listed-name check removed, the five
    refusal cases fail.
  - **The whole suite passes** under nl-NL (the default), en-US and tr-TR, and in the PR's CI. CI now prints the
    runner's own culture before the tests, so that a pass on a dot-decimal machine is in the log.
  - **Found by the review, not fixed here (a runtime defect, in the Review-Backlog):** the regex fallback does not
    read a number in exponent form whole. On 23 float dials `1.5e-2` comes back as the default; on the other
    eleven it reads 1.5, as `1.5e+2` does.
  - **Not covered:** the `muzzleOffset` and `handPropAngles` strings (parsed inside the injection code, not in a
    function a test can call); what the code FORMATS (five `InvariantCulture` plants in formats passed the suite:
    the roughness value the F8 window writes back to the config, a cache key of the `.max` reader, a validator
    warning, a report's size and a log line); and culture-sensitive casing: the default culture is not Turkish.

- **The push gate runs the TechRequireAll game drill (2026-11-23).** From the critical review of that day: the unit
  suite holds the pure rules (`TechRequireAllRules`), and the hook bodies in `Patches/TechRequireAllPatch.cs` (the ALL
  rule in the state update, the locked enqueue, the cascading removal's guard) were run by
  `tools/tech_requires_all_game_drill.sh` alone, which no gate ran.
  - **Measured on master 3149f65:** with `names.Length < 2` changed to `< 3` in `StillLocked` (a technology with two
    prerequisites unlocks on either one), 2,908 of 2,908 unit tests pass and the drill fails four checks.
  - **The step:** `tools/check.sh` runs the drill in the push mode, last on the lane. It reads the installed game's
    `Managed` folder (`HK_MANAGED`, default the Steam path) and needs neither Unity nor Blender. Without the game it
    SKIPs, and a SKIP fails the push unless `HAF_ALLOW_SKIP=1` (the gate's rule for every missing prerequisite). CI
    has no game and does not run it.
  - **Why last on the lane:** the script builds the plugin itself, so it judges the tree being pushed. The buffer
    hook drill builds the same project the moment the drills start; the two builds at once, with a recompile forced
    in every round, failed one round in ten on each other's files (measured in the PR's review). At the end of the
    lane nothing else builds the plugin. The lane is the gate's longest path, so the gate is about 5 s longer.
  - **A wrong folder is named:** `HK_MANAGED` pointing at a folder without one of the three game assemblies the
    drill loads by name (the game's root, an empty folder) fails with a sentence that says so. Before, the drill died
    on its first load with a `FileNotFoundException`; a folder that holds those three and lacks the rest still does.
  - **The stage is the script's:** the first pass runs with `HAF_DRILL_STAGE=full` whatever the shell exports. With
    `load` or `nolist` left over from a hand run the script printed PASS on 12 or 24 checks instead of 47 (the PR's
    second review).
  - **A game update can fail the push:** if an update changes a hooked method, this step fails on every push until
    the hooks follow. That is also when the feature is broken in the game.
  - **The temp sweeper owns the drill's config folder** (`haf-techall-drill-<guid>` under `%TEMP%`): the drill
    removes it at exit, and a killed drill left it for good.
  - **Checked:** the drill passes on master and fails (rc 1, four checks) with the plant; `HK_MANAGED` pointed at a
    missing folder exits 3 (SKIP), at an empty folder and at the game's root exits 1 with the sentence;
    `Tests/test_parallel_gate.py` requires the step in the push and all modes, on the lane and last, with exactly
    its command, and its absence in the parity mode, and fails with the step removed, started beside the drills or
    its command replaced. `Tests/test_tech_drill_script.py` (5 tests, in the gate and in CI) holds the script's
    statuses without the game; `Tests/test_temp_sweep.py` holds the sweeper's new name.
  - **What the drill itself does not hold** (planted in the PR's review: 11 of 18 hook plants fail the drill, 7
    pass it, 5 of those matter in the game): see [Review-Backlog](docs/Review-Backlog.md), *Five hook behaviours
    the game drill does not hold*. The gate now runs the drill as it is; widening it is separate work.
  - **Not checked:** the Mono run of the drill (`HAF_DRILL_MONO`) is not part of the gate.
- **Vehicle Lab: Wheel centre, for a screw that wobbles (2026-11-23, PR #314).** Reported by the user on the H.L. Hunley
  submarine: "there is a problem making the screw rotate correctly, the middle of the axis is way off when rotating".
  - **Measured first.** The Lab puts a wheel bone at the middle of the wheel's bounding box. The Hunley's screw has
    three blades (0.60 wide, hub radius 0.067). In the GLB the user generated, `Wheel_00` sat at (-0.041, 6.006, 0.258);
    the hub, fitted as a circle on its own vertices, is at (0.00, 0.316) across the shaft. That is 0.072 apart: the hub
    orbited by more than its own radius. An odd blade count does this to every screw - one blade points up, two point
    down and out, and the box is not centred on the shaft. With an even count the box is centred.
  - **Three candidates, measured on that part** against the fitted hub: the box centre 0.072 off; the centre of the
    smallest circle around the part 0.014 (the three tips do not lie on one circle); the area-weighted centroid of the
    surface 0.006. The centroid of a shape that maps onto itself under a turn about its axle lies ON the axle, whatever
    the blade count, and does not depend on how finely the surface is cut into faces.
  - **The setting.** *Spin — wheels & tracks* ▸ **Wheel centre**: *Box centre (round wheels)*, the default, which every
    earlier recipe bakes exactly as before; or *Surface centroid (screws, propellers)*. Saved in the recipe as
    `wheelCentre`, sent to the script as the tagged argument `wheelcentre=area`. It is a choice, not a detection: whether
    a part is a screw is something the user can see and a threshold can only guess. It is one setting per model and
    covers every part marked Wheel; rotors keep their hub. The parts are grouped into wheels as before and the
    centroid is taken per wheel, over EVERY part of it (Box centre reads only the biggest part, the anchor). So the
    screw must come out as one wheel: a screw that is one part does; a propeller cut into separate blades does not -
    the biggest part is a blade, the others lie outside its reach, and each blade becomes a wheel of its own
    (`4 wheel part(s) clustered into 3 wheel(s)`) - join it in the Model Fuser first. Only the pivot moves, and only
    across the axle - along it the anchor's box centre stays. The clustering, the axle direction, the rolling-contact
    radius and the tread's wheel geometry still read the box; a tread's wrap bones and the spoke-symmetry snap of a
    ground wheel's degrees read the bone and follow it. Greyed out on the source-skeleton fast path, where the
    source's own bones are the pivots and the tag is not sent.
  - **Both routes.** `vehicle_rig.py` and the C# port sum the area of the same triangles the exporter uses.
    This keeps a concave face's contribution inside its boundary. Generate shows
    `VEHICLE wheel centre: Wheel_00 at its surface centroid (0.005,6.006,0.312), 0.071 from the box centre` in its
    status box; a wheel with no surface area keeps its box centre and says so there (`*** WARNING: wheel centre`).
    Verify notes that the positions it lists are box centres.
  - **On the Hunley:** the bone in the generated GLB is now at (0.005, 6.006, 0.312), 0.006 from the fitted hub (was
    0.072); the same recipe without the setting gives the user's GLB's bone to the digit.
  - **Held by:** the vehicle_rig drill (Blender against the C# at all five stages and the exported GLB byte for byte)
    on the Hunley with and without the setting and on eight new fixtures - `fx_r_wheel_centre` (a three-bladed screw
    whose box centre is 0.19 off its shaft, a fan of a hub and one blade with the blade listed twice, a rotor that
    must stay), `_box` (the same model without the tag), `_x` and `_z` (a forced axle), `_flat` (a wheel of one
    zero-area triangle), and the setting on live tracks, where the tread's wrap bones copy wheel bones that no longer
    sit at their anchors' box centres: `fx_r_tracks_centre` (the nine carriers), `fx_r_tracks_hybrid_centre` (the
    conveyor's link bones) and `fx_links_centre` (rigid links). The drill fails if one of the eight is left to
    Blender by name or the C# never takes the branch. Measured on a scratch project holding the two Hunley recipes
    (the full recipe set ran in the Blender parity run): 179 jobs, 173 equal, 6 left to Blender by name, none of them
    a wheel centre fixture, 125 exports byte-identical; unit tests that take their
    expectation from the shape - the bone ON the shaft for 2, 3, 4, 5 and 7 blades, a two-part cluster against areas
    worked out by hand, a four-corner face against its two triangles - in C# and for the script's helper in Python.
    Twelve planted defects (the tag ignored, every triangle weighing the same, the centroid on every axis, a rotor
    moved too, only the anchor part weighed, the tag sent on the fast path, any `wheelcentre=` value accepted, the
    bone's tail laid from the box centre; four in the script's helper) each fail at least one of those tests. The
    first round caught eleven: the test screw's first blade stood at 90 degrees, which leaves the box centred in x,
    so a tail laid from the box centre passed. The screw now starts at 20 degrees, off the shaft on both axes.
  - **Review before the merge (two reviewers on a scratch copy, by execution).** No input was found on which the
    script and the port differ: 17 further fixtures of the reviewer's own were equal through the export (animated
    and reduced wheels, mirrored nodes, a Z axle, point and line wheels), and a probe of 40 centroids and 30 stage
    runs gave the same bits on .NET and on Unity's Mono. Found and fixed: (1) the docs said a propeller cut into a
    hub and separate blades "works too" - it gives one wheel per blade (the fixture's fan had the HUB as its biggest
    part; a real propeller is the reverse); the claim is replaced by the rule above. (2) The zero-area warning was
    not of the shape the status box shows, and neither was the line that says where the bone went: both are shown
    now. (3) A part listed twice in the wheel names weighed double and moved the pivot (0.07 on the reviewer's
    model): a name counts once, in the script and the port. (4) "Never the speed" was wrong: the symmetry snap reads
    the bone - on the reviewer's ground wheel with a large off-axle part the snapped 60 degrees became 80, three
    screws kept theirs; tooltip and docs now say what follows the bone. (5) Verify printed box centres as "the bones
    Generate will build": it says so under the setting. (6) No fixture had a Z axle under the tag and the last road
    wheel had no shard (`fx_r_wheel_centre_z`; a lug on RoadR). Ten more plants from the review, each now caught: a Z
    axle taking the centroid along it, a part listed twice, the line's digits, the warning's shape, and in the script
    the head never moved, the tail from the box centre, only the anchor weighed, the world matrix dropped. One of my
    own new tests did not discriminate at first (both parts listed twice leaves the centroid where it is).
  - **In the user's Vehicle Lab (2026-11-23, the PR branch):** Wheel centre set to Surface centroid on the Hunley,
    Generate on the C# route - the status box showed `VEHICLE wheel centre: Wheel_00 at its surface centroid
    (0.005,6.006,0.312), 0.071 from the box centre` and the user's verdict on the preview was "yes it worked".
  - **Saved recipe check.** The Hunley's recipe with `wheelCentre: 1` was loaded and generated through the Vehicle
    Lab in batch-mode Unity. The C# route exported successfully and the status box reported the expected pivot.
  - **Not checked:** nothing was looked at in the game. Rotors, the gun and the turret keep their box-based pivots.
    On a tracked vehicle the two routes agree, but whether a tread still LOOKS
    right is not measured: its path is fitted to the wheels' boxes while its wrap bones follow the moved wheel bones.
    With spin disabled the control is greyed with the rest of the section but the tag is still sent (the bone's
    place does not depend on the spin).

- **Tech Tree viewer: a technology's title, description and image (2026-11-22, PR #309; the review's fixes in the PR after it).** Asked for by the user:
  "edit more, starting with the tech title and description and the ability to change the tech image".
  - **Where they live.** All three are in the technology's UI mapper (inherited from `Amplitude.UI.UIMapper`). In
    ENC's mappers file (215 mappers on 2026-11-22) 88 titles and 86 descriptions are localization keys
    (`%Technology_Era2_08Title`, the game's own text) and the rest the text itself. The image is an entry of the
    Images list: the card (`TechnologyScreenItemBackground`) and the "technology completed" notification and banner
    tooltip (`TechnologyPopupBackground`), the same image in every ENC mapper (and in 94 of the game's 99). The
    third entry, `Picto`, is used by no game screen and is not touched.
  - **In the side strip:** a Title field and a Description box that show the text as the game does (a key
    translated), and an Image field for a picture of the project, with **Same as…** for the image of another
    technology (which can be one of the game's own) and **Own** to go back to the saved one. Staged like a
    position; the card shows the staged title and image at once. Save writes them into the mapper, the image into
    both of its entries.
  - **Keys.** Typing the translation or the key back is no change: the key stays. A typed text replaces the key,
    and the game then shows it in every language (the side strip says so). A typed text starting with `%` is a key
    to the game (`TextUtils.Localize` tests the first character): the side strip names its text, or warns when the
    project knows no such key (the game shows the key and logs an error).
  - **Pictures reach the game through the mod's asset bundle only.** The game finds a mod's picture by its GUID
    in the bundle (`Amplitude.Framework.AssetDatabase`), and the bundle takes what the project's
    `AssetBundleBuildSettings` filters say; a mapper's GUID ints do not pull a picture in. ENC's settings take
    textures from `Assets/Resources` only. The window reads the build settings and warns when a picked picture
    is not taken (the game would show a placeholder). A texture inside another file (a font's) is refused.
  - **Critical review (three reviewers, 2026-11-22):**
    - The game's code: plain text is shown as is everywhere a technology's name or description appears; the
      image GUID conversion matches the game's `Guid` on 400,007 cases; the first entry of a key is the one the
      game reads. Found: the bundle rule (above), the `%` texts, and that the first version's claim "all of ENC's
      titles are text" was wrong (YAML writes the keys in quotes, and the count read them as text).
    - The window on a copy of the real data: 12 awkward strings (quotes, `%`, `:`, `#`, braces, emoji, Chinese,
      an empty title, a 20,000-character description) saved with position, era, prerequisite and visibility edits
      changed exactly the staged lines; staged texts survived a real script reload; Undo after a Save changed
      nothing; a reference-only mapper was copied once. Found and fixed: the fields showed raw keys and typing
      appended to them (a saved title became `%Technology_Era2_11Title13`); no way back to a game image (94
      technologies have one no other shares); an embedded texture was accepted; Windows line ends came back
      changed after a restart.
    - Tests: of 92 planted defects 54 survived the first drill: nothing drove the side strip's fields, no
      fixture had a key title, a description was never saved alone. Now the drill types into the real Title and
      Description fields, has key titles, saves a description alone, records the title each card draws, and
      its stand-in mapper inherits its texts as the game's does. Rerun of the 24 that mattered against the new drill: 5 caught, 6 changed code that was rewritten (the card's drawn title, key titles, Edit OFF and the field wiring now have checks of their own), 13 survive: the image picker and the Same as list (not driven), the Undo warnings for texts and images, an invalid GUID, a duplicate key, a failed image write, two accessors no longer used.
  - **Checked on a copy of the live ENC data:** a title, a description and a game image on Diplomacy and a
    project picture on Archery, staged through the window's functions and saved; the 256 KB mappers file changed
    in exactly those lines. ENC's real build settings read by the window: `diplomat512.png` taken, a picture in
    `Assets/Plugins` not. A key-titled technology (Covert Ops) shows its text in the fields.
  - **In the repo's drill:** 249 checks (216 before PR #309, 229 with it).
  - **Not done:** one text for every language (translations are not edited); a picture of the game's own only
    through "Same as…"; the image picker and the "Same as…" list are not driven by the drill (the checks stage
    an image as they do); nobody has seen this in the user's own Unity or in the game yet.
- **Tech Tree viewer: a technology's era, the era separators, and the artwork on top (2026-11-22, PR #308).**
  Asked for by the user after the unlock row, with a screenshot of the game's tech screen beside the viewer's:
  "what is still missing: the ability to configure a tech node's era and the era separator display in the
  viewer. Also the tech image should be drawn always on top, not be crossed by the title line."
  - **Era.** The side strip has an era choice (the project's `EraDefinition`s by index, each with its Roman
    numeral). It is staged like every other edit and Save writes it to the technology's definition
    (`EraReference`). In the game a technology's era decides three things (decompiled `DepartmentOfScience`):
    WHEN an empire can research it (not before the empire's technological era reaches it; an era-exclusive one
    also not after), what it COSTS (the era's cost for its tier, unless the technology has a cost of its own),
    and which side of the era separators its card is on. The tooltip says so. The side strip warns when the
    chosen era names no cost for the technology's tier and the technology has none of its own (the game leaves
    the cost at zero), and says until when an era-exclusive technology can be researched. On the ENC data 216 of
    217 technologies have a cost of their own; the warning can show only for `Technology_Era3_10`, moved to
    Era0. It shows for none today.
  - **Era separators.** The canvas draws the game's separator between two eras: a slanted line with a Roman
    numeral on each side. Its place is the game's own rule (`TechnologyScreen.BindAllSeparators`): halfway
    between the right end of the earlier era's rightmost card and the left end of the later era's leftmost card,
    counting the cards the game's screen shows (with the TechnologyScreen visibility bit and a UI mapper). It
    follows staged eras and positions; the line's slant is its texture's (47 across per 120 up). The Roman
    numerals are pinned to the TOP of the view, beside the line, so they stay in sight while scrolling (the user,
    after seeing the first version; the game has them at half its content's height). Zoomed out they keep a
    readable size (14 px) and are less faint.
  - **Artwork on top.** Every card's artwork is drawn after every card, so no title line, card edge or icon of
    any card crosses it: the user's choice. In the game the artwork is the last child of its own card (over its
    title, the title's line and its unlock row), but a card later in the game's list covers an earlier card's
    artwork; 19 artwork boxes overlap another card in ENC. As in the game a long title is not shrunk: it runs on
    under the artwork. A click where an artwork stands over another card selects the artwork's card, and the
    selected card's gold edge is drawn once more over the artworks.
  - **Critical review (three reviewers, 2026-11-22), on copies of the live ENC data with the game's real types:**
    - Game fidelity: the separators equal an implementation written separately from the decompiled code, on the
      ENC data (I|II to V|VI at 2634, 5298, 7592, 11144, 18137) and on the game's own 93 technologies. Found and
      fixed: the era decides research timing too (above); the numerals' height; the game does not shrink titles;
      the reference's in-memory name kept the old era after a write.
    - Behaviour: a Save of era, position, a removed prerequisite and a visibility switch on four technologies of
      one collection wrote exactly the staged lines; staged eras survived a real script reload; Undo after a Save
      changed nothing; a reference-only technology was copied once. Found and fixed: titles cut off mid-word at
      zoom 0.25-0.5 (105 of 217, from the shrinking); a click on an artwork selected the card under it; a
      neighbour's artwork hid the selected card's edge; the era list lost a saved era that is no era of the
      project once another was staged.
    - Tests: of 71 planted defects 57 survived the drill. Not one check ran the real era reader, the drawing of
      the separators, the Save line or Undo for an era. Now: the era reader on real assets in the three kinds of
      folder, the separators as drawn (place, numerals, height, the pan, culling), the visibility bit, numerals
      that repeat (II, III, VIII), a card list whose leftmost card is not last, the artwork list per repaint, a
      faint artwork, the Save line, Undo after an era Save. Rerun against the fixed drill: of the 58 that had survived, 28 are caught now; 18 changed code that no longer exists (the two that still apply were planted again on the new code, and are caught); 12 survive: an equivalent guard, the production tree build's era read (it needs the game's types), the era popup's disabled state and its warning box (not driven), the skipped count when only the era write fails, the era written last (not load-bearing), an empty staged era (unreachable), the case of era names, gaps in era indices, a log text, a note text and a colour reset.
  - **In the repo's drill:** 216 checks (170 before this PR). The draw order is checked by pixels: an opaque red
    artwork read back where the title's line crosses it, over the neighbouring card, and the selected card's edge
    over it.
  - **Not done, and not checked:**
    - The era popup itself is not driven by the drill (the checks stage an era as the popup does, by `SetEra`).
    - The line's colour, and where it crosses the numerals' height (13 right of the separator's place), are read
      off one screenshot of the game; the shade beside the line and the large numeral in the middle of each era
      are not drawn.
    - Every artwork over every card is not the game's order (see above).
    - The tier and `IsExclusiveToEra` cannot be edited. An era earlier than a prerequisite's is not warned about.
    - Nobody has seen this in the user's own Unity yet.
- **Tech Tree viewer: the cards show what a technology unlocks (2026-11-22, PR #307).** Asked for by the user:
  "so we actually know what gets unlocked by a tech". Each card has a row of icons along its bottom, where the
  game's card has it, and the side strip lists the entries by name. Shown only; unlocks are not edited here.
  - **Where it comes from.** A technology's unlocks are the effects stored in its own definition.
    `editor/TechTreeUnlocks.cs` follows the three places of the game that turn them into the card's row:
    `DepartmentOfScience.UpdateTechnologyUnlockInfo` (one entry per effect that is not hidden),
    `TechnologyUnlocksComparer` (the order) and `TechnologyUnlockItem` (the UI mapper, the image, and whether
    anything is drawn at all).
  - **Whose row.** The game builds the row for the player's culture. The editor has no player, so the row is the
    one a culture named in no constructible's list would see. What other cultures get instead (an emblematic unit
    for the common one) is listed under its entry in the side strip, with the culture. An unlock that ONLY other
    cultures get is no icon for such a player; it is kept after the row, faint with an amber edge, and the side
    strip says whose it is.
  - **The first version was wrong, and a review said so.** It was pushed after a comparison with an independent
    reading of the asset text, which could only confirm the reader's own rule. Three reviewers then (a) wrote the
    game's rules out a second time from the decompiled code and ran both over the real data, (b) measured the
    drawing, (c) planted 125 defects. Their findings, all acted on:
    - The rows differed from the game's on 121 of 215 technologies. The game SORTS the row (bonus, resource,
      action, constructible; constructibles by their mapper's `SortPriority`); the first version kept the effects'
      order.
    - 13 entries on 11 technologies were shown as ordinary although only one culture gets them (Black Powder's
      three emblematic units).
    - 83 emblematic variants on 45 technologies were counted ("+2 others") and not named.
    - Actions are looked up as `ActionType` + the action's name; 6 of 8 had the wrong mapper and one showed `?`.
    - 21 ENC districts say "is or ever was the starting tribe", which is everyone; they were taken as emblematic.
    - The image key is exact per kind of entry in the game. The first version fell back to other keys and showed
      icons the game does not.
    - The pictograms of bonuses, resources and actions were black blurs, not "soft" as the first text said: their
      atlases hold only an alpha channel. Each icon is now copied once into a small texture of its own: a white
      shape for a pictogram, a copy with mip levels for a colour icon (those were grainy at card size).
    - The internal name was cut off on 120 cards. It moved to the era row, without the `Technology_` every name
      starts with.
    - 66 of the 125 planted defects survived: the drill's stand-ins were friendlier than the game's shapes (an
      empty override where the game stores none, a number for the faction rule, a concrete `UnitDefinition`).
  - **Checked now, on a copy of the live ENC data** (217 technologies, 513 entries: 367 constructible unlocks,
    94 bonuses, 19 cost changes, 11 fame gains, 8 resources, 7 actions, 5 starting packages, 1 prohibition, 1
    battle ability), in a scratch Unity project with the game's real types:
    - Against the reviewer's re-implementation of the game's rules: the same entries in the same order with the
      same mapper, image and frame on all 217; 0 differences. Also 0 on the game's own 93 technology definitions
      read effect by effect, and on 14 built effects and 7 built mappers for the branches no real technology
      takes. On 118 technologies the game's order is not the effects' order, and on 3 it is not what a stable
      sort gives (two units of one `SortPriority`); the reader uses the same `List.Sort`.
    - Every variant another culture gets is named with that culture: 96 of 96, over 88 cultures.
    - Every entry has its icon: 172 are files of the project, 341 come from the game's atlases (227 different
      images, 32 of them pictograms; the copies take about 19 MB and 0.2 s in all, each made when first drawn).
    - Screenshots of the real window on that data at zoom 0.5, 1 and 2, looked at by the author of the change.
    - The tree's build takes about 0.3 s on that copy (2.4 s the first time in a session). The first version took about 0.4 s because it read every icon's image up front; an icon is now read from its mapper when it is first drawn.
  - **In the repo's drill:** `tools/tech_requires_all_unity_drill.sh`, 170 checks (133 before this work), 37
    of them for this. The stand-ins have the game's shapes now and every rule above has its own expectation,
    written from the game's rule and the input, not from the reader's output. Planted in the reworked code: 94 defects, 93 caught. The one that survived was the largest: with the card's row not drawn at all the drill still passed, because the side strip loaded the same image. That check now draws with nothing selected, and the plant fails it. How the row LOOKS (frame colours, the faint draw of another culture's entry) is in no check; that is judged from screenshots.
  - **Not followed, and said in the window where it matters:** an effect's DLC is not tested (the 5 ENC entries
    that need one say so in the side strip); a unit's class overlay and the emblematic decoration are not drawn
    (23 ENC entries carry an overlay in the game); a card of a particular culture cannot be shown.
  - **Not checked:** the row beside the running game's own tech screen. The reference is the game's code, written
    out twice independently, not the game running. Where two constructibles have no constructible mapper the
    game orders them by their kind of definition; no comparison in the ENC or the game's data takes that branch
    (474 of 474 go by `SortPriority`), so it has a drill check and no real case. No card of the current data has
    more than six entries, so the `+N` box is seen only in the drill.
- **Tech Tree viewer: shift everything right of a card (2026-11-21).** Asked for by the user: making room in the
  tree meant moving every later card by hand. The side strip has a number of columns and a button; every card
  whose column is right of the selected card's moves by that number (negative = left), each as a staged position,
  so Save writes them and the opposite number takes the shift back. The selected card and its own column stay. A
  shift to the left stops where the nearest card would reach the selected card's column. The field starts at 6, one card's step in the tree. The side strip scrolls up and down only now: the
  button's long text had given it a horizontal bar that hid the left end of every row. Checked: 9 drill checks (133
  in all), three planted defects caught. The strip's layout itself is judged by eye. Not checked: a click on the button, and a shift saved in the real
  project (it stages positions the way a drag does, and that path was run on the real data in PR #301's third
  review round).
- **The Tech Tree viewer edits the tree (2026-11-21, PR #301).** Asked for by the user in one sitting, after the
  Tech Requires All list went into the game. What the viewer does now:
  - **OR / AND.** The side strip said `Prerequisites (OR)` for every technology, also for one in the Tech Requires
    All list. The heading names the rule the technology has and two buttons switch it; Save adds or removes that one
    name in the list (`TechRequireAllRegistry.SetRules`, an operation on the list as it is at write time). A card
    under the AND rule with two or more prerequisites carries `AND` under its title.
  - **Position X / Y** as number fields, staged like a drag, and **scroll bars** under and beside the canvas.
  - **Editing is on when the window opens** (the switch was a button that read `View`); the choice is remembered.
  - **The game's look.** Cards and spacing are the game's own numbers, read from its prefabs in the `UI_Textures`
    bundle: a column step of 74, a row step of 22, a card of 310 x 116, a link elbow of radius 40, the link colour,
    and the artwork's rectangle. A first version measured the ratios from a screenshot and was within 0.5 %; its
    guessed elbow radius and artwork placement were not. Links follow the game's routing, ported from
    `TechnologyScreen_Links.Link.RebuildCurve` (a reviewer compared 200,000 cases with a transliteration of the
    decompiled method: none differ). The card's and the canvas's colours are read off a screenshot by eye.
  - **Card images.** A mapper names its image as an `Amplitude.Framework.Guid`; the Unity asset GUID is what the
    game's own `Guid.ToString()` prints for it. Of ENC's 216 technologies 124 show an image file of the project, 88
    one of the game's own and 4 none (they have no mapper; ENC has 213 mappers, 124 + 89, one of them without a
    definition). The game's own are taken from its UI bundle (`AssetBundles/Mercury.Data.UI`), where one index
    asset maps a reference to an atlas texture and a rectangle in it; a bundle that is already mounted is used as
    it is, otherwise the file is opened per read and closed again. Nothing is copied into the project.
  - **In the game / Switched off** (`TechnologyDefinition.Visibility`). The first version called `Never`
    "invisible". The game's code says more: a technology is created for an empire only when its Visibility is not
    `Never`, so by the game's own rules a `Never` technology cannot be researched, traded or granted, and a
    technology that names only it never unlocks (read from the decompiled game, not run in a game). The switch
    writes `Never`, or turns `Never` into `Always` and leaves any other value alone; a note names the technologies
    that depend on a switched-off one; the card says `OFF`.
  - **Staged edits survive** a script reload, with the selection and the view (they were lost without a word, also
    each time the editor scripts were updated: the user lost an evening's staged positions that way), and a reload
    of the tree that does not find their technology. They are dropped, and that is said, after an editor restart.
  - **A Save is not part of Undo.** See the third review round below.
- **Tech Tree viewer, three review rounds before the push (2026-11-21).**
  - **Round 1, three reviewers by slice, each with its own Unity drill.** One Save with prerequisites and
    visibility staged on a technology that exists only in the reference folder copied its definition twice (two
    definitions of one name, or one edit lost); the copy is now made once. **Frame All** stopped at the old
    geometry's zoom floor and cut both ends off the ENC tree. A written part stayed staged beside one that could
    not be written and was written again. The Save line called a rule switch deployed that the list already held.
    The list's window warned "no effect" about a technology that had just been given a second prerequisite.
  - **Round 2, the fixes re-run (7 Unity runs, two real script reloads), 66 planted defects, a docs audit.** A
    standalone mapper and its definition share a name, so the second copy into the mod folder replaced the first
    and the position was reported saved and was gone; a copy is never made over an existing asset now. The new
    "the game reads an older list" warning never cleared. At the far zoom Frame All now reaches, one pixel of a
    slipping click moved a card by rows; a drag starts after 4 px and not on a card under 2 px a row. 22 planted
    defects went unnoticed by the drill, most because it never wrote an asset: it now saves into real assets in
    its temporary project, round-trips the window through Unity's serializer with the in-memory state wiped, and
    sends drags through the real `OnGUI`.
  - **Round 3, Save on copies of the real ENC assets with the game's real types.** Save holds: one position is a
    diff of exactly that sub-asset's `TechTreeX` and `TechTreeY`, ten positions are 40 lines, a prerequisite and a
    visibility are 3 lines of the 1.5 MB definition file with no Odin block touched, and saving the old values back
    gives a byte-identical file. While it ran, the user saved ten times from the viewer in the real project and the
    asset text moved with each logged save. What it found: Save registered its writes with Undo, so a later Ctrl+Z
    (pressed to take back a staged drag, which Undo never held) took the saved positions back in memory, silently,
    and the next Save wrote the old values over them. Save no longer registers with Undo, and an undo from
    elsewhere that changes a technology in memory is shown and said.
  - **Checked:** `tools/tech_requires_all_unity_drill.sh`, 124 checks (14 before this PR), both windows in one
    Unity run. Nine defects planted after the second round's checks were written: all caught.
  - **Not exercised by the repo's drill:** the game's types and the collection (sub-asset) shape of the real data
    (round 3 ran those in a scratch project that is not in the repo), reading the game's bundle, and drawing.
    **Not run anywhere:** the game with a switched-off technology; physical Ctrl+Z / Ctrl+S; an editor restart
    with edits staged. **Seen in Unity by the user (screenshots):** the rule heading and buttons, the position
    fields, the scroll bars, the look with the first version's measured geometry, both kinds of card image.
    **Not seen yet:** the prefab geometry, the In the game / Switched off switch with its notes and the `OFF`
    mark, the Save button's count of missing technologies.
  - **Left open,** in `docs/Review-Backlog.md`: the registry engine's "unreadable" latch that a viewer reload can
    set for the list's window, the viewer's read of the list running the engine's adoption and migration, four ENC
    technologies without a mapper, and the viewer's reference folder not being set on this machine.
- **3ds Max files are read natively (2026-11-21).** The Model Cutter, the Model Fuser, the Vehicle Lab and the Model
  Factory take a `.max` in their file pickers: a C# reader (`editor/MaxDocument.cs` the compound-file container and chunk
  tree, `MaxScene.cs` the objects and references, `MaxModel.cs` the model) converts it to `name_max.glb` beside the file
  and the tool goes on with that copy, so every later step — and every Blender fallback — sees an ordinary GLB. Read:
  parts that store their mesh (Editable Mesh, MeshObject) with smoothing groups, material ids and UVs; each part's
  place, with the scale's axis system (mirrored parts re-wound); Standard and Multi/Sub-Object materials with the
  diffuse picture and its alpha; decals (a Mask map, tiling off) composed onto a canvas of the plain colour. Not read,
  and what the report says of it, is listed in `docs/Editor-Tools.md`; animation is neither read nor detected.
  **Reviewed the same day in three rounds** (PR #299), each from another angle, each round's fixes reviewed by the
  next; what each changed:
  - **Round 1, three reviewers by slice with their own fuzzers and crafted files.**
    - The scale chunk's axis system is now APPLIED. The first version left it out on evidence that could not tell the
      readings apart; the measurement that can is in `docs/Testing.md`. Twelve parts change shape, eleven of them on
      the torpedo boat; two of those sit further from the world's axes with it.
    - A sheet with both its sides in one smoothing group keeps a normal per side; an empty Multi/Sub-Object slot no
      longer moves the sub-materials after it.
    - The report names what it was silent on: maps in the other slots (the Rolls-Royce has an opacity map on two
      materials), a part under a node that could not be placed, a picture taken from another folder, parts without a
      material, UVs that could not be read.
    - Picking the same `.max` again leaves an unchanged copy untouched (the rewrite gave it a new write time, which
      makes an open Model Cutter drop its unsaved marks).
    - Hostile containers are refused early: an allocation table larger than the file (1,018 MB of memory from a 1 MB
      file before; refused at once), streams that share their sectors.
  - **Round 2, a reread of round 1's fixes, planted defects, and an audit of every number in the docs.**
    - A fix of round 1 was itself a defect: the notes for parts under an unplaced node grew with the square of a
      chain's length (the reviewer measured 340 s for 800 chained parts; its 200-part file takes 0.2 s now). One
      reason per part now, the parts of one reason in one note.
    - A picture's own alpha now shows the material's colour. The torpedo boat's hull picture is a render with
      everything around the hull transparent and black, and 64 % of the surface using the material lands there: the
      hull side came out black, and is now the superstructure's grey with the picture as a band. Not checked against
      3ds Max; the report names each such picture.
    - A sheet with several triangles a side keeps a normal per side too (the sum cancels to a rounding residue, not
      to zero); the slot count of a Multi/Sub-Object is read in the paired form of the references as well.
    - Packed streams: only the streams the reader reads are unpacked, and one may unpack to 200 times its packed
      size past 64 MB.
    - Planted defects: 141 rules changed one at a time against the 41 tests of round 1 - 82 caught by the tests, 1
      by the drill alone, 58 by nothing, 11 of those changing the four models' output.
  - **Round 3, the documented workflow driven through the tools in Unity, a blind reread, a second audit.**
    - UVs are written on the faces that show a picture and on those whose picture is missing, and nowhere else. The
      first version dropped them with a missing picture too (and reported 74 parts "with UVs" where it wrote 33);
      round 1 kept them everywhere; the workflow showed what that costs - the Model Factory's converter shifts every
      UV by one whole-tile offset taken from the whole model, and the stealth ship's went from 0.1..1.0 to -102..127.
      Now 34 parts are written with UVs (the 33, and the one whose picture is missing), and the report names the
      parts whose unused UVs are left out.
    - Names are written without the spaces at their ends. Four parts of the samples have such names, and the tools
      after the reader trim: a part marked Ignore in the Vehicle Lab stayed in the output, and a mark in the
      Cutter's sidecar was lost.
    - Seven more shapes of small file that cost minutes or gigabytes, each with the reviewer's measure before and
      the same case after: smoothing sums worked out per corner (124 s from 7.7 KB; 0.1 s), a map table of 100,000
      references under 40 materials (3.4 s and 527 MB; 0.1 s and 34 MB), 32,000 streams naming one chain (101 s;
      0.03 s), a derived object of 500,000 references under 2,000 nodes (14 s; 0.2 s), 120,000 missing pictures
      (42 s; 0.9 s), a mesh of a million faces under 20 nodes (1,659 MB; refused - the model stops at 10 million
      triangles), a decal 65,535 pixels wide (3,426 MB; 731 MB).
    - A file named like a picture that is none is no longer embedded as one; one far-away helper no longer costs the
      whole file; a mesh under more than 16 modifier stacks, a controller that names nothing and an Editable Mesh
      without its mesh are named; the Vehicle Lab's Generate refuses an unconverted `.max` by name.
  - **A fourth review, by a second reviewer after the three rounds,** found two more:
    - A small stream whose chain of mini sectors came back to a sector it had used was read with that sector's
      bytes twice. The loop check counted steps against the whole allocation table, and a small stream ends
      after at most 64 steps, so the check could never fire. A sector met twice is now refused, as for the large
      streams.
    - A BMP whose pixels were declared to start inside its header or palette was decoded from there, and a palette
      size past 536 million wrapped the size check, which then let a pixel name a colour outside the file. Both
      are refused by name now.
  Checked on the committed tree of this entry:
  - `tools/max_drill.sh`: the four models (257 parts, 244,337 triangles) equal to a second reader in Python per part
    in area, bounds and winding.
  - `tools/max_unity_drill.sh`: the conversion inside a Unity editor with Unity's own image decoder, bit-equal in
    geometry and pixel-equal in its 16 composed pictures to the stand-alone one (61 checks).
  - `Tests/MaxReaderTests.cs`: 97 tests (101 cases) on files built byte by byte (19 in the first version).
  - The round-1 reviewer's 24 crafted files: 15 convert, 9 are refused by name, none takes more than 0.8 s; the most
    memory, 345 MB, goes to a stream built to unpack to 1 GB, which is refused at 194 MB (20 million empty chunks:
    1,761 MB before the review, 144 MB now; four unread packed streams of 149 KB: 1,193 MB after round 1 by the
    second auditor's measure, 35 MB now; 400,000 references named by 20 nodes: 47 s before the review, 0.3 s now).
  - In round 3 the tools after the reader on the four converted files, in a batch-mode Unity editor: every tool saw
    the report's part count.
  **Still not run:** the pickers on screen - the dialogs' text, the window layout, and the YES to overwriting a file
  the reader did not write (batch mode answers every dialog No). Nothing was compared with 3ds Max itself. All four
  sample files are of one 3ds Max generation.
  - **After the merge, the same day:** an existing `name_max.glb` now asks before it is replaced whenever the
    conversion would change its bytes, also when its generator line names the reader: a HAF tool that rewrites the
    copy keeps that line, and the edits were replaced unasked (#303). The copy is written to a temporary file beside
    it first. That temporary file's name is now no longer than the copy's own: with 37 characters added, a copy
    whose path is 224 to 259 characters long was refused where the plain write before #303 had worked (measured on
    Unity's Mono and on .NET at 235 characters). A temporary name that is taken fails the conversion and deletes
    nothing. The write after "Overwrite" never runs in a batch-mode editor (every dialog answers No); it was run on
    Unity's own Mono outside the editor: a new copy, a replaced one and an unchanged one, each also at a path of 238
    characters. `Tests/MaxReaderTests.cs`: 100 tests (104 cases); each of the two fixes put back fails a test.
- **The tech screen marks a technology that needs ALL its prerequisites (2026-11-21).** A technology in the Tech
  Requires All list now carries a mark in front of its title on the tech screen, and its tooltip ends with a line that
  names the prerequisites it waits for, in italics behind the same mark: *Requires both Multimedia Computer and
  Ethernet*, or *Requires all of A, B and C* for three or more (`{2}` in the two texts is the mark, so one setting
  changes the icon in both places). One display-only hook on
  `TechnologyItem.RefreshTooltips` (main thread; the first HAF code that writes game UI); the prerequisite titles are
  the ones the screen itself resolved. The texts are config: `[Technologies] TechRequireAllMark` (default
  `[SharedProject]`, the game's branching symbol; the game's text markup works, so an inline symbol or a colour can be
  used), `TechRequireAllTooltip` (two prerequisites) and `TechRequireAllTooltipMany` (three or more); empty switches
  any of them off. The symbol and the wording were chosen by the user in the game. The rule itself was seen in a game for the first time the same day (one listed technology on a
  turn-180 save: it stayed locked on one prerequisite, and clicking it queued the missing chain in front). Checked: 3
  more rule tests (26), 7 more drill checks with a list (32) and 3 more without (12), the game's own
  `RefreshTooltips` running on items built without Unity. Not checked by any test: how the mark looks (no pixel is
  drawn in the drill). Not covered: the search results, the research widget outside the tech screen and notifications
  show the plain title. The config text of `TechRequireAll` no longer says "nothing in the save".
- **Technologies can require ALL their prerequisites (2026-11-20).** The game unlocks a technology as soon as any one
  listed prerequisite is researched, and a `TechnologyDefinition` has no field to say otherwise. A new window,
  `Tools ▸ HAF ▸ Tech Tree ▸ Requires All Prerequisites`, holds a list of technologies (and only that) for which every
  prerequisite must be researched; it saves `haf_tech_requires_all.json` on the shared registry engine. The plugin
  applies it with three hooks on `DepartmentOfScience`: the availability test keeps a listed technology locked until all
  its prerequisites are completed, and queueing a locked technology puts every missing prerequisite of a listed one in
  front of it (the game queues one chain, and research is paid into the queue without looking at the lock). The third
  guards the game's own removal cascade: a queue planned here can put a technology behind two ordering constraints,
  and removing a shared prerequisite then visits it twice and throws. Those constraints are written into the save, so
  that guard is **not** gated on the list: a save made with a list stays safe after the list is emptied or switched
  off (with the plugin uninstalled nothing guards it). Off with
  `[Technologies] TechRequireAll = false`; the lock and the queue plan are inert without the file. It changes the
  simulation, so multiplayer needs the
  same list on every machine. Checked: 23 unit tests on the rules; a drill of the hooks against the installed game's
  assemblies with the unpatched game as the control (25 checks with a list, 9 without one, .NET Framework and the Unity
  editor's Mono). The availability rule now uses the actual technology definition, so listed and unlisted definitions
  can share a prerequisite array and still get their own rules. A drill of
  the real window in a temporary Unity project (14 checks, deployed files read back by the plugin's parser); every
  bound game member resolves (bindcheck). Not checked: nothing was run in the game - the tech screen, a real research
  queue, the AI and a multiplayer session are untested. Not covered: a technology already in a saved queue behind one
  prerequisite, technologies completed outside the research queue, and any on-screen hint that a technology needs all.
- **F8 Units table review fixes (2026-11-19).** Adjustment-only retextures now have the same type/status as PNG
  retextures. The Units frame retains dimensions requested by the resize grip while keeping the returned title-bar
  position, and its summary wraps so narrow sizes remain narrow. Checked: seven regression cases and twelve layout
  checks rendering the real frame in an isolated Unity editor; in-game mouse routing remains untested.
- **F8 window: a "Units" button opens a table of every unit in the registry (2026-11-19).** One row per entry: its
  status this session (in use, loaded, not loaded, disabled), its type (static, animated, state-driven, retexture), what
  it costs - meshes, the largest mesh against the engine's 16,320-quad limit per mesh (amber from 90%, red past it),
  total quads, vertices, bones, atlas size, clip collections -, its main settings (scale, turret, hand prop, deploys,
  fires, sound, own skin) and its bake date. Click a column to sort; Refresh re-reads. A value that could not be read
  (a unit that never loaded has no mesh to count) is an empty cell, never a 0. **The bake date is new in the registry**
  (`bakedUtc`, written with the guids by every bake - Factory, Animation Lab and CLI - kept by Save, not inherited by a
  clone): an entry shows a date only after its next bake. Checked: 13 unit tests on the rows' rules, the plugin builds,
  the editor assembly compiles, the hand-list and schema parity gates. Not checked: the dialog has not been opened in
  the game. Not covered: districts (their registry is separate), and the regex fallback parser does not read the date.
- **Vehicle Lab: Show all also reveals small saved parts and distant parts (PR #296 review, 2026-11-19).** Recipe loading
  now opens the filters after restoring saved fields, so a saved vertex threshold cannot hide the small parts again.
  Show all opens height/side bounds beyond +/-999 too. Eighteen checks against the real window in a temporary Unity
  project cover mesh parts and source bones, retained roles and generation arguments, and a clean loaded recipe.
- **Vehicle Lab: the "Edit existing" list shows each recipe's folder and sorts on it (2026-11-18).** A row now reads
  `2026-08-19 22:23  Bradley — Bredley_Low`: the date, the folder the source model lives in (the first folder below what all
  sources share, so `Bradley`, not its `FBX` subfolder), then the recipe. Sorted on folder, not on date; within a folder
  the newest is on top. Checked: unit tests on the folder rule, the editor assembly compiles. Not checked in Unity.
- **Vehicle Lab: a "Show all parts" button (2026-11-18).** The Parts section has seven sliders and two popups that
  each hide parts, and a list reading "0 shown" does not say which one did it. The button at the top of the section
  opens them all at once and says how many parts are hidden now. It changes the view only: marked roles stay, and the
  filters never reach Generate. **And the filters no longer move by themselves**, for two reasons found in the code:
  (1) loading a saved recipe kept the filter positions of the model that was open before and clamped them into the new
  model's span, so a "hide below" set on a ship became "hide everything" on a tank - a loaded recipe now starts with
  every filter open; (2) a slider or popup that still had the keyboard focus from an earlier click took the arrow keys
  meant for the part list - the arrows now always go to the list (a number being typed keeps its keys). Checked: the
  editor assembly compiles. Not checked: nothing was clicked in Unity.
- **Vehicle Lab: "Use source skeleton (fast path)" runs in C# (2026-11-16).** The fast path keeps the artist's own
  skeleton and weights: it only keys a Spin clip on the bones you mark as wheels and exports. In C# now: the script's
  refusals in its own order (oars, rotors, the wave rock, Flip, Two-sided, the sail fold, a second model, a source with no
  armature, a bone the skeleton has not - each its own line and exit), the choice of each bone's spin axis (its own axis
  closest to the axle direction, signed so every wheel turns the same world way), the two keys, the helper objects
  stripped, the bone-wall warning, and the export of the scene with every clip the source carried. Six fixtures: three
  exports equal to Blender's line for line and byte for byte (one bone, 127 bones past the wall, two bones on a forced
  axis with a positive turn), three refusals equal as the script's exit. A wrong spin axis, planted, fails all three
  exports. **Not covered:** the Ehrhardt, the one saved recipe on the fast path, is a skinned FBX, and the Lab's FBX
  import for a skinned or animated file still goes to Blender for its own reason (below in this file, 2026-11-02).
- **Vehicle Lab: Double-sided, Fix inside-out and Two-sided work with a moving tread in C# (2026-11-16; d6, fourth part).**
  The three finishing passes read triangles, and a tread's mesh holds four-sided and larger faces after its subdivision, so
  a recipe combining them still went to Blender. Now: face normals for a face of any size (a quad by its diagonals, a larger
  face by Newell's sum - Blender's own three cases), the shell copies a face with every corner it has, the inside-out fix
  takes a face's centre over its own corner count, and the Two-sided pass reads a tread as the model around its parts (its
  loop triangles in the tree, one twin entry per polygon). Five fixtures - the shell on the 8-vertex belt and on the ribbon
  belt, the fix on an outward belt and on one wound inside-out (its island reversed), a Two-sided sheet beside a tread - are
  equal to Blender at every stage, the GLBs byte for byte. **Still Blender, by name:** a moving tread also marked Two-sided
  or Flip, and a polygon tread requesting a shell for its Sail/Flag/Rudder role with global Double-sided off. A tread without
  a sprocket or idler cluster also remains a named fallback.
- **Vehicle Lab: Rigid links run in C# - the tread rig is complete (2026-11-16; d6, third part).** Rigid links (the Tread
  type popup, PR #278) gives every molded link its own bone and rebuilds the band from copies of one link, so a link never
  bends. In C# now: the bone budget (what the 126-bone wall leaves a track once its nine carriers are gone), the choice of
  the source link, Blender's `duplicate` operator per link with every vertex laid into its cell's frame, the delete of the
  original band, and the keys - each link carried round the WHOLE loop as a quaternion kept on one side, on every frame of
  a clip stretched to a whole number of spin cycles. The script's two own errors are modelled as its deaths: fewer than
  four bones left for a track (stage 3), and a finished rig past the bone wall because one track kept its carriers (stage
  5). The five rigid fixtures, until now checked in Blender only, joined the stage comparison: three equal at every stage
  with byte-identical GLBs (the largest: 125 bones, 852 curves, 528,384 keys), two equal as the script's error. One cost
  found on the way and fixed: keying every link on every frame re-evaluated every curve each frame (the square of the
  clip) - a 2,000-frame circuit took 2 min 15 s in a unit test, 2 s after the evaluation was limited to the bones a link's
  pose is set against.
- **Vehicle Lab: a moving tread's link bones run in C# - the Bradley's rig equals Blender's (2026-11-16; d6, second part).**
  Every real tank's tread has a link pitch, and for those the script cuts the loop into cells along a measured path: a bone
  per cell on the wheels' wraps, one shuttle bone per straight run, the nine carrier bones removed, and every link bone
  keyed on every frame as it rides the path. All of it is now in C#: the path round the band circles, its 512 samples
  pulled onto the tread's own centre line, the cut phase, the bones, and the per-frame pose (`pb.matrix = ...` read back as
  location and Euler). A new fixture (`fx_r_tracks_hybrid`: 119 bones, 684 curves, 3,348 keys) and the **Bradley** recipe
  (79 bones, 396 curves, 5,496 keys) are equal to Blender at all five stages. The Bradley's file differed in two textures
  only: the metallic-roughness images the FBX reader composes, whose PNG bytes come from another encoder on Blender's side.
  Measured: 0 of 50,331,648 pixel bytes differ in each. The drill now compares such an image by its pixels and lets
  Blender's bytes stand in, so the rest of the file is still held byte for byte; a one-pixel plant fails it. **Still
  Blender, by name:** Rigid links, and Double-sided / Fix inside-out / a Two-sided part beside a moving tread.
- **Vehicle Lab: a moving tread's first rig runs in C# - the carrier-skinned conveyor (2026-11-16; d6, first part).** A
  recipe with live tracks always went to Blender. The tread code starts by cutting every long edge in half, up to three
  times (`bmesh.ops.subdivide_edges`), which leaves four-sided and larger faces - and the C# mesh model held triangles
  only. So this part is mostly groundwork: `BlenderSubdivide.cs` is Blender's operator for one cut with grid fill (held to
  Blender on six meshes over up to three passes: every vertex, edge, face corner, UV and point colour), `MeshData` carries
  polygons (`PolyStart`), and a polygon mesh exports as Blender exports it (corner normals decided on the polygons, then
  the exporter's own triangulation - both already written for the FBX reader). On top of that: the nine track bones, the
  link-pitch measurement, the wrap bands, the per-vertex weights with their smoothing pass, the wrap carriers' wheel
  speeds and the conveyor's keys. Three fixtures - the 8-vertex belt, the same under recoil, and a new one
  (`fx_r_tracks_roads`: a belt round a sprocket, two road wheels, an idler and a return roller, which reaches the measured
  bands and the three ramp regions the 8-vertex belt never meets) - are equal to Blender at all five stages, the GLBs byte
  for byte. **Still Blender, by name:** a tread whose link pitch is found (every real tank so far: the link bones), Rigid
  links, and Double-sided / Fix inside-out / a Two-sided part beside a moving tread. The Bradley is one of them.
- **Vehicle Lab: the Two-sided role runs in C# (2026-11-16; "everything need to be converted to C#").** The 11-15 Bake
  Tests run failed six rows as "C# coverage lost": features added to `vehicle_rig.py` alone since 10-31. Two-sided is the
  first one ported. Its pass asks, per face, which triangle a ray meets FIRST and how far away - and where two triangles
  sit at one distance (a plain duplicate face) Blender's answer is whichever its tree walk reaches first. So
  `BlenderBvh.cs` is Blender's own tree (BLI_kdopbvh.cc: the implicit four-way build, the partition on each leaf box's
  maximum, the walk direction by the ray's sign on the split axis), held to Blender's `BVHTree.ray_cast` on 2,080 casts,
  index and distance to the bit; a fifth soup of 6,218 triangles was checked once and is not in the suite. The pass
  (`BlenderVehicleRig.TwoSided.cs`) follows the script's arithmetic: float32 Vectors, Python doubles for the walk-back
  step, `Vector == Vector` within one float step. The live drill: all three Two-sided fixtures and the u-boat recipes equal
  to Blender at every stage, the GLBs byte for byte (162 of 176 jobs equal, 14 left by name - 16 before). The rule that
  goes with it is in docs/Decisions.md: a Lab or Factory feature lands in the script and in the port together.
- **Model Factory: Reduce no longer leaves folded faces (2026-11-16; the Zeppelin's one red rig-route row).** At
  "Reduce to ~tris" 28,770 the two rig routes differed by two triangles: 28,770 through the FBX route, 28,768 through
  the GLB route. Measured on the Lab's own output: 0 back-to-back pairs with Reduce off, 2 with it on - the collapse
  squashes a small tetrahedron on the tail strut flat and leaves two triangles on the same three vertices. Blender's
  FBX export keeps both, its glTF export keeps one. `rig_anim.py` and its C# twin (`BlenderRigAnim.RemoveFoldedFaces`)
  now remove the later face of such a pair right after the decimate; a mesh without a pair is not touched. The live
  rig_anim drill holds both versions equal on the Zeppelin's own job. My first three accounts were wrong (a part
  name that was the joined mesh, the Lab's weld, the source), and I then hand-edited the source; the user: "it should
  be part of the tooling".
- **Vehicle Lab: the Generate preview stood still - the skin did not follow the pose (2026-11-14; "play doesn't work
  anymore").** A propeller, then a cart's wheels, would not turn in the Lab after Generate. The file was right (the
  propeller's 1,153 vertices on `Wheel_00`, 31 rotation keys) and the window ticked and sampled: in a separate batch
  Unity the bone turned at every step. The picture did not: four renders of the Ribauldequin at four clip times were
  pixel-identical. A preview samples and renders in one editor frame, and Unity then draws the skin of the first
  pose; `forceMatrixRecalculationPerRender` on the in-process rig's skinned renderers made the four renders differ.
  The Lab's Generate preview has been that rig since the C# route became the default (2026-10-27); the Blender
  route's preview is an imported FBX, which played - so jobs left to Blender hid it. Found through a log line added
  the same day (`[VehicleLab] preview: 1 clip(s) [Spin], playing 'Spin'`), which said the clip was there and running
  while the user's screenshot stood still. Generate also clears a saved pause now. My first answers blamed the pause;
  the user had to say it three times.
  The PR #284 review also resets the tick clock: generation blocks editor updates, so the first tick otherwise
  adds the entire generation interval straight back onto the rewound clip. The actual Generate paths are tested
  in isolated Unity on both backends, from a paused window with an old clock, including sampled mesh movement.
- **Vehicle Lab: a Two-sided role - doubling decided per face (2026-11-14; "the double walling should be applied
  discriminately").** A U-boat's conning tower is one welded part of thick walls, periscope tubes and a wall that is a
  single sheet, see-through from one side in the source. Marked Sail or Rudder, every face was doubled and the copy inset
  by 0.15 % of the whole model (7.4 units on a part 142 wide): tubes swelled, rungs became blobs, 15,353 -> 30,706
  vertices. Measured on that part: 63 % of its faces already carry an authored opposite twin. The new role (enum 25,
  `twosided=@<names>`, sent only when a part is marked, so no other recipe's argument line changes) doubles, at export,
  only the faces whose BACK can be seen: from sample points on the face (centre and 60 % toward each corner) 64 fixed
  directions leave the back side against the whole model; one that hits nothing is a line of sight from outside, and
  failing that the midpoint of the longest blocked ray is asked whether it sees the sky (an open pocket: a cockpit's
  inner wall). The copy lies on the original's own positions, wound the other way; an exact opposite twin is kept.
  The first version, the same day, also reversed back-only faces and inset its copies, and the user found it "only
  partial" from along the deck. A see-through census of 506,759 rays put numbers on it: source 4,529, that version
  2,189 (297 from reversals of faces whose front the sampling had missed, 1,241 from inset copies sticking out at
  edges), the final rule 8. On the U-boat: 481 faces doubled, 8,772 twins kept, 15,353 -> 16,052 vertices, 6.7 s.
  Sail, Flag and Rudder are unchanged. The C# route leaves such a job to Blender by name; the pass is held by a
  Blender-side fixture check in the vehicle_rig drill. Not yet seen in game: whether the game draws a coincident copy
  as it draws the model's authored pairs is the open point.
  PR #283 review: Two-sided alone enables a geometry-only Generate; the source-skeleton fast path refuses the
  repair it cannot perform. Ray origins are pulled back if their bias crosses another surface, so a tiny closed
  cube or thin slab beside distant geometry stays closed and gains no faces. Both shapes are production-script fixtures.

- **Workshop advisor: the Split proposer learns "are they the same parts" (2026-11-14; the U-boat, the first model cut
  after the proposer existed).** It found the four big parts of `project_50_u-boat.glb` and missed three small ones
  the user split, while a fourth of the same size (fourteen identical windows) was rightly left whole: "my logic for
  splitting depends on whether they are the same parts". `corpus.py` carries two new features (cache v6):
  `island_shapes`, how many different things a part's islands are (same triangle count, sorted box extents within
  3 %), and `file_nodes`, the file's mesh-node count. `proposers/split.py` gains a second route beside its rule: at
  least S shapes in a file of at most N nodes, learned on the other models and used only when it beats the rule alone
  there. Leave-one-model-out on 12 models (188 splits): 71 % precision / 77 % recall (144 right, 60 wrong, 44 missed)
  becomes 68 % / 86 % (161, 76, 27); the U-boat 7 of 7, none wrong. The node count does most of the work, the shape
  count removes the identical-copies case; the cost and the controls are in
  [Workshop-Advisor-Plan.md](docs/Workshop-Advisor-Plan.md). Three new cases (82), seven planted defects caught.
  The review of the PR found two defects, both reproduced and fixed with a case each (84; cache v7): flat copies
  turned a quarter counted as different shapes (thickness 0 against rounding residue), and the grouping scanned
  every group (5.12 s on a 4,000-island file; a grid of 27 lookups per island now). The scores did not move.

- **Docs: what the pawn buffer costs and how far it stretches (2026-11-13; "make sure it's properly documented").**
  Vertex-Budget quoted three different costs for `BufferOverrides` (~28 B per vertex, VRAM only; ~48 MB per million),
  none measured. The pawn vertex record is 36 bytes (`Marshal.SizeOf` on the game's assembly), and the engine keeps
  a CPU copy, so a million vertices cost 36 MB of VRAM **and** 36 MB of RAM. New section: the index buffer's
  16,777,216 ceiling is the wall (about 8.5 million vertices at this roster's ~1.96 indices per vertex), with the
  largest useful override and its cost (+311 MB of each over vanilla). Not launched at that size yet. The
  `DistrictBufferHeadroom` description's "~48MB" per million is left as it is: the `Visual` layer's vertex format
  was not read from a live session (its quantized record would be 20 bytes).
- **Model Factory: *Reduce to ~tris* goes to 250,000 (2026-11-13; was 200,000).** "I need to be able to raise above
  200000." The slider's range only; nothing downstream caps the target. The shared pawn buffer is still the budget
  (F8, Mesh Budget).
- **The FBX reader refused a good Blender file as truncated (2026-11-12; found by the push gate's FBX reader drill).**
  A Generate on 2026-11-11 left `jagdpanzer_iv_late_prod2_Spin_preview.fbx` in the project; its 65,632-byte Materials
  array (13 runs, zlib level 1) inflates so that the first 65,536-byte read has consumed every input byte with 96 bytes
  still to deliver. Unity's Mono refills its input whenever it holds none, so it asked at the input's end, and the
  reader took any such read for a truncated stream. The question is now put after the output is complete: only a
  stream still waiting for its end bits asks then. The 21 malformed fixtures are still refused; the array is a fixture
  (`fx_output_pending_at_input_end`), failing before the change and passing after. Every push was blocked until then.
- **A Railing role with its own reduce dial (2026-11-12; Vehicle Lab role *Railing*, key `A`, recipe
  `railingReducePct`, the script's `railingreduce=@names|percent`).** "Could you add Railing as a new reducible
  classification": deck railings, stanchions, guard wires and ladders are a role of their own (enum value 24, appended
  last so saved recipes keep their roles). A SOUP tier like Rigging and Shroud - limited dissolve, then collapse, no
  weld - that runs right after SHROUD, in the script and in the C# stage 2 alike; the names travel in the tag at every
  dial setting so a marked part reaches the script's marked set. Part names with `railing`, `handrail` or `stanchion`
  are now guessed Railing (was Structure). Every recipe's argument line gains the one tag, so each vehicle regenerates
  once. Drill: `fx_c_soup_railing` (the tier, Blender against C#) and `fx_x_railingreduce` (a nan percent is the
  script's error).
- **PR #278 review (2026-11-10).** Rigid links count all existing role bones when sharing the 126-bone capacity;
  trails, recoil and other auxiliaries no longer let the clamp export beyond the wall. Insufficient link capacity and
  an over-budget finished rig refuse export. Five pitched-belt Blender fixtures cover ordinary, dense and tight
  budgets, exhaustion, carrier fallback, rigid motion and full-loop closure.
- **A second tread: Rigid links, beside the conveyor (2026-11-10; Vehicle Lab *Tread type*, recipe `treadMode`, the
  script's `treadmode=links`).** "Can we learn how the Universal Tank's track functions and use it for the Jagdpanzer,
  where it worked so badly I disabled it?" Measured both: the T-62 has 30 separate links per side on a bone each,
  travelling a full circuit; the Lab's conveyor keeps one band whose faces straddle its cells (about 2,900 edges per
  track between two bones, up to 420 stretching over a tenth of a link per frame) on a 15-frame loop that snaps back.
  The new kind copies one complete, flat link of the ground run onto every place of the loop, one bone each, pins on
  the path and the link on the chord, one full circuit per clip. The Jagdpanzer: 27 links per track, 84 bones, 540
  frames, zero stretch, exact loop closure. The conveyor is unchanged and stays the default; a recipe without the
  field gives the argument line it always gave. A prototype in the Blender script, to be judged in the game; see
  [Animated models](docs/Animated-Models.md).
- **PR #277 review (2026-11-10).** The regenerated-rig exemption matches the baker's resource-specific filenames,
  numbered mesh/material suffixes and supported role folders instead of every prefab, asset or material there.
  Hand-authored files remain guarded and are not swept by the bake. Both callers supply the AssetDatabase's folder
  fact: directories stay guarded and out of the cleanup even when their names resemble generated files. Regressions
  cover hand-authored files, malformed and foreign names, atlas meshes, custom clip roles and matching folder names.
- **The delete guard lets the bake's regenerated rig assets go; the rig import laps itself (2026-11-09).** The first bake
  with PR #276's timing lines: 11.5 s, of which the rig import 7.4 s. The Editor.log census of that stage: the asset-
  database batching had worked (211 refresh cycles -> 4), and what remained was the delete guard - 105 snapshots per bake,
  one per rig material, mesh and clip container the bake deletes first and rewrites seconds later, each a folder, a copy,
  a manifest and a stack-traced Console line. The guard now skips them under the rule it already applies to preview scratch
  and test fixtures (it protects what cannot be rebuilt): `BackupRules.IsRegeneratedRigAsset`, the bake's own rule, used by
  the guard AND by its delete loop so neither drifts (a unit test pins the shape: `.prefab`/`.asset`/`.mat` directly under
  `FactorySource/<name>/anim*/`, nothing beside, above or below; Blender's slim `.fbx` stays guarded). The rig import prints
  its own sub-stages (`rig import timing:` read + build, fold, delete, create, prefab) so the next number has a name.
  Also: the gate's temp-sweep tests are push-only now, like the gate regression tests beside them - under the thirteen
  parity drills they took 113-206 s against a 120 s subprocess limit and twice withheld a valid parity stamp.
- **PR #275 review (2026-11-10).** Deletion sizes require all three dimensions to be finite and nonnegative: one
  missing, nonfinite or negative axis must not turn a long part into a tiny deletion candidate. Shared proposal
  writes refuse conflicting letters for one node in either proposer order, instead of letting the last sidecar
  line silently win. Atomic replacement preserves the previous file if writing fails. Three regression cases
  reproduce these failures before the fixes; the advisor suite now has 79 cases.
- **THE VISIBILITY VERDICT FOR EVERY FILE, AND THE DELETION PROPOSER (2026-11-09; Phase 1 of `docs/Workshop-Advisor-Plan.md`).**
  `tools/advisor/probe_vis.sh` compiles `tools/advisor/ProbeVis.cs` against the editor sources and runs the Vehicle Lab's own
  probe (`VehicleProbe.Run`: escape rays over one BVH of the whole file, the inside-out count) over every GLB the corpus reads
  (`corpus.py --list`), as a 64-bit process: 53 files in about 40 s (38 and 44 s wall on two runs). `corpus.py --probe` joins the verdicts by glTF node (a
  single-mesh file's loose parts fold onto their node), checks each file's size and write time against the table (stale: reported,
  falls back to the recipe's verdict, named in `vis_from`), and checks the join against the recipes: 1,126 of 1,128 verdicts
  agree, the other 2 are the Lab's -1. The deletion truth was understated: the user splits at the raw file and deletes at the
  split file, so 3,432 rows a later stage file marks X read as kept (the Espana's raw file 2,000, the Dragon's 1,290); `carry_later_marks`
  carries the X back as `mark_later` by name and vertex count (3,432 of 3,432, no conflict) and the delete tasks count it.
  `tools/advisor/proposers/delete.py` proposes X for an interior part up to A of the model's largest extent or any part up to
  B, A/B learned on the other models at F0.5 with ties to the stricter rule: leave-one-model-out on the 27,354 hand-judged
  parts, 86 % precision and 52 % recall (5,180 proposed, 4,443 right) against 84 % / 13 % for every interior part and
  39 % / 15 % for the smallest tenth; the rule is interior up to 10 %, anything up to 0.05 % on 23 of 26 folds. Where it is
  wrong: the Romanic's tiny parts the user fused instead of deleting (all its 494 carry a fuse letter; 603 of the 737 wrong do);
  where it misses: 3,696 exterior parts, four in five between 0.07 % and 2.7 % of the model, Phase 4's question. Proposers share one
  `<file>.glb.marks.proposed.txt` by letter (`proposers/common.py`). 58 unit cases in the gate.
- **PR #275 review, round 1 (2026-11-09).** Independent reviewers verifying by execution. Both proposers score their
  grid as exact fractions: the float F-beta put two rules with different counts at the same score a last bit apart,
  so the documented tie rules could not run for them (the real corpus learns the same rule either way, 23 of 26
  folds). A zero threshold now switches its
  clause off (a zero-extent part is not "under 0"). A held-out model without a verdict abstains with its reason instead
  of aborting the whole evaluation. The delete CLI leaves the user's fuse-group parts alone beside S and T, says which
  proposals the user already deleted later or ignored, and under `--write` refuses a models root without the model's folder. The
  evaluator counts a file judged only at a later stage. The corpus takes the models root absolute (a relative one listed
  absolute paths and then joined none of them), carries a later X only along stage tokens and never onto an unnamed
  node, reports a conflict (X at one later stage file, unmarked at another of the same or a higher stage), a repeated FILE line, and a probe node
  the file lacks; `--list` writes UTF-8 and the C# host flattens tabs and line breaks out of names and messages. The
  proposals file keeps hand-added `#name|` lines. 70 unit cases.
- **PR #275 review, round 2 (2026-11-09).** Planted defects against the new tests (every round-1 fix was caught; six
  behaviours had no fixture and have one now: the write-time half of the staleness check, the abstention when no
  grid rule reaches a training deletion, the carry-back's same-folder, stage-order and self-mark rules, a fold with
  some blank verdicts). The evaluator names a fold the proposer abstained on, with the reason and the positives it
  holds, instead of scoring it as silent misses. The delete CLI leaves the proposals files alone when it could not
  look (no verdict on the model's rows); looked-and-found-nothing still clears its lines, as the Split proposer's
  merged rule has it. The proposals file is read strictly: a file saved in another code page is refused by name and
  left as it is, where round 1 had read it with replacement characters that match no part. The Lab's -1 is no
  verdict. Both CLIs print UTF-8 on a redirected stdout. The docs' claims were measured again: F1 does NOT learn the
  same rule (every interior part and anything up to 0.1 %, on 24 of 26 folds); the 3,696 misses are every exterior
  miss, four in five between 0.07 % and 2.7 % of the model, not "between 0.1 % and 3 %"; the probe's 30,740 rows fold
  onto 30,053 corpus rows with 1,681 interior. 73 unit cases.
- **PR #275 review, round 3 (2026-11-09).** The documented workflow run end to end on a scratch tree (list, probe,
  join, a file changed after probing, the evaluator, both proposers' writes in both orders, a model without a verdict,
  a proposals file in another code page, a relative and a trailing-slash models root, a folder with a space and a
  non-ASCII letter): one defect, round 2's own. A proposer returns nothing for a task it does not serve before
  clearing its last-rule note, so the delete proposer's abstention on one task was printed under the split task's
  table for models that had verdicts; both proposers clear first now and the evaluator clears before every fold. The
  split CLI refuses a models root without the model's folder as the delete CLI does, instead of a traceback. The delete
  CLI's docstring says which abstention clears the X lines (no rule learned, as the Split proposer's merged rule) and
  which leaves them (no verdict); the proposals file's header names both proposers' letters. A blind read of the whole
  diff found an older defect the proposer inherited: a blocked mesh (a non-TRIANGLES primitive) under a translated node
  had nan for its centre and -inf for its size in parts.csv (1,246 rows of the export; an empty loop over vertices the
  analysis never read), and -inf is under every size threshold, so the delete CLI proposed every such part - the
  CoastalMonitor's 10 proposals were all of them, one a 369-vertex external part. The corpus leaves a blocked mesh's box
  empty now (features cache v5) and the proposer never calls an unknown size small. A probe table row cut short (a host
  killed mid-line) is reported rather than dropped. 76 unit cases.
- **PR #276 review (2026-11-09).** The deploy timing wrapper now returns the runtime's actual exit status after
  printing its logs and wall time, refuses missing oracles and failed warm-ups, and allocates separate artifacts
  for every invocation instead of deleting shared output directories. It honors `HAF_UNITY_PROJECT` consistently
  with the deploy drill (`HAF_PROJECT` remains a fallback). Eight shell integration cases run in CI and the push gate.
- **Bake timing lines, and two whales of the T-62's bake (2026-11-09).** The animated bake path prints one Console line per
  stage, `[Factory] <name> timing: ...` (the static path has had its since 2026-09-13), and the in-process deploy conversion
  its own `deploy timing:` phases; the in-process drill prints them as `TIMING` rows. Measured on the T-62 under Unity's Mono:
  the role clips (7c) took 34 of the conversion's 41 seconds because the port, like the script, recalculated a curve's handles
  after every `keyframe_insert` - a square of the frame count. The handles are a function of the keys alone, so the port now
  recalculates each touched curve once after the last role: 7c 34.3 s -> 0.3 s, the conversion 41.8 s -> 6.4 s, the file byte-
  equal to Blender's (the live deploy drill; a unit test holds per-insert against once-at-the-end bit for bit). In the editor,
  the GLB rig import created a material asset per source material (the T-62 has a hundred) and deleted the previous bake's one
  by one, each its own asset-database pass - 211 `Asset Pipeline Refresh` cycles in the Editor.log of one bake; the deletes and
  the creates are batched in `StartAssetEditing`/`StopAssetEditing` now, the prefab saved after the batch closes. New
  `tools/deploy_time.sh <model>`: one recorded conversion under Unity's Mono with the drill's own compile, wall time and laps.
  Re-bake and read the timing lines: whatever stage is still big is the next one.
- **PR #273 review (2026-11-09).** The Split proposer abstains when no threshold rule finds a training split rather
  than choosing its loosest rule at zero F1. Proposal writes refresh every raw/cut file represented in the corpus,
  including files with zero proposals or only blocked parts, so a rerun cannot leave an old S proposal behind.
  Live marks remain untouched; regressions cover unsupported training and repeated CLI writes (45 advisor cases).
- **THE SPLIT PROPOSER (2026-11-09; Phase 1 of `docs/Workshop-Advisor-Plan.md`, first proposer).** The corpus now carries
  the island count the user reads in the Cutter's row: the probe's 1 % distance merge (`GlbDisconnectedParts.AnalyzeMesh`,
  vertex-distance grid, the principal-axis gate for elongated islands, the pair budget) is ported into `corpus.py` as
  `islands_merged`, with each island's share of the part's triangles. `tools/advisor/proposers/split.py` proposes S for a
  part with at least K merged islands, T triangles and B islands of 1 % or more, K/T/B learned on the other models by
  exhaustive search maximising F1: leave-one-model-out on the 10,457 splittable parts of the 11 marked files, 74 %
  precision and 78 % recall (187 proposed, 139 right) against 18 % / 79 % for the best size heuristic; the learned rule
  is 6 merged islands and 5,000 triangles on 9 of 10 folds. F0.5 was measured and lost (72 % / 68 %); a size percentile
  added nothing. The proposer's first run proposed nothing: the evaluator's held-out allowlist predated the new columns
  and stripped them - the allowlist and a label set now partition the corpus columns under a test, and the proposer
  fails loudly on a row without its features. `--write` puts `<file>.glb.marks.proposed.txt` beside a model's raw GLBs,
  never the live sidecar. 43 unit cases in the gate.
- **PR #271 review (2026-11-09).** The evaluator no longer hands held-out truth, roles, user marks, fuse outcomes or
  saved dials to proposers; copied fold records also prevent in-place normalization from changing scoring truth or
  later folds. Sidecar indices now follow ASCII Int32 rules, including overflow and long zero-padded tokens; ambiguous
  legacy names such as `Hull|3` are resolved against both readings instead of guessed. Nanosecond cache timestamps
  prevent stale features after equal-size edits within a second. The advisor suite now has 35 cases, including the
  regressions that failed before these fixes (`docs/Testing.md`, `docs/Workshop-Advisor-Plan.md`).
- **THE WORKSHOP ADVISOR'S CORPUS AND BASELINES (2026-11-09; Phase 0 of `docs/Workshop-Advisor-Plan.md`).**
  `tools/advisor/corpus.py` turns every decision the user made in the Workshop and the Lab - the S/T/X marks, the fuse
  letters, what the fuse reports fused, the recipes' roles and dials - into one table beside the features a proposer
  can see, joined by node index and unique name as the Workshop resolves a sidecar; a standard-library glTF reader, no
  numpy. 30,053 rows over 53 decision-bearing GLBs plus 3,388 carried from FBX and second-model recipes; 24 of 26 recipes join every part (the Ozhiga's parts are loose
  parts of one mesh, the Saleg's recipe is stale against its re-fuse). Two things the join taught: Blender-probed
  recipes name duplicates `Box.001` where the Cutter says `Box_2` (74 parts join by node order), and a Split's children
  reference the parent's whole POSITION accessor, so counting the accessor made every child hundreds of singleton islands.
  `evaluate.py` scores proposers on held-out models; the baselines in the plan say Split first (island heuristic: 79 %
  recall, 18 % precision), then the visibility verdict into the table, and that the saved dials sit above 30k projected
  vertices on 12 of 16 recipes, so the dial solver's objective must be restated. Two rounds of review before the push,
  one independent: line and point meshes are blocked as the Workshop blocks them (1,246 rows had been one island per
  vertex and 1,035 false split candidates), the Workshop's own first-load deletions of two-triangle parts are marked
  `auto_mark` and the deletion task is scored with and without them (1,673 of 6,998 X marks are the tool's; by size
  alone the user's own deletions come out at 24 % precision, 14 % recall), a dial a recipe lacks reads as the Lab's
  default, a node cycle or a malformed GLB is one report line instead of a dead run, and the sidecar reader skips what
  the Workshop skips (BOM, stray spaces, a letter outside A-Z, a v2 line without an index). 28 unit cases in the gate
  (`Tests/test_advisor_corpus.py`); the Bake Tests row waits for the first proposer.
- **THE RIG_ANIM PORT TAKES A MESH ON A JOINT NODE (2026-11-08).** A file with a mesh on a joint was left to Blender by
  name; stage 1 now gives the importer's `.mesh` child its real properties (`ImportRig.JointMeshProperty`, the probe's)
  instead of the identity. Two drill fixtures, posed at frame 1, one with bones 1.5 long under an armature scaled 2: 164
  jobs, the three new ones equal to Blender at every stage and exported in process; three plants (the identity, a fixed
  bone length, the wrong length) each fail only their own jobs. A unit test holds the matrix to Blender's row. The
  vehicle_rig port shares the import but keeps such a file Blender's by name: its drill has no such fixture
  (`docs/Testing.md`).
- **THE PROBE HOLDS A MESH ON A JOINT NODE TOO (2026-11-08).** The importer moves a mesh off a joint onto a `<id>.mesh` child
  under the bone with the default transform; the probe now gives that child its own matrix through the bone chain
  (`ImportRig.JointMeshProperty`), beside the joint's entries the skinning reads; a placement on a split-off child (a mesh
  on the armature node, a skinned mesh) detaches nothing. Two new fixtures and five jobs (animated joint, a far turret, second model,
  orientation, placements): `FULL=1` live 178 files, 0 failed, 30 bone-hung parts held, none counted, every new job failing
  under the plant of its own fix; Blender's rows for both fixtures in the unit suite too. A skin without joint weights,
  which the importer moves under the armature unskinned, is counted wherever it hangs and left to Blender (none among the
  72 real sources). 23 rounds of review before the push, one of them an independent reviewer (`docs/Testing.md`).
  The Lab keeps a model with a mesh on a joint in C# (`docs/Testing.md`).
- **PR #265 review (2026-11-08).** Conflicting MATRIX/VERTEX bone flags no longer exempt held bone-chain values from
  comparison. A single `under-bone` flag previously skipped both diagnostics, even when the other said `bone`; duplicate
  diagnostic rows could leave an overwritten exemption too. The comparator rejects both malformed inputs. Ten Python
  regression cases cover valid held/count-only rows, changed held values, conflicting flags and duplicate diagnostics
  (`docs/Testing.md`).
- **THE PROBE READS THE BONE CHAIN: A MESH BELOW A BONE IS HELD TO BLENDER, AND THE LAB PROBES IT IN C# (2026-11-08).** A mesh
  node below a joint is, in Blender, an object parented to the bone (`ob_parbone`); the probe composed it as the node chain,
  so the drill only counted those rows and the Lab handed any such model to Blender. The chain was already in C#
  (`BlenderWorldMatricesPosed`, the rig_anim port's); the probe now takes it for every node below a bone at its reference pose
  and derives the box matrix from it. `FULL=1` with live Blender: 171 files, 0 failed, 20 bone-hung parts held bit for bit
  (the dug-out canoe's 19 cloth and rope parts, the bonechild fixture the drill had left out), 1 counted (a mesh ON its joint,
  which rig_anim leaves to Blender too); the plant fails. The Lab's in-process probe keeps a model with a mesh below a bone
  in C# on a plain probe. Three backlog entries crossed out: this one, and two closed on 2026-10-03 and never marked (the
  skinned float32 chain, the Dragon's grazing rays), confirmed by the same run (`docs/Testing.md`).
- **PR #264 second review (2026-11-08).** The namespacing update's wildcard also owned manual directories such as
  `haf-manual.checkpoint`. Enumerating actual producers preserves those names while a regression test checks that every
  script's generated name remains sweepable. A second age scan after sizing preserves files written during `du`.
  Both deletion cases failed before the fixes; `Tests/test_temp_sweep.py` now has 14 cases (`docs/Testing.md`).
- **THE GATE SWEEPS ITS OWN TEMP LEFTOVERS; EVERY SCRIPT'S TEMP DIRECTORY IS NAMESPACED (2026-11-08).** `%TEMP%` held 47,781
  entries and 88 GB, 28 GB of them ours: the gate emptied its mktemp directory after the steps but never removed it (1,165
  empty `tmp.*`, one per run), drills killed mid-run left theirs (12 GB), the vehicle rig drill's `vr.*` (10 GB), the Unity
  drills' `haf-*` (3.9 GB), two test suites' directories whose cleanup swallowed failures (2,239 + 136). The gate removes its
  directory at exit and runs `tools/temp_sweep.sh` first in both modes; the PR's first push gate swept that 28 GB (3,634
  entries). After the review the sweeper owns only exact generated names, so every `mktemp -d` in `tools/*.sh` is
  `haf-<producer>.XXXXXXXXXX` now (the gate `haf-gate`, `vr.*` is `haf-vehiclerig`, each drill its own) and a test refuses an
  anonymous one. `Tests/test_temp_sweep.py` (`docs/Testing.md`).
- **PR #264 review (2026-11-08).** Automatic temp cleanup requires a known HAF producer's generated name. Empty
  `tmp.*`, common payload names, legacy `vr.*` and manual `haf-pr*` scratch directories do not prove ownership and stay.
  New gates use `haf-gate.XXXXXXXXXX` and remove their directory at exit. A candidate's entire tree must be old; recent
  nested writes and failed age/size inspections preserve it. Missing/empty option values are rejected; housekeeping
  errors/timeouts no longer fail validation. Isolated sweeper tests run in the gate and CI (`docs/Testing.md`).
- **PR #262 review (2026-11-08).** Re-encoded image hashes are checked against Blender's actual image payload before
  borrowing it; a changed IMG hash row previously compared equal to itself. Temporary image substitutions are restored
  in a finally block, including when a later image is missing. Two regression cases failed before the fix; all 2,581
  tests now pass. The live SHA control explicitly uses the JPEG fixture and requires image-borrowing coverage, and a new
  re-encoded-image hash tamper checks the row-to-file link independently of the complete-file SHA.
- **THE RIG DRILL COMPARES EVERY EXPORTED FILE WHOLE: A RE-ENCODED IMAGE'S BYTES STAND IN FROM BLENDER'S OWN FILE (2026-11-07).**
  An export with an image Blender re-encoded (a JPEG albedo's PNG) skipped its whole file's bytes - the gate blind spot the
  2026-10-20 sha tamper fell into, OPEN since. `GlbRowsCompare` now reads such an image's bytes out of Blender's file and
  compares the rest bit for bit; the rig drill hands it every shard's work directory (`RIGANIM_GLB_DIR`, part of the oracle's
  record); the shell requires every exported file compared whole (140 of 140) and holds a second sha
  control and tamper on an image-bearing export. The plant (the old skip back) FAILS the drill: 131 of 140 exported files compared whole; 2,579 unit tests
  (`docs/Testing.md`, `docs/Review-Backlog.md`).
- **PR #261 review (2026-11-07).** Integer JSON tokens beyond Int64 remain exact BigIntegers, including through extras
  round trips. JSON nesting is limited to 64 containers with a normal refusal. Correct float rounding now compares exact
  integer ratios rather than constructing decimal midpoints digit by digit; common short decimals use one operation on
  exact operands. On Unity's 64-bit Mono the 470 KB / 10,000-node parse fell from about 1,000 ms to 51–61 ms; the 70 KB
  small-number case fell from about 46 seconds to 33 ms. 110,958 Python float tokens match bit for bit on Framework and
  Mono, including rounding ties and fast-path boundaries. The loader revision invalidates old deploy/rig conversions and
  GLB/glTF/FBX extraction caches. Fifteen regression cases bring the suite to 2,577 tests.
- **THE glTF READER READS THE JSON GRAMMAR ITSELF: A ULP, NOT A SIGN (2026-11-07).** The backlog's `-0.0` entry re-measured:
  Newtonsoft's reader and .NET's `double.Parse` do read `-0.0` as `+0` (on .NET Framework and on Unity's 64-bit Mono alike),
  but the sign is unobservable through Blender - the importer's `rotation_after @ t` is a double sum seeded +0.0 and the
  quaternion chain absorbs it on every shape tried (38 root nodes), the exporter writes `-0.0` as `0`, and the port modelled
  that seed already. What the reader did lose is a ulp: Unity's Mono reads about 1 in 4,000 shortest-repr tokens (what
  json.dumps and Blender's exporter write) one ulp off, and 6 of 800,000 tokens beside a float32 boundary cross it, so the
  imported float32 location differed from Blender's. `GlbReader.ParseToken` now reads RFC 8259 itself into Newtonsoft's
  tree, every float token through `BlenderDeploy.ReadPythonFloat` (correctly rounded, the sign kept), integers as longs,
  `NaN`/`Infinity` as Python takes them, a repeated key last wins, what the grammar refuses refused by position. Fixture
  `r22_negzero` (the six tokens as translations, the 38 zero shapes) on the deploy export path: PASS (the decisions 236 jobs, the posed state equal bit for bit, the export 200 jobs' files equal); the plant
  (Newtonsoft's reader back) FAILS: r22_negzero, 6 of 49 location sets differ, RT0 here -0.003120094 against Blender's -0.00312009384; 2,562 unit tests. The stale `StrCaseCmp` backlog entry crossed out
  (fixed 2026-11-01, held by `r8_names`). The plugin does not compile the editor's reader.
- **A SLICED ATTACK OR MOVE ROLE CLIP KEEPS ITS TRANSLATIONS ON THE LEGACY PATH (2026-11-07).** The legacy floor table
  now uses resolved action identity in Blender and C#; sliced role names previously matched nothing. Review of PR #260
  also closes a cross-action leak: an attack-qualified Root path preserved a below-floor move slice (0.2083 units) and
  amplified it to 20.8333; deploy/primary clips could inherit it too. Each legacy action now owns its permitted paths.
  `fx_s3_keept_kept` keeps the attack's three translation curves and strips the small move's; five more fixtures cover
  primary/deploy isolation, large move slices, literal `_rebaked` names, shared actions and the existing garbage veto.
  Ten unit cases cover those rules and native-cache invalidation. The conversion rest-fold retains its existing global
  keep set; V2 inputs still avoid legacy amplification. Old native rig caches are retried after the revision bump.
  MEASURED on the registry's one legacy keepTranslations recipe (UniversalTanks, `move=deploy;idle=deploy[0..0]`): Blender's
  dump under the script before and after the review differs in the idle slice alone - `deploy_idle_0_0_1` loses 315 location
  curves (105 track-link bones x 3 channels, 819 -> 504 fcurves) whose keys are ALL zero at both frames (RIGANIM_KEYS=1), the
  rest position either way; the move clip's 315 kept curves are unchanged. A byte-level change to that bake, not a visual one;
  not re-checked in game. The FULL live drill (PASS, 165 jobs, 156 equal, 9 left by name, UniversalTanks among the equal) holds the port equal to Blender on it; the plant (the port
  keeping a qualified path in every clip, the old global set) FAILS on fx_s3_keept_kept, fx_s3_keept_deploy and fx_s3_keept_named_action.
- **rig_anim.py's SOCKET-SORT EXIT NO LONGER READS A FREED EDIT BONE; ITS TWO FIXTURES ARE TAKEN BY THE PORT (2026-11-07).**
  The "would sort BEFORE its parent" exit printed `_parent.name` after `mode_set('OBJECT')` had freed the edit bones: the right
  name once in four Blender runs, an empty name once, garbage twice (one run's dump died of a UnicodeDecodeError, another's
  garbage carried a tab and failed the drill's row consistency). The name is taken before leaving edit mode, as the no-parent
  exit already took its bone list; the C# port models the exit instead of leaving it by name, and `fx_s4_socket_sort` and
  `fx_s4_socket_unicode_sort` (a non-BMP parent name in the message) are EXIT:4 jobs the drill holds to the script's own
  RIGANIM ERROR line. The rig_anim drill alone with live Blender: 147 of 156 jobs equal, 9 left by name; the plant (the
  script's old read) passed the drill once - the undefined read printed the right name that run - so it was measured directly: six Blender runs of the two jobs with the old read, 6 of 12 exits died in the dump (a UnicodeDecodeError on byte 0xd8 of the freed name) and 6 printed the right name; six runs with the fix, 12 of 12 right. No registry recipe reaches the exit (a socket sorting before its parent is a refused bake either way).
- **THE GUN'S RECOIL DEFECTS FIXED IN vehicle_rig.py AND ITS PORT TOGETHER - THE BREECH CLEARANCE IS MEASURED AT LAST (2026-11-07).**
  The recoil-side entries open in the backlog since October, each fixed in the script and mirrored in the C# port so the parity
  drill holds the fix: the arc's bore came from `gun_axis` (trunnion -> muzzle), a float32 residue at a pivot of 1.0 (+Y on
  `fx_r_pivot_end`, zero on the Wespe's coordinates), now from the breech -> muzzle span; a tube whose marked points coincide
  made stage 4 die of `ZeroDivisionError` (`fx_r_gunpoint`), now a `*** WARNING` in stage 3 and no recoil arm; the breech
  clearance searched `Mesh_RecoilArm` while the tube rides Barrel as `Mesh_Barrel`, so no rig ever printed one - and had it
  found the mesh, its trunnion was bound only by the deploy block (a NameError) and it rotated world points by the pose bone's
  bone-frame quaternion; now the Barrel mesh, the trunnion from `gun_axis`, and the lift as a world rotation (`deployed_world`).
  The port models the clearance in float32 as mathutils computes it (two unit cases from the fixture's own numbers: 0.90 above
  the floor; a buried breech 1.22 below it). The initial drill: 152 of 165 jobs equal to Blender row for row (13 left by name), 8 jobs
  print the clearance line and 4 the warning (the new `fx_r_recoil_buried` and three e3 fixtures at 45 degrees), `fx_r_gunpoint`
  now completes. Saved recipes: only the M114 has recoil on a tube (pivot 0.25, 45 degrees); its bore is now the breech->muzzle
  direction instead of trunnion->muzzle, the same line, so its arm and Recoil keys move by a float32 rounding of that direction
  (measured by the plant: the arm's pivot z -1.00974929 -> -1.00974917, one ulp; not re-checked in game), and its bake now prints the breech clearance the Editor-Tools walkthrough measured by eye
  (`docs/Testing.md`, `docs/Review-Backlog.md`). Review also fixes Deploy at the muzzle pivot: its collapsed direction
  reversed elevation and the clearance result. Both runtimes now lift about the full bore; six physical unit cases and two
  Blender fixtures cover +/-45 degrees at the end pivot, with derived clearance and below-ground warning values.
- **THE TREAD RIG'S ORACLE MADE SOUND - TWO vehicle_rig.py DEFECTS FIXED AND FIXTURED (2026-11-06).** Before the tread rig
  (d6, the last unported part of the Vehicle Lab's script) is held to Blender, the script it would be held to is: the carrier-blend
  fallback's vertex groups were created from a set in Python's randomized string-hash order (two Blender runs, two orders of the
  nine groups), now `sorted`; the recoil sign test read a module-level `_tc` the track loops had rebound to the last track's
  centre, and for a tube more than the arc radius below the tracks kicked the muzzle TOWARD the target (measured on the new
  `fx_r_tracks_recoil`: 0.28 units forward under the old script, 0.28 back under the fix), now the tube centre travels in
  `recoil_geom`. `tools/vehiclerig_drill.sh` dumps the new live-track fallback fixture twice and holds the runs equal (the
  plant, the sort reverted, fails it). Review adds an independent exported-skin/joint recoil measurement: reverting the sign
  fix previously still passed because C# leaves live tracks before comparing actions. Both fixtures are now mandatory, the
  nine carrier groups checked in sorted order, and complete old-centre/no-kick exports must fail the motion check. No saved recipe changes (the Jagdpanzer's tracks are static, the Bradley has no recoil).
  The port itself stays deferred, re-measured: the Bradley is left at stage 1 by name as a skinned .fbx even with the native
  FBX reader, so d6 would still turn no recipe equal (`docs/Review-Backlog.md`).

- **THE GLB WRITER DRILL RUNS ON UNITY'S 64-BIT MONO (2026-11-06).** Under the parity gate's thirteen parallel drills the
  writer drill's 32-bit `mono.exe` ran out of memory writing the 121 MB `salegs_revenge_split_fused.glb` (116 of 117
  written; "Insufficient memory to continue the execution of the program") and passed alone minutes later - a rerun, not
  a regression, but a stamp the full run could not write. `tools/glb_writer_drill.sh` now runs its write and read-back
  steps through `tools/deploy-drill/MonoHost.cs`, the editor's own 64-bit runtime the FBX scene drill already uses.
  Measured: 117 files, 1,419 MB, written and read back equal field by field in 3.5 s; the two largest sources (160 MB
  Bradley, 121 MB Saleg) written by both runtimes are byte-identical, in the same wall time; the 200 MB round-trip cap
  stays as a time bound (no source is over it today). Backlog entry closed in `docs/Review-Backlog.md`.

- **THE MECH'S POST-FIX BAKE IS ACCEPTED IN GAME (2026-11-06).** The light assault mech, re-baked through the Factory on
  the FBX route after the connected-bone placement fix (PR #250) with 'Keep extracted texture' ticked, stands, walks and
  wears its green skin in game - the user's check, the first in-game look at a post-July bake of the mech. Player.log:
  its own skeleton and four clip collections (base, move, attack, idle) injected, no error or warning line, the smoke
  test PASS on 43 models; the frame cost 530 µs per frame at 30 fps. Recorded in `docs/Review-Backlog.md` on the rig
  route's acceptance gate: the mech's leg of it is done, the 23 glTF entries' in-game check on the C# route remains.

- **THE RIG DRILL MEASURES THE DIRECT FBX IMPORT AGAINST ITS ROUND TRIP (2026-11-06).** Since 11-03 a skinned or animated
  `.fbx` stays on the FBX route by name because the drill's Blender side runs on the glTF round trip, not on the `.fbx`
  the shipped route imports; the row that would show the two equal, or not, for a file was owed. Step 6g of
  `tools/riganim_drill.sh` now runs Blender's stage dump once more on every `.fbx` job with the `.fbx` itself as the
  input and `tools/riganim-drill/route_rows.py` holds stage 4 and the export of the two runs against each other per row
  kind: a job the in-process wrapper leaves by name may differ (its ROUTE lines are the measurement), an equal one left
  is a NOTE that the leave could be lifted, and a job the wrapper takes must be equal or the drill fails; the direct
  dump against itself must be equal (the comparison's control). Review closes false equality on empty or early-exit
  dumps: both sides must contain four completed stages and a successful GLB export, and the direct dump is structurally
  validated against the requested jobs. Duplicate jobs and malformed framing are errors; fallback report parsing keeps
  colons in job keys. Thirteen regression checks cover the verdicts, incomplete evidence, framing and row multiplicity. The mech's gap, measured: 3,863 rows of stage 4 and the export differ -
  the joined mesh itself (9,967 vertices directly against 32,388 through the round trip's split vertices), every bone's
  rest, the fcurves, and the exported channels (STEP with 2 keys against LINEAR with 160) - so the leave stands, with
  numbers. The parity stamp refreshed with the drill run.
- **A SINGLE-MATERIAL ANIMATED RE-BAKE LEFT THE PREVIOUS BAKE'S PREVIEW CLONES BEHIND (2026-11-05).** The animated
  bake persists one atlas-remapped clone per skinned renderer (`<name>_PreviewMesh.asset`, `_PreviewMesh1`, ...) and
  both preview loaders - the Factory's rest view and the Animation Lab's playing clip - read the whole set and
  substitute each clone for the renderer whose vertex count it matches. The sweep of that set lived inside the
  multi-material branch of the preview-prefab step, so a re-bake of the same name on the single-material route (or a
  model whose materials were merged since) kept the stale set: the preview then paired old geometry with the new
  atlas, or reported `UNMATCHED` and told you to re-bake, which did not clear it. The static route had its own sweep
  (E7) since 08-19; the animated route now sweeps the full numbered set on every bake before persisting its own
  clones (none, on the single-material route). `tools/bake_commit_unity_drill.sh` gained a row that plants two stale
  clones, runs the preview step on the single-material route and requires an empty set and a written prefab, then
  plants three and runs the multi-material route and requires exactly its one clone; the first row fails on the
  previous baker (follow-up from the review of #248).

- **THE DROP WATCH'S WEAK TABLE CRASHED THE GAME LOADING A 180-TURN SAVE (2026-11-05).** Loading a late-game save with
  the 2026-10-31 plugin, Player.log filled with `[Buffers] drop watch: Specified cast is not valid` - 4,600 lines, one per
  mesh registration - and then the game died natively inside `MeshDropWatch.After` reading its own failure record
  (`Enumerable.ToArray` over the record's dictionary, an access violation). The record came out of a
  `ConditionalWeakTable<object, State>` keyed on the GPU content layer: Unity's Mono hands a COLLECTED ephemeron value
  back out of that table once the collector has run over it, the same castclass the editor's probes and fuses hit on
  2026-10-27 (PR #208 replaced the editor's table; the plugin's two were left standing, and the attack gate's never runs
  because HoldFire is off). The only cast in that method is the table's; the game and the editor project both run the
  incremental collector (`boot.config gc-max-time-slice=3`, `gcIncremental: 1`), and 30,000 rounds of the same calls
  on the standalone mono.exe with that collector on did not reproduce it - the embedded runtime is the only witness,
  so the plugin now holds no `ConditionalWeakTable` at all. `WeakKeyed<T>` (Patches/WeakKeyed.cs) is the editor's
  replacement made shared: a list of weak keys under a lock, swept on every touch, matched by reference. The drop watch
  and the attack gate use it; `Tests/SessionStateTests.cs` refuses weak-table storage in static and instance fields,
  including generic containers, arrays and property backing fields (the review caught the static-only guard's bypass).
  Factories run outside the map lock and recheck before publishing one canonical value: re-entry previously inserted
  duplicate records, and waiting on another thread using the map blocked that thread. WeakKeyed has its own tests (collected keys
  swept, a live key's value kept across collections, the found index tracked across a sweep below it) and the drop
  watch one (a dropped layer's record goes, a live layer's stays across collections). GC fixtures keep temporary keys
  rooted until their initial counts are captured; a collection between dropping those keys and reading the count
  previously made two tests fail even with correct storage. Five review regressions reproduced before their fixes.
  The helper also passed a Unity 2021.3.1 embedded-Mono probe with incremental GC, allocation pressure and parallel
  lookups. 2,515 tests. The two first WeakKeyed tests had the same hole the review closed elsewhere (their keys died at
  their last use, so a collection from a parallel test class swept them before `Count`): on the merged master they failed
  4 runs in 10, with the keys held to the end 0 in 10.
- **THE PLACEMENT STRETCHED EVERY CONNECTED BONE CHAIN - THE MECH'S LEGS HUNG IN THE AIR (2026-11-03).** The light
  assault mech re-baked on the FBX route with its legs apart from its body, in the Lab's playing clip and in the rest
  pose. Not the preview: the rest skeleton rig_anim.py writes differs from the July bake's - bone heads moved by
  unequal amounts and bone lengths doubled along the legs - and running every rig_anim.py version since July on the
  mech's `.fbx` puts the change at the placement of 2026-09-20 (`an animated bake lands where a static bake lands`).
  The cause: a CONNECTED child's head IS its parent's tail in Blender's edit bones, one point with two names, and
  the placement moved every bone's head and tail by the delta, so a shared point moved once per name and a connected
  chain stretched by one delta per link while the mesh moved by one. The mech has 19 of 31 bones connected (Blender's
  FBX importer connects a child that starts where its parent ends); no other animated recipe has a connected bone
  (all are `.glb`, and the glTF importer connects none) - measured over all 42 - which is why the frigate the
  placement was drilled on (two unconnected bones) never showed it, and why the rig drill could not: its Blender
  side for an `.fbx` is the glTF round trip, which strips the connection. The placement now sets every bone from the
  positions read BEFORE any move (the July skeleton moved as one piece, bone for bone, 31 of 31). The C# port holds
  its own points per bone and never had the defect. New in the parity mode: `tools/riganim_connected_drill.sh`
  builds a three-bone connected chain with a skinned mesh off the origin, runs rig_anim.py on it and reads the slim
  FBX back. The review found that relative-only checks accepted disabled placement and doubled export scale; the
  fixture now holds 14 independent checks of absolute heads, input lengths at the fixed export scale, every parent
  and connection, finite geometry and centred/grounded mesh bounds. The leaf's length compares to the imported
  input (FBX infers its tail). Every run also rejects the old bone loop, missing placement and wrong-scale controls;
  crashes and missing output do not count as numerical rejections. The mech
  still needs `Keep extracted texture` ticked: its albedo is a hand-kept file the source-change hygiene removes.
- **THE PREVIEW CLONE IS THE RIG'S SUBMESHES MERGED - THE REVIEW'S CHECK SKIPPED EVERY REAL ONE (2026-11-03).** The
  review of the entry below compared a persisted atlas-UV clone with the rig submesh by submesh, and the Factory writes
  that clone with the rig's submeshes MERGED into one (one atlas material, one submesh, `BuildMultiAtlasAndRemap`), so
  the playing-clip preview of every multi-material entry skipped its clone and wore the atlas with un-remapped UVs.
  Measured in a fresh Unity project on AssaultInfantry, OrganGun, UniversalTanks and Zeppelin: vertices, bone weights,
  bind poses and the merged index list all equal, `IsAtlasClone` false on 4 of 4. `IsAtlasClone` now compares a
  single-submesh clone against the rig's submeshes concatenated in order (triangles only, as the Factory merges them)
  and a clone with the rig's own submesh count submesh by submesh; the Unity drill gains the merged shape and the same
  triangles merged in another order. The review also sizes the playing renderer's material slots AFTER choosing its
  mesh: the merged clone had retained 2/3/100/2 original material slots on the four real entries, redrawing its one
  submesh that many times. Each now uses one atlas material. The Unity drill has 43 checks, including the actual
  Factory writer, atlas colour samples, persisted clones in both preview loaders and the material-slot regression.
  The static `_Preview.prefab` references the clone directly; the grounded rig/prop rest preview uses the same
  substitution rule as the playing preview. Preview-only.
- **THE ANIMATION LAB PREVIEWS THE SKIN, AND A PREVIEW CLONE ONLY WITH THE RIG'S OWN BIND POSES (2026-11-03).** The light
  assault mech is drawn in game with its retexture (the entry's Texture file, the green repaint, with brightness 1.5,
  desaturate 0.85 and a +50/+50/0 tint), never with its bake atlas - and the Lab's previews wore the atlas alone, so the
  camouflaged mech previewed grey and orange and read as "the texture is gone". A `Skin` toggle (on by default) dresses
  the body renderers of both previews in the skin PNG from the pack's `skins/` with the entry's adjustments through the
  new `SkinAdjust` (the plugin's AdjustSkin math; the Retexture window's live preview now runs the same code instead of
  its own copy; 4 unit tests). The same afternoon the restored July rig previewed with its legs flying apart: the Lab
  drapes a multi-material bake's persisted atlas-UV clone over the rig when the vertex and bone COUNTS match, and a
  clone left by an earlier bake of the same entry matched by count with another bake's bind poses. Both previews now
  require the bind poses equal by value and say when a clone is skipped. The review also requires matching vertices,
  topology and bone weights, rejects nonfinite bind poses, and searches all candidates before consuming a match (an
  equally-sized incompatible first clone hid a valid later one). Skin refresh keeps the shared material alive for a
  playing clip; an unreadable PNG restores the atlas with a visible explanation and retries on refresh. A fresh-project
  Unity drill holds both loaders, the shared material and runtime pixel math with 24 checks (nine failures reproduced
  before the fixes). Preview-only: nothing baked or shipped changes.
- **A SKINNED OR ANIMATED .FBX STAYS ON THE FBX ROUTE - THE ROUND TRIP IS NOT THE FBX ROUTE (2026-11-03).** The first
  GLB-route bake of the light assault mech, the entry the previous entry freed from Blender, came out as scattered pieces
  while the FBX route's bake is the mech, and both read the same `.fbx`. The cause is not in the port's rows: rig_anim.py on
  the FBX route imports the `.fbx` directly; the native reader writes Blender's FBX-import-plus-GLB-export round trip of it,
  and so does the rig drill's oracle for an `.fbx` job (step 6f, `oracle_fbx_glb`) - a drill PASS holds the port equal to
  the round trip, not to the FBX route. Measured on the mech (`blender_riganim_dump.py` on the `.fbx` against the
  Factory's in-process call): 9 against 8 material slots, the missing texture's placeholder image dropped, placement
  lifted 0.04 against 1.63, the exported root bone's rest 0.38 against 1.6, the round trip's mesh 4.3x its bones. The
  vehicle route has named this since the 6e review (`ReadForVehicle`); the rig route now does the same:
  `HafModelLoader.ReadForRig` leaves a skinned or animated `.fbx` to the FBX route by name (an expected fallback, said in
  the Console; the in-process cache revision bumped so an earlier GLB-route slim of such a file is made again), a static
  `.fbx` is read as before, and the drill keeps holding the reader's round-trip parity on `.fbx` jobs. The deploy
  conversion (`BlenderDeployInProcess`, deploy_convert.py imports an `.fbx` directly too) takes the same leave and its
  cache revision moves with it. Two unit tests hold the limit. So the previous entry's "the mech's bake leaves Blender" holds for the EXPORT rows, not for the bake: the
  mech bakes on the FBX route until a drill row holds the direct import and the round trip equal for its file. Its lost
  colours are a different matter: the file names its textures by the author's absolute paths, none on this disk, and the
  archive beside the model holds them unextracted - both routes find no albedo and bake a 32x32 swatch atlas.
  Review makes that wrapper verdict mandatory: the drill now rejects a restricted FBX written natively even if it
  equals the round-trip oracle, and requires the exact fallback reason with no file, script exit or stage log. The real
  mech's unsafe native-route mutation passed before the review and fails afterwards; eight verdict regressions bring
  the passing unit count to 2,501.
- **THE RIG ROUTE WRITES THE ARMATURE NODE'S OWN CHANNELS - THE MECH'S BAKE LEAVES BLENDER (2026-11-03).** The light
  assault mech's `.fbx` keys its armature's location at the object level, and `BlenderRigExport` left any such curve to
  Blender by name (`'Armature|Armature|ArmatureAction': an object-level curve on the armature`), so the mech was the one
  registry entry whose rig route still ran rig_anim.py. Read in Blender 5.1's exporter (`sampled/armature/channels.py`,
  `sampled/object/*`, `sampling_cache.py`, `fcurves/channels.py`): after a bone's three channels the exporter writes one
  channel per property the action keys on the armature OBJECT itself (location, rotation_quaternion, scale, in
  `get_channel_groups`' order, a group that `needs_baking` listed last), sampled by the OBJECT sampler - per frame
  `parent_mat.inverted_safe() @ matrix_world` decomposed as a bone's, the matrix `BKE_object_to_mat4` of the properties as
  the depsgraph holds them (a curve's value, else the ORIGINAL's, which every earlier action's frame loop wrote at its last
  frame: no reset for an object) -, then `transform(Identity)` and `swizzle_yup`. `BlenderChannelExport` samples them
  after the bones' (the Spec names the armature's node and held properties, a Source its keyed properties under the bone
  name null), `BlenderRigExport.ChannelSpec` feeds the curves and leaves by name an armature with a parent, an Euler or
  delta property and two properties needing baking. Held to Blender live (tools/riganim_drill.sh): the mech's export
  compares - `KNOWN_EXPORTLEFT` is empty - with four fixtures (`fx_groups_legacy`, `fx_armobj_legacy`, `fx_armobj_roles`:
  the fold strips the primary's object curves and the role clips keep theirs, `fx_armobj_onekey`: a baked group listed
  last) and one named leave (`EXPORTLEFT:fx_armobj_parented`); FULL=1: 159 jobs (all 23 animated recipes, 136 fixtures),
  148 equal at every stage, 11 left by name, 0 differ; 138 exports equal, 129 of them byte-identical GLBs; a planted
  defect (the translation swizzle without its sign) was caught on exactly the five jobs that carry object channels - the
  mech and the four fixtures. Found on the way: the drill's ANIM row counted an animation's channels by a formula
  (`ChannelCount`, three per bone) instead of the sampler's output - the first run compared 93 against Blender's 96 on
  the mech with the channels themselves right; and a lone key past frame 0 keeps its right handle at the key's frame
  (`fcurve.update()`'s sort_time_fcurve pulls a handle on the wrong side of the key to it; every earlier lone key sat at
  frame 0, where the zeros already satisfy it) - stage 1 now does the same. The mech itself stays on the FBX route (a
  skinned .fbx is left by name since 2026-11-03), and its Factory bake on that route after PR #250 was accepted in game
  on 2026-11-06 (below); the GLB-route acceptance owed here is the 23 glTF entries' in-game check, not the mech's.
  Review fixes the transform fold for mirrored meshes: triangle winding and corner data (UVs, normals, colors) flip
  together, using the vehicle import's shared helper. `fx_armobj_mirrored_roles` adds animated rotation/negative scale,
  role clips, a second UV layer and colors; it fails before the fix and matches Blender afterwards. The in-process
  revision also changes so old successful outputs and cached Blender fallback decisions are retried automatically.
  The old revision's fallback key is covered by a failing-before/passing-after unit regression; all 2,487 unit cases pass.
  The review's full live run: 160 jobs (23 recipes, 137 fixtures), 149 equal at the modeled stages, 11 named leaves,
  139 equal exports (130 byte-identical GLBs), and all 100 damaged-evidence controls refused.
- **RIG_ANIM STAGE 2: A SHARED MESH DATABLOCK UNDER THE BONES (2026-11-02).** The light assault mech's `.fbx`, read by the
  native reader since step 6f, equalled Blender at stage 1 and hit the port's one named stage 2 limit: a bone-hung mesh
  whose datablock another object shares. In Blender the vertex groups live on the mesh (since 3.0) and the Armature modifier
  on the object, so a bind on one object shows on every object of the datablock, a second bind adds its group and weights to
  the same list and layer, and a plain or static sharer carries them without a modifier. `BlenderRigAnim.RunStage2` now
  mirrors the datablock's groups and weights to every sharer after each bind (the only mesh edit before stage 3's fold
  copies a multi-user datablock, from where the per-object views diverge as the datablocks do); five fixtures
  (`fx_s2_shared_*`) cover two bones, one bone, a plain root sharer, a static sharer and three sharers through the fold's
  copies, the join and the export, and the mech leaves `KNOWN_LEFT` and compares at every stage (154 jobs, 143 equal, 11
  left by name, 0 differ). Its EXPORT was the next named limit, keyed `KNOWN_EXPORTLEFT` in the drill: an object-level
  location curve on the armature (`Armature|Armature|ArmatureAction` - the exporter port did not write the armature node's
  own channels); ported the next day (the entry above). Also corrected here: the 6f review's claim that its skinned-FBX fixture is "compared as an argument failure before the import"
  (it is the reader's named leave with Blender's death after its import recorded - the drill's own verdict row).
  The drill prints each actual export fallback reason instead of labeling every leave an unused skin.
  Shared-mesh coverage uses the original bind plan: clearing a bound object's bone parent no longer counts it as a
  plain/static sharer that the bind leaves alone.
- **THE PNG CODEC'S KERNELS - C++ FOR THE FBX READER'S TEXTURES (2026-11-02).** Measured first: the native FBX reader's
  cost was its textures - the Bradley (eight 4096x4096 PNGs) 10.3 s in Unity's Mono against 0.04 s for the same content as
  a GLB - and the cost sat in the PNG codec's algorithm and zlib, the same on .NET and Mono (Mono's DeflateStream ignores
  the level it is asked). `native/hafpng.cpp` (DLL version 8; `HafNativeKernels.Png.cs`) runs the scanline unfilter and
  pixel expansion, the row packing, the checksums, the composition fills and byte rounding, the zlib compression through
  libdeflate 1.26 (vendored, `native/libdeflate/`, MIT) and SHA-256 through Windows CNG; the managed code is each kernel's
  twin and fallback, a PNG's pixels (never its bytes) are what the FBX model drill holds to Blender. The Bradley reads in
  3.2 s in Mono (4.2 s on .NET), the Ehrhardt in 2.1 s; the untextured mech is unchanged. `Tests/NativePngTests.cs`.
  Review fixes reject overflowing image dimensions before native calls or allocation and serialize SHA-256 first-use
  initialization. The rebuilt DLL passes 64 fresh-process concurrency runs; all 2,486 unit cases pass.
  Restart Unity after pulling: a loaded plugin is never replaced.
- **THE NATIVE FBX READER, STEP 6f: THE PARITY DRILLS ON FBX SOURCES (2026-11-02).** The vehicle probe, vehicle_rig and
  rig_anim drills take an `.fbx` recipe or registry source: the C# side reads it as the Lab and the Factory do (the FBX reader;
  a skinned or animated vehicle `.fbx`, or one the reader leaves by name, is LEFT by name as the Lab leaves it), Blender's side
  runs its script on Blender's own GLB export of the file (`oracle_fbx_glb` in `tools/blender_oracle.sh`, through
  `Tools/fbx_export.py` under the recorded oracle) - the convention the native model is held to. The Bradley recipe is probed
  and rigged in C# against Blender; the light assault mech compares at stage 1, then names its stage 2 shared bone-hung
  mesh limit (no later-stage/export claim). The Ehrhardt recipe (skinned) is left by name. `.obj`/`.blend` sources stay Blender's.
  Review fixes reject missing/stale oracle GLBs, track linked FBX textures in recorded inputs, remove named-left probe
  inputs before conversion, respect recipe-specific declines, and add a skinned FBX fixture under the frames-argument failure
  (its verdict is the reader's named leave with Blender's death after its import recorded, as production does - the review's
  "compared before importing" was wrong; corrected 2026-11-02 after reading the drill's verdict row).
- **THE NATIVE FBX READER, STEP 6e: THE LOADER, WIRED INTO THE FACTORY AND THE LAB (2026-11-02).** `editor/HafModelLoader.cs`
  reads a `.glb`/`.gltf` through GlbReader and an `.fbx` through the native reader (FbxImport + FbxModel: the model Blender's
  FBX import and glTF export would write), and hands an `.fbx` the reader leaves by name to Blender as any other named limit.
  Every in-process port reads through it: the deploy conversion, the rig slim (rig_anim's `.fbx` extension fallback is gone;
  `.blend` stays), the Vehicle Lab's probe, preview and Generate (a second model too), the clip range picker, the Model
  Reader (and its registry sweep), the Factory's in-process prep, and its static bake - an `.fbx` becomes a GLB and takes
  the `.glb` conversion, Unity's FBX importer only for a file the reader leaves. The vehicle acceptance expects the FBX
  reader's named leaves as Blender fallbacks. The rig-slim Bake Tests row takes `.fbx` entries, Blender's side on Blender's
  own GLB export of the file (`Tools/fbx_export.py`); the probe preview row takes `.fbx` recipes. The parity drills leave
  `.fbx` sources by name until step 6f runs their oracle on that export. Review fixes keep skinned/animated vehicle FBX
  sources on a named fallback until the direct-FBX pose convention is ported, extract animated FBX multi-material
  albedos, invalidate old loader-dependent caches, clean up unique temporary GLBs, and preserve cancellation. 9 loader cases.
- **THE NATIVE FBX READER, STEP 6d: ANIMATION, HELD TO BLENDER (2026-11-02).** `editor/FbxActions.cs` ports the FBX
  importer's animation block (frame rate and ktime, stacks, layers, curve nodes and curves, one action per animated object
  or bone with the first assigned, the curves combined by np.interp and turned frame by frame into Blender's location,
  rotation - a compatible XYZ Euler for an object, a sign-continuous quaternion for a bone - and scale keys) and the glTF
  exporter's sampling of them (the scene at frame 0 for every static transform, the actions sorted by name, a lone
  armature taking every bone action, the sampling cache's first fill and recomputes, reset_bone_matrix at a switch, the
  constant-channel keep, STEP for two equal samples, the Y-up swizzle, the times over fps * fps_base). On the way: the
  importer connects a child bone whose head sits on its parent's tail (use_connect: the head snapped, the location
  ignored in the pose) - the robo1A's Blender-made chain is one -, an unused skin's inverse bind matrices are gathered
  after the animations from the scene the sampler left, and the posed-bone case 6c left by name now compares (the pose is
  evaluated). The model drill holds every animation to Blender: the robo1A (31 bones, 3 actions, 195 channels) and
  twenty-one scenes identical, five named fallbacks. Review fixes preserve float32 subtraction in invalid-curve repair
  and Blender's RNA clamps on fps and fps_base, and decline frame rates Blender cannot assign. Nineteen planted deviations
  each failed the drill. 15 test cases hold Blender's answers.
- **THE NATIVE FBX READER, STEP 6c: ARMATURES, BONES, SKINS AND COLOUR LAYERS, HELD TO BLENDER (2026-11-02).**
  `editor/FbxArmature.cs` ports the FBX importer's helper-node passes (find_armatures, find_fake_bones, the bind poses from
  every BindPose and from the clusters, make_bind_pose_local, collect_armature_meshes, build_hierarchy's edit bones from
  `parent @ bind.normalized()` - head, tail, the full-twist roll - and link_hierarchy's bone parenting, parent inverse and
  vertex groups) and the glTF exporter's joints (after their children, against their parent joint or the armature, without
  normalization or snapping), skins (one per armature, inverse bind matrices column by column, the neutral bone, unused skins
  last) and skinned primitives (through BlenderExport.MeshPrimitives with a Skin). Colour layers enter as BYTE_COLOR corner
  attributes and leave through the exporter's colour plan. The model drill now holds skins, joints, weights and colour sets to
  Blender: the Ehrhardt (14 bones, 51,393 skinned vertices, two colour sets) and five scenes identical, two named fallbacks (an
  object under a posed bone, which waits for the pose evaluation of 6d; a colour layer Blender asserts on). Fourteen planted
  deviations each failed the drill. Found on the way: quat_split_swing_and_twist returns twice the half angle (the roll of
  one Ehrhardt bone differed by a factor two until it did); `vg.add` ignores an index outside the mesh and clamps the weight;
  Python's `for child in children` over a list a nested armature shortens skips an element. 15 armature/colour test cases
  cover Blender's answers and the reader's named limits. Review fixes: polygon-mapped colours remain at Blender's default,
  removed faces take every colour layer's corner data with them, and PoseNode identifiers require int64. The documented
  shared-skinned-datablock and multiple-mesh armature limits are enforced in the production reader, before it can return
  an invalid skin missing a later mesh's neutral joint. Fatal normal-layer assertions propagate out of the quiet mapping
  probes instead of being treated as ordinary mapping misses. Eight additional live fixtures hold these cases.
- **THE NATIVE FBX READER, STEP 6b: MATERIALS, TEXTURES AND IMAGES, HELD TO BLENDER (2026-11-02).** `editor/FbxMaterials.cs`
  reads every Material as Blender 5.1's FBX importer builds its node tree (blen_read_material through
  PrincipledBSDFWrapper: the colour, specular, roughness, alpha, metallic, bump and emission formulas with their clamps into
  float32 sockets; the Material's Properties70 then the KFbxSurfacePhong template, a 'U' flag skipping a property; Blender's
  type assertions decline the file), every Video and Texture as blen_read_texture_image loads it (the path rules, load_image's
  search with its recursive case-folded walk, placeholders, embedded Content packed over the loaded buffers, Blender's image
  name pool) and the texture links as the "Assign textures" pass wires them (the eight link families, the alpha slot's output
  by the image's channels and depth, the Mapping node and EXTEND, the diffuse image of depth 32 copied into the alpha slot,
  the wrapper's colourspace rule copying a datablock another node holds), and writes them as the glTF exporter does
  (the material fields, KHR_materials_specular and KHR_materials_emissive_strength, a texture per slot, the base colour from
  the base and alpha slots, the metallic-roughness composition, samplers by value, images passed through or COMPOSED from
  the pixels Blender holds through the new `editor/PngCodec.cs`, their names, extensionsUsed in the exporter's fixed order).
  `tools/fbx_model_drill.sh` now holds every material field, texture, sampler and image to Blender (bytes, or the pixels of a
  composition): the Bradley, the balloon, the light mech and thirteen material scenes identical; ten named fallbacks required as
  SKIP rows (a texture transform, an image the exporter encodes again, a JPEG or a 16-bit PNG inside a composition, images of
  different sizes composed, a TGA, a TIFF, a property Blender asserts on, a short property in an object's own block). Twelve planted deviations each failed the drill. Found on
  the way: the wrapper's `image.copy()` for a used datablock is why Blender re-encodes every alpha-bearing hull texture;
  `image.pack()` reloads the pixels from the packed data; extensionsUsed is registered for every extension kind at the first
  material and filtered afterwards, so its order is fixed. 25 material/codec tests cover Blender's answers and malformed-input
  bounds. Review fixes: image headers alone no longer establish loaded pixels. Invalid PNG chunks/checksums, short scanlines,
  invalid filters and JPEG frames without scan data become placeholders; PNG decompression stops at the declared image,
  grows only with actual scanlines and rejects unrepresentable dimensions before allocating. Cached images skip the custom
  property pass, as Blender does. Four additional live fixtures cover damaged file/packed images, Blender's tolerated PNG
  trailers, cached-image properties and an unrelated image with bytes identical to a composition. The comparator records
  Blender's actual composition decisions, bound to the written image identities, instead of inferring them from source-byte
  equality. Its negative controls reject eleven damaged or missing evidence records.
- **THE NATIVE FBX READER, STEP 6a: THE STATIC FBX PATH, HELD TO BLENDER (2026-11-01).** `editor/FbxImport.cs` reads an
  FBX file as Blender 5.1's FBX importer builds it (io_scene_fbx/import_fbx.py with its defaults: the global matrix from the
  file's axes and unit scale, every Model's transform chain in mathutils float32 - translation, offsets, pivots, pre/post
  rotation under RotationActive, the rotation order, the geometric transform -, the hierarchy from the OO links in file order,
  `obj.matrix_basis` through BKE_object_apply_mat4 and the XYZ Euler round trip of BKE_object_to_mat4, objects created depth
  first and named through Blender's pools, meshes with polygons of any size, the Edges array, the material / UV / smoothing /
  normal layers under every mapping and reference the importer takes, mesh.validate(), per-corner custom normals), and
  `editor/FbxModel.cs` writes the HafModel Blender's glTF exporter would of that scene (the node order and transforms, the
  tessellation of Mesh.loop_triangles, the mesh layout with the polygon mesh's corner normals). `VehicleProbe.PolygonNormals.cs`
  generalises the corner normal kernel to polygons and ports mesh_normals_corner_custom_set's sharp-edge tagging.
  `tools/fbx_model_drill.sh` holds the HafModel to Blender's own import + export on every node, transform, mesh and name,
  bit for bit: the Bradley, the balloon, the light mech and fourteen generated scenes identical; files with bones, deformers,
  animation, cameras or colour layers are left to Blender by name (sub-steps 6b-6d). Fourteen planted deviations each failed
  the drill. Found on the way: eulO_to_mat3 computes in double and rounds once; quat_to_eulO does not normalize; an empty
  datablock name is "Mesh"; BLI_strcasecmp compares UNSIGNED bytes (the exporter tree's port said signed: corrected, no glTF
  population had a non-ASCII sibling). 17 test cases hold Blender's answers. Review fixes: the Blender path consumes the raw
  record graph before ufbx's different validation and property synthesis, so last-parent root overrides and repairable
  polygons import correctly; only LL connections bind, duplicate material IDs use the last record, invalid material indices
  reset to zero, and later shared-mesh slots extend earlier object overrides. The drill checks generator/Blender exits,
  complete comparison coverage and mandatory fixture passes; zero comparisons cannot pass. Recipe sources inside Assets
  remain included without adding generated project outputs.
- **THE NATIVE FBX READER, STEP 5: ANIMATION, HELD TO UFBX (2026-11-01).** `editor/FbxAnimation.cs` reads and
  evaluates what ufbx does, formula for formula: the AnimationStack, AnimationLayer, AnimationCurveNode and
  AnimationCurve objects (`ufbxi_read_animation_curve` with its float tangents - auto, user, TCB and weighted, the
  clamp, progressive-clamp, time-independent and bias flags, the packed decimal weights, both extrapolations), the
  finalize block (a stack's layers and a layer's values once each, the animated properties sorted by element, key and
  name, a layer's blend mode, weight and accumulation modes, a value's defaults and its curves by axis name) and
  `ufbxi_update_anim_stack` (the range from LocalStart/LocalStop or ReferenceStart/ReferenceStop in KTime ticks, the
  base chosen by the header's TCDefinition). Before the nodes are built, every element's properties learn which are
  ANIMATED or CONNECTED, the missing ones synthesised from the template or ufbx's defaults, as ufbx does. The
  evaluation is `ufbx_evaluate_curve` (constant, linear and cubic Bezier spans through the Newton solve; repeat, mirror,
  slope and relative-repeat extrapolation in ticks), `ufbx_evaluate_anim_value`, `ufbxi_evaluate_props` (the first
  layer assigns, the others combine by weight: additive and blended layers, rotations composed through quaternion slerp
  under the evaluated rotation order, scales through powers) with connected properties resolved through their chains,
  and `ufbx_evaluate_transform`. The drill's dump on both sides gains the stacks, layers, values, curves (keys and
  thirteen samples as hashes) and every node's transform at thirteen times of every stack; the review population
  (238 files, 164 stacks, 168 layers, 44,098 curves, 1,247,971 keyframes, including 13 animation scenes) is identical to ufbx's
  reading and evaluation; five malformed curves are refused by both. 18 animation test cases cover the reader and
  evaluator. Review fixes the synthetic defaults/NO_VALUE flags when a template omits the property, root-sourced
  property connections, and UTF-8 ordering in the animated-property dump. Indirect rotation-order dependency cycles
  now raise a named error before stack exhaustion; evaluation also refuses more than 128 nested property dependencies.
  The cycle also exhausted stock ufbx's stack in an isolated probe, so its refusal is a managed regression test rather
  than a good-file oracle comparison. Four hundred randomized curves matched ufbx's keys and samples. The first
  population run differed on 24 lines: ufbx's max of two reals keeps the FIRST of a tie (`a < b ? b : a`) and its min
  the last, which Blender's curves of signed zeros (equal, differently signed) tell apart from a `>` comparison.
- **THE NATIVE FBX READER, STEP 4: SKINS, HELD TO UFBX (2026-11-01).** `editor/FbxScene.cs` reads what ufbx reads of
  a skinned file, formula for formula: the Skin and Cluster deformers (`ufbxi_read_skin`, `ufbxi_read_skin_cluster`),
  the Pose objects with their bones linked by raw id (`ufbxi_read_pose`, the root included), the bone attributes;
  then `ufbxi_finalize_scene` (the clusters of a skin once each and only those with a bone, every vertex's weights
  from every cluster in order and sorted descending by ufbx's own stable sort, a missing `bind_to_world` taken from
  the bind pose) and `ufbxi_update_scene` (`mesh_node_to_bone` computed from the bind pose's inverse when the cluster
  has none, `geometry_to_bone` through the node's geometric transform, `bone_to_parent` against the pose's entry for
  the parent, `geometry_to_world` and its transform by `ufbx_matrix_to_transform`, the bone radius in the exporter's
  unit from the header's Creator string). `FbxMath` gains ufbx's determinant, inverse, matrix-to-transform and stable
  sort. The drill's dump on both sides gains the skins, clusters, poses, bones and each mesh's instance order; the
  real population (521 skins, 11,383 clusters, 7.3 million weights, 521 poses, 4,408 bones) and 22 generated skin
  scenes are identical to ufbx's reading; three malformed scenes are refused by both. 23 skin test cases hold ufbx's
  answers. Two step-2 gaps found on the way: a node's mesh is its LAST mesh attribute and a mesh's instances follow
  its own connection order (no real file has either shape; a scene now does).
  Review preserves root-bound clusters and their bind-pose filling, decodes PO/PP's property-before-ID layout, and
  treats property-free OP/PO/PP links as object links throughout the graph. Non-string property fields are skipped,
  as ufbx skips them. Short influence lists sort in place: one million four-weight sorts no longer allocate 176 MB
  of scratch arrays. Longer lists retain the reference merge order, including NaNs and ties.
- **THE NATIVE FBX READER, STEP 3: TRIANGULATION (2026-11-01).** `editor/FbxTriangulate.cs` ports
  `ufbx_triangulate_face` formula for formula: a quad splits along its shorter diagonal unless a corner crosses that
  diagonal's plane (then the less crossed one), an n-gon is ear-clipped in the plane of its Newell normal, the better of
  the two ears at hand first, with the polygon's reflex corners in the same median KD tree ufbx builds (the tree decides
  which corners are tested, so a plain scan is not the same algorithm in the near-degenerate cases); the fallback cuts
  non-ears. `FbxMeshData.Triangles` holds the result as corner indices. The drill's dump gains a `triangles` hash per
  mesh on both sides: the initial comparison matched every face of every file (the real files, the ten downloaded
  sources with 325,792 triangles, and six generated polygon scenes: a dart, twisted quads, L and U shapes, stars of 16
  and 320 corners, reversed windings, a tilted star, repeated corners). Review added a seventh polygon scene with
  finite tiny coordinates whose ear weights underflow: the oracle's comparison-only `fmin`/`fmax` wrappers propagated
  a right-hand NaN and triangulated it differently from stock ufbx. They now use the C99 math functions. Seven unit
  tests hold ufbx's own triangle lists; an additional 7,000-polygon differential probe matched stock ufbx.
- **THE NATIVE FBX READER, STEP 2: THE OBJECT GRAPH, HELD TO UFBX (2026-11-01).** `editor/FbxScene.cs` gives the record
  tree its meaning the way ufbx (the reference reader, 0.23.1) does, formula for formula: objects and their Properties70
  with the Definitions' templates behind them, connections, the node tree in ufbx's order, every node's local transform
  from `ufbxi_get_transform` (pivots, offsets, pre- and post-rotation, rotation order, the inherit modes of
  `ufbxi_update_node`) and its node-to-parent and node-to-world matrices, meshes with their polygons and every layer
  element resolved per corner (`ufbxi_read_vertex_element`'s mapping and reference modes, the index clamping), face
  materials and slots, materials with their shader type and textures. The oracle is ufbx itself: `tools/fbx-drill/ufbx/`
  vendors it (MIT) with `ufbxdump.c`, which the drill builds with GCC and `-DUFBX_EXTERNAL_MATH` so its sin and cos are
  ucrtbase's, the ones `FbxMath` P/Invokes (MinGW's own differ by an ulp on some angles). The C# side runs on Unity's
  64-bit Mono through the deploy drill's host: the stand-alone mono.exe is a 32-bit process whose x87 doubles put the
  matrices an ulp off. Result: every node matrix as bits, every vertex stream and face as a hash, every material -
  identical to ufbx's on the 189 real files (187 project files plus both recipe sources), with ten generated semantic
  scenes covering the review's gaps: numeric IDs/arrays, explicitly empty properties, UV/color ordering and primary
  tangent associations, parent selection, texture filename aliases and UTF-8 ordering, and layered-texture links.
  The oracle takes Windows Unicode arguments as UTF-8; the control scene's filename includes an emoji.
  Cyclic hierarchies are refused by name with cached linear-time depth traversal. The scene comparison requires
  successful process exits and a complete dump for every input; seven regression tests also run in CI. The initial
  implementation also matched ten downloaded sources (Max, Maya and Blender exports, 7400 to 7700).
  Not yet: triangulation, skins, animation, the HafModel mapping (steps 3 to 5).
- **THE NATIVE FBX READER, STEP 1: THE RECORD TREE (2026-10-31).** The programme named on 2026-10-10 ("we suddenly get
  access to a lot of free 3d models"; ufbx as the guide) begins at the format layer. `editor/FbxDocument.cs` reads
  the binary FBX record tree - 32- and 64-bit records (version 7500 and up), every property type, stored and zlib
  arrays with their Adler-32 verified - and refuses by name what it does not understand (an ASCII FBX, an unknown
  property type, an array that does not decode to its count, a record past the file). No meaning is attached yet:
  the object graph (Geometry, Model, Deformer, Animation, Connections) and its mapping onto HafModel are the next
  steps. The inventory that sized it: every FBX this machine has is binary 7400 (Blender's exporter), 7500 or 7700
  (the FBX SDK), with zlib arrays, ngons up to 19 sides, ByPolygonVertex/ByVertice/ByPolygon/AllSame layer elements
  in Direct and IndexToDirect form, skins of up to 254 clusters, and up to 103 animation stacks in one file. The
  drill (`tools/fbx_drill.sh`, the push) holds the reader to an independent Python reader record for record: 198
  files, 1.3 million records, identical dumps (the project's 187, the recipes' FBX sources, nine generated fixtures
  for the shapes those files lack). The review also preserves `C` as a full character byte (`B` is Boolean), reads
  `Z` signed bytes and `c` byte arrays, checks the complete signature and scope terminators, and refuses invalid
  UTF-8, truncated/trailing DEFLATE data and unsupported zlib headers without allocating a corrupt array's claimed
  size. Both readers reject 21 malformed fixtures on Unity's Mono. The drill checks reader, generator and timing
  exit statuses and discovers both recipe source slots, including BOM recipes and project-relative sources.
- **THE DELETE-GUARD PRUNE RUNS AT LAST, AND A WORKER THREAD IS GUARDED (2026-10-31).** The retention added on
  2026-08-23 never pruned a single guard: 720 `_deleted_` folders, 321 past the 14 days, not one "pruned" line in any
  Editor.log (the 2026-10-31 review). The daily worker read `KeepGuardDays` — EditorPrefs behind a property — from
  inside `Task.Run`; EditorPrefs throws off the main thread, a faulted Task says nothing, and the 10-30 log shows the
  snapshot, the rotation, then silence exactly there. Now every pref the worker needs is read on the main thread
  before it starts, the worker's whole job is one method that logs any throw, the rule is pure
  (`BackupRules.GuardIsExpired`: a `_deleted_` folder N or more days old, 0 keeps forever, nothing else ever) and
  tested, and the prune logs its count every run. `tools/check-worker-thread.py` (the push and CI) refuses a
  main-thread Unity API inside a worker body, directly or one hop away through a member of the same file; run on
  the tree before the fix it named exactly this line and nothing else. Not executed: the prune itself — the next
  daily auto-version after the package update is the acceptance (its "pruned N of M" line, and the folder count).
- **THE PUSH REMEMBERS THE LAST PARITY PASS (2026-10-31).** Since PR #222 the push runs no Blender-parity drill, and
  for a day nothing connected the push to the parity mode: a Blender script or its C# port could change and push green
  with the claim "the C# ports still match Blender" untested, in silence (the 2026-10-31 review, P1). Now a parity-mode
  PASS with every drill run writes `tools/parity-stamp.txt`, a digest of every file the parity drills compile, run or
  read — derived from the drill scripts themselves and followed transitively (150 files: the `editor/Tools~` scripts,
  the ported `editor/*.cs`, the drills' fixtures and dumps, the oracle wrapper and its `oracle.py`, the kernels DLL),
  each hashed as git stores it so CRLF and LF checkouts agree — and the push's `parity stamp` step compares it with
  those files as they are: a changed covered file, or no stamp, is a `[SKIP]` naming the files, which the verdict
  counts as a FAIL unless `HAF_ALLOW_SKIP=1` says, meaning it, that the push goes without the claim. No Blender in the
  push, ten seconds of git. The digest is taken before the drills start, and the write refuses a different one: a
  covered file edited during the run gets no stamp. The guard fails rather than guards nothing when its parser loses a
  known anchor or a drill names an untracked file; its drill (`--self-test`, the push and CI) proves in a shared clone,
  under the hook's own `GIT_DIR` (inherited, it had pointed the clone's git at the author's branch: a stray commit, the
  identity overwritten — the review's first finding), that it refuses a changed script, port, fixture and `oracle.py`,
  ignores an uncovered file, refuses a change during the run and a missing stamp, and leaves the author's repository
  alone. Said: the recipes, registry sources and sample files in the Unity project are outside the digest.
- **THE GPU BUFFER WALL IS NAMED, NOT SILENT (2026-10-31).** On 2026-10-20 every custom model vanished at once: the pawn
  layer's vertex buffer was full, the engine refused each further mesh, and the plugin's every-injection capacity check
  kept reading "nearly full", because a refused mesh need not move the layer's fill cursor — the only thing the check
  read. Three changes, found by the 2026-10-31 review. (1) `Hk_MeshDropWatch` sits on the layer's `Register`: a mesh
  that comes back with no vertices was refused, and is named at once with its layer, the fill and the remedy
  (`[Buffers][DROPPED] …`); the F8 budget readout shows `DROPPED N mesh(es)` per layer and the capacity check reports
  FULL on a capacity drop. The finalizer also catches the mesh-table overflow that throws before a postfix can run;
  encoder/data refusals are named without claiming a full buffer. Records follow the actual layer and mesh-buffer
  generation, so same-named layers stay independent, rebuilt buffers clear old failures, and repaired entries resolve.
  The smoke test alarms on refused geometry even below the fill threshold. (2) `[Buffers] BufferOverrides` keys name **one layer exactly** (a trailing `*` is a prefix): the
  substring match had made `MeshWithSkeleton` enlarge the unrelated layer of that name beside the pawn layer
  `MeshWithSkeletonParticleIndexBuffer` — 700k → 3.7M vertices of VRAM for nothing — and a misspelled key enlarged
  nothing without a word. A field that does not parse is logged, and a key no layer carries is logged once the layers
  exist. **Your step:** a key that was a substring must now be the full layer name. (3) `idx` is held under
  16,777,216: the encoded mesh handle packs the start index into 24 bits, unmasked. `BufferRules` (pure, tested) holds
  the parse, the match, the unmatched list and the ceiling. Invalid signs, negative triangle caps, overflowing additions
  and nonpositive requested sizes are refused; a pre-enlarged base and `idx=0` cannot bypass the ceiling. The reader
  gate still checks methods named `Postfix`. `tools/buffer_hook_drill.sh` runs the real Harmony adapters in an isolated
  .NET process on engine-shaped records and runs in both the push gate and CI. *Code path read against the decompiled engine; the drop
  line has not been provoked in a game.*

- **A RESIZE NO LONGER SHRINKS AGAIN ON EVERY SAVE-LOAD (2026-10-31; written 2026-09-28).** The Resize/era record of what factor is
  already baked into a vanilla unit's vertices (`meshApplied`) is keyed by buffers that outlive a session: the Fx
  content layer is process-lived. The hand-written reset had kept it on purpose ("meshApplied deliberately KEPT").
  The 2026-08-21 session-state registry then tagged it `[SessionScoped]`, so every re-arm forgot the factor while
  the vertices kept it, and the next session applied the rule on top: ×0.8, then ×0.64, then ×0.512 per save-load
  in one process. It is `[ProcessLived]` again. Keeping it is safe because the record checks itself: a rebuilt
  buffer brings back vanilla positions, the stored fingerprint no longer matches, and the scale restarts from 1.
  The fingerprint checks the whole mesh and its range: a first vertex at the origin never changes under scaling and
  cannot detect a reload. Numeric regressions cover persisted/copied buffers, rebuilt buffers and reused mesh slots;
  the declaration test keeps the descriptor side per session. *Found by the 2026-09-27 critical review;
  the code path and the git history are confirmed, the compounding has not been watched in a game.*

- **THE PARITY DRILLS LEFT THE PUSH (2026-10-30; user: "for pushes to github it should no longer use any blender!!! ...
  it should only be part of the bake test").** Replacing Blender by its record (10-28) still tied every push to Blender:
  the record went stale with every change to a script or the oracle itself, and asked for a 20-minute refresh with
  Blender. The nine drills that hold the C# ports to Blender's own output are no longer part of the push at all.
  `tools/check.sh` has modes: `HAF_GATE=push` (the hook: the build, the tests, the source guards, the Unity-backed
  drills; no Blender, no record), `parity` (only the nine drills, with Blender: `tools/blender_parity.sh`) and `all`.
  The Bake Tests row *Do the C# ports still match Blender?* runs the parity mode from Unity through Git's bash and reads
  the gate's own verdict lines back as its lines. The record (`HAF_ORACLE=record`/`replay`) stays an option of the
  parity mode for an offline rerun; nothing requires a refresh any more.
  Review fixes: the hook forces push mode despite inherited `HAF_GATE`; the row rejects skipped steps and missing,
  failed or incomplete verdicts. Cancellation requests the gate's own cleanup instead of killing its shell and leaving
  workers or a lock heartbeat running. The row's verdict and cancellation cases run in Unity with
  `tools/parity_row_unity_drill.sh --self-test` without Blender.
- **THE PUSH GATE'S WALL IS ITS LONGEST STEP (2026-10-29).** Replacing Blender by its record (below) left the gate at
  21 minutes: nine of them were the source guards running IN SEQUENCE before the first drill started (`check-member-shape.sh`
  99 s, `drill-reader-gates.sh` 226 s, `check-parse-shape.sh` 67 s ... on 340 C# files), then the deploy drill's ten.
  Now the build and the unit tests run first, the two subprocess-timing test files next, and then the source guards
  run in sequence on one background LANE beside the drills (a block of twenty-five at once queued on Windows process
  creation: the member-shape gate took 544 s beside the others where it takes 99 s alone). The two shape gates run
  their regexes in one perl over every file (`tools/shape-scan.pl`) instead of forking eight times per file: 99 s and
  67 s to seconds, and the reader-gate drill, which runs the member gate three times, 226 s to well under a minute;
  it plants its wrapper in a copy of the tree (`git ls-files` into its temp folder), so it runs beside the gates it
  tests and no gate ever reads its plant. The deploy drill's verdict loops read ~250 tamper verdicts with `${f##*/}`
  and a strict shell-builtin status reader instead of `$(basename)` and `$(cat)`: a third of the replayed drill's time was those forks.
  And the record's key no longer covers every tracked `.py` under `tools/` and `editor/Tools~/`
  (an edit to one drill's fixture generator staled every drill's record and cost a 20-minute refresh): it covers the
  key scripts' import closure (`oracle.py deps`: what they import and what they name as a `.py` in a string literal,
  followed among the tracked files). Review parses Python syntax, handles packages and aliases, excludes prose,
  includes ambiguous candidates conservatively and falls back for computed imports. The engine stays in every key.
  UTF-16 source and read failures are guarded, and malformed whitespace/NUL status files cannot pass as valid codes.
  Later phases clear their logs before launch and fail on cleanup errors, preventing stale completion records from
  hiding a failed worker. Queue I/O failures cannot replay a previous command as the next step. The reviewed byte-exact
  external-asset fix from PR #220 is included.
- **THE PUSH GATE RUNS NO BLENDER (2026-10-28).** Nine parity drills ran Blender on every push (the deploy drill alone
  800 s). Each Blender invocation now goes through a recorded oracle: `tools/refresh_blender_oracle.sh` runs the gate
  once with Blender and stores every invocation's output, exit code and written folders under the modding project's
  Tools/blender_oracle, keyed by the dump script, the Blender script under test and the input files' bytes; the push
  replays the record. A missing or stale record is a SKIP that names what changed and fails the push. The C# side of
  every drill still runs on every push against Blender's recorded rows, bytes and folders.
  Review closes stale-key gaps for actual arguments, shared Python helpers, recursive lists and external glTF assets.
  Format 2 checksums metadata and payloads, confines restoration to requested output folders, reproduces absent folders,
  preserves literal markers and arbitrary stdout bytes, and stages refreshes without discarding the previous record on
  failure. Changed inputs during recording refuse publication. Earlier records require one refresh. Vehicle dump WORK
  headers are checked for position, uniqueness and content even with a valid seal. Diagnostics are collected separately
  before appending to stdout, so warnings cannot split data rows.
- **THE BAKE TESTS SAY WHICH KERNELS THEY RAN (2026-10-28).** The whole window went green (252 passed) with the C++
  kernels loaded, but nothing in the report said so - a stale or missing hafkernels.dll would have made every row a
  managed run that still passed. A Kernels dropdown now picks what the rows that can reach a kernel exercise: the C++
  kernels, the C# twins, or both in turn under distinct titles against the same goldens; a first row fails when the DLL
  did not load; the report header names the mode and the loaded status. The dropdown's table is pure code under unit test.
  Review uses the immutable loader finding for capability, preserves the caller's switch, and keeps Blender-only Lab rows
  out of native/managed repetition. Raw-rig and deploy conversion rows include their normal kernels. A temporary-project
  Unity drill covers actual execution, reports, errors and cancellation;
  the documentation distinguishes summary/tolerance checks from output-byte comparisons.
- **THE GLB RIG ROUTE'S THIRD ACCEPTANCE RUN, ONE FINDING (2026-10-28).** 22 of 23 equal after PR #216; the UniversalTanks'
  hull measured 1.018 degrees between the routes at 12.083 s against the 1-degree clip tolerance - the source and the GLB
  route agree to the thousandth there, the FBX route is 1.0 degrees off (Unity's keyframe reduction kept 105 of 378 keys).
  The row stops at its first failing frame, so the pair harness took the whole-timeline census (47,628 parent-space samples
  on that entry): 41 over 1 degree, none over 1.5, the maximum 1.365 on a bone that jitters by tenths, the GLB route exact
  there too. The clip rotation tolerance is 2 degrees, an empirical comparison policy. Review restores native Unity
  rejection controls above that ceiling, adds acceptance/rejection boundary cases on weighted and unweighted chains,
  and distinguishes the measurements from Unity's documented quaternion compression error.
- **THE GLB RIG ROUTE'S SECOND ACCEPTANCE RUN, TWO FINDINGS (2026-10-28).** 21 of 23 equal after PR #214; the two drilled the
  same way. The folded wrapper's node was still in the chain and the SDK's skeleton counted it as a bone (the ReconDrone's
  89 against 88): the fold removes the node now, its children up to its place, the curve paths re-rooted. The UniversalTanks'
  right drive gear sat 0.0061 units off at the first frame: the pose-bone reset after the rebake came too early - the slicing
  refilled the pose bones and the strip of constant location curves left a stale location (probed in Blender) - so the
  script resets again after the strip, the port mirrors it. The clip rotation tolerance is 1 degree: Unity's FBX import
  keeps 117 of a spinning wheel's 378 keys and deviates 0.617 degrees from the source where the GLB route is exact.
  Review preserves ancestor paths and animated child motion when removing nested or translated/rotated wrappers,
  replaces a removed skin root with a live common ancestor, and invalidates pre-reset C# slim caches. Native Unity
  counterexamples reproduce the failures and cover the repaired hierarchy at key and subframe times.
- **THE VEHICLE LAB'S REDUCE STAGE RUNS ITS HOT STEPS AS C++ (2026-10-28).** Measured first in Unity's Mono with the stage's
  own marks, with the Generate drill now shipping the native plugin into its project (it had run the C# route managed all
  along): the Espana's reduce was the limited dissolve of its shroud, the collapse with its mesh build, the weld and the
  BMesh builds. `native/hafbmesh.cpp` (DLL version 7) runs the BMesh build of a stage mesh, the weld grouping's corner walk,
  bmesh_find_doubles' kd-tree search and the whole limited dissolve over its chunk jobs - on a copy with the same free lists,
  which the managed mesh adopts - each exact, the written GLB byte-equal. The Espana's Generate 8.9 s -> 6.3 s, the Saleg's
  20.0 s -> 15.3 s in Unity. `NativeBMeshTests` holds each kernel to its twin (two plants caught, one of them only by a
  tie-prone fixture); the vehicle_rig drill holds the DLL to Blender on every saved recipe. **Restart Unity after the update:**
  the DLL's version changed. Review fixes serialize first-use trig initialization and keep high-valence edge lookup
  logarithmic, with exact fan-mesh parity and fresh-process concurrency checks. `docs/Testing.md`, Native kernels.
- **THE GLB RIG ROUTE'S FIRST ACCEPTANCE RUN, FIFTEEN FINDINGS, FIVE CAUSES (2026-10-27).** The Bake Tests row that bakes
  every animated glTF entry on the Blender FBX route and on the C# GLB route failed 15 of 23 the first time the user ran
  it. Drilled on both routes' files imported the Factory's way in a batch Unity project: the row compared the UNPOSED
  prefabs, which the two exporters define differently (eleven entries - the Factory's GLB import now poses its prefab at
  the primary clip's first frame, the SDK's reference, and the row samples the first frame first); the FBX route shipped a
  STALE bone location into a one-frame idle slice (the AntiTankIFV's tread links; the script resets its pose bones after
  the rebake, the port mirrors it); an FBX-born glTF's 0.01 root wrapper is folded into the rig (the ReconDrone); the
  Factory's GLB mesh welds equal vertices and drops collapsed triangles as Unity's FBX import does (the Lembos' four
  triangles, the GreatGalley back under the eight-fragment cap); and pose streams one frame apart - the SDK's ceil of
  length x frame rate on a float ulp - are accepted as such. Review guards preserve distinct vertex attributes, fold shared
  bind poses once, retain nonuniform wrappers, and validate the SDK's packed word lengths symmetrically. `docs/Testing.md`, step (h).
- **TWO BAKE TESTS ROWS READ RIGHT AGAIN (2026-10-27).** The "in-process rig slim" row failed twelve rigs on the albedo
  PNG's bytes: Blender's `image.save` re-encodes the source through its own PNG writer, the port keeps the source's
  bytes, and the pixels were identical (LightCruisers, proven pixel for pixel). The row holds the PNG pixel for pixel now.
  In the "GLB rig route" row the port crashed on UniversalTanks because the output's folder did not exist yet under the
  row's throwaway name; the port creates it. The row's other fifteen differences (rest bounds, pose streams, triangle
  counts between the FBX and GLB routes) are the acceptance findings the backlog says that row exists to surface, not
  regressions: the GLB route is not the default, and they are worked through before it becomes one.
- **THE VEHICLE LAB GENERATES IN C# BY DEFAULT (2026-10-27).** The factory default of the Generate backend (neither the
  recipe nor **Tools ▸ HAF ▸ Vehicle Generate default** naming one) is the C# port, with native kernels when available;
  it was Blender until now, and a valid preference or recipe set earlier still wins. The backend labels say
  "C# + C++ kernels" or "C# (managed kernels)", and the Lab's result line reports kernel availability (user: "by this point the factory default
  should also be C#").
- **THE WORKSHOP'S PROBE IN A THIRD OF THE TIME (2026-10-27).** The Saleg's Revenge's Probe spent 12.1 s analysing its
  1,868 meshes on one thread, and analysing them on every core gained only 15 % - collector-bound, an object per vertex and
  triangle. Structs, dense/sparse vertex-ID maps and the fuse's flat cell grid brought one thread to 8.7 s and every core to
  4.5 s; every part's island count unchanged on 22 sources (docs/Testing.md, Native kernels).
  Review guards bound ID-map allocation, preserve checked coordinate failures, and defer malformed node extensions to node order.
- **THE NATIVE KERNELS AND THE WORKSHOP'S SPEED DOCUMENTED WHERE A USER LOOKS (2026-10-27).** Native kernel details
  previously sat mainly in Testing.md. Editor-Tools (the Workshop: what runs native, the measured times, the restart-after-update
  rule, the timing line, the groups-at-once knob), Building (a Native kernels section: compiler, determinism, the
  twins, the version contract), Code-Map (`native/`), Troubleshooting (a slow tool or a `managed` kernels line; "Probe
  failed"), the docs index and Performance (the editor-side axis) now carry it.
- **FUSE GROUPS AT ONCE: HALF THE PROCESSORS, AND A SETTING (2026-10-27).** Re-measured after the kernels: four at once
  was right when the groups starved each other of the collector; now 8 at once is a second faster on the Saleg's 22 groups
  and 16 or all 22 are no faster (the largest group's weld slows as the others compete for memory bandwidth). The default
  is half the logical processors; the Model Fuser's **groups at once** slider overrides it (0 = auto). Bytes never depend
  on it (docs/Testing.md, Native kernels). The saved setting loads in `OnEnable`: Unity forbids preference reads in
  a window's field initializer; a real-Unity drill checks creation and serialized restoration of both Workshop windows.
- **THE PROBE BROKE IN THE EDITOR AND NOT IN ANY TEST (2026-10-27).** The parse counter PR #207 added used a
  `ConditionalWeakTable`; Unity's Mono throws from inside it once the collector has run over the table, so every Probe
  and Fuse in the editor failed with "Specified cast is not valid" while the .NET tests and a Unity batch run passed. A
  weak list replaces it; the Workshop window now logs a failed probe's stack trace to the console (docs/Review-Backlog.md).
- **THE FUSE READS ITS FILE ONCE: THE PARSE AND THE MODEL'S FRAME (2026-10-27).** Split and measured: every group of the
  Saleg's fuse sampled the whole file for the model's frame (40 s summed over 22 groups) and parsed the JSON and copied the BIN
  for itself (356 MB of garbage a group). The cache the groups already share parses the file once and reads the frame once; the
  twin census takes its faces in chunks from one counter instead of a fixed slice per thread. Saleg's 47.5 s -> 37.0 s in Unity,
  bytes unchanged (docs/Testing.md, Native kernels).
- **THE FUSE'S WELD WALK AND SIDE VIEW RUN AS C++ (2026-10-27).** Split further and measured first: of the Saleg's 22-group
  fuse the two weld passes took 97 s summed in Unity and the managed side view 61 s. `native/hafweld.cpp` walks the same
  27 cells in the same order and makes the same unions; the column ladder in `native/hafcolumn.cpp` took its grid axes as
  parameters and now also serves the side view (DLL version 6, restart Unity). Saleg's 65.2 s -> 47.5 s, the galley
  19.6 s -> 9.6 s, bytes unchanged (docs/Testing.md, Native kernels). The weld buffer check is overflow-safe; side queries
  use scalar references without per-call array, timer or diagnostic-string allocations.
- **THE FUSE'S GATHER AND WELD STOPPED MAKING GARBAGE (2026-10-27).** An allocation census of the Saleg's Revenge fuse: 48 GB
  allocated over its 22 groups, 13 GB of it a `double[]` per normal, UV and extra attribute of every gathered vertex and the
  lists doubling themselves, 4.3 GB the weld's Dictionary of Lists per cell and per face triple. The gather now sizes its lists
  once and keeps every attribute flat; the weld buckets its vertices as one packed long each over a counting sort and the twin
  pass walks a chained index - every bucket ascending, as the Lists were, so both jobs hash as before. In Unity the Saleg's fuse
  went from 92.5 s to 65.2 s, the galley's from 23.8 s to 19.6 s. Lesson kept in the source: a first grid of linked chains was
  faster on .NET and 30 % slower in Unity's Mono (docs/Testing.md, Native kernels). The sizing pass checks accessor ranges
  before reserving arrays, and a negative index-accessor reference remains an input error rather than an unindexed mesh.
- **THE FUSE PLANS A FEW GROUPS AT A TIME, LARGEST FIRST (2026-10-26).** All 22 groups of the Saleg's Revenge used to
  start at once, and starved each other of the editor's garbage collector: the largest group took 52 s alone and 112 s
  among the others. Four workers taking the groups largest first brought the whole fuse from 123.9 s to 88.1 s in Unity,
  the written file identical; the galley's fuse is unchanged. A parallel gather was measured on the way and dropped: it
  moved the wait into the weld (docs/Testing.md, Native kernels).
- **THE FUSE READS ITS OCCLUDERS ONCE (2026-10-26).** On the Saleg's Revenge fused whole, each of the 22 groups read every
  other node of the file for its exposure test, all at once: 84 million triangles in 22 copies of 700 MB, and a six-part
  group spent a minute on the rest of the ship. The nodes are read once per fuse now and shared as segments in node order,
  so every candidate order and verdict is unchanged (`GlbDisconnectedParts.Occluders.cs`; the native ladder takes the
  segments). Single-group fuses omit their own source corners from the cache. The segmented native entry uses DLL
  version 5, so a loaded version 4 safely selects the managed path until Unity restarts. Unity wall for that job
  148.7 s to 117.9 s, hash unchanged (docs/Testing.md, Native kernels).
- **THE WORKSHOP FUSE'S COLUMN AND TWIN CENSUS RUN AS C++ (2026-10-25).** Measured first: a 600,000-triangle fuse
  of the Saleg's Revenge spent 6.2 s in the exposure stage and 4.8 s in the twin census in Unity. The column grid with its
  vertical ray query and the twin census now run from `native/hafcolumn.cpp` and `native/haftwin.cpp` (DLL version 4),
  the same registration order, candidate order, rejections and double arithmetic as the C#. The written GLB is
  byte-equal; that fuse drops from 14.3 s to 9.3 s in Unity, the twin census from 4.8 s to 1.4 s. The occluder read and
  the side view stay managed. The Workshop golden drill now runs the native path and prints which one ran
  (docs/Testing.md, Native kernels).
- **THE PREP'S COLLAPSE RUNS AS C++, AND THE REASON IT GAINS LESS (2026-10-21).** The decimator's edge collapse
  (`BlenderDecimate.Collapse` over the BMesh: quadrics, BLI_heap, the degenerate checks, the disk/radial edits, the
  custom-data walk) is ported step for step to `native/hafdecimate.cpp`, the BMesh arrays pinned and edited in place.
  Byte-equal output on the Saleg's Revenge and in five reduce cases both ways; the Unity prep of the Saleg's to 24,000
  triangles drops from 21.2 s to 13.8 s, the collapse itself from 14.2 s to 9.2 s. That is 1.6x where the probe's
  kernels gave 9x, because this loop is bound by memory latency (a five-million-node heap, random walks over the link
  arrays), not by Mono's code generation: the native loop runs at the .NET JIT's speed. The native kernels drill now
  hashes the prep's output as well as the probe's, on .NET and in Unity's Mono (docs/Testing.md, Native kernels).
  PR #201 review fixes restore checkpoint polling during quadric construction, reject missing required links before
  C++, and replay native deletions into BMesh's free lists for identical later edits (DLL version 3). The collapse tests
  run on unmeasured CPUs too; byte-colour interpolation is tested directly without the CPU-specific importer.
- **THE PROBE'S HEAVIEST KERNELS RUN AS C++ (2026-10-21).** ChatGPT's suggestion, tested by measurement before any
  port: the same C# ran 2.5-3.4x slower on Unity's Mono than on the .NET Framework's JIT, and the hot kernel was not the
  vertex transform the suggestion named (5% of the probe) but the custom-normal encode and decode (90% of the part-mesh
  CPU). Those two, the visibility BVH's constructor and the world transform now run from `native/` (g++, `-ffp-contract=off`,
  ucrtbase's cosf/sinf) through `editor/HafNativeKernels.cs` over the package's `editor/Plugins/x86_64/hafkernels.dll`,
  with the managed twins kept as specification, oracle and fallback. Unity 2021.3, median of five: the Saleg's Revenge
  probe 2.86 s to 0.87 s, the Khelandion 0.75 s to 0.24 s, every output hash equal. Guards: twelve unit cases holding both
  twins bit for bit (planted: the DLL off, a constant off), and a gate drill that hashes every fixture and recipe source
  both ways on .NET AND natively in Unity's own Mono, and rebuilds the deterministic DLL to compare with the committed one
  (docs/Testing.md, Native kernels). The Unity leg earned its place on the first push: Mono marshals a `bool[]` as four
  bytes per flag whatever `MarshalAs` says, the C++ read every fourth sharp-face flag, and every .NET-side guard was green
  while the editor's Khelandion and Triconter hashes were wrong; the flags cross as bytes now. Review of PR #199 added
  partial-NaN normal cases: the native clamp preserves NaN so it selects the managed geometry-normal fallback.

- **A TURRET REDUCE TIER IN THE VEHICLE LAB (2026-10-16).** User: "could you add a turret reduce slider". The Gun tier's twin:
  a **Turret reduce (%)** dial, a `turretreduce=<percent>` tag parsed right after `gunreduce=` in `vehicle_rig.py`, and a
  TURRET weld tier running right before GUN in the tier loop, on the turret names the Lab already sends positionally -
  before the Turret bone is measured. The C# port (`BlenderVehicleRig`: the tag parser and the Stage 2 tier table) mirrors
  both orders. Absent at 0, so no existing recipe or golden moves. Drill fixtures: `fx_r_turret_reduce` (a seamed grid
  marked Turret at 60 %) and `fx_x_turretreduce` (an infinite percent: the script's VEHICLE ERROR).
- **THE DEPLOY PORT'S LAST METRE (2026-10-13).** The in-process deploy conversion (`BlenderDeployInProcess`, wired into
  the Factory on 2026-10-11) had run zero times in Unity, had no Bake Tests row, no Mono pass in its drill, and a crash
  in it became an info-level "using Blender because ..." line. Three changes: a Bake Tests row, *Does the in-process
  deploy conversion match Blender's?*, converts every deploying registry entry (today the T-62, the >127-bone path the
  gate sample never reaches) both in process and through `deploy_convert.py` and compares the written GLBs byte for
  byte, on by default; the argv both paths get comes from one place (`UniversalBaker.DeployArgv`, the recoil field
  through `BakerRules.DeployRecoilRanges`, pure and tested) and the Blender launch from one place
  (`UniversalBaker.DeployViaBlender`); a port crash is a `LogWarning` in the Factory and a FAIL in the row, while a
  shape the port names stays Blender's at info level. Script exits require Blender's completion, exit code 1 and
  matching error diagnostic, without a file or traceback. `tools/deploy_drill.sh` runs a complete moving-mesh
  conversion on Unity's bundled 64-bit Mono (via a small embedding bootstrap) and compares the written GLB to
  Blender's. Missing Mono is SKIP (3); empty or damaged evidence and fallbacks fail the comparison. Testing.md's unit-test count was 801 against 1,617 on disk; it now says to read the live number.
- **THE RIG'S DISSOLVE IS THE SAME IN EVERY RUN (2026-10-12).** The first Bake Tests run with provenance headers
  (PR #160) failed two Lab goldens that had just been re-blessed on 2026-10-10 — the Khalandion's
  `Object_12_Part_002` dissolved 2252, then 2239, then 2236 verts in three runs of the same script on the same file;
  the Wespe's shroud likewise. `vehicle_rig.py`'s chunked `_dissolve_limited` handed each cell's edges and verts to
  `bmesh.ops.dissolve_limit` in Python SET order — BMesh elements hash by address, a different order in every Blender
  process — and a limited dissolve is greedy over that order. Six headless runs of the helper alone: 2254 / 2258 /
  2249 verts unsorted, 2261 three times sorted by element index (indices refreshed first). Parts under the 4,000-face
  chunk take the whole-mesh call and were never affected. The Khelandion row's earlier attribution to the project's
  local script copy (docs/Testing.md, 2026-10-12) was wrong and is corrected there; the two Lab goldens are to be
  re-blessed once, after the project's `Tools/vehicle_rig.py` is synced.
- **A GOLDEN IS WHAT A RUN WROTE, AND THE WORKSHOP'S ISLANDS NO LONGER DEPEND ON WHERE A PART SITS (2026-10-12).**
  The 2026-10-10 Bake Tests run was red on eleven goldens and the eleven files were rewritten by hand to the failing
  values, with no run after them; a golden had no way to say whether a run or an editor wrote it. Every golden the
  Workshop and Vehicle Lab rows capture now starts with a header — capture time, the editor commit (`GitStamp`,
  read from git's own files), a hash of each input (the source bytes; the recipe too for the Lab), a checksum of its
  lines — and `BakeGoldenRules.Judge` reads it first: an edited golden is a named FAIL even when the run produces the
  edited value, a source or recipe that moved under a golden is "stale by input, not by code", a changed count names
  the capture stamp so the suspects are `git log <stamp>..`. A legacy golden that a run matches is given its header on
  the spot. `tools/check-goldens.sh` (gate, seconds, self-checked with a planted edit) reads every golden's header
  against its lines; `tools/workshop_golden_drill.sh` runs the Workshop row itself outside Unity, from any checkout's
  `editor/` (`HAF_EDITOR_ROOT`) — run at five commits it attributed every moved count to the underside rule of
  2026-09-26 and the exposed-hull-panel rules of 2026-10-04, and showed the 64-bit .NET runtime reproducing Unity's
  values on all 21 sources. The one red row that was not a moved count — the salegs split's "23 split children are
  not one island", failing at every commit since the file existed — was the Workshop's weld tolerance: a
  ten-millionth of each mesh's OWN diagonal, which for a child part 600 units from the origin is 15–28x finer than a
  float32 ulp there (`GlbDisconnectedParts.ExplainIslands` prints the numbers: every "gap" 0.1–1.1 ulp), and a
  same-grid-cell test that split two points a tenth of a cell apart. The tolerance is now floored at four ulps of the
  mesh's coordinate magnitude and is a distance test across neighbouring cells; the 20 other Workshop goldens are
  unchanged by it, the salegs row holds its invariant, and the Espana battleship reads 1,838 source islands for
  1,843 (five noise-split pieces joined) — the one golden to re-bless in Unity. Two gate defects the first push of
  this found: `run_bg_wait` removed the directory it had exported as every step's `TMPDIR`, so the first tail step to
  call `mktemp` failed (now emptied, not removed); and the lock's heartbeat rewrote its file in place and quit on the
  first failed write, while a waiter read an empty beat as 0 — a live gate eight minutes in was "stale" and taken
  over, and two gates ran side by side (the beat is now renamed into place and retried; an unreadable beat is fresh).
- **ONE GATE AT A TIME, NO STEP FOREVER, AND THE HOOK LIST IS PINNED (2026-10-12).** Two gates on one machine failed
  each other for weeks — the reader-gate drill's plant vanishing under the other gate, and `test_parallel_gate.py`'s
  timing test missing a three-second deadline under the other gate's thirteen drills (two rejected pushes on
  2026-10-11, the second with the push retried blind). `tools/check.sh` now takes a lock directory under the user's
  temp folder (shared by every checkout and worktree; `HAF_GATE_LOCK`); a second gate says `another gate is running`,
  notes it in PROGRESS.md and waits; the holder heartbeats and a dead holder is taken over; only the holder frees it.
  Every step runs under `timeout` (`HAF_STEP_TIMEOUT`, 30 min) and a hung Blender or Mono is `[FAIL] … timed out`
  instead of a push that never returns; `Ctrl-C` kills the workers and what they spawned — by the gate's unique temp
  directory on their command lines, since Windows keeps no parent chain past a Cygwin `exec` and `taskkill /T` left
  eleven drill processes running (drilled) — frees the lock and notes `DONE ABORTED`. The
  timing test waits up to 60 s for a worker it clocks separately. The hook and CI run the same source-only steps
  again (the vehicle-rig math test joined the hook, the exit-status gate joined CI), and the main checkout's gate
  reports to the worktrees' PROGRESS.md. The Harmony hook list, the last hand-list the general review found with no
  gate at any tier, is now `Plugin.Hooks`, and `Tests/HookListTests` holds it equal to the assembly's `[HarmonyPatch]`
  classes, no stray and no duplicate. Drilled: the lock by starting two gates at once and interrupting the first; the
  step limit, the waiter, the stale takeover and the non-holder's unlock through the gate's real functions.
- **A SKIPPED GATE STEP IS NOT A PASS (2026-10-11).** Eight of the push gate's 26 steps — the Blender-parity drills —
  exited 0 when Blender was not found: three said `SKIP`, five said `PASS … Blender not found, so NO parity
  comparison`, and `check.sh` judged by exit status alone, so on a machine without Blender the gate reported 26/26
  with eight claims untested, and PROGRESS.md recorded PASS for a 0-second deploy drill. The seven drills that read
  the modding project's registry did the same without the project: fixtures only, a NOTE, PASS. Found by the general
  review's verification pass. A step now has three verdicts: 0 PASS, **3 SKIP** (a prerequisite was absent; the
  step's own `SKIP —` line says what did run), else FAIL. The gate prints `[SKIP]`, notes `SKIP` in PROGRESS.md,
  lists every skipped step under the summary and **fails the push** — `HAF_ALLOW_SKIP=1 git push` accepts a partial
  gate on purpose (`CHECK: PASS WITH n SKIP`), and a FAIL beside a skip still fails. `Tests/test_parallel_gate.py`
  drives the gate's own functions through each case; the real thing was drilled by hiding Blender from a full gate
  run (eight `[SKIP]`, `CHECK: FAIL — 8 step(s) SKIPPED`) and again with the override (`PASS WITH 8 SKIP`). The
  gate's header, the hook and Decisions.md no longer call it "sub-minute": the source-only steps take seconds, the
  whole gate about 16 minutes.
- **THE CATALOG GATE READS NAME TABLES (2026-10-11).** `tools/check-catalog.sh` had reported "all 383 catalogued" for
  weeks while `RenderMatFields` — `{ "currentRenderMaterial", "runTimeRenderMaterial" }` — fed three functional reads
  (the retexture recovery in `TickOne`, `PaintLayer`, the grey atlas) through `foreach (var fld in …) GetMember(ro, fld)`,
  and no catalog row held either name: a game rename would have switched retexturing off with a green gate and a clean
  `bindcheck`. The gate's two passes read the literal INSIDE the reader call and nothing else, so a name carried by a
  table, a `new[] { … }` loop or a local function's parameter was not reported — it was not counted. The general
  review's verification pass found it (2026-10-11). A third pass, `tools/find-name-sites.pl`, now traces every
  identifier name argument to its literals (212 reads through 20 tables in the runtime) and FAILS by function name on
  one it cannot trace; `drill-reader-gates.sh` plants all three table shapes and one untraceable parameter. What the
  pass surfaced is catalogued on a new derived type, `FxRenderOutput` (the five material slots the district albedo
  bind and the private-leaf clone read too), on `MajorEmpire` (`Armies`, `Squadrons`: the era walk), on the database
  matrices (`Criteria`, `FirstCriteria`, `SecondCriteria`) and on `PawnEntry` (every pose and bone-rotation slot, where
  only the endpoints were listed); the prober's tolerant probe chain is allowlisted by site. Verified: the gate fails on
  the planted shapes and passes on the clean tree, and `bindcheck` resolves every new row against game 1.31.
- **THE HAND PROP SURVIVES THE ADDON'S SECOND LOAD (2026-10-01).** The F8 smoke failed in every session with a Drone Squad on the map — "descriptor no longer draws
  'M60_DistrictMesh' (no live fragment entry on the addon)" — while the soldier visibly held the gun; two diagnoses
  on 09-20 missed it. The game calls the addon's `Load` more than once and the postfix runs each time. The first pass
  appends the prop, whose mesh lives in the PROP's collection, and the registration snapshot draws it. From the
  second pass on `ReloadFragments` treated that entry as a donor fragment: it pointed it at our skeleton and called
  `Load`, the skeleton has no mesh of that name, the game's lookup answers 0 and `FragmentEntry.Load` writes
  encoded = 0, bone = 0. `InjectHandProp` saw the name still present and returned. Dead on the addon, alive in the
  GPU snapshot (the live sync skips a zero) — so the smoke, which reads the addon, was right about the addon and
  wrong about the picture. `ReloadFragments` now leaves our own prop entry alone — the entry `InjectHandProp`
  appended, known by its addon and index (per addon: one model entry serves every pawn definition its name fits),
  not by its mesh name, which a donor fragment may share (review of the PR); a donor's own attachment is still moved
  as before, and a donor namesake no longer keeps the configured prop from being added. The same record
  (`ModelEntry.appended`: addon, index, name - for the prop and for every overflow chunk) is what the F8 smoke now
  reads, per addon, instead of resolving a name on the last addon handled: a live namesake no longer makes a dead
  prop read as held (second review). `Tests/HandPropReloadTests` runs the real
  `ReloadFragments` twice over fakes carrying the game's member names and its decompiled `Load`: before the
  change it failed, the prop entry re-pointed at our skeleton and encoded 0. Verified in-game the same evening, on
  the session that had failed: the same two Load passes in the log (descriptor[86] 448+2), and F8 reads
  "[full] PASS … 4 descriptor repoint(s) held" — first on the name-based build, then again on the identity build
  (built 21:50 UTC: two Load passes, the prop appended ONCE, the block still 448+2). The game had been running the 09-14 plugin until then — the panel's
  "built" line is the first thing to read off a smoke report.
- **THE GHOST HUNT NO LONGER RUNS IN NORMAL PLAY (2026-09-30).** The 2026-08-03 ghost-rotor tools still ran for
  every `hideSubPawns` model: at repoint and on every ~10 s NEAR tick they zeroed every GPU descriptor fragment in
  the pawn table that encodes the donor mesh, and degenerated the donor mesh's layer-0 slice in the shared vertex
  buffer — both find their target by the DONOR mesh's start index, which the donor's own vanilla unit draws from
  too — and the one-shot renderer census switched off any Unity `Renderer` within 15 units whose name said
  Gunship/Helix/Rotor/Blur, whoever owned it. The shipped StealthHelicopter's donor is `Unit_Era6_Common_HelicopterGunships_01` (the 2026-09-29 log:
  *"DEGENERATED donor mesh 74's layer-0 slice (66 verts)"*), so a vanilla Helicopter Gunship in the same session
  lost that slice. None of it was the fix: the last ghost was the donor's VFX billboard, dropped by
  `silenceDonorVfx` (the 2026-08-04 entry below says it *"survived crushing every vertex of every ContentLayer"*).
  The tools now run only under `[Debug] GhostHunt` (off by default). What fixed something and touches only our own
  data stays on: `hideSubPawns`, the cached-struct repair, and clearing stale slots that carry our descriptor. The
  live bisect no longer obeys a command an earlier run left in `haf_ghostbisect.txt` (its first look this process
  only baselines), and the `[NEAR]` census — up to 24 Info lines every 10 s — moves to `Diag`, except a slot
  actually cleared. *Found by the 2026-09-27 critical review; the damage is read from the code, the shipped pack
  and the log, and has not been watched on a vanilla gunship in a game.*

- **ONE BAD MODEL ENTRY NO LONGER RE-READS THE WHOLE PACK (2026-09-21).** The same twin, the other way round. When
  the district registry got per-entry isolation on 2026-08-23 it was described as "matching `ParseModels`" — but
  `ParseModels` never had it. Its per-model loop sat inside one try whose catch ran `entries.Clear()`, so a single
  entry carrying a value the generic deserialize cannot take (a hand-edited `"scale": "big"`, a non-numeric guid
  component) demoted **every other entry in the pack** to the index-aligned regex fallback. That is worse than
  losing the one entry, because the fallback is not an equivalent reader: its hand-listed defaults have drifted from
  the shared schema's — `idleAltInterval` falls back to `0` where `HafModelSchema` declares `25` — so one typo in
  one entry silently turned off idle-alt clips on models that never mentioned the key. The loop now isolates per
  entry and names the offender (`registry model #3 (SteamFrigate) skipped …`), keeps its neighbours, and reports the
  skipped count on the parsed line. The fallback is **not** bypassed: it still runs when nothing at all survived,
  which is the case it was written for. Three tests, each red before the change — one bad entry among three, a bad
  guid component, and the all-bad document that must still reach the regex (suite 873 → 876). *The lesson is one
  this codebase keeps re-learning:* "matching the twin" was asserted in a comment and never checked, and the
  assertion outlived the thing it described by a month. The drifted fallback default is left standing on purpose —
  it is a separate finding, and fixing it under this change would hide which fix moved which behaviour.

- **THE COVERAGE TIER — everything the game touches gets a pure kernel and a test (2026-09-14).** The critical
  review's biggest blind spot: the code that talks to the engine or to Unity had either no test at any tier or a
  test only the opt-in editor lane runs. Now, all headless and in the per-push gate (suite 763 → 801):
  **descriptor repoint** — the hand-prop and multi-mesh sites both call one pure `DescriptorRepoint.Apply`
  (`Array` + the descriptor struct's two fields; the tail-block copy, the append, `StartFragment`/`FragmentCount`,
  `persistentFragmentEntryCount`, grow-by-need+100), tested with test-defined structs including the shipped
  hand-prop-then-chunks sequence, and the **smoke's full tier now reads every repointed descriptor back** and FAILS
  when one of our appended fragments is no longer drawn — the "spike plague" family finally has an in-game
  assertion. *Its first in-game run judged by POSITION and flagged two healthy units* (`DroneSquadFPV` 439+1 →
  440+2, `TorpedoBoatDestroyers` 197+7 → 204+8): both appends had landed on a descriptor that read 0+0 — allocated,
  not yet registered — and the game's registration then wrote the real block, body plus our entries, at its own
  tail. The fact now judges by IDENTITY: each appended fragment is remembered by MESH NAME, resolved at smoke time to
  its current entry on the addon, and that entry's encoded id must be in the live block. Not by a remembered
  encoding either — the PR's second review found `FormationOverride.MaybeScaleFragments` (`scaleMode="data"`)
  re-encoding every fragment onto scaled clones in the same Load hook, names intact. Both sites also skip the
  surgical repoint on an unpopulated descriptor, since the registration snapshot carries the entries;
  **`QuadEstimate.cs`** — the edge-pairing estimator and the BSP partition behind the multi-mesh split, compiled
  into the test project (Faceted quads == tris, the tris/2 trap; partition covers every triangle once, under budget,
  in a stable order); **`DistrictRules.NeededBoost`** (the ≤1 opt-out, no-evidence cases); **`VehicleLabRules`** —
  the `PART|` row parser (a `|` inside a part name folds back into the name; a genuine ninth column is rejected
  WITH a reason and the Lab logs it, instead of silently emptying) and the flat-share alias merge (exact name
  first, digits-only suffixes only); a **nested-parent fixture** for the plane/facing cut (root with translation +
  rotation, the cut node as its child — every earlier fixture was a root, so reversing the matrix order passed all
  of them); and the three Tier-1 bake rows that could not fail now can (an inside-out cube for windingFix with its
  premise asserted, atlas1024 exactly 512×512, Multi proven by both materials' colours reaching the atlas), plus the bake
  smoke no longer lets a texture-only entry stand in for the static/Auto path. Every kernel mutation-drilled
  (an append one slot too far, a non-advanced count, tris/2, an unsorted partition, no pipe folding, a suffix strip
  — all red). **The first run of the winding row found the fixture itself:** `WriteCube`'s cube had been wound
  INSIDE-OUT since it was written (every face inward under Unity's clockwise-front convention) — no row had ever
  looked at facing, so it passed for months and my "one reversed face" read as 10 inward + 2 outward. The cube is
  now wound outward by default and `insideOut: true` is the winding fixture; the assertion excludes faces ON the
  keel plane, where `windingFix`'s origin-based rule (the model raised to keel z=0, so "outward" points sideways for
  low hull walls) is undecidable by design and rounding picks the side — the "2 inward" the first run left.
- **THE VANILLA TIER GETS THE FAST PATH, AND THE METER STOPS HIDING THE SWEEP (2026-09-14).** The critical review's
  headline structural risk: per-pawn-per-frame work had two reflection tiers side by side — compiled `PawnFast` for
  *our* entries, boxed `GetMember`/`SetMember` for what the vanilla path touched — and the meter's nesting let the
  boxed costs hide inside a mean. `ApplyVanillaScale` did four boxed struct operations per scaled vanilla pawn per
  frame (~3–5 µs on a 0.94 µs baseline) with `PawnFast.Scale/SetScale` compiled and unused beside it, and ahead of
  it `MaybeSwapFormationBySize` paid `SizeThresholdsFor`'s linear scan over every formation link *before* its own
  early-out; both were billed to `PoseVanilla` because the pawn matches no entry. `SweepForStrays` read every slot of
  every manager the session had ever seen through boxed reflection, and `knownManagers` never shrank. The renderer
  census in `ProcessSubPawnVisuals` was a full-scene `FindObjectsOfType<Renderer>` on a 15 s timer — Performance.md
  rule 2, in the file that says the scan was removed — and had run 82 times in one session finding nothing. Now:
  compiled accessors on the scale path and the sweep (reflection fallbacks kept), the formation walk short-circuited
  on the last settled scale, managers pruned after five empty sweeps, the census once per entry, `Plugin.Poll`'s
  log-once key no longer carrying the exception message (a varying one logged every frame and grew `onceKeys` per
  frame), `lastPawnMatched` reset before the pose gate so an early return no longer files vanilla adds as ours, and
  the `FrameCost` line excludes the nested sweep from "ours ns/add" and states it on its own (`sweep N runs/frame`).
  Test pins the new report shape. *Review of the PR:* the sweep's `Begin/End` sat at the call site, so the new
  segment counted every "ours" pawn add as a sweep — runs/frame ~50× too high, ns/run ~50× too low, the exact
  distortion the segment was written to remove. Each of the two throttled routines now times itself past its own
  throttle, and `DumpNearbyPawns` (10 s timer) gets its own bucket, `PoseNear`. Not re-measured in-game yet — see [Performance](docs/Performance.md) §8 for the
  numbers to read on the next launch.
- **THE GATES LEARN TO SEE THEIR OWN WRAPPERS (2026-09-14).** The 09-14 critical review found both reflection-site
  gates blind a fourth time, in the same way as the three times before: their reader alternation had been widened
  one spelling at a time, and the 08-01 consolidation of local reader copies onto `GetMember` (`Mem(` in
  FormationOverride, `FireProbe.Member/Int(` in CombatEventPatch) plus the 08-23 typed `MemberBool/…`/`TryMember*`
  readers had never been added. `check-catalog.sh` reported *"all 370 catalogued"* while **61 sites** went through
  names it could not see — behind them `StrikerUnit`, `StrikerArmy`, `AttackerEmpireIndex`, `striker` and
  `PrimitivePerParticleCount` were uncatalogued, i.e. the fire-on-attack hook had no drift alarm. `check-member-shape.sh`
  knew only the bare `GetMember(` — not `Mem(`, and not even the **qualified** `UniversalInject.GetMember(` — and so
  printed OK over **six live dead-sentinel sites**: the formation re-form loop's `IsLoaded`/`IsNaval` (a rename would
  have skipped every unit forever), FacingPersist's `IsLoaded`, its `SimulationEntityGUID` and `FormationAngle`
  phantom-skips (an unreadable angle would have been snapshotted as **0**, a valid heading), and FormationOverride's
  `PawnDefinitionId` (a missing member read as **0**, a valid id, instead of the −1 the branch below tests for).
  All six rewritten as typed reads (`MemberBool`, `MemberInt`, `TryMemberInt`, new `TryMemberULong` — the GUID must not
  round-trip through `ToInt64`; test pins a value above `long.MaxValue`). **Structurally:** each script now holds ONE
  list of helper names and derives its alternation from it, and both carry a **self-check** that discovers every
  `static … Name(object, string …)` helper whose body reaches a reader and FAILS if the name is not in the list (or,
  for the catalog, in `NOT_MEMBER_READERS` with a reason). Drilled: a planted `Peek(` wrapper fails both gates; a
  planted `Mem(…"Bogus")` fails the catalog; and adding `TryMemberULong` to the source tripped the self-check before
  it was added to the list — the exact event the check exists for. Five members catalogued (`SimulationArtilleryStrike`
  is a new binding); bindcheck 135/135 against the live build; catalog surface 370 → 383.
  **And the self-check was itself too narrow on arrival.** Review of the PR: it inspected the declaration plus three
  lines, so a wrapper with a null guard above its read (`if (o == null) return null;` then `GetMember` on line 5)
  passed both gates — the same silent gap, one level up. Now `tools/find-reader-helpers.pl` (shared by both gates, so
  they cannot drift apart) walks to the matching brace and scans the WHOLE body; that surfaced 22 more
  `(object, string …)` helpers, each classified with a reason (one real reader, `InvokeNoArg`; 21 whose string is a
  district name, log label, bone, mesh or audio-event name). And the drill is no longer a thing done once by hand:
  `tools/drill-reader-gates.sh` runs in the pre-push gate and CI, plants that exact guarded wrapper plus a
  dead-sentinel and an uncatalogued literal through it, and FAILS if either gate passes — then re-plants under a
  known name and demands the shapes are seen through it.
  **Second review: the body walker took braces in comments and strings for code.** A `// }` or `"}"` above the read
  closed the body early and the wrapper vanished again — and the header had claimed a brace in a literal could only
  make a body *longer*. Comments and literals are now blanked before the walk by a small state machine, not a regex,
  because interpolation holes are code: `$"… '{GetMember(mat, "name")}' …"` is a real reader call
  (`DumpSelectorElements` has exactly that) and the first blanking attempt silently dropped it — the drill's clean-tree
  discovery count is what caught that. Holes stay, their surrounding text and `{{`/`}}` escapes go, nested strings
  inside holes are handled by the stack. The drill now plants all four shapes: null guard, comment brace, string
  brace, and a read inside a hole after a `}}` in the text.
- **THE SENTINEL THAT COULD NEVER BE REACHED (2026-08-23).** `bool loaded = true; try { loaded =
  Convert.ToBoolean(GetMember(unit, "IsLoaded")); } catch { }` reads as *"true unless the game says otherwise"*
  and means *"**false** whenever the member is missing"*. `GetMember` swallows its own exception and returns null
  for a renamed member, and `Convert.ToBoolean(null)` is `false` — **it does not throw** — so the catch never runs
  and the initializer beside it is dead code. Two live sites then did `if (!loaded) continue;`: on a game rename
  the post-load respawn pass and the vanilla re-scale would each have stopped running, silently and for good.
  A second variant was worse than merely dead. `catch { continue; }` means *"cannot read it, leave the thing
  alone"* — and in the muzzle loop an unreadable `SkeletonBoneIndex` became `0`, which is a **valid** index, so
  the slot fell through to the donor-junk branch and had its angle stomped: precisely the bone-stomping that loop
  exists to prevent.
  Fixed the way [Decisions](docs/Decisions.md) already prescribes and `Plugin.ParseFloat` already demonstrates —
  **the fallback is a RETURN VALUE, never a variable the call can overwrite** — as `MemberBool/Float/Int/Long/UInt`
  plus a `TryMember*` pair for the sites that must be able to see *absence*. Note what this is not: it does not
  replace the `GameBinding` catalog, which is what makes a rename LOUD at startup. It stops a call site from
  advertising a local defence it never had, so the two stop being confused for one another.
  **The gate found what the review did not.** `tools/check-member-shape.sh` was drilled on arrival, and the drill
  earned its keep twice over: the first version caught the `catch { continue; }` form but **missed the headline
  dead-initializer form** — the regex could not cross the `;` inside `GetMember(…);` — so a gate that looked clean
  was blind to the case it was written for. Corrected, it then flagged **ten more sites the hand review had
  missed**, every one a two-line declaration no single-line grep could see, including the exact
  `int prof = -1; … AnimationCapabilityProfile` site the review had quoted as the example. It also produced one
  **false positive** — `Convert.ToInt32(GetMember(o, "Count") ?? -1)`, where `??` supplies the fallback *before*
  the convert and the sentinel genuinely is reachable — excluded by name, because a gate that cries wolf on
  correct code is one people learn to pass with `--no-verify`. 7 tests (`MemberReadTests`), including an oracle
  pinning `Convert.ToBoolean(null) == false`; drilled by restoring the old semantics inside the helper, which
  turns 4 of them red.
  **And then the gate was too narrow again, in the same way, and hid two more live bugs.** Its pattern matched
  `x = Convert.To…(GetMember(…))` but not `x = SomeCall(Convert.To…(GetMember(…)))` — one wrapping call, which is
  exactly the shape of the two worst sites in the family:
  `baseCat = CategoryFromProfile(Convert.ToInt32(GetMember(…, "AnimationCapabilityProfile")))` in the class scan,
  and its twin on the addon hook. Absent member → `0` → and **`CategoryFromProfile(0)` is `CatHuman`**. A renamed
  `AnimationCapabilityProfile` would therefore have registered *every* descriptor as human and applied human turn
  rates to ships, planes and vehicles — while `CategoryFromProfile`'s own `prof >= 0 ? CatHuman : -1` branch, and
  the `adProfCat >= 0` guards at both call sites, all say plainly that **-1 was meant to be reachable**. Through
  that read it never could be. A third site alongside them (`int adId = Convert.ToInt32(GetMember(addon,
  "PawnDefinitionId"))`, guarded by `if (adId >= 0)`) had no sentinel at all and would have registered under
  descriptor 0 — a different unit. All three now read through `MemberInt(…, -1)`.
  The lesson is the one this repo keeps relearning and had already written down: **a guard's "all clear" is only
  as wide as its regex.** Twice in one sitting this gate reported a clean tree while blind to the shape it was
  written for — first the two-line declaration, then the wrapping call. Each time the fix came from planting the
  shape and watching, never from reading the regex and believing it.

- **THREE FEATURES THAT LOOKED HEALTHY AND WERE NEVER RUNNING (2026-08-23).** The Community folder — Humankind's
  mod folder — was `const string @"C:\GameData\Humankind\Community"`, copied into three files: the District
  Factory's health check, Ship Status, and `HafCli.CleanExport`. That is one machine's junctioned layout, and
  every use of it sits behind `Directory.Exists`. Off that box the condition is false, so all three quietly did
  nothing — and **a guard that finds nothing is indistinguishable from a guard that found nothing wrong.**
  `CleanExport` was the worst: it answered `{"ok":true,"removed":0}`, which is also exactly what a successful
  clean prints. Ship Status said *"Last mod build: NONE FOUND"*, which reads as *"you have not built the mod"*
  when the truth was *"I do not know where to look."*
  The path cannot be looked up. Humankind **computes** it (`GetCommunityFolderPath()` = `GameDirectory +
  "/../Humankind/Community"`) and records it nowhere — `HKCU\Software\AMPLITUDE Studios\Humankind` holds Unity
  PlayerPrefs only, window positions, not one path value. So `HafPaths` derives it: saved override →
  `<Documents>/Humankind/Community` → **ask**. The asking is a real path, not a log line: Ship Status offers a
  **Locate…** picker and remembers the answer, the District Factory now says the stale-bundle check is NOT
  RUNNING rather than staying silent, and batch mode — which has nobody to ask — exits 2 naming both fixes.
  `Environment.GetFolderPath` rather than a literal `%USERPROFILE%\Documents\…`, and this machine is the argument:
  here Documents is `D:\OneDrive\Documenten` — OneDrive-redirected, another drive, **localized to Dutch** — and
  `Humankind` inside it is a reparse point back to `C:\GameData\Humankind`. A literal path is wrong three separate
  ways, and neither redirection nor a localized Documents name is exotic; the latter is the common case for most
  non-English players. Verified equivalent rather than assumed: the resolved path lists the same 25 mod folders as
  the old hardcoded one, identical listing, `ENCReload.*.1.3329` among them — no behaviour change here, correct
  behaviour everywhere else.

- **THE RELEASE WAS THE ONE ARTIFACT NOBODY COULD REGENERATE (2026-08-23).** The v0.1.0 zip was assembled by hand
  and its `INSTALL.txt` existed nowhere but inside that zip. In a project that treats every deployed thing as
  derived-never-edited — the pack's deployed copy, the bindings report, the smoke verdict — the thing players
  actually download was the exception, and it had drifted 178 commits and 40 fixes behind master without anything
  noticing. It also held two DLLs and nothing else: a player who installed it saw nothing happen, because the mod
  half was never in the box.
  `Tools/package-release.sh` builds both halves into one download, with two numbered top-level folders because
  they install to different roots (a Community module and a BepInEx DLL — no single "extract here" covers both)
  and a **tracked** `READ_ME_FIRST.txt` template so the shipped instructions cannot drift from what shipped.
  The guard that earns it: `pack.json`'s GUIDs point *into* the asset bundle, so a re-bake after the last mod
  build ships a pair that looks fine and is broken — *"waiting for leaves to load…"* forever, or a scrambled
  texture. Same rule as the District Factory's health check, moved to where it would otherwise reach a player,
  and drilled by back-dating the bundle (`rc=1`, both timestamps named). It excludes bake-test fixtures by the
  same three prefixes the delete guard uses: a `__feat_` fixture left at 17:07 against a 10:11 bundle would
  otherwise have failed every package on this machine.

- **HALF THE GATE ONLY EXISTED ON ONE MACHINE (2026-08-23).** The editor repo had **no CI at all** — ~15k lines of
  Unity editor C# whose only guards ran from a pre-push hook. That hook is per-clone config
  (`git config core.hooksPath Tools/git-hooks`) a contributor may never have set, and `--no-verify`, or a GitHub web
  edit that runs no hook whatsoever, walks straight past it. The argument against that arrangement was already
  written down — in *this* repo's `ci.yml`, in the comment explaining why three source-only guards had been moved
  onto the runner. It had simply never been applied to the other half. Both of the editor's portable guards (the
  hand-list gate, registry schema parity) are greps that take seconds; only `editor_compile_check.sh` genuinely
  cannot run, needing a licensed Unity 2021.3.1f1 install no hosted runner has, so it stays in the hook.
  The second, quieter half: `check.sh` has always run parity **best-effort** — "when the sibling checkout is
  present" — and on a runner it never is, so it took the `[SKIP]` branch every single time. Parity was therefore
  **one-directional**: an editor change was checked when ENCReload was pushed, while a plugin-side change to the
  regex fallback in `ParseModels` was guarded by *nothing*, in either lane, until somebody happened to push the
  other repo. That is the same class as the entry below it — a failure that announces itself nowhere, since a key
  the fallback forgot is silently dropped from a malformed-JSON pack with no throw and no log. Both workflows now
  check the sibling out and run the one parity script.
  Every new step was **fault-injected before being trusted**, the standard the rest of the gates are held to: a
  UI-edited field with no ownership-list entry, and a deleted `Regex.Matches` line in `ParseModels`, each turned its
  step red with `rc=1` and named the field. Two traps surfaced while wiring it, neither in the plan. The editor
  repo's `.gitignore` opens with `/*` — ignore-everything-then-allowlist — so without `!/.github` the workflow file
  is *silently untracked*: CI that appears to exist and never runs. And the plugin's `.csproj` excluded
  `baker/tools/Tests` from its default `**/*.cs` glob but had nothing for the `_enc/` checkout, which is a second
  repository landing inside the project; the exclude added for it was verified **load-bearing** rather than assumed,
  by reverting it and watching a planted invalid `.cs` break the build with real `CS` errors. Documented in
  [Testing](docs/Testing.md), which in the same pass was found stating the test count as **589** in one table and
  **681** twelve lines later while `dotnet test` reported **705**, and now owns that number in one place.

- **THE DEFAULT WAS DEAD CODE IN FOUR PLACES (2026-08-23).** `float x = 0.17f; float.TryParse(cfg, …, out x);` reads as
  *"0.17 unless the config overrides it"* and means *"**0** unless it parses"* — `out` is definitely-assigned, so a
  failed parse writes 0 straight over the initializer. Two of the four sites were live, both the district footprint's
  flatten height, and the consequence names itself: the 0 was handed to a path whose own `SetFlatHeight` clamps to
  `[0.02, 1]`, so the config route could produce a value the rest of the system defines as illegal — a footprint
  squashed coplanar with the ground, edges drowning wherever the terrain rises, from nothing worse than a cleared
  config key. **Nothing in HAF could have caught it.** It throws nothing, logs nothing and yields a perfectly plausible
  number; every guard the plugin has — the per-poll isolation, the injection-error ledger, the smoke verdict — watches
  for failures that *announce* themselves.
  The other two sites are the instructive half. One is rescued by a range check on the very next line; the other is
  harmless **only because its fallback happens to equal zero**, the failure value. Neither is a bug today and both were
  converted anyway, because a shape that is correct by coincidence is the one that gets copied a fifth time into a site
  where the coincidence does not hold. (The review that found this reported four live bugs; it was two live plus two
  copies of the shape, corrected in [Review-Backlog](docs/Review-Backlog.md) rather than quietly.)
  Fixed as `Plugin.ParseFloat` / `CfgFloat` — one pure function, **fallback as a return value, never an out-param** —
  which is [Decisions](docs/Decisions.md)' *"move the DECISION out of the method that does the I/O"* applied to the
  config path, and makes the shape unwritable rather than merely absent. It lives beside `Inv()` as the read-side
  mirror of the same invariant-culture policy: `Inv` guarantees a float HAF *prints* can be read back, `ParseFloat`
  guarantees a float HAF *reads* is invariant — a comma-decimal `"0,17"` falls back rather than silently becoming 17.
  21 tests (`CfgParseTests`), drilled by restoring the old shape inside the helper: **9 fail, including the null and
  blank cases** that were the likeliest real trigger. Found alongside it and fixed in the same pass: that key's own
  config description advertised *"Default 0.08"* against a bound default of `0.17` — the sentence the user reads while
  tuning the exact field, disagreeing with the code by 2×.

- **THE VALIDATOR HAD ~30 RULES FOR ENTRIES AND NONE FOR THE PACK ITSELF (2026-08-23).** `PackValidator` checked bones,
  files, pawns, formats and ranges — and not one thing about the wrapper the whole multi-mod format rests on:
  `modId`, `schemaVersion`, `dependsOn`, `loadAfter`, `overrides`. So a broken wrapper failed *soft* at runtime (named,
  graceful) and was never caught at **authoring** time, which is the only point where the author can still fix it.
  Every new rule mirrors behaviour **verified in `UniversalInjectPatch` before it was written**, not invented policy: a
  blank wrapper key falls back to the file name (`WrapperStr`); an `overrides` entry with a blank field is *silently
  dropped* at parse, so the author's intent vanishes with no runtime message at all; an unsatisfiable `dependsOn` gets
  the pack SKIPPED outright — the single Error, because everything else is advisory and the fail-soft contract stands
  (a test asserts exactly that, so a future rule cannot quietly start blocking).
  **The rule worth having is the ordering one.** An override replaces a pawn *already claimed* by an earlier-loaded
  pack, so the overriding pack must load AFTER its target. With neither `dependsOn` nor `loadAfter` naming it, order is
  whatever the game's module order happens to be — and if this pack lands first, the target's entry arrives later,
  finds the pawn owned by us, has no matching override of its own, and is dropped as an undeclared CONFLICT. The
  override then silently does the **opposite** of what the author wrote. Nothing named that before.
  Wired into both surfaces. The plugin reports into `haf_load_report.txt` from `WriteLoadReport` rather than the
  pre-flight pass, and that placement is the point: the pre-flight iterates `entries`, and a wrapper mistake bad enough
  to get the pack skipped contributes *no entries*, so it would have been invisible exactly when it mattered most. The
  editor's **Validate pack** button reports wrapper issues first — the surface this item was always about.
  23 tests, five mutations drilled, plus one that pins the shipped ENC wrapper as **silent**: a rule that fires on a
  healthy pack trains every author to ignore the report, which is the one failure a validator cannot survive.
  Deliberately still self-contained — the cross-pack questions (does `dependsOn` resolve, does the override's target
  pawn exist) need the whole pack set, which an author validating one pack does not have, and which the runtime's
  resolution report already answers with better information.
  Found on the way, and now documented in [Building](docs/Building.md): the editor compiles against the **deployed**
  `Haf.Schema.dll`, hand-copied between the repos, so a schema change is invisible on the editor side until someone
  copies it — and the failure presents as a compile error naming a member that plainly exists, which reads as your
  mistake rather than a stale binary.

- **CORRECTION, same day, from the drill: `56/46` IS a superset, and I had the diagnosis backwards.** The entry below
  says the ten-pawn gap *was* a double-count. It is not. With the dedupe shipped and reporting, the log read
  `walk verified against the scene scan: 55 sub-pawn(s), none missed (scene scan 45)` with **no "duplicate(s)
  collapsed" clause** — zero duplicates. The gap has a different cause: `SceneScan` only counts a sub-pawn whose **own
  gameObject name** matches a `pawnDescription`, while the walk, once a unit resolves to one of our entries, adds
  **every** sub-pawn of that unit's pawns regardless of name. So the walk legitimately sees sub-pawns the name-based
  oracle cannot. Superset by design — the verify block has always collected those as `walkOnly`.
  I took the backlog's "ten duplicates" claim at face value, repeated it as fact, and predicted the panel would read
  `46/46`. It reads `56/46`, correctly. **Same mistake as the footprint latch two hours earlier: ranked and described a
  defect from a stale note instead of measuring it first.** The backlog entry is corrected in place.
  The dedupe itself is KEPT, but on honest terms: the overlap it guards is structurally real — a unit in a battle *is*
  reachable through both `PresentationArmyEntities` and the battle's `AllUnits`, and a squadron through both its holder
  subtree and its air formation — and this session exercised **neither** (0 battle-start events, no air unit on the
  map). So it is defensive and **unproven in the wild**, not a fix for the observed number. What it did buy is the
  instrumentation: if the overlap ever does fire, the self-verify line now says so, where before nobody would ever have
  known. Needs a battle and an air unit on the map to be exercised.

- **~~`sub-pawn walk 56/46` WAS TEN PAWNS COUNTED TWICE~~ (2026-08-23) — see the correction directly above.** The number
  on the F8 panel read like a *superset* — 56 found against a 46-strong oracle, better than complete. I concluded it was
  the opposite. `WalkSubPawns` collects from four
  sources that are not disjoint: a unit fighting a battle is reached through **both** `PresentationArmyEntities` and the
  battle's `AllUnits`, and a squadron through **both** its holder subtree and its air formation's `MainPawn`. The miss
  detection was always sound (it is set-based on instance ids), so this never hid a gap — but every consumer of the list
  processed those pairs twice per poll, `ProcessEngineAudio` among them, and that is a top-six `FrameCost` bucket.
  Deduped by `GetInstanceID()` at the **boundary** of the walk, first occurrence wins, order preserved. Not inside the
  adders, and that placement is the whole subtlety: `AddUnitSubPawns` decides whether to fall back to a holder-subtree
  search by testing `result.Count == before`, so suppressing a duplicate mid-walk would read as "the pawn list yielded
  nothing" and fire that fallback for a unit already fully collected. A test pins the placement, not just the behaviour.
  The collapsed count now rides on the self-verify line, so an overlap that *grows* — a new holder list that re-reaches
  an existing one — announces itself rather than being absorbed.
  Eight tests, four mutations drilled. The one worth naming is **dedupe-by-reference**: each path yields a *different
  managed wrapper* for the same sub-pawn, so keying on the reference would collapse nothing at all in production while
  looking perfectly reasonable in review. The dedupe is generic with an injected id function for a real reason — a live
  `UnityEngine.Object` cannot be built in the test host, and Unity's overloaded `==` makes a bare `new Object()` read as
  null, so a test against the real type could not tell "deduped" from "dropped everything".

- **THE STRATEGIC FOOTPRINT DIED ON THE SECOND SAVE LOAD, AND NOTHING SAID SO (2026-08-23).** `footprintMaskInjected` is
  a `static bool` guarding a once-per-session injection. It was never reset — so on the second save load of a process
  `InjectReactorFootprint` returned immediately, while `ResetDistrictSessionState` had just queued the atlas and decal
  clone it guards for destruction. No strategic-zoom footprint at all, no error, no log line, until the game restarted.
  Re-injection is reachable (`loadedSelectorByKey` is `[SessionScoped]`, so the selector re-loads and the whole per-tile
  setup runs again); the latch was the only thing stopping it.
  **The leak beside it is why this is one fix and not two.** The injection creates three Unity objects and only one was
  owned — `ClonePrivateOutputLayer` tracks its clone, but the mask atlas and the decal clone went into
  `districtOwnedClones` never. That was survivable *only because the latch meant the method ran once per process*.
  Resetting the latch without tracking them would have converted a one-shot leak into a native atlas + decal leak on
  **every** save reload. Both now tracked. `reactorMaskTex` goes the other way and is marked `[ProcessLived]`: we decode
  it from a PNG once and every re-injection reuses it, so destroying it would leave the next session's atlas pointing at
  a dead texture.
  It is exactly the shape `SessionState`'s fence is documented as unable to police — a bare scalar, indistinguishable
  from a constant. Enumerating every one-way `static bool` in the plugin (set `= true`, never `= false`) found 35, of
  which **34 are legitimately process-lived** (`*Logged`, `*Dumped`, `*Resolved`) or are properties backed by
  `ScopedState`, which `S = new ScopedState()` already resets. So a blanket one-way-latch gate would have been 34 false
  positives and was deliberately not built; `Tests/DistrictSessionLatchTests.cs` is targeted instead — including a
  structural check that *every* Unity object the injection creates is owned, which catches the next clone added here
  rather than only the two that leaked.
  **The new test then found a second one.** A `[SessionScoped(Manual = …)]` field promises a hand-reset; asserting that
  something actually assigns or clears each one flagged `_subPawnScan`, whose sole reset site (the model session reset,
  commented *"session-1 sub-pawn components are corpses"*) set only the dirty flag. Never a correctness bug — the flag
  forces a rebuild before the next read — but the list went on holding references to every one of those destroyed Unity
  objects until something asked for the scan again. Now nulled there.
  Two of my own tests were caught cheating during the drill and are worth naming: one passed because **a comment
  quoting `_subPawnScan = null` satisfied its text search** (comments are stripped now — a prose mention is not a
  reset), and tightening an extraction regex silently stopped it matching any generic whose type argument list contains
  a space, dropping `_subPawnScan` out of the checked set entirely while the green line read the same. Canaries added
  for both awkward shapes. Same lesson as the catalog gate two entries down: **a guard that filters before it counts
  reports a smaller set, not a smaller number.**

- **A GATE THAT COUNTED 331 SITES AND SHOULD HAVE COUNTED 477 (2026-08-23).** Verifying the type-name migration in-game,
  the log showed `AccessTools.Field: Could not find field for type …Skeleton and name allMeshNames` **36 times in one
  session**. `typeprobe --exact` then said it plainly: **no assembly in the game declares `allMeshNames` at all** —
  `Skeleton` (base `MeshCollection`) carries only `skinnedMeshInfos`. So the probe missed every call, and the fallback
  branch it dropped into rebuilt the entire mesh-name array by reflection and then discarded it, because the
  `amnField?.SetValue(...)` meant to store it was equally null. Work done, thrown away, logged 36 times. The rename that
  actually lands is the `skinnedMeshInfos[0].MeshName` write above it. Dead block removed.
  **The real defect is that this is exactly what `check-catalog.sh` exists to catch, and it never looked.** The gate is
  regexes over source, and pass 1's accessor list stopped at HAF's own helpers while pass 2 gives up at the first `)` —
  so `AccessTools.Field(x.GetType(), "name")`, one of the commonest shapes in this codebase, was invisible. **146 sites
  across 70 distinct names**, never checked, while the pass line read "all 331 by-name literals catalogued". A filter
  that runs before the count cannot report its own blindness: an unseen shape is not flagged, it is silently subtracted
  from the denominator. Widened; the gate now sees 371. Drilled by putting a bogus member name in the newly-visible
  shape — **the gate as shipped at HEAD printed `OK — all 331 catalogued`, the widened one fails.**
  Of the four names the widening surfaced, three are real: `evolverDescriptorInstance` (`FxEvolverMaterial`) is a genuine
  feature path — the `[NonSerialized]` field `Instantiate` won't copy, which the reactor-footprint clone must carry by
  hand or `ResolveDependencies` NREs — so it is catalogued; `ContentTypeName` and `OutputEntries` sit in the
  `DistrictDebug`-gated dumps the catalog already exempts by policy, so they are site-allowlisted with that reason.
  The fourth was `allMeshNames`, which exists nowhere.
  **This is the third blind spot in this one guard** (08-22 the nested `GetMember(GetMember(…))` shape, 08-23 the
  `CachedField`/`GFA` family at 16 sites, now this at 146). Written up as its own lesson in [Testing](docs/Testing.md):
  when adding an accessor helper or call shape, extend `extract()` in the same commit, and drill by injecting a bad name
  *in the new shape* rather than re-running the gate. Found by a log line — not by the gate, not by `bindcheck`, not by
  review.

- **THE 7.85 MILLISECOND LOOKUP NOBODY WAS COUNTING (2026-08-23).** The question was "are all reflection lookups
  cached now?" — and the honest answer needed a benchmark, which then pointed somewhere nobody was looking.
  `AccessTools.Field`/`.Property`/`.Method` are 41–344 ns, and memoising them saves ~90 ns; `Type.GetField` is 20 ns
  and memoising it makes it **worse** (42 ns — the runtime already keeps a per-type member cache, so a `(Type, string)`
  tuple hash costs more than the lookup it replaces; see the GF entry below). But **`AccessTools.TypeByName` costs
  1,032 ns on a hit and 7.85 MILLISECONDS on a miss — every call, memoising nothing.** Three consecutive rounds:
  7.54 / 7.56 / 7.58 ms. That is a quarter of a 30 fps frame for *one failed type lookup*.
  **The danger is that it hides inside code written to be careful.** A failed lookup is what a renamed game type looks
  like, and the call sites all degrade gracefully — `if (type == null) return -1f;` — so the failure repeats forever
  instead of being reported. `DistrictInject.SchematicVis()` re-probed **two** types on every call and runs every 10
  frames all session: if either name broke, 15.7 ms every 10 frames, silently, presenting only as "the game feels
  bad". Worse still where the code looks *most* defensive — a `?? TypeByName(alt)` chain pays a **full** miss for
  every probe that is *meant* to fail, so the battle attack-replay's three-name probe cost ~15.7 ms of stall on the
  frame it first ran.
  Fixed by finishing a migration that was already half-done: the A6/A7 catalog sweeps had added
  `RenderFeatureProvider`, `AssetReferenceRepository`, `AnimationVariableNames` and friends as `GameBinding` accessors
  **but never migrated the call sites**, so the names lived in two places and the hot ones still paid full price. A8
  moved every one of them (19 ns on a hit, 13.7 µs to re-resolve a miss — 573x), turned each `??` chain into the
  accessor's own fallback list so the *winner* is what gets cached, and added a gate: `tools/check-catalog.sh` now
  fails on a raw `TypeByName` outside `GameBinding.cs`. Drilled — putting one back fails the gate.
  **Fallback ORDER turned out to be its own bug class, and `bindcheck` is blind to it** — it reports 132/132 whether an
  accessor resolved on its primary or limped in on a fallback. `typeprobe` against the shipped DLLs found two chains
  leading with a name that does not exist, i.e. paying a guaranteed 7.85 ms miss before reaching the real one:
  `GroundMaterialTextureData` led with a **nested** form that is NOT FOUND in this build, and the battle replay's
  `AnimationVariableNames` probed *three* names of which **none** match — the real type is
  `Amplitude.Mercury.AnimationVariableNames`, and the bare-name probe only ever worked via the simple-name `GetTypes()`
  walk over every loaded assembly. (My first pass got `GroundMaterialTextureData` backwards, preserving the call site's
  intent instead of checking the game; the typeprobe refuted it.) Both now lead with the name the build has, and the
  order is pinned by test.
  Also on the way: `GameBinding._typeCache` is a plain `Dictionary` with no thread contract stated; audited (the three sim-thread hooks
  reach reflection only via the `ConcurrentDictionary` in `UniversalInject`, never a `GameBinding` accessor) and
  annotated `[MainThread]` with the audit written beside it — a contract, not a bug fix.
  New `Tests/TypeResolutionTests.cs` pins the property the whole swap rests on: a **miss must not be memoised**, or
  every type HAF resolves before the game finishes loading would be dead for the session. It proves it the real way —
  ask for a type that doesn't exist, create it in a dynamic assembly, ask again. Drill note recorded in the file:
  `Cached` guards this twice (skip the null on write, ignore it on read) so *either* mutation alone survives and only
  both together are caught.

- **GF STAYS UNCACHED — AND THE 1,524 ns THAT JUSTIFIED CACHING IT WAS WRONG (2026-08-23).** The commit that reverted
  `DistrictInject.GF`'s cache quoted `AccessTools.Field` at 1,524 ns against a memoised 49 ns, "31x". A second harness
  says 131 ns. The first figure was cold-start metadata warm-up (~2,200 ns on the first-ever call for a type) leaking
  into too short an average. The revert itself was right and stands — `Type.GetField` 20 ns vs 42 ns cached — but the
  number used to justify its sibling `GFA` was inflated by 12x. Corrected here and in `docs/Performance.md` rather
  than quietly: `GFA` is still worth having (131 → 43 ns), just for a much smaller reason than claimed.

- **THE POSE HOOK'S FLOOR COST HALVED — TWO READS THE 08-21 PASS MISSED (2026-08-23).** With `SelectorTile` gone the
  top six was entirely pose work, and `PoseVanilla` stood out: **210 µs = 116 adds × 1,805 ns**, apparently 1.8 µs
  just to decide a pawn is *not* ours — 20× the 89 ns the district skip costs for the same kind of decision.
  **That framing was wrong, and reading the code corrected it:** `TryReadLastPawn` must read the manager's
  `pawnEntries` array and `pawnCount` before anything can tell whose pawn it is, so there is no cheaper decision to
  make — those two reads are the hook's floor. But they were still on plain reflection. The 08-21 pass compiled
  accessors for everything inside the PawnEntry **struct** (that is what took `PoseOurs` 25-57 µs → ~5 µs); the pawn
  **manager** is a different type and never got the same treatment. This page's own figure is ~0.5-1 µs per boxed
  reflection get on Mono, and two of those is the whole 1,805 ns. They run on EVERY add, ours and vanilla alike —
  162/frame in the measured scene. `PawnFast.EnsureMgrInit` compiles them per manager type with the reflection path
  kept as the fallback, as at every other PawnFast site. **Drilled in-game:** `pose vanilla` 1,805 → **1,006 ns/add**
  (−44%), `pose ours` 6,390 → **3,424 ns/add** (−46%), and the log confirms the mechanism —
  *"manager accessors compiled for PawnManager (pawnEntries, pawnCount)"*. `PoseOurs` falling too is the tell that
  this really was the shared floor rather than something vanilla-specific: both paths call `TryReadLastPawn` first.
  *(Totals are NOT comparable here — the verification scene had 46 vanilla adds against 116 and 17 ours against 46.
  ns-per-add is the scene-independent figure, which is exactly why the meter computes it.)* It also exposed a
  `FastMember` shape with **no coverage at all**: a reference-typed field read off a CLASS (`Castclass`, not
  `Unbox`) — everything before was boxed structs. Three tests added, drilled by emitting `Unbox` for the class
  path, which fails two tests and crashes the host on invalid IL.

- **`SelectorTile`: 219 µs → 6 µs — IT WAS WALKING 2,668 DISTRICTS TO FIND ONE (2026-08-23).** The measurement below
  came back unambiguous: `districts 2668 skipped 237.3 µs (89 ns ea), 1 ours 5.6 µs (5592 ns ea)`. The scan **was**
  the bucket. Three causes, all in the district tracking list: the poll iterated everything instead of the matches;
  **nothing ever removed a destroyed district**, so razed districts and every district from a previous in-session
  load stayed for the whole session, each costing a Unity fake-null check (a native interop call) every frame; and
  the dedup on Add was a **linear scan** — O(n) per district-build event at n=2,668, O(n²) over a session. Now a
  matched subset refiltered only on change, a prune, and an O(1) set that compares by **reference** (UnityEngine's
  `Equals` compares native pointers, so two *different* destroyed districts compare equal and a value-based set
  would collapse them). **Drilled in-game twice**, and `Update` moved by what the measurement predicted:
  `SelectorTile` 218.7 → **6.3 µs**, districts walked 2,668 → **1**, `Update` total 391 → **167 µs** (−224 µs against
  237 µs of measured scan); the log confirms the mechanism — *"matched 1 of 2669 tracked district(s)"*. **Read the
  bucket, not the total:** HAF's total went 612 → 671 µs across those runs and that is not a regression — the later
  scene had 46 live pawns against 18 and `PoseOurs` alone went 74 → 294 µs. That is the same trap that produced a
  wrong claim earlier the same day, and the reason the correction above exists. *Three process notes, all the same
  lesson in different clothes:* two of four mutations survived the first drill because the **tests** were weak, not
  the code (a "refresh only while empty" bug passed a test that started empty; a reference-vs-`Equals` mutation is
  invisible to a stand-in that doesn't override `Equals`); the **pre-push gate refused the push** when
  `DistrictScanTests` passed alone and failed in the full suite, because it and `BindStallTests` both reset District
  session state and xUnit runs classes in parallel — the second isolation bug of the day from that root; and the
  bucket that had been dismissed as "diffuse" for two passes turned out to be a list nobody was pruning, which is
  what recording a *verdict* instead of a *measurement* costs. **Still open:** the per-match work reads ~6 µs steady
  but **~497 µs during the load window**, visible only now that the scan no longer hides it.

- **`SelectorTile` — THE MEASUREMENT BEFORE THE FIX (2026-08-23).** At 219 µs/frame it is **36% of HAF's entire
  per-frame cost** and the largest unexplained number in the runtime. It has now been looked at three times: 08-21
  called it *"diffuse per-district overhead, left as is (0.6%)"*; 08-23 accounted for **~9 µs** of it (the Fx-tree
  walk re-resolving every field on every visit) and left **~210 µs** unattributed. Ruled out by reading this round:
  every per-loop diagnostic — `DumpPlbcLevers`, `DumpAllChannels`, `DumpGroundMatchers`, `DumpSelectorElements`,
  `DumpNativeGroundCandidates` — is correctly `DistrictDebug`-gated **and** latched, and `ResolveMainLayer` is
  cached, so none of them contribute. The existing buckets already said it is the loop's own head (`SelTileLoop` ≈
  `SelectorTile`; bind/albedo/flat never reach the top six). What they could **not** say is the thing that decides
  the fix: the loop walks **every district the game presents** to find the one or two that are ours, so 219 µs is
  either many cheap skips (fix: keep a matched subset and stop walking the rest — a skip still pays a Unity
  fake-null check, which is a native interop call, not a reference test) or a few expensive matches (fix: the
  per-match work). `SelTileSkip`/`SelTileOurs` now split it, and their **call counts are the district counts** — a
  number HAF has never printed: `districts 47 skipped 47 µs (1000 ns ea), 1 ours 180 µs (180000 ns ea)`, silent when
  the district axis isn't running. The ours-timer closes in a `finally` because that body has **six `continue`
  paths**, and an `End()` they skipped would under-count time *and* calls — the same accounting leak the 08-22
  `Update` fix closed. **Deliberately no fix yet**: picking one without the numbers is exactly what produced the
  "diffuse" verdict that turned out to be partly wrong. Two tests pin the summary segment (and its silence),
  drilled by removing it. See [Performance.md](docs/Performance.md) §6.

- **BACKUPS GOT SMART, AND STOPPED FAILING IN SILENCE (2026-08-23, editor side).** Found by accident while checking
  whether the offsite copy existed: the *Offsite folder* had been renamed hours earlier, the window displayed the
  dead path as if it were fine, and `OffsiteZipCore` opened with an unconditional `Directory.CreateDirectory`. The
  next backup would have **silently recreated a local folder nothing syncs** and reported *"Offsite: zipped N files
  → …"* — a completely successful-looking line about a backup that was no longer offsite in any sense.
  `SnapshotInto` had the same hole for the backup **root**: creating the new *timestamped* folder is correct,
  creating its *parent* is not — a renamed root or an unmounted drive rebuilt the chain and started a fresh empty
  history while every real snapshot sat under the old path and the *Existing backups* list simply went empty. Both
  now **refuse** and name the path and the likely cause, and both warn **in the window** the moment the path is
  missing, because a refusal that only reaches the status line after a run is no use when the daily auto is
  unattended. *(Drilled: with the path left stale deliberately, a full backup wrote its local snapshot and created
  nothing — `D:\Backup\Compressed` stayed absent.)*
  **Then the size problem, measured rather than assumed:** two snapshots 3.5 hours apart differed in **18 of 4,076
  files** — every backup re-copied ~1.4 GB of which ~99.6% was byte-identical, `source` alone (the licensed models)
  being 971 MB of it. Locally, unchanged files are now **hard-linked** to the newest snapshot: zero extra bytes,
  each snapshot still a complete independently-restorable folder, the Time Machine / `rsync --link-dest` trick.
  First real run: **4,077 files, 3,966 hard-linked (1.2 GB saved), 111 copied (65.4 MB)** — verified by link count
  (`stat %h = 2`), not by the report, because `du` on Windows cannot see NTFS hard links and its "saved" arithmetic
  would have been self-confirming. Offsite, an unchanged snapshot is now **not uploaded at all**: a SHA-1 over every
  file's path, size and mtime is written into the snapshot and beside each zip, and a match means the existing zip
  already IS this backup. Not a hash of the bytes on purpose — reading 1.4 GB to decide whether to upload 1 GB is a
  poor trade, and it is the same evidence the copy step already trusts. An absent or unreadable signature always
  proceeds: **"I don't know" must never be read as "unchanged"**, and the sidecar is written only after the zip is
  verified and moved, so a crash mid-zip cannot leave a signature claiming an upload that never happened. Safe
  because nothing writes INTO a snapshot — restore copies *out*, the delete-guard copies *in* from the live tree —
  and a failed link falls back to a plain copy: costs space, never correctness. See [Backup.md](docs/Backup.md).
  **DRILLED 2026-08-23, both directions.** Restoring: a real hard-linked file (`links=2`) copied out of a snapshot
  and then edited left **both** snapshots byte-identical and the link count at 2 — the restore path is safe as
  documented. The hazard: writing INTO a hard-linked file really does change every name sharing it, and deleting one
  name really is safe, confirmed on scratch files. *The first attempt at that negative control silently failed to
  create the link and reported "hazard NOT real" — the same false-negative shape as a mutation that never applied,
  the third time in one day. Redone with the link creation verified first.* And the drill found a real defect nothing
  else would have: `fsutil hardlink list` showed the 12:40 snapshot sharing bytes with the **09:11 `_auto_`**
  snapshot rather than the 12:27 manual one beside it — `PreviousSnapshot` ordered by NAME, and `_auto_` starts with
  `_` (0x5F), which sorts after every digit. Never wrong (any previous snapshot is a valid link base) but wasteful:
  it linked against a 3.5-hour-old base and copied 111 files where ~18 had changed. Now ordered by time.
  **Follow-up the same day — the local root was 17 GB and 6.4 GB of it was junk.** 362 delete-guard folders, almost
  all bake-test fixtures the guard had faithfully snapshotted: every suite run bakes assets under a throwaway prefix
  and deletes them again, and `__smoketest__ReconDrone` alone was 1.9 GB as eight copies of one 232 MB fixture. The
  restorable list had become a wall of `__convgate__` entries, which is the real cost — *a safety net nobody can see
  into is not a safety net*. The guard now excludes test fixtures the same way it already excluded preview scratch
  (*it protects what cannot be rebuilt, not what rebuilds itself*), referencing each suite's **own prefix constant**
  rather than a copy, because a duplicated literal would drift silently the day a suite renames its fixtures. And the
  layer finally has retention — it was the only one without any — pruning by **age, not count**, since a burst of
  thirty deletions in one afternoon must not evict the single one from yesterday that someone actually needs.
  Configurable in the window (default 14 days, **0 = keep forever** for anyone relying on the original promise);
  manual backups, `_prerestore` and Factory `_removed_` undo snapshots are still never auto-deleted.

- **ONE THROWING POLL NO LONGER DISABLES EVERY POLL AFTER IT (2026-08-23).** The 08-22 fix put `Plugin.Update`'s
  fan-out in a `try/finally` so the frame accounting always closed — but the `try` still wrapped **all ~25 polls**,
  and the catch's own wording admitted the rest: *"the rest of this frame's polls were skipped."* A poll that threw
  took every poll after it down, that frame and every frame it kept throwing, so a persistently failing
  `TickTexture` silently disabled `BattleTurn`, `FacingPersist` and `Formation` — subsystems with nothing to do with
  textures — behind one once-per-message warning that had scrolled away hours earlier. Each step now runs in its own
  `Poll(bucket, name, run)` guard: timed into its bucket, its failure named and counted **against its own site** so
  the smoke report's error list says *which* subsystem broke, and its neighbours run regardless. The delegates are
  cached in `readonly` statics rather than converted at the call site, because a method-group conversion at 25 call
  sites allocates an `Action` per poll per frame — the kind of cost this file exists to measure rather than assume.
  Granularity is the BUCKET, not the individual call (the three dial polls still share `Dials`), because the bug is
  cross-SUBSYSTEM silence and splitting them would change what the FrameCost buckets mean. The outer catch survives
  as a backstop for the fan-out itself and now says so. 6 tests, drilled by making `Poll` propagate again (4 caught).
  **DRILLED IN-GAME 2026-08-23** (build `08:54 UTC`): 0 `per-frame poll … threw`, 0 fan-out throws, every bucket
  still populated (`SelectorTile` 218.7, `PoseVanilla` 103.5, `PoseOurs` 74.9, `AnimStates` 45.6, `EngineAudio`
  40.2 µs), smoke PASS, 0 injection errors — and `Update` at 391 µs against 396 µs before, so the 25 guards and
  their cached delegates cost nothing measurable.

- **A MALFORMED CHARACTER NO LONGER DELETES EVERY CUSTOM DISTRICT (2026-08-23).** The twin of the pack-`modId`
  crash, in the sibling that was overlooked. `haf_districts.json` was parsed by one `JObject.Parse` inside one try,
  with the per-entry loop inside it too: a **single malformed character** left `distModels` empty and every custom
  district silently gone behind one LogError, and a single bad **entry** aborted the loop and took every entry after
  it as well. The model registry has had a field-by-field regex fallback for exactly this since it shipped
  (`ParseModels`); its twin never got one — the recurring shape of this codebase is a fix that lands in one of two
  twins. Now three layers, matching `ParseModels`: the primary object parse, **per-entry isolation** so one bad
  entry is skipped loudly instead of sinking its neighbours, and a **regex fallback** when the document itself will
  not parse. Every recovered value goes through the same converters and the same accept/reject gate (`Usable`) as a
  parsed one, so the fallback cannot smuggle in something the primary path would have rejected. 12 tests including a
  **parity oracle** — the two extractors compared field-for-field on one document, which is the only thing that pins
  the fallback's index alignment. *Two drill lessons, both of them the same shape as the gate that passed while
  blind:* the first fixtures were built with `.Replace("}\n          ]", …)`, which matched **nothing**, because a
  verbatim string in a CRLF file contains `\r\n` — the "broken" document was byte-identical to the valid one, so
  the whole regex fallback could be deleted with the suite still green. And `ParseDistricts` filters through
  `Usable`, whose GUID check needs the live game, so assertions on it were vacuous outside it; the raw seam
  (`ParseDistrictsRaw`) is where the primary-or-fallback decision is observable. Both fixtures now have a test of
  their own asserting they really are malformed. Five mutations drilled, all caught.

- **A DISTRICT THAT NEVER BINDS NO LONGER FAILS IN SILENCE (2026-08-23).** The scoped poll retries the building-element
  bind about once a second for as long as a district is unbound, and that retry is right — selectors load
  asynchronously, so early failure is normal. Everything around it was wrong, in two ways that compounded.
  *(1) The one-shot log key was the REASON, not the DISTRICT.* `bindLog.Add("notgt")` / `Add("nodonor")` share one
  session-scoped set across every district, so the FIRST district to stall claimed the key and every other district
  was permanently silent for that reason — with two districts, one masks the other entirely. *(2) It was
  `Plugin.Diag`*, gated behind `VerboseLog`, which is **off by default**. Together: at default settings a district
  could fail to render for an entire session and emit **nothing, at any severity, no matter how long it went on** —
  which is exactly what made the retry loop invisible while it was also burning ~580 uncached reflection lookups a
  second (see the Fx-tree entry above). Fixing the cost first is what made fixing the silence urgent: the symptom
  that would eventually have exposed it is now gone. The key is `(district, reason)` so each district speaks for
  itself; a stall that outlives "still loading" escalates **exactly once** to a real `LogWarning` naming the
  district, the reason and the consequence (*"its custom visual will NOT render"*); and the counter resets on a
  late bind so it never carries into a re-arm. **The retry itself is unchanged and still never gives up** —
  fail-soft stands, per the pre-flight rule; what changed is that it stopped being mute. Threshold is a named
  constant (`BindEscalateAfter = 30`, ~30 s at the poll's 1/s) behind a pure `ShouldEscalateBind`, which fires on
  the Nth attempt rather than every attempt past it — an already-unrecoverable stall must not become log spam.
  8 tests, three mutations drilled: re-keying the counter globally (3 caught), escalating on every attempt past N
  (2), and disabling the escalation entirely (4). *Note on that third one: the first harness run reported it
  SURVIVED — the perl expression had silently failed to apply. A mutation drill that does not verify the mutation
  landed reports "your tests are weak" when the truth is "my drill missed", which is the same failure shape as the
  catalog gate that passed by no longer seeing its inputs. Re-run with the edit verified, it fails 4 tests.*

- **TWO LINKS WRITING ONE FORMATION NAME ARE NOW DETECTED (2026-08-23).** Investigating the seven `[Formation]`
  warnings in a clean load found `'Formation_1'` warning **twice**. Cause: three registry links target that name
  and two of them carry dummy data, so each performed its own in-place overwrite.
  The immediate defect was in what the log SAID — `created` only ever remembered formations HAF **injected**, never
  ones it **overwrote**, so a repeat write looked like a first write and re-emitted a warning whose text blames a
  *vanilla* collision (*"If that name is a vanilla formation…"*) for what is really a collision inside the author's
  own registry. The latent one is worse: formation data lives in the database **under a name**, so every link on
  that name resolves to the same object and **the last write wins for all of them**. Verified harmless in the
  shipped pack — both writers put a single dummy at the origin, byte-identical — but nothing checked, so the day
  they diverge one unit silently inherits the other's layout with no signal but two warnings the author has already
  learned to ignore. Now: `FormationSignature` derives a comparison key from exactly the four things
  `FillFormationFields` writes — the **scaled** dummy positions (so `layoutScale`, and the `scale` it falls back
  to, are seen through), the per-orientation coordinates, the six `ColumnsCountPerRow` arrays and the low-spec
  reference — so it cannot drift from the write it describes. `ReportFormationCollisions` runs at **parse**, before
  anything has been written: identical data is a Diag, differing data is an **ERROR naming both links** and saying
  which way the clobber goes. At apply time the write itself is **unchanged and unconditional** — only the log line
  now distinguishes a first overwrite (warns, as before), an identical repeat (Diag — the duplicate alarming line
  is gone) and a differing repeat (error). A pure repoint carries no data and can never collide, so the shipped
  pure-repoint link is correctly silent. 12 tests, four mutations drilled: dropping `layoutScale` from the signature
  (2 caught), un-skipping pure repoints (1), never reporting a conflict (3), dropping `lowSpec` (1).

- **THE FX-TREE WALK STOPPED RE-RESOLVING EVERY FIELD, EVERY VISIT (2026-08-23).** Investigating "those HarmonyX
  warnings in the log" found they were not noise: **23,194 of the log's 37,329 lines — 94% — were
  `AccessTools.Field: Could not find field`**, and they came from `CollectLeaves`, the recursive Fx-material walk.
  The walk is POLYMORPHIC: it probes every node for both emitter and selector shapes, so each node necessarily
  MISSES the ~4 probes for the shape it isn't. Every miss was an uncached type-hierarchy walk plus a formatted log
  write, and with ~121 emitter nodes in the tree and a bind that retries once a second while a district is unbound,
  that ran forever. The tell was one line above the offender: `GF` — `// no AccessTools warning-on-miss (probing
  spams the log)` — exists precisely to prevent this, and `CollectLeaves`, defined immediately beneath it, used GF
  for probe 1 and `AccessTools.Field` for probes 2-9. The migration stopped one line in. **The fix is NOT a swap to
  `GF`:** GF is `Type.GetField`, which cannot see a PRIVATE field inherited from a base type, while
  `AccessTools.Field` walks the hierarchy — swapping would silently change which nodes the descent can reach, the
  one thing that must not move. New `GFA` memoizes `AccessTools.Field` instead: identical `FieldInfo`, one dict hit
  on a repeat, warning at most once per (type, member) per process. Applied to `CollectLeaves` and its twin
  `SetInstantAppear`. **Drilled in-game: 23,194 → 149 warnings (156×), log 37,329 → 779 lines**, and — the check
  that actually mattered — the descent resolves exactly what it did before: the Oracle still binds
  (`bound 1 building element(s) across 1 tile(s)`), its selector still lands on channel 0, the mesh footprint still
  finds its 2 elements, smoke still PASS, 0 injection errors. `SelectorTile`, previously the single most expensive
  HAF bucket at 227.7 µs/frame. **CORRECTED 2026-08-23:** the first draft of this entry said it "dropped out of the
  top six entirely (below 10.7 µs)". That was measured in a session with 3 injected models and 1 live pawn against
  the original's 19 and 18. The reasoning for quoting it anyway — that the district state string was identical in
  both (`2 district(s) [1 tile(s) live, 1 scoped]`) so the bucket was comparable — **did not hold**: a later heavy
  run put `SelectorTile` straight back at the top. Two runs reporting the same district state differed ~20× on it,
  so that string does not capture what drives the bucket, and it cannot be compared across unlike scenes.
  Like-for-like, both heavy scenes: HAF total 608 → 570 µs, `Update` 396 → 391 µs, `SelectorTile` 227.7 → 218.7 µs.
  The honest result is **~9 µs (~4%)**, not a collapse; `SelTileLoop` ≈ `SelectorTile` in every reading, so the bulk
  is the loop head, not the bind. What the change unambiguously fixed is the LOG — 23,194 → 149, re-confirmed at
  209 on the later heavy run — because the walk that produced those lines runs on the bind retry (~1/s), not per
  frame. Silencing it was worth far more to the log than to the frame, and the first draft did not say so.* **A gate lesson came with it:** adding `GFA` made
  `tools/check-catalog.sh` blind to those sites — its alternation ends `|GF)\(`, which `GFA(` does not match — and
  the gate still reported OK, because a shape it cannot see is a shape it stops counting rather than one it
  reports. Taught, and drilled both ways with a planted bogus name: the un-taught gate passes it, the taught gate
  fails and names the file and line. The script now says that any new accessor helper must be registered there.

- **EVERY OUTPUT NAMES THE BUILD THAT PRODUCED IT (2026-08-23).** The two fixes above were drilled in-game and came
  back **PASS** — F8 smoke green, 22 models loaded, 0 injection errors, and the editor's 43-test bake suite green
  too. The PASS was real and the code was fine, but it was **evidence about the wrong build**: the deployed
  `HumankindAssetFramework.dll` was dated `08-22 22:41`, from the previous day, and neither fix was in it. Nothing
  on screen, in `LogOutput.log`, in `haf_load_report.txt` or in `haf_smoke_report.txt` said which build was
  talking, so a stale-DLL drill was indistinguishable from a fresh one — the failure mode this project spent the
  whole day removing from *packs*, sitting in its own diagnostics. What gave it away was a header field that
  happened to be new (`schema implemented=`); without that coincidence the run would have been recorded as
  verification. Now `Plugin.VersionLine` — `HAF 0.1.0 (built 2026-08-23 07:30 UTC)` — leads the **F8 panel** (first
  line, above the binding banner, because the panel is what gets screenshotted as proof), the **boot log line**,
  and the header of **both** reports. The stamp is compiled in via an MSBuild `AssemblyMetadata` attribute rather
  than read from the DLL's file time, so it describes the CODE and survives every copy, deploy and backup restore;
  the file time remains as a fallback and *labels itself as one*, because a file time answers "when was this
  copied", not "what is in it". Deliberately non-deterministic: this assembly is a hand-deployed game plugin, never
  a cached build input. `Tests/BuildStampTests.cs` guards the csproj stanza — losing it would break no build and no
  other test, it would just quietly restore the ambiguity — drilled by stripping the attribute and watching the
  test fail through to the file-time fallback.

- **THE FIRST CUT OF THE WRAPPER GUARD WARNED ON THE REFERENCE PACK (2026-08-23, same day, caught by the drill).**
  Shipping the `modId` fix introduced a regression the unit tests could not see: `WrapperStr` warned on any key
  that was present-but-unusable, and **empty string is how the editor writes "not set"** — every pack it bakes
  carries `"module": ""` and `"moduleGuid": ""`. So ENC itself logged two warnings on every clean load. Behaviour
  was correct throughout (the folder-name auto-match resolved, `enc #1→ENCReload`); only the noise was wrong — but
  a warning that fires on the reference pack has stopped meaning anything by the second load, which is the same
  disease as the silence it replaced. The rule is now per-key: a **wrong type** (number, bool, object, array) warns
  on any key, because nothing emits `"modId": 3` on purpose; a **blank** warns only where nothing writes it blank
  by design — `modId`, where the fallback silently renames the pack to its file name and that name is the identity
  other packs write `dependsOn`/`overrides` against — and is a Diag line on `module`/`moduleGuid`, where blank *is*
  the editor's idiom. Pinned by a test that asserts the reference pack's exact wrapper shape logs **zero**
  warnings. That test needed two negative controls to be worth anything, and they earned their keep immediately:
  the first capture hooked `BepInEx.Logging.Logger.Listeners`, which a bare `ManualLogSource` is not attached to,
  so it recorded nothing and the "no warnings" assertion **could not fail**. The controls failed, the capture moved
  to the source's own `LogEvent`, and all four now bite.

- **`schemaVersion` DOES SOMETHING NOW (2026-08-23).** The same critical review found the registry's version field
  was decorative: parsed on both paths, printed into `haf_load_report.txt`, and **read back by nobody**. A pack
  could declare any version at all and load identically. The README calls the registry "the public API other mods
  build against", which makes an unread version field worse than no field — it tells a pack author they are
  protected against a skew that is in fact entirely unchecked. The decision the fix needed turned out to be already
  made and already written down: [Multi-Mod.md](docs/Multi-Mod.md) has documented the contract since the pack
  format shipped — *"Currently `1`. Evolves **additively** — new keys are added, old files keep loading"* — so the
  work was to **implement the documented contract**, not to invent one. And additive evolution is what makes
  *refusal* the wrong lever: a pack from the future is a pack whose extra keys this build strips
  (`registryConfigKeys`) and whose known keys it reads exactly as the author intended, so refusing it would break
  something that demonstrably works to protect an author who would far rather a dial degrade than lose the whole
  unit. What was missing was never enforcement — it was ever **saying so**. Now: `Haf.Schema.HafSchema` owns the
  number (`Version` / `MinReadable` / the `Unversioned` sentinel) in the project the editor and plugin already
  share; `CheckSchema` classifies each surviving pack against it and returns **null for the ordinary in-range
  pack**, so the report keeps talking about conflicts instead of restating a number it already prints. A pack from
  the future **warns** — naming the consequence (*"keys introduced after schema 1 are stripped and IGNORED, so
  dials the author set may silently do nothing"*) and the remedy (*"Update HAF"*); an unversioned legacy pack gets
  a quiet note, not a warning; a version below the floor warns to re-bake (the reserved lever for the day a
  field's *meaning* changes — the one break the additive contract does not cover). The implemented version now
  prints in the load-report header, `schema implemented=1 (reads 1+)`, directly above each pack's own
  `schemaVersion=` line, because that side-by-side is the comparison a modder is actually making when they open
  the file. **Fail-soft is pinned by test**, not just by intent: a theory over `{0, 1, 99, -5}` asserts no verdict
  can ever cost a pack its place, so turning the advisory into a gate fails the build. 18 tests in
  `Tests/SchemaVersionTests.cs`, including both parse paths (an advisory that fired only on the Newtonsoft path
  would miss the hand-written pack — exactly the one most likely to target a newer HAF). Three mutations drilled:
  the off-by-one that warns on the current version (3 caught), legacy packs falling through to the floor (2), and
  the future advisory going silent again (6). The number is also quoted to pack authors in two docs, so
  `tools/check-docs.sh` now fails the push if either drifts from the constant — drilled in all three directions.
  *Known residue, both in [Review-Backlog.md](docs/Review-Backlog.md):* ENCReload's `ModelRegistry.cs` still holds
  a **fourth** copy of the number as a literal that no guard compares, and the warning cannot yet name *which*
  dials are ignored — the stripped-key set is computed but a real pack carries ~56 legitimate bake-time editor
  keys that would bury the two that matter.

- **ONE BROKEN THIRD-PARTY PACK NO LONGER SINKS EVERY OTHER PACK (2026-08-23).** A critical review found, and a
  drill confirmed, that `"modId": null` in any `pack.json` disabled **all** custom content for the session — the
  reference pack included. The mechanism: `(string)root["modId"]` returns C# **null** for a JSON null *without
  throwing*, so it slipped past `ParsePack`'s catch and reached `ResolvePacks`' duplicate-id `Dictionary` as a null
  **key**. `TryGetValue(null)` is an `ArgumentNullException`, and its only handler resets `entries` and latches
  `loaded` after three tries. The failure was also close to undiagnosable: `WriteLoadReport` sits past the throw, so
  `haf_load_report.txt` was never written, and the log carried a bare stack trace naming **no file**. The
  boot pre-flight could not help either — it runs after registration, which never happened — and `PackValidator`
  has no rules for wrapper metadata at all, only for model entries. The tell was that the **regex recovery** path
  had guarded this exact shape since it was written (`.Groups[1].Value.Length > 0`) while the primary path never
  did: the fallback was more defensive than the thing it backed up. Fixed in three layers. *(1) At the source:*
  `WrapperStr` accepts a wrapper string only when it is really a non-blank string, so `modId` / `module` /
  `moduleGuid` that are JSON-null, numeric, object, array or blank keep the computed file-name default **and warn**
  — silently discarding what an author explicitly wrote is the failure mode this path exists to stop. `ParsePack`
  also gained a post-condition: no `Pack` leaves it without a usable id, even from a file literally named `.json`.
  *(2) Defence in depth:* `ResolvePacks` is the pure, separately-tested entry point, so it now treats an unusable id
  as any other broken pack — **skipped, loudly, by name** — instead of throwing. The blast radius of a broken pack
  is that pack. *(3) Diagnosability:* the load-failure log line now carries the discovered pack list, so an
  unanticipated throw still hands the modder a candidate set to bisect. Two adjacent bugs of the same family fell
  out: a non-integer `schemaVersion` used to **throw on the cast**, dropping the whole header into regex recovery
  and logging "header didn't JSON-parse" against a file whose JSON was perfectly well-formed; and ids are now
  trimmed on *both* sides of every reference (`modId`, `dependsOn`, `loadAfter`, `overrides`, in the primary path
  **and** its regex twin) — trimming one side only would have turned a harmless trailing-space typo into a
  dependant that resolved today and was skipped tomorrow. 20 tests in `Tests/PackWrapperMetadataTests.cs`,
  mutation-drilled: **15 of the 20 fail against the pre-fix code**, and the 5 that pass either way are the
  deliberate no-regression guards.

- **THE LAST THREE FROM THE 08-22 REVIEW (2026-08-22).** *(1) The fourth hand-maintained field list is now gated.*
  A clone owns no assets until its own bake, so every `int[4]` GUID on the copy must be reset — an inherited one
  silently points the clone at the **source's** ClipCollection, which is how `clipIdleAlt2` shipped. That fix
  carried a good comment and nothing else; three lists of exactly this shape were already gated (the two ownership
  rebases, the recipe round-trip) and this one was not. `check_handlists.sh` now compares `ModelDef`'s 11 `int[]`
  fields against the Clone block on every push, and the drill re-removes `clipIdleAlt2` to watch it named and
  failed. *(2) `Plugin.Update` closes its accounting even when a poll throws.* Unity catches per-message, so a
  throwing poll skipped the whole tail of the method — including the two lines that close the frame. The Update
  bucket lost that frame while its sub-buckets kept their ticks, and `frames` stopped incrementing while the window
  kept aging, so fps read low, `frameUs` inflated, and the percentage collapsed toward zero: **the meter read its
  healthiest exactly when HAF was most broken.** `try/finally` fixes the reporting; the `catch` names the failure
  once (and marks an injection-error site) instead of letting Unity's per-frame spam bury its own first line.
  *(3) The meter's advertised scope now matches its real one.* `Performance.md` claimed "everything HAF did in an
  average frame"; the 33 timing sites cover the `Update` fan-out, the pose hook and the district path — not the
  other ~36 Harmony hooks, not `OnGUI` (which walks the GPU budget by reflection every repaint while the panel is
  open), not Harmony's own dispatch, and not GC from HAF's allocations. The page states all of that, plus the fact
  that a 5-second **mean** hides hitches, so the meter is read as a budget tool rather than a hitch detector.
  *(The review's fourth item — CI running three of five checks — was already closed earlier the same day when the
  hot-path and catalog guards moved onto the runner.)*

- **TWO EDITOR FIXES FROM THE 08-22 REVIEW (2026-08-22).** *(1) The gun and trail dials were invisible on exactly
  the sources they exist for.* Eight sites in the Vehicle Lab's Deploy/gun/recoil block counted roles from the raw
  `parts` list while every other section used `ActiveParts` and Generate used `fast ? boneParts : parts`. So on a
  rigged source with the fast path on — the Ehrhardt, any `SKM_` rip — marking a bone **Trail** or **Gun** left the
  section reading *"no trails marked"* with every control disabled (Spread, Deploy frames, Gun pivot, Gun raise,
  Recoil, lead-in), while Generate read those same bone roles and shipped the **defaults** (35°, pivot 0.5, recoil
  0) with no way to dial them. Root cause was two copies of one predicate: the UI had
  `useSourceRig && boneParts.Count > 0` inline, Generate had its own `fast`. Both now come from `FastPath` and
  Generate takes `ActiveParts` itself, so the list the UI counts and the list the rigger consumes cannot disagree
  again. *(2) The bake-test report printed PASS when nothing ran.* The verdict read `fail == 0 ? PASS : FAIL`, so
  an all-skipped run wrote *"PASS — 0 passed, 0 failed, 1 skipped"* into the window headline and into
  `Logs/haf_bake_tests_report.txt` — the artifact whose entire job is answering "did the tests pass before this
  release?" — reachable on any machine without Blender. The per-row label already said SKIPPED for a zero-pass
  section; the summary never learned the same rule (mine, from Thursday). It now reads **NOTHING VERIFIED**, and
  the Console line becomes a warning in that case, so a run that checked nothing cannot look like success anywhere.

- **THE GUARD WAS REAL; IT JUST WASN'T ON EVERY DOOR (2026-08-22, review finding — fixed).** Saturday's commit
  closed a data-loss hole: type a resource name that already exists and Bake and Save settings grey out behind a
  red "Not allowed" box. `ModelRegistry.Upsert` is a blind `RemoveAll(name) + Add`, so a write under someone
  else's name deletes them and orphans their baked assets. Three of the Factory's four write paths asked
  `BlockedByRenameClobber` first — **`Make static…` did not**, and its button sat in no disabled scope either, so
  with the warning visibly on screen one click destroyed the colliding entry. Rather than bolt a fourth
  hand-check on (the habit that produced the gap), the guard became the single definition and grew the shape it
  had always missed: a **＜new model＞ typed straight onto an existing name**, which the rename test could never
  see because there is no previous key to compare against — the same hole, one door along. It now runs *before*
  the confirm dialog, because being told a write would destroy another entry beats confirming an action that is
  about to be refused. **And the guard's own comparison exposed a third gap**: it compares `OrdinalIgnoreCase`
  while `Upsert` removed with ordinal `==`, so renaming `Tank` → `tank` read as "writing over itself", then
  failed to remove the old row — two registry entries whose baked assets (`<name>_Skeleton.asset`, …) are the
  *same files* on Windows, each bake silently overwriting the other. `Upsert` now removes case-insensitively;
  verified first that no shipped pack has case-duplicate names, so nothing is merged by the change.

- **THE ONE HOLD THAT COULD STALL AN ATTACK NOW FAILS OPEN (2026-08-22, review finding — fixed).**
  `Hk_BattleHoldFire` can *suppress* a game action, and its bound came from a field read by reflection. The test
  was `ct == null || elapsed < deadline` — and `GetMember` returns null on **any** resolution failure (a rename, a
  moved base class, a throwing getter). A null therefore selected the **hold** branch, un-latched `isReadyToStart`
  and returned false *every frame with no deadline at all*: the ranged attack never starts and the choreography
  action never completes. Every sibling hold in this file fails **open** by explicit policy — "any failure =
  vanilla, never a stuck army" — and `TargetMethod` already refuses to patch when the un-latch field is missing;
  the single input deciding whether this hold was bounded was the exception. An unreadable clock is now treated
  exactly like an expired one: release, plus a one-shot warning naming the likely cause and pointing at the
  bindings report, so an incompatibility is loud instead of a frozen battle. The decision moved into a pure
  `TryElapsedSince(clock, now, out seconds)` — `now` is a parameter rather than `Time.time`, which is what makes
  it testable outside the engine (the first cut called `Time.time` directly and the test host rejected the ECall,
  a useful reminder that "pure" means *no ambient inputs*, not just "no side effects"). Four tests, including a
  non-numeric clock, mutation-drilled: restoring the fail-closed behaviour fails the one named for the regression.
  Mitigating context, unchanged: the path is off by default and `creationTime` is catalogued, so a rename also
  shows up in the bindings report at Awake.

- **THE SESSION FENCE WAS DRAWN BY AN IMPLEMENTATION DETAIL (2026-08-22, review finding — fixed).** The
  `[SessionScoped]` rule policed a field only if its type *happened* to have a public parameterless `Clear()`.
  On net471 that silently excludes `ConcurrentQueue<T>`, `ConcurrentBag<T>`, arrays and `ConditionalWeakTable` —
  by the review's measurement **137 of 549** author-written statics were inside the fence, and the boundary was
  an accident of the BCL rather than a statement about lifetime. It had already cost a real bug:
  **`fireGuidQueue`** is a `ConcurrentQueue` written from the **sim thread**, and the re-arm sweep that clears
  every neighbouring per-entry collection walked straight past it — so a strike enqueued in the last frame of one
  session survived into the next, where unit GUIDs restart from zero, and armed *the wrong unit's* recoil. The
  rule is now "state shaped like session state", with a clearer per shape: `Clear()` as before, queues and bags
  **drained** via `TryDequeue`/`TryTake`, arrays zeroed via `Array.Clear`, and `ConditionalWeakTable` — which
  cannot be emptied in place — forced to declare `[ProcessLived]` or `[SessionScoped(Manual=…)]` instead of
  passing unseen. Widening it immediately flagged **27 undeclared statics**, each now annotated with its real
  lifetime (literal lookup tables, compiled-accessor tables, per-pass scratch, config-derived caches, the binding
  catalog). Scalars stay outside deliberately — a static `bool` can be a constant, a cache or a per-session latch,
  and shape cannot tell them apart — so `UnpolicedStaticCount()` **reports** how many remain, making the fence's
  edge a number in the test output rather than an implied "everything is covered". Four tests, mutation-drilled:
  restoring the old predicate fails the one that pins the shapes. The catalog gate then caught the fix's *own*
  new reflection (`TryDequeue`/`TryTake`), which is the two guards checking each other exactly as intended.

- **THE DROPPED GUARD, AND THE ORACLE THAT SHOULD HAVE CAUGHT IT (2026-08-22, review finding — fixed).** The
  pre-extraction tuning parser read `if (float.TryParse(…, out float sv) && sv > 0f)`. The extraction into
  `PackTuning.Parse` kept everything except **`&& sv > 0f`**, and nothing downstream re-guards it: `Inject.cs`
  multiplies the value as given. A hand-edited `"scale": 0` — a plausible way to write "disable this rule" —
  multiplies a **shared** GPU mesh-table entry by zero, so the unit and anything sharing that mesh index collapse
  to a point and are culled; the recorded probe then becomes the zero vector and every later pass computes
  `0/0 = NaN` and re-applies for the rest of the session. `-1` inverts the mesh through the origin and renders it
  inside-out. Both silent, in a framework whose stated rule is that nothing is silently disarmed. The guard is
  back — written `!(sv > 0f)` so **NaN is rejected too** — and it is no longer silent: it emits a warning naming
  the pack, the key and the value, because restoring the old quiet skip would still leave an author wondering why
  their edit did nothing. No shipped pack is affected (the one live rule is `Biremes ×4.0`). **The real fix is the
  oracle**: `PackTuningLegacyParityTests` keeps the pre-extraction loop verbatim and compares the new parser
  against it over a 19-entry corpus — healthy packs, hand-edit shapes, and the half-saved truncations a live edit
  passes through. That is exactly what `DialConfig` and `PoseMath` each shipped, and each of those oracles caught a
  real divergence; this extraction shipped none, which is why its divergence reached the registry. Mutation-drilled
  by re-introducing the bug: **6 tests fail**, three of them naming the corpus entry (`Zero`, `Neg`, `NegSmall`).

- **THE CATALOG GATE WAS BLIND TO 46 OF ITS OWN SITES — AND ONE OF THEM WAS THE MEMBER THE LAST REVIEW NAMED
  (2026-08-22).** A7's promise is that the catalog covers the code, *proven mechanically*. Its extraction regex
  listed `GetMember`/`SetMember`/`CallMethod`/`FastMember`/`AccessTools.*`/`Traverse.*` — and not `CachedField(`
  or `GF(`, the district axis's own probe, 16 sites. Teaching it that family took the visible surface from 283 to
  311 literals and **failed immediately on 19 real uncatalogued names**. Then a second blind spot: `\([^)]*?"…"`
  cannot cross a `)`, so in `GetMember(GetMember(x, "Inner"), "Outer")` only *Inner* was ever extracted. A narrow
  second pass for that shape (accessor → identifier-call → literal; deliberately unable to wander into a
  neighbouring call) brought it to **329 literals and 13 more missing names**. Among them: **`FacingAngleOffset`**
  — the battle-aim member the 08-21 review explicitly listed as uncatalogued. It had never been added. The only
  occurrence in `GameBinding.cs` was a *comment describing the review that found it*, and because its read is a
  nested call, nothing could contradict that comment. It and `TagAsAbilities` are now real catalog entries on
  `PresentationUnitDefinition` / `SimulationUnitDefinition`, **validated against the game DLLs by bindcheck**
  (132/132 types, 0 missing). The remaining 30 are duck-typed reads over types resolved at runtime
  (`mat.GetType()`, `voBox.GetType()`) which the catalog's member→declaring-type model genuinely cannot express;
  each is site-scoped in the allowlist **with its reason**, diagnostics separated from functional reads, and the
  functional ones' residual silent-degradation risk written down rather than hidden by a gate that could not see
  the site at all. Drilled both new paths: a planted `CachedField(t, "…")` and a planted nested literal are each
  caught and named with file:line; before today both printed OK.

- **A BROKEN REPOINT NOW FAILS INSTEAD OF INFORMING (2026-08-22, review finding — fixed).** `UninjectedReason`
  returned *"its addon loaded but the repoint did not run"* with `mismatch = false`, so the entry landed in
  `Uninjected` — a list the verdict only ever **prints**. That string means the game loaded the unit, our
  `pawnDescription` matched it, and the repoint still didn't happen: a definite pipeline break under a green
  verdict, and the same bug class as the `_DRILL` suffix that shipped in the pack two days earlier — which a
  person caught, not the check. Failing it required fixing the **second half of the same defect** first: the
  reason was computed with a plain substring test while the injector picks the **longest** match, so an entry
  legitimately shadowed by a more specific one (a variant beating the base it extends) got the identical
  accusing line although it is perfectly healthy. The check now asks the injector's own question — it runs
  `LongestMatch` over the real entry list — and the two cases separate cleanly: *shadowed* names the winning
  entry and stays informational, while *"is the most specific match and still did not repoint"* raises
  `mismatch` and **fails** the smoke. The back-compat overload without the entry list keeps the old
  conservative wording and fails nothing. Five tests, mutation-drilled: neutering the flag fails the two named
  for it, and the shadowing test is the one that would have caught a naive fix turning healthy variants into
  false alarms.

- **THE DETECTOR THAT COULD NOT SEE ITS OWN DEATH (2026-08-22, review finding — fixed).** The smoke's live-pawn
  checks — skeleton truth and pose-hook liveness, the ones that prove the engine is actually rendering our models —
  read `knownManagers`, a list written at exactly **one** place in the codebase: inside the pose hook's pawn-added
  path, after two early returns. So the detector was fed by the very hook it certifies. A pose hook that never ran
  at all (patch failed to apply after a game update, its reflection broke, or the master toggle is off) left the
  list empty, examined zero pawns, and **passed** — with the coverage clause *omitted from the summary* rather than
  printed as zero, so the line read clean. It could only ever catch a hook alive enough to register a manager but
  no longer matching one entry. The fix gives it an **independent oracle**: `CountLiveArmies()` reads the live army
  count straight from the presentation entity factory, a surface no HAF hook writes. Zero managers while armies are
  live and entries are injected is now a **FAIL** that names the consequence ("every per-frame offset — pose,
  muzzle, elevation, turn ease — is silently dead"), because the pawn-added path must have run. The benign shapes
  are separated and stated rather than hidden: no armies at all, or managers registered but no slot carrying one of
  our descriptor ids, each produce a NOTE and a printed `0 live pawn(s) examined [N pawn manager(s), M army(ies)
  live]`. An unreadable oracle returns -1 and can never masquerade as a confident zero. Five tests
  (`SmokeVerdictTests`), mutation-drilled: neutering the rule fails the one named for it.

- **THE SUITE STOPPED BAKING THE SAME MODELS TWICE — 6.7 → 4.7 min, MEASURED (2026-08-22).** "Can't we parallelise
  it?" The honest answer was no: the bake path is 71 Unity API calls against 11 subprocess calls, and
  `AssetDatabase` is main-thread-only, so concurrent bakes are not on the table. But the run was doing the same
  work twice. With Everything selected, the whole-catalog row and the converted-rigs row each baked every
  `animated + convertRig` model — **12 of the run's 32 heavy bakes, and conversion bakes are the slowest kind**.
  The conversion row now also runs the catalog row's asset check on the bake it was already doing, so the catalog
  row hands those models over; same assertion, same outputs, one bake earlier, and the handed-over models are
  named in the report. The hand-over is conditional on both rows being in the same run — the catalog row alone
  still bakes everything, exactly as its title promises. **Verified in-game-adjacent (the user's own run): 6.7 min
  → 4.7 min, 43 passed / 0 failed / 2 skipped.** The pass count falls from 55 because twelve bakes are no longer
  double-counted, not because anything stopped being checked. Every row now also times itself, so the report
  finally answers "which row costs the time?" — converted rigs 1.5 min, whole catalog 1.3, golden snapshot 1.0,
  Blender+animation 0.5, synthetic cubes 0.3, control rig 0.1. Two measured negatives worth keeping: Blender's
  ~2 s process start is irreducible by `--factory-startup` / `--disable-autoexec` (tested, no gain), and the
  remaining big rows are exactly the ones the main thread pins.

- **THE GATE THAT PASSED ON WHAT IT GUARDS (2026-08-22, review finding — fixed).** `check-hot-path.sh` forbids
  SPIKE/EXPERIMENTAL labels inside `Plugin.Update()`, and the CHANGELOG claimed "the label can't outlive the
  experiment again without failing a push". It greps **case-sensitively**. Three calls in the shipped Update body
  carried lowercase `(spike)` — `PollTurnEase`, `PollTerrainHug` and `BattleTurn.Poll`, the last running for
  *every* unit — and the gate printed OK and exited 0 on all three. A guard reporting green on the very method it
  guards is the failure this project calls its worst, so the fix came with its own drill. Adding `-i` immediately
  produced a **false positive** on the line citing `docs/Wonder-Spike.md` — a doc link, not a label — so the match
  now requires the word to stand alone: ignored when glued to an identifier or filename (`Wonder-Spike`,
  `docs/Spike`, `de-spiked`, `…Spike.md`), still fired by every label form actually used (`(spike)`, `SPIKE:`,
  `EXPERIMENTAL (opt-in, …)`). Verified in both directions: it named exactly the three real labels, and after they
  were cleared it caught a freshly planted one. **The three were then PROMOTED, not deleted** — each is a
  documented, shipped feature with a live dial file, a `FrameCost` bucket and doc pages
  (`haf_turnease` / `haf_hugterrain` / `haf_battleturn`, peers of the untagged `haf_rotortrim` one line above);
  the labels were simply stale. And the two source-only guards — hot path and catalog surface — **moved into CI**
  beside the docs guard, for the reason that promotion was made in the first place: a pre-push hook is per-clone
  config, and `--no-verify` or a web edit walks straight past it.

- **THE SECOND SHOT (2026-08-22, review critical — fixed).** A critical review of the 109 commits since the
  08-21 pass found the turn-before-firing feature defeated on its *second* use. `TurnHoldForStrike` reuses an
  armed hold so that one strike's three prefixes (visuals + both schedules) share a single clock — the fix
  that stopped the bang desyncing from the recoil. But the marker it tested for "already armed" is the aim
  override, which **outlives its strike by design**: `SetAimOverride` writes a 120 s `until` because the same
  record doubles as the facing long-stop that keeps a unit pointed at what it shot. Existence was not
  pendency. So a second bombard from the same tile within two minutes — a siege, counter-battery, any
  consecutive turn — hit the early return, got `hold = 0` off a long-expired release time, and never reached
  the fall-through that arms a new bearing. Every consumer then agreed on the *previous* target's yaw: the
  attack pose fired at once, the recoil released at once, the elevation ramp had long since finished. The gun
  shot without turning, which is the exact symptom the whole 20-commit arc exists to eliminate. The drills
  never saw it because they fired **one shot**. The decision is now a pure predicate, `ArmedHoldPending`
  (`overrideFound && releaseAt > now`), with the reasoning at the call site and five tests in
  `Tests/StrikeHoldTests.cs` — mutation-drilled: reverting to the old test fails three of them, including the
  named regression. That closes the gap the review flagged in this subsystem specifically — it was the one
  place the project's own "extract the decision, test it" rule had never been applied, so a single in-game
  drill was its only oracle. **Provenance — nobody wrote this bug; two correct commits made it together.** The
  early return landed 2026-08-05 (`963042d`, the shared-clock fix) when the override's lifetime was **8–10 s**:
  at that lifetime "an override exists near this pawn" really was a sound proxy for "this strike is armed",
  because a hold is at most 3.5 s and the record expired seconds later. Twenty-one hours later `3ceb089` raised
  the lifetime to 120 s so facing would persist "until the game changes intent" instead of springing back on a
  timer — correct on its own terms, and it silently invalidated the proxy in the other file. Nothing in that
  diff touched the early return, because nothing had to: it still compiled, still passed, still read correctly.
  The bug was 16 days old and survived the 08-21 review; it is only visible if you ask what the *lifetime means*
  rather than what either commit does.

- **`ModelEntry`'S THREAD DISCIPLINE IS DECLARED, NOT MEMORISED (2026-08-22).** A review asked to reopen the A2
  god-object split, citing the two 08-21 data races as the "proven bug from the shape" that Decisions.md requires.
  **Neither race was in `ModelEntry`** — one was the reflection-cache *statics*, the other DistrictInject's collections
  — so the trigger wasn't met, and the quoted cost was off too (the four locked fields have **53** call sites between
  them, not ~200). But the underlying complaint was fair, and checking it found something worse than the review
  claimed: of `ModelEntry`'s **23 mutable collections, only 6 stated any thread discipline at all**; the other
  seventeen said nothing, on an object reachable from a simulation thread, guarded by exactly the kind of comment
  Architecture.md §2 already records as "a claim, not a guard" (both 08-21 races hid behind one).
  So: `Patches/ThreadDiscipline.cs` — every mutable field on `ModelEntry` declares `[MainThread("owner")]`,
  `[Locked("why")]` or `[Concurrent("why")]`, and `ModelEntryThreadTests` fails the build on an undeclared one.
  `[Concurrent]` is **machine-checked** against the field's real type (and the converse: a concurrent-typed field
  can't be filed as plain main-thread state), the four Architecture §2 names are pinned so a silent demotion fails,
  and a test asserts the inherited `Haf.Schema` half contributes no mutable collection — so "config is immutable" is
  true by construction, not by habit. Triage: **19 main-thread, 4 locked, 1 concurrent** (`fireGuidQueue`, the only
  `ModelEntry` field the off-thread hooks touch). Fault-injected both ways: an undeclared new field and a false
  `[Concurrent]` claim each fail by name. Architecture.md §2 now states the rule instead of listing four names; the
  split stays declined, on the record, with the reasons.

- **THE HOT PATH NO LONGER CALLS ITSELF A SPIKE (2026-08-22).** A review counted 52 `SPIKE`/`EXPERIMENTAL` markers and
  named five on the per-frame path: `PollWonderRows`, `PollDistrictMainRows`, `PollRepoDump` / `ProbeAxisGrowth`,
  `TickDistrictMeshSwap`. Checked, and the split matters: **32 of the 52 are in `Plugin.cs` as config-key
  documentation** — a description that warns a player "EXPERIMENTAL: this footprint mask is a work in progress" is
  honest labelling, not shipped-spike code — and one of the rest is a *war story* about a rendering artifact literally
  named "the spike plague". But the five call sites were real, and the principle is right: **a shipped plugin
  shouldn't run code its own comments call a spike.** What was actually true of each:
  - `PollWonderRows` — **promoted**. It is how a custom Artificial Wonder renders at all (the Oracle); config-gated
    and latched once every cell is filled. Label dropped, cost owned, `[District] WonderNativeRows` description
    rewritten (it no longer says SPIKE to the player).
  - `PollDistrictMainRows` — **promoted** to what it is: the shared-cell district path, the documented alternative to
    `DistrictSelectorTile`. Config-gated (blank = off), then 1-in-30 frames.
  - `PollRepoDump` / `ProbeAxisGrowth` — **already correct**, now said out loud: `[Debug]`-gated *and* one-shot
    latched, so they cost two bool reads a frame with the default config.
  - `TickDistrictMeshSwap` — **promoted**: it is the district axis's own per-frame driver (isolate path), shipped and
    documented in District-Visuals.md, no-op with no district entries.
  - `UseDeepClone` — **deleted**. A parked hack behind an always-false flag, plus the 45-line helper only that dead
    branch called: 46 lines of code the plugin shipped and never ran.
  - The **cost** half of the finding is history: the 1,350 µs/frame `WonderRows` was fixed in the 08-21 perf pass.
    Measured now, every one of these buckets sits below the FrameCost top-six cutoff (<35 µs on a 19-model save).
  - **`tools/check-hot-path.sh`** (new, in the push gate, fault-injected): `Plugin.Update()` may contain no `SPIKE`
    at all, and `EXPERIMENTAL` only when the same line names its gate (`EXPERIMENTAL (opt-in, [Props] …)`). The label
    can't outlive the experiment again without failing a push.

- **A7 — THE CATALOG'S GREEN LIGHT NOW MEANS WHAT IT SAYS (2026-08-21).** A review made a measurable claim: `bindcheck`
  can only validate what is *catalogued*, so `95/95 clean` is a statement about the catalog, not about the binding
  surface — and ~55 game-shaped member names were read by name and absent from it. Reproduced mechanically and it was
  **worse: 84**, including four the reviewer named by hand, each behind a silent catch on a functional path —
  `FacingAngleOffset` (battle aim), `IdleAudioEvent`, `CurrentTechnologicalEraIndex`, `BonesCount`. The A6 entry's
  "every non-diagnostic by-name site" was a hand sweep; it is corrected in place above.
  - **`tools/check-catalog.sh`** (new, in the push gate): extracts every string literal passed to a by-name reflection
    accessor, subtracts the catalog, subtracts an allowlist where **every entry carries its reason** (Unity/BCL names;
    four *tolerant probes* that already try several names and cope with all absent), and fails on the rest. Pure source
    analysis — no game needed. Fault-injected both ways on the day it was written: dropping `BonesCount` from the
    catalog and adding a new uncatalogued site were each caught by name, and the baseline returned green.
  - **The catalog grew 95 → 130 types (~330 members)**: the GPU descriptor/fragment/animation entry structs, the
    Fx one-mesh + vertex records, the ground-material chain, the atlas entry/element structs, the database matrices,
    the audio GUID and event-handle boxes, the simulation battle types. `typeprobe` gained **`--exact <name>…`** (which
    types declare this member, one pass over the DLLs) — the tool that made attribution evidence-based instead of
    name-guessing.
  - **bindcheck adjudicated, and caught one of mine**: `WriteContent` attributed to `ContentLayer.vertexBuffer`, whose
    *declared* type is the abstract base — the member lives on the generic subclass, and `Pos` on the Bones-format
    vertex struct the resize path is guarded to touch. Both re-bound to their real types. Final: **`130/130 types |
    0 member(s) missing`**, and `catalog surface: OK — all 275 by-name literal(s) catalogued or allowlisted`.

- **SMOKE TEST, LOAD TIER — automatic at the end of the loading screen (2026-08-21).** User: "move part of these
  tests to the end of the loading screen — as long as the game is not loaded yet, I'm fine with performing tests."
  The seam is `Amplitude.Mercury.LoadingScreen.VisibilityChanged` (a static `Action<bool>` the game's own cursor,
  windows and analytics managers subscribe to; found with the new `typeprobe --find <substring>` mode, no launch);
  `false` = the screen just hid. HAF subscribes at Awake (no Harmony patch, catalogued so bindcheck guards it) and runs
  the **load tier** on the next Update: bindings, registry, roles, assets, sounds, files, GPU budget, district tiles,
  seams — everything that needs only the loaded world, a few ms once. The **full tier** (the F8 button) adds the
  live-pawn checks, which need pawns and a few hook frames. Verdicts are tagged `[load]` / `[full]` in the log, the
  F8 panel and `haf_smoke_report.txt`; `SmokeOnLoad=false` keeps it button-only. Skipped when no registry session
  is registered (a return to the main menu also hides a loading screen).

- **SMOKE TEST READS THE ENGINE, NOT JUST THE REGISTRY (2026-08-21).** A structural review called the verification
  pyramid inverted — 445 tests over ~3k lines of pure logic, a person's eyes over the ~18k that inject. The proposed
  fix (a fake-object seam under the reflection accessors) was declined: reflection is not funnelled (~1,450 sites
  across `GetMember`/`AccessTools`/`GetType`), and a fake would encode the same assumptions about the game every
  drill-caught bug this week disproved. The user's direction instead — *on demand, no per-frame cost, better smoke
  tests* — became three live checks, each for a bug class a drill caught by eye: (1) **skeleton truth** — every live
  pawn slot carrying one of our descriptor ids must sit on OUR skeleton (the tank-destroyer-shows-donor class);
  (2) **pose-hook liveness** — an entry with live pawns the hook hasn't touched in 5 s is a FAIL ("models just
  stopped animating"); (3) **sub-pawn walk coverage** — the walk is re-audited against a full scene scan at smoke
  time (zeppelins / hovercraft / drones were missed this week by a walk that had self-verified before they spawned).
  The classifier is pure (`GatherLivePawnFacts`, 5 tests); the runtime collects slots with the sweep's own loop.
  `ModelEntry.lastPoseHookAt` stamps the hook; the PASS line shows `N live pawn(s) on our skeletons … [pose hook
  fresh], sub-pawn walk W/S`. First in-game run FAILed on the stealth corvette — a RETEXTURE-ONLY entry with no
  skeleton of its own, which the pose hook never matches by design; both checks now gate on an authored skeleton,
  the same lesson the asset check learned on its first run. Drilled: PASS, 19 live pawns across 6 entries, walk 53/45.

- **`disabled` HONOURED ON THE DECLARED-OVERRIDE PATH + the fourth readback site hardened (2026-08-21).** Two review
  findings, both verified. (1) The `e.disabled` check sat on the no-prior-owner branch of the model merge only, so a
  pack whose *declared override* was `disabled: true` still replaced the owner — the debug switch died in exactly
  the case a modder uses it (testing an override against the original). The merge is now the pure `MergeModels`
  (`MergeModelsTests`, 4 cases): a disabled entry never enters the build on any path, and a disabled declared
  override leaves the owner in place with a `DISABLED:` note in the load report. (2) `CropAtlasTile` (the
  `haf_ground_colors.json` readback) restored `RenderTexture.active` and released its temp RT on the success line
  only — a throw in Blit / ReadPixels / Apply would leave the active target pointing at our RT (corrupting the next
  draw) and leak the RT + `Texture2D`. Now `try/finally`, like the three sites the 08-21 sweep had already hardened.

- **SMOKE INJECTION ERRORS: A PER-SESSION LEDGER OF NAMED SITES, NOT A FRAME COUNTER (2026-08-21).** Review finding,
  verified: `InjectionErrors` was an `int` bumped in the per-pawn-per-frame pose hook and never reset, so one throwing
  model turned the smoke's second hard-FAIL signal into a five-digit count, and a transient session-1 error FAILed the
  smoke for the rest of the process — including after a clean reload. Now `NoteInjectionError(site)` adds to a
  `HashSet` of sites (`register`, `repoint`, `fragments`, `pose:<model>`), counted once each; `RearmModelRegistration`
  clears it (under the ledger lock) with the one-shot log flag, so a recurring error re-logs once per SESSION and a
  clean reload gets a clean verdict. The verdict names the sites: `FAIL (1 injection error(s) at pose:TankDestroyers)`.
  Judgment call, recorded: the session-2 smoke forgets a session-1 error — the smoke answers "is HAF working *now*";
  the log keeps the history. Test: 500 frames of one throwing model = 1 error, named.

- **SESSION-SCOPED STATE IS DECLARED, NOT REMEMBERED (2026-08-21).** An external structural critique put it exactly:
  findings like "every descId map gets cleared on re-arm" are rules that exist only in a human's head and a comment,
  across 16 partial files sharing ~150 static collections. Now `Patches/SessionState.cs` gives each one a declared
  lifetime — `[SessionScoped]` (the registry clears it on `Reset(Model|District)`), `[SessionScoped(Manual = "site")]`,
  or `[ProcessLived("why")]` — and `Tests/SessionStateTests.cs` reflects over the assembly and fails on any bare static
  collection. `RearmModelRegistration` / `ResetDistrictSessionState` call the registry instead of ~30 hand `.Clear()`s.
  The first run of the rule found **9 fields the grep-based sweep had missed** and, in triage, **two real leaks**: the
  descId-keyed `sizeFormApplied` / `sizeFormUnitName` had never been cleared (a new session reuses descriptor ids, so
  the formation-by-size swap could silently skip), plus the turn / hug / aim state lists and `freezeLogSkels`,
  `sweepLast`, `pawnLiveLast` (Time.time-stamped; the clock resets per session). Triage: 125 attributed fields.
- **CONFIG `[Debug]` SECTION (2026-08-21).** The `.cfg` a stranger opens had 43 keys on one surface, several labelled
  TEMP / CATERPILLAR investigation / superseded. `DumpPawnRig`, `DistrictDebug`, `DistrictAffinityOverride`,
  `DistrictEvolverGuid` and `AssetNameFilter` moved to a `[Debug]` section (a moved key returns at its default in an
  existing `.cfg` — deliberate, these should be off in play); `TargetMod` and `StateProbePose0Move` — bound, never
  read — deleted. `WonderNativeRows` stayed in `[District]`: "SPIKE" in its label, but it is the live wonder cell fill.

- **PACK TUNING TABLES NOW FOLLOW PACK RESOLUTION (2026-08-21).** An external review agent found — and a read of
  `LoadRegistry` confirmed — that `unitScales`, `eraGrid` and `formationThresholds` were regex-scraped in three loops
  over the raw *discovery* file list, while the models merged over the *resolved* pack list. So a pack that resolution
  had skipped (duplicate `modId`, unmet `dependsOn`) still resized every matching unit; "later packs win" meant later by
  filename, not the player's mod order; and two packs' `unitScales` on one unit composed silently (×0.6 × ×0.6) under a
  framework whose rule is "no silent overrides". Fix: the three loops became one pure `PackTuning.Parse` over the
  resolved `(modId, text)` pairs — the `Pack` now keeps its raw text — that also emits a NOTE per cross-pack interaction
  (shared `unitScales` match with the composed factor; an `eraGrid` row or the `formationThresholds` table taken over by
  a later pack). Notes reach `haf_load_report.txt` as `TUNING:` lines and the log as `[Resize] cross-pack:` warnings.
  Policy in Multi-Mod.md §How packs merge (9); 6 tests in `PackTuningTests` incl. the alphabetical-vs-mod-order case.

- **PER-FRAME COST: MEASURED, THEN CUT 5.7 ms → ~0.6-0.8 ms (16.7% → ~2% of a 30 fps frame) (2026-08-21).** The user asked
  what the day's changes had cost; the answer was an estimate ("under 1%"). `Patches/FrameCost.cs` replaced the
  estimate with a number: every per-frame entry point — the `Plugin.Update` fan-out, bucket by bucket, and the
  per-pawn pose hook (vanilla vs OUR pawns) — timed with `Stopwatch`, averaged over 5 s, shown in the F8 panel and
  logged once a minute as `[FrameCost]`. **The first run read 5,662 µs/frame — 15× the estimate** — and the buckets
  named the causes, none of them the day's changes. Six drilled rounds, each aimed at a measured bucket:
  (1) **two independent full-scene `FindObjectsOfType` scans** (engine audio every 2 s, sub-pawn repair every 3 s;
  ~60-100 ms stalls, ~1.7 ms/frame averaged) → ONE shared source, `UniversalInject.SubPawnScan.cs`: a targeted walk
  of the presentation tree (armies, squadrons, **air formations** — where a squadron's pawns actually live, found with
  the new headless `tools/typeprobe` — battle units) matched by the scan's own criterion and **self-verified** against
  the scene scan once per session (the log names any miss, and the scan stays in charge); (2) the scoped-district
  bind retrying its full leaf walk EVERY frame until the donor layer existed — 42 ms/frame for the first 5 s of every
  load → twice a second; (3) `WonderRows` running an uncached `AccessTools.TypeByName` assembly walk every 30 frames
  forever (1.35 ms/frame) → resolved once + a done-latch, and a scoped wonder latches immediately; (4) the **pose hook
  at 25-57 µs per OUR pawn**: ~60 reflection get/sets on the boxed `PawnEntry` per pawn per frame → `FastMember.cs`
  (compiled `DynamicMethod` field/property accessors with nested struct paths, null = "use reflection") behind
  `PawnFast` (ids, translation, rotation, scale, the nine poses, the four aim slots; each with its own fallback, core
  set gated by `Ready`). The first deploy stayed on reflection because `HideFactor` is a packed PROPERTY — caught by
  the log line, confirmed by `typeprobe`, fixed with property-leaf support; (5) the donor-clip branch (helicopters):
  **two `Physics.RaycastAll` per pawn per frame** for the cliff pre-climb → sampled every 15 frames and held (eased
  anyway); rotor-trim re-resolving every bone name by reflection per line per pawn per frame → resolved once per dial
  edit; the terrain-hug district map's 3-second scene scan → dirty-driven from the district hook (30 s safety net);
  (6) the rest: unit→entry cached per `PresentationUnit` (anim sampler), adaptive respawn-poll cadence, texture tick
  at 1/5, district name cache, flatten poll at 1/10. **Measured at each step, not inferred**: our pawns 57 → ~5 µs.
  **Final drill:** `[SubPawnScan] walk verified against the scene scan: 52 sub-pawn(s), none missed — walk in charge`,
  `[PawnFast] compiled accessors ready`, `[FrameCost] HAF 780 µs/frame (2.3% @ 30 fps)` (565 in a quiet window),
  helicopters hugging terrain, drones / abominations / biremes / the Jagdpanzer all rendering, smoke PASS, 0 errors.
  Unchanged and documented: `SelectorTile` ~0.2 ms (diffuse, 0.6%), and `DistrictDebug=true` in the config costs
  ~40 ms/frame for the first 5 s of every load (the repository dump) — a debug setting, off for play.
  The 30 fps cap matters for reading the numbers: µs/frame is absolute, the percentage is against a 33 ms frame, and
  frame-count throttles run half as often as they would at 60 fps.

- **THE DAY'S ONLY REGRESSION WAS WEEKS OLD: TankDestroyers rendered as its donor (2026-08-21).** Noticed by the user
  mid-drill. Cause: the pack's `pawnDescription` read `Era6_Common_TankDestroyers_01_DRILL` — a drill leftover
  committed to the ENCReload source (d02b00f) — and the runtime matches `addon.IndexOf(pawnDescription)`, so the
  real addon never matched and the smoke said *"no unit on the map this session"* every time, while the unit was on
  screen as a vanilla MediumTank. Fixed at the source (ENCReload 0a8787b) and in the deployed pack; the Jagdpanzer is
  back. So the class can't hide again: the **validator** warns on a `pawnDescription` that doesn't end in `_NN`
  (every game pawn definition does — checkable with no game), and the **smoke**, given the unit-definition names the
  addon hook saw, now says *"matches NOTHING the game loaded — it loaded 'X', which yours only extends (stray suffix
  '_DRILL'?)"* and **FAILS** — the harness had that list all along. Suite 410 → 425.
  Open question recorded, not fixed: the walk showed the hovercraft's and drones' UNIT-definition names do not
  contain their pawnDescription, so `FindEntryForUnitDefinition` (fire-on-attack, engine audio, the anim sampler)
  may be skipping those units too — the next drill's question.

- **THE NINE CLIP ROLES BECOME ONE TABLE — god-class cut A, reversing one slice of a recorded decision
  (2026-08-21).** `ModelEntry` carried each animation role as its own hand-expanded field family — `mca/mcb/mcc/mcd`
  + `moveClipColl` + `moveAnimId` + `moveDur`, ×9 ≈ 63 fields — and every "all roles" site was a hand-written list
  of nine that had to be edited in lockstep: the collection load, the id resolve, the session re-arm, the preflight,
  the smoke test's dead-role check, `AnyStateRole`. Two shipped bugs came from exactly that shape (`AnyStateRole`
  gating on `moveAnimId` alone — critical-review #8; the smoke wiring's dropped `alc` component — why a 36-int
  reflection test existed). Now **`ClipRoles.cs`**: a `ClipRole` enum, a `ClipBinding` (guid, collection, animId,
  duration) per role, `ModelEntry.Roles[9]`, and every one of those six sites is a **loop** — a tenth role is one enum
  value plus its name/tag/key. The named accessors (`e.attackAnimId`, `e.idleDur` …) stay as properties *into* the
  table, so ~200 per-role call sites and the per-frame pose hook are byte-for-byte unchanged. **The pack contract is
  untouched:** the discovery on the way in was that the 36 ints were never the contract — the JSON `clip*` arrays
  are, and both parse paths keep their literal keys (the cross-repo parity gate greps them; it still passes). Gone:
  36 guid ints, 27 runtime fields, `ResolveAnimId` (folded into the loop), one regex-fallback initializer of nine
  40-column lines. Tests: the 36-int reflection theory became a table-driven one (every component of every role arms
  its own check, under its table name) plus `ClipRolesTests` — order, distinct names/tags/keys, fresh table per entry,
  accessors-are-the-table, `AnyStateRole` true for each state role alone and false for primary alone, and **each
  `clip*` key landing on its role on BOTH parse paths** — the test the reflection guard was standing in for. Suite
  390 → 410. [Decisions](docs/Decisions.md) records the reversal and its evidence; the rule now reads: reopen a
  `ModelEntry` slice only with a proven bug from the shape it removes.
  **Drilled:** the howitzer's full state chain (idle-override → pre-move → move → after → recoil on bombard) and a
  creature's idle cue played; every role tag still injects under its own name (`<primary>` 14, `:move` 11, `:attack`
  5, `:idle` 5, `:after` 2, `:premove` 2, `:combat` 1); smoke `verified 35 clip role(s)` — the same count as before
  the table — 0 dead roles, 0 errors.

- **THE DISTRICT AXIS IS ITS OWN CLASS — `DistrictInject`, out of the `UniversalInject` god class (2026-08-21).**
  The review's architecture finding, applied where it pays: `UniversalInject` was one static partial class across 14
  files and ~12,100 lines in which every partial could read and write every other partial's statics — exactly how the
  district session reset came to `Clear()` thirteen collections from a `Sandbox.Load` hook in another file. The
  largest partial (`Districts.cs`, 2,220 lines) and its scoped-visual half (`RepoDump.cs`, 1,647) are now
  **`DistrictInject.cs` + `DistrictInject.Scoped.cs`**, a separate class with an `internal` surface of ~57 members
  (hook entry points, the reset, the smoke test's three reads) and ~300 statics nothing outside can touch. Measured
  before cutting: the district code's only dependencies on the rest of the plugin were the reflection seam
  (`GetMember`/`SetMember`/`BF`), asset loading (`LoadAmpliAsset`/`ParseGuid4`) and `AdjustSkin` — five members made
  `internal` and imported via `using static UniversalInject`; nothing else crossed. What was in `Districts.cs` but
  *isn't* district — pawn props, projectiles, the GPU mesh budget, the atlas dump (355 lines) — stays in
  `UniversalInject` as `UniversalInject.PropsBudget.cs`. Compiled clean on the first pass, 390/390, no behaviour
  change by construction. Also removed on the way: `RearmModelRegistration` called `ResetDistrictSessionState`
  **twice** per re-arm (the log's paired reset lines) — once now, at the canonical call. The standing decision against
  a big-bang `ModelEntry` split ([Decisions](docs/Decisions.md)) stands; this is the bounded cut with a proven bug
  behind it. `UniversalInject` is still ~8,500 lines — smaller, not small.
  **Drilled:** Oracle save loaded first, then the reactor save in the same process — both scoped districts bound and
  textured in their sessions (`DistrictMain … bound 1 building element(s) across 1 tile(s)` for each), the reset
  logged as a **single** line per seam where the morning log showed pairs, always before the first district hook,
  `freed 1 runtime clone(s) from the previous session`, 0 errors, smoke `[1 tile(s) live, 1 scoped, 1/1 textured]`.

- **`docs/Architecture.md` — the invariants, in one place (2026-08-21).** The critical review scored
  *maintainability by anyone else* lowest of every axis, and the reason was specific: the rules the runtime depends on
  — which state is main-thread-only, the publish-once/snapshot discipline on `entries`, the three per-session re-arm
  seams and their order, `texOwned`, the two district ledgers, derived-not-guessed reflection — all existed, as
  comments scattered across six files, findable only by breaking something. Collected into one page: nine sections,
  each rule paired with the failure it was learned from (so it is falsifiable, not folklore) and a test for what
  belongs there (*hard to trace back, and nothing automated catches it*). Indexed under Internals in
  [docs/README.md](docs/README.md) and in `llms.txt`. Transcription, not engineering — which is why it was the cheapest
  point left on the board.

- **THE BINDING CATALOG IS CLOSED — 63 → 91 game types, and the headless checker learns to read its own derived
  entries (2026-08-21).** The review measured the reflection-drift net at ~76 of 88 bound member names and called it
  the cheapest robustness gain left. By receiver it was worse: ~20 game types HAF reaches *structurally* —
  `FragmentEntry`, `SkinnedMeshInfo`, `FxMeshContent`, the district level-build channel chain,
  `PresentationUnitDefinition` and the formation dummy structs, `ArmyInfo`, the Sandbox→empire→science era chain —
  had **no accessor at all**, so a rename in any of them broke a feature with nothing in `haf_bindings_report.txt`.
  A6 adds 28 accessors (all but three **derived** along the exact path the code walks — the A5 rule, no name
  guesses), 28 Deps, and members on 14 existing ones: every Harmony hook *target* (`InitializeCommon`,
  `StartPairMeleeAttack`, `TriggerDeath`, `StartEvent`, `DoStart`, `InstantiatePawn/s`), the battle hold-fire reads,
  the formation builder's fields, the skeleton/fragment/vertex-buffer surface the scaled-clone and hand-prop paths
  rewrite, the scoped-district internals, the Resize Lab's era anchor, and — found last, by a receiver-aware sweep —
  `PawnDefinitionId` off the addon (the descriptor seed that arms the wrong-skeleton net, six sites) and the
  sub-pawn's cached `pawnEntry` (the ghost-rotor source fix). Now **91 types, ~250 members**; what stays outside is
  listed in the catalog itself (the `DistrictDebug`-gated RepoDump dumps, Prober's database lookup, two reads that
  live on runtime subclasses the declared type can't see).
  > **CORRECTION (2026-08-21, same day):** this entry also claimed "every non-diagnostic by-name site". **It was
  > wrong** — a review extracted every member-name literal at a reflection call site and found **~80 not in the
  > catalog**, several on functional paths behind silent catches (`FacingAngleOffset`, `IdleAudioEvent`,
  > `CurrentTechnologicalEraIndex`, `BonesCount`). A6 was a *hand* sweep, so the claim was true of nobody's code for
  > long. Closed properly by A7 below, which adds the members **and the gate that proves the claim**.
  **The finding on the way in:** `tools/bindcheck` — the headless "validates the ENTIRE catalog" tool from 08-16 —
  had never understood `CachedDerived`. It fell back to a bare-name lookup, which happened to work for 5 of the 12
  A5 struct types and reported the other 7 as `[MISSING TYPE]` on a clean build; nobody had run it since the struct
  batch landed. It now evaluates `ElementType` / `FieldOrPropType` / `MethodParamType` chains over the metadata-only
  types, and it earned its keep immediately: it caught **five mis-attributions of mine** before any launch —
  `importAngles` on `FxEvolverMaterial` (it's on `FxMesh`), `allMeshNames` (exists on no assembly — a null-tolerant
  dead read), and three members that live on **runtime subclasses** the declared field type can't see (`WriteContent`,
  `AddNullAtlasInfo`, the descriptor's `materialDataHasChanged` — re-homed on the concrete
  `FxEvolverDescriptorLevelBuildElement`). Headless verdict: `91/91 types | 0 member(s) missing`. Suite 390/390.
  **Drilled live the same day:** `haf_bindings_report.txt` → `game=1.30 verified=1.30 resolved=91/91 type(s)
  missing_types=0 missing_members=0`, log `[GameBinding] OK — 91 game type(s) + their members all resolved` — so all
  37 derived chains also resolve at `Awake`, the one thing the headless check cannot prove. Smoke PASS, bindings ok.

- **THE SMOKE TEST JUDGES WHAT A DISTRICT *SHOWS*, NOT JUST THAT IT BOUND — and it counts both render paths
  (2026-08-21).** Two defects in the harness's own honesty, found by reading the log next to the F8 line. (1) The
  district "tiles live" count read only the ISOLATE ledger (`DistrictModel.tiles`); the SCOPED path (the reactor,
  data-authored selector) keeps its tiles in `ScopedState.refreshPlbcs`, so the smoke printed *"districts authored
  but 0 tiles live — district path UNTESTED"* in the same session the log said `bound 1 building element(s) across
  1 tile(s)` — the vacuous-coverage note was itself dishonest. The caller now hands the pure `GatherDistrictFacts`
  whichever ledger owns the district (`TryGetValue`, never `ScopedFor` — the smoke must not *create* state), and the
  line reads `[1 tile(s) live, 1 scoped]`. (2) A live tile proves the **mesh** bound, nothing about whether OUR
  albedo landed on it — and both apply paths, after 3 exceptions, **give up by latching `texApplied=true`** so the
  poll stops, which makes `texApplied` alone read as success on a district rendering untextured. New
  `DistrictTexState` (lifted off either ledger) is judged **`texErrors` first**: gave-up → **FAIL**, named, pointing
  at the `[DistrictTex]`/`[DistrictTile]` log tag; applied → `1/1 textured`; pending → a NOTE (≥300 polls: "asset not
  resolved"; fresh: "re-run in a few seconds"); no atlas or no live tile → not judged. Seven tests, including the
  latch trap (`Applied=true, Errors=3` must FAIL) and the off-screen case (a stale error count on 0 live tiles must
  not). **Drilled:** reactor on screen, line 84606 `2 district(s) [1 tile(s) live, 1 scoped, 1/1 textured]`, 0
  errors, 0 give-ups. Suite 383 → 390.

- **TWO DATA RACES ON "THREAD-SAFE" PATHS — the reflection cache and the district reset (2026-08-21).** A critical
  review asked a question this codebase had never asked of itself: not *"does this touch the Unity API off the main
  thread?"* (guarded everywhere, correctly) but *"does this touch shared heap off the main thread?"* Two holes, one
  blind spot. (1) `memberCache`/`fieldCache` in `UniversalInject.Reflection.cs` were plain `Dictionary`s annotated
  *"Main-thread only"* — yet the sim-thread hooks read through `GetMember` too (`FireProbe.Member` on
  `ArtilleryStrikeStarted`, `OnBattleStarted`'s contender walk, `FacingPersist.OnSave/OnLoad`), and the members they
  touch (`StrikerUnit`, `AttackerGroup`, `Contenders`, `StorageContainerInfo.Name`) are touched by **no** main-thread
  path — so their first use is a guaranteed *insert* racing the per-pawn-per-frame reads. A `Dictionary` resized under
  a concurrent reader corrupts its bucket chain: `FindEntry` spins forever — a hard freeze, no exception, no log line,
  invisible to every one of HAF's loud-failure mechanisms. Now `ConcurrentDictionary` + `GetOrAdd` with static
  factories (same null-caching, lock-free reads, no closure per miss). (2) `RequestSaveLoadRearm` ran
  `ResetDistrictSessionState` **inline on the `Sandbox.Load` hook's thread**, justified in three separate comments as
  *"pure reference-nulling (thread-safe)"*. It `Clear()`s ~13 collections the main thread's per-frame polls read and
  write (`trackedDistricts`, `loadedSelectorByKey`, `scopedStates`, the wonder-template caches, every district's
  tiles/leaves/boundSlots) — one corruption window per save-load. It could not simply move to `Update`: the reset must
  beat the district presentation hooks during the rebuild or they bind onto corpse leaves (the Oracle incident). So
  `Sandbox.Load` now only **flags** it (`volatile districtResetPending`) and `ConsumePendingDistrictReset` runs it on
  the main thread from the top of `ConsumePendingReloadRearm` **and the entry of every district Harmony handler** —
  the first district to build in the new world performs the reset itself, before binding. Idempotent; one volatile
  read per repeat. **Drilled:** two sessions, the reset logged before every district hook line both times, the
  reactor bound across 1 tile, artillery fire + the off-thread `StorageContainerInfo` lookup exercised, 0 errors. The
  07-19 adversarial rounds had signed off "cross-thread sample locking" as clean — and it was; the lists were
  locked. The caches and the reset were never on that list. Rule recorded in [Decisions](docs/Decisions.md).

- **THE STALE `baker/` EDITOR SNAPSHOT IS GONE — the last cross-repo copy (2026-08-21).** 13 files, **~7,000
  lines**, mirrored from ENCReload and carried since 08-01 as a "deliberately stale reference snapshot" with a
  warning header instead of a fix. Deleted. Its own README admitted the copy's `ModelDef` was missing fields the
  plugin reads (`scale`, `animPhaseSpread`) plus bake-time ones (`staticParts`, `localNodeAnim`, `bakeLocked`,
  `deployStripExtra`), so a `pack.json` written from it **silently omits** them — the affected models render at
  default scale and default phase spread with no error anywhere. That is a documented hazard, not a guarded one,
  and this project had already paid for the same disease once: the glbconv split-brain that shipped the T5
  mirrored-winding fix regressed (08-17).
  **Why now, when 08-01 decided otherwise.** That decision was against a *blanket* delete of `baker/`, which was
  genuinely unsafe then — the folder also held the live `glbconv/` and a `Tools/` Blender-script copy. Those
  Blender copies went on 08-17, so a **targeted** delete of just the editor `.cs`, leaving `glbconv/` and
  `reactor_silhouette.py` untouched, carries none of the original risk. And the calculus changes at release: today
  the snapshot is a trap a maintainer knows about; after ENCReload 2 ships it is plausible-looking editor source
  that an adopter finds, drops into Unity, bakes from, and produces quietly broken packs with.
  Nothing lost — git history keeps the bytes and ENCReload holds the authoritative copies. The csproj exclusions
  stay (they keep glbconv's `Program.cs` and its .NET 8 publish output out of the plugin build); build clean,
  383/383. The [Decisions](docs/Decisions.md) rule is now unqualified: **a cross-repo copy is either authoritative
  or it does not exist** — if one seems necessary, the honest options are a submodule or a link, never a snapshot
  with a warning on it.

- **THE PER-FRAME POSE DECISIONS BECOME TESTABLE — and the oracle catches what reading could not (2026-08-21).**
  `StatePose` / `DeployPoseTime` / `FireOncePoseTime` / `RecoilOverlay` decide, every frame for every pawn, WHICH
  clip plays and WHERE in it — the thing the player actually sees — and did it tangled with `GetMember` reflection,
  `Time.time` and the locks around the shared sample lists, so none of it could be tested. Second application of the
  extraction rule ([Decisions](docs/Decisions.md)): the decisions now live in the pure `Patches/PoseMath.cs` —
  the proximity-weighted state vote, the attack/after/pre-move windows, the nearest-fire match, the deploy ramp and
  the recoil sweep — while the callers keep the I/O **and the locks** (the lists are still shared). **-94/+29 lines**;
  suite **329 → 383**.
  **The one behaviour change, found by the parity oracle rather than by reading.** The two nearest-fire call sites
  looked like the same loop written twice. They are not: the recoil overlay seeded `best` with the radius
  (`d < r²`, strictly inside), fire-once seeded with `float.MaxValue` and range-checked afterwards (`d <= r²`,
  inclusive) — so they disagreed for a fire at **exactly 4.0 units**, where fire-once counted the pawn as the firer
  and recoil did not. Unified to strictly-inside, matching what the other two matchers already do; the inclusive
  form was an artifact of the spelling, not a decision. Pinned by a test that spells out both old behaviours.
  **What the mutation drill taught, and it is worth more than the tests.** Six mutations: four caught loudly, one a
  genuine equivalence (a sample exactly on the radius carries weight `R²-d² = 0`, so `>=` vs `>` cannot matter), and
  one — replacing the proximity weight with a headcount — sailed past thousands of generated layouts. That is not a
  corpus-tuning problem: the two rules only disagree on small unbalanced in-range splits, and as the sample count
  rises the majorities converge, so a **bigger corpus fires less often**. Widening the draw and enlarging the
  formations both failed; only an adversarial hand-written case catches it. **A generated corpus pins that code was
  COPIED faithfully; hand-written adversarial cases pin that it DECIDES the right thing — and a mutation drill is
  how you learn which one you are missing.**
  **DRILLED in-game the same night.** A full session across seven injected types (howitzers, organ gun, drones,
  mech, tanks, helicopter, abominations) with live varying pose times and **zero HAF frames in any stack trace**;
  then the closing case, the path carrying the boundary change: a **towed howitzer bombard** — `[Fire] *** OUR MODEL
  'TowedGunHowitzers' FIRED`, `armed 1 pawn(s)` (the firer, not the battery), and that gun alone sweeping
  `t=0,941 → 0,949` up the recoil tail while every other unit on screen held `t=0,585` in the same frame. Recoil
  confirmed by eye. Not extracted: the idle-alt cadence — it draws from `Random` and mutates scheduling state, so it
  is a scheduler rather than a decision, and needs an injected clock + RNG.

- **THE DIALS STOP SWALLOWING TYPOS — and the drill catches what 323 green tests missed (2026-08-20).** All four
  live `haf_*.txt` dials (rotor trim, turn ease, terrain hug, battle turn) inlined their own `key=value` loop
  inside a `Poll*` method, wedged between `File.ReadAllText`, the Unity clock and live-pawn reflection — untestable,
  and all four shared one behaviour: **any line the parser did not recognise was `continue`d away in silence.**
  `radus=6`, `hoverbanks=12`, a European `rate=1,5` each produced a working plugin that quietly ignored the
  setting, with nothing in the log — the "silently disarmed" class, sitting in the one part of HAF a user
  hand-edits mid-session. The parse is now the pure `Patches/DialConfig.cs` (text in, typed config **plus a list of
  problems** out; **-85 lines** from the four methods), the `Poll*` methods log what comes back, and a typo names
  its own line number and the valid keys. Suite **120 → 329**.
  **Guarded two ways, because extracting shipped code can change it:** a *legacy parity oracle* keeps the original
  inline loops verbatim in the tests and compares values over a 39-case corpus × 4 dials — which immediately found
  a latent bug (`@1=5`, a bone-less line, produced a trim with an empty bone name, and since `IndexOf("")` is `0`
  for every string it silently rotated the **first bone of the skeleton**; now dropped and named) — and a *mutation
  drill*, where 5 of 6 planted mutations each failed the suite loudly, the sixth correctly passing as a genuinely
  equivalent implementation rather than a gap.
  **Then the in-game drill earned its place.** Six provably value-neutral faults planted in the live dials:
  all six named with correct line numbers, values byte-identical to the pre-change run, `reloaded 0 line(s)` for
  the `@1=5`, and — the negative control — **zero warnings once the faults were removed**. And it found a bug the
  whole green suite had missed: the `[Hug]`/`[TurnEase]` echo lines used plain interpolation, so on a
  comma-decimal machine the log printed `lookahead=1,5` — *the exact spelling the parser rejects*, one line above
  the new warning saying "use '.' for the decimal point". Copy it back into the file and it silently dies. Fixed
  (`DialConfig.Inv`) and pinned by a round-trip property — whatever the log prints must parse back — asserted
  under `nl-NL`, and drilled (reverting the fix fails 3 tests). The lesson is the old one at a new scale: the unit
  tests are the code's opinion of itself, and both halves shared the same blind spot. Pattern + rules:
  [Decisions](docs/Decisions.md), [Testing](docs/Testing.md).

- **DISTRICTS + FORMATIONS INHERIT THE COLLAPSE (2026-08-20).** Units got the ONE-file registry on 08-19; the
  district and formation registries still ran the old two-file pattern with none of its protection. Rather than
  two more hand-copies, the machinery moved into a shared `SingleSourceRegistry<TFile>` engine — git-tracked
  source, deployed build artifact regenerated on every Save, one-time migration, artifact recreation + drift
  warning, pinpointed corruption (line/column), timestamped preservation, once-only logging, Save lock, and
  one-click recovery from the last deploy or the last commit — and `DistrictRegistry` / `FormationRegistry`
  became thin typed shells (188→137, 181→133 lines; public API unchanged). The District Factory and Formation
  Override windows carry the Factory's red recovery banner. Two rules the shared engine adds over the first
  cut: migration **never overwrites a newer source with an older deploy** (the loser is preserved beside the
  artifact), and content comparisons are **CRLF-normalized** — found necessary on the spot: the live district
  source and deploy differed by exactly 143 carriage returns and nothing else, which would have fired a false
  "hand-edited" warning on the first load. Source files keep their historical `.backup.json` names to spare
  git a rename; `SourcePath` is the honest accessor. Backlog #3 follow-up closed. **DRILLED the same evening**: a
  comma deleted from the district source → banner pinpointing *line 22, position 16* (`districts[0].rotation.y`),
  one Console error, the corrupt copy preserved timestamped → **Restore last deploy** recovered 2 entries eleven
  seconds after the break. Drill 3 (deployed `haf_formations.json` deleted, Refresh pressed): the artifact was
  recreated at the exact second of the click — but the user saw nothing and called it "proof that it does not
  work", which is its own finding: a self-healing event that only speaks in the Console is invisible to the
  person who triggered it. The engine now records a notice (artifact recreated / source adopted) that the window
  shows in its status line on Refresh.

- **PROBE PARTS 116 s → 7 s (2026-08-20, "can you optimize it?").** The Ehrhardt probe had crept from half a
  minute to two. Per-phase timers (now permanent `VEHICLE timing:` lines) convicted two phases, neither the
  split nor the import: the escape-ray **visibility** pass (31 s — `scene.ray_cast` walked all 3,350 objects per
  ray) and the **preview export** (86 s — the FBX exporter writing 3,350 *skinned* objects, 58 MB). Fixes: one
  `BVHTree.FromPolygons` over the world-space scene (0.3 s, same verdicts ±3 parts at the eps edge) and an
  unskinned meshes-only preview (2.1 s, 11 MB). Because the bone-row highlight had just been built on the
  preview's skin weights, the probe now emits each shard's dominant bone as a 7th `PART` field and the Lab
  maps bone → shards from the part list — which also made visible what the user had been hunting: the Turret
  bone owns **567 shards**. Plus a sentinel + flush after the PART lines, because Blender's late-flushed
  version banner glued itself onto the last row during verification.

- **VEHICLE-LAB CLOSERS (2026-08-20).** The two loose ends from the canoe forensics, closed in one pass.
  (1) *The recipe-predates honesty note*: loading a recipe now names the features it predates ("recipe
  predates: wave rock, spin switch — loaded as safe defaults; Save to modernize"), detected by key-presence
  in the raw JSON since JsonUtility can't tell absent from default — the invisible fallback that cost GLB
  forensics to diagnose now announces itself (7 of the 9 recipes on disk trigger it today). (2) *The
  hand-list gate grew a third block*: every `Recipe` DTO field must be written by SaveRecipe AND restored by
  LoadRecipeFromPath, or the push fails naming the field — drilled by planting a field, caught on both sides
  (23 fields round-trip green). The canoe-style silent field loss is now structurally impossible, the same
  treatment the Factory/Lab ownership lists got on 08-19. Same evening: the **Edit existing** dropdown shows
  each recipe's last-modified stamp — a bare name list can't tell you which one you worked on yesterday. And a
  drill-by-use catch: "the Ehrhardt stopped highlighting" — it never had: a rigged SKM source defaults to the
  fast path whose rows are BONES, and the highlighter matched renderers by name. Bone rows now tint every shard
  whose skin weights point at that bone (tallied once per preview); shard rows match exact-before-prefix.

- **THE BAKE TESTS WINDOW (2026-08-20, "this looks ridiculous").** The test pyramid had grown one guard at a
  time into seven bare menu items — "Bake Conversion Gate Test (litmus)"? — each talking to its own dialog,
  with no way to tell what a test did without reading source. The user called it: *"we need a specialized
  testing dialog with clear explanation what we are testing… the center testing suite with clear UI
  feedback."* All seven items collapsed into **one window** (`Tools ▸ HAF ▸ Bake Tests…`): every test is a row
  with a plain-language what-it-tests and what-it-costs, Quick/Everything presets, one Run button, LIVE
  per-row PASS/FAIL (a delayCall queue runs one test per editor tick so rows turn green/red as they finish;
  failures unfold their detail lines), and a durable `Logs/haf_bake_tests_report.txt` per run — the editor
  twin of the runtime's `haf_smoke_report.txt`. The tests themselves (`BakeSmokeTest` / `BakeFeatureTest` /
  `ConversionGateTest`) now return a `BakeTestSection` instead of popping dialogs — and SKIPs are counted
  honestly instead of being smuggled into the pass count. Same day, the suite's first ALL-models run earned
  its keep in reverse: 6 "failures" that were actually a **stale assertion** — the smoke test's 1 KB
  pose-stream floor predated the one-frame `Spin[0..0]` idle pattern, whose real shipped pose streams run
  48–960 bytes. The test would have failed the live, in-game-working assets; the boundary (every failure a
  one-frame idle, every pass a multi-frame clip) convicted the test, not the bakes. Floor recalibrated to 32
  bytes (smallest legitimate asset: 48) with the conviction recorded in a comment. First-sight drill catch by
  the user: the two smoke scopes could both be checked (baking every model twice) — they're now mutually
  exclusive radio rows, and the Everything preset picks the thorough one. The user then drove three more UX
  rounds: row titles became the plain question each test answers ("Is rig conversion still correct?" — the
  jargon 'litmus'/'smoke'/'golden' demoted to the descriptions), and a two-round layout fight (titles clipped
  to "…(c", then cramped into a ~180px column) unearthed a real Unity gotcha — `ToggleLeft` with a
  word-wrapping style mis-sizes itself; the fix is a checkbox + label-skinned button that takes the full row
  width. **DRILLED 2026-08-20**: the full Everything run — all seven rows, smoke-ALL through deploy goldens —
  came back 54 passed, 0 failed, 1 skipped (the texture-only corvette) in 6.3 min, one report file.

- **THE SIZE-REFERENCE KIT (2026-08-19, user-designed piece by piece).** "A default humankind man as a
  reference would really help assess size" → both previews (Factory + Lab) gained a **Ref man** — a stylized
  figure at game human height with X/Y position dials — and a **Ruler** (vertical stick, 0.5u ticks, long
  ticks at whole units; units not meters, since every bake picks its own world scale). His height was
  **calibrated 0.9 → 1.1 → 1.85** the waterline way and verified head-to-head against a human-scale soldier
  model. The build was its own three-round drill: hand-rolled winding culled every face ("I don't see any
  man"), shared-vertex double-siding zeroed the normals, and the final form — flat-shaded triangles in both
  windings via one shared box-prop builder — is now the house pattern for preview props. Rendering hand-built
  meshes joins the lesson list: emit both windings with per-face vertices, always. **Art-direction rounds
  (same evening, user-driven)**: classical figure proportions (head ~1/7, legs half with a gap, arms to
  mid-thigh), slimmed depth, and a sphere head — itself converged by bisection (0.072 too big, 0.055 too
  small, 0.063 landed) at 14×20 tessellation so flat shading still reads round. Every dimension is now a
  named parameter; further taste changes are one-liners.

- **VEHICLE LAB: RECIPE FORENSICS + THE SPIN MASTER SWITCH (2026-08-19).** The canoe's recipe "lost" its wave
  configuration — actually never had it: the recipe predates the wave fields, and absent JSON fields load as
  C# defaults (the honest choice; inferring "wave on" from the `_Wave.glb` filename would be guessing). The
  values were **recovered by forensics on the shipped GLB** — decoding the 361-key quaternion track gave pitch
  2.4° × 1 swing, roll ≈ 0, over a **15-frame** cycle — which also caught the restore's own first error: the
  modern default of 120 rock-frames would have slowed the shipped bob 8× (at generation time the rock-frames
  argument didn't exist and fell back to Spin frames = 15; the rig script's clip length is
  `max(spin frames, rock frames)`, the one real spin↔wave coupling, now named in the UI instead of hidden).
  Then two UX rounds on the Spin section: it **grays out as "inert"** when no wheel/rotor/turret is marked
  (with the clip-length exception disclosed), and — the user's follow-up exposing the gating's blind spot —
  an **"Enable spin animation" master switch**: disabling spin on a *wheeled* vehicle used to mean unmarking
  every wheel (the wave-checkbox lesson of 08-01, relearned). Off = zero spin degrees + forced-static tracks
  at Generate; bones, markings and dials all survive toggling; the recipe field defaults TRUE so old recipes
  keep their motion. Recipe save/load hand-lists updated on both sides.

- **THE LOGGING AUDIT — and the two real holes its questions exposed (2026-08-19).** Asked "how good is our
  logging?", the survey said: 707 plugin log calls, 264 editor calls, 10 machine-readable files, 12 one-shot
  guards — runtime logging excellent and battle-proven, with three gaps, all filled: (1) **invariant
  formatting** as infrastructure + policy (`Plugin.Inv`; a wrapper can't retro-fix current-culture
  interpolation, so the combatZ line is the live exemplar; config parses audited culture-safe already); (2)
  **`Plugin.Once(key)`** — a keyed one-shot gate so log-once stops being hand-rolled statics (15 legacy guards
  stay — several are load-bearing state; the dead one deleted, making the build warning-clean); (3) a
  **durable editor action log** — every HAF-prefixed Console line appended timestamped to
  `Logs/haf_editor_actions.log` (5 MB rotation), because Editor.log is per-session and unstamped. Then two
  follow-up questions found real holes: **"are the logs backed up?"** exposed that the backup config group's
  `*.json` glob silently missed every hand-tuned runtime file (hug/turn/battle/rotor tuning, the plugin .cfg,
  ground-tex/state dirs — not regenerable, not in git, in NO backup; now included), and the fix trail exposed
  that the **compile gate's hand-listed sources had drifted** — three editor files (GameSoundLab, HafCli,
  SoundOverrideRegistry) were NEVER compile-checked; sources are now discovered at run time, retiring that
  hand-list for good. Questions are drills too.

- **CORRUPT-SOURCE PINPOINT + ONE-CLICK RECOVERY (2026-08-19, user design: "not only a try/catch but recovery
  functionality") — DRILLED.** A hand-edit that breaks pack.json now gets: a **pinpointed error** (Newtonsoft
  re-parse purely for diagnosis — the drill's planted missing comma reported as "line 19, position 12, path
  models[0].scale"); a **timestamped preserved copy** (a second corruption never overwrites the first's
  evidence); and a **red recovery banner** in the Factory with one-click paths, each validated (must parse and
  hold models) before writing: *Restore last deploy* (the artifact — freshest valid copy, no git needed),
  *Restore last commit* (git checkout, then validated like any candidate), *Open broken file* (fix the named
  line by hand). Save/Bake stay locked until recovered — the no-wipe guarantee unchanged. Drill: planted comma
  → banner named the exact line → Restore-last-deploy brought all 22 models back with the corrupt copy
  preserved. Drill finding fixed same hour: the corrupt error logged on EVERY Load poll (dozens of Console
  lines for one broken file) — now once per corruption; the banner is the persistent surface. Also from this
  exchange, a process lesson recorded: the editor already logs its actions — the drills' narration burden was
  the operator not reading Editor.log.

- **THE PACK.JSON COLLAPSE (2026-08-19) — one registry, one truth (backlog #3 closed).** The deployed/project
  pair — deployed authoritative, project a dual-written shadow — surprised every external tool and fed the
  coherence-drill era. Flipped to the honest model: the **git-tracked project file is THE registry** (the
  editor reads/writes only it), and the deployed copy is a **build artifact** like the DLLs — regenerated
  atomically on every Save, recreated on load after a game reinstall, never read back. Hand-edits to the
  artifact are detected and warned about once per session (the next Save overwrites them); a one-time
  per-machine migration adopts pre-collapse deployed state into the source, and a missing source adopts the
  artifact (a fresh clone against a live install loses nothing). Artifact-refresh failure is loud but never
  fails a Save — the source is safe, the game just runs stale until the next success. Scope: the model
  registry; districts/formations keep the old pattern as follow-up candidates. **DRILLED same evening, all
  five steps**: Save advanced both files in the same second, byte-identical; a planted hand-edit in the
  DEPLOYED file drew the build-artifact Console warning; deleting the deployed file had it recreated on the
  next Refresh **from the edited source** (proving authority — the artifact hand-edit was wiped exactly as
  promised); and a planted external edit of the SOURCE raised the coherence banner, closed by ↻ Reload. The
  drill also caught one label straggler: the Lab's footer still named the deployed path — fixed to name the
  source.

- **OFFSITE BACKUP: VERIFIED END-TO-END — AND SELF-RECOVERING (2026-08-19).** The one backup layer never
  watched succeed finally got its drill: a manual "Back up now" produced a registry-verified snapshot AND its
  count-verified offsite zip (1.06 GB, atomic rename completed). The verify also caught a real gap: the
  morning's daily auto backup's zip had **died mid-write when a recompile killed the background thread**,
  leaving a stale `.partial` and no final zip — silently, with no retry (the atomic design prevented
  corruption but not absence). Fixed: on every editor load, before the daily-auto pass, stale partials are
  deleted and any backup folder missing its final zip is **re-zipped automatically** (count-verified by the
  same core; a reload can never race a live writer because the reload is what killed it). The stale 21:01
  partial doubled as the fix's natural drill — **DRILLED same evening**: the next reload deleted the stale
  partial, re-zipped in the background, and the count-verified final zip (1.06 GB) landed by atomic rename at
  21:10 with zero partials left. Every layer of the backup system has now been watched succeed.

- **THE HAND-LIST GATE (2026-08-19) — the audit's residual risk, closed.** The Factory/Lab ownership-rebase
  lists were guarded only by MAINTENANCE-TRAP comments — a future UI field could still be silently reset on
  Save (the combatZ class). `Tools/check_handlists.sh` now runs the audit's exact mechanics on every push:
  UI-edited fields diffed against each window's re-apply list, any miss failing the push by name with the fix
  pointed at. **Drilled at birth**: planting the historical combatZ omission produced the named FAIL; the
  restore went green; the very push that shipped the gate ran through it. Factory 30/30 covered, Lab 40/40.
  The silent-reset class is now structurally impossible, not merely documented.

- **MULTI-SMR PREVIEW SLICE (2026-08-19) — the known future ambush, closed before it fired.** The preview-
  texture fix persisted ONE atlas-remapped clone while the bake remaps *every* skinned renderer's mesh — a
  single out-param the loop overwrote, so the first multi-renderer rig baked would have replayed the corrupt-
  texture saga on its other parts. Now: the baker persists one clone per renderer (`_PreviewMesh`,
  `_PreviewMesh1`, … — index 0 keeps the historical name so existing bakes stay valid, and the numbered set is
  swept on every re-bake and in the static-over-animated cleanup); **one shared loader** feeds BOTH preview
  windows and all call paths (the pattern-copy lesson applied up front this time — copies grepped, none left);
  each renderer match-and-consumes its clone by vertex count, and the loud log reads `APPLIED n/m` with any
  unmatched clones named. The list-of-one path is exercised by every existing multi-material model; the true
  multi-clone path awaits the first multi-SMR bake.

- **SMOKE TEST, FIVE-POINT UPGRADE (2026-08-19; user call: "can we apply all?").** The F8 harness closed its
  five known gaps in one pass: (1) an **ObjectSpace write-back self-test** — one live pawn entry is mutated
  and re-read through the exact boxed-struct chain every runtime offset uses, so the combatZ died-in-the-box
  class (previously findable only by a battle drill) is now a hard FAIL from one F8 press; (2) the silent
  19-of-22 delta is **named** — uninjected entries are listed with a diagnosis (disabled vs no unit on the
  map); (3) the verdict is written to **`haf_smoke_report.txt`** next to the load and bindings reports — a
  headless/CI launch can now assert all three files clean; (4) **sampler health** — entries whose features
  need the state/combat sampler but hold zero samples are noted (a gate regression is visible without a
  battle); (5) **vacuous-coverage notes** — a green segment that verified nothing says so ("districts authored
  but 0 tiles live — UNTESTED this session"), keeping PASS honest per the silence-is-not-success rule. The
  verdict stays a pure function; 4 new tests (120). **VERIFIED in-game same day**: PASS with `seam write-back ok`, the three uninjected entries named with the benign diagnosis (DugoutCanoe/ReconZeppelin/VolleyGun — no unit on the map), the district UNTESTED note showing, and `haf_smoke_report.txt` written. All five features live.

- **THE STRUCT BATCH (2026-08-19) — derived bindings close the drift net's last silent surface.** The bindings
  census covered 50 named types, but the structs HAF pokes hardest — `PawnEntry` and its `ObjectSpace`/pose/
  bone-rotation slots (the GPU seam written every frame), `Skeleton`/`BoneInfo` (preflight + injection), the
  army/battle walk (the state sampler) — were absent, because the code reaches them STRUCTURALLY (array
  elements, field values) and their names never appear anywhere. The fix follows that fact: each struct is
  **derived from its anchor member** — `PawnEntry` = element type of `PawnManager.pawnEntries`, `ObjectSpace` =
  that struct's field type, and so on — the exact path the runtime walks, so the census has zero name-guessing
  and zero false-positive risk. Nine derived entries (+ widened members on three existing ones; inventory was
  mechanical — every `GetMember`/`SetMember` literal grouped by receiver). A game update that renames an anchor
  reads `[MISSING TYPE]`; a reshuffled struct member reads `[MISSING MEMBER]` — one named line in
  `haf_bindings_report.txt` instead of torn skinning or a silently dead offset (the combatZ write-back's own
  seam is now censused). Host-proven with 3 new tests (115 total): derivation across field/array/generic/
  non-public/property anchors, broken-anchor → null-not-throw, derived types flag members like any Dep.
  **GAME-VERIFIED same day — and the first launch was its own drill:** all nine derived structs resolved
  (`missing_types=0`), while the report flagged **three members I had attributed to the wrong receivers** — the
  A1 lesson relearned live, caught by the report's self-validation exactly as designed (`OutputLayerInstance`
  belongs to the atlas-dump walk's content entries, not `PawnEntry`; `AttackerGroup`/`DefenderGroup` to the
  SIMULATION battle the war-cry hook receives, not the presentation battle). Re-homed via three more derived
  accessors — including a method-parameter derivation for hook types — plus the war-cry chain censused. Final
  verified state on game 1.30: **`resolved=63/63  missing_types=0  missing_members=0`**, F8 Smoke Test PASS
  with `bindings ok` folded into its verdict. 116 tests. From this launch on, a Humankind patch touching any of
  these structs announces itself by name at boot.

- **v0.1.0 — THE FIRST TAGGED RELEASE (2026-08-19; withdrawn to draft the same day).** Both repos tagged
  `v0.1.0`; a GitHub release with an extract-into-game-root zip (plugin + schema DLL under `BepInEx/plugins/`
  + INSTALL.txt) and release notes distilled from this changelog. Everything the preceding weeks built made
  this shippable: CI from public sources, the four-surface pack validator, Ship Status, drilled entry-state
  coherence and backups, the bindings drift net, 112 tests. **Unpublished at the user's request shortly after
  release** — kept as a DRAFT (asset + notes intact, re-publishable in one click); the git tags remain.

- **THE HAND-LIST & LABEL-LIES AUDIT (2026-08-19)** — backlog #4, the last open entry-state coherence item,
  executed mechanically rather than by eyeball: every field the Factory/Lab UI edits was extracted by pattern
  and diffed against every hand-maintained list (the Factory ownership rebase, the Lab ownership rebase, the
  bake-config capture), and every "runtime / no re-bake / applies on load" claim was read against its actual
  code path. The lists came back **complete** (34/56/29 fields, zero uncovered) — the combatZ drill-catch the
  day before had already fixed the one real hole. Three findings, fixed same day: **Make static left
  gunElevMax/gunElevAxis/animPhaseSpread alive** (gun elevation is runtime-applied to every non-donor entry, so
  a made-static gun kept its elevation behavior — precisely the "cursed leftover" class Make static was built
  to kill); the **Save-settings status** claimed Position offset/Size apply on load — false for static entries
  (now says which fields are baked, per entry type); **Browse's auto-set of animUnitFix** is discarded by Save
  settings (animation-owned) — the status now discloses it. One stale specimen retired: the tris slider already
  discloses its double-sided halving in tooltip and bake log. Residual, accepted: the hand-lists are guarded by
  MAINTENANCE-TRAP comments, not by a gate.

- **COMBAT HEIGHT OFFSET — the diving submarine (2026-08-19, user-designed).** "It would be cool that in combat
  they would be actually submerged": new shared field **`combatZ`** (schema field 67; 0 = off) — world units
  added to a unit's height while its army is battle-locked (deployment → resolution), negative dives, positive
  lifts, **eased 2s both ways** via a combat-flip timestamp carried in the state samples. Works for STATIC and
  animated entries alike: statics bake their Position offset into the mesh, but a state-dependent offset can
  only ever be runtime — this is their one legitimate runtime translate, applied at the same proven per-frame
  ObjectSpace seam as everything else. Combat stance comes per-pawn from the battle-lock sampler the
  state-driven clips already read; its gate now admits `combatZ` entries, so a plain static sub joins sampling.
  Authoring: a Flight-character slider plus an **"In combat" preview toggle** — the model drawn at battle-locked
  height with the keel/top readout following, which is how the submarine was calibrated to snorkel-only trim
  (top +0.05u vs the crest-inclusive waterline; `combatZ` −0.13). Validator range rule + test (112 tests);
  parity green at 67 fields/80 parsed keys. **Editor-side drill caught a real bug the same hour:** Save reset
  the new field to 0 — `RebaseLabOwnedOnRegistry` re-applies only a hand-maintained Factory-owned field list,
  and the new field wasn't on it. Fixed, and the list now carries a MAINTENANCE TRAP warning (a new Factory
  field needs: schema, regex fallback, UI, and that list — the parity gate does not check it; same silent-reset
  family as the label lies). **DRILLED same day — and the in-game drill caught the third
  last-line-of-the-pattern omission in two days:** the first battle showed NO dive despite the engaged log,
  because `ApplyCombatZ` copied `ApplyPositionOffset`'s boxed-struct pattern but dropped its final
  `SetMember(entry, "ObjectSpace", os)` write-back — the offset was computed and logged, then died in the box
  (the log proved the COMPUTATION, not the WRITE; the user's flat "I did not see any change!!" was the accurate
  instrument). One line fixed it; second battle verified: snorkel-only above the swell, hull a shadow beneath,
  eased dive and resurface. The pattern now has three drill-caught members (the Lab-port call site, the
  restore-path substitute, this write-back) — when copying a working pattern, its LAST line is the one you
  drop, and only executing the scenario notices. Also same day: preview zoom-in deepened 5× (0.1 → 0.02
  minimum distance factor) for close-up trim inspection.

- **VEHICLE LAB POLISH (2026-08-19, both user finds).** (1) The **Static tracks** isolation switch moved to the
  top of the Spin section and now gates the tread dials (speed/detail gray out when the tracks won't run —
  decision before dials). (2) **Save recipe… kept reverting to the raw model's name**: saved as `prod3`, the
  next save suggested `prod2` again — the dialog default derived from the source file every time, while the
  window already tracked the current recipe name for its combobox. It now defaults to the tracked name,
  falling back to the source-derived name only for a never-saved session.

- **ANIMATION LAB PREVIEW TEXTURE-CORRECT (2026-08-19)** — the user caught the day-old Factory first-select
  texture fix stopping at the Factory's window: the Lab's fit preview has its own copy of the renderer-flattening
  loop and still paired original FBX UVs with the packed atlas on load. The substitution was ported — and the
  port itself was drilled into a second finding: it landed in the rebuild path while the domain-reload *restore*
  path (the one that runs right after a compile) still drew unsubstituted. Both fixed, user-verified. Postmortem
  epilogue added: a fix in copied code needs grepping for the copies, and a fix has as many deployment points as
  its code has call sites.

- **THE WATERLINE, CALIBRATED (2026-08-18) — vessels now preview at the game's true water level.** The submarine
  that "looked right in preview, near-invisible in game" unravelled into a measured constant: the game floats
  naval pawns with the mean water surface **~0.05u above the model origin**, while the preview's plane sat at
  origin height — every vessel previewed slightly high. Chased methodically: bake logs proved the −0.2 offset
  was in the shipped mesh; the runtime was exonerated (static offsets bake into the mesh, no runtime add); a
  false start blamed a stray builder part (the "floating strips" were the hull top — a real Jagdpanzer is 2m
  tall); unit scaling was ruled out by the era grid (Era5+ rows all 1.0). The decisive instrument was built
  mid-hunt: a **keel/top numeric readout** in the preview header (stale bake reads keel 0.00; wrong plane reads
  the right keel under the wrong picture) plus the user's calibrated cruiser — hull paint marking the true
  waterline — converged the constant stepwise (0.5 → 0.1 → **0.05**, the *water @* dial, EditorPrefs-stored,
  measured-on-the-map tradition like the 6.93u tile). The residual: the sub "matched only at 0.15" — that 0.1
  is **wave amplitude**, confirmed in-game (long swell dynamically claims the deck); low hulls lose real
  freeboard to crests that a flat plane can't render — the dial doubles as a crest-state preview. Verified
  in-game: the sub now rides deck-awash, superstructure clear, matching the preview. Discovered en route, on
  the audit list: the runtime-fields help text says position "applies on load" — for STATIC entries it is
  baked and silently needs a re-bake (label lie, the backlog #4 family). **Epilogue — one number, one home:**
  the constant lived in three places within an hour (EditorPrefs dial / code default / docs — the glbconv
  split-brain in miniature, user-spotted), so it landed as **pack configuration**: `waterLevel` in the
  registry header next to `unitScales`/`eraGrid` — versioned, dual-written, backed up, shown read-only in the
  preview, no UI can change it; the dial was retired the same day it was born. Mechanism explained too: the
  game's own ship meshes anchor at the WATERLINE while HAF bakes anchor at the KEEL — every vessel's negative
  Z has been re-creating the draft that convention difference removes; 0.16 = rendered-surface offset + wave
  crest. All three affected vessels' Z recalibrated (sub −0.04, cruiser −0.23, tank destroyer 0) and verified.

- **SHIP STATUS — "baked but not built" made visible (2026-08-18).** The boot pre-flight's first real run caught
  it live: the HandCrankedSubmarine re-bake (19:34) postdated the last mod build (19:29) by five minutes, so the
  game resolved a dead skeleton GUID — the exact "was it baked and shipped?" trap the validator names. Nothing
  in the editor surfaced which bakes the game hadn't seen, so now two things do: an inline notice in the Model
  Factory on the selected entry, and a **Tools ▸ HAF ▸ Ship Status** window listing every entry against the
  newest build (BAKED-NOT-BUILT / BAKE-MISSING / ORPHANED-BAKE / shipped / no-bake-needed), both driven by one
  shared core that reuses the baker's own output whitelist so it can never drift. Bonus finding from the same
  scan design: orphaned bakes (outputs left by renamed/removed entries) still ship as dead bundle weight — the
  window lists those too. **Its first run was its own drill**: the scan knew only the unit registry and accused
  every district and prop bake of being an orphan (user screenshot) — fixed by teaching it all three registries
  (units, districts, props) + hand-prop references, each row labelled with its kind; ConversionGateTest's
  `__convgate__` debris got its own TEST ARTIFACT label. Then, per three user requests in one sitting, the list
  became a cleanup tool: any row with baked outputs is selectable (plain click / Ctrl-toggle / Shift-range, the
  checkbox and Tick all drive the same state), and **Delete selected** sweeps via the baker's whitelist with the
  delete-guard snapshotting every file — owned entries are only un-baked, never removed. Full page:
  docs/Ship-Status.md. Same day: the preview's tile hex went **double-sided**, so a boat's waterline stays
  visible from below the surface — user-verified as the way to judge how deep a vessel should sit. (And a
  floating tank destroyer that looked like a grounding bug turned out to be the live-offset display working
  exactly as designed: a Position-offset Z of 0.5 — the waterline axis — authored back when the bake sat SUNK
  in the ground, i.e. a manual compensation that auto-ground later made redundant and turned into a float.
  **The compensating dial outlives the defect it compensated for** — same family as the 2×-height helicopter
  offset of 08-07; when a bake-level fix lands, every manual dial compensating the old behavior becomes a live
  error with no alarm. The ground/waterline reference + live-offset preview is what makes this class visible
  at a glance now — a registry-wide offset audit found all remaining verticals deliberate: flyers at altitude,
  vessels below the waterline.)

- **ENTRY-STATE COHERENCE (2026-08-18) — the "serious configuration bug" of 2026-07-26, structurally addressed.**
  An entry's config lives in four places (two window forms, the deployed registry, the project dual-write copy)
  and the reconciliation ambushed the user for weeks. Built per the backlog's recorded impact order: (1) the
  Factory gets the **Lab's Form ≠ registry banner** — surviving form compared on every reload, explicit choice
  (↻ Reload entry / Save / Bake), never a silent resync — and the cross-window nudge is now **coherence-aware**
  (a Backup-window restore raises the banner instead of silently reloading an edited form); (2) the **bake-time
  model-file confirm** — a stale form file that differs from the saved entry's asks loudly with both paths shown
  (the translation-cube-over-Jagdpanzer ambush, dead); (3) the **SelectEntry funnel** — every selection change
  (popup, Remove, Undo, banner-reload) routes through ONE path updating dropdown + form + preview + coherence
  flag atomically, structurally retiring the 08-16..18 stale-window family (whose four bugs were each one
  forgotten surface at one bypassing site; Clone is the one documented deliberate bypass). **Self-review before
  ship caught three defects**: the Lab's own spurious-banner lesson unlearned (OnGUI's `animated` self-heal must
  be mirrored onto the registry copy before comparing), an entry *removed* under the window reporting "no
  difference" (now maximal difference), and Clone inheriting a stale banner whose Reload would wipe it. The
  two-pack.json design is now documented in Factory-Manual; "Make static…" already covers the animated→static
  path. **DRILLED same day — all five drills passed, and the drill caught a fourth defect the review could not:**
  the vanished-entry banner (drill 3: Bears hand-removed from pack.json) never fired, because `RefreshList()`
  re-derives the dropdown index by name and resets it to 0 when the entry is gone — so the compare's
  `selected <= 0` guard swallowed EXACTLY the case the review-fixed `reg == null` rule existed for. Two
  individually-correct mechanisms cancelling each other: structurally unreachable, invisible to reading,
  instant under fire. Fix: the form carries its own serialized identity (`loadedName` — which registry entry
  it was loaded from / last saved as; empty for `<New>`/clone), the compare keys on it instead of the volatile
  index, and the banner's Reload uses it too (a half-typed rename reloads the ORIGINAL entry). Verified by
  re-drill; a per-reload Console evidence line (`loadedName` + differs) now makes any future missing-banner
  report diagnosable instead of guessable. The ADR's lesson, proven a second time in one week: the defect was
  in the interaction between two reviewed-correct parts — only executing the scenario finds those. **Drill
  follow-ups:** the Refresh button is now the on-demand coherence check (user design — re-reads the registry
  and raises/clears the banner immediately, no recompile needed; the form is still never touched without the
  explicit Reload choice), and the post-drill diff review caught that the drill-1 test edit (pawn `…_01a`, a
  nonexistent unit) had been SAVED during the drill flows — reverted in both registry copies, Bears restored,
  both copies verified to hold the same 23 models. Drills leave fingerprints; always sweep the registry after.

- **FIRST-SELECT PREVIEW FINALLY TEXTURE-CORRECT (2026-08-18)** — the user's "number one problem with this
  editor," deferred since 08-01: selecting a model showed it mis-textured until the next bake. **The root cause,
  finally pinned to a line:** `BuildMultiAtlasAndRemap` remaps the rig FBX's skinned-mesh UVs into the packed
  atlas **in memory only** (clones assigned onto the imported asset) — so the preview is correct right after a
  bake and reverts to ORIGINAL-UVs-vs-packed-atlas on any reimport or editor restart. Explains every symptom of
  the bug's whole history, including why the "never force-reimport the FBX" rule existed. **First attempt
  (preferring the bake's `_Preview.prefab`) was reverted within the hour** — user drill: "why is it heading up
  without a surface?" — that prefab is a display-flipped bind pose with no ground plane. **The real fix:** the
  bake already persists the remapped clone (`_PreviewMesh.asset` — same FBX-space geometry, atlas-remapped UVs);
  `LoadPreview` now *substitutes* it for the renderer it was cloned from **inside the upright, grounded FBX
  route** — correct texture, same faithful view. **Second attempt also drill-caught within minutes** (still
  corrupt): the name-based match could never fire — `CreateAsset` renames the persisted mesh to its filename —
  so the substitution silently did nothing. Final version matches by **geometry identity** (identical vertex
  count on a skinned renderer, used once) and prints a loud `APPLIED` / `NO MATCH` Console line per preview
  load, because a silent no-match is exactly how the first two versions hid their failures. **Drill-verified by
  the user: "finally it looks correct."** Three versions, two caught by drills — the ADR working as written.
  **Ship-safety re-confirmed throughout:** display-only either way — the shipped GPU mesh always carries the
  remapped UVs (`draw_mats.txt` proof, 08-01, and every in-game verification since). The preview was lying; the
  mod never was. **Why it survived six weeks of fixes — the full retrospective (six protective mechanisms,
  general lessons): [Preview-Texture-Postmortem](docs/notes/Preview-Texture-Postmortem.md).**

- **PACK PRE-FLIGHT VALIDATOR — silent content failures become named messages (2026-08-18).** The
  designed-not-built tool from the 08-02 external review, built exactly per
  [Pack-Validator-Design](docs/notes/Pack-Validator-Design.md): a wrong bone name (`muzzleBone: "Turrret"`), a missing
  WAV, an unbaked clip GUID, or an out-of-range dial used to just… not happen. ONE pure rule set in the shared
  schema DLL (`Haf.Schema.PackValidator`: ~30 rules — file existence + format, bone-name existence, pawn-name
  reality, `x,y,z`/`a,b,c,d` formats, every documented numeric range, the state-driven mutual exclusions — with a
  tri-state context: a host that can't answer a lookup SKIPS the check, never guesses), consumed by two thin
  hosts: the Model Factory's **"Validate pack"** button (pre-ship: pawn names from the Pick list, files in the
  deployed pack, bones from each entry's baked skeleton asset) and the plugin's **boot-time pass** (once per
  process after registration: bones against the LOADED skeleton, files on the *player's* disk, authored GUIDs
  that didn't resolve — appended as `## Pre-flight` to `haf_load_report.txt` with one summary log line).
  Warnings EXPLAIN, nothing is blocked — the fail-soft rule stands. 19 rule tests; suite 92 → **111**.
  **DRILLED same day, and the drill earned its keep before passing:** three faults planted in the live pack (the
  design's own `"Turrret"` bone typo, a misspelled WAV, a volume of 5) → first result "validate detects nothing" —
  a **silent failure in the Validate button itself** (no try/catch), exposed by running the same core on the same
  file headlessly (which named the fault instantly). The validator failing invisibly is the exact disease it
  exists to cure; fixed with loud exceptions, the validated registry path printed even on clean runs, and (drill
  feedback) results in a dialog instead of only the Console. Second run: **all three faults named with field,
  entry, and reason — drill passed**, pack restored byte-identical. The ladder held again: written → reviewed →
  drilled → trusted.

- **AUTO-VERSIONING + DELETE GUARD (2026-08-17, user: "auto backup, especially when I remove assets… also
  configuration… go back versions").** Two silent, optional guards in `BackupAuto.cs`, both feeding the same
  restorable backups list: a **delete guard** (an `AssetModificationProcessor` snapshots any asset under the
  protected roots to `_deleted_<timestamp>/` BEFORE any deletion — Factory Remove, Project-window, script — then
  lets the delete proceed) and a **daily auto-version** (first editor load of the day runs the full backup — assets
  AND configuration — through the same core as the button, so it gets a Restore button like any manual version;
  newest 3 kept, rotation logged; manual/_deleted/_prerestore never auto-deleted). Stricter side effect: a
  COUNT-MISMATCH backup now aborts a restore's pre-snapshot and skips the offsite zip instead of proceeding on a
  suspect archive. Headless-compile-checked (Roslyn gate). **Critically reviewed the same hour, four real
  defects fixed pre-ship:** (1) guarding `Assets/Resources` would have FLOODED the backup root — the bake
  pipeline delete-firsts baked assets on every re-bake (~30 `AssetDatabase.DeleteAsset` sites) — dropped from the
  protected roots (bakes are regenerable; the daily auto still versions them); (2) same-second deletes of
  `Tank.png` + `Tank.mat` collided into one folder, silently overwriting the first manifest — extension kept +
  counter-uniquified; (3) the 1+ GB daily auto copied synchronously on editor load (~30-60 s "hang") — moved
  wholesale to a worker thread (pure file IO); (4) delete-guard snapshots had no `SRC` manifest, so their Restore
  button was dead — now a one-click restore incl. the `.meta` (GUID preserved, references survive). **And a
  fifth, user-spotted during the recovery drill: restore was ALL-OR-NOTHING** — recovering one group from an
  older snapshot rolled every other group back to snapshot time (an old backup got more dangerous to restore the
  older it grew). Fixed with **selective restore**: the same group checkboxes that scope a backup scope a
  restore; the confirm dialog states the scope; `_deleted`/`_prerestore` snapshots still restore whole. **The
  drill kept giving: two more user-found issues, fixed live.** (a) Remove left the PREVIEW rendering the removed
  model (stale-state, same family as the sel-reset bug) — cleared. (b) Recovery required knowing the Backup
  window exists and having a backup that happened to cover the moment — Remove is now **recycle-bin semantics**:
  it snapshots the entry JSON + the exact baked-output whitelist to `_removed_<ts>_<name>/` BEFORE deleting
  (aborts if the snapshot fails — never destroy what can't be restored), and an **Undo remove** button appears
  right where Remove is (user-designed placement), restoring registry entry + baked assets in one click. **And a
  third: "restored 1628 files!!!!"** — the blanket copy alarmed exactly the person it was reassuring. Restore is
  now **smart**: byte-compares each file and writes only the missing + actually-changed ones (identical files
  untouched — also sparing Unity ~1,600 pointless re-imports), reporting all three counts. **And the drill's
  biggest catch, found the hard way ("the restore FAILED!!!"): the backup NEVER CONTAINED the model registry.**
  The config group still captured the pre-multi-pack `haf_*.json` root files; the registry moved to
  `haf_packs/<mod>/pack.json` and the group was never updated — so the restore brought back all 28 baked files
  but had no registry entry to restore. Recovered by re-inserting the entry verbatim from the git-tracked
  project registry copy (both registries re-validated: 22 models, parse-clean); `haf_packs/` added to the
  Runtime-config group so every future backup carries the real registry. The honest lesson: a backup's contents
  were asserted from its group NAME, not verified — the same claim-vs-check gap the smoke test was built to
  close, now closed for backups too. **The drill's final round (same evening):** critical-content verify (a
  backup missing the registry marks itself NOT ok; green says "registry verified in snapshot"); `_removed_`
  snapshots fully restorable from the window itself (shared core with the Factory's Undo button, which now also
  selects + loads the restored entry); the list grouped into counted foldouts with date-time-first rows
  (delete-guard open by default, user-tuned); preview-scratch churn (`_PropFit`/`_Preview*`) excluded from the
  delete guard; restores auto-refresh open Factory windows (the restore "didn't work" — it had; the dropdown was
  stale); tooltips on every button; the list fills the window height. **Thirteen user-driven fixes in one
  drilling session — and the process lesson became an ADR: a tool is not trusted until it is DRILLED.**

- **OFFSITE BACKUP — the last total-loss scenario closed (2026-08-17).** The Backup window gains an optional
  *Offsite folder*: every backup is also written there as ONE `HAF_<timestamp>.zip` — silent (background thread,
  a multi-GB FactorySource snapshot no longer freezes the editor), atomic (`.partial` → rename), never
  overwritten, and self-verifying (the zip is re-opened and its entry count compared against the snapshot; a
  mismatch deletes the partial loudly). Point it at a cloud-synced folder and the licensed source models + bakes
  — the only irreplaceable, un-git-able half of the project — survive a machine-level event. Auto-zip toggle for
  set-and-forget; a manual button covers pre-existing snapshots; `_prerestore` safety snapshots deliberately stay
  local. (Editor-side; compile-checked headlessly via the Roslyn gate, whose `.rsp` gained the
  `System.IO.Compression` pair + a defensive `Assets/csc.rsp`.)

- **SHARED-SEAM CENSUS — the first mod-conflict guard (2026-08-17).** Pack-vs-pack conflicts were always guarded
  (declared overrides, first-loaded-wins, loud logs — ADR'd and test-pinned); HAF-vs-OTHER-MODS had hygiene
  (postfix-first, conditional prefixes) but zero visibility. The smoke test now walks every method Harmony knows
  is patched, keeps OURS, and names any that another owner also patches — `"AnimationLoad (also com.other.mod)"`.
  Informational by design (a neighbor isn't an error; Harmony stacks safely) but it's the pre-printed suspect
  list for the day an interaction bug appears. The PASS line gains `N patched seam(s) [M shared]`. Tested for
  REAL: the suite patches a dummy method with two live Harmony instances and asserts the foreign owner is named
  (which pulled Harmony's MonoMod/Cecil runtime deps into `References\` + `fetch-refs.ps1`). Suite → **92**.

- **F8 WINDOW: no more click-through or reflowing text (2026-08-17).** Left-dragging the window panned the map
  under it — the game reads mouse input independently of IMGUI. Fixed WITHOUT camera surgery by speaking the
  game's own language: type-hunting the Managed DLLs (bindcheck-style MetadataLoadContext) found
  `Amplitude.UI.Interactables.UIInteractivityManager.IsMouseCovered` — the public static the game's own windows
  set so map input ignores covered drags. `Hk_MouseCoverExtend` postfixes `SpecificUpdate` (where the game
  recomputes the flag each frame) and ORs in "or over the HAF window" — every consumer that respects the game's
  windows now respects ours. Binding catalogued (bindcheck `50/50`). Also pinned the window to a fixed 520px
  width: GUILayout re-measured width from content every repaint, so the verdict text visibly re-wrapped while
  dragging — deterministic wrap now.

- **F8 SMOKE TEST DEPTH PASS — per-entry assertions, each earned by a shipped bug class (2026-08-17).** The
  in-game smoke verdict was a coarse gate (bindings ok / error count / models > 0); user verdict: "add more tests
  to make it really meaningful." It now also asserts, per INJECTED entry: **dead clip roles** (a role GUID
  authored in the registry whose animation never resolved — the howitzer's "shipped a dead idle-override GUID"
  becomes a named FAIL instead of a unit quietly failing to deploy), **missing assets** (skeleton, or an authored
  atlas that didn't load — the organ-gun-red class gets a named cause), **failed configured sounds** (checked
  once the audio poll has tried), and a **GPU-wall alarm** (any mesh layer ≥95% verts/indices — the silent
  skin-vanish wall, alarmed before it hits, via a structured `ReadMeshBudget` now shared with the F8 display).
  The verdict stays a pure function (`SmokeFacts` → `SmokeVerdict`) so every new fail class is unit-pinned —
  a PASS now states what it checked ("deep checks clean on N injected"). **The first live run earned its keep
  twice**: it flagged `Retex_…StealthCorvettes` "missing skeleton" — a FALSE POSITIVE (a retexture-only entry
  legitimately has no skeleton; corvettes verified fine in-game), which forced the per-entry gathering into a
  pure `GatherEntryFacts` with every asset check gated on *authored* GUIDs — and the refactor's first draft
  itself shipped the exact `cb`/`cbb`-class wiring typo the review had warned about (`e.ald` doubled, `e.alc`
  dropped). Both are now test-pinned: a retexture-entry case plus a **36-component wiring theory** asserting
  every GUID component of every role arms its dead-role check alone. And because an instant PASS "didn't feel
  like real testing" (fair — the deep pass reads outcomes the load pipeline already established, so speed is
  inherent), the PASS line now **shows its work**: it prints how many facts it verified ("verified 47 clip
  role(s), 17 asset(s), 12 sound(s), 3 GPU layer(s)") — auditable against the registry instead of asking to be
  believed. **Scale-out (same day):** the deep pass now also covers the axes the smoke test never looked at —
  **districts** (per `haf_districts.json` entry: fxMesh GUID parsed, authored ground-material NAME resolves;
  live tile count in the PASS line), **texture-only retexture skins**, and **hand props** (authored →
  layer + atlas must exist). All data-driven off the registries, so every future unit AND district is covered
  the day it's added, no test code. Fault-injection round proven live the same day: a flipped atlas-GUID digit
  and a renamed WAV both came back as named FAILs on the first F8. **Loose-file sweep (same day, user: "basically
  any loose file"):** every disk file any entry references (all 7 sound roles + the skin PNG) is now
  existence-checked for ALL entries — injected or not — with the loaders' exact search order (pack `assetDir`
  first, legacy shared dir second), closing the hole where a missing WAV for a unit absent from the current save
  smoke-tested green; a missing-on-disk file reports once (the derived load-failure line is deduped). Suite
  63 → **90**.

- **CI — every push now builds + runs the full suite, with zero game files (2026-08-17).** The blocker was
  always the gitignored `References\` DLLs; the unlock was discovering the `Amplitude.Mercury.Animation.dll`
  reference was **vestigial** — every Amplitude touch in the plugin is string-based reflection, so the csproj
  reference was simply dropped and the build stayed green. Every remaining reference has a public home:
  Newtonsoft 11.0.1 (nuget.org), `BepInEx.dll`+`0Harmony.dll` (the official BepInEx 5.4.21 release zip), and
  the UnityEngine modules from **unity.bepinex.dev** — BepInEx's mirror of *runnable* unstripped Unity
  assemblies, version-exact 2021.3.1 (the nuget `UnityEngine.Modules` reference assemblies compile but throw
  `TypeLoadException: internal call with non-NULL RVA` the moment tests load them — found the hard way, 52/61
  red). `tools/fetch-refs.ps1` collects all 12 DLLs (never overwriting game-copied ones; game copies win), and
  `.github/workflows/ci.yml` runs fetch → build → 61 tests on a clean runner. Proven by full local simulation
  first: fresh clone, no References, fetch, build green, **61/61 pass**. bindcheck stays manual — validating
  bindings genuinely needs the game's own DLLs.

## Units & animation

- **PR #274 review (2026-11-09).** Co-mover pairs that pass the seven-frame sampling screen are now scored at every
  baked frame in both deploy implementations. A translation excursion or half-turn that returns by the next sample
  could otherwise be called a co-mover and lose its own bone. Two failing-before unit cases and two live fixtures
  cover those motions; the drill compares full-frame rejection counts as well as scores. The deploy cache revision
  is bumped so affected conversions rebuild.
- **PR #272 review (2026-11-09).** Resolve every mesh's bind target before detaching any mesh. Both the script and the
  port could bind an unanimated child to StaticRoot after its intermediate mesh was reparented, even though the child
  originally had an animated ancestor; renaming the meshes changed the result. A direct Blender reproduction changed
  from Driver/StaticRoot to Driver/Driver. Four unit cases cover both object-name orders under ordinary and pair-merged
  ancestors, and the live nested fixtures cover both orders. The deploy cache revision is bumped again so affected
  cached conversions are rebuilt (`docs/Testing.md`).
- **THE BONE BUDGET LETS A PART RIDE WHAT IT MOVES WITH (2026-11-09, the T-62's hanging links).** With the stuck links fixed,
  the merged pieces moved - one link behind their place, swinging 120 degrees at every wrap, "hanging off the track". The
  T-62's track is a pad AND a pin per link (60 + 60, two instanced classes that move as one), and the neighbour merge
  dropped pads and pins alike onto the PREVIOUS link of their own class; measured on the source, that ride strays up to
  2.3 units on a 9.6-unit tank, while a pin riding its own pad strays 0.012 at most. So the budget now has two steps, in
  `deploy_convert.py` and `BlenderDeploy` alike: first (3b-i) every member of an instanced class looks for a part it
  moves with - at the cull's frames its offset seen from the partner and its turn relative to the partner are compared
  with the bind frame's; the score is the farthest a vertex could stray (offset drift plus turn drift times the lever:
  their distance plus 5% of the model), and under 0.5% of the model the member drops and rides the partner's bone (the
  T-62: all 60 pins ride their pads, 139 parts -> 79, no neighbour merge left to do); then (3b-ii) the neighbour merge
  takes only what is still over, and a rider whose partner it drops rides on through to the neighbour's bone. The
  decisions drill holds every judged part's best partner and score to the script's bits (`COMOVE` rows) and covers the
  ride, a co-located part that turns on its own (keeps its bone) and the chain; the wall fixtures' chains now travel
  distinct distances (no two co-move, so the neighbour merge still has work) and two new fixtures carry pins and
  spinning rims. The deploy cache stamp is bumped again. The T-62's bone golden shrinks to 80 bones (BONES 125 -> 80); re-capture
  after the in-game check.
- **A PAIR-MERGED TRACK LINK MOVES WITH ITS NEIGHBOUR (2026-11-09, the T-62's stuck links).** The deploy conversion keeps a
  big rig under the 128-index wall by merging instanced parts onto their numeric neighbour's bone (15 of the T-62's 120
  track pieces). The bind then named each mesh's vertex group after the PART found, and a merged part has no bone of its
  own name: the glTF exporter put those vertices on the static `neutral_bone` it adds for such a mesh, and the 15 links
  stood still while the track crawled past them - since July, in Blender's output and the port's alike (the port is held
  to the script byte for byte, so it carried the bug faithfully; the backlog named it on 2026-10-10). `anim_ancestor`
  returns `bone_of[part]` now, in the script and the port; a merged link rides its neighbour's bone, and no job needs the
  neutral bone any more (the drill fails one that does). The deploy cache stamp is bumped, so every `deploy_converted.glb`
  is made again on the next bake. The bone goldens are unchanged but for the neutral bone's rows; `deploy_golden` is
  re-captured after the in-game check.
- **WHEEL SPIN for state-driven vehicles (2026-08-22, the towed howitzer — verification pending).** Its clips are
  fold/folded/unfold POSES, so nothing rolled the wheels while it travelled (and the aim-layer sanitize zeroes the
  game's own wheel channel on our rigs). New shared-schema fields `wheelSpinBones` ("l_wheel@0;r_wheel@0" — baked-rig
  substrings + roll axis, max 3) and `wheelSpinDegPerUnit` (360/(2πr)); `ApplyWheelSpin` (Pose.cs, non-donor path
  after the gun elevation) resolves the bones once like the rotor reclaim and writes BoneRotation slots 0..2 with
  angle = DISTANCE × deg/unit — the distance is a new odometer on the pawn's turn-ease state (`TurnState.travel`,
  `TryTravelAt`), so the wheels stand still during the fold-in-place hold and roll exactly with travel. Factory:
  "Wheel spin — bones / deg per unit" under Flight character (+ the ownership list; hand-list gate PASS). Regex
  fallback covered (parity PASS). Set on TowedGunHowitzers in the live pack.json and the repo mirror (165 deg/u —
  a 0.35 u wheel guess; dial from the drill). First drill: bones resolved (`l_wheel -> 14`, `r_wheel -> 17`) but
  nothing turned — the howitzer has `clearAimLayer`, and `ClearAimLayer` ran AFTER the wheel write in the same frame,
  flattening all four slots. The write moved into `ApplyAnimatedPose` right after the clear/turretize/sanitize step
  (animated entries only — the only ones with a pose to roll wheels under). Second drill: STILL nothing. The user
  called it: "let's make it work in the Animation Lab first" — so the wheel roll is now BAKED, Lab-native. ENCReload:
  `deploy_convert.py` step 7c and `add_role_clips.py` take `wheelBones axis frames degrees` and key a LINEAR roll of
  the wheel bones into the `folded` role clip (N+1 frames, frame 0 = the folded rest; axle = the bone-local axis
  closest to the world axle, AUTO = each wheel's thinnest skinned extent, signed — vehicle_rig.py's fast-path math);
  `add_role_clips.py … wheelsonly` retrofits an existing GLB rebuilding ONLY `folded` (the howitzer's converter-tuned
  `recoil` and legacy `deploy[...]` slices must survive). Registry fields `deployWheelBones/Axis/Frames/Degrees`,
  Lab UI "Wheel bones (roll while moving)" + picker (hand-list gate 44/60 PASS), baker argv[17..20]. Run headless on
  the howitzer GLB: `{'howitzer:l_wheel': '+X', 'howitzer:r_wheel': '+X'}, 15 frames, -360 deg`; its registry entry
  now has Movement = `folded[1..15]` and the runtime wheelSpin keys removed (no double roll). **Proved end-to-end
  through the real pipeline**: the user's Bake re-ran the converter with the new args, and a Blender probe of the
  regenerated `deploy_converted.glb` reads `folded` = 16 keys per wheel bone with the quaternion w running 1.0 →
  −1.0 (a clean linear 360°) while `deploy`/`fold`/`unfold` keep their 2 static keys.
  **The runtime aim-layer route is DELETED** (schema fields, regex, `ApplyWheelSpin`, the `TurnState` odometer,
  the Factory fields): two drills never saw it move a wheel, the baked route does the job, and an unproven knob in
  the shared schema + a Factory field that does nothing is exactly the silent lie this project keeps hunting. One
  route: bake it.
  **THE WRONG UNIT, then the wrong AXIS.** Two more drills reported "wheels still don't turn", and the log finally
  named the unit that was moving: `[State] poll: 'SiegeHowitzersCar' … moving False -> True` — the user was driving
  the **Era 5** siege howitzer (`animClipMove: deploy[0..0]`, a held pose), while the wheels had gone onto the
  **Era 6** TowedGunHowitzers, which never moved once in any of those sessions. Era 5 now carries the same wheel
  config. Chasing the wrong unit also produced two changes to movement detection (holder transform instead of
  Pawns[0]; a speed-independent test) made on false inference — both REVERTED, unverified changes don't ship.
  Then, on the right unit: the wheels rolled but swept **through the air**. Offline probes cleared the bake input
  (bone pivot exactly at the wheel centre, offset 0.000; the wheel's skinned centroid held still across the clip —
  it spun in place). What did not survive the bake was the AXIS CONVENTION: the roll was authored about "the
  bone-local axis closest to the world axle", but a bone's X/Z axes are re-derived downstream from head→tail while
  Y — the bone's own direction — survives. Fixed by adopting the Vehicle Lab's convention, whose wheels do spin
  correctly in-game: `_orient_wheel_bones` points each wheel bone's TAIL along its axle (head untouched, so the
  pivot stays at the wheel centre and the mesh cannot move at rest), then keys the roll about that bone's local Y.
  Mirrored in `add_role_clips.py`. Verified offline on a real conversion: centroid fixed at (19.49, −0.05, 1.39)
  for the whole loop while a marker vertex sweeps top → front → bottom → top. **Verified in-game 2026-08-22: the
  wheels roll, forward** — but about a pivot at GROUND level, sweeping underground. That was MY re-orientation:
  giving the wheel bone a non-identity rest rotation makes Amplitude's skeleton bake mangle its offset. Measured
  from the baked `_Skeleton.asset` (plain YAML — compose each bone's `Local` up its `ParentIndex` chain): the legs,
  rest rotation identity, come out symmetric (`l_leg` y 0.5851 / `r_leg` y 0.5751); the wheels, rest rotation
  `(0.5,-0.5,-0.5,-0.5)`, come out 1.86 apart in HEIGHT (`l_wheel` y −0.4038 / `r_wheel` y +1.4612) — one pivot
  below the hub, one above. The FBX was clean either way (`local T = (21.096, 0, 0)`), so only the baked asset
  showed it. Reverted: the roll is keyed about the local axis nearest the axle with the bone's rest UNTOUCHED
  (re-verified on a real conversion: identity rest rotation, pivot at the hub, centroid fixed through the loop).
  Then, on the right rest, the game STILL rotated the wheels about a point at ground level — this rig's compensated-scale chain displaces the composed pivot. Rather than guess a compensation, it became a DIAL at the user's request: `deployWheelLift`, in tyre radii (0 = the true rest, 1 = up one radius), moving head AND tail so the rest ORIENTATION stays identity. **The lesson that matters: verify the BAKED asset offline** — the skeleton YAML answers "is this pivot right?"
  in seconds, where four in-game drills could only say "it still looks wrong".
  Direction is the sign of `deployWheelDegrees` (the earlier build rolled forward at `360`)
  — and it must be set IN THE LAB: editing pack.json while the Lab holds that entry open loses the change, because
  its Save writes the stale in-memory value back and the next bake uses it. That cost a whole bake cycle: the flip
  landed in the file at 12:12:59, the Lab overwrote it, and the converter ran at 12:11:30 with the old sign.
  **OUTCOME: the wheels are OFF on both howitzers, and the reason is documented as a limit, not a bug.** The user
  read it off the preview — "the model is fundamentally baked wrong, it shows this in the preview" — and the bbox
  measurement proved it: EVERY clip of this converted model poses it **90° rotated from its own rest pose**
  (rest `(52.1, 135.7, 37.6)` vs `folded` `(41.7, 27.6, 119.3)`), the legacy clip at 2× scale, which is where the
  skeleton's `Scale 2` / `BindPose 0.005` compensation comes from. Pawn-level features are blind to it (that is why
  fold-before-moving, deploy-on-stop, the bombard hold and turn-in-place all work); bone-level ones inherit a frame
  that disagrees with the geometry, so no authored wheel roll can pivot correctly. The sharp rule, now in
  Animation-Pitfalls: **a converted rig carries motion the source already had (the T-62's wheels DO spin), but you
  cannot author new bone motion into it.** Both registries reverted to `deploy[0..0]`; the `deployWheelLift`
  pre-compensation hack was removed (treats the symptom); the wheel tooling stays for rigs whose clips and rest
  share a frame. Real repair, with an offline acceptance test ready: make `deploy_convert` author clips in the rest
  pose's frame (`folded` f1 bbox must match the rest bbox).
  **AND THEN IT SHIPPED — via the Vehicle Lab, verified in-game the same afternoon.** The user called the route
  ("let's recreate the model properly in the Vehicle Lab, start simple with only the wheels"), and the generated rig
  passes every check the converted one failed: clip frame **identical** to the rest frame `(52.1, 135.7, 37.6)`;
  wheel pivots **symmetric** at the hubs (`±0.9325, 0.5424, −0.001`); **every scale 1**; four bones instead of 28.
  Recipe on the Era 5 SiegeHowitzersCar (kept the Era 6 gun intact as the fallback): static source
  `m114_gun_only.glb` (no armature, no crew) → mark the two ROAD wheels W — the auto-guess also grabs the crew's
  hand-cranks by name, and a near-cubic bbox would give them a meaningless AUTO axle → Generate rig → Factory/Lab
  with Deploy conversion OFF, Convert raw rig ON, Fix 100× OFF, Auto-ground ON, Idle stance `Spin[0..0]`, Movement
  `Spin`, every `deploy…`/`recoil` clip field cleared. **"In game it moves perfectly."** Cost, as agreed for step 1:
  the fold/deploy/recoil are gone on that unit until re-authored on the clean rig.
- **IT TURNS, *THEN* IT FIRES (2026-08-22, verified in-game).** The recoil kept playing before the gun had slewed,
  and it took five attempts because four of them were diagnosed by reading code rather than the log. The cause was
  a **race**, visible in the line ordering of the very first failed run: the ranged-fight hook arms the fire, and
  the strike registers its aim override **20 ms later**. In that window the unit has not been told to turn, so
  `TurnMisalignAt` legitimately returns 0° and `TryAimRelease` finds nothing — the hold released instantly on
  "aligned", and the strike then announced a 173° turn. Every earlier fix governed what happens *after* the hold
  engages (arming HELD via `EffectiveTurnRate`, re-checking alignment at the deadline, releasing from the attack
  event), so all three read as no-ops while the hold was ending 20 ms in. *"Aligned" is only meaningful once there
  is an aim to be aligned with* — an unknown aim now holds the fire for a 0.5 s grace, bounded by the same 4 s
  failsafe. The measurement that found it was two lines: elapsed-time plus measured misalignment at the moment of
  release, and at the frame the attack clip actually starts. **Lesson recorded: a fix that changes nothing is
  evidence that the assumption under it is wrong — stop fixing and add one measurement.**
- **THE HOWITZER KICKS (2026-08-22, verified in-game).** *"Alright, it finally works."* The M114 rebuilt on a Vehicle
  Lab rig now rolls its wheels, folds before it turns, spreads its trails on arrival, raises to 45°, waits for the
  turn, and **recoils when it fires**. Getting the last part took two distinct bugs and four wrong theories.
  **Bug 1 — a bone's own translation does not render.** The clip baked the slide correctly and the engine's *own*
  `GetPoseTRS` decoded it correctly (`SLID 0,3 (0,0,-0.001)->(-0.001,-0.013,-0.301)`, matching the authored frame 8
  to three decimals) and the barrel still did not move a pixel. That is Law 5: bone positions are held at BIND and
  only orientations propagate. `deploy_convert` had the verified finding written down the whole time — *"a bone's OWN
  local translation is DROPPED ... but a bone's position derived from an ANCESTOR's rotation DOES bake"*. So the
  slide is now an arc: a hidden **`RecoilArm`** pivot 228 units off the bore with `Barrel` under it, rotated by
  `θ = slide/R`. At peak the muzzle travels −11.87 along its own bore (asked 11.96), 3.4 off-bore, 3° residual tilt.
  The far-pivot trick is not a legacy workaround for missing translation support — **it is the mechanism**.
  **Bug 2 — the recoil armed UNHELD.** The gun then kicked at the instant the order was given while the muzzle flash
  correctly waited: the two halves of "turn, then attack" asked different questions. `ApplyTurnEase` resolves a rate
  as per-model → **category** → global; the fire arming asked `turnRate > 0f || e.turnRate > 0f`, which skips the
  category dial, so a land unit eased entirely by `land=180` never armed `waitAlign`. Extracted as
  `EffectiveTurnRate(e)` and used by both. Two further holds were tightened en route: the attack-pose deferral
  skipped its alignment re-check whenever the strike clock supplied the deadline, and the recoil's own release used
  that clock exclusively — both now require the clock elapsed **and** the pawn actually aimed, still capped at 4 s.
  Finally a **Recoil lead-in** dial pads the front of the clip, because the engine decides when the clip *starts* and
  its clock is only an estimate; the front of the clip is the part we own outright.
- **WHAT THE PROVEN RECOIL ACTUALLY DOES — and a flip-flop worth recording (2026-08-22).** The kickback did not play
  in game. Reading *"BIND must equal animation frame 0"* out of the engine contract, I blamed the `Recoil` clip's
  non-identity frame 0 (it held the deployed pose so the gun would not fire from its travel pose) and reverted the
  hold. That was **wrong**, and the turntable said so immediately — the gun went back to firing horizontal. The
  proven M114 settles it empirically: `deploy_convert`'s `make_role` writes **absolute poses with no delta-rebasing**,
  and its `recoil` role is authored from `m_home` captured at `deploy_end` — *the deployed pose*. The bind==frame-0
  contract governs the **primary (Idle/reference)** clip, which defines the reference pose; a **role** clip
  legitimately encodes a non-identity pose against it. Law 2 is the same point from the other side: the stance
  belongs in a role clip, never the primary. Hold restored. The real cause of the in-game failure is still open, so
  `[AnimDiag]` now covers the **attack** role and reports **translation** (`SLID d (t0->tm)`, via the engine's own
  `GetPoseTRS`) — the one motion, on the one role, the scan could not previously see. Lesson: two opposite changes on
  two readings of the same paragraph is a sign to go and measure, not to read it a third time.
- **RECOIL: THE BARREL FINALLY GETS ITS OWN BONE (2026-08-22).** "Of course `keepTranslations`, what else?" — and
  that is the point: the flag exists, so recoil can be an **honest slide** instead of the far-pivot `RecoilArm`
  rotation trick `deploy_convert` was forced into for want of any translation at all. New **Recoil (fraction of
  tube)** + **Recoil frames** dials. Marked **Gun** parts move onto a new `Barrel` bone, a child of `Gun`; marked
  **Cradle** parts stay — the split the Cradle role was invented for, one step after it was named. The fraction is
  measured breech→muzzle, not trunnion→muzzle, so turning *Gun pivot* cannot silently change what the number means.
  **Identity rest, deliberately:** the obvious rig points the bone down the bore so recoil is `−Y`, but a
  non-identity rest is mangled by the skeleton bake (the measured `(21.096,0,0)` → `(-0.00932,0,-0.00466)`), so
  `Barrel` is axis-aligned like every other bone here and slides by a local translation along the rest-frame bore —
  which, being a child of `Gun`, rotates with the elevation for free. **Verified offline:** `0.00°` deviation from
  the bore both level and elevated 45°, constant 23.93-unit slide, and *only* the tube moves — cradle, trails,
  wheels and hull all sit at `+0.00`. With recoil off the bone list is identical to the shipped M114 rig, so every
  gun already baked regenerates unchanged. The kick is a derived ~15% of the clip with the ride forward taking the
  rest (2 frames back, 14 forward at 16) — the asymmetry is what reads as a shot, so it is not left to be set wrong.
  One measurement error caught in the making: an early check reported 8° of bore deviation under elevation, which
  was the *test* picking different min/max-Y vertices once the tube rotated, not the rig.
- **CRADLE — THE PART THAT HOLDS THE CANNON, GIVEN ITS PROPER NAME (2026-08-22).** The user had marked `cannon2` as
  *Muzzle* — "I called it the muzzle because it's one part" — and the run's own readout caught it: `tip=(-0.00,
  -34.14, 19.25)`, pinning the muzzle 26 units short of the real one at `Y −60.55`, which silently shrank the
  breech→muzzle span from 76 to 49.6 and made a *Gun pivot* of `0.2` actually land at 11% of the tube. The label and
  the number had stopped agreeing. Their own description — "the part that holds the cannon" — is exactly what
  artillery calls a **cradle**, so it got the name rather than a workaround, on the same reasoning as Trail-not-Leg.
  The three gun roles now all weld to the one `Gun` bone (they elevate together about the trunnions) and differ in
  what else they mean: **Gun** is the tube and *defines* the span; **Cradle** is the frame holding it and is kept
  **out** of the span, because a cradle stops short of the muzzle and would shrink it; **Muzzle** is a separate brake
  and *pins* the tip. The split earns itself twice over on recoil — the user's own read, *the barrel is the part that
  kicks back*: Gun moves, Cradle stays. Proven headless three ways on the same marking: as Muzzle the span truncates
  to `−34.14`; as Cradle it is the honest `−60.55`; as Gun it is byte-identical to Cradle, since this barrel already
  outreaches its cradle both ways — so the role changes nothing *today* and is still the right home for tomorrow. All
  three keep one Gun bone with 5 parts welded, no bone added.
- **A MUZZLE ROLE THAT IS DELIBERATELY NOT A BONE (2026-08-22).** Reading the howitzer's anatomy off the mesh rather
  than the part names settled what the gun actually is: `barrel1` is the 76-unit tube — and its last 6 units flare
  from 3.84 back out to 5.22, so **the muzzle brake is modelled *into* the barrel**, not as a part — while `cannon2`
  ("cannon_body") stops 26 units short of the muzzle and is the **recoil cradle**, the trough the tube slides in and
  where the trunnions live. The user's read of which part matters was exactly right: *the barrel is the part that
  kicks back*. That is the split that governs recoil — tube moves, cradle stays — and it is *not* the split for
  elevation, where tube and cradle rotate together about the trunnions and belong on one bone. Asked for a **Muzzle**
  part role anyway, and it earns its place on other models: a separately-modelled brake gets **no bone of its own** —
  it is bolted to the tube, so the rigger welds it to the `Gun` bone and it elevates and recoils with it. What the
  marking buys is an exact tip: the breech→muzzle span *Gun pivot* measures against stops guessing at the gun bbox's
  far extreme, and the run reports the **measured fire origin**, gun-bone-local — the value the Animation Lab's
  *Muzzle offset* dial otherwise costs an iterate-value-then-relaunch loop to find. Proven headless both ways: with
  nothing marked the rig is byte-for-byte the earlier one (same head, breech and muzzle), and with a part marked it
  welds onto the *one* Gun bone — "2 gun part(s) on one Gun bone", no bone added — while the tip snaps to the marked
  geometry.
- **THE GUN COMES UP WITH THE TRAILS (2026-08-22, verified in-game).** Next step on the rebuilt howitzer: get the
  barrel to raise. Shipped settings, settled by eye against measurement: **Gun pivot 0.25, raise 45°** over a
  20-frame `Deploy`, trails at 28°, `gunElevMax` 0. **"And it moves perfectly."**
  Two findings shaped it. First, HAF already elevates guns at runtime — `ApplyGunElevation` resolves `turretBone`
  else `muzzleBone` and raises it distance-proportionally during a bombard — so this needed **no plugin code**, only
  a clean `Gun` bone to aim it at. Second, the runtime writes a **`BoneRotation` slot**, a channel the clip pose never
  touches, which is *why* a baked raise and the runtime raise **compose** instead of fighting: the clip sets the base
  firing elevation, the runtime adds the per-shot lift on top. So both got built. **Gun pivot (breech→muzzle)** slides
  the `Gun` bone's head along the assembly — that head *is* the trunnion, since the bone turns about its own origin,
  and at the historical bbox-centre placement a tube see-saws about its middle and drives the breech down through the
  carriage. Measured offline on the M114's 76-unit tube: at `0.4` the muzzle rises 15.5 and the breech drops 10.3,
  with the model's lowest vertex unmoved at `Z −1.0`; the `0.5` default is kept so every rig baked before the dial
  regenerates identical. **Gun raise on deploy (deg)** then keys the elevation *into the `Deploy` clip*, on the same
  frames as the trail spread — the user's own read of the old converted model, "raising the gun used to be part of
  the deploy animation, which makes sense", and it is: a towed gun travels clamped level over its closed trails and
  comes up only once they are planted. Every use the state machine already makes of `Deploy` carries it free — unfold
  raises, `Deploy[N..0]` lowers it onto the travel lock before the unit rolls, `Deploy[N..N]` holds it up. Axis is the
  world horizontal perpendicular to the tube; the sign is *chosen* by testing which way lifts the muzzle, the same way
  the trails choose theirs. The converted M114 did bake elevation into its deploy clip too (`deployReadyFrame`) — but
  out of necessity, having no way to carry authored bone motion at all. Here it is two keys on a clean rig.
- **THE HOWITZER, REBUILT: WHEELS + A SPLIT-TRAIL DEPLOY ON A LAB RIG (2026-08-22, verified in-game).** Once the
  converted rig was shown unable to carry authored bone motion, the user called the rebuild — "let's do this properly
  in the Vehicle Lab" — and it went the whole way in one sitting: wheels first (in-game verified), then the deploy.
  New **Trail** part role — the artillery term for a split-trail carriage's arms, each ending in a spade; **Leg** is
  deliberately reserved for a walking mech limb, at the user's call. The rigger hinges one bone per trail at its BODY
  end (picked geometrically as the arm's extreme nearest the body bone, not the bbox centre a wheel uses) and authors
  a second action, `Deploy`, swinging them open about the vertical — the direction CHOSEN per arm by testing which way
  moves the spade away from the centreline, so mirrored arms open together whatever way a source faces. Dials: Spread
  (deg) + Deploy frames, saved into recipes. Verified headless before any bake: hinges fixed at `±10.07, −4.91, 17.12`
  through the clip while the tails swing `|x|` 8.52 → 14.59 → 20.24, level and symmetric. One rig now feeds the whole
  state machine — Idle stance `Deploy[N..N]`, Movement `Spin`, After-move `Deploy`, Pre-move `Deploy[N..0]` — so the
  gun parks deployed, folds before it turns (the pivot hold waits for the fold), rolls its wheels while travelling and
  opens again on arrival. The turntable also gained a **clip picker**, so `Spin` and `Deploy` can be judged before a
  bake. Spread caps near 28° on this model before the arms clip the wheels — its hinge sits slightly forward of the
  axle where the real M114 pivots aft of it; a hinge-offset dial would buy the realistic 45–60°.
- **VEHICLE LAB: A CHECKER SKIN FOR THE TURNTABLE (2026-08-22).** "I can't see the wheels spin" — the preview
  renders the raw model with no material, and a featureless grey disc gives the eye nothing to track: spinning and
  still look identical. A **Checker** toggle (preview toolbar, on by default) paints the instance with a
  high-contrast checker, which beats the real tyre texture — a tyre is itself nearly rotationally symmetric.
  Originals are remembered per renderer so toggling off restores the import exactly, and the yellow part-highlight
  still wins on top. Same blind spot, same week, as the Animation Lab's bind-pose preview.
- **PLAY THE CLIP IN THE LAB PREVIEW (2026-08-22).** "In the movement clip view it's impossible to see the wheels
  move because it's missing a texture" — true twice over: the Lab's model preview draws the rig's BIND POSE
  (`DrawMesh` of `sharedMesh`, no skinning, so no clip can ever move in it), and the raw-model ▶ picker scrubs the
  UNTEXTURED source. The preview now has a **Play clip** row: pick a baked role FBX (anim/, anim_move/, anim_after/,
  anim_premove/, anim_attack/) and it runs textured and skinned in the same view — Pause, scrub, speed (0.1–2×).
  Implementation is the Vehicle Lab turntable's proven route, ported: `Instantiate`, `PreviewRenderUtility.AddSingleGO`,
  `clip.SampleAnimation` per repaint, framed once from the posed instance, the bind-pose draw list suppressed
  while it plays, self-repainting only while running. Wears the baked atlas material and the atlas-UV substitute
  meshes — but only substitutes ones that carry matching skinning data (a UV clone without bind poses would render
  the model as an unskinned heap; motion beats exact UVs here, and it says so in the status line). Survives a bake
  (rebuilt with the fit preview) and a domain reload (rebuilt at Layout, when `cur` is loaded again).

- **PIVOT IN PLACE — ground and naval units turn first, then move (2026-08-22, built + unit-tested, NOT yet
  drilled in-game).** Turn ease smoothed the facing but the game keeps translating the pawn from the very frame it
  re-points it, so a tank ordered 150° around slid sideways into its new heading while already rolling — the user
  called it out on closer inspection of ENC. `ApplyTurnEaseCore` now takes a `pivot` eligibility flag (every
  category except `hover` and plane — a helicopter yaws while it translates): a heading change of at least
  `turnPivot` degrees **parks the RENDERED position** on the turn-start spot (last frame's game position, stored on
  the same position-joined `TurnState`) until the eased yaw is within 8° of the target, then **catches up** to the
  game's live position at 1.5× its measured pace (≥ 2 u/s) and releases on arrival. Never while a strike aim is
  armed; a 4 s failsafe and a >12 u jump release unconditionally; a second big turn mid-catch-up re-parks where the
  unit is *drawn*. Dial: `pivot=<deg>` in `haf_turnease.txt`, **default 90** (the first turn-ease key with a
  non-zero default — `TurnEaseDial.Pivot = 90f`, so an old file keeps it), `pivot=0` off; echoed in the `[TurnEase]`
  line. Tests: the every-key parse and a 4-case default/explicit-zero theory (456 total).
  **Drilled 2026-08-22: pure vehicles verified** — first finding: the artillery's **servant crew walked off** toward
  the destination while the gun was still turning (human category, rate 0 → no turn state → nothing to park).
  Fix: `ApplyPivotFollow` — a non-eased vanilla pawn standing on a parked unit's spot is drawn displaced by the
  parked unit's own `pivotVis - pos` offset (no state of its own; holds formation, releases the frame the gun does).
  **Crew verified in the second drill.** Then the per-unit override — first built as a Model Factory / schema
  field, then **moved to the Formation Override unit link** on the user's call ("that way we can also configure
  vanilla units"): `turnPivot` on the link (0 = absent = the dial under the category rule; > 0 = own threshold —
  `1` = always turn fully first, even a helicopter; < 0 = never), parsed into `FormationOverride.TurnPivotByUnit`,
  mapped to descriptors by `SweepTurnLinks` (`pivotByDesc`, the same core-token matching the Turn ease link uses)
  and resolved by `PivotThresholdForDesc` for vanilla pawns AND our entries (an entry's descId is its unit's
  vanilla descriptor). `ApplyTurnEaseCore` takes the threshold in degrees instead of a bool. The schema field,
  regex key, validator rule and Factory field were taken back out so there is ONE route (parity PASS, 456 tests).
  ENCReload: `FormationRegistry.turnPivot` + a Default / Custom angle / Never popup under the Turn ease row.
  Lesson re-learned on the way: an Edit whose old_string starts with a newline eats the NEXT line's break —
  three joined lines, caught by the build.
  **Third drill finding — it turned toward the DESTINATION, not the next hex.** Decompiled the move: `DoMoveAlongTiles`
  calls `FlipPawnsGrid(next tile)` once, but the pawns then ride `MoveAlongPoints(smoothPoints)` — a smoothed curve
  through the tile centres — and their facing is that curve's tangent, which for "north on a hex grid" (NE then NW)
  points at the end tile from frame one. Fix: at arm time the pivot latches the bearing to the nearest moving unit's
  `PresentationUnit.NextWorldPositionOnPath` (`TryNextTileBearing`: army walk + the strike aim's `ToVector3` binding;
  re-asked for the first 0.5 s since the arm frame can precede the move loop's publish), eases to THAT, then
  `pivotStepDone` releases the park and hands the yaw back to the game's curve. `NextWorldPositionOnPath` added to
  the `PresentationUnit` catalog entry (the A7 coverage gate caught the bare read; bindcheck 130/130).
  **Fourth finding — "still sliding sideways".** The catch-up closed the gap along a straight CHORD to the live
  position; on a zig-zag that chord runs north while the tank faces the NE leg. Now the hold RECORDS the game's
  position + yaw every frame (`TurnState.trail/trailYaw`) and the catch-up REPLAYS that polyline at 1.5x (≥ 2 u/s),
  drawing the cursor and easing the yaw toward the heading the game had at that point — the rendered unit rolls the
  real legs facing along them. `[Pivot] arm / hex-step bearing / caught up / released` log lines make the next drill
  readable from the log alone.
  **Fifth finding — "it fights itself" (user's Custom 1° link).** Two arm rules were wrong: a re-arm was allowed
  mid-replay (meant for a second big turn), so with a 1° threshold every difference between the replayed yaw and the
  live yaw re-parked the unit every 0.5 s and yanked it toward a fresh hex-step bearing; and a pivot could arm while
  already rolling, where the smoothed curve bends the heading a degree or two per frame. Now a pivot arms ONLY from
  standstill (`TurnState.lastMovedT`, no movement for 0.25 s — read before this frame's own first step counts) and
  never while one is live; after the turn the vanilla movement owns the unit, the replay merely carries the rendered
  unit along the vanilla path to the live position. User's design: "only turn to the next grid cell, then let the
  vanilla movement take over."
  **Sixth finding — it turned toward the destination on the first leg.** The replay reproduced the game's recorded
  headings, and the game's smoothed curve bends toward the end tile from frame one — so a tank that had just lined
  up on the next hex immediately started crabbing. Replaced the trail replay with the user's THREE PHASES
  (`TurnState.pivotPhase`): 0 TURN in place to the next-tile bearing; 1 DRIVE straight to that tile (`pivotStepPos` =
  tile + the pawn's own formation offset, `StepPosFor`) with the heading LOCKED; 2 REJOIN — ease to the live position
  at 1.5x while the yaw eases to the live heading, vanilla owns it, release on arrival. `TryNextTileBearing` now also
  returns the tile and the unit centre. Log: `arm → faced the hex step → at first hex, vanilla takes over → rejoined`.
  **Seventh finding — the log settled it: "still sliding like before".** `[Pivot] arm: turn 150 deg at 90 deg/s` →
  `faced the hex step after 1.59 s` → `at first hex after 2.62 s` → `released by failsafe after 4.02 s, lag 2.7 u`.
  The real unit had a 2.6 s head start; no catch-up closes 4 u naturally. **Every position-faking approach is now in
  the graveyard.** Replacement: DELAY THE GAME. Decompiled the move start — the pawn's own Update re-calls
  `PresentationPawn.StartMoveAlongTilesIfPossible` every frame while a tile move is queued, so `Hk_PivotMoveHold`
  (`Patches/PivotHoldPatch.cs`, prefix → `ShouldHoldMoveStart`) answers "not yet" for `turn ÷ rate + 0.1 s` (cap 4 s):
  the unit turns standing still (FlipPawnsGrid already stamped the new facing; the ease swings to it), then the
  vanilla smoothed path starts from rest, untouched. Hold keyed PER UNIT (`moveHoldByUnit`, decided by the turn state
  at the unit centre) so the crew waits with its gun. `TurnState.pivotDeg` is published by `ApplyTurnEaseCore` so the
  hold reads the threshold off the same state as the rate (one source of truth, per the 08-05 lesson). Deleted:
  pivot phases, trail, `ApplyPivotFollow`, `TryNextTileBearing`, `StepPosFor`; `NextWorldPositionOnPath` dropped from
  the catalog, `StartMoveAlongTilesIfPossible` added (bindcheck OK). First drill of it: "no delay at all" — the log had
  no `[Pivot] hooked …` line: this plugin patches from an EXPLICIT `hooks` list in `Plugin.cs` (so one missing game
  member disables one hook, not PatchAll), and a new `[HarmonyPatch]` class is inert until it is listed there. Listed.
  **Drilled: "much better, almost perfect, no more sliding"** — one leftover: a one-second wait at the first hex. The
  log: a SECOND `holding move start 0.77 s: turn 60 deg` — the game hands the pawn its path in chunks and each
  chunk's start passes the same seam. Gate: `TurnState.lastMovedT` (set by `ApplyTurnEaseCore` on any position
  delta); `ShouldHoldMoveStart` refuses a unit that moved within the last 0.3 s — pivots happen from standstill only,
  a rolling unit bends onto the next leg the vanilla way. **Still paused** ("turns, moves, turns again, pauses, moves
  again"): the pawn genuinely STANDS at the chunk boundary for longer than 0.3 s, so the boundary counted as standstill.
  Gate raised to a REAL stop (≥ 1 s), a released hold now persists until the unit has actually moved (the re-issued
  chunk on release can't re-hold), and every chunk start that would have qualified logs `chunk start passed through:
  stood X s, turn N deg` plus the hold line carries `stood`/`pawn-unit gap` — the next drill is measurable.
  **Measured: `stood 1.5 s, pawn-unit gap 0.0 u`** — the pawn AND the unit holder genuinely stopped 1.5 s at the
  intermediate tile before any second hold. The pawn-level seam was the wrong LAYER: holding only the pawns put them
  1.8 s behind the holder, the army could no longer extend the running path (`CanModifyPawnsPath`), the first chunk ran
  to Finalize (final-angle turn = "turns again"), and the next chunk started from rest. Moved the hold UP to
  `PresentationArmy.UpdateWaitForReadyToMove` (called every frame from OnUpdate; it issues `DoMoveAlongTiles` when the
  unit is idle or `ChangeMoveTiles` to extend): `ShouldHoldArmyMove` defers the WHOLE presentation move while the unit
  is idle (`MoveAlongTilesState == None`), from a real stop (1 s), for `turn ÷ rate + 0.1 s`; the facing during the
  hold is an aim override at the unit centre with the bearing between `positionHistory` tiles `idx` and `idx+1`
  (`AStarResults.Steps[].TileIndex` → `ToVector3`) — the hex direction FlipPawnsGrid stamps on release. The history keeps
  growing during the hold, so the released move gets the longer path at once. Catalog: PresentationArmy +4, PresentationUnit
  `MoveAlongTilesState`, new `AStarResults`/`AstarStep` types (bindcheck 132/132). **Verified in-game 2026-08-22:
  "Yes, finally, now it is moving perfect!"** — nine drills from the first cut to the one that ships.
  **Follow-up — the howitzer folded WHILE rolling** (its state-driven pre-move clip keys off the first position
  delta, which now comes after the turn). `IsMoveHeld(unit)`: both state polls count a held unit as moving from the
  arm frame, so the fold plays during the turn; `ShouldHoldArmyMove` stretches the hold to ≥ the pre-move clip
  (cap 8 s); the hold entry lingers 0.5 s past release so the poll never sees held→still→moving (which would have
  flashed the AFTER unfold). **Verified** ("yes, it looks good"). Then generalised on request — "any time a unit
  plays a deploy animation": `ShouldHoldArmyMove` now has TWO independent reasons to hold, the longer wins — TURN
  (eased + pivoting + >= threshold to the next tile) and FOLD (state-driven with a pre-move clip: EVERY move start
  from a real stop waits for the clip, turn or not; a model with no turn state uses the state poll's moving flag
  for the stop test). Verified in-game 2026-08-22 ("it looks good").

- **GLBCONV SPLIT-BRAIN — a verified fix silently regressed out of the deployed exe (2026-08-17).** A verified
  critical review found glbconv had TWO sources of truth that had each grown a fix the other lacked: ENCReload's
  `Program.cs.src` (Jul 12) alone held the **T5 mirrored-winding fix** (`GetDeterminant() < 0` → swap B/C so
  scale-(-1,1,1) vehicle halves wind outward), while this repo's `baker/glbconv/Program.cs` alone held the
  **multi-tile UV warning** (critical-review #6). The 2026-08-16 exe rebuild (ENCReload d6017cb) was made from the
  baker copy — so the deployed converter shipped with **T5 regressed**: mirrored halves of symmetric vehicles would
  render inside-out again. No gate caught it because nothing compared the two sources. Fix: T5 merged into
  `baker/glbconv/Program.cs` verbatim; rebuilt against the same committed `SharpGLTF.Core.dll`; **A/B-verified** —
  byte-identical OBJs on 4 FactorySource models (no mirrored nodes → no side effects) and a synthetic
  two-node mirrored .gltf proving the deployed exe kept inward winding (`f 4 5 6`) where the merged build swaps
  B/C on exactly the mirrored node (`f 4 6 5`); redeployed to `ENCReload/Tools/glbconv/`. **Structural fix:
  `Program.cs.src` deleted — `baker/glbconv/` in this repo is now the ONLY source** (BUILD.md rewritten to say so,
  with the A/B-verify-before-deploy procedure). Lesson for the record: every cross-repo file copy without a sync
  guard eventually ships a regression; this was the one that did. **Same-day follow-up:** the stale `baker/`
  Blender-script copies (`rig_anim.py` / `vehicle_rig.py` / `deploy_convert.py` + all of `baker/Tools/` — labelled
  "live", never executed by the pipeline, weeks behind `ENCReload/Tools/`) were **deleted** — same disease, same
  cure: one home per file. Verified end-to-end same day: Bake Smoke Test 5/5 (both static paths through the new
  exe), F8 in-game smoke PASS (0 injection errors), tank + Cobra visuals clean. **CLI hardening (same day):**
  a usage error and a non-numeric grid arg now exit 2 with a named error (the old `void Main` returned exit 0
  on bad usage — "success" to any caller); rebuilt, A/B-verified byte-identical on 3 models + the mirrored-node
  winding probe, redeployed.

- **SAVE-RELOAD ISOLATION — the organ-gun load-order bug (2026-08-16).** Loading a heavy save then another in
  one app run tore an animated custom unit (the organ gun) and, once the mesh bound, painted it the wrong donor
  **red**; a fresh load was always clean. The F8 GPU-mesh-buffer readout (a `+1 mesh / +4.7k verts` diff on the
  second load) ruled out buffer overflow and pointed at stale isolation, and a per-load registration dump found
  the cause: **`AnimationManager.AnimationLoad` fires once per PROCESS, not per save-load** — the whole
  model-axis re-arm hung off it, so a second session never re-registered our skeletons into the game's rebuilt
  `AnimationManager`. Fix: re-arm on the seams that *do* fire per session — **`PawnManager.Load`** (the universal
  one: save-load, reload, *and* a New Game) plus `Sandbox.Load` (so the district axis resets synchronously) —
  all via a thread-safe flag consumed on the main-thread `Update` (the hooks may be off it). A `[SessionProbe]`
  proved the whole thing: `AnimationLoad` fired only once even across a main-menu trip, and a New Game after a
  load re-registered (fresh skel ids) only once `PawnManager.Load` was wired in. That exposed a second, older
  trap: the re-arm cleanup `Destroy()`'d `e.tex` unconditionally,
  but for a normally-textured model that is the **shared bundle atlas** from `AssetDatabase.LoadAsset` —
  destroying it made the reload's `LoadAsset` return `null` (the red skin). Fix: `ModelEntry.texOwned` — only
  destroy textures the plugin creates, never a `LoadAsset`'d asset. Both verified in-game on the load-order
  repro. Bonus: the model-axis session cleanup (audio/deploy/state maps) now runs on *every* reload, not just
  the first.

- **128-vs-256 BONE WALL — doc reconciliation + a cold case closed (2026-08-16).** A documentation critical
  review found the bone-limit stated as *both* "256" and "128" across three docs. The **128-bone-INDEX wall is
  correct** (per-vertex bone indices break past 127; T-62-proven, deploy code uses a 124-bone wall) — the "256"
  figure is stale. Reconciled `Animation-Pitfalls`, `Factory-Manual`, and `Animated-Models` to 128 (index 127),
  the mech's count to **222**, and the fit mechanism to the deploy path's **pair-merge to ≤126**. This
  retroactively **closed the 26-day "mech wings UNSOLVED" cold case**: rig_anim had slimmed the mech to 222
  bones (under 256) and the wings *persisted*, which was read as "256 disproven, cause unknown" — but 222 is
  still over the real **128** wall, so bones 128–222 (the arm chains = the "wings") were always going to
  collapse. No engine-import decompile needed; the culprit was the GPU skin's per-vertex bone-index ceiling.

- **SHARED SCHEMA — 64 duplicated fields de-duplicated into one library (2026-08-16, verified end-to-end).** The
  `ModelDef` (editor, 128 fields) / `ModelEntry` (plugin, 148) god-object stored ~66 behavioral/sound/prop/tint/transform fields (incl. pawnDescription + the position Vector3)
  IDENTICALLY, hand-synced across two repos + two parse paths (the drift the schema-parity guard exists for). Those 64
  now live once in a shared netstandard2.0 `Haf.Schema.HafModelSchema` that both classes **inherit** — so the field
  can't drift, and (because they inherit) the hundreds of `e.<field>` hot-path uses + object-initializers didn't change.
  A POC first proved the mechanism (Newtonsoft + Unity `JsonUtility` both serialize inherited-from-DLL fields); then it
  was executed and **verified end-to-end**: plugin builds + 59 tests + loads in-game with the new `Haf.Schema.dll`
  dependency + injects all 22 units unchanged; the editor compiles and a Save round-trips all 66 fields (0 wiped).
  `tools/deploy-plugin.sh` ships both DLLs (a redeploy can't drop the dependency). **Deliberately partial:** the GUID
  fields are stored in different shapes (`int[]` vs `sa/sb/..`, a runtime choice) so they stay divergent under the
  parity guard — the worth-it slice, not a forced full merge. See docs/Shared-Schema.md.

- **HEADLESS BINDING DRIFT CHECK — reflection-drift net, step 3 (2026-08-16).** The in-game `haf_bindings_report.txt`
  still needed a launch to read. `bindcheck` (a net8 tool, `Tools/bindcheck/`, using `MetadataLoadContext`) now validates
  the whole `GameBinding` catalog against a Humankind build's assemblies **without launching the game** — it reads
  `Patches/GameBinding.cs` directly (always in sync, no manifest to stale) and inspects the game DLLs reflection-only, so
  Unity's native deps and static ctors are irrelevant. `Tools/check-bindings.sh [<Managed>]` builds it once and runs it;
  a game patch's binding breakage is now named **headlessly** (CI-able on a version bump) instead of found by launching.
  Separate trigger from the pre-push gate on purpose: that guards HAF *code* changes, this guards *game* changes.
  **Verified both ways:** `49/49` clean on the pinned `1.30` build, and it correctly flags an injected fake binding
  (exit 1). Closes the maintainability review's #3 (binding half).

- **DECISIONS (ADR) LOG + backlog triage — shrinking the bus factor (2026-08-16).** The maintainability review's #4.
  Added [`docs/Decisions.md`](docs/Decisions.md) — short records of the *settled* decisions and the *why* behind them
  (pack order follows HK's mod order & why the base-flag was rejected; make-drift-loud over removing reflection; the
  Factory/Lab ownership split; the declined `ModelEntry` POCO split; pair-merge vs slimming for >127-bone rigs;
  rotation-only animation; framework-neutral naming; first-loaded-wins conflicts; the focused-test stance) — so the
  tribal knowledge that would otherwise be reverse-engineered from the code has one home, linked from the docs index +
  `llms.txt`. Also triaged the backlog: recorded the reflection-fragility A5 progress against the GameBinding-gaps item
  (narrowing it to the off-catalog district types + the struct-typed surface), and gave the `rotorSpin` item an honest
  status (parity now allowlists it, but the Save-wipe of hand-authored runtime-only keys is the real open concern).

- **ONE PRE-PUSH GATE — the fast guards are now un-forgettable (2026-08-16).** The maintainability review's #2: the good
  guards (`dotnet build`, `dotnet test` ×59, the Roslyn editor compile-check, the 4-path registry schema-parity) existed
  but ran manually, one at a time, across two repos, with no enforcement. Now one **`Tools/check.sh`** per repo runs its
  fast guards and prints an aggregate PASS/FAIL, wired as a version-controlled **pre-push hook** (`git config
  core.hooksPath Tools/git-hooks`) so a broken build / failing test / drifted schema can't be pushed. Standing it up
  **immediately caught three latent schema drifts** (exactly the "forgotten check" problem): a wrapper field the plugin
  read but the baker never wrote (`module`/`moduleGuid` — added to `RegistryFile`), two runtime-only keys the guard should
  allowlist (`rotorSpinBones`/`rotorSpinSpeed`), and a `float?` read-cast the parity script mis-classified as a type
  mismatch (its nullable handler covered `bool?`/`int?` but not `float?`) — all fixed to green. Heavy guards
  (deploy golden-master, in-editor Feature Test, the in-game binding report) stay out of the sub-minute gate.

- **MACHINE-READABLE BINDING REPORT — reflection-drift net, step 1 (2026-08-16, verified in-game).** The maintainability
  review flagged game-update fragility as the top structural risk: ~1,475 reflection bindings that fail at *runtime*, found
  by squinting at the log. `GameBinding` already cataloged ~47 game types + their members and validated them at startup
  (A1), but only logged + fed F8. Now `ValidateAndLog` also writes **`BepInEx/config/haf_bindings_report.txt`** every
  launch — game version, verified version, `resolved N/N`, then one `[ok]` / `[MISSING TYPE]` / `[MISSING MEMBER]` line per
  binding — a diffable file (next to `haf_load_report.txt`) that a game patch, or a headless CI launch on a new build,
  turns into one report naming exactly what broke. Also migrated the **first raw-reflection site** onto the catalog as the
  pattern for the rest: `GetRuntimeModules()` (pack order) now resolves via `GameBinding.FrameworkServices` /
  `RuntimeService` instead of a raw `Type.GetType`, and both are in the Catalog (47 → 49). **Verified in-game:**
  `resolved=49/49  missing_types=0  missing_members=0`, both new bindings `[ok]` (no late-loader false positive).
  **Coverage batch 1 (same day):** an evidenced audit of the load-bearing injection path added ~60 reflected members to
  the Catalog (49 → ~124) — `AnimationManager` gained `AnimationLoad`/`RegisterMeshCollection`/`GetPoseTRS` + the
  `gpu*Buffer` fields (re-arm + pose), `PawnManager` its descriptor buffers + `pawnEntries`, the empty `ContentLayer` its
  mesh-buffer + compute-buffer members, and the district Element/Selector/District their level-build members. The report
  validated the lot on 1.30 in one launch (`missing_members=0`) — the self-correcting property: a mis-attribution would
  have surfaced as `[MISSING MEMBER]` on the known-good build.

- **PACK ORDER FOLLOWS HUMANKIND'S MOD ORDER (2026-08-16, verified in-game).** A HAF pack is the content-extension
  of a Humankind runtime module, so packs should load in the SAME order the game loaded their modules — the player's
  own mod order — not an invented alphabetical/base rule. This also retired a dead guarantee: the loader still claimed
  "the base registry loads first, so ENC is protected," but ENC left the `haf_models.json` base slot for
  `haf_packs/ENCReload/pack.json` long ago, so that protection had silently lapsed (zero impact today at one pack, but
  wrong the moment a second pack sorted before `ENCReload`). Fix: read the game's ordered active-module list via
  `Amplitude.Framework.Services.GetService(Amplitude.Mercury.Runtime.IRuntimeService).GetRuntimeModules()` (a `string[]`
  of `Name\GUID\…` in load order; fully reflected + guarded), match each pack to its module (by `moduleGuid`, else
  `module`, else the pack's **folder/file name == the module Name** by convention — computed independently of `modId`,
  since ENC's `modId` is `enc` but its folder/module is `ENCReload`), and sort packs by the module's load-order index.
  `dependsOn`/`loadAfter` still layer on top; an unmatched pack or an unreachable API falls back to alphabetical. No
  pack.json or editor change — ENC maps automatically via its folder. **Verified in-game:** `haf_load_report.txt` reads
  `HK module order: enc #1→ENCReload` (matched its module at load-order index 1, right after vanilla). Critical-review #7.

- **MODEL FACTORY UI clarity + compaction pass (2026-08-16, editor).** Renamed two implementation-leaky labels
  to what the modder actually gets — **"Convert grid" → "Weld & simplify (0 = keep exact)"** (it's glbconv's
  vertex-weld resolution, not a grid; tooltip now points a textured model at "Reduce to ~tris") and
  **"Height-based UVs" → "Height-gradient UVs (untextured)"**; shortened **"Re-spawn after load (borrowed rotor
  fix)" → "Respawn after load"** (the rotor-fix detail stays in the tooltip). Display labels only — the fields and
  registry keys are unchanged, so every existing `pack.json` keeps working. Also compacted the layout: the two
  geometry-reduction knobs share one row; the three shading toggles and the four runtime donor toggles each
  collapse to a single right-aligned row; and both transform vectors render label + X/Y/Z on one line (a custom
  `EditorWindow` defaults `EditorGUIUtility.wideMode` to false, which had wrapped them). Docs synced.

- **glbconv warns on multi-tile / UDIM UVs (2026-08-16, tool).** The OBJ tile-shift normalizes UVs by a single
  integer offset (`floor(min U/V)`), which only rescues a ONE-tile island (the Zeppelin envelope in V 1..2). A
  model that tiles across >1 UV tile (a `.1001-.1005` UDIM camo set) left the other tiles outside [0,1]; the
  single-tile atlas can't wrap them, so part of the skin sampled outside the rect and **silently vanished**. Full
  UDIM consumption stays a deliberately-deferred feature (manual Blender texture-transfer workaround), so this
  doesn't add it — it makes the failure LOUD: a stderr `WARNING` (glbconv stderr surfaces as a Unity warning) with
  the U/V spans + the fix, emitted only when the shifted UVs still reach past one tile. Verified: no false-positive
  on a real single-tile multi-material model; fires on a synthesized 2-tile GLB (`U 0..2`). Critical-review #6
  (source `baker/glbconv/Program.cs`; rebuilt exe deployed to ENCReload `d6017cb`).

- **STATIC bake re-extracts on a changed input (2026-08-16, editor).** The static path's extraction gate skipped
  the whole prep+convert block whenever the OBJ merely existed and 'Reuse extracted' was on (`!reuseExtracted ||
  !haveObj`), so changing the source file, the converter, or a convert arg (grid / strip / reduce / double-sided —
  all of which shape the OBJ) was silently ignored and a stale OBJ re-baked (the "rotation doesn't respond" trap).
  The ANIMATED path already guarded this; the static path didn't. Fix (ENCReload `e85e6c5`): mirror the animated
  path's three busters — `glbconv`/`prep_model.py` mtime, source-file mtime, and a settings fingerprint in a
  `<name>.extract.args.txt` sidecar. No-op when nothing changed. Critical-review #5; editor-verified in-Factory on
  StealthCruiser (tool-newer + args-changed busters both fired on a grid change).

- **MODEL FACTORY rename is a real rename now (2026-08-16, editor).** Editing the Resource-name field of a
  loaded entry and then Save / Save-settings / Bake keyed the ownership rebase + GUID-carry on the *new* name,
  which matched nothing — the rebase early-returned, the carry was skipped, and `Upsert` **added a second entry**
  while the old one and its baked assets orphaned. A rename silently made a duplicate. Fix (ENCReload `170e329`):
  resolve the source by the name the form was LOADED under (`existing[selected]` — the same reliable signal the
  Remove button keys on; null/`<New>` for a fresh or cloned form, so a Clone is never a rename). The rebase +
  carry key on that, so the renamed entry inherits the source's Lab-owned fields + baked GUIDs (Unity GUIDs are
  filename-independent → a no-bake rename resolves in-game with no re-bake); the old entry is dropped after a
  successful Upsert, and a rename onto a name a DIFFERENT model owns is refused rather than clobbering it. Also
  collapses the case-only-rename twin-entry case into one entry. Editor-verified with a `SiegeHowitzersCar` ↔
  `SiegeHowitzersCar2` round-trip: one entry each way, `git diff` of the registry was a single renamed line.

- **DISTRICT selectorGuid guard (2026-08-16, editor).** A re-bake minted a fresh `fxMesh` (delete+create) but
  only *set* `selectorGuid` on selector-bake success and never cleared a stale one, so a selector failure left
  the district Upserting as "Baked ✓" while routing through the scoped path with an old selector against the
  new mesh — a broken district reporting success. Fix (ENCReload `9584b23`): clear `selectorGuid` before the
  (re-)bake so a failure genuinely falls to the legacy path, as the code already promised.

- **DISTRICT CLONE LEAK — critical-review follow-up (2026-08-16).** A full-framework critical review (plugin +
  editor) surfaced that the district axis had the *same* leak class just fixed on the model axis:
  `ResetDistrictSessionState` only **nulled** its runtime `Object.Instantiate` clones (private leaves, cloned
  selectors/output-layers, deep-clone material nodes, the B&W gray albedo), which Unity's unused-asset sweep
  never collects — so every in-session reload leaked a native FxOutputLayer + N cloned FxEvolverMaterials + a
  gray texture per scoped district. Fixed with explicit ownership tracking (never touching `LoadAsset`'d bundle
  assets) and a main-thread destroy queue (the reset runs off-thread via `Sandbox.Load`). In-game verified across
  reloads (`[District] freed N runtime clone(s)`, no district errors).

- **`hideSubPawns` COEXISTENCE — critical-review follow-up (2026-08-16).** The gunship duplicate-pawn hide (keeps
  one pawn, buries the stacked squadron copies) counted per model *type*, not per unit — so a second coexisting
  unit of the same model (yours + an enemy's, or two of yours) rendered **nothing**. Fixed by keying "already
  kept this frame" on unit *position* (a unit's stack shares a spot; a different unit is tiles away). Verified
  in-game with several gunship helicopters on screen at once, each a single clean model.

- **UNIT→ENTRY MATCH UNIFIED — critical-review follow-up (2026-08-16).** Repoint resolved a unit to its entry by
  longest-match on the full `pawnDescription`, but the movement/deploy/state polls used *first-in-registry*
  substring on `coreDesc` (the `_NN`-stripped stem) — so two entries sharing a stem (`Foo_01`/`Foo_02` = distinct
  models) repointed to distinct models but animated/deployed/sounded from whichever sorted first. Fixed by routing
  every per-unit path through one matcher (`FindEntryForUnitDefinition`) that tries the full `pawnDescription`
  first (distinguishes `_01`/`_02`) and falls back to `coreDesc` (never regresses a working bind). Latent for the
  reference pack (no stem collisions) but a real correctness gap for third-party packs.

- **FACING SURVIVES RESPAWN (2026-08-16).** `respawnAfterLoad` units (the helicopters) lost their saved heading on
  load: the ~3-frame post-load `UpdatePawns` rebuild recomputes `FormationAngle` to neutral *after* the single-shot
  facing-restore already fired and closed (non-respawn units like the organ gun kept theirs). Fixed by coordinating
  the two systems — `MaybeRespawnPostLoad` re-arms `FacingPersist` right after each respawn, which re-applies the
  saved angle once the rebuilt unit is loaded + stationary (same frame, no neutral flash; still skips units the
  player is moving, so no crab-walk). Verified: a helicopter saved facing east holds its heading across a reload
  (`[Facing] re-applied army … after respawn`).

- **FORMATION PURE-REPOINT REFORM — critical-review follow-up (2026-08-16).** The catch-up that re-instantiates
  units which spawned *before* a formation override landed only fired for entries carrying dummy data — a
  **pure-repoint link** (points a unit at a formation already in the DB, no authored dummies) was excluded by the
  `dummies.Count > 0` gate, and its "already full?" test compared against `e.dummies.Count` (= 0), so its
  pre-override units kept the old pawn count until a reload. Fixed with a new `Entry.targetCount` (the target
  formation's real `Dummies.Length`), computed in `ApplyOne`, and by including unit links in the reform selector.
  Zero change for ENC (all its entries carry dummy data → same inject/overwrite path); protects third-party packs
  that repoint a unit to a vanilla formation.

- **GAMEBINDING COVERAGE — the army-walk root (2026-08-16).** Critical-review finding #5: the `Presentation`
  Dep was catalogued with *zero members*, so `PresentationEntityFactoryController` — the static army-walk root
  that respawn, facing-persistence, class-scan and the descriptor census all read — wasn't validated. A game
  rename there would silently no-op all four with nothing in the health report. Added it (plus the factory's
  `PresentationArmyEntities` next hop): catalog 46 → 47 types, report clean (`OK — 47 game type(s)`). The
  fragility-plan "make drift loud" template applied to exactly the code the recent respawn/facing fixes touch.

- **AUDIO DEATH/BATTLE GATE (2026-08-16).** Critical-review finding #6: the `_audioOn` poll gate omitted
  `soundDeathFile`/`soundBattleFile` while the loader right below it (and `OnPawnDeath`/`ProcessBattleCries`)
  consume them — so an entry with *only* a death rattle or *only* a battle cry never entered the poll, its clip
  never loaded (silent death cue), and `ProcessBattleCries` re-enqueued the cry every frame forever. One-line fix:
  add both fields to the gate, mirroring the loader's own check. Zero change for ENC (no death/battle entries);
  protective for its built-but-unshipped creature voices and third-party packs.

- **STATE-MACHINE GATE (2026-08-16).** Critical-review #8: `StatePose`/`ProcessAnimStates` ran only when
  `moveAnimId >= 0`, but attacks armed on `attackAnimId >= 0` — so a move-less state-driven model (idle+attack,
  no move clip) armed fires that never animated. Fixed with a shared `ModelEntry.AnyStateRole` predicate driving
  all three gates, plus a guard on the `moving` pose branch so a move-less model that moves falls back to idle.
  Zero change for ENC (all its state-driven models have a move clip); protective for a stationary-turret-style unit.

- **RUNTIME-CLONE LEAKS — critical-review #7 (2026-08-16).** Three more leaks in the district-clone family:
  (1) `InjectHandProp` overwrote `e.handPropLayer` with a fresh `Instantiate` clone on every re-inject (LOD /
  save-load / respawn drops the prop fragment), orphaning the previous native FxOutputLayer — now the old clone is
  Destroyed first (affects ENC's hand-prop units, no visible change). (2) `BuildAdjustedAtlas` and (3) `MakeGrayCopy`
  (the B&W footprint) returned `null` on a `ReadPixels`/`Apply` throw without releasing the pooled RenderTexture,
  restoring `RenderTexture.active`, or freeing the half-built texture — and `TickOne` retries every frame. Both now
  use try/finally so the RT + active are always cleaned up and the partial texture is freed on failure. Normal
  rendering unchanged; verified no-regression in-game.

- **BAKE-SCRIPT SILENT-MIS-BAKE GUARDS — critical-review Tier 3 (2026-08-16, in the ENCReload `Tools/`).** Three
  bake foot-guns that shipped a broken rig with **exit 0** are now loud aborts: (4A) `rig_anim.py` printed the
  rest-fold frame-0 residual (`should be ~0`) but never asserted it — a fold that completes yet leaves a bone
  displaced (the "head off shoulders" class) shipped silently; now aborts on NaN or a residual > 25% of the rig's
  bone scale. (2A) a failed `transform_apply(rotation+scale)` on the conversion path was swallowed with a warning,
  shipping a skeleton ~100× off the mesh; now hard-fails. (4B) `deploy_convert.py` with zero animated parts built a
  StaticRoot-only rig and shipped a static single-bone model; now aborts. Verified: the OrganGun re-baked clean
  (residual `0.000000` asserted OK, rotation+scale applied, `ANIMATED DONE`, no false abort).

- **MODEL FACTORY — Remove flow fixed (2026-08-16, ENCReload editor).** Critical-review #1 + a follow-on: (a) the
  Remove button reset `selected` but not `sel`, so the popup-apply reloaded the stale index on the shrunken list —
  jumping to a different entry, or `IndexOutOfRangeException` when the removed entry was the alphabetically last
  (Clone already reset both). (b) The "delete baked assets?" prompt was a second sequential modal that could be
  missed, and once the entry was gone it could never be re-triggered (orphan assets, no cleanup). Both replaced by
  one `DisplayDialogComplex` on Remove — **Remove + delete files / Cancel / Remove, keep files** — so the delete
  question is always asked once, reliably; deletion still uses the exact `OutputSuffixes` whitelist (never a glob).

- **BATTLE GUNNERY — the Jagdpanzer arc (2026-08-06).** A casemate tank destroyer exposed, one shot at a
  time, that vanilla **never rotates a vehicle's hull in battle** (vehicles aim only via a turret bone slot —
  invalid on custom rigs), and grew the full gunnery chain in a day: **battle hull-aim** (the map bombard's
  aim machinery armed per volley — the eased hull lays on the actual target, `hold=1` waits for the lay);
  the **gun-vs-turret model** in the Animation Lab (a Turret bone *yaws* and classifies the vehicle turreted;
  a Gun bone aims with the hull and only *elevates*); **distance-proportional gun elevation** (user spec:
  raised by range to a configurable max, rising while the hull turns, lowered after the shot); the **muzzle
  dial gone gun-local** (rotates with aim + elevation, now moves flash, tracer AND smoke — a world-space dial
  can't follow a turning hull, and a bone's TRS sits at the breech, not the barrel end); and **post-shot
  facing that settles on the nearest clean facing toward the shot** (v1's yield-on-yaw-change heuristic
  couldn't tell a real order from the choreography's own post-fight reset — graveyarded). Every asset in the
  chain is the game's own; HAF only fixes where and when. See [docs/Turn-Ease.md](docs/Turn-Ease.md).
- **CATEGORY TURN EASE — every unit type turns in character (2026-08-06).** Turn ease graduated from a
  per-model knob to a **game-wide system with per-TYPE defaults** — human / land / turret / hover / ship —
  each classified by **characteristic, never by name** (user rule, enforced twice): capability profiles, the
  game's own `Hover` "ignores terrain" ability, and live azimuth-transform detection for turrets; fixed-wing
  planes are excluded outright (they already fly natural curves — user call). Hover and ship carry their own
  bank (`hoverbank`/`shipbank`: a chopper banks, a ship heels), and precedence flipped to per-model > per-unit
  link > category > global. Getting the *strike hold* to follow the category cost four measured bugs, each a
  different naming-layer trap (an entry dead-end, artillery rendering its LIMBERED variant whose name extends
  the unit's, the servant CREW answering for its gun, and artillery main-gun pawn definitions that never pass
  the addon hook at all) — closed structurally: the slow class scan reads the rendered unit itself and is the
  classification authority, and the hold reads the eased pawn's ground-truth rate off its live turn state, so
  the visible turn and the fire hold cannot disagree by construction. Configured from the Formation Override
  window's **Turn ease defaults** panel (live dial write). See [docs/Turn-Ease.md](docs/Turn-Ease.md).
- **ATTACK TURN — the howitzer pivots, THEN fires (2026-08-05).** A map bombard used to teleport-snap the
  unit's facing and fire in the same instant; now a HAF model with a turn-ease rate **sweeps to the attack
  heading first**, and every observable of the shot — muzzle flash, shot sound, shell, impact, the model's own
  recoil clip — **waits for the barrel** and lands together at alignment. Six iterations to find the real seam,
  each killed by a measurement: the battle choreography (LookAt actions, rotation FSM) is a **no-op on the
  world map** (`StepTurning` runs 0→0 — the snap is `FlipPawnsGrid(Teleport)` stamping the GPU pawn data);
  patching the unanimated-rotation method silently did nothing because **the JIT inlines it** into its caller;
  and a one-shot delay at attack start **raced the snap** and computed zero. The fix rides HAF's own seams: the
  Comanche's ObjectSpace turn ease generalized to every entry, plus three holds keyed off the same
  remaining-turn time — the artillery controller's scheduled launch/hit delays, a deferred
  `TeleportToSimpleAttack` (the muzzle/sound carrier), and the fire clip's clock pinned until aligned.
  Turn ease also smooths ordinary move-order facing for any model with a rate. Same day, two extensions, both
  verified: **vanilla units** get the identical treatment through a Formation Lab link (per-unit rate, resolved
  to the pawn descriptor at load; a link on a Common unit covers its culture-emblematic variants — found when
  the player's ZULU siege howitzers ignored the Common link, by a one-line-per-descriptor render census), and
  **true-bearing aim** — the eased turn exposed that vanilla bombards face a HEX-QUANTIZED angle (one of six
  directions, up to 30° off); the ease target now becomes the real bearing to the target tile while the strike
  plays out, so the barrel lays exactly on the city it shells. The aim then surfaced **three more vanilla
  shortcuts** (2026-08-06, each spotted by the user frame-stepping captures, each verified fixed): the strike
  ran on TWO CLOCKS (dynamic release vs padded schedule — the bang drifted ~0.25 s from the recoil; now one
  shared release timestamp armed before the flip), the attack clip teleported in at a RANDOM PHASE while the
  shell was timed to its literal event time (now deterministic frame-0 playback), and the shell + muzzle smoke
  spawned at the PRE-PIVOT barrel — vanilla captures the muzzle at schedule time, and the pawn's invisible
  transform skeleton never turns with the eased model (now: fire-time recapture + every bone TRS aim-rotated at
  the GetBoneTRS seam while the strike is live). See [docs/Turn-Ease.md](docs/Turn-Ease.md).
- **CLIFF ANTICIPATION — climbing before the edge, not into it (2026-08-05).** Terrain hug's lead point now
  also reads the *ground* ahead: where the terrain steps up, the aircraft gains that height immediately instead
  of rising at the cell boundary, and the engine's own tile-bound altitude catches up on arrival (climb-only —
  anticipating a descent would sink toward the ridge still being crossed). Needed a physics reference and one
  correction found by reading the log rather than the screen: the first probe was a plain downward raycast and
  measured the helicopter's **own army collider**, so it compared unit heights, not terrain; it now uses
  `RaycastAll`, skips units, and takes the lowest hit. Dial: `cliff` in `haf_hugterrain.txt`.
- **TERRAIN HUG — nap-of-the-earth flight, climbing only for the city (2026-08-05).** The helicopter now
  **skims low over open ground and climbs only for built districts**, instead of cruising at skyline height
  everywhere. The engine's air altitude is already terrain-relative (it follows hills for free) but ignores
  buildings — so the model's `position.z` lift is now *subtracted* wherever no built district sits under or
  ahead of the unit, with the probe **leading** along the movement vector so it climbs before the buildings.
  Two measurements replaced two guesses: the map's **tile spacing is derived** from the median
  nearest-neighbour distance between districts (6.93 units on the test map → auto match radius 3.81 = "this
  district's own tile"; a hand-picked radius lifted the unit for every field beside the city), and districts
  are classified by their private **`constructibleDefinitionName`** rather than the always-identical
  GameObject name — which exposed that Humankind renders cultivated tiles as districts too (`Exploitation`,
  `Ruin` are flat; only `Extension_*` carries buildings). Live-tunable via `haf_hugterrain.txt`
  (drop/radius/lookahead/ease + `only`/`skip` name filters). See
  [docs/Donor-Clip-Flight.md](docs/Donor-Clip-Flight.md).
- **TURN EASE — flown turns instead of the facing snap (2026-08-04, same day as the flight milestone).** The
  engine snaps a pawn's facing instantly on a move order; the Comanche now **sweeps** to its new heading at a
  capped rate and **banks into the turn**, composed under the nose-down attitude machinery. Every angle eases
  (180s included) while teleports/battle placement snap naturally — the per-pawn state is position-matched, so
  a jumped pawn simply starts fresh at the target heading. Live-tunable in-game via `haf_turnease.txt`
  (rate/bank, ~1/s poll) — dialed to feel on the first flight. Spotted as a gap by **shakee** on the milestone
  video within minutes of posting; built and verified the same evening. Per-model Factory fields are the
  planned graduation. See [docs/Donor-Clip-Flight.md](docs/Donor-Clip-Flight.md).
- **DONOR-CLIP NATIVE FLIGHT — the donor's own animation on our rig (2026-08-04).** The Comanche now flies with
  the donor gunship's **complete original animation** — hover bob, main rotor flat on the mast, tail fan spinning
  in its own **canted** ring — driving OUR baked mesh natively (`useDonorClip`, now a Factory checkbox). Cracked
  with instruments, not guesses: a `[Rest]` skeleton dump (donor rigs keep ALL rests identity; ours carried the
  glTF -90°X on bone 0 and the facing rotation on Root — each **conjugates** every animated descendant, because
  the engine composes clips ON TOP of rests) and a `[DonorAxis]` decoder that read the donor channels straight
  from the GPU records (ch2 main = pure local-Y spin ~18°/frame; ch3 tail = pure local-X ~36°/frame). The fix is
  two-sided: the plugin **rebases the injected skeleton at registration** (ancestors → identity rests with world
  positions preserved — and it MUST run before `AnimationManager.Apply`, which snapshots BoneInfos into the GPU;
  leaf rotor bones keep their orientation), and the Vehicle Lab **authors the axle frames** (main-rotor bone
  local Y = mast, tail-fan bone local X = the canted fan axle). Five failure modes catalogued on the way
  (index-shifted channels, rolled axis, orbiting rotor, vertical loop, stale-rig rebake) — the full contract
  and catalog: [docs/Donor-Clip-Flight.md](docs/Donor-Clip-Flight.md). Plus a live `haf_rotortrim.txt` dial
  (constant BR-slot tilt, re-applied to live pawns ~1/s, no relaunch) kept inert as a finishing tool.
- **A HELICOPTER WITH ITS OWN SPINNING ROTORS — and the four-mechanism ghost hunt (2026-08-03/04).** The RAH-66
  Comanche now flies with **its own main + tail rotor spinning** (Vehicle Lab Rotor/Tail-rotor roles → continuous
  bake) instead of borrowing the donor gunship's. Getting there uncovered — and defeated — FOUR stacked mechanisms
  that together were the old "a donor's rotor can't be removed" wall: (1) gunship-class units spawn a **squadron
  of pawns** via the air hardcode (formation dummies don't cap them) → stacked copies of the model; fixed by
  keep-first-hide-rest (`hideSubPawns`); (2) our own `respawnAfterLoad` **leaked live sub-pawns** per attempt →
  off for own-rotor models; (3) one leaked pawn kept the **pre-injection donor cache** → the cached-struct repair
  (SRCFIX); (4) the last ghost — a translucent rotor that survived crushing every vertex of every ContentLayer,
  every pawn sweep, and a full renderer census — was **not geometry at all**: the donor's Mecanim-event **VFX
  billboard**, a 2D rotor sprite (the user's "it has no depth" observation cracked it), dropped by the July-era
  `silenceDonorVfx` flag. One registry flag; four hours of elimination to learn which one. The live **ghost-bisect
  tool** (file-driven in-session vertex surgery: crush/restore/census, no relaunches) ships from the hunt.
  Planned: a per-NAME VFX filter (`silenceDonorVfxNames`) to drop only the rotor sprite while keeping other donor
  effects, and a `moveTilt` nose-down attitude while moving (wired, dormant).
- **HAND PROPS — a weapon on a custom skeleton (2026-07-19).** The Combine soldier **carries a textured M60**,
  gripped correctly through idle, run, combat stance, and sustained fire. The donor (a vehicle) has no weapon
  slots, so the plugin constructs the pawn fragment itself and glues the Prop-Lab mesh to the injected skeleton's
  hand bone — with a surgical GPU-descriptor patch (the naive full rebuild scrambled other units), a per-tick
  repaint of the prop's own atlas on a private layer clone (Amplitude streams weapon textures and resets the
  material), and an always-stamped import-angle override (the baked angle field doesn't survive the mod bundle —
  the engine's `-90°X` class default silently tipped every prop until neutralized). Authoring: bake in the Prop
  Lab (now with per-prop saved recipes), pick it in the Animation Lab's **Hand prop** combobox, done.
- **STATE-DRIVEN characters — idle / run / after-move / combat stance / attack fire (2026-07-19).** The Combine
  soldier **idles standing, RUNS while moving, holds a weapon-raised COMBAT STANCE while its army is locked in a
  battle, and fires its ATTACK animation when it actually shoots** — five clips per model, switched live by the
  runtime (a ~20×/s state poll + per-pawn pose selection on the proven Pose0 slot; priority attack > move >
  after-move > combat > idle). The attack trigger is a hook on the game's own per-pawn ranged-fire sequence, so
  every battle volley animates the exact shooting pawn; an **Attack repeats** knob loops a short recoil-pop clip
  into sustained automatic fire (the soldier's 0.17s `shootAR2s` × 18 ≈ 3 s of fire, runtime-only — no re-bake).
  Configured entirely in the Animation Lab: a **State-driven** toggle with **Idle / Movement / After-movement /
  Attack / Combat-idle** clip pickers; all roles bake against **one shared skeleton** in a single Blender pass
  (every clip rebaked against the primary clip's frame-0 rest — per-role rests would displace the non-primary
  clips; single-frame stance clips are auto-padded so Unity's importer can't drop them). The bake-side war story:
  Blender's bone rename only syncs the *assigned* action's curve paths, so dormant role clips exported as frozen
  statues until the paths were patched explicitly — caught by byte-level pose-data analysis, fixed, and guarded by
  a tool-version cache-buster.
- **A HUMANOID character — a full 62-bone rigged soldier (2026-07-18/19).** The Combine soldier replaces a vehicle
  unit: right-sized, standing, head on his shoulders, **turning with its movement**, idling on his own baked clip —
  the first true *character* through the pipeline (props and machines came first). Getting him there built the
  **raw-rig conversion**: auto-rigged models whose clips *assemble the body from a scrambled rest via location keys*
  (which Amplitude, rotation-only, can never play) are now **rest-normalized and visually re-baked** at bake time —
  the assembled pose becomes the rest, the whole clip is re-derived as pure rotations (in-bake verified to ~1e-4),
  the export folds units/rotation/scale into the data, collapses no-op roots, and renames bones topologically
  (Amplitude sorts alphabetically and requires parents before children). A **litmus rig** (12-deep chain of cubes,
  `Tools/make_litmus.py`) proved the runtime renders clean rigs perfectly. Also discovered en route: the game turns
  pawns through a procedural **bone-rotation layer** — the plugin clears it only for artillery models and ignores
  vehicle donors' phantom wheel-spin slots. *(With the clean rig, the unit's fired-drone projectile also displays
  again during attacks — the fully working unit: stand, turn, idle, launch.)*
- **Animated custom models — a first, one-click.** A quadcopter drone injected onto a land unit renders full-size,
  textured, and **spins its own propellers from its own baked animation** — for any number of instances. Tick
  **Animated**, press Bake.
- **A wheeled vehicle with its OWN spinning wheels (2026-07-24).** The Ehrhardt armored car (Era5) replaces the
  Armoured Car — a purpose-made *skinned* rig whose **four wheels spin in place while it drives and are still when
  parked** (state-driven: Idle = a held frame, Movement = a spin slice). En route it pinned down a nasty engine
  trap: on the legacy path a **rotating** bone flings off in-game (idle fine, movement flings) because the
  metre→centimetre FBX export leaves a **×100 sandwich** Amplitude's TRS composition mangles — the same mechanism
  as the soldier's head. The fix is **Convert raw rig ON + Fix 100× OFF** (cancels the ×100 at export), which
  overturns the old "clean rigs skip convertRig" rule for any rig with a spinning part. It also grew a hands-free
  **Auto-ground (sit on terrain)** bake toggle — drops the tyres to the skeleton origin, self-correcting and
  **size-proof** (no manual height dial, stays grounded across Size changes). Extracted from an Unreal "Game
  Template" (Fab).
- **The rotation-only barrier is DEAD — true bone TRANSLATION plays in-game (2026-07-25/26).** Decompiling the
  runtime proved the clip format supports `RotationTranslation` (vanilla tank treads use it); the "rotation-only
  law" was our own bake's strip. The opt-in **`Keep bone translations`** flag carries authored slides through the
  bake — first verified on a sliding test bone, then shipped as **the M114 howitzer's REAL kickback**: fire, the
  tube slams back and glides home, barrel lowers, shell loads, aiming raise — the animator's complete cycle,
  finally rendered (multi-segment recoil windows with per-segment speed steps: `442..530,305..441/2`). En route,
  a decade-class root cause fell: a sentinel value placed a helper bone at 10⁹ units, collapsing bone chains via
  float32 cancellation — the origin of every NaN import warning this pipeline ever produced.
- **Moving caterpillar tracks — path-instanced rigid links (treadize, 2026-07-26).** Mark a tank's tread loop
  **C (Caterpillar)** (+ barrel **G**) in the Vehicle Lab and it becomes a real rolling track: the link pitch is
  measured off the cleats (autocorrelation), the loop path is built as the classic *belt around pulleys* from the
  wheel centers + measured band radii, the mesh is cut into **half-link cells at the cleat gaps — one bone each,
  no skin blending** — and every link rides the path with advance = exactly one link per loop (invisible restart,
  tread ≈ sprocket surface speed). Seventeen revisions of blended-skin approaches lost to the eye's verdict —
  "molded links bending = slack" — before rigid instancing won; the full post-mortem lives in
  [Animation-Pitfalls](docs/Animation-Pitfalls.md). Runs in-game (after a five-defect debugging chain); a remaining
  idle micro-twitch is the open polish item.
- **A turret that AIMS at the target (turretize, 2026-07-24).** The armored car's turret now yaws to track the
  enemy — by hijacking the game's OWN aim: the engine streams a heading angle into a `PawnEntry.BoneRotation` slot
  that lands on an invalid bone index for injected models, so we retarget that slot to the turret bone and the
  engine's aim math drives it (no per-frame trig). Runtime-only (**Turret bone** + **Turret aim axis** in the
  Animation Lab, Save + relaunch). The aim axis is per-model — yaw for a turret, and the *same* knob gives **pitch**
  for a future mechanized howitzer/artillery barrel to elevate at range.
- **Fire-on-attack — a model that animates when the unit *fires*.** Tick **Fire on attack** and the baked clip plays
  **once, on the combat action**, not on a loop: the model rests, then plays a single pass the moment the unit attacks and
  returns to rest. Proven with a **howitzer whose barrel elevates only when it bombards** — the plugin hooks Humankind's
  own combat event bus, matches the firing unit to the injected model, and triggers one playthrough.
- **First-instance rotor fix.** The engine draws the *first* borrowed-rotor pawn of a model, at the moment it's **created**,
  with its rotor ~1 unit low (a spawn race — every later instance is fine). Ticking **Re-spawn after load** makes the plugin
  watch for any such unit appearing — on a save-load, built in a city, or dev-spawned — and near-instantly re-run the game's
  own pawn rebuild (`PresentationUnit.UpdatePawns`) on it, a presentation-only refresh (no unit touched) that clears the low
  rotor. Applied to every instance as it appears (one brief flicker each) so a buggy one is never missed. Opt-in per model;
  the re-spawn delay is tunable in the plugin cfg (`Factory/RespawnDelayFrames`, default 1) for slower machines.
- **Freeze the donor's motion.** A *static* model riding an animated ground/hover donor inherits the donor's idle/move bob;
  **Freeze donor animation** pins the donor's pose so a rigid model (an airship) holds still while it still glides
  tile-to-tile — applied across *every* instance the same way animated models are (descriptor-matched + skeleton-forced).
- **Borrow the donor's animation — including *multiple* moving parts.** A model rides a donor unit's rig; injection can't
  *remove* a donor's animated sub-part (a rotor), but you can turn that into a feature: **strip your model's own rotor(s)**
  and the **donor's spinning rotor shows through**. The donor helicopter has *two* rotor bones (`Helix` main +
  `Helix_back` tail), so stripping both the Comanche's main *and* tail rotor gives it a spinning main rotor **and** a spinning
  shrouded fantail — two borrowed animations on one static model. Or give the model **its own** clip.

## Districts

- **THE DISTRICT BAKE: 39 s -> 3.6 s (2026-11-02, "baking is extremely slow").** Measured first, with one wall-clock line
  per district step (the Factory already printed its own) and a split inside the scoped selector: of a 39.0 s reactor bake,
  35.8 s sat in the scoped selector's four walks over the footprint template, which attempted 565 `TryLoadFx` loads.
  The SDK caches by GUID, so the cost was in the wrapper: `DistrictBaker.TryLoadFx` found the loader's type by
  scanning every type of every loaded assembly, then reflected its method list, on every call (about 60 ms each). The type
  and the method are now resolved once per domain (`FindType` caches; a domain reload clears it with the assemblies), and
  the step takes 0.5 s, the bake 3.6 s. The timing lines stay in the Console (`[District] <name> timing: ...` and
  `[ScopedSelector] <name> timing: ...`); what is left is Unity's own asset writes and imports on its main thread.
  Review separates wrapper attempts from actual SDK calls (null/zero GUIDs never invoke it), emits selector timing on
  failure, and reports the window's total through backup and cleanup/rollback on every exit. The original measurement
  above predates those complete timing boundaries. Isolated Unity checks cover late assembly loading, cached type
  identity, actual SDK-call counts and failed-bake summaries; all six district geometry/asset cases remain green.
- **THE DISTRICT DRAWS THE BAKER'S FRAME UPRIGHT (2026-11-02).** Since the static frame unified on 2026-09-12 the Factory
  bakes every static model in the baker's Z-up frame (the unit prefab stands its mesh up with a 270° X turn), but the district
  wrapper, written in August against the old auto-aligned output, took that mesh as Y-up and leveled, clipped, plinthed and
  drew it on its side - the breeder reactor's first bake since August lay flat with its domes pointing sideways, and no
  Rotation offset could stand it up (the roll turned it about the vertical instead). The draw-time rotation the window writes
  into the FxMesh and draws in its preview (`DistrictFactoryWindow.ComposedImportAngles`) now composes the frame's stand-up
  turn - `(-90, 0, 0)`, the FxMesh default the game's own Z-up district meshes are drawn with - between the registry's legacy
  import angles and Facing, so a Y-up glTF/FBX stands as authored at Rotation `0,0,0` and the Rotation offset means what it
  means in the unit Factory (pitch, heading, roll). Entries dialed before this re-bake into the new frame and may need their
  Rotation re-dialed once (the Oracle temple's `0,-90,-90` was dialed against the old frame).
  Review also fixes composition: added parts and their copies now stand in that same frame before their own facing,
  grounding and placement, with normals and tangents rotated alongside the geometry. Three asymmetric composition
  regressions failed before the fix; all six district-frame cases pass in isolated Unity with the real SDK.
- **STRATEGIC MESH FOOTPRINT + scoped-path migration (2026-08-15).** A district's zoomed-out strategic footprint is now
  its **own 3D building**, not a flat decal. The strategic fade turned out to be a **per-element GPU render-feature gate**
  (`FxEvolverMaterialLevelBuildElement.RenderFeatureSelector.SelectionFlags0`), not a camera swap — zeroing it (AlwaysEnabled)
  keeps the mesh drawing in every zoom band. On top of it: **black-and-white when zoomed out** (bind a greyscale albedo
  keyed to `RenderFeatureProvider.ComputeRenderState` of the *Topographic* band) and **flatten to a sheet** (a `size.y`
  multiplier — vertical placement is terrain-owned, so a "lift" was a proven dead end). All five settings are authored
  **per-district in the District Factory** (`footprintMesh`/BW/Flat/FlatHeight/HideDecal), falling back to the plugin
  config. Any district **migrates onto the scoped render path with one Bake** (`BakeScopedSelector` clones a
  single-building footprint template, swaps in the district's FxMesh, keeps the decals → a data-authored
  `CityMapSelector`), retiring the legacy isolate/repoint route. **Two custom districts now coexist independently**
  (breeder reactor + a Greek-temple Oracle in one game, each with its own texture + footprint) — which needed a
  per-district `ScopedState` refactor *and* moving the driving calls inside the per-district loop (they had run for the
  *last* district only). Composed **grove foliage** rendered partially (255 sub-particle cap → raise
  `DistrictMeshDensityBoost` to 32) and solid (opaque borrowed material → flip it to alpha-cutout, `_Mode=1` +
  `_ALPHATEST_ON`). Also fixed early in the session: the reactor's long-hunted "center rock" + ground twitch were
  **grafted footprint decals**, not terrain (filtered in `GraftFootprint`). Full write-up:
  [District-Dedicated-Visual.md](docs/District-Dedicated-Visual.md).

- **FOUNDATION PLINTH — planting on a cliff (2026-08-09).** A district on a coastal cliff/uneven tile
  overhung into empty air (the breeder reactor floated off the ledge). A bake-time **Foundation depth** knob
  now extrudes the building's footprint **straight down into the earth** (true world −Y, taken in drawn space
  post-rotation so it's independent of the model's import angles, then inverse-rotated back) as a solid
  concrete plinth — four walls + a floor, wound outward, cap omitted under the building. Districts render one
  atlas, so the plinth needs concrete *in* it: `AppendConcreteStrip` grows the atlas set by a fresh strip
  (noised grey albedo / neutral normal / rough concrete), slides existing content down and remaps the mesh UVs
  — **no existing texel is overwritten**. Purely bake-time: the runtime still gets one FxMesh + atlas. Two
  preview fixes rode along: re-point the preview material after the strip rewrites the atlas asset, and frame
  the camera on the **above-ground** building so plinth depth doesn't shift the view center. The health panel
  also stopped false-warning "typo" on **base-game (`Extension_*`) targets** — their definitions live in the
  game, not the project, so it stays silent (only a non-namespaced miss is a real typo). Verified in-game on
  the reactor's cliff tile. **Known limit**: a Z-fight shimmer where the plinth meets the building's own walls
  at map distance — measured to be **depth-buffer precision** (far from world origin under a huge far plane),
  not geometry; a small gap is invisible to the buffer and a large one shows a visible slot, so it's deferred
  with the shape intact (the fix path is to inset the plinth behind the building wall so a depth-beating gap
  hides).
- **HEXAGON SCULPTING — the raised platform (2026-08-09).** A district carves a raised terrain plinth
  (`UpdateHexagonSculpting` → `HexagonSculptingDefinition` → `ApplyHexagonSculptingDefinition`); a custom
  wonder's cell is empty, so the Oracle sat flat. The **fourth empty-cell fix**: a postfix forces a chosen
  index — per-entry Factory **Footprint** field + global config + a `haf_hexsculpt.txt` **live dial** (re-carve
  without relaunch, cycle ~40 shapes fast). Measured which shape to use: most districts resolve to `None`; the
  raised plinth belongs to the **emblematic quarters** (`Extension_Era1_OlmecCivilization` →
  `EmblematicAndCityCenter26`). Verified in 3D on the Oracle. Two honest limits documented: the **preview can't
  show it** (runtime terrain deformation, not baked geometry — judged in-game like PBR shading), and the raised
  platform is **not** the top-down **strategic-zoom footprint** (a separate render-mode path, still open).
- **GROUND MATERIAL — the maintained field (2026-08-08).** A district paints the terrain under it via
  `UpdateGroundMaterial` (a `(Biome × affinity)` → `GroundMaterialDefinition` resolve); a custom wonder's
  affinity has no row, so the Oracle stood on bare desert. The plugin postfixes the resolve and **forces a
  chosen ground index** — the game's own blended terrain paint, not a flat mesh. It's a **per-district** field
  in the Factory (dropdown of the game's vocabulary — grass / paved / sparse), with a global config fallback.
  Verified: `Prairie_Grassland` under the Oracle's temple and grove — the same empty-cell insight as the wonder
  visual, applied a third time, now to the terrain layer. The Factory **preview textures its tile with the real
  terrain image** — extracted from the game's shared `DefaultTextureAtlas` (resolve authoring data → atlas +
  element GUID → `GUIDToIndex` → `GetElementData` UV rect → crop the page tile → PNG per material), plus the
  material's true colour as a fallback — so the terrain-paint choice reads as real grass/pavement/sand before
  launch.
- **DE-ENC — framework filenames dropped the pack prefix (2026-08-08).** HAF is a universal framework, so its
  registry and tuning files shed the `enc_` badge of one pack: `enc_districts.json` → `haf_districts.json`,
  and likewise `haf_models` / `haf_formations` / `haf_sounds` / `haf_props` and the live-tuning `haf_*.txt`
  dials (177 references across 35 files, both repos + the git-tracked backups + the deployed data). The pack
  itself keeps its identity — `haf_packs/ENCReload/`, `pack.json`, its own skins/sounds — because that name is
  the pack, not a prefix.
- **DISTRICTS GO MULTI-INSTANCE (2026-08-08, verified with a second reactor).** A critical review of the
  district axis found its one architectural flaw: each registry entry held ONE component slot, overwritten by
  whichever district instance last refreshed — build the same district in two cities and ownership ping-ponged,
  only one tile showing the custom model. Fixed by splitting targeting from assets: each entry now tracks a
  **list of live instances** (added per `UpdateLevelBuild`, pruned via fake-null when razed) while the private
  leaf, layer clone, and texture bindings stay **one per entry, shared by every tile** — a leaf is just a
  material, and vanilla's shared selectors serve many channels the same way. The same review also flattened the
  per-frame hot path (cached reflection handles, cached texture bind slots — twenty districts now cost what two
  used to) and collapsed a drifted hand-rolled copy of the session reset into the canonical one.
- **SURFACE MAPS GO PER-ENTRY — the reactor regression (2026-08-08, same day).** The stability pass had bound
  flat neutral surface maps on *every* custom district; the temple then earned real baked maps, but the Breeder
  Reactor silently kept the neutrals — which turned its verified look (albedo over the donor silo's vanilla
  maps) into chrome domes and near-black walls, unnoticed for two days until its city was next visited. Fix,
  verified on both districts: entries with baked normal/rough atlases bind them; entries without keep the donor
  material's own maps. Lesson: a shared-code change verified on one district is not verified on the axis.
- **THE REVEAL-RAMP LEVER — wonders load complete (2026-08-08, same day).** Every session load replayed the
  bottom-to-roof level-build reveal on the custom wonder — vanilla plays the same ramp, the loading screen just
  hides it, and our swap necessarily lands after the screen lifts. Racing the loading screen was **falsified
  twice** (silent deadlocks — reaching for the render context from a plugin Update tick during the load
  sequence hangs the game with sync AND async loaders; LAW: never before `distFxManager` is tracked). The
  answer was a field dump away: `FxEvolverMaterialLevelBuildElement.fadeInOutMode {Stepped, Smooth, Instant}`,
  the appearance transition itself, encoded per element into GPU data. The wonder-path private clone sets
  **`Instant`** before its first Load — the temple stands complete the moment the tile renders. Open refinement:
  an `UpdateLevelBuild` event capture to keep the `Stepped` ceremony for wonders genuinely completed mid-game.
- **NATIVE WONDER VISUALS — the empty-cell revelation (2026-08-08).** One day after shipping, the Oracle's
  donor-district hack died of obsolescence. Three donor swaps failed in a row (Holy Site: bare tile; Natural
  Reserve: swap landed but drew nothing visible), so instead of donor roulette the visual-resolution chain got
  decompiled — and the "mod can't extend this" verdict of July collapsed: district visuals resolve through
  **criteria-matrix databases** whose rows are **plain datatable elements**, and completed wonders key their
  model **by wonder name** in a dedicated `ArtificialWonder` database. A `[RepoDump]` launch delivered the
  punchline — *our wonder's name was already indexed there, with a NULL guid*. July's `material 0,0,0,0` was
  never a dead end, just an **empty cell waiting to be filled**. Now `[WonderRow]` fills it (Temple of Artemis
  material as zero-bake proof + loaded template), the walker sources its swap template from the cell, and the
  proven isolate machinery does the rest: the Oracle renders its custom temple through the **game's own wonder
  pipeline** — native affinity, no donor anywhere, and the vanilla **bottom-to-roof level-build reveal** plays
  on the custom mesh after a reload. Donor laws measured en route (building-model + culture-agnostic families
  only; scatter families draw wrong; repository-fed families have no inline leaves) are kept in
  [docs/Wonder-Spike.md](docs/Wonder-Spike.md) as history.
- **THE ORACLE — first custom Artificial Wonder, shipped & announced (2026-08-07).** A Sketchfab Greek temple
  became a fully playable custom wonder in one arc: the district swap machinery carries `ArtificialWonderDefinition`
  unchanged (donor = a renderable district affinity; the *designed-for* native wonder affinity was measured a
  dead end — scaffolding-only material family, zero swappable leaves). Stability took a same-day triad, each
  mechanism measured: **streaming opt-out** (the private layer clone nulls its mid/hi-res material GUIDs so the
  reduction system can't stomp the injected albedo), **neutral surface maps** (the donor's bricks no longer bleed
  through), and a **session reset from the `Sandbox.Load` postfix** (save-reload had been re-pointing onto a
  corpse leaf → empty tile). Then the temple got its marble: **normal + roughness atlases baked with the albedo
  pack's exact rects** (the walls' albedo is pure white — the beauty was in the surface maps all along), area-average
  downsampling (a single bilinear tap aliases dense normals into rainbow static), relief calibrated into the data
  so preview and game agree. Card/small/tooltip portraits ride the standard UIMapper `Images` slots. Announced on
  Discord the same evening. See [docs/Wonder-Spike.md](docs/Wonder-Spike.md).
- **DISTRICT TEXTURES — the nuclear plant arc (2026-08-06).** Replacing the Breeder Reactor's model (a
  Sketchfab site-plan plant) turned one swap into three capabilities. (1) The **District Factory grew an
  embedded preview pane** — the baked mesh, textured, on a tile-sized ground square at the true in-game
  surface level, import angles live — after its first version *hid* a grounding bug by anchoring the ground
  to the model's own bottom. (2) That bug (the plant surfaced only its containment domes) exposed that the
  game plants the mesh by its origin and nothing re-grounds a rotated bake — the district bake now
  **auto-levels**: vertices shifted so the model lands lowest-point-on-the-surface *with its import angles
  applied*, any rotation combination stands level. (3) **Districts finally wear their own texture.** Three
  weeks of flat-shaded custom districts ended with two measurements: the district building layer is a
  **full-texture layer** (no atlas manager — leaves sample the layer material's bound sheet through mesh UVs,
  which is why an unbound custom mesh wore *patches of the culture's building sheet*), so texture is a
  per-layer binding — and `FxComponentRenderer.GetLayerIndexAddItIFN` **registers any output layer handed to
  it**. So the private leaf now brings a **private clone of the whole FxOutputLayer**: the game registers and
  loads it itself during the leaf's own Load, and the plugin binds the baked albedo on the clone's runtime
  materials. One tile, exact UVs, zero effect on every other building. A rect-painting design targeting the
  atlas manager was built first, falsified by the trace, and never shipped. See
  [docs/District-Visuals.md](docs/District-Visuals.md).

## Authoring tools

- **The `.fbx` door finds a colour texture the FBX does not name, and asks where the textures are (2026-12-29).**
  Reported on a bought Sd.Kfz. 251 half-track: the Model Cutter showed it flat grey, with `Sdkfz251_Base_color.png`
  in the folder.
  - **The cause, read from the seller's `.blend`:** in all three materials the colour picture goes through a Mix node
    (with `*_Mixed_AO.png`) into Base Color. Blender's FBX export writes a picture wired straight into a socket and
    nothing else, so the FBX names the normal, roughness, metallic and opacity pictures and no colour. Blender's own
    import of that FBX is flat grey too, and the reader is held to Blender.
  - **The rule is the door's, not the reader's** (`editor/FbxConvert.cs`: `FindBeside`, `ColourFor`, `ColourBase`).
    The model the reader builds is unchanged and still Blender's. The door gives a material without a colour
    texture the picture that lies in the folder of one of its other textures, named as that texture starts plus a
    colour word. It is applied where a pick is applied and is not kept in the sidecar.
  - **The question at the first conversion** (`FbxConvert.WantsFolder`, `FbxDoor.AskFolder`): asked before anything
    is written when no copy exists yet and a material's colour is still not known.
  - **The opacity.** The half-track's `Decal` has an opacity picture and no colour: its written base-colour texture
    held white and that alpha, with the flat grey as its factor. A pick replaced the texture (opaque) and kept the
    grey factor (20% darker). Now the colour goes under the opacity (`UnderOpacity`) and the factor turns white.
    None on such a material now restores what the FBX gives (it took the opacity out before).
  - **An independent review before the push found nine things, fixed in a second commit:** a texture the FBX
    names for another slot taken as the colour (`Hull_Specular_Color.png`); a shorter name matching another set
    (`Wheel_Albedo` for `Wheel_Front_Normal`: the texture's name must now go on with a map word, `OfSet`); a texture
    name with a character a path cannot hold failing the read; the lost-opacity line never reaching the report (now
    a WARNING line); a 16-bit PNG picked over an opacity left BLEND without it; a found picture's own alpha
    replacing the FBX's opacity; None removing the opacity; a texture in a drive's root listing the current folder;
    and the same picture in two folders chosen silently (now not told apart).
  - **A second review, of that fix commit, found eight more, fixed in a third:** a kept pick gone stale on a found
    row left the copy flat while the report named the picture; a 16-bit PNG with an alpha channel replaced the
    opacity without a word; a part's pick stayed opaque when its material's row had lost the opacity; the folder
    search read the FBX's names through `System.IO.Path` (a `|` failed the conversion once the search ran inside
    it); a single letter counted as a map word anywhere (`Wheel_R_Normal` took `Wheel_Albedo`); "nothing to do" was
    said over a row whose picture lay there unused; two spellings in one folder, and a damaged twin next door,
    were refused as a tie; the dialog said a damaged found picture twice and put its warnings last, past the cut.
  - **A third review, on the open pull request, found two more, fixed in a fourth:** **Texture folder…** did nothing
    for a colour the door had found itself, so a seller's `4K Texture` folder could not be chosen over `Texture` (a
    folder the user picks now wins over a found colour, never over a pick, and never at the cost of the opacity); and
    names that end in a size, a UDIM tile or a short code (`hull_diff_4k`, `Hull_BaseColor.1001`, `T_Tank_BC`,
    `T_Tank_D`) were not recognised, so the question at the first conversion could not be answered (`WithoutEnding`).
  - **Measured on the half-track** (outside Unity, the same code): three of three colour pictures found, 1.4 s,
    the decal picture equal to `Decal_Base_color.png` with `Decal_Opacity.png` as its alpha, a Blender render of the
    copy equal to the render of a copy with the three files picked by hand, apart from one pixel by one level.
    Not seen in the Cutter's window; the dialog is compile-checked, not shown on screen.
  - **Tests:** `Tests/FbxConvertTests.cs`, 49 to 87; the plants and what is not covered are in `docs/Testing.md`.
- **Vehicle Lab, Rigid links: the wheels can set the track's pace; a roller under the belt's line is passed over
  (2026-12-07).** Reported on the T-28 right after its faces were fixed: "the tracks even at highest speed are moving
  at a snail pace", and with a crop of a return roller, "there is also something weird going on at some of the wheels".
  - **The pace, measured from the Generate's own log.** The dial's link is the log's `physical link 0.202` (not its `link pitch 0.166`), loop 34.60, speed dial at 8: the
    dial asks 8 quarter links = 0.404 per spin cycle, 0.402 once the loop is fitted to whole cycles (86, 1,290 frames).
    The same log: drive wheel d=1.66, so its rim travels 5.2 per cycle at -360 degrees; the road wheels rolled at the
    belt's pace (-60), the sprocket, the idler and the eight return rollers at the dialed -360. Thirteen to one.
  - **The fix is a choice, not a wider dial:** `treadpace=wheels` (the Lab's box *Tracks keep pace with the wheels*,
    recipe `treadFollowWheels`) sets the advance per cycle to pi x the drive diameter x |Spin degrees| / 360, fitted to
    whole cycles, never slower than the dial's first step. T-28: 6 cycles, 90 frames, 5.185 per cycle against a rim of
    5.201. Absent, every recipe keeps its pace. The dial's unit is the molded link, so its top means a different
    speed on every model; the rim does not.
  - **The roller, read from the generated file.** The link bones' rest places double back twice per side: links 4-6
    at x 5.7 and links 18-20 at x -3.4, the first and the last of four return rollers. The belt path is tangents and
    one-way arcs round the wheels in order; a roller under the line between its neighbours' tops gives a turn just
    under zero, which the arc reads as just under a full round. Left out of the path (the longest turn first), the
    loop is 31.11 instead of 34.60 and no link doubles back; renders of the wheel-paced file at frames 7, 40 and 67 and of the dial-paced one at 100 show the top run
    lying over all four rollers.
  - **Checked both ways.** The recipe built from the Lab's own names files reproduces the user's `_Spin.glb` byte for
    byte before the change. After it, the C# rig and Blender write the same bytes for the T-28 at both paces and for
    three new drill fixtures. Of the six saved recipes with tracks five are byte-identical; the Jagdpanzer had the
    same loop behind its skirts (27 -> 25 links). Numbers and what is left open:
    [Testing](docs/Testing.md#rigid-links-at-the-wheels-pace-and-a-roller-under-the-belts-line),
    [Review Backlog](docs/Review-Backlog.md#vehicle-lab--rigid-links-pace-and-the-roller-rule-left-open-2026-12-07).
  - **Review of the PR (2026-12-08, two reviewers; Blender and C# equal on all 60 comparable fixtures of theirs).** What
    they found was in both implementations. (1) A rigid-link belt ran ONE circuit per clip whatever the clip's length:
    with the wave rock's 120 frames over a 45-frame circuit, 38 % of the wheels' pace. The belt now runs the whole
    number of circuits nearest the pace it was asked for, one per spin cycle at most. (2) The ground wheels rolled
    against each track's own cycle count while the clip took the largest: two tracks rounding to 2 and 3 cycles put
    the wheels at 1.5 times the belt. They roll against the advance as keyed. (3) "The drive wheel" was the largest
    cluster of the vehicle, a roof part marked Rotor included; the pace reads the tread's own front and rear wheel.
    (4) A small road wheel short of the band made the roller's loop from below; the rule covers road wheels, never
    the two carriers. (5) A Lab window open across the update would have shown the box ticked on an already loaded
    old recipe (the window's default was on, the recipe's off). (6) My numbers "0.33 a cycle on a 0.166 pitch" were
    wrong: the dial's unit is the 0.202 link, 0.404 asked. (7) No test pinned that the belt moves at the pace: a belt
    standing still passed. The fixes leave the T-28's file and all six saved recipes byte for byte as the first push
    made them.

- **The Model Fuser turns a deck authored facing down, also where it lies below the belly line (2026-12-01).**
  Reported on the brig fused for the Bomb Ketch, with the Vehicle Lab's preview: "something seem to have gone wrong
  in the fusion step as the deck has become transparent".
  - **Cause.** The deck is see-through in the download. Its faces point down, and all 30 materials of the file are
    double-sided, which hides it in a viewer. On a grid of 0.25 the deck part shows its back to a ray from above on
    991 cells in the split file and on the same 991 after the fuse. The fuse is meant to turn such a deck and kept
    it. The sheet reads `volume agreement +0.96 thickness +0.0082, inside-out score +0.90, level -1.00 at y 4.51`
    under `belly height 7.45`. The volume would have kept it as well, but its thickness is under the 0.01 gate, so
    it does not judge; there is no twin; the rule for decks of 2026-09-20 covers a sheet already facing UP; and the
    last resort, the radial score, reads a face pointing down below the belly line as pointing away from it. It is
    the frigate's gun deck of 2026-09-20 the other way round.
  - **Ruled out first.** The weld (the report's `weld:` line reads 0), mirrored parts (no node of the file has a
    negative scale) and a deleted skin (the marks hold no X). Master's fuse run outside Unity on a copy of the files
    gives the Fuser's output byte for byte.
  - **The rule.** A level sheet facing down, above the model's floor, that the score would keep is asked face by
    face, at the centroid, against the whole model. Nothing over the face and something beneath it: a vote to turn.
    The other skin of a slab close behind it, or nothing over it and nothing beneath it: a vote to keep. A face lying
    on one that shows the sky its front does not vote and is not turned with its sheet. Anything else over it: no
    vote. Turned when the surface voting to turn is three times the surface voting to keep and a quarter of the
    sheet's down-facing surface.
  - **Measured.** A grid of rays straight down, a 160th of the model's length apart. The brig: 1,246 see-through
    cells become 175 of 3,770; the deck group goes from 953 to 0. Every ship of the modding folder with a fuse
    sidecar, 34, each fused from a copy by master's build and by this one: 32 byte-identical. The other two are the
    brig and HMS Roberts, where a strip of five faces (5 by 471 in a ship 4,390 long) now faces up, three of them
    over nothing but the hull's bottom. The reporter fused and Generated the brig with the first push in their
    editor: "the deck is solid now" (the Lab's output: 1,282 see-through cells of 3,733 before, 155 after). The final
    version gives both ships the first push's bytes.
  - **What the straight-down figure does not say.** "None opens" is against master's fuse. Against the download,
    master's fuse closes 1,675 cells and opens 164 of the 175 that remain: 120 on the hull (one skin, authored inside
    out, turned whole to face outward), 25 on the sails, 13 and 6 in two other groups. And the grid cannot look
    under the open sails, which the game's camera can: three sheets of the hatch covers lie under them, nothing voted,
    and they still face down (9.0 of that group's 17.9 of surface).
  - **Four cuts, and what refused the first three.** The corpus refused two before the first push: the down copies
    of faces doubled by duplication voted (HMS Roberts: 18 sheets of nothing else reported as turned), and a 40-face
    underside of a slab on the Steam Frigate was turned on the one face past its top. The first push passed the
    corpus, and a reviewer with adversarial fixtures, each run with the rule on and off, found six defects in it.
    Four changed the written mesh:
    - A down-facing plate in the plane of an up-facing deck read as open, because the column does not see what is
      nearer than its skin. The hidden-twin pass undid the turn only where the plate lay wholly on a deck of its own
      group at weld 0. A plate 0.01 past the deck's edge, a deck in another group, or any non-zero weld gave two
      surfaces facing the sky in one plane.
    - Covered faces do not vote, so one open face turned a hundred covered ones.
    - With a slab's edge band in the underside's sheet, the band came out facing inward.
    - The veto "seen from above" counts faces and took back the turn of a deck with a finely cut ledge, which still
      stood in the count.
    Each has a fixture now (the band's is the quarter it failed). None of the 34 ships shows any of them, and the
    final cut gives the two changed ships the same bytes as the first push.
  - **A second review (Codex, 2026-12-02) found two more, in fixtures again.** A face lying on a front was kept
    from the turn only where it had voted: a covered one, or a sloping one, turned with its sheet onto the front.
    Every down-facing face of a turned sheet is asked now, with a ray that ends a hair over the face's plane, so a
    ceiling far overhead is not that front. And a blended or alpha-tested patch in the deck's plane kept the deck
    down when it was in the deck's fuse group and not when it was outside; such a patch is no front in either
    case now. Nine cases; the 34 ships come out byte for byte as before that review.
  - **Against an earlier decision.** The fixture `A_level_plate_authored_facing_down_is_left_to_the_evidence`
    (2026-09-20, the frigate's plates authored facing down over the boat deck, "the flat blanket") asserted that
    this geometry stays down. It is the brig's geometry, and it now asserts the turn. On the brig the rule turns
    five small plates lying 0.64 to 0.75 over the deck (hatch covers, by their place). No ship of the 34 has a plate
    plainly meant to be seen from below that changed. One that has will show it; the Model Cutter's X mark removes
    the plate and the Vehicle Lab's Flip role turns a part back.
  - **Not shown.** Nothing was drawn in game. The rule does not reach a sheet under cover, a deck that carries its
    rim in its sheet, or one thick enough for the volume to judge. Tables, fixtures and the planted defects are in
    [docs/Testing.md](docs/Testing.md#a-deck-wound-down).
- **The Multi-fragment split fills its pieces evenly and never makes more of them than before (2026-11-25).**
  Reported from the Model Factory's console, the Heavy Monitor at "7.3x" in eight fragments: "I can never seem to
  get more usage ... the spreading of the quads is not yet optimal".
  - **Cause.** The split cut a piece that did not fit in two at its median TRIANGLE, along its longest axis, until
    every piece fitted. The pieces of one bake held about the same number of triangles and different numbers of
    quads, because how well triangles pair into quads differs by region: that ship's eight pieces of 25,207 to 25,208
    triangles estimated 13,989 to 16,000 quads (the editor log of the bake). The piece at the budget capped the bake;
    50 triangles more were refused. And halving gives 1, 2, 4 or 8 pieces unless the halves differ much in density:
    on every split entry of the project it made 2, 4 or 8 (HandCrankedSubmarines needed five and got eight).
  - **Change.** `QuadEstimate.PartitionByQuadBudget` starts from the fewest pieces the quad estimate could allow and
    cuts each piece where the two sides' estimated quads stand in the ratio of the pieces each side still has to
    make (still whole triangles in centroid order along the longest axis; deterministic; the piece letters stable);
    if a cut leaves a side over the budget, the cuts one triangle either way are tried (from a parallel review), then
    one piece more. The old halving always runs as well (about
    0.3 s), and the fewer pieces win, the balanced ones on a tie: the split never makes more pieces than before and
    never refuses a mesh that used to fit. A mesh of more than 2 x 16,000 x 8 triangles is refused at once (a quad
    holds at most two), and a refused mesh is told its own estimate and how much to cut.
  - **In Unity, by the reporter,** with the PR's first commit (the review's changes give the same pieces on all 21
    rebuilt entries; not run in Unity): the Heavy Monitor fits 217,608 triangles in eight pieces (estimated 15,864
    to 16,000, the SDK's real counts 15,753 to 15,970; 126,844 quads, "7.8x"); 217,658 is refused. With the old
    split, on the same day's mesh, 201,657 fitted and 201,707 was refused: **7.9 % more triangles** in the same eight
    fragments, for an entry that raises Reduce to ~tris. The draw work grows with the triangles (7.3x to 7.8x).
  - **On the project's 21 split entries,** each mesh rebuilt from its baked pieces (joined across pieces, never inside
    one): 9 should need fewer pieces on their next bake (CruiserSubmarines 4 to 3, HandCrankedSubmarines 8 to 5,
    JetFighters 8 to 5, LightCruisers 8 to 5, OceanLiner 8 to 7, SteamFrigates 4 to 3, SteamGunboat 8 to 6, SteamLiner
    8 to 7, SteamSubmarines 8 to 7), none more. A prediction: the rebuild is close to the mesh the split saw, not
    equal to it - the Heavy Monitor rebuilt at 217,608 does not fit in eight, where the real bake did. Fewer pieces
    are fewer draw calls; the "Nx" figure (quads / 16,320) hardly moves. The seam vertices the pieces duplicate fall
    in total, and rise on two entries (OceanLiner, SteamShipOfTheLine).
  - **Review of the PR, three rounds,** nine reviewers (the algorithm; the baker, bake test and game-side plugin;
    every number; the fixes; planted defects - 69 in round 2, 17 more on later lines; a blind reread; a drill of the
    baker's split on all 21 meshes; the published text). What it changed: k starts from the lower of the root's
    estimates in stored and in sorted order, capped at eight (a mesh stored in scattered order was cut into a piece
    too many, or refused); a budget of 0 no longer divides by zero; the left side of every cut is counted in one pass
    (exact; about 30 % faster); the halving fallback, first only after a failed start, then always (a reviewer's
    mesh fitted at the start in five pieces where the halving made four); the early refusal; the refusal message;
    three tests that passed for the wrong reason. A parallel review by another model (805e9b6b) found the same start,
    refusal and fallback issues independently and added the neighbouring cuts, merged here: they change no piece on
    the 21 entries and fit 6 triangles more on the Heavy Monitor at the limit (217,304 against 217,298 on the
    rebuild), and they cost time on a mesh that needs a retry. Tests: 43 on the partition (`QuadEstimateTests`,
    `QuadPartitionReviewTests`), among them a comparison with the halving on 120 random meshes at four budgets each.
    Sound, by the review: nothing in the baker or the plugin assumes 2, 4 or 8 pieces or equal pieces; stale pieces
    are removed on both bake paths and cannot reach a mod build; on all 21 meshes the baker's split ships every
    triangle once, with its attributes, in at most eight pieces named in order.
  - **Cost:** a bake's split step takes about 1 to 1.5 seconds longer, up to 4 seconds on an entry whose first piece
    count does not fit. The partition alone in Unity's Mono, best of three, on the project's 180,000 to
    235,000-triangle entries: 1.2 to 1.7 s for most, 2.6 s (PreDreadnought) and 4.2 s (ProtectedCruisers), where it
    took 0.2 to 0.3 s; in the editor the old step took 0.3 to 0.4 s.
  - **Not changed:** the budget of 16,000 estimated quads a piece under the engine's 16,320, and the check of the
    SDK's real counts after the bake. In the editor logs of three ships (Heavy Monitor, Pre-Dreadnought, Dreadnought)
    the real count was at most 56 above the estimate. **Not guarded by a unit test:** the baker's own split lines (the
    budget, the eight letters, the stale-piece deletion, the message) - the test project does not compile
    `UniversalBaker.cs`; the in-Unity Bake Tests and the real-count check are what holds them. **Not done:** nothing
    was looked at in game; an entry is unchanged until it is baked again, and a rebake can change its number of
    pieces.

- **The Model Fuser leaves out a face that lies exactly on another, wound the other way, where no camera sees it
  (2026-11-25).** Reported from the game: "weird Z fighting on the upper deck" of the Pre-Dreadnought (RSS Centurion).
  Seen fixed in game on 2026-11-25 by the reporter, on the first cut of the rule, after fusing again, baking and
  rebuilding the mod: the upper deck is clean, the aft mast grey, the two boats no longer brown.
  - **What was measured.** The wood deck (`Material2_3910`, 64 triangles facing up, 1,154,682 square units) lies in
    the plane of the superstructure's own top face (`Material2_3907`, 58 triangles wound DOWN, 1,092,539): the same
    height to the last digit of the OBJ the bake hands to Unity. The pair is in the original download, before split,
    fuse or Lab, and every stage carried both faces to the game. The aft mast is built the same way (4,908 grey
    triangles, each with an exact reversed `Brown_Rope` copy), and so are two boats. Those three places are where the
    screenshot was wrong: grey polygon-shaped patches on the deck, a brown mast, brown boats.
  - **The explanation, and what does not fit it.** The game drew the hidden face through the visible one; where the
    two are triangulated differently each won in places. That the fix removes exactly those faces and the picture is
    then right is the evidence for it. One place does not fit: the superstructure walls are built like the mast
    (3,816 white triangles with an exact reversed charcoal copy) and, as far as the screenshot can be read, it
    shows them light. WHY the engine lets a back face through, and why not there, is not established; our docs
    say it culls back faces.
  - **Ruled out by measurement:** a back-face-culled render of the game's own data (the eight `_ModelMesh` assets,
    the skeleton's stored quads, the baked atlas) shows a clean deck, so it is neither a hole nor the atlas. The
    engine's triangle-to-quad pairing (`BuildStripificationQuad` pairs any two triangles that share two vertex
    indices and never checks that they are wound the same way) turns over 61 of 221,446 triangles here.
  - **The rule** (`editor/GlbDisconnectedParts.Covered.cs`, after every winding pass, at weld 0 only):
    - A face is a *candidate* when its centroid and at least four of six more points lie on a face of the same
      fuse group wound the other way: in its plane within the fuse's rounding (a millionth of the group's longest
      side), inside its outline.
    - It is *seen* when a ray from its middle or its corners reaches open air towards a camera in front of it. The
      cameras are straight above and eight ways round at 65, 40 and 15 degrees above the horizon; a face longer
      than a 256th of the model is asked from 16 ways round, one eight times that from 32 ways round on five rings.
    - A ray is stopped by a triangle that shows its front to that camera: the group's own faces as the fuse has
      wound them, and every other node of the file as it renders (one tree of boxes for the whole fuse,
      `OccluderCache.RayTree`). Glass (a BLEND material) stops nothing.
    - A candidate that is not seen is left out when the other side of its plane is seen. A pair seen on both
      sides stays, and so does a pair seen on neither.
    - Before any of that, a face the winding passes turned, ALL of which then lies on faces they did not turn and
      wound the same way (thirteen points of it, the rim's included), gets its authored winding back: the two
      were authored as a pair wound both ways, on different triangles. The report's `twins:` line counts them.
  - **Versions the measurements refused, in order.** Each was built, measured on real models and replaced.
    1. *A vote per connected patch of candidates* left out faces in plain view (about 300 of 2.4 million pixels over
       26 culled views of the Centurion): the inside of a tube open at the top is hidden low down and seen at the rim.
    2. *Rays over the face's whole hemisphere* left part of the ceiling in place (36 of that part's faces went where
       59 went with cameras above the horizon): a ray gets out sideways from under the deck, where no camera is.
    3. *A uniform grid* for the rays took HMS Roberts 159 s where the fuse had taken 43 s: one of its groups is
       961,668 faces of dense detail, nearly all doubled, and a grid cell there holds thousands of triangles.
    4. *Rays from the middle of a face only* (review): a doubled panel with a plate three quarters its size in front
       lost a side with 45 % of its area in view. The corners are asked now.
    5. *Rays stopped by either side of a triangle, at any weld* (review, on real models): at a weld of 1 to 2 permille
       about a tenth of the faces left out could still be seen from above. Rays now stop on fronts only, and the pass
       does not run at a non-zero weld at all: with fronts only it was still 323 of 4,906 and 114 of 1,311 there.
    6. *The same 25 directions for every face* (review): HMS Svea's mast has a face 388 units long and 5 wide inside
       its tube, seen through a slit between those directions (225 of 10.3 million pixels over 112 views, a dashed
       line down the mast). Larger faces are asked from more directions.
    7. *Glass left out per node* (review): a canopy stored as the BLEND primitive of a node that also holds its frame
       counted as solid. Glass is left out per primitive.
    8. *Twins told by their corners only* (second review, a fixture): a deck cut along the other diagonal than the
       ceiling under it is not "a pair on the same corners" to the fuse, so its direction pass turned the ceiling
       up and the shell carried two surfaces of two materials facing the sky in one plane. A face the passes turned
       onto a face they did not turn, wound the same way, gets its authored winding back and is judged as a twin.
    9. *Face sizes measured against the group* (second review): a group of small parts made every face "large", and
       35 of the Centurion's 58 million rays were asked of such faces. Sizes are measured against the model: the
       Centurion's fuse goes from 9.6 s to 7.1 s, HMS Roberts' from 47.0 s to 45.7 s. The price is that a face
       small against the model is asked from fewer directions than before; over the 112 views the pixels lost
       go: RSS Centurion 6 to 7, SMS Wespe 10 to 12, HMS Roberts 0 to 24.
    10. *Turned back when most of it was covered* (third review, a fixture): five of the seven inner points were
       enough, as for a candidate - but a candidate is only left out when no camera sees its front, and the
       turn-back took the outward front the passes had given the face without asking. A closed crate stored inside
       out, with a panel over one wall from 0.9 of 10 up, came out open over that strip. All thirteen points must
       be covered now; a face partly covered stays as the passes left it, which is what the fuse did before this
       change. On real models it shows in counts only (Bell H-13: 170 faces turned back before, 23 now; no surveyed
       pixel different either way).
    The figures in 1 to 3 were printed by those runs; their files were overwritten by the next version's.
  - **Fronts only, checked against the alternative** (second review asked): with either side of a triangle stopping
    a ray, everything else equal, 112 views lose 225 pixels on the Svea against 35, 1 on the Centurion against 6, and
    the same on the Wespe and the U-boat (10 and 0), on the build before 8 and 9. Fronts only stays. Its price on
    the Centurion is that more same-material pairs remain under the visible surface; pairs of two materials are
    the same either way.
  - **Measured on the last version, old fuse against new, the Model Fuser's own groups** (docs/Testing.md, "Hidden
    twins"): on the Centurion 64,361 of 468,161 triangles are left out. Over eight models, back-face-culled views from 112
    directions between 15 and 75 degrees change in 85 of 72,946,277 pixels (28 of the 1,026,724 faces left out or
    turned back are behind them). Hidden
    faces lying under a visible one of another material, from the screenshot's angle: 43,265 pixels before, 2 after.
  - **What it changes:** a fused shell can have fewer triangles than its sources (`Result.HiddenFacesRemoved`; the
    preservation check is now source = output + left out; the status line says `N hidden twin face(s) left out`;
    the report's counts are of the faces written). A model already fused is unchanged until it is fused again.
    The vertex normals of the faces that stay no longer average in a face that is gone. The Bake Tests' Workshop
    row accounts for the faces exactly instead of asking for "at least half"; 19 of its goldens move in their
    FUSE line and need a re-bless in Unity: `1861_us_convederate_navy_ship_split_fused` 149,912→149,790, `Ribauldequin_textured` rewound 642→640, `bell_h-13_animation-ready` 126,098→125,742, `french_submarine_cruiser_surcouf_split_fused` 72,716→55,794, `gymnote_1888_split_fused` 9,487→9,295, `hms_roberts_1940_split_fused` 149,858→105,062, `hms_svea_cut_split_fused` 149,952→94,026, `jagdpanzer_iv_late_prod2` 24,039→23,905, `m114_gun_only` 11,244→11,237, `project_50_u-boat_split_fused` 149,921→108,519, `rah66` 11,906→11,885, `rms_teutonic_cut2_split` 150,000→149,862, `salegs_revenge_split_fused` 149,838→134,414, `sms_wespe_split_fused` 149,976→112,236, `sns_dragon_split_fused` 149,999→131,573, `spanish_battleship_espana_split_fused` 149,616→98,513, `ss._great_eastern_transport_fever_2_mod` 148,908→148,856, `ss_romanic_split_fused` 149,907→149,850, `triconter_split` 149,996→149,609.
  - **Not covered.**
    - Faces lying on each other wound the SAME way: a different defect, which fights under any renderer (of
      another material and within 0.05 units, 84 of 340,344 cells of a top-down census of this ship's fused file;
      7 within the fuse's rounding).
    - A pair whose two faces are in different fuse groups, or in none. The Centurion has them: the turret group's
      down-wound faces lie under the main deck's wood (410,297 square units, none open to the sky), and the upper
      deck still lies on down-wound faces of five other groups over about a twelfth of its area (a reviewer's
      count on the first cut). HMS Svea shows what that costs: from one angle 4,488 pixels still have a hidden
      face of another material under the visible one, and in each pair the hidden face belongs to a part that is
      in no fuse group. Such a part has to be put in the group for its hidden faces to go.
    - A part marked X (for deletion) in the Fuser still stops rays: marks are applied after the fuse.
    - A face seen only from below 15 degrees goes: on the Centurion the deckhouse's glass panes, seen from 10
      degrees and below.
    - What is in the way is judged in the rest pose; a part an animation moves is counted where the file puts it.
    - A fuse with a non-zero weld.
    - The pass runs twice for a group that the mirrored-parts verdict re-plans (15 of the Centurion's 22 groups);
      the first result is thrown away. Measured by the second review, not removed.
  - **Review.** Three reviewers took the first cut apart (the code; ten more real models and the first eight again,
    from 176 directions each; every claim against its evidence, with 27 planted defects of which 19 survived the
    tests as they stood), a fourth took their fixes apart, and a fifth the fourth's (16 more planted defects, 12
    of which the tests let through). Versions 4 to 10 above, the report's counts, the fixtures for the surviving
    plants and the corrections to this entry are theirs.
  - **Two changes after the figures above** (2026-11-25; docs/Testing.md, "Hidden twins", has the measurement).
    A review by another model: a face of a BLEND or MASK material is never left out and stops no ray, and a face is
    turned back only when its actual corners and edge midpoints lie on the face under it. As pushed it also took
    glass out of the coincidence test, and the grey faces lying back to back on the Centurion's window panes came
    back (115 pixels of the screenshot's view against 2). The last head lets a glass face still be what an opaque
    face lies on, and keeps the rest: 2 pixels, the Centurion leaves out 63,492 faces (64,361 in the figures above), and no
    pixel of the 112 views differs between the three versions on any of the eight models.
  - **Tests:** 70 (`Tests/GlbFuseHiddenTwinTests.cs`). 68 defects planted one at a time; 68 caught, none let through.

- **A Deck role with its own reduce dial (2026-11-27; Vehicle Lab role *Deck*, key `K`, recipe `deckReducePct`, the
  script's `deckreduce=@names|percent`).** "Could you add one additional Reduce group called Deck": the decks are a
  role of their own (enum value 27, appended last so saved recipes keep their roles). A WELD tier like Body - weld
  within each material, then collapse - that runs right after BODY, in the script and in the C# stage 2 alike. Found
  on the Saleg's Revenge: once the Model Fuser's unseen-faces pass had left out the deck part's hidden faces, Body
  65 % of the smaller part cut a wedge out of the visible deck (measured in Blender on the Lab's own weld + collapse:
  1,009,890 of the main deck's 1,015,220 area units kept before the pass, 587,239 after; 60 % keeps it). The tag is
  sent only when a part is marked Deck, so a recipe without the role keeps its argument line. Not guessed from names
  ("deck" also names deckhouses). Drill fixtures `fx_c_deck` (the tier beside a Body part, Blender against C#) and
  `fx_x_deckreduce` (no `|` is the script's error). The role menus (part, "Mark all shown as", Show only) are sorted
  alphabetically by name; the enum integers in the recipes are unchanged.

- **A Chain role with its own reduce dial (2026-11-25; Vehicle Lab role *Chain*, key `N`, recipe `chainReducePct`,
  the script's `chainreduce=@names|percent`).** "Could you add an additional Reduce group called Chains": anchor
  chains and chain cables are a role of their own (enum value 26, appended last so saved recipes keep their roles).
  A SOUP tier like Rigging, Shroud and Railing - limited dissolve, then collapse, no weld - that runs right after
  RAILING, in the script and in the C# stage 2 alike. The tag is sent only when a part is marked Chain (as
  `twosided=` is), so a recipe without the role keeps its argument line and nothing regenerates. Part names with
  `chain` are now guessed Chain on a fresh probe; roles already saved in a recipe are untouched. Drill fixtures:
  `fx_c_soup_chain` (the tier, Blender against C#) and `fx_x_chainreduce` (an infinite percent is the script's
  error). Not done: no bake of a real ship with the role has been looked at in game.

- **A definition made in the editor is in the Pick lists at once, and a new Model Factory entry starts on Keep
  Model (2026-11-24).** Reported from the Model Factory: a pawn definition made that session
  (`Era5_Common_SemiSubmersibleTorpedoBoats_01`, added to `PresentationPawnDefinition_Era5_ENC.asset`) was in the
  Pawn description **Pick** list only after Unity was restarted.
  - **The defect:** the list was read from the databases once and kept in a static field until the next script
    reload or restart. Four more kept reads had the same life: the Resize Lab's pawn list, the Sound window's pawn
    list, the District Factory's district list, and the per-pawn "is this a boat" answer. A pawn whose profile was
    set to Boat after the first ask kept the first answer. The pre-bake check and **Validate pack** read the same
    pawn list, so a new pawn drew the warning "matches no known unit descriptor".
  - **The fix:** a kept read is valid for one generation (`editor/DefinitionCaches.cs`). The generation moves when
    Unity imports, deletes or moves an `.asset` (saving an edited database is an import), and on every Pick click,
    pre-bake check and Validate pack, so a definition that is added but not saved yet is known too. The Formation
    Override window was never affected: it reads its unit list on every repaint.
  - **Who asks the boat answer when:** the Animation Lab on every draw, so its ground plane follows a saved change.
    The Model Factory's preview asks when a preview is loaded (an entry selected, a bake), so its water follows at
    the next one. That timing is older than this change and was left.
  - **Review fixes (same day, two reviews by execution and by reading):**
    - The asset hook first judged a file by its name. `AssetDatabase.FindAssets` also matches the names of
      sub-assets, so the scans read a database whose file name lacks the word; the hook did not see it saved, and
      its lists stayed as they were until a Pick click. No file in the ENC project has that shape (all 31 carry the
      word in the name). The hook now counts every `.asset`, and the five scans filter their hits with the same
      function, so the hook sees every file a scan reads. The price: a bake's own `.asset` files move the generation
      too, and the next read scans again.
    - The pre-bake check and Validate pack kept the old list for a pawn that was added and not saved when no Pick
      click had happened. They now read the databases as the Pick click does.
    - The boat answers were stored under case-insensitive keys while the scan compares names exactly: a name asked
      in the wrong case first got "no boat", and the right spelling was then handed that answer. Older than this
      change; the keys are exact now.
    - Each Pick button now reads through one function per window, and the drill calls that function.
  - **Cost:** the asset hook implements only `OnPostprocessAllAssets`. Adding such a hook to a scratch project with
    one texture and one native asset reimported neither; a control hook with `OnPreprocessTexture` reimported the
    texture. One Pick click's re-read took 11 to 21 ms over some forty drill runs on 1,404 stand-in definitions in
    26 databases. The ENC project holds 1,361 pawn definitions in 26 databases, and its definitions are far larger
    than the stand-ins; the re-read was not timed there.
  - **Keep Model:** a new entry and **Reset** start with Normals on `KeepModel`; it was `Recalculate`. Every window
    that makes a new unit entry uses the Factory's new-entry seam: the Model Factory, the Animation Lab (an animated
    bake ignores the setting, "Make static" brings it back), and the Retexture and Sound windows when they create an
    entry. A registry entry stored without `normalsMode` still reads `Recalculate`, the setting it was baked with,
    and saved entries keep their value. A form that is already open on `<New>` keeps what it shows until **Reset**.
    The District Factory still starts on Recalculate.
  - **Held by:** `bash tools/definition_caches_unity_drill.sh` (the real readers in a temporary Unity project, see
    [Testing](docs/Testing.md)) and `Tests/DefinitionCachesTests.cs` for the path rule. Not driven: the click on a
    Pick button, and that the button, the pre-bake check and Validate pack name the fresh-read function (four
    buttons and two checks, read in the source). Left open: [Review-Backlog](docs/Review-Backlog.md).
  - **District Factory:** Pick stays available when the kept list is empty, so a fresh read can find the first
    unsaved definition. Health checks now find definitions in suffixed database assets such as
    `ConstructibleCommonExtensionDefinitionENC.asset`, including their visual-level and affinity checks.

- **FUSION KEEPS EXPOSED VERTICAL JOINS FACING OUTWARD (2026-10-04).** The Protected Cruiser's starboard wall
  beside the stairs retained all its triangles but the parity pass reversed 21 faces of `Material2_2006_Part_004`
  in group H. The existing join safeguard only checked fronts visible from above. The parity minority now also
  keeps its authored winding when whole-model broadside exposure gives outward fronts at least three times the
  area of backs. Hidden walls and genuine inward patches still follow the winding correction. Regression cases
  cover both sides, both horizontal model axes, inverted patches and a hidden join; the original kernel fails
  all four exposed-join cases. This runs before the later whole-island hull safeguard.
- **THE PIZZA BAKERY — multi-model districts (2026-08-08, verified: the Oracle's temple + a beech tree).** The
  District Factory composes MULTIPLE models onto one tile: parts bake with their own knobs, auto-ground to the
  base's floor, and merge into one mesh with super albedo/normal/rough atlases sharing one rect set — the
  runtime never learns the word "pizza" (one FxMesh + atlas trio per entry, so isolation/wonders/multi-instance
  compose for free). The dressing fought back three times, each measured: the multi-material pack
  **force-flattened alpha** (a=255) and the atlas compressed to **DXT1 (no alpha channel)** — cutout foliage
  baked as solid triangles until both were made alpha-aware; the v1 albedo-only compose dropped the temple's
  surface maps and the donor's maps **turned the marble blue** — super normal/rough maps with same-rect
  area-average blits brought it back; and the game's **shadow pass doesn't alpha-test**, so a dense leaf crown
  casts a soft solid blob (cosmetic, documented). The headline discovery: **the district shader honors
  alpha cutout** — card-foliage trees are first-class district dressing.
- **DISTRICT FACTORY HEALTH PANEL (2026-08-08, verified through its full lifecycle).** The review's last
  finding: the week's two costly failures — registry-vs-asset GUID drift and the stale mod bundle — plus
  July's data-prerequisite trap were all detectable at authoring time, and now they are. On selection, after
  every Bake, and on Re-check, the window compares every shipped GUID against the asset on disk (mismatch =
  red box instead of a silent "waiting for leaves" launch), the newest baked asset against the newest built
  Community assetbundle (bake → STALE BUNDLE warning → rebuild → clears), and the district definition's data
  (non-empty Additional Visual Levels = the guaranteed-empty-tile error; missing affinity = warning). One
  green line when everything agrees.
- **DISTRICT COMPASS ROSE + CORNER-FORWARD HEX (2026-08-08, verified in-game).** The district preview's tile
  hex was drawn edge-forward — the *unit* convention — but the in-game district cell presents a **corner**
  toward the model's forward (user-measured on the reactor). The shared hex builder gained an orientation
  parameter (units 30°, districts 0°) and the bake's hex-clip planes rotated to match the real cell walls. The
  facing arrow became a **NESW compass rose** — lines to all four cardinals, letters reading North-up — since
  a district has no facing of its own: what its author needs is map orientation, and the preview and the game
  now agree on it.
- **THE PREVIEW TRUTH ARC (2026-08-07).** Two days that turned the editor previews from bake-inspection aids
  into placement instruments a pack author can trust. The shared conventions, across the Model Factory,
  Animation Lab and District Factory panes: a **true-size tile hex** (6.93 across flats — the measured
  center-to-center tile spacing; the old ~10 square flattered every fit) pinned at the **origin plane** (never
  anchored to the model's bounds — that once hid a half-sunk district bake); **water-blue for boats** (the
  pawn's own Boat capability profile, never the name); a **forward arrow** (+Z, verified against the
  Jagdpanzer's barrel; edge-on, the six hex facings); **Center** re-frame and 2× deeper zoom. The Factory and
  the Lab now share the faithful **rest-pose FBX view** for animated entries — attempt 1 force-reimported the
  shared FBX and scrambled tiling-UV preview textures (reverted, root-caused, re-attempted read-only:
  VERIFIED). The arc's crown was the stealth helicopter's centering: the hex made a years-invisible off-center
  bake obvious, which exposed that **Position offset was silently dead on the animated path** — now applied in
  the rig conversion in true **game units** (pre-divided by the FBX import's `size/longest` factor that used
  to multiply the dial ~3×) — and that **donor-clip models are re-anchored by the donor rebase** (in-game
  position ≠ FBX position; three launches burned misreading placement over a district tile). Previews now show
  donor-clip entries **footprint-centered** — the measured approximation, ±0.5 units on the helicopter, honest
  caption included; exact rebase-in-editor prediction is the documented open end. See
  [docs/Donor-Clip-Flight.md](docs/Donor-Clip-Flight.md) and [docs/Editor-Tools.md](docs/Editor-Tools.md).
  **CORRECTION (same day, user-caught):** the animated-path offset bake and the donor-clip approximations were
  built on a **doubled signal** — the plugin had applied the registry `position` at RUNTIME all along
  (`ApplyPositionOffset`, per frame, pawn frame, game units), so baking it too made every animated model carry
  the offset twice: the helicopter flew at *exactly 2×* its dialed height, and the "calibration" launches were
  fitting multipliers to runtime + bake in two different frames. The user's arithmetic (halving the dial restored
  the exact old height) exposed it. Unwound: bake-side application removed, footprint-centering removed, previews
  draw the **runtime offset live** — one dial, one application, no re-bake to nudge a model. The lasting morals:
  *grep for a runtime consumer before resurrecting a "dead" knob*, and *a knob that seems to need calibration
  usually has two writers*.
- **Vehicle Lab: helicopters + interior-part detection (2026-08-03).** Two new part roles rig a **rotorcraft** the
  same no-Blender way as a wheeled vehicle: **Rotor** (`R`) and **Tail rotor** (`L`). Each rotor fuses into **one
  hub bone** (proximity clustering would shred a wide blade disc into pinwheeling halves — the RAH-66's 18-unit
  disc proved it): the main rotor pivots on its central hub part and spins about that hub's own *pole-to-pole*
  axis, the tail fan pivots on its blades' centroid and spins about the axis *perpendicular to the duct ring*,
  with an own Auto/X/Y/Z override + **yaw/pitch trim sliders** for the last degrees by eye. Rotors are exempt from
  the wheels' rolling-contact speed scaling (it span the small tail fan ~3.6× too fast), Verify understands them
  (1 hub per group; car-only symmetry checks skipped), and new preview aids — **Pause**, **one-frame step ◀/▶**,
  a **Level line** at rotor height — make the axle judgeable. Preview-verified on the RAH-66; in-game bake pending.
  Same day, the probe gained **escape-ray visibility classification**: every part is tested for a straight
  line-of-sight to infinity, and a **Visibility switch** (All / External / **Interior only**) surfaces the parts
  that are *provably never visible* — cockpit gear, engine guts — for a one-key **Ignore** sweep. On the RAH-66 it
  found 47 interior parts worth **28% of the model's vertices** (11,042 → 8,651 in the generated rig), budget
  returned to the shared GPU vertex pool. Deliberately conservative: a part that peeks through any opening counts
  as external.
- **The Vehicle Lab — any static vehicle model becomes that unit, no Blender knowledge (2026-07-25).** A dedicated
  window "vehicleizes" a raw model: headless-probe its parts (a 3,350-shard game rip included), mark wheels &
  turret with a keyboard-driven review UI (zoom-highlight preview, classification filters, height-slab sliders,
  save/load **recipes**, a clustering-accurate **Verify** report), and it builds the rigged, LINEAR-`Spin` GLB the
  animated path consumes — wheel shards **clustered per hub** so spokes revolve around the axle, one mesh per bone,
  the rip's stowaway skeleton stripped. **Verified in-game the same day: the shipped ArmouredCar now runs a
  Lab-generated rig** — grounded, turret aiming (axis Y on generated rigs), muzzle flash re-anchored on the
  `Turret` bone. Rips that ship **already rigged** (`SKM_`) get a **fast path**: the probe detects the skinned
  artist skeleton and the Lab marks *bones* instead of shards — Spin authored straight onto the source rig,
  weapon/socket bones preserved (it inherits the artist's weighting; the shard flow stays the quality reference).
- **The Animation Lab — animation authoring in its own dialog (2026-07-18).** `Tools ▸ HAF ▸ Animation Lab` docks as
  a tab beside the Factory: the Factory owns the *model* (file, transform, size, shading), the Lab owns the
  *animation* (clip + bone-filter pickers, fire-on-attack, deploy-on-stop + recoil, and **Save (no bake)** for
  runtime flags). Settings are mutually exclusive between the windows and **enforced at bake time** — each window
  rebases on the freshest registry entry and writes only its own fields, so stale copies can't clobber each other.
  Geometry re-processing is **automatic** (the Blender step re-runs exactly when one of its inputs changed); the old
  "Reuse extracted" checkbox is now purely **"Keep extracted texture (hand-edits)"**.

## Textures & meshes

- **THE RED WAS NEVER A SYMPTOM — IT WAS THE ROOT, WEARING THREE DISGUISES (2026-09-02, editor 0.5.0–0.5.2).**
  A SketchUp-style Bell H-13 — Vehicle-Lab-rigged, 10 flat-colour materials, no textures — would not bake right
  across four sessions, and every layer peeled off it was real: (1) its garbage source UVs sampled neighbouring
  atlas rects, fixed by **pinning flat-swatch submeshes to their rect centre** (0.5.0); (2) re-pointing the entry
  at a different GLB left a **chimera extraction** (old 10-mat MTL + new single albedo under a fresh stamp) the
  bake silently consumed, fixed by purging derived artifacts on any source change (0.5.1); (3) the registry's
  **two-window clobber** — an open Lab's stale snapshot re-saving over the Factory's `materialMode` change — kept
  reverting Multi to Single, so the multi path never even ran while its fixes were being judged. And under all
  three: **`Texture2D.LoadImage` decodes only PNG/JPG**, while glbconv writes flat-colour swatches as 8×8 `.tga`
  — the animated loader had been baking Unity's 8×8 *red* placeholder for every flat material since the swatches
  existed, and the static loader skipped `.tga` outright (grey tile), its own comment documenting the exact trap
  the animated loader fell into. One shared TGA decoder (0.5.2) closed both, plus loud warnings on every
  rect-shifting drop a hand-edited MTL can cause. Verified in-game (light-blue lattice, true-black bubble) and by
  the full 44-test bake suite. Lessons, again: the durable action log settled every "the fix didn't work" report
  — each time the log showed the fixed path *never ran*; and a backlog note from a month earlier had named the
  `.tga` red placeholder as a hypothesis, unranked and unmeasured, while it was live in every flat-colour bake
  ever made.
- **Multiple static models live**, no new code each: a **Zeppelin**, an **LCAC Hovercraft**, a fully-textured **USS
  Zumwalt stealth cruiser**, and a **RAH-66 Comanche** helicopter — correct orientation, correct skin, at the waterline.
- **Heavy / single-sided / multi-material meshes, handled** — a built-in vertex reducer, a winding fix + double-sided
  fallback for CAD "sketch" meshes, height-based UVs, and an N-material atlas packer. Formats: GLB / glTF / OBJ / FBX /
  `.blend`.
- **Correct, isolated textures.** Custom skins map right-side-up out of the box (the glTF-V-top vs OBJ/Unity-V-bottom
  convention is reconciled during OBJ import, and off-tile UVs — a skin mapped into the V 1→2 tile relying on wrap — are
  shifted back into range so they don't collapse to a flat smear), and each model gets a private `FxOutputLayer` so its
  skin never bleeds onto the donor.
- **Tune the skin, shrink the bundle.** Bake-time **Albedo brightness / saturation** lift a dark or washed-out skin (the
  injection ships *flat* albedo — donor PBR neutralized — so a shiny/dark source reads muddy without this); a **Keep black**
  toggle preserves an intentionally black material (a glass canopy); and **Atlas size** (256–2048, default 512) + DXT1
  compression keep each shipped skin ~0.1–2 MB. Bake *inputs* live in `Assets/FactorySource/` — out of the shipped mod, so
  the licensed source models are never redistributed.
- **Strip parts of your model at bake time.** A "Strip parts" field deletes named objects (+ children) from the source
  mesh before baking — the mirror of Hide-donor, on *your* model. Drop a helicopter's own rotor, a crew figure, a weapon
  pod… Name-Pick reads objects straight from the GLB/glTF. Proven removing the Comanche's rotor blades.
- **Retexture / recolour without a bake.** A separate **Unit Retexture** window reskins an existing unit at runtime —
  a hot-loaded PNG or a live Desaturate + RGB adjust on its own atlas — isolated per unit, free on the vertex budget.
  Works on **baked custom models** too (the PNG replaces the baked atlas — recolour without a re-bake), with a live
  in-editor preview of the exact skin that will be injected.

## Audio

- **Unit movement audio — engine sounds & custom WAVs.** Injected/retextured units are silent on move (the game's per-ship
  engine sound rides an audio-service path our re-loaded units never fire). The plugin restores it — playing the game's own
  sound **by name** (works from the *first* unit, no capture; F8 **Dump Sound Catalog** lists all ~845 event names) — or
  **any custom WAV you drop in**, as a **Start (spool-up) → Travel (loop) → Stop (spool-down)** sequence with per-clip
  volume, driven by the dedicated **Sound Studio** editor window (with in-editor ▶ preview). Runtime-only, no bake.
- **Creature voices — silence the donor, add your own growl and attack roar.** A borrowed animal donor drags its Wwise
  voice along (the Abomination's bear donor growled and mauled through every re-skin); `silenceDonorAudio` drops it at
  runtime. In its place: an **Idle growl** WAV on a jittered interval with a **one-voice radius** (a 5-stack snarls one
  pawn at a time, not in unison), and an **Attack sound** fired at attack *commit* — camera-anchored so it stays audible
  at battle zoom, with a **start offset** that skips a WAV's silent windup so the impact lands on the swing. A **Death
  sound** (rattle/scream as a pawn falls) and a **Battle-start war cry** (once, the moment a battle begins with the unit
  in it) complete the arc: alive → to arms → fighting → gone. (Growl + attack verified in-game 2026-07-23; death + war
  cry built, in-game verification pending.)

## Multi-mod & safety

- **Multi-mod — merge packs from many authors (2026-07-19).** The runtime is a **Humankind Asset Framework** host, not just
  ENC's loader: it merges ENC's base registry with any number of third-party **packs** dropped in `BepInEx/config/haf_packs/`,
  so a modder augments their own units with a custom model / texture / sound by shipping just a config file + assets — **no
  ENC edits, no code**. Pack resolution is **enforced**: duplicate `modId`s rejected, `dependsOn` validated, load order
  topologically sorted over `dependsOn`/`loadAfter` (cycles broken loudly), **declared `overrides` replace** the targeted
  entry, and an undeclared same-pawn clash stays first-loaded-wins, logged loud — no silent overrides. Every load writes a
  `haf_load_report.txt` with the resolution decisions.
- **Backup & Restore — a safety net for the un-versioned assets.** ENCReload's git tracks only `Assets/Databases`;
  a **Backup and Restore** editor window snapshots everything else (editor tooling, source & baked models, databases,
  `Tools/`, and the live BepInEx runtime config) to a timestamped, manifest-backed folder on `D:`. Restore is guarded —
  it auto-snapshots the current state first, copies back **additively** (never deletes work you've added since), and
  verifies file counts.
