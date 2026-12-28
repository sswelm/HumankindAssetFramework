// CameraFreeRotate.cs — let the map camera turn all the way round and stay there (2026-12-28).
//
// WHY: the game's rotate keys turn the map about 30 degrees, and it springs back to north when the key is let go.
//
// HOW: no hook. The game's own camera mover has the switch: AbstractMercuryCameraMover.AutoResetRotation. With it
// off, the mover's ApplyAzimuthRotation skips both the clamp and the spring-back and wraps the angle at +-180.
//   • MAIN THREAD (Plugin.Update -> CameraFreeRotate.Tick), every frame, ALSO with the switch off: a switch flipped
//     while the game runs still has to give the mover back as the game made it.
//   • SWITCH: [Factory] FreeCameraRotation, off by default. SetEnabled is the F8 window's box.
//   • FACE NORTH: [Factory] CameraFaceNorthKey (Home), or the F8 window's button. It writes the mover's
//     resetRotationToDo, the amount the game's own "reset rotation" action writes; the mover then turns back smoothly.
//   • SWITCHING OFF WHILE TURNED: with the limit back on, the mover clamps the angle in ONE frame (measured on the
//     game's code: 153 -> 34 degrees, and the view jumps with it). So HAF first turns the map back and returns the
//     mover's switch only once the angle is inside the game's own limit.
//
// A new session makes a new mover with the game's own value; HAF takes each one over when it first sees it.
// CameraTurn below is the pure half (Tests/CameraFreeRotateTests.cs). Drill: tools/camera_view_game_drill.sh.
using System;
using BepInEx.Configuration;
using UnityEngine;

namespace HumankindAssetFramework
{
    internal static class CameraTurn
    {
        // The turn, in degrees, that brings a heading back to north the short way round: in (-180, 180].
        // The mover's own heading is in that range; a camera someone else moved reports 0..360.
        internal static float ToNorth(float yaw)
        {
            float d = -yaw % 360f;
            if (d > 180f) d -= 360f;
            else if (d <= -180f) d += 360f;
            return d;
        }

        // Whether the game's own limit can go back on without the one-frame clamp: the heading is inside it.
        internal static bool InsideLimit(float yaw, float limitDegrees) => Math.Abs(ToNorth(yaw)) <= limitDegrees;
    }

    internal static class CameraFreeRotate
    {
        const float FallbackLimit = 30f;   // the mover's MaxRotationDegTheorical as the game's code initialises it
        const float Idle = 0.5f;           // degrees: under this the mover's own turn back has run out

        // Main-thread state (Plugin.Update and the F8 window).
        static object held;        // the mover whose switch HAF holds off; null = the game's own behaviour everywhere
        static bool stock;         // that mover's AutoResetRotation before HAF touched it
        static bool northAsked;    // the F8 button, taken by the next Tick
        static int frame;

        internal static void BindSettings(ConfigFile config)
        {
            Plugin.FreeCameraRotation = config.Bind("Factory", "FreeCameraRotation", false,
                "Let the map camera turn all the way round with the game's rotate keys, and stay where it is turned " +
                "(the game turns about 30 degrees and springs back). false = the game's own behaviour (default). " +
                "The in-game HAF window (F8) can change this setting without a restart.");
            Plugin.CameraFaceNorthKey = config.Bind("Factory", "CameraFaceNorthKey", KeyCode.Home,
                "With FreeCameraRotation on: the key that turns the map camera back to north. None = no key " +
                "(the F8 window has a button).");
        }

        // The F8 window's button (main thread).
        internal static void AskNorth() => northAsked = true;

        // The F8 window's box (main thread). Returns whether the config write succeeded.
        internal static bool SetEnabled(bool on)
        {
            if (Plugin.FreeCameraRotation.Value == on) return true;
            bool saved = true;
            try { Plugin.FreeCameraRotation.Value = on; }
            catch (Exception ex)
            {
                saved = false;
                Plugin.Log.LogWarning("[Camera] could not save the free rotation setting to the config file: " + ex.Message);
            }
            Plugin.Log.LogInfo(on ? "[Camera] free map rotation: switched on" : "[Camera] free map rotation: switched off");
            return saved;
        }

        // ---------------- MAIN THREAD (Plugin.Update) ----------------
        internal static void Tick()
        {
            bool on = Plugin.FreeCameraRotation.Value;
            bool north = northAsked;
            northAsked = false;
            if (on && !north)
            {
                var key = Plugin.CameraFaceNorthKey.Value;
                north = key != KeyCode.None && Input.GetKeyDown(key);
            }
            if (!on && held == null) return;                       // the game's own camera: nothing to do
            // The mover is looked up every 15th frame; at once for a key press and while the map is turning back.
            if (on && !north && ++frame % 15 != 0) return;

            var mover = Mover();
            if (mover == null) { held = null; return; }            // no map (menu, loading): the next mover starts as the game made it
            if (!ReferenceEquals(mover, held))
            {
                held = null;                                       // the mover HAF held went with its session
                if (!on) return;
                stock = UniversalInject.MemberBool(mover, "AutoResetRotation", true);
                held = mover;
            }
            if (on)
            {
                if (UniversalInject.MemberBool(mover, "AutoResetRotation", false) && !UniversalInject.SetMember(mover, "AutoResetRotation", false))
                {
                    Plugin.LogOnceWarning("camera:freerotate", "[Camera] the game's AutoResetRotation is not the one HAF knows — the map camera keeps the game's own turn limit");
                    held = null;
                    return;
                }
                if (north && TryYaw(mover, out float yaw)) UniversalInject.SetMember(mover, "resetRotationToDo", CameraTurn.ToNorth(yaw));
                return;
            }
            // Switched off while HAF holds this mover: turn back first, then give the mover's switch back.
            if (!stock) { held = null; return; }                   // the game had it off itself: nothing to give back
            if (!TryYaw(mover, out float now)) return;
            if (CameraTurn.InsideLimit(now, UniversalInject.MemberFloat(mover, "MaxRotationDegTheorical", FallbackLimit)))
            {
                UniversalInject.SetMember(mover, "AutoResetRotation", true);   // from here the game's own spring-back finishes the turn
                held = null;
                return;
            }
            if (Math.Abs(UniversalInject.MemberFloat(mover, "resetRotationToDo", 0f)) < Idle)
                UniversalInject.SetMember(mover, "resetRotationToDo", CameraTurn.ToNorth(now));
        }

        static bool TryYaw(object mover, out float yaw)
        {
            yaw = 0f;
            var camera = UniversalInject.GetMember(mover, "Camera") as Camera;
            if (camera == null) return false;
            yaw = camera.transform.eulerAngles.y;
            return true;
        }

        // The map camera's mover, or null. The Unity comparison also refuses a controller that was destroyed.
        static object Mover()
        {
            var type = GameBinding.Presentation;
            var controller = type == null ? null : UniversalInject.CachedField(type, "PresentationCameraController")?.GetValue(null) as UnityEngine.Object;
            if (controller == null) return null;
            var mover = UniversalInject.GetMember(controller, "mercuryCameraMover") as UnityEngine.Object;
            return mover == null ? null : mover;
        }
    }
}
