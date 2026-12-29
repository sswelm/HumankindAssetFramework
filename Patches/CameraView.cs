// CameraView.cs — the map view a save was made in: the point on the map at the centre of the screen, the zoom, and
// (since 2026-12-28, for free map rotation) the heading.
// Pure (no hook, no game type), so Tests/CameraViewTests.cs can hold the file format and the geometry. The hooks that
// capture and restore it are in CameraPersistPatch.cs.
using System;
using System.Globalization;
using UnityEngine;

namespace HumankindAssetFramework
{
    internal sealed class CameraView
    {
        internal readonly string Save;    // campaign GUID and exact timestamp from the save descriptor
        internal readonly float X, Z;     // the point at the centre of the screen, on the plane y = 0
        internal readonly float Zoom;     // the game's zoom ratio: 0 = closest, 1 = farthest
        internal readonly float Yaw;      // the heading in degrees, -180..180: 0 = north (the game's own view), 90 = looking east

        internal CameraView(string save, float x, float z, float zoom, float yaw = 0f) { Save = save; X = x; Z = z; Zoom = zoom; Yaw = yaw; }

        internal Vector3 Point => new Vector3(X, 0f, Z);

        // The game's camera height and tilt follow from the zoom alone, and its FocusAt puts the camera on the line from
        // the given point back along the view direction, at the height of the zoom. Any point of the centre line
        // therefore brings back the same camera; y = 0 needs no terrain, which is not there yet when a save loads.
        internal static bool TryFromCamera(Vector3 position, Vector3 forward, float zoom, out CameraView view)
        {
            view = null;
            if (!(forward.y < -0.01f) || !(position.y > 0f)) return false;   // not looking down at the map (also refuses NaN)
            float t = position.y / -forward.y;
            float x = position.x + forward.x * t, z = position.z + forward.z * t;
            if (!IsFinite(x) || !IsFinite(z) || !(zoom >= 0f && zoom <= 1f)) return false;
            // The heading is where the view direction points on the map. Looking down (checked above) it always has one,
            // except straight down, where Atan2(0, 0) = 0 = north.
            float yaw = (float)(Math.Atan2(forward.x, forward.z) * 180.0 / Math.PI);
            if (!IsFinite(yaw)) return false;
            view = new CameraView(null, x, z, zoom, yaw);
            return true;
        }

        internal CameraView ForSave(string save) => new CameraView(save, X, Z, Zoom, Yaw);

        // The same view facing north: what the game's own camera returns to, and what a load without free rotation opens on.
        internal CameraView Straight() => Yaw == 0f ? this : new CameraView(Save, X, Z, Zoom);

        // One line: <save identity>,<x>,<z>,<zoom>,<heading>. A file from before the heading was kept has four
        // fields and reads as facing north.
        internal string Format() =>
            string.Join(",", Save, X.ToString("R", CultureInfo.InvariantCulture), Z.ToString("R", CultureInfo.InvariantCulture), Zoom.ToString("R", CultureInfo.InvariantCulture), Yaw.ToString("R", CultureInfo.InvariantCulture));

        internal static bool TryParse(string text, out CameraView view)
        {
            view = null;
            var p = (text ?? "").Trim().Split(',');
            if ((p.Length != 4 && p.Length != 5) || p[0].Length == 0) return false;
            if (!Num(p[1], out float x) || !Num(p[2], out float z) || !Num(p[3], out float zoom) || zoom < 0f || zoom > 1f) return false;
            float yaw = 0f;
            if (p.Length == 5 && (!Num(p[4], out yaw) || yaw < -180f || yaw > 180f)) return false;
            view = new CameraView(p[0], x, z, zoom, yaw);
            return true;
        }

        static bool Num(string s, out float v) => float.TryParse(s, NumberStyles.Float, CultureInfo.InvariantCulture, out v) && IsFinite(v);
        static bool IsFinite(float v) => !float.IsNaN(v) && !float.IsInfinity(v);
    }
}
