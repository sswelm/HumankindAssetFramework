// CameraPersistPatch.cs — bring back the map position and zoom a save was made at (2026-12-17), and with free map
// rotation on (Patches/CameraFreeRotate.cs) the heading too (2026-12-28).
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
        static void Prefix(object __instance, object __0)
        {
            try { CameraPersist.BeforeStartupFlag(__instance, Convert.ToInt32(__0)); }
            catch (Exception ex) { Plugin.Log.LogError("[Camera] before startup focus: " + ex); }
        }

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
        static void Prefix()
        {
            try { CameraPersist.BeforeOpeningFocus(); }
            catch (Exception ex) { Plugin.Log.LogError("[Camera] before game-started focus: " + ex); }
        }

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

        // The sessions, the generation and the lock that guards them: Patches/CameraSessions.cs (no hook, no file and
        // no game type in it, so Tests/CameraPersistTests.cs drives it). The setting is read through the delegate, at
        // the moments and under the lock it was read at when these lines stood here.
        [ProcessLived("weak keys scope each camera view to its Sandbox")]
        static readonly CameraSessions views = new CameraSessions(() => Plugin.PersistCameraView.Value);
        // Main-thread sampling state.
        static CameraSessions.Session running;
        static int frame;

        // SaveGameSaveDescriptor runs synchronously inside Sandbox.Save. Keep the capture on that thread and discard it
        // in the outer hook's finalizer on success or failure.
        [ThreadStatic] static CameraSessions.Capture saving;

        static string Dir => Path.Combine(Paths.ConfigPath, "haf_state", "camera");
        internal static string FileFor(string save) => Path.Combine(Dir, FacingPersist.Sanitize(save) + ".camera");

        internal static ConfigEntry<bool> BindSetting(ConfigFile config)
        {
            var entry = config.Bind("Factory", "PersistCameraView", true,
                "Keep the map position, zoom and (with FreeCameraRotation) heading of each save in a HAF side-file " +
                "(BepInEx/config/haf_state/camera/<save>.camera), and open the save there. " +
                "Never touches the standard save. true = on (default). " +
                "The in-game HAF window (F8) can change this setting without a restart.");
            entry.SettingChanged += (_, __) => views.Invalidate();
            return entry;
        }

        // ---------------- SAVE (simulation thread) ----------------
        internal static void BeginSave(object sandbox)
        {
            var capture = views.CaptureFor(sandbox, Plugin.FreeCameraRotation.Value);
            if (capture != null) saving = capture;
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
            if (!views.MayPublish(capture)) return;
            string name = UniversalInject.GetMember(storageContainerInfo, "Name") as string;
            if (string.IsNullOrEmpty(name)) return;
            Directory.CreateDirectory(Dir);
            string file = FileFor(name);
            string staged = file + "." + Guid.NewGuid().ToString("N") + ".tmp";
            try
            {
                File.WriteAllText(staged, capture.View.ForSave(capture.Identity).Format() + "\n");
                // A save that began before a toggle must not publish after it: the move runs under the lock the toggle takes.
                if (!views.Publish(capture, () =>
                    {
                        if (File.Exists(file)) File.Replace(staged, file, null);
                        else File.Move(staged, file);
                    })) return;
            }
            finally { File.Delete(staged); }
            Plugin.Diag($"[Camera] saved the map view -> '{name}.camera'");
        }

        // ---------------- LOAD (simulation thread) ----------------
        // The game's earlier session is dropped first, then the side-file is read, and only a view makes a session
        // (CameraSessions.Load keeps that order).
        internal static void OnLoad(object sandbox, object storageContainerInfo)
            => views.Load(sandbox, () => ViewToOpen(sandbox, storageContainerInfo));

        // The view the side-file gives this load, or null with the reason in the log.
        static CameraView ViewToOpen(object sandbox, object storageContainerInfo)
        {
            if (!Plugin.PersistCameraView.Value) return null;
            string name = UniversalInject.GetMember(storageContainerInfo, "Name") as string;
            if (string.IsNullOrEmpty(name)) return null;
            string file = FileFor(name);
            if (!File.Exists(file)) { Plugin.Diag($"[Camera] no saved map view for '{name}' — the game opens on the capital"); return null; }
            var view = ViewForLoad(File.ReadAllText(file), storageContainerInfo, sandbox, out bool unreadable);
            if (unreadable) { Plugin.Log.LogWarning($"[Camera] '{file}' is not readable as a map view — the game opens on the capital"); return null; }
            if (view == null) Plugin.Diag($"[Camera] the map view beside '{name}' belongs to a different save");
            return view;
        }

        /// <summary>The map view a side-file gives the save being loaded, or null: the file is not a map view
        /// (`unreadable`), or it was written for another save - another storage slot, or the same name over another
        /// campaign or an older write of it (an autosave rotation, a new campaign saved under an old name).
        /// </summary>
        internal static CameraView ViewForLoad(string fileText, object storageContainerInfo, object sandbox, out bool unreadable)
        {
            unreadable = !CameraView.TryParse(fileText, out var view);
            if (unreadable) return null;
            // Sandbox sets LastAutoSave to the selected descriptor before deserializing a saved campaign.
            var descriptor = UniversalInject.GetMember(sandbox, "LastAutoSave");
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
        internal static void BeforeStartupFlag(object startupController, int flag)
        {
            if ((UniversalInject.MemberInt(startupController, "startupFlags", 0) | flag) == AllStartupFlags)
                BeforeOpeningFocus();
        }

        internal static void BeforeOpeningFocus()
        {
            if (Plugin.PersistCameraView.Value && views.PendingFor(CurrentSandbox()) != null) return;
            // A new mover can inherit a turned camera. Set north before the game's focus uses that heading
            // to calculate the camera position, including the first focus behind the loading screen.
            var mover = UniversalInject.GetMember(Controller("PresentationCameraController"), "mercuryCameraMover");
            CameraFreeRotate.Face(mover, 0f);
        }

        internal static void OnStartupFlag(object startupController)
        {
            if (UniversalInject.MemberInt(startupController, "startupFlags", 0) != AllStartupFlags) return;
            Restore(views.PendingFor(CurrentSandbox()));   // no session, or none pending: null, and Restore leaves the game's own view
        }

        internal static void OnGameStarted()
        {
            var sandbox = CurrentSandbox();
            CameraView view = null;
            long generation = 0;
            running = sandbox == null ? null : views.Start(sandbox, out view, out generation);
            if (running == null) return;
            frame = 0;
            var restored = Restore(view);
            // A save before the next Tick still has the restored view if the setting stayed enabled.
            views.SetLive(running, restored, generation);
            if (restored != null) Plugin.Diag("[Camera] restored the saved map view");
        }

        // Returns the view it asked the camera for, or null when the game's own opening view stays.
        static CameraView Restore(CameraView view)
        {
            if (view == null || !Plugin.PersistCameraView.Value) return null;
            var controller = Controller("PresentationCameraController");
            if (controller == null) return null;
            var mover = UniversalInject.GetMember(controller, "mercuryCameraMover");
            var focus = AccessTools.Method(controller.GetType(), "FocusCameraAt", new[] { typeof(Vector3), typeof(Vector2), typeof(float), typeof(float) });
            if (focus == null) { Plugin.LogOnceWarning("camera:focus", "[Camera] the game's FocusCameraAt is not the one HAF knows — the saved map view cannot be restored"); return null; }
            // The heading first: the game's FocusAt works out the camera's place from the heading the mover has NOW.
            // Without free rotation the game's own camera springs back to north, so the view opens straight.
            if (!CameraFreeRotate.Face(mover, view.Yaw)) view = view.Straight();
            focus.Invoke(controller, new object[] { view.Point, new Vector2(0.5f, 0.5f), view.Zoom, 0f });   // 0 = at once
            return view;
        }

        // ---------------- MAIN THREAD (Plugin.Update) ----------------
        internal static void Tick()
        {
            if (running == null || ++frame % 15 != 0) return;   // ~4x a second at 60 FPS
            if (!views.TryGeneration(out long generation)) return;
            var sandbox = CurrentSandbox();
            var controller = Controller("PresentationCameraController");
            if (controller == null || sandbox == null || !views.TryGet(sandbox, out var session) || session != running)
            {
                running = null;
                return;
            }
            // A cinematic (wonder, nuclear strike, end of game) moves the camera itself: keep the player's last view.
            if (CameraFreeRotate.SequencePlaying()) return;
            var mover = UniversalInject.GetMember(controller, "mercuryCameraMover");
            var camera = UniversalInject.GetMember(mover, "Camera") as Camera;
            if (camera == null || !UniversalInject.TryMemberFloat(mover, "ZoomRatio", out float zoom)) return;
            var t = camera.transform;
            if (!CameraView.TryFromCamera(t.position, t.forward, zoom, out var view)) return;
            // Without free rotation the game's camera is on its way back to north whenever it is turned: a heading caught
            // in that swing is not a view the player chose.
            if (!Plugin.FreeCameraRotation.Value) view = view.Straight();
            views.SetLive(session, view, generation);
        }

        // The F8 window's box (main thread). Returns whether the config write succeeded.
        internal static bool SetEnabled(bool on)
        {
            if (Plugin.PersistCameraView.Value == on) return true;
            // BepInEx sets the value and writes the file before notifying listeners. Invalidate first so a failed
            // write still drops earlier captures. Keep the config write outside the sessions' lock (CameraSessions.viewLock).
            views.Invalidate();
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
        internal static object Controller(string field)
        {
            var type = GameBinding.Presentation;
            var o = type == null ? null : UniversalInject.CachedField(type, field)?.GetValue(null) as UnityEngine.Object;
            return o == null ? null : o;
        }
    }
}
