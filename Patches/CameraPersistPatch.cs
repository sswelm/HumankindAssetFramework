// CameraPersistPatch.cs — bring back the map position and zoom a save was made at (2026-12-17).
//
// WHY: the game's save holds no camera. Every start of a session, a load included, runs PresentationStartupController:
// it picks the capital (else a city, else an army) and sends the camera there, once behind the loading screen
// (SetPresentationStartupFlag, zoom 0.3) and once as the game appears (OnGameStarted, zoom 0.1).
//
// HOW:
//   • MAIN THREAD (Plugin.Update -> CameraPersist.Tick): keep the current view, 4x a second, not during a cinematic.
//   • SAVE (Hk_SandboxSave, sim thread): write it to BepInEx/config/haf_state/camera/<saveName>.camera.
//   • LOAD (Hk_SandboxLoad, sim thread): read that file; the presentation does not exist yet.
//   • START (the two hooks below, main thread): right after each of the game's own two moves, ask the same method for
//     the saved view instead. A move only sets what the camera still has to travel, so the game's never shows.
//
// The file carries the time its save was made, which the save holds too (GameSaveMetadata::DateTime). Save names are
// reused ("quick-save", "auto-save 7"), and a save written without HAF leaves the old view file beside it: only the save
// the view was written with may use it. Docs: docs/Camera-Persistence.md.
using System;
using System.IO;
using System.Reflection;
using BepInEx;
using HarmonyLib;
using UnityEngine;

namespace HumankindAssetFramework
{
    // The move behind the loading screen, so the terrain around the saved view is what gets loaded.
    [HarmonyPatch]
    internal static class Hk_CameraStartupFocus
    {
        static MethodBase TargetMethod() => AccessTools.Method(GameBinding.PresentationStartupController, "SetPresentationStartupFlag");
        static void Postfix(object __instance)
        {
            try { CameraPersist.OnStartupFlag(__instance); } catch (Exception ex) { Plugin.Log.LogError("[Camera] startup hook: " + ex); }
        }
    }

    // The move as the game appears.
    [HarmonyPatch]
    internal static class Hk_CameraGameStarted
    {
        static MethodBase TargetMethod() => AccessTools.Method(GameBinding.PresentationStartupController, "OnGameStarted");
        static void Postfix()
        {
            try { CameraPersist.OnGameStarted(); } catch (Exception ex) { Plugin.Log.LogError("[Camera] game-started hook: " + ex); }
        }
    }

    internal static class CameraPersist
    {
        const int AllStartupFlags = 3;   // PresentationStartupFlags.All (Presentation | UI): the game moves the camera only then

        static readonly object gate = new object();
        // Both under `gate`: the save and load hooks run on the simulation thread.
        static CameraView live;      // the view now; what a save writes
        static CameraView pending;   // the view of the save being loaded, until the game has started
        static string pendingGame;   // Sandbox.GameID of that load
        // Main thread only.
        static bool running;         // from OnGameStarted until the presentation goes: before it the camera is the game's
        static int frame;

        static string Dir => Path.Combine(Paths.ConfigPath, "haf_state", "camera");
        internal static string FileFor(string save) => Path.Combine(Dir, FacingPersist.Sanitize(save) + ".camera");

        // ---------------- SAVE (simulation thread) ----------------
        internal static void OnSave(object storageContainerInfo)
        {
            if (!Plugin.PersistCameraView.Value) return;
            string name = UniversalInject.GetMember(storageContainerInfo, "Name")?.ToString();
            CameraView view; lock (gate) view = live;
            if (string.IsNullOrEmpty(name) || view == null) return;
            string made = SaveTime(storageContainerInfo);
            if (made == null) return;
            Directory.CreateDirectory(Dir);
            File.WriteAllText(FileFor(name), view.ForSave(made).Format() + "\n");
            Plugin.Diag($"[Camera] saved the map view -> '{name}.camera'");
        }

