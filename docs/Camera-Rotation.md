# Free map rotation

With this switched on, the game's own rotate keys turn the map camera all the way round, and the camera stays where
you leave it. Without it, Humankind turns the map about 30 degrees and springs back to north when you let the key go.

**Status:** built 2026-12-28 and drilled on the installed game's own camera code. **Not yet seen in the running
game.** In particular, nobody has yet looked at the map from behind: terrain, buildings, fog edges and anything the
game draws for a camera that looks roughly north may show their unfinished side. It is **off by default** for that
reason.

## Using it

1. In a loaded game press **F8** and tick **Let the map camera turn all the way round and stay there**. It works at
   once and is kept in the config file.
2. Turn the map with the game's rotate keys, as before. The camera now keeps turning for as long as you hold the key
   (50 degrees a second, about seven seconds for a full circle) and stays turned when you let go.
3. **Home** turns the map back to north, the short way round. The F8 window has a **Face north** button that does the
   same.

Panning, zooming, and the game's own jumps to a city or an army all work in the turned view: "forward" is forward on
your screen.

## The settings

In `BepInEx/config/community.humankind.haf.cfg`:

```
[Factory]
FreeCameraRotation = false
CameraFaceNorthKey = Home
```

`CameraFaceNorthKey` takes any Unity key name; `None` leaves only the F8 button. The key was not checked against the
game's own key bindings: if Home already does something for you, pick another.

## What to expect

- **Switching it off while the map is turned** turns the map back to north first, smoothly, and only then returns the
  game's own limit. (Returning the limit at once makes the game snap the angle in a single frame.)
- **A loaded save opens facing north.** [Map view persistence](Camera-Persistence.md) keeps the position and the zoom
  of a save, not the direction.
- **Near the top and bottom edges of the map, a sideways view stops sooner.** The game keeps the map on screen by
  holding the left and right screen edges inside the map; turned a quarter circle those edges point north and south.
  In a one-off measurement on the game's mover (2026-12-28, a flat stand-in map 1,200 units deep, not in the
  repo) the screen centre stopped 96 units from the north edge instead of 7, and 247 units instead of 54 when fully
  zoomed out. It settled there without shaking.
- **The key also turns the map while you type** in one of the game's text fields, if that field lets Home through.

## For maintainers

- **No hook.** The game's camera mover (`AbstractMercuryCameraMover`, the base of `PresentationCameraMover`) has a
  public field `AutoResetRotation`. With it off, the mover's `ApplyAzimuthRotation` skips the clamp and the
  spring-back and wraps the heading at 180 degrees. `CameraFreeRotate.Tick` (`Patches/CameraFreeRotate.cs`, polled
  from `Plugin.Update`) holds that field off on the live mover and remembers what the game had set.
- **Face north** writes the mover's `resetRotationToDo`, the amount the game's own "reset rotation" action writes; the
  mover then turns back with its own damping. The amount is computed from the camera's transform, which reports a
  heading of -170 as 190, so `CameraTurn.ToNorth` picks the short way.
- **Giving the mover back.** When the switch goes off while the heading is outside the game's limit
  (`MaxRotationDegTheorical`, 30), HAF asks for the turn back and returns `AutoResetRotation` once the heading is
  inside the limit; from there the game's own spring-back finishes. Measured on the game's code without this: 153 to
  34 degrees in one frame, the view jumping with it.
- **Sessions.** A new session makes a new mover with the game's own value; HAF takes it over within 15 frames.
- **The poll runs with the switch off too** (one bool test), because a switch flipped in the running game still has
  to give the mover back. Its cost has its own `FrameCost` bucket, `CameraFreeRotate`, in the F8 window.
- **Bindings.** `AutoResetRotation`, `MaxRotationDegTheorical` and `resetRotationToDo` are in the `GameBinding`
  catalog under `PresentationCameraMover`. A game update that renames one leaves the game's own behaviour and says so
  at startup.

## How it is tested

- `Tests/CameraFreeRotateTests.cs`: the turn back to north is the short way round for every heading, and the limit
  test.
- `bash tools/camera_view_game_drill.sh` runs the plugin's poll against the installed game's own mover with a real
  `Camera` in a temporary Unity project (12 of its 60 checks): the control with the switch off (under 36 degrees, back
  to north), the key held for nine seconds with the switch on (more than a full circle, the screen centre fixed), the
  camera staying turned, face north from a heading the transform reports above 180, the switch going off while turned
  (no jump, the game's limit back afterwards), a save made while turned, and the next session's mover.
- Not covered by either: the key press itself, the F8 click, and everything about how the game **looks** when turned.
  The drill's map is a flat plane, and its limit and damping are the mover class's own defaults, not the values the
  game's scene stores.
