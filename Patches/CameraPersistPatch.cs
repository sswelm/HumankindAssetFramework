// CameraPersistPatch.cs — bring back the map position and zoom a save was made at (2026-12-17).
//
// WHY: the game's save holds no camera. Every start of a session, a load included, runs PresentationStartupController:
// it picks the capital (else a city, else an army) and sends the camera there, once behind the loading screen
// (SetPresentationStartupFlag, zoom 0.3) and once as the game appears (OnGameStarted, zoom 0.1).
//
// HOW:
//   • MAIN THREAD (Plugin.Update -> CameraPersist.Tick): sample the view every 15 frames outside cinematics.
//   • SAVE (Hk_SandboxSave, sim thread): write it to BepInEx/config/haf_state/camera/<saveName>.camera.
//   • LOAD (Hk_SandboxLoad, sim thread): read that file; the presentation does not exist yet.
//   • START (main thread): replace each of the game's two opening focus requests before the camera moves.
//   • SWITCH: [Factory] PersistCameraView, read at every one of the above. SetEnabled is the F8 window's box.
//
// The save descriptor's campaign GUID and full timestamp identify the save even when its name is reused.
// Docs: docs/Camera-Persistence.md.
using System;
using System.Globalization;
using System.IO;
using System.Reflection;
using BepInEx;
using BepInEx.Configuration;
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

    [HarmonyPatch]
    internal static class Hk_CameraSaveDescriptor
    {
        static MethodBase TargetMethod() => AccessTools.Method(GameBinding.SaveHelper, "SaveGameSaveDescriptor");

        static void Postfix(object __2)
        {
            try { CameraPersist.OnDescriptorWritten(__2); }
            catch (Exception ex) { Plugin.Log.LogError("[Camera] save descriptor hook: " + ex); }
        }
    }

    internal static class CameraPersist
    {
        const int AllStartupFlags = 3;   // PresentationStartupFlags.All (Presentation | UI): the game moves the camera only then

        sealed class SessionView
        {
            internal CameraView Live;
            internal long LiveGeneration;
            internal CameraView Pending;
        }

        sealed class SaveCapture
        {
            internal readonly CameraView View;
            internal readonly long Generation;
            internal string Identity;

            internal SaveCapture(CameraView view, long generation)
            {
                View = view;
                Generation = generation;
            }
        }

        // A reload starts a fresh Sandbox even when it has the same campaign GUID. Weak keys let abandoned loads expire.
        [ProcessLived("weak keys scope each camera view to its Sandbox")]
        static readonly WeakKeyed<SessionView> sessions = new WeakKeyed<SessionView>();
        // Protects SessionView fields and serializes config invalidation with sidecar publication.
        static readonly object viewLock = new object();
        static long captureGeneration;
        // Main-thread sampling state.
        static SessionView running;
        static int frame;

        // SaveGameSaveDescriptor runs synchronously inside Sandbox.Save. Keep the capture on that thread and discard it
        // in the outer hook's finalizer on success or failure.
        [ThreadStatic] static SaveCapture saving;

        static string Dir => Path.Combine(Paths.ConfigPath, "haf_state", "camera");
        internal static string FileFor(string save) => Path.Combine(Dir, FacingPersist.Sanitize(save) + ".camera");

        internal static ConfigEntry<bool> BindSetting(ConfigFile config)
        {
            var entry = config.Bind("Factory", "PersistCameraView", true,
                "Keep the map position and zoom of each save in a HAF side-file " +
                "(BepInEx/config/haf_state/camera/<save>.camera), and open the save there. " +
                "Never touches the standard save. true = on (default). " +
                "The in-game HAF window (F8) can change this setting without a restart.");
            entry.SettingChanged += (_, __) => InvalidateCaptures();
            return entry;
        }

        static void InvalidateCaptures()
        {
            lock (viewLock) captureGeneration++;
        }

        // ---------------- SAVE (simulation thread) ----------------
        internal static void BeginSave(object sandbox)
        {
            lock (viewLock)
            {
                if (!Plugin.PersistCameraView.Value || !sessions.TryGetValue(sandbox, out var session)) return;
                if (session.Live != null && session.LiveGeneration == captureGeneration)
                    saving = new SaveCapture(session.Live, captureGeneration);
            }
        }

        internal static void OnDescriptorWritten(object descriptor)
        {
            if (saving != null) saving.Identity = SaveIdentity(descriptor);
        }

        internal static void EndSave() => saving = null;

        internal static void OnSave(object storageContainerInfo)
        {
            var capture = saving;
            if (capture?.Identity == null) return;
            lock (viewLock)
                if (!CanPublish(capture)) return;
            string name = UniversalInject.GetMember(storageContainerInfo, "Name") as string;
            if (string.IsNullOrEmpty(name)) return;
            Directory.CreateDirectory(Dir);
            string file = FileFor(name);
            string staged = file + "." + Guid.NewGuid().ToString("N") + ".tmp";
            try
            {
                File.WriteAllText(staged, capture.View.ForSave(capture.Identity).Format() + "\n");
                lock (viewLock)
                {
                    if (!CanPublish(capture)) return;
                    if (File.Exists(file)) File.Replace(staged, file, null);
                    else File.Move(staged, file);
                }
            }
            finally { File.Delete(staged); }
            Plugin.Diag($"[Camera] saved the map view -> '{name}.camera'");
        }

        // Caller holds viewLock. A save that began before a toggle must not publish after it.
        static bool CanPublish(SaveCapture capture) =>
            Plugin.PersistCameraView.Value && capture.Generation == captureGeneration;

        // ---------------- LOAD (simulation thread) ----------------
        internal static void OnLoad(object sandbox, object storageContainerInfo)
        {
            sessions.Remove(sandbox);
            if (!Plugin.PersistCameraView.Value) return;
            string name = UniversalInject.GetMember(storageContainerInfo, "Name") as string;
            if (string.IsNullOrEmpty(name)) return;
            string file = FileFor(name);
            if (!File.Exists(file)) { Plugin.Diag($"[Camera] no saved map view for '{name}' — the game opens on the capital"); return; }
            // Sandbox sets LastAutoSave to the selected descriptor before deserializing a saved campaign.
            var view = ViewForLoad(File.ReadAllText(file), storageContainerInfo, UniversalInject.GetMember(sandbox, "LastAutoSave"), out bool unreadable);
            if (unreadable) { Plugin.Log.LogWarning($"[Camera] '{file}' is not readable as a map view — the game opens on the capital"); return; }
            if (view == null)
            {
                Plugin.Diag($"[Camera] the map view beside '{name}' belongs to a different save");
                return;
            }
            var session = sessions.GetValue(sandbox, _ => new SessionView());
            lock (viewLock) session.Pending = view;
        }

        /// <summary>The map view a side-file gives the save being loaded, or null: the file is not a map view
        /// (`unreadable`), or it was written for another save - another storage slot, or the same name over another
        /// campaign or an older write of it (an autosave rotation, a new campaign saved under an old name).
        /// `descriptor` is the save's descriptor (Sandbox.LastAutoSave), read by its GUID, DateTime and
        /// StorageContainerInfo members.</summary>
        internal static CameraView ViewForLoad(string fileText, object storageContainerInfo, object descriptor, out bool unreadable)
        {
            unreadable = !CameraView.TryParse(fileText, out var view);
            if (unreadable) return null;
            if (!storageContainerInfo.Equals(UniversalInject.GetMember(descriptor, "StorageContainerInfo"))) return null;
            return view.Save == SaveIdentity(descriptor) ? view : null;
        }

        // The descriptor preserves ticks in both save formats. The menu metadata drops fractional seconds.
        internal static string SaveIdentity(object descriptor)
        {
            if (!(UniversalInject.GetMember(descriptor, "GUID") is Guid campaign) || campaign == Guid.Empty
                || !(UniversalInject.GetMember(descriptor, "DateTime") is DateTime written) || written == default)
                return null;
            return campaign.ToString("N") + ":" + written.ToBinary().ToString(CultureInfo.InvariantCulture);
        }

        // ---------------- START (main thread) ----------------
        internal static void OnStartupFlag(object startupController)
        {
            if (UniversalInject.MemberInt(startupController, "startupFlags", 0) != AllStartupFlags) return;
            var sandbox = CurrentSandbox();
            if (!sessions.TryGetValue(sandbox, out var session)) return;
            CameraView view;
            lock (viewLock) view = session.Pending;
            Restore(view);
        }

        internal static void OnGameStarted()
        {
            var sandbox = CurrentSandbox();
            running = sandbox == null ? null : sessions.GetValue(sandbox, _ => new SessionView());
            if (running == null) return;
            frame = 0;
            CameraView view;
            long generation;
            lock (viewLock)
            {
                generation = captureGeneration;
                view = running.Pending;
                running.Pending = null;
            }
            var restored = Restore(view);
            // A save before the next Tick still has the restored view if the setting stayed enabled.
            lock (viewLock)
            {
                running.Live = restored;
                running.LiveGeneration = generation;
            }
            if (restored != null) Plugin.Diag("[Camera] restored the saved map view");
        }

        // Returns the view it asked the camera for, or null when the game's own opening view stays.
        static CameraView Restore(CameraView view)
        {
            if (view == null || !Plugin.PersistCameraView.Value) return null;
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
            if (running == null || ++frame % 15 != 0) return;   // ~4x a second at 60 FPS
            long generation;
            lock (viewLock)
            {
                if (!Plugin.PersistCameraView.Value) return;
                generation = captureGeneration;
            }
            var sandbox = CurrentSandbox();
            var controller = Controller("PresentationCameraController");
            if (controller == null || sandbox == null || !sessions.TryGetValue(sandbox, out var session) || session != running)
            {
                running = null;
                return;
            }
            // A cinematic (wonder, nuclear strike, end of game) moves the camera itself: keep the player's last view.
            if (UniversalInject.MemberInt(Controller("PresentationCameraSequenceController"), "currentPlayingSequence", -1) >= 0) return;
            var mover = UniversalInject.GetMember(controller, "mercuryCameraMover");
            var camera = UniversalInject.GetMember(mover, "Camera") as Camera;
            if (camera == null || !UniversalInject.TryMemberFloat(mover, "ZoomRatio", out float zoom)) return;
            var t = camera.transform;
            if (!CameraView.TryFromCamera(t.position, t.forward, zoom, out var view)) return;
            lock (viewLock)
            {
                session.Live = view;
                session.LiveGeneration = generation;
            }
        }

        // The F8 window's box (main thread). Returns whether the config write succeeded.
        internal static bool SetEnabled(bool on)
        {
            if (Plugin.PersistCameraView.Value == on) return true;
            // BepInEx sets the value and writes the file before notifying listeners. Invalidate first so a failed
            // write still drops earlier captures. Keep the config write outside viewLock.
            InvalidateCaptures();
            bool saved = true;
            try { Plugin.PersistCameraView.Value = on; }
            catch (Exception ex)
            {
                saved = false;
                Plugin.Log.LogWarning("[Camera] could not save the camera setting to the config file: " + ex.Message);
            }
            Plugin.Log.LogInfo(on ? "[Camera] map view per save: switched on" : "[Camera] map view per save: switched off");
            return saved;
        }

        static object CurrentSandbox()
        {
            var manager = GameBinding.SandboxManager;
            return manager == null ? null : UniversalInject.CachedField(manager, "Sandbox")?.GetValue(null);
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