        // ---------------- LOAD (simulation thread) ----------------
        internal static void OnLoad(object sandbox, object storageContainerInfo)
        {
            lock (gate) { live = null; pending = null; }   // first, whatever follows: neither belongs to the game being loaded
            if (!Plugin.PersistCameraView.Value) return;
            string name = UniversalInject.GetMember(storageContainerInfo, "Name")?.ToString();
            if (string.IsNullOrEmpty(name)) return;
            string file = FileFor(name);
            if (!File.Exists(file)) { Plugin.Diag($"[Camera] no saved map view for '{name}' — the game opens on the capital"); return; }
            if (!CameraView.TryParse(File.ReadAllText(file), out var view)) { Plugin.Log.LogWarning($"[Camera] '{file}' is not readable as a map view — the game opens on the capital"); return; }
            if (view.Save != SaveTime(storageContainerInfo)) { Plugin.Diag($"[Camera] the map view beside '{name}' is of an earlier save — the game opens on the capital"); return; }
            string game = UniversalInject.GetMember(sandbox, "GameID")?.ToString();
            lock (gate) { pending = view; pendingGame = game; }
        }

        // The time the save was made, as text: the game writes it into every save. Null when the save has none.
        static string SaveTime(object storageContainerInfo)
        {
            var read = AccessTools.Method(storageContainerInfo.GetType(), "TryGetMetadata", new[] { typeof(string), typeof(string).MakeByRefType() });
            if (read == null) { Plugin.LogOnceWarning("camera:savetime", "[Camera] the game's save metadata is not as HAF knows it — map views are neither kept nor restored"); return null; }
            var args = new object[] { "GameSaveMetadata::DateTime", null };
            return (bool)read.Invoke(storageContainerInfo, args) && !string.IsNullOrEmpty((string)args[1]) ? (string)args[1] : null;
        }

        // ---------------- START (main thread) ----------------
        internal static void OnStartupFlag(object startupController)
        {
            if (UniversalInject.MemberInt(startupController, "startupFlags", 0) == AllStartupFlags) Restore();
        }

        internal static void OnGameStarted()
        {
            var restored = Restore();
            lock (gate) { live = restored; pending = null; }   // restored: a save before the next Tick still has a view
            running = true;
            if (restored != null) Plugin.Diag("[Camera] restored the saved map view");
        }

        // Returns the view it asked the camera for, or null when the game's own opening view stays.
        static CameraView Restore()
        {
            CameraView view; string loaded; lock (gate) { view = pending; loaded = pendingGame; }
            if (view == null || !Plugin.PersistCameraView.Value) return null;
            // A load that never got this far leaves `pending` behind: the next new game must not open on it.
            string game = GameBinding.Sandbox == null ? null : UniversalInject.CachedField(GameBinding.Sandbox, "GameID")?.GetValue(null) as string;
            if (string.IsNullOrEmpty(game) || loaded != game) { Plugin.Diag("[Camera] the saved map view is of another game — not applied"); return null; }
            var controller = Controller("PresentationCameraController");
            if (controller == null) return null;
            var focus = AccessTools.Method(controller.GetType(), "FocusCameraAt", new[] { typeof(Vector3), typeof(Vector2), typeof(float), typeof(float) });
            if (focus == null) { Plugin.LogOnceWarning("camera:focus", "[Camera] the game's FocusCameraAt is not the one HAF knows — the saved map view cannot be restored"); return null; }
            focus.Invoke(controller, new object[] { view.Point, new Vector2(0.5f, 0.5f), view.Zoom, 0f });   // 0 = at once
            return view;
        }

        // ---------------- MAIN THREAD (Plugin.Update) ----------------
        internal static void Tick()
        {
            if (!running || ++frame % 15 != 0) return;   // ~4x a second
            var controller = Controller("PresentationCameraController");
            if (controller == null) { running = false; lock (gate) live = null; return; }   // the session ended
            // A cinematic (wonder, nuclear strike, end of game) moves the camera itself: keep the player's last view.
            if (UniversalInject.MemberInt(Controller("PresentationCameraSequenceController"), "currentPlayingSequence", -1) >= 0) return;
            var mover = UniversalInject.GetMember(controller, "mercuryCameraMover");
            var camera = UniversalInject.GetMember(mover, "Camera") as Camera;
            if (camera == null || !UniversalInject.TryMemberFloat(mover, "ZoomRatio", out float zoom)) return;
            var t = camera.transform;
            if (CameraView.TryFromCamera(t.position, t.forward, zoom, out var view)) lock (gate) live = view;
        }

        // One of Presentation's static controllers. The Unity comparison also refuses one that was destroyed.
        static object Controller(string field)
        {
            var type = GameBinding.Presentation;
            var o = type == null ? null : UniversalInject.CachedField(type, field)?.GetValue(null) as UnityEngine.Object;
            return o == null ? null : o;
        }
    }
}
