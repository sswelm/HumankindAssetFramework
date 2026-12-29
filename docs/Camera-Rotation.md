# Free map rotation

The game's own rotate keys turn the map camera all the way round, and the camera stays where you leave it. Without
HAF, Humankind turns the map about 30 degrees and springs back to north when you let the key go.

**Status:** the turning and the game's reset key were seen working in the game on 2026-12-28 (user: "It seems to
work realy well", and "R seems to reset it, which is exactly what it should do"), single player, in the first build:
off by default, switched on with the F8 box in a running game. It is now **on by default** (user, after seeing it:
"keep it on by default"); [Turning it off](#turning-it-off) has the two ways to get the game's own behaviour back.

Not yet seen in the game, and known only from the drill on the game's camera code: a session that starts with it
on, a save's heading brought back by a load, a cinematic on a turned map, switching off while turned, and the F8
**Face north** button. The first look at a map turned right round (2026-12-28) showed the tile yield icons upside
down, which [The yield icons](#the-yield-icons) answers; nothing else was reported about the look of the map from
behind (terrain, buildings and fog edges are drawn for a camera that looks roughly north).

## Using it

Nothing to set up: it is on.

1. Turn the map with the game's rotate keys, as before. The camera now keeps turning for as long as you hold the key
   and stays turned when you let go. (At the mover class's own default speed, 50 degrees a second, a full circle
   takes about seven seconds; the speed the game's camera profile sets was not read.)
2. The game's own reset rotation key turns the map back to north (R in the game this was seen in). The in-game HAF
   window (F8) has a **Face north** button that does the same.

Panning, zooming, and the game's own jumps to a city or an army all work in the turned view: "forward" is forward on
your screen. (From the game's code, which uses the heading in each of them, and a one-off measurement on its mover on
2026-12-28; no check in the repo holds it.)

## Turning it off

Either of these gives back the game's own rotation, about 30 degrees and springing back:

- With the game closed, set `FreeCameraRotation = false` under `[Factory]` in
  `BepInEx/config/community.humankind.haf.cfg`.
- In a loaded game press **F8** and clear **Let the map camera turn all the way round and stay there**. It works at
  once and is kept in the config file.

## The settings

In `BepInEx/config/community.humankind.haf.cfg`:

```
[Factory]
FreeCameraRotation = true
TurnYieldIconsWithMap = true
CameraFaceNorthKey = None
```

`TurnYieldIconsWithMap = false` leaves the tile yield icons facing north on a turned map, as the game draws them
([The yield icons](#the-yield-icons)). The F8 window has a box for it too, under the free rotation box: **Turn the
tile yield icons with the map**. It works at once and is kept in the config file.

`CameraFaceNorthKey` gives facing north a second key, beside the game's own: any Unity key name, for example `Home`.
HAF does not check it against the game's key bindings.

## The yield icons

The tile yield icons (the discs with a pictogram and a number, and the district placement preview) lie on the map.
The game draws them facing north, so on a map turned right round they are upside down. With free rotation on, HAF
turns them with the map: every icon stays where it is and is upright on your screen at any heading. The look is the
game's own; the icons of [the yield icon restyle](Yield-Icons.md) turn the same way.

**Status:** built 2026-12-29 after the first in-game look at a turned map (user: "we also need to rotate the surface
icons"). Drawn with the game's own icon shader in a Unity editor; **not yet seen in the game.**

Nothing is touched until you first turn the map. From then on, for the rest of that session, HAF supplies the icon
layer's camera values every frame (the game's own, to the bit, while the map faces north), and the log has one line:
`[IconTurn] the map was turned: HAF supplies the yield icons' camera values from now on in this session`.

When you first look at it, turn the map about a quarter round each way, not only right round: icons turned the wrong
way would look right at north and from straight behind, and wrong in between.

If icons ever sit off their tiles, lag behind the map or flicker: press **F8** and clear **Turn the tile yield icons
with the map** (or, with the game closed, set `TurnYieldIconsWithMap = false`), and report what you saw. With the box
cleared the icons face north again at once. In a session where the map was already turned HAF still supplies the
camera values, now the game's own, so if the icons are still out of place after clearing the box, start the game
again: with the setting off from the start the icons are left to the game alone.

- **Switching free rotation off while the map is turned** turns the map back to north, and the icons turn back with
  it. For the rest of that session the icons go on following the camera, the game's own small turn included; in a
  session where the map was never turned past it, they are left alone.
- **A game update that breaks one of the three hooks** switches the whole of it off for that run, with one warning
  in the log: the icons then face north, as the game draws them. (All three or none: with one missing, the icons
  could be drawn out of place.)

## What to expect

- **Switching it off while the map is turned** turns the map back to north first, smoothly, and only then returns the
  game's own limit. (Returning the limit at once makes the game snap the angle in a single frame.) Switching it on
  again during that turn stops the camera where it has got to.
- **A new game, or a save without a kept view, opens facing north**, also straight after a session you left turned.
- **A loaded save opens facing the way you saved it.** [Map view persistence](Camera-Persistence.md) keeps the
  heading beside the position and the zoom (drilled on the game's camera code 2026-12-28, not yet seen in the game).
  A save from before that date, or a load with free rotation switched off, opens facing north.
- **During one of the game's cinematics the map faces north, and turns back afterwards.** The game works out a
  cinematic's camera moves for a north-facing map, so HAF puts the map north as the cinematic starts, leaves the
  camera to the game for its length (the rotate keys then turn the game's own 30 degrees), and turns back to your
  heading when it ends. Found in the game's code by the review of 2026-12-28 and drilled; not yet seen in the game.
- **Open, on a map that wraps round: the far part of a sideways view may be empty.** The game lays its cities and
  units out within half a world of the camera's own position east to west. Facing north that position is the middle
  of the screen; turned a quarter circle the whole view lies to one side of it. The review of 2026-12-28 read this
  in the game's code and could not say at which zoom it shows, if at all. Nobody has looked for it in the game.
- **Near the top and bottom edges of the map, a sideways view stops sooner.** The game keeps the map on screen by
  holding the left and right screen edges inside the map; turned a quarter circle those edges point north and south.
  In a one-off measurement on the game's mover (2026-12-28, a flat stand-in map 1,200 units deep, not in the
  repo) the screen centre stopped 96 units from the north edge instead of 7, and 247 units instead of 54 when fully
  zoomed out. It settled there without shaking.
- **A key set in `CameraFaceNorthKey` also works while you type** in one of the game's text fields.

## For maintainers

- **The turning needs no hook.** The game's camera mover (`AbstractMercuryCameraMover`, the base of `PresentationCameraMover`) has a
  public field `AutoResetRotation`. With it off, the mover's `ApplyAzimuthRotation` skips the clamp and the
  spring-back and wraps the heading at 180 degrees. `CameraFreeRotate.Tick` (`Patches/CameraFreeRotate.cs`, polled
  from `Plugin.Update`) holds that field off on the live mover and remembers what the game had set.
- **Face north.** The game's own reset rotation action is untouched and works on a turned map (seen in the game). The
  F8 button and the optional key write the mover's `resetRotationToDo`, the amount that action writes; the
  mover then turns back with its own damping. The amount is computed from the camera's transform, which reports a
  heading of -170 as 190, so `CameraTurn.ToNorth` picks the short way.
- **Giving the mover back.** When the switch goes off while the heading is outside the game's limit
  (`MaxRotationDegTheorical`, 30), HAF asks for the turn back and returns `AutoResetRotation` once the heading is
  inside the limit; from there the game's own spring-back finishes. Measured on the game's code without this: 153 to
  34 degrees in one frame, the view jumping with it.
- **Cinematics: the one hook.** `CameraSequenceActionProgress_PanOver.GetPanPositions` asks the mover for both ends
  of a pan with heading zero, and `PanOverSettlement` offsets its pan along world x and reveals districts by the
  camera's world x. `Hk_CameraSequenceStart`, a prefix on `CameraSequenceExecuter.StartSequence`, runs before the
  first of those. It returns `AutoResetRotation` to the game's value and turns north around the point under
  the screen centre. A chained cinematic faces north again and keeps the original player heading to restore.
  `Tick` waits for `currentPlayingSequence` to clear before taking the mover again, including when free rotation is
  enabled during an active cinematic. If a save opens during a cinematic, HAF turns to its saved heading after the cinematic.
- **The yield icons** (`Patches/CameraIconTurn.cs`). The game's kernel `CSAddFIMSParticle` writes every icon's two
  directions as constants, every frame, and its render shader is compiled code. That shader places a corner as
  `clip = _CameraWorldToClipMatrix * (decode(_EncodingCamera0Position/XAxis/YAxis/ZAxis) + offset)`. HAF gives the
  icon layers' materials the encoding camera turned back by the heading and the matrix times the turn, so
  `clip = M * R * (R^-1 * world + offset) = M * (world + R * offset)`: each icon turns about its own centre. Values
  on a material shadow the game's globals for that material alone; the pixel programs read none of the five. Three
  hooks: two postfixes on `RenderPipelineUtilities.BindCameraMatrixUniforms` keep the matrix the game bound last (it
  binds several a frame, with and without the anti-aliasing jitter), and a postfix on
  `CameraGraphicService.GetCommandBuffers` sees the pass that holds the icon layers' own command buffers about to
  be executed: the matrix bound last is the one its draws will see. HAF knows no call that takes a value off a
  material (not probed), which is why it waits for the first turn and then keeps writing.
  Until that first turn the three hooks return on one bool test, and the poll reads the map camera's heading once a
  frame. From then on the poll reads the layers' render outputs and command buffers every frame, and the pass hook
  reads their materials when the icon pass is fetched: the game makes a layer's full-size material in the camera's
  pre-cull, after the plugin's update, and a list taken earlier would leave that material unturned for the frame it
  is first drawn in (found in review, from the game's code; not seen). The hooks' cost has its own `FrameCost`
  bucket, `CameraIconPass`, counted into the F8 window's total and named there once they run.
  Once a second HAF checks that its layer is still one the game's renderer lists: a second load in one run of the
  game can leave the last session's layer object alive beside the new one.
- **Sessions.** A new session makes a new mover with the game's own value; HAF takes it over within 15 frames, or
  at once when a load restores a heading (`CameraFreeRotate.Face`, called by `CameraPersist.Restore`): with the
  game's limit still on, the mover's first update would clamp the restored heading. A live mover that leaves the
  presentation gets its original switch value back.
- **The poll runs with the switch off too** (one bool test), because a switch flipped in the running game still has
  to give the mover back. Its cost has its own `FrameCost` bucket, `CameraFreeRotate`, in the F8 window.
- **Bindings.** The mover's rotation and screen-picking members are in the `GameBinding` catalog under
  `PresentationCameraMover`, and `StartSequence` under
  `CameraSequenceExecuter`: the startup report names any the game no longer has. What each loss does: without
  `AutoResetRotation` the mover is left alone, with one warning (the game's own behaviour); without
  `resetRotationToDo` the turning works, HAF's face north does nothing and switching off snaps to the game's limit
  instead of turning back, each with one warning; without `theoricalCameraEulerAngles` the game controls
  the cinematic's heading and HAF falls back to restoring only the saved point and zoom.
  Without `MaxRotationDegTheorical` the limit is taken as 30.

## How it is tested

- `bash tools/yield_shader_build.sh` (seven of its 45 rows): the plugin's own writer puts the turned frame on a
  material and the **game's own icon shader**, read from the installed game, draws with it in a Unity editor: both
  of its passes draw what icons with turned directions would draw, at four headings, with the camera values as
  globals the way the game sets them (without HAF's values the same camera draws the icons facing north); the
  plain frame is the game's own picture to the last step; the icon's shift along the map turns with it; HAF's own
  shader, flat and standing. One row keeps the game's order: the game records the draw before HAF writes the
  material and executes it after, through a render pipeline's context, and the picture has to show the values
  written last (with the last frame's values the icons would swim over the map while it moves). It does, to the
  last step of every pixel, on a material that holds the last frame's values and on one never written; with the
  write left out that row fails, and no other (2026-12-29).
  For these rows the drill's encoding camera stands aside and tilted, as the game's
  does (there it is the map camera's own transform). From straight above the middle, a frame that left the camera's
  place or its forward axis unturned drew the same picture: a planted defect of each kind passed every row there.
  Planted again on 2026-12-29 with the camera aside and tilted, when there were six rows (the one for the game's
  order came after), the forward axis left unturned failed five of them (the icons leave the picture), and writing
  only the first of two materials failed the two rows of the game's shader, which draw with the second. These rows
  run by hand, not in the push gate.
- `Tests/CameraIconTurnTests.cs` (in the push gate) holds the arithmetic through `IconFrame.For`, the function that
  makes the five values the writer sets: the place kept and the offset turned at six headings, each of the four
  camera values turned, the plain frame the game's own to the bit, and the heading as the camera's yaw with its
  sign. The same two plants: the forward axis unturned fails six of its cases, a flipped sign of the heading twelve.
- **Not covered by any check:** the three hooks in the running game's render loop (which matrix is bound last
  before the icon pass is read from the game's code), the materials read at the pass, the wait for the first turn,
  the once-a-second check of the layer, and that a value on a material cannot be taken off again. Only the game
  can show these, and it has not yet.

- `Tests/CameraFreeRotateTests.cs`: the turn back to north is the short way round for every heading, and the limit
  test.
- `bash tools/camera_view_game_drill.sh` runs the plugin's poll against the installed game's own mover with a real
  `Camera` in a temporary Unity project (33 of its 81 checks): the control with the switch off (under 36 degrees, back
  to north), the key held for nine seconds with the switch on (more than a full circle, the screen centre fixed), the
  camera staying turned, face north from a heading the transform reports above 180, the switch going off while turned
  (no jump, the game's limit back afterwards), a save made while turned (the load brings the same camera back,
  heading included, already behind the loading screen), a view file from before the heading was kept, a load with
  the switch off, a session without a saved view after a turned one, the next session's mover, and a cinematic.
  The Harmony prefix runs on the game's method with the original body stubbed. The drill covers holding the screen
  centre as the cinematic starts, a chained sequence, enabling during a cinematic, detaching a live mover,
  saving before the next sample after disabling, the opening focus behind the loading screen, and a load during
  a cinematic that retains the saved heading until the movie ends.
- Not covered by either: a key press, the F8 click, panning and zooming in a turned view, the map edges, a mover
  whose switch the game itself had off, and everything about how the game **looks** when turned. The turning and
  the game's own reset key were seen in the game on 2026-12-28.
  The drill's map is a flat plane, and its limit and damping are the mover class's own defaults, not the values the
  game's scene stores.
