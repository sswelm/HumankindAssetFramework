// CameraFreeRotate.cs — let the map camera turn all the way round and stay there (2026-12-28).
//
// WHY: the game's rotate keys turn the map about 30 degrees, and it springs back to north when the key is let go.
//
// HOW: the game's own camera mover has the switch: AbstractMercuryCameraMover.AutoResetRotation. With it off, the
// mover's ApplyAzimuthRotation skips both the clamp and the spring-back, and wraps the angle at +-180 when it turns.
// The turning needs no hook; the one hook here is for the game's cinematics (below).
//   • MAIN THREAD (Plugin.Update -> CameraFreeRotate.Tick), every frame, ALSO with the switch off: a switch flipped
//     while the game runs still has to give the mover back as the game made it.
//   • SWITCH: [Factory] FreeCameraRotation, ON by default (user, 2026-12-28, after seeing it in the game: "keep it on
//     by default, make it ... disablable with the config file"). SetEnabled is the F8 window's box.
//   • FACE NORTH: the game's own "reset rotation" key keeps working (R in the user's game, seen 2026-12-28). HAF adds
//     the F8 window's button and an optional key of its own, [Factory] CameraFaceNorthKey (None by default). Both write
//     the mover's resetRotationToDo, the amount the game's action writes; the mover then turns back smoothly.
//   • SWITCHING OFF WHILE TURNED: with the limit back on, the mover clamps the angle in ONE frame (measured on the
//     game's code: 153 -> 34 degrees, and the view jumps with it). So HAF first turns the map back and returns the
//     mover's switch only once the angle is inside the game's own limit.
//
//   • CINEMATICS (Hk_CameraSequenceStart, a prefix on CameraSequenceExecuter.StartSequence): the game works out a
//     cinematic's pans for a camera that faces north (CameraSequenceActionProgress_PanOver.GetPanPositions passes
//     heading zero; PanOverSettlement reveals districts by world x). So before a cinematic starts the map is put
//     facing north and the mover is the game's own for its length; when it ends HAF takes the mover again and turns
//     back to the heading the player had. Found by the review of 2026-12-28, in the game's code; not seen in the game.
//
// A new session makes a new mover with the game's own value; HAF takes each one over when it first sees it.
// A LOADED SAVE'S HEADING (CameraPersist.Restore -> Face): the mover is taken over at once, not at the next 15th
// frame, because with the game's limit on the mover's first update clamps the heading.
// CameraTurn below is the pure half (Tests/CameraFreeRotateTests.cs). Drill: tools/camera_view_game_drill.sh.
using System;
using System.Reflection;
using BepInEx.Configuration;
using HarmonyLib;
using UnityEngine;

namespace HumankindAssetFramework
{
    // Before the game starts a cinematic: its pans are worked out for a camera that faces north.
    [HarmonyPatch]
    internal static class Hk_CameraSequenceStart
    {
        static MethodBase TargetMethod() => AccessTools.Method(GameBinding.CameraSequenceExecuter, "StartSequence");
        static void Prefix()
        {
            try { CameraFreeRotate.OnSequenceStart(); } catch (Exception ex) { Plugin.Log.LogError("[Camera] sequence hook: " + ex); }
        }
    }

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

        // The turn, in degrees, from one heading to another the short way round.
        internal static float Between(float from, float to) => ToNorth(from - to);

