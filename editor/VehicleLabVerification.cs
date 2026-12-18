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

}
