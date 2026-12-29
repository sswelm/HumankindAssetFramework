# Map view persistence

A loaded game opens on the map position and zoom it was saved at. Without HAF every load opens on your capital:
Humankind's save holds no camera.

**Status:** seen working in the game on 2026-12-18 (user: "it seems to work quite well"), single player. It is on by
default; [Turning it off](#turning-it-off) has the two ways to switch it off.

## What you get

- Manual saves, quick saves and autosaves each keep their own view.
- The camera is there when the loading screen goes; it does not fly over from the capital.
- The game still opens on the capital for a new game, and for a save made before this feature or without HAF. That
  includes a save that had a view and was then overwritten without HAF, or with the switch off.
- A view saved during one of the game's cinematics is your own last view, not the cinematic's.
- The direction the map faced is kept too, when [free map rotation](Camera-Rotation.md) is on (added 2026-12-28:
  drilled on the game's camera code, not yet seen in the game).

## Limits

- A turned map is kept only with [free map rotation](Camera-Rotation.md) on (the default, since 2026-12-28). With it
  off the save opens on the same spot with the map straight, as the game's own camera always ends up.
- The game can still move the camera after the load: when a narrative event's window opens, it centres on the event, and
  a cinematic that was not finished when you saved plays again.
- Multiplayer: the host's saves keep their view. The autosaves the game sends to the other players are written without
  the method HAF hooks, so on their PCs those open on the capital. Not tested in a multiplayer game.

## Where

```
BepInEx/config/haf_state/camera/<saveName>.camera
```

The file contains one line with the save identity, the centre point's `x` and `z` coordinates, the zoom ratio
from 0 (closest) to 1 (farthest), and since 2026-12-28 the heading in degrees (0 = north, 90 = looking east,
-180 to 180). A file written before that has no heading and opens facing north; a HAF build without the heading
(up to and including the first build of 2026-12-28) does not read the five-value line and opens such a save on the
capital, with a warning in the log. Deleting the file makes that save open on
the capital again.
Sidecars written by the earlier preview used a timestamp with one-second precision. Saving again replaces them
with the current format.
The game's save is never touched. A save copied to another PC takes its view along only if this file is copied too.

## Turning it off

The feature is one switch, **on** by default. There are two ways to set it, and both set the same value.

**In the game.** Press **F8** (the HAF window's key, `[General] ToggleWindowKey`) in a loaded game and clear the box
**Open a loaded save on the map position and zoom it was saved at**. The change takes effect immediately and is
saved to the config file. If the panel reports a write failure, the change still applies to the running game.
Check the file before relying on the setting for the next launch. Tick the box to switch it back on.

**In the config file.** With the game closed, open

```
<Humankind>\BepInEx\config\community.humankind.haf.cfg
```

and under `[Factory]` set

```
PersistCameraView = false
```

The game reads this file when it starts, and the plugin writes the whole file again whenever a setting changes in the
game. An edit made while the game runs therefore does nothing, and can be overwritten: close the game first. The
plugin writes the file the first time the game runs with it; if the line is missing, start the game once.

**What off means.**

- Loads use the game's usual opening view, typically your capital.
- Saves made with the switch off keep no view. Turning it off during a save also discards that save's camera capture.
- The files that are already there are left alone. They are not deleted and not used.
- It changes nothing else. Unit headings have their own switch
  ([Facing-Persistence](Facing-Persistence.md), `PersistUnitFacing`).

**Switching it back on.** A save made while it was on opens on its view again. A save made, or overwritten, while it
was off opens on the capital: it has no view, and the older file beside it belongs to the save it replaced. Save
once more and that save has a view again.

## If a load opens on the capital anyway

| What you see | Why |
|---|---|
| A save from before this feature, or made without HAF | It has no view yet. Save again. |
| A save made or overwritten while the switch was off | The same: no view was written for it. |
| A new game | A new game has no saved view. |
| A save copied from another PC | The `.camera` file was not copied with it. |
| The `.camera` file was edited by hand, or is damaged | It is not readable as a view. The log has a warning that names the file; delete the file and save again. |
| A save loaded while the switch was off, with the box ticked before the game appeared | The switch is read when the save is loaded. Load the save again. |
| The camera opens on your view and then moves | A narrative event's window, or a cinematic that was not finished, moved it ([Limits](#limits)). |

To see what HAF decided, set `VerboseLog = true` under `[General]` in the same config file and search
`BepInEx\LogOutput.log` for `[Camera]`. A successful sidecar write logs `saved the map view`. A load can log
`restored the saved map view`, `no saved map view for ...` or `belongs to a different save`. Check the F8 switch
if there is no line at a save or load. A save before the first camera sample or during a switch change can
also produce no line. Switch changes from the F8 panel and warnings about unreadable views or config write
failures appear regardless of `VerboseLog`.

## How

`Patches/CameraView.cs` (the geometry and the file format, unit-tested), `Patches/CameraSessions.cs` (the sessions, the
capture generation and the lock that orders a save against the switch, unit-tested since 2026-12-26) and
`Patches/CameraPersistPatch.cs` (the hooks).

- **Why the capital.** `PresentationStartupController` runs at every session start, a load included. `GetPositionToFocus`
  picks the capital, else a city, else an army, and the controller sends the camera there twice: in
  `SetPresentationStartupFlag` behind the loading screen (zoom 0.3), and in `OnGameStarted` (zoom 0.1).
- **Restore.** A postfix on each of the two asks the same `PresentationCameraController.FocusCameraAt` for the saved view.
  With free rotation on, the heading is set first (`CameraFreeRotate.Face`: the mover's `theoricalCameraEulerAngles`
  and the camera's own rotation, with the mover's `AutoResetRotation` held off from that moment), because the game's
  focus works out the camera's place from the heading the mover has when it is asked.
  `FocusAt` only sets what the camera still has to travel, so the later call in the same frame replaces the game's.
  When there is no saved view, a prefix faces north before the game's opening focus calculates its destination.
  If a cinematic is already active, the saved heading is applied when the cinematic ends.
- **Capture.** `CameraPersist.Tick` samples the view every 15 frames on the main thread; the heading is the direction
  the camera looks along the map, and is stored as north while free rotation is off (the game's camera is then on
  its way back to north whenever it is turned). `Sandbox.Save` runs on the simulation thread. A save that starts
  just after free rotation goes off also stores north, even when the last sample was taken with rotation on.
  Sampling starts at `OnGameStarted` and pauses while
  `PresentationCameraSequenceController.currentPlayingSequence` says a cinematic is playing.
- **One point is enough.** The camera's height and tilt follow from the zoom alone
  (`MercuryCameraMoverProfile.Altitude` / `CameraAngle`), and the focus puts the camera on the line from the given point
  back along the view direction. The point is taken on the plane y = 0, so it needs no terrain.
- **Save identity.** The sidecar uses the campaign GUID and full timestamp from the serialized save descriptor. The
  full timestamp distinguishes overwrites within the same second. HAF captures the view at the start of the save and
  replaces the sidecar after the game's save call completes.
- **Session ownership.** A reload creates its own sandbox, even within the same campaign. Each sandbox owns its
  captured and pending views, so an abandoned load or the previous presentation can't supply the next session's view.
- **The switch.** `Plugin.PersistCameraView` gates sampling, saving and restoring. A change invalidates sampled
  views and captures from saves still in progress. A save made after re-enabling and before a fresh sample has no
  sidecar. The F8 box invalidates the captures before writing the config file, so the switch takes effect in the
  running game even if the write fails. Changes through BepInEx also invalidate captures on `SettingChanged`.

`bash tools/camera_view_game_drill.sh` runs all of this in Unity against the installed game's own assemblies
([Testing](Testing.md)).
