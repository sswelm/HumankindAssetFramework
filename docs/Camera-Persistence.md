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

The file contains one line with the save identity, the centre point's `x` and `z` coordinates, and the zoom ratio
from 0 (closest) to 1 (farthest). Deleting the file makes that save open on the capital again.
Sidecars written by the earlier preview used a timestamp with one-second precision. Saving again replaces them
with the current format.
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
- **Capture.** `CameraPersist.Tick` samples the view every 15 frames on the main thread. `Sandbox.Save` runs on the
  simulation thread. Sampling starts at `OnGameStarted` and pauses while
  `PresentationCameraSequenceController.currentPlayingSequence` says a cinematic is playing.
- **One point is enough.** The camera's height and tilt follow from the zoom alone
  (`MercuryCameraMoverProfile.Altitude` / `CameraAngle`), and the focus puts the camera on the line from the given point
  back along the view direction. The point is taken on the plane y = 0, so it needs no terrain.
- **Save identity.** The sidecar uses the campaign GUID and full timestamp from the serialized save descriptor. The
  full timestamp distinguishes overwrites within the same second. HAF captures the view at the start of the save and
  replaces the sidecar after the game's save call completes.
- **Session ownership.** A reload creates its own sandbox, even within the same campaign. Each sandbox owns its
  captured and pending views, so an abandoned load or the previous presentation can't supply the next session's view.

`bash tools/camera_view_game_drill.sh` runs all of this in Unity against the installed game's own assemblies
([Testing](Testing.md)).
