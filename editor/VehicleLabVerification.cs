using System;
using System.Collections.Generic;

// Pure presentation rules shared by the Generate tooltip and Verify, independent of Unity.
public static class VehicleLabVerification
{
    /// <summary>The disabled Generate button's explanation, also shown by Verify even when wheels are marked.</summary>
    public static string GenerateRefusal(bool fastPath, bool canRig, bool oars, int rotors, int flip, string twoSided,
        bool wave, bool sailFold, bool model2, bool flagFold, string outGlb)
    {
        if (!canRig)
        {
            if (oars) return "Disable the source-skeleton fast path before recovering oars from merged mesh geometry.";
            if (rotors > 0) return "Mark the spinning source bone as Wheel, or disable the source-skeleton fast path.";
            if (flip > 0) return "Disable the source-skeleton fast path to flip mesh-part winding.";
            if (twoSided != null) return twoSided;
            if (wave) return "Disable the source-skeleton fast path to use Wave rock.";
            if (sailFold) return "Disable the source-skeleton fast path to use Fold sail at idle.";
            if (model2) return "Disable the source-skeleton fast path to merge a second model.";
            if (flagFold) return "Disable the source-skeleton fast path to use Flag fold.";
            return fastPath ? "Mark at least one source bone as Wheel — the fast path spins wheel bones."
                : "No parts marked Wheel / Rotor / Tail rotor, and no other rig work requested. Mark Sail / Flag / Rudder (with its 2-sided box ticked) / Trail / Turret / Gun / Muzzle / Cradle / Oar, enable Wave rock, or request geometry work (Flip, Two-sided, a facing fix, an active reduce dial).";
        }
        return string.IsNullOrEmpty(outGlb) ? "Set the Output GLB before generating the rig." : null;
    }

    /// <summary>Mesh counts belong to mesh rows. A source bone can have the same name as an unrelated mesh.</summary>
    public static string RawMeshCountsSuffix(bool fastPath, IEnumerable<string> names,
        IReadOnlyDictionary<string, (int tris, int quads)> counts)
    {
        if (fastPath) return "";
        long tris = 0, quads = 0;
        foreach (string name in names)
        {
            if (!counts.TryGetValue(name, out var n)) return "";
            tris += n.tris; quads += n.quads;
        }
        return $", {tris:N0} tris, ~{quads:N0} quads";
    }

    /// <summary>Where the Verify report window goes: on the screen the Lab is on (2026-12-18, the user: the report "appeared on the
    /// other window, which made it hard to notice"). A report whose centre is on the Lab's screen stays where it was put, so it can be
    /// parked beside the Lab. Any other report is centred over the Lab and kept inside that screen, shrunk when it is larger. A screen
    /// without a size means the screen is not known: the report is then centred over the Lab every time. All rects are x, y, width,
    /// height in the editor's screen coordinates.</summary>
    public static (float x, float y, float w, float h) ReportPlace((float x, float y, float w, float h) lab,
        (float x, float y, float w, float h) report, (float x, float y, float w, float h) screen)
    {
        bool known = screen.w > 0f && screen.h > 0f;
        float cx = report.x + report.w / 2f, cy = report.y + report.h / 2f;
        if (known && cx >= screen.x && cx < screen.x + screen.w && cy >= screen.y && cy < screen.y + screen.h) return report;
        float w = known ? Math.Min(report.w, screen.w) : report.w, h = known ? Math.Min(report.h, screen.h) : report.h;
        float x = (float)Math.Round(lab.x + (lab.w - w) / 2f), y = (float)Math.Round(lab.y + (lab.h - h) / 2f);
        if (known)
        {
            x = Math.Max(screen.x, Math.Min(x, screen.x + screen.w - w));
            y = Math.Max(screen.y, Math.Min(y, screen.y + screen.h - h));
        }
        return (x, y, w, h);
    }
}