        // Whether the game's own limit can go back on without the one-frame clamp: the heading is inside it.
        internal static bool InsideLimit(float yaw, float limitDegrees) => Math.Abs(ToNorth(yaw)) <= limitDegrees;
    }

    internal static class CameraFreeRotate
    {
        const float FallbackLimit = 30f;   // the mover's MaxRotationDegTheorical as the game's code initialises it
        const float Idle = 0.5f;           // degrees: under this the mover's own turn back has run out

        // Main-thread state (Plugin.Update, the F8 window, and the presentation's own hooks: a load's Face, a cinematic's start).
        static object held;        // the mover whose switch HAF holds off; null = the game's own behaviour everywhere
        static bool stock;         // that mover's AutoResetRotation before HAF touched it
        static bool northAsked;    // the F8 button, taken by the next Tick
        static bool sequence;      // a cinematic plays: the held mover is the game's own for its length
        static float resume;       // the heading to turn back to when it ends
        static bool returning;     // switched off while turned: HAF asked for the turn back and still holds the mover
        static int frame;

        internal static void BindSettings(ConfigFile config)
        {
            Plugin.FreeCameraRotation = config.Bind("Factory", "FreeCameraRotation", true,
                "Let the map camera turn all the way round with the game's rotate keys, and stay where it is turned " +
                "(the game itself turns about 30 degrees and springs back). true = on (default); " +
                "false = the game's own behaviour. " +
                "The in-game HAF window (F8) can change this setting without a restart.");
            Plugin.CameraFaceNorthKey = config.Bind("Factory", "CameraFaceNorthKey", KeyCode.None,
                "With FreeCameraRotation on: a second key that turns the map camera back to north, beside the game's own " +
                "reset rotation key. None = no second key (default; the F8 window has a button).");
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
            // The mover is looked up every 15th frame; at once for a key press and while the map is turning back
            // (also when the switch came on again during that turn: the turn has to stop now, not 15 frames on).
            if (on && !north && !returning && ++frame % 15 != 0) return;

            var mover = Mover();
            if (mover == null) { held = null; return; }            // no map (menu, loading): the next mover starts as the game made it
            if (!ReferenceEquals(mover, held)) { held = null; sequence = false; returning = false; }   // the mover HAF held went with its session
            if (sequence)
            {
                if (SequencePlaying()) return;                     // the game's own camera for the length of the cinematic
                sequence = false;
                if (on && Take(mover) && TryYaw(mover, out float after))
                    UniversalInject.SetMember(mover, "resetRotationToDo", CameraTurn.Between(after, resume));   // back to the heading the player had
                if (on) return;
            }
            if (on)
            {
                if (!Take(mover)) return;
                if (returning)
                {
                    // Switched on again while the map was turning back: the turn still owed is dropped, the camera
                    // stays where it has got to.
                    returning = false;
                    UniversalInject.SetMember(mover, "resetRotationToDo", 0f);
                }
                if (north && (!TryYaw(mover, out float yaw) || !UniversalInject.SetMember(mover, "resetRotationToDo", CameraTurn.ToNorth(yaw))))
                    Plugin.LogOnceWarning("camera:north", "[Camera] the game's camera members are not the ones HAF knows — HAF's face north does nothing (the game's own reset rotation key is not affected)");
                return;
            }
            if (held == null) return;                              // off, and this mover was never HAF's
            // Switched off while HAF holds this mover: turn back first, then give the mover's switch back.
            if (!stock) { held = null; returning = false; return; }   // the game had it off itself: nothing to give back
            if (!TryYaw(mover, out float now)
                || CameraTurn.InsideLimit(now, UniversalInject.MemberFloat(mover, "MaxRotationDegTheorical", FallbackLimit)))
            {
                GiveBack(mover);                                   // inside the limit the game's own spring-back finishes the turn
                return;
            }
            returning = true;
            if (Math.Abs(UniversalInject.MemberFloat(mover, "resetRotationToDo", 0f)) < Idle
                && !UniversalInject.SetMember(mover, "resetRotationToDo", CameraTurn.ToNorth(now)))
            {
                // The turn back cannot be asked for. A mover held free for good would be worse than the one-frame clamp.
                Plugin.LogOnceWarning("camera:giveback", "[Camera] the game's resetRotationToDo is not the one HAF knows — the map snaps back to the game's turn limit instead of turning back");
                GiveBack(mover);
            }
        }

        static void GiveBack(object mover)
        {
            UniversalInject.SetMember(mover, "AutoResetRotation", true);
            held = null;
            returning = false;
        }

        // Hold this mover's own switch off, remembering what the game had set. False = the game's member is not the one
        // HAF knows: the mover is left alone, with the game's own turn limit.
        static bool Take(object mover)
        {
            if (!(UniversalInject.GetMember(mover, "AutoResetRotation") is bool auto)
                || (auto && !UniversalInject.SetMember(mover, "AutoResetRotation", false)))
            {
                Plugin.LogOnceWarning("camera:freerotate", "[Camera] the game's AutoResetRotation is not the one HAF knows — the map camera keeps the game's own turn limit");
                held = null;
                return false;
            }
            if (!ReferenceEquals(mover, held)) { stock = auto; held = mover; sequence = false; returning = false; }
            return true;
        }

        // The game is about to start a cinematic (Hk_CameraSequenceStart, main thread, before the first pan is worked
        // out). Only a mover HAF holds is touched: the map faces north at once, and the mover's switch is the game's
        // own until Tick sees the cinematic end. A second cinematic straight after the first keeps the first heading.
        internal static void OnSequenceStart()
        {
            if (held == null || sequence) return;
            var mover = Mover();
            if (mover == null || !ReferenceEquals(mover, held) || !TryYaw(mover, out float yaw)) return;
            if (!SetHeading(mover, 0f)) return;
            resume = -CameraTurn.ToNorth(yaw);
            UniversalInject.SetMember(mover, "AutoResetRotation", stock);
            sequence = true;
        }

        static bool SequencePlaying()
            => UniversalInject.MemberInt(CameraPersist.Controller("PresentationCameraSequenceController"), "currentPlayingSequence", -1) >= 0;

        // A loaded save's heading (main thread, CameraPersist.Restore, before its focus request). False = free rotation
        // is off, or the mover is not HAF's to turn: nothing is touched and the view opens facing north.
        internal static bool Face(object mover, float yaw)
        {
            return Plugin.FreeCameraRotation.Value && mover != null && Take(mover) && SetHeading(mover, yaw);
        }

        // The heading, at once: the mover's own and the camera's together (the mover reads the camera's back at its next
        // update). The camera turns about itself, so this is for a moment when the view is about to be placed anyway.
        static bool SetHeading(object mover, float yaw)
        {
            var camera = UniversalInject.GetMember(mover, "Camera") as Camera;
            if (camera == null || !(UniversalInject.GetMember(mover, "theoricalCameraEulerAngles") is Vector3 own)) return false;
            own.y = yaw;
            if (!UniversalInject.SetMember(mover, "theoricalCameraEulerAngles", own)) return false;
            var t = camera.transform;
            t.eulerAngles = new Vector3(t.eulerAngles.x, yaw, 0f);
            UniversalInject.SetMember(mover, "resetRotationToDo", 0f);   // a turn back still owed belongs to the view before the load
            return true;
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
