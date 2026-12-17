# Map view persistence

A loaded game opens on the map position and zoom it was saved at. Without HAF every load opens on your capital:
Humankind's save holds no camera.

**Status (2026-12-17):** drilled on the game's own camera code in Unity, not yet seen in the game itself.

## What you get

- Manual saves, quick saves and autosaves each keep their own view.
- The camera is there when the loading screen goes; it does not fly over from the capital.
- The game still opens on the capital for a new game, and for a save made before this feature or without HAF. That
  includes a save that had a view and was then overwritten without HAF, or with the switch off.
- A view saved during one of the game's cinematics is your own last view, not the cinematic's.

## Limits

- A turned map is not kept. The save opens on the same spot with the map straight.
- The game can still move the camera after the load: when a narrative event's window opens, it centres on the event, and
  a cinematic that was not finished when you saved plays again.
- Multiplayer: the host's saves keep their view. The autosaves the game sends to the other players are written without
  the method HAF hooks, so on their PCs those open on the capital. Not tested in a multiplayer game.

## Where

```
BepInEx/config/haf_state/camera/<saveName>.camera
```

One line of text: `<the save's time>,<x>,<z>,<zoom>`, for example `12/17/2026 08:00:03,1000,600,1`. `x` and `z` are the point on the map at the centre of the screen; `zoom` is
the game's own ratio, 0 (closest) to 1 (farthest). Deleting the file is safe: that save opens on the capital again.
The game's save is never touched. A save copied to another PC takes its view along only if this file is copied too.

## Config

`Factory / PersistCameraView` (BepInEx config), default **on**. Off: no view is written and none is restored.

## How

`Patches/CameraView.cs` (the geometry and the file format, unit-tested) and `Patches/CameraPersistPatch.cs` (the hooks).

- **Why the capital.** `PresentationStartupController` runs at every session start, a load included. `GetPositionToFocus`
  picks the capital, else a city, else an army, and the controller sends the camera there twice: in
  `SetPresentationStartupFlag` behind the loading screen (zoom 0.3), and in `OnGameStarted` (zoom 0.1).
- **Restore.** A postfix on each of the two asks the same `PresentationCameraController.FocusCameraAt` for the saved view.
  `FocusAt` only sets what the camera still has to travel, so the later call in the same frame replaces the game's.
- **Capture.** `CameraPersist.Tick` (main thread, ~4x a second) keeps the current view, because `Sandbox.Save` runs on the
  simulation thread and may not touch Unity objects. It starts at `OnGameStarted`, and waits while
  `PresentationCameraSequenceController.currentPlayingSequence` says a cinematic is playing.
- **One point is enough.** The camera's height and tilt follow from the zoom alone
  (`MercuryCameraMoverProfile.Altitude` / `CameraAngle`), and the focus puts the camera on the line from the given point
  back along the view direction. The point is taken on the plane y = 0, so it needs no terrain.
- **The save's time.** Save names are reused: `quick-save`, or the next free `auto-save` number, can be another game's, and
  a save overwritten without HAF leaves the old view file beside it. The file therefore carries the time the game wrote
  into the save's own metadata (`GameSaveMetadata::DateTime`), and a view is used only for the save with that time.
- **A load that was given up.** Its view is kept with the loaded game's `Sandbox.GameID`, and the restore compares that with
  the running game's, so the next new game does not open on it.

`bash tools/camera_view_game_drill.sh` runs all of this in Unity against the installed game's own assemblies
([Testing](Testing.md)).
