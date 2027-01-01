# Changelog — HAF Authoring Tools

The **package** changelog: what changed for someone who installs the tools. (The project-wide engineering log
lives in the repository's root `CHANGELOG.md`.) Versions are also git tags: `editor-vX.Y.Z`.

## 0.5.7 — unreleased

- **Vehicle Lab: a reduced surface can keep its texture in place** (2027-01-01, on the USS Iowa: "large detailed texture
  map on a surface that get reduced in vertices tend to get distorted quite ugly"). Each reduce dial in **Vertices control** has a new
  **texture** box (**All** and **None** above the dials). A ticked group is cut with a method that counts how far the picture slides and
  not the shape alone, and that carries the shading stored in the file. On the Iowa the picture sat more than 0.1 % of the ship's
  length off on 15.7 % of the reduced surface; with every box ticked that is 0.9 %, at the same number of triangles. The surface lies a little further
  from the original in return (the hull 1.7 cm on average instead of 0.6).
  **It costs vertices**, because hard edges are kept: the Iowa 7 % more, the SS Romanic 31 %. Tick it where a detailed picture lies on a large
  surface: on the Iowa, Body, Deck and Detail alone bring it to 1.1 % for a sixth of the extra quads.
  **Off by default**: tick it, **Generate** and bake again. C# Generate only. **Rigging, Shroud, Railing and Chain** have the box as well, but
  **All** leaves them alone: it held the USS Midway's mast wires and the SMS Wespe's shrouds, and made the Khelandion's net worse, so
  compare after Generate (the log warns when lines went missing). The links of a moving track are cut as before, and so is the Model Factory's **Reduce to ~tris**. Limits and figures: docs/Vehicle-Lab-Quickstart.md, *Keep the texture in place*.
  Checked on the generated GLBs in renders, and seen on the USS Iowa in the Lab and in the game (Deck and Preserve ticked); the rope groups not yet in the game.
  - **Corrected after a further review** (2027-01-01, every saved recipe with all boxes ticked): on a deck whose texture map folds back on itself the
    cut ate the deck (the KMS Schnellboot's lost 58 % of its surface, now 1 %); wires in an ordinary group could fill in as sheets (the Rodina);
    a ticked group on an `.fbx` with quads sent the whole Generate to Blender, which ignores the box; rope sheets a hair apart lost
    one side; a picture along one texture axis was not held. The log now warns when a ticked part lost more than 40 % of its surface, and says
    "texture kept in place" only of parts where it was. Generate again if you ticked a box before this.
- **Model Fuser: "Turn double walls stored inside out", a box, off by default** (2026-12-31, the battleship Rodina: "some of the secondary
  turrets remain partially transparent after fusion"). A sheet with a second skin behind part of it and fittings before
  another part kept its authored winding, on the ground that its author saw the right side. Where every material is
  double-sided the author never saw a side at all: on this ship the fuse turned the hull and the decks and left the
  shells of the six secondary turrets facing inward. Ticked, such a sheet is asked what it shows the game's cameras, and from
  below and level from the four sides, against the whole model; one that shows its backs and next to no fronts is
  turned. The report's sheet line reads
  `reversed whole (a double wall wound inside out: ...)` and a `double walls wound inside out:` line counts them.
  Unticked, the fuse writes what it always wrote and the same line says how many the box would turn. Tick it and fuse
  the model again to get it; the window remembers the tick, the saved groups do not. A part in no fuse group is not touched by the fuse, as before.
- **Model Cutter and Model Fuser: an `.fbx` that does not name its colour textures opens textured, and the first
  conversion asks where the textures are** (2026-12-29, a bought Sd.Kfz. 251 half-track that opened flat grey: "the
  editor should support opening this kind of fbx file", "when opening the first time and don't know where the
  textures are located it should ask for the location").
  - **Found by name.** For a material the FBX gives a normal, roughness, metallic or opacity picture and no colour,
    the door takes the picture beside them that is named as they are and ends in a colour word such as
    `Base_color`, `Albedo`, `Diffuse` or `Color` (`Hull_Normal_OpenGL.png` gives `Hull_Base_color.png`; the full
    list and the limits are in docs/Editor-Tools.md). The row reads `Hull_Base_color.png - found beside the FBX's
    other textures`. **None** refuses it and **…** replaces it.
  - **Asked.** When a colour texture is still not known at the first conversion of a file (a texture the FBX names
    is missing, or the importer finds no usable, unambiguous colour), a dialog lists the materials and asks for
    the texture folder. Skip converts without them, as before.
  - **Texture folder…** now also fills such a material from the folder you pick, and replaces a colour the door found
    by itself: pick a `4K Texture` folder to use its colours. Your own picks stay. Normal, roughness and metallic
    pictures are always the ones the FBX names.
  - Names that end in a size or a UDIM tile (`hull_diff_4k`, `Hull_BaseColor.1001`) and the short codes `_BC` and
    `_D` are recognised.
  - **A material with an opacity picture and no colour** keeps its opacity when a colour is found beside its textures
    or inferred from a selected folder. The copy combines the colour and opacity in one picture. Picking an
    incompatible picture by hand can make the material opaque, and the conversion reports that change. **None**
    keeps the FBX's opacity and uses the material's own colour.
  - Picking an `.fbx` again whose copy was written before this asks before the copy is replaced. The Vehicle Lab
    and the Model Factory, reading an `.fbx` directly, are unchanged.
- **Model Factory: railings and other thin see-through parts no longer vanish in the bake** (2026-12-31, a battleship:
  "after the bake the railing and all the lines become invisible"). One small picture held a single wire, and the
  ship's rails were laid out on it over 8 repeats, one above the other. The picture was too small to hold that range,
  so the bake squeezed it: most rails then read its see-through part, and were cut away in the preview and in game.
  When every face stays within 0.05 of its own tile, the bake folds each face into one copy of the picture. The Console
  reports `folded face by face` for that axis. This applies to static bakes with source UVs and ordinary atlas cells.
  **Bake the model again** to get it.
- **Model Factory: a part keeps its own place in a picture that another part repeats** (2026-12-29, an Sd.Kfz. 251
  half-track: "a texture issue with the dark circles in the final bake, where they get clustered, while in the Vehicle
  Lab it looks fine"). The model's wheels and its track band use one picture, and the band repeats it 1.85 times along
  its length. The bake calls such a material *tiled*. It filled the material's atlas cell with the picture twice,
  whole, and spread every part over the band's run, so each wheel drew pieces of other wheels' pictures, a third of
  the picture off. The cell now holds exactly the range of the picture the model uses, so every part shows the
  picture where it was painted. The Console line says so: `tiled material '...': UVs span 1 x 1.8 tiles -> its cell
  holds that range of the picture (U one tile, V -0.545 .. 1.303)`. A run too long for its picture (more tiles than
  the picture has 48-pixel strips: long deck grain on a small texture) keeps whole repeats, as before; a run of up to
  4 tiles needs only 16 pixels a tile (a stealth helicopter's 32-pixel pictures, run over 1.65 tiles). Static and
  animated bakes go through the same step, including districts and props. Static normal and roughness maps
  sample the same source UV range along windowed axes. Height-based UVs keep the previous atlas packing because
  they sample the atlas in a coordinate frame derived from the baked geometry. The static bake measures cutout
  coverage before resampling can change it.
  **Bake the model again** to get it. A model without a tiled material bakes as before, and so does a tiled material
  that keeps whole repeats. Every other tiled material gets a new picture in its cell on its next bake, also where
  the old one sat right (a cell pixel now shows the source pixel under its centre). **Two tiled materials of one
  picture share a cell only when their runs are the same**: where two such materials shared a cell before, each now
  gets its own, the atlas is laid out anew, and Unit Retexture images painted over the old layout need to be updated
  (by a count over 85 extracted models: Galleons gets two more cells, SailShipOfTheLine one, no other model any). Measured on that half-track, old code
  against new in a throwaway Unity project (a one-off drill outside the repository; Testing.md, "A tiled cell holds
  the picture's own range"): the mesh is the same to the bit; of the 23,926 vertices on the wheels' part of the
  picture 100.0 % show the source picture's colour within 0.10 (before: 84.9 %), and of the 2,425 on the track strip
  97.5 % (before: 87.3 %; the 60 that miss lie on the cell's border, at the end of the band's run). The share is a
  weak measure (the old bake, wrong on screen, scores 84.9 %): the drawings of the two bakes show the difference. Seen
  by the user in the Model Factory's preview after a re-bake on 2026-12-29 ("the wheels look right now"); not seen in
  game yet.
- **Vehicle Lab verifies the 90° yaw shortcut** (2026-12-29). The shortcut appears when the part bounds can confirm
  that adding 90° to **Orientation ▸ Yaw Z** clears the axis warning without standing a track on end. Oblique poses
  and uncertain wheel spacing can require a manual adjustment under **Orientation**. Both Generate backends now
  advise aligning the hull with X or enabling **Static tracks**.
- **Bake Tests: the report names the code it ran on, and every run leaves a line** (2026-12-28). The report
  (`Logs/haf_bake_tests_report.txt`) has a new line in its header, `Code:`, with the commit the editor package was at - or
  `NO SINGLE COMMIT` and the three readings when the checkout moved between Unity loading the code and the end of the
  run. Each finished run, stopped ones too, also appends one line to `Logs/haf_slow_tier_runs.txt` (when, the
  verdict and counts, whether the ticked rows were exactly the **Everything** set, whether Blender was found, the
  commit). Nothing reads that
  file inside the editor; the HAF repository's push gate does, to say how many merged changes the last Everything run
  is behind. A package installed from a registry or a tarball has no commit to read: its lines say `-`.
- **Vehicle Lab: the whole gun rolls back when it fires** (2026-12-28, "the unit need to move in game backwards and
  forward again like a real gun"). Two new dials in the *Gun* section: **Roll back (fraction of tube)** and
  **Roll-back frames**. With Roll back above 0 the `Recoil` clip also moves the carriage: the model rolls back on its
  wheels by that fraction of the tube's length, stands a moment and rolls forward again to where it stood, and the
  wheels on the ground roll with it. It works alone (a gun with no recoil system) or beside **Recoil (fraction of
  tube)**. It needs a gun part (Gun, Muzzle or Cradle); a tracked vehicle keeps its wheels and tracks still. Assign
  `Recoil` to the Attack clip in the Animation Lab; the Lab's status line after Generate now names it. The roll is
  rotation only (a hidden arm far below the model turns a little), so the model tilts by 2 degrees at the far end of
  the travel, and close to its resting place it moves in a few small steps. Generate warns when a long roll in few
  frames turns a wheel too fast to play. At 0, the default, nothing changes: every saved recipe generates the same
  file as before. Not baked in Unity and not seen in game yet. See the Vehicle Lab quickstart, *The whole gun rolls
  back when it fires*.
- **Tech Tree: scale a card's image** (2026-12-28). A **Scale** slider under the Offset row shows the selected
  technology's image at 50 to 150 percent of the game's size, about its own centre; the **100** button goes back. Saved
  with the offset and the mirror in the card image list. **The game shows it only with HAF's plugin of this version or
  later**, after a relaunch; an older plugin shows the image at its normal size.
- **Model Fuser: parts bound to a skeleton can be fused** (2026-12-27, "it seems I'm unable to fuse"). A model that
  comes with its own skeleton - a Sketchfab download of an animated `.fbx`, say - has skinned parts, and the fuse
  refused every group that held one (`… is skinned — fuse static parts only`). Now they fuse like any other part, in
  the pose the model's skeleton holds them (what a glTF viewer shows). The shell is a static part: the model's own
  skeleton and animation no longer move it, so give it its role in the Vehicle Lab. Parts you leave unfused keep
  their skin. The preview still draws a skinned part *unposed*; when the skeleton holds the model somewhere else
  (the test model stands 25.49 higher), the status after a fuse says how far, and a partly fused output is drawn
  with its shells that far from the parts left unfused. They are not apart: the Vehicle Lab shows them together.
  Not yet seen in the editor window or in the game.

- **Model Cutter and Model Fuser: the window, no change in behaviour meant, none found** (2027-01-01). The code that
  draws both windows was one method of 668 lines; it is a dozen lines now, and each section is a method of its own. In a
  test editor buttons, settings and keys answered the same before and after (converters, file pickers, popups and
  dialogs were stand-ins). Not yet opened in the author's own.
- **Model Factory: the window, no change in behaviour meant, none found** (2026-12-31). The code that draws the Model
  Factory was one method of 809 lines; it is a list of 38 lines now, and each row and section is a method of its own.
  In a test editor the window drew the same before and after, and settings and buttons answered clicks the same
  (the bake itself was a stand-in).
  Not yet opened in the author's own.
- **Vehicle Lab: the clips, no change in behaviour meant, none found** (2026-12-30). The code that writes a vehicle's
  clips on Generate was one method of 810 lines; it is 19 named stages now (`BlenderVehicleRig.Stage4Run`). The old
  code and the new give the same result on all 77 of the author's saved recipes, two of which are left to Blender
  before this code runs, as they were. Not yet run in a Unity editor on screen.
- **Model Factory: the animated bake, no change in behaviour meant, none found** (2026-12-30). The code that bakes a
  unit with a rig was one method of 852 lines; it is 22 named stages in a file of its own now
  (`UniversalBaker.AnimatedBake.cs`). 45 cases on the author's models, 10 of them meant to be refused, come out the same
  from the old code and the new. Not yet run in a Unity editor on screen.
- **Vehicle Lab: the window, no change in behaviour meant, none found** (2026-12-29). The code that draws the Vehicle
  Lab's window was one method of 1,254 lines; it is 16 named sections now, called in the order the window shows them.
  Pictures of the window in 50 states over 12 of the author's recipes are the same before and after, pixel for pixel,
  and so are its saved settings (a one-off check). Buttons were not clicked in that check, and it was not yet run in a
  Unity editor on screen.
- **Vehicle Lab: no change in behaviour** (2026-12-28). The code that builds a vehicle's rig on Generate was one
  method of 1,051 lines; it is 19 named stages now (`BlenderVehicleRig.Stage3Run`). The 68 of 73 saved recipes
  that the C# rig carries to its end come out bit for bit as Blender makes them; the other five are left to
  Blender by name, as before. Not yet run in a Unity editor on screen.
- **Model Factory: no change in behaviour** (2026-12-28). The code of the static bake was one method of 913 lines;
  it is 25 named stages in a file of its own now (`UniversalBaker.StaticBake.cs`). 29 bakes of the author's models
  come out the same from the old code and the new. Not yet run in a Unity editor on screen.
- **Model Fuser: no change in behaviour** (2026-12-27). The code that plans one fuse group was one method of 2,280
  lines; it is 21 named stages in six files now (`GlbDisconnectedParts.FuseRun*.cs`). The 58 fused models of the
  author's library come out byte for byte the same, four option sets each. Not yet run in a Unity editor.
- **Vehicle Lab: a model whose materials share one specular-glossiness image generates in C#** (2026-12-27). Older
  Sketchfab downloads (a War Thunder S-100 here) keep colour and gloss in `KHR_materials_pbrSpecularGlossiness`; where
  two materials used one gloss image at different glossiness, Generate fell back to Blender, and the preview after it
  had no textures (Blender's preview file refers to picture files a packed GLB does not have). Generate now opens the
  textured GLB in the preview. Turn off **Checker** to see the model's textures. Before Generate such a model still
  previews without textures.

- **A Banner part shows the owner's colour and nothing else** (2026-12-27). Re-bake a model whose banner has a picture
  (a national ensign, stripes) and rebuild the mod. Until now the bake made a banner pale like a tinted flag, so its
  picture showed through the colour. Now it paints the banner's part of the atlas plain white; the extracted albedo
  keeps the picture. A part marked **Flag** under **Tint Flag in owner's colour** is unchanged and keeps its picture
  as shades of the colour. Not yet seen in the game.

- **Vehicle Lab: tracks that run along Y are named, and one button turns the model** (2026-12-26, a half-track whose
  tracks "are moving around along the wrong axis"). Moving tracks need the vehicle's length along X. A model that
  imports with its length along Y used to get a rig all the same, with the track links fanned out under the hull.
  Now the Spin section says so in its header and shows a warning under **Static tracks** that names the track, with the button
  **Turn the model 90° (Yaw Z)**: it adds a quarter turn to **Orientation ▸ Yaw Z**, and Generate then rigs the
  tracks as on any other vehicle. Without the turn, Generate stops and the status box says which track runs along Y
  and what to do. The turn is part of the generated model, so set the facing in game with the Factory's Rotation as
  usual, and negate **Spin degrees** if the wheels and tracks roll backward. Static tracks need no turn. Models
  whose tracks already run along X are generated exactly as before. If the two tracks come out unequal after the
  turn, try the opposite quarter turn (one half-track measured one track 8% longer at -90 than at 90). On a fused
  model whose fuse left out unseen faces, Generate asks about any turn of the model, as before. On the Blender
  backend, a project copy of `vehicle_rig.py` from before this check is refused by name when the Lab finds such a
  track: copy the package's `Tools~/vehicle_rig.py` over it, or use the C# backend.
- **Baked unit previews show alpha cutouts** (2026-12-26). Re-bake to see them in the Model Factory and Animation Lab.
  The previews discard pixels below 50% alpha and draw the rest solid. The game uses that cutoff and can reduce
  coverage above it with MSAA. Use **Solid atlas (ignore texture alpha)** to fill cutouts across the whole unit,
  including its windows.
- **A bake records the commit of the editor code that made it** (2026-12-26). `pack.json` gets `bakedRev` beside
  `bakedUtc`: the commit the package was compiled from when the model was baked (empty until a model's next bake, and
  for registry installs, tarballs and embedded copies without their own checkout). It is written only when the commit read as Unity loaded the
  code and the commit read at the bake are the same; after a commit or a merge under the running editor a bake leaves
  it empty and the Console says so once. It names committed code only. The game does not read it.
  `tools/bakes-vs-master.sh <pack.json>` in the repository lists the models baked on code that never reached master.
- **Pack mesh for the game, Disable in game, the Vehicle Lab's tread boxes** (2026-12-26): no change in behaviour.
  Their rules moved into tested code (`PackMeshRules.cs`, `SharedSwitchRules.cs`, `VehicleLabRules`). The Bake Tests
  have two new Feature rows, and the pack's rebuild row compares attribute values, not array lengths (run once in
  Unity, in a throw-away project; not yet in a modding project's editor).
- **Vehicle Lab: a banner is always shown; Hide banners while moving** (2026-12-26, "a checkbox (in the Vehicle Lab
  Deploy section) that will explicitly hide the banner while moving, meaning by default it will always show at the
  same location"). A part marked **Banner** now stays where the model has it, at idle and while the unit moves: its
  `Banner` bone hangs from the body bone and no clip moves it. Until now it hung from the `Flag` bone and was struck
  below the keel while moving (or folded) like a flag. To get that back, tick **Hide banners while moving** in the
  Lab's *Deploy* section; the box shows when a part is marked Banner (not on the fast path, which builds no Banner bone). Flag parts are still struck while moving,
  or folded in Fold mode; beside a banner a flag in Fold mode now hinges at the top of the flags alone, where the banner used to count. **Good to know:** recipes saved before have no such setting and show their banners from the
  next Generate on. A static bake drops the rig and showed its banners all along, so nothing changes there; the
  difference is in the Lab's preview and in an animated bake. A model with banners and no Flag part gets no `Flag`
  bone, and no `Furl` clip unless it has a sail: an animated unit set up on that `Furl` clip needs **Auto-detect**
  in the Animation Lab again (or the box ticked). A model with nothing else that moves (no sail, wheel, oar or wave rock) then has no clip at all, and only the ticked box lets it bake animated. The box hides a banner in the Lab's preview and in an animated bake; a static bake always shows it. On the Blender backend a project copy of `Tools/vehicle_rig.py`
  from before this is refused by name for a model with a Banner part: copy the package's `Tools~/vehicle_rig.py`
  over it, or pick the C# Generate backend. Re-generate and re-bake to apply. Not yet seen in the game.
- **Model Fuser: Fix corners lit from behind** (2026-12-25, a xebec: "after fusion some of the vertices seem to get
  reverse lighting on the sail"). A new box under *Check mirrored parts*, off by default. Each of that ship's sails is
  two skins a hair apart that close on each other at the corners. The download has the skins facing each other; the
  fuse turns them outward, and at each corner the two skins' last triangles lie in one place, wound both ways, and
  keep their winding. A vertex shared by a face that was turned and one that was not gets one normal for both, and the
  smaller of the two is lit from behind: a triangle at each end of every sail's foot, bright on the sail's shadow side
  and dark on the lit one. Ticked, the fuse gives such a corner the normal turned over, on a vertex of its own. Only
  normals change: every face is the face it was, wound as it was. It applies wherever a vertex's normal points more
  than 120 degrees away from one of its faces, whether the fuse's own turning caused it or the download came that way
  (a plate doubled on one set of vertices), and leaves a smooth normal on a sharp crease alone; a face a million times
  longer than it is high is not asked, it has no side. Unticked, the fuse writes the file it always wrote, byte for
  byte, and the report's `normals:` line of each group still counts the corners and names the box, so the report tells
  you when ticking it would do something. Measured on the 56 fused models of one disk, each fused unticked and ticked:
  unticked, all 56 are the files the fuse wrote before; ticked, every face is in the same place with the same winding
  and texture coordinates on all 56, 48 models change, 45,456 corners in all (29,585 at a vertex the fuse had turned
  part of, 15,871 as downloaded), the corners of real faces more than 120 degrees behind their face go from 30,997 to
  2, the vertex count rises by 0.15 % (16,681,428 to 16,706,402 over those 48) and no vertex is left that no face
  uses. A corner on a vertex of its own no longer shares it with its neighbours: faces stay where they are, but a split
  of the mesh by shared vertices sees a few more loose ones. A Vehicle Lab model made from an earlier fused file keeps
  its normals until the source is fused again with the box and generated again. The box is the window's, not the
  group's, and stays as you left it from model to model. Not seen in the game.
- **Vehicle Lab: Links per track** (2026-12-25, a half-track whose tracks are smooth bands with the links only painted
  on: "I want them to move correctly ... like the other tracked units"). A new field in *Spin — wheels & tracks*,
  under *Tread type*: **Links per track (0 = measured)**, for Rigid links. At 0 nothing changes: the track is cut by
  the link the Lab measures. Any other number cuts each track into that many links, whatever it measures. Set it when
  - the track is a smooth band with painted links. There is nothing to measure, so Rigid links left the band on the
    carrier bones and it sagged under the road wheels mid-loop. The Generate log now says so (`no measurable link
    pitch`), names the setting and says how many links the bone wall leaves a track;
  - the model is not in metres (the measurement reads link lengths of 0.04 to 0.5 units);
  - the measured count is off, or you want shorter links: more links wrap the wheels more smoothly, a bone each.
  A counted track takes its centre line from the middle of the band's thickness (a few stray vertices in the track
  part do not move it), its template link from the middle of the ground run (a link the band covers whole, never one
  beside a gap), and levels that link by its own vertices; a measured track keeps its rules, so no existing recipe
  changes. The count is 0 or 4 to 126. The bone wall still caps it (the log warns and merges), *Tread detail* still
  splits a link into cells and the Caterpillar reduce dial still cuts the template link. With *Tracks keep pace with
  the wheels* unticked, more links also make a longer clip. Saved in the recipe (`treadLinkCount`). The Blender backend
  needs the package's `Tools~/vehicle_rig.py`: with a count set, an older project copy is refused by name instead of
  ignoring it. Measured on the half-track that asked for it (two smooth bands per side, fused to one part per side,
  138 units long): 49 links per side, 119 bones, the template's fitted slope -0.002 and -0.003, where a prepared copy
  of the model needed a twenty-run search to get under 0.05.
- **Vehicle Lab: a Caterpillar reduce dial** (2026-12-24, user: "could you make the catapilar a reducable group").
  A new row in *Vertices control*, after *Wheel reduce (%)*: **Caterpillar reduce (%)**, 0 to 95, 0 = untouched. The
  tracks are often the densest part of a tank, and until now no dial reached them. What the dial cuts depends on how
  the track runs:
  - **Rigid links.** Every link of the loop is a copy of one template link. The dial cuts that one link before it is
    copied: laid flat, triangulated, seams welded within each material, edges folded more than 40 degrees kept hard,
    then collapsed to the dial. Every link stays the same link, and the link count, the belt's path and its speed do
    not change - only the shape of a link. The dial's target for a link never goes below 8 vertices, and no vertex is
    carried past the ends of its cell, so the band stays closed.
  - **Static tracks** (the box, or Spin switched off). The tracks are hull geometry: cut like Wheel or Body parts.
  - **Conveyor.** Not applied, and the row is greyed: the conveyor re-cuts its band to short edges so it can bend,
    which would undo the dial. The Generate log says so if a recipe carries the dial anyway.
  - A track under Rigid links without a measurable link pitch is not rebuilt from a link (it keeps its band on the
    carrier bones): the Generate log says the dial is not applied to it.
  The band itself is never cut before the tread is built: its vertex pattern is what the link pitch and the belt's path
  are measured from. The Generate log prints each link's before and after (`VEHICLE CATERPILLAR '<part>' link cell
  ...`); Verify counts the whole tread after a Generate. Measured on one model (a Mark I tank with 42 links a side, its
  recipe of 2026-12-07, outside Unity): the two tracks are 6,048 of the model's 9,668 triangles; at 30 they are 4,032,
  at 50 3,024, at 70 1,680. In renders from the side and from above the track at 50 reads as the track at 0; at 70 the
  band is still closed but the plates' texture starts to smear. Not seen: the dial in the Lab's own preview, and the
  game.
  Recipe key `caterpillarReducePct` (absent = 0); argument `caterpillarreduce=<percent>`, sent only above 0, so every
  other recipe keeps its argument line. Both Generate backends: the C# one writes the same file as Blender, byte for
  byte, on the nine fixtures and on that model at 0 and 50. A project's own older copy of `vehicle_rig.py` is refused
  by name on the Blender backend when the dial is set: it would leave the tracks uncut. The dial has no 2-sided box,
  and the advisor (`tools/advisor`) does not know it.
- **Model Factory: Pack mesh for the game** (2026-12-24). A new box under *Full-size pictures*, off by default.
  The game keeps every unit model in one shared buffer of 16,777,216 indices that no setting can enlarge (F8 in the
  game, *GPU mesh buffer*, `L2 ... idx`). It stores a mesh as quads: two triangles that share an edge make one, a
  triangle without a partner costs a whole quad. Ticked, the bake merges the vertices that are exact copies of
  another, in every attribute, and stores the triangles in the order that lets the game pair as many as it can.
  Triangles are only moved; nothing is simplified. Measured outside Unity, on the 259 body pieces of the 54 models of
  one project that the box can pack: 2.4 % fewer quads in all (0.9 to 6.5 % per model, 2 to 4 % for half of them) and
  1.9 % fewer vertices (27 % on the model that carried the most copies), in four seconds for all of them. A piece is
  left as it was whenever the result would not be smaller or would draw a triangle wrongly that is drawn right now,
  and the bake is refused (the previous bake restored) if the SDK then counts a piece differently from what was
  predicted. The bake
  log says what each piece gained. Body pieces only (not the flag piece); on an animated model only the fragments of
  a *Multi-fragment split* - an animated model that is one mesh is not packed, and the Console says so. A piece that
  would still be over the 16,320-quad draw ceiling is left alone too. Re-bake to apply; untick and re-bake to go
  back. What it does not touch: triangles whose shared corners differ in their normal (hard edges) still cannot pair.
  [Vertex-Budget](../docs/Vertex-Budget.md) has the numbers. When this was written no model had been baked with the
  box in Unity yet; seven are since (2026-12-26). The Bake Tests have eight rows for it.
- **Model Factory: Disable in game** (2026-12-24). The first box of the *Runtime* section. Ticked, the game ignores
  the model completely: the original unit shows (or the model of another pack that owns the pawn) and the model's
  meshes are not loaded, so they take no room in the game's shared unit buffer. No re-bake: **Save settings** and
  restart the game; untick and save to bring the model back. It is the switch the Animation Lab has had as *Disable
  override*; the two boxes set the same field, and each window writes it only when its own box was toggled, so an
  open window of the other kind cannot flip the change back. With HAF's plugin of this version the game's log and
  `haf_load_report.txt` list the models that are switched off (they are not in the F8 Units table).
- **Tech Tree: drag what a technology unlocks onto another technology** (2026-12-20). With Edit ON, drag an icon of
  a card's unlock row (or a row of the side strip's Unlocks list) onto another card: the unlock moves there. **Esc**
  cancels. The effect behind the icon moves as a whole, so the entries one effect makes go together (several
  resources, a unit with the emblematic ones). A hidden copy of it on the same card moves along, because the game
  applies hidden effects too (ENC has one: Chartered Companies' Bank). The note after the drop names the other
  technologies that unlock the same thing: the game unlocks it with whichever is researched first. Staged like
  every other edit, with a **Take back** button per move in the side strip; **Save** writes both technologies.
- **Tech Tree: move a card's image** (2026-12-20). The game puts a technology's image at the same place on every
  card of its tech screen, so an image of another shape can lie over the card beside it. The side strip has a new
  **Offset** row under the Image row: **X** to the right, **Y** down (negative = left, up), with a **0** button
  back to the game's place. Or hold **Shift** and drag the card on the canvas: the image moves, the card stays
  (Shift before the mouse button; not while the whole tree is in view, zoom in first).
  The numbers are in the game's own units (a card is 310 x 116 of them, the image's box 200 x 200), so they are
  the same part of a card at every zoom in the window and at every screen resolution in the game; at most 400
  either way. Staged like a position. **Save** writes the offsets to `Assets/Databases/haf_tech_card_art.backup.json`
  (commit it with the project) and deploys `haf_tech_card_art.json` for the game. **The game shows it only with
  HAF's plugin of this version or later**, after a relaunch (`[Technologies] TechCardImageOffsets`, on by default);
  without it every image is where the game has it. Only the image that stands out of the card moves, the faint
  copy inside the card does not. For a card in the left half of the screen the game opens the card's tooltip
  beside the image: it moves along, and once the image no longer reaches past the card (X = -91 and further left)
  it opens beside the card. If the list of offsets cannot be read, the top of the side strip says so and offers the
  ways out. For an X above 10 or
  below -300 the strip says what the game cuts off at the screen's edge a moment early while scrolling (the game
  hides a card 100 units outside the screen). Two things the window does not show: an image moved onto a
  neighbouring card can lie under that card in the game, and a picture that is not square is stretched over the
  whole box by the game.
- **Opening or reloading a registry window in a project that has no such registry yet no longer waits a quarter of
  a second** (2026-12-20). The wait is for a registry file another program is just saving; it now needs a sign that
  there was a file (Unity's `.meta`, or the game's deployed copy). Measured on the ENC data: a Tech Tree reload
  without a card image list took 637 ms, with one 351.

- **Model Cutter and Model Fuser: a part with lines beside its triangles is no longer skipped** (2026-12-19). Some
  converters keep a model's loose edges as a lines primitive on the part they came from (a Sketchfab `.glb` of an
  `.obj` with `l` lines). Such a part read `skipped: Only TRIANGLES primitives can be split safely`: it was not drawn
  in the preview and took no Split, Tear, cut or group letter, so its triangles never reached the fused model. On the
  Hulk that was the ladder's ropes, the rope bands on the masts, the anchor rope and the flag's pole: two parts,
  18,264 triangles, each refused for one primitive of 9 loose edges. The part is now read as its triangles, and its
  row ends with `+ 1 point/line primitive not drawn`. The parts a Split, Tear, plane cut or Fuse writes for it leave
  the lines out (the report says `1 point/line primitive left out`); a part nothing rebuilds keeps them. A part of
  points or lines alone is still skipped, and so is one that holds anything else besides triangles (a triangle strip
  or fan). A window left open across the update probes its file again by itself. **If you marked such a row ✕ because
  it showed nothing: remove the mark in the file where you made it (on a split output: in the Fuser, or a new Split
  carries it onto the part again) and give the part a letter in the Fuser.** The unseen-faces pass now reads these
  parts as well: they hide what is behind them, and where the pass asks a part (an opted shell in the Fuser) it can
  lose the faces nothing sees, like any other.

- **Model Factory: Full-size pictures** (2026-12-19, static bakes). A new box. A model's pictures share one atlas,
  so each is shrunk to fit: three 8192 px pictures get 3456 px each in an 8192 atlas, and detail one or two pixels
  wide in the source (the year rings of a deck plank) is gone. With the box ticked every picture of 1024 px or more
  gets a texture of its own, at its own size up to the Atlas size, and the faces that use it become draw pieces of
  their own. On that galleon: 4096 px a picture at Atlas size 4096 (1728 px in one atlas) and the full 8192 px at
  Atlas size 8192. Flat colours, flag, banner and nation flag cells, shaded and tiled materials stay in the atlas,
  so a ship with flags bakes as before beside its pictures. At most 8 such textures per model, the largest pictures
  first. Costs: 8 MiB a picture at 4096, 32 MiB at 8192, and a few more draw pieces. **The game needs the plugin
  of this version**: an older plugin draws those pieces with the body's texture. Unit Retexture paints the atlas
  only. The box is greyed out on an animated model. **Bake a model again** after ticking it.

- **Model Factory: Material mode is greyed out on a static model** (2026-12-19). The control reads
  "Material mode (animated bakes only)" and becomes available when an animated configuration is saved. Auto and
  Multi use a packed atlas when multiple albedos are available. Single uses one texture across the whole model.

- **Model Factory: Atlas size 8192** (2026-12-19). One more choice in the Atlas size list, for a model with several
  very large pictures that you look at from close by. The pictures share the atlas, so each gets a part of it: the
  galleon with three 8192 px pictures gets 3456 px a picture, against 1728 px at 4096. It costs four times as much
  as 4096 for the measured DXT1 albedo atlases. At 8192, the texture data was 32 MiB and the text-serialized
  `_Atlas.asset` was 64 MiB. DXT5 doubles the albedo cost when the bake preserves source alpha. The bake
  itself took 2 to 3 seconds longer on that ship. A picture is never packed larger than its own file, so 8192 pays
  only where 4096 still shrinks the pictures: a frigate with 49 smaller pictures gained 1.19 times a side for the
  same fourfold cost. **Bake a model again** after choosing it. The District Factory's list still ends at 4096.

- **Model Factory: one atlas cell per picture** (2026-12-18). A model that uses one texture file under several
  material names (Blender's `Hull`, `Hull.001`, `Hull.002` copies) had that picture packed into the atlas once per
  material, each copy a fraction of the size it could have. Materials whose albedo files hold the same bytes now share
  one cell, so every picture gets more of the atlas: a galleon with 13 materials over three 8192 px pictures went from
  972 px to 1728 px a picture in the same 4096 atlas. Static and animated bakes. **Bake a model again** to get it; the
  log line `one atlas cell per picture` names the materials that share. A material another step reads by its own cell
  keeps one: a flat colour, a part that is tinted in the owner's colour or shows a nation flag, a material with baked
  surface detail or with normal / roughness maps, and a hand-edited copy of a picture (its bytes differ); an animated
  rig with a tinted Flag or a Banner keeps per-material packing, as do whole-atlas UV mappings. Bakes that share
  cells change the atlas layout. Unit Retexture images painted over the old layout need to be updated.

- **Nation flags: the picture's left edge is at the flagstaff** (2026-12-16). A model whose flag is mapped from the loose
  end showed every nation's picture mirrored. The bake now finds the staff's side and mirrors (or turns up) the picture.
  It takes the side nearest to the rest of the model for the staff's; for a model it reads wrong there is a new box,
  **Mirror the nation flag**. **Bake a model again** to get it.
- **Nation Flags window: WebP pictures** (2026-12-16), chosen or dragged in, stored as PNG. Read through Windows' own
  decoder: part of Windows 11; on Windows 10 install the free "WebP Image Extensions".
- **Model Factory: "Flags in the owner's colour" is now named "Tint Flag in owner's colour"** (2026-12-16).
  The checkbox controls Flag tint. Banner parts use the owner's colour in either setting. On static bakes,
  an available nation picture takes precedence when enabled.
- **Model Factory: "Nation flag on the Flag part"** (2026-12-16, static bakes). Tick it and a unit of that model
  shows the flag of the nation that owns it, in the game: the picture set for that nation in the Nation Flags window.
  The bake ships the part marked Flag in the Vehicle Lab (a `.glb`, Convert grid 0, Height-based UVs off) as a draw
  piece of its own and a second time mapped for a flag picture (by the part's own texture mapping, or by projection
  when it has none); a nation without a picture
  leaves the flag as baked, and a Banner part is never given a nation's flag. Needs the plugin of the same date or
  later in the game; an older plugin draws the model unchanged. Off by default: with the box clear a bake is what it
  was. Not yet seen in the game.
- **Nation Flags window** (2026-12-16). `Tools ▸ HAF ▸ Nation Flags`: choose one flag picture per nation (PNG or JPG,
  or drag the file onto the nation). The pictures are kept in the pack's `flags/` folder and mirrored to the game's
  pack folder. The game shows them on models baked with the Model Factory's **Nation flag on the Flag part** box.
- **Vehicle Lab: a Banner role beside Flag** (2026-12-15). Mark a ship's streamers and pennants **Banner** and its
  flag proper **Flag**. A banner always takes the colour of the empire that owns the unit, with the Model Factory's
  **Flags in the owner's colour** box ticked or clear; the box now decides for the Flag parts alone, which keep
  their own picture when it is clear. In the rig a banner is two-sided like a flag, on a `Banner` bone of its own
  (under the `Flag` bone, struck or folded with the flags, until 2026-12-26; since then only with **Hide banners
  while moving** ticked - see the entry above). Needs the package's `Tools~/vehicle_rig.py` on the Blender backend; an older
  project copy is refused by name. Re-generate in the Vehicle Lab and re-bake to use it. Good to know: a part named
  *banner*, *pennant*, *streamer*, *vaandel* or *wimpel* is now guessed Banner on a fresh probe (banner and pennant
  used to guess Flag); a static model already baked with the box ticked re-extracts once on its next bake; on a
  model with a banner, ticking or clearing the box re-extracts, so hand-edited albedos in `static-flags` do not
  survive the toggle. With an empty Model file and the box clear, the Factory reuses the extraction from the
  last successful static bake. With the box ticked and tint available, it prefers the marked extraction.
  If an animated banner shares its texture area with a Flag part, enabling Flag tint can free that area for the mask.
- **Vehicle Lab Verify review fixes** (2026-12-12). Verify explains every disabled Generate, including unsupported
  source-skeleton options beside valid Wheel marks and a missing Output GLB. Source-bone rows cannot borrow a
  same-named mesh's triangle counts: the fast path shows the raw mesh totals and explains that Ignore and reduce
  dials keep the source geometry. Folded sails name their fold chain; gun assemblies explain the recoil bone split.

- **Vehicle Lab: Verify says what Generate will build, and counts the raw model** (2026-12-12). On a ship, Verify led
  with "✗ No parts marked Wheel / Rotor / Tail rotor — nothing will spin" and named nothing else. It now asks the same
  question as the **Generate rig** button: the ✗ stays only where the button is grey, and otherwise the report lists
  what the marks ask for - sails on the Sail bone and what the Furl clip does, flags, rudders, trails and the Deploy
  clip, the Gun bone, oars, Wave rock, two-sided parts, a second model. The statistics start with the **raw model**:
  vertices, triangles and estimated quads as probed, before any dial, and each role's line carries its triangles and
  quads. A quad is what the game's draw ceiling counts (two triangles that share an edge make one, a triangle on its
  own costs a whole one); the estimate is the bake's own. Measured on a frigate: about 78,827 estimated on the
  generated GLB, 79,071 counted by the bake. The raw file can count lower than what Generate writes: that frigate's
  raw file estimates about 71,300 quads on 131,257 triangles, its generated GLB 78,827 on 137,213 (the sails' back
  faces are among the added triangles; why the rest pairs worse was not looked into). The counts come from the
  in-process probe and are not saved in the recipe: press **Probe parts** once in a session; after a probe that ran
  in Blender, or on a recipe just loaded, Verify shows vertices only and says so.

- **Vehicle Lab: a marked sail is enough to Generate** (2026-12-12). On a ship with only its sails marked, **Generate
  rig** stayed grey: the button asked for a wheel, a rotor, an oar, a Wave rock amplitude, geometry work (a facing fix,
  Flip, Two-sided, an active reduce dial) or a sail with **Fold sail at idle** ticked. The same ship had generated
  minutes earlier with Structure reduce at 1 % and went grey when that dial returned to 0. A part marked Sail, Flag,
  Rudder, Trail, Turret, Gun, Muzzle or Cradle now opens the button on its own: for each of them the rig builds a bone,
  a clip or a two-sided mesh from the mark alone. Unchanged: the source-skeleton fast path (it still needs a source
  bone marked Wheel), and a model with only Caterpillar parts marked (a tread without a wheel was not looked at).

- **Yield Icons: Defaults and "% of vanilla"** (2026-12-12). A **Defaults** button under the cluster and shader
  sliders puts the seven of them back to HAF's starting values (the two boxes stay). Beside each value the game has
  one of its own for, the window says what it is against the game's: "118 % of vanilla". The two icon sizes are
  said against the game's own icon for the same amount, using the width actually painted in whole pixels.
  Every setting, button and heading has a mouse-over help: what
  it does, its range, where it starts.
  Help also appears over slider tracks, number fields and colour swatches, not just their names.

- **Yield Icons review fixes:** changing the game's config folder asks before saving unsaved settings to the new
  target, including after a script reload and when both files have identical bytes. A drive root picked with
  **Browse…** keeps its separator and remains an absolute path.

- **New window: Yield Icons** (`Tools > HAF > Yield Icons`, 2026-12-11). The map's tile yield icons, set without the
  game running: a picture per yield, small amounts as that many icons, HAF's own shader (standing icons, a larger
  amount as one icon with its number), and the disc and number of the game's own icons. A preview shows the
  clusters and the single icon as the game paints them on its sheet. It writes `haf_yield_icons.json` in the game's
  `BepInEx/config`, the file the game's own dialog (F8 > Yield icons) saves; there is no copy in the project. The
  game reads the file at launch; in a running game press **Back to saved** in its dialog. Needs the HAF plugin of
  2026-12-10 or later in the game. Three files of the plugin's yield rules now live in this package
  (`YieldIconRules.cs`, `YieldClusterRules.cs`, `YieldIconFile.cs`): the plugin and the window compile the same
  source. Unsaved changes survive a script compile, and closing the window asks. The game's dialog and this window
  each keep a file the other saved in between as `.bak` (the game's side needs the plugin built from this change).
  Guide: [Yield icons](https://sswelm.github.io/HumankindAssetFramework/Yield-Icons#in-the-unity-editor).
- **The newest features' joints are now in the unit suite** (2026-12-10, critical review 7, which removed one line at each
  of five places and saw every test and the push gate stay green). Nothing changes in use; each place now fails a test:
  - *The direct FBX import (#355)*: a Generate on a small static .fbx (two cubes, one turned) must write Blender 5.1's own
    output byte for byte (`Tests/Fixtures/fbx_vehicle`, golden made by `vehicle_rig.py`), and the loader must hand the
    Vehicle Lab the file's own scene. Taking either away (the scene, or the Euler path of the import's world matrices)
    now fails.
  - *The Generate acceptance (#354)*: its comparison of the C# and Blender outputs moved out of the Unity-only test into
    `VehicleGenerateAcceptanceRules`; one side requiring an extension the other does not is tested in both orders.
  - *The Workshop's group ticks (#349)*: Save groups and Fuse write the groups sidecar through one rule
    (`WorkshopRules.GroupsSidecarLines`), tested for its names, ticks and entries.
  - *The yield icons' settings file (#356, plugin)*: the strict read, the parse and the status moved into
    `YieldIconFile.Load`; a file that is not UTF-8 must come back unread and be kept as `.bak` at the first Save.
- **Frame-rate review:** the Vehicle Lab's wave controls now show frames rather than seconds calculated at a fixed
  24 fps. Deploy, fold, recoil and rowing tooltips explain that duration uses the imported scene's rate (24 for glTF,
  the file's imported rate for FBX). The live vehicle parity drill now requires the 24, 30 and 29.97 fps cube fixtures
  to match Blender's complete GLB byte for byte; a named fallback cannot silently remove that coverage.
- **Vehicle Lab: a static .fbx that is not 24 fps no longer generates clips that run too long in C#** (2026-12-10,
  critical review 7). Blender's FBX import sets the scene's frame rate from the file, and its glTF export divides every
  frame by that rate. The C# always divided by 24, so a 30 fps file's clips took 25 % longer than Blender's (a 25 fps
  file's, 4 %). Measured on `183_P.fbx` (30 fps, Spin 0..15): Blender ends every clip at 0.5 s and the C# ended them at
  0.625 s; it now ends them at 0.5 s with the same geometry and animation buffers (its three PNGs differ in encoder bytes
  only, as before). Only the Vehicle Lab's Generate was affected: it is the one C# route that imports an .fbx as Blender
  does. The rig route reads an .fbx as its glTF round trip, and the deploy script imports glTF only, so both stay at 24.
  Three cube fixtures at 24, 30 and 29.97 fps (`tools/fbx-drill/fbx_fps_fixtures.py`) run through the loader and Generate,
  and the test checks every key time against Blender 5.1's; the three outputs were Blender's byte for byte. Of the 17 .fbx
  files in the model library, 7 are 25 or 30 fps, and 3 of those are static and so reached this route. No saved recipe uses
  one directly, but a `_Spin.glb` generated earlier from such a file keeps the old timing until it is generated again.
- **Bake Tests: the Generate backend acceptance no longer crashes on a GLB the reader leaves to Blender** (2026-12-09, the
  user's Bake Tests run). A Lab output that requires `KHR_texture_transform` (an .fbx's texture tiling: BARBAROS_FBX, whose C#
  run falls back to Blender for any texture placement) made the row's own validation read throw on Blender's two outputs. Such
  files are now read for their structure with the extension set aside and compared by their bytes; a difference, a damaged
  file, or the extension on one side only is still a FAIL. The Unity drill's check that a
  missing Blender is explained now accepts the FBX reader's own reason ("not a binary FBX"); it failed on master.
- **Vehicle Lab: a static .fbx generates in C# as Blender imports it, not as its glTF round trip** (2026-12-09, the user's
  Bake Tests: Bredley_Low failed the backend acceptance). The C# read a .fbx through Blender's glTF export of it, with vertices
  split at every seam and quads cut into triangles, while the Blender route imports the .fbx itself. On the Bradley the
  tracks were subdivided from almost twice the vertices and the C# output held 53,007 triangles where Blender's held 35,039.
  Generate now builds the scene the .fbx import makes: welded vertices, quads and n-gons, the file's edges, the importer's
  object order and rotation mode. The Bradley's output is now Blender's, byte for byte, apart from the two packed
  metallic-roughness images, which are equal pixel for pixel. Still sent to Blender by name: a .fbx with a second model,
  brightness, an armature, a hidden node, incompatible UV layer names across meshes, a mesh without an edge list,
  a single mesh whose loose parts would be split, and
  Two-sided, Flip or a part shell on a part that kept its polygons. The vehicle drill now holds .fbx recipes to Blender's
  direct import.
- **Vehicle Lab: preserve an FBX mesh's sharp edges when splitting loose parts.** The split keeps marked edges on
  both the original and copied parts, including their custom-normal boundaries, so hard shading survives Generate.
- **Vehicle Lab, Rigid links: the track can keep pace with the wheels, and no longer loops round a low return roller**
  (2026-12-07, the T-28; user: "the tracks even at highest speed are moving at a snail pace", then "there is also
  something weird going on at some of the wheels").
  - **Tracks keep pace with the wheels** (a box under *Tread type*, Rigid links only, saved in the recipe as
    `treadFollowWheels`). Ticked, the track runs at the rim speed of its own front or rear wheel (the larger of the two)
    at the dialed *Spin degrees*; for a slower or faster track, change *Spin degrees*. *Tread speed* is greyed out
    then. The loop still takes a whole number of spin loops, so the pace is the nearest such step to the rim's (0.3 % off on the T-28);
    Generate prints the rim's travel (`RIGID LINKS pace:`) and the track's (`RIGID LINKS circuit:`), now in the
    status box as well as the Console. With the wave rock on, the clip is the rock's length and the track runs the
    loop as many whole times as comes nearest the pace.
  - **Why the dial's top was a crawl.** *Tread speed* counts quarter MOLDED links per spin loop, two links at most.
    The T-28's track has 171 links of 0.202: 0.4 a loop, beside a sprocket whose rim travels 5.2 in the same loop.
    The whole circuit took 1,290 frames; ticked it takes 90, and the road wheels roll with it (-840 degrees a loop
    where they turned -60).
  - **It is on for a new model and off for a Rigid-links recipe saved before today**, which keeps the pace it was
    made with (the Jagdpanzer and the four Mk I recipes). Tick the box and Generate to change one. A Conveyor recipe
    from before the box has no such pace to keep: switched to Rigid links it takes the wheels' pace.
  - **A return roller the track only sags onto made a loop of links round itself.** The belt's path is drawn tangent
    to each wheel in turn. A top roller that lies under the line between its neighbours' tops asks for a bend the
    other way, and the path answered with almost a full turn round the roller: on the T-28 at the first and the last
    roller of each side, three links doubling back. Such a roller is now left out of the path (the path still
    follows the band's own sag) and Generate says so (`top roller at x=... lies under the belt's line`). On both
    tread types. A road wheel that does not reach the band's line is passed under in the same way.
  - **One saved recipe changes without being asked:** the Jagdpanzer has such a roller behind its skirts (at x 1.52).
    Its loop goes from 13.37 to 12.29 and its links from 27 to 25 per track the next time it is generated. The other
    five tracked recipes come out byte for byte as before.
  - **A new model starts on Rigid links** (2026-12-08; it started on the Conveyor). Saved recipes keep the type they
    name; one without the key is the conveyor it was made with. The Conveyor is still there under *Tread type*.
  - **With the Blender backend** the Lab refuses a project copy of `vehicle_rig.py` from before the box, which
    would run the track at the dial's pace under a greyed-out dial.
  - **Pace fitting** compares the advance at neighbouring cycle counts. Road wheels use their own rigid belt's
    keyed advance when the two tracks travel at different speeds.
  - **Seen** in the Lab's preview on the T-28 ("tread speed is now directly linked to wheel speed", "the wheels look
    fine now, no more pile up") and the Bradley ("it looks significantly better"). **Not seen:** the game. At a Spin
    of -360 in 15 frames the T-28's track moves about half a link per frame; if it shimmers, lower *Spin degrees*.
- **Model Workshop: the per-group ticks are saved with the groups** (2026-12-07, critical review). "Fix z-fighting"
  and "Leave out faces no camera can see" lived only in the window, so reopening a ship (or the editor) and fusing it
  again silently dropped them. They now ride in `<source>.fuse.txt` as `#opt|A|zfight` / `#opt|A|unseen` lines (a
  comment to older windows). Save groups and Fuse with groups write them. Opening the file or choosing Load groups
  restores them for matched groups, and the Splitter refreshes them on every Probe. A group that empties drops
  both ticks. Fused, split and cut outputs carry the ticks with their groups, and a retained output group keeps
  its own settings on a re-split or cut. `tools/workshop_ticks_unity_drill.sh` checks this in the editor.

- **Model Workshop:** Repaired loose mirrored parts keep their winding through later fuses, splits and cuts. The Workshop preview shows their corrected facing. Preview materials keep their authored blend mode when a texture's alpha cannot be read.

- **Previews: a model whose materials are flagged transparent is drawn solid unless it really is glass** (2026-12-07,
  the same T-28; user, after the fuse below had put its faces right: "did you realy fix anything, everything is still
  transparent after the fusor"). Both materials of that download are glTF `alphaMode: BLEND`, and every preview (Model
  Reader, Fuser, the Lab before and after Generate) drew a BLEND material without writing depth: whatever lies behind a
  wall is painted over it, so the tank looked see-through whichever way its faces pointed - the fused file that shows
  its back in 186 of 73,052 cells looked exactly like the one that showed it in 12,957. Its body texture is opaque on
  99.4 % of its pixels (the faces sample a mean alpha of 254.7); its track texture is cut out (22 % clear, 72 % solid).
  A BLEND material is now drawn cut out at half coverage, with depth, unless its alpha is really partial: a base-colour
  factor under 0.98, or more than a quarter of the texture's texels between clear and solid. Glass stays blended.
  The user, with both changes in the editor: "it looks solit both in the fusor and vehical lab". The game is not the
  preview: the bake takes texture alpha as coverage, so tracks like these (60 % of their surface samples a partial
  alpha) can come out partly see-through there - the Factory's "Solid atlas (ignore texture alpha)" is the switch.
- **Model Fuser: "Check mirrored parts" answers for a model that is mirrored as a whole** (2026-12-07, a T-28 from
  Sketchfab; user: "the fusor seem to have had trouble prevenintg the tank getting transparent"). All 72 parts of that
  download sit under one mirrored node. The check compares a mirrored part with the plain parts it is welded to, and
  that file has no plain part: it judged 0 of 35, every part kept the glTF reversal, and the passes after it turned
  most of the hull back but not the turret's main island (1,275 faces, every direction signal weak). Counted from ten
  directions (above, below, four sides, four obliques, a 0.09 grid): the fused file showed its back in 12,974 of
  73,052 cells, the turret in 6,586 of its 8,131.
  - **The parts answer for themselves.** A part stored already facing outward carries normals that point the way its
    stored faces do. In a file with no plain part at all, each mirrored part is asked that: nine in ten of its faces
    must agree, and then its reversal is undone; every other part keeps it (a part without normals among them). On
    the T-28 that is 27 of the 35 grouped parts; the other 8 are stored the standard way and say so. The report line
    reads "this file has no plain part to compare a mirrored part with, so each of this group's ... answered by its
    own normals". A part here is what a fuse group can hold: a node with a mesh of triangles and no skin.
  - **The parts in no group are answered too.** The T-28's 36 wheels are separate parts, so none is in a fuse group,
    and the Vehicle Lab reverses every mirrored node it is handed: 4,004 of the 4,041 cells of the loose parts showed
    their backs. In such a file a mirrored part outside every group that gives the same answer gets a copy of its
    mesh with each triangle's index order reversed (vertices, normals, name and node as they were). The report says
    how many, under the last group.
  - **Measured after, same count:** 186 of 73,052 cells (turret 0, loose parts 0, tracks 24, hull 162). The download
    read as stored shows 2,812: its 8 standard parts are inside out that way, so neither reading of the file was
    right for every part.
  - **What the normals were checked against.** On that file the 64 parts whose normals point with the stored faces
    show the stored front in 67,019 cells and the back in 6; the 8 others show the stored back in 2,729 and the front
    in none.
  - **With the box off** such a file now says so: each group names the mirrored faces still reversed in what it wrote
    (the turret: 1,329), and the status leads with them, as it does for a ship; the last group also names the
    mirrored parts in no group that the box would turn (the T-28's 37, 10,676 faces). The bytes with the box off are
    what they were.
  - **Every other model is written as before.** A file with even one plain part is not asked its normals, however
    few seams it judges. Each of the 39 files with a fuse sidecar was fused from a snapshot by the build before the
    change and by this one, the box on and off: with the box on 38 are written to the same bytes (all but the T-28),
    with the box off all 39, and no report line of the 38 differs.
  - **The Vehicle Lab's preview now draws a mirrored part the way Generate makes it.** Generate flips the faces of a
    part whose node mirrors, as glTF asks; the preview shown before Generate drew such a part as stored. So the old
    fused T-28 showed its wheels' fronts in the preview and their backs in the generated unit, and the new file would
    have shown the opposite. The preview reverses those parts now. Measured outside Unity on the triangles in the
    order the preview hands them to Unity: 12,974 see-through cells for the old fused file and 186 for the new one,
    and all 38,074 triangles face the way Generate's do. On a ship with mirrored parts in no fuse group the preview
    will now show those parts as Generate has always made them. The Bake Tests row "In-process probe preview"
    compares the facing as drawn (it compared the stored order, which is why it never saw this).
  - **To get it:** tick **Check mirrored parts**, Fuse again, open the new file in the Vehicle Lab and Generate.
  - **What was run and what was not.** Everything above was measured outside Unity, on a snapshot of the files: the
    fuse, and the Lab's C# Generate on the old and the new fused file with no roles marked (12,974 and 186 cells,
    the ten numbers of the count). The user then fused the tank with it in the Model Fuser (the report's lines as
    above, 36 loose parts turned; the file counted again: 186) and probed it in the Vehicle Lab: with the preview
    change of the entry above, solid, wheels and turret included. Not run: Generate inside Unity, the Bake Tests,
    the game.
  - **Not changed:** a ship whose loose mirrored parts face inward (they are as they were); a model mirrored as a
    whole that still has a plain part somewhere; and the Fuser's own preview, which draws every part as stored, so a
    loose part turned by this rule looks inside out there and right in the Lab.
- **Vehicle Lab: Rigid links are cut from the band as modelled** (2026-12-07, the Mk I heavy tank; user: "but why does the
  animated tracks increase the quads?"). The tread step subdivides a band to 6 cm edges so a conveyor can bend round the
  wheels, and Rigid links took their template link from that subdivided band: the Mk I's 312-triangle band became 42
  links of 1,728 triangles, 145,152 triangles for the two tracks of a 152,392-triangle model, six draw fragments. The
  subdivided band now only measures (the cells, the template link, its slope); the link is cut from the source faces at
  its cell's two ends where the cut is square to the path. Concave faces with multiple crossings are triangulated
  before the cut, and each cell is copied before the next cut. The Mk I's tracks: 144
  triangles a link, 6,048 a track instead of 72,576; the Jagdpanzer's 2,160 instead of 16,227. The links look the same
  and still meet end to end; a link of a band modelled as long flat faces is now those flat faces (the subdivided template
  added a small bulge in the middle of each, from its extra vertices measured against the curved path). **Generate
  again** to get it; the conveyor did not change.
- **Vehicle Lab: Verify counts the tread step and Double-sided.** Verify uses the measured tread vertices from the
  last successful Generate when all marked treads were measured and the sources, markings and rig settings still
  match. Before a matching run, the projection stops before the tread step. Double-sided adds estimated back-face
  vertices for the eligible parts on the mesh-rig path.

- **Model Factory: a "Bake surface detail" box** (2026-12-07, the Mk I heavy tank; user: "the web version somehow looks
  to have more contrast/detail compared to the preview", "making it look more like this"). Sketchfab draws a model with its
  ambient-occlusion map, its normal map and its metal reflections; the game takes the colour texture alone, so the same
  model looked flat and washed out. Ticked, the bake paints the three into every material's colour before the atlas is
  packed, each with its own strength (0 = off, 1 = default):
  - **Occlusion**: the occlusion map darkens grooves, gaps and the undersides of overlapping parts. The dial scales the material's own occlusion strength.
  - **Relief (normal map)**: the normal map lit from the upper front - an edge facing the light brightens, one facing away
    darkens, a flat surface stays as it is. The light is fixed in the texture: it reads as surface detail, not as the sun.
  - **Metal sheen**: where the metal map says shiny bare metal (tracks, barrels), the colour is pulled toward a silver grey.
  The maps come from the GLB/glTF used to extract the albedo, including the prepared material order for static models.
  A re-bake with the Model file empty uses the recorded extraction source when it is still available and current.
  The bake preserves dark detail in shaded atlas cells and leaves the extracted textures untouched. The Console lists
  the maps it applied and gives a reason when it skips a map or cannot verify the source. These settings are saved per
  model and default to off for older entries.

- **Vehicle Lab: Rigid links fill every link exactly** (2026-12-07, the Mk I heavy tank; user: "the tracks look lightly
  angled - in the original model they look interlocked", "I can look through the caterpillar"). Every link is a copy of one
  template link, and the template was the faces whose centre lies in its cell: a face across a cell end stuck out past one
  end and was missing at the other, so on a flat band with painted plates the copies came out as tiles with gaps between them
  and ragged ends, each tilted 4 degrees (the band's slope against the smoothed path). Molded links hid it: the cut falls in
  their gaps. The template now takes its cell's faces and its two neighbours', keeps those reaching inside the cell, takes
  the band's own slope out before pulling vertices back to the cell's two ends, and the
  Console names it: `rigid template cell N: ... slope ... levelled, ... vertex(es) pulled to the ends`. On the Mk I the
  top-run links went from 3.8-4.2 to under 0.5 degrees against the path, the gaps closed, at about 5% more faces.
  Re-Generate a rigid-links tread to pick it up.
- **C# Generate: a mesh with no sharp face or edge gets Blender's vertex normals** (2026-12-07). Blender gives every corner
  its vertex's normal when no face and no edge is sharp; the C# walked the corner fans, the same thing except where two
  sheets touch in one vertex. The Mk I's rigid links have one such vertex per link, and the C# export split each where
  Blender's kept one (a byte difference the parity drill caught on the user's recipes; no visible change).
- **Model Factory: a "Solid atlas (ignore texture alpha)" box** (2026-12-06, the Mk I heavy tank; user: "could you make this
  a checkbox?"). The game draws a texture's alpha as see-through, and the bake keeps a source texture's alpha whenever more
  than 1% of it is not opaque. The Mk I's track texture carries alpha it never meant as transparency (a glTF cut-out at 0.3
  whose visible pixels all pass it), and its tracks came out about 45% see-through in game. Ticked, the box bakes a fully
  opaque atlas (DXT1) whatever alpha the sources carry; off, real transparency (leaf cards, glass) is kept as before.
  Saved per model in the registry (`opaqueAlbedo`); an entry saved before it reads off. Re-bake to apply.

- **Vehicle Lab: a Secondary wheel role** (2026-12-06, the Mk I heavy tank; user: "an extra group called secondary wheel,
  which rotate like a wheel but are ignored for the track"; "also very useful for half tracks"). A tread takes the frontmost
  wheel on its side as its sprocket and the rearmost as its idler. The Mk I's steering tail wheels stand a metre behind its
  tracks: marked Wheel, the tail wheel became the idler, the belt was built round it (18.85 for a 17.3 track) and the extra
  length bunched up across the hull's rear; a half-track's front wheels do the same at the front. **Secondary wheel**
  (dropdown) marks such a wheel.
  - It is a wheel in everything else: its own bone, the spin, the rolling-contact speed on the ground, the Wheel reduce
    dial. A tread never uses it as its sprocket, idler, road wheel or return roller, and neither do Static tracks.
  - The Console lists them: `VEHICLE secondary wheels: N of M wheel(s) spin but carry no tread: <parts>`. A wheel made
    of Secondary wheel parts alone counts; one part of another role in its cluster keeps it a tread's wheel.
  - Both Generate backends do it. A project's own copy of `vehicle_rig.py` from before the role is refused by name with
    the Blender backend: it would ignore the role, so the wheels would not spin and the tread could still wrap them.
  - A recipe without the role keeps its argument line (the `secwheels=` tag is sent only when a part is marked).

- **Model Workshop: the plane cut lies at any angle** (2026-12-05, the Dragonne's propellers; user: "I can currently
  only cut on a X, Y or Z axis and not diagonally when in this case the propeller is angled"). The flat-plane rule
  gains a fourth axis, **Along the part**: square to the part's long axis (the principal direction of its surface,
  area-weighted, so a dense propeller hub does not outvote a long plain shaft). It also gains two **Lean** sliders
  that tip the plane from square to any angle (toward the other two world axes, or up/down and sideways for the
  long axis). Position runs between the part's ends along the tipped normal. The preview and the writer judge each
  triangle by one shared rule on the same float coordinates, so yellow is still exactly `_CutA`. An axis cut with no
  lean writes the same bytes as before and keeps its old settings identity, so existing outputs keep their marks.
- **Model Workshop: Split says why it wrote nothing** (2026-12-05, the same propellers marked Tear). When the checked
  parts produced no split, no tear and no deletion, the status pointed at "warnings in the console" that were only
  logged after a write. Now that path logs the split's and the tear's warnings and details (and the deletion's
  warnings). The status reads *Nothing written*, names what produced nothing (Split, Tear, deletion), and points at
  the Console only when something was logged there. When Tear ran cleanly and cut nothing, it adds that Tear looks
  for separate islands across the model's centreline, and that a part needing a flat cut takes Plane cut.
- **Model Workshop: "Fix z-fighting" is ticked per fuse group** (2026-12-05, the Sultanhisar torpedo boat; user:
  "something is going seriously wrong in the fuse step with the railing", then "we need to apply the Z fighting more
  targeted on a selection group rather than globally"). The window-wide box lifted, in the railing group (313 parts),
  2,455 faces by up to 0.15 units - the rails are 0.019 thick and the pass's gap 0.024 - and 2,133 of the group's
  15,072 triangles moved further than a rail is thick: stretched flags at every rail/post junction. The box is gone;
  the tick now sits under the group's name (View mode → one group), beside *Leave out faces no camera can see*, and
  the fuse options list the ticked groups. A group not ticked fuses exactly as with the box off, a ticked one exactly
  as with it on (on the Sultanhisar with A and U ticked: those two meshes byte-equal to the box-on fuse, the other 15
  to the box-off one). Like the unseen-faces ticks, they are kept with the window and cleared when another file is
  opened; a window that had the old box ticked starts with no group ticked. A tick belongs to its letter while the
  group has a member: emptying the group clears it, and Load groups clears it unless one of its parts keeps the
  letter, so a letter reused for another group starts unticked (review of PR #340).
- **Model Workshop: an optional "Fix z-fighting" box for the fuse** (2026-12-04, user, on the PreDreadnought's bow:
  "there is some Z fighting going on ... it is also visible in the preview"; "we need an optional checkbox which can
  fix those z fighting issues when fusing"). Some models carry two surfaces in one place looking the same way - a
  lighter band on the hull, a plate on a deck. Every renderer must pick one per pixel: streaks and ragged edges that
  change with the camera.
  - **Ticked** (Model Workshop; off by default; per group since the entry above), the fuse looks, within each group, for
    a sheet lying within 0.06 % of the model's longest side of another sheet that looks the same way (within 5
    degrees) and covers it, and lifts the one on top until it stands a twentieth more than that clear of the other.
  - **Which is on top:** the one that already lies in front where the measurements agree and at most a tenth lie
    within a fiftieth of the gap. For near-coincident sheets the fuse compares covered surface share, then size,
    then source order. Each sample contributes once per neighbouring sheet.
  - **What moves:** the faces that lie on the other sheet, by their vertices; the rest of their sheet follows at the
    shared vertices and changes shape there. The fuse resolves stacks from the bottom up with up to four lifting
    passes. Conflicting heights and circular layer orders are reported and skipped.
  - **The report** has a line per group starting `z-fighting:` - what was found, lifted and left, or that no two
    sheets lie on each other, or that the weld is not 0.
  - **Measured on the PreDreadnought** (21 groups): 4,048 faces lifted, by 0.09 units for most (0.004 game units at
    the ship's bake size). Same-way parallel faces lying within 0.0104 units of a face that covers them: 13.1
    square units before, 5.9 after, and the hull group's 6.2 at the bow - the report's place - are gone. The fuse
    took 3.6 s instead of 2.2 s. With the box off the fused file is byte-identical to before.
  - **Not covered:** surfaces of two DIFFERENT fuse groups lying on each other (most of what is left on that ship
    within 0.08 units: 44 of 74 square units remain); a sheet lying on itself (one large deck triangle there, 5.8
    square units); surfaces that CROSS at a shallow angle (the same ship's band and hull meet at 10 to 14 degrees:
    that is geometry, and a first cut that took 20 degrees for "the same way" moved thousands of faces by up to 0.8
    units and turned the band's straight edge wavy); faces looking opposite ways (the hidden-twin pass, and the bake's
    own gap for the game); a weld above 0.
  - **Reviewed on 2026-12-05 before the merge** (an independent pass over the rule with shapes of its own). Fixed:
    a face the fuse had rewound was moved by the wrong two of its corners in the second and later looks; which of
    two sheets exactly on each other rose was decided by the last place of a sum (a small sheet of side 9.6258 on a
    large one stayed under it; of two equal sheets "the later" was a coin flip); one corner 0.000003 of the model's
    length low put a whole hull on top of its band; faces that had no direction to go were counted as lifted. On
    the PreDreadnought the fixed pass lifts the same 4,054 faces and writes 25 of the file's 183,384 triangles
    elsewhere than the build the user looked at in game, by 0.035 units at most (0.002 game units). A second
    review the same day (stacks from the bottom up; contradicting pairs and circles left and said; one vote a point
    and sheet) lifts 4,048 faces and writes 294 triangles elsewhere than that build, by 0.18 units at most (0.008
    game units); the hull group ends with 46 faces within the gap of another sheet for 148, and one pair of another
    group is left as contradicting (7 faces).
  - **Known limits** (`docs/Review-Backlog.md`): a hull stored as loose triangles can rise over its band. A plate
    with hard edges can leave a slit. Two faces of like size overlapping in part can go unfound. Look at the
    fused model in the preview before baking.
  - **Seen in game by the user** after a fuse with the box ticked, a Generate and a bake the same evening: "it seems
    to work correctly, no more z fighting is seen in game". (Their fused file was byte-identical to the headless run
    measured here. In the baked game mesh, faces of another colour lying within 0.0005 game units of a face covering
    them went from 294 triangles to 149; my own renders have exact depth and show no z-fighting either way.)
- **Model Factory: two-sided parts look right in game** (2026-12-04, user, on the PreDreadnought's turrets after the
  Turret 2-sided box: "it doesn't look that good in game"). The domes showed black and white triangle patches in game
  while the Factory preview was clean.
  - **Cause.** A two-sided wall is a face and a reversed copy on the same three positions. Unity draws the copy only
    from behind. The game misdraws the two when they lie in one place. Why is not established; the baker's own
    double-sided option already keeps its back shell off the front one.
  - **Measured.** In the baked mesh 16 % of the visible turret surface had such a copy on it. One bake with a
    different treatment on each dome, looked at in game: copies moved 0.002 game units inward were clean; copies left
    in place but given the outer faces' normals were still patched.
  - **The bake now moves every such copy off its face.** A place belongs to the first triangle drawn on it; every
    later one wound the other way moves 0.004 game units along its own facing direction. The first face, and every
    face that is no copy, keeps its vertices and positions to the bit. Copies that share a vertex and look within 30
    degrees of each other move together; one that looks elsewhere gets a vertex of its own there. Normals and UVs
    stay.
  - **On the PreDreadnought:** 3,744 copies moved, 6,393 vertices moved, 185 added, about 50 ms. Every copy ends at
    least 0.0038 off its face; a second run finds none left on one. None of the other 185,597 triangles is moved or
    renumbered. Baked, rebuilt and looked at by the user: "in game it looks also good".
  - **Static import preserves polygon order on meshes with reversed copies.** Unity's polygon optimization put the
    copy first on 681 PreDreadnought pairs. **Winding fix** keeps each copy facing opposite its original so the bake
    can separate the two faces after winding repair.
  - **Re-bake** a model with two-sided parts that was baked before this. Console line:
    `[Factory] <name> coincident twins: ...`. The Lab's output and Generate are unchanged.
  - **Static bakes only.** A unit on the animated bake path is not covered.
  - **Two wrong turns on the way.** I first read the test's two domes the wrong way round and built the other
    treatment (equal normals) into the bake; the user's next look in game showed the patches unchanged. The cut after
    that moved BOTH faces of a pair 0.002 each, and the user saw it in game: "all turrets now look much better". A
    review of that cut then measured what moving the outer face cost on the ship (823 joins to neighbouring faces
    opened by 0.002, 2,198 faces outside any pair tilted by a moved corner) and found shapes it did not part at all
    (a welded box and its reverse, a cone's tip). Only the copy moves now.
- **Vehicle Lab: a turret that is open underneath gets a floor** (2026-12-03, user: "regarding turret, I think they
  should always be closed if it's detected they are open on the underside so you won't see the deck"). A ripped turret
  is often a shell with no floor, and through its gun ports the game shows the deck under it. With the Turret group's
  **2-sided** box checked, Generate now checks every Turret part, shell by shell, and closes the open ones.
  - **The 2-sided box is the switch** (2026-12-04, user: "the turret floor should only be applied when the option 2
    walled is enabled ... the 2 sided checkbox, otherwise it would not make sense"). The versions pushed before made
    the floor for every Turret part; without the box a Turret part now comes out exactly as before this entry.
  - **Open underneath** means a closed ring of open edges in the shell's bottom tenth that spans at least a quarter of
    its footprint. Gun ports, hatches and cracks stay open; a closed turret and a flat plate are left alone.
  - **The floor is not at the rim.** The Barbaros' dome rims lie 0.1 to 0.2 units under the deck planks, so a floor
    there would be under the deck. It is a level cut through the turret's own wall at the sill of the lowest gun
    port, flush with it (user, on the first version, which lay a little lower: "the floor should be raised to the
    level of the turret ring, that way it should cover the full surface"). Without a port: a tenth of the height up.
  - **An opening in the shell's upper half is no port** (an open top, a hatch in the roof): a floor at its sill is a
    lid. The first pushed version took any opening; a gun tub got its floor on its top rim and a roof with a hatch
    got one in the roof's own plane (found by the review of the PR, on rebuilt shapes; the Barbaros has neither).
  - **The floor is one flat colour:** the texture at the middle of one wall face it touches, in that wall's material,
    facing up, without the wall's file normals. The first pushed version gave each floor corner the UV of the wall
    corner under it, which stretched the floor's triangles across the atlas: each of the Barbaros' two larger floors spanned
    0.24 of its texture's area (grey there, so it passed for a floor), and on a fixture with file normals a floor corner
    looked 40 degrees off straight up.
  - **Each shell is cut from its own faces only.** A turret of 53,000 triangles carrying 400 small boxes open
    underneath took 6.6 s in this step and takes 0.25 s (Blender 5.1, measured); the output is the same.
  - **Measured on a copy of the Barbaros recipe** (through Blender, outside Unity): 3 of 3 domes closed with 150
    triangles at 24 % of their height. With the Turret 2-sided box on, that pass then doubled 900 faces of the
    turret part where it had doubled 1,576. Rendered with one colour per mesh from 30 and 62 degrees above the
    horizon, the deck showed through both ports before and the turret's own floor, flush with the sill, after.
  - **A saved recipe with the Turret 2-sided box and such a turret comes out different** (the floor's triangles,
    fewer doubled faces). Bless its Bake Tests goldens again. Every other recipe is unchanged.
  - **Both Generate backends** make the same floor, byte for byte. A forked boundary cannot set the sill, and a
    self-intersecting cut is skipped. When a recipe has Turret parts under the 2-sided box, Blender Generate names
    and refuses a project copy of `vehicle_rig.py` that predates the floor.
  - Not on the source-skeleton fast path.
- **Vehicle Lab: a Secondaries reduce group** (2026-12-03, user: "create an extra reduce group called secondaries").
  The secondary armament - casemate guns, small mounts, their shields - had to share a dial with the main battery
  (Gun, Turret) or with the superstructure. **Secondaries** is a role of its own (dropdown, or key `Y`) with its own
  **Secondaries reduce (%)** dial in Vertices control.
  - It cuts like Turret and Gun: seams welded within each material, then the collapse. Below zero it adds vertices,
    like every weld dial. The dial ends in a **2-sided** box like its neighbours.
  - Secondaries parts stay rigid with the hull. They get no bone: they do not turn, elevate or recoil.
  - Not guessed from part names: mark the parts yourself. *Show only* and *Mark all shown as* list the role.
  - Nothing changes for a saved recipe: the rig is told about the group only when a part is marked.
  - On the Blender backend, a project's own older `Tools/vehicle_rig.py` would leave the parts uncut without a word.
    Generate stops and names the file instead.
  - The Model Fuser's *Leave out faces no camera can see* counts a Secondaries part as standing still.
- **Vehicle Lab: Two-sided is now a box on a group's reduce dial** (2026-12-03, user: "right now 2 sided is a
  separate group but I would like it to become a property per group which can be enabled with a checkbox after the
  reduce percentage"). A part could be Two-sided or belong to a reduce group, not both: a see-through deckhouse marked
  Two-sided lost its Structure dial. In **Vertices control**, the Default, Shroud, Railing, Chain, Turret, Gun,
  Secondaries, Window, Structure, Body, Deck and Detail dials now end in a **2-sided** box. Checked, every part of the group keeps its role
  (its reduce dial, its bone) and gets the Two-sided pass after the reduction: a copy of every face whose back can be
  seen, on the same place, facing the other way.
  - **The other dials show a greyed box that says why.** Sail and Rudder double every face already. Wheel
    parts are looked up later as one mesh per bone (the spoke snap) and a two-sided part ships
    as a mesh of its own. Rigging beside sails rides the Sail bone, where the canvas rule would double all of it.
    Oar, Flip and Preserve are promises about the winding. For one such part, the **Two-sided** role is still there.
  - **The Gun dial has the box too** (user: "the gun should definitely be able to be 2 sided, but only on the inside
    of the barrel which is visible from outside"). That is the pass's own rule. On a hollow barrel of one wall it
    copies the bore faces you can see through the muzzle and leaves the outside and the deep bore alone: on a test
    tube of radius 0.1 and length 6, 59 of 128 wall faces, all within 1 of the muzzle. Under recoil the tube still
    slides with the barrel; the breech clearance used to look the barrel up as one mesh by name and now counts a
    two-sided tube with it (Blender script and C# backend). A muzzle brake marked Muzzle is in no reduce group and
    gets no copy. Marking it Gun gives it one, but the muzzle tip is then measured from the tube's box and no longer
    pinned to the brake.
  - **Nothing changes for a saved recipe.** No box is checked until you check one, the Two-sided role works as before,
    and the box is saved with the recipe (`structureTwoSided` and eleven like it).
  - **What to expect.** Parts of a checked group are skipped by *Fix inside-out faces* and by the Double-sided switch
    (the part list says so), and each ships as a mesh of its own. Fuse a model of hundreds of small parts first.
  - **Measured on the Barbaros** (a copy of its recipe, through Blender, outside Unity): with the Structure, Turret and
    Detail boxes checked, five more parts (73,128 vertices) went through the pass. 2,340 faces were doubled, 1,576 of
    them on the turret, which had been through its -25 dial first and stayed on the Turret bone; one Structure part
    gained nothing. The output went from 6 meshes to 10 and from 187,423 triangles to 189,763. Generate took 74 s
    where it took 14 s. The C# Generate route was not timed.
  - **Before checking the box of a large group** (from the review of the change, each measured or named as not):
    - *Time.* Generate stops at five minutes. With the Body and Default boxes checked, the pass's stage took Blender
      145 s on the España (14 parts) and 208 s on the Khelandion (7 parts), four runs at once. The window warns past
      200 two-sided parts.
    - *Fix inside-out faces.* The fix judges each joined mesh about its own axis, and two-sided parts leave their
      bone's mesh. With those two boxes checked it wound 37 of 9,963 triangles of the Khelandion's remaining hull mesh
      the other way than without them, and 594 of 67,858 of the España's. The window says so when both are on. A part
      marked Two-sided, Rudder, Preserve or Flip always had this effect.
    - *The Model Fuser's unseen faces.* A group opted in there loses its hidden faces, and the pass, which also looks
      from below, can then double the shell that is left. Nothing becomes see-through. Reasoned, not measured.
    - *The Default box* leaves the importer's bone-shape placeholder check as it is: a Default part with an
      `Icosphere` name is still removed when it is one. On the Blender backend that needs the current
      `Tools~/vehicle_rig.py`; an older copy in the project is refused by name.
    - The header's `2-sided` now means a group's box; the Double-sided switch reads `double-sided` there.
  - The pass itself is unchanged: the box adds the group's parts to the list the Two-sided role already sends. (The
    rig script did change for the Gun box's breech clearance and the Default box's placeholder check: a project that
    keeps its own copy of `vehicle_rig.py` needs the current one, and Generate through Blender says so by name.) That
    list now travels in a file of its own (`<output>_twosidedparts.txt`); `<output>_twosided.txt` still lists the
    role's parts alone, because it is read back as the role of a part.

- **Model Fuser: a file cut by Split no longer fills the machine's memory** (2026-12-02, user on the Barbaros: "it
  almost caused a system crash despite CPU not getting higher than 30%"). The Model Cutter's Split writes each child
  as its own triangle list over the vertices of the mesh it was cut from, and the Fuser read that whole vertex buffer
  once for every part. The Barbaros has 242,683 vertices in 2,035 parts; its 20 groups read 178 million between them,
  Unity reached 24.6 GB on a 32 GB machine and Windows started paging. The Fuser now holds a buffer once per group.
  - **The fused file does not change.** Fused again, the Barbaros comes out byte for byte as the file the Fuser wrote
    before, and so do all 34 ships with saved fuse groups at weld 0. At other weld settings, with other groups, and
    on Split aircraft and vehicles, 117 more comparisons came out the same. There is no need to fuse anything again.
  - **Memory and time**, measured outside Unity on the same machine: the Barbaros (its 20 groups of that day) in about
    2 s with 0.8 to 1.0 GB at the peak. The same file with its 12 groups of the day before: 26.4 s and 5.4 GB before,
    1.6 s and 0.8 GB after. The 34 ships together: 294 to 314 s before, 185 to 211 s after. 25 of them held more
    vertices than their triangles use; the others cost what they did, within a tenth either way. A ship whose cost is
    not in this step keeps it: the Saleg's Revenge still peaks at 9 to 12 GB. Inside Unity nothing was timed: the next
    fuse report's `timing:` lines say it.
  - **The summary line's first number is now the vertices the parts really have**: `5919 -> 5794 verts` where it
    read `1303005 -> 5794`. A group cut from a larger mesh ends its report with a `shared buffers:` line that says how
    many more vertices the fuse kept for the weld. The Bake Tests' Workshop row keeps the number it always recorded
    (the size of the vertex buffers the parts were read from), so **no golden has to be blessed again**.
  - **The lap/trim strip warning names other parts on such files.** It counted the buffer's other vertices as each
    part's own, so on the Barbaros every listed part read `100% verts shared`. It now names 379 parts there where it
    named 426; on 10 of the 34 ships the list changes, by 1 to 19 parts (seven ships fewer, three more). The warning
    is advice and changes nothing in the file.
  - **The weld distance is still a share of the whole mesh's length for parts cut by Split**, not of the group's.
    That is what it has always been for such parts, though the dial said "each group's length"; the tooltip and the
    report's header now say so. Parts with vertices of their own are measured by their group, as before.
  - **The Fuser's list counts the same way.** A row cut by Split shows the vertices its own triangles use, where it
    showed the vertex count of the whole mesh it was cut from: the Barbaros' 2,035 rows summed to 192,945,005
    vertices and now sum to 249,866. **"Hide parts under (verts)" therefore hides small Split parts now**, which it
    never could. The slider keeps the value you left it at: at 1 nothing is hidden, above 1 such rows drop out of
    the list (they stay in the file and still fuse or split if marked). A part the Workshop cannot split keeps its
    buffer's count; a part without triangles shows 0 and is never hidden.

- **Vehicle Lab: Save asks before it puts another model into a loaded recipe** (2026-12-02). With the Centurion's
  recipe loaded, the reporter browsed to the Barbaros, marked its parts and pressed Save. The Lab saves under the name of
  the recipe loaded last, so `rss_centurion_split_fused.json` became the Barbaros; a second Save replaced its `.bak~` as
  well, and the Centurion's 3,194 marked parts were gone from the project (restored from a backup of 25 November).
  Browsing to a new file with a recipe loaded is also the normal way to re-point a recipe at a revised export, and the
  Lab cannot tell the two apart. So when **Raw model** is another file than the loaded recipe was saved for, Save now
  asks once:
  - **Re-point**: the same vehicle in a new file. The recipe keeps its name and takes the new model. Its old state is
    kept as `<recipe>.json.bak~` as before, and also as `<recipe>.json.<old model>.bak~`, which the next Save does not
    replace.
  - **New recipe**: a different vehicle. Saved under the new model's own name; the loaded recipe and its backup stay
    as they are. If a recipe of that name exists already, Save asks before replacing it. An Output GLB still left from
    the other model is replaced by the usual suggestion beside the new model.
  - **Cancel**: nothing is written.
  After either answer the recipe on disk names the model in the window, and Save is silent again. A Save with the same
  model is unchanged: no question, also for a recipe kept under a name of your own.
  Also: a recipe removed with **Remove** no longer counts as read, so the next Save onto an existing recipe asks
  first; a **Raw model** that is a folder saves `vehicle.json`, not a file called `.json`; a path pasted with quotes no
  longer ends Save in an error; and a loaded recipe that cannot be read is asked about, not assumed to be this model's.
  From two reviews of this fix, before it was merged:
  - Two models with the same file name: **New recipe** saves under the first free numbered name (`scene_2.json`).
  - A separate backup is **never replaced**: when its name is taken it is numbered (`... .2.bak~`), and a recipe that
    states no source is kept as `<recipe>.json.unknown-source.bak~`.
  - A recipe **changed on disk while Save asks** is left alone; Save stops and says so.
  - Save also asks when the parts in the window were **probed from another file** than Raw model holds. Probing the
    Barbaros and then putting the Centurion's path back gave a recipe and a window that agreed, so nothing was asked,
    and the Centurion's recipe would have taken the Barbaros' parts.
  - A **Raw model emptied** with a recipe loaded is asked about too. Saved unasked, the recipe stated no source.
  - A recipe that **cannot be read at all** no longer replaces its `.bak~`, which may be the last good state; the
    damaged file is kept in the separate backup only.

- **Vehicle Lab: a negative reduce dial adds vertices and rounds the part** (2026-12-02, user on the battleship
  Barbaros: "this model was pre optimized and I think they reduced vertices too much which especially on the turrets
  looks awkward ... the opposite of reduce and set a negative value to add vertices that smooth the object"). Every
  reduce dial except Rigging, Shroud, Railing and Chain now runs from -100 to 95. Below zero the tier adds vertices
  instead of removing them: **-50 = up to 50 % more** than the part has once its seams are welded, and -100, the end
  of the dial, up to twice as many (the reporter, after trying it: "considering the effect of -25 is huge, I think -100
  should be the max smoothing setting"). What it does:
  - The vertices the part has never move, so it cannot shrink; a flat side bulges out to the round its corners lie on.
    New vertices are put on the rounded surface between the old ones; UVs and vertex colours are blended at each.
  - An edge folded more than 65° stays hard (a box stays a box, a dome keeps the line at its foot); an eight-sided
    or six-sided tube becomes round.
  - Vertices go where they round the part most, and a ring is rounded whole or not at all. A flat part gains nothing.
    The Generate log says what was added: `VEHICLE TURRET 'Fused_T_Barbaros_Part_733': 1722 -> 2141 verts (welded
    from 3813 raw; dial -25% = target 2152; vertices added)`.
  - A small part on its own needs a lower dial than a large one, and some need more than the dial has: an eight-sided
    tube of 16 vertices has a smallest step of 24 and cannot be rounded on its own. Fuse it with its neighbours. The
    line then reads `none added: the smallest step is 24 vertices, more than the dial's -100% gives`; where the dial
    reaches, it names the dial (`..., a dial of -25%`).
  - The part is welded across its materials, shaded smooth between its hard edges, and loses the normals stored in
    the file (they describe the flat panels).
  On the Barbaros the three gunhouses (one part, 1,722 welded vertices) read as domes at -25. Verify's projection
  shows `at most ~N` for a negative dial, a ceiling on the probe's raw count; the Generate log has the real one. Both
  Generate backends do the same, vertex for vertex. **A recipe saved with a negative dial needs this version**: an
  older editor reads it as 0. On the Blender backend the project's own `Tools/vehicle_rig.py` must have the pass; the
  Lab stops and names the file when it is older.
  Three things to know:
  - Two large plates that meet at less than 65° (a sloped glacis on a hull side) are rounded into each other. Leave
    such a part at 0, or cut it apart in the Model Cutter and give the halves their own roles.
  - The added vertices count against the unit's budget like any others.
  - Rigging, Shroud, Railing and Chain only reduce. Their sliders share the other dials' track, so every zero sits
    at the same place; left of zero they stay at 0.
  - Like the reduce tiers, the pass's weld drops a face lying exactly on another one (the back of a doubled sheet):
    none on the Barbaros' gunhouses, 861 of 2,178 faces on one of its undecided parts.

- **Fuser deck correction:** a covered face lying back-to-back on an opaque deck keeps its winding when the rest
  of its sheet turns. A transparent patch in the same fuse group no longer prevents a down-facing deck from
  turning up; transparent patches follow the same rule inside and outside the group.

- **Model Fuser: a deck authored facing down is turned up, also where it lies below the belly line** (2026-12-01,
  user on the brig for the Bomb Ketch: "something seem to have gone wrong in the fusion step as the deck has become
  transparent"). The deck was see-through before the fuse: its faces point down in the download, where double-sided
  materials hide that. The fuse is meant to turn such a deck and did not. Its last check asks whether a face points
  away from the hull's belly line; on this ship that line lies at 7.45 and the weather deck at 4.51, so a face
  pointing down read as outward and was kept. A level sheet facing down that this check would keep is now asked what
  it shows from above, against the whole model. Where its faces have nothing over them and something beneath them,
  on at least a quarter of its down-facing surface, it is a deck wound down, and it is turned. Kept as before:
  bottom plating (the decks are over it, or nothing is beneath it), a sheet under cover, the underside of a slab, and
  a face that lies on one already facing up. On the brig, looking straight down, the see-through cells fall from
  1,246 to 175 of 3,770, and the deck's own 953 go to 0. **Fuse the ship again to get it**; the fused parts keep
  their names. The reporter did, and ran Generate: "the deck is solid now". Of 34 ships with saved fuse groups, 32
  come out byte for byte as before; the other two are the brig and HMS Roberts (a strip of five faces). The sheet's
  report line reads `reversed whole (a deck wound down: N of M down-facing faces, P% of that surface, lie open to
  the sky with the model beneath them)`, and a `decks wound down:` line counts the sheets.
  Three things to know:
  - A plate authored facing down on purpose over a deck, to be seen from below, is the same picture and is turned up
    too, as it already was above the belly line. The Model Cutter's X mark removes one that is in the way, and the
    Vehicle Lab's Flip role turns a part back.
  - "Under cover" includes a sail overhead. On the brig three small sheets of the hatch covers lie under the sails
    and still face down (half of that group's surface), and the game's camera can look under a sail. The Lab's Flip
    role is the remedy for a part the Fuser leaves out of its groups.
  - The rule does not reach a deck sheet that carries its rim, nor one thick enough for the volume check to judge.
- **Model Cutter and Model Fuser: an `.fbx` whose texture repeats now opens** (2026-11-30, user on the Barbaros:
  "why can't I open it in cutter or fuser when I can open the fbx in the vehicle lab"). Its wood repeats six times
  across the deck. Blender writes that as an extension the tools' model cannot hold, so the reader left the file to
  Blender, and the Cutter and the Fuser have no Blender behind them. The conversion now writes the repeat (and a
  shift) into the UVs of the parts that use the material: the same picture, no extension, and the form the Model
  Factory's atlas already handles as a tiled material. The report names each such material. One placement per
  material: a second texture of the material placed differently is left out by name. The colour texture's repeat
  holds also when its file is missing, so the file you pick for it repeats as the `.fbx` says. A texture turned by
  an angle is still refused, and the dialog no longer advises a Blender `.glb` for it (that would be refused too).
- **FBX reader: a texture search no longer walks a whole drive** (2026-11-30, user on a bought destroyer: "this is
  taking way too long"; the Vehicle Lab stood at "reading" for over an hour). The file named nine textures
  `../../../../../贴图 #5`: 3ds Max procedural maps, not files, with a path that climbs to the drive's root. The reader
  looks for a texture it does not find in the folders around it, as Blender's importer does, so it searched all of
  `D:\` nine times. Now a folder is listed once per read for all textures, and the search of one folder tree stops
  after 20,000 files and folders. A texture not found by then is read as missing and named: a Console warning, and a
  WARNING in the Cutter's and Fuser's conversion report. The destroyer reads in 5 s. A texture beside the `.fbx` is
  found as before. One in its subfolders too, unless the search of the folder the FBX names was stopped first.
- **Vehicle Lab: no Blender probe that would search a drive** (2026-11-30). Some `.fbx` files are probed by Blender
  (animated, skinned, left by name, or beside an `.obj`/`.blend` second model), and Blender's importer has no such
  limit. When the reader stops a texture search on either model, the Lab stops with a message instead of starting
  Blender. The message names the way that works: the Model Cutter or the Model Fuser (it converts in seconds; give
  the Lab the `_fbx.glb` written beside it) when the reader can build the model, or the file's own texture paths
  when the reader leaves it by name, since the Cutter and the Fuser refuse such a file too.
- **Model Cutter and Model Fuser: textures per part, a textured preview, a loud Re-convert** (2026-11-28, user on the
  SchnellBoat: "the preview looks like this while it promised to look like this"; "yes, we need that feature"). Click a
  part row and give that part alone its own texture (a copy of its material), where the FBX shares a material between
  things the original textured differently (wooden planks and lifeboats). The preview now shows the copy's textures and
  its colours as the other previews do (it drew flat colours, too dark, and no texture). Waiting picks show a yellow
  warning with a large Re-convert; the two windows show the same picks.
- **Model Cutter and Model Fuser: `.fbx` files, with their textures** (2026-11-28, user: "a way to import the fbx +
  tga 3d files directly in our tools ... an additional field where you can select the texture"). The source picker
  takes an `.fbx`: the native FBX reader converts it to `name_fbx.glb` beside it (what Blender's import and glTF
  export would write), and a **Textures** list under the source field shows each material's texture: from the FBX,
  MISSING, or none. Any material can be given a `.png`, `.jpg` or `.tga` (or None), then **Re-convert**. The picks are
  kept in `name_fbx.textures.json` beside the copy. **Texture folder…** looks every missing texture up by file name in
  a folder you pick (subfolders too; `.png`/`.jpg`/`.tga` of the same name also count). A mesh that Blender's own glTF
  export would shade differently (a repeated edge under custom normals: a Blender bug) is converted with the FBX's
  normals, and the report names it. A texture the reader cannot write as Blender would (BMP, TIFF, PSD, DDS) no longer
  refuses the model in the door: its row says UNSUPPORTED and takes a pick. See [Editor-Tools.md](../docs/Editor-Tools.md).
- **FBX reader: TGA textures and empty animation takes** (2026-11-28). A TGA texture is read as Blender 5.1 reads it
  and written as PNG (before, such a file was left to Blender). A file whose curve nodes hold no curve at all (Maya's
  empty take) is read as no animation. Both match Blender's own export (the TGA and FBX model drills). The Vehicle Lab
  and the Model Factory now read such an `.fbx` in C# instead of through Blender: the Sultanhisar torpedo boat
  (a 24-bit TGA, an empty take) converts in 2.4 s.
- **Vehicle Lab: a Deck role with its own reduce dial** (2026-11-27, user request). Decks can be marked **Deck**
  (dropdown, or key **K**) and cut by a **Deck reduce (%)** slider in Vertices control, welded and collapsed like
  Body but on their own dial, with their own Show-only filter. A reduce percentage counts from what a part holds: on
  the Saleg's Revenge, once the Model Fuser had left out the deck part's hidden faces, Body 65 % cut a wedge out of the
  visible deck, and a lower dial for the deck alone keeps it. Not guessed from names. A recipe that marks no part
  Deck generates exactly as before.
- **Vehicle Lab: the role menus are in alphabetical order** (2026-11-27, user request): the part dropdown, "Mark all
  shown as" and the Show-only filter (after its None and Undecided entries). Saved recipes are unchanged.
- **Model Fuser: Leave out faces no camera can see** (2026-11-27, user, the Saleg's Revenge: "most of the guns bodies
  are still inside that are not visible"). An optional pass after the fuse leaves out every face that no camera of the
  game sees from either side, keeping two rings around what shows. It is opted in per fuse group (View mode → the
  group, the tick under its name): only ticked groups lose faces, every other part still hides and keeps all of its
  own. A Lab reduce percentage then counts from the smaller part: lower it where it starts eating faces that show.
  The cameras are the game's own: its camera tilts
  from 28 degrees fully zoomed in to 80 zoomed out. On the Saleg's Revenge it leaves out 57 % of the faces of the parts
  that stand still (gun bodies, inner hull skins, undersides) in about 100 s. Rendered from 144 directions the pass
  does not ask, 343 of 4.25 million ship pixels changed from 28 degrees up, nearly all to a face just behind; the top
  edge of a fully zoomed-in screen loses a little more. The Factory bakes to a triangle budget, so that budget now
  goes to faces that show. It reads the Vehicle Lab's saved roles for the output, also where the output is a recipe's
  second model, and those of the file being fused, carried through its groups: ignored parts hide nothing; moving,
  placed, Flip and TwoSided parts hide nothing and lose nothing, but a gun nothing moves (no turret, recoil, deploy
  raise, or gun elevation in the pack) stands still. **Lowest camera (°)** raises the 28-degree floor (45 leaves out
  63 % on that ship, with small gaps when zoomed in fully). The progress bar has a Cancel (about 100 s on that
  ship). The Lab's name guess now makes a "Propeller" a rotor (it was Rigging: "propeller" contains "rope").
  Animated transforms and their descendants stay whole. Only opaque geometry present in every populated scene can
  hide another part. The Fuser saves the warning list before publishing pruned geometry. Generate asks when a hider
  changes role or placement, the model is turned, the second model changes scale by axis, or the fast path is enabled.
  Off by default: no group is ticked.
- **Vehicle Lab: a probe of a fused file keeps the roles** (2026-11-25, user report, the Khelandion galley: "when I
  probe I lose everything again"). Roles are kept by part name, and a fuse renames every part it groups: the galley's
  recipe named 149 parts, the fused file has 15, and all 15 came back Default, oars and sail included. A part new to
  the session now takes the role the last Generate of the Output GLB gave it, from the role lists Generate writes
  to `Assets/FactorySource/VehicleLab` under the output's file name; a part not in them takes the role its fuse-group
  members share, from the fuse report beside the source. A group whose members disagree stays undecided and the
  status names it. On the galley, the first record
  restores all 15 parts to their 2026-10-20 roles. The fuse groups alone give 9 parts a role and name the other 6,
  but only 2 of those 9 match the lists (measured 2026-11-26 and again 2026-12-03): a group's members carry the roles
  of the unfused recipe, and five groups whose members were all Ignored, the rigging and both rudders among them,
  come back Ignored. The lists are the record; a role from the fuse groups is a guess, counted in the status and
  listed part by part in the Console. A part
  the session already listed keeps its role, Default included, and ＜new model＞ still starts from nothing.
  Probe checks list timestamps against the output GLB and checks the reported member count when reading fuse groups.
- **Model Factory: the Multi-fragment split fills its pieces evenly** (2026-11-25, user report: the Heavy Monitor
  never got past "7.3x" in eight fragments). The pieces used to hold the same number of triangles, so one piece
  reached the quad limit while the others still had room. Each cut is now placed so the pieces hold about the same
  number of quads, and a model often needs fewer pieces.
  - **More detail in the same eight pieces:** the Heavy Monitor now fits 217,608 triangles where 201,657 was the
    most, about 8 % more. To use it, raise **Reduce to ~tris** and bake again; the unit then costs a little more to
    draw (the budget warning's 7.3x became 7.8x).
  - **Fewer pieces:** about 9 of the project's 21 split entries should need fewer pieces on their next bake (a
    prediction from their baked meshes). Fewer pieces are less work for the game; the budget warning's figure
    barely changes.
  - The split never makes more pieces than before, and never refuses a model that used to fit. When a model does
    not fit, the message now says by how much to lower Reduce to ~tris.
  - A bake's split step takes about 1 to 1.5 seconds longer, up to 4 seconds on a model that needs a second try.
    Nothing changes for an entry until it is baked again.

- **Model Fuser: the status says when mirrored parts were turned inward** (2026-11-24, user report, the RSS
  Centurion: casemate walls solid in the Fuser, see-through in the Vehicle Lab). Some files store their mirrored
  parts already facing outward; the fuse reverses mirrored parts as glTF asks, and those then face inward. **Check
  mirrored parts** cures it, and the fuse already warned, but only in the console and the report and only for a
  group that holds the evidence itself (two groups on that ship; the box turns faces in seven, the casemates' among
  them). With the box off, every group with mirrored faces still reversed in what it wrote now carries a warning
  with the count, and the status after a fuse leads with them: "MIRRORED PARTS STILL REVERSED IN 8 GROUPS (21,076
  faces, 57 parts) ... Tick Check mirrored parts and Fuse again". The count is what is reversed in the file; what
  the box then turns can differ a little (19,564 faces in seven groups there). The Fuser's preview draws the source
  as stored and so looks right either way. Nothing a fuse writes changes.
- **Model Fuser: one surface where two lie on each other** (2026-11-25, user report, the Pre-Dreadnought's upper deck
  drawn with grey patches in game; seen fixed in game the same day, after fusing again, baking and rebuilding). The
  ship's wood deck lies exactly on the superstructure's own top face, which is wound the other way, and the aft mast and
  two boats carry a brown inner copy of their skin on the same triangles; those were the places the game drew wrong.
  A fuse **at weld 0** now leaves out a face that lies exactly on a face of the same group wound the other way, when no
  camera above the horizon can see its front and the other side is seen, so one surface remains. Kept as they are: a
  pair that shows on both sides (a flag, a boat's shell with a painted inside), a pair nothing sees, and faces lying on
  each other wound the SAME way. The pass preserves BLEND and MASK faces and treats them as transparent to its
  rays; an opaque face lying back to back on one is still left out when no camera sees it. Reversing a face back to its authored winding requires support at its vertices and edge midpoints as
  well as its interior samples. With a non-zero weld the pass is not run and the report says so.
  A face that the fuse's own winding passes had turned onto its authored twin gets its authored winding back first.
  A fused part can therefore have fewer triangles than its sources: the status line ends with `N hidden twin face(s)
  left out` and the report's `hidden twins:` line names the parts. On that ship the fuse leaves out 64,361 of 468,161
  triangles; nine culled views from above the horizon change in 0 of 826,178 pixels, and from the report's screenshot
  angle the hidden faces lying under a visible one of another material go from 43,265 pixels to 2. Fuse time on it:
  5.0 s before, 7.1 s after. **To get the fix, fuse the model again and bake it again** - nothing changes for a
  model until then. The Bake Tests' Workshop row moves on 19 sources (their fused shells lose hidden twins): re-run
  the row and re-bless those goldens.

- **Vehicle Lab: a Chain role with its own reduce dial** (2026-11-25, user request). Anchor chains and chain cables
  can be marked **Chain** (dropdown, or key **N**) and cut by a **Chain reduce (%)** slider in Vertices control. They
  are reduced like Rigging, Shroud and Railing (dissolve + collapse, no weld), stay rigid with the hull, and have
  their own Show-only filter. Part names containing `chain` are guessed Chain on a fresh probe; roles already saved
  in a recipe are untouched. 0 = untouched. A recipe that marks no part Chain generates exactly as before.

- **Model Fuser: a weld that flattens parts now says so** (2026-11-24, user report, the RSS Centurion: "Group U gets
  all messed up", "group K is missing", "the chains are also missing"). The **Fuse — weld seams closer than** dial
  stood at 2.288‰ instead of 0. It sits below the preview and keeps its value from one ship to the next, and its
  distance is a share of each **group's** own length, so a group of small parts spread along the ship welds as widely
  as the hull: 20 of that ship's 23 groups lost faces, four of them (the anchor chains among them) their whole
  surface. Three changes, none to what a fuse writes: with the dial above 0 a warning box under it says so, with a
  **Set to 0** button, and the Fuse button names the weld; after a fuse, the status leads with the groups a non-zero
  weld flattened faces in (faces flattened to nothing, surface kept and parts mostly gone; the six worst, worst
  first) and each such group carries a warning in the console and the report, naming up to five of its parts that
  lost half their faces or surface; the dial's label, tooltip and the report's header say *each group's length*,
  where they said *the model's*. A group is reported when a hundredth of its faces lost all area, a hundredth of its
  surface went, or one of its parts lost half its faces or half its surface (so one flattened davit in a group with
  a deck is still named). Faces that are flat at weld 0 already are not counted, and nothing is reported at weld 0.
  The summary's "collapsed" count is unchanged and counts less (a face whose three corners weld together; a face is
  gone as soon as two do — 652 against 7,148 on that ship's davits).
- **Model Factory: wings no longer bake pale when their edge strips carry broken UVs** (2026-11-22, user report, the
  F100). A converted model painted each wing inside one texture tile, but its thin leading/trailing-edge strips had a
  broken projection running to ±150 tiles; the bake took that as a 308-tile *tiled* material and spread the whole range
  over the atlas cell, so the camo showed as one pale stripe. The tiled-material span now leaves out triangles that
  stretch the texture more than 50× their material's median, as long as they hold at most 15% of the material's area
  (more than that and they are a real part of it: every triangle counts, as before). Left-out strips smear as in the
  source viewer, or clamp to the cell's edge if the material stays tiled; the flat-colour (point-UV) test is unchanged.
  The console names each material whose tiled span moved. Measured on the span rule over the 45 GLBs in the
  ENCReload registry, only the F100's bake output changes; the F100 was then checked in a Unity bake.
- **3ds Max files (`.max`) in the Model Cutter, Model Fuser, Vehicle Lab and Model Factory** (2026-11-21, user
  request). Pick a `.max` in the file picker (or type its path and press **Convert .max**): it is converted to
  `name_max.glb` beside the file — no 3ds Max and no Blender needed — and the tool works on that copy. A report says
  what was read and what was not (modifiers, parametric objects, Editable Poly, maps in slots other than diffuse, parts
  that may stand in the wrong place); the dialog shows it cut to a length, the Console holds it whole. Textures are
  looked for beside the file, one folder down and one up; faces whose picture is missing keep their UVs; a picture's
  alpha shows the material's colour. Picking the same `.max` again leaves an unchanged copy untouched and asks before
  replacing an existing GLB with different bytes (a copy in a deeply nested folder, with a path of 224 to 259
  characters, converts again: the temporary file it is written to first no longer has a longer name). Animation and
  opacity maps are not read. The copy needs a folder that can be written to. See *3ds Max files* in the Editor Tools
  reference.
- **Vehicle Lab: the preview plays again after Generate** (2026-11-14, user report). With the C# backend the
  preview's wheels, propellers and rotors stood still although Play was on: the skinned meshes were drawn in their
  first pose. Fixed in the in-process rig, which the Clip Range picker shares. Generate also starts the clip even
  when the preview was paused, and the Console says which clips the preview holds.
- **Vehicle Lab: a Two-sided role** (2026-11-14, user request). For a part that mixes closed solids with single
  sheets (a conning tower with periscopes and a one-sheet wall): mark it **Two-sided** and only the faces whose back
  can be seen are doubled, instead of Rudder's doubling of every face. The copy sits exactly on the original; faces
  that already have an opposite twin are kept; nothing is reversed. The Generate log reports the counts. Show-only
  filter included; no reduce dial yet.
- **Model Factory: *Reduce to ~tris* now goes up to 250,000** (2026-11-13, user request; was 200,000). The shared
  pawn buffer is still the real budget: check F8 ▸ Mesh Budget in game.
- **Vehicle Lab: a Railing role with its own reduce dial** (2026-11-12, user request). Deck railings, stanchions,
  guard wires and ladders can be marked **Railing** (dropdown, or key **A**) and cut by a **Railing reduce (%)** slider
  in Vertices control. They are reduced like Rigging and Shroud (dissolve + collapse, no weld), stay rigid with the
  hull, and have their own Show-only filter. Part names containing `railing`, `handrail` or `stanchion` are now
  guessed Railing instead of Structure; roles already saved in a recipe are untouched. 0 = untouched.
- **A bake whose registry save fails is rolled back, not left half-done** (2026-10-31; written 2026-09-28, found
  stranded by the 2026-10-31 review). The unit bake kept a rollback copy of the
  previous assets, but threw it away as soon as the bake itself succeeded, before the registry entry was written.
  When that write then failed (a transient lock on pack.json; one failed exactly like that on 2026-09-27), the NEW
  assets stayed, while the registry kept the OLD entry naming the assets they had replaced. After the next mod
  build, the unit was dead in-game. The district path had been fixed for this in PR #77, the unit path had not.
  - **The save is now part of the bake.** In the Factory, the Animation Lab and the CLI, the registry write is a
    step inside the bake's rollback. A refused save puts the previous model back, the form keeps your settings, and
    the status says the bake was rolled back. A save the registry could not *settle* (its source may or may not hold
    the entry) keeps the new assets instead, since rolling them back could strand an entry that names them, and the
    status sends you to the source. `BakerRules.AfterCommit` holds the three verdicts, with unit tests.
  - **One copy of the GUID write-back.** The three copies of the code that writes the baked GUIDs into the entry
    are now one shared helper. One of them had already drifted once: the Factory had shipped a dead idle-override
    GUID.
  - The 09-28 version also retried a transiently locked swap in the district, formation and sound registries; every
    registry's write is a checked, retried operation since (`CheckedReplace.Apply`), so that part is not landed.

  Review fixes: an exception after a registry write is an unsettled commit, never proof that nothing was saved.
  New assets and the old recovery snapshot are kept until the source is inspected. A failed snapshot stops the
  bake before destructive work; failed restores report recovery failure and keep the backup. A failed first bake
  restores the empty output set. `bash tools/bake_commit_unity_drill.sh` exercises the transaction itself against
  real files, locks and cancellation in a temporary Unity project.

- **Vehicle Lab: Turret is a reduce tier** (user: "could you add a turret reduce slider"). A **Turret reduce (%)** slider
  in *Vertices control*, enabled when a part is marked Turret: a weld tier like Gun (seams welded within each material, then
  collapse), run before the Turret bone is measured, so its pivot comes from the reduced mesh. Saved in the recipe;
  reaches the rig script as a tagged `turretreduce=<percent>`, absent while the dial is 0, so every existing recipe and
  golden generates exactly as before. The C# port of the rig carries the same tier.

- **Vehicle Lab: Generate can no longer overwrite the raw model.** Only an ordinary "Overwrite existing file?"
  dialog stood between the Output GLB and the source. An output browsed to the source, or a recipe whose output
  equals it, took one "Overwrite" click to have Generate write the rig over the model, and neither route (`vehicle_rig.py`,
  the C# port) has a same-file check of its own. Generate now asks the Workshop's guard: output equals source is refused outright, for
  the raw model and the second (merged) model both, with the status naming which one.

  Review fixes: the headless entry point refuses before deleting an existing output; preview FBX collisions are
  refused too. Filesystem aliases (junctions, symlinks and hard links) are compared by Windows file identity, and
  the standalone C# writer shares the guard. `bash tools/vehicle_source_guard_unity_drill.sh` checks source bytes
  before either backend can run, in a temporary Unity project.

- **Model Fuser view modes:** "Not in a fuse group" is replaced by "Deleted Parts" and "Not marked".
  "Not marked" shows ungrouped parts without a deletion mark, keeping the remaining parts to review separate
  from the deletion queue. Existing marks, group assignments and part numbering stay unchanged.

- **Model Fuser/Cutter overlapping parts:** a selected part's two-sided highlight now takes precedence over a
  coincident front/back material twin, while nearer geometry still occludes it. The new "Selected part only"
  preview toggle lets you inspect buried parts without the surrounding model. Deselecting restores the model;
  row identities, marks, source winding and output geometry are unchanged.

- **Model Fuser hull facing:** a negative open-sheet volume no longer turns an exposed broadside inward when
  its visible surface already faces outward. This fixes the Protected Cruiser's rectangular hull opening after
  fusion. The check uses whole-model side exposure and an area-weighted vote; hidden cavity walls and closed
  shells keep their existing volume rules. Triangle counts, deletion marks and group assignments are unchanged.

- **Model Fuser/Cutter highlighting:** the selected part is highlighted on both sides, so inward-facing source
  plates can be identified before fusion repairs their winding. Ordinary preview materials and output geometry
  are unchanged; other parts still occlude the selection normally.

- **Model Fuser/Cutter tiny-part cleanup:** a fresh probe automatically marks unassigned mesh parts with 0–2
  triangles for deletion, including confirmed point/line-only meshes. Existing groups and Split/Tear marks take
  precedence; other unsupported geometry (including triangle strips/fans and mixed meshes) is skipped.
  Re-probes preserve manual overrides. A button applies the same cleanup to an already loaded list; deletion marks
  stay editable and geometry is removed only when writing an output. Normal view shows all parts, including
  deletion marks. The separate "Hide deleted parts" view hides every deletion-marked part from the list and preview;
  "Marked for deletion" shows those marks for review. Original names and node indices stay unchanged in every view.
  An already loaded list receives point/line cleanup once after recompile, preserving its current groups and
  existing manual overrides on triangle parts.

- **Vehicle Lab probe crash:** replaced the process-wide weak-table vertex cache after Unity 2021.3's Mono crashed
  in its lookup while probing the fused Protected Cruiser. Each probe now owns its cache and releases it on success
  or failure; nested and concurrent probes stay isolated. Re-probing also reads changed indices. Unit and Unity
  regressions cover edited models, aborted/nested probes, and collection between probe stages.

- **The bone budget is the real wall everywhere, and a rig over it says so** (2026-10-31; written 2026-09-28, found
  stranded by the 2026-10-31 review). The engine breaks past bone *index* 127, not 256. That has been documented since
  the T-62 (2026-07-26), but only `deploy_convert` enforced it (≤126). `rig_anim` still slimmed zero-weight leaf bones
  down to 240. The Vehicle Lab's tread clamp still budgeted cells against 240, and its armature line still said
  "Amplitude cap 256". A 127–240-bone rig therefore baked without a word and spiked or lost geometry in-game.
  - **One budget of 126 in all three scripts, and in the C# ports.** It is the same margin `deploy_convert` uses, since
    the armature object is one more entry on top. `rig_anim`'s leaf slim now works toward it, `BlenderRigAnim` with it
    (the drills hold the port's log lines to the script's). Removing a zero-weight leaf never moves a vertex, so rigs
    already under 126 bake byte-identically. `Tests/test_vehicle_rig_math.py` pins the one budget in all four places.
  - **Rigs still over it are named.** Both scripts and both ports check the *finished* rig. `rig_anim` checks after its
    donor sockets, which are added after the slim. What is still over the budget prints a `WARNING` naming the count.
    The drills' census has a row for it; `fx_r_wall` (130 clusters) reaches the Lab's.
  - **The warnings reach you.** The Factory now raises every `RIGANIM WARN…` line to a Console warning, on the Blender
    route and the in-process one. Before, they sat in the info-level dump, the existing grounding warning included. The
    Lab shows `*** WARNING` lines in its status box.
  - **The tread clamp is labelled for what it is.** It caps cells, not bones: the v2 hybrid bones only the wrap arcs,
    about a third of the cells. It is now labelled `CELL CLAMP`, and it no longer coarsens treads that already fit.
  - **Your step.** The Bredley Lab golden records the old armature text (`… (Amplitude cap 256)`). Re-bless it once
    by deleting `Tools/lab_golden/Bredley_Low.txt`, and copy both scripts into the project's `Tools/` if that folder
    shadows the package. The Blender record of the parity row is stale too (the scripts changed): the next parity run
    re-records with Blender.

  Review fixes: the source-skeleton fast path checks its finished rig too. The bone cap removes only the
  excess leaves, so a 127-bone rig loses one bone rather than its whole leaf layer. Boundary fixtures exercise
  both scripts and the C# port against live Blender.

- **Clip player review fixes:** switching clips restores animated properties that the selected clip does not drive,
  including properties on other nodes. Slashes in node names no longer break Unity animation paths, and long Unicode
  track names truncate at whole characters within Blender's 63-byte limit. The Unity comparison uses each pose's own
  error and extent, so rounding at a distant pose cannot fail a later pose at the origin. Four regression fixtures
  cover these cases; the Unity gate also checks the names of the actual AnimationClips.

- **The Clip Range picker plays a glTF in-process — step 4 of replacing Blender.** Opening the ▶ picker on a `.glb`/`.gltf`
  model no longer runs Blender to convert the clips to inspection FBXs for Unity to import: the model is read by the GLB
  reader and built as a LIVE Unity rig (`HafModelRig`) — the node hierarchy, every skinned mesh as a SkinnedMeshRenderer
  with the file's joints as bones and its inverse bind matrices as bindposes (up to eight influences), and one legacy
  AnimationClip per glTF animation baked at the picker's 24 fps from the reader's own sampler arithmetic (STEP, LINEAR
  with slerp, CUBICSPLINE), named as Blender names its tracks (the animation's name, else `Anim_<index>`, `.001` when
  taken — `BlenderNames.TrackNames`), which is the name a clip spec carries and `rig_anim.py` looks up. Play, scrub,
  frame-step and Confirm work as before, in a fraction of a second instead of a Blender run per model. FBX and `.blend`
  models keep the inspection FBXs; a glTF with morph targets, or one the reader refuses, falls back to them with the
  reason in the Console. The frame is the one the FBX import gave (X mirrored). Held: `HafUnityFrameTests` (the mirror's
  conjugation of rotations, matrices and matrix nodes; Unity's skinning formula with the rig's matrices against the
  reader's posed vertex; the track names) and the Bake Tests row *Does the glTF clip player match the reader?*
  (`HafModelRigHeadlessTest`, also in the headless lane): every registry model and fixture as a rig in Unity, every clip
  sampled at its first and middle frame, every skinned mesh baked through Unity's own skinning and every vertex set
  beside the reader's pose within 1e-4 of the extent. A scratch drill of the same formula outside Unity ran every
  registry model and fixture before this shipped (the numbers in the PR).
  A self-review drilled the one shape no file of the registry, the recipes or the Khronos samples has (0 of 275 skinned
  nodes): a mesh that MIXES skinned and unskinned primitives. Blender's importer skins the whole mesh, so the unskinned
  primitive's all-zero joint data makes its vertices ride joint 0 at weight 1 (measured on the new `mixed_skin` fixture:
  they sit at the joint, with the joint as their bone). The reader, the Vehicle Lab's probe (its rays, box, dominant bone
  and rig report were inconsistent on that shape) and the rig now share that rule, and the probe drill holds the fixture
  to Blender bit for bit. A skinned mesh's renderer sits on its own object at identity (Unity's skinning ignores the
  renderer's transform, glTF the node's), so a bake of it reads in world space.

- **Preview material and comparison fixes:** the in-process Lab preview preserves glTF transparency and alpha
  cutouts, and converts linear colour factors to the sRGB colours Unity's FBX importer made of the Blender preview
  (measured in the project's import cache: the Salegs Revenge's Charcoal 0.137255 imported as 0.4062, its red 0.8 as
  0.90633 - the exporter writes the linear number, the importer converts; a revert on the exporter's line alone was
  wrong and is undone). The preview
  comparison recognizes single-part FBX roots by their mesh names. Its five-percent allowance counts distinct
  parts and no longer lets a completely reversed single-part model pass. Headless Unity regression checks cover
  all four fixes.
- **Probe review fixes:** match the preview FBX's measured Unity frame (-X, Z, -Y of Blender), transport rendered
  normals by the inverse transpose under nonuniform scale, and clean up partially built previews on failure.
  Detaching a sheared child now refreshes its bounds and its descendants' bounds. Morph targets, bone-parented
  meshes, animated second models, animated/placed first-model skinned meshes and glTF features refused by the
  reader retain the Blender probe. Recipe drill arguments now match Unity's Single midpoint formatting.
- **The Vehicle Lab's Probe parts runs in-process for glTF sources — step 3d of replacing Blender.** A `.glb`/`.gltf`
  source (with a `.glb`/`.gltf` second model, or none) is probed by the C# probe (`VehicleProbe`) instead of a headless
  Blender: the same part rows from the same inputs — the second model merged in with its offset, rotation and per-axis
  scale, every placement, the Orientation the inside-out verdicts are judged in — in a fraction of a second instead of
  some 25 s, and the turntable preview is built from the probe's own parts (`VehicleProbePreview`: one object per part,
  named as its row names it, textured, tinted by the brightness dials) instead of a preview FBX written by Blender,
  imported and instantiated. FBX/OBJ/.blend sources keep the Blender probe. The merge, the placements and the orientation
  are Blender's own arithmetic, read from its source (`VehicleProbe.Merge.cs`: mathutils' matrix products, `Matrix.Rotation`'s
  float32 angle wrap, the `matrix_world` assignment's decompose-and-rebuild round trip, `Mesh.transform`'s point transform,
  the face flip under a mirroring matrix with the custom-normal shorts travelling with the corners, the second model's names
  made unique against the first model's and prefixed, its helpers dropped, a vertex group named like a first-model bone
  counting in the rig report) and held **bit for bit** by the drill on fixtures that exercise each — a second model under a
  turned root with a per-axis scale (a shear, baked), a mirrored node, leaning file normals, a skinned part, a bone shape, a
  name the first model already has, a single-mesh second model split into loose parts (and the first model's loose parts
  linked after the second model's), placements on a part with children (detached, world kept) and on a loose part, a
  per-axis scale on a turned part, a name no part has — **and on every saved recipe that sets one of these inputs, with
  the recipe's exact arguments** (the TOW launcher's tripod, the paddle gunboat's second hull, the frigate's four placements,
  the Comanche's orientation): `tools/vehicle-probe-drill/probe_jobs.py`, run by both sides. Said, not solved
  (docs/Review-Backlog.md): an ANIMATED second model is baked by Blender at its untouched import pose (a blend one frame in
  that no file states) — here at its static transforms; a placement on a SKINNED part reads its box off the double chain
  (close, not bit for bit); the in-process path poses the first model at its first clip's start where the Blender path
  showed the untouched import; the preview's brightness is a material tint where Blender's preview baked the textures.
  The Bake Tests gained the row *Does the in-process probe preview match the Blender preview?*: for every recipe whose
  Blender preview FBX is still in the project, the in-process preview is set beside Unity's import of that FBX part for
  part — bounds centre and size, the facing of the faces — so the frame and the winding are judged in Unity, by Unity's
  own FBX import, not by eye; and the Lab's progress bar now moves with the probe's stages.

- **Safe inverse bind matrices follow Blender's fallback.** If a float32 determinant rounds to zero, add `1e-8f`
  to the diagonal and retry, then use identity if still singular. An invertible bind matrix can underflow here;
  dividing by zero previously produced NaN vertices and marked an enclosed skinned mesh external. Bit-exact
  inverse tests and the `bind_inverse_underflow` Blender fixture cover the fallback and corrected visibility.
- **The probe's verdicts read Blender's own float32 matrices and cast Blender's own float32 rays** (`VehicleProbe.BlenderWorld`,
  `VehicleProbe.Visibility`). A grazing ray — one that runs exactly along a panel edge, as from a decal snapped to that
  edge, or along a coincident twin panel — is decided by the last bit of the sample position and of the ray, and Blender
  computes both in float32: the re-fused Dragon (2026-10-02) read 12 of 2,507 visibility verdicts off against Blender
  with the double chain rounded once. Now every node's `matrix_world` is composed as Blender composes it from what the
  importer sets on the object (a matrix node decomposed and recomposed through the quaternion, the quaternion
  normalized, `quat_to_mat3`'s double inside, the parent chain multiplied with `mul_m4_m4m4`'s SSE2 association), the
  sample position and the normal ray go through it as mathutils does, and the ray — the eps offset, the normalized
  direction, the leaf-box test and the watertight triangle test — is Blender's float32 arithmetic step for step. The
  drill now compares every part's matrix with Blender's **bit for bit** (MATRIX rows): **14,003 of 14,023 on 119
  files**; the 20 left (the dug-out canoe's 19, one fixture) are meshes Blender parents to a BONE, whose pose chain is
  not modelled yet — the drill counts them and says so. The Dragon: 12 → 5, the other 118 files unchanged; the 5 left
  were 4 normal-ray escapes and one fixed ray; the same day's second port closes them: **the normal ray is Blender's
  `vertex.normal`** — the file's normal through the importer's custom-normal set, which Blender stores as two shorts
  against each corner's smooth-fan space and reads back with cosf/sinf, mixed per vertex by corner angle
  (`VehicleProbe.CustomNormals`; the importer's flat-face guess, which breaks fans, included); **a skinned mesh's
  positions and normals are what the importer skinned into the bind pose in numpy float32** (`VehicleProbe.BlenderSkin`:
  the bind pose guessed from the inverse bind matrices through Eigen's SSE inverse and mathutils' decompose, the joint
  matrices, the weighted blend, the multiply-add chain — the installed build is clang-cl at x86-64-v2 with fp-contract
  off, so every step is its own arithmetic); and the ray's box test keeps Blender's FLT_MAX reciprocal for a zero
  direction component, so an origin exactly on a box's far plane is culled. The drill now also holds **vertex 0 of every
  part's position bit for bit** (VERTEX rows, 14,003 of 14,023) and counts its normal: the normal pipeline agrees to
  about 1e-5 and not yet to the bit (docs/Review-Backlog.md), without a verdict changing for it. Result: the Dragon
  0 of 2,507; **every inside-out verdict agrees, 14,023 of 14,023** (the three skinned slivers were that ulp); the one
  file left is the Ehrhardt's spin output, 6 of 3,350 visibility verdicts, on rays whose origin sits exactly on a
  box plane — where Blender's own binary contradicts its source (the same configuration hits at one scale and misses at
  another; docs/Review-Backlog.md). The inside-out verdict reads the same matrices (its own conversion of the double
  chain is gone).
- **The probe's inside-out verdict in C# — step 3 of replacing Blender, part C** (`VehicleProbe.InsideOut`). The PART
  row's field 8 — the number of face islands the Lab's fix would reverse: faces joined by a shared edge whose normals,
  on average, point at the hull's length axis (a dot below −0.25 with the radial from Blender's X axis through the
  mid-Y and lower-quartile Z of every part's sampled vertices) — is computed as `vehicle_rig.py probe` computes it, in
  Blender's own arithmetic: the face normal from the LOCAL corners in float32, taken through matrix_world's 3×3 (a
  mirrored node keeps it that way — the cross product of the world corners read a mirrored test part the wrong way),
  mathutils' products summed in double, its `normalized` and `dot` as written. **14,020 of 14,023 parts on 119 files
  agree with Blender's own probe** (4,208 of them hold islands the fix would reverse, 318,756 such islands in all; the 2,507
  parts of the Dragon re-fused on 2026-10-02 all agree); the three that
  differ, by one or two islands each, are skinned parts with zero-area triangles: Blender's importer skins their
  vertices into the bind pose in numpy float32 (the joint matrices through Eigen's inverse and a decompose) and lands
  one float32 ulp from the double arithmetic here, and on a collinear triangle that ulp is the whole normal — named
  in docs/Review-Backlog.md, decision pending. The drill compares the field from now on; the `insideout` fixture (a
  keel pinning the axis, strips facing down and up, the same under a mirrored node and under a turned one, two
  islands in one mesh, faces sharing only a vertex, three faces on one edge, a collinear triangle, a skinned strip) agrees with Blender part for part. The probe over the 119 files: 29 s on the 64-bit
  runtime, reading included. Not wired into the Lab yet (part D).
- **The probe's visibility verdict in C# — step 3 of replacing Blender, part B** (`VehicleProbe.Visibility`,
  `VehicleProbe.Islands`). The PART row's field 6 — 1 for a part some vertex of which can shoot a ray to infinity
  past all geometry, 0 for one blocked from every sample in every direction (the Lab strips those) — is computed
  as `vehicle_rig.py probe` computes it: one BVH over every part's mesh data (the bind pose for a skinned part),
  every n-th vertex sampled, the vertex normal's direction first and 14 fixed ones after it, a start offset of
  0.1 % of the largest part. Two things the measurement taught, each a rule and not a tolerance: Blender's
  `vertex.normal` on a mesh with a NORMAL attribute is the file's normal (its custom corner normals mixed), so 13
  sliver quads on the Ehrhardt read differently with computed normals and the same with the file's; and a part
  Blender separated from a single mesh holds its vertices in the order its edge walk found them — edges in
  face order, hash-bucketed into eight sets past 1,000 faces, a depth-first walk from the lowest vertex — which
  decides which vertices are sampled. Both are ported from Blender's source. **10,498 parts on 118 files agree
  with Blender's own probe, 1,171 of them interior**; the drill compares the field from now on. Not wired into
  the Lab yet (part D); the inside-out verdict (field 8) is part C.
- **The Workshop no longer leaves in a file what its operations took out of the model** (`GlbDisconnectedParts.Compact`).
  A Split, a Cut, a Fuse and a Delete all take meshes off their nodes — and until now those meshes, their accessors and
  their bytes stayed in the output: on the Lab's own sources **614 MB of 1,394 MB** was geometry nothing draws (a
  split-and-fused Saleg's Revenge: 398 MB, of which 121 MB is drawn). Every output is now compacted as it is written:
  the meshes no node uses, the accessors no live mesh, skin or animation uses, and the bytes no live accessor covers
  are left out — by byte range, because an exporter packs all meshes into one buffer view and a Split's leftovers sit
  inside views the parts still share. Nodes are never renumbered (marks and sidecars key on them); materials, textures
  and images are left alone (3 MB of the 614). A file this cannot follow — an extension that may reference accessors —
  is written uncompacted, with a line saying why. Each operation's status says what was left out.
  **Existing files**: `Tools ▸ HAF ▸ Model Tools ▸ Compact a GLB…` writes a compacted copy (the source is never
  touched); any further Workshop operation on an old file compacts it as well. Proved on the 28 old outputs that had
  something to leave out (of 91 beside the Lab's sources): the GLB reader — no code in common with the Workshop —
  reads each as before, field by field, and Blender reports the same for original and copy (1,322 → 757 MB in all).
  The Workshop gate's split, tear and fuse of every recipe source give the same counts with and without it.
- **The Vehicle Lab's probe in C# — step 3 of replacing Blender, part A: the rows** (`VehicleProbe`, `BlenderNames`).
  What `vehicle_rig.py probe` prints for a source — one PART row per mesh object (name, vertices, world box, dominant
  bone) and the RIGBONE rows of a rigged source — computed from the model the GLB reader gives, with the SAME names
  Blender's importer would give (duplicates as `.001`, nameless nodes after their mesh, skinned meshes split off
  under their armature, a single mesh split into its loose parts in Blender's order): every saved recipe is keyed by
  those names. Proved row for row against Blender's own probe on **105 of 105 files**: all 31 registry sources, the
  20 sources of the Lab's saved recipes (the probe's real inputs), 31 Khronos samples, 23 fixtures — 9,793 rows; and
  17 of the 20 recipes hold exactly the parts the C# probe lists (the other three are stale: today's Blender disagrees
  with them the same way). Measured on those files: 9.8 s here (reading 1.7 GB included) against 91 s for Blender's
  probe in ONE process with no preview export — the Lab's 25 s per probe is mostly Blender's boot, the preview FBX
  export and Unity's import of it, which part D removes. NOT wired into the Lab yet; one source, no second model,
  no placements; the visibility and inside-out verdicts still come from Blender: this part is the rows and their
  proof; the verdicts (3b, 3c) and the Lab switch (3d) follow. `vehicle_rig.py probe` gains an opt-in `posestart=1`
  (the first clip's start instead of Blender's import blend). Duplicate names follow Blender's TWO rules, ported from
  its source and measured branch by branch: a datablock (object, mesh, camera) takes its base's smallest free number
  (two parts named `B.7` are `B.7` and `B.001`; a single mesh `Hull.005` splits into `Hull.005`, `Hull.001`, ...),
  within 255 bytes; a bone counts up from its own tail (`J.7`, `J.008`) within 63. A tail that is not ASCII digits
  fitting an int is part of the name (`Hull.١` threw before; now `Hull.١.001`, as Blender has it).
- **The GLB reader on the Lab's real sources**: an accessor is decoded ONCE and the primitives over it share the array
  (a Workshop split of 8.2 M vertices over 2,133 primitives was decoded as 125 M — 4 GB, "Insufficient memory"); the
  GLB's BIN chunk is read in place, not copied; the writer writes a shared array once (the registry's written files
  went from 759 to 737 MB). A file that REQUIRES an extension whose whole effect is a material's payload
  (`KHR_materials_pbrSpecularGlossiness` on a Lab source) is read and the payload carried — and written back as
  required; such a material previews untextured. Everything that changes how data is decoded stays refused.
  **Cameras** are carried verbatim with the node that holds each (a round trip dropped them without a word). The
  reader and writer drills now take the Lab's recipe sources too (the registry holds its outputs, these are its
  inputs); the reader drill states Blender's view of a file beside the file's: no mesh a node does not use, no
  degenerate triangle, no second face over the same three vertices (a Workshop-fused source carries 2,084 unused
  meshes of 2,107 — three quarters of its triangles — and 6,003 such faces).
- **The GLB reader and writer drilled on the rest of the specification** (round-trip diversity, 2026-10-02). Eleven
  generated fixtures (`tools/glb-reader-drill/fixtures.py`: normalized integer attributes, interleaved views, every
  primitive mode, a `.gltf` with sidecars and a data URI, cubic-spline keys, two scenes and an orphan, material and
  sampler variety with extras of every type, eight influences, a 72k-vertex grid, unicode and empty names) and 30
  Khronos sample assets (fetched once, `fetch_samples.py`) go through both drills — the reader against Blender, the
  writer round trip field by field and back through Blender — plus three samples a stage must REFUSE by name (sparse,
  morph targets, a texture-info extension). Found and fixed on the way: strips and fans were not measured (one
  `HafPrimitive.Triangles()` now serves the drill and the preview, which draws them too); Blender's nameless-joint
  and invented-material conventions stated on the C# side. **`HafModelDiff`** (the field-by-field compare) is in the
  package: **Model Reader ▸ Save as GLB…** reads its file back through it and says "equal field by field" or names
  the first difference. **The headless editor lane** (`tools/editor_tests.ps1`) gains a Model Reader section: every
  registry model and fixture read, built as meshes (`ModelPreview`, lifted out of the window), written and read back
  equal, in Unity's runtime under the system locale, with a Unity-mesh leak check (42/42). Every SCENE a file declares is
  carried now, with its name and extras, the default by index or absent as the file had it - an absent default means
  "show nothing at load" in the specification and is not turned into scene 0 (the writer had kept the default one and
  dropped the rest without a word). The Model Reader's preview draws what the default scene reaches, as a viewer does;
  the drill still counts every node, as Blender imports every node. `GlbRobustnessTests`: a corruption sweep (every
  truncation, every JSON byte four ways, every BIN byte, ten broken containers, bad sidecars) that must never crash,
  culture-independence of the written bytes, eight threads at once.

- **The GLB writer — step 2 of replacing Blender** (`GlbWriter`). A `HafModel` back to a `.glb`: one BIN chunk, every
  field the model holds, images embedded, uint indices when a mesh needs them, both influence sets; a material's
  extension payload, the texture samplers (wrap, filters), the `extras` of the asset (Sketchfab's author and licence,
  6 registry files), nodes, meshes and materials, the asset's copyright and the scene's name carried verbatim
  (specular/clearcoat textures survive; 28 registry samplers are non-default); a date-looking string in any of them
  stays the string it was (Newtonsoft's default parse had turned one into the machine's time zone). Deterministic (a
  second write is byte-identical, checked on every registry file), sized once (no growing buffers: a 106 MB model used
  to double through 256 MB), streamed to a `.tmp` name beside the target from the BIN buffer (one copy in memory) and
  moved into place; a failed landing leaves nothing behind. An `extras` of any JSON type is kept (the schema allows
  any). Refuses by name what it cannot write as it is - a primitive with morph targets (their data is not carried) or
  none at all, a sampler without keys, a non-finite number anywhere (glTF forbids NaN and infinity in accessor data
  too, not only in JSON), a double that does not fit the float32 the file holds (1e100 would cast to infinity), key
  times that do not start at or after 0 and strictly increase, an image that is neither PNG nor JPEG, a model over
  2 GB, a hierarchy whose Parent and Children disagree, a node with two parents, a cycle, a root that is somebody's
  child. Tested on a round
  trip of the reader's full fixture field by field; drilled on the registry: every extensions/extras object in the
  sources sits at a path the model carries (else FAIL), all 32 unique models written to disk (726 MB in 0.8 s), every
  one read back EQUAL TO ITS SOURCE FIELD BY FIELD (every vertex, index, material field, sampler, image byte, skin
  matrix, animation key), and Blender reads every written file as it read the original.
  **Model Reader ▸ Save as GLB…** writes the model the reader holds, for a round trip by hand.

- **The in-memory model and the GLB reader — step 1 of replacing Blender** (`HafModel`, `GlbReader`; the plan and
  its measurements: `docs/Review-Backlog.md`). A `.glb` or `.gltf` (embedded, data-URI or sibling `.bin`) reads into one
  model — nodes with transforms and hierarchy, meshes → primitives with every vertex attribute (positions, normals,
  tangents, two UV sets, colours, joints, weights, indices), PBR materials with textures and images, skins with
  inverse bind matrices, animations as sampled curves — with every component type, normalized integers and
  interleaved views decoded exactly, a second influence set (JOINTS_1/WEIGHTS_1) carried. What the reader does not
  implement is refused by name (sparse accessors, any required extension, a third influence set, a missing image
  file, a chunk past the file, an index outside its vertices, an accessor past its view, a cyclic hierarchy); morph
  targets are counted, not read. Tested on synthetic files field by field; drilled on the registry: all 35 GLBs
  (784 MB) read in 1.7 s and agree with Blender's evaluated import on triangle count, materials, images, joints, and
  on the values — world bounding box, surface area, centroid, winding, bone names, durations (Blender: 14.4 s plus
  boot). The values settled what counting could not: a skinned vertex is the spec's weighted blend of its joints
  over both influence sets, normals through the same matrices (`HafTransforms.WorldPositions` / `WorldNormals`), and
  the pose both sides state exactly is animation 0 at time 0 (`HafTransforms.PoseAt`; the sampler does STEP, LINEAR
  with slerp for rotations, and the cubic Hermite with the stored tangents for CUBICSPLINE). The
  Model Reader's turntable shows that pose by default (*Clip start*), or the file's static transforms. **Tools ▸ HAF ▸ Model Reader (GLB)…** shows what the reader sees in any file (or in every registry
  model at once): the counts, one row per mesh, the skins, the animations, the read time, a refusal by name — and a
  **turntable of the model as the reader read it**, built as Unity meshes from the model alone (the hierarchy's
  transforms through `HafTransforms`, the file's normals and UVs, the base-colour textures decoded from the embedded
  images): if the reader got any of those wrong, it is visible there. Unmirror / file normals / textures toggles
  isolate each.
  Nothing else uses it yet — the pipeline still runs on Blender; the next steps consume it.

- **A Blender script that crashes now fails the bake.** Blender exits 0 on an uncaught Python exception unless
  told otherwise (measured on 5.1), so every `ExitCode != 0` check in the Factory, the Vehicle Lab and the Clip
  Range dialog was dead for a crashed script: a crash after a partial output looked exactly like a finished run. The
  worst case was `rig_anim`, which writes the role clips LAST — a crash among them left the previous bake's role
  clips (baked against the old skeleton) beside a fresh primary, and the Factory called it baked. Every headless
  run now goes through one head (`BakerRules.BlenderScript`: `--python-exit-code 1` placed before `--python`, the one
  position Blender honours), `rig_anim` clears the previous run's role clips before it starts, the Vehicle Lab's
  probe fails on a crash instead of handing back a partial part list, and the Clip Range dialog discards a partial
  clip set instead of caching it for good. Only `deploy_convert` and the Lab's rig run already gated on their own
  completion marker; they keep it, and a script's own diagnosis (`VEHICLE ERROR`, `RIGANIM ERROR`, `PREP_ERR`) is read
  before the generic crash, so a deliberate failure keeps its reason. The Bake Tests' three launches (litmus, the
  deploy golden diff) go through the same head. And a role dropped from a recipe (or state-driven mode switched off)
  no longer leaves its `anim_<role>/` FBX under FactorySource behind: a bake sweeps the FBX of the roles it no longer
  wants (six, 5.1 MB, were on the project; the delete guard keeps a copy). The role's `_Clips<Role>` collection under
  Resources is deliberately left alone: the registry entry on disk references it until the save succeeds. A failed or
  cancelled rig run also removes the primary FBX it may have written and drops the slim-args stamp, so the reuse path
  can never take a crashed run's output as a finished one.

- **Model Workshop: a re-cut keeps what was decided about the pieces** (user: "when I split salegs_revenge.glb and
  then probe it in the fusion, none of my previous configuration seem to have survived"). Since 2026-09-16 a cut
  hands its own marks down to the output; it wrote them straight over the sidecars already lying beside that output,
  and a source with nothing of its own deleted them outright. Re-splitting the original over an existing split
  therefore wiped **345 group letters and 564 deletion marks** made on that split — because the original carries no
  groups at all, so the letters sidecar was removed and the marks became 842 inherited `S`.

  The two are not the same work. A Splitter's marks say WHICH PARTS TO CUT; the letters and marks beside the output
  are what was decided about the PIECES, in the Fuser, afterwards. And a re-cut of the same source reproduces the
  same pieces under the same names, so that work still fits: the sidecar already beside the output is read back
  against the new output (by name, through the resolver a Probe uses), kept, and what comes down from the source now
  fills only the parts it does not name. The group names ride along. A sidecar is deleted only when nothing is left
  that names a part of the new file, and the status says how many entries were kept.

  **And the Probe says when there are groups on disk it is not reading** (same user, minutes later: "my work is back,
  I still see no groups when I do a probe"). A re-Probe deliberately keeps what the window holds, so that a clear the
  user meant stays cleared — which also means a sidecar restored or appearing since the file was loaded is not read,
  and nothing said so. When the window holds no letters at all and the file beside it does, the status now counts
  them and names the button that reads them back.

  **Review**, three findings, all fixed. *A name is not proof*: the merge resolved the old sidecar against the new
  file by name without asking whether it was even the same model, so cutting an unrelated model to the same output
  path could hand a part called `Object_1` the first model's delete mark. A sidecar now states the source it was
  written from (`#from|<file name>`, beside `#name` in its head) and is kept only for another cut of that source;
  one written before that line existed is judged on how much of it still fits, since most of it naming parts of the
  new file is what a re-cut looks like and an unrelated model shares a handful of generic names at best. *A kept
  group keeps its own name*: the window's name for a letter is the SOURCE's name for it, and the output's group A is
  not the source's group A — a group renamed after the split had that renaming replaced on every re-cut. And the
  promised "Kept …" note *never appeared*: it was appended to a status line both callers then overwrote.

  **Review, second round**, three more. *The marker had to survive ordinary use*: Split and Cut stamped it, and the
  everyday "Save groups" / "Save marks" paths rewrote the sidecar without it, so editing the split output in the
  Fuser erased the provenance and the next re-cut fell back to name overlap alone — both writers carry over the line
  the file already had. *A name is not an identity either*: two directories can each hold a `ship.glb`, so the marker
  states the source's byte length as well (`#from|ship.glb|232590124`) — which, unlike a path, survives the folder
  being moved; a same-named source of a different size falls back to the overlap rule, so re-exporting a model costs
  nothing while an unrelated namesake is thrown out. And *only the letters that actually survived keep their old
  name*: every old `#name` line was loaded once anything was retained, so an old group A with no surviving part
  handed its name to a brand-new A the source had just contributed.

  **Review, third round** — and the end of guessing. A name plus a size is still not an identity (two files can share
  one; an edit can leave one unchanged), and the 50 % rule that stood in for it threw out four valid decisions of ten
  one way while letting generic names through the other. Both are gone. The marker now states **SHA-1 over the
  source's bytes** (`#from|salegs_revenge.glb|27f3e66e…`): the bytes are the model, the cut has already read every
  one of them, and hashing 230 MB is a fraction of what the cut costs. A sidecar whose identity is this source's is
  kept, proven; one with nothing that names a part is ignored; and everything else — no identity recorded, an older
  marker, or another identity, which is *either* this model re-exported *or* an unrelated one sharing some names, and
  no number tells those apart — is a **question put to you once**, for both files, with the real counts: "345 of 345
  group letters and 4 of 909 marks still name a part of the new output — keep what fits, or replace?" The overwrite
  dialog says the same in advance instead of promising a loss that may not happen.

  **Review, fourth round.** *The source's bytes are the model, not the pieces*: `Hull_CutA` keeps its name when the
  plane moves from 30 % to 70 %, so an old delete mark could take a substantially different piece without a word.
  The identity now covers the settings that made the pieces as well — for a split the merge distance and which parts
  were split or torn, for a plane cut the part, rule, axis, plane and tilt — so the same source cut differently is
  the question, like a re-export. And *the question came after the output had already been overwritten*, with no
  Cancel, so a user facing uncertain matches could neither stop it nor get the old output back. Both cuts now hold
  their result in memory, plan the sidecars first, ask with a Cancel that writes nothing at all, and only then write
  the output.

  **Review, fifth round.** *A planning failure was reported as success*: the caller wrote the new output and left the
  old sidecars beside it — the exact bug this entry opened with. It now stops before the write, writes nothing, and
  says why. And *the settings were hashed as they display, not as they are*: a plane rounded to four decimals let two
  cuts a hair apart share one identity while a face lay between them. The exact doubles the cut used are hashed.

  **Review, sixth round.** *A sidecar that could not be written after the GLB had been* — read-only, say — left the
  old sidecar beside the new file and the caller reporting success: the same gap as the planning failure, one step
  later. Every sidecar is now staged to `<path>.new` before a byte of the output is on disk, which proves the folder
  writable and catches a read-only target in time to write nothing; the output is written; then each staged file
  takes its place. Should that last step still fail, the stale sidecar is removed so nothing describes the replaced
  file's nodes, and the status reports a failure — never "Kept …".

- **Model Factory: a per-unit correction to the water level** (user: "in many cases the water level in game does not
  correspond correctly with the preview, I think we need a custom slider to adjust the water level"). The pack's
  `waterLevel` is ONE number — how far the game's water surface sits above a baked model's origin — calibrated once
  in 2026-08-18 against a cruiser, and every vessel's Z is dialled against it. It does not hold for every unit: HAF
  repoints a mesh into a DONOR unit, and the game floats that donor where it floats it. So a ship dialled to sit
  right in game reads as riding high against the standard plane in the preview, and the preview stops being able to
  predict anything. Measured on the Steam Ship of the Line before building this: the registry says `z -0.30`, the
  last bake logged `offset=(0.00, -0.40, -0.30)`, and the preview's keel readout of `-0.46u vs waterline` follows
  exactly from those two — the preview, the registry and the bake all agree with each other, and the game does not.

  So the slider moves the **water**, not the model: `ModelDef.waterOffset`, world units, added to the pack standard,
  shown beside the preview's water readout. Slide it until the preview's waterline matches what the game shows, and
  the preview tells the truth for that unit from then on. It is stored per entry (so the calibration travels with the
  pack, as the 2026-08-18 decision wanted: no machine-local copy that could shadow the standard), it is preview-only
  (it never reaches `BakeConfig`, so no bake moves), and 0 — the default, and the usual case — means the pack's
  standard holds. What sinks the model is still `Position offset (Z = waterline)`.

- **Model Workshop: a file rewritten under the window is a new file** (user: "I marked Material2_27 for split and
  when I moved to the model fuser I expected Material2_27_Part_001 to be ungrouped because it is a new part, instead
  it was marked with the wrong group or deleted, as if it got shifted somehow"). It had been shifted. The checks, the
  deletion marks and the ⊕ letters cross a re-Probe by NODE INDEX — which is an index *into a file* — and the only
  thing asked before carrying them over was whether the path had changed. The Splitter had just written a fresh split
  of the original over `salegs_revenge_split.glb`, the path the Fuser was holding; the Fuser saw the same path, kept
  its rows' marks, and laid them over the new file's nodes. Node 626 had been one part and was now the first piece of
  another, and the marks saved beside the new file (842 of them) were never read, because the window thought it
  already had them. The rows now carry over only while the path AND the file at it are unchanged — a stamp of its
  length and write time, which costs a directory entry rather than a read of a 230 MB ship — and the status line says
  so when they are dropped, since the marks did not vanish, the file did.

  **And the overwrite dialog says what goes with the file.** The same run replaced that output's sidecars: 508
  deletion marks and 108 checks, gone, with nothing said but "Overwrite existing file?". The sidecars beside a file
  describe *that file's* parts, so a new output at the same path cannot keep them — but the dialog now names them
  ("508 mark(s) (Split, Tear and Delete) and 22 group letter(s)") before anything is written.

  **Review:** two more ways the old rows reached the new file. A stamp checked only when Probe is pressed leaves the
  rows in the window live, and Fuse, Split, Cut and both Save buttons work from them — a Fuse would have grouped
  whichever parts now sat at those indices and written the wrong shell. The window watches the file instead: the
  moment what is at the path stops being what was probed, the rows go (on the Layout pass, at most twice a second,
  reading a directory entry rather than the GLB), and each of those entry points asks the same question again for the
  moment in between — asked of what was PROBED, not of the rows, because the rows are not the only state built from
  that file: the plane cut holds a part's geometry and node index of its own, and a probe that threw leaves the rows
  empty with that geometry alive. And the group NAMES go with the letters: they are read from the file's sidecar and were only
  ever added to, so a group the new file leaves unnamed kept the old file's name — on the fused shell and in the
  sidecar the next Fuse writes.

- **Model Fuser: the same answer, six times sooner** (user: "fusing the Saleg's Revenge took a long time, could you
  look if we could speed it up?"). The ship's 21 groups — 361 parts, 4.7 million faces — took **578 seconds**; they
  now take **94**, and the largest group on its own falls from 557 s to 53. Nothing about what the fuse decides has
  changed: every line of all 21 groups' reports is identical to the old ones, and the fused file comes out byte for
  byte the same.

  A fuse is as long as its largest group, and that group spent its time in two passes with one piece of machinery
  under both. All three were measured rather than guessed:

  - **Asking each face what lies a hair's breadth in front of it or behind it** took 412 of those 557 seconds. The
    reach is half a percent of the model and a ship is dense at that size, so the search looked at 43 billion
    candidates across three million faces — 14,470 apiece — and read each one's centroid, radius and normal through
    its index, four cache misses a candidate. Those numbers are now packed alongside each grid cell in the order the
    cell is walked, so the rejection (which throws out 96.6 % of them) reads straight down memory, and every face's
    question is asked on its own core. 412 s → 19.7 s. Per SHEET was tried first and measured worthless — 50.4 s
    against 52 s on one thread, for fourteen times the processor time — because the sheets are wildly uneven and one
    of them holds most of a group.
  - **Judging the sheets** — which way each surface faces — took another 80 s, on one core, with seven idle. A sheet
    reads finished tables and writes only its own faces, so they are judged at once. 80 s → 1.1 s.
  - **The column walk** underneath both ("is anything above this face, is anything beneath it") ran a full
    Möller-Trumbore intersection against every triangle in a cell a 256th of the model wide: 930,000 queries, 4,220
    candidates each, 3.9 billion ray tests. A vertical ray answers three comparisons before it needs the intersection
    at all; each triangle now also sits in the finest of a ladder of grids that it fits inside, rather than all of
    them in one coarse one; and a face that is asked the same question twice is answered from the first time.

  All four are rejections and rearrangements around tests that are untouched — the ray test, the exact twin test and
  every verdict rule still decide, on the same numbers, in the same order.

  **Review** — two findings, both fixed, both measured:

  - *The packed filter's slack was read off the model's SIZE.* A float's error is a fraction of the magnitude it
    holds, not of the model's extent: two skins 0.02 apart at y = 2^30 land on floats 128 apart, because what is
    representable up there are multiples of 128 — and a slack taken from a ten-unit pair of skins is a thousand times
    too small to cover it, so the pair was thrown out before the exact test ever saw it and read as un-twinned. A
    model placed far from the origin by a node transform could therefore have come out with a different winding. The
    slack is now read off the coordinates the group actually occupies as well as its extent, and a fixture at 2^30
    (`A_double_skin_far_from_the_origin_is_judged_the_same_as_one_at_it`) pins it — it fails on the first cut.
  - *Every group built the whole file's occluder index, whether or not it asked anything of it.* The first cut built
    it up front to keep the lazy build off the worker threads. But reading every mesh node of the file and
    transforming its triangles is ten seconds and hundreds of megabytes on a big ship, and a group whose sheets are
    all closed and consistently wound never walks a column at all: on the Steam Frigate's 23 groups this turned
    master's 112 s of stage time into 129 s. It is built on first use again, behind a lock, with the finished array
    published last — 89.6 s.

  The fused file is byte for byte master's on all six ships measured (the Saleg's Revenge, HMS Svea, SMS Wespe, RMS
  Teutonic, SS Romanic and the Confederate frigate), every one of them is faster than master, and the peak memory of
  the biggest run is unchanged (16.5 GB against master's 16.6 — the fuse holds the whole model per group, which is
  master's shape and the next thing worth attacking).

- **Model Workshop: a cut carries its marks to the output** (user: "when I cut up a part, I end up losing all
  configurations on it, so whenever I make a cut it should also copy the configuration so I don't have to start from
  scratch"). The ⊕ group letters have travelled with a cut output since 2026-09-16; the Split, Tear and Delete checks
  did not. Only the source kept them, so opening the output meant marking everything again — worst on a plane cut,
  which leaves every other part's checks untouched and unspent. They ride along now the same way: a part that
  survives the cut keeps its own check, and the pieces a cut creates inherit the check of the part they came from
  (`WorkshopRules.TransferLetters`, already the letters' rule and already tested). Written beside the output as
  `<output>.glb.marks.txt`, which the first Probe of that file reads. **Review:** both sidecars come out of ONE parse
  of the output — the first cut of this wrote the marks from a second read and a second full geometry analysis, a few
  lines after the letters had done exactly that, which on a 36 MB ship is seconds and every byte read twice.

- **Model Fuser: an underside keeps its facing** (user: "het kraaiennest is transparant vanaf de onderkant na fusie",
  HMS Svea's fighting top). The flared underside of the mast top — 742 faces, all authored facing down, high above
  the belly line — came out of the fuse with 351 of them turned up, see-through from below. The direction pass's last
  resort, the radial score, calls every face high above the belly that points down "inside-out", and at the exact
  weld the flare fell into 660 sheets of one or two faces, each scored -1.00 and reversed whole (a wider weld turned
  more, not fewer: the sheet is wrong by that rule at any size). What makes it an underside is in the geometry: the
  platform's floor a few units above, the deck far beneath. So before a down-facing sheet above the belly is turned
  on the score alone, its faces are asked what lies above and below them along the column; a ceiling close above
  and at least three times that much air beneath keeps the sheet as authored — and what the air ends on must be
  ABOVE THE BELLY LINE: the same day's drill on the Teutonic found a promenade deck authored facing down under a
  higher deck, which the distance test alone kept down (684 faces see-through from above, where master had turned
  it up); the room under a deck ends on the hull's bottom, which is below the belly line by construction, and the
  deck under a real underside is far above it. Reading which WAY that surface faces was tried and abandoned in
  review: the group's own faces carry whatever the passes have already done to them, so the verdict would depend on
  which sheet was judged first, and reading them as authored instead is wrong wherever the source itself is
  miswound — the Svea's deck under the mast is authored upside down, and asking it cost 332 of the recovered ray
  cells. Distances only, so a surface doubled by duplication and a mirrored instance both stop mattering. One-sided and narrow: a deck wound down has the sky above it and is still turned, an inside-out
  hull bottom faces up, side plating is not level — all go through the score as before. The island line says "kept
  (an underside: N of M down-facing faces have a ceiling D above and a floor D beneath)" or "reversed whole (not an
  underside: …)", and the summary counts the undersides. A sheet with NOTHING beneath it is not an underside either
  (found in review twice over): an empty column read as infinitely deep air, cleared the ratio for free, and the
  report then printed a floor distance nothing had been hit at. Tested (the underside kept; the sky-above sheet
  turned; the deck under a deck turned; the deck over an inside-out hull bottom turned; nothing beneath turned, and
  no invented floor in the line; a doubled and a mirrored surface beneath still read as ground). MEASURED, per-ray
  census over the fighting top, cells solid in the source and see-through in the fuse: **1,622 → 52** over six
  directions, and **733 → 0** from below. Swept over five ships, every group, against master: **10 of 102
  groups change, and every one of them is a group that keeps an underside** — nothing else moves. The largest
  change outside the Svea is the Teutonic's group X, 788 fewer faces turned, and a ray census over that group is
  identical to master's cell for cell: what the rule keeps there is a doubled surface whose facing no ray can see,
  so the output simply stays closer to the source.

- **Vehicle Lab: a Gun section** (user: "I cannot set this value, why is it in deploy anyway?"). The Gun pivot,
  the deploy raise and the recoil dials moved out of *Deploy — trails opening, sails furling* into their own
  *Gun — pivot, deploy raise & recoil* section, and nothing in it is greyed out any more: the pivot is a recipe value
  the Animation Lab's pivot preview names, so it is always editable, with a note saying when it takes effect
  (Generate places the bone, Bake ships it) and what to mark when no gun part is marked yet.

- **Animation Lab: an Elevation slider in the preview** (user: "I have no idea if the elevation axis is the correct
  one, so in the preview could you add a slider that allows me to raise the turret from min to max"). With a *Gun
  elevation — max* dialled, the preview row gains an **Elevation** slider (0 = resting, right end = the max) that
  turns the bone the game will turn — the Turret bone if set, else the Gun bone, found by the runtime's substring
  rule — about the chosen Elevation axis by the runtime's angle (negated, so a positive max raises), composed onto
  the playing clip every frame as the game's BoneRotation layer composes onto the pose; the bone's rest rotation is
  restored before each sample so nothing accumulates. It loads the first baked role when no clip is in the preview
  (the rest-pose draw list has no bones), and names the bone and axis it turns next to the slider. A sideways swing
  means the wrong axis; a dip means flipping the sign of the max. The bone pick and the angle are unit-tested.
  **Pivot** (user: "the pivot point is not correct, so could you give me a slider which allows me to configure the
  pivot point along the length of the gun"): a *Pivot* slider under the Elevation axis setting (user: "put it below
  the elevation axis") previews the elevation about any point of the
  breech→muzzle span — the span measured on the vertices skinned to the gun bone, in the bone's frame, the breech
  the end nearer the parent bone, exactly the rig script's rule for its own "Gun pivot" — by shifting the bone so
  that point stays put. The game turns the bone about its origin, which only the Vehicle Lab's Generate places, so
  the slider starts at the rig's current pivot (read off the same span) and names the number to dial into Vehicle
  Lab ▸ Gun pivot before Generate and Bake. Span, fraction and point are unit-tested.
  **Review (two rounds, mine and an external one):** the editor no longer re-derives the span at all — it re-derived
  a different set of vertices and a different rule, so the number it advised could not be dialled. The rigger now
  publishes its own measurement (`VEHICLE GUNSPAN bone=… breech=… muzzle=… extent=…`, bone-local source units) and
  the Vehicle Lab keeps it beside the output GLB as `<glb>.gun.txt`; the editor reads it and measures only the
  bake's scale, as the ratio of the assembly extent on the baked rig to the recorded one. That fixes four wrong
  numbers at once: a marked **cradle** welds to the gun bone but is excluded from the span, a marked **brake** pins
  the tip instead of the bounding-box extreme, **recoil** parks the tube on its own bone under Gun, and at exactly
  **0.5** the rig leaves the head at the assembly's bbox centre rather than the span's midpoint (drilled on the
  gunboat: dialling 0.36 reads back as 0.3600, the 0.5 default as 0.4996). With a **Turret** bone set the pivot
  preview is withheld and says why — the elevation turns the turret and Gun pivot cannot move it. Also: the bone
  pick now takes the **first substring match in the rig's own order**, as the runtime does, instead of preferring an
  exact name (with `b005_GunShield` before `b012_Gun` the preview turned the barrel and the game the shield); bone
  names are **no longer trimmed**, so a stray space fails here exactly as it fails in the game, and says so; the
  bone's rest pose is read from the **prefab**, so resolving a bone mid-playback can no longer capture an elevated
  pose as its rest; the pivot fraction is **cleared between models**; and the *Rig's* button no longer clamps.
  **Third round:** the rigger no longer treats exactly **0.5** specially — it used to skip the slide there and leave
  the head at the whole assembly's bounding-box centre, so the one value the preview could not reproduce was the
  default one. `gun_pivot` now always places the head that far along the tube, which is what the dial claims at both
  of its other ends; a gun left at 0.5 (an untuned gun by definition) moves from the assembly's centre to the tube's
  midpoint the next time it is generated, and the Vehicle Lab's tooltip says so. And the pivot safeguard is an
  **identity** check against the rig's Gun bone (`Gun` or the bake's `b012_Gun`) rather than a substring test, which
  had accepted `b005_GunMount` — the bone the runtime's first-match rule actually picks when it sorts first — and a
  configured `GunTurret`, and then advised a pivot for a bone Gun pivot cannot place. Tested. **Fourth round:** that
  identity check accepts any single-letter index prefix, not just `b###_` — a model with donor sockets bakes its
  bones as `A###_` so every real bone sorts ahead of the donor names, and the `b`-only form withheld a pivot preview
  that was perfectly valid. The 0.5 change was measured against this pack rather than left as a worry: three of the
  four gun recipes sit at the default, none of them marks a cradle, so for each the assembly and the tube are the
  same geometry and the trunnion moves by well under a thousandth of the tube (the gunboat: 0.4996 → 0.5000). The
  one tuned recipe is at 0.25 and never took the special case.

- **Bake Tests: the Model Workshop and the Vehicle Lab have rows** (user: "could you add fuse and split and extra
  generate test to the bake test"). Neither tool was exercised by any row: the Workshop's split/tear/fuse ran only on
  synthetic fixtures in the C# suite, and nothing automated ran `vehicle_rig.py` end to end. Three rows now:
  *Does the Model Workshop still split, tear and fuse?* takes every Vehicle Lab recipe's source GLB in memory
  (nothing on disk touched), splits every multi-island node (no merge, and the 1 % default), tears the smallest
  multi-island node, fuses the largest nodes up to 150k triangles into one shell, and checks no triangle is lost,
  every split child is one island, node names stay unique, the shell is in the output with its reported count and
  kept at least half the triangles; then a golden diff of the counts (`Tools/workshop_golden/<file>.txt`). Drilled
  outside Unity on all 18 recipe sources: every invariant holds, about six minutes in all; a tear of EVERY node was
  cut from the row after it took 374 s on the frigate alone (a tear labels every vertex against every island's
  mirror — the largest node alone 215 s, the smallest 3 s). *Does the Vehicle Lab still generate?* runs Generate
  headlessly — the SAME Vehicleize the button runs, in a window instance that is never shown: no dialogs, no
  preview, no clipboard, every file under `Logs/bake_tests/lab` — on the representatives (the first recipe marking
  oars, a gun, wheels, sails, a rotor, tracks) or on every recipe, requires the completion marker, the output GLB and
  an armature under 256 bones, and diffs the run's summary lines (bones, clusters, clip frames, reduce tiers) against
  `Tools/lab_golden/<recipe>.txt`. A missing golden is captured (reported, not a pass); delete it to re-bless an
  intended change; a mismatch leaves a candidate next to the report. The pure half (the snapshot filter, the diff,
  the representative pick) is unit-tested. **Review:** the Lab rows validate the output GLB itself — a skin with
  joints and a rendered mesh, read from the file (an export that lost the armature after the log line would have
  matched the golden); the Workshop row's fuse group is the parts that FIT the budget, largest first (a hull over
  the budget no longer makes a single-part fuse that takes minutes); the representatives are picked only among
  recipes whose source is on disk, the rest listed as not representable. Tested. **Second round:** the GLB check
  counts RIGGED mesh nodes — a mesh with a non-empty POSITION accessor bound to a skin that exists and has joints —
  so a static mesh beside an unused skin fails; and the fuse picker seeds the group with the largest PAIR that
  fits when the largest-first fill ends with one part (100/90/60 at 150 fuses 90+60, not 100 alone). Tested.
  **Third round:** a rigged mesh node also needs non-empty JOINTS_0 and WEIGHTS_0 on the primitive — an export that
  dropped the vertex weights kept its positions and its skin and passed. Tested. **First live run (user: "several
  tests failed"):** 19 of 20 recipes failed with "the run printed no armature line" — the script prints that line
  on the tracked-vehicle path only. The rows no longer require it: the joint count comes from the output GLB's
  skin, and where the line IS printed it must agree with the file. The Workshop and Bredley failures were goldens
  captured by an earlier build of the rows (before the fuse-selection and GLB-line fixes); those goldens were
  deleted for recapture — a golden captured before a row's own rule changed is stale by definition.

- **Vehicle Lab: a Window role with its own reduce dial** (user: "add the reducable part type Window"). Glazing -
  portholes, bridge windows, windshields, skylights - is a role of its own with a **Window reduce (%)** slider in
  Vertices control (enabled while Window parts are marked, in the reduce summary, the Verify projection, the recipe;
  absent key = 0 = untouched), a Show-only filter, and `window` / `windshield` / `windscreen` / `glass` guessed from
  part names. A weld tier like Detail (seams welded within each material, then collapse). Appended last in the role
  list, so every saved recipe's roles keep their numbers. Reaches the rig script as a tagged
  `windowreduce=@file|percent`; an older script ignores the tag, so it and a newer Lab still run together; a
  malformed tag is a hard error. **Review:** the Window and Shroud names files are written and sent at every dial
  setting (percent 0 when the dial is off), not only above 0 % - the script's artifact purge protects a marked part
  only when its name arrives, and a sphere-shaped pane still called Icosphere was deletable at 0 % despite the mark. Test: the tag's names text and percent, absent at 0, clamped 0..95, a '|' inside a
  part name kept, a missing '|' or a non-finite percent refused.

- **Vehicle Lab: Gun is a reduce tier** (user: "add Gun part type as a reducable group"). A **Gun reduce (%)** slider
  in Vertices control, enabled while Gun parts are marked, counted in the reduce summary, in the Verify projection,
  saved and loaded with the recipe (absent key = 0 = untouched). A weld tier like Wheel/Body (seams welded within
  each material, then collapse), not the rope soup pass, applied to the parts the Lab already sends as the gun list,
  before the script measures the Gun bone from them - so the breech, the muzzle tip and the recoil span come from
  the reduced tube. Reaches the rig script as a tagged `gunreduce=<percent>`, absent while the dial is 0, so an
  older script and a newer Lab still run together; a malformed value is a hard error like the other tags. Test: the
  tag's percent, clamped 0..95, absent at 0, refused when not a finite number.

- **Model Fuser: a fuse group can be named** (user: "when you have selected a group, it should be possible to name
  the group in an additional field, which also gets visible in the combo list"). With "Show only" on one group, a
  "Group ⊕F name" field appears; the name shows in the "Show only" list ("Group ⊕F — deck (3 parts)"), is saved
  with the groupings (Save groups, and every Fuse writes it) as a "#name|F|deck" line that every earlier reader
  ignores, comes back with the letters on load, and names the fused shell — Fused_F_deck instead of
  Fused_F_<first part>. The names are cleared with the rows when another file is probed. Test: the line round-trips
  by letter, malformed lines are skipped, the resolver still reads the letters, and the shell name. **Review:** the
  fused output's own groupings sidecar carries the names too, so a named group keeps its name when the fused file
  is reopened in the Fuser. Tested.

- **Model Cutter: Tear — Split, plus a cut wherever the other side of the ship has the welded object separate**
  (user: "the split command only really splits parts that are not connected; we need a method that can separate
  them even when they are connected" — the Wespe's davits, welded into the deck part, intersect the paddle wheels
  in the final model; "it could look at mirror parts when available, because on the mirror side it is separated
  correctly"; and, after a first cut that also tore along sharp seams: "it created way too many extra parts, at
  most I expected 33 extra parts" — the island count). Tear (the row popup, or the T key) makes the same islands as
  Split, under the same Merge slider, and cuts a welded island only where the mirror says so: every face is
  mirrored across the centreline and labelled by the nearest island there within 0.1 % of the model — its own
  island first (a deck spanning both sides mirrors onto itself and is never cut), else any other island of any
  part — and the island is cut wherever the label changes, through welded vertices as well. Nothing else is cut.
  Pieces small in both surface and face count (under 2 % of the island's) are glued back onto their longest-cut
  neighbour — the deck under a fitting, labelled by the fitting where the mirror deck has a hole; a davit is a thin
  arm of many faces and stays. Lossless, like Split: the pieces become _Part_NNN children, the mark travels in the
  marks sidecar as T, and the report says which mirror islands claimed what. Measured on the Wespe: the split
  file's 44,080-face deck part, 29 islands, tears into 66 pieces in 3 s, and the unsplit 63,741-face part at 2 %
  merge, 25 islands, into 87 — in both the starboard davit's arm comes off as one 2,048-face piece with its tackle
  blocks beside it, and the other davits along the side the same way. Tests: a davit welded into a deck comes off
  where the mirror side has it separate, not where the mirror side is welded too, not without a mirror; a part's
  own islands stay the islands Split would make, plus the cut. A Tear mark survives a re-Probe and is saved and
  loaded with the marks sidecar like a Split check (user: "it appears Tear is not saved"). On the way, the whole-file samplers (the belly
  frame, the fuse's view from above) skip a file's line and point primitives instead of giving up: the Wespe's
  source file carries rigging lines.

- **Model Workshop: every part has a unique name from the moment it is probed** (user: "all parts need to get a
  unique name so that after cutting they don't start to conflict" — "give all parts that are not unique a unique
  name so that any part split up or torn up will remain unique"). A game rip names every part after its material;
  the Wespe has ten nodes called "Material2", and everything that names a part — the Lab's roles, the sidecars'
  name+index lines, a recipe — then fits several at once. The Cutter and the Fuser now read the file with every
  duplicate made unique first — Material2, Material2_2, Material2_3 … in node order, never colliding with a name
  already in the file — so the list shows those names, marks and letters are kept under them, every child a
  Split, Tear or Fuse makes takes its name from them (Material2_3_Part_001), and the output carries them. The
  source file is never touched and node indices do not change; a file already unique is read as it is. Test: two
  "Deck" parts and an existing "Deck_2" — the second Deck becomes Deck_3, a second pass changes nothing.
  **Review (P1, P2):** a sidecar written before the renaming names its parts as the file did, and against the
  renamed rows the resolver fell back by name — "B|2|Deck" landed on the one row still called Deck, at node 0,
  and node 2 lost its mark. Sidecar lines now migrate to the rows' unique names before they are resolved (a line
  whose index still carries the file's name takes the unique one; the rest pass through). And a Split check now
  replaces a Tear mark everywhere ("Check all splittable", the Space key, the operation itself): Split runs first
  and takes the mesh, so a row checked for both was torn into nothing. Tested. **Second round:** the legacy
  sidecar layout (name in the middle, index last) migrates the same way, and the "no mark" keys (–, 0, Backspace)
  clear a Tear mark too. Tested. **Third round:** a sidecar line whose name the file gives to several nodes is
  settled by its index or refused with a reason ("A|Deck" without an index, "B|9|Deck" with node 9 no Deck),
  never handed to the one row still called Deck after the renaming; and a bare _number tail is no ancestry for
  the Lab's role inheritance — Hull and Hull_2 may be two parts, and Hull_2 would have taken Hull's role, an
  Ignore among them. Only the Cutter's own tails (_Part_NNN, _CutA, _CutB) inherit. Tested. **Fourth round:** a
  legacy line that reads two ways ("A|Hull|3" beside two Hulls and a part literally named "Hull|3") is left
  alone for the resolver to refuse as ambiguous, as it always did. Tested.

- **Vehicle Lab: the classification follows the cut** (user: "I'm getting tired of having to reclassify all the
  time after a split"). A re-Probe keeps roles by part name, so a part the Cutter made from another — X_Part_001,
  X_CutA, or X_3 after the unique renaming — used to come back as Default and had to be classified again. Now a
  part with no role of its own takes the role kept under its nearest ancestor name (Material2_3_Part_001 →
  Material2_3; Hull_CutB_Part_002 → Hull_CutB → Hull): load the model's recipe, switch to the cut file, Probe, and
  the pieces carry their parent's classification. Test: the ancestor names, nearest first, and the names that have
  none.

- **Model Workshop: the highlighted part stays in view when the filter changes** (user: "when you have selected a
  part while a filter is active, and then disable the filter, I expect the selected part to remain selected and in
  the window"). The highlight did survive a filter change, but the list kept the old scroll offset over a
  differently ordered list, so the highlighted row landed anywhere — usually off-screen. The shown list's identity
  is now checked at every repaint, and when it changes with the highlighted row still shown, the list scrolls to
  that row exactly as the ↑/↓ keys do (the same arithmetic, now a pure rule with tests). A mark that hides the
  highlighted row still advances it to its neighbour in the same slot, as before.

- **Model Fuser: a double wall with an undecided twin vote keeps its authored winding** (user: "another see-through
  fuse issue next in the stairs leading below", SMS Wespe). The companionway is doubled the way the gun was — every
  face has an opposite partner a quarter of the reach away — but the copies are not coincident, so the twin rule
  does not see them, and as on the gun's ring the copies swap roles at the fold: the landing's up-facing faces belong
  to the copy that faces the well on the walls. Two passes then went wrong at once. The parity walk read each copy
  as inconsistent at the fold and turned 38 of its 77 faces, and the twin vote (33 in front / 44 behind, short of
  the 70/30 it needs) fell through to the radial score, −0.27 against the −0.25 line, which turned the sheet whole:
  walls facing into the deck, the hull's insides visible from above. The radial score judges a *single* skin and
  the parity walk a surface with *one* right side; a sheet the twin evidence already describes as double-walled is
  neither, and its source, which is the reference, renders it. An open sheet twinned on most faces whose vote is
  undecided now keeps every face as authored — parity flips included (keeping the sheet but not the flips left the
  landing facing down: 49 ray cells, measured). Its report line reads "double wall, kept as authored" and a Details
  line counts such sheets. Measured with the honest per-ray census over the stairwell box: 230 cells solid in the
  source and see-through on master → 1 (on another part); the ship's other changed clusters 6/5/6 → 0. Against
  master the fixed fuse changes 158 faces on the Wespe, 31 on the frigate, 6 on the Romanic, 26 on the Teutonic and
  none on the paddle steamer; every non-Wespe cluster censuses identically before and after. Test: a wall facing
  the hull's axis with a skewed opposite skin (48 twins in front / 32 behind) was reversed whole; both now keep.
  **Second cut** (user: "it still seems to look transparent", after regrouping): the deck plating round the hatch
  came out as a 96-face sheet, 48 twins in front / 48 behind, whose signed volume read a confident −0.70 — half of
  it is one copy and half the other, so the cones agree on a sign that means nothing — and the volume rule, asked
  before the twin evidence, reversed it whole: 146 ray cells of deck see-through from above. An undecided double
  wall is now asked before the volume (a decided vote still defers to it, as the tie-breaker note says). Test: a
  U-shaped double wall with volume agreement −1.00 and a 32 / 48 vote, reversed on master, kept now. And the rest
  of that deck belonged to the 10,713-face hull sheet, which was *kept* — the parity walk itself had turned the
  plating, as the smaller side of a 2-colouring: a 255-face minority. Measured from far outside the model, 22 of
  those faces are exposed on their authored front (the deck strip round the hatch) and 6 on their back; the 89
  majority faces across the seam are all exposed on their authored front. Both sides are right as authored, and
  what joins them is a game rip's join — a deck welded to the bottom edge of the wall above it, a deck top abutting
  a ceiling in one plane — which no winding satisfies and which the size rule "satisfied" by turning the smaller
  region. No local reading of the seam tells a join from an error (a deck meeting a ceiling in one plane looks
  exactly like a reversed patch; a seam classifier was tried and measured wrong), so the fuse now uses the evidence
  the census uses: the view from above. Before a parity class is recoloured, every level face of both classes is
  asked whether anything of the whole model sits above it (a vertical ray against every mesh node of the file — the
  group alone read 57 ceilings as exposed whose decks belong to other groups); the recolouring
  that leaves the most exposed faces showing their front wins, and on a tie the size rule stands. A reversed patch
  shows its back to the sky and is turned as before; the deck strip shows its front and stays. The report says so
  per sheet and in a Details line. Tests: a floor welded to the bottom edges of four outward walls stays up; a
  reversed quad in a flat strip is still turned.
  **Fourth cut** (user: "I still see through the walls", the stern companionway, group G, on master too): a 47-face
  open well — walls facing into the well, floor and steps facing up, as the source has it — whose cones about its
  own centroid read a confident −0.85, so the volume rule reversed it whole: walls into the deck, floor down,
  3,733 ray cells see-through and the stairs visible through the wall. The same evidence now guards the reversal: an
  open sheet that already shows up-facing faces to the sky, three to one against backs, is not reversed, an up-facing face
  counting only when the hull lies beneath it (an upturned boat's bottom sees the sky exactly as a well's floor
  does; the deck exemption stays as it is). Stern box, honest census: 3,733 cells see-through on master → 32, all
  pre-existing. Whole ship: 893 → 69. And the parity rule's other half — turning the *majority* when it shows its
  backs — was measured wrong on the frigate's boats (an open boat shows its backs to the sky as authored) and is
  gone: the minority is only ever kept. And a minority kept that way is not turned with its sheet when the
  direction pass reverses it (the Teutonic's group T: on master the two wrongs cancelled; with the join kept, the
  reversal turned the kept faces down) — the reversal skips it and the veto counts only what the reversal would
  turn. Tests: a well of four inward walls and an up-facing floor is kept; an inside-out box with an up-facing lip
  kept as a join is reversed with the lip left up.
  **Review (P2):** the occluders were read from the file at their authored positions while faces were asked at
  their welded positions, so a weld that moved a face left its pre-weld copy above it, shading it (a 0.005 seam
  under a 0.01 weld turned a well's floor). The group's own faces now come from the welded geometry, the face
  itself excluded; other nodes still from the file. Tested; byte-identical on all five ships at weld 0.

- **Model Fuser: a part that is double-sided by duplication is fused as two copies, not one soup** (user: "an issue
  with the fused gun that becomes visible in the Vehicle Lab", SMS Wespe). The gun carries every face twice, wound
  both ways, each copy with its own vertices — 6,000 of its 6,053 faces. Welded by position the two copies shared
  every vertex class, so every edge was a *four*-face edge: no face had a partner, the sheet walk paired nothing
  (62,928 sheets for 68,974 faces), each face was judged alone by the radial score, and the copies came out with
  scrambled windings. Then both copies landed on one output index triple, and Blender's importer — every Lab probe
  and every bake runs through it — drops duplicate polygons and kept one copy at random (9,033 of the gun's 14,463
  faces). Rendered: a clean solid before the fuse, holes through the reinforce and breech after. A face whose three
  welded classes match another's with the *opposite* orientation is now the second copy and keeps vertices of its
  own, as the source had them; each copy is one manifold sheet judged whole and emitted on its own vertices (the
  gun: 5,430 duplicate index sets → 53). Same-way duplicates stay welded — an importer dropping one of those loses
  nothing — and a vertex shared with an unpaired face stays welded so a copy is never torn from its neighbour. The
  report says how many twins it found. Measured per face in six directions against master: the Wespe's
  see-through faces 6,188 → 3,024 over 42,691 changed; the frigate and paddle steamer byte-identical; the Romanic
  and Teutonic a dozen invisible faces. Test: two coincident plates wound both ways fuse to two sheets of two faces,
  never four of one, with no two output faces on one vertex set; a plain plate and a same-way duplicate are untouched.
  **Second cut** (user: "still issues on the barrel compared to the original"): kept apart, the two copies were still
  *judged* as two sheets, and each copy is only mostly one way — at the reinforce ring, where the surface folds back
  into the barrel, the outward face belongs to the other copy than everywhere else, and the parity walk sees the fold
  as consistent. Reversing copy B whole turned its ring faces in beside copy A's, and the ring's underside vanished
  from below. An authored opposite pair is *already* two-sided, one face each way at every position, so no reversal
  can improve it and any reversal of one copy breaks it: twin faces now keep exactly their authored winding. The gun
  box measured from six directions, counting a hit solid if *any* face there faces the ray: identical to the source,
  zero cells gained or lost. Whole ship on that honest measure: Wespe 847 see-through cells on master → 767 (source
  646); Romanic 9 → 9. (A naive census that trusts the ray's first hit reads authored pairs as coin flips and
  claimed the opposite; it is not the measure.)
  **Review (P2, P3):** a twin must *coincide* — the first cut compared welded classes, so a thin plate's two skins
  within a non-zero weld radius passed as twins, were un-welded and exempted from the winding rules; every corner must
  now sit within a millionth of the model of the other face's. And the winding is restored *before* the counts, so
  `FacesRewound` and the per-part line describe the output. Both tested; byte-identical on all five ships.
  **Second review (P2):** within a welded-class group faces were paired only with the group's *first* face, so a
  nearby non-coincident face in front hid the genuine pair behind it (three quads welded to four vertices, one copy
  rewound). Faces now pair by coincidence with any earlier face in their group. Tested; byte-identical on all five ships.
  **(P3)** The twin lines follow the fuse summary in the report instead of displacing it as the Workshop's status line.

- **Vehicle Lab: a Shroud role with its own reduce dial** (user request). The standing rigging — shrouds, stays,
  ratlines — is the densest geometry on a sailing ship and wants a harder cut than the running rigging, and it must
  *not* ride the Sail bone the way Rigging can (it holds the mast up). Same soup-pass reduction as Rigging (no weld;
  dissolve + collapse), a **Shroud reduce (%)** slider in Vertices control, a Show-only filter, and `shroud` /
  `ratline` auto-guessed from part names. Reaches the rig script as a tagged `shroudreduce=@file|percent`, absent
  while the dial is 0, so an older script and a newer Lab still run together. Drilled in rig mode on three identical
  3,178-vertex rope tubes: Rigging at 50 → 46% cut, Shroud at 80 → 62% cut (the soup pass bottoms out at each
  island's minimum topology, as for Rigging), and the two dials never touch each other's parts. The role is
  appended *last* in the enum on purpose: a recipe stores roles as integers.

- **Vehicle Lab: Spin frames goes up to 100** (was 60; user request while rigging paddle wheels). A big slow wheel
  wants a long clip so one turn stays smooth at the slowest slice step. Only the slider was capped — the rig script
  never had an upper limit, and the wave rock already bakes longer clips.

- **Vehicle Lab: the second model scales per axis** (user: "what I meant by scale is Scale X, Scale Y, Scale Z").
  The merge had Offset and Rotation per axis and one uniform Scale — enough to reconcile units, not enough to fit a
  part borrowed from another model: paddle wheels cut from one steamer have to match the new hull's beam and its
  freeboard separately. **Scale (X, Y, Z)** replaces the single number; the same value three times is the old
  behaviour. Old recipes keep their number on all three axes (the legacy key is still read and multiplied in), a
  single-number `merge2=` argument still means uniform, and a zero or negative component counts as 1 at the Lab,
  in the recipe and again at the script boundary — zero flattens the model, a negative one mirrors it inside out.

  **Making it per axis exposed a placement that was only ever exact by luck.** The transform went onto the
  import's top-level objects, and a Blender object cannot hold a shear — harmless while the scale was uniform, which
  commutes with any rotation. Per axis it does not: a 4 × 1 box under a root rotated 30° inside its file, scaled
  (2, 1, 1), measured **6.82 × 4.93** where **7.93 × 2.87** was asked. (A 90° root, the Sketchfab shape, happened to
  be exact — the axes only permute — which is why the first drill passed.) Each `B_` mesh's target matrix is now
  taken as a full 4×4 and **baked into its vertices**, where a shear is just numbers; the rig path applied
  transforms later anyway. Checked against master on six uniform cases: four byte-identical, one differing only in
  `-0.0000`, and one — a **mirrored and rotated** root — where master was the one off (it missed an independently
  computed ground truth by up to 0.09; the new path matches it to the digit). The mirrored case needs its faces
  re-flipped after the bake, and that line is fault-injected: without it a closed cube's signed volume reads −8.
  **Review, P2:** baking into the vertices moves the vertices only — `Mesh.transform()` leaves shape keys where
  they were unless told, and a mesh with shape keys is *displayed* from its keys, so a glTF morph target (a rigged
  Sketchfab download often carries one) snapped straight back to its file position, uniform recipes included. A cube
  at x=27 landed at the origin. `shape_keys=True`, and a new manual drill (`tools/drill-merge2.py`) that generates
  its fixtures in Blender and asserts all three placements above; it fails on exactly that line when reverted.
- **Model Fuser: a bridge face no longer takes a reversed patch's colour** (user: "still see-through from the front",
  SMS Wespe, after the deck fix). The consistency pass colours every face of a sheet by the first path that reaches
  it. On the Wespe's hull that path ran through a 253-face patch wound backwards, and a riser at the platform step —
  wound consistently with the patch *and* with the correct majority, a bridge — inherited the patch's colour; its two
  majority edges became the sheet's only unsatisfied edges, and the majority flip turned a correct face over. A face's
  colour is now the one most of its own edges support: while any face has more unsatisfied edges than satisfied,
  recolour it (each step lowers the sheet's unsatisfied count, so it terminates). Measured per face in six directions,
  on the committed deck fix as baseline: the Wespe's one visible bridge face turned solid and 40 invisible faces
  recoloured; the frigate two invisible faces; Romanic, Teutonic and paddle steamer untouched. The report's
  `unsatisfied after` now says how many faces were recoloured and how many edges are left. **Self-review:** the repair
  now runs only on sheets the walk has already accepted as orientable — judged on the walk's own count, never on the
  repaired one, so a genuinely non-orientable sheet (a propeller blade) can never be argued under the 5 % threshold
  and then majority-flipped. Byte-identical on all five ships; the Möbius-band test now also asserts nothing was
  recoloured. Applying the lap exemption to the walk's cycle-closing edges was tried at the same time and *rejected
  by measurement*: 35 faces moved on the Romanic and one turned see-through, because that count decides
  orientability and was tuned on the Romanic's three-face rims. Three pure-kernel tests: the bridge case, that a
  consistent sheet is left alone, and that the count only ever falls and no face ends outvoted by its own edges.
  **Review, P2:** the repair ran at most 16 rounds, and a correction that has to travel *against* the face order
  costs one round per step — a 565-face sheet was left with six unsatisfied edges and a face still outvoted, and the
  winding pass used the unfinished repair. It now runs until nothing changes; since every round that changes
  anything lowers the count, one round per edge is a bound that cannot bind. A 41-face backwards cascade pins it:
  cut short at 16 rounds, finished without the cap. Byte-identical on all five ships.

- **Model Fuser: a deck with a raised edge is no longer turned over** (user: "a fusion issue causing transparent deck",
  SMS Wespe). The gun platform came out of the fuse see-through from above — 242 of the 251 see-through cells on the
  whole fused deck traced to that one 281-face sheet. Bulwark and coaming faces make a deck sheet a shallow *tray*,
  and a tray seen from above is the same surface as an open box wound inside out: its floor faces its own centroid,
  so the signed volume reads confidently negative and the rule turned it whole. The deck exemption written for
  exactly this sheet never got a say, because the volume rule ran first — and the rim drags the sheet's levelness
  under the 0.8 gate besides (0.57 here). What separates a rimmed deck from an inside-out hull is height: a hull lies
  at the model's floor, below the belly line by construction. So above the belly, facing up on balance is enough,
  and a deck by either reading is exempt from a *negative* volume verdict — only that one. A confident positive
  volume still settles a deck as kept ahead of the twin rule (the Romanic's seven decks reading `+1.00` were turned
  over by a twin majority the moment the volume stopped protecting them, in the first cut), and the twin rule still
  turns a double-skinned slab's underside. Three tests: the tray above the belly is kept, the same tray at the floor
  is still an inside-out hull and is turned, and the slab's underside still turns. Measured by ray-casting every
  fused ship in the model folder from above and below: the Wespe 397 → 138 see-through cells (the rest is
  superstructure the source already had), the Confederate frigate, Romanic, Teutonic and paddle steamer unchanged.
  The diagnosis went wrong twice on the way — a mis-joined face map blamed the twin rule, and the first fix let the
  twin rule at correct decks — which is why every sheet's report line now carries `level` and `at y`.
  **Review, P2:** the deck's height was the whole sheet's mean, which a rim lifts — so an inward-wound *shallow*
  hull with a low rim averaged to just above the model's floor and kept its plating pointing into the ship. The
  height that matters is the *floor's*: the faces that actually point up, which for a hull sit at the floor and can
  never clear it. Its test was red on the previous cut.
  **And its lowest vertex, not its mean** (review, second P2): a V-bottom's panels slope up from the keel, so
  their mean height clears the floor while they are the hull bottom all the same. What a hull's floor does that a
  deck's never does is reach the model's floor. Red on the previous cut too.

- **A failed district re-bake no longer destroys the previous building.** The unit paths have had E5 rollback since
  it was built; the district path never got it, and its steps are destructive by design — `BakeFxMesh` deletes
  `_DistrictMesh` and `_FxMesh` before re-creating them, so `CreateAsset` cannot keep a stale serialized ref, and
  the scoped selector does the same for `_Element` and `CityMapSelector_<name>`. A compose that threw, a part with
  no model file, a missing atlas: any of them left the previous building **gone** while `haf_districts.json` still
  pointed at its guids. A district bake is now one transaction: either the new district is fully in place **and**
  registered, or every asset and the registry are exactly as they were.

  **The rollback covers more than the district's own four assets,** which the first cut of this fix got wrong and a
  review caught. Step 1 of a district bake runs the *unit* baker, which sweeps and re-mints the shared outputs for
  the same `resourceName` — the atlases among them — and discards its own backup the moment it succeeds. But a
  district entry references those atlases **by guid** (`atlasGuid`, `normalAtlasGuid`, `roughAtlasGuid`, read at
  runtime by the scoped path), and delete-then-recreate mints new ones. So a base bake that succeeded followed by a
  district step that failed put the previous *geometry* back while leaving the registry's atlas guids pointing at
  assets that no longer existed: the old building, untextured. The backup is therefore taken **before** the base
  bake and covers the union. The registry write is inside the transaction for the same reason — the entry naming
  the new guids is precisely what failed to save, so keeping the new assets would strand the old entry.

  **The window's form rolls back with the files.** Restoring the assets was only half of it: the bake writes its
  results back onto the open entry (`fxMeshGuid`, the three atlas guids, `selectorGuid`, `posOffsetBaked`) and
  nothing reloaded it afterwards, so a rollback left the Factory holding guids for assets it had just deleted. One
  click of **Save settings** would then write those dead guids over the perfectly good restored district, because
  `Upsert` is a wholesale replace rather than a merge. (Its comment claimed otherwise, and that wrong comment is
  now corrected too.) `DoBake` snapshots the whole entry before baking and puts it back on any rollback — a whole
  object rather than a list of "the fields the bake writes", since such a list is exactly what `check_handlists.sh`
  exists to police and would need extending every time a baked field is added.

  **The four names are NOT added to `OutputSuffixes`,** although that array is described as the rollback whitelist.
  It also drives `SweepAllOutputs`, which *deletes*, and which both unit bake paths and the Factory's Remove call —
  and a unit and a district may legitimately share a `resourceName`, which the sweep already warns about. Folding
  them in would make baking or removing a *unit* destroy a same-named *district's* assets: a worse bug than the one
  being fixed. `CityMapSelector_<name>` settles it anyway, being a prefix that a `name + suffix` array cannot
  express. The district list and the union are pure kernels (`BakerRules.DistrictOutputBasenames` /
  `DistrictBakeBasenames`) with seven tests. One reads `OutputSuffixes` **out of the source file** and fails if the
  two lists ever overlap; another pins that the rollback set contains the three atlases the entry names by guid.
  Both were fault-injected — planting `_FxMesh.asset` in the unit array, and reverting the union to the first cut's
  district-only scope — and each turned red.

- **Vehicle Lab: markings survive a Fuser rename.** The Fuser names a fused node after the group's first member, so
  changing a group's membership renames it and a role or placement kept by exact name was lost on the next Probe
  (user: a Z offset on group Y "got wiped after I made some changes to the group in the Model Fuser"). A re-Probe now
  carries both over to the one fresh row with the same `Fused_<group>_` prefix and names the move in the status.

- **Vehicle Lab: per-part Offset and Scale** (user: "address the floating objects … also they are weirdly
  intersecting each other"). Before building it, the pipeline was measured end to end on the steam frigate — the
  Cutter keeps 962/962 parts in place, the Fuser 20/20 groups, the probe 20/20 — so a floating or intersecting prop
  is authored that way in the source (its original file has 54 parts with nothing under their footprint), and the
  correction belongs per part, by hand, not as another pipeline fix. Click a row and a Placement box offers Offset,
  Scale (about the part's own centre) and Reset; placed rows carry a ⇄ tag. The values ride the recipe like roles,
  survive a re-Probe by part name, and reach `vehicle_rig.py` through a tagged `parttx=@file` line list whose format
  is a tested pure kernel (`VehicleLabRules.PartPlacementLine`, split from the right so a `|` in a name survives).
  Applied after the split and before straightening in BOTH probe and rig modes, so the preview shows exactly what
  Generate bakes, and the log prints each part's centre and size before and after.
- **Vehicle Lab preview zooms in twice as far** (floor 0.2 → 0.1 on the scroll-wheel zoom; user request while placing a
  floating prop against its deck). The near plane and the radius floor leave room, so nothing clips at the new limit.

- **`Tools~/placement_shift.py` — the one-time re-dial after the placement change.** An animated entry dialed to
  compensate for the old placement over-corrects once the bake centres the model itself, and nothing moves until
  that entry is re-baked, so the migration is per-entry and easy to lose track of. Point the script at a `pack.json`
  and it measures every animated entry exactly as `rig_anim.py` does — junk cull, world box, the registry rotation,
  `size/longest` into game units — and prints the Position offset each one needs to look as it does today
  (`new = old + move`, less the grounding lift where the entry was not already auto-grounded). The sign is
  self-checking: a dial that was pure compensation lands on ~0, and on the shipped pack four independently dialed
  entries collapse at once (GatlingGuns −3.70 + 3.34 = −0.36, AntiTankIFV +0.50 − 0.497 = +0.003, StealthHelicopter
  and TOW-Infantry likewise). It also warns that an entry you have already re-baked is done and must not be moved
  twice — the one thing the measurement cannot tell you.

- **An animated bake now lands where a static bake lands** (user: "switching between static and animated should give
  the same result in both facing and offset"). Facing was unified on 2026-09-12; placement never was. The static path
  centres the model's box on the origin and drops its lowest point to it; the animated path did neither — the opt-in
  *Auto-ground* toggle did the vertical half and nothing did the horizontal one — so an animated bake sat wherever the
  artist happened to leave the model inside its file. Measured on the steam frigate: baked animated, its box sat
  **0.97 × 1.84 game units** off the pawn at size 5; now it sits at **0.0000 × 0.0000**, keel on the ground, with the
  rig, the skin and the clip untouched (posed box drift 0.000 cm). Both paths read the same box — the frigate's file
  gives centre (22.794, 12.024) and lowest −5.237, exactly the numbers the bake used.

  **The Auto-ground toggle is retired**, because there is nothing left to tick: a flyer is grounded exactly as the
  static path has always grounded one, and its flying height is the Position offset Z dial, the same dial on both
  paths. The registry field stays so older `pack.json` files still round-trip.

  **One-time cost, as with the 2026-09-12 rotation unification:** an animated entry dialed to compensate for the old
  placement now over-corrects, because the bake removed what the dial was cancelling — the shipped Gatling guns carry
  `y = −3.70` against a measured 3.34-unit miscentring. Re-check the horizontal Position dial of each animated entry
  after its first re-bake; most should end up near zero.

  **And a guard**: grounding is unconditional now, so the sky-lift trap (referencing a clip that holds a *struck*
  pose — a yard swung under the hull — grounds the model on that part) applies to every model, not just auto-grounded
  ones. The bake now says so in the log when it lifts a model by more than a quarter of its own height, and names the
  fix: reference the deployed frame, `Furl[0..0]`.

- **The Model Splitter is now the Model Cutter** (user: "we are mainly cutting away bad or insignificant parts and only
  on occasion split an object apart"). Menu, title and text follow the name; the window's own class keeps its old name
  so a saved Unity layout still finds it and nobody has to reopen the window.

- **The Multi-fragment split now works on ANIMATED bakes** (user: "for unknown reason the Multi-fragment split option
  no longer works" — on the animated path it never did). The engine draws at most 16,320 quads per fragment and the
  overflow silently does not render; the split has cured that for static bakes since 0.5.7, but `SplitForQuadCeiling`
  had exactly one call site, in the static builder, so on a rigged model the checkbox did nothing and the steam
  frigate's 40,891 quads lost their masts in-game. Most of the machinery was already general: the splitter carries
  bone weights and bindposes, so a chunk skins against the same skeleton and plays the same clips, and the plugin's
  chunk injection discovers chunks from the collection by name and has never cared which path baked them. What the
  animated path needed was a prefab of its own — the imported FBX is an asset, so the extra renderers go on a copy,
  saved as `<name>_Split.prefab`, which the skeleton is then baked from. The body mesh is renamed `<name>_ModelMesh`
  because that exact tail is what the runtime looks for when it retargets the body onto the donor's mesh name;
  without it, with chunks present, that search falls through to index 0 and can land on a chunk. As on the static
  path, the split makes a promise and the bake now verifies it: a chunk that still measures over the ceiling fails
  the bake instead of shipping geometry that will not draw.

- **A failed re-bake no longer loses the split prefab** (PR #71 review, P2). The animated split writes
  `<name>_Split.prefab` and the baked Skeleton *references* it, but it was written under `FactorySource` — which the
  E5 rollback does not cover — and deleted before the fallible split and skeleton steps. So a failed re-bake restored
  the previous skeleton with its source prefab gone, and re-creating that prefab later gives it a new GUID the
  restored skeleton cannot resolve, all while the rollback reported success. It now lives in `Resources` and is on the
  backup whitelist, so it is carried with its `.meta` and its GUID survives — the same arrangement that has always
  protected the static path's `_Model.prefab`. A structural check in the bake feature tests fails if it ever moves
  back out or drops off the list.

- **Splitting costs vertices, and the pool it spends is shared** (documented after it bit: units and districts all
  stopped drawing). Every chunk duplicates the vertices along its seam, by as much as the cut decides: the steam
  frigate measured 99,676 to 125,369 (**+26 %**) split static, but 99,676 to 100,648 (**+1 %**) split animated — read
  the `BAKED MESH` lines, don't carry one path's figure to the other. They live in the pawn vertex buffer,
  1,000,000 vanilla. When that buffer fills the game stops
  uploading meshes entirely, so units **and** districts vanish at once with no error anywhere. The two ceilings pull
  against each other: reducing triangles pays both, splitting pays one by spending the other. F8 reports the fill and
  `BufferOverrides = MeshWithSkeleton:verts=+N` raises the pool (~48 MB VRAM per million). Now stated in the
  checkbox's own tooltip, the Factory manual, the quickstart and Vertex-Budget.

- **Model Cutter / Fuser: every row shows the part's size**, the same figure the Vehicle Lab prints, from the box the
  analyzer already reads (user: "it would really help if this list also included the dimensions" — while hunting a flat
  panel by eye through 900 rows).
- **Fuse: the run's mirrored verdict reaches the groups that cannot see it.** How a file stores its mirrored parts is a
  property of the file, but the evidence — a mirrored part welded to a plain one — lives wherever it happens to live.
  On the frigate, group A has five such parts and the deck group none, so the deck kept the glTF reversal and half of
  it rendered see-through. The fuse now pools every group's evidence across the run and re-plans the groups that had
  none of their own; a group whose own parts disagree keeps its own counsel (the Romanic's group H judged 1 against 2,
  and forcing the file's verdict on it cost 12.5 % of its beam view). A single-group fuse still decides for itself.
- **Fuse: a deck below the hull's belly line is no longer turned inside-out.** The frigate's gun deck came out of the
  fuse see-through from above: 94 % of the group's struck surface back-facing, against 0.1 % for the same parts
  unfused (user: "there is still an issue with the deck, in particular Object_1002"). Where an island's volume and
  twin evidence say nothing, the fuse falls back to asking whether the surface points away from the hull's belly
  line. That line is taken a quarter of the way up the model, and a sailing ship's rig owns most of its height and
  area, so the line landed at 2.59 while the deck's three islands lay at 0.61, 2.06 and 2.53, every face pointing up.
  They scored -0.67 and were reversed whole. **A level sheet above the hull's floor that ALREADY faces up is not asked
  that question**: it is a deck and needs no correction. The rule is one-sided on purpose — turning every level sheet up
  was tried first and draped the frigate's two zero-thickness plates (authored facing down, to be seen from below) over
  its boat deck as a blank sheet, and keeping every level sheet as authored was tried next and left genuinely
  interior-facing sheets uncorrected, which four of this file's own tests pin down. Confident volume and twin evidence
  still decide first, and everything else is judged exactly as before. Measured: the frigate's deck group 94 % -> 0.0 % back-facing
  from above, its group T 4.9 % -> 2.3 %, every other group of that ship unchanged; the Teutonic's hull and all
  eleven Romanic groups byte-identical. Three tests (a deck kept, a deck authored upside down turned up, bottom
  plating left facing down); the first two fail without the rule.

- **Model Fuser: "Check mirrored parts", for files that store their mirrored parts already facing outward.** glTF
  says a mirrored part (a negative-scale node, one side of a symmetric hull) renders with its winding reversed, and
  the fuse applies that, which is what the Teutonic needed. The Confederate frigate's file stores its mirrored hull
  half already facing outward, so the reversal turned that whole side inward: 94.8 % of the fused hull rendered
  back-facing from that side, 0.1 % for the same parts unfused. Welded to the correct half, the two cancelled every
  direction signal and the fuse left the island as it stood. Ticked, the fuse compares each mirrored part with the
  plain parts it is welded to (a plain part's winding is never in doubt) and undoes the reversal only when the group
  gives a clear verdict: at least three mirrored parts judged and nine in ten agreeing. Parts with no plain neighbour
  follow that verdict; a part whose own seams disagree keeps the reversal; mixed evidence changes nothing. **Off by
  default** (user: "make it an option"), and the fuse warns when a group would need it. Measured with the real fuse
  on the real files: the frigate's hull 94.8 % -> 0.0 %; the Romanic's hull 108 -> 8 back-facing cells from the
  beam and its deck 161 -> 29 from above, which turn out to be the same bug; the Teutonic hull and eight other
  Romanic groups byte-identical; the Romanic's group H, whose judged parts disagreed 1 to 2 and got worse when the
  one was acted on, now left untouched. Four tests: a pre-flipped file fixed only with the option, a standard file
  byte-identical, mixed evidence unchanged, and a lone mirrored part following the file's convention (the failure
  reproduced with the option off). A lap strip lying on its plate walks their shared edge the same way on purpose; the
  check applies the consistency pass's own lap rule, so mirrored lap strips are never mistaken for inside-out (review
  of PR #67: three of them had drawn a unanimous verdict and 18 correct faces were turned inward).

- **Fuse: one stray edge, stray geometry, and double-skinned solids** (the SS Romanic). Its 41,799-face hull reached
  1 unsatisfied edge of 92 same-way in 59,000 and the "0 or nothing" orientability rule refused it: the parity pass
  must now resolve 95 % of the same-way edges (a propeller blade at 138 left of 32 is still refused) — with that the
  majority rule turned 19,923 faces (a single skin with half its regions wound the other way) and the hull renders
  complete. Its 144 anchor-chain links parked 3 km down the length axis and 190 m up had put the belly at 46 m on a
  ship whose deck is at 11: the frame drops samples farther than 4x the median distance from the model's median
  centre. And a third direction rule for thin solids built as two skins with opposite normals, where the volume and
  score rules cancel: material lies BEHIND an outward face — an island with a twin on at least half its faces is
  decided by the majority of twin-in-front vs behind, measured for every island before any flip — as a TIE-BREAKER
  only: from inside a gap, air between two solids looks exactly like a skin, so a confident volume verdict (a closed
  island, or an open one past the agreement and thickness gates) always wins. The frame is area-weighted: face
  samples weighted by their area, so a coarse hull outweighs a dense cabin and a chain of tiny links weighs nothing
  however many vertices it carries — sampled at each triangle's three corners, a third of its area each, so a big
  triangle's area lies across its whole extent. Twin evidence may veto a volume reversal (a cavity shell's twins lie
  behind it on at least 90 % of its faces, all from ONE other island whose box contains it — enclosed, as neighbouring
  solids never are) but never cause one against a confident volume. Ten tests.
- **Model Cutter / Fuser: a split fragment's preview carries only its own vertices.** A split writes its fragments as
  new *index* accessors over the parent's untouched position buffer, so a fragment addresses a handful of vertices
  inside a buffer holding the whole original part. The preview copied the buffer wholesale: on a real Khalandion split
  it held 5,202,111 vertices to draw 393,646 (13x), one 8-vertex fragment carrying 65,532 — and because Unity sizes a
  mesh with `RecalculateBounds` over every vertex it holds, clicking a fragment's row framed the whole parent instead
  of zooming to the part. Each primitive is now compacted to the vertices it references, indices remapped; the same
  file now holds exactly the 393,646 it draws. The 1 GB estimate counted the shared buffers too and is corrected the
  same way. Found in review of PR 66.
- **Model Cutter / Fuser: "Hide parts over (size)"** — the mirror of the existing lower bound, so the two bracket a
  size band, and alone it leaves nothing but the small clutter in the list, ready for the Delete key. Its travel is
  **logarithmic**: part sizes span four decades on a split model (the Romanic's 1,796 parts run 0.017 to 173), where a
  linear slider spends 99 % of its length doing nothing and crosses "219 parts shown" to "1,361 shown" inside one
  pixel. The number box beside it takes an exact threshold. At rest it sits a hair above the largest part, so the
  biggest row can never round its way into hiding.
- **Model Cutter / Fuser: an "Un-mirror" checkbox above the preview.** glTF is right-handed and Unity left-handed, so
  the preview showed the model mirrored — screen-left was the file's starboard, a trap in a window where picking a side
  is half the work. The box negates X and flips every triangle to compensate, measured to leave the surface exactly as
  solid (the Romanic split: 1.0 % of struck cells render back-facing either way; negating without the flip inverts the
  whole ship). Off by default, remembered per window, and it flips the built meshes in place rather than re-reading the
  file. The part list, the sliders, Find the mirror and every output always worked in file coordinates and are
  unaffected either way.
- **Model Cutter / Fuser: a file probed into the window starts fully visible.** The list filters kept their values
  across files and were only clamped into the new model's span, so four sliders left at the ends on a metre-scale ship
  arrived at the ends of a centimetre-scale one and hid all 113 parts ("why don't I see any parts?"). The first Probe of a
  file now resets every filter (sliders, Show only, the whole-parts toggle); a re-Probe or a slider move on the same file
  keeps them. A **Show all** button next to the toggle does the same by hand.
- **Model Cutter / Fuser: Probe is three times faster on a big file.** A 214 MB ship (113 parts, 2.6 M triangles)
  took 86 s to probe. Two causes, both fixed. The island analysis read every index and every position through the
  accessor's JSON again — string-keyed lookups, a boxed int and a fresh array per element — 30 s; the reader now
  resolves each accessor's layout once (same checks, same messages, same bytes: the rows of the real file are
  identical to master's) and reads elements straight from the buffer: 6 s. The preview went through Blender (an FBX
  export with the Vehicle Lab's visibility rays and inside-out verdicts these windows never read, 40 s) and a Unity
  FBX import (8 s); **the preview is now built straight from the GLB in C#, one object per node** — no Blender, no
  FBX, a few seconds — and that also fixes a real bug: the preview matched rows to renderers by NAME, so a file that
  names all 113 of its nodes "Material2" (the Salegs Revenge) lit the whole ship for any row. Rows and preview objects
  now meet on the node index; the flat-parts filter measures per node too. Same coordinates and winding as the cut
  preview, a submesh per primitive tinted with its material's base colour. Every GLB reader in the toolkit (split,
  cut, fuse, extract) shares the faster accessor; the BIN prefix copy also stopped enumerating 200 MB byte by byte
  through LINQ.
- **Bake: a point-UV material packs as the colour it samples.** The Romanic's deck is painted with a 512×1024
  plank texture whose every face carries the same single UV — the texture used as a colour picker, one tan
  texel. Packed as a texture, that point folded onto the bottom-left edge of its atlas cell, where the bilinear
  tap blends the neighbouring cell in and every coarser mip averages the whole plank image: the deck read as the
  image's dark-brown mean (0.61, 0.52, 0.36) instead of the tan texel (0.77, 0.68, 0.52) the web preview shows,
  and the brightness/saturation dials could not bring it back. Both atlas paths now detect a material whose whole
  UV span fits inside one texel of its own texture (`BakerRules.PointUv`), replace its albedo with an 8 px swatch
  of that texel (wrapped, as the source viewer sampled it) and pin its vertices to the cell centre like any
  flat-colour material. Tiled materials and real textures are untouched; the Generate log names each one as
  "point-UV material '…': every UV at (u, v) — one texel of a W×H texture, packed as the flat colour (r, g, b)".
- **Vehicle Lab: Default reduce actually runs.** Its tagged argument was parsed before the script defined its
  name-list reader, so the rig logged a warning and silently skipped the tier: a 208,000-triangle rig failed the
  bake while Verify had projected 156,000 (user: "I clearly have a model with less vertices yet the same error").
  Parsed after the reader now, and a malformed tag is a hard error like the other tags — never a silent skip of a
  reduce dial.
- **Vehicle Lab reduction welds the seams first — no more cracks in a reduced hull.** A GLB carries a vertex per
  UV seam and per hard edge, and the rig's importer keeps them apart, so a fused hull reached the collapse as a
  triangle soup: 68,000 of its 73,000 vertices on a "boundary", every seam's two sides moved on their own, and the
  hull came out cracked along every plate (small fittings, each triangle collapsing alone, were ground to slivers).
  Every tier but Rigging now welds coincident vertices (1e-5 of the part's size; double skins stay apart), marks
  edges over 40° sharp so hard edges survive, and collapses to a dial that counts welded vertices. **The weld stays
  within a material:** a ripped hull paints its plating, stripe and portholes as per-face materials, and the first
  cut of this welded across them — the collapse then slid vertices from a black plate into the gold stripe for
  free (a flat surface, no quadric error) and the user's hull came out smeared ("the hull texture is wrong"). A
  material border left as a mesh boundary keeps the decimate's boundary quadric and stays on its line: the Romanic
  hull at 65 % renders identical to the source (portholes, stripe, plating), 25,300 triangles either way, beam
  holes 109 vs 108 unreduced. Measured on
  the Romanic's hull at 50 %: the old pass added holes (from the beam, 0.3 m cells: 9 → 50 starboard, 108 → 99
  port, and visible cracks); the welded pass adds none and reads smooth; the Teutonic's hull the same (255 → 305
  became 255 → 255). Ventilator cowls that reduced to dust keep their shape at the same triangle count. Rigging
  keeps the raw-mesh dissolve + collapse: welded rope segments bottom out at each island's minimum topology,
  where the soup collapse thins ropes to the lines the tier is for. The log line reads "welded from N raw".
- **Fuse: the twin reach is 0.5 % of the length (was 1 %) — the Romanic's bridge deck.** A 39-face roof region on
  each side, facing up and correct as authored, welded into a deckhouse sheet and found 74 "twins in front": the
  deckhouse's undersides a metre and more above — neighbours, not a skin — and the twin rule turned the roof over
  (34 m² transparent from above) while its own inside-out score read +0.55. Measured on the ship, every genuine double
  skin has its twin within a third of the old reach (hull skins 0.03–0.34, deckhouse skins 0.05–0.13, the fixture
  0.20); the roof's neighbours sat at 0.72. Half the reach keeps every skin and loses every neighbour. Holes from
  above, ray-cast over the whole ship: 339 cells → 126, group D 230 → 17; the Teutonic's fused hull 70 → 49, its
  per-group numbers unchanged. Each sheet's report line now names its parts ("— parts: Object_6 ×37, …") and how far
  and how straight its twins lie ("at 0.72 of reach, 0.95 straight"), the two numbers that found this.
- **Vehicle Lab: "Default reduce (%)", and Detail now reads before Preserve.** The catch-all tier — every part still
  marked Default, nothing chosen for it — cut by one dial at Generate exactly as Body parts are, so a model whose
  thousand small fittings are all undecided slims without marking each one. It joins the tier summary, the Verify
  projection and the recipe; the rig script takes it as a tagged argument (`defaultreduce=@<file>|<pct>`), so an
  older script and a newer Lab still run together. Preserve's dial moved below Detail's: the exception reads last.
- **Mark a part for deletion — Delete key or the row popup, in both windows.** The part loses its mesh in the
  output (its transform and children stay; the mesh data is left in the file as an orphan the bake never reads), applied
  by Split, Plane cut and Fuse alike after their own work. The Splitter's row popup is "–  / Split / Delete" (a whole part
  offers no Split), the Fuser's letter popup ends with "✕ Delete"; Insert marks the highlighted row for split, Delete
  toggles deletion, – / 0 / Backspace clear every mark. A deleted part is neither split nor fused. "Show only" lists
    "Marked for deletion". The checks and the deletion marks persist in `<source>.marks.txt` beside the fuse sidecar
  (S = split, X = delete): written by **Save marks** in the Splitter, by Save groups in the Fuser, and by every Split,
  Plane cut and Fuse; read at the first Probe of a file, and by Load marks / Load groups. Both windows share it.
- **The Model Workshop is two windows: Model Cutter and Model Fuser** (user: "too many responsibilities, which makes
  it cluttered — one screen for cutting and one for merging"). One implementation; both share the file pickers, the
  probe, the filtered part list, the preview, the mirror finder and the keyboard sweep. The Splitter shows the Split
  checkboxes, "Check all splittable", the plane cut and Split (output `_split` / `_cut`); the Fuser the ⊕ letters,
  the A–Z keys, the weld slider, Save/Load groups and Fuse (output `_fused`). "Show only" lists each window's own
  kinds. The one-step Generate (fuse AND split) went with the split: chain the outputs — the ⊕ letters travel with a
  cut or split output, and a fused output's sidecar names each shell under its group's letter (an unfused group keeps
  its parts' lines), so either order works (the Splitter re-reads the sidecar on every Probe; the Fuser keeps its
  edits and reloads through Load groups). A saved editor layout that held
  the old Model Workshop drops that window once — the class is abstract now. Each window is its own file
  (`ModelSplitterWindow.cs`, `ModelFuserWindow.cs`): Unity binds a docked window's saved layout entry to the script
  whose FILE NAME matches the class, so a window class nested in another file vanishes on the next restart.
- **Generate: every group fused in parallel, and the big ones 5x faster.** Nineteen groups took 3½ minutes chained.
  Planning a group (gather, weld, islands, sheets, direction) reads only the source, so every group now plans at once
  on the thread pool and the meshes are appended in letter order into one output — the same bytes chaining gave,
  in the time of the longest group. Two hot spots went with it: the edge tables hashed packed pair keys by
  `a ^ b` (adjacent vertex classes collide, a chain walk per lookup — 11 s on a 99,000-face group), and the twin
  search tested thousands of candidates per face where a centroid-distance reject skips nearly all of them (44 s → 9 s).
  The report carries a `timing:` line per group.
- **Fuse: orientation by SHEET, not by island** (the SS Romanic's group D: hull shell + decks + bulwarks). Winding
  parity propagates across two-face edges only; an edge shared by three faces (a deck meeting the hull side mid-plate,
  a lap strip on plating) is a junction no two faces own. An island joined through such junctions holds several
  parity-connected sheets whose winding relative to each other was whatever the seeds assigned — then ONE majority flip
  and ONE direction verdict for the whole island fell on either side of a coin: the starboard deck rendered
  transparent with 12 parts in the group and solid with 14. Each sheet is now made consistent by its own majority,
  tested for orientability on its own edges, and judged for direction on its own volume, twins and score; a sheet's
  edges at a junction are boundary, so a deck cut off at the hull side is open, never a "closed shell". A manifold
  island is one sheet — the Romanic's hull group and the Teutonic's hull, boats and decks read the same as before.
  Pairing the two faces that continue each other at a junction was tried and rejected: it closed odd cycles inside
  the Romanic's hull shell (0 → 3 non-orientable sheets).
- **Fuse: authored normals take the sign of the final winding.** The Romanic's whole port side ships normals pointing
  UP over a winding that renders DOWN (a mirrored instance). The direction pass turned the deck up, and the old rule
  — negate the normal when every face flipped — then pointed the normals down: the deck was visible from above at
  last, and lit from below. The artist's smoothing is kept; its sign follows the sum of the incident faces' geometric
  normals. The Teutonic's masts (group G) had rendered dark for the same reason.
- **Fuse report: where and what.** A sheet the parity pass refuses now says where it fails ("… unsatisfied after at
  Object_4~Object_4 (2-face edge) ×52"), and every fuse lists "rewound by part: Object_4 1,566/11,955; …" — the first
  question after "why does my port side still render inside out" is which part the pass left alone.
- **Model Workshop: "Only flat parts (≥ % level)"** — the Vehicle Lab's deck finder, measured on the Blender preview
  the Workshop already builds: slide it up to ~60 and only the walking decks, platforms and hatch tops remain, so the
  deck plate a fuse group is still missing shows up in a list of a dozen rows instead of 1,900. Parts the preview
  cannot measure stay visible; the visibility filter stays in the Lab (it needs the Lab's escape-ray probe).
- **Model Workshop: "Find the mirror of …"** — one button under the part list finds the highlighted part's twin on
  the other side of the centreline: the part whose world box is this one's reflected (every bound within 3 % of the
  part's size), triangle counts ignored because the two sides are often remodelled rather than instanced (the SS
  Romanic's Object_6 has 1,262 triangles, its port twin Object_1774 1,274). The twin is highlighted and scrolled into
  view, so a letter key marks it next; a part on the centreline reports itself as its own mirror. The centreline is
  voted by the pairs themselves — the cluster of midpoints between parts of the same box that mirrors the most distinct
  parts — so a stray has no vote and a cluster of identical strays counts each of them once (the median was the first
  rule; a pair at ±5 with a keel and one stray fitting put it at 2.5).
- **Model Workshop: the highlight follows the sweep.** With "Show only" set to one fuse group, changing the highlighted
  row's letter (key or dropdown) took it out of the list and the next ↓ started over at the first row. The highlight
  now moves to the row after it (before it at the end of the list), as the Vehicle Lab's marking sweep does — the same
  for the Split checkbox under "Checked for Split" and for the group filters.
- **Vehicle Lab: "Mark all shown as …"** — one role for every part the filters currently show. The SS Romanic
  carries 144 stray copies of one fitting 3 km down the length axis and 190 m up (an authoring leftover that
  makes the preview frame a speck of a ship); "Hide parts below (height)" isolates them in seconds and one Apply
  marks them Ignore. Undo by filtering the same way and applying Default.

- **Bake Tests: Cancel works anywhere.** The Cancel button existed only on the between-rows bar, and a row is a
  whole section of bakes lasting many minutes ("I have no way to stop it"). Every bar the runner draws is
  cancelable now: a click stops the section between models, the runner between rows, and kills a running Blender
  step within a quarter second. What finished is kept — the report is rewritten after every row and the section's
  body ends with a CANCELLED line naming where it stopped; a killed bake is not counted as a failure of the baker.
  Unity's own "Hold on… Importing assets" modal still covers every bar during a synchronous import and eats the
  clicks — nothing draws over it — so the runner's bar is drawn from the first second of a row and comes back at
  every phase boundary inside the bake (after each import, each save, each Blender step), and a click there stops
  the bake at that boundary rather than at the next model. And a **STOP button in the window itself**: the blocked
  main thread cannot deliver a click to it, so at every poll the runner asks the OS whether the mouse is held down
  over that button (or Esc is held) — hold it a moment and the button reads "Stopping after the current step…".
  Windows editor only; elsewhere the modal bar's Cancel remains. It counts only while Unity owns the foreground
  window, so Esc or a click in another application cannot stop a background run; and a cancel is a distinct
  outcome everywhere — the bake rolls back its outputs like a failure but the runner sees CANCELLED, never a
  failed bake, in every section (smoke, options, control rig, deploy golden, registry conversion) and through every
  subprocess wrapper; the control-rig litmus never reads an unfinished bake as a pass, and the deploy-golden loop keeps
  the results above the cancelled model.

- **Fuse: the inside-out score measures against the MODEL's belly, not the group's.** A group made only of deck
  strips had its own bounding box as its world, its belly line ran through the strips themselves, and a deck facing
  down scored ~0 — undecidable, kept as authored (the Teutonic's starboard deck strips, transparent from above).
  The belly (25th percentile of height) and the side centre now come from sampled vertices of every mesh node in the
  file, fused or not; a deck-only group above the hull is reversed to face up. Test with a hull outside the group.

- **Model Workshop: the ⊕ letters travel with a cut or split output**, and output names chain. A cut and a split keep
  every node, so their output now gets the groupings sidecar too — point Source GLB at it and the letters are back,
  no copying by hand. The proposed output name follows the operation, `_cut` while the cut panel is open, `_split`
  otherwise, and counts up when the source already carries it: cutting `ship_cut.glb` proposes `ship_cut2.glb`.

- Review of the branch: a non-orientable island is now left alone by the direction pass too (it read "6 of 6
  rewound" while saying "kept as authored"); a split or cut output passes each ⊕ letter down to the `_Part_NNN` /
  `_CutA` children it created — and only to those: a child that existed before keeps its own letter or none (the meshless parent resolved to nothing); the fuse report lists EVERY island (the
  status keeps the largest six). Tests for all three.

- **Bake: tiled materials keep their grain.** A SketchUp-style material repeats a small texture 13 to 1,000 times
  across a part (the Teutonic's decks, hull skin, funnels, masts); an atlas cell cannot wrap, and the fold-into-one-
  tile that serves islands parked in a single tile smeared every triangle spanning several — the deck grain read as
  a dense hatch. A material whose UV span exceeds 1.5 tiles on an axis now gets its cell image pre-tiled along that
  axis (as many repeats as authored, capped so each keeps 48 px of the texture's own resolution) and its UVs mapped
  linearly across the cell: continuous, correctly oriented grain at a coarser repeat. Untiled axes and flat swatches
  are untouched; both the static and the animated atlas paths do it, and the console names each tiled material with
  its spans and repeats. Kernel `BakerRules.TileRepeats`, tested.

- **Fuse: an island whose winding cannot be made consistent is left as authored.** The Teutonic's propeller
  blades render right, yet 32 of a blade's 1,287 edges are walked the same way by both faces, and after the parity
  assignment 138 edges are still unsatisfied — the surface has odd cycles (fins, fillets, a twisted rim) and no
  winding satisfies it; the majority rule turned 198 faces per blade and every tip showed jagged holes. Every real
  hull, deck and boat island measured resolves to exactly 0 unsatisfied edges, so the rule is: 0 = fix, anything
  else = keep and say so ("N not orientable by traversal (kept as authored)" in the summary, the edge counts on
  each island's line). Test: a Möbius band of three quads.

- **Model Workshop: a fused part is named `Fused_<letter>_<first part>`** (was `<first part>_Fused`), so the Lab's list
  shows which ⊕ group a shell came from and the fused parts sort together.

- **Model Workshop: one Generate button for Fuse AND Split** — every ⊕ group is fused into one shell, then every
  checked part is exploded into its islands, in one output GLB (chained in memory; a row that is both lettered and
  checked is fused, not split, and the report says so). The fuse report gains a `Split` section.

- **Model Workshop: the Vehicle Lab's list filters** — hide parts under a vertex count or a size, a height band, a
  side band across the beam, and a **Show only** popup (checked for Split, in a fuse group, not in one, more than
  one island, already whole, skipped — or any ONE fuse group, every letter in use is listed). The bands come from each node's world bounding box, read from the file's
  accessor min/max, so nothing slows the Probe. Marks on hidden rows are kept and Fuse/Split act on every marked
  row. The visibility filter stays in the Lab: it needs the Lab's escape-ray probe (the flat filter followed on 2026-09-18).

- **Model Workshop: Fuse writes a report file** beside the output GLB (`<output>.glb.fuse-report.txt`): per group the
  parts, the summary, every island's verdict and every stitched candidate's numbers, one item per line. The status
  box keeps one summary line per group and the report path — 711 parts in six groups had made it a wall of text.

- **Model Workshop: the preview zooms in twice as close** (the scroll-wheel floor went from 0.2 to 0.1 of the
  framing distance — the camera can now sit a fifth of the model's radius from it), so plating, laps and seams
  can be judged up close before choosing what to fuse or cut. And **the window scrolls**: header, part list,
  the 600-px preview and the Split/Fuse controls overflow a short window, and the Fuse row was simply cut off —
  a vertical bar now appears when the content is taller than the window (the preview keeps its wheel zoom).
  And **fuse groups run A–Z** (were A–H): one letter per lifeboat is more than eight on a liner. And **the
  lap-strip warning fires only for laps**: it used to count vertex sharing alone, so a gunwale rail or a boat cover
  attached along its whole edge (100 % shared by construction) was flagged on every boat, nine warnings for three
  boats; a part is a lap only when its faces are parallel to the other part's faces AND their centres sit on them
  (within 1e-3 of the model's length — Object_8's strips sit at 1e-4, the boat covers half a metre off), and one
  warning per fuse names the parts. The console line "stitched parts: …" lists the numbers behind the verdict.
  And **↑/↓ keep the highlighted row in view** past a hundred rows: the list scrolled by an assumed 22 px per
  row, but "already whole" rows draw in the mini font and are shorter, so the estimate drifted and the highlight
  walked out of the visible list; rows are now placed by their measured rectangles.
  And **the `–` key clears the group** like 0 and Backspace — it is what the popup shows for "no group".

- **Model Workshop: FUSE — weld a plated hull into one shell, at the source.** The Teutonic shipped see-through
  with a hole in its side: its hull plating is 861 disconnected islands over four parts, the per-island inside-out
  fix flipped some plates and not others, and any reduction opened gaps because plates share no vertices. Each
  Workshop row now carries a **⊕ fuse-group letter** (popup, or keys A–H on the highlighted row; ↑/↓ move it, 0
  clears), and **Fuse … into one shell each** turns every group into ONE mesh in the output
  GLB, seam vertices welded within a dial (‰ of the model's length; **default 0** = exactly coincident positions),
  the winding made **consistent by majority** across each welded island, and direction judged once where it can
  be — open sheets by the inside-out score, closed shells by their signed volume. Pure C# in
  `GlbDisconnectedParts.FuseNodes`, 10 tests (the inverted plate, the inward deck, the inside-out box, the UV
  seam, materials, the weld distance, parent transforms, collapsed faces, refusals, vertex normals). The rule came
  out of a headless Blender drill on the real hull the same day, and the C# port was then run on the same hull:
  the hole is a **1,613-face plate region glued on the wrong way round along a 26-edge seam** inside a 4,013-face
  island — 99.6 % of edges read consistent, so no per-island or edge test could see it; parity propagation finds
  it, and the two small shells authored inside-out (126 and 76 faces) are reversed whole by their signed volume.
  Three rules were tried and rejected: a blind normal recalc (flipped 40 % of that consistent island — overlapping
  plates are not the manifold solid it assumes), the radial score on closed shells (inner faces cancel outer; it
  reads ~0), and a non-zero weld by default (0.5‰ collapsed 1,564 rivet-sized triangles and, stripped of their
  adjacency, they broke the hull island apart — the plates already touch exactly; a distance is for gapped
  sources only, and the result line reports what collapsed). Two more came from the first real use: **"0" means
  coincident within float rounding, never bit-identical** — parts carry different node transforms, so one seam
  point computed through two matrices differs at the 1e-6 level and the eight hull parts stayed eight islands
  ("still separated"); and **a lap is not an inverted neighbour** — `Object_8` is 671 riveted strips lying ON the
  plates, stitched to them, authored facing the same way, and in manifold terms a face folded back over its
  neighbour must face the other way, so the plain rule turned every strip inward and they rendered as dark
  lines along the strakes; same traversal AND agreeing authored normals now reads as "on the same side on
  purpose" (532 of 656 strips with their plate after the fix). Fixing the source means the Lab, the Factory and the
  static bake all see a whole hull; a Vehicle-Lab-side version was built first and dropped in favour of this one.
  Review of the PR then found three more, all fixed and each with a test: **the signed volume was judged about
  the origin** for any island under 30 % boundary edges — an open surface's signed volume is the cone from the
  origin over it, so it reads where the sheet sits, not which way it faces (a correct 5×5 deck under y=0 came
  back all 50 triangles reversed); it is now judged about the island's own centroid and trusted only where the
  per-face cones agree (|Σv|/Σ|v| > 0.5) and there is real thickness (|volume|/area^1.5 > 0.01 — plating regions
  read 0.04–0.22, a lap strip 0.001, a flat sheet 0), a flat sheet falling to the inside-out score; a "closed
  = no boundary edge" rule was tried first and lost the Teutonic's 3,907-face plating island (21 % boundary,
  a thin solid the radial score cannot see) — its side plating fell from 96 % outward to 78 %, the agreement
  rule keeps it. **Welded vertices kept their own positions** where a UV seam or hard edge made them separate
  output vertices, so two plates a gap apart inside the weld reported one island and still showed the gap;
  every vertex of a welded class now sits at the class centroid. **The Workshop's Fuse button wrote the output
  itself** and only asked the ordinary "overwrite?" — output == source now refuses like every file entry point.
  And a fourth found by the drill on the port side: **a mirrored instance arrived inside-out** — glTF renders a
  negative-determinant node's triangles with the front face reversed, and the Teutonic's port half is the
  starboard meshes under a (0.0254, −0.0254, 0.0254) node; the winding is now swapped at gather, so the port
  hull is judged as it renders (its 9,379-face island is kept at +0.93 agreement, 2 small islands reversed
  instead of 36) and a port piece mixed into a starboard group no longer needs "correcting". Second review
  round, two more with tests: **vertex colours and second UV sets were dropped** (only POSITION / NORMAL /
  TEXCOORD_0 were written) — every other vertex attribute (COLOR_n, TEXCOORD_1.., custom) now rides along, takes
  part in the merge decision (a colour seam keeps its vertices like a UV seam), and a part without the attribute
  gets white / zero; TANGENT alone is dropped with a warning (it follows winding and UVs, both of which this
  pass may change; the importer recomputes it). And **normals went through the plain world matrix** — under a
  non-uniform scale a normal needs the inverse transpose (a (2,1,1) scale put a sloped normal 35° off its
  surface); the Teutonic's nodes are uniform (0.0254) so nothing changed there, but a scaled part now lights right.
  Third round, two more with tests: **one part without UVs stripped TEXCOORD_0 from every part of its material**
  — an unmapped contributor is now padded (0,0) and only a primitive no vertex of which had UVs ships without;
  and **the groupings sidecar restored by name alone**, so two parts called "Panel" with one saved in A both came
  back A — lines now carry `letter|name|node index` (`WorkshopRules.ResolveFuseSidecar`, 5 tests): a line applies
  at its node index, or by name where the name is unique, and a shared name is refused and named in the console.
  Old name-only files keep working where names are unique (the Teutonic's 1,435 mesh nodes have no duplicate).
  Fourth and fifth rounds: the sidecar is now **format v2** — a `#fuse-groups v2` header, then `letter|index|name`
  with the name LAST, so a `|` inside a name is never mistaken for a field (the name-in-the-middle layout could not
  tell `A|Hull|3` for a part `Hull` from one for a part `Hull|3` once a re-export moved `Hull`); the two older
  layouts still read, and where both of their readings fit different parts the line is refused rather than
  guessed; and a **cleared selection can be saved** — Save groups with no letters removes the sidecar,
  and the sidecar is read only when a file is first loaded into the window (a re-Probe or slider move of a file
  whose letters were cleared keeps them cleared; Load groups is the explicit way back).

- **Vehicle Lab: the ⟲ inside-out marks — see the fix's reach before it runs.** Every probed part the
  **Fix inside-out faces** pass would reverse now carries a ⟲ tag in the list (with its island count), and
  the checkbox itself reports the total — whether the fix is on or off. The verdicts come from the SAME
  island scoring Generate uses (average face normal against the radial from the hull's length axis, < −0.25
  = interior-facing), computed at Probe in ~1s and shipped as a new `PART|` field; roles the fix skips
  (Sail/Oar/Flag/Rudder/Preserve) show a struck-through tag instead. Two stated approximations: the probe
  judges against the whole model's axis (Generate re-judges each merged role mesh against its own — identical
  for the dominant Body pool) and in the current orientation — re-Probe after straightening for exact
  verdicts. Old probes show "re-Probe to classify", like the visibility verdicts did.

- **Vehicle Lab: "Only flat parts" filter — the deck finder.** "Which Object is the deck?" on a 1,435-shard
  liner used to be a headless-Blender analysis; now it's a slider next to the height/side filters. It hides
  parts whose surface area is less than the dialed % LEVEL (within 30° of horizontal — the Workshop facing
  cut's tilt), measured on the preview meshes with geometric triangle normals and cached per probe. Slide to
  ~60: walking decks, platforms and hatch tops remain while masts, plating and rigging vanish; bracket with
  the height sliders to isolate one deck level. Parts the preview can't measure always stay visible — a
  filter must never hide what it cannot measure.

- **Vehicle Lab Generate: batched decimate — a 1,435-shard liner's reduce stage drops 67s → ~3s.** The
  morning's chunked dissolve fixed the flat-panel whale; the RMS Teutonic exposed the OTHER one: the reduce
  loop called `bpy.ops.object.modifier_apply` per part, and every `bpy.ops` call is an operator round-trip
  plus a whole-scene depsgraph sync — ~45 ms × 1,435 BODY shards. The loop now just attaches each part's
  DECIMATE modifier (plain API, no sync) and ONE depsgraph evaluation applies them all in a single parallel
  C pass, the evaluated meshes copied back with UVs and materials intact. Same modifier, same ratio —
  drilled on the Teutonic itself: 319.9s → 1.7s for the decimate phase headless (the editor run showed 67s),
  vertex totals identical to within collapse-ordering noise (±1 vert in 344k). Part lookup is a dict now too
  (the 1,435-name linear scan was the second-order cost).

- **District primitive ceiling auto-sizes.** A district mesh draws as at most 255 sub-particles × the layer's
  PrimitivePerParticleCount; `DistrictMeshDensityBoost` raised PPC on HAF's private layer clones, but as a
  static config int — a model needing ×40 with the config at 8 still clipped silently. The plugin now reads
  the injected FxMesh's own triangle count and sizes the boost itself (`ceil(tris / (255 × PPC))`, config as
  the floor; footprint decal layers keep the config-only behavior). Backed by the ceiling investigation that
  read the encode's IL: 8-bit particle count over a 24-bit start index — see District-Visuals for the map of
  all three engine ceilings (units / districts / terrain) and what remains hard in each.

- **Past the 16,320-quad draw ceiling — an over-ceiling static bake can split into multiple draw fragments
  (opt-in per model).**
  The engine draws at most 16,320 quads per FRAGMENT (255 sub-particles × 64 primitives; the stride is compiled
  into the pawn shader, so raising it shreds pawns — the density-boost post-mortem), and the overflow never
  rendered: the Bremen baked 51,072 quads and the game silently clipped two thirds of the ship. With the new
  **Multi-fragment split** checkbox on the Factory entry (default OFF — more fragments are more draw work, so
  going multi-fragment is a conscious per-model choice; off keeps the classic warn-and-clip behavior), a static
  bake over the ceiling BSP-splits the mesh into spatial chunks (`…_ModelMesh`, `…_ModelMesh_B`, …), each under
  the budget, one SkinnedMeshRenderer per chunk in the same prefab — the SDK's Skeleton bake turns each into
  its own mesh entry — and the plugin appends one FragmentEntry per overflow chunk at injection (our collection,
  the body fragment's own output layer and atlas, our root bone), patching the GPU pawn descriptor per
  definition exactly like the proven hand-prop append. Discovery is from the collection itself: a fitting bake
  ships no chunks and nothing changes; chunk letters are spatially stable across re-bakes; the E5 rollback,
  Remove and re-bake sweeps all know the chunk assets. A split bake stays LOUD: because every chunk now says
  "fits", the quad report adds a **multi-fragment budget warning** (console + dialog) naming the total — "N
  quads across K fragments, K.Kx the normal per-unit budget" — so a heavy unit never ships quietly. The console
  `BAKED MESH` line reports every chunk, and
  `[Uni][Multi]` log lines name each appended fragment at load. Headless bake test: a 70,844-tri grid must
  split into fitting chunks with the triangle sum preserved and one skeleton mesh entry per chunk. Animated
  bakes do not split yet (their ceiling remains hard); up to 8 fragments of static budget. Review P1 hardened
  the budget itself: the SDK pairs only triangles SHARING AN EDGE into quads (a Faceted bake pairs nothing —
  quads == tris — and even a welded hull paired at ~0.6 quads/tri, not 0.5), so chunks are sized by an
  SDK-style pairing ESTIMATE rather than tris/2, and after the skeleton bake the SDK's real per-chunk quad
  counts are verified — a chunk still measuring over fails the bake (E5 restores the previous outputs) instead
  of shipping geometry that would silently clip.

- **Model Workshop: Plane cut — split a CONNECTED part in two.** Island splitting is helpless against the
  ocean liner's Object_45: hull and deck are one welded mesh (1 island), one Vehicle Lab row, one role. Select
  a part's row and press **Plane cut**: pick the axis (Y = horizontal deck-off-hull cut in a standard glTF,
  X/Z = vertical) and slide the position — the preview swaps to that part alone, two-colored **from the source
  file's own bytes**, so the yellow triangles ARE what becomes `_CutA` and grey `_CutB` (no Blender round-trip,
  no axis-convention guesswork). The cut is the island splitter's lossless mechanism with a different partition
  rule: WHOLE triangles assigned by centroid side, vertex data byte-identical, only filtered index accessors
  appended, triangle totals verified — nothing is sliced, the boundary follows the existing triangulation
  (invisible once each half takes its own role or reduce dial). Node transforms are honored (the plane lives in
  world space), morph-weight animation retargets to both children, a second node sharing the cut mesh keeps the
  original and is warned about. Chain cuts by pointing Source GLB at the output and re-Probing. A second **cut
  rule — Horizontal surfaces** — partitions by FACE ORIENTATION instead of position: a triangle joins `_CutA`
  when it lies flatter than the Max-tilt dial (undersides count — a ceiling is as level as its floor), with an
  Only-above height floor so the equally-horizontal hull BOTTOM stays in `_CutB`. That's the deck-vs-bow-plating
  split no flat plane can trace. Drilled on the Bremen: plane cut 61,232 triangles → `_CutA` 29,126 / `_CutB`
  32,106 in 0.8s; facing cut caught exactly the 1,447 level faces above the floor — both verified in Blender.

- **Vehicle Lab Generate up to 6x faster on flat-panel-heavy models — chunked limited dissolve.** The
  source-side reduction's limited dissolve joins coplanar faces region by region, and its cost is quadratic
  in region size: game rips triangulate a big flat deck into ONE region, so the OceanLiner's 23k-vert
  deckhouse alone took 39 seconds and the whole Generate 73s (71s of it in this single Blender op, measured
  headless). Parts above 4,000 faces now dissolve in spatial chunks (BSP-split at the face-centroid median;
  only cell-interior edges dissolve) — linear cost, same panels flattened; the thin lines of seam verts left
  across flat regions are exactly what the collapse pass already trims when the dial asks for more. The
  OceanLiner's reduce stage drops 66s → 13s; smaller parts keep the exact single-call behavior, and the
  timing print now names the stage (`VEHICLE timing: reduce`) so a slow Generate is diagnosable from the log.

- **ONE axis frame — the static bake now matches the animated one, no toggle, no legacy mode.** The static
  path used to ingest a GLB's Y-up vertices raw into the Z-up baker world and then auto-align the longest
  axis by guess — so the same file needed a different Rotation per path (the Lembos arrived upside-down on
  one and level on the other). A first attempt shipped this as a per-entry "Unified axis (v2)" toggle with a
  byte-identical legacy mode; the TOW acceptance test sank it (the flag didn't reach the bake, and a rigged
  Vehicle-Lab GLB extracted unassembled either way) and the ruling was one convention, period. Now: glbconv
  ALWAYS converts Y-up→Z-up (+90°X, normals included, winding preserved) **and evaluates skinned sources at
  their bind pose** (joint × inverse-bind per vertex — a Vehicle-Lab rig extracts assembled and upright, the
  TOW tripod under its launcher instead of scattered), the longest-axis auto-align is gone, and Rotation is
  the only orientation knob with the same meaning on BOTH paths — including at nonzero values: the static
  combine applies the registry fields exactly the way the animated path does (X = pitch, Y = heading/yaw,
  Z = roll, composed roll→pitch→yaw; review P1 — a plain Euler on the Z-up frame would have made Y a roll).
  The converter reads every JOINTS_n/WEIGHTS_n influence set and judges mirrored winding per vertex from the
  actual deforming transform (review P2/P3). Every cached extraction re-runs (cache stamp `v3`). **Breaking on
  purpose:** pre-existing static entries re-bake into the unified frame — re-dial their Rotation once
  (typically back to 0,0,0). Direct **.fbx/.obj** static sources (which never pass through the converter) get
  the identical Y-up→Z-up conversion applied in the combine instead, so the unified frame and the Rotation
  semantics hold for every source format. Field-verified on the TOW with cross-bakes at (0,0,0), (0,±45,0)
  and on the X and Z axes — every rotation field now faces static and animated identically (the last fix was
  a mirror conjugation: the static rotation applies after the importer's handedness flip, so yaw and roll
  negate internally; pitch, about the mirror axis, doesn't).

- **Flag fold — a Flag-marked part can FOLD at its top hinge instead of the naval strike.** Marking a land
  unit's stand/tripod **Flag** used to give it the ships' behavior only: mirrored below the keel while moving
  (the disappear-under-terrain strike). A new **Fold mode** checkbox in the Deploy section (with a fold angle
  −175..175° and a frames slider) re-homes the Flag bone's hinge to the TOP of the flag geometry and authors
  the `Furl` clip as a played fold — frame 0 deployed → frame N folded — while `Spin` holds the folded pose.
  Assign Pre-move `Furl[0..N]` / After-move `Furl[N..0]` and the unit folds before moving and redeploys on
  arrival, waiting for the fold like the howitzer's trails. Angle 0 in fold mode = the part simply stays
  deployed while moving; unchecked = the naval strike, byte-identical for every existing ship. Not available
  on the source-skeleton fast path (needs the generated Flag bone + Furl clip).

- **Idle/reference is `Furl[0..0]` on every flag/sail rig — and Auto-detect knows it.** The reference clip's
  frame 0 becomes the model's REST pose on the convert path, and a flag rig's `Spin` holds its strike/fold on
  EVERY frame (deliberately — movement must never flash the deployed pose mid-loop). Referencing `Spin[0..0]`
  therefore baked the hidden pose into the rest skeleton, and Auto-ground lifted the model by the struck
  part's depth (the sky-floating TOW). `Furl` frame 0 is always the deployed state, so it is the reference on
  any rig that has it: Auto-detect now recognizes a FLAG/SAIL rig and fills `Furl[0..0]` itself, and every Lab
  printout and HelpBox teaches the same. Wheel/rotor rigs (no Furl clip) keep `Spin[0..0]`, unchanged.

- **A material literally named 'Material' no longer scrambles the animated atlas.** The animated path pairs
  each submesh with its atlas cell by simplified material name — and simplifying strips the word "material",
  so a bare 'Material' became an empty string, which the substring fallback matched to the FIRST cell (every
  string contains ""). The SteamTransports' hull baked wearing the sails' canvas (white streaks) while its
  static bake — which pairs by object identity, not names — was perfect. Empty simplified names now skip name
  matching entirely and use the order-correct index fallback. Also from the same import: "Make static" no
  longer writes `deploySpeed`/`recoilSpeed` = 0 (the schema default is 1; the zeros produced two harmless but
  permanent per-bake validator warnings), and the registry floors both on every save, healing scarred entries.

- **The preview dropdown can show the Idle stance override.** "Why doesn't it hide the sails at idle?" — it
  did, in game; the Lab just couldn't show it: the stance override bakes to its own `anim_idle/` folder and
  the dropdown had no entry for it, so the only idle-looking view was the reference (deliberately DEPLOYED on
  a flag/sail rig). "Idle stance (override)" is now in the dropdown whenever that bake exists — the
  furled-at-anchor look is verifiable without launching the game. Auto-detect also stopped wiping a
  configured Furl idle stance: it can't guess one (a ship wants `Furl[N..N]`, a land flag wants it empty —
  identical rigs), but it now KEEPS what you dialed and says so in the status line.

- **Small fixes.** The Factory preview no longer shows a leftover animated rig after a static re-bake of a
  formerly animated entry (it fell through to the fresh static model only when the stale FBX was gone). The
  Animation section's probe re-runs when the model FILE changes in place, not only when its path changes (a
  regenerated GLB at the same path used to keep the section stale). "Make static" no longer scars the entry
  with `attackRepeats: 0` — the registry floors the value at 1 on every save, healing existing entries.

- **Per-source Brightness dials — merged models read as one unit.** The TOW launcher arrived several stops
  lighter than its tripod ("acts more like a whole unit rather than a patched model"): two sliders in the
  Second-model section (first model / second model, 0.25–2.5, default 1 = untouched) multiply each source's
  ALBEDO — base-color textures' pixels and textureless base colors, never normal/roughness maps — baked into
  the generated GLB in Blender, so the part preview, the probe and the Factory atlas all show the same tone.
  The first-model dial works with or without a merge. Drilled to the decimal: value materials measure ×0.600
  exactly at 0.6, and a 0.5-gray texture at ×1.6 measures 0.804 through the full export round trip.

- **The discard warning now knows whether you saved.** The Vehicle Lab's "discard the current session?" dialog
  fired on every switch, even straight after a Save. Dirty now means "differs from the last Save/Load": the
  window state is serialized and compared byte-identically against a clean-state snapshot taken at that
  moment (after the load guards run — see the review-hardening entry). A cleanly saved session switches
  silently; real unsaved changes say so explicitly.

- **Review hardening for the merge** (own 8-angle review + a convergent external one): the single-mesh
  loose split is now PER SOURCE (a combined-mesh first model kept splitting after a second model was set —
  both reviews' top finding); a typo'd second-model path fails loudly instead of crashing silently and
  wiping the probe's markings; the flatten's Icosphere purge also catches `B_`-renamed skinned bone-shape
  spheres from the second model; the discard dialog compares against a clean-state snapshot taken after the
  load guards run, so a guard-tripping recipe file no longer reads as eternally dirty; and geometry-producing
  modifiers (Array/Mirror/Solidify — `.blend` sources) are now BAKED after import, so they reach the part
  list, previews and output for the first time (they never did — the exporters always ignored them). The
  Icosphere artifact purge went from name-only to SIGNATURE + role protection (a real ball that kept the
  default name lists and survives; a marked part is never purged), and curve/surface/text objects are
  CONVERTED to meshes at import instead of being swept as helpers — they become ordinary markable parts
  (face-less wire paths are dropped; they render as nothing anywhere).

- **Two models can merge into one rig.** A collapsible "Second model" section (optional — most vehicles never
  need it) imports a second source into the same scene before the probe: its parts arrive with a `B_` prefix
  and take roles, reduce dials and rigging like any others. Offset / Rotation / uniform Scale place it against
  the first model (the scale dial reconciles cm-vs-m sources), and the Generate log prints the placed `B bbox`
  so alignment is dialed with numbers. The merge rides a tagged `merge2=` argument that both probe and rig
  modes scan, `.blend` seconds are rejected (opening one replaces the scene), and the fast path rejects the
  merge loudly. Drilled headless: Khalandion + half-scale Triconter at (0,40,0)/90° — 92 `B_` parts probed,
  bbox lands exactly at the dialed transform, full Generate exports the combined 549k-vert scene.

- **Sails can FOLD at idle instead of hiding.** A "Fold sail at idle" checkbox (shown when sails are marked)
  swaps the Furl stance's below-the-keel strike for the vanilla ships' brailed-up look: the canvas gathers
  into a visible bundle at the yard — an accordion pleat on a generated Sail→SailF1→SailF2 fold chain, the
  cloth band-skinned in height thirds and the fold bones zigzagged ±160° about the yard axis. Pure rotation
  by design (per-bone scale is the pipeline's measured AW101 trap), so the bake recipe and stance assignment
  are unchanged. Rigging keeps standing on the root Sail bone. Rejected loudly on the source-skeleton fast
  path. Drilled headless on the Khalandion: folded canvas = 0.38× raised height, top pinned at the yard.
  Follow-up ("moving too fast, in a single frame"): **Fold frames** (default 12) and **Fold angle** (default
  160°) dials — with frames the fold is the split-trail deployment mechanic on canvas: Pre-move `Furl[N..0]`
  lets the sail out as the ship gets under way, After-move `Furl[0..N]` gathers it on arrival, `Furl[N..N]`
  holds the idle stance; the legacy strike keeps its out-of-sight 1-frame snap. Two field passes reshaped the
  fold itself: first the chain grew to four bands (Sail→SailF1..F3) because parity decides where the bottom
  edge lands ("the underside should fold to the top of the beam"); then the alternating pleat became a CURL —
  "fold more how an open hand thumb and fingers close" — every joint bending the same way, the Curl dial the
  TOTAL roll (default 270° = 90° per joint). Measured at 270°: the canvas's foot lands 0.06 sail-heights ABOVE
  the beam, wrapped onto the yard like fingers on a palm's edge; bundle 0.39× raised, mid-frame 0.50 (the
  close plays through). A **Reverse curl direction** checkbox mirrors the roll to the other side of the sail
  plane — which way is "backwards" depends on the source model's facing, so it can't be auto-derived; the
  reverse roll curls against the billow camber and bundles a little looser (measured 0.53× vs 0.39×), foot
  at the beam either way. A **Sag (gravity)** dial (0–1) DRAPES the folded roll so it stops "behaving like
  in space" — first modeled as extra curl (field verdict: "it's just curling more"), now real drape math:
  gravity pulls every cloth segment toward hanging vertical, so the segment angles' horizontal component is
  squashed by (1−sag)² and the per-joint deltas re-derived (all folds share the yard axis, angles compose as
  scalars). Measured at curl 180: horizontal spread 3.89 → 2.60 → 2.05 across sag 0/0.5/1 — the floor is the
  canvas's own billow camber (rotations can't flatten a curved sheet), so sag 0.5 roughly halves the
  protruding roll and 1.0 hangs it flat; the foot stays at the beam throughout.

- **The Era Lab grid can be switched off without losing it.** A new "Apply era ageing" checkbox saves as
  `eraGridEnabled` in the pack: unchecked, the grid stays authored (and editable) but the runtime treats
  every cell as 1.0 — units keep their Resize Lab scale in every era. Absent key = enabled, so packs saved
  before the toggle are unchanged. F8's resize overlay says when a grid is authored-but-disabled instead of
  reporting "0 rows" as if none existed, and the load report names a disabled pack's grid.

- **The Animation Lab jump unlocks only after Save or Bake.** The Factory's "Open / Edit in Animation Lab"
  buttons handed the Lab a form the registry had never seen — the Lab (which edits the SAVED entry) then
  opened on nothing or a stale namesake, and the two windows fought over who defines the entry, whoever saved
  last clobbering the other. The buttons now grey out until the entry exists in the registry and the form
  matches it, with the reason in the tooltip and the detection notice.

- **Rigging rides the Sail bone.** When sails are marked, Rigging-marked parts (halyards, sheets, stays) weld
  to the Sail bone — struck below the keel WITH the canvas at idle, raised underway — but stay **single-sided**
  in their own mesh (never doubled with `Mesh_Sail`). Without marked sails, rigging welds to the hull as
  before.
- **Blade roll is mirror-correct across the banks.** Two rounds: the roll axis came from the raw PC1
  (arbitrary sign), so one dial could roll opposite banks' blade faces opposite ways (measured on the
  Triconter: sheet tilt 89° starboard vs 49° port). The first fix outboard-canonicalized the axis alone —
  measured still asymmetric, because the mirror of "roll +θ about an axis" is "roll **−θ** about the
  mirrored axis" (rotation conjugation). Final rule: outboard-canonical axis AND the angle carries the side
  sign, making the banks true mirror images.
- **A Generate can be pure geometry surgery.** The gate required a spinner, oars, or wave rock — a static
  ship needing only Flip, a facing fix or reduction couldn't Generate at all. Geometry work now satisfies the
  gate on the mesh path (drilled: a motion-less rig exports cleanly, `Spin 0..50 0 deg`); the fast path is
  unchanged (geometry work is inert there and says so).

- **Both oar banks finally mirror.** The rowing stroke's dip/lift axis derived from each oar's raw PC1
  direction — whose sign is arbitrary — and the outboard normalization ran *after* the axis was taken. A bank
  whose directions converged inboard (the Triconter's port side) got its lift inverted: blades riding a full
  2× lift below the other bank, pointing at the seabed, while the sweep stayed correct. The outboard fix now
  runs first, so the dip axis mirrors per bank by construction. (The Khalandion was unaffected — its raw
  directions happened to converge outboard on both banks, measured.)
- **Flip — a winding-surgery role** (hotkey `F`; Flag stays dropdown-only). The marked part's winding is
  reversed **once** at export, applied on top of the inside-out fix as an XOR **per island**: islands the fix
  flipped wrongly (a curved deck, a stern overhang — surfaces the belly-radial test mis-judges) land back on
  their authored winding, and with the fix off (or on islands the fix left alone) the mark alone reverses
  them. A part whose islands got *mixed* fix verdicts can't be fully repaired by Flip — split it in the
  Workshop first, or use Rudder (double-sided) there. Own **Flip reduce (%)** dial; mesh rig only (the
  source-skeleton fast path refuses it loudly, and the whole Vertices-control section now says when the fast
  path makes it inert).
- **Preserve gains an opt-in reduce dial.** **Preserve reduce (%)**, default 0 — which keeps the role's
  original byte-identical promise (and is what every older recipe loads as). A non-zero dial opts that one
  mutation in; the other exemptions (no winding fix, no doubling) remain unconditional. The Generate log
  states which mode ran.
- **Detail — a plain reduction tier of its own.** **Detail reduce (%)** for ornament/trim geometry that wants
  a dial between Structure and Body; welds to the hull like Body, no exemptions.

## 0.5.6 — 2026-09-07

- **External review hardening (three finds on this release's own fixes).** A kept failed-restore backup is no
  longer destroyed by simply retrying the bake — each bake attempt backs up into its own unique directory, so
  an unresolved recovery backup survives until you delete it. The Workshop's output path now *tracks* the
  source file while auto-derived (typing a source no longer freezes the output at the first keystroke's
  fragment); editing the field takes ownership. And the Factory's Browse unit-scale guess disarms the moment a
  save or bake persists it, closing the window where a stale guess could overwrite a newer Lab-saved value.
- **Recipe loading: absent-key defaults have one source of truth.** The load path carried hand-written
  fallbacks for keys missing from old recipes, justified by a comment claiming JsonUtility ignores field
  initializers — measured false (Unity 2021.3.1f1 batch probe): initializers DO run, and absent keys keep
  them. The duplicated fallback constants (a silent-divergence hazard) are gone; the DTO initializers alone
  define what an old recipe loads as. No recipe loads differently — every removed fallback equaled its
  initializer.
- **The source-skeleton fast path says NO instead of silently doing nothing.** The fast path spins **Wheel**
  bones only — but the Generate gate accepted Rotor / Tail rotor markings and Wave rock on it, the script
  parsed and ignored them, and the result was "RIG DONE" with nothing moving. Both roles and wave rock are now
  rejected loudly on the fast path, in the window (gate + warning boxes with the workaround: mark the spinning
  source bone as Wheel, or disable the fast path) and in the script (hard error, like the existing Oar guard).
- **Typing a different source path into the Workshop resets the probe.** Only the Browse button cleared the
  part list — typing or pasting another file's path kept the previous probe's rows, checked node indices,
  preview and output path live, so Split would carve the *new* file by the *old* file's node indices and write
  over the old file's `_split.glb`. Any source change (however entered) now clears the probe state and asks
  for a fresh Probe; the output path re-derives from the new file.
- **The Workshop's distance merge recognizes diagonal dashes.** The direction gate — which stops two parallel
  dashed lines from fusing into one part through a near crossing — judged "elongated" by the axis-aligned
  bounding box, so a dash at 45° read as a blob (two equal extents), skipped the gate, and parallel diagonal
  rigging lines merged into one part. Elongation is now measured in the island's own frame (principal-component
  aspect, rotation-invariant); axis-aligned models behave exactly as before. Locked by a regression test that
  is the original gate fixture rotated 45°.
- **Browse's "Fix 100× oversize" auto-guess now actually reaches the bake.** The guess is a Lab-owned field,
  so on an already-saved entry the Factory's ownership rebase silently reverted it right before baking — the
  status line promised "carried by the next Bake" while the bake ran with the old value (a 100×-giant or
  floating result on metre-scale rigged GLBs). The guess now stays armed through the rebase until a Bake or
  "Save settings" persists it, after which the Animation Lab's checkbox owns the field again; picking another
  entry or using Make static disarms it.
- **The Factory's "Save settings" can no longer write dead baked-asset GUIDs.** The ownership rebase carried the
  *form's* copies of the skeleton/atlas/clip GUIDs into the save — but a Lab rebake of the same entry regenerates
  those GUIDs without refreshing an open Factory form, so a later "Save settings" wrote the old, dead ones next to
  the live role clips (unresolved-GUID warnings; the unit stopped injecting until the next bake). Baked GUIDs now
  always come from the registry's saved copy, and the button runs the save path that restores the full GUID family
  (which also brings the richer status line: what applies on load vs what still needs a Bake, and a note when the
  Model file differs from the last bake).
- **Cutout transparency survives on every atlas path, not just one.** The fix that kept alpha-mask foliage
  intact (transparent texels preserved, DXT5 chosen at compression) had landed only on the static
  multi-material branch — the animated multi-material path and the shared single-material path still forced
  every texel opaque, flattening cutout cards into solid triangles. All four paths now run the same detection
  (>1% transparent samples = intentional alpha); fully opaque sources bake byte-identical to before.
- **A failed albedo extraction now fails the bake instead of shipping a flat-grey model as a success.** On the
  animated path, the stale-extraction cleanup deletes every extracted albedo before re-running glbconv; when
  glbconv then failed (missing dotnet, a broken GLB), the bake logged one warning and carried on to a grey
  atlas, a green "Baked" toast, and an updated registry. The extraction failure is now a bake failure with the
  cause and the fix in the error text. (The static path already failed properly.)
- **"Reuse extracted files" now actually protects a single-material model's hand-edited albedo.** The
  protection (and the freshness test) hinged on the extraction's MTL file — which glbconv writes only for
  multi-material sources. A 1-material GLB therefore read as permanently stale: every bake deleted
  `<name>_albedo.png` (hand-edits included, the exact loss the checkbox prevents) and re-ran the extraction.
  Freshness is now judged by the extraction stamp, which both shapes get, and the checkbox protects whichever
  extraction shape exists. Keeping an extraction that no longer matches the source warns instead of staying
  silent.
- **A failed re-bake restore no longer destroys its own backup.** The rollback path deletes the current outputs
  before copying the backup back; if that copy then failed (a file locked by antivirus or an indexer), the cleanup
  still wiped the backup directory — old assets gone, partial new assets gone, backup gone, git the only recovery.
  The backup is now discarded only after a **successful** restore; on a failed one it is kept and the error names
  its path with copy-back instructions.

## 0.5.5 — 2026-09-04

- **Rowing — a galley oar bank, animated from merged meshes.** A new **Oar** role (hotkey `O`) in the Vehicle Lab.
  A galley's oars usually arrive as a few merged meshes — poles in one, blades in another (often split front/back) —
  each holding *every* oar across *both* banks. Mark those meshes Oar and, uniquely among the roles, one marked mesh
  becomes **many** bones: the rig recovers each individual oar (projecting the geometry onto the plane perpendicular
  to the common pole direction, where the oars separate cleanly — naive distance clustering fails because the poles
  converge at the oarlocks and fan to the blades), gives each a bone at its oarlock, skins it rigid, and bakes a
  unison stroke into `Spin` — a fore-aft **Sweep** about the oarlock plus a phase-locked **Dip** (blades drop on the
  aft drive, lift on the recovery), a seamless loop. The new **"Oars — a galley rowing"** section exposes **Sweep**,
  **Dip**, and **Stroke frames**, tuned against the preview loop. Adds one bone per oar (~60 on a full galley), well
  within the skeleton budget. The oars row whenever the movement clip plays. Validated headless on a 64-oar galley.
  Recovery tolerances and bank centre are derived from the marked geometry, so uniformly scaled or translated source
  models behave the same. When wave, wheel, and rowing periods differ, each motion is fitted to a whole number of
  cycles over the shared `Spin` range instead of freezing at its last key. Older recipes migrate to the rowing defaults;
  source-skeleton fast-path generation now blocks Oar roles with instructions to probe the mesh parts instead.
  Marked Oar meshes are excluded from BOTH double-siding paths, the global checkbox included — galley blades ship
  as authored front/back sheet pairs, and doubling them z-shimmers four near-coincident layers.
- **Fix inside-out faces — a targeted winding repair, not a blunt recalc.** A source whose side planking ships
  wrong-way-out (the Khalandion) reads see-through from outside while showing the far wall's interior. The new
  Vehicle Lab checkbox reverses the islands that provably face the hull's interior (judged against an axis through
  the hull *belly* — a bbox centre gets dragged to mast height and mis-judges the deck); everything the test cannot
  call decisively keeps the artist's winding, as do marked **Sail** and **Oar** meshes (a whole-model `Shift+N`
  recalc, and then a sheet-detection heuristic, were both tried and rejected — each flipped or missed authored
  surfaces). No extra triangles; weights and UVs untouched. Verified with backface-culled renders: deck solid from
  above, hull solid from both beams.
- **Sail — marked canvas, double-sided, switched on/off via its own `Furl` clip.** A new **Sail** role
  (dropdown; the `S` hotkey marks Structure): explicit marking replaces sail auto-detection outright. All sail parts weld to one `Sail` bone and are
  **always exported double-sided** (canvas reads from both tacks, artist winding untouched). The hide is its own
  generated **`Furl` clip** whose frame 1 **flips the canvas 180° below the keel** — rotation-only, the same
  Deploy-proven stance mechanism the trails use — used as a **stance, never played**. The clip format carries no
  visibility or alpha, so out-of-sight is the only disappear it can express; the clean on/off comes from never
  playing the move. (Four designs were rejected in the field: the hide keyed inside Spin's frame 0 twitched at
  every loop restart; a 12-frame visible descent read as the sail sinking through the deck; a 1-frame drop showed
  travel when the transition was played; and a translation-based stance fought the converter's rest-fold and
  location-strip and shipped misplaced in both clips.) Assign: Idle/reference = `Spin[0..0]` (defines the rest —
  never put `Furl` in the reference field, or the bind adopts the struck pose), Idle stance (override) =
  `Furl[1..1]`, Movement = `Spin`, **After-move / Pre-move empty** — the state change swaps the pose in one tick.
  Keep bone translations can stay OFF: the strike is pure rotation.
- **Blade roll — square feathered blades to the water.** Some sources model the oar blades *feathered* (flat face
  parallel to the stroke), so they knife through the water edge-on instead of scooping. The Oars section's new
  **Blade roll (deg)** spins each recovered oar about its own long axis in the rest geometry — the cylindrical
  pole shows no change, only the blade face turns, with no seam at the blade root. 0 (the default) leaves the
  source untouched; the Khalandion wants 90. Measured: the blade sheet normal turns by exactly the dialed angle.

- **Rigging — selective source-side decimation for rope geometry.** A new **Rigging** role: dense line/rope
  meshes are often a model's single biggest vertex sink while being barely visible at game distance (the
  Khalandion's ropes alone: 65k verts). Mark them Rigging and the new **Rigging reduce (%)** dial
  collapse-decimates exactly those parts at Generate, at the source — the previews, the clustering, the winding
  fix and the bake all see the slim mesh, and the Factory's global *Reduce to ~tris* budget stops being spent on
  invisible ropes. Per-part before/after vert counts are printed so an over-aggressive dial is loud, not silent.
- **Structure — a second reduction tier with its own dial.** Small-but-dense detail geometry (railings, a carved
  bow figure — another 65k verts each on the Khalandion) is more visible than rigging, so it takes its own,
  usually gentler **Structure reduce (%)**. Same dissolve+collapse treatment at Generate; both tiers print
  original → dissolved → final against the dial's target.
- **Body reduce (%)** completes the tiers — parts explicitly marked Body, default 0 (untouched: the hull is the
  model's face, and the Factory's global *Reduce to ~tris* is usually the smarter place to slim it).
- **Oar reduce (%) / Sail reduce (%)** extend the tiers to the animated roles (a galley's merged oar meshes are
  dense; sail canvas ships twice, once per side). Both run in the same pre-armature pass, so the per-oar
  clustering, bones and weights land on the slim mesh — verified identical cluster recovery at 0% and 50%.
  Defaults 0. Note the dials are floors: the dissolve pass can overshoot on flat canvas (a 30% sail dial cut 66%
  on the Khalandion), so any non-zero sail value already cuts hard.
- **Save can no longer silently eat a tuned recipe.** A reopened Vehicle Lab window starts with default knobs
  while still naming the saved recipe — one reflex Save then replaced a tuned rowing stroke with defaults.
  Overwriting a recipe this window has not read since it was opened now asks first, and every overwrite leaves
  a `<name>.json.bak~` backup beside the recipe (the `~` keeps Unity from importing it) — a confirmed mistake
  is one rename from recovered.
- **The Factory reports every baked mesh's quad count against the engine's draw ceiling** — Humankind renders a
  unit mesh as at most 255 sub-particles × 64 primitives = **16,320 quads**, and the overrun is silent in-game:
  the mesh stores fully, the last-baked parts (masts, rigging, sails) simply never draw (how the Great Galley
  shipped mastless through five bakes). After each Bake the console prints per-mesh `N quads — fits (M to spare)`
  or a warning naming the excess, and an over-ceiling bake also raises a dialog. Dial *Reduce to ~tris* against
  this line — no game launch needed to know.
- **The part filter + marking list is a foldable "Parts" section** — collapse it once the roles are decided to
  reach the preview and tuning sections without scrolling past 280px of rows; the header keeps the part count
  and how many are still undecided. (Folding it also parks the keyboard review loop.)
- **All five reduce dials + the two facing checkboxes now live in their own "Vertices control" section** —
  everything that reshapes exported geometry at Generate in one foldout, out of Spin where it had no business.
  The collapsed header summarizes the active facing fixes and each marked tier's dial.
- **Flag is now the OPPOSITE of sails** (2026-09-05): banners fly AT ANCHOR and are struck below the keel while
  the ship moves — one Flag bone held flipped through the whole Spin clip; the idle stance shows them at rest.
  Rudder split into its OWN parts file to keep the always-visible treatment (a rudder must never vanish).
- **Flag — double-sided like a sail, but never hidden.** Banners and pennants must read from both sides, yet a
  flag keeps flying at anchor — so the new role gets the sail's doubling and winding protection without the Furl
  strike: no bone, no clip, welded to the body. **Rudder** shares the exact treatment under its own name — a
  closed slab with one face-side wound inward scores ~0 in the inside-out flip (the halves cancel), so no
  whole-island flip can repair it; doubling can.
- **Positive Sweep rows forward** (2026-09-05 sign flip): the field-verified forward stroke needed a negative
  dial while positive Rake already shifted toward the bow — the sweep sense flipped so both dials agree that
  positive points at the bow. Recipes saved before the flip negate their Sweep once.
- **Sweep accepts negative** — if the galley rows backwards, flip the sign (the wheels' Spin-degrees convention);
  the dip phase stays put, so blades still bury on the reversed drive. **Sweep is the TOTAL arc**, split evenly
  about the rest rake: 24 = 12° forward + 12° back (it was a half-amplitude before — a 24 dial swung 48°, all of
  it reading as "backward" against the Khalandion's already-aft modelled rake). Slider range widened to ±90.
  **Dip accepts negative too** — it flips which half of the stroke is submerged, the second independent way to
  reverse the rowing direction (flip either Sweep or Dip, not both: both flips cancel). Keep |Sweep| above ~2× the
  dip, or the dip's fore-aft component on a raked oar drowns the sweep and the stroke churns instead of pulling.
- **Lift (deg)** re-centres the stroke height — a constant tilt about the dip axis with the dip oscillating
  around it. The knob the dip sign cannot be (±dip is the same oscillation, phase-flipped): a source whose oars
  are modelled raked steeply into the water rides too deep at any dip; positive lift brings the bank toward
  horizontal. Measured: lift 30 raises the Khalandion blade path ~0.5 units, deepest point 0.45 shallower.
- **Rake (deg)** — the horizontal twin: a constant fore/aft rotation about the oarlock re-centring the sweep
  ARC, with the sweep oscillating around it. A source that models the oars raked far aft (the Khalandion: ~50°)
  swings "all backward, nothing forward" at any sweep, because the arc is symmetric about that modelled rake;
  rake it toward the bow until the stroke straddles the perpendicular. Same sign convention as Sweep.
- **Pivot (%)** — where the oarlock, the fulcrum every stroke rotation happens about, sits along each oar
  (percentage of its inboard→outboard extent). 0 = at the handle, the whole oar swings; higher = further out,
  less oar moves and the handle counter-swings more. 30 was the hardcoded value through the whole build.
- **Length (%)** — stretches each oar along its own axis ABOUT the oarlock: the pivot stays planted at the
  hull, the blade reaches further out and down, the handle further in. Pure axial scale — blade width and pole
  thickness untouched. 100 = the modelled length.
- **The Animation Lab preview floats boats at the calibrated water level.** It drew its hex at ground height
  (-0.02) even for boat pawns — water-blue in colour, ground in height — so the Factory showed oar blades in the
  water while the Animation Lab showed them dry. Both panes now share the pack's one-source-of-truth
  `ModelRegistry.WaterLevel`; the forward arrow and reference man ride the same plane.
- **Split disconnected GLB parts** — a new `Tools ▸ HAF ▸ Model Tools ▸ Split disconnected GLB parts…` command
  turns every disconnected geometry island inside a GLB mesh node into its own selectable child part. The source
  is never overwritten. Materials, transforms, skins, animation targets, textures and original vertex data are
  preserved; the tool appends only filtered index accessors and child nodes, verifies the triangle total, and writes
  a new `<name>_split_parts.glb`. Duplicate vertices at UV/normal seams are welded with a tight scale-relative
  tolerance, so a visually continuous surface is not split merely because its shading data has a seam.
- **Rudder reduce (%) and Wheel reduce (%)** complete the source-tier set at seven. Rudders ship double-sided
  (every kept vertex counts twice), and CAD-style rims carry far more vertices than a spinning disc shows;
  both cuts run before doubling/clustering. Each reduced part keeps at least 8 verts, so triangle-soup wheels
  cut less than the dial asks — the Generate log prints the real totals.
- **Rolling-contact wheel speeds apply only to wheels that reach the ground.** Four propellers marked Wheel on
  a biplane: one spun at 540° because the 1/diameter ground-rolling scaling hit something hanging at wing
  height. A wheel cluster now scales only when its bottom lies within 15% of model height above the global
  minimum; airborne wheels (props, fans) keep the dialed degrees uniformly, and the log names the exemptions.
- **Preserve — a role that keeps a part exactly as authored.** No reduction, no inside-out flip, no doubling
  (the global Double-sided switch included); welds to the hull like Body but ships as its own untouched mesh.
  The escape hatch for parts every automatic pass keeps getting wrong.
- **Model Workshop — the aimed version of the splitter.** `Tools ▸ HAF ▸ Model Workshop`: Probe lists every
  mesh-carrying node with its triangle count and disconnected-island count; check exactly the parts hiding
  floating junk and Split writes a GLB where ONLY those become `_Part_NNN` children (same lossless method).
  Born from the galley: junk islands welded into hull-shared parts could not be marked Ignore in the Vehicle
  Lab, and the split-everything command exploded the rigging into ~1,500 parts. Feed the output to the Vehicle
  Lab, mark the junk Ignore, rig as usual.

## 0.5.4 — 2026-09-03

- **Double-sided for animated vehicles — now a Vehicle Lab option, applied at the source.** The engine culls
  backfaces, so a single-sided / CAD-style source (thin spokes, flat plates) renders see-through from the wrong
  angle. The Vehicle Lab gained a **"Double-sided (fix see-through parts)"** checkbox: when set, the rig export
  appends a reversed copy of every face to the Spin GLB itself, nudged slightly inward so front and back aren't
  coincident (coincident faces read ~50% transparent under the game's alpha-to-coverage shader). Bone weights are
  carried on the duplicated vertices, so the skeleton bake still validates. Because the fix lives in the source
  geometry, the rig, the preview meshes and the baked model are all the same vertex count — so it just works in
  the Vehicle Lab turntable, the Model Factory preview, the Animation Lab and in-game, with no runtime doubling
  and no preview special-casing. Doubles the triangle count; the Factory's **Reduce to ~tris** still caps the
  shipped mesh. (This replaced an earlier runtime-doubling attempt whose rig-vs-baked vertex-count mismatch caused
  a long string of preview glitches — half-rendered, grey, and partially-transparent models.)
- **The Model Factory's Double-sided checkbox is removed.** Double-siding for rigged models is a source-geometry
  concern owned by the Vehicle Lab; the Factory had no runtime doubling, so a checkbox there only did nothing for
  animated models. One fewer knob. (The static-bake path's own doubling and the `doubleSided` field remain for
  backward compatibility — existing entries bake as saved.)
- **The Animation Lab's runtime Position offset now shows on a *playing* clip too** — it was only applied to the
  static rest pose, so an offset model looked mispositioned in the Lab versus the Factory; and the domain-reload
  restore resumes the clip.

## 0.5.3 — 2026-09-02

- **A failed re-bake can no longer ship a mismatched normal map.** The output whitelist behind the E5
  rollback, the cross-path sweep, and Remove was missing the static path's three surface atlases
  (`_NormalAtlas` / `_RoughAtlas` / `_NormalAtlasPrev`) — so a re-bake that failed after packing them
  restored the *old* colour atlas next to the *new* normal atlas (different packing rects, silently wrong
  shading), and removing a model orphaned all three in the shipped Resources folder. Found by a critical
  review, not an incident.
- **The suffix list now exists exactly once.** Both bake-test cleanups carried their own hand-copies of that
  whitelist; the Tier-2 copy had already drifted (state-driven `_ClipsMove`/`_ClipsAttack`… outputs were never
  deleted, stranding throwaway fixtures in shipped Resources). Both now reference the baker's own list —
  a fourth place to update no longer exists.
- **A district that layers on a model's outputs is no longer swept in silence.** A district bake builds on a
  same-named model's `_Atlas` and overwrites the atlas trio with processed versions — so a model re-bake or
  Remove could yank those out from under it with no word said. The Remove dialog now names the layered district
  *before* the decision, and every sweep logs which district needs a re-bake afterwards.
- The E5 rollback test's fixture gained a `Textures/` normal map, so the restore assertion now covers the
  surface atlases too — the exact whitelist entries this release added would otherwise have stayed untested.

## 0.5.2 — 2026-09-02

- **Flat-colour swatches now actually load — no more red parts.** glbconv writes each untextured material's
  colour as an 8×8 `.tga` swatch, but both bake paths loaded albedos with `Texture2D.LoadImage`, which decodes
  only PNG/JPG: on the animated path every swatch silently became Unity's 8×8 **red** placeholder (the all-red
  Bell H-13 — this bug predates 0.5.0 and was the true root of the whole flat-colour saga), and on the static
  path swatches were skipped entirely, landing flat materials on the grey tile. Both loaders now share one
  decoder that reads glbconv's TGAs directly, and any file that still can't be decoded — or an MTL entry whose
  albedo file is missing — logs a loud `[Factory]` warning naming the file instead of baking a placeholder.

## 0.5.1 — 2026-09-02

- **Changing a model's source file can no longer bake against the previous source's extraction.** glbconv writes
  an MTL only for multi-material sources, so re-pointing an entry at a different file could leave a *chimera*
  extraction folder (old MTL + swatches, new stamp + albedo) that the next bake silently consumed — the first
  0.5.0 re-bake of the Bell H-13 sampled a leftover 256×32 palette strip from the previous source and came out
  dark chaos. On a source change every derived extraction artifact is now removed before re-extracting, each
  with its `.meta`, so Unity's refresh has no orphans to complain about (*Reuse extracted files* still protects
  hand-edited textures by skipping the refresh entirely).
- **A multi-material source baked with Material mode Single now warns**, naming the material count and the fix —
  before this the log said nothing while every part sampled one atlas whole.

## 0.5.0 — 2026-09-02

- **Flat-colour (untextured) multi-material models bake correctly — no external atlasing step.** A SketchUp-style
  model whose materials are pure colours (`glass`, `paint`, `copper`… with no texture) already got an 8×8 solid
  swatch per material in the packed atlas, but its submeshes kept their source UVs — which such models fill with
  garbage (islands parked anywhere, even outside 0..1), so faces sampled neighbouring rects (wrong colours) and
  part edges bilinear-sampled the padding between rects (grey fringes). The bake now pins every vertex of a
  flat-swatch submesh to the **centre of its rect** — one interior sample point, immune to bad UVs, seam folds,
  padding bleed and mip averaging. Applied on both the animated and static multi-material paths; the per-submesh
  bake log says `(flat swatch — UVs pinned to rect centre)` when it fires. Hand-editing an extracted swatch into
  a larger real texture returns that part to normal UV mapping automatically. (Driven by the Bell H-13: rigged in
  the Vehicle Lab, 10 flat materials, previously only bakeable after an external "flat-colour atlas" rebuild of
  the GLB.)

## 0.4.13 — 2026-08-25

- **A menu click is answered with a dialog.** Every outcome of `Check for Updates…` now shows one — *up to
  date*, *update already in progress*, *could not reach the repository*, *check failed* — because the person who
  clicked is looking at the menu, not the console. The daily automatic check stays a single console line, as
  promised.

## 0.4.12 — 2026-08-25

- Version-only bump: the live fixture for 0.4.11's in-flight latch. From an 0.4.11 install: *Check for
  Updates…* → *Update now* → click the menu again **during the fetch** — it should answer *"update to 0.4.12 is
  in progress"* instead of re-offering the update.

## 0.4.11 — 2026-08-25

- **No more stale "update available" during an update.** Between *Update now* and Unity's reload, the old
  version's code keeps answering the menu — Package Manager already shows the new version while the check still
  reports the old one, and a re-click re-offered an update that was already applied. The check now latches while
  a fetch is in flight (*"update to X is in progress — Unity will reload when it's done"*), unlatches itself the
  moment the running version matches, and a failed fetch clears the latch so checks are never wedged off.

## 0.4.10 — 2026-08-25

- Version-only bump: the live fixture for 0.4.9's one-click update. From an 0.4.9 install,
  `Tools ▸ HAF ▸ Check for Updates…` should show the *Update now* dialog for this release — the first update
  ever applied without opening Package Manager.

## 0.4.9 — 2026-08-25

- **The update check now applies the update.** `Tools ▸ HAF ▸ Check for Updates…`, on finding a newer release,
  offers *Update now* — one click hands the fetch to Package Manager (`Client.Add` with this install's own URL,
  the same operation as its Update button). The daily check stays a console line on purpose: an unrequested
  dialog on editor start is exactly the surprise this package promises not to be.

## 0.4.8 — 2026-08-25

- Version-only bump so the update check shipped in 0.4.6 could be verified live: an install on 0.4.7 should
  report this release via `Tools ▸ HAF ▸ Check for Updates…` and, within a day, unprompted in the console.

## 0.4.7 — 2026-08-25

- **This changelog exists**, and Package Manager's *View changelog* button now opens it. It pointed at a page
  that was never created (found by a user pressing the button — the URL was written plausible-looking and
  unverified).

## 0.4.6 — 2026-08-25

- **Updates announce themselves.** A git-installed package gets no update indicator from Unity — verified live:
  a new release, an editor restart and a Package Manager refresh all showed the installed version as current.
  The tools now check for themselves: once a day (installed packages only) they read `editor/package.json` from
  the package's own repository — one anonymous, read-only fetch, nothing sent — and print one console line when
  a newer release exists. `Tools ▸ HAF ▸ Check for Updates…` asks on demand. Disable with EditorPrefs
  `HAF.UpdateCheck = false`.
- Releases are now **tagged** (`editor-vX.Y.Z`), so an install can be pinned:
  `…?path=/editor#editor-v0.4.6`.
- Docs: `Installation.md` gained *Updating the tools* — updates never touch your authored data.

## 0.4.5 — 2026-08-25

- Version-only bump used to verify the update mechanism live (no code change).

## 0.4.4 — 2026-08-24

- **Bake-test progress you can actually watch.** Two bars inside the Bake Tests window (run level + step level),
  live during the synchronous run; the modal bar carries both levels and elapsed time; a 250 ms heartbeat keeps
  everything ticking during minutes-long Blender steps; and the run position rides in the throwaway fixture
  names (`__smoketest__03of14_…`) so even Unity's own *Importing…* dialog — which nothing can draw into — shows
  where the run is.

## 0.4.0 – 0.4.3 — 2026-08-24

- **The Blender helpers and the glbconv GLB/glTF importer ship inside the package** (`Tools~`). Before this,
  any `.glb` import — and every Blender-dependent bake — failed in an installed package because the helper
  scripts lived outside it.
- **Home vs. installed is decided by how the package is installed** (git/registry = consumer install;
  `file:`/embedded = the developer's working copy), not by whether it is one.
- Bake-test documentation: the three verdicts (SKIPPED is a first-class answer), the fresh-install baseline,
  and the what-needs-Blender table (`Factory-Manual.md` §11).

## 0.3.0 – 0.3.1 — 2026-08-24

- **Your pack is your own.** The tools read and write `haf_packs/<YourProjectName>` — starting empty — instead
  of a hardcoded pack. Before this, on any machine with ENC installed as a player mod, the tools showed and
  tried to re-bake ENC's models inside other projects. An installed package can no longer see or touch another
  mod's pack.
- **A clean install cannot fail a bake test.** Missing prerequisites (no models yet, no Blender) report SKIP
  with a named reason in an installed package; they stay loud failures in the development checkout.
- No ENC-specific names on an installed package's screens; neutral preference keys (`HAF.BlenderPath`,
  `HAF.BepInExConfig`) with the historical keys still read as fallback.

## 0.2.0 — 2026-08-24

- The package moves into the HumankindAssetFramework repository (`?path=/editor`) and ships its own
  `Haf.Schema.dll` — installing from the old location cloned 65 MB of another mod's content and then failed to
  compile for want of that assembly.
- **An installed package changes nothing until asked**: automatic backups, the asset-delete guard and console
  filtering all default off outside the development checkout, and a first-run console line says so.

## 0.1.0 — 2026-08-24

- First installable package (`package.json` + asmdef): `Window ▸ Package Manager ▸ + ▸ Add package from git
  URL…`. The first real install immediately found the `.meta` files missing (Unity generates them silently
  under `Assets/`, and cannot in an immutable package folder) — fixed, and gated so the class is extinct.
