// CameraView.cs — the map view a save was made in: the point on the map at the centre of the screen, and the zoom.
// Pure (no hook, no game type), so Tests/CameraViewTests.cs can hold the file format and the geometry. The hooks that
// capture and restore it are in CameraPersistPatch.cs.
using System;
using System.Globalization;
using UnityEngine;

namespace HumankindAssetFramework
{
    internal sealed class CameraView
    {
        internal readonly string Save;    // when the save was made, as the save itself says: names the one save the view belongs to
        internal readonly float X, Z;     // the point at the centre of the screen, on the plane y = 0
        internal readonly float Zoom;     // the game's zoom ratio: 0 = closest, 1 = farthest

        internal CameraView(string save, float x, float z, float zoom) { Save = save; X = x; Z = z; Zoom = zoom; }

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
            view = new CameraView(null, x, z, zoom);
            return true;
        }

        internal CameraView ForSave(string save) => new CameraView(save, X, Z, Zoom);

        // One line: <the save's time>,<x>,<z>,<zoom>
        internal string Format() =>
            string.Join(",", Save, X.ToString("R", CultureInfo.InvariantCulture), Z.ToString("R", CultureInfo.InvariantCulture), Zoom.ToString("R", CultureInfo.InvariantCulture));

        internal static bool TryParse(string text, out CameraView view)
        {
            view = null;
            var p = (text ?? "").Trim().Split(',');
            if (p.Length != 4 || p[0].Length == 0) return false;
            if (!Num(p[1], out float x) || !Num(p[2], out float z) || !Num(p[3], out float zoom) || zoom < 0f || zoom > 1f) return false;
            view = new CameraView(p[0], x, z, zoom);
            return true;
        }

        static bool Num(string s, out float v) => float.TryParse(s, NumberStyles.Float, CultureInfo.InvariantCulture, out v) && IsFinite(v);
        static bool IsFinite(float v) => !float.IsNaN(v) && !float.IsInfinity(v);
    }
}
